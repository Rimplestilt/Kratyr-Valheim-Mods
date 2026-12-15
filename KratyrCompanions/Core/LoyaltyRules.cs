using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace Kratyr.Companions
{
	internal readonly struct LoyaltyProfile
	{
		internal readonly float StartMin, StartMax, EffectMin, EffectMax, Difficulty, GainScale, LossScale, StartingStarPenalty;
		internal float Start => (StartMin + StartMax) * 0.5f;
		internal LoyaltyProfile(float startMin, float startMax, float effectMin, float effectMax, float gainScale = 1f,
			float lossScale = 1f, float difficulty = 1f, float startingStarPenalty = 4f)
		{
			StartMin = startMin;
			StartMax = startMax;
			EffectMin = effectMin;
			EffectMax = effectMax;
			Difficulty = difficulty;
			GainScale = gainScale;
			LossScale = lossScale;
			StartingStarPenalty = startingStarPenalty;
		}
	}

	internal sealed class LoyaltyRules
	{
		internal const string OldDefaultSpecies = "Troll:42,3,0.65,1.35";
		internal const long WildMemorySeconds = 3600;
		internal static float RetameCredit(long age) => age < 0 || age >= WildMemorySeconds ? 0f
			: age <= 900 ? .5f : .5f * (WildMemorySeconds - age) / (WildMemorySeconds - 900);
		internal static float WildBondFraction(long age) => age < 0 || age >= WildMemorySeconds ? 0f
			: .5f * (WildMemorySeconds - age) / WildMemorySeconds;
		internal const float NeglectFloor = 30f;
		internal readonly bool Enabled;
		internal readonly string Species;
		internal readonly float BondPerMinute, Feed, Pet, BattleLoss, HandlerLoss, NeglectPerHour, RiskPercent;
		internal readonly int PetSeconds, GraceMinutes, CheckSeconds;
		internal readonly MoodOptions Moods;
		internal readonly TemperamentProfiles Foundation;
		internal bool OriginProfiles { get; set; }
		internal bool DriveFaults { get; set; }
		internal OriginSources Sources { get; set; }
		internal ImmersionPolicy Immersion { get; set; }
		internal CarePolicy Care { get; set; }
		internal bool DynamicSelected { get; set; }
		private readonly Dictionary<string, LoyaltyProfile> species = new Dictionary<string, LoyaltyProfile>(StringComparer.OrdinalIgnoreCase);
		private static readonly Dictionary<string, LoyaltyProfile> roster = LoadRoster();

		internal LoyaltyRules(bool enabled, string speciesRules, float bond, float feed, float pet, int petSeconds,
			float battleLoss, float handlerLoss, int graceMinutes, float neglectPerHour, int checkSeconds, float riskPercent, MoodOptions moods, TemperamentProfiles foundation = null)
		{
			Enabled = enabled;
			Species = speciesRules ?? "";
			BondPerMinute = bond;
			Feed = feed;
			Pet = pet;
			PetSeconds = petSeconds;
			BattleLoss = battleLoss;
			HandlerLoss = handlerLoss;
			GraceMinutes = graceMinutes;
			NeglectPerHour = neglectPerHour;
			CheckSeconds = checkSeconds;
			RiskPercent = riskPercent;
			Moods = moods;
			Foundation = foundation;
			DynamicSelected = foundation?.Episodes == true;
			foreach (var entry in Species.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
			{
				var pair = entry.Split(':');
				if (pair.Length != 2 || string.IsNullOrWhiteSpace(pair[0])) continue;
				string prefab = pair[0].Trim();
				var values = pair[1].Split(',');
				if (values.Length == 4 && Number(values[0], 1, 100, out float start)
					&& Number(values[1], 0, 10, out float difficulty) && Number(values[2], 0, 10, out float gain)
					&& Number(values[3], 0, 10, out float loss))
				{
					var baseline = Profile(prefab, false, IsDomesticated(prefab), 0f);
					species[prefab] = new LoyaltyProfile(start, start, baseline.EffectMin, baseline.EffectMax, gain, loss, difficulty);
				}
				else if ((values.Length == 6 || values.Length == 7) && Number(values[0], 1, 100, out float startMin)
					&& Number(values[1], startMin, 100, out float startMax) && Number(values[2], 0, 100, out float effectMin)
					&& Number(values[3], effectMin, 100, out float effectMax) && Number(values[4], 0, 10, out gain)
					&& Number(values[5], 0, 10, out loss))
				{
					difficulty = 1f;
					if (values.Length == 7 && !Number(values[6], 0, 10, out difficulty)) continue;
					species[prefab] = new LoyaltyProfile(startMin, startMax, effectMin, effectMax, gain, loss, difficulty);
				}
			}
		}

		private static Dictionary<string, LoyaltyProfile> LoadRoster()
		{
			var profiles = new Dictionary<string, LoyaltyProfile>(StringComparer.OrdinalIgnoreCase);
			using (var stream = typeof(LoyaltyRules).Assembly.GetManifestResourceStream("Kratyr.Companions.CreatureLoyaltyTuning.csv"))
			{
				if (stream == null) return profiles;
				using (var reader = new StreamReader(stream))
				{
					string[] header = reader.ReadLine()?.Split(',');
					if (header == null) return profiles;
					int[] columns = Array.ConvertAll(new[] { "Starting loyalty min", "Starting loyalty max", "Effectiveness min",
						"Effectiveness max", "Loyalty gain x", "Loyalty loss x" }, name => Array.IndexOf(header, name));
					if (Array.Exists(columns, index => index < 0)) return profiles;
					var csv = new Regex(@",(?=(?:[^""]*""[^""]*"")*[^""]*$)");
					string line;
					while ((line = reader.ReadLine()) != null)
					{
						var fields = csv.Split(line);
						if (fields.Length != header.Length) continue;
						if (Number(fields[columns[0]], 1, 100, out float min)
							&& Number(fields[columns[1]], min, 100, out float max)
							&& Number(fields[columns[2]], 0, 100, out float effectMin)
							&& Number(fields[columns[3]], effectMin, 100, out float effectMax)
							&& Number(fields[columns[4]], 0, 10, out float gain) && Number(fields[columns[5]], 0, 10, out float loss))
							profiles[fields[0]] = new LoyaltyProfile(min, max, effectMin, effectMax, gain, loss);
					}
				}
			}
			return profiles;
		}

		private static bool Number(string value, float min, float max, out float number) =>
			float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && number >= min && number <= max;

		internal LoyaltyProfile Profile(string prefab, bool summon, bool domestic, float health)
		{
			if (species.TryGetValue(prefab, out var entry)) return entry;
			if (summon) return new LoyaltyProfile(70f, 100f, 85f, 100f, startingStarPenalty: 0f);
			if (roster.TryGetValue(prefab, out entry)) return entry;
			if (domestic) return new LoyaltyProfile(50f, 66f, 85f, 98f);
			float power = Clamp(health / 500f, 0f, 2f);
			return new LoyaltyProfile(34f - power * 8f, 50f - power * 8f, 42f - power * 8f, 64f - power * 8f);
		}

		internal static float Initial(LoyaltyProfile profile, int stars, float roll = 0.5f) =>
			Clamp(profile.StartMin + (profile.StartMax - profile.StartMin) * roll - stars * profile.StartingStarPenalty, 1f, 100f);
		internal static float RollInitialTrust(LoyaltyProfile profile, int stars, float first, float second, float third) =>
			Initial(profile, stars, (first + second + third) / 3f);
		internal static float InitialEffectiveness(LoyaltyProfile profile, float roll) =>
			Clamp(profile.EffectMin + (profile.EffectMax - profile.EffectMin) * roll, 0f, 100f);
		internal static float LeadershipFactor(int level) => Clamp(level / 120f, 0f, 1f);
		internal static float Clamp(float value, float min, float max) => Math.Max(min, Math.Min(max, value));
		internal static bool IsDomesticated(string prefab) => Domestic.Contains(prefab);
		private static readonly HashSet<string> Domestic = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"Boar", "Wolf", "Lox", "Hen", "Chicken", "Asksvin", "Bjorn", "Moose", "Neck"
		};

		internal float Neglect(float loyalty, double hours, LoyaltyProfile profile) =>
			Math.Min(Math.Max(0f, loyalty - NeglectFloor), (float)Math.Max(0, hours) * NeglectPerHour * profile.LossScale);
		internal float Hurt(float healthLost, float maxHealth, bool handler, LoyaltyProfile profile) =>
			(Clamp(healthLost / Math.Max(1f, maxHealth), 0f, 1f) * BattleLoss + (handler ? HandlerLoss : 0f)) * profile.LossScale;
	}
}
