using RimRound.Comps;
using RimRound.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using Verse;
using Verse.Sound;
using HediffUtility = RimRound.Utilities.HediffUtility;
using Resources = RimRound.Utilities.Resources;

namespace RimRound.UI
{
    /// <summary>
    /// "Physique &amp; Diet" inspector tab: weight/stage readout, stomach and diet stats,
    /// quick toggles, and the flavour description for the pawn's current size.
    /// </summary>
    internal class ITab_CharacterDesc : ITab
    {
        private const float Margin = 10f;
        private const float RowHeight = 22f;

        private Vector2 scrollbarPos = Vector2.zero;
        private int lastPawnThingId = -1;
        private string cachedDescription;
        private int cachedDescriptionStage = int.MinValue;

        public static Vector2 basePawnCardSize = new Vector2(500f, 540f);

        public ITab_CharacterDesc()
        {
            this.labelKey = "RR_CharDescLabel";
        }

        public override bool IsVisible
        {
            get
            {
                Pawn pawn = PawnToShowInfoAbout;
                return GlobalSettings.showDescriptionTab
                    && pawn != null
                    && (pawn.Faction == Faction.OfPlayer || pawn.IsPrisonerOfColony)
                    && pawn.RaceProps.Humanlike
                    && RimRound.Utilities.HediffUtility.WeightHediff(pawn) != null;
            }
        }

        protected override void UpdateSize()
        {
            base.UpdateSize();
            this.size = basePawnCardSize;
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

        protected override void FillTab()
        {
            Pawn pawn = PawnToShowInfoAbout;
            if (pawn == null)
                return;

            Hediff weight = pawn.WeightHediff();
            if (weight == null)
                return;

            if (pawn.thingIDNumber != lastPawnThingId)
            {
                lastPawnThingId = pawn.thingIDNumber;
                scrollbarPos = Vector2.zero;
                cachedDescription = null;
            }

            GameFont prevFont = Text.Font;
            TextAnchor prevAnchor = Text.Anchor;
            Color prevColor = GUI.color;
            try
            {
                Rect inner = new Rect(0f, 0f, size.x, size.y).ContractedBy(Margin);
                float curY = inner.y;

                // Title (already translated by GetTitleForTab)
                Text.Font = GameFont.Medium;
                Text.Anchor = TextAnchor.MiddleLeft;
                Rect titleRect = new Rect(inner.x, curY, inner.width, 32f);
                Widgets.Label(titleRect, GetTitleForTab(pawn, weight.Severity).Truncate(titleRect.width));
                curY = titleRect.yMax + 2f;

                // Weight readout + progress to next stage
                Text.Font = GameFont.Small;
                curY = DrawWeightSection(new Rect(inner.x, curY, inner.width, 0f), pawn, weight);

                // Stomach & diet card
                FullnessAndDietStats_ThingComp fds = pawn.TryGetComp<FullnessAndDietStats_ThingComp>();
                if (fds != null)
                    curY = DrawDietSection(new Rect(inner.x, curY + 6f, inner.width, 0f), pawn, fds);

                // Quick toggles
                curY = DrawQuickToggles(new Rect(inner.x, curY + 6f, inner.width, 0f), pawn);

                GUI.color = new Color(1f, 1f, 1f, 0.25f);
                Widgets.DrawLineHorizontal(inner.x, curY + 4f, inner.width);
                GUI.color = Color.white;
                curY += 10f;

                // Flavour description (cached by weight stage)
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.UpperLeft;
                int stage = weight.CurStageIndex;
                if (cachedDescription == null || stage != cachedDescriptionStage)
                {
                    cachedDescription = GetTextDescriptionFor(pawn, weight.Severity);
                    cachedDescriptionStage = stage;
                }
                Rect descRect = new Rect(inner.x, curY, inner.width, inner.yMax - curY);
                if (descRect.height > 30f)
                    Widgets.LabelScrollable(descRect, cachedDescription, ref scrollbarPos);
            }
            finally
            {
                Text.Font = prevFont;
                Text.Anchor = prevAnchor;
                GUI.color = prevColor;
            }
        }

        private float DrawWeightSection(Rect rect, Pawn pawn, Hediff weight)
        {
            float curY = rect.y;
            float kilos = HediffUtility.SeverityToKilosWithBaseWeight(weight.Severity);
            string weightText = GlobalSettings.usePoundsWherePossible
                ? $"{kilos * 2.20462f:N1} lb"
                : $"{kilos:N1} kg";

            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(new Rect(rect.x, curY, rect.width * 0.5f, RowHeight), $"{"RR_Phys_Weight".Translate()}: {weightText}");
            Text.Anchor = TextAnchor.MiddleRight;
            Widgets.Label(new Rect(rect.x + rect.width * 0.5f, curY, rect.width * 0.5f, RowHeight), weight.LabelCap);
            curY += RowHeight;

            float progress = Mathf.Clamp01(HediffUtility.ProgressToNextWeightStage(pawn));
            Rect barRect = new Rect(rect.x, curY + 2f, rect.width, 16f);
            Widgets.FillableBar(barRect, progress, Resources.weightProgressBarTex, BaseContent.BlackTex, true);
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(barRect, $"{"RR_Phys_NextStage".Translate()}: {progress.ToStringPercent()}");
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            return barRect.yMax + 2f;
        }

        private float DrawDietSection(Rect rect, Pawn pawn, FullnessAndDietStats_ThingComp fds)
        {
            float curY = rect.y;
            Text.Anchor = TextAnchor.MiddleLeft;

            float hard = fds.HardLimit;
            float soft = fds.SoftLimit;
            float cur = fds.CurrentFullness;
            float pct = hard > 0.0001f ? Mathf.Clamp01(cur / hard) : 0f;

            Rect fullnessBar = new Rect(rect.x, curY, rect.width, 18f);
            Widgets.FillableBar(fullnessBar, pct, Resources.weightProgressBarTex2, BaseContent.BlackTex, true);
            if (hard > 0.0001f)
            {
                // soft-limit marker
                float softX = fullnessBar.x + fullnessBar.width * Mathf.Clamp01(soft / hard);
                GUI.color = new Color(1f, 0.55f, 0.2f);
                Widgets.DrawLineVertical(softX, fullnessBar.y, fullnessBar.height);
                GUI.color = Color.white;
            }
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = Color.black;
            Widgets.Label(fullnessBar, $"{"RR_Phys_Fullness".Translate()}: {cur:F2}L / {soft:F2}L ({"RR_Phys_Soft".Translate()}) / {hard:F2}L ({"RR_Phys_Hard".Translate()})");
            GUI.color = Color.white;
            TooltipHandler.TipRegion(fullnessBar, "RR_Phys_FullnessTip".Translate());
            curY = fullnessBar.yMax + 4f;

            Text.Font = GameFont.Small;
            float colW = rect.width / 2f;
            DrawStatRow(new Rect(rect.x, curY, colW, RowHeight), "RR_Phys_Digestion".Translate(), $"{fds.DigestionRate:F3} L/h");
            DrawStatRow(new Rect(rect.x + colW, curY, colW, RowHeight), "RR_Phys_DietMode".Translate(), fds.DietMode.ToString(), "DietMode_Tip".Translate());
            curY += RowHeight;
            DrawStatRow(new Rect(rect.x, curY, colW, RowHeight), "RR_Phys_GainMult".Translate(), $"x{fds.WeightGainMultiplier:F2}");
            DrawStatRow(new Rect(rect.x + colW, curY, colW, RowHeight), "RR_Phys_LossMult".Translate(), $"x{fds.WeightLossMultiplier:F2}");
            curY += RowHeight;

            WeightOpinion opinion = WeightOpinionUtility.DisplayedOpinion(pawn);
            DrawStatRow(new Rect(rect.x, curY, colW, RowHeight), "RR_Phys_Opinion".Translate(), opinion == WeightOpinion.None ? "-" : opinion.ToString());
            DrawStatRow(new Rect(rect.x + colW, curY, colW, RowHeight), "RR_Phys_PerkLevel".Translate(), $"{fds.perkLevels.currentLevel} ({fds.perkLevels.availablePoints} pt)");
            curY += RowHeight;

            Text.Anchor = TextAnchor.UpperLeft;
            return curY;
        }

        private static void DrawStatRow(Rect rect, string label, string value, string tip = null)
        {
            Rect r = rect.ContractedBy(2f, 0f);
            if (Mouse.IsOver(r))
                Widgets.DrawHighlight(r);
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = new Color(0.75f, 0.75f, 0.75f);
            Widgets.Label(r, label);
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.MiddleRight;
            Widgets.Label(r, value);
            Text.Anchor = TextAnchor.MiddleLeft;
            if (!tip.NullOrEmpty())
                TooltipHandler.TipRegion(r, tip);
        }

        private float DrawQuickToggles(Rect rect, Pawn pawn)
        {
            bool canControl = pawn.Faction == Faction.OfPlayer || pawn.IsPrisonerOfColony || Prefs.DevMode;
            float curY = rect.y;
            float btnW = (rect.width - 8f) / 3f;

            HideCovers_ThingComp hide = pawn.TryGetComp<HideCovers_ThingComp>();
            SleepingPosition_ThingComp sleep = pawn.TryGetComp<SleepingPosition_ThingComp>();
            PawnBodyType_ThingComp body = pawn.TryGetComp<PawnBodyType_ThingComp>();

            Rect r1 = new Rect(rect.x, curY, btnW, 26f);
            Rect r2 = new Rect(r1.xMax + 4f, curY, btnW, 26f);
            Rect r3 = new Rect(r2.xMax + 4f, curY, btnW, 26f);

            if (hide != null)
            {
                string lbl = hide.HideCovers ? "RR_Phys_CoversHidden".Translate() : "RR_Phys_CoversShown".Translate();
                if (Widgets.ButtonText(r1, lbl, true, true, canControl))
                {
                    hide.HideCovers = !hide.HideCovers;
                    SoundDefOf.Click.PlayOneShotOnCamera(null);
                }
            }

            if (sleep != null)
            {
                if (Widgets.ButtonText(r2, $"{"RR_Phys_SleepPos".Translate()} {sleep.sleepIndex + 1}/4", true, true, canControl))
                {
                    sleep.sleepIndex = (sleep.sleepIndex + 1) % 4;
                    var bedComp = pawn.GetComp<MakeBlobIntoBed_ThingComp>();
                    if (bedComp != null)
                    {
                        bedComp.IsBed = false;
                        bedComp.ResetBed();
                    }
                    SoundDefOf.Click.PlayOneShotOnCamera(null);
                }
            }

            if (body != null)
            {
                string state;
                if (body.PersonallyExempt)
                    state = "RR_Phys_ExemptPersonal".Translate();
                else if (body.CategoricallyExempt)
                    state = "RR_Phys_ExemptCategory".Translate();
                else
                    state = "RR_Phys_DynamicBody".Translate();

                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.DrawBoxSolid(r3, new Color(0.15f, 0.15f, 0.17f, 0.8f));
                Widgets.Label(r3, state.Truncate(r3.width - 4f));
                string reason = body.PersonallyExempt ? body.PersonallyExempt.reason : (body.CategoricallyExempt ? body.CategoricallyExempt.reason : null);
                if (!reason.NullOrEmpty())
                    TooltipHandler.TipRegion(r3, reason);
                Text.Anchor = TextAnchor.UpperLeft;
            }

            return curY + 28f;
        }

        string GetTitleForTab(Pawn pawn, float weightSeverity)
        {
            float weightReqMultiplier = RacialBodyTypeInfoUtility.GetBodyTypeWeightRequirementMultiplier(pawn);
            string name = pawn.Name?.ToStringShort ?? pawn.LabelShort;

            if (weightSeverity >= descriptionTitles.Last().Key * weightReqMultiplier)
                return descriptionTitles.Last().Value.Translate(name);

            foreach (KeyValuePair<float, string> keyValuePair in descriptionTitles)
            {
                if (weightSeverity < keyValuePair.Key * weightReqMultiplier)
                    return keyValuePair.Value.Translate(name);
            }

            return pawn.LabelShortCap;
        }

        string GetTextDescriptionFor(Pawn pawn, float weightSeverity)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(GetWeightDescriptionFor(pawn, weightSeverity));
            string race = GetRaceTidbits(pawn, weightSeverity);
            if (!race.NullOrEmpty())
            {
                sb.Append("\n\n");
                sb.Append(race);
            }
            return sb.ToString();
        }

        private static string LookupDescription(Dictionary<float, string> table, float severity, float mult, string name)
        {
            if (severity >= table.Last().Key * mult)
                return table.Last().Value.Translate(name);

            foreach (KeyValuePair<float, string> kv in table)
            {
                if (severity < kv.Key * mult)
                    return kv.Value.Translate(name);
            }
            return "";
        }

        private string GetWeightDescriptionFor(Pawn pawn, float weightSeverity)
        {
            float mult = RacialBodyTypeInfoUtility.GetBodyTypeWeightRequirementMultiplier(pawn);
            string name = pawn.Name?.ToStringShort ?? pawn.LabelShort;
            var table = (pawn.gender == Gender.Male) ? maleBodyTypeDescriptions : femaleBodyTypeDescriptions;
            return LookupDescription(table, weightSeverity, mult, name);
        }

        private string GetRaceTidbits(Pawn pawn, float weightSeverity)
        {
            if (!pawn.def.defName.Contains("Ratkin"))
                return "";
            float mult = RacialBodyTypeInfoUtility.GetBodyTypeWeightRequirementMultiplier(pawn);
            string name = pawn.Name?.ToStringShort ?? pawn.LabelShort;
            return LookupDescription(ratkinExtraDescriptions, weightSeverity, mult, name);
        }

		//Max severity value, description key
		static Dictionary<float, string> femaleBodyTypeDescriptions = new Dictionary<float, string>() 
		{							   
				{  0.005f, "RR_Desc_F_Emaciated"          },
				{  0.015f, "RR_Desc_F_Thin"          },
				{  0.035f, "RR_Desc_F_Female"        },
				{  0.050f, "RR_Desc_F_Thick"         },
				{  0.065f, "RR_Desc_F_Chonky"        },
				{  0.090f, "RR_Desc_F_Chubby"        },
				{  0.120f, "RR_Desc_F_Corpulent"     },
				{  0.155f, "RR_Desc_F_Fat"           },
				{  0.200f, "RR_Desc_F_Obese"         },
				{  0.280f, "RR_Desc_F_MorbidlyObese" },
				{  0.350f, "RR_Desc_F_Lardy"         },
				{  0.430f, "RR_Desc_F_Lardy2"        },
				{  0.660f, "RR_Desc_F_Enormous"      },
				{  0.965f, "RR_Desc_F_Gigantic"      },
				{  1.410f, "RR_Desc_F_Titanic"       },
				{  1.860f, "RR_Desc_F_G1"            },																   	
				{  2.460f, "RR_Desc_F_G2"            },
				{  2.960f, "RR_Desc_F_G2"            },
				{  3.960f, "RR_Desc_F_G2"            },
				{  4.960f, "RR_Desc_F_G5"            },
				{  6.460f, "RR_Desc_F_G5"            },
				{  7.960f, "RR_Desc_F_G5"            },
				{  9.960f, "RR_Desc_F_G5"            },
				{  14.46f, "RR_Desc_F_G9"            },
				{  42.4f  , "RR_Desc_F_G11"          },
				{  116.6f  , "RR_Desc_F_G12"         },
				{  411f  , "RR_Desc_F_G14"           },
				{  999.999f  , "RR_Desc_F_G17"       },
				{  1000000f  , "RR_Desc_F_G20"       },
		};

		static Dictionary<float, string> maleBodyTypeDescriptions = new Dictionary<float, string>()
		{
				{  0.015f, "RR_Desc_M_Thin"          },
				{  0.035f, "RR_Desc_M_Male"          },
				{  0.050f, "RR_Desc_M_Thick"         },
				{  0.065f, "RR_Desc_M_Chonky"        },
				{  0.090f, "RR_Desc_M_Chubby"        },
				{  0.120f, "RR_Desc_M_Corpulent"     },
				{  0.155f, "RR_Desc_M_Fat"           },
				{  0.200f, "RR_Desc_M_Obese"         },
				{  0.280f, "RR_Desc_M_MorbidlyObese" },
				{  0.430f, "RR_Desc_M_Lardy"         },
				{  0.660f, "RR_Desc_M_Enormous"      },
				{  0.965f, "RR_Desc_M_Gigantic"      },
				{  1.410f, "RR_Desc_M_Titanic"       },
				{  1.860f, "RR_Desc_M_G1"            },
				{  2.460f, "RR_Desc_M_G2"            },
				{  2.960f, "RR_Desc_M_G2"            },
				{  3.960f, "RR_Desc_M_G2"            },
				{  4.960f, "RR_Desc_M_G5"            },
				{  6.460f, "RR_Desc_M_G5"            },
				{  7.960f, "RR_Desc_M_G5"            },
				{  9.960f, "RR_Desc_M_G5"            },
				{  14.46f, "RR_Desc_M_G9"            },
				{  100f  , "RR_Desc_M_G9"            },
		};

		static Dictionary<float, string> descriptionTitles = new Dictionary<float, string>()
		{
				{  0.005f, "RR_DescTitle_Emaciated"     },
				{  0.015f, "RR_DescTitle_Thin"          },
				{  0.035f, "RR_DescTitle_Female_Male"   },
				{  0.050f, "RR_DescTitle_Thick"         },
				{  0.065f, "RR_DescTitle_Chonky"        },
				{  0.090f, "RR_DescTitle_Chubby"        },
				{  0.120f, "RR_DescTitle_Corpulent"     },
				{  0.155f, "RR_DescTitle_Fat"           },
				{  0.200f, "RR_DescTitle_Obese"         },
				{  0.280f, "RR_DescTitle_MorbidlyObese" },
				{  0.350f, "RR_DescTitle_Lardy"         },
				{  0.430f, "RR_DescTitle_Lardy2"        },
				{  0.660f, "RR_DescTitle_Enormous"      },
				{  0.965f, "RR_DescTitle_Gigantic"      },
				{  1.410f, "RR_DescTitle_Titanic"       },
				{  1.860f, "RR_DescTitle_G1"            },
				{  2.460f, "RR_DescTitle_G2"            },
				{  2.960f, "RR_DescTitle_G2"            },
				{  3.960f, "RR_DescTitle_G2"            },
				{  4.960f, "RR_DescTitle_G5"            },
				{  6.460f, "RR_DescTitle_G5"            },
				{  7.960f, "RR_DescTitle_G5"            },
				{  9.960f, "RR_DescTitle_G5"            },
				{  14.46f, "RR_DescTitle_G9"            },
				{  42.4f  , "RR_DescTitle_G11"          },
				{  116.6f  , "RR_DescTitle_G12"         },
				{  411f  , "RR_DescTitle_G14"           },
				{  999.999f  , "RR_DescTitle_G17"       },
				{  1000000f  , "RR_DescTitle_G20"       },
		};

		static Dictionary<float, string> ratkinExtraDescriptions = new Dictionary<float, string>()
		{
				{  0.005f, "RR_Desc_F_Ratkin_Emaciated"     },
				{  0.015f, "RR_Desc_F_Ratkin_Thin"          },
				{  0.035f, "RR_Desc_F_Ratkin_Female"        },
				{  0.050f, "RR_Desc_F_Ratkin_Thick"         },
				{  0.065f, "RR_Desc_F_Ratkin_Chonky"        },
				{  0.090f, "RR_Desc_F_Ratkin_Chubby"        },
				{  0.120f, "RR_Desc_F_Ratkin_Corpulent"     },
				{  0.155f, "RR_Desc_F_Ratkin_Fat"           },
				{  0.200f, "RR_Desc_F_Ratkin_Obese"         },
				{  0.280f, "RR_Desc_F_Ratkin_MorbidlyObese" },
				{  0.350f, "RR_Desc_F_Ratkin_Lardy"         },
				{  0.430f, "RR_Desc_F_Ratkin_Lardy2"        },
				{  0.660f, "RR_Desc_F_Ratkin_Enormous"      },
				{  0.965f, "RR_Desc_F_Ratkin_Gigantic"      },
				{  1.410f, "RR_Desc_F_Ratkin_Titanic"       },
				{  1.860f, "RR_Desc_F_Ratkin_G1"            },
				{  2.460f, "RR_Desc_F_Ratkin_G2"            },
				{  2.960f, "RR_Desc_F_Ratkin_G2"            },
				{  3.960f, "RR_Desc_F_Ratkin_G2"            },
				{  4.960f, "RR_Desc_F_Ratkin_G5"            },
				{  6.460f, "RR_Desc_F_Ratkin_G5"            },
				{  7.960f, "RR_Desc_F_Ratkin_G5"            },
				{  9.960f, "RR_Desc_F_Ratkin_G5"            },
				{  14.46f, "RR_Desc_F_Ratkin_G9"            },
				{  100f  , "RR_Desc_F_Ratkin_G9"            },
		};
    }
}
