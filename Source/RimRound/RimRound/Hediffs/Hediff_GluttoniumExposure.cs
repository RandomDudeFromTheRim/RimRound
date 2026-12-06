using RimRound.Comps;
using RimRound.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace RimRound.Hediffs
{
    public class Hediff_GluttoniumExposure : Hediff
    {
        public delegate bool CustomGluttoniumWeightHandler(Pawn pawn, float kilosToAdd, float currentSeverity);

        /// <summary>
        /// Companion mods (e.g. RimRound: Nephila) can register support checkers and handlers for races
        /// that track weight/mass outside RimRound's standard Weight hediff.
        /// </summary>
        public static readonly List<Predicate<Pawn>> CustomWeightSupportCheckers = new List<Predicate<Pawn>>();
        public static readonly List<CustomGluttoniumWeightHandler> CustomWeightHandlers = new List<CustomGluttoniumWeightHandler>();

        int ticksUntilNextWG = 0;

        /// <summary>
        /// True for living flesh pawns that have RimRound weight gain or a registered companion mass system.
        /// False for androids, mechanoids, and non-flesh/non-weight races, which still carry hidden decaying
        /// exposure (for potential irradiation transfer) without Health-tab clutter or stat debuffs.
        /// </summary>
        public static bool SupportsGluttoniumWeightGain(Pawn pawn)
        {
            if (pawn == null || pawn.RaceProps == null || !pawn.RaceProps.IsFlesh || pawn.RaceProps.IsMechanoid)
                return false;

            if (pawn.WeightHediff() != null && pawn.TryGetComp<FullnessAndDietStats_ThingComp>() != null)
                return true;

            for (int i = 0; i < CustomWeightSupportCheckers.Count; i++)
            {
                if (CustomWeightSupportCheckers[i](pawn))
                    return true;
            }

            return false;
        }

        public override bool Visible => SupportsGluttoniumWeightGain(pawn);

        public override int CurStageIndex
        {
            get
            {
                // Passive carriers (androids / non-fleshies) stay at stage 0 (0% part efficiency penalty).
                if (!SupportsGluttoniumWeightGain(pawn))
                    return 0;
                return base.CurStageIndex;
            }
        }

        public override void Tick()
        {
            base.Tick();

            if (pawn is null || pawn.Dead)
                return;

            ticksUntilNextWG--;
            if (ticksUntilNextWG > 0)
                return;
            ticksUntilNextWG = 250;

            if (this.Severity <= 0f)
            {
                pawn.health.RemoveHediff(this);
                return;
            }

            bool supportsWeight = SupportsGluttoniumWeightGain(pawn);
            if (supportsWeight)
            {
                float kilosToAdd = GetWeightGainPerTick() * this.Severity;
                if (kilosToAdd > 0f)
                {
                    var fndComp = pawn.TryGetComp<FullnessAndDietStats_ThingComp>();
                    if (fndComp != null && pawn.WeightHediff() != null)
                    {
                        fndComp.activeWeightGainRequests.Enqueue(
                            new WeightGainRequest(kilosToAdd, Find.TickManager.TicksGame + 10, 0, false));
                    }
                    else
                    {
                        for (int i = 0; i < CustomWeightHandlers.Count; i++)
                        {
                            if (CustomWeightHandlers[i](pawn, kilosToAdd, this.Severity))
                                break;
                        }
                    }
                }
            }

            this.Severity = Mathf.Max(0f, this.Severity - 0.001f);
            if (this.Severity <= 0f)
            {
                pawn.health.RemoveHediff(this);
            }
        }

        float GetWeightGainPerTick()
        {
            switch (base.CurStageIndex)
            {
                case 0: return 0.001f;
                case 1: return 0.005f;
                case 2: return 0.015f;
                case 3: return 0.04f;
                case 4: return 0.1f;
                default: return 0.001f;
            }
        }

        public override string TipStringExtra
        {
            get
            {
                return "Gluttonium exposure building up in the body.\n" +
                       $"Current exposure: {Severity:p1}";
            }
        }
    }
}
