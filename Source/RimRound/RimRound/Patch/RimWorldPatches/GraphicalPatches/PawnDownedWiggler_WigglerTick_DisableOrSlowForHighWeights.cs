using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using System.Reflection;
using RimWorld;
using Verse;
using HarmonyLib;
using RimRound.Utilities;

namespace RimRound.Patch
{
	[HarmonyPatch(typeof(PawnDownedWiggler))]
	[HarmonyPatch("ProcessPostTickVisuals")]
	public class PawnDownedWiggler_WigglerTick_DisableOrSlowForHighWeights
    {
		public static bool Prefix(PawnDownedWiggler __instance, Pawn ___pawn, int ticksPassed, int ___wiggleOffset) 
        {
			if (___pawn?.RaceProps?.Humanlike != true || !___pawn.Downed || !___pawn.Spawned || ___pawn.InBed())
				return true;

			BodyTypeInfo? bodyTypeInfo = RacialBodyTypeInfoUtility.GetRacialBodyTypeInfo(___pawn);
			if (bodyTypeInfo is null)
				return true;

			float wiggleSpeedFactor = bodyTypeInfo.AsNonNullable().wiggleSpeed;

			__instance.ticksToIncapIcon -= ticksPassed;
			if (__instance.ticksToIncapIcon <= 0)
			{
				__instance.ticksToIncapIcon = 200 + __instance.ticksToIncapIcon;
				if (__instance.ticksToIncapIcon <= 0)
					__instance.ticksToIncapIcon = 200;
				if (HealthAIUtility.WantsToBeRescued(___pawn))
					FleckMaker.ThrowMetaIcon(___pawn.Position, ___pawn.Map, FleckDefOf.IncapIcon);
			}

			if (ticksPassed > 0 && wiggleSpeedFactor > 0f && ___pawn.Awake() && (!ModsConfig.BiotechActive || ___pawn.CurJob?.def != JobDefOf.Breastfeed))
			{
				int wiggleTick = (Find.TickManager.TicksGame + ___wiggleOffset) % 600;
				ApplyWigglePeriod(__instance, wiggleTick, ticksPassed, positiveAngleWiggle: true, wiggleSpeedFactor);
				ApplyWigglePeriod(__instance, (wiggleTick + 300) % 600, ticksPassed, positiveAngleWiggle: false, wiggleSpeedFactor);
			}

			return false;
        }

		private static void ApplyWigglePeriod(PawnDownedWiggler instance, int wigglePeriodTick, int ticksPassed, bool positiveAngleWiggle, float speedFactor)
		{
			int overlap = UnityEngine.Mathf.Min(90, wigglePeriodTick) - UnityEngine.Mathf.Max(0, wigglePeriodTick - ticksPassed);
			if (overlap > 0)
				instance.downedAngle += 0.35f * overlap * speedFactor * (positiveAngleWiggle ? 1f : -1f);
		}
    }
}
