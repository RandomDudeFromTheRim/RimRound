using AlienRace;
using AlienRace.ExtendedGraphics;
using RimRound.Comps;
using RimWorld;
using RimWorld.Planet;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;
using Verse;

namespace RimRound.Utilities
{
    public static class BodyTypeUtility
    {
        static readonly Regex rrBodyRegex = new Regex(@"[fmFM]{1}_+[0-9]{3,}?a*_+[A-Za-z]+", RegexOptions.Compiled);
        static readonly Regex standard3DigitARegex = new Regex("[0-9]{3}a", RegexOptions.Compiled);
        static readonly Regex malePrefixRegex = new Regex(@"^M_", RegexOptions.Compiled);
        static readonly Regex threeDigitRegex = new Regex("[0-9]{3}", RegexOptions.Compiled);
        static readonly Regex bodyNumberRegex = new Regex("[FM]_[0-9]{3}", RegexOptions.Compiled);
        static readonly Regex femaleNumberRegex = new Regex("F_[0-9]{3}", RegexOptions.Compiled);
        static readonly Regex maleNumberRegex = new Regex("M_[0-9]{3}", RegexOptions.Compiled);
        static readonly ConcurrentDictionary<string, bool> rrBodyNameCache = new ConcurrentDictionary<string, bool>();

        public static bool PawnIsOverWeightThreshold(Pawn pawn, BodyTypeDef bodyType)
        {
            return TryGetWeightThresholdSeverity(pawn, bodyType, out float threshold)
                && pawn.WeightHediff() is Hediff weight && weight.Severity > threshold;
        }

        internal static bool TryGetWeightThresholdSeverity(Pawn pawn, BodyTypeDef bodyType, out float threshold)
        {
            threshold = 0f;
            if (pawn == null || bodyType == null || !RacialBodyTypeInfoUtility.defaultFemaleSet.TryGetValue(bodyType, out var info))
                return false;

            threshold = info.maxSeverity * RacialBodyTypeInfoUtility.GetBodyTypeWeightRequirementMultiplier(pawn);
            return true;
        }

        public static string GetProperBodyGraphicPathFromPawn(Pawn pawn)
        {
            if (ModsConfig.BiotechActive && pawn.story.bodyType == BodyTypeDefOf.Baby)
            {
                return BodyTypeDefOf.Baby.bodyNakedGraphicPath;
            }
            else if (ModsConfig.BiotechActive && pawn.story.bodyType == BodyTypeDefOf.Child)
            {
                return BodyTypeDefOf.Child.bodyNakedGraphicPath;
            }


            string basePath = "Things/Pawn/Humanlike/Bodies/";

            if (pawn.def is AlienRace.ThingDef_AlienRace alienRace &&
                alienRace.alienRace.graphicPaths.body.path is String alienBodyPath &&
                alienBodyPath != basePath)
            {
                if (!IsRRBody(pawn.story.bodyType))
                {
                    if (alienBodyPath.Last() != '/') // Anty race ꒰ ง ˘ω˘ ꒱ว
                        alienBodyPath = alienBodyPath.Substring(0, alienBodyPath.LastIndexOf('/') + 1);


                    return alienBodyPath + "Naked_" + pawn.story.bodyType.defName;
                }
            }

            string convertedString = ConvertBodyPathStringsIfNecessary(basePath +"Naked_" + pawn.story.bodyType.defName);

            if (pawn.def is AlienRace.ThingDef_AlienRace alienRace2 && RacialBodyTypeInfoUtility.specialRacialTextureSuffixes.ContainsKey(alienRace2.defName))
            {
                if (RacialBodyTypeInfoUtility.validTextureSuffixes.ContainsKey(RacialBodyTypeInfoUtility.specialRacialTextureSuffixes[alienRace2.defName]))
                {
                    Regex pattern = RacialBodyTypeInfoUtility.validTextureSuffixes[RacialBodyTypeInfoUtility.specialRacialTextureSuffixes[alienRace2.defName]];

                    if (pattern.IsMatch(convertedString))
                    {
                        int lastSlash2 = convertedString.LastIndexOf('/');

                        string basePath2 = convertedString.Substring(0, lastSlash2 + 1);
                        string bodyTypeName2 = convertedString.Substring(lastSlash2 + 1);

                        convertedString = basePath2 + RacialBodyTypeInfoUtility.specialRacialTextureSuffixes[alienRace2.defName] + "/" + bodyTypeName2;

                    }
                }
            }

            return convertedString;
        }

        public static string ConvertBodyPathStringsIfNecessary(string originalBodyPath)
        {
            int lastSlash = originalBodyPath.LastIndexOf('/');

            string basePath = originalBodyPath.Substring(0, lastSlash + 1);
            string bodyTypeName = originalBodyPath.Substring(lastSlash + 1);

            if (!IsRRBody(bodyTypeName))
            {
                return originalBodyPath;
            }

            if (bodyTypeName.Contains("Naked_"))
                bodyTypeName = bodyTypeName.Substring(bodyTypeName.IndexOf("Naked_") + 6);

            if (bodyTypeName == "F_060_LardyAlt")
                bodyTypeName = "F_060_Lardy";


            bodyTypeName = RacialBodyTypeInfoUtility.GetEquivalentBodyTypeDef(DefDatabase<BodyTypeDef>.GetNamed(bodyTypeName)).ToString();
            bodyTypeName = ConvertBodyTypeDefDefnameAccordingToSettings(bodyTypeName);



            return basePath + "Naked_" + bodyTypeName;
        }


        public static bool HasCustomBody(Pawn p)
        {
            if (p?.story?.bodyType is null)
                return false;

            return IsRRBody(p.story.bodyType);
        }

        public static bool IsRRBody(BodyTypeDef bodyTypeDef)
        {
            return bodyTypeDef != null && IsRRBody(bodyTypeDef.defName);
        }

        public static bool IsRRBody(string bodyTypeDefString)
        {
            if (string.IsNullOrEmpty(bodyTypeDefString))
                return false;

            return rrBodyNameCache.GetOrAdd(bodyTypeDefString, static name => rrBodyRegex.IsMatch(name));
        }


        public static string ConvertBodyTypeDefDefnameAccordingToSettings(string bodytypeCleaned)
        {
            if (GlobalSettings.onlyUseStandardBodyType && standard3DigitARegex.IsMatch(bodytypeCleaned))
            {
                bodytypeCleaned = bodytypeCleaned.Replace("a_", "_");
            }

            if (GlobalSettings.useLegacyMaleSprites && malePrefixRegex.IsMatch(bodytypeCleaned))
            {
                bodytypeCleaned += "Old";
            }
            else if (GlobalSettings.useAltMaleSprites && malePrefixRegex.IsMatch(bodytypeCleaned)) // Else is intentional and necessary here
            {
                bodytypeCleaned += "New";
            }

            if (bodytypeCleaned == Defs.BodyTypeDefOf.F_060_Lardy.defName && !GlobalSettings.useOldLardySprite)
            {
                bodytypeCleaned += "Alt";
            }

            if (bodytypeCleaned.Contains("Gelatinous"))
            {
                bodytypeCleaned = threeDigitRegex.Replace(bodytypeCleaned, "100");
            }

            return bodytypeCleaned;
        }

        static readonly Dictionary<Pawn, Corpse> cachedCorpseContainingPawnResults = new Dictionary<Pawn, Corpse>();

        public static void InvalidateCorpseCache()
        {
            lock (cachedCorpseContainingPawnResults)
            {
                cachedCorpseContainingPawnResults.Clear();
            }
        }

        /// <summary>
        /// Validates result from cache.
        /// </summary>
        /// <param name="pawn">Pawn returned from cache</param>
        /// <param name="corpse">Corpse returned from cache</param>
        /// <returns>true of cache needs wiped, false otherwise.</returns>
        static bool CorpseCacheIsStale(Pawn pawn, Corpse corpse)
        {
            if (corpse == null || corpse.Destroyed || corpse.InnerPawn == null || corpse.InnerPawn.ThingID != pawn.ThingID)
                return true;

            return false;
        }

        public static Corpse GetCorpseContainingPawn(Pawn pawn)
        {
            if (pawn == null || !pawn.Dead)
            {
                return null;
            }

            if (pawn.Corpse is Corpse linkedCorpse)
                return linkedCorpse;

            Corpse corpse = null;
            lock (cachedCorpseContainingPawnResults)
            {
                if (cachedCorpseContainingPawnResults.TryGetValue(pawn, out corpse))
                {
                    if (corpse == null || !CorpseCacheIsStale(pawn, corpse))
                        return corpse;

                    cachedCorpseContainingPawnResults.Remove(pawn);
                }
            }

            List<Map> maps = Find.Maps;
            if (maps != null && maps.Count > 0)
            {
                List<Corpse> allCorpses = new List<Corpse>();
                for (int i = 0; i < maps.Count; i++)
                {
                    Map m = maps[i];
                    if (m == null)
                        continue;

                    allCorpses.Clear();
                    ThingOwnerUtility.GetAllThingsRecursively<Corpse>(m, ThingRequest.ForGroup(ThingRequestGroup.Corpse), allCorpses, true, null, true);
                    for (int j = 0; j < allCorpses.Count; j++)
                    {
                        Corpse c = allCorpses[j];
                        if (c?.InnerPawn?.RaceProps?.Humanlike == true && c.InnerPawn.ThingID == pawn.ThingID)
                        {
                            corpse = c;
                            break;
                        }
                    }

                    if (corpse != null)
                        break;
                }
            }

            if (corpse != null)
            {
                lock (cachedCorpseContainingPawnResults)
                {
                    cachedCorpseContainingPawnResults[pawn] = corpse;
                }
            }

            return corpse;
        }

        public static BodyTypeDef GetBodyTypeBasedOnWeightSeverity(Pawn pawn, bool personallyExempt = false, bool categoricallyExempt = false)
        {
            BodyTypeDef result = null;

            bool dessicated = GetCorpseContainingPawn(pawn) is Corpse c && c.IsDessicated();

            if (pawn.Dead && dessicated)
                return RimWorld.BodyTypeDefOf.Thin;

            if (personallyExempt || categoricallyExempt)
            {
                return pawn.TryGetComp<FullnessAndDietStats_ThingComp>()?.DefaultBodyType ??
                    RimWorld.BodyTypeDefOf.Thin;
            }


            Dictionary<BodyTypeDef, BodyTypeInfo> bodyTypeDictionary = RacialBodyTypeInfoUtility.GetRacialDictionary(pawn);


            if (bodyTypeDictionary is null)
                return pawn.story.bodyType;

            float weightSeverity = Utilities.HediffUtility.GetHediffOfDefFrom(Defs.HediffDefOf.RimRound_Weight, pawn)?.Severity ?? -1;
            if (weightSeverity == -1)
                return pawn.story.bodyType;

            float weightRequirementMultiplier = RacialBodyTypeInfoUtility.GetBodyTypeWeightRequirementMultiplier(pawn);

            //Edge cases
            if (weightSeverity == 0)
                result = bodyTypeDictionary.First().Key;

            if (weightSeverity >= bodyTypeDictionary.Last().Value.maxSeverity * weightRequirementMultiplier)
                result = bodyTypeDictionary.Last().Key;


            foreach (var x in bodyTypeDictionary)
            {
                if (weightSeverity <= x.Value.maxSeverity * weightRequirementMultiplier)
                {
                    result = x.Key;
                    break;
                }
            }

            if (result is null)
                result = bodyTypeDictionary.First().Key;

            if (!BodyTypeUtility.IsRRBody(result))
                return result;

            int chosenBodyTypeNumber = 0;
            Match bodyMatch = bodyNumberRegex.Match(result.defName);
            if (!bodyMatch.Success || !int.TryParse(bodyMatch.Value.Substring(2), out chosenBodyTypeNumber))
            {
                Log.Error("Failed to get body number from defName.");
                chosenBodyTypeNumber = 0;
            }

            if (chosenBodyTypeNumber < 100 || GlobalSettings.maxVisualSizeGelLevel.threshold == 20)
                return result;


            int maxSizeNumber = RacialBodyTypeInfoUtility.gelatinousLevelToCode[GlobalSettings.maxVisualSizeGelLevel.threshold];

            if (maxSizeNumber < chosenBodyTypeNumber)
            {
                string resultString = result.defName;

                if (femaleNumberRegex.IsMatch(result.defName))
                    resultString = femaleNumberRegex.Replace(result.defName, $"F_{maxSizeNumber}");
                else if (maleNumberRegex.IsMatch(result.defName))
                    resultString = maleNumberRegex.Replace(result.defName, $"M_{maxSizeNumber}");

                result = DefDatabase<BodyTypeDef>.GetNamed(resultString);
            }


            return result;
        }


        /// <summary>
        /// Returns true if the pawn did update, false otherwise.
        /// </summary>
        /// <param name="pawn"></param>
        /// <param name="personallyExempt"></param>
        /// <param name="categoricallyExempt"></param>
        /// <param name="forceUpdate"></param>
        /// <param name="BodyCheck"></param>
        public static bool UpdatePawnSprite(Pawn pawn, bool personallyExempt = false, bool categoricallyExempt = false, bool forceUpdate = false, bool BodyCheck = true)
        {
            if (!(pawn?.RaceProps?.Humanlike is bool isHumanlike && isHumanlike))
                return false;

            var comp = pawn.TryGetComp<PawnBodyType_ThingComp>();

            if (comp is null)
                return false;

            comp.ticksSinceLastBodyChange = 0;

            if (BodyCheck && BodyTypeUtility.GetBodyTypeBasedOnWeightSeverity(pawn, personallyExempt, categoricallyExempt) is BodyTypeDef b && b != pawn.story.bodyType)
            {
                pawn.story.bodyType = b;
                RedrawPawn(pawn);
                NotifyWeightChanged(pawn);
                return true;
            }
            else if (forceUpdate)
            {
                RedrawPawn(pawn);
            }

            return false;
        }

        private static void NotifyWeightChanged(Pawn pawn)
        {
            var pbtComp = pawn?.TryGetComp<PawnBodyType_ThingComp>();
            pbtComp?.NotifyWeightStageListeners();
        }

        private static bool ValidatePawnShouldBeRedrawn(Pawn pawn)
        {
            if (pawn.IsWorldPawn())
                return false;

            if (pawn.MapHeld != null || pawn.Corpse?.MapHeld != null)
                return true;

            return Find.GameInitData?.startingAndOptionalPawns?.Contains(pawn) == true;
        }

        internal static void RedrawPawn(Pawn pawn)
        {
            if (!ValidatePawnShouldBeRedrawn(pawn))
                return;

            PortraitsCache.SetDirty(pawn);
            GlobalTextureAtlasManager.TryMarkPawnFrameSetDirty(pawn);
            pawn?.Drawer?.renderer?.renderTree.SetDirty();
        }

        public static void UpdatePawnDrawSize(Pawn pawn, bool personallyExempt = false, bool categoricallyExempt = false)
        {

            if (pawn.def is ThingDef_AlienRace alienProps)
            {

                float drawSize;

                BodyTypeInfo? bodyTypeInfo = RacialBodyTypeInfoUtility.GetRacialBodyTypeInfo(pawn);
                if (bodyTypeInfo is null)
                    drawSize = 1;
                else
                    drawSize = bodyTypeInfo.AsNonNullable().meshSize;

                var alienComp = pawn.TryGetComp<AlienPartGenerator.AlienComp>();
                if (alienComp is null)
                {
                    Debug.LogWarning("AlienComp was null in update pawn drawsize!");
                    return;
                }

                alienComp.customDrawSize =  new Vector2(drawSize, drawSize);

            }
        }


        /// <summary>
        /// Checks a pawn against settings in the RR tab for if they should use RimRound custom bodies.
        /// </summary>
        /// <param name="p">The pawn to check for eligibility.</param>
        /// <returns>true if they should be exempt, false otherwise.</returns>
        public static ExemptionReason CheckExemptions(Pawn p)
        {
            if (GlobalSettings.bodyChangeFemale is false && p.gender is Gender.Female)
                return new ExemptionReason("RR_ExemptionReason_FemaleDisabled".Translate());
            else if (GlobalSettings.bodyChangeMale is false && p.gender is Gender.Male)
                return new ExemptionReason("RR_ExemptionReason_MaleDisabled".Translate());
            else if (GlobalSettings.bodyChangeFriendlyNPC is false && p.Faction != Faction.OfPlayer && !p.IsPrisoner && !p.IsSlaveOfColony && (p.Faction == null || p.Faction.AllyOrNeutralTo(Faction.OfPlayer)))
                return new ExemptionReason("RR_ExemptionReason_FriendlyDisabled".Translate());
            else if (GlobalSettings.bodyChangeHostileNPC is false && p.Faction != null && p.Faction.HostileTo(Faction.OfPlayer) && !p.IsPrisoner)
                return new ExemptionReason("RR_ExemptionReason_HostileDisabled".Translate());
            else if (GlobalSettings.bodyChangePrisoners is false && p.IsPrisoner)
                return new ExemptionReason("RR_ExemptionReason_PrisonerDisabled".Translate());
            else if (GlobalSettings.bodyChangeSlaves is false && p.IsSlaveOfColony)
                return new ExemptionReason("RR_ExemptionReason_SlaveDisabled".Translate());
            else if (GlobalSettings.minimumAgeForCustomBody.threshold > (p?.ageTracker?.AgeBiologicalYears ?? 0) || GlobalSettings.maximumAgeForCustomBody.threshold < (p?.ageTracker?.AgeBiologicalYears ?? 0))
                return new ExemptionReason("RR_ExemptionReason_AgeDisabled".Translate());
            else
                return false;

        }


        internal static void AssignPersonalCategoricalExemptions(PawnBodyType_ThingComp comp)
        {
            if (comp is null)
                return;

            if (!comp.parent?.AsPawn().RaceProps.Humanlike ?? false)
                return;

            comp.CategoricallyExempt = CheckExemptions(comp.parent.AsPawn());
        }

        internal static void UpdateAllPawnSprites()
        {
            List<Map> maps = Find.Maps.ToList();
            foreach (Map m in maps)
            {
                List<Pawn> pawnsOnMap = m.mapPawns.AllPawns.ToList();
                foreach (Pawn held in FatteningRig.Building_FatteningPlatform.EnumerateHeldPawnsOnMap(m))
                {
                    if (!pawnsOnMap.Contains(held))
                        pawnsOnMap.Add(held);
                }
                foreach (Pawn p in pawnsOnMap)
                {
                    PawnBodyType_ThingComp comp = p.TryGetComp<PawnBodyType_ThingComp>();

                    if (comp is null)
                        continue;

                    UpdatePawnSprite(p, comp.PersonallyExempt, comp.CategoricallyExempt, true, true);
                }
            }
        }


        internal static void AssignBodyTypeCategoricalExemptions(bool updatePawnSprite = false)
        {
            List<Map> maps = Find.Maps.ToList();
            foreach (Map m in maps)
            {
                List<Pawn> pawnsOnMap = m.mapPawns.AllPawns.ToList();
                HashSet<Pawn> heldSet = new HashSet<Pawn>(FatteningRig.Building_FatteningPlatform.EnumerateHeldPawnsOnMap(m));
                foreach (Pawn held in heldSet)
                {
                    if (!pawnsOnMap.Contains(held))
                        pawnsOnMap.Add(held);
                }
                foreach (Pawn p in pawnsOnMap)
                {
                    if (!m.mapPawns.AllPawns.Contains(p) && !heldSet.Contains(p))
                        continue;

                    PawnBodyType_ThingComp comp = p.TryGetComp<PawnBodyType_ThingComp>();

                    if (comp is null)
                        continue;

                    AssignPersonalCategoricalExemptions(comp);

                    if (updatePawnSprite)
                        UpdatePawnSprite(p, comp.PersonallyExempt, comp.CategoricallyExempt, true, true);
                }
            }

            return;
        }

    }
}
