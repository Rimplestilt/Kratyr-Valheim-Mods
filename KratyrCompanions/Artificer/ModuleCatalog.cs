using System.Collections.Generic;
using System;

namespace Kratyr.Companions
{
	internal enum ModuleKind { Empty, Storage, Armor, Attack, Speed, Vitality, Haste, Mobility, Precision, Impact, Preservation, Recovery, Fortification, Guardian, Safeguard, Lubrication, Restoration, Lantern, Thorns, Ember, Frost, Venom, Spirit, Storm, Repair, Efficiency, Treasure, HasteRune, VitalityRune, Tempering, Binding, Weakening, Maintenance, Eitr, Sacrificial, Excavation, Logging, Purification }
	internal static class ModuleRules
	{
		internal static int PurificationRadius(int tier) => tier switch { 1 => 3, 2 => 5, 3 => 8, 4 => 12, 5 => 16, _ => throw new ArgumentOutOfRangeException(nameof(tier)) };
		internal static int Discount(int rank) => Math.Max(0,Math.Min(5,rank-5))*5;
		internal static int GoldChance(int rank) => Math.Max(0,Math.Min(20,rank-10));
		internal static int Quantity(int count,int rank) => Math.Max(1,(count*(100-Discount(rank))+99)/100);
		internal static int Capacity(int tier,bool gilded)
		{
			int ordinary=tier<=0 ? 0 : tier==5 ? 8 : Math.Min(32,tier+2);
			return gilded ? (3*ordinary+1)/2 : ordinary;
		}
	}

	internal sealed class ModuleDefinition
	{
		internal readonly ModuleKind Kind;
		internal readonly string Stat, Ingredient;
		internal int FirstTier => System.Array.FindIndex(amounts, value => value > 0) + 1;
		internal bool Toggle => Kind >= ModuleKind.Storm && Kind != ModuleKind.Efficiency || Kind is ModuleKind.Guardian or ModuleKind.Safeguard or ModuleKind.Lubrication or ModuleKind.Restoration or ModuleKind.Lantern or ModuleKind.Ember or ModuleKind.Frost or ModuleKind.Venom or ModuleKind.Spirit;
		internal bool Unique => Toggle || Kind == ModuleKind.Thorns;
		private readonly int[] amounts;
		internal ModuleDefinition(ModuleKind kind, string stat, string ingredient, params int[] amounts)
		{
			Kind = kind; Stat = stat; Ingredient = ingredient; this.amounts = amounts;
		}
		internal float Value(int tier, bool gilded) => amounts[Math.Max(1,Math.Min(tier,amounts.Length)) - 1] * (gilded ? 1.5f : 1f) / (Kind == ModuleKind.Restoration ? 10f : Kind is ModuleKind.Logging or ModuleKind.Excavation ? 100f : 1f);
		internal string PreviewEffect(int tier,bool gilded)
			=> Kind is ModuleKind.Ember or ModuleKind.Frost or ModuleKind.Spirit or ModuleKind.Venom or ModuleKind.Storm
				? "\nDamage Bonuses · per burst   " + GolemStatText.Color(Effect(tier,gilded),1f) : Effect(tier,gilded);
		internal string Effect(int tier, bool gilded) => Kind == ModuleKind.Storage
			? $"{ModuleRules.Capacity(tier,gilded)} Pockets slots" : Kind is ModuleKind.Logging or ModuleKind.Excavation ? $"{Value(tier,gilded):0.##}× {Stat}"
			: Kind is ModuleKind.Lantern or ModuleKind.Treasure ? $"{Value(tier,gilded):0.#} m {Stat}"
			: Kind is ModuleKind.Ember or ModuleKind.Frost or ModuleKind.Venom or ModuleKind.Spirit or ModuleKind.Storm ? $"{Value(tier,gilded):0.#} {Stat}"
			: $"{Value(tier,gilded):0.##}% {Stat}";
		internal string Description(int tier) => Kind switch
		{
			ModuleKind.Purification => $"When the golem gains a harmful status, it can cleanse itself and players within {ModuleRules.PurificationRadius(tier)} m. It rolls again every 5 seconds while afflicted.",
			ModuleKind.Storage => "Adds slots to the golem’s shared Pockets inventory, up to 60 slots across all installed modules.",
			ModuleKind.Vitality => "Increases the golem’s maximum health.",
			ModuleKind.Haste => "Speeds up the golem’s attacks so it can strike more often.",
			ModuleKind.Mobility => "Increases the golem’s movement speed when travelling or pursuing enemies.",
			ModuleKind.Precision => "Adds to the golem’s chance to land a critical hit on an attack.",
			ModuleKind.Impact => "Makes attacks deal more stagger, helping the golem interrupt enemies.",
			ModuleKind.Preservation => "Slows durability loss on the golem’s Form, Joints and Core.",
			ModuleKind.Recovery => "Gradually restores a percentage of maximum health after 10 seconds outside combat.",
			ModuleKind.Fortification => "Increases armor after the golem stands still for 3 seconds. Moving resets the bonus.",
			ModuleKind.Guardian => "In combat, creates a barrier based on maximum health. It absorbs direct hits for up to 20 seconds and recharges every 60 seconds.",
			ModuleKind.Safeguard => $"Prevents catastrophic Core failure and sets Core condition to the value below. Holds {tier-2} permanent {(tier==3 ? "charge" : "charges")} and breaks after its last use.",
			ModuleKind.Lubrication => "When oil runs out, consumes 1 Resin from Pockets to re-oil the Joints. The bonus extends the new oiling.",
			ModuleKind.Restoration => "Heals the golem, including during combat, up to once every 10 seconds. Each activation spends 0.25 Core condition.",
			ModuleKind.Lantern => "Lights the area around the golem while enabled. The range below is measured from the golem.",
			ModuleKind.Thorns => "When an enemy lands a melee hit, returns a share of the health actually lost as piercing damage.",
			ModuleKind.Ember => $"In combat, hits nearby enemies with a fire burst within {3 + .5f*(tier-1):0.#} m, up to once every {32-2*tier} seconds.",
			ModuleKind.Frost => "In combat, hits nearby enemies within 4 m with frost damage, up to once every 30 seconds.",
			ModuleKind.Venom => "In combat, hits nearby enemies within 4 m with poison damage, up to once every 30 seconds.",
			ModuleKind.Spirit => "In combat, hits nearby enemies within 5 m with spirit damage, up to once every 30 seconds.",
			ModuleKind.Storm => $"After {((tier==4) ? 6 : 5)} hits on enemies, releases lightning within 5 m in combat. The burst has a 15-second cooldown.",
			ModuleKind.Repair => "After 10 seconds outside combat, uses supplies from Pockets to restore the most worn primary part below 90% to full condition. Higher effectiveness uses fewer supplies. Cooldown 15 seconds.",
			ModuleKind.Efficiency => "Reduces the extra component wear caused by operating modes.",
			ModuleKind.Treasure => "Pings near Wishbone-detectable treasure. The signal quickens as the golem gets closer.",
			ModuleKind.HasteRune => "Increases movement speed for other allied companions within 8 m.",
			ModuleKind.VitalityRune => "Gradually heals other allied companions within 8 m based on each companion’s maximum health.",
			ModuleKind.Tempering => "Reduces wear on the Form, Joints and Core of other allied golems within 8 m.",
			ModuleKind.Binding => "Slows movement for nearby hostile creatures within 6 m. Bosses are immune.",
			ModuleKind.Weakening => "Reduces direct damage dealt by nearby hostile creatures within 6 m. Bosses are immune.",
			ModuleKind.Maintenance => $"Uses supplies from this golem’s Pockets to repair up to {tier-2} allied {(tier==3 ? "golem" : "golems")} within 10 m every 20 seconds. Both must be out of combat for 10 seconds. Higher effectiveness uses fewer supplies.",
			ModuleKind.Eitr => "Increases Eitr regeneration for allied players with an Eitr pool within 8 m.",
			ModuleKind.Sacrificial => "Redirects a share of direct hits on other allied companions within 8 m to this golem. Protection stops at or below 20% golem health.",
			ModuleKind.Logging => "Assign a staff-marked tree or log. The golem strikes with the selected tier’s axe power every 2 seconds while working.",
			ModuleKind.Excavation => "Assign a staff-marked rock or ore deposit. The golem strikes every 2 seconds if its pickaxe tier can mine the target.",
			_ => throw new InvalidOperationException("Missing module description for " + Kind)
		};

		private int SpecializedQuantity(int tier) => Kind switch
		{
			ModuleKind.Mobility or ModuleKind.Storm or ModuleKind.Excavation or ModuleKind.Sacrificial => (tier + 1) / 2,
			ModuleKind.Preservation or ModuleKind.Guardian or ModuleKind.Safeguard or ModuleKind.Ember
				or ModuleKind.Venom or ModuleKind.Restoration or ModuleKind.Efficiency or ModuleKind.Treasure or ModuleKind.Binding => tier,
			_ => 2 * tier
		};

		internal Dictionary<string,int> Recipe(int tier)
		{
			var costs = new Dictionary<string,int>();
			void Add(string name, int amount) { costs.TryGetValue(name, out int current); costs[name] = current + amount; }
			switch (tier)
			{
				case 1: Add("Wood",10); Add("LeatherScraps",4); Add("Bronze",2); break;
				case 2: Add("ElderBark",12); Add("Iron",6); Add("Chain",2); break;
				case 3: Add("FineWood",16); Add("Silver",10); Add("LoxPelt",4); break;
				case 4: Add("YggdrasilWood",20); Add("BlackMetal",12); Add("Eitr",4); break;
				case 5: Add("Frostwood",30); Add("FlametalNew",16); Add("CharredBone",8); break;
				default: throw new System.ArgumentOutOfRangeException(nameof(tier));
			}
			if (Ingredient != null) Add(Ingredient, SpecializedQuantity(tier));
			return costs;
		}
		internal static readonly Dictionary<ModuleKind,ModuleDefinition> All = new()
		{
			[ModuleKind.Purification] = new(ModuleKind.Purification, "cleanse chance", "Dandelion", 2,5,10,15,25),
			[ModuleKind.Storage] = new(ModuleKind.Storage, "storage slots", "DeerHide", 3,4,5,6,8),
			[ModuleKind.Vitality] = new(ModuleKind.Vitality, "max HP", "GreydwarfEye", 10,15,22,32,45),
			[ModuleKind.Haste] = new(ModuleKind.Haste, "attack speed", "Feathers", 4,6,9,13,18),
			[ModuleKind.Mobility] = new(ModuleKind.Mobility, "movement speed", "TrophyDeer", 5,8,12,16,22),
			[ModuleKind.Precision] = new(ModuleKind.Precision, "critical chance", "Flint", 2,3,5,7,10),
			[ModuleKind.Impact] = new(ModuleKind.Impact, "outgoing stagger", "Stone", 10,15,22,32,45),
			[ModuleKind.Preservation] = new(ModuleKind.Preservation, "component wear reduction", "Amber", 5,8,12,18,25),
			[ModuleKind.Recovery] = new(ModuleKind.Recovery, "HP per minute outside combat", "Honey", 5,10,15,22,30),
			[ModuleKind.Fortification] = new(ModuleKind.Fortification, "stationary armor", "BoneFragments", 10,15,25,40,60),
			[ModuleKind.Guardian] = new(ModuleKind.Guardian, "max HP as barrier", "AncientSeed", 0,3,5,7,10),
			[ModuleKind.Safeguard] = new(ModuleKind.Safeguard, "Core condition restored", "Crystal", 0,0,5,10,20),
			[ModuleKind.Lubrication] = new(ModuleKind.Lubrication, "oil duration", "Resin", 10,20,30,45,60),
			[ModuleKind.Restoration] = new(ModuleKind.Restoration, "max HP restored per activation", "Bloodbag", 0,10,15,20,30),
			[ModuleKind.Lantern] = new(ModuleKind.Lantern, "light range", "MushroomYellow", 5,7,9,12,15),
			[ModuleKind.Thorns] = new(ModuleKind.Thorns, "melee damage reflected", "Thistle", 3,5,8,12,18),
			[ModuleKind.Ember] = new(ModuleKind.Ember, "fire damage", "SurtlingCore", 15,30,60,100,160),
			[ModuleKind.Frost] = new(ModuleKind.Frost, "frost damage", "FreezeGland", 0,0,45,75,120),
			[ModuleKind.Venom] = new(ModuleKind.Venom, "poison damage", "Guck", 0,25,50,90,140),
			[ModuleKind.Spirit] = new(ModuleKind.Spirit, "spirit damage", "Silver", 0,0,60,100,160),
			[ModuleKind.Storm] = new(ModuleKind.Storm, "lightning damage", "Thunderstone", 0,0,0,120,180),
			[ModuleKind.Repair] = new(ModuleKind.Repair, "repair effectiveness", "BronzeNails", 0,10,20,35,50),
			[ModuleKind.Efficiency] = new(ModuleKind.Efficiency, "extra mode wear reduction", "Chain", 0,0,15,25,40),
			[ModuleKind.Treasure] = new(ModuleKind.Treasure, "treasure detection range", "AmberPearl", 0,0,15,25,40),
			[ModuleKind.HasteRune] = new(ModuleKind.HasteRune, "allied movement speed", "Carrot", 0,5,8,12,18),
			[ModuleKind.VitalityRune] = new(ModuleKind.VitalityRune, "allied HP per minute", "Turnip", 0,0,3,5,8),
			[ModuleKind.Tempering] = new(ModuleKind.Tempering, "allied golem wear reduction", "IronNails", 0,5,10,15,25),
			[ModuleKind.Binding] = new(ModuleKind.Binding, "hostile movement slow", "Root", 0,0,10,15,25),
			[ModuleKind.Weakening] = new(ModuleKind.Weakening, "hostile damage reduction", "Entrails", 0,0,5,10,15),
			[ModuleKind.Maintenance] = new(ModuleKind.Maintenance, "allied repair effectiveness", "Iron", 0,0,10,25,40),
			[ModuleKind.Eitr] = new(ModuleKind.Eitr, "allied Eitr regeneration", "Sap", 0,0,0,15,25),
			[ModuleKind.Sacrificial] = new(ModuleKind.Sacrificial, "allied damage redirected", "BlackCore", 0,0,0,10,20),
			[ModuleKind.Logging] = new(ModuleKind.Logging,"woodcutting damage multiplier","RoundLog",100,125,175,225,300),
			[ModuleKind.Excavation] = new(ModuleKind.Excavation,"mining damage multiplier","HardAntler",0,100,150,200,300),
		};
	}
}
