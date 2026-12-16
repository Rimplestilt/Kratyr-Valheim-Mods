using System;
using System.Collections.Generic;
using Kratyr.Taming;

internal static class CoverageTests
{
    internal static void Run(Action<bool,string> check)
    {
        check(CoverageDraft.Family("Draugr_Elite_Variant_Blackblade")=="Draugr_Elite" &&
            CoverageDraft.Family("Skeleton_Swamps_noarcher_Variant_Thug")=="Skeleton" &&
            CoverageDraft.Family("GoblinArcher_Variant_Archer")=="Goblin","observed hostile families");
        foreach (string excludedName in new[]{"Skeleton_Friendly_Variant_Mage","Skeleton_aspect_Variant_Archer",
            "Goblin_Variant_Summoned","Goblin_Variant_Mage_Event","Draugr_sleeping","GoblinKing_Variant_Archer"})
            check(CoverageDraft.Family(excludedName)==null,"no automatic expansion of "+excludedName);
        check(PackReview.VariantOf("Draugr_Elite_Variant_Bruiser","Draugr_Elite") &&
            !PackReview.VariantOf("Draugr_Elite_Variant_Bruiser","Draugr") &&
            !PackReview.VariantOf("Goblin_Variant_Mage_Event","Goblin"),"separate variant rig families");
        var large = new System.Text.StringBuilder("schemaVersion: 1\ngroups:\n  clan:\n    taming:\n      policy: enable\n      wildFoods: [FishRaw]\n      maintenanceFoods: [FishRaw]\nspecies:\n");
        for(int i=0;i<700;i++) large.Append("  Model").Append(i).Append(":\n    groups: [clan]\n");
        var parsed = SpeciesDocument.Parse(large.ToString());
        check(parsed.Count==700 && ReferenceEquals(parsed["Model0"].WildFoods,parsed["Model699"].WildFoods),
            "large pack resolves shared diets once per group");
        var mountSet = new MountDocument { SchemaVersion=1, Species=new Dictionary<string,MountPlacement>() };
        for(int i=0;i<50;i++) mountSet.Species.Add("Draugr_Elite_Variant_Example"+i,new MountPlacement {
            Bone="@Spine_02",Posture="Vertical",CargoRows=0,Seat=new[]{0f,0f,-.4432654f} });
        var fits=MountDocument.Parse(MountDocument.Encode(mountSet));
        check(!fits.Enabled && fits.Species.Count==50,"disabled variant fit batch round trip");
        var bones = new[]{"Tail","spine2","Spine1"};
        check(PackReview.SelectBone(bones,true)=="Spine2" && PackReview.SelectBone(bones,false)=="Spine1" &&
            PackReview.SelectBone(new[]{"Spine1End","Pelvis"},false)==null,"ground fit posture and missing bones");
        var input = CoverageDraft.Expand("group_Default:\n  fedDuration: 50\ngroup_A:\n  tamingTime: 60\ngroup_B:\n  tamingTime: 90\n  consumeItems: FishRaw, FishRaw,Bread\nWolf, Mod_Wolf:\n  groups: A, B\n  requiredWorldKeys: defeated_eikthyr\n  fedDuration: 25\n");
        var output = new Dictionary<string,SpeciesEntry>();
        var excluded = new HashSet<string>{"Wolf"};
        string Add(string id,string ai="MonsterAI") => CoverageDraft.ConvertRule(id,input["Wolf"],ai,excluded,output);
        check(input.Count==2 && Add("Mod_Wolf")=="draft","modded legacy alias");
        var custom = new SpeciesEntry { Taming=new TamingRules { Policy="deny" } };
        var doc = new SpeciesDocument { SchemaVersion=1, Groups=new Dictionary<string,RuleGroup>{{"pack_Wolf",custom}},
            Species=new Dictionary<string,SpeciesEntry>{{"Wolf",custom}} };
        output.Add("Wolf",output["Mod_Wolf"]);
        CoverageDraft.Merge(doc,output,new Dictionary<string,string>{{"Mod_Wolf","Wolf"},{"Wolf","Wolf"}});
        check(doc.Species["Wolf"]==custom && doc.Groups["pack_Wolf"]==custom &&
            doc.Species["Mod_Wolf"].Groups[0]=="pack_Wolf_","existing policy and group win");
        output.Remove("Wolf");
        var rule=output["Mod_Wolf"].Taming;
        var copy=SpeciesDocument.Parse(PackReview.DietDraft("CustomBeast",rule))["CustomBeast"];
        check(copy.Policy=="enable" && copy.RequiredWorldKeys[0]=="defeated_eikthyr" && copy.WildFoods.Length==2 &&
            copy.FedSeconds==25 && copy.DurationSeconds==90,"manual diet draft preserves gates");
        check(PackReview.SafeName("Wild-Bear_TW") && !PackReview.SafeName("../Bad") && !PackReview.SafeName(""),"safe output filenames");
        var cache = new SpeciesRegistry.DietCache();
        var ids = new string[0];
        check(ReferenceEquals(cache.Resolve(ids,null),cache.Resolve(ids,null)) &&
            !ReferenceEquals(cache.Resolve(ids,null),new SpeciesRegistry.DietCache().Resolve(ids,null)),"per-pass diet reuse");
        check(rule.FedSeconds==25 && rule.DurationSeconds==90 && rule.RequiredWorldKeys[0]=="defeated_eikthyr" &&
            rule.MaintenanceFoods.Length==2 && rule.WildFoods[1]=="Bread","diet, gate and group precedence");
        check(Add("Wolf")=="excluded" && Add("SummonedWolf")=="excluded" && Add("Deer","AnimalAI")=="AI review" &&
            Add("Absent",null)=="missing" && output.Count==1,"excluded and unavailable creatures");
        input["Wolf"]["removeTameable"]="true";
        check(Add("Disabled")=="excluded","explicit removal");
        bool failed=false;
        try { CoverageDraft.Expand("Wolf:\n  groups: Missing\n"); } catch (FormatException) { failed=true; }
        check(failed,"unknown diet groups fail closed");
    }
}
