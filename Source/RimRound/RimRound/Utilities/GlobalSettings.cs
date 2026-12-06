using RimRound.Comps;
using RimRound.Hediffs;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Verse;

namespace RimRound.Utilities
{
    //All fields in this class are saved in WorldComp_SaveValues.cs. Do not add reference type fields without adding exceptions to saving code
    public static class GlobalSettings
    {
        #region Sound Settings
        public static NumericFieldData<float> soundMalesGlobalMult = new NumericFieldData<float>(50, 0, 100);
        public static NumericFieldData<float> soundFemalesGlobalMult = new NumericFieldData<float>(50, 0, 100);

        public static NumericFieldData<float> soundFeedingMachine = new NumericFieldData<float>(50, 0, 100);
        public static NumericFieldData<float> soundFeedingMachineSwallow = new NumericFieldData<float>(50, 0, 100);

        public static NumericFieldData<float> soundRegularBreath = new NumericFieldData<float>(50, 0, 100);
        public static NumericFieldData<float> soundPleasureBreath = new NumericFieldData<float>(50, 0, 100);

        public static NumericFieldData<float> soundFootsteps = new NumericFieldData<float>(50, 0, 100);

        public static NumericFieldData<float> soundStomachGurgles = new NumericFieldData<float>(50, 0, 100);
        public static NumericFieldData<float> soundStomachStretch = new NumericFieldData<float>(50, 0, 100);
        public static NumericFieldData<float> soundStomachEmpty = new NumericFieldData<float>(50, 0, 100);
        public static NumericFieldData<float> soundStomachSlosh = new NumericFieldData<float>(50, 0, 100);

        public static NumericFieldData<float> soundRapidWeightGain = new NumericFieldData<float>(50, 0, 100);

        public static NumericFieldData<float> soundZenithOrb = new NumericFieldData<float>(50, 0, 100);
        public static NumericFieldData<float> soundBurp = new NumericFieldData<float>(50, 0, 100);
        
        public static NumericFieldData<float> soundBurpDelaySeconds = new NumericFieldData<float>(20, 1, float.MaxValue);

        #endregion

        #region Hediff Settings

        public static NumericFieldData<float> weightHediffManipulationPenaltyMult = new NumericFieldData<float>(1, 0, 100);
        public static NumericFieldData<float> weightHediffMovementPenaltyMult = new NumericFieldData<float>(1, 0, 100);
        public static NumericFieldData<float> weightHediffHungerRateMult = new NumericFieldData<float>(1, 0, 100);

        public static NumericFieldData<float> weightHediffRestRateMult = new NumericFieldData<float>(1, 0, 100);

        public static NumericFieldData<float> fullnessHediffPainMult = new NumericFieldData<float>(1, 0, 100);
        public static NumericFieldData<float> fullnessHediffMovementPenaltyMult = new NumericFieldData<float>(1, 0, 100);
        public static NumericFieldData<float> fullnessHediffEatingPenaltyMult = new NumericFieldData<float>(1, 0, 100);



        #endregion

        #region UI Display Settings

        public static bool showSpecialDebugSettings = false;
        public static bool showPawnDietManagementGizmo = true;
        /// <summary>The gorge constrictor wears a monitor with a neon emoticon face in its flesh.</summary>
        public static bool constrictorScreenFace = true;
        public static bool showSleepPostureManagementGizmo = true;
        public static bool showBlanketManagementGizmo = true;
        public static bool showExemptionGizmo = true;
        public static bool showBlobIntobedGizmo = true;
        public static bool largeDietGizmo = false;
        public static bool showDescriptionTab = true;
        public static bool showPerkTab = true;

        #endregion

        #region Exemption Settings

        public static bool bodyChangeMale = false;
        public static bool bodyChangeFemale = true;
        public static bool bodyChangeHostileNPC = false;
        public static bool bodyChangeFriendlyNPC = true;
        public static bool bodyChangePrisoners = true;
        public static bool bodyChangeSlaves = true;


        #endregion

        #region General Settings 

        public static bool showBodyTatoosForCustomSprites = false;
        public static bool burstingEnabled = false;
        public static bool preferDefaultOutfitOverNaked = true;
        public static bool alternateNorthHeadPositionForRRBodytypes = false;
        public static bool moodletsForWeightOpinions = true;
        public static bool varyMinWeightForBodyTypeByBodySize = true;
        public static bool useOldLardySprite = false;
        public static bool useAltMaleSprites = false;
        public static bool useLegacyMaleSprites = false;
        public static bool useZoomPortraitStyle = false;
        public static bool onlyUseStandardBodyType = false;
        public static bool hidePacksForCustomBodies = true;
        public static bool usePoundsWherePossible = false;
        public static bool showAllPerks = false;

        #endregion

        #region Value Settings

        public static NumericFieldData<int> minimumAgeForCustomBody = new NumericFieldData<int>(20, 0, int.MaxValue);
        public static NumericFieldData<int> maximumAgeForCustomBody = new NumericFieldData<int>(50, 0, int.MaxValue);
        public static NumericFieldData<float> minForCapableMovement = new NumericFieldData<float>(0.01f, 0, 1);
        public static NumericFieldData<int> weightToAdjustWiggleAngle = new NumericFieldData<int>(130, 0, int.MaxValue);
        public static NumericFieldData<int> weightToBeBed = new NumericFieldData<int>(700, 0, int.MaxValue);
        public static NumericFieldData<int> ticksPerHungerCheck = new NumericFieldData<int>(150, 30, 1000);
        public static NumericFieldData<float> hardLimitMuliplier = new NumericFieldData<float>(1, 0.5f, 10);
        public static NumericFieldData<float> softLimitMuliplier = new NumericFieldData<float>(1, 0.5f, 10);
        public static NumericFieldData<int> stomachElasticityMultiplier = new NumericFieldData<int>(1, 0, 10);
        public static NumericFieldData<float> fullnessMultiplier = new NumericFieldData<float>(1, 0, 10);
        public static NumericFieldData<float> weightLossMultiplier = new NumericFieldData<float>(1, 0, 1000);
        public static NumericFieldData<float> weightLossMultiplierMale = new NumericFieldData<float>(1, 0, 1000);
        public static NumericFieldData<float> weightLossMultiplierFemale = new NumericFieldData<float>(1, 0, 1000);
        public static NumericFieldData<float> weightGainMultiplier = new NumericFieldData<float>(1, 0, 1000);
        public static NumericFieldData<float> weightGainMultiplierMale = new NumericFieldData<float>(1, 0, 1000);
        public static NumericFieldData<float> weightGainMultiplierFemale = new NumericFieldData<float>(1, 0, 1000);
        public static NumericFieldData<float> digestionRateMultiplier = new NumericFieldData<float>(1, 0, 100);
        public static NumericFieldData<int> maxWeight = new NumericFieldData<int>(999999999, Hediff_Weight.ModExtension.baseWeight, int.MaxValue - 1);
        public static NumericFieldData<int> minWeight = new NumericFieldData<int>((int)Hediff_Weight.ModExtension.baseWeight, Hediff_Weight.ModExtension.baseWeight, int.MaxValue - 1);
        public static NumericFieldData<int> ticksBetweenWeightGainRequestProcess = new NumericFieldData<int>(15, 5, 600);
        public static NumericFieldData<float> meatMultiplierForWeight = new NumericFieldData<float>(1, 0, 10);
        public static NumericFieldData<int> maxVisualSizeGelLevel = new NumericFieldData<int>(20, 1, 20);
        public static NumericFieldData<int> nutritionPerPerkLevel = new NumericFieldData<int>(15, 5, 30);
        public static NumericFieldData<int> levelsGainedPerLevel = new NumericFieldData<int>(1, 1, 10);
        public static NumericFieldData<float> minWeightChangeForNumberText = new NumericFieldData<float>(0.5f, 0.01f, float.MaxValue);
        public static NumericFieldData<float> milkMultiplierForWeight = new NumericFieldData<float>(1, 0, 10);
        public static NumericFieldData<float> maxMilkMultiplier = new NumericFieldData<float>(60, 0, 100);


        #endregion

        private static readonly Dictionary<string, bool> defaultBools = new Dictionary<string, bool>();
        private static readonly Dictionary<string, float> defaultFloats = new Dictionary<string, float>();
        private static readonly Dictionary<string, int> defaultInts = new Dictionary<string, int>();

        static GlobalSettings()
        {
            foreach (System.Reflection.FieldInfo f in typeof(GlobalSettings).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
            {
                if (f.FieldType == typeof(bool))
                    defaultBools[f.Name] = (bool)f.GetValue(null);
                else if (f.FieldType == typeof(NumericFieldData<float>))
                    defaultFloats[f.Name] = ((NumericFieldData<float>)f.GetValue(null)).threshold;
                else if (f.FieldType == typeof(NumericFieldData<int>))
                    defaultInts[f.Name] = ((NumericFieldData<int>)f.GetValue(null)).threshold;
            }
        }

        public static bool GetDefaultBool(string fieldName) =>
            defaultBools.TryGetValue(fieldName, out bool val) ? val : false;

        public static T GetDefaultNumeric<T>(string fieldName)
        {
            if (typeof(T) == typeof(float) && defaultFloats.TryGetValue(fieldName, out float fVal))
                return (T)(object)fVal;
            if (typeof(T) == typeof(int) && defaultInts.TryGetValue(fieldName, out int iVal))
                return (T)(object)iVal;
            return default;
        }

        public static void ResetToDefaults()
        {
            foreach (System.Reflection.FieldInfo f in typeof(GlobalSettings).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
            {
                if (f.FieldType == typeof(bool) && defaultBools.TryGetValue(f.Name, out bool bVal))
                    f.SetValue(null, bVal);
                else if (f.FieldType == typeof(NumericFieldData<float>) && defaultFloats.TryGetValue(f.Name, out float fVal))
                {
                    var data = (NumericFieldData<float>)f.GetValue(null);
                    data.threshold = fVal;
                    data.stringBuffer = null;
                    f.SetValue(null, data);
                }
                else if (f.FieldType == typeof(NumericFieldData<int>) && defaultInts.TryGetValue(f.Name, out int iVal))
                {
                    var data = (NumericFieldData<int>)f.GetValue(null);
                    data.threshold = iVal;
                    data.stringBuffer = null;
                    f.SetValue(null, data);
                }
            }
        }

        public static void ResetField(string fieldName)
        {
            System.Reflection.FieldInfo f = typeof(GlobalSettings).GetField(fieldName, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            if (f == null)
                return;

            if (f.FieldType == typeof(bool) && defaultBools.TryGetValue(f.Name, out bool bVal))
                f.SetValue(null, bVal);
            else if (f.FieldType == typeof(NumericFieldData<float>) && defaultFloats.TryGetValue(f.Name, out float fVal))
            {
                var data = (NumericFieldData<float>)f.GetValue(null);
                data.threshold = fVal;
                data.stringBuffer = null;
                f.SetValue(null, data);
            }
            else if (f.FieldType == typeof(NumericFieldData<int>) && defaultInts.TryGetValue(f.Name, out int iVal))
            {
                var data = (NumericFieldData<int>)f.GetValue(null);
                data.threshold = iVal;
                data.stringBuffer = null;
                f.SetValue(null, data);
            }
        }
    }

    public struct NumericFieldData<T> 
    {
        public NumericFieldData(T initialValue, float min, float max) 
        {
            threshold = initialValue;
            this.min = min;
            this.max = max;
            stringBuffer = null;
        }

        public T threshold;
        public readonly float max;
        public readonly float min;
        public string stringBuffer;
    }

    public struct NutritionTable
    {
        public float Undefined;
        public float NeverForNutrition;
        public float DesperateOnly;
        public float DesperateOnlyForHumanlikes;
        public float RawBad;
        public float RawTasty;
        public float MealAwful;
        public float MealSimple;
        public float MealFine;
        public float MealLavish;
    }
}
