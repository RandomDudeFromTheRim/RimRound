using HarmonyLib;
using Rimatomics;
using RimRound.ComplexLogistics;
using RimRound.FatteningRig;
using RimRound.Hediffs;
using RimRound.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace RimRoundRimatomics
{
    /// <summary>
    /// Rimatomics' base RimatomicResearchDef.PrerequisitesCompleted uses Any() (OR logic).
    /// This subclass enforces All() (AND logic) so projects like Void-Gluttonium Punisher Sabot
    /// genuinely require BOTH the Punisher Railgun AND the Gluttonium Breeder Core!
    /// </summary>
    public class RimatomicResearchDef_AllPrereqs : RimatomicResearchDef
    {
        public override bool PrerequisitesCompleted
        {
            get
            {
                if (activate != null && !activate.IsFinished)
                    return false;
                if (prerequisites != null && prerequisites.Count > 0)
                    return prerequisites.All(x => x != null && x.IsFinished);
                return true;
            }
        }
    }

    /// <summary>
    /// Base Rimatomics reactorCore subclass for RimRound's Tier 1–3 Gluttonium Flux Reactors.
    /// Integrates directly with Rimatomics' Reactor Control Console, Loom/Steam/ColdWater pipe nets,
    /// Thor/Zeus Turbines, Cooling Towers, and RimRound's Piped Flux Siphons & Metabolic Telemetry.
    /// Implements all 5 Void-Gluttonium Rod side effects and 3-tier Void-Core Meltdowns (Spec §5.2).
    /// </summary>
    public abstract class Core_GluttoniumBase : reactorCore
    {
        public float meldFouling = 0f; // 0..1.0 cooling-loop Meld sludge fouling
        private int lastHumTick = -9999;

        public virtual int ReactorTier => 1;
        public virtual bool IsVoidCapable => false;
        public virtual float BaseFluxMultiplier => 1.0f;

        // Always ready once constructed (uses RimRound tech research rather than Rimatomics stage locks)
        public override bool IsBuilt => true;

        public override Graphic Graphic
        {
            get
            {
                DrawFX = true;
                return base.Graphic;
            }
        }

        /// <summary>
        /// Read via reflection by Building_FluxSiphon to charge RR_GluttoniumFluxNet.
        /// </summary>
        public float SiphonableStdFluxPerPulse
        {
            get
            {
                if (!Spawned || IsShutdown || FinalFlux <= 0.02f)
                    return 0f;
                int stdCount = CountRods(voidOnly: false) - CountRods(voidOnly: true);
                if (stdCount <= 0)
                    return 0f;
                return stdCount * FinalFlux * 1.45f * BaseFluxMultiplier;
            }
        }

        /// <summary>
        /// Read via reflection by Building_FluxSiphon to charge RR_VoidFluxNet.
        /// </summary>
        public float SiphonableVoidFluxPerPulse
        {
            get
            {
                if (!Spawned || IsShutdown || FinalFlux <= 0.02f)
                    return 0f;
                int voidCount = CountRods(voidOnly: true);
                if (voidCount <= 0)
                    return 0f;
                return voidCount * FinalFlux * 1.85f * BaseFluxMultiplier;
            }
        }

        public bool NeedsMeldScrubbing => meldFouling >= 0.30f;

        public int CountRods(bool voidOnly)
        {
            if (FuelGrid == null)
                return 0;
            int n = 0;
            for (int i = 0; i < FuelGrid.Count; i++)
            {
                Item_NuclearFuel rod = FuelGrid[i];
                if (rod == null) continue;
                bool isVoid = rod.def.defName == "RR_VoidGluttoniumFuelRod";
                if (!voidOnly || isVoid)
                    n++;
            }
            return n;
        }

        public bool HasJammedSlot()
        {
            if (FuelGrid == null) return false;
            for (int i = 0; i < FuelGrid.Count; i++)
            {
                if (FuelGrid[i] is Item_VoidGluttoniumFuelRod vr && vr.slotJammed)
                    return true;
            }
            return false;
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            EnsureCoreCollectionsInitialized();
            base.SpawnSetup(map, respawningAfterLoad);
        }

        private void EnsureCoreCollectionsInitialized()
        {
            if (FuelCells == null || FuelCells.Count != SlotCount)
            {
                radius = GenRadial.RadiusOfNumCells(Mathf.Max(1, SlotCount - 1));
                FuelCells = GenRadial.RadialPatternInRadius(radius).Take(SlotCount).ToList();
            }
            if (SlotDesignations == null || SlotDesignations.Count != SlotCount)
                SlotDesignations = new List<RodDesignate>(new RodDesignate[SlotCount]);
            if (FuelGridOwner == null)
                FuelGridOwner = new ThingOwner<Thing>(this, false, LookMode.Deep, true);
        }

        public override void Tick()
        {
            base.Tick();
            if (!Spawned || Map == null)
                return;

            if (!this.IsHashIntervalTick(120))
                return;

            if (FuelCount <= 0 || FinalFlux <= 0.02f)
                return;

            int voidRods = CountRods(voidOnly: true);
            int stdRods = Mathf.Max(0, FuelCount - voidRods);
            bool siphoned = FluxLogisticsUtility.IsReactorSiphoned(Map, Position, 5.5f);
            float leakMult = siphoned ? 0.35f : 1.0f;

            // 1. Emit wall-shielded Gluttonium / Void Flux field
            float fluxPower = (stdRods * 0.14f + voidRods * 0.24f) * FinalFlux * BaseFluxMultiplier;
            float fieldRadius = Mathf.Clamp(6.5f + ReactorTier * 2.2f + FinalFlux * 4.5f, 6f, 18f);
            EmitCoreRadiationField(fieldRadius, fluxPower * leakMult, hasVoidRods: voidRods > 0);

            // 2. Stream passive Metabolic Data & Rimatomics live-core test telemetry!
            if (Rand.Chance(0.12f))
                GameComponent_IFPResearch.Instance?.AddData(0.12f * ReactorTier * FinalFlux, null, notify: false);

            DubUtils.GetResearch()?.GatherData($"RR_FluxCoreT{ReactorTier}", FinalFlux * 6.5f);

            // 3. Void-Gluttonium Rod Side Effects (Spec §5.2)
            if (voidRods > 0)
            {
                TickVoidRodSideEffects(voidRods);
            }

            // 4. Tier-specific bonus behavior (Breeder transmutation / Maw-Core Dark Research)
            TickTierSpecial(stdRods, voidRods);
        }

        protected virtual void TickTierSpecial(int stdRods, int voidRods) { }

        private void EmitCoreRadiationField(float fieldRadius, float peakDose, bool hasVoidRods)
        {
            float rSq = fieldRadius * fieldRadius;
            IReadOnlyList<Pawn> pawns = Map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p == null || p.Dead || !p.RaceProps.Humanlike && !p.RaceProps.IsMechanoid)
                    continue;
                float dSq = p.Position.DistanceToSquared(Position);
                if (dSq > rSq)
                    continue;

                float wt = FluxLogisticsUtility.ComputeWallTransmission(Position, p.Position, Map, bioferriteBlocksFully: hasVoidRods);
                if (wt <= 0.02f)
                    continue;

                float atten = Mathf.Clamp01(1f - Mathf.Sqrt(dSq) / (fieldRadius + 1f));
                float dose = peakDose * wt * atten * 0.25f;
                if (dose <= 0.0008f)
                    continue;

                bool voidSpill = hasVoidRods && FinalFlux >= 0.45f;
                FluxLogisticsUtility.ApplyFluxDose(p, dose, gasPressureDose: 0f, isVoidFlux: voidSpill);
            }

            // B6: Notify Rimatomics Radiation Detectors in range of active Gluttonium/Void flux!
            if (peakDose > 0.02f)
                FluxLogisticsUtility.NotifyFluxFieldEmitted(Map, Position, fieldRadius, peakDose * 45f);
        }

        private void TickVoidRodSideEffects(int voidRods)
        {
            float throttle = FinalFlux;

            // Side Effect #3: Cooling-loop Meld fouling & RR_FleshFloor creep under core
            float foulRate = 0.0022f * voidRods * throttle * (ReactorTier == 3 ? 1.25f : 1.0f);
            meldFouling = Mathf.Clamp01(meldFouling + foulRate);

            if (meldFouling >= 0.25f && Rand.Chance(0.25f))
            {
                TerrainDef fleshFloor = DefDatabase<TerrainDef>.GetNamedSilentFail("RR_FleshFloor");
                if (fleshFloor != null)
                {
                    IntVec3 cell = this.OccupiedRect().ExpandedBy(1).RandomCell;
                    if (cell.InBounds(Map))
                    {
                        TerrainDef cur = Map.terrainGrid.TerrainAt(cell);
                        if (cur != null && cur != fleshFloor && !cur.IsWater && !cur.bridge)
                            Map.terrainGrid.SetTerrain(cell, fleshFloor);
                    }
                }
            }

            // Past 80% clog -> vents Meld aerosol into reactor room!
            if (meldFouling >= 0.80f && Rand.Chance(0.35f))
            {
                FluxLogisticsUtility.TriggerFluxRupture(Map, Position, 14f, isVoidFlux: true);
                Messages.Message(
                    $"{LabelCap} cooling loop is {meldFouling:P0} clogged with Meld sludge and venting Meld aerosol! Have a Metabolic Technician scrub the core.",
                    new LookTargets(this),
                    MessageTypeDefOf.CautionInput,
                    historical: false);
            }

            // Side Effect #1: Wall-bypassing psychic appetite hum (blocked cleanly by Bioferrite walls / foil helmets / deaf / androids!)
            if (Find.TickManager.TicksGame - lastHumTick >= 900 && throttle >= 0.15f)
            {
                lastHumTick = Find.TickManager.TicksGame;
                float humRadius = 12f + voidRods * 0.9f;
                IReadOnlyList<Pawn> humans = Map.mapPawns.AllHumanlikeSpawned;
                for (int i = 0; i < humans.Count; i++)
                {
                    Pawn p = humans[i];
                    if (p == null || p.Dead || !p.Position.InHorDistOf(Position, humRadius))
                        continue;
                    if (!Hediff_GluttoniumExposure.SupportsGluttoniumWeightGain(p))
                        continue;

                    // Psychically deaf or wearing Psychic Foil Helmet -> immune!
                    float psySens = p.GetStatValue(StatDefOf.PsychicSensitivity);
                    if (psySens <= 0.05f)
                        continue;

                    // Standard stone/steel walls do NOT block the psychic hum — ONLY Bioferrite walls block it!
                    if (IsBlockedByBioferriteWall(Position, p.Position, Map))
                        continue;

                    // Induce BowlAllure-style hunger drop + craving + occasional Compulsive Gorging binge!
                    if (p.needs?.food != null)
                        p.needs.food.CurLevel = Mathf.Max(0.05f, p.needs.food.CurLevel - 0.12f * psySens);

                    if (!p.InMentalState && !p.Downed && Rand.Chance(0.045f * psySens * throttle))
                    {
                        MentalStateDef gorging = DefDatabase<MentalStateDef>.GetNamedSilentFail("RR_GorgingBinge");
                        if (gorging != null)
                            p.mindState?.mentalStateHandler?.TryStartMentalState(gorging, $"psychic appetite hum from {LabelCap}", forced: true);
                    }
                }
            }
        }

        private static bool IsBlockedByBioferriteWall(IntVec3 from, IntVec3 to, Map map)
        {
            foreach (IntVec3 cell in GenSight.PointsOnLineOfSight(from, to))
            {
                if (cell == from || cell == to || !cell.InBounds(map))
                    continue;
                Building ed = cell.GetEdifice(map);
                if (ed != null && ed.def.Fillage == FillCategory.Full && FluxLogisticsUtility.IsBioferriteStructure(ed))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Called by JobDriver_ScrubReactorMeld: clears cooling-loop Meld sludge and rewards free ultra-dense slurry!
        /// </summary>
        public void ScrubMeldFouling(Pawn worker)
        {
            float cleared = meldFouling;
            meldFouling = 0f;
            if (Map == null || cleared < 0.15f)
                return;

            int slurryCount = Mathf.Max(2, Mathf.RoundToInt(cleared * 12f));
            ThingDef slurryDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_WeirdMilk")
                ?? DefDatabase<ThingDef>.GetNamedSilentFail("RR_IrradiatedRation");
            Patch_PlutoniumProc_TakeOutFuel.SpawnMultiStack(slurryDef, slurryCount, Position, Map);

            float data = (worker != null && FeederIdeologyUtility.IsMetabolicTechnician(worker)) ? 8f : 4f;
            GameComponent_IFPResearch.Instance?.AddData(data, $"Scrubbed Meld sludge from {LabelCap}", notify: false);
            Messages.Message($"Scrubbed Meld sludge from {LabelCap} cooling loop (+{slurryCount} ultra-dense slurry).", new LookTargets(this), MessageTypeDefOf.PositiveEvent, historical: false);
        }

        // ---------------------------------------------------------------------
        // Scaled Void-Core Meltdowns (Spec §5.2):
        //  1-2 Void Rods -> Local breach (MeldAerosol + GasPressure + RR_BlobWall + spikes + wild Gorge Constrictor)
        //  3-5 Void Rods -> Dreadmeld Emergence (+ fleshbeast pack + rad pulse)
        //  6+  Void Rods -> Fleshmass Heart Collapse (+ Dreadmeld guardian at Tier 3!)
        // ---------------------------------------------------------------------
        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            Map map = Map;
            IntVec3 pos = Position;
            int voidRods = CountRods(voidOnly: true);
            bool meltdownTriggered = map != null && voidRods > 0 && (postReturnTemp > 100f || FinalFlux > 0.25f || mode == DestroyMode.KillFinalize);

            base.Destroy(mode);

            if (meltdownTriggered)
                TriggerScaledVoidMeltdown(map, pos, voidRods, ReactorTier);
        }

        private static void TriggerScaledVoidMeltdown(Map map, IntVec3 pos, int voidRods, int tier)
        {
            if (map == null || !pos.InBounds(map))
                return;

            // Common breach shockwave: RR_MeldAerosol + RR_GasPressure + RR_BlobWall mutation!
            FluxLogisticsUtility.TriggerFluxRupture(map, pos, 30f + voidRods * 14f, isVoidFlux: true);

            ThingDef blobWall = DefDatabase<ThingDef>.GetNamedSilentFail("RR_BlobWall");
            if (blobWall != null)
            {
                int mutated = 0;
                int cap = Mathf.Min(28, 8 + voidRods * 3);
                foreach (IntVec3 c in GenRadial.RadialCellsAround(pos, 3.5f + voidRods * 0.4f, useCenter: false))
                {
                    if (mutated >= cap || !c.InBounds(map)) continue;
                    Building ed = c.GetEdifice(map);
                    if (ed != null && ed.def.Fillage == FillCategory.Full && !FluxLogisticsUtility.IsBioferriteStructure(ed) && Rand.Chance(0.45f))
                    {
                        ed.Destroy(DestroyMode.Vanish);
                        GenSpawn.Spawn(ThingMaker.MakeThing(blobWall), c, map, WipeMode.Vanish);
                        mutated++;
                    }
                }
            }

            if (voidRods <= 2)
            {
                // TIER 1 MELTDOWN (1-2 Void Rods): Local breach + fingerspikes/trispikes + wild Gorge Constrictor
                SpawnEntityKind(map, pos, "Fingerspike", 2);
                SpawnEntityKind(map, pos, "Trispike", 1);
                SpawnEntityKind(map, pos, "RR_GorgeConstrictor", 1);
                Find.LetterStack.ReceiveLetter(
                    "Void-Core Breach",
                    $"A Gluttonium Flux Core loaded with {voidRods} Void-Gluttonium rod(s) ruptured! Meld aerosol and fattening gas flooded the chamber, mutating adjacent walls into living blob flesh and unleashing a wild Gorge Constrictor alongside fleshbeasts.",
                    LetterDefOf.ThreatBig,
                    new TargetInfo(pos, map));
            }
            else if (voidRods <= 5)
            {
                // TIER 2 MELTDOWN (3-5 Void Rods): Dreadmeld Emergence + fleshbeast pack + map-local rad pulse
                SpawnEntityKind(map, pos, "Dreadmeld", 1);
                SpawnEntityKind(map, pos, "Toughspike", 2);
                SpawnEntityKind(map, pos, "Fingerspike", 3);
                EmitWideRadiationPulse(map, pos, 28f, 0.55f);
                Find.LetterStack.ReceiveLetter(
                    "Dreadmeld Emergence!",
                    $"Catastrophic containment failure ({voidRods} Void-Gluttonium rods)! The reactor housing split open into a screaming Dreadmeld flanked by fleshbeasts, washing the surrounding complex in a wave of Gluttonium Void radiation!",
                    LetterDefOf.ThreatBig,
                    new TargetInfo(pos, map));
            }
            else
            {
                // TIER 3 MELTDOWN (6+ Void Rods): Fleshmass Heart Collapse (+ Dreadmeld guardian at Tier 3!)
                ThingDef heartDef = ModsConfig.AnomalyActive ? DefDatabase<ThingDef>.GetNamedSilentFail("FleshmassHeart") : null;
                if (heartDef != null)
                {
                    Thing heart = ThingMaker.MakeThing(heartDef);
                    heart.SetFactionDirect(Faction.OfEntities);
                    GenSpawn.Spawn(heart, pos, map, WipeMode.Vanish);
                }
                if (tier >= 3 || voidRods >= 10)
                    SpawnEntityKind(map, pos, "Dreadmeld", 1);
                SpawnEntityKind(map, pos, "Toughspike", 3);
                SpawnEntityKind(map, pos, "RR_GorgeConstrictor", 1);
                EmitWideRadiationPulse(map, pos, 42f, 0.85f);
                Find.LetterStack.ReceiveLetter(
                    "FLESHMASS HEART COLLAPSE!",
                    $"TOTAL VOID-CORE MELTDOWN ({voidRods} Void-Gluttonium rods)! The ruptured core collapsed inward into an active Anomaly Fleshmass Heart{(tier >= 3 ? " guarded by an emerging Dreadmeld" : "")}, saturating the complex in anomalous fattening flux!",
                    LetterDefOf.ThreatBig,
                    new TargetInfo(pos, map));
            }
        }

        private static void SpawnEntityKind(Map map, IntVec3 center, string kindDefName, int count)
        {
            if (!ModsConfig.AnomalyActive) return;
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail(kindDefName);
            if (kind == null) return;
            for (int i = 0; i < count; i++)
            {
                IntVec3 cell = CellFinder.StandableCellNear(center, map, 4.5f);
                if (!cell.IsValid) cell = center;
                Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, Faction.OfEntities, PawnGenerationContext.NonPlayer));
                if (p != null)
                    GenSpawn.Spawn(p, cell, map, WipeMode.Vanish);
            }
        }

        private static void EmitWideRadiationPulse(Map map, IntVec3 pos, float radius, float peakDose)
        {
            foreach (Pawn p in map.mapPawns.AllPawnsSpawned)
            {
                if (p == null || p.Dead || !p.Position.InHorDistOf(pos, radius))
                    continue;
                float atten = Mathf.Clamp01(1f - p.Position.DistanceTo(pos) / (radius + 2f));
                FluxLogisticsUtility.ApplyFluxDose(p, peakDose * atten, gasPressureDose: 0.35f * atten, isVoidFlux: true);
            }
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
                yield return g;

            if (HasJammedSlot())
            {
                yield return new Command_Action
                {
                    defaultLabel = "Cut jammed Void rods free",
                    defaultDesc = "Forcibly cut and eject swollen, jammed depleted Void-Gluttonium rods from their fuel slots (deals minor core wear).",
                    icon = TexCommand.CannotShoot,
                    action = () =>
                    {
                        int cut = 0;
                        foreach (Item_NuclearFuel rod in FuelGrid.ToList())
                        {
                            if (rod is Item_VoidGluttoniumFuelRod vr && vr.slotJammed)
                            {
                                vr.slotJammed = false;
                                vr.SlotID = -1;
                                FuelGridOwner.TryDrop(vr, Position, Map, ThingPlaceMode.Near, out _);
                                cut++;
                            }
                        }
                        if (cut > 0)
                        {
                            TakeDamage(new DamageInfo(DamageDefOf.Scratch, 25f * cut));
                            RefreshFuelGrid();
                            Messages.Message($"Cut {cut} jammed Void-Gluttonium rod(s) free from {LabelCap}.", new LookTargets(this), MessageTypeDefOf.NeutralEvent);
                        }
                    }
                };
            }
        }

        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder(base.GetInspectString());
            int voidRods = CountRods(voidOnly: true);
            sb.AppendLine();
            sb.Append($"Gluttonium Flux Tier {ReactorTier} | Void Rods: {voidRods}/{FuelCount} | Siphon out: {SiphonableStdFluxPerPulse:F1} Fx / {SiphonableVoidFluxPerPulse:F1} VFx");
            if (meldFouling > 0.05f)
            {
                sb.AppendLine();
                sb.Append($"Cooling-loop Meld fouling: {meldFouling:P0}{(NeedsMeldScrubbing ? " (needs Technician scrubbing!)" : "")}");
            }
            return sb.ToString();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref meldFouling, "meldFouling", 0f);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                EnsureCoreCollectionsInitialized();
        }
    }

    // -------------------------------------------------------------------------
    // TIER 1: Isotope Flux Core (RR_GluttoniumFluxReactor, 3x3, 5 slots)
    // Cheap Type A side-fork (~15-25 kW steam + Low-pressure Flux)
    // -------------------------------------------------------------------------
    public class Core_GluttoniumTier1 : Core_GluttoniumBase
    {
        public override int SlotCount => 5;
        public override int ReactorTier => 1;
        public override bool IsBreeder => false;
        public override float BaseFluxMultiplier => 0.85f;

        public Core_GluttoniumTier1()
        {
            // Exact centered geometry for 3x3 drawSize=(3.15, 3.15) -> half=1.575.
            // drawOffset=0f so FuelCells[i] * 0.50 map to normalized sprite coords (ox*0.31746, -oz*0.31746).
            IDlabel = new Vector3(-1.05f, 1f, 1.25f);
            drawScale = 0.50f;
            drawOffset = 0f;
            RadLeakIco = new Vector3(-1.18f, 1f, 0.92f);
            OverheatIco = new Vector3(-0.88f, 1f, 0.92f);
            ledbig = new Vector3(-1.18f, 1f, -1.18f);
            led1 = new Vector3(-1.18f, 1f, -0.88f);
            led2 = new Vector3(-1.02f, 1f, -1.02f);
            led3 = new Vector3(-0.88f, 1f, -1.18f);
        }
    }

    // -------------------------------------------------------------------------
    // TIER 2: Breeder Flux Reactor (RR_BreederFluxReactor, 5x5, 13 slots)
    // Type V cousin (~60-100 kW steam + High-pressure Flux)
    // Outer 8 breeding slots (SlotID >= 5) transmute spent Gluttonium rods into
    // Void-Gluttonium Rods while operating!
    // -------------------------------------------------------------------------
    public class Core_GluttoniumTier2 : Core_GluttoniumBase
    {
        public float breedProgress = 0f;

        public override int SlotCount => 13;
        public override int ReactorTier => 2;
        public override bool IsBreeder => true;
        public override bool IsVoidCapable => true;
        public override float BaseFluxMultiplier => 1.35f;

        public Core_GluttoniumTier2()
        {
            // Exact centered geometry for 5x5 drawSize=(5.1, 5.1) -> half=2.55.
            // drawOffset=0f so 13 FuelCells * 0.58 map to normalized sprite coords (ox*0.22745, -oz*0.22745).
            IDlabel = new Vector3(-1.75f, 1f, 2.05f);
            drawScale = 0.58f;
            drawOffset = 0f;
            RadLeakIco = new Vector3(-2.05f, 1f, 1.65f);
            OverheatIco = new Vector3(-1.70f, 1f, 1.65f);
            ledbig = new Vector3(-1.90f, 1f, -1.90f);
            led1 = new Vector3(-1.90f, 1f, -1.48f);
            led2 = new Vector3(-1.69f, 1f, -1.69f);
            led3 = new Vector3(-1.48f, 1f, -1.90f);
        }

        protected override void TickTierSpecial(int stdRods, int voidRods)
        {
            if (FinalFlux < 0.25f || FuelCount < 3)
                return;

            // Outer breeding ring (SlotID >= 5): transmute a depleted/activated RR_GluttoniumFuelRod
            // (FuelLevel <= 0.50) into a fresh RR_VoidGluttoniumFuelRod!
            Item_NuclearFuel breedTarget = null;
            for (int i = 0; i < FuelGrid.Count; i++)
            {
                Item_NuclearFuel r = FuelGrid[i];
                if (r != null && r.SlotID >= 5 && r.def.defName == "RR_GluttoniumFuelRod" && r.FuelLevel <= 0.55f)
                {
                    breedTarget = r;
                    break;
                }
            }
            if (breedTarget == null)
                return;

            breedProgress += 0.012f * FinalFlux * (1f + voidRods * 0.15f);
            if (breedProgress >= 1.0f)
            {
                breedProgress = 0f;
                ThingDef voidRodDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_VoidGluttoniumFuelRod");
                if (voidRodDef == null)
                    return;

                int slot = breedTarget.SlotID;
                FuelGridOwner.Remove(breedTarget);
                breedTarget.Destroy(DestroyMode.Vanish);

                if (ThingMaker.MakeThing(voidRodDef) is Item_NuclearFuel newVoidRod)
                {
                    newVoidRod.SlotID = slot;
                    newVoidRod.FuelLevel = 1.0f;
                    FuelGridOwner.TryAddOrTransfer(newVoidRod, false);
                    RefreshFuelGrid();
                    Messages.Message(
                        $"{LabelCap} outer breeder slot #{slot + 1} transmuted a spent Gluttonium Rod into a fresh Void-Gluttonium Rod!",
                        new LookTargets(this),
                        MessageTypeDefOf.PositiveEvent);
                }
            }
        }

        public override string GetInspectString()
        {
            string s = base.GetInspectString();
            if (breedProgress > 0.01f)
                s += $"\nOuter breeder ring transmutation: {breedProgress:P0}";
            return s;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref breedProgress, "breederTransmuteProgress", 0f);
        }
    }

    // -------------------------------------------------------------------------
    // TIER 3: Maw-Core Reactor (RR_MawCoreReactor, 5x5, 21 slots, Anomaly)
    // Type X endgame living core: pure Void-Gluttonium Rods, massive steam +
    // Void Flux + passive Anomaly Dark Research!
    // -------------------------------------------------------------------------
    public class Core_GluttoniumTier3 : Core_GluttoniumBase
    {
        public override int SlotCount => 21;
        public override int ReactorTier => 3;
        public override bool IsBreeder => true;
        public override bool IsVoidCapable => true;
        public override float BaseFluxMultiplier => 2.15f;

        public Core_GluttoniumTier3()
        {
            // Exact centered geometry for 5x5 drawSize=(5.2, 5.2) -> half=2.60.
            // drawOffset=0f so 21 FuelCells * 0.58 map to normalized sprite coords (ox*0.22308, -oz*0.22308).
            IDlabel = new Vector3(-1.78f, 1f, 2.08f);
            drawScale = 0.58f;
            drawOffset = 0f;
            RadLeakIco = new Vector3(-2.08f, 1f, 1.68f);
            OverheatIco = new Vector3(-1.74f, 1f, 1.68f);
            ledbig = new Vector3(-1.94f, 1f, -1.94f);
            led1 = new Vector3(-1.94f, 1f, -1.52f);
            led2 = new Vector3(-1.73f, 1f, -1.73f);
            led3 = new Vector3(-1.52f, 1f, -1.94f);
        }

        protected override void TickTierSpecial(int stdRods, int voidRods)
        {
            if (!ModsConfig.AnomalyActive || voidRods <= 0 || FinalFlux < 0.15f)
                return;

            // Passive Anomaly Dark Research: prioritize the player's currently selected Anomaly project!
            ResearchManager rm = Find.ResearchManager;
            if (rm == null) return;

            float darkPts = 0.85f * voidRods * FinalFlux;
            List<KnowledgeCategoryDef> cats = DefDatabase<KnowledgeCategoryDef>.AllDefsListForReading;
            for (int i = 0; i < cats.Count; i++)
            {
                KnowledgeCategoryDef kc = cats[i];
                if (kc == null) continue;
                ResearchProjectDef active = rm.GetProject(kc);
                if (active != null && !active.IsFinished && active.CanStartNow)
                {
                    rm.ApplyKnowledge(kc, darkPts);
                    return;
                }
            }

            // Fallback: apply to the lowest-tier available Anomaly knowledge category if nothing selected.
            foreach (ResearchProjectDef rp in DefDatabase<ResearchProjectDef>.AllDefsListForReading)
            {
                if (rp != null && !rp.IsFinished && rp.knowledgeCategory != null && rp.CanStartNow)
                {
                    rm.ApplyKnowledge(rp.knowledgeCategory, darkPts);
                    break;
                }
            }
        }
    }

    // -------------------------------------------------------------------------
    // WorkGiver & JobDriver for Scrubbing Cooling-Loop Meld Sludge off Cores
    // (2x faster for Metabolic Technician, yields free ultra-dense slurry!)
    // -------------------------------------------------------------------------
    public class WorkGiver_ScrubReactorMeld : WorkGiver_Scanner
    {
        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            Map map = pawn?.Map;
            if (map == null) yield break;
            foreach (Thing t in DubDef.AllReactors(map))
            {
                if (t is Core_GluttoniumBase c && c.NeedsMeldScrubbing)
                    yield return c;
            }
        }

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (!(t is Core_GluttoniumBase c) || (!forced && !c.NeedsMeldScrubbing) || c.meldFouling < 0.15f)
                return false;
            return !t.IsForbidden(pawn) && pawn.CanReserveAndReach(t, PathEndMode.Touch, Danger.Some, 1, -1, null, forced);
        }

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            JobDef jd = DefDatabase<JobDef>.GetNamedSilentFail("RR_ScrubReactorMeld");
            return jd != null ? JobMaker.MakeJob(jd, t) : null;
        }
    }

    public class JobDriver_ScrubReactorMeld : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

            Toil scrub = ToilMaker.MakeToil("ScrubReactorMeld");
            bool isTech = FeederIdeologyUtility.IsMetabolicTechnician(pawn);
            scrub.defaultDuration = isTech ? 180 : 360;
            scrub.defaultCompleteMode = ToilCompleteMode.Delay;
            scrub.WithProgressBarToilDelay(TargetIndex.A);
            scrub.WithEffect(EffecterDefOf.Clean, TargetIndex.A);
            yield return scrub;

            yield return Toils_General.Do(() =>
            {
                if (TargetA.Thing is Core_GluttoniumBase core)
                    core.ScrubMeldFouling(pawn);
            });
        }
    }

    /// <summary>
    /// Injects Gluttonium core meld-fouling overheat penalty into reactorCore.Interps()
    /// right after overheatingTarget is recomputed and before SmoothDamp reads it.
    /// </summary>
    [HarmonyPatch(typeof(reactorCore), nameof(reactorCore.Interps))]
    public static class Patch_ReactorCore_Interps_MeldFoulingOverheat
    {
        private static readonly FieldInfo OverheatingTargetField =
            AccessTools.Field(typeof(reactorCore), nameof(reactorCore.overheatingTarget));
        private static readonly MethodInfo ApplyMethod =
            AccessTools.Method(typeof(Patch_ReactorCore_Interps_MeldFoulingOverheat), nameof(ApplyMeldFoulingHeat));

        public static void ApplyMeldFoulingHeat(reactorCore core)
        {
            if (core is Core_GluttoniumBase g && g.meldFouling > 0.05f && !g.IsShutdown && g.FinalFlux > 0.05f)
            {
                g.overheatingTarget += g.meldFouling * 165f;
            }
        }

        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            if (OverheatingTargetField == null || ApplyMethod == null)
            {
                Log.Error("[RimRoundRimatomics] Failed to resolve reactorCore.overheatingTarget for meld-fouling overheat patch.");
                foreach (CodeInstruction inst in instructions)
                    yield return inst;
                yield break;
            }

            int injected = 0;
            foreach (CodeInstruction inst in instructions)
            {
                yield return inst;
                if (inst.opcode == OpCodes.Stfld && Equals(inst.operand, OverheatingTargetField))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call, ApplyMethod);
                    injected++;
                }
            }

            if (injected == 0)
                Log.Error("[RimRoundRimatomics] Injected 0 meld-fouling overheat hooks into reactorCore.Interps().");
        }
    }
}
