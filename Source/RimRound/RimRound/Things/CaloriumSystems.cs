using RimRound.AI;
using RimRound.Comps;
using RimRound.FeedingTube;
using RimRound.FeedingTube.Comps;
using RimRound.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;
using HediffUtility = RimRound.Utilities.HediffUtility;

namespace RimRound.Things
{
    // =========================================================================
    // 1. CALORIUM SHARED LOGIC & CALORICALLY DRAINED HEDIFF
    // =========================================================================

    public class Hediff_CaloricallyDrained : HediffWithComps
    {
        public int lastExtractedTick = -9999;

        public bool IsActivelyBeingDrained =>
            Find.TickManager != null && (Find.TickManager.TicksGame - lastExtractedTick) <= 240;

        /// <summary>Rebound craving bonus to weight gain once extraction stops (+15% to +45%).</summary>
        public float ReboundWeightGainBonus =>
            IsActivelyBeingDrained ? 0f : Mathf.Clamp(0.15f + 0.30f * Severity, 0f, 0.45f);

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref lastExtractedTick, "rrLastCaloriumDrainTick", -9999);
        }

        public override string TipStringExtra =>
            IsActivelyBeingDrained
                ? $"Actively draining adipose reserves ({Severity:P0})."
                : $"Caloric rebound craving active: +{ReboundWeightGainBonus * 100f:F0}% weight gain from food until recovered. Soak in a Calorium Bath Vat to recover rapidly.";
    }

    public static class CaloriumUtility
    {
        public const float KilosPerCaloriumFlask = 8.0f;
        public const float FoodNetDensityRatio = 0.25f; // 4x compact nutrition density

        /// <summary>
        /// Returns temporary IV saline / nutri-gel fluid mass (in weight-hediff severity)
        /// that must not be extracted into RR_LiquidCalorium.
        /// </summary>
        public static float GetNonExtractableFluidSeverity(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null)
                return 0f;
            HediffDef salineDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_SalineDistension");
            if (salineDef == null)
                return 0f;
            if (pawn.health.hediffSet.GetFirstHediffOfDef(salineDef) is HediffWithComps h
                && h.TryGetComp<FatteningRig.HediffComp_SalineDistension>() is FatteningRig.HediffComp_SalineDistension sal)
            {
                return Mathf.Max(0f, sal.injectedWeightSeverity);
            }
            return 0f;
        }

        public static float GetNonExtractableFluidKg(Pawn pawn)
        {
            float fluidSev = GetNonExtractableFluidSeverity(pawn);
            return fluidSev > 0.0001f ? HediffUtility.SeverityToKilosWithoutBaseWeight(fluidSev) : 0f;
        }

        /// <summary>
        /// Extracts up to <paramref name="maxKilos"/> of excess real fat above <paramref name="minFloorKg"/>
        /// from <paramref name="pawn"/> (excluding temporary IV saline/gel fluid mass), applying stacking
        /// RR_CaloricallyDrained. Returns exact kg extracted.
        /// </summary>
        public static float ExtractWeightFromPawn(Pawn pawn, float maxKilos, float minFloorKg)
        {
            if (pawn == null || pawn.Dead || !pawn.RaceProps.Humanlike || maxKilos <= 0.01f)
                return 0f;

            Hediff weight = pawn.WeightHediff();
            if (weight == null)
                return 0f;

            float currentKg = HediffUtility.SeverityToKilosWithBaseWeight(weight.Severity);
            float nonExtractableKg = GetNonExtractableFluidKg(pawn);
            float floorKg = Mathf.Max(minFloorKg, GlobalSettings.minWeight.threshold + 10f);
            float availableKg = (currentKg - nonExtractableKg) - floorKg;
            if (availableKg <= 0.1f)
                return 0f;

            float toExtractKg = Mathf.Min(maxKilos, availableKg);
            float sevDelta = HediffUtility.KilosToSeverityWithoutBaseWeight(toExtractKg);
            float beforeSev = weight.Severity;

            HediffUtility.AddHediffSeverity(weight, pawn, -sevDelta, triggerMessages: false, useWeightMultipliers: false);
            float actualSevRemoved = Mathf.Max(0f, beforeSev - weight.Severity);
            if (actualSevRemoved <= 0.00001f)
                return 0f;

            float extractedKg = HediffUtility.SeverityToKilosWithoutBaseWeight(actualSevRemoved);

            // Refresh body sprite if stage changed
            if (pawn.TryGetComp<PawnBodyType_ThingComp>() is PawnBodyType_ThingComp pbt)
            {
                if (BodyTypeUtility.UpdatePawnSprite(pawn, pbt.PersonallyExempt, pbt.CategoricallyExempt, false, true))
                    pawn.Drawer?.renderer?.SetAllGraphicsDirty();
            }

            ApplyCaloricallyDrained(pawn, 0.025f * extractedKg);

            Map map = pawn.MapHeld;
            IntVec3 pos = pawn.PositionHeld;
            if (map != null && pos.IsValid && Rand.Chance(0.55f))
            {
                FleckMaker.ThrowDustPuffThick(pos.ToVector3Shifted(), map, 0.75f, new Color(1.0f, 0.72f, 0.36f, 0.55f));
            }

            return extractedKg;
        }

        public static void ApplyCaloricallyDrained(Pawn pawn, float severityDelta)
        {
            if (pawn == null || pawn.Dead || pawn.health?.hediffSet == null || severityDelta <= 0f)
                return;

            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail("RR_CaloricallyDrained");
            if (def == null)
                return;

            Hediff_CaloricallyDrained h = pawn.health.hediffSet.GetFirstHediffOfDef(def) as Hediff_CaloricallyDrained;
            if (h == null)
            {
                h = HediffMaker.MakeHediff(def, pawn) as Hediff_CaloricallyDrained;
                if (h == null)
                    return;
                h.Severity = Mathf.Min(1.0f, severityDelta);
                h.lastExtractedTick = Find.TickManager?.TicksGame ?? 0;
                pawn.health.AddHediff(h);
            }
            else
            {
                h.Severity = Mathf.Min(1.0f, h.Severity + severityDelta);
                h.lastExtractedTick = Find.TickManager?.TicksGame ?? 0;
            }
        }

        public static void RelieveCaloricallyDrained(Pawn pawn, float amount)
        {
            if (pawn == null || pawn.Dead || pawn.health?.hediffSet == null || amount <= 0f)
                return;

            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail("RR_CaloricallyDrained");
            if (def == null)
                return;

            Hediff h = pawn.health.hediffSet.GetFirstHediffOfDef(def);
            if (h == null)
                return;

            h.Severity = Mathf.Max(0f, h.Severity - amount);
            if (h.Severity <= 0.005f)
                pawn.health.RemoveHediff(h);
        }

        public static void DepositExtractedCalorium(Building source, float extractedKg, ref float flaskBufferKg, bool pipeToFoodNet)
        {
            if (source == null || extractedKg <= 0.001f)
                return;

            if (pipeToFoodNet)
            {
                IFoodNetworkAccess fn = FoodNetworkAccess.Current;
                float nutrition = extractedKg * 0.25f; // 8 kg -> 2.0 nutrition (matches 1 RR_LiquidCalorium flask!)
                float neededVol = nutrition * FoodNetDensityRatio;
                if (fn != null && fn.FreeCapacity(source) >= neededVol && fn.TryStore(source, nutrition, FoodNetDensityRatio))
                    return;
            }

            flaskBufferKg += extractedKg;
            if (flaskBufferKg >= KilosPerCaloriumFlask && source.Map != null)
            {
                int flasks = Mathf.FloorToInt(flaskBufferKg / KilosPerCaloriumFlask);
                flaskBufferKg -= flasks * KilosPerCaloriumFlask;
                ThingDef flaskDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_LiquidCalorium");
                if (flaskDef != null && flasks > 0)
                {
                    int limit = Mathf.Max(1, flaskDef.stackLimit);
                    while (flasks > 0)
                    {
                        Thing t = ThingMaker.MakeThing(flaskDef);
                        t.stackCount = Mathf.Min(flasks, limit);
                        flasks -= t.stackCount;
                        GenPlace.TryPlaceThing(t, source.Position, source.Map, ThingPlaceMode.Near);
                    }
                }
            }
        }

        /// <summary>
        /// StarPounds-style skin absorption: pawns standing on spilled RR_Filth_LiquidCalorium
        /// rapidly absorb the puddle straight through their skin into permanent weight!
        /// </summary>
        public static void TickSpilledCaloriumAbsorption(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || !pawn.Spawned || pawn.Map == null || !pawn.RaceProps.Humanlike)
                return;
            if (!Hediffs.Hediff_GluttoniumExposure.SupportsGluttoniumWeightGain(pawn))
                return;

            ThingDef puddleDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_Filth_LiquidCalorium");
            if (puddleDef == null)
                return;

            List<Thing> things = pawn.Position.GetThingList(pawn.Map);
            Filth puddle = null;
            for (int i = 0; i < things.Count; i++)
            {
                if (things[i].def == puddleDef && things[i] is Filth f)
                {
                    puddle = f;
                    break;
                }
            }

            if (puddle == null)
                return;

            puddle.ThinFilth();
            HediffUtility.QueueWeightGain(pawn, 4.5f);
            RelieveCaloricallyDrained(pawn, 0.12f);

            CloseContactFlecks.Droplet(pawn.DrawPos + new Vector3(0f, 0f, 0.15f), pawn.Map, new Color(1.0f, 0.72f, 0.36f, 0.90f));
            FleckMaker.ThrowDustPuffThick(pawn.DrawPos, pawn.Map, 0.8f, new Color(1.0f, 0.70f, 0.42f, 0.55f));
        }
    }

    // =========================================================================
    // 2. STANDALONE 2x2 CALORIUM EXTRACTOR (hose-linked OR walk-up!)
    // =========================================================================

    [StaticConstructorOnStartup]
    public class Building_CaloriumExtractor : Building
    {
        private const float HoseRange = 4.5f;
        private static readonly float[] FloorPresets = new[] { 75f, 120f, 200f, 350f };
        private static readonly Material HoseMat = MaterialPool.MatFrom(GenDraw.LineTexPath, ShaderDatabase.Transparent, new Color(1.0f, 0.72f, 0.34f, 0.85f));

        public bool pipeOutputToFoodNet = false;
        public float minWeightFloorKg = 75f;
        public float extractionBufferKg = 0f;
        private Pawn tetheredPawn;

        private CompPowerTrader powerComp;
        private CompFlickable flickComp;

        public new CompPowerTrader PowerComp => powerComp ?? (powerComp = GetComp<CompPowerTrader>());
        public CompFlickable FlickComp => flickComp ?? (flickComp = GetComp<CompFlickable>());

        public bool Powered => Spawned && Map != null
            && (PowerComp == null || PowerComp.PowerOn)
            && (FlickComp == null || FlickComp.SwitchIsOn);

        protected override void Tick()
        {
            base.Tick();
            if (tetheredPawn == null || !this.IsHashIntervalTick(90))
                return;

            if (!Powered || tetheredPawn.Dead || tetheredPawn.Destroyed || !tetheredPawn.Spawned || tetheredPawn.Map != Map
                || !tetheredPawn.Position.InHorDistOf(Position, HoseRange))
            {
                if (tetheredPawn != null && (tetheredPawn.Dead || !tetheredPawn.Spawned || tetheredPawn.Map != Map || !tetheredPawn.Position.InHorDistOf(Position, HoseRange)))
                    tetheredPawn = null;
                return;
            }

            if (Map.reservationManager.IsReserved(this))
                return;

            float extracted = CaloriumUtility.ExtractWeightFromPawn(tetheredPawn, 3.5f, minWeightFloorKg);
            if (extracted <= 0.01f)
            {
                Messages.Message($"{tetheredPawn.LabelShort} reached the {minWeightFloorKg:F0} kg floor; Calorium Extractor detached.", new LookTargets(this), MessageTypeDefOf.NeutralEvent, historical: false);
                tetheredPawn = null;
                return;
            }

            CaloriumUtility.DepositExtractedCalorium(this, extracted, ref extractionBufferKg, pipeOutputToFoodNet);
        }

        public bool TryExtractStepForUser(Pawn user)
        {
            if (!Powered || user == null || user.Dead)
                return false;

            float extracted = CaloriumUtility.ExtractWeightFromPawn(user, 3.5f, minWeightFloorKg);
            if (extracted <= 0.01f)
                return false;

            CaloriumUtility.DepositExtractedCalorium(this, extracted, ref extractionBufferKg, pipeOutputToFoodNet);
            return true;
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);
            if (tetheredPawn != null && tetheredPawn.Spawned && tetheredPawn.Map == Map && Powered)
            {
                Vector3 a = this.TrueCenter();
                Vector3 b = tetheredPawn.DrawPos;
                float alt = AltitudeLayer.MetaOverlays.AltitudeFor();
                a.y = alt;
                b.y = alt;
                GenDraw.DrawLineBetween(a, b, HoseMat, 0.18f);
            }
        }

        public override void DrawExtraSelectionOverlays()
        {
            base.DrawExtraSelectionOverlays();
            GenDraw.DrawRadiusRing(Position, HoseRange);
        }

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption opt in base.GetFloatMenuOptions(selPawn))
                yield return opt;

            if (selPawn == null || !selPawn.RaceProps.Humanlike)
                yield break;

            if (!Powered)
            {
                yield return new FloatMenuOption("Cannot extract Calorium: No power", null);
                yield break;
            }

            float curKg = selPawn.Weight();
            if (curKg <= minWeightFloorKg + 1f)
            {
                yield return new FloatMenuOption($"Cannot extract Calorium: Below {minWeightFloorKg:F0} kg floor", null);
                yield break;
            }

            JobDef jobDef = DefDatabase<JobDef>.GetNamedSilentFail("RR_UseCaloriumExtractor");
            if (jobDef != null)
            {
                yield return new FloatMenuOption($"Extract Liquid Calorium (down to {minWeightFloorKg:F0} kg)", () =>
                {
                    Job job = JobMaker.MakeJob(jobDef, this);
                    selPawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                });
            }
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
                yield return g;

            yield return new Command_Toggle
            {
                defaultLabel = pipeOutputToFoodNet ? "Output: FoodNet Pipe" : "Output: Bottle Flasks",
                defaultDesc = "Toggle whether extracted Liquid Calorium pumps directly into connected FoodNet pipes (4x density) or bottles into physical Liquid Calorium flasks.",
                icon = Utilities.Resources.FILL_STOMACH_ICON,
                isActive = () => pipeOutputToFoodNet,
                toggleAction = () =>
                {
                    pipeOutputToFoodNet = !pipeOutputToFoodNet;
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
                }
            };

            yield return new Command_Action
            {
                defaultLabel = $"Floor: {minWeightFloorKg:F0} kg",
                defaultDesc = "Cycle minimum target weight floor before extraction stops (75 / 120 / 200 / 350 kg).",
                icon = Utilities.Resources.EMPTY_STOMACH_ICON,
                action = () =>
                {
                    float next = FloorPresets[0];
                    for (int i = 0; i < FloorPresets.Length; i++)
                    {
                        if (FloorPresets[i] > minWeightFloorKg + 1f)
                        {
                            next = FloorPresets[i];
                            break;
                        }
                    }
                    minWeightFloorKg = next;
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
                }
            };

            if (tetheredPawn == null)
            {
                yield return new Command_Action
                {
                    defaultLabel = "Tether nearby pawn",
                    defaultDesc = $"Attach the Calorium siphon hose to a nearby bedridden colonist, Blob Bed occupant, or prisoner within {HoseRange:F1} cells.",
                    icon = ContentFinder<Texture2D>.Get("UI/Commands/Attack", true),
                    action = BeginTetherTargeting
                };
            }
            else
            {
                yield return new Command_Action
                {
                    defaultLabel = $"Detach {tetheredPawn.LabelShort}",
                    defaultDesc = "Disconnect the Calorium siphon hose.",
                    icon = ContentFinder<Texture2D>.Get("UI/Commands/Halt", true),
                    action = () =>
                    {
                        tetheredPawn = null;
                        SoundDefOf.Tick_Low.PlayOneShotOnCamera(null);
                    }
                };
            }
        }

        private void BeginTetherTargeting()
        {
            Find.Targeter.BeginTargeting(
                new TargetingParameters { canTargetPawns = true, canTargetLocations = false },
                t =>
                {
                    if (t.Pawn != null && !t.Pawn.Dead && t.Pawn.RaceProps.Humanlike && t.Pawn.Position.InHorDistOf(Position, HoseRange))
                    {
                        tetheredPawn = t.Pawn;
                        SoundDefOf.Tick_High.PlayOneShotOnCamera(null);
                    }
                },
                t => { if (t.Pawn != null) GenDraw.DrawTargetHighlight(t); },
                t => t.Pawn != null && !t.Pawn.Dead && t.Pawn.RaceProps.Humanlike && t.Pawn.Position.InHorDistOf(Position, HoseRange));
        }

        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder(base.GetInspectString());
            if (sb.Length > 0) sb.AppendLine();
            sb.Append($"Output: {(pipeOutputToFoodNet ? "FoodNet Pipe (4x density)" : "Bottled Flasks")} | Floor: {minWeightFloorKg:F0} kg");
            if (tetheredPawn != null)
            {
                sb.Append($"\nTethered: {tetheredPawn.LabelShortCap} ({tetheredPawn.Weight():F1} kg)");
                if (Spawned && Map.reservationManager.IsReserved(this))
                    sb.Append(" (hose paused while reserved)");
            }
            if (extractionBufferKg > 0.05f)
                sb.Append($"\nFlask buffer: {extractionBufferKg:F1} / {CaloriumUtility.KilosPerCaloriumFlask:F0} kg");
            return sb.ToString().TrimEndNewlines();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref pipeOutputToFoodNet, "rrCaloriumPipeToFoodNet", false);
            Scribe_Values.Look(ref minWeightFloorKg, "rrCaloriumFloorKg", 75f);
            Scribe_Values.Look(ref extractionBufferKg, "rrCaloriumBufferKg", 0f);
            Scribe_References.Look(ref tetheredPawn, "rrCaloriumTetheredPawn");
        }
    }

    public class JobDriver_UseCaloriumExtractor : JobDriver
    {
        private Building_CaloriumExtractor Extractor => TargetA.Thing as Building_CaloriumExtractor;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => Extractor == null || !Extractor.Powered);

            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);

            Toil extract = ToilMaker.MakeToil("ExtractCalorium");
            extract.defaultCompleteMode = ToilCompleteMode.Delay;
            extract.defaultDuration = 900;
            extract.WithProgressBarToilDelay(TargetIndex.A);
            extract.tickAction = () =>
            {
                if (pawn.IsHashIntervalTick(90))
                {
                    if (!Extractor.TryExtractStepForUser(pawn))
                        ReadyForNextToil();
                }
            };
            yield return extract;
        }
    }

    // =========================================================================
    // 3. CALORIUM SOAKING BATH VAT (2x2) + CHERENKOV-PINK FLUX IMMERSION POOL
    // =========================================================================

    [StaticConstructorOnStartup]
    public class Building_CaloriumBathVat : Building, IThingHolder
    {
        private static readonly Material BathLiquidMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.98f, 0.64f, 0.44f, 0.78f));
        private static readonly Material BathGlowMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(1.0f, 0.80f, 0.56f, 0.40f));
        private static readonly Material BathFluxMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.96f, 0.32f, 0.78f, 0.82f));
        private static readonly Material BathFluxGlowMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(1.0f, 0.56f, 0.92f, 0.48f));
        private static readonly Material BathVoidMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.68f, 0.24f, 0.94f, 0.86f));

        public const int MaxImmersedRods = 2;

        /// <summary>Optional Rimatomics hooks to inspect and consume nuclear FuelLevel on immersed rods.</summary>
        public static readonly List<Func<Thing, float>> CustomRodChargeGetters = new List<Func<Thing, float>>();
        public static readonly List<Action<Thing, float>> CustomRodChargeConsumers = new List<Action<Thing, float>>();

        public bool autoFillFromFoodNet = true;
        public bool fluxImmersionEnabled = true;
        public ThingOwner<Thing> immersedRods;

        private CompPowerTrader powerComp;
        private CompRefuelable refuelComp;
        private CompFlickable flickComp;

        public Building_CaloriumBathVat()
        {
            immersedRods = new ThingOwner<Thing>(this, oneStackOnly: false, LookMode.Deep);
        }

        public new CompPowerTrader PowerComp => powerComp ?? (powerComp = GetComp<CompPowerTrader>());
        public CompRefuelable RefuelComp => refuelComp ?? (refuelComp = GetComp<CompRefuelable>());
        public CompFlickable FlickComp => flickComp ?? (flickComp = GetComp<CompFlickable>());

        public bool Active => Spawned && Map != null
            && (PowerComp == null || PowerComp.PowerOn)
            && (FlickComp == null || FlickComp.SwitchIsOn);

        public bool HasFluid => RefuelComp != null && RefuelComp.Fuel >= 0.2f;

        public int ImmersedRodCount => immersedRods?.Count ?? 0;

        public static float GetRodFuelFraction(Thing rod)
        {
            if (rod == null)
                return 0f;
            for (int i = 0; i < CustomRodChargeGetters.Count; i++)
            {
                try
                {
                    float val = CustomRodChargeGetters[i](rod);
                    if (val >= 0f)
                        return Mathf.Clamp01(val);
                }
                catch { }
            }
            return 0f;
        }

        public static void ConsumeRodCharge(Thing rod, float delta)
        {
            if (rod == null || delta <= 0f)
                return;
            for (int i = 0; i < CustomRodChargeConsumers.Count; i++)
            {
                try { CustomRodChargeConsumers[i](rod, delta); } catch { }
            }
        }

        /// <summary>True when any immersed rod still holds active fissile/flux charge (&gt; 8%).</summary>
        public bool HasChargedRodImmersed
        {
            get
            {
                if (immersedRods == null) return false;
                for (int i = 0; i < immersedRods.Count; i++)
                {
                    if (GetRodFuelFraction(immersedRods[i]) > 0.08f)
                        return true;
                }
                return false;
            }
        }

        /// <summary>True when a Void-Gluttonium rod is immersed AND still carries active charge (&gt; 8%).</summary>
        public bool HasChargedVoidRodImmersed
        {
            get
            {
                if (immersedRods == null) return false;
                for (int i = 0; i < immersedRods.Count; i++)
                {
                    Thing r = immersedRods[i];
                    if (r?.def?.defName == "RR_VoidGluttoniumFuelRod" && GetRodFuelFraction(r) > 0.08f)
                        return true;
                }
                return false;
            }
        }

        public bool HasVoidRodImmersed
        {
            get
            {
                if (immersedRods == null) return false;
                for (int i = 0; i < immersedRods.Count; i++)
                    if (immersedRods[i]?.def?.defName == "RR_VoidGluttoniumFuelRod")
                        return true;
                return false;
            }
        }

        public bool HasPipedFluxAvailable
        {
            get
            {
                if (!fluxImmersionEnabled) return false;
                PipeSystem.PipeNet net = ComplexLogistics.FluxLogisticsUtility.GetPipeComp(this, ComplexLogistics.FluxLogisticsUtility.FluxNetDefName)?.PipeNet;
                return net != null && net.Stored >= 1.5f;
            }
        }

        /// <summary>
        /// True when Cherenkov-Pink Flux mode is actively powered by piped Flux OR a rod with remaining charge (&gt; 8%).
        /// Spent rods (&lt;= 8%) still provide safe cooling-pool warmth &amp; mild residual decay glow.
        /// </summary>
        public bool IsFluxCharged => Active && HasFluid && (HasChargedRodImmersed || HasPipedFluxAvailable);

        public bool HasSpentCoolingPoolRods => Active && HasFluid && ImmersedRodCount > 0 && !HasChargedRodImmersed;

        public ThingOwner GetDirectlyHeldThings() => immersedRods;
        public void GetChildHolders(List<IThingHolder> outChildren) =>
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, GetDirectlyHeldThings());

        public static bool IsSupportedImmersionRod(Thing t)
        {
            string dn = t?.def?.defName;
            return dn == "RR_GluttoniumFuelRod" || dn == "RR_VoidGluttoniumFuelRod";
        }

        public static bool HasActiveFluxBathNear(Map map, IntVec3 pos, float radius = 4.5f)
        {
            if (map == null) return false;
            ThingDef vatDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_CaloriumBathVat");
            if (vatDef == null) return false;
            List<Thing> vats = map.listerThings.ThingsOfDef(vatDef);
            float rSq = radius * radius;
            for (int i = 0; i < vats.Count; i++)
            {
                if (vats[i] is Building_CaloriumBathVat v && v.IsFluxCharged && v.Position.DistanceToSquared(pos) <= rSq)
                    return true;
            }
            return false;
        }

        protected override void Tick()
        {
            base.Tick();
            if (!Active || !this.IsHashIntervalTick(180))
                return;

            // Optional FoodNet pipe refill using dense slurry!
            if (autoFillFromFoodNet && RefuelComp != null && RefuelComp.FuelPercentOfMax < 0.90f)
            {
                float drawn = FoodNetworkAccess.DrawWithDensity(this, 1.0f, out float ratio);
                if (drawn > 0f)
                {
                    float fuelGain = drawn * (ratio <= 0.50f ? 0.65f : 0.40f);
                    RefuelComp.Refuel(fuelGain);
                }
            }

            // Immersed rods slowly radiate heat into the bath (faster if charged, gentle residual warmth if spent)
            if (ImmersedRodCount > 0 && HasFluid && Map != null)
            {
                bool charged = HasChargedRodImmersed;
                GenTemperature.PushHeat(Position, Map, (charged ? 2.6f : 1.1f) * ImmersedRodCount);
                if (charged)
                {
                    // Gentle ambient decay (~0.00018/180 ticks = ~0.06/day while actively heating vat)
                    for (int i = 0; i < immersedRods.Count; i++)
                        ConsumeRodCharge(immersedRods[i], 0.00018f);
                }

                if (Rand.Chance(charged ? 0.55f : 0.22f))
                {
                    Color cherenkov = HasChargedVoidRodImmersed
                        ? new Color(0.76f, 0.28f, 0.98f, 0.58f)
                        : new Color(1.0f, 0.36f, 0.80f, 0.50f);
                    FleckMaker.ThrowDustPuffThick(this.TrueCenter(), Map, 0.82f, cherenkov);
                }
            }
            else if (IsFluxCharged && Map != null && Rand.Chance(0.45f))
            {
                FleckMaker.ThrowDustPuffThick(this.TrueCenter(), Map, 0.80f, new Color(1.0f, 0.36f, 0.80f, 0.50f));
            }
        }

        public bool TickSoakForPawn(Pawn soaker)
        {
            if (!Active || !HasFluid || soaker == null || soaker.Dead)
                return false;

            // 0.16 Calorium/pulse (~3.2 flasks / ~25.6 kg worth per full 20-pulse soak)
            RefuelComp.ConsumeFuel(0.16f);

            bool fluxMode = IsFluxCharged;
            bool voidMode = fluxMode && HasChargedVoidRodImmersed;
            bool spentGlow = !fluxMode && HasSpentCoolingPoolRods;

            if (fluxMode)
            {
                if (HasChargedRodImmersed)
                {
                    // Consume real FuelLevel per energized soak pulse (~0.016 per full 20-pulse soak -> ~60 soaks per fresh rod!)
                    for (int i = 0; i < immersedRods.Count; i++)
                    {
                        if (GetRodFuelFraction(immersedRods[i]) > 0.08f)
                        {
                            ConsumeRodCharge(immersedRods[i], 0.0008f);
                            break;
                        }
                    }
                }
                else if (fluxImmersionEnabled)
                {
                    PipeSystem.PipeNet net = ComplexLogistics.FluxLogisticsUtility.GetPipeComp(this, ComplexLogistics.FluxLogisticsUtility.FluxNetDefName)?.PipeNet;
                    if (net != null && net.Stored >= 1.5f)
                        net.DrawAmongStorage(1.5f, net.storages);
                }
            }

            // Rebalanced direct dermal absorption (+17 kg base / +20 kg spent pool / +25 kg active Flux / +31 kg active Void rod per full 20-pulse soak)
            float kgPulse = voidMode ? 1.55f : (fluxMode ? 1.25f : (spentGlow ? 1.00f : 0.85f));
            HediffUtility.QueueWeightGain(soaker, kgPulse);
            CaloriumUtility.RelieveCaloricallyDrained(soaker, fluxMode ? 0.20f : 0.14f);

            if (fluxMode || spentGlow)
            {
                ComplexLogistics.FluxLogisticsUtility.ApplyFluxDose(
                    soaker,
                    exposureDose: voidMode ? 0.028f : (fluxMode ? 0.018f : 0.007f),
                    gasPressureDose: 0f,
                    isVoidFlux: voidMode);

                if (voidMode)
                {
                    HediffDef vfDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_VoidFascination");
                    if (vfDef != null && soaker.health?.hediffSet != null)
                        HealthUtility.AdjustSeverity(soaker, vfDef, 0.014f);
                }
            }

            if (soaker.needs?.joy != null)
                soaker.needs.joy.CurLevel = Mathf.Min(1f, soaker.needs.joy.CurLevel + (fluxMode ? 0.022f : 0.015f));
            if (soaker.needs?.comfort != null)
                soaker.needs.comfort.CurLevel = Mathf.Min(1f, soaker.needs.comfort.CurLevel + 0.028f);

            if (Map != null && Rand.Chance(0.60f))
            {
                Color fx = voidMode ? new Color(0.76f, 0.30f, 0.98f, 0.60f)
                    : (fluxMode || spentGlow ? new Color(1.0f, 0.38f, 0.80f, 0.56f) : new Color(1.0f, 0.72f, 0.44f, 0.50f));
                FleckMaker.ThrowDustPuffThick(this.TrueCenter(), Map, 0.85f, fx);
            }

            return HasFluid;
        }

        public void SpillCaloriumPuddles(int count)
        {
            if (Map == null || count <= 0)
                return;

            ThingDef puddleDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_Filth_LiquidCalorium");
            if (puddleDef == null)
                return;

            int spilled = 0;
            foreach (IntVec3 c in GenRadial.RadialCellsAround(Position, 2.4f, useCenter: false))
            {
                if (spilled >= count)
                    break;
                if (!c.InBounds(Map) || !c.Walkable(Map) || c.GetEdifice(Map) != null)
                    continue;
                if (FilthMaker.TryMakeFilth(c, Map, puddleDef))
                    spilled++;
            }
        }

        public void EjectAllImmersedRods()
        {
            if (immersedRods == null || immersedRods.Count == 0 || Map == null)
                return;
            immersedRods.TryDropAll(Position, Map, ThingPlaceMode.Near);
            SoundDefOf.Tick_Low.PlayOneShotOnCamera(null);
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            if (Map != null)
            {
                if (immersedRods != null && immersedRods.Count > 0)
                    immersedRods.TryDropAll(Position, Map, ThingPlaceMode.Near);
                if (mode == DestroyMode.KillFinalize && RefuelComp != null && RefuelComp.Fuel >= 2f)
                    SpillCaloriumPuddles(Mathf.Clamp(Mathf.RoundToInt(RefuelComp.Fuel * 0.4f), 2, 9));
            }
            base.DeSpawn(mode);
        }

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            if (immersedRods != null && immersedRods.Count > 0 && MapHeld != null)
                immersedRods.TryDropAll(PositionHeld, MapHeld, ThingPlaceMode.Near);
            base.Destroy(mode);
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);
            if (!Spawned || RefuelComp == null || RefuelComp.FuelPercentOfMax <= 0.02f)
                return;

            float fill = RefuelComp.FuelPercentOfMax;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.realtimeSinceStartup * (IsFluxCharged ? 3.8f : 2.6f));
            float sz = Mathf.Lerp(0.72f, 1.16f, fill);
            Vector3 poolPos = new Vector3(drawLoc.x, drawLoc.y + 0.04f, drawLoc.z + 0.02f);

            bool anyPink = IsFluxCharged || HasSpentCoolingPoolRods;
            Material baseMat = !anyPink ? BathLiquidMat : (HasChargedVoidRodImmersed ? BathVoidMat : BathFluxMat);
            Material glowMat = !anyPink ? BathGlowMat : BathFluxGlowMat;

            Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(poolPos, Quaternion.identity, new Vector3(sz, 1f, sz)), baseMat, 0);
            if (Active)
                Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(poolPos + Vector3.up * 0.01f, Quaternion.identity, new Vector3(sz * (0.72f + 0.10f * pulse), 1f, sz * (0.72f + 0.10f * pulse))), glowMat, 0);
        }

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption opt in base.GetFloatMenuOptions(selPawn))
                yield return opt;

            if (selPawn == null || !selPawn.RaceProps.Humanlike)
                yield break;

            // Offer rod immersion option if Gluttonium/Void fuel rods exist on the map!
            if (ImmersedRodCount < MaxImmersedRods && Map != null)
            {
                Thing rod = FindNearestFuelRod(selPawn);
                JobDef loadDef = DefDatabase<JobDef>.GetNamedSilentFail("RR_LoadRodIntoBathVat");
                if (rod != null && loadDef != null)
                {
                    yield return new FloatMenuOption($"Immerse {rod.LabelNoCount} into Bath Vat (Flux Pool)", () =>
                    {
                        Job j = JobMaker.MakeJob(loadDef, rod, this);
                        j.count = 1;
                        selPawn.jobs.TryTakeOrderedJob(j, JobTag.Misc);
                    });
                }
            }

            if (!Active)
            {
                yield return new FloatMenuOption("Cannot soak: Bath Vat offline", null);
                yield break;
            }
            if (!HasFluid)
            {
                yield return new FloatMenuOption("Cannot soak: Refill with Liquid Calorium or FoodNet slurry", null);
                yield break;
            }

            JobDef soakDef = DefDatabase<JobDef>.GetNamedSilentFail("RR_SoakInCaloriumVat");
            if (soakDef != null)
            {
                string lbl = HasChargedVoidRodImmersed ? "Soak in Void-Flux Immersion Pool"
                    : (IsFluxCharged ? "Soak in Cherenkov-Pink Flux Pool"
                    : (HasSpentCoolingPoolRods ? "Soak in Spent-Rod Cooling Pool" : "Soak in Calorium Bath Vat"));
                yield return new FloatMenuOption(lbl, () =>
                {
                    Job job = JobMaker.MakeJob(soakDef, this);
                    selPawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                });
            }
        }

        private Thing FindNearestFuelRod(Pawn worker)
        {
            ThingDef std = DefDatabase<ThingDef>.GetNamedSilentFail("RR_GluttoniumFuelRod");
            ThingDef vd = DefDatabase<ThingDef>.GetNamedSilentFail("RR_VoidGluttoniumFuelRod");
            Thing best = null;
            float bestDist = float.MaxValue;
            foreach (ThingDef td in new[] { std, vd })
            {
                if (td == null) continue;
                List<Thing> list = Map.listerThings.ThingsOfDef(td);
                for (int i = 0; i < list.Count; i++)
                {
                    Thing t = list[i];
                    if (t == null || !t.Spawned || t.IsForbidden(worker) || !worker.CanReserveAndReach(t, PathEndMode.ClosestTouch, Danger.Some))
                        continue;
                    float d = t.Position.DistanceToSquared(worker.Position);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        best = t;
                    }
                }
            }
            return best;
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
                yield return g;

            yield return new Command_Toggle
            {
                defaultLabel = "Auto-fill from FoodNet",
                defaultDesc = "Automatically top up the soaking vat from connected FoodNet pipes when slurry is available.",
                icon = Utilities.Resources.FILL_STOMACH_ICON,
                isActive = () => autoFillFromFoodNet,
                toggleAction = () =>
                {
                    autoFillFromFoodNet = !autoFillFromFoodNet;
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
                }
            };

            yield return new Command_Toggle
            {
                defaultLabel = "Flux Immersion Pipe",
                defaultDesc = "Draw from connected Lead-Lined Flux Conduits (or immerse Gluttonium Fuel Rods) to charge this vat into a Cherenkov-Pink Flux Immersion Pool (+70% dermal absorption & +25% efficiency to nearby Hydro-Gel Synthesizers).",
                icon = Utilities.Resources.FILL_STOMACH_ICON,
                isActive = () => fluxImmersionEnabled,
                toggleAction = () =>
                {
                    fluxImmersionEnabled = !fluxImmersionEnabled;
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
                }
            };

            if (ImmersedRodCount > 0)
            {
                yield return new Command_Action
                {
                    defaultLabel = $"Eject Fuel Rods ({ImmersedRodCount}/{MaxImmersedRods})",
                    defaultDesc = "Retrieve immersed Gluttonium/Void fuel rods from the soaking pool.",
                    icon = ContentFinder<Texture2D>.Get("UI/Commands/PodEject", true),
                    action = EjectAllImmersedRods
                };
            }

            if (RefuelComp != null && RefuelComp.Fuel >= 2f)
            {
                yield return new Command_Action
                {
                    defaultLabel = "Spill Calorium",
                    defaultDesc = "Release 2 units of Liquid Calorium onto adjacent floor tiles as skin-absorbing Calorium puddles.",
                    icon = Utilities.Resources.EMPTY_STOMACH_ICON,
                    action = () =>
                    {
                        RefuelComp.ConsumeFuel(2f);
                        SpillCaloriumPuddles(3);
                        SoundDefOf.Tick_Low.PlayOneShotOnCamera(null);
                    }
                };
            }
        }

        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder(base.GetInspectString());
            if (sb.Length > 0) sb.AppendLine();
            string modeLabel = HasChargedVoidRodImmersed
                ? "Void-Flux Immersion Pool (+31 kg/soak, consumes rod charge)"
                : (IsFluxCharged
                    ? "Cherenkov-Pink Flux Pool (+25 kg/soak, consumes piped Flux or rod charge)"
                    : (HasSpentCoolingPoolRods
                        ? "Spent-Rod Cooling Pool (+20 kg/soak residual decay glow)"
                        : "Standard Calorium (+17 kg/soak)"));
            sb.Append($"Mode: {modeLabel}");
            if (ImmersedRodCount > 0)
            {
                float maxCharge = 0f;
                for (int i = 0; i < immersedRods.Count; i++)
                    maxCharge = Mathf.Max(maxCharge, GetRodFuelFraction(immersedRods[i]));
                sb.Append($"\nImmersed Rods: {ImmersedRodCount}/{MaxImmersedRods} (peak charge {maxCharge:P0}, water-shielded)");
            }
            if (IsFluxCharged)
                sb.Append("\nSynergy: +25% efficiency to Hydro-Gel Synthesizers within 4.5 cells");
            return sb.ToString().TrimEndNewlines();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref autoFillFromFoodNet, "rrBathAutoFillFoodNet", true);
            Scribe_Values.Look(ref fluxImmersionEnabled, "rrBathFluxImmersion", true);
            Scribe_Deep.Look(ref immersedRods, "rrBathImmersedRods", this);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && immersedRods == null)
                immersedRods = new ThingOwner<Thing>(this, oneStackOnly: false, LookMode.Deep);
        }
    }

    public class JobDriver_LoadRodIntoBathVat : JobDriver
    {
        private Thing Rod => TargetA.Thing;
        private Building_CaloriumBathVat Vat => TargetB.Thing as Building_CaloriumBathVat;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TargetA, job, 1, 1, null, errorOnFailed)
                && pawn.Reserve(TargetB, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.B);
            this.FailOn(() => Vat == null || Vat.ImmersedRodCount >= Building_CaloriumBathVat.MaxImmersedRods);

            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch).FailOnDespawnedNullOrForbidden(TargetIndex.A);
            yield return Toils_Haul.StartCarryThing(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch);

            Toil drop = ToilMaker.MakeToil("ImmerseRod");
            drop.initAction = () =>
            {
                Thing carried = pawn.carryTracker?.CarriedThing;
                if (carried != null && Vat != null && Vat.ImmersedRodCount < Building_CaloriumBathVat.MaxImmersedRods)
                {
                    Thing single = carried.SplitOff(1);
                    if (!Vat.immersedRods.TryAdd(single, canMergeWithExistingStacks: false))
                        GenPlace.TryPlaceThing(single, Vat.Position, Vat.Map, ThingPlaceMode.Near);
                    else
                        SoundDefOf.Tick_High?.PlayOneShot(SoundInfo.InMap(new TargetInfo(Vat.Position, Vat.Map)));
                }
            };
            drop.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return drop;
        }
    }

    public class JobDriver_SoakInCaloriumVat : JobDriver
    {
        private Building_CaloriumBathVat Vat => TargetA.Thing as Building_CaloriumBathVat;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => Vat == null || !Vat.Active || !Vat.HasFluid);

            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.OnCell);

            Toil soak = ToilMaker.MakeToil("SoakInCaloriumVat");
            soak.defaultCompleteMode = ToilCompleteMode.Delay;
            soak.defaultDuration = 1200;
            soak.WithProgressBarToilDelay(TargetIndex.A);
            soak.tickAction = () =>
            {
                if (pawn.IsHashIntervalTick(60))
                {
                    if (!Vat.TickSoakForPawn(pawn))
                        ReadyForNextToil();
                }
            };
            yield return soak;
        }
    }

    public class JoyGiver_SoakInCaloriumVat : JoyGiver
    {
        public override Job TryGiveJob(Pawn pawn)
        {
            if (pawn == null || !pawn.Spawned || pawn.Map == null || !pawn.RaceProps.Humanlike)
                return null;

            ThingComp_PawnAttitude att = pawn.TryGetComp<ThingComp_PawnAttitude>();
            if (att == null || att.weightOpinion < WeightOpinion.Like)
                return null;

            ThingDef vatDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_CaloriumBathVat");
            if (vatDef == null)
                return null;

            Thing best = GenClosest.ClosestThingReachable(
                pawn.Position,
                pawn.Map,
                ThingRequest.ForDef(vatDef),
                PathEndMode.OnCell,
                TraverseParms.For(pawn),
                maxDistance: 45f,
                validator: t => t is Building_CaloriumBathVat v && v.Active && v.HasFluid && !t.IsForbidden(pawn) && pawn.CanReserve(t));

            if (best == null)
                return null;

            return JobMaker.MakeJob(def.jobDef, best);
        }
    }
}
