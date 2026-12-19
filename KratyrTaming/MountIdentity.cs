using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Taming
{
    // Only the riding layer translates companion forms. Never authorize breeding,
    // growth, food or taming by treating a construct or summon as a wild animal.
    internal static class MountIdentity
    {
        internal const string BearSummon="BMP_BjornFriendly";
        internal const string DrakeSummon="BMP_HatchlingFriendly";

        // Only the equipment geometry differs. Keep Bjorn for handling, rolls and training.
        internal static string FitKey(string prefab,string species,MountDocument policy) =>
            prefab==BearSummon && species=="Bjorn" && policy?.Species.ContainsKey(BearSummon)==true
                ? BearSummon : species;

        internal static MountPlacement BearPlacement() => new MountPlacement {
            Bone="Visual/Armature/Root/CoG", Pose="native",
            Saddle=new[]{0f,.67f,.1800005f}, Rotation=new[]{-7f,0f,0f},
            Scale=new[]{1.6f,1f,1.2f}, Seat=new[]{0f,.8607848f,.6260745f},
            SeatRotation=new[]{-7f,0f,0f}, Exit=new[]{2.2f,0f,0f}
        };

        internal static string Counterpart(string prefab,string source,MountDocument policy)
        {
            if (source==null) return prefab;
            if (source.Length==0) return "";
            if (prefab==BearSummon && source=="Bjorn") return source;
            if (source!=prefab) return policy?.Species.ContainsKey(prefab)==true ? prefab : source;
            if (policy?.SummonSources!=null && policy.SummonSources.TryGetValue(prefab,out var exact)) return exact;
            return prefab switch
            {
                "BMP_BjornFriendly"=>"Bjorn", "BMP_AsksvinFriendly"=>"Asksvin",
                DrakeSummon=>"Hatchling",
                "BMP_SeekerBruteFriendly"=>"SeekerBrute", "BMP_CultistFriendly"=>"FenringMage",
                "BMP_CharredMeleeFriendly"=>"Charred_Melee", "BMP_CharredRangeFriendly"=>"Charred_Archer",
                "BMP_NeckFriendly"=>"Neck", "BMP_VileFriendly"=>"Vile",
                _=>prefab
            };
        }
        internal static string Species(string prefab,ZDO d) =>
            Counterpart(prefab,MountAccess.ManagedSource?.Invoke(d),MountRuntime.Policy);
        internal static bool Managed(ZDO d) => !string.IsNullOrEmpty(MountAccess.ManagedSource?.Invoke(d));
        internal static bool Domesticated(ZDO d) => d!=null && (d.GetBool(ZDOVars.s_tamed) || Managed(d));
        internal static bool Safe(Character c,ZDO d) =>
            c && c is not Player && d!=null && !c.m_boss && string.IsNullOrEmpty(c.m_bossEvent) &&
            !d.GetBool(ZDOVars.s_eventCreature) && (BiologyRuntime.Safe(c,d) || Managed(d));

        // A golem has no Tameable and must never be tagged as tamed. Adapt only
        // the saddle's own eligibility and hunger reads for a registered controller.
        [HarmonyPatch]
        internal static class Controller
        {
            [HarmonyTargetMethods]
            internal static IEnumerable<MethodBase> Targets()
            {
                foreach(var method in new[]{"FixedUpdate","UpdateRiding","UpdateStamina"})
                    yield return AccessTools.DeclaredMethod(typeof(Sadle),method);
            }
            private static bool RidingBody(Character c,Sadle saddle) => c.IsTamed() ||
                MountRuntime.Controllers.TryGetValue(saddle,out var m) && m.Body==c && Managed(m.Data);
            private static bool Hungry(Tameable tame) => tame && tame.IsHungry();
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var tamed=AccessTools.Method(typeof(Character),nameof(Character.IsTamed));
                var hungry=AccessTools.Method(typeof(Tameable),nameof(Tameable.IsHungry));
                foreach(var op in instructions)
                {
                    if (op.Calls(tamed))
                    {
                        yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(op);
                        op.opcode=OpCodes.Call; op.operand=AccessTools.Method(typeof(Controller),nameof(RidingBody));
                    }
                    else if (op.Calls(hungry))
                    {
                        op.opcode=OpCodes.Call; op.operand=AccessTools.Method(typeof(Controller),nameof(Hungry));
                    }
                    yield return op;
                }
            }
        }
    }
}
