using System;
using System.Collections.Generic;
using System.Globalization;
using BepInEx.Configuration;

namespace Kratyr.Companions
{
	internal enum TrainingEffect { Health, Damage, Movement, AttackSpeed, Resilience, Stamina, Range, Healing, JumpHeight, SwimSpeed, TaskPower, SwimAcceleration }

	internal sealed class CreatureTrainingConfig
	{
		private readonly ConfigEntry<bool> enabled, tames, offspring, persistentSummons, temporarySummons, natural, trainingLevels, travel;
		private readonly ConfigEntry<bool> tameTraits, summonTraits, weighted, combat, diagnostics;
		private readonly ConfigEntry<int> naturalCap, points, overflow, tamePool, summonPool;
		private readonly ConfigEntry<int> maxTrainedStars;
		private readonly ConfigEntry<float> attributeBase, attributeScale, attributePower, levelBase, levelScale, levelPower, overflowFactor;
		private readonly ConfigEntry<float> summonRate, tameRate, offspringRate, killBase, healthReference, attackReference, healthWeight, attackWeight;
		private readonly ConfigEntry<float> shared, minReward, maxReward, boss, threshold;
		private readonly ConfigEntry<float> minAttack, elite;
		private readonly ConfigEntry<int> maxEncounters, maxParticipants, encounterExpiry;
		private readonly ConfigEntry<string> enemyOverrides, prefabRates;
		private readonly ConfigEntry<bool> mountJump, mountSwim, mountTraits;
		private readonly ConfigEntry<bool> amphibious, traitRerolls;
		private readonly ConfigEntry<float> jumpBond, inheritance;
		private readonly ConfigEntry<string> mountProfiles, expansionIds;
		private readonly ConfigEntry<bool> expansion,speciesPerks;
		internal readonly ConfigEntry<KeyboardShortcut> MountSprint;
		private readonly ConfigEntry<int>[] traitWeights;
		private readonly ConfigEntry<float>[] effectRates, effectCaps;
		internal static readonly string[] EffectNames = { "VitalityHealth", "StrengthDamage", "AgilityMovement", "AgilityAttackSpeed", "ResilienceReduction", "EnduranceStamina", "DisciplineRange", "RecoveryHealing", "AgilityJumpHeight", "EnduranceSwimSpeed", "DisciplineTaskPower", "EnduranceSwimAcceleration" };

		internal CreatureTrainingConfig(ConfigFile config)
		{
			const string main = "Individual Training";
			const string encounters = "Training Combat XP";
			const string traits = "Creature Personality";
			enabled = Toggle(main, "Enabled", true, "Enable individual creature progression.");
			tames = Toggle(main, "NaturalTames", true, "Allow training for directly tamed creatures, including dev-command tames.");
			offspring = Toggle(main, "Offspring", true, "Allow training for documented offspring.");
			persistentSummons = Toggle(main, "PersistentSummons", true, "Allow training for managed persistent summons.");
			temporarySummons = Toggle(main, "TemporarySummons", true, "Allow training for managed temporary summons.");
			natural = Toggle(main, "NaturalAttributes", true, "Allow natural attribute training.");
			trainingLevels = Toggle(main, "TrainingLevels", true, "Allow overall training levels and point rewards.");
			travel = Toggle(main, "FollowingXP", true, "Train from sustained active following.");
			diagnostics = Toggle(main, "Diagnostics", false, "Log the host combat ledger and reward counts periodically.");
			tameRate = Number(main, "TameXPRate", 1f, 0f, 20f, "XP multiplier for natural tames.");
			offspringRate = Number(main, "OffspringXPRate", 1f, 0f, 20f, "XP multiplier for offspring.");
			summonRate = Number(main, "SummonXPRate", 0.5f, 0f, 20f, "One XP multiplier for all summon activities.");
			naturalCap = Integer(main, "NaturalAttributeCap", 100, 1, 10000, "Highest level reachable by natural attribute training.");
			attributeBase = Number(main, "BaseAttributeXP", 10f, 1f, 10000f, "Starting cost of a natural attribute level.");
			attributeScale = Number(main, "AttributeCurveScale", 10f, 1f, 1000f, "Scale of the natural attribute curve.");
			attributePower = Number(main, "AttributeCurveExponent", 2f, 0f, 5f, "Exponent of the natural attribute curve.");
			levelBase = Number(main, "BaseLevelXP", 200f, 1f, 10000f, "Starting cost of an overall training level.");
			levelScale = Number(main, "LevelCurveScale", 10f, 1f, 1000f, "Scale of the overall training curve.");
			levelPower = Number(main, "LevelCurveExponent", 2f, 0f, 5f, "Exponent of the overall training curve.");
			points = Integer(main, "PointsPerLevel", 1, 0, 20, "Unspent permanent points awarded per training level.");
			maxTrainedStars = Integer(main, "MaxTrainedStars", 50, 0, 100, "Maximum stars reachable by spending TP. Set 0 to disable star upgrades.");
			overflow = Integer(main, "OverflowThreshold", 100, 1, 10000, "Points above this threshold use the overflow factor.");
			overflowFactor = Number(main, "OverflowEffectiveness", 2.5f, 1f, 10f, "Effectiveness above the threshold. Set 1 for linear effects.");
			combat = Toggle(encounters, "Enabled", true, "Train through validated hostile defeats.");
			weighted = Toggle(encounters, "WeightedContribution", true, "Weight part of the reward by measured health loss.");
			killBase = Number(encounters, "BaseKillXP", 1f, 0f, 1000f, "Base XP pool per defeated enemy.");
			healthReference = Number(encounters, "ReferenceHealth", 30f, 1f, 100000f, "Reference enemy max HP.");
			attackReference = Number(encounters, "ReferenceAttack", 10f, 1f, 100000f, "Reference enemy attack.");
			healthWeight = Number(encounters, "HealthWeight", 0.65f, 0f, 3f, "Exponent applied to the health ratio.");
			attackWeight = Number(encounters, "AttackWeight", 0.35f, 0f, 3f, "Exponent applied to observed enemy attack strength when available.");
			minAttack = Number(encounters, "MinimumAttackForCalculation", 10f, 0f, 10000f, "Floor for an available attack estimate. A missing estimate uses the health-only formula.");
			shared = Number(encounters, "SharedParticipationFraction", 0.20f, 0f, 1f, "Fraction split evenly among eligible participants.");
			minReward = Number(encounters, "MinimumReward", 0.05f, 0f, 10000f, "Minimum encounter XP before contribution.");
			maxReward = Number(encounters, "MaximumReward", 100f, 0f, 10000f, "Maximum encounter XP before contribution.");
			boss = Number(encounters, "BossMultiplier", 2f, 0f, 20f, "Multiplier for boss encounters.");
			elite = Number(encounters, "EliteMultiplier", 1f, 0f, 20f, "Optional multiplier for enemies with Elite Creatures Reborn traits.");
			threshold = Number(encounters, "MinimumContribution", 0.03f, 0f, 1f, "Required share of the enemy health pool for XP.");
			maxEncounters = Integer(encounters, "MaximumTrackedEncounters", 1024, 1, 4096, "Maximum number of open combat ledgers.");
			maxParticipants = Integer(encounters, "MaximumParticipantsPerEnemy", 32, 1, 64, "Maximum contributing creatures tracked for one enemy.");
			encounterExpiry = Integer(encounters, "InactivitySeconds", 120, 10, 300, "Prune inactive combat encounters and participant contributions.");
			enemyOverrides = config.Bind(encounters, "EnemyDifficulty", "", "Host: optional comma-separated prefab=multiplier overrides.");
			prefabRates = config.Bind(main, "PrefabXPRates", "", "Host: comma-separated prefab=multiplier overrides. A listed prefab replaces its origin XP rate.");
			tameTraits = Toggle(traits, "NaturalTameTraits", true, "Reveal personality for natural tames, offspring, and eligible dev-command tames.");
			summonTraits = Toggle(traits, "SummonTraits", true, "Reveal personality for managed summons.");
			speciesPerks=Toggle(traits,"SpeciesPerks",false,"Host: allow adult Boars and Necks to have a bonus species trait outside the normal slots.");
			expansion=Toggle(traits,"ExpandedTraits",false,"Enable expanded traits, rare flight traits and construct Aspects. Off restores legacy balance without rerolling.");
			expansionIds=config.Bind(traits,"ExpandedTraitIdsV1",CreatureTraits.DefaultIds,"Host: comma-separated new IDs eligible for new rolls and TP choices. Retained rolls are preserved.");
			var migrated=Toggle(traits,"FlightTraitIdsMigrated",false,"Records the one-time upgrade of the default expanded trait list.");
			if (!migrated.Value)
			{
				if (expansionIds.Value==CreatureTraits.PreviousIds) expansionIds.Value=CreatureTraits.DefaultIds;
				migrated.Value=true;
			}
			tamePool = Integer(traits, "NaturalTraitMask", 1023, 0, 1023, "Allowed legacy trait bits in the order listed in the playtest notes.");
			summonPool = Integer(traits, "SummonTraitMask", 255, 0, 1023, "Allowed trait bits in the order listed in the playtest notes.");
			mountTraits = Toggle(traits, "MobilityTraits", true, "Include jump and swim traits in eligible tame and offspring pools.");
			amphibious = Toggle(traits, "Amphibious", true, "Include Amphibious in personality rolls. Necks and crocodiles get the normal weight, other companions get a rare roll.");
			traitRerolls = Toggle(traits, "AllowTraitRerolls", true, $"Allow owners to spend {CreatureTrainingRecord.RerollPrice} TP replacing a personality trait.");
			inheritance = Number(traits, "InheritanceChance", 0.15f, 0f, 1f, "Chance to draw one eligible parental trait when offspring roll at least one trait.");
			const string mounts = "Mount Mobility";
			mountJump = Toggle(mounts, "JumpEnabled", true, "Use Kratyr's jump profiles for ground mounts.");
			mountSwim = Toggle(mounts, "SwimEnabled", true, "Use Kratyr's mounted swim profiles.");
			jumpBond = Number(mounts, "MaxBondJumpBonus", 0.08f, 0f, 0.5f, "Fractional jump height gained at 100 Bond with the rider.");
			mountProfiles = config.Bind(mounts, "PrefabOverrides", "", "Host: Prefab=jump height,swim speed,forward speed cap in air,max forward reach. Height and reach are in metres, speeds in metres/second. Older two-value entries inherit the species' forward settings. Separate prefabs with semicolons. 0 jump prevents jumping. 0 swim keeps native swimming.");
			MountSprint = config.Bind(mounts, "AutoSprintShortcut", new KeyboardShortcut(UnityEngine.KeyCode.R), "Local: toggle auto sprint while riding. Clear the shortcut to disable.");
			traitWeights = new[]
			{
				Integer(traits, "ZeroTraitWeight", 30, 0, 10000, "Weight for zero traits."),
				Integer(traits, "OneTraitWeight", 50, 0, 10000, "Weight for one trait."),
				Integer(traits, "TwoTraitWeight", 18, 0, 10000, "Weight for two traits."),
				Integer(traits, "ThreeTraitWeight", 2, 0, 10000, "Weight for three traits.")
			};
			float[] rates = { 0.0075f, 0.0045f, 0.002f, 0.0015f, 0.0025f, 0.01f, 0.003f, 0.005f, 0.0025f, 0.002f, 0.0025f, 0.004f };
			float[] caps = { 4f, 4f, 0.5f, 0.5f, 0.4f, 2f, 1f, 1f, 0.35f, 0.30f, 0.50f, 1f };
			float[] maxima = { 10f, 10f, 0.5f, 0.5f, 0.95f, 2f, 2f, 2f, 1f, 1f, 1f, 2f };
			effectRates = new ConfigEntry<float>[rates.Length];
			effectCaps = new ConfigEntry<float>[caps.Length];
			for (int i = 0; i < rates.Length; i++)
			{
				effectRates[i] = Number("Training Attribute Effects", EffectNames[i] + "PerPoint", rates[i], 0f, 1f,
					i == (int)TrainingEffect.Stamina ? "Joint wear reduction per rank above 100. The first 100 ranks give 80% of this rate. Maximum reduction is 95%."
						: "Fractional effect per effective point.");
				effectCaps[i] = Number("Training Attribute Effects", EffectNames[i] + "Cap", caps[i], 0f, maxima[i], "Maximum fractional effect.");
			}
			var capUpdated = Toggle(main, "TaskPowerCap0273Applied", false, "One-time upgrade of the previous 25% task power cap.");
			if (!capUpdated.Value)
			{
				var taskCap = effectCaps[(int)TrainingEffect.TaskPower];
				if (taskCap.Value == .25f) taskCap.Value = caps[(int)TrainingEffect.TaskPower];
				capUpdated.Value = true;
			}
			config.SettingChanged += (_, args) =>
			{
				if (args.ChangedSetting.Definition.Section is main or encounters or traits or mounts or "Training Attribute Effects") Revision++;
			};
			return;

			ConfigEntry<bool> Toggle(string section, string key, bool value, string description)
				=> config.Bind(section, key, value, "Host: " + description);
			ConfigEntry<float> Number(string section, string key, float value, float min, float max, string description)
				=> config.Bind(section, key, value, new ConfigDescription("Host: " + description, new AcceptableValueRange<float>(min, max)));
			ConfigEntry<int> Integer(string section, string key, int value, int min, int max, string description)
				=> config.Bind(section, key, value, new ConfigDescription("Host: " + description, new AcceptableValueRange<int>(min, max)));
		}

		internal int Revision { get; private set; }

		internal TrainingSettings Read() => new TrainingSettings
		{
			Enabled = enabled.Value, Tames = tames.Value, Offspring = offspring.Value, Persistent = persistentSummons.Value, Temporary = temporarySummons.Value,
			Natural = natural.Value, Levels = trainingLevels.Value, Travel = travel.Value, NaturalCap = naturalCap.Value, Points = points.Value,
			AttributeCurve = new TrainingCurve(attributeBase.Value, attributeScale.Value, attributePower.Value),
			LevelCurve = new TrainingCurve(levelBase.Value, levelScale.Value, levelPower.Value),
			Overflow = overflow.Value, OverflowFactor = overflowFactor.Value,
			TameRate = tameRate.Value, OffspringRate = offspringRate.Value, SummonRate = summonRate.Value,
			TameTraits = tameTraits.Value, SummonTraits = summonTraits.Value, TamePool = tamePool.Value, SummonPool = summonPool.Value,
			MountJump = mountJump.Value, MountSwim = mountSwim.Value, MobilityTraits = mountTraits.Value, JumpBond = jumpBond.Value,
			Inheritance = inheritance.Value, MountProfiles = mountProfiles.Value,
			SpeciesPerks=speciesPerks.Value, Expansion=expansion.Value, ExpansionIds=CreatureTraits.ParseIds(expansionIds.Value),
			Amphibious = amphibious.Value, TraitRerolls = traitRerolls.Value, MaxTrainedStars = maxTrainedStars.Value,
			Combat = combat.Value, Weighted = weighted.Value, Diagnostics = diagnostics.Value, KillBase = killBase.Value,
			HealthReference = healthReference.Value, AttackReference = attackReference.Value, HealthWeight = healthWeight.Value, AttackWeight = attackWeight.Value,
			Shared = shared.Value, MinReward = Math.Min(minReward.Value, maxReward.Value), MaxReward = maxReward.Value,
			BossFactor = boss.Value, EliteFactor = elite.Value, MinimumContribution = threshold.Value, MinimumAttack = minAttack.Value, EnemyOverrides = enemyOverrides.Value,
			MaxEncounters = maxEncounters.Value, MaxParticipants = maxParticipants.Value, EncounterExpiry = encounterExpiry.Value,
			PrefabRates = prefabRates.Value, TraitWeights = Array.ConvertAll(traitWeights, entry => entry.Value),
			EffectRates = Array.ConvertAll(effectRates, entry => entry.Value), EffectCaps = Array.ConvertAll(effectCaps, entry => entry.Value)
		};
	}

	internal struct TrainingSettings
	{
		internal bool Enabled, Tames, Offspring, Persistent, Temporary, Natural, Levels, Travel, TameTraits, SummonTraits, Combat, Weighted, Diagnostics;
		internal int NaturalCap, Points, Overflow, TamePool, SummonPool, MaxEncounters, MaxParticipants, EncounterExpiry;
		internal float OverflowFactor, TameRate, OffspringRate, SummonRate, KillBase, HealthReference, AttackReference, HealthWeight, AttackWeight;
		internal float Shared, MinReward, MaxReward, BossFactor, EliteFactor, MinimumContribution, MinimumAttack;
		internal bool MountJump, MountSwim, MobilityTraits, Expansion, SpeciesPerks;
		internal ulong ExpansionIds;
		internal bool Amphibious, TraitRerolls;
		internal int MaxTrainedStars;
		internal float JumpBond, Inheritance;
		internal TrainingCurve AttributeCurve, LevelCurve;
		internal string EnemyOverrides, PrefabRates, MountProfiles;
		internal int[] TraitWeights;
		internal float[] EffectRates, EffectCaps;
		internal float Rate(TrainingEffect effect) => EffectRates?[(int)effect] ?? 0f;
		internal float Cap(TrainingEffect effect) => EffectCaps?[(int)effect] ?? 0f;
		internal float Bonus(TrainingEffect effect, CreatureTrainingRecord.Attribute attribute, int draft = 0)
			=> effect == TrainingEffect.Stamina
				? CreatureTrainingRecord.JointWearReduction(attribute, Rate(effect), Cap(effect), draft)
				: CreatureTrainingRecord.AttributeBonus(CreatureTrainingRecord.Effective(attribute, Overflow, OverflowFactor, draft),
					Rate(effect), Cap(effect));
		internal void Write(ZPackage packet)
		{
			packet.Write(Enabled); packet.Write(Tames); packet.Write(Offspring); packet.Write(Persistent); packet.Write(Temporary);
			packet.Write(Natural); packet.Write(Levels); packet.Write(Travel); packet.Write(TameTraits); packet.Write(SummonTraits);
			packet.Write(NaturalCap); packet.Write(Points); packet.Write(Overflow); packet.Write(TamePool); packet.Write(SummonPool);
			packet.Write(OverflowFactor); packet.Write(TameRate); packet.Write(OffspringRate); packet.Write(SummonRate);
			WriteCurve(packet, AttributeCurve); WriteCurve(packet, LevelCurve);
			packet.Write(PrefabRates ?? "");
			packet.Write(MountJump); packet.Write(MountSwim); packet.Write(MobilityTraits); packet.Write(JumpBond);
			packet.Write(Inheritance); packet.Write(MountProfiles ?? "");
			for (int i = 0; i < 4; i++) packet.Write(TraitWeights?[i] ?? 0);
			for (int i = 0; i < CreatureTrainingConfig.EffectNames.Length; i++) { packet.Write(Rate((TrainingEffect)i)); packet.Write(Cap((TrainingEffect)i)); }
			packet.Write(SpeciesPerks); packet.Write(Expansion); packet.Write((long)ExpansionIds);
			packet.Write(Amphibious); packet.Write(TraitRerolls); packet.Write(MaxTrainedStars);
		}
		internal static TrainingSettings Read(ZPackage packet)
		{
			var result = new TrainingSettings
			{
				Enabled = packet.ReadBool(), Tames = packet.ReadBool(), Offspring = packet.ReadBool(), Persistent = packet.ReadBool(), Temporary = packet.ReadBool(),
				Natural = packet.ReadBool(), Levels = packet.ReadBool(), Travel = packet.ReadBool(), TameTraits = packet.ReadBool(), SummonTraits = packet.ReadBool(),
				NaturalCap = packet.ReadInt(), Points = packet.ReadInt(), Overflow = packet.ReadInt(), TamePool = packet.ReadInt(), SummonPool = packet.ReadInt(),
				OverflowFactor = packet.ReadSingle(), TameRate = packet.ReadSingle(), OffspringRate = packet.ReadSingle(), SummonRate = packet.ReadSingle(),
				AttributeCurve = ReadCurve(packet), LevelCurve = ReadCurve(packet),
				PrefabRates = packet.ReadString(),
				MountJump = packet.ReadBool(), MountSwim = packet.ReadBool(), MobilityTraits = packet.ReadBool(), JumpBond = packet.ReadSingle(),
				Inheritance = packet.ReadSingle(), MountProfiles = packet.ReadString(),
				TraitWeights = new int[4], EffectRates = new float[CreatureTrainingConfig.EffectNames.Length], EffectCaps = new float[CreatureTrainingConfig.EffectNames.Length]
			};
			for (int i = 0; i < result.TraitWeights.Length; i++) result.TraitWeights[i] = packet.ReadInt();
			for (int i = 0; i < result.EffectRates.Length; i++) { result.EffectRates[i] = packet.ReadSingle(); result.EffectCaps[i] = packet.ReadSingle(); }
			result.SpeciesPerks=packet.ReadBool(); result.Expansion=packet.ReadBool(); result.ExpansionIds=(ulong)packet.ReadLong();
			result.Amphibious = packet.ReadBool(); result.TraitRerolls = packet.ReadBool();
			result.MaxTrainedStars = Math.Max(0, Math.Min(100, packet.ReadInt()));
			return result;
		}
		private static void WriteCurve(ZPackage packet, TrainingCurve curve) { packet.Write(curve.Base); packet.Write(curve.Scale); packet.Write(curve.Power); }
		private static TrainingCurve ReadCurve(ZPackage packet) => new TrainingCurve(packet.ReadSingle(), packet.ReadSingle(), packet.ReadSingle());

		internal static bool TryParseRates(string text, out Dictionary<int, float> result)
		{
			result = new Dictionary<int, float>();
			if (string.IsNullOrWhiteSpace(text)) return true;
			if (text.Length > 4096) return false;
			foreach (var entry in text.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
			{
				var parts = entry.Split('=');
				if (parts.Length != 2 || parts[0].Trim().Length == 0 || !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float value)
					|| !TamedStatRules.Finite(value) || value < 0f || value > 20f || result.Count >= 200
					|| result.ContainsKey(parts[0].Trim().GetStableHashCode())) return false;
				result.Add(parts[0].Trim().GetStableHashCode(), value);
			}
			return true;
		}
	}
}
