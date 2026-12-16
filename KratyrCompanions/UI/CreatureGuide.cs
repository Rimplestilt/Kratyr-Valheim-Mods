using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
    internal static partial class CompanionMenu
    {
        private const string AttackSection="Base attacks before modifiers", TraitsSection="Possible traits", MountSection="Mount stats   /   Base to trained";
        private sealed class FamilyPage
        {
            internal readonly List<GameObject> Forms=new();
            internal int Selected;
            internal bool Expanded;
            internal string[] Details;
            internal readonly HashSet<string> Collapsed=new() { AttackSection, TraitsSection };
        }
        private static readonly Dictionary<string,FamilyPage> families=new();
        private static readonly TemperamentProfiles standardTemperament=new("");
        private static Func<string,string[]> speciesReader;
        private static Func<string,string> familyReader;

        private static void BuildDiscoveries()
        {
            families.Clear();
            Handbook.Articles=Handbook.Base;
            var p=Player.m_localPlayer;
            if(!p || !ZNetScene.instance) return;
            try
            {
                if(speciesReader==null)
                {
                    var type=Type.GetType("Kratyr.Taming.SpeciesGuide, KratyrTaming",false);
                    if(type!=null)
                    {
                        speciesReader=(Func<string,string[]>)Delegate.CreateDelegate(typeof(Func<string,string[]>),type.GetMethod("Describe"));
                        familyReader=(Func<string,string>)Delegate.CreateDelegate(typeof(Func<string,string>),type.GetMethod("Family"));
                    }
                }
                var known=new HashSet<int>(Discoveries.For(p));
                var record=Chronicle.Record(p);
                if(record!=null) known.UnionWith(record.TamedSpecies());
                foreach(int hash in known)
                {
                    var obj=ZNetScene.instance.GetPrefab(hash);
                    if(!obj || !obj.TryGetComponent<Character>(out var c) || c is Player) continue;
                    var id=obj.name;
                    int sep=id.IndexOf("_Variant_",StringComparison.OrdinalIgnoreCase);
                    string root=sep>0?id.Substring(0,sep):id;
                    if(root.StartsWith("Skeleton",StringComparison.OrdinalIgnoreCase)) root="Skeleton";
                    else if(root.StartsWith("Draugr",StringComparison.OrdinalIgnoreCase)) root="Draugr";
                    else if(familyReader!=null && sep<0) root=familyReader(root)??root;
                    if(!families.TryGetValue(root,out var family)) families[root]=family=new FamilyPage();
                    family.Forms.Add(obj);
                }
                var result=new List<GuideArticle>(Handbook.Base);
                const string section="Creature stats";
                result.Add(new GuideArticle("field.index",section,"Creature discoveries","Field journal",
                    "Kill or personally tame a creature to add it here. Open a family to compare the variants you have discovered.",
                    "Discovered families",families.Count.ToString(),"bestiary","stats.health traits.index taming.start"));
                foreach(var pair in families.OrderBy(k=>k.Key))
                {
                    var forms=pair.Value.Forms;
                    forms.Sort((a,b)=>string.CompareOrdinal(a.name,b.name));
                    pair.Value.Selected=Math.Max(0,forms.FindIndex(o=>o.name==pair.Key));
                    var names=string.Join(" ",forms.Select(o=>o.name+" "+Localization.instance.Localize(o.GetComponent<Character>().m_name)));
                    var primary=forms[pair.Value.Selected];
                    string title=primary.name==pair.Key?Localization.instance.Localize(primary.GetComponent<Character>().m_name):pair.Key;
                    if(string.IsNullOrEmpty(title) || title.StartsWith("[")) title=pair.Key;
                    result.Add(new GuideArticle("species."+pair.Key,section,title,"","","","",names,"field.index stats.health traits.index ride.gear"));
                }
                Handbook.Articles=result.ToArray();
            }
            catch(Exception ex){Plugin.ReportFault("Guide discoveries",ex);}
        }

        private static void DrawSpecies(GuideArticle page)
        {
            var family=families[page.Id.Substring(8)];
            if(family.Forms.Count>1)
            {
                if(GUILayout.Button((family.Expanded?"-  ":"+  ")+"Variants ("+family.Forms.Count+")",buttonStyle))
                    queuedAction=()=>family.Expanded=!family.Expanded;
                if(family.Expanded)
                    for(int i=0;i<family.Forms.Count;i++)
                    {
                        int index=i;
                        if(GuideButton(family.Forms[i].name,i==family.Selected?activeRowStyle:rowStyle))
                            queuedAction=()=>{family.Selected=index;family.Details=null;family.Expanded=false;guideBody=Vector2.zero;};
                    }
            }
            if(family.Details==null)
            {
                try {family.Details=DescribeSpecies(family.Forms[family.Selected]);}
                catch(Exception e){Plugin.ReportFault("Species details",e);family.Details=new[]{"Unavailable","The creature data could not be read."};}
            }
            for(int i=0;i<family.Details.Length;i+=2)
            {
                var heading=family.Details[i];
                if(heading is AttackSection or TraitsSection or MountSection)
                {
                    bool folded=family.Collapsed.Contains(heading);
                    if(GuideButton((folded?"+  ":"-  ")+heading,rowStyle,true))
                        queuedAction=()=>{ if(folded) family.Collapsed.Remove(heading); else family.Collapsed.Add(heading); };
                    if(folded) continue;
                }
                else GuideLabel(family.Details[i],sectionStyle);
                GuideLabel(family.Details[i+1],labelStyle);
                GUILayout.Space(10);
            }
        }

        private static string[] DescribeSpecies(GameObject obj)
        {
            var c=obj.GetComponent<Character>();
            string id=obj.name;
            var info=speciesReader?.Invoke(id)??new[]{id,"","","","0"};
            var attacks=new List<string>();
            var mods=c.m_damageModifiers;
            string defenses=$"Blunt {mods.m_blunt}    Slash {mods.m_slash}    Pierce {mods.m_pierce}\n"+
                $"Fire {mods.m_fire}    Frost {mods.m_frost}    Lightning {mods.m_lightning}\n"+
                $"Poison {mods.m_poison}    Spirit {mods.m_spirit}";
            if(c is Humanoid h)
                foreach(var weapon in (h.m_defaultItems??Array.Empty<GameObject>()).Concat(h.m_randomWeapon??Array.Empty<GameObject>()).Distinct())
                    if(weapon && weapon.TryGetComponent<ItemDrop>(out var item))
                    {
                        var d=item.m_itemData.m_shared.m_damages;
                        float damage=d.GetTotalDamage();
                        if(damage<=0) continue;
                        var types=new List<string>();
                        void Part(float n,string channel) {if(n>0) types.Add($"{n:0.#} {channel}");}
                        Part(d.m_blunt,"blunt"); Part(d.m_slash,"slash"); Part(d.m_pierce,"pierce");
                        Part(d.m_fire,"fire"); Part(d.m_frost,"frost"); Part(d.m_lightning,"lightning");
                        Part(d.m_poison,"poison"); Part(d.m_spirit,"spirit");
                        attacks.Add(weapon.name+"   "+damage.ToString("0.#")+(types.Count>0?"   ("+string.Join(", ",types)+")":""));
                    }
            string diet="";
            var foods=obj.GetComponent<MonsterAI>()?.m_consumeItems;
            if(foods!=null) diet=string.Join(", ",foods.Where(i=>i).Select(i=>Localization.instance.Localize(i.m_itemData.m_shared.m_name)).Distinct());
            string Food(string list)=>list!=""?list:diet!=""?diet:"No recorded diet";
            string wild=Food(info[1]),tame=Food(info[2]);
            var profile=(TamedProgression.Foundation??standardTemperament).Resolve(id,false,false);
            var capabilities=info[2]!="" || diet!=""?TemperamentCapabilities.Eats:TemperamentCapabilities.None;
            var samples=Enumerable.Range(1,256).Select(i=>TemperamentProfiles.Generate(197,(uint)i,profile,capabilities)).ToArray();
            string common=string.Join(", ",samples.GroupBy(t=>t.Primary).OrderByDescending(g=>g.Count()).Take(3).Select(g=>g.Key.ToString()));
            var axes=samples.Select(t=>t.Personality).ToArray();
            string average=$"Aggression {axes.Average(t=>t.Aggression):0}    Courage {axes.Average(t=>t.Courage):0}    Curiosity {axes.Average(t=>t.Curiosity):0}\n"+
                $"Sociability {axes.Average(t=>t.Sociability):0}    Energy {axes.Average(t=>t.Energy):0}    Volatility {axes.Average(t=>t.Volatility):0}\n"+
                $"Independence {axes.Average(t=>t.Independence):0}    Patience {axes.Average(t=>t.Patience):0}    Sensitivity {axes.Average(t=>t.Sensitivity):0}";
            var settings=CreatureTraining.Settings;
            var body=settings.Expansion?TraitBody.Expansion|TraitBody.Tame|(TraitBody)int.Parse(info[4]):TraitBody.None;
            var pool=CreatureTraits.Pool(settings.TamePool,id,CreatureTraining.MountedSpecies(id),settings.MobilityTraits,settings.Amphibious,body,settings.ExpansionIds);
            string traits=string.Join(", ",pool.Where(t=>t.Weight(id)==100).Select(t=>t.Name));
            string rare=string.Join(", ",pool.Where(t=>t.Weight(id)<100).Select(t=>t.Name));
            if(rare!="") traits+="\nLess likely   "+rare;
            if(id=="Boar") traits+="\nSpecies perk   Strong Nose (when enabled)";
            if(id=="Neck" || id=="BMP_NeckFriendly") traits+="\nSpecies perk   Water Lover (when enabled)";
            return new[]{
                Localization.instance.Localize(c.m_name)+"   /   "+id,
                $"Base HP   {c.m_health:0.#}     Walk   {c.m_speed:0.##} m/s     Run   {c.m_runSpeed:0.##} m/s     Swim   {c.m_swimSpeed:0.##} m/s",
                "Base resistances",defenses,
                AttackSection,attacks.Count==0?"No direct attack data":string.Join("\n",attacks),
                "Food",wild==tame?wild:"Taming   "+wild+"\nOnce tame   "+tame,
                "Typical personalities   /   "+common,"Estimated averages out of 100 (256 adults)\n"+average,
                TraitsSection,traits==""?"No standard rolls recorded":traits,
                MountSection,info[3]==""?"No active riding profile":info[3]};
        }
    }
}
