using RimRound.Utilities;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimRound.Hediffs
{
    /// <summary>
    /// "Gas with teeth": inhaled gluttonium / fattening vapour occupies internal pressure rather than
    /// digesting rapidly. Vents slowly over time via burps; sustained overpressure immobilises victims
    /// or pushes them past their BurstPoint if bursting is enabled.
    /// </summary>
    public class Hediff_RRGasPressure : Hediff
    {
        const int TickInterval = 150;
        const float VentPerInterval = 0.006f; // ~4x slower than ordinary food digestion

        public override void Tick()
        {
            base.Tick();
            if (pawn == null || pawn.Dead)
                return;
            if (!pawn.IsHashIntervalTick(TickInterval))
                return;

            if (Severity >= 0.98f)
            {
                if (GlobalSettings.burstingEnabled && !BurstPoint.CannotBurst(pawn))
                {
                    float strain = Hediff_RROverfilled.Strain(pawn, 28f, troika: false);
                    if (strain >= 1f || Rand.Chance(Hediff_RROverfilled.BurstChancePerPump(strain, 28f)))
                    {
                        Hediff_RROverfilled.Release(pawn);
                        MeldBurstUtility.BeginBurst(pawn,
                            $"{pawn.LabelShort} swelled with pressurised gluttonium gas past their limit and burst.");
                        return;
                    }
                }
                else
                {
                    // Bursting off (or unburstable): cap at max distension and hold immobilised until gas vents.
                    Severity = Mathf.Min(Severity, 1.02f);
                }
            }

            // Occasional audible venting / gas puff as pressure releases.
            if (pawn.Spawned && pawn.Map != null && Severity >= 0.25f && Rand.Chance(0.18f))
            {
                SoundDef burp = SoundUtility.GetBurpSoundsByWeight(pawn);
                if (burp != null)
                    SoundUtility.PlayOneShotForPawnIfNotWaiting(pawn, burp, GlobalSettings.soundBurpDelaySeconds.threshold);
                FleckMaker.ThrowDustPuffThick(pawn.DrawPos, pawn.Map, 0.55f, new Color(0.90f, 0.55f, 0.78f, 0.4f));
            }

            Severity = Mathf.Max(0f, Severity - VentPerInterval);
            if (Severity <= 0f)
                pawn.health.RemoveHediff(this);
        }

        public override string TipStringExtra =>
            Severity >= 0.98f && (!GlobalSettings.burstingEnabled || BurstPoint.CannotBurst(pawn))
                ? "At maximum distension; immobilised until the trapped vapour vents."
                : $"Trapped vapour pressure: {Severity:P0}. Vents slowly over time.";
    }
}
