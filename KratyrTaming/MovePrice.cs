using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Kratyr.Taming
{
    // Immutable move identity. Only the price depends on the rider and training.
    internal sealed class MovePrice
    {
        private sealed class Sheet
        {
            internal readonly Dictionary<string,float> Items=new(StringComparer.OrdinalIgnoreCase);
            internal readonly Dictionary<string,float> Roles=new(StringComparer.OrdinalIgnoreCase);
            internal float Median;
        }
        private static readonly Dictionary<string,Sheet> prices=new(StringComparer.OrdinalIgnoreCase);
        static MovePrice()
        {
            using var file=new StreamReader(typeof(MovePrice).Assembly.GetManifestResourceStream("KratyrTaming.AttackCosts.csv"));
            while (file.ReadLine() is string line)
            {
                var r=line.Split(',');
                if (!prices.TryGetValue(r[0],out var sheet)) prices[r[0]]=sheet=new Sheet();
                bool item=r[1].Length>0;
                (item?sheet.Items:sheet.Roles).Add(item?r[1]:r[2],float.Parse(r[3],CultureInfo.InvariantCulture)/100);
            }
            foreach (var pair in prices)
            {
                var sheet=pair.Value;
                var list=sheet.Items.Concat(sheet.Roles).Where(x=>!UtilityName(x.Key.ToLowerInvariant())).Select(x=>x.Value).OrderBy(x=>x).ToArray();
                sheet.Median=pair.Key=="Troll"?.50f:(list[(list.Length-1)/2]+list[list.Length/2])/2;
            }
        }
        internal readonly string Key,Rule,Weapon,Source,Animation;
        internal readonly bool Utility,Volley,Sky,Free;
        internal readonly float Base;
        internal static bool ValidKey(string key)
        {
            if (string.IsNullOrEmpty(key) || key.Length>512) return false;
            var p=key.Split('/');
            return p.Length==5 && p.All(x=>!string.IsNullOrWhiteSpace(x)) && p[1] is "S" or "P" && p[4] is "air" or "ground";
        }
        private static bool UtilityName(string text)=>text.Contains("taunt") || text.Contains("heal") || text.Contains("utility");
        // Off-mount book previews prefer the last selected move still present in this loadout.
        internal static MovePrice Remembered(Humanoid creature,ZDO data,string species,string prefab,bool air)
        {
            string saved=data.GetString(MountedControls.SelectionKey(air));
            if (string.IsNullOrEmpty(saved) || creature.GetInventory()==null) return null;
            bool alternate=saved.StartsWith("S/",StringComparison.Ordinal);
            foreach(var item in creature.GetInventory().GetAllItems())
            {
                var shared=item?.m_shared;
                var attack=alternate?shared?.m_secondaryAttack:shared?.m_attack;
                if (string.IsNullOrEmpty(attack?.m_attackAnimation) || !MountedControls.Available(species,attack.m_attackAnimation,air) ||
                    MountedControls.AttackId((item,alternate))!=saved) continue;
                return new MovePrice(species,prefab,item.m_dropPrefab?.name??shared.m_name,alternate,attack.m_attackAnimation,air,RideBridge.Rules);
            }
            return null;
        }
        internal static MovePrice From(GroundMount m,ItemDrop.ItemData item,bool secondary,bool air)
        {
            var data=item.m_shared;
            var attack=secondary?data.m_secondaryAttack:data.m_attack;
            return new MovePrice(m.Species,m.prefabName,item.m_dropPrefab?.name??data.m_name,secondary,attack.m_attackAnimation,air,RideBridge.Rules);
        }
        internal MovePrice(string species,string prefab,string weapon,bool secondary,string anim,bool air,RidingPolicy rules)
        {
            Weapon=weapon;
            Animation=anim;
            Source=weapon==null?"":RideBridge.SourceWeapon?.Invoke(weapon)??weapon;
            string id=string.IsNullOrEmpty(prefab)?species:prefab;
            Key=id+"/"+MountedControls.AttackId(weapon,secondary,anim)+(air?"/air":"/ground");
            Free=rules.FreeMountAttacks;
            string text=((Source.StartsWith("$")?"":Source)+" "+anim).ToLowerInvariant();
            Utility=UtilityName(text);
            bool volley=species=="Hatchling" && air && !secondary && (text.Contains("cold") || text.Contains("frost") || text.Contains("spit") ||
                text.Contains("iceball") || Source.Equals("Hatchling_attack",StringComparison.OrdinalIgnoreCase) || Source.Equals("drake_attack",StringComparison.OrdinalIgnoreCase));
            Sky=volley || air && species=="Seeker" && anim=="attack_flyingslam";
            if (rules.AttackPrices.TryGetValue(Key,out float percent)) { Base=percent/100; Rule="host"; return; }
            if (volley) { Base=prices["Hatchling"].Roles["frost volley"]; Volley=true; Rule="frost volley"; return; }
            string family=prices.ContainsKey(id)?id:prices.ContainsKey(species)?species:
                id.StartsWith("KC_Construct_",StringComparison.Ordinal)?id.Substring("KC_Construct_".Length):Standalone.StatFamily(species);
            if (family!=null && prices.TryGetValue(family,out var sheet) && family!="Hatchling")
            {
                // The Seeker's slam is state-specific even when a mod reuses a ground weapon.
                if (Sky) { Base=sheet.Items["attack_flyingslam"]; Rule="airborne slam"; return; }
                if (sheet.Items.TryGetValue(Source,out float value) || family!="Seeker" && anim!=null && sheet.Items.TryGetValue(anim,out value))
                {
                    Base=value; Rule=Source!=Weapon?"clone source":family==id?"sheet":"family "+family; return;
                }
                if (family=="Troll" && text.Contains("slam")) { Base=.60f; Rule="Troll slam"; return; }
                if (MountedControls.Bear(family) || family=="Unbjorn")
                {
                    string move=text.Contains("double") || text.Contains("combo")?"swipe_combo":text.Contains("bite")?"bite":
                        text.Contains("claw")?"claws":text.Contains("swipe_l")?"swipe_l":text.Contains("swipe_r")?"swipe_r":null;
                    if (move!=null) { Base=sheet.Items[(family=="Unbjorn"?"unbjorn_":"bjorn_")+move]; Rule="bear animation"; return; }
                }
                foreach (var row in sheet.Roles)
                    if (text.Contains(row.Key.Replace(" ","")) || text.Contains(row.Key.Replace(" ","_")) ||
                        row.Key=="shot" && (text.Contains("bow") || text.Contains("shoot")))
                    { Base=row.Value; Rule="role "+row.Key; return; }
                if (!Utility) { Base=sheet.Median; Rule="fallback median "+family; return; }
            }
            string role=Utility?"utility":text.Contains("combo") || text.Contains("aoe") || text.Contains("slam")?"area or full combo":
                text.Contains("heavy")?"heavy":text.Contains("quick")?"quick":text.Contains("shot") || text.Contains("bow")?"shot":"standard";
            Base=prices["Unmapped"].Roles[role]; Rule="fallback "+role;
        }
        internal float Quote(RidingResult result,float basis,float discount)
        {
            if (Free) return 0;
            if (!(basis>0) || !(discount>0)) return -1;
            float price=Volley && result?.Volley>0 ? result.Volley : Base*(result?.AttackFactor??1);
            float value=basis*price*discount*(Sky?result?.Air?.AttackFactor??1:1);
            return value>0 && !float.IsInfinity(value)?value:-1;
        }
        internal float Power(float available,float quote) =>
            !(available>0)?0:Free?1:Utility && available<quote?0:RidingResult.AttackScale(available,quote);
    }
}
