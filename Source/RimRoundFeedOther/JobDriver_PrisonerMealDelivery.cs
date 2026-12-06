using System.Collections.Generic;
using RimRound.FeedingTube;
using RimWorld;
using Verse;
using Verse.AI;

namespace RimRound.FeedOther
{
    /// <summary>
    /// Delivers one controlled food serving to a prisoner and starts the saved
    /// two-hour delivery cooldown only after the food is successfully dropped.
    /// </summary>
    public class JobDriver_PrisonerMealDelivery : JobDriver
    {
        private bool usingNutrientPasteDispenser;
        private bool usingFoodNetworkFaucet;
        private bool eatingFromInventory;

        private Pawn Deliveree => job.targetB.Pawn;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(
                ref usingNutrientPasteDispenser,
                "usingNutrientPasteDispenser",
                false);
            Scribe_Values.Look(
                ref usingFoodNetworkFaucet,
                "usingFoodNetworkFaucet",
                false);
            Scribe_Values.Look(
                ref eatingFromInventory,
                "eatingFromInventory",
                false);
        }

        public override void Notify_Starting()
        {
            base.Notify_Starting();
            usingNutrientPasteDispenser =
                TargetThingA is Building_NutrientPasteDispenser;
            usingFoodNetworkFaucet =
                FeedOtherUtility.IsFoodNetworkFaucet(TargetThingA);
            eatingFromInventory = pawn.inventory != null &&
                pawn.inventory.Contains(TargetThingA);
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            if (usingFoodNetworkFaucet || FeedOtherUtility.IsFoodNetworkFaucet(TargetThingA))
            {
                return Deliveree != null && pawn.Reserve(
                    Deliveree,
                    job,
                    1,
                    -1,
                    null,
                    errorOnFailed);
            }

            return pawn.Reserve(
                Deliveree,
                job,
                1,
                -1,
                null,
                errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.B);

            if (eatingFromInventory)
            {
                yield return Toils_Misc.TakeItemFromInventoryToCarrier(
                    pawn,
                    TargetIndex.A);
            }
            else if (usingNutrientPasteDispenser)
            {
                yield return Toils_Goto.GotoThing(
                        TargetIndex.A,
                        PathEndMode.InteractionCell)
                    .FailOnForbidden(TargetIndex.A);
                yield return Toils_Ingest.TakeMealFromDispenser(
                    TargetIndex.A,
                    pawn);
            }
            else if (usingFoodNetworkFaucet)
            {
                yield return Toils_Goto.GotoThing(
                        TargetIndex.A,
                        PathEndMode.InteractionCell)
                    .FailOnDespawnedNullOrForbidden(TargetIndex.A);

                Toil takeNetworkMeal = ToilMaker.MakeToil("TakePrisonerDeliveryFromFoodNetwork");
                takeNetworkMeal.initAction = delegate
                {
                    Pawn actor = takeNetworkMeal.actor;
                    Building_FoodFaucet faucet = actor?.CurJob?.GetTarget(TargetIndex.A).Thing as Building_FoodFaucet;
                    if (actor == null || faucet == null ||
                        !FeedOtherMod.Settings.foodNetworkV2Enabled ||
                        actor.carryTracker == null ||
                        actor.carryTracker.CarriedThing != null)
                    {
                        actor?.jobs?.curDriver?.EndJobWith(JobCondition.Incompletable);
                        return;
                    }

                    actor.rotationTracker.FaceTarget(faucet);
                    Thing serving = FoodNetworkV2ServingUtility.TryDispenseOneMeal(faucet);
                    if (serving == null || !actor.carryTracker.TryStartCarry(serving))
                    {
                        if (serving != null && !serving.Destroyed)
                        {
                            FoodNetworkV2ServingUtility.TryReturnToNetwork(faucet, serving);
                            serving.Destroy(DestroyMode.Vanish);
                        }
                        actor.jobs.curDriver.EndJobWith(JobCondition.Incompletable);
                        return;
                    }

                    actor.CurJob.SetTarget(TargetIndex.A, actor.carryTracker.CarriedThing);
                    actor.CurJob.count = 1;
                };
                takeNetworkMeal.defaultCompleteMode = ToilCompleteMode.Delay;
                takeNetworkMeal.defaultDuration = Building_NutrientPasteDispenser.CollectDuration;
                yield return takeNetworkMeal;
            }
            else
            {
                yield return Toils_Ingest.ReserveFoodFromStackForIngesting(
                    TargetIndex.A,
                    Deliveree);
                yield return Toils_Goto.GotoThing(
                        TargetIndex.A,
                        PathEndMode.ClosestTouch)
                    .FailOnForbidden(TargetIndex.A);
                yield return Toils_Ingest.PickupIngestible(
                    TargetIndex.A,
                    Deliveree);
            }

            Toil carryToCell = ToilMaker.MakeToil("CarryPrisonerMealToCell");
            carryToCell.initAction = delegate
            {
                Pawn actor = carryToCell.actor;
                actor.pather.StartPath(actor.CurJob.targetC, PathEndMode.OnCell);
            };
            carryToCell.defaultCompleteMode = ToilCompleteMode.PatherArrival;
            carryToCell.FailOnDestroyedNullOrForbidden(TargetIndex.B);
            carryToCell.AddFailCondition(delegate
            {
                if (!pawn.IsCarryingThing(job.targetA.Thing))
                {
                    return true;
                }

                Pawn prisoner = job.targetB.Pawn;
                return prisoner == null || !prisoner.IsPrisonerOfColony ||
                    prisoner.guest == null ||
                    !prisoner.guest.CanBeBroughtFood;
            });
            yield return carryToCell;

            Toil dropMeal = ToilMaker.MakeToil("DropPrisonerMeal");
            dropMeal.initAction = delegate
            {
                Thing dropped;
                if (pawn.carryTracker.TryDropCarriedThing(
                        pawn.CurJob.targetC.Cell,
                        ThingPlaceMode.Direct,
                        out dropped))
                {
                    FeedOtherCooldownComponent.NotifyPrisonerMealDelivered(
                        Deliveree);
                }
            };
            dropMeal.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return dropMeal;
        }
    }
}
