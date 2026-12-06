using RimRound.Hediffs;
using RimRound.Utilities;
using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace RimRound.Comps
{
    public class CompProperties_GluttoniumDeconArch : CompProperties
    {
        public float radius = 1.5f;
        public float exposureScrubPerPulse = 0.35f;
        public float gasPressureScrubPerPulse = 0.25f;
        public int pulseIntervalTicks = 30;
        public int clearGasRadius = 2;

        public CompProperties_GluttoniumDeconArch()
        {
            compClass = typeof(Comp_GluttoniumDeconArch);
        }
    }

    /// <summary>
    /// Pass-through decontamination scrubber that strips Gluttonium Exposure (including hidden
    /// carrier radiation on androids/mechanoids), relieves trapped gas pressure, and vents
    /// nearby RimRound gases from the air.
    /// </summary>
    public class Comp_GluttoniumDeconArch : ThingComp
    {
        CompProperties_GluttoniumDeconArch Props => (CompProperties_GluttoniumDeconArch)props;
        CompPowerTrader power;
        int scrubbedCountTotal;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            power = parent.TryGetComp<CompPowerTrader>();
        }

        public override void CompTick()
        {
            base.CompTick();
            if (!parent.Spawned || parent.Map == null)
                return;
            if (power != null && !power.PowerOn)
                return;
            if (!parent.IsHashIntervalTick(Mathf.Max(10, Props.pulseIntervalTicks)))
                return;

            ScrubPawnsAndAir();
        }

        void ScrubPawnsAndAir()
        {
            Map map = parent.Map;
            float radiusSq = Props.radius * Props.radius;
            HediffDef pressureDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_GasPressure");
            bool sprayed = false;

            IReadOnlyList<Pawn> humanlikes = map.mapPawns.AllHumanlikeSpawned;
            for (int i = 0; i < humanlikes.Count; i++)
            {
                Pawn p = humanlikes[i];
                if (p == null || p.Dead || p.health?.hediffSet == null)
                    continue;
                if (p.Position.DistanceToSquared(parent.Position) > radiusSq)
                    continue;

                bool hit = false;
                Hediff exp = p.health.hediffSet.GetFirstHediffOfDef(Defs.HediffDefOf.RR_GluttoniumExposure);
                if (exp != null && exp.Severity > 0f)
                {
                    exp.Severity = Mathf.Max(0f, exp.Severity - Props.exposureScrubPerPulse);
                    if (exp.Severity <= 0.001f)
                        p.health.RemoveHediff(exp);
                    hit = true;
                }

                if (pressureDef != null)
                {
                    Hediff gas = p.health.hediffSet.GetFirstHediffOfDef(pressureDef);
                    if (gas != null && gas.Severity > 0f)
                    {
                        gas.Severity = Mathf.Max(0f, gas.Severity - Props.gasPressureScrubPerPulse);
                        if (gas.Severity <= 0.001f)
                            p.health.RemoveHediff(gas);
                        hit = true;
                    }
                }

                if (hit)
                {
                    sprayed = true;
                    scrubbedCountTotal++;
                    FleckMaker.ThrowDustPuffThick(p.DrawPos, map, 0.7f, new Color(0.65f, 0.92f, 1.0f, 0.45f));
                }
            }

            // Also scrub airborne RimRound gas around the arch.
            MapComp_RRGasGrid gasGrid = map.GetComponent<MapComp_RRGasGrid>();
            if (gasGrid != null && gasGrid.CalculateGasEffects && Props.clearGasRadius > 0)
            {
                foreach (IntVec3 c in GenRadial.RadialCellsAround(parent.Position, Props.clearGasRadius, true))
                {
                    if (!c.InBounds(map))
                        continue;
                    if (gasGrid.AnyGasAt(c))
                    {
                        gasGrid.ClearGasAt(c);
                        sprayed = true;
                    }
                }
            }

            if (sprayed)
            {
                FleckMaker.ThrowAirPuffUp(parent.DrawPos, map);
            }
        }

        public override string CompInspectStringExtra()
        {
            if (power != null && !power.PowerOn)
                return "Decon scrubber offline (no power).";
            return $"Active decontamination field (radius {Props.radius:0.#}, scrubs android carriers & gas).";
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref scrubbedCountTotal, "scrubbedCountTotal", 0);
        }
    }
}
