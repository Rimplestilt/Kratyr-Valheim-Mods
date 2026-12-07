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
		internal readonly float Armor;

		private ConstructMaterial(string name, string prefab, float health, float damage, float speed, float weight, uint tint,
			float attackSpeed = 1f, ConstructMaterialGroup group = ConstructMaterialGroup.Raw, float armor = 0f)
		{
			Name = name; Prefab = prefab; Health = health; Damage = damage; Speed = speed; Weight = weight; Tint = tint; AttackSpeed = attackSpeed;
			Group = group; Armor = armor;
		}

		internal const int StructuralCount = 8;
		internal static readonly ConstructMaterial[] All =
		{
			new ConstructMaterial("Wood", "Wood", 1f, 1f, 1f, 0.50f, 0xe0ab70),
			new ConstructMaterial("Core Wood", "RoundLog", 1.15f, 1.05f, 0.98f, 0.80f, 0xc2733f),
			new ConstructMaterial("Stone", "Stone", 1.50f, 1.12f, 0.85f, 1.55f, 0xabbccc),
			new ConstructMaterial("Obsidian", "Obsidian", 1.58f, 1.65f, 0.91f, 1.35f, 0x565173),
			new ConstructMaterial("Copper", "Copper", 1.70f, 1.22f, 0.80f, 1.75f, 0xf69a62, group: ConstructMaterialGroup.Metal, armor: 0.10f),
			new ConstructMaterial("Bronze", "Bronze", 1.90f, 1.36f, 0.77f, 1.95f, 0xd9a355, group: ConstructMaterialGroup.Metal, armor: 0.14f),
			new ConstructMaterial("Iron", "Iron", 2.15f, 1.52f, 0.73f, 2.25f, 0x8492a0, group: ConstructMaterialGroup.Metal, armor: 0.18f),
			new ConstructMaterial("Silver", "Silver", 1.82f, 1.42f, 0.84f, 1.80f, 0xe8f0f9, group: ConstructMaterialGroup.Metal, armor: 0.14f),
			new ConstructMaterial("Resin", "Resin", 1f, 1f, 1f, 1f, 0, 1.02f, ConstructMaterialGroup.Resin),
			new ConstructMaterial("Deer Hide", "DeerHide", 1f, 1f, 1.05f, 1f, 0, 1.05f, ConstructMaterialGroup.Hide),
			new ConstructMaterial("Leather Scraps", "LeatherScraps", 1f, 1f, 1.02f, 1f, 0, 1.04f, ConstructMaterialGroup.Hide),
			new ConstructMaterial("Wolf Pelt", "WolfPelt", 1.02f, 1f, 1.08f, 1f, 0, 1.08f, ConstructMaterialGroup.Hide),
			new ConstructMaterial("Lox Pelt", "LoxPelt", 1.04f, 1f, 1.03f, 1f, 0, 1.12f, ConstructMaterialGroup.Hide),
			new ConstructMaterial("Fine Wood", "FineWood", 1.12f, 1.08f, 1.04f, 0.60f, 0xffebbd),
			new ConstructMaterial("Ancient Bark", "ElderBark", 1.25f, 1.14f, 0.94f, 0.80f, 0x78563d),
			new ConstructMaterial("Yggdrasil Wood", "YggdrasilWood", 1.35f, 1.35f, 1.01f, 0.80f, 0x9b9d69),
			new ConstructMaterial("Ashwood", "Blackwood", 1.45f, 1.46f, 0.97f, 0.80f, 0x523934),
			new ConstructMaterial("Flint", "Flint", 1.35f, 1.27f, 0.92f, 1.28f, 0xcdcbb7),
			new ConstructMaterial("Black Marble", "BlackMarble", 1.69f, 1.46f, 0.81f, 1.83f, 0x48434a),
			new ConstructMaterial("Grausten", "Grausten", 1.76f, 1.27f, 0.82f, 1.82f, 0xb9a49c),
			new ConstructMaterial("Tin", "Tin", 1.55f, 1.13f, 0.85f, 1.58f, 0xc6d2dc, group: ConstructMaterialGroup.Metal, armor: 0.08f),
			new ConstructMaterial("Black Metal", "BlackMetal", 2.25f, 1.70f, 0.75f, 2.15f, 0x49534b, group: ConstructMaterialGroup.Metal, armor: 0.21f),
			new ConstructMaterial("Flametal", "FlametalNew", 2.35f, 1.83f, 0.77f, 2.12f, 0xbd614d, group: ConstructMaterialGroup.Metal, armor: 0.24f),
			new ConstructMaterial("Troll Hide", "TrollHide", 1.10f, 1f, 1.03f, 1.05f, 0, 1.04f, ConstructMaterialGroup.Hide, 0.06f),
			new ConstructMaterial("Scale Hide", "ScaleHide", 1.06f, 1f, 1.04f, 1f, 0, 1.08f, ConstructMaterialGroup.Hide, 0.03f),
			new ConstructMaterial("Bear Hide", "BearHide", 1.08f, 1f, 1.01f, 1.05f, 0, 1.06f, ConstructMaterialGroup.Hide, 0.05f),
			new ConstructMaterial("Asksvin Hide", "AskHide", 1.08f, 1f, 1.05f, 1f, 0, 1.10f, ConstructMaterialGroup.Hide, 0.04f),
			new ConstructMaterial("Timberwood", "Frostwood", 1.55f, 1.50f, 0.99f, 0.80f, 0xc8d9e0),
			new ConstructMaterial("Bloodgold", "Gold", 2.48f, 1.95f, 0.79f, 2.18f, 0xcbad67, group: ConstructMaterialGroup.Metal, armor: 0.26f),
			new ConstructMaterial("Moose Hide", "MooseHide", 1.12f, 1f, 1.07f, 1f, 0, 1.10f, ConstructMaterialGroup.Hide, 0.05f),
			new ConstructMaterial("Seal Pelt", "SealHide", 1.05f, 1f, 1.10f, 1f, 0, 1.12f, ConstructMaterialGroup.Hide, 0.02f),
			new ConstructMaterial("Crystal", "Crystal", 1.48f, 1.56f, 0.93f, 1.41f, 0xc0d6de),
			new ConstructMaterial("Fox Pelt", "FoxPelt_TW", 1f, 1f, 1.05f, 1f, 0, 1.05f, ConstructMaterialGroup.Hide)
		};

		internal static int Index(char code) => code <= '9' ? code - '0' : code - 'A' + 10;
		internal static char Code(int index) => (char)(index < 10 ? '0' + index : 'A' + index - 10);
		internal static bool CanFit(ConstructPart part, int index) => (uint)index < All.Length
			&& (part == ConstructPart.Joints ? All[index].Group is ConstructMaterialGroup.Hide or ConstructMaterialGroup.Resin
				: All[index].Group is ConstructMaterialGroup.Raw or ConstructMaterialGroup.Metal);
	}

	internal readonly struct ConstructMaterials
	{
		internal const string SavedKey = "KC_Construct.Materials";
		internal const int ChassisUnits = 20, CoreUnits = 4, JointUnits = 4, PlatingUnits = 5, JointResin = 5;
		private const int OldChassisUnits = 8;
		private const string Default = "0000000000000000";
		private readonly string code;
		private readonly bool current;
		private readonly int legacyParts, frameUnits, headerLength;
		private readonly ConstructChassis chassis;
		private ConstructMaterials(string code, bool current, int legacyParts = 0, ConstructChassis chassis = null, int frameUnits = ChassisUnits, int headerLength = 2)
		{
			this.code = code; this.current = current; this.legacyParts = legacyParts; this.chassis = chassis;
			this.frameUnits = frameUnits; this.headerLength = headerLength;
		}
		internal string Code => code ?? Default;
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

		private float ChassisHealth => LegacyPart(ConstructPart.Chassis) ? LegacyFactor(ConstructPart.Chassis)
			: Average(Part(ConstructPart.Chassis), FrameUnits, Stat.Health);
		private float ChassisDamage => LegacyPart(ConstructPart.Chassis) ? 1f : Average(Part(ConstructPart.Chassis), FrameUnits, Stat.Damage);
		private float ChassisMovement => LegacyPart(ConstructPart.Chassis) ? 1f
			: Average(Part(ConstructPart.Chassis), FrameUnits, Stat.Speed) * PlatingSpeed(Plating);
		private float ChassisMass => Average(Part(ConstructPart.Chassis), LegacyPart(ConstructPart.Chassis) ? OldChassisUnits : FrameUnits,
			Stat.Weight) * PlatingMass(Plating);
		private float JointHealth => ResinJoints ? Average(Part(ConstructPart.Joints), JointUnits, Stat.Health) : 1f;
		private float JointMovement => LegacyPart(ConstructPart.Joints) ? LegacyFactor(ConstructPart.Joints)
			: Average(Part(ConstructPart.Joints), JointUnits, Stat.JointSpeed);
		private float JointAttackSpeed => LegacyPart(ConstructPart.Joints) ? 1f : Average(Part(ConstructPart.Joints), JointUnits, Stat.Attack);
		internal float HealthFactor => ChassisHealth * JointHealth * CoreStats.Health;
		internal float DamageFactor => ChassisDamage * CoreStats.Damage;
		internal float SpeedFactor => ChassisMovement * JointMovement;
		internal float WeightFactor => ChassisMass * CoreStats.Mass;
		internal float AttackSpeedFactor => JointAttackSpeed * CoreStats.AttackSpeed;
		internal float CoreDurability => CoreStats.Durability;
		internal float JointArmor => ResinJoints ? ArmorOf(Part(ConstructPart.Joints), JointUnits) : 0f;
		internal float PlatingArmor => ArmorOf(Plating, Chassis.Plates, ConstructMaterialGroup.Metal);
		internal float Armor => JointArmor + PlatingArmor;

		private (float Health, float Damage, float Durability, float Mass, float AttackSpeed) CoreStats =>
			CoreRecipeVersion == AnimationCoreMaterials.RecipeVersion ? AnimationCoreMaterials.Stats(Part(ConstructPart.Core))
				: (1f, LegacyPart(ConstructPart.Core) ? LegacyFactor(ConstructPart.Core) : Average(Part(ConstructPart.Core), CoreUnits, Stat.CoreDamage), 1f, 1f, 1f);

		internal IEnumerable<(string Label, float Value, bool Percent, bool LowerIsBetter)> PartStats(ConstructPart part)
		{
			switch (part)
			{
				case ConstructPart.Chassis:
					yield return ("HP", ChassisHealth, false, false);
					yield return ("Damage", ChassisDamage, false, false);
					yield return ("Movement", ChassisMovement, false, false);
					yield return ("Mass", ChassisMass, false, true);
					yield return ("Damage reduction", PlatingArmor, true, false);
					break;
				case ConstructPart.Core:
					var core = CoreStats;
					yield return ("HP", core.Health, false, false);
					yield return ("Damage", core.Damage, false, false);
					yield return ("Wear resistance", core.Durability, false, false);
					yield return ("Mass", core.Mass, false, true);
					yield return ("Attack speed", core.AttackSpeed, false, false);
					break;
				case ConstructPart.Joints:
					yield return ("HP", JointHealth, false, false);
					yield return ("Movement", JointMovement, false, false);
					yield return ("Attack speed", JointAttackSpeed, false, false);
					yield return ("Damage reduction", JointArmor, true, false);
					break;
			}
		}

		private enum Stat { Health, Damage, Speed, Weight, CoreDamage, JointSpeed, Attack }
		private static float PlatingMass(string plates) => plates.Length == 0 ? 1f : 1f + 0.13f * Average(plates, plates.Length, Stat.Weight);
		private static float PlatingSpeed(string plates) => 1f - (PlatingMass(plates) - 1f) * 0.25f;
		private static float ArmorOf(string fitted, int units, ConstructMaterialGroup group = ConstructMaterialGroup.Hide)
		{
			float armor = 0f;
			foreach (char value in fitted)
			{
				var material = ConstructMaterial.All[ConstructMaterial.Index(value)];
				if (material.Group == group) armor += material.Armor;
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
					Stat.CoreDamage => 1f + (material.Damage - 1f) * 0.30f,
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
			ConstructPart.Chassis => $"{Average(fitted, frameUnits, Stat.Health):0.##}× HP · {Average(fitted, frameUnits, Stat.Damage):0.##}× damage · "
				+ $"{Average(fitted, frameUnits, Stat.Speed) * PlatingSpeed(plating):0.##}× movement · {Average(fitted, frameUnits, Stat.Weight) * PlatingMass(plating):0.##}× mass"
				+ (plating.Length > 0 ? $" · {ArmorOf(plating, plateUnits, ConstructMaterialGroup.Metal):0.#%} damage reduction" : ""),
			ConstructPart.Core => $"{Average(fitted, CoreUnits, Stat.CoreDamage):0.##}× damage",
			_ => $"{Average(fitted, JointUnits, Stat.JointSpeed):0.##}× movement · {Average(fitted, JointUnits, Stat.Attack):0.##}× attack speed"
				+ $" · {Average(fitted, JointUnits, Stat.Health):0.##}× HP · {ArmorOf(fitted, JointUnits):0.#%} damage reduction"
		};

		internal string Part(ConstructPart part)
		{
			int offset = current ? headerLength : 0;
			return part switch
			{
				ConstructPart.Chassis => Code.Substring(offset, LegacyPart(part) ? OldChassisUnits : FrameUnits),
				ConstructPart.Core => Code.Substring(offset + StoredChassisSize, CoreUnits),
				_ => Code.Substring(offset + StoredChassisSize + CoreUnits, JointUnits)
			};
		}

		internal static int Units(ConstructPart part, int frameUnits = ChassisUnits) => part == ConstructPart.Chassis ? frameUnits : part == ConstructPart.Core ? CoreUnits : JointUnits;

		internal int Count(int material) => Count(Legacy ? Code : Part(ConstructPart.Chassis), material);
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
			string plating = "", bool resinJoints = false, int preservedLegacyParts = 0, ConstructChassis shape = null, int frameUnits = ChassisUnits)
		{
			materials = default;
			shape ??= ConstructChassis.Greydwarf;
			bool legacyFrameRecipe = shape.Id == WoodGreydwarf.Chassis && frameUnits == ChassisUnits;
			bool oldChassis = (preservedLegacyParts & 1) != 0;
			bool oldCore = (preservedLegacyParts & 2) != 0;
			bool oldJoints = (preservedLegacyParts & 4) != 0;
			if ((uint)preservedLegacyParts > 15 || !legacyFrameRecipe && frameUnits != shape.Materials
				|| oldChassis && !legacyFrameRecipe || chassis?.Length != (oldChassis ? OldChassisUnits : frameUnits)
				|| core?.Length != CoreUnits || joints?.Length != JointUnits
				|| (uint)coreRecipeVersion > AnimationCoreMaterials.RecipeVersion || !ValidPart(ConstructPart.Chassis, chassis, frameUnits)
				|| !(coreRecipeVersion == AnimationCoreMaterials.RecipeVersion ? AnimationCoreMaterials.Valid(core) : ValidPart(ConstructPart.Core, core))
				|| !ValidPart(ConstructPart.Joints, joints) || resinJoints && !OnlyGroup(joints, ConstructMaterialGroup.Hide)
				|| oldChassis && (plating.Length != 0 || !ValidMaterials(chassis, ConstructMaterial.StructuralCount))
				|| oldCore && (coreRecipeVersion > 1 || !ValidMaterials(core, ConstructMaterial.StructuralCount))
				|| oldJoints && (resinJoints || !ValidMaterials(joints, ConstructMaterial.StructuralCount))
				|| plating.Length != 0 && (plating.Length != shape.Plates || !OnlyGroup(plating, ConstructMaterialGroup.Metal))) return false;
			var suffix = resinJoints || plating.Length > 0 ? "|" + plating + "|" + (resinJoints ? "1" : "0") : "";
			if (preservedLegacyParts != 0) suffix += "~" + ConstructMaterial.Code(preservedLegacyParts);
			string header = legacyFrameRecipe ? $"{coreRecipeVersion}:" : FormattableString.Invariant($"{coreRecipeVersion}/{shape.Id}:");
			materials = new ConstructMaterials(header + chassis.PadRight(frameUnits, '0') + core + joints + suffix,
				true, preservedLegacyParts, shape, frameUnits, header.Length);
			return true;
		}

		internal static bool TryDecode(string code, out ConstructMaterials materials)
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
				if (code.Length < 4 || code[1] != '/' || code[3] != ':' || (shape = ConstructChassis.Find(code[2] - '0')) == null) return false;
				offset = 4;
				frameUnits = shape.Materials;
			}
			int size = offset + frameUnits + CoreUnits + JointUnits;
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
			return TryAssemble(code.Substring(offset, (legacy & 1) != 0 ? OldChassisUnits : frameUnits), code.Substring(offset + frameUnits, CoreUnits),
				code.Substring(offset + frameUnits + CoreUnits, JointUnits), out materials, code[0] - '0', plating, resin, legacy, shape, frameUnits);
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
				string fitted = Legacy ? Code : Part(ConstructPart.Chassis);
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
