using HarmonyLib;
using RimRound.Comps;
using RimRound.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace RimRound.FatteningRig
{
    public enum IFPModuleId : byte
    {
        PrecisionSlurryRegulator = 0,
        AdaptiveHydraulicFrame = 1,
        MetabolicAccelerator = 2,
        ParenteralSalineBypass = 3,
        IntegratedBioscanner = 4,
        AutomatedMaintenance = 5,
        SmartController = 6,
        AnomalousInterface = 7,
        SpacerChassisRetrofit = 8,
        PharmaInfusionBus = 9,
        DairyVacuumExtractor = 10,
        CaloriumExtractionUnit = 11,
        BioHarvestingArm = 12
    }

    public enum IFPChassisTier : byte
    {
        Mk1 = 1,
        Mk2 = 2,
        Mk3 = 3
    }

    /// <summary>
    /// Attaches a Console-only Complex R&amp;D unlock gate to any BuildableDef/ThingDef
    /// so Tier I–III Complex buildings stay out of the vanilla RimRound Research tab
    /// (Rimatomics-style!) while locking cleanly in Architect menus until researched
    /// inside the 5x2 Metabolic Control Console.
    /// </summary>
    public class DefModExtension_ComplexTechReq : DefModExtension
    {
        public string techId;
        public string techLabel;
    }

    [HarmonyPatch(typeof(BuildableDef), nameof(BuildableDef.IsResearchFinished), MethodType.Getter)]
    public static class Patch_BuildableDef_ComplexTechReq
    {
        public static void Postfix(BuildableDef __instance, ref bool __result)
        {
            if (!__result || __instance == null || DebugSettings.godMode)
                return;
            DefModExtension_ComplexTechReq ext = __instance.GetModExtension<DefModExtension_ComplexTechReq>();
            if (ext != null && !string.IsNullOrEmpty(ext.techId))
            {
                if (!GameComponent_IFPResearch.IsTechUnlocked(ext.techId))
                    __result = false;
            }
        }
    }

    public sealed class IFPModuleSpec
    {
        public readonly IFPModuleId Id;
        public readonly string Key;
        public readonly string Label;
        public readonly string Branch;
        public readonly int Tier;
        public readonly string RequiredResearchDefName;
        public readonly string ShortSummary;
        public readonly string DetailedEffect;
        public readonly int SteelCost;
        public readonly int PlasteelCost;
        public readonly int IndustrialCompCost;
        public readonly int SpacerCompCost;
        public readonly int BioferriteCost;
        public readonly int WorkAmount;
        public readonly IFPModuleId? PrerequisiteModule;
        public readonly bool RequiresFeederOrResearch;

        public IFPModuleSpec(
            IFPModuleId id,
            string key,
            string label,
            string branch,
            int tier,
            string researchDefName,
            string shortSummary,
            string detailedEffect,
            int steel,
            int plasteel,
            int indComp,
            int spacerComp,
            int bioferrite,
            int workAmount,
            IFPModuleId? prereq = null,
            bool requiresFeederOrResearch = false)
        {
            Id = id;
            Key = key;
            Label = label;
            Branch = branch;
            Tier = tier;
            RequiredResearchDefName = researchDefName;
            ShortSummary = shortSummary;
            DetailedEffect = detailedEffect;
            SteelCost = steel;
            PlasteelCost = plasteel;
            IndustrialCompCost = indComp;
            SpacerCompCost = spacerComp;
            BioferriteCost = bioferrite;
            WorkAmount = workAmount;
            PrerequisiteModule = prereq;
            RequiresFeederOrResearch = requiresFeederOrResearch;
        }

        public bool IsResearchUnlocked()
        {
            if (string.IsNullOrEmpty(RequiredResearchDefName))
                return true;
            return GameComponent_IFPResearch.IsTechUnlocked(RequiredResearchDefName);
        }

        public string CostSummary(float costMultiplier = 1f)
        {
            List<string> parts = new List<string>();
            int steel = Mathf.Max(0, Mathf.RoundToInt(SteelCost * costMultiplier));
            int plast = Mathf.Max(0, Mathf.RoundToInt(PlasteelCost * costMultiplier));
            int ind = Mathf.Max(0, Mathf.RoundToInt(IndustrialCompCost * costMultiplier));
            int spc = Mathf.Max(0, Mathf.RoundToInt(SpacerCompCost * costMultiplier));
            int bio = Mathf.Max(0, Mathf.RoundToInt(BioferriteCost * costMultiplier));
            if (steel > 0) parts.Add($"{steel} Steel");
            if (plast > 0) parts.Add($"{plast} Plasteel");
            if (ind > 0) parts.Add($"{ind} Comp");
            if (spc > 0) parts.Add($"{spc} Adv.Comp");
            if (bio > 0 && ModsConfig.AnomalyActive) parts.Add($"{bio} Bioferrite");
            return string.Join(", ", parts);
        }

        public List<ThingDefCountClass> GetRequiredIngredients(float costMultiplier = 1f)
        {
            List<ThingDefCountClass> list = new List<ThingDefCountClass>();
            int steel = Mathf.Max(0, Mathf.RoundToInt(SteelCost * costMultiplier));
            int plast = Mathf.Max(0, Mathf.RoundToInt(PlasteelCost * costMultiplier));
            int ind = Mathf.Max(0, Mathf.RoundToInt(IndustrialCompCost * costMultiplier));
            int spc = Mathf.Max(0, Mathf.RoundToInt(SpacerCompCost * costMultiplier));
            int bio = Mathf.Max(0, Mathf.RoundToInt(BioferriteCost * costMultiplier));

            if (steel > 0) list.Add(new ThingDefCountClass(ThingDefOf.Steel, steel));
            if (plast > 0) list.Add(new ThingDefCountClass(ThingDefOf.Plasteel, plast));
            if (ind > 0) list.Add(new ThingDefCountClass(ThingDefOf.ComponentIndustrial, ind));
            if (spc > 0) list.Add(new ThingDefCountClass(ThingDefOf.ComponentSpacer, spc));
            if (bio > 0 && ModsConfig.AnomalyActive)
            {
                ThingDef bioDef = DefDatabase<ThingDef>.GetNamedSilentFail("Bioferrite");
                if (bioDef != null)
                    list.Add(new ThingDefCountClass(bioDef, bio));
            }
            return list;
        }
    }

    public static class IFPUpgradeCatalog
    {
        public static readonly IFPModuleSpec[] All = new[]
        {
            new IFPModuleSpec(
                IFPModuleId.AdaptiveHydraulicFrame, "AdaptiveHydraulicFrame", "Adaptive Hydraulic Frame", "Hydraulics", 1,
                "RR_Research_IFP_Hydraulics",
                "Snug expanding cradle up to 4.2x for massive bodies",
                "Expands frame snugly up to 4.2x for Titanic/Gelatinous/modded giant bodies, +35% occupant comfort, -30% structural strain on Enormous+ occupants, adds heavy corner hydraulic ram housings.",
                steel: 50, plasteel: 0, indComp: 2, spacerComp: 0, bioferrite: 0, workAmount: 360),

            new IFPModuleSpec(
                IFPModuleId.DairyVacuumExtractor, "DairyVacuumExtractor", "Integrated Dairy Vacuum Extractor", "Hydraulics", 1,
                "RR_Research_IFP_Hydraulics",
                "Harvests milk straight into Dairy / FoodNet pipes",
                "Installs a sanitary integrated milking harness directly on this IFP bay (supports Biotech & Lactation Expansion). Routes milk straight into connected Dairy Pipes, loops back into FoodNet slurry, or bottles Milk/Chocolate Milk/Honey-Gluttonium Cream automatically. +20% to +40% yield when combined with Hydro-Gel Distension!",
                steel: 40, plasteel: 0, indComp: 2, spacerComp: 0, bioferrite: 0, workAmount: 320),

            new IFPModuleSpec(
                IFPModuleId.AutomatedMaintenance, "AutomatedMaintenance", "Automated Maintenance Bus", "Hydraulics", 2,
                "RR_Research_IFP_AdaptiveFrame",
                "Self-lubricating frame, filth clearing & strain damping",
                "Installs an articulating corner maintenance scrubber arm: cuts breakdown rate in half, automatically cleans nearby filth/hydro-gel/vomit, and adds +15% passive structural strain relief.",
                steel: 45, plasteel: 0, indComp: 2, spacerComp: 0, bioferrite: 0, workAmount: 400,
                prereq: IFPModuleId.AdaptiveHydraulicFrame),

            new IFPModuleSpec(
                IFPModuleId.PrecisionSlurryRegulator, "PrecisionSlurryRegulator", "Precision Slurry Regulator", "Metabolism", 1,
                "RR_Research_IFP_Metabolism",
                "Preserves true distilled FoodNet density",
                "Bolts a brass pressure regulator drum and live gauge onto the feed rim — eliminates slurry dilution, preserves full distilled FoodNet density (down to 0.05 L/nut), and increases pump flow +40%.",
                steel: 35, plasteel: 0, indComp: 1, spacerComp: 0, bioferrite: 0, workAmount: 300),

            new IFPModuleSpec(
                IFPModuleId.MetabolicAccelerator, "MetabolicAccelerator", "Metabolic Accelerator", "Metabolism", 1,
                "RR_Research_IFP_Metabolism",
                "Overclocks digestion & stomach elasticity",
                "Mounts lateral warming & metabolic stimulation coils along the bay rails: +100% occupant digestion rate (2.25x base) and +75% stomach stretch elasticity while hooked to the platform.",
                steel: 45, plasteel: 0, indComp: 2, spacerComp: 0, bioferrite: 0, workAmount: 360),

            new IFPModuleSpec(
                IFPModuleId.ParenteralSalineBypass, "ParenteralSalineBypass", "Saline Bypass & Nutrient Recovery", "Metabolism", 2,
                "RR_Research_IFP_AdvancedDigestion",
                "Direct rapid adipose bypass + 35% higher efficiency",
                "Bolts twin pressurized IV bypass canisters onto the east manifold: converts 35% of pumped nutrition directly into rapid weight gain bypassing stomach volume, adds +125% digestion speed, +35% weight conversion efficiency, +30% Hydro-Gel throughput, and reduces slurry usage by 25%.",
                steel: 55, plasteel: 10, indComp: 3, spacerComp: 0, bioferrite: 0, workAmount: 480,
                prereq: IFPModuleId.MetabolicAccelerator),

            new IFPModuleSpec(
                IFPModuleId.CaloriumExtractionUnit, "CaloriumExtractionUnit", "Reverse Calorium Extraction Unit", "Metabolism", 2,
                "RR_Research_IFP_AdvancedDigestion",
                "Reverse-mode adipose drain -> Liquid Calorium / 4x FoodNet",
                "Installs a reversible copper liposuction manifold on this IFP bay. Toggle 'Extract Calorium' mode to pump excess adipose mass OUT of occupants into 4x-density FoodNet slurry or bottled Liquid Calorium flasks (inflicting stacking Calorically Drained with rebound cravings).",
                steel: 55, plasteel: 10, indComp: 3, spacerComp: 0, bioferrite: 0, workAmount: 460,
                prereq: IFPModuleId.PrecisionSlurryRegulator),

            new IFPModuleSpec(
                IFPModuleId.BioHarvestingArm, "BioHarvestingArm", "Automated Bio-Excision Arm", "Metabolism", 2,
                "RR_Research_IFP_AdvancedDigestion",
                "Auto-harvests adipose/neutroamine growths + Pharma life-support",
                "Questionable-ethics surgical manipulator bolted to the south-east cradle rail. Automatically excises mature Adipose Growth Catalyst & Lipid-Neutroamine Gland sacs (plus War Crimes Expanded 2 growths if installed!) into racial meat, leather, tallow, Prime Marbled Cuts, or Neutroamine. While linked to an active Pharma Manifold, suppresses chemical organ wear so subjects stay stable long-term.",
                steel: 55, plasteel: 15, indComp: 3, spacerComp: 0, bioferrite: 0, workAmount: 480,
                prereq: IFPModuleId.PharmaInfusionBus),

            new IFPModuleSpec(
                IFPModuleId.PharmaInfusionBus, "PharmaInfusionBus", "Precision Pharma Infusion Bus", "Metabolism", 1,
                "RR_Research_IFP_Metabolism",
                "Micro-dosing IV bus (-50% drug use, +comfort & +15% gel flow)",
                "Installs a 3-cartridge micro-dosing IV manifold on this bay: cuts Central Pharma Manifold drug consumption in half, boosts occupant comfort +15%, stabilization +20%, and Hydro-Gel Synthesizer flow +15%.",
                steel: 45, plasteel: 0, indComp: 2, spacerComp: 0, bioferrite: 0, workAmount: 380,
                prereq: IFPModuleId.MetabolicAccelerator),

            new IFPModuleSpec(
                IFPModuleId.IntegratedBioscanner, "IntegratedBioscanner", "Integrated Bioscanner", "Monitoring", 1,
                "RR_Research_IFP_Monitoring",
                "Live physiological telemetry & +35% IFP data",
                "Mounts an overhead laser bioscanner arc: unlocks real-time gain rate (kg/hr), digestion throughput, density ratio, and conditioning telemetry in the IFP tab; boosts Experimental Data output by +35%.",
                steel: 35, plasteel: 0, indComp: 2, spacerComp: 0, bioferrite: 0, workAmount: 320),

            new IFPModuleSpec(
                IFPModuleId.SmartController, "SmartController", "Smart Dietary Controller", "Monitoring", 2,
                "RR_Research_IFP_SmartController",
                "Custom fullness target, weight cap & auto-throttle",
                "Installs a dedicated bezel logic controller: unlocks programmable fullness % slider (30%–150%), auto-pause/auto-eject at a target mass (kg/lb), automatic strain-guard throttling, and Hydro-Gel Surge blowout protection (auto-caps at 92%).",
                steel: 40, plasteel: 0, indComp: 3, spacerComp: 0, bioferrite: 0, workAmount: 420,
                prereq: IFPModuleId.IntegratedBioscanner),

            new IFPModuleSpec(
                IFPModuleId.AnomalousInterface, "AnomalousInterface", "Anomalous Bio-Interface", "Monitoring", 2,
                "RR_Research_IFP_Monitoring",
                "Supercharges Constrictor rigs & stress calibration",
                "Bolts dark bioferrite resonance nodes onto the frame: boosts linked Gorge Constrictor Bio-Rig output +75%, imparts gluttonium-stretch resilience (+1 burst tier), and boosts experimental incident insights by +40%.",
                steel: 35, plasteel: 0, indComp: 2, spacerComp: 0, bioferrite: 15, workAmount: 400),

            new IFPModuleSpec(
                IFPModuleId.SpacerChassisRetrofit, "SpacerChassisRetrofit", "Spacer-Grade Mk III Retrofit", "Capstone", 3,
                "RR_Research_IFP_SpacerGrade",
                "Full illuminated Spacer Mk III integrated chassis",
                "Upgrades platform chassis to Spacer Mk III: integrated glowing Flux pylons, Flux Overdrive intake port, hydraulic side columns, +25% to digestion, conversion efficiency, comfort, and experimental data, and eliminates mechanical breakdowns. Requires a Metabolic Technician (when Ideology active).",
                steel: 75, plasteel: 25, indComp: 3, spacerComp: 1, bioferrite: 0, workAmount: 680,
                prereq: null, requiresFeederOrResearch: true)
        };

        public static IFPModuleSpec Get(IFPModuleId id)
        {
            for (int i = 0; i < All.Length; i++)
                if (All[i].Id == id)
                    return All[i];
            return null;
        }

        public static IFPModuleSpec GetByKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            for (int i = 0; i < All.Length; i++)
                if (All[i].Key == key)
                    return All[i];
            return null;
        }
    }

    public sealed class IFPTechNodeInfo
    {
        public readonly string DefName;
        public readonly string ShortLabel;
        public readonly string Subtitle;
        public readonly int Tier;
        public readonly int Column; // 0 = Hydraulics, 1 = Metabolism/Center, 2 = Monitoring, 3 = Side/Flux
        public readonly float BaseResearchCost;
        public readonly float DataToUnlockDirectly;
        public readonly bool IsVanillaResearchProject;
        public readonly string[] Prerequisites;
        public readonly string Description;

        public IFPTechNodeInfo(
            string defName,
            string shortLabel,
            string subtitle,
            int tier,
            int column,
            float baseResearchCost,
            float dataCost,
            bool isVanillaResearchProject,
            string[] prerequisites,
            string description)
        {
            DefName = defName;
            ShortLabel = shortLabel;
            Subtitle = subtitle;
            Tier = tier;
            Column = column;
            BaseResearchCost = baseResearchCost;
            DataToUnlockDirectly = dataCost;
            IsVanillaResearchProject = isVanillaResearchProject;
            Prerequisites = prerequisites ?? Array.Empty<string>();
            Description = description;
        }
    }

    /// <summary>
    /// Colony-wide Complex R&amp;D Manager &amp; IFP Experimental Data Bank (Rimatomics-style!).
    /// Keeps all 8 tiered Complex R&amp;D technologies cleanly OUT of the vanilla RimRound Research tab
    /// so players research them exclusively at the 5x2 Metabolic Control Console (in parallel with
    /// normal colony research!) and/or boost them instantly using live Metabolic Data.
    /// </summary>
    public class GameComponent_IFPResearch : GameComponent
    {
        public float experimentalData;
        public int completedSessions;
        public int milestonesLogged;
        public int incidentReports;
        public int nextUnitSerial = 1;
        public string activeComplexTechId;
        public Dictionary<string, float> complexTechProgress = new Dictionary<string, float>();
        public HashSet<string> unlockedComplexTechs = new HashSet<string>();
        public List<string> recentLogs = new List<string>();
        private HashSet<string> loggedMilestones = new HashSet<string>();
        private Dictionary<int, int> incidentCountByPawn = new Dictionary<int, int>();
        public HashSet<int> stressTestPayoutTiersUsed = new HashSet<int>();
        public float recentDataRatePerHour = 0f;
        private float dataAccumThisHour = 0f;
        private int lastRateSampleTick = 0;

        public static readonly IFPTechNodeInfo[] TechTreeNodes = new[]
        {
            new IFPTechNodeInfo(
                "RR_Research_IndustrialFatteningRig", "Industrial platform", "Base (Hi-Tech Bench)", 0, 1, 1000f, 0f, true,
                new[] { "RR_Research_AutoFeeder" },
                "Unlocked on a vanilla Hi-Tech Research Bench. Provides the 5x2 Metabolic Control Console, 3x3 IFP Mk I, 1x1 Inline Slurry Pump, and Refrigerated Dairy Tanks."),
            new IFPTechNodeInfo(
                "RR_Research_IFP_Hydraulics", "Hydraulics", "Tier I", 1, 0, 3600f, 360f, false,
                new[] { "RR_Research_IndustrialFatteningRig" },
                "Unlocks the Adaptive Hydraulic Frame (snug expanding support up to 4.2x + Mk II chassis) and Integrated Dairy Vacuum Extractor module."),
            new IFPTechNodeInfo(
                "RR_Research_IFP_Metabolism", "Metabolism & Pharma", "Tier I", 1, 1, 3600f, 360f, false,
                new[] { "RR_Research_IndustrialFatteningRig" },
                "Unlocks Central Pharma Manifold, 2x2 Piped Hydro-Gel Synthesizer, Stabilizer & Gel IV Lines, Precision Slurry Regulator, Metabolic Accelerator, and Pharma Infusion Bus."),
            new IFPTechNodeInfo(
                "RR_Research_IFP_Monitoring", "Monitoring", "Tier I", 1, 2, 3600f, 360f, false,
                new[] { "RR_Research_IndustrialFatteningRig" },
                "Unlocks Integrated Bioscanner (real-time kg/hr telemetry & +35% Metabolic Data) and Anomalous Bio-Interface modules."),
            new IFPTechNodeInfo(
                "RR_Research_IFP_AdaptiveFrame", "Adaptive frame", "Tier II", 2, 0, 6500f, 650f, false,
                new[] { "RR_Research_IFP_Hydraulics" },
                "Unlocks Automated Maintenance Bus (halves breakdowns, auto-cleans filth, +15% passive strain relief)."),
            new IFPTechNodeInfo(
                "RR_Research_IFP_AdvancedDigestion", "Advanced digestion", "Tier II", 2, 1, 6500f, 650f, false,
                new[] { "RR_Research_IFP_Metabolism" },
                "Unlocks Parenteral Saline Bypass & Nutrient Recovery, Reverse Calorium Extraction, Automated Bio-Excision Arm, questionable-ethics Adipose Catalyst & Neutroamine Gland implants, and Tier II Gastric Relaxant Pharma protocols."),
            new IFPTechNodeInfo(
                "RR_Research_IFP_SmartController", "Smart controller", "Tier II", 2, 2, 6500f, 650f, false,
                new[] { "RR_Research_IFP_Monitoring" },
                "Unlocks Telemetry Server Racks (+0.75x Data, +20% Console R&D speed) and Smart Dietary Controller (auto-eject, strain guard & Surge blowout protection)."),
            new IFPTechNodeInfo(
                "RR_Research_IFP_SpacerGrade", "Spacer-grade IFP", "Tier III • Integrated", 3, 1, 12000f, 1200f, false,
                new[] { "RR_Research_IFP_AdaptiveFrame", "RR_Research_IFP_AdvancedDigestion", "RR_Research_IFP_SmartController" },
                "Unlocks Spacer-Grade Mk III Chassis Retrofit, Tier III Hyper-Stretch Luciferium Pharma protocols, and Anomaly Bioferrite Void-Flux plumbing.")
        };

        public static readonly IFPTechNodeInfo[] SideTechNodes = new[]
        {
            new IFPTechNodeInfo(
                "RR_Research_IFP_WeaponizedFlux", "Flux logistics & weaponry", "Complex Flux • Spacer", 1, 3, 4500f, 450f, false,
                new[] { "RR_Research_IndustrialFatteningRig", "RR_Research_Glutonium" },
                "Unlocks Lead-Lined Flux Conduits, Flux Siphons, Flux Accumulators, Emergency Exhaust Stacks, Flux Food Irradiators, Killbox Flux Vents, and Flux Beam Emitters."),
            new IFPTechNodeInfo(
                "RR_Research_GluttoniumReactor", "Gluttonium flux reactor", "Standalone Core • Spacer", 2, 3, 4000f, 400f, true,
                new[] { "RR_Research_Glutonium" },
                "Standalone RimRound Gluttonium Flux Reactor (only used when Dubs Rimatomics is NOT installed).")
        };

        public GameComponent_IFPResearch(Game game) { }

        public static GameComponent_IFPResearch Instance => Current.Game?.GetComponent<GameComponent_IFPResearch>();

        public static IFPTechNodeInfo FindNode(string techId)
        {
            if (string.IsNullOrEmpty(techId)) return null;
            for (int i = 0; i < TechTreeNodes.Length; i++)
                if (TechTreeNodes[i].DefName == techId)
                    return TechTreeNodes[i];
            for (int i = 0; i < SideTechNodes.Length; i++)
                if (SideTechNodes[i].DefName == techId)
                    return SideTechNodes[i];
            return null;
        }

        public static bool IsTechUnlocked(string techId)
        {
            if (string.IsNullOrEmpty(techId))
                return true;

            IFPTechNodeInfo node = FindNode(techId);
            if (node != null && !node.IsVanillaResearchProject)
            {
                GameComponent_IFPResearch inst = Instance;
                return inst != null && inst.unlockedComplexTechs != null && inst.unlockedComplexTechs.Contains(techId);
            }

            ResearchProjectDef rp = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(techId);
            if (rp == null)
            {
                Log.WarningOnce($"[RimRound] Unknown research or complex tech ID '{techId}' checked in GameComponent_IFPResearch.IsTechUnlocked; treating as locked.", techId.GetHashCode() ^ 0x51F2A7);
                return false;
            }
            return rp.IsFinished;
        }

        public static bool ArePrerequisitesMet(string techId)
        {
            IFPTechNodeInfo node = FindNode(techId);
            if (node == null)
            {
                ResearchProjectDef rp = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(techId);
                return rp != null && rp.PrerequisitesCompleted;
            }
            if (node.IsVanillaResearchProject)
            {
                ResearchProjectDef rp = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(techId);
                return rp != null && rp.PrerequisitesCompleted;
            }
            for (int i = 0; i < node.Prerequisites.Length; i++)
            {
                if (!IsTechUnlocked(node.Prerequisites[i]))
                    return false;
            }
            return true;
        }

        public static string GetTechLabel(string techId)
        {
            IFPTechNodeInfo node = FindNode(techId);
            if (node != null) return node.ShortLabel;
            ResearchProjectDef rp = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(techId);
            return rp != null ? rp.LabelCap.ToString() : techId;
        }

        public float GetTechProgress(string techId)
        {
            IFPTechNodeInfo node = FindNode(techId);
            if (node == null) return 0f;
            if (node.IsVanillaResearchProject)
            {
                ResearchProjectDef rp = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(techId);
                return rp != null ? rp.ProgressApparent : 0f;
            }
            if (unlockedComplexTechs.Contains(techId))
                return node.BaseResearchCost;
            return complexTechProgress.TryGetValue(techId, out float v) ? v : 0f;
        }

        public float GetTechProgressPercent(string techId)
        {
            IFPTechNodeInfo node = FindNode(techId);
            if (node == null) return 0f;
            if (node.IsVanillaResearchProject)
            {
                ResearchProjectDef rp = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(techId);
                return rp != null ? rp.ProgressPercent : 0f;
            }
            if (unlockedComplexTechs.Contains(techId))
                return 1f;
            return Mathf.Clamp01(GetTechProgress(techId) / Mathf.Max(1f, node.BaseResearchCost));
        }

        public IFPTechNodeInfo ActiveComplexTech
        {
            get
            {
                if (string.IsNullOrEmpty(activeComplexTechId))
                    return null;
                IFPTechNodeInfo node = FindNode(activeComplexTechId);
                if (node == null || node.IsVanillaResearchProject || IsTechUnlocked(node.DefName) || !ArePrerequisitesMet(node.DefName))
                {
                    activeComplexTechId = null;
                    return null;
                }
                return node;
            }
        }

        public bool SetActiveComplexTech(string techId)
        {
            IFPTechNodeInfo node = FindNode(techId);
            if (node == null || node.IsVanillaResearchProject || IsTechUnlocked(techId) || !ArePrerequisitesMet(techId))
                return false;
            activeComplexTechId = techId;
            return true;
        }

        public void AddBenchResearchProgress(string techId, float points, Pawn researcher)
        {
            if (points <= 0f || string.IsNullOrEmpty(techId))
                return;
            IFPTechNodeInfo node = FindNode(techId);
            if (node == null || node.IsVanillaResearchProject || unlockedComplexTechs.Contains(techId))
                return;

            float cur = complexTechProgress.TryGetValue(techId, out float v) ? v : 0f;
            cur += points;
            if (cur >= node.BaseResearchCost)
            {
                CompleteComplexTech(node, researcher != null ? $"Researched by {researcher.LabelShortCap} at the Metabolic Control Console." : "Completed via Complex R&D.");
            }
            else
            {
                complexTechProgress[techId] = cur;
            }
        }

        public void DevFinishTech(string techId)
        {
            IFPTechNodeInfo node = FindNode(techId);
            if (node == null) return;
            if (node.IsVanillaResearchProject)
            {
                ResearchProjectDef rp = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(techId);
                if (rp != null && !rp.IsFinished)
                    Find.ResearchManager?.FinishProject(rp, doCompletionDialog: false, researcher: null, doCompletionLetter: false);
                return;
            }
            CompleteComplexTech(node, "Unlocked via Dev Mode.");
        }

        private void CompleteComplexTech(IFPTechNodeInfo node, string how)
        {
            if (node == null) return;
            unlockedComplexTechs.Add(node.DefName);
            complexTechProgress[node.DefName] = node.BaseResearchCost;
            if (activeComplexTechId == node.DefName)
                activeComplexTechId = null;

            Find.LetterStack?.ReceiveLetter(
                $"Complex R&D Complete: {node.ShortLabel}",
                $"{how}\n\n{node.Description}",
                LetterDefOf.PositiveEvent);
            Messages.Message($"Complex R&D unlocked: {node.ShortLabel}!", MessageTypeDefOf.PositiveEvent);
        }

        public int AllocateUnitSerial() => nextUnitSerial++;

        public void AddData(float amount, string logEntry, bool notify = false)
        {
            if (amount <= 0f)
                return;

            // Feeder ideoligion bonus: +25% experimental data from IFP operations.
            if (FeederIdeologyUtility.ColonyHasFeederMeme())
                amount *= 1.25f;

            experimentalData += amount;
            dataAccumThisHour += amount;
            int now = Find.TickManager?.TicksGame ?? 0;
            if (now - lastRateSampleTick >= 1250)
            {
                float hours = Mathf.Max(0.1f, (now - lastRateSampleTick) / 2500f);
                recentDataRatePerHour = Mathf.Lerp(recentDataRatePerHour, dataAccumThisHour / hours, 0.5f);
                dataAccumThisHour = 0f;
                lastRateSampleTick = now;
            }
            if (!string.IsNullOrEmpty(logEntry))
            {
                string stamp = $"Day {GenDate.DaysPassed}: {logEntry} (+{amount:F1} data)";
                recentLogs.Insert(0, stamp);
                if (recentLogs.Count > 24)
                    recentLogs.RemoveAt(recentLogs.Count - 1);
            }
            if (notify && !string.IsNullOrEmpty(logEntry))
            {
                Messages.Message($"[IFP Data +{amount:F0}] {logEntry}", MessageTypeDefOf.PositiveEvent, historical: false);
            }
        }

        public bool RecordMilestoneOnce(Pawn pawn, string stageKey, float baseData, float platformDataMult)
        {
            if (pawn == null || string.IsNullOrEmpty(stageKey))
                return false;
            string id = $"{pawn.thingIDNumber}:{stageKey}";
            if (loggedMilestones.Contains(id))
                return false;

            loggedMilestones.Add(id);
            milestonesLogged++;
            AddData(baseData * platformDataMult, $"{pawn.LabelShort} reached {stageKey} on IFP", notify: true);
            return true;
        }

        public void RecordCompletedSession(Pawn pawn, float gainedKg, float platformDataMult)
        {
            if (pawn == null || gainedKg < 15f)
                return;
            completedSessions++;
            float data = Mathf.Clamp(2f + gainedKg * 0.08f, 2f, 12f) * platformDataMult;
            AddData(data, $"Completed IFP session for {pawn.LabelShort} (+{gainedKg:F1} kg)", notify: false);
        }

        public float AddTelemetryData(float baseMassGained, float strainFactor, float operatorFactor, float hardwareMult, float moduleMult, string logEntry = null, bool notify = false)
        {
            if (baseMassGained <= 0f)
                return 0f;
            float amount = baseMassGained * Mathf.Max(0.25f, strainFactor) * Mathf.Max(0.5f, operatorFactor) * Mathf.Max(1f, hardwareMult) * Mathf.Max(1f, moduleMult);
            AddData(amount, logEntry, notify);
            return amount;
        }

        public bool RecordRareSubjectOnce(Pawn pawn, float totalMult)
        {
            if (pawn == null)
                return false;
            string rareTag = null;
            if (ModsConfig.AnomalyActive && (pawn.IsMutant || pawn.IsGhoul || (RimWorld.HediffDefOf.VoidTouched != null && pawn.health?.hediffSet?.HasHediff(RimWorld.HediffDefOf.VoidTouched) == true)))
                rareTag = $"AnomalySubject:{pawn.kindDef?.defName ?? pawn.def.defName}";
            else if (ModsConfig.BiotechActive && pawn.genes?.Xenotype != null && pawn.genes.Xenotype != XenotypeDefOf.Baseliner)
                rareTag = $"Xenotype:{pawn.genes.Xenotype.defName}";

            if (string.IsNullOrEmpty(rareTag) || loggedMilestones.Contains(rareTag))
                return false;

            loggedMilestones.Add(rareTag);
            milestonesLogged++;
            AddData(12f * totalMult, $"First-time physiology study: {rareTag.Replace(':', ' ')} ({pawn.LabelShort})", notify: true);
            return true;
        }

        public int GetCurrentActiveTechTier()
        {
            for (int tier = 1; tier <= 3; tier++)
            {
                for (int i = 0; i < TechTreeNodes.Length; i++)
                {
                    if (TechTreeNodes[i].Tier != tier)
                        continue;
                    if (!IsTechUnlocked(TechTreeNodes[i].DefName))
                        return tier;
                }
            }
            return 3;
        }

        public float GetTierReferenceDataCost(int tier)
        {
            switch (tier)
            {
                case 1: return 360f;
                case 2: return 650f;
                default: return 1200f;
            }
        }

        public bool IsStressTestTierPayoutAvailable(int tier) =>
            stressTestPayoutTiersUsed == null || !stressTestPayoutTiersUsed.Contains(tier);

        public void RecordIncident(Pawn pawn, bool fatalBurst, float platformDataMult, bool isStressTest = false)
        {
            if (pawn == null)
                return;
            incidentReports++;
            int prev = incidentCountByPawn.TryGetValue(pawn.thingIDNumber, out int c) ? c : 0;
            incidentCountByPawn[pawn.thingIDNumber] = prev + 1;

            int activeTier = GetCurrentActiveTechTier();
            float tierCost = GetTierReferenceDataCost(activeTier);

            if (fatalBurst && isStressTest)
            {
                if (stressTestPayoutTiersUsed == null)
                    stressTestPayoutTiersUsed = new HashSet<int>();

                if (!stressTestPayoutTiersUsed.Contains(activeTier))
                {
                    stressTestPayoutTiersUsed.Add(activeTier);
                    float spike = tierCost * 0.25f * Mathf.Clamp(platformDataMult, 1f, 1.5f);
                    AddData(spike, $"CRITICAL FAILURE TELEMETRY (Tier {activeTier} Stress-Test): {pawn.LabelShort}", notify: true);
                    return;
                }
                else
                {
                    float minor = tierCost * 0.04f;
                    AddData(minor, $"Repeat Tier {activeTier} Stress-Test log (cap reached): {pawn.LabelShort}", notify: true);
                    return;
                }
            }

            float dim = 1f / (1f + prev * 0.75f);
            float baseAmt = fatalBurst ? (tierCost * 0.08f) : (tierCost * 0.05f);
            float gained = baseAmt * dim * Mathf.Clamp(platformDataMult, 1f, 1.8f);
            string kind = fatalBurst ? "Terminal rupture incident" : "Rupture telemetry incident";
            AddData(gained, $"{kind}: {pawn.LabelShort}", notify: true);
        }

        public static float PointsPerMetabolicData => FeederIdeologyUtility.ColonyHasFeederMeme() ? 12f : 10f;

        public bool CanInvestIntoTech(string techId, out string reason)
        {
            reason = null;
            IFPTechNodeInfo node = FindNode(techId);
            if (node == null)
            {
                reason = "Unknown technology.";
                return false;
            }
            if (IsTechUnlocked(techId))
            {
                reason = "Already researched.";
                return false;
            }
            if (!ArePrerequisitesMet(techId))
            {
                reason = "Complete prerequisite tier first.";
                return false;
            }

            float remainingRp = node.IsVanillaResearchProject
                ? ((DefDatabase<ResearchProjectDef>.GetNamedSilentFail(techId)?.CostApparent ?? node.BaseResearchCost)
                    - (DefDatabase<ResearchProjectDef>.GetNamedSilentFail(techId)?.ProgressApparent ?? 0f))
                : Mathf.Max(0f, node.BaseResearchCost - GetTechProgress(techId));
            float minRequired = Mathf.Min(10f, Mathf.Max(1f, Mathf.Ceil(remainingRp / PointsPerMetabolicData)));
            if (experimentalData < minRequired)
            {
                reason = $"Need at least {minRequired:F0} Metabolic Data.";
                return false;
            }
            return true;
        }

        public bool InvestDataIntoTech(string techId, bool investAll = false)
        {
            if (!CanInvestIntoTech(techId, out _))
                return false;

            IFPTechNodeInfo node = FindNode(techId);
            float pointsPerData = PointsPerMetabolicData;
            float clickCap = investAll ? experimentalData : 100f;

            if (node.IsVanillaResearchProject)
            {
                ResearchProjectDef proj = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(techId);
                ResearchManager rm = Find.ResearchManager;
                if (proj == null || rm == null) return false;

                float remaining = Mathf.Max(1f, proj.CostApparent - proj.ProgressApparent);
                float dataNeeded = Mathf.Ceil(remaining / pointsPerData);
                float dataToSpend = Mathf.Min(experimentalData, Mathf.Min(clickCap, dataNeeded));
                if (dataToSpend <= 0f) return false;

                experimentalData = Mathf.Max(0f, experimentalData - dataToSpend);
                float researchPoints = dataToSpend * pointsPerData;
                if (rm.GetProgress(proj) + researchPoints >= proj.baseCost)
                {
                    rm.FinishProject(proj, doCompletionDialog: false, researcher: null, doCompletionLetter: true);
                    Messages.Message($"Metabolic Data unlocked {proj.LabelCap}!", MessageTypeDefOf.PositiveEvent);
                }
                else
                {
                    rm.AddProgress(proj, researchPoints, null);
                    Messages.Message($"Applied {dataToSpend:F0} Metabolic Data to {proj.LabelCap} ({proj.ProgressPercent.ToStringPercent()}).", MessageTypeDefOf.NeutralEvent, historical: false);
                }
                return true;
            }
            else
            {
                float cur = GetTechProgress(techId);
                float remaining = Mathf.Max(1f, node.BaseResearchCost - cur);
                float dataNeeded = Mathf.Ceil(remaining / pointsPerData);
                float dataToSpend = Mathf.Min(experimentalData, Mathf.Min(clickCap, dataNeeded));
                if (dataToSpend <= 0f) return false;

                experimentalData = Mathf.Max(0f, experimentalData - dataToSpend);
                float researchPoints = dataToSpend * pointsPerData;
                if (cur + researchPoints >= node.BaseResearchCost)
                {
                    CompleteComplexTech(node, $"Unlocked by investing {dataToSpend:F0} Metabolic Data.");
                }
                else
                {
                    complexTechProgress[techId] = cur + researchPoints;
                    Messages.Message($"Applied {dataToSpend:F0} Metabolic Data to {node.ShortLabel} ({GetTechProgressPercent(techId).ToStringPercent()}).", MessageTypeDefOf.NeutralEvent, historical: false);
                }
                return true;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref experimentalData, "ifpExperimentalData", 0f);
            Scribe_Values.Look(ref completedSessions, "ifpCompletedSessions", 0);
            Scribe_Values.Look(ref milestonesLogged, "ifpMilestonesLogged", 0);
            Scribe_Values.Look(ref incidentReports, "ifpIncidentReports", 0);
            Scribe_Values.Look(ref nextUnitSerial, "ifpNextUnitSerial", 1);
            Scribe_Values.Look(ref activeComplexTechId, "ifpActiveComplexTechId", null);
            Scribe_Collections.Look(ref complexTechProgress, "ifpComplexTechProgress", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref unlockedComplexTechs, "ifpUnlockedComplexTechs", LookMode.Value);
            Scribe_Collections.Look(ref recentLogs, "ifpRecentLogs", LookMode.Value);
            Scribe_Collections.Look(ref loggedMilestones, "ifpLoggedMilestones", LookMode.Value);
            Scribe_Collections.Look(ref incidentCountByPawn, "ifpIncidentCounts", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref stressTestPayoutTiersUsed, "ifpStressTestPayoutTiers", LookMode.Value);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (complexTechProgress == null) complexTechProgress = new Dictionary<string, float>();
                if (unlockedComplexTechs == null) unlockedComplexTechs = new HashSet<string>();
                if (recentLogs == null) recentLogs = new List<string>();
                if (loggedMilestones == null) loggedMilestones = new HashSet<string>();
                if (incidentCountByPawn == null) incidentCountByPawn = new Dictionary<int, int>();
                if (stressTestPayoutTiersUsed == null) stressTestPayoutTiersUsed = new HashSet<int>();
            }
        }
    }

    public static class FeederIdeologyUtility
    {
        public const string FeederMemeDefName = "RR_Feeder";
        public const string MetabolicTechRoleDefName = "RR_IdeoRole_MetabolicTechnician";

        public static bool ColonyHasFeederMeme()
        {
            if (!ModsConfig.IdeologyActive || Faction.OfPlayerSilentFail?.ideos == null)
                return false;
            MemeDef meme = DefDatabase<MemeDef>.GetNamedSilentFail(FeederMemeDefName);
            if (meme == null)
                return false;
            foreach (Ideo ideo in Faction.OfPlayer.ideos.AllIdeos)
                if (ideo.HasMeme(meme))
                    return true;
            return false;
        }

        public static bool PawnHasFeederMeme(Pawn pawn)
        {
            if (!ModsConfig.IdeologyActive || pawn?.Ideo == null)
                return false;
            MemeDef meme = DefDatabase<MemeDef>.GetNamedSilentFail(FeederMemeDefName);
            return meme != null && pawn.Ideo.HasMeme(meme);
        }

        public static bool IsMetabolicTechnician(Pawn pawn)
        {
            if (!ModsConfig.IdeologyActive || pawn?.Ideo == null)
                return false;
            Precept_Role role = pawn.Ideo.GetRole(pawn);
            return role != null && role.def.defName == MetabolicTechRoleDefName;
        }

        public static bool ColonyHasMetabolicTechnician(Map map = null)
        {
            if (!ModsConfig.IdeologyActive)
                return false;
            IEnumerable<Pawn> pawns = map != null
                ? (IEnumerable<Pawn>)map.mapPawns.FreeColonistsSpawned
                : PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists;
            if (pawns == null)
                return false;
            foreach (Pawn p in pawns)
                if (IsMetabolicTechnician(p))
                    return true;
            return false;
        }

        public static bool CanAuthorizeFeederProtocol(Map map, out string reason)
        {
            reason = null;
            if (!ModsConfig.IdeologyActive)
                return true;

            if (ColonyHasMetabolicTechnician(map) || ColonyHasMetabolicTechnician(null))
                return true;

            reason = ColonyHasFeederMeme()
                ? "Requires an appointed Metabolic Technician (Feeder specialist role)."
                : "Requires the Feeder ideoligion meme and a Metabolic Technician.";
            return false;
        }

        public static bool CanPawnInstallTier3Upgrade(Pawn installer, out string reason)
        {
            reason = null;
            if (!ModsConfig.IdeologyActive)
                return true;

            if (installer != null && IsMetabolicTechnician(installer))
                return true;

            reason = "Tier III Spacer upgrades must be installed by a Metabolic Technician.";
            return false;
        }
    }
}
