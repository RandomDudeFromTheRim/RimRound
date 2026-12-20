using HarmonyLib;
using RimRound.Comps;
using RimRound.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using Verse;

namespace RimRound.Patch
{
    [HarmonyPatch(typeof(PawnCapacityUtility))]
    [HarmonyPatch(nameof(PawnCapacityUtility.CalculateCapacityLevel))]
    public class PawnCapacityUtility_CalculateCapacityLevel_AlterForPerksAndSooter
    {
        static void Postfix(ref float __result, HediffSet diffSet, PawnCapacityDef capacity, List<PawnCapacityUtility.CapacityImpactor> impactors) 
        {
            AlterConciousnessForPerks(ref __result, diffSet, capacity, impactors);
            AlterManipulationForPerks(ref __result, diffSet, capacity, impactors);
            AlterMovementForPerks(ref __result, diffSet, capacity, impactors);
            AlterEatingForPerks(ref __result, diffSet, capacity, impactors);
            return;
        }

        private static void AlterEatingForPerks(ref float result, HediffSet diffSet, PawnCapacityDef capacity, List<PawnCapacityUtility.CapacityImpactor> impactors)
        {
            if (capacity is null || capacity != RimRound.Defs.PawnCapacityDefOf.Eating)
                return;

            Pawn pawn = diffSet?.pawn;
            if (pawn is null || pawn.Dead || result <= 0f || !pawn.RaceProps.Humanlike)
                return;

            var comp = pawn.TryGetComp<FullnessAndDietStats_ThingComp>();

            if (comp is null)
                return;

            int demonicDevourmentLevel = comp.GetPerkLevel("RR_Demonic_Devourment_Title");
            int breakneckbuffetLevel = comp.GetPerkLevel("RR_Breakneck_Buffet_Title");
            int makesAllTheRulesLevel = comp.GetPerkLevel("RR_MakesAllTheRules_Title");
            int heavyRevianLevel = comp.GetPerkLevel("RR_HeavyRevian_Title");

            if (makesAllTheRulesLevel > 0)
            {
                int tile = pawn.Map?.Tile ?? pawn.Tile;
                if (tile >= 0)
                {
                    Vector2 vector = Find.WorldGrid.LongLatOf(tile);

                    if (!(GenDate.HourFloat(Find.TickManager.TicksAbs, vector.x) is float time && 
                        (time >= 18.0 ||
                        time <= 6.0)))
                    {
                        makesAllTheRulesLevel = 0;
                    }
                }
                else
                {
                    makesAllTheRulesLevel = 0;
                }
            }
            

            result += 
                demonicDevourmentLevel * 0.1f + 
                breakneckbuffetLevel * 0.25f + 
                makesAllTheRulesLevel * 1.5f + 
                heavyRevianLevel * 0.5f;
        }

        private static void AlterManipulationForPerks(ref float __result, HediffSet diffSet, PawnCapacityDef capacity, List<PawnCapacityUtility.CapacityImpactor> impactors) 
        {
            if (capacity == PawnCapacityDefOf.Manipulation)
            {
                Pawn pawn = diffSet?.pawn;

                if (pawn is null || pawn.Dead || __result <= 0f || !pawn.RaceProps.Humanlike)
                    return;

                var comp = pawn.TryGetComp<FullnessAndDietStats_ThingComp>();
                if (comp is null)
                    return;

                int heavyRevianLevel = comp.GetPerkLevel("RR_HeavyRevian_Title");
                int itsComingThisWayLevel = comp.GetPerkLevel("RR_ItsComingThisWay_Title");

                if (heavyRevianLevel > 0)
                {
                    __result += 0.60f;
                }

                if (itsComingThisWayLevel > 0)
                {
                    float gelatinous11SeverityThreshold = 21.85f * RacialBodyTypeInfoUtility.GetBodyTypeWeightRequirementMultiplier(pawn);

                    if ((pawn.WeightHediff()?.Severity ?? 0f) > gelatinous11SeverityThreshold)
                        __result = 0;
                    else
                        __result = Mathf.Max(0.05f, __result);
                }
            }

            return;
        }


        private static void AlterMovementForPerks(ref float __result, HediffSet diffSet, PawnCapacityDef capacity, List<PawnCapacityUtility.CapacityImpactor> impactors)
        {
            if (capacity == PawnCapacityDefOf.Moving)
            {
                Pawn pawn = diffSet?.pawn;


                if (pawn is null || pawn.Dead || __result <= 0f || !pawn.RaceProps.Humanlike)
                    return;

                int itsComingThisWayLevel = pawn.TryGetComp<FullnessAndDietStats_ThingComp>()?.GetPerkLevel("RR_ItsComingThisWay_Title") ?? 0;


                if (itsComingThisWayLevel > 0)
                {
                    if ((Utilities.HediffUtility.GetHediffOfDefFrom(FeedingTube.Defs.HediffDefOf.RimRound_UsingFeedingTube, pawn) is Hediff) ||
                        (Utilities.HediffUtility.GetHediffOfDefFrom(Defs.HediffDefOf.RimRound_BlobBed, pawn) is Hediff) ||
                        (Utilities.HediffUtility.GetHediffOfDefFrom(Defs.HediffDefOf.RimRound_BlobBed_II, pawn) is Hediff) ||
                        (Utilities.HediffUtility.GetHediffOfDefFrom(Defs.HediffDefOf.RimRound_BlobBed_III, pawn) is Hediff))
                        return;

                    float gelatinous11SeverityThreshold = 21.85f * RacialBodyTypeInfoUtility.GetBodyTypeWeightRequirementMultiplier(pawn);

                    if ((pawn.WeightHediff()?.Severity ?? 0f) > gelatinous11SeverityThreshold)
                        __result = 0;
                    else
                        __result = Mathf.Max(0.05f, __result);
                }
            }

            return;

        }

        private static void AlterConciousnessForPerks(ref float __result, HediffSet diffSet, PawnCapacityDef capacity, List<PawnCapacityUtility.CapacityImpactor> impactors)
        {
            //Heavy revian
            if (capacity == PawnCapacityDefOf.Consciousness)
            {
                Pawn pawn = diffSet?.pawn;

                if (pawn is null || pawn.Dead || __result <= 0f || !pawn.RaceProps.Humanlike)
                    return;

                int heavyRevianLevel = pawn.TryGetComp<FullnessAndDietStats_ThingComp>()?.GetPerkLevel("RR_HeavyRevian_Title") ?? 0;

                __result += heavyRevianLevel * 0.2f;
            }

            return;
        }
    }
}
