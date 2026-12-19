using System;

namespace Kratyr.Companions
{
	// A cast must both enter its paid animation and fire its trigger. Either event
	// can arrive first, and repeated animation events must not grant more time.
	internal struct StaffRefreshGate
	{
		private bool paid, triggered, sent;
		internal bool Ready(bool entered, bool trigger)
		{
			paid |= entered;
			triggered |= trigger;
			if (sent || !paid || !triggered) return false;
			sent = true;
			return true;
		}
		internal static bool CanExtend(int seconds, int maximum) =>
			seconds > 0 && (maximum <= 0 || seconds < maximum);
	}

	internal struct SummonLifetimeProfile
	{
		internal double BaseSeconds, SecondsPerLevel, RefreshSeconds, RefreshPerLevel, MaximumSeconds;
		internal static SummonLifetimeProfile Default => new SummonLifetimeProfile
		{
			BaseSeconds = 600, SecondsPerLevel = 15, RefreshSeconds = 60, RefreshPerLevel = 1
		};
		internal double Full(float level, float bond = 0f)
		{
			double duration = (BaseSeconds + SummonLifetimeRules.PositiveLevel(level) * SecondsPerLevel)
				* (1d + 0.1d * SummonLifetimeRules.FractionOfHundred(bond));
			return Math.Max(1d, MaximumSeconds > 0d ? Math.Min(duration, MaximumSeconds) : duration);
		}
		internal double Refresh(double remaining, float level, float bond = 0f, double multiplier = 1d)
		{
			if (remaining <= 0d) return 0d;
			double extended = remaining + (RefreshSeconds + SummonLifetimeRules.PositiveLevel(level) * RefreshPerLevel) * multiplier;
			return Math.Min(extended, Full(level, bond));
		}
		internal double Revived(float level, float bond) => Full(level, bond)
			* (0.20d + 0.55d * SummonLifetimeRules.FractionOfHundred(level) + 0.25d * SummonLifetimeRules.FractionOfHundred(bond));
	}

	internal struct SummonLifetimeOverrides
	{
		internal double? BaseSeconds, SecondsPerLevel, RefreshSeconds, RefreshPerLevel, MaximumSeconds;
		internal SummonLifetimeProfile Apply(SummonLifetimeProfile baseline) => new SummonLifetimeProfile
		{
			BaseSeconds = BaseSeconds ?? baseline.BaseSeconds, SecondsPerLevel = SecondsPerLevel ?? baseline.SecondsPerLevel,
			RefreshSeconds = RefreshSeconds ?? baseline.RefreshSeconds, RefreshPerLevel = RefreshPerLevel ?? baseline.RefreshPerLevel,
			MaximumSeconds = MaximumSeconds ?? baseline.MaximumSeconds
		};
	}

	internal struct SummonClock
	{
		internal double Remaining, Anchor;
		internal bool Running;
		private float rate;
		internal float Rate => rate > 0f ? rate : 1f;
		internal double At(double now) => Math.Max(0d, Remaining - (Running ? Math.Max(0d, now - Anchor) * Rate : 0d));
		internal long Snapshot(double now) => (long)Math.Ceiling(At(now) * 1000d);
		internal static SummonClock FromSnapshot(long milliseconds) => new SummonClock { Remaining = Math.Max(0L, milliseconds) / 1000d };
		internal void Change(double now, bool running, float newRate = 1f)
		{
			Remaining = At(now);
			Anchor = now;
			Running = running;
			rate = newRate;
		}
	}

	internal struct SummonRestMark
	{
		private long handler, cast, damageAtStart;
		internal long Handler => handler;
		internal long Damage => damageAtStart;

		internal bool Sustains(long activeHandler, long activeCast, long damage)
		{
			if (handler != activeHandler || cast != activeCast)
			{
				handler = activeHandler;
				cast = activeCast;
				damageAtStart = damage;
			}
			return damage == damageAtStart;
		}
		internal bool Matches(long activeHandler, long activeCast, long damage)
			=> activeCast != 0L && handler == activeHandler && cast == activeCast && damage == damageAtStart;
	}

	internal struct HeldSummonRest
	{
		internal long Cast { get; private set; }
		private double lastWarm;
		private double reconnectUntil;

		internal void Restore(long cast)
		{
			Cast = cast;
			lastWarm = double.NegativeInfinity;
			reconnectUntil = double.NegativeInfinity;
		}

		internal void Reconnect(double now)
		{
			if (Cast != 0L) reconnectUntil = now + 12d;
		}

		internal bool Update(long nearbyCast, bool sameGrant, bool warm, double now)
		{
			if (warm && (nearbyCast != 0L || sameGrant))
			{
				if (nearbyCast != 0L) Cast = nearbyCast;
				lastWarm = now;
				// A cached warm sample can precede the owner handoff. Keep the original
				// deadline until it expires, without extending it on subsequent samples.
				return true;
			}
			// Give the creature owner's warmth sample time to reach the host when the caster gets up.
			if (sameGrant && (now - lastWarm <= 3d || now < reconnectUntil)) return true;
			this = default;
			return false;
		}
	}

	internal enum SustainState : byte { None, Active, Offline, SoulAnchor, HeldOffline }

	internal static class SummonLifetimeRules
	{
		internal static bool RedTimer(int seconds) => seconds>=0 && seconds<300;
		internal static long Claimant(CompanionState state,long original) => state.Owner!=0 ? state.Owner : original;
		internal static bool CanSustain(CompanionState state,long original,long actor)
			=> actor!=0 && (Claimant(state,original)==actor || Handler(state,original)==actor);

		internal static bool Sustained(SustainState state) => state is SustainState.Active or SustainState.HeldOffline;
		internal static bool OfflinePaused(SustainState state) => state is SustainState.Offline or SustainState.HeldOffline;
		internal static bool TimerRuns(bool online, SustainState state) => online && (state is SustainState.None or SustainState.SoulAnchor);

		internal static SustainState PauseReason(long handler, bool online, bool anchor, bool cast)
		{
			if (!online) return handler == 0L ? SustainState.None : cast ? SustainState.HeldOffline : SustainState.Offline;
			return anchor ? SustainState.SoulAnchor : cast ? SustainState.Active : SustainState.None;
		}

		internal static bool HasRestFuel(bool infinite, float fuel, float secondsPerFuel, double elapsed)
			=> infinite || fuel > 0f && (secondsPerFuel <= 0f || fuel * (double)secondsPerFuel > elapsed);
		internal static float PositiveLevel(float raw) => float.IsNaN(raw) || float.IsInfinity(raw) ? 0f : Math.Max(0f, raw);
		internal static double FractionOfHundred(float raw) => Math.Min(100f, PositiveLevel(raw)) / 100d;
		internal static long Handler(CompanionState state, long original)
		{
			if (state.Borrower != 0L) return state.Borrower;
			long authorized = Claimant(state,original);
			return authorized != 0L ? authorized : state.Controller;
		}
		internal static int WarningMask(double remaining) =>
			(remaining <= 120d ? 1 : 0) | (remaining <= 30d ? 2 : 0) | (remaining <= 10d ? 4 : 0);
		internal static int WarningSeconds(int mask) => (mask & 4) != 0 ? 10 : (mask & 2) != 0 ? 30 : (mask & 1) != 0 ? 120 : 0;
	}
}
