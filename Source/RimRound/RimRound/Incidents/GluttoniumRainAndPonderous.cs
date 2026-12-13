using RimRound.Comps;
using RimRound.Utilities;
using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;
using HediffUtility = RimRound.Utilities.HediffUtility;

namespace RimRound.Incidents
{
    // =========================================================================
    // 1. GLUTTONIUM / ERCHIUS RAIN WEATHER & GAME CONDITION
    // =========================================================================

    [StaticConstructorOnStartup]
    public class WeatherOverlay_GluttoniumRain : WeatherOverlayDualPanner
    {
        private static readonly Material GluttoniumRainMat = MatLoader.LoadMat("Weather/RainOverlayWorld");

        public WeatherOverlay_GluttoniumRain()
        {
            worldOverlayMat = GluttoniumRainMat;
            worldOverlayPanSpeed1 = 0.016f;
            worldPanDir1 = new Vector2(-0.22f, -1f);
            worldPanDir1.Normalize();
            worldOverlayPanSpeed2 = 0.024f;
            worldPanDir2 = new Vector2(-0.20f, -1f);
            worldPanDir2.Normalize();
            ForcedOverlayColor = new Color(1.0f, 0.34f, 0.78f, 0.88f);
        }
    }

    public static class GluttoniumRainUtility
    {
        public const string WeatherDefName = "RR_GluttoniumRain";

        public static bool IsGluttoniumRainActive(Map map) =>
            map?.weatherManager?.curWeather?.defName == WeatherDefName;

        public static void TickOutdoorExposure(Pawn p)
        {
            if (p == null || p.Dead || !p.Spawned || p.Map == null || !p.RaceProps.Humanlike)
                return;
            if (!IsGluttoniumRainActive(p.Map))
                return;
            if (p.Position.Roofed(p.Map))
                return;
            if (!Hediffs.Hediff_GluttoniumExposure.SupportsGluttoniumWeightGain(p))
                return;

            // Active Shield Belt intercepts the charged pink droplets!
            if (p.apparel != null)
            {
                List<Apparel> worn = p.apparel.WornApparel;
                for (int i = 0; i < worn.Count; i++)
                {
                    CompShield shield = worn[i].TryGetComp<CompShield>();
                    if (shield != null && shield.ShieldState == ShieldState.Active && shield.Energy > 0.05f)
                    {
                        if (Rand.Chance(0.25f))
                            FleckMaker.ThrowMicroSparks(p.DrawPos, p.Map);
                        return;
                    }
                }
            }

            // Medication / stabilization protection (Penoxycyline, IFP Stabilizer, Go-Juice, or Gluttonium-Tolerant gene)
            float medFactor = 1.0f;
            if (p.health?.hediffSet != null)
            {
                HediffDef penox = DefDatabase<HediffDef>.GetNamedSilentFail("PenoxycylineHigh");
                HediffDef stab = DefDatabase<HediffDef>.GetNamedSilentFail("RR_PlatformStabilized");
                HediffDef goJuice = DefDatabase<HediffDef>.GetNamedSilentFail("GoJuiceHigh");
                if ((penox != null && p.health.hediffSet.HasHediff(penox))
                    || (stab != null && p.health.hediffSet.HasHediff(stab))
                    || (goJuice != null && p.health.hediffSet.HasHediff(goJuice)))
                {
                    medFactor = 0.15f;
                }
            }

            if (ModsConfig.BiotechActive && p.genes != null)
            {
                GeneDef tol = DefDatabase<GeneDef>.GetNamedSilentFail("SG_GeneGluttoniumTolerant");
                if (tol != null && p.genes.HasActiveGene(tol))
                    return;
            }

            float toxResist = Mathf.Clamp01(p.GetStatValue(StatDefOf.ToxicResistance));
            float factor = (1f - toxResist * 0.85f) * medFactor;
            if (factor <= 0.04f)
                return;

            FullnessAndDietStats_ThingComp fnd = p.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (fnd != null && !fnd.Disabled)
            {
                fnd.CurrentFullness = Mathf.Min(fnd.HardLimit * 1.05f, fnd.CurrentFullness + 0.14f * factor);
                fnd.activeWeightGainRequests.Enqueue(new WeightGainRequest(1.05f * factor, Find.TickManager.TicksGame + 5, 0, false));
            }

            ComplexLogistics.FluxLogisticsUtility.ApplyFluxDose(p, 0.032f * factor, gasPressureDose: 0f, isVoidFlux: false);

            if (Rand.Chance(0.40f))
                FleckMaker.ThrowDustPuffThick(p.DrawPos, p.Map, 0.85f, new Color(1.0f, 0.36f, 0.78f, 0.50f));
        }
    }

    public class GameCondition_GluttoniumRain : GameCondition_ForceWeather
    {
        public override int TransitionTicks => 300;

        public override float SkyTargetLerpFactor(Map map)
        {
            return GameConditionUtility.LerpInOutValue(this, TransitionTicks, 0.45f);
        }

        public override void End()
        {
            base.End();
            SingleMap?.weatherDecider?.StartNextWeather();
        }
    }

    // =========================================================================
    // 2. PONDEROUS ORDER / LIPOMANCER: WISPFLAME & CALORIC STAFF
    // =========================================================================

    /// <summary>
    /// StarPounds Wispflame ("fat fire"): glowing violet-amber caloric flames that rapidly
    /// inflate victims with fast-digesting bloat and frequent belches. Extinguished by normal
    /// rain/water — but fueled by Gluttonium Rain!
    /// </summary>
    public class Hediff_Wispflame : HediffWithComps
    {
        public override void Tick()
        {
            base.Tick();
            if (pawn == null || pawn.Dead || !pawn.IsHashIntervalTick(60))
                return;

            Map map = pawn.Map;
            if (pawn.Spawned && map != null)
            {
                bool inNormalRain = map.weatherManager.RainRate > 0.4f
                    && !GluttoniumRainUtility.IsGluttoniumRainActive(map)
                    && !pawn.Position.Roofed(map);
                bool inWater = map.terrainGrid.TerrainAt(pawn.Position)?.IsWater == true;
                if (inNormalRain || inWater)
                {
                    Severity = Mathf.Max(0f, Severity - 0.35f);
                    if (Severity <= 0.01f)
                    {
                        pawn.health.RemoveHediff(this);
                        return;
                    }
                }
                else if (GluttoniumRainUtility.IsGluttoniumRainActive(map) && !pawn.Position.Roofed(map))
                {
                    Severity = Mathf.Min(1.0f, Severity + 0.06f);
                }

                FleckMaker.ThrowDustPuffThick(pawn.DrawPos, map, 0.9f, new Color(0.98f, 0.44f, 0.76f, 0.62f));
                if (Rand.Chance(0.30f))
                {
                    SoundDef burp = Defs.SoundDefOf.RR_StomachBurp_Medium;
                    if (burp != null && SoundUtility.PawnShouldPlaySound(pawn))
                        burp.PlayOneShot(SoundInfo.InMap(new TargetInfo(pawn.Position, map)));
                }
            }

            FullnessAndDietStats_ThingComp fnd = pawn.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (fnd != null && !fnd.Disabled)
            {
                float scale = 0.5f + Severity;
                fnd.CurrentFullness = Mathf.Min(fnd.HardLimit * 1.15f, fnd.CurrentFullness + 0.22f * scale);
                fnd.activeWeightGainRequests.Enqueue(new WeightGainRequest(1.25f * scale, Find.TickManager.TicksGame + 5, 0, false));
            }
        }
    }

    public class DamageWorker_Wispflame : DamageWorker_AddInjury
    {
        public override DamageResult Apply(DamageInfo dinfo, Thing victim)
        {
            DamageResult result = base.Apply(dinfo, victim);
            if (!(victim is Pawn p) || p.Dead || !p.RaceProps.Humanlike)
                return result;

            HediffDef wispDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_Hediff_Wispflame");
            if (wispDef != null && p.health?.hediffSet != null)
            {
                Hediff h = p.health.hediffSet.GetFirstHediffOfDef(wispDef);
                if (h == null)
                {
                    h = HediffMaker.MakeHediff(wispDef, p);
                    h.Severity = 0.45f;
                    p.health.AddHediff(h);
                }
                else
                {
                    h.Severity = Mathf.Min(1.0f, h.Severity + 0.35f);
                }
            }

            if (HediffUtility.WeightHediff(p) != null)
                HediffUtility.QueueWeightGain(p, 5.5f, durationTicks: 24000);

            if (p.Spawned && p.Map != null)
                FleckMaker.ThrowDustPuffThick(p.DrawPos, p.Map, 1.1f, new Color(0.98f, 0.48f, 0.26f, 0.70f));

            return result;
        }
    }

    /// <summary>
    /// Authentic Lipomancer staff verb: burns 1.5 kg of the caster's surplus body fat (when
    /// above base reserves) as a "lipic battery" to empower the caloric bolt!
    /// </summary>
    public class Verb_ShootCaloricStaff : Verb_Shoot
    {
        protected override bool TryCastShot()
        {
            bool fired = base.TryCastShot();
            if (fired && CasterPawn != null && !CasterPawn.Dead)
            {
                Hediff weight = CasterPawn.WeightHediff();
                if (weight != null && weight.Severity > 0.05f)
                {
                    HediffUtility.AddHediffSeverity(
                        weight,
                        CasterPawn,
                        -HediffUtility.KilosToSeverityWithoutBaseWeight(1.5f),
                        triggerMessages: false,
                        useWeightMultipliers: false);
                    if (CasterPawn.Spawned && CasterPawn.Map != null)
                        FleckMaker.ThrowDustPuffThick(CasterPawn.DrawPos, CasterPawn.Map, 0.7f, new Color(0.92f, 0.46f, 0.96f, 0.55f));
                }
            }
            return fired;
        }
    }

    public class DamageWorker_CaloricStaff : DamageWorker_AddInjury
    {
        public override DamageResult Apply(DamageInfo dinfo, Thing victim)
        {
            DamageResult result = base.Apply(dinfo, victim);
            if (!(victim is Pawn p) || p.Dead || !p.RaceProps.Humanlike)
                return result;

            // Heavier Lipomancer casters project stronger caloric blasts!
            float casterBonus = 1.0f;
            if (dinfo.Instigator is Pawn caster && caster.WeightHediff() is Hediff cw && cw.Severity >= 0.12f)
                casterBonus = Mathf.Clamp(1.0f + cw.Severity * 1.25f, 1.0f, 1.65f);

            float kilos = 12f * casterBonus;
            if (HediffUtility.WeightHediff(p) != null)
            {
                HediffUtility.QueueWeightGain(p, kilos * 0.75f, durationTicks: 30000);
                HediffUtility.QueueWeightGain(p, kilos * 0.25f);
            }

            FullnessAndDietStats_ThingComp fnd = p.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (fnd != null && !fnd.Disabled)
                fnd.CurrentFullness = Mathf.Min(fnd.HardLimit * 1.10f, fnd.CurrentFullness + 0.55f * casterBonus);

            ComplexLogistics.FluxLogisticsUtility.ApplyFluxDose(p, 0.045f * casterBonus, gasPressureDose: 0.06f, isVoidFlux: false);

            if (p.Spawned && p.Map != null)
                FleckMaker.ThrowDustPuffThick(p.DrawPos, p.Map, 1.25f, new Color(0.94f, 0.50f, 0.96f, 0.75f));

            return result;
        }
    }

    // =========================================================================
    // 3. OPTIONAL FEEDCORPORATION CONFECTION ENTITY SWARM RAID
    //    Activates cleanly ONLY when LostReason8.FeedCorporation is loaded!
    // =========================================================================

    public class IncidentWorker_FeedCorpSwarm : IncidentWorker
    {
        private static readonly string[] EntityDefNames = new[]
        {
            "FC_CakeMonster",
            "FC_JellyWorm",
            "FC_PancakeMonster",
            "FC_SlimeFeeder"
        };

        private static List<PawnKindDef> CollectAvailableEntities()
        {
            List<PawnKindDef> list = new List<PawnKindDef>();
            for (int i = 0; i < EntityDefNames.Length; i++)
            {
                PawnKindDef pk = DefDatabase<PawnKindDef>.GetNamedSilentFail(EntityDefNames[i]);
                if (pk != null)
                    list.Add(pk);
            }
            return list;
        }

        protected override bool CanFireNowSub(IncidentParms parms)
        {
            if (!base.CanFireNowSub(parms))
                return false;
            Map map = (Map)parms.target;
            if (map == null)
                return false;
            if (CollectAvailableEntities().Count == 0)
                return false;
            return RCellFinder.TryFindRandomPawnEntryCell(out _, map, CellFinder.EdgeRoadChance_Animal);
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = (Map)parms.target;
            List<PawnKindDef> kinds = CollectAvailableEntities();
            if (map == null || kinds.Count == 0)
                return false;

            if (!RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 entryCell, map, CellFinder.EdgeRoadChance_Animal))
                return false;

            float points = Mathf.Max(220f, parms.points);
            int targetCount = Mathf.Clamp(Mathf.RoundToInt(points / 95f), 3, 24);
            List<Pawn> spawned = new List<Pawn>();

            for (int i = 0; i < targetCount; i++)
            {
                PawnKindDef pk = kinds.RandomElement();
                IntVec3 loc = CellFinder.RandomClosewalkCellNear(entryCell, map, 8);
                Pawn entity = PawnGenerator.GeneratePawn(pk, faction: null);
                GenSpawn.Spawn(entity, loc, map, Rot4.Random);
                entity.mindState?.mentalStateHandler?.TryStartMentalState(MentalStateDefOf.ManhunterPermanent);
                spawned.Add(entity);
            }

            if (spawned.Count == 0)
                return false;

            SendStandardLetter(
                "Confection Entity Swarm",
                $"A ravenous swarm of {spawned.Count} Feed Corporation living confection entities (Cake Monsters, Jelly Worms, Pancake Monsters, and Slime Feeders) has poured into the area!\n\nThey don't want to kill your colonists—they want to stuff every living soul in sight until nobody can walk.",
                LetterDefOf.ThreatBig,
                parms,
                new LookTargets(spawned));

            return true;
        }
    }
}
