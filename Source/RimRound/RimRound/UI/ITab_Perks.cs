using RimRound.Comps;
using RimRound.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Text;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.Sound;
using Resources = RimRound.Utilities.Resources;
using static RimRound.Utilities.Perks;

namespace RimRound.UI
{
    [StaticConstructorOnStartup]
    public class ITab_Perks : ITab
    {
        private enum PerkFilterMode : byte
        {
            All,
            Available,
            Unlocked,
            Paths
        }

        private const float OuterMargin = 10f;
        private const float HeaderHeight = 106f;
        private const float CardHeight = 104f;
        private const float CardGap = 6f;
        private const float IconSize = 54f;
        private const int Columns = 3;

        private static readonly Color CardBgNormal = new Color(0.16f, 0.17f, 0.20f, 0.85f);
        private static readonly Color CardBgAvailable = new Color(0.17f, 0.23f, 0.20f, 0.90f);
        private static readonly Color CardBgMaxed = new Color(0.24f, 0.22f, 0.14f, 0.90f);
        private static readonly Color CardBorderAvailable = new Color(0.40f, 0.72f, 0.45f, 0.9f);
        private static readonly Color CardBorderMaxed = new Color(0.88f, 0.72f, 0.28f, 0.9f);
        private static readonly Color CardBorderBlocked = new Color(0.32f, 0.32f, 0.36f, 0.6f);
        private static readonly Color BadgePointsReadyColor = new Color(0.35f, 0.85f, 0.45f);
        private static readonly Color MaxBadgeTextColor = new Color(1.0f, 0.84f, 0.30f);

        private Vector2 scrollbarPos = Vector2.zero;
        private float lastContentHeight = 420f;
        private int lastPawnThingId = -1;
        private PerkFilterMode filterMode = PerkFilterMode.All;

        public static Vector2 basePawnCardSize = new Vector2(520f, 540f);

        public ITab_Perks()
        {
            this.labelKey = "RR_PerkTabLabel";
        }

        public override bool IsVisible
        {
            get
            {
                Pawn pawn = PawnToShowInfoAbout;
                return GlobalSettings.showPerkTab
                    && pawn != null
                    && (pawn.Faction == Faction.OfPlayer || pawn.IsPrisonerOfColony)
                    && pawn.RaceProps.Humanlike
                    && RimRound.Utilities.HediffUtility.WeightHediff(pawn) != null;
            }
        }

        private Pawn PawnToShowInfoAbout
        {
            get
            {
                if (base.SelPawn != null)
                    return base.SelPawn;

                if (base.SelThing is Corpse corpse)
                    return corpse.InnerPawn;

                return null;
            }
        }

        protected override void UpdateSize()
        {
            base.UpdateSize();
            this.size = basePawnCardSize;
        }

        protected override void FillTab()
        {
            Pawn pawn = PawnToShowInfoAbout;
            if (pawn == null)
                return;

            if (pawn.thingIDNumber != lastPawnThingId)
            {
                lastPawnThingId = pawn.thingIDNumber;
                scrollbarPos = Vector2.zero;
            }

            FullnessAndDietStats_ThingComp fdsComp = pawn.TryGetComp<FullnessAndDietStats_ThingComp>();
            if (fdsComp == null)
                return;

            GameFont prevFont = Text.Font;
            TextAnchor prevAnchor = Text.Anchor;
            Color prevColor = GUI.color;

            try
            {
                Rect innerRect = new Rect(0f, 0f, size.x, size.y).ContractedBy(OuterMargin);
                Rect headerRect = new Rect(innerRect.x, innerRect.y, innerRect.width, HeaderHeight);
                DrawUpperSection(headerRect, pawn, fdsComp);

                Rect scrollOutRect = new Rect(
                    innerRect.x,
                    headerRect.yMax + 4f,
                    innerRect.width,
                    innerRect.yMax - (headerRect.yMax + 4f));

                float viewWidth = scrollOutRect.width - 16f;
                Rect scrollViewRect = new Rect(0f, 0f, viewWidth, Mathf.Max(scrollOutRect.height, lastContentHeight));

                Widgets.BeginScrollView(scrollOutRect, ref scrollbarPos, scrollViewRect, true);
                try
                {
                    lastContentHeight = DrawPerks(scrollViewRect, pawn, fdsComp);
                }
                finally
                {
                    Widgets.EndScrollView();
                }
            }
            finally
            {
                Text.Font = prevFont;
                Text.Anchor = prevAnchor;
                GUI.color = prevColor;
            }
        }

        private void DrawUpperSection(Rect headerRect, Pawn pawn, FullnessAndDietStats_ThingComp fdsComp)
        {
            // Row 1: Pawn Name + Level & Available Points
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            Rect nameRect = new Rect(headerRect.x, headerRect.y, headerRect.width * 0.45f, 24f);
            Widgets.Label(nameRect, $"{pawn.LabelShortCap} - {"RR_PerkTab_Title".Translate()}");

            Text.Anchor = TextAnchor.MiddleRight;
            Rect levelRect = new Rect(nameRect.xMax, headerRect.y, headerRect.width * 0.25f, 24f);
            Widgets.Label(levelRect, $"Lv. {fdsComp.perkLevels.currentLevel}");

            Rect pointsRect = new Rect(levelRect.xMax, headerRect.y, headerRect.width * 0.30f, 24f);
            GUI.color = fdsComp.perkLevels.availablePoints > 0 ? BadgePointsReadyColor : Color.white;
            Widgets.Label(pointsRect, $"{"RR_Perks_PointsAvailable".Translate()}: {fdsComp.perkLevels.availablePoints}");
            GUI.color = Color.white;

            // Row 2: Nutrition progress bar toward next perk point
            float barY = headerRect.y + 28f;
            float threshold = GlobalSettings.nutritionPerPerkLevel.threshold;
            float progress;
            string barText;

            if (threshold > 0.0001f)
            {
                float remainder = fdsComp.ConsumedNutrition % threshold;
                progress = Mathf.Clamp01(remainder / threshold);
                barText = $"{remainder:F1} / {threshold:F1} {"RR_Perks_NutritionUnit".Translate()} (Total: {fdsComp.ConsumedNutrition:F1})";
            }
            else
            {
                progress = 0f;
                barText = $"Total: {fdsComp.ConsumedNutrition:F1}";
            }

            Rect barRect = new Rect(headerRect.x, barY, headerRect.width, 22f);
            Widgets.FillableBar(barRect, progress, Resources.weightProgressBarTex, BaseContent.BlackTex, true);
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(barRect, barText);

            // Row 3: Filter pills (All / Available / Unlocked)
            float filterY = barRect.yMax + 8f;
            float pillWidth = (headerRect.width - 18f) / 4f;
            Text.Font = GameFont.Small;

            DrawFilterButton(new Rect(headerRect.x, filterY, pillWidth, 26f), "RR_Perks_FilterAll".Translate(), PerkFilterMode.All);
            DrawFilterButton(new Rect(headerRect.x + pillWidth + 6f, filterY, pillWidth, 26f), "RR_Perks_FilterAvailable".Translate(), PerkFilterMode.Available);
            DrawFilterButton(new Rect(headerRect.x + (pillWidth + 6f) * 2f, filterY, pillWidth, 26f), "RR_Perks_FilterUnlocked".Translate(), PerkFilterMode.Unlocked);

            DrawFilterButton(new Rect(headerRect.x + (pillWidth + 6f) * 3f, filterY, pillWidth, 26f), "Paths", PerkFilterMode.Paths);
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = new Color(1f, 1f, 1f, 0.25f);
            Widgets.DrawLineHorizontal(headerRect.x, headerRect.yMax - 2f, headerRect.width);
            GUI.color = Color.white;
        }

        private void DrawFilterButton(Rect rect, string label, PerkFilterMode mode)
        {
            bool selected = filterMode == mode;
            if (selected)
            {
                Widgets.DrawBoxSolid(rect, new Color(0.32f, 0.45f, 0.62f, 0.85f));
                Widgets.DrawBox(rect, 1);
            }

            if (Widgets.ButtonText(rect, label, !selected, true, true))
            {
                if (filterMode != mode)
                {
                    filterMode = mode;
                    scrollbarPos = Vector2.zero;
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera(null);
                }
            }
        }

        private float DrawPerks(Rect viewRect, Pawn pawn, FullnessAndDietStats_ThingComp fdsComp)
        {
            if (filterMode == PerkFilterMode.Paths)
                return DrawPaths(viewRect, pawn, fdsComp);

            float curY = 4f;
            int visibleCount = 0;

            curY = DrawTierSection("RR_Basic_Perks_Title".Translate(), Perks.basicPerks, viewRect, curY, pawn, fdsComp, ref visibleCount);
            curY = DrawTierSection("RR_Advanced_Perks_Title".Translate(), Perks.advancedPerks, viewRect, curY, pawn, fdsComp, ref visibleCount);
            curY = DrawTierSection("RR_Elite_Perks_Title".Translate(), Perks.elitePerks, viewRect, curY, pawn, fdsComp, ref visibleCount);
            curY = DrawTierSection("RR_Ultimate_Perks_Title".Translate(), Perks.ultimatePerks, viewRect, curY, pawn, fdsComp, ref visibleCount);

            if (Perks.abilities != null && Perks.abilities.Count > 0)
                curY = DrawTierSection("RR_Abilities_Title".Translate(), Perks.abilities, viewRect, curY, pawn, fdsComp, ref visibleCount);

            if (visibleCount == 0)
            {
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = Color.gray;
                Widgets.Label(new Rect(viewRect.x, curY + 24f, viewRect.width, 32f), "RR_Perks_NoneMatchFilter".Translate());
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
                curY += 80f;
            }

            return curY + 8f;
        }

        private float DrawTierSection(
            string tierTitle,
            List<Perk> sourcePerks,
            Rect viewRect,
            float curY,
            Pawn pawn,
            FullnessAndDietStats_ThingComp fdsComp,
            ref int totalVisibleCount)
        {
            if (sourcePerks == null || sourcePerks.Count == 0)
                return curY;

            List<Perk> visiblePerks = new List<Perk>(sourcePerks.Count);
            for (int i = 0; i < sourcePerks.Count; i++)
            {
                Perk perk = sourcePerks[i];
                if (!(perk.showPerkInMenu is null || perk.showPerkInMenu(fdsComp) || GlobalSettings.showAllPerks))
                    continue;

                int currentLevel = fdsComp.GetPerkLevel(perk.perkName);
                if (filterMode == PerkFilterMode.Unlocked && currentLevel <= 0)
                    continue;

                if (filterMode == PerkFilterMode.Available)
                {
                    SuccessReport report = perk.eligibilityValidator(fdsComp, perk);
                    if (!report)
                        continue;
                }

                visiblePerks.Add(perk);
            }

            if (visiblePerks.Count == 0)
                return curY;

            totalVisibleCount += visiblePerks.Count;

            // Section heading
            Text.Font = GameFont.Medium;
            Text.Anchor = TextAnchor.MiddleLeft;
            Rect headerRect = new Rect(viewRect.x, curY, viewRect.width, 28f);
            Widgets.Label(headerRect, tierTitle.Truncate(viewRect.width));
            GUI.color = new Color(1f, 1f, 1f, 0.30f);
            Widgets.DrawLineHorizontal(viewRect.x, headerRect.yMax + 1f, viewRect.width);
            GUI.color = Color.white;
            curY = headerRect.yMax + 8f;

            float cardWidth = (viewRect.width - CardGap * (Columns - 1)) / Columns;

            for (int i = 0; i < visiblePerks.Count; i++)
            {
                int col = i % Columns;
                int row = i / Columns;
                Rect cardRect = new Rect(
                    viewRect.x + col * (cardWidth + CardGap),
                    curY + row * (CardHeight + CardGap),
                    cardWidth,
                    CardHeight);

                DrawSinglePerkCard(visiblePerks[i], cardRect, pawn, fdsComp);
            }

            int totalRows = Mathf.CeilToInt(visiblePerks.Count / (float)Columns);
            return curY + totalRows * (CardHeight + CardGap) + 10f;
        }

        private static readonly List<Perk> AllPerks = basicPerks.Concat(advancedPerks)
            .Concat(elitePerks).Concat(ultimatePerks).Concat(abilities).ToList();

        private float DrawPaths(Rect view, Pawn pawn, FullnessAndDietStats_ThingComp comp)
        {
            int complete = AscensionRequirements.Count(p => comp.GetPerkLevel(p.perkName) >= p.numberOfLevels);
            float y = 4f;
            float width = (view.width - 32f) / 3f;
            Rect Card(int col, float top) => new Rect(col * (width + 16f), top, width, CardHeight);
            void Heading(string label)
            {
                Text.Anchor = TextAnchor.MiddleLeft;
                Text.Font = GameFont.Small;
                GUI.color = MaxBadgeTextColor;
                Widgets.Label(new Rect(0f, y, view.width, 25f), label);
                GUI.color = Color.white;
                y += 31f;
            }

            Heading($"Ascension  •  {complete} / {AscensionRequirements.Count} required perks mastered");
            Widgets.DrawBoxSolid(new Rect(0f, y, view.width, 3f), CardBorderBlocked);
            Widgets.DrawBoxSolid(new Rect(0f, y, view.width * complete / AscensionRequirements.Count, 3f), MaxBadgeTextColor);
            y += 14f;
            var visible = AllPerks.Where(p => p.showPerkInMenu == null || p.showPerkInMenu(comp) || GlobalSettings.showAllPerks).ToList();
            var children = visible.Where(p => Prerequisites.ContainsKey(p.perkName))
                .ToLookup(p => Prerequisites[p.perkName].parent);

            float Branch(Perk perk, int col, float top)
            {
                Rect card = Card(col, top);
                float bottom = card.yMax;
                float childTop = top;
                foreach (Perk child in children[perk.perkName])
                {
                    Rect next = Card(col + 1, childTop);
                    Color color = comp.GetPerkLevel(perk.perkName) >= Prerequisites[child.perkName].level
                        ? BadgePointsReadyColor : CardBorderBlocked;
                    Widgets.DrawBoxSolid(new Rect(card.xMax, card.center.y, 8f, 2f), color);
                    Widgets.DrawBoxSolid(new Rect(card.xMax + 7f, card.center.y, 2f, next.center.y - card.center.y + 2f), color);
                    Widgets.DrawBoxSolid(new Rect(card.xMax + 8f, next.center.y, 8f, 2f), color);
                    bottom = Branch(child, col + 1, childTop);
                    childTop = bottom + CardGap;
                }
                DrawSinglePerkCard(perk, card, pawn, comp);
                return bottom;
            }

            foreach (Perk root in AscensionRequirements)
                if (children.Contains(root.perkName) && !Prerequisites.ContainsKey(root.perkName))
                    y = Branch(root, 0, y) + 10f;

            void Grid(IEnumerable<Perk> perks)
            {
                int index = 0;
                foreach (var perk in perks)
                {
                    DrawSinglePerkCard(perk, Card(index % Columns, y + index / Columns * (CardHeight + CardGap)), pawn, comp);
                    index++;
                }
                y += ((index + Columns - 1) / Columns) * (CardHeight + CardGap) + 6f;
            }

            Grid(AscensionRequirements.Where(p => !children.Contains(p.perkName) && !Prerequisites.ContainsKey(p.perkName)));
            Heading("Final unlocks  •  Ascension ends the game");
            y = Branch(ultimatePerks.First(p => p.perkName == "RR_Even_Further_Beyond_Title"), 0, y) + 12f;
            Heading("Optional perks and abilities");
            Grid(visible.Where(p => !AscensionRequirements.Contains(p) && !Prerequisites.ContainsKey(p.perkName)
                && p.perkName != "RR_Even_Further_Beyond_Title"));
            return y;
        }

        private static string NextRankPreview(FullnessAndDietStats_ThingComp comp, string key)
        {
            switch (key)
            {
                case "RR_Digestion_Beyond_Question_Title":
                case "RR_GigaGurgling_Title":
                case "RR_TitaniumStomach_Title":
                    return $"Digestion   {comp.DigestionRate * 2500f:F2} → {comp.CalculateDigestionRate(key) * 2500f:F2} L/h";
                case "RR_BlackHole_Title":
                case "RR_OneMoreBite_Title":
                case "RR_LimitBreak_Title":
                    return $"Hard limit   {comp.HardLimit:F2} → {comp.CalculateHardLimit(key):F2} L";
                case "RR_WellFedProtection_Title":
                    float now = AI.StatPart_IncomingDamageFactor.GetWellFedReduction(comp);
                    float next = AI.StatPart_IncomingDamageFactor.GetWellFedReduction(comp, 1);
                    return $"Damage reduction at current fullness   {now:P1} → {next:P1}";
                case "RR_DigestiveHealing_Title":
                    float healing = AI.StatPart_InjuryHealingFactor.GetDigestiveHealingBonus(comp);
                    float upgraded = AI.StatPart_InjuryHealingFactor.GetDigestiveHealingBonus(comp, 1);
                    return $"Current healing bonus   {healing:P1} → {upgraded:P1}";
                default:
                    return null;
            }
        }

        private void DrawSinglePerkCard(Perk perk, Rect cardRect, Pawn pawn, FullnessAndDietStats_ThingComp comp)
        {
            int currentLevel = comp.GetPerkLevel(perk.perkName);
            bool isMaxed = currentLevel >= perk.numberOfLevels && perk.numberOfLevels < 999;
            SuccessReport eligibility = perk.eligibilityValidator(comp, perk);
            bool canPurchase = (pawn.Faction == Faction.OfPlayer || Prefs.DevMode) && eligibility;

            Color bgColor = isMaxed ? CardBgMaxed : (canPurchase ? CardBgAvailable : CardBgNormal);
            Color borderColor = isMaxed ? CardBorderMaxed : (canPurchase ? CardBorderAvailable : CardBorderBlocked);

            Widgets.DrawBoxSolid(cardRect, bgColor);
            if (Mouse.IsOver(cardRect))
                Widgets.DrawHighlight(cardRect);

            GUI.color = borderColor;
            Widgets.DrawBox(cardRect, 1);
            GUI.color = Color.white;

            // Top title
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            Rect titleRect = new Rect(cardRect.x + 4f, cardRect.y + 3f, cardRect.width - 8f, 22f);
            string translatedTitle = perk.perkName.Translate();
            Widgets.Label(titleRect, translatedTitle.Truncate(titleRect.width));

            // Centered icon
            Rect iconRect = new Rect(
                cardRect.x + (cardRect.width - IconSize) * 0.5f,
                titleRect.yMax + 2f,
                IconSize,
                IconSize);

            if (!eligibility && !isMaxed)
                GUI.color = new Color(0.55f, 0.55f, 0.55f, 0.85f);
            GUI.DrawTexture(iconRect, perk.perkIcon);
            GUI.color = Color.white;

            if (!eligibility && !isMaxed)
            {
                Rect lockBadgeRect = new Rect(iconRect.xMax - 18f, iconRect.y, 18f, 18f);
                GUI.DrawTexture(lockBadgeRect, Perks.blockedTexture);
            }

            // Bottom level & cost row
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            Rect levelRect = new Rect(cardRect.x + 6f, cardRect.yMax - 20f, cardRect.width * 0.55f, 18f);
            if (isMaxed)
            {
                GUI.color = MaxBadgeTextColor;
                Widgets.Label(levelRect, $"MAX ({currentLevel})");
            }
            else
            {
                Widgets.Label(levelRect, $"{currentLevel}/{perk.numberOfLevels}");
            }
            GUI.color = Color.white;

            Text.Anchor = TextAnchor.MiddleRight;
            Rect costRect = new Rect(cardRect.x + cardRect.width * 0.45f, cardRect.yMax - 20f, cardRect.width * 0.55f - 6f, 18f);
            if (!isMaxed)
            {
                GUI.color = comp.perkLevels.availablePoints >= perk.cost ? BadgePointsReadyColor : Color.gray;
                Widgets.Label(costRect, $"{perk.cost}pt");
                GUI.color = Color.white;
            }

            Text.Anchor = TextAnchor.UpperLeft;

            TooltipHandler.TipRegion(cardRect, () =>
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine(translatedTitle);
                if (!isMaxed)
                {
                    string preview = NextRankPreview(comp, perk.perkName);
                    if (preview != null)
                        sb.AppendLine(preview.Colorize(BadgePointsReadyColor));
                }
                if (!eligibility)
                {
                    sb.AppendLine();
                    sb.AppendLine(eligibility.reason.ToUpperInvariant());
                }

                if (pawn.Faction != Faction.OfPlayer && !Prefs.DevMode)
                {
                    sb.AppendLine();
                    sb.AppendLine("RR_Perks_ReadOnlyNonColonist".Translate());
                }

                sb.AppendLine();
                sb.AppendLine(perk.description.Translate(pawn));
                sb.AppendLine();
                sb.AppendLine($"{"RR_Perks_CostPerLevel".Translate()}: {perk.cost}");
                sb.AppendLine($"{"RR_Perks_CurrentLevel".Translate()}: {currentLevel}/{perk.numberOfLevels}");
                return sb.ToString().TrimEnd();
            }, GenText.StableStringHash("RR_Perk_" + perk.perkName) ^ pawn.thingIDNumber);

            MouseoverSounds.DoRegion(cardRect);
            if (Widgets.ButtonInvisible(cardRect, true))
            {
                if (canPurchase)
                {
                    SoundDefOf.Click.PlayOneShotOnCamera(null);
                    perk.onClickEvent?.Invoke(comp, perk);
                }
                else
                {
                    SoundDefOf.Designate_Failed.PlayOneShotOnCamera(null);
                }
            }
        }
    }
}
