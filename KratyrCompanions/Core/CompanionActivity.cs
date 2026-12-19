using System;
using System.Runtime.CompilerServices;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{

	internal static class CompanionActivity
	{
		private static readonly int Since = "KC.Activity.SleepSince".GetStableHashCode();
		private static readonly int OrderedBy = "KC.Activity.SleepOrder".GetStableHashCode();
		private static readonly int OptOut = "KC.Activity.NoAutomaticSleep".GetStableHashCode();
		private const string Preference = "KC.Activity.Preference", ApplyPreference = "KC.Activity.ApplyPreference";
		internal static int SettleAfter = 60, SleepAfter = 300, MinimumAwake = 90;

		private sealed class Session
		{
			internal Character Body;
			internal Tameable Tame;
			internal Construct Construct;
			internal bool CheckedPose, Eligible;
			internal ZSyncAnimation Pose;
			internal bool Eats, ResumePose, AlreadyHungry;
			internal ZDOID Id;
			internal ushort OwnerRevision;
			internal ActivityStage Stage;
			internal float IdleSince, Next, AwakeUntil;
			internal Vector3 Bed;
		}
		private static readonly ConditionalWeakTable<MonsterAI, Session> sessions = new();
		internal static long Started(ZDO data) => data?.GetLong(Since) ?? 0;
		internal static bool Automatic(ZDO data) => data != null && !data.GetBool(OptOut);
		internal static bool Commanded(ZDO data) => data.GetLong(OrderedBy) != 0;
		internal static bool SleepRequested(ZDO data) => Started(data) > 0 || (data?.GetLong(OrderedBy) ?? 0) != 0;

		internal static void Interrupt(ZDO data)
		{
			if (data?.IsOwner() != true) return;
			bool hadSleep = SleepRequested(data);
			if (data.GetLong(OrderedBy) != 0) data.Set(OrderedBy, 0L);
			if (Started(data) != 0) data.Set(Since, 0L);
			var obj = GameAccess.Instance(data.m_uid);
			if (obj && obj.TryGetComponent<MonsterAI>(out var ai) && sessions.TryGetValue(ai, out var state))
			{
				if (hadSleep) Pose(state, ai.IsSleeping());
				Reset(state, Time.time);
			}
		}
		private static readonly int SleepingParameter = Animator.StringToHash("sleeping");
		private static void Pose(Session s, bool asleep)
		{
			if (!s.Body || s.Construct) return;
			if (!s.CheckedPose)
			{
				s.CheckedPose = true;
				var sync = s.Body.GetZAnim();
				var animator = sync ? sync.GetComponent<Animator>() : null;
				if (animator && animator.runtimeAnimatorController)
					for (int i = 0; i < animator.parameterCount; i++)
					{
						var parameter = animator.GetParameter(i);
						if (parameter.nameHash == SleepingParameter && parameter.type == AnimatorControllerParameterType.Bool)
						{ s.Pose = sync; break; }
					}
			}
			if (s.Pose) s.Pose.SetBool(SleepingParameter, asleep);
		}
		private static void Reset(Session s, float now)
		{
			s.Stage = ActivityStage.Active;
			s.ResumePose = false;
			s.IdleSince = now;
			s.AwakeUntil = now + MinimumAwake;
			s.Next = now;
		}
		internal static bool Command(ZDO data, long actor, bool wake, out SleepBlock reason)
		{
			reason = SleepBlock.Unavailable;
			if (wake) { Interrupt(data); return true; }
			var obj = GameAccess.Instance(data.m_uid);
			if (!obj || !obj.TryGetComponent<MonsterAI>(out var ai)) return false;
			if (data.GetLong(OrderedBy) != actor) data.Set(OrderedBy, actor);
			if (sessions.TryGetValue(ai, out var s)) s.Next = 0;
			if (Tick(ai,data,true,out reason)) return true;
			Interrupt(data);
			return false;
		}
		internal static void Register(ZRoutedRpc rpc)
		{
			rpc.Register<ZDOID,bool>(Preference, ReceivePreference);
			rpc.Register<ZDOID,ZDOID,bool>(ApplyPreference, ReceivePreferenceApply);
		}
		internal static void SetAutomatic(ZDO data, bool enabled)
		{
			if (CompanionNetwork.IsHost) Forward(GameAccess.Data(Player.m_localPlayer), data, enabled);
			else if (ZNet.instance.GetServerPeer() is ZNetPeer host)
				ZRoutedRpc.instance.InvokeRoutedRPC(host.m_uid, Preference, data.m_uid, enabled);
		}
		private static void ReceivePreference(long sender, ZDOID id, bool enabled)
		{
			if (!CompanionNetwork.IsHost || ZNet.instance.GetPeer(sender) is not ZNetPeer peer || !peer.IsReady()) return;
			var player = ZDOMan.instance.GetZDO(peer.m_characterID);
			if (player?.GetOwner() == sender) Forward(player, ZDOMan.instance.GetZDO(id), enabled);
		}
		private static bool Allowed(ZDO player, ZDO data) => player != null && data != null && !player.GetBool(ZDOVars.s_dead)
			&& LeadershipAbilities.BlockOrder(player, data, CompanionAbility.Sleep, false) == null;
		private static void Forward(ZDO player, ZDO data, bool enabled)
		{
			if (Allowed(player, data) && data.GetOwner() != 0)
				ZRoutedRpc.instance.InvokeRoutedRPC(data.GetOwner(), ApplyPreference, player.m_uid, data.m_uid, enabled);
		}
		private static void ReceivePreferenceApply(long sender, ZDOID player, ZDOID id, bool enabled)
		{
			if (CompanionNetwork.IsHost ? sender != ZNet.GetUID() : sender != ZNet.instance.GetServerPeer()?.m_uid) return;
			var data = ZDOMan.instance.GetZDO(id);
			if (data?.IsOwner() != true || !Allowed(ZDOMan.instance.GetZDO(player), data) || Automatic(data) == enabled) return;
			data.Set(OptOut, !enabled);
			if (!enabled && data.GetLong(OrderedBy) == 0) Interrupt(data);
		}
		internal static void Relinquish(MonsterAI ai)
		{
			if (sessions.TryGetValue(ai,out _)) sessions.Remove(ai);
		}
		// Reuse a small spatial index across all sleepers. Cells only shortlist candidates.
		// The final distance and threat checks use live state, including the attacker's stance.
		private static readonly Dictionary<(int X, int Z), List<Character>> threats = new();
		private static readonly Stack<List<Character>> freeCells = new();
		private static float refreshCandidates;
		private static (int X, int Z) Cell(Vector3 p) => (Mathf.FloorToInt(p.x / 16f), Mathf.FloorToInt(p.z / 16f));
		internal static void Clear()
		{
			threats.Clear();
			freeCells.Clear();
			refreshCandidates = 0;
		}
		private static bool NearbyThreat(Session s, float now)
		{
			if (now >= refreshCandidates || refreshCandidates > now + 1)
			{
				refreshCandidates = now + 1;
				foreach (var previous in threats.Values) { previous.Clear(); freeCells.Push(previous); }
				threats.Clear();
				foreach (var candidate in Character.GetAllCharacters())
				{
					if (!candidate || candidate.IsPlayer() || candidate.IsDead()
						|| !BehaviorPatches.IsWildCombatTarget(candidate, GameAccess.Data(candidate))) continue;
					var key = Cell(candidate.transform.position);
					if (!threats.TryGetValue(key, out var cell))
						threats.Add(key, cell = freeCells.Count > 0 ? freeCells.Pop() : new List<Character>());
					cell.Add(candidate);
				}
			}
			var center = Cell(s.Body.transform.position);
			for (int x = center.X - 1; x <= center.X + 1; x++)
				for (int z = center.Z - 1; z <= center.Z + 1; z++)
				{
					if (!threats.TryGetValue((x,z), out var cell)) continue;
					foreach (var other in cell)
						if (other && other != s.Body && (other.transform.position - s.Body.transform.position).sqrMagnitude <= 64f
							&& DynamicEpisodes.ValidThreat(s.Body, other)) return true;
				}
			return false;
		}
		internal static bool Settled(BaseAI ai, ZDO data) => ai is MonsterAI brain && sessions.TryGetValue(brain,out var s)
			&& s.Id == data.m_uid && s.Stage == ActivityStage.Settled;
		internal static bool SuppressMovement(BaseAI brain, ZDO data) =>
			brain is MonsterAI ai && sessions.TryGetValue(ai, out var s) && s.Id == data.m_uid
			&& s.Stage == ActivityStage.Sleeping && Started(data) > 0 && !ai.IsAlerted() && !BehaviorPatches.HasCombatTarget(ai);
		private static bool ImmediateDanger(MonsterAI ai, Session s) =>
			!s.Body || ai.IsAlerted() || BehaviorPatches.HasCombatTarget(ai) || s.Body.InAttack() || s.Body.IsDead()
			|| !s.Body.IsOnGround() || s.Body.IsFlying() || s.Body.IsSwimming() || s.Body.InLava()
			|| s.Body.IsTeleporting() || s.Body.IsStaggering() || (s.Stage == ActivityStage.Sleeping
			&& (s.Body.transform.position - s.Bed).sqrMagnitude > 2.25f);

		private static readonly int Burning = "Burning".GetStableHashCode(), Poison = "Poison".GetStableHashCode(), Smoke = "Smoke".GetStableHashCode();
		private static bool Hazard(Character body)
		{
			var effects = body.GetSEMan();
			return effects != null && (effects.HaveStatusEffect(Burning) || effects.HaveStatusEffect(Poison) || effects.HaveStatusEffect(Smoke));
		}

		internal static bool Tick(MonsterAI ai, ZDO data) => Tick(ai,data,false,out _);
		private static bool Tick(MonsterAI ai, ZDO data, bool issuing, out SleepBlock reason)
		{
			reason = SleepBlock.Unavailable;
			float now = Time.time;
			if (!sessions.TryGetValue(ai, out var s) || s.Id != data.m_uid || s.OwnerRevision != data.OwnerRevision)
			{
				sessions.Remove(ai);
				s = new Session { Body = ai.GetComponent<Character>(), Tame = GameAccess.Tame(ai), Construct = ai.GetComponent<Construct>(), Id = data.m_uid, OwnerRevision = data.OwnerRevision,
					Eats = CompanionTemperament.CanEat(ai), IdleSince = now, Next = now };
				sessions.Add(ai, s);
				// Revalidate the bed locally on load or takeover. A previous owner's transform is never a movement gate.
				if (Started(data) > 0 && s.Body)
				{
					s.Stage = ActivityStage.Sleeping; s.Bed = s.Body.transform.position; s.ResumePose = true;
				}
				s.Eligible = Construct.Valid(data) || GameAccess.IsPlayerSummon(data) || GameAccess.Eligible(data);
			}
			if (!s.Eligible) { if (SleepRequested(data)) Interrupt(data); return false; }
			bool asleep = s.Stage == ActivityStage.Sleeping;
			if (asleep && (Started(data) == 0 || ImmediateDanger(ai, s)))
			{
				reason = SleepBlock.Danger;
				Interrupt(data); return false;
			}
			if (now < s.Next) return asleep;
			s.Next = now + 1f + (data.m_uid.ID % 17) * .045f;
			long order = data.GetLong(OrderedBy);
			if (order == 0 && (!Automatic(data) || ai.GetFollowTarget() || data.GetLong(CompanionState.ControllerKey) != 0))
			{
				if (asleep) Interrupt(data);
				s.Stage = ActivityStage.Active; s.IdleSince = now;
				return false;
			}
			bool commanded = order != 0;
			bool hungry = s.Tame && s.Eats && s.Tame.IsHungry();
			if (issuing || s.ResumePose) s.AlreadyHungry = hungry && commanded;
			if (!hungry) s.AlreadyHungry = false;
			if (ImmediateDanger(ai,s) || Hazard(s.Body) || CompanionFading.Blocking(data)) reason = SleepBlock.Danger;
			else if (BehaviorPatches.RecentlyThreatened(data) || FollowerRetreat.Current(data,Loyalty.Now) != RetreatReason.None
				|| AbilityEffects.FearActive(data) || LeadershipAbilities.EnrageRank(data)>0) reason = SleepBlock.Threat;
			else if (s.Tame && s.Tame.HaveRider()) reason = SleepBlock.Rider;
			else if (ActivityRules.NeedsFoodWake(commanded,hungry,s.AlreadyHungry,hungry && DynamicEpisodes.CurrentFood(ai))) reason = SleepBlock.Food;
			else if (data.GetLong(CompanionState.LostKey)!=0 || data.GetLong(CompanionState.AwaitingSlotKey)!=0
				|| (data.GetLong(CompanionState.BorrowerKey) != 0
					? !commanded || !LeadershipAbilities.LoanHandler(data, order)
					: commanded && !LeadershipAbilities.UnclaimedCommand(data,order) && order !=
						(GameAccess.IsSummon(data) ? GameAccess.SummonerId(data) : data.GetLong(CompanionState.OwnerKey)))) reason = SleepBlock.Unavailable;
			else if (LeadershipAbilities.GuardianRank(data)>0 || CompanionNetwork.HasStationOrder(data) || CompanionNetwork.StaffGroundActive(data)
				|| CompanionNetwork.TacticEnd(data)>0 || s.Construct && s.Construct.BusyForFollowWork || WardenCargo.Collecting(ai)
				|| WardenRevivalDuty.Active(data) || GolemDuty.HasTask(ai,data) || AbilityWork.Assisting(ai)
				|| !commanded && (LeadershipAbilities.Holding(data) || WardenRevivalDuty.Automatic(data) || GolemDuty.MaintenanceEnabled(data)
					|| AbilityWork.EnabledForHandler(data) || (CombatMode)data.GetLong(CompanionState.CombatKey) is CombatMode.Guard or CombatMode.GuardFollowers))
				reason = SleepBlock.Duty;
			else if (CompanionMood.Current(data)!=CreatureMood.Normal) reason = SleepBlock.Episode;
			else reason = SleepBlock.None;
			if (reason != SleepBlock.None)
			{
				if (SleepRequested(data)) Interrupt(data);
				s.Stage = ActivityStage.Active; s.IdleSince = now;
				return false;
			}
			if (asleep)
			{
				if (NearbyThreat(s,now)) { reason = SleepBlock.Threat; Interrupt(data); return false; }
				if (order == 0 && ActivityRules.Completed(Loyalty.Now, Started(data), SleepAfter)) { Interrupt(data); return false; }
				if (s.ResumePose) { Pose(s,true); s.ResumePose=false; ai.StopMoving(); }
				return true;
			}
			float idle = now - s.IdleSince;
			var stage = ActivityRules.IdleStage(idle,SettleAfter);
			if (s.Stage != stage && stage == ActivityStage.Settled) ai.StopMoving();
			s.Stage = stage;
			if (order == 0 && !ActivityRules.Ready(s.Stage,now,s.AwakeUntil,idle,SleepAfter*.65f)) return false;
			if (order == 0)
			{
				float threshold = SleepAfter;
				if (TamedProgression.ShadowSample(s.Body, data, out var axes, out _, out _))
				{
					int energy = TamedProgression.Observe(s.Body, data)?.Personality.Energy ?? 50;
					threshold = ActivityRules.Duration(SleepAfter,energy,axes.Stress,axes.Fatigue);
				}
				if (idle < threshold) return false;
			}
			if (NearbyThreat(s,now))
			{
				reason = SleepBlock.Threat; Interrupt(data); return false;
			}
			s.Stage = ActivityStage.Sleeping; s.Bed = s.Body.transform.position;
			if (Started(data) <= 0 || Started(data) > Loyalty.Now) data.Set(Since, Math.Max(1L, Loyalty.Now));
			Pose(s,true); ai.StopMoving();
			return true;
		}
	}
}
