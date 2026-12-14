using RimRound.ComplexLogistics;
using RimRound.Comps;
using RimRound.FatteningRig;
using RimRound.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace RimRound.Things
{
    public enum ZenithFluxTier : byte
    {
        None = 0,
        GluttoniumFlux = 1,
        VoidFlux = 2
    }

    [StaticConstructorOnStartup]
    public class Building_ZenithOrb : Building
    {
        internal const int TickCheckInterval = 120;
        private const int StrainLimit = FullnessAndDietStats_ThingComp.ZenithStrainLimit;
        private const int WarningThreshold = StrainLimit * 3 / 4;
        private const float BaseCellRadius = 20f;
        private const float FluxCellRadius = 28f;
        private const float VoidFluxCellRadius = 34f;
        private const float FluxCostPerPulse = 2.0f;
        private const float VoidFluxCostPerPulse = 1.8f;

        private static readonly Material BeamBaseMat = MaterialPool.MatFrom(GenDraw.LineTexPath, ShaderDatabase.Transparent, new Color(0.95f, 0.52f, 0.86f, 0.78f));
        private static readonly Material BeamFluxMat = MaterialPool.MatFrom(GenDraw.LineTexPath, ShaderDatabase.Transparent, new Color(0.38f, 0.96f, 0.45f, 0.85f));
        private static readonly Material BeamVoidMat = MaterialPool.MatFrom(GenDraw.LineTexPath, ShaderDatabase.Transparent, new Color(0.76f, 0.30f, 0.98f, 0.90f));

        public bool fluxAmplificationEnabled = true;

        private Pawn _currentPawn;
        public Pawn CurrentPawn
        {
            get
            {
                if (_currentPawn is null && forcedTarget.IsValid)
                    _currentPawn = forcedTarget.Pawn;

                return _currentPawn;
            }
            set => _currentPawn = value;
        }

        private FullnessAndDietStats_ThingComp _cachedFNDComp;
        private CompPowerTrader _cachedPowerTrader;
        private CompFlickable _cachedFlickable;
        private PipeSystem.CompResource _fluxPipeComp;
        private PipeSystem.CompResource _voidFluxPipeComp;

        private LocalTargetInfo forcedTarget = LocalTargetInfo.Invalid;
        private ZenithFluxTier activeFluxTier = ZenithFluxTier.None;
        private int pulsesSinceDataLog = 0;

        private CompPowerTrader CachedPowerTrader => _cachedPowerTrader ?? (_cachedPowerTrader = this.TryGetComp<CompPowerTrader>());
        private CompFlickable CachedFlickable => _cachedFlickable ?? (_cachedFlickable = this.TryGetComp<CompFlickable>());

        private FullnessAndDietStats_ThingComp CachedFNDComp
        {
            get
            {
                if (_cachedFNDComp is null && CurrentPawn != null)
                    _cachedFNDComp = CurrentPawn.TryGetComp<FullnessAndDietStats_ThingComp>();

                return _cachedFNDComp;
            }
            set => _cachedFNDComp = value;
        }

        private bool PoweredAndOn =>
            Spawned && Map != null
            && (CachedPowerTrader == null || CachedPowerTrader.PowerOn)
            && (CachedFlickable == null || CachedFlickable.SwitchIsOn);

        public float EffectiveRadius
        {
            get
            {
                ZenithFluxTier previewTier = activeFluxTier != ZenithFluxTier.None ? activeFluxTier : DetectAvailableFluxTier();
                switch (previewTier)
                {
                    case ZenithFluxTier.VoidFlux: return VoidFluxCellRadius;
                    case ZenithFluxTier.GluttoniumFlux: return FluxCellRadius;
                    default: return BaseCellRadius;
                }
            }
        }

        private ZenithFluxTier DetectAvailableFluxTier()
        {
            if (!fluxAmplificationEnabled)
                return ZenithFluxTier.None;

            if (ModsConfig.AnomalyActive && _voidFluxPipeComp?.PipeNet != null && _voidFluxPipeComp.PipeNet.Stored >= VoidFluxCostPerPulse)
                return ZenithFluxTier.VoidFlux;

            if (_fluxPipeComp?.PipeNet != null && _fluxPipeComp.PipeNet.Stored >= FluxCostPerPulse)
                return ZenithFluxTier.GluttoniumFlux;

            return ZenithFluxTier.None;
        }

        private ZenithFluxTier ConsumeFluxForPulse()
        {
            if (!fluxAmplificationEnabled)
                return ZenithFluxTier.None;

            if (ModsConfig.AnomalyActive && _voidFluxPipeComp?.PipeNet != null && _voidFluxPipeComp.PipeNet.Stored >= VoidFluxCostPerPulse)
            {
                _voidFluxPipeComp.PipeNet.DrawAmongStorage(VoidFluxCostPerPulse, out float drawn, null);
                if (drawn >= VoidFluxCostPerPulse * 0.5f)
                    return ZenithFluxTier.VoidFlux;
            }

            if (_fluxPipeComp?.PipeNet != null && _fluxPipeComp.PipeNet.Stored >= FluxCostPerPulse)
            {
                _fluxPipeComp.PipeNet.DrawAmongStorage(FluxCostPerPulse, out float drawn, null);
                if (drawn >= FluxCostPerPulse * 0.5f)
                    return ZenithFluxTier.GluttoniumFlux;
            }

            return ZenithFluxTier.None;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_TargetInfo.Look(ref forcedTarget, "forcedTarget");
            Scribe_Values.Look(ref fluxAmplificationEnabled, "rrZenithFluxAmp", true);
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            _fluxPipeComp = FluxLogisticsUtility.GetPipeComp(this, FluxLogisticsUtility.FluxNetDefName);
            _voidFluxPipeComp = FluxLogisticsUtility.GetPipeComp(this, FluxLogisticsUtility.VoidFluxNetDefName);

            if (forcedTarget.IsValid && forcedTarget.Pawn != null && !forcedTarget.Pawn.Dead)
                onSustainer = SpawnOnSustainer();
            else
                offSustainer = SpawnOffSustainer();
        }

        private void CleanupSustainers()
        {
            onSustainer?.End();
            offSustainer?.End();
            onSustainer = null;
            offSustainer = null;
        }

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            base.Destroy(mode);
            CleanupSustainers();
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            base.DeSpawn(mode);
            CleanupSustainers();
        }

        public override void Discard(bool silentlyRemoveReferences = false)
        {
            base.Discard(silentlyRemoveReferences);
            CleanupSustainers();
        }

        private static bool CanOverload(Pawn pawn) =>
            GlobalSettings.burstingEnabled && !BurstPoint.CannotBurst(pawn);

        private void ApplyOrbStrain(Pawn target)
        {
            if (!CanOverload(target))
                return;

            int before = CachedFNDComp.ZenithStrain;
            int strain = activeFluxTier == ZenithFluxTier.VoidFlux ? 5
                : activeFluxTier == ZenithFluxTier.GluttoniumFlux ? 4 : 3;
            CachedFNDComp.AddZenithStrain(strain);
            if (CachedFNDComp.ZenithStrain >= StrainLimit)
            {
                if (target.Spawned)
                    MeldBurstUtility.BeginBurst(target, $"{target.LabelShort} bursts under sustained Zenith Orb exposure!");
                else
                    Messages.Message($"Zenith Orb disconnected. {target.LabelShort} reached maximum strain in containment.", this, MessageTypeDefOf.NegativeEvent);
                ResetForcedTarget();
            }
            else if (before < WarningThreshold && CachedFNDComp.ZenithStrain >= WarningThreshold)
            {
                Messages.Message($"{target.LabelShort} is at critical Zenith Orb strain. Stop all beams on this pawn to prevent bursting!",
                    new LookTargets(this, target), MessageTypeDefOf.ThreatBig);
            }
        }

        protected override void Tick()
        {
            base.Tick();

            if (!forcedTarget.IsValid)
            {
                activeFluxTier = ZenithFluxTier.None;
                return;
            }

            Pawn target = CurrentPawn;
            if (target == null || target.Dead || target.Destroyed || target.MapHeld != Map
                || target.health.hediffSet.HasHediff(Defs.HediffDefOf.RR_Bursting))
            {
                ResetForcedTarget();
                return;
            }

            if (!this.IsHashIntervalTick(TickCheckInterval))
                return;

            if (!PoweredAndOn || CachedFNDComp == null || CachedFNDComp.Disabled)
            {
                activeFluxTier = ZenithFluxTier.None;
                return;
            }

            IntVec3 targetPos = target.PositionHeld;
            if (!targetPos.IsValid)
                return;

            ZenithFluxTier availableTier = DetectAvailableFluxTier();
            float checkRadius = availableTier == ZenithFluxTier.VoidFlux ? VoidFluxCellRadius
                : (availableTier == ZenithFluxTier.GluttoniumFlux ? FluxCellRadius : BaseCellRadius);

            if (!Position.InHorDistOf(targetPos, checkRadius))
            {
                activeFluxTier = ZenithFluxTier.None;
                return;
            }

            activeFluxTier = ConsumeFluxForPulse();

            float kilos = activeFluxTier == ZenithFluxTier.VoidFlux ? 100f
                : (activeFluxTier == ZenithFluxTier.GluttoniumFlux ? 75f : 50f);

            CachedFNDComp.activeWeightGainRequests.Enqueue(new WeightGainRequest(kilos, Find.TickManager.TicksGame + 10, 0, false));

            // Flux Conduit Amplification: psychic Flux wave around the attuned target + subtle visual fleck!
            if (activeFluxTier != ZenithFluxTier.None)
            {
                bool isVoid = activeFluxTier == ZenithFluxTier.VoidFlux;
                FluxLogisticsUtility.ApplyFluxDose(target, isVoid ? 0.045f : 0.035f, gasPressureDose: 0f, isVoidFlux: isVoid);

                float splashRadius = isVoid ? 6.0f : 4.5f;
                float splashKilos = isVoid ? 10f : 6f;
                float splashFlux = isVoid ? 0.020f : 0.015f;

                IReadOnlyList<Pawn> allPawns = Map.mapPawns.AllPawnsSpawned;
                for (int i = 0; i < allPawns.Count; i++)
                {
                    Pawn p = allPawns[i];
                    if (p == null || p == target || p.Dead || !p.RaceProps.Humanlike)
                        continue;
                    if (!p.Position.InHorDistOf(targetPos, splashRadius))
                        continue;

                    if (p.TryGetComp<FullnessAndDietStats_ThingComp>() is FullnessAndDietStats_ThingComp otherFnd && !otherFnd.Disabled)
                        otherFnd.activeWeightGainRequests.Enqueue(new WeightGainRequest(splashKilos, Find.TickManager.TicksGame + 15, 0, false));

                    FluxLogisticsUtility.ApplyFluxDose(p, splashFlux, gasPressureDose: 0f, isVoidFlux: isVoid);
                }

                Color puffColor = isVoid ? new Color(0.75f, 0.25f, 0.92f, 0.55f) : new Color(0.35f, 0.94f, 0.42f, 0.55f);
                FleckMaker.ThrowDustPuffThick(targetPos.ToVector3Shifted(), Map, 1.3f, puffColor);
            }
            else
            {
                FleckMaker.ThrowDustPuffThick(targetPos.ToVector3Shifted(), Map, 0.9f, new Color(0.95f, 0.55f, 0.85f, 0.42f));
            }

            // Modest Metabolic Data synergy (every 5 pulses = 10s) when a colony Metabolic Control Console is online.
            pulsesSinceDataLog++;
            if (pulsesSinceDataLog >= 5)
            {
                pulsesSinceDataLog = 0;
                Building_MetabolicConsole console = Building_MetabolicConsole.FindBestOnlineConsole(Map);
                if (console != null && GameComponent_IFPResearch.Instance != null)
                {
                    float dataPerBatch = activeFluxTier == ZenithFluxTier.VoidFlux ? 0.55f
                        : (activeFluxTier == ZenithFluxTier.GluttoniumFlux ? 0.38f : 0.18f);
                    GameComponent_IFPResearch.Instance.AddData(dataPerBatch, null, notify: false);
                }
            }
            ApplyOrbStrain(target);
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);
            if (forcedTarget.IsValid && PoweredAndOn)
                DrawEffects();
        }

        public override void DrawExtraSelectionOverlays()
        {
            base.DrawExtraSelectionOverlays();
            GenDraw.DrawRadiusRing(base.Position, EffectiveRadius);

            if (forcedTarget.IsValid && forcedTarget.Pawn != null && forcedTarget.Pawn.MapHeld == Map)
            {
                Vector3 targetLocation = forcedTarget.Pawn.PositionHeld.ToVector3Shifted();
                Vector3 zenithOrbCenter = this.TrueCenter();
                targetLocation.y = AltitudeLayer.MetaOverlays.AltitudeFor();
                zenithOrbCenter.y = targetLocation.y;

                GenDraw.DrawLineBetween(zenithOrbCenter, targetLocation);
            }
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
                yield return gizmo;

            if (!forcedTarget.IsValid)
                yield return GetStartActionGizmo();
            else
                yield return GetStopActionGizmo();

            yield return new Command_Toggle
            {
                defaultLabel = fluxAmplificationEnabled ? "Flux Amp: ON" : "Flux Amp: OFF",
                defaultDesc = "When plumbed into Gluttonium Flux (or Bioferrite Void-Flux) conduits, draws pressurized Flux to extend range (28 / 34 cells), boost mass projection (+50% / +100%), emit a psychic fattening resonance wave around the target, and boost passive Metabolic Data synergy.",
                icon = Utilities.Resources.FILL_STOMACH_ICON,
                isActive = () => fluxAmplificationEnabled,
                toggleAction = () =>
                {
                    fluxAmplificationEnabled = !fluxAmplificationEnabled;
                    if (!fluxAmplificationEnabled)
                        activeFluxTier = ZenithFluxTier.None;
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
                }
            };
        }

        private void DrawEffects()
        {
            Pawn target = CurrentPawn;
            if (target == null || target.Dead || target.MapHeld != Map)
                return;

            IntVec3 tPos = target.PositionHeld;
            if (!tPos.IsValid || !Position.InHorDistOf(tPos, EffectiveRadius))
                return;

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.realtimeSinceStartup * 4.5f);
            Vector3 from = this.TrueCenter();
            Vector3 to = tPos.ToVector3Shifted();
            float alt = AltitudeLayer.MoteOverhead.AltitudeFor();
            from.y = alt;
            to.y = alt;

            Material mat = activeFluxTier == ZenithFluxTier.VoidFlux ? BeamVoidMat
                : (activeFluxTier == ZenithFluxTier.GluttoniumFlux ? BeamFluxMat : BeamBaseMat);
            float width = (activeFluxTier == ZenithFluxTier.VoidFlux ? 0.34f : (activeFluxTier == ZenithFluxTier.GluttoniumFlux ? 0.26f : 0.18f))
                + 0.08f * pulse;

            GenDraw.DrawLineBetween(from, to, mat, width);
        }

        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder(base.GetInspectString());
            if (sb.Length > 0) sb.AppendLine();

            string targetStr = CurrentPawn != null ? CurrentPawn.LabelShortCap : "None";
            string tierStr = activeFluxTier == ZenithFluxTier.VoidFlux ? "Void-Flux Overdrive (2.0x, 34 cells)"
                : (activeFluxTier == ZenithFluxTier.GluttoniumFlux ? "Gluttonium Flux Amp (1.5x, 28 cells)"
                : (fluxAmplificationEnabled && DetectAvailableFluxTier() != ZenithFluxTier.None ? "Flux Ready" : "Power Only (1.0x, 20 cells)"));

            sb.Append($"Attuned: {targetStr} | Output: {tierStr}");
            if (CurrentPawn != null && CachedFNDComp != null && CanOverload(CurrentPawn))
            {
                sb.Append($"\nOrb strain: {(float)CachedFNDComp.ZenithStrain / StrainLimit:P0}");
                sb.Append(CurrentPawn.Spawned ? " (bursts at 100%)" : " (disconnects at 100% in containment)");
            }

            if (Map != null && CurrentPawn != null && PoweredAndOn)
            {
                bool hasConsole = Building_MetabolicConsole.FindBestOnlineConsole(Map) != null;
                float dataHr = activeFluxTier == ZenithFluxTier.VoidFlux ? 8.25f
                    : (activeFluxTier == ZenithFluxTier.GluttoniumFlux ? 5.70f : 2.70f);
                sb.AppendLine();
                sb.Append(hasConsole
                    ? $"Complex telemetry synergy: +{dataHr:F1} Metabolic Data/hr"
                    : "Complex telemetry synergy: Build an online Metabolic Control Console to log Metabolic Data");
            }

            return sb.ToString().TrimEndNewlines();
        }

        private Command_Action GetStartActionGizmo()
        {
            return new Command_Action
            {
                defaultLabel = "ZenithOrb_TargetPawn".Translate(),
                defaultDesc = "ZenithOrb_TargetPawnDesc".Translate() +
                    "\nWith bursting enabled, sustained exposure can rupture the target. Flux builds strain faster. Stop all beams to let strain fade.",
                icon = ContentFinder<Texture2D>.Get("UI/Commands/Attack", true),
                action = delegate ()
                {
                    this.BeginTargeting();
                    SoundDefOf.Tick_Low.PlayOneShotOnCamera(null);
                }
            };
        }

        private Command_Action GetStopActionGizmo()
        {
            return new Command_Action
            {
                defaultLabel = "ZenithOrb_StopTargetPawn".Translate(),
                defaultDesc = "ZenithOrb_StopTargetPawnDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/Halt", true),
                action = delegate ()
                {
                    ResetForcedTarget();
                    SoundDefOf.Tick_Low.PlayOneShotOnCamera(null);
                }
            };
        }

        private bool ValidateTarget(LocalTargetInfo target)
        {
            return target.Pawn != null && !target.Pawn.Dead && target.Pawn.RaceProps.Humanlike;
        }

        private void BeginTargeting()
        {
            Find.Targeter.BeginTargeting(this.TargetingParams,
                delegate (LocalTargetInfo t)
                {
                    if (!this.ValidateTarget(t))
                    {
                        this.BeginTargeting();
                        offSustainer = SpawnOffSustainer();
                        return;
                    }
                    this.CurrentPawn = t.Pawn;
                    this.CachedFNDComp = t.Pawn.TryGetComp<FullnessAndDietStats_ThingComp>();
                    forcedTarget = t;
                    SoundDefOf.Tick_High.PlayOneShotOnCamera(null);
                    onSustainer = SpawnOnSustainer();
                },
                delegate (LocalTargetInfo t)
                {
                    if (t.Pawn != null)
                        GenDraw.DrawTargetHighlight(t);
                },
                delegate (LocalTargetInfo t)
                {
                    return t.Pawn != null && !t.Pawn.Dead && t.Pawn.RaceProps.Humanlike;
                },
                null,
                null,
                null,
                false);
        }

        private TargetingParameters TargetingParams => new TargetingParameters
        {
            canTargetPawns = true,
            canTargetLocations = false
        };

        private Sustainer SpawnOffSustainer()
        {
            if (onSustainer != null)
            {
                onSustainer.End();
                onSustainer = null;
            }

            return offSustainer ?? RimRound.Defs.SoundDefOf.RR_ZenithOrbOffSound.TrySpawnSustainer(SoundInfo.InMap(new TargetInfo(this)));
        }

        private Sustainer SpawnOnSustainer()
        {
            if (offSustainer != null)
            {
                offSustainer.End();
                offSustainer = null;
            }

            return onSustainer ?? RimRound.Defs.SoundDefOf.RR_ZenithOrbOnSound.TrySpawnSustainer(SoundInfo.InMap(new TargetInfo(this)));
        }

        private void ResetForcedTarget()
        {
            CachedFNDComp = null;
            this.forcedTarget = LocalTargetInfo.Invalid;
            this.CurrentPawn = null;
            this.activeFluxTier = ZenithFluxTier.None;
            offSustainer = SpawnOffSustainer();
        }

        private Sustainer offSustainer;
        private Sustainer onSustainer;
    }
}
