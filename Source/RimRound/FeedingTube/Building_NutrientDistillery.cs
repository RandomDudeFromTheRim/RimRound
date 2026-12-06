using RimRound.Comps;
using RimRound.FeedingTube.Comps;
using RimRound.FeedingTube.Utilities;
using RimRound.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace RimRound.FeedingTube
{
    public class Building_NutrientDistillery : Building
    {
        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            this.trader = base.GetComp<FoodNetTrader_ThingComp>();
        }

        protected override void Tick()
        {
            base.Tick();
            ProcessFood();
        }

        public override string GetInspectString()
        {
            string description = base.GetInspectString();

            description += $"\nTarget nutrition density: {1/targetRatio:f1}";

            return description;
        }

        public override void ExposeData()
        {
            base.ExposeData();

            Scribe_Values.Look<float>(ref targetRatio, "targetRatio", 1);
        }


        public override IEnumerable<Gizmo> GetGizmos() 
        {
            foreach (Gizmo g in base.GetGizmos())
                yield return g;

            yield return new Command_Action
            {
                defaultLabel = "RR_FT_IncreaseDensityLabel".Translate(),
                defaultDesc = "RR_FT_IncreaseDensityDesc".Translate(),
                icon = RimRound.Utilities.Resources.PLUS_TEXTURE,
                action = () => AdjustTargetDensity(+GetDensityStep())
            };

            yield return new Command_Action
            {
                defaultLabel = "RR_FT_DecreaseDensityLabel".Translate(),
                defaultDesc = "RR_FT_DecreaseDensityDesc".Translate(),
                icon = RimRound.Utilities.Resources.MINUS_TEXTURE,
                action = () => AdjustTargetDensity(-GetDensityStep())
            };
        }

        private static float GetDensityStep()
        {
            if (Event.current?.control == true)
                return 1.0f;
            if (Event.current?.shift == true)
                return 0.5f;
            return 0.1f;
        }

        private void AdjustTargetDensity(float delta)
        {
            float minDensity = 1f / maxAllowedRatio;
            float maxDensity = 1f / minAllowedRatio;
            float currentDensity = 1f / Mathf.Max(0.0001f, targetRatio);

            if (delta > 0f && targetRatio <= minAllowedRatio)
            {
                MoteMaker.ThrowText(this.Position.ToVector3(), this.Map, "RR_FT_MaximumDensity".Translate());
                return;
            }
            if (delta < 0f && targetRatio >= maxAllowedRatio)
            {
                MoteMaker.ThrowText(this.Position.ToVector3(), this.Map, "RR_FT_MinimumDensity".Translate());
                return;
            }

            RimRound.Utilities.Resources.gizmoClick.PlayOneShotOnCamera(null);
            float newDensity = Mathf.Clamp(currentDensity + delta, minDensity, maxDensity);
            targetRatio = Mathf.Clamp(1f / newDensity, minAllowedRatio, maxAllowedRatio);

            float actualDelta = (1f / targetRatio) - currentDensity;
            string sign = actualDelta >= 0f ? "+" : "";
            MoteMaker.ThrowText(this.Position.ToVector3(), this.Map, $"{sign}{actualDelta:f1}");
        }

        private bool CanProcessNow 
        {
            get
            {
                Pair<FoodNet, FoodNet> foodNets = GetFoodNets();
                bool foodNetsAreNull = foodNets.First == null || foodNets.Second == null;

                if (foodNetsAreNull)
                    return false;

                FoodNet inputNet = foodNets.First;
                FoodNet outputNet = foodNets.Second;

                bool nutritionDensityOnOutputNotMaxed = outputNet.FullnessToNutritionRatio - maxAllowedRatio <= 0 + FeedingTubeUtility.MinRQ;
                bool nutritionDensityOnOutputNotBelowMinimum = outputNet.FullnessToNutritionRatio - minAllowedRatio >= 0 - FeedingTubeUtility.MinRQ || outputNet.Stored <= FeedingTubeUtility.MinRQ;

                bool isEnoughFoodToProcess = inputNet.Stored * (inputNet.NutritionToFullnessRatio) >= amountOfNutritionToProcessPerOperation;
                
                bool isRoomForOutput = _IsRoomForOutput(inputNet, outputNet);


                return trader.IsOn &&
                trader.CanBeOn &&
                trader.TransmitsFoodNow &&
                nutritionDensityOnOutputNotMaxed &&
                nutritionDensityOnOutputNotBelowMinimum &&
                isEnoughFoodToProcess &&
                isRoomForOutput;
            }
        }

        private bool _IsRoomForOutput(FoodNet inputNet, FoodNet outputNet)
        {
            float volumeFromSource = amountOfNutritionToProcessPerOperation * inputNet.FullnessToNutritionRatio;
            float volumeAtDestination = amountOfNutritionToProcessPerOperation * targetRatio;

            if (inputNet.id == outputNet.id)
            {
                return (inputNet.StorageCapacity - inputNet.Stored + volumeFromSource) >= volumeAtDestination - FeedingTubeUtility.MinRQ;
            }
            else
            {
                return volumeAtDestination <= (outputNet.StorageCapacity - outputNet.Stored) + FeedingTubeUtility.MinRQ;
            }
        }

        private Pair<FoodNet, FoodNet> GetFoodNets() 
        {
            if (Map == null)
                return new Pair<FoodNet, FoodNet>(null, null);

            IntVec3 inputLoc = base.Position + IntVec3.West + IntVec3.South;
            IntVec3 outputLoc = base.Position + 2 * IntVec3.East + IntVec3.South;
            var netMgr = FoodTransmitter_NetManager.For(this.Map);
            return new Pair<FoodNet, FoodNet>(
                inputLoc.InBounds(this.Map) ? netMgr?.FoodNetAt(inputLoc) : null,
                outputLoc.InBounds(this.Map) ? netMgr?.FoodNetAt(outputLoc) : null);
        }

        private bool ShouldProcessFood 
        {
            get 
            {
                return CanProcessNow;
            }
        }

        private void ProcessFood() 
        {
            if (Utilities.FeedingTubeUtility.IsHashIntervalTick((int)processingFrequency) && ShouldProcessFood) 
            {
                Pair<FoodNet, FoodNet> foodNets = GetFoodNets();
                FoodNet inputNet = foodNets.First;
                FoodNet outputNet = foodNets.Second;
                if (inputNet == null || outputNet == null)
                    return;

                float inputFtnRatio = inputNet.FullnessToNutritionRatio;
                float inputNtfRatio = inputNet.NutritionToFullnessRatio;
                if (inputFtnRatio <= 0f || inputNtfRatio <= 0f)
                    return;

                float amountOfNutritionToAttemptExtract = amountOfNutritionToProcessPerOperation * inputFtnRatio;
                float volumeOfFoodToBeProcessed = amountOfNutritionToAttemptExtract - inputNet.Drain(amountOfNutritionToAttemptExtract);

                float nutritionSuccessfullyExtractedFromInput = volumeOfFoodToBeProcessed * inputNtfRatio;
                float volumeToBeOutput = nutritionSuccessfullyExtractedFromInput * targetRatio;

                outputNet.Fill(volumeToBeOutput, targetRatio);
            }
        }


        FoodNetTrader_ThingComp trader;

        //amount of ticks between processing
        float processingFrequency = 60;

        float targetRatio = 1f;
        float minAllowedRatio = 0.1f;
        float maxAllowedRatio = 10f;
        float amountOfNutritionToProcessPerOperation = 0.1f;
    }
}
