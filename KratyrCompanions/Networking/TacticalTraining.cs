using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionNetwork
	{
		private static readonly int TrainingArrivalKey = "KratyrCompanions.TacticalTrainingUntil".GetStableHashCode();
		private static readonly int TacticalTrainingKey = "KratyrCompanions.TacticalTrainingAward".GetStableHashCode();

		internal static void TrainTacticalDiscipline(ZDO data)
		{
			long now = Loyalty.Now;
			if (data?.IsOwner() != true || data.GetLong(TacticalTrainingKey, 0L) > now || !CreatureTraining.Settings.Natural
				|| !CreatureTraining.EarnsExperience(data)) return;
			data.Set(TacticalTrainingKey, now + 60L);
			CreatureTraining.Award(data, 1.5f, TrainingActivity.Discipline);
		}

		private static void TrackTacticalArrival(Tameable tame, ZDO data, TacticalPlan plan)
		{
			var player = GameAccess.FindPlayer(plan.Actor);
			if (!player || !CreatureTraining.EarnsExperience(data) || !CreatureTraining.Settings.Natural) return;
			if (AtFollowDistance(tame.transform.position, player.transform.position, data))
			{
				if (plan.Order == TacticalOrder.Follow) TrainTacticalDiscipline(data);
				return;
			}
			data.Set(TrainingArrivalKey, Loyalty.Now + 30L);
		}

		private static void ClearTacticalArrival(ZDO data)
		{
			if (data.GetLong(TrainingArrivalKey, 0L) > 0L) data.Set(TrainingArrivalKey, 0L);
		}

		internal static void CheckTacticalArrival(MonsterAI ai, ZDO data)
		{
			long until = data.GetLong(TrainingArrivalKey, 0L);
			if (until == 0L) return;
			if (until <= Loyalty.Now || !CanUseTactics || CompanionFading.Blocking(data)
				|| data.GetLong(CompanionState.LostKey, 0L) != 0L)
			{
				ClearTacticalArrival(data);
				return;
			}
			if (CompanionMood.Current(data) != CreatureMood.Normal) return;
			var target = ai.GetFollowTarget();
			var handler = target ? target.GetComponent<Player>() : null;
			if (!handler || handler.IsDead() || handler.IsTeleporting()
				|| handler.GetPlayerID() != data.GetLong(CompanionState.ControllerKey, 0L)) return;
			if (!AtFollowDistance(ai.transform.position, handler.transform.position, data)) return;
			ClearTacticalArrival(data);
			TrainTacticalDiscipline(data);
		}

		private static bool AtFollowDistance(Vector3 creature, Vector3 handler, ZDO data)
		{
			float radius = TryBounds(out var bounds) ? Mathf.Max(3f, bounds.Effective(data.GetLong(CompanionState.DistanceKey, 0L)) / 100f + 1f) : 4f;
			return (creature - handler).sqrMagnitude <= radius * radius;
		}

		internal static void TrainTacticalAttack(MonsterAI ai, ZDO data, Character target)
		{
			if (!target || (TacticalOrder)data.GetInt(TacticKey, 0) != TacticalOrder.Attack
				|| data.GetZDOID(TacticTargetKey) != target.GetZDOID()
				|| data.GetLong(TacticalTrainingKey, 0L) > Loyalty.Now || CompanionMood.Current(data) != CreatureMood.Normal
				|| !TryActiveTactic(ai, data, out var ordered) || ordered != target) return;
			TrainTacticalDiscipline(data);
		}
	}
}
