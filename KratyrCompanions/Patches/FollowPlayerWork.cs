using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class AbilityWork
	{
		private const string SettingRpc = "KC_FollowWorkSetting_v1";
		private const string HandlerKey = "KC.FollowWork.Handler", HitTarget = "KC.FollowWork.Target",
			HitSection = "KC.FollowWork.Section", HitTime = "KC.FollowWork.Time";
		private const int InterestSeconds = 8;
		private static readonly List<Character> nearbyWorkers = new List<Character>();
		private static readonly ConditionalWeakTable<MonsterAI, AssistClock> assistClocks = new();
		private sealed class AssistClock { internal float NextStrike, NextCheck, WorkingUntil; internal int Rank; internal long Handler; internal ZDOID Target; }

		internal static void InstallFollowWork(Harmony harmony)
		{
			var hook = new HarmonyMethod(typeof(AbilityWork), nameof(RecordPlayerWork));
			foreach (var type in new[] { typeof(TreeBase), typeof(TreeLog), typeof(MineRock), typeof(MineRock5), typeof(Destructible), typeof(WearNTear) })
				harmony.Patch(AccessTools.DeclaredMethod(type, "Damage", new[] { typeof(HitData) }), prefix: hook);
		}

		internal static void RegisterFollowWork(ZRoutedRpc rpc)
			=> rpc.Register<ZDOID, ZDOID, bool>(SettingRpc, ReceiveFollowWork);

		internal static bool EnabledForHandler(ZDO worker) => worker.GetLong(HandlerKey) != 0L;
		internal static bool EnabledFor(ZDO worker, long actor) => actor != 0L && worker.GetLong(HandlerKey) == actor;

		internal static bool MayConfigure(Player player, ZDO worker, Construct golem)
		{
			if (!player || player.IsDead() || worker == null || CompanionFading.Blocking(worker)) return false;
			long actor = player.GetPlayerID();
			var state = golem ? Construct.State(worker) : CompanionState.Read(worker, readNames: false);
			if ((state.Borrower != 0 ? state.Borrower : state.Owner) != actor) return false;
			return golem ? golem.CanOrder(player) && (golem.ActiveSlot(ModuleKind.Logging) >= 0 || golem.ActiveSlot(ModuleKind.Excavation) >= 0)
				: GameAccess.Tamed(worker) && Specializations.Classify(worker) == CompanionKind.Enemy
					&& CompanionAbilities.Rank(GameAccess.Data(player), CompanionAbility.WorkDetail) > 0;
		}

		internal static void SetFollowWork(Player player, ZDO worker, bool enable)
		{
			if (worker.GetOwner() != 0L)
				ZRoutedRpc.instance.InvokeRoutedRPC(worker.GetOwner(), SettingRpc, player.GetZDOID(), worker.m_uid, enable);
		}

		private static void ReceiveFollowWork(long sender, ZDOID playerId, ZDOID workerId, bool enable)
		{
			var player = GameAccess.Instance(playerId)?.GetComponent<Player>();
			var instance = GameAccess.Instance(workerId);
			var worker = ZDOMan.instance.GetZDO(workerId);
			if (!CompanionNetwork.CanUseAbilities || !player || GameAccess.Data(player)?.GetOwner() != sender
				|| !instance || worker?.IsOwner() != true || !MayConfigure(player, worker, instance.GetComponent<Construct>())) return;
			float range = CompanionNetwork.CommandRangeFor(Leadership.Level(GameAccess.Data(player)), worker, player.GetPlayerID());
			if ((instance.transform.position - player.transform.position).sqrMagnitude > range * range) return;
			worker.Set(HandlerKey, enable ? player.GetPlayerID() : 0L);
			ZDOMan.instance.ForceSendZDO(workerId);
		}

		private static void RecordPlayerWork(Component __instance, HitData __0)
		{
			var player = Player.m_localPlayer;
			if (!Plugin.Active || !Available || !player || __0 == null || __0.m_attacker != player.GetZDOID()
				|| (__0.m_damage.m_chop <= 0f && __0.m_damage.m_pickaxe <= 0f) || !CompanionNetwork.CanUseAbilities) return;
			var resource = Resource(__instance.gameObject);
			if (resource != __instance || resource.GetComponentInParent<Piece>() && !(resource.GetComponent<Plant>())) return;
			var view = resource.GetComponentInParent<ZNetView>();
			if (!view || !view.IsValid()) return;
			bool wood = resource is TreeBase or TreeLog || resource is Destructible or WearNTear && ClassifySmall(resource.gameObject) != SmallResource.Stone;
			if ((wood ? __0.m_damage.m_chop : __0.m_damage.m_pickaxe) <= 0f) return;
			var parts = colliders.GetValue(resource, ResourceParts);
			int section = Array.IndexOf(parts, __0.m_hitCollider);
			if (section < 0 && resource is (MineRock or MineRock5)) return;
			var record = GameAccess.Data(player);
			if (record == null || !record.IsOwner()) return;
			long now = Loyalty.Now;
			var id = view.GetZDO().m_uid;
			if (record.GetZDOID(HitTarget) == id && record.GetInt(HitSection, -1) == section && record.GetLong(HitTime) == now) return;
			nearbyWorkers.Clear();
			Character.GetCharactersInRange(player.transform.position, CompanionNetwork.WorkRange, nearbyWorkers);
			bool interested = false;
			foreach (var candidate in nearbyWorkers)
				if (GameAccess.Data(candidate) is ZDO worker && EnabledFor(worker, player.GetPlayerID())) { interested = true; break; }
			nearbyWorkers.Clear();
			if (!interested) return;
			record.Set(HitTarget, id);
			record.Set(HitSection, section);
			record.Set(HitTime, now);
		}

		internal static bool Assisting(MonsterAI ai) => assistClocks.TryGetValue(ai,out var clock) && clock.WorkingUntil > Time.time;
		internal static void Assist(MonsterAI ai, ZDO worker, float dt)
		{
			var followed = ai.GetFollowTarget();
			if (!CompanionNetwork.CanUseAbilities || !followed || !followed.TryGetComponent<Player>(out var player)
				|| !EnabledFor(worker, player.GetPlayerID()) || player.IsDead() || player.IsTeleporting()) return;
			var record = GameAccess.Data(player);
			if (record == null) return;
			long age = Loyalty.Now - record.GetLong(HitTime);
			if (age < 0 || age >= InterestSeconds || (player.transform.position - ai.transform.position).sqrMagnitude > CompanionNetwork.WorkRange * CompanionNetwork.WorkRange) return;
			var id = record.GetZDOID(HitTarget);
			if (id == ZDOID.None || ai.IsSleeping() || BehaviorPatches.HasCombatTarget(ai) || BehaviorPatches.HasRecentThreat(worker)
				|| CompanionNetwork.TacticEnd(worker) > 0 || CompanionNetwork.HasStationOrder(worker) || CompanionNetwork.StaffGroundActive(worker)
				|| LeadershipAbilities.Holding(worker) || CompanionFading.Blocking(worker) || GameAccess.Tame(ai)?.HaveRider() == true
				|| FollowerRetreat.Current(worker, Loyalty.Now) != RetreatReason.None || GolemDuty.HasTask(ai, worker)) return;
			var creature = ai.GetComponent<Character>();
			if (!creature || creature.IsDead() || creature.InAttack() || creature.IsStaggering()) return;
			var golem = ai.GetComponent<Construct>();
			long actor = player.GetPlayerID();
			if (golem ? golem.BusyForFollowWork || Construct.State(worker).Controller != actor : !GolemDuty.Handler(worker, actor)) return;
			var clock = assistClocks.GetOrCreateValue(ai);
			if (Time.time >= clock.NextCheck || clock.Handler != actor || clock.Target != id)
			{
				clock.Handler = actor;
				clock.Target = id;
				clock.Rank = golem ? 1 : CompanionAbilities.Rank(record, CompanionAbility.WorkDetail);
				if (clock.Rank > 0 && !TryTarget(worker, id, actor, player.transform.position, clock.Rank, out _)) clock.Rank = 0;
				clock.NextCheck = Time.time + 0.5f;
			}
			if (clock.Rank <= 0) return;
			if (Update(ai, creature, worker, id, actor, player.transform.position, dt, clock.Rank,
				Time.time >= clock.NextStrike, CompanionNetwork.WorkRange, out bool struck, record.GetInt(HitSection, -1)))
			{
				clock.WorkingUntil = Time.time + 1f;
				if (struck) clock.NextStrike = Time.time + CreatureTrainingRecord.WorkInterval(2f, CreatureTraining.Ingenuity(worker));
			}
		}
	}
}
