using RimRound.FeedingTube.Comps;
using RimWorld;
using System;
using System.Collections;
using System.Reflection;
using System.Text;
using UnityEngine;
using Verse;

namespace RimRound.FeedingTube
{
    /// <summary>
    /// Bridge building that taps Vanilla Nutrient Paste Expanded's PipeSystem network
    /// (VNPE_NutrientPasteNet) via reflection and pumps paste directly into RimRound's
    /// liquid Food Network (FoodNet or Food Network v2 via FoodNetworkAccess.Current).
    /// </summary>
    public class Building_VNPEPasteInlet : Building
    {
        private CompPowerTrader powerComp;
        private ThingComp vnpeResourceComp;

        private const int TransferInterval = 60;
        private const float PasteUnitsPerPulse = 1f;       // 1 VNPE paste unit = 0.9 nutrition
        private const float NutritionPerPasteUnit = 0.9f;
        private const float PasteFullnessRatio = 0.9f;

        private static bool reflectionInit;
        private static Type compResourceType;
        private static PropertyInfo pipeNetProp;
        private static PropertyInfo storedProp;
        private static FieldInfo storagesField;
        private static MethodInfo drawAmongStorageMethod;

        private bool transferringNow;

        private static void EnsureReflection()
        {
            if (reflectionInit)
                return;
            reflectionInit = true;
            compResourceType = GenTypes.GetTypeInAnyAssembly("PipeSystem.CompResource");
            if (compResourceType == null)
                return;

            pipeNetProp = compResourceType.GetProperty("PipeNet", BindingFlags.Public | BindingFlags.Instance);
            Type pipeNetType = pipeNetProp?.PropertyType;
            if (pipeNetType == null)
                return;

            storedProp = pipeNetType.GetProperty("Stored", BindingFlags.Public | BindingFlags.Instance);
            storagesField = pipeNetType.GetField("storages", BindingFlags.Public | BindingFlags.Instance);
            drawAmongStorageMethod = pipeNetType.GetMethod("DrawAmongStorage", BindingFlags.Public | BindingFlags.Instance);
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            powerComp = GetComp<CompPowerTrader>();
            EnsureReflection();
            if (compResourceType != null && AllComps != null)
            {
                for (int i = 0; i < AllComps.Count; i++)
                {
                    if (compResourceType.IsInstanceOfType(AllComps[i]))
                    {
                        vnpeResourceComp = AllComps[i];
                        break;
                    }
                }
            }
        }

        public override bool IsWorking() => (powerComp == null || powerComp.PowerOn) && transferringNow;

        protected override void Tick()
        {
            base.Tick();
            if (powerComp != null && !powerComp.PowerOn)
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
            if (vnpeResourceComp == null || pipeNetProp == null || storedProp == null || drawAmongStorageMethod == null)
                return false;

            var access = FoodNetworkAccess.Current;
            if (access == null)
                return false;

            float freeFullness = access.FreeCapacity(this);
            float fullnessPerUnit = NutritionPerPasteUnit * PasteFullnessRatio;
            if (freeFullness < fullnessPerUnit)
                return false;

            try
            {
                object pipeNet = pipeNetProp.GetValue(vnpeResourceComp);
                if (pipeNet == null)
                    return false;

                float stored = Convert.ToSingle(storedProp.GetValue(pipeNet));
                if (stored < PasteUnitsPerPulse)
                    return false;

                object storages = storagesField?.GetValue(pipeNet);
                if (storages == null)
                    return false;

                if (!access.TryStore(this, PasteUnitsPerPulse * NutritionPerPasteUnit, PasteFullnessRatio))
                    return false;

                drawAmongStorageMethod.Invoke(pipeNet, new object[] { PasteUnitsPerPulse, storages });
                return true;
            }
            catch (Exception ex)
            {
                Log.WarningOnce($"[RimRound] VNPE Paste Inlet transfer failed: {ex.Message}", thingIDNumber ^ 0x4E50);
                return false;
            }
        }

        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder(base.GetInspectString());
            if (sb.Length > 0) sb.AppendLine();
            sb.Append(transferringNow
                ? "Bridging VNPE nutrient paste into RimRound Food Network."
                : "Idle (waiting for VNPE paste supply or RimRound tank space).");
            return sb.ToString();
        }
    }
}
