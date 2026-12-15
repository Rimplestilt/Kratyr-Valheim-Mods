using System;

namespace Kratyr.Companions
{
	internal enum CareResponse { None, Resistant, Unresponsive, Partial, Receptive }

	internal readonly struct CarePolicy
	{
		internal readonly bool Enabled;
		internal readonly int Strength, Chance, Cooldown;
		internal CarePolicy(bool enabled, int strength, int chance, int cooldown)
		{
			Enabled = enabled;
			Strength = Math.Max(0, Math.Min(100,strength));
			Chance = Math.Max(0, Math.Min(25,chance));
			Cooldown = Math.Max(600, Math.Min(1200,cooldown));
		}
	}

	// Local evidence for one validated Rest cast. Handoff discards incomplete evidence.
	internal struct RestCare
	{
		private long end, actor, started;
		private float healed;
		private bool tried, beganInjured;
		internal bool Pulse(long castEnd,long handler,long now,float before,float after,float maximum)
		{
			if (castEnd <= now || handler == 0 || maximum <= 0 || !(after > before)) return false;
			if (end != castEnd || actor != handler)
			{
				end=castEnd; actor=handler; started=now; healed=0; tried=false; beganInjured=before < .75f*maximum;
			}
			healed += Math.Min(after,maximum)-before;
			if (tried || !beganInjured || now-started < 5 || healed < .10f*maximum || after < .75f*maximum) return false;
			tried=true;
			return true;
		}
	}

	internal static class CareRules
	{
		internal static CareResponse Response(PersonalityAxes p, EmotionAxes e, float trust, float bond, int leadership,
			EpisodeStage stage, double roll)
		{
			int severity = stage is >= EpisodeStage.Minor and <= EpisodeStage.Extreme ? stage - EpisodeStage.Minor : 0;
			double receptivity = .34 + .002 * trust + .002 * bond + .001 * Math.Min(120,leadership)
				+ .0015 * (p.Sociability - 50) + .001 * (p.Patience - 50)
				- .002 * (e.Stress + e.Anger) - .10 * severity;
			double margin = Math.Max(.05,Math.Min(.90,receptivity)) - roll;
			return margin >= .12 ? CareResponse.Receptive : margin >= -.16 ? CareResponse.Partial :
				margin >= -.40 ? CareResponse.Unresponsive : CareResponse.Resistant;
		}

		internal static bool Calm(EmotionAxes e) => e.Stress < 45 && e.Fear < 45 && e.Anger < 45 && e.Fatigue < 75;
		internal static bool Eligible(EmotionAxes e, ExceptionalState state) => Calm(e) && (state switch
		{
			ExceptionalState.Emboldened => e.Confidence >= 55,
			ExceptionalState.Focused => e.Confidence >= 60 && e.Excitement < 45,
			ExceptionalState.Inspired => e.Happiness >= 62, ExceptionalState.Determined => e.Confidence >= 55,
			ExceptionalState.Invigorated => e.Excitement >= 37 && e.Fatigue < 45,
			ExceptionalState.Restored => e.Happiness >= 55 && e.Fatigue < 45,
			_ => false
		});

		internal static (int Min, int Max) Duration(ExceptionalState state) => state switch
		{
			ExceptionalState.Emboldened => (45,120), ExceptionalState.Invigorated => (60,150),
			ExceptionalState.Focused => (60,120), ExceptionalState.Restored => (90,180),
			ExceptionalState.Inspired => (120,180), ExceptionalState.Determined => (60,120), _ => (0,0)
		};

		internal static float Bonus(ExceptionalState state, int strength)
		{
			if (strength <= 0) return 0;
			float s = Math.Min(100,strength) * .01f;
			return state switch
			{
				ExceptionalState.Emboldened => .05f + .05f*s, ExceptionalState.Invigorated => .08f + .04f*s,
				ExceptionalState.Focused => .05f + .03f*s, ExceptionalState.Restored => .10f + .10f*s,
				ExceptionalState.Inspired => .10f + .05f*s, ExceptionalState.Determined => Math.Min(.10f,.20f*s), _ => 0
			};
		}

		internal static bool TryEarn(ExceptionalState candidate, EmotionAxes axes, CarePolicy policy, long now,
			long ready, double roll, double durationRoll, out long packed, out long next)
		{
			packed = 0;
			next = ready;
			if (!policy.Enabled || policy.Strength == 0 || policy.Chance == 0 || now <= 0 || now < ready || !Eligible(axes,candidate)) return false;
			// Every eligible trial consumes a refractory period, including misses and reconnects.
			next = now + 120;
			if (roll >= policy.Chance / 100d) return false;
			var (min,max) = Duration(candidate);
			long end = now + min + (int)(Math.Max(0,Math.Min(.999999,durationRoll)) * (max-min+1));
			packed = end << 4 | (long)(byte)candidate;
			// A 180 s benefit and 600 s cooldown would exceed the strict 23% uptime ceiling.
			long duration = end - now;
			long minimumCooldown = duration * 77 / 23 + 1;
			next = end + Math.Max(policy.Cooldown,minimumCooldown);
			return true;
		}

		internal static ExceptionalState Active(long packed, long now)
		{
			var state = (ExceptionalState)(packed & 15);
			long left = (packed >> 4) - now;
			return now > 0 && left > 0 && left <= Duration(state).Max ? state : ExceptionalState.None;
		}
	}
}
