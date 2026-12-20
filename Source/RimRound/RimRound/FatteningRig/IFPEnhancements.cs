using RimRound.Comps;
using RimRound.FeedingTube;
using RimRound.Hediffs;
using RimRound.Utilities;
using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using Verse.Sound;
using HediffUtility = RimRound.Utilities.HediffUtility;

namespace RimRound.FatteningRig
{
    // =========================================================================
    // 1. TIERED OPINION-AWARE THOUGHTWORKERS (IV-BLOATED & BLOWOUT AFTERMATH)
    // =========================================================================

    /// <summary>
    /// 9-stage tiered moodlet for RR_SalineDistension (3 severity tiers x 3 attitude brackets):
    ///  0..2 = Averse (Hate / Dislike): -4 / -9 / -15
    ///  3..5 = Neutral (NeutralMinus / Neutral / NeutralPlus): 0 / -3 / -7
    ///  6..8 = Enthusiastic (Like / Love / Fanatical / Extreme / Feedee meme): +3 / +7 / +11
    /// Works both on the IFP (validWhileDespawned=true) and while waddling around off-pad.
    /// </summary>
    public class ThoughtWorker_SalineDistension : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p == null || p.Dead || p.health?.hediffSet == null)
                return ThoughtState.Inactive;

            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail("RR_SalineDistension");
            if (def == null)
                return ThoughtState.Inactive;

            Hediff h = p.health.hediffSet.GetFirstHediffOfDef(def);
            if (h == null || h.Severity < 0.01f)
                return ThoughtState.Inactive;

            int sevTier = h.Severity >= 0.75f ? 2 : (h.Severity >= 0.38f ? 1 : 0);
            int bracket = GetAttitudeBracket(p);

            // Warm Nutri-Gel Polymer (purity >= 0.65) feels gentler for Neutral pawns at low-to-mid bloat.
            var comp = (h as HediffWithComps)?.TryGetComp<HediffComp_SalineDistension>();
            if (comp != null && comp.polymerPurity >= 0.65f && bracket == 1 && sevTier == 1)
                sevTier = 0;

            return ThoughtState.ActiveAtStage(bracket * 3 + sevTier);
        }

        internal static int GetAttitudeBracket(Pawn p)
        {
            WeightOpinion op = WeightOpinionUtility.DisplayedOpinion(p);
            if (op >= WeightOpinion.Like || HasFeedeeMeme(p))
                return 2;
            if (op <= WeightOpinion.Dislike)
                return 0;
            return 1;
        }

        internal static bool HasFeedeeMeme(Pawn p)
        {
            if (p?.Ideo?.memes == null)
                return false;
            for (int i = 0; i < p.Ideo.memes.Count; i++)
            {
                string dn = p.Ideo.memes[i]?.defName;
                if (dn == "RR_FoodSupremacy" || dn == "RR_Feedee" || dn == "RR_Gluttony")
                    return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Opinion-aware post-blowout moodlet for RR_BlowoutAftermath:
    ///  0 = Averse (-9 decompression shock)
    ///  1 = Neutral (-2 post-blowout daze)
    ///  2 = Enthusiastic (+9 exhilarating blowout rush)
    /// </summary>
    public class ThoughtWorker_BlowoutAftermath : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p == null || p.Dead || p.health?.hediffSet == null)
                return ThoughtState.Inactive;

            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail("RR_BlowoutAftermath");
            if (def == null)
                return ThoughtState.Inactive;

            Hediff h = p.health.hediffSet.GetFirstHediffOfDef(def);
            if (h == null || h.Severity < 0.01f)
                return ThoughtState.Inactive;

            return ThoughtState.ActiveAtStage(ThoughtWorker_SalineDistension.GetAttitudeBracket(p));
        }
    }

    // =========================================================================
    // 2. IFP VOCALIZATIONS, WEIGHT-STAGE REACTIONS, WATCHER BANTER & BLOWOUT
    // =========================================================================

    public static class IFPVocalizationUtility
    {
        private static readonly Dictionary<int, int> nextTalkTickByPawn = new Dictionary<int, int>();
        private static readonly Dictionary<int, int> nextBanterTickByPlatform = new Dictionary<int, int>();

        private static readonly string[] LinesFeedingLove =
        {
            "*glug*... mmm, keep it coming!",
            "*mmph*... getting so wonderfully round...",
            "*gulp*... don't slow down!",
            "So rich and warm... *happy sigh*",
            "*glug-glug*... I can feel myself swelling~",
            "More, please... *mmph*"
        };

        private static readonly string[] LinesFeedingLike =
        {
            "*gulp*... whoa, that's thick...",
            "*mmph*... my belly's growing so fast...",
            "*urp*... okay, maybe a little more...",
            "*glug*... surprisingly tasty..."
        };

        private static readonly string[] LinesFeedingNeutral =
        {
            "*glug*... steady now...",
            "*huff*... getting pretty heavy...",
            "*gulp*... how much is left in that tank?",
            "*mmph*... so full..."
        };

        private static readonly string[] LinesFeedingAverse =
        {
            "*mmph!*... slow the pump down!",
            "*cough*... I'm already huge!",
            "*groan*... someone unstrap me...",
            "*glug*... n-no more, please!"
        };

        private static readonly string[] LinesSalineLove =
        {
            "*slosh*... so heavy and warm~",
            "I can feel it sloshing with every breath...",
            "*mmh*... warm gel filling every inch!",
            "*giggle*... like a giant waterbed~"
        };

        private static readonly string[] LinesSalineNeutral =
        {
            "*slosh*... ugh, I feel waterlogged...",
            "*huff*... everything wobbles when I breathe...",
            "*blub*... so much fluid pressure..."
        };

        private static readonly string[] LinesSalineAverse =
        {
            "*slosh*... turn the IV down!",
            "*groan*... I feel like an overfilled balloon!",
            "*huff*... this pressure is unreal!"
        };

        private static readonly string[] LinesStrainLove =
        {
            "*creak*... m-mph, stretched so tight~",
            "*huff*... s-so full it's humming!",
            "*mmph!*... right at the edge—don't stop!"
        };

        private static readonly string[] LinesStrainNeutral =
        {
            "*creak*... m-mph, tight...!",
            "*huff*... stretching way past comfortable...",
            "*groan*... watch that pressure gauge!"
        };

        private static readonly string[] LinesStrainAverse =
        {
            "*CREAK*... too much! Ease off!",
            "*gasp*... I'm gonna pop if you don't slow down!",
            "*whimper*... my belly can't take much more!"
        };

        private static readonly string[] LinesExtracting =
        {
            "*whimper*... feeling so hollow...",
            "H-hey! Give my weight back!",
            "*groan*... suddenly starving...",
            "*huff*... shrinking already?!"
        };

        private static readonly string[] LinesDairy =
        {
            "*mmh*... that vacuum harness feels nice...",
            "*blush*... warm cream coming right out~",
            "*sigh*... feels so good relieving the pressure..."
        };

        private static readonly string[] LinesIdleCozy =
        {
            "*gurgle*... digesting so smoothly...",
            "*sigh*... cozy on this cradle...",
            "*urp*... room for another batch soon~"
        };

        private static readonly string[] LinesWatcherQuips =
        {
            "Looking gorgeously plump today!",
            "Look at that belly swell~",
            "Cranking the flow up a notch for you!",
            "That's our colony's pride and joy!",
            "Growing bigger every hour—keep it up!",
            "Those straps are working overtime~"
        };

        private static readonly string[] LinesOccupantReplyLove =
        {
            "Hehe~ watch me grow even bigger!",
            "*blush*... don't stop watching~",
            "Mmm~ best seat in the colony!"
        };

        private static readonly string[] LinesOccupantReplyNeutral =
        {
            "*huff*... glad someone's enjoying the view...",
            "Mind checking the pressure gauge while you're here?"
        };

        private static readonly string[] LinesOccupantReplyAverse =
        {
            "Stop staring and unstrap me already!",
            "*groan*... you're enjoying this way too much..."
        };

        public static void ClearCooldowns()
        {
            nextTalkTickByPawn.Clear();
            nextBanterTickByPlatform.Clear();
        }

        private static string Pick(string[] arr) => arr[Rand.Range(0, arr.Length)];

        private static Vector3 SpeechPos(Building_FatteningPlatform platform)
        {
            if (platform == null)
                return Vector3.zero;
            float scale = Mathf.Max(1f, platform.CurrentPadScale);
            return platform.DrawPos + new Vector3(Rand.Range(-0.35f, 0.35f), 0f, 0.65f * Mathf.Min(scale, 2.2f));
        }

        public static void TickOccupantVocalizations(Building_FatteningPlatform platform, Pawn held)
        {
            if (platform == null || held == null || held.Dead || platform.Map == null)
                return;
            if (held.health?.capacities != null && held.health.capacities.GetLevel(PawnCapacityDefOf.Consciousness) < 0.35f)
                return;

            // Play native RimRound swallow sounds while actively pumping!
            if (platform.IsPumpingRecently && !platform.Extracting)
            {
                AutoFeederMode swallowMode = platform.mode >= FatteningPlatformMode.Overload
                    ? AutoFeederMode.maxgain
                    : (platform.mode == FatteningPlatformMode.Stretch ? AutoFeederMode.gain : AutoFeederMode.maintain);
                SoundDef swallowSfx = SoundUtility.GetSwallowSoundByWeightOpinionAndGender(held, swallowMode);
                if (swallowSfx != null)
                    SoundUtility.PlayOneShotForPawnIfNotWaiting(held, swallowSfx, Rand.Range(4.5f, 9.0f));
            }

            int now = Find.TickManager?.TicksGame ?? 0;
            if (nextTalkTickByPawn.TryGetValue(held.thingIDNumber, out int nextTick) && now < nextTick)
                return;

            nextTalkTickByPawn[held.thingIDNumber] = now + Rand.Range(1150, 2100);

            int bracket = ThoughtWorker_SalineDistension.GetAttitudeBracket(held);
            float strain = platform.GetStructuralStrainPercent();
            float saline = platform.GetSalineBloatPercent();

            string line;
            Color col = Color.white;

            if (platform.blowoutCooldownTicks > 0)
            {
                line = bracket == 2 ? "*pant*... whoa, what a rush~!" : (bracket == 0 ? "*cough*... turn that valve OFF!" : "*gasp*... s-so much pressure vented...");
                col = new Color(0.55f, 0.95f, 0.98f);
            }
            else if (platform.Extracting)
            {
                line = Pick(LinesExtracting);
                col = new Color(1.0f, 0.78f, 0.42f);
            }
            else if (strain >= 0.55f)
            {
                line = bracket == 2 ? Pick(LinesStrainLove) : (bracket == 0 ? Pick(LinesStrainAverse) : Pick(LinesStrainNeutral));
                col = bracket == 0 ? new Color(1.0f, 0.58f, 0.46f) : new Color(1.0f, 0.78f, 0.54f);
            }
            else if (saline >= 0.45f && Rand.Chance(0.45f))
            {
                line = bracket == 2 ? Pick(LinesSalineLove) : (bracket == 0 ? Pick(LinesSalineAverse) : Pick(LinesSalineNeutral));
                col = new Color(0.58f, 0.92f, 0.98f);
            }
            else if (platform.DairyFlow && Rand.Chance(0.35f))
            {
                line = Pick(LinesDairy);
                col = new Color(1.0f, 0.94f, 0.80f);
            }
            else if (platform.IsPumpingRecently)
            {
                WeightOpinion op = WeightOpinionUtility.DisplayedOpinion(held);
                if (op >= WeightOpinion.Love || ThoughtWorker_SalineDistension.HasFeedeeMeme(held))
                {
                    line = Pick(LinesFeedingLove);
                    col = new Color(1.0f, 0.80f, 0.92f);
                }
                else if (op >= WeightOpinion.NeutralPlus)
                {
                    line = Pick(LinesFeedingLike);
                    col = new Color(1.0f, 0.88f, 0.76f);
                }
                else if (op <= WeightOpinion.Dislike)
                {
                    line = Pick(LinesFeedingAverse);
                    col = new Color(1.0f, 0.62f, 0.58f);
                }
                else
                {
                    line = Pick(LinesFeedingNeutral);
                }
            }
            else if (platform.GetComfortLevel() >= 0.70f && bracket >= 1)
            {
                line = Pick(LinesIdleCozy);
                col = new Color(0.86f, 0.96f, 0.86f);
            }
            else
            {
                return;
            }

            MoteMaker.ThrowText(SpeechPos(platform), platform.Map, line, col, 3.8f);

            // Subtle visual mood/effort micro-fleck accompanying vocalization
            if (bracket == 2 && platform.IsPumpingRecently && Rand.Chance(0.35f))
                FleckMaker.ThrowMetaIcon(platform.Position, platform.Map, FleckDefOf.Heart);
        }

        public static void OnWeightStageAdvanced(Building_FatteningPlatform platform, Pawn held, BodyTypeDef newBody)
        {
            if (platform == null || held == null || held.Dead || platform.Map == null)
                return;

            platform.stageUpJoltTicks = 32;

            SoundDef bwomf = DefDatabase<SoundDef>.GetNamedSilentFail("RR_Bwomf_3")
                ?? DefDatabase<SoundDef>.GetNamedSilentFail("RR_Stretch_3");
            bwomf?.PlayOneShot(SoundInfo.InMap(new TargetInfo(platform.Position, platform.Map)));

            int bracket = ThoughtWorker_SalineDistension.GetAttitudeBracket(held);
            string msg = bracket == 2
                ? "*BWOMF!* Growing even bigger~!"
                : (bracket == 0 ? "*BWOMF!* N-no, another size up?!" : "*BWOMF!* Whoa, the straps tightened!");
            Color col = bracket == 2 ? new Color(1.0f, 0.76f, 0.94f)
                : (bracket == 0 ? new Color(1.0f, 0.52f, 0.45f) : new Color(1.0f, 0.88f, 0.58f));

            MoteMaker.ThrowText(SpeechPos(platform), platform.Map, msg, col, 4.2f);
            FleckMaker.ThrowDustPuffThick(platform.DrawPos, platform.Map, 1.35f, new Color(1.0f, 0.82f, 0.92f, 0.48f));
            if (bracket == 2)
                FleckMaker.ThrowMetaIcon(platform.Position, platform.Map, FleckDefOf.Heart);
        }

        public static void TryDoWatcherBanter(Pawn watcher, Building_FatteningPlatform platform, Pawn held)
        {
            if (watcher == null || platform == null || held == null || held.Dead || platform.Map == null)
                return;

            int now = Find.TickManager?.TicksGame ?? 0;
            if (nextBanterTickByPlatform.TryGetValue(platform.thingIDNumber, out int nextTick) && now < nextTick)
                return;
            nextBanterTickByPlatform[platform.thingIDNumber] = now + Rand.Range(420, 720);

            MoteMaker.ThrowText(watcher.DrawPos + new Vector3(0f, 0f, 0.55f), platform.Map, Pick(LinesWatcherQuips), new Color(0.95f, 0.86f, 1.0f), 3.6f);

            int bracket = ThoughtWorker_SalineDistension.GetAttitudeBracket(held);
            string reply = bracket == 2 ? Pick(LinesOccupantReplyLove)
                : (bracket == 0 ? Pick(LinesOccupantReplyAverse) : Pick(LinesOccupantReplyNeutral));
            Color replyCol = bracket == 2 ? new Color(1.0f, 0.80f, 0.92f)
                : (bracket == 0 ? new Color(1.0f, 0.62f, 0.58f) : new Color(0.92f, 0.92f, 0.92f));
            MoteMaker.ThrowText(SpeechPos(platform), platform.Map, reply, replyCol, 4.0f);

            // Bump social warmth if the occupant likes being pampered
            if (bracket >= 1 && held.needs?.mood?.thoughts?.memories != null)
            {
                ThoughtDef chitchat = DefDatabase<ThoughtDef>.GetNamedSilentFail("Chitchat");
                if (chitchat != null)
                    held.needs.mood.thoughts.memories.TryGainMemory(chitchat, watcher);
            }
        }

        /// <summary>
        /// Full substantive Hydro-Gel / IV Pressure Blowout:
        /// - Locks in 15% of vented Nutri-Gel polymer mass as real permanent adipose weight!
        /// - Vents 45% temporary fluid bloat & advances permanent RR_StretchedBeyond (+1 tier).
        /// - Inflicts RR_BlowoutAftermath (+35% elasticity, +25% digestion, -15% move, opinion-aware mood).
        /// - Plays layered pop/slosh SFX, multi-ring cyan mist + sparks, radial RR_Filth_HydroGel puddles.
        /// - Splashes & briefly stumbles nearby pawns within 3.8 tiles with RR_Thought_SplashedByBlowout.
        /// - Starts 30-second relief-valve steam venting cooldown & pays out bonus Metabolic Data telemetry!
        /// </summary>
        public static void TriggerHydroGelBlowout(Building_FatteningPlatform platform, Pawn held, HediffComp_SalineDistension comp, float purity)
        {
            if (platform == null || held == null || comp == null)
                return;

            Map map = platform.Map;
            float dumpedFluidSev = comp.injectedWeightSeverity * 0.45f;

            // 1. Convert 15% of vented Nutri-Gel polymer mass into real permanent weight gain!
            float permanentBonusKg = 0f;
            if (purity >= 0.45f && dumpedFluidSev > 0.001f)
            {
                float permSev = dumpedFluidSev * 0.15f * Mathf.Clamp01(purity);
                HediffUtility.AddHediffSeverity(
                    Defs.HediffDefOf.RimRound_Weight,
                    held,
                    permSev,
                    triggerMessages: false,
                    useWeightMultipliers: false);
                permanentBonusKg = HediffUtility.SeverityToKilosWithoutBaseWeight(permSev);
            }

            // 2. Bleed 45% temporary fluid bloat + advance permanent RR_StretchedBeyond!
            comp.BleedFraction(0.45f);
            int beforeStretch = Hediff_RROverfilled.StretchedLevel(held);
            HediffComp_SalineDistension.TryAdvanceNativeStretch(held);
            int afterStretch = Hediff_RROverfilled.StretchedLevel(held);
            bool gainedStretchTier = afterStretch > beforeStretch;

            // 3. Apply RR_BlowoutAftermath hediff
            HediffDef afterDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_BlowoutAftermath");
            if (afterDef != null && held.health != null)
            {
                Hediff existing = held.health.hediffSet?.GetFirstHediffOfDef(afterDef);
                if (existing != null)
                    existing.Severity = 1.0f;
                else
                {
                    Hediff nh = HediffMaker.MakeHediff(afterDef, held);
                    nh.Severity = 1.0f;
                    held.health.AddHediff(nh);
                }
            }

            // 4. Platform valve cooldown & step-down
            platform.salinePressureLevel = 1;
            platform.blowoutCooldownTicks = 1800; // 30s of hissing relief-valve steam venting!
            platform.stageUpJoltTicks = 45;

            // 5. Audio + multi-ring mist + sparks + radial Hydro-Gel splatter + drenching nearby pawns!
            if (map != null)
            {
                SoundDef popSfx = DefDatabase<SoundDef>.GetNamedSilentFail("RR_Stretch_5")
                    ?? DefDatabase<SoundDef>.GetNamedSilentFail("RR_SludgePop");
                SoundDef bwomfSfx = DefDatabase<SoundDef>.GetNamedSilentFail("RR_Bwomf_4");
                popSfx?.PlayOneShot(SoundInfo.InMap(new TargetInfo(platform.Position, map)));
                bwomfSfx?.PlayOneShot(SoundInfo.InMap(new TargetInfo(platform.Position, map)));

                Color gelColor = purity >= 0.5f
                    ? new Color(0.32f, 0.92f, 0.72f, 0.78f)
                    : new Color(0.42f, 0.86f, 0.96f, 0.78f);
                FleckMaker.ThrowDustPuffThick(platform.DrawPos, map, 2.8f, gelColor);
                FleckMaker.ThrowMicroSparks(platform.DrawPos, map);
                for (int k = 0; k < 6; k++)
                {
                    float ang = k * (Mathf.PI * 2f / 6f);
                    Vector3 puffPos = platform.DrawPos + new Vector3(Mathf.Cos(ang) * 1.4f, 0f, Mathf.Sin(ang) * 1.4f);
                    FleckMaker.ThrowDustPuffThick(puffPos, map, 1.5f, gelColor);
                }

                ThingDef gelFilth = DefDatabase<ThingDef>.GetNamedSilentFail("RR_Filth_HydroGel") ?? ThingDefOf.Filth_Water;
                int puddles = 0;
                foreach (IntVec3 c in GenRadial.RadialCellsAround(platform.Position, 3.0f, useCenter: false))
                {
                    if (puddles >= 8) break;
                    if (!c.InBounds(map) || !c.Walkable(map) || !Rand.Chance(0.42f)) continue;
                    if (FilthMaker.TryMakeFilth(c, map, gelFilth, Rand.RangeInclusive(1, 2)))
                        puddles++;
                }

                // Splash nearby pawns within 3.8 cells!
                ThoughtDef splashHappy = DefDatabase<ThoughtDef>.GetNamedSilentFail("RR_Thought_SplashedByBlowout_Happy");
                ThoughtDef splashAnnoyed = DefDatabase<ThoughtDef>.GetNamedSilentFail("RR_Thought_SplashedByBlowout_Annoyed");
                foreach (Pawn bystander in map.mapPawns.AllPawnsSpawned)
                {
                    if (bystander == null || bystander.Dead || bystander == held || !bystander.RaceProps.Humanlike)
                        continue;
                    if (bystander.Position.DistanceTo(platform.Position) > 3.8f)
                        continue;

                    bystander.stances?.stunner?.StunFor(45, platform, addBattleLog: false, showMote: true);
                    FleckMaker.ThrowDustPuffThick(bystander.DrawPos, map, 1.1f, gelColor);
                    MoteMaker.ThrowText(bystander.DrawPos + new Vector3(0f, 0f, 0.5f), map, "*SPLASH!*", gelColor, 3.2f);

                    if (bystander.needs?.mood?.thoughts?.memories != null)
                    {
                        bool likesIt = ThoughtWorker_SalineDistension.GetAttitudeBracket(bystander) == 2
                            || FeederIdeologyUtility.PawnHasFeederMeme(bystander);
                        ThoughtDef td = likesIt ? splashHappy : splashAnnoyed;
                        if (td != null)
                            bystander.needs.mood.thoughts.memories.TryGainMemory(td);
                    }
                }

                int bracket = ThoughtWorker_SalineDistension.GetAttitudeBracket(held);
                string cry = bracket == 2 ? "*WHOOSH!* Ohh—that felt INCREDIBLE~!"
                    : (bracket == 0 ? "*WHOOSH!* Gah! I'm soaked—shut it off!" : "*WHOOSH!* W-whoa, my head's spinning!");
                MoteMaker.ThrowText(SpeechPos(platform), map, cry, gelColor, 4.5f);
            }

            // 6. Telemetry data payout for surviving an over-pressurization blowout!
            float dataBonus = 14f * platform.GetExperimentalDataMultiplier() * platform.GetHardwareMultiplier();
            GameComponent_IFPResearch.Instance?.AddData(
                dataBonus,
                $"Hydro-Gel Relief Blowout telemetry on {held.LabelShort} ({platform.UnitDisplayName})",
                notify: false);

            string extras = "";
            if (gainedStretchTier) extras += $" +1 Stretch Tier ({afterStretch})";
            if (permanentBonusKg >= 0.5f) extras += $" • +{permanentBonusKg:F1} kg polymer absorbed";
            Messages.Message(
                $"{platform.UnitDisplayName}: Hydro-Gel pressure blowout on {held.LabelShort}! Relief valves vented 45% fluid bloat (+{dataBonus:F1} Metabolic Data{extras}). Venting cooldown active (30s).",
                new LookTargets(platform),
                MessageTypeDefOf.CautionInput);
        }
    }

    // =========================================================================
    // 3. LIVE VISIBLE IFP MODULE SPRITE ATTACHMENTS (VQE - The Generator Pattern)
    //    Uses dedicated Core/Odyssey-styled Cutout PNG sprites under
    //    1.6/Textures/Things/Building/FatteningRig/Modules/ attached via
    //    altitude-stepped overlays + animated rotation (MaintArm) and live hoses.
    // =========================================================================

    [StaticConstructorOnStartup]
    public static class IFPModuleVisuals
    {
        private const string ModTexRoot = "Things/Building/FatteningRig/Modules/";

        // Dedicated RimWorld Cutout sprite materials for every installable IFP module
        private static readonly Material MatHydraulicCorner = MaterialPool.MatFrom(ModTexRoot + "RR_IFPMod_HydraulicCorner", ShaderDatabase.Cutout);
        private static readonly Material MatSlurryRegulator = MaterialPool.MatFrom(ModTexRoot + "RR_IFPMod_SlurryRegulator", ShaderDatabase.Cutout);
        private static readonly Material MatMetabolicCoil = MaterialPool.MatFrom(ModTexRoot + "RR_IFPMod_MetabolicCoil", ShaderDatabase.Cutout);
        private static readonly Material MatSalineCanisters = MaterialPool.MatFrom(ModTexRoot + "RR_IFPMod_SalineCanisters", ShaderDatabase.Cutout);
        private static readonly Material MatPharmaBus = MaterialPool.MatFrom(ModTexRoot + "RR_IFPMod_PharmaBus", ShaderDatabase.Cutout);
        private static readonly Material MatBioscannerBar = MaterialPool.MatFrom(ModTexRoot + "RR_IFPMod_BioscannerBar", ShaderDatabase.Cutout);
        private static readonly Material MatSmartController = MaterialPool.MatFrom(ModTexRoot + "RR_IFPMod_SmartController", ShaderDatabase.Cutout);
        private static readonly Material MatMaintTurret = MaterialPool.MatFrom(ModTexRoot + "RR_IFPMod_MaintTurret", ShaderDatabase.Cutout);
        private static readonly Material MatMaintArm = MaterialPool.MatFrom(ModTexRoot + "RR_IFPMod_MaintArm", ShaderDatabase.Cutout);
        private static readonly Material MatDairyExtractor = MaterialPool.MatFrom(ModTexRoot + "RR_IFPMod_DairyExtractor", ShaderDatabase.Cutout);
        private static readonly Material MatCaloriumSiphon = MaterialPool.MatFrom(ModTexRoot + "RR_IFPMod_CaloriumSiphon", ShaderDatabase.Cutout);
        private static readonly Material MatAnomalyNode = MaterialPool.MatFrom(ModTexRoot + "RR_IFPMod_AnomalyNode", ShaderDatabase.Cutout);
        private static readonly Material MatSpacerPylon = MaterialPool.MatFrom(ModTexRoot + "RR_IFPMod_SpacerPylon", ShaderDatabase.Cutout);
        private static readonly Material MatBioHarvester = MaterialPool.MatFrom(ModTexRoot + "RR_IFPMod_BioHarvester", ShaderDatabase.Cutout);

        // Dynamic animated beam / hose accent materials (only for live energy/fluid motion)
        private static readonly Material ScanLaserMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.28f, 0.95f, 0.96f, 0.22f));
        private static readonly Material ScanLaserCoreMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.56f, 1.0f, 1.0f, 0.58f));
        private static readonly Material FluxMagentaMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.92f, 0.34f, 0.86f, 0.85f));
        private static readonly Material CaloriumGoldMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.94f, 0.68f, 0.26f, 0.95f));
        private static readonly Material MilkWhiteMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.96f, 0.94f, 0.88f, 0.95f));
        private static readonly Material ChocoMilkMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.52f, 0.32f, 0.18f, 0.95f));
        private static readonly Material CreamGoldMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.98f, 0.82f, 0.42f, 0.95f));

        private static void DrawAttachment(Vector3 pos, Vector2 size, Material mat, float rotDeg = 0f)
        {
            if (mat == null)
                return;
            Quaternion q = rotDeg == 0f ? Quaternion.identity : Quaternion.AngleAxis(rotDeg, Vector3.up);
            Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(pos, q, new Vector3(size.x, 1f, size.y)), mat, 0);
        }

        public static void DrawInstalledModules(Building_FatteningPlatform p, Vector3 drawLoc, float padScale, float t)
        {
            if (p == null || p.installedModules == null || p.installedModules.Count == 0)
                return;

            float rim = 1.32f * padScale;
            float s = Mathf.Clamp(Mathf.Sqrt(padScale), 1f, 1.85f);
            bool active = p.Powered;

            // Base altitude step cleanly above the IFP chassis (same layered altitude pattern as VQE Building_Genetron)
            float yDeck = drawLoc.y + 0.025f;
            float yRim = drawLoc.y + 0.105f;
            float yTop = drawLoc.y + 0.130f;

            // 1. Metabolic Accelerator: recessed brushed-steel thermal heating strips inside left & right deck floor
            if (p.HasModule(IFPModuleId.MetabolicAccelerator))
            {
                Vector2 coilSz = new Vector2(0.46f * s, 1.05f * padScale);
                DrawAttachment(new Vector3(drawLoc.x - 0.96f * padScale, yDeck, drawLoc.z), coilSz, MatMetabolicCoil);
                DrawAttachment(new Vector3(drawLoc.x + 0.96f * padScale, yDeck, drawLoc.z), coilSz, MatMetabolicCoil);
            }

            // 2. Adaptive Hydraulic Frame: heavy chamfered corner ram clamps on all 4 corners
            if (p.HasModule(IFPModuleId.AdaptiveHydraulicFrame))
            {
                float cOff = 1.24f * padScale;
                Vector2 cSz = new Vector2(0.56f * s, 0.56f * s);
                DrawAttachment(new Vector3(drawLoc.x - cOff, yRim, drawLoc.z + cOff), cSz, MatHydraulicCorner);
                DrawAttachment(new Vector3(drawLoc.x + cOff, yRim, drawLoc.z + cOff), cSz, MatHydraulicCorner);
                DrawAttachment(new Vector3(drawLoc.x + cOff, yRim, drawLoc.z - cOff), cSz, MatHydraulicCorner);
                DrawAttachment(new Vector3(drawLoc.x - cOff, yRim, drawLoc.z - cOff), cSz, MatHydraulicCorner);
            }

            // 3. West Rim (3 exclusive non-overlapping slots: Upper +0.62, Mid +0.08, Lower -0.58)
            // 3a. Reverse Calorium Extraction Unit (Upper-West)
            if (p.HasModule(IFPModuleId.CaloriumExtractionUnit))
            {
                Vector3 cPos = new Vector3(drawLoc.x - rim, yRim + 0.008f, drawLoc.z + 0.62f * padScale);
                DrawAttachment(cPos, new Vector2(0.54f * s, 0.54f * s), MatCaloriumSiphon);

                if (p.Occupied && p.Extracting)
                {
                    Vector3 belly = new Vector3(drawLoc.x - 0.10f * s, drawLoc.y + 0.125f, drawLoc.z - 0.06f * s);
                    float w = 0.085f + 0.022f * Mathf.Sin(t * 10f);
                    GenDraw.DrawLineBetween(belly, cPos + Vector3.up * 0.01f, CaloriumGoldMat, w);
                }
            }

            // 3b. Precision Slurry Regulator (Mid-West, bolted onto the feed hose port)
            if (p.HasModule(IFPModuleId.PrecisionSlurryRegulator))
            {
                Vector3 regPos = new Vector3(drawLoc.x - rim, yRim + 0.010f, drawLoc.z + 0.08f * padScale);
                float pulse = p.IsPumpingRecently ? (1f + 0.025f * Mathf.Sin(t * 8f)) : 1f;
                DrawAttachment(regPos, new Vector2(0.56f * s * pulse, 0.56f * s * pulse), MatSlurryRegulator);
            }

            // 3c. Dairy Vacuum Extractor (Lower-West, with dynamic tier-colored milking tube!)
            if (p.HasModule(IFPModuleId.DairyVacuumExtractor))
            {
                Vector3 dPos = new Vector3(drawLoc.x - rim, yRim + 0.008f, drawLoc.z - 0.58f * padScale);
                DrawAttachment(dPos, new Vector2(0.54f * s, 0.54f * s), MatDairyExtractor);

                if (p.Occupied && p.Running)
                {
                    Material dairyMat = MilkWhiteMat;
                    DairyOutputRecipe tier = LactationTiersUtility.ResolveOutputTier(
                        p.HeldPawn, p.dairyOutputRecipe, p.HasModule(IFPModuleId.PharmaInfusionBus), out _);
                    if (tier == DairyOutputRecipe.ChocolateMilk) dairyMat = ChocoMilkMat;
                    else if (tier == DairyOutputRecipe.HoneyGluttoniumCream) dairyMat = CreamGoldMat;

                    Vector3 chestTarget = new Vector3(drawLoc.x - 0.18f * s, drawLoc.y + 0.115f, drawLoc.z + 0.02f * s);
                    float pulseW = p.DairyFlow ? (0.065f + 0.02f * Mathf.Sin(t * 9f)) : 0.048f;
                    GenDraw.DrawLineBetween(dPos + new Vector3(0.16f * s, 0.01f, 0f), chestTarget, dairyMat, pulseW);
                }
            }

            // 4. East Rim (3 exclusive non-overlapping slots: Upper +0.62, Mid +0.05, Lower -0.58)
            // 4a. Parenteral Saline Bypass (Upper-East: twin cyan & aqua IV canisters)
            if (p.HasModule(IFPModuleId.ParenteralSalineBypass))
            {
                Vector3 ivBase = new Vector3(drawLoc.x + rim, yRim + 0.008f, drawLoc.z + 0.62f * padScale);
                DrawAttachment(ivBase, new Vector2(0.56f * s, 0.56f * s), MatSalineCanisters);
            }

            // 4b. Pharma Infusion Bus (Mid-East: 3-vial medical dosing rack)
            if (p.HasModule(IFPModuleId.PharmaInfusionBus))
            {
                Vector3 phBase = new Vector3(drawLoc.x + rim, yRim + 0.008f, drawLoc.z + 0.05f * padScale);
                DrawAttachment(phBase, new Vector2(0.52f * s, 0.52f * s), MatPharmaBus);
            }

            // 4c. Automated Maintenance Bus (Lower-East: oxide-maroon turret + rotating articulated scrubber arm!)
            if (p.HasModule(IFPModuleId.AutomatedMaintenance))
            {
                Vector3 mount = new Vector3(drawLoc.x + rim, yRim + 0.010f, drawLoc.z - 0.58f * padScale);
                DrawAttachment(mount, new Vector2(0.48f * s, 0.48f * s), MatMaintTurret);
                float armRot = active ? (Mathf.Sin(t * 1.85f) * 34f) : 0f;
                DrawAttachment(mount + Vector3.up * 0.012f, new Vector2(0.68f * s, 0.68f * s), MatMaintArm, armRot);
            }

            // 4d. Automated Bio-Excision Arm (South-East surgical rim housing)
            if (p.HasModule(IFPModuleId.BioHarvestingArm))
            {
                Vector3 bhPos = new Vector3(drawLoc.x + 0.64f * padScale, yRim + 0.012f, drawLoc.z - 1.24f * padScale);
                float bhPulse = p.BioHarvestFlow ? (1f + 0.04f * Mathf.Sin(t * 12f)) : 1f;
                DrawAttachment(bhPos, new Vector2(0.56f * s * bhPulse, 0.50f * s * bhPulse), MatBioHarvester);
                if (p.BioHarvestFlow && p.Occupied)
                {
                    Vector3 target = new Vector3(drawLoc.x + 0.14f * s, drawLoc.y + 0.125f, drawLoc.z - 0.12f * s);
                    GenDraw.DrawLineBetween(bhPos + Vector3.up * 0.01f, target, ScanLaserCoreMat, 0.055f);
                }
            }

            // 5. North Rim (3 exclusive slots: Left -0.78, Center 0.0, Right +0.76)
            // 5a. Anomalous Bio-Interface (North-Left + South flank bioferrite octagonal clamps)
            if (p.HasModule(IFPModuleId.AnomalousInterface))
            {
                float anomPulse = 1f + 0.04f * Mathf.Sin(t * 2.6f);
                Vector2 aSz = new Vector2(0.42f * s * anomPulse, 0.42f * s * anomPulse);
                DrawAttachment(new Vector3(drawLoc.x - 0.78f * padScale, yRim + 0.010f, drawLoc.z + 1.24f * padScale), aSz, MatAnomalyNode);
                DrawAttachment(new Vector3(drawLoc.x - 1.12f * padScale, yRim + 0.010f, drawLoc.z - 1.24f * padScale), aSz, MatAnomalyNode);
                DrawAttachment(new Vector3(drawLoc.x + 1.12f * padScale, yRim + 0.010f, drawLoc.z - 1.24f * padScale), aSz, MatAnomalyNode);
            }

            // 5b. Integrated Bioscanner (North-Center gantry bar + soft sweeping cyan laser scan line!)
            if (p.HasModule(IFPModuleId.IntegratedBioscanner))
            {
                Vector3 scanBar = new Vector3(drawLoc.x, yTop, drawLoc.z + 1.14f * padScale);
                DrawAttachment(scanBar, new Vector2(1.18f * s, 0.44f * s), MatBioscannerBar);

                // Pulse one diagnostic sweep every ~16s while actively running (continuous during calibration)
                // instead of sweeping non-stop 24/7 whenever powered and occupied.
                float cyclePhase = (t + p.thingIDNumber * 0.7f) % 16f;
                bool scanningNow = p.Occupied && (p.calibrationTicksRemaining > 0 || (p.Running && cyclePhase < 3.3f));
                if (active && scanningNow)
                {
                    float sweep = Mathf.Sin(t * 1.9f);
                    float scanZ = drawLoc.z + sweep * (0.82f * padScale);
                    Vector3 beamPos = new Vector3(drawLoc.x, drawLoc.y + 0.15f, scanZ);
                    DrawAttachment(beamPos, new Vector2(1.88f * padScale, 0.12f * s), ScanLaserMat);
                    DrawAttachment(beamPos + Vector3.up * 0.004f, new Vector2(1.84f * padScale, 0.028f * s), ScanLaserCoreMat);
                }
            }

            // 5c. Smart Dietary Controller (North-Right Odyssey-style mini console deck)
            if (p.HasModule(IFPModuleId.SmartController))
            {
                Vector3 ctrlPos = new Vector3(drawLoc.x + 0.76f * padScale, yTop, drawLoc.z + 1.24f * padScale);
                DrawAttachment(ctrlPos, new Vector2(0.68f * s, 0.41f * s), MatSmartController);
            }

            // 6. Spacer-Grade Mk III Retrofit: illuminated Spacer Flux emitter caps on NW & NE corner towers!
            if (p.HasModule(IFPModuleId.SpacerChassisRetrofit))
            {
                float cOff = 1.24f * padScale;
                Vector2 pSz = new Vector2(0.56f * s, 0.56f * s);
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 py = new Vector3(drawLoc.x + side * cOff, yTop + 0.008f, drawLoc.z + cOff);
                    DrawAttachment(py, pSz, MatSpacerPylon);
                    if (p.FluxFlow && p.Occupied)
                    {
                        Vector3 arcTarget = new Vector3(drawLoc.x + side * 0.24f * s, drawLoc.y + 0.13f, drawLoc.z + 0.10f * s);
                        float arcW = 0.055f + 0.018f * Mathf.Sin(t * 14f + side);
                        GenDraw.DrawLineBetween(py + Vector3.up * 0.01f, arcTarget, FluxMagentaMat, arcW);
                    }
                }
            }
        }
    }
}
