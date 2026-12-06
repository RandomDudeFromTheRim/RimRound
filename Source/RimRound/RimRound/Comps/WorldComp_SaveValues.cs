using AlienRace;
using RimRound.Utilities;
using RimWorld;
using RimWorld.Planet;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Verse;

namespace RimRound.Comps
{
    public class WorldComp_SaveValues : WorldComponent
    {
        public WorldComp_SaveValues(World world) : base(world) 
        {

        }

        public override void ExposeData()
        {
            base.ExposeData();
            SaveAllSettings();
            SaveAlienRaceOverrides();
            SaveCaravanPatchUtility();

        }

        public override void FinalizeInit(bool fromLoad)
        {
            base.FinalizeInit(fromLoad);

            if (ModCompatibilityUtility.CheckModInstalled("Vanilla Expanded Framework"))
            {
                Log.Message("[RimRound] Disabling texure caching...");

                FieldInfo disableCachingField = ModCompatibilityUtility.GetFieldInfo("Vanilla Expanded Framework", "VFEGlobalSettings", "disableCaching");
                FieldInfo vfeGlobalSettingsFI = ModCompatibilityUtility.GetFieldInfo("Vanilla Expanded Framework", "VFEGlobal", "settings");

                if (disableCachingField != null && vfeGlobalSettingsFI != null)
                {
                    disableCachingField.SetValue(vfeGlobalSettingsFI.GetValue(null), true);
                }
                else
                {
                    Log.Error("[RimRound] Vanilla Expanded Framework was installed but RimRound failed to change settings!");
                }
            }
            else
            {
                Log.Warning("[RimRound] Failed to find Vanilla Expanded Framework. Please make sure it is installed or sprites will not render correctly!");
            }

            Log.Message("Finished changing mod setting.");
        }

        private class CaravanEntry : IExposable
        {
            public int caravanId;
            public List<Pawn> pawns = new List<Pawn>();

            public void ExposeData()
            {
                Scribe_Values.Look(ref caravanId, "caravanId");
                Scribe_Collections.Look(ref pawns, "pawns", LookMode.Reference);
                if (Scribe.mode == LoadSaveMode.PostLoadInit && pawns != null)
                    pawns.RemoveAll(p => p == null);
            }
        }

        private List<CaravanEntry> scribedCaravans;
        private List<string> overrideKeysWorking;
        private List<string> overrideValuesWorking;

        private void SaveAlienRaceOverrides()
        {
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                var copy = new Dictionary<string, string>(RacialBodyTypeInfoUtility.customRaceBodySetOverrides);
                Scribe_Collections.Look(ref copy, "alienRaceBodySetOverrides", LookMode.Value, LookMode.Value, ref overrideKeysWorking, ref overrideValuesWorking);
            }
            else
            {
                var loaded = new Dictionary<string, string>();
                Scribe_Collections.Look(ref loaded, "alienRaceBodySetOverrides", LookMode.Value, LookMode.Value, ref overrideKeysWorking, ref overrideValuesWorking);
                if (Scribe.mode == LoadSaveMode.PostLoadInit)
                {
                    RacialBodyTypeInfoUtility.customRaceBodySetOverrides.Clear();
                    if (loaded != null)
                    {
                        foreach (var kv in loaded)
                            if (!string.IsNullOrEmpty(kv.Key) && !string.IsNullOrEmpty(kv.Value))
                                RacialBodyTypeInfoUtility.customRaceBodySetOverrides[kv.Key] = kv.Value;
                    }
                    RacialBodyTypeInfoUtility.ApplyOverridesFromDictionary();
                }
            }
        }

        public void SaveCaravanPatchUtility() 
        {
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                scribedCaravans = new List<CaravanEntry>();
                if (CaravanPatchUtility.activeCaravans != null)
                {
                    foreach (var kv in CaravanPatchUtility.activeCaravans)
                    {
                        if (kv.Value == null) continue;
                        scribedCaravans.Add(new CaravanEntry
                        {
                            caravanId = kv.Key,
                            pawns = kv.Value.Where(p => p != null).ToList()
                        });
                    }
                }
                Scribe_Collections.Look(ref scribedCaravans, "activeCaravanEntries", LookMode.Deep);
                scribedCaravans = null;
                return;
            }

            Scribe_Collections.Look(ref scribedCaravans, "activeCaravanEntries", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                CaravanPatchUtility.activeCaravans = new Dictionary<int, List<Pawn>>();
                if (scribedCaravans != null)
                {
                    foreach (CaravanEntry entry in scribedCaravans)
                    {
                        if (entry?.pawns != null && entry.pawns.Count > 0)
                            CaravanPatchUtility.activeCaravans[entry.caravanId] = entry.pawns;
                    }
                    scribedCaravans = null;
                }
            }
        }

        public void SaveAllSettings()
        {
            IEnumerable<FieldInfo> fieldInfos = typeof(GlobalSettings).GetFields(BindingFlags.Public | BindingFlags.Static);

            foreach (FieldInfo f in fieldInfos)
            {
                if (f.FieldType == typeof(bool))
                {
                    ExposeBoolField(f);
                }
                else if (f.FieldType == typeof(NumericFieldData<float>))
                {
                    ExposeNumericFieldData<float>(f);
                }
                else if (f.FieldType == typeof(NumericFieldData<int>))
                {
                    ExposeNumericFieldData<int>(f);
                }
            }
        }

        private static void ExposeNumericFieldData<T>(FieldInfo f)
        {
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                T currentVal = ((NumericFieldData<T>)f.GetValue(null)).threshold;
                T defaultVal = GlobalSettings.GetDefaultNumeric<T>(f.Name);
                Scribe_Values.Look<T>(ref currentVal, f.Name, defaultVal, true);
                return;
            }
            else if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                NumericFieldData<T> dummyNumericFieldData = (NumericFieldData<T>)f.GetValue(null);
                T defaultVal = GlobalSettings.GetDefaultNumeric<T>(f.Name);
                T loadedVal = defaultVal;
                Scribe_Values.Look<T>(ref loadedVal, f.Name, defaultVal);

                dummyNumericFieldData.threshold = loadedVal;
                dummyNumericFieldData.stringBuffer = null;

                f.SetValue(null, dummyNumericFieldData);
                return;
            }
        }

        private static void ExposeBoolField(FieldInfo f)
        {
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                bool currentVal = (bool)f.GetValue(null);
                bool defaultVal = GlobalSettings.GetDefaultBool(f.Name);
                Scribe_Values.Look<bool>(ref currentVal, f.Name, defaultVal, true);
                return;
            }
            else if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                bool defaultVal = GlobalSettings.GetDefaultBool(f.Name);
                bool loadedVal = defaultVal;
                Scribe_Values.Look<bool>(ref loadedVal, f.Name, defaultVal);
                f.SetValue(null, loadedVal);
                return;
            }
        }

    }
}
