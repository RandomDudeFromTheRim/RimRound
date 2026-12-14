using RimRound.FeedingTube;
using UnityEngine;
using Verse;

namespace RimRound.FeedOther
{
    /// <summary>
    /// Food Network v2 behind RimRound's IDensityAwareFoodNetworkAccess, so RimRound
    /// machines (Food Converter, IFP Slurry Pumps, etc.) preserve real distilled density
    /// and report live tank telemetry whether Food Network v2 is on or off.
    /// </summary>
    internal sealed class FoodNetworkV2Access : IDensityAwareFoodNetworkAccess, IVolumeLimitedFoodNetwork
    {
        private readonly IFoodNetworkAccess fallback;

        public FoodNetworkV2Access(IFoodNetworkAccess fallback)
        {
            this.fallback = fallback;
        }

        private static FoodNetworkV2 NetworkOf(Building machine)
        {
            if (machine == null || machine.Map == null)
                return null;
            FoodNetworkV2MapComponent manager = FoodNetworkV2MapComponent.For(machine.Map);
            return manager == null ? null : manager.NetworkFor(machine);
        }

        public float FreeCapacity(Building machine)
        {
            if (!FeedOtherMod.Settings.foodNetworkV2Enabled)
            {
                return fallback.FreeCapacity(machine);
            }

            FoodNetworkV2 network = NetworkOf(machine);
            return network != null && network.HasStorage ? network.RemainingCapacity : 0f;
        }

        public bool TryStore(Building machine, float nutrition, float fullnessPerNutrition)
        {
            if (!FeedOtherMod.Settings.foodNetworkV2Enabled)
            {
                return fallback.TryStore(machine, nutrition, fullnessPerNutrition);
            }

            FoodNetworkV2 network = NetworkOf(machine);
            return network != null && network.TryStore(new FoodBatchV2(
                nutrition,
                nutrition * fullnessPerNutrition,
                null,
                Find.TickManager == null ? 0 : Find.TickManager.TicksGame));
        }

        public float DrawNutrition(Building machine, float maxNutrition)
        {
            return DrawNutritionWithDensity(machine, maxNutrition, out _);
        }

        public float DrawNutritionWithDensity(Building machine, float maxNutrition, out float fullnessPerNutrition)
        {
            return DrawLimited(machine, maxNutrition, float.MaxValue, out fullnessPerNutrition);
        }

        public float DrawLimited(Building machine, float maxNutrition, float volume, out float fullnessPerNutrition)
        {
            fullnessPerNutrition = 1f;
            if (!FeedOtherMod.Settings.foodNetworkV2Enabled)
            {
                if (fallback is IDensityAwareFoodNetworkAccess denseFallback)
                {
                    float density = Mathf.Max(0.0001f, denseFallback.CurrentFullnessToNutritionRatio(machine));
                    return denseFallback.DrawNutritionWithDensity(machine, Mathf.Min(maxNutrition, volume / density), out fullnessPerNutrition);
                }
                return fallback.DrawNutrition(machine, maxNutrition);
            }

            FoodNetworkV2 network = NetworkOf(machine);
            FoodBatchV2 batch;
            if (network == null ||
                !network.TryDraw(maxNutrition, volume, false, out batch))
            {
                return 0f;
            }
            fullnessPerNutrition = Mathf.Max(batch.FullnessToNutritionRatio, 0.01f);
            return batch.nutrition;
        }

        public float StoredAmount(Building machine)
        {
            if (!FeedOtherMod.Settings.foodNetworkV2Enabled)
            {
                return fallback is IDensityAwareFoodNetworkAccess d ? d.StoredAmount(machine) : 0f;
            }
            FoodNetworkV2 network = NetworkOf(machine);
            return network != null && network.HasStorage ? Mathf.Max(0f, network.StoredFullness) : 0f;
        }

        public float StorageCapacity(Building machine)
        {
            if (!FeedOtherMod.Settings.foodNetworkV2Enabled)
            {
                return fallback is IDensityAwareFoodNetworkAccess d ? d.StorageCapacity(machine) : 0f;
            }
            FoodNetworkV2 network = NetworkOf(machine);
            return network != null && network.HasStorage ? Mathf.Max(0f, network.Capacity) : 0f;
        }

        public float CurrentFullnessToNutritionRatio(Building machine)
        {
            if (!FeedOtherMod.Settings.foodNetworkV2Enabled)
            {
                return fallback is IDensityAwareFoodNetworkAccess d ? d.CurrentFullnessToNutritionRatio(machine) : 1f;
            }
            FoodNetworkV2 network = NetworkOf(machine);
            if (network == null || network.StoredNutrition <= FoodNetworkV2Constants.Epsilon)
                return 1f;
            return Mathf.Max(network.AverageFullnessToNutritionRatio, 0.01f);
        }

        public bool SharesNetwork(Building a, Building b)
        {
            if (!FeedOtherMod.Settings.foodNetworkV2Enabled)
            {
                return fallback is IDensityAwareFoodNetworkAccess d && d.SharesNetwork(a, b);
            }
            FoodNetworkV2 na = NetworkOf(a);
            return na != null && ReferenceEquals(na, NetworkOf(b));
        }
    }
}
