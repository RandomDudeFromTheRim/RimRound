
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;
using RimRound.Comps;
using RimRound.Utilities;

namespace RimRound.UI
{
    [StaticConstructorOnStartup]
	public class WeightGizmo : Gizmo
    {
		public WeightGizmo(FullnessAndDietStats_ThingComp comp) 
		{
			WGThingComp = comp;
			Order = -69.0f;
		}


		public override GizmoResult GizmoOnGUI(Vector2 topLeft, float maxWidth, GizmoRenderParms parms)
        {
			//Large Rectangle that contains the whole gizmo
			Rect rect = new Rect(topLeft.x, topLeft.y - (GlobalSettings.largeDietGizmo ? this.extraHeight : 0), this.GetWidth(maxWidth), this.OverrideHeight);
			Widgets.DrawWindowBackground(rect);

			//The highlighted rectangle if you hover over the main gizmo.
			Rect rect2 = rect.ContractedBy(6f);


			Text.Font = GameFont.Small;
			Text.Anchor = TextAnchor.UpperLeft;
			Rect titleRect = new Rect(rect2);
			titleRect.height = Text.LineHeight;
			Widgets.Label(titleRect, "RR_DietaryManagement".Translate());


			if (WGThingComp.DietMode != DietMode.Disabled && GlobalSettings.largeDietGizmo && WGThingComp.fullnessbar != null) 
			{
				Text.Font = GameFont.Tiny;
				Text.Anchor = TextAnchor.UpperLeft;
				Widgets.Label(
					new Rect
					{
						x = titleRect.x,
						y = titleRect.yMax + 1f,
						width = titleRect.width,
						height = titleRect.height
					},
					$"Fullness: {(WGThingComp.fullnessbar.CurrentFullnessAsPercentOfSoftLimit * 100):F0}% ({WGThingComp.CurrentFullness:F1}/{WGThingComp.SoftLimit:F1}L)");
			}


			float gapBetweenBars = 2f;
			if (WGThingComp.fullnessbar != null)
				WGThingComp.fullnessbar.DrawOnGUI(rect2, rect2.yMax - WeightGizmo_FullnessBar.BarHeight - gapBetweenBars, WGThingComp);

			if (WGThingComp.nutritionbar != null && WGThingComp.fullnessbar != null)
				WGThingComp.nutritionbar.DrawOnGUI(rect2, WGThingComp.fullnessbar.yPosition - WeightGizmo_NutritionBar.BarHeight - gapBetweenBars);

			float modeButtonSize = GlobalSettings.largeDietGizmo ? 30f : 22f;

			Rect modeButtonContainer = new Rect
			{
				x = rect2.x + rect2.width - modeButtonSize,
				y = rect2.y,
				width = modeButtonSize,
				height = modeButtonSize
			};

			GUI.DrawTexture(modeButtonContainer, modeHighlight);

			WeightGizmo_ModeButton.DrawResponseButton(
				modeButtonContainer,
                (Pawn)WGThingComp.parent, 
				false);


			float resetButtonWidth = 15;
			Rect resetButtonRect = new Rect
			{
				x = modeButtonContainer.x - resetButtonWidth,
				y = modeButtonContainer.y,
				width = resetButtonWidth,
				height = resetButtonWidth
			};

			if (Mouse.IsOver(resetButtonRect))
			{
				TooltipHandler.TipRegion(resetButtonRect, "RR_ResetDietSlidersTip".Translate());
			}

			if (Widgets.ButtonImageFitted(resetButtonRect, resetButtonIcon))
			{
				WGThingComp.fullnessbar?.ResetDietSettings();
				WGThingComp.nutritionbar?.ResetDietSettings();
			}

			return new GizmoResult(GizmoState.Clear);
		}



		//For sizing the main box
		private readonly float extraHeight = Text.LineHeight * 1.5f;

		public override float GetWidth(float maxWidth)
		{
			return 212f;
		}

		private float OverrideHeight
		{
			get
			{
				return 75f + (GlobalSettings.largeDietGizmo ? this.extraHeight : 0);
			}
		}


		FullnessAndDietStats_ThingComp WGThingComp;

		private static readonly Texture2D modeHighlight = SolidColorMaterials.NewSolidColorTexture(new Color(0.121f, 0.133f, 0.145f));
		private static readonly Texture2D resetButtonIcon = ContentFinder<Texture2D>.Get("UI/WeightGizmo/resetSymbol", true);

	}
}