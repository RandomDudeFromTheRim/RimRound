using HarmonyLib;
using RimRound.Comps;
using RimRound.Hediffs;
using RimRound.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using Verse.Sound;
using HediffUtility = RimRound.Utilities.HediffUtility;

namespace RimRound.FatteningRig
{
    // =========================================================================
    // A1: BALANCED WEIGHT-SCALED BUTCHERY, LIPOSUCTION TALLOW & PRIME MARBLING
    // =========================================================================

    public static class BioRanchingUtility
    {
        public const string MarblingHediffDefName = "RR_PrimeMarbling";
        public const string RenderedTallowDefName = "RR_RenderedTallow";
        public const string MarbledCutDefName = "RR_MarbledPrimeCut";
        public const string AdiposeCatalystDefName = "RR_AdiposeCatalystImplant";
        public const string NeutroGlandDefName = "RR_NeutroamineGlandImplant";
        public const string MarbledGrowthDefName = "RR_MarbledGrowth";
        public const string NeutroSacDefName = "RR_NeutroamineSac";

        // Optional bonus WCE2 def names (zero hard dependency!)
        private const string Wce2MeatyGrowthDefName = "WCE2_MeatyGrowth";
        private const string Wce2NeutroGrowthDefName = "WCE2_NeutroamineGrowth";

        /// <summary>
        /// Smooth diminishing-return meat bonus factor for surplus weight above 85 kg.
        /// 85kg: +0%, 160kg: +33%, 300kg: +82%, 500kg: +132%, 950kg: +184%, 2000kg+: capped ~+230%.
        /// Thermodynamically lossy (~25-45% caloric return) so it upgrades cheap slurry/paste into
        /// valuable meat, leather, tallow &amp; prime cuts without printing infinite nutrition.
        /// </summary>
        public static float ComputeSurplusMeatBonusFactor(float weightKg)
        {
            float surplus = Mathf.Max(0f, weightKg - 85f);
            if (surplus <= 1f)
                return 0f;
            float factor = 1.85f * (1f - Mathf.Exp(-surplus / 420f)) + Mathf.Min(0.45f, surplus / 3200f);
            return Mathf.Clamp(factor, 0f, 2.30f);
        }

        public static float ComputeSurplusLeatherBonusFactor(float weightKg)
        {
            float surplus = Mathf.Max(0f, weightKg - 85f);
            if (surplus <= 1f)
                return 0f;
            return Mathf.Clamp(1.10f * (1f - Mathf.Exp(-surplus / 520f)), 0f, 1.10f);
        }

        public static float GetMarblingSeverity(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null)
                return 0f;
            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail(MarblingHediffDefName);
            if (def == null)
                return 0f;
            return pawn.health.hediffSet.GetFirstHediffOfDef(def)?.Severity ?? 0f;
        }

        /// <summary>
        /// Gradually builds IFP Prime Marbling during dense slurry / Nutri-Gel feeding (~7-10 days to max).
        /// </summary>
        public static void AdvancePrimeMarbling(Pawn pawn, float densityRatio, float nutritionConsumed, bool hasNutriGel)
        {
            if (pawn == null || pawn.Dead || pawn.health?.hediffSet == null || nutritionConsumed <= 0.0001f)
                return;
            if (!Hediff_GluttoniumExposure.SupportsGluttoniumWeightGain(pawn))
                return;

            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail(MarblingHediffDefName);
            if (def == null)
                return;

            // Richer feeds (lower density ratio / Nutri-Gel) marble noticeably faster
            float richness = Mathf.Clamp(1.25f - Mathf.Clamp01(densityRatio) * 0.5f, 0.70f, 1.35f);
            if (hasNutriGel)
                richness *= 1.25f;

            // ~0.12-0.16 marbling/day on continuous IFP feeding -> ~7-9 days to Exquisite grade
            float delta = Mathf.Min(0.004f, nutritionConsumed * 0.0065f * richness);
            if (delta <= 0.00001f)
                return;

            Hediff h = pawn.health.hediffSet.GetFirstHediffOfDef(def);
            if (h == null)
            {
                h = HediffMaker.MakeHediff(def, pawn);
                h.Severity = Mathf.Clamp(delta, 0.01f, 1f);
                pawn.health.AddHediff(h);
            }
            else
            {
                h.Severity = Mathf.Min(1f, h.Severity + delta);
            }
        }

        public static ThingDef GetTallowDef()
        {
            return DefDatabase<ThingDef>.GetNamedSilentFail(RenderedTallowDefName)
                ?? DefDatabase<ThingDef>.GetNamedSilentFail("RR_TallowLump");
        }

        /// <summary>
        /// Spawns rendered tallow from surgical liposuction (1 lump per ~14 kg removed, capped 1..12).
        /// </summary>
        public static void SpawnLiposuctionTallow(Pawn pawn, float removedKg)
        {
            if (pawn == null || removedKg < 8f)
                return;
            Map map = pawn.MapHeld;
            IntVec3 pos = pawn.PositionHeld;
            if (map == null || !pos.IsValid)
                return;

            ThingDef tallowDef = GetTallowDef();
            if (tallowDef == null)
                return;

            int count = Mathf.Clamp(Mathf.RoundToInt(removedKg / 14f), 1, 12);
            SpawnStackedNear(tallowDef, count, pos, map);
        }

        public static void SpawnStackedNear(ThingDef def, int totalCount, IntVec3 pos, Map map)
        {
            if (def == null || totalCount <= 0 || map == null || !pos.IsValid)
                return;
            int limit = Mathf.Max(1, def.stackLimit);
            int rem = totalCount;
            while (rem > 0)
            {
                Thing t = ThingMaker.MakeThing(def);
                t.stackCount = Mathf.Min(rem, limit);
                rem -= t.stackCount;
                GenPlace.TryPlaceThing(t, pos, map, ThingPlaceMode.Near);
            }
        }

        /// <summary>
        /// Weight-based growth speed multiplier for harvestable adipose/neutroamine sacs (1.0x..3.2x).
        /// </summary>
        public static float ComputeWeightGrowthMultiplier(Pawn pawn, bool onActiveIFP)
        {
            float kg = pawn?.Weight() ?? 65f;
            float surplus = Mathf.Max(0f, kg - 80f);
            float mult = 1.0f + 1.35f * (1f - Mathf.Exp(-surplus / 380f));
            if (onActiveIFP)
                mult *= 1.30f;
            return Mathf.Clamp(mult, 0.8f, 2.8f);
        }

        /// <summary>
        /// Computes and spawns balanced loot when harvesting a Marbled Growth (or WCE2 Meaty Growth).
        /// Uses the pawn's ACTUAL racial meat &amp; leather + rendered tallow + Prime Marbled Cuts!
        /// </summary>
        public static string HarvestMeatGrowth(Pawn host, Hediff growth, IntVec3 dropPos, Map map, float qualityMult = 1f)
        {
            if (host == null || growth == null || map == null)
                return null;

            float sev = Mathf.Clamp01(growth.Severity);
            float weightScale = 1f + 0.55f * (1f - Mathf.Exp(-Mathf.Max(0f, host.Weight() - 85f) / 420f));
            float marbling = GetMarblingSeverity(host);
            float mult = Mathf.Clamp(sev, 0.12f, 1.0f) * weightScale * qualityMult * (1f + 0.20f * marbling);

            // Balanced per-excision yield (15-26% caloric efficiency against ~7.5 nut siphon):
            // ~8-34 total meat, 1-9 leather, 2-11 tallow
            int totalMeat = Mathf.Clamp(Mathf.RoundToInt(18f * mult), 5, 34);
            int primeCuts = marbling >= 0.30f ? Mathf.Clamp(Mathf.RoundToInt(totalMeat * (0.18f + 0.25f * marbling)), 2, totalMeat / 2) : 0;
            int racialMeat = Mathf.Max(0, totalMeat - primeCuts);
            int leather = Mathf.Clamp(Mathf.RoundToInt(4.8f * mult), 1, 9);
            int tallow = Mathf.Clamp(Mathf.RoundToInt(5.5f * mult), 2, 11);

            ThingDef meatDef = host.RaceProps?.meatDef ?? ThingDefOf.Meat_Human;
            ThingDef leatherDef = host.RaceProps?.leatherDef ?? DefDatabase<ThingDef>.GetNamedSilentFail("Leather_Human");
            ThingDef primeDef = DefDatabase<ThingDef>.GetNamedSilentFail(MarbledCutDefName);
            ThingDef tallowDef = GetTallowDef();

            List<string> yielded = new List<string>();
            if (racialMeat > 0 && meatDef != null)
            {
                SpawnStackedNear(meatDef, racialMeat, dropPos, map);
                yielded.Add($"{racialMeat} {meatDef.label}");
            }
            if (primeCuts > 0 && primeDef != null)
            {
                SpawnStackedNear(primeDef, primeCuts, dropPos, map);
                yielded.Add($"{primeCuts} prime cuts");
            }
            if (leather > 0 && leatherDef != null)
            {
                SpawnStackedNear(leatherDef, leather, dropPos, map);
                yielded.Add($"{leather} {leatherDef.label}");
            }
            if (tallow > 0 && tallowDef != null)
            {
                SpawnStackedNear(tallowDef, tallow, dropPos, map);
                yielded.Add($"{tallow} tallow");
            }

            // Final excision metabolic draw from surplus body fat
            float trimKg = Mathf.Clamp(sev * 2.5f, 0.5f, 3.0f);
            Hediff w = host.WeightHediff();
            if (w != null && host.Weight() > 90f)
            {
                float sevDrop = HediffUtility.KilosToSeverityWithoutBaseWeight(trimKg);
                HediffUtility.AddHediffSeverity(w, host, -sevDrop, triggerMessages: false, useWeightMultipliers: false);
            }

            return string.Join(", ", yielded);
        }

        /// <summary>
        /// Computes and spawns balanced Neutroamine yield when harvesting a Neutroamine Sac (or WCE2 Neutroamine Growth).
        /// </summary>
        public static string HarvestNeutroSac(Pawn host, Hediff growth, IntVec3 dropPos, Map map, float qualityMult = 1f)
        {
            if (host == null || growth == null || map == null)
                return null;

            float sev = Mathf.Clamp01(growth.Severity);
            float weightScale = 1f + 0.35f * (1f - Mathf.Exp(-Mathf.Max(0f, host.Weight() - 85f) / 450f));
            int count = Mathf.Clamp(Mathf.RoundToInt(13f * Mathf.Clamp(sev, 0.15f, 1f) * weightScale * qualityMult), 4, 22);

            ThingDef neutroDef = DefDatabase<ThingDef>.GetNamedSilentFail("Neutroamine");
            if (neutroDef != null)
                SpawnStackedNear(neutroDef, count, dropPos, map);

            Hediff w = host.WeightHediff();
            if (w != null && host.Weight() > 90f)
            {
                float sevDrop = HediffUtility.KilosToSeverityWithoutBaseWeight(Mathf.Clamp(sev * 1.5f, 0.4f, 1.8f));
                HediffUtility.AddHediffSeverity(w, host, -sevDrop, triggerMessages: false, useWeightMultipliers: false);
            }

            return $"{count} neutroamine";
        }

        /// <summary>
        /// Runs on IFP platforms with IFPModuleId.BioHarvestingArm installed.
        /// 1) Stabilizes hosts against catalyst / WCE2 chemical wear while Pharma Manifold is supplying stabilizers.
        /// 2) Automatically excises mature (&gt;= 0.85) RimRound OR WCE2 meat/neutroamine growths with bloodloss &amp; ethics feedback.
        /// Returns true if an automated excision occurred.
        /// </summary>
        public static bool TickPlatformBioHarvester(Building_FatteningPlatform platform, Pawn held)
        {
            if (platform == null || held == null || held.Dead || held.health?.hediffSet == null || platform.Map == null)
                return false;

            float stab = platform.GetActiveStabilizationFactor();

            // 1. Pharma Life-Support: actively cure mild ChemicalDamage on stabilized bioreactor hosts!
            if (stab >= 0.25f)
            {
                List<Hediff> all = held.health.hediffSet.hediffs;
                for (int i = all.Count - 1; i >= 0; i--)
                {
                    string dn = all[i]?.def?.defName;
                    if (dn == "ChemicalDamageModerate" || dn == "ChemicalDamageSevere")
                    {
                        all[i].Severity -= 0.06f * stab;
                        if (all[i].Severity <= 0.01f)
                            held.health.RemoveHediff(all[i]);
                    }
                }
            }

            // 2. Scan for any ripe harvestable growth (standalone RimRound OR optional WCE2!)
            Hediff ripe = null;
            bool isNeutro = false;
            List<Hediff> hediffs = held.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                Hediff h = hediffs[i];
                if (h == null || h.Severity < 0.85f)
                    continue;
                string dn = h.def?.defName;
                if (dn == MarbledGrowthDefName || dn == Wce2MeatyGrowthDefName)
                {
                    ripe = h;
                    isNeutro = false;
                    break;
                }
                if (dn == NeutroSacDefName || dn == Wce2NeutroGrowthDefName)
                {
                    ripe = h;
                    isNeutro = true;
                    break;
                }
            }

            if (ripe == null)
                return false;

            // Excise!
            float qualityMult = platform.HasModule(IFPModuleId.PharmaInfusionBus) ? 1.15f : 1.0f;
            string summary = isNeutro
                ? HarvestNeutroSac(held, ripe, platform.Position, platform.Map, qualityMult)
                : HarvestMeatGrowth(held, ripe, platform.Position, platform.Map, qualityMult);

            held.health.RemoveHediff(ripe);

            // Manageable BloodLoss (synergizes directly with Hydro-Gel Saline Synthesizer!)
            float bleedHit = Mathf.Lerp(0.14f, 0.06f, Mathf.Clamp01(stab));
            HealthUtility.AdjustSeverity(held, HediffDefOf.BloodLoss, bleedHit);

            // Visual & audio cue
            SoundDefOf.Recipe_Surgery?.PlayOneShot(SoundInfo.InMap(new TargetInfo(platform.Position, platform.Map)));
            Color fxCol = isNeutro ? new Color(0.42f, 0.86f, 0.96f, 0.75f) : new Color(0.86f, 0.24f, 0.28f, 0.72f);
            FleckMaker.ThrowDustPuffThick(platform.DrawPos, platform.Map, 1.1f, fxCol);
            MoteMaker.ThrowText(platform.DrawPos + new Vector3(0f, 0f, 0.65f), platform.Map, $"Excised: {summary}", fxCol, 3.6f);

            // Questionable ethics mood impact
            ApplyBioHarvestEthics(held, platform.Map);

            // Small Experimental Metabolic Data insight
            GameComponent_IFPResearch.Instance?.AddData(
                3.5f * platform.GetExperimentalDataMultiplier(),
                $"Bio-excision harvest on {held.LabelShort}: {summary}",
                notify: false);

            return true;
        }

        public static void ApplyBioHarvestEthics(Pawn victim, Map map)
        {
            if (victim == null)
                return;

            // Victim moodlet (skip if unconscious / comatose / dead / masochist tolerates better)
            bool comatose = victim.health?.capacities?.GetLevel(PawnCapacityDefOf.Consciousness) <= 0.25f;
            if (!comatose && victim.needs?.mood?.thoughts?.memories != null)
            {
                TraitDef masoDef = DefDatabase<TraitDef>.GetNamedSilentFail("Masochist");
                bool masochist = masoDef != null && victim.story?.traits?.HasTrait(masoDef) == true;
                if (!masochist)
                {
                    ThoughtDef vicThought = DefDatabase<ThoughtDef>.GetNamedSilentFail("RR_Thought_BioExcised");
                    if (vicThought != null)
                        victim.needs.mood.thoughts.memories.TryGainMemory(vicThought);
                }
            }

            // Mild colony-wide ethics reaction for non-Feeder, non-Cannibal, organic humanlikes
            // (Androids, Psychopaths, Bloodlust, Cannibals & Feeder colonies don't bat an eye!)
            if (map == null)
                return;
            ThoughtDef colThought = DefDatabase<ThoughtDef>.GetNamedSilentFail("RR_Thought_ColonyBioHarvesting");
            if (colThought == null)
                return;

            foreach (Pawn c in map.mapPawns.FreeColonistsSpawned)
            {
                if (c == null || c == victim || c.Dead || c.needs?.mood?.thoughts?.memories == null)
                    continue;
                if (!Hediff_GluttoniumExposure.SupportsGluttoniumWeightGain(c))
                    continue; // Androids / non-fleshies unaffected
                if (FeederIdeologyUtility.PawnHasFeederMeme(c))
                    continue;
                MemeDef cannMeme = DefDatabase<MemeDef>.GetNamedSilentFail("Cannibal");
                if (c.Ideo != null && cannMeme != null && c.Ideo.HasMeme(cannMeme))
                    continue;
                c.needs.mood.thoughts.memories.TryGainMemory(colThought);
            }
        }
    }

    // =========================================================================
    // A1 HARMONY PATCH: WEIGHT-SCALED & MARBLED BUTCHER PRODUCTS
    // =========================================================================

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.ButcherProducts))]
    public static class Patch_Pawn_ButcherProducts_WeightAndMarbling
    {
        public static IEnumerable<Thing> Postfix(IEnumerable<Thing> values, Pawn __instance, float efficiency)
        {
            if (__instance == null || __instance.RaceProps == null || !__instance.RaceProps.IsFlesh || __instance.RaceProps.IsMechanoid)
            {
                foreach (Thing t in values)
                    yield return t;
                yield break;
            }

            Hediff weightHediff = __instance.WeightHediff();
            if (weightHediff == null)
            {
                foreach (Thing t in values)
                    yield return t;
                yield break;
            }

            float kg = __instance.Weight();
            float marbling = BioRanchingUtility.GetMarblingSeverity(__instance);
            float eff = Mathf.Max(0.1f, efficiency);
            ThingDef meatDef = __instance.RaceProps.meatDef;
            ThingDef primeDef = DefDatabase<ThingDef>.GetNamedSilentFail(BioRanchingUtility.MarbledCutDefName);

            // 1. Respect vanilla RimRound StatPart_MeatYieldBodyFat (avoid double-dipping!).
            //    When IFP Prime Marbling >= 30%, upgrade 20%..45% of yielded racial meat directly into Prime Marbled Cuts!
            int totalOriginalMeat = 0;
            foreach (Thing t in values)
            {
                if (t == null) continue;
                if (meatDef != null && primeDef != null && marbling >= 0.30f && t.def == meatDef && t.stackCount > 0)
                {
                    totalOriginalMeat += t.stackCount;
                    float primeShare = Mathf.Clamp(0.18f + 0.27f * marbling, 0f, 0.45f);
                    int converted = Mathf.Clamp(Mathf.RoundToInt(t.stackCount * primeShare), 0, t.stackCount);
                    if (converted > 0)
                    {
                        t.stackCount -= converted;
                        foreach (Thing pStack in MakeStacks(primeDef, converted))
                            yield return pStack;
                    }
                }
                if (t.stackCount > 0)
                    yield return t;
            }

            // Modest gourmet marbling bonus (+8%..+22% Prime Cuts on top when exquisitely marbled)
            if (primeDef != null && marbling >= 0.35f && totalOriginalMeat > 0)
            {
                int bonusPrime = Mathf.Clamp(GenMath.RoundRandom(totalOriginalMeat * (0.06f + 0.16f * marbling)), 1, 65);
                foreach (Thing stack in MakeStacks(primeDef, bonusPrime))
                    yield return stack;
            }

            // Fallback weight-meat bonus ONLY if user disabled StatPart_MeatYieldBodyFat in settings
            if (meatDef != null && GlobalSettings.meatMultiplierForWeight.threshold < 0.05f)
            {
                float meatBonusFactor = BioRanchingUtility.ComputeSurplusMeatBonusFactor(kg);
                if (meatBonusFactor > 0.01f)
                {
                    float baseUnscaled = meatDef.GetStatValueAbstract(StatDefOf.Nutrition) > 0f ? __instance.def.GetStatValueAbstract(StatDefOf.MeatAmount) : 140f;
                    int extraMeat = Mathf.Clamp(GenMath.RoundRandom(baseUnscaled * meatBonusFactor * eff), 0, 260);
                    foreach (Thing stack in MakeStacks(meatDef, extraMeat))
                        yield return stack;
                }
            }

            // 2. Rendered Tallow cakes (~1 per 24 kg surplus above 85 kg, boosted up to 1.30x by marbling, capped at 36)
            float surplusKg = Mathf.Max(0f, kg - 85f);
            ThingDef tallowDef = BioRanchingUtility.GetTallowDef();
            if (tallowDef != null && surplusKg >= 24f)
            {
                int tallowCount = Mathf.Clamp(
                    GenMath.RoundRandom((surplusKg / 24f) * (1f + 0.30f * marbling) * eff),
                    1,
                    36);
                foreach (Thing stack in MakeStacks(tallowDef, tallowCount))
                    yield return stack;
            }
        }

        private static IEnumerable<Thing> MakeStacks(ThingDef def, int count)
        {
            if (def == null || count <= 0)
                yield break;
            int limit = Mathf.Max(1, def.stackLimit);
            int rem = count;
            while (rem > 0)
            {
                Thing t = ThingMaker.MakeThing(def);
                t.stackCount = Mathf.Min(rem, limit);
                rem -= t.stackCount;
                yield return t;
            }
        }
    }

    // =========================================================================
    // A2: STANDALONE BIO-CATALYST IMPLANTS, GROWTH HEDIFFS & SURGERY RECIPES
    // =========================================================================

    public class Hediff_BioCatalystImplant : Hediff_Implant
    {
        private bool IsNeutroGland => def?.defName == BioRanchingUtility.NeutroGlandDefName;

        public override void Tick()
        {
            base.Tick();
            if (pawn == null || pawn.Dead || !pawn.IsHashIntervalTick(600))
                return;

            bool stabilizedOnIFP = pawn.health?.hediffSet?.GetFirstHediffOfDef(
                DefDatabase<HediffDef>.GetNamedSilentFail("RR_PlatformStabilized")) != null;
            bool onIFP = pawn.ParentHolder is Building_FatteningPlatform;

            // 1. Spawn new harvestable growth sac if fewer than 2 active on the host
            string growthDefName = IsNeutroGland ? BioRanchingUtility.NeutroSacDefName : BioRanchingUtility.MarbledGrowthDefName;
            HediffDef growthDef = DefDatabase<HediffDef>.GetNamedSilentFail(growthDefName);
            if (growthDef != null && pawn.health?.hediffSet != null)
            {
                int existingCount = 0;
                List<Hediff> all = pawn.health.hediffSet.hediffs;
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i]?.def == growthDef)
                        existingCount++;
                }

                if (existingCount < 2)
                {
                    float baseMtbDays = IsNeutroGland ? 4.5f : 2.8f;
                    float speedMult = BioRanchingUtility.ComputeWeightGrowthMultiplier(pawn, onIFP);
                    float effMtbDays = Mathf.Max(0.75f, baseMtbDays / speedMult);
                    if (Rand.MTBEventOccurs(effMtbDays, 60000f, 600f))
                    {
                        BodyPartRecord targetPart = PickGrowthPart(pawn);
                        Hediff nh = HediffMaker.MakeHediff(growthDef, pawn, targetPart);
                        nh.Severity = 0.05f;
                        pawn.health.AddHediff(nh, targetPart);
                    }
                }
            }

            // 2. Unstabilized hosts slowly accumulate mild chemical wear (prevented completely by IFP Pharma Stabilization!)
            if (!stabilizedOnIFP)
            {
                float wearMtbDays = IsNeutroGland ? 18f : 24f;
                if (Rand.MTBEventOccurs(wearMtbDays, 60000f, 600f))
                {
                    HediffDef chemDef = DefDatabase<HediffDef>.GetNamedSilentFail("ChemicalDamageModerate");
                    if (chemDef != null)
                    {
                        BodyPartRecord organ = PickVitalOrgan(pawn);
                        if (organ != null)
                            pawn.health.AddHediff(chemDef, organ);
                    }
                }
            }
        }

        private static BodyPartRecord PickGrowthPart(Pawn p)
        {
            List<BodyPartRecord> candidates = new List<BodyPartRecord>();
            foreach (BodyPartRecord part in p.health.hediffSet.GetNotMissingParts())
            {
                string dn = part.def?.defName;
                if (dn == "Torso" || dn == "Arm" || dn == "Leg" || dn == "Shoulder")
                    candidates.Add(part);
            }
            return candidates.Count > 0 ? candidates.RandomElement() : null;
        }

        private static BodyPartRecord PickVitalOrgan(Pawn p)
        {
            List<BodyPartRecord> candidates = new List<BodyPartRecord>();
            foreach (BodyPartRecord part in p.health.hediffSet.GetNotMissingParts())
            {
                string dn = part.def?.defName;
                if (dn == "Kidney" || dn == "Liver" || dn == "Stomach")
                    candidates.Add(part);
            }
            return candidates.Count > 0 ? candidates.RandomElement() : null;
        }
    }

    public class Hediff_HarvestableGrowth : HediffWithComps
    {
        private bool IsNeutroSac => def?.defName == BioRanchingUtility.NeutroSacDefName;

        public override void Tick()
        {
            base.Tick();
            if (pawn == null || pawn.Dead || Severity >= 1f || !pawn.IsHashIntervalTick(300))
                return;

            bool onIFP = pawn.ParentHolder is Building_FatteningPlatform ifp && ifp.Running;
            float mult = BioRanchingUtility.ComputeWeightGrowthMultiplier(pawn, onIFP);
            float basePerDay = IsNeutroSac ? 0.11f : 0.14f;
            float targetDelta = (basePerDay * mult) * (300f / 60000f);

            // Real caloric siphon: maturation consumes ~5.2 nut (Meat) or ~4.2 nut (Neutro) across 0->1.0!
            // Priority: 1) Stomach fullness (including IFP pumped slurry), 2) Surplus adipose reserves > 90 kg, 3) Vanilla food need.
            float nutRequired = targetDelta * (IsNeutroSac ? 4.2f : 5.2f);
            float nutPaid = 0f;

            FullnessAndDietStats_ThingComp fnd = pawn.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (fnd != null && !fnd.Disabled && fnd.CurrentFullness > 0.15f)
            {
                float nutAvail = (fnd.CurrentFullness - 0.10f) / Mathf.Max(0.05f, fnd.CurrentFullnessToNutritionRatio);
                float takeNut = Mathf.Min(nutRequired, nutAvail);
                if (takeNut > 0f)
                {
                    fnd.CurrentFullness = Mathf.Max(0.10f, fnd.CurrentFullness - takeNut * fnd.CurrentFullnessToNutritionRatio);
                    nutPaid += takeNut;
                }
            }

            if (nutPaid < nutRequired)
            {
                float remNut = nutRequired - nutPaid;
                Hediff w = pawn.WeightHediff();
                if (w != null && pawn.Weight() > 90f)
                {
                    float availKg = pawn.Weight() - 90f;
                    float takeKg = Mathf.Min(remNut, availKg);
                    float dropSev = HediffUtility.KilosToSeverityWithoutBaseWeight(takeKg);
                    HediffUtility.AddHediffSeverity(w, pawn, -dropSev, triggerMessages: false, useWeightMultipliers: false);
                    nutPaid += takeKg;
                }
            }

            if (nutPaid < nutRequired && pawn.needs?.food != null && pawn.needs.food.CurLevel > 0.08f)
            {
                float remNut = nutRequired - nutPaid;
                float takeFood = Mathf.Min(remNut, pawn.needs.food.CurLevel - 0.05f);
                if (takeFood > 0f)
                {
                    pawn.needs.food.CurLevel -= takeFood;
                    nutPaid += takeFood;
                }
            }

            // If starving / completely depleted of calories, growth stalls sharply (25% trickle)!
            float fedFraction = nutRequired > 0f ? Mathf.Clamp(nutPaid / nutRequired, 0.25f, 1.0f) : 1f;
            Severity = Mathf.Min(1f, Severity + targetDelta * fedFraction);
        }

        public override string TipStringExtra
        {
            get
            {
                bool onIFP = pawn?.ParentHolder is Building_FatteningPlatform ifp && ifp.Running;
                float mult = BioRanchingUtility.ComputeWeightGrowthMultiplier(pawn, onIFP);
                return $"Growth rate: {mult:F2}x (scales with body weight & IFP feeding).\n" +
                       (Severity >= 0.85f ? "Ripe — ready for surgical or IFP Bio-Excision Arm harvest!" : "Maturing — wait until >= 85% for maximum yield.");
            }
        }
    }

    public class Recipe_HarvestMarbledGrowth : Recipe_Surgery
    {
        public override IEnumerable<BodyPartRecord> GetPartsToApplyOn(Pawn pawn, RecipeDef recipe)
        {
            if (pawn?.health?.hediffSet == null || recipe?.removesHediff == null)
                yield break;
            List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                if (hediffs[i]?.def == recipe.removesHediff && hediffs[i].Part != null)
                    yield return hediffs[i].Part;
            }
        }

        public override void ApplyOnPawn(Pawn pawn, BodyPartRecord part, Pawn billDoer, List<Thing> ingredients, Bill bill)
        {
            if (billDoer != null && CheckSurgeryFail(billDoer, pawn, ingredients, part, bill))
                return;

            Hediff target = pawn.health.hediffSet.hediffs.Find(h => h.def == recipe.removesHediff && (part == null || h.Part == part));
            if (target == null)
                return;

            string summary = BioRanchingUtility.HarvestMeatGrowth(pawn, target, pawn.PositionHeld, pawn.MapHeld, 1f);
            pawn.health.RemoveHediff(target);
            HealthUtility.AdjustSeverity(pawn, HediffDefOf.BloodLoss, 0.12f);
            BioRanchingUtility.ApplyBioHarvestEthics(pawn, pawn.MapHeld);

            if (!string.IsNullOrEmpty(summary))
                Messages.Message($"{billDoer?.LabelShort ?? "Surgeon"} excised a marbled growth from {pawn.LabelShort}: {summary}.", new LookTargets(pawn), MessageTypeDefOf.PositiveEvent);
        }
    }

    public class Recipe_HarvestNeutroamineSac : Recipe_Surgery
    {
        public override IEnumerable<BodyPartRecord> GetPartsToApplyOn(Pawn pawn, RecipeDef recipe)
        {
            if (pawn?.health?.hediffSet == null || recipe?.removesHediff == null)
                yield break;
            List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                if (hediffs[i]?.def == recipe.removesHediff && hediffs[i].Part != null)
                    yield return hediffs[i].Part;
            }
        }

        public override void ApplyOnPawn(Pawn pawn, BodyPartRecord part, Pawn billDoer, List<Thing> ingredients, Bill bill)
        {
            if (billDoer != null && CheckSurgeryFail(billDoer, pawn, ingredients, part, bill))
                return;

            Hediff target = pawn.health.hediffSet.hediffs.Find(h => h.def == recipe.removesHediff && (part == null || h.Part == part));
            if (target == null)
                return;

            string summary = BioRanchingUtility.HarvestNeutroSac(pawn, target, pawn.PositionHeld, pawn.MapHeld, 1f);
            pawn.health.RemoveHediff(target);
            HealthUtility.AdjustSeverity(pawn, HediffDefOf.BloodLoss, 0.10f);
            BioRanchingUtility.ApplyBioHarvestEthics(pawn, pawn.MapHeld);

            if (!string.IsNullOrEmpty(summary))
                Messages.Message($"{billDoer?.LabelShort ?? "Surgeon"} harvested a neutroamine sac from {pawn.LabelShort}: {summary}.", new LookTargets(pawn), MessageTypeDefOf.PositiveEvent);
        }
    }
}
