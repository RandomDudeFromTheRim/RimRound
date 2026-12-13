using RimRound.Comps;
using RimRound.FatteningRig;
using RimRound.Utilities;
using RimWorld;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace RimRound.Rituals
{
    /// <summary>
    /// Feeder Meme (`RR_Feeder`) rituals, specialist role requirements, and automatic precept injection.
    /// Designed to be 100% complementary &amp; compatible with `RR_FoodSupremacy` (Feedees).
    /// </summary>
    public class RoleRequirement_RRMetabolicTechnician : RoleRequirement
    {
        public override string GetLabel(Precept_Role role) => "Cooking or Intellectual skill 4+";

        public override bool Met(Pawn p, Precept_Role role)
        {
            if (p?.skills == null)
                return false;
            return p.skills.GetSkill(SkillDefOf.Cooking).Level >= 4
                || p.skills.GetSkill(SkillDefOf.Intellectual).Level >= 4;
        }
    }

    /// <summary>
    /// Communal Feast outcome: feeds all attendees generously, boosts mood, nudges weight opinions
    /// slightly upward in a warm social setting, and awards IFP Experimental Data on good feasts.
    /// </summary>
    public class RitualOutcomeEffectWorker_RRCommunalFeast : RitualOutcomeEffectWorker_FromQuality
    {
        public RitualOutcomeEffectWorker_RRCommunalFeast() { }
        public RitualOutcomeEffectWorker_RRCommunalFeast(RitualOutcomeEffectDef def) : base(def) { }

        protected override void ApplyExtraOutcome(
            Dictionary<Pawn, int> totalPresence,
            LordJob_Ritual jobRitual,
            RitualOutcomePossibility outcome,
            out string extraOutcomeDesc,
            ref LookTargets letterLookTargets)
        {
            extraOutcomeDesc = null;
            if (totalPresence == null || totalPresence.Count == 0)
                return;

            float fullnessFill = outcome.positivityIndex <= -1 ? 0.35f
                : (outcome.positivityIndex == 1 ? 0.85f : 1.10f);
            float bonusKilos = outcome.positivityIndex <= -1 ? 0f
                : (outcome.positivityIndex == 1 ? 4f : 9f);

            int fedCount = 0;
            foreach (Pawn attendee in totalPresence.Keys)
            {
                if (attendee == null || attendee.Dead || !attendee.RaceProps.Humanlike)
                    continue;
                if (attendee.needs?.food != null)
                    attendee.needs.food.CurLevel = attendee.needs.food.MaxLevel;

                var fnd = attendee.TryGetComp<FullnessAndDietStats_ThingComp>();
                if (fnd != null && !fnd.Disabled)
                {
                    fnd.CurrentFullness = Mathf.Max(fnd.CurrentFullness, fnd.SoftLimit * fullnessFill);
                    if (bonusKilos > 0f)
                        Utilities.HediffUtility.QueueWeightGain(attendee, bonusKilos);
                    fedCount++;
                }

                if (outcome.Positive)
                {
                    WeightConditioningUtility.ApplyConditioningPulse(attendee, outcome.BestPositiveOutcome(jobRitual) ? 18f : 9f, pamperedOrStabilized: true, forcedMode: false, canTriggerGorgingBreak: false);
                }
            }

            if (outcome.Positive)
            {
                float feastData = (outcome.BestPositiveOutcome(jobRitual) ? 28f : 14f) + fedCount * 2f;
                GameComponent_IFPResearch.Instance?.AddData(feastData, $"Communal Feast metabolic observations ({fedCount} guests)", notify: false);
                extraOutcomeDesc = $"Every guest ate to capacity (+{bonusKilos:F0} kg) and the kitchen logged +{feastData:F0} IFP Experimental Data.";
            }
            else
            {
                extraOutcomeDesc = "The feast was modest, though everyone still had a warm plate.";
            }
        }
    }

    /// <summary>
    /// Automatically grants Feeder role &amp; Communal Feast ritual to player ideoligions carrying `RR_Feeder`
    /// (matching GameComponent_RRFeedeesPrecepts).
    /// </summary>
    public class GameComponent_RRFeederPrecepts : GameComponent
    {
        static readonly string[] PreceptNames = { "RR_IdeoRole_MetabolicTechnician", "RR_CommunalFeast" };

        HashSet<int> handled = new HashSet<int>();

        public GameComponent_RRFeederPrecepts(Game game) { }

        public override void LoadedGame() => EnsurePrecepts();
        public override void StartedNewGame() => EnsurePrecepts();

        public override void GameComponentTick()
        {
            if (Find.TickManager.TicksGame % 2500 == 0)
                EnsurePrecepts();
        }

        private void EnsurePrecepts()
        {
            if (!ModsConfig.IdeologyActive || Faction.OfPlayerSilentFail?.ideos == null)
                return;
            MemeDef meme = DefDatabase<MemeDef>.GetNamedSilentFail(FeederIdeologyUtility.FeederMemeDefName);
            if (meme == null)
                return;

            foreach (Ideo ideo in Faction.OfPlayer.ideos.AllIdeos)
            {
                if (!ideo.HasMeme(meme) || handled.Contains(ideo.id))
                    continue;
                handled.Add(ideo.id);
                foreach (string name in PreceptNames)
                {
                    PreceptDef def = DefDatabase<PreceptDef>.GetNamedSilentFail(name);
                    if (def == null || ideo.HasPrecept(def))
                        continue;
                    ideo.AddPrecept(PreceptMaker.MakePrecept(def), init: true, null, def.ritualPatternBase);
                }
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref handled, "handledFeederIdeos", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && handled == null)
                handled = new HashSet<int>();
        }
    }
}
