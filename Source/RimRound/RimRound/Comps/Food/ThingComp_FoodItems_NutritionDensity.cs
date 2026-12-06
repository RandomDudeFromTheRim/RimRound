using UnityEngine;
using Verse;

namespace RimRound.Comps
{
    public class ThingComp_FoodItems_NutritionDensity : ThingComp
    {
        private float? fullnessToNutritionRatioOverride;

        public CompProperties_FoodItems_NutritionDensity Props => this.props as CompProperties_FoodItems_NutritionDensity;

        public float FullnessToNutritionRatio
        {
            get => fullnessToNutritionRatioOverride ?? Props?.fullnessToNutritionRatio ?? 1f;
            set => fullnessToNutritionRatioOverride = value > 0.0001f ? value : Props?.fullnessToNutritionRatio ?? 1f;
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            float ratio = fullnessToNutritionRatioOverride ?? -1f;
            Scribe_Values.Look(ref ratio, "fullnessToNutritionRatioOverride", -1f);
            fullnessToNutritionRatioOverride = ratio > 0f ? (float?)ratio : null;
        }

        public override bool AllowStackWith(Thing other)
        {
            var otherComp = other?.TryGetComp<ThingComp_FoodItems_NutritionDensity>();
            if (otherComp == null)
                return false;
            return Mathf.Abs(FullnessToNutritionRatio - otherComp.FullnessToNutritionRatio) <= 0.001f;
        }

        public override void PostSplitOff(Thing piece)
        {
            base.PostSplitOff(piece);
            if (fullnessToNutritionRatioOverride.HasValue && piece != null)
            {
                var otherComp = piece.TryGetComp<ThingComp_FoodItems_NutritionDensity>();
                if (otherComp != null)
                    otherComp.FullnessToNutritionRatio = fullnessToNutritionRatioOverride.Value;
            }
        }

        public override void PreAbsorbStack(Thing otherStack, int count)
        {
            base.PreAbsorbStack(otherStack, count);
            if (otherStack == null || count <= 0)
                return;

            var otherComp = otherStack.TryGetComp<ThingComp_FoodItems_NutritionDensity>();
            if (otherComp == null)
                return;

            int myCount = parent?.stackCount ?? 0;
            if (myCount + count > 0)
            {
                float avg = (FullnessToNutritionRatio * myCount + otherComp.FullnessToNutritionRatio * count) / (myCount + count);
                FullnessToNutritionRatio = avg;
            }
        }

        public override string CompInspectStringExtra()
        {
            float ratio = Mathf.Max(0.0001f, FullnessToNutritionRatio);
            return $"{"Nutrition_Density".Translate()}: {1f / ratio:F2}";
        }
    }
}
