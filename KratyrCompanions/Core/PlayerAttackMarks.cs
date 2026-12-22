using System;

namespace Kratyr.Companions
{
	internal static class PlayerAttackMarks
	{
		internal static bool PendingMountHit(long sender, long rider, long simulationOwner, bool localTarget, bool wild, bool companion)
			=> sender != 0 && sender == rider && sender == simulationOwner && localTarget && wild && companion;

		internal static bool SameRider(long startedBy, long occupant, bool ordersBlocked) =>
			startedBy != 0 && startedBy == occupant && !ordersBlocked;

		internal static bool Contains(byte[] marks, long player)
		{
			if (marks == null || player == 0L) return false;
			for (int offset = 0; offset <= marks.Length - sizeof(long); offset += sizeof(long))
				if (BitConverter.ToInt64(marks, offset) == player) return true;
			return false;
		}

		internal static byte[] Add(byte[] marks, long player)
		{
			if (player == 0L || Contains(marks, player)) return marks;
			int length = marks != null && marks.Length % sizeof(long) == 0 ? marks.Length : 0;
			var updated = new byte[length + sizeof(long)];
			if (length != 0) Buffer.BlockCopy(marks, 0, updated, 0, length);
			Buffer.BlockCopy(BitConverter.GetBytes(player), 0, updated, length, sizeof(long));
			return updated;
		}
	}
}
