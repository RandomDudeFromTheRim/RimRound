using HarmonyLib;
using Rimatomics;
using RimRound.ComplexLogistics;
using RimRound.Comps;
using RimRound.Hediffs;
using RimRound.Incidents;
using RimRound.Utilities;
using RimWorld;
using RimWorld.Planet;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;
using HediffUtility = RimRound.Utilities.HediffUtility;

namespace RimRoundRimatomics
{
    // =========================================================================
    // B5: LIBERATOR CALORIC SATURATION WARHEAD & ICBM SYSTEM
    //     - Much cheaper than FissionWarhead (28 Gluttonium + 55 Steel + 2 Comp + 35 Chemfuel)
    //     - Severe weight gain (+120..+440 kg) + Severe Gluttonium Fallout (5.0x)
    //     - World-map strike spares enemy base loot & pre-bloats defenders into
    //       immobile 350+ kg targets when you raid the tile!
    // =========================================================================

    public static class CaloricSiloTracker
    {
        public const int MaxCaloricMissiles = 5;
        public const int ChemfuelPerCaloricMissile = 75;

        internal sealed class SiloState
        {
            public int caloricMagazine;
        }

        private static readonly ConditionalWeakTable<MissileSilo, SiloState> States =
            new ConditionalWeakTable<MissileSilo, SiloState>();

        public static int GetCaloricCount(MissileSilo silo)
        {
            return silo != null && States.TryGetValue(silo, out SiloState st) ? st.caloricMagazine : 0;
        }

        public static void SetCaloricCount(MissileSilo silo, int count)
        {
            if (silo == null) return;
            States.GetOrCreateValue(silo).caloricMagazine = Mathf.Clamp(count, 0, MaxCaloricMissiles);
        }

        public static void AddCaloricMissile(MissileSilo silo, int delta = 1)
        {
            if (silo == null) return;
            SiloState st = States.GetOrCreateValue(silo);
            st.caloricMagazine = Mathf.Clamp(st.caloricMagazine + delta, 0, MaxCaloricMissiles);
        }

        public static bool IsCaloricICBMUnlocked()
        {
            RimatomicResearchDef def = DefDatabase<RimatomicResearchDef>.GetNamedSilentFail("RR_Rimatomics_CaloricICBM");
            return (def != null && def.IsFinished) || DebugSettings.godMode;
        }

        public static bool IsSiloMannedAndPowered(MissileSilo silo, out string failReason)
        {
            failReason = null;
            if (silo == null || !silo.Spawned || silo.Map == null)
            {
                failReason = "Silo offline.";
                return false;
            }
            CompPowerTrader pwr = silo.GetComp<CompPowerTrader>();
            if (pwr != null && !pwr.PowerOn)
            {
                failReason = "No power.";
                return false;
            }
            // Verify a manned Rimatomics SACS console exists on the map
            MapComponent_Rimatomics mc = silo.Map.Rimatomics();
            bool hasMannedSacs = false;
            if (mc?.Consoles != null)
            {
                for (int i = 0; i < mc.Consoles.Count; i++)
                {
                    WeaponsConsole c = mc.Consoles[i];
                    if (c != null && c.Spawned && c.Manned)
                    {
                        hasMannedSacs = true;
                        break;
                    }
                }
            }
            if (!hasMannedSacs && !DebugSettings.godMode)
            {
                failReason = "Requires manned SACS weapons console.";
                return false;
            }
            return true;
        }

        /// <summary>
        /// Immediately loads 1 RR_GluttoniumWarhead + 75 Chemfuel from map stockpiles into the silo's caloric magazine
        /// (or sends a colonist via JobDriver_LoadCaloricSilo).
        /// </summary>
        public static bool TryConsumeLoadMaterialsNear(MissileSilo silo, out string reason)
        {
            reason = null;
            if (silo?.Map == null) { reason = "No map."; return false; }
            if (GetCaloricCount(silo) >= MaxCaloricMissiles) { reason = "Caloric magazine full (5/5)."; return false; }

            ThingDef whDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_GluttoniumWarhead");
            if (whDef == null) { reason = "Missing warhead def."; return false; }

            List<Thing> warheads = silo.Map.listerThings.ThingsOfDef(whDef);
            Thing chosenWarhead = null;
            for (int i = 0; i < warheads.Count; i++)
            {
                if (warheads[i] != null && warheads[i].Spawned && !warheads[i].IsForbidden(Faction.OfPlayer))
                {
                    chosenWarhead = warheads[i];
                    break;
                }
            }
            if (chosenWarhead == null)
            {
                reason = "Needs 1 Gluttonium Saturation Warhead in storage.";
                return false;
            }

            // Snapshot reachable stacks before destroying/splitting so Verse's live lister never skips shifted indices!
            List<Thing> liveFuels = silo.Map.listerThings.ThingsOfDef(ThingDefOf.Chemfuel);
            List<Thing> fuelSnapshot = new List<Thing>(liveFuels.Count);
            int totalFuel = 0;
            for (int i = 0; i < liveFuels.Count; i++)
            {
                Thing f = liveFuels[i];
                if (f != null && f.Spawned && !f.Destroyed && !f.IsForbidden(Faction.OfPlayer))
                {
                    fuelSnapshot.Add(f);
                    totalFuel += f.stackCount;
                }
            }
            if (totalFuel < ChemfuelPerCaloricMissile)
            {
                reason = $"Needs {ChemfuelPerCaloricMissile} Chemfuel ({totalFuel} available).";
                return false;
            }

            // Transactional: build a consumption plan first (no mutation), then commit fuel, then warhead.
            List<KeyValuePair<Thing, int>> plan = new List<KeyValuePair<Thing, int>>();
            int planned = 0;
            for (int i = 0; i < fuelSnapshot.Count && planned < ChemfuelPerCaloricMissile; i++)
            {
                Thing f = fuelSnapshot[i];
                if (f == null || f.Destroyed || !f.Spawned || f.stackCount <= 0)
                    continue;
                int take = Mathf.Min(ChemfuelPerCaloricMissile - planned, f.stackCount);
                plan.Add(new KeyValuePair<Thing, int>(f, take));
                planned += take;
            }
            if (planned < ChemfuelPerCaloricMissile || chosenWarhead == null || chosenWarhead.Destroyed || !chosenWarhead.Spawned)
            {
                reason = $"Needs {ChemfuelPerCaloricMissile} Chemfuel and a warhead; nothing was consumed.";
                return false;
            }

            for (int i = 0; i < plan.Count; i++)
                plan[i].Key.SplitOff(plan[i].Value).Destroy(DestroyMode.Vanish);
            chosenWarhead.SplitOff(1).Destroy(DestroyMode.Vanish);

            AddCaloricMissile(silo, 1);
            SoundDefOf.Tick_High?.PlayOneShot(SoundInfo.InMap(new TargetInfo(silo.Position, silo.Map)));
            Messages.Message(
                $"Loaded Caloric Saturation ICBM into Liberator ({GetCaloricCount(silo)}/{MaxCaloricMissiles} armed).",
                new LookTargets(silo),
                MessageTypeDefOf.PositiveEvent,
                historical: false);
            return true;
        }

        public static void LaunchAtLocalCell(MissileSilo silo, IntVec3 targetCell)
        {
            if (silo?.Map == null || GetCaloricCount(silo) <= 0)
                return;

            AddCaloricMissile(silo, -1);
            PlayLaunchFX(silo);
            SpawnIncomingCaloricWarhead(silo.Map, targetCell, silo.Faction);
            DubUtils.GetResearch()?.GatherData("RR_CaloricICBM", 50f);
        }

        public static void LaunchAtWorldTile(MissileSilo silo, int destTile, IntVec3 localCell)
        {
            if (silo?.Map == null || GetCaloricCount(silo) <= 0)
                return;

            WorldObjectDef woDef = DefDatabase<WorldObjectDef>.GetNamedSilentFail("RR_WorldObject_CaloricICBM");
            if (woDef == null)
                return;

            AddCaloricMissile(silo, -1);
            PlayLaunchFX(silo);

            WorldObject_CaloricICBM missile = WorldObjectMaker.MakeWorldObject(woDef) as WorldObject_CaloricICBM;
            if (missile == null)
                return;

            missile.Tile = silo.Map.Tile;
            missile.destinationTile = destTile;
            missile.targetLocalCell = localCell;
            missile.launcherFaction = silo.Faction;
            Find.WorldObjects.Add(missile);

            DubUtils.GetResearch()?.GatherData("RR_CaloricICBM", 50f);
            Messages.Message(
                "Caloric Saturation ICBM launched! Tracking magenta plume en route to target tile.",
                new LookTargets(missile),
                MessageTypeDefOf.NeutralEvent);
        }

        private static void PlayLaunchFX(MissileSilo silo)
        {
            SoundDef launchSfx = DefDatabase<SoundDef>.GetNamedSilentFail("rocketEngineLaunch");
            SoundDef doorSfx = DefDatabase<SoundDef>.GetNamedSilentFail("siloDoor");
            doorSfx?.PlayOneShot(SoundInfo.InMap(new TargetInfo(silo.Position, silo.Map)));
            launchSfx?.PlayOneShot(SoundInfo.InMap(new TargetInfo(silo.Position, silo.Map)));

            Color pinkPlume = new Color(1.0f, 0.36f, 0.80f, 0.85f);
            for (int k = 0; k < 8; k++)
            {
                Vector3 p = silo.TrueCenter() + new Vector3(Rand.Range(-2.2f, 2.2f), 0f, Rand.Range(-1.2f, 1.2f));
                FleckMaker.ThrowDustPuffThick(p, silo.Map, Rand.Range(2.0f, 3.8f), pinkPlume);
            }
        }

        public static void SpawnIncomingCaloricWarhead(Map map, IntVec3 targetCell, Faction launcherFaction)
        {
            if (map == null)
                return;
            if (!targetCell.IsValid || !targetCell.InBounds(map))
                targetCell = map.Center;

            ThingDef strikeDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_CaloricSaturationStrike");
            ThingDef skyDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_CaloricWarheadIncoming");
            if (strikeDef == null)
                return;

            Thing_CaloricSaturationStrike strike = ThingMaker.MakeThing(strikeDef) as Thing_CaloricSaturationStrike;
            if (strike == null)
                return;
            strike.launcherFaction = launcherFaction;

            if (skyDef != null)
                SkyfallerMaker.SpawnSkyfaller(skyDef, strike, targetCell, map);
            else
                GenSpawn.Spawn(strike, targetCell, map);
        }

        /// <summary>
        /// Core detonation payload: SEVERE weight gain (+120..+440 kg across 42 cells!) + dense fattening gas +
        /// Severe Gluttonium Fallout (5.0x for 3.5-5.5 days) + Gluttonium Rain — without glassing loot or buildings!
        /// </summary>
        public static void DetonateOnMap(Map map, IntVec3 epicenter, Faction launcherFaction)
        {
            if (map == null || !epicenter.InBounds(map))
                return;

            const float BlastRadius = 42f;
            Color blastPink = new Color(1.0f, 0.28f, 0.78f, 0.90f);

            SoundDef boomSfx = DefDatabase<SoundDef>.GetNamedSilentFail("nuclearBlastInMap")
                ?? DefDatabase<SoundDef>.GetNamedSilentFail("Explosion_GiantBomb");
            boomSfx?.PlayOneShot(SoundInfo.InMap(new TargetInfo(epicenter, map)));
            Find.CameraDriver?.shaker?.DoShake(4.2f);

            // Visual shockwave rings (non-destructive to structures/loot!)
            FleckMaker.ThrowDustPuffThick(epicenter.ToVector3Shifted(), map, 7.5f, blastPink);
            for (int r = 4; r <= 32; r += 7)
            {
                for (int k = 0; k < 12; k++)
                {
                    float ang = k * (Mathf.PI * 2f / 12f);
                    IntVec3 cell = epicenter + new IntVec3(Mathf.RoundToInt(Mathf.Cos(ang) * r), 0, Mathf.RoundToInt(Mathf.Sin(ang) * r));
                    if (cell.InBounds(map))
                        FleckMaker.ThrowDustPuffThick(cell.ToVector3Shifted(), map, 3.6f, blastPink);
                }
            }

            // Flood inner 22-cell radius with thick fattening gas!
            MapComp_RRGasGrid gasGrid = map.GetComponent<MapComp_RRGasGrid>();
            if (gasGrid != null)
            {
                foreach (IntVec3 c in GenRadial.RadialCellsAround(epicenter, 22f, useCenter: true))
                {
                    if (c.InBounds(map) && !c.Impassable(map) && Rand.Chance(0.45f))
                        gasGrid.AddGas(c, RRGasType.fatteningGas, 220, canOverflow: true);
                }
            }

            // SEVERE weight gain across all organic pawns within 42 cells!
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            int affected = 0;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p == null || p.Dead)
                    continue;
                float dist = p.Position.DistanceTo(epicenter);
                if (dist > BlastRadius)
                    continue;

                bool thickRoof = p.Position.GetRoof(map)?.isThickRoof == true;
                float coverFactor = thickRoof ? 0.45f : (p.Position.Roofed(map) ? 0.78f : 1.0f);
                float extShield = FluxLogisticsUtility.GetExternalFluxProtection(p);
                float pass = coverFactor * (1f - extShield * 0.65f);

                if (!Hediff_GluttoniumExposure.SupportsGluttoniumWeightGain(p))
                {
                    // Androids absorb heavy hidden carrier radiation without gaining weight
                    FluxLogisticsUtility.ApplyFluxDose(p, 1.4f * coverFactor, 0f, isVoidFlux: false);
                    continue;
                }

                float kilosGain;
                float expDose;
                float gasDose;
                if (dist <= 14f)
                {
                    kilosGain = Rand.Range(340f, 440f) * pass;
                    expDose = 1.20f * pass;
                    gasDose = 0.92f * pass;
                }
                else if (dist <= 28f)
                {
                    kilosGain = Rand.Range(220f, 320f) * pass;
                    expDose = 0.85f * pass;
                    gasDose = 0.68f * pass;
                }
                else
                {
                    kilosGain = Rand.Range(120f, 200f) * pass;
                    expDose = 0.50f * pass;
                    gasDose = 0.40f * pass;
                }

                if (kilosGain > 1f)
                {
                    HediffUtility.AddHediffSeverity(
                        RimRound.Defs.HediffDefOf.RimRound_Weight,
                        p,
                        HediffUtility.KilosToSeverityWithoutBaseWeight(kilosGain),
                        triggerMessages: false,
                        useWeightMultipliers: true);

                    if (p.TryGetComp<PawnBodyType_ThingComp>() is PawnBodyType_ThingComp pbt)
                    {
                        if (BodyTypeUtility.UpdatePawnSprite(p, pbt.PersonallyExempt, pbt.CategoricallyExempt, false, true))
                            p.Drawer?.renderer?.SetAllGraphicsDirty();
                    }
                }

                FluxLogisticsUtility.ApplyFluxDose(p, expDose, gasPressureDose: gasDose, isVoidFlux: false);
                p.stances?.stunner?.StunFor(Rand.RangeInclusive(120, 240), null, addBattleLog: false, showMote: true);
                FleckMaker.ThrowDustPuffThick(p.DrawPos, map, 1.8f, blastPink);
                affected++;
            }

            // Notify Rimatomics Radiation Detectors across the map!
            FluxLogisticsUtility.NotifyFluxFieldEmitted(map, epicenter, 80f, 95f);

            // Trigger SEVERE Gluttonium Fallout (5.0x for 3.5-5.5 days!)
            int falloutTicks = Mathf.RoundToInt(Rand.Range(3.5f, 5.5f) * GenDate.TicksPerDay);
            GameCondition_GluttoniumFallout.TriggerOrSustain(
                map,
                durationTicks: falloutTicks,
                intensity: 5.0f,
                fromCoolingTower: false,
                permanent: false);

            // Brief Gluttonium Rain washdown!
            WeatherDef rainDef = DefDatabase<WeatherDef>.GetNamedSilentFail("RR_GluttoniumRain");
            if (rainDef != null)
                map.weatherManager?.TransitionTo(rainDef);

            Find.LetterStack.ReceiveLetter(
                "Caloric Saturation Strike",
                $"A Gluttonium Saturation Warhead detonated over the area, blanketing a 42-cell radius in hyper-dense caloric isotopes!\n\n{affected} organic subjects suffered severe immediate weight gain (+120 to +440 kg) while structures and loot survived intact. Severe Gluttonium Fallout will linger for several days.",
                LetterDefOf.ThreatBig,
                new TargetInfo(epicenter, map));
        }
    }

    // -------------------------------------------------------------------------
    // Craftable Warhead Item (can ALSO be armed on the ground like FissionWarhead!)
    // -------------------------------------------------------------------------
    public class Item_GluttoniumWarhead : ThingWithComps
    {
        public int fuseTicks = -1;

        public override bool CanStackWith(Thing other)
        {
            if (fuseTicks >= 0 || (other is Item_GluttoniumWarhead ow && ow.fuseTicks >= 0))
                return false;
            return base.CanStackWith(other);
        }

        protected override void Tick()
        {
            base.Tick();
            if (fuseTicks < 0 || !Spawned || Map == null)
                return;

            fuseTicks--;
            if (fuseTicks % 60 == 0 && fuseTicks > 0)
            {
                MoteMaker.ThrowText(DrawPos, Map, $"Caloric Detonation: {fuseTicks / 60}s", new Color(1f, 0.36f, 0.80f), 1.5f);
                SoundDefOf.Tick_High.PlayOneShot(SoundInfo.InMap(new TargetInfo(Position, Map)));
            }

            if (fuseTicks <= 0)
            {
                Map m = Map;
                IntVec3 pos = Position;
                Destroy(DestroyMode.Vanish);
                CaloricSiloTracker.DetonateOnMap(m, pos, Faction.OfPlayer);
            }
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
                yield return g;

            if (fuseTicks < 0)
            {
                yield return new Command_Action
                {
                    defaultLabel = "Arm Warhead (10s)",
                    defaultDesc = "Arm one Gluttonium Saturation Warhead for stationary detonation in 10 seconds (severe +120..+440 kg bloat across 42 cells + severe Gluttonium Fallout, spares buildings & loot!).",
                    icon = ContentFinder<Texture2D>.Get("Things/Item/Resource/RR_GluttoniumWarhead", false) ?? BaseContent.BadTex,
                    action = () =>
                    {
                        // Guard against legacy stacked warheads from earlier saves: split off 1 before arming!
                        if (stackCount > 1 && Map != null)
                        {
                            if (SplitOff(1) is Item_GluttoniumWarhead single)
                            {
                                single.fuseTicks = 600;
                                GenPlace.TryPlaceThing(single, Position, Map, ThingPlaceMode.Near);
                                Find.Selector?.Deselect(this);
                                Find.Selector?.Select(single, playSound: false);
                            }
                        }
                        else
                        {
                            fuseTicks = 600;
                        }
                        SoundDefOf.Tick_High.PlayOneShotOnCamera(null);
                    }
                };
            }
            else
            {
                yield return new Command_Action
                {
                    defaultLabel = "Disarm Warhead",
                    defaultDesc = "Abort the caloric detonation countdown.",
                    icon = ContentFinder<Texture2D>.Get("UI/Designators/Cancel", true),
                    action = () =>
                    {
                        fuseTicks = -1;
                        SoundDefOf.Tick_Low.PlayOneShotOnCamera(null);
                    }
                };
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref fuseTicks, "rrCaloricWarheadFuse", -1);
        }
    }

    // -------------------------------------------------------------------------
    // On-Map Detonation Trigger Thing (spawned by RR_CaloricWarheadIncoming skyfaller)
    // -------------------------------------------------------------------------
    public class Thing_CaloricSaturationStrike : Thing
    {
        public Faction launcherFaction;
        private bool detonated;

        protected override void Tick()
        {
            base.Tick();
            if (detonated || !Spawned || Map == null)
                return;
            detonated = true;
            Map m = Map;
            IntVec3 pos = Position;
            Faction fac = launcherFaction;
            Destroy(DestroyMode.Vanish);
            CaloricSiloTracker.DetonateOnMap(m, pos, fac);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref launcherFaction, "rrLauncherFaction");
            Scribe_Values.Look(ref detonated, "rrDetonated", false);
        }
    }

    // -------------------------------------------------------------------------
    // Traveling World-Map Caloric ICBM & Persistent Gluttonium Fallout Zone
    // -------------------------------------------------------------------------
    public class WorldObject_CaloricICBM : WorldObject
    {
        private const float TravelSpeed = 0.00022f;

        public int destinationTile = -1;
        public IntVec3 targetLocalCell = IntVec3.Invalid;
        public Faction launcherFaction;
        private float traveledPct;

        private Vector3 StartVec => Find.WorldGrid.GetTileCenter(Tile);
        private Vector3 EndVec => destinationTile >= 0 ? Find.WorldGrid.GetTileCenter(destinationTile) : StartVec;

        public override Vector3 DrawPos => Vector3.Slerp(StartVec, EndVec, traveledPct);

        protected override void Tick()
        {
            base.Tick();
            if (destinationTile < 0)
            {
                Destroy();
                return;
            }

            float dist = Mathf.Max(0.01f, Vector3.Distance(StartVec, EndVec));
            traveledPct += TravelSpeed / dist;
            if (traveledPct >= 1f)
            {
                Arrive();
            }
        }

        private void Arrive()
        {
            int tile = destinationTile;
            IntVec3 cell = targetLocalCell;
            Faction fac = launcherFaction;
            Destroy();

            MapParent mp = Find.WorldObjects.MapParentAt(tile);
            if (mp?.Faction != null && mp.Faction != Faction.OfPlayer && !mp.Faction.IsPlayer)
            {
                mp.Faction.TryAffectGoodwillWith(Faction.OfPlayer, -40, canSendMessage: true, canSendHostilityLetter: true, HistoryEventDefOf.AttackedSettlement);
            }

            if (mp != null && mp.HasMap && mp.Map != null)
            {
                CaloricSiloTracker.SpawnIncomingCaloricWarhead(mp.Map, cell.IsValid ? cell : mp.Map.Center, fac);
                return;
            }

            // Unloaded world tile / enemy settlement: stamp persistent Gluttonium Fallout zone!
            // Spares all loot & buildings — when player raids this tile, defenders spawn severely pre-bloated!
            WorldObjectDef zoneDef = DefDatabase<WorldObjectDef>.GetNamedSilentFail("RR_CaloricFalloutZone");
            if (zoneDef != null)
            {
                WorldObject_CaloricFalloutZone existing = Find.WorldObjects.WorldObjectAt<WorldObject_CaloricFalloutZone>(tile);
                if (existing != null)
                {
                    existing.ticksRemaining = Mathf.Max(existing.ticksRemaining, 12 * GenDate.TicksPerDay);
                }
                else
                {
                    WorldObject_CaloricFalloutZone zone = WorldObjectMaker.MakeWorldObject(zoneDef) as WorldObject_CaloricFalloutZone;
                    if (zone != null)
                    {
                        zone.Tile = tile;
                        zone.ticksRemaining = 12 * GenDate.TicksPerDay;
                        Find.WorldObjects.Add(zone);
                    }
                }
            }

            string targetLabel = mp != null ? mp.LabelCap : $"tile {tile}";

            Find.LetterStack.ReceiveLetter(
                "Caloric ICBM Impact",
                $"Your Caloric Saturation ICBM detonated over {targetLabel}!\n\nUnlike a nuclear strike, all buildings and valuables remain intact — but the entire tile is blanketed in Severe Gluttonium Fallout for 12 days. If you raid or drop-pod into {targetLabel} while the plume lasts, every organic defender will be severely pre-bloated (+240 to +420 kg) and barely able to waddle!",
                LetterDefOf.PositiveEvent,
                new GlobalTargetInfo(tile));
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref destinationTile, "rrDestTile", -1);
            Scribe_Values.Look(ref targetLocalCell, "rrLocalCell", IntVec3.Invalid);
            Scribe_Values.Look(ref traveledPct, "rrTraveledPct", 0f);
            Scribe_References.Look(ref launcherFaction, "rrLauncherFaction");
        }
    }

    public class WorldObject_CaloricFalloutZone : WorldObject
    {
        public int ticksRemaining = 12 * GenDate.TicksPerDay;

        protected override void Tick()
        {
            base.Tick();
            ticksRemaining--;
            if (ticksRemaining <= 0)
                Destroy();
        }

        public override string GetInspectString()
        {
            float days = Mathf.Max(0f, ticksRemaining / (float)GenDate.TicksPerDay);
            return $"Severe Gluttonium Fallout active ({days:F1} days remaining).\nOrganic defenders on this tile will spawn severely bloated (+240..+420 kg) if raided!";
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref ticksRemaining, "rrFalloutTicksRem", 12 * GenDate.TicksPerDay);
        }
    }

    // Pre-bloat enemy organic defenders & trigger Severe Gluttonium Fallout whenever a tile under RR_CaloricFalloutZone generates a map!
    [HarmonyPatch(typeof(MapGenerator), nameof(MapGenerator.GenerateMap))]
    public static class Patch_MapGenerator_CaloricFalloutPreBloat
    {
        public static void Postfix(Map __result)
        {
            if (__result == null || Find.WorldObjects == null)
                return;

            WorldObject_CaloricFalloutZone zone = Find.WorldObjects.WorldObjectAt<WorldObject_CaloricFalloutZone>(__result.Tile);
            if (zone == null)
                return;

            GameCondition_GluttoniumFallout.TriggerOrSustain(
                __result,
                durationTicks: Mathf.Clamp(zone.ticksRemaining, GenDate.TicksPerDay, 6 * GenDate.TicksPerDay),
                intensity: 5.0f,
                fromCoolingTower: false,
                permanent: false);

            int bloatedDefenders = 0;
            IReadOnlyList<Pawn> pawns = __result.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p == null || p.Dead || p.Faction == Faction.OfPlayer || !p.RaceProps.Humanlike)
                    continue;
                if (!Hediff_GluttoniumExposure.SupportsGluttoniumWeightGain(p))
                    continue;

                float kilos = Rand.Range(240f, 420f);
                HediffUtility.AddHediffSeverity(
                    RimRound.Defs.HediffDefOf.RimRound_Weight,
                    p,
                    HediffUtility.KilosToSeverityWithoutBaseWeight(kilos),
                    triggerMessages: false,
                    useWeightMultipliers: true);
                FluxLogisticsUtility.ApplyFluxDose(p, 0.90f, gasPressureDose: 0.65f, isVoidFlux: false);

                if (p.TryGetComp<PawnBodyType_ThingComp>() is PawnBodyType_ThingComp pbt)
                {
                    if (BodyTypeUtility.UpdatePawnSprite(p, pbt.PersonallyExempt, pbt.CategoricallyExempt, false, true))
                        p.Drawer?.renderer?.SetAllGraphicsDirty();
                }
                bloatedDefenders++;
            }

            if (bloatedDefenders > 0)
            {
                Messages.Message(
                    $"Gluttonium ICBM fallout has severely pre-bloated {bloatedDefenders} local defenders into helpless immobile targets!",
                    MessageTypeDefOf.PositiveEvent);
            }
        }
    }

    // -------------------------------------------------------------------------
    // Native Liberator MissileSilo Gizmo, Inspect & Save-Persistence Hooks
    // -------------------------------------------------------------------------
    [HarmonyPatch(typeof(MissileSilo), nameof(MissileSilo.GetGizmos))]
    public static class Patch_MissileSilo_CaloricGizmos
    {
        public static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> values, MissileSilo __instance)
        {
            foreach (Gizmo g in values)
                yield return g;

            if (__instance == null || !__instance.Spawned)
                yield break;

            int armed = CaloricSiloTracker.GetCaloricCount(__instance);
            bool unlocked = CaloricSiloTracker.IsCaloricICBMUnlocked();
            if (!unlocked && armed <= 0)
                yield break;

            Texture2D icon = ContentFinder<Texture2D>.Get("Things/Item/Resource/RR_GluttoniumWarhead", false) ?? BaseContent.BadTex;

            if (unlocked && armed < CaloricSiloTracker.MaxCaloricMissiles)
            {
                yield return new Command_Action
                {
                    defaultLabel = $"Arm Caloric ICBM ({armed}/{CaloricSiloTracker.MaxCaloricMissiles})",
                    defaultDesc = $"Load 1 Gluttonium Saturation Warhead + {CaloricSiloTracker.ChemfuelPerCaloricMissile} Chemfuel from colony storage into this Liberator's Caloric ICBM magazine (far cheaper than a nuclear ICBM!).",
                    icon = icon,
                    action = () =>
                    {
                        if (!CaloricSiloTracker.TryConsumeLoadMaterialsNear(__instance, out string reason))
                            Messages.Message(reason, new LookTargets(__instance), MessageTypeDefOf.RejectInput, historical: false);
                    }
                };
            }

            if (armed > 0)
            {
                bool ready = CaloricSiloTracker.IsSiloMannedAndPowered(__instance, out string failReason);

                Command_Action localLaunch = new Command_Action
                {
                    defaultLabel = $"Launch Caloric ICBM (Local: {armed})",
                    defaultDesc = "Fire a Caloric Saturation ICBM at a location on this map! Severe +120..+440 kg bloat across 42 cells + Severe Gluttonium Fallout, sparing buildings & loot.",
                    icon = icon,
                    action = () =>
                    {
                        Find.Targeter.BeginTargeting(
                            new TargetingParameters { canTargetLocations = true, canTargetPawns = true },
                            t =>
                            {
                                if (t.Cell.IsValid && t.Cell.InBounds(__instance.Map))
                                    CaloricSiloTracker.LaunchAtLocalCell(__instance, t.Cell);
                            });
                    }
                };
                if (!ready) localLaunch.Disable(failReason);
                yield return localLaunch;

                Command_Action worldLaunch = new Command_Action
                {
                    defaultLabel = $"Launch Caloric ICBM (World: {armed})",
                    defaultDesc = "Launch a Caloric Saturation ICBM at any world tile or enemy settlement! Blankets enemy bases in 12-day Severe Gluttonium Fallout — sparing loot while pre-bloating all organic defenders (+240..+420 kg) when you raid!",
                    icon = icon,
                    action = () =>
                    {
                        CameraJumper.TryJump(CameraJumper.GetWorldTarget(__instance));
                        Find.WorldSelector.ClearSelection();
                        Find.WorldTargeter.BeginTargeting(
                            (GlobalTargetInfo target) =>
                            {
                                if (!target.IsValid)
                                    return false;
                                int destTile = target.Tile;
                                MapParent mp = Find.WorldObjects.MapParentAt(destTile);
                                if (mp != null && mp.HasMap && mp.Map != null)
                                {
                                    CameraJumper.TryJump(mp.Map.Center, mp.Map);
                                    Find.Targeter.BeginTargeting(
                                        new TargetingParameters { canTargetLocations = true, canTargetPawns = true },
                                        t =>
                                        {
                                            if (t.Cell.IsValid)
                                                CaloricSiloTracker.LaunchAtWorldTile(__instance, destTile, t.Cell);
                                        });
                                }
                                else
                                {
                                    CaloricSiloTracker.LaunchAtWorldTile(__instance, destTile, IntVec3.Invalid);
                                }
                                return true;
                            },
                            canTargetTiles: true,
                            mouseAttachment: icon,
                            closeWorldTabWhenFinished: true);
                    }
                };
                if (!ready) worldLaunch.Disable(failReason);
                yield return worldLaunch;
            }
        }
    }

    [HarmonyPatch(typeof(MissileSilo), nameof(MissileSilo.GetInspectString))]
    public static class Patch_MissileSilo_CaloricInspect
    {
        public static void Postfix(MissileSilo __instance, ref string __result)
        {
            if (__instance == null || !__instance.Spawned)
                return;
            int armed = CaloricSiloTracker.GetCaloricCount(__instance);
            if (armed > 0 || CaloricSiloTracker.IsCaloricICBMUnlocked())
            {
                __result = (__result ?? "") + $"\nCaloric Saturation ICBMs: {armed}/{CaloricSiloTracker.MaxCaloricMissiles}";
            }
        }
    }

    [HarmonyPatch(typeof(MissileSilo), nameof(MissileSilo.ExposeData))]
    public static class Patch_MissileSilo_CaloricExposeData
    {
        public static void Postfix(MissileSilo __instance)
        {
            if (__instance == null)
                return;
            int count = CaloricSiloTracker.GetCaloricCount(__instance);
            Scribe_Values.Look(ref count, "RR_caloricSiloMagazine", 0);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
                CaloricSiloTracker.SetCaloricCount(__instance, count);
        }
    }
}
