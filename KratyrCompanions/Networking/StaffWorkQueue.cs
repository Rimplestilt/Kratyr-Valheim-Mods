using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionNetwork
	{
		private static readonly int WorkQueueKey = "KratyrCompanions.WorkQueue".GetStableHashCode();
		private const string StaffWorkAcceptedRpc = "KC_StaffWorkAccepted_v1";
		private static float StaffWorkRange(Player player, ZDO worker, long actor) => CommandRangeFor(
			player == Player.m_localPlayer ? Leadership.Level(player) : Leadership.Level(GameAccess.Data(player)), worker, actor);

		private static List<ZDO> FilterWorkTargets(ZDOID[] ids, int rank, long actor, Vector3 player, float range)
		{
			int limit = AbilityProgression.StaffWorkTargets(rank);
			var targets = new List<ZDO>(limit);
			foreach (var id in ids)
			{
				var data = ZDOMan.instance.GetZDO(id);
				if (!AbilityWork.IsResource(data) || (data.GetPosition() - player).sqrMagnitude > range * range
					|| !AbilityWork.HasAccess(data.GetPosition(), actor) || targets.Contains(data)) continue;
				targets.Add(data);
				if (targets.Count == limit) break;
			}
			return targets;
		}

		private static ZDOID[] WorkFor(ZDO worker, List<ZDO> targets, HashSet<ZDOID> assigned, int rank)
		{
			var queue = new List<ZDO>(targets.Count);
			foreach (var candidate in targets) if (AbilityWork.CanWork(worker, candidate, rank)) queue.Add(candidate);
			var origin = worker.GetPosition();
			queue.Sort((a, b) => (a.GetPosition() - origin).sqrMagnitude.CompareTo((b.GetPosition() - origin).sqrMagnitude));
			int firstFree = queue.FindIndex(candidate => !assigned.Contains(candidate.m_uid));
			if (firstFree > 0)
			{
				var first = queue[firstFree];
				queue.RemoveAt(firstFree);
				queue.Insert(0, first);
			}
			return queue.ConvertAll(target => target.m_uid).ToArray();
		}

		private static byte[] StoredWorkQueue(ZDO data)
		{
			var bytes = data.GetByteArray(WorkQueueKey, (byte[])null);
			return bytes is { Length: > 4 } && bytes.Length <= 4 + 12 * AbilityProgression.MaxWorkTargets ? bytes : null;
		}

		private static void SaveWorkQueue(ZDO data, ZDOID[] queue)
		{
			if (queue == null || queue.Length == 0)
			{
				if (StoredWorkQueue(data) != null) data.Set(WorkQueueKey, Array.Empty<byte>());
				return;
			}
			var packet = new ZPackage();
			WriteStaffIds(packet, queue);
			data.Set(WorkQueueKey, packet.GetArray());
		}

		private static bool UpdateWorkQueue(MonsterAI ai, Character creature, ZDO worker, long actor, Vector3 player, float dt, int rank, bool pulse,
			float radius, out bool struck)
		{
			var current = worker.GetZDOID(TacticTargetKey);
			if (AbilityWork.Update(ai, creature, worker, current, actor, player, dt, rank, pulse, radius > 0f ? radius : WorkRange, out struck)) return true;
			if (radius <= 0f || StoredWorkQueue(worker) is not byte[] saved) return false;
			var ids = ReadStaffIds(new ZPackage(saved), AbilityProgression.MaxWorkTargets);
			if (ids == null) return false;
			var remaining = new List<ZDOID>(ids.Length);
			ZDOID nearest = ZDOID.None;
			float closest = float.PositiveInfinity;
			foreach (var id in ids)
			{
				if (id == current || !AbilityWork.TryTarget(worker, id, actor, player, rank, out var target, radius)) continue;
				remaining.Add(id);
				float distance = (target.transform.position - creature.transform.position).sqrMagnitude;
				if (distance < closest) { nearest = id; closest = distance; }
			}
			SaveWorkQueue(worker, remaining.ToArray());
			if (nearest == ZDOID.None) return false;
			worker.Set(TacticTargetKey, nearest);
			return true;
		}

		private static void WorkAccepted(long peer, HashSet<ZDOID> accepted)
		{
			if (peer == 0L) { CommandStaff.RemoveWorkMarks(accepted); return; }
			var ids = new ZDOID[accepted.Count];
			accepted.CopyTo(ids);
			var packet = new ZPackage();
			WriteStaffIds(packet, ids);
			registered.InvokeRoutedRPC(peer, StaffWorkAcceptedRpc, packet);
		}

		private static void ReceiveWorkAccepted(long sender, ZPackage packet)
		{
			if (!IsHost && ZNet.instance.GetServerPeer()?.m_uid == sender && ReadStaffIds(packet, AbilityProgression.MaxWorkTargets) is ZDOID[] ids)
				CommandStaff.RemoveWorkMarks(new HashSet<ZDOID>(ids));
		}
	}
}
