using HarmonyLib;
using RimRound.Comps;
using RimRound.FeedingTube.Comps;
using RimRound.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace RimRound.FeedingTube
{
    [StaticConstructorOnStartup]
    public class Building_AutoFeeder : Building
    {
        int tickCheckInterval = 200;
        AutoFeederMode currentModeInternal = AutoFeederMode.off;
        AutoFeederMode CurrentMode 
        {
            get {
                return currentModeInternal;
            }
            set {
                currentModeInternal = value;
                UpdatePawnDrinkingSounds();
            }
        }

        private void UpdatePawnDrinkingSounds() {
            drinkingSustainer?.End();
            drinkingSustainer = null;

            if (CurrentMode == AutoFeederMode.off) 
            {
                return;
            }

            SoundDef sound = SoundUtility.GetSwallowSoundByWeightOpinionAndGender(CurrentPawn, CurrentMode);

            if (sound == null) 
            {
                return;
            }

            drinkingSustainer = sound.TrySpawnSustainer(SoundInfo.InMap(new TargetInfo(CurrentPawn)));
        }

        Pawn _currentPawn;
        public Pawn CurrentPawn 
        {
            get 
            {
                if (_currentPawn is null)
                    _currentPawn = forcedTarget.Pawn;

                return _currentPawn;
            }
            set 
            {
                _currentPawn = value;
            }
        }
        
        FullnessAndDietStats_ThingComp _cachedFNDComp = null;
        FullnessAndDietStats_ThingComp CachedFNDComp 
        {
            get 
            {
                if (_cachedFNDComp is null)
                    _cachedFNDComp = CurrentPawn?.TryGetComp<FullnessAndDietStats_ThingComp>();

                return _cachedFNDComp;
            }
            set 
            { 
                _cachedFNDComp = value; 
            }
        }
        
        LocalTargetInfo forcedTarget = LocalTargetInfo.Invalid;

        FoodNetTrader_ThingComp _foodTraderComp = null;
        FoodNetTrader_ThingComp FoodNetTrader 
        {
            get 
            {
                if (_foodTraderComp is null) 
                {
                    _foodTraderComp = this.TryGetComp<FoodNetTrader_ThingComp>();
                }

                return _foodTraderComp;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_TargetInfo.Look(ref forcedTarget, "autofeederForcedTarget");
            Scribe_Values.Look<AutoFeederMode>(ref currentModeInternal, "CurrentAutoFeederMode", AutoFeederMode.off);
        }


        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            base.Destroy(mode);
            HandleDestruction();
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            base.DeSpawn(mode);
            HandleDestruction();
        }

        public override void Discard(bool silentlyRemoveReferences = false)
        {
            base.Discard(silentlyRemoveReferences);
            HandleDestruction();
        }

        /// <summary>
        /// Unhooks the pawn and stops the sounds. Safe to call more than once and with
        /// nobody hooked up: Destroy, DeSpawn and Discard can all reach it for the same
        /// feeder, and an idle feeder has no pawn or fullness comp to clean up.
        /// </summary>
        private void HandleDestruction() 
        {
            onSound?.End();
            onSound = null;

            drinkingSustainer?.End();
            drinkingSustainer = null;

            Pawn pawn = _currentPawn ?? forcedTarget.Pawn;
            if (pawn != null && pawn.health?.hediffSet != null)
            {
                Hediff tube = pawn.health.hediffSet.hediffs.FirstOrDefault(h => h.def == Defs.HediffDefOf.RimRound_UsingFeedingTube);
                if (tube != null)
                    pawn.health.RemoveHediff(tube);
            }

            FullnessAndDietStats_ThingComp fnd = _cachedFNDComp ?? pawn?.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (fnd != null)
            {
                fnd.SloshDurationSeconds = 60;
                fnd.SloshStartTick = Find.TickManager.TicksAbs;
                fnd.IsConnectedToFeedingMachine = false;
            }

            _currentPawn = null;
            _cachedFNDComp = null;
            forcedTarget = LocalTargetInfo.Invalid;
            currentModeInternal = AutoFeederMode.off;
        }

        const float HoseRange = 9f;

        /// <summary>Why the hooked-up pawn can't stay on the tube, or null if they can.</summary>
        string DisconnectReason(Pawn pawn)
        {
            if (pawn.Dead || pawn.Destroyed)
                return "died";
            if (!pawn.Spawned || pawn.Map != Map)
                return "was taken away";
            if (!pawn.InBed())
                return "left bed";
            if (!pawn.Position.InHorDistOf(Position, HoseRange))
                return "is out of the hose's reach";
            return null;
        }


        protected override void Tick()
        {
            base.Tick();
            if (forcedTarget.IsValid && CurrentPawn != null && CurrentPawn.IsHashIntervalTick(tickCheckInterval))
            {
                // unhook anyone who can't stay on the tube instead of feeding them across the map
                string reason = DisconnectReason(CurrentPawn);
                if (reason != null)
                {
                    Messages.Message($"The feeding tube came loose: {CurrentPawn.LabelShort} {reason}.", new LookTargets(this), MessageTypeDefOf.NeutralEvent, historical: false);
                    HandleDestruction();
                    return;
                }

                if (FoodNetTrader == null || !FoodNetTrader.CanBeOn)
                {
                    if (FoodNetTrader != null)
                        FoodNetTrader.IsOn = false;
                    onSound?.End();
                    onSound = null;
                    drinkingSustainer?.End();
                    drinkingSustainer = null;
                    return;
                }
                FoodNetTrader.IsOn = true;

                if (onSound == null)
                {
                    onSound = RimRound.Defs.SoundDefOf.RR_FeedingTube_On.TrySpawnSustainer(SoundInfo.InMap(new TargetInfo(this)));
                }

                if (drinkingSustainer == null)
                {
                    UpdatePawnDrinkingSounds();
                }

                if (CurrentPawn.needs?.food == null || CachedFNDComp == null)
                    return;

                float currentNutritionPercent = CurrentPawn.needs.food.CurLevelPercentage;
                switch (CurrentMode)
                {
                    case AutoFeederMode.off:
                        break;
                    case AutoFeederMode.lose:
                        if (currentNutritionPercent <= CurrentPawn.needs.food.PercentageThreshUrgentlyHungry)
                            FillPawnNutritionTo(CachedFNDComp, CurrentPawn.needs.food.PercentageThreshHungry);
                        break;
                    case AutoFeederMode.maintain:
                        if (currentNutritionPercent <= CurrentPawn.needs.food.PercentageThreshHungry)
                            FillPawnNutritionTo(CachedFNDComp, 0.8f);
                        break;
                    case AutoFeederMode.gain:
                        FillPawnStomachTo(CachedFNDComp, 0.9f);
                        break;
                    case AutoFeederMode.maxgain:
                        FillPawnStomachToHardLimit(CachedFNDComp);
                        break;
                }
            }
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);
            if (forcedTarget != LocalTargetInfo.Invalid)
            {
                DrawFeedingTubeFromDeviceToPawn();
            }
        }


        public override void DrawExtraSelectionOverlays()
        {
            base.DrawExtraSelectionOverlays();
            GenDraw.DrawRadiusRing(base.Position, HoseRange);

            if (forcedTarget.IsValid) 
            {
                Vector3 targetLocation = forcedTarget.Thing != null ? forcedTarget.Thing.TrueCenter() : forcedTarget.CenterVector3;

                Vector3 autoFeederCenter = this.TrueCenter();
                targetLocation.y = AltitudeLayer.MetaOverlays.AltitudeFor();
                autoFeederCenter.y = targetLocation.y;

                GenDraw.DrawLineBetween(autoFeederCenter, targetLocation, Building_TurretGun.ForcedTargetLineMat, 0.2f);
            }
        }


        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
            { 
                yield return gizmo;
            }

            if (forcedTarget == LocalTargetInfo.Invalid)
                yield return GetStartActionGizmo();
            else
                yield return GetStopActionGizmo();

            yield return GetModeSwitchGizmo();
        }

        private void DrawFeedingTubeFromDeviceToPawn()
        {
            Vector3 autoFeederHoseAttachmentPoint = GetAutoFeederLocationVector();
            Vector3 targetPosition = GetPawnHoseEndpoint(forcedTarget.Pawn);

            GenDraw.DrawLineBetween(autoFeederHoseAttachmentPoint, targetPosition, feedingTubeMat, 0.2f);
        }

        delegate Vector3 GetRenderedBodyPosition(PawnRenderer renderer, Vector3 drawLoc, PawnPosture posture, out bool showBody);
        static readonly GetRenderedBodyPosition BodyPosition = AccessTools.Method(typeof(PawnRenderer), "GetBodyPos",
            new[] { typeof(Vector3), typeof(PawnPosture), typeof(bool).MakeByRefType() }) is System.Reflection.MethodInfo method
                ? AccessTools.MethodDelegate<GetRenderedBodyPosition>(method)
                : null;
        static readonly System.Reflection.FieldInfo BodyAttachPoints = AccessTools.Field(typeof(BodyTypeDef), "attachPoints");
        static readonly Dictionary<BodyTypeDef, Vector3?> BellyOffsets = new Dictionary<BodyTypeDef, Vector3?>();

        // CableConnection3 is the feeder anchor on the pilot body defs.
        static Vector3? BellyOffset(BodyTypeDef bodyType)
        {
            if (bodyType == null || BodyAttachPoints == null)
                return null;
            if (BellyOffsets.TryGetValue(bodyType, out Vector3? offset))
                return offset;

            if (BodyAttachPoints.GetValue(bodyType) is System.Collections.IList points)
            {
                foreach (object point in points)
                {
                    if (point != null && AccessTools.Field(point.GetType(), "type")?.GetValue(point)?.ToString() == "CableConnection3"
                        && AccessTools.Field(point.GetType(), "offset")?.GetValue(point) is Vector3 anchor)
                    {
                        offset = anchor;
                        break;
                    }
                }
            }
            BellyOffsets.Add(bodyType, offset);
            return offset;
        }

        public static Vector3 GetPawnHoseEndpoint(Pawn pawn)
        {
            Vector3 target = pawn.TrueCenter();
            var renderer = pawn.Drawer?.renderer;
            if (renderer != null && BodyPosition != null && pawn.CurrentBed() != null
                && BellyOffset(pawn.story?.bodyType) is Vector3 offset)
            {
                target = BodyPosition(renderer, pawn.DrawPos, pawn.GetPosture(), out _);
                target += Quaternion.AngleAxis(renderer.BodyAngle(default), Vector3.up) * offset;
            }
            else
            {
                target.z -= 0.2f;
            }
            target.y = AltitudeLayer.MetaOverlays.AltitudeFor();
            return target;
        }

        public virtual Vector3 GetAutoFeederLocationVector()
        {
            Vector3 autoFeederHoseAttachPoint = this.TrueCenter();

            autoFeederHoseAttachPoint.y = AltitudeLayer.MetaOverlays.AltitudeFor();

            autoFeederHoseAttachPoint.x = autoFeederHoseAttachPoint.x + -0.11f;
            autoFeederHoseAttachPoint.z = autoFeederHoseAttachPoint.z + 0.36f;

            return autoFeederHoseAttachPoint;
        }


        protected virtual float DilutedAcidPerLiter => 0.045f;
        protected virtual float DilutedAcidMaxSeverity => 1.0f;

        private void FillPawnStomachTo(FullnessAndDietStats_ThingComp pawnFNDComp, float percentToFillTo) 
        {
            if (pawnFNDComp == null || FoodNetTrader?.FoodNet == null)
                return;

            float currentFullness = pawnFNDComp.CurrentFullness;
            float targetFullnessVolume = pawnFNDComp.SoftLimit * percentToFillTo;

            if (currentFullness >= targetFullnessVolume)
                return;

            float fullnessToAdd = targetFullnessVolume - currentFullness;
            FoodNet net = FoodNetTrader.FoodNet;
            float netNutritionDensity = net.FullnessToNutritionRatio;
            if (netNutritionDensity <= 0.0001f || net.Stored <= RimRound.FeedingTube.Utilities.FeedingTubeUtility.MinRQ)
                return;

            float toTransfer = Mathf.Min(fullnessToAdd, net.Stored);
            if (toTransfer <= RimRound.FeedingTube.Utilities.FeedingTubeUtility.MinRQ)
                return;

            float drained = toTransfer - net.Drain(toTransfer);
            if (drained > 0f)
            {
                pawnFNDComp.UpdateRatio(drained / netNutritionDensity, netNutritionDensity);
                pawnFNDComp.CurrentFullness = currentFullness + drained;

                // Continuous tube feeding dilutes gastric acid (distilled concentrate & spacer dispensers reduce this).
                float modeScale = (CurrentMode == AutoFeederMode.gain || CurrentMode == AutoFeederMode.maxgain) ? 1.0f : 0.35f;
                float waterFactor = Mathf.Clamp(netNutritionDensity, 0.25f, 1.25f);
                float acidDelta = drained * DilutedAcidPerLiter * modeScale * waterFactor;
                if (acidDelta > 0.001f)
                    FullnessAndDietStats_ThingComp.ApplyDilutedAcid(CurrentPawn, acidDelta, DilutedAcidMaxSeverity);
            }
        }

        private void FillPawnStomachToHardLimit(FullnessAndDietStats_ThingComp pawnFNDComp)
        {
            if (pawnFNDComp == null)
                return;

            float hardlimit = pawnFNDComp.HardLimit;
            float softlimit = pawnFNDComp.SoftLimit;
            if (softlimit <= 0.0001f)
                return;

            FillPawnStomachTo(pawnFNDComp, (hardlimit / softlimit) - Values.MinRQ);
        }

        private void FillPawnNutritionTo(FullnessAndDietStats_ThingComp pawnFNDComp, float percentToFillTo) 
        {
            Pawn pawn = pawnFNDComp?.parent.AsPawn();
            if (pawn?.needs?.food == null || pawn.needs.food.MaxLevel <= 0f || pawnFNDComp.SoftLimit <= 0.0001f || FoodNetTrader?.FoodNet == null)
                return;

            float nutritionCurrentPercentage = pawn.needs.food.CurLevelPercentage;
            if (percentToFillTo <= nutritionCurrentPercentage)
                return;

            float ftnRatio = pawnFNDComp.CurrentFullnessToNutritionRatio > 0.0001f
                ? pawnFNDComp.CurrentFullnessToNutritionRatio
                : FullnessAndDietStats_ThingComp.defaultFullnessToNutritionRatio;
            float currentNutritionBeingDigested = pawnFNDComp.CurrentFullness / ftnRatio;
            float currentNutritionBeingDigestedAsPercentOfNutrition = currentNutritionBeingDigested / pawn.needs.food.MaxLevel;

            float percentageToAdd = percentToFillTo - (nutritionCurrentPercentage + currentNutritionBeingDigestedAsPercentOfNutrition);
            if (percentageToAdd <= 0f)
                return;

            float currentFoodNetDensity = FoodNetTrader.FoodNet.FullnessToNutritionRatio;
            if (currentFoodNetDensity <= 0.0001f)
                return;

            float rawNutritionToAdd = percentageToAdd * pawn.needs.food.MaxLevel;
            float fullnessToAdd = rawNutritionToAdd * currentFoodNetDensity;
            float currentFullness = pawnFNDComp.CurrentFullness;

            float fullnessPercent = (currentFullness + fullnessToAdd) / pawnFNDComp.SoftLimit;
            if (fullnessPercent > 1f)
                fullnessPercent = 1f;

            FillPawnStomachTo(pawnFNDComp, fullnessPercent);
        }



        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder(base.GetInspectString());
            if (FoodNetworkAccess.UsingV2Network)
            {
                if (forcedTarget.IsValid && CurrentPawn != null)
                {
                    float acidMult = FullnessAndDietStats_ThingComp.GetDilutedAcidDigestionMultiplier(CurrentPawn);
                    if (acidMult < 0.99f)
                    {
                        if (sb.Length > 0) sb.AppendLine();
                        sb.Append($"Acid dilution: {Mathf.RoundToInt((1f - acidMult) * 100f)}% slower digestion");
                    }
                }
                return sb.ToString().TrimEndNewlines();
            }

            if (sb.Length > 0) sb.AppendLine();

            string modeLabel = GetModeLabel(CurrentMode);
            if (forcedTarget.IsValid && CurrentPawn != null)
            {
                float acidMult = FullnessAndDietStats_ThingComp.GetDilutedAcidDigestionMultiplier(CurrentPawn);
                string acidNote = acidMult < 0.99f ? $" | Acid dilution: {Mathf.RoundToInt((1f - acidMult) * 100f)}% slower digestion" : "";
                sb.Append($"Target: {CurrentPawn.LabelShortCap} | Mode: {modeLabel}{acidNote}");
            }
            else
            {
                sb.Append($"Target: None | Mode: {modeLabel}");
            }

            if (FoodNetTrader?.FoodNet != null)
            {
                FoodNet net = FoodNetTrader.FoodNet;
                sb.AppendLine();
                sb.Append($"Connected slurry: {net.Stored:F1}L / {net.StorageCapacity:F0}L ({net.NutritionToFullnessRatio:F1}x density)");
            }
            return sb.ToString().TrimEndNewlines();
        }

        private static string GetModeLabel(AutoFeederMode mode)
        {
            switch (mode)
            {
                case AutoFeederMode.lose: return "FeedingTubeModeLabel_lose".Translate();
                case AutoFeederMode.maintain: return "FeedingTubeModeLabel_maintain".Translate();
                case AutoFeederMode.gain: return "FeedingTubeModeLabel_gain".Translate();
                case AutoFeederMode.maxgain: return "FeedingTubeModeLabel_maxgain".Translate();
                default: return "FeedingTubeModeLabel_off".Translate();
            }
        }

        private static string GetModeDesc(AutoFeederMode mode)
        {
            switch (mode)
            {
                case AutoFeederMode.lose: return "FeedingTubeModeLabel_loseDesc".Translate();
                case AutoFeederMode.maintain: return "FeedingTubeModeLabel_maintainDesc".Translate();
                case AutoFeederMode.gain: return "FeedingTubeModeLabel_gainDesc".Translate();
                case AutoFeederMode.maxgain: return "FeedingTubeModeLabel_maxgainDesc".Translate();
                default: return "FeedingTubeModeLabel_offDesc".Translate();
            }
        }

        private static Texture2D GetModeIcon(AutoFeederMode mode)
        {
            switch (mode)
            {
                case AutoFeederMode.lose: return loseIcon;
                case AutoFeederMode.maintain: return maintainIcon;
                case AutoFeederMode.gain: return gainIcon;
                case AutoFeederMode.maxgain: return forceGainIcon;
                default: return offIcon;
            }
        }

        Command_Action GetModeSwitchGizmo()
        {
            return new Command_Action
            {
                defaultLabel = GetModeLabel(CurrentMode),
                defaultDesc = GetModeDesc(CurrentMode) + "\n\nLeft-click to cycle mode. Right-click to pick directly.",
                icon = GetModeIcon(CurrentMode),
                action = () =>
                {
                    if (Event.current?.button == 1)
                    {
                        List<FloatMenuOption> opts = new List<FloatMenuOption>();
                        foreach (AutoFeederMode m in Enum.GetValues(typeof(AutoFeederMode)))
                        {
                            AutoFeederMode captured = m;
                            opts.Add(new FloatMenuOption(GetModeLabel(captured), () =>
                            {
                                CurrentMode = captured;
                                SoundDefOf.Tick_Low.PlayOneShotOnCamera(null);
                            }));
                        }
                        Find.WindowStack.Add(new FloatMenu(opts));
                    }
                    else
                    {
                        CurrentMode = (AutoFeederMode)(((int)CurrentMode + 1) % 5);
                        SoundDefOf.Tick_Low.PlayOneShotOnCamera(null);
                    }
                }
            };
        }

        Command_Action GetStartActionGizmo() 
        {
            Command_Action command_Action = new Command_Action();
            command_Action.defaultLabel = "FeedingTube_TargetPawn".Translate();
            command_Action.defaultDesc = "FeedingTube_TargetPawnDesc".Translate();
            command_Action.icon = Defs.ThingDefOf.RR_FeedingTubeFluid?.uiIcon ?? BaseContent.BadTex;
            command_Action.action = delegate ()
            {
                this.BeginTargeting();
                SoundDefOf.Tick_Low.PlayOneShotOnCamera(null);
            };

            return command_Action;
        }

        static readonly CachedTexture HaltFeedingIcon = new CachedTexture("UI/Commands/Halt");

        Command_Action GetStopActionGizmo() 
        {
            Command_Action command_Action = new Command_Action();
            command_Action.defaultLabel = "FeedingTube_StopFeedingLabel".Translate();
            command_Action.defaultDesc = "FeedingTube_StopFeedingDesc".Translate();
            command_Action.icon = HaltFeedingIcon.Texture;
            command_Action.action = delegate ()
            {
                ResetForcedTarget();
                
                SoundDefOf.Tick_Low.PlayOneShotOnCamera(null);
            };

            return command_Action;
        }

        private bool ValidateTarget(LocalTargetInfo target)
        {
            if (target.Pawn is null || target.Pawn.Dead || target.Pawn.TryGetComp<FullnessAndDietStats_ThingComp>() is null)
            {
                return false;
            }
            return true;
        }

        private void BeginTargeting()
        {
            Find.Targeter.BeginTargeting(this.TargetingParams,
                delegate (LocalTargetInfo t) //action
                    {
                        if (!this.ValidateTarget(t))
                        {
                            this.BeginTargeting();
                            return;
                        }
                        var fnd = t.Pawn.TryGetComp<FullnessAndDietStats_ThingComp>();
                        if (fnd == null)
                            return;

                        this.CurrentPawn = t.Pawn;
                        this.CachedFNDComp = fnd;
                        this.CurrentPawn.health?.AddHediff(Defs.HediffDefOf.RimRound_UsingFeedingTube);
                        forcedTarget = t;
                        
                        if (onSound == null)
                        {
                            onSound = RimRound.Defs.SoundDefOf.RR_FeedingTube_On.TrySpawnSustainer(SoundInfo.InMap(new TargetInfo(this)));
                        }
                        SoundDefOf.Tick_High.PlayOneShotOnCamera(null);

                        fnd.IsConnectedToFeedingMachine = true;
                        fnd.SloshDurationSeconds = 0;
                        fnd.SloshStartTick = 0;

                        return;
                    },
                delegate (LocalTargetInfo t) //highlight action
                    {
                        if (t.Pawn != null)
                        {
                            GenDraw.DrawTargetHighlight(t);
                            return;
                        }
                    },
                delegate (LocalTargetInfo t) //validator
                    {
                        if (t.Pawn is null || !t.Pawn.RaceProps.Humanlike || !t.Pawn.InBed())
                            return false;
                        if (!t.Pawn.Position.InHorDistOf(Position, HoseRange))
                            return false;

                        return true;
                    }, 
                null, //Caster
                null, // Action when finished
                Defs.ThingDefOf.RR_FeedingTubeFluid.uiIcon, //Icon
                false); //play sound on action
        }

        private TargetingParameters TargetingParams
        {
            get
            {
                return new TargetingParameters
                {
                    canTargetPawns = true,
                    canTargetLocations = false
                };
            }
        }

        private void ResetForcedTarget()
        {
            HandleDestruction();
        }


        private Sustainer onSound;
        private Sustainer drinkingSustainer;

        private static readonly Material feedingTubeMat = MaterialPool.MatFrom("Things/Building/Production/FeedingTubePipeThickMat", ShaderDatabase.Transparent, Color.white);
        private static readonly Texture2D offIcon = ContentFinder<Texture2D>.Get("UI/AutoFeeder/Modes/Off", true);
        private static readonly Texture2D loseIcon = ContentFinder<Texture2D>.Get("UI/AutoFeeder/Modes/Lose", true);
        private static readonly Texture2D maintainIcon = ContentFinder<Texture2D>.Get("UI/AutoFeeder/Modes/Maintain", true);
        private static readonly Texture2D gainIcon = ContentFinder<Texture2D>.Get("UI/AutoFeeder/Modes/Gain", true);
        private static readonly Texture2D forceGainIcon = ContentFinder<Texture2D>.Get("UI/AutoFeeder/Modes/ForceGain", true);

    }



    public enum AutoFeederMode 
    {
        off,
        lose,
        maintain,
        gain,
        maxgain,
    }
}
