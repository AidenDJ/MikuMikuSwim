using System;using System.IO;using System.Reflection;using System.Collections;using UnityEngine;using UnityEditor;
public static class ValidateAuthoredEmission{
public static void Run(){try{
string workspace=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;var asm=Assembly.LoadFile(Path.Combine(workspace,"build/adaptive-ik/PlayerModelReplacer.dll"));
var source=new Material(Shader.Find("Standard"));var texture=new Texture2D(1,1);var original=new Color(.2f,.4f,.6f,1);source.SetColor("_EmissionColor",original);source.SetTexture("_EmissionMap",texture);source.SetFloat("_Metallic",.7f);
var native=new Material(source);var loader=asm.GetType("MikuPlayerReplacer.NativeVrmLoader");loader.GetMethod("RegisterMaterial").Invoke(null,new object[]{native,source});
var pbr=new Material(source);var rendering=asm.GetType("MikuPlayerReplacer.PmxPbrRendering");var stateType=rendering.GetNestedType("EmissionState",BindingFlags.NonPublic);var state=Activator.CreateInstance(stateType);stateType.GetField("Color").SetValue(state,original);stateType.GetField("Map").SetValue(state,texture);((IDictionary)rendering.GetField("Emissions",BindingFlags.NonPublic|BindingFlags.Static).GetValue(null)).Add(pbr,state);
foreach(float scale in new[]{1f,0f,.5f,2f,1f}){
loader.GetMethod("ApplyGlowWithEmission").Invoke(null,new object[]{native,false,1f,scale});rendering.GetMethod("GlowWithEmission").Invoke(null,new object[]{pbr,false,1f,scale});
foreach(var m in new[]{native,pbr}){var expected=original*scale;var actual=m.GetColor("_EmissionColor");if(Mathf.Abs(actual.r-expected.r)>.00001f||Mathf.Abs(actual.g-expected.g)>.00001f||Mathf.Abs(actual.b-expected.b)>.00001f)throw new Exception("Emission scale accumulates or cannot restore");if(m.GetTexture("_EmissionMap")!=texture||Mathf.Abs(m.GetFloat("_Metallic")-.7f)>.00001f)throw new Exception("Emission alters original map or PBR");}
}
var ordinary=new Material(Shader.Find("Standard"));ordinary.mainTexture=texture;ordinary.SetFloat("_Metallic",.7f);
var fillMethod=asm.GetType("MikuPlayerReplacer.ModelEmission").GetMethod("Apply",BindingFlags.Static|BindingFlags.Public);
foreach(float fill in new[]{0f,.12f,.5f,0f}){fillMethod.Invoke(null,new object[]{ordinary,fill,0f});var color=ordinary.GetColor("_EmissionColor");if(Mathf.Abs(color.r-fill)>.00001f||ordinary.IsKeywordEnabled("_EMISSION")!=(fill>0))throw new Exception("Original whole-model fill does not update");if(ordinary.GetTexture("_EmissionMap")!=texture&&fill>0)throw new Exception("Fill map differs from model albedo");}
Debug.Log("MODEL_EMISSION_FILL_PASS values=0,.12,.5,0 originalAlbedo=true keywordToggle=true");
Debug.Log("AUTHORED_EMISSION_PASS native+pmx scales=1,0,.5,2,1 map=preserved metallic=preserved");
string text=File.ReadAllText(Path.Combine(workspace,"src/PlayerModelReplacer/PlayerModelReplacer.cs"));if(text.Contains("ch.ScalpSegments=HairScalpAttachment.Pin("))throw new Exception("Long root span still pinned");if(!text.Contains("if (i == 0 && !ch.Hair)"))throw new Exception("Hair root aim still forcibly blended");
Debug.Log("HAIR_UPPER_ROOT_POLICY_PASS rootPointOnly=true firstAimClamp=false");ValidateUniversalHairGeometry.Run();
}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}}
