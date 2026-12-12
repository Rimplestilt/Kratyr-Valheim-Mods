using System;
using System.Collections.Generic;
using System.Linq;

namespace Kratyr.Companions
{
	internal static class AnimationCoreMaterials
	{
		internal const int RecipeVersion = 3, ProtectionUnits = 3;
		internal static readonly (string Prefab, string Name, float Health, float Damage, float Durability)[] Sources =
		{
			("GreydwarfEye", "Greydwarf Eye", 0.50f, 1.00f, 1.10f),
			("SurtlingCore", "Surtling Core", 1.00f, 1.00f, 1.00f),
			("BlackCore", "Black Core", 1.40f, 1.30f, 1.00f),
			("ShieldCore", "Shield Core", 1.70f, 1.40f, 1.15f),
			("MoltenCore", "Molten Core", 2.00f, 1.75f, 1.00f),
			("FrostCore", "Frostcore", 2.40f, 2.00f, 1.10f)
		};
		internal static readonly (string Prefab, int Count)[] Supplies = { ("AncientSeed", 1), ("Resin", 5) };

		private static bool OldCode(string code) => code?.Length == 1 + ProtectionUnits
			&& (uint)(code[0] - '0') < Sources.Length && ConstructMaterials.OnlyGroup(code.Substring(1), ConstructMaterialGroup.Metal);

		// Legacy recipes paid for one seed and five resin in addition to the Heart and three plates.
		// The L tag retains that bill and its original balance, even after packing the part into a new kit.
		private static readonly CoreCategory LegacyHearts = CoreFabrication.Categories[0], LegacyPlates = CoreFabrication.Categories[2];
		internal static string Migrate(string code)
		{
			if (!OldCode(code)) return code;
			int heart = Array.FindIndex(LegacyHearts.Options, m => m.Prefab == Sources[code[0]-'0'].Prefab);
			string plates = "";
			foreach (char c in code.Substring(1))
			{
				int index = Array.FindIndex(LegacyPlates.Options, m => m.Prefab == ConstructMaterial.All[ConstructMaterial.Index(c)].Prefab);
				if (index < 0) return code;
				plates += ConstructMaterial.Code(index);
			}
			return "L" + ConstructMaterial.Code(heart) + ".." + plates + ".";
		}

		internal static bool Migrated(string code) => code?.StartsWith("L", StringComparison.Ordinal) == true && code.Length > 4;
		private static string Original(string code)
		{
			if (!Migrated(code)) return code;
			var parts = code.Substring(1).Split('.');
			if (parts.Length != 4 || parts[0].Length != 1 || parts[1] != "" || parts[3] != ""
				|| !LegacyHearts.Valid(parts[0]) || !LegacyPlates.Valid(parts[2])) return null;
			string prefab = LegacyHearts.Options[ConstructMaterial.Index(parts[0][0])].Prefab;
			int source = Array.FindIndex(Sources, m => m.Prefab == prefab);
			if (source < 0) return null;
			string old = source.ToString();
			foreach (char c in parts[2])
			{
				string metal = LegacyPlates.Options[ConstructMaterial.Index(c)].Prefab;
				int index = Array.FindIndex(ConstructMaterial.All, m => m.Group == ConstructMaterialGroup.Metal && m.Prefab == metal);
				if (index < 0) return null;
				old += ConstructMaterial.Code(index);
			}
			return old;
		}

		internal static bool Valid(string code) => CoreFabrication.Expanded(code) ? CoreFabrication.Valid(code) : OldCode(Original(code));
		internal static string LegacySummary(string code)
		{
			string old = Original(code);
			return Sources[old[0]-'0'].Name + " · 1 Ancient Seed · 5 Resin · " + string.Join(", ", ConstructMaterials.MaterialCosts(old.Substring(1))
				.Select(c => $"{c.Count} {ConstructMaterial.All.First(m => m.Prefab == c.Prefab).Name}"));
		}

		internal static IEnumerable<(string Prefab, int Count)> Costs(string code)
		{
			if (CoreFabrication.Expanded(code))
			{
				foreach (var item in CoreFabrication.Ingredients(code)) yield return (item.Material.Prefab, 1);
				yield break;
			}
			code = Original(code);
			yield return (Sources[code[0] - '0'].Prefab, 1);
			foreach (var supply in Supplies) yield return supply;
			foreach (var metal in ConstructMaterials.MaterialCosts(code.Substring(1))) yield return metal;
		}

		internal static (float Health, float Damage, float Durability, float Mass, float AttackSpeed) Stats(string code)
		{
			code = Original(code);
			var source = Sources[code[0] - '0'];
			float durability = 0f, mass = 0f, attackSpeed = 0f;
			for (int i = 1; i < code.Length; i++)
			{
				var protection = Protection(ConstructMaterial.All[ConstructMaterial.Index(code[i])].Prefab);
				durability += protection.Durability;
				mass += protection.Mass;
				attackSpeed += protection.AttackSpeed;
			}
			return (source.Health, source.Damage, source.Durability * (1f + durability / ProtectionUnits),
				1f + mass / ProtectionUnits, 1f + attackSpeed / ProtectionUnits);
		}

		internal static (float Durability, float Mass, float AttackSpeed) Protection(string prefab) => prefab switch
		{
			"Tin" => (0.10f, 0.005f, 0f),
			"Copper" => (0.25f, 0.010f, 0f),
			"Bronze" => (0.40f, 0.010f, 0f),
			"Iron" => (0.60f, 0.010f, 0f),
			"Silver" => (0.80f, 0.020f, 0.03f),
			"BlackMetal" => (1.00f, 0.017f, 0f),
			"FlametalNew" => (1.20f, 0.018f, 0f),
			"Gold" => (1.40f, 0.019f, 0f),
			_ => (0.10f, 0.005f, 0f)
		};
	}
}
