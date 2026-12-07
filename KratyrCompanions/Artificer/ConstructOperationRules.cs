using System;

namespace Kratyr.Companions
{
	internal static class ConstructOperationRules
	{
		private static int Clamp(int value, int low, int high) => Math.Max(low, Math.Min(high, value));
		internal static bool AllowsPlayerHit(long attacker, long owner, bool attackerPvp, Func<long, bool> ownerPvp)
			=> attackerPvp && attacker != 0L && owner != 0L && owner != attacker && ownerPvp(owner);
		internal static float AutoThreshold(int rank) => Math.Min(0.9f, 0.5f + 0.05f * Math.Max(0, rank - 1));
		internal static int CoreCost(int rank) => 40 - 2 * Clamp(rank - 1, 0, 15);
		internal static int BlastCooldown(int rank) => 300 - 5 * Clamp(rank - 1, 0, 57);
		internal static float DefenseMovement(int rank) => 0.7f + 0.01f * Clamp(rank - 1, 0, 20);
		internal static float DefenseSpeed(int rank) => 0.9f + 0.01f * Clamp((rank - 1) / 2, 0, 5);
		internal static float DefenseIncoming(int rank) => 0.7f - 0.02f * Clamp(rank - 1, 0, 15);
	}
}
