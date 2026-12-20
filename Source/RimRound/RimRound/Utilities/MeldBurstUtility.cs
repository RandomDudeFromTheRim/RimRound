using RimRound.Comps;
using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace RimRound.Utilities
{
    public static class MeldBurstUtility
    {
        /// <summary>
        /// Binary-compatible 3-arg overload preserved for external callers (e.g. RimRoundRimatomics).
        /// </summary>
        public static void BeginBurst(Pawn pawn, string message = null, int bonusGluttonium = 0)
        {
            BeginBurst(pawn, message, bonusGluttonium, infectiousRupture: false, splashRadius: 5.5f);
        }

        /// <summary>
        /// Starts the burst: a few seconds of swelling, trembling and gurgling
        /// (Hediff_RRBursting), then Burst. Does nothing if it has already begun.
        /// </summary>
        public static void BeginBurst(Pawn pawn, string message, int bonusGluttonium, bool infectiousRupture, float splashRadius = 6.5f)
        {
            if (pawn == null || pawn.Dead || pawn.health.hediffSet.HasHediff(Defs.HediffDefOf.RR_Bursting))
                return;
            var h = (Hediffs.Hediff_RRBursting)HediffMaker.MakeHediff(Defs.HediffDefOf.RR_Bursting, pawn);
            h.message = message;
            h.bonusGluttonium = bonusGluttonium;
            h.infectiousRupture = infectiousRupture;
            h.splashRadius = splashRadius;
            pawn.health.AddHediff(h);
        }

        /// <summary>
        /// Binary-compatible 3-arg Burst overload.
        /// </summary>
        public static void Burst(Pawn pawn, string message = null, int bonusGluttonium = 0)
        {
            Burst(pawn, message, bonusGluttonium, infectiousRupture: false, splashRadius: 5.5f);
        }

        /// <summary>
        /// Applies Infectious Rupture exposure, honoring ToxicResistance, hazmat gear, and post-burst immunity.
        /// </summary>
        public static bool TryInfectWithRupture(Pawn target, float baseSeverity, bool ignoreResistance = false)
        {
            if (target == null || target.Dead || !target.RaceProps.Humanlike || target.health?.hediffSet == null)
                return false;
            if (!Hediffs.Hediff_GluttoniumExposure.SupportsGluttoniumWeightGain(target))
                return false;

            HediffDef imm = DefDatabase<HediffDef>.GetNamedSilentFail("RR_InfectiousRuptureImmunity");
            if (!ignoreResistance && imm != null && target.health.hediffSet.HasHediff(imm))
                return false;

            HediffDef rupDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_InfectiousRupture");
            if (rupDef == null)
                return false;

            float eff = baseSeverity;
            if (!ignoreResistance)
            {
                float resist = Mathf.Clamp01(target.GetStatValue(StatDefOf.ToxicResistance));
                if (resist >= 0.98f)
                    return false;
                eff *= (1f - resist * 0.75f);
            }

            if (eff <= 0.005f)
                return false;

            Hediff existing = target.health.hediffSet.GetFirstHediffOfDef(rupDef);
            if (existing == null)
            {
                existing = HediffMaker.MakeHediff(rupDef, target);
                existing.Severity = Mathf.Min(1.0f, eff);
                target.health.AddHediff(existing);
            }
            else
            {
                existing.Severity = Mathf.Min(1.0f, existing.Severity + eff);
            }
            return true;
        }

        /// <summary>
        /// Splashes Infectious Rupture spores &amp; meld gas outward from a burst or slain infected target,
        /// and optionally drops harvestable RR_RuptureSludge for bioweapon alchemy.
        /// </summary>
        public static void SplashInfectiousRupture(Map map, IntVec3 pos, Pawn sourcePawn, float radius, float baseSeverity, bool dropSludge, int sludgeCount, bool meldSporeOnly = false)
        {
            if (map == null || !pos.InBounds(map))
                return;

            // Release localized meld aerosol gas and crimson-violet slime splatter
            MapComp_RRGasGrid gas = map.GetComponent<MapComp_RRGasGrid>();
            foreach (IntVec3 c in GenRadial.RadialCellsAround(pos, Mathf.Min(radius, 3.2f), useCenter: true))
            {
                if (!c.InBounds(map) || !c.Walkable(map) || !GenSight.LineOfSight(pos, c, map, skipFirstCell: true))
                    continue;
                gas?.AddGas(c, RRGasType.meldGas, meldSporeOnly ? 45 : 85);
                if (Rand.Chance(0.32f))
                    FilthMaker.TryMakeFilth(c, map, ThingDefOf.Filth_Slime);
            }

            FleckMaker.ThrowDustPuffThick(pos.ToVector3Shifted(), map, 2.2f, new Color(0.86f, 0.25f, 0.54f, 0.75f));

            // Contagion splash onto nearby humanlikes with line-of-sight
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p == null || p == sourcePawn || p.Dead || !p.RaceProps.Humanlike)
                    continue;
                if (!p.Position.InHorDistOf(pos, radius))
                    continue;
                if (!GenSight.LineOfSight(pos, p.Position, map, skipFirstCell: true))
                    continue;

                float dist = (p.Position - pos).LengthHorizontal;
                float falloff = Mathf.Clamp(1f - (dist / (radius + 1f)) * 0.55f, 0.35f, 1f);
                if (meldSporeOnly)
                {
                    float resist = Mathf.Clamp01(p.GetStatValue(StatDefOf.ToxicResistance));
                    if (resist < 0.95f && Hediffs.Hediff_GluttoniumExposure.SupportsGluttoniumWeightGain(p))
                    {
                        Hediff ma = p.health?.hediffSet?.GetFirstHediffOfDef(Defs.HediffDefOf.RR_MeldAerosol);
                        float add = baseSeverity * falloff * (1f - resist * 0.75f);
                        if (ma == null)
                        {
                            ma = HediffMaker.MakeHediff(Defs.HediffDefOf.RR_MeldAerosol, p);
                            ma.Severity = Mathf.Min(0.85f, add);
                            p.health.AddHediff(ma);
                        }
                        else
                        {
                            ma.Severity = Mathf.Min(0.95f, ma.Severity + add);
                        }
                    }
                }
                else
                {
                    TryInfectWithRupture(p, baseSeverity * falloff);
                }
            }

            if (dropSludge && sludgeCount > 0)
            {
                ThingDef sludgeDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_RuptureSludge");
                if (sludgeDef != null)
                {
                    int remaining = sludgeCount;
                    int limit = Mathf.Max(1, sludgeDef.stackLimit);
                    while (remaining > 0)
                    {
                        Thing s = ThingMaker.MakeThing(sludgeDef);
                        s.stackCount = Mathf.Min(remaining, limit);
                        remaining -= s.stackCount;
                        GenPlace.TryPlaceThing(s, pos, map, ThingPlaceMode.Near);
                    }
                }
            }
        }

        /// <summary>
        /// The pawn swells past bearing and bursts: it dies, its body gone, into a spray of
        /// blob walls, void gluttonium, and (for infectious/meld bursts) contagious Rupture Sludge.
        /// </summary>
        public static void Burst(Pawn pawn, string message, int bonusGluttonium, bool infectiousRupture, float splashRadius = 6.5f)
        {
            if (pawn == null || pawn.Dead || pawn.Map == null)
                return;

            Map map = pawn.Map;
            IntVec3 pos = pawn.Position;
            bool hadMeldAerosol = pawn.health?.hediffSet?.HasHediff(Defs.HediffDefOf.RR_MeldAerosol) == true;
            HediffDef rupDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_InfectiousRupture");
            bool hadInfectious = infectiousRupture || (rupDef != null && pawn.health?.hediffSet?.HasHediff(rupDef) == true);

            // what bursts out of them is their own flesh, in their own skin
            Color? skin = pawn.story != null ? pawn.story.SkinColor : (Color?)null;
            ThingDef fleshDef = (skin.HasValue ? DefDatabase<ThingDef>.GetNamedSilentFail("RR_BurstFlesh") : null) ?? ThingDef.Named("RR_BlobWall");

            float weightSev = pawn.health?.hediffSet?.GetFirstHediffOfDef(Defs.HediffDefOf.RimRound_Weight)?.Severity ?? 0.035f;
            float meldSev = pawn.health?.hediffSet?.GetFirstHediffOfDef(Defs.HediffDefOf.RR_MeldGrowth)?.Severity ?? 0f;
            float extraKilos = (weightSev / 0.001f) + (meldSev * 10f);

            int blobWallCount = 1 + (int)(extraKilos / 20f);
            blobWallCount = Mathf.Clamp(blobWallCount, 3, 80);
            float blobRadius = 1.5f + extraKilos * 0.004f;

            Messages.Message(
                message ?? $"{pawn.LabelShort}'s body swells and bursts, releasing a torrent of fleshmass that solidifies into blob walls!",
                new LookTargets(pawn),
                MessageTypeDefOf.ThreatBig);

            // a wet, fleshy burst, like a fleshmass heart dying: meat spray, flying
            // chunks, blood everywhere - not a smoke puff
            if (ModsConfig.AnomalyActive)
            {
                DefDatabase<EffecterDef>.GetNamedSilentFail("FleshmassHeartDestroyed")?.Spawn(pos, map).Cleanup();
                FleshbeastUtility.MeatSplatter(Rand.RangeInclusive(6, 10), pos, map, FleshbeastUtility.MeatExplosionSize.Large);
            }
            else
            {
                GenExplosion.DoExplosion(pos, map, 2.9f, DamageDefOf.Smoke, null);
            }
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(pos, 2.4f, useCenter: true))
                if (cell.InBounds(map) && cell.Walkable(map) && Rand.Chance(0.55f))
                    FilthMaker.TryMakeFilth(cell, map, ThingDefOf.Filth_Blood);
            if (map == Find.CurrentMap)
                Find.CameraDriver.shaker.DoShake(1f);

            pawn.Kill(null);
            pawn.Corpse?.Destroy();

            // Contagious splash + brewable Rupture Sludge drops for Infectious Rupture & Meld Aerosol bursts!
            if (hadInfectious)
            {
                int sludgeDrops = Rand.RangeInclusive(3, 5) + Mathf.Min((int)(extraKilos / 120f), 4);
                SplashInfectiousRupture(map, pos, pawn, splashRadius, baseSeverity: 0.36f, dropSludge: true, sludgeCount: sludgeDrops, meldSporeOnly: false);
            }
            else if (hadMeldAerosol)
            {
                int sludgeDrops = Rand.RangeInclusive(1, 3) + Mathf.Min((int)(extraKilos / 200f), 2);
                SplashInfectiousRupture(map, pos, pawn, Mathf.Min(splashRadius, 4.8f), baseSeverity: 0.28f, dropSludge: true, sludgeCount: sludgeDrops, meldSporeOnly: true);
            }

            int spawned = 0;
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(pos, blobRadius, useCenter: true))
            {
                if (spawned >= blobWallCount)
                    break;

                if (!cell.InBounds(map) || !cell.Walkable(map)
                    || cell.GetEdifice(map) != null || cell.GetFirstItem(map) != null)
                    continue;

                if (!Rand.Chance(0.65f))
                    continue;

                Thing wall = ThingMaker.MakeThing(fleshDef);
                if (skin.HasValue)
                    wall.TryGetComp<CompColorable>()?.SetColor(skin.Value);
                GenSpawn.Spawn(wall, cell, map, Rot4.North, WipeMode.Vanish);
                spawned++;
            }

            int gluttoniumCount = Rand.RangeInclusive(3, 8) + Mathf.Min((int)(extraKilos * 0.005f), 12) + bonusGluttonium;
            IntVec3[] offsets = {
                new IntVec3(1, 0, 0), new IntVec3(-1, 0, 0),
                new IntVec3(0, 0, 1), new IntVec3(0, 0, -1)
            };
            foreach (IntVec3 offset in offsets)
            {
                IntVec3 cell = pos + offset;
                if (cell.InBounds(map) && cell.Walkable(map))
                {
                    int dropCount = gluttoniumCount;
                    if (dropCount > 8) dropCount = 8;
                    if (dropCount > 0)
                    {
                        Thing ore = ThingMaker.MakeThing(ThingDef.Named("RR_VoidGluttonium"));
                        ore.stackCount = dropCount;
                        gluttoniumCount -= dropCount;
                        GenPlace.TryPlaceThing(ore, cell, map, ThingPlaceMode.Near);
                    }
                }
            }
            if (gluttoniumCount > 0)
            {
                // more than the four neighbouring cells took (bonus yield): heap the rest nearby
                Thing rest = ThingMaker.MakeThing(ThingDef.Named("RR_VoidGluttonium"));
                rest.stackCount = gluttoniumCount;
                GenPlace.TryPlaceThing(rest, pos, map, ThingPlaceMode.Near);
            }

            foreach (Pawn p in map.mapPawns.FreeColonistsSpawned)
            {
                float dist = (p.Position - pos).LengthHorizontal;
                if (dist > 30f) continue;
                ThingComp_PawnAttitude witnessAtt = p.TryGetComp<ThingComp_PawnAttitude>();
                if (witnessAtt == null) continue;
                if (witnessAtt.weightOpinion >= WeightOpinion.NeutralPlus)
                    p.needs?.mood?.thoughts?.memories?.TryGainMemory(ThoughtDef.Named("RR_WitnessedBloatedDeath_Aroused"));
                else
                    p.needs?.mood?.thoughts?.memories?.TryGainMemory(ThoughtDef.Named("RR_WitnessedBloatedDeath_Horror"));
            }
        }
    }
}
