using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Configuration;
using YamlDotNet.RepresentationModel;

namespace Kratyr.Companions
{
	internal sealed class TamedProgressionConfig
	{
		internal const int MaxYamlLength = 32000;
		private const string Section = "Tamed Creature Progression";
		private const string TemplateResource = "Kratyr.Companions.TamedCreatureStats.yaml";
		internal readonly ConfigEntry<bool> Enabled, Existing, Offspring, Standalone, FallbackWhenDisabled, ShowStats, SummonBonuses;
		internal readonly ConfigEntry<bool> TameTrust, TameBond, SummonTrust, SummonBond;
		internal readonly ConfigEntry<float> BondGraceDays, BondLossPerDay;
		private string path, rejected;
		private DateTime lastEdit;
		internal string Yaml { get; private set; } = "";
		internal TamedProgressionRules Rules { get; private set; } = new TamedProgressionRules();
		private float nextFileCheck;
		private bool missingYamlLogged;

		internal TamedProgressionConfig(ConfigFile config)
		{
			Enabled = config.Bind(Section, "Enabled", true, "Host: enable tame progression and companion Trust and Bond stat bonuses.");
			Existing = config.Bind(Section, "ApplyToExistingTames", true, "Host: adopt older tames with saved evidence of completed taming.");
			Offspring = config.Bind(Section, "ApplyToOffspring", true, "Host: grant progression to documented natural offspring.");
			Standalone = config.Bind(Section, "EnableStandaloneTaming", true, "Register a Jotunn Taming skill when Balrond Extra Skills is absent. Match on all peers and restart.");
			FallbackWhenDisabled = config.Bind(Section, "FallbackWhenBalrondTamingDisabled", false, "Allow the standalone skill when Balrond deliberately disables Taming. Match on all peers and restart.");
			ShowStats = config.Bind(Section, "ShowStatBreakdown", true, "Local: display eligible creatures' progression in the inspector.");
			SummonBonuses = config.Bind(Section, "SummonTrustAndBondBonuses", true, "Host: master switch for the individual summon stat bonuses.");
			TameTrust = config.Bind(Section, "TameTrustBonuses", true, "Host: apply Trust HP and damage bonuses to natural tames.");
			TameBond = config.Bind(Section, "TameBondBonuses", true, "Host: apply Bond HP, damage and speed bonuses to natural tames.");
			SummonTrust = config.Bind(Section, "SummonTrustBonuses", false, "Host: apply Trust HP and damage bonuses to managed summons.");
			SummonBond = config.Bind(Section, "SummonBondBonuses", true, "Host: apply Bond HP, damage and speed bonuses to managed summons.");
			BondGraceDays = config.Bind("Bond", "GraceDays", 3f,
				new ConfigDescription("Host: in-game days away before a personal Bond starts to decay.", new AcceptableValueRange<float>(0f, 365f)));
			BondLossPerDay = config.Bind("Bond", "LossPerDay", 5f,
				new ConfigDescription("Host: Bond points lost per in-game day after the grace period. 0 disables neglect loss.", new AcceptableValueRange<float>(0f, 100f)));
		}

		internal void PollHost(float now)
		{
			if (now < nextFileCheck) return;
			nextFileCheck = now + 4f;
			try
			{
				if (path == null)
				{
					var folder = Path.Combine(Paths.ConfigPath, "KratyrCompanions");
					Directory.CreateDirectory(folder);
					var candidate = Path.Combine(folder, "TamedCreatureStats.yaml");
					if (!File.Exists(candidate))
					{
						using var template = typeof(TamedProgressionConfig).Assembly.GetManifestResourceStream(TemplateResource)
							?? throw new InvalidOperationException("The default tame stat configuration is missing.");
						using var file = new FileStream(candidate, FileMode.CreateNew, FileAccess.Write);
						template.CopyTo(file);
					}
					path = candidate;
				}
				var info = new FileInfo(path);
				if (info.LastWriteTimeUtc == lastEdit) return;
				lastEdit = info.LastWriteTimeUtc;
				if (info.Length > MaxYamlLength * 4L) throw new FormatException("Configuration file is too large.");
				string text = File.ReadAllText(path);
				if (text == Yaml || text == rejected) return;
				rejected = text;
				Rules = Parse(text);
				Yaml = text;
				rejected = null;
			}
			catch (FileNotFoundException ex) when (ex.FileName?.IndexOf("YamlDotNet", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				if (!missingYamlLogged) Plugin.Log.LogWarning("Tamed progression uses built-in defaults until the shared YamlDotNet library is installed.");
				missingYamlLogged = true;
			}
			catch (Exception ex) { Plugin.Log.LogWarning("TamedCreatureStats.yaml: keeping last valid settings. " + ex.Message); }
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		internal static TamedProgressionRules Parse(string text)
		{
			if (text.Length > MaxYamlLength) throw new FormatException("Maximum length is " + MaxYamlLength + " characters.");
			var document = new YamlStream();
			document.Load(new StringReader(text));
			if (document.Documents.Count != 1 || !(document.Documents[0].RootNode is YamlMappingNode root))
				throw new FormatException("Expected one mapping document.");
			var result = new TamedProgressionRules();
			YamlMappingNode creatures = null;
			bool haveVersion = false;
			foreach (var field in root.Children)
			{
				switch (Scalar(field.Key, "root"))
				{
					case "ConfigVersion":
						haveVersion = Scalar(field.Value, "ConfigVersion") == "1";
						break;
					case "Defaults":
						result.Defaults = ReadProfile(Mapping(field.Value, "Defaults"), result.Defaults, "Defaults");
						break;
					case "Creatures": creatures = Mapping(field.Value, "Creatures"); break;
					case "StandaloneXP": ReadExperience(Mapping(field.Value, "StandaloneXP"), result); break;
					default: throw new FormatException("Unknown root field " + field.Key + ".");
				}
			}
			if (!haveVersion) throw new FormatException("ConfigVersion must be 1.");
			if (creatures?.Children.Count > 1000) throw new FormatException("Maximum number of creature entries is 1000.");
			if (creatures != null)
				foreach (var field in creatures.Children)
				{
					string name = Scalar(field.Key, "Creatures");
					if (string.IsNullOrWhiteSpace(name) || name.EndsWith("(Clone)", StringComparison.Ordinal))
						throw new FormatException("Expected a prefab ID in Creatures.");
					result.Overrides.Add(name, ReadProfile(Mapping(field.Value, name), result.BaseProfile, name));
				}
			return result;
		}

		private static YamlMappingNode Mapping(YamlNode node, string path)
			=> node as YamlMappingNode ?? throw new FormatException(path + " must be a mapping.");
		private static string Scalar(YamlNode node, string path)
			=> (node as YamlScalarNode)?.Value ?? throw new FormatException(path + " must be a scalar.");
		private static bool Toggle(YamlNode node, string path)
			=> bool.TryParse(Scalar(node, path), out bool value) ? value : throw new FormatException(path + " must be true or false.");
		private static float Number(YamlNode node, string path, float minimum, float maximum)
		{
			if (!float.TryParse(Scalar(node, path), NumberStyles.Float, CultureInfo.InvariantCulture, out float value)
				|| !TamedStatRules.Finite(value) || value < minimum || value > maximum)
				throw new FormatException(path + " must be a finite number from " + minimum + " to " + maximum + ".");
			return value;
		}
		private static TamedStatProfile ReadProfile(YamlMappingNode node, TamedStatProfile profile, string path)
		{
			foreach (var field in node.Children)
			{
				string key = Scalar(field.Key, path), location = path + "." + key;
				switch (key)
				{
					case "Enabled": profile.Enabled = Toggle(field.Value, location); break;
					case "StarScalingBlend": profile.StarScalingBlend = Number(field.Value, location, 0f, 1f); break;
					case "StackingMode":
						if (Scalar(field.Value, location) != "Additive") throw new FormatException(location + " supports Additive.");
						break;
					case "Domestication":
						bool unused = true;
						var domestication = Mapping(field.Value, location);
						ReadBonuses(domestication, ref profile.Domestication, ref unused, location, false);
						foreach (var keyNode in domestication.Children.Keys)
						{
							string bonusName = Scalar(keyNode, location);
							if (bonusName == "HealthBonus") profile.DomesticOverrides |= 1;
							if (bonusName == "DamageBonus") profile.DomesticOverrides |= 2;
						}
						break;
					case "TamingSkill": profile.Taming = ReadSkill(Mapping(field.Value, location), profile.Taming, location); break;
					case "Leadership": profile.Leadership = ReadSkill(Mapping(field.Value, location), profile.Leadership, location); break;
					case "Loyalty":
					case "TrustAndBond":
						ReadBonuses(Mapping(field.Value, location), ref profile.Loyalty, ref profile.LoyaltyEnabled, location, true);
						break;
					default: throw new FormatException("Unknown field " + location + ".");
				}
			}
			return profile;
		}
		private static SkillBonus ReadSkill(YamlMappingNode node, SkillBonus skill, string path)
		{
			foreach (var field in node.Children)
			{
				string key = Scalar(field.Key, path), location = path + "." + key;
				if (key == "Enabled") skill.Enabled = Toggle(field.Value, location);
				else if (key == "ReferenceLevel") skill.Reference = Number(field.Value, location, 1f, 500f);
				else SetBonus(ref skill.Maximum, key, field.Value, location, true);
			}
			return skill;
		}
		private static void ReadBonuses(YamlMappingNode node, ref StatBonus bonus, ref bool enabled, string path, bool maximum)
		{
			foreach (var field in node.Children)
			{
				string key = Scalar(field.Key, path), location = path + "." + key;
				if (maximum && key == "Enabled") enabled = Toggle(field.Value, location);
				else SetBonus(ref bonus, key, field.Value, location, maximum);
			}
		}
		private static void SetBonus(ref StatBonus bonus, string key, YamlNode node, string path, bool maximum)
		{
			if (maximum && key.StartsWith("Max", StringComparison.Ordinal)) key = key.Substring(3);
			else if (maximum) throw new FormatException("Unknown field " + path + ".");
			switch (key)
			{
				case "HealthBonus": bonus.Health = Number(node, path, 0f, 10f); break;
				case "DamageBonus": bonus.Damage = Number(node, path, 0f, 10f); break;
				case "MovementSpeedBonus": bonus.Movement = Number(node, path, 0f, 2f); break;
				case "AttackSpeedBonus": bonus.AttackSpeed = Number(node, path, 0f, 2f); break;
				default: throw new FormatException("Unknown field " + path + ".");
			}
		}
		private static void ReadExperience(YamlMappingNode node, TamedProgressionRules rules)
		{
			foreach (var field in node.Children)
			{
				string key = Scalar(field.Key, "StandaloneXP"), path = "StandaloneXP." + key;
				switch (key)
				{
					case "Multiplier": rules.XpMultiplier = Number(field.Value, path, 0f, 20f); break;
					case "Completion": rules.CompletionXp = Number(field.Value, path, 0f, 100f); break;
					case "Progress": rules.ProgressXp = Number(field.Value, path, 0f, 100f); break;
					case "Feeding": rules.FeedingXp = Number(field.Value, path, 0f, 100f); break;
					case "Breeding": rules.BreedingXp = Number(field.Value, path, 0f, 100f); break;
					default: throw new FormatException("Unknown field " + path + ".");
				}
			}
		}

	}

	internal sealed class TamedProgressionRules
	{
		internal TamedStatProfile Defaults = TamedStatProfile.Default;
		internal readonly Dictionary<string, TamedStatProfile> Overrides = new Dictionary<string, TamedStatProfile>(StringComparer.Ordinal);
		internal float XpMultiplier = 1f, CompletionXp = 10f, ProgressXp = 0.25f, FeedingXp = 0.5f, BreedingXp = 2f;
		internal TamedStatProfile Profile(string name, string adult, out string preset)
		{
			if (Overrides.TryGetValue(name, out var profile)) { preset = name; return profile; }
			if (adult != null && Overrides.TryGetValue(adult, out profile)) { preset = adult; return profile; }
			preset = null;
			return BaseProfile;
		}
		internal TamedStatProfile BaseProfile
		{
			get
			{
				var profile = Defaults;
				var standard = TamedStatProfile.Default.Domestication;
				profile.DomesticOverrides = (profile.Domestication.Health != standard.Health ? 1 : 0)
					| (profile.Domestication.Damage != standard.Damage ? 2 : 0);
				return profile;
			}
		}
	}
}
