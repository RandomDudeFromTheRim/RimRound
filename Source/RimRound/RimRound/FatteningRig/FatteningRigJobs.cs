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
            // StartCarryThing despawns the target pawn. Like the Subcore
            // Ripscanner, only the destination must remain spawned throughout.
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
                // Leave the pawn in the carrier's ThingOwner until the
                // platform accepts it. Verse handles a failed job's drop.
                if (!IsCarryingVictim() || Platform == null || !Platform.TryAcceptPawn(Victim))
                    EndJobWith(JobCondition.Incompletable);
            });
        }

        private bool IsCarryingVictim() =>
            Victim != null && pawn.carryTracker?.CarriedThing == Victim;
    }

    /// <summary>
    /// Size-scaled recreation: colonists who enjoy weight visit an occupied Fattening Platform
    /// to admire, pamper, rub the pawn's belly, or chat — giving joy and social need scaled by size.
    /// </summary>
    public class JoyGiver_VisitFatteningPlatform : JoyGiver
    {
        public override Job TryGiveJob(Pawn pawn)
        {
            if (pawn == null || !pawn.RaceProps.Humanlike || pawn.Map == null)
                return null;
            if (WeightOpinionUtility.DisplayedOpinion(pawn) < WeightOpinion.Like)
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

                float sizeScore = 1f + (p.HeldPawn.WeightHediff()?.Severity ?? 0f) * 2f;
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

        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => Platform == null || !Platform.Occupied);

            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

            Toil pamper = ToilMaker.MakeToil("PamperPlatformOccupant");
            pamper.defaultCompleteMode = ToilCompleteMode.Delay;
            pamper.defaultDuration = job.def.joyDuration;
            pamper.handlingFacing = true;
            pamper.tickIntervalAction = delegate (int delta)
            {
                pawn.rotationTracker.FaceTarget(TargetA);
                Pawn held = Platform?.HeldPawn;
                float sizeMult = 1f + Mathf.Clamp((held?.WeightHediff()?.Severity ?? 0f) * 0.5f, 0f, 1.5f);
                JoyUtility.JoyTickCheckEnd(pawn, delta, JoyTickFullJoyAction.EndJob, sizeMult, Platform);
                if (held != null && held.needs?.joy != null)
                    held.needs.joy.CurLevel = Mathf.Min(1f, held.needs.joy.CurLevel + 0.00015f * delta);
                if (pawn.IsHashIntervalTick(300, delta) && held != null)
                    FleckMaker.ThrowMetaIcon(Platform.Position, pawn.Map, FleckDefOf.Heart);
            };
            yield return pamper;
        }
    }
}
