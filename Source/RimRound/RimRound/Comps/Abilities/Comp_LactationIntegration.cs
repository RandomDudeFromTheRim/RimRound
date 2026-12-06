using HarmonyLib;
using RimRound.Hediffs;
using RimRound.Utilities;
using RimWorld;
using System;
using Verse.AI;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using Verse;

namespace RimRound.Comps
{
    public static class Comp_LactationIntegration
    {
        public static void PatchAll(HarmonyLib.Harmony harmony)
        {
            // #1 (milk by weight) is a stat part on SEX_LactationCapacity and SEX_LactationPerDay:
            // StatPart_LactationByWeight, patched in by RimRound_LactationByWeight.xml

            // #2: Weight opinion affects milking mood
            ModCompatibilityUtility.TryPatch(
                harmony,
                new ModPatchInfo("Lactation Expansion", "EuterpeMilkyTitfuck.JobDriver_MilkPrisoner", "MakeNewToils", MethodType.Normal),
                new PatchCollection
                {
                    postfix = typeof(Comp_LactationIntegration).GetMethod("Postfix_MilkPrisonerToils", BindingFlags.Static | BindingFlags.NonPublic)
                });

            ModCompatibilityUtility.TryPatch(
                harmony,
                new ModPatchInfo("Lactation Expansion", "EuterpeMilkyTitfuck.JobDriver_GetMilkedPrisoner", "MakeNewToils", MethodType.Normal),
                new PatchCollection
                {
                    postfix = typeof(Comp_LactationIntegration).GetMethod("Postfix_GetMilkedToils", BindingFlags.Static | BindingFlags.NonPublic)
                });

            // #3: Gluttonium-spiked milk
            ModCompatibilityUtility.TryPatch(
                harmony,
                new ModPatchInfo("Lactation Expansion", "EuterpeMilkyTitfuck.JobDriver_MilkSelf", "MakeNewToils", MethodType.Normal),
                new PatchCollection
                {
                    postfix = typeof(Comp_LactationIntegration).GetMethod("Postfix_MilkSelfToils", BindingFlags.Static | BindingFlags.NonPublic)
                });

            // #5: Fullness affects lactation rate
            ModCompatibilityUtility.TryPatch(
                harmony,
                new ModPatchInfo("Lactation Expansion", "EuterpeMilkyTitfuck.HediffComp_LactationDecay", "SeverityChangePerDay", MethodType.Normal),
                new PatchCollection
                {
                    postfix = typeof(Comp_LactationIntegration).GetMethod("Postfix_LactationRate", BindingFlags.Static | BindingFlags.NonPublic)
                });
        }

        // #2: Weight opinion affects milking mood + WeirdMilk (warden milking prisoner)
        static IEnumerable<Toil> Postfix_MilkPrisonerToils(IEnumerable<Toil> __result, Pawn ___pawn, JobDriver __instance)
        {
            foreach (var toil in __result)
                yield return toil;

            yield return new Toil
            {
                initAction = () =>
                {
                    Pawn prisoner = __instance?.job?.GetTarget(TargetIndex.A).Thing as Pawn;
                    if (prisoner != null)
                    {
                        GrantMilkingThoughts(___pawn, prisoner);
                        TryReplaceMilk(___pawn, prisoner);
                    }
                },
                defaultCompleteMode = ToilCompleteMode.Instant
            };
        }

        // #2b: Weight opinion affects milking mood + WeirdMilk
        static IEnumerable<Toil> Postfix_GetMilkedToils(IEnumerable<Toil> __result, Pawn ___pawn, JobDriver __instance)
        {
            foreach (var toil in __result)
                yield return toil;

            yield return new Toil
            {
                initAction = () =>
                {
                    Pawn prisoner = __instance?.job?.GetTarget(TargetIndex.A).Thing as Pawn;
                    if (prisoner != null)
                    {
                        GrantMilkingThoughts(___pawn, prisoner);
                        TryReplaceMilk(___pawn, prisoner);
                    }
                },
                defaultCompleteMode = ToilCompleteMode.Instant
            };
        }

        static void GrantMilkingThoughts(Pawn warden, Pawn prisoner)
        {
            if (prisoner != null && prisoner != warden)
            {
                var prisonerAtt = prisoner.TryGetComp<ThingComp_PawnAttitude>();
                var prisonerMemories = prisoner.needs?.mood?.thoughts?.memories;
                if (prisonerAtt != null && prisonerMemories != null)
                {
                    if (prisonerAtt.weightOpinion <= WeightOpinion.Dislike)
                        prisonerMemories.TryGainMemory(RimRound.Defs.ThoughtDefOf.RR_MilkedHate);
                    else if (prisonerAtt.weightOpinion >= WeightOpinion.Love)
                        prisonerMemories.TryGainMemory(RimRound.Defs.ThoughtDefOf.RR_MilkedLove);
                }
            }

            if (warden != null)
            {
                var wardenAtt = warden.TryGetComp<ThingComp_PawnAttitude>();
                var wardenMemories = warden.needs?.mood?.thoughts?.memories;
                if (wardenAtt != null && wardenMemories != null && wardenAtt.weightOpinion >= WeightOpinion.Fanatical)
                    wardenMemories.TryGainMemory(RimRound.Defs.ThoughtDefOf.RR_MilkedOthersFanatical);
            }
        }

        // #3: WeirdMilk spawn for gluttonium/meld-exposed pawns (self-milking)
        static IEnumerable<Toil> Postfix_MilkSelfToils(IEnumerable<Toil> __result, Pawn ___pawn)
        {
            foreach (var toil in __result)
                yield return toil;

            yield return new Toil
            {
                initAction = () => TryReplaceMilk(___pawn, ___pawn),
                defaultCompleteMode = ToilCompleteMode.Instant
            };
        }

        static bool HasContaminationCondition(Pawn pawn)
        {
            if (pawn?.health?.hediffSet is null)
                return false;

            bool hasGlut = pawn.health.hediffSet.GetFirstHediffOfDef(Defs.HediffDefOf.RR_GluttoniumExposure)?.Severity > 0.01f;
            bool hasMeld = pawn.health.hediffSet.GetFirstHediffOfDef(Defs.HediffDefOf.RR_MeldOvergrowth) != null;
            return hasGlut || hasMeld;
        }

        static void TryReplaceMilk(Pawn recipient, Pawn source)
        {
            if (recipient?.inventory?.innerContainer is null || source?.health?.hediffSet is null)
                return;

            if (!HasContaminationCondition(source))
                return;

            Thing milk = recipient.inventory.innerContainer.FirstOrDefault(t => t.def.defName == "SEX_BreastMilk");
            if (milk is null)
                return;

            int count = milk.stackCount;
            milk.Destroy();

            Thing weirdMilk = ThingMaker.MakeThing(Defs.ThingDefOf.RR_WeirdMilk);
            weirdMilk.stackCount = count;
            recipient.inventory.innerContainer.TryAdd(weirdMilk);
        }

        // #5: Fullness multiplier on lactation rate
        static void Postfix_LactationRate(ref float __result, HediffComp __instance)
        {
            Pawn pawn = __instance?.Pawn;
            if (pawn is null)
                return;

            var fnd = pawn.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (fnd is null || fnd.Disabled)
                return;

            float fullnessRatio = fnd.CurrentFullness / Math.Max(fnd.SoftLimit, 0.1f);
            float mult = 1f + (fullnessRatio * 0.5f);
            __result *= mult;
        }
    }
}
