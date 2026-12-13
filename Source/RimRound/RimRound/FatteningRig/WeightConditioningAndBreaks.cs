using RimRound.Comps;
using RimRound.FeedingTube;
using RimRound.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimRound.FatteningRig
{
    /// <summary>
    /// Handles psychological weight-opinion conditioning for both IFP occupants
    /// and prisoners under the RR_Fatten interaction mode:
    ///  - High mood / pampered / stabilized -> joyful indulgence gradually warms opinion up toward Love.
    ///  - Very low mood under forced fattening -> resistance breaks (stockholm shift) or triggers RR_GorgingBinge.
    /// Never pushes a pawn to Extreme (reserved for concealed Mimes).
    /// </summary>
    public static class WeightConditioningUtility
    {
        public static float GetOpinionThreshold(WeightOpinion opinion)
        {
            for (int i = 0; i < WeightOpinionUtility.reluctanceGap.Count; i++)
            {
                if (WeightOpinionUtility.reluctanceGap[i].First == opinion)
                    return WeightOpinionUtility.reluctanceGap[i].Second;
            }
            return 1000f;
        }

        public static float GetOpinionLowerBound(WeightOpinion opinion)
        {
            for (int i = 0; i < WeightOpinionUtility.reluctanceGap.Count; i++)
            {
                if (WeightOpinionUtility.reluctanceGap[i].First == opinion)
                    return i == 0 ? 0f : WeightOpinionUtility.reluctanceGap[i - 1].Second;
            }
            return 0f;
        }

        public static float GetProgressToNextOpinion(Pawn pawn)
        {
            ThingComp_PawnAttitude att = pawn?.TryGetComp<ThingComp_PawnAttitude>();
            if (att == null || att.weightOpinion == WeightOpinion.None)
                return 0f;
            if (att.weightOpinion >= WeightOpinion.Fanatical)
                return 1f;

            float lo = GetOpinionLowerBound(att.weightOpinion);
            float hi = GetOpinionThreshold(att.weightOpinion);
            if (hi <= lo + 0.01f)
                return 1f;

            // Initialize float cleanly inside current band if unset (legacy saves).
            if (att.WeightOpinionFloat <= 0.001f && att.weightOpinion > WeightOpinion.Hate)
                return 0.5f;

            return Mathf.Clamp01((att.WeightOpinionFloat - lo) / (hi - lo));
        }

        /// <summary>
        /// Advances conditioning on a pawn. Call every ~120–250 ticks while actively being fattened.
        /// </summary>
        public static void ApplyConditioningPulse(Pawn pawn, float basePoints, bool pamperedOrStabilized, bool forcedMode, bool canTriggerGorgingBreak = true)
        {
            if (pawn == null || pawn.Dead || !pawn.RaceProps.Humanlike)
                return;

            ThingComp_PawnAttitude att = pawn.TryGetComp<ThingComp_PawnAttitude>();
            if (att == null || att.weightOpinion == WeightOpinion.None || att.weightOpinion >= WeightOpinion.Fanatical)
                return;

            // Ensure WeightOpinionFloat starts inside the pawn's current opinion band instead of 0.
            float curLo = GetOpinionLowerBound(att.weightOpinion);
            float curHi = GetOpinionThreshold(att.weightOpinion);
            float currentFloat = att.WeightOpinionFloat;
            if (currentFloat < curLo || currentFloat >= curHi)
                currentFloat = (curLo + curHi) * 0.5f;

            float mood = pawn.needs?.mood?.CurLevelPercentage ?? 0.5f;
            float delta = 0f;
            bool brokenBreakthrough = false;

            if (mood >= 0.62f || pamperedOrStabilized)
            {
                // Joyful indulgence: happy, pampered, or blissed-out pawns gradually fall in love with growing.
                float joyScale = Mathf.Lerp(0.6f, 2.0f, Mathf.Clamp01((mood - 0.45f) / 0.50f));
                if (pamperedOrStabilized)
                    joyScale += 0.65f;
                delta = basePoints * joyScale;
            }
            else if (forcedMode && mood <= 0.24f)
            {
                // Very low mood under forced fattening: slow psychological wear-down + rare snap!
                delta = basePoints * 0.55f;
                if (Rand.Chance(0.012f))
                {
                    // Resistance cracks — either snap toward craving or trigger Gorging Spree if spawned!
                    if (canTriggerGorgingBreak && pawn.Spawned && !pawn.Downed && !pawn.InMentalState && Rand.Chance(0.45f))
                    {
                        MentalStateDef ms = DefDatabase<MentalStateDef>.GetNamedSilentFail("RR_GorgingBinge");
                        if (ms != null)
                            pawn.mindState?.mentalStateHandler?.TryStartMentalState(ms, "broken by relentless fattening", forced: true);
                    }
                    else
                    {
                        delta += 35f;
                        brokenBreakthrough = true;
                    }
                }
            }
            else if (forcedMode && mood <= 0.40f)
            {
                // Mild gradual habituation even at mediocre mood.
                delta = basePoints * 0.20f;
            }

            if (delta <= 0.001f)
                return;

            // Cap cleanly below Extreme so we never overwrite Mime disguises or turn pawns Animalistic.
            float fanaticalCap = GetOpinionThreshold(WeightOpinion.Love) - 1f;
            if (att.weightOpinion >= WeightOpinion.Love)
                fanaticalCap = GetOpinionThreshold(WeightOpinion.Fanatical) - 5f;

            WeightOpinion prevOpinion = att.weightOpinion;
            float nextFloat = Mathf.Min(fanaticalCap, currentFloat + delta);
            att.WeightOpinionFloat = nextFloat;

            if (att.weightOpinion > prevOpinion)
            {
                string verb = brokenBreakthrough
                    ? $"{pawn.LabelShort}'s resistance to being fattened has crumbled — {pawn.ProSubj()} now feels '{att.weightOpinion}' about gaining weight."
                    : $"{pawn.LabelShort} has warmed up to growing heavier — weight opinion shifted from {prevOpinion} to {att.weightOpinion}!";
                Messages.Message(verb, new LookTargets(pawn), MessageTypeDefOf.PositiveEvent);

                GameComponent_IFPResearch.Instance?.AddData(8f, $"Psychological shift: {pawn.LabelShort} → {att.weightOpinion}", notify: false);
            }
        }

        /// <summary>
        /// Periodic hook for prisoners set to the RR_Fatten prisoner interaction mode.
        /// </summary>
        public static void TickPrisonerFattenConditioning(Pawn pawn)
        {
            if (pawn == null || !pawn.IsPrisonerOfColony || pawn.guest == null)
                return;
            if (!pawn.guest.IsInteractionEnabled(Defs.PrisonerInteractionModeDefOf.RR_Fatten))
                return;

            var fnd = pawn.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (fnd == null || fnd.HardLimit <= 0.01f)
                return;

            // Only condition while the prisoner is actually full from being fattened (> 45% soft/hard).
            float fullFrac = fnd.CurrentFullness / fnd.HardLimit;
            if (fullFrac < 0.45f)
                return;

            float mood = pawn.needs?.mood?.CurLevelPercentage ?? 0.5f;
            ApplyConditioningPulse(
                pawn,
                basePoints: 1.4f * Mathf.Clamp(fullFrac, 0.5f, 1.4f),
                pamperedOrStabilized: mood >= 0.70f,
                forcedMode: true,
                canTriggerGorgingBreak: true);
        }
    }

    // -------------------------------------------------------------------------
    // Occupant Moodlet while hooked to an Industrial Fattening Platform
    // -------------------------------------------------------------------------
    public class ThoughtWorker_OnFatteningPlatform : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p == null || !(p.ParentHolder is Building_FatteningPlatform platform))
                return ThoughtState.Inactive;

            WeightOpinion op = WeightOpinionUtility.DisplayedOpinion(p);
            bool stabilized = platform.GetActiveStabilizationFactor() > 0.1f;

            // Stage mapping (defined in RimRound_FatteningPlatform.xml):
            // 0: Hate (unstabilized, -14)
            // 1: Dislike / stabilized Hate (-7)
            // 2: Neutral (-2)
            // 3: NeutralPlus / Like (+7)
            // 4: Love / Fanatical / Extreme (+15)
            switch (op)
            {
                case WeightOpinion.Hate:
                    return ThoughtState.ActiveAtStage(stabilized ? 1 : 0);
                case WeightOpinion.Dislike:
                    return ThoughtState.ActiveAtStage(stabilized ? 2 : 1);
                case WeightOpinion.NeutralMinus:
                case WeightOpinion.Neutral:
                case WeightOpinion.None:
                    return ThoughtState.ActiveAtStage(stabilized ? 3 : 2);
                case WeightOpinion.NeutralPlus:
                case WeightOpinion.Like:
                    return ThoughtState.ActiveAtStage(3);
                default:
                    return ThoughtState.ActiveAtStage(4);
            }
        }
    }

    // -------------------------------------------------------------------------
    // Mental Break: Gorging Spree (stuffs past 100% food need up to 95% HardLimit!)
    // -------------------------------------------------------------------------
    public class MentalBreakWorker_GorgingBinge : MentalBreakWorker
    {
        public override bool BreakCanOccur(Pawn pawn)
        {
            if (!base.BreakCanOccur(pawn))
                return false;
            if (pawn == null || !pawn.RaceProps.Humanlike || !pawn.Spawned || pawn.Downed)
                return false;
            var fnd = pawn.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (fnd == null || fnd.Disabled || fnd.HardLimit <= 0.1f)
                return false;
            // Don't trigger if already stuffed near hard limit.
            return fnd.CurrentFullness < fnd.HardLimit * 0.85f;
        }

        public override float CommonalityFor(Pawn pawn, bool moodCaused = false)
        {
            float baseComm = base.CommonalityFor(pawn, moodCaused);
            if (pawn == null)
                return baseComm;

            WeightOpinion op = WeightOpinionUtility.DisplayedOpinion(pawn);
            if (op >= WeightOpinion.Love) return baseComm * 3.0f;
            if (op >= WeightOpinion.Like) return baseComm * 2.0f;
            if (op >= WeightOpinion.NeutralPlus) return baseComm * 1.25f;
            if (pawn.IsPrisonerOfColony && pawn.guest != null && pawn.guest.IsInteractionEnabled(Defs.PrisonerInteractionModeDefOf.RR_Fatten))
                return baseComm * 1.8f;
            if (op <= WeightOpinion.Dislike) return baseComm * 0.25f;
            return baseComm * 0.6f;
        }
    }

    public class MentalState_GorgingBinge : MentalState
    {
        public override RandomSocialMode SocialModeMax() => RandomSocialMode.Off;

        public override void PostEnd()
        {
            base.PostEnd();
            if (pawn != null && !pawn.Dead)
            {
                // Spec §1: Compulsive Gorging recovery erodes weight resistance & shifts opinion upward!
                WeightConditioningUtility.ApplyConditioningPulse(
                    pawn,
                    basePoints: 22f,
                    pamperedOrStabilized: true,
                    forcedMode: true,
                    canTriggerGorgingBreak: false);
            }
        }

        public override void MentalStateTick(int delta)
        {
            base.MentalStateTick(delta);
            if (pawn == null || !pawn.IsHashIntervalTick(60, delta))
                return;

            var fnd = pawn.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (fnd != null && fnd.HardLimit > 0.05f && fnd.CurrentFullness >= fnd.HardLimit * 0.94f)
            {
                // Stuffed to capacity! Recover cleanly with an after-binge thought.
                ThoughtDef afterThought = WeightOpinionUtility.DisplayedOpinion(pawn) >= WeightOpinion.NeutralPlus
                    ? DefDatabase<ThoughtDef>.GetNamedSilentFail("RR_GorgingBinge_Bliss")
                    : DefDatabase<ThoughtDef>.GetNamedSilentFail("RR_GorgingBinge_Shame");
                if (afterThought != null)
                    pawn.needs?.mood?.thoughts?.memories?.TryGainMemory(afterThought);

                RecoverFromState();
            }
        }
    }

    public class JobGiver_GorgingBinge : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            if (pawn == null || pawn.Downed || !pawn.Spawned || pawn.Map == null)
                return null;

            var fnd = pawn.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (fnd == null || fnd.Disabled || fnd.CurrentFullness >= fnd.HardLimit * 0.94f)
                return null;

            // Spec §1: Compulsive Gorging can compel the pawn to voluntarily climb onto the nearest open IFP!
            ThingDef platformDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_FatteningPlatform");
            JobDef climbJobDef = DefDatabase<JobDef>.GetNamedSilentFail("RR_ClimbFatteningPlatform");
            if (platformDef != null && climbJobDef != null)
            {
                float climbChance = WeightOpinionUtility.DisplayedOpinion(pawn) >= WeightOpinion.NeutralPlus ? 0.65f : 0.35f;
                if (Rand.Chance(climbChance))
                {
                    Thing openPlatform = GenClosest.ClosestThingReachable(
                        pawn.Position,
                        pawn.Map,
                        ThingRequest.ForDef(platformDef),
                        PathEndMode.InteractionCell,
                        TraverseParms.For(pawn),
                        maxDistance: 40f,
                        validator: t => t is Building_FatteningPlatform bp
                            && !bp.Occupied
                            && bp.Powered
                            && bp.mode != FatteningPlatformMode.Paused
                            && !bp.IsForbidden(pawn)
                            && pawn.CanReserve(bp));

                    if (openPlatform != null)
                        return JobMaker.MakeJob(climbJobDef, openPlatform);
                }
            }

            // Search for any reachable edible food on the map (preferring meals & high nutrition!).
            Thing bestFood = GenClosest.ClosestThingReachable(
                pawn.Position,
                pawn.Map,
                ThingRequest.ForGroup(ThingRequestGroup.FoodSourceNotPlantOrTree),
                PathEndMode.ClosestTouch,
                TraverseParms.For(pawn),
                maxDistance: 45f,
                validator: t =>
                {
                    if (t == null || t.Destroyed || t.IsForbidden(pawn))
                        return false;
                    if (t is Building_NutrientPasteDispenser disp)
                        return disp.CanDispenseNow && pawn.CanReserve(t);
                    if (!t.def.IsNutritionGivingIngestible || t.def.ingestible == null)
                        return false;
                    if (t.def.ingestible.preferability <= FoodPreferability.DesperateOnlyForHumanlikes)
                        return false;
                    return pawn.CanReserve(t);
                });

            if (bestFood == null)
                return null;

            Job ingestJob = JobMaker.MakeJob(RimWorld.JobDefOf.Ingest, bestFood);
            ingestJob.count = bestFood is Building_NutrientPasteDispenser ? 1 : Mathf.Min(bestFood.stackCount, 3);
            ingestJob.overeat = true;
            return ingestJob;
        }
    }
}
