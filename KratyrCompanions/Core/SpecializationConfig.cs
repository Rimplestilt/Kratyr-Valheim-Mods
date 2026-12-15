using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using YamlDotNet.RepresentationModel;

namespace Kratyr.Companions
{
	internal sealed class SpecializationSettings
	{
		internal float AdditionalFollowerBonus = 0.10f, MaximumAdditionalBonus = 1f, MinimumEnemyHealth = 20f;
		internal SpecializationScaling Scaling = SpecializationScaling.Diminishing;
		internal float DiminishingCeiling = 1.5f;
		internal bool AllowWardenBreeding;
		internal readonly float[] SummonTraitWeights = { 50f, 40f, 9f, 1f };
		private static readonly float[] HardLimits = { 3f, 3f, 250f, 250f, 0.85f, 0.85f, 3f, 0.85f, 2f, 3f, 0.8f, 0.8f, 30f, 3f, 3f, 3f, 2f };
		internal readonly float[] EffectLimits = (float[])HardLimits.Clone();
		internal readonly float[,] Effects = {
			{ .30f, .35f, 15f, 10f, .20f, .15f, .25f, .50f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f },
			{ .40f, .30f, 10f,  5f, .25f, .15f, .50f, 0f, .25f, .30f, .15f, .20f, 10f, .25f, 0f, 0f, 0f },
			{ .25f, .25f, 10f,  5f, .35f, .40f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, .50f, .50f, .30f, .50f },
			{ .30f, .30f, 10f, 5f, 0f, 0f, .25f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f }
		};
		internal readonly float[] Rates = { 1f, 1f, 1f, 1f };
		internal readonly float[,] Weights = {
			{ 1f, 0.15f, 0f, 0f, 0.50f, 0.20f, 0f, 0.20f },
			{ 1f, 0.25f, 0.50f, 0.40f, 0.50f, 0.35f, 1f, 0.20f },
			{ 1f, 0.15f, 0.20f, 0.20f, 0.35f, 0.60f, 0f, 0.50f },
			{ 1f, 0.15f, 0f, 0f, 0.50f, 0f, 0f, 0f }
		};
		internal readonly Dictionary<string, CompanionKind> Overrides = new Dictionary<string, CompanionKind>(StringComparer.OrdinalIgnoreCase);
		internal SummonLifetimeProfile SummonLifetime = SummonLifetimeProfile.Default;
		internal readonly FadingRules Fading = new FadingRules();
		internal SummonActionRules SummonActions = SummonActionRules.Default;
		internal float SummonRefreshRange = 100f;
		internal readonly Dictionary<string, SummonLifetimeOverrides> SummonProviders = new Dictionary<string, SummonLifetimeOverrides>(StringComparer.Ordinal);
		internal readonly Dictionary<string, SummonLifetimeOverrides> SummonPrefabs = new Dictionary<string, SummonLifetimeOverrides>(StringComparer.Ordinal);
		internal SummonLifetimeProfile LifetimeFor(string provider, string prefab)
		{
			var baseline = SummonProviders.TryGetValue(provider, out var group) ? group.Apply(SummonLifetime) : SummonLifetime;
			return SummonPrefabs.TryGetValue(prefab, out var exact) ? exact.Apply(baseline) : baseline;
		}

		internal float Experience(CompanionKind kind, SpecializationActivity activity, float units, int count) =>
			units * Weights[(int)kind, (int)activity] * Rates[(int)kind]
				* SpecializationRules.GroupMultiplier(count, AdditionalFollowerBonus, MaximumAdditionalBonus);
		internal float EffectAtScale(CompanionKind kind, HandlingEffect effect, float scale) =>
			SpecializationRules.ResolveEffect(Effects[(int)kind, (int)effect], scale, EffectLimits[(int)effect]);
		internal static float HardLimit(int effect) => HardLimits[effect];

		internal void Write(ZPackage packet)
		{
			packet.Write(AdditionalFollowerBonus); packet.Write(MaximumAdditionalBonus); packet.Write(MinimumEnemyHealth);
			packet.Write((int)Scaling); packet.Write(DiminishingCeiling); packet.Write(AllowWardenBreeding);
			foreach (float weight in SummonTraitWeights) packet.Write(weight);
			for (int effect = 0; effect < EffectLimits.Length; effect++)
			{
				packet.Write(EffectLimits[effect]);
				for (int kind = 0; kind < Rates.Length; kind++) packet.Write(Effects[kind, effect]);
			}
			for (int kind = 0; kind < Rates.Length; kind++)
			{
				packet.Write(Rates[kind]);
				for (int activity = 0; activity < SpecializationRules.ActivityCount; activity++) packet.Write(Weights[kind, activity]);
			}
			packet.Write(Overrides.Count);
			foreach (var pair in Overrides) { packet.Write(pair.Key); packet.Write((int)pair.Value); }
		}

		internal static SpecializationSettings Read(ZPackage packet)
		{
			var result = new SpecializationSettings
			{
				AdditionalFollowerBonus = Bounded(packet.ReadSingle(), 1f), MaximumAdditionalBonus = Bounded(packet.ReadSingle(), 4f),
				MinimumEnemyHealth = Bounded(packet.ReadSingle(), 10000f)
			};
			int scaling = packet.ReadInt();
			if ((uint)scaling > (uint)SpecializationScaling.Linear) throw new FormatException("Invalid specialization scaling.");
			result.Scaling = (SpecializationScaling)scaling;
			result.DiminishingCeiling = Ceiling(packet.ReadSingle());
			result.AllowWardenBreeding = packet.ReadBool();
			for (int i = 0; i < result.SummonTraitWeights.Length; i++) result.SummonTraitWeights[i] = Bounded(packet.ReadSingle(), 10000f);
			for (int effect = 0; effect < result.EffectLimits.Length; effect++)
			{
				result.EffectLimits[effect] = Bounded(packet.ReadSingle(), HardLimit(effect));
				for (int kind = 0; kind < result.Rates.Length; kind++) result.Effects[kind, effect] = Bounded(packet.ReadSingle(), HardLimit(effect));
			}
			for (int kind = 0; kind < result.Rates.Length; kind++)
			{
				result.Rates[kind] = Bounded(packet.ReadSingle(), 10f);
				for (int activity = 0; activity < SpecializationRules.ActivityCount; activity++) result.Weights[kind, activity] = Bounded(packet.ReadSingle(), 10f);
			}
			int count = packet.ReadInt();
			if (count < 0 || count > 1000) throw new FormatException("Invalid specialization override count.");
			for (int i = 0; i < count; i++)
			{
				string prefab = packet.ReadString();
				int kind = packet.ReadInt();
				if ((uint)kind >= SpecializationRules.LivingKindCount || !ValidPrefab(prefab)) throw new FormatException("Invalid specialization override.");
				result.Overrides.Add(prefab, (CompanionKind)kind);
			}
			return result;
		}

		internal static bool ValidPrefab(string value)
			=> !string.IsNullOrWhiteSpace(value) && value.Length <= 128 && value == value.Trim() && !value.EndsWith("(Clone)", StringComparison.Ordinal);
		internal static float Bounded(float value, float max)
			=> TamedStatRules.Finite(value) && value >= 0f && value <= max ? value : throw new FormatException("Expected a finite value from 0 to " + max + ".");
		internal static float Ceiling(float value) => value >= 1f ? Bounded(value, 5f) : throw new FormatException("DiminishingCeiling must be at least 1.");
	}

	internal sealed class SpecializationConfig
	{
		internal readonly ConfigEntry<bool> Enabled;
		internal readonly ConfigEntry<bool> LogExperience;
		internal readonly ConfigEntry<bool> EnableGameplayBenefits;
		internal readonly ConfigEntry<bool> EnableSummonLifetime;
		internal readonly ConfigEntry<bool> EnableFading, FadingMapMarkers;
		internal readonly ConfigEntry<int> LossMarkerSeconds;
		internal readonly ConfigEntry<bool> EnableSoulLink;
		internal SpecializationSettings Settings { get; private set; } = new SpecializationSettings();
		internal int Revision { get; private set; } = 1;
		private string path;
		private DateTime lastWrite;
		private float nextPoll;

		internal SpecializationConfig(ConfigFile config)
		{
			Enabled = config.Bind("Specializations", "Enabled", true, "Host: enable Summoner, Beastmaster and Warden experience. Jotunn registers the skills on each client.");
			LogExperience = config.Bind("Specializations", "LogExperience", false, "Host: log specialization XP, activity, handler and qualifying creature count for testing.");
			EnableGameplayBenefits = config.Bind("Specializations", "EnableGameplayBenefits", true, "Host: apply specialization handling benefits and branch balance.");
			EnableSummonLifetime = config.Bind("Summon Sustain", "Enabled", true, "Host: enable lifetime and sustain for supported persistent summons.");
			EnableFading = config.Bind("Fading", "Enabled", true, "Host: allow eligible companions to enter Fading and be revived.");
			LossMarkerSeconds = config.Bind("Fading", "MarkerDurationSeconds", 60, new ConfigDescription("Client: death marker duration in seconds. Zero keeps deaths until cleared. Fading markers last for the full revival window.", new AcceptableValueRange<int>(0, 2147483647)));
			FadingMapMarkers = config.Bind("Fading", "MapMarkers", true, "Client: show red-orange Fading and crimson death markers for your own companions.");
			EnableSoulLink = config.Bind("Summon Actions", "SoulLinkEnabled", true, "Host: allow Soul Link healing for eligible summons.");
		}

		internal void PollHost(float now)
		{
			if (now < nextPoll) return;
			nextPoll = now + 4f;
			try
			{
				if (path == null)
				{
					string folder = Path.Combine(Paths.ConfigPath, "KratyrCompanions");
					Directory.CreateDirectory(folder);
					path = Path.Combine(folder, "CompanionSpecializations.yaml");
					if (!File.Exists(path)) File.WriteAllText(path, Template);
				}
				var file = new FileInfo(path);
				if (file.LastWriteTimeUtc == lastWrite) return;
				lastWrite = file.LastWriteTimeUtc;
				if (file.Length > TamedProgressionConfig.MaxYamlLength) throw new FormatException("Specialization settings exceed the size limit.");
				Settings = Parse(File.ReadAllText(path), guid => Chainloader.PluginInfos.ContainsKey(guid));
				Revision++;
			}
			catch (Exception ex) { Plugin.Log.LogWarning("CompanionSpecializations.yaml: keeping last valid settings. " + ex.Message); }
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		internal static SpecializationSettings Parse(string text, Func<string, bool> providerLoaded)
		{
			var document = new YamlStream();
			document.Load(new StringReader(text));
			if (document.Documents.Count != 1 || document.Documents[0].RootNode is not YamlMappingNode root)
				throw new FormatException("Expected one specialization mapping.");
			var result = new SpecializationSettings();
			YamlMappingNode providers = null, prefabs = null;
			bool version = false;
			foreach (var field in root.Children)
			{
				string key = Scalar(field.Key);
				switch (key)
				{
					case "ConfigVersion": version = Scalar(field.Value) == "1"; break;
					case "AdditionalFollowerBonus": result.AdditionalFollowerBonus = Number(field.Value, 1f); break;
					case "MaximumAdditionalBonus": result.MaximumAdditionalBonus = Number(field.Value, 4f); break;
					case "MinimumEnemyHealth": result.MinimumEnemyHealth = Number(field.Value, 10000f); break;
					case "Scaling":
						string mode = Scalar(field.Value);
						if (!Enum.TryParse(mode, out result.Scaling) || result.Scaling.ToString() != mode || !Enum.IsDefined(typeof(SpecializationScaling), result.Scaling))
							throw new FormatException("Expected Capped, Diminishing or Linear scaling.");
						break;
					case "DiminishingCeiling": result.DiminishingCeiling = SpecializationSettings.Ceiling(Number(field.Value, 5f)); break;
					case "AllowWardenBreeding":
						if (!bool.TryParse(Scalar(field.Value), out result.AllowWardenBreeding)) throw new FormatException("AllowWardenBreeding must be true or false.");
						break;
					case "SummonTraitWeights":
						if (!(field.Value is YamlSequenceNode sequence) || sequence.Children.Count != result.SummonTraitWeights.Length)
							throw new FormatException("SummonTraitWeights requires four entries.");
						for (int i = 0; i < result.SummonTraitWeights.Length; i++) result.SummonTraitWeights[i] = Number(sequence.Children[i], 10000f);
						break;
					case "Benefits":
						foreach (var branch in Mapping(field.Value).Children)
							foreach (var entry in Mapping(branch.Value).Children)
							{
								int effect = EffectIndex(entry.Key);
								result.Effects[(int)Kind(Scalar(branch.Key)), effect] = Number(entry.Value, SpecializationSettings.HardLimit(effect));
							}
						break;
					case "EffectLimits":
						foreach (var entry in Mapping(field.Value).Children)
						{
							int effect = EffectIndex(entry.Key);
							result.EffectLimits[effect] = Number(entry.Value, SpecializationSettings.HardLimit(effect));
						}
						break;
					case "ProviderOverrides": providers = Mapping(field.Value); break;
					case "PrefabOverrides": prefabs = Mapping(field.Value); break;
					case "SummonSustain": ReadSummonSustain(result, Mapping(field.Value)); break;
					case "Fading": ReadFading(result.Fading, Mapping(field.Value)); break;
					case "SummonActions": result.SummonActions = ReadSummonActions(Mapping(field.Value)); break;
					case "Skills":
						foreach (var skill in Mapping(field.Value).Children)
						{
							int kind = (int)Kind(Scalar(skill.Key));
							foreach (var setting in Mapping(skill.Value).Children)
							{
								string name = Scalar(setting.Key);
								float value = Number(setting.Value, 10f);
								if (name == "Multiplier") result.Rates[kind] = value;
								else if (Enum.TryParse(name, out SpecializationActivity activity) && Enum.IsDefined(typeof(SpecializationActivity), activity)
									&& activity.ToString() == name) result.Weights[kind, (int)activity] = value;
								else throw new FormatException("Unknown specialization activity " + name + ".");
							}
						}
						break;
					default: throw new FormatException("Unknown specialization field " + key + ".");
				}
			}
			if (!version) throw new FormatException("ConfigVersion must be 1.");
			if (providers != null)
				foreach (var provider in providers.Children)
				{
					bool loaded = providerLoaded(Scalar(provider.Key));
					foreach (var entry in Mapping(provider.Value).Children)
					{
						string prefab = Prefab(entry.Key);
						var kind = Kind(Scalar(entry.Value));
						if (kind == CompanionKind.Construct) throw new FormatException("Artificer applies only to constructed prefabs.");
						if (!loaded) continue;
						if (result.Overrides.TryGetValue(prefab, out var previous) && previous != kind)
							throw new FormatException("Conflicting loaded provider overrides for " + prefab + ".");
						result.Overrides[prefab] = kind;
					}
				}
			if (prefabs != null)
			{
				var exact = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
				foreach (var entry in prefabs.Children)
				{
					string prefab = Prefab(entry.Key);
					if (!exact.Add(prefab)) throw new FormatException("Duplicate exact prefab override for " + prefab + ".");
					var kind = Kind(Scalar(entry.Value));
					if (kind == CompanionKind.Construct) throw new FormatException("Artificer applies only to constructed prefabs.");
					result.Overrides[prefab] = kind;
				}
			}
			if (result.Overrides.Count > 1000) throw new FormatException("Maximum 1000 effective prefab overrides.");
			return result;
		}

		private static void ReadSummonSustain(SpecializationSettings result, YamlMappingNode node)
		{
			YamlMappingNode providers = null, prefabs = null;
			foreach (var field in node.Children)
				switch (Scalar(field.Key))
				{
					case "Defaults": result.SummonLifetime = ReadLifetimeProfile(field.Value).Apply(result.SummonLifetime); break;
					case "RefreshRange": result.SummonRefreshRange = Number(field.Value, 1000f); break;
					case "CapRefresh": break; // Legacy key. Refill casts always respect the maximum.
					case "Providers": providers = Mapping(field.Value); break;
					case "Prefabs": prefabs = Mapping(field.Value); break;
					default: throw new FormatException("Unknown SummonSustain field " + Scalar(field.Key) + ".");
				}
			if (providers != null)
				foreach (var provider in providers.Children)
					result.SummonProviders.Add(Prefab(provider.Key), ReadLifetimeProfile(provider.Value));
			if (prefabs != null)
				foreach (var prefab in prefabs.Children)
					result.SummonPrefabs.Add(Prefab(prefab.Key), ReadLifetimeProfile(prefab.Value));
		}

		private static SummonActionRules ReadSummonActions(YamlMappingNode node)
		{
			var rules = SummonActionRules.Default;
			foreach (var field in node.Children)
				switch (Scalar(field.Key))
				{
					case "SoulLinkEitr": rules.Eitr = Number(field.Value, 500f); break;
					case "SoulLinkHealFraction": rules.HealFraction = Number(field.Value, 1f); break;
					case "SoulLinkRange": rules.Range = Math.Max(1f, Number(field.Value, 100f)); break;
					case "SoulLinkCooldownSeconds": rules.Cooldown = Number(field.Value, 3600f); break;
					case "DismissalSlotHoldSeconds": rules.DismissalHold = Number(field.Value, 86400f); break;
					default: throw new FormatException("Unknown SummonActions field " + Scalar(field.Key) + ".");
				}
			if (rules.HealFraction == 0f) throw new FormatException("SoulLinkHealFraction must be positive. Use SoulLinkEnabled to disable Soul Link.");
			// Upgrade the old generated defaults while keeping custom balance settings.
			if (rules.Eitr == 20f && rules.HealFraction == 0.25f && rules.Cooldown == 20f
				|| rules.Eitr == 25f && rules.HealFraction == 0.10f && rules.Cooldown == 30f)
			{
				var defaults = SummonActionRules.Default;
				rules.Eitr = defaults.Eitr;
				rules.HealFraction = defaults.HealFraction;
				rules.Cooldown = defaults.Cooldown;
			}
			return rules;
		}

		private static void ReadFading(FadingRules rules, YamlMappingNode node)
		{
			foreach (var field in node.Children)
				switch (Scalar(field.Key))
				{
					case "BaseSeconds": rules.BaseSeconds = Number(field.Value, 86400f); break;
					case "SkillSecondsPerLevel": rules.SkillSecondsPerLevel = Number(field.Value, 86400f); break;
					case "MaxSkillSeconds": rules.MaxSkillSeconds = Number(field.Value, 86400f); break;
					case "BondSecondsPerLevel": rules.BondSecondsPerLevel = Number(field.Value, 86400f); break;
					case "MaxBondSeconds": rules.MaxBondSeconds = Number(field.Value, 86400f); break;
					case "InitialHealth": rules.InitialHealth = Number(field.Value, 1f); break;
					case "HealthPerLevel": rules.HealthPerLevel = Number(field.Value, 1f); break;
					case "MinHealth": rules.MinHealth = Number(field.Value, 1f); break;
					case "MaxHealth": rules.MaxHealth = Number(field.Value, 1f); break;
					case "HoldSeconds": rules.HoldSeconds = Math.Max(0.25f, Number(field.Value, 30f)); break;
					case "Range": rules.Range = Math.Max(0.5f, Number(field.Value, 20f)); break;
					case "SummonerCost": rules.SummonerCost = Number(field.Value, 0.99f); break;
					case "BeastmasterCost": rules.BeastmasterCost = Number(field.Value, 0.99f); break;
					case "WardenCost": rules.WardenCost = Number(field.Value, 0.99f); break;
					case "BaseCooldown": rules.BaseCooldown = Number(field.Value, 86400f); break;
					case "CooldownPerLevel": rules.CooldownPerLevel = Number(field.Value, 86400f); break;
					case "MinCooldown": rules.MinCooldown = Number(field.Value, 86400f); break;
					case "FadeWhileOffline": rules.FadeWhileOffline = bool.Parse(Scalar(field.Value)); break;
					case "CooldownWhileOffline": rules.CooldownWhileOffline = bool.Parse(Scalar(field.Value)); break;
					case "RestoreFullSummonLifetime": break; // Legacy key. Expiration revival scales with skill and Bond.
					default: throw new FormatException("Unknown Fading field " + Scalar(field.Key) + ".");
				}
			if (rules.MinHealth <= 0f || rules.MinHealth > rules.MaxHealth)
				throw new FormatException("Fading health must have a positive minimum no higher than the maximum.");
		}

		private static SummonLifetimeOverrides ReadLifetimeProfile(YamlNode node)
		{
			var profile = new SummonLifetimeOverrides();
			foreach (var field in Mapping(node).Children)
			{
				float value = Number(field.Value, 604800f);
				switch (Scalar(field.Key))
				{
					case "BaseSeconds": profile.BaseSeconds = value; break;
					case "SecondsPerLevel": profile.SecondsPerLevel = value; break;
					case "RefreshSeconds": profile.RefreshSeconds = value; break;
					case "RefreshPerLevel": profile.RefreshPerLevel = value; break;
					case "MaximumSeconds": profile.MaximumSeconds = value; break;
					default: throw new FormatException("Unknown summon lifetime field " + Scalar(field.Key) + ".");
				}
			}
			return profile;
		}

		private static CompanionKind Kind(string name) => name switch
		{
			"Summoner" => CompanionKind.Summon, "Beastmaster" => CompanionKind.Beast, "Warden" => CompanionKind.Enemy,
			"Artificer" => CompanionKind.Construct,
			_ => throw new FormatException("Expected Summoner, Beastmaster, Warden or Artificer.")
		};
		private static int EffectIndex(YamlNode key)
		{
			string name = Scalar(key);
			if (Enum.TryParse(name, out HandlingEffect effect) && (uint)effect < (uint)HandlingEffect.Count && effect.ToString() == name)
				return (int)effect;
			throw new FormatException("Unknown specialization effect " + name + ".");
		}
		private static YamlMappingNode Mapping(YamlNode node) => node as YamlMappingNode ?? throw new FormatException("Expected a mapping.");
		private static string Scalar(YamlNode node) => (node as YamlScalarNode)?.Value ?? throw new FormatException("Expected a scalar.");
		private static string Prefab(YamlNode node)
		{
			string value = Scalar(node);
			if (!SpecializationSettings.ValidPrefab(value))
				throw new FormatException("Expected an exact prefab ID.");
			return value;
		}
		private static float Number(YamlNode node, float max)
		{
			if (!float.TryParse(Scalar(node), NumberStyles.Float, CultureInfo.InvariantCulture, out float number))
				throw new FormatException("Expected a numeric value.");
			return SpecializationSettings.Bounded(number, max);
		}

		private const string Template = @"# Host settings. Live reload keeps the previous values if validation fails.
ConfigVersion: 1
AdditionalFollowerBonus: 0.10
MaximumAdditionalBonus: 1.00
MinimumEnemyHealth: 20
Scaling: Diminishing
DiminishingCeiling: 1.5
AllowWardenBreeding: false
SummonTraitWeights: [50, 40, 9, 1]
# Values at raw skill 100. Rates use fractions, ranges use metres, and OffspringTrust uses points.
Benefits:
  Summoner: { BondGain: 0.30, TrainingXp: 0.35, CommandRange: 15, PortalRange: 10, TrustLossReduction: 0.20, DisobedienceReduction: 0.15, Recovery: 0.25, RecallCooldownReduction: 0.50 }
  Beastmaster: { BondGain: 0.40, TrainingXp: 0.30, CommandRange: 10, PortalRange: 5, TrustLossReduction: 0.25, DisobedienceReduction: 0.15, Recovery: 0.50, MountCapacity: 0.25, MountRecovery: 0.30, MountCostReduction: 0.15, HungerReduction: 0.20, OffspringTrust: 10, Reassurance: 0.25 }
  Warden: { BondGain: 0.25, TrainingXp: 0.25, CommandRange: 10, PortalRange: 5, TrustLossReduction: 0.35, DisobedienceReduction: 0.40, Reassurance: 0.50, MoodRecovery: 0.50, PanicRecovery: 0.30, GuardHold: 0.50 }
  Artificer: { BondGain: 0.30, TrainingXp: 0.30, CommandRange: 10, PortalRange: 5, Recovery: 0.25 }
EffectLimits: {}
Fading:
  BaseSeconds: 120
  SkillSecondsPerLevel: 3
  MaxSkillSeconds: 900
  BondSecondsPerLevel: 3
  MaxBondSeconds: 300
  InitialHealth: 0.20
  HealthPerLevel: 0.005
  MinHealth: 0.05
  MaxHealth: 1
  HoldSeconds: 3
  Range: 3
  SummonerCost: 0.20
  BeastmasterCost: 0.10
  WardenCost: 0.10
  BaseCooldown: 1800
  CooldownPerLevel: 6
  MinCooldown: 300
  FadeWhileOffline: true
  CooldownWhileOffline: false
SummonSustain:
  Defaults: { BaseSeconds: 600, SecondsPerLevel: 15, RefreshSeconds: 60, RefreshPerLevel: 1, MaximumSeconds: 0 }
  RefreshRange: 100
  Providers: {}
  Prefabs: {}
SummonActions:
  SoulLinkEitr: 25
  SoulLinkHealFraction: 0.08
  SoulLinkRange: 30
  SoulLinkCooldownSeconds: 40
  DismissalSlotHoldSeconds: 120
# Healing and Disobedience weights are reserved until those actions have distinct verified XP events.
Skills:
  Summoner: { Multiplier: 1, Combat: 1.00, Travel: 0.15, MountedTravel: 0, Feeding: 0, Healing: 0.50, Reassurance: 0.20, Breeding: 0, Disobedience: 0.20 }
  Beastmaster: { Multiplier: 1, Combat: 1.00, Travel: 0.25, MountedTravel: 0.50, Feeding: 0.40, Healing: 0.50, Reassurance: 0.35, Breeding: 1.00, Disobedience: 0.20 }
  Warden: { Multiplier: 1, Combat: 1.00, Travel: 0.15, MountedTravel: 0.20, Feeding: 0.20, Healing: 0.35, Reassurance: 0.60, Breeding: 0, Disobedience: 0.50 }
  Artificer: { Multiplier: 1, Combat: 1.00, Travel: 0.15, Healing: 0.50 }
# Keys are installed BepInEx plugin GUIDs with exact prefab IDs underneath each.
ProviderOverrides: {}
# Exact prefab overrides beat provider overrides. Known tame/summon origin takes precedence over summon overrides.
PrefabOverrides: {}
";
	}
}
