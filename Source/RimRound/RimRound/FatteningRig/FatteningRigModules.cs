using RimRound.Comps;
using RimRound.FeedingTube;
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

namespace RimRound.FatteningRig
{
    /// <summary>
    /// Base class for linkable Fattening Platform facility modules. Uses RimWorld's native
    /// CompFacility + CompCableConnection to draw animated hoses/cables to occupied platforms
    /// (just like Anomaly's Building_BioferriteHarvester).
    /// </summary>
    public abstract class Building_FatteningRigModuleBase : Building, IFatteningRigModule
    {
        private CompFacility facilityComp;
        private CompPowerTrader powerComp;
        private CompCableConnection cableComp;
        private bool initialized;

        public CompFacility FacilityComp => facilityComp ?? (facilityComp = GetComp<CompFacility>());
        public new CompPowerTrader PowerComp => powerComp ?? (powerComp = GetComp<CompPowerTrader>());
        public CompCableConnection CableComp => cableComp ?? (cableComp = GetComp<CompCableConnection>());
        public List<Thing> LinkedBuildings => FacilityComp?.LinkedBuildings;

        protected bool HasPower => PowerComp == null || PowerComp.PowerOn;

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            if (!respawningAfterLoad)
                EnsureInitialized();
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            if (FacilityComp != null)
            {
                FacilityComp.OnLinkAdded -= OnLinkChanged;
                FacilityComp.OnLinkRemoved -= OnLinkChanged;
            }
            initialized = false;
            base.DeSpawn(mode);
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);
            if (!initialized)
                EnsureInitialized();
        }

        private void EnsureInitialized()
        {
            if (initialized)
                return;
            initialized = true;
            if (FacilityComp != null)
            {
                FacilityComp.OnLinkAdded += OnLinkChanged;
                FacilityComp.OnLinkRemoved += OnLinkChanged;
            }
            RebuildCables();
        }

        private void OnLinkChanged(CompFacility facility, Thing thing) => RebuildCables();

        public void NotifyPlatformOccupancyChanged() => RebuildCables();

        public override void Notify_DefsHotReloaded()
        {
            base.Notify_DefsHotReloaded();
            RebuildCables();
        }

        protected virtual void RebuildCables()
        {
            if (CableComp == null || LinkedBuildings == null)
                return;
            CableComp.RebuildCables(LinkedBuildings, t => t is Building_FatteningPlatform p && p.Occupied);
        }

        protected IEnumerable<Building_FatteningPlatform> ActivePlatforms()
        {
            if (LinkedBuildings == null)
                yield break;
            for (int i = 0; i < LinkedBuildings.Count; i++)
            {
                if (LinkedBuildings[i] is Building_FatteningPlatform p && p.Occupied && p.mode != FatteningPlatformMode.Paused)
                    yield return p;
            }
        }
    }

    // -------------------------------------------------------------------------
    // MODULE 1: 1x1 Inline Slurry Booster Pump (FoodNet pipe-connected!)
    // Drop ANYWHERE on your RimRound Food Pipes (utility room, kitchen, corridor)
    // — no need to crowd expanding Fattening Platforms! Dynamically renders
    // bolted brass coupling collars on whichever cardinal sides connect to pipes.
    // -------------------------------------------------------------------------
    [StaticConstructorOnStartup]
    public class Building_IndustrialSlurryPump : Building
    {
        public int pumpSpeedTier = 1; // 1 = 1x, 2 = 3x, 3 = 6x
        private bool pumpingNow;
        private bool needsPipeSupply;
        private CompPowerTrader powerComp;
        private CompFlickable flickComp;

        private const int PulseInterval = 60;
        private const float BaseNutritionPerPulse = 0.25f;

        private static readonly Material FlangeBrassMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.84f, 0.65f, 0.30f, 0.96f));
        private static readonly Material FlangeCollarMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.30f, 0.33f, 0.37f, 0.96f));

        public new CompPowerTrader PowerComp => powerComp ?? (powerComp = GetComp<CompPowerTrader>());
        public CompFlickable FlickComp => flickComp ?? (flickComp = GetComp<CompFlickable>());
        public bool HasPower => (PowerComp == null || PowerComp.PowerOn) && (FlickComp == null || FlickComp.SwitchIsOn);

        public float SpeedMultiplier
        {
            get
            {
                switch (pumpSpeedTier)
                {
                    case 2: return 3f;
                    case 3: return 6f;
                    default: return 1f;
                }
            }
        }

        public override bool IsWorking() => HasPower && pumpingNow;

        private int CountPipedPlatforms()
        {
            if (Map == null) return 0;
            ThingDef ifpDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_FatteningPlatform");
            if (ifpDef == null) return 0;
            int count = 0;
            List<Thing> allIfps = Map.listerThings.ThingsOfDef(ifpDef);
            for (int i = 0; i < allIfps.Count; i++)
            {
                if (allIfps[i] is Building_FatteningPlatform bp && !bp.Destroyed && FoodNetworkAccess.SharesNetwork(this, bp))
                    count++;
            }
            return count;
        }

        private List<Building_FatteningPlatform> CollectTargetPlatforms()
        {
            List<Building_FatteningPlatform> targets = new List<Building_FatteningPlatform>();
            HashSet<int> seen = new HashSet<int>();

            // Real buildable FoodNet pipe connections (RR_TD_FeedingTubeConduit / Hidden Food Pipe) — unlimited range!
            if (Map != null)
            {
                ThingDef ifpDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_FatteningPlatform");
                if (ifpDef != null)
                {
                    List<Thing> allIfps = Map.listerThings.ThingsOfDef(ifpDef);
                    for (int i = 0; i < allIfps.Count; i++)
                    {
                        if (allIfps[i] is Building_FatteningPlatform bp && !bp.Destroyed
                            && FoodNetworkAccess.SharesNetwork(this, bp))
                        {
                            if (seen.Add(bp.thingIDNumber) && bp.Occupied && bp.mode != FatteningPlatformMode.Paused)
                                targets.Add(bp);
                        }
                    }
                }
            }
            return targets;
        }

        private bool HasFoodPipeAdjacentOnSide(Rot4 side, out Vector3 edgeMidWorld)
        {
            edgeMidWorld = DrawPos;
            if (!Spawned || Map == null)
                return false;

            IntVec3 adj = Position + side.FacingCell;
            if (!adj.InBounds(Map))
                return false;

            List<Thing> things = adj.GetThingList(Map);
            for (int i = 0; i < things.Count; i++)
            {
                if (things[i] != this && things[i].TryGetComp<FeedingTube.Comps.FoodTransmitter_ThingComp>() != null)
                {
                    edgeMidWorld = (Position.ToVector3Shifted() + adj.ToVector3Shifted()) * 0.5f;
                    return true;
                }
            }
            return false;
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);
            if (!Spawned || Map == null)
                return;

            // Crisp centered bolted brass coupling collars ONLY on cardinal edges connected to FoodNet pipes/vats/IFPs!
            Rot4[] sides = new[] { Rot4.North, Rot4.East, Rot4.South, Rot4.West };
            for (int i = 0; i < 4; i++)
            {
                Rot4 s = sides[i];
                if (!HasFoodPipeAdjacentOnSide(s, out Vector3 mid))
                    continue;

                bool horiz = s == Rot4.East || s == Rot4.West;
                Vector3 pos = new Vector3(mid.x, drawLoc.y + 0.05f, mid.z);
                Vector3 collarScale = horiz ? new Vector3(0.22f, 1f, 0.34f) : new Vector3(0.34f, 1f, 0.22f);
                Vector3 bandScale = horiz ? new Vector3(0.10f, 1f, 0.28f) : new Vector3(0.28f, 1f, 0.10f);

                Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(pos, Quaternion.identity, collarScale), FlangeCollarMat, 0);
                Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(pos + Vector3.up * 0.01f, Quaternion.identity, bandScale), FlangeBrassMat, 0);
            }
        }

        protected override void Tick()
        {
            base.Tick();
            if (!HasPower)
            {
                pumpingNow = false;
                return;
            }

            if (!this.IsHashIntervalTick(PulseInterval))
                return;

            pumpingNow = false;
            needsPipeSupply = false;
            float wantedPerPawn = BaseNutritionPerPulse * SpeedMultiplier;
            List<Building_FatteningPlatform> targets = CollectTargetPlatforms();

            for (int i = 0; i < targets.Count; i++)
            {
                Building_FatteningPlatform platform = targets[i];
                if (!platform.Powered)
                    continue;

                FoodNetworkAccess.TryGetTelemetry(this, out _, out _, out float pipeRatio);
                float flowMult = platform.GetPumpFlowMultiplier();
                float wantedForThis = wantedPerPawn * flowMult;
                float requested = Mathf.Min(wantedForThis, platform.PumpNutritionRoom(pipeRatio));
                if (requested <= 0.0001f)
                    continue;

                float drawReq = requested * platform.GetSlurryUsageMultiplier();
                float drawn = FoodNetworkAccess.DrawWithDensity(this, drawReq, out float actualDensity);
                if (drawn <= 0f)
                {
                    needsPipeSupply = true;
                    break;
                }

                float deliveredNutrition = drawn / Mathf.Max(0.25f, platform.GetSlurryUsageMultiplier());
                pumpingNow |= platform.PumpNutrition(deliveredNutrition, actualDensity, fromConstrictorBioRig: false) > 0f;
            }
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
                yield return g;

            string tierLabel = pumpSpeedTier == 1 ? "Normal (1x)" : (pumpSpeedTier == 2 ? "Heavy (3x)" : "Industrial (6x)");
            yield return new Command_Action
            {
                defaultLabel = $"Flow: {tierLabel}",
                defaultDesc = "Adjust pumping pressure into all Industrial Fattening Platforms sharing this Food Pipe network.",
                icon = Utilities.Resources.FILL_STOMACH_ICON,
                action = () =>
                {
                    pumpSpeedTier = (pumpSpeedTier % 3) + 1;
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
                }
            };
        }

        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder(base.GetInspectString());
            if (sb.Length > 0) sb.AppendLine();
            FoodNetworkAccess.TryGetTelemetry(this, out float netStored, out float netCap, out float ratio);
            int pipedCount = CountPipedPlatforms();
            sb.Append($"Inline Booster: {SpeedMultiplier:F0}x ({BaseNutritionPerPulse * SpeedMultiplier:F2} nut/s) | Piped IFP bays: {pipedCount}");
            sb.AppendLine();
            if (netCap > 0.01f)
                sb.Append($"Food Pipe Grid: {netStored:F1} / {netCap:F0} L (density {ratio:F2} L/nut) — ");
            else
                sb.Append("Connect to RimRound Food Pipes linking Food Vats and IFP bays — ");
            sb.Append(!HasPower ? "Offline" : pumpingNow ? "Pressurizing IFP(s)" :
                needsPipeSupply ? "No slurry in connected Food Vats" : "Standby");
            return sb.ToString();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref pumpSpeedTier, "pumpSpeedTier", 1);
        }
    }

    /// <summary>
    /// Highlights connected Food Pipe links cleanly when placing/selecting the 1x1 Inline Slurry Booster Pump.
    /// </summary>
    public class PlaceWorker_SlurryPumpPorts : PlaceWorker
    {
        public override void DrawGhost(ThingDef def, IntVec3 center, Rot4 rot, Color ghostCol, Thing thing = null)
        {
            Map map = Find.CurrentMap;
            if (map == null)
                return;
            List<IntVec3> connectedEdges = new List<IntVec3>();
            for (int d = 0; d < 4; d++)
            {
                IntVec3 adj = center + GenAdj.CardinalDirections[d];
                if (!adj.InBounds(map)) continue;
                List<Thing> list = adj.GetThingList(map);
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].TryGetComp<FeedingTube.Comps.FoodTransmitter_ThingComp>() != null)
                    {
                        connectedEdges.Add(adj);
                        break;
                    }
                }
            }
            if (connectedEdges.Count > 0)
                GenDraw.DrawFieldEdges(connectedEdges, new Color(0.95f, 0.76f, 0.30f));

            // If already spawned and sharing a FoodNet with IFPs, draw clean amber telemetry lines to every piped bay!
            if (thing is Building_IndustrialSlurryPump pump && pump.Spawned)
            {
                ThingDef ifpDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_FatteningPlatform");
                if (ifpDef != null)
                {
                    List<Thing> ifps = map.listerThings.ThingsOfDef(ifpDef);
                    for (int i = 0; i < ifps.Count; i++)
                    {
                        if (ifps[i] is Building_FatteningPlatform bp && FoodNetworkAccess.SharesNetwork(pump, bp))
                            GenDraw.DrawLineBetween(pump.TrueCenter(), bp.TrueCenter(), SimpleColor.Yellow);
                    }
                }
            }
        }
    }

    // -------------------------------------------------------------------------
    // MODULE 1B: 2x2 Piped Hydro-Gel Synthesizer + RR_SalineDistension HediffComp
    // Dual-mode pipe-integrated fluid plant:
    //   • Medical IV Saline (Chemfuel/Neutroamine, ZERO food): rapid BloodLoss reversal
    //     (~0.8h from 85% BloodLoss to 0%), fast body swell, ~1.33d drain.
    //   • Nutri-Gel Polymer (draws small feed from RR Food Pipes or VNPE Paste Pipes):
    //     +30% visible swell, 3x slower ~4d drain, passively hydrolyzes into Need_Food
    //     (40-55% hunger offset without hurting IFP digestion!), +20-40% dairy bonus!
    // Output pumps straight through the existing Stabilizer & Gel IV pipe bus
    // (RR_StabilizerPipeNet) — ZERO extra pipe types or remove-pipe buttons!
    // -------------------------------------------------------------------------
    public enum SalineSynthMode : byte
    {
        Auto = 0,
        MedicalSaline = 1,
        NutriGelPolymer = 2
    }

    public class HediffCompProperties_SalineDistension : HediffCompProperties
    {
        public HediffCompProperties_SalineDistension()
        {
            compClass = typeof(HediffComp_SalineDistension);
        }
    }

    public class HediffComp_SalineDistension : HediffComp
    {
        public float injectedWeightSeverity = 0f;
        public float polymerPurity = 0f; // 0 = Medical IV Saline, 1 = Nutri-Gel Polymer
        public float stretchConditioningProgress = 0f;
        public int lastPressurizedTick = -9999;
        public float lastDecayDailyRate = 0.75f;
        public string lastRateSummary = "";

        public bool IsActivelyPressurized =>
            Find.TickManager != null && (Find.TickManager.TicksGame - lastPressurizedTick) <= 180;

        public float BaseNonFluidWeightSeverity =>
            Mathf.Max(0f, (Pawn?.WeightHediff()?.Severity ?? 0f) - injectedWeightSeverity);

        public float ComputeFrameFactor()
        {
            if (Pawn == null) return 1f;
            float bs = Mathf.Clamp(Pawn.BodySize, 0.45f, 2.5f);
            float baseW = BaseNonFluidWeightSeverity;
            return Mathf.Clamp(0.75f + 0.25f * bs + Mathf.Min(1.25f, baseW * 0.85f), 0.75f, 2.50f);
        }

        public void InjectFluid(float bloatDelta, float weightSevDelta, float incomingPurity, bool surge)
        {
            if (Pawn == null || Pawn.Dead)
                return;
            lastPressurizedTick = Find.TickManager?.TicksGame ?? 0;

            float prevVol = Mathf.Max(0.01f, parent.Severity);
            float addVol = Mathf.Max(0.001f, bloatDelta);
            polymerPurity = Mathf.Clamp01((prevVol * polymerPurity + addVol * Mathf.Clamp01(incomingPurity)) / (prevVol + addVol));
            parent.Severity = Mathf.Clamp01(parent.Severity + bloatDelta);

            if (weightSevDelta > 0f)
            {
                injectedWeightSeverity += weightSevDelta;
                Utilities.HediffUtility.AddHediffSeverity(
                    Defs.HediffDefOf.RimRound_Weight,
                    Pawn,
                    weightSevDelta,
                    triggerMessages: false,
                    useWeightMultipliers: false);
                RefreshPawnSprite();
            }

            // Safely condition native RimRound RR_StretchedBeyond capacity over time!
            stretchConditioningProgress += surge ? 0.022f : 0.010f;
            if (stretchConditioningProgress >= 1.0f)
            {
                stretchConditioningProgress = 0f;
                TryAdvanceNativeStretch(Pawn);
            }
        }

        internal static void TryAdvanceNativeStretch(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null || Defs.HediffDefOf.RR_StretchedBeyond == null)
                return;
            int curLevel = Hediffs.Hediff_RROverfilled.StretchedLevel(pawn);
            if (curLevel >= Hediffs.Hediff_RROverfilled.MaxStretched)
                return;
            Hediff s = pawn.health.hediffSet.GetFirstHediffOfDef(Defs.HediffDefOf.RR_StretchedBeyond);
            if (s == null)
            {
                s = HediffMaker.MakeHediff(Defs.HediffDefOf.RR_StretchedBeyond, pawn);
                s.Severity = 1f;
                pawn.health.AddHediff(s);
            }
            else
            {
                s.Severity = Mathf.Min(Hediffs.Hediff_RROverfilled.MaxStretched, s.Severity + 1f);
            }
        }

        private void RefreshPawnSprite()
        {
            if (Pawn?.TryGetComp<PawnBodyType_ThingComp>() is PawnBodyType_ThingComp pbt)
            {
                if (BodyTypeUtility.UpdatePawnSprite(Pawn, pbt.PersonallyExempt, pbt.CategoricallyExempt, false, true))
                    Pawn.Drawer?.renderer?.SetAllGraphicsDirty();
            }
        }

        public void BleedFraction(float frac)
        {
            frac = Mathf.Clamp01(frac);
            if (Pawn == null || Pawn.Dead || frac <= 0f)
                return;
            float dropSev = injectedWeightSeverity * frac;
            if (dropSev > 0.0001f)
            {
                injectedWeightSeverity = Mathf.Max(0f, injectedWeightSeverity - dropSev);
                Hediff w = Pawn.WeightHediff();
                if (w != null)
                {
                    w.Severity = Mathf.Max(0.01f, w.Severity - dropSev);
                    RefreshPawnSprite();
                }
            }
            parent.Severity = Mathf.Max(0f, parent.Severity * (1f - frac));
        }

        internal static float GetMetabolicHungerMultiplier(Pawn p)
        {
            if (p?.needs?.food == null)
                return 1.0f;
            // Normalized against standard human base food fall (~1.6 / 60000 = 0.00002667/tick)
            float fall = p.needs.food.FoodFallPerTickAssumingCategory(HungerCategory.Fed, ignoreMalnutrition: true);
            return Mathf.Clamp(fall / 0.0000266667f, 0.50f, 2.25f);
        }

        public float ComputeDecayPerInterval(out string summary)
        {
            // Base: 0.75 sev/day = 0.00225 per 180-tick interval (~1.33d pure IV Saline; ~4.0d Nutri-Gel Polymer)
            float gelRetention = Mathf.Lerp(1.00f, 0.33f, polymerPurity);
            float filt = Pawn.health?.capacities?.GetLevel(PawnCapacityDefOf.BloodFiltration) ?? 1.0f;
            float filtrationFactor = Mathf.Clamp(0.45f + 0.55f * filt, 0.45f, 1.85f);
            float hungerStat = GetMetabolicHungerMultiplier(Pawn);
            float metaDecayFactor = Mathf.Clamp(0.70f + 0.30f * hungerStat, 0.85f, 1.38f);

            bool onIfp = Pawn.ParentHolder is Building_FatteningPlatform;
            float activityFactor;
            string actLabel;
            if (onIfp) { activityFactor = 0.65f; actLabel = "On IFP"; }
            else if (Pawn.Spawned && Pawn.pather != null && Pawn.pather.MovingNow) { activityFactor = 1.35f; actLabel = "Walking"; }
            else if (Pawn.Downed || Pawn.InBed()) { activityFactor = 0.75f; actLabel = "Resting"; }
            else { activityFactor = 1.00f; actLabel = "Idle"; }

            float frameFactor = ComputeFrameFactor();
            float inertiaFactor = Mathf.Clamp(1.0f / Mathf.Sqrt(frameFactor), 0.70f, 1.15f);

            float perInterval = Mathf.Clamp(0.00225f * gelRetention * filtrationFactor * metaDecayFactor * activityFactor * inertiaFactor, 0.00025f, 0.012f);
            lastDecayDailyRate = perInterval * (60000f / 180f);
            summary = $"Gel {gelRetention:F2}x • Kidneys {filtrationFactor:F2}x • Meta {metaDecayFactor:F2}x • {actLabel} {activityFactor:F2}x";
            return perInterval;
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);
            if (Pawn == null || Pawn.Dead || !Pawn.IsHashIntervalTick(180))
                return;

            // Passive residual BloodLoss resuscitation while distended (>= 15% fluid volume)
            if (parent.Severity >= 0.15f && RimWorld.HediffDefOf.BloodLoss != null)
            {
                Hediff bl = Pawn.health?.hediffSet?.GetFirstHediffOfDef(RimWorld.HediffDefOf.BloodLoss);
                if (bl != null && bl.Severity > 0.001f)
                {
                    float passiveHeal = 0.004f * (1.20f - 0.50f * polymerPurity);
                    bl.Severity = Mathf.Max(0f, bl.Severity - passiveHeal);
                    if (bl.Severity <= 0.001f)
                        Pawn.health.RemoveHediff(bl);
                }
            }

            if (!IsActivelyPressurized)
            {
                float sevDrop = ComputeDecayPerInterval(out lastRateSummary);
                float prevSev = Mathf.Max(0.001f, parent.Severity);
                float ratio = Mathf.Clamp01(sevDrop / prevSev);

                // Nutri-Gel Polymer passively hydrolyzes into Need_Food (~40-55% hunger offset without slowing IFP digestion!)
                if (Pawn.needs?.food != null && Pawn.needs.food.CurLevelPercentage < 0.98f)
                {
                    float nutRestore = sevDrop * (0.25f + 1.45f * polymerPurity) * Mathf.Clamp(Pawn.BodySize, 0.5f, 2f);
                    Pawn.needs.food.CurLevel = Mathf.Min(Pawn.needs.food.MaxLevel, Pawn.needs.food.CurLevel + nutRestore);
                }

                BleedFraction(ratio);
                if (parent.Severity <= 0.004f)
                {
                    BleedFraction(1f);
                    Pawn.health.RemoveHediff(parent);
                }
            }
            else
            {
                ComputeDecayPerInterval(out lastRateSummary);
            }
        }

        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();
            if (injectedWeightSeverity > 0.0001f && Pawn != null && !Pawn.Dead)
            {
                Hediff w = Pawn.WeightHediff();
                if (w != null)
                {
                    w.Severity = Mathf.Max(0.01f, w.Severity - injectedWeightSeverity);
                    RefreshPawnSprite();
                }
                injectedWeightSeverity = 0f;
            }
        }

        private float FluidKilos => Mathf.Max(0f,
            Utilities.HediffUtility.SeverityToKilosWithBaseWeight(injectedWeightSeverity)
            - Utilities.HediffUtility.SeverityToKilosWithBaseWeight(0f));

        public override string CompLabelInBracketsExtra
        {
            get
            {
                if (injectedWeightSeverity <= 0.001f) return null;
                string tag = polymerPurity >= 0.65f ? "gel" : (polymerPurity <= 0.35f ? "saline" : "mix");
                return $"+{FluidKilos:F1} kg {tag}";
            }
        }

        public override string CompTipStringExtra
        {
            get
            {
                string blendStr = polymerPurity >= 0.70f ? $"Nutri-Gel Polymer ({polymerPurity * 100f:F0}%)"
                    : (polymerPurity <= 0.30f ? $"Medical IV Saline ({(1f - polymerPurity) * 100f:F0}%)"
                    : $"Hybrid IV/Gel ({polymerPurity * 100f:F0}% polymer)");
                float hoursLeft = lastDecayDailyRate > 0.01f ? (parent.Severity / lastDecayDailyRate) * 24f : 0f;
                int dairyPct = Mathf.RoundToInt((0.20f + 0.10f * parent.Severity + 0.10f * polymerPurity) * 100f);
                return $"Fluid mass: +{FluidKilos:F1} kg ({blendStr})\n" +
                    $"State: {(IsActivelyPressurized ? "Actively pressurized via IV line" : $"Draining ({lastDecayDailyRate * 100f:F0}%/day, ~{hoursLeft:F1}h left)")}\n" +
                    (!string.IsNullOrEmpty(lastRateSummary) ? $"Factors: {lastRateSummary}\n" : "") +
                    $"Benefits: Reverses BloodLoss • Offsets hunger • +{dairyPct}% dairy yield • Conditions stretch ceiling.";
            }
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref injectedWeightSeverity, "injectedWeightSeverity", 0f);
            Scribe_Values.Look(ref polymerPurity, "polymerPurity", 0f);
            Scribe_Values.Look(ref stretchConditioningProgress, "stretchConditioningProgress", 0f);
            Scribe_Values.Look(ref lastPressurizedTick, "lastPressurizedTick", -9999);
            Scribe_Values.Look(ref lastDecayDailyRate, "lastDecayDailyRate", 0.75f);
        }
    }

    [StaticConstructorOnStartup]
    public class Building_SalineInjector : Building
    {
        public const float MaxGelCapacity = 120f;
        private const int PulseInterval = 60;

        public SalineSynthMode synthMode = SalineSynthMode.Auto;
        public float internalGelStored = 0f;
        public float internalPolymerPurity = 0f; // 0 = Medical IV Saline, 1 = Nutri-Gel Polymer

        private CompPowerTrader powerComp;
        private CompFlickable flickComp;
        private CompRefuelable fuelComp;
        private bool synthesizingNow;
        private bool pumpingNow;

        private static readonly Material GaugeTrackMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.08f, 0.10f, 0.12f, 0.95f));
        private static readonly Material IvCyanMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.34f, 0.78f, 0.96f, 0.96f));
        private static readonly Material GelAquaMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.30f, 0.91f, 0.66f, 0.96f));

        public new CompPowerTrader PowerComp => powerComp ?? (powerComp = GetComp<CompPowerTrader>());
        public CompFlickable FlickComp => flickComp ?? (flickComp = GetComp<CompFlickable>());
        public CompRefuelable FuelComp => fuelComp ?? (fuelComp = GetComp<CompRefuelable>());

        public bool Active => Spawned && Map != null
            && (PowerComp == null || PowerComp.PowerOn)
            && (FlickComp == null || FlickComp.SwitchIsOn);

        public float FuelLeft => FuelComp?.Fuel ?? 0f;
        public float InternalGelStored => internalGelStored;
        public float InternalPolymerPurity => internalPolymerPurity;

        public string SynthModeLabel
        {
            get
            {
                switch (synthMode)
                {
                    case SalineSynthMode.MedicalSaline: return "Medical IV Saline";
                    case SalineSynthMode.NutriGelPolymer: return "Nutri-Gel Polymer";
                    default: return "Auto (Gel > IV)";
                }
            }
        }

        public void CycleSynthMode()
        {
            synthMode = (SalineSynthMode)(((int)synthMode + 1) % 3);
        }

        public PipeSystem.CompResource GetStabilizerPipeComp() =>
            ComplexLogistics.FluxLogisticsUtility.GetPipeComp(this, ComplexLogistics.FluxLogisticsUtility.StabilizerNetDefName);

        public PipeSystem.CompResource GetVnpePastePipeComp() =>
            ComplexLogistics.FluxLogisticsUtility.GetPipeComp(this, "VNPE_NutrientPasteNet");

        public List<Building_FatteningPlatform> GetPipedPlatforms()
        {
            List<Building_FatteningPlatform> list = new List<Building_FatteningPlatform>();
            PipeSystem.CompResource stab = GetStabilizerPipeComp();
            if (stab?.PipeNet?.connectors != null)
            {
                foreach (PipeSystem.CompResource conn in stab.PipeNet.connectors)
                {
                    if (conn?.parent is Building_FatteningPlatform bp && !bp.Destroyed)
                        list.Add(bp);
                }
            }
            return list;
        }

        public int CountPipedPlatforms() => GetPipedPlatforms().Count;

        private void AddGelToTank(float liters, float purity)
        {
            if (liters <= 0f) return;
            float space = Mathf.Max(0f, MaxGelCapacity - internalGelStored);
            float add = Mathf.Min(space, liters);
            if (add <= 0.0001f) return;
            internalPolymerPurity = Mathf.Clamp01((internalGelStored * internalPolymerPurity + add * Mathf.Clamp01(purity)) / (internalGelStored + add));
            internalGelStored += add;
        }

        private bool TrySynthesizeBatch()
        {
            if (internalGelStored >= MaxGelCapacity - 0.1f)
                return false;

            bool tryGel = synthMode == SalineSynthMode.Auto || synthMode == SalineSynthMode.NutriGelPolymer;
            bool tryIv = synthMode == SalineSynthMode.Auto || synthMode == SalineSynthMode.MedicalSaline;

            // 1. Nutri-Gel Polymer: draws tiny nutrient feed from RimRound Food Pipes, VNPE Paste pipes,
            //    or adjacent Refrigerated Dairy pipes! Distilled high-density FoodNet slurry grants up to +50% gel yield.
            if (tryGel)
            {
                bool gotFeed = false;
                float densityBonusMult = 1.0f;
                float drawnRr = FoodNetworkAccess.DrawWithDensity(this, 0.08f, out float rrRatio);
                if (drawnRr >= 0.04f)
                {
                    gotFeed = true;
                    if (rrRatio > 0.01f && rrRatio < 0.85f)
                    {
                        float conc = 1f / rrRatio; // e.g., 2x..10x distilled slurry
                        densityBonusMult = Mathf.Clamp(1.0f + (conc - 1.0f) * 0.12f, 1.0f, 1.50f);
                    }
                }
                else
                {
                    PipeSystem.CompResource vnpe = GetVnpePastePipeComp();
                    if (vnpe?.PipeNet != null && vnpe.PipeNet.Stored >= 0.09f)
                    {
                        vnpe.PipeNet.DrawAmongStorage(0.09f, out float drawnPaste, null);
                        if (drawnPaste >= 0.05f)
                            gotFeed = true;
                    }
                    else if (Map != null)
                    {
                        PipeSystem.PipeNet dairyNet = ComplexLogistics.FluxLogisticsUtility.FindPipeNetNear(
                            Map, Position, 2.2f, ComplexLogistics.FluxLogisticsUtility.DairyNetDefName);
                        if (dairyNet != null && dairyNet.Stored >= 0.8f)
                        {
                            dairyNet.DrawAmongStorage(0.8f, out float drawnMilk, null);
                            if (drawnMilk >= 0.4f)
                            {
                                gotFeed = true;
                                densityBonusMult = 1.15f; // Rich dairy fat makes smoother Nutri-Gel polymer!
                            }
                        }
                    }
                }

                if (gotFeed)
                {
                    float liters = 1.5f * densityBonusMult;
                    // Optional Neutroamine/Chemfuel catalyst boosts synthesis yield +33% without blocking!
                    if (FuelComp != null && FuelComp.Fuel >= 0.02f)
                    {
                        FuelComp.ConsumeFuel(0.02f);
                        liters = 2.0f * densityBonusMult;
                    }
                    AddGelToTank(liters, 1.0f);
                    return true;
                }
            }

            // 2. Medical IV Saline (ZERO food!): turns Chemfuel / Neutroamine into sterile IV resuscitation fluid!
            if (tryIv && FuelComp != null && FuelComp.Fuel >= 0.18f)
            {
                FuelComp.ConsumeFuel(0.18f);
                AddGelToTank(1.5f, 0.0f);
                return true;
            }

            return false;
        }

        protected override void Tick()
        {
            base.Tick();
            if (!Active)
            {
                synthesizingNow = false;
                pumpingNow = false;
                return;
            }

            if (PowerComp != null)
                PowerComp.PowerOutput = synthesizingNow ? -1050f : -850f;

            if (!this.IsHashIntervalTick(PulseInterval))
                return;

            synthesizingNow = TrySynthesizeBatch();
            pumpingNow = false;

            if (internalGelStored <= 0.1f)
                return;

            HediffDef salineDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_SalineDistension");
            if (salineDef == null)
                return;

            List<Building_FatteningPlatform> targets = GetPipedPlatforms();
            for (int i = 0; i < targets.Count; i++)
            {
                Building_FatteningPlatform platform = targets[i];
                if (!platform.Occupied || !platform.Powered || platform.mode == FatteningPlatformMode.Paused || platform.salinePressureLevel <= 0)
                    continue;
                if (internalGelStored <= 0.1f)
                    break;

                Pawn held = platform.HeldPawn;
                if (held == null || held.Dead || held.health?.hediffSet == null)
                    continue;

                bool surge = platform.salinePressureLevel >= 2;
                HediffWithComps h = held.health.hediffSet.GetFirstHediffOfDef(salineDef) as HediffWithComps;
                if (h == null)
                {
                    h = HediffMaker.MakeHediff(salineDef, held) as HediffWithComps;
                    if (h == null) continue;
                    h.Severity = 0.02f;
                    held.health.AddHediff(h);
                }

                HediffComp_SalineDistension comp = h.TryGetComp<HediffComp_SalineDistension>();
                if (comp == null)
                    continue;

                // Active BloodLoss IV resuscitation (Medical Saline heals 0.018–0.032/s; Nutri-Gel 45% speed!)
                if (RimWorld.HediffDefOf.BloodLoss != null)
                {
                    Hediff bl = held.health.hediffSet.GetFirstHediffOfDef(RimWorld.HediffDefOf.BloodLoss);
                    if (bl != null && bl.Severity > 0.001f)
                    {
                        float bloodHeal = (surge ? 0.032f : 0.018f) * Mathf.Lerp(1.00f, 0.45f, internalPolymerPurity);
                        bl.Severity = Mathf.Max(0f, bl.Severity - bloodHeal);
                        if (bl.Severity <= 0.001f)
                            held.health.RemoveHediff(bl);
                    }
                }

                int stretched = Hediffs.Hediff_RROverfilled.StretchedLevel(held);
                float steadyCap = Mathf.Clamp(0.70f + 0.05f * stretched, 0.70f, 0.85f);

                // Smart Controller safety: auto-caps Surge at 92% to prevent accidental blowouts (unless StressLimit)!
                bool smartGuardSurge = surge && platform.HasModule(IFPModuleId.SmartController) && platform.strainGuardThrottle && platform.mode != FatteningPlatformMode.StressLimit;
                if ((!surge && h.Severity >= steadyCap) || (smartGuardSurge && h.Severity >= 0.92f))
                {
                    float maintLiters = 0.22f;
                    if (internalGelStored >= maintLiters)
                    {
                        internalGelStored -= maintLiters;
                        comp.lastPressurizedTick = Find.TickManager?.TicksGame ?? 0;
                        pumpingNow = true;
                    }
                    continue;
                }

                // Pawn-stat-scaled infusion math
                float frameFactor = comp.ComputeFrameFactor();
                float adaptFactor = 1.0f + 0.20f * stretched;
                float hungerStat = HediffComp_SalineDistension.GetMetabolicHungerMultiplier(held);
                float foodPct = held.needs?.food?.CurLevelPercentage ?? 1.0f;
                float metaFactor = Mathf.Clamp(0.85f + 0.15f * hungerStat + (1f - foodPct) * 0.15f, 0.80f, 1.30f);
                float bypassMult = platform.HasModule(IFPModuleId.ParenteralSalineBypass) ? 1.30f : 1.0f;
                float pharmaMult = platform.HasModule(IFPModuleId.PharmaInfusionBus) ? 1.15f : 1.0f;
                float polymerMassMult = Mathf.Lerp(1.0f, 1.30f, internalPolymerPurity);

                float baseFlow = surge ? 0.020f : 0.010f;
                float bloatDelta = baseFlow * (adaptFactor / Mathf.Sqrt(frameFactor)) * metaFactor * bypassMult * pharmaMult;
                float weightSevDelta = bloatDelta * 0.55f * frameFactor * polymerMassMult;
                float litersNeeded = (surge ? 1.8f : 0.9f) * Mathf.Clamp(bloatDelta / baseFlow, 0.70f, 2.0f);

                if (internalGelStored < litersNeeded)
                {
                    float frac = internalGelStored / litersNeeded;
                    bloatDelta *= frac;
                    weightSevDelta *= frac;
                    internalGelStored = 0f;
                }
                else
                {
                    internalGelStored -= litersNeeded;
                }

                pumpingNow = true;
                comp.InjectFluid(bloatDelta, weightSevDelta, internalPolymerPurity, surge);

                // Over-pressurized Surge Blowout (>= 0.99 bloat)
                if (surge && h.Severity >= 0.99f)
                {
                    if (platform.mode == FatteningPlatformMode.StressLimit && !BurstPoint.CannotBurst(held))
                    {
                        GameComponent_IFPResearch.Instance?.RecordIncident(held, fatalBurst: true, platform.GetExperimentalDataMultiplier() * platform.GetHardwareMultiplier(), isStressTest: true);
                        platform.EjectContents();
                        MeldBurstUtility.BeginBurst(held, $"{held.LabelShort} suffered a catastrophic Hydro-Gel over-pressurization burst on {platform.UnitDisplayName}!");
                    }
                    else
                    {
                        comp.BleedFraction(0.45f);
                        platform.salinePressureLevel = 1;
                        if (Map != null)
                        {
                            FleckMaker.ThrowDustPuffThick(platform.DrawPos, Map, 2.2f, new Color(0.45f, 0.88f, 0.92f, 0.72f));
                            FilthMaker.TryMakeFilth(platform.Position, Map, ThingDefOf.Filth_Water, 3);
                        }
                        Messages.Message(
                            $"{platform.UnitDisplayName}: Hydro-Gel pressure blowout on {held.LabelShort}! Relief valves dumped 45% fluid bloat and stepped bay down to Steady.",
                            new LookTargets(platform),
                            MessageTypeDefOf.CautionInput);
                    }
                }
            }
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);
            if (!Spawned || Map == null) return;

            // Live horizontal tank gauge on bottom front bezel of the 2x2 Hydro-Gel Synthesizer
            float fill = Mathf.Clamp01(internalGelStored / MaxGelCapacity);
            Vector3 barCenter = new Vector3(drawLoc.x, drawLoc.y + 0.06f, drawLoc.z - 0.72f);
            Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(barCenter, Quaternion.identity, new Vector3(1.16f, 1f, 0.16f)), GaugeTrackMat, 0);
            if (fill > 0.01f)
            {
                float w = 1.08f * fill;
                Vector3 fillPos = new Vector3(barCenter.x - (1.08f - w) * 0.5f, barCenter.y + 0.01f, barCenter.z);
                Material fillMat = internalPolymerPurity >= 0.5f ? GelAquaMat : IvCyanMat;
                Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(fillPos, Quaternion.identity, new Vector3(w, 1f, 0.10f)), fillMat, 0);
            }
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
                yield return g;

            yield return new Command_Action
            {
                defaultLabel = $"Mode: {SynthModeLabel}",
                defaultDesc = "Switch synthesis mode:\n• Auto: Synthesizes Nutri-Gel Polymer whenever Food/VNPE pipes are stocked, falling back to zero-food Medical IV Saline.\n• Medical IV Saline: Uses only Chemfuel/Neutroamine (best for rapid BloodLoss trauma resuscitation).\n• Nutri-Gel Polymer: Uses Food/VNPE slurry (+30% swell, 3x slower drain, hunger offset, +40% dairy).",
                icon = Utilities.Resources.FILL_STOMACH_ICON,
                action = () =>
                {
                    CycleSynthMode();
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
                }
            };
        }

        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder(base.GetInspectString());
            if (sb.Length > 0) sb.AppendLine();
            string blend = internalPolymerPurity >= 0.65f ? "Nutri-Gel Polymer" : (internalPolymerPurity <= 0.35f ? "Medical IV Saline" : "Hybrid Mix");
            sb.Append($"Tank: {internalGelStored:F1} / {MaxGelCapacity:F0} L ({blend}, {internalPolymerPurity * 100f:F0}% polymer) | Piped IFPs: {CountPipedPlatforms()}");
            sb.AppendLine();
            sb.Append($"Synth: {SynthModeLabel} — ");
            sb.Append(!Active ? "Offline (needs 850 W)"
                : pumpingNow ? "Infusing piped IFP bay(s)"
                : synthesizingNow ? "Synthesizing fluid batch"
                : internalGelStored >= MaxGelCapacity - 0.1f ? "Tank full (standby)"
                : "Needs Food/VNPE pipe feed or Chemfuel/Neutroamine");
            return sb.ToString();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref synthMode, "salineSynthMode", SalineSynthMode.Auto);
            Scribe_Values.Look(ref internalGelStored, "internalGelStored", 0f);
            Scribe_Values.Look(ref internalPolymerPurity, "internalPolymerPurity", 0f);
        }
    }

    /// <summary>
    /// Validates all 4 cells of the 2x2 Hydro-Gel Synthesizer against overlapping Food Pipes
    /// and highlights adjacent Food (amber), VNPE Paste (green), and Stabilizer IV (cyan) pipe links.
    /// </summary>
    public class PlaceWorker_SalineSynthesizer : PlaceWorker
    {
        public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot, Map map, Thing thingToIgnore = null, Thing thing = null)
        {
            if (map == null || !(checkingDef is ThingDef td))
                return true;
            foreach (IntVec3 c in GenAdj.OccupiedRect(loc, rot, td.Size))
            {
                if (!c.InBounds(map)) continue;
                List<Thing> list = c.GetThingList(map);
                for (int i = 0; i < list.Count; i++)
                {
                    Thing t = list[i];
                    if (t == thingToIgnore || t == thing) continue;
                    if (t.def?.defName == "RR_TD_FeedingTubeConduit" || t.def?.defName == "RR_TD_HiddenFoodPipe")
                        return "Cannot overlap existing Food Pipes — connect Food Pipes to the edges instead.";
                }
            }
            return true;
        }

        public override void DrawGhost(ThingDef def, IntVec3 center, Rot4 rot, Color ghostCol, Thing thing = null)
        {
            Map map = Find.CurrentMap;
            if (map == null) return;

            CellRect rect = GenAdj.OccupiedRect(center, rot, def.Size);
            List<IntVec3> foodAdj = new List<IntVec3>();
            List<IntVec3> stabAdj = new List<IntVec3>();

            foreach (IntVec3 c in rect.AdjacentCellsCardinal)
            {
                if (!c.InBounds(map)) continue;
                List<Thing> things = c.GetThingList(map);
                for (int i = 0; i < things.Count; i++)
                {
                    Thing t = things[i];
                    if (t.TryGetComp<FeedingTube.Comps.FoodTransmitter_ThingComp>() != null)
                        foodAdj.Add(c);
                    if (ComplexLogistics.FluxLogisticsUtility.GetPipeComp(t, ComplexLogistics.FluxLogisticsUtility.StabilizerNetDefName) != null)
                        stabAdj.Add(c);
                }
            }
            if (foodAdj.Count > 0) GenDraw.DrawFieldEdges(foodAdj, new Color(0.95f, 0.76f, 0.30f));
            if (stabAdj.Count > 0) GenDraw.DrawFieldEdges(stabAdj, new Color(0.34f, 0.84f, 0.96f));

            if (thing is Building_SalineInjector synth && synth.Spawned)
            {
                List<Building_FatteningPlatform> piped = synth.GetPipedPlatforms();
                for (int i = 0; i < piped.Count; i++)
                    GenDraw.DrawLineBetween(synth.TrueCenter(), piped[i].TrueCenter(), SimpleColor.Cyan);
            }
        }
    }

    // -------------------------------------------------------------------------
    // MODULE 2: Stabilizer & Drug Injector Manifold (Mood / Luciferium Stretch / Relaxant)
    // -------------------------------------------------------------------------
    public enum StabilizerInjectorMode : byte
    {
        MoodAndPainDampener,    // Yayo/Flake/Ambrosia: blissful mood + pain suppression
        LuciferiumStretch,      // Luciferium: massively raises burst ceiling (+2 tiers) & heals strain
        GastricRelaxant         // General/Gluttonium: lowers rupture strain & boosts elasticity
    }

    public class Building_StabilizerInjector : Building_FatteningRigModuleBase
    {
        public StabilizerInjectorMode Mode = StabilizerInjectorMode.MoodAndPainDampener;
        private CompRefuelable refuelComp;
        private bool activeThisTick;

        public CompRefuelable RefuelComp => refuelComp ?? (refuelComp = GetComp<CompRefuelable>());

        public float StabilizationPower
        {
            get
            {
                if (!IsWorking())
                    return 0f;
                switch (Mode)
                {
                    case StabilizerInjectorMode.LuciferiumStretch: return 1.0f;
                    case StabilizerInjectorMode.GastricRelaxant: return 0.75f;
                    default: return 0.50f;
                }
            }
        }

        public override bool IsWorking() => HasPower && (RefuelComp == null || RefuelComp.HasFuel) && activeThisTick;

        protected override void Tick()
        {
            base.Tick();
            if (!HasPower || (RefuelComp != null && !RefuelComp.HasFuel))
            {
                activeThisTick = false;
                return;
            }

            if (!this.IsHashIntervalTick(120))
                return;

            HediffDef stabDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_PlatformStabilized");
            activeThisTick = false;

            foreach (Building_FatteningPlatform platform in ActivePlatforms())
            {
                Pawn held = platform.HeldPawn;
                if (held == null || held.Dead)
                    continue;

                activeThisTick = true;
                RefuelComp?.ConsumeFuel(Mode == StabilizerInjectorMode.LuciferiumStretch ? 0.015f : 0.01f);

                if (stabDef != null)
                {
                    Hediff h = held.health.hediffSet.GetFirstHediffOfDef(stabDef);
                    float targetSev = Mode == StabilizerInjectorMode.LuciferiumStretch ? 0.9f
                        : (Mode == StabilizerInjectorMode.GastricRelaxant ? 0.55f : 0.25f);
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

                // Mood/recreation soothing so restrained pawns stay blissed out.
                if (Mode == StabilizerInjectorMode.MoodAndPainDampener && held.needs?.joy != null)
                {
                    held.needs.joy.CurLevel = Mathf.Min(1f, held.needs.joy.CurLevel + 0.04f);
                }
            }
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
                yield return g;

            yield return new Command_Action
            {
                defaultLabel = $"Infusion: {Mode}",
                defaultDesc = "Cycle stabilizer drug infusion mode:\n• MoodAndPainDampener: keeps restrained pawns happy and pain-free.\n• GastricRelaxant: cuts stomach rupture strain by ~50%.\n• LuciferiumStretch: cuts rupture strain by 65% and grants +2 BurstPoint tiers.",
                icon = Utilities.Resources.INCREASE_WEIGHT_OPINION_ICON,
                action = () =>
                {
                    Mode = (StabilizerInjectorMode)(((int)Mode + 1) % 3);
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
                }
            };
        }

        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder(base.GetInspectString());
            if (sb.Length > 0) sb.AppendLine();
            sb.Append($"Infusion mode: {Mode} | Strain reduction: {StabilizationPower * 65f:F0}%");
            return sb.ToString();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref Mode, "stabilizerMode", StabilizerInjectorMode.MoodAndPainDampener);
        }
    }

    // -------------------------------------------------------------------------
    // MODULE 3: Automated Milk Extractor (Lactation Expansion + Vanilla Biotech + WeirdMilk!)
    // -------------------------------------------------------------------------
    public class Building_MilkExtractor : Building_FatteningRigModuleBase
    {
        public float storedNormalMilk;
        public float storedWeirdMilk;
        public bool autoEject = true;

        private const float MaxTankUnits = 75f;
        private const int ExtractInterval = 180;
        private bool extractingNow;

        private static bool lactationReflectionInit;
        private static Type extLactationCompType;
        private static PropertyInfo extFullnessProp;
        private static PropertyInfo extCapacityProp;

        public override bool IsWorking() => HasPower && extractingNow;

        private static void EnsureLactationReflection()
        {
            if (lactationReflectionInit)
                return;
            lactationReflectionInit = true;
            extLactationCompType = GenTypes.GetTypeInAnyAssembly("EuterpeMilkyTitfuck.HediffComp_Lactation");
            if (extLactationCompType != null)
            {
                extFullnessProp = extLactationCompType.GetProperty("Fullness", BindingFlags.Public | BindingFlags.Instance)
                    ?? extLactationCompType.GetProperty("CurrentMilk", BindingFlags.Public | BindingFlags.Instance);
                extCapacityProp = extLactationCompType.GetProperty("Capacity", BindingFlags.Public | BindingFlags.Instance)
                    ?? extLactationCompType.GetProperty("MaxMilk", BindingFlags.Public | BindingFlags.Instance);
            }
        }

        protected override void Tick()
        {
            base.Tick();
            if (!HasPower)
            {
                extractingNow = false;
                return;
            }

            if (!this.IsHashIntervalTick(ExtractInterval))
                return;

            extractingNow = false;
            EnsureLactationReflection();

            foreach (Building_FatteningPlatform platform in ActivePlatforms())
            {
                if (storedNormalMilk + storedWeirdMilk >= MaxTankUnits)
                    break;

                Pawn held = platform.HeldPawn;
                if (held == null || held.Dead || held.health?.hediffSet == null)
                    continue;

                float harvested = TrySiphonMilkFrom(held);
                if (harvested <= 0.001f)
                    continue;

                extractingNow = true;
                // Spec §3.2 Dairy Return Line: route milk straight into connected RR_DairyPipeNet tanks if plumbed!
                PipeSystem.PipeNet dairyNet = ComplexLogistics.FluxLogisticsUtility.GetPipeComp(this, ComplexLogistics.FluxLogisticsUtility.DairyNetDefName)?.PipeNet
                    ?? platform.GetPipeComp(ComplexLogistics.FluxLogisticsUtility.DairyNetDefName)?.PipeNet;
                if (dairyNet != null && dairyNet.AvailableCapacity >= 0.5f)
                {
                    dairyNet.DistributeAmongStorage(harvested, out float pushed);
                    harvested = Mathf.Max(0f, harvested - pushed);
                }

                if (harvested > 0.001f)
                {
                    bool contaminated = IsContaminated(held);
                    if (contaminated)
                        storedWeirdMilk = Mathf.Min(MaxTankUnits - storedNormalMilk, storedWeirdMilk + harvested);
                    else
                        storedNormalMilk = Mathf.Min(MaxTankUnits - storedWeirdMilk, storedNormalMilk + harvested);
                }
            }

            if (autoEject && (storedNormalMilk >= 15f || storedWeirdMilk >= 15f))
                EjectMilk();
        }

        internal static bool IsContaminated(Pawn pawn)
        {
            Hediff exp = pawn.health.hediffSet.GetFirstHediffOfDef(Defs.HediffDefOf.RR_GluttoniumExposure);
            if (exp != null && exp.Severity >= 0.05f)
                return true;
            Hediff meld = pawn.health.hediffSet.GetFirstHediffOfDef(Defs.HediffDefOf.RR_MeldOvergrowth);
            return meld != null && meld.Severity >= 0.1f;
        }

        internal static float TrySiphonMilkFrom(Pawn pawn)
        {
            EnsureLactationReflection();
            float weightBonus = 1f;
            Hediff weight = pawn.WeightHediff();
            if (weight != null)
            {
                float mult = GlobalSettings.milkMultiplierForWeight.threshold;
                float maxMult = GlobalSettings.maxMilkMultiplier.threshold;
                weightBonus = Mathf.Clamp(1f + weight.Severity * 3f * mult, 1f, Mathf.Max(1f, maxMult));
            }
            // Hydro-Gel Distension synergy: +20% to +40% milk yield scaled by bloat & Nutri-Gel polymer purity!
            HediffDef salDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_SalineDistension");
            if (salDef != null && pawn.health?.hediffSet?.GetFirstHediffOfDef(salDef) is HediffWithComps sal)
            {
                float purity = sal.TryGetComp<HediffComp_SalineDistension>()?.polymerPurity ?? 0f;
                weightBonus *= 1.20f + 0.10f * sal.Severity + 0.10f * purity;
            }

            // 1. Vanilla Biotech Lactating hediff
            if (RimWorld.HediffDefOf.Lactating != null)
            {
                HediffWithComps lact = pawn.health.hediffSet.GetFirstHediffOfDef(RimWorld.HediffDefOf.Lactating) as HediffWithComps;
                if (lact != null)
                {
                    HediffComp_Chargeable charge = lact.TryGetComp<HediffComp_Chargeable>();
                    if (charge != null && charge.Charge >= 0.10f)
                    {
                        float take = Mathf.Min(0.35f, charge.Charge);
                        charge.GreedyConsume(take);
                        return take * 6f * weightBonus;
                    }

                    // 2. Lactation Expansion comp on the same hediff
                    if (extLactationCompType != null && extFullnessProp != null)
                    {
                        for (int i = 0; i < lact.comps.Count; i++)
                        {
                            if (extLactationCompType.IsInstanceOfType(lact.comps[i]))
                            {
                                float cur = Convert.ToSingle(extFullnessProp.GetValue(lact.comps[i]));
                                if (cur >= 0.10f)
                                {
                                    float take = Mathf.Min(0.45f, cur);
                                    extFullnessProp.SetValue(lact.comps[i], cur - take);
                                    return take * 6f * weightBonus;
                                }
                            }
                        }
                    }
                }
            }

            return 0f;
        }

        public void EjectMilk()
        {
            if (Map == null)
                return;

            int normalCount = Mathf.FloorToInt(storedNormalMilk);
            if (normalCount > 0)
            {
                ThingDef milkDef = DefDatabase<ThingDef>.GetNamedSilentFail("SEX_BreastMilk")
                    ?? DefDatabase<ThingDef>.GetNamedSilentFail("HumanMilk")
                    ?? DefDatabase<ThingDef>.GetNamedSilentFail("Milk");
                if (milkDef != null)
                {
                    storedNormalMilk -= normalCount;
                    SpawnStacks(milkDef, normalCount);
                }
            }

            int weirdCount = Mathf.FloorToInt(storedWeirdMilk);
            if (weirdCount > 0)
            {
                ThingDef weirdDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_WeirdMilk")
                    ?? DefDatabase<ThingDef>.GetNamedSilentFail("Milk");
                if (weirdDef != null)
                {
                    storedWeirdMilk -= weirdCount;
                    SpawnStacks(weirdDef, weirdCount);
                }
            }
        }

        private void SpawnStacks(ThingDef def, int count)
        {
            int stackLimit = Math.Max(1, def.stackLimit);
            while (count > 0)
            {
                Thing t = ThingMaker.MakeThing(def);
                t.stackCount = Math.Min(count, stackLimit);
                count -= t.stackCount;
                GenPlace.TryPlaceThing(t, Position, Map, ThingPlaceMode.Near);
            }
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
                yield return g;

            yield return new Command_Toggle
            {
                defaultLabel = "Auto-eject milk",
                defaultDesc = "Automatically drop milk stacks once 15+ units accumulate.",
                icon = TexCommand.ForbidOff,
                isActive = () => autoEject,
                toggleAction = () => autoEject = !autoEject
            };

            if (storedNormalMilk >= 1f || storedWeirdMilk >= 1f)
            {
                yield return new Command_Action
                {
                    defaultLabel = $"Eject milk ({Mathf.FloorToInt(storedNormalMilk + storedWeirdMilk)})",
                    defaultDesc = "Immediately eject stored milk and contaminated gluttonium milk.",
                    icon = Utilities.Resources.EMPTY_STOMACH_ICON,
                    action = EjectMilk
                };
            }
        }

        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder(base.GetInspectString());
            if (sb.Length > 0) sb.AppendLine();
            sb.Append($"Stored milk: {storedNormalMilk:F1} | Gluttonium milk: {storedWeirdMilk:F1} / {MaxTankUnits:F0}");
            return sb.ToString();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref storedNormalMilk, "storedNormalMilk", 0f);
            Scribe_Values.Look(ref storedWeirdMilk, "storedWeirdMilk", 0f);
            Scribe_Values.Look(ref autoEject, "autoEject", true);
        }
    }

    // -------------------------------------------------------------------------
    // MODULE 4 (Anomaly): Gorge Constrictor Bio-Feeding Rig
    // Siphons bio-slurry directly from a nearby held Gorge Constrictor (zero food cost!)
    // -------------------------------------------------------------------------
    public class Building_ConstrictorFeedingRig : Building_FatteningRigModuleBase
    {
        private bool siphoningNow;
        private const int PulseInterval = 75;
        private const float ConstrictorSearchRadius = 6.5f;

        public override bool IsWorking() => siphoningNow;

        public bool HasActiveConstrictor() => FindNearbyHeldConstrictor() != null;

        private Pawn FindNearbyHeldConstrictor()
        {
            if (!ModsConfig.AnomalyActive || Map == null)
                return null;

            foreach (Thing t in GenRadial.RadialDistinctThingsAround(Position, Map, ConstrictorSearchRadius, useCenter: false))
            {
                if (t is Building_HoldingPlatform hp && hp.Occupied && hp.HeldPawn != null)
                {
                    string defName = hp.HeldPawn.def.defName;
                    if (defName == "RR_GorgeConstrictor" || defName == "RR_GorgeConstrictorBrood" || defName == "RR_GorgeConstrictorTroika")
                        return hp.HeldPawn;
                }
            }
            return null;
        }

        protected override void Tick()
        {
            base.Tick();
            if (!this.IsHashIntervalTick(PulseInterval))
                return;

            Pawn constrictor = FindNearbyHeldConstrictor();
            if (constrictor == null || constrictor.Dead)
            {
                siphoningNow = false;
                return;
            }

            siphoningNow = false;
            float potency = constrictor.def.defName == "RR_GorgeConstrictorTroika" ? 1.8f
                : (constrictor.def.defName == "RR_GorgeConstrictor" ? 1.0f : 0.65f);

            foreach (Building_FatteningPlatform platform in ActivePlatforms())
            {
                float ifaceMult = platform.HasModule(IFPModuleId.AnomalousInterface) ? 1.75f : 1.0f;
                float consumed = platform.PumpNutrition(0.55f * potency * ifaceMult, 0.85f, fromConstrictorBioRig: true);
                if (consumed > 0.001f)
                {
                    siphoningNow = true;
                    // Also adds slight void saturation / gluttonium exposure from bio-slurry!
                    Pawn held = platform.HeldPawn;
                    if (held != null && !held.Dead && Rand.Chance(0.25f))
                    {
                        Hediff exp = Utilities.HediffUtility.GetHediffOfDefFrom(Defs.HediffDefOf.RR_GluttoniumExposure, held);
                        if (exp == null)
                        {
                            exp = HediffMaker.MakeHediff(Defs.HediffDefOf.RR_GluttoniumExposure, held);
                            exp.Severity = 0.015f;
                            held.health.AddHediff(exp);
                        }
                        else if (exp.Severity < 1.0f)
                        {
                            exp.Severity = Mathf.Min(1.0f, exp.Severity + 0.015f);
                        }
                    }
                }
            }
        }

        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder(base.GetInspectString());
            if (sb.Length > 0) sb.AppendLine();
            Pawn c = FindNearbyHeldConstrictor();
            sb.Append(c != null
                ? $"Siphoning bio-slurry from held {c.LabelShort} (zero food/power needed)."
                : $"No held Gorge Constrictor within {ConstrictorSearchRadius:F1} cells.");
            return sb.ToString();
        }
    }
}
