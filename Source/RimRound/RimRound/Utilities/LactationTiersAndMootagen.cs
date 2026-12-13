using RimRound.AI;
using RimRound.Comps;
using RimRound.FatteningRig;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace RimRound.Utilities
{
    public enum DairyOutputRecipe : byte
    {
        AutoFromGenes = 0,
        StandardMilk = 1,
        ChocolateMilk = 2,
        HoneyGluttoniumCream = 3
    }

    /// <summary>
    /// Multi-Tier Lactation Outputs (Standard Milk -> Chocolate Milk 2x -> Honey-Gluttonium Cream 3x),
    /// involuntary milk-puddle overflow leaking at max fullness, and Mootagenic prisoner/Biotech protocol.
    /// </summary>
    public static class LactationTiersUtility
    {
        public const string CocoaGeneDefName = "RR_Gene_CocoaLactation";
        public const string HoneyCreamGeneDefName = "RR_Gene_HoneyCreamLactation";
        public const string MootantGeneDefName = "RR_Gene_MootantPhysiology";

        private static bool autoExpressLooked;
        private static MethodInfo autoExpressIsEnabledMethod;
        private static PropertyInfo autoExpressSettingsProp;

        public static bool HasGene(Pawn pawn, string geneDefName)
        {
            if (!ModsConfig.BiotechActive || pawn?.genes == null || string.IsNullOrEmpty(geneDefName))
                return false;
            GeneDef def = DefDatabase<GeneDef>.GetNamedSilentFail(geneDefName);
            return def != null && pawn.genes.HasActiveGene(def);
        }

        public static DairyOutputRecipe GetGeneticTier(Pawn pawn)
        {
            if (HasGene(pawn, HoneyCreamGeneDefName))
                return DairyOutputRecipe.HoneyGluttoniumCream;
            if (HasGene(pawn, CocoaGeneDefName))
                return DairyOutputRecipe.ChocolateMilk;
            return DairyOutputRecipe.StandardMilk;
        }

        /// <summary>
        /// Resolves the actual dairy output tier and yield multiplier for an extractor or IFP bay.
        /// Matching Biotech genes run at 115% synergy; forcing a higher tier via Pharma Infusion Bus
        /// works at 75% efficiency even without the gene.
        /// </summary>
        public static DairyOutputRecipe ResolveOutputTier(Pawn pawn, DairyOutputRecipe requested, bool hasPharmaInfusion, out float yieldMultiplier)
        {
            DairyOutputRecipe genetic = GetGeneticTier(pawn);
            if (requested == DairyOutputRecipe.AutoFromGenes)
            {
                yieldMultiplier = genetic != DairyOutputRecipe.StandardMilk ? 1.15f : 1.0f;
                return genetic;
            }

            if (requested == DairyOutputRecipe.StandardMilk)
            {
                yieldMultiplier = 1.0f;
                return DairyOutputRecipe.StandardMilk;
            }

            if (requested == genetic)
            {
                yieldMultiplier = 1.15f;
                return requested;
            }

            // Can downgrade (Honey-Cream gene -> Chocolate) freely, or synthesize higher tier if Pharma Infusion Bus is installed.
            if ((int)genetic > (int)requested)
            {
                yieldMultiplier = 1.0f;
                return requested;
            }

            if (hasPharmaInfusion)
            {
                yieldMultiplier = 0.75f;
                return requested;
            }

            // No matching gene and no Pharma Infusion Bus -> fall back to pawn's natural genetic tier.
            yieldMultiplier = 1.0f;
            return genetic;
        }

        public static ThingDef GetMilkThingDef(DairyOutputRecipe tier, Pawn pawn)
        {
            if (tier == DairyOutputRecipe.HoneyGluttoniumCream)
                return DefDatabase<ThingDef>.GetNamedSilentFail("RR_GluttoniumCream")
                    ?? DefDatabase<ThingDef>.GetNamedSilentFail("RR_WeirdMilk")
                    ?? DefDatabase<ThingDef>.GetNamedSilentFail("Milk");

            if (tier == DairyOutputRecipe.ChocolateMilk)
                return DefDatabase<ThingDef>.GetNamedSilentFail("RR_ChocolateMilk")
                    ?? DefDatabase<ThingDef>.GetNamedSilentFail("SEX_BreastMilk")
                    ?? DefDatabase<ThingDef>.GetNamedSilentFail("Milk");

            if (pawn != null && Building_MilkExtractor.IsContaminated(pawn))
                return DefDatabase<ThingDef>.GetNamedSilentFail("RR_WeirdMilk")
                    ?? DefDatabase<ThingDef>.GetNamedSilentFail("Milk");

            return DefDatabase<ThingDef>.GetNamedSilentFail("SEX_BreastMilk")
                ?? DefDatabase<ThingDef>.GetNamedSilentFail("HumanMilk")
                ?? DefDatabase<ThingDef>.GetNamedSilentFail("Milk");
        }

        public static float GetFoodNetDensityRatio(DairyOutputRecipe tier)
        {
            switch (tier)
            {
                case DairyOutputRecipe.HoneyGluttoniumCream: return 0.25f; // 4x compact dense cream
                case DairyOutputRecipe.ChocolateMilk: return 0.40f;        // 2.5x rich chocolate milk
                default: return 0.55f;                                     // fortified dairy
            }
        }

        public static float GetNutritionPerUnit(DairyOutputRecipe tier)
        {
            switch (tier)
            {
                case DairyOutputRecipe.HoneyGluttoniumCream: return 0.30f; // 3x standard dairy
                case DairyOutputRecipe.ChocolateMilk: return 0.20f;        // 2x standard dairy
                default: return 0.10f;
            }
        }

        public static string RecipeLabel(DairyOutputRecipe recipe)
        {
            switch (recipe)
            {
                case DairyOutputRecipe.StandardMilk: return "Standard Milk (1x)";
                case DairyOutputRecipe.ChocolateMilk: return "Chocolate Milk (2x)";
                case DairyOutputRecipe.HoneyGluttoniumCream: return "Honey-Gluttonium Cream (3x)";
                default: return "Auto (Genes)";
            }
        }

        private static bool IsPawnAutoExpressing(Pawn pawn)
        {
            if (pawn == null)
                return false;
            if (!autoExpressLooked)
            {
                autoExpressLooked = true;
                Type utilType = GenTypes.GetTypeInAnyAssembly("RimRound.FeedOther.AutoMilkExpressionUtility");
                if (utilType != null)
                {
                    autoExpressSettingsProp = utilType.GetProperty("Settings", BindingFlags.Public | BindingFlags.Static);
                    Type compType = GenTypes.GetTypeInAnyAssembly("RimRound.FeedOther.AutoMilkExpressionGameComponent");
                    if (compType != null)
                        autoExpressIsEnabledMethod = compType.GetMethod("IsEnabled", BindingFlags.Public | BindingFlags.Instance);
                }
            }

            if (autoExpressSettingsProp != null && autoExpressIsEnabledMethod != null)
            {
                object settings = autoExpressSettingsProp.GetValue(null);
                if (settings != null && autoExpressIsEnabledMethod.Invoke(settings, new object[] { pawn }) is bool enabled)
                    return enabled;
            }
            return false;
        }

        /// <summary>
        /// Involuntary milk-puddle leaking when a lactating pawn stays near max capacity (>= 94%)
        /// without being milked, hooked to an IFP extractor, or set to clean auto-expression.
        /// </summary>
        public static void TickPassiveOverflowLeak(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || !pawn.Spawned || pawn.Map == null || !pawn.RaceProps.Humanlike)
                return;
            if (pawn.ParentHolder is Building_FatteningPlatform)
                return;
            if (IsPawnAutoExpressing(pawn))
                return;

            if (!RRLactationUtility.TryGetFillFraction(pawn, out float fillFrac, out float stored, out float max))
                return;

            if (fillFrac < 0.94f)
                return;

            // Gentle periodic leak (~55% chance per 360-tick interval at full capacity)
            if (!Rand.Chance(0.55f))
                return;

            float leakAmount = Mathf.Max(0.08f, max * 0.08f);
            float drained = RRLactationUtility.TryDrainStoredMilk(pawn, leakAmount, minRequired: 0.05f);
            if (drained <= 0.01f)
                return;

            DairyOutputRecipe tier = GetGeneticTier(pawn);
            ThingDef puddleDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_Filth_MilkPuddle") ?? ThingDefOf.Filth_Water;
            if (puddleDef != null)
                FilthMaker.TryMakeFilth(pawn.Position, pawn.Map, puddleDef);

            Color dropColor = tier == DairyOutputRecipe.HoneyGluttoniumCream ? new Color(0.98f, 0.84f, 0.48f, 0.88f)
                : (tier == DairyOutputRecipe.ChocolateMilk ? new Color(0.58f, 0.36f, 0.22f, 0.88f)
                : new Color(0.98f, 0.97f, 0.94f, 0.88f));
            CloseContactFlecks.Droplet(pawn.DrawPos + new Vector3(0f, 0f, 0.2f), pawn.Map, dropColor);

            ThingComp_PawnAttitude att = pawn.TryGetComp<ThingComp_PawnAttitude>();
            if (att != null && pawn.needs?.mood?.thoughts?.memories != null)
            {
                string thoughtDefName = att.weightOpinion >= WeightOpinion.Like
                    ? "RR_Thought_MilkOverflow_Pleased"
                    : (att.weightOpinion <= WeightOpinion.Dislike ? "RR_Thought_MilkOverflow_Embarrassed" : null);
                if (!string.IsNullOrEmpty(thoughtDefName))
                {
                    ThoughtDef td = DefDatabase<ThoughtDef>.GetNamedSilentFail(thoughtDefName);
                    if (td != null)
                        pawn.needs.mood.thoughts.memories.TryGainMemory(td);
                }
            }
        }

        public static bool ApplyLactationXenogene(Pawn pawn, string geneDefName, bool replaceFlavorTag = true)
        {
            if (pawn == null || pawn.Dead)
                return false;

            RRLactationUtility.InduceAndFill(pawn, 0.35f);

            if (!ModsConfig.BiotechActive || pawn.genes == null)
                return false;

            GeneDef target = DefDatabase<GeneDef>.GetNamedSilentFail(geneDefName);
            if (target == null)
                return false;

            if (replaceFlavorTag && target.exclusionTags != null && target.exclusionTags.Contains("RR_DairyFlavor"))
            {
                List<Gene> xenogenes = pawn.genes.Xenogenes;
                for (int i = xenogenes.Count - 1; i >= 0; i--)
                {
                    Gene g = xenogenes[i];
                    if (g?.def != null && g.def != target && g.def.exclusionTags != null && g.def.exclusionTags.Contains("RR_DairyFlavor"))
                        pawn.genes.RemoveGene(g);
                }
            }

            if (!pawn.genes.HasActiveGene(target))
                pawn.genes.AddGene(target, xenogene: true);

            return true;
        }
    }

    /// <summary>
    /// Biotech Gene subclass for StarPounds Mootant passive lactation: gently fills stored
    /// milk continuously even without eating!
    /// </summary>
    public class Gene_MootantPhysiology : Gene
    {
        public override void Tick()
        {
            base.Tick();
            if (pawn == null || pawn.Dead || !pawn.IsHashIntervalTick(400))
                return;
            if (!RRLactationUtility.CanLactate(pawn))
                return;

            RRLactationUtility.InduceAndFill(pawn, 0.045f);
        }
    }

    /// <summary>
    /// Active Mootagenic drug/prisoner protocol: drives continuous passive milk synthesis,
    /// docile mood &amp; reduced prisoner resistance, gentle fattening, and permanently imprints
    /// the Biotech RR_Gene_MootantPhysiology xenogene at sustained dosing (>= 0.85 severity).
    /// </summary>
    public class Hediff_MootagenicProtocol : HediffWithComps
    {
        private bool imprintedGene;

        public override void Tick()
        {
            base.Tick();
            if (pawn == null || pawn.Dead || !pawn.IsHashIntervalTick(300))
                return;

            if (RRLactationUtility.CanLactate(pawn))
                RRLactationUtility.InduceAndFill(pawn, 0.055f + 0.06f * Severity);

            // Gentle caloric conversion while under Mootagenic protocol
            FullnessAndDietStats_ThingComp fnd = pawn.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (fnd != null && !fnd.Disabled)
                fnd.activeWeightGainRequests.Enqueue(new WeightGainRequest(0.08f + 0.10f * Severity, Find.TickManager.TicksGame + 5, 0, false));

            // Prisoner protocol: gently softens prison resistance and gaining reluctance
            if (pawn.IsPrisonerOfColony && pawn.guest != null && pawn.guest.resistance > 0.05f)
                pawn.guest.resistance = Mathf.Max(0f, pawn.guest.resistance - 0.06f * Severity);

            // Ambient contented moo mote on high dose
            if (Severity >= 0.55f && pawn.Spawned && pawn.Map != null && Rand.Chance(0.10f))
                MoteMaker.ThrowText(pawn.DrawPos, pawn.Map, "*moo...*", new Color(1.0f, 0.90f, 0.78f), 2.2f);

            // Sustained dosing permanently imprints the Biotech Mootant Dairy Physiology xenogene!
            if (!imprintedGene && Severity >= 0.85f && ModsConfig.BiotechActive && pawn.genes != null)
            {
                imprintedGene = true;
                if (LactationTiersUtility.ApplyLactationXenogene(pawn, LactationTiersUtility.MootantGeneDefName, replaceFlavorTag: false))
                {
                    Messages.Message(
                        $"{pawn.LabelShort}'s physiology has adapted to sustained Mootagen dosing, permanently gaining the Mootant Dairy Physiology xenogene!",
                        new LookTargets(pawn),
                        MessageTypeDefOf.PositiveEvent);
                }
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref imprintedGene, "rrMootagenImprinted", false);
        }
    }

    public class IngestionOutcomeDoer_ApplyLactationGene : IngestionOutcomeDoer
    {
        public string geneDefName;

        protected override void DoIngestionOutcomeSpecial(Pawn pawn, Thing ingested, int ingestedCount)
        {
            if (pawn == null || pawn.Dead || string.IsNullOrEmpty(geneDefName))
                return;

            bool appliedGene = LactationTiersUtility.ApplyLactationXenogene(pawn, geneDefName, replaceFlavorTag: true);
            if (pawn.Spawned && pawn.Map != null)
            {
                GeneDef g = DefDatabase<GeneDef>.GetNamedSilentFail(geneDefName);
                string label = g != null ? g.LabelCap.ToString() : "Lactation Gene";
                MoteMaker.ThrowText(pawn.DrawPos, pawn.Map, appliedGene ? $"+{label}" : "Lactation Induced", new Color(0.98f, 0.86f, 0.55f), 3.0f);
            }
        }
    }

    public class IngestionOutcomeDoer_Mootagen : IngestionOutcomeDoer
    {
        public float severity = 0.50f;

        protected override void DoIngestionOutcomeSpecial(Pawn pawn, Thing ingested, int ingestedCount)
        {
            if (pawn == null || pawn.Dead || pawn.health?.hediffSet == null)
                return;

            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail("RR_MootagenicProtocol");
            if (def != null)
            {
                Hediff h = pawn.health.hediffSet.GetFirstHediffOfDef(def);
                if (h == null)
                {
                    h = HediffMaker.MakeHediff(def, pawn);
                    h.Severity = Mathf.Min(1.0f, severity * ingestedCount);
                    pawn.health.AddHediff(h);
                }
                else
                {
                    h.Severity = Mathf.Min(1.0f, h.Severity + severity * ingestedCount);
                }
            }

            RRLactationUtility.InduceAndFill(pawn, 0.45f);
        }
    }
}
