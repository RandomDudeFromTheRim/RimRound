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
        public CompPowerTrader PowerComp => powerComp ?? (powerComp = GetComp<CompPowerTrader>());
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
    // MODULE 1: High-Capacity Industrial Slurry Pump (500 nutrition tank + FoodNet link)
    // -------------------------------------------------------------------------
    public class Building_IndustrialSlurryPump : Building_FatteningRigModuleBase
    {
        public int pumpSpeedTier = 1; // 1 = 1x, 2 = 3x, 3 = 6x
        private CompRefuelable refuelComp;
        private bool pumpingNow;

        private const int PulseInterval = 60;
        private const float BaseNutritionPerPulse = 0.25f;

        public CompRefuelable RefuelComp => refuelComp ?? (refuelComp = GetComp<CompRefuelable>());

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
            float wantedPerPawn = BaseNutritionPerPulse * SpeedMultiplier;

            foreach (Building_FatteningPlatform platform in ActivePlatforms())
            {
                float ratio = 1.15f; // Rich industrial slurry concentration
                float available = DrawNutrition(wantedPerPawn, out float netRatio);
                if (available <= 0.001f)
                    break;
                if (netRatio > 0.05f)
                    ratio = netRatio;

                float consumed = platform.PumpNutrition(available, ratio, fromConstrictorBioRig: false);
                if (consumed > 0.001f)
                {
                    pumpingNow = true;
                    // Return any unused fraction back to our internal tank.
                    float leftover = available - consumed;
                    if (leftover > 0.001f && RefuelComp != null)
                        RefuelComp.Refuel(leftover);
                }
                else if (RefuelComp != null)
                {
                    RefuelComp.Refuel(available);
                }
            }
        }

        private float DrawNutrition(float requested, out float ratio)
        {
            ratio = 1.15f;

            // 1. Prefer internal high-capacity tank (500 nutrition).
            if (RefuelComp != null && RefuelComp.Fuel > 0.001f)
            {
                float take = Mathf.Min(requested, RefuelComp.Fuel);
                RefuelComp.ConsumeFuel(take);
                return take;
            }

            // 2. Fallback: pull directly from RimRound Food Network (legacy or Food Network v2).
            var access = FoodNetworkAccess.Current;
            if (access != null)
            {
                float drawn = access.DrawNutrition(this, requested);
                if (drawn > 0.0001f)
                {
                    ratio = 1.0f;
                    return drawn;
                }
            }

            return 0f;
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
                yield return g;

            string tierLabel = pumpSpeedTier == 1 ? "Normal (1x)" : (pumpSpeedTier == 2 ? "Heavy (3x)" : "Industrial (6x)");
            yield return new Command_Action
            {
                defaultLabel = $"Flow: {tierLabel}",
                defaultDesc = "Adjust pumping pressure into linked Fattening Platforms.",
                icon = Utilities.Resources.FILL_STOMACH_ICON,
                action = () =>
                {
                    pumpSpeedTier = (pumpSpeedTier % 3) + 1;
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
                }
            };
        }

        private bool IsLinkedToFoodPipe()
        {
            var trader = GetComp<RimRound.FeedingTube.Comps.FoodNetTrader_ThingComp>();
            if (trader?.FoodNet != null)
                return true;
            if (Map == null)
                return false;
            CellRect rect = this.OccupiedRect();
            foreach (IntVec3 cell in rect)
            {
                if (HasOtherFoodTransmitterAt(cell))
                    return true;
                for (int d = 0; d < 4; d++)
                {
                    IntVec3 adj = cell + GenAdj.CardinalDirections[d];
                    if (!rect.Contains(adj) && HasOtherFoodTransmitterAt(adj))
                        return true;
                }
            }
            return false;
        }

        private bool HasOtherFoodTransmitterAt(IntVec3 cell)
        {
            if (!cell.InBounds(Map))
                return false;
            List<Thing> list = Map.thingGrid.ThingsListAtFast(cell);
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != this && list[i].TryGetComp<RimRound.FeedingTube.Comps.FoodTransmitter_ThingComp>() != null)
                    return true;
            }
            return false;
        }

        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder(base.GetInspectString());
            if (sb.Length > 0) sb.AppendLine();
            sb.Append($"Pump throughput: {SpeedMultiplier:F0}x ({BaseNutritionPerPulse * SpeedMultiplier:F2} nut/sec) | Linked platforms: {LinkedBuildings?.Count ?? 0}");
            sb.AppendLine();
            sb.Append(IsLinkedToFoodPipe() ? "Food pipe: Connected" : "Food pipe: Not connected (internal tank only)");
            return sb.ToString();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref pumpSpeedTier, "pumpSpeedTier", 1);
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
                bool contaminated = IsContaminated(held);
                if (contaminated)
                    storedWeirdMilk = Mathf.Min(MaxTankUnits - storedNormalMilk, storedWeirdMilk + harvested);
                else
                    storedNormalMilk = Mathf.Min(MaxTankUnits - storedWeirdMilk, storedNormalMilk + harvested);
            }

            if (autoEject && (storedNormalMilk >= 15f || storedWeirdMilk >= 15f))
                EjectMilk();
        }

        private static bool IsContaminated(Pawn pawn)
        {
            Hediff exp = pawn.health.hediffSet.GetFirstHediffOfDef(Defs.HediffDefOf.RR_GluttoniumExposure);
            if (exp != null && exp.Severity >= 0.05f)
                return true;
            Hediff meld = pawn.health.hediffSet.GetFirstHediffOfDef(Defs.HediffDefOf.RR_MeldOvergrowth);
            return meld != null && meld.Severity >= 0.1f;
        }

        private static float TrySiphonMilkFrom(Pawn pawn)
        {
            float weightBonus = 1f;
            Hediff weight = pawn.WeightHediff();
            if (weight != null)
            {
                float mult = GlobalSettings.milkMultiplierForWeight.threshold;
                float maxMult = GlobalSettings.maxMilkMultiplier.threshold;
                weightBonus = Mathf.Clamp(1f + weight.Severity * 3f * mult, 1f, Mathf.Max(1f, maxMult));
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
                float consumed = platform.PumpNutrition(0.55f * potency, 1.6f, fromConstrictorBioRig: true);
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
