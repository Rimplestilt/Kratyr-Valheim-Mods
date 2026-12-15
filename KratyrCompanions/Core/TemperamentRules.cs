using System;

namespace Kratyr.Companions
{
	internal enum Wellbeing : byte { Unknown = 0, Distressed = 1, Unhappy = 2, Unsettled = 3, Neutral = 4, Happy = 5, Excellent = 6 }
	internal enum SpecificMood : byte
	{
		Unknown = 0, Settled = 1, Relaxed = 2, Serene = 3, Calm = 4,
		Content = 10, Happy = 11, Joyful = 12, Euphoric = 13,
		Comfortable = 20, Confident = 21, Emboldened = 22, Interested = 30, Excited = 31, Invigorated = 32,
		Annoyed = 40, Irritated = 41, Angry = 42, Furious = 43, Enraged = 44,
		Uneasy = 50, Nervous = 51, Frightened = 52, Panicked = 53,
		Tired = 60, Weary = 61, Exhausted = 62, Depleted = 63,
		Restless = 70, Bored = 71, Frustrated = 72, Lonely = 80, Melancholy = 81, Despondent = 82,
		Tense = 90, Stressed = 91, Overwhelmed = 92,
		Protective = 100, Bloodthirsty = 101, Playful = 102, Determined = 103, Homesick = 104, Resentful = 105,
		Overstimulated = 106, Insecure = 107, Affectionate = 108, Inspired = 109, Wary = 110, Relieved = 111,
		Curious = 112, Focused = 113, Restored = 114, Energetic = 115,
		Attuned = 120, Harmonized, Resonant, Unstable, Detached, Disrupted, Unbound, Overcharged,
		Calibrated = 135, Misaligned, Optimized, Inefficient, Underpowered, DepletedDrive, Overclocked, Stable, Serviced, Degraded, DriveHesitation
	}
	internal enum TemperamentEpisode : byte { Unknown = 0, None = 1 }
	internal enum AssignedOrder : byte { Unknown = 0, Follow = 1, Hold = 2, Wander = 3 }
	internal enum ObservedActivity : byte { Unknown = 0, Idle = 1, Moving = 2, Following = 3, Attacking = 4, Pursuing = 5, Traveling = 6 }
	internal enum ExceptionalState : byte { Unknown = 0, None = 1, Emboldened = 2, Invigorated = 3, Focused = 4, Restored = 5, Inspired = 6, Protective = 7, Bloodthirsty = 8, Determined = 9 }

	internal readonly struct PersonalityAxes
	{
		internal readonly byte Aggression, Courage, Curiosity, Sociability, Energy, Volatility, Independence, Patience, Sensitivity;
		internal PersonalityAxes(int aggression, int courage, int curiosity, int sociability, int energy, int volatility, int independence, int patience, int sensitivity)
		{
			Aggression = TemperamentRules.Axis(aggression); Courage = TemperamentRules.Axis(courage); Curiosity = TemperamentRules.Axis(curiosity);
			Sociability = TemperamentRules.Axis(sociability); Energy = TemperamentRules.Axis(energy); Volatility = TemperamentRules.Axis(volatility);
			Independence = TemperamentRules.Axis(independence); Patience = TemperamentRules.Axis(patience); Sensitivity = TemperamentRules.Axis(sensitivity);
		}
	}
	internal readonly struct EmotionAxes
	{
		internal readonly byte Happiness, Anger, Fear, Stress, Excitement, Fatigue, Boredom, Loneliness, Confidence;
		internal EmotionAxes(int happiness, int anger, int fear, int stress, int excitement, int fatigue, int boredom, int loneliness, int confidence)
		{
			Happiness = TemperamentRules.Axis(happiness); Anger = TemperamentRules.Axis(anger); Fear = TemperamentRules.Axis(fear);
			Stress = TemperamentRules.Axis(stress); Excitement = TemperamentRules.Axis(excitement); Fatigue = TemperamentRules.Axis(fatigue);
			Boredom = TemperamentRules.Axis(boredom); Loneliness = TemperamentRules.Axis(loneliness); Confidence = TemperamentRules.Axis(confidence);
		}
	}
	internal readonly struct MoodView
	{
		internal readonly Wellbeing General;
		internal readonly SpecificMood Primary, Secondary;
		internal readonly double ChangedAt;
		internal MoodView(Wellbeing general, SpecificMood primary, double changedAt, SpecificMood secondary = SpecificMood.Unknown)
		{ General = general; Primary = primary; Secondary = secondary; ChangedAt = changedAt; }
	}

	internal readonly struct TemperamentRelationship
	{
		internal readonly long Handler;
		internal readonly float Trust, Reliability, Bond, Difficulty, Chance, Reductions, StarCoefficient;
		internal readonly int Leadership, Stars;
		internal TemperamentRelationship(long handler, float trust, float reliability, float bond, int leadership,
			int stars, float difficulty, float chance, float reductions, float starCoefficient)
		{
			Handler = handler; Trust = trust; Reliability = reliability; Bond = bond; Leadership = leadership;
			Stars = stars; Difficulty = difficulty; Chance = chance; Reductions = reductions; StarCoefficient = starCoefficient;
		}
		internal double Risk(double moodFactor) => TemperamentRules.Risk(Trust, Reliability, Bond, Leadership, Stars,
			moodFactor, Difficulty, Chance, Reductions, StarCoefficient);
	}

	internal static class TemperamentRules
	{
		private static readonly bool[] knownMoods = BuildMoodTable();
		private static bool[] BuildMoodTable()
		{
			var known = new bool[byte.MaxValue+1];
			foreach (SpecificMood mood in Enum.GetValues(typeof(SpecificMood))) known[(byte)mood]=true;
			return known;
		}
		internal static bool KnownMood(byte id) => knownMoods[id];

		internal static byte Axis(int value) => (byte)Math.Max(0, Math.Min(100, value));
		internal static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
		private static double Clamp(double value, double maximum) => Math.Max(0, Math.Min(maximum, value));

		internal static double Risk(double trust, double reliability, double bond, double leadership, int stars,
			double mood, double difficulty, double chance, double reductions, double starCoefficient = .30)
		{
			if (!Finite(trust) || !Finite(reliability) || !Finite(bond) || !Finite(leadership) || !Finite(mood)
				|| !Finite(difficulty) || !Finite(chance) || !Finite(reductions) || !Finite(starCoefficient)) return 0;
			double t = 1 - Clamp(trust, 100) / 100, r = 1 - Clamp(reliability, 100) / 100;
			double raw = (.045 + .24 * r) * t * t + .02 * r * r * (.4 + .6 * t);
			double star = 1 + Clamp(starCoefficient, 1) * Math.Sqrt(Math.Max(0, stars));
			return Clamp(raw * star * (1 - .75 * Clamp(bond, 100) / 100) * (1 - .65 * Clamp(leadership, 120) / 120)
				* Clamp(mood, 2.5) * Clamp(difficulty, 10) * (Clamp(chance, 100) / 12) * Clamp(reductions, 1), .90);
		}

		internal static double Score(EmotionAxes e) => Clamp(50 + .30 * (e.Happiness - 50) + .20 * (e.Confidence - 50)
			+ .08 * (e.Excitement - 30) - .22 * Math.Max(0, e.Stress - 20) - .18 * Math.Max(0, e.Fatigue - 25)
			- .25 * Math.Max(0, e.Anger - 20) - .25 * Math.Max(0, e.Fear - 20)
			- .12 * Math.Max(0, e.Loneliness - 20) - .10 * Math.Max(0, e.Boredom - 20), 100);

		// Wellbeing anchors (extreme distress through excellent). Interpolate between adjacent anchors.
		private static readonly int[] PressureScores = { 0, 19, 35, 50, 65, 80 };
		private static readonly double[] PressureFactors = { 2.5, 1.8, 1.3, 1, .55, .35 };
		internal static double MoodFactor(double score)
		{
			if (!Finite(score)) return 1;
			score = Clamp(score, 100);
			for (int i = 1; i < PressureScores.Length; i++)
				if (score <= PressureScores[i])
				{
					double fraction = (score - PressureScores[i-1]) / (PressureScores[i] - PressureScores[i-1]);
					return PressureFactors[i-1] + fraction * (PressureFactors[i] - PressureFactors[i-1]);
				}
			return PressureFactors[PressureFactors.Length-1];
		}

		internal static double MoodFactor(EmotionAxes emotions)
		{
			double score = Score(emotions);
			int alarm = Math.Max(emotions.Fear, Math.Max(emotions.Stress, emotions.Anger));
			if (alarm >= 95) return 2.5;
			return MoodFactor(alarm >= 85 ? Math.Min(score, 34) : score);
		}


		private static readonly int[] Lower = { 0, 0, 20, 35, 45, 60, 80 };
		private static Wellbeing Band(double score)
		{
			for (int i = Lower.Length - 1; i > 1; i--)
				if (score >= Lower[i]) return (Wellbeing)i;
			return Wellbeing.Distressed;
		}
		internal static MoodView Project(EmotionAxes e, double seconds, MoodView previous = default, SpecificMood combined = SpecificMood.Unknown)
		{
			double now = Finite(seconds) ? Math.Max(0, seconds) : 0;
			double score = Score(e);
			int alarm = Math.Max(e.Anger, Math.Max(e.Fear, e.Stress));
			Wellbeing band = Band(score);
			if (alarm >= 95) band = Wellbeing.Distressed;
			else if (alarm >= 85 && band > Wellbeing.Unhappy) band = Wellbeing.Unhappy;
			bool history = previous.General >= Wellbeing.Distressed && previous.General <= Wellbeing.Excellent
				&& previous.ChangedAt <= now && previous.ChangedAt >= 0;
			if (history && alarm < 85)
			{
				if (now - previous.ChangedAt < 20) return previous;
				// The candidate score tops out at 80.6. Excellent must enter at 80.
				int riseMargin = previous.General == Wellbeing.Happy ? 0 : 2;
				int fallMargin = previous.General == Wellbeing.Excellent ? 4 : 2;
				if (band > previous.General && score < Lower[(int)previous.General + 1] + riseMargin
					|| band < previous.General && score >= Lower[(int)previous.General] - fallMargin) band = previous.General;
			}
			var mood = Salient(e, history && alarm < 85 ? previous.Primary : SpecificMood.Unknown, out var secondary);
			if (combined!=SpecificMood.Unknown && alarm<85)
			{
				secondary=mood==SpecificMood.Settled || mood==combined ? SpecificMood.Unknown : mood;
				mood=combined;
			}
			return history && previous.General == band && previous.Primary == mood && previous.Secondary == secondary ? previous : new MoodView(band, mood, now, secondary);
		}

		private static readonly (int Start, SpecificMood Mood)[] Anger = { (20, SpecificMood.Annoyed), (40, SpecificMood.Irritated), (60, SpecificMood.Angry), (80, SpecificMood.Furious), (95, SpecificMood.Enraged) };
		private static readonly (int, SpecificMood)[] Fear = { (20, SpecificMood.Uneasy), (40, SpecificMood.Nervous), (60, SpecificMood.Frightened), (85, SpecificMood.Panicked) };
		private static readonly (int, SpecificMood)[] Stress = { (20, SpecificMood.Tense), (45, SpecificMood.Stressed), (75, SpecificMood.Overwhelmed) };
		private static readonly (int, SpecificMood)[] Fatigue = { (25, SpecificMood.Tired), (50, SpecificMood.Weary), (75, SpecificMood.Exhausted), (95, SpecificMood.Depleted) };
		private static readonly (int, SpecificMood)[] Boredom = { (25, SpecificMood.Restless), (50, SpecificMood.Bored), (75, SpecificMood.Frustrated) };
		private static readonly (int, SpecificMood)[] Loneliness = { (25, SpecificMood.Lonely), (50, SpecificMood.Melancholy), (75, SpecificMood.Despondent) };
		private static readonly (int, SpecificMood)[] Excitement = { (40, SpecificMood.Interested), (60, SpecificMood.Excited), (80, SpecificMood.Invigorated) };
		private static readonly (int, SpecificMood)[] Happiness = { (55, SpecificMood.Content), (65, SpecificMood.Happy), (80, SpecificMood.Joyful), (95, SpecificMood.Euphoric) };
		private static readonly (int, SpecificMood)[] Confidence = { (55, SpecificMood.Comfortable), (70, SpecificMood.Confident), (85, SpecificMood.Emboldened) };

		private static SpecificMood Salient(EmotionAxes e, SpecificMood previous, out SpecificMood secondary)
		{
			SpecificMood mood = SpecificMood.Settled;
			int best = 0, second = 0;
			var runnerUp = SpecificMood.Unknown;
			void Consider(int value, (int Start, SpecificMood Mood)[] bands)
			{
				int strength = value - bands[0].Start + 1;
				if (strength <= 0 || strength <= second) return;
				var candidate = bands[0].Mood;
				foreach (var band in bands)
				{
					int threshold = band.Start;
					if (previous >= bands[0].Mood && previous <= bands[bands.Length-1].Mood)
						threshold += band.Mood > previous ? 2 : -2;
					if (value < threshold) break;
					candidate = band.Mood;
				}
				if (strength > best)
				{
					second = best; runnerUp = mood;
					best = strength; mood = candidate;
				}
				else if (strength > second) { second = strength; runnerUp = candidate; }
			}
			// Compare intensity above the onset for each family. Equal pressure keeps the earlier warning.
			Consider(e.Anger, Anger);
			Consider(e.Fear, Fear);
			Consider(e.Stress, Stress);
			Consider(e.Fatigue, Fatigue);
			Consider(e.Boredom, Boredom);
			Consider(e.Loneliness, Loneliness);
			Consider(e.Excitement, Excitement);
			Consider(e.Happiness, Happiness);
			Consider(e.Confidence, Confidence);
			secondary = second >= 20 && best - second <= 8 ? runnerUp : SpecificMood.Unknown;
			if (best == 0 && e.Anger < 10 && e.Fear < 10 && e.Stress < 10 && e.Excitement < 25)
				return e.Happiness >= 50 && e.Confidence >= 45 ? SpecificMood.Serene : SpecificMood.Relaxed;
			if (best == 0 && e.Anger < 10 && e.Fear < 15 && e.Stress < 15) return SpecificMood.Calm;
			return mood;
		}
	}
}
