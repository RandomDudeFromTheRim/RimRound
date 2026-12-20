using HarmonyLib;
using RimRound.Comps;
using RimRound.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace RimRound.UI
{
    /// <summary>
    /// Unified RimRound settings hub: category sidebar, search, per-field reset, Alien body sets,
    /// and pages registered by addon assemblies (e.g. RimRoundFeedOther) via <see cref="RegisterExternalPage"/>.
    /// </summary>
    [StaticConstructorOnStartup]
    public class MainTabWindow_RRGlobalSettings : MainTabWindow
    {
        #region External page API

        public delegate void ExternalPageDrawer(Rect rect, ref Vector2 scrollPosition);

        public sealed class ExternalSettingsPage
        {
            /// <summary>Unique id; registering the same id twice replaces the earlier page.</summary>
            public string id;
            /// <summary>Already-translated label shown in the sidebar.</summary>
            public Func<string> label;
            /// <summary>Optional sidebar group heading (already translated). Pages with the same group are listed together.</summary>
            public Func<string> group;
            /// <summary>Draws the page into the right-hand pane. The page owns its own scrolling.</summary>
            public ExternalPageDrawer draw;
            /// <summary>Optional "Reset tab" handler.</summary>
            public Action reset;
            /// <summary>Optional extra search keywords (lowercase).</summary>
            public string keywords;
            public int order;
            internal Vector2 scroll;
        }

        private static readonly List<ExternalSettingsPage> externalPages = new List<ExternalSettingsPage>();

        public static void RegisterExternalPage(ExternalSettingsPage page)
        {
            if (page == null || page.id.NullOrEmpty() || page.draw == null)
                return;
            externalPages.RemoveAll(p => p.id == page.id);
            externalPages.Add(page);
            externalPages.SortBy(p => p.order);
        }

        public static IReadOnlyList<ExternalSettingsPage> ExternalPages => externalPages;

        #endregion

        #region Setting entries

        private sealed class SettingEntry
        {
            public string fieldName;
            public string labelKey;
            public string tipKey;
            public Action onChange;
            public FieldInfo field;
            public bool devOnly;

            public bool IsBool => field.FieldType == typeof(bool);
            public bool IsInt => field.FieldType == typeof(NumericFieldData<int>);

            private string cachedLabel;
            public string Label => cachedLabel ?? (cachedLabel = labelKey.Translate().Resolve().TrimEnd(':', ' '));

            public bool IsDefault()
            {
                if (IsBool)
                    return (bool)field.GetValue(null) == GlobalSettings.GetDefaultBool(fieldName);
                if (IsInt)
                    return ((NumericFieldData<int>)field.GetValue(null)).threshold == GlobalSettings.GetDefaultNumeric<int>(fieldName);
                return Mathf.Approximately(((NumericFieldData<float>)field.GetValue(null)).threshold, GlobalSettings.GetDefaultNumeric<float>(fieldName));
            }
        }

        private sealed class Category
        {
            public string id;
            public string labelKey;
            public List<SettingEntry> entries = new List<SettingEntry>();
            public Func<Rect, float> customDraw; // returns used height
            public Action customReset;
        }

        private static readonly List<Category> categories = new List<Category>();

        private static readonly Texture2D ResetTex =
            ContentFinder<Texture2D>.Get("UI/WeightGizmo/resetSymbol", false) ?? TexButton.Delete;

        private static readonly Color ModifiedColor = new Color(1f, 0.85f, 0.45f);
        private static readonly Color SidebarSelected = new Color(0.30f, 0.42f, 0.58f, 0.85f);

        static MainTabWindow_RRGlobalSettings()
        {
            Action bodies = () => SafeWithGame(() => BodyTypeUtility.AssignBodyTypeCategoricalExemptions(true));
            Action hediffs = () => SafeWithGame(DirtyAllHediffSetCaches);

            Category general = AddCategory("general", "RR_Hub_Cat_General");
            Bool(general, nameof(GlobalSettings.burstingEnabled), "RR_Mtw_GeneralSettings_BurstingEnabled", "RR_ToolTip_Preferences_BurstingEnabled");
            Bool(general, nameof(GlobalSettings.moodletsForWeightOpinions), "RR_Mtw_GeneralSettings_MoodletsForWeightOpinions", "RR_ToolTip_Preferences_WeightOpinionsGiveMoodlets");
            Bool(general, nameof(GlobalSettings.varyMinWeightForBodyTypeByBodySize), "RR_Mtw_GeneralSettings_VaryMinWeightForBodyTypeByBodySize", "RR_ToolTip_Preferences_VariedBodyWeightRequirements", bodies);
            Bool(general, nameof(GlobalSettings.usePoundsWherePossible), "RR_Mtw_GeneralSettings_usePoundsWherePossible", "RR_ToolTip_Preferences_UsePoundsWherePossible");
            Bool(general, nameof(GlobalSettings.showAllPerks), "RR_Mtw_GeneralSettings_showAllPerks", "RR_ToolTip_Preferences_ShowAllPerks");
            Bool(general, nameof(GlobalSettings.showSpecialDebugSettings), "RR_Mtw_GeneralSettings_ShowSpecialDebugSettings", "RR_ToolTip_Preferences_ShowSpecialDebugSettings");

            Category sprites = AddCategory("sprites", "RR_Hub_Cat_Sprites");
            Bool(sprites, nameof(GlobalSettings.showBodyTatoosForCustomSprites), "RR_Mtw_GeneralSettings_ShowTattoosForCustomBodies", "RR_ToolTip_Preferences_ShowTattoosOnRRBodies", bodies);
            Bool(sprites, nameof(GlobalSettings.preferDefaultOutfitOverNaked), "RR_Mtw_GeneralSettings_PreferDefaultOverNaked", "RR_ToolTip_Preferences_PreferDefaultClothingOverNaked", bodies);
            Bool(sprites, nameof(GlobalSettings.alternateNorthHeadPositionForRRBodytypes), "RR_Mtw_GeneralSettings_AlternateNorthHeadDepthForRRBodies", "RR_ToolTip_Preferences_AlternateHeadPlacement", bodies);
            Bool(sprites, nameof(GlobalSettings.useZoomPortraitStyle), "RR_Mtw_GeneralSettings_UseZoomPortraitStyle", "RR_ToolTip_Preferences_UseZoomPortraitStyle", bodies);
            Bool(sprites, nameof(GlobalSettings.useOldLardySprite), "RR_Mtw_GeneralSettings_UseLegacyLardySprite", "RR_ToolTip_Preferences_UseLegacyLardySprite", bodies);
            Bool(sprites, nameof(GlobalSettings.useAltMaleSprites), "RR_Mtw_GeneralSettings_UseAltMaleSprites", "RR_ToolTip_Preferences_UseAltMaleSprites", bodies);
            Bool(sprites, nameof(GlobalSettings.useLegacyMaleSprites), "RR_Mtw_GeneralSettings_UseLegacyMaleSprites", "RR_ToolTip_Preferences_UseLegacyMaleSprites", bodies);
            Bool(sprites, nameof(GlobalSettings.onlyUseStandardBodyType), "RR_Mtw_GeneralSettings_OnlyUseStandardSprites", "RR_ToolTip_Preferences_UseOnlyStandardSet", bodies);
            Bool(sprites, nameof(GlobalSettings.hidePacksForCustomBodies), "RR_Mtw_GeneralSettings_hidePacksForCustomBodies", "RR_ToolTip_Preferences_HidePacksForCustomBodies", bodies);
            Num(sprites, nameof(GlobalSettings.maxVisualSizeGelLevel), "RR_Mtw_maxVisualSizeGelLevel", "RR_ToolTip_NumericPreferences_MaxGelatinousSize", bodies);
            Num(sprites, nameof(GlobalSettings.weightToAdjustWiggleAngle), "RR_Mtw_GlobalWeightToAdjustWiggleAngleThreshold", "RR_ToolTip_NumericPreferences_WeightForAltWiggleAngle");
            Num(sprites, nameof(GlobalSettings.weightToBeBed), "RR_Mtw_GlobalBlobIntoBedThreshold", "RR_ToolTip_NumericPreferences_MinWeightForBlobBed");

            Category ui = AddCategory("ui", "RR_Hub_Cat_UI");
            Bool(ui, nameof(GlobalSettings.showPawnDietManagementGizmo), "RR_Mtw_GizmoSettings_PawnDietManagementGizmo", "RR_ToolTip_Preferences_ShowPawnDietGizmo");
            Bool(ui, nameof(GlobalSettings.largeDietGizmo), "RR_Mtw_GizmoSettings_LargeDietGizmo", "RR_ToolTip_Preferences_ShowLegacyDietGizmo");
            Bool(ui, nameof(GlobalSettings.showSleepPostureManagementGizmo), "RR_Mtw_GizmoSettings_SleepPostureManagementGizmo", "RR_ToolTip_Preferences_ShowSleepPostureGizmo");
            Bool(ui, nameof(GlobalSettings.showBlanketManagementGizmo), "RR_Mtw_GizmoSettings_BlanketMangementGizmo", "RR_ToolTip_Preferences_ShowBlanketManagementGizmo");
            Bool(ui, nameof(GlobalSettings.showExemptionGizmo), "RR_Mtw_GizmoSettings_ExemptionGizmo", "RR_ToolTip_Preferences_ShowPersonalExemptionGizmo");
            Bool(ui, nameof(GlobalSettings.showBlobIntobedGizmo), "RR_Mtw_GizmoSettings_BlobIntoBedGizmo", "RR_ToolTip_Preferences_ShowBlobIntoBedGizmo");
            Bool(ui, nameof(GlobalSettings.showPerkTab), "RR_Mtw_GizmoSettings_showPerkTab", "RR_ToolTip_Preferences_showPerkTab");
            Bool(ui, nameof(GlobalSettings.showDescriptionTab), "RR_Mtw_GizmoSettings_showDescriptionTab", "RR_ToolTip_Preferences_showDescriptionTab");
            Bool(ui, nameof(GlobalSettings.constrictorScreenFace), "RR_Mtw_GizmoSettings_constrictorScreenFace", "RR_ToolTip_Preferences_constrictorScreenFace");
            Num(ui, nameof(GlobalSettings.minWeightChangeForNumberText), "RR_Mtw_minWeightToThrowText", "RR_ToolTip_NumericPreferences_MinWeightChangeForThrowingText");

            Category exempt = AddCategory("exempt", "RR_Hub_Cat_Exemptions");
            Bool(exempt, nameof(GlobalSettings.bodyChangeMale), "RR_Mtw_BodyChangeExemptionSettings_Male", "RR_ToolTip_Preferences_DynamicBodiesFor_Males", bodies);
            Bool(exempt, nameof(GlobalSettings.bodyChangeFemale), "RR_Mtw_BodyChangeExemptionSettings_Female", "RR_ToolTip_Preferences_DynamicBodiesFor_Females", bodies);
            Bool(exempt, nameof(GlobalSettings.bodyChangeHostileNPC), "RR_Mtw_BodyChangeExemptionSettings_HostileNPC", "RR_ToolTip_Preferences_DynamicBodiesFor_HostileNPCS", bodies);
            Bool(exempt, nameof(GlobalSettings.bodyChangeFriendlyNPC), "RR_Mtw_BodyChangeExemptionSettings_FriendlyNPC", "RR_ToolTip_Preferences_DynamicBodiesFor_FriendlyNPCS", bodies);
            Bool(exempt, nameof(GlobalSettings.bodyChangePrisoners), "RR_Mtw_BodyChangeExemptionSettings_Prisoner", "RR_ToolTip_Preferences_DynamicBodiesFor_Prisoners", bodies);
            Bool(exempt, nameof(GlobalSettings.bodyChangeSlaves), "RR_Mtw_BodyChangeExemptionSettings_Slave", "RR_ToolTip_Preferences_DynamicBodiesFor_Slaves", bodies);
            Num(exempt, nameof(GlobalSettings.minimumAgeForCustomBody), "RR_Mtw_MinimumAgeForCustomBody", "RR_ToolTip_NumericPreferences_MinimumAgeForCustomBody", bodies);
            Num(exempt, nameof(GlobalSettings.maximumAgeForCustomBody), "RR_Mtw_MaximumAgeForCustomBody", "RR_ToolTip_NumericPreferences_MaximumAgeForCustomBody", bodies);

            Category weight = AddCategory("weight", "RR_Hub_Cat_Weight");
            Num(weight, nameof(GlobalSettings.weightGainMultiplier), "RR_Mtw_GlobalWeightGainMultiplierTitle", "RR_ToolTip_NumericPreferences_GlobalWGModifier");
            Num(weight, nameof(GlobalSettings.weightGainMultiplierFemale), "RR_Mtw_GlobalWeightGainMultiplierTitleFemale", "RR_ToolTip_NumericPreferences_FemaleWGModifier");
            Num(weight, nameof(GlobalSettings.weightGainMultiplierMale), "RR_Mtw_GlobalWeightGainMultiplierTitleMale", "RR_ToolTip_NumericPreferences_MaleWGModifier");
            Num(weight, nameof(GlobalSettings.weightLossMultiplier), "RR_Mtw_GlobalWeightLossMultiplierTitle", "RR_ToolTip_NumericPreferences_GlobalWLModifier");
            Num(weight, nameof(GlobalSettings.weightLossMultiplierFemale), "RR_Mtw_GlobalWeightLossMultiplierTitleFemale", "RR_ToolTip_NumericPreferences_FemaleWLModifier");
            Num(weight, nameof(GlobalSettings.weightLossMultiplierMale), "RR_Mtw_GlobalWeightLossMultiplierTitleMale", "RR_ToolTip_NumericPreferences_MaleWLModifier");
            Num(weight, nameof(GlobalSettings.minWeight), "RR_Mtw_MinWeight", "RR_ToolTip_NumericPreferences_MinWeight", CheckMaxMinThresholds);
            Num(weight, nameof(GlobalSettings.maxWeight), "RR_Mtw_MaxWeight", "RR_ToolTip_NumericPreferences_MaxWeight", CheckMaxMinThresholds);
            Num(weight, nameof(GlobalSettings.meatMultiplierForWeight), "RR_Mtw_meatMultiplierForWeight", "RR_ToolTip_NumericPreferences_MeatMultiplierForWeight");
            Num(weight, nameof(GlobalSettings.milkMultiplierForWeight), "RR_Mtw_milkMultiplierForWeight", "RR_Mtw_milkMultiplierForWeightDesc");
            Num(weight, nameof(GlobalSettings.maxMilkMultiplier), "RR_Mtw_maxMilkMultiplier", "RR_Mtw_maxMilkMultiplierDesc");
            Num(weight, nameof(GlobalSettings.ticksBetweenWeightGainRequestProcess), "RR_Mtw_GlobalTicksBetweenWeightGainRequestProcess", "RR_ToolTip_NumericPreferences_TicksPerWeightGainRequestProcess");

            Category stomach = AddCategory("stomach", "RR_Hub_Cat_Stomach");
            Num(stomach, nameof(GlobalSettings.fullnessMultiplier), "RR_Mtw_GlobalFullnessMultiplierTitle", "RR_ToolTip_NumericPreferences_FullnessMultiplier");
            Num(stomach, nameof(GlobalSettings.digestionRateMultiplier), "RR_Mtw_GlobalDigestionRateMultiplierTitle", "RR_ToolTip_NumericPreferences_DigestionRateMultiplier");
            Num(stomach, nameof(GlobalSettings.stomachElasticityMultiplier), "RR_Mtw_GlobalStomachElasticityMultiplierTitle", "RR_ToolTip_NumericPreferences_StomachElasticityMultiplier");
            Num(stomach, nameof(GlobalSettings.softLimitMuliplier), "RR_Mtw_GlobalSoftLimitMultiplier", "RR_ToolTip_NumericPreferences_SoftLimitMultiplier");
            Num(stomach, nameof(GlobalSettings.hardLimitMuliplier), "RR_Mtw_GlobalHardLimitMultiplier", "RR_ToolTip_NumericPreferences_HardLimitMultiplier");
            Num(stomach, nameof(GlobalSettings.ticksPerHungerCheck), "RR_Mtw_TicksPerHungerCheckTitle", "RR_ToolTip_NumericPreferences_TicksPerHungerCheck");
            Num(stomach, nameof(GlobalSettings.nutritionPerPerkLevel), "RR_Mtw_nutritionPerLevel", "RR_ToolTip_NumericPreferences_NutritionPerPerkLevel");
            Num(stomach, nameof(GlobalSettings.levelsGainedPerLevel), "RR_Mtw_levelsGainedPerLevel", "RR_ToolTip_NumericPreferences_LevelsGainedPerLevel");

            Category hediff = AddCategory("hediff", "RR_Hub_Cat_Hediffs");
            Num(hediff, nameof(GlobalSettings.weightHediffHungerRateMult), "RR_Hsw_HediffNumericSettings_weightHediffHungerRateMult", "RR_ToolTip_HediffSettings_WeightHungerFallRateMultiplier", hediffs);
            Num(hediff, nameof(GlobalSettings.weightHediffManipulationPenaltyMult), "RR_Hsw_HediffNumericSettings_weightHediffManipulationPenaltyMult", "RR_ToolTip_HediffSettings_WeightManipulationPenaltyMultiplier", hediffs);
            Num(hediff, nameof(GlobalSettings.weightHediffMovementPenaltyMult), "RR_Hsw_HediffNumericSettings_weightHediffMovementPenaltyMult", "RR_ToolTip_HediffSettings_WeightMovementPenaltyMultiplier", hediffs);
            Num(hediff, nameof(GlobalSettings.weightHediffRestRateMult), "RR_Hsw_HediffNumericSettings_weightHediffRestRateMult", "RR_ToolTip_HediffSettings_WeightRestFallRateMultiplier", hediffs);
            Num(hediff, nameof(GlobalSettings.fullnessHediffEatingPenaltyMult), "RR_Hsw_HediffNumericSettings_fullnessHediffEatingPenaltyMult", "RR_ToolTip_HediffSettings_FullnessEatingPenaltyMultiplier", hediffs);
            Num(hediff, nameof(GlobalSettings.fullnessHediffMovementPenaltyMult), "RR_Hsw_HediffNumericSettings_fullnessHediffMovementPenaltyMult", "RR_ToolTip_HediffSettings_FullnessMovementPenaltyMultiplier", hediffs);
            Num(hediff, nameof(GlobalSettings.fullnessHediffPainMult), "RR_Hsw_HediffNumericSettings_fullnessHediffPainMult", "RR_ToolTip_HediffSettings_FullnessPainMultiplier", hediffs);
            Num(hediff, nameof(GlobalSettings.minForCapableMovement), "RR_Mtw_minForCapableMovement", "RR_ToolTip_NumericPreferences_MinForCapableMovement", () => SafeWithGame(RefreshMovementAbility));

            Category sound = AddCategory("sound", "RR_Hub_Cat_Sound");
            Num(sound, nameof(GlobalSettings.soundMalesGlobalMult), "RR_soundSettings_soundMales", "RR_ToolTip_SoundSettings_SoundMalesGlobalMultiplier");
            Num(sound, nameof(GlobalSettings.soundFemalesGlobalMult), "RR_soundSettings_soundFemales", "RR_ToolTip_SoundSettings_SoundFemalesGlobalMultiplier");
            Num(sound, nameof(GlobalSettings.soundFeedingMachine), "RR_soundSettings_soundFeedingMachine", "RR_ToolTip_SoundSettings_SoundFeedingMachine");
            Num(sound, nameof(GlobalSettings.soundFeedingMachineSwallow), "RR_soundSettings_soundFeedingMachineSwallow", "RR_ToolTip_SoundSettings_SoundFeedingMachineSwallow");
            Num(sound, nameof(GlobalSettings.soundRegularBreath), "RR_soundSettings_soundRegularBreath", "RR_ToolTip_SoundSettings_SoundRegularBreath");
            Num(sound, nameof(GlobalSettings.soundPleasureBreath), "RR_soundSettings_soundPleasureBreath", "RR_ToolTip_SoundSettings_SoundPleasureBreath");
            Num(sound, nameof(GlobalSettings.soundFootsteps), "RR_soundSettings_soundFootsteps", "RR_ToolTip_SoundSettings_SoundFootsteps");
            Num(sound, nameof(GlobalSettings.soundStomachGurgles), "RR_soundSettings_soundStomachGurgles", "RR_ToolTip_SoundSettings_SoundStomachGurgles");
            Num(sound, nameof(GlobalSettings.soundStomachStretch), "RR_soundSettings_soundStomachStretch", "RR_ToolTip_SoundSettings_SoundStomachStretch");
            Num(sound, nameof(GlobalSettings.soundStomachEmpty), "RR_soundSettings_soundStomachEmpty", "RR_ToolTip_SoundSettings_SoundStomachEmpty");
            Num(sound, nameof(GlobalSettings.soundStomachSlosh), "RR_soundSettings_soundStomachSlosh", "RR_ToolTip_SoundSettings_SoundStomachSlosh");
            Num(sound, nameof(GlobalSettings.soundZenithOrb), "RR_soundSettings_soundZenithOrb", "RR_ToolTip_SoundSettings_SoundZenithOrb");
            Num(sound, nameof(GlobalSettings.soundRapidWeightGain), "RR_soundSettings_soundRapidWeightGain", "RR_ToolTip_SoundSettings_SoundRapidWeightGain");
            Num(sound, nameof(GlobalSettings.soundBurp), "RR_soundSettings_soundBurp", "RR_ToolTip_SoundSettings_SoundBurp");
            Num(sound, nameof(GlobalSettings.soundBurpDelaySeconds), "RR_soundSettings_soundBurpDelaySeconds", "RR_ToolTip_SoundSettings_SoundBurpDelaySeconds");

            Category alien = AddCategory("alien", "RR_Hub_Cat_AlienBodies");
            alien.customDraw = DrawAlienBodies;
            alien.customReset = () =>
            {
                RacialBodyTypeInfoUtility.ResetAllRaceBodySets();
                SafeWithGame(BodyTypeUtility.UpdateAllPawnSprites);
            };

            Category overview = AddCategory("overview", "RR_Hub_Cat_Overview");
            overview.customDraw = DrawNutritionOverview;
        }

        private static Category AddCategory(string id, string labelKey)
        {
            Category c = new Category { id = id, labelKey = labelKey };
            categories.Add(c);
            return c;
        }

        private static void Bool(Category c, string field, string labelKey, string tipKey, Action onChange = null) => AddEntry(c, field, labelKey, tipKey, onChange);
        private static void Num(Category c, string field, string labelKey, string tipKey, Action onChange = null) => AddEntry(c, field, labelKey, tipKey, onChange);

        private static void AddEntry(Category c, string field, string labelKey, string tipKey, Action onChange)
        {
            FieldInfo fi = typeof(GlobalSettings).GetField(field, BindingFlags.Public | BindingFlags.Static);
            if (fi == null)
            {
                Log.Warning($"[RimRound] Settings hub: unknown GlobalSettings field '{field}'.");
                return;
            }
            c.entries.Add(new SettingEntry { fieldName = field, labelKey = labelKey, tipKey = tipKey, onChange = onChange, field = fi });
        }

        #endregion

        #region Window state

        private const float SidebarWidth = 200f;
        private const float HeaderHeight = 40f;
        private const float RowHeight = 28f;
        private const float FieldWidth = 96f;

        // selection: either a built-in category or an external page
        private Category selectedCategory;
        private ExternalSettingsPage selectedExternal;
        private string searchText = "";
        private Vector2 sidebarScroll = Vector2.zero;
        private Vector2 contentScroll = Vector2.zero;
        private float lastContentHeight = 600f;
        private float lastSidebarHeight = 400f;
        private static string alienSearch = "";

        public override Vector2 RequestedTabSize
        {
            get
            {
                float w = Mathf.Min(1100f, Verse.UI.screenWidth - 20f);
                float h = Mathf.Min(820f, Verse.UI.screenHeight - 35f - 20f);
                return new Vector2(Mathf.Max(720f, w), Mathf.Max(480f, h));
            }
        }

        public override void PreOpen()
        {
            base.PreOpen();
            if (selectedCategory == null && selectedExternal == null)
                selectedCategory = categories.FirstOrDefault();
        }

        public override void PostClose()
        {
            base.PostClose();
            // Make sure invalid ranges typed into number fields do not survive closing the window.
            CheckMaxMinThresholds();
        }

        #endregion

        public override void DoWindowContents(Rect inRect)
        {
            GameFont prevFont = Text.Font;
            TextAnchor prevAnchor = Text.Anchor;
            Color prevColor = GUI.color;
            try
            {
                Rect header = new Rect(inRect.x, inRect.y, inRect.width, HeaderHeight);
                DrawHeader(header);

                Rect body = new Rect(inRect.x, header.yMax + 6f, inRect.width, inRect.height - header.height - 6f);
                Rect sidebar = new Rect(body.x, body.y, SidebarWidth, body.height);
                Rect content = new Rect(sidebar.xMax + 10f, body.y, body.width - SidebarWidth - 10f, body.height);

                DrawSidebar(sidebar);
                Widgets.DrawMenuSection(content);
                DrawContent(content.ContractedBy(8f));
            }
            finally
            {
                Text.Font = prevFont;
                Text.Anchor = prevAnchor;
                GUI.color = prevColor;
            }
        }

        private void DrawHeader(Rect rect)
        {
            Text.Font = GameFont.Medium;
            Text.Anchor = TextAnchor.MiddleLeft;
            Rect title = new Rect(rect.x, rect.y, 260f, rect.height);
            Widgets.Label(title, "RR_Mtw_Title".Translate().Resolve().Trim());
            Text.Font = GameFont.Small;

            // Right side buttons
            float btnW = 110f;
            Rect resetAll = new Rect(rect.xMax - btnW, rect.y + 6f, btnW, 28f);
            Rect resetTab = new Rect(resetAll.x - btnW - 6f, rect.y + 6f, btnW, 28f);

            if (Widgets.ButtonText(resetAll, "RR_Hub_ResetAll".Translate()))
            {
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("RR_Hub_ResetAllConfirm".Translate(), ResetEverything, true));
            }
            TooltipHandler.TipRegion(resetAll, "RR_Hub_ResetAllTip".Translate());

            bool searching = !searchText.NullOrEmpty();
            if (Widgets.ButtonText(resetTab, "RR_Hub_ResetTab".Translate(), true, true, !searching))
            {
                ResetCurrentPage();
                SoundDefOf.Click.PlayOneShotOnCamera(null);
            }
            TooltipHandler.TipRegion(resetTab, "RR_Hub_ResetTabTip".Translate());

            // Search box
            float searchW = Mathf.Min(320f, resetTab.x - title.xMax - 20f);
            Rect search = new Rect(resetTab.x - searchW - 10f, rect.y + 7f, searchW, 26f);
            Rect clear = new Rect(search.xMax - 24f, search.y + 1f, 24f, 24f);
            string newText = Widgets.TextField(new Rect(search.x, search.y, search.width - 26f, search.height), searchText);
            if (newText != searchText)
            {
                searchText = newText;
                contentScroll = Vector2.zero;
            }
            if (searchText.NullOrEmpty())
            {
                GUI.color = Color.gray;
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(new Rect(search.x + 6f, search.y, search.width, search.height), "RR_Hub_SearchPlaceholder".Translate());
                GUI.color = Color.white;
            }
            else if (Widgets.ButtonImage(clear, TexButton.CloseXSmall))
            {
                searchText = "";
                contentScroll = Vector2.zero;
                GUI.FocusControl(null);
            }

            Text.Anchor = TextAnchor.UpperLeft;
        }

        private void DrawSidebar(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            Rect outRect = rect.ContractedBy(4f);
            Rect view = new Rect(0f, 0f, outRect.width - 16f, Mathf.Max(lastSidebarHeight, outRect.height));
            Widgets.BeginScrollView(outRect, ref sidebarScroll, view);
            float y = 0f;
            Text.Font = GameFont.Small;

            GroupHeading(ref y, view.width, "RimRound");
            foreach (Category c in categories)
            {
                if (SidebarButton(ref y, view.width, c.labelKey.Translate(), selectedExternal == null && selectedCategory == c, CountModified(c)))
                {
                    selectedCategory = c;
                    selectedExternal = null;
                    contentScroll = Vector2.zero;
                    searchText = "";
                }
            }

            string lastGroup = null;
            foreach (ExternalSettingsPage page in externalPages)
            {
                string group = page.group?.Invoke() ?? "RR_Hub_Addons".Translate().Resolve();
                if (group != lastGroup)
                {
                    y += 6f;
                    GroupHeading(ref y, view.width, group);
                    lastGroup = group;
                }
                if (SidebarButton(ref y, view.width, SafeLabel(page), selectedExternal == page, 0))
                {
                    selectedExternal = page;
                    selectedCategory = null;
                    searchText = "";
                }
            }

            lastSidebarHeight = y + 4f;
            Widgets.EndScrollView();
        }

        private static string SafeLabel(ExternalSettingsPage page)
        {
            try { return page.label?.Invoke() ?? page.id; }
            catch { return page.id; }
        }

        private static void GroupHeading(ref float y, float width, string text)
        {
            Text.Font = GameFont.Tiny;
            GUI.color = new Color(0.7f, 0.7f, 0.7f);
            Widgets.Label(new Rect(4f, y, width, 18f), text.ToUpperInvariant());
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            y += 20f;
        }

        private static bool SidebarButton(ref float y, float width, string label, bool selected, int modified)
        {
            Rect r = new Rect(0f, y, width, 28f);
            y += 30f;
            if (selected)
                Widgets.DrawBoxSolid(r, SidebarSelected);
            else if (Mouse.IsOver(r))
                Widgets.DrawHighlight(r);

            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(new Rect(r.x + 8f, r.y, r.width - 40f, r.height), label.Truncate(r.width - 44f));
            if (modified > 0)
            {
                Text.Anchor = TextAnchor.MiddleRight;
                GUI.color = ModifiedColor;
                Widgets.Label(new Rect(r.x, r.y, r.width - 6f, r.height), modified.ToString());
                GUI.color = Color.white;
                TooltipHandler.TipRegion(r, "RR_Hub_ModifiedCount".Translate(modified));
            }
            Text.Anchor = TextAnchor.UpperLeft;

            bool clicked = Widgets.ButtonInvisible(r);
            if (clicked)
                SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
            return clicked;
        }

        private static int CountModified(Category c)
        {
            int n = 0;
            for (int i = 0; i < c.entries.Count; i++)
                if (!c.entries[i].IsDefault())
                    n++;
            return n;
        }

        private void DrawContent(Rect rect)
        {
            if (!searchText.NullOrEmpty())
            {
                DrawSearchResults(rect);
                return;
            }

            if (selectedExternal != null)
            {
                Text.Font = GameFont.Medium;
                Widgets.Label(new Rect(rect.x, rect.y, rect.width, 32f), SafeLabel(selectedExternal));
                Text.Font = GameFont.Small;
                Rect pageRect = new Rect(rect.x, rect.y + 36f, rect.width, rect.height - 36f);
                try
                {
                    selectedExternal.draw(pageRect, ref selectedExternal.scroll);
                }
                catch (Exception e)
                {
                    Log.ErrorOnce($"[RimRound] Settings page '{selectedExternal.id}' threw: {e}", GenText.StableStringHash(selectedExternal.id) ^ 0x5151);
                }
                return;
            }

            Category cat = selectedCategory ?? categories[0];
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(rect.x, rect.y, rect.width, 32f), cat.labelKey.Translate());
            Text.Font = GameFont.Small;

            Rect outRect = new Rect(rect.x, rect.y + 36f, rect.width, rect.height - 36f);
            Rect view = new Rect(0f, 0f, outRect.width - 16f, Mathf.Max(lastContentHeight, outRect.height));
            Widgets.BeginScrollView(outRect, ref contentScroll, view);
            float y = 0f;
            if (cat.customDraw != null)
            {
                y += cat.customDraw(new Rect(0f, 0f, view.width, outRect.height));
            }
            else
            {
                for (int i = 0; i < cat.entries.Count; i++)
                    DrawEntry(cat.entries[i], ref y, view.width, i);
            }
            lastContentHeight = y + 10f;
            Widgets.EndScrollView();
        }

        private void DrawSearchResults(Rect rect)
        {
            string q = searchText.Trim().ToLowerInvariant();
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(rect.x, rect.y, rect.width, 32f), "RR_Hub_SearchResults".Translate(searchText));
            Text.Font = GameFont.Small;

            Rect outRect = new Rect(rect.x, rect.y + 36f, rect.width, rect.height - 36f);
            Rect view = new Rect(0f, 0f, outRect.width - 16f, Mathf.Max(lastContentHeight, outRect.height));
            Widgets.BeginScrollView(outRect, ref contentScroll, view);
            float y = 0f;
            int found = 0;
            foreach (Category c in categories)
            {
                bool headed = false;
                for (int i = 0; i < c.entries.Count; i++)
                {
                    SettingEntry e = c.entries[i];
                    if (!Matches(e, q))
                        continue;
                    if (!headed)
                    {
                        GUI.color = new Color(0.75f, 0.85f, 1f);
                        Widgets.Label(new Rect(0f, y, view.width, 24f), c.labelKey.Translate());
                        GUI.color = Color.white;
                        y += 26f;
                        headed = true;
                    }
                    DrawEntry(e, ref y, view.width, found++);
                }
            }

            foreach (ExternalSettingsPage page in externalPages)
            {
                string label = SafeLabel(page);
                if (label.ToLowerInvariant().Contains(q) || (page.keywords?.Contains(q) ?? false))
                {
                    Rect r = new Rect(0f, y, view.width, RowHeight);
                    if (Widgets.ButtonText(r.LeftPartPixels(Mathf.Min(360f, r.width)), "RR_Hub_GoToPage".Translate(label)))
                    {
                        selectedExternal = page;
                        selectedCategory = null;
                        searchText = "";
                    }
                    y += RowHeight + 2f;
                    found++;
                }
            }

            if (found == 0)
            {
                GUI.color = Color.gray;
                Widgets.Label(new Rect(0f, y + 10f, view.width, 30f), "RR_Hub_NoResults".Translate());
                GUI.color = Color.white;
                y += 40f;
            }

            lastContentHeight = y + 10f;
            Widgets.EndScrollView();
        }

        private static bool Matches(SettingEntry e, string q)
        {
            if (e.Label.ToLowerInvariant().Contains(q))
                return true;
            if (!e.tipKey.NullOrEmpty() && e.tipKey.CanTranslate() && e.tipKey.Translate().Resolve().ToLowerInvariant().Contains(q))
                return true;
            return e.fieldName.ToLowerInvariant().Contains(q);
        }

        private static void DrawEntry(SettingEntry e, ref float y, float width, int index)
        {
            Rect row = new Rect(0f, y, width, RowHeight);
            y += RowHeight + 2f;

            if (index % 2 == 1)
                Widgets.DrawLightHighlight(row);
            if (Mouse.IsOver(row))
                Widgets.DrawHighlight(row);

            bool isDefault = e.IsDefault();
            Rect resetRect = new Rect(row.xMax - 26f, row.y + 2f, 24f, 24f);
            Rect controlArea = new Rect(row.x + 6f, row.y, row.width - 36f, row.height);

            if (!e.tipKey.NullOrEmpty() && e.tipKey.CanTranslate())
                TooltipHandler.TipRegion(controlArea, e.tipKey.Translate());

            GUI.color = isDefault ? Color.white : ModifiedColor;
            if (e.IsBool)
            {
                bool val = (bool)e.field.GetValue(null);
                bool before = val;
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.CheckboxLabeled(controlArea, e.Label, ref val);
                if (val != before)
                {
                    e.field.SetValue(null, val);
                    e.onChange?.Invoke();
                }
            }
            else
            {
                Text.Anchor = TextAnchor.MiddleLeft;
                Rect labelRect = new Rect(controlArea.x, controlArea.y, controlArea.width - FieldWidth - 8f, controlArea.height);
                Widgets.Label(labelRect, e.Label.Truncate(labelRect.width));
                GUI.color = Color.white;
                Rect fieldRect = new Rect(controlArea.xMax - FieldWidth, row.y + 2f, FieldWidth, 24f);
                DrawNumericField(e, fieldRect);
            }
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;

            if (!isDefault)
            {
                if (Widgets.ButtonImage(resetRect, ResetTex))
                {
                    GlobalSettings.ResetField(e.fieldName);
                    e.onChange?.Invoke();
                    SoundDefOf.Click.PlayOneShotOnCamera(null);
                }
                TooltipHandler.TipRegion(resetRect, "RR_Hub_ResetFieldTip".Translate(DefaultValueString(e)));
            }
        }

        private static string DefaultValueString(SettingEntry e)
        {
            if (e.IsBool) return GlobalSettings.GetDefaultBool(e.fieldName) ? "On" : "Off";
            if (e.IsInt) return GlobalSettings.GetDefaultNumeric<int>(e.fieldName).ToString();
            return GlobalSettings.GetDefaultNumeric<float>(e.fieldName).ToString("0.###");
        }

        private static void DrawNumericField(SettingEntry e, Rect rect)
        {
            if (e.IsInt)
            {
                var d = (NumericFieldData<int>)e.field.GetValue(null);
                int val = d.threshold;
                string buf = d.stringBuffer;
                Widgets.TextFieldNumeric(rect, ref val, ref buf, Prefs.DevMode ? int.MinValue : d.min, Prefs.DevMode ? int.MaxValue : d.max);
                if (val != d.threshold || buf != d.stringBuffer)
                {
                    bool changed = val != d.threshold;
                    d.threshold = val;
                    d.stringBuffer = buf;
                    e.field.SetValue(null, d);
                    if (changed) e.onChange?.Invoke();
                }
            }
            else
            {
                var d = (NumericFieldData<float>)e.field.GetValue(null);
                float val = d.threshold;
                string buf = d.stringBuffer;
                Widgets.TextFieldNumeric(rect, ref val, ref buf, Prefs.DevMode ? float.MinValue : d.min, Prefs.DevMode ? float.MaxValue : d.max);
                if (!Mathf.Approximately(val, d.threshold) || buf != d.stringBuffer)
                {
                    bool changed = !Mathf.Approximately(val, d.threshold);
                    d.threshold = val;
                    d.stringBuffer = buf;
                    e.field.SetValue(null, d);
                    if (changed) e.onChange?.Invoke();
                }
            }
        }

        #region Reset

        private void ResetCurrentPage()
        {
            if (selectedExternal != null)
            {
                selectedExternal.reset?.Invoke();
                return;
            }
            Category cat = selectedCategory;
            if (cat == null)
                return;
            ResetCategory(cat);
        }

        private static void ResetCategory(Category cat)
        {
            HashSet<Action> actions = new HashSet<Action>();
            foreach (SettingEntry e in cat.entries)
            {
                if (e.IsDefault())
                    continue;
                GlobalSettings.ResetField(e.fieldName);
                if (e.onChange != null)
                    actions.Add(e.onChange);
            }
            foreach (Action a in actions)
                a();
            cat.customReset?.Invoke();
        }

        private static void ResetEverything()
        {
            GlobalSettings.ResetToDefaults();
            RacialBodyTypeInfoUtility.ResetAllRaceBodySets();
            CheckMaxMinThresholds();
            SafeWithGame(() =>
            {
                DirtyAllHediffSetCaches();
                RefreshMovementAbility();
                BodyTypeUtility.AssignBodyTypeCategoricalExemptions(true);
                BodyTypeUtility.UpdateAllPawnSprites();
            });
            foreach (ExternalSettingsPage page in externalPages)
            {
                try { page.reset?.Invoke(); }
                catch (Exception ex) { Log.Error($"[RimRound] Reset of settings page '{page.id}' failed: {ex}"); }
            }
            Messages.Message("RR_Hub_ResetAllDone".Translate(), MessageTypeDefOf.NeutralEvent, false);
        }

        #endregion

        #region Alien bodies

        private static float DrawAlienBodies(Rect rect)
        {
            float y = rect.y;
            Text.Font = GameFont.Small;

            Rect searchRect = new Rect(rect.x, y, Mathf.Min(300f, rect.width * 0.5f), 26f);
            alienSearch = Widgets.TextField(searchRect, alienSearch);
            if (alienSearch.NullOrEmpty())
            {
                GUI.color = Color.gray;
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(new Rect(searchRect.x + 6f, searchRect.y, searchRect.width, searchRect.height), "RR_Hub_FilterRaces".Translate());
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
            }
            y += 32f;

            GUI.color = Color.gray;
            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(rect.x, y, rect.width, 20f), "RR_Hub_AlienBodiesHint".Translate());
            Text.Font = GameFont.Small;
            GUI.color = Color.white;
            y += 22f;

            string q = alienSearch.Trim().ToLowerInvariant();
            int index = 0;
            float genderColW = (rect.width - 260f) / 3f;

            foreach (string raceDefName in RacialBodyTypeInfoUtility.raceToProperDictDictionary.Keys.OrderBy(k => k).ToList())
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(raceDefName);
                if (!(def is AlienRace.ThingDef_AlienRace))
                    continue;

                string raceLabel = def.LabelCap.NullOrEmpty() ? raceDefName : def.LabelCap.ToString();
                if (!q.NullOrEmpty() && !raceLabel.ToLowerInvariant().Contains(q) && !raceDefName.ToLowerInvariant().Contains(q))
                    continue;

                Rect row = new Rect(rect.x, y, rect.width, RowHeight);
                if (index++ % 2 == 1)
                    Widgets.DrawLightHighlight(row);

                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(new Rect(row.x + 4f, row.y, 190f, row.height), raceLabel.Truncate(186f));
                TooltipHandler.TipRegion(new Rect(row.x, row.y, 190f, row.height), raceDefName);
                Text.Anchor = TextAnchor.UpperLeft;

                float x = row.x + 196f;
                foreach (Gender g in new[] { Gender.Male, Gender.Female, Gender.None })
                {
                    Rect btn = new Rect(x, row.y + 2f, genderColW - 4f, 24f);
                    string current = RacialBodyTypeInfoUtility.GetBodySetName(raceDefName, g);
                    string gLabel = g == Gender.None ? "RR_Hub_GenderNone".Translate().Resolve() : g.GetLabel().CapitalizeFirst();
                    if (Widgets.ButtonText(btn, $"{gLabel}: {current}".Truncate(btn.width - 6f)))
                    {
                        string race = raceDefName;
                        Gender gender = g;
                        List<FloatMenuOption> opts = new List<FloatMenuOption>();
                        foreach (string setName in RacialBodyTypeInfoUtility.genderedSets.Keys)
                        {
                            string chosen = setName;
                            opts.Add(new FloatMenuOption(chosen + (chosen == current ? " вњ“" : ""), () =>
                            {
                                RacialBodyTypeInfoUtility.SetBodySetOverride(race, gender, chosen);
                                SafeWithGame(BodyTypeUtility.UpdateAllPawnSprites);
                            }));
                        }
                        Find.WindowStack.Add(new FloatMenu(opts));
                    }
                    TooltipHandler.TipRegion(btn, "RR_CustomBodySetTip".Translate());
                    x += genderColW;
                }

                Rect reset = new Rect(row.xMax - 60f, row.y + 2f, 56f, 24f);
                if (Widgets.ButtonText(reset, "RR_Hub_Reset".Translate()))
                {
                    RacialBodyTypeInfoUtility.ResetRaceBodySet(raceDefName);
                    SafeWithGame(BodyTypeUtility.UpdateAllPawnSprites);
                }

                y += RowHeight + 2f;
            }

            if (index == 0)
            {
                GUI.color = Color.gray;
                Widgets.Label(new Rect(rect.x, y + 6f, rect.width, 28f), "RR_Hub_NoAlienRaces".Translate());
                GUI.color = Color.white;
                y += 36f;
            }

            return y - rect.y;
        }

        #endregion

        #region Nutrition overview

        private static Map nutritionSnapshotMap;
        private static NutritionTable nutritionSnapshot;
        private static float nutritionSnapshotTotal;
        private static float nutritionSnapshotExpires;

        public static void ClearNutritionSnapshot()
        {
            nutritionSnapshotMap = null;
            nutritionSnapshot = default;
            nutritionSnapshotTotal = 0f;
            nutritionSnapshotExpires = 0f;
        }

        private static float DrawNutritionOverview(Rect rect)
        {
            Map map = Find.CurrentMap;
            if (map == null)
            {
                GUI.color = Color.gray;
                Widgets.Label(new Rect(rect.x, rect.y, rect.width, 28f), "RR_Hub_NoMap".Translate());
                GUI.color = Color.white;
                return 30f;
            }

            if (map != nutritionSnapshotMap || Time.realtimeSinceStartup >= nutritionSnapshotExpires)
            {
                nutritionSnapshotMap = map;
                ResourceCounter counter = map.resourceCounter;
                nutritionSnapshot = counter == null ? new NutritionTable() : TotalHumanEdibleNutritionOfType(counter);
                nutritionSnapshotTotal = counter?.TotalHumanEdibleNutrition ?? 0f;
                nutritionSnapshotExpires = Time.realtimeSinceStartup + 1f;
            }

            NutritionTable t = nutritionSnapshot;
            float total = nutritionSnapshotTotal;
            float undesirable = t.MealAwful + t.RawBad + t.DesperateOnly + t.DesperateOnlyForHumanlikes;
            float other = total - (t.MealSimple + t.MealFine + t.MealLavish + t.Undefined + undesirable);
            int fedPawns = map.mapPawns.ColonistCount + map.mapPawns.SlavesOfColonySpawned.Count;

            var rows = new List<Pair<string, float>>
            {
                new Pair<string, float>("RR_Mtw_NutritionOverview_TotalNutrition".Translate(), total),
                new Pair<string, float>("RR_Mtw_NutritionOverview_SimpleMealNutrition".Translate(), t.MealSimple),
                new Pair<string, float>("RR_Mtw_NutritionOverview_FineMealNutrition".Translate(), t.MealFine),
                new Pair<string, float>("RR_Mtw_NutritionOverview_LavishMealNutrition".Translate(), t.MealLavish),
                new Pair<string, float>("RR_Mtw_NutritionOverview_UndesireableNutrition".Translate(), undesirable),
                new Pair<string, float>("RR_Mtw_NutritionOverview_OtherNutrition".Translate(), other),
                new Pair<string, float>("RR_Mtw_NutritionPerPawnLabel".Translate(), fedPawns > 0 ? total / fedPawns : 0f),
            };

            float y = rect.y;
            float w = Mathf.Min(480f, rect.width);
            for (int i = 0; i < rows.Count; i++)
            {
                Rect r = new Rect(rect.x, y, w, RowHeight);
                if (i % 2 == 1) Widgets.DrawLightHighlight(r);
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(r.ContractedBy(4f, 0f), rows[i].First);
                Text.Anchor = TextAnchor.MiddleRight;
                Widgets.Label(r.ContractedBy(4f, 0f), rows[i].Second.ToString("F1"));
                y += RowHeight;
            }
            Text.Anchor = TextAnchor.UpperLeft;
            return y - rect.y;
        }

        internal static NutritionTable TotalHumanEdibleNutritionOfType(ResourceCounter rc)
        {
            NutritionTable nutritionTable = new NutritionTable();
            Dictionary<ThingDef, int> dict = (Dictionary<ThingDef, int>)Traverse.Create(rc).Field("countedAmounts").GetValue();
            if (dict == null)
                return nutritionTable;

            foreach (KeyValuePair<ThingDef, int> keyValuePair in dict)
            {
                if (!(keyValuePair.Key.IsNutritionGivingIngestible && keyValuePair.Key.ingestible.HumanEdible))
                    continue;

                float num = keyValuePair.Key.GetStatValueAbstract(StatDefOf.Nutrition, null) * keyValuePair.Value;
                switch (keyValuePair.Key.ingestible.preferability)
                {
                    case FoodPreferability.NeverForNutrition: nutritionTable.NeverForNutrition += num; break;
                    case FoodPreferability.DesperateOnly: nutritionTable.DesperateOnly += num; break;
                    case FoodPreferability.DesperateOnlyForHumanlikes: nutritionTable.DesperateOnlyForHumanlikes += num; break;
                    case FoodPreferability.RawBad: nutritionTable.RawBad += num; break;
                    case FoodPreferability.RawTasty: nutritionTable.RawTasty += num; break;
                    case FoodPreferability.MealAwful: nutritionTable.MealAwful += num; break;
                    case FoodPreferability.MealSimple: nutritionTable.MealSimple += num; break;
                    case FoodPreferability.MealFine: nutritionTable.MealFine += num; break;
                    case FoodPreferability.MealLavish: nutritionTable.MealLavish += num; break;
                    default: nutritionTable.Undefined += num; break;
                }
            }
            return nutritionTable;
        }

        #endregion

        #region Helpers

        private static void SafeWithGame(Action action)
        {
            if (Current.ProgramState != ProgramState.Playing || Current.Game == null)
                return;
            try { action(); }
            catch (Exception e) { Log.Error($"[RimRound] Settings refresh failed: {e}"); }
        }

        static void CheckMaxMinThresholds()
        {
            if (GlobalSettings.minWeight.threshold >= GlobalSettings.maxWeight.threshold)
            {
                GlobalSettings.minWeight.threshold = (int)GlobalSettings.minWeight.min;
                GlobalSettings.minWeight.stringBuffer = null;
                GlobalSettings.maxWeight.threshold = 99999;
                GlobalSettings.maxWeight.stringBuffer = null;
            }
            if (GlobalSettings.minimumAgeForCustomBody.threshold > GlobalSettings.maximumAgeForCustomBody.threshold)
            {
                GlobalSettings.maximumAgeForCustomBody.threshold = GlobalSettings.minimumAgeForCustomBody.threshold;
                GlobalSettings.maximumAgeForCustomBody.stringBuffer = null;
            }
        }

        static void DirtyAllHediffSetCaches()
        {
            List<Pawn> pawns = GeneralUtility.GetAllGlobalHumanlikePawns();
            foreach (Pawn pawn in pawns)
            {
                if (pawn?.health?.hediffSet is HediffSet h)
                    h.DirtyCache();
            }
        }

        static void RefreshMovementAbility()
        {
            List<Pawn> pawns = GeneralUtility.GetAllGlobalHumanlikePawns();
            foreach (Pawn pawn in pawns)
            {
                if (Utilities.HediffUtility.GetHediffOfDefFrom(RimRound.Defs.HediffDefOf.RimRound_Weight, pawn) is Hediff h)
                    pawn.health.Notify_HediffChanged(h);
            }
        }

        #endregion
    }
}
