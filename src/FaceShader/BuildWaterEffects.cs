using System;using System.IO;using UnityEditor;using UnityEngine;
public static class BuildWaterEffects {
 public static void Run(){try{
  string[] assets={"Assets/WaterDrop.shader","Assets/WetFilm.shader","Assets/WetPuddle.shader","Assets/PuddleActorDepth.shader"};
  foreach(string path in assets){var shader=AssetDatabase.LoadAssetAtPath<Shader>(path);if(shader==null||ShaderUtil.ShaderHasError(shader))throw new Exception("Water shader compile error: "+path);}
  AssetDatabase.DeleteAsset("Assets/WaterFlowNormal.asset");AssetDatabase.CreateAsset(FlowTexture(),"Assets/WaterFlowNormal.asset");AssetDatabase.SaveAssets();
  var entries=new System.Collections.Generic.List<string>(assets);entries.Add("Assets/WaterFlowNormal.asset");foreach(string name in new[]{"rain_drops","rain_drips","rain_drips_mask","Leak","clouds"}){string file="Assets/ZmdRainTextures/"+name+".png";var tex=new Texture2D(2,2,TextureFormat.RGBA32,true,true);if(!tex.LoadImage(File.ReadAllBytes(file)))throw new Exception("Texture load failed "+file);tex.wrapMode=TextureWrapMode.Repeat;tex.filterMode=FilterMode.Trilinear;tex.Apply(true,false);string target="Assets/MMS_"+name+".asset";AssetDatabase.DeleteAsset(target);AssetDatabase.CreateAsset(tex,target);entries.Add(target);}AssetDatabase.SaveAssets();assets=entries.ToArray();
  Directory.CreateDirectory("Output");if(BuildPipeline.BuildAssetBundles("Output",new[]{new AssetBundleBuild{assetBundleName="mms-water-effects",assetNames=assets}},BuildAssetBundleOptions.ForceRebuildAssetBundle,BuildTarget.StandaloneWindows64)==null)throw new Exception("Water effects bundle failed");
  Debug.Log("WATER_EFFECTS_BUNDLE_PASS");EditorApplication.Exit(0);
 }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
  static Texture2D FlowTexture(){const int size=128;var height=new float[size*size];var pixels=new Color[size*size];var random=new System.Random(22417);
   // Periodic height field: fine droplets plus sparse, elongated rivulets.
   for(int k=0;k<55;k++){float cx=(float)random.NextDouble()*size,cy=(float)random.NextDouble()*size;float rx=k<10?1.2f:2.1f,ry=k<10?18f:3.1f;
    for(int y=0;y<size;y++)for(int x=0;x<size;x++){float dx=Mathf.Abs(x-cx);dx=Mathf.Min(dx,size-dx);float dy=Mathf.Abs(y-cy);dy=Mathf.Min(dy,size-dy);float q=dx*dx/(rx*rx)+dy*dy/(ry*ry);if(q<5)height[y*size+x]+=Mathf.Exp(-q*1.5f)*.65f;}}
   for(int y=0;y<size;y++)for(int x=0;x<size;x++){float dx=(height[y*size+(x+1)%size]-height[y*size+(x+size-1)%size])*2,dy=(height[((y+1)%size)*size+x]-height[((y+size-1)%size)*size+x])*2;var n=new Vector3(-dx,-dy,1).normalized;pixels[y*size+x]=new Color(n.x*.5f+.5f,n.y*.5f+.5f,Mathf.Clamp01(height[y*size+x]),1);}
   var texture=new Texture2D(size,size,TextureFormat.RGBA32,true,true){name="MMS_DrainingWaterNormals",wrapMode=TextureWrapMode.Repeat};texture.SetPixels(pixels);texture.Apply(true,true);return texture;
  }

}
