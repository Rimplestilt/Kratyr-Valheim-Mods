using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class FollowPlayerCombat
	{
		private static readonly int HitByKey = "KratyrCompanions.HitByPlayers".GetStableHashCode();
		private sealed class Search { internal float Next; internal long Handler; }
		private static readonly ConditionalWeakTable<MonsterAI, Search> searches = new ConditionalWeakTable<MonsterAI, Search>();

		internal static bool Assigned(ZDO companion) => companion != null
			&& companion.GetLong(CompanionState.CombatKey, 0L) == (long)CombatMode.FollowPlayer
			&& companion.GetLong(CompanionState.RevisionKey, 0L) != 0L && GameAccess.IsCompanion(companion);

		internal static void Record(Character target, ZDO targetData, long player)
		{
			if (targetData?.IsOwner() != true || player == 0L || !BehaviorPatches.IsWildCombatTarget(target, targetData)) return;
			var previous = targetData.GetByteArray(HitByKey, (byte[])null);
			var marks = PlayerAttackMarks.Add(previous, player);
			if (marks == previous) return;
			// The target owner records each player once and sends the new mark to other simulation owners.
			targetData.Set(HitByKey, marks);
			ZDOMan.instance.ForceSendZDO(targetData.m_uid);
		}

		internal static bool Marked(ZDO companion, Character target)
		{
			if (companion.GetLong(CompanionState.LostKey, 0L) != 0L || companion.GetLong(CompanionState.AwaitingSlotKey, 0L) != 0L
				|| BehaviorPatches.IgnoresTarget(companion, target)) return false;
			long owner = AttackOwner(companion);
			var data = GameAccess.Data(target);
			if (owner == 0L || !BehaviorPatches.IsWildCombatTarget(target, data)) return false;
			if (PlayerAttackMarks.Contains(data.GetByteArray(HitByKey, (byte[])null), owner)) return true;
			var ai = GameAccess.Instance(companion.m_uid)?.GetComponent<MonsterAI>();
			return ai && CompanionNetwork.DirectedEnemy(ai, companion) == target;
		}

		internal static Character Target(MonsterAI ai, Character creature, ZDO companion)
		{
			long actor = Handler(companion);
			if (actor == 0L || companion.GetLong(CompanionState.LostKey, 0L) != 0L) return null;
			var handler = GameAccess.FindPlayer(actor);
			if (!handler || handler.IsDead() || handler.IsTeleporting()) return null;
			float range = CompanionNetwork.CommandRangeFor(
				handler == Player.m_localPlayer ? Leadership.Level(handler) : Leadership.Level(GameAccess.Data(handler)), companion, actor);
			Vector3 player = handler.transform.position, origin = creature.transform.position;
			if ((origin - player).sqrMagnitude > range * range) return null;
			float sense = Mathf.Max(ai.m_viewRange, ai.m_hearRange);
			var current = ai.GetTargetCreature();
			if (current && Marked(companion, current) && (current.transform.position - origin).sqrMagnitude <= sense * sense
				&& (current.transform.position - player).sqrMagnitude <= range * range && BehaviorPatches.Senses(ai, current)) return current;

			float now = Time.time;
			var search = searches.GetValue(ai, _ => new Search());
			if (search.Handler == actor && now < search.Next) return null;
			search.Handler = actor;
			search.Next = now + 0.8f + (ai.GetInstanceID() & 15) * 0.025f;
			using var timing = PerformanceTrace.Measure("Follow player target search");
			Character best = null;
			float bestDistance = sense * sense;
			var characters = Character.GetAllCharacters();
			PerformanceTrace.Search(characters.Count);
			foreach (var candidate in characters)
			{
				if (!candidate || candidate == creature) continue;
				Vector3 position = candidate.transform.position;
				float distance = (position - origin).sqrMagnitude;
				if (distance >= bestDistance || (position - player).sqrMagnitude > range * range
					|| !Marked(companion, candidate) || !BehaviorPatches.Senses(ai, candidate)) continue;
				best = candidate;
				bestDistance = distance;
			}
			return best;
		}

		private static long Handler(ZDO companion)
		{
			long controller = companion.GetLong(CompanionState.ControllerKey, 0L);
			if (controller != 0L) return controller;
			long borrower = companion.GetLong(CompanionState.BorrowerKey, 0L);
			return borrower != 0L ? borrower : companion.GetLong(CompanionState.OwnerKey, 0L);
		}

		private static long AttackOwner(ZDO companion)
		{
			long summoner = GameAccess.SummonerId(companion);
			if (summoner != 0L) return summoner;
			long owner = companion.GetLong(CompanionState.OwnerKey, 0L);
			return owner != 0L ? owner : Handler(companion);
		}

	}
}
