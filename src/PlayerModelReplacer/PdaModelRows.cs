using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MikuPlayerReplacer
{
    internal static class PdaModelRows
    {
        public static void Reset(List<Button> buttons,List<Text> labels,List<LayoutElement> layouts)
        {buttons.Clear();labels.Clear();layouts.Clear();}
        public static void Configure(Text label,LayoutElement layout)
        {
            layout.minWidth=0;layout.preferredWidth=0;layout.flexibleWidth=1;
            label.alignment=TextAnchor.MiddleLeft;label.horizontalOverflow=HorizontalWrapMode.Wrap;
            label.verticalOverflow=VerticalWrapMode.Truncate;label.supportRichText=false;
        }
        public static void Fit(Text label,LayoutElement layout,float contentWidth,float minimumHeight)
        {
            if(label==null||layout==null)return;
            float width=Mathf.Max(40,contentWidth-20);
            var settings=label.GetGenerationSettings(new Vector2(width,0));settings.verticalOverflow=VerticalWrapMode.Overflow;
            float wanted=label.cachedTextGeneratorForLayout.GetPreferredHeight(label.text,settings)/Mathf.Max(.01f,label.pixelsPerUnit);
            float height=Mathf.Max(minimumHeight,Mathf.Min((label.fontSize+6)*4,Mathf.Ceil(wanted))+4);
            if(Mathf.Abs(layout.preferredHeight-height)>.5f){layout.minHeight=height;layout.preferredHeight=height;}
        }
    }
}
