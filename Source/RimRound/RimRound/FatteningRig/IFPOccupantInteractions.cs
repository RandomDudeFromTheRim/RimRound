using HarmonyLib;
using RimRound.Comps;
using RimRound.Utilities;
using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimRound.FatteningRig
{
    /// <summary>
    /// Allows colonists standing next to an Industrial Fattening Platform to perform
    /// real RimWorld social/warden interactions with the despawned occupant inside
    /// innerContainer (mirroring how Anomaly handles held entities via platform targets).
    /// </summary>
    [HarmonyPatch(typeof(Pawn_InteractionsTracker), nameof(Pawn_InteractionsTracker.CanInteractNowWith))]
    public static class Patch_InteractionsTracker_CanInteractIFPOccupant
    {
        public static void Postfix(Pawn ___pawn, Pawn recipient, InteractionDef interactionDef, ref bool __result)
        {
            if (__result || ___pawn == null || recipient == null || ___pawn == recipient)
                return;
            if (!(recipient.ParentHolder is Building_FatteningPlatform ifp) || !ifp.Spawned || ifp.Map != ___pawn.Map)
                return;
            if (___pawn.interactions.InteractedTooRecentlyToInteract())
                return;
            if (!___pawn.Position.InHorDistOf(ifp.Position, 3.6f))
                return;
            if (!SocialInteractionUtility.CanInitiateInteraction(___pawn, interactionDef)
                || !SocialInteractionUtility.CanReceiveInteraction(recipient, interactionDef))
                return;
            __result = true;
        }
    }

    internal static class IFPInteractionHelper
    {
        public static InteractionDef ResolvePrisonerInteraction(Pawn prisoner, out bool isRecruitFlow)
        {
            isRecruitFlow = false;
            if (prisoner?.guest?.ExclusiveInteractionMode == null)
                return null;

            PrisonerInteractionModeDef mode = prisoner.guest.ExclusiveInteractionMode;
            if (mode == PrisonerInteractionModeDefOf.AttemptRecruit)
            {
                isRecruitFlow = true;
                return prisoner.guest.Resistance > 0f ? InteractionDefOf.BuildRapport : InteractionDefOf.RecruitAttempt;
            }
            if (mode == PrisonerInteractionModeDefOf.ReduceResistance)
                return prisoner.guest.Resistance > 0f ? InteractionDefOf.BuildRapport : null;
            if (mode == PrisonerInteractionModeDefOf.ReduceWill)
                return prisoner.guest.will > 0f ? InteractionDefOf.ReduceWill : null;
            if (mode == PrisonerInteractionModeDefOf.Enslave)
                return prisoner.guest.will > 0f ? InteractionDefOf.ReduceWill : InteractionDefOf.EnslaveAttempt;
            if (ModsConfig.IdeologyActive && mode.defName == "Convert")
                return InteractionDefOf.ConvertIdeoAttempt;
            if (mode == Defs.PrisonerInteractionModeDefOf.RR_Fatten)
            {
                ThingComp_PawnAttitude att = prisoner.TryGetComp<ThingComp_PawnAttitude>();
                if (att != null && att.GainingResistance > 0f)
                    return Defs.InteractionDefOf.RR_ChatToReduceReluctance;
            }
            return null;
        }

        public static bool CanWardenInteractWithHeldPrisoner(Pawn warden, Building_FatteningPlatform ifp, bool forced)
        {
            if (warden == null || ifp == null || !ifp.Occupied)
                return false;
            Pawn held = ifp.HeldPawn;
            if (held == null || held.Dead || !held.IsPrisonerOfColony || held.guest == null || !held.guest.PrisonerIsSecure)
                return false;
            if (held.InMentalState || !held.Awake())
                return false;
            if (!forced && !held.guest.ScheduledForInteraction)
                return false;
            if (warden.health?.capacities?.CapableOf(PawnCapacityDefOf.Talking) != true)
                return false;
            return ResolvePrisonerInteraction(held, out _) != null;
        }

        public static bool CanVisitOccupant(Pawn visitor, Building_FatteningPlatform ifp, bool forced)
        {
            if (visitor == null || ifp == null || !ifp.Occupied)
                return false;
            Pawn held = ifp.HeldPawn;
            if (held == null || held.Dead || held == visitor || !held.Awake() || held.InMentalState)
                return false;
            if (held.Faction != Faction.OfPlayer && !held.IsPrisonerOfColony && !held.IsSlaveOfColony && !held.IsQuestLodger())
                return false;
            if (!SocialInteractionUtility.CanInitiateInteraction(visitor))
                return false;
            if (!forced && held.needs?.joy != null && held.needs.joy.CurLevelPercentage > 0.85f)
                return false;
            return true;
        }
    }

    // -------------------------------------------------------------------------
    // 1. Tending IFP Occupants (Anomaly WorkGiver_TendEntity pattern)
    // -------------------------------------------------------------------------
    public class WorkGiver_TendIFPOccupant : WorkGiver_Scanner
    {
        private static ThingDef cachedPlatformDef;
        private static ThingDef PlatformDef => cachedPlatformDef ?? (cachedPlatformDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_FatteningPlatform"));

        public override ThingRequest PotentialWorkThingRequest =>
            PlatformDef != null ? ThingRequest.ForDef(PlatformDef) : ThingRequest.ForGroup(ThingRequestGroup.Undefined);

        public override PathEndMode PathEndMode => PathEndMode.ClosestTouch;

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (!(t is Building_FatteningPlatform ifp) || !ifp.Occupied)
                return false;
            Pawn held = ifp.HeldPawn;
            if (held == null || held.Dead)
                return false;
            if (!forced && !HealthAIUtility.ShouldBeTendedNowByPlayer(held))
                return false;
            if (forced && (held.health == null || !held.health.HasHediffsNeedingTend()))
                return false;
            return pawn.CanReserve(ifp, 1, -1, null, forced);
        }

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (!(t is Building_FatteningPlatform ifp) || !ifp.Occupied)
                return null;
            Pawn held = ifp.HeldPawn;
            if (held == null || held.Dead)
                return null;
            JobDef jd = DefDatabase<JobDef>.GetNamedSilentFail("RR_TendIFPOccupant");
            if (jd == null)
                return null;
            Thing med = HealthAIUtility.FindBestMedicine(pawn, held);
            return JobMaker.MakeJob(jd, ifp, med != null ? (LocalTargetInfo)med : LocalTargetInfo.Invalid);
        }
    }

    public class JobDriver_TendIFPOccupant : JobDriver
    {
        private bool usesMedicine;
        private const int MaxMedicineReservations = 10;

        private Building_FatteningPlatform Platform => TargetThingA as Building_FatteningPlatform;
        private Pawn InnerPawn => Platform?.HeldPawn;
        private Thing MedicineUsed => job.targetB.Thing;
        private bool IsMedicineInDoctorInventory => MedicineUsed != null && pawn.inventory != null && pawn.inventory.Contains(MedicineUsed);

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref usesMedicine, "usesMedicine", false);
        }

        public override void Notify_Starting()
        {
            base.Notify_Starting();
            usesMedicine = MedicineUsed != null;
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            if (!pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed))
                return false;
            if (usesMedicine && InnerPawn != null)
            {
                int canReserve = pawn.Map.reservationManager.CanReserveStack(pawn, MedicineUsed, MaxMedicineReservations);
                if (canReserve <= 0)
                    return false;
                int stackCount = Mathf.Min(canReserve, Medicine.GetMedicineCountToFullyHeal(InnerPawn));
                if (!pawn.Reserve(MedicineUsed, job, MaxMedicineReservations, stackCount, null, errorOnFailed))
                    return false;
            }
            return true;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() =>
            {
                Pawn inner = InnerPawn;
                if (inner == null || inner.Dead || inner.Destroyed)
                    return true;
                if (MedicineUsed != null && inner.playerSettings != null && !inner.playerSettings.medCare.AllowsMedicine(MedicineUsed.def))
                    return true;
                return false;
            });
            AddEndCondition(() =>
            {
                Pawn inner = InnerPawn;
                if (inner == null || inner.Dead)
                    return JobCondition.Incompletable;
                if (HealthAIUtility.ShouldBeTendedNowByPlayer(inner))
                    return JobCondition.Ongoing;
                return (job.playerForced && inner.health.HasHediffsNeedingTend()) ? JobCondition.Ongoing : JobCondition.Succeeded;
            });

            Toil reserveMedicine = null;
            Toil gotoToil = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch).FailOnSomeonePhysicallyInteracting(TargetIndex.A);
            if (usesMedicine)
            {
                List<Toil> medToils = JobDriver_TendPatient.CollectMedicineToils(pawn, InnerPawn, job, gotoToil, out reserveMedicine);
                foreach (Toil item in medToils)
                    yield return item;
            }

            yield return gotoToil;
            int ticks = Mathf.Max(60, (int)(1f / Mathf.Max(0.1f, pawn.GetStatValue(StatDefOf.MedicalTendSpeed)) * 600f));
            Toil waitToil = Toils_General.WaitWith(TargetIndex.A, ticks, useProgressBar: true, maintainPosture: false, maintainSleep: false, TargetIndex.A);
            waitToil.activeSkill = () => SkillDefOf.Medicine;
            waitToil.FailOnCannotTouch(TargetIndex.A, PathEndMode.ClosestTouch)
                .WithProgressBarToilDelay(TargetIndex.A)
                .PlaySustainerOrSound(SoundDefOf.Interact_Tend);

            yield return Toils_Jump.JumpIf(waitToil, () => !usesMedicine || !IsMedicineInDoctorInventory);
            yield return Toils_Tend.PickupMedicine(TargetIndex.B, InnerPawn).FailOnDestroyedOrNull(TargetIndex.B);
            yield return waitToil;
            yield return Toils_Tend.FinalizeTend(InnerPawn);
            if (usesMedicine)
                yield return JobDriver_TendPatient.FindMoreMedicineToil(pawn, InnerPawn, TargetIndex.B, job, reserveMedicine);
            yield return Toils_Jump.Jump(gotoToil);
        }

        public override string GetReport()
        {
            return JobUtility.GetResolvedJobReport(job.def.reportString, InnerPawn, job.targetB, job.targetC);
        }
    }

    public class Alert_IFPOccupantNeedsTend : Alert
    {
        private readonly List<Thing> culprits = new List<Thing>();

        public Alert_IFPOccupantNeedsTend()
        {
            defaultLabel = "IFP occupant needs tending";
            defaultExplanation = "A pawn restrained on an industrial fattening platform has wounds or illnesses that urgently need medical tending.";
            defaultPriority = AlertPriority.High;
        }

        public override AlertReport GetReport()
        {
            culprits.Clear();
            List<Map> maps = Find.Maps;
            for (int m = 0; m < maps.Count; m++)
            {
                foreach (Pawn p in Building_FatteningPlatform.EnumerateHeldPawnsOnMap(maps[m]))
                {
                    if (p != null && !p.Dead && HealthAIUtility.ShouldBeTendedNowByPlayerUrgent(p) && p.ParentHolder is Building_FatteningPlatform ifp)
                        culprits.Add(ifp);
                }
            }
            return AlertReport.CulpritsAre(culprits);
        }
    }

    // -------------------------------------------------------------------------
    // 2. Warden Prisoner Interactions on IFP (Recruit, Resistance, Will, Enslave, Convert, Reluctance)
    // -------------------------------------------------------------------------
    public class WorkGiver_Warden_IFPPrisoner : WorkGiver_Scanner
    {
        private static ThingDef cachedPlatformDef;
        private static ThingDef PlatformDef => cachedPlatformDef ?? (cachedPlatformDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_FatteningPlatform"));

        public override ThingRequest PotentialWorkThingRequest =>
            PlatformDef != null ? ThingRequest.ForDef(PlatformDef) : ThingRequest.ForGroup(ThingRequestGroup.Undefined);

        public override PathEndMode PathEndMode => PathEndMode.ClosestTouch;

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (!(t is Building_FatteningPlatform ifp))
                return false;
            if (!IFPInteractionHelper.CanWardenInteractWithHeldPrisoner(pawn, ifp, forced))
                return false;
            return pawn.CanReserve(ifp, 1, -1, null, forced);
        }

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (!(t is Building_FatteningPlatform ifp))
                return null;
            JobDef jd = DefDatabase<JobDef>.GetNamedSilentFail("RR_InteractIFPPrisoner");
            return jd != null ? JobMaker.MakeJob(jd, ifp) : null;
        }
    }

    public class JobDriver_InteractIFPPrisoner : JobDriver
    {
        private Building_FatteningPlatform Platform => TargetThingA as Building_FatteningPlatform;
        private Pawn HeldPrisoner => Platform?.HeldPawn;

        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() =>
            {
                Pawn held = HeldPrisoner;
                return held == null || held.Dead || !held.IsPrisonerOfColony || held.guest == null || !held.guest.PrisonerIsSecure || held.InMentalState || !held.Awake();
            });

            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch);
            yield return Toils_Interpersonal.WaitToBeAbleToInteract(pawn);

            Toil interact = ToilMaker.MakeToil("InteractIFPPrisoner");
            interact.initAction = delegate
            {
                Pawn held = HeldPrisoner;
                if (held == null)
                    return;
                InteractionDef intDef = IFPInteractionHelper.ResolvePrisonerInteraction(held, out _);
                if (intDef == null)
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }
                if (pawn.interactions.TryInteractWith(held, intDef))
                {
                    pawn.records?.Increment(RecordDefOf.PrisonersChatted);
                    held.mindState.lastAssignedInteractTime = Find.TickManager.TicksGame;
                    held.mindState.interactionsToday++;
                }
            };
            interact.tickIntervalAction = delegate (int delta)
            {
                if (Platform != null)
                    pawn.rotationTracker.FaceCell(Platform.Position);
                pawn.GainComfortFromCellIfPossible(delta);
            };
            interact.handlingFacing = true;
            interact.socialMode = RandomSocialMode.Off;
            interact.defaultCompleteMode = ToilCompleteMode.Delay;
            interact.defaultDuration = 350;
            interact.activeSkill = () => SkillDefOf.Social;
            yield return interact;
        }

        public override string GetReport()
        {
            Pawn held = HeldPrisoner;
            return held != null ? $"interacting with {held.LabelShort}." : base.GetReport();
        }
    }

    // -------------------------------------------------------------------------
    // 3. Bedbound / Social Visiting for IFP Occupants (colonists, slaves, guests, prisoners)
    // -------------------------------------------------------------------------
    public class WorkGiver_VisitIFPOccupant : WorkGiver_Scanner
    {
        private static ThingDef cachedPlatformDef;
        private static ThingDef PlatformDef => cachedPlatformDef ?? (cachedPlatformDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_FatteningPlatform"));

        public override ThingRequest PotentialWorkThingRequest =>
            PlatformDef != null ? ThingRequest.ForDef(PlatformDef) : ThingRequest.ForGroup(ThingRequestGroup.Undefined);

        public override PathEndMode PathEndMode => PathEndMode.ClosestTouch;

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (!(t is Building_FatteningPlatform ifp))
                return false;
            if (!IFPInteractionHelper.CanVisitOccupant(pawn, ifp, forced))
                return false;
            return pawn.CanReserve(ifp, 1, -1, null, forced);
        }

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (!(t is Building_FatteningPlatform ifp))
                return null;
            JobDef jd = DefDatabase<JobDef>.GetNamedSilentFail("RR_VisitIFPOccupant");
            if (jd == null)
                return null;
            Job job = JobMaker.MakeJob(jd, ifp);
            job.ignoreJoyTimeAssignment = true;
            return job;
        }
    }

    public class JoyGiver_VisitIFPOccupant : JoyGiver
    {
        public override Job TryGiveJob(Pawn pawn)
        {
            if (pawn?.Map == null || !SocialInteractionUtility.CanInitiateInteraction(pawn))
                return null;
            ThingDef platformDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_FatteningPlatform");
            if (platformDef == null)
                return null;
            List<Thing> platforms = pawn.Map.listerThings.ThingsOfDef(platformDef);
            for (int i = 0; i < platforms.Count; i++)
            {
                if (platforms[i] is Building_FatteningPlatform ifp
                    && IFPInteractionHelper.CanVisitOccupant(pawn, ifp, forced: false)
                    && pawn.CanReserveAndReach(ifp, PathEndMode.ClosestTouch, Danger.Some))
                {
                    return JobMaker.MakeJob(def.jobDef, ifp);
                }
            }
            return null;
        }
    }

    public class JobDriver_VisitIFPOccupant : JobDriver
    {
        private Building_FatteningPlatform Platform => TargetThingA as Building_FatteningPlatform;
        private Pawn Occupant => Platform?.HeldPawn;

        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => Occupant == null || Occupant.Dead || !Occupant.Awake() || Occupant.InMentalState);

            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch);
            yield return Toils_Interpersonal.WaitToBeAbleToInteract(pawn);

            Toil visit = ToilMaker.MakeToil("VisitIFPOccupant");
            visit.tickIntervalAction = delegate (int delta)
            {
                Pawn occ = Occupant;
                if (occ == null)
                    return;

                occ.needs?.joy?.GainJoy(job.def.joyGainRate * 0.000144f * delta, job.def.joyKind ?? JoyKindDefOf.Social);
                if (pawn.IsHashIntervalTick(320, delta) && pawn.interactions.CanInteractNowWith(occ))
                {
                    InteractionDef intDef = Rand.Value < 0.8f ? InteractionDefOf.Chitchat : InteractionDefOf.DeepTalk;
                    pawn.interactions.TryInteractWith(occ, intDef);
                }
                if (Platform != null)
                    pawn.rotationTracker.FaceCell(Platform.Position);
                pawn.GainComfortFromCellIfPossible(delta);
                if (pawn.needs?.joy != null && JoyUtility.JoyTickCheckEnd(pawn, delta, JoyTickFullJoyAction.None)
                    && pawn.needs.joy.CurLevelPercentage > 0.9999f
                    && (occ.needs?.joy == null || occ.needs.joy.CurLevelPercentage > 0.9999f))
                {
                    EndJobWith(JobCondition.Succeeded);
                }
            };
            visit.handlingFacing = true;
            visit.socialMode = RandomSocialMode.Off;
            visit.defaultCompleteMode = ToilCompleteMode.Delay;
            visit.defaultDuration = job.def.joyDuration > 0 ? job.def.joyDuration : 1200;
            yield return visit;
        }

        public override string GetReport()
        {
            Pawn occ = Occupant;
            return occ != null ? $"keeping {occ.LabelShort} company." : base.GetReport();
        }
    }
}
