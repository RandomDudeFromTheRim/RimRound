using RimRound.Comps;
using RimRound.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace RimRound.FatteningRig
{
    /// <summary>
    /// Dedicated modern inspector tab for the Industrial Fattening Platform (IFP).
    /// Features two focused sub-tabs (Complex R&amp;D lives exclusively in the 5x2 Metabolic Control Console):
    ///  1. Overview — live physiological telemetry bars (Fullness, Strain, Comfort, Supply, Hydro-Gel),
    ///     Current Mass &amp; Session Gain cards, operating mode controls, Smart Controller sliders,
    ///     and weight-opinion conditioning readout.
    ///  2. Modules — per-platform ARC-style upgrade tree with material costs &amp; install queue.
    /// </summary>
    public class ITab_FatteningPlatform : ITab
    {
        private enum SubTab : byte
        {
            Overview = 0,
            Modules = 1
        }

        private SubTab activeTab = SubTab.Overview;
        private Vector2 modulesScroll = Vector2.zero;

        // Clean muted RimWorld-dark palette matching the user's IFP UI layout
        private static readonly Color BgCard = new Color(0.11f, 0.12f, 0.13f, 0.94f);
        private static readonly Color BgCardAlt = new Color(0.15f, 0.16f, 0.18f, 0.94f);
        private static readonly Color BorderSubtle = new Color(0.28f, 0.30f, 0.34f, 0.9f);
        private static readonly Color TextMuted = new Color(0.68f, 0.70f, 0.74f);
        private static readonly Color AccentGreen = new Color(0.38f, 0.80f, 0.48f);
        private static readonly Color AccentGold = new Color(0.82f, 0.72f, 0.38f);
        private static readonly Color AccentCoral = new Color(0.86f, 0.45f, 0.34f);
        private static readonly Color AccentBlue = new Color(0.42f, 0.68f, 0.88f);
        private static readonly Color AccentCyan = new Color(0.36f, 0.84f, 0.82f);
        private static readonly Color AccentPurple = new Color(0.64f, 0.52f, 0.86f);
        private static readonly Color BarTrack = new Color(0.08f, 0.08f, 0.10f, 0.95f);

        public ITab_FatteningPlatform()
        {
            size = new Vector2(540f, 560f);
            labelKey = "RR_TabIFP";
        }

        private Building_FatteningPlatform Platform => SelThing as Building_FatteningPlatform;

        public override bool IsVisible => Platform != null;

        protected override void FillTab()
        {
            Building_FatteningPlatform p = Platform;
            if (p == null)
                return;

            Rect root = new Rect(0f, 0f, size.x, size.y).ContractedBy(14f);
            Text.Font = GameFont.Small;

            // --- Header bar: IFP — Unit 001 + Subtitle + Live Status Pill ---
            float y = root.y;
            Rect headerRect = new Rect(root.x, y, root.width, 46f);
            DrawHeader(headerRect, p);
            y += 52f;

            // --- Sub-tab selector: Overview | Modules | [Open Console / R&D] ---
            Rect tabBar = new Rect(root.x, y, root.width, 28f);
            DrawSubTabs(tabBar, p);
            y += 34f;

            // Subtle divider line
            Widgets.DrawBoxSolid(new Rect(root.x, y - 3f, root.width, 1f), BorderSubtle);

            Rect bodyRect = new Rect(root.x, y + 4f, root.width, root.yMax - (y + 4f));
            switch (activeTab)
            {
                case SubTab.Overview:
                    DrawOverviewTab(bodyRect, p);
                    break;
                case SubTab.Modules:
                    DrawModulesTab(bodyRect, p);
                    break;
            }
        }

        private void DrawHeader(Rect rect, Building_FatteningPlatform p)
        {
            Text.Font = GameFont.Medium;
            GUI.color = Color.white;
            Widgets.Label(new Rect(rect.x, rect.y, rect.width - 130f, 26f), p.UnitDisplayName);

            Text.Font = GameFont.Tiny;
            GUI.color = TextMuted;
            string sub = $"Industrial metabolic management system  •  {p.TierLabel}";
            if (p.IsCalibrated) sub += "  •  Calibrated";
            Widgets.Label(new Rect(rect.x, rect.y + 24f, rect.width - 130f, 18f), sub);

            // Live status pill (Online / Pumping / Strain Alert / Offline)
            string statusText;
            Color pillColor;
            if (!p.Powered)
            {
                statusText = "Offline";
                pillColor = AccentCoral;
            }
            else if (p.GetStructuralStrainPercent() >= 0.65f || p.mode == FatteningPlatformMode.StressLimit)
            {
                statusText = p.mode == FatteningPlatformMode.StressLimit ? "Stress-Limit" : "High Strain";
                pillColor = AccentCoral;
            }
            else if (p.Occupied && p.IsPumpingRecently)
            {
                statusText = "Pumping";
                pillColor = AccentCyan;
            }
            else
            {
                statusText = "Online";
                pillColor = AccentGreen;
            }

            Rect pill = new Rect(rect.xMax - 102f, rect.y + 6f, 102f, 24f);
            Widgets.DrawBoxSolid(pill, new Color(pillColor.r * 0.24f, pillColor.g * 0.24f, pillColor.b * 0.24f, 0.95f));
            GUI.color = pillColor;
            Widgets.DrawBox(pill, 1);
            Text.Anchor = TextAnchor.MiddleCenter;
            Text.Font = GameFont.Tiny;
            Widgets.Label(pill, statusText);
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
        }

        private void DrawSubTabs(Rect rect, Building_FatteningPlatform p)
        {
            float bw = 122f;
            float gap = 6f;
            DrawTabButton(new Rect(rect.x, rect.y, bw, rect.height), "Overview", SubTab.Overview);
            string modLabel = $"Modules ({p.installedModules?.Count ?? 0}/{IFPUpgradeCatalog.All.Length})";
            DrawTabButton(new Rect(rect.x + bw + gap, rect.y, bw + 18f, rect.height), modLabel, SubTab.Modules);

            // Clean shortcut right to the unified Metabolic Control Console (no duplicate per-bed research tab!)
            Building_MetabolicConsole console = Building_MetabolicConsole.FindBestOnlineConsole(p.Map);
            Rect conBtn = new Rect(rect.xMax - 156f, rect.y + 1f, 156f, rect.height - 2f);
            Widgets.DrawBoxSolid(conBtn, console != null ? new Color(0.14f, 0.24f, 0.28f, 0.95f) : BgCard);
            GUI.color = console != null ? AccentCyan : BorderSubtle;
            Widgets.DrawBox(conBtn, 1);
            GUI.color = console != null ? Color.white : TextMuted;
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(conBtn, console != null ? "Open Complex Console" : "Build 5x2 Console for R&D");
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            if (console != null && Widgets.ButtonInvisible(conBtn))
            {
                Find.WindowStack.Add(new Window_MetabolicConsole(console, MetabolicConsoleTab.Research));
                SoundDefOf.Tick_High.PlayOneShotOnCamera(null);
            }
        }

        private void DrawTabButton(Rect rect, string label, SubTab tab)
        {
            bool selected = activeTab == tab;
            Widgets.DrawBoxSolid(rect, selected ? BgCardAlt : new Color(0f, 0f, 0f, 0.20f));
            if (selected)
            {
                Widgets.DrawBoxSolid(new Rect(rect.x, rect.yMax - 2f, rect.width, 2f), AccentCyan);
            }
            GUI.color = selected ? Color.white : TextMuted;
            Text.Anchor = TextAnchor.MiddleCenter;
            Text.Font = GameFont.Small;
            Widgets.Label(rect, label);
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;

            if (Widgets.ButtonInvisible(rect))
            {
                activeTab = tab;
                SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
            }
        }

        // ---------------------------------------------------------------------
        // SUB-TAB 1: OVERVIEW (Matches Screenshot 2 layout cleanly!)
        // ---------------------------------------------------------------------
        private void DrawOverviewTab(Rect rect, Building_FatteningPlatform p)
        {
            float y = rect.y;
            Pawn held = p.HeldPawn;
            bool useLb = GlobalSettings.usePoundsWherePossible;
            string unit = useLb ? "lb" : "kg";
            float uMult = useLb ? 2.20462f : 1f;

            // Occupant header row
            GUI.color = TextMuted;
            Widgets.Label(new Rect(rect.x, y, 120f, 22f), "Occupant");
            GUI.color = held != null ? Color.white : TextMuted;
            Text.Anchor = TextAnchor.MiddleRight;
            string occText = held != null
                ? $"{held.LabelShortCap}  ({WeightOpinionUtility.DisplayedOpinion(held)})"
                : "None — right-click platform to climb on or secure";
            Widgets.Label(new Rect(rect.x + 120f, y, rect.width - 120f, 22f), occText);
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;
            y += 28f;

            // Two KPI stat cards: Current mass | Session gain
            float cardW = (rect.width - 12f) * 0.5f;
            float cardH = 66f;
            Rect leftCard = new Rect(rect.x, y, cardW, cardH);
            Rect rightCard = new Rect(rect.x + cardW + 12f, y, cardW, cardH);

            DrawStatCard(leftCard, "Current mass",
                held != null ? $"{p.CurrentOccupantMassKg * uMult:F1} {unit}" : "—",
                held != null && p.HasModule(IFPModuleId.IntegratedBioscanner) ? $"Digestion: {p.GetDigestionRateMultiplier():F2}x" : null,
                Color.white);

            string gainRateSub = held != null && p.HasModule(IFPModuleId.IntegratedBioscanner)
                ? $"Rate: +{p.SessionGainKgPerHour * uMult:F1} {unit}/hr"
                : null;
            DrawStatCard(rightCard, "Session gain",
                held != null ? $"+{p.SessionGainKg * uMult:F1} {unit}" : "—",
                gainRateSub,
                held != null && p.SessionGainKg > 0.05f ? AccentGreen : TextMuted);

            y += cardH + 14f;

            // 4 live physiological progress bars
            float fullnessPct = p.GetFullnessPercentOfHardLimit();
            float strainPct = p.GetStructuralStrainPercent();
            float comfortPct = p.GetComfortLevel();
            float supplyPct = p.GetNutrientSupplyPercent();

            DrawMetricBar(ref y, rect.x, rect.width, "Fullness", Mathf.Clamp01(fullnessPct / 1.4f), $"{fullnessPct * 100f:F0}%", AccentGold);
            DrawMetricBar(ref y, rect.x, rect.width, "Structural strain", strainPct, $"{strainPct * 100f:F0}%", AccentCoral);
            DrawMetricBar(ref y, rect.x, rect.width, "Comfort", comfortPct, $"{comfortPct * 100f:F0}%", AccentGreen);
            DrawMetricBar(ref y, rect.x, rect.width, "Nutrient supply", supplyPct, $"{supplyPct * 100f:F0}%", AccentBlue);

            // Psychological conditioning & Hydro-Gel Bloat bars when occupied
            if (held != null)
            {
                float bloatPct = p.GetSalineBloatPercent();
                if (bloatPct > 0.01f || p.FindLinkedSalineInjector() != null)
                    DrawMetricBar(ref y, rect.x, rect.width, "Hydro-Gel bloat", bloatPct, $"{bloatPct * 100f:F0}%", AccentCyan);
                float condPct = WeightConditioningUtility.GetProgressToNextOpinion(held);
                DrawMetricBar(ref y, rect.x, rect.width, $"Conditioning ({WeightOpinionUtility.DisplayedOpinion(held)})", condPct, $"{condPct * 100f:F0}%", AccentPurple);
            }

            y += 4f;
            Widgets.DrawBoxSolid(new Rect(rect.x, y, rect.width, 1f), BorderSubtle);
            y += 8f;

            // Summary rows: Nutrition consumed, Conversion efficiency, Slurry density
            DrawKeyValueRow(ref y, rect.x, rect.width, "Nutrition consumed", $"{p.sessionNutritionConsumed:F1} units");
            DrawKeyValueRow(ref y, rect.x, rect.width, "Conversion efficiency", $"{p.GetConversionEfficiencyMultiplier() * 100f:F0}%");
            string densityNote = p.HasModule(IFPModuleId.PrecisionSlurryRegulator)
                ? $"{p.lastIncomingDensity:F2} L/nut (Precision)"
                : $"{p.lastIncomingDensity:F2} L/nut (Diluted)";
            float densityRowY = y;
            DrawKeyValueRow(ref y, rect.x, rect.width, "Slurry density", densityNote);
            if (!p.HasModule(IFPModuleId.PrecisionSlurryRegulator))
                TooltipHandler.TipRegion(new Rect(rect.x, densityRowY, rect.width, 20f), "Install the Precision Slurry Regulator module (Modules tab) to preserve full distilled FoodNet density.");

            y += 4f;

            // Operating mode selector buttons
            bool allowStress = Building_MetabolicConsole.HasStressTestAuthorizedOnMap(p.Map) || p.HasModule(IFPModuleId.AnomalousInterface);
            int modeCount = allowStress ? 5 : 4;
            float mbW = (rect.width - (modeCount - 1) * 4f) / modeCount;
            FatteningPlatformMode[] modes = allowStress
                ? new[] { FatteningPlatformMode.Paused, FatteningPlatformMode.Safe, FatteningPlatformMode.Stretch, FatteningPlatformMode.Overload, FatteningPlatformMode.StressLimit }
                : new[] { FatteningPlatformMode.Paused, FatteningPlatformMode.Safe, FatteningPlatformMode.Stretch, FatteningPlatformMode.Overload };

            for (int i = 0; i < modes.Length; i++)
            {
                Rect br = new Rect(rect.x + i * (mbW + 4f), y, mbW, 24f);
                bool active = p.mode == modes[i];
                Color tint = modes[i] == FatteningPlatformMode.StressLimit ? AccentCoral : (active ? AccentCyan : BgCardAlt);
                Widgets.DrawBoxSolid(br, active ? new Color(tint.r * 0.35f, tint.g * 0.35f, tint.b * 0.35f, 0.95f) : BgCard);
                GUI.color = active ? tint : BorderSubtle;
                Widgets.DrawBox(br, 1);
                GUI.color = active ? Color.white : TextMuted;
                Text.Anchor = TextAnchor.MiddleCenter;
                Text.Font = GameFont.Tiny;
                Widgets.Label(br, modes[i] == FatteningPlatformMode.StressLimit ? "Stress" : modes[i].ToString());
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
                if (Widgets.ButtonInvisible(br))
                {
                    p.mode = modes[i];
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
                }
            }
            Text.Font = GameFont.Small;
            y += 30f;

            // Smart Controller programmable controls (when installed!)
            if (p.HasModule(IFPModuleId.SmartController) && y + 54f <= rect.yMax)
            {
                Rect scRect = new Rect(rect.x, y, rect.width, 54f);
                Widgets.DrawBoxSolid(scRect, BgCard);
                GUI.color = BorderSubtle;
                Widgets.DrawBox(scRect, 1);
                GUI.color = Color.white;

                Rect inner = scRect.ContractedBy(6f);
                Text.Font = GameFont.Tiny;
                Widgets.CheckboxLabeled(new Rect(inner.x, inner.y, 130f, 20f), "Custom target", ref p.useCustomTarget);
                if (p.useCustomTarget)
                {
                    p.customFullnessTarget = Widgets.HorizontalSlider(
                        new Rect(inner.x + 136f, inner.y + 2f, inner.width - 210f, 18f),
                        p.customFullnessTarget, 0.30f, 1.50f, middleAlignment: true);
                    Widgets.Label(new Rect(inner.xMax - 68f, inner.y, 68f, 20f), $"{p.customFullnessTarget * 100f:F0}% max");
                }
                else
                {
                    Widgets.CheckboxLabeled(new Rect(inner.x + 145f, inner.y, 180f, 20f), "Strain-guard auto-throttle", ref p.strainGuardThrottle);
                }

                Widgets.CheckboxLabeled(new Rect(inner.x, inner.y + 22f, 130f, 20f), "Auto-eject at", ref p.autoEjectAtTargetMass);
                p.autoEjectTargetKg = Widgets.HorizontalSlider(
                    new Rect(inner.x + 136f, inner.y + 24f, inner.width - 215f, 18f),
                    p.autoEjectTargetKg, 90f, 1500f, middleAlignment: true);
                Widgets.Label(new Rect(inner.xMax - 74f, inner.y + 22f, 74f, 20f), $"{p.autoEjectTargetKg * uMult:F0} {unit}");
                Text.Font = GameFont.Small;
            }
        }

        private void DrawStatCard(Rect rect, string title, string bigValue, string subNote, Color valColor)
        {
            Widgets.DrawBoxSolid(rect, BgCard);
            GUI.color = BorderSubtle;
            Widgets.DrawBox(rect, 1);
            GUI.color = TextMuted;
            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(rect.x + 10f, rect.y + 6f, rect.width - 20f, 16f), title);

            GUI.color = valColor;
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(rect.x + 10f, rect.y + 22f, rect.width - 20f, 28f), bigValue);

            if (!string.IsNullOrEmpty(subNote))
            {
                GUI.color = TextMuted;
                Text.Font = GameFont.Tiny;
                Widgets.Label(new Rect(rect.x + 10f, rect.y + 47f, rect.width - 20f, 16f), subNote);
            }
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
        }

        private void DrawMetricBar(ref float y, float x, float w, string label, float fill, string rightLabel, Color barColor)
        {
            Text.Font = GameFont.Tiny;
            GUI.color = TextMuted;
            Widgets.Label(new Rect(x, y, w - 60f, 16f), label);
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperRight;
            Widgets.Label(new Rect(x + w - 60f, y, 60f, 16f), rightLabel);
            Text.Anchor = TextAnchor.UpperLeft;
            y += 16f;

            Rect track = new Rect(x, y, w, 7f);
            Widgets.DrawBoxSolid(track, BarTrack);
            float fw = Mathf.Clamp01(fill) * w;
            if (fw > 1f)
                Widgets.DrawBoxSolid(new Rect(x, y, fw, 7f), barColor);

            y += 14f;
            Text.Font = GameFont.Small;
        }

        private void DrawKeyValueRow(ref float y, float x, float w, string key, string val)
        {
            Text.Font = GameFont.Tiny;
            GUI.color = TextMuted;
            Widgets.Label(new Rect(x, y, 155f, 18f), key);
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperRight;
            Widgets.Label(new Rect(x + 155f, y, w - 155f, 18f), val);
            Text.Anchor = TextAnchor.UpperLeft;
            y += 19f;
            Text.Font = GameFont.Small;
        }

        // ---------------------------------------------------------------------
        // SUB-TAB 2: MODULES (ARC-Style Persistent Per-Platform Upgrade Tree)
        // ---------------------------------------------------------------------
        private void DrawModulesTab(Rect rect, Building_FatteningPlatform p)
        {
            float rowH = 74f;
            float totalH = IFPUpgradeCatalog.All.Length * (rowH + 6f) + 12f;
            Rect viewRect = new Rect(0f, 0f, rect.width - 16f, totalH);

            Widgets.BeginScrollView(rect, ref modulesScroll, viewRect);
            float y = 0f;

            for (int i = 0; i < IFPUpgradeCatalog.All.Length; i++)
            {
                IFPModuleSpec spec = IFPUpgradeCatalog.All[i];
                bool installed = p.HasModule(spec.Id);
                bool queued = p.queuedModuleKey == spec.Key;
                bool canQueue = p.CanQueueModule(spec.Id, out string blockReason);

                Rect card = new Rect(0f, y, viewRect.width, rowH);
                Widgets.DrawBoxSolid(card, installed ? new Color(0.11f, 0.19f, 0.14f, 0.95f) : (queued ? new Color(0.15f, 0.18f, 0.24f, 0.95f) : BgCard));
                GUI.color = installed ? AccentGreen : (queued ? AccentCyan : BorderSubtle);
                Widgets.DrawBox(card, 1);
                GUI.color = Color.white;

                // Title & tier badge
                Text.Font = GameFont.Small;
                Widgets.Label(new Rect(card.x + 10f, card.y + 6f, card.width - 125f, 22f), $"{spec.Label}  [T{spec.Tier} {spec.Branch}]");

                Text.Font = GameFont.Tiny;
                GUI.color = TextMuted;
                Widgets.Label(new Rect(card.x + 10f, card.y + 27f, card.width - 125f, 20f), spec.ShortSummary);
                Widgets.Label(new Rect(card.x + 10f, card.y + 47f, card.width - 125f, 20f),
                    installed ? "Installed on this unit" : (canQueue ? $"Cost: {spec.CostSummary()}" : blockReason));
                TooltipHandler.TipRegion(card, spec.DetailedEffect);

                // Action button on right
                Rect btn = new Rect(card.xMax - 106f, card.y + 22f, 96f, 28f);
                GUI.color = Color.white;
                if (installed)
                {
                    GUI.color = AccentGreen;
                    Text.Anchor = TextAnchor.MiddleCenter;
                    Widgets.Label(btn, "Installed");
                    Text.Anchor = TextAnchor.UpperLeft;
                }
                else if (queued)
                {
                    if (Widgets.ButtonText(btn, "Cancel"))
                        p.CancelQueuedModule();
                }
                else if (canQueue)
                {
                    if (Widgets.ButtonText(btn, "Install"))
                        p.QueueModuleInstall(spec.Id);
                }
                else
                {
                    GUI.color = TextMuted;
                    Text.Anchor = TextAnchor.MiddleCenter;
                    Widgets.Label(btn, "Locked");
                    Text.Anchor = TextAnchor.UpperLeft;
                }

                // DevMode quick-install button for rapid testing
                if (!installed && Prefs.DevMode)
                {
                    Rect devBtn = new Rect(card.xMax - 106f, card.y + 52f, 96f, 18f);
                    if (Widgets.ButtonText(devBtn, "Dev: Add"))
                        p.CompleteModuleInstall(spec.Id);
                }

                GUI.color = Color.white;
                y += rowH + 6f;
            }

            Widgets.EndScrollView();
            Text.Font = GameFont.Small;
        }
    }
}
