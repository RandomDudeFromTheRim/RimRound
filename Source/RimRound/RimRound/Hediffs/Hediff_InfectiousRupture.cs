using RimRound.Comps;
using RimRound.Utilities;
using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace RimRound.Hediffs
{
    /// <summary>
    /// StarPounds-inspired Infectious Rupture bioweapon hediff:
    /// Accelerates liquid bloat and direct weight gain along a cubic ramp, emits audible
    /// creaking/stretching near threshold, and on burst (or early death) splashes the
    /// infection onto nearby pawns while dropping brewable Rupture Sludge.
    /// </summary>
    public class Hediff_InfectiousRupture : HediffWithComps
    {
        private const float SelfSustainingSeverity = 0.22f;
        private int creakCooldownTicks = 0;

        public override void Tick()
        {
            base.Tick();
            if (pawn == null || pawn.Dead)
                return;

            if (creakCooldownTicks > 0)
                creakCooldownTicks--;

            if (!pawn.IsHashIntervalTick(60))
                return;

            if (Severity >= 1.0f)
            {
                TriggerRuptureDetonation();
                return;
            }

            if (Severity >= SelfSustainingSeverity)
            {
                // Cubic-feeling acceleration: steady at first, terrifyingly fast past 0.65.
                float ramp = 0.006f + (Severity * Severity * 0.022f);
                Severity = Mathf.Min(1.0f, Severity + ramp);
            }
            else
            {
                Severity = Mathf.Max(0f, Severity - 0.0012f);
                if (Severity <= 0.001f)
                {
                    pawn.health.RemoveHediff(this);
                    return;
                }
            }

            ApplyLiquidBloatAndWeight();
            PlayCreakWarningIfNeeded();
        }

        private void ApplyLiquidBloatAndWeight()
        {
            FullnessAndDietStats_ThingComp fnd = pawn.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (fnd == null || fnd.Disabled)
                return;

            float sevCubed = Severity * Severity * Severity;
            float liquidLiters = 0.06f + 0.42f * sevCubed;
            float kilos = 0.15f + 1.40f * sevCubed;

            fnd.CurrentFullness = Mathf.Min(fnd.HardLimit * 1.45f, fnd.CurrentFullness + liquidLiters);
            fnd.activeWeightGainRequests.Enqueue(new WeightGainRequest(kilos, Find.TickManager.TicksGame + 5, 0, false));
        }

        private void PlayCreakWarningIfNeeded()
        {
            if (!pawn.Spawned || pawn.Map == null || Severity < 0.45f || creakCooldownTicks > 0)
                return;

            SoundDef creak = Severity >= 0.80f ? Defs.SoundDefOf.RR_Stretch_5
                : (Severity >= 0.65f ? Defs.SoundDefOf.RR_Stretch_4 : Defs.SoundDefOf.RR_Stretch_3);
            if (creak != null && SoundUtility.PawnShouldPlaySound(pawn))
                creak.PlayOneShot(SoundInfo.InMap(new TargetInfo(pawn.Position, pawn.Map)));

            if (Severity >= 0.72f)
            {
                SoundDef gurgle = Defs.SoundDefOf.RR_StomachGurgles_Heavy;
                if (gurgle != null && SoundUtility.PawnShouldPlaySound(pawn) && Rand.Chance(0.55f))
                    gurgle.PlayOneShot(SoundInfo.InMap(new TargetInfo(pawn.Position, pawn.Map)));

                FleckMaker.ThrowDustPuffThick(pawn.DrawPos, pawn.Map, 0.9f + Severity * 0.6f, new Color(0.88f, 0.28f, 0.55f, 0.58f));
                if (Rand.Chance(0.45f))
                    MoteMaker.ThrowText(pawn.DrawPos, pawn.Map, Severity >= 0.88f ? "*CREEEAK!*" : "*creak*", new Color(1f, 0.45f, 0.65f), 2.0f);
            }

            creakCooldownTicks = Severity >= 0.80f ? 110 : 220;
        }

        private void TriggerRuptureDetonation()
        {
            if (!GlobalSettings.burstingEnabled || BurstPoint.CannotBurst(pawn))
            {
                // Non-lethal overflow splash when bursting is disabled (or on unburstable void-touched/ghouls).
                if (pawn.Spawned && pawn.Map != null)
                {
                    MeldBurstUtility.SplashInfectiousRupture(
                        pawn.Map,
                        pawn.Position,
                        pawn,
                        radius: 5.5f,
                        baseSeverity: 0.30f,
                        dropSludge: true,
                        sludgeCount: Rand.RangeInclusive(2, 4));
                }
                HediffDef imm = DefDatabase<HediffDef>.GetNamedSilentFail("RR_InfectiousRuptureImmunity");
                if (imm != null && !pawn.health.hediffSet.HasHediff(imm))
                    pawn.health.AddHediff(imm);
                Messages.Message($"{pawn.LabelShort} violently purges infectious rupture sludge in every direction!", new LookTargets(pawn), MessageTypeDefOf.NeutralEvent);
                pawn.health.RemoveHediff(this);
                return;
            }

            MeldBurstUtility.BeginBurst(
                pawn,
                $"{pawn.LabelShort} creaks violently and ruptures in a contagious torrent of pressurized sludge!",
                bonusGluttonium: 2,
                infectiousRupture: true,
                splashRadius: 6.5f);
        }

        public override void Notify_PawnDied(DamageInfo? dinfo, Hediff culprit = null)
        {
            base.Notify_PawnDied(dinfo, culprit);
            if (pawn == null || Severity < 0.20f)
                return;

            // If Burst() already handled the splash (corpse destroyed), don't double-splash.
            if (pawn.health?.hediffSet?.HasHediff(Defs.HediffDefOf.RR_Bursting) == true)
                return;

            Map map = pawn.MapHeld;
            IntVec3 pos = pawn.PositionHeld;
            if (map != null && pos.IsValid)
            {
                int sludge = Mathf.Clamp(Mathf.RoundToInt(1.5f + Severity * 3.0f), 2, 4);
                MeldBurstUtility.SplashInfectiousRupture(
                    map,
                    pos,
                    pawn,
                    radius: 5.0f,
                    baseSeverity: 0.22f + Severity * 0.28f,
                    dropSludge: true,
                    sludgeCount: sludge);
            }
        }

        public override string TipStringExtra
        {
            get
            {
                string warn = Severity >= 0.70f ? "CRITICAL: Audible creaking — rupture imminent!"
                    : (Severity >= SelfSustainingSeverity ? "Self-sustaining bloat ramp — will burst and splash nearby pawns!"
                    : "Trace exposure — slowly subsiding.");
                return $"Rupture pressure: {Severity:P0}\n{warn}";
            }
        }
    }

    public class DamageWorker_InfectiousRupture : DamageWorker
    {
        public override DamageResult Apply(DamageInfo dinfo, Thing victim)
        {
            DamageResult result = new DamageResult();
            if (!(victim is Pawn p) || p.Dead || !p.RaceProps.Humanlike)
                return result;

            MeldBurstUtility.TryInfectWithRupture(p, 0.30f);

            FullnessAndDietStats_ThingComp fnd = p.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (fnd != null && !fnd.Disabled)
            {
                fnd.CurrentFullness = Mathf.Min(fnd.HardLimit * 1.25f, fnd.CurrentFullness + 0.45f);
                fnd.activeWeightGainRequests.Enqueue(new WeightGainRequest(4.0f, Find.TickManager.TicksGame + 5, 0, false));
            }

            if (p.Spawned && p.Map != null)
                FleckMaker.ThrowDustPuffThick(p.DrawPos, p.Map, 1.0f, new Color(0.86f, 0.26f, 0.56f, 0.72f));

            return result;
        }

        public override void ExplosionAffectCell(Explosion explosion, IntVec3 cell, List<Thing> damagedThings, List<Thing> ignoredThings, bool canAffectCell)
        {
            base.ExplosionAffectCell(explosion, cell, damagedThings, ignoredThings, canAffectCell);
            Map map = explosion?.Map;
            if (map == null || !cell.InBounds(map))
                return;

            map.GetComponent<MapComp_RRGasGrid>()?.AddGas(cell, RRGasType.meldGas, 45);
            if (cell.Walkable(map) && Rand.Chance(0.28f))
                FilthMaker.TryMakeFilth(cell, map, ThingDefOf.Filth_Slime);

            List<Thing> things = cell.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                if (things[i] is Pawn p && !p.Dead && p.RaceProps.Humanlike)
                {
                    MeldBurstUtility.TryInfectWithRupture(p, 0.28f);
                }
            }
        }
    }

    public class IngestionOutcomeDoer_InfectiousRupture : IngestionOutcomeDoer
    {
        public float severity = 0.32f;

        protected override void DoIngestionOutcomeSpecial(Pawn pawn, Thing ingested, int ingestedCount)
        {
            if (pawn == null || pawn.Dead)
                return;
            MeldBurstUtility.TryInfectWithRupture(pawn, severity * ingestedCount, ignoreResistance: true);
        }
    }
}
