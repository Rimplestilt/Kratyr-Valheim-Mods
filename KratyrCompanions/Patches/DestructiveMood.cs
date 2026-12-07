using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class DestructiveMood
	{
		private const float SearchRadius = 8f;
		private const float StrikeRange = 2f;
		private static readonly Collider[] nearby = new Collider[96];
		private static readonly ConditionalWeakTable<MonsterAI, Search> searches = new ConditionalWeakTable<MonsterAI, Search>();
		private sealed class Search
		{
			internal Collider Target;
			internal float NextSearch, NextStrike;
		}
		internal static void Reset(MonsterAI ai) => searches.Remove(ai);

		internal static void Update(MonsterAI ai, float dt, MoodOptions options)
		{
			if (!options.DestructiveEnabled) return;
			var search = searches.GetValue(ai, _ => new Search());
			Vector3 origin = ai.transform.position;
			float now = Time.time;
			if (now >= search.NextSearch)
			{
				search.Target = Find(origin, options.Targets);
				search.NextSearch = now + 1f;
			}
			var target = search.Target;
			if (!target) { ai.StopMoving(); return; }
			Vector3 point = target.bounds.ClosestPoint(origin);
			if ((point - origin).sqrMagnitude > StrikeRange * StrikeRange)
			{
				BehaviorPatches.MoveForMood(ai, dt, point, 1f);
				return;
			}
			ai.StopMoving();
			if (now < search.NextStrike) return;
			search.NextStrike = now + 1.25f;
			var prop = Prop(target, options.Targets);
			if (prop == null) return;
			var hit = new HitData { m_point = point, m_dir = (point - origin).normalized, m_hitCollider = target, m_toolTier = 1 };
			hit.m_damage.m_blunt = 20f;
			hit.m_damage.m_pickaxe = 20f;
			prop.Damage(hit);
		}

		private static Collider Find(Vector3 origin, DestructiveTargets targets)
		{
			int hits = Physics.OverlapSphereNonAlloc(origin, SearchRadius, nearby, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
			Collider best = null;
			float distance = SearchRadius * SearchRadius;
			for (int i = 0; i < hits; i++)
			{
				var collider = nearby[i];
				float candidateDistance = (collider.bounds.ClosestPoint(origin) - origin).sqrMagnitude;
				if (candidateDistance >= distance || Prop(collider, targets) == null) continue;
				distance = candidateDistance;
				best = collider;
			}
			Array.Clear(nearby, 0, hits);
			return best;
		}

		private static IDestructible Prop(Collider collider, DestructiveTargets targets)
		{
			if (collider.GetComponentInParent<Character>() || collider.GetComponentInParent<TreeBase>() || collider.GetComponentInParent<TreeLog>()) return null;
			var piece = collider.GetComponentInParent<Piece>();
			if (piece && !MoodRules.CanTargetPiece(targets, piece.IsPlacedByPlayer(), piece.GetComponent<CraftingStation>())) return null;
			var wear = collider.GetComponentInParent<WearNTear>();
			if (wear) return piece ? wear : null;
			var destructible = collider.GetComponentInParent<Destructible>();
			if (destructible && !destructible.m_spawnWhenDamaged && !destructible.m_spawnWhenDestroyed) return destructible;
			return collider.GetComponentInParent<MineRock5>();
		}
	}
}
