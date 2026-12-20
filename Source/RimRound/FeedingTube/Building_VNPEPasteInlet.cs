using RimRound.FeedingTube.Comps;
using RimWorld;
using System.Text;
using Verse;

namespace RimRound.FeedingTube
{
    /// <summary>
    /// Legacy save-compat bridge building (retired from build menus in favor of RR_FoodConverter).
    /// Uses PipeSystem.CompResource directly (matching Building_FoodConverter) so existing saves
    /// containing an RR_VNPEPasteInlet continue running with zero errors.
    /// </summary>
    public class Building_VNPEPasteInlet : Building
    {
        private CompPowerTrader powerComp;
        private PipeSystem.CompResource vnpeComp;
        private FoodNetTrader_ThingComp foodTrader;

        private const int TransferInterval = 60;
        private const float PasteUnitsPerPulse = 1f;
        private const float NutritionPerPasteUnit = 0.9f;
        private const float PasteFullnessRatio = 1f;

        private bool transferringNow;

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            powerComp = GetComp<CompPowerTrader>();
            vnpeComp = GetComp<PipeSystem.CompResource>();
            foodTrader = GetComp<FoodNetTrader_ThingComp>();
        }

        public override bool IsWorking() => (powerComp == null || powerComp.PowerOn) && transferringNow;

        protected override void Tick()
        {
            base.Tick();
            if ((powerComp != null && !powerComp.PowerOn) || (foodTrader != null && !foodTrader.CanBeOn))
            {
                transferringNow = false;
                return;
            }
            if (!this.IsHashIntervalTick(TransferInterval))
                return;

            transferringNow = TryTransferFromVNPE();
        }

        private bool TryTransferFromVNPE()
        {
            PipeSystem.PipeNet pasteNet = vnpeComp?.PipeNet;
            IFoodNetworkAccess access = FoodNetworkAccess.Current;
            if (pasteNet == null || foodTrader == null || access == null)
                return false;

            float fullnessNeeded = PasteUnitsPerPulse * NutritionPerPasteUnit * PasteFullnessRatio;
            if (pasteNet.Stored < PasteUnitsPerPulse || access.FreeCapacity(this) < fullnessNeeded)
                return false;

            pasteNet.DrawAmongStorage(PasteUnitsPerPulse, out float drawnMeals, null, drawFromOverflow: true);
            if (drawnMeals <= 0f)
                return false;

            if (!access.TryStore(this, drawnMeals * NutritionPerPasteUnit, PasteFullnessRatio))
            {
                pasteNet.DistributeAmongStorage(drawnMeals, out _);
                return false;
            }

            return true;
        }

        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder(base.GetInspectString());
            if (sb.Length > 0) sb.AppendLine();
            sb.Append(transferringNow
                ? "Bridging VNPE nutrient paste into RimRound Food Network (superseded by Food Converter)."
                : "Idle (superseded by Food Converter — safe to deconstruct).");
            return sb.ToString();
        }
    }
}
