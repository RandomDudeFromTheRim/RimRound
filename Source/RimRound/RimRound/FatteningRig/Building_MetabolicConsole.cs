using RimRound.ComplexLogistics;
using RimRound.Comps;
using RimRound.FeedingTube;
using RimRound.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace RimRound.FatteningRig
{
    public enum MetabolicConsoleTab : byte
    {
        Bays = 0,
        Research = 1,
        Logistics = 2,
        Guide = 3
    }

    /// <summary>
    /// Rimatomics-style side inspector tab ("Complex") on the 5x2 Metabolic Control Console.
    /// Clicking "Complex" above the inspect pane immediately opens the unified 4-tab
    /// Window_MetabolicConsole and closes the tiny inspect tab — zero bottom gizmo clutter!
    /// </summary>
    public class ITab_MetabolicConsole : ITab
    {
        public ITab_MetabolicConsole()
        {
            labelKey = "RR_TabConsole";
        }

        private Building_MetabolicConsole Console => SelThing as Building_MetabolicConsole;

        public override bool IsVisible => Console != null;

        public override void OnOpen()
        {
            base.OnOpen();
            Building_MetabolicConsole c = Console;
            if (c != null)
            {
                if (!c.Online)
                {
                    Messages.Message("Metabolic Control Console is offline (needs power and switched on).", new LookTargets(c), MessageTypeDefOf.RejectInput, historical: false);
                }
                else
                {
                    Window_MetabolicConsole existing = Find.WindowStack.WindowOfType<Window_MetabolicConsole>();
                    if (existing != null)
                        existing.Close();
                    Find.WindowStack.Add(new Window_MetabolicConsole(c, MetabolicConsoleTab.Bays));
                }
            }
            CloseTab();
        }

        protected override void FillTab()
        {
            if (IsVisible)
                CloseTab();
        }
    }

    /// <summary>
    /// 5x2 Metabolic Control &amp; R&amp;D Console (RR_MetabolicConsole).
    /// Modeled directly after Dubs Rimatomics' Research Bench:
    ///  - Inherits from Building (NOT Building_ResearchBench) so normal colony researchers don't
    ///    crowd this desk for unrelated vanilla research.
    ///  - Runs its own Complex R&amp;D track inside GameComponent_IFPResearch in parallel with normal
    ///    colony research (plus instant Metabolic Data boosting from live IFP bays).
    ///  - Opens via the clean "Complex" side inspector tab (ITab_MetabolicConsole), with only
    ///    EMERGENCY SCRAM at the bottom gizmo bar.
    /// </summary>
    public class Building_MetabolicConsole : Building
    {
        public bool stressTestProtocolEnabled = false;
        public bool scramReleasesOccupants = false;

        private CompPowerTrader powerComp;
        private CompFlickable flickComp;
        private CompBreakdownable breakdownComp;
        private CompAffectedByFacilities facilitiesComp;

        private Pawn lastOperator;
        private int lastMannedTick = -9999;

        public new CompPowerTrader PowerComp => powerComp ?? (powerComp = GetComp<CompPowerTrader>());
        public CompFlickable FlickComp => flickComp ?? (flickComp = GetComp<CompFlickable>());
        public CompBreakdownable BreakdownComp => breakdownComp ?? (breakdownComp = GetComp<CompBreakdownable>());
        public CompAffectedByFacilities FacilitiesComp => facilitiesComp ?? (facilitiesComp = GetComp<CompAffectedByFacilities>());

        public bool Online => Spawned && Map != null
            && (PowerComp == null || PowerComp.PowerOn)
            && (FlickComp == null || FlickComp.SwitchIsOn)
            && (BreakdownComp == null || !BreakdownComp.BrokenDown);

        public bool IsActivelyManned
        {
            get
            {
                if (!Online || lastOperator == null || lastOperator.Dead || !lastOperator.Spawned || lastOperator.Downed)
                    return false;
                return Find.TickManager != null && (Find.TickManager.TicksGame - lastMannedTick) <= 150;
            }
        }

        public Pawn ActiveOperator => IsActivelyManned ? lastOperator : null;

        public void NotifyMannedBy(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || !Online)
                return;
            lastOperator = pawn;
            lastMannedTick = Find.TickManager?.TicksGame ?? 0;
        }

        public int GetLinkedServerRackCount()
        {
            int serverRacks = 0;
            if (FacilitiesComp == null)
                return 0;
            List<Thing> linked = FacilitiesComp.LinkedFacilitiesListForReading;
            for (int i = 0; i < linked.Count; i++)
            {
                Thing t = linked[i];
                if (t == null || t.Destroyed || t.def.defName != "RR_TelemetryServerRack")
                    continue;
                CompPowerTrader pt = t.TryGetComp<CompPowerTrader>();
                if (pt != null && !pt.PowerOn)
                    continue;
                serverRacks++;
            }
            return Mathf.Min(2, serverRacks);
        }

        public float GetHardwareMultiplier()
        {
            if (!Online)
                return 1f;
            return 1f + GetLinkedServerRackCount() * 0.75f;
        }

        public float GetResearchSpeedMultiplier()
        {
            float baseFactor = this.GetStatValue(StatDefOf.ResearchSpeedFactor);
            if (baseFactor <= 0.05f) baseFactor = 1.0f;
            float rackBonus = 1f + GetLinkedServerRackCount() * 0.20f;
            return baseFactor * rackBonus;
        }

        public float GetOperatorFactor()
        {
            Pawn op = ActiveOperator;
            if (op == null)
                return 0.65f;
            float intel = op.skills?.GetSkill(SkillDefOf.Intellectual)?.Level ?? 0f;
            float med = op.skills?.GetSkill(SkillDefOf.Medicine)?.Level ?? 0f;
            float mult = 0.90f + (intel + med) * 0.035f;
            if (FeederIdeologyUtility.IsMetabolicTechnician(op))
                mult *= 1.35f;
            return mult;
        }

        public static Building_MetabolicConsole FindBestOnlineConsole(Map map)
        {
            if (map == null)
                return null;
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail("RR_MetabolicConsole");
            if (def == null)
                return null;
            List<Thing> list = map.listerThings.ThingsOfDef(def);
            Building_MetabolicConsole best = null;
            float bestScore = -1f;
            for (int i = 0; i < list.Count; i++)
            {
                if (!(list[i] is Building_MetabolicConsole c) || !c.Online)
                    continue;
                float score = (c.IsActivelyManned ? 100f : 0f) + c.GetHardwareMultiplier() * 10f + c.GetOperatorFactor();
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }
            return best;
        }

        public static bool HasStressTestAuthorizedOnMap(Map map)
        {
            if (map == null)
                return false;
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail("RR_MetabolicConsole");
            if (def == null)
                return false;
            List<Thing> list = map.listerThings.ThingsOfDef(def);
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is Building_MetabolicConsole c && c.Online && c.stressTestProtocolEnabled)
                    return true;
            }
            return false;
        }

        private struct MapSupervisionCacheEntry
        {
            public int SampleTick;
            public bool NeedsSupervision;
        }

        private static readonly Dictionary<int, MapSupervisionCacheEntry> supervisionCache = new Dictionary<int, MapSupervisionCacheEntry>();

        public static void ClearSupervisionCache()
        {
            supervisionCache.Clear();
            cachedPlatformDef = null;
        }
        private static ThingDef cachedPlatformDef;
        private const int SupervisionCacheIntervalTicks = 60;

        public static bool MapHasPlatformNeedingSupervision(Map map)
        {
            if (map == null)
                return false;

            int now = Find.TickManager?.TicksGame ?? 0;
            if (supervisionCache.TryGetValue(map.uniqueID, out MapSupervisionCacheEntry entry)
                && now >= entry.SampleTick
                && now - entry.SampleTick < SupervisionCacheIntervalTicks)
            {
                return entry.NeedsSupervision;
            }

            if (cachedPlatformDef == null)
                cachedPlatformDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_FatteningPlatform");

            bool needed = false;
            if (cachedPlatformDef != null)
            {
                List<Thing> things = map.listerThings.ThingsOfDef(cachedPlatformDef);
                for (int i = 0; i < things.Count; i++)
                {
                    if (things[i] is Building_FatteningPlatform bp
                        && bp.Feeding
                        && (bp.mode >= FatteningPlatformMode.Overload
                            || bp.fluxOverdriveThrottle > 0.05f
                            || (bp.mode == FatteningPlatformMode.Stretch && bp.GetStructuralStrainPercent() > 0.10f)))
                    {
                        needed = true;
                        break;
                    }
                }
            }

            if (supervisionCache.Count > 16)
                supervisionCache.Clear();

            supervisionCache[map.uniqueID] = new MapSupervisionCacheEntry
            {
                SampleTick = now,
                NeedsSupervision = needed
            };
            return needed;
        }

        public static List<Building_FatteningPlatform> GetAllPlatformsOnMap(Map map)
        {
            List<Building_FatteningPlatform> result = new List<Building_FatteningPlatform>();
            if (map == null)
                return result;
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail("RR_FatteningPlatform");
            if (def == null)
                return result;
            List<Thing> things = map.listerThings.ThingsOfDef(def);
            for (int i = 0; i < things.Count; i++)
            {
                if (things[i] is Building_FatteningPlatform p)
                    result.Add(p);
            }
            result.Sort((a, b) => a.unitSerial.CompareTo(b.unitSerial));
            return result;
        }

        public void ExecuteEmergencyScram(bool releaseOccupants, Building_FatteningPlatform singleBay = null)
        {
            if (Map == null)
                return;

            int closedValves = 0;
            foreach (string valveDefName in new[] { "RR_LeadFluxValve", "RR_BioferriteVoidValve" })
            {
                ThingDef vd = DefDatabase<ThingDef>.GetNamedSilentFail(valveDefName);
                if (vd == null) continue;
                List<Thing> valves = Map.listerThings.ThingsOfDef(vd);
                for (int i = 0; i < valves.Count; i++)
                {
                    CompFlickable fl = valves[i].TryGetComp<CompFlickable>();
                    if (fl != null && fl.SwitchIsOn)
                    {
                        fl.DoFlick();
                        closedValves++;
                    }
                }
            }

            ThingDef stackDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_EmergencyExhaustStack");
            int flaredStacks = 0;
            if (stackDef != null)
            {
                List<Thing> stacks = Map.listerThings.ThingsOfDef(stackDef);
                for (int i = 0; i < stacks.Count; i++)
                {
                    if (stacks[i] is Building stack && stack.Spawned && !stack.Position.Roofed(Map))
                    {
                        FleckMaker.ThrowSmoke(stack.DrawPos, Map, 2.8f);
                        FleckMaker.ThrowDustPuffThick(stack.DrawPos, Map, 2.2f, new Color(0.35f, 0.95f, 0.45f, 0.55f));
                        flaredStacks++;
                    }
                }
            }

            List<Building_FatteningPlatform> targets = singleBay != null
                ? new List<Building_FatteningPlatform> { singleBay }
                : GetAllPlatformsOnMap(Map);

            int scrammed = 0;
            for (int i = 0; i < targets.Count; i++)
            {
                Building_FatteningPlatform bp = targets[i];
                if (bp == null || bp.Destroyed) continue;
                bp.ExecuteScram(releaseOccupants, flaredStacks > 0);
                scrammed++;
            }

            SoundDefOf.ClickReject.PlayOneShotOnCamera(null);
            string releaseMsg = releaseOccupants ? " and popped hydraulic restraints" : "";
            Messages.Message(
                $"COMPLEX EMERGENCY SCRAM: halted {scrammed} IFP bay(s), closed {closedValves} flux valve(s), flared {flaredStacks} exhaust stack(s){releaseMsg}.",
                new LookTargets(this),
                MessageTypeDefOf.CautionInput);
        }

        // Clean single-button bottom bar: the full 4-tab window opens from the "Complex" side tab!
        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
                yield return g;

            yield return new Command_Action
            {
                defaultLabel = "EMERGENCY SCRAM",
                defaultDesc = "Immediately close all Flux valves, vent gas pressure through Exhaust Stacks, halt all IFP bays, and optionally release restraints.",
                icon = TexCommand.CannotShoot,
                action = () => ExecuteEmergencyScram(scramReleasesOccupants)
            };
        }

        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder(base.GetInspectString());
            if (sb.Length > 0) sb.AppendLine();

            GameComponent_IFPResearch res = GameComponent_IFPResearch.Instance;
            IFPTechNodeInfo activeTech = res?.ActiveComplexTech;
            if (activeTech != null)
            {
                float pct = res.GetTechProgressPercent(activeTech.DefName);
                sb.AppendLine($"Complex R&D: {activeTech.ShortLabel} ({pct.ToStringPercent()})");
            }
            else
            {
                sb.AppendLine("Complex R&D: None selected (open the 'Complex' tab -> R&D Bench)");
            }

            int rack = GetLinkedServerRackCount();
            Pawn op = ActiveOperator;
            sb.Append(op != null
                ? $"Operator: {op.LabelShortCap} (Op {GetOperatorFactor():F2}x{(FeederIdeologyUtility.IsMetabolicTechnician(op) ? ", Tech +35%" : "")})"
                : "Unmanned (Overload/Flux drift 2x faster unless staffed)");
            sb.AppendLine();
            sb.Append($"Metabolic Data: {(res?.experimentalData ?? 0f):F1} | Server Racks: {rack}/2 ({GetHardwareMultiplier():F2}x data, {GetResearchSpeedMultiplier():F2}x R&D)");
            if (stressTestProtocolEnabled)
                sb.Append(" | STRESS-TEST ARMED");
            return sb.ToString();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref stressTestProtocolEnabled, "stressTestProtocolEnabled", false);
            Scribe_Values.Look(ref scramReleasesOccupants, "scramReleasesOccupants", false);
        }
    }

    // -------------------------------------------------------------------------
    // Automatic Complex R&D Research + High-Strain Bay Supervision at the Console
    // -------------------------------------------------------------------------
    public class WorkGiver_ManMetabolicConsole : WorkGiver_Scanner
    {
        public override ThingRequest PotentialWorkThingRequest =>
            ThingRequest.ForDef(DefDatabase<ThingDef>.GetNamedSilentFail("RR_MetabolicConsole"));

        public override PathEndMode PathEndMode => PathEndMode.InteractionCell;

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (!(t is Building_MetabolicConsole console) || !console.Online)
                return false;
            if (t.IsForbidden(pawn) || !pawn.CanReserve(t, 1, -1, null, forced))
                return false;
            if (console.IsActivelyManned && console.ActiveOperator != pawn)
                return false;

            if (!forced)
            {
                // Auto-staff whenever EITHER a Complex R&D project is active OR any IFP bay needs supervision!
                bool hasActiveTech = GameComponent_IFPResearch.Instance?.ActiveComplexTech != null;
                if (!hasActiveTech && !Building_MetabolicConsole.MapHasPlatformNeedingSupervision(console.Map))
                    return false;
            }
            return true;
        }

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            JobDef jd = DefDatabase<JobDef>.GetNamedSilentFail("RR_ManMetabolicConsole");
            return jd != null ? JobMaker.MakeJob(jd, t) : null;
        }
    }

    public class JobDriver_ManMetabolicConsole : JobDriver
    {
        Building_MetabolicConsole Console => job.targetA.Thing as Building_MetabolicConsole;

        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => Console == null || !Console.Online);

            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);

            Toil man = ToilMaker.MakeToil("ManMetabolicConsole");
            man.defaultCompleteMode = ToilCompleteMode.Delay;
            man.defaultDuration = 2800;
            man.handlingFacing = true;
            man.tickIntervalAction = delegate (int delta)
            {
                pawn.rotationTracker.FaceTarget(TargetA);
                Building_MetabolicConsole c = Console;
                if (c == null) return;
                c.NotifyMannedBy(pawn);

                // Advance active Complex R&D project in parallel with normal colony research!
                GameComponent_IFPResearch res = GameComponent_IFPResearch.Instance;
                IFPTechNodeInfo activeTech = res?.ActiveComplexTech;
                if (activeTech != null)
                {
                    float speed = pawn.GetStatValue(StatDefOf.ResearchSpeed) * c.GetResearchSpeedMultiplier();
                    if (FeederIdeologyUtility.IsMetabolicTechnician(pawn))
                        speed *= 1.25f;
                    // Vanilla research baseline ~0.00825 * ResearchSpeed per tick (keeps solo Console paced across quadrums while IFP Data accelerates progress)
                    float pts = speed * 0.00825f * delta;
                    res.AddBenchResearchProgress(activeTech.DefName, pts, pawn);
                    pawn.skills?.Learn(SkillDefOf.Intellectual, 0.10f * delta);
                }
                else
                {
                    pawn.skills?.Learn(SkillDefOf.Intellectual, 0.06f * delta);
                    pawn.skills?.Learn(SkillDefOf.Medicine, 0.03f * delta);
                }
            };
            man.WithEffect(EffecterDefOf.Research, TargetIndex.A);
            man.WithProgressBar(TargetIndex.A, () =>
            {
                GameComponent_IFPResearch res = GameComponent_IFPResearch.Instance;
                IFPTechNodeInfo activeTech = res?.ActiveComplexTech;
                return activeTech != null ? res.GetTechProgressPercent(activeTech.DefName) : 0f;
            });
            yield return man;
        }
    }

    // -------------------------------------------------------------------------
    // SINGLE UNIFIED 4-TAB COMPLEX COMMAND & R&D BENCH WINDOW
    // Tabs: [Bays & Control] [R&D Bench] [Pharma & Grids] [? Operations Guide]
    // -------------------------------------------------------------------------
    public class Window_MetabolicConsole : Window
    {
        private readonly Building_MetabolicConsole console;
        private MetabolicConsoleTab activeTab;
        private Vector2 bayScroll = Vector2.zero;
        private Vector2 logsScroll = Vector2.zero;
        private Vector2 logisticsScroll = Vector2.zero;
        private Vector2 guideScroll = Vector2.zero;

        private static readonly Color BgWindow = new Color(0.08f, 0.09f, 0.10f, 0.98f);
        private static readonly Color BgCard = new Color(0.12f, 0.13f, 0.15f, 0.96f);
        private static readonly Color BgTabActive = new Color(0.17f, 0.21f, 0.24f, 0.98f);
        private static readonly Color BorderSubtle = new Color(0.28f, 0.31f, 0.36f, 0.95f);
        private static readonly Color TextMuted = new Color(0.68f, 0.71f, 0.75f);
        private static readonly Color AccentCyan = new Color(0.36f, 0.86f, 0.84f);
        private static readonly Color AccentGreen = new Color(0.38f, 0.82f, 0.48f);
        private static readonly Color AccentGold = new Color(0.86f, 0.74f, 0.36f);
        private static readonly Color AccentCoral = new Color(0.92f, 0.36f, 0.28f);
        private static readonly Color AccentPurple = new Color(0.72f, 0.48f, 0.90f);
        private static readonly Color AccentBlue = new Color(0.40f, 0.70f, 0.94f);

        public override Vector2 InitialSize => new Vector2(980f, 670f);

        public Window_MetabolicConsole(Building_MetabolicConsole console, MetabolicConsoleTab startTab = MetabolicConsoleTab.Bays)
        {
            this.console = console;
            this.activeTab = startTab;
            doCloseX = true;
            forcePause = false;
            absorbInputAroundWindow = false;
            draggable = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (console == null || !console.Spawned || console.Map == null || !console.Online)
            {
                Close();
                return;
            }

            Widgets.DrawBoxSolid(inRect, BgWindow);
            Rect root = inRect.ContractedBy(10f);
            float y = root.y;

            DrawHeaderBar(new Rect(root.x, y, root.width, 64f));
            y += 70f;

            DrawNavTabs(new Rect(root.x, y, root.width, 30f));
            y += 36f;

            Rect bodyRect = new Rect(root.x, y, root.width, root.yMax - y);
            switch (activeTab)
            {
                case MetabolicConsoleTab.Bays:
                    DrawBaySchematicGrid(bodyRect);
                    break;
                case MetabolicConsoleTab.Research:
                    DrawResearchBenchTab(bodyRect);
                    break;
                case MetabolicConsoleTab.Logistics:
                    DrawLogisticsTab(bodyRect);
                    break;
                case MetabolicConsoleTab.Guide:
                    DrawOperationsGuideTab(bodyRect);
                    break;
            }
        }

        private void DrawHeaderBar(Rect rect)
        {
            Widgets.DrawBoxSolid(rect, BgCard);
            GUI.color = BorderSubtle;
            Widgets.DrawBox(rect, 1);
            GUI.color = Color.white;

            GameComponent_IFPResearch res = GameComponent_IFPResearch.Instance;
            int rack = console.GetLinkedServerRackCount();
            Pawn op = console.ActiveOperator;

            Text.Font = GameFont.Medium;
            GUI.color = AccentCyan;
            Widgets.Label(new Rect(rect.x + 12f, rect.y + 6f, 380f, 28f), "METABOLIC CONTROL & R&D CONSOLE");
            Text.Font = GameFont.Tiny;
            GUI.color = op != null ? AccentGreen : AccentGold;
            string opText = op != null
                ? $"ACTIVE OPERATOR: {op.LabelShortCap} ({console.GetOperatorFactor():F2}x{(FeederIdeologyUtility.IsMetabolicTechnician(op) ? " Tech" : "")})"
                : "UNMANNED — Select Complex R&D or run Overload/Flux for auto-staffing (0.65x data)";
            Widgets.Label(new Rect(rect.x + 12f, rect.y + 36f, 440f, 20f), opText);

            // Middle live data & active bench research indicator
            GUI.color = Color.white;
            Widgets.Label(new Rect(rect.x + 458f, rect.y + 7f, 240f, 20f),
                $"Metabolic Data: {(res?.experimentalData ?? 0f):F1}  ({(res?.recentDataRatePerHour ?? 0f):F1}/hr)");
            GUI.color = TextMuted;
            IFPTechNodeInfo activeTech = res?.ActiveComplexTech;
            string projLine = activeTech != null
                ? $"Complex R&D: {activeTech.ShortLabel} ({res.GetTechProgressPercent(activeTech.DefName).ToStringPercent()})"
                : $"Server Racks: {rack}/2 ({console.GetHardwareMultiplier():F2}x data, {console.GetResearchSpeedMultiplier():F2}x R&D)";
            Widgets.Label(new Rect(rect.x + 458f, rect.y + 26f, 250f, 18f), projLine);
            int activeTier = res?.GetCurrentActiveTechTier() ?? 1;
            bool stressAvail = res == null || res.IsStressTestTierPayoutAvailable(activeTier);
            Widgets.Label(new Rect(rect.x + 458f, rect.y + 43f, 250f, 18f),
                $"T{activeTier} Stress-Test Spike: {(stressAvail ? "Available (40%)" : "Claimed (5% logs)")}");

            // Right controls: Stress-Test checkbox + SCRAM ejects + EMERGENCY SCRAM (no duplicate [?] button!)
            GUI.color = Color.white;
            Rect stressChk = new Rect(rect.xMax - 252f, rect.y + 8f, 118f, 22f);
            bool prevStress = console.stressTestProtocolEnabled;
            Widgets.CheckboxLabeled(stressChk, "Stress-Test", ref console.stressTestProtocolEnabled);
            if (console.stressTestProtocolEnabled && !prevStress && !FeederIdeologyUtility.CanAuthorizeFeederProtocol(console.Map, out string why))
            {
                console.stressTestProtocolEnabled = false;
                Messages.Message(why, MessageTypeDefOf.RejectInput, historical: false);
            }

            Rect relChk = new Rect(rect.xMax - 252f, rect.y + 34f, 118f, 22f);
            Widgets.CheckboxLabeled(relChk, "SCRAM ejects", ref console.scramReleasesOccupants);

            Rect scramBtn = new Rect(rect.xMax - 126f, rect.y + 10f, 116f, 44f);
            Widgets.DrawBoxSolid(scramBtn, new Color(0.55f, 0.11f, 0.10f, 0.96f));
            GUI.color = AccentCoral;
            Widgets.DrawBox(scramBtn, 2);
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(scramBtn, "EMERGENCY\nSCRAM");
            Text.Anchor = TextAnchor.UpperLeft;
            if (Widgets.ButtonInvisible(scramBtn))
                console.ExecuteEmergencyScram(console.scramReleasesOccupants);

            Text.Font = GameFont.Small;
            GUI.color = Color.white;
        }

        private void DrawNavTabs(Rect rect)
        {
            int bayCount = Building_MetabolicConsole.GetAllPlatformsOnMap(console.Map).Count;
            float data = GameComponent_IFPResearch.Instance?.experimentalData ?? 0f;

            string[] labels = new[]
            {
                $"Bays & Control ({bayCount})",
                $"R&D Bench ({data:F0} Data)",
                "Pharma & Grids",
                "? Operations Guide"
            };
            MetabolicConsoleTab[] tabs = new[]
            {
                MetabolicConsoleTab.Bays,
                MetabolicConsoleTab.Research,
                MetabolicConsoleTab.Logistics,
                MetabolicConsoleTab.Guide
            };

            float gap = 6f;
            float bw = (rect.width - gap * (tabs.Length - 1)) / tabs.Length;
            for (int i = 0; i < tabs.Length; i++)
            {
                Rect tr = new Rect(rect.x + i * (bw + gap), rect.y, bw, rect.height);
                bool sel = activeTab == tabs[i];
                Widgets.DrawBoxSolid(tr, sel ? BgTabActive : BgCard);
                GUI.color = sel ? AccentCyan : BorderSubtle;
                Widgets.DrawBox(tr, 1);
                if (sel)
                    Widgets.DrawBoxSolid(new Rect(tr.x, tr.yMax - 2f, tr.width, 2f), AccentCyan);
                GUI.color = sel ? Color.white : TextMuted;
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(tr, labels[i]);
                Text.Anchor = TextAnchor.UpperLeft;
                if (Widgets.ButtonInvisible(tr))
                {
                    activeTab = tabs[i];
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
                }
            }
            GUI.color = Color.white;
        }

        // =====================================================================
        // TAB 1: BAYS & CONTROL
        // =====================================================================
        private void DrawBaySchematicGrid(Rect rect)
        {
            List<Building_FatteningPlatform> bays = Building_MetabolicConsole.GetAllPlatformsOnMap(console.Map);
            if (bays.Count == 0)
            {
                Widgets.DrawBoxSolid(rect, BgCard);
                GUI.color = TextMuted;
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(rect, "No Industrial Fattening Platforms built on this map yet.\nBuild an IFP (Misc) and plumb it to Food Pipes + a 1x1 Inline Slurry Booster Pump anywhere on the pipe network.");
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
                return;
            }

            float gap = 10f;
            float cardW = (rect.width - 20f - gap) * 0.5f;
            float cardH = 298f;
            int rows = Mathf.CeilToInt(bays.Count / 2f);
            Rect viewRect = new Rect(0f, 0f, rect.width - 16f, Mathf.Max(rect.height, rows * (cardH + gap)));

            Widgets.BeginScrollView(rect, ref bayScroll, viewRect);
            for (int i = 0; i < bays.Count; i++)
            {
                int col = i % 2;
                int row = i / 2;
                Rect card = new Rect(col * (cardW + gap), row * (cardH + gap), cardW, cardH);
                DrawBayCard(card, bays[i]);
            }
            Widgets.EndScrollView();
        }

        private void DrawBayCard(Rect card, Building_FatteningPlatform bp)
        {
            Widgets.DrawBoxSolid(card, BgCard);
            bool hot = bp.GetStructuralStrainPercent() >= 0.65f || bp.fluxOverpressure >= 0.65f || (bp.Feeding && bp.mode == FatteningPlatformMode.StressLimit);
            GUI.color = !bp.Powered ? AccentCoral : (hot ? AccentGold : BorderSubtle);
            Widgets.DrawBox(card, 1);
            GUI.color = Color.white;

            Rect inner = card.ContractedBy(8f);
            float y = inner.y;

            bool useLb = GlobalSettings.usePoundsWherePossible;
            string unit = useLb ? "lb" : "kg";
            float uMult = useLb ? 2.20462f : 1f;

            Text.Font = GameFont.Small;
            GUI.color = bp.Powered ? Color.white : AccentCoral;
            Widgets.Label(new Rect(inner.x, y, 225f, 22f), $"{bp.UnitDisplayName}  [{bp.TierLabel}]");
            GUI.color = Color.white;

            Text.Font = GameFont.Tiny;
            if (Widgets.ButtonText(new Rect(inner.xMax - 122f, y, 56f, 20f), "Jump"))
                CameraJumper.TryJumpAndSelect(bp);
            if (bp.Occupied && Widgets.ButtonText(new Rect(inner.xMax - 62f, y, 62f, 20f), "Eject"))
                bp.EjectContents();
            y += 22f;

            Pawn held = bp.HeldPawn;
            GUI.color = held != null ? AccentCyan : TextMuted;
            string salineStr = (held != null && bp.GetSalineBloatPercent() > 0.01f) ? $" • Gel {bp.GetSalineBloatPercent() * 100f:F0}%" : "";
            string occLine = held != null
                ? $"{held.LabelShortCap} • {bp.CurrentOccupantMassKg * uMult:F1} {unit} ({bp.SessionDelta * uMult:+0.0;-0.0;0.0}) • {bp.GetConversionEfficiencyMultiplier() * 100f:F0}% conv{salineStr}"
                : "Empty bay — ready for occupant";
            Widgets.Label(new Rect(inner.x, y, inner.width, 18f), occLine);
            GUI.color = Color.white;
            y += 20f;

            ITab_FatteningPlatform.DrawTrend(new Rect(inner.x, y, inner.width, 42f), bp);
            y += 48f;
            float halfW = (inner.width - 8f) * 0.5f;
            DrawMiniBar(new Rect(inner.x, y, halfW, 14f), "Full", Mathf.Clamp01(bp.GetFullnessPercentOfHardLimit() / 1.4f), $"{bp.GetFullnessPercentOfHardLimit() * 100f:F0}%", AccentGold);
            DrawMiniBar(new Rect(inner.x + halfW + 8f, y, halfW, 14f), "Strain", bp.GetStructuralStrainPercent(), $"{bp.GetStructuralStrainPercent() * 100f:F0}%", AccentCoral);
            y += 18f;

            DrawMiniBar(new Rect(inner.x, y, halfW, 14f), "Supply", bp.GetNutrientSupplyPercent(), $"{bp.GetNutrientSupplyPercent() * 100f:F0}%", AccentGreen);
            DrawMiniBar(new Rect(inner.x + halfW + 8f, y, halfW, 14f), "Flux P", bp.fluxOverpressure, $"{bp.fluxOverpressure * 100f:F0}%", AccentPurple);
            y += 20f;

            bool allowStress = console.stressTestProtocolEnabled || bp.HasModule(IFPModuleId.AnomalousInterface);
            FatteningPlatformMode[] modes = allowStress
                ? new[] { FatteningPlatformMode.Paused, FatteningPlatformMode.Safe, FatteningPlatformMode.Stretch, FatteningPlatformMode.Overload, FatteningPlatformMode.StressLimit }
                : new[] { FatteningPlatformMode.Paused, FatteningPlatformMode.Safe, FatteningPlatformMode.Stretch, FatteningPlatformMode.Overload };
            float bw = (inner.width - (modes.Length - 1) * 3f) / modes.Length;
            for (int m = 0; m < modes.Length; m++)
            {
                Rect mr = new Rect(inner.x + m * (bw + 3f), y, bw, 20f);
                bool active = bp.mode == modes[m];
                Color c = modes[m] == FatteningPlatformMode.StressLimit ? AccentCoral : (active ? AccentCyan : BgWindow);
                Widgets.DrawBoxSolid(mr, active ? new Color(c.r * 0.35f, c.g * 0.35f, c.b * 0.35f, 0.95f) : BgWindow);
                GUI.color = active ? c : BorderSubtle;
                Widgets.DrawBox(mr, 1);
                GUI.color = active ? Color.white : TextMuted;
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(mr, modes[m] == FatteningPlatformMode.StressLimit ? "Stress" : modes[m].ToString());
                Text.Anchor = TextAnchor.UpperLeft;
                if (Widgets.ButtonInvisible(mr))
                {
                    bp.mode = modes[m];
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
                }
            }
            GUI.color = Color.white;
            y += 25f;

            DrawThrottleSlider(ref y, inner, "Slurry Flow", ref bp.slurryFlowThrottle, 0.25f, 2.0f, AccentGold);
            DrawThrottleSlider(ref y, inner, "Digestion Boost", ref bp.digestionBoostThrottle, 0.5f, 2.0f, AccentGreen);
            DrawThrottleSlider(ref y, inner, "Stabilizer Drip", ref bp.stabilizerDripThrottle, 0.0f, 2.0f, AccentCyan);

            if (bp.HasModule(IFPModuleId.SpacerChassisRetrofit) || bp.HasFluxPipeConnection())
            {
                DrawThrottleSlider(ref y, inner, "Flux Overdrive", ref bp.fluxOverdriveThrottle, 0.0f, 2.0f, AccentPurple);
            }
            else
            {
                GUI.color = TextMuted;
                Widgets.Label(new Rect(inner.x, y, inner.width, 18f), "Flux Overdrive: Connect Flux Conduit or install Spacer Mk III");
                GUI.color = Color.white;
                y += 19f;
            }

            Building_SalineInjector saline = bp.FindLinkedSalineInjector();
            if (saline != null)
            {
                GUI.color = AccentBlue;
                string blend = saline.InternalPolymerPurity >= 0.5f ? "Gel" : "IV";
                Widgets.Label(new Rect(inner.x, y, 172f, 18f), $"Hydro-Gel ({saline.InternalGelStored:F0}L {blend}):");
                GUI.color = Color.white;
                string[] sModes = { "Off", "Steady", "Surge" };
                float sbw = 66f;
                for (int s = 0; s < 3; s++)
                {
                    Rect sr = new Rect(inner.x + 176f + s * (sbw + 4f), y, sbw, 18f);
                    bool act = bp.salinePressureLevel == s;
                    Widgets.DrawBoxSolid(sr, act ? new Color(0.16f, 0.34f, 0.44f, 0.95f) : BgWindow);
                    GUI.color = act ? AccentBlue : BorderSubtle;
                    Widgets.DrawBox(sr, 1);
                    GUI.color = act ? Color.white : TextMuted;
                    Text.Anchor = TextAnchor.MiddleCenter;
                    Widgets.Label(sr, sModes[s]);
                    Text.Anchor = TextAnchor.UpperLeft;
                    if (Widgets.ButtonInvisible(sr))
                    {
                        bp.salinePressureLevel = s;
                        SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
                    }
                }
                GUI.color = Color.white;
            }
            else
            {
                GUI.color = TextMuted;
                Widgets.Label(new Rect(inner.x, y, inner.width, 18f), "Hydro-Gel: Plumb a 2x2 Hydro-Gel Synthesizer via Stabilizer & Gel IV lines");
                GUI.color = Color.white;
            }
        }

        // =====================================================================
        // TAB 2: DEDICATED COMPLEX R&D BENCH (Zero vanilla RimRoundTech bloat!)
        // =====================================================================
        private void DrawResearchBenchTab(Rect rect)
        {
            GameComponent_IFPResearch res = GameComponent_IFPResearch.Instance;
            float y = rect.y;

            Rect banner = new Rect(rect.x, y, rect.width, 46f);
            Widgets.DrawBoxSolid(banner, BgCard);
            GUI.color = BorderSubtle;
            Widgets.DrawBox(banner, 1);
            GUI.color = Color.white;

            IFPTechNodeInfo activeTech = res?.ActiveComplexTech;
            Text.Font = GameFont.Small;
            GUI.color = AccentCyan;
            string activeLabel = activeTech != null
                ? $"Active Console R&D: {activeTech.ShortLabel} ({res.GetTechProgress(activeTech.DefName):F0} / {activeTech.BaseResearchCost:F0} pts — {res.GetTechProgressPercent(activeTech.DefName).ToStringPercent()})"
                : "No Complex R&D selected — click [Research] on any available node below (runs in parallel with vanilla research!)";
            Widgets.Label(new Rect(banner.x + 12f, banner.y + 4f, banner.width - 24f, 22f), activeLabel);
            Text.Font = GameFont.Tiny;
            GUI.color = TextMuted;
            Widgets.Label(new Rect(banner.x + 12f, banner.y + 25f, banner.width - 24f, 18f),
                $"HOW IT WORKS: All Complex R&D projects live exclusively here (never cluttering the vanilla Research tab). Click [Research] to staff this Console, OR [+Boost] to spend Metabolic Data ({(res?.experimentalData ?? 0f):F1} stored).");
            GUI.color = Color.white;
            y += 54f;

            float treeH = 324f;
            float leftW = rect.width * 0.72f - 6f;
            float rightW = rect.width - leftW - 10f;

            Rect leftTree = new Rect(rect.x, y, leftW, treeH);
            Widgets.DrawBoxSolid(leftTree, new Color(0.09f, 0.10f, 0.12f, 0.96f));
            GUI.color = BorderSubtle;
            Widgets.DrawBox(leftTree, 1);
            GUI.color = Color.white;
            DrawComplexDevTree(leftTree.ContractedBy(10f), res);

            Rect rightBranch = new Rect(rect.x + leftW + 10f, y, rightW, treeH);
            Widgets.DrawBoxSolid(rightBranch, new Color(0.09f, 0.10f, 0.12f, 0.96f));
            GUI.color = BorderSubtle;
            Widgets.DrawBox(rightBranch, 1);
            GUI.color = Color.white;
            DrawFluxBranchPanel(rightBranch.ContractedBy(10f), res);

            y += treeH + 10f;

            Text.Font = GameFont.Tiny;
            GUI.color = TextMuted;
            Widgets.Label(new Rect(rect.x, y, rect.width, 16f), "Field observation & Metabolic Data telemetry log:");
            y += 18f;

            Rect logBox = new Rect(rect.x, y, rect.width, rect.yMax - y);
            Widgets.DrawBoxSolid(logBox, BgCard);
            GUI.color = BorderSubtle;
            Widgets.DrawBox(logBox, 1);
            GUI.color = Color.white;

            List<string> logs = res?.recentLogs;
            if (logs == null || logs.Count == 0)
            {
                GUI.color = TextMuted;
                Widgets.Label(logBox.ContractedBy(8f), "No IFP telemetry logged yet. Place an occupant on an IFP bay to begin generating Metabolic Data automatically!");
                GUI.color = Color.white;
            }
            else
            {
                Rect innerView = new Rect(0f, 0f, logBox.width - 24f, Mathf.Max(logBox.height - 8f, logs.Count * 18f + 6f));
                Widgets.BeginScrollView(logBox.ContractedBy(4f), ref logsScroll, innerView);
                for (int i = 0; i < logs.Count; i++)
                {
                    GUI.color = i == 0 ? Color.white : TextMuted;
                    Widgets.Label(new Rect(4f, i * 18f, innerView.width - 8f, 18f), "• " + logs[i]);
                }
                GUI.color = Color.white;
                Widgets.EndScrollView();
            }
            Text.Font = GameFont.Small;
        }

        private void DrawComplexDevTree(Rect area, GameComponent_IFPResearch res)
        {
            float colW = (area.width - 24f) / 3f;
            float nodeH = 62f;
            float[] rowY = new[] { area.y, area.y + 78f, area.y + 156f, area.y + 236f };
            float[] colX = new[] { area.x, area.x + colW + 12f, area.x + (colW + 12f) * 2f };

            Color lineCol = new Color(0.35f, 0.39f, 0.44f, 0.9f);
            float midX = colX[1] + colW * 0.5f;
            float c0X = colX[0] + colW * 0.5f;
            float c2X = colX[2] + colW * 0.5f;

            float bus1Y = (rowY[0] + nodeH + rowY[1]) * 0.5f;
            Widgets.DrawBoxSolid(new Rect(midX - 1f, rowY[0] + nodeH, 2f, bus1Y - (rowY[0] + nodeH)), lineCol);
            Widgets.DrawBoxSolid(new Rect(c0X, bus1Y - 1f, c2X - c0X, 2f), lineCol);
            for (int c = 0; c < 3; c++)
            {
                float cx = colX[c] + colW * 0.5f;
                Widgets.DrawBoxSolid(new Rect(cx - 1f, bus1Y, 2f, rowY[1] - bus1Y), lineCol);
                Widgets.DrawBoxSolid(new Rect(cx - 1f, rowY[1] + nodeH, 2f, rowY[2] - (rowY[1] + nodeH)), lineCol);
            }
            float bus2Y = (rowY[2] + nodeH + rowY[3]) * 0.5f;
            for (int c = 0; c < 3; c++)
            {
                float cx = colX[c] + colW * 0.5f;
                Widgets.DrawBoxSolid(new Rect(cx - 1f, rowY[2] + nodeH, 2f, bus2Y - (rowY[2] + nodeH)), lineCol);
            }
            Widgets.DrawBoxSolid(new Rect(c0X, bus2Y - 1f, c2X - c0X, 2f), lineCol);
            Widgets.DrawBoxSolid(new Rect(midX - 1f, bus2Y, 2f, rowY[3] - bus2Y), lineCol);

            for (int i = 0; i < GameComponent_IFPResearch.TechTreeNodes.Length; i++)
            {
                IFPTechNodeInfo node = GameComponent_IFPResearch.TechTreeNodes[i];
                float nw = (node.Tier == 0 || node.Tier == 3) ? colW + 70f : colW;
                float nx = (node.Tier == 0 || node.Tier == 3) ? (area.x + (area.width - nw) * 0.5f) : colX[node.Column];
                Rect nr = new Rect(nx, rowY[node.Tier], nw, nodeH);
                Color accent = node.Tier == 3 ? AccentPurple
                    : (node.Tier == 0 ? TextMuted
                    : (node.Column == 0 ? AccentBlue : (node.Column == 1 ? AccentGreen : AccentGold)));
                DrawInteractiveResearchNode(nr, node, accent, res);
            }
        }

        private void DrawFluxBranchPanel(Rect area, GameComponent_IFPResearch res)
        {
            Text.Font = GameFont.Tiny;
            GUI.color = AccentGreen;
            Widgets.Label(new Rect(area.x, area.y, area.width, 18f), "FLUX LOGISTICS & REACTORS");
            GUI.color = Color.white;

            bool rimatomicsActive = ModLister.GetActiveModWithIdentifier("Dubwise.Rimatomics", true) != null;
            float y = area.y + 24f;
            for (int i = 0; i < GameComponent_IFPResearch.SideTechNodes.Length; i++)
            {
                IFPTechNodeInfo node = GameComponent_IFPResearch.SideTechNodes[i];
                // Hide standalone RR_Research_GluttoniumReactor when Dubs Rimatomics replaces it!
                if (node.DefName == "RR_Research_GluttoniumReactor" && (rimatomicsActive || DefDatabase<ResearchProjectDef>.GetNamedSilentFail(node.DefName) == null))
                    continue;
                DrawInteractiveResearchNode(new Rect(area.x, y, area.width, 76f), node, i == 0 ? AccentGreen : AccentCyan, res);
                y += 86f;
            }

            if (rimatomicsActive)
            {
                Rect rimaCard = new Rect(area.x, y + 4f, area.width, area.yMax - y - 4f);
                Widgets.DrawBoxSolid(rimaCard, new Color(0.13f, 0.16f, 0.14f, 0.95f));
                GUI.color = AccentGold;
                Widgets.DrawBox(rimaCard, 1);
                Rect ri = rimaCard.ContractedBy(8f);
                Widgets.Label(new Rect(ri.x, ri.y, ri.width, 18f), "DUBS RIMATOMICS LINKED");
                GUI.color = TextMuted;
                Widgets.Label(new Rect(ri.x, ri.y + 20f, ri.width, ri.height - 20f),
                    "Research 'Rimatomics' (537 RP) and build a Rimatomics Research Bench:\n• Gluttonium Power (T1) is available immediately!\n• Gluttonium Breeder (T2) unlocks Void-Gluttonium rods.\n• Maw-Core Reactor (T3, Anomaly)\n• Void-Gluttonium Sabot (requires Punisher Railgun + Breeder).");
                GUI.color = Color.white;
            }
        }

        private void DrawInteractiveResearchNode(Rect nr, IFPTechNodeInfo node, Color accent, GameComponent_IFPResearch res)
        {
            bool done = GameComponent_IFPResearch.IsTechUnlocked(node.DefName);
            bool prereqOk = GameComponent_IFPResearch.ArePrerequisitesMet(node.DefName);
            bool isSelected = !node.IsVanillaResearchProject && res != null && res.activeComplexTechId == node.DefName && !done;
            float prog = res != null ? res.GetTechProgressPercent(node.DefName) : 0f;

            Color bg = done
                ? new Color(accent.r * 0.28f, accent.g * 0.28f, accent.b * 0.28f, 0.96f)
                : (isSelected ? new Color(accent.r * 0.24f, accent.g * 0.24f, accent.b * 0.24f, 0.96f)
                : (prereqOk ? new Color(accent.r * 0.14f, accent.g * 0.14f, accent.b * 0.14f, 0.94f) : BgCard));

            Widgets.DrawBoxSolid(nr, bg);
            if (!done && prog > 0.01f)
                Widgets.DrawBoxSolid(new Rect(nr.x, nr.yMax - 4f, nr.width * Mathf.Clamp01(prog), 4f), accent);
            GUI.color = isSelected ? Color.white : (done ? accent : (prereqOk ? new Color(accent.r, accent.g, accent.b, 0.78f) : BorderSubtle));
            Widgets.DrawBox(nr, isSelected ? 2 : 1);

            Text.Font = GameFont.Tiny;
            GUI.color = (done || prereqOk) ? Color.white : TextMuted;
            Widgets.Label(new Rect(nr.x + 6f, nr.y + 3f, nr.width - 12f, 18f), node.ShortLabel);

            GUI.color = done ? accent : TextMuted;
            string statusLine = done ? "Unlocked"
                : (isSelected ? $"Researching • {prog * 100f:F0}%"
                : (prereqOk ? $"{node.Subtitle} • {prog * 100f:F0}%" : $"Locked ({node.Subtitle})"));
            Widgets.Label(new Rect(nr.x + 6f, nr.y + 19f, nr.width - 12f, 16f), statusLine);

            if (!done && prereqOk)
            {
                float btnY = nr.yMax - 24f;
                if (DebugSettings.godMode)
                {
                    float w3 = (nr.width - 18f) / 3f;
                    GUI.color = Color.white;
                    if (!node.IsVanillaResearchProject && Widgets.ButtonText(new Rect(nr.x + 6f, btnY, w3, 18f), isSelected ? "Active" : "Research"))
                    {
                        res?.SetActiveComplexTech(node.DefName);
                        SoundDefOf.Tick_High.PlayOneShotOnCamera(null);
                    }
                    bool canBoost = res != null && res.CanInvestIntoTech(node.DefName, out _);
                    GUI.color = canBoost ? AccentCyan : TextMuted;
                    if (Widgets.ButtonText(new Rect(nr.x + 9f + w3, btnY, w3, 18f), "+Boost"))
                        TryBoostTech(res, node.DefName);
                    GUI.color = AccentGold;
                    if (Widgets.ButtonText(new Rect(nr.x + 12f + w3 * 2f, btnY, w3, 18f), "DEV"))
                    {
                        res?.DevFinishTech(node.DefName);
                        SoundDefOf.Tick_High.PlayOneShotOnCamera(null);
                    }
                }
                else if (!node.IsVanillaResearchProject)
                {
                    float btnW = (nr.width - 16f) * 0.5f;
                    GUI.color = Color.white;
                    if (Widgets.ButtonText(new Rect(nr.x + 6f, btnY, btnW, 18f), isSelected ? "Active" : "Research"))
                    {
                        res?.SetActiveComplexTech(node.DefName);
                        SoundDefOf.Tick_High.PlayOneShotOnCamera(null);
                        Messages.Message($"Assigned {node.ShortLabel} to the Metabolic Control Console.", MessageTypeDefOf.NeutralEvent, historical: false);
                    }

                    bool canBoost = res != null && res.CanInvestIntoTech(node.DefName, out _);
                    GUI.color = canBoost ? AccentCyan : TextMuted;
                    if (Widgets.ButtonText(new Rect(nr.x + 10f + btnW, btnY, btnW, 18f), "+Boost"))
                        TryBoostTech(res, node.DefName);
                }
                else
                {
                    GUI.color = AccentCyan;
                    if (Widgets.ButtonText(new Rect(nr.x + 6f, btnY, nr.width - 12f, 18f), "+Boost with Data"))
                        TryBoostTech(res, node.DefName);
                }
            }

            GUI.color = Color.white;
            string prereqStr = node.Prerequisites.Length == 0
                ? "None"
                : string.Join(", ", node.Prerequisites.Select(GameComponent_IFPResearch.GetTechLabel));
            TooltipHandler.TipRegion(nr, $"{node.ShortLabel} ({node.Subtitle})\n{node.Description}\n\nPrerequisites: {prereqStr}\nCost: {node.BaseResearchCost:F0} RP (~{Mathf.Ceil(node.BaseResearchCost / GameComponent_IFPResearch.PointsPerMetabolicData):F0} Data)\nClick [+Boost] to invest up to 100 Data (Shift+Click: invest all available).");
        }

        private static void TryBoostTech(GameComponent_IFPResearch res, string techId)
        {
            string why = null;
            if (res != null && res.CanInvestIntoTech(techId, out why))
            {
                bool investAll = Event.current != null && Event.current.shift;
                res.InvestDataIntoTech(techId, investAll);
                SoundDefOf.Tick_High.PlayOneShotOnCamera(null);
            }
            else if (!string.IsNullOrEmpty(why))
            {
                Messages.Message(why, MessageTypeDefOf.RejectInput, historical: false);
            }
        }

        // =====================================================================
        // TAB 3: PHARMA MANIFOLDS, HYDRO-GEL SYNTHESIZERS & PIPE GRIDS
        // =====================================================================
        private void DrawLogisticsTab(Rect rect)
        {
            Map map = console.Map;
            List<Building_PharmaManifold> manifolds = new List<Building_PharmaManifold>();
            ThingDef pmDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_PharmaManifold");
            if (pmDef != null)
            {
                foreach (Thing t in map.listerThings.ThingsOfDef(pmDef))
                    if (t is Building_PharmaManifold pm) manifolds.Add(pm);
            }

            List<Building_SalineInjector> synthesizers = new List<Building_SalineInjector>();
            ThingDef salDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_SalineInjector");
            if (salDef != null)
            {
                foreach (Thing t in map.listerThings.ThingsOfDef(salDef))
                    if (t is Building_SalineInjector si) synthesizers.Add(si);
            }

            List<Building_DairyTank> dairyTanks = new List<Building_DairyTank>();
            ThingDef dtDef = DefDatabase<ThingDef>.GetNamedSilentFail("RR_DairyTank");
            if (dtDef != null)
            {
                foreach (Thing t in map.listerThings.ThingsOfDef(dtDef))
                    if (t is Building_DairyTank dt) dairyTanks.Add(dt);
            }

            List<Building_FluxAccumulator> accumulators = new List<Building_FluxAccumulator>();
            foreach (string accName in new[] { "RR_FluxAccumulator", "RR_VoidFluxAccumulator" })
            {
                ThingDef ad = DefDatabase<ThingDef>.GetNamedSilentFail(accName);
                if (ad == null) continue;
                foreach (Thing t in map.listerThings.ThingsOfDef(ad))
                    if (t is Building_FluxAccumulator fa) accumulators.Add(fa);
            }

            float contentH = 160f + Mathf.Max(1, manifolds.Count) * 96f + Mathf.Max(1, synthesizers.Count) * 68f + Mathf.Max(1, dairyTanks.Count) * 66f + Mathf.Max(1, accumulators.Count) * 48f;
            Rect viewRect = new Rect(0f, 0f, rect.width - 16f, Mathf.Max(rect.height, contentH));
            Widgets.BeginScrollView(rect, ref logisticsScroll, viewRect);
            float y = 0f;

            // --- Section 1: Central Pharma Manifolds ---
            Text.Font = GameFont.Small;
            GUI.color = AccentCyan;
            Widgets.Label(new Rect(0f, y, viewRect.width, 22f), $"Central Pharma Manifolds ({manifolds.Count})");
            GUI.color = Color.white;
            y += 26f;

            if (manifolds.Count == 0)
            {
                Widgets.DrawBoxSolid(new Rect(0f, y, viewRect.width, 38f), BgCard);
                GUI.color = TextMuted;
                Widgets.Label(new Rect(10f, y + 9f, viewRect.width - 20f, 22f), "No Central Pharma Manifolds built yet (unlocked by Metabolism & Pharma in R&D Bench).");
                GUI.color = Color.white;
                y += 46f;
            }
            else
            {
                for (int i = 0; i < manifolds.Count; i++)
                {
                    Building_PharmaManifold pm = manifolds[i];
                    Rect mc = new Rect(0f, y, viewRect.width, 86f);
                    Widgets.DrawBoxSolid(mc, BgCard);
                    GUI.color = BorderSubtle;
                    Widgets.DrawBox(mc, 1);
                    GUI.color = Color.white;
                    Rect mi = mc.ContractedBy(8f);

                    Text.Font = GameFont.Small;
                    Widgets.Label(new Rect(mi.x, mi.y, 320f, 22f), $"Pharma Manifold #{i + 1} — Active: {Building_PharmaManifold.TierShortName(pm.activeTier)}");
                    Text.Font = GameFont.Tiny;
                    if (Widgets.ButtonText(new Rect(mi.xMax - 64f, mi.y, 64f, 20f), "Jump"))
                        CameraJumper.TryJumpAndSelect(pm);

                    GUI.color = TextMuted;
                    Widgets.Label(new Rect(mi.x, mi.y + 22f, mi.width, 18f),
                        $"Stock — T1 Comfort: {pm.GetStockedItems(PharmaProtocolTier.Tier1_ComfortSedative)} | T2 Relaxant: {pm.GetStockedItems(PharmaProtocolTier.Tier2_GastricRelaxant)} | T3 Hyper-Stretch: {pm.GetStockedItems(PharmaProtocolTier.Tier3_HyperStretch)}");

                    PharmaProtocolTier[] tiers = { PharmaProtocolTier.Tier1_ComfortSedative, PharmaProtocolTier.Tier2_GastricRelaxant, PharmaProtocolTier.Tier3_HyperStretch };
                    float tbw = 190f;
                    for (int t = 0; t < tiers.Length; t++)
                    {
                        Rect br = new Rect(mi.x + t * (tbw + 8f), mi.y + 44f, tbw, 22f);
                        bool unlocked = pm.IsTierUnlocked(tiers[t], out string why);
                        bool active = pm.activeTier == tiers[t];
                        Widgets.DrawBoxSolid(br, active ? new Color(0.16f, 0.34f, 0.36f, 0.95f) : BgWindow);
                        GUI.color = active ? AccentCyan : (unlocked ? BorderSubtle : new Color(0.24f, 0.24f, 0.26f));
                        Widgets.DrawBox(br, 1);
                        GUI.color = active ? Color.white : (unlocked ? TextMuted : new Color(0.45f, 0.45f, 0.48f));
                        Text.Anchor = TextAnchor.MiddleCenter;
                        Widgets.Label(br, Building_PharmaManifold.TierShortName(tiers[t]));
                        Text.Anchor = TextAnchor.UpperLeft;
                        if (!unlocked) TooltipHandler.TipRegion(br, why);
                        if (Widgets.ButtonInvisible(br))
                        {
                            if (unlocked)
                            {
                                pm.activeTier = tiers[t];
                                SoundDefOf.Tick_High.PlayOneShotOnCamera(null);
                            }
                            else
                            {
                                Messages.Message(why, MessageTypeDefOf.RejectInput, historical: false);
                            }
                        }
                    }
                    GUI.color = Color.white;
                    y += 94f;
                }
            }

            // --- Section 2: 2x2 Hydro-Gel Synthesizers ---
            Text.Font = GameFont.Small;
            GUI.color = AccentBlue;
            Widgets.Label(new Rect(0f, y, viewRect.width, 22f), $"Hydro-Gel Synthesizers ({synthesizers.Count})");
            GUI.color = Color.white;
            y += 26f;

            if (synthesizers.Count == 0)
            {
                Widgets.DrawBoxSolid(new Rect(0f, y, viewRect.width, 38f), BgCard);
                GUI.color = TextMuted;
                Widgets.Label(new Rect(10f, y + 9f, viewRect.width - 20f, 22f), "No 2x2 Hydro-Gel Synthesizers built (unlocked by Metabolism & Pharma; plumb to Stabilizer & Gel IV lines + optional Food/VNPE pipes).");
                GUI.color = Color.white;
                y += 46f;
            }
            else
            {
                for (int i = 0; i < synthesizers.Count; i++)
                {
                    Building_SalineInjector si = synthesizers[i];
                    Rect sc = new Rect(0f, y, viewRect.width, 58f);
                    Widgets.DrawBoxSolid(sc, BgCard);
                    GUI.color = BorderSubtle;
                    Widgets.DrawBox(sc, 1);
                    GUI.color = Color.white;
                    Rect inner = sc.ContractedBy(8f);
                    Text.Font = GameFont.Small;
                    Widgets.Label(new Rect(inner.x, inner.y, 320f, 22f), $"Hydro-Gel Synthesizer #{i + 1}: {si.InternalGelStored:F0} / {Building_SalineInjector.MaxGelCapacity:F0} L ({si.InternalPolymerPurity * 100f:F0}% Nutri-Gel)");
                    Text.Font = GameFont.Tiny;
                    GUI.color = TextMuted;
                    Widgets.Label(new Rect(inner.x, inner.y + 22f, 430f, 18f),
                        $"Reagent: {si.FuelLeft:F1} | Piped IFPs: {si.CountPipedPlatforms()} | Status: {(si.Active ? "Online" : "Offline")}");
                    GUI.color = Color.white;
                    if (Widgets.ButtonText(new Rect(inner.xMax - 230f, inner.y + 6f, 156f, 24f), $"Synth: {si.SynthModeLabel}"))
                    {
                        si.CycleSynthMode();
                        SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
                    }
                    if (Widgets.ButtonText(new Rect(inner.xMax - 64f, inner.y + 6f, 64f, 24f), "Jump"))
                        CameraJumper.TryJumpAndSelect(si);
                    y += 66f;
                }
            }

            // --- Section 3: Refrigerated Dairy Tanks ---
            Text.Font = GameFont.Small;
            GUI.color = AccentGold;
            Widgets.Label(new Rect(0f, y, viewRect.width, 22f), $"Refrigerated Dairy Tanks ({dairyTanks.Count})");
            GUI.color = Color.white;
            y += 26f;

            if (dairyTanks.Count == 0)
            {
                Widgets.DrawBoxSolid(new Rect(0f, y, viewRect.width, 38f), BgCard);
                GUI.color = TextMuted;
                Widgets.Label(new Rect(10f, y + 9f, viewRect.width - 20f, 22f), "No Refrigerated Dairy Tanks built. Install Integrated Dairy Vacuum Extractor on an IFP and connect Sanitary Dairy Pipes!");
                GUI.color = Color.white;
                y += 46f;
            }
            else
            {
                for (int i = 0; i < dairyTanks.Count; i++)
                {
                    Building_DairyTank dt = dairyTanks[i];
                    Rect dc = new Rect(0f, y, viewRect.width, 54f);
                    Widgets.DrawBoxSolid(dc, BgCard);
                    GUI.color = BorderSubtle;
                    Widgets.DrawBox(dc, 1);
                    GUI.color = Color.white;
                    Rect di = dc.ContractedBy(8f);
                    float stored = dt.StorageComp?.AmountStored ?? 0f;
                    float cap = dt.StorageComp?.Props?.storageCapacity ?? 150f;
                    Text.Font = GameFont.Small;
                    Widgets.Label(new Rect(di.x, di.y + 6f, 240f, 22f), $"Dairy Tank #{i + 1}: {stored:F1} / {cap:F0} L");
                    Text.Font = GameFont.Tiny;
                    if (Widgets.ButtonText(new Rect(di.x + 250f, di.y + 6f, 150f, 24f), $"FoodNet Loop: {(dt.closedLoopToFoodNet ? "ON" : "OFF")}"))
                        dt.closedLoopToFoodNet = !dt.closedLoopToFoodNet;
                    if (Widgets.ButtonText(new Rect(di.x + 410f, di.y + 6f, 150f, 24f), $"Bottle: {(dt.bottleAsWeirdMilk ? "Weird Milk" : "Milk")}"))
                        dt.bottleAsWeirdMilk = !dt.bottleAsWeirdMilk;
                    if (Widgets.ButtonText(new Rect(di.x + 570f, di.y + 6f, 110f, 24f), "Bottle All"))
                        dt.BottleMilk(int.MaxValue, dt.bottleAsWeirdMilk);
                    if (Widgets.ButtonText(new Rect(di.xMax - 64f, di.y + 6f, 64f, 24f), "Jump"))
                        CameraJumper.TryJumpAndSelect(dt);
                    y += 62f;
                }
            }

            // --- Section 4: Flux Accumulators ---
            Text.Font = GameFont.Small;
            GUI.color = AccentGreen;
            Widgets.Label(new Rect(0f, y, viewRect.width, 22f), $"Pressurized Flux Accumulators ({accumulators.Count})");
            GUI.color = Color.white;
            y += 26f;

            if (accumulators.Count == 0)
            {
                Widgets.DrawBoxSolid(new Rect(0f, y, viewRect.width, 38f), BgCard);
                GUI.color = TextMuted;
                Widgets.Label(new Rect(10f, y + 9f, viewRect.width - 20f, 22f), "No Flux Accumulators built yet (unlocked by Flux Logistics & Weaponry in R&D Bench).");
                GUI.color = Color.white;
            }
            else
            {
                for (int i = 0; i < accumulators.Count; i++)
                {
                    Building_FluxAccumulator fa = accumulators[i];
                    Rect fc = new Rect(0f, y, viewRect.width, 40f);
                    Widgets.DrawBoxSolid(fc, BgCard);
                    GUI.color = BorderSubtle;
                    Widgets.DrawBox(fc, 1);
                    GUI.color = Color.white;
                    float stored = fa.StorageComp?.AmountStored ?? 0f;
                    float cap = fa.StorageComp?.Props?.storageCapacity ?? 200f;
                    Text.Font = GameFont.Tiny;
                    Widgets.Label(new Rect(fc.x + 10f, fc.y + 10f, 560f, 22f),
                        $"{fa.LabelCap} #{i + 1}: {stored:F1} / {cap:F0} Fx  •  Status: {(fa.Online ? "Online" : "OFFLINE (LEAKING!)")}");
                    if (Widgets.ButtonText(new Rect(fc.xMax - 74f, fc.y + 8f, 64f, 24f), "Jump"))
                        CameraJumper.TryJumpAndSelect(fa);
                    y += 46f;
                }
            }

            Widgets.EndScrollView();
            Text.Font = GameFont.Small;
        }

        // =====================================================================
        // TAB 4: BUILT-IN SCROLLABLE OPERATIONS & FIELD GUIDE (?)
        // =====================================================================
        private void DrawOperationsGuideTab(Rect rect)
        {
            var sections = new (string title, Color accent, string body)[]
            {
                ("1. Quick-Start Complex Layout", AccentCyan,
                    "• Industrial Fattening Platform (3x3): Leave 1–2 clear walkway tiles around bays meant for Titanic/Gelatinous/Expie pawns so the snug hydraulic frame can expand.\n" +
                    "• 1x1 Inline Slurry Booster Pump: Drop it ANYWHERE along your RimRound Food Pipes (kitchen, storage room, or hallway) — never crowd your IFP pads!\n" +
                    "• 5x2 Metabolic Control Console: Click the 'Complex' side tab above its inspect pane (just like Rimatomics!) to control every bay, research Complex tiers, and manage grids."),

                ("2. Dedicated Complex R&D Bench (Parallel with Vanilla Research!)", AccentGreen,
                    "• Only ONE entry tech ('Industrial Fattening Complex') appears in the vanilla RimRound Research tab.\n" +
                    "• ALL 8 Complex R&D tiers (Hydraulics, Metabolism & Pharma, Monitoring, Tier II, Spacer Mk III, and Flux Logistics) live exclusively here in [R&D Bench] — researching them NEVER cancels your colony's normal vanilla research!\n" +
                    "• Click [Research] so a colonist sits at this Console to research AND supervise high-strain bays at the same time — OR click [+Boost] to spend live Metabolic Data from your IFP sessions.\n" +
                    "• Link up to 2 Telemetry Server Racks (+0.75x Data and +20% Console R&D speed each)."),

                ("3. Operating Modes — Risk vs. Reward", AccentGold,
                    "• SAFE (92% Hard Limit): Zero burst risk, zero strain, actively decompresses overfilled pawns. Steady 1.0x conversion — runs safely unattended.\n" +
                    "• STRETCH (98%–104% Hard Limit): Controlled stretching sweet spot! Conditions stomach stretch resilience, caps strain safely so it NEVER bursts, and grants +40% weight conversion & +30% digestion boost.\n" +
                    "• OVERLOAD (130%–144% Hard Limit): High-risk / high-reward! Grants +95% weight conversion, +60% digestion boost, and 2.4x Metabolic Data — WILL strain toward bursting without a Central Pharma Manifold and staffed Console!\n" +
                    "• STRESS-LIMIT (Feeder Protocol): Deliberately pushes past burst point for a once-per-tier ~25–38% Metabolic Data spike (4% thereafter)."),

                ("4. 2x2 Piped Hydro-Gel Synthesizer (IV Saline & Nutri-Gel Polymer)", AccentBlue,
                    "• Unlocked by 'Metabolism & Pharma' in R&D Bench. Plumb its output directly into your existing Stabilizer & Gel IV lines — zero extra pipe types needed! Optionally connect a RimRound Food Pipe or VNPE Nutrient Paste pipe to its intake.\n" +
                    "• Medical IV Saline (Chemfuel/Neutroamine, zero food): Rapidly reverses severe BloodLoss (~0.8 hr from 85% to 0%), swells body size quickly, and drains in ~1.3 days.\n" +
                    "• Nutri-Gel Polymer (tiny Food Pipe / VNPE paste feed): +30% visible swell, 3x slower ~4-day drain, passively offsets 40–55% hunger without slowing IFP digestion, and boosts milk yield up to +40%!\n" +
                    "• Stat Scaling: Intake & drain dynamically scale with pawn BodySize, true base Weight, kidney Blood Filtration (damaged kidneys retain longer; bionic kidneys flush faster), Hunger Rate, stomach stretch resilience, and walking vs resting posture."),

                ("5. Central Pharma Manifold & Integrated Dairy", AccentCyan,
                    "• Central Pharma Manifold (2x2): Plumb Stabilizer & Gel IV lines to your IFPs. Tier I (Ambrosia/Tea/Smokeleaf/Beer), Tier II (unlocked by Advanced Digestion: Yayo/Flake/Go-Juice/Gluttonium), Tier III (unlocked by Spacer Mk III: Luciferium/Void Gluttonium).\n" +
                    "• Integrated Dairy: Install 'Integrated Dairy Vacuum Extractor' on an IFP bay (Modules tab) to pump milk straight through Sanitary Dairy Pipes into Refrigerated Dairy Tanks (Closed-Loop FoodNet or bottle Milk / Weird Milk)."),

                ("6. Gluttonium Flux Plumbing & Dubs Rimatomics", AccentPurple,
                    "• With Dubs Rimatomics installed: research 'Rimatomics' (537 RP) and open a Rimatomics Research Bench — 'Gluttonium Power' (Tier I) is available immediately!\n" +
                    "• Progress cleanly into 'Gluttonium Breeder' (Tier II, 13 slots, breeds Void-Gluttonium rods), 'Maw-Core Reactor' (Tier III, Anomaly, 21 slots), and 'Void-Gluttonium Sabot' (strictly requires Punisher Railgun + Gluttonium Breeder, craftable at Rimatomics Machining Table!).\n" +
                    "• Bolt a 1x1 Flux Siphon within 5.5 cells of any reactor core to route flux into Lead-Lined or Bioferrite conduits and cut ambient room radiation by 65%. Always connect an outdoor Emergency Exhaust Stack to any network with Accumulators!")
            };

            float totalH = 12f;
            float innerW = rect.width - 28f;
            Text.Font = GameFont.Tiny;
            float[] heights = new float[sections.Length];
            for (int i = 0; i < sections.Length; i++)
            {
                float textH = Text.CalcHeight(sections[i].body, innerW - 20f);
                heights[i] = textH + 38f;
                totalH += heights[i] + 10f;
            }

            Rect viewRect = new Rect(0f, 0f, rect.width - 16f, Mathf.Max(rect.height, totalH));
            Widgets.BeginScrollView(rect, ref guideScroll, viewRect);
            float y = 2f;
            for (int i = 0; i < sections.Length; i++)
            {
                Rect card = new Rect(0f, y, viewRect.width, heights[i]);
                Widgets.DrawBoxSolid(card, BgCard);
                GUI.color = sections[i].accent;
                Widgets.DrawBox(card, 1);
                Widgets.DrawBoxSolid(new Rect(card.x, card.y, 4f, card.height), sections[i].accent);

                Text.Font = GameFont.Small;
                Widgets.Label(new Rect(card.x + 12f, card.y + 6f, card.width - 24f, 22f), sections[i].title);
                GUI.color = new Color(0.86f, 0.88f, 0.90f);
                Text.Font = GameFont.Tiny;
                Widgets.Label(new Rect(card.x + 12f, card.y + 28f, card.width - 24f, heights[i] - 32f), sections[i].body);
                GUI.color = Color.white;
                y += heights[i] + 10f;
            }
            Widgets.EndScrollView();
            Text.Font = GameFont.Small;
        }

        private void DrawMiniBar(Rect r, string label, float fill, string rightText, Color color)
        {
            Widgets.DrawBoxSolid(r, new Color(0.06f, 0.07f, 0.08f, 0.95f));
            float fw = Mathf.Clamp01(fill) * r.width;
            if (fw > 1f)
                Widgets.DrawBoxSolid(new Rect(r.x, r.y, fw, r.height), new Color(color.r * 0.65f, color.g * 0.65f, color.b * 0.65f, 0.95f));
            GUI.color = Color.white;
            Widgets.Label(new Rect(r.x + 4f, r.y - 1f, r.width * 0.55f, r.height + 2f), label);
            Text.Anchor = TextAnchor.UpperRight;
            Widgets.Label(new Rect(r.x, r.y - 1f, r.width - 4f, r.height + 2f), rightText);
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private void DrawThrottleSlider(ref float y, Rect inner, string label, ref float val, float min, float max, Color tint)
        {
            GUI.color = TextMuted;
            Widgets.Label(new Rect(inner.x, y, 102f, 18f), label);
            GUI.color = tint;
            val = Widgets.HorizontalSlider(new Rect(inner.x + 104f, y + 2f, inner.width - 152f, 16f), val, min, max, middleAlignment: true);
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperRight;
            Widgets.Label(new Rect(inner.xMax - 44f, y, 44f, 18f), $"{val * 100f:F0}%");
            Text.Anchor = TextAnchor.UpperLeft;
            y += 19f;
        }
    }
}
