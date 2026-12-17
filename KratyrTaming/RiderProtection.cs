using System;
using HarmonyLib;

namespace Kratyr.Taming
{
    internal readonly struct RiderProtection
    {
        internal readonly float Minimum, Maximum, Base, Individual, GuardBonus, FortitudeBonus, IngenuityBonus, Value;
        internal RiderProtection(string id, string family, RideStats stats, RidingPolicy policy, float roll, float guard=0, float fortitude=0, float ingenuity=0)
        {
            var limits = id switch
            {
                "Lox" or "StoneGolem" or "ObsidianGolem_TW" => (.30f,.60f),
                "Deer" or "Fox_TW" or "Sheep_TW" or "RottingElk_TW" => (.05f,.10f),
                "Wolf" or "Ulv" or "Boar" => (.10f,.20f),
                "Asksvin" or "Moose" => (.15f,.30f),
                _ => family switch
                {
                    "Heavy" => (.20f,.40f),
                    "Quick" or "Runner" => (.08f,.16f),
                    _ => (.12f,.24f)
                }
            };
            float low=stats.ProtectionMin ?? limits.Item1, high=stats.ProtectionMax ?? limits.Item2;
            Base=(low+high)*.5f;
            float spread=Math.Min((high-low)*.5f,policy.Range(RidingPolicy.ProtectionAxis));
            Minimum=Math.Max(low,Base-spread);
            Maximum=Math.Min(high,Base+spread);
            Individual=Math.Max(Minimum,Math.Min(Maximum,Base+roll*spread));
			float guarded=guard>0 ? 1-(1-Individual)*(1-guard) : Individual;
            GuardBonus=guarded-Individual;
            // Both attributes reduce the same remaining hit, independently of gear quality.
            FortitudeBonus=(1-guarded)*(Math.Min(200f,Math.Max(0f,fortitude))*.001f);
            IngenuityBonus=(1-guarded)*(Math.Min(200f,Math.Max(0f,ingenuity))*.0005f);
            Value=guarded+FortitudeBonus+IngenuityBonus;
        }

        internal string[] Row() => new[]{"Protection",$"{Minimum:0.#%} - {Maximum:0.#%}",
			Individual.ToString("0.##%"),Value.ToString("0.##%"),
			$"Added protection in percentage points\nGuard +{GuardBonus*100:0.##}   Fortitude +{FortitudeBonus*100:0.##}   Ingenuity +{IngenuityBonus*100:0.##}\nA 100 damage hit after blocking and armor deals {(1-Value)*100:0.##} to the rider. Excludes drowning, self damage and the world edge."};
    }

    // Apply once on the rider's damage authority, after armor and blocking.
    // Other damage recipients and follow-up status effects keep their original hit.
    [HarmonyPatch(typeof(Character),"ApplyDamage",typeof(HitData),typeof(bool),typeof(bool),typeof(HitData.DamageModifier))]
    internal static class RiderDamage
    {
        internal static bool Eligible(HitData.HitType type) =>
            type != HitData.HitType.Drowning && type != HitData.HitType.Self && type != HitData.HitType.EdgeOfWorld;

        internal static float Current(Player p) =>
            p && p==Player.m_localPlayer && RideHandling.OwnsRide() && p.IsAttached() &&
            !RideHandling.Current.Body.IsDead() && RideTraining.Result is RidingResult result
                ? result.Protection.Value : 0f;

        private static void Prefix(Character __instance,ref HitData __0)
        {
            if (__instance is not Player p || __0==null || !Eligible(__0.m_hitType)) return;
            float cover=Current(p);
            if (!(cover>0)) return;
            __0=__0.Clone();
            __0.m_damage.Modify(1f-cover);
        }
    }
}
