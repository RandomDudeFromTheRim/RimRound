using RimRound.ComplexLogistics;
using RimRound.Comps;
using RimRound.Hediffs;
using RimRound.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace RimRoundRimatomics
{
    /// <summary>
    /// Spec §6 Mandatory Guardrail:
    /// Lightweight per-sabot chainId deduplication tracker pruned after 600 ticks so
    /// overlapping shards stack with diminishing returns and never double-burst the same pawn!
    /// </summary>
    public static class VoidChainBurstTracker
    {
        private sealed class ChainRecord
        {
            public int createdTick;
            public readonly Dictionary<int, int> hitCounts = new Dictionary<int, int>();
            public readonly HashSet<int> burstStarted = new HashSet<int>();
        }

        private static int nextChainId = 1;
        private static readonly Dictionary<int, ChainRecord> chains = new Dictionary<int, ChainRecord>();
        private static int lastPruneTick = 0;

        public static int AllocateChainId()
        {
            int now = Find.TickManager?.TicksGame ?? 0;
            PruneOld(now);
            int id = nextChainId++;
            if (nextChainId > 100000000) nextChainId = 1;
            chains[id] = new ChainRecord { createdTick = now };
            return id;
        }

        /// <summary>
        /// Records a hit on pawn within chainId and returns diminishing returns multiplier
        /// (1.0 first hit, 0.5 second hit, 0.33 third hit, etc.).
        /// </summary>
        public static float RegisterHitAndGetDiminishingFactor(int chainId, Pawn pawn)
        {
            if (pawn == null || chainId <= 0)
                return 1f;
            int now = Find.TickManager?.TicksGame ?? 0;
            PruneOld(now);
            if (!chains.TryGetValue(chainId, out ChainRecord rec))
            {
                rec = new ChainRecord { createdTick = now };
                chains[chainId] = rec;
            }
            int prev = rec.hitCounts.TryGetValue(pawn.thingIDNumber, out int c) ? c : 0;
            rec.hitCounts[pawn.thingIDNumber] = prev + 1;
            return 1f / (1f + prev * 0.85f);
        }

        public static bool TryMarkBurstStarted(int chainId, Pawn pawn)
        {
            if (pawn == null) return false;
            if (chainId <= 0) return true;
            if (!chains.TryGetValue(chainId, out ChainRecord rec))
            {
                rec = new ChainRecord { createdTick = Find.TickManager?.TicksGame ?? 0 };
                chains[chainId] = rec;
            }
            return rec.burstStarted.Add(pawn.thingIDNumber);
        }

        private static void PruneOld(int now)
        {
            if (now < lastPruneTick)
            {
                // Loaded an earlier save or started a new game: discard stale chain records.
                chains.Clear();
                lastPruneTick = now;
                return;
            }
            if (now - lastPruneTick < 120)
                return;
            lastPruneTick = now;
            List<int> expired = null;
            foreach (var kv in chains)
            {
                if (now - kv.Value.createdTick > 600)
                {
                    if (expired == null) expired = new List<int>();
                    expired.Add(kv.Key);
                }
            }
            if (expired != null)
            {
                for (int i = 0; i < expired.Count; i++)
                    chains.Remove(expired[i]);
            }
        }

        /// <summary>
        /// Launches the next generation of RR_VoidFleshShard projectiles radially around origin!
        /// Gen 0 burst -> 6-8 Gen 1 high-velocity shards
        /// Gen 1 burst -> 3-4 Gen 2 medium-velocity shards
        /// Gen 2 burst -> 1-2 Gen 3 short-range droplets
        /// Gen 3       -> 0 (HARD CAP)
        /// </summary>
        public static void SpawnSecondaryShards(Map map, IntVec3 origin, Thing launcher, int chainId, int nextGeneration)
        {
            if (map == null || nextGeneration < 1 || nextGeneration > 3)
                return;

            ThingDef shardDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_VoidFleshShard");
            if (shardDef == null)
                return;

            int shardCount;
            float range;
            switch (nextGeneration)
            {
                case 1:
                    shardCount = Rand.RangeInclusive(6, 8);
                    range = 14f;
                    break;
                case 2:
                    shardCount = Rand.RangeInclusive(3, 4);
                    range = 9.5f;
                    break;
                case 3:
                    shardCount = Rand.RangeInclusive(1, 2);
                    range = 5.5f;
                    break;
                default:
                    return;
            }

            float angleOffset = Rand.Range(0f, 360f);
            float step = 360f / shardCount;

            for (int i = 0; i < shardCount; i++)
            {
                float deg = angleOffset + i * step + Rand.Range(-14f, 14f);
                float rad = deg * Mathf.Deg2Rad;
                IntVec3 dest = origin + new IntVec3(Mathf.RoundToInt(Mathf.Cos(rad) * range), 0, Mathf.RoundToInt(Mathf.Sin(rad) * range));
                dest.x = Mathf.Clamp(dest.x, 1, map.Size.x - 2);
                dest.z = Mathf.Clamp(dest.z, 1, map.Size.z - 2);

                Projectile_VoidFleshShard shard = GenSpawn.Spawn(shardDef, origin, map, WipeMode.Vanish) as Projectile_VoidFleshShard;
                if (shard == null)
                    continue;
                shard.chainId = chainId;
                shard.generation = nextGeneration;
                shard.Launch(
                    launcher ?? shard,
                    origin.ToVector3Shifted(),
                    new LocalTargetInfo(dest),
                    new LocalTargetInfo(dest),
                    ProjectileHitFlags.All);
            }
        }

        public static void ApplyVoidChainHit(Pawn victim, Map map, Thing launcher, int chainId, int generation)
        {
            if (victim == null || victim.Dead || map == null)
                return;

            float dim = RegisterHitAndGetDiminishingFactor(chainId, victim);
            float potency;
            switch (generation)
            {
                case 0: potency = 1.00f; break;
                case 1: potency = 0.60f; break;
                case 2: potency = 0.30f; break;
                default: potency = 0.15f; break;
            }
            float effPotency = potency * dim;

            // Non-weight pawns / androids still absorb heavy hidden Void carrier dust + grime
            if (!Hediff_GluttoniumExposure.SupportsGluttoniumWeightGain(victim))
            {
                FluxLogisticsUtility.ApplyFluxDose(victim, 0.90f * effPotency, 0f, isVoidFlux: true);
                return;
            }

            // Immediate swell + gas pressure + void exposure
            float kilosGain = 165f * effPotency;
            RimRound.Utilities.HediffUtility.AddHediffSeverity(
                RimRound.Defs.HediffDefOf.RimRound_Weight,
                victim,
                kilosGain * 0.001f,
                triggerMessages: false,
                useWeightMultipliers: true);

            FluxLogisticsUtility.ApplyFluxDose(victim, 0.55f * effPotency, gasPressureDose: 0.75f * effPotency, isVoidFlux: true);

            // Gen 3 is HARD CAP: adds weight + RR_GasPressure and terminates cleanly!
            if (generation >= 3)
                return;

            // Respect BurstPoint.CannotBurst (ghouls, void-touched)
            if (BurstPoint.CannotBurst(victim))
                return;

            // Determine whether this generation triggers a rapid 3-5s swell into detonation!
            bool shouldBurst = false;
            if (generation == 0)
            {
                shouldBurst = true; // Gen 0 direct sabot blast: guaranteed rapid 3-5s swell into burst!
            }
            else if (generation == 1)
            {
                // Gen 1 (60% potency): pops light/medium/heavy targets; power armor reduces chance to near-immobility!
                float sharpArmor = victim.GetStatValue(StatDefOf.ArmorRating_Sharp);
                shouldBurst = BurstPoint.IsPast(victim) || (sharpArmor < 0.85f && Rand.Chance(0.75f * dim));
            }
            else if (generation == 2)
            {
                // Gen 2 (30% potency): only bursts pawns already near/past limit!
                shouldBurst = BurstPoint.IsPast(victim) || BurstPoint.KilosRemaining(victim) < 45f;
            }

            if (!shouldBurst)
                return;

            if (!TryMarkBurstStarted(chainId, victim))
                return;

            // Apply rapid 3-5s swelling countdown (Hediff_VoidChainBurst) which detonates & launches next-gen shards!
            HediffDef cbDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_VoidChainBurst");
            if (cbDef != null)
            {
                Hediff_VoidChainBurst h = HediffMaker.MakeHediff(cbDef, victim) as Hediff_VoidChainBurst;
                if (h != null)
                {
                    h.chainId = chainId;
                    h.generation = generation;
                    h.launcher = launcher;
                    h.ticksRemaining = generation == 0 ? Rand.RangeInclusive(180, 260) : Rand.RangeInclusive(110, 175);
                    victim.health.AddHediff(h);
                }
            }
        }
    }

    // -------------------------------------------------------------------------
    // Gen 0 Impact Projectile (Punisher Void-Gluttonium Sabot & Mortar Cousin)
    // -------------------------------------------------------------------------
    public class Projectile_VoidGluttoniumSabot : Projectile_Explosive
    {
        protected override void Explode()
        {
            Map map = Map;
            IntVec3 pos = Position;
            Thing instigator = launcher;
            float radius = Mathf.Max(2.8f, def.projectile.explosionRadius);

            base.Explode();

            if (map == null || !pos.InBounds(map))
                return;

            int chainId = VoidChainBurstTracker.AllocateChainId();

            // Primary Gen 0 Meld Aerosol + Gas Pressure shockwave
            FluxLogisticsUtility.TriggerFluxRupture(map, pos, 55f, isVoidFlux: true);

            // Hit all pawns inside Gen 0 primary blast radius
            List<Pawn> victims = new List<Pawn>();
            foreach (Pawn p in map.mapPawns.AllPawnsSpawned)
            {
                if (p != null && !p.Dead && p.Position.InHorDistOf(pos, radius))
                    victims.Add(p);
            }
            for (int i = 0; i < victims.Count; i++)
                VoidChainBurstTracker.ApplyVoidChainHit(victims[i], map, instigator, chainId, generation: 0);

            // Immediately spray 6-8 high-velocity Gen 1 RR_VoidFleshShard projectiles in 360°!
            VoidChainBurstTracker.SpawnSecondaryShards(map, pos, instigator, chainId, nextGeneration: 1);

            // Feed Rimatomics live test-fire research step for Void-Gluttonium Chain-Burst Sabot!
            Rimatomics.DubUtils.GetResearch()?.GatherData("RR_VoidSabot", 25f);
        }
    }

    // -------------------------------------------------------------------------
    // Gen 1 / Gen 2 / Gen 3 Secondary Void-Flesh Shrapnel Projectile
    // -------------------------------------------------------------------------
    public class Projectile_VoidFleshShard : Projectile
    {
        public int chainId;
        public int generation = 1;

        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            Map map = Map;
            IntVec3 pos = Position;
            Thing instigator = launcher;

            if (!blockedByShield && map != null)
            {
                FleckMaker.ThrowDustPuffThick(pos.ToVector3Shifted(), map, 0.85f, new Color(0.75f, 0.25f, 0.85f, 0.65f));
                if (hitThing is Pawn directVictim && !directVictim.Dead)
                {
                    VoidChainBurstTracker.ApplyVoidChainHit(directVictim, map, instigator, chainId, generation);
                }
                else
                {
                    // Small splash radius (1.4 cells) on ground impact so shards catch tight formations!
                    foreach (Pawn p in map.mapPawns.AllPawnsSpawned)
                    {
                        if (p != null && !p.Dead && p.Position.InHorDistOf(pos, 1.4f))
                            VoidChainBurstTracker.ApplyVoidChainHit(p, map, instigator, chainId, generation);
                    }
                }
            }

            base.Impact(hitThing, blockedByShield);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref chainId, "voidChainId", 0);
            Scribe_Values.Look(ref generation, "voidChainGen", 1);
        }
    }

    // -------------------------------------------------------------------------
    // 3–5 Second Rapid-Swell Detonation Countdown Hediff (Gen 0, Gen 1, Gen 2)
    // Respects BurstPoint.CannotBurst AND GlobalSettings.burstingEnabled!
    // -------------------------------------------------------------------------
    public class Hediff_VoidChainBurst : Hediff
    {
        public int chainId;
        public int generation;
        public int ticksRemaining = 210;
        public Thing launcher;

        public override void Tick()
        {
            base.Tick();
            if (pawn == null || pawn.Dead)
                return;

            ticksRemaining--;
            if (ticksRemaining % 20 == 0)
            {
                // Rapidly inflate during the 3-5s countdown!
                RimRound.Utilities.HediffUtility.AddHediffSeverity(
                    RimRound.Defs.HediffDefOf.RimRound_Weight,
                    pawn,
                    0.025f,
                    triggerMessages: false,
                    useWeightMultipliers: false);
                if (pawn.Spawned && pawn.Map != null)
                    FleckMaker.ThrowDustPuffThick(pawn.DrawPos, pawn.Map, 0.8f, new Color(0.78f, 0.28f, 0.88f, 0.55f));
            }

            if (ticksRemaining > 0)
                return;

            Map map = pawn.Map;
            IntVec3 pos = pawn.Position;
            pawn.health.RemoveHediff(this);

            if (map == null || BurstPoint.CannotBurst(pawn))
                return;

            if (GlobalSettings.burstingEnabled)
            {
                // Full chain-burst detonation into RR_BlobWalls + RR_VoidGluttonium + next-gen shards!
                int nextGen = generation + 1;
                MeldBurstUtility.Burst(
                    pawn,
                    $"{pawn.LabelShort} swelled violently from a Void-Gluttonium chain-burst (Gen {generation}) and detonated into fleshmass!",
                    bonusGluttonium: generation == 0 ? 4 : 1);

                if (nextGen <= 3)
                    VoidChainBurstTracker.SpawnSecondaryShards(map, pos, launcher, chainId, nextGen);
            }
            else
            {
                // Spec §6 Mandatory Guardrail: Graceful non-lethal fallback when burstingEnabled == false!
                // Swell dramatically and vent RR_GasPressure + RR_MeldAerosol without killing or spawning RR_BlobWalls.
                RimRound.Utilities.HediffUtility.AddHediffSeverity(
                    RimRound.Defs.HediffDefOf.RimRound_Weight,
                    pawn,
                    0.18f,
                    triggerMessages: false,
                    useWeightMultipliers: false);
                FluxLogisticsUtility.ApplyFluxDose(pawn, 0.50f, gasPressureDose: 0.98f, isVoidFlux: true);
                map.GetComponent<MapComp_RRGasGrid>()?.AddGas(pos, RRGasType.fatteningGas, 180, canOverflow: true);
                FleckMaker.ThrowDustPuffThick(pos.ToVector3Shifted(), map, 2.2f, new Color(0.75f, 0.25f, 0.88f, 0.65f));
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref chainId, "chainId", 0);
            Scribe_Values.Look(ref generation, "generation", 0);
            Scribe_Values.Look(ref ticksRemaining, "ticksRemaining", 210);
            Scribe_References.Look(ref launcher, "launcher");
        }
    }
}
