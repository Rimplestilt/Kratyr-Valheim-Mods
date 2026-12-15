using System;
using System.Collections.Generic;

namespace Kratyr.Companions
{
	internal enum TemperamentProfile : byte
	{
		Unknown = 0, Generic = 1, Boar = 2, Deer = 3, Wolf = 4, Lox = 5, Asksvin = 6,
		Troll = 7, Greydwarf = 8, Fuling = 9, Seeker = 10, Stone = 11,
		Summon = 12, Skeleton = 13, Spirit = 14, Elemental = 15
	}
	internal enum PersonalityLabel : byte
	{
		Unknown = 0, Calm = 1, Aggressive = 2, Timid = 3, Playful = 4, Affectionate = 5, Stoic = 6,
		Stubborn = 7, Curious = 8, Lethargic = 9, Energetic = 10, Dominant = 11, Sociable = 12,
		Solitary = 13, Temperamental = 14, Dutiful = 15, Gluttonous = 16, Adventurous = 17, EvenTempered = 18
	}
	internal enum Preference : byte { Unknown = 0, Quiet = 1, Company = 2, Exploration = 3, Meals = 4 }
	[Flags]
	internal enum TemperamentCapabilities : byte { None = 0, Eats = 1, Summoned = 2, PassiveAI = 4 }

	internal sealed class TemperamentProfiles
	{
		internal readonly string Overrides;
		internal readonly float StarCoefficient;
		internal readonly bool Shadow, Episodes;
		private readonly Dictionary<string, TemperamentProfile> overrides = new Dictionary<string, TemperamentProfile>(StringComparer.OrdinalIgnoreCase);
		private static readonly Dictionary<string, TemperamentProfile> Natural = new Dictionary<string, TemperamentProfile>(StringComparer.OrdinalIgnoreCase)
		{
			{ "Boar", TemperamentProfile.Boar }, { "Deer", TemperamentProfile.Deer }, { "Wolf", TemperamentProfile.Wolf },
			{ "Lox", TemperamentProfile.Lox }, { "Asksvin", TemperamentProfile.Asksvin }, { "Troll", TemperamentProfile.Troll },
			{ "Greydwarf", TemperamentProfile.Greydwarf }, { "Goblin", TemperamentProfile.Fuling }, { "Seeker", TemperamentProfile.Seeker },
			{ "StoneGolem", TemperamentProfile.Stone }
		};
		// Generator v1. All rows follow the explicit PersonalityAxes constructor order.
		private static readonly Dictionary<TemperamentProfile, PersonalityAxes> Centers = new Dictionary<TemperamentProfile, PersonalityAxes>
		{
			{ TemperamentProfile.Generic, new PersonalityAxes(50,50,50,50,50,50,50,50,50) },
			{ TemperamentProfile.Boar, new PersonalityAxes(42,50,44,48,40,30,74,58,38) },
			{ TemperamentProfile.Deer, new PersonalityAxes(20,24,58,56,77,62,48,37,79) },
			{ TemperamentProfile.Wolf, new PersonalityAxes(67,65,52,82,64,42,36,61,55) },
			{ TemperamentProfile.Lox, new PersonalityAxes(42,75,33,47,28,25,68,75,29) },
			{ TemperamentProfile.Asksvin, new PersonalityAxes(65,71,68,49,78,48,53,35,46) },
			{ TemperamentProfile.Troll, new PersonalityAxes(71,76,35,25,48,41,75,48,31) },
			{ TemperamentProfile.Greydwarf, new PersonalityAxes(42,43,78,62,69,67,50,39,53) },
			{ TemperamentProfile.Fuling, new PersonalityAxes(75,71,48,72,65,58,58,41,40) },
			{ TemperamentProfile.Seeker, new PersonalityAxes(80,72,40,57,73,55,69,38,41) },
			{ TemperamentProfile.Stone, new PersonalityAxes(43,77,35,32,31,24,59,79,26) },
			{ TemperamentProfile.Summon, new PersonalityAxes(49,60,49,49,52,45,41,62,50) },
			{ TemperamentProfile.Skeleton, new PersonalityAxes(54,68,34,42,53,29,25,77,27) },
			{ TemperamentProfile.Spirit, new PersonalityAxes(34,63,55,27,43,31,69,72,39) },
			{ TemperamentProfile.Elemental, new PersonalityAxes(58,62,52,37,76,79,57,33,57) }
		};

		internal TemperamentProfiles(string entries, float starCoefficient = .30f, bool shadow = false, bool episodes = false)
		{
			if (!TemperamentRules.Finite(starCoefficient) || starCoefficient < 0 || starCoefficient > 1) throw new FormatException("Invalid temperament star coefficient.");
			StarCoefficient = starCoefficient;
			Shadow = shadow;
			Episodes = shadow && episodes;
			Overrides = entries ?? "";
			if (Overrides.Length == 0) return;
			if (Overrides.Length > 4096) throw new FormatException("Temperament overrides exceed 4096 characters.");
			foreach (string entry in Overrides.Split(';'))
			{
				string[] pair = entry.Split('=');
				string name = pair[0].Trim();
				if (pair.Length != 2 || name.Length == 0 || name.Length > 100 || overrides.Count >= 64
					|| !Enum.TryParse(pair[1].Trim(), true, out TemperamentProfile profile)
					|| !string.Equals(profile.ToString(), pair[1].Trim(), StringComparison.OrdinalIgnoreCase)
					|| profile <= TemperamentProfile.Unknown || profile > TemperamentProfile.Elemental || char.IsDigit(pair[1].Trim()[0]) || overrides.ContainsKey(name))
					throw new FormatException("Expected at most 64 unique Prefab=Profile entries with named profiles.");
				overrides.Add(name, profile);
			}
		}

		internal TemperamentProfile Resolve(string prefab, bool construct, bool summon)
		{
			if (construct) return TemperamentProfile.Unknown;
			if (prefab != null && overrides.TryGetValue(prefab, out var exact) && (exact >= TemperamentProfile.Summon) == summon) return exact;
			if (summon) return string.Equals(prefab, "Skeleton_Friendly", StringComparison.OrdinalIgnoreCase) ? TemperamentProfile.Skeleton : TemperamentProfile.Summon;
			return prefab != null && Natural.TryGetValue(prefab, out var natural) ? natural : TemperamentProfile.Generic;
		}

		private struct Generator
		{
			private ulong state;
			internal Generator(long user, uint id)
			{
				unchecked { state = (ulong)user ^ ((ulong)id * 0x9e3779b97f4a7c15UL); }
			}
			private uint Next()
			{
				unchecked
				{
					ulong x = state += 0x9e3779b97f4a7c15UL;
					x = (x ^ (x >> 30)) * 0xbf58476d1ce4e5b9UL;
					x = (x ^ (x >> 27)) * 0x94d049bb133111ebUL;
					return (uint)((x ^ (x >> 31)) >> 32);
				}
			}
			internal int Range(int min, int max) => min + (int)(Next() % (uint)(max - min + 1));
			internal int Around(byte center) => center + Range(-14, 14) + Range(-14, 14);
		}

		internal static TemperamentRecord Generate(long user, uint id, TemperamentProfile profile, TemperamentCapabilities capabilities)
		{
			var rng = new Generator(user, id);
			var c = Centers[profile];
			var p = new PersonalityAxes(rng.Around(c.Aggression), rng.Around(c.Courage), rng.Around(c.Curiosity), rng.Around(c.Sociability),
				rng.Around(c.Energy), rng.Around(c.Volatility), rng.Around(c.Independence), rng.Around(c.Patience), rng.Around(c.Sensitivity));
			var e = new EmotionAxes(rng.Range(45,60), rng.Range(5,25), rng.Range(5,25), rng.Range(5,25), rng.Range(15,35),
				rng.Range(5,25), rng.Range(5,25), rng.Range(5,25), rng.Range(40,60));
			var preference = profile == TemperamentProfile.Boar && (capabilities & TemperamentCapabilities.Eats) != 0 && rng.Range(0, 1) == 0
				? Preference.Meals : p.Sociability >= 65 ? Preference.Company : p.Curiosity >= 65 ? Preference.Exploration : Preference.Quiet;
			var primary = Classify(p, preference);
			var secondary = primary == PersonalityLabel.Curious && p.Energy >= 70 ? PersonalityLabel.Energetic
				: primary == PersonalityLabel.Stubborn && preference == Preference.Meals ? PersonalityLabel.Gluttonous
				: primary == PersonalityLabel.Aggressive && p.Sociability >= 70 ? PersonalityLabel.Sociable : PersonalityLabel.Unknown;
			return new TemperamentRecord(profile, capabilities, primary, secondary, preference, p, e);
		}

		private static PersonalityLabel Classify(PersonalityAxes p, Preference preference)
		{
			int best = 59;
			var result = PersonalityLabel.EvenTempered;
			void Rate(int score, PersonalityLabel label) { if (score > best) { best = score; result = label; } }
			Rate((p.Patience + 100 - p.Volatility) / 2, PersonalityLabel.Calm);
			Rate((p.Aggression + p.Courage) / 2, PersonalityLabel.Aggressive);
			Rate((100 - p.Courage + p.Sensitivity) / 2, PersonalityLabel.Timid);
			if (p.Energy >= 60 && p.Sociability >= 60) Rate((p.Energy + p.Curiosity + p.Sociability) / 3 + 6, PersonalityLabel.Playful);
			Rate((p.Sociability + p.Patience) / 2, PersonalityLabel.Affectionate);
			Rate((p.Courage + 100 - p.Sensitivity + 100 - p.Volatility) / 3, PersonalityLabel.Stoic);
			Rate(p.Independence, PersonalityLabel.Stubborn);
			Rate(p.Curiosity, PersonalityLabel.Curious);
			Rate(100 - p.Energy, PersonalityLabel.Lethargic);
			Rate(p.Energy, PersonalityLabel.Energetic);
			Rate((p.Aggression + p.Courage + p.Independence) / 3 + 3, PersonalityLabel.Dominant);
			Rate(p.Sociability, PersonalityLabel.Sociable);
			Rate(100 - p.Sociability, PersonalityLabel.Solitary);
			Rate(p.Volatility, PersonalityLabel.Temperamental);
			Rate((100 - p.Independence + p.Patience) / 2, PersonalityLabel.Dutiful);
			Rate((p.Courage + p.Energy + p.Curiosity) / 3 + 2, PersonalityLabel.Adventurous);
			if (preference == Preference.Meals) Rate(70, PersonalityLabel.Gluttonous);
			return result;
		}
	}
}
