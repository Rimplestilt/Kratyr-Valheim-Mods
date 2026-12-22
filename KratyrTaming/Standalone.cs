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

	    internal static readonly string[] FitBases={"Draugr","Skeleton","Blob","Fenring","Goblin","GoblinShaman","GoblinBrute","Greydwarf","Greydwarf_Shaman","Shark_TW","StoneGolem","Troll"};
		internal static bool FitBase(string id)=>Array.IndexOf(FitBases,id)>=0;
		internal static bool Aquatic(string id)=>id is "Serpent" or "Seal" or "SA_Crocodile" or "Shark_TW" || FitParent(id)=="Shark_TW";
		private static string AddedParent(string id)
		{
			int at=id.IndexOf("_Variant_",StringComparison.Ordinal);
			if (at>0 && Roles.Contains(id.Substring(at+9)))
			{
				var root=id.Substring(0,at);
				if (root is "Goblin" or "GoblinBrute" or "GoblinShaman" or "Greydwarf" or "Greydwarf_Elite" or "Greydwarf_Shaman") return root;
			}
			return id switch
			{
				"GoblinDeepNorth"=>"Goblin",
				"GoblinMage_TW"=>"GoblinShaman",
				"Greydwarf_Frozen" or "ECP_GreydwarfSlinger"=>"Greydwarf",
				"Greydwarf_Shaman_Frozen" or "GreydwarfMage_TW"=>"Greydwarf_Shaman",
				"SA_BlueShark" or "SA_HammerHeadShark" or "SA_TigerShark" or "SA_WhiteShark" or "SA_WhaleShark"=>"Shark_TW",
				"TrollFrost"=>"Troll",
				"ObsidianGolem_TW"=>"StoneGolem",
				"SkeletonMage_TW" or "ECP_SkeletonAxeman" or "ECP_SkeletonBonebreaker" or "ECP_SkeletonBowman" or
				"ECP_SkeletonCrossbowman" or "ECP_SkeletonCutthroat" or "ECP_SkeletonHalberdier" or "ECP_SkeletonSpearman" or "ECP_SkeletonSwordsman"=>"Skeleton",
				_=>null
			};
		}
		// A shared rig need not imply shared balance. Keep separately tuned adults distinct.
        internal static string StatFamily(string id) => id switch
        {
            "Prowler_TW" => "Wolf",
            "GrizzlyBear_TW" => "Bjorn",
            "Greydwarf_Elite" or "Draugr_Elite" or "ObsidianGolem_TW" or "FenringMage_TW" => id,
            "Skeleton_Poison" => "Skeleton",
            _ => Family(id) switch
            {
                "Skeleton_Poison" => "Skeleton",
                string family => family,
                _ => FitParent(id) ?? id
            }
        };
        internal static string FitParent(string id)=>AddedParent(id)??PriorParent(id);
		private static string PriorParent(string id)
		{
			if (id is "Fenring_Cultist" or "FenringMage_TW") return "Fenring";
			var kind=Family(id);
			if (kind=="Goblin" && (id=="GoblinArcher" || id.StartsWith("GoblinArcher_Variant_",StringComparison.Ordinal))) return "Goblin";
			if (id is "BlobElite" or "BlobFrost" or "BlobTar" or "BlobMork" or "BlobMorkMini") return "Blob";
			string family=kind switch {
				"Draugr" or "Draugr_Elite"=>"Draugr",
				"Skeleton" or "Skeleton_Poison"=>"Skeleton",
				_=>null
			};
			return family==id?null:family;
		}
		internal static string Posture(string id)=>LibraryPosture(FitParent(id)??id)??PriorPosture(id);
		private static string PriorPosture(string id)
	    {
	        if (id is "Fenring_Cultist" or "Barka" or "Elaking" or "ElakingMole") return "Vertical";
			if (id is "Blob" or "BlobLava" || PriorParent(id)=="Blob") return "Horizontal";
	        switch (Family(id) ?? id)
	        {
	            case "Skeleton": case "Skeleton_Poison": case "Draugr": case "Draugr_Elite": case "Goblin": case "GoblinShaman": case "GoblinBrute":
	            case "Greydwarf": case "Fenring": case "FenringMage_TW": case "StoneGolem": case "ObsidianGolem_TW":
	                return "Vertical";
	            case "Deer": case "RottingElk_TW": case "Ulv": case "SeekerBrute": case "Abomination": return "Horizontal";
	            default: return null;
	        }
	    }

	    internal static string LibraryPosture(string id)=>id switch
		{
			"Hatchling" or "Abomination" or "Bjorn" or "Blob" or "BlobLava" or "Boar" or "Deer" or "GrizzlyBear_TW" or "Prowler_TW" or "Lox" or "Moose" or "SA_Crocodile" or "Seal" or "Seeker" or "SeekerBrute" or "Serpent" or "Shark_TW" or "Tick" or "Ulv" or "Unbjorn" or "Wolf"=> "Horizontal",
			"Barka" or "Draugr" or "Elaking" or "ElakingMole" or "Fenring" or "Goblin" or "GoblinBrute" or "GoblinShaman" or "Greydwarf" or "Greydwarf_Shaman" or "Greydwarf_Elite" or "Greyling" or "Neck" or "Skeleton" or "StoneGolem" or "Surtling" or "Troll"=> "Vertical",
			_=>null
		};
		internal static MountPlacement SavedFit(string id,bool previous=false)
		{
			if (LibraryPosture(id)==null) return null;
			var resource=(previous && id=="Barka"?"KratyrTaming.Legacy.":"KratyrTaming.Fits.")+id+".yaml";
			// ExpandMounts handles a bad individual fit without discarding the host's other saddles.
			using var input=new System.IO.StreamReader(typeof(Standalone).Assembly.GetManifestResourceStream(resource)
				?? throw new FormatException("Missing saddle preset "+resource));
			return MountDocument.Decode(input.ReadToEnd());
		}
		internal static MountPlacement AbominationFit()=>new MountPlacement {
			Posture="Horizontal", Bone="@spine1", Pose="native", MaxHeight=6f,
			Saddle=new[]{0f,.35f,.28f}, Scale=new[]{1.5f,1.5f,1.5f}, Seat=new[]{0f,.52f,.28f}, CargoRows=2
		};

		internal static string ExpandMounts(string source, IEnumerable<string> names, Func<string,string,MountPlacement> fit,
	        Action<string> warn,bool legacy=false,bool beforeBlobs=false,bool beforeElaking=false,bool beforeArchers=false,bool beforeLibrary=false)
	    {
	        var doc = MountDocument.Parse(source);
	        if (!doc.Enabled) return source;
	        bool prior=legacy || beforeBlobs || beforeElaking || beforeArchers || beforeLibrary;
			var stock=prior?null:MountDocument.Parse(MountDocument.Defaults());
			bool changed=false;
	        var inherited=new List<string>();
			// Only enumerate registered prefabs. Resolve every base before any of its variants.
			var candidates=names.Select(id=>(id,parent:prior?PriorParent(id):FitParent(id)))
				.Where(x=>!doc.Species.ContainsKey(x.id) || !prior && LibraryPosture(x.id)!=null)
				.Select(x=>(x.id,x.parent,style:prior?PriorPosture(x.id):LibraryPosture(x.parent??x.id)??PriorPosture(x.id)))
				.Where(x=>x.style!=null).OrderBy(x=>!prior && x.parent!=null).ThenBy(x=>x.id,StringComparer.Ordinal);
			foreach (var candidate in candidates)
	        {
				var (id,parent,posture)=candidate;
				if (legacy || beforeBlobs || beforeElaking || beforeArchers)
				{
					if (id=="Fenring_Cultist") continue;
					if (parent is "Goblin" or "Fenring") parent=null;
				}
				if ((legacy || beforeBlobs || beforeElaking) && id is "Elaking" or "ElakingMole") continue;
				if ((legacy || beforeBlobs) && (parent=="Blob" || id is "Blob" or "BlobLava" or "Barka")) continue;
				if (legacy && (parent=="Skeleton" || id=="Skeleton")) continue;
	            if (doc.Species.TryGetValue(id,out var existing) && (prior ||
					!stock.Species.TryGetValue(id,out var original) || MountDocument.Encode(existing)!=MountDocument.Encode(original))) continue;
	            try
				{
					if (!prior && parent!=null && parent!="Draugr" && parent!="Shark_TW" && !doc.Species.ContainsKey(parent)) continue;
					if (parent is "Skeleton" or "Blob" or "Goblin" or "Fenring" && !doc.Species.ContainsKey(parent)) continue;
					if (!legacy && parent!=null && doc.Species.TryGetValue(parent,out var basis))
					{
						if (basis.Posture is "Horizontal" or "Vertical")
						{
							inherited.Add(id);
						}
						continue;
					}
					if (doc.Species.Count>=256) continue;
					var profile=fit(id,posture);
					profile.CargoRows=2;
					doc.Species[id]=profile;
					changed=true;
				}
	            catch (FormatException ex) { warn(id + ": " + ex.Message); }
	        }
	        if (inherited.Count>0) doc.InheritedFits=inherited.ToArray();
	        if (!changed && inherited.Count==0) return source;
	        string effective = MountDocument.Encode(doc);
	        MountDocument.Parse(effective);
	        return effective;
	    }
	}
}
