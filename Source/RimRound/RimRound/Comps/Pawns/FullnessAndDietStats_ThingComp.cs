using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Verse;

using RimRound.Utilities;
using RimRound.Defs;
using RimWorld;
using Verse.AI;
using RimRound.UI;
using UnityEngine;
using System.Reflection;
using Resources = RimRound.Utilities.Resources;
using Verse.Sound;
using RimWorld.Planet;
using RimRound.AI;

namespace RimRound.Comps
{
    public class FullnessAndDietStats_ThingComp : ThingComp
    {

        // Checked live, not cached: a pawn can lose its food need after spawning (an
        // awoken unnatural corpse, a new mutant) and a stale "enabled" crashes CompTick.
        public bool Disabled => this.parent.AsPawn()?.needs?.food == null;

        public FullnessAndDietStats_ThingComp()
        {

        }

        public override void PostDeSpawn(Map map, DestroyMode mode)
        {
            base.PostDeSpawn(map, mode);
            DespawnSustainers();
        }

        public override void PostDestroy(DestroyMode mode, Map previousMap)
        {
            base.PostDestroy(mode, previousMap);
            DespawnSustainers();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();

            if (Scribe.mode == LoadSaveMode.Saving)
            {
                Pair<float, float> ranges = GetRanges();
                cachedSliderVal1 = ranges.First;
                cachedSliderVal2 = ranges.Second;
            }

            Scribe_Values.Look<bool>(ref defaultBodyTypeForced, "defaultBodyTypeForced", false);
            Scribe_Values.Look<bool>(ref _isConnectedToFeedingMachine, "isConnectedToFeedingMachine", false);

            Scribe_Values.Look<float>(ref cachedSliderVal1, "cachedSliderPos1", -1);
            Scribe_Values.Look<float>(ref cachedSliderVal2, "cachedSliderPos2", -1);

            Scribe_Values.Look<DietMode>(ref dietMode, "dietMode", DietMode.Disabled);
            Scribe_Values.Look<DietMode>(ref preCaravanDietMode, "preCaravanDietMode", DietMode.Disabled);
            Scribe_Values.Look<float>(ref currentFullness, "currentFullness", 0);
            Scribe_Values.Look<float>(ref softLimitPersonal, "softLimit", defaultSoftLimit);
            Scribe_Values.Look<float>(ref currentFullnessToNutritionRatio, "currentFullnessToNutritionRatio", defaultFullnessToNutritionRatio);
            Scribe_Values.Look<float>(ref consumedNutrition, "consumedNutrition", 0f);
            Scribe_Values.Look<float>(ref cumulativeSeverityGained, "suddenWGCumSeverity");

            Scribe_Values.Look<float>(ref debugSoftLimitDelta, "debugSoftLimitDelta");
            Scribe_Values.Look<int>(ref sloshAbilityCooldownUntilTick, "rrSloshCooldownUntilTick", 0);
            Scribe_Values.Look<int>(ref lastActiveDigestionTick, "rrLastActiveDigestionTick", -10000);
            Scribe_Values.Look(ref zenithStrain, "rrZenithStrain", 0);
            Scribe_Values.Look(ref lastZenithPulse, "rrLastZenithPulse", 0);

            ExposeStatBonuses();
            ExposePerkLevels();
            ExposeWeightRequests(activeWeightGainRequests, "rrPendingWeightGains");
            ExposeWeightRequests(activeWeightLossRequests, "rrPendingWeightReversals");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                InitValuesOnLoad();
        }

        private static void ExposeWeightRequests(Queue<WeightGainRequest> queue, string label)
        {
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                if (queue == null || queue.Count == 0)
                    return;
                var entries = queue.Select(request => new SavedWeightRequest(request)).ToList();
                Scribe_Collections.Look(ref entries, label, LookMode.Deep);
            }
            else if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                List<SavedWeightRequest> entries = null;
                Scribe_Collections.Look(ref entries, label, LookMode.Deep);
                queue.Clear();
                // Older saves have no pending-request nodes.
                if (entries == null)
                    return;
                foreach (var entry in entries)
                    if (entry != null)
                        queue.Enqueue(entry.Request);
            }
        }

        bool _loadedDietBars = false;
        private void InitValuesOnLoad()
        {
            InitBarsIfNull();
            UpdateDietBars();
            InitializePerksIfNull();
        }

        private void InitBarsIfNull()
        {
            if (this.parent.AsPawn().Dead || this.parent.AsPawn().needs?.food == null)
                return;

            if (nutritionbar == null)
                this.nutritionbar = new WeightGizmo_NutritionBar(((Pawn)parent));

            if (fullnessbar == null)
                this.fullnessbar = new WeightGizmo_FullnessBar(((Pawn)parent));

            if (weightGizmo == null)
                this.weightGizmo = new WeightGizmo(this);
        }

        public void ExposeStatBonuses()
        {

            Scribe_Values.Look<float>(ref statBonuses.weightGainMultiplier, "weightGainMultiplier");
            Scribe_Values.Look<float>(ref statBonuses.weightLossMultiplier, "weightLossMultiplier");
            Scribe_Values.Look<float>(ref statBonuses.digestionRateMultiplier, "digestionRateMultiplier");
            Scribe_Values.Look<float>(ref statBonuses.softLimitMultiplier, "softLimitMultiplier");
            Scribe_Values.Look<float>(ref statBonuses.stomachElasticityMultiplier, "stomachElasticityMultiplier");
            Scribe_Values.Look<float>(ref statBonuses.hardLimitAdditionalPercentageMultiplier, "hardLimitAdditionalPercentageMultiplier");

            Scribe_Values.Look<float>(ref statBonuses.weightGainMultBonus, "weightGainBonus");
            Scribe_Values.Look<float>(ref statBonuses.weightLossMultBonus, "weightLossBonus");


            Scribe_Values.Look<float>(ref statBonuses.digestionRateFlatBonus, "digestionRateFlatBonus");
            Scribe_Values.Look<float>(ref statBonuses.softLimitFlatBonus, "softLimitFlatBonus");
            Scribe_Values.Look<float>(ref statBonuses.stomachElasticityFlatBonus, "stomachElasticityFlatBonus");

            Scribe_Values.Look<float>(ref statBonuses.hardLimitAdditionalPercentageMultBonus, "hardLimitAdditionalPercentageBonus");
            Scribe_Values.Look<float>(ref statBonuses.fullnessGainedMultBonus, "fullnessGainedMultiplierBonus");
            Scribe_Values.Look<float>(ref statBonuses.movementFlatBonus, "flatMoveBonus");
            Scribe_Values.Look<float>(ref statBonuses.manipulationFlatBonus, "flatManipulationBonus");
            Scribe_Values.Look<float>(ref statBonuses.eatingFlatBonus, "flatEatingSpeedBonus");
            Scribe_Values.Look<float>(ref statBonuses.movementPenaltyMitigationMultBonus_Weight, "movementPenaltyMitigationMultBonus_Weight");
            Scribe_Values.Look<float>(ref statBonuses.movementPenaltyMitigationMultBonus_Fullness, "movementPenaltyMitigationMultBonus_Fullness");
            Scribe_Values.Look<float>(ref statBonuses.eatingSpeedReductionMitigationMultBonus_Fullness, "eatingSpeedReductionMitigationMultBonus_Fullness");
            Scribe_Values.Look<float>(ref statBonuses.manipulationPenaltyMitigationMultBonus_Weight, "manipulationPenaltyMitigationMultBonus_Weight");
            Scribe_Values.Look<float>(ref statBonuses.painMitigationMultBonus_Fullness, "painMitigationMultBonus_Fullness");


            return;
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            Pawn pawn = this.parent.AsPawn();
            if (Disabled || pawn == null || (!pawn.IsColonist && !pawn.IsPrisonerOfColony && !Prefs.DevMode)) { yield break; }

            // only made for pawns that eat (InitBarsIfNull); a null gizmo breaks the whole gizmo grid
            if (GlobalSettings.showPawnDietManagementGizmo && this.weightGizmo != null && ShouldShowWeightGizmo())
                yield return this.weightGizmo;

            if ((pawn.IsColonistPlayerControlled || (pawn.IsColonist && pawn.Spawned) || Prefs.DevMode)
                && GetPerkLevel("RR_StomachSlosh_Title") > 0)
            {
                yield return BuildStomachSloshGizmo(pawn);
            }
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);

            if (Disabled) { return; }


            if (((Pawn)parent)?.RaceProps.Humanlike ?? false)
            {
                if (Utilities.HediffUtility.GetHediffOfDefFrom(Defs.HediffDefOf.RimRound_Weight, parent.AsPawn()) is null)
                    Utilities.HediffUtility.AddHediffOfDefTo(Defs.HediffDefOf.RimRound_Weight, parent.AsPawn());

                if (Utilities.HediffUtility.GetHediffOfDefFrom(Defs.HediffDefOf.RimRound_Fullness, parent.AsPawn()) is null)
                    Utilities.HediffUtility.AddHediffOfDefTo(Defs.HediffDefOf.RimRound_Fullness, parent.AsPawn());

                InitValuesOnLoad();

                // If this is called before InitValuesOnLoad(), sliders will be set to incorrect postions.
                if (!_loadedDietBars)
                {
                    SetRangesByValue(cachedSliderVal1, cachedSliderVal2);
                    _loadedDietBars = true;
                }

                HistoryAutoRecorderGroupWeight.Instance().AddHistoryRecorders(this.parent.AsPawn());
            }
        }

        public override void CompTick()
        {
            base.CompTick();

            if (Disabled) { return; }

            bool onFatteningPlatform = parent.ParentHolder is RimRound.FatteningRig.Building_FatteningPlatform;
            if (!parent.Spawned && !parent.AsPawn().IsCaravanMember() && !onFatteningPlatform)
                return;

            ProcessWeightGainRequests(GlobalSettings.ticksBetweenWeightGainRequestProcess.threshold);
            ProcessWeightLossRequests(GlobalSettings.ticksBetweenWeightGainRequestProcess.threshold);

            if (parent?.IsHashIntervalTick(GlobalSettings.ticksPerHungerCheck.threshold) ?? false)
            {
                float digestedAmt = DigestionTick() / CurrentFullnessToNutritionRatio;
                if (digestedAmt > 0.0001f)
                    lastActiveDigestionTick = Find.TickManager.TicksGame;
                ((Pawn)parent).needs.food.CurLevel += digestedAmt;
                ConsumedNutrition += digestedAmt;
                ActiveWeightGainTick(digestedAmt);
                PassiveWeightLossTick();
                FattyFastingTick();
                FullnessCheckTick();
                StomachGrowthTick();

                if (GlobalSettings.burstingEnabled)
                    StomachStrainCheckTick();
            }

            if (parent.IsHashIntervalTick(240))
            {
                RimRound.FatteningRig.WeightConditioningUtility.TickPrisonerFattenConditioning(parent.AsPawn());
                RimRound.Incidents.GluttoniumRainUtility.TickOutdoorExposure(parent.AsPawn());
            }

            if (parent.IsHashIntervalTick(360))
            {
                LactationTiersUtility.TickPassiveOverflowLeak(parent.AsPawn());
            }

            if (parent.IsHashIntervalTick(60))
            {
                CumulativeSeverityKilosGained = Mathf.Max(0f, CumulativeSeverityKilosGained - immunitySeverityDecay);
                RimRound.Things.CaloriumUtility.TickSpilledCaloriumAbsorption(parent.AsPawn());
            }


            if (parent.Spawned || (onFatteningPlatform && parent.MapHeld != null)) 
            {
                if (parent.Spawned && parent.AsPawn().pather?.MovingNow == true)
                    DoFootstepSounds();
                if (parent.IsHashIntervalTick(30))
                {
                    DoEmptyStomachSounds();
                    DoGurgleSounds();
                    if (!IsConnectedToFeedingMachine || onFatteningPlatform)
                        DoBurpSounds();
                    DoStomachStretchSounds();
                }

                DoSloshSounds();

                if ((!IsConnectedToFeedingMachine || onFatteningPlatform) && parent.IsHashIntervalTick(TICK_CHECK_INTERVAL_FOR_BREATHING))
                {
                    DoBreathingSounds();
                }
            }
        }

        private void DespawnSustainers() 
        {
            sloshSound?.End();
            breathSound?.End();

            sloshSound = null;
            breathSound = null;
        }

        /// <summary>Spreads a sound interval by +-30% so a whole colony doesn't gurgle in lockstep.</summary>
        private static float Jittered(float seconds)
        {
            return seconds * (1f + ((float)Values.random.NextDouble() - 0.5f) * 0.6f);
        }

        private void DoStomachStretchSounds()
        {
            const float SECONDS_BETWEEN_STRETCH_SOUNDS = 20;
            SoundDef soundDef = SoundUtility.GetStomachStretchingSoundByFullness(this);
            SoundUtility.PlayOneShotForPawnIfNotWaiting(parent.AsPawn(), soundDef, Jittered(SECONDS_BETWEEN_STRETCH_SOUNDS));
        }

        private bool _isConnectedToFeedingMachine = false;
        public bool IsConnectedToFeedingMachine 
        {
            get 
            {
                return _isConnectedToFeedingMachine;
            }
            set 
            {
                _isConnectedToFeedingMachine = value;
            }
        }

        const int TICK_CHECK_INTERVAL_FOR_BREATHING = 60 * 3;
        private void DoBreathingSounds()
        {
            BodyTypeDef thresholdForBreathingAllTheTime = Defs.BodyTypeDefOf.F_050_MorbidlyObese;
            float fullnessPercentForBreathing = 1f; // As percent of soft limit
            bool onIfp = parent?.ParentHolder is RimRound.FatteningRig.Building_FatteningPlatform && parent.MapHeld != null;

            if ((!IsConnectedToFeedingMachine || onIfp) && ((parent?.AsPawn()?.pather?.Moving ?? false) ||
                (fullnessbar?.CurrentFullnessAsPercentOfSoftLimit ?? 0) >= fullnessPercentForBreathing ||
                BodyTypeUtility.PawnIsOverWeightThreshold(parent.AsPawn(), thresholdForBreathingAllTheTime)))
            {
                if (breathSound == null || breathSound.Ended)
                {
                    var soundDef = SoundUtility.GetBreathingSoundByWeightOpinionAndGender(parent.AsPawn());
                    if (soundDef != null)
                    {
                        TargetInfo target = parent.Spawned
                            ? new TargetInfo(parent.AsPawn())
                            : new TargetInfo(parent.PositionHeld, parent.MapHeld);
                        breathSound = soundDef.TrySpawnSustainer(SoundInfo.InMap(target));
                    }
                }
            }
            else
            {
                breathSound?.End();
                breathSound = null;
            }
        }

        private void DoSloshSounds() 
        {
            bool onIfp = parent?.ParentHolder is RimRound.FatteningRig.Building_FatteningPlatform && parent.MapHeld != null;
            if (!parent.Spawned && !onIfp)
            { 
                return; 
            }

            const int TICKS_PER_SECOND = 60;
            if (SloshDurationSeconds <= 0) 
            {
                return;
            }

            if (SloshStartTick + (SloshDurationSeconds * TICKS_PER_SECOND) <= Find.TickManager.TicksAbs) 
            {
                SloshStartTick = 0;
                SloshDurationSeconds = 0;
                sloshSound?.End();
                sloshSound = null;
                return;
            }

            if (sloshSound == null)
            {
                SoundDef sound = SoundUtility.GetStomachSloshByWeight(this);
                if (sound != null && SoundUtility.PawnShouldPlaySound(parent.AsPawn()))
                {
                    TargetInfo target = parent.Spawned
                        ? new TargetInfo(parent.AsPawn())
                        : new TargetInfo(parent.PositionHeld, parent.MapHeld);
                    sloshSound = sound.TrySpawnSustainer(SoundInfo.InMap(target));
                }
            }
        }


        private void DoGurgleSounds()
        {
            const float SECONDS_BETWEEN_GURGLE_SOUNDS = 45;
            SoundDef soundDef = SoundUtility.GetStomachGurgleSoundsByWeight(this);
            SoundUtility.PlayOneShotForPawnIfNotWaiting(parent.AsPawn(), soundDef, Jittered(SECONDS_BETWEEN_GURGLE_SOUNDS));
        }

        private void DoBurpSounds() 
        {
            const float PERCENT_VARIATION = 0.4f;
            float randomDelay = (1 + ((float)Values.random.NextDouble() - 0.5f) * PERCENT_VARIATION) * GlobalSettings.soundBurpDelaySeconds.threshold;
            SoundDef soundDef = SoundUtility.GetBurpSoundsByWeight(this);
            SoundUtility.PlayOneShotForPawnIfNotWaiting(parent.AsPawn(), soundDef, randomDelay);
        }

        private void DoEmptyStomachSounds()
        {
            const float SECONDS_BETWEEN_EMPTY_SOUND = 60;
            SoundDef soundDef = SoundUtility.GetEmptyStomachSoundsByWeight(this);
            SoundUtility.PlayOneShotForPawnIfNotWaiting(parent.AsPawn(), soundDef, Jittered(SECONDS_BETWEEN_EMPTY_SOUND));
        }

        private void DoFootstepSounds()
        {
            SoundDef footstepSound = SoundUtility.GetFootStepSoundsByWeightAndMovement(this);
            if (footstepSound == null) { return; }
            footstepSound.PlayOneShot(SoundInfo.InMap(new TargetInfo(this.parent)));
        }

        private List<string> _perkNamesForSaving = new List<string>();
        private List<int> _perkLevelValuesForSaving = new List<int>();

        private void ExposePerkLevels()
        {
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                if (perkLevels?.PerkToLevels == null)
                    return;

                _perkNamesForSaving = new List<string>();
                _perkLevelValuesForSaving = new List<int>();

                foreach (var x in perkLevels.PerkToLevels)
                {
                    _perkNamesForSaving.Add(x.Key);
                    _perkLevelValuesForSaving.Add(x.Value);
                }
                _perkLevelsToSpendForSaving = perkLevels.availablePoints;
                _currentLevelForSaving = perkLevels.currentLevel;

                Scribe_Values.Look<int>(ref _currentLevelForSaving, "currentLevelForSaving", 0);
                Scribe_Values.Look<int>(ref _perkLevelsToSpendForSaving, "perkLevelsToSpend", 0);
                Scribe_Collections.Look<string>(ref _perkNamesForSaving, "perkNamesForSaving", LookMode.Value);
                Scribe_Collections.Look<int>(ref _perkLevelValuesForSaving, "perkValuesForSaving", LookMode.Value);
            }
            else if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                if (_perkLevelValuesForSaving is null)
                    _perkLevelValuesForSaving = new List<int>();
                if (_perkNamesForSaving is null)
                    _perkNamesForSaving = new List<string>();

                Scribe_Values.Look<int>(ref _currentLevelForSaving, "currentLevelForSaving", 0);
                Scribe_Values.Look<int>(ref _perkLevelsToSpendForSaving, "perkLevelsToSpend", 0);
                Scribe_Collections.Look<string>(ref _perkNamesForSaving, "perkNamesForSaving", LookMode.Value);
                Scribe_Collections.Look<int>(ref _perkLevelValuesForSaving, "perkValuesForSaving", LookMode.Value);
                // Initialize the perk levels dictionary somewhere else (like PostLoadInit())
            }

        }

        private void InitializePerksIfNull()
        {
            if (perkLevels is null)
                perkLevels = new PerkLevels();

            bool freshDictionary = perkLevels.PerkToLevels is null;
            if (freshDictionary)
                perkLevels.PerkToLevels = new Dictionary<string, int>();

            EnsurePerkListRegistered(Perks.basicPerks);
            EnsurePerkListRegistered(Perks.advancedPerks);
            EnsurePerkListRegistered(Perks.elitePerks);
            EnsurePerkListRegistered(Perks.ultimatePerks);
            EnsurePerkListRegistered(Perks.abilities);

            if (!freshDictionary)
                return;

            // Set values from save
            if (_perkNamesForSaving is null || _perkLevelValuesForSaving is null || _perkNamesForSaving.Count() == 0 || _perkLevelValuesForSaving.Count() == 0)
                return;


            perkLevels.availablePoints = _perkLevelsToSpendForSaving;
            perkLevels.currentLevel = _currentLevelForSaving;

            for (int i = 0; i < _perkNamesForSaving.Count(); ++i)
            {
                if (perkLevels.PerkToLevels.ContainsKey(_perkNamesForSaving[i]))
                    perkLevels.PerkToLevels[_perkNamesForSaving[i]] = _perkLevelValuesForSaving[i];
            }
        }

        private void EnsurePerkListRegistered(List<Perks.Perk> list)
        {
            if (list == null || perkLevels?.PerkToLevels == null)
                return;
            for (int i = 0; i < list.Count; ++i)
            {
                string key = list[i].perkName;
                if (!string.IsNullOrEmpty(key) && !perkLevels.PerkToLevels.ContainsKey(key))
                    perkLevels.PerkToLevels.Add(key, 0);
            }
        }

        public void ProcessWeightLossRequests(int ticksBetweenChecks)
        {
            if (activeWeightLossRequests.Count > 0 && parent.IsHashIntervalTick(ticksBetweenChecks)
                && TryTakeDueWeightRequest(activeWeightLossRequests, Find.TickManager.TicksGame, out var request))
                ChangeWeightAndUpdateSprite(request);
        }

        public void ProcessWeightGainRequests(int ticksBetweenChecks)
        {
            if (activeWeightGainRequests.Count == 0 || !parent.IsHashIntervalTick(ticksBetweenChecks))
                return;

            int currentTick = Find.TickManager.TicksGame;
            if (TryTakeDueWeightRequest(activeWeightGainRequests, currentTick, out var request))
            {
                float appliedSeverity = ChangeWeightAndUpdateSprite(request);
                CreateWLRequestIfNonZeroDuration(currentTick, request, appliedSeverity);
            }
        }

        private static bool TryTakeDueWeightRequest(Queue<WeightGainRequest> queue, int currentTick, out WeightGainRequest request)
        {
            // Callers can enqueue out of order. Pick the earliest due tick, keeping FIFO for ties.
            request = default;
            int index = 0;
            int selected = -1;
            foreach (var candidate in queue)
            {
                if (candidate.tickToApplyOn <= currentTick
                    && (selected < 0 || candidate.tickToApplyOn < request.tickToApplyOn))
                {
                    request = candidate;
                    selected = index;
                }
                index++;
            }

            if (selected < 0)
                return false;
            if (selected == 0)
            {
                queue.Dequeue();
                return true;
            }

            // Preserve the order of every request that stays queued.
            for (int i = 0; i < index; i++)
            {
                var candidate = queue.Dequeue();
                if (i != selected)
                    queue.Enqueue(candidate);
            }
            return true;
        }

        /// <summary>
        /// Actually applies weight gain request to pawn and updates sprite.
        /// </summary>
        /// <param name="gainRequest">Weight gain request to process</param>
        /// <returns>Change in severity</returns>
        private float ChangeWeightAndUpdateSprite(WeightGainRequest gainRequest)
        {
            Pawn pawn = this.parent.AsPawn();
            var weight = pawn.WeightHediff();
            if (weight == null)
                return 0f;

            // AddHediffSeverity reports the requested change, even when caps or perks block it.
            float previousSeverity = weight.Severity;
            Utilities.HediffUtility.AddHediffSeverity(
                 Defs.HediffDefOf.RimRound_Weight,
                 pawn,
                 Utilities.HediffUtility.KilosToSeverityWithoutBaseWeight(gainRequest.amountToGain),
                 false,
                 false,
                 gainRequest.useMultipliers);
            float actualGainedSeverity = weight.Severity - previousSeverity;

            var pbtThingComp = parent.TryGetComp<PawnBodyType_ThingComp>();
            if (pbtThingComp != null) 
            {
                var bodyUpdated = BodyTypeUtility.UpdatePawnSprite(parent.AsPawn(), pbtThingComp.PersonallyExempt, pbtThingComp.CategoricallyExempt);

                if (bodyUpdated)
                {
                    SoundDef bwomfSound = Utilities.SoundUtility.GetBwomfSoundByWeight(parent.AsPawn());
                    if (bwomfSound != null && SoundUtility.PawnShouldPlaySound(parent.AsPawn()) && parent.MapHeld != null && parent.PositionHeld.IsValid) 
                    {
                        bwomfSound.PlayOneShot(SoundInfo.InMap(new TargetInfo(parent.PositionHeld, parent.MapHeld)));
                    }
                }
            }

            return actualGainedSeverity;
        }


        private void CreateWLRequestIfNonZeroDuration(int currentTick, WeightGainRequest gainRequest, float severityChangeFromPriorGain)
        {
            if (gainRequest.duration > 0 && severityChangeFromPriorGain != 0f
                && !float.IsNaN(severityChangeFromPriorGain) && !float.IsInfinity(severityChangeFromPriorGain))
            {
                this.activeWeightLossRequests.Enqueue(
                    new WeightGainRequest(
                        -1*Utilities.HediffUtility.SeverityToKilosWithoutBaseWeight(severityChangeFromPriorGain), 
                        currentTick + gainRequest.duration, 
                        0, 
                        gainRequest.triggerMessages,
                        false));
            }
        }

        public void PassiveWeightLossTick()
        {
            Utilities.HediffUtility.AddHediffSeverity(
                Defs.HediffDefOf.RimRound_Weight,
                ((Pawn)parent),
                Utilities.HediffUtility.NutritionToSeverity(-1 * (float)(this.parent.AsPawn().needs.food.FoodFallPerTickAssumingCategory(HungerCategory.Fed, true)) * GlobalSettings.ticksPerHungerCheck.threshold));
        }

        public void ActiveWeightGainTick(float nutrition)
        {
            Utilities.HediffUtility.AddHediffSeverity(
                Defs.HediffDefOf.RimRound_Weight,
                ((Pawn)parent),
                Utilities.HediffUtility.NutritionToSeverity(nutrition));
        }

        public static float MinFattyFastingSeverity()
        {
            float minSettingSev = Utilities.HediffUtility.KilosToSeverityWithBaseWeight(GlobalSettings.minWeight.threshold);
            return Mathf.Max(0.015f, minSettingSev + 0.015f);
        }

        public bool HasFattyFastingReserves()
        {
            Pawn pawn = parent as Pawn;
            Hediff weight = pawn?.WeightHediff();
            return weight != null && weight.Severity > MinFattyFastingSeverity();
        }

        private void FattyFastingTick()
        {
            int level = GetPerkLevel("RR_FattyFasting_Title");
            if (level <= 0)
                return;

            Pawn pawn = parent as Pawn;
            Need_Food food = pawn?.needs?.food;
            if (food == null || food.CurLevelPercentage > 0.15f)
                return;

            Hediff weight = pawn.WeightHediff();
            if (weight == null)
                return;

            float minSev = MinFattyFastingSeverity();
            float availableSev = weight.Severity - minSev;
            if (availableSev <= 0.0001f)
                return;

            float efficiency = 0.45f + 0.20f * level; // L1: 65%, L2: 85%, L3: 105%
            float targetLevel = food.MaxLevel * 0.22f;
            float maxNutritionPerTick = 0.03f * level;
            float desiredNutrition = Mathf.Clamp(targetLevel - food.CurLevel, 0f, maxNutritionPerTick);
            if (desiredNutrition <= 0.0001f)
                return;

            float kilosNeeded = (desiredNutrition / Values.nutritionPerKilo) / efficiency;
            float sevToBurn = Mathf.Min(Utilities.HediffUtility.KilosToSeverityWithoutBaseWeight(kilosNeeded), availableSev);
            if (sevToBurn <= 0.00001f)
                return;

            float beforeSev = weight.Severity;
            Utilities.HediffUtility.AddHediffSeverity(weight, pawn, -sevToBurn, triggerMessages: false, useWeightMultipliers: false);
            float burnedSev = Mathf.Max(0f, beforeSev - weight.Severity);
            if (burnedSev <= 0f)
                return;

            float burnedKilos = Utilities.HediffUtility.SeverityToKilosWithoutBaseWeight(burnedSev);
            float gainedNutrition = burnedKilos * Values.nutritionPerKilo * efficiency;
            food.CurLevel = Mathf.Min(food.MaxLevel, food.CurLevel + gainedNutrition);
        }

        public bool IsActivelyDigesting =>
            (lastActiveDigestionTick >= 0 && Find.TickManager != null && Find.TickManager.TicksGame - lastActiveDigestionTick <= 600);

        private Command_Action BuildStomachSloshGizmo(Pawn pawn)
        {
            int level = Mathf.Clamp(GetPerkLevel("RR_StomachSlosh_Title"), 1, 3);
            float restCost = 0.16f - 0.02f * level;      // L1: 14%, L2: 12%, L3: 10%
            float burstFraction = 0.12f + 0.13f * level; // L1: 25%, L2: 38%, L3: 51%
            int cooldownTicks = 4200 - 600 * level;      // L1: 3600, L2: 3000, L3: 2400

            int now = Find.TickManager?.TicksGame ?? 0;
            int remainingCooldown = Mathf.Max(0, sloshAbilityCooldownUntilTick - now);

            var cmd = new Command_Action
            {
                defaultLabel = remainingCooldown > 0
                    ? "RR_StomachSlosh_GizmoCooldown".Translate(remainingCooldown.ToStringTicksToPeriod(allowSeconds: true, shortForm: true))
                    : "RR_StomachSlosh_Title".Translate(),
                defaultDesc = "RR_StomachSlosh_GizmoDesc".Translate(
                    Mathf.RoundToInt(burstFraction * 100f),
                    Mathf.RoundToInt(restCost * 100f),
                    cooldownTicks.ToStringTicksToPeriod(allowSeconds: false, shortForm: true)),
                icon = Perks.gigaGurglingIcon,
                action = () => TriggerStomachSlosh(pawn, level, burstFraction, restCost, cooldownTicks)
            };

            if (pawn.Dead || !pawn.Awake() || pawn.health?.capacities?.GetLevel(RimWorld.PawnCapacityDefOf.Consciousness) < 0.30f)
                cmd.Disable("RR_StomachSlosh_DisabledUnconscious".Translate());
            else if (remainingCooldown > 0 && !Prefs.DevMode)
                cmd.Disable("RR_StomachSlosh_DisabledCooldown".Translate(remainingCooldown.ToStringTicksToPeriod(allowSeconds: true, shortForm: true)));
            else if (CurrentFullness < 0.05f)
                cmd.Disable("RR_StomachSlosh_DisabledEmpty".Translate());
            else if (pawn.needs?.rest != null && pawn.needs.rest.CurLevel < restCost)
                cmd.Disable("RR_StomachSlosh_DisabledTired".Translate());

            return cmd;
        }

        public void TriggerStomachSlosh(Pawn pawn, int level, float burstFraction, float restCost, int cooldownTicks)
        {
            if (pawn == null || CurrentFullness < 0.02f)
                return;

            if (pawn.needs?.rest != null)
            {
                if (pawn.needs.rest.CurLevel < restCost)
                    return;
                pawn.needs.rest.CurLevel = Mathf.Max(0f, pawn.needs.rest.CurLevel - restCost);
            }
            else
            {
                // Pawns without a rest need (e.g. sleepless xenotype) take a slightly longer cooldown instead.
                cooldownTicks = Mathf.RoundToInt(cooldownTicks * 1.25f);
            }

            float litersToDigest = Mathf.Clamp(CurrentFullness * burstFraction, 0f, CurrentFullness);
            CurrentFullness = Mathf.Max(0f, CurrentFullness - litersToDigest);

            float safeRatio = CurrentFullnessToNutritionRatio > 0.0001f ? CurrentFullnessToNutritionRatio : defaultFullnessToNutritionRatio;
            float digestedNutrition = litersToDigest / safeRatio;

            if (pawn.needs?.food != null)
                pawn.needs.food.CurLevel = Mathf.Min(pawn.needs.food.MaxLevel, pawn.needs.food.CurLevel + digestedNutrition);

            ConsumedNutrition += digestedNutrition;
            ActiveWeightGainTick(digestedNutrition);
            FullnessCheckTick();

            int now = Find.TickManager?.TicksGame ?? 0;
            lastActiveDigestionTick = now;
            sloshAbilityCooldownUntilTick = now + cooldownTicks;

            SloshStartTick = Find.TickManager?.TicksAbs ?? 0;
            SloshDurationSeconds = 3.5f;

            Map map = pawn.MapHeld;
            IntVec3 pos = pawn.PositionHeld;
            if (map != null && pos.IsValid)
            {
                SoundDef gurgle = SoundUtility.GetStomachGurgleSoundsByWeight(this);
                if (gurgle != null && SoundUtility.PawnShouldPlaySound(pawn))
                    gurgle.PlayOneShot(SoundInfo.InMap(new TargetInfo(pos, map)));

                MoteMaker.ThrowText(pos.ToVector3Shifted(), map, "RR_StomachSlosh_Mote".Translate(litersToDigest.ToString("F2")), new Color(1f, 0.85f, 0.45f), 2.5f);
            }
        }

        public void FullnessCheckTick()
        {

            float severity = (CurrentFullness > 0 ? CurrentFullness / HardLimit : 0.01f);
            Utilities.HediffUtility.SetHediffSeverity(Defs.HediffDefOf.RimRound_Fullness, (Pawn)parent, severity);

            return;
        }

        /// <summary>
        /// Past the hard limit the stomach doesn't rupture outright: it strains
        /// (Hediff_RROverfilled), faster the further past it is, and every check may be the
        /// one that ruptures it - likelier as the strain builds, certain at full strain.
        /// Digest back under the limit first and the strain eases off.
        /// </summary>
        public void StomachStrainCheckTick()
        {
            float over = (CurrentFullness > 0 ? CurrentFullness / HardLimit : 0f) - 1f;
            if (over <= 0f)
                return;

            Pawn pawn = (Pawn)parent;
            float strainDampening = 1f;
            if (parent.ParentHolder is RimRound.FatteningRig.Building_FatteningPlatform platform && platform.Powered)
            {
                // Safe / Paused mode actively protects and decompresses the occupant while digesting down
                // from Stretch/Overload — never build rupture strain or spontaneously rupture in Safe mode!
                if (platform.Extracting || platform.mode == RimRound.FatteningRig.FatteningPlatformMode.Safe
                    || platform.mode == RimRound.FatteningRig.FatteningPlatformMode.Paused)
                {
                    return;
                }

                float stab = platform.GetActiveStabilizationFactor();
                float frameDamp = platform.HasModule(RimRound.FatteningRig.IFPModuleId.AdaptiveHydraulicFrame) ? 0.20f : 0f;
                strainDampening = Mathf.Clamp(1f - stab * 0.65f - frameDamp, 0.12f, 1f);
                over *= strainDampening;

                // In Stretch mode, cap strain strictly <= 0.30 so it NEVER escalates to "tearing at the seams" or bursts!
                if (platform.mode == RimRound.FatteningRig.FatteningPlatformMode.Stretch)
                {
                    int stretchTicks = GlobalSettings.ticksPerHungerCheck.threshold;
                    Hediffs.Hediff_RROverfilled.StrainStomach(pawn, over * 0.25f, stretchTicks);
                    HediffDef ovDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_Overfilled");
                    Hediff ov = ovDef != null ? pawn.health?.hediffSet?.GetFirstHediffOfDef(ovDef) : null;
                    if (ov != null && ov.Severity > 0.30f)
                        ov.Severity = 0.30f;
                    return;
                }
            }

            int ticks = GlobalSettings.ticksPerHungerCheck.threshold;
            float strain = Hediffs.Hediff_RROverfilled.StrainStomach(pawn, over, ticks);
            if (strain < 1f && !Rand.Chance(Hediffs.Hediff_RROverfilled.RuptureChancePerCheck(strain, ticks) * strainDampening))
                return;

            if (pawn.Spawned && Rand.Chance(0.5f))
                pawn.jobs.StartJob(
                    JobMaker.MakeJob(RimWorld.JobDefOf.Vomit),
                    JobCondition.InterruptForced,
                    null, true, true, null, null, false, false);

            Hediffs.Hediff_RROverfilled.Release(pawn);
            RuptureStomach();

            CurrentFullness = SoftLimit * (1 - Values.RandomFloat(0.1f, 0.4f));
        }

        public void StomachGrowthTick()
        {
            if (CurrentFullness > SoftLimit)
                softLimitPersonal += StomachElasticity * GlobalSettings.ticksPerHungerCheck.threshold;

            return;
        }

        public float DigestionTick()
        {
            float amountToSubtract = DigestionRate * GlobalSettings.ticksPerHungerCheck.threshold;

            if (CurrentFullness > amountToSubtract)
            {
                CurrentFullness -= amountToSubtract;
                return amountToSubtract;
            }
            else
            {
                float tmp = CurrentFullness;
                CurrentFullness = 0;
                return tmp;
            }
        }

        public void RuptureStomach()
        {
            Pawn pawn = parent as Pawn;
            BodyPartDef stomachDef = DefDatabase<BodyPartDef>.GetNamed("Stomach", false);
            BodyPartRecord pawnStomach = (pawn != null && stomachDef != null) ? pawn.RaceProps.body.GetPartsWithDef(stomachDef).FirstOrDefault() : null;
            if (pawnStomach == null)
                return;
            float currentStomachHealth = pawn.health.hediffSet.GetPartHealth(pawnStomach);
            float afterRuptureStomachHealth = 2;

            if (currentStomachHealth <= afterRuptureStomachHealth)
                return;

            int numberOfWounds = Values.RandomInt(1, 5);
            float damageVariationPercent = 0.50f;
            float remainingDamage = (currentStomachHealth - afterRuptureStomachHealth);
            float damagePerWound = remainingDamage / numberOfWounds;

            while (remainingDamage > 0)
            {
                float thisDmg = Values.RandomFloat(1 - damageVariationPercent, 1 + damageVariationPercent) * damagePerWound;

                if (thisDmg > remainingDamage)
                    thisDmg = remainingDamage;

                DamageInfo stomachRuptureDamageInfo = new DamageInfo(
                    Defs.DamageDefOf.RR_StomachBurst,
                    thisDmg, 0, -1, null, pawnStomach);

                remainingDamage -= thisDmg;

                ((Pawn)parent).TakeDamage(stomachRuptureDamageInfo);
            }
        }

        private float currentFullnessToNutritionRatio = defaultFullnessToNutritionRatio;

        public float CurrentFullnessToNutritionRatio
        {
            get
            {
                return currentFullnessToNutritionRatio;
            }
            set
            {
                currentFullnessToNutritionRatio = value;
            }
        }

        public void UpdateRatio(float incomingNutrition, float incomingRatio = defaultFullnessToNutritionRatio)
        {
            if (incomingNutrition <= 0f)
                return;

            float safeRatio = CurrentFullnessToNutritionRatio > 0.0001f ? CurrentFullnessToNutritionRatio : defaultFullnessToNutritionRatio;
            float safeIncomingRatio = incomingRatio > 0.0001f ? incomingRatio : defaultFullnessToNutritionRatio;
            float denominator = (CurrentFullness / safeRatio) + incomingNutrition;
            if (denominator <= 0.0001f)
            {
                CurrentFullnessToNutritionRatio = safeIncomingRatio;
                return;
            }

            //Weighted average of current values and incoming values  
            CurrentFullnessToNutritionRatio =
                (CurrentFullness + safeIncomingRatio * incomingNutrition) /
                denominator;
        }


        public DietMode DietMode
        {
            get
            {
                return dietMode;
            }
            set
            {
                dietMode = value;
                this.UpdateDietBars();
            }

        }

        private DietMode dietMode = DietMode.Nutrition;

        public DietMode preCaravanDietMode = DietMode.Nutrition;

        public bool defaultBodyTypeForced = false;

        private BodyTypeDef defaultBodyType;

        public BodyTypeDef DefaultBodyType
        {
            get
            {
                if (defaultBodyType is null || BodyTypeUtility.IsRRBody(defaultBodyType))
                {

                    defaultBodyType = RimWorld.BodyTypeDefOf.Thin;
                }
                return defaultBodyType;
            }
            set => defaultBodyType = value;
        }

        public int GetPerkLevel(string perkKey)
        {
            if (string.IsNullOrEmpty(perkKey) || perkLevels?.PerkToLevels == null)
                return 0;

            return perkLevels.PerkToLevels.TryGetValue(perkKey, out int level) ? level : 0;
        }

        public void SetPerkLevel(string perkKey, int level)
        {
            if (string.IsNullOrEmpty(perkKey))
                return;
            if (perkLevels == null)
                perkLevels = new PerkLevels();
            if (perkLevels.PerkToLevels == null)
                perkLevels.PerkToLevels = new Dictionary<string, int>();

            perkLevels.PerkToLevels[perkKey] = Mathf.Max(0, level);
        }

        //How much (in liters) the stomach grows when over the softlimit per tick.
        public float StomachElasticity
        {
            get
            {
                float baseStomachElasticity = 0.00001f;
                float endlessIndulgenceMultBonus = GetPerkLevel("RR_Endless_Indulgence_Title");
                float platformElasticityMult = parent?.ParentHolder is RimRound.FatteningRig.Building_FatteningPlatform elastPlat
                    ? elastPlat.GetElasticityMultiplier()
                    : 1f;
                float blowoutElasticityMult = HasBlowoutAftermath(parent as Pawn) ? 1.35f : 1f;
                float elasticityValue = baseStomachElasticity *
                        (GlobalSettings.stomachElasticityMultiplier.threshold *
                        (1 + endlessIndulgenceMultBonus) *
                        (1 + statBonuses.stomachElasticityMultiplier) *
                        platformElasticityMult *
                        blowoutElasticityMult) +
                        statBonuses.stomachElasticityFlatBonus;

                return Mathf.Clamp(elasticityValue, 0, float.MaxValue);
            }
        }

        private static bool HasBlowoutAftermath(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null)
                return false;
            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail("RR_BlowoutAftermath");
            return def != null && pawn.health.hediffSet.HasHediff(def);
        }

        private int PreviewLevel(string preview, string key) => GetPerkLevel(key) + (preview == key ? 1 : 0);

        public float DigestionRate => CalculateDigestionRate(null);

        internal float CalculateDigestionRate(string preview)
        {
            if (this.parent.AsPawn()?.needs?.food == null)
                return 0f;

            float digestionBeyondQuestionMult = PreviewLevel(preview, "RR_Digestion_Beyond_Question_Title") * 0.2f;
            float gigaGurglingMult = PreviewLevel(preview, "RR_GigaGurgling_Title") * 0.5f;
            float titaniumStomachMultBonus = PreviewLevel(preview, "RR_TitaniumStomach_Title") * 1f;

            float baseDigestionRate = 3.0f;
            float platformDigestionMult = parent?.ParentHolder is RimRound.FatteningRig.Building_FatteningPlatform digPlat
                ? digPlat.GetDigestionRateMultiplier()
                : 1f;
            float blowoutDigestionMult = HasBlowoutAftermath(this.parent.AsPawn()) ? 1.25f : 1f;
            float dilutedAcidMult = GetDilutedAcidDigestionMultiplier(this.parent.AsPawn());

            return Mathf.Clamp(
                    (GlobalSettings.digestionRateMultiplier.threshold *
                    baseDigestionRate *
                    platformDigestionMult *
                    blowoutDigestionMult *
                    dilutedAcidMult *
                    (float)(this.parent.AsPawn().needs.food.FoodFallPerTickAssumingCategory(HungerCategory.Fed, true)) *
                    (1 + statBonuses.digestionRateMultiplier + gigaGurglingMult + digestionBeyondQuestionMult + titaniumStomachMultBonus) *
                    HungerDroneUtility.GetCurrentHungerMultiplierFromDrone(this.parent.AsPawn())) +
                    statBonuses.digestionRateFlatBonus,
                0,
                float.MaxValue);
        }

        public static float GetDilutedAcidDigestionMultiplier(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null)
                return 1f;

            HediffDef acidDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_DilutedAcid");
            if (acidDef == null)
                return 1f;

            Hediff h = pawn.health.hediffSet.GetFirstHediffOfDef(acidDef);
            if (h == null || h.Severity < 0.01f)
                return 1f;

            if (h.Severity >= 0.80f) return 0.64f;
            if (h.Severity >= 0.60f) return 0.71f;
            if (h.Severity >= 0.40f) return 0.78f;
            if (h.Severity >= 0.20f) return 0.85f;
            return 0.92f;
        }

        public static void ApplyDilutedAcid(Pawn pawn, float severityDelta, float maxSeverity = 1.0f)
        {
            if (pawn == null || pawn.Dead || pawn.health?.hediffSet == null || severityDelta <= 0f)
                return;

            HediffDef acidDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_DilutedAcid");
            if (acidDef == null)
                return;

            Hediff h = pawn.health.hediffSet.GetFirstHediffOfDef(acidDef);
            if (h == null)
            {
                h = HediffMaker.MakeHediff(acidDef, pawn);
                h.Severity = Mathf.Min(maxSeverity, severityDelta);
                pawn.health.AddHediff(h);
            }
            else if (h.Severity < maxSeverity)
            {
                h.Severity = Mathf.Min(maxSeverity, h.Severity + severityDelta);
            }
        }

        public static void FlushDilutedAcid(Pawn pawn, float amount)
        {
            if (pawn == null || pawn.Dead || pawn.health?.hediffSet == null || amount <= 0f)
                return;

            HediffDef acidDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_DilutedAcid");
            if (acidDef == null)
                return;

            Hediff h = pawn.health.hediffSet.GetFirstHediffOfDef(acidDef);
            if (h == null)
                return;

            h.Severity = Mathf.Max(0f, h.Severity - amount);
            if (h.Severity <= 0.005f)
                pawn.health.RemoveHediff(h);
        }

        public float WeightGainMultiplier
        {
            get
            {
                int apexAbsorbtionLevel = GetPerkLevel("RR_Apex_Absorption_Title");
                int wg4000Level = GetPerkLevel("RR_WeightGain4000_Title");
                int makesAllTheRulesLevel = GetPerkLevel("RR_MakesAllTheRules_Title");
                int heavyRevianLevel = GetPerkLevel("RR_HeavyRevian_Title");
                int thatLevel = GetPerkLevel("RR_That_Title");
                int inescapableInfinityLevel = GetPerkLevel("RR_InescapableInfinity_Title");
                int peakEvolutionLevel = GetPerkLevel("RR_PeakEvolution_Title");

                if (makesAllTheRulesLevel > 0)
                {
                    int tile = this.parent.Map?.Tile ?? this.parent.Tile;
                    if (tile >= 0)
                    {
                        Vector2 vector = Find.WorldGrid.LongLatOf(tile);

                        if (!(GenDate.HourFloat(Find.TickManager.TicksAbs, vector.x) is float time &&
                            (time >= 18.0 ||
                            time <= 6.0)))
                        {
                            makesAllTheRulesLevel = 0;
                        }
                    }
                    else
                    {
                        makesAllTheRulesLevel = 0;
                    }
                }

                float platformEfficiencyMult = parent?.ParentHolder is RimRound.FatteningRig.Building_FatteningPlatform effPlat
                    ? effPlat.GetConversionEfficiencyMultiplier()
                    : 1f;

                float caloriumReboundBonus = 0f;
                HediffDef drainedDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_CaloricallyDrained");
                if (drainedDef != null && this.parent.AsPawn()?.health?.hediffSet?.GetFirstHediffOfDef(drainedDef) is RimRound.Things.Hediff_CaloricallyDrained drained)
                    caloriumReboundBonus = drained.ReboundWeightGainBonus;

                return Mathf.Clamp(((1 + statBonuses.weightGainMultiplier) *
                        GlobalSettings.weightGainMultiplier.threshold *
                        (this.parent.AsPawn().gender == Gender.Female ?
                            GlobalSettings.weightGainMultiplierFemale.threshold :
                            GlobalSettings.weightGainMultiplierMale.threshold) +
                        (statBonuses.weightGainMultBonus +
                        caloriumReboundBonus +
                        0.1f * apexAbsorbtionLevel +
                        0.2f * wg4000Level +
                        0.5f * heavyRevianLevel +
                        1.0f * peakEvolutionLevel +
                        4.0f * makesAllTheRulesLevel +
                        2.0f * thatLevel +
                        5.0f * inescapableInfinityLevel)) * platformEfficiencyMult,
                    0, float.MaxValue);
            }
        }


        public float WeightLossMultiplier
        {
            get
            {
                int dietPlanLevel = GetPerkLevel("RR_Diet_Plan_Title");
                return Mathf.Clamp((1 + statBonuses.weightLossMultiplier) *
                        GlobalSettings.weightLossMultiplier.threshold *
                        (this.parent.AsPawn().gender == Gender.Female ?
                            GlobalSettings.weightLossMultiplierFemale.threshold :
                            GlobalSettings.weightLossMultiplierMale.threshold) +
                        (statBonuses.weightLossMultBonus +
                        0.2f * dietPlanLevel),
                    0, float.MaxValue);
            }
        }




        public float RemainingFullnessUntil(float limit)
        {
            return limit - CurrentFullness;
        }


        //Current actual fullness. Displayed as the bar
        private float currentFullness = 0.0f;

        // All orbs share this pawn's strain. Calculate recovery lazily, including time off-map.
        private int zenithStrain;
        private int lastZenithPulse;
        internal const int ZenithStrainLimit = 120;
        internal int ZenithStrain
        {
            get
            {
                int idleTicks = Find.TickManager.TicksGame - lastZenithPulse - RimRound.Things.Building_ZenithOrb.TickCheckInterval;
                return Mathf.Max(0, zenithStrain - Mathf.Max(0, idleTicks) / 30);
            }
        }

        internal void AddZenithStrain(int amount)
        {
            zenithStrain = Mathf.Min(ZenithStrainLimit, ZenithStrain + amount);
            lastZenithPulse = Find.TickManager.TicksGame;
        }

        // Environmental exposure is independent of the meal limits applied by FeedOther's setter patch.
        internal void AddExposureFullness(float liters)
        {
            if (liters > 0f)
                currentFullness += liters;
        }

        public float CurrentFullness
        {
            get
            {
                return currentFullness;
            }
            set
            {
                currentFullness = value;
            }
        }


        //-------------------
        public float debugSoftLimitDelta = 0;
        //In liters. represents threshold of stoach capacity. Initial value at pawn spawn.
        private float softLimitPersonal = defaultSoftLimit + Values.RandomFloat(softLimitVariation.x, softLimitVariation.y);
        public float SoftLimit => CalculateSoftLimit(null);

        internal float CalculateSoftLimit(string preview)
        {
            float blackHolePerkBonus = 50f * PreviewLevel(preview, "RR_BlackHole_Title");
            float oneMoreBitePerkBonus = 1f * PreviewLevel(preview, "RR_OneMoreBite_Title");
            float debugIncrease = debugSoftLimitDelta;

            return
                Mathf.Clamp(softLimitPersonal *
                (GlobalSettings.softLimitMuliplier.threshold *
                (1 + statBonuses.softLimitMultiplier)) +
                statBonuses.softLimitFlatBonus + blackHolePerkBonus + oneMoreBitePerkBonus + debugIncrease, 0, float.MaxValue);
        }

        public bool SetAboveHardLimit
        {
            get
            {
                return fullnessbar?.peaceForeverHeld ?? false;
            }
        }

        //How much more than the soft limit the Hard Limit is.
        private float hardLimitAdditionalPercentage = 0.3f;
        public float HardLimit => CalculateHardLimit(null);

        internal float CalculateHardLimit(string preview)
        {
            float limitBreakMultBonus = PreviewLevel(preview, "RR_LimitBreak_Title") * 0.1f;

            return CalculateSoftLimit(preview) *
                (1f +
                Mathf.Clamp(
                    hardLimitAdditionalPercentage *
                    ((1 + limitBreakMultBonus) *
                    (1 + statBonuses.hardLimitAdditionalPercentageMultiplier) *
                    GlobalSettings.hardLimitMuliplier.threshold +
                    statBonuses.hardLimitAdditionalPercentageMultBonus), 0.3f, 10)
                );
        }

        bool ShouldShowWeightGizmo()
        {
            List<object> selectedPawns = new List<object>();
            foreach (object o in Find.Selector.SelectedObjects)
            {
                if (o.AsPawn() is null)
                {
                    continue;
                }
                else
                {
                    selectedPawns.Add(o);
                }
            }

            if (selectedPawns.Count > 1)
                return false;
            else
                return true;
        }

        public Pair<float, float> GetRanges()
        {
            if (nutritionbar is null || fullnessbar is null)
                return new Pair<float, float>(-1, -1);

            switch (this.DietMode)
            {
                case DietMode.Nutrition:
                    return nutritionbar.GetRanges();
                case DietMode.Hybrid:
                    return new Pair<float, float>(
                        nutritionbar.GetRanges().First,
                        fullnessbar.GetRanges().First);
                case DietMode.Fullness:
                    return fullnessbar.GetRanges();
                case DietMode.Disabled:
                    return new Pair<float, float>(-1, -1);
                default:
                    Log.Error("WeightGizmo_ThingComp GetRanges() ran default case!");
                    return new Pair<float, float>(-1, -1);
            }
        }


        public void SetRangesByValue(float first, float second)
        {
            if (nutritionbar?.needFood == null || fullnessbar == null)
                return;
            float maxNutrition = nutritionbar.needFood.MaxLevel;
            float maxDisplayFullness = fullnessbar.DisplayLimit;
            switch (this.DietMode)
            {
                case DietMode.Nutrition:
                    if (maxNutrition > 0.0001f)
                        nutritionbar.SetRanges(first / maxNutrition, second / maxNutrition);
                    return;
                case DietMode.Hybrid:
                    if (maxNutrition > 0.0001f)
                        nutritionbar.SetRanges(first / maxNutrition, 0);
                    if (maxDisplayFullness > 0.0001f)
                        fullnessbar.SetRanges(second / maxDisplayFullness, 0);
                    return;
                case DietMode.Fullness:
                    if (maxDisplayFullness > 0.0001f)
                        fullnessbar.SetRanges(first / maxDisplayFullness, second / maxDisplayFullness);
                    return;
                case DietMode.Disabled:
                    return;
                default:
                    Log.Error("WeightGizmo_ThingComp SetRanges() ran default case!");
                    return;
            }

        }
        public void SetRangesByPercent(float first, float second)
        {
            switch (this.DietMode)
            {
                case DietMode.Nutrition:
                    if (nutritionbar != null)
                        nutritionbar.SetRanges(first, second);
                    return;
                case DietMode.Hybrid:
                    if (nutritionbar != null)
                        nutritionbar.SetRanges(first, 0);
                    if (fullnessbar != null)
                        fullnessbar.SetRanges(second, 0);
                    return;
                case DietMode.Fullness:
                    if (fullnessbar != null)
                        fullnessbar.SetRanges(first, second);
                    return;
                case DietMode.Disabled:
                    return;
                default:
                    Log.Error("WeightGizmo_ThingComp SetRanges() ran default case!");
                    return;
            }
        }


        //100% for fullness is hardlimit
        public void SetRangesPercent(float first, float second)
        {
            if (first > 1 || second > 1)
            {
                Log.Error("Inputs for SetRangesPercent must be less than or equal to 1!");
                return;
            }

            Need_Food foodNeed = parent.AsPawn()?.needs?.food;
            if (foodNeed == null || nutritionbar == null || fullnessbar == null)
                return;
            float maxNutrition = foodNeed.MaxLevel;
            float maxFullness = this.HardLimit;

            switch (this.DietMode)
            {
                case DietMode.Nutrition:
                    nutritionbar.SetRanges(first * maxNutrition, second * maxNutrition);
                    return;
                case DietMode.Hybrid:
                    nutritionbar.SetRanges(first * maxNutrition, 0);
                    fullnessbar.SetRanges(second * maxFullness, 0);
                    return;
                case DietMode.Fullness:
                    fullnessbar.SetRanges(first * maxFullness, second * maxFullness);
                    return;
                case DietMode.Disabled:
                    return;
                default:
                    Log.Error("WeightGizmo_ThingComp SetRanges() ran default case!");
                    return;
            }

        }

        public void UpdateDietBars()
        {
            if (nutritionbar != null)
                nutritionbar.UpdateBar(this.DietMode);
            if (fullnessbar != null)
                fullnessbar.UpdateBar(this.DietMode);
        }

        public float FullnessGainedMultiplier
        {
            get
            {
                return Mathf.Clamp(
                    GlobalSettings.fullnessMultiplier.threshold + statBonuses.fullnessGainedMultBonus, 0, 10);
            }
        }

        public float ConsumedNutrition
        {
            get => consumedNutrition;
            set
            {
                consumedNutrition = value;
                float threshold = GlobalSettings.nutritionPerPerkLevel.threshold;
                if (threshold > 0.0001f && consumedNutrition >= threshold * perkLevels.currentLevel)
                {
                    int currentLevel = Mathf.FloorToInt(consumedNutrition / threshold) + 1;
                    int levelsGained = currentLevel - perkLevels.currentLevel;

                    if (levelsGained < 0)
                        Log.Error("Error: Levels gained was negative.");

                    perkLevels.currentLevel = currentLevel;
                    perkLevels.availablePoints += levelsGained * GlobalSettings.levelsGainedPerLevel.threshold;
                }
            }
        }


        public float SloshDurationSeconds { get; set; }
        public float SloshStartTick { get; set; }


        private float consumedNutrition = 0;
        private int _perkLevelsToSpendForSaving = 0;
        private int _currentLevelForSaving = 0;

        public RimRoundStatBonuses statBonuses = new RimRoundStatBonuses();

        public Queue<WeightGainRequest> activeWeightGainRequests = new Queue<WeightGainRequest>();
        public Queue<WeightGainRequest> activeWeightLossRequests = new Queue<WeightGainRequest>();

        public PerkLevels perkLevels = new PerkLevels();

        public WeightGizmo weightGizmo;
        public WeightGizmo_FullnessBar fullnessbar;
        public WeightGizmo_NutritionBar nutritionbar;

        float cachedSliderVal1 = 0.30f;
        float cachedSliderVal2 = 0.90f;

        public const float defaultSoftLimit = 0.9f;
        public static Vector2 softLimitVariation = new Vector2(-0.10f, 0.50f);

        public const float defaultFullnessToNutritionRatio = 1f; //i.e. 0.5 Fullness for 1 nutrition is 0.5f

        private float cumulativeSeverityGained = 0;
        public float CumulativeSeverityKilosGained { get => cumulativeSeverityGained; set => cumulativeSeverityGained = value; }

        public const float severityUntilImmunity = 400;
        public const float immunitySeverityDecay = 0.5f;

        private int sloshAbilityCooldownUntilTick = 0;
        private int lastActiveDigestionTick = -10000;

        private Sustainer sloshSound;
        private Sustainer breathSound;
    }

    public class PerkLevels
    {
        public int currentLevel = 1;
        public int availablePoints = 0;
        public Dictionary<string, int> PerkToLevels;
    }

    internal sealed class SavedWeightRequest : IExposable
    {
        public SavedWeightRequest() { }
        public SavedWeightRequest(WeightGainRequest request) { Request = request; }

        public WeightGainRequest Request;

        public void ExposeData()
        {
            // Write invariant decimal text so a different locale cannot change the dose.
            string kilograms = Scribe.mode == LoadSaveMode.Saving
                ? Request.amountToGain.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                : null;
            Scribe_Values.Look(ref kilograms, "kilograms");
            if (Scribe.mode == LoadSaveMode.LoadingVars)
                float.TryParse(kilograms, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out Request.amountToGain);
            Scribe_Values.Look(ref Request.tickToApplyOn, "dueTick");
            Scribe_Values.Look(ref Request.duration, "duration");
            Scribe_Values.Look(ref Request.triggerMessages, "triggerMessages");
            Scribe_Values.Look(ref Request.useMultipliers, "useMultipliers", true);
        }
    }

    public struct WeightGainRequest
    {
        /// <param name="amountToGain">Amount of weight to gain in kilograms.</param>
        /// <param name="tickToApplyOn">Tick after which the request should be executed.</param>
        /// <param name="duration">Number of ticks for the weight to stay applied. If set to 0, weight gained is permanent.</param>
        /// <param name="triggerMessages">Whether weight gained from this should trigger the notifications at the top of the screen.</param>
        public WeightGainRequest(float amountToGain, int tickToApplyOn, int duration = 0, bool triggerMessages = false, bool useMultipliers = true)
        {
            this.amountToGain = amountToGain;
            this.tickToApplyOn = tickToApplyOn;
            this.duration = duration;
            this.triggerMessages = triggerMessages;
            this.useMultipliers = useMultipliers;
        }
        public float amountToGain;
        public int tickToApplyOn;
        public int duration;
        public bool triggerMessages;
        public bool useMultipliers;
    }

    public enum DietMode
    {
        Nutrition,
        Hybrid,
        Fullness,
        Disabled
    }
}
