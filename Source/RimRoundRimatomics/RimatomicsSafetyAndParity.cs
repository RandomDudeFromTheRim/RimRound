using HarmonyLib;
using Rimatomics;
using RimRound.ComplexLogistics;
using RimRound.Hediffs;
using RimWorld;
using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace RimRoundRimatomics
{
    /// <summary>
    /// B6: Native Dubs Rimatomics safety parity for RimRound Gluttonium / Void Flux:
    /// 1) Rimatomics Radiation Suit / Mask and MOPP Suits / Masks provide real 55% + 40% = 95%
    ///    shielding against Gluttonium Flux, Void Surge, Gluttonium Fallout, and Gluttonium Rain.
    /// 2) Rimatomics Potassium Iodide hediff halves incoming Gluttonium Flux exposure AND accelerates
    ///    RR_GluttoniumExposure clearance 6x faster.
    /// 3) Rimatomics Radiation Detectors (Building_RadDetector) actively alarm &amp; tick on Gluttonium/Void
    ///    reactor and pipe flux emissions with full wall attenuation.
    /// </summary>
    public static class RimatomicsSafetyParity
    {
        private static readonly HashSet<string> SuitDefs = new HashSet<string>(StringComparer.Ordinal)
        {
            "Apparel_RadiationSuit",
            "Apparel_MoppSuitDesert",
            "Apparel_MoppSuitWoodland",
            "Apparel_MoppSuitSnow"
        };

        private static readonly HashSet<string> MaskDefs = new HashSet<string>(StringComparer.Ordinal)
        {
            "Apparel_RadiationMask",
            "Apparel_MoppMaskDesert",
            "Apparel_MoppMaskWoodland",
            "Apparel_MoppMaskSnow"
        };

        private static bool registered;

        public static void Register()
        {
            if (registered)
                return;
            registered = true;

            FluxLogisticsUtility.CustomFluxProtectionEvaluators.Add(EvaluateRimatomicsFluxShielding);
            Hediff_GluttoniumExposure.CustomExposureDecayMultipliers.Add(EvaluatePotassiumIodidePurge);
            FluxLogisticsUtility.OnFluxFieldEmitted.Add(NotifyRimatomicsRadDetectors);
            RimRound.Things.Building_CaloriumBathVat.CustomRodChargeGetters.Add(GetRimatomicsRodCharge);
            RimRound.Things.Building_CaloriumBathVat.CustomRodChargeConsumers.Add(ConsumeRimatomicsRodCharge);
        }

        private static float GetRimatomicsRodCharge(Thing t)
        {
            return t is Item_NuclearFuel nf ? nf.FuelLevel : -1f;
        }

        private static void ConsumeRimatomicsRodCharge(Thing t, float delta)
        {
            if (t is Item_NuclearFuel nf && nf.FuelLevel > 0f)
                nf.FuelLevel = Mathf.Max(0f, nf.FuelLevel - delta);
        }

        private static float EvaluateRimatomicsFluxShielding(Pawn p)
        {
            if (p == null || p.Dead)
                return 0f;

            float shield = 0f;
            if (p.apparel?.WornApparel != null)
            {
                bool hasSuit = false;
                bool hasMask = false;
                List<Apparel> worn = p.apparel.WornApparel;
                for (int i = 0; i < worn.Count; i++)
                {
                    string dn = worn[i]?.def?.defName;
                    if (dn == null) continue;
                    if (SuitDefs.Contains(dn)) hasSuit = true;
                    else if (MaskDefs.Contains(dn)) hasMask = true;
                }
                if (hasSuit) shield += 0.55f;
                if (hasMask) shield += 0.40f;
            }

            if (p.health?.hediffSet != null)
            {
                HediffDef ki = DefDatabase<HediffDef>.GetNamedSilentFail("PotassiumIodide");
                if (ki != null && p.health.hediffSet.HasHediff(ki))
                    shield = 1f - (1f - shield) * 0.50f;
            }

            return Mathf.Clamp01(shield);
        }

        private static float EvaluatePotassiumIodidePurge(Pawn p)
        {
            if (p?.health?.hediffSet == null)
                return 1f;
            HediffDef ki = DefDatabase<HediffDef>.GetNamedSilentFail("PotassiumIodide");
            return ki != null && p.health.hediffSet.HasHediff(ki) ? 6.0f : 1.0f;
        }

        private static void NotifyRimatomicsRadDetectors(Map map, IntVec3 origin, float radius, float strength)
        {
            if (map == null || strength <= 0.01f)
                return;

            ThingDef detDef = DefDatabase<ThingDef>.GetNamedSilentFail("RadiationDetector");
            if (detDef == null)
                return;

            List<Thing> detectors = map.listerThings.ThingsOfDef(detDef);
            if (detectors == null || detectors.Count == 0)
                return;

            float rSq = radius * radius;
            for (int i = 0; i < detectors.Count; i++)
            {
                if (!(detectors[i] is Building_RadDetector det) || !det.Spawned)
                    continue;
                float dSq = det.Position.DistanceToSquared(origin);
                if (dSq > rSq)
                    continue;
                float wt = FluxLogisticsUtility.ComputeWallTransmission(origin, det.Position, map, bioferriteBlocksFully: false);
                if (wt <= 0.05f)
                    continue;
                float atten = Mathf.Clamp01(1f - Mathf.Sqrt(dSq) / (radius + 1f));
                float reading = strength * wt * atten;
                if (reading >= 0.4f)
                    det.DetectRads(reading);
            }
        }
    }
}
