using System;
using System.Collections.Generic;
using System.Linq;

namespace Kratyr.Companions
{
	internal enum CoreStat { Damage, Health, Durability, Wear, Regen, Fire, Lightning, Power, Cooldown, Direct, Steal, FireRes, FrostRes, Frost, PoisonRes, Spirit, CritDamage, Duration, PierceRes, StaggerRes, Armor, KnockRes, BluntRes, Poison, SpiritRes, CritChance, Reduction, Range, AbilityWear, Attack, Move, Dodge }
	internal sealed class CoreIngredient
	{
		internal readonly string Prefab, Name;
		internal readonly (CoreStat Stat, float Percent)[] Effects;
		internal CoreIngredient(string prefab, string name, params (CoreStat,float)[] effects)
		{ Prefab = prefab; Name = name; Effects = effects; }
	}

	internal sealed class CoreCategory
	{
		internal readonly string Name;
		internal readonly int Minimum, Maximum;
		internal readonly CoreIngredient[] Options;
		internal CoreCategory(string name, int minimum, int maximum, params CoreIngredient[] options)
		{ Name = name; Minimum = minimum; Maximum = maximum; Options = options; }
		internal static bool HeartGem(char code) => code is 'A' or 'B' or 'C';
		internal bool Valid(string selection) => (Name != "Heart" || selection.Count(HeartGem) <= 1) && selection.Length >= Minimum && selection.Length <= Maximum && selection.All(c =>
		{
			int i = ConstructMaterial.Index(c);
			return (uint)i < Options.Length && ConstructMaterial.Code(i) == c;
		});
	}

	internal static class CoreFabrication
	{
		// Category and ingredient indices are saved with the component. Append new options.
		internal const int MaxInfusions = 10;
		internal static readonly CoreCategory[] Categories =
		{
			new("Heart", 1, 5,
				new CoreIngredient("GreydwarfEye", "Greydwarf Eye", (CoreStat.Damage, 2f), (CoreStat.Durability, 3f)),
				new CoreIngredient("AncientSeed", "Ancient Seed", (CoreStat.Damage, -2f), (CoreStat.Health, 5f), (CoreStat.Durability, 5f), (CoreStat.Wear, -3f), (CoreStat.Regen, 1f), (CoreStat.FireRes, -1f)),
				new CoreIngredient("SurtlingCore", "Surtling Core", (CoreStat.Damage, 1f), (CoreStat.Durability, 7f), (CoreStat.Wear, 3f), (CoreStat.Fire, 1f)),
				new CoreIngredient("Thunderstone", "Thunder Stone", (CoreStat.Damage, 4f), (CoreStat.Health, -2f), (CoreStat.Durability, 8f), (CoreStat.Wear, 5f), (CoreStat.Lightning, 2f)),
				new CoreIngredient("GoblinTotem", "Fuling Totem", (CoreStat.Damage, 6f), (CoreStat.Health, 2f), (CoreStat.Durability, 10f), (CoreStat.Wear, 7f), (CoreStat.Power, 3f)),
				new CoreIngredient("BlackCore", "Black Core", (CoreStat.Damage, 8f), (CoreStat.Health, 3f), (CoreStat.Durability, 12f), (CoreStat.Wear, -2f), (CoreStat.Cooldown, -3f)),
				new CoreIngredient("ShieldCore", "Shield Core", (CoreStat.Damage, -3f), (CoreStat.Health, 8f), (CoreStat.Durability, 16f), (CoreStat.Wear, -4f), (CoreStat.Direct, 1.5f)),
				new CoreIngredient("MorgenHeart", "Morgen Heart", (CoreStat.Damage, 5f), (CoreStat.Health, 6f), (CoreStat.Durability, 15f), (CoreStat.Wear, 5f), (CoreStat.Steal, 1f)),
				new CoreIngredient("MoltenCore", "Molten Core", (CoreStat.Damage, 12f), (CoreStat.Durability, 20f), (CoreStat.Wear, 10f), (CoreStat.Fire, 7f), (CoreStat.FireRes, 8f), (CoreStat.FrostRes, -7f)),
				new CoreIngredient("FrostCore", "Frostcore", (CoreStat.Damage, 9f), (CoreStat.Health, 5f), (CoreStat.Durability, 20f), (CoreStat.Wear, -3f), (CoreStat.Frost, 5f), (CoreStat.FrostRes, 8f), (CoreStat.FireRes, -7f)),
				new CoreIngredient("GemstoneRed", "Bloodstone", (CoreStat.Steal,2.5f), (CoreStat.Damage,6f), (CoreStat.Health,-5f), (CoreStat.Wear,5f)),
				new CoreIngredient("GemstoneBlue", "Iolite", (CoreStat.Lightning,12f), (CoreStat.Cooldown,-8f), (CoreStat.Power,6f), (CoreStat.Wear,8f)),
				new CoreIngredient("GemstoneGreen", "Jade", (CoreStat.Attack,7f), (CoreStat.Move,6f), (CoreStat.Regen,1.5f), (CoreStat.Durability,8f))),
			new("Structure", 3, 3,
				new CoreIngredient("Wood", "Wood"),
				new CoreIngredient("RoundLog", "Core Wood", (CoreStat.Durability, 3.33f), (CoreStat.Health, 1.67f), (CoreStat.Wear, -1.67f)),
				new CoreIngredient("FineWood", "Fine Wood", (CoreStat.Durability, 3.33f), (CoreStat.Damage, 1f), (CoreStat.Wear, -1.67f), (CoreStat.Cooldown, -1f)),
				new CoreIngredient("ElderBark", "Ancient Bark", (CoreStat.Durability, 6.67f), (CoreStat.Health, 2.67f), (CoreStat.Wear, -3.33f), (CoreStat.Regen, 0.5f)),
				new CoreIngredient("Root", "Root", (CoreStat.Durability, 5f), (CoreStat.Health, 2.67f), (CoreStat.Wear, -5f), (CoreStat.PoisonRes, 3.33f)),
				new CoreIngredient("BoneFragments", "Bone Fragments", (CoreStat.Durability, 5f), (CoreStat.Damage, 1.67f), (CoreStat.Wear, 1.67f)),
				new CoreIngredient("WitheredBone", "Withered Bone", (CoreStat.Durability, 6.67f), (CoreStat.Health, 1.67f), (CoreStat.Damage, 2.67f), (CoreStat.Wear, 3.33f), (CoreStat.Spirit, 2f)),
				new CoreIngredient("Crystal", "Crystal", (CoreStat.Durability, -5f), (CoreStat.Damage, 3.33f), (CoreStat.Wear, -3.33f), (CoreStat.Power, 2f)),
				new CoreIngredient("Obsidian", "Obsidian", (CoreStat.Durability, -6.67f), (CoreStat.Damage, 4f), (CoreStat.Wear, -5f), (CoreStat.CritDamage, 3.33f)),
				new CoreIngredient("BlackMarble", "Black Marble", (CoreStat.Durability, 13.33f), (CoreStat.Health, 3.33f), (CoreStat.Damage, -1.67f), (CoreStat.Wear, -5f), (CoreStat.Direct, 1f)),
				new CoreIngredient("YggdrasilWood", "Yggdrasil Wood", (CoreStat.Durability, 8.33f), (CoreStat.Health, 2.67f), (CoreStat.Damage, 2.67f), (CoreStat.Wear, -2.67f), (CoreStat.Duration, 3.33f)),
				new CoreIngredient("Carapace", "Carapace", (CoreStat.Durability, 11.67f), (CoreStat.Health, 3.33f), (CoreStat.Wear, -3.33f), (CoreStat.PierceRes, 3.33f)),
				new CoreIngredient("Blackwood", "Ashwood", (CoreStat.Durability, 11.67f), (CoreStat.Health, 2.67f), (CoreStat.Damage, 5f), (CoreStat.Wear, 3.33f), (CoreStat.Fire, 2.67f)),
				new CoreIngredient("Grausten", "Grausten", (CoreStat.Durability, 16.67f), (CoreStat.Health, 5f), (CoreStat.Damage, -3.33f), (CoreStat.Wear, -5f), (CoreStat.StaggerRes, 5f)),
				new CoreIngredient("Frostwood", "Timberwood", (CoreStat.Durability, 15f), (CoreStat.Health, 4f), (CoreStat.Damage, 2.67f), (CoreStat.Wear, -4f), (CoreStat.FrostRes, 3.33f)),
				new CoreIngredient("GoldOre", "Petrified Tissue", (CoreStat.Durability, 21.67f), (CoreStat.Health, 6.67f), (CoreStat.Damage, -3.33f), (CoreStat.Wear, -6.67f), (CoreStat.Direct, 1.67f))),
			new("Protection", 3, 3,
				new CoreIngredient("Resin", "Resin"),
				new CoreIngredient("Amber", "Amber", (CoreStat.Durability, 3.33f), (CoreStat.Wear, -1.67f), (CoreStat.Damage, 1f), (CoreStat.Power, 1f)),
				new CoreIngredient("Copper", "Copper", (CoreStat.Durability, 5f), (CoreStat.Wear, -2.67f), (CoreStat.Armor, 1.67f)),
				new CoreIngredient("Tin", "Tin", (CoreStat.Durability, 3.33f), (CoreStat.Wear, -3.33f), (CoreStat.Armor, 1f), (CoreStat.FrostRes, 3.33f)),
				new CoreIngredient("Bronze", "Bronze", (CoreStat.Durability, 6.67f), (CoreStat.Wear, -2.67f), (CoreStat.Armor, 2.67f), (CoreStat.KnockRes, 3.33f)),
				new CoreIngredient("Iron", "Iron", (CoreStat.Durability, 10f), (CoreStat.Wear, -5f), (CoreStat.Armor, 4f), (CoreStat.Damage, -1.67f), (CoreStat.StaggerRes, 5f)),
				new CoreIngredient("Silver", "Silver", (CoreStat.Durability, 6.67f), (CoreStat.Wear, -2.67f), (CoreStat.Armor, 1.67f), (CoreStat.Damage, 2f), (CoreStat.Spirit, 2.67f)),
				new CoreIngredient("Chitin", "Chitin", (CoreStat.Durability, 8.33f), (CoreStat.Wear, -3.33f), (CoreStat.Armor, 2.67f), (CoreStat.PoisonRes, 3.33f)),
				new CoreIngredient("Tar", "Tar", (CoreStat.Durability, 3.33f), (CoreStat.Wear, -6.67f), (CoreStat.Damage, -1.67f), (CoreStat.FrostRes, 5f), (CoreStat.FireRes, -3.33f)),
				new CoreIngredient("BlackMetal", "Black Metal", (CoreStat.Durability, 13.33f), (CoreStat.Wear, -5f), (CoreStat.Armor, 5f), (CoreStat.Damage, -1.67f), (CoreStat.BluntRes, 3.33f)),
				new CoreIngredient("CeramicPlate", "Ceramic Plate", (CoreStat.Durability, 10f), (CoreStat.Wear, -5f), (CoreStat.Armor, 3.33f), (CoreStat.FireRes, 6.67f)),
				new CoreIngredient("Eitr", "Refined Eitr", (CoreStat.Durability, 5f), (CoreStat.Wear, 5f), (CoreStat.Damage, 4f), (CoreStat.Power, 3.33f)),
				new CoreIngredient("FlametalNew", "Flametal", (CoreStat.Durability, 20f), (CoreStat.Wear, -6f), (CoreStat.Armor, 6.67f), (CoreStat.Damage, 1f), (CoreStat.FireRes, 6.67f)),
				new CoreIngredient("Gold", "Bloodgold", (CoreStat.Durability, 16.67f), (CoreStat.Wear, -3.33f), (CoreStat.Armor, 5f), (CoreStat.Damage, 4f), (CoreStat.CritDamage, 4f))),
			new("Infusion", 0, MaxInfusions,
				new CoreIngredient("Coal", "Coal", (CoreStat.Fire, 1f)),
				new CoreIngredient("MushroomYellow", "Yellow Mushroom", (CoreStat.Poison, 1.67f), (CoreStat.PoisonRes, 1.67f)),
				new CoreIngredient("Ooze", "Ooze", (CoreStat.Poison, 2f), (CoreStat.Wear, 2f)),
				new CoreIngredient("Guck", "Guck", (CoreStat.Poison, 2f), (CoreStat.PoisonRes, 3.33f)),
				new CoreIngredient("FreezeGland", "Freeze Gland", (CoreStat.Frost, 2f), (CoreStat.FrostRes, 5f), (CoreStat.FireRes, -5f)),
				new CoreIngredient("Silver", "Silver", (CoreStat.Spirit, 2.67f), (CoreStat.SpiritRes, 3.33f)),
				new CoreIngredient("Thunderstone", "Thunder Stone", (CoreStat.Lightning, 3.33f), (CoreStat.Wear, 3.33f)),
				new CoreIngredient("Bilebag", "Bilebag", (CoreStat.Poison, 4f), (CoreStat.Wear, 3.33f)),
				new CoreIngredient("SulfurStone", "Sulfur", (CoreStat.Fire, 3.33f), (CoreStat.Wear, 3.33f)),
				new CoreIngredient("FaderEmber", "Embers", (CoreStat.Fire, 5f), (CoreStat.FireRes, 3.33f)),
				new CoreIngredient("FrozenFuel", "Liquid Frost", (CoreStat.Frost, 5f), (CoreStat.FrostRes, 4f)),
				new CoreIngredient("OrbFrostFire", "Frostfire Essence", (CoreStat.Fire, 3f), (CoreStat.Frost, 3f), (CoreStat.Wear, 3.33f)),
				new CoreIngredient("OrbThunderBlood", "Thunderblood Essence", (CoreStat.Lightning, 6f), (CoreStat.Wear, 5f)),
				new CoreIngredient("GreydwarfEye", "Greydwarf Eye", (CoreStat.Power, 1f)),
				new CoreIngredient("AncientSeed", "Ancient Seed", (CoreStat.Regen, 0.33f)),
				new CoreIngredient("AmberPearl", "Amber Pearl", (CoreStat.Cooldown, -2f)),
				new CoreIngredient("Ruby", "Ruby", (CoreStat.Damage, 2f), (CoreStat.Wear, 2f), (CoreStat.Durability, -2f)),
				new CoreIngredient("Bloodbag", "Bloodbag", (CoreStat.Steal, 0.5f)),
				new CoreIngredient("WolfFang", "Wolf Fang", (CoreStat.CritChance, 1f), (CoreStat.CritDamage, 2f)),
				new CoreIngredient("YmirRemains", "Ymir Flesh", (CoreStat.Health, 2.67f), (CoreStat.Reduction, 0.67f)),
				new CoreIngredient("Crystal", "Crystal", (CoreStat.Power, 2f), (CoreStat.Range, 2f)),
				new CoreIngredient("Sap", "Sap", (CoreStat.AbilityWear, -2.67f), (CoreStat.Wear, -1.67f)),
				new CoreIngredient("Wisp", "Wisp", (CoreStat.Cooldown, -2.33f), (CoreStat.Range, 2.67f)),
				new CoreIngredient("Softtissue", "Soft Tissue", (CoreStat.Duration, 2.67f), (CoreStat.Health, 1.67f)),
				new CoreIngredient("Eitr", "Refined Eitr", (CoreStat.Power, 4f), (CoreStat.Wear, 3.33f)),
				new CoreIngredient("GemstoneRed", "Bloodstone", (CoreStat.Steal, 0.83f), (CoreStat.Health, -2f)),
				new CoreIngredient("GemstoneBlue", "Iolite", (CoreStat.Cooldown, -3f), (CoreStat.Wear, 3.33f)),
				new CoreIngredient("GemstoneGreen", "Jade", (CoreStat.Attack, 1.67f), (CoreStat.Move, 2f)),
				new CoreIngredient("MorgenHeart", "Morgen Heart", (CoreStat.Steal, 1f), (CoreStat.Wear, 3.33f)),
				new CoreIngredient("CelestialFeather", "Celestial Feather", (CoreStat.Move, 3f), (CoreStat.Dodge, 0.67f)),
				new CoreIngredient("YagluthDrop", "Torn Spirit", (CoreStat.Spirit, 5f), (CoreStat.SpiritRes, 4f)),
				new CoreIngredient("DragonTear", "Dragon Tear", (CoreStat.Power, 3.33f), (CoreStat.AbilityWear, -2.67f)),
				new CoreIngredient("SurtlingCore", "Surtling Core", (CoreStat.Fire, 2f), (CoreStat.Wear, 2f)),
				new CoreIngredient("AncientGemstoneGreen", "Grimvarn", (CoreStat.Health,2f), (CoreStat.Regen,.5f)),
				new CoreIngredient("AncientGemstoneOrange", "Solryth", (CoreStat.Fire,3f), (CoreStat.Power,2f)),
				new CoreIngredient("AncientGemstonePurple", "Veydris", (CoreStat.Cooldown,-2f), (CoreStat.Range,2f)),
				new CoreIngredient("AncientGemstoneBlack", "Draumyx", (CoreStat.Durability,5f), (CoreStat.Wear,-2f))),
		};
		internal static readonly string[] Labels = { "general damage", "maximum HP", "maximum Core durability", "Core wear", "max HP/min outside combat", "bonus fire damage", "bonus lightning damage", "ability power", "ability cooldown", "direct damage reduction", "life steal", "fire resistance", "frost resistance", "bonus frost damage", "poison resistance", "bonus spirit damage", "critical damage", "ability duration", "pierce resistance", "stagger resistance", "armor", "knockback resistance", "blunt resistance", "bonus poison damage", "spirit resistance", "critical chance", "damage reduction", "ability range", "ability wear", "attack speed", "movement speed", "dodge chance" };
		internal static string Encode(string[] parts) => "H" + string.Join(".", parts);
		internal static bool Expanded(string code) => code?.StartsWith("H", StringComparison.Ordinal) == true;
		internal static bool Valid(string code)
		{
			if (!Expanded(code) || code.Length > 15 + MaxInfusions) return false;
			var parts = code.Substring(1).Split('.');
			return parts.Length == Categories.Length && parts.Select((p,i) => Categories[i].Valid(p)).All(v => v);
		}
		internal static bool WithinInfusionRank(string code, int rank) => Valid(code)
			&& code.Length - 1 - code.LastIndexOf('.') <= Math.Max(0, Math.Min(MaxInfusions, rank));

		internal static IEnumerable<(int Group, CoreIngredient Material)> Ingredients(string code)
		{
			var parts = code.Substring(1).Split('.');
			for (int i = 0; i < parts.Length; i++)
				foreach (char c in parts[i]) yield return (i, Categories[i].Options[ConstructMaterial.Index(c)]);
		}
		internal static float[] Stats(string code)
		{
			var stats = new float[Labels.Length];
			foreach (var item in Ingredients(code))
				foreach (var effect in item.Material.Effects)
					stats[(int)effect.Stat] += effect.Percent / 100f;
			return stats;
		}
		internal static bool LowerIsBetter(CoreStat stat) => stat is CoreStat.Cooldown or CoreStat.Wear or CoreStat.AbilityWear;
		internal static string Preview(string code)
		{
			var values = Stats(code);
			var text = DamageSections.Stats(Labels,values,i => LowerIsBetter((CoreStat)i));
			return text.Length == 0 ? "Standard Core properties" : text;
		}
		internal static string Summary(string code) => string.Join(" · ", Ingredients(code).GroupBy(x => x.Group).Select(group =>
			Categories[group.Key].Name + ": " + string.Join(", ", group.GroupBy(x => x.Material.Name).Select(m => $"{m.Count()} {m.Key}"))));
		internal static string Hint(CoreIngredient item) => item.Effects.Length == 0 ? "Standard material" :
			string.Join(" · ", item.Effects.Select(e => GolemStatText.Percent(Labels[(int)e.Stat], e.Percent / 100f, LowerIsBetter(e.Stat)) + " per unit"));
	}
}
