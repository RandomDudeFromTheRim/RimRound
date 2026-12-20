using RimRound.Buildings;
using RimRound.Comps;
using RimRound.FatteningRig;
using RimRound.FeedingTube;
using RimRound.Hediffs;
using RimRound.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace RimRound.ComplexLogistics
{
    /// <summary>
    /// Shared helper utilities for Stage 5 piped Flux / Void-Flux / Dairy / Stabilizer networks,
    /// including sticky Void carrier grime, wall-blocked raycasting, and reactor siphoning detection.
    /// </summary>
    public static class FluxLogisticsUtility
    {
        public const string FluxNetDefName = "RR_GluttoniumFluxNet";
        public const string VoidFluxNetDefName = "RR_VoidFluxNet";
        public const string DairyNetDefName = "RR_DairyPipeNet";
        public const string StabilizerNetDefName = "RR_StabilizerPipeNet";

        /// <summary>External mod hooks (e.g. Rimatomics RadSuit/MOPP/PotassiumIodide) returning 0..1 Flux shielding.</summary>
        public static readonly List<Func<Pawn, float>> CustomFluxProtectionEvaluators = new List<Func<Pawn, float>>();

        /// <summary>External mod hooks (e.g. Rimatomics Building_RadDetector) notified when a Flux field pulses.</summary>
        public static readonly List<Action<Map, IntVec3, float, float>> OnFluxFieldEmitted = new List<Action<Map, IntVec3, float, float>>();

        public static float GetExternalFluxProtection(Pawn p)
        {
            if (p == null || CustomFluxProtectionEvaluators.Count == 0)
                return 0f;
            float best = 0f;
            for (int i = 0; i < CustomFluxProtectionEvaluators.Count; i++)
            {
                try
                {
                    float val = Mathf.Clamp01(CustomFluxProtectionEvaluators[i](p));
                    if (val > best)
                        best = val;
                }
                catch { }
            }
            return best;
        }

        public static void NotifyFluxFieldEmitted(Map map, IntVec3 pos, float radius, float strength)
        {
            if (map == null || strength <= 0f || OnFluxFieldEmitted.Count == 0)
                return;
            for (int i = 0; i < OnFluxFieldEmitted.Count; i++)
            {
                try { OnFluxFieldEmitted[i](map, pos, radius, strength); } catch { }
            }
        }

        public static PipeSystem.CompResource GetPipeComp(Thing thing, string netDefName)
        {
            if (!(thing is ThingWithComps twc) || twc.AllComps == null)
                return null;
            for (int i = 0; i < twc.AllComps.Count; i++)
            {
                if (twc.AllComps[i] is PipeSystem.CompResource cr && cr.Props?.pipeNet?.defName == netDefName)
                    return cr;
            }
            return null;
        }

        public static PipeSystem.PipeNet FindPipeNetNear(Map map, IntVec3 center, float radius, string netDefName)
        {
            if (map == null || !center.InBounds(map))
                return null;
            PipeSystem.PipeNetDef netDef = DefDatabase<PipeSystem.PipeNetDef>.GetNamedSilentFail(netDefName);
            if (netDef == null)
                return null;
            PipeSystem.PipeNetManager mgr = map.GetComponent<PipeSystem.PipeNetManager>();
            if (mgr == null)
                return null;

            PipeSystem.PipeNet best = null;
            float bestStored = -1f;
            foreach (IntVec3 c in GenRadial.RadialCellsAround(center, radius, useCenter: true))
            {
                if (!c.InBounds(map)) continue;
                PipeSystem.PipeNet net = mgr.GetPipeNetAt(c, netDef);
                if (net != null && net.Stored > bestStored)
                {
                    bestStored = net.Stored;
                    best = net;
                }
            }
            return best;
        }

        public static bool HasUnroofedExhaustStackOnNet(PipeSystem.PipeNet net, out Thing exhaustStack)
        {
            exhaustStack = null;
            if (net == null || net.connectors == null)
                return false;
            for (int i = 0; i < net.connectors.Count; i++)
            {
                Thing t = net.connectors[i]?.parent;
                if (t != null && t.Spawned && t.Map != null && t.def.defName == "RR_EmergencyExhaustStack" && !t.Position.Roofed(t.Map))
                {
                    exhaustStack = t;
                    return true;
                }
            }
            return false;
        }

        public static bool IsReactorSiphoned(Map map, IntVec3 pos, float searchRadius = 5.5f)
        {
            if (map == null)
                return false;
            ThingDef siphonDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_FluxSiphon");
            if (siphonDef == null)
                return false;
            List<Thing> siphons = map.listerThings.ThingsOfDef(siphonDef);
            float rSq = searchRadius * searchRadius;
            for (int i = 0; i < siphons.Count; i++)
            {
                if (siphons[i] is Building_FluxSiphon s && s.Active && s.Position.DistanceToSquared(pos) <= rSq)
                    return true;
            }
            return false;
        }

        public static float ComputeWallTransmission(IntVec3 from, IntVec3 to, Map map, bool bioferriteBlocksFully = false)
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
                    if (bioferriteBlocksFully && IsBioferriteStructure(edifice))
                        return 0f;
                    factor *= 0.16f;
                    if (factor < 0.02f)
                        return 0f;
                }
                else if (edifice.def.Fillage == FillCategory.Partial)
                {
                    factor *= 0.80f;
                }
            }
            return factor;
        }

        public static bool IsBioferriteStructure(Thing t)
        {
            if (t == null) return false;
            if (t.Stuff != null && t.Stuff.defName == "Bioferrite")
                return true;
            string dn = t.def.defName;
            return dn.IndexOf("Bioferrite", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// Applies standard Gluttonium Flux dose (organic gain or hidden android carrier dust)
        /// plus optional immobilizing RR_GasPressure.
        /// </summary>
        public static void ApplyFluxDose(Pawn p, float exposureDose, float gasPressureDose = 0f, bool isVoidFlux = false)
        {
            if (p == null || p.Dead || p.health?.hediffSet == null)
                return;

            bool organic = Hediff_GluttoniumExposure.SupportsGluttoniumWeightGain(p);
            float resist = organic ? Mathf.Clamp01(p.GetStatValue(StatDefOf.ToxicResistance)) : 0f;
            float extShield = organic ? GetExternalFluxProtection(p) : 0f;
            float totalResist = Mathf.Clamp01(1f - (1f - resist) * (1f - extShield));
            float effExp = exposureDose * (organic ? (1f - totalResist) : 2.1f);
            float maxCap = organic ? 1.5f : 5.0f;

            if (effExp > 0.0005f)
            {
                Hediff exp = Utilities.HediffUtility.GetHediffOfDefFrom(Defs.HediffDefOf.RR_GluttoniumExposure, p);
                if (exp == null)
                {
                    exp = HediffMaker.MakeHediff(Defs.HediffDefOf.RR_GluttoniumExposure, p);
                    exp.Severity = Mathf.Min(maxCap, effExp);
                    p.health.AddHediff(exp);
                }
                else
                {
                    exp.Severity = Mathf.Min(maxCap, exp.Severity + effExp);
                }
            }

            if (gasPressureDose > 0.001f && organic)
            {
                HediffDef gasDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_GasPressure");
                if (gasDef != null)
                {
                    Hediff gh = p.health.hediffSet.GetFirstHediffOfDef(gasDef);
                    if (gh == null)
                    {
                        gh = HediffMaker.MakeHediff(gasDef, p);
                        gh.Severity = Mathf.Min(1.0f, gasPressureDose);
                        p.health.AddHediff(gh);
                    }
                    else
                    {
                        gh.Severity = Mathf.Min(1.0f, gh.Severity + gasPressureDose);
                    }
                }
            }

            if (isVoidFlux)
            {
                if (organic)
                {
                    HediffDef vsDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_VoidSaturation");
                    if (vsDef != null)
                    {
                        Hediff vh = p.health.hediffSet.GetFirstHediffOfDef(vsDef);
                        if (vh == null)
                        {
                            vh = HediffMaker.MakeHediff(vsDef, p);
                            vh.Severity = Mathf.Min(1f, exposureDose * 0.65f);
                            p.health.AddHediff(vh);
                        }
                        else
                        {
                            vh.Severity = Mathf.Min(1f, vh.Severity + exposureDose * 0.65f);
                        }
                    }

                    HediffDef meldDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_MeldOvergrowth");
                    if (meldDef != null && exposureDose >= 0.04f)
                    {
                        Hediff mh = p.health.hediffSet.GetFirstHediffOfDef(meldDef);
                        if (mh == null)
                        {
                            mh = HediffMaker.MakeHediff(meldDef, p);
                            mh.Severity = Mathf.Min(1f, exposureDose * 0.25f);
                            p.health.AddHediff(mh);
                        }
                        else
                        {
                            mh.Severity = Mathf.Min(1f, mh.Severity + exposureDose * 0.25f);
                        }
                    }
                }
                else
                {
                    // Spec §5.2 (4): Immune androids/mechs soaked in Void Flux collect sticky Void Carrier Grime
                    // that agitates contained Anomaly entities and requires a Bioferrite Decon Arch to scrub!
                    HediffDef grimeDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_VoidCarrierGrime");
                    if (grimeDef != null)
                    {
                        Hediff gr = p.health.hediffSet.GetFirstHediffOfDef(grimeDef);
                        if (gr == null)
                        {
                            gr = HediffMaker.MakeHediff(grimeDef, p);
                            gr.Severity = Mathf.Min(1f, exposureDose * 0.8f);
                            p.health.AddHediff(gr);
                        }
                        else
                        {
                            gr.Severity = Mathf.Min(1f, gr.Severity + exposureDose * 0.8f);
                        }
                    }
                }
            }
        }

        public static void TriggerFluxRupture(Map map, IntVec3 pos, float storedFlux, bool isVoidFlux)
        {
            if (map == null || !pos.InBounds(map))
                return;

            float radius = Mathf.Clamp(3.2f + storedFlux * 0.04f, 3.2f, 9.5f);
            float intensity = Mathf.Clamp(0.25f + storedFlux * 0.012f, 0.25f, 1.4f);

            if (!isVoidFlux)
            {
                // Standard Flux rupture -> instant room burst of RR_GasPressure (5% Moving) + heavy RR_GluttoniumExposure
                MapComp_RRGasGrid gas = map.GetComponent<MapComp_RRGasGrid>();
                if (gas != null)
                {
                    foreach (IntVec3 c in GenRadial.RadialCellsAround(pos, Mathf.Min(radius, 5.5f), useCenter: true))
                    {
                        if (c.InBounds(map) && c.Walkable(map))
                            gas.AddGas(c, RRGasType.fatteningGas, Mathf.RoundToInt(95f * intensity), canOverflow: true);
                    }
                }
                FleckMaker.ThrowDustPuffThick(pos.ToVector3Shifted(), map, 2.4f, new Color(0.35f, 0.95f, 0.30f, 0.70f));

                foreach (Pawn p in map.mapPawns.AllPawnsSpawned)
                {
                    if (p == null || p.Dead || !p.Position.InHorDistOf(pos, radius))
                        continue;
                    float wt = ComputeWallTransmission(pos, p.Position, map);
                    if (wt <= 0.05f) continue;
                    ApplyFluxDose(p, 0.45f * intensity * wt, gasPressureDose: 0.92f * wt, isVoidFlux: false);
                }
            }
            else
            {
                // Void Flux rupture -> bursts RR_MeldAerosol + triggers RR_FleshFloor creep across adjacent tiles!
                FleckMaker.ThrowDustPuffThick(pos.ToVector3Shifted(), map, 2.8f, new Color(0.75f, 0.22f, 0.82f, 0.75f));
                HediffDef aeroDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_MeldAerosol");
                TerrainDef fleshFloor = DefDatabase<TerrainDef>.GetNamedSilentFail("RR_FleshFloor");

                foreach (IntVec3 c in GenRadial.RadialCellsAround(pos, Mathf.Min(radius, 4.5f), useCenter: true))
                {
                    if (!c.InBounds(map)) continue;
                    TerrainDef cur = map.terrainGrid.TerrainAt(c);
                    if (fleshFloor != null && cur != null && !cur.IsWater && !cur.bridge && Rand.Chance(0.55f))
                        map.terrainGrid.SetTerrain(c, fleshFloor);
                    if (c.Walkable(map) && Rand.Chance(0.35f))
                        FilthMaker.TryMakeFilth(c, map, ThingDefOf.Filth_Blood);
                }

                foreach (Pawn p in map.mapPawns.AllPawnsSpawned)
                {
                    if (p == null || p.Dead || !p.Position.InHorDistOf(pos, radius))
                        continue;
                    float wt = ComputeWallTransmission(pos, p.Position, map, bioferriteBlocksFully: true);
                    if (wt <= 0.05f) continue;
                    ApplyFluxDose(p, 0.40f * intensity * wt, gasPressureDose: 0.45f * wt, isVoidFlux: true);
                    if (aeroDef != null && Hediff_GluttoniumExposure.SupportsGluttoniumWeightGain(p))
                    {
                        Hediff ah = p.health.hediffSet.GetFirstHediffOfDef(aeroDef);
                        if (ah == null)
                        {
                            ah = HediffMaker.MakeHediff(aeroDef, p);
                            ah.Severity = Mathf.Min(0.85f, 0.35f * intensity * wt);
                            p.health.AddHediff(ah);
                        }
                        else
                        {
                            ah.Severity = Mathf.Min(1.0f, ah.Severity + 0.35f * intensity * wt);
                        }
                    }
                }
            }
        }
    }

    // -------------------------------------------------------------------------
    // Sticky Void Carrier Grime Hediff (Androids/Mechs soaked in Void Flux)
    // Agitates nearby contained Anomaly entities until scrubbed by Bioferrite Decon Arch!
    // -------------------------------------------------------------------------
    public class Hediff_VoidCarrierGrime : Hediff
    {
        public override void Tick()
        {
            base.Tick();
            if (pawn == null || pawn.Dead || !pawn.Spawned || pawn.Map == null)
                return;

            if (!pawn.IsHashIntervalTick(180))
                return;

            // Very sticky: barely decays on its own! Needs a Bioferrite-upgraded Decon Arch to scrub cleanly.
            Severity = Mathf.Max(0f, Severity - 0.00015f);
            if (Severity <= 0.001f)
            {
                pawn.health.RemoveHediff(this);
                return;
            }

            if (Rand.Chance(0.30f))
            {
                FleckMaker.ThrowDustPuffThick(pawn.DrawPos, pawn.Map, 0.65f, new Color(0.68f, 0.25f, 0.85f, 0.45f));
            }

            // Agitate nearby contained Anomaly entities on Holding Platforms!
            if (ModsConfig.AnomalyActive && Severity >= 0.15f)
            {
                foreach (Thing t in GenRadial.RadialDistinctThingsAround(pawn.Position, pawn.Map, 6.5f, useCenter: false))
                {
                    if (t is Building_HoldingPlatform hp && hp.Occupied && hp.HeldPawn != null)
                    {
                        CompHoldingPlatformTarget targetComp = hp.HeldPawn.TryGetComp<CompHoldingPlatformTarget>();
                        if (targetComp != null)
                        {
                            // Nudge escape tension & emit ominous sparks around the agitated entity
                            FleckMaker.ThrowMicroSparks(hp.DrawPos, pawn.Map);
                            if (Rand.Chance(0.08f * Severity))
                            {
                                hp.TakeDamage(new DamageInfo(DamageDefOf.Scratch, 6f));
                                Messages.Message(
                                    $"{pawn.LabelShort}'s sticky Void Flux hull grime agitated the contained {hp.HeldPawn.LabelShort}!",
                                    new LookTargets(hp),
                                    MessageTypeDefOf.CautionInput,
                                    historical: false);
                            }
                        }
                    }
                }
            }
        }

        public override string TipStringExtra =>
            $"Sticky anomalous Void Flux grime clinging to chassis ({Severity:P0}). Agitates nearby contained Anomaly entities. Scrub with a Bioferrite-upgraded Gluttonium Decon Arch.";
    }

    // -------------------------------------------------------------------------
    // Containment Friction Comp for Lead-Lined & Bioferrite Flux Conduits
    // - Ambient corridor heat when pressurized
    // - Fouling/wear requiring Metabolic Technician scrubbing
    // - Cross-contamination corrosion if Void Flux touches Lead-Lined conduit
    // - Catastrophic pipe rupture on KillFinalize
    // -------------------------------------------------------------------------
    public class CompProperties_FluxPipeHazard : CompProperties
    {
        public bool isVoidPipe = false;
        public float heatPerPulse = 2.2f;
        public float foulingPerPulse = 0.0018f;

        public CompProperties_FluxPipeHazard()
        {
            compClass = typeof(Comp_FluxPipeHazard);
        }
    }

    public class Comp_FluxPipeHazard : ThingComp
    {
        public float fouling = 0f; // 0..1.0
        private PipeSystem.CompResource pipeComp;

        public CompProperties_FluxPipeHazard Props => (CompProperties_FluxPipeHazard)props;
        public bool NeedsScrubbing => fouling >= 0.35f;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            pipeComp = parent.GetComp<PipeSystem.CompResource>();
        }

        public override void CompTickRare()
        {
            base.CompTickRare();
            TickHazard(250);
        }

        public override void CompTick()
        {
            base.CompTick();
            if (parent.IsHashIntervalTick(250))
                TickHazard(250);
        }

        private float lastKnownStored;

        private void TickHazard(int delta)
        {
            if (!parent.Spawned || parent.Map == null)
                return;
            PipeSystem.PipeNet net = pipeComp?.PipeNet;
            lastKnownStored = net?.Stored ?? 0f;
            if (net == null || net.Stored <= 0.5f)
                return;

            float pressureFactor = Mathf.Clamp(net.Stored / 60f, 0.3f, 2.2f);

            // 1. Steady ambient corridor heat
            GenTemperature.PushHeat(parent.Position, parent.Map, Props.heatPerPulse * pressureFactor * (1f + fouling));

            // 2. Gradual fouling / wear
            fouling = Mathf.Clamp01(fouling + Props.foulingPerPulse * pressureFactor);
            if (fouling >= 0.85f && Rand.Chance(0.12f))
            {
                // Severe unserviced fouling erodes pipe HP & leaks trace fumes
                parent.TakeDamage(new DamageInfo(DamageDefOf.Deterioration, 2f));
                if (Props.isVoidPipe)
                    FleckMaker.ThrowDustPuffThick(parent.DrawPos, parent.Map, 0.8f, new Color(0.75f, 0.25f, 0.85f, 0.45f));
                else
                    FleckMaker.ThrowSmoke(parent.DrawPos, parent.Map, 0.65f);
            }

            // 3. Spec §4: Void Flux cross-contamination corrosion on standalone Lead-Lined conduits!
            // Skip shared multi-net hub buildings (IFP, Siphon, Exhaust Stack) that intentionally carry both nets.
            if (!Props.isVoidPipe && ModsConfig.AnomalyActive && !CellHasMultiNetHub(parent.Map, parent.Position))
            {
                if (HasAdjacentVoidConduit(parent.Map, parent.Position, out PipeSystem.PipeNet nearVoid) && nearVoid.Stored > 1f)
                {
                    parent.TakeDamage(new DamageInfo(DamageDefOf.AcidBurn, 14f));
                    FleckMaker.ThrowMicroSparks(parent.DrawPos, parent.Map);
                }
            }
        }

        private static bool CellHasMultiNetHub(Map map, IntVec3 cell)
        {
            if (!cell.InBounds(map))
                return false;
            List<Thing> things = cell.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                ThingDef def = things[i]?.def;
                if (def?.comps == null)
                    continue;
                bool hasStd = false;
                bool hasVoid = false;
                for (int c = 0; c < def.comps.Count; c++)
                {
                    if (def.comps[c] is PipeSystem.CompProperties_Resource res && res.pipeNet != null)
                    {
                        if (res.pipeNet.defName == FluxLogisticsUtility.FluxNetDefName)
                            hasStd = true;
                        else if (res.pipeNet.defName == FluxLogisticsUtility.VoidFluxNetDefName)
                            hasVoid = true;
                    }
                }
                if (hasStd && hasVoid)
                    return true;
            }
            return false;
        }

        private static bool HasAdjacentVoidConduit(Map map, IntVec3 center, out PipeSystem.PipeNet voidNet)
        {
            voidNet = null;
            for (int i = 0; i < GenAdj.CardinalDirectionsAndInside.Length; i++)
            {
                IntVec3 c = center + GenAdj.CardinalDirectionsAndInside[i];
                if (!c.InBounds(map) || CellHasMultiNetHub(map, c))
                    continue;
                List<Thing> things = c.GetThingList(map);
                for (int j = 0; j < things.Count; j++)
                {
                    ThingWithComps twc = things[j] as ThingWithComps;
                    if (twc?.def?.comps == null)
                        continue;
                    var resList = twc.AllComps;
                    for (int k = 0; k < resList.Count; k++)
                    {
                        if (resList[k] is PipeSystem.CompResource cr &&
                            cr.Props?.pipeNet?.defName == FluxLogisticsUtility.VoidFluxNetDefName &&
                            cr.PipeNet != null && cr.PipeNet.Stored > 1f)
                        {
                            voidNet = cr.PipeNet;
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        public override void PostDeSpawn(Map map, DestroyMode mode)
        {
            if (pipeComp?.PipeNet != null)
                lastKnownStored = pipeComp.PipeNet.Stored;
            base.PostDeSpawn(map, mode);
        }

        public override void PostDestroy(DestroyMode mode, Map previousMap)
        {
            base.PostDestroy(mode, previousMap);
            if (mode == DestroyMode.KillFinalize && previousMap != null)
            {
                float stored = pipeComp?.PipeNet?.Stored ?? lastKnownStored;
                if (stored <= 0.5f)
                    return;
                float segmentDump = Mathf.Clamp(stored * 0.25f, 8f, 65f);
                pipeComp?.PipeNet?.DrawAmongStorage(segmentDump, out _, null, drawFromOverflow: true);
                FluxLogisticsUtility.TriggerFluxRupture(previousMap, parent.Position, segmentDump, Props.isVoidPipe);
            }
        }

        public void ScrubClean(Pawn worker)
        {
            float scrubbed = fouling;
            fouling = 0f;
            if (parent.HitPoints < parent.MaxHitPoints)
                parent.HitPoints = Mathf.Min(parent.MaxHitPoints, parent.HitPoints + 25);

            if (scrubbed >= 0.4f && worker != null)
            {
                float data = FeederIdeologyUtility.IsMetabolicTechnician(worker) ? 2.5f : 1.0f;
                GameComponent_IFPResearch.Instance?.AddData(data, null, notify: false);
            }
        }

        public override string CompInspectStringExtra()
        {
            if (fouling >= 0.15f)
                return $"Conduit fouling: {fouling:P0}{(NeedsScrubbing ? " (needs servicing)" : "")}";
            return null;
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref fouling, "fluxPipeFouling", 0f);
        }
    }

    public class WorkGiver_ScrubFluxPipe : WorkGiver_Scanner
    {
        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            Map map = pawn?.Map;
            if (map == null) yield break;
            foreach (string defName in new[] { "RR_LeadFluxPipe", "RR_BioferriteVoidPipe", "RR_FluxAccumulator", "RR_VoidFluxAccumulator" })
            {
                ThingDef td = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
                if (td == null) continue;
                List<Thing> list = map.listerThings.ThingsOfDef(td);
                for (int i = 0; i < list.Count; i++)
                {
                    Comp_FluxPipeHazard hz = list[i].TryGetComp<Comp_FluxPipeHazard>();
                    if (hz != null && hz.NeedsScrubbing)
                        yield return list[i];
                }
            }
        }

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            Comp_FluxPipeHazard hz = t?.TryGetComp<Comp_FluxPipeHazard>();
            if (hz == null || (!forced && !hz.NeedsScrubbing) || hz.fouling < 0.15f)
                return false;
            return !t.IsForbidden(pawn) && pawn.CanReserveAndReach(t, PathEndMode.Touch, Danger.Some, 1, -1, null, forced);
        }

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            JobDef jd = DefDatabase<JobDef>.GetNamedSilentFail("RR_ScrubFluxPipe");
            return jd != null ? JobMaker.MakeJob(jd, t) : null;
        }
    }

    public class JobDriver_ScrubFluxPipe : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

            Toil scrub = ToilMaker.MakeToil("ScrubFluxPipe");
            bool isTech = FeederIdeologyUtility.IsMetabolicTechnician(pawn);
            scrub.defaultDuration = isTech ? 110 : 220;
            scrub.defaultCompleteMode = ToilCompleteMode.Delay;
            scrub.WithProgressBarToilDelay(TargetIndex.A);
            scrub.WithEffect(EffecterDefOf.Clean, TargetIndex.A);
            yield return scrub;

            yield return Toils_General.Do(() =>
            {
                TargetA.Thing?.TryGetComp<Comp_FluxPipeHazard>()?.ScrubClean(pawn);
            });
        }
    }

    public interface IHullSaturationStation
    {
        bool Online { get; }
        bool TryChargeOccupant(Pawn pawn, out float currentCharge);
    }

    // -------------------------------------------------------------------------
    // Powered Magnetic Flux Accumulator (300W / 450W Void)
    // Blackout / Solar Flare Bleed -> vents into room UNLESS Emergency Exhaust Stack is plumbed!
    // Also lets immune androids/mechs saturate their hulls directly (no separate booth needed!).
    // -------------------------------------------------------------------------
    public class Building_FluxAccumulator : Building, IHullSaturationStation
    {
        private CompPowerTrader powerComp;
        private CompFlickable flickComp;
        private PipeSystem.CompResourceStorage storageComp;
        private int lastBleedAlertTick = -99999;

        public new CompPowerTrader PowerComp => powerComp ?? (powerComp = GetComp<CompPowerTrader>());
        public CompFlickable FlickComp => flickComp ?? (flickComp = GetComp<CompFlickable>());
        public PipeSystem.CompResourceStorage StorageComp => storageComp ?? (storageComp = GetComp<PipeSystem.CompResourceStorage>());
        public bool IsVoidTank => def.defName == "RR_VoidFluxAccumulator";
        public bool Online => Spawned && Map != null
            && (PowerComp == null || PowerComp.PowerOn)
            && (FlickComp == null || FlickComp.SwitchIsOn);

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            powerComp = GetComp<CompPowerTrader>();
            flickComp = GetComp<CompFlickable>();
            storageComp = GetComp<PipeSystem.CompResourceStorage>();
        }

        public bool TryChargeOccupant(Pawn pawn, out float currentCharge)
        {
            currentCharge = 0f;
            if (!Online || pawn == null || pawn.Dead || Hediff_GluttoniumExposure.SupportsGluttoniumWeightGain(pawn))
                return false;
            PipeSystem.PipeNet net = StorageComp?.PipeNet;
            if (net == null || net.Stored < 0.5f)
                return false;

            net.DrawAmongStorage(1.2f, out float drawn, null, drawFromOverflow: true);
            if (drawn < 0.1f)
                return false;

            FluxLogisticsUtility.ApplyFluxDose(pawn, 0.25f * drawn, 0f, isVoidFlux: IsVoidTank);
            Hediff h = Utilities.HediffUtility.GetHediffOfDefFrom(Defs.HediffDefOf.RR_GluttoniumExposure, pawn);
            currentCharge = h?.Severity ?? 0f;
            FleckMaker.ThrowDustPuffThick(DrawPos, Map, 0.85f, IsVoidTank ? new Color(0.75f, 0.25f, 0.90f, 0.55f) : new Color(0.35f, 0.95f, 0.38f, 0.55f));
            return currentCharge < 4.98f;
        }

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption o in base.GetFloatMenuOptions(selPawn))
                yield return o;

            if (selPawn == null || !Online || Hediff_GluttoniumExposure.SupportsGluttoniumWeightGain(selPawn))
                yield break;
            if ((StorageComp?.PipeNet?.Stored ?? 0f) < 1f || !selPawn.CanReserveAndReach(this, PathEndMode.Touch, Danger.Some))
                yield break;

            float cur = Utilities.HediffUtility.GetHediffOfDefFrom(Defs.HediffDefOf.RR_GluttoniumExposure, selPawn)?.Severity ?? 0f;
            yield return new FloatMenuOption($"Saturate hull to 500% Flux carrier dust (currently {cur:P0})", () =>
            {
                JobDef jd = DefDatabase<JobDef>.GetNamedSilentFail("RR_UseCarrierBooth");
                if (jd != null)
                    selPawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(jd, this), JobTag.Misc);
            });
        }

        protected override void Tick()
        {
            base.Tick();
            if (!this.IsHashIntervalTick(120) || storageComp == null || storageComp.AmountStored <= 0.5f)
                return;

            bool containmentOnline = (powerComp == null || powerComp.PowerOn) && (flickComp == null || flickComp.SwitchIsOn);
            if (containmentOnline)
                return;

            // Magnetic containment lost (blackout, solar flare, or switched off)! Bleed stored flux!
            float bleed = Mathf.Min(storageComp.AmountStored, 4.5f);
            storageComp.DrawResource(bleed);

            if (FluxLogisticsUtility.HasUnroofedExhaustStackOnNet(storageComp.PipeNet, out Thing stack))
            {
                FleckMaker.ThrowSmoke(stack.DrawPos, Map, 2.2f);
                FleckMaker.ThrowDustPuffThick(stack.DrawPos, Map, 1.5f, IsVoidTank ? new Color(0.75f, 0.25f, 0.88f, 0.55f) : new Color(0.35f, 0.95f, 0.35f, 0.55f));
            }
            else
            {
                FluxLogisticsUtility.TriggerFluxRupture(Map, Position, bleed * 2.5f, IsVoidTank);
                if (Find.TickManager.TicksGame - lastBleedAlertTick > 2500)
                {
                    lastBleedAlertTick = Find.TickManager.TicksGame;
                    Messages.Message(
                        $"{LabelCap} lost magnetic containment power and is bleeding {(IsVoidTank ? "Void Flux" : "Gluttonium Flux")} into the room! Connect an exterior Emergency Exhaust Stack to flare safely.",
                        new LookTargets(this),
                        MessageTypeDefOf.ThreatSmall);
                }
            }
        }

        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder(base.GetInspectString());
            if (sb.Length > 0) sb.AppendLine();
            bool hasExhaust = FluxLogisticsUtility.HasUnroofedExhaustStackOnNet(StorageComp?.PipeNet, out _);
            sb.Append(hasExhaust
                ? "Blackout safety: Protected by exterior Emergency Exhaust Stack"
                : "Blackout safety: UNPROTECTED (connect an exterior Emergency Exhaust Stack!)");
            if (Online && (StorageComp?.PipeNet?.Stored ?? 0f) >= 1f)
            {
                sb.AppendLine();
                sb.Append("Android carrier dust: Immune androids can right-click to saturate hull.");
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// Displays the unified 5.5-cell reactor siphon radius and green tether lines to in-range cores.
    /// </summary>
    public class PlaceWorker_FluxSiphonRadius : PlaceWorker
    {
        public override void DrawGhost(ThingDef def, IntVec3 center, Rot4 rot, Color ghostCol, Thing thing = null)
        {
            GenDraw.DrawRadiusRing(center, Building_FluxSiphon.SiphonRadius, new Color(0.32f, 0.90f, 0.44f));
            Map map = Find.CurrentMap;
            if (map == null) return;
            foreach (Thing t in GenRadial.RadialDistinctThingsAround(center, map, Building_FluxSiphon.SiphonRadius, useCenter: false))
            {
                if (t is Building_GluttoniumFluxReactor || (t != null && t.GetType().FullName != null && t.GetType().FullName.Contains("Core_Gluttonium")))
                    GenDraw.DrawLineBetween(center.ToVector3Shifted(), t.TrueCenter(), SimpleColor.Green);
            }
        }
    }

    // -------------------------------------------------------------------------
    // Flux Siphon (RR_FluxSiphon): Bolts next to any Flux / Rimatomics Reactor
    // Draws radiation into RR_GluttoniumFluxNet (& RR_VoidFluxNet) while reducing ambient leakage!
    // -------------------------------------------------------------------------
    public class Building_FluxSiphon : Building
    {
        public const float SiphonRadius = 5.5f;

        private CompPowerTrader powerComp;
        private CompFlickable flickComp;
        private PipeSystem.CompResource stdFluxComp;
        private PipeSystem.CompResource voidFluxComp;
        private float lastStdRate;
        private float lastVoidRate;

        // Reflection hook for RimRoundRimatomics reactor subclasses (zero circular dependency!)
        private static bool checkedRimaProps;
        private static PropertyInfo rimaStdFluxProp;
        private static PropertyInfo rimaVoidFluxProp;
        private static PropertyInfo rimaCoreFinalFluxProp;

        public bool Active => Spawned && Map != null
            && (powerComp == null || powerComp.PowerOn)
            && (flickComp == null || flickComp.SwitchIsOn);

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            powerComp = GetComp<CompPowerTrader>();
            flickComp = GetComp<CompFlickable>();
            stdFluxComp = FluxLogisticsUtility.GetPipeComp(this, FluxLogisticsUtility.FluxNetDefName);
            voidFluxComp = FluxLogisticsUtility.GetPipeComp(this, FluxLogisticsUtility.VoidFluxNetDefName);
        }

        private static void EnsureRimaHooks()
        {
            if (checkedRimaProps) return;
            checkedRimaProps = true;
            Type rrBase = GenTypes.GetTypeInAnyAssembly("RimRoundRimatomics.Core_GluttoniumBase");
            if (rrBase != null)
            {
                rimaStdFluxProp = rrBase.GetProperty("SiphonableStdFluxPerPulse", BindingFlags.Public | BindingFlags.Instance);
                rimaVoidFluxProp = rrBase.GetProperty("SiphonableVoidFluxPerPulse", BindingFlags.Public | BindingFlags.Instance);
            }
            Type rCore = GenTypes.GetTypeInAnyAssembly("Rimatomics.reactorCore");
            rimaCoreFinalFluxProp = rCore?.GetProperty("FinalFlux", BindingFlags.Public | BindingFlags.Instance);
        }

        protected override void Tick()
        {
            base.Tick();
            if (!Active || !this.IsHashIntervalTick(120))
                return;

            EnsureRimaHooks();
            float stdGen = 0f;
            float voidGen = 0f;

            // Unified 5.5-cell radius matching Core_GluttoniumBase, Building_GluttoniumFluxReactor, and PlaceWorker_FluxSiphonRadius!
            foreach (Thing t in GenRadial.RadialDistinctThingsAround(Position, Map, SiphonRadius, useCenter: false))
            {
                if (t is Building_GluttoniumFluxReactor gfr && gfr.Active)
                {
                    stdGen += 3.2f * gfr.fluxThrottle;
                }
                else if (rimaStdFluxProp != null && rimaStdFluxProp.DeclaringType.IsInstanceOfType(t))
                {
                    try
                    {
                        stdGen += Convert.ToSingle(rimaStdFluxProp.GetValue(t));
                        if (rimaVoidFluxProp != null)
                            voidGen += Convert.ToSingle(rimaVoidFluxProp.GetValue(t));
                    }
                    catch { }
                }
                else if (rimaCoreFinalFluxProp != null && rimaCoreFinalFluxProp.DeclaringType.IsInstanceOfType(t))
                {
                    // Even vanilla Rimatomics reactors provide modest stray neutron flux to a siphon!
                    try
                    {
                        float f = Convert.ToSingle(rimaCoreFinalFluxProp.GetValue(t));
                        if (f > 0.05f)
                            stdGen += f * 2.5f;
                    }
                    catch { }
                }
            }

            lastStdRate = stdGen;
            lastVoidRate = voidGen;

            if (stdGen > 0.01f && stdFluxComp?.PipeNet != null)
                stdFluxComp.PipeNet.DistributeAmongStorage(stdGen, out _);
            if (voidGen > 0.01f && voidFluxComp?.PipeNet != null)
                voidFluxComp.PipeNet.DistributeAmongStorage(voidGen, out _);

            if ((stdGen > 0.1f || voidGen > 0.1f) && Rand.Chance(0.35f))
                FleckMaker.ThrowDustPuffThick(DrawPos, Map, 0.7f, voidGen > 0.1f ? new Color(0.72f, 0.28f, 0.88f, 0.45f) : new Color(0.35f, 0.95f, 0.40f, 0.45f));
        }

        public override void DrawExtraSelectionOverlays()
        {
            base.DrawExtraSelectionOverlays();
            GenDraw.DrawRadiusRing(Position, SiphonRadius, new Color(0.32f, 0.90f, 0.44f));
        }

        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder(base.GetInspectString());
            if (sb.Length > 0) sb.AppendLine();
            if (!Active)
                sb.Append("Flux siphon offline.");
            else if (lastStdRate <= 0.01f && lastVoidRate <= 0.01f)
                sb.Append($"No active Flux or Rimatomics reactor core within {SiphonRadius:F1} cells.");
            else
                sb.Append($"Siphoning: +{lastStdRate:F1} Fx/pulse" + (lastVoidRate > 0.01f ? $" | +{lastVoidRate:F1} VFx/pulse" : "") + " (cuts ambient room radiation 65%)");
            return sb.ToString();
        }
    }

    // -------------------------------------------------------------------------
    // Refrigerated Dairy Tank (RR_DairyTank) with Closed-Loop FoodNet Feed Toggle!
    // -------------------------------------------------------------------------
    public class Building_DairyTank : Building
    {
        public bool closedLoopToFoodNet = false;
        public bool bottleAsWeirdMilk = false;
        private CompPowerTrader powerComp;
        private PipeSystem.CompResourceStorage dairyStorage;

        public PipeSystem.CompResourceStorage StorageComp => dairyStorage ?? (dairyStorage = GetComp<PipeSystem.CompResourceStorage>());

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            powerComp = GetComp<CompPowerTrader>();
            dairyStorage = GetComp<PipeSystem.CompResourceStorage>();
        }

        protected override void Tick()
        {
            base.Tick();
            if (!this.IsHashIntervalTick(180) || dairyStorage == null || dairyStorage.AmountStored < 1f)
                return;
            if (powerComp != null && !powerComp.PowerOn)
                return;

            if (closedLoopToFoodNet)
            {
                // Push stored milk directly into connected RimRound FoodNet for closed-loop feeding!
                float take = Mathf.Min(dairyStorage.AmountStored, 4f);
                float nutrition = take * 0.10f; // Dense fortified dairy nutrition
                if (TryInjectIntoFoodNet(nutrition))
                {
                    dairyStorage.DrawResource(take);
                }
            }
        }

        private bool TryInjectIntoFoodNet(float nutrition)
        {
            if (Map == null || nutrition <= 0.001f)
                return false;
            // Direct first-class deposit into both FoodNet v1 and FoodNet v2 (rich concentrated dairy density = 0.55 L/nut)!
            IFoodNetworkAccess fnAccess = FoodNetworkAccess.Current;
            if (fnAccess != null && fnAccess.FreeCapacity(this) >= nutrition * 0.55f)
            {
                if (fnAccess.TryStore(this, nutrition, 0.55f))
                    return true;
            }
            return false;
        }

        public void BottleMilk(int maxCount, bool asWeirdMilk)
        {
            if (Map == null || StorageComp == null || StorageComp.AmountStored < 1f)
                return;
            int count = Mathf.Min(maxCount, Mathf.FloorToInt(StorageComp.AmountStored));
            if (count <= 0) return;
            ThingDef def = asWeirdMilk
                ? (DefDatabase<ThingDef>.GetNamedSilentFail("RR_WeirdMilk") ?? DefDatabase<ThingDef>.GetNamedSilentFail("Milk"))
                : (DefDatabase<ThingDef>.GetNamedSilentFail("SEX_BreastMilk") ?? DefDatabase<ThingDef>.GetNamedSilentFail("HumanMilk") ?? DefDatabase<ThingDef>.GetNamedSilentFail("Milk"));
            if (def == null) return;
            StorageComp.DrawResource(count);
            int limit = Mathf.Max(1, def.stackLimit);
            while (count > 0)
            {
                Thing t = ThingMaker.MakeThing(def);
                t.stackCount = Mathf.Min(count, limit);
                count -= t.stackCount;
                GenPlace.TryPlaceThing(t, Position, Map, ThingPlaceMode.Near);
            }
        }

        public void EjectDairyStacks(bool asWeirdMilk) => BottleMilk(int.MaxValue, asWeirdMilk);

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
                yield return g;

            yield return new Command_Toggle
            {
                defaultLabel = "Closed-loop FoodNet",
                defaultDesc = "Continuously route stored dairy straight back into connected FoodNet slurry lines for closed-loop feeding.",
                icon = Utilities.Resources.FILL_STOMACH_ICON,
                isActive = () => closedLoopToFoodNet,
                toggleAction = () => closedLoopToFoodNet = !closedLoopToFoodNet
            };

            yield return new Command_Toggle
            {
                defaultLabel = bottleAsWeirdMilk ? "Bottle: Weird Milk" : "Bottle: Normal Milk",
                defaultDesc = "Toggle whether bottled dairy is drawn as normal Breast Milk or fattening Weird Milk.",
                icon = TexCommand.ForbidOff,
                isActive = () => bottleAsWeirdMilk,
                toggleAction = () => bottleAsWeirdMilk = !bottleAsWeirdMilk
            };

            if (StorageComp != null && StorageComp.AmountStored >= 1f)
            {
                yield return new Command_Action
                {
                    defaultLabel = $"Bottle {(bottleAsWeirdMilk ? "weird milk" : "milk")} ({Mathf.FloorToInt(StorageComp.AmountStored)})",
                    defaultDesc = "Eject stored dairy as bottled stacks.",
                    icon = Utilities.Resources.EMPTY_STOMACH_ICON,
                    action = () => EjectDairyStacks(asWeirdMilk: bottleAsWeirdMilk)
                };
            }
        }

        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder(base.GetInspectString());
            if (sb.Length > 0) sb.AppendLine();
            sb.Append($"Closed-loop FoodNet: {(closedLoopToFoodNet ? "ON" : "OFF")} | Bottle mode: {(bottleAsWeirdMilk ? "Weird Milk" : "Normal Milk")}");
            return sb.ToString();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref closedLoopToFoodNet, "closedLoopToFoodNet", false);
            Scribe_Values.Look(ref bottleAsWeirdMilk, "bottleAsWeirdMilk", false);
        }
    }

    // -------------------------------------------------------------------------
    // Central Pharma Manifold (RR_PharmaManifold)
    // True 3-tier pharmaceutical compounding & IV infusion hub (NOT a reskinned
    // generator!): stores REAL physical medications in its reagent chamber,
    // gates higher tiers behind IFP upgrades / research, consumes the ACTUAL
    // medication matching the active tier, and renders live reagent vial levels!
    // -------------------------------------------------------------------------
    public enum PharmaProtocolTier : byte
    {
        Tier1_ComfortSedative = 1,      // Ambrosia / PsychiteTea / SmokeleafJoint / Beer
        Tier2_GastricRelaxant = 2,      // Yayo / Flake / GoJuice / WakeUp / RR_Gluttonium
        Tier3_HyperStretch = 3          // Luciferium / RR_VoidGluttonium (real Tier III meds!)
    }

    [StaticConstructorOnStartup]
    public class Building_PharmaManifold : Building, IThingHolder
    {
        public ThingOwner<Thing> reagentChamber;
        public PharmaProtocolTier activeTier = PharmaProtocolTier.Tier1_ComfortSedative;
        public int targetStockTier1 = 10;
        public int targetStockTier2 = 10;
        public int targetStockTier3 = 6;
        public float bufferedDosesT1 = 0f;
        public float bufferedDosesT2 = 0f;
        public float bufferedDosesT3 = 0f;

        private CompPowerTrader powerComp;
        private CompFlickable flickComp;
        private PipeSystem.CompResource stabPipeComp;
        private int lastSuppliedBays;

        public static readonly string[] Tier1DrugDefs = new[] { "Ambrosia", "PsychiteTea", "SmokeleafJoint", "Beer" };
        public static readonly string[] Tier2DrugDefs = new[] { "Yayo", "Flake", "GoJuice", "WakeUp", "RR_Gluttonium" };
        public static readonly string[] Tier3DrugDefs = new[] { "Luciferium", "RR_VoidGluttonium" };

        private static readonly Material VialBgMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.10f, 0.11f, 0.13f, 0.92f));
        private static readonly Material VialT1Mat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.88f, 0.68f, 0.28f, 0.95f));
        private static readonly Material VialT2Mat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.32f, 0.80f, 0.88f, 0.95f));
        private static readonly Material VialT3Mat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.86f, 0.30f, 0.44f, 0.95f));

        public Building_PharmaManifold()
        {
            reagentChamber = new ThingOwner<Thing>(this, oneStackOnly: false, LookMode.Deep);
        }

        public ThingOwner GetDirectlyHeldThings() => reagentChamber;
        public void GetChildHolders(List<IThingHolder> outChildren) =>
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, GetDirectlyHeldThings());

        public bool Powered => Spawned && Map != null
            && (powerComp == null || powerComp.PowerOn)
            && (flickComp == null || flickComp.SwitchIsOn);

        public bool Active => Powered && HasUsableStockForTier(activeTier) && IsTierUnlocked(activeTier);

        public static string[] GetDrugDefsForTier(PharmaProtocolTier tier)
        {
            switch (tier)
            {
                case PharmaProtocolTier.Tier3_HyperStretch: return Tier3DrugDefs;
                case PharmaProtocolTier.Tier2_GastricRelaxant: return Tier2DrugDefs;
                default: return Tier1DrugDefs;
            }
        }

        public static float PulsesPerItem(PharmaProtocolTier tier)
        {
            switch (tier)
            {
                case PharmaProtocolTier.Tier3_HyperStretch: return 26f;
                case PharmaProtocolTier.Tier2_GastricRelaxant: return 34f;
                default: return 42f;
            }
        }

        public static string TierLabel(PharmaProtocolTier tier)
        {
            switch (tier)
            {
                case PharmaProtocolTier.Tier3_HyperStretch: return "Tier III — Luciferium / Void Hyper-Stretch";
                case PharmaProtocolTier.Tier2_GastricRelaxant: return "Tier II — Gastric Relaxant & Elasticity";
                default: return "Tier I — Comfort Sedative Drip";
            }
        }

        public static string TierShortName(PharmaProtocolTier tier)
        {
            switch (tier)
            {
                case PharmaProtocolTier.Tier3_HyperStretch: return "T3 Hyper-Stretch";
                case PharmaProtocolTier.Tier2_GastricRelaxant: return "T2 Gastric Relaxant";
                default: return "T1 Comfort Sedative";
            }
        }

        public static float StabilizationPowerForTier(PharmaProtocolTier tier)
        {
            switch (tier)
            {
                case PharmaProtocolTier.Tier3_HyperStretch: return 1.0f;
                case PharmaProtocolTier.Tier2_GastricRelaxant: return 0.76f;
                default: return 0.45f;
            }
        }

        public List<Building_FatteningPlatform> GetConnectedPlatforms()
        {
            List<Building_FatteningPlatform> list = new List<Building_FatteningPlatform>();
            if (stabPipeComp?.PipeNet?.connectors == null)
                return list;
            List<PipeSystem.CompResource> conns = stabPipeComp.PipeNet.connectors;
            for (int i = 0; i < conns.Count; i++)
            {
                if (conns[i]?.parent is Building_FatteningPlatform bp && !bp.Destroyed)
                    list.Add(bp);
            }
            return list;
        }

        public bool IsTierUnlocked(PharmaProtocolTier tier, out string lockReason)
        {
            lockReason = null;
            if (tier == PharmaProtocolTier.Tier1_ComfortSedative)
                return true;

            if (tier == PharmaProtocolTier.Tier2_GastricRelaxant)
            {
                if (GameComponent_IFPResearch.IsTechUnlocked("RR_Research_IFP_AdvancedDigestion"))
                    return true;
                lockReason = "Requires Complex R&D: Advanced Digestion (Tier II) at the Metabolic Control Console.";
                return false;
            }

            if (GameComponent_IFPResearch.IsTechUnlocked("RR_Research_IFP_SpacerGrade"))
                return true;
            lockReason = "Requires Complex R&D: Spacer-Grade IFP (Tier III) at the Metabolic Control Console.";
            return false;
        }

        public bool IsTierUnlocked(PharmaProtocolTier tier) => IsTierUnlocked(tier, out _);

        public int GetTargetStock(PharmaProtocolTier tier)
        {
            switch (tier)
            {
                case PharmaProtocolTier.Tier3_HyperStretch: return targetStockTier3;
                case PharmaProtocolTier.Tier2_GastricRelaxant: return targetStockTier2;
                default: return targetStockTier1;
            }
        }

        public void SetTargetStock(PharmaProtocolTier tier, int val)
        {
            val = Mathf.Clamp(val, 0, 30);
            switch (tier)
            {
                case PharmaProtocolTier.Tier3_HyperStretch: targetStockTier3 = val; break;
                case PharmaProtocolTier.Tier2_GastricRelaxant: targetStockTier2 = val; break;
                default: targetStockTier1 = val; break;
            }
        }

        public int GetStockedItems(PharmaProtocolTier tier)
        {
            if (reagentChamber == null) return 0;
            string[] allowed = GetDrugDefsForTier(tier);
            int total = 0;
            for (int i = 0; i < reagentChamber.Count; i++)
            {
                Thing t = reagentChamber[i];
                if (t != null && allowed.Contains(t.def.defName))
                    total += t.stackCount;
            }
            return total;
        }

        public float GetBufferedDoses(PharmaProtocolTier tier)
        {
            switch (tier)
            {
                case PharmaProtocolTier.Tier3_HyperStretch: return bufferedDosesT3;
                case PharmaProtocolTier.Tier2_GastricRelaxant: return bufferedDosesT2;
                default: return bufferedDosesT1;
            }
        }

        private void SetBufferedDoses(PharmaProtocolTier tier, float value)
        {
            value = Mathf.Max(0f, value);
            switch (tier)
            {
                case PharmaProtocolTier.Tier3_HyperStretch: bufferedDosesT3 = value; break;
                case PharmaProtocolTier.Tier2_GastricRelaxant: bufferedDosesT2 = value; break;
                default: bufferedDosesT1 = value; break;
            }
        }

        public bool HasUsableStockForTier(PharmaProtocolTier tier) =>
            GetBufferedDoses(tier) > 0.05f || GetStockedItems(tier) > 0;

        public bool AcceptsReagent(ThingDef def, out PharmaProtocolTier matchedTier)
        {
            matchedTier = PharmaProtocolTier.Tier1_ComfortSedative;
            if (def == null) return false;
            if (Tier3DrugDefs.Contains(def.defName)) { matchedTier = PharmaProtocolTier.Tier3_HyperStretch; return true; }
            if (Tier2DrugDefs.Contains(def.defName)) { matchedTier = PharmaProtocolTier.Tier2_GastricRelaxant; return true; }
            if (Tier1DrugDefs.Contains(def.defName)) { matchedTier = PharmaProtocolTier.Tier1_ComfortSedative; return true; }
            return false;
        }

        public int NeededCountForTier(PharmaProtocolTier tier)
        {
            if (!IsTierUnlocked(tier))
                return 0;
            return Mathf.Max(0, GetTargetStock(tier) - GetStockedItems(tier));
        }

        public bool NeedsAnyReagent()
        {
            return NeededCountForTier(PharmaProtocolTier.Tier1_ComfortSedative) > 0
                || NeededCountForTier(PharmaProtocolTier.Tier2_GastricRelaxant) > 0
                || NeededCountForTier(PharmaProtocolTier.Tier3_HyperStretch) > 0;
        }

        private bool TryConsumeDose(PharmaProtocolTier tier, float doseCost)
        {
            float buf = GetBufferedDoses(tier);
            if (buf < doseCost)
            {
                // Liquefy 1 real physical medication from reagentChamber for this exact tier!
                string[] allowed = GetDrugDefsForTier(tier);
                Thing source = null;
                for (int i = 0; i < reagentChamber.Count; i++)
                {
                    Thing t = reagentChamber[i];
                    if (t != null && t.stackCount > 0 && allowed.Contains(t.def.defName))
                    {
                        source = t;
                        break;
                    }
                }
                if (source == null)
                    return false;

                Thing split = source.SplitOff(1);
                split.Destroy(DestroyMode.Vanish);
                buf += PulsesPerItem(tier);
            }
            if (buf < doseCost)
                return false;
            SetBufferedDoses(tier, buf - doseCost);
            return true;
        }

        public void EjectAllReagents()
        {
            if (Map != null && reagentChamber != null && reagentChamber.Count > 0)
                reagentChamber.TryDropAll(Position, Map, ThingPlaceMode.Near);
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            powerComp = GetComp<CompPowerTrader>();
            flickComp = GetComp<CompFlickable>();
            stabPipeComp = FluxLogisticsUtility.GetPipeComp(this, FluxLogisticsUtility.StabilizerNetDefName);
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            EjectAllReagents();
            base.DeSpawn(mode);
        }

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            EjectAllReagents();
            base.Destroy(mode);
        }

        protected override void Tick()
        {
            base.Tick();
            if (!this.IsHashIntervalTick(120))
                return;

            lastSuppliedBays = 0;
            if (!Powered || stabPipeComp?.PipeNet == null || !IsTierUnlocked(activeTier))
                return;

            HediffDef stabDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_PlatformStabilized");
            float targetSev = activeTier == PharmaProtocolTier.Tier3_HyperStretch ? 0.94f
                : (activeTier == PharmaProtocolTier.Tier2_GastricRelaxant ? 0.60f : 0.28f);
            float powerVal = StabilizationPowerForTier(activeTier);
            bool isT3 = activeTier == PharmaProtocolTier.Tier3_HyperStretch;
            int tierInt = (int)activeTier;

            List<PipeSystem.CompResource> conns = stabPipeComp.PipeNet.connectors;
            for (int i = 0; i < conns.Count; i++)
            {
                if (!(conns[i]?.parent is Building_FatteningPlatform bp) || !bp.Feeding)
                    continue;
                if (bp.stabilizerDripThrottle <= 0.05f)
                    continue;

                Pawn held = bp.HeldPawn;
                if (held == null || held.Dead)
                    continue;

                float busEfficiency = bp.HasModule(IFPModuleId.PharmaInfusionBus) ? 0.50f : 1.0f;
                float doseCost = Mathf.Clamp(bp.stabilizerDripThrottle, 0.25f, 2f) * busEfficiency;
                if (!TryConsumeDose(activeTier, doseCost))
                    break;

                bp.ReceivePipedStabilizer(powerVal, isT3, tierInt);
                lastSuppliedBays++;

                if (stabDef != null)
                {
                    Hediff h = held.health.hediffSet.GetFirstHediffOfDef(stabDef);
                    if (h == null)
                    {
                        h = HediffMaker.MakeHediff(stabDef, held);
                        h.Severity = targetSev;
                        held.health.AddHediff(h);
                    }
                    else
                    {
                        h.Severity = targetSev;
                    }
                }

                // Tier I: bliss & joy boost. Tier II: gentle joy + elasticity (via ActivePipedStabilizerTier).
                // Tier III: active strain & trauma healing!
                if (held.needs?.joy != null && activeTier == PharmaProtocolTier.Tier1_ComfortSedative)
                    held.needs.joy.CurLevel = Mathf.Min(1f, held.needs.joy.CurLevel + 0.055f);
                else if (held.needs?.joy != null && activeTier == PharmaProtocolTier.Tier2_GastricRelaxant)
                    held.needs.joy.CurLevel = Mathf.Min(1f, held.needs.joy.CurLevel + 0.025f);
                else if (isT3)
                {
                    Hediff over = held.health.hediffSet.GetFirstHediffOfDef(DefDatabase<HediffDef>.GetNamedSilentFail("RR_Overfilled"));
                    if (over != null && over.Severity > 0.05f)
                        over.Severity = Mathf.Max(0.05f, over.Severity - 0.035f);
                }
            }
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);
            // Live reagent level bars aligned right over the 3 glass cylinders on the left bay of RR_PharmaManifold!
            float halfW = def.graphicData.drawSize.x * 0.5f;
            float halfH = def.graphicData.drawSize.y * 0.5f;
            float[] vialNormX = new[] { -0.50f, -0.26f, -0.02f };
            PharmaProtocolTier[] tiers = new[]
            {
                PharmaProtocolTier.Tier1_ComfortSedative,
                PharmaProtocolTier.Tier2_GastricRelaxant,
                PharmaProtocolTier.Tier3_HyperStretch
            };
            Material[] mats = new[] { VialT1Mat, VialT2Mat, VialT3Mat };

            for (int i = 0; i < 3; i++)
            {
                float maxRef = Mathf.Max(1f, GetTargetStock(tiers[i]));
                float curEquiv = GetStockedItems(tiers[i]) + (GetBufferedDoses(tiers[i]) / PulsesPerItem(tiers[i]));
                float pct = Mathf.Clamp01(curEquiv / maxRef);
                GenDraw.FillableBarRequest bar = new GenDraw.FillableBarRequest
                {
                    center = drawLoc + new Vector3(vialNormX[i] * halfW, 0.08f, 0.04f * halfH),
                    size = new Vector2(0.82f, 0.12f),
                    fillPercent = pct,
                    filledMat = mats[i],
                    unfilledMat = VialBgMat,
                    margin = 0.02f,
                    rotation = Rot4.East
                };
                GenDraw.DrawFillableBar(bar);
            }
        }

        // Protocol switching & reagent ejection live cleanly in ITab_PharmaManifold & Complex Console Tab 3!
        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
                yield return g;
        }

        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder(base.GetInspectString());
            if (sb.Length > 0) sb.AppendLine();
            sb.Append($"Active protocol: {TierLabel(activeTier)}");
            sb.AppendLine();
            int s1 = GetStockedItems(PharmaProtocolTier.Tier1_ComfortSedative);
            int s2 = GetStockedItems(PharmaProtocolTier.Tier2_GastricRelaxant);
            int s3 = GetStockedItems(PharmaProtocolTier.Tier3_HyperStretch);
            sb.Append($"Reagents: T1 {s1}/{targetStockTier1} | T2 {s2}/{targetStockTier2} | T3 {s3}/{targetStockTier3} | Piped bays: {lastSuppliedBays}");
            if (Powered && !HasUsableStockForTier(activeTier))
            {
                sb.AppendLine();
                sb.Append($"Needs {string.Join(" / ", GetDrugDefsForTier(activeTier))} for active protocol!");
            }
            return sb.ToString();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref reagentChamber, "reagentChamber", this);
            Scribe_Values.Look(ref activeTier, "pharmaProtocolTier", PharmaProtocolTier.Tier1_ComfortSedative);
            Scribe_Values.Look(ref targetStockTier1, "targetStockTier1", 10);
            Scribe_Values.Look(ref targetStockTier2, "targetStockTier2", 10);
            Scribe_Values.Look(ref targetStockTier3, "targetStockTier3", 6);
            Scribe_Values.Look(ref bufferedDosesT1, "bufferedDosesT1", 0f);
            Scribe_Values.Look(ref bufferedDosesT2, "bufferedDosesT2", 0f);
            Scribe_Values.Look(ref bufferedDosesT3, "bufferedDosesT3", 0f);
            if (Scribe.mode == LoadSaveMode.LoadingVars && reagentChamber == null)
                reagentChamber = new ThingOwner<Thing>(this, oneStackOnly: false, LookMode.Deep);
        }
    }

    public class WorkGiver_LoadPharmaManifold : WorkGiver_Scanner
    {
        public override ThingRequest PotentialWorkThingRequest =>
            ThingRequest.ForDef(DefDatabase<ThingDef>.GetNamedSilentFail("RR_PharmaManifold"));

        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (!(t is Building_PharmaManifold manifold) || !manifold.NeedsAnyReagent())
                return false;
            if (t.IsForbidden(pawn) || !pawn.CanReserve(t, 1, -1, null, forced))
                return false;
            return FindReagentToHaul(pawn, manifold, out _) != null;
        }

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (!(t is Building_PharmaManifold manifold))
                return null;
            Thing reagent = FindReagentToHaul(pawn, manifold, out int needed);
            JobDef jd = DefDatabase<JobDef>.GetNamedSilentFail("RR_LoadPharmaManifold");
            if (reagent == null || jd == null || needed <= 0)
                return null;
            Job j = JobMaker.MakeJob(jd, reagent, manifold);
            j.count = Mathf.Min(needed, reagent.stackCount);
            return j;
        }

        private static Thing FindReagentToHaul(Pawn pawn, Building_PharmaManifold manifold, out int neededCount)
        {
            neededCount = 0;
            // Prioritize active protocol tier first, then remaining unlocked tiers.
            PharmaProtocolTier[] order = new[]
            {
                manifold.activeTier,
                PharmaProtocolTier.Tier1_ComfortSedative,
                PharmaProtocolTier.Tier2_GastricRelaxant,
                PharmaProtocolTier.Tier3_HyperStretch
            };
            HashSet<PharmaProtocolTier> seen = new HashSet<PharmaProtocolTier>();
            for (int i = 0; i < order.Length; i++)
            {
                PharmaProtocolTier tier = order[i];
                if (!seen.Add(tier)) continue;
                int need = manifold.NeededCountForTier(tier);
                if (need <= 0) continue;

                string[] defs = Building_PharmaManifold.GetDrugDefsForTier(tier);
                Thing found = GenClosest.ClosestThingReachable(
                    pawn.Position, pawn.Map,
                    ThingRequest.ForGroup(ThingRequestGroup.HaulableEver),
                    PathEndMode.ClosestTouch,
                    TraverseParms.For(pawn),
                    validator: x => !x.IsForbidden(pawn) && defs.Contains(x.def.defName) && pawn.CanReserve(x));
                if (found != null)
                {
                    neededCount = need;
                    return found;
                }
            }
            return null;
        }
    }

    public class JobDriver_LoadPharmaManifold : JobDriver
    {
        private Thing Reagent => job.targetA.Thing;
        private Building_PharmaManifold Manifold => job.targetB.Thing as Building_PharmaManifold;

        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed)
            && pawn.Reserve(job.targetB, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOnDespawnedNullOrForbidden(TargetIndex.B);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch);
            yield return Toils_Haul.StartCarryThing(TargetIndex.A, putRemainderInQueue: false, subtractNumTakenFromJobCount: false);
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch);
            yield return Toils_General.Do(() =>
            {
                Thing carried = pawn.carryTracker?.CarriedThing;
                if (carried != null && Manifold?.reagentChamber != null)
                {
                    pawn.carryTracker.innerContainer.TryTransferToContainer(carried, Manifold.reagentChamber, carried.stackCount);
                    SoundDefOf.Tick_High.PlayOneShot(new TargetInfo(Manifold.Position, Manifold.Map));
                }
            });
        }
    }

    /// <summary>
    /// Dedicated Pharma inspector tab on RR_PharmaManifold: select Tier I / II / III infusion
    /// protocols, view real stocked medications vs IFP unlock requirements, tune per-tier stock
    /// targets, and monitor every piped IFP bay receiving infusions.
    /// </summary>
    public class ITab_PharmaManifold : ITab
    {
        private static readonly Color BgCard = new Color(0.11f, 0.12f, 0.14f, 0.95f);
        private static readonly Color BgCardSel = new Color(0.15f, 0.21f, 0.24f, 0.96f);
        private static readonly Color BorderSubtle = new Color(0.28f, 0.31f, 0.36f, 0.95f);
        private static readonly Color TextMuted = new Color(0.68f, 0.71f, 0.75f);
        private static readonly Color ColT1 = new Color(0.88f, 0.68f, 0.30f);
        private static readonly Color ColT2 = new Color(0.34f, 0.84f, 0.88f);
        private static readonly Color ColT3 = new Color(0.90f, 0.36f, 0.46f);

        public ITab_PharmaManifold()
        {
            size = new Vector2(500f, 470f);
            labelKey = "RR_TabPharma";
        }

        private Building_PharmaManifold Manifold => SelThing as Building_PharmaManifold;
        public override bool IsVisible => Manifold != null;

        protected override void FillTab()
        {
            Building_PharmaManifold m = Manifold;
            if (m == null) return;

            Rect root = new Rect(0f, 0f, size.x, size.y).ContractedBy(14f);
            float y = root.y;

            Text.Font = GameFont.Medium;
            GUI.color = Color.white;
            Widgets.Label(new Rect(root.x, y, root.width - 110f, 28f), "Central Pharma Manifold");
            Text.Font = GameFont.Tiny;
            GUI.color = m.Active ? ColT2 : ColT3;
            Text.Anchor = TextAnchor.MiddleRight;
            Widgets.Label(new Rect(root.xMax - 110f, y + 4f, 110f, 20f), m.Active ? "INFUSING" : (m.Powered ? "STANDBY / EMPTY" : "OFFLINE"));
            Text.Anchor = TextAnchor.UpperLeft;
            y += 28f;

            GUI.color = TextMuted;
            Widgets.Label(new Rect(root.x, y, root.width, 18f), "Compounds real tier-specific medications into the Stabilizer IV Pipe Network.");
            GUI.color = Color.white;
            y += 24f;

            DrawTierCard(ref y, root, m, PharmaProtocolTier.Tier1_ComfortSedative, ColT1,
                "Ambrosia, Psychite Tea, Smokeleaf, Beer",
                "Mood & joy bliss (+joy/pulse), 0.60x pain, 35% strain damping.");

            DrawTierCard(ref y, root, m, PharmaProtocolTier.Tier2_GastricRelaxant, ColT2,
                "Yayo, Flake, Go-Juice, Wake-Up, Gluttonium",
                "0.45x pain, 60% strain damping, +1 BurstPoint tier, +35% elasticity.");

            DrawTierCard(ref y, root, m, PharmaProtocolTier.Tier3_HyperStretch, ColT3,
                "Luciferium, Void Gluttonium",
                "0.25x pain, 82% strain damping, +2 BurstPoint tiers, heals strain & suppresses Flux Overpressure.");

            // Connected piped bays footer
            y += 4f;
            List<Building_FatteningPlatform> bays = m.GetConnectedPlatforms();
            GUI.color = TextMuted;
            Text.Font = GameFont.Tiny;
            string bayLine = bays.Count == 0
                ? "Connected IFP bays on Stabilizer IV pipe: None (build Stabilizer IV lines to your IFPs!)"
                : $"Piped IFP bays ({bays.Count}): " + string.Join(", ", bays.Take(5).Select(b => b.UnitDisplayName + (b.HasModule(IFPModuleId.PharmaInfusionBus) ? " [Bus -50%]" : "")));
            Widgets.Label(new Rect(root.x, y, root.width - 110f, 34f), bayLine);
            GUI.color = Color.white;

            if (m.reagentChamber != null && m.reagentChamber.Count > 0)
            {
                if (Widgets.ButtonText(new Rect(root.xMax - 104f, y + 4f, 104f, 24f), "Eject meds"))
                    m.EjectAllReagents();
            }
            Text.Font = GameFont.Small;
        }

        private void DrawTierCard(ref float y, Rect root, Building_PharmaManifold m, PharmaProtocolTier tier, Color accent, string medList, string effectDesc)
        {
            float cardH = 104f;
            Rect card = new Rect(root.x, y, root.width, cardH);
            bool unlocked = m.IsTierUnlocked(tier, out string lockReason);
            bool selected = m.activeTier == tier;
            int stocked = m.GetStockedItems(tier);
            int target = m.GetTargetStock(tier);
            float bufPct = m.GetBufferedDoses(tier) / Building_PharmaManifold.PulsesPerItem(tier);

            Widgets.DrawBoxSolid(card, selected ? BgCardSel : BgCard);
            GUI.color = selected ? accent : BorderSubtle;
            Widgets.DrawBox(card, selected ? 2 : 1);
            GUI.color = Color.white;

            Rect inner = card.ContractedBy(8f);
            Text.Font = GameFont.Small;
            GUI.color = unlocked ? accent : TextMuted;
            Widgets.Label(new Rect(inner.x, inner.y, inner.width - 96f, 22f), Building_PharmaManifold.TierLabel(tier));

            Text.Font = GameFont.Tiny;
            Rect btn = new Rect(inner.xMax - 90f, inner.y, 90f, 22f);
            if (!unlocked)
            {
                GUI.color = TextMuted;
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(btn, "LOCKED");
                Text.Anchor = TextAnchor.UpperLeft;
            }
            else if (selected)
            {
                Widgets.DrawBoxSolid(btn, new Color(accent.r * 0.35f, accent.g * 0.35f, accent.b * 0.35f, 0.95f));
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(btn, "ACTIVE");
                Text.Anchor = TextAnchor.UpperLeft;
            }
            else if (Widgets.ButtonText(btn, "Activate"))
            {
                m.activeTier = tier;
                SoundDefOf.Tick_High.PlayOneShotOnCamera(null);
            }

            GUI.color = unlocked ? Color.white : TextMuted;
            Widgets.Label(new Rect(inner.x, inner.y + 22f, inner.width, 18f), $"Meds: {medList}");
            GUI.color = TextMuted;
            Widgets.Label(new Rect(inner.x, inner.y + 39f, inner.width, 18f), unlocked ? effectDesc : lockReason);

            // Stock level & slider row
            GUI.color = Color.white;
            string bufStr = bufPct > 0.01f ? $" (+{Mathf.RoundToInt(bufPct * 100f)}% dose)" : "";
            Widgets.Label(new Rect(inner.x, inner.y + 62f, 180f, 20f), $"Stock: {stocked}{bufStr} / {target}");
            int newTarget = Mathf.RoundToInt(Widgets.HorizontalSlider(
                new Rect(inner.x + 185f, inner.y + 64f, inner.width - 190f, 18f),
                target, 0f, 30f, middleAlignment: true, label: null, leftAlignedLabel: "0", rightAlignedLabel: "30"));
            if (newTarget != target)
                m.SetTargetStock(tier, newTarget);

            GUI.color = Color.white;
            y += cardH + 8f;
        }
    }

    // -------------------------------------------------------------------------
    // Killbox Flux Vent (RR_KillboxFluxVent)
    // Remote-triggered OR hostile-proximity floor vent dumping Gluttonium Flux +
    // immobilizing RR_GasPressure without damaging raider loot!
    // -------------------------------------------------------------------------
    public class Building_KillboxFluxVent : Building
    {
        public bool autoTriggerOnHostiles = true;
        private CompPowerTrader powerComp;
        private PipeSystem.CompResource stdFluxComp;
        private PipeSystem.CompResource voidFluxComp;
        private int cooldownTicks = 0;

        public bool Online => Spawned && Map != null && (powerComp == null || powerComp.PowerOn);

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            powerComp = GetComp<CompPowerTrader>();
            stdFluxComp = FluxLogisticsUtility.GetPipeComp(this, FluxLogisticsUtility.FluxNetDefName);
            voidFluxComp = FluxLogisticsUtility.GetPipeComp(this, FluxLogisticsUtility.VoidFluxNetDefName);
        }

        protected override void Tick()
        {
            base.Tick();
            if (cooldownTicks > 0)
            {
                cooldownTicks--;
                return;
            }
            if (!Online || !autoTriggerOnHostiles || !this.IsHashIntervalTick(45))
                return;

            // Check for hostile organic targets within 4.5 cells
            foreach (Pawn p in Map.mapPawns.AllPawnsSpawned)
            {
                if (p == null || p.Dead || !p.HostileTo(Faction.OfPlayer))
                    continue;
                if (p.Position.InHorDistOf(Position, 4.5f))
                {
                    TriggerVentPulse();
                    break;
                }
            }
        }

        public bool TriggerVentPulse()
        {
            if (!Online || Map == null)
                return false;

            bool useVoid = voidFluxComp?.PipeNet != null && voidFluxComp.PipeNet.Stored >= 4f;
            PipeSystem.PipeNet net = useVoid ? voidFluxComp.PipeNet : stdFluxComp?.PipeNet;
            if (net == null || net.Stored < 4f)
                return false;

            net.DrawAmongStorage(6f, out float drawn, null, drawFromOverflow: true);
            if (drawn < 1f)
                return false;

            cooldownTicks = 180; // 3 seconds between blasts
            FluxLogisticsUtility.TriggerFluxRupture(Map, Position, drawn * 3.5f, useVoid);
            DefDatabase<SoundDef>.GetNamedSilentFail("GeyserSpray")?.PlayOneShot(new TargetInfo(Position, Map));
            return true;
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
                yield return g;

            yield return new Command_Toggle
            {
                defaultLabel = "Auto-trigger hostiles",
                defaultDesc = "Automatically vent pressurized Gluttonium Flux and immobilizing gas whenever hostiles enter within 4.5 cells.",
                icon = TexCommand.Attack,
                isActive = () => autoTriggerOnHostiles,
                toggleAction = () => autoTriggerOnHostiles = !autoTriggerOnHostiles
            };

            yield return new Command_Action
            {
                defaultLabel = "Vent Flux Pulse",
                defaultDesc = "Remotely discharge a pressurized burst of Gluttonium Flux and immobilizing overpressure gas into the killbox (zero loot damage).",
                icon = Utilities.Resources.ADD_SEVERITY_ICON,
                action = () =>
                {
                    if (!TriggerVentPulse())
                        Messages.Message("Killbox Flux Vent requires power and at least 4 Fx stored in connected Flux pipes.", MessageTypeDefOf.RejectInput, historical: false);
                }
            };
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref autoTriggerOnHostiles, "autoTriggerOnHostiles", true);
        }
    }

    // -------------------------------------------------------------------------
    // Flux Beam Emitter Turret (RR_FluxBeamEmitter)
    // Projects a wall-blocked narrow cone of fattening radiation down killbox lanes!
    // -------------------------------------------------------------------------
    [StaticConstructorOnStartup]
    public class Building_FluxBeamEmitter : Building
    {
        public bool autoFire = true;
        private CompPowerTrader powerComp;
        private CompFlickable flickComp;
        private PipeSystem.CompResource stdFluxComp;
        private PipeSystem.CompResource voidFluxComp;
        private Vector3 lastBeamTarget;
        private int lastBeamTick = -999;
        private bool lastBeamWasVoid;

        private const float MaxRange = 22f;
        private const float ConeHalfAngleDeg = 18f;

        private static readonly Material StdBeamMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.32f, 0.96f, 0.42f, 0.48f));
        private static readonly Material VoidBeamMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.78f, 0.28f, 0.92f, 0.55f));

        public bool Online => Spawned && Map != null
            && (powerComp == null || powerComp.PowerOn)
            && (flickComp == null || flickComp.SwitchIsOn);

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            powerComp = GetComp<CompPowerTrader>();
            flickComp = GetComp<CompFlickable>();
            stdFluxComp = FluxLogisticsUtility.GetPipeComp(this, FluxLogisticsUtility.FluxNetDefName);
            voidFluxComp = FluxLogisticsUtility.GetPipeComp(this, FluxLogisticsUtility.VoidFluxNetDefName);
        }

        protected override void Tick()
        {
            base.Tick();
            if (!Online || !autoFire || !this.IsHashIntervalTick(40))
                return;

            // Find closest hostile in range with wall-unblocked LOS
            Pawn primaryTarget = null;
            float bestDistSq = MaxRange * MaxRange;
            IReadOnlyList<Pawn> allPawns = Map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < allPawns.Count; i++)
            {
                Pawn p = allPawns[i];
                if (p == null || p.Dead || p.Downed || !p.HostileTo(Faction.OfPlayer))
                    continue;
                float dSq = p.Position.DistanceToSquared(Position);
                if (dSq > bestDistSq || dSq < 1f)
                    continue;
                if (FluxLogisticsUtility.ComputeWallTransmission(Position, p.Position, Map) > 0.25f)
                {
                    bestDistSq = dSq;
                    primaryTarget = p;
                }
            }

            if (primaryTarget == null)
                return;

            bool useVoid = voidFluxComp?.PipeNet != null && voidFluxComp.PipeNet.Stored >= 2.5f;
            PipeSystem.PipeNet net = useVoid ? voidFluxComp.PipeNet : stdFluxComp?.PipeNet;
            if (net == null || net.Stored < 2.5f)
                return;

            net.DrawAmongStorage(2.5f, out float drawn, null, drawFromOverflow: true);
            if (drawn < 0.5f)
                return;

            lastBeamTarget = primaryTarget.DrawPos;
            lastBeamTick = Find.TickManager.TicksGame;
            lastBeamWasVoid = useVoid;

            Vector2 dir = new Vector2(primaryTarget.Position.x - Position.x, primaryTarget.Position.z - Position.z).normalized;
            float cosLimit = Mathf.Cos(ConeHalfAngleDeg * Mathf.Deg2Rad);

            // Apply fattening radiation + gas pressure to EVERY pawn inside the narrow wall-blocked cone!
            for (int i = 0; i < allPawns.Count; i++)
            {
                Pawn p = allPawns[i];
                if (p == null || p.Dead)
                    continue;
                float dSq = p.Position.DistanceToSquared(Position);
                if (dSq > MaxRange * MaxRange || dSq < 0.5f)
                    continue;
                Vector2 toP = new Vector2(p.Position.x - Position.x, p.Position.z - Position.z).normalized;
                if (Vector2.Dot(dir, toP) < cosLimit)
                    continue;

                float wallT = FluxLogisticsUtility.ComputeWallTransmission(Position, p.Position, Map, bioferriteBlocksFully: useVoid);
                if (wallT <= 0.1f)
                    continue;

                float distAtten = Mathf.Clamp01(1f - Mathf.Sqrt(dSq) / (MaxRange + 4f));
                FluxLogisticsUtility.ApplyFluxDose(p, (useVoid ? 0.22f : 0.16f) * wallT * distAtten, gasPressureDose: 0.18f * wallT * distAtten, isVoidFlux: useVoid);
            }

            FleckMaker.ThrowLightningGlow(primaryTarget.DrawPos, Map, 1.1f);
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);
            if (Find.TickManager != null && Find.TickManager.TicksGame - lastBeamTick <= 22)
            {
                Vector3 a = drawLoc + new Vector3(0f, 0.25f, 0.15f);
                Vector3 b = new Vector3(lastBeamTarget.x, drawLoc.y + 0.25f, lastBeamTarget.z);
                GenDraw.DrawLineBetween(a, b, lastBeamWasVoid ? VoidBeamMat : StdBeamMat, 0.42f);
            }
        }

        public override void DrawExtraSelectionOverlays()
        {
            base.DrawExtraSelectionOverlays();
            GenDraw.DrawRadiusRing(Position, MaxRange, new Color(0.32f, 0.92f, 0.44f));
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
                yield return g;

            yield return new Command_Toggle
            {
                defaultLabel = "Auto-fire beam",
                defaultDesc = "Automatically project a wall-blocked Gluttonium Flux cone at hostiles in range.",
                icon = TexCommand.Attack,
                isActive = () => autoFire,
                toggleAction = () => autoFire = !autoFire
            };
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref autoFire, "autoFire", true);
        }
    }

    // -------------------------------------------------------------------------
    // Unified Flux Food Irradiator (RR_BatchFoodIrradiator)
    // Requires & consumes RR_GluttoniumFluxNet (from a piped Flux Accumulator)
    // for crafting bills, AND processes piped Dairy into Weird Milk!
    // -------------------------------------------------------------------------
    public class Building_FluxFoodIrradiator : Building_WorkTable
    {
        private CompPowerTrader powerComp;
        private CompFlickable flickComp;
        private PipeSystem.CompResource fluxComp;
        private PipeSystem.CompResource dairyComp;
        public bool inlineDairyEnabled = true;

        public bool Online => Spawned && Map != null
            && (powerComp == null || powerComp.PowerOn)
            && (flickComp == null || flickComp.SwitchIsOn);

        public bool HasFluxSupply => Online && fluxComp?.PipeNet != null && fluxComp.PipeNet.Stored >= 0.5f;

        [HarmonyLib.HarmonyPatch(typeof(Building_WorkTable), nameof(Building_WorkTable.CurrentlyUsableForBills))]
        internal static class Patch_WorkTable_FluxRequirement
        {
            public static void Postfix(Building_WorkTable __instance, ref bool __result)
            {
                if (__result && __instance is Building_FluxFoodIrradiator irr && !irr.HasFluxSupply)
                    __result = false;
            }
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            powerComp = GetComp<CompPowerTrader>();
            flickComp = GetComp<CompFlickable>();
            fluxComp = FluxLogisticsUtility.GetPipeComp(this, FluxLogisticsUtility.FluxNetDefName);
            dairyComp = FluxLogisticsUtility.GetPipeComp(this, FluxLogisticsUtility.DairyNetDefName);
        }

        public override void UsedThisTick()
        {
            base.UsedThisTick();
            if (this.IsHashIntervalTick(60) && fluxComp?.PipeNet != null)
                fluxComp.PipeNet.DrawAmongStorage(0.45f, out _, null, drawFromOverflow: true);
        }

        protected override void Tick()
        {
            base.Tick();
            if (!inlineDairyEnabled || !Online || !this.IsHashIntervalTick(240))
                return;
            if (fluxComp?.PipeNet == null || dairyComp?.PipeNet == null)
                return;
            if (fluxComp.PipeNet.Stored < 1.2f || dairyComp.PipeNet.Stored < 8f)
                return;

            fluxComp.PipeNet.DrawAmongStorage(1.2f, out float fx, null, drawFromOverflow: true);
            dairyComp.PipeNet.DrawAmongStorage(8f, out float milk, null, drawFromOverflow: true);
            if (fx > 0.2f && milk >= 4f)
            {
                ThingDef weirdDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_WeirdMilk") ?? DefDatabase<ThingDef>.GetNamedSilentFail("Milk");
                if (weirdDef != null)
                {
                    Thing t = ThingMaker.MakeThing(weirdDef);
                    t.stackCount = Mathf.Max(1, Mathf.RoundToInt(milk * 1.25f));
                    GenPlace.TryPlaceThing(t, InteractionCell.InBounds(Map) ? InteractionCell : Position, Map, ThingPlaceMode.Near);
                }
            }
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
                yield return g;
            yield return new Command_Toggle
            {
                defaultLabel = "Inline dairy irradiation",
                defaultDesc = "Automatically irradiate piped Dairy into concentrated Weird Milk (+25% yield) using piped Gluttonium Flux.",
                icon = Utilities.Resources.FILL_STOMACH_ICON,
                isActive = () => inlineDairyEnabled,
                toggleAction = () => inlineDairyEnabled = !inlineDairyEnabled
            };
        }

        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder(base.GetInspectString());
            if (sb.Length > 0) sb.AppendLine();
            sb.Append(!Online
                ? "Flux irradiator offline (needs power & switched on)."
                : HasFluxSupply
                    ? $"Flux chamber pressurized ({fluxComp.PipeNet.Stored:F0} Fx) — Bills & inline dairy ready."
                    : "Requires stored Gluttonium Flux from a piped Flux Accumulator to run irradiation bills!");
            return sb.ToString();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref inlineDairyEnabled, "inlineDairyEnabled", true);
        }
    }

    public class JobDriver_UseCarrierBooth : JobDriver
    {
        IHullSaturationStation Station => job.targetA.Thing as IHullSaturationStation;

        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => Station == null || !Station.Online);

            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

            Toil charge = ToilMaker.MakeToil("SaturateCarrierHull");
            charge.defaultCompleteMode = ToilCompleteMode.Never;
            charge.tickIntervalAction = delegate (int delta)
            {
                if (!pawn.IsHashIntervalTick(40, delta))
                    return;
                if (!Station.TryChargeOccupant(pawn, out float sev))
                {
                    Messages.Message($"{pawn.LabelShort}'s hull is saturated to {sev:P0} hidden Gluttonium carrier dust!", new LookTargets(pawn), MessageTypeDefOf.PositiveEvent);
                    ReadyForNextToil();
                }
            };
            charge.WithProgressBar(TargetIndex.A, () =>
            {
                float sev = Utilities.HediffUtility.GetHediffOfDefFrom(Defs.HediffDefOf.RR_GluttoniumExposure, pawn)?.Severity ?? 0f;
                return Mathf.Clamp01(sev / 5.0f);
            });
            yield return charge;
        }
    }
}
