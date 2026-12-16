using System.Linq;
using UnityEngine;

namespace Kratyr.Taming
{
    // Plain strings keep the optional Companions bridge independent of KT types.
    public static class SpeciesGuide
    {
        public static string Family(string id)=>Standalone.Family(id)??id;
        public static string[] Describe(string id)
        {
            var result=new[]{Standalone.FitParent(id)??Standalone.Family(id)??id,"","","","0"};
            if(SpeciesRegistry.TryGet(id.GetStableHashCode(),out var diet))
            {
                string Food(System.Collections.Generic.List<ItemDrop> items)=>items==null?"":string.Join(", ",items.Where(i=>i).Select(i=>Localization.instance.Localize(i.m_itemData.m_shared.m_name)).Distinct());
                result[1]=Food(diet.Wild);
                result[2]=Food(diet.Maintenance);
            }
            var doc=MountRuntime.Policy;
            if(doc?.Enabled!=true) return result;
            var obj=ZNetScene.instance.GetPrefab(id);
            if(!obj || obj.GetComponent<Growup>() || !obj.TryGetComponent<Character>(out var c) || c.m_flying || !obj.TryGetComponent<MonsterAI>(out var ai) || ai.m_randomFly) return result;
            var tame=obj.GetComponent<Tameable>();
            bool native=tame && tame.m_saddle && !(id=="Lox" && MountSettings.CustomLox);
            if(!doc.Species.TryGetValue(id,out var fit) && !native) return result;
            var s=RideStats.Resolve(doc,id,fit?.Posture??"Horizontal");
            var v=doc.Riding.Reviewed(id);
            int flags=1;
            if(!native && fit?.CargoRows>0 && doc.Riding.CarryStrength) flags|=2;
            if(s.Steps>0) flags|=16;
            if(tame) flags|=32;
            if(doc.Riding.FallDamage) flags|=4;
            if(doc.Riding.PreserveMomentum) flags|=2048;
            var move=RideMobility.Species(id);
            if((v?.HopHigh??move.JumpHeight)>0) flags|=64;
            if((v?.Swim??move.SwimSpeed)>0) flags|=8|128;
            result[4]=flags.ToString();
            var text=(native?"Native saddle":fit.Posture+" seat")+"   /   Ungeared, neutral rolls";
            string Pair(float? start,float? end)=>end.HasValue?$"{start:0.##} to {end:0.##}":$"{start:0.##}";
            text+=$"\nJog   {Pair(s.Jog,v?.JogEnd)} m/s     Sprint   {Pair(s.Sprint,v?.SprintEnd)} m/s";
            text+=$"\nTurn   {Pair(s.Turn,v?.TurnEnd)} deg/s     Response   {Pair(s.Response,v?.ResponseEnd)} /s";
            text+=$"\nSprint turn   {s.Turn*.85f:0.##} deg/s";
            text+=$"\nAcceleration   {Pair(s.Acceleration,v?.AccelEnd)} m/s2     Braking   {s.Brake:0.##} m/s2";
            text+=$"\nClimb   {s.Climb:0.#} degrees     Footstep volume   {s.Steps:P0}";
            if(v!=null)
            {
                text+=$"\nJump   {(v.HopLow+v.HopHigh)/2:0.##} m average ({v.HopLow:0.##} to {v.HopHigh:0.##})     Cost   {v.CostLow:0.#} to {v.CostHigh:0.#}%";
                text+=$"\nLaunch   {v.Air:0.##} m/s     Reach cap   {v.Reach:0.##} m";
                text+=$"\nSwim   {v.Swim:0.##} m/s     Water acceleration   {v.WaterAccel:0.##}x";
                text+=$"\nStamina per second   Sprint {1/v.RunSeconds:P1}     Swim {1/v.SwimSeconds:P1}     Fed refill {v.RefillSeconds:0.#} s";
                text+=$"\nDrowning   {v.Drown:P1} HP per tick     Rider protection   {v.CoverLow:0.#} to {v.CoverHigh:0.#}%";
            }
            else text+=$"\nJump   {move.JumpHeight:0.##} m     Swim   {move.SwimSpeed:0.##} m/s";
            result[3]=text;
            return result;
        }
    }
}
