using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class LeadershipAbilities
	{
		private static readonly int TacticalUntil = "KC.Leadership.TacticUntil".GetStableHashCode();
		private static readonly int TacticalRank = "KC.Leadership.TacticRank".GetStableHashCode();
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

		internal static bool TacticalTarget(MonsterAI ai, ZDO data, out Character target)
		{
			target = null;
			if (!HasDirective(data)) return false;
			long actor = data.GetLong(TacticalActor);
			if (actor == 0 || actor != data.GetLong(CompanionState.ControllerKey) || !CompanionNetwork.CanUseAbilities
				|| !GameAccess.IsCompanion(data) || AbilityEffects.FearActive(data) || Holding(data)
				|| CompanionMood.Current(data) != CreatureMood.Normal || CompanionFading.Blocking(data)
				|| data.GetLong(ZDOVars.s_user) != 0 || data.GetLong(CompanionState.BorrowerKey) != 0
				|| data.GetLong(CompanionState.LostKey) != 0 || data.GetLong(CompanionState.AwaitingSlotKey) != 0)
			{ ClearTacticalFocus(data); return false; }
			var id = data.GetZDOID(FocusTarget);
			if (id == ZDOID.None) return true;
			var obj = GameAccess.Instance(id);
			var enemy = obj ? obj.GetComponent<Character>() : null;
			if (!CanFocus(ai.GetComponent<Character>(), data, enemy)) { ClearTacticalFocus(data); return false; }
			target = enemy;
			return true;
		}

		private static bool ApplyExpansionOrder(CompanionAbility ability,ZDO data,ZDO payer,ZDOID[] enemies,int rank)
		{
			long actor=GameAccess.PlayerId(payer);
			var obj=GameAccess.Instance(data.m_uid);
			var body=obj ? obj.GetComponent<Character>() : null;
			var handler=GameAccess.FindPlayer(actor);
			if (!body || !handler || handler.IsDead() || rank is < 1 or > 10) return false;

			if (Loyalty.RefusesFollow(data) || AbilityEffects.FearActive(data) || CompanionMood.Current(data) != CreatureMood.Normal
				|| data.GetLong(CompanionState.AwaitingSlotKey) != 0 || body.IsDead() || body.IsTeleporting()) return false;
			var enemy=ability==CompanionAbility.FocusFire ? StaffEnemies.Nearest(enemies,ability,payer.GetPosition(),data) : null;
			if(ability==CompanionAbility.FocusFire)
			{
				var target=enemy==null ? null : GameAccess.Instance(enemy.m_uid)?.GetComponent<Character>();
				if (!CanFocus(body, data, target)) return false;
			}
			if(body.GetBaseAI() is not MonsterAI ai) return false;
			CompanionActivity.Interrupt(data);
			if(Holding(data,actor)) ApplyHold(data,actor,true);
			CompanionNetwork.ClearAssignedTasks(data);
			CompanionNetwork.CancelStaffTravel(data);
			data.Set(TacticalActor,actor);
			data.Set(TacticalRank,rank);
			data.Set(FocusTarget,enemy?.m_uid ?? ZDOID.None);
			data.Set(TacticalUntil,Loyalty.Now+(enemy==null ? 20 : 30)+rank-1);
			if(enemy==null) { BehaviorPatches.ClearTargets(ai); ai.SetFollowTarget(handler.gameObject); }
			return true;
		}
	}
}
