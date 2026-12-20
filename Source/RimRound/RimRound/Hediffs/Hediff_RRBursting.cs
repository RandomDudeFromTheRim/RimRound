using RimRound.Utilities;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace RimRound.Hediffs
{
    /// <summary>
    /// The last few seconds before a pawn bursts (meld aerosol, gorge constrictor):
    /// they swell and tremble (RR_BurstSwell animation) while the gurgling and the
    /// ground-shaking build, then burst in a spray of flesh. Added by
    /// MeldBurstUtility.BeginBurst.
    /// </summary>
    public class Hediff_RRBursting : Hediff
    {
        public const int BuildUpTicks = 180;

        public string message;
        public int bonusGluttonium;
        public bool infectiousRupture;
        public float splashRadius = 6.5f;
        int startTick = -1;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref message, "message");
            Scribe_Values.Look(ref bonusGluttonium, "bonusGluttonium");
            Scribe_Values.Look(ref infectiousRupture, "infectiousRupture", false);
            Scribe_Values.Look(ref splashRadius, "splashRadius", 6.5f);
            Scribe_Values.Look(ref startTick, "startTick", -1);
        }

        public override void PostAdd(DamageInfo? dinfo)
        {
            base.PostAdd(dinfo);
            startTick = Find.TickManager.TicksGame;
            pawn.Drawer?.renderer?.SetAnimation(Defs.RRAnimationDefOf.RR_BurstSwell);
        }

        public override void Tick()
        {
            base.Tick();
            if (pawn == null || pawn.Dead)
                return;

            int elapsed = Find.TickManager.TicksGame - startTick;
            float t = Mathf.Clamp01((float)elapsed / BuildUpTicks);

            // Wait cleanly if unspawned in a non-IFP container (pod/casket/caravan) rather than
            // re-stunning forever once elapsed passes BuildUpTicks.
            if (!pawn.Spawned && !(pawn.ParentHolder is FatteningRig.Building_FatteningPlatform))
            {
                if (pawn.Drawer?.renderer?.CurAnimation == Defs.RRAnimationDefOf.RR_BurstSwell)
                    pawn.Drawer.renderer.SetAnimation(null);
                return;
            }

            // held rigid and trembling while it happens
            if (pawn.IsHashIntervalTick(30))
                pawn.stances?.stunner?.StunFor(45, pawn, addBattleLog: false, showMote: false);
            if (pawn.Drawer?.renderer != null && pawn.Drawer.renderer.CurAnimation != Defs.RRAnimationDefOf.RR_BurstSwell)
                pawn.Drawer.renderer.SetAnimation(Defs.RRAnimationDefOf.RR_BurstSwell);

            // the gurgling and the shaking build up
            if (pawn.Spawned && elapsed % Mathf.RoundToInt(Mathf.Lerp(45, 12, t)) == 0)
            {
                SoundDef.Named("RR_StomachGurgles_Heavy").PlayOneShot(new TargetInfo(pawn.Position, pawn.Map));
                if (infectiousRupture && Defs.SoundDefOf.RR_Stretch_5 != null)
                    Defs.SoundDefOf.RR_Stretch_5.PlayOneShot(new TargetInfo(pawn.Position, pawn.Map));
                if (pawn.Map == Find.CurrentMap)
                    Find.CameraDriver.shaker.DoShake(0.15f + 0.6f * t);
                Color puffColor = infectiousRupture ? new Color(0.88f, 0.28f, 0.56f) : new Color(0.7f, 0.42f, 0.45f);
                FleckMaker.ThrowDustPuffThick(pawn.DrawPos, pawn.Map, 0.8f + 1.2f * t, puffColor);
            }

            if (elapsed >= BuildUpTicks)
            {
                if (!pawn.Spawned && pawn.ParentHolder is FatteningRig.Building_FatteningPlatform ifp)
                    ifp.EjectContents();
                if (pawn.Map == null)
                {
                    pawn.Drawer?.renderer?.SetAnimation(null);
                    return;
                }
                pawn.health.hediffSet.GetFirstHediff<Hediff_RRConstricted>()?.ConsumeBeast();
                pawn.Drawer?.renderer?.SetAnimation(null);
                MeldBurstUtility.Burst(pawn, message, bonusGluttonium, infectiousRupture, splashRadius);
            }
        }

        public override string TipStringExtra => "About to burst!";
    }
}
