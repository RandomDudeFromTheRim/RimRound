using HarmonyLib;
using RimRound.Utilities;
using RimWorld;
using System.Collections.Concurrent;
using UnityEngine;
using Verse;

namespace RimRound.Patch
{
    /// <summary>
    /// This patch prevents an exception from being thrown when a pawn tries to wear clothing that does not have a sprite. 
    /// </summary>
    [HarmonyPatch(typeof(ApparelGraphicRecordGetter))]
    [HarmonyPatch(nameof(ApparelGraphicRecordGetter.TryGetGraphicApparel))]
    public class ApparelGraphicRecordGetter_TryGetGraphicApparel_UseTransparentImagesForBadTex
    {
        // Do not rewrite the getter's IL: other apparel mods can replace its
        // calls before our patch runs. Ordinary valid textures still use their
        // normal path and shader handling, including other mods' patches.
        [HarmonyPriority(Priority.Low)]
        public static bool Prefix(Apparel __0, BodyTypeDef __1, bool __2, ref ApparelGraphicRecord __3, ref bool __result)
        {
            Apparel apparel = __0;
            BodyTypeDef bodyType = __1;
            if (apparel?.def?.apparel == null || bodyType == null || string.IsNullOrEmpty(apparel.WornGraphicPath))
                return true;

            string wornPath = apparel.WornGraphicPath;
            string vanillaPath = IsVanillaNonBodyFittedApparel(apparel) ? wornPath : wornPath + "_" + bodyType.defName;
            string path = ResolveApparelPath(apparel, bodyType, out bool missing);
            if (!missing && path == vanillaPath)
                return true;

            if (missing)
            {
                __3 = new ApparelGraphicRecord(null, null);
                __result = false;
                return false;
            }

            // Match the vanilla shader rules on the exceptional path only.
            Shader shader = ShaderDatabase.Cutout;
            if (!__2)
            {
                if (apparel.StyleDef?.graphicData?.shaderType != null)
                    shader = apparel.StyleDef.graphicData.shaderType.Shader;
                else if (apparel.StyleDef == null ? apparel.def.apparel.useWornGraphicMask : apparel.StyleDef.UseWornGraphicMask)
                    shader = ShaderDatabase.CutoutComplex;
            }
            Graphic graphic = GraphicDatabase.Get<Graphic_Multi>(path, shader, apparel.def.graphicData.drawSize, apparel.DrawColor);
            __3 = new ApparelGraphicRecord(graphic, apparel);
            __result = true;
            return false;
        }

        private static bool IsVanillaNonBodyFittedApparel(Apparel apparel) =>
            apparel.def.apparel.LastLayer == ApparelLayerDefOf.Overhead ||
            apparel.def.apparel.LastLayer == ApparelLayerDefOf.EyeCover ||
            apparel.RenderAsPack() ||
            apparel.WornGraphicPath == BaseContent.PlaceholderImagePath ||
            apparel.WornGraphicPath == BaseContent.PlaceholderGearImagePath;

        private static bool IsNonBodyFittedApparel(Apparel apparel)
        {
            if (apparel?.def?.apparel == null)
                return true;

            var ap = apparel.def.apparel;
            if (ap.LastLayer == ApparelLayerDefOf.Overhead ||
                ap.LastLayer == ApparelLayerDefOf.EyeCover ||
                apparel.RenderAsPack() ||
                apparel.WornGraphicPath == BaseContent.PlaceholderImagePath ||
                apparel.WornGraphicPath == BaseContent.PlaceholderGearImagePath ||
                ap.LastLayer?.defName == "OnHead" ||
                ap.LastLayer?.defName == "StrappedHead")
            {
                return true;
            }

            if (ap.tags != null)
            {
                for (int i = 0; i < ap.tags.Count; i++)
                {
                    if (ap.tags[i] != null && ap.tags[i].Contains("Warcasket"))
                        return true;
                }
            }

            return false;
        }

        public static Graphic GetApparelGraphic(string graphicPath, Shader shader, Vector2 vector, Color color, Apparel apparel, BodyTypeDef bodyType) =>
            GraphicDatabase.Get<Graphic_Multi>(ResolveApparelPath(apparel, bodyType, out _), shader, vector, color);

        public static bool IsGraphicPathResultNullForApparel(Apparel apparel, BodyTypeDef bodyType)
        {
            ResolveApparelPath(apparel, bodyType, out bool missing);
            return missing;
        }

        private static string ResolveApparelPath(Apparel apparel, BodyTypeDef bodyType, out bool missing)
        {
            string body = BodyTypeUtility.ConvertBodyTypeDefDefnameAccordingToSettings(
                RacialBodyTypeInfoUtility.GetEquivalentBodyTypeDef(bodyType).defName);
            string path = IsNonBodyFittedApparel(apparel) ? apparel.WornGraphicPath : apparel.WornGraphicPath + "_" + body;
            AddGraphicPathToDictionaryIfNecessary(path);
            path = AlterApparelGraphicPathIfPathIsNullAndPreferDefaultOverNaked(body, path);
            graphicPathResultIsNull.TryGetValue(path, out missing);
            return path;
        }

        private static void AddGraphicPathToDictionaryIfNecessary(string apparelGraphicPath)
        {
            graphicPathResultIsNull.GetOrAdd(apparelGraphicPath, static path =>
                ContentFinder<Texture2D>.Get(path + "_north", false).NullOrBad() &&
                ContentFinder<Texture2D>.Get(path + "_east", false).NullOrBad() &&
                ContentFinder<Texture2D>.Get(path + "_south", false).NullOrBad() &&
                ContentFinder<Texture2D>.Get(path + "_west", false).NullOrBad());
        }

        private static string AlterApparelGraphicPathIfPathIsNullAndPreferDefaultOverNaked(string body, string apparelGraphicPath)
        {
            if (GlobalSettings.preferDefaultOutfitOverNaked && graphicPathResultIsNull.TryGetValue(apparelGraphicPath, out bool isNull) && isNull)
            {
                apparelGraphicPath = Values.defaultClothingSetGraphicPath + "_" + body;
                AddGraphicPathToDictionaryIfNecessary(apparelGraphicPath);
            }

            return apparelGraphicPath;
        }

        //False means the graphic IS valid. 
        public static ConcurrentDictionary<string, bool> graphicPathResultIsNull = new ConcurrentDictionary<string, bool>();

        public static void InvalidateCache()
        {
            graphicPathResultIsNull.Clear();
        }


    }
}
