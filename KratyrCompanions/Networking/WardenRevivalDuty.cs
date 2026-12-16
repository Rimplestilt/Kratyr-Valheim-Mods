using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class WardenRevivalDuty
	{
		private static readonly int SettingsKey = "KratyrCompanions.RevivalDutySettings".GetStableHashCode();
		private static readonly int ReadyKey = "KratyrCompanions.RevivalDutyReady".GetStableHashCode();
		private const string OrderKey = "KratyrCompanions.RevivalDutyOrder", EscrowKey = "KratyrCompanions.RevivalDutyPotion",
			ReceiptKey = "KratyrCompanions.RevivalDutySettled";
		private const int DefaultSettings = RevivalDutyRules.VersionedBit | (int)RevivalTargets.Default;
		private static readonly ConditionalWeakTable<ZDO, Cache> cached = new ConditionalWeakTable<ZDO, Cache>();
		private sealed class Cache
		{
			internal string Wire;
			internal Plan Order;
			internal double NextSearch, NextReport, NextCharge;
			internal int? Cargo;
			internal string[] Potions;
			internal string Food;
		}

		internal static RevivalTargets Mode(ZDO data) => RevivalDutyRules.Mode(data.GetInt(SettingsKey, DefaultSettings));
		internal static bool Automatic(ZDO data) => (data.GetInt(SettingsKey, 0) & RevivalDutyRules.AutomaticBit) != 0;
		internal static void ResetSettings(ZDO data)
		{
			if (data.GetInt(SettingsKey, DefaultSettings) != DefaultSettings) data.Set(SettingsKey, DefaultSettings);
		}

		internal static long Remaining(ZDO data)
			=> CompanionDeadlines.CooldownRemaining(data, ReadyKey, Loyalty.Now, RevivalDutyRules.BaseCooldown);
		internal static string CooldownText(int rank)
		{
			int seconds = Mathf.RoundToInt(RevivalDutyRules.Cooldown(rank) * SubclassProgress.Factor(GameAccess.Data(Player.m_localPlayer), Subclass.Quartermaster, -.05f));
			return $"{seconds / 60}:{seconds % 60:D2}";
		}

		internal static bool Active(ZDO data) => data != null && ReadOrder(data) is Plan plan
			&& (plan.Walking || Paid(data));

		private static readonly int EscrowHash = EscrowKey.GetStableHashCode();
		private static bool Paid(ZDO data) => data.GetString(EscrowHash, "").Length != 0;
		private static long Handler(ZDO data) => data.GetLong(CompanionState.ControllerKey, 0L);
		private static bool CanWork(ZDO data, long actor)
		{
			if (actor == 0L || data == null || Handler(data) != actor || data.GetBool(ZDOVars.s_dead, false)
				|| data.GetLong(ZDOVars.s_user, 0L) != 0L || LeadershipAbilities.Holding(data) || LeadershipAbilities.EnrageRank(data) > 0
				|| !WardenCargo.CanView(data, actor) || Specializations.Classify(data) != CompanionKind.Enemy
				|| CompanionMood.Current(data) != CreatureMood.Normal) return false;
			return CompanionNetwork.IsTacticalFollower(data, CompanionState.Read(data, readNames: false), actor);
		}

		private static bool Within(ZDO from, ZDO to, float metres)
			=> from != null && to != null && Within(from.GetPosition(), to.GetPosition(), metres);
		private static bool Within(Vector3 from, Vector3 to, float metres)
			=> (from - to).sqrMagnitude <= metres * metres && Character.InInterior(from) == Character.InInterior(to);

		private static long PatientToken(ZDO data, ZDO worker, long actor, RevivalTargets mode)
		{
			if (data == null || data.GetBool(ZDOVars.s_dead, false)) return 0L;
			long player = GameAccess.PlayerId(data);
			if (player != 0L)
			{
				bool keeper = player == worker.GetLong(CompanionState.OwnerKey, 0L) || player == worker.GetLong(CompanionState.BorrowerKey, 0L);
				return RevivalDutyRules.Allows(mode, player: true, keeper) ? PlayerResurrection.DutyPatient(data) : 0L;
			}
			if (!CompanionFading.Enabled) return 0L;
			var fading = CompanionFading.Inspect(data.m_uid);
			bool personal = FadingRules.CanRevive(actor, fading.Owner, fading.Borrower, allowUnclaimed: true);
			return fading.Stage == FadingStage.Fading && fading.Remaining > 0d
				&& RevivalDutyRules.Allows(mode, player: false, personal) ? fading.Token : 0L;
		}

		internal static bool IsCasualty(ZDO data) => data != null && (PlayerResurrection.DutyPatient(data) != 0L
			|| CompanionFading.Inspect(data.m_uid).Stage == FadingStage.Fading);

		private static ItemDrop.ItemData SelectPotion(Inventory inventory)
		{
			if (inventory == null) return null;
			ItemDrop.ItemData found = null;
			PlayerResurrectionRules.FirstAvailable(PlayerResurrection.DutyPotions, name =>
			{
				found = inventory.GetAllItems().Find(item => item.m_stack > 0 && item.m_dropPrefab && Utils.GetPrefabName(item.m_dropPrefab) == name);
				return found != null;
			});
			return found;
		}

		private static bool HasPotion(ZDO worker)
		{
			if (WardenCargo.Count(worker) == 0) return false;
			var state = cached.GetOrCreateValue(worker);
			int snapshot = WardenCargo.Snapshot(worker);
			var potions = PlayerResurrection.DutyPotions;
			if (state.Cargo != snapshot || !ReferenceEquals(state.Potions, potions))
			{
				state.Cargo = snapshot;
				state.Potions = potions;
				var item = SelectPotion(WardenCargo.Read(worker));
				state.Food = item == null ? null : Utils.GetPrefabName(item.m_dropPrefab);
			}
			return state.Food != null;
		}

		private static ZDO FindPatient(ZDO worker, long actor, ZDO aimed, bool reserve = false)
		{
			var mode = Mode(worker);
			if (mode == RevivalTargets.None) return null;
			float searchRange = RevivalDutyRules.SearchRange * Warden.Support(actor);
			if (aimed != null)
				return PatientToken(aimed, worker, actor, mode) != 0L && Within(worker, aimed, searchRange)
					&& (!reserve || !Reserved(aimed)) ? aimed : null;
			ZDO nearest = null;
			float best = searchRange * searchRange;
			Vector3 position = worker.GetPosition();
			if (CompanionNetwork.IsHost)
			{
				// A dedicated host can authorize a rescue without instantiating the player's sector.
				if ((mode & (RevivalTargets.KeeperPlayers | RevivalTargets.OtherPlayers)) != 0 && PlayerResurrection.CanOfferAlly)
				{
					Consider(GameAccess.Data(Player.m_localPlayer));
					foreach (var peer in ZNet.instance.GetPeers())
						if (peer.IsReady()) Consider(ZDOMan.instance.GetZDO(peer.m_characterID));
				}
				if ((mode & (RevivalTargets.Companions | RevivalTargets.OtherCompanions)) != 0 && CompanionFading.Enabled)
					foreach (var data in CompanionFading.DutyPatients()) Consider(data);
			}
			else
				foreach (var creature in Character.GetAllCharacters())
					if (creature && !creature.IsDead()) Consider(GameAccess.Data(creature));
			return nearest;

			void Consider(ZDO data)
			{
				if (data == null) return;
				var to = data.GetPosition();
				float distance = (to - position).sqrMagnitude;
				if (distance >= best || Character.InInterior(position) != Character.InInterior(to)
					|| PatientToken(data, worker, actor, mode) == 0L || reserve && Reserved(data)) return;
				best = distance;
				nearest = data;
			}
		}

		private static Plan ReadOrder(ZDO data)
		{
			var state = cached.GetOrCreateValue(data);
			string wire = data.GetString(OrderKey, "");
			if (state.Wire == wire) return state.Order;
			state.Wire = wire;
			try { state.Order = wire.Length == 0 ? null : Plan.Read(new ZPackage(wire)); }
			catch (Exception) { state.Order = null; }
			return state.Order;
		}

		internal static string Block(Player player, ZDO worker, ZDOID aimed, out ZDOID target)
		{
			target = ZDOID.None;
			if (!CompanionNetwork.CanUseAbilities || !player || !CanWork(worker, player.GetPlayerID())
				|| !Within(GameAccess.Data(player), worker, CompanionNetwork.LocalCommandRange(worker) * Warden.Support(player.GetPlayerID())))
				return "Needs a following tamed enemy in command range";
			if (Active(worker)) return "On revival duty";
			long wait = Remaining(worker);
			if (wait > 0) return $"Ready in {wait / 60}:{wait % 60:D2}";
			if (Mode(worker) == RevivalTargets.None) return "Choose a revival target type";
			if (!HasPotion(worker)) return "Requires a health mead in Haul";
			var patient = FindPatient(worker, player.GetPlayerID(), ZDOMan.instance?.GetZDO(aimed));
			if (patient == null) return "No eligible downed target in reach";
			target = patient.m_uid;
			return null;
		}

		internal static bool Update(MonsterAI ai, ZDO data, float dt)
		{
			if (!CompanionNetwork.CanUseAbilities || !Automatic(data) && data.GetString(OrderKey, "").Length == 0) return false;
			var plan = ReadOrder(data);
			if (plan != null && Paid(data))
			{
				if (!plan.Walking) return false;
				ai.StopMoving();
				return true;
			}
			if (plan != null && plan.Worker == data.m_uid && plan.Walking && CanWork(data, plan.Actor))
			{
				var patient = ZDOMan.instance.GetZDO(plan.Target);
				if (PatientToken(patient, data, plan.Actor, Mode(data)) == plan.Generation && Within(data, patient, RevivalDutyRules.SearchRange * Warden.Support(plan.Actor)))
				{
					if (Within(data, patient, RevivalDutyRules.Reach * Warden.Support(plan.Actor)))
					{
						ai.StopMoving();
						TakePotion(data, plan);
					}
					else BehaviorPatches.MoveForMood(ai, dt, patient.GetPosition(), RevivalDutyRules.Reach * Warden.Support(plan.Actor) - 0.35f, run: true);
					return true;
				}
			}
			if (plan != null) data.Set(OrderKey, "");
			if (!Automatic(data) || Remaining(data) > 0L || CompanionNetwork.HasActiveAbilityOrder(data) || WardenCargo.Count(data) == 0) return false;
			long actor = Handler(data);
			if (!CanWork(data, actor)) return false;
			var state = cached.GetOrCreateValue(data);
			double now = Time.unscaledTimeAsDouble;
			if (now < state.NextSearch) return false;
			state.NextSearch = now + 2d;
			if (!HasPotion(data)) return false;
			var handler = Specializations.PlayerRecord(actor);
			if (CompanionAbilities.Rank(handler, CompanionAbility.RevivalDuty) <= 0
				|| !Within(handler, data, CompanionNetwork.CommandRangeFor(Leadership.Level(handler), data, actor) * Warden.Support(actor))) return false;
			var target = FindPatient(data, actor, null);
			if (target != null) SendHost(AutoRpc, data.m_uid, target.m_uid);
			return false;
		}

		private static void TakePotion(ZDO data, Plan plan)
		{
			var state = cached.GetOrCreateValue(data);
			double now = Time.unscaledTimeAsDouble;
			if (now < state.NextCharge) return;
			state.NextCharge = now + 1d;
			var cargo = WardenCargo.Read(data);
			var item = SelectPotion(cargo);
			if (item == null) { data.Set(OrderKey, ""); return; }
			var unit = item.Clone();
			unit.m_stack = 1;
			string encoded = WardenCargo.EncodeItem(unit);
			if (encoded == null) { data.Set(OrderKey, ""); return; }
			if (item.m_stack == 1) cargo.RemoveItem(item);
			else item.m_stack--;
			if (!WardenCargo.Write(data, cargo)) return;
			data.Set(EscrowKey, encoded);
			ZDOMan.instance.ForceSendZDO(data.m_uid);
			ReportPayment(data);
		}

		internal static void ReportPayment(ZDO worker)
		{
			if (worker?.IsOwner() != true || !Paid(worker) || ReadOrder(worker) is not Plan plan) return;
			var state = cached.GetOrCreateValue(worker);
			double now = Time.unscaledTimeAsDouble;
			if (now < state.NextReport) return;
			state.NextReport = now + 1.5d;
			SendHost(PaidRpc, worker.m_uid, plan.Ticket);
		}

		private static bool RefundPotion(ZDO worker, ItemDrop.ItemData item)
		{
			var cargo = WardenCargo.Read(worker);
			if (cargo != null && cargo.AddItem(item.Clone()) && cargo.GetAllItems().Count <= WardenCargo.OwnerCapacity(worker)
				&& WardenCargo.Write(worker, cargo)) return true;
			return ItemDrop.DropItem(item, 1, worker.GetPosition() + Vector3.up * 0.6f, Quaternion.identity);
		}
	}
}
