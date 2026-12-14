using RimRound.Comps;
using RimWorld;
using System.Text;
using Verse;

namespace RimRound.AI
{
    internal class StatPart_InjuryHealingFactor : StatPart
    {
        internal static float GetDigestiveHealingBonus(FullnessAndDietStats_ThingComp comp, int extraLevel = 0)
        {
            int level = comp.GetPerkLevel("RR_DigestiveHealing_Title") + extraLevel;
            if (level <= 0 || !comp.IsActivelyDigesting)
                return 0f;

            float bonus = level * 0.25f;
            if (comp.SoftLimit > 0.001f && comp.CurrentFullness >= comp.SoftLimit)
                bonus *= 1.5f;

            return bonus;
        }

        public override string ExplanationPart(StatRequest req)
        {
            if (req.Thing is Pawn pawn && pawn.RaceProps.Humanlike)
            {
                FullnessAndDietStats_ThingComp comp = pawn.TryGetComp<FullnessAndDietStats_ThingComp>();
                if (comp is null)
                    return "";

                StringBuilder sb = new StringBuilder();

                int rotundRegeneration = comp.GetPerkLevel("RR_RotundRegeneration_Title");
                if (rotundRegeneration > 0 && Utilities.BodyTypeUtility.PawnIsOverWeightThreshold(pawn, Defs.BodyTypeDefOf.F_080_Gigantic))
                    sb.AppendLine("RR_RotundRegeneration_Title".Translate() + $": +{rotundRegeneration * 50f:f1}%");

                float digestiveHealing = GetDigestiveHealingBonus(comp);
                if (digestiveHealing > 0.0005f)
                    sb.AppendLine("RR_DigestiveHealing_Title".Translate() + $": +{digestiveHealing * 100f:f1}%");

                return sb.ToString().TrimEnd();
            }
            return "";
        }

        public override void TransformValue(StatRequest req, ref float val)
        {
            if (req.Thing is Pawn pawn && pawn.RaceProps.Humanlike)
            {
                FullnessAndDietStats_ThingComp comp = pawn.TryGetComp<FullnessAndDietStats_ThingComp>();
                if (comp is null)
                    return;

                int rotundRegeneration = comp.GetPerkLevel("RR_RotundRegeneration_Title");
                if (rotundRegeneration > 0 && Utilities.BodyTypeUtility.PawnIsOverWeightThreshold(pawn, Defs.BodyTypeDefOf.F_080_Gigantic))
                    val += rotundRegeneration * 0.5f;

                float digestiveHealing = GetDigestiveHealingBonus(comp);
                if (digestiveHealing > 0f)
                    val += digestiveHealing;
            }
        }
    }
}
