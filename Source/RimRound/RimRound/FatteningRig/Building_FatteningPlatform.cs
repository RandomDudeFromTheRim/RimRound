using RimRound.Comps;
using RimRound.Things;
using RimRound.FeedingTube;
using RimRound.Hediffs;
using RimRound.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace RimRound.FatteningRig
{
    public enum FatteningPlatformMode : byte
    {
        Paused,
        Safe,           // targets 90% HardLimit
        Stretch,        // targets 115% HardLimit (builds stretch with stabilizer safety)
        Overload,       // targets 140% HardLimit (extreme growth, real burst risk without stabilizers!)
        StressLimit     // Feeder-exclusive: 165% HardLimit, rapid incident telemetry + high fatal burst risk
    }

    /// <summary>
    /// Industrial 3x3 modular &amp; upgradeable restraint and fattening platform (IFP).
    /// Supports per-platform ARC-style upgrades (Mk I -> Mk II -> Mk III), real FoodNet density
    /// preservation, metabolic acceleration, parenteral saline bypass, live attachPoint-aware
    /// animated hoses &amp; telemetry displays, mechanical sound sustainers, psychological
    /// weight-opinion conditioning, and Anomaly-study-style IFP Experimental Research.
    /// </summary>
    [StaticConstructorOnStartup]
    public class Building_FatteningPlatform : Building, IThingHolderWithDrawnPawn, IThingHolder
    {
        public ThingOwner<Thing> innerContainer;
        public FatteningPlatformMode mode = FatteningPlatformMode.Safe;

        // Per-platform identity & persistent ARC-style upgrades
        public int unitSerial = 0;
        public HashSet<string> installedModules = new HashSet<string>();
        public string queuedModuleKey = null;

        // Smart Controller settings (unlocked by SmartController module)
        public bool useCustomTarget = false;
        public float customFullnessTarget = 1.05f; // 0.30..1.50 fraction of effective hard limit
        public bool autoEjectAtTargetMass = false;
        public float autoEjectTargetKg = 250f;
        public bool strainGuardThrottle = true;

        // Metabolic Control Console independent per-bay throttles & Mk III Flux Overdrive state
        public float slurryFlowThrottle = 1.0f;      // 0.25..2.0
        public float digestionBoostThrottle = 1.0f;  // 0.50..2.0
        public float stabilizerDripThrottle = 1.0f;  // 0.00..2.0
        public float fluxOverdriveThrottle = 0.0f;   // 0.00..2.0 (Spacer Mk III / Flux Conduit)
        public float fluxOverpressure = 0.0f;        // 0.00..1.00 (crossing 1.0 fires MeldBurstUtility.BeginBurst!)
        public int salinePressureLevel = 1;          // 0 = Off, 1 = Steady, 2 = Surge (Hydro-Saline Mass Injector)
        public DairyOutputRecipe dairyOutputRecipe = DairyOutputRecipe.AutoFromGenes;
        public bool reverseCaloriumExtractionMode = false;
        private float integratedDairyBuffer;
        private float chocolateBuffer;
        private float creamBuffer;
        public bool Extracting => reverseCaloriumExtractionMode && HasModule(IFPModuleId.CaloriumExtractionUnit);
        public bool Running => Occupied && Powered && mode != FatteningPlatformMode.Paused;
        public bool Feeding => Running && !Extracting;
        public bool TargetReached => Extracting ? CurrentOccupantMassKg <= Mathf.Max(autoEjectTargetKg, GlobalSettings.minWeight.threshold + 10f) + 0.001f
            : CurrentOccupantMassKg >= autoEjectTargetKg;
        private float caloriumExtractionBufferKg = 0f;
        private int lastPipedStabilizerTick = -9999;
        private float lastPipedStabilizerPower = 0f;
        private bool lastPipedStabilizerLuciferium = false;
        private int lastPipedStabilizerTier = 0;

        // Live session & telemetry tracking
        public int heldStartTick = -1;
        public float sessionStartWeightKg = 0f;
        public float sessionNutritionConsumed = 0f;
        public float lastIncomingDensity = 1.0f;
        public int lastPumpTick = -9999;
        public int lastBioHarvestTick = -9999;
        public int calibrationTicksRemaining = 0;
        public int blowoutCooldownTicks = 0;
        internal int stageUpJoltTicks = 0;
        private BodyTypeDef lastObservedBodyType;
        private int exemptionsSyncedPawnId = -1;
        private float sessionLastMilestoneKg = 0f;
        private float cachedPadScale = 1f;

        private CompAffectedByFacilities facilitiesComp;
        private CompPowerTrader powerComp;
        private CompBreakdownable breakdownComp;
        private Sustainer activePumpSustainer;

        // Dynamic chassis & animation materials
        private static readonly Material MatMk1 = MaterialPool.MatFrom("Things/Building/FatteningRig/RR_FatteningPlatform", ShaderDatabase.Cutout);
        private static readonly Material MatMk2 = MaterialPool.MatFrom("Things/Building/FatteningRig/RR_FatteningPlatform_Mk2", ShaderDatabase.Cutout);
        private static readonly Material MatMk3 = MaterialPool.MatFrom("Things/Building/FatteningRig/RR_FatteningPlatform_Mk3", ShaderDatabase.Cutout);

        private static readonly Material StrapMat = MaterialPool.MatFrom("Things/Building/Production/FeedingTubePipeMat", ShaderDatabase.Cutout, new Color(0.28f, 0.30f, 0.34f));
        private static readonly Material HoseIdleMat = MaterialPool.MatFrom("Things/Building/Production/FeedingTubePipeMat", ShaderDatabase.Cutout, new Color(0.55f, 0.48f, 0.36f));
        private static readonly Material HosePulseMat = MaterialPool.MatFrom("Things/Building/Production/FeedingTubePipeThickMat", ShaderDatabase.Cutout, new Color(0.92f, 0.72f, 0.34f));
        private static readonly Material HoseSalineMat = MaterialPool.MatFrom("Things/Building/Production/FeedingTubePipeThickMat", ShaderDatabase.Cutout, new Color(0.45f, 0.88f, 0.92f));
        private static readonly Material PistonMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.68f, 0.72f, 0.76f, 0.95f));

        private static readonly Material BarBgMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.10f, 0.10f, 0.12f, 0.88f));
        private static readonly Material BarFillSafeMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.32f, 0.78f, 0.44f, 0.92f));
        private static readonly Material BarFillStrainMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.92f, 0.42f, 0.20f, 0.95f));
        private static readonly Material LedGreenMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.28f, 0.92f, 0.55f, 0.95f));
        private static readonly Material LedCyanMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.34f, 0.92f, 0.95f, 0.95f));
        private static readonly Material LedAmberMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.95f, 0.74f, 0.22f, 0.95f));
        private static readonly Material LedRedMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.96f, 0.25f, 0.22f, 0.95f));

        public Building_FatteningPlatform()
        {
            innerContainer = new ThingOwner<Thing>(this, LookMode.Deep, removeContentsIfDestroyed: false);
        }

        public Pawn HeldPawn => innerContainer?.InnerListForReading.FirstOrDefault(t => t is Pawn) as Pawn;
        public bool Occupied => HeldPawn != null;

        public static IEnumerable<Pawn> EnumerateHeldPawnsOnMap(Map map)
        {
            if (map == null)
                yield break;
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail("RR_FatteningPlatform");
            if (def == null)
                yield break;
            List<Thing> list = map.listerThings.ThingsOfDef(def);
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is Building_FatteningPlatform plat && !plat.Destroyed && plat.HeldPawn is Pawn held && !held.Dead && !held.Destroyed)
                    yield return held;
            }
        }

        public CompAffectedByFacilities FacilitiesComp => facilitiesComp ?? (facilitiesComp = GetComp<CompAffectedByFacilities>());
        public new CompPowerTrader PowerComp => powerComp ?? (powerComp = GetComp<CompPowerTrader>());
        public CompBreakdownable BreakdownComp => breakdownComp ?? (breakdownComp = GetComp<CompBreakdownable>());
        public bool Powered => (PowerComp == null || PowerComp.PowerOn) && (BreakdownComp == null || !BreakdownComp.BrokenDown);
        public bool IsPumpingRecently => Feeding && Find.TickManager != null && (Find.TickManager.TicksGame - lastPumpTick) <= 100;
        public bool BioHarvestFlow => Running && HasModule(IFPModuleId.BioHarvestingArm) && Find.TickManager != null && (Find.TickManager.TicksGame - lastBioHarvestTick) <= 360;
        public bool IsCalibrated => calibrationTicksRemaining > 0;

        public string UnitDisplayName => $"IFP — Unit {(unitSerial > 0 ? unitSerial : 1):D3}";

        public IFPChassisTier ChassisTier
        {
            get
            {
                if (HasModule(IFPModuleId.SpacerChassisRetrofit))
                    return IFPChassisTier.Mk3;
                if (HasModule(IFPModuleId.AdaptiveHydraulicFrame) || installedModules.Count >= 2)
                    return IFPChassisTier.Mk2;
                return IFPChassisTier.Mk1;
            }
        }

        public string TierLabel => ChassisTier == IFPChassisTier.Mk3 ? "Spacer Mk III"
            : (ChassisTier == IFPChassisTier.Mk2 ? "Industrial Mk II" : "Industrial Mk I");

        // IThingHolderWithDrawnPawn
        public float HeldPawnDrawPos_Y => DrawPos.y + 0.04f;
        public float HeldPawnBodyAngle => 0f;
        public PawnPosture HeldPawnPosture => PawnPosture.LayingOnGroundFaceUp;

        public ThingOwner GetDirectlyHeldThings() => innerContainer;
        public void GetChildHolders(List<IThingHolder> outChildren) =>
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, GetDirectlyHeldThings());

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            if (unitSerial <= 0)
                unitSerial = GameComponent_IFPResearch.Instance?.AllocateUnitSerial() ?? 1;
        }

        // ---------------------------------------------------------------------
        // ARC-Style Per-Platform Upgrade API
        // ---------------------------------------------------------------------
        public bool HasModule(IFPModuleId id)
        {
            IFPModuleSpec spec = IFPUpgradeCatalog.Get(id);
            return spec != null && installedModules != null && installedModules.Contains(spec.Key);
        }

        public IFPModuleSpec QueuedModuleSpec => IFPUpgradeCatalog.GetByKey(queuedModuleKey);

        public bool CanQueueModule(IFPModuleId id, out string reason)
        {
            reason = null;
            IFPModuleSpec spec = IFPUpgradeCatalog.Get(id);
            if (spec == null)
            {
                reason = "Unknown module.";
                return false;
            }
            if (HasModule(id))
            {
                reason = "Already installed.";
                return false;
            }
            if (!spec.IsResearchUnlocked())
            {
                ResearchProjectDef rp = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(spec.RequiredResearchDefName);
                string techLabel = rp != null ? rp.LabelCap.ToString() : GameComponent_IFPResearch.GetTechLabel(spec.RequiredResearchDefName);
                reason = $"Requires research: {techLabel}";
                return false;
            }
            if (spec.PrerequisiteModule.HasValue && !HasModule(spec.PrerequisiteModule.Value))
            {
                IFPModuleSpec pre = IFPUpgradeCatalog.Get(spec.PrerequisiteModule.Value);
                reason = $"Install {pre?.Label ?? spec.PrerequisiteModule.Value.ToString()} first.";
                return false;
            }
            if (spec.RequiresFeederOrResearch && !FeederIdeologyUtility.CanAuthorizeFeederProtocol(Map, out string feederReason))
            {
                reason = feederReason;
                return false;
            }
            return true;
        }

        public bool QueueModuleInstall(IFPModuleId id)
        {
            if (!CanQueueModule(id, out _))
                return false;
            IFPModuleSpec spec = IFPUpgradeCatalog.Get(id);
            queuedModuleKey = spec.Key;
            SoundDefOf.Tick_High.PlayOneShotOnCamera(null);
            return true;
        }

        public void CancelQueuedModule()
        {
            queuedModuleKey = null;
            SoundDefOf.Tick_Low.PlayOneShotOnCamera(null);
        }

        public void CompleteModuleInstall(IFPModuleId id, Pawn installer = null)
        {
            IFPModuleSpec spec = IFPUpgradeCatalog.Get(id);
            if (spec == null)
                return;
            if (installedModules == null)
                installedModules = new HashSet<string>();
            installedModules.Add(spec.Key);
            if (queuedModuleKey == spec.Key)
                queuedModuleKey = null;

            cachedPadScale = CurrentPadScale;
            if (Map != null)
            {
                FleckMaker.ThrowLightningGlow(DrawPos, Map, 1.4f);
                SoundDefOf.Building_Complete.PlayOneShot(SoundInfo.InMap(new TargetInfo(Position, Map)));
            }
            Messages.Message($"{UnitDisplayName}: installed {spec.Label} ({TierLabel}).", new LookTargets(this), MessageTypeDefOf.PositiveEvent);

            float installData = installer != null && FeederIdeologyUtility.IsMetabolicTechnician(installer) ? 8f : 4f;
            GameComponent_IFPResearch.Instance?.AddData(installData, $"Installed {spec.Label} on {UnitDisplayName}", notify: false);
        }

        // ---------------------------------------------------------------------
        // Live Metabolic & Platform Multipliers
        // ---------------------------------------------------------------------
        public float GetDigestionRateMultiplier()
        {
            if (!Feeding)
                return 1f;
            float mult = 1.25f; // Baseline IFP warming & rhythmic stimulation beats bare autofeeders.
            if (mode == FatteningPlatformMode.Stretch) mult += 0.30f;
            else if (mode == FatteningPlatformMode.Overload) mult += 0.60f;
            else if (mode == FatteningPlatformMode.StressLimit) mult += 0.75f;
            if (HasModule(IFPModuleId.MetabolicAccelerator)) mult += 1.00f;
            if (HasModule(IFPModuleId.ParenteralSalineBypass)) mult += 1.25f;
            if (HasModule(IFPModuleId.SpacerChassisRetrofit)) mult *= 1.25f;
            if (IsCalibrated) mult *= 1.20f;
            mult *= Mathf.Clamp(digestionBoostThrottle, 0.5f, 2.0f);
            return mult;
        }

        public float GetElasticityMultiplier()
        {
            if (!Feeding)
                return 1f;
            float mult = 1.35f;
            if (HasModule(IFPModuleId.MetabolicAccelerator)) mult += 0.75f;
            if (HasModule(IFPModuleId.ParenteralSalineBypass)) mult += 0.90f;
            if (HasModule(IFPModuleId.AdaptiveHydraulicFrame)) mult += 0.35f;
            if (ActivePipedStabilizerTier >= 2) mult += 0.35f;
            return mult;
        }

        public float GetConversionEfficiencyMultiplier()
        {
            if (!Powered)
                return 1f;
            float mult = 1.20f;
            // Clear risk / reward scaling: Stretch rewards +40%, Overload rewards +95%, StressLimit +115%!
            if (mode == FatteningPlatformMode.Stretch) mult += 0.40f;
            else if (mode == FatteningPlatformMode.Overload) mult += 0.95f;
            else if (mode == FatteningPlatformMode.StressLimit) mult += 1.15f;
            if (HasModule(IFPModuleId.ParenteralSalineBypass)) mult += 0.35f;
            if (HasModule(IFPModuleId.SpacerChassisRetrofit)) mult += 0.25f;
            if (IsCalibrated) mult += 0.15f;
            return mult;
        }

        public Building_SalineInjector FindLinkedSalineInjector()
        {
            // Discover piped 2x2 Hydro-Gel Synthesizers sharing our Stabilizer & Gel IV Pipe Network!
            PipeSystem.CompResource stab = GetPipeComp(ComplexLogistics.FluxLogisticsUtility.StabilizerNetDefName);
            if (stab?.PipeNet?.connectors != null)
            {
                foreach (PipeSystem.CompResource conn in stab.PipeNet.connectors)
                {
                    if (conn?.parent is Building_SalineInjector inj && !inj.Destroyed)
                        return inj;
                }
            }
            return null;
        }

        public float GetSalineBloatPercent()
        {
            Pawn held = HeldPawn;
            if (held == null || held.Dead)
                return 0f;
            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail("RR_SalineDistension");
            if (def == null)
                return 0f;
            Hediff h = held.health?.hediffSet?.GetFirstHediffOfDef(def);
            return h != null ? Mathf.Clamp01(h.Severity) : 0f;
        }

        public float GetSlurryUsageMultiplier()
        {
            // Nutrient recovery inside SalineBypass cuts raw slurry consumed by 25%.
            float mult = 1f;
            if (HasModule(IFPModuleId.ParenteralSalineBypass)) mult *= 0.75f;
            if (HasModule(IFPModuleId.SpacerChassisRetrofit)) mult *= 0.90f;
            return mult;
        }

        public float GetExperimentalDataMultiplier()
        {
            float mult = 1f;
            if (HasModule(IFPModuleId.IntegratedBioscanner)) mult += 0.35f;
            if (HasModule(IFPModuleId.SpacerChassisRetrofit)) mult += 0.25f;
            if (HasModule(IFPModuleId.AnomalousInterface)) mult += 0.20f;
            return mult;
        }

        public float GetStrainFactor()
        {
            if (fluxOverdriveThrottle > 0.05f || mode == FatteningPlatformMode.Overload || mode == FatteningPlatformMode.StressLimit)
                return 2.4f;
            if (mode == FatteningPlatformMode.Stretch)
                return 1.6f;
            return 1.0f;
        }

        public bool HasActiveConsoleOperator(out Pawn op, out Building_MetabolicConsole console)
        {
            console = Building_MetabolicConsole.FindBestOnlineConsole(Map);
            op = console?.ActiveOperator;
            return op != null;
        }

        public float GetHardwareMultiplier()
        {
            // Combine linked Telemetry Server Racks on this platform AND the colony's best online Metabolic Console (capped at 2!)
            int rack = 0;
            if (FacilitiesComp != null)
            {
                List<Thing> linked = FacilitiesComp.LinkedFacilitiesListForReading;
                for (int i = 0; i < linked.Count; i++)
                {
                    Thing t = linked[i];
                    if (t == null || t.Destroyed || t.def.defName != "RR_TelemetryServerRack") continue;
                    CompPowerTrader pt = t.TryGetComp<CompPowerTrader>();
                    if (pt != null && !pt.PowerOn) continue;
                    rack++;
                }
            }
            Building_MetabolicConsole con = Building_MetabolicConsole.FindBestOnlineConsole(Map);
            if (con != null)
                rack = Mathf.Max(rack, con.GetLinkedServerRackCount());
            rack = Mathf.Min(2, rack);
            return 1f + rack * 0.75f;
        }

        public float GetOperatorFactor()
        {
            Building_MetabolicConsole con = Building_MetabolicConsole.FindBestOnlineConsole(Map);
            return con != null ? con.GetOperatorFactor() : 0.85f;
        }

        public float GetUnmannedDriftPenalty()
        {
            // Spec §3.3 Active Manning Rule: Safe runs unattended (1x);
            // Stretch, Overload, StressLimit, and Flux Overdrive drift/strain 2x faster without a seated console operator!
            bool highRisk = mode >= FatteningPlatformMode.Stretch || fluxOverdriveThrottle > 0.05f;
            if (!highRisk)
                return 1f;
            return HasActiveConsoleOperator(out _, out _) ? 1f : 2.0f;
        }

        public PipeSystem.CompResource GetPipeComp(string netDefName)
        {
            if (AllComps == null)
                return null;
            for (int i = 0; i < AllComps.Count; i++)
            {
                if (AllComps[i] is PipeSystem.CompResource cr && cr.Props?.pipeNet?.defName == netDefName)
                    return cr;
            }
            return null;
        }

        public bool HasFluxPipeConnection()
        {
            PipeSystem.CompResource std = GetPipeComp("RR_GluttoniumFluxNet");
            if (std?.PipeNet != null && std.PipeNet.connectors.Count > 1)
                return true;
            PipeSystem.CompResource vd = GetPipeComp("RR_VoidFluxNet");
            return vd?.PipeNet != null && vd.PipeNet.connectors.Count > 1;
        }

        public int ActivePipedStabilizerTier =>
            (Find.TickManager != null && (Find.TickManager.TicksGame - lastPipedStabilizerTick) <= 260) ? lastPipedStabilizerTier : 0;

        public void ReceivePipedStabilizer(float power, bool isLuciferium, int tier = 1)
        {
            lastPipedStabilizerTick = Find.TickManager?.TicksGame ?? 0;
            lastPipedStabilizerPower = power;
            lastPipedStabilizerLuciferium = isLuciferium;
            lastPipedStabilizerTier = tier;
        }

        public void ExecuteScram(bool releaseOccupant, bool ventedOutdoors)
        {
            mode = FatteningPlatformMode.Paused;
            fluxOverdriveThrottle = 0f;
            fluxOverpressure = 0f;

            Pawn held = HeldPawn;
            if (held != null && !held.Dead && held.health?.hediffSet != null)
            {
                HediffDef gasDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_GasPressure");
                if (gasDef != null)
                {
                    Hediff gas = held.health.hediffSet.GetFirstHediffOfDef(gasDef);
                    if (gas != null)
                        held.health.RemoveHediff(gas);
                }
                if (!ventedOutdoors && Map != null)
                {
                    Map.GetComponent<MapComp_RRGasGrid>()?.AddGas(Position, RRGasType.fatteningGas, 45, canOverflow: true);
                }
            }

            if (releaseOccupant && Occupied)
                EjectContents();
        }

        public float GetPumpFlowMultiplier()
        {
            float mult = 1f;
            if (HasModule(IFPModuleId.PrecisionSlurryRegulator)) mult += 0.40f;
            if (HasModule(IFPModuleId.SpacerChassisRetrofit)) mult += 0.25f;
            mult *= Mathf.Clamp(slurryFlowThrottle, 0.25f, 2.0f);
            return mult;
        }

        public float GetMinimumPreservedDensity()
        {
            // Without Precision Slurry Regulator: partial dilution (min 0.65 L/nut).
            // With Precision Slurry Regulator: full distilled FoodNet density preserved down to 0.05!
            return HasModule(IFPModuleId.PrecisionSlurryRegulator) ? 0.05f : 0.65f;
        }

        public float GetComfortLevel()
        {
            float baseComfort = 0.58f;
            if (HasModule(IFPModuleId.AdaptiveHydraulicFrame)) baseComfort += 0.22f;
            if (HasModule(IFPModuleId.PharmaInfusionBus)) baseComfort += 0.15f;
            if (HasModule(IFPModuleId.SpacerChassisRetrofit)) baseComfort += 0.12f;
            baseComfort += GetActiveStabilizationFactor() * 0.18f;
            if (Occupied)
            {
                float strain = GetStructuralStrainPercent();
                baseComfort -= strain * 0.35f;
            }
            return Mathf.Clamp01(baseComfort);
        }

        public float GetStructuralStrainPercent()
        {
            Pawn held = HeldPawn;
            if (held == null) return 0f;
            Hediff over = held.health?.hediffSet?.GetFirstHediffOfDef(DefDatabase<HediffDef>.GetNamedSilentFail("RR_Overfilled"));
            if (over != null)
                return Mathf.Clamp01(over.Severity);
            var fnd = held.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (fnd == null || fnd.HardLimit <= 0.01f)
                return 0f;
            return Mathf.Clamp01((fnd.CurrentFullness - fnd.HardLimit) / (fnd.HardLimit * 0.5f));
        }

        public float GetFullnessPercentOfHardLimit()
        {
            Pawn held = HeldPawn;
            var fnd = held?.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (fnd == null || fnd.HardLimit <= 0.01f)
                return 0f;
            return Mathf.Clamp(fnd.CurrentFullness / fnd.HardLimit, 0f, 1.8f);
        }

        public float GetNutrientSupplyPercent()
        {
            float stored = 0f;
            float cap = 0f;
            bool hasConstrictor = false;

            // 1. Direct FoodNet pipe connection (Vat -> Food Pipe -> Slurry Pump -> Food Pipe -> IFP!)
            if (FoodNetworkAccess.TryGetTelemetry(this, out float directStored, out float directCap, out _))
            {
                stored += directStored;
                cap += directCap;
            }

            // 2. Linked facilities (legacy proximity Slurry Pump or Anomaly Constrictor Bio-Rig)
            if (FacilitiesComp != null)
            {
                List<Thing> linked = FacilitiesComp.LinkedFacilitiesListForReading;
                for (int i = 0; i < linked.Count; i++)
                {
                    if (linked[i] is Building_IndustrialSlurryPump pump)
                    {
                        if (!FoodNetworkAccess.SharesNetwork(this, pump)
                            && FoodNetworkAccess.TryGetTelemetry(pump, out float netStored, out float netCap, out _))
                        {
                            stored += netStored;
                            cap += netCap;
                        }
                    }
                    else if (linked[i] is Building_ConstrictorFeedingRig rig && rig.HasActiveConstrictor())
                    {
                        hasConstrictor = true;
                    }
                }
            }
            if (cap <= 0.01f)
                return hasConstrictor ? 1f : 0f;
            return Mathf.Clamp01(stored / cap);
        }

        public float CurrentOccupantMassKg
        {
            get
            {
                Pawn held = HeldPawn;
                Hediff weight = held?.WeightHediff();
                return weight != null ? Utilities.HediffUtility.SeverityToKilosWithBaseWeight(weight.Severity) : 0f;
            }
        }

        internal readonly List<float> MassHistory = new List<float>(25);
        internal float SessionDelta => Occupied ? CurrentOccupantMassKg - sessionStartWeightKg : 0f;
        private int lastFluxTick = -9999;
        private int lastExtractionTick = -9999;
        private int lastDairyTick = -9999;
        internal bool FluxFlow => Feeding && Find.TickManager.TicksGame - lastFluxTick < 90;
        internal bool ExtractionFlow => Running && Extracting && Find.TickManager.TicksGame - lastExtractionTick < 100;
        internal bool DairyFlow => Running && Find.TickManager.TicksGame - lastDairyTick < 190;

        internal string OperatingState
        {
            get
            {
                if (!Powered) return "Offline";
                if (!Occupied) return "Standby";
                if (!Running) return "Paused";
                if (Extracting)
                {
                    float floor = autoEjectAtTargetMass && HasModule(IFPModuleId.SmartController) ? autoEjectTargetKg : 75f;
                    if (CurrentOccupantMassKg <= Mathf.Max(floor, GlobalSettings.minWeight.threshold + 10f) + 0.001f)
                        return "At weight floor";
                    return ExtractionFlow ? "Extracting" : "Extraction idle";
                }
                if (FluxFlow) return "Overdrive";
                if (HasModule(IFPModuleId.SmartController) && strainGuardThrottle
                    && mode != FatteningPlatformMode.StressLimit && GetStructuralStrainPercent() >= 0.68f)
                    return "Strain guard";
                if (IsPumpingRecently) return "Feeding";
                var stats = HeldPawn?.TryGetComp<FullnessAndDietStats_ThingComp>();
                if (stats == null || stats.Disabled) return "Cannot feed";
                if (stats.CurrentFullness > stats.HardLimit && mode == FatteningPlatformMode.Safe)
                    return "Decompressing";
                if (PumpNutritionRoom(GetMinimumPreservedDensity()) <= 0f) return "At capacity";
                return GetNutrientSupplyPercent() <= 0f ? "No supply" : "Awaiting pump";
            }
        }

        internal string MassForecast
        {
            get
            {
                if (!Running || MassHistory.Count < 2) return OperatingState;
                float rate = (MassHistory[MassHistory.Count - 1] - MassHistory[0]) * 10f / (MassHistory.Count - 1);
                float factor = GlobalSettings.usePoundsWherePossible ? 2.20462f : 1f;
                string unit = GlobalSettings.usePoundsWherePossible ? "lb" : "kg";
                string result = $"{rate * factor:+0.0;-0.0;0.0} {unit}/h";
                if (!autoEjectAtTargetMass || !HasModule(IFPModuleId.SmartController)) return result;
                float remaining = autoEjectTargetKg - CurrentOccupantMassKg;
                return result + (TargetReached ? "   Target reached" :
                    remaining * rate > 0f ? $"   ETA {remaining / rate:F1} h" : "   No progress");
            }
        }

        public float SessionGainKg => Occupied ? Mathf.Max(0f, CurrentOccupantMassKg - sessionStartWeightKg) : 0f;

        public float SessionGainKgPerHour
        {
            get
            {
                if (!Occupied || heldStartTick < 0 || Find.TickManager == null)
                    return 0f;
                float hours = Mathf.Max(0.08f, (Find.TickManager.TicksGame - heldStartTick) / 2500f);
                return SessionGainKg / hours;
            }
        }

        public float TargetHardLimitFraction
        {
            get
            {
                if (mode == FatteningPlatformMode.Paused)
                    return 0f;

                if (HasModule(IFPModuleId.SmartController) && useCustomTarget)
                {
                    // Safe mode ALWAYS enforces a hard safety ceiling (<= 95% raw HardLimit) even with custom target.
                    float maxFrac = mode == FatteningPlatformMode.Safe ? 0.95f : 1.50f;
                    return Mathf.Clamp(customFullnessTarget, 0.30f, maxFrac);
                }

                switch (mode)
                {
                    case FatteningPlatformMode.Safe: return 0.92f;
                    case FatteningPlatformMode.Stretch: return 0.98f;
                    case FatteningPlatformMode.Overload: return 1.30f;
                    case FatteningPlatformMode.StressLimit: return 1.60f;
                    default: return 0f;
                }
            }
        }

        /// <summary>
        /// Computes the true fullness target in liters against raw fnd.HardLimit:
        ///  - Safe (0.92x): zero strain, zero rupture risk.
        ///  - Stretch (0.98x base, up to 1.04x stabilized): controlled stretch sweet spot (+40% weight conversion, NEVER bursts!).
        ///  - Overload (1.30x–1.44x): true high-risk / high-reward (+95% weight conversion, 2.4x Data, requires stabilizers!).
        /// </summary>
        public float ComputeTargetFullness(FullnessAndDietStats_ThingComp fnd)
        {
            if (fnd == null || mode == FatteningPlatformMode.Paused)
                return 0f;

            float baseTarget = fnd.HardLimit * TargetHardLimitFraction;
            if (mode == FatteningPlatformMode.Safe)
                return Mathf.Min(baseTarget, fnd.HardLimit * 0.94f);

            if (HasModule(IFPModuleId.SmartController) && useCustomTarget)
                return baseTarget;

            float stab = GetActiveStabilizationFactor();
            float frameBonus = HasModule(IFPModuleId.AdaptiveHydraulicFrame) ? 0.06f : 0f;
            if (mode == FatteningPlatformMode.Stretch)
                return fnd.HardLimit * (0.98f + stab * 0.06f);
            if (mode == FatteningPlatformMode.Overload)
                return fnd.HardLimit * (1.30f + stab * 0.08f + frameBonus);
            return baseTarget;
        }

        public float CurrentPadScale
        {
            get
            {
                Pawn p = HeldPawn;
                if (p == null)
                    return 1f;

                ComputePawnVisualBounds(p, out float bodyHalfW, out float bodyTopZ, out float bodyBotZ, out _);
                // Snug industrial containment: the 3x3 frame (1.28 inner rail radius, 1.55 outer steel rim)
                // stays compact for Normal–Obese pawns and expands JUST BARELY enough to cradle massive
                // Titanic / Gelatinous / Mega-Expie bodies tightly against the hydraulic corner rams!
                float neededHalfW = bodyHalfW + 0.14f;
                float neededHalfH = Mathf.Max(Mathf.Abs(bodyTopZ), Mathf.Abs(bodyBotZ)) + 0.16f;
                float requiredScale = Mathf.Max(neededHalfW, neededHalfH) / 1.28f;

                float maxScale = HasModule(IFPModuleId.SpacerChassisRetrofit) ? 5.2f
                    : (HasModule(IFPModuleId.AdaptiveHydraulicFrame) ? 4.2f : 2.6f);

                return Mathf.Clamp(requiredScale, 1.0f, maxScale);
            }
        }

        private void ComputePawnVisualBounds(Pawn p, out float bodyHalfW, out float bodyTopZ, out float bodyBotZ, out Vector3 mouthOffset)
        {
            bodyHalfW = 0.45f;
            bodyTopZ = 0.65f;
            bodyBotZ = -0.55f;
            mouthOffset = new Vector3(0f, 0f, 0.28f);
            if (p == null)
                return;

            // 1. Determine real world-space body canvas width from RimRound BodyTypeInfo + HAR customDrawSize.
            float meshSize = 1f;
            BodyTypeInfo? bti = RacialBodyTypeInfoUtility.GetRacialBodyTypeInfo(p);
            if (bti.HasValue && bti.Value.meshSize > 0.1f)
                meshSize = bti.Value.meshSize;

            AlienRace.AlienPartGenerator.AlienComp alienComp = p.TryGetComp<AlienRace.AlienPartGenerator.AlienComp>();
            if (alienComp != null)
            {
                float customMax = Mathf.Max(alienComp.customDrawSize.x, alienComp.customDrawSize.y);
                if (customMax > meshSize)
                    meshSize = customMax;
            }

            // RimWorld's MeshPool.humanlikeBodySet base quad is 1.5 world units at drawSize 1.0.
            float canvasWorld = Mathf.Max(1.5f, 1.5f * meshSize);

            // 2. Measure the EXACT opaque pixel bounds of the pawn's actual south body texture (works for
            //    vanilla RimRound bodies AND custom HAR/Expie/Ratkin sprites!).
            if (IFPBodyBoundsCache.TryGet(p, out IFPBodyBoundsCache.Bounds b))
            {
                bodyHalfW = Mathf.Max(0.40f, 0.5f * (b.rightFrac - b.leftFrac) * canvasWorld);
                bodyTopZ = b.topFrac * canvasWorld;
                bodyBotZ = b.bottomFrac * canvasWorld;
            }
            else
            {
                var fit = Rendering.ConstrictorBodyFit.For(p.story?.bodyType?.defName);
                bodyHalfW = Mathf.Max(0.42f, 0.5f * fit.width * canvasWorld);
                bodyTopZ = Mathf.Max(0.55f, (fit.z + 0.36f) * canvasWorld);
                bodyBotZ = Mathf.Min(-0.45f, (fit.z - 0.38f) * canvasWorld);
            }

            // 3. Find the pawn's REAL head & mouth position using RimRound-patched BaseHeadOffsetAt(Rot4.South),
            //    identical to RimRound's Constrictor proboscis targeting!
            Vector3 headOffset = new Vector3(0f, 0f, 0.34f);
            if (p.Drawer?.renderer != null)
            {
                try
                {
                    headOffset = p.Drawer.renderer.BaseHeadOffsetAt(Rot4.South);
                }
                catch { }
            }
            mouthOffset = headOffset + new Vector3(0f, 0f, -0.12f);

            // Ensure top bound also clears the head / ears (e.g. Expie ears above the torso silhouette).
            bodyTopZ = Mathf.Max(bodyTopZ, headOffset.z + 0.45f);
        }

        public bool TryAcceptPawn(Pawn pawn)
        {
            if (pawn == null || Occupied || pawn.Dead || !pawn.RaceProps.Humanlike)
                return false;

            if (!TryHoldPawn(innerContainer, pawn))
                return false;

            heldStartTick = Find.TickManager?.TicksGame ?? 0;
            sessionStartWeightKg = CurrentOccupantMassKg;
            MassHistory.Clear();
            lastPumpTick = lastFluxTick = lastExtractionTick = lastDairyTick = -9999;
            sessionLastMilestoneKg = sessionStartWeightKg;
            sessionNutritionConsumed = 0f;
            lastObservedBodyType = pawn.story?.bodyType;
            exemptionsSyncedPawnId = -1;
            IFPBodyBoundsCache.Update(pawn);
            cachedPadScale = CurrentPadScale;

            var fnd = pawn.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (fnd != null)
                fnd.IsConnectedToFeedingMachine = true;

            NotifyLinkedModulesChanged();
            SoundDefOf.Tick_High.PlayOneShotOnCamera(null);
            return true;
        }

        internal static bool TryHoldPawn(ThingOwner container, Pawn pawn)
        {
            if (!container.CanAcceptAnyOf(pawn, false))
                return false;

            Map originMap = pawn.Spawned ? pawn.Map : null;
            IntVec3 originCell = pawn.Position;
            Rot4 originRotation = pawn.Rotation;
            bool accepted = false;
            try
            {
                if (originMap != null)
                    pawn.DeSpawn(DestroyMode.Vanish);

                accepted = container.TryAddOrTransfer(pawn, false);
            }
            finally
            {
                if (!accepted && originMap != null && !pawn.Spawned && !pawn.Destroyed && pawn.holdingOwner == null)
                    GenSpawn.Spawn(pawn, originCell, originMap, originRotation, WipeMode.VanishOrMoveAside);
            }
            return accepted;
        }

        public void EjectContents()
        {
            if (innerContainer == null || innerContainer.Count == 0)
                return;

            Pawn released = HeldPawn;
            float gained = SessionGainKg;
            Map map = MapHeld;
            IntVec3 dropCell = PositionHeld;

            if (released != null && gained >= 5f)
                GameComponent_IFPResearch.Instance?.RecordCompletedSession(released, gained, GetExperimentalDataMultiplier());

            if (map != null)
            {
                innerContainer.TryDropAll(dropCell, map, ThingPlaceMode.Near);
            }
            else
            {
                innerContainer.Clear();
            }

            if (released != null && !released.Dead)
            {
                var fnd = released.TryGetComp<FullnessAndDietStats_ThingComp>();
                if (fnd != null)
                    fnd.IsConnectedToFeedingMachine = false;

                Hediff stab = released.health?.hediffSet?.GetFirstHediffOfDef(DefDatabase<HediffDef>.GetNamedSilentFail("RR_PlatformStabilized"));
                if (stab != null)
                    released.health.RemoveHediff(stab);

                if (released.TryGetComp<PawnBodyType_ThingComp>() is PawnBodyType_ThingComp pbt)
                    BodyTypeUtility.UpdatePawnSprite(released, pbt.PersonallyExempt, pbt.CategoricallyExempt, true, true);
                released.Drawer?.renderer?.SetAllGraphicsDirty();
            }

            MassHistory.Clear();
            heldStartTick = -1;
            sessionStartWeightKg = 0f;
            sessionNutritionConsumed = 0f;
            cachedPadScale = 1f;
            StopSustainer();
            NotifyLinkedModulesChanged();
        }

        private void NotifyLinkedModulesChanged()
        {
            if (FacilitiesComp == null)
                return;
            List<Thing> linked = FacilitiesComp.LinkedFacilitiesListForReading;
            for (int i = 0; i < linked.Count; i++)
            {
                if (linked[i] is IFatteningRigModule mod)
                    mod.NotifyPlatformOccupancyChanged();
            }
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            StopSustainer();
            EjectContents();
            base.DeSpawn(mode);
        }

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            StopSustainer();
            EjectContents();
            base.Destroy(mode);
        }

        private void MaintainSustainer()
        {
            bool shouldHum = Occupied && Powered && IsPumpingRecently && Map != null;
            if (shouldHum)
            {
                if (activePumpSustainer == null || activePumpSustainer.Ended)
                {
                    SoundDef humDef = DefDatabase<SoundDef>.GetNamedSilentFail("RR_FeedingTube_On");
                    if (humDef != null)
                        activePumpSustainer = humDef.TrySpawnSustainer(SoundInfo.InMap(this, MaintenanceType.PerTick));
                }
                else
                {
                    activePumpSustainer.Maintain();
                }
            }
            else
            {
                StopSustainer();
            }
        }

        private void StopSustainer()
        {
            if (activePumpSustainer != null && !activePumpSustainer.Ended)
                activePumpSustainer.End();
            activePumpSustainer = null;
        }

        protected override void Tick()
        {
            base.Tick();

            if (calibrationTicksRemaining > 0)
                calibrationTicksRemaining--;
            if (blowoutCooldownTicks > 0)
            {
                blowoutCooldownTicks--;
                if (Map != null && this.IsHashIntervalTick(25))
                {
                    float rimOff = 1.25f * Mathf.Max(1f, cachedPadScale);
                    Vector3 leftValve = DrawPos + new Vector3(-rimOff, 0f, 0.2f);
                    Vector3 rightValve = DrawPos + new Vector3(rimOff, 0f, 0.2f);
                    FleckMaker.ThrowDustPuffThick(leftValve, Map, 0.75f, new Color(0.55f, 0.90f, 0.96f, 0.45f));
                    FleckMaker.ThrowDustPuffThick(rightValve, Map, 0.75f, new Color(0.55f, 0.90f, 0.96f, 0.45f));
                }
            }
            if (stageUpJoltTicks > 0)
                stageUpJoltTicks--;

            // Spacer Mk III never breaks down; Automated Maintenance also clears nearby filth!
            if (HasModule(IFPModuleId.SpacerChassisRetrofit) && BreakdownComp != null && BreakdownComp.BrokenDown)
                BreakdownComp.Notify_Repaired();

            if (HasModule(IFPModuleId.AutomatedMaintenance) && Powered && Map != null && this.IsHashIntervalTick(600))
                CleanNearbyFilth();

            if (PowerComp != null)
            {
                float powerMult = !Occupied ? 0.10f : mode == FatteningPlatformMode.Paused ? 0.25f : 1f;
                if (Occupied && mode != FatteningPlatformMode.Paused && !Extracting)
                {
                    if (HasModule(IFPModuleId.ParenteralSalineBypass))
                        powerMult *= 2.5f;
                    powerMult *= Mathf.Lerp(0.8f, 1.45f, (digestionBoostThrottle - 0.5f) / 1.5f);
                    if (fluxOverdriveThrottle > 0.05f)
                        powerMult *= 1.35f;
                }
                PowerComp.PowerOutput = -PowerComp.Props.PowerConsumption * powerMult;
            }

            if (innerContainer != null && innerContainer.Count > 0 && !Occupied)
            {
                // Pawn.Kill() replaces a pawn inside ThingOwner<Thing> with a Corpse,
                // leaving HeldPawn == null while the corpse remains trapped inside.
                EjectContents();
                return;
            }

            if (!Occupied)
            {
                StopSustainer();
                return;
            }

            Pawn held = HeldPawn;
            if (held == null || held.Dead || held.Destroyed)
            {
                EjectContents();
                return;
            }

            // Keep held pawn alive, digesting, lactating, and gaining weight inside the holder.
            innerContainer.DoTick();
            MaintainSustainer();

            if (this.IsHashIntervalTick(250))
            {
                if (MassHistory.Count == 25)
                    MassHistory.RemoveAt(0);
                MassHistory.Add(CurrentOccupantMassKg);
            }

            bool autoRelease = Running && autoEjectAtTargetMass && HasModule(IFPModuleId.SmartController);
            if (Running && Extracting && this.IsHashIntervalTick(90) && (!autoRelease || !TargetReached))
            {
                float floor = autoRelease ? autoEjectTargetKg : 75f;
                float extracted = CaloriumUtility.ExtractWeightFromPawn(held, 4f, floor);
                if (extracted > 0f)
                {
                    lastExtractionTick = Find.TickManager.TicksGame;
                    CaloriumUtility.DepositExtractedCalorium(this, extracted, ref caloriumExtractionBufferKg, true);
                }
            }
            if (autoRelease && TargetReached)
            {
                Messages.Message($"{UnitDisplayName}: {held.LabelShort} reached target mass ({CurrentOccupantMassKg:F1} kg).", this, MessageTypeDefOf.PositiveEvent);
                EjectContents();
                return;
            }

            if (this.IsHashIntervalTick(60))
            {
                IFPBodyBoundsCache.Update(held);
                cachedPadScale = Mathf.Lerp(cachedPadScale, CurrentPadScale, 0.28f);

                // Active decompression:
                //  - Safe / Paused relieves RR_Overfilled straight down to 0%.
                //  - Stretch caps RR_Overfilled gently <= 0.30 so switching down from Overload relieves tearing pain!
                if (Powered && (Extracting || mode == FatteningPlatformMode.Safe || mode == FatteningPlatformMode.Paused || mode == FatteningPlatformMode.Stretch))
                {
                    HediffDef overDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_Overfilled");
                    Hediff over = overDef != null ? held.health?.hediffSet?.GetFirstHediffOfDef(overDef) : null;
                    if (over != null)
                    {
                        float floor = !Extracting && mode == FatteningPlatformMode.Stretch ? 0.28f : 0f;
                        if (over.Severity > floor)
                        {
                            float relief = 0.05f + GetActiveStabilizationFactor() * 0.045f
                                + (HasModule(IFPModuleId.AutomatedMaintenance) ? 0.02f : 0f);
                            over.Severity = Mathf.Max(floor, over.Severity - relief);
                            if (over.Severity <= 0.005f)
                                held.health.RemoveHediff(over);
                        }
                    }
                }

                // Integrated Dairy Vacuum Extractor module (Multi-Tier: Milk / Chocolate Milk 2x / Honey-Gluttonium Cream 3x!)
                if (HasModule(IFPModuleId.DairyVacuumExtractor) && Running && this.IsHashIntervalTick(180))
                {
                    float harvested = Building_MilkExtractor.TrySiphonMilkFrom(held);
                    if (harvested > 0.001f)
                    {
                        lastDairyTick = Find.TickManager.TicksGame;
                        DairyOutputRecipe activeTier = LactationTiersUtility.ResolveOutputTier(
                            held,
                            dairyOutputRecipe,
                            hasPharmaInfusion: HasModule(IFPModuleId.PharmaInfusionBus),
                            out float tierYieldMult);
                        harvested *= tierYieldMult;

                        // Standard milk routes into Refrigerated Dairy Tanks; higher-tier specialty milk
                        // injects denser FoodNet slurry (2x/3x) or bottles directly as Chocolate Milk / Honey-Gluttonium Cream!
                        if (activeTier == DairyOutputRecipe.StandardMilk)
                        {
                            PipeSystem.PipeNet dairyNet = GetPipeComp(ComplexLogistics.FluxLogisticsUtility.DairyNetDefName)?.PipeNet;
                            if (dairyNet != null && dairyNet.AvailableCapacity >= 0.5f)
                            {
                                dairyNet.DistributeAmongStorage(harvested, out float pushed);
                                harvested = Mathf.Max(0f, harvested - pushed);
                            }
                        }

                        if (harvested > 0.001f)
                        {
                            float nutPerUnit = LactationTiersUtility.GetNutritionPerUnit(activeTier);
                            float densityRatio = LactationTiersUtility.GetFoodNetDensityRatio(activeTier);
                            IFoodNetworkAccess fn = FoodNetworkAccess.Current;
                            // Only divert standard milk into FoodNet automatically; specialty tiers bottle cleanly unless FoodNet has room & Auto isn't specialty-bottling
                            if (activeTier == DairyOutputRecipe.StandardMilk
                                && fn != null
                                && fn.FreeCapacity(this) >= harvested * nutPerUnit * densityRatio
                                && fn.TryStore(this, harvested * nutPerUnit, densityRatio))
                            {
                                harvested = 0f;
                            }
                            else
                            {
                                if (activeTier == DairyOutputRecipe.ChocolateMilk)
                                    BottleMilk(ref chocolateBuffer, harvested, activeTier, held);
                                else if (activeTier == DairyOutputRecipe.HoneyGluttoniumCream)
                                    BottleMilk(ref creamBuffer, harvested, activeTier, held);
                                else
                                    BottleMilk(ref integratedDairyBuffer, harvested, activeTier, held);
                            }
                        }
                    }
                }

                // Automated Bio-Excision Arm (A2: standalone RimRound bio-harvesting + optional WCE2 synergy!)
                if (HasModule(IFPModuleId.BioHarvestingArm) && Running && this.IsHashIntervalTick(300))
                {
                    if (BioRanchingUtility.TickPlatformBioHarvester(this, held))
                        lastBioHarvestTick = Find.TickManager?.TicksGame ?? 0;
                }

                TickFluxOverdrive(held);
                if (!Occupied || held.Dead || held.Destroyed)
                    return;

                // Cushioned hydraulic cradle keeps rest & comfort topped up.
                float restTarget = HasModule(IFPModuleId.AdaptiveHydraulicFrame) ? 0.85f : 0.70f;
                if (Running && held.needs?.rest != null && held.needs.rest.CurLevel < restTarget)
                    held.needs.rest.CurLevel = Mathf.Min(restTarget, held.needs.rest.CurLevel + 0.010f);

                // Refresh body sprite & exemptions live as weight climbs on the expanding pad.
                if (held.TryGetComp<PawnBodyType_ThingComp>() is PawnBodyType_ThingComp pbt)
                {
                    if (exemptionsSyncedPawnId != held.thingIDNumber)
                    {
                        BodyTypeUtility.AssignPersonalCategoricalExemptions(pbt);
                        exemptionsSyncedPawnId = held.thingIDNumber;
                    }
                    BodyTypeDef beforeBody = held.story?.bodyType;
                    if (BodyTypeUtility.UpdatePawnSprite(held, pbt.PersonallyExempt, pbt.CategoricallyExempt, false, true))
                    {
                        held.Drawer?.renderer?.SetAllGraphicsDirty();
                        BodyTypeDef afterBody = held.story?.bodyType;
                        if (lastObservedBodyType != null && afterBody != null && afterBody != beforeBody && afterBody != lastObservedBodyType)
                        {
                            IFPVocalizationUtility.OnWeightStageAdvanced(this, held, afterBody);
                        }
                        lastObservedBodyType = afterBody;
                    }
                    else if (lastObservedBodyType == null)
                    {
                        lastObservedBodyType = beforeBody;
                    }
                }

                // Periodic occupant vocalizations, native swallow sounds, and high-strain steam puffs!
                IFPVocalizationUtility.TickOccupantVocalizations(this, held);
                if (Map != null && blowoutCooldownTicks <= 0 && GetStructuralStrainPercent() >= 0.62f && Rand.Chance(0.55f))
                {
                    float rimOff = 1.22f * Mathf.Max(1f, cachedPadScale);
                    Vector3 valve = DrawPos + new Vector3(Rand.Bool ? -rimOff : rimOff, 0f, -0.15f);
                    FleckMaker.ThrowDustPuffThick(valve, Map, 0.65f, new Color(0.95f, 0.88f, 0.80f, 0.40f));
                }

                if (Feeding)
                    CheckExperimentalMilestones(held);
            }

            // Psychological conditioning every 180 ticks while actively hooked up.
            if (this.IsHashIntervalTick(180) && Feeding)
            {
                bool stabilized = GetActiveStabilizationFactor() > 0.15f;
                bool forced = mode >= FatteningPlatformMode.Stretch;
                float pts = IsPumpingRecently ? 2.2f : 0.8f;
                if (HasModule(IFPModuleId.AdaptiveHydraulicFrame)) pts *= 1.25f;
                WeightConditioningUtility.ApplyConditioningPulse(held, pts, stabilized, forced, canTriggerGorgingBreak: false);
            }
        }

        private void BottleMilk(ref float buffer, float harvested, DairyOutputRecipe tier, Pawn held)
        {
            buffer += harvested;
            if (buffer < (tier == DairyOutputRecipe.StandardMilk ? 10f : 5f) || Map == null)
                return;
            ThingDef product = LactationTiersUtility.GetMilkThingDef(tier, held);
            if (product == null)
                return;
            while (buffer >= 1f)
            {
                Thing stack = ThingMaker.MakeThing(product);
                int count = Mathf.Min(Mathf.FloorToInt(buffer), Mathf.Max(1, product.stackLimit));
                stack.stackCount = count;
                if (!GenPlace.TryPlaceThing(stack, Position, Map, ThingPlaceMode.Near))
                {
                    buffer -= count - stack.stackCount;
                    break;
                }
                buffer -= count;
            }
        }

        private void CleanNearbyFilth()
        {
            foreach (IntVec3 cell in this.OccupiedRect().ExpandedBy(2))
            {
                if (!cell.InBounds(Map)) continue;
                List<Thing> list = Map.thingGrid.ThingsListAtFast(cell);
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    if (list[i] is Filth filth)
                    {
                        filth.Destroy();
                        return; // Clean one filth patch per cycle for clean, gentle upkeep.
                    }
                }
            }
        }

        private void TickFluxOverdrive(Pawn held)
        {
            if (held == null || held.Dead || !Feeding || fluxOverdriveThrottle <= 0.05f)
            {
                fluxOverpressure = Mathf.Max(0f, fluxOverpressure - 0.025f);
                return;
            }

            bool hasPort = HasModule(IFPModuleId.SpacerChassisRetrofit) || HasFluxPipeConnection();
            if (!hasPort)
            {
                fluxOverpressure = Mathf.Max(0f, fluxOverpressure - 0.03f);
                return;
            }

            // Draw piped Flux from RR_VoidFluxNet (preferred if connected & stocked) or RR_GluttoniumFluxNet
            PipeSystem.CompResource voidPipe = GetPipeComp("RR_VoidFluxNet");
            PipeSystem.CompResource stdPipe = GetPipeComp("RR_GluttoniumFluxNet");
            bool usingVoid = voidPipe?.PipeNet != null && voidPipe.PipeNet.Stored >= 0.5f;
            PipeSystem.PipeNet activeNet = usingVoid ? voidPipe.PipeNet : (stdPipe?.PipeNet != null && stdPipe.PipeNet.Stored >= 0.5f ? stdPipe.PipeNet : null);

            if (activeNet == null)
            {
                fluxOverpressure = Mathf.Max(0f, fluxOverpressure - 0.02f);
                return;
            }

            float drawWant = 0.45f * fluxOverdriveThrottle;
            activeNet.DrawAmongStorage(drawWant, out float drawn, null, drawFromOverflow: true);
            if (drawn <= 0.01f)
            {
                fluxOverpressure = Mathf.Max(0f, fluxOverpressure - 0.02f);
                return;
            }

            lastPumpTick = Find.TickManager?.TicksGame ?? 0;

            lastFluxTick = lastPumpTick;
            // Zero-food rapid mass gain directly from piped Gluttonium / Void Flux!
            float kilosGain = drawn * (usingVoid ? 5.2f : 3.2f) * GetConversionEfficiencyMultiplier();
            Utilities.HediffUtility.AddHediffSeverity(
                Defs.HediffDefOf.RimRound_Weight,
                held,
                kilosGain * 0.001f,
                triggerMessages: true,
                useWeightMultipliers: true);

            // Apply gluttonium / void exposure side effect
            Hediff exp = Utilities.HediffUtility.GetHediffOfDefFrom(Defs.HediffDefOf.RR_GluttoniumExposure, held);
            float expDose = 0.045f * fluxOverdriveThrottle;
            if (exp == null)
            {
                exp = HediffMaker.MakeHediff(Defs.HediffDefOf.RR_GluttoniumExposure, held);
                exp.Severity = Mathf.Min(1.5f, expDose);
                held.health.AddHediff(exp);
            }
            else
            {
                exp.Severity = Mathf.Min(1.5f, exp.Severity + expDose);
            }

            if (usingVoid)
            {
                HediffDef vsDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_VoidSaturation");
                if (vsDef != null)
                {
                    Hediff vh = held.health.hediffSet.GetFirstHediffOfDef(vsDef);
                    if (vh == null)
                    {
                        vh = HediffMaker.MakeHediff(vsDef, held);
                        vh.Severity = 0.03f * fluxOverdriveThrottle;
                        held.health.AddHediff(vh);
                    }
                    else
                    {
                        vh.Severity = Mathf.Min(1f, vh.Severity + 0.03f * fluxOverdriveThrottle);
                    }
                }
            }

            // Overpressure balance: pushing Flux faster than linked stabilizers can dampen drives Overpressure up!
            // Tier III Pharma Manifold (Luciferium/Void Over-Stretch) adds major active overpressure suppression!
            float tier3Suppress = ActivePipedStabilizerTier >= 3 ? 0.022f : 0f;
            float stabDamp = GetActiveStabilizationFactor() * 0.045f + tier3Suppress + (HasModule(IFPModuleId.AutomatedMaintenance) ? 0.012f : 0f);
            float pressureDelta = (0.024f * fluxOverdriveThrottle * (usingVoid ? 1.45f : 1.0f) * GetUnmannedDriftPenalty()) - stabDamp;
            fluxOverpressure = Mathf.Clamp(fluxOverpressure + pressureDelta, 0f, 1.05f);

            // Spec §3.2: Crossing 100% Overpressure fires MeldBurstUtility.BeginBurst right on the pad,
            // detonating the occupant into RR_BlobWalls + RR_VoidGluttonium & damaging connected hoses!
            if (fluxOverpressure >= 1.0f && !BurstPoint.CannotBurst(held))
            {
                fluxOverpressure = 0f;
                fluxOverdriveThrottle = 0f;
                bool isStress = mode == FatteningPlatformMode.StressLimit || Building_MetabolicConsole.HasStressTestAuthorizedOnMap(Map);
                GameComponent_IFPResearch.Instance?.RecordIncident(held, fatalBurst: true, GetExperimentalDataMultiplier() * GetHardwareMultiplier(), isStressTest: isStress);
                NotifyStressBurstWitnesses(held);

                // Damage connected adjacent pipes & hoses until mined clear!
                if (Map != null)
                {
                    foreach (IntVec3 cell in this.OccupiedRect().ExpandedBy(1))
                    {
                        if (!cell.InBounds(Map)) continue;
                        List<Thing> list = Map.thingGrid.ThingsListAtFast(cell);
                        for (int i = list.Count - 1; i >= 0; i--)
                        {
                            if (list[i] is PipeSystem.Building_Pipe pipe)
                                pipe.TakeDamage(new DamageInfo(DamageDefOf.Crush, 35f));
                        }
                    }
                }

                EjectContents();
                if (GlobalSettings.burstingEnabled || isStress)
                {
                    MeldBurstUtility.BeginBurst(held,
                        $"{held.LabelShort} reached 100% Flux Overpressure on {UnitDisplayName} and violently detonated into fleshmass and Void Gluttonium!",
                        bonusGluttonium: usingVoid ? 12 : 4);
                }
                else
                {
                    // Graceful non-lethal fallback when bursting is disabled
                    Map?.GetComponent<MapComp_RRGasGrid>()?.AddGas(Position, RRGasType.fatteningGas, 220, canOverflow: true);
                    HediffDef aero = DefDatabase<HediffDef>.GetNamedSilentFail("RR_MeldAerosol");
                    if (aero != null)
                        held.health?.AddHediff(aero);
                    Messages.Message($"{UnitDisplayName} suffered a Flux Overpressure blowout — {held.LabelShort} was ejected in a cloud of fattening vapour.", new LookTargets(this), MessageTypeDefOf.NegativeEvent);
                }
            }
        }

        private void CheckExperimentalMilestones(Pawn held)
        {
            GameComponent_IFPResearch research = GameComponent_IFPResearch.Instance;
            if (research == null || held == null)
                return;

            float moduleMult = GetExperimentalDataMultiplier();
            float strainF = GetStrainFactor();
            float opF = GetOperatorFactor();
            float hwF = GetHardwareMultiplier();
            float combinedMult = moduleMult * hwF * Mathf.Clamp(opF, 0.65f, 2.5f);
            float curKg = CurrentOccupantMassKg;

            // Spec §2 continuous formula: Data = BaseMassGained * StrainFactor * OperatorFactor * HardwareMult
            if (curKg - sessionLastMilestoneKg >= 10f)
            {
                float gainedChunk = curKg - sessionLastMilestoneKg;
                sessionLastMilestoneKg = curKg;
                research.AddTelemetryData(
                    baseMassGained: gainedChunk * 0.10f,
                    strainFactor: strainF,
                    operatorFactor: opF,
                    hardwareMult: hwF,
                    moduleMult: moduleMult,
                    logEntry: $"Telemetry +{gainedChunk:F0} kg on {held.LabelShort} (S{strainF:F1}x • Op{opF:F1}x • HW{hwF:F1}x)",
                    notify: false);
            }

            // First-time xenotype / Anomaly subject bonus!
            research.RecordRareSubjectOnce(held, combinedMult);

            // First-time physiological stage milestones per subject!
            float sev = held.WeightHediff()?.Severity ?? 0f;
            if (sev >= 0.35f) research.RecordMilestoneOnce(held, "Obese threshold", 6f, combinedMult);
            if (sev >= 0.85f) research.RecordMilestoneOnce(held, "Morbidly Obese threshold", 10f, combinedMult);
            if (sev >= 1.45f) research.RecordMilestoneOnce(held, "Enormous / Gelatinous I threshold", 16f, combinedMult);
            if (sev >= 3.00f) research.RecordMilestoneOnce(held, "Titanic / Gelatinous V+ threshold", 26f, combinedMult);
        }

        /// <summary>
        /// Computes how much nutrition can be accepted right now at the given FoodNet density
        /// (accounting for Precision Slurry Regulator density preservation and Parenteral Saline Bypass).
        /// </summary>
        public float PumpNutritionRoom(float incomingFullnessToNutritionRatio)
        {
            if (!Feeding)
                return 0f;
            Pawn held = HeldPawn;
            if (held == null || held.Dead)
                return 0f;

            var fnd = held.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (fnd == null || fnd.Disabled)
                return 0f;

            // CRITICAL SAFETY GUARD: When in Safe mode (e.g. just switched back from Stretch/Overload),
            // pause ALL pumping while the occupant is still over 95% raw HardLimit so they digest safely!
            if (mode == FatteningPlatformMode.Safe && fnd.CurrentFullness >= fnd.HardLimit * 0.95f)
                return 0f;

            if (HasModule(IFPModuleId.SmartController) && strainGuardThrottle && mode != FatteningPlatformMode.StressLimit
                && GetStructuralStrainPercent() >= 0.68f)
                return 0f;

            float effectiveRatio = Mathf.Max(GetMinimumPreservedDensity(), incomingFullnessToNutritionRatio);
            float volumePerNutrition = Mathf.Max(0.05f, effectiveRatio) * Mathf.Max(0.05f, fnd.FullnessGainedMultiplier);

            float targetFullness = ComputeTargetFullness(fnd);
            float fullnessRoom = Mathf.Max(0f, targetFullness - fnd.CurrentFullness);
            float stomachRoom = fullnessRoom / volumePerNutrition;

            // With Parenteral Saline Bypass, even when stomach is topped up, direct parenteral infusion
            // can still accept steady hyper-caloric flow so the pawn keeps swelling smoothly — EXCEPT when
            // Safe mode is letting an overfilled stomach decompress back under HardLimit!
            if (HasModule(IFPModuleId.ParenteralSalineBypass))
            {
                if (mode != FatteningPlatformMode.Safe || fnd.CurrentFullness < fnd.HardLimit * 0.95f)
                    return Mathf.Max(stomachRoom, 1.5f);
            }

            return fullnessRoom > 0.001f && stomachRoom > 0.0005f ? stomachRoom : 0f;
        }

        /// <summary>
        /// Called by linked slurry pumps or Anomaly constrictor rigs to pump nutrition into the held pawn.
        /// Preserves real FoodNet density (with Precision Slurry Regulator), supports parenteral saline
        /// adipose bypass (with Advanced Digestion), Smart Controller strain throttling, and Feeder
        /// Stress-Limit calibration telemetry.
        /// </summary>
        public float PumpNutrition(float nutrition, float fullnessToNutritionRatio, bool fromConstrictorBioRig = false)
        {
            float bypass = HasModule(IFPModuleId.ParenteralSalineBypass) ? nutrition * 0.35f : 0f;
            return DeliverNutrition(nutrition - bypass, bypass, fullnessToNutritionRatio, fromConstrictorBioRig);
        }

        internal float DrawFromPump(Building pump, float requested)
        {
            float usage = GetSlurryUsageMultiplier();
            var stats = HeldPawn.TryGetComp<FullnessAndDietStats_ThingComp>();
            float room = Mathf.Max(0f, ComputeTargetFullness(stats) - stats.CurrentFullness);
            float volume = room / Mathf.Max(0.05f, stats.FullnessGainedMultiplier);
            float bypass = HasModule(IFPModuleId.ParenteralSalineBypass) ? requested * 0.35f : 0f;
            float stomach = Mathf.Min(requested - bypass, volume / GetMinimumPreservedDensity());

            // Limit both FIFO volume and nutrition before withdrawing. Only the IV share can flow at capacity.
            float ratio = 1f;
            float swallowed = room > 0.001f && stomach > 0.0001f
                ? FoodNetworkAccess.DrawLimited(pump, stomach * usage, volume * usage, out ratio) / usage : 0f;
            float infused = bypass > 0f ? FoodNetworkAccess.DrawWithDensity(pump, bypass * usage, out _) / usage : 0f;
            return DeliverNutrition(swallowed, infused, ratio, false);
        }

        private float DeliverNutrition(float stomachNutrition, float directBypassNutrition, float fullnessToNutritionRatio, bool fromConstrictorBioRig)
        {
            float nutrition = stomachNutrition + directBypassNutrition;
            if (!Feeding)
                return 0f;
            Pawn held = HeldPawn;
            if (held == null || held.Dead || nutrition <= 0f)
                return 0f;

            var fnd = held.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (fnd == null || fnd.Disabled)
                return 0f;

            // CRITICAL SAFETY GUARD: Never push an already-overfilled occupant in Safe mode (including from Constrictor rigs!).
            if (mode == FatteningPlatformMode.Safe && fnd.CurrentFullness >= fnd.HardLimit * 0.95f)
                return 0f;

            // Smart Controller strain-guard auto-throttle prevents accidental bursts in Stretch/Overload.
            if (HasModule(IFPModuleId.SmartController) && strainGuardThrottle && mode != FatteningPlatformMode.StressLimit)
            {
                float curStrain = GetStructuralStrainPercent();
                if (curStrain >= 0.68f)
                    return 0f;
            }

            // Preserve real distilled density cleanly (clamped by module tier).
            float minDensity = GetMinimumPreservedDensity();
            float effectiveRatio = Mathf.Max(minDensity, fullnessToNutritionRatio);
            float volumePerNutrition = Mathf.Max(0.05f, effectiveRatio) * Mathf.Max(0.05f, fnd.FullnessGainedMultiplier);
            lastIncomingDensity = effectiveRatio;

            float stabilization = GetActiveStabilizationFactor();
            float targetFullness = ComputeTargetFullness(fnd);

            if (directBypassNutrition > 0f)
            {
                float sevGain = Utilities.HediffUtility.NutritionToSeverity(directBypassNutrition);
                Utilities.HediffUtility.AddHediffSeverity(Defs.HediffDefOf.RimRound_Weight, held, sevGain, triggerMessages: true, useWeightMultipliers: true);
            }

            float room = Mathf.Max(0f, targetFullness - fnd.CurrentFullness);
            float actualStomachNutrition = 0f;
            if (room > 0.001f && stomachNutrition > 0.0001f)
            {
                float maxStomachNut = room / volumePerNutrition;
                actualStomachNutrition = Mathf.Min(stomachNutrition, maxStomachNut);
                if (actualStomachNutrition > 0.0001f)
                {
                    fnd.UpdateRatio(actualStomachNutrition, volumePerNutrition);
                    fnd.CurrentFullness += actualStomachNutrition * volumePerNutrition;
                }
            }

            float totalConsumed = actualStomachNutrition + directBypassNutrition;
            if (totalConsumed <= 0.0001f)
                return 0f;

            lastPumpTick = Find.TickManager?.TicksGame ?? 0;
            sessionNutritionConsumed += totalConsumed;

            // A1: Sustained dense IFP feeding gradually builds Prime Marbling on organic occupants
            bool hasNutriGel = held.health?.hediffSet?.GetFirstHediffOfDef(DefDatabase<HediffDef>.GetNamedSilentFail("RR_SalineDistension")) != null;
            BioRanchingUtility.AdvancePrimeMarbling(held, effectiveRatio, totalConsumed, hasNutriGel);

            // Real risk/reward mode conversion bonus: Stretch (+40%), Overload (+95%), StressLimit (+115%)
            // directly convert extra adipose gain per unit pumped so pushing harder yields visibly faster fattening!
            float modeBonusFrac = mode == FatteningPlatformMode.StressLimit ? 1.15f
                : (mode == FatteningPlatformMode.Overload ? 0.95f
                : (mode == FatteningPlatformMode.Stretch ? 0.40f : 0f));
            if (modeBonusFrac > 0f && actualStomachNutrition > 0.0001f)
            {
                float bonusSev = Utilities.HediffUtility.NutritionToSeverity(actualStomachNutrition * modeBonusFrac);
                Utilities.HediffUtility.AddHediffSeverity(Defs.HediffDefOf.RimRound_Weight, held, bonusSev, triggerMessages: true, useWeightMultipliers: true);
            }

            // Upgraded IFPs actively neutralize legacy tube-feeding Diluted Acid instead of causing it.
            if (HasModule(IFPModuleId.PrecisionSlurryRegulator) || HasModule(IFPModuleId.MetabolicAccelerator))
            {
                FullnessAndDietStats_ThingComp.FlushDilutedAcid(held, 0.08f);
            }

            // Keep food need full so all digested calories convert into weight.
            if (held.needs?.food != null)
                held.needs.food.CurLevel = held.needs.food.MaxLevel;

            // Past hard limit: Stretch caps mild strain safely <= 0.30 (NEVER bursts!); Overload & StressLimit risk real rupture!
            if (mode != FatteningPlatformMode.Safe && fnd.CurrentFullness > fnd.HardLimit)
            {
                float overRatio = (fnd.CurrentFullness - fnd.HardLimit) / Mathf.Max(0.1f, fnd.HardLimit);
                float extraDamp = (HasModule(IFPModuleId.AdaptiveHydraulicFrame) ? 0.20f : 0f)
                    + (HasModule(IFPModuleId.AutomatedMaintenance) ? 0.12f : 0f);
                float strainDampening = mode == FatteningPlatformMode.StressLimit
                    ? 1.35f
                    : Mathf.Clamp(1f - stabilization * 0.65f - extraDamp, 0.12f, 1f);
                if (mode >= FatteningPlatformMode.Overload)
                    strainDampening *= GetUnmannedDriftPenalty();

                float strain = Hediff_RROverfilled.StrainStomach(held, overRatio * strainDampening * (mode == FatteningPlatformMode.Stretch ? 0.30f : 1f), 60);
                if (mode == FatteningPlatformMode.Stretch)
                {
                    HediffDef ovDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_Overfilled");
                    Hediff ov = ovDef != null ? held.health?.hediffSet?.GetFirstHediffOfDef(ovDef) : null;
                    if (ov != null && ov.Severity > 0.30f)
                        ov.Severity = 0.30f;
                }

                bool canBurstMode = mode == FatteningPlatformMode.Overload || mode == FatteningPlatformMode.StressLimit;
                if (canBurstMode && (GlobalSettings.burstingEnabled || mode == FatteningPlatformMode.StressLimit) && !BurstPoint.CannotBurst(held))
                {
                    int bonusTiers = (HasLuciferiumStabilizer() ? 2 : (stabilization > 0.25f ? 1 : 0))
                        + (HasModule(IFPModuleId.AnomalousInterface) ? 1 : 0);
                    if (mode == FatteningPlatformMode.StressLimit)
                        bonusTiers = 0;

                    float strainThresh = mode == FatteningPlatformMode.StressLimit ? 0.72f : 0.85f;
                    if ((mode == FatteningPlatformMode.StressLimit || BurstPoint.IsPast(held, bonusTiers)) && strain >= strainThresh)
                    {
                        float kilosEquiv = totalConsumed * (fromConstrictorBioRig ? 18f : 10f);
                        float chance = Hediff_RROverfilled.BurstChancePerPump(strain, kilosEquiv) * strainDampening;
                        if (mode == FatteningPlatformMode.StressLimit)
                            chance = Mathf.Max(chance, 0.12f);

                        if (Rand.Chance(chance))
                        {
                            bool isStress = mode == FatteningPlatformMode.StressLimit || Building_MetabolicConsole.HasStressTestAuthorizedOnMap(Map);
                            GameComponent_IFPResearch.Instance?.RecordIncident(held, fatalBurst: true, GetExperimentalDataMultiplier() * GetHardwareMultiplier(), isStressTest: isStress);
                            NotifyStressBurstWitnesses(held);
                            EjectContents();
                            Hediff_RROverfilled.Release(held);
                            MeldBurstUtility.BeginBurst(held,
                                mode == FatteningPlatformMode.StressLimit
                                    ? $"{held.LabelShort} was pushed past terminal structural limits during a Feeder Stress-Limit Protocol and burst!"
                                    : $"{held.LabelShort} was pumped past structural limits on {UnitDisplayName} and burst!");
                        }
                    }
                }
            }

            // Apply Nutrient Recovery efficiency saving when reporting consumed slurry back to the pump!
            return totalConsumed * GetSlurryUsageMultiplier();
        }

        private void NotifyStressBurstWitnesses(Pawn victim)
        {
            if (Map == null)
                return;
            ThoughtDef feederThought = DefDatabase<ThoughtDef>.GetNamedSilentFail("RR_FeederStressTestFascination");
            ThoughtDef horrifiedThought = DefDatabase<ThoughtDef>.GetNamedSilentFail("RR_WitnessedPlatformBurst");

            foreach (Pawn col in Map.mapPawns.FreeColonistsSpawned)
            {
                if (col == victim || col.Dead || col.needs?.mood?.thoughts?.memories == null)
                    continue;
                if (FeederIdeologyUtility.PawnHasFeederMeme(col) || col.story?.traits?.HasTrait(TraitDefOf.Psychopath) == true)
                {
                    if (feederThought != null)
                        col.needs.mood.thoughts.memories.TryGainMemory(feederThought);
                }
                else if (horrifiedThought != null)
                {
                    col.needs.mood.thoughts.memories.TryGainMemory(horrifiedThought);
                }
            }
        }

        public float GetActiveStabilizationFactor()
        {
            float best = 0f;
            // Check piped Stabilizer IV line (RR_StabilizerPipeNet from central Pharma Manifold!)
            if (Find.TickManager != null && (Find.TickManager.TicksGame - lastPipedStabilizerTick) <= 260)
                best = Mathf.Max(best, lastPipedStabilizerPower);

            // Legacy proximity fallback for adjacent Building_StabilizerInjector
            if (FacilitiesComp != null)
            {
                List<Thing> linked = FacilitiesComp.LinkedFacilitiesListForReading;
                for (int i = 0; i < linked.Count; i++)
                {
                    if (linked[i] is Building_StabilizerInjector stab && stab.IsWorking())
                        best = Mathf.Max(best, stab.StabilizationPower);
                }
            }
            if (best > 0.01f && HasModule(IFPModuleId.PharmaInfusionBus))
                best = Mathf.Min(1.0f, best * 1.20f);
            return Mathf.Clamp01(best * Mathf.Clamp(stabilizerDripThrottle, 0f, 2f));
        }

        public bool HasLuciferiumStabilizer()
        {
            if (Find.TickManager != null && (Find.TickManager.TicksGame - lastPipedStabilizerTick) <= 260 && lastPipedStabilizerLuciferium)
                return true;
            if (FacilitiesComp == null)
                return false;
            List<Thing> linked = FacilitiesComp.LinkedFacilitiesListForReading;
            for (int i = 0; i < linked.Count; i++)
            {
                if (linked[i] is Building_StabilizerInjector stab && stab.IsWorking() && stab.Mode == StabilizerInjectorMode.LuciferiumStretch)
                    return true;
            }
            return false;
        }

        // ---------------------------------------------------------------------
        // Visual Rendering: Mk I / Mk II / Mk III Chassis + AttachPoint Straps
        // + Animated Peristaltic Feed Hose + Hydraulic Pistons + Blinking LEDs
        // ---------------------------------------------------------------------
        private Material GetChassisMaterial()
        {
            switch (ChassisTier)
            {
                case IFPChassisTier.Mk3: return MatMk3 ?? Graphic.MatAt(Rotation, this);
                case IFPChassisTier.Mk2: return MatMk2 ?? Graphic.MatAt(Rotation, this);
                default: return MatMk1 ?? Graphic.MatAt(Rotation, this);
            }
        }

        private Vector3 ResolveRestraintAnchor(Pawn held, Vector3 pawnPos, int cornerIndex, Vector3 fallbackOffset)
        {
            // Uses our 211 patched BodyTypeDef.attachPoints (PlatformRestraint0..3) so straps & hoses
            // hug the actual body outline of Thin, Obese, Titanic, and Gelatinous pawns!
            var pts = held?.story?.bodyType?.attachPoints;
            if (pts != null && pts.Count > 0)
            {
                string want = "PlatformRestraint" + cornerIndex;
                for (int i = 0; i < pts.Count; i++)
                {
                    if (pts[i].type.ToString() == want)
                        return pawnPos + pts[i].offset;
                }
            }
            return pawnPos + fallbackOffset;
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            float t = Time.realtimeSinceStartup;
            float jolt = stageUpJoltTicks > 0 ? Mathf.Sin(stageUpJoltTicks * 0.65f) * 0.032f * (stageUpJoltTicks / 32f) : 0f;
            float breathe = (Occupied && IsPumpingRecently ? (Mathf.Sin(t * 3.8f) * 0.012f) : 0f) + jolt;

            Pawn held = HeldPawn;
            float bodyHalfW = 0.45f, bodyTopZ = 0.65f, bodyBotZ = -0.55f;
            Vector3 mouthOffset = new Vector3(0f, 0f, 0.28f);
            if (held != null)
                ComputePawnVisualBounds(held, out bodyHalfW, out bodyTopZ, out bodyBotZ, out mouthOffset);

            float padScale = Mathf.Max(1f, cachedPadScale);

            // 1. Dynamically scaling chassis mesh (Mk I / Mk II / Mk III)
            Vector2 scaledSize = def.graphicData.drawSize * (padScale + breathe);
            Matrix4x4 matrix = Matrix4x4.TRS(drawLoc, Rotation.AsQuat, new Vector3(scaledSize.x, 1f, scaledSize.y));
            Graphics.DrawMesh(MeshPool.plane10, matrix, GetChassisMaterial(), 0);

            // 1b. Live visible hardware attachments for every installed upgrade module!
            IFPModuleVisuals.DrawInstalledModules(this, drawLoc, padScale, t);

            // 2. Live status LED along top steel rim (superseded by RR_IFPMod_BioscannerBar sprite unless warning!)
            if (Powered && (!HasModule(IFPModuleId.IntegratedBioscanner) || GetStructuralStrainPercent() > 0.65f))
            {
                float yLed = drawLoc.y + 0.14f;
                float topZ = drawLoc.z + Mathf.Max(1.30f * padScale, bodyTopZ + 0.14f);
                float strain = GetStructuralStrainPercent();
                bool blink = Mathf.Sin(t * (strain > 0.6f ? 9.0f : 3.2f)) > -0.25f;

                Material ledMat = strain > 0.65f ? LedRedMat
                    : (mode == FatteningPlatformMode.StressLimit ? LedRedMat
                    : (mode == FatteningPlatformMode.Stretch || mode == FatteningPlatformMode.Overload ? LedAmberMat
                    : (ChassisTier == IFPChassisTier.Mk3 ? LedCyanMat : LedGreenMat)));

                if (blink || strain <= 0.65f)
                {
                    float baseScreenW = (ChassisTier == IFPChassisTier.Mk3 && !HasModule(IFPModuleId.IntegratedBioscanner)) ? 0.62f : 0.28f;
                    float screenW = baseScreenW * Mathf.Clamp(Mathf.Sqrt(padScale), 1f, 2.2f);
                    Matrix4x4 ledM = Matrix4x4.TRS(new Vector3(drawLoc.x, yLed, topZ), Quaternion.identity, new Vector3(screenW, 1f, 0.10f));
                    Graphics.DrawMesh(MeshPool.plane10, ledM, ledMat, 0);
                }
            }

            if (held == null)
                return;

            // 3. Render restrained pawn visually centered on the expanded pad
            float centerShiftZ = Mathf.Clamp(-0.5f * (bodyTopZ + bodyBotZ), -0.45f, 0.45f);
            Vector3 pawnPos = drawLoc + new Vector3(0f, 0.04f, centerShiftZ);
            held.Drawer.renderer.RenderPawnAt(pawnPos, Rot4.South, neverAimWeapon: true);

            // 4. Four silhouette-aware corner hydraulic pistons & restraint straps
            float half = 1.18f * padScale;
            float yStrap = drawLoc.y + 0.09f;
            Vector3[] corners = new[]
            {
                new Vector3(drawLoc.x - half, yStrap, drawLoc.z + half),
                new Vector3(drawLoc.x + half, yStrap, drawLoc.z + half),
                new Vector3(drawLoc.x + half, yStrap, drawLoc.z - half),
                new Vector3(drawLoc.x - half, yStrap, drawLoc.z - half)
            };
            float ax = Mathf.Clamp(bodyHalfW * 0.78f, 0.24f, half - 0.25f);
            float azTop = Mathf.Clamp(bodyTopZ * 0.34f, 0.14f, half - 0.30f);
            float azBot = Mathf.Clamp(bodyBotZ * 0.46f, -(half - 0.30f), -0.20f);
            Vector3[] silhouetteAnchors = new[]
            {
                new Vector3(-ax, 0f, azTop),
                new Vector3(ax, 0f, azTop),
                new Vector3(ax, 0f, azBot),
                new Vector3(-ax, 0f, azBot)
            };

            float pistonW = Mathf.Clamp(0.14f * Mathf.Sqrt(padScale), 0.14f, 0.24f);
            float strapW = Mathf.Clamp(0.09f * Mathf.Sqrt(padScale), 0.09f, 0.15f);
            for (int c = 0; c < 4; c++)
            {
                Vector3 anchor = ResolveRestraintAnchor(held, pawnPos, c, silhouetteAnchors[c]);
                // If attachPoint is narrower than actual measured HAR/Gelatinous silhouette, snap outward to silhouette!
                if (Mathf.Abs(anchor.x - pawnPos.x) < ax * 0.72f)
                    anchor = pawnPos + silhouetteAnchors[c];
                anchor.y = yStrap;

                Vector3 pistonEnd = Vector3.Lerp(corners[c], anchor, 0.32f + breathe * 1.4f);
                GenDraw.DrawLineBetween(corners[c], pistonEnd, PistonMat, pistonW);
                GenDraw.DrawLineBetween(pistonEnd, anchor, StrapMat, strapW);
            }

            // 5. Animated pulsing peristaltic feeding hose (left manifold rim -> over shoulder -> REAL mouth!)
            Vector3 mouthPos = new Vector3(pawnPos.x + mouthOffset.x, drawLoc.y + 0.12f, pawnPos.z + mouthOffset.z);
            Vector3 hoseStart = new Vector3(drawLoc.x - 1.28f * padScale, drawLoc.y + 0.12f, drawLoc.z + 0.08f * padScale);
            float elbowZ = Mathf.Max(mouthPos.z + 0.16f, pawnPos.z + bodyTopZ * 0.55f);
            Vector3 hoseMid = new Vector3(
                Mathf.Lerp(hoseStart.x, mouthPos.x, 0.52f),
                drawLoc.y + 0.12f,
                elbowZ + (IsPumpingRecently ? Mathf.Sin(t * 6f) * 0.045f : 0f));
            float hoseW = IsPumpingRecently ? (0.11f + 0.03f * Mathf.Sin(t * 7.5f)) : 0.09f;
            Material hoseMat = IsPumpingRecently ? HosePulseMat : HoseIdleMat;
            GenDraw.DrawLineBetween(hoseStart, hoseMid, hoseMat, hoseW);
            GenDraw.DrawLineBetween(hoseMid, mouthPos, hoseMat, hoseW * 0.88f);

            // Secondary cyan IV line on right side when Saline Bypass is installed OR receiving Hydro-Gel infusion!
            if (HasModule(IFPModuleId.ParenteralSalineBypass) || GetSalineBloatPercent() > 0.01f || (salinePressureLevel > 0 && FindLinkedSalineInjector() != null))
            {
                Vector3 ivStart = new Vector3(drawLoc.x + 1.28f * padScale, drawLoc.y + 0.12f, drawLoc.z + 0.05f * padScale);
                Vector3 ivEnd = new Vector3(pawnPos.x + Mathf.Clamp(bodyHalfW * 0.70f, 0.22f, half - 0.15f), drawLoc.y + 0.12f, pawnPos.z + bodyTopZ * 0.12f);
                bool pulsingIv = IsPumpingRecently || (salinePressureLevel > 0 && FindLinkedSalineInjector()?.Active == true);
                float ivW = pulsingIv ? (0.085f + 0.02f * Mathf.Cos(t * 8.5f)) : 0.07f;
                GenDraw.DrawLineBetween(ivStart, ivEnd, HoseSalineMat, ivW);
            }

            // 6. Compact live fullness/strain gauge cleanly along the FRONT rim BELOW the pawn's body!
            var fnd = held.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (fnd != null && fnd.HardLimit > 0.001f)
            {
                float fill = Mathf.Clamp01(fnd.CurrentFullness / (fnd.HardLimit * 1.4f));
                bool strained = fnd.CurrentFullness > fnd.HardLimit;
                float barZ = Mathf.Min(drawLoc.z - 1.26f * padScale, pawnPos.z + bodyBotZ - 0.14f);
                float barW = Mathf.Clamp(1.9f * Mathf.Sqrt(padScale), 1.9f, 3.6f);
                GenDraw.FillableBarRequest bar = new GenDraw.FillableBarRequest
                {
                    center = new Vector3(drawLoc.x, drawLoc.y + 0.14f, barZ),
                    size = new Vector2(barW, 0.20f),
                    fillPercent = fill,
                    filledMat = strained ? BarFillStrainMat : BarFillSafeMat,
                    unfilledMat = BarBgMat,
                    margin = 0.04f,
                    rotation = Rot4.North
                };
                GenDraw.DrawFillableBar(bar);
            }
        }

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption opt in base.GetFloatMenuOptions(selPawn))
                yield return opt;

            if (selPawn == null || !selPawn.RaceProps.Humanlike || selPawn.Dead || selPawn.Downed)
                yield break;

            // Offer direct install of queued upgrade module
            if (QueuedModuleSpec != null && selPawn.CanReserveAndReach(this, PathEndMode.Touch, Danger.Deadly))
            {
                IFPModuleSpec spec = QueuedModuleSpec;
                if (spec.RequiresFeederOrResearch && !FeederIdeologyUtility.CanPawnInstallTier3Upgrade(selPawn, out string techWhy))
                {
                    yield return new FloatMenuOption($"Install {spec.Label} ({techWhy})", null);
                }
                else
                {
                    yield return new FloatMenuOption($"Install {spec.Label} on {UnitDisplayName}", () =>
                    {
                        JobDef jd = DefDatabase<JobDef>.GetNamedSilentFail("RR_InstallIFPModule");
                        if (jd != null)
                            selPawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(jd, this), JobTag.Misc);
                    });
                }
            }

            if (!Occupied)
            {
                if (!selPawn.CanReserveAndReach(this, PathEndMode.InteractionCell, Danger.Deadly))
                {
                    yield return new FloatMenuOption("Climb onto fattening platform (cannot reach)", null);
                }
                else
                {
                    yield return new FloatMenuOption($"Climb onto {UnitDisplayName}", () =>
                    {
                        JobDef jd = DefDatabase<JobDef>.GetNamedSilentFail("RR_ClimbFatteningPlatform");
                        if (jd != null)
                            selPawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(jd, this), JobTag.Misc);
                    });
                }

                JobDef carryDef = DefDatabase<JobDef>.GetNamedSilentFail("RR_CarryToFatteningPlatform");
                if (carryDef != null && Map != null && selPawn.CanReach(this, PathEndMode.Touch, Danger.Deadly))
                {
                    List<Pawn> candidates = Map.mapPawns.AllHumanlikeSpawned
                        .Where(p => p != selPawn && !p.Dead && (p.Downed || p.IsPrisonerOfColony || p.IsSlaveOfColony)
                            && selPawn.CanReserveAndReach(p, PathEndMode.ClosestTouch, Danger.Deadly))
                        .Take(8)
                        .ToList();

                    for (int i = 0; i < candidates.Count; i++)
                    {
                        Pawn victim = candidates[i];
                        yield return new FloatMenuOption($"Secure {victim.LabelShort} on {UnitDisplayName}", () =>
                        {
                            Job j = JobMaker.MakeJob(carryDef, victim, this);
                            j.count = 1;
                            selPawn.jobs.TryTakeOrderedJob(j, JobTag.Misc);
                        });
                    }
                }
            }
            else
            {
                Pawn held = HeldPawn;
                bool canReach = selPawn.CanReserveAndReach(this, PathEndMode.ClosestTouch, Danger.Deadly);
                if (canReach && held != null && !held.Dead)
                {
                    if (held.health?.HasHediffsNeedingTend() == true)
                    {
                        JobDef tendDef = DefDatabase<JobDef>.GetNamedSilentFail("RR_TendIFPOccupant");
                        if (tendDef != null)
                        {
                            yield return new FloatMenuOption($"Tend {held.LabelShort}", () =>
                            {
                                Thing med = HealthAIUtility.FindBestMedicine(selPawn, held);
                                Job j = JobMaker.MakeJob(tendDef, this, med != null ? (LocalTargetInfo)med : LocalTargetInfo.Invalid);
                                j.playerForced = true;
                                selPawn.jobs.TryTakeOrderedJob(j, JobTag.Misc);
                            });
                        }
                    }

                    if (IFPInteractionHelper.CanWardenInteractWithHeldPrisoner(selPawn, this, forced: true))
                    {
                        JobDef wardenDef = DefDatabase<JobDef>.GetNamedSilentFail("RR_InteractIFPPrisoner");
                        if (wardenDef != null)
                        {
                            string modeLabel = held.guest?.ExclusiveInteractionMode?.label ?? "interact";
                            yield return new FloatMenuOption($"Interact with {held.LabelShort} ({modeLabel})", () =>
                            {
                                Job j = JobMaker.MakeJob(wardenDef, this);
                                j.playerForced = true;
                                selPawn.jobs.TryTakeOrderedJob(j, JobTag.Misc);
                            });
                        }
                    }

                    if (IFPInteractionHelper.CanVisitOccupant(selPawn, this, forced: true))
                    {
                        JobDef visitDef = DefDatabase<JobDef>.GetNamedSilentFail("RR_VisitIFPOccupant");
                        if (visitDef != null)
                        {
                            yield return new FloatMenuOption($"Chat with {held.LabelShort}", () =>
                            {
                                Job j = JobMaker.MakeJob(visitDef, this);
                                j.playerForced = true;
                                selPawn.jobs.TryTakeOrderedJob(j, JobTag.Misc);
                            });
                        }
                    }
                }

                if (selPawn.CanReserveAndReach(this, PathEndMode.Touch, Danger.Deadly))
                {
                    yield return new FloatMenuOption($"Calibrate {UnitDisplayName} (+IFP Data & +20% speed)", () =>
                    {
                        JobDef jd = DefDatabase<JobDef>.GetNamedSilentFail("RR_CalibrateIFP");
                        if (jd != null)
                            selPawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(jd, this), JobTag.Misc);
                    });
                }

                yield return new FloatMenuOption($"Release {HeldPawn.LabelShort} from {UnitDisplayName}", () =>
                {
                    EjectContents();
                });
            }
        }

        public void CycleMode()
        {
            bool allowStress = Building_MetabolicConsole.HasStressTestAuthorizedOnMap(Map) || HasModule(IFPModuleId.AnomalousInterface);
            int maxModes = allowStress ? 5 : 4;
            mode = (FatteningPlatformMode)(((int)mode + 1) % maxModes);
            SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
                yield return g;

            if (Occupied)
            {
                Pawn held = HeldPawn;
                yield return new Command_Action
                {
                    defaultLabel = $"Release {held.LabelShort}",
                    defaultDesc = $"Unstrap and release {held.LabelShort} from {UnitDisplayName}.",
                    icon = Utilities.Resources.EMPTY_STOMACH_ICON,
                    action = EjectContents
                };

                if (CanSelectOccupant(held))
                {
                    yield return new Command_Action
                    {
                        defaultLabel = "RR_PlatformSelectOccupant".Translate(held.LabelShort),
                        defaultDesc = "RR_PlatformSelectOccupantDesc".Translate(),
                        icon = TexCommand.SelectCarriedPawn,
                        action = () => SelectOccupant(held)
                    };
                }
            }

            if (HasModule(IFPModuleId.DairyVacuumExtractor))
            {
                yield return new Command_Action
                {
                    defaultLabel = $"Dairy: {LactationTiersUtility.RecipeLabel(dairyOutputRecipe)}",
                    defaultDesc = "Select Dairy Vacuum Extractor output tier:\n• Auto (Genes): outputs Milk, Chocolate Milk (2x), or Honey-Gluttonium Cream (3x) based on the occupant's Biotech lactation genes (+15% yield).\n• Selecting a higher tier without the matching gene requires the Precision Pharma Infusion Bus (75% synthetic yield).",
                    icon = Utilities.Resources.FILL_STOMACH_ICON,
                    action = () =>
                    {
                        dairyOutputRecipe = (DairyOutputRecipe)(((int)dairyOutputRecipe + 1) % 4);
                        SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
                    }
                };
            }

            if (HasModule(IFPModuleId.CaloriumExtractionUnit))
            {
                yield return new Command_Toggle
                {
                    defaultLabel = reverseCaloriumExtractionMode ? "Mode: Extract Calorium" : "Mode: Feed Occupant",
                    defaultDesc = "Switch this IFP bay into reverse Calorium Extraction mode: pauses feeding and pumps excess adipose weight out of the occupant into 4x-density FoodNet slurry or bottled Liquid Calorium flasks.",
                    icon = Utilities.Resources.EMPTY_STOMACH_ICON,
                    isActive = () => reverseCaloriumExtractionMode,
                    toggleAction = () =>
                    {
                        reverseCaloriumExtractionMode = !reverseCaloriumExtractionMode;
                        SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
                    }
                };
            }
        }

        private bool CanSelectOccupant(Pawn pawn) =>
            pawn != null && ReferenceEquals(HeldPawn, pawn) && !pawn.Destroyed && !pawn.Dead;

        private void SelectOccupant(Pawn pawn)
        {
            if (!Spawned || !CanSelectOccupant(pawn))
                return;

            Find.Selector.ClearSelection();
            Find.Selector.Select(pawn, playSound: false);
        }

        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder(base.GetInspectString());
            if (sb.Length > 0) sb.AppendLine();

            sb.Append($"{UnitDisplayName} ({TierLabel}) | {OperatingState} ({mode}) | Modules: {installedModules?.Count ?? 0}/{IFPUpgradeCatalog.All.Length}");
            if (IsCalibrated)
                sb.Append(" [Calibrated]");
            if (blowoutCooldownTicks > 0)
                sb.Append($" [Venting: {Mathf.CeilToInt(blowoutCooldownTicks / 60f)}s]");
            if (QueuedModuleSpec != null)
            {
                sb.AppendLine();
                sb.Append($"Queued upgrade: {QueuedModuleSpec.Label} ({QueuedModuleSpec.CostSummary()})");
            }
            if (Occupied)
            {
                Pawn held = HeldPawn;
                float kg = CurrentOccupantMassKg;
                string weightText = GlobalSettings.usePoundsWherePossible ? $"{kg * 2.20462f:F1} lb" : $"{kg:F1} kg";
                string gainText = GlobalSettings.usePoundsWherePossible ? $"{SessionDelta * 2.20462f:+0.0;-0.0;0.0} lb" : $"{SessionDelta:+0.0;-0.0;0.0} kg";
                float fluidKg = CaloriumUtility.GetNonExtractableFluidKg(held);
                string fluidText = fluidKg >= 0.1f
                    ? (GlobalSettings.usePoundsWherePossible ? $", {fluidKg * 2.20462f:F1} lb non-extractable fluid" : $", {fluidKg:F1} kg non-extractable fluid")
                    : "";
                sb.AppendLine();
                sb.Append($"Occupant: {held.LabelShortCap} ({weightText}{fluidText}, {gainText} session) | Digestion: {GetDigestionRateMultiplier():F2}x");
            }
            else
            {
                sb.AppendLine();
                sb.Append("Empty. Open the IFP tab to configure feeding mode, modules, and telemetry.");
            }
            return sb.ToString();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref innerContainer, "innerContainer", this);
            Scribe_Values.Look(ref mode, "platformMode", FatteningPlatformMode.Safe);
            Scribe_Values.Look(ref unitSerial, "unitSerial", 0);
            Scribe_Collections.Look(ref installedModules, "installedModules", LookMode.Value);
            Scribe_Values.Look(ref queuedModuleKey, "queuedModuleKey", null);
            Scribe_Values.Look(ref useCustomTarget, "useCustomTarget", false);
            Scribe_Values.Look(ref customFullnessTarget, "customFullnessTarget", 1.05f);
            Scribe_Values.Look(ref autoEjectAtTargetMass, "autoEjectAtTargetMass", false);
            Scribe_Values.Look(ref autoEjectTargetKg, "autoEjectTargetKg", 250f);
            Scribe_Values.Look(ref strainGuardThrottle, "strainGuardThrottle", true);
            Scribe_Values.Look(ref heldStartTick, "heldStartTick", -1);
            Scribe_Values.Look(ref sessionStartWeightKg, "sessionStartWeightKg", 0f);
            Scribe_Values.Look(ref sessionLastMilestoneKg, "sessionLastMilestoneKg", 0f);
            Scribe_Values.Look(ref sessionNutritionConsumed, "sessionNutritionConsumed", 0f);
            Scribe_Values.Look(ref lastIncomingDensity, "lastIncomingDensity", 1f);
            Scribe_Values.Look(ref calibrationTicksRemaining, "calibrationTicksRemaining", 0);
            Scribe_Values.Look(ref blowoutCooldownTicks, "rrBlowoutCooldownTicks", 0);
            Scribe_Values.Look(ref cachedPadScale, "cachedPadScale", 1f);
            Scribe_Values.Look(ref slurryFlowThrottle, "slurryFlowThrottle", 1.0f);
            Scribe_Values.Look(ref digestionBoostThrottle, "digestionBoostThrottle", 1.0f);
            Scribe_Values.Look(ref stabilizerDripThrottle, "stabilizerDripThrottle", 1.0f);
            Scribe_Values.Look(ref fluxOverdriveThrottle, "fluxOverdriveThrottle", 0.0f);
            Scribe_Values.Look(ref fluxOverpressure, "fluxOverpressure", 0.0f);
            Scribe_Values.Look(ref salinePressureLevel, "salinePressureLevel", 1);
            Scribe_Values.Look(ref dairyOutputRecipe, "dairyOutputRecipe", DairyOutputRecipe.AutoFromGenes);
            Scribe_Values.Look(ref reverseCaloriumExtractionMode, "reverseCaloriumExtractionMode", false);
            Scribe_Values.Look(ref chocolateBuffer, "rrChocolateBuffer", 0f);
            Scribe_Values.Look(ref creamBuffer, "rrCreamBuffer", 0f);
            Scribe_Values.Look(ref integratedDairyBuffer, "integratedDairyBuffer", 0f);
            Scribe_Values.Look(ref caloriumExtractionBufferKg, "caloriumExtractionBufferKg", 0f);

            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                if (innerContainer == null)
                    innerContainer = new ThingOwner<Thing>(this, LookMode.Deep, removeContentsIfDestroyed: false);
                if (installedModules == null)
                    installedModules = new HashSet<string>();
            }
        }
    }

    public interface IFatteningRigModule
    {
        void NotifyPlatformOccupancyChanged();
    }

    /// <summary>
    /// Measures exact opaque pixel bounds (left/right/bottom/top fractions in [-0.5, +0.5]) of any held
    /// pawn's south body sprite texture (main-thread GPU readback, cached once per Texture), so the
    /// expanding IFP chassis, corner hydraulic straps, feeding hose, and front gauge fit vanilla humans,
    /// Gelatinous titans, and custom HAR races (Expie, Ratkin, etc.) with zero clipping or buried bars!
    /// </summary>
    internal static class IFPBodyBoundsCache
    {
        private const int Res = 64;

        public struct Bounds
        {
            public readonly float leftFrac;
            public readonly float rightFrac;
            public readonly float bottomFrac;
            public readonly float topFrac;

            public Bounds(float l, float r, float b, float t)
            {
                leftFrac = l;
                rightFrac = r;
                bottomFrac = b;
                topFrac = t;
            }
        }

        private static readonly Dictionary<Texture, Bounds?> byTex = new Dictionary<Texture, Bounds?>();
        private static readonly Dictionary<int, Bounds> byPawn = new Dictionary<int, Bounds>();

        public static void Clear()
        {
            byTex.Clear();
            byPawn.Clear();
        }

        public static bool TryGet(Pawn p, out Bounds bounds)
        {
            if (p != null && byPawn.TryGetValue(p.thingIDNumber, out bounds))
                return true;
            bounds = default;
            return false;
        }

        public static void Update(Pawn p)
        {
            Texture tex = p?.Drawer?.renderer?.BodyGraphic?.MatSouth?.mainTexture;
            if (tex == null)
                return;
            if (!byTex.TryGetValue(tex, out Bounds? b))
            {
                b = Measure(tex);
                byTex[tex] = b;
            }
            if (b.HasValue)
                byPawn[p.thingIDNumber] = b.Value;
        }

        private static Bounds? Measure(Texture tex)
        {
            RenderTexture rt = RenderTexture.GetTemporary(Res, Res, 0, RenderTextureFormat.ARGB32);
            RenderTexture prev = RenderTexture.active;
            Texture2D read = null;
            try
            {
                Graphics.Blit(tex, rt);
                RenderTexture.active = rt;
                read = new Texture2D(Res, Res, TextureFormat.ARGB32, false);
                read.ReadPixels(new Rect(0, 0, Res, Res), 0, 0);
                read.Apply();
                Color32[] px = read.GetPixels32();

                int minX = Res, maxX = -1, minY = Res, maxY = -1;
                for (int y = 0; y < Res; y++)
                {
                    int row = y * Res;
                    for (int x = 0; x < Res; x++)
                    {
                        if (px[row + x].a > 110)
                        {
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }
                }
                if (maxX < minX || maxY < minY)
                    return null;

                return new Bounds(
                    (minX / (float)Res) - 0.5f,
                    ((maxX + 1) / (float)Res) - 0.5f,
                    (minY / (float)Res) - 0.5f,
                    ((maxY + 1) / (float)Res) - 0.5f);
            }
            catch
            {
                return null;
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                if (read != null)
                    UnityEngine.Object.Destroy(read);
            }
        }
    }
}
