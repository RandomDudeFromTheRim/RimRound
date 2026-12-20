using RimRound.FeedingTube.Comps;
using RimRound.FeedingTube.Utilities;
using UnityEngine;
using Verse;

namespace RimRound.FeedingTube
{
    /// <summary>
    /// How a machine stores food into, and draws food out of, the liquid food
    /// network it is connected to. The default goes through RimRound's own
    /// FoodNet. RimRoundFeedOther swaps in Food Network v2, which takes over from
    /// FoodNet while it is enabled, so machines written against this keep working
    /// with either.
    /// </summary>
    public interface IFoodNetworkAccess
    {
        /// <summary>Free space on the machine's network, in fullness units (0 when not connected).</summary>
        float FreeCapacity(Building machine);

        /// <summary>Stores nutrition at the given fullness-per-nutrition density. Stores nothing and returns false if it doesn't all fit.</summary>
        bool TryStore(Building machine, float nutrition, float fullnessPerNutrition);

        /// <summary>Draws up to maxNutrition from the machine's network and returns the nutrition actually drawn.</summary>
        float DrawNutrition(Building machine, float maxNutrition);
    }

    /// <summary>
    /// Extended food network access that preserves real distilled fullness-to-nutrition density
    /// and exposes tank telemetry for industrial machinery (e.g. IFP Slurry Pumps &amp; Bioscanners).
    /// </summary>
    public interface IDensityAwareFoodNetworkAccess : IFoodNetworkAccess
    {
        float DrawNutritionWithDensity(Building machine, float maxNutrition, out float fullnessPerNutrition);
        float StoredAmount(Building machine);
        float StorageCapacity(Building machine);
        float CurrentFullnessToNutritionRatio(Building machine);
        bool SharesNetwork(Building a, Building b);
    }

    public interface IVolumeLimitedFoodNetwork
    {
        float DrawLimited(Building machine, float nutrition, float volume, out float ratio);
    }

    public static class FoodNetworkAccess
    {
        public static IFoodNetworkAccess Current = new LegacyFoodNetAccess();

        public static bool UsingV2Network => Current != null && !(Current is LegacyFoodNetAccess);

        public static bool SharesNetwork(Building a, Building b)
        {
            if (a == null || b == null || Current == null)
                return false;
            if (Current is IDensityAwareFoodNetworkAccess dense)
                return dense.SharesNetwork(a, b);
            return false;
        }

        public static float DrawLimited(Building machine, float nutrition, float volume, out float ratio)
        {
            if (Current is IVolumeLimitedFoodNetwork limited)
                return limited.DrawLimited(machine, nutrition, volume, out ratio);

            TryGetTelemetry(machine, out _, out _, out float density);
            return DrawWithDensity(machine, Mathf.Min(nutrition, volume / Mathf.Max(0.0001f, density)), out ratio);
        }

        public static float DrawWithDensity(Building machine, float maxNutrition, out float fullnessPerNutrition)
        {
            fullnessPerNutrition = 1f;
            if (Current == null || machine == null || maxNutrition <= 0f)
                return 0f;

            if (Current is IDensityAwareFoodNetworkAccess dense)
                return dense.DrawNutritionWithDensity(machine, maxNutrition, out fullnessPerNutrition);

            return Current.DrawNutrition(machine, maxNutrition);
        }

        public static bool TryGetTelemetry(Building machine, out float stored, out float capacity, out float ratio)
        {
            stored = 0f;
            capacity = 0f;
            ratio = 1f;
            if (machine == null || Current == null)
                return false;

            if (Current is IDensityAwareFoodNetworkAccess dense)
            {
                stored = dense.StoredAmount(machine);
                capacity = dense.StorageCapacity(machine);
                ratio = dense.CurrentFullnessToNutritionRatio(machine);
                return capacity > 0.0001f;
            }
            return false;
        }
    }

    /// <summary>RimRound's original FoodNet, reached through the machine's FoodNetTrader comp.</summary>
    internal sealed class LegacyFoodNetAccess : IDensityAwareFoodNetworkAccess
    {
        static FoodNet NetOf(Building machine) => machine?.GetComp<FoodNetTrader_ThingComp>()?.FoodNet;

        public float FreeCapacity(Building machine)
        {
            FoodNet net = NetOf(machine);
            return net == null ? 0f : Mathf.Max(0f, net.StorageCapacity - net.Stored);
        }

        public bool TryStore(Building machine, float nutrition, float fullnessPerNutrition)
        {
            FoodNet net = NetOf(machine);
            float fullness = nutrition * fullnessPerNutrition;
            if (net == null || fullness <= 0f || FreeCapacity(machine) < fullness)
                return false;

            net.Fill(fullness, fullnessPerNutrition);
            return true;
        }

        public float DrawNutrition(Building machine, float maxNutrition)
        {
            return DrawNutritionWithDensity(machine, maxNutrition, out _);
        }

        public float DrawNutritionWithDensity(Building machine, float maxNutrition, out float fullnessPerNutrition)
        {
            fullnessPerNutrition = 1f;
            FoodNet net = NetOf(machine);
            if (net == null || net.Stored <= FeedingTubeUtility.MinRQ)
                return 0f;

            fullnessPerNutrition = Mathf.Max(net.FullnessToNutritionRatio, 0.0001f);
            float fullnessToDrain = Mathf.Min(maxNutrition * fullnessPerNutrition, net.Stored);
            float drained = fullnessToDrain - net.Drain(fullnessToDrain);
            return drained / fullnessPerNutrition;
        }

        public float StoredAmount(Building machine)
        {
            FoodNet net = NetOf(machine);
            return net == null ? 0f : Mathf.Max(0f, net.Stored);
        }

        public float StorageCapacity(Building machine)
        {
            FoodNet net = NetOf(machine);
            return net == null ? 0f : Mathf.Max(0f, net.StorageCapacity);
        }

        public float CurrentFullnessToNutritionRatio(Building machine)
        {
            FoodNet net = NetOf(machine);
            return net == null ? 1f : Mathf.Max(net.FullnessToNutritionRatio, 0.01f);
        }

        public bool SharesNetwork(Building a, Building b)
        {
            FoodNet na = NetOf(a);
            return na != null && ReferenceEquals(na, NetOf(b));
        }
    }
}
