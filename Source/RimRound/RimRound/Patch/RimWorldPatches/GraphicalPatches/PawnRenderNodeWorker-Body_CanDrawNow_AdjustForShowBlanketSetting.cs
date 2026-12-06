using HarmonyLib;
using RimRound.Comps;
using RimRound.Utilities;
using RimWorld;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Threading.Tasks;
using Verse;

namespace RimRound.Patch.RimWorldPatches.GraphicalPatches
{
    [HarmonyPatch(typeof(PawnRenderNodeWorker_Body))]
    [HarmonyPatch(nameof(PawnRenderNodeWorker_Body.CanDrawNow))]
    public class PawnRenderNodeWorker_Body_CanDrawNow_AdjustForShowBlanketSetting
    {
        static readonly ConcurrentDictionary<string, HideCovers_ThingComp> pawnIdToComp = new ConcurrentDictionary<string, HideCovers_ThingComp>();

        public static void InvalidateCaches()
        {
            pawnIdToComp.Clear();
        }

        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> codeInstructions = new List<CodeInstruction>(instructions);

            if (!UpdateCanDrawBasedOnSettings(codeInstructions))
                Log.Error($"[RimRound] Failed to locate bed_showSleeperBody in {nameof(PawnRenderNodeWorker_Body_CanDrawNow_AdjustForShowBlanketSetting)}.");

            return codeInstructions;
        }

        private static bool UpdateCanDrawBasedOnSettings(List<CodeInstruction> codeInstructions)
        {
            FieldInfo showSleeperBodyFI = AccessTools.Field(typeof(BuildingProperties), nameof(BuildingProperties.bed_showSleeperBody));
            if (showSleeperBodyFI == null || replacementMethodInfo == null)
                return false;

            for (int i = 4; i < codeInstructions.Count; i++)
            {
                if (codeInstructions[i].LoadsField(showSleeperBodyFI) &&
                    codeInstructions[i - 4].opcode == OpCodes.Ldarg_2)
                {
                    // Replace parms.bed.def.building.bed_showSleeperBody (keep ldarg.2 at i-4, remove 4 ldflds at i-3..i, insert Call ReplacementFunction)
                    codeInstructions.RemoveRange(i - 3, 4);
                    codeInstructions.Insert(i - 3, new CodeInstruction(OpCodes.Call, replacementMethodInfo));
                    return true;
                }
            }

            return false;
        }

        static readonly MethodInfo replacementMethodInfo = typeof(PawnRenderNodeWorker_Body_CanDrawNow_AdjustForShowBlanketSetting).GetMethod(nameof(ReplacementFunction), BindingFlags.Static | BindingFlags.NonPublic);

        // True means the body can draw
        private static bool ReplacementFunction(PawnDrawParms parms)
        {
            if (parms.bed == null)
                return true;

            if (parms.bed.def.building.bed_showSleeperBody || parms.bed.IsBlobBed())
                return true;

            Pawn pawn = parms.pawn;
            if (pawn?.ThingID == null)
                return false;

            HideCovers_ThingComp comp = pawnIdToComp.GetOrAdd(pawn.ThingID, _ => pawn.TryGetComp<HideCovers_ThingComp>());
            return comp != null && comp.HideCovers;
        }
    }
}
