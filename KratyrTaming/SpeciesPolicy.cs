using System;
using System.Collections.Generic;
using System.IO;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Kratyr.Taming
{
	public sealed class TamingRules
	{
		public string Policy { get; set; }
		internal bool PassiveAnimal;
		public string[] WildFoods { get; set; }
		public string[] MaintenanceFoods { get; set; }
		public float? DurationSeconds { get; set; }
		public float? FedSeconds { get; set; }
		public float? SearchIntervalSeconds { get; set; }
		public int? MaximumStars { get; set; }
		public float? MinimumSkill { get; set; }
		public string[] RequiredWorldKeys { get; set; }

		internal void Apply(TamingRules next)
		{
			if (next == null) return;
			Policy = next.Policy ?? Policy;
			WildFoods = next.WildFoods ?? WildFoods;
			MaintenanceFoods = next.MaintenanceFoods ?? MaintenanceFoods;
			DurationSeconds = next.DurationSeconds ?? DurationSeconds;
			FedSeconds = next.FedSeconds ?? FedSeconds;
			SearchIntervalSeconds = next.SearchIntervalSeconds ?? SearchIntervalSeconds;
			MaximumStars = next.MaximumStars ?? MaximumStars;
			MinimumSkill = next.MinimumSkill ?? MinimumSkill;
			RequiredWorldKeys = next.RequiredWorldKeys ?? RequiredWorldKeys;
		}

		internal void Validate()
		{
			if (Policy != null && Policy != "inherit" && Policy != "enable" && Policy != "deny")
				throw new FormatException("Unknown taming policy " + Policy);
			CheckNumber(DurationSeconds, 0.01f, 31536000f, "durationSeconds");
			CheckNumber(FedSeconds, 0.01f, 31536000f, "fedSeconds");
			CheckNumber(SearchIntervalSeconds, 0.1f, 86400f, "searchIntervalSeconds");
			CheckNumber(MinimumSkill, 0f, 500f, "minimumSkill");
			if (MaximumStars < -1) throw new FormatException("maximumStars must be -1 or greater.");
			CheckIds(WildFoods);
			CheckIds(MaintenanceFoods);
			CheckIds(RequiredWorldKeys);
		}

		private static void CheckNumber(float? value, float min, float max, string field)
		{
			if (value.HasValue && (float.IsNaN(value.Value) || value < min || value > max))
				throw new FormatException("Invalid " + field);
		}

		internal static void CheckIds(string[] ids)
		{
			if (ids == null) return;
			var seen = new HashSet<string>(StringComparer.Ordinal);
			foreach (string id in ids)
				if (string.IsNullOrWhiteSpace(id) || id != id.Trim() || !seen.Add(id))
					throw new FormatException("Empty, repeated or malformed ID: " + id);
		}
	}

	public class RuleGroup
	{
		public TamingRules Taming { get; set; }
		public SexRule Sex { get; set; }
		public BreedingRule Breeding { get; set; }
	}

	public sealed class SpeciesEntry : RuleGroup
	{
		public string[] Groups { get; set; }
		public string DietPreset { get; set; }
		public bool PassiveAnimal { get; set; }
	}

	public sealed class SpeciesDocument
	{
		public int SchemaVersion { get; set; }
		public bool? ReadKnownLegacySex { get; set; }
		public RuleGroup Defaults { get; set; }
		public Dictionary<string, RuleGroup> Groups { get; set; }
		public Dictionary<string, SpeciesEntry> Species { get; set; }

		internal static Dictionary<string, TamingRules> Parse(string yaml) => Parse(yaml, out _);

		internal static Dictionary<string, TamingRules> Parse(string yaml, out Dictionary<string, BiologyProfile> biology)
		{
			if (string.IsNullOrWhiteSpace(yaml) || yaml.Length > 256 * 1024)
				throw new InvalidDataException("Species YAML must contain 1–262144 characters.");
			var reader = new DeserializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance)
				.WithDuplicateKeyChecking().Build();
			var doc = reader.Deserialize<SpeciesDocument>(yaml);
			if (doc == null || doc.SchemaVersion != 1 || doc.Species == null)
				throw new FormatException("Expected schemaVersion 1 and a species map.");
			biology = BiologyProfile.Reviewed();
			if (doc.ReadKnownLegacySex == true)
				foreach (var id in new[]{"Bjorn","Wolf","Wolf_cub","Lox","Lox_Calf","Boar","Deer"})
					biology[id].ReadZephyrfitSex = doc.Defaults?.Sex?.ReadZephyrfitSex ?? true;
			doc.Defaults?.Taming?.Validate();
			doc.Defaults?.Sex?.Validate();
			doc.Defaults?.Breeding?.Validate();
			var groups = doc.Groups ?? new Dictionary<string, RuleGroup>();
			foreach (var group in groups)
			{
				TamingRules.CheckIds(new[] { group.Key });
				if (group.Value?.Taming == null && group.Value?.Sex == null && group.Value?.Breeding == null) throw new FormatException("Empty group " + group.Key);
				group.Value.Taming?.Validate();
				group.Value.Sex?.Validate();
				group.Value.Breeding?.Validate();
			}
			var result = new Dictionary<string, TamingRules>(StringComparer.Ordinal);
			foreach (var pair in doc.Species)
			{
				TamingRules.CheckIds(new[] { pair.Key });
				if (pair.Value == null) throw new FormatException("Empty species " + pair.Key);
				var rules = new TamingRules { Policy = "inherit", MaximumStars = -1, MinimumSkill = 0 };
				biology.TryGetValue(pair.Key, out var bio);
				bio ??= new BiologyProfile();
				// Upgrade older Neck taming entries before applying any explicit host choices.
				if(pair.Key=="Neck") bio.Mode=BirthMode.EggLaying;
				bio.Apply(doc.Defaults);
				rules.Apply(doc.Defaults?.Taming);
				if (pair.Value.DietPreset != null)
				{
					bool denied = rules.Policy == "deny";
					rules.Apply(Standalone.Preset(pair.Value.DietPreset));
					if (denied) rules.Policy = "deny";
				}
				TamingRules.CheckIds(pair.Value.Groups);
				foreach (string group in pair.Value.Groups ?? Array.Empty<string>())
				{
					if (!groups.TryGetValue(group, out var entry))
						throw new FormatException(pair.Key + " references missing group " + group);
					bio.Apply(entry);
					rules.Apply(entry.Taming);
				}
				pair.Value.Sex?.Validate();
				pair.Value.Breeding?.Validate();
				bio.Apply(pair.Value);
				bio.Validate(pair.Key);
				biology[pair.Key] = bio;
				pair.Value.Taming?.Validate();
				rules.Apply(pair.Value.Taming);
				rules.PassiveAnimal = pair.Value.PassiveAnimal;
				result.Add(pair.Key, rules);
			}
			return result;
		}
	}
}
