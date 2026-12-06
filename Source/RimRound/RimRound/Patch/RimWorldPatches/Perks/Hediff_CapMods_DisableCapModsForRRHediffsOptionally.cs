using HarmonyLib;
using RimRound.Comps;
using RimRound.Hediffs;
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
    [HarmonyPatch(typeof(Hediff))]
    [HarmonyPatch(nameof(Hediff.CapMods), MethodType.Getter)]
    internal class Hediff_CapMods_DisableCapModsForRRHediffsOptionally
    {
        public static void Postfix(Hediff __instance, ref List<PawnCapacityModifier> __result) 
        {
            if (__instance?.def is null || __result is null)
                return;

            bool isWeight = __instance.def == Defs.HediffDefOf.RimRound_Weight;
            bool isFullness = !isWeight && __instance.def == Defs.HediffDefOf.RimRound_Fullness;
            if (!isWeight && !isFullness)
                return;

            Pawn pawn = __instance.pawn;
            if (pawn is null)
                return;

            var comp = pawn.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (comp is null)
                return;

            if (isWeight && __instance is Hediff_Weight weightHediff) 
            {
                List<PawnCapacityModifier> newList = new List<PawnCapacityModifier>(__result.Count);
                for (int i = 0; i < __result.Count; i++)
                {
                    newList.Add(__result[i].Clone());
                }

                Utilities.HediffUtility.AlterCapacityAccordingToSettings(newList, PawnCapacityDefOf.Manipulation, GlobalSettings.weightHediffManipulationPenaltyMult, weightHediff.ManipulationPenaltyMitigationFactor);
                Utilities.HediffUtility.AlterCapacityAccordingToSettings(newList, PawnCapacityDefOf.Moving, GlobalSettings.weightHediffMovementPenaltyMult, weightHediff.MovementPenaltyMitigationFactor);
                ReduceMovementPenaltyByPerkLevels(newList, weightHediff, comp);
                __result = newList;
            }
            else if (isFullness && __instance is Hediff_Fullness fullnessHediff) 
            {
                List<PawnCapacityModifier> newList = new List<PawnCapacityModifier>(__result.Count);
                for (int i = 0; i < __result.Count; i++)
                {
                    newList.Add(__result[i].Clone());
                }

                Utilities.HediffUtility.AlterCapacityAccordingToSettings(newList, PawnCapacityDefOf.Moving, GlobalSettings.fullnessHediffMovementPenaltyMult, fullnessHediff.MovementPenaltyMitigationFactor);
                Utilities.HediffUtility.AlterCapacityAccordingToSettings(newList, RimRound.Defs.PawnCapacityDefOf.Eating, GlobalSettings.fullnessHediffEatingPenaltyMult, fullnessHediff.EatingSpeedPenaltyMitigationFactor);
                __result = newList;
            }
        }


        static void ReduceMovementPenaltyByPerkLevels(List<PawnCapacityModifier> newList, Hediff hediff, FullnessAndDietStats_ThingComp comp) 
        {
            int pcmIndex = newList.FindIndex(x => x.capacity == PawnCapacityDefOf.Moving);
            if (pcmIndex != -1)
            {
                int comfortableLevel = comp.GetPerkLevel("RR_Comfortable_Corpulence_Title");
                int heavyRevianLevel = comp.GetPerkLevel("RR_HeavyRevian_Title");
                newList[pcmIndex].offset = Mathf.Min(0,
                    newList[pcmIndex].offset + 
                    (comfortableLevel * 0.03f * Mathf.Abs(newList[pcmIndex].offset)) + 
                    (heavyRevianLevel * 0.6f));
                
            }

            return;
        }


    }
}
