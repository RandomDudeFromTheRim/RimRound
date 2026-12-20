using RimRound.Comps;
using RimRound.Hediffs;
using RimRound.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace RimRound.Buildings
{
    /// <summary>
    /// Gluttonium Flux Reactor: produces modest electrical power (~600W) while flooding a
    /// wall-attenuated localized radius with heavy Gluttonium radiation (and optional fattening gas).
    ///
    /// Immune androids and mechanoids working near it silently soak up to 500% hidden Gluttonium
    /// exposure and carry it out on their hulls (/tg/-style) unless scrubbed by a Decon Arch.
    /// When Dubs Rimatomics is active, siphons stray neutron flux from nearby running reactorCores
    /// and optionally emits mild Rimatomics radiation pings so Geiger counters / Rad Detectors react.
    /// </summary>
    public class Building_GluttoniumFluxReactor : Building
    {
        public float fluxThrottle = 1.0f; // 0.25, 0.5, 1.0, 1.5, 2.0
        public bool ventGas = false;
        public bool emitRimatomicsPing = true;

        private CompRefuelable refuelComp;
        private CompFlickable flickComp;
        private CompBreakdownable breakdownComp;
        private CompPowerPlant powerPlantComp;

        private const int PulseInterval = 120;
        private const float BaseRadius = 7.5f;
        private const float BaseExposurePerPulse = 0.045f;
        private const float BaseFuelPerPulse = 0.025f;

        // Cached zero-hard-dependency reflection for Dubs Rimatomics
        private static bool rimatomicsChecked;
        private static Type reactorCoreType;
        private static PropertyInfo finalFluxProp;
        private static MethodInfo emitRadiationMethod;

        public CompRefuelable RefuelComp => refuelComp ?? (refuelComp = GetComp<CompRefuelable>());
        public CompFlickable FlickComp => flickComp ?? (flickComp = GetComp<CompFlickable>());
        public CompBreakdownable BreakdownComp => breakdownComp ?? (breakdownComp = GetComp<CompBreakdownable>());
        public CompPowerPlant PowerPlantComp => powerPlantComp ?? (powerPlantComp = GetComp<CompPowerPlant>());

        public bool Active => Spawned && Map != null
            && (FlickComp == null || FlickComp.SwitchIsOn)
            && (BreakdownComp == null || !BreakdownComp.BrokenDown)
            && (RefuelComp == null || RefuelComp.HasFuel);

        private static void EnsureRimatomicsReflection()
        {
            if (rimatomicsChecked)
                return;
            rimatomicsChecked = true;
            if (!ModsConfig.IsActive("dubwise.rimatomics"))
                return;

            reactorCoreType = GenTypes.GetTypeInAnyAssembly("Rimatomics.reactorCore");
            finalFluxProp = reactorCoreType?.GetProperty("FinalFlux", BindingFlags.Public | BindingFlags.Instance);
            Type dubUtils = GenTypes.GetTypeInAnyAssembly("Rimatomics.DubUtils");
            emitRadiationMethod = dubUtils?.GetMethod("emitRadiation",
                BindingFlags.Public | BindingFlags.Static,
                null,
                new[] { typeof(IntVec3), typeof(float), typeof(float), typeof(Map) },
                null);
        }

        private float GetNearbyRimatomicsFluxBoost()
        {
            EnsureRimatomicsReflection();
            if (reactorCoreType == null || finalFluxProp == null || Map == null)
                return 0f;

            float boost = 0f;
            foreach (Thing t in GenRadial.RadialDistinctThingsAround(Position, Map, 8.5f, useCenter: false))
            {
                if (reactorCoreType.IsInstanceOfType(t))
                {
                    try
                    {
                        float f = Convert.ToSingle(finalFluxProp.GetValue(t));
                        if (f > 0.05f)
                            boost = Mathf.Max(boost, Mathf.Clamp01(f));
                    }
                    catch { }
                }
            }
            return boost;
        }

        protected override void Tick()
        {
            base.Tick();
            if (!Active)
                return;

            if (!this.IsHashIntervalTick(PulseInterval))
                return;

            float rimatomicsBoost = GetNearbyRimatomicsFluxBoost();
            float effectiveFlux = fluxThrottle * (1f + rimatomicsBoost);
            float fuelCost = BaseFuelPerPulse * fluxThrottle * (rimatomicsBoost > 0.05f ? 0.5f : 1f);
            RefuelComp?.ConsumeFuel(fuelCost);

            // Spec §4: Flux Siphon within 5.5 cells captures ~65% of ambient leakage into the pipe network!
            bool siphoned = ComplexLogistics.FluxLogisticsUtility.IsReactorSiphoned(Map, Position, 5.5f);
            float leakMult = siphoned ? 0.35f : 1.0f;

            float radius = Mathf.Clamp(BaseRadius * Mathf.Lerp(0.65f, 1.45f, (effectiveFlux - 0.25f) / 2.25f), 4.5f, 13f);
            EmitGluttoniumField(radius, BaseExposurePerPulse * effectiveFlux * leakMult);

            // Spec §2: Operating Flux Reactors also stream a steady trickle of Metabolic Data!
            if (Rand.Chance(0.10f))
                FatteningRig.GameComponent_IFPResearch.Instance?.AddData(0.14f * effectiveFlux, null, notify: false);

            if (ventGas)
            {
                MapComp_RRGasGrid gasGrid = Map.GetComponent<MapComp_RRGasGrid>();
                if (gasGrid != null)
                {
                    int gasAmount = Mathf.RoundToInt(70f * effectiveFlux);
                    gasGrid.AddGas(Position, RRGasType.fatteningGas, gasAmount, canOverflow: true);
                }
            }

            // Optional mild Rimatomics Geiger counter / rad-detector ping when Rimatomics is installed.
            if (emitRimatomicsPing && emitRadiationMethod != null)
            {
                try
                {
                    emitRadiationMethod.Invoke(null, new object[] { Position, 0.35f * effectiveFlux, radius, Map });
                }
                catch { }
            }

            if (Rand.Chance(0.5f))
            {
                FleckMaker.ThrowDustPuffThick(
                    DrawPos + new Vector3(Rand.Range(-0.8f, 0.8f), 0f, Rand.Range(-0.8f, 0.8f)),
                    Map,
                    1.1f,
                    new Color(0.35f, 0.95f, 0.25f, 0.35f));
            }
        }

        private void EmitGluttoniumField(float radius, float peakExposure)
        {
            Map map = Map;
            if (map == null)
                return;

            float radiusSq = radius * radius;
            IReadOnlyList<Pawn> humanlikes = map.mapPawns.AllHumanlikeSpawned;
            for (int i = 0; i < humanlikes.Count; i++)
            {
                Pawn p = humanlikes[i];
                if (p == null || p.Dead || p.health?.hediffSet == null)
                    continue;

                float distSq = p.Position.DistanceToSquared(Position);
                if (distSq > radiusSq)
                    continue;

                float wallFactor = ComputeWallTransmission(Position, p.Position, map);
                if (wallFactor <= 0.02f)
                    continue;

                float dist = Mathf.Sqrt(distSq);
                float attenuation = Mathf.Clamp01(1f - dist / (radius + 0.5f));
                bool isFleshWeightTarget = Hediff_GluttoniumExposure.SupportsGluttoniumWeightGain(p);

                // Fleshy pawns benefit from ToxicResistance (e.g. HazMat suits); non-fleshies/androids
                // still soak invisible carrier dust on their hulls up to 500%!
                float resistanceFactor = isFleshWeightTarget
                    ? (1f - Mathf.Clamp01(p.GetStatValue(StatDefOf.ToxicResistance)))
                    : 1f;
                if (resistanceFactor <= 0.001f)
                    continue;

                float dose = peakExposure * attenuation * wallFactor * resistanceFactor * (isFleshWeightTarget ? 1f : 2.2f);
                if (dose <= 0.0005f)
                    continue;

                float maxCap = isFleshWeightTarget ? 1.5f : 5.0f;
                Hediff h = Utilities.HediffUtility.GetHediffOfDefFrom(Defs.HediffDefOf.RR_GluttoniumExposure, p);
                if (h == null)
                {
                    h = HediffMaker.MakeHediff(Defs.HediffDefOf.RR_GluttoniumExposure, p);
                    h.Severity = Mathf.Min(maxCap, dose);
                    p.health.AddHediff(h);
                }
                else
                {
                    h.Severity = Mathf.Min(maxCap, h.Severity + dose);
                }
            }
        }

        /// <summary>
        /// Rimatomics-inspired wall shielding: each impassable wall/edifice along the ray cuts flux
        /// sharply so players can safely shield living quarters while flooding killboxes or reactor rooms.
        /// </summary>
        private static float ComputeWallTransmission(IntVec3 from, IntVec3 to, Map map)
        {
            float factor = 1f;
            foreach (IntVec3 cell in GenSight.PointsOnLineOfSight(from, to))
            {
                if (cell == from || cell == to || !cell.InBounds(map))
                    continue;
                Building edifice = cell.GetEdifice(map);
                if (edifice == null)
                    continue;
                if (edifice.def.Fillage == FillCategory.Full)
                {
                    // Thick stone/metallic walls strongly attenuate gluttonium flux.
                    factor *= 0.18f;
                    if (factor < 0.02f)
                        return 0f;
                }
                else if (edifice.def.Fillage == FillCategory.Partial)
                {
                    factor *= 0.8f;
                }
            }
            return factor;
        }

        public override void DrawExtraSelectionOverlays()
        {
            base.DrawExtraSelectionOverlays();
            float rimBoost = GetNearbyRimatomicsFluxBoost();
            float effectiveFlux = fluxThrottle * (1f + rimBoost);
            float radius = Mathf.Clamp(BaseRadius * Mathf.Lerp(0.65f, 1.45f, (effectiveFlux - 0.25f) / 2.25f), 4.5f, 13f);
            GenDraw.DrawRadiusRing(Position, radius, new Color(0.35f, 0.95f, 0.25f));
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
                yield return g;

            yield return new Command_Action
            {
                defaultLabel = $"Flux: {fluxThrottle:P0}",
                defaultDesc = "Cycle Gluttonium radiation throttle (25% / 50% / 100% / 150% / 200%). Higher flux increases radius, fuel burn, and android carrier charge rate.",
                icon = Utilities.Resources.FILL_STOMACH_ICON,
                action = () =>
                {
                    if (fluxThrottle < 0.4f) fluxThrottle = 0.5f;
                    else if (fluxThrottle < 0.9f) fluxThrottle = 1.0f;
                    else if (fluxThrottle < 1.4f) fluxThrottle = 1.5f;
                    else if (fluxThrottle < 1.9f) fluxThrottle = 2.0f;
                    else fluxThrottle = 0.25f;
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
                }
            };

            yield return new Command_Toggle
            {
                defaultLabel = "Vent fattening gas",
                defaultDesc = "Also vent pressurized fattening vapour into the surrounding room while active.",
                icon = Utilities.Resources.ADD_SEVERITY_ICON,
                isActive = () => ventGas,
                toggleAction = () => ventGas = !ventGas
            };

            EnsureRimatomicsReflection();
            if (emitRadiationMethod != null)
            {
                yield return new Command_Toggle
                {
                    defaultLabel = "Rimatomics rad ping",
                    defaultDesc = "Also emit a mild Rimatomics radiation ping so Geiger counters & Rad Detectors react.",
                    icon = TexCommand.DesirePower,
                    isActive = () => emitRimatomicsPing,
                    toggleAction = () => emitRimatomicsPing = !emitRimatomicsPing
                };
            }
        }

        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder(base.GetInspectString());
            if (sb.Length > 0) sb.AppendLine();
            float rimBoost = GetNearbyRimatomicsFluxBoost();
            float effectiveFlux = fluxThrottle * (1f + rimBoost);
            float radius = Mathf.Clamp(BaseRadius * Mathf.Lerp(0.65f, 1.45f, (effectiveFlux - 0.25f) / 2.25f), 4.5f, 13f);
            sb.Append(Active
                ? $"Gluttonium flux: {effectiveFlux:P0} (radius {radius:F1} cells, wall-shielded)"
                : "Flux reactor dormant (needs fuel & switch on).");
            if (rimBoost > 0.05f)
            {
                sb.AppendLine();
                sb.Append($"Rimatomics core synergy active (+{rimBoost:P0} flux, -50% fuel burn)");
            }
            return sb.ToString();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref fluxThrottle, "fluxThrottle", 1.0f);
            Scribe_Values.Look(ref ventGas, "ventGas", false);
            Scribe_Values.Look(ref emitRimatomicsPing, "emitRimatomicsPing", true);
        }
    }
}
