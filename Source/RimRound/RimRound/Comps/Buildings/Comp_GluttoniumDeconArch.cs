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
        HediffDef pressureDef;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            power = parent.TryGetComp<CompPowerTrader>();
            pressureDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_GasPressure");
        }

        public override void CompTick()
        {
            base.CompTick();
            if (!parent.Spawned || parent.Map == null)
                return;
            if (power != null && !power.PowerOn)
                return;
            Map map = parent.Map;
            IntVec3 archCell = parent.Position;
            bool pulse = parent.IsHashIntervalTick(Mathf.Max(10, Props.pulseIntervalTicks));

            // The one-tile doorway is checked every tick so a pawn cannot
            // walk through between pulses. Nearby cells keep the gradual
            // scrub. Read only the local thing grid, not every pawn on the map.
            bool sprayed = ScrubCell(map, archCell, pressureDef, true);
            if (pulse)
            {
                foreach (IntVec3 cell in GenRadial.RadialCellsAround(archCell, Props.radius, false))
                {
                    if (cell.InBounds(map))
                        sprayed |= ScrubCell(map, cell, pressureDef, false);
                }
                sprayed |= ScrubAir(map);
            }

            if (sprayed)
                FleckMaker.ThrowAirPuffUp(parent.DrawPos, map);
        }

        bool ScrubCell(Map map, IntVec3 cell, HediffDef pressureDef, bool full)
        {
            bool scrubbed = false;
            List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
            for (int i = things.Count - 1; i >= 0; i--)
            {
                if (!(things[i] is Pawn pawn) || pawn.Dead || pawn.health?.hediffSet == null)
                    continue;

                bool hit = ScrubHediff(pawn, Defs.HediffDefOf.RR_GluttoniumExposure, Props.exposureScrubPerPulse, full);
                hit |= ScrubHediff(pawn, pressureDef, Props.gasPressureScrubPerPulse, full);
                if (!hit)
                    continue;

                scrubbed = true;
                scrubbedCountTotal++;
                FleckMaker.ThrowDustPuffThick(pawn.DrawPos, map, 0.7f, new Color(0.65f, 0.92f, 1.0f, 0.45f));
            }

            return scrubbed;
        }

        internal static bool ScrubHediff(Pawn pawn, HediffDef def, float amount, bool full)
        {
            if (def == null)
                return false;

            Hediff hediff = pawn.health.hediffSet.GetFirstHediffOfDef(def);
            if (hediff == null || (!full && (hediff.Severity <= 0f || amount <= 0f)))
                return false;

            if (full)
                pawn.health.RemoveHediff(hediff);
            else
            {
                hediff.Severity = Mathf.Max(0f, hediff.Severity - amount);
                if (hediff.Severity <= 0.001f)
                    pawn.health.RemoveHediff(hediff);
            }
            return true;
        }

        bool ScrubAir(Map map)
        {
            bool sprayed = false;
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

            return sprayed;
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
