using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;


using RimWorld;
using Verse;
using UnityEngine;
using RimRound.Comps;


namespace RimRound.UI
{
    public static class WeightGizmo_DeathWarning
    {
        public static void DisplayWarning(Pawn pawn, List<Slider> sliderList) 
        {
            var comp = pawn?.TryGetComp<FullnessAndDietStats_ThingComp>();
            WeightGizmo_FullnessBar bar = comp?.fullnessbar;
            string pawnName = pawn?.Name?.ToStringShort ?? pawn?.LabelShort ?? "";

            DiaNode diaNode = new DiaNode("FullnessDeathWarningExplanation".Translate(pawnName));

            DiaOption diaOption1 = new DiaOption("FullnessDeathWarningKill".Translate());
            diaOption1.resolveTree = true;
            diaOption1.action = delegate () 
            {
                if (bar != null)
                {
                    bar.deathDialogOpen = false;
                    bar.peaceForeverHeld = true;
                }
            };
            
            diaNode.options.Add(diaOption1);




            DiaOption diaOption2 = new DiaOption("FullnessDeathWarningCancel".Translate());
            diaOption2.resolveTree = true;
            diaOption2.action = delegate ()
            {
                float safeCap = (comp != null && bar != null && bar.DisplayLimit > 0.0001f)
                    ? Mathf.Clamp01((comp.HardLimit * 0.95f) / bar.DisplayLimit)
                    : 0.8f;

                if (sliderList != null)
                {
                    foreach (Slider s in sliderList)
                    {
                        if (s != null && s.BarPercentage > safeCap)
                            s.BarPercentage = safeCap;
                    }
                }
                if (bar != null)
                    bar.deathDialogOpen = false;
            };

            diaNode.options.Add(diaOption2);



            Dialog_NodeTree dialog_NodeTree = new Dialog_NodeTree(diaNode, true, false, "FullnessDeathWarningTitle".Translate());
            dialog_NodeTree.forcePause = true;
            dialog_NodeTree.screenFillColor = Color.clear;
            dialog_NodeTree.closeAction = () =>
            {
                if (bar != null)
                    bar.deathDialogOpen = false;
            };

            Find.WindowStack.Add(dialog_NodeTree);

        }




        
    }
}
