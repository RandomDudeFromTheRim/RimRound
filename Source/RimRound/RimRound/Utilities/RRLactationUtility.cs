using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimRound.Utilities
{
    /// <summary>
    /// Milk, the RimRound way: Biotech's Lactating hediff, and Lactation Expansion's milk
    /// store on top of it when that mod is loaded (its comp replaces vanilla's). Lactation
    /// Expansion is only reached by reflection, so RimRound doesn't need it to load.
    /// </summary>
    public static class RRLactationUtility
    {
        static bool looked;
        static Type expansionComp;
        static FieldInfo storedField;
        static FieldInfo maxField;
        static MethodInfo recache;

        static void Look()
        {
            if (looked)
                return;
            looked = true;
            expansionComp = AccessTools.TypeByName("EuterpeMilkyTitfuck.HediffComp_Lactation");
            if (expansionComp == null)
                return;
            storedField = AccessTools.Field(expansionComp, "currentNutritionStored");
            maxField = AccessTools.Field(expansionComp, "maximumNutritionStored");
            recache = AccessTools.Method(expansionComp, "RecacheStats");
        }

        public static bool CanLactate(Pawn p) =>
            RimWorld.HediffDefOf.Lactating != null && p?.health != null && p.RaceProps.Humanlike
            && p.gender == Gender.Female && p.DevelopmentalStage.Adult();

        /// <summary>
        /// Starts her lactating if she isn't (and keeps it from fading if she is), and puts
        /// <paramref name="nutrition"/> of milk straight into her breasts, up to what they can hold.
        /// Returns the nutrition that didn't fit.
        /// </summary>
        public static float InduceAndFill(Pawn p, float nutrition)
        {
            if (!CanLactate(p))
                return nutrition;
            Hediff h = p.health.hediffSet.GetFirstHediffOfDef(RimWorld.HediffDefOf.Lactating);
            if (h == null)
            {
                h = HediffMaker.MakeHediff(RimWorld.HediffDefOf.Lactating, p);
                h.Severity = 1f;
                p.health.AddHediff(h);
            }
            else
            {
                h.Severity = Mathf.Max(h.Severity, 1f);
            }
            if (nutrition <= 0f || !(h is HediffWithComps hc))
                return nutrition;

            Look();
            foreach (HediffComp comp in hc.comps)
            {
                if (expansionComp != null && expansionComp.IsInstanceOfType(comp) && storedField != null && maxField != null)
                {
                    recache?.Invoke(comp, null);
                    float stored = (float)storedField.GetValue(comp);
                    float room = Mathf.Max(0f, (float)maxField.GetValue(comp) - stored);
                    float added = Mathf.Min(room, nutrition);
                    storedField.SetValue(comp, stored + added);
                    return nutrition - added;
                }
                if (comp is HediffComp_Chargeable charge)
                {
                    float before = charge.Charge;
                    charge.TryCharge(nutrition);
                    return Mathf.Max(0f, nutrition - (charge.Charge - before));
                }
            }
            return nutrition;
        }

        /// <summary>
        /// Reads current milk fullness fraction (0..1) across either Lactation Expansion
        /// (currentNutritionStored / maximumNutritionStored) or vanilla Biotech (HediffComp_Chargeable).
        /// </summary>
        public static bool TryGetFillFraction(Pawn p, out float fillFrac, out float storedNutrition, out float maxNutrition)
        {
            fillFrac = 0f;
            storedNutrition = 0f;
            maxNutrition = 0f;
            if (RimWorld.HediffDefOf.Lactating == null || p?.health?.hediffSet == null)
                return false;

            HediffWithComps hc = p.health.hediffSet.GetFirstHediffOfDef(RimWorld.HediffDefOf.Lactating) as HediffWithComps;
            if (hc?.comps == null)
                return false;

            Look();
            for (int i = 0; i < hc.comps.Count; i++)
            {
                HediffComp comp = hc.comps[i];
                if (expansionComp != null && expansionComp.IsInstanceOfType(comp) && storedField != null && maxField != null)
                {
                    storedNutrition = Mathf.Max(0f, (float)storedField.GetValue(comp));
                    maxNutrition = Mathf.Max(0.001f, (float)maxField.GetValue(comp));
                    fillFrac = Mathf.Clamp01(storedNutrition / maxNutrition);
                    return true;
                }
                if (comp is HediffComp_Chargeable charge)
                {
                    storedNutrition = Mathf.Max(0f, charge.Charge);
                    maxNutrition = Mathf.Max(0.001f, charge.Props?.fullChargeAmount ?? 1f);
                    fillFrac = Mathf.Clamp01(storedNutrition / maxNutrition);
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Drains up to <paramref name="maxToDrain"/> nutrition of stored milk from either
        /// Lactation Expansion or vanilla Biotech. Returns the nutrition actually drained.
        /// </summary>
        public static float TryDrainStoredMilk(Pawn p, float maxToDrain, float minRequired = 0.08f)
        {
            if (maxToDrain <= 0f || RimWorld.HediffDefOf.Lactating == null || p?.health?.hediffSet == null)
                return 0f;

            HediffWithComps hc = p.health.hediffSet.GetFirstHediffOfDef(RimWorld.HediffDefOf.Lactating) as HediffWithComps;
            if (hc?.comps == null)
                return 0f;

            Look();
            for (int i = 0; i < hc.comps.Count; i++)
            {
                HediffComp comp = hc.comps[i];
                if (expansionComp != null && expansionComp.IsInstanceOfType(comp) && storedField != null)
                {
                    float stored = Mathf.Max(0f, (float)storedField.GetValue(comp));
                    if (stored < minRequired)
                        return 0f;
                    float take = Mathf.Min(maxToDrain, stored);
                    storedField.SetValue(comp, stored - take);
                    return take;
                }
                if (comp is HediffComp_Chargeable charge)
                {
                    if (charge.Charge < minRequired)
                        return 0f;
                    float take = Mathf.Min(maxToDrain, charge.Charge);
                    charge.GreedyConsume(take);
                    return take;
                }
            }
            return 0f;
        }

        /// <summary>
        /// How much more milk a body this heavy holds: RimRound's one milk-by-weight rule
        /// (BodyResourceUtility, tuned by the milk settings), shared with vanilla lactation
        /// and RJW milking.
        /// </summary>
        public static float CapacityFactor(Pawn p) => p?.health == null ? 1f : BodyResourceUtility.GetMilkMultiplierByWeight(p);
    }
}
