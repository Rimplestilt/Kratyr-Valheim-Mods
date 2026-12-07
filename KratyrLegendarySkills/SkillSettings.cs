using System;
using System.Globalization;
using System.IO;
using BepInEx.Configuration;

namespace Kratyr.LegendarySkills
{
	internal sealed class SkillSettings
	{
		internal const string OldConfig = "kratyr.valheim.unifiedskills.playtest.cfg";
		internal const string ExpandedConfig = "com.kratyr.expandedskills.cfg";
		internal const string BalrondConfig = "balrond.astafaraios.BalrondNegativeSkills.cfg";
		private const string Caps = "1 - Skill Caps", Xp = "2 - Experience", Death = "3 - Death", Effects = "4 - Effects";
		private readonly ConfigEntry<float> minimum, maximum, zeroBand, negativeEffect, factorCap, harvestFloor, fishingFloor, summonFloor, shieldFloor;
		private readonly ConfigEntry<float> craftingBonus, criticalChance, freeCastChance;
		private readonly ConfigEntry<float> deathExponent, deathMinimum, deathMaximum;
		private readonly ConfigEntry<bool> negativeSkills, crossZero, protectZero, noNegativeCredit, extendFactors, vanillaLoss;
		private readonly ConfigEntry<bool> tieredLoss, protectTiers;
		private readonly ConfigEntry<int> graceMinutes, godLevel;
		private readonly ConfigEntry<string> overrides;
		private readonly BandEntries negative, standard, extended;
		private readonly Action<string> warn;
		private string acceptedOverrides = "", rejectedOverrides;
		private (PositiveDeathCurve Curve, SkillLossCurve Standard, SkillLossCurve Legendary)? acceptedDeath;
		private string rejectedDeath;

		internal SkillSettings(ConfigFile config, Action<string> warn, ConfigFile legacy)
		{
			this.warn = warn;
			negativeSkills = config.Bind(Caps, "Enable Negative Skills", true, "Allow skill levels and penalties below zero. False applies a zero floor to all skills, including per-skill overrides.");
			minimum = Number(config, Caps, "Minimum Negative Skill Level", -100f, -SkillProgression.AbsoluteLimit, 0f, "Lowest trainable level. Set 0 to disable negative levels.");
			maximum = Number(config, Caps, "Maximum Positive Skill Level", SkillProgression.AbsoluteLimit, 1f, SkillProgression.AbsoluteLimit, "Highest trainable level. Gameplay effect scaling has separate settings.");
			godLevel = config.Bind(Caps, "God Rank Level", (int)SkillProgression.AbsoluteLimit,
				new ConfigDescription("Raw level that grants five stars and locks the skill. A lower skill cap prevents God rank. 0 disables God rank.",
					new AcceptableValueRange<int>(0, (int)SkillProgression.AbsoluteLimit)));
			overrides = config.Bind(Caps, "Skill Cap Overrides", "", "Optional Name=minimum,maximum or numeric ID=minimum,maximum entries separated by semicolons. Use IDs for custom skills such as Leadership.");
			vanillaLoss = config.Bind(Death, "Use Vanilla Skill Loss", false, "Use Valheim's world death penalty for skills below God rank. Custom curves and skill grace apply when false.");
			tieredLoss = config.Bind(Death, "Tiered Skill Loss", true, "Use the fraction of each 100-level tier for positive death loss. False uses the full raw level.");
			deathExponent = config.Bind(Death, "Skill Loss Curve Exponent", 1f, "Positive death-loss curve shape. Valid range is 0.5 through 2.5.");
			deathMinimum = config.Bind(Death, "Minimum Skill Loss", -1f, "Reference minimum positive loss. -1 uses the band's difficulty preset. Nonnegative values override it.");
			deathMaximum = config.Bind(Death, "Maximum Skill Loss", -1f, "Reference maximum positive loss. -1 uses the band's difficulty preset. Nonnegative values override it.");
			protectTiers = config.Bind(Death, "Protect Legendary Tiers", false, "With tiered loss, prevent positive skills from falling below their current multiple of 100.");
			graceMinutes = config.Bind(Death, "Skill Level Grace Cooldown Minutes", 60,
				new ConfigDescription("Real-time cooldown per skill after grace prevents a whole level from being lost. 0 disables grace.", new AcceptableValueRange<int>(0, 1440)));
			crossZero = config.Bind(Death, "Death Can Cross Zero", ReadLegacy("2 - Skill Loss", "Death Can Cross Zero", true), "Let death reduce a nonnegative skill below zero.");
			protectZero = config.Bind(Death, "Protect Zero Skills On Death", false, "Preserve the level and XP of existing skills at raw level 0 up to, but excluding, 1.");
			zeroBand = Number(config, Death, "Zero Crossing Band", ReadLegacy("2 - Skill Loss", "Zero Crossing Band", 1f), 0f, 25f,
				"At or below this nonnegative level, apply the near-zero death loss floor when crossing zero is enabled.");
			noNegativeCredit = config.Bind(Death, "Prevent Negative Skill Cap Credit", ReadLegacy("2 - Skill Loss", "Prevent Negative Skill Cap Credit", true),
				"Negative levels count as zero toward Valheim's optional character-wide skill cap.");
			negative = new BandEntries(config, "Negative", "Negative Skill Speed Multiplier", 2f, ReadLegacy("2 - Skill Loss", "Minimum Negative Loss Per Hard Death", 0.1f));
			standard = new BandEntries(config, "Standard", "Positive XP Multiplier (0 to 100)", 1f);
			extended = new BandEntries(config, "Extended", "Extended XP Multiplier (100+)", 1f);
			MigratePositiveMinimum(config);
			negativeEffect = Number(config, Effects, "Negative Effect Multiplier", ReadLegacy("1 - General", "Negative Effect Multiplier", 1f), 0f, 10f, "Strength of signed gameplay penalties below zero.");
			extendFactors = config.Bind(Effects, "Extend Positive Skill Factor", false, "Allow supported gameplay formulas to gain additional effect above 100. Some games systems apply independent caps.");
			factorCap = Number(config, Effects, "Extended Skill Factor Ceiling", SkillProgression.MaximumFactor, 1f, SkillProgression.MaximumFactor,
				"Maximum positive gameplay factor when extended effects are enabled. A ceiling of 5 permits scaling to raw level 500 in supported effects.");
			harvestFloor = Floor("Minimum Harvest Radius Multiplier");
			fishingFloor = Floor("Minimum Fishing Performance Multiplier");
			summonFloor = Floor("Minimum Blood Magic Summon Multiplier");
			shieldFloor = Floor("Minimum Blood Magic Shield Multiplier");
			const string bonuses = "8 - Legendary Bonuses";
			craftingBonus = Number(config, bonuses, "Extra Craft Chance Per Level", 0.1f, 0f, 1f,
				"Percentage points per completed Crafting level above 100. One extra item per successful recipe action if it fits. 0 disables the bonus.");
			criticalChance = Number(config, bonuses, "Weapon Critical Chance Per Level", 0.1f, 0f, 1f,
				"Percentage points per completed weapon level above 100 for a critical attack at 1.5x damage. 0 disables the bonus.");
			freeCastChance = Number(config, bonuses, "Free Magic Cast Chance Per Level", 0.1f, 0f, 1f,
				"Percentage points per completed Elemental or Blood Magic level above 100 to waive the cast's attack eitr cost. 0 disables the bonus.");

			T ReadLegacy<T>(string section, string key, T fallback)
				=> legacy == null ? fallback : legacy.Bind(section, key, fallback).Value;
			ConfigEntry<float> Floor(string key) => Number(config, Effects, key, ReadLegacy("3 - Safety Floors", key, 0.25f), 0.01f, 1f, "Minimum fraction of the untrained value when applying a negative skill effect.");
		}

		private void MigratePositiveMinimum(ConfigFile config)
		{
			var oldStandard = config.Bind(Death, "Standard Minimum Death Loss", 0f);
			var oldLegendary = config.Bind(Death, "Extended Minimum Death Loss", 0f);
			float first = oldStandard.Value, second = oldLegendary.Value;
			config.Remove(oldStandard.Definition);
			config.Remove(oldLegendary.Definition);
			if (deathMinimum.Value != -1f || first == 0f && second == 0f || HasConfiguredMinimum(config)) return;
			float candidate = first != 0f ? first : second;
			if (candidate >= 0f && (first == 0f || second == 0f || first == second) &&
				new PositiveDeathCurve(tieredLoss.Value, deathExponent.Value, candidate, deathMaximum.Value, protectTiers.Value)
					.Valid(standard.Curve, extended.Curve))
			{
				deathMinimum.Value = candidate;
				return;
			}
			warn(FormattableString.Invariant(
				$"Legacy positive minimums (Standard {first}, Legendary {second}) cannot become one valid shared Minimum Skill Loss. Keeping automatic preset minima. Review Minimum Skill Loss and Maximum Skill Loss."));
		}

		private bool HasConfiguredMinimum(ConfigFile config)
		{
			if (!File.Exists(config.ConfigFilePath)) return false;
			try
			{
				bool inDeath = false;
				foreach (string source in File.ReadLines(config.ConfigFilePath))
				{
					string line = source.Trim();
					if (line.StartsWith("[", StringComparison.Ordinal) && line.EndsWith("]", StringComparison.Ordinal))
						inDeath = line.Substring(1, line.Length - 2) == Death;
					if (!inDeath) continue;
					int separator = line.IndexOf('=');
					if (separator > 0 && line.Substring(0, separator).Trim() == deathMinimum.Definition.Key) return true;
				}
				return false;
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
			{
				warn("Could not check the saved Minimum Skill Loss during migration. Keeping its current setting.");
				return true;
			}
		}

		internal static ConfigFile Import(ConfigFile config, Action<string> warn)
		{
			try
			{
				string directory = Path.GetDirectoryName(config.ConfigFilePath);
				string prior = Path.Combine(directory, ExpandedConfig);
				if (!File.Exists(prior)) prior = Path.Combine(directory, OldConfig);
				if (!File.Exists(config.ConfigFilePath) && File.Exists(prior))
				{
					File.Copy(prior, config.ConfigFilePath);
					config.Reload();
				}
				var imported = config.Bind("6 - Multiplayer", "Imported Legacy Settings", false, "Internal marker for importing older skills settings.");
				if (imported.Value) return null;
				string balrond = Path.Combine(directory, BalrondConfig);
				imported.Value = true;
				return File.Exists(balrond) ? new ConfigFile(balrond, false) { SaveOnConfigSet = false } : null;
			}
			catch (Exception ex)
			{
				warn("Legacy skills config import failed: " + ex.Message);
				return null;
			}
		}

		internal static ConfigEntry<float> Number(ConfigFile config, string section, string name, float value, float low, float high, string description)
			=> config.Bind(section, name, Valid(value, low, high) ? value : Math.Max(low, Math.Min(high, 1f)),
				new ConfigDescription(description, new AcceptableValueRange<float>(low, high)));

		internal SkillProgression ReadLocal()
		{
			if (!ParseOverrides(overrides.Value, out var caps))
			{
				if (rejectedOverrides != overrides.Value)
					warn("Invalid Skill Cap Overrides. Using the last valid overrides.");
				rejectedOverrides = overrides.Value;
				ParseOverrides(acceptedOverrides, out caps);
			}
			else
			{
				acceptedOverrides = overrides.Value;
				rejectedOverrides = null;
			}
			var (death, standardDifficulty, legendaryDifficulty) = ReadPositiveDeath();
			return new SkillProgression(new SkillLimits(Read(minimum), Read(maximum)), negative.Read(), standard.Read(standardDifficulty), extended.Read(legendaryDifficulty),
				crossZero.Value, protectZero.Value, noNegativeCredit.Value, Read(zeroBand), Read(negativeEffect),
				extendFactors.Value, Read(factorCap), Read(harvestFloor), Read(fishingFloor), Read(summonFloor), Read(shieldFloor), acceptedOverrides, caps,
				vanillaLoss.Value, graceMinutes.Value, negativeSkills.Value, godLevel.Value, Read(craftingBonus), Read(criticalChance), Read(freeCastChance),
				death);
		}

		private (PositiveDeathCurve Curve, SkillLossCurve Standard, SkillLossCurve Legendary) ReadPositiveDeath()
		{
			var current = new PositiveDeathCurve(tieredLoss.Value, deathExponent.Value, deathMinimum.Value, deathMaximum.Value, protectTiers.Value);
			var first = standard.Curve;
			var second = extended.Curve;
			if (current.Valid(first, second))
			{
				acceptedDeath = (current, first, second);
				rejectedDeath = null;
			}
			else
			{
				string values = FormattableString.Invariant($"exponent {current.Exponent}, minimum {current.Minimum}, maximum {current.Maximum}, Standard {first}, Legendary {second}");
				if (values != rejectedDeath)
					warn($"Invalid positive skill loss settings ({values}). Use an exponent from 0.5 to 2.5, and -1 or nonnegative endpoints with minimum at most maximum in both bands. Keeping the last valid curve or preset defaults.");
				rejectedDeath = values;
			}
			acceptedDeath ??= (PositiveDeathCurve.Default, first, second);
			return acceptedDeath.Value;
		}

		private static bool ParseOverrides(string text, out System.Collections.Generic.Dictionary<int, SkillLimits> parsed)
			=> SkillProgression.TryParseLimits(text, value => Enum.TryParse(value, true, out Skills.SkillType skill) ? (int?)skill : null, out parsed);
		private static bool Valid(float value, float minimum, float maximum) => value >= minimum && value <= maximum;
		private static float Read(ConfigEntry<float> entry) => SkillProgression.Finite(entry.Value) ? entry.Value : (float)entry.DefaultValue;
		private static float Read(ZPackage packet, float min, float max)
		{
			float value = packet.ReadSingle();
			if (!Valid(value, min, max)) throw new InvalidDataException("Skill settings value outside supported range.");
			return value;
		}

		internal static void Write(ZPackage packet, SkillProgression policy)
		{
			packet.Write(policy.DefaultLimits.Minimum); packet.Write(policy.DefaultLimits.Maximum);
			WriteBand(policy.Negative); WriteBand(policy.Standard); WriteBand(policy.Extended);
			packet.Write(policy.CrossZero); packet.Write(policy.ProtectZero); packet.Write(policy.NoNegativeCredit);
			packet.Write(policy.ZeroBand); packet.Write(policy.NegativeEffect); packet.Write(policy.ExtendFactors); packet.Write(policy.FactorCap);
			packet.Write(policy.HarvestFloor); packet.Write(policy.FishingFloor); packet.Write(policy.SummonFloor); packet.Write(policy.ShieldFloor);
			packet.Write(policy.CapOverrides ?? "");
			packet.Write(policy.VanillaLoss); packet.Write(policy.GraceMinutes); packet.Write(policy.NegativeSkills);
			packet.Write(policy.GodLevel);
			packet.Write(policy.CraftingBonusPerLevel);
			packet.Write(policy.CriticalChancePerLevel); packet.Write(policy.FreeCastChancePerLevel);
			var death = policy.PositiveDeath;
			packet.Write(death.Tiered); packet.Write(death.Exponent); packet.Write(death.Minimum); packet.Write(death.Maximum); packet.Write(death.ProtectTiers);

			void WriteBand(SkillBand band)
			{
				packet.Write(band.Gain); packet.Write(band.Cost); packet.Write(band.Exponent); packet.Write(band.Loss); packet.Write(band.MinimumLoss);
				packet.Write((int)band.Curve);
			}
		}

		internal static SkillProgression ReadRemote(ZPackage packet)
		{
			var bounds = new SkillLimits(Read(packet, -SkillProgression.AbsoluteLimit, 0f), Read(packet, 1f, SkillProgression.AbsoluteLimit));
			var negative = ReadBand(); var standard = ReadBand(); var extended = ReadBand();
			bool cross = packet.ReadBool(), protect = packet.ReadBool(), noCredit = packet.ReadBool();
			float zeroBand = Read(packet, 0f, 25f), effect = Read(packet, 0f, 10f);
			bool extend = packet.ReadBool();
			float cap = Read(packet, 1f, SkillProgression.MaximumFactor);
			float harvest = Read(packet, 0.01f, 1f), fishing = Read(packet, 0.01f, 1f), summon = Read(packet, 0.01f, 1f), shield = Read(packet, 0.01f, 1f);
			string overrides = packet.ReadString();
			bool vanillaLoss = packet.ReadBool();
			int graceMinutes = packet.ReadInt();
			bool negativeSkills = packet.ReadBool();
			int godLevel = packet.ReadInt();
			float craftingBonus = Read(packet, 0f, 1f);
			float criticalChance = Read(packet, 0f, 1f), freeCastChance = Read(packet, 0f, 1f);
			var death = new PositiveDeathCurve(packet.ReadBool(), packet.ReadSingle(), packet.ReadSingle(), packet.ReadSingle(), packet.ReadBool());
			if (!ParseOverrides(overrides, out var caps) || graceMinutes < 0 || graceMinutes > 1440
				|| godLevel < 0 || godLevel > SkillProgression.AbsoluteLimit || !death.Valid(standard.Curve, extended.Curve)
				|| packet.GetPos() != packet.Size())
				throw new InvalidDataException("Invalid synchronized skill caps, grace, God rank, or positive death curve.");
			return new SkillProgression(bounds, negative, standard, extended, cross, protect, noCredit, zeroBand, effect, extend, cap,
				harvest, fishing, summon, shield, overrides, caps, vanillaLoss, graceMinutes, negativeSkills, godLevel,
				craftingBonus, criticalChance, freeCastChance, death);

			SkillBand ReadBand()
			{
				float gain = Read(packet, 0f, 20f), cost = Read(packet, 0.05f, 20f), exponent = Read(packet, 0.25f, 3f);
				float loss = Read(packet, 0f, 20f), minimumLoss = Read(packet, 0f, 50f);
				int curve = packet.ReadInt();
				if (curve < (int)SkillLossCurve.VeryForgiving || curve > (int)SkillLossCurve.VeryHarsh)
					throw new InvalidDataException("Unknown skill loss curve.");
				return new SkillBand(gain, cost, exponent, loss, minimumLoss, (SkillLossCurve)curve);
			}
		}

		private sealed class BandEntries
		{
			private readonly ConfigEntry<float> gain, cost, exponent, loss, minimumLoss;
			private readonly ConfigEntry<SkillLossCurve> lossCurve;
			private readonly SkillLossCurve defaultDifficulty;
			internal BandEntries(ConfigFile config, string name, string gainName, float defaultGain, float? defaultMinimumLoss = null)
			{
				gain = Number(config, Xp, gainName, defaultGain, 0f, 20f, "Amount of XP that counts toward progress in this band. 0 pauses gain.");
				cost = Number(config, Xp, name + " XP Cost Multiplier", 1f, 0.05f, 20f, "Multiplier on the XP required for each level in this band.");
				exponent = Number(config, Xp, name + " XP Curve Exponent", 1.5f, 0.25f, 3f, "Controls how much more XP is required for higher levels, or for recovery from deeper negative levels.");
				loss = Number(config, Death, name + " Skill Loss Multiplier", 1f, 0f, 20f, "Multiplier on Valheim's configured death loss for levels in this band.");
				if (defaultMinimumLoss.HasValue)
					minimumLoss = Number(config, Death, name + " Minimum Death Loss", defaultMinimumLoss.Value, 0f, 50f, "Minimum raw levels lost below zero on a death that incurs skill loss.");
				defaultDifficulty = defaultMinimumLoss.HasValue ? SkillLossCurve.Normal : SkillLossCurve.Forgiving;
				string label = name == "Extended" ? "Legendary" : name;
				lossCurve = config.Bind(Death, label + " Skill Loss Curve", defaultDifficulty, "Death-loss difficulty for this band.");
			}
			internal SkillLossCurve Curve => lossCurve.Value >= SkillLossCurve.VeryForgiving && lossCurve.Value <= SkillLossCurve.VeryHarsh
				? lossCurve.Value : defaultDifficulty;
			internal SkillBand Read(SkillLossCurve? difficulty = null) => new SkillBand(SkillSettings.Read(gain), SkillSettings.Read(cost), SkillSettings.Read(exponent),
				SkillSettings.Read(loss), minimumLoss == null ? 0f : SkillSettings.Read(minimumLoss), difficulty ?? Curve);
		}
	}
}
