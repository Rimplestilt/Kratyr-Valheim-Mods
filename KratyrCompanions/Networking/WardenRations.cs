using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class WardenRations
	{
		private const string ApplyRpc = "KC_RationsApply_v1", XpRpc = "KC_RationsXP_v1";
		private const string StampKey = "KratyrCompanions.RationsCast", ActorKey = "KratyrCompanions.RationsActor",
			StateKey = "KratyrCompanions.RationsRecovery", EarnedKey = "KratyrCompanions.RationsEffectiveHP",
			LimitKey = "KratyrCompanions.RationsHealingLimit";
		private struct Grant { internal long Stamp, Actor; internal float Limit; }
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
			remote = RationRules.Defaults;
			rpc.Register<ZPackage>(ApplyRpc, ReceiveApply);
			rpc.Register<ZDOID, long, long, float>(XpRpc, ReceiveXP);
			RegisterAutoEat(rpc);
		}

		internal static long NewRequest() => nextRequest = Math.Max(nextRequest + 1L, DateTime.UtcNow.Ticks);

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
			remote = new RationRules(minimum, scale, reference, perRank, duration, durationReduction, cooldown, cooldownReduction, names, multipliers);
			remoteAutoEatThreshold = RationRules.AutoEatThreshold(packet.ReadSingle());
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
			problem = "No eligible food in Haul";
			if (data == null || !WardenCargo.CanView(data, actor) || WardenCargo.Count(data) <= 0) return null;
			var next = AvailableFood(data);
			if (next.Tier == 0) return null;
			float amount = Rules.Healing(Maximum(data, Creature(data)), next.Tier, rank);
			if (amount > 0f) problem = null;
			else problem = "This ration has no healing";
			return $"{amount:0.#} HP · Tier {next.Tier} · {next.Quantity} available";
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

		internal static string Dispatch(ZDO player, ZDO data, long actor, int rank, float range, bool automatic = false)
		{
			var blocked = Block(data, actor, player.GetPosition(), range);
			if (blocked != null) return blocked;
			var food = Select(WardenCargo.Read(data));
			if (food.Tier == 0) return "No eligible food in Haul";
			var rules = Rules;
			float maximum = Maximum(data, Creature(data));
			float amount = rules.Healing(maximum, food.Tier, rank);
			if (amount <= 0f) return "This ration has no healing";
			long owner = data.GetOwner();
			if (owner == 0L) return "Companion unavailable";
			long stamp = Math.Max(DateTime.UtcNow.Ticks, data.GetLong(StampKey, 0L) + 1L);
			if (grants.TryGetValue(data.m_uid, out var last)) stamp = Math.Max(stamp, last.Stamp + 1L);
			grants[data.m_uid] = new Grant { Stamp = stamp, Actor = actor, Limit = amount };
			var packet = new ZPackage();
			packet.Write(data.m_uid); packet.Write(player.m_uid); packet.Write(stamp); packet.Write(actor);
			packet.Write(WardenCargo.Snapshot(data)); packet.Write(food.Item.m_gridPos.x); packet.Write(range);
			packet.Write(maximum); packet.Write(amount); packet.Write(rules.Duration(rank)); packet.Write(rules.Cooldown(rank));
			packet.Write(automatic);
			ZRoutedRpc.instance.InvokeRoutedRPC(owner, ApplyRpc, packet);
			return null;
		}

		private static void ReceiveApply(long sender, ZPackage packet)
		{
			long host = CompanionNetwork.IsHost ? ZNet.GetUID() : ZNet.instance?.GetServerPeer()?.m_uid ?? 0L;
			if (host == 0L || sender != host || !CompanionNetwork.CanUseAbilities || packet == null || packet.Size() != 69) return;
			var data = ZDOMan.instance.GetZDO(packet.ReadZDOID());
			var player = ZDOMan.instance.GetZDO(packet.ReadZDOID());
			long stamp = packet.ReadLong(), actor = packet.ReadLong();
			int snapshot = packet.ReadInt(), slot = packet.ReadInt();
			float range = packet.ReadSingle();
			float maximum = packet.ReadSingle(), amount = packet.ReadSingle(), time = packet.ReadSingle(), cooldown = packet.ReadSingle();
			bool automatic = packet.ReadBool();
			if (data?.IsOwner() != true || stamp <= data.GetLong(StampKey, 0L) || GameAccess.PlayerId(player) != actor
				|| player.GetBool(ZDOVars.s_dead, false) || Block(data, actor, player.GetPosition(), range) != null
				|| snapshot != WardenCargo.Snapshot(data)) return;
			var creature = Creature(data);
			if (!creature || !(amount > 0f) || Math.Abs(creature.GetMaxHealth() - maximum) > 0.05f
				|| automatic && (!AutoEatEnabled(data) || !RationRules.ShouldAutoEat(creature.GetHealth(), creature.GetMaxHealth(),
					AutoEatAt(CompanionAbilities.Rank(player, CompanionAbility.Rations))))) return;
			var cargo = WardenCargo.Read(data);
			var item = cargo?.GetItemAt(slot, 0);
			if (item == null || item.m_stack <= 0) return;
			if (item.m_stack == 1) cargo.RemoveItem(item);
			else item.m_stack--;
			// The host chose the exact slot and healing. Recheck its cargo snapshot on the only peer that can write this ZDO.
			// The inventory change, cast receipt and recovery are committed in one simulation turn.
			if (!WardenCargo.Write(data, cargo)) return;
			data.Set(StampKey, stamp);
			data.Set(ActorKey, actor);
			data.Set(EarnedKey, 0f);
			data.Set(LimitKey, amount);
			data.Set(StateKey, new Vector3(time, cooldown, time > 0f ? amount : 0f));
			var clock = clocks.GetOrCreateValue(creature);
			clock.Running = true;
			clock.Last = Time.timeAsDouble;
			if (time <= 0f) Complete(data, Heal(creature, data, amount));
			ZDOMan.instance.ForceSendZDO(data.m_uid);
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
			CreatureTraining.Recover(creature, data, effective);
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
				|| ZDOMan.instance.GetZDO(id) is not ZDO data || data.GetOwner() != sender
				|| awarded.TryGetValue(id, out long last) && last >= stamp) return;
			if (grants.TryGetValue(id, out var grant) && grant.Stamp == stamp)
			{
				if (grant.Actor != actor || effective > grant.Limit + 0.1f) return;
				grants.Remove(id);
			}
			else if (data.GetLong(StampKey, 0L) != stamp || data.GetLong(ActorKey, 0L) != actor
				|| effective > data.GetFloat(LimitKey, 0f) + 0.1f) return;
			awarded[id] = stamp;
			// One unit of Warden XP per 100 HP actually restored.
			CompanionNetwork.AwardAbilityExperience(actor, CompanionKind.Enemy, effective * 0.01f);
		}
	}
}
