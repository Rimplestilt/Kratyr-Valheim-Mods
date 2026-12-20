using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal sealed partial class Construct
	{
		private const string RepairKey = "KC_Construct.Repair";
		private const float ServiceTimeout = 8f;
		private static readonly Dictionary<ZDOID, (Player Player, string Fuel, bool Oil, System.Action Operation, float Expires)> pendingService =
			new Dictionary<ZDOID, (Player, string, bool, System.Action, float)>();
		private static readonly List<ZDOID> readyService = new List<ZDOID>();
		private float repairElapsed;
		private float lastServiceTime = float.NegativeInfinity;
		internal void LogService(string action)
		{
			lastServiceTime = Time.unscaledTime;
			Plugin.Log.LogInfo($"Golem service: {action}; {DisplayName(Data)} ({Data.m_uid}), local owner={Data.IsOwner()}, HP {Body.GetHealth():0.##}/{Body.GetMaxHealth():0.##}, condition (form/core/joints) {Integrity(Data)}.");
		}
		internal bool RecentService => Time.unscaledTime - lastServiceTime < RepairProgress.Duration + 5f;

		private const string RepairPowerKey = "KratyrCompanions.RepairPower";
		private static float RepairPower(long actor) => Warden.Support(actor) + .1f * Beastmaster.Strength(actor, Subclass.Mechanist);
		private static float RepairMultiplier(ZDO data, Specializations.Handling handling) =>
			CreatureTraining.HealingMultiplier(data) * (1f + handling[HandlingEffect.Recovery]);

		private const string RepairPaceKey = "KC_Construct.RepairPace";
		private const string RepairRankKey = "KC_Construct.HealingRank";
		private void StartRepairCycle(ZDO data, long actor, int rank = 1)
		{
			float power = RepairPower(actor);
			data.Set(RepairPowerKey, power);
			data.Set(RepairRankKey, rank);
			// The repair channel and its cooldown run together. Speed both clocks equally.
			data.Set(RepairPaceKey, 1f - CreatureTraining.Focus(data));
			CreatureTraining.PracticeCooldown(data);
			StoreRepair(data, RepairProgress.Start(Body.GetMaxHealth(), power, rank));
		}
		private RepairProgress ReadRepair(ZDO data)
		{
			if (data == null || !Body) return default;
			var saved = data.GetVec3(RepairKey, Vector3.zero);
			return RepairProgress.Restore(saved.x, saved.y, saved.z, Body.GetMaxHealth(), data.GetFloat(RepairPowerKey, 1f), data.GetInt(RepairRankKey, 1));
		}

		private static void StoreRepair(ZDO data, RepairProgress state) => data.Set(RepairKey, new Vector3(state.Seconds, state.RemainingHealth, state.Cooldown));

		internal (float Health, int Seconds) EstimatedRepair(Player player)
		{
			var data = Data;
			var state = ReadRepair(data);
			float pace = state.Active ? data.GetFloat(RepairPaceKey, 1f) : 1f - CreatureTraining.Focus(data);
			if (!state.Active) state = RepairProgress.Start(Body.GetMaxHealth(), RepairPower(player.GetPlayerID()), CompanionAbilities.LocalRank(CompanionAbility.Repair));
			float possible = state.RemainingHealth * RepairMultiplier(data, Specializations.BenefitsFor(data));
			float missing = Mathf.Max(0f, Body.GetMaxHealth() - Body.GetHealth());
			return (Mathf.Min(possible, missing), Mathf.CeilToInt(state.Seconds * pace));
		}

		internal string RepairEstimate(Player player)
		{
			var estimate = EstimatedRepair(player);
			return $"Est. {estimate.Health:0.#} HP over {estimate.Seconds}s";
		}

		internal string RepairStatus()
		{
			var state = ReadRepair(Data);
			if (state.Active) return $"$kc_artificer_repairing · {Mathf.CeilToInt(state.Seconds * Data.GetFloat(RepairPaceKey, 1f))}s";
			return state.Cooldown > 0f ? $"$kc_artificer_repair_cooldown · {Mathf.CeilToInt(state.Cooldown * Data.GetFloat(RepairPaceKey, 1f))}s" : "";
		}

		internal static Construct Find(ZDOID id)
		{
			var instance = GameAccess.Instance(id);
			return instance ? instance.GetComponent<Construct>() : null;
		}

		internal static string RepairBlock(Player player, Construct target, string fuel = null)
		{
			if (fuel == null && !CompanionNetwork.CanUseAbilities) return "$kc_artificer_abilities_disabled";
			var data = target ? target.Data : null;
			if (data == null || !target.CanOrder(player)) return "$kc_artificer_repair_target";
			if (pendingService.ContainsKey(data.m_uid)) return "Waiting for golem service control.";
			if (player.NoCostCheat()) return "$kc_artificer_repair_cost_required";
			string status = target.RepairStatus();
			if (status.Length != 0) return status;
			if (target.Body.GetHealth() >= target.Body.GetMaxHealth()) return "$kc_artificer_repair_full";
			return Fuel(player.GetInventory(), fuel) == null ? fuel == null ? "Carry resin or coal." : $"Carry one {fuel}." : null;
		}

		private static ItemDrop.ItemData FindMaterial(Inventory pack, string prefab) => pack.GetAllItems().Find(item => item.m_stack > 0 && Deployment.IsItem(item, prefab));
		private static ItemDrop.ItemData Fuel(Inventory pack, string fuel) => fuel == null
			? FindMaterial(pack, "Resin") ?? FindMaterial(pack, "Coal") : FindMaterial(pack, fuel);

		internal bool StartRepair(Player player) => Feed(player, null);

		internal bool Feed(Player player, string fuel) => RequestRepair(player, fuel, null);

		internal static void StartStaffRepair(Player player, ZDOID[] targets)
		{
			var remoteTargets = new List<ZDOID>();
			foreach (var id in targets)
			{
				var target = Find(id);
				if (target) target.RequestRepair(player, null, remoteTargets);
			}
			if (remoteTargets.Count > 0)
				CompanionNetwork.RequestStaffOrder(StaffOrder.Command, (int)Command.ConstructService, 0, remoteTargets.ToArray(), null);
		}

		private bool RequestRepair(Player player, string fuel, List<ZDOID> staffTargets)
		{
			if (!player || player != Player.m_localPlayer || fuel != null && fuel != "Resin" && fuel != "Coal") return false;
			string blocked = RepairBlock(player, this, fuel);
			if (blocked != null) { Deployment.Tell(player, blocked); return false; }
			var data = Data;
			if (data.IsOwner()) return BeginRepair(player, fuel);
			return QueueService(player, fuel, oil: false, staffTargets);
		}

		private bool QueueService(Player player, string fuel, bool oil, List<ZDOID> staffTargets = null, System.Action operation = null)
		{
			var data = Data;
			if (data == null || !CompanionNetwork.IsReady) { Plugin.Notify("Companion network not ready."); return false; }
			LogService("requesting control");
			pendingService.Add(data.m_uid, (player, fuel, oil, operation, Time.realtimeSinceStartup + ServiceTimeout));
			if (staffTargets != null) staffTargets.Add(data.m_uid);
			else CompanionNetwork.RequestConstructCommand(data, Command.ConstructService);
			return true;
		}

		internal static void UpdatePendingService()
		{
			if (pendingService.Count == 0) return;
			readyService.Clear();
			float now = Time.realtimeSinceStartup;
			foreach (var entry in pendingService)
			{
				var request = entry.Value;
				var target = Find(entry.Key);
				if (request.Player != Player.m_localPlayer || !target || target.Data?.IsOwner() == true || now >= request.Expires)
					readyService.Add(entry.Key);
			}
			foreach (var id in readyService)
			{
				var request = pendingService[id];
				pendingService.Remove(id);
				if (!request.Player || request.Player != Player.m_localPlayer) continue;
				var target = Find(id);
				if (now >= request.Expires || !target || target.Data?.IsOwner() != true)
				{
					Plugin.Notify("Could not obtain golem service control. Move closer and try again.");
					continue;
				}
				if (request.Operation != null) { request.Operation(); continue; }
				if (request.Oil) { target.RequestOil(request.Player); continue; }
				string blocked = RepairBlock(request.Player, target, request.Fuel);
				if (blocked != null) Deployment.Tell(request.Player, blocked);
				else target.BeginRepair(request.Player, request.Fuel);
			}
			readyService.Clear();
		}

		internal static void ClearPendingService()
		{
			pendingService.Clear();
			readyService.Clear();
		}

		private bool BeginRepair(Player player, string fuel)
		{
			var data = Data;
			if (data?.IsOwner() != true) return false;
			var repair = RepairProgress.Start(Body.GetMaxHealth());
			if (!repair.Active) return false;
			var pack = player.GetInventory();
			var stack = Fuel(pack, fuel);
			if (stack == null || !pack.RemoveItem(stack, 1)) { Deployment.Tell(player, "Carry resin or coal."); return false; }
			repairElapsed = 0f;
			StartRepairCycle(data, player.GetPlayerID(), CompanionAbilities.LocalRank(CompanionAbility.Repair));
			LogService("HP repair started");
			if (!CompanionNetwork.IsHost) ZDOMan.instance.ForceSendZDO(data.m_uid);
			Deployment.Tell(player, "$kc_artificer_repair_started");
			return true;
		}

		internal void UpdateRepair(float dt, bool repairOnly = false)
		{
			var player = Player.m_localPlayer;
			if (!ConstructFeature.Available || !Body || Body.IsDead()) return;
			repairElapsed += Mathf.Clamp(dt, 0f, 1f);
			if (repairElapsed < 1f) return;
			float elapsed = repairElapsed;
			repairElapsed = 0f;
			var data = Data;
			if (data?.IsOwner() != true || !Valid(data)) return;
			if (!repairOnly) TickOperations(data);
			TickAutoRepair(data);
			var current = ReadRepair(data);
			float health = Body.GetHealth();
			float maximum = Body.GetMaxHealth();
			if (!current.Busy)
			{
				if (repairOnly) return;
				float rate = ConstructFeature.PassiveHealing;
				if (rate > 0f && health > 0f && health < maximum && Time.time - lastDamageAt >= 12f
					&& !ai.IsAlerted() && !Body.InAttack())
				{
					float passive = Rules.PassiveTameHealing(maximum, elapsed, rate, 0f, 0f) * CreatureTraining.HealingMultiplier(data)
						* (1f + Specializations.BenefitsFor(data)[HandlingEffect.Recovery]);
					Body.SetHealth(Mathf.Min(maximum, health + passive));
				}
				return;
			}
			var handling = Specializations.BenefitsFor(data);
			float multiplier = RepairMultiplier(data, handling);
			var next = current.Advance(elapsed / Mathf.Clamp(data.GetFloat(RepairPaceKey, 1f), .85f, 1f), (maximum - health) / multiplier, out float healing);
			StoreRepair(data, next);
			if (health <= 0f || healing <= 0f) return;
			Body.SetHealth(Mathf.Min(maximum, health + healing * multiplier));
			float restored = Mathf.Max(0f, Body.GetHealth() - health);
			CreatureTraining.Recover(Body, data, restored, showHealing: true);
			long handler = State(data).Handler;
			Chronicle.Healing(handler, "artificer.repair_hp_restored", restored);
			if (handler != 0L) CompanionBond.Gain(data, State(data), handler, restored / maximum * 2f
				* (1f + handling[HandlingEffect.BondGain]), Loyalty.Now);
			if (player && player.GetPlayerID() == handler && !player.NoCostCheat())
				ConstructContent.AwardRepairExperience(player, restored);
		}
	}
}
