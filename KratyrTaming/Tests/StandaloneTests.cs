using System;
using System.IO;
using System.Linq;
using Kratyr.Taming;

internal static class StandaloneTests
{
    private const string Empty = "schemaVersion: 1\nspecies: {}\n";
    private static MountPlacement Stub(string id,string posture) => new MountPlacement {
        Posture=posture, Bone="@Spine2", Seat=new[]{0f,0f,-.456789f}, CargoRows=0
    };

    internal static void Run(Action<bool,string> check)
    {
        const string custom = "schemaVersion: 1\ngroups:\n  kratyr_Dead:\n    taming: {policy: deny}\nspecies:\n  Troll:\n    taming: {policy: deny}\n  Neck:\n    taming: {policy: enable, wildFoods: [Honey]}\n";
        string[] ids={"Neck","Troll","Greydwarf","Wolf","Greydwarf_Elite","Skeleton_Meadows_Variant_Archer",
            "Skeleton_Friendly_Variant_Archer","Skeleton_aspect","GoblinKing","GoblinShaman_Hildir","Unknown",
            "StoneGolem","Dverger","Goblin","Draugr_Elite_Variant_Bruiser","SeekerBrute","FenringMage_TW"};
        bool Accept(string name) => name!="Greydwarf_Elite";
        string text=Standalone.ExpandSpecies(custom,ids,Accept);
        var rules=SpeciesDocument.Parse(text,out var bio);
        check(new[]{"Bjorn","Wolf","Wolf_cub","Lox","Lox_Calf","Boar","Deer"}.All(id=>bio[id].ReadZephyrfitSex) &&
            !bio["Neck"].ReadZephyrfitSex,"standalone adopts only reviewed sex keys");
        SpeciesDocument.Parse(Standalone.ExpandSpecies("readKnownLegacySex: false\n"+Empty,ids,Accept),out var off);
        check(!off["Wolf"].ReadZephyrfitSex,"legacy read-through can be disabled");
        SpeciesDocument.Parse(Standalone.ExpandSpecies("schemaVersion: 1\nspecies:\n  Lox:\n    sex: {readZephyrfitSex: false}\n",ids,Accept),out var specific);
        check(!specific["Lox"].ReadZephyrfitSex && specific["Wolf"].ReadZephyrfitSex,"species read preference wins");
        check(rules["Troll"].Policy=="deny" && rules["Neck"].WildFoods.Single()=="Honey","standalone host override");
        check(rules.Keys.OrderBy(s=>s).SequenceEqual(new[]{"Neck","Troll","Greydwarf","Skeleton_Meadows_Variant_Archer",
            "StoneGolem","Goblin","Draugr_Elite_Variant_Bruiser","SeekerBrute","FenringMage_TW"}.OrderBy(s=>s)),"skip protected, unknown and preexisting tames");
        check(rules["Skeleton_Meadows_Variant_Archer"].Policy=="enable" &&
            rules["StoneGolem"].WildFoods.Contains("CopperOre"),"group conflict and common food pipeline");
        foreach (string id in new[]{"Greydwarf","Skeleton_Meadows_Variant_Archer","FenringMage_TW","Draugr_Elite_Variant_Bruiser","SeekerBrute","Goblin"})
            check(rules[id].MaintenanceFoods.SequenceEqual(Standalone.CampMeals.Split(',')) &&
                !rules[id].WildFoods.Contains("FishCooked"),"post-tame meals only "+id);
        foreach (string id in new[]{"Troll","Greyling","Draugr","Skeleton","Fenring","Seeker","Goblin","Charred_Melee","JotunWitch"})
        {
            var r=Standalone.Model(id);
            check(!r.WildFoods.Intersect(new[]{"RawMeat","NeckTail","DeerMeat"}).Any() &&
                r.WildFoods.Intersect(r.MaintenanceFoods).Any(),"cooked bait for "+id);
        }
        check(Standalone.Model("Bjorn").MaintenanceFoods.Contains("RawMeat") &&
            !Standalone.Model("StoneGolem").MaintenanceFoods.Contains("Sausages"),"preserve animal and mineral diets");
        var customDiet = SpeciesDocument.Parse(Standalone.ExpandSpecies(Empty.Replace("{}", "\n  Greydwarf:\n    taming: {policy: enable, wildFoods: [Honey], maintenanceFoods: [Carrot]}"),ids,Accept));
        check(customDiet["Greydwarf"].MaintenanceFoods.Single()=="Carrot","explicit maintenance overrides meals");
        check(Standalone.ExpandSpecies(custom,ids.Reverse(),Accept)==text,"stable host policy");
        string deny=Empty+"defaults:\n  taming: {policy: deny}\n";
        check(Standalone.ExpandSpecies(deny,ids,Accept)==deny,"global deny preserved");
        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(PassiveBrain).TypeHandle);
        check(typeof(PassiveBrain).IsSubclassOf(typeof(MonsterAI)),"passive native method delegates and command compatibility");
        var adults=new[]{"Bjorn","Goblin","Greydwarf","Greydwarf_Elite"};
        var migrated=SpeciesDocument.Parse(Standalone.ExpandSpecies(Empty,adults.Concat(new[]{"Wolf_cub","Lox_Calf"}),AcceptAll));
        bool AcceptAll(string name) => true;
        check(migrated.Count==4 && adults.All(id=>migrated[id].Policy=="enable" &&
            migrated[id].WildFoods.Length>0 && migrated[id].MaintenanceFoods.Length>0),"migrating adults get diets, native young keep growth");
        check(Standalone.Posture("Goblin")=="Vertical" && Standalone.Posture("Greydwarf")=="Vertical" &&
            Standalone.Posture("Wolf_cub")==null && Standalone.Posture("Lox_Calf")==null,"adult carriers only");
        var passive=SpeciesDocument.Parse(Standalone.ExpandSpecies(Empty,new[]{"Deer","Hare","Seal","Deer_White","Seal_Pup","Chicken","Wolf_cub","SA_BlueTurtle","SA_YellowTurtle"},Accept));
        check(passive.Count==5 && passive.Values.All(v=>v.PassiveAnimal),"only reviewed adult animal candidates");
        check(passive["Seal"].WildFoods.Single()=="FishRaw" && passive["Hare"].WildFoods.Contains("Carrot"),"passive species diets");
        check(Standalone.Posture("Deer")=="Horizontal" && Standalone.Posture("Hare")==null &&
            Standalone.Posture("Seal")==null,"no automatic small or aquatic riding");
        string rule="schemaVersion: 1\ndefaults: {taming: {policy: inherit, minimumSkill: 12}}\nspecies:\n  Mod_Alpaca:\n    passiveAnimal: true\n    dietPreset: Grazers\n    taming: {durationSeconds: 850}\n";
        var alpaca=SpeciesDocument.Parse(rule)["Mod_Alpaca"];
        check(alpaca.Policy=="enable" && alpaca.PassiveAnimal && alpaca.DurationSeconds==850 &&
            alpaca.MinimumSkill==12 && alpaca.WildFoods.Contains("Carrot"),"preset with host gate and species tuning");
        check(SpeciesDocument.Parse(rule.Replace("policy: inherit","policy: deny"))["Mod_Alpaca"].Policy=="deny","preset respects deny");
        bool unknown=false;
        try { SpeciesDocument.Parse(rule.Replace("Grazers","Typo")); } catch (FormatException) { unknown=true; }
        check(unknown,"unknown preset rejected");
        check(Standalone.Model("Grazers")==Standalone.Model("Deer") && Standalone.Model("Unknown")==null &&
            SpeciesDocument.Parse(PackReview.DietDraft("Mod_Alpaca",Standalone.Model("Deer"),true))["Mod_Alpaca"].PassiveAnimal,
            "diet draft supports unrelated passive mod without legacy inputs");
        var doc=MountDocument.Parse(MountDocument.Defaults());
        doc.Enabled=false;
		string disabled=MountDocument.Encode(doc);
        check(Standalone.ExpandMounts(disabled,ids,Stub,null)==disabled,"explicitly disabled mounts");
        doc.Enabled=true;
        doc.Species.Add("Goblin",new MountPlacement{ Bone="@Custom",Posture="Vertical" });
        int skipped=0;
        string mounts=Standalone.ExpandMounts(MountDocument.Encode(doc),ids,(id,posture)=>
            id=="StoneGolem" ? throw new FormatException("bad rig") : Stub(id,posture),message=>skipped++);
        var fitted=MountDocument.Parse(mounts);
        check(fitted.Species["Goblin"].Bone=="@Custom" && !fitted.Species.ContainsKey("StoneGolem") && skipped==1,
            "custom fit wins and unsupported rig skipped");
        check(fitted.Species["SeekerBrute"].Posture=="Horizontal" &&
            fitted.Species["Draugr_Elite_Variant_Bruiser"].Posture=="Vertical","mount posture inherited, fit independent");
        for(int i=0;i<240;i++) doc.Species.Add("Test"+i,Stub("","Vertical"));
        check(MountDocument.Parse(MountDocument.Encode(doc)).Species.Count==247,"large edited mount file");
        for(int i=240;i<250;i++) doc.Species.Add("Test"+i,Stub("","Vertical"));
        bool refused=false;
        try { MountDocument.Parse(MountDocument.Encode(doc)); } catch(FormatException) { refused=true; }
        check(refused,"mount cap enforced");
        check(!typeof(Standalone).Assembly.GetReferencedAssemblies().Any(a =>
            a.Name.IndexOf("zephyr",StringComparison.OrdinalIgnoreCase)>=0 ||
            a.Name.IndexOf("letmetame",StringComparison.OrdinalIgnoreCase)>=0),"no legacy assembly reference");
    }

    // Optional regression fixture only. The host never loads these historical reports.
    internal static void Rigs(string be)
    {
        var folder=Path.Combine(be,"KratyrTaming-reports","0.6.4","pack");
        var doc=MountDocument.Parse(MountDocument.Defaults());
        doc.Enabled=true;
        string original=MountDocument.Encode(doc);
        foreach (string path in Directory.GetFiles(folder,"Mounts*.review.yaml"))
            foreach (var pair in MountDocument.Parse(File.ReadAllText(path)).Species)
                doc.Species.Add(pair.Key,pair.Value);
        string expanded=MountDocument.Encode(doc);
        var parsed=MountDocument.Parse(expanded);
        if (parsed.Species.Count!=134) throw new Exception("Missing captured profiles.");
        var change=parsed.Species["Goblin"];
        change.Seat[1]+=.05f;
        var live=MountDocument.Parse(MountSettings.WithOverride(expanded,"Goblin",change));
        var saved=MountDocument.Parse(MountSettings.WithOverride(original,"Goblin",change));
        if (live.Species.Count!=134 || saved.Species.Count!=7 || saved.Species["Goblin"].Seat[1]!=change.Seat[1])
            throw new Exception("Placement edit was not isolated.");
        System.Console.WriteLine($"Captured rigs: {live.Species.Count} accepted, {expanded.Length} characters. Six defaults plus one edited profile persisted in memory.");
    }

    internal static void Replay(string be)
    {
        // Deliberately read only column one. No legacy configs, migration outputs or component assumptions.
        var names=File.ReadLines(Path.Combine(be,"config","KratyrTaming","SpeciesCatalog.tsv"))
            .Skip(1).Select(line=>line.Split('\t')[0]).ToArray();
        string source=Standalone.ExpandSpecies(Empty,names,id=>true);
        var rules=SpeciesDocument.Parse(source);
        var defaults=MountDocument.Parse(MountDocument.Defaults());
        defaults.Enabled=true;
        string mounts=Standalone.ExpandMounts(MountDocument.Encode(defaults),names,Stub,
            warning=>throw new Exception(warning));
        var fitted=MountDocument.Parse(mounts);
        if (rules.Values.Any(r=>r.WildFoods.Length==0 || r.MaintenanceFoods.Length==0)) throw new Exception("empty diet");
        System.Console.WriteLine($"{names.Length} prefab names, {rules.Count} diet matches, {fitted.Species.Count} mount entries with simulated rigs. YAML lengths {source.Length} and {mounts.Length}.");
    }
}
