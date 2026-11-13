using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class ValidatePdaRefresh
{
    public static void Run()
    {
        try
        {
            string root=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
            AppDomain.CurrentDomain.AssemblyResolve+=(sender,args)=>
            {
                string file=new AssemblyName(args.Name).Name+".dll";
                foreach(string folder in new[]{"G:/Subnautica/BepInEx/core","G:/Subnautica/Subnautica_Data/Managed"})if(File.Exists(Path.Combine(folder,file)))return Assembly.LoadFile(Path.Combine(folder,file));return null;
            };
            var assembly=Assembly.LoadFile(Path.Combine(root,"build/adaptive-ik/PlayerModelReplacer.dll"));Validate(assembly);EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    public static void Validate(Assembly assembly)
    {
        var policy=assembly.GetType("MikuPlayerReplacer.PdaPreviewPolicy",true);
        foreach(bool built in new[]{false,true})foreach(bool pending in new[]{false,true})
            if((bool)policy.GetMethod("Render").Invoke(null,new object[]{built,pending})!=(built&&!pending))throw new Exception("Preview fell back to worn animation");
        if(!(bool)policy.GetMethod("Show").Invoke(null,new object[]{false,true}))throw new Exception("Old static frame hidden during preview release");
        var type=assembly.GetType("MikuPlayerReplacer.PdaModelRows",true);
        var canvasGo=new GameObject("PdaRefreshTest",typeof(RectTransform),typeof(Canvas));canvasGo.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
        var parent=new GameObject("Content",typeof(RectTransform),typeof(VerticalLayoutGroup));parent.transform.SetParent(canvasGo.transform,false);
        var rect=parent.GetComponent<RectTransform>();rect.sizeDelta=new Vector2(300,600);
        var group=parent.GetComponent<VerticalLayoutGroup>();group.childControlWidth=true;group.childControlHeight=true;group.childForceExpandWidth=true;group.childForceExpandHeight=false;group.padding=new RectOffset(4,4,4,4);
        var font=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI","Arial"},16);
        var buttons=new List<Button>();var labels=new List<Text>();var layouts=new List<LayoutElement>();int cycles=0;
        try
        {
            foreach(int count in new[]{3,10,2,0,7,7})
            {
                foreach(var button in buttons)UnityEngine.Object.DestroyImmediate(button.gameObject);
                type.GetMethod("Reset").Invoke(null,new object[]{buttons,labels,layouts});
                for(int i=0;i<count;i++)
                {
                    var row=new GameObject("Row",typeof(RectTransform),typeof(Button),typeof(LayoutElement));row.transform.SetParent(rect,false);
                    var labelGo=new GameObject("Label",typeof(RectTransform),typeof(Text));labelGo.transform.SetParent(row.transform,false);
                    var label=labelGo.GetComponent<Text>();label.font=font;label.fontSize=16;label.text="○ 模型名称 Lat式ミク "+i+" "+new string('W',i*25);
                    label.rectTransform.anchorMin=Vector2.zero;label.rectTransform.anchorMax=Vector2.one;label.rectTransform.offsetMin=new Vector2(6,2);label.rectTransform.offsetMax=new Vector2(-6,-2);
                    var layout=row.GetComponent<LayoutElement>();buttons.Add(row.GetComponent<Button>());labels.Add(label);layouts.Add(layout);
                    type.GetMethod("Configure").Invoke(null,new object[]{label,layout});
                    type.GetMethod("Fit").Invoke(null,new object[]{label,layout,300f,34f});
                }
                LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
                if(buttons.Count!=count||labels.Count!=count||layouts.Count!=count)throw new Exception("Refresh retained stale row records");
                foreach(var label in labels)
                {
                    if(label.rectTransform.rect.width>280.5f||label.rectTransform.rect.width<200)throw new Exception("Long model name expanded row width: "+label.rectTransform.rect.width);
                    label.cachedTextGenerator.Populate(label.text,label.GetGenerationSettings(label.rectTransform.rect.size));
                    if(label.cachedTextGenerator.vertexCount==0)throw new Exception("Model name generated no visible glyphs");
                }
                cycles++;
            }
            Debug.Log("PDA_REFRESH_PREVIEW_PASS cycles="+cycles+" width=bounded names=visible pending=static");
        }
        finally{UnityEngine.Object.DestroyImmediate(canvasGo);UnityEngine.Object.DestroyImmediate(font);}
    }
}
