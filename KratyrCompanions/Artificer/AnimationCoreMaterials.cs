using System.Collections.Generic;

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

		internal static bool Valid(string code) => code?.Length == 1 + ProtectionUnits
			&& (uint)(code[0] - '0') < Sources.Length && ConstructMaterials.OnlyGroup(code.Substring(1), ConstructMaterialGroup.Metal);
		internal static string SourceName(string code) => Sources[code[0] - '0'].Name;

		internal static IEnumerable<(string Prefab, int Count)> Costs(string code)
		{
			yield return (Sources[code[0] - '0'].Prefab, 1);
			foreach (var supply in Supplies) yield return supply;
			foreach (var metal in ConstructMaterials.MaterialCosts(code.Substring(1))) yield return metal;
		}

		internal static (float Health, float Damage, float Durability, float Mass, float AttackSpeed) Stats(string code)
		{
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
