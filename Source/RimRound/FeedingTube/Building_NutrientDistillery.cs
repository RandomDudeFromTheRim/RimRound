using RimRound.ComplexLogistics;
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
        private static readonly float[] DensityPresets = new[] { 1.0f, 2.5f, 5.0f, 10.0f };

        public static void GetPortCells(IntVec3 center, Rot4 rot, IntVec2 size, out IntVec3 inputCell, out IntVec3 outputCell)
        {
            CellRect rect = GenAdj.OccupiedRect(center, rot, size);
            if (rot == Rot4.East)
            {
                inputCell = new IntVec3(rect.minX, 0, rect.maxZ + 1);
                outputCell = new IntVec3(rect.minX, 0, rect.minZ - 1);
            }
            else if (rot == Rot4.South)
            {
                inputCell = new IntVec3(rect.maxX + 1, 0, rect.maxZ);
                outputCell = new IntVec3(rect.minX - 1, 0, rect.maxZ);
            }
            else if (rot == Rot4.West)
            {
                inputCell = new IntVec3(rect.maxX, 0, rect.minZ - 1);
                outputCell = new IntVec3(rect.maxX, 0, rect.maxZ + 1);
            }
            else // Rot4.North (preserves exact legacy port cells: West+South and 2*East+South)
            {
                inputCell = new IntVec3(rect.minX - 1, 0, rect.minZ);
                outputCell = new IntVec3(rect.maxX + 1, 0, rect.minZ);
            }
        }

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
            StringBuilder sb = new StringBuilder(base.GetInspectString());
            float targetDensity = 1f / Mathf.Max(0.0001f, targetRatio);
            sb.Append($"\nTarget nutrition density: {targetDensity:F1}x ({targetRatio:F2} L/nut)");

            if (Map != null && !FoodNetworkAccess.UsingV2Network)
            {
                Pair<FoodNet, FoodNet> nets = GetFoodNets();
                PipeSystem.PipeNet dairyIn = GetInputDairyNet();
                string inputSource = nets.First != null ? $"FoodNet ({nets.First.NutritionToFullnessRatio:F1}x)"
                    : (dairyIn != null ? $"Dairy Pipe ({dairyIn.Stored:F0} milk)" : "None");
                string outputStatus = nets.Second != null
                    ? $"{nets.Second.Stored:F1}L / {nets.Second.StorageCapacity:F0}L ({nets.Second.NutritionToFullnessRatio:F1}x)"
                    : "No output pipe";
                sb.Append($"\nIn: {inputSource} → Out: {outputStatus}");
            }

            return sb.ToString().TrimEndNewlines();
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

            float curDensity = 1f / Mathf.Max(0.0001f, targetRatio);
            yield return new Command_Action
            {
                defaultLabel = $"Preset: {curDensity:F1}x",
                defaultDesc = "Cycle output concentration preset (1.0x / 2.5x / 5.0x / 10.0x). Right-click to pick directly. Concentrated slurry minimizes tube Diluted Acid and boosts Hydro-Gel Polymer synthesis.",
                icon = RimRound.Utilities.Resources.FILL_STOMACH_ICON,
                action = () =>
                {
                    if (Event.current?.button == 1)
                    {
                        List<FloatMenuOption> opts = new List<FloatMenuOption>();
                        for (int i = 0; i < DensityPresets.Length; i++)
                        {
                            float d = DensityPresets[i];
                            opts.Add(new FloatMenuOption($"{d:F1}x density ({1f / d:F2} L/nut)", () => SetTargetDensity(d)));
                        }
                        Find.WindowStack.Add(new FloatMenu(opts));
                    }
                    else
                    {
                        float next = DensityPresets[0];
                        for (int i = 0; i < DensityPresets.Length; i++)
                        {
                            if (DensityPresets[i] > curDensity + 0.05f)
                            {
                                next = DensityPresets[i];
                                break;
                            }
                        }
                        SetTargetDensity(next);
                    }
                }
            };
        }

        private void SetTargetDensity(float density)
        {
            float clamped = Mathf.Clamp(density, 1f / maxAllowedRatio, 1f / minAllowedRatio);
            targetRatio = Mathf.Clamp(1f / clamped, minAllowedRatio, maxAllowedRatio);
            RimRound.Utilities.Resources.gizmoClick.PlayOneShotOnCamera(null);
            if (Map != null)
                MoteMaker.ThrowText(this.Position.ToVector3(), this.Map, $"{1f / targetRatio:F1}x");
        }

        private static float GetDensityStep()
        {
            if (Event.current?.control == true)
                return 2.0f;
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

        private bool IsPoweredAndOnline =>
            trader != null && trader.IsOn && trader.CanBeOn && trader.TransmitsFoodNow;

        private bool _IsRoomForOutput(FoodNet inputNet, FoodNet outputNet)
        {
            float volumeFromSource = inputNet != null ? amountOfNutritionToProcessPerOperation * inputNet.FullnessToNutritionRatio : 0f;
            float volumeAtDestination = amountOfNutritionToProcessPerOperation * targetRatio;

            if (inputNet != null && inputNet.id == outputNet.id)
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

            GetPortCells(base.Position, base.Rotation, def.size, out IntVec3 inputLoc, out IntVec3 outputLoc);
            var netMgr = FoodTransmitter_NetManager.For(this.Map);
            return new Pair<FoodNet, FoodNet>(
                inputLoc.InBounds(this.Map) ? netMgr?.FoodNetAt(inputLoc) : null,
                outputLoc.InBounds(this.Map) ? netMgr?.FoodNetAt(outputLoc) : null);
        }

        private PipeSystem.PipeNet GetInputDairyNet()
        {
            if (Map == null)
                return null;

            GetPortCells(base.Position, base.Rotation, def.size, out IntVec3 inputLoc, out _);
            if (!inputLoc.InBounds(Map))
                return null;

            PipeSystem.PipeNetDef dairyDef = DefDatabase<PipeSystem.PipeNetDef>.GetNamedSilentFail(FluxLogisticsUtility.DairyNetDefName);
            if (dairyDef == null)
                return null;

            return Map.GetComponent<PipeSystem.PipeNetManager>()?.GetPipeNetAt(inputLoc, dairyDef);
        }

        public float DairyNutritionAvailable => (GetInputDairyNet()?.Stored ?? 0f) * 0.10f;

        public bool TryDistillDairy(float nutrition, Func<float, bool> store)
        {
            var dairy = GetInputDairyNet();
            float units = nutrition / 0.10f;
            if (dairy == null || units <= 0f || dairy.Stored < units)
                return false;

            dairy.DrawAmongStorage(units, out float drawn, null);
            if (drawn <= 0f)
                return false;
            if (store(drawn * 0.10f))
                return true;
            dairy.DistributeAmongStorage(drawn, out _);
            return false;
        }

        private void ProcessFood() 
        {
            if (!Utilities.FeedingTubeUtility.IsHashIntervalTick((int)processingFrequency) || !IsPoweredAndOnline)
                return;

            Pair<FoodNet, FoodNet> foodNets = GetFoodNets();
            FoodNet inputNet = foodNets.First;
            FoodNet outputNet = foodNets.Second;
            if (outputNet == null)
                return;

            bool outputDensityOk =
                (outputNet.FullnessToNutritionRatio - maxAllowedRatio <= FeedingTubeUtility.MinRQ) &&
                (outputNet.FullnessToNutritionRatio - minAllowedRatio >= -FeedingTubeUtility.MinRQ || outputNet.Stored <= FeedingTubeUtility.MinRQ);
            if (!outputDensityOk)
                return;

            // 1. Primary FoodNet -> FoodNet distillation
            if (inputNet != null &&
                inputNet.Stored * inputNet.NutritionToFullnessRatio >= amountOfNutritionToProcessPerOperation &&
                _IsRoomForOutput(inputNet, outputNet))
            {
                float inputFtnRatio = inputNet.FullnessToNutritionRatio;
                float inputNtfRatio = inputNet.NutritionToFullnessRatio;
                if (inputFtnRatio > 0f && inputNtfRatio > 0f)
                {
                    float amountToExtract = amountOfNutritionToProcessPerOperation * inputFtnRatio;
                    float volumeProcessed = amountToExtract - inputNet.Drain(amountToExtract);
                    float extractedNutrition = volumeProcessed * inputNtfRatio;
                    if (extractedNutrition > 0f)
                    {
                        outputNet.Fill(extractedNutrition * targetRatio, targetRatio);
                        return;
                    }
                }
            }

            // 2. Refrigerated Dairy Pipe -> concentrated FoodNet slurry distillation!
            if (_IsRoomForOutput(null, outputNet))
                TryDistillDairy(amountOfNutritionToProcessPerOperation, amount =>
                {
                    outputNet.Fill(amount * targetRatio, targetRatio);
                    return true;
                });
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
