using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace RimRound.FeedOther
{
    public sealed class AutoMilkExpressionGameComponent : GameComponent
    {
        private List<Pawn> enabledPawns = new List<Pawn>();

        public AutoMilkExpressionGameComponent(Game game)
        {
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(
                ref enabledPawns,
                "rrFeedOtherAutoMilkExpressionPawns",
                LookMode.Reference);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (enabledPawns == null)
                {
                    enabledPawns = new List<Pawn>();
                }
                else
                {
                    enabledPawns.RemoveAll(pawn => pawn == null);
                    for (int index = enabledPawns.Count - 1; index >= 0; index--)
                    {
                        if (enabledPawns.IndexOf(enabledPawns[index]) != index)
                        {
                            enabledPawns.RemoveAt(index);
                        }
                    }
                }
            }
        }

        public bool IsEnabled(Pawn pawn)
        {
            return pawn != null && enabledPawns != null && enabledPawns.Contains(pawn);
        }

        public void SetEnabled(Pawn pawn, bool enabled)
        {
            if (pawn == null)
            {
                return;
            }

            if (enabledPawns == null)
            {
                enabledPawns = new List<Pawn>();
            }

            if (enabled)
            {
                if (!enabledPawns.Contains(pawn))
                {
                    enabledPawns.Add(pawn);
                }
            }
            else
            {
                enabledPawns.RemoveAll(candidate => candidate == pawn);
            }
        }
    }

    public static class AutoMilkExpressionUtility
    {
        private const float ChargeEpsilon = 0.00001f;
        private static ThingDef cachedMilkDef;
        private static ThingDef cachedWeirdMilkDef;
        private static HediffDef cachedLactatingDef;
        private static HediffDef cachedGlutExposureDef;
        private static HediffDef cachedMeldOvergrowthDef;
        private static bool lookedExpansion;
        private static Type expansionCompType;
        private static System.Reflection.FieldInfo expansionStoredField;
        private static System.Reflection.FieldInfo expansionMaxField;
        private static System.Reflection.MethodInfo expansionRecacheMethod;

        public static AutoMilkExpressionGameComponent Settings
        {
            get
            {
                return Current.Game == null
                    ? null
                    : Current.Game.GetComponent<AutoMilkExpressionGameComponent>();
            }
        }

        public static ThingDef MilkDef
        {
            get
            {
                if (cachedMilkDef == null)
                {
                    cachedMilkDef = DefDatabase<ThingDef>.GetNamedSilentFail("Milk");
                }

                return cachedMilkDef;
            }
        }

        private static ThingDef WeirdMilkDef =>
            cachedWeirdMilkDef ?? (cachedWeirdMilkDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_WeirdMilk"));

        private static void EnsureExpansionLooked()
        {
            if (lookedExpansion)
                return;
            lookedExpansion = true;
            expansionCompType = AccessTools.TypeByName("EuterpeMilkyTitfuck.HediffComp_Lactation");
            if (expansionCompType == null)
                return;
            expansionStoredField = AccessTools.Field(expansionCompType, "currentNutritionStored");
            expansionMaxField = AccessTools.Field(expansionCompType, "maximumNutritionStored");
            expansionRecacheMethod = AccessTools.Method(expansionCompType, "RecacheStats");
        }

        private static HediffComp GetExpansionLactationComp(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null)
                return null;
            EnsureExpansionLooked();
            if (expansionCompType == null || expansionStoredField == null || expansionMaxField == null)
                return null;

            if (cachedLactatingDef == null)
                cachedLactatingDef = DefDatabase<HediffDef>.GetNamedSilentFail("Lactating");
            if (cachedLactatingDef == null)
                return null;

            HediffWithComps lactating = pawn.health.hediffSet.GetFirstHediffOfDef(cachedLactatingDef) as HediffWithComps;
            if (lactating?.comps == null)
                return null;
            for (int i = 0; i < lactating.comps.Count; i++)
            {
                if (expansionCompType.IsInstanceOfType(lactating.comps[i]))
                    return lactating.comps[i];
            }
            return null;
        }

        private static bool HasContaminationCondition(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null)
                return false;
            if (cachedGlutExposureDef == null)
                cachedGlutExposureDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_GluttoniumExposure");
            if (cachedMeldOvergrowthDef == null)
                cachedMeldOvergrowthDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_MeldOvergrowth");

            bool hasGlut = cachedGlutExposureDef != null &&
                (pawn.health.hediffSet.GetFirstHediffOfDef(cachedGlutExposureDef)?.Severity ?? 0f) > 0.01f;
            bool hasMeld = cachedMeldOvergrowthDef != null &&
                pawn.health.hediffSet.GetFirstHediffOfDef(cachedMeldOvergrowthDef) != null;
            return hasGlut || hasMeld;
        }

        public static HediffComp_Lactating GetLactatingComp(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null)
            {
                return null;
            }

            if (cachedLactatingDef == null)
            {
                cachedLactatingDef = DefDatabase<HediffDef>.GetNamedSilentFail("Lactating");
            }

            if (cachedLactatingDef == null)
            {
                return null;
            }

            HediffWithComps lactating = pawn.health.hediffSet
                .GetFirstHediffOfDef(cachedLactatingDef) as HediffWithComps;
            return lactating?.TryGetComp<HediffComp_Lactating>();
        }

        public static bool ShouldShowToggle(Pawn pawn)
        {
            return FeedOtherMod.Settings.automaticMilkExpressionEnabled &&
                pawn != null && !pawn.Dead && pawn.Spawned && pawn.IsPlayerControlled &&
                pawn.RaceProps.Humanlike && pawn.gender == Gender.Female && MilkDef != null &&
                (GetLactatingComp(pawn) != null || GetExpansionLactationComp(pawn) != null) &&
                Settings != null;
        }

        public static bool TryExpressMilk(HediffComp_Lactating lactating)
        {
            Pawn pawn = lactating?.parent?.pawn;
            if (pawn == null || lactating.Props == null ||
                lactating.Charge + ChargeEpsilon < lactating.Props.fullChargeAmount)
            {
                return false;
            }

            return TryExpressAmount(pawn, lactating.Charge, consumed => lactating.GreedyConsume(consumed));
        }

        public static bool TryExpressForPawn(Pawn pawn)
        {
            if (pawn == null || Settings == null || !Settings.IsEnabled(pawn))
                return false;

            HediffComp expansion = GetExpansionLactationComp(pawn);
            if (expansion != null)
            {
                expansionRecacheMethod?.Invoke(expansion, null);
                float stored = (float)expansionStoredField.GetValue(expansion);
                float max = (float)expansionMaxField.GetValue(expansion);
                if (max > ChargeEpsilon && stored + ChargeEpsilon >= max)
                {
                    return TryExpressAmount(pawn, stored, consumed =>
                    {
                        float current = (float)expansionStoredField.GetValue(expansion);
                        expansionStoredField.SetValue(expansion, Mathf.Max(0f, current - consumed));
                    });
                }
                return false;
            }

            HediffComp_Lactating vanilla = GetLactatingComp(pawn);
            return vanilla != null && TryExpressMilk(vanilla);
        }

        private static bool TryExpressAmount(Pawn pawn, float availableNutrition, Action<float> consumeAction)
        {
            AutoMilkExpressionGameComponent settings = Settings;
            ThingDef spawnDef = HasContaminationCondition(pawn) && WeirdMilkDef != null
                ? WeirdMilkDef
                : MilkDef;
            if (pawn == null || settings == null || !settings.IsEnabled(pawn) ||
                !ShouldShowToggle(pawn) || spawnDef == null || pawn.Map == null)
            {
                return false;
            }

            float nutritionPerMilk = spawnDef.GetStatValueAbstract(StatDefOf.Nutrition, null);
            if (nutritionPerMilk <= ChargeEpsilon)
            {
                return false;
            }

            int milkCount = Mathf.FloorToInt(
                (availableNutrition + ChargeEpsilon) / nutritionPerMilk);
            milkCount = Math.Min(milkCount, spawnDef.stackLimit);
            if (milkCount <= 0)
            {
                return false;
            }

            Thing milk = ThingMaker.MakeThing(spawnDef, null);
            milk.stackCount = milkCount;
            if (!GenPlace.TryPlaceThing(
                milk,
                pawn.Position,
                pawn.Map,
                ThingPlaceMode.Near))
            {
                if (!milk.Destroyed)
                {
                    milk.Destroy(DestroyMode.Vanish);
                }

                return false;
            }

            consumeAction?.Invoke(milkCount * nutritionPerMilk);
            return true;
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetGizmos))]
    public static class Pawn_GetGizmos_AutoMilkExpressionPatch
    {
        public static IEnumerable<Gizmo> Postfix(
            IEnumerable<Gizmo> __result,
            Pawn __instance)
        {
            if (__result != null)
            {
                foreach (Gizmo gizmo in __result)
                {
                    yield return gizmo;
                }
            }

            if (!AutoMilkExpressionUtility.ShouldShowToggle(__instance))
            {
                yield break;
            }

            AutoMilkExpressionGameComponent settings = AutoMilkExpressionUtility.Settings;
            HediffComp_Lactating lactating = AutoMilkExpressionUtility.GetLactatingComp(__instance);
            Command_Toggle toggle = new Command_Toggle
            {
                defaultLabel = "RR_AutoExpressMilkLabel".Translate(),
                defaultDesc = "RR_AutoExpressMilkDesc".Translate(),
                icon = AutoMilkExpressionUtility.MilkDef.uiIcon,
                isActive = () => settings.IsEnabled(__instance),
                toggleAction = delegate
                {
                    bool enabled = !settings.IsEnabled(__instance);
                    settings.SetEnabled(__instance, enabled);
                    if (enabled)
                    {
                        AutoMilkExpressionUtility.TryExpressForPawn(__instance);
                    }
                }
            };

            yield return toggle;
        }
    }

    [HarmonyPatch(typeof(HediffComp_Lactating), nameof(HediffComp_Lactating.TryCharge))]
    public static class HediffComp_Lactating_TryCharge_AutoMilkExpressionPatch
    {
        public static void Postfix(HediffComp_Lactating __instance)
        {
            AutoMilkExpressionUtility.TryExpressMilk(__instance);
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.TickRare))]
    public static class Pawn_TickRare_AutoMilkExpressionPatch
    {
        public static void Postfix(Pawn __instance)
        {
            AutoMilkExpressionUtility.TryExpressForPawn(__instance);
        }
    }
}
