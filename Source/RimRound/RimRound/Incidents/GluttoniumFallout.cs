using RimRound.ComplexLogistics;
using RimRound.Comps;
using RimRound.Hediffs;
using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using HediffUtility = RimRound.Utilities.HediffUtility;

namespace RimRound.Incidents
{
    /// <summary>
    /// B2 &amp; B5: RimRound's industrial, Rimatomics-integrated counterpart to vanilla Toxic Fallout.
    /// Driven at gentle 1.0x intensity by Rimatomics Cooling Tower Open-Loop Flux Venting (B2)
    /// or at severe 4.5x-6.0x saturation intensity by Liberator Caloric Saturation ICBMs (B5).
    /// Respects roofs, Android/non-flesh immunity, ToxicResistance, and Rimatomics RadSuit/MOPP/Iodine shielding!
    /// </summary>
    public class GameCondition_GluttoniumFallout : GameCondition
    {
        private const int PawnIntervalTicks = 250;
        private const int HazeIntervalTicks = 50;

        /// <summary>1.0 = Cooling Tower plume (gentle ambient WG); 4.5..6.0 = severe ICBM caloric saturation fallout.</summary>
        public float intensityMultiplier = 1.0f;

        /// <summary>True when actively sustained by open-loop Cooling Tower venting (vs. fixed-duration ICBM fallout).</summary>
        public bool sustainedByCoolingTower = false;

        private static readonly Color HazeColor = new Color(1.0f, 0.34f, 0.78f, 0.72f);

        private static readonly SkyColorSet FalloutColors = new SkyColorSet(
            new ColorInt(255, 118, 198).ToColor,
            new ColorInt(238, 182, 228).ToColor,
            new Color(0.96f, 0.50f, 0.78f),
            0.84f);

        private readonly List<SkyOverlay> overlays = new List<SkyOverlay> { new WeatherOverlay_GluttoniumFallout() };

        public override int TransitionTicks => 1200;

        public override string Label => intensityMultiplier >= 3.0f
            ? "severe gluttonium fallout"
            : (sustainedByCoolingTower ? "gluttonium cooling plume" : base.Label);

        public override string TooltipString
        {
            get
            {
                string extra = intensityMultiplier >= 3.0f
                    ? "\n\nIntensity: SEVERE (Caloric Saturation Strike — rapid outdoor fattening!)."
                    : (sustainedByCoolingTower
                        ? "\n\nSource: Open-loop Rimatomics Cooling Tower venting (disperses shortly after venting stops)."
                        : "\n\nIntensity: Moderate ambient gluttonium fallout.");
                return base.TooltipString + extra;
            }
        }

        public static GameCondition_GluttoniumFallout TriggerOrSustain(
            Map map,
            int durationTicks,
            float intensity = 1.0f,
            bool fromCoolingTower = false,
            bool permanent = false)
        {
            if (map?.gameConditionManager == null)
                return null;

            GameConditionDef def = DefDatabase<GameConditionDef>.GetNamedSilentFail("RR_GluttoniumFallout");
            if (def == null)
                return null;

            GameCondition_GluttoniumFallout existing = map.gameConditionManager.GetActiveCondition(def) as GameCondition_GluttoniumFallout;
            if (existing != null)
            {
                if (intensity > existing.intensityMultiplier)
                    existing.intensityMultiplier = intensity;
                if (fromCoolingTower && existing.intensityMultiplier < 2.5f)
                    existing.sustainedByCoolingTower = true;
                if (!existing.Permanent && durationTicks > 0)
                {
                    int targetEnd = Find.TickManager.TicksGame + durationTicks;
                    if (existing.startTick + existing.Duration < targetEnd)
                        existing.Duration = targetEnd - existing.startTick;
                }
                return existing;
            }

            GameCondition_GluttoniumFallout cond = GameConditionMaker.MakeCondition(def, durationTicks) as GameCondition_GluttoniumFallout;
            if (cond == null)
                return null;

            cond.intensityMultiplier = Mathf.Clamp(intensity, 0.5f, 8.0f);
            cond.sustainedByCoolingTower = fromCoolingTower;
            cond.Permanent = permanent;
            map.gameConditionManager.RegisterCondition(cond);
            return cond;
        }

        public override void GameConditionTick()
        {
            List<Map> maps = AffectedMaps;
            for (int i = 0; i < overlays.Count; i++)
                for (int j = 0; j < maps.Count; j++)
                    overlays[i].TickOverlay(maps[j], 1f);

            int tick = Find.TickManager.TicksGame;
            bool dose = tick % PawnIntervalTicks == 0;
            bool haze = tick % HazeIntervalTicks == 0;
            if (!dose && !haze)
                return;

            for (int i = 0; i < maps.Count; i++)
            {
                Map map = maps[i];
                if (haze && map == Find.CurrentMap)
                    SpawnHazePuffs(map);
                if (dose)
                    ExposeOutdoorPawns(map);
            }
        }

        private void SpawnHazePuffs(Map map)
        {
            CellRect view = Find.CameraDriver.CurrentViewRect.ExpandedBy(2).ClipInsideMap(map);
            int puffs = intensityMultiplier >= 3.0f ? 8 : 4;
            for (int i = 0; i < puffs; i++)
            {
                IntVec3 c = view.RandomCell;
                if (c.InBounds(map) && !c.Roofed(map) && c.Walkable(map))
                    FleckMaker.ThrowDustPuffThick(c.ToVector3Shifted(), map, Rand.Range(1.2f, 2.3f), HazeColor);
            }
        }

        private void ExposeOutdoorPawns(Map map)
        {
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            float mult = Mathf.Clamp(intensityMultiplier, 0.5f, 8.0f);

            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p == null || p.Dead || !p.RaceProps.Humanlike)
                    continue;
                if (p.kindDef.immuneToGameConditionEffects || p.Position.Roofed(map))
                    continue;
                if (!Hediff_GluttoniumExposure.SupportsGluttoniumWeightGain(p))
                    continue;

                float toxRes = Mathf.Clamp01(p.GetStatValue(StatDefOf.ToxicResistance));
                float extShield = FluxLogisticsUtility.GetExternalFluxProtection(p);
                float pass = (1f - toxRes * 0.80f) * (1f - extShield);
                if (pass <= 0.04f)
                    continue;

                // Exposure buildup + ambient weight gain scaled by intensity!
                float exposureDose = 0.014f * mult * pass;
                FluxLogisticsUtility.ApplyFluxDose(p, exposureDose, gasPressureDose: mult >= 3.5f ? 0.03f * pass : 0f, isVoidFlux: false);

                // Direct ambient caloric uptake (~1.8 kg/hr at 1x plume; ~14-20 kg/hr at 5x severe ICBM fallout!)
                float kilosThisCheck = 0.18f * mult * pass;
                FullnessAndDietStats_ThingComp fnd = p.TryGetComp<FullnessAndDietStats_ThingComp>();
                if (fnd != null && !fnd.Disabled)
                {
                    fnd.AddExposureFullness(0.045f * mult * pass);
                    HediffUtility.QueueWeightGain(p, kilosThisCheck, durationTicks: 2400);
                }

                if (mult >= 3.0f && Rand.Chance(0.35f))
                    FleckMaker.ThrowDustPuffThick(p.DrawPos, map, 0.9f, HazeColor);
            }
        }

        public override void GameConditionDraw(Map map)
        {
            for (int i = 0; i < overlays.Count; i++)
                overlays[i].DrawOverlay(map);
        }

        public override List<SkyOverlay> SkyOverlays(Map map) => overlays;

        public override float SkyTargetLerpFactor(Map map) =>
            GameConditionUtility.LerpInOutValue(this, TransitionTicks, intensityMultiplier >= 3.0f ? 0.68f : 0.42f);

        public override SkyTarget? SkyTarget(Map map) => new SkyTarget(0.84f, FalloutColors, 1f, 1f);

        public override bool AllowEnjoyableOutsideNow(Map map) => intensityMultiplier < 2.5f;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref intensityMultiplier, "rrGlutFalloutIntensity", 1.0f);
            Scribe_Values.Look(ref sustainedByCoolingTower, "rrGlutFalloutCoolingTower", false);
        }
    }

    [StaticConstructorOnStartup]
    public class WeatherOverlay_GluttoniumFallout : WeatherOverlayDualPanner
    {
        private static readonly Material FalloutOverlayWorld;

        static WeatherOverlay_GluttoniumFallout()
        {
            FalloutOverlayWorld = new Material(MatLoader.LoadMat("Weather/SnowOverlayWorld"));
            FalloutOverlayWorld.color = new Color(1.0f, 0.36f, 0.78f, 0.85f);
        }

        public WeatherOverlay_GluttoniumFallout()
        {
            worldOverlayMat = FalloutOverlayWorld;
            worldOverlayPanSpeed1 = 0.0008f;
            worldPanDir1 = new Vector2(-0.22f, -1f).normalized;
            worldOverlayPanSpeed2 = 0.0012f;
            worldPanDir2 = new Vector2(-0.18f, -1f).normalized;
        }
    }
}
