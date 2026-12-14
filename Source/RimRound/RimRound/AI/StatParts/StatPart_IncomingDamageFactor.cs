using RimRound.Comps;
using RimWorld;
using System.Text;
using UnityEngine;
using Verse;

namespace RimRound.AI
{
    public class StatPart_IncomingDamageFactor : StatPart
    {
        internal static float GetWellFedReduction(FullnessAndDietStats_ThingComp comp, int extraLevel = 0)
        {
            int level = comp.GetPerkLevel("RR_WellFedProtection_Title") + extraLevel;
            if (level <= 0)
                return 0f;

            float softLimit = comp.SoftLimit;
            if (softLimit <= 0.001f)
                return 0f;

            float ratio = comp.CurrentFullness / softLimit;
            if (ratio < 0.50f)
                return 0f;

            // Scales smoothly from 50% SoftLimit up to full bonus at 100% SoftLimit, and up to 1.25x when overstuffed.
            float scale = ratio <= 1.0f
                ? Mathf.InverseLerp(0.50f, 1.0f, ratio)
                : 1.0f + 0.25f * Mathf.Clamp01((ratio - 1.0f) / 0.30f);

            return level * 0.06f * scale;
        }

        public override string ExplanationPart(StatRequest req)
        {
            if (req.Thing is Pawn pawn && pawn.RaceProps.Humanlike)
            {
                FullnessAndDietStats_ThingComp comp = pawn.TryGetComp<FullnessAndDietStats_ThingComp>();
                if (comp is null)
                    return "";

                StringBuilder sb = new StringBuilder();
                int heavyRevian = comp.GetPerkLevel("RR_HeavyRevian_Title");
                if (heavyRevian > 0)
                    sb.AppendLine("RR_HeavyRevian_Title".Translate() + $": -{heavyRevian * 20f:f1}%");

                float wellFed = GetWellFedReduction(comp);
                if (wellFed > 0.0005f)
                    sb.AppendLine("RR_WellFedProtection_Title".Translate() + $": -{wellFed * 100f:f1}%");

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

                int heavyRevian = comp.GetPerkLevel("RR_HeavyRevian_Title");
                float wellFed = GetWellFedReduction(comp);
                float totalReduction = heavyRevian * 0.2f + wellFed;
                if (totalReduction > 0f && val > 0.15f)
                    val = Mathf.Max(0.15f, val - totalReduction);
            }
        }
    }
}
