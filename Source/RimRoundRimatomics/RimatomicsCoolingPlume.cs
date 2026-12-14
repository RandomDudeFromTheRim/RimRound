using HarmonyLib;
using Rimatomics;
using RimRound.Incidents;
using RimWorld;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace RimRoundRimatomics
{
    /// <summary>
    /// B2: Rimatomics Cooling Tower Open-Loop Gluttonium Plume.
    /// Adds a save-persistent "Open-Loop Flux Venting" toggle to any Rimatomics Cooling Tower
    /// plumbed into a Gluttonium Flux Reactor cooling loop:
    ///  - Grants +35% cooling capacity while venting open-loop.
    ///  - Emits luminous pink-magenta billowing plumes from the tower stack.
    ///  - Sustains ambient map-wide Gluttonium Fallout (RR_GluttoniumFallout, RimRound's
    ///    industrial Toxic-Fallout alternative) for as long as open-loop venting remains ON,
    ///    fattening exposed outdoor pawns while sparing indoor, Android, and RadSuit/MOPP pawns!
    /// </summary>
    public static class CoolingPlumeTracker
    {
        internal sealed class PlumeState
        {
            public bool openLoopVenting;
        }

        private static readonly ConditionalWeakTable<CoolingTower, PlumeState> States =
            new ConditionalWeakTable<CoolingTower, PlumeState>();

        private static readonly FieldInfo FiCoolingNetTurbines = AccessTools.Field(typeof(CoolingNet), "Turbines");
        private static readonly FieldInfo FiSteamNetCores = AccessTools.Field(typeof(SteamNet), "Cores");

        public static bool IsVentingEnabled(CoolingTower tower)
        {
            return tower != null && States.TryGetValue(tower, out PlumeState st) && st.openLoopVenting;
        }

        public static void SetVentingEnabled(CoolingTower tower, bool enabled)
        {
            if (tower == null) return;
            States.GetOrCreateValue(tower).openLoopVenting = enabled;
        }

        /// <summary>
        /// Walks CoolingTower -> CoolingNet.Turbines -> Turbine's SteamNet.Cores to see if this tower
        /// serves any RimRound Core_GluttoniumBase, returning peak live flux across connected Gluttonium cores.
        /// </summary>
        public static bool IsConnectedToGluttoniumCore(CoolingTower tower, out float liveFluxSum)
        {
            liveFluxSum = 0f;
            if (tower == null || !tower.Spawned || tower.Map == null)
                return false;

            bool linkedToGlut = false;
            CoolingNet cnet = tower.CoolingNet;
            if (cnet != null && FiCoolingNetTurbines != null)
            {
                IEnumerable turbines = FiCoolingNetTurbines.GetValue(cnet) as IEnumerable;
                if (turbines != null)
                {
                    foreach (object tobj in turbines)
                    {
                        if (!(tobj is ThingWithComps turbineTwc))
                            continue;
                        // Inspect each CompPipe on the turbine for a SteamNet holding a Core_GluttoniumBase
                        List<ThingComp> comps = turbineTwc.AllComps;
                        if (comps == null) continue;
                        for (int i = 0; i < comps.Count; i++)
                        {
                            if (comps[i] is CompPipe cp && cp.net is SteamNet snet && FiSteamNetCores != null)
                            {
                                IEnumerable cores = FiSteamNetCores.GetValue(snet) as IEnumerable;
                                if (cores == null) continue;
                                foreach (object cobj in cores)
                                {
                                    if (cobj is Core_GluttoniumBase gcore && !gcore.Destroyed)
                                    {
                                        linkedToGlut = true;
                                        if (!gcore.IsShutdown && gcore.FuelCount > 0 && gcore.FinalFlux > 0.02f)
                                            liveFluxSum += gcore.FinalFlux * (0.65f + 0.35f * gcore.ReactorTier);
                                    }
                                }
                            }
                        }
                    }
                }
            }

            return linkedToGlut;
        }

        public static bool IsActivelyVentingPlume(CoolingTower tower, out float liveFlux)
        {
            liveFlux = 0f;
            if (tower == null || !tower.Spawned || tower.Map == null || !IsVentingEnabled(tower))
                return false;
            CompPowerTrader pwr = tower.GetComp<CompPowerTrader>();
            if (pwr != null && !pwr.PowerOn)
                return false;
            if (!IsConnectedToGluttoniumCore(tower, out liveFlux))
                return false;
            return liveFlux > 0.02f && tower.CoolingNet != null && tower.CoolingNet.CoolingLoopRatio > 0.01f;
        }
    }

    [HarmonyPatch(typeof(CoolingTower), nameof(CoolingTower.coolingCapacity), MethodType.Getter)]
    public static class Patch_CoolingTower_CapacityBoost
    {
        public static void Postfix(CoolingTower __instance, ref float __result)
        {
            if (__result > 0f && CoolingPlumeTracker.IsActivelyVentingPlume(__instance, out _))
                __result *= 1.35f;
        }
    }

    [HarmonyPatch(typeof(CoolingTower), "Tick")]
    public static class Patch_CoolingTower_TickPlume
    {
        private static readonly Color PinkPlume = new Color(1.0f, 0.36f, 0.80f, 0.62f);

        public static void Postfix(CoolingTower __instance)
        {
            if (__instance == null || !__instance.Spawned || __instance.Map == null)
                return;

            if (!CoolingPlumeTracker.IsVentingEnabled(__instance))
                return;

            if (__instance.IsHashIntervalTick(30))
            {
                if (CoolingPlumeTracker.IsActivelyVentingPlume(__instance, out _))
                {
                    Vector3 stackPos = __instance.TrueCenter() + new Vector3(Rand.Range(-0.8f, 0.8f), 0f, 1.85f);
                    FleckMaker.ThrowDustPuffThick(stackPos, __instance.Map, Rand.Range(2.2f, 3.6f), PinkPlume);
                }
            }

            if (__instance.IsHashIntervalTick(250))
            {
                if (CoolingPlumeTracker.IsActivelyVentingPlume(__instance, out float liveFlux))
                {
                    float intensity = Mathf.Clamp(0.95f + liveFlux * 0.45f, 0.95f, 2.2f);
                    // Sustain RR_GluttoniumFallout for 3800 ticks (~1.5 hours) each pulse so it stays on
                    // continuously while open-loop venting runs and disperses cleanly when shut off!
                    GameCondition_GluttoniumFallout.TriggerOrSustain(
                        __instance.Map,
                        durationTicks: 3800,
                        intensity: intensity,
                        fromCoolingTower: true,
                        permanent: false);
                }
            }
        }
    }

    // CoolingTower no longer declares GetGizmos - it inherits Building's. Patching by
    // typeof(CoolingTower) therefore resolved to nothing and aborted the whole bootstrap, so the
    // patch goes on the declaring type and filters by instance instead.
    [HarmonyPatch(typeof(Building), nameof(Building.GetGizmos))]
    public static class Patch_CoolingTower_Gizmos
    {
        public static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> values, Building __instance)
        {
            foreach (Gizmo g in values)
                yield return g;

            CoolingTower tower = __instance as CoolingTower;
            if (tower == null || !tower.Spawned)
                yield break;

            bool enabled = CoolingPlumeTracker.IsVentingEnabled(tower);
            bool linked = CoolingPlumeTracker.IsConnectedToGluttoniumCore(tower, out _);
            if (!enabled && !linked)
                yield break;

            yield return new Command_Toggle
            {
                defaultLabel = "Open-Loop Gluttonium Plume",
                defaultDesc = "Vent unscrubbed Gluttonium coolant steam directly into the atmosphere for +35% free cooling capacity.\n\nSustains map-wide Gluttonium Fallout (ambient outdoor weight gain) for as long as open-loop venting remains active. Indoor pawns, Androids, and Radiation/MOPP-suited colonists stay protected.",
                icon = ContentFinder<Texture2D>.Get("Things/Item/Resource/Gluttonium/Gluttonium_a", false) ?? BaseContent.BadTex,
                isActive = () => CoolingPlumeTracker.IsVentingEnabled(tower),
                toggleAction = () =>
                {
                    bool next = !CoolingPlumeTracker.IsVentingEnabled(tower);
                    CoolingPlumeTracker.SetVentingEnabled(tower, next);
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
                }
            };
        }
    }

    [HarmonyPatch(typeof(CoolingTower), nameof(CoolingTower.GetInspectString))]
    public static class Patch_CoolingTower_Inspect
    {
        public static void Postfix(CoolingTower __instance, ref string __result)
        {
            if (__instance == null || !__instance.Spawned)
                return;

            bool enabled = CoolingPlumeTracker.IsVentingEnabled(__instance);
            if (!enabled && !CoolingPlumeTracker.IsConnectedToGluttoniumCore(__instance, out _))
                return;

            if (CoolingPlumeTracker.IsActivelyVentingPlume(__instance, out float flux))
            {
                __result = (__result ?? "") + $"\nOpen-Loop Gluttonium Plume: ACTIVE (+35% cooling, sustaining Gluttonium Fallout, flux {flux:F2})";
            }
            else if (enabled)
            {
                __result = (__result ?? "") + "\nOpen-Loop Gluttonium Plume: ARMED (awaiting active Gluttonium reactor steam load)";
            }
            else
            {
                __result = (__result ?? "") + "\nOpen-Loop Gluttonium Plume: OFF (closed scrubbing loop)";
            }
        }
    }

    // Same story: CoolingTower inherits ExposeData from Building.
    [HarmonyPatch(typeof(Building), nameof(Building.ExposeData))]
    public static class Patch_CoolingTower_ExposeData
    {
        public static void Postfix(Building __instance)
        {
            if (!(__instance is CoolingTower tower))
                return;
            bool val = CoolingPlumeTracker.IsVentingEnabled(tower);
            Scribe_Values.Look(ref val, "RR_openLoopGluttoniumPlume", false);
            if (Scribe.mode == LoadSaveMode.LoadingVars && val)
                CoolingPlumeTracker.SetVentingEnabled(tower, true);
        }
    }
}
