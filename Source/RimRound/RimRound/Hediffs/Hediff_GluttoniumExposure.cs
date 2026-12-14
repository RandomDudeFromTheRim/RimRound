using RimRound.Comps;
using RimRound.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace RimRound.Hediffs
{
    public class Hediff_GluttoniumExposure : Hediff
    {
        public delegate bool CustomGluttoniumWeightHandler(Pawn pawn, float kilosToAdd, float currentSeverity);

        public static readonly List<Predicate<Pawn>> CustomWeightSupportCheckers = new List<Predicate<Pawn>>();
        public static readonly List<CustomGluttoniumWeightHandler> CustomWeightHandlers = new List<CustomGluttoniumWeightHandler>();
        public static readonly List<Func<Pawn, float>> CustomExposureDecayMultipliers = new List<Func<Pawn, float>>();

        int ticksUntilNextWG = 0;

        /// <summary>
        /// True for living flesh pawns that have RimRound weight gain or a registered companion mass system.
        /// False for androids, mechanoids, and non-flesh/non-weight races, which carry hidden decaying
        /// exposure up to 500% and can passively irradiate fleshy pawns they brush past (/tg/-style).
        /// </summary>
        public static bool SupportsGluttoniumWeightGain(Pawn pawn)
        {
            if (pawn == null || pawn.RaceProps == null || !pawn.RaceProps.IsFlesh || pawn.RaceProps.IsMechanoid)
                return false;

            if (pawn.WeightHediff() != null && pawn.TryGetComp<FullnessAndDietStats_ThingComp>() != null)
                return true;

            for (int i = 0; i < CustomWeightSupportCheckers.Count; i++)
            {
                if (CustomWeightSupportCheckers[i](pawn))
                    return true;
            }

            return false;
        }

        public override bool Visible => SupportsGluttoniumWeightGain(pawn);

        public override int CurStageIndex
        {
            get
            {
                if (!SupportsGluttoniumWeightGain(pawn))
                    return 0;
                return base.CurStageIndex;
            }
        }

        public override void Tick()
        {
            base.Tick();

            if (pawn is null || pawn.Dead)
                return;

            ticksUntilNextWG--;
            if (ticksUntilNextWG > 0)
                return;
            ticksUntilNextWG = 250;

            if (this.Severity <= 0f)
            {
                pawn.health.RemoveHediff(this);
                return;
            }

            bool supportsWeight = SupportsGluttoniumWeightGain(pawn);
            if (supportsWeight)
            {
                float effectiveSeverity = Mathf.Min(this.Severity, 1.5f);
                float kilosToAdd = GetWeightGainPerTick() * effectiveSeverity;
                if (kilosToAdd > 0f)
                {
                    var fndComp = pawn.TryGetComp<FullnessAndDietStats_ThingComp>();
                    if (fndComp != null && pawn.WeightHediff() != null)
                    {
                        fndComp.activeWeightGainRequests.Enqueue(
                            new WeightGainRequest(kilosToAdd, Find.TickManager.TicksGame + 10, 0, false));
                    }
                    else
                    {
                        for (int i = 0; i < CustomWeightHandlers.Count; i++)
                        {
                            if (CustomWeightHandlers[i](pawn, kilosToAdd, effectiveSeverity))
                                break;
                        }
                    }
                }
            }

            // /tg/station-style passive carrier shedding: heavily irradiated pawns (especially immune
            // androids soaking in reactor/ore flux) shed gluttonium exposure onto nearby organic pawns.
            if (this.Severity >= 0.15f && pawn.Spawned && pawn.Map != null)
            {
                ShedRadiationToNearbyPawns(supportsWeight);
            }

            float decay = supportsWeight ? 0.001f : 0.0008f;
            for (int i = 0; i < CustomExposureDecayMultipliers.Count; i++)
            {
                try { decay *= Mathf.Max(0.1f, CustomExposureDecayMultipliers[i](pawn)); } catch { }
            }
            this.Severity = Mathf.Max(0f, this.Severity - decay);
            if (this.Severity <= 0f)
            {
                pawn.health.RemoveHediff(this);
            }
        }

        void ShedRadiationToNearbyPawns(bool selfSupportsWeight)
        {
            Map map = pawn.Map;
            float radius = Mathf.Lerp(1.6f, 3.8f, Mathf.Clamp01(this.Severity / 3f));
            float radiusSq = radius * radius;
            // Immune carriers soaked past 100% act as hot walking radiation sources.
            float excess = this.Severity - 0.10f;
            float baseDose = excess * (selfSupportsWeight ? 0.008f : 0.025f);
            if (baseDose <= 0.0002f)
                return;

            if (this.Severity >= 0.85f && Rand.Chance(0.35f))
            {
                FleckMaker.ThrowDustPuffThick(
                    pawn.DrawPos + new Vector3(Rand.Range(-0.25f, 0.25f), 0f, Rand.Range(-0.25f, 0.25f)),
                    map,
                    Mathf.Lerp(0.45f, 0.95f, Mathf.Clamp01(this.Severity / 4f)),
                    new Color(0.35f, 0.95f, 0.25f, 0.45f));
            }

            IReadOnlyList<Pawn> humanlikes = map.mapPawns.AllHumanlikeSpawned;
            float totalShed = 0f;
            for (int i = 0; i < humanlikes.Count; i++)
            {
                Pawn other = humanlikes[i];
                if (other == null || other == pawn || other.Dead)
                    continue;
                if (!SupportsGluttoniumWeightGain(other))
                    continue;

                float distSq = other.Position.DistanceToSquared(pawn.Position);
                if (distSq > radiusSq)
                    continue;

                float toxicRes = Mathf.Clamp01(other.GetStatValue(StatDefOf.ToxicResistance));
                float extShield = ComplexLogistics.FluxLogisticsUtility.GetExternalFluxProtection(other);
                float combinedRes = Mathf.Clamp01(1f - (1f - toxicRes) * (1f - extShield));
                if (combinedRes >= 0.99f)
                    continue;

                float dist = Mathf.Sqrt(distSq);
                float attenuation = Mathf.Clamp01(1f - dist / (radius + 0.5f));
                float dose = baseDose * attenuation * (1f - combinedRes);
                if (dose <= 0.0001f)
                    continue;

                Hediff otherExp = Utilities.HediffUtility.GetHediffOfDefFrom(Defs.HediffDefOf.RR_GluttoniumExposure, other);
                if (otherExp == null)
                {
                    otherExp = HediffMaker.MakeHediff(Defs.HediffDefOf.RR_GluttoniumExposure, other);
                    otherExp.Severity = Mathf.Min(1.5f, dose);
                    other.health.AddHediff(otherExp);
                }
                else if (otherExp.Severity < 1.5f)
                {
                    otherExp.Severity = Mathf.Min(1.5f, otherExp.Severity + dose);
                }

                totalShed += dose * 0.25f;
            }

            if (totalShed > 0f)
                this.Severity = Mathf.Max(0f, this.Severity - Mathf.Min(totalShed, 0.05f));
        }

        float GetWeightGainPerTick()
        {
            switch (base.CurStageIndex)
            {
                case 0: return 0.001f;
                case 1: return 0.005f;
                case 2: return 0.015f;
                case 3: return 0.04f;
                case 4: return 0.1f;
                default: return 0.001f;
            }
        }

        public override string TipStringExtra
        {
            get
            {
                string extra = "Gluttonium exposure building up in the body.\n" +
                               $"Current exposure: {Severity:p1}";
                if (Severity >= 0.35f)
                    extra += "\nRadiating residual gluttonium particles to nearby pawns.";
                return extra;
            }
        }
    }
}
