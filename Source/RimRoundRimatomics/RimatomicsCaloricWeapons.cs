using HarmonyLib;
using Rimatomics;
using RimRound.ComplexLogistics;
using RimRound.Comps;
using RimRound.Hediffs;
using RimRound.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using UnityEngine;
using Verse;
using Verse.Sound;
using HediffUtility = RimRound.Utilities.HediffUtility;

namespace RimRoundRimatomics
{
    // =========================================================================
    // B1: TEMPORARY MICROWAVE CAPTURE-BLOAT HEDIFF (75% TEMPORARY / 25% PERM)
    // =========================================================================

    public class Hediff_MicrowaveBloat : HediffWithComps
    {
        public float tempWeightSeverity;

        public void AddMicrowaveBloat(float tempKilos, float permKilos)
        {
            if (pawn == null || pawn.Dead)
                return;

            // Clamp temporary bloat to +380 kg max so raiders immobilize cleanly without runaway numbers
            float curTempKg = HediffUtility.SeverityToKilosWithoutBaseWeight(tempWeightSeverity);
            float roomTempKg = Mathf.Max(0f, 380f - curTempKg);
            float addTempKg = Mathf.Min(tempKilos, roomTempKg);

            if (addTempKg > 0.05f)
            {
                float tempSev = HediffUtility.KilosToSeverityWithoutBaseWeight(addTempKg);
                tempWeightSeverity += tempSev;
                HediffUtility.AddHediffSeverity(
                    RimRound.Defs.HediffDefOf.RimRound_Weight,
                    pawn,
                    tempSev,
                    triggerMessages: false,
                    useWeightMultipliers: false);
            }

            if (permKilos > 0.05f)
            {
                float permSev = HediffUtility.KilosToSeverityWithoutBaseWeight(permKilos);
                HediffUtility.AddHediffSeverity(
                    RimRound.Defs.HediffDefOf.RimRound_Weight,
                    pawn,
                    permSev,
                    triggerMessages: false,
                    useWeightMultipliers: true);
            }

            float newTempKg = HediffUtility.SeverityToKilosWithoutBaseWeight(tempWeightSeverity);
            Severity = Mathf.Clamp(newTempKg / 260f, 0.05f, 1.0f);
            RefreshSprite();
        }

        public override void Tick()
        {
            base.Tick();
            if (pawn == null || pawn.Dead || !pawn.IsHashIntervalTick(250))
                return;

            // Temporary capture-bloat steadily subsides over ~14-18 game hours (~6.2%/hr)
            if (tempWeightSeverity > 0.0001f)
            {
                float drain = Mathf.Max(tempWeightSeverity * 0.007f, HediffUtility.KilosToSeverityWithoutBaseWeight(0.95f));
                drain = Mathf.Min(drain, tempWeightSeverity);
                tempWeightSeverity -= drain;

                Hediff w = pawn.WeightHediff();
                if (w != null)
                {
                    HediffUtility.AddHediffSeverity(w, pawn, -drain, triggerMessages: false, useWeightMultipliers: false);
                    RefreshSprite();
                }

                float remKg = HediffUtility.SeverityToKilosWithoutBaseWeight(tempWeightSeverity);
                Severity = Mathf.Clamp01(remKg / 260f);
            }
            else
            {
                Severity = Mathf.Max(0f, Severity - 0.04f);
            }

            if (tempWeightSeverity <= 0.0001f && Severity <= 0.01f)
                pawn.health.RemoveHediff(this);
        }

        public override void PostRemoved()
        {
            base.PostRemoved();
            if (pawn != null && !pawn.Dead && tempWeightSeverity > 0.0001f)
            {
                Hediff w = pawn.WeightHediff();
                if (w != null)
                {
                    HediffUtility.AddHediffSeverity(w, pawn, -tempWeightSeverity, triggerMessages: false, useWeightMultipliers: false);
                    RefreshSprite();
                }
                tempWeightSeverity = 0f;
            }
        }

        private void RefreshSprite()
        {
            if (pawn?.TryGetComp<PawnBodyType_ThingComp>() is PawnBodyType_ThingComp pbt)
            {
                if (BodyTypeUtility.UpdatePawnSprite(pawn, pbt.PersonallyExempt, pbt.CategoricallyExempt, false, true))
                    pawn.Drawer?.renderer?.SetAllGraphicsDirty();
            }
        }

        public override string TipStringExtra
        {
            get
            {
                float kg = HediffUtility.SeverityToKilosWithoutBaseWeight(tempWeightSeverity);
                return $"Temporary microwave bloat: +{kg:F1} kg (gradually subsides over ~15 hours once out of the beam).";
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref tempWeightSeverity, "rrMicrowaveTempWeightSev", 0f);
        }
    }

    // =========================================================================
    // B1: RA-22G CALORIC DENIAL SYSTEM (RR_GluttoniumADS)
    //     Requires LARGE Piped Gluttonium Flux (45/pulse) + PPC + Manned SACS!
    // =========================================================================

    public class Building_GluttoniumADS : Building_ADS
    {
        public const float FluxCostPerPulse = 45.0f;

        /// <summary>When true (default), Caloric ADS skips colonists &amp; allies during manual casts to avoid friendly fire.</summary>
        public bool hostilesOnly = true;

        public PipeSystem.PipeNet FluxPipeNet =>
            FluxLogisticsUtility.GetPipeComp(this, FluxLogisticsUtility.FluxNetDefName)?.PipeNet;

        public bool HasEnoughFlux => FluxPipeNet != null && FluxPipeNet.Stored >= FluxCostPerPulse;

        public bool TryConsumeFluxPulse()
        {
            PipeSystem.PipeNet net = FluxPipeNet;
            if (net == null || net.Stored < FluxCostPerPulse)
                return false;
            net.DrawAmongStorage(FluxCostPerPulse, net.storages);
            return true;
        }

        public bool ShouldAffectPawn(Pawn p)
        {
            if (p == null || p.Dead || p.Downed || !p.RaceProps.Humanlike)
                return false;
            if (hostilesOnly && (Faction == null || !p.HostileTo(Faction)))
                return false;
            return true;
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
                yield return g;

            yield return new Command_Toggle
            {
                defaultLabel = hostilesOnly ? "Target: Hostiles Only" : "Target: All Organics",
                defaultDesc = "Toggle whether Caloric ADS pulses filter out friendly/neutral pawns (Hostiles Only) or indiscriminately bloat every organic humanlike in the target cone.",
                icon = ContentFinder<Texture2D>.Get("Things/Building/Complex/RR_CaloricADS_Icon", false) ?? BaseContent.BadTex,
                isActive = () => hostilesOnly,
                toggleAction = () =>
                {
                    hostilesOnly = !hostilesOnly;
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
                }
            };
        }

        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder(base.GetInspectString());
            if (sb.Length > 0) sb.AppendLine();
            sb.Append($"Safety Filter: {(hostilesOnly ? "Hostiles Only" : "Indiscriminate (hits allies!)")} | ");
            PipeSystem.PipeNet net = FluxPipeNet;
            if (net == null)
                sb.Append("Gluttonium Flux Pipe: DISCONNECTED (needs 45 Flux/pulse)");
            else if (net.Stored < FluxCostPerPulse)
                sb.Append($"Gluttonium Flux: INSUFFICIENT ({net.Stored:F0}/{FluxCostPerPulse:F0} Flux/pulse)");
            else
                sb.Append($"Gluttonium Flux: READY ({net.Stored:F0} stored | {FluxCostPerPulse:F0} Flux/pulse)");
            return sb.ToString().TrimEndNewlines();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref hostilesOnly, "rrCaloricAdsHostilesOnly", true);
        }
    }

    public class Verb_CaloricADSRay : Verb_ADSRay
    {
        private static readonly Color MagentaWave = new Color(1.0f, 0.34f, 0.80f, 0.72f);

        public override bool Available()
        {
            if (!base.Available())
                return false;
            if (GetWep is Building_GluttoniumADS gads && !gads.HasEnoughFlux)
                return false;
            return true;
        }

        public override bool TryCastShot()
        {
            if (!(GetWep is Building_GluttoniumADS gads) || gads.Map == null)
                return false;

            if (!gads.HasCharge(gads.PulseSize) || !gads.TryConsumeFluxPulse())
                return false;

            gads.DissipateCharge(gads.PulseSize);

            Map map = gads.Map;
            IntVec3 center = currentTarget.Cell;
            float aoe = gads.AOE;
            float aoeSq = aoe * aoe;

            SoundDef adsSfx = DefDatabase<SoundDef>.GetNamedSilentFail("ADS_Discharge");
            adsSfx?.PlayOneShot(SoundInfo.InMap(new TargetInfo(gads.Position, map)));

            FleckMaker.ThrowDustPuffThick(center.ToVector3Shifted(), map, 2.8f, MagentaWave);
            for (int k = 0; k < 5; k++)
            {
                Vector3 rnd = center.ToVector3Shifted() + new Vector3(Rand.Range(-aoe * 0.45f, aoe * 0.45f), 0f, Rand.Range(-aoe * 0.45f, aoe * 0.45f));
                if (rnd.InBounds(map))
                    FleckMaker.ThrowDustPuffThick(rnd, map, 1.5f, MagentaWave);
            }

            HediffDef bloatDef = DefDatabase<HediffDef>.GetNamedSilentFail("RR_MicrowaveBloat");
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            int hits = 0;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (!gads.ShouldAffectPawn(p))
                    continue;
                if (p.Position.DistanceToSquared(center) > aoeSq)
                    continue;
                if (!Hediff_GluttoniumExposure.SupportsGluttoniumWeightGain(p))
                    continue; // Androids & mechs completely immune!
                if (HasActivePersonalShield(p))
                    continue;

                float extShield = FluxLogisticsUtility.GetExternalFluxProtection(p);
                float pass = 1f - extShield * 0.70f;

                if (bloatDef != null && p.health?.hediffSet != null)
                {
                    Hediff_MicrowaveBloat h = p.health.hediffSet.GetFirstHediffOfDef(bloatDef) as Hediff_MicrowaveBloat;
                    if (h == null)
                    {
                        h = HediffMaker.MakeHediff(bloatDef, p) as Hediff_MicrowaveBloat;
                        if (h != null)
                        {
                            h.Severity = 0.05f;
                            p.health.AddHediff(h);
                        }
                    }
                    // Balanced capture pulse: +18 kg temp (80%) + 4.5 kg perm (20%) across 10 shots = up to +225 kg full burst
                    h?.AddMicrowaveBloat(18f * pass, 4.5f * pass);
                }

                FluxLogisticsUtility.ApplyFluxDose(p, 0.12f * pass, gasPressureDose: 0.12f * pass, isVoidFlux: false);
                FleckMaker.ThrowDustPuffThick(p.DrawPos, map, 1.0f, MagentaWave);
                hits++;
            }

            if (hits > 0)
                DubUtils.GetResearch()?.GatherData("RR_CaloricADS", 8f * hits);

            return true;
        }

        private static bool HasActivePersonalShield(Pawn p)
        {
            if (p?.apparel?.WornApparel == null)
                return false;
            List<Apparel> worn = p.apparel.WornApparel;
            for (int i = 0; i < worn.Count; i++)
            {
                CompShield sh = worn[i].TryGetComp<CompShield>();
                if (sh != null && sh.ShieldState == ShieldState.Active && sh.Energy > 0.05f)
                    return true;
            }
            return false;
        }
    }

    // =========================================================================
    // B3: NATIVE RIMATOMICS WEAPON CONVERSION MODULES
    //     (Tesla Coil, Obelisk, Marauder — cheap PPC & affordable Gluttonium!)
    // =========================================================================

    public static class CaloricWeaponModeTracker
    {
        public const string TeslaPartDef = "RR_TeslaFluxCoil";
        public const string ObeliskPartDef = "RR_ObeliskCaloricLens";
        public const string MarauderPartDef = "RR_MarauderCaloricCore";

        internal sealed class ModeState
        {
            public bool caloricMode = true; // Defaults ON as soon as module is installed!
        }

        private static readonly ConditionalWeakTable<Building_EnergyWeapon, ModeState> States =
            new ConditionalWeakTable<Building_EnergyWeapon, ModeState>();

        public static bool HasCaloricUpgrade(Building_EnergyWeapon wep)
        {
            if (wep?.UG == null)
                return false;
            if (wep is Building_TeslaCoil)
                return HasPart(wep.UG, TeslaPartDef);
            if (wep is Building_Obelisk)
                return HasPart(wep.UG, ObeliskPartDef);
            if (wep is Building_Marauder)
                return HasPart(wep.UG, MarauderPartDef);
            return false;
        }

        private static bool HasPart(CompUpgradable ug, string defName)
        {
            ThingDef td = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            return td != null && ug.HasUpgrade(td);
        }

        public static bool IsCaloricModeActive(Building_EnergyWeapon wep)
        {
            if (!HasCaloricUpgrade(wep))
                return false;
            return States.GetOrCreateValue(wep).caloricMode;
        }

        public static void SetCaloricMode(Building_EnergyWeapon wep, bool enabled)
        {
            if (wep == null) return;
            States.GetOrCreateValue(wep).caloricMode = enabled;
        }
    }

    // Cheap PPC pulse costs when firing in Caloric Mode (B3 requirement!)
    [HarmonyPatch(typeof(Building_EnergyWeapon), nameof(Building_EnergyWeapon.PulseSize), MethodType.Getter)]
    public static class Patch_EnergyWeapon_CaloricPulseSize
    {
        public static void Postfix(Building_EnergyWeapon __instance, ref float __result)
        {
            if (!CaloricWeaponModeTracker.IsCaloricModeActive(__instance))
                return;

            if (__instance is Building_TeslaCoil)
                __result *= 0.44f; // ~220 Wd instead of 500 Wd
            else if (__instance is Building_Obelisk)
                __result *= 0.38f; // ~380 Wd instead of 1000 Wd
            else if (__instance is Building_Marauder)
                __result *= 0.40f; // ~160 Wd instead of 400 Wd
        }
    }

    [HarmonyPatch(typeof(Building_EnergyWeapon), nameof(Building_EnergyWeapon.GetGizmos))]
    public static class Patch_EnergyWeapon_CaloricGizmos
    {
        public static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> values, Building_EnergyWeapon __instance)
        {
            foreach (Gizmo g in values)
                yield return g;

            if (!CaloricWeaponModeTracker.HasCaloricUpgrade(__instance))
                yield break;

            string label = __instance is Building_TeslaCoil ? "Mode: Caloric Flux Arcs"
                : (__instance is Building_Obelisk ? "Mode: Caloric Prism Beam" : "Mode: Caloric Plasma");
            string desc = __instance is Building_TeslaCoil
                ? "Toggle between standard lethal arcs (500 Wd) and cheap chaining magenta Caloric Flux Arcs (~220 Wd) that rapidly bloat clustered organic raiders while sparing Androids."
                : (__instance is Building_Obelisk
                    ? "Toggle between lethal vaporization beam (1000 Wd) and cheap armor-piercing Caloric Prism Beam (~380 Wd) that rapidly inflates heavy armored targets."
                    : "Toggle between lethal plasma toroids (400 Wd) and cheap Caloric Plasma Toroids (~160 Wd) that splash fattening gas & weight across siege groups.");

            string iconPath = __instance is Building_TeslaCoil ? "Things/Item/Resource/RR_TeslaFluxCoil"
                : (__instance is Building_Obelisk ? "Things/Item/Resource/RR_ObeliskCaloricLens" : "Things/Item/Resource/RR_MarauderCaloricCore");

            yield return new Command_Toggle
            {
                defaultLabel = label,
                defaultDesc = desc,
                icon = ContentFinder<Texture2D>.Get(iconPath, false) ?? BaseContent.BadTex,
                isActive = () => CaloricWeaponModeTracker.IsCaloricModeActive(__instance),
                toggleAction = () =>
                {
                    CaloricWeaponModeTracker.SetCaloricMode(__instance, !CaloricWeaponModeTracker.IsCaloricModeActive(__instance));
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
                }
            };
        }
    }

    [HarmonyPatch(typeof(Building_EnergyWeapon), nameof(Building_EnergyWeapon.ExposeData))]
    public static class Patch_EnergyWeapon_CaloricExposeData
    {
        public static void Postfix(Building_EnergyWeapon __instance)
        {
            if (__instance == null)
                return;
            if (!CaloricWeaponModeTracker.HasCaloricUpgrade(__instance))
                return;
            bool mode = CaloricWeaponModeTracker.IsCaloricModeActive(__instance);
            Scribe_Values.Look(ref mode, "RR_caloricModeActive", true);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
                CaloricWeaponModeTracker.SetCaloricMode(__instance, mode);
        }
    }

    // B3-1: Tesla Coil Caloric Flux Arcs (chaining non-lethal bloat lightning!)
    [HarmonyPatch(typeof(Verb_ArcFlash), "TryCastShot")]
    public static class Patch_VerbArcFlash_CaloricMode
    {
        private static readonly Color ArcPink = new Color(1.0f, 0.30f, 0.84f, 0.85f);

        public static bool Prefix(Verb_ArcFlash __instance, ref bool __result)
        {
            Building_EnergyWeapon wep = __instance?.GetWep;
            if (!(wep is Building_TeslaCoil) || !CaloricWeaponModeTracker.IsCaloricModeActive(wep))
                return true;

            Map map = wep.Map;
            Thing target = __instance.CurrentTarget.Thing;
            if (map == null || target == null || !wep.HasCharge(wep.PulseSize))
            {
                __result = false;
                return false;
            }

            wep.DissipateCharge(wep.PulseSize);
            SoundDef sfx = DefDatabase<SoundDef>.GetNamedSilentFail("teslaDischarge");
            sfx?.PlayOneShot(SoundInfo.InMap(new TargetInfo(wep.Position, map)));

            List<Pawn> chain = new List<Pawn>();
            if (target is Pawn first && !first.Dead)
                chain.Add(first);

            // Chain jump to up to 3 nearby organic hostile pawns within 5.5 cells
            IntVec3 anchor = target.Position;
            IReadOnlyList<Pawn> all = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < all.Count && chain.Count < 4; i++)
            {
                Pawn cand = all[i];
                if (cand == null || cand.Dead || cand == target || chain.Contains(cand) || !cand.RaceProps.Humanlike)
                    continue;
                if (!cand.HostileTo(wep.Faction))
                    continue;
                if (!Hediff_GluttoniumExposure.SupportsGluttoniumWeightGain(cand))
                    continue;
                if (cand.Position.InHorDistOf(anchor, 5.5f))
                    chain.Add(cand);
            }

            Vector3 prev = wep.TrueCenter();
            for (int i = 0; i < chain.Count; i++)
            {
                Pawn v = chain[i];
                DrawMagentaTrail(map, prev, v.DrawPos, ArcPink);
                prev = v.DrawPos;

                if (!Hediff_GluttoniumExposure.SupportsGluttoniumWeightGain(v))
                {
                    v.TakeDamage(new DamageInfo(DamageDefOf.EMP, 8f, 0f, -1f, wep));
                    continue;
                }

                float kg = i == 0 ? 28f : 20f;
                HediffUtility.AddHediffSeverity(
                    RimRound.Defs.HediffDefOf.RimRound_Weight,
                    v,
                    HediffUtility.KilosToSeverityWithoutBaseWeight(kg),
                    triggerMessages: false,
                    useWeightMultipliers: true);
                FluxLogisticsUtility.ApplyFluxDose(v, i == 0 ? 0.28f : 0.20f, gasPressureDose: 0.18f, isVoidFlux: false);
                v.TakeDamage(new DamageInfo(DamageDefOf.Stun, 4f, 0f, -1f, wep));
                FleckMaker.ThrowMicroSparks(v.DrawPos, map);
            }

            __result = true;
            return false;
        }

        internal static void DrawMagentaTrail(Map map, Vector3 a, Vector3 b, Color col)
        {
            int steps = Mathf.Clamp(Mathf.RoundToInt(Vector3.Distance(a, b) * 1.4f), 3, 18);
            for (int s = 1; s <= steps; s++)
            {
                Vector3 pt = Vector3.Lerp(a, b, s / (float)steps);
                if (pt.InBounds(map))
                    FleckMaker.ThrowDustPuffThick(pt, map, 0.72f, col);
            }
        }
    }

    // B3-2: Obelisk Caloric Prism Beam (armor-piercing heavy single-target bloat!)
    [HarmonyPatch(typeof(Verb_Obelisk), "TryCastShot")]
    public static class Patch_VerbObelisk_CaloricMode
    {
        private static readonly Color BeamPink = new Color(1.0f, 0.22f, 0.74f, 0.90f);

        public static bool Prefix(Verb_Obelisk __instance, ref bool __result)
        {
            Building_EnergyWeapon wep = __instance?.GetWep;
            if (!(wep is Building_Obelisk) || !CaloricWeaponModeTracker.IsCaloricModeActive(wep))
                return true;

            Map map = wep.Map;
            Thing target = __instance.CurrentTarget.Thing;
            if (map == null || target == null || !wep.HasCharge(wep.PulseSize))
            {
                __result = false;
                return false;
            }

            wep.DissipateCharge(wep.PulseSize);
            SoundDef sfx = DefDatabase<SoundDef>.GetNamedSilentFail("obeliskDischarge");
            sfx?.PlayOneShot(SoundInfo.InMap(new TargetInfo(wep.Position, map)));

            Patch_VerbArcFlash_CaloricMode.DrawMagentaTrail(map, wep.TrueCenter(), target.DrawPos, BeamPink);
            FleckMaker.ThrowDustPuffThick(target.DrawPos, map, 1.8f, BeamPink);

            if (target is Pawn victim && !victim.Dead)
            {
                bool hasSplitter = wep.UG != null && DubDef.BeamSplitter != null && wep.UG.HasUpgrade(DubDef.BeamSplitter);
                int pulses = hasSplitter ? 2 : 1;
                float kgPerPulse = hasSplitter ? 52f : 85f;

                for (int p = 0; p < pulses; p++)
                {
                    if (Hediff_GluttoniumExposure.SupportsGluttoniumWeightGain(victim))
                    {
                        HediffUtility.AddHediffSeverity(
                            RimRound.Defs.HediffDefOf.RimRound_Weight,
                            victim,
                            HediffUtility.KilosToSeverityWithoutBaseWeight(kgPerPulse),
                            triggerMessages: false,
                            useWeightMultipliers: true);
                        FluxLogisticsUtility.ApplyFluxDose(victim, 0.45f, gasPressureDose: 0.35f, isVoidFlux: false);
                        victim.TakeDamage(new DamageInfo(DamageDefOf.Burn, 5f, 1.5f, -1f, wep));
                    }
                    else
                    {
                        FluxLogisticsUtility.ApplyFluxDose(victim, 0.65f, 0f, isVoidFlux: false);
                        victim.TakeDamage(new DamageInfo(DamageDefOf.Burn, 18f, 2f, -1f, wep));
                    }
                }
            }
            else
            {
                target.TakeDamage(new DamageInfo(DamageDefOf.Burn, 25f, 2f, -1f, wep));
            }

            __result = true;
            return false;
        }
    }

    // B3-3: Marauder Caloric Plasma Toroids (cheap siege-camp bloating plasma volleys!)
    [HarmonyPatch(typeof(Verb_Marauder), "TryCastShot")]
    public static class Patch_VerbMarauder_CaloricMode
    {
        public static bool Prefix(Verb_Marauder __instance, ref bool __result)
        {
            Building_EnergyWeapon wep = __instance?.GetWep;
            if (!(wep is Building_Marauder) || !CaloricWeaponModeTracker.IsCaloricModeActive(wep))
                return true;

            Map map = wep.Map;
            if (map == null || !wep.HasCharge(wep.PulseSize))
            {
                __result = false;
                return false;
            }
            if (wep.top != null && !wep.top.TargetInSights)
            {
                __result = false;
                return false;
            }

            ThingDef projDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_Bullet_CaloricPlasmaToroid");
            if (projDef == null)
                return true;

            wep.DissipateCharge(wep.PulseSize);
            SoundDef sfx = DefDatabase<SoundDef>.GetNamedSilentFail("MarauderPulse");
            sfx?.PlayOneShot(SoundInfo.InMap(new TargetInfo(wep.Position, map)));

            IntVec3 dest = __instance.CurrentTarget.Cell + new IntVec3(Rand.RangeInclusive(-2, 2), 0, Rand.RangeInclusive(-2, 2));
            dest.x = Mathf.Clamp(dest.x, 1, map.Size.x - 2);
            dest.z = Mathf.Clamp(dest.z, 1, map.Size.z - 2);

            Projectile proj = GenSpawn.Spawn(projDef, wep.Position, map, WipeMode.Vanish) as Projectile;
            if (proj != null)
            {
                proj.Launch(
                    wep,
                    wep.TrueCenter(),
                    new LocalTargetInfo(dest),
                    __instance.CurrentTarget,
                    ProjectileHitFlags.All,
                    equipment: wep.gun);
            }

            __result = true;
            return false;
        }
    }

    public class Projectile_CaloricPlasmaToroid : Projectile_Explosive
    {
        private static readonly Color PlasmaPink = new Color(1.0f, 0.34f, 0.80f, 0.78f);

        protected override void Explode()
        {
            Map map = Map;
            IntVec3 pos = Position;
            float radius = Mathf.Max(2.6f, def.projectile.explosionRadius);

            base.Explode();

            if (map == null || !pos.InBounds(map))
                return;

            FleckMaker.ThrowDustPuffThick(pos.ToVector3Shifted(), map, 2.2f, PlasmaPink);
            map.GetComponent<RimRound.Comps.MapComp_RRGasGrid>()?.AddGas(pos, RRGasType.fatteningGas, 110, canOverflow: true);

            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            float rSq = radius * radius;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p == null || p.Dead || p.Position.DistanceToSquared(pos) > rSq)
                    continue;
                if (!Hediff_GluttoniumExposure.SupportsGluttoniumWeightGain(p))
                    continue;

                HediffUtility.AddHediffSeverity(
                    RimRound.Defs.HediffDefOf.RimRound_Weight,
                    p,
                    HediffUtility.KilosToSeverityWithoutBaseWeight(35f),
                    triggerMessages: false,
                    useWeightMultipliers: true);
                FluxLogisticsUtility.ApplyFluxDose(p, 0.30f, gasPressureDose: 0.22f, isVoidFlux: false);
            }
        }
    }
}
