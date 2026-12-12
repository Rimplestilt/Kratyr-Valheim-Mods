using System;
using System.Collections.Generic;
using System.Linq;

namespace Kratyr.Companions
{
	internal enum JointStat { Move, Attack, Wear, HP, Reduction, Durability, Physical, StaggerResist, Knockback, Pierce, Fire, Swim, Dodge, Crit, Stagger, Spirit }

	internal sealed class JointMaterial
	{
		internal readonly string Prefab, Name;
		internal readonly (JointStat Stat, int Percent)[] Effects;
		internal JointMaterial(string prefab, string name, params (JointStat, int)[] effects)
		{
			Prefab = prefab;
			Name = name;
			Effects = effects;
		}
	}

	internal static class JointMaterials
	{
		// Array indices are saved recipe IDs. Append new bindings and reinforcements.
		internal const string DefaultBindings = "00000";
		internal const int ReinforcementUnits = 3;
		internal static readonly string[] Labels = { "movement speed", "attack speed", "Joint wear", "maximum HP", "damage reduction", "maximum Joint durability", "physical damage", "stagger resistance", "knockback resistance", "pierce resistance", "fire resistance", "swim speed (swimming Forms)", "dodge chance", "critical damage", "outgoing stagger", "bonus spirit damage" };

		internal static readonly JointMaterial[] Bindings =
		{
			new("Resin", "Resin"),
			new("BoneFragments", "Bone Fragments", (JointStat.Move, -5), (JointStat.Wear, -10)),
			new("Entrails", "Entrails", (JointStat.Move, 8), (JointStat.Attack, 5), (JointStat.Wear, 10)),
			new("Guck", "Guck", (JointStat.Move, -5), (JointStat.Attack, -5), (JointStat.Wear, -25)),
			new("Root", "Root", (JointStat.Move, 5), (JointStat.Attack, 5), (JointStat.Wear, -10)),
			new("WolfHairBundle", "Fenris Hair", (JointStat.Move, 15), (JointStat.Attack, 10), (JointStat.Wear, 5)),
			new("LinenThread", "Linen Thread", (JointStat.Move, 10), (JointStat.Attack, 15), (JointStat.Wear, -10)),
			new("Tar", "Tar", (JointStat.Move, -10), (JointStat.Attack, -5), (JointStat.Wear, -35)),
			new("Sap", "Sap", (JointStat.Move, 10), (JointStat.Attack, 10), (JointStat.Wear, -25)),
			new("MorgenSinew", "Morgen Sinew", (JointStat.Move, 15), (JointStat.Attack, 20), (JointStat.Wear, -15)),
			new("Leatherstraps", "Leather Straps", (JointStat.Attack, 10), (JointStat.Wear, -45)),
			new("MooseSinew", "Moose Sinew", (JointStat.Move, 20), (JointStat.Attack, 15), (JointStat.Wear, -25)),
			new("NornThread", "Nornathread", (JointStat.Move, 25), (JointStat.Attack, 25), (JointStat.Wear, -20)),
		};

		internal static readonly JointMaterial[] Hides =
		{
			new("LeatherScraps", "Leather Scraps"),
			new("DeerHide", "Deer Hide", (JointStat.HP, 5), (JointStat.Move, 3), (JointStat.Reduction, 1), (JointStat.Wear, -5)),
			new("FoxPelt_TW", "Fox Pelt", (JointStat.Move, 8), (JointStat.Wear, -5), (JointStat.Dodge, 3)),
			new("TrollHide", "Troll Hide", (JointStat.HP, 10), (JointStat.Move, -3), (JointStat.Reduction, 3), (JointStat.Wear, -15), (JointStat.StaggerResist, 10)),
			new("BjornHide", "Bear Hide", (JointStat.HP, 15), (JointStat.Move, -5), (JointStat.Reduction, 4), (JointStat.Wear, -15), (JointStat.StaggerResist, 15)),
			new("WolfPelt", "Wolf Pelt", (JointStat.HP, 8), (JointStat.Move, 8), (JointStat.Reduction, 2), (JointStat.Wear, -10), (JointStat.Crit, 5)),
			new("LoxPelt", "Lox Pelt", (JointStat.HP, 20), (JointStat.Move, -8), (JointStat.Reduction, 5), (JointStat.Wear, -25), (JointStat.Knockback, 20)),
			new("ScaleHide", "Scale Hide", (JointStat.HP, 15), (JointStat.Move, 3), (JointStat.Reduction, 6), (JointStat.Wear, -20), (JointStat.Pierce, 10)),
			new("AskHide", "Asksvin Hide", (JointStat.HP, 20), (JointStat.Move, 5), (JointStat.Reduction, 7), (JointStat.Wear, -25), (JointStat.Fire, 15)),
			new("SealHide", "Seal Pelt", (JointStat.HP, 10), (JointStat.Move, 10), (JointStat.Reduction, 3), (JointStat.Wear, -20), (JointStat.Swim, 30)),
			new("MooseHide", "Moose Hide", (JointStat.HP, 30), (JointStat.Move, -5), (JointStat.Reduction, 8), (JointStat.Wear, -40), (JointStat.Knockback, 25)),
			new("ElakingHairBundle", "Elaking Hair Bundle", (JointStat.HP, 15), (JointStat.Move, 15), (JointStat.Reduction, 4), (JointStat.Wear, -25), (JointStat.Attack, 10)),
		};

		internal static readonly JointMaterial[] Reinforcements =
		{
			new("BoneFragments", "Bone Fragments", (JointStat.Durability, 15), (JointStat.Physical, 5), (JointStat.StaggerResist, 5)),
			new("Flint", "Flint", (JointStat.Durability, 20), (JointStat.Physical, 8)),
			new("HardAntler", "Hard Antler", (JointStat.Durability, 25), (JointStat.Move, 5), (JointStat.Physical, 5), (JointStat.Stagger, 10)),
			new("BronzeNails", "Bronze Nails", (JointStat.Durability, 35), (JointStat.Move, -3), (JointStat.Physical, 8), (JointStat.Knockback, 10)),
			new("IronNails", "Iron Nails", (JointStat.Durability, 60), (JointStat.Move, -5), (JointStat.Attack, -3), (JointStat.Physical, 15), (JointStat.Knockback, 20)),
			new("Chain", "Chain", (JointStat.Durability, 75), (JointStat.Move, -8), (JointStat.Attack, -5), (JointStat.Physical, 20), (JointStat.Knockback, 35)),
			new("Obsidian", "Obsidian", (JointStat.Durability, 30), (JointStat.Attack, 5), (JointStat.Physical, 20), (JointStat.Crit, 15)),
			new("Chitin", "Chitin", (JointStat.Durability, 40), (JointStat.Move, 5), (JointStat.Attack, 3), (JointStat.Physical, 5), (JointStat.Reduction, 5)),
			new("Silver", "Silver", (JointStat.Durability, 50), (JointStat.Attack, 5), (JointStat.Physical, 10), (JointStat.Spirit, 10)),
			new("BlackMetal", "Black Metal", (JointStat.Durability, 90), (JointStat.Move, -8), (JointStat.Attack, -5), (JointStat.Physical, 25), (JointStat.Stagger, 25)),
			new("Carapace", "Carapace", (JointStat.Durability, 65), (JointStat.Move, 3), (JointStat.Physical, 15), (JointStat.Reduction, 8)),
			new("MechanicalSpring", "Mechanical Spring", (JointStat.Durability, 40), (JointStat.Move, 15), (JointStat.Attack, 20), (JointStat.Dodge, 5)),
			new("CharredCogwheel", "Charred Cogwheel", (JointStat.Durability, 80), (JointStat.Move, -5), (JointStat.Attack, 10), (JointStat.Physical, 25), (JointStat.Stagger, 20)),
			new("FlametalNew", "Flametal", (JointStat.Durability, 120), (JointStat.Move, -10), (JointStat.Attack, -5), (JointStat.Physical, 35), (JointStat.StaggerResist, 40)),
			new("Gold", "Bloodgold", (JointStat.Durability, 100), (JointStat.Attack, 10), (JointStat.Physical, 30), (JointStat.Crit, 20)),
		};

		internal static bool Valid(string mix, JointMaterial[] options, int min, int max)
			=> mix != null && mix.Length >= min && mix.Length <= max && mix.All(c =>
			{
				int i = ConstructMaterial.Index(c);
				return (uint)i < options.Length && ConstructMaterial.Code(i) == c;
			});

		internal static JointMaterial Hide(char code)
		{
			int index = ConstructMaterial.Index(code);
			return (uint)index < ConstructMaterial.All.Length ? Array.Find(Hides, h => h.Prefab == ConstructMaterial.All[index].Prefab) : null;
		}

		internal static IEnumerable<string> Extras(string bindings, string reinforcement)
		{
			foreach (char c in bindings) yield return Bindings[ConstructMaterial.Index(c)].Prefab;
			foreach (char c in reinforcement) yield return Reinforcements[ConstructMaterial.Index(c)].Prefab;
		}

		internal static float[] Calculate(string hides, string bindings, string reinforcement)
		{
			var stats = new float[Labels.Length];
			void Add(JointMaterial material, int capacity)
			{
				if (material == null) return;
				foreach (var effect in material.Effects) stats[(int)effect.Stat] += effect.Percent / (100f * capacity);
			}
			foreach (char c in hides) Add(Hide(c), ConstructMaterials.JointUnits);
			foreach (char c in bindings) Add(Bindings[ConstructMaterial.Index(c)], ConstructMaterials.JointResin);
			foreach (char c in reinforcement) Add(Reinforcements[ConstructMaterial.Index(c)], ReinforcementUnits);
			return stats;
		}

		internal static string Format(float[] stats) => string.Join(" · ", stats.Select((value, i) =>
			Math.Abs(value) < .000001f ? null : GolemStatText.Percent(Labels[i], value, i == (int)JointStat.Wear)).Where(value => value != null));
		internal static string Preview(string hides, string bindings, string reinforcement)
		{
			string text = Format(Calculate(hides, bindings, reinforcement));
			return text.Length == 0 ? "Standard Joint properties" : text;
		}
		internal static string Summary(string bindings, string reinforcement)
		{
			string Group(string mix, JointMaterial[] options) => string.Join(", ", mix.GroupBy(c => c).Select(g =>
				$"{g.Count()} {options[ConstructMaterial.Index(g.Key)].Name}"));
			return Group(bindings, Bindings) + (reinforcement.Length == 0 ? "" : " · " + Group(reinforcement, Reinforcements));
		}

		internal static string Hint(JointMaterial material, int capacity) => material.Effects.Length == 0 ? "Standard material" :
			string.Join(" · ", material.Effects.Select(e => GolemStatText.Percent(Labels[(int)e.Stat], e.Percent / (100f * capacity), e.Stat == JointStat.Wear) + " per unit"));
	}
}
