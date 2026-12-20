using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class WardenRations
	{
		private const string ApplyRpc = "KC_RationsApply_v1", XpRpc = "KC_RationsXP_v1";
		private static readonly int StampKey = "KratyrCompanions.RationsCast".GetStableHashCode();
		private const string ActorKey = "KratyrCompanions.RationsActor",
			StateKey = "KratyrCompanions.RationsRecovery", EarnedKey = "KratyrCompanions.RationsEffectiveHP",
			LimitKey = "KratyrCompanions.RationsHealingLimit";
		private struct Grant { internal long Stamp, Actor, PayingPeer; internal float Limit; }
		private sealed class Clock { internal bool Running; internal double Last, NextAutoEat; }
		private sealed class PreviewCache { internal int Cargo; internal RationRules Rules; internal Food Food; }
		private static readonly Dictionary<ZDOID, Grant> grants = new Dictionary<ZDOID, Grant>();
		private static readonly Dictionary<ZDOID, long> awarded = new Dictionary<ZDOID, long>();
		private static readonly Dictionary<long, long> requests = new Dictionary<long, long>();
		private static long nextRequest;
		private static readonly ConditionalWeakTable<Character, Clock> clocks = new ConditionalWeakTable<Character, Clock>();
		private static readonly ConditionalWeakTable<ZDO, PreviewCache> previews = new ConditionalWeakTable<ZDO, PreviewCache>();
		private static RationRules remote = RationRules.Defaults;
		internal static RationRules Rules => CompanionNetwork.IsHost ? Plugin.Settings.Rations.Rules : remote;

		internal readonly struct Food
		{
			internal readonly ItemDrop.ItemData Item;
			internal readonly int Tier, Quantity;
			internal Food(ItemDrop.ItemData item, int tier, int quantity) { Item = item; Tier = tier; Quantity = quantity; }
		}

		internal static void Register(ZRoutedRpc rpc)
		{
			grants.Clear();
			awarded.Clear();
			requests.Clear();
			handMeals.Clear();
			remote = RationRules.Defaults;
			rpc.Register<ZPackage>(ApplyRpc, ReceiveApply);
			rpc.Register<ZDOID, long, long, float>(XpRpc, ReceiveXP);
			RegisterAutoEat(rpc);
		}

		internal static long NewRequest(out int handTier)
		{
			long request = nextRequest = Math.Max(nextRequest + 1L, DateTime.UtcNow.Ticks);
			var player = Player.m_localPlayer;
			var food = Select(player.GetInventory());
			handTier = food.Tier;
			if (handTier > 0) handMeals[request] = new HandMeal { Item = food.Item, Deadline = Time.unscaledTime + 10f, Player = player.GetZDOID() };
			return request;
		}

		internal static bool AcceptRequest(long sender, long request)
		{
			if (request <= 0L || requests.TryGetValue(sender, out long previous) && request <= previous) return false;
			requests[sender] = request;
			return true;
		}

		internal static void WriteSettings(ZPackage packet)
		{
			var rules = Rules;
			packet.Write(rules.Minimum); packet.Write(rules.Scale); packet.Write(rules.Reference); packet.Write(rules.PerRank);
			packet.Write(rules.BaseDuration); packet.Write(rules.DurationReduction);
			packet.Write(rules.BaseCooldown); packet.Write(rules.CooldownReduction);
			for (int i = 0; i < 4; i++) { packet.Write(rules.Foods[i]); packet.Write(rules.Multipliers[i]); }
			packet.Write(AutoEatThreshold);
		}

		internal static void ReadSettings(ZPackage packet)
		{
			float minimum = packet.ReadSingle(), scale = packet.ReadSingle(), reference = packet.ReadSingle(), perRank = packet.ReadSingle();
			float duration = packet.ReadSingle(), durationReduction = packet.ReadSingle();
			float cooldown = packet.ReadSingle(), cooldownReduction = packet.ReadSingle();
			var names = new string[4];
			var multipliers = new float[4];
			for (int i = 0; i < 4; i++) { names[i] = packet.ReadString(); multipliers[i] = packet.ReadSingle(); }
			var rules = new RationRules(minimum, scale, reference, perRank, duration, durationReduction, cooldown, cooldownReduction, names, multipliers);
			remoteAutoEatThreshold = RationRules.AutoEatThreshold(packet.ReadSingle());
			remote = rules;
		}

		private static Food Select(Inventory cargo)
		{
			if (cargo == null) return default;
			ItemDrop.ItemData selected = null;
			int best = 0, quantity = 0;
			var rules = Rules;
			foreach (var item in cargo.GetAllItems())
			{
				if (!item.m_dropPrefab || item.m_stack <= 0) continue;
				int tier = rules.Tier(Utils.GetPrefabName(item.m_dropPrefab));
				if (tier == 0) continue;
				quantity += item.m_stack;
				if (tier <= best) continue;
				best = tier;
				selected = item;
			}
			return new Food(selected, best, quantity);
		}

		internal static bool Healing(ZDO data) => State(data).x > 0f;
		private static Vector3 State(ZDO data) => data.GetVec3(StateKey, Vector3.zero);
		private static Character Creature(ZDO data) => GameAccess.Instance(data.m_uid)?.GetComponent<Character>();
		private static float Maximum(ZDO data, Character creature) => creature ? creature.GetMaxHealth() : data.GetFloat(ZDOVars.s_maxHealth, 0f);
		private static float Health(ZDO data, Character creature) => creature ? creature.GetHealth() : data.GetFloat(ZDOVars.s_health, 0f);

		internal static string Block(ZDO data, long actor, Vector3 origin, float range)
		{
			range *= Warden.Support(actor);
			if (data == null || !GameAccess.Eligible(data) || !GameAccess.Tamed(data)
				|| Specializations.Classify(data) != CompanionKind.Enemy || !WardenCargo.CanView(data, actor)
				|| (data.GetPosition() - origin).sqrMagnitude > range * range
				|| CompanionFading.Blocking(data)) return "Aim at an authorized tamed enemy within command range";
			var creature = Creature(data);
			float health = Health(data, creature);
			if (health <= 0f || creature && creature.IsDead()) return "Companion unavailable";
			var state = State(data);
			if (state.x > 0f) return $"Recovering · {Math.Ceiling(state.x):0}s";
			if (state.y > 0f) return $"Ready in {Math.Ceiling(state.y):0}s";
			return health >= Maximum(data, creature) ? "At full health" : null;
		}

		internal static string Preview(ZDO data, long actor, int rank, out string problem)
		{
			problem = "No eligible food in your inventory or Haul";
			if (data == null || !WardenCargo.CanView(data, actor)) return null;
			var player = Player.m_localPlayer;
			var next = Select(player && player.GetPlayerID() == actor ? player.GetInventory() : null);
			bool fromPlayer = next.Tier != 0;
			if (!fromPlayer) next = AvailableFood(data);
			if (next.Tier == 0) return null;
			float amount = Rules.Healing(Maximum(data, Creature(data)), next.Tier, rank) * Warden.Support(actor);
			if (amount > 0f) problem = null;
			else problem = "This ration has no healing";
			return $"{amount:0.#} HP · Tier {next.Tier} · {next.Quantity} in {(fromPlayer ? "your inventory" : "Haul")}";
		}

		private static Food AvailableFood(ZDO data)
		{
			var cached = previews.GetOrCreateValue(data);
			int cargo = WardenCargo.Snapshot(data);
			var rules = Rules;
			if (cached.Rules != rules || cached.Cargo != cargo)
			{
				cached.Rules = rules;
				cached.Cargo = cargo;
				var food = Select(WardenCargo.Read(data));
				cached.Food = new Food(null, food.Tier, food.Quantity);
			}
			return cached.Food;
		}

		internal static string Dispatch(ZDO player, ZDO data, long actor, int rank, float range, bool automatic = false, int handTier = 0, long request = 0L)
		{
			var blocked = Block(data, actor, player.GetPosition(), range);
			if (blocked != null) return blocked;
			if (handTier < 0 || handTier > 4 || handTier > 0 && (automatic || request <= 0 || player.GetOwner() == 0L)) return "Invalid ration request";
			var food = handTier > 0 ? new Food(null, handTier, 1) : Select(WardenCargo.Read(data));
			if (food.Tier == 0) return "No eligible food in Haul";
			var rules = Rules;
			float maximum = Maximum(data, Creature(data));
			float amount = rules.Healing(maximum, food.Tier, rank) * Warden.Support(actor);
			if (amount <= 0f) return "This ration has no healing";
			long owner = data.GetOwner();
			if (owner == 0L) return "Companion unavailable";
			long stamp = Math.Max(DateTime.UtcNow.Ticks, data.GetLong(StampKey, 0L) + 1L);
			if (grants.TryGetValue(data.m_uid, out var last)) stamp = Math.Max(stamp, last.Stamp + 1L);
			grants[data.m_uid] = new Grant { Stamp = stamp, Actor = actor, Limit = amount, PayingPeer = handTier > 0 ? player.GetOwner() : 0L };
			var packet = new ZPackage();
			packet.Write(data.m_uid); packet.Write(player.m_uid); packet.Write(stamp); packet.Write(actor);
			packet.Write(handTier == 0 ? WardenCargo.Snapshot(data) : 0); packet.Write(handTier == 0 ? food.Item.m_gridPos.x : -1); packet.Write(range);
			packet.Write(maximum); packet.Write(amount); packet.Write(rules.Duration(rank)); packet.Write(rules.Cooldown(rank) * Warden.SupportCooldown(actor));
			packet.Write(automatic);
			if (handTier > 0)
			{
				packet.Write(handTier); packet.Write(request);
				if (player.GetOwner() != owner) ZRoutedRpc.instance.InvokeRoutedRPC(player.GetOwner(), ApplyRpc, packet);
			}
			ZRoutedRpc.instance.InvokeRoutedRPC(owner, ApplyRpc, packet);
			return null;
		}

		private static void ReceiveApply(long sender, ZPackage packet)
		{
			long host = CompanionNetwork.IsHost ? ZNet.GetUID() : ZNet.instance?.GetServerPeer()?.m_uid ?? 0L;
			if (host == 0L || sender != host || !CompanionNetwork.CanUseAbilities || packet == null || packet.Size() is not (69 or 81)) return;
			var data = ZDOMan.instance.GetZDO(packet.ReadZDOID());
			var player = ZDOMan.instance.GetZDO(packet.ReadZDOID());
			long stamp = packet.ReadLong(), actor = packet.ReadLong();
			int snapshot = packet.ReadInt(), slot = packet.ReadInt();
			float range = packet.ReadSingle();
			float maximum = packet.ReadSingle(), amount = packet.ReadSingle(), time = packet.ReadSingle(), cooldown = packet.ReadSingle();
			bool automatic = packet.ReadBool();
			bool fromHand = packet.Size() == 81;
			int handTier = fromHand ? packet.ReadInt() : 0;
			long request = fromHand ? packet.ReadLong() : 0L;
			if (data == null || player == null || stamp <= data.GetLong(StampKey, 0L) || GameAccess.PlayerId(player) != actor
				|| player.GetBool(ZDOVars.s_dead, false) || Block(data, actor, player.GetPosition(), range) != null
				|| !fromHand && (!data.IsOwner() || snapshot != WardenCargo.Snapshot(data))) return;
			var creature = Creature(data);
			if (!creature || !(amount > 0f) || Math.Abs(creature.GetMaxHealth() - maximum) > 0.05f
				|| automatic && (!AutoEatEnabled(data) || !RationRules.ShouldAutoEat(creature.GetHealth(), creature.GetMaxHealth(),
					AutoEatAt(CompanionAbilities.Rank(player, CompanionAbility.Rations))))) return;
			if (fromHand)
			{
				if (automatic || handTier < 1 || handTier > 4 || !PayFromHand(data, player, request, handTier, packet)) return;
			}
			else
			{
				var cargo = WardenCargo.Read(data);
				var item = cargo?.GetItemAt(slot, 0);
				if (item == null || item.m_stack <= 0) return;
				if (item.m_stack == 1) cargo.RemoveItem(item);
				else item.m_stack--;
				if (!WardenCargo.Write(data, cargo)) return;
			}
			data.Set(StampKey, stamp);
			Chronicle.WorkerActivity(actor, "warden.rations_consumed", 1);
			data.Set(ActorKey, actor);
			data.Set(EarnedKey, 0f);
			data.Set(LimitKey, amount);
			cooldown *= 1f - CreatureTraining.Focus(data);
			data.Set(StateKey, new Vector3(time, cooldown, time > 0f ? amount : 0f));
			if (cooldown > 0f) CreatureTraining.PracticeCooldown(data);
			var clock = clocks.GetOrCreateValue(creature);
			clock.Running = true;
			clock.Last = Time.timeAsDouble;
			if (time <= 0f) Complete(data, Heal(creature, data, amount));
			ZDOMan.instance.ForceSendZDO(data.m_uid);
		}

		private sealed class HandMeal
		{
			internal ZDOID Player, Target;
			internal ItemDrop.ItemData Item;
			internal float Deadline;
			internal ZPackage Approval;
		}

		private static readonly Dictionary<long, HandMeal> handMeals = new();
		private static readonly List<long> mealChecks = new();

		private static bool PayFromHand(ZDO target, ZDO payer, long request, int tier, ZPackage approval)
		{
			var player = Player.m_localPlayer;
			if (!player || GameAccess.Data(player) != payer)
			{
				// Let the feeding player's peer pay and start recovery in the same simulation tick.
				long peer = payer.GetOwner();
				if (target.IsOwner() && peer != 0L && peer != ZNet.GetUID())
				{
					target.SetOwner(peer);
					ZDOMan.instance.ForceSendZDO(peer, target.m_uid);
				}
				return false;
			}
			if (!handMeals.TryGetValue(request, out var meal) || meal.Player != payer.m_uid || Time.unscaledTime >= meal.Deadline) return false;
			if (!target.IsOwner())
			{
				meal.Target = target.m_uid;
				meal.Approval = new ZPackage(approval.GetArray());
				return false;
			}
			handMeals.Remove(request);
			var pack = player.GetInventory();
			var item = meal.Item;
			if (pack.ContainsItem(item) && item.m_stack > 0 && item.m_dropPrefab && Rules.Tier(Utils.GetPrefabName(item.m_dropPrefab)) == tier
				&& pack.RemoveItem(item, 1)) return true;
			player.Message(MessageHud.MessageType.Center, "The selected ration is no longer in your inventory.");
			return false;
		}

		internal static void TickHandFeeding()
		{
			if (handMeals.Count == 0) return;
			mealChecks.Clear();
			mealChecks.AddRange(handMeals.Keys);
			foreach (long request in mealChecks)
			{
				var meal = handMeals[request];
				if (Time.unscaledTime >= meal.Deadline || GameAccess.Data(Player.m_localPlayer)?.m_uid != meal.Player)
					handMeals.Remove(request);
				else if (meal.Approval != null && ZDOMan.instance?.GetZDO(meal.Target)?.IsOwner() == true)
				{
					var approval = meal.Approval;
					meal.Approval = null;
					approval.SetPos(0);
					ReceiveApply(AutoEatHost(), approval);
					handMeals.Remove(request);
				}
			}
		}

		internal static void Update(Character creature, ZDO data)
		{
			if (data == null) return;
			bool automatic = AutoEatEnabled(data);
			if (!automatic && data.GetLong(StampKey, 0L) == 0L) return;
			var state = State(data);
			if (state.x <= 0f && state.y <= 0f)
			{
				if (automatic) TryAutoEat(creature, data);
				return;
			}
			var clock = clocks.GetOrCreateValue(creature);
			if (!data.IsOwner()) { clock.Running = false; return; }
			bool interrupted = state.x > 0f && (CompanionFading.Blocking(data) || creature.IsDead() || !GameAccess.Tamed(data));
			double now = Time.timeAsDouble;
			float elapsed = clock.Running ? RationRules.ClockStep(clock.Last, now) : 0f;
			if (elapsed == 0f) { clock.Running = true; clock.Last = now; }
			float until = state.x > 0f ? state.x : state.y;
			if (!interrupted && elapsed < Math.Min(1f, until)) return;
			clock.Last = now;
			float scheduled = state.x > 0f ? RationRules.Slice(state.z, state.x, elapsed) : 0f;
			float effective = data.GetFloat(EarnedKey, 0f);
			if (!interrupted && scheduled > 0f) effective += Heal(creature, data, scheduled);
			float remaining = interrupted ? 0f : Math.Max(0f, state.x - elapsed);
			data.Set(StateKey, new Vector3(remaining, Math.Max(0f, state.y - elapsed), remaining > 0f ? state.z - scheduled : 0f));
			if (state.x <= 0f) return;
			if (remaining > 0f) data.Set(EarnedKey, effective);
			else Complete(data, effective);
		}

		internal static void Interrupt(ZDO data)
		{
			if (data?.IsOwner() != true) return;
			var state = State(data);
			if (state.x <= 0f) return;
			data.Set(StateKey, new Vector3(0f, state.y, 0f));
			Complete(data, data.GetFloat(EarnedKey, 0f));
		}

		private static float Heal(Character creature, ZDO data, float scheduled)
		{
			float before = creature.GetHealth();
			float amount = RationRules.Effective(scheduled, before, creature.GetMaxHealth());
			if (amount <= 0f) return 0f;
			creature.SetHealth(before + amount);
			float effective = Math.Max(0f, Math.Min(amount, creature.GetHealth() - before));
			CreatureTraining.Recover(creature, data, effective, showHealing: true);
			return effective;
		}

		private static void Complete(ZDO data, float effective)
		{
			data.Set(EarnedKey, 0f);
			if (effective <= 0f) return;
			var id = data.m_uid;
			long stamp = data.GetLong(StampKey, 0L), actor = data.GetLong(ActorKey, 0L);
			if (CompanionNetwork.IsHost) ReceiveXP(ZNet.GetUID(), id, stamp, actor, effective);
			else if (ZNet.instance?.GetServerPeer() is ZNetPeer host)
				ZRoutedRpc.instance.InvokeRoutedRPC(host.m_uid, XpRpc, id, stamp, actor, effective);
		}

		private static void ReceiveXP(long sender, ZDOID id, long stamp, long actor, float effective)
		{
			if (!CompanionNetwork.IsHost || actor == 0L || stamp <= 0L || !(effective > 0f) || float.IsInfinity(effective)
				|| ZDOMan.instance.GetZDO(id) is not ZDO data
				|| awarded.TryGetValue(id, out long last) && last >= stamp) return;
			if (grants.TryGetValue(id, out var grant) && grant.Stamp == stamp)
			{
				// Instant healing can finish before the host observes the simulation handoff.
				if (sender != data.GetOwner() && sender != grant.PayingPeer || grant.Actor != actor || effective > grant.Limit + 0.1f) return;
				grants.Remove(id);
			}
			else if (data.GetOwner() != sender || data.GetLong(StampKey, 0L) != stamp || data.GetLong(ActorKey, 0L) != actor
				|| effective > data.GetFloat(LimitKey, 0f) + 0.1f) return;
			awarded[id] = stamp;
			// One unit of Warden XP per 100 HP actually restored.
			CompanionNetwork.AwardAbilityExperience(actor, CompanionKind.Enemy, effective * 0.01f, Subclass.Quartermaster);
		}
	}
}
