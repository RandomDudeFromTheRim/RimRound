using RimRound.Comps;
using RimRound.Utilities;
using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimRound.FatteningRig
{
    public class JobDriver_ClimbFatteningPlatform : JobDriver
    {
        Building_FatteningPlatform Platform => job.targetA.Thing as Building_FatteningPlatform;

        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOn(() => Platform == null || Platform.Occupied);

            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);
            yield return Toils_General.Wait(60).WithProgressBarToilDelay(TargetIndex.A);
            yield return Toils_General.Do(() =>
            {
                Platform?.TryAcceptPawn(pawn);
            });
        }
    }

    public class JobDriver_CarryToFatteningPlatform : JobDriver
    {
        Pawn Victim => job.targetA.Pawn;
        Building_FatteningPlatform Platform => job.targetB.Thing as Building_FatteningPlatform;

        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed)
            && pawn.Reserve(job.targetB, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedOrNull(TargetIndex.A);
            this.FailOnDespawnedNullOrForbidden(TargetIndex.B);
            this.FailOn(() => Victim == null || Victim.Dead || Platform == null || Platform.Occupied);

            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.OnCell)
                .FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Haul.StartCarryThing(TargetIndex.A)
                .FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.InteractionCell)
                .FailOn(() => !IsCarryingVictim());
            yield return Toils_General.WaitWith(TargetIndex.B, 90, useProgressBar: true)
                .FailOn(() => !IsCarryingVictim());
            yield return Toils_General.Do(() =>
            {
                if (!IsCarryingVictim() || Platform == null || !Platform.TryAcceptPawn(Victim))
                    EndJobWith(JobCondition.Incompletable);
            });
        }

        private bool IsCarryingVictim() =>
            Victim != null && pawn.carryTracker?.CarriedThing == Victim;
    }

    // -------------------------------------------------------------------------
    // Install Queued ARC-Style Upgrade Module onto an IFP
    // -------------------------------------------------------------------------
    public class WorkGiver_InstallIFPModule : WorkGiver_Scanner
    {
        public override ThingRequest PotentialWorkThingRequest =>
            ThingRequest.ForDef(DefDatabase<ThingDef>.GetNamedSilentFail("RR_FatteningPlatform"));

        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (!(t is Building_FatteningPlatform platform) || platform.QueuedModuleSpec == null)
                return false;
            if (t.IsForbidden(pawn) || !pawn.CanReserve(t, 1, -1, null, forced))
                return false;

            if (platform.QueuedModuleSpec.RequiresFeederOrResearch && !FeederIdeologyUtility.CanPawnInstallTier3Upgrade(pawn, out string techWhy))
            {
                JobFailReason.Is(techWhy);
                return false;
            }

            float costMult = FeederIdeologyUtility.IsMetabolicTechnician(pawn) ? 0.80f : 1.0f;
            return HasRequiredMaterialsOnMap(platform.Map, platform.QueuedModuleSpec.GetRequiredIngredients(costMult));
        }

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            JobDef jd = DefDatabase<JobDef>.GetNamedSilentFail("RR_InstallIFPModule");
            return jd != null ? JobMaker.MakeJob(jd, t) : null;
        }

        public static bool HasRequiredMaterialsOnMap(Map map, List<ThingDefCountClass> required)
        {
            if (map == null || required == null)
                return false;
            for (int i = 0; i < required.Count; i++)
            {
                if (map.resourceCounter.GetCount(required[i].thingDef) < required[i].count)
                    return false;
            }
            return true;
        }

        public static bool ConsumeMaterialsFromMap(Map map, List<ThingDefCountClass> required)
        {
            if (map == null || required == null)
                return false;
            // Pre-verify full unreserved, non-forbidden counts before destroying any stack.
            for (int i = 0; i < required.Count; i++)
            {
                int available = 0;
                List<Thing> stacks = map.listerThings.ThingsOfDef(required[i].thingDef);
                for (int s = 0; s < stacks.Count; s++)
                {
                    Thing st = stacks[s];
                    if (st == null || st.Destroyed || !st.Spawned || st.IsForbidden(Faction.OfPlayer))
                        continue;
                    if (map.reservationManager != null && map.reservationManager.IsReservedByAnyoneOf(st, Faction.OfPlayer))
                        continue;
                    available += st.stackCount;
                }
                if (available < required[i].count)
                    return false;
            }
            for (int i = 0; i < required.Count; i++)
            {
                int remaining = required[i].count;
                List<Thing> stacks = map.listerThings.ThingsOfDef(required[i].thingDef);
                for (int s = stacks.Count - 1; s >= 0 && remaining > 0; s--)
                {
                    Thing st = stacks[s];
                    if (st == null || st.Destroyed || !st.Spawned || st.IsForbidden(Faction.OfPlayer))
                        continue;
                    if (map.reservationManager != null && map.reservationManager.IsReservedByAnyoneOf(st, Faction.OfPlayer))
                        continue;
                    int take = Mathf.Min(remaining, st.stackCount);
                    st.SplitOff(take).Destroy(DestroyMode.Vanish);
                    remaining -= take;
                }
            }
            return true;
        }
    }

    public class JobDriver_InstallIFPModule : JobDriver
    {
        Building_FatteningPlatform Platform => job.targetA.Thing as Building_FatteningPlatform;

        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => Platform == null || Platform.QueuedModuleSpec == null);

            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

            Toil install = ToilMaker.MakeToil("InstallIFPModule");
            int baseWork = Platform?.QueuedModuleSpec?.WorkAmount ?? 360;
            bool isTech = FeederIdeologyUtility.IsMetabolicTechnician(pawn);
            install.defaultDuration = Mathf.Max(90, Mathf.RoundToInt(baseWork * (isTech ? 0.55f : 1.0f)));
            install.defaultCompleteMode = ToilCompleteMode.Delay;
            install.WithProgressBarToilDelay(TargetIndex.A);
            install.WithEffect(EffecterDefOf.ConstructMetal, TargetIndex.A);
            SoundDef constructSfx = DefDatabase<SoundDef>.GetNamedSilentFail("Interact_ConstructMetal");
            if (constructSfx != null)
                install.PlaySustainerOrSound(constructSfx);
            install.handlingFacing = true;
            install.tickIntervalAction = delegate (int delta)
            {
                pawn.rotationTracker.FaceTarget(TargetA);
                pawn.skills?.Learn(SkillDefOf.Construction, 0.08f * delta);
            };
            install.AddFinishAction(() =>
            {
                if (Platform == null || Platform.QueuedModuleSpec == null || pawn.CurJob != job)
                    return;
            });
            yield return install;

            yield return Toils_General.Do(() =>
            {
                IFPModuleSpec spec = Platform?.QueuedModuleSpec;
                if (spec == null)
                    return;
                float costMult = FeederIdeologyUtility.IsMetabolicTechnician(pawn) ? 0.80f : 1.0f;
                if (!WorkGiver_InstallIFPModule.ConsumeMaterialsFromMap(Platform.Map, spec.GetRequiredIngredients(costMult)))
                {
                    Messages.Message($"Not enough colony materials to install {spec.Label} ({spec.CostSummary(costMult)}).", new LookTargets(Platform), MessageTypeDefOf.RejectInput, historical: false);
                    return;
                }
                Platform.CompleteModuleInstall(spec.Id, pawn);
            });
        }
    }

    // -------------------------------------------------------------------------
    // Calibrate Occupied IFP (Research / Metabolic Technician Work Job)
    // -------------------------------------------------------------------------
    public class WorkGiver_CalibrateIFP : WorkGiver_Scanner
    {
        public override ThingRequest PotentialWorkThingRequest =>
            ThingRequest.ForDef(DefDatabase<ThingDef>.GetNamedSilentFail("RR_FatteningPlatform"));

        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (!(t is Building_FatteningPlatform platform) || !platform.Occupied || !platform.Powered)
                return false;
            if (!forced && platform.IsCalibrated)
                return false;
            if (t.IsForbidden(pawn) || !pawn.CanReserve(t, 1, -1, null, forced))
                return false;
            return true;
        }

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            JobDef jd = DefDatabase<JobDef>.GetNamedSilentFail("RR_CalibrateIFP");
            return jd != null ? JobMaker.MakeJob(jd, t) : null;
        }
    }

    public class JobDriver_CalibrateIFP : JobDriver
    {
        Building_FatteningPlatform Platform => job.targetA.Thing as Building_FatteningPlatform;

        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => Platform == null || !Platform.Occupied || !Platform.Powered);

            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

            Toil calibrate = ToilMaker.MakeToil("CalibrateIFP");
            bool isTech = FeederIdeologyUtility.IsMetabolicTechnician(pawn);
            calibrate.defaultDuration = isTech ? 180 : 300;
            calibrate.defaultCompleteMode = ToilCompleteMode.Delay;
            calibrate.WithProgressBarToilDelay(TargetIndex.A);
            calibrate.handlingFacing = true;
            calibrate.tickIntervalAction = delegate (int delta)
            {
                pawn.rotationTracker.FaceTarget(TargetA);
                pawn.skills?.Learn(SkillDefOf.Intellectual, 0.10f * delta);
            };
            yield return calibrate;

            yield return Toils_General.Do(() =>
            {
                if (Platform == null || !Platform.Occupied)
                    return;
                Platform.calibrationTicksRemaining = 15000; // 6 in-game hours of +20% digestion & +15% efficiency!
                float baseData = isTech ? 5f : 3f;
                GameComponent_IFPResearch.Instance?.AddData(
                    baseData * Platform.GetExperimentalDataMultiplier(),
                    $"{pawn.LabelShort} calibrated {Platform.UnitDisplayName}",
                    notify: false);
                FleckMaker.ThrowMetaIcon(Platform.Position, Platform.Map, FleckDefOf.IncapIcon);
            });
        }
    }

    // -------------------------------------------------------------------------
    // Size-Scaled Spectator Recreation: "Watching [occupant] get stuffed"
    // -------------------------------------------------------------------------
    public class JoyGiver_VisitFatteningPlatform : JoyGiver
    {
        public override Job TryGiveJob(Pawn pawn)
        {
            if (pawn == null || !pawn.RaceProps.Humanlike || pawn.Map == null)
                return null;

            bool intoWG = WeightOpinionUtility.DisplayedOpinion(pawn) >= WeightOpinion.Like
                || FeederIdeologyUtility.PawnHasFeederMeme(pawn);
            if (!intoWG)
                return null;

            ThingDef platformDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_FatteningPlatform");
            if (platformDef == null)
                return null;

            List<Thing> platforms = pawn.Map.listerThings.ThingsOfDef(platformDef);
            Building_FatteningPlatform best = null;
            float bestScore = -1f;

            for (int i = 0; i < platforms.Count; i++)
            {
                if (!(platforms[i] is Building_FatteningPlatform p) || !p.Occupied || p.HeldPawn == null || p.HeldPawn.Dead)
                    continue;
                if (p.IsForbidden(pawn) || !pawn.CanReserveAndReach(p, PathEndMode.Touch, Danger.None))
                    continue;

                float sizeScore = 1f + (p.HeldPawn.WeightHediff()?.Severity ?? 0f) * 2.5f + (p.IsPumpingRecently ? 1.5f : 0f);
                if (sizeScore > bestScore)
                {
                    bestScore = sizeScore;
                    best = p;
                }
            }

            if (best == null)
                return null;

            return JobMaker.MakeJob(def.jobDef, best);
        }
    }

    public class JobDriver_VisitFatteningPlatform : JobDriver
    {
        Building_FatteningPlatform Platform => job.targetA.Thing as Building_FatteningPlatform;

        public override string GetReport()
        {
            Pawn held = Platform?.HeldPawn;
            if (held != null)
                return Platform.IsPumpingRecently
                    ? $"watching {held.LabelShort} get stuffed."
                    : $"admiring and pampering {held.LabelShort} on the IFP.";
            return base.GetReport();
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => Platform == null || !Platform.Occupied);

            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

            Toil watch = ToilMaker.MakeToil("WatchFatteningPlatform");
            watch.defaultCompleteMode = ToilCompleteMode.Delay;
            watch.defaultDuration = job.def.joyDuration;
            watch.handlingFacing = true;
            watch.tickIntervalAction = delegate (int delta)
            {
                pawn.rotationTracker.FaceTarget(TargetA);
                Pawn held = Platform?.HeldPawn;
                float sev = held?.WeightHediff()?.Severity ?? 0f;
                float pumpingBonus = Platform != null && Platform.IsPumpingRecently ? 0.35f : 0f;
                float sizeMult = 1f + Mathf.Clamp(sev * 0.65f, 0f, 1.85f) + pumpingBonus;
                JoyUtility.JoyTickCheckEnd(pawn, delta, JoyTickFullJoyAction.EndJob, sizeMult, Platform);

                if (held != null && held.needs?.joy != null)
                    held.needs.joy.CurLevel = Mathf.Min(1f, held.needs.joy.CurLevel + 0.00020f * delta);
                if (pawn.IsHashIntervalTick(240, delta) && held != null)
                {
                    FleckMaker.ThrowMetaIcon(Platform.Position, pawn.Map, FleckDefOf.Heart);
                    // Attentive pampering gently boosts psychological conditioning too!
                    WeightConditioningUtility.ApplyConditioningPulse(held, 1.5f, pamperedOrStabilized: true, forcedMode: false, canTriggerGorgingBreak: false);
                    IFPVocalizationUtility.TryDoWatcherBanter(pawn, Platform, held);
                }
            };
            watch.AddFinishAction(() =>
            {
                Pawn held = Platform?.HeldPawn;
                if (held == null || pawn.needs?.mood?.thoughts?.memories == null)
                    return;

                ThoughtDef watchThought = DefDatabase<ThoughtDef>.GetNamedSilentFail("RR_WatchedPlatformStuffing");
                if (watchThought != null)
                {
                    float sev = held.WeightHediff()?.Severity ?? 0f;
                    int stage = sev >= 2.2f ? 3 : (sev >= 1.2f ? 2 : (sev >= 0.45f ? 1 : 0));
                    Thought_Memory mem = ThoughtMaker.MakeThought(watchThought, stage);
                    pawn.needs.mood.thoughts.memories.TryGainMemory(mem);
                }

                // Watching an active session yields a small trickle of observation data!
                if (Platform != null && Platform.IsPumpingRecently)
                {
                    float obsData = FeederIdeologyUtility.IsMetabolicTechnician(pawn) ? 1.5f : 0.5f;
                    GameComponent_IFPResearch.Instance?.AddData(obsData, null, notify: false);
                }
            });
            yield return watch;
        }
    }
}
