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
    /// <summary>
    /// This patch actually applies the gas effects to pawns in the gas.
    /// </summary>
    [HarmonyPatch(typeof(Verse.Pawn))]
    [HarmonyPatch("Tick")]
    public static class Pawn_Tick_AddSupportForGas
    {
        public static void Postfix(Pawn __instance) 
        {
            if (!__instance.Spawned || !__instance.IsHashIntervalTick(150) || __instance.Suspended || !__instance.RaceProps.Humanlike)
                return;

            Map map = __instance.Map;
            MapComp_RRGasGrid gasGrid = map?.GetComponent<MapComp_RRGasGrid>();
            if (gasGrid == null || !gasGrid.CalculateGasEffects)
                return;

            foreach (var gasHediffCombo in Utilities.GasUtility.gasToHediff)
            {
                byte gasDensity = gasGrid.DensityAt(__instance.Position, gasHediffCombo.Key);

                if (gasDensity <= 0)
                    continue;

                float toxicResistance = __instance.GetStatValue(StatDefOf.ToxicResistance);
                if (toxicResistance >= 1f)
                    return;

                float gasDensityPercent = gasDensity / 255f;

                Hediff hediff = Utilities.HediffUtility.GetHediffOfDefFrom(gasHediffCombo.Value, __instance);

                // Dampen additional severity for extended exposure - except meld, which
                // should carry a victim all the way to detonation
                if (hediff != null && hediff.CurStageIndex == hediff.def.stages.Count - 1 && gasHediffCombo.Key != RRGasType.meldGas)
                    gasDensityPercent *= 0.1f;


                if (hediff is null)
                    hediff = Utilities.HediffUtility.AddHediffOfDefTo(gasHediffCombo.Value, __instance);


                Utilities.HediffUtility.AddHediffSeverity(hediff, __instance, gasDensityPercent * 0.2f * (1f - toxicResistance));

                // Gas with teeth: fattening / enbiggener vapour also builds slow-venting internal gas pressure.
                if (gasHediffCombo.Key == RRGasType.fatteningGas ||
                    gasHediffCombo.Key == RRGasType.enbiggenerGas ||
                    gasHediffCombo.Key == RRGasType.temporaryFatteningGas)
                {
                    HediffDef pressureDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_GasPressure");
                    if (pressureDef != null && Hediffs.Hediff_GluttoniumExposure.SupportsGluttoniumWeightGain(__instance))
                    {
                        float pressureGain = gasDensityPercent * 0.085f * (1f - toxicResistance);
                        if (pressureGain > 0.001f)
                        {
                            Hediff pressure = Utilities.HediffUtility.GetHediffOfDefFrom(pressureDef, __instance);
                            if (pressure == null)
                            {
                                pressure = HediffMaker.MakeHediff(pressureDef, __instance);
                                pressure.Severity = pressureGain;
                                __instance.health.AddHediff(pressure);
                            }
                            else
                            {
                                pressure.Severity = Mathf.Min(pressureDef.maxSeverity, pressure.Severity + pressureGain);
                            }
                        }
                    }
                }


            }
        }


        public static byte GasDentity(this IntVec3 cell, Map map, RRGasType gasType)
        {
            if (map is null)
                return 0;

            return map.GetComponent<MapComp_RRGasGrid>().DensityAt(cell, gasType);
        }
    }
}
