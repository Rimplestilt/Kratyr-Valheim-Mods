using System;

namespace Kratyr.Companions
{
	internal enum EpisodeStage : byte { Normal, Developing, Minor, Moderate, Severe, Extreme, Recovery }

	// All timestamps are world seconds. The caller supplies random samples and advances only loaded owners.
	internal struct EpisodeClock
	{
		internal EpisodeStage Stage, Planned;
		internal long Since, Until, Deadline;
		private double pressure;
		private EpisodeStage announced;

		// An episode can ease and then escalate again. Only a new peak warrants another alert.
		internal bool TakeNearbyAlert()
		{
			if (Stage is not (EpisodeStage.Severe or EpisodeStage.Extreme) || Stage <= announced) return false;
			announced = Stage;
			return true;
		}

		internal void Begin(long now, EpisodeStage severity, double factor, int warning)
		{
			announced = EpisodeStage.Normal;
			Stage = EpisodeStage.Developing;
			Planned = severity;
			Since = now;
			Until = now + Math.Max(10, Math.Min(30, warning));
			Deadline = Until + 300;
			pressure = factor;
		}

		internal void Recover(long now)
		{
			Stage = EpisodeStage.Recovery;
			Since = now;
			Until = now + 60;
		}

		internal bool Ease(long now)
		{
			if (Stage is EpisodeStage.Developing or EpisodeStage.Minor) { Recover(now); return true; }
			if (Stage < EpisodeStage.Moderate || Stage > EpisodeStage.Extreme) return false;
			Stage--;
			Since = now;
			int cap = Stage == EpisodeStage.Minor ? 20 : Stage == EpisodeStage.Moderate ? 60 : 180;
			Until = Math.Min(Until,now + cap);
			return false;
		}

		internal void Advance(long now, EpisodeStage cap, double factor, double durationRoll)
		{
			if (Stage == EpisodeStage.Normal) return;
			if (Stage == EpisodeStage.Recovery)
			{
				if (now >= Until || now < Since) this = default;
				return;
			}
			if (now < Since || now >= Deadline || cap < EpisodeStage.Minor) { Recover(now); return; }
			var next = Stage;
			if (Stage == EpisodeStage.Developing)
			{
				if (now < Until) return;
				next = Planned;
			}
			else if (now >= Until) { Recover(now); return; }
			else if (now - Since >= 10)
			{
				if (factor >= pressure + .35 && next < EpisodeStage.Extreme) next++;
				else if (factor <= pressure - .35)
				{
					if (next == EpisodeStage.Minor) { Recover(now); return; }
					next--;
				}
			}
			if (next > cap) next = cap;
			if (next == Stage) return;
			Stage = next;
			Since = now;
			pressure = factor;
			var (low, high) = next switch
			{
				EpisodeStage.Minor => (5, 20), EpisodeStage.Moderate => (15, 60),
				EpisodeStage.Severe => (30, 180), _ => (60, 300)
			};
			Until = Math.Min(Deadline, now + low + (int)(Math.Min(.999999, Math.Max(0, durationRoll)) * (high - low + 1)));
		}
	}

	internal static class EpisodeRules
	{
		internal static bool PublicMood(CreatureMood mood) => MoodRules.IsHostile(mood) || mood == CreatureMood.Destructive;

		internal static bool NearbyListener(float distanceSquared, float range, bool dead, bool teleporting) =>
			!dead && !teleporting && range > 0 && distanceSquared <= range * range;

		internal static string Label(EpisodeStage stage, CreatureMood mood) => stage switch
		{
			EpisodeStage.Normal => "", EpisodeStage.Developing => "Warning · Developing", EpisodeStage.Recovery => "Recovering",
			_ => stage + " · " + mood
		};

		internal static EpisodeStage Cap(TemperamentRelationship r) =>
			r.Trust >= 100 && r.Reliability >= 100 && r.Bond >= 100 ? EpisodeStage.Normal :
			r.Trust >= 90 && r.Reliability >= 80 && r.Bond >= 80 ? EpisodeStage.Minor : EpisodeStage.Extreme;

		internal static EpisodeStage Severity(TemperamentRelationship r, double roll)
		{
			double progress = Math.Max(0, Math.Min(1, (r.Trust + r.Bond + r.Reliability) / 300d));
			double minor = .65 + .30 * progress;
			double moderate = progress <= .5 ? .25 - .16 * progress : .17 - .242 * (progress - .5);
			double extreme = progress <= .5 ? .02 - .034 * progress : .003 - .006 * (progress - .5);
			var stage = roll < minor ? EpisodeStage.Minor : roll < minor + moderate ? EpisodeStage.Moderate :
				roll < 1 - extreme ? EpisodeStage.Severe : EpisodeStage.Extreme;
			var cap = Cap(r);
			return stage > cap ? cap : stage;
		}

		internal static bool Opportunity(ref long accumulated, long elapsed, int interval)
		{
			if (interval <= 0 || elapsed <= 0 || elapsed > 20) return false;
			accumulated = Math.Max(0, Math.Min(interval - 1L, accumulated)) + Math.Min(10, elapsed);
			if (accumulated < interval) return false;
			accumulated -= interval;
			return true;
		}

		internal static double EmergencyRisk(double risk, double pressure, bool majorWildHit) =>
			majorWildHit && pressure >= 1.8 ? Math.Min(.03, .1 * risk) : 0;

		// Only families with an authorized movement executor can enter this table.
		internal static CreatureMood Family(EmotionAxes e, PersonalityAxes p, EpisodeStage severity, bool canFlee, double roll)
		{
			int fear = canFlee ? e.Fear * 2 + (100 - p.Courage) / 2 : 0;
			int pause = 15 + e.Fatigue * 2 + (100 - p.Energy) / 2;
			int wander = 10 + e.Boredom + p.Curiosity / 2;
			int independent = severity >= EpisodeStage.Moderate ? p.Independence + e.Anger / 2 : 0;
			double pick = Math.Min(.999999, Math.Max(0, roll)) * (fear + pause + wander + independent);
			return pick < fear ? CreatureMood.Scared : pick < fear + pause ? CreatureMood.Lazy :
				pick < fear + pause + wander ? CreatureMood.Distracted : CreatureMood.Independent;
		}
	}
}
