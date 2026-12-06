using RimRound.Comps;
using RimRound.Utilities;
using RimWorld;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using Verse;
using static RimRound.UI.MainTabWindow_RRGlobalSettings;

namespace RimRound.UI
{
    public class CustomBodySelectDropdown
    {
        public static void DrawResponseButton(Rect rect, Pawn pawn, bool paintable)
        {
            var comp = pawn?.TryGetComp<PawnBodyType_ThingComp>();
            if (comp == null)
                return;

            Widgets.Dropdown<Pawn, Dictionary<BodyArchetype, Dictionary<BodyTypeDef, BodyTypeInfo>>>(
                rect,
                pawn,
                IconColor,
                new Func<Pawn, Dictionary<BodyArchetype, Dictionary<BodyTypeDef, BodyTypeInfo>>>(DrawResponseButton_GetResponse),
                new Func<Pawn, IEnumerable<Widgets.DropdownMenuElement<Dictionary<BodyArchetype, Dictionary<BodyTypeDef, BodyTypeInfo>>>>>(BodyTypeSetDropdownMenuGenerator),
                null,
                Utilities.Resources.SWITCH_PAWN_BODY_TYPE_STANDARD_ICON,
                null,
                null,
                null,
                paintable);

            if (Mouse.IsOver(rect))
            {
                string currentSet = string.IsNullOrEmpty(comp.bodyTypeDictNameString)
                    ? "RR_DefaultBodySetLabel".Translate().ToString()
                    : comp.bodyTypeDictNameString;
                TooltipHandler.TipRegion(rect, "RR_CustomBodySetTip".Translate(currentSet.Named("SET")));
            }
        }

        private static Dictionary<BodyArchetype, Dictionary<BodyTypeDef, BodyTypeInfo>> DrawResponseButton_GetResponse(Pawn pawn)
        {
            return pawn?.TryGetComp<PawnBodyType_ThingComp>()?.CustomBodyTypeDict;
        }


        public static IEnumerable<Widgets.DropdownMenuElement<Dictionary<BodyArchetype, Dictionary<BodyTypeDef, BodyTypeInfo>>>> BodyTypeSetDropdownMenuGenerator(Pawn pawn)
        {
            using (var enumerator = RacialBodyTypeInfoUtility.genderedSets.GetEnumerator())
            {
                while (enumerator.MoveNext())
                {
                    var currentEntry = enumerator.Current;

                    string label = currentEntry.Key;
                    var dicitonaryPayload = currentEntry.Value;

                    yield return new Widgets.DropdownMenuElement<Dictionary<BodyArchetype, Dictionary<BodyTypeDef, BodyTypeInfo>>>
                    {
                        option = new FloatMenuOption(label, delegate ()
                        {
                            var comp = pawn?.TryGetComp<PawnBodyType_ThingComp>();
                            if (comp != null)
                            {
                                comp.bodyTypeDictNameString = label;
                                BodyTypeUtility.UpdatePawnSprite(pawn, comp.PersonallyExempt, comp.CategoricallyExempt, true, true);
                            }
                        }),
                        payload = dicitonaryPayload
                    };
                }
            }
        }

        private static readonly Color IconColor = new Color(0.84f, 0.84f, 0.84f);
    }
}
