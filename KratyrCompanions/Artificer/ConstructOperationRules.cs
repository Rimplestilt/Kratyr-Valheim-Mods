using System;

namespace Kratyr.Companions
{
	internal static class ConstructOperationRules
	{
		private static int Clamp(int value, int low, int high) => Math.Max(low, Math.Min(high, value));
		internal static bool AllowsPlayerHit(long attacker, long owner, bool attackerPvp, Func<long, bool> ownerPvp)
			=> attackerPvp && attacker != 0L && owner != 0L && (owner == attacker || ownerPvp(owner));
		// Cargo is one grid. Each Storage Module owns a contiguous range in installation order.
		internal static int SlotAfterStorageBreak(int position, int first, int width)
			=> position < first ? position : position < first + width ? -1 : position - width;

		internal static string ConditionText(float chassis, float core, float joints)
		{
			if (core < 5f) return "WARNING: Catastrophic failure imminent!";
			float lowest = Math.Min(chassis, Math.Min(core, joints));
			if (lowest < 20f) return "Critical";
			if (lowest < 40f) return "Very Damaged";
			if (lowest < 60f) return "Damaged";
			if (lowest < 80f) return "Slightly damaged";
			return "";
		}
		internal static int MaterialsSaved(int units, Func<float> roll, float strength = 1f)
		{
			int cap = (int)Math.Ceiling(units * (double)strength / 20d);
			int saved = 0;
			for (int i = 0; i < units; i++)
				if (roll() < .05f * strength) saved++;
			return Math.Min(saved, cap);
		}
		internal static float RepairSeconds(int rank) => 5f - 0.1f * Clamp(rank - 1, 0, 8);
		internal static float TinkerSeconds(int rank) => 10f - 0.2f * Clamp(rank - 1, 0, 8);
		internal static float SaveChance(int rank) => Clamp(rank, 0, 9) * 0.01f;
		internal static float AutoThreshold(int rank) => Math.Min(0.9f, 0.5f + 0.05f * Math.Max(0, rank - 1));
		internal static int CoreCost(int rank) => 40 - 2 * Clamp(rank - 1, 0, 15);
		internal static int BlastCooldown(int rank) => 300 - 5 * Clamp(rank - 1, 0, 57);
		internal static float DefenseMovement(int rank) => 0.7f + 0.01f * Clamp(rank - 1, 0, 20);
		internal static float DefenseSpeed(int rank) => 0.9f + 0.01f * Clamp((rank - 1) / 2, 0, 5);
		internal static float DefenseIncoming(int rank) => 0.7f - 0.02f * Clamp(rank - 1, 0, 15);
	}
}
