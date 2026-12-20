using HarmonyLib;
using RimRound.Patch.RimWorldPatches.GraphicalPatches;
using RimRound.Rendering;
using RimRound.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Verse;

namespace RimRound.Patch
{
    /// <summary>
    /// Wipes all static caches on load.
    /// </summary>
    [HarmonyPatch(typeof(GameDataSaveLoader))]
    [HarmonyPatch(nameof(GameDataSaveLoader.LoadGame), new Type[] { typeof(string) })]
    public class GameDataSaveLoader_LoadGame_WipeCaches
    {
        public static void Prefix()
        {
            ClearTransientPawnState();
            GlobalSettings.ResetToDefaults();
            RacialBodyTypeInfoUtility.ResetAllRaceBodySets();
            CaravanPatchUtility.activeCaravans?.Clear();
        }

        internal static void ClearTransientPawnState()
        {
            SoundUtility.ClearPawnSoundCaches();
            SoundUtility.ClearSoundCooldowns();
            Hediffs.Hediff_RRConstricted.Victims.Clear();
            Hediffs.Hediff_Weight.ClearLoggedNullPawns();
            ConstrictorBodyMeasure.ClearCache();
            PawnRenderNodeWorker_Body_CanDrawNow_AdjustForShowBlanketSetting.InvalidateCaches();
            GameOverUtility.timeLeft = -1f;
            FatteningRig.IFPVocalizationUtility.ClearCooldowns();
            FatteningRig.IFPBodyBoundsCache.Clear();
            FatteningRig.Building_MetabolicConsole.ClearSupervisionCache();
            UI.MainTabWindow_RRGlobalSettings.ClearNutritionSnapshot();
            AI.HistoryAutoRecorderGroupWeight.ResetInstance();
        }

        public static void Postfix()
        {
            BodyTypeUtility.InvalidateCorpseCache();
            RacialBodyTypeInfoUtility.InvalidateCaches();
            PawnRenderer_GetBodyPos_HideBlankets.InvalidateCaches();
            PawnRenderNodeWorker_Body_CanDrawNow_AdjustForShowBlanketSetting.InvalidateCaches();
            Corpse_CurRotDrawMode_Get_ChangeDessicatedCorpseBodyTypeToNonRR.InvalidateCache();
            ApparelGraphicRecordGetter_TryGetGraphicApparel_UseTransparentImagesForBadTex.InvalidateCache();
        }
    }

    [HarmonyPatch(typeof(Game), "InitNewGame")]
    internal static class Game_InitNewGame_WipePawnCaches
    {
        static void Prefix()
        {
            GameDataSaveLoader_LoadGame_WipeCaches.ClearTransientPawnState();
            GlobalSettings.ResetToDefaults();
            RacialBodyTypeInfoUtility.ResetAllRaceBodySets();
            CaravanPatchUtility.activeCaravans?.Clear();
            BodyTypeUtility.InvalidateCorpseCache();
            RacialBodyTypeInfoUtility.InvalidateCaches();
            PawnRenderer_GetBodyPos_HideBlankets.InvalidateCaches();
            Corpse_CurRotDrawMode_Get_ChangeDessicatedCorpseBodyTypeToNonRR.InvalidateCache();
            ApparelGraphicRecordGetter_TryGetGraphicApparel_UseTransparentImagesForBadTex.InvalidateCache();
        }
    }
}
