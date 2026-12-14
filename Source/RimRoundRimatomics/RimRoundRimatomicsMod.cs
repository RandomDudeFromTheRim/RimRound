using HarmonyLib;
using Rimatomics;
using RimRound.ComplexLogistics;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using Verse;

namespace RimRoundRimatomics
{
    [StaticConstructorOnStartup]
    public static class RimRoundRimatomicsBootstrap
    {
        static RimRoundRimatomicsBootstrap()
        {
            var harmony = new Harmony("RimRound.RimatomicsCompat");

            // Apply patch classes one at a time. PatchAll aborts on the first failure and leaves
            // every later class unpatched; that is how a single moved Rimatomics method took the
            // whole compat assembly down (CoolingTower.GetGizmos is inherited from Building in
            // current Rimatomics, not declared). Isolating each class keeps the rest working and
            // makes the log say which one failed.
            foreach (Type patchType in AccessTools.GetTypesFromAssembly(typeof(RimRoundRimatomicsBootstrap).Assembly))
            {
                if (!patchType.IsDefined(typeof(HarmonyPatch), inherit: false))
                    continue;

                try
                {
                    harmony.CreateClassProcessor(patchType).Patch();
                }
                catch (Exception e)
                {
                    Log.Error($"[RimRoundRimatomics] Failed to apply {patchType.FullName}: {e}");
                }
            }

            RimatomicsSafetyParity.Register();
            Log.Message("[RimRoundRimatomics] Loaded Rimatomics compat assembly (Tier 1-3 Gluttonium Cores, Safety Parity, Cooling Plumes, Caloric Turret Mods, ADS, ICBM & Chain-Burst Sabot).");
        }
    }

    // -------------------------------------------------------------------------
    // Register RR_GluttoniumFuelRod & RR_VoidGluttoniumFuelRod with Rimatomics
    // fuel finders so Reactor Console, Haulers, Storage Pools & Plutonium Processor
    // treat them as first-class Rimatomics nuclear fuel!
    // -------------------------------------------------------------------------
    [HarmonyPatch(typeof(DubDef), nameof(DubDef.NuclearFuel))]
    public static class Patch_DubDef_NuclearFuel
    {
        public static IEnumerable<Thing> Postfix(IEnumerable<Thing> values, Map map)
        {
            foreach (Thing t in values)
                yield return t;

            if (map == null)
                yield break;

            ThingDef stdDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_GluttoniumFuelRod");
            if (stdDef != null)
            {
                List<Thing> std = map.listerThings.ThingsOfDef(stdDef);
                for (int i = 0; i < std.Count; i++)
                    yield return std[i];
            }

            ThingDef voidDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_VoidGluttoniumFuelRod");
            if (voidDef != null)
            {
                List<Thing> vd = map.listerThings.ThingsOfDef(voidDef);
                for (int i = 0; i < vd.Count; i++)
                    yield return vd[i];
            }
        }
    }

    [HarmonyPatch(typeof(DubDef), nameof(DubDef.RadioactiveThings))]
    public static class Patch_DubDef_RadioactiveThings
    {
        public static IEnumerable<Thing> Postfix(IEnumerable<Thing> values, Map map)
        {
            foreach (Thing t in values)
                yield return t;

            if (map == null)
                yield break;

            ThingDef voidDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_VoidGluttoniumFuelRod");
            if (voidDef != null)
            {
                List<Thing> vd = map.listerThings.ThingsOfDef(voidDef);
                for (int i = 0; i < vd.Count; i++)
                    yield return vd[i];
            }
        }
    }

    // -------------------------------------------------------------------------
    // Plutonium Processor Reprocessing Hook (Spec §5.2):
    // Spent RR_GluttoniumFuelRods & RR_VoidGluttoniumFuelRods yield Void Gluttonium
    // and ultra-dense slurry concentrate when reprocessed!
    // -------------------------------------------------------------------------
    internal class GluttoniumProcBatch
    {
        public int stdRods;
        public int voidRods;
    }

    [HarmonyPatch(typeof(Building_PlutoniumProc), nameof(Building_PlutoniumProc.AddFuel))]
    public static class Patch_PlutoniumProc_AddFuel
    {
        internal static readonly ConditionalWeakTable<Building_PlutoniumProc, GluttoniumProcBatch> Batches =
            new ConditionalWeakTable<Building_PlutoniumProc, GluttoniumProcBatch>();

        public static void Prefix(Building_PlutoniumProc __instance, Thing thing)
        {
            if (__instance == null || thing == null || __instance.Fermented)
                return;
            if (thing.def.defName == "RR_GluttoniumFuelRod")
                Batches.GetOrCreateValue(__instance).stdRods++;
            else if (thing.def.defName == "RR_VoidGluttoniumFuelRod")
                Batches.GetOrCreateValue(__instance).voidRods++;
        }
    }

    [HarmonyPatch(typeof(Building_PlutoniumProc), nameof(Building_PlutoniumProc.ExposeData))]
    public static class Patch_PlutoniumProc_ExposeData
    {
        public static void Postfix(Building_PlutoniumProc __instance)
        {
            if (__instance == null)
                return;

            if (Scribe.mode == LoadSaveMode.Saving)
            {
                int std = 0;
                int vd = 0;
                if (Patch_PlutoniumProc_AddFuel.Batches.TryGetValue(__instance, out GluttoniumProcBatch batch))
                {
                    std = batch.stdRods;
                    vd = batch.voidRods;
                }
                Scribe_Values.Look(ref std, "RR_glutStdRods", 0);
                Scribe_Values.Look(ref vd, "RR_glutVoidRods", 0);
            }
            else if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                int std = 0;
                int vd = 0;
                Scribe_Values.Look(ref std, "RR_glutStdRods", 0);
                Scribe_Values.Look(ref vd, "RR_glutVoidRods", 0);
                if (std > 0 || vd > 0)
                {
                    GluttoniumProcBatch batch = Patch_PlutoniumProc_AddFuel.Batches.GetOrCreateValue(__instance);
                    batch.stdRods = std > 0 ? std : 0;
                    batch.voidRods = vd > 0 ? vd : 0;
                }
                else
                {
                    Patch_PlutoniumProc_AddFuel.Batches.Remove(__instance);
                }
            }
            else if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (Patch_PlutoniumProc_AddFuel.Batches.TryGetValue(__instance, out GluttoniumProcBatch batch)
                    && (__instance.rodcount <= 0 || (batch.stdRods <= 0 && batch.voidRods <= 0)))
                {
                    Patch_PlutoniumProc_AddFuel.Batches.Remove(__instance);
                }
            }
        }
    }

    [HarmonyPatch(typeof(Building_PlutoniumProc), nameof(Building_PlutoniumProc.DeSpawn))]
    public static class Patch_PlutoniumProc_DeSpawn
    {
        public static void Postfix(Building_PlutoniumProc __instance, DestroyMode mode)
        {
            if (__instance == null || mode == DestroyMode.WillReplace)
                return;

            Patch_PlutoniumProc_AddFuel.Batches.Remove(__instance);
        }
    }

    [HarmonyPatch(typeof(Building_PlutoniumProc), nameof(Building_PlutoniumProc.TakeOutFuel))]
    public static class Patch_PlutoniumProc_TakeOutFuel
    {
        public static void Prefix(Building_PlutoniumProc __instance)
        {
            if (__instance == null || !__instance.Fermented || __instance.Map == null)
                return;
            if (!Patch_PlutoniumProc_AddFuel.Batches.TryGetValue(__instance, out GluttoniumProcBatch batch))
                return;
            if (batch.stdRods <= 0 && batch.voidRods <= 0)
                return;

            int voidGlutCount = batch.stdRods * 6 + batch.voidRods * 14;
            int concentrateCount = batch.stdRods * 5 + batch.voidRods * 8;
            batch.stdRods = 0;
            batch.voidRods = 0;
            Patch_PlutoniumProc_AddFuel.Batches.Remove(__instance);

            ThingDef vgDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_VoidGluttonium")
                ?? DefDatabase<ThingDef>.GetNamedSilentFail("RR_Gluttonium");
            SpawnMultiStack(vgDef, voidGlutCount, __instance.Position, __instance.Map);

            ThingDef slurryDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_WeirdMilk")
                ?? DefDatabase<ThingDef>.GetNamedSilentFail("RR_IrradiatedRation");
            SpawnMultiStack(slurryDef, concentrateCount, __instance.Position, __instance.Map);

            Messages.Message(
                $"Plutonium Processor extracted {voidGlutCount} Void Gluttonium and {concentrateCount} ultra-dense concentrate from spent Gluttonium fuel rods!",
                new LookTargets(__instance),
                MessageTypeDefOf.PositiveEvent);
        }

        /// <summary>
        /// Spawns totalCount items across as many full/partial stacks as def.stackLimit requires.
        /// </summary>
        internal static void SpawnMultiStack(ThingDef def, int totalCount, IntVec3 pos, Map map)
        {
            if (def == null || totalCount <= 0 || map == null)
                return;

            int maxStack = Mathf.Max(1, def.stackLimit);
            int remaining = totalCount;
            while (remaining > 0)
            {
                int stackCount = Mathf.Min(remaining, maxStack);
                Thing thing = ThingMaker.MakeThing(def);
                thing.stackCount = stackCount;
                GenPlace.TryPlaceThing(thing, pos, map, ThingPlaceMode.Near);
                remaining -= stackCount;
            }
        }
    }

    // -------------------------------------------------------------------------
    // Void-Gluttonium Fuel Rod (Spec §5.2 side effect #5: Swelling spent rods!)
    // Uncooled depleted Void rods left in reactor slots or outside Storage Pools
    // swell over time, jamming fuel slots or budding a wild Sweet Slime / Constrictor Brood!
    // -------------------------------------------------------------------------
    public class Item_VoidGluttoniumFuelRod : Item_NuclearFuel
    {
        public float swellProgress = 0f; // 0..1.0
        public bool slotJammed = false;

        public override void Tick()
        {
            base.Tick();
            if (!this.IsHashIntervalTick(250))
                return;

            // Only spent/near-spent Void rods swell when uncooled
            if (FuelLevel > 0.25f)
                return;

            // Safe inside a cooled Rimatomics Storage Pool!
            if (ParentHolder is Building_storagePool)
            {
                swellProgress = Mathf.Max(0f, swellProgress - 0.004f);
                return;
            }

            if (ParentHolder is reactorCore core)
            {
                // Swells if core is hot or uncooled while spent rod sits unremoved
                bool uncooled = core.postReturnTemp > 180f || core.ColdWaterNet == null || !core.IsShutdown;
                if (uncooled)
                {
                    swellProgress = Mathf.Clamp01(swellProgress + 0.008f);
                    if (swellProgress >= 0.65f && !slotJammed)
                    {
                        slotJammed = true;
                        markedForRemove = false;
                        if (SlotID >= 0 && SlotID < core.SlotDesignations.Count)
                            core.SlotDesignations[SlotID] = RodDesignate.None;
                        Messages.Message(
                            $"A depleted Void-Gluttonium Rod in {core.LabelCap} swelled and jammed slot #{SlotID + 1}! Cut it free via the core gizmo.",
                            new LookTargets(core),
                            MessageTypeDefOf.ThreatSmall);
                    }
                    if (swellProgress >= 1.0f && core.Map != null)
                    {
                        swellProgress = 0.2f;
                        cracked = true;
                        SpawnBuddedAnomalyCreature(core.Map, core.Position);
                    }
                }
            }
            else if (Spawned && Map != null)
            {
                // Lying loose on the floor outside a Storage Pool!
                swellProgress = Mathf.Clamp01(swellProgress + 0.012f);
                if (Rand.Chance(0.25f))
                    FleckMaker.ThrowDustPuffThick(DrawPos, Map, 0.7f, new Color(0.75f, 0.25f, 0.88f, 0.50f));
                if (swellProgress >= 1.0f)
                {
                    Map map = Map;
                    IntVec3 pos = Position;
                    FluxLogisticsUtility.TriggerFluxRupture(map, pos, 24f, isVoidFlux: true);
                    SpawnBuddedAnomalyCreature(map, pos);
                    Destroy(DestroyMode.Vanish);
                }
            }
        }

        private static void SpawnBuddedAnomalyCreature(Map map, IntVec3 pos)
        {
            if (map == null) return;
            PawnKindDef kind = (ModsConfig.AnomalyActive ? DefDatabase<PawnKindDef>.GetNamedSilentFail("RR_GorgeConstrictorBrood") : null)
                ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("RR_SweetSlime")
                ?? (ModsConfig.AnomalyActive ? DefDatabase<PawnKindDef>.GetNamedSilentFail("Fingerspike") : null);

            if (kind == null)
                return;

            IntVec3 spawnCell = CellFinder.StandableCellNear(pos, map, 3f);
            if (!spawnCell.IsValid) spawnCell = pos;

            Faction fac = ModsConfig.AnomalyActive ? Faction.OfEntities : null;
            Pawn spawned = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, fac, PawnGenerationContext.NonPlayer));
            if (spawned != null)
            {
                GenSpawn.Spawn(spawned, spawnCell, map, WipeMode.Vanish);
                Messages.Message(
                    $"An uncooled swollen Void-Gluttonium fuel rod split open and budded a wild {spawned.LabelShort}!",
                    new LookTargets(spawned),
                    MessageTypeDefOf.ThreatBig);
            }
        }

        public override string GetInspectString()
        {
            string s = base.GetInspectString();
            if (swellProgress > 0.05f)
                s += $"\nSpent rod swelling: {swellProgress:P0}{(slotJammed ? " [SLOT JAMMED]" : " (store in Storage Pool)")}";
            return s;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref swellProgress, "voidRodSwellProgress", 0f);
            Scribe_Values.Look(ref slotJammed, "voidRodSlotJammed", false);
        }
    }
}
