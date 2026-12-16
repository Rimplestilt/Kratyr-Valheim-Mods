using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Taming
{
    internal sealed class BreedingPolicy
    {
        internal const string Revision="beasts-1";
        internal const string Blocked="Nonbreeding species", Missing="Missing juvenile route";
        private readonly Dictionary<int,string> routes=new();
        internal string Signature {get;}
        internal static bool Reviewed(string name) => name is "Boar" or "Wolf" or "Lox" or "Asksvin" or "Hen" or "Neck";
        internal static bool CustomAllowed(string name,string adult) => Reviewed(name) && name==adult;
        internal BreedingPolicy(Dictionary<int,BiologyProfile> biology)
        {
            string signature=Revision;
            foreach(string name in new[]{"Boar","Wolf","Lox","Asksvin","Hen","Neck"})
            {
                var prefab=ZNetScene.instance.GetPrefab(name);
                if(!prefab || prefab.name!=name || !prefab.TryGetComponent<Character>(out var c) ||
                   c.m_boss || c is Player || prefab.GetComponent<Growup>()) continue;
                int hash=name.GetStableHashCode();
                biology.TryGetValue(hash,out var p);
                string route=Missing;
                if(p?.Mode==BirthMode.Disabled) route="Disabled by host";
                else if(p?.Custom==true)
                {
                    // ReproductionContent.Validate already verified juvenile -> adult.
                    if(CustomAllowed(name,p.Adult)) route=p.Offspring;
                }
                else if(name!="Neck" && prefab.TryGetComponent<Procreation>(out var native) &&
                        prefab.GetComponent<Tameable>() && Verified(native,prefab)) route=native.m_offspring.name;
                routes.Add(hash,route);
                signature+="|"+name+"="+route;
            }
            Signature=signature;
        }

        private static bool Verified(Procreation native,GameObject adult)
        {
            var young=native.m_offspring;
            if(!young || native.m_seperatePartner && native.m_seperatePartner!=adult) return false;
            if(young.TryGetComponent<EggGrow>(out var egg)) young=egg.m_grownPrefab;
            if(!young || !young.TryGetComponent<Growup>(out var grow) || grow.m_grownPrefab!=adult) return false;
            if(grow.m_altGrownPrefabs!=null)
                foreach(var alt in grow.m_altGrownPrefabs)
                    if(alt.m_prefab && alt.m_prefab!=adult) return false;
            return !native.m_noPartnerOffspring || adult.name=="Hen" && native.m_noPartnerOffspring.GetComponent<ItemDrop>() &&
                !native.m_noPartnerOffspring.GetComponent<Character>() && !native.m_noPartnerOffspring.GetComponent<EggGrow>();
        }
        internal string Denial(int id)
        {
            if(!routes.TryGetValue(id,out var value)) return Blocked;
            return value is Missing or "Disabled by host" ? value : null;
        }
        internal static string Veto(Character c,ZDO d)
        {
            if(!c || d==null || !Plugin.Ready) return "Unavailable";
            if(SpeciesRegistry.Mating==null) return "Unavailable";
            string denial=SpeciesRegistry.Mating.Denial(d.GetPrefab());
            if(denial!=null) return denial;
            if(!c.IsTamed()) return "Wild";
            if(c.IsDead() || c.GetComponent<Growup>() || !BiologyRuntime.Safe(c,d,d.GetPrefab()=="Hen".GetStableHashCode())) return "Not a natural adult";
            if(OffspringProviders.BreedingPaused(d)) return "Paused";
            if(!OffspringProviders.CanBreed(d)) return "Companion restriction";
            return null;
        }
    }
}
