using System;

namespace Kratyr.Companions
{
	internal readonly struct OffspringStarRules
	{
		internal readonly bool Enabled;
		internal readonly float BelowChance, AboveChance;

		internal OffspringStarRules(bool enabled, float belowChance, float aboveChance)
		{
			Enabled = enabled;
			BelowChance = BoundedChance(belowChance);
			AboveChance = BoundedChance(aboveChance);
		}

		internal int RollLevel(int first, int second, int minimum, float roll, float variation)
		{
			if (!Enabled || first < 1 || second < 1) return 0;
			minimum = Math.Max(1, minimum);
			int low = Math.Max(minimum, Math.Min(first, second)), high = Math.Max(low, Math.Max(first, second));
			if (roll < AboveChance && high < int.MaxValue) return high + 1;
			if (roll >= AboveChance && roll < (double)AboveChance + BelowChance && low > minimum)
			{
				high = low - 1;
				low = Math.Max(minimum, low - 2);
			}
			return (int)Math.Min(high, low + Math.Floor((high - (double)low + 1) * BoundedChance(variation)));
		}

		private static float BoundedChance(float value) => float.IsNaN(value) ? 0f : Math.Max(0f, Math.Min(1f, value));
	}
}
