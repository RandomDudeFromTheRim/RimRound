using HarmonyLib;
using System.Reflection;
using System;
using System.Collections.Generic;
using System.Linq;
using RimRound.FeedingTube;
using RimWorld;
using Verse;

namespace RimRound.FeedOther
{
    [StaticConstructorOnStartup]
    public static class FeedOtherBootstrap
    {
        private static bool? appliedFoodNetworkV2Mode;

        static FeedOtherBootstrap()
        {
            Harmony harmony = new Harmony("RimRound.FeedOther");

            LongEventHandler.ExecuteWhenFinished(delegate
            {
                ApplyFoodNetworkPatchMode(true);
            });

            harmony.PatchAll(Assembly.GetExecutingAssembly());
            InstallHoverchairRenderPatch(harmony);

            // RimRound machines without a dedicated v2 patch (the food converter)
            // reach the liquid food network through FoodNetworkAccess.
            FoodNetworkAccess.Current = new FoodNetworkV2Access(FoodNetworkAccess.Current);

            // Install beta generation probabilities before any new pawn can
            // be generated. The category finalizer itself is Harmony-patched
            // after vanilla and RimRound trait generation.
            RimRoundTraitGenerationBeta.InitializeBetaRules();

            // Vanilla uses a fixed 1.5x chew duration for every patient. Replace
            // only the untouched vanilla driver so ordinary patient/prisoner
            // feeding respects the recipient's Eating Speed and our modest
            // assisted-feeding speed bonus without clobbering another mod's
            // custom FeedPatient driver.
            if (JobDefOf.FeedPatient != null &&
                JobDefOf.FeedPatient.driverClass ==
                    typeof(JobDriver_FoodFeedPatient))
            {
                JobDefOf.FeedPatient.driverClass =
                    typeof(JobDriver_FoodFeedPatientEatingSpeed);
            }

            RegisterUnifiedSettingsPages();
        }

        private static void RegisterUnifiedSettingsPages()
        {
            Func<string> group = () => "RR_FeedOtherSettingsGroup".Translate();

            void Add(FeedOtherSettingsPage page, string id, string labelKey, int order, string keywords)
            {
                FeedOtherSettingsPage captured = page;
                RimRound.UI.MainTabWindow_RRGlobalSettings.RegisterExternalPage(
                    new RimRound.UI.MainTabWindow_RRGlobalSettings.ExternalSettingsPage
                    {
                        id = id,
                        group = group,
                        label = () => labelKey.Translate(),
                        order = order,
                        keywords = keywords,
                        draw = (UnityEngine.Rect rect, ref UnityEngine.Vector2 scroll) =>
                        {
                            FeedOtherSettingsUI.DrawExternalPage(rect, captured, ref scroll);
                        },
                        reset = () =>
                        {
                            FeedOtherMod.Settings.ResetPage(captured);
                            FeedOtherMod.SaveSettings();
                        }
                    });
            }

            Add(FeedOtherSettingsPage.Feeding, "feedother_feeding", "RR_FeedOtherSettingsTabFeeding", 10, "feed partner bedside fullness target cutoff session");
            Add(FeedOtherSettingsPage.Cooldowns, "feedother_cooldowns", "RR_FeedOtherSettingsTabCooldowns", 20, "cooldown pair bypass manual");
            Add(FeedOtherSettingsPage.Social, "feedother_social", "RR_FeedOtherSettingsTabSocial", 30, "social dialogue chat recreation mood memory");
            Add(FeedOtherSettingsPage.PawnBehaviour, "feedother_behaviour", "RR_FeedOtherSettingsTabPawnBehaviour", 40, "idle eating milk lactation persuasion opinion shift");
            Add(FeedOtherSettingsPage.Prisoners, "feedother_prisoners", "RR_FeedOtherSettingsTabPrisoners", 50, "prisoner fatten bed lock warden");
            Add(FeedOtherSettingsPage.WorldGeneration, "feedother_world", "RR_FeedOtherSettingsTabWorld", 60, "traits opinions eating elasticity gluttonium veins orbital relief");
            Add(FeedOtherSettingsPage.FoodNetwork, "feedother_foodnet", "RR_FeedOtherSettingsTabFoodNetwork", 70, "food network pipe tank processor dispenser distiller feeder overlay");
        }

        private static void InstallHoverchairRenderPatch(Harmony harmony)
        {
            // RimWorld 1.6 moved apparel-node creation out of PawnRenderTree and
            // into DynamicPawnRenderNodeSetup_Apparel. Patch the small Boolean
            // gate instead of the iterator so rejecting a lying hoverchair cannot
            // leave the caller with a null enumerable.
            MethodInfo target = AccessTools.Method(
                typeof(DynamicPawnRenderNodeSetup_Apparel),
                "ShouldAddApparelNode",
                new Type[] { typeof(Apparel) });
            MethodInfo prefix = AccessTools.Method(
                typeof(HoverchairLyingRenderFix),
                nameof(HoverchairLyingRenderFix.Prefix));

            if (target == null || target.ReturnType != typeof(bool) || prefix == null)
            {
                Log.Warning("[RimRound Feed Other] RimWorld's apparel render gate " +
                    "could not be found; hoverchair lying-render suppression was skipped.");
                return;
            }

            try
            {
                harmony.Patch(target, prefix: new HarmonyMethod(prefix));
            }
            catch (Exception exception)
            {
                Log.Warning("[RimRound Feed Other] Hoverchair lying-render suppression " +
                    "could not be installed and was skipped: " +
                    exception.GetType().Name + ": " + exception.Message);
            }
        }

        internal static void ApplyFoodNetworkPatchMode(bool enabled)
        {
            // Legacy FoodNet v1 faucet/ingest patches have been removed; Food Network v2 is always active.
            if (appliedFoodNetworkV2Mode == true)
            {
                return;
            }

            FoodNetworkV2FaucetListerUtility.SyncAllMaps(false);
            ResetLegacyManagers();
            FoodNetworkV2MapComponent.MarkAllMapsDirty();
            appliedFoodNetworkV2Mode = true;
        }

        private static void ResetLegacyManagers()
        {
            if (Find.Maps == null)
            {
                return;
            }

            foreach (Map map in Find.Maps)
            {
                FoodTransmitter_NetManager manager =
                    FoodTransmitter_NetManager.For(map);
                if (manager != null)
                {
                    manager.ResetNetManager();
                }
            }
        }
    }
}
