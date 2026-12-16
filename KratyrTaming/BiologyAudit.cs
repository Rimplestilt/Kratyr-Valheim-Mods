using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Kratyr.Taming
{
    internal static class BiologyAudit
    {
        internal static string Export()
        {
            if(!Plugin.Ready || !ZNet.instance || !ZNet.instance.IsServer() || !ZNetScene.instance)
                return "Requires an active Kratyr Taming host world.";
            var text=new StringBuilder();
            void Row(params object[] columns) => text.AppendLine(string.Join("\t",columns.Select(v=>
                (Convert.ToString(v??"unknown",CultureInfo.InvariantCulture)??"unknown").Replace("\t"," ").Replace("\n"," ").Replace("\r"," "))));
            Row("Prefab","Instance","Family","Class","Source","Tame policy","Native seconds","Base seconds","Stars","Effective seconds","Remaining","Saved duration",
                "Trainer strength","Gate","Procreation","Offspring","Requested mode","Resolved route","Start policy","Reason","Sex rule","Check interval","Chance field","Love points",
                "Gestation","Lockout","Incubation","Growth","Maturity","Stage","Due world ticks","Cap","Population radius","Partner radius","Pregnancy rate","Fallback","Policy revision");
            void Write(GameObject prefab,Character live,ZDO d)
            {
                string id=prefab.name;
                int hash=id.GetStableHashCode();
                var obj=live?live.gameObject:prefab;
                var native=obj.GetComponent<Procreation>();
                var tame=obj.GetComponent<Tameable>();
                var original=prefab.GetComponent<Tameable>();
                SpeciesRegistry.TryGet(hash,out var profile);
                SpeciesRegistry.Biology.TryGetValue(hash,out var p);
                bool custom=p?.Custom==true;
                var child=custom?ZNetScene.instance.GetPrefab(p.Offspring):native?.m_offspring;
                var egg=child?child.GetComponent<EggGrow>():null;
                var young=egg?egg.m_grownPrefab:child;
                var growth=young?young.GetComponent<Growup>():null;
                float? seconds=profile?.Rules.DurationSeconds??original?.m_tamingTime;
                float? strength=d!=null?OffspringProviders.Trainer?.Invoke(d):null;
                float? total=live && seconds.HasValue?TamingTick.Duration(d,seconds.Value,live.GetLevel()):seconds;
                string gate=profile?.Rules.Policy=="deny"?"Disabled":"Inherited";
                if(tame && CreatureSetup.TryGet(tame,out var state)) gate=state.BlockReason(d)??"Open";
                if(live && !tame) gate="No tameable component";
                var denied=SpeciesRegistry.Mating.Denial(hash);
                string stage=d==null?null:BirthTransactions.Held(d)?"Lifecycle hold":LegacyGuard.Pregnancy(d)?"Legacy hold":d.GetString(Reproduction.Pregnancy).Length>0?"KT pregnancy":
                    d.GetLong(ZDOVars.s_pregnant)!=0?"Native pregnancy":obj.GetComponent<Growup>()?"Juvenile":"Adult";
                float? rate=custom?1f:d!=null && native?OffspringProviders.PregnancyRate?.Invoke(d):null;
                Row(id,d?.m_uid,p?.Group??id,d==null?(BreedingPolicy.Reviewed(id)?"Reviewed beast":"unknown"):OffspringProviders.BiologyClass?.Invoke(d),
                    live?"Loaded":"Definition",profile?.Rules.Policy??"inherit",original?.m_tamingTime,seconds,live?live.GetLevel()-1:null,
                    total*(1-.25f*(strength??0)),d!=null && d.GetFloat(ZDOVars.s_tameTimeLeft,-1)>=0?d.GetFloat(ZDOVars.s_tameTimeLeft):null,
                    d!=null && d.GetFloat(CreatureSetup.DurationKey)>0?d.GetFloat(CreatureSetup.DurationKey):null,strength,gate,(bool)native,
                    custom && p.Mode==BirthMode.EggLaying?ReproductionContent.Egg:child?.name,p?.Mode??BirthMode.Native,
                    denied??(custom?"KT "+p.Mode:"Native"),denied==null?"Conditional":"Denied",live?Reproduction.Describe(live,d):denied??"Requires eligible parents",
                    p?.Sex??SexMode.Unassigned,native?.m_updateInterval,native?.m_pregnancyChance,native?.m_requiredLovePoints,
                    custom?p.Mode==BirthMode.DirectOffspring?0:p.Gestation:native?.m_pregnancyDuration,custom?p.Interval:null,
                    custom?p.Mode==BirthMode.EggLaying?p.Incubation:null:egg?.m_growTime,custom?p.Growth:growth?.m_growTime,custom?p.Maturity:null,stage,
                    d!=null && d.GetLong(Reproduction.Due)>0?d.GetLong(Reproduction.Due):null,custom?p.Cap:native?.m_maxCreatures,
                    custom?p.Radius:native?.m_totalCheckRange,custom?p.Radius:native?.m_partnerCheckRange,rate,Plugin.Fallback,BreedingPolicy.Revision);
            }
            foreach(string id in ZNetScene.instance.GetPrefabNames().OrderBy(x=>x,StringComparer.Ordinal))
            {
                var prefab=ZNetScene.instance.GetPrefab(id);
                if(prefab && prefab.GetComponent<Character>() && !prefab.GetComponent<Player>()) Write(prefab,null,null);
            }
            foreach(var c in Character.GetAllCharacters())
            {
                if(!c || c is Player) continue;
                var d=c.GetComponent<ZNetView>()?.GetZDO();
                if(d==null) continue;
                var prefab=ZNetScene.instance.GetPrefab(d.GetPrefab());
                if(prefab) Write(prefab,c,d);
            }
            string path=Path.Combine(Plugin.DirectoryPath,"Biology.tsv");
            Plugin.WriteFile(path,text.ToString());
            return "Wrote "+path;
        }
    }
}
