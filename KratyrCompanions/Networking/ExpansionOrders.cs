using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class LeadershipAbilities
	{
		private static readonly int TacticalUntil = "KC.Leadership.TacticUntil".GetStableHashCode();
		private static readonly int TacticalRank = "KC.Leadership.TacticRank".GetStableHashCode();
		// Rank zero identifies the unranked Target order. Only Focus Fire has a positive rank and an enemy.
		private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MonsterAI,TargetPursuit> pursuit=new();
		private static readonly string[] Alternatives={"KC.Target.Second","KC.Target.Third"};
		private const string FocusTarget = "KC.Leadership.FocusTarget";
		private const string TacticalActor = "KC.Leadership.TacticHandler";
		internal const string ReassuredUntil = "KC.Console.Until";

		internal static void ClearTacticalFocus(ZDO data)
		{
			if (data.GetLong(TacticalUntil) != 0 && data.IsOwner()) data.Set(TacticalUntil, 0L);
		}

		internal static bool HasDirective(ZDO data)
		{
			if (data == null || data.GetLong(TacticalUntil) == 0) return false;
			int rank = data.GetInt(TacticalRank);
			if (rank==0) return data.GetZDOID(FocusTarget)!=ZDOID.None &&
				CompanionDeadlines.ActiveEnd(data,TacticalUntil,Loyalty.Now,TargetPursuit.Duration,Loyalty.LastUpdate(data))>0;
			long cap = (data.GetZDOID(FocusTarget) == ZDOID.None ? 19L : 29L) + rank;
			return rank is >= 1 and <= 10 && CompanionDeadlines.ActiveEnd(data, TacticalUntil,
				Loyalty.Now, cap, Loyalty.LastUpdate(data)) > 0;
		}

		internal static bool Regrouping(ZDO data) => HasDirective(data)
			&& data.GetZDOID(FocusTarget) == ZDOID.None && data.GetLong(TacticalActor) == data.GetLong(CompanionState.ControllerKey);

		// BaseAI.IsEnemy is itself patched to call CanEngage. A direct order has to
		// validate its own hostile target without re-entering stance selection.
		private static bool CanFocus(Character body, ZDO data, Character enemy) =>
			body && enemy && body != enemy && CompanionNetwork.CanAttackTactically
			&& (CombatMode)data.GetLong(CompanionState.CombatKey) != CombatMode.Passive
			&& BehaviorPatches.IsWildCombatTarget(enemy, GameAccess.Data(enemy))
			&& !BehaviorPatches.IgnoresTarget(data, enemy)
			&& StaffEnemies.InReach(body.transform.position, enemy.transform.position);

		private static bool DirectsCombat(ZDO data,long actor) =>
			data.GetLong(ZDOVars.s_user)==0 ? actor==data.GetLong(CompanionState.ControllerKey)
				: CompanionNetwork.RiderCanCommand(data,actor) && (data.GetLong(CompanionState.ControllerKey)==0
					|| data.GetLong(CompanionState.ControllerKey)==actor);

		internal static int FocusRank(ZDO data)
		{
			if (data==null || data.GetLong(TacticalUntil)==0 || data.GetInt(TacticalRank)<=0 || data.GetLong(TacticalActor)==0 ||
				data.GetZDOID(FocusTarget)==ZDOID.None || !HasDirective(data) ||
				!DirectsCombat(data,data.GetLong(TacticalActor))) return 0;
			return data.GetInt(TacticalRank);
		}

		internal static bool TacticalTarget(MonsterAI ai, ZDO data, out Character target)
		{
			target = null;
			if (!HasDirective(data)) return false;
			long actor = data.GetLong(TacticalActor);
			if (actor == 0 || !DirectsCombat(data,actor) || !CompanionNetwork.CanUseAbilities
				|| !GameAccess.IsCompanion(data) || AbilityEffects.FearActive(data) || Holding(data)
				|| CompanionMood.Current(data) != CreatureMood.Normal || CompanionFading.Blocking(data)
				|| data.GetLong(CompanionState.BorrowerKey) != 0 && !LoanHandler(data, actor)
				|| data.GetLong(CompanionState.LostKey) != 0 || data.GetLong(CompanionState.AwaitingSlotKey) != 0)
			{ ClearTacticalFocus(data); return false; }
			var id = data.GetZDOID(FocusTarget);
			if (id == ZDOID.None) return true;
			var obj = GameAccess.Instance(id);
			var enemy = obj ? obj.GetComponent<Character>() : null;
			var body=ai.GetComponent<Character>();
			bool simple=data.GetInt(TacticalRank)==0;
			if (!CanFocus(body,data,enemy))
			{
				if (!simple || !data.IsOwner()) { ClearTacticalFocus(data); return false; }
				// Stay inside the original time window. Never acquire an unmarked replacement.
				enemy=null;
				float best=float.PositiveInfinity;
				foreach (var key in Alternatives)
				{
					var other=data.GetZDOID(key);
					if (other==ZDOID.None || other==id) continue;
					var candidate=GameAccess.Instance(other)?.GetComponent<Character>();
					if (!CanFocus(body,data,candidate)) continue;
					float distance=(body.transform.position-candidate.transform.position).sqrMagnitude;
					if (distance<best) { enemy=candidate; best=distance; }
				}
				if (!enemy) { ClearTacticalFocus(data); return false; }
				data.Set(FocusTarget,enemy.GetZDOID());
				pursuit.Remove(ai);
			}
			if (simple && data.IsOwner())
			{
				var run=pursuit.GetValue(ai,NewPursuit);
				if (!run.Due(Time.time)) { target=enemy; return true; }
				float gap=Vector3.Distance(body.transform.position,enemy.transform.position)-body.GetRadius()-enemy.GetRadius();
				if (!run.Continue(Time.time,gap,body.InAttack()))
				{
					ClearTacticalFocus(data);
					return false;
				}
			}
			target = enemy;
			return true;
		}

		private static TargetPursuit NewPursuit(MonsterAI _) => new TargetPursuit();

		private static bool ApplyExpansionOrder(CompanionAbility ability,ZDO data,ZDO payer,ZDOID[] enemies,int rank)
		{
			long actor=GameAccess.PlayerId(payer);
			var obj=GameAccess.Instance(data.m_uid);
			var body=obj ? obj.GetComponent<Character>() : null;
			var handler=GameAccess.FindPlayer(actor);
			if (!body || !handler || handler.IsDead() || rank is < 1 or > 10) return false;

			if (Loyalty.RefusesFollow(data) || AbilityEffects.FearActive(data) || CompanionMood.Current(data) != CreatureMood.Normal
				|| data.GetLong(CompanionState.AwaitingSlotKey) != 0 || body.IsDead() || body.IsTeleporting()) return false;
			bool simple=ability==CompanionAbility.Target;
			bool directed=simple || ability==CompanionAbility.FocusFire;
			if (directed && (enemies==null || enemies.Length==0)) return false;
			var enemy=directed ? StaffEnemies.Nearest(enemies,ability,payer.GetPosition(),data) : null;
			if(directed)
			{
				var target=enemy==null ? null : GameAccess.Instance(enemy.m_uid)?.GetComponent<Character>();
				if (!CanFocus(body, data, target)) return false;
			}
			if(body.GetBaseAI() is not MonsterAI ai) return false;
			if (data.GetLong(ZDOVars.s_user)!=0 && (!directed || !DirectsCombat(data,actor)
				|| KratyrTamingIntegration.RiderAutomatic?.Invoke(ai,true)!=true)) return false;
			CompanionActivity.Interrupt(data);
			if(Holding(data,actor)) ApplyHold(data,actor,true);
			CompanionNetwork.ClearAssignedTasks(data);
			CompanionNetwork.CancelStaffTravel(data);
			data.Set(TacticalActor,actor);
			if (simple)
			{
				pursuit.Remove(ai);
				int index=0;
				foreach (var candidate in enemies)
					if (candidate!=enemy.m_uid && index<Alternatives.Length) data.Set(Alternatives[index++],candidate);
				while (index<Alternatives.Length) data.Set(Alternatives[index++],ZDOID.None);
			}
			data.Set(TacticalRank,simple ? 0 : rank);
			data.Set(FocusTarget,enemy?.m_uid ?? ZDOID.None);
			data.Set(TacticalUntil,Loyalty.Now+(simple ? TargetPursuit.Duration : (enemy==null ? 20 : 30)+rank-1));
			if(enemy==null) { BehaviorPatches.ClearTargets(ai); ai.SetFollowTarget(handler.gameObject); }
			return true;
		}
	}
}
