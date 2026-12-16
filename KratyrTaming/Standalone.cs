using System;
using System.Collections.Generic;
using System.Linq;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Kratyr.Taming
	{
	internal static class Standalone
	{
	    // Resolve exact names once on the host. Clients receive ordinary species and mount YAML.
	    internal static bool Taming, Riding;
	    private static string[] Csv(string names) => names.Split(',');
	    // Expand only observed exact family + archetype pairs, never a runtime wildcard.
	    private static readonly HashSet<string> Roles = new HashSet<string>(Csv(
	        "Archer,Assassin,Berserker,Blackblade,Bonebreaker,Bruiser,Brute,Cleric,Coldblood,Corsair,Cryomancer,Cultist," +
	        "Cutthroat,Defender,Duelist,Executioner,Fighter,Firestarter,Frozenhammer,Guardian,Hunter,Icecrusher,Lightbringer," +
	        "Mage,Marauder,Mercenary,Protector,Pugilist,Pyromancer,Reaper,Reaver,Sailor,Savage,Scout,Sentry,Sharpshooter," +
	        "Solider,Soldier,Soulcalibur,Soulpiercer,Soulshreder,Splasher,Stabber,Swordmaster,Thief,Thug,Thundercaller," +
	        "Vanguard,Venomancer,Warden,Warrior"), StringComparer.Ordinal);

	    internal static string Family(string id)
	    {
	        int split = id.IndexOf("_Variant_", StringComparison.Ordinal);
	        if (split >= 0 && !Roles.Contains(id.Substring(split + 9))) return null;
	        string parent = split < 0 ? id : id.Substring(0, split);
	        switch (parent)
	        {
	            case "Draugr": case "Draugr_Ranged": return "Draugr";
	            case "Draugr_Elite": case "GoblinShaman": case "Skeleton_Poison": return parent;
	            case "Goblin": case "GoblinArcher": return "Goblin";
	            case "Skeleton": case "Skeleton_DeepNorth": case "Skeleton_Meadows":
	            case "Skeleton_Meadows_noarcher": case "Skeleton_Mountains": case "Skeleton_Mountains_noarcher":
	            case "Skeleton_NoArcher": case "Skeleton_Swamps": case "Skeleton_Swamps_noarcher": return "Skeleton";
	            default: return null;
	        }
	    }


	    // Taming bait stays species-specific. Shared camp meals apply only after domestication.
        internal const string CampMeals = "NeckTailGrilled,CookedMeat,CookedDeerMeat,Sausages,CookedWolfMeat,FishCooked,CookedAsksvinMeat,CookedMooseMeat";

        private sealed class Diet
	    {
	        internal readonly string Key;
	        internal readonly TamingRules Rule;
	        internal Diet(string key, int seconds, string foods)
	        {
	            Key = key;
	            Rule = new TamingRules { Policy="enable", WildFoods=Csv(foods), MaintenanceFoods=Csv(key switch {
                    "Foragers" or "Hunters" or "Marsh" or "Dead" or "Plains" or "Mist" or "Ash" or "North" or "WildEnemies" => CampMeals,
                    _ => foods
                }),
	                DurationSeconds=seconds, FedSeconds=600, SearchIntervalSeconds=10 };
	        }
	    }

	    private static readonly Dictionary<string,Diet> diets = BuildDiets();
	    private static Dictionary<string,Diet> BuildDiets()
	    {
	        var map = new Dictionary<string,Diet>(StringComparer.Ordinal);
	        void Add(string key, int seconds, string foods, string species)
	        {
	            var diet = new Diet(key,seconds,foods);
	            foreach (string name in Csv(species)) map.Add(name,diet);
	        }
	        Add("Foragers",1200,"NeckTailGrilled,CookedMeat,CookedDeerMeat",
	            "Greyling,Greydwarf,Greydwarf_Elite,Greydwarf_Shaman,GreydwarfMage_TW,ECP_GreydwarfSlinger,Greydwarf_Frozen,Greydwarf_Shaman_Frozen");
	        Add("River",900,"FishRaw,Raspberry","Neck");
	        Add("Grazers",1200,"Carrot,Raspberry,Blueberries,Mushroom","Deer,Hare");
	        Add("FishEaters",1500,"FishRaw","Seal");
	        Add("Turtles",1500,"Carrot,Mushroom,Raspberry","SA_BlueTurtle,SA_GreenTurtle,SA_RedTurtle,SA_YellowTurtle,SA_LeatherbackSeaTurtle");
	        Add("Predators",1800,"RawMeat,DeerMeat,NeckTail,FishRaw",
	            "Bjorn,Unbjorn,Bat,Bat_Swamp,Volture");
            Add("WildEnemies",1800,"CookedDeerMeat,CookedWolfMeat,Sausages",
                "Ulv,Fenring,Fenring_Cultist,FenringMage_TW,Hatchling,Deathsquito");
	        Add("Hunters",2100,"CookedMeat,CookedDeerMeat,Sausages",
	            "Troll,TrollFrost,Abomination,RottingElk_TW,Barka,Elaking,ElakingMole");
	        Add("Marsh",1800,"NeckTailGrilled,Sausages",
	            "Draugr,Draugr_Elite,Blob,BlobElite,BlobTar,BlobLava,BlobFrost,BlobMork,BlobMorkMini,Leech");
	        Add("Dead",1800,"NeckTailGrilled,CookedMeat,Sausages",
	            "Skeleton,Skeleton_Poison,SkeletonMage_TW,Ghost,Wraith,ECP_SkeletonAxeman,ECP_SkeletonBonebreaker,ECP_SkeletonBowman,ECP_SkeletonCrossbowman,ECP_SkeletonCutthroat,ECP_SkeletonHalberdier,ECP_SkeletonSpearman,ECP_SkeletonSwordsman");
	        Add("Plains",2100,"CookedMeat,CookedDeerMeat,Sausages",
	            "Goblin,GoblinBrute,GoblinShaman,GoblinMage_TW,GoblinDeepNorth");
	        Add("Stone",2100,"CopperOre,IronOre,SilverOre","StoneGolem,ObsidianGolem_TW");
	        Add("Fire",1500,"Coal,ElderBark","Surtling");
	        Add("Ocean",2400,"FishRaw,NeckTail,LoxMeat",
	            "Serpent,BonemawSerpent,Shark_TW,SA_BlueShark,SA_HammerHeadShark,SA_HumboldtSquid,SA_TigerShark");
	        Add("Mist",2400,"CookedWolfMeat,Sausages,RoyalJelly","Seeker,SeekerBrute,Gjall,Tick,Crawler_TW");
	        Add("Ash",2700,"CookedAsksvinMeat,CookedWolfMeat",
	            "Charred_Archer,Charred_Mage,Charred_Melee,Charred_Twitcher,Morgen,Morgen_NonSleeping,FallenValkyrie");
	        Add("North",2700,"CookedMooseMeat,CookedAsksvinMeat","JotunWarriorDualWield,JotunWitch");
	        return map;
	    }

	    internal static TamingRules Model(string name)
	    {
	        if (diets.TryGetValue(Family(name) ?? name,out var diet)) return diet.Rule;
	        return diets.Values.FirstOrDefault(v=>v.Key==name)?.Rule;
	    }

	    internal static TamingRules Preset(string key)
	    {
	        foreach (var diet in diets.Values)
	            if (diet.Key == key) return diet.Rule;
	        throw new FormatException("Unknown Kratyr diet preset: " + key);
	    }

	    internal static bool PassiveCandidate(string id) => diets.TryGetValue(id,out var diet) &&
	        (diet.Key == "Grazers" || diet.Key == "FishEaters" || diet.Key == "Turtles");

	    internal static string ExpandSpecies(string source, IEnumerable<string> names, Func<string,bool> eligible)
	    {
	        SpeciesDocument.Parse(source);
	        var doc = new DeserializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance)
	            .WithDuplicateKeyChecking().Build().Deserialize<SpeciesDocument>(source);
	        if (doc.Defaults?.Taming?.Policy=="deny") return source;
	        doc.Groups ??= new Dictionary<string,RuleGroup>();
	        var keys = new Dictionary<Diet,string>();
	        foreach (var id in names.OrderBy(n=>n,StringComparer.Ordinal))
	        {
	            if (doc.Species.ContainsKey(id) || !diets.TryGetValue(Family(id) ?? id,out var diet) || !eligible(id)) continue;
	            if (!keys.TryGetValue(diet,out string key))
	            {
	                key = "kratyr_" + diet.Key;
	                while (doc.Groups.ContainsKey(key)) key += "_";
	                doc.Groups.Add(key,new RuleGroup { Taming=diet.Rule });
	                keys.Add(diet,key);
	            }
	            doc.Species.Add(id,new SpeciesEntry { Groups=new[]{key}, PassiveAnimal=PassiveCandidate(id) });
	        }
	        if (keys.Count==0 && doc.ReadKnownLegacySex.HasValue) return source;
	        // Include this read-only decision in the host snapshot even for native species.
	        doc.ReadKnownLegacySex ??= true;
	        string yaml = new SerializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance)
	            .ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull).DisableAliases().Build().Serialize(doc);
	        SpeciesDocument.Parse(yaml);
	        return yaml;
	    }

	    internal static bool CanAdd(string id)
	    {
	        var obj = ZNetScene.instance.GetPrefab(id);
	        return obj && obj.name == id && !obj.GetComponent<Tameable>() && !obj.GetComponent<Growup>() &&
	            SpeciesRegistry.ValidateCreature(obj,PassiveCandidate(id)) == null;
	    }

	    internal static string Posture(string id)
	    {
	        switch (Family(id) ?? id)
	        {
	            case "Draugr": case "Draugr_Elite": case "Goblin": case "GoblinShaman": case "GoblinBrute":
	            case "Greydwarf": case "Fenring": case "FenringMage_TW": case "StoneGolem": case "ObsidianGolem_TW":
	                return "Vertical";
	            case "Deer": case "RottingElk_TW": case "Ulv": case "SeekerBrute": return "Horizontal";
	            default: return null;
	        }
	    }

	    internal static string ExpandMounts(string source, IEnumerable<string> names, Func<string,string,MountPlacement> fit,
	        Action<string> warn)
	    {
	        var doc = MountDocument.Parse(source);
	        if (!doc.Enabled) return source;
	        int before = doc.Species.Count;
	        foreach (var id in names.OrderBy(n=>n,StringComparer.Ordinal))
	        {
	            string posture = Posture(id);
	            if (posture == null || doc.Species.ContainsKey(id)) continue;
	            try
				{
					var profile=fit(id,posture);
					profile.CargoRows=2;
					doc.Species.Add(id,profile);
				}
	            catch (FormatException ex) { warn(id + ": " + ex.Message); }
	        }
	        if (before == doc.Species.Count) return source;
	        string effective = MountDocument.Encode(doc);
	        MountDocument.Parse(effective);
	        return effective;
	    }
	}
}
