using System;
using System.Collections.Generic;
using System.Text;

namespace Kratyr.Companions
{
	internal enum ConstructPart { Chassis, Core, Joints }
	internal enum ConstructMaterialGroup { Raw, Metal, Hide, Resin }

	internal readonly struct ConstructMaterial
	{
		internal readonly string Name, Prefab;
		internal readonly float Health, Damage, Speed, Weight, AttackSpeed;
		internal readonly uint Tint;
		internal readonly ConstructMaterialGroup Group;
		internal readonly float Armor, FormWearResistance;

		private ConstructMaterial(string name, string prefab, float health, float damage, float speed, float weight, uint tint,
			float attackSpeed = 1f, ConstructMaterialGroup group = ConstructMaterialGroup.Raw, float armor = 0f, float formWearResistance = 0f)
		{
			Name = name; Prefab = prefab; Health = health; Damage = damage; Speed = speed; Weight = weight; Tint = tint; AttackSpeed = attackSpeed;
			Group = group; Armor = armor; FormWearResistance = formWearResistance;
		}

		internal float Metallic => Group == ConstructMaterialGroup.Metal ? .78f : 0f;
		internal float Smoothness => Prefab switch
		{
			"Obsidian" => .89f, "Crystal" => .91f, "Flint" => .66f,
			"Stone" or "Grausten" => .09f, "BlackMarble" => .28f,
			_ => Group == ConstructMaterialGroup.Metal ? .74f : .15f
		};
		internal bool Plate => Group == ConstructMaterialGroup.Metal || Prefab == "Chitin";
		internal float Capacity => Prefab switch { "Obsidian" => .80f, "Flint" => .60f, "Crystal" => .75f, _ => 1f };
		internal const int StructuralCount = 8;
		internal static readonly ConstructMaterial[] All =
		{
			new ConstructMaterial("Wood", "Wood", 1f, 1f, 1f, 0.50f, 0xe0ab70),
			new ConstructMaterial("Core Wood", "RoundLog", 1.15f, 1.05f, 0.98f, 0.80f, 0xc2733f, formWearResistance: .15f),
			new ConstructMaterial("Stone", "Stone", 1.50f, 1.12f, 0.85f, 1.55f, 0xabbccc, formWearResistance: .50f),
			new ConstructMaterial("Obsidian", "Obsidian", 1.58f, 1.65f, 0.91f, 1.10f, 0x565173, formWearResistance: .25f),
			new ConstructMaterial("Copper", "Copper", 1.65f, 1.25f, 0.80f, 1.80f, 0xf69a62, group: ConstructMaterialGroup.Metal, armor: 0.10f, formWearResistance: .20f),
			new ConstructMaterial("Bronze", "Bronze", 1.75f, 1.35f, 0.80f, 1.85f, 0xd9a355, group: ConstructMaterialGroup.Metal, armor: 0.14f, formWearResistance: .35f),
			new ConstructMaterial("Iron", "Iron", 2.15f, 1.52f, 0.75f, 2.25f, 0x8492a0, group: ConstructMaterialGroup.Metal, armor: 0.18f, formWearResistance: .50f),
			new ConstructMaterial("Silver", "Silver", 1.82f, 1.60f, 0.84f, 2.40f, 0xe8f0f9, group: ConstructMaterialGroup.Metal, armor: 0.14f),
			new ConstructMaterial("Resin", "Resin", 1f, 1f, 1f, 1f, 0, 1.02f, ConstructMaterialGroup.Resin),
			new ConstructMaterial("Deer Hide", "DeerHide", 1f, 1f, 1.05f, 1f, 0, 1.05f, ConstructMaterialGroup.Hide),
			new ConstructMaterial("Leather Scraps", "LeatherScraps", 1f, 1f, 1.02f, 1f, 0, 1.04f, ConstructMaterialGroup.Hide),
			new ConstructMaterial("Wolf Pelt", "WolfPelt", 1.02f, 1f, 1.08f, 1f, 0, 1.08f, ConstructMaterialGroup.Hide),
			new ConstructMaterial("Lox Pelt", "LoxPelt", 1.04f, 1f, 1.03f, 1f, 0, 1.12f, ConstructMaterialGroup.Hide),
			new ConstructMaterial("Fine Wood", "FineWood", 1.12f, 1.08f, 1.04f, 0.60f, 0xffebbd),
			new ConstructMaterial("Ancient Bark", "ElderBark", 1.25f, 1.14f, 0.94f, 0.80f, 0x78563d),
			new ConstructMaterial("Yggdrasil Wood", "YggdrasilWood", 1.35f, 1.35f, 1.01f, 0.80f, 0x9b9d69),
			new ConstructMaterial("Ashwood", "Blackwood", 1.45f, 1.46f, 0.97f, 0.80f, 0x523934),
			new ConstructMaterial("Flint", "Flint", 1.35f, 1.27f, 0.92f, 1.28f, 0xcdcbb7, formWearResistance: .20f),
			new ConstructMaterial("Black Marble", "BlackMarble", 1.69f, 1.46f, 0.81f, 1.83f, 0x48434a),
			new ConstructMaterial("Grausten", "Grausten", 1.76f, 1.27f, 0.82f, 1.82f, 0xb9a49c),
			new ConstructMaterial("Tin", "Tin", 1.55f, 1.13f, 0.85f, 1.58f, 0xc6d2dc, group: ConstructMaterialGroup.Metal, armor: 0.08f, formWearResistance: .10f),
			new ConstructMaterial("Black Metal", "BlackMetal", 2.25f, 1.70f, 0.75f, 2.15f, 0x49534b, group: ConstructMaterialGroup.Metal, armor: 0.21f),
			new ConstructMaterial("Flametal", "FlametalNew", 2.35f, 1.83f, 0.77f, 2.12f, 0xbd614d, group: ConstructMaterialGroup.Metal, armor: 0.24f),
			new ConstructMaterial("Troll Hide", "TrollHide", 1.10f, 1f, 1.03f, 1.05f, 0, 1.04f, ConstructMaterialGroup.Hide, 0.06f),
			new ConstructMaterial("Scale Hide", "ScaleHide", 1.06f, 1f, 1.04f, 1f, 0, 1.08f, ConstructMaterialGroup.Hide, 0.03f),
			new ConstructMaterial("Bear Hide", "BjornHide", 1.08f, 1f, 1.01f, 1.05f, 0, 1.06f, ConstructMaterialGroup.Hide, 0.05f),
			new ConstructMaterial("Asksvin Hide", "AskHide", 1.08f, 1f, 1.05f, 1f, 0, 1.10f, ConstructMaterialGroup.Hide, 0.04f),
			new ConstructMaterial("Timberwood", "Frostwood", 1.55f, 1.50f, 0.99f, 0.80f, 0xc8d9e0),
			new ConstructMaterial("Bloodgold", "Gold", 2.48f, 1.95f, 0.79f, 2.60f, 0xcbad67, group: ConstructMaterialGroup.Metal, armor: 0.26f),
			new ConstructMaterial("Moose Hide", "MooseHide", 1.12f, 1f, 1.07f, 1f, 0, 1.10f, ConstructMaterialGroup.Hide, 0.05f),
			new ConstructMaterial("Seal Pelt", "SealHide", 1.05f, 1f, 1.10f, 1f, 0, 1.12f, ConstructMaterialGroup.Hide, 0.02f),
			new ConstructMaterial("Crystal", "Crystal", 1.48f, 1.56f, 0.93f, 1.41f, 0x75dcff, formWearResistance: .30f),
			new ConstructMaterial("Fox Pelt", "FoxPelt_TW", 1f, 1f, 1.05f, 1f, 0, 1.05f, ConstructMaterialGroup.Hide),
			new ConstructMaterial("Elaking Hair Bundle", "ElakingHairBundle", 1f, 1f, 1f, 1f, 0, group: ConstructMaterialGroup.Hide),
			new ConstructMaterial("Chitin", "Chitin", 1.40f, 1.20f, .95f, 1.05f, 0xd4b590, armor: .10f, formWearResistance: .15f)
		};

		internal static string ClearSelection(string selection, char code) => selection.Replace(code.ToString(), string.Empty);
		internal static int RemainingSelection(int limit, int selected, int available, int reserved)
			=> Math.Max(0, Math.Min(limit - selected, available - reserved));
		internal static int Index(char code) => code <= '9' ? code - '0' : code - 'A' + 10;
		internal static char Code(int index) => (char)(index < 10 ? '0' + index : 'A' + index - 10);
		internal static bool CanFit(ConstructPart part, int index) => (uint)index < All.Length
			&& (part == ConstructPart.Chassis || All[index].Prefab != "Chitin")
			&& (part == ConstructPart.Joints ? All[index].Group is ConstructMaterialGroup.Hide or ConstructMaterialGroup.Resin
				: All[index].Group is ConstructMaterialGroup.Raw or ConstructMaterialGroup.Metal);
	}

	internal readonly struct ConstructMaterials
	{
		internal const string SavedKey = "KC_Construct.Materials";
		internal const int ChassisUnits = 20, CoreUnits = 4, JointUnits = 4, PlatingUnits = 5, JointResin = 5;
		private const int OldChassisUnits = 8;
		private const string Default = "0000000000000000";
		private readonly string code, jointExtras, coreMix;
		internal readonly FrameProfile Frame;
		internal float FormDurability => 1f + Frame.CapacityDelta;
		private readonly float[] coreEffects;
		private readonly (float Health, float Damage, float Durability, float Mass, float AttackSpeed) legacyCoreStats;
		internal float Core(CoreStat stat) => coreEffects?[(int)stat] ?? 0f;
		private readonly float[] jointStats;
		internal string JointBindings => jointExtras?.Substring(0, JointResin) ?? JointMaterials.DefaultBindings;
		internal string Reinforcement => jointExtras?.Substring(JointResin) ?? "";
		internal float Joint(JointStat stat) => jointStats?[(int)stat] ?? 0f;
		internal float JointConditionCost => (1f + Joint(JointStat.Wear)) / (1f + Joint(JointStat.Durability));
		private readonly bool current;
		private readonly int qualityRanks;
		internal int QualityMask => (Enhanced(ConstructPart.Chassis) ? 1 : 0) | (Enhanced(ConstructPart.Core) ? 2 : 0) | (Enhanced(ConstructPart.Joints) ? 4 : 0);
		private readonly int legacyParts, frameUnits, headerLength;
		private readonly ConstructChassis chassis;
		private ConstructMaterials(string code, bool current, int legacyParts = 0, ConstructChassis chassis = null, int frameUnits = ChassisUnits, int headerLength = 2, int qualityRanks = 0, string jointExtras = null, string coreMix = null)
		{
			this.qualityRanks = qualityRanks;
			this.code = code; this.current = current; this.legacyParts = legacyParts; this.chassis = chassis;
			this.frameUnits = frameUnits; this.headerLength = headerLength;
			this.jointExtras = jointExtras;
			this.coreMix = coreMix;
			legacyCoreStats = AnimationCoreMaterials.Migrated(coreMix) ? AnimationCoreMaterials.Stats(coreMix) : default;
			coreEffects = CoreFabrication.Expanded(coreMix) ? CoreFabrication.Stats(coreMix) : null;
			jointStats = null;
			Frame = default;
			var frame = Part(ConstructPart.Chassis);
			Frame = FrameProfile.Calculate(frame,frame.Length);
			if (ResinJoints) jointStats = JointMaterials.Calculate(Part(ConstructPart.Joints), JointBindings, Reinforcement);
		}
		private string Mix => code ?? Default;
		internal string Code => Mix + (coreMix == null ? "" : "@" + coreMix) + (jointExtras == null ? "" : "#" + jointExtras) + (qualityRanks == 0 ? "" : "!r" + qualityRanks.ToString("X6"));
		internal int QualityRank(ConstructPart part) => (qualityRanks >> (8 * (int)part)) & 255;
		internal ConstructMaterials WithVariant(ConstructChassis variant)
		{
			if (!Chassis.CanSwitchTo(variant)) throw new InvalidOperationException("Incompatible Form variant.");
			string header = FormattableString.Invariant($"{CoreRecipeVersion}/{variant.Id}:");
			return new ConstructMaterials(header + code.Substring(headerLength), current, legacyParts, variant,
				frameUnits, header.Length, qualityRanks, jointExtras, coreMix);
		}

		internal ConstructMaterials WithRank(ConstructPart part, int rank)
		{
			int shift = 8 * (int)part;
			return new ConstructMaterials(code, current, legacyParts, chassis, frameUnits, headerLength,
				(qualityRanks & ~(255 << shift)) | (rank << shift), jointExtras, coreMix);
		}
		internal ConstructMaterials WithQuality(int mask) => WithRank(ConstructPart.Chassis, mask & 1)
			.WithRank(ConstructPart.Core, (mask >> 1) & 1).WithRank(ConstructPart.Joints, (mask >> 2) & 1);
		internal bool Enhanced(ConstructPart part) => QualityRank(part) > 0;
		private float Power(ConstructPart part) => 1f + .05f * SubclassRules.Strength(QualityRank(part));
		internal ConstructChassis Chassis => chassis ?? ConstructChassis.Greydwarf;
		internal int FrameUnits => current ? frameUnits : ChassisUnits;
		internal bool UsesImage => current && (Chassis.Id != WoodGreydwarf.Chassis || frameUnits != ChassisUnits);
		internal bool HasStoredMix => code != null;
		internal bool Legacy => !current;
		internal int CoreRecipeVersion => current ? code[0] - '0' : HasStoredMix ? 1 : 0;
		private int MaterialCodeLength => code.Length - (legacyParts == 0 ? 0 : 2);
		private int PartsEnd => headerLength + frameUnits + CoreUnits + JointUnits;
		internal string Plating => current && MaterialCodeLength > PartsEnd
			? code.Substring(PartsEnd + 1, MaterialCodeLength - PartsEnd - 3) : "";
		internal bool ResinJoints => current && MaterialCodeLength > PartsEnd && code[MaterialCodeLength - 1] == '1';
		private int StoredChassisSize => current ? frameUnits : OldChassisUnits;
		internal bool LegacyPart(ConstructPart part) => Legacy || (legacyParts & (1 << (int)part)) != 0;
		internal int LegacyPartsExcept(ConstructPart part) => (current ? legacyParts : HasStoredMix ? 7 : 15)
			& ~(part == ConstructPart.Joints ? 12 : 1 << (int)part);
		internal int LegacyRepairWood(ConstructPart part) => !LegacyPart(part) ? 0 : part == ConstructPart.Chassis ? 4
			: part == ConstructPart.Joints && HasStoredMix && (legacyParts & 8) == 0 ? 2 : 0;

		internal ConstructMaterial Majority => MainMaterial(Part(ConstructPart.Chassis));
		internal string ChassisName => DisplayName("", false);
		internal string DisplayName(string nickname, bool hideMaterials)
		{
			string name = string.IsNullOrWhiteSpace(nickname) ? Chassis.Name : nickname;
			if (hideMaterials) return name;
			string plating = Plating;
			return (plating.Length == 0 ? "" : MainMaterial(plating).Name + " plated ") + Majority.Name + " " + name;
		}
		internal static string ChassisNameFor(string fitted, string plating, ConstructChassis chassis = null)
			=> (plating.Length == 0 ? "" : MainMaterial(plating).Name + " plated ") + MainMaterial(fitted).Name + " " + (chassis ?? ConstructChassis.Greydwarf).Name;

		private static ConstructMaterial MainMaterial(string fitted)
		{
			int best = 0, count = 0;
			for (int i = 0; i < ConstructMaterial.All.Length; i++)
			{
				int candidate = Count(fitted, i);
				if (candidate <= count) continue;
				best = i;
				count = candidate;
			}
			return ConstructMaterial.All[best];
		}

		private float Quality(ConstructPart part) => Power(part) - 1f;
		private float ChassisHealth => Quality(ConstructPart.Chassis) + (LegacyPart(ConstructPart.Chassis) ? LegacyFactor(ConstructPart.Chassis)
			: Average(Part(ConstructPart.Chassis), FrameUnits, Stat.Health)) + PlatingHealthBonus;
		private float ChassisDamage => Quality(ConstructPart.Chassis) + (LegacyPart(ConstructPart.Chassis) ? 1f : Average(Part(ConstructPart.Chassis), FrameUnits, Stat.Damage));
		private float ChassisMovement => Quality(ConstructPart.Chassis) + (LegacyPart(ConstructPart.Chassis) ? 1f
			: Average(Part(ConstructPart.Chassis), FrameUnits, Stat.Speed) + PlatingSpeed(Plating) - 1f);
		private float ChassisMass => Average(Part(ConstructPart.Chassis), LegacyPart(ConstructPart.Chassis) ? OldChassisUnits : FrameUnits,
			Stat.Weight) * PlatingMass(Plating);
		private float JointHealth => Quality(ConstructPart.Joints) + (1f + Joint(JointStat.HP));
		private float JointMovement => Quality(ConstructPart.Joints) + (LegacyPart(ConstructPart.Joints) ? LegacyFactor(ConstructPart.Joints)
			: ResinJoints ? 1f + Joint(JointStat.Move) : Average(Part(ConstructPart.Joints), JointUnits, Stat.JointSpeed));
		private float JointAttackSpeed => Quality(ConstructPart.Joints) + (LegacyPart(ConstructPart.Joints) ? 1f : ResinJoints ? 1f + Joint(JointStat.Attack) : Average(Part(ConstructPart.Joints), JointUnits, Stat.Attack));
		internal float HealthFactor => ActiveHealthFactor(true, true);
		internal float ActiveHealthFactor(bool form, bool joints) => Math.Max(.01f, (form ? ChassisHealth : 1f) + (joints ? JointHealth : 1f) + CoreStats.Health - 2f + Quality(ConstructPart.Core));
		internal float DamageFactor => ActiveDamageFactor(true);
		internal float ActiveDamageFactor(bool form) => Math.Max(0f, (form ? ChassisDamage : 1f) + CoreStats.Damage - 1f + Quality(ConstructPart.Core));
		internal float SpeedFactor => ActiveSpeedFactor(true, true);
		internal float ActiveSpeedFactor(bool form, bool joints) => Math.Max(.05f, (form ? ChassisMovement : 1f) + (joints ? JointMovement : 1f) - 1f + Core(CoreStat.Move));
		internal float WeightFactor => ActiveWeightFactor(true);
		internal float ActiveWeightFactor(bool form) => (form ? ChassisMass : 1f) * CoreStats.Mass;
		internal float AttackSpeedFactor => ActiveAttackSpeedFactor(true);
		internal float ActiveAttackSpeedFactor(bool joints) => Math.Max(.1f, (joints ? JointAttackSpeed : 1f) + CoreStats.AttackSpeed - 1f + Quality(ConstructPart.Core));
		internal float CoreDurability => CoreStats.Durability;
		internal float JointArmor => Power(ConstructPart.Joints) * Joint(JointStat.Reduction);
		internal float PlatingHealthBonus => PlatingBonus(Plating, Chassis.Plates);
		internal float PlatingArmor => Power(ConstructPart.Chassis) * PlatingHealthBonus;
		internal float Armor => JointArmor + PlatingArmor + Core(CoreStat.Reduction);

		private (float Health, float Damage, float Durability, float Mass, float AttackSpeed) CoreStats =>
			coreEffects != null ? (1f + Core(CoreStat.Health), 1f + Core(CoreStat.Damage), Math.Max(.01f, 1f + Core(CoreStat.Durability)), 1f, 1f + Core(CoreStat.Attack))
				: coreMix != null ? legacyCoreStats : CoreRecipeVersion == AnimationCoreMaterials.RecipeVersion ? AnimationCoreMaterials.Stats(Part(ConstructPart.Core))
				: (1f, LegacyPart(ConstructPart.Core) ? LegacyFactor(ConstructPart.Core) : Average(Part(ConstructPart.Core), CoreUnits, Stat.CoreDamage), 1f, 1f, 1f);

		internal IEnumerable<(string Label, float Value, bool Percent, bool LowerIsBetter)> PartStats(ConstructPart part)
		{
			yield return ("Wear", ComponentWear(part), false, true);
			switch (part)
			{
				case ConstructPart.Chassis:
					yield return ("HP", ChassisHealth, false, false);
					yield return ("Damage", ChassisDamage, false, false);
					yield return ("Movement", ChassisMovement, false, false);
					yield return ("Mass", ChassisMass, false, true);
					yield return ("Form durability", FormDurability, false, false);
					foreach (var entry in Frame.Values()) yield return (entry.Key,entry.Value,true,false);
					yield return ("Damage reduction", PlatingArmor, true, false);
					break;
				case ConstructPart.Core:
					var core = CoreStats;
					yield return ("HP", core.Health + Quality(part), false, false);
					yield return ("Damage", core.Damage + Quality(part), false, false);
					yield return ("Mass", core.Mass, false, true);
					yield return ("Attack speed", core.AttackSpeed + Quality(part), false, false);
					yield return ("Durability", core.Durability, false, false);
					for (CoreStat stat = CoreStat.Regen; stat <= CoreStat.Dodge; stat++)
						if (stat != CoreStat.Attack)
							yield return (CoreFabrication.Labels[(int)stat], Core(stat), true, stat == CoreStat.Cooldown || stat == CoreStat.AbilityWear);

					break;
				case ConstructPart.Joints:
					yield return ("HP", JointHealth, false, false);
					yield return ("Movement", JointMovement, false, false);
					yield return ("Attack speed", JointAttackSpeed, false, false);
					yield return ("Damage reduction", JointArmor, true, false);
					for (JointStat stat = JointStat.Durability; stat <= JointStat.Spirit; stat++)
						yield return (JointMaterials.Labels[(int)stat], Joint(stat), true, false);
					break;
			}
		}

		private enum Stat { Health, Damage, Speed, Weight, PlateWeight, CoreDamage, JointSpeed, Attack }
		private static float PlatingBonus(string plates, int slots) => ArmorOf(plates, slots, ConstructMaterialGroup.Metal);
		private static float PlatingMass(string plates) => plates.Length == 0 ? 1f : 1f + 0.13f * Average(plates, plates.Length, Stat.PlateWeight);
		private static float PlatingSpeed(string plates) => 1f - (PlatingMass(plates) - 1f) * 0.25f;
		private static float ArmorOf(string fitted, int units, ConstructMaterialGroup group = ConstructMaterialGroup.Hide)
		{
			float armor = 0f;
			foreach (char value in fitted)
			{
				var material = ConstructMaterial.All[ConstructMaterial.Index(value)];
				if (group == ConstructMaterialGroup.Metal ? material.Plate : material.Group == group) armor += material.Armor;
			}
			return armor / units;
		}
		private static float Average(string materials, int units, Stat stat)
		{
			float total = units - materials.Length;
			foreach (char code in materials)
			{
				int index = ConstructMaterial.Index(code);
				var material = ConstructMaterial.All[index];
				total += stat switch
				{
					Stat.Health => material.Health, Stat.Damage => material.Damage, Stat.Speed => material.Speed, Stat.Weight => material.Weight,
					// Frame rebalance must not alter old Core recipes or existing plating speed.
					Stat.PlateWeight => material.Prefab switch { "Copper"=>1.75f, "Bronze"=>1.95f, "Silver"=>1.80f, "Gold"=>2.18f, _=>material.Weight },
					Stat.CoreDamage => 1f + ((material.Prefab switch { "Copper"=>1.22f, "Bronze"=>1.36f, "Silver"=>1.42f, _=>material.Damage }) - 1f) * 0.30f,
					Stat.JointSpeed => index < ConstructMaterial.StructuralCount ? 1f : material.Speed,
					_ => material.AttackSpeed
				};
			}
			return total / units;
		}

		private static readonly float[][] OldFactors =
		{
			new[] { 1f, 1.18f, 1.40f, 1.25f, 1.55f, 1.65f, 1.85f, 1.52f },
			new[] { 1f, 1.06f, 1.20f, 1.32f, 1.24f, 1.30f, 1.34f, 1.42f },
			new[] { 1f, 1.08f, 0.85f, 0.94f, 0.89f, 0.91f, 0.82f, 1.04f }
		};
		private float LegacyFactor(ConstructPart part)
		{
			var fitted = Part(part);
			float sum = 0f;
			foreach (char value in fitted) sum += OldFactors[(int)part][value - '0'];
			return sum / fitted.Length;
		}

		internal static string PreviewPart(string fitted, ConstructPart part, string plating = "", int frameUnits = ChassisUnits, int plateUnits = PlatingUnits) => part switch
		{
			ConstructPart.Chassis => PreviewChassis(fitted, plating, frameUnits, plateUnits),
			ConstructPart.Core => GolemStatText.Factor("damage", Average(fitted, CoreUnits, Stat.CoreDamage)) + " · " + WearText(1f),
			_ => string.Join(" · ", GolemStatText.Factor("movement", Average(fitted, JointUnits, Stat.JointSpeed)),
				GolemStatText.Factor("attack speed", Average(fitted, JointUnits, Stat.Attack)), GolemStatText.Factor("HP", Average(fitted, JointUnits, Stat.Health)),
				GolemStatText.Percent("damage reduction", ArmorOf(fitted, JointUnits)), WearText(1f))
		};

		internal static string FormUnitHint(char code, string frame, int frameUnits, string plates, int plateUnits, bool plating)
		{
			var material = ConstructMaterial.All[ConstructMaterial.Index(code)];
			var effects = new List<string>();
			void Add(string label, float delta, bool lower = false)
			{
				if (Math.Abs(delta) > .000001f) effects.Add(GolemStatText.Percent(label, delta, lower));
			}
			if (plating)
			{
				string next = plates + code;
				Add("max HP", material.Armor / plateUnits);
				Add("damage reduction", material.Armor / plateUnits);
				Add("movement", PlatingSpeed(next) - PlatingSpeed(plates));
				Add("mass", Average(frame, frameUnits, Stat.Weight) * (PlatingMass(next) - PlatingMass(plates)), true);
			}
			else
			{
				Add("max HP", (material.Health - 1f) / frameUnits);
				Add("damage", (material.Damage - 1f) / frameUnits);
				Add("movement", (material.Speed - 1f) / frameUnits);
				Add("mass", (material.Weight - 1f) * PlatingMass(plates) / frameUnits, true);
				Add("Form durability", (material.Capacity-1f)/frameUnits);
				Add("wear", -material.FormWearResistance / frameUnits, true);
			}
			return (effects.Count == 0 ? "Standard material" : "Per unit · " + string.Join(" · ", effects)) + (plating ? "" : FrameProfile.Calculate(code.ToString(),frameUnits).Text());
		}

		internal static string WearText(float multiplier) => GolemStatText.Factor("wear", multiplier, true);

		internal float ComponentWear(ConstructPart part) => ConstructConditionRules.WearFactor(0f, QualityRank(part))
			* (part == ConstructPart.Chassis ? 1f - FormWearResistance : part == ConstructPart.Core ? (coreEffects == null ? 1f / CoreDurability : 1f + Core(CoreStat.Wear)) : 1f + Joint(JointStat.Wear));

		internal float FormWearResistance
		{
			get
			{
				string fitted = Part(ConstructPart.Chassis);
				return WearResistance(fitted, fitted.Length);
			}
		}
		private static float WearResistance(string fitted, int units)
		{
			float sum = 0f;
			foreach (char code in fitted) sum += ConstructMaterial.All[ConstructMaterial.Index(code)].FormWearResistance;
			return units > 0 ? sum / units : 0f;
		}
		private static string PreviewChassis(string fitted, string plating, int frameUnits, int plateUnits)
		{
			float bonus = PlatingBonus(plating, plateUnits);
			var profile = FrameProfile.Calculate(fitted,frameUnits);
			float resistance = WearResistance(fitted,frameUnits);
			return string.Join(" · ", GolemStatText.Factor("HP", Average(fitted, frameUnits, Stat.Health) + bonus),
				GolemStatText.Factor("damage", Average(fitted, frameUnits, Stat.Damage)),
				GolemStatText.Factor("movement", Average(fitted, frameUnits, Stat.Speed) + PlatingSpeed(plating) - 1f),
				GolemStatText.Factor("mass", Average(fitted, frameUnits, Stat.Weight) * PlatingMass(plating), true), GolemStatText.Factor("Form durability",1f+profile.CapacityDelta), WearText(1f - resistance))
				+ (plating.Length == 0 ? "" : " · " + GolemStatText.Percent("plating defense", bonus)) + profile.Text();
		}

		internal string KitPreview(Dictionary<string,float> augmentDamage = null, float cap = .9f,
			bool form = true, bool core = true, bool joints = true)
		{
			var lines = new List<string>
			{
				string.Join(" · ", GolemStatText.Factor("HP", HealthFactor), GolemStatText.Factor("damage", DamageFactor),
					GolemStatText.Factor("movement", SpeedFactor), GolemStatText.Factor("mass", WeightFactor, true),
					GolemStatText.Factor("attack speed", AttackSpeedFactor))
			};
			if (Armor != 0f) lines.Add(GolemStatText.Percent("damage reduction at full condition", Armor));
			var extra = form ? Frame.Values() : new Dictionary<string,float>();
			lines.Add(GolemStatText.Factor("Form durability",FormDurability));
			void Add(string label, float value)
			{
				if (value == 0f) return;
				extra.TryGetValue(label, out float previous);
				extra[label] = previous + value;
			}
			for (CoreStat stat = CoreStat.Durability; stat <= CoreStat.Dodge; stat++)
			{
				if (stat is CoreStat.Reduction or CoreStat.Move or CoreStat.Attack or CoreStat.Wear) continue;
				if (core || !DamageSections.Typed(CoreFabrication.Labels[(int)stat])) Add(CoreFabrication.Labels[(int)stat], stat == CoreStat.Durability ? CoreDurability - 1f : Core(stat));
			}
			for (JointStat stat = JointStat.Durability; stat <= JointStat.Spirit; stat++)
				if (joints || !DamageSections.Typed(JointMaterials.Labels[(int)stat])) Add(JointMaterials.Labels[(int)stat], Joint(stat));
			if (augmentDamage != null) foreach (var bonus in augmentDamage) Add(bonus.Key,bonus.Value);
			foreach (var pair in extra)
				if (!DamageSections.Typed(pair.Key) && Math.Abs(pair.Value) > .000001f)
					lines.Add(GolemStatText.Percent(pair.Key, pair.Value, pair.Key == CoreFabrication.Labels[(int)CoreStat.Cooldown]
						|| pair.Key == CoreFabrication.Labels[(int)CoreStat.AbilityWear]));
			foreach (var part in new[]{ConstructPart.Chassis, ConstructPart.Core, ConstructPart.Joints})
			{
				float wear = ComponentWear(part);
				if (Math.Abs(wear - 1f) > .000001f) lines.Add(GolemStatText.Factor(part == ConstructPart.Chassis ? "Form wear" : part + " wear", wear, true));
			}
			return string.Join(" · ", lines) + DamageSections.Format(extra, (key,value) => GolemStatText.Percent(key,DamageSections.Bonus(key) ? value : Math.Min(cap,value)));
		}

		internal string Part(ConstructPart part)
		{
			int offset = current ? headerLength : 0;
			return part switch
			{
				ConstructPart.Chassis => Mix.Substring(offset, LegacyPart(part) ? OldChassisUnits : FrameUnits),
				ConstructPart.Core => coreMix ?? Mix.Substring(offset + StoredChassisSize, CoreUnits),
				_ => Mix.Substring(offset + StoredChassisSize + CoreUnits, JointUnits)
			};
		}

		internal static int Units(ConstructPart part, int frameUnits = ChassisUnits) => part == ConstructPart.Chassis ? frameUnits : part == ConstructPart.Core ? CoreUnits : JointUnits;

		internal int Count(int material) => Count(Legacy ? Mix : Part(ConstructPart.Chassis), material);
		private static int Count(string fitted, int material)
		{
			int count = 0;
			foreach (char c in fitted) if (c == ConstructMaterial.Code(material)) count++;
			return count;
		}

		internal static bool ValidPart(ConstructPart part, string fitted, int frameUnits = ChassisUnits) => fitted != null && fitted.Length <= Units(part, frameUnits)
			&& ValidMaterials(fitted, ConstructMaterial.All.Length)
			&& (part == ConstructPart.Joints || AllFit(part, fitted));

		private static bool AllFit(ConstructPart part, string materials)
		{
			foreach (char value in materials) if (!ConstructMaterial.CanFit(part, ConstructMaterial.Index(value))) return false;
			return true;
		}

		internal static bool ValidPlating(string plates)
		{
			if (!ValidMaterials(plates, ConstructMaterial.All.Length)) return false;
			foreach (char c in plates) if (!ConstructMaterial.All[ConstructMaterial.Index(c)].Plate) return false;
			return true;
		}

		internal static bool OnlyGroup(string materials, ConstructMaterialGroup group)
		{
			if (!ValidMaterials(materials, ConstructMaterial.All.Length)) return false;
			foreach (char value in materials) if (ConstructMaterial.All[ConstructMaterial.Index(value)].Group != group) return false;
			return true;
		}

		internal static bool TryCompletePart(ConstructPart part, string fitted, string additions, out string complete, int frameUnits = ChassisUnits)
		{
			complete = null;
			if (!ValidPart(part, fitted, frameUnits) || additions == null || fitted.Length + additions.Length != Units(part, frameUnits)) return false;
			foreach (char code in additions)
			{
				int index = ConstructMaterial.Index(code);
				if (!ConstructMaterial.CanFit(part, index) || ConstructMaterial.Code(index) != code) return false;
			}
			complete = fitted + additions;
			return true;
		}

		internal static bool TryAssemble(string chassis, string core, string joints, out ConstructMaterials materials, int coreRecipeVersion = 2,
			string plating = "", bool resinJoints = false, int preservedLegacyParts = 0, ConstructChassis shape = null, int frameUnits = ChassisUnits, string jointExtras = null)
		{
			materials = default;
			if (jointExtras != null && (!resinJoints || !ValidJointExtras(jointExtras))) return false;
			if (coreRecipeVersion == AnimationCoreMaterials.RecipeVersion) core = AnimationCoreMaterials.Migrate(core);
			bool variableCore = coreRecipeVersion == AnimationCoreMaterials.RecipeVersion && (CoreFabrication.Expanded(core) || AnimationCoreMaterials.Migrated(core));
			shape ??= ConstructChassis.Greydwarf;
			bool legacyFrameRecipe = shape.Id == WoodGreydwarf.Chassis && frameUnits == ChassisUnits;
			bool oldChassis = (preservedLegacyParts & 1) != 0;
			bool oldCore = (preservedLegacyParts & 2) != 0;
			bool oldJoints = (preservedLegacyParts & 4) != 0;
			if ((uint)preservedLegacyParts > 15 || !legacyFrameRecipe && frameUnits != shape.Materials
				|| !shape.AcceptsFrame(chassis) || oldChassis && !legacyFrameRecipe || chassis?.Length != (oldChassis ? OldChassisUnits : frameUnits)
				|| (core?.Length != CoreUnits && !(coreRecipeVersion == AnimationCoreMaterials.RecipeVersion && variableCore)) || joints?.Length != JointUnits
				|| (uint)coreRecipeVersion > AnimationCoreMaterials.RecipeVersion || !ValidPart(ConstructPart.Chassis, chassis, frameUnits)
				|| !(coreRecipeVersion == AnimationCoreMaterials.RecipeVersion ? AnimationCoreMaterials.Valid(core) : ValidPart(ConstructPart.Core, core))
				|| !ValidPart(ConstructPart.Joints, joints) || resinJoints && !OnlyGroup(joints, ConstructMaterialGroup.Hide)
				|| oldChassis && (plating.Length != 0 || !ValidMaterials(chassis, ConstructMaterial.StructuralCount))
				|| oldCore && (coreRecipeVersion > 1 || !ValidMaterials(core, ConstructMaterial.StructuralCount))
				|| oldJoints && (resinJoints || !ValidMaterials(joints, ConstructMaterial.StructuralCount))
				|| plating.Length != 0 && (plating.Length != shape.Plates || !ValidPlating(plating))) return false;
			var suffix = resinJoints || plating.Length > 0 ? "|" + plating + "|" + (resinJoints ? "1" : "0") : "";
			if (preservedLegacyParts != 0) suffix += "~" + ConstructMaterial.Code(preservedLegacyParts);
			string header = legacyFrameRecipe ? $"{coreRecipeVersion}:" : FormattableString.Invariant($"{coreRecipeVersion}/{shape.Id}:");
			materials = new ConstructMaterials(header + chassis.PadRight(frameUnits, '0') + (variableCore ? "0000" : core) + joints + suffix,
				true, preservedLegacyParts, shape, frameUnits, header.Length, jointExtras: jointExtras, coreMix: variableCore ? core : null);
			return true;
		}

		internal static bool TryDecode(string code, out ConstructMaterials materials)
		{
			int mask = 0, ranks = 0;
			if (code != null && code.Length >= 8 && code.Substring(code.Length - 8, 2) == "!r")
			{
				if (!int.TryParse(code.Substring(code.Length - 6), System.Globalization.NumberStyles.AllowHexSpecifier,
					System.Globalization.CultureInfo.InvariantCulture, out ranks) || (ranks & 255) > 100 || ((ranks >> 8) & 255) > 100 || (ranks >> 16) > 100)
				{ materials = default; return false; }
				code = code.Substring(0, code.Length - 8);
			}
			else if (code != null && code.Length >= 2 && code[code.Length - 2] == '!')
			{
				mask = code[code.Length - 1] - '0';
				if (mask < 1 || mask > 7) { materials = default; return false; }
				code = code.Substring(0, code.Length - 2);
			}
			if (!TryDecodeMix(code, out materials)) return false;
			if (mask != 0) materials = materials.WithQuality(mask);
			if (ranks != 0) materials = materials.WithRank(ConstructPart.Chassis, ranks & 255)
				.WithRank(ConstructPart.Core, (ranks >> 8) & 255).WithRank(ConstructPart.Joints, ranks >> 16);
			return true;
		}
		internal static bool ValidJointExtras(string extras) => extras != null && extras.Length >= JointResin && extras.Length <= JointResin + JointMaterials.ReinforcementUnits
			&& JointMaterials.Valid(extras.Substring(0,JointResin), JointMaterials.Bindings, JointResin, JointResin)
			&& JointMaterials.Valid(extras.Substring(JointResin), JointMaterials.Reinforcements, 0, JointMaterials.ReinforcementUnits);

		private static bool TryDecodeMix(string code, out ConstructMaterials materials)
		{
			materials = default;
			if (code?.Length == OldChassisUnits + CoreUnits + JointUnits && ValidMaterials(code, ConstructMaterial.StructuralCount))
			{
				materials = new ConstructMaterials(code, false);
				return true;
			}
			if (code == null || code.Length < 2) return false;
			ConstructChassis shape = ConstructChassis.Greydwarf;
			int offset = 2, frameUnits = ChassisUnits;
			if (code[1] != ':')
			{
				int end = code.IndexOf(':', 2);
				if (code[1] != '/' || end < 3 || end > 4 || code[2] == '0'
					|| !int.TryParse(code.Substring(2,end-2), System.Globalization.NumberStyles.None,
						System.Globalization.CultureInfo.InvariantCulture, out int id) || (shape = ConstructChassis.Find(id)) == null) return false;
				offset = end + 1;
				frameUnits = shape.Materials;
			}
			int size = offset + frameUnits + CoreUnits + JointUnits;
			string jointExtras = null;
			int marker = code.IndexOf('#');
			if (marker >= 0)
			{
				jointExtras = code.Substring(marker + 1);
				code = code.Substring(0, marker);
			}
			string coreMix = null;
			int coreMarker = code.IndexOf('@');
			if (coreMarker >= 0)
			{
				coreMix = code.Substring(coreMarker + 1);
				code = code.Substring(0, coreMarker);
				if (!(CoreFabrication.Expanded(coreMix) || AnimationCoreMaterials.Migrated(coreMix)) || !AnimationCoreMaterials.Valid(coreMix) || code.Length < size || code.Substring(offset + frameUnits, CoreUnits) != "0000") return false;
			}
			if (code.Length < size) return false;
			int legacy = 0;
			if (code.Length >= size + 2 && code[code.Length - 2] == '~')
			{
				legacy = ConstructMaterial.Index(code[code.Length - 1]);
				if (legacy < 1 || legacy > 15 || ConstructMaterial.Code(legacy) != code[code.Length - 1]) return false;
				code = code.Substring(0, code.Length - 2);
			}
			string plating = "";
			bool resin = false;
			if (code.Length != size)
			{
				if (code.Length != size + 3 && code.Length != size + 3 + shape.Plates || code[size] != '|'
					|| code[code.Length - 2] != '|' || code[code.Length - 1] is not ('0' or '1')) return false;
				plating = code.Substring(size + 1, code.Length - size - 3);
				resin = code[code.Length - 1] == '1';
			}
			return TryAssemble(code.Substring(offset, (legacy & 1) != 0 ? OldChassisUnits : frameUnits), coreMix ?? code.Substring(offset + frameUnits, CoreUnits),
				code.Substring(offset + frameUnits + CoreUnits, JointUnits), out materials, code[0] - '0', plating, resin, legacy, shape, frameUnits, jointExtras);
		}

		private static bool ValidMaterials(string code, int maximum)
		{
			foreach (char c in code)
			{
				int index = ConstructMaterial.Index(c);
				if ((uint)index >= maximum || c != ConstructMaterial.Code(index)) return false;
			}
			return true;
		}

		internal static IEnumerable<(string Prefab, int Count)> MaterialCosts(string fitted)
		{
			for (int i = 0; i < ConstructMaterial.All.Length; i++)
			{
				int count = Count(fitted, i);
				if (count > 0) yield return (ConstructMaterial.All[i].Prefab, count);
			}
		}

		internal static int RepairUnits(int original, float condition) =>
			(int)Math.Ceiling(original * (100f - Math.Max(0f, Math.Min(100f, condition))) / 100f);

		internal static Dictionary<string, int> Salvage(Dictionary<string, int> costs, float condition)
		{
			float fraction = 0.08f + 0.42f * Math.Max(0f, Math.Min(1f, condition / 100f));
			int total = 0, recovered = 0;
			var result = new Dictionary<string, int>();
			var residual = new List<(string Prefab, float Fraction)>();
			foreach (var cost in costs)
			{
				total += cost.Value;
				float expected = cost.Value * fraction;
				int whole = (int)expected;
				if (whole > 0) result.Add(cost.Key, whole);
				recovered += whole;
				residual.Add((cost.Key, expected - whole));
			}
			residual.Sort((a, b) => b.Fraction != a.Fraction ? b.Fraction.CompareTo(a.Fraction) : string.CompareOrdinal(a.Prefab, b.Prefab));
			int extra = (int)Math.Floor(total * fraction) - recovered;
			for (int index = 0; index < extra; index++)
			{
				string prefab = residual[index].Prefab;
				result[prefab] = result.TryGetValue(prefab, out int count) ? count + 1 : 1;
			}
			return result;
		}

		internal static (float Health, float Damage) CreatorBonuses(float level)
		{
			float initial = Math.Max(0f, Math.Min(100f, level)) / 100f;
			float advanced = Math.Max(0f, Math.Min(400f, level - 100f)) / 400f;
			return (0.30f * initial + 0.70f * advanced, 0.10f * initial + 0.20f * advanced);
		}

		internal string MixText
		{
			get
			{
				var text = new StringBuilder();
				string fitted = Legacy ? Mix : Part(ConstructPart.Chassis);
				for (int i = 0; i < ConstructMaterial.All.Length; i++)
				{
					int count = Count(fitted, i);
					if (count == 0) continue;
					if (text.Length > 0) text.Append(" · ");
					text.Append($"{count / (float)fitted.Length:0.#%} {ConstructMaterial.All[i].Name}");
				}
				return text.ToString();
			}
		}
	}
}
