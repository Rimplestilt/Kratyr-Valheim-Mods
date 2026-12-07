namespace Kratyr.Companions
{
	internal static class CompanionDeadlines
	{
		// Cooldowns retain at most one normal cooldown after a clock rollback.
		internal static long CooldownRemaining(ZDO data, int key, long now, long cap)
		{
			long end = data?.GetLong(key, 0L) ?? 0L;
			long remaining = BoundCooldown(end, now, cap);
			if (now > 0L && end > now && remaining < end - now && data.IsOwner()) data.Set(key, now + remaining);
			return remaining;
		}

		internal static long BoundCooldown(long end, long now, long cap)
			=> now > 0L && end > now ? System.Math.Min(end - now, cap) : 0L;

		// Temporary AI effects with an invalid clock must not reapply themselves later.
		internal static long ActiveEnd(ZDO data, int key, long now, long cap, long observed = 0L)
		{
			if (data == null || now <= 0L) return 0L;
			long end = data.GetLong(key, 0L);
			if (end > now && end - now <= cap && (!MoodRules.ClockRolledBack(now, observed) || end > observed)) return end;
			if (end != 0L && data.IsOwner()) data.Set(key, 0L);
			return 0L;
		}
	}
}
