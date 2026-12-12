using System;

namespace Kratyr.Companions
{
	internal readonly struct RepairProgress
	{
		internal const float Duration = 30f, MinimumHealth = 20f;
		internal const int MaxRank = 23;
		internal static float Fraction(int rank) => (7 + Math.Min(MaxRank, Math.Max(1, rank))) / 100f;
		internal readonly float Seconds, RemainingHealth, Cooldown;
		internal bool Active => Seconds > 0f;
		internal bool Busy => Active || Cooldown > 0f;

		private RepairProgress(float seconds, float remainingHealth, float cooldown)
		{
			Seconds = seconds;
			RemainingHealth = remainingHealth;
			Cooldown = cooldown;
		}

		internal static float Budget(float maxHealth, int rank = 1) => Math.Min(maxHealth, Math.Max(MinimumHealth, maxHealth * Fraction(rank)));
		internal static RepairProgress Start(float maxHealth, float factor = 1f, int rank = 1) => Restore(Duration, Budget(maxHealth, rank) * factor, Duration, maxHealth, factor, rank);

		internal static RepairProgress Restore(float seconds, float remainingHealth, float cooldown, float maxHealth, float factor = 1f, int rank = 1)
		{
			if (!Finite(maxHealth) || maxHealth <= 0f || !Finite(seconds) || !Finite(remainingHealth) || !Finite(cooldown)) return default;
			float clock = Math.Min(Duration, Math.Max(0f, cooldown));
			if (seconds <= 0f || remainingHealth <= 0f) return new RepairProgress(0f, 0f, clock);
			seconds = Math.Min(Duration, seconds);
			float limit = Budget(maxHealth, rank) * factor * (seconds / Duration);
			return new RepairProgress(seconds, Math.Min(limit, remainingHealth), Math.Max(seconds, clock));
		}

		internal RepairProgress Advance(float elapsed, float missingHealth, out float applied)
		{
			applied = 0f;
			if (!Finite(elapsed) || elapsed <= 0f || !Busy) return this;
			float cooldown = Math.Max(0f, Cooldown - elapsed);
			if (!Active || !Finite(missingHealth) || missingHealth <= 0f) return new RepairProgress(0f, 0f, cooldown);
			float seconds = Math.Max(0f, Seconds - elapsed);
			float scheduled = RemainingHealth * Math.Min(1f, elapsed / Seconds);
			applied = Math.Min(missingHealth, scheduled);
			return seconds > 0f && applied < missingHealth
				? new RepairProgress(seconds, RemainingHealth - scheduled, cooldown)
				: new RepairProgress(0f, 0f, cooldown);
		}

		private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
	}
}
