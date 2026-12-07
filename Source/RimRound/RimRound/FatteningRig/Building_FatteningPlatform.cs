using RimRound.Comps;
using RimRound.Hediffs;
using RimRound.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace RimRound.FatteningRig
{
    public enum FatteningPlatformMode : byte
    {
        Paused,
        Safe,       // targets 90% HardLimit
        Stretch,    // targets just below the pawn's hard limit
        Overload    // targets 140% HardLimit (extreme growth, real burst risk without stabilizers!)
    }

    internal static class FatteningPlatformFeedingPolicy
    {
        internal static float TargetFraction(FatteningPlatformMode mode)
        {
            switch (mode)
            {
                case FatteningPlatformMode.Safe: return 0.90f;
                case FatteningPlatformMode.Stretch: return 0.99f;
                case FatteningPlatformMode.Overload: return 1.40f;
                default: return 0f;
            }
        }


        internal static float CalculateNutritionRoom(float hardLimit, float targetFraction, float currentFullness, float volumePerNutrition)
        {
            if (!(hardLimit > 0f) || !(targetFraction > 0f) || !(volumePerNutrition > 0.0001f) ||
                float.IsInfinity(hardLimit) || float.IsInfinity(volumePerNutrition) || float.IsNaN(currentFullness))
                return 0f;

            return Mathf.Max(0f, hardLimit * targetFraction - currentFullness) / volumePerNutrition;
        }
    }

    /// <summary>
    /// Industrial 3x3 restraint &amp; fattening platform modeled on Anomaly's Building_HoldingPlatform
    /// (works standalone without Anomaly too). Visually scales its cushioned support pad up as the
    /// held pawn grows to Titanic/Gelatinous sizes and links to modular pumps, drug stabilizers,
    /// milk extractors, and Anomaly Gorge Constrictor bio-rigs via CompAffectedByFacilities.
    /// </summary>
    [StaticConstructorOnStartup]
    public class Building_FatteningPlatform : Building, IThingHolderWithDrawnPawn, IThingHolder
    {
        public ThingOwner<Thing> innerContainer;
        public FatteningPlatformMode mode = FatteningPlatformMode.Safe;

        private CompAffectedByFacilities facilitiesComp;
        private CompPowerTrader powerComp;
        private int heldStartTick = -1;
        private float cachedPadScale = 1f;

        private static readonly Material StrapMat = MaterialPool.MatFrom("Things/Building/Production/FeedingTubePipeMat", ShaderDatabase.Cutout, new Color(0.28f, 0.30f, 0.34f));
        private static readonly Material BarBgMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.10f, 0.10f, 0.12f, 0.85f));
        private static readonly Material BarFillSafeMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.32f, 0.78f, 0.44f, 0.9f));
        private static readonly Material BarFillStrainMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.92f, 0.42f, 0.20f, 0.95f));

        public Building_FatteningPlatform()
        {
            innerContainer = new ThingOwner<Thing>(this, LookMode.Deep, removeContentsIfDestroyed: false);
        }

        public Pawn HeldPawn => innerContainer?.InnerListForReading.FirstOrDefault(t => t is Pawn) as Pawn;
        public bool Occupied => HeldPawn != null;

        public CompAffectedByFacilities FacilitiesComp => facilitiesComp ?? (facilitiesComp = GetComp<CompAffectedByFacilities>());
        public CompPowerTrader PowerComp => powerComp ?? (powerComp = GetComp<CompPowerTrader>());
        public bool Powered => PowerComp == null || PowerComp.PowerOn;

        // IThingHolderWithDrawnPawn
        public float HeldPawnDrawPos_Y => DrawPos.y + 0.04f;
        public float HeldPawnBodyAngle => 0f;
        public PawnPosture HeldPawnPosture => PawnPosture.LayingOnGroundFaceUp;

        public ThingOwner GetDirectlyHeldThings() => innerContainer;
        public void GetChildHolders(List<IThingHolder> outChildren) =>
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, GetDirectlyHeldThings());

        public float TargetHardLimitFraction => FatteningPlatformFeedingPolicy.TargetFraction(mode);

        public float CurrentPadScale
        {
            get
            {
                Pawn p = HeldPawn;
                if (p == null)
                    return 1f;
                float sev = p.WeightHediff()?.Severity ?? 0f;
                // Smoothly expands the support pad from 3x3 (1.0x) up to ~4.7x4.7 (1.58x) at Gelatinous tiers.
                return Mathf.Lerp(1.0f, 1.58f, Mathf.Clamp01(sev / 3.0f));
            }
        }

        public bool TryAcceptPawn(Pawn pawn)
        {
            if (pawn == null || Occupied || pawn.Dead || !pawn.RaceProps.Humanlike)
                return false;

            if (!TryHoldPawn(innerContainer, pawn))
                return false;

            heldStartTick = Find.TickManager?.TicksGame ?? 0;
            cachedPadScale = CurrentPadScale;
            var fnd = pawn.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (fnd != null)
                fnd.IsConnectedToFeedingMachine = true;
            NotifyLinkedModulesChanged();
            SoundDefOf.Tick_High.PlayOneShotOnCamera(null);
            return true;
        }

        internal static bool TryHoldPawn(ThingOwner container, Pawn pawn)
        {
            if (!container.CanAcceptAnyOf(pawn, false))
                return false;

            // Transfers from a carrier use Verse's rollback-aware owner transfer.
            // A spawned pawn cannot be added until despawned, so retain its exact
            // origin and put it back if the add fails after the preflight check.
            Map originMap = pawn.Spawned ? pawn.Map : null;
            IntVec3 originCell = pawn.Position;
            Rot4 originRotation = pawn.Rotation;
            bool accepted = false;
            try
            {
                if (originMap != null)
                    pawn.DeSpawn(DestroyMode.Vanish);

                accepted = container.TryAddOrTransfer(pawn, false);
            }
            finally
            {
                if (!accepted && originMap != null && !pawn.Spawned && !pawn.Destroyed && pawn.holdingOwner == null)
                    GenSpawn.Spawn(pawn, originCell, originMap, originRotation, WipeMode.VanishOrMoveAside);
            }
            return accepted;
        }

        public void EjectContents()
        {
            if (innerContainer == null || innerContainer.Count == 0)
                return;

            Pawn released = HeldPawn;
            Map map = MapHeld;
            IntVec3 dropCell = PositionHeld;

            if (map != null)
            {
                innerContainer.TryDropAll(dropCell, map, ThingPlaceMode.Near);
            }
            else
            {
                innerContainer.Clear();
            }

            if (released != null && !released.Dead)
            {
                var fnd = released.TryGetComp<FullnessAndDietStats_ThingComp>();
                if (fnd != null)
                    fnd.IsConnectedToFeedingMachine = false;

                Hediff stab = released.health?.hediffSet?.GetFirstHediffOfDef(DefDatabase<HediffDef>.GetNamedSilentFail("RR_PlatformStabilized"));
                if (stab != null)
                    released.health.RemoveHediff(stab);

                if (released.TryGetComp<PawnBodyType_ThingComp>() is PawnBodyType_ThingComp pbt)
                    BodyTypeUtility.UpdatePawnSprite(released, pbt.PersonallyExempt, pbt.CategoricallyExempt, true, true);
                released.Drawer?.renderer?.SetAllGraphicsDirty();
            }

            heldStartTick = -1;
            cachedPadScale = 1f;
            NotifyLinkedModulesChanged();
        }

        private void NotifyLinkedModulesChanged()
        {
            if (FacilitiesComp == null)
                return;
            List<Thing> linked = FacilitiesComp.LinkedFacilitiesListForReading;
            for (int i = 0; i < linked.Count; i++)
            {
                if (linked[i] is IFatteningRigModule mod)
                    mod.NotifyPlatformOccupancyChanged();
            }
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            EjectContents();
            base.DeSpawn(mode);
        }

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            EjectContents();
            base.Destroy(mode);
        }

        protected override void Tick()
        {
            base.Tick();
            if (!Occupied)
                return;

            Pawn held = HeldPawn;
            if (held == null || held.Dead || held.Destroyed)
            {
                EjectContents();
                return;
            }

            // Keep held pawn alive, digesting, lactating, and gaining weight inside the holder.
            innerContainer.DoTick();

            if (this.IsHashIntervalTick(60))
            {
                cachedPadScale = Mathf.Lerp(cachedPadScale, CurrentPadScale, 0.25f);
                // Keep rest topped slightly since they are strapped onto a cushioned hydraulic pad.
                if (held.needs?.rest != null && held.needs.rest.CurLevel < 0.7f)
                    held.needs.rest.CurLevel = Mathf.Min(0.7f, held.needs.rest.CurLevel + 0.008f);

                // Refresh body sprite live as weight climbs on the expanding pad (CompTickRare may not fire inside ThingOwner).
                if (held.TryGetComp<PawnBodyType_ThingComp>() is PawnBodyType_ThingComp pbt)
                {
                    if (BodyTypeUtility.UpdatePawnSprite(held, pbt.PersonallyExempt, pbt.CategoricallyExempt, false, true))
                        held.Drawer?.renderer?.SetAllGraphicsDirty();
                }
            }
        }

        internal const float DigestedWeightGainMultiplier = 1.25f;

        internal bool CanBoostDigestion(Pawn pawn) =>
            Powered && mode != FatteningPlatformMode.Paused && ReferenceEquals(HeldPawn, pawn);

        private float NutritionRoom(FullnessAndDietStats_ThingComp fnd, float volumePerNutrition)
        {
            if (mode == FatteningPlatformMode.Paused || volumePerNutrition <= 0.0001f)
                return 0f;

            // Safety modes use the same real hard limit as the pawn's rupture
            // check. Stabilizers can raise the target only in Overload.
            float hardLimit = fnd.HardLimit;
            if (mode == FatteningPlatformMode.Overload)
                hardLimit *= 1f + GetActiveStabilizationFactor() * 0.55f;
            return FatteningPlatformFeedingPolicy.CalculateNutritionRoom(hardLimit, TargetHardLimitFraction, fnd.CurrentFullness, volumePerNutrition);
        }

        internal float PumpNutritionRoom(float fullnessToNutritionRatio)
        {
            Pawn held = HeldPawn;
            var fnd = held?.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (held == null || held.Dead || fnd == null || fnd.Disabled)
                return 0f;

            return NutritionRoom(fnd, Mathf.Max(0.1f, fullnessToNutritionRatio) * fnd.FullnessGainedMultiplier);
        }

        /// <summary>
        /// Called by linked slurry pumps or Anomaly constrictor rigs to pump nutrition into the held pawn.
        /// Respects mode target limits and linked stabilizer damping.
        /// </summary>
        public float PumpNutrition(float nutrition, float fullnessToNutritionRatio, bool fromConstrictorBioRig = false)
        {
            Pawn held = HeldPawn;
            if (held == null || held.Dead || mode == FatteningPlatformMode.Paused || nutrition <= 0f)
                return 0f;

            var fnd = held.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (fnd == null || fnd.Disabled)
                return 0f;

            float volumePerNutrition = Mathf.Max(0.1f, fullnessToNutritionRatio) * fnd.FullnessGainedMultiplier;
            float actualNutrition = Mathf.Min(nutrition, NutritionRoom(fnd, volumePerNutrition));
            if (actualNutrition <= 0f)
                return 0f;

            // Fullness modifiers change volume, not how much nutrition was
            // received. Keep the digestion ledger equal to the amount drawn.
            fnd.UpdateRatio(actualNutrition, volumePerNutrition);
            fnd.CurrentFullness += actualNutrition * volumePerNutrition;

            // Keep food need full so the pawn converts everything into weight.
            if (held.needs?.food != null)
                held.needs.food.CurLevel = held.needs.food.MaxLevel;

            // Past hard limit: build stretch strain (heavily dampened by stabilizers) and risk rupture/burst in Overload!
            if (fnd.CurrentFullness > fnd.HardLimit)
            {
                float overRatio = (fnd.CurrentFullness - fnd.HardLimit) / Mathf.Max(0.1f, fnd.HardLimit);
                float stabilization = GetActiveStabilizationFactor();
                float strainDampening = Mathf.Clamp(1f - stabilization * 0.65f, 0.15f, 1f);
                float strain = Hediff_RROverfilled.StrainStomach(held, overRatio * strainDampening, 60);

                if (mode == FatteningPlatformMode.Overload && GlobalSettings.burstingEnabled && !BurstPoint.CannotBurst(held))
                {
                    // Check burst risk only when genuinely past BurstPoint and unstabilized enough.
                    int bonusTiers = HasLuciferiumStabilizer() ? 2 : (stabilization > 0.25f ? 1 : 0);
                    if (BurstPoint.IsPast(held, bonusTiers) && strain >= 0.85f)
                    {
                        float kilosEquiv = actualNutrition * (fromConstrictorBioRig ? 18f : 10f);
                        if (Rand.Chance(Hediff_RROverfilled.BurstChancePerPump(strain, kilosEquiv) * strainDampening))
                        {
                            EjectContents();
                            Hediff_RROverfilled.Release(held);
                            MeldBurstUtility.BeginBurst(held,
                                $"{held.LabelShort} was pumped past structural limits on the fattening platform and burst!");
                        }
                    }
                }
            }

            return actualNutrition;
        }

        public float GetActiveStabilizationFactor()
        {
            if (FacilitiesComp == null)
                return 0f;
            float best = 0f;
            List<Thing> linked = FacilitiesComp.LinkedFacilitiesListForReading;
            for (int i = 0; i < linked.Count; i++)
            {
                if (linked[i] is Building_StabilizerInjector stab && stab.IsWorking())
                    best = Mathf.Max(best, stab.StabilizationPower);
            }
            return best;
        }

        public bool HasLuciferiumStabilizer()
        {
            if (FacilitiesComp == null)
                return false;
            List<Thing> linked = FacilitiesComp.LinkedFacilitiesListForReading;
            for (int i = 0; i < linked.Count; i++)
            {
                if (linked[i] is Building_StabilizerInjector stab && stab.IsWorking() && stab.Mode == StabilizerInjectorMode.LuciferiumStretch)
                    return true;
            }
            return false;
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            // Draw the dynamically scaling base pad mesh.
            Vector2 scaledSize = def.graphicData.drawSize * cachedPadScale;
            Matrix4x4 matrix = Matrix4x4.TRS(drawLoc, Rotation.AsQuat, new Vector3(scaledSize.x, 1f, scaledSize.y));
            Graphics.DrawMesh(MeshPool.plane10, matrix, Graphic.MatAt(Rotation, this), 0);

            Pawn held = HeldPawn;
            if (held == null)
                return;

            // Draw the restrained pawn centered on the expanding pad.
            Vector3 pawnPos = drawLoc + new Vector3(0f, 0.04f, 0.12f);
            held.Drawer.renderer.RenderPawnAt(pawnPos, Rot4.South, neverAimWeapon: true);

            // Draw 4 diagonal restraint straps from pad corners toward the pawn.
            float half = 1.15f * cachedPadScale;
            float yStrap = drawLoc.y + 0.09f;
            Vector3 center = new Vector3(pawnPos.x, yStrap, pawnPos.z);
            GenDraw.DrawLineBetween(new Vector3(drawLoc.x - half, yStrap, drawLoc.z - half), center + new Vector3(-0.22f, 0f, -0.18f), StrapMat, 0.12f);
            GenDraw.DrawLineBetween(new Vector3(drawLoc.x + half, yStrap, drawLoc.z - half), center + new Vector3(0.22f, 0f, -0.18f), StrapMat, 0.12f);
            GenDraw.DrawLineBetween(new Vector3(drawLoc.x - half, yStrap, drawLoc.z + half), center + new Vector3(-0.22f, 0f, 0.18f), StrapMat, 0.12f);
            GenDraw.DrawLineBetween(new Vector3(drawLoc.x + half, yStrap, drawLoc.z + half), center + new Vector3(0.22f, 0f, 0.18f), StrapMat, 0.12f);

            // Compact live fullness/strain gauge along the front edge of the pad.
            var fnd = held.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (fnd != null && fnd.HardLimit > 0.001f)
            {
                float fill = Mathf.Clamp01(fnd.CurrentFullness / (fnd.HardLimit * 1.4f));
                bool strained = fnd.CurrentFullness > fnd.HardLimit;
                GenDraw.FillableBarRequest bar = new GenDraw.FillableBarRequest
                {
                    center = drawLoc + new Vector3(0f, 0.12f, -1.25f * cachedPadScale),
                    size = new Vector2(1.9f, 0.18f),
                    fillPercent = fill,
                    filledMat = strained ? BarFillStrainMat : BarFillSafeMat,
                    unfilledMat = BarBgMat,
                    margin = 0.04f,
                    rotation = Rot4.North
                };
                GenDraw.DrawFillableBar(bar);
            }
        }

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption opt in base.GetFloatMenuOptions(selPawn))
                yield return opt;

            if (selPawn == null || !selPawn.RaceProps.Humanlike || selPawn.Dead || selPawn.Downed)
                yield break;

            if (!Occupied)
            {
                if (!selPawn.CanReserveAndReach(this, PathEndMode.InteractionCell, Danger.Deadly))
                {
                    yield return new FloatMenuOption("Climb onto fattening platform (cannot reach)", null);
                }
                else
                {
                    yield return new FloatMenuOption($"Climb onto {LabelShort}", () =>
                    {
                        JobDef jd = DefDatabase<JobDef>.GetNamedSilentFail("RR_ClimbFatteningPlatform");
                        if (jd != null)
                            selPawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(jd, this), JobTag.Misc);
                    });
                }

                // Offer to carry any downed pawn or prisoner on the map onto the platform.
                JobDef carryDef = DefDatabase<JobDef>.GetNamedSilentFail("RR_CarryToFatteningPlatform");
                if (carryDef != null && Map != null && selPawn.CanReserveAndReach(this, PathEndMode.InteractionCell, Danger.Deadly))
                {
                    List<Pawn> candidates = Map.mapPawns.AllHumanlikeSpawned
                        .Where(p => p != selPawn && !p.Dead && (p.Downed || p.IsPrisonerOfColony || p.IsSlaveOfColony)
                            && selPawn.CanReserveAndReach(p, PathEndMode.OnCell, Danger.Deadly))
                        .Take(8)
                        .ToList();

                    for (int i = 0; i < candidates.Count; i++)
                    {
                        Pawn victim = candidates[i];
                        yield return new FloatMenuOption($"Secure {victim.LabelShort} on {LabelShort}", () =>
                        {
                            Job j = JobMaker.MakeJob(carryDef, victim, this);
                            j.count = 1;
                            selPawn.jobs.TryTakeOrderedJob(j, JobTag.Misc);
                        });
                    }
                }
            }
            else
            {
                yield return new FloatMenuOption($"Release {HeldPawn.LabelShort} from {LabelShort}", () =>
                {
                    EjectContents();
                });
            }
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
                yield return g;

            yield return new Command_Action
            {
                defaultLabel = $"Mode: {mode}",
                defaultDesc = "Cycle platform feeding intensity:\n• Safe: fills to 90% hard limit.\n• Stretch: feeds to 99% of the hard limit.\n• Overload: pushes to 140% hard limit (burst risk without stabilizers!).\n• Paused: halts all linked pumps.\nPowered, active platforms grant +25% weight gain from digestion.",
                icon = Utilities.Resources.FILL_STOMACH_ICON,
                action = () =>
                {
                    mode = (FatteningPlatformMode)(((int)mode + 1) % 4);
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
                }
            };

            if (Occupied)
            {
                Pawn held = HeldPawn;
                yield return new Command_Action
                {
                    defaultLabel = $"Release {held.LabelShort}",
                    defaultDesc = $"Unstrap and release {held.LabelShort} from the fattening platform.",
                    icon = Utilities.Resources.EMPTY_STOMACH_ICON,
                    action = EjectContents
                };

                if (CanSelectOccupant(held))
                {
                    yield return new Command_Action
                    {
                        defaultLabel = "RR_PlatformSelectOccupant".Translate(held.LabelShort),
                        defaultDesc = "RR_PlatformSelectOccupantDesc".Translate(),
                        icon = TexCommand.SelectCarriedPawn,
                        action = () => SelectOccupant(held)
                    };
                }

                yield return new Command_Action
                {
                    defaultLabel = $"Info card: {held.LabelShort}",
                    defaultDesc = $"Open {held.LabelShort}'s info card.",
                    icon = TexCommand.DesirePower,
                    action = () => Find.WindowStack.Add(new Dialog_InfoCard(held))
                };
            }
        }

        private bool CanSelectOccupant(Pawn pawn) =>
            pawn != null && ReferenceEquals(HeldPawn, pawn) && !pawn.Destroyed && !pawn.Dead;

        private void SelectOccupant(Pawn pawn)
        {
            if (!Spawned || !CanSelectOccupant(pawn))
                return;

            // Use the same map selection as the Subcore Scanner for a pawn
            // in its holder; this exposes the real pawn tabs without release.
            Find.Selector.ClearSelection();
            Find.Selector.Select(pawn, playSound: false);
        }

        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder(base.GetInspectString());
            if (sb.Length > 0) sb.AppendLine();

            sb.Append($"Feeding mode: {mode} (Pad scale: {cachedPadScale:F2}x)");
            if (Occupied)
            {
                Pawn held = HeldPawn;
                Hediff weight = held.WeightHediff();
                float kg = weight != null ? Utilities.HediffUtility.SeverityToKilosWithBaseWeight(weight.Severity) : 0f;
                string weightText = GlobalSettings.usePoundsWherePossible ? $"{kg * 2.20462f:F1} lb" : $"{kg:F1} kg";
                sb.AppendLine();
                sb.Append($"Occupant: {held.LabelShortCap} ({weightText})");

                var fnd = held.TryGetComp<FullnessAndDietStats_ThingComp>();
                if (fnd != null)
                    sb.Append($" | Fullness: {fnd.CurrentFullness:F2}/{fnd.HardLimit:F2}L");

                float stab = GetActiveStabilizationFactor();
                if (stab > 0f)
                {
                    sb.AppendLine();
                    sb.Append($"Stabilizer active: -{stab * 65f:F0}% strain" + (HasLuciferiumStabilizer() ? " (+2 stretch tiers)" : ""));
                }
            }
            else
            {
                sb.AppendLine();
                sb.Append("Empty. Right-click to climb on or secure a prisoner/downed pawn.");
            }
            return sb.ToString();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref innerContainer, "innerContainer", this);
            Scribe_Values.Look(ref mode, "platformMode", FatteningPlatformMode.Safe);
            Scribe_Values.Look(ref heldStartTick, "heldStartTick", -1);
            Scribe_Values.Look(ref cachedPadScale, "cachedPadScale", 1f);
            if (Scribe.mode == LoadSaveMode.LoadingVars && innerContainer == null)
                innerContainer = new ThingOwner<Thing>(this, LookMode.Deep, removeContentsIfDestroyed: false);
        }
    }

    public interface IFatteningRigModule
    {
        void NotifyPlatformOccupancyChanged();
    }
}
