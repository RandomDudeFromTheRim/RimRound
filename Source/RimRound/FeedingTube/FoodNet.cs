using RimRound.FeedingTube.Comps;
using RimRound.FeedingTube.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Verse;

namespace RimRound.FeedingTube
{
    public class FoodNet
    {
        static int currentID;
        //Returns a positive number. Production per tick.

        public float Stored 
        {
            get 
            {
                IEnumerable <float> fullstoragesvalues =
                                    (from x
                                    in this.foodNetStorages
                                     where x.Stored > 0
                                     select x.Stored);

                return fullstoragesvalues is null ? 0 : fullstoragesvalues.Sum();
            } 
        }

        public float StorageCapacity
        {
            get 
            {
                return (from x
                        in this.foodNetStorages
                        where x.Capacity > 0
                        select x.Capacity).Sum();
            }
        }

        public FoodNet(IEnumerable<FoodTransmitter_ThingComp> connectors, Map map)
        {
            this.netGrid = new BoolGrid(map);
            this.id = currentID++;
            
            foreach (FoodTransmitter_ThingComp x in connectors) 
            {
                AddNode(x);
            }
        }

        public string NetInfo 
        {
            get 
            {
                return "RR_FT_NetInfo".Translate(Stored.ToString("F1"), StorageCapacity.ToString("F1"));
            }
        }


        public void AddNode(FoodTransmitter_ThingComp x) 
        {
            x.FoodNet = this;

            foodTransmitters.Add(x);

            if (x is FoodNetStorage_ThingComp a)
                foodNetStorages.Add(a);

            if (x is FoodNetTrader_ThingComp b)
                foodNetTrader.Add(b);

            foreach (IntVec3 y in x.parent.OccupiedRect().Cells)
            {
                netGrid.Set(y, true);
            }
        }

        public void Tick() 
        {
            foreach (var x in foodNetTrader)
            {
                if (!x.CanBeOn)
                    x.IsOn = false;
            }
        }


        /// <returns>A positive number representing the amount that wasn't successfully drained.</returns>
        public float Drain(float amountToDrain) 
        {
            if (amountToDrain <= FeedingTubeUtility.MinRQ)
                return amountToDrain;

            List<FoodNetStorage_ThingComp> fullStores = new List<FoodNetStorage_ThingComp>();

            while (amountToDrain > FeedingTubeUtility.MinRQ)
            {
                fullStores.Clear();
                for (int i = 0; i < this.foodNetStorages.Count; i++)
                {
                    if (this.foodNetStorages[i].Stored > FeedingTubeUtility.MinRQ)
                        fullStores.Add(this.foodNetStorages[i]);
                }

                if (fullStores.Count == 0)
                    break;

                float averageDraw = amountToDrain / fullStores.Count;
                float drainedThisPass = 0f;

                for (int i = 0; i < fullStores.Count; i++)
                {
                    float drained = fullStores[i].Subtract(averageDraw);
                    amountToDrain -= drained;
                    drainedThisPass += drained;
                }

                if (drainedThisPass <= FeedingTubeUtility.MinRQ)
                    break;
            }

            return amountToDrain > 0f ? amountToDrain : 0f;
        }

        //returns 
        /// <returns>A positive number representing the amount that was not filled into anything.</returns>
        public float Fill(float amountToFill, float ftnRatio)
        {
            if (amountToFill <= FeedingTubeUtility.MinRQ)
                return amountToFill;

            List<FoodNetStorage_ThingComp> emptyStores = new List<FoodNetStorage_ThingComp>();

            while (amountToFill > FeedingTubeUtility.MinRQ)
            {
                emptyStores.Clear();
                float totalRemaining = 0f;
                for (int i = 0; i < this.foodNetStorages.Count; i++)
                {
                    var store = this.foodNetStorages[i];
                    if (store.Remaining > FeedingTubeUtility.MinRQ)
                    {
                        emptyStores.Add(store);
                        totalRemaining += store.Remaining;
                    }
                }

                if (emptyStores.Count == 0 || totalRemaining <= FeedingTubeUtility.MinRQ)
                    break;

                float averageFill = amountToFill / emptyStores.Count;
                float filledThisPass = 0f;

                for (int i = 0; i < emptyStores.Count; i++)
                {
                    float added = emptyStores[i].Add(averageFill, ftnRatio);
                    amountToFill -= added;
                    filledThisPass += added;
                }

                if (filledThisPass <= FeedingTubeUtility.MinRQ)
                    break;
            }

            return amountToFill > 0f ? amountToFill : 0f;
        }


        public void DestroyNet() 
        {
            foreach (FoodTransmitter_ThingComp comp in this.foodTransmitters) 
            {
                comp.FoodNet = null;
            }
        }

        public int id;

        public List<FoodNetStorage_ThingComp> foodNetStorages = new List<FoodNetStorage_ThingComp>();
        public List<FoodNetTrader_ThingComp> foodNetTrader = new List<FoodNetTrader_ThingComp>();
        public List<FoodTransmitter_ThingComp> foodTransmitters = new List<FoodTransmitter_ThingComp>();

        public BoolGrid netGrid;

        public float FullnessToNutritionRatio 
        {
            get 
            {
                IEnumerable<FoodNetStorage_ThingComp> fullstorages =
                    (from attachedStorages
                    in this.foodNetStorages
                    where attachedStorages.Stored > 0
                    select attachedStorages);

                float totalVolume = 0;
                float totalDensityVolumeProduct = 0;

                foreach (var storage in fullstorages)
                {
                    totalVolume += storage.Stored;
                    totalDensityVolumeProduct += storage.Stored * storage.FullnessToNutritionRatio;
                }

                if (totalVolume == 0)
                    return 0;
                else
                    return totalDensityVolumeProduct / totalVolume;
            }
        }

        public float NutritionToFullnessRatio
        {
            get 
            {
                if (FullnessToNutritionRatio == 0)
                    return 0;
                else
                    return 1 / FullnessToNutritionRatio;
            }
        }
    }
}