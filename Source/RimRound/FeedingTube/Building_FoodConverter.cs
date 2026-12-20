using RimRound.ComplexLogistics;
using RimRound.FeedingTube.Comps;
using RimRound.FeedingTube.Utilities;
using RimWorld;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace RimRound.FeedingTube
{
    /// <summary>
    /// Bridges the VNPE (Vanilla Nutrient Paste Expanded) VEF pipe network, RimRound's
    /// Refrigerated Dairy pipe network (RR_DairyPipeNet), and RimRound's density-aware
    /// liquid food network. Uses FoodNetworkAccess so it works with FoodNet v1 and v2 alike.
    /// </summary>
    public class Building_FoodConverter : Building
    {
        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            vnpeComp = FluxLogisticsUtility.GetPipeComp(this, "VNPE_NutrientPasteNet");
            dairyComp = FluxLogisticsUtility.GetPipeComp(this, FluxLogisticsUtility.DairyNetDefName);
            foodTrader = this.GetComp<FoodNetTrader_ThingComp>();
            powerComp = this.GetComp<CompPowerTrader>();
        }

        protected override void Tick()
        {
            base.Tick();
            if (!FeedingTubeUtility.IsHashIntervalTick(CheckIntervalTicks))
                return;
            if ((powerComp != null && !powerComp.PowerOn) || (foodTrader != null && !foodTrader.CanBeOn))
                return;
            ProcessConversion();
        }

        private void ProcessConversion()
        {
            IFoodNetworkAccess foodNet = FoodNetworkAccess.Current;
            if (foodNet == null)
                return;

            PipeSystem.PipeNet pasteNet = vnpeComp?.PipeNet;
            PipeSystem.PipeNet dairyNet = dairyComp?.PipeNet;

            if (pasteNet != null && foodTrader != null)
            {
                if (exportingToLegacy)
                    PasteToLiquid(pasteNet, foodNet);
                else
                    LiquidToPaste(pasteNet, foodNet);
            }

            if (acceptDairyIntake && dairyNet != null && dairyNet.Stored >= dairyUnitsPerConversion)
            {
                if (exportingToLegacy && foodTrader != null)
                    DairyToLiquid(dairyNet, foodNet);
                else if (!exportingToLegacy && pasteNet != null)
                    DairyToPaste(dairyNet, pasteNet);
            }
        }

        /// <summary>VNPE paste -> liquid food at plain-food density (1).</summary>
        private void PasteToLiquid(PipeSystem.PipeNet pasteNet, IFoodNetworkAccess foodNet)
        {
            // check for room first, so no paste is drawn that can't be stored
            float fullnessNeeded = mealsPerConversion * pasteNutrition * pasteDensity;
            if (pasteNet.Stored < mealsPerConversion || foodNet.FreeCapacity(this) < fullnessNeeded)
                return;

            pasteNet.DrawAmongStorage(mealsPerConversion, out float drawnMeals, null, drawFromOverflow: true);
            if (drawnMeals <= 0f)
                return;

            if (!foodNet.TryStore(this, drawnMeals * pasteNutrition, pasteDensity))
                pasteNet.DistributeAmongStorage(drawnMeals, out _); // put it back rather than lose it
        }

        /// <summary>Liquid food -> VNPE paste.</summary>
        private void LiquidToPaste(PipeSystem.PipeNet pasteNet, IFoodNetworkAccess foodNet)
        {
            if (pasteNet.AvailableCapacity < mealsPerConversion)
                return;

            float nutrition = foodNet.DrawNutrition(this, mealsPerConversion * pasteNutrition);
            if (nutrition <= 0f)
                return;

            pasteNet.DistributeAmongStorage(nutrition / pasteNutrition, out _);
        }

        /// <summary>Refrigerated Dairy Tank milk -> fortified liquid food (0.55 L/nut density).</summary>
        private void DairyToLiquid(PipeSystem.PipeNet dairyNet, IFoodNetworkAccess foodNet)
        {
            float nut = dairyUnitsPerConversion * dairyNutritionPerUnit;
            float fullnessNeeded = nut * dairyDensity;
            if (foodNet.FreeCapacity(this) < fullnessNeeded)
                return;

            dairyNet.DrawAmongStorage(dairyUnitsPerConversion, out float drawnMilk, null);
            if (drawnMilk <= 0f)
                return;

            if (!foodNet.TryStore(this, drawnMilk * dairyNutritionPerUnit, dairyDensity))
                dairyNet.DistributeAmongStorage(drawnMilk, out _);
        }

        /// <summary>Refrigerated Dairy Tank milk -> VNPE nutrient paste.</summary>
        private void DairyToPaste(PipeSystem.PipeNet dairyNet, PipeSystem.PipeNet pasteNet)
        {
            float mealsOut = (dairyUnitsPerConversion * dairyNutritionPerUnit) / pasteNutrition;
            if (pasteNet.AvailableCapacity < mealsOut)
                return;

            dairyNet.DrawAmongStorage(dairyUnitsPerConversion, out float drawnMilk, null);
            if (drawnMilk <= 0f)
                return;

            pasteNet.DistributeAmongStorage((drawnMilk * dairyNutritionPerUnit) / pasteNutrition, out _);
        }

        static readonly CachedTexture ChangeDirectionIcon = new CachedTexture("UI/DebugIcons/CHANGE_DIRECTION");

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
                yield return g;

            yield return new Command_Action
            {
                defaultLabel = exportingToLegacy ? "Flow: Paste → Liquid" : "Flow: Liquid → Paste",
                defaultDesc = "Toggle transfer direction between VNPE nutrient paste pipes and RimRound liquid food pipes.",
                icon = ChangeDirectionIcon.Texture ?? ContentFinder<Texture2D>.Get("UI/Commands/Swap", false) ?? BaseContent.BadTex,
                action = delegate
                {
                    exportingToLegacy = !exportingToLegacy;
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
                }
            };

            yield return new Command_Toggle
            {
                defaultLabel = "Dairy pipe intake",
                defaultDesc = "Automatically blend milk from connected Refrigerated Dairy Tanks into the active output pipe (fortified 0.55 L/nut into FoodNet, or into VNPE paste when reversed).",
                icon = RimRound.Utilities.Resources.FILL_STOMACH_ICON,
                isActive = () => acceptDairyIntake,
                toggleAction = () => acceptDairyIntake = !acceptDairyIntake
            };
        }

        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(base.GetInspectString());
            sb.Append(exportingToLegacy ? "\nDirection: VNPE paste → liquid food" : "\nDirection: liquid food → VNPE paste");

            PipeSystem.PipeNet dairyNet = dairyComp?.PipeNet;
            if (dairyNet != null)
                sb.Append($"\nDairy intake: {(acceptDairyIntake ? "ON" : "OFF")} ({dairyNet.Stored:F0} milk on pipe)");
            else if (acceptDairyIntake)
                sb.Append("\nDairy intake: Ready (connect Dairy Pipe / Tank)");

            if (FoodNetworkAccess.TryGetTelemetry(this, out float stored, out float cap, out float ratio))
                sb.Append($"\nFoodNet: {stored:F1}L / {cap:F0}L ({1f / Mathf.Max(0.01f, ratio):F1}x density)");

            return sb.ToString().TrimEndNewlines();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref exportingToLegacy, "exportingToLegacy", true);
            Scribe_Values.Look(ref acceptDairyIntake, "acceptDairyIntake", true);
        }

        PipeSystem.CompResource vnpeComp;
        PipeSystem.CompResource dairyComp;
        FoodNetTrader_ThingComp foodTrader;
        CompPowerTrader powerComp;

        bool exportingToLegacy = true;
        bool acceptDairyIntake = true;

        const int CheckIntervalTicks = 30;
        const float pasteDensity = 1f;
        const float mealsPerConversion = 0.5f;
        const float pasteNutrition = 0.9f;
        const float dairyUnitsPerConversion = 3f;
        const float dairyNutritionPerUnit = 0.10f;
        const float dairyDensity = 0.55f;
    }
}
