using RimRound.Comps;
using RimRound.Hediffs;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using Verse;

namespace RimRound.Utilities
{
    public static class HediffUtility
    {
        public static float NutritionToSeverity(float nutrition)
        {
            return (nutrition / Values.nutritionPerKilo) * Values.severityPerKilo;
        }

        public static float SeverityToKilosWithoutBaseWeight(float severity)
        {
            return severity / Values.severityPerKilo;
        }

        public static float SeverityToKilosWithBaseWeight(float severity)
        {
            return (severity / Values.severityPerKilo) + Hediff_Weight.ModExtension.baseWeight;
        }

        public static float KilosToSeverityWithBaseWeight(float weightIncludingBaseWeight)
        {
            return (weightIncludingBaseWeight - Hediff_Weight.ModExtension.baseWeight) * Values.severityPerKilo;
        }

        public static float KilosToSeverityWithoutBaseWeight(float weightInKilograms)
        {
            return weightInKilograms * Values.severityPerKilo;
        }

        public static Hediff WeightHediff(this Pawn pawn)
        {
            if (GetHediffOfDefFrom(Defs.HediffDefOf.RimRound_Weight, pawn) is Hediff weight)
            {
                return weight;
            }

            return null;
        }

        /// <summary>
        /// True for living flesh pawns that can actually gain RimRound weight: a working
        /// diet comp plus weight hediff, or a registered companion mass handler. False for
        /// androids, mechanoids, non-flesh races and pawns whose diet comp is disabled.
        /// Use this to gate weight-based interactions (fleshbeast melding, sweet slime
        /// infesting, feeding-monster targeting) so immune pawns are left alone.
        /// </summary>
        public static bool CanGainWeight(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || !Hediff_GluttoniumExposure.SupportsGluttoniumWeightGain(pawn))
                return false;

            var fnd = pawn.TryGetComp<FullnessAndDietStats_ThingComp>();
            return fnd == null || !fnd.Disabled;
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="pawn"></param>
        /// <returns>Pawn weight including base weight in kilograms</returns>
        public static float Weight(this Pawn pawn)
        {
            if (GetHediffOfDefFrom(Defs.HediffDefOf.RimRound_Weight, pawn) is Hediff weight)
            {
                return (float)SeverityToKilosWithBaseWeight(weight.Severity);
            }
            else
            {
                return 0;
            }
        }

        internal static float WeightRateMultiplier(Pawn pawn, float severityFactor)
        {
            var weight = pawn.WeightHediff();
            if (weight == null)
                return 1f;

            float denominator = 1f + severityFactor * weight.Severity;
            return denominator > 0f && !float.IsInfinity(denominator) ? 1f / denominator : 1f;
        }

        /// <summary>
        /// Queues kilograms of weight gain that apply a few ticks from now. Permanent
        /// by default; with durationTicks > 0 the same weight is taken back off after
        /// that many ticks. Does nothing for pawns without a working diet comp.
        /// </summary>
        public static void QueueWeightGain(Pawn pawn, float kilos, int durationTicks = 0)
        {
            var fnd = pawn?.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (fnd != null && !fnd.Disabled)
                fnd.activeWeightGainRequests.Enqueue(
                    new WeightGainRequest(kilos, Find.TickManager.TicksGame + 5, durationTicks, false));
        }

        /// <summary>
        /// Queues an exact weight change in kilograms (negative to take weight off), with none
        /// of the pawn's gain/loss multipliers, applied a few ticks from now with a sprite
        /// update. For things that move weight about rather than feed it.
        /// </summary>
        public static void QueueExactWeightChange(Pawn pawn, float kilos)
        {
            var fnd = pawn?.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (fnd != null && !fnd.Disabled && kilos != 0f)
                fnd.activeWeightGainRequests.Enqueue(
                    new WeightGainRequest(kilos, Find.TickManager.TicksGame + 5, 0, false, false));
        }

        /// <summary>Adds a fresh hediff of def to the pawn at the given severity.</summary>
        public static Hediff AddHediffWithSeverity(HediffDef def, Pawn pawn, float severity)
        {
            Hediff hediff = HediffMaker.MakeHediff(def, pawn);
            hediff.Severity = severity;
            pawn.health.AddHediff(hediff);
            return hediff;
        }

        public static Hediff AddHediffOfDefTo(HediffDef def, Pawn pawn)
        {
            if (pawn is null)
                return null;

            Hediff pawnHediff = GetHediffOfDefFrom(def, pawn);

            Hediff hediff = null;
            if (pawnHediff is null)
            {
                hediff = HediffMaker.MakeHediff(def, pawn);
                hediff.Severity = 0.01f;
                pawn.health.AddHediff(hediff);
            }

            return hediff;
        }

        public static void RemoveHediffOfDefFrom(HediffDef def, Pawn pawn)
        {
            Hediff h = pawn?.health?.hediffSet?.hediffs?.Find(x => x.def == def) ?? null;

            if (h is null)
            {
                return;
            }

            pawn.health.RemoveHediff(h);
            return;
        }

        public static Hediff GetHediffOfDefFrom(HediffDef def, Pawn pawn)
        {
            if (pawn is null || def is null)
                return null;

            return pawn.health?.hediffSet?.GetFirstHediffOfDef(def);
        }

        public static float AddHediffSeverity(Hediff hediff, Pawn pawn, float amount, bool triggerMessages = true, bool useWeightMultipliers = true)
        {
            if (hediff.def.defName == Defs.HediffDefOf.RimRound_Weight.defName)
            {
                return HandleWeightHediff(hediff, pawn, amount, triggerMessages, useWeightMultipliers);
            }
            else
            {
                hediff.Severity += amount;
                return amount;
            }
        }

        private static float HandleWeightHediff(Hediff hediff, Pawn pawn, float amount, bool triggerMessages, bool useWeightMultipliers)
        {
            float cachedSeverity = hediff.Severity;
            float realSeverityApplied;
            if (amount > 0)
            {
                realSeverityApplied = AddWeight(hediff, pawn, amount, useWeightMultipliers);
            }
            else
            {
                realSeverityApplied = LoseWeight(hediff, pawn, amount, useWeightMultipliers);
            }

            ThrowValueText(pawn, realSeverityApplied, 1, GlobalSettings.minWeightChangeForNumberText.threshold / 1000f);


            if (triggerMessages && GetWeightChangedMessage(pawn, cachedSeverity, hediff.Severity) is Message m)
                Messages.Message(m);

            return realSeverityApplied;
        }


        /// <summary>
        /// 
        /// </summary>
        /// <param name="hediff"></param>
        /// <param name="pawn"></param>
        /// <param name="amount"></param>
        /// <returns>Weight attempted to be lost</returns>
        private static float LoseWeight(Hediff hediff, Pawn pawn, float amount, bool useMultipliers)
        {
            float personalWeightLossModifier = useMultipliers ? (pawn.TryGetComp<FullnessAndDietStats_ThingComp>()?.WeightLossMultiplier is float p ? p : 1f) : 1f;

            float additionalSeverity =
                personalWeightLossModifier *
                amount;

            if (SeverityToKilosWithBaseWeight(hediff.Severity + additionalSeverity) < GlobalSettings.minWeight.threshold)
                hediff.Severity = KilosToSeverityWithBaseWeight(GlobalSettings.minWeight.threshold);
            else
                hediff.Severity += additionalSeverity;

            return additionalSeverity;
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="hediff"></param>
        /// <param name="pawn"></param>
        /// <param name="amount"></param>
        /// <returns>Weight attempted to be gained</returns>
        private static float AddWeight(Hediff hediff, Pawn pawn, float amount, bool useMultiplier)
        {
            var comp = pawn.TryGetComp<FullnessAndDietStats_ThingComp>();

            float personalWeightGainModifier = useMultiplier ? (comp?.WeightGainMultiplier is float p ? p : 1f) : 1f;

            float additionalSeverity =
                personalWeightGainModifier *
                amount;

            AddWeightIfNotAtLimit(hediff, pawn, comp, additionalSeverity);

            return additionalSeverity;
        }

        private static void AddWeightIfNotAtLimit(Hediff hediff, Pawn pawn, FullnessAndDietStats_ThingComp comp, float additionalSeverity)
        {
            if (SeverityToKilosWithBaseWeight(hediff.Severity + additionalSeverity) > GlobalSettings.maxWeight.threshold)
                hediff.Severity = KilosToSeverityWithBaseWeight(GlobalSettings.maxWeight.threshold);
            else if ((hediff.Severity + additionalSeverity) >= (Utilities.RacialBodyTypeInfoUtility.GetBodyTypeWeightRequirementMultiplier(pawn) * 21.85f))//gel 11
            {
                // don't add weight if missing perk!
                if (Prefs.DevMode || (comp != null && comp.GetPerkLevel("RR_Even_Further_Beyond_Title") >= 1))
                {
                    hediff.Severity += additionalSeverity;
                }
            }
            else
                hediff.Severity += additionalSeverity;
        }

        public static float AddHediffSeverity(HediffDef def, Pawn pawn, float amount, bool addIfHediffNull = false, bool triggerMessages = true, bool useWeightMultipliers = true)
        {
            Hediff h = GetHediffOfDefFrom(def, pawn);

            if (h is null)
            {
                if (addIfHediffNull)
                {
                    h = AddHediffOfDefTo(def, pawn);
                }
                else
                {
                    return 0;
                }
            }

            return AddHediffSeverity(h, pawn, amount, triggerMessages, useWeightMultipliers);
        }

        //This will bypass checks normally made in AddHediffSeverity for weight. Use wisely.
        public static void SetHediffSeverity(HediffDef def, Pawn pawn, float amount)
        {
            Hediff h = GetHediffOfDefFrom(def, pawn);

            if (h is null || amount < 0)
                return;

            h.Severity = amount;
        }

        public static void ThrowValueText(Pawn pawn, float value, int precision = 1, float minimumDisplayMagnitude = 0.01f)
        {
            Map map = pawn.MapHeld;
            IntVec3 pos = pawn.PositionHeld;

            // Caravan members, pawns held inside another pawn and anything else off the map
            // have no map to throw text on - the weight itself still changes.
            if (map == null || !pos.IsValid)
                return;

            Vector3 position = pos.ToVector3();

            if (Mathf.Abs(value) < minimumDisplayMagnitude)
                return;

            MoteMaker.ThrowText(
                position,
                map,
                (value < 0 ? "" : "+") + (GlobalSettings.usePoundsWherePossible ? (SeverityToKilosWithoutBaseWeight(value) * 2.20462f).ToString($"F{(precision <= 9 && precision >= 0 ? precision : 0)}") + "Lbs" : SeverityToKilosWithoutBaseWeight(value).ToString($"F{(precision <= 9 && precision >= 0 ? precision : 0)}") + "Kgs"));
        }

        private static readonly (int weightThresholdKg, string key)[] weightGainMessageThresholds = new[]
        {
            (90, "WGNotification_Stage0010G"),
            (140, "WGNotification_Stage0020G"),
            (190, "WGNotification_Stage0030G"),
            (330, "WGNotification_Stage0040G"),
            (700, "WGNotification_Stage0050G"),
            (1450, "WGNotification_Stage0060G"),
        };

        private static readonly (int weightThresholdKg, string key)[] weightLossMessageThresholds = new[]
        {
            (90, "WGNotification_Stage0010L"),
            (140, "WGNotification_Stage0020L"),
            (190, "WGNotification_Stage0030L"),
            (330, "WGNotification_Stage0040L"),
            (700, "WGNotification_Stage0050L"),
        };

        private static Message GetWeightChangedMessage(Pawn pawn, float cachedSeverity, float currentSeverity)
        {
            int cachedSeverityInt = (int)(cachedSeverity * 1000);
            int currentSeverityInt = (int)(currentSeverity * 1000);

            if (cachedSeverityInt == currentSeverityInt || pawn == null)
                return null;

            int baseWeight = (int)Hediffs.Hediff_Weight.ModExtension.baseWeight;

            //weight loss
            if (cachedSeverityInt > currentSeverityInt)
            {
                for (int i = 0; i < weightLossMessageThresholds.Length; i++)
                {
                    int threshold = weightLossMessageThresholds[i].weightThresholdKg - baseWeight;
                    if (cachedSeverityInt >= threshold && currentSeverityInt < threshold)
                    {
                        return new Message(weightLossMessageThresholds[i].key.Translate(pawn.Named("PAWN")), MessageTypeDefOf.NeutralEvent, new LookTargets(pawn));
                    }
                }
            }
            //weight gain
            else
            {
                for (int i = 0; i < weightGainMessageThresholds.Length; i++)
                {
                    int threshold = weightGainMessageThresholds[i].weightThresholdKg - baseWeight;
                    if (cachedSeverityInt < threshold && currentSeverityInt >= threshold)
                    {
                        return new Message(weightGainMessageThresholds[i].key.Translate(pawn.Named("PAWN")), MessageTypeDefOf.NeutralEvent, new LookTargets(pawn));
                    }
                }
            }

            return null;
        }

        public static float ProgressToNextWeightStage(Pawn pawn)
        {
            Hediff weight = GetHediffOfDefFrom(Defs.HediffDefOf.RimRound_Weight, pawn);
            if (weight == null)
            {
                return 0;
            }

            int currentStageIndex = weight.CurStageIndex;
            if (currentStageIndex < weight.def.stages.Count - 1)
            {
                float minimumSeverityForCurrentStage = weight.CurStage.minSeverity * (GlobalSettings.varyMinWeightForBodyTypeByBodySize ? RacialBodyTypeInfoUtility.GetBodyTypeWeightRequirementMultiplier(pawn) : 1);
                float nextStageMinimumSeverity = weight.def.stages[currentStageIndex + 1].minSeverity * (GlobalSettings.varyMinWeightForBodyTypeByBodySize ? RacialBodyTypeInfoUtility.GetBodyTypeWeightRequirementMultiplier(pawn) : 1);
                float currentSeverity = weight.Severity;

                return (currentSeverity - minimumSeverityForCurrentStage) / (nextStageMinimumSeverity - minimumSeverityForCurrentStage);
            }
            else
            {
                return 1;
            }
        }

        public static void AlterCapacityAccordingToSettings(List<PawnCapacityModifier> pcmList, PawnCapacityDef defToAlter, NumericFieldData<float> appropriateSetting, float personalMultiplier = 1f)
        {
            if (appropriateSetting.threshold == 1 && personalMultiplier  == 1)
                return;

            int pcmIndex = pcmList.FindIndex(x => x.capacity == defToAlter);
            if (pcmIndex != -1)
            {
                pcmList[pcmIndex].offset *= appropriateSetting.threshold;
                pcmList[pcmIndex].offset *= personalMultiplier;
            }
        }

        public static PawnCapacityModifier Clone(this PawnCapacityModifier pawnCapacityModifier)
        {
            return new PawnCapacityModifier
            {
                capacity = pawnCapacityModifier.capacity,
                offset = pawnCapacityModifier.offset,
                setMax = pawnCapacityModifier.setMax,
                postFactor = pawnCapacityModifier.postFactor,
                setMaxCurveOverride = pawnCapacityModifier.setMaxCurveOverride,
                setMaxCurveEvaluateStat = pawnCapacityModifier.setMaxCurveEvaluateStat,
            };
        }
    }
}
