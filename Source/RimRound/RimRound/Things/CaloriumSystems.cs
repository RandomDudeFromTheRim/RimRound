using RimRound.AI;
using RimRound.Comps;
using RimRound.FeedingTube;
using RimRound.FeedingTube.Comps;
using RimRound.Utilities;
using RimWorld;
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
        /// Extracts up to <paramref name="maxKilos"/> of excess weight above <paramref name="minFloorKg"/>
        /// from <paramref name="pawn"/>, applying stacking RR_CaloricallyDrained. Returns exact kg extracted.
        /// </summary>
        public static float ExtractWeightFromPawn(Pawn pawn, float maxKilos, float minFloorKg)
        {
            if (pawn == null || pawn.Dead || !pawn.RaceProps.Humanlike || maxKilos <= 0.01f)
                return 0f;

            Hediff weight = pawn.WeightHediff();
            if (weight == null)
                return 0f;

            float currentKg = HediffUtility.SeverityToKilosWithBaseWeight(weight.Severity);
            float floorKg = Mathf.Max(minFloorKg, GlobalSettings.minWeight.threshold + 10f);
            float availableKg = currentKg - floorKg;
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
    // 3. CALORIUM SOAKING BATH VAT (2x2) + SOAKING JOB & JOYGIVER
    // =========================================================================

    [StaticConstructorOnStartup]
    public class Building_CaloriumBathVat : Building
    {
        private static readonly Material BathLiquidMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.98f, 0.64f, 0.44f, 0.78f));
        private static readonly Material BathGlowMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(1.0f, 0.80f, 0.56f, 0.40f));

        public bool autoFillFromFoodNet = true;

        private CompPowerTrader powerComp;
        private CompRefuelable refuelComp;
        private CompFlickable flickComp;

        public new CompPowerTrader PowerComp => powerComp ?? (powerComp = GetComp<CompPowerTrader>());
        public CompRefuelable RefuelComp => refuelComp ?? (refuelComp = GetComp<CompRefuelable>());
        public CompFlickable FlickComp => flickComp ?? (flickComp = GetComp<CompFlickable>());

        public bool Active => Spawned && Map != null
            && (PowerComp == null || PowerComp.PowerOn)
            && (FlickComp == null || FlickComp.SwitchIsOn);

        public bool HasFluid => RefuelComp != null && RefuelComp.Fuel >= 0.2f;

        protected override void Tick()
        {
            base.Tick();
            if (!Active || !autoFillFromFoodNet || RefuelComp == null || !this.IsHashIntervalTick(180))
                return;

            // Optional FoodNet pipe refill using dense slurry!
            if (RefuelComp.FuelPercentOfMax < 0.90f)
            {
                float drawn = FoodNetworkAccess.DrawWithDensity(this, 1.0f, out float ratio);
                if (drawn > 0f)
                {
                    float fuelGain = drawn * (ratio <= 0.50f ? 0.65f : 0.40f);
                    RefuelComp.Refuel(fuelGain);
                }
            }
        }

        public bool TickSoakForPawn(Pawn soaker)
        {
            if (!Active || !HasFluid || soaker == null || soaker.Dead)
                return false;

            RefuelComp.ConsumeFuel(0.14f);

            // Direct dermal absorption: bypasses stomach fullness completely!
            HediffUtility.QueueWeightGain(soaker, 2.0f);
            CaloriumUtility.RelieveCaloricallyDrained(soaker, 0.14f);

            if (soaker.needs?.joy != null)
                soaker.needs.joy.CurLevel = Mathf.Min(1f, soaker.needs.joy.CurLevel + 0.015f);
            if (soaker.needs?.comfort != null)
                soaker.needs.comfort.CurLevel = Mathf.Min(1f, soaker.needs.comfort.CurLevel + 0.025f);

            if (Map != null && Rand.Chance(0.60f))
                FleckMaker.ThrowDustPuffThick(this.TrueCenter(), Map, 0.85f, new Color(1.0f, 0.72f, 0.44f, 0.50f));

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

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            if (mode == DestroyMode.KillFinalize && RefuelComp != null && RefuelComp.Fuel >= 2f && Map != null)
                SpillCaloriumPuddles(Mathf.Clamp(Mathf.RoundToInt(RefuelComp.Fuel * 0.4f), 2, 9));
            base.Destroy(mode);
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);
            if (!Spawned || RefuelComp == null || RefuelComp.FuelPercentOfMax <= 0.02f)
                return;

            float fill = RefuelComp.FuelPercentOfMax;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.realtimeSinceStartup * 2.6f);
            float sz = Mathf.Lerp(0.72f, 1.16f, fill);
            Vector3 poolPos = new Vector3(drawLoc.x, drawLoc.y + 0.04f, drawLoc.z + 0.02f);
            Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(poolPos, Quaternion.identity, new Vector3(sz, 1f, sz)), BathLiquidMat, 0);
            if (Active)
                Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(poolPos + Vector3.up * 0.01f, Quaternion.identity, new Vector3(sz * (0.72f + 0.08f * pulse), 1f, sz * (0.72f + 0.08f * pulse))), BathGlowMat, 0);
        }

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption opt in base.GetFloatMenuOptions(selPawn))
                yield return opt;

            if (selPawn == null || !selPawn.RaceProps.Humanlike)
                yield break;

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
                yield return new FloatMenuOption("Soak in Calorium Bath Vat", () =>
                {
                    Job job = JobMaker.MakeJob(soakDef, this);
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
            sb.Append($"FoodNet auto-fill: {(autoFillFromFoodNet ? "ON" : "OFF")} | Dermal absorption: +2.2 kg/s while soaking");
            return sb.ToString().TrimEndNewlines();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref autoFillFromFoodNet, "rrBathAutoFillFoodNet", true);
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
