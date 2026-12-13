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
        public bool bioferriteUpgraded;
        HediffDef pressureDef;
        HediffDef voidGrimeDef;
        HediffDef voidSatDef;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            power = parent.TryGetComp<CompPowerTrader>();
            pressureDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_GasPressure");
            voidGrimeDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_VoidCarrierGrime");
            voidSatDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_VoidSaturation");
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
                if (bioferriteUpgraded)
                {
                    hit |= ScrubHediff(pawn, voidGrimeDef, 0.45f, full);
                    hit |= ScrubHediff(pawn, voidSatDef, 0.25f, false);
                }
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

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo g in base.CompGetGizmosExtra())
                yield return g;

            if (ModsConfig.AnomalyActive && !bioferriteUpgraded && parent.Map != null)
            {
                ThingDef bioDef = DefDatabase<ThingDef>.GetNamedSilentFail("Bioferrite");
                int avail = bioDef != null ? parent.Map.resourceCounter.GetCount(bioDef) : 0;
                Command_Action upg = new Command_Action
                {
                    defaultLabel = "Upgrade: Bioferrite Scrubber (25 Bioferrite)",
                    defaultDesc = "Retrofit this Decon Arch with Bioferrite coils so it strips sticky Void Flux carrier grime from android/mech hulls and dampens Void Saturation.",
                    icon = Utilities.Resources.EMPTY_STOMACH_ICON,
                    action = () =>
                    {
                        if (bioDef == null || parent.Map.resourceCounter.GetCount(bioDef) < 25)
                        {
                            Messages.Message("Need 25 Bioferrite in colony stockpiles to retrofit this Decon Arch.", MessageTypeDefOf.RejectInput, historical: false);
                            return;
                        }
                        int rem = 25;
                        List<Thing> stacks = parent.Map.listerThings.ThingsOfDef(bioDef);
                        for (int i = stacks.Count - 1; i >= 0 && rem > 0; i--)
                        {
                            if (stacks[i].IsForbidden(Faction.OfPlayer)) continue;
                            int take = Mathf.Min(rem, stacks[i].stackCount);
                            stacks[i].SplitOff(take).Destroy();
                            rem -= take;
                        }
                        bioferriteUpgraded = true;
                        FleckMaker.ThrowLightningGlow(parent.DrawPos, parent.Map, 1.2f);
                        Messages.Message("Upgraded Gluttonium Decon Arch with Bioferrite Void-Grime scrubbers!", new LookTargets(parent), MessageTypeDefOf.PositiveEvent);
                    }
                };
                if (avail < 25)
                    upg.Disable($"Requires 25 Bioferrite ({avail} available).");
                yield return upg;
            }
        }

        public override string CompInspectStringExtra()
        {
            if (power != null && !power.PowerOn)
                return "Decon scrubber offline (no power).";
            string voidTag = bioferriteUpgraded ? " [Bioferrite Void-Grime Scrubber]" : "";
            return $"Active decontamination field (radius {Props.radius:0.#}, scrubs android carriers & gas).{voidTag}";
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref scrubbedCountTotal, "scrubbedCountTotal", 0);
            Scribe_Values.Look(ref bioferriteUpgraded, "bioferriteUpgraded", false);
        }
    }
}
