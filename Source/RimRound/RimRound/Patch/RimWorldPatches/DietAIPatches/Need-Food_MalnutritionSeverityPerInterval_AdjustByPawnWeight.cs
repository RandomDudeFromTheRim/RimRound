using HarmonyLib;
using RimRound.Comps;
using RimRound.Utilities;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimRound.Patch
{
    [HarmonyPatch(typeof(Need_Food))]
    [HarmonyPatch("MalnutritionSeverityPerInterval", MethodType.Getter)]
    class Need_Food_MalnutritionSeverityPerInterval_AdjustByPawnWeight
    {
        public static void Postfix(ref float __result, Pawn ___pawn) 
        {
            if (___pawn == null || !___pawn.RaceProps.Humanlike)
                return;

            __result *= GetMalnutritionMultByWeight(___pawn);

            FullnessAndDietStats_ThingComp comp = ___pawn.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (comp != null)
            {
                int fattyFasting = comp.GetPerkLevel("RR_FattyFasting_Title");
                if (fattyFasting > 0 && comp.HasFattyFastingReserves())
                {
                    __result *= Mathf.Clamp(1f - 0.30f * fattyFasting, 0.10f, 1f);
                }
            }
        }

        static float GetMalnutritionMultByWeight(Pawn p) 
        {
            return Utilities.HediffUtility.WeightRateMultiplier(p, 20f);
        }
    }
}
