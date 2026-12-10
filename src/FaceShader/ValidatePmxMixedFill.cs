using System;
using System.Collections.Generic;
using UnityEngine;

public static partial class ValidateHairRuntimeMotion
{
    static void ValidateMixedSphereFill(object plugin)
    {
        var glowTest=Get(plugin,"_glowTest");glowTest.GetType().GetProperty("Value").SetValue(glowTest,false,null);
        var fill=Get(plugin,"_emissionFill");fill.GetType().GetProperty("Value").SetValue(fill,.1f,null);
        var data=Activator.CreateInstance(T("MaterialData"));Set(data,"Name","fill fixture");Set(data,"Diffuse",Color.white);Set(data,"Alpha",1f);Set(data,"Sphere","fixture.spa");Set(data,"SphereMode",(byte)2);
        var texture=new Texture2D(2,2);texture.SetPixels(new[]{Color.white,Color.white,Color.white,Color.white});texture.Apply();
        var shader=Shader.Find("MMS/NativePBR");if(shader==null)throw new Exception("Native PBR shader missing from test project");
        Func<string,Texture2D> load=path=>texture;
        var sphere=(Material)T("PmxSphereRendering").GetMethod("Create").Invoke(null,new object[]{data,shader,load,false,0f});
        var diffuse=(Material)T("PmxPbrRendering").GetMethod("CreateDiffuse").Invoke(null,new object[]{data,shader,texture,false,0f});
        // Reproduce stale generic fill on a sphere material, then execute the
        // actual gameplay/PDA refresh path. Diffuse and sphere must agree.
        T("ModelEmission").GetMethod("Apply").Invoke(null,new object[]{sphere,.1f,0f});
        Call(plugin,"UpdateMaterialGlow",sphere,"fill fixture","fill test");Call(plugin,"UpdateMaterialGlow",diffuse,"fill fixture","fill test");
        if(sphere.GetColor("_EmissionColor").maxColorComponent>1e-6f||diffuse.GetColor("_EmissionColor").maxColorComponent>1e-6f)throw new Exception("Mixed sphere/diffuse still receive different generic fill");
        foreach(var material in new[]{sphere,diffuse})if(!material.HasProperty("_MMSModelFill")||Mathf.Abs(material.GetFloat("_MMSModelFill")-.1f)>.0001f)throw new Exception("Native overall fill setting ignored");
        fill.GetType().GetProperty("Value").SetValue(fill,0f,null);foreach(var material in new[]{sphere,diffuse}){Call(plugin,"UpdateMaterialGlow",material,"fill fixture","fill test");if(material.GetFloat("_MMSModelFill")!=0)throw new Exception("Fill zero ignored");}
        fill.GetType().GetProperty("Value").SetValue(fill,.4f,null);
        var sourceVrm=new Material(shader);sourceVrm.mainTexture=texture;sourceVrm.SetColor("_EmissionColor",new Color(.02f,.04f,.08f,1));sourceVrm.SetTexture("_EmissionMap",texture);var vrm=new Material(sourceVrm);T("NativeVrmLoader").GetMethod("RegisterMaterial").Invoke(null,new object[]{vrm,sourceVrm});Call(plugin,"UpdateMaterialGlow",vrm,"fill fixture","fill test");if(Mathf.Abs(vrm.GetFloat("_MMSModelFill")-.4f)>.0001f||vrm.GetColor("_EmissionColor")!=sourceVrm.GetColor("_EmissionColor")||vrm.GetTexture("_EmissionMap")!=texture)throw new Exception("VRM fill overwrote authored emission");var nativeScale=Get(plugin,"_authoredEmission");nativeScale.GetType().GetProperty("Value").SetValue(nativeScale,0f,null);Call(plugin,"UpdateMaterialGlow",vrm,"fill fixture","fill test");if(vrm.GetColor("_EmissionColor").maxColorComponent>1e-6f||Mathf.Abs(vrm.GetFloat("_MMSModelFill")-.4f)>.0001f)throw new Exception("Authored emission zero also disabled overall fill");nativeScale.GetType().GetProperty("Value").SetValue(nativeScale,1f,null);UnityEngine.Object.DestroyImmediate(vrm);UnityEngine.Object.DestroyImmediate(sourceVrm);
        var selected=(Dictionary<string,HashSet<string>>)Get(plugin,"_glowByModel");selected["fill test"]=new HashSet<string>{"fill fixture"};
        Call(plugin,"UpdateMaterialGlow",sphere,"fill fixture","fill test");if(sphere.GetFloat("_MMSMaterialGlow")<=0)throw new Exception("Sphere user glow no longer works");
        selected.Remove("fill test");Call(plugin,"UpdateMaterialGlow",sphere,"fill fixture","fill test");if(sphere.GetColor("_EmissionColor").maxColorComponent>1e-6f||sphere.GetFloat("_MMSMaterialGlow")>0)throw new Exception("Sphere glow does not switch off");
        UnityEngine.Object.DestroyImmediate(sphere);UnityEngine.Object.DestroyImmediate(diffuse);UnityEngine.Object.DestroyImmediate(texture);
        if(Environment.GetEnvironmentVariable("MMS_PRERELEASE_BUGS")=="1")ValidatePrereleaseBugs(plugin);
        Debug.Log("PMX_MIXED_SPHERE_FILL_PASS independentFill=live nativeEmission=preserved selectedGlow=controlled");
    }
}
