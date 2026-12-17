using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class StaffEnemies
	{
		internal static bool Supports(CompanionAbility ability) => CompanionNetwork.NeedsEnemy(ability)
			|| ability is CompanionAbility.BloodScent or CompanionAbility.Enrage or CompanionAbility.Target or CompanionAbility.FocusFire;

		internal static bool InReach(Vector3 worker, Vector3 enemy) =>
			(worker - enemy).sqrMagnitude <= CompanionNetwork.WorkRange * CompanionNetwork.WorkRange;

		private static ZDO Eligible(ZDOID id, CompanionAbility ability, Vector3 caster)
		{
			var enemy = ZDOMan.instance?.GetZDO(id);
			if (enemy == null || enemy.GetOwner() == 0 || enemy.GetBool(ZDOVars.s_dead) || GameAccess.IsCompanion(enemy)
				|| GameAccess.Tamed(enemy) || Construct.IsPrefab(enemy) || CompanionFading.Blocking(enemy) || !InReach(caster, enemy.GetPosition())) return null;
			var instance = GameAccess.Instance(id);
			var body = (instance ? instance : GameAccess.Prefab(enemy))?.GetComponent<Character>();
			if (!body || body is Player || BehaviorPatches.SkipCombatTarget(body, enemy) || !body.GetComponent<BaseAI>() || (instance && body.IsDead())
				|| ability == CompanionAbility.Intimidate && body.IsBoss()) return null;
			return enemy;
		}

		internal static ZDO Nearest(ZDOID[] marks, CompanionAbility ability, Vector3 caster, ZDO worker)
		{
			ZDO nearest = null;
			float best = float.PositiveInfinity;
			foreach (var id in marks)
			{
				var enemy = Eligible(id, ability, caster);
				if (enemy == null || BehaviorPatches.IgnoresTarget(worker, enemy.GetPrefab()) || !InReach(worker.GetPosition(), enemy.GetPosition())) continue;
				float distance = (worker.GetPosition() - enemy.GetPosition()).sqrMagnitude;
				if (distance >= best) continue;
				nearest = enemy;
				best = distance;
			}
			return nearest;
		}

		// A coordinated strike needs two ready beasts that can reach the same enemy.
		internal static ZDO PackTarget(ZDOID[] marks, Vector3 caster, List<ZDO> beasts)
		{
			ZDO nearest = null;
			float best = float.PositiveInfinity;
			foreach (var id in marks)
			{
				var enemy = Eligible(id, CompanionAbility.PackHunt, caster);
				if (enemy == null) continue;
				int count = 0;
				float closest = float.PositiveInfinity;
				foreach (var beast in beasts)
				{
					if (BehaviorPatches.IgnoresTarget(beast, enemy.GetPrefab()) || !InReach(beast.GetPosition(), enemy.GetPosition())) continue;
					count++;
					closest = Mathf.Min(closest, (beast.GetPosition() - enemy.GetPosition()).sqrMagnitude);
				}
				if (count < 2 || closest >= best) continue;
				best = closest;
				nearest = enemy;
			}
			return nearest;
		}
	}
}
