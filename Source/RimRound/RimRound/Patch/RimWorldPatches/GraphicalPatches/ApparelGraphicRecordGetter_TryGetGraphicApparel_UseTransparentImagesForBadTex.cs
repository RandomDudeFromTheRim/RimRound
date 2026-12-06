using HarmonyLib;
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
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            List<CodeInstruction> codeInstructions = new List<CodeInstruction>(instructions);

            bool success1 = IfGraphicPathIsNullReturnNullApparelGraphicRecord(generator, codeInstructions);
            bool success2 = ReplaceVanillaGraphicDatabaseGetMethodWithMine(codeInstructions);

            if (!success1 || !success2)
                Log.Error($"Failed to find insertion point in {nameof(ApparelGraphicRecordGetter_TryGetGraphicApparel_UseTransparentImagesForBadTex)}.");

            return codeInstructions;
        }

        /// <summary>
        /// This function inserts code instructions to divert missing textures for clothing to the block which typically returns a null GraphicApparelRecord in the original function.
        /// </summary>
        public static bool IfGraphicPathIsNullReturnNullApparelGraphicRecord(ILGenerator generator, List<CodeInstruction> codeInstructions)
        {
            List<CodeInstruction> newInstructions = new List<CodeInstruction>();
            Label label = generator.DefineLabel();

            int startJndex = -1;

            bool foundPatchLoc = false;

            for (int jndex = 0; jndex < codeInstructions.Count; ++jndex) // Sets startJndex to branch if false OpCode
            {
                if (codeInstructions[jndex].Calls(genTextNullOrEmptyMI))
                {
                    startJndex = jndex + 1;
                    codeInstructions[startJndex + 1].labels.Add(label); // Add label to block that returns null graphic record
                    break;
                }
            }

            newInstructions.Add(new CodeInstruction(OpCodes.Brtrue_S, label)); // Keep base functionality where null text goes into block marked by [label]
            newInstructions.Add(new CodeInstruction(OpCodes.Ldarg_0)); // Apparel
            newInstructions.Add(new CodeInstruction(OpCodes.Ldarg_1)); // Bodytype
            newInstructions.Add(CodeInstruction.Call(
                typeof(ApparelGraphicRecordGetter_TryGetGraphicApparel_UseTransparentImagesForBadTex),
                nameof(IsGraphicPathResultNullForApparel))); // Call additional clause

            if (startJndex != -1)
            {
                foundPatchLoc = true;
                codeInstructions.InsertRange(startJndex, newInstructions);
            }

            return foundPatchLoc;
        }

        private static bool ReplaceVanillaGraphicDatabaseGetMethodWithMine(List<CodeInstruction> codeInstructions)
        {
            bool foundPatchLoc = false;
            MethodInfo targetMI = AccessTools.Method(typeof(GraphicDatabase), nameof(GraphicDatabase.Get), new[] { typeof(string), typeof(Shader), typeof(Vector2), typeof(Color) });
            MethodInfo replacementMI = typeof(ApparelGraphicRecordGetter_TryGetGraphicApparel_UseTransparentImagesForBadTex).GetMethod(
                nameof(GetApparelGraphic),
                BindingFlags.Public | BindingFlags.Static);

            for (int jndex = 1; jndex < codeInstructions.Count; jndex++)
            {
                int currentIndex = codeInstructions.Count - jndex;
                if (codeInstructions[currentIndex].opcode == OpCodes.Call &&
                    codeInstructions[currentIndex].operand is MethodInfo mi &&
                    ((targetMI != null && mi.IsGenericMethod && mi.GetGenericMethodDefinition() == targetMI) ||
                     (mi.DeclaringType == typeof(GraphicDatabase) && mi.Name == nameof(GraphicDatabase.Get))))
                {
                    foundPatchLoc = true;
                    codeInstructions[currentIndex].operand = replacementMI;
                    break;
                }
            }

            return foundPatchLoc;
        }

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

        /// <summary>
        /// Replacement method for normal texture getter. Can't figure out when last two arguments end up on stack, but they sure do :^>
        /// </summary>
        public static Graphic GetApparelGraphic(string graphicPath, Shader shader, Vector2 vector, Color color, Apparel apparel, BodyTypeDef bodyType)
        {
            if (IsNonBodyFittedApparel(apparel))
            {
                graphicPath = apparel.WornGraphicPath;
            }
            else
            {
                graphicPath = apparel.WornGraphicPath + "_" + BodyTypeUtility.ConvertBodyTypeDefDefnameAccordingToSettings(RacialBodyTypeInfoUtility.GetEquivalentBodyTypeDef(bodyType).defName);
            }

            if (!graphicPathResultIsNull.TryGetValue(graphicPath, out bool isNull))
            {
                AddGraphicPathToDictionaryIfNecessary(graphicPath);
                graphicPathResultIsNull.TryGetValue(graphicPath, out isNull);
            }

            if (GlobalSettings.preferDefaultOutfitOverNaked && isNull)
            {
                graphicPath = Values.defaultClothingSetGraphicPath + "_" + BodyTypeUtility.ConvertBodyTypeDefDefnameAccordingToSettings(RacialBodyTypeInfoUtility.GetEquivalentBodyTypeDef(bodyType).defName);
            }

            return GraphicDatabase.Get<Graphic_Multi>(graphicPath, shader, vector, color);
        }


        /// <returns><see langword="true"/> if there does not exist clothing at that path for that bodytype. <see langword="false"/> otherwise.</returns>
		public static bool IsGraphicPathResultNullForApparel(Apparel apparel, BodyTypeDef bodyType)
        {
            string apparelGraphicPath = apparel.WornGraphicPath + "_" + BodyTypeUtility.ConvertBodyTypeDefDefnameAccordingToSettings(RacialBodyTypeInfoUtility.GetEquivalentBodyTypeDef(bodyType).defName);

            apparelGraphicPath = AlterGraphicPathIfLastLayerIsOuter(apparel, apparelGraphicPath);
            AddGraphicPathToDictionaryIfNecessary(apparelGraphicPath);
            apparelGraphicPath = AlterApparelGraphicPathIfPathIsNullAndPreferDefaultOverNaked(bodyType, apparelGraphicPath);

            return graphicPathResultIsNull.TryGetValue(apparelGraphicPath, out bool isNull) && isNull;
        }

        private static string AlterGraphicPathIfLastLayerIsOuter(Apparel apparel, string apparelGraphicPath)
        {
            if (IsNonBodyFittedApparel(apparel))
            {
                apparelGraphicPath = apparel.WornGraphicPath;
            }

            return apparelGraphicPath;
        }

        private static void AddGraphicPathToDictionaryIfNecessary(string apparelGraphicPath)
        {
            graphicPathResultIsNull.GetOrAdd(apparelGraphicPath, static path =>
                ContentFinder<Texture2D>.Get(path + "_north", false).NullOrBad() &&
                ContentFinder<Texture2D>.Get(path + "_east", false).NullOrBad() &&
                ContentFinder<Texture2D>.Get(path + "_south", false).NullOrBad() &&
                ContentFinder<Texture2D>.Get(path + "_west", false).NullOrBad());
        }

        private static string AlterApparelGraphicPathIfPathIsNullAndPreferDefaultOverNaked(BodyTypeDef bodyType, string apparelGraphicPath)
        {
            if (GlobalSettings.preferDefaultOutfitOverNaked && graphicPathResultIsNull.TryGetValue(apparelGraphicPath, out bool isNull) && isNull)
            {
                apparelGraphicPath = Values.defaultClothingSetGraphicPath + "_" + BodyTypeUtility.ConvertBodyTypeDefDefnameAccordingToSettings(RacialBodyTypeInfoUtility.GetEquivalentBodyTypeDef(bodyType).defName);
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


        static MethodInfo genTextNullOrEmptyMI = typeof(GenText).GetMethod(
            nameof(GenText.NullOrEmpty),
            BindingFlags.Static | BindingFlags.Public);
    }
}
