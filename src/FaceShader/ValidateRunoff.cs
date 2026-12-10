using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class ValidateRunoff
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static object Get(object o,string key)=>o.GetType().GetField(key,Flags).GetValue(o);
    static object Call(object o,string key,params object[] args)=>o.GetType().GetMethod(key,Flags).Invoke(o,args);
    static void Check(bool ok,string reason){if(!ok)throw new Exception(reason);}
    public static void Run()
    {
        string audit=Path.GetFullPath(Path.Combine(Application.dataPath,"../../carried-water-audit"));
        AppDomain.CurrentDomain.AssemblyResolve+=(s,a)=>{
            foreach(string dir in new[]{audit,"G:/Subnautica/BepInEx/core","G:/Subnautica/Subnautica_Data/Managed"})
            {
                string path=Path.Combine(dir,new AssemblyName(a.Name).Name+".dll");
                if(File.Exists(path))return Assembly.LoadFile(path);
            }
            return null;
        };
        var plugin=Assembly.LoadFile(Path.Combine(audit,"MMS.Player.Audit.dll"));
        var actor=new GameObject("wet panel");
        var skin=actor.AddComponent<SkinnedMeshRenderer>();
        var mesh=new Mesh();
        mesh.vertices=new[]{new Vector3(-.2f,0,0),new Vector3(.2f,0,0),new Vector3(-.2f,.7f,0),new Vector3(.2f,.7f,0)};
        mesh.triangles=new[]{0,2,1,1,2,3};mesh.RecalculateNormals();mesh.RecalculateBounds();
        skin.sharedMesh=mesh;skin.localBounds=mesh.bounds;
        skin.sharedMaterial=new Material(Shader.Find("Standard"));
        var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.localScale=new Vector3(4,.1f,4);floor.transform.position=Vector3.down*.05f;
        Physics.SyncTransforms();
        object ground=Activator.CreateInstance(plugin.GetType("MikuPlayerReplacer.RunoffFloor"),new object[]{actor.transform});
        object body=Activator.CreateInstance(plugin.GetType("MikuPlayerReplacer.CharacterRunoff"),actor.transform,new[]{skin});
        var prepare=(IEnumerator)Call(body,"Prepare",(object)new[]{skin});
        while(prepare.MoveNext()){}
        float dt=1f/30;
        Call(body,"Step",dt,1f,false,true,null,ground);
        var channels=(IList)Get(body,"channels");
        float initial=0,final=0;
        foreach(var c in channels)initial+=(float)Get(c,"Film");
        Check(initial>0,"No entrained film");
        actor.transform.position=Vector3.up*.4f;
        int maxAir=0,maxPools=0;
        bool surfaceFlow=false;float firstSecond=0;
        for(int i=0;i<180;i++)
        {
            Call(body,"Step",dt,1f,true,false,null,ground);
            if(i<30)
                foreach(var d in (IList)Get(ground,"drops"))
                    if((bool)Get(d,"Jet") && (float)Get(d,"Age")==0)firstSecond+=(float)Get(d,"Volume");
            Call(ground,"Step",dt,20f,30f,true,null);
            foreach(var c in channels)surfaceFlow|=(float)Get(c,"Along")>0;
            maxAir=Math.Max(maxAir,((IList)Get(ground,"drops")).Count);
            maxPools=Math.Max(maxPools,((IList)Get(ground,"pools")).Count);
        }
        foreach(var c in channels)final+=(float)Get(c,"Film")+(float)Get(c,"Bead");
        foreach(var p in (IList)Get(ground,"pools"))final+=(float)Get(p,"Water");
        foreach(var d in (IList)Get(ground,"drops"))final+=(float)Get(d,"Volume");
        Check(final<=initial*1.001f,"Water created during cabin drainage");
        Check(maxAir>0 && maxPools>0 && surfaceFlow,"Missing natural runoff, airborne water or footprint");
        var wetMesh=(Mesh)Get(Get(ground,"mesh"),"mesh");
        Check(wetMesh.vertexCount>0,"Missing 3D water geometry");
        Check(skin.sharedMesh==mesh,"Source mesh replaced");
        var view=new GameObject("Cabin camera").AddComponent<Camera>();
        view.transform.position=new Vector3(0,.60f,-.78f);
        view.transform.LookAt(new Vector3(0,.04f,0));
        var lamp=new GameObject("Lamp").AddComponent<Light>();
        lamp.type=LightType.Directional;lamp.transform.rotation=Quaternion.Euler(55,-35,0);
        var tex=new Texture2D(24,24);
        for(int y=0;y<24;y++)for(int x=0;x<24;x++)tex.SetPixel(x,y,(x+y)%2==0?Color.gray:Color.white);
        tex.filterMode=FilterMode.Point;tex.Apply();
        var baseMat=new Material(Shader.Find("Standard"));baseMat.mainTexture=tex;baseMat.mainTextureScale=Vector2.one*4;
        floor.GetComponent<Renderer>().sharedMaterial=baseMat;
        var target=new RenderTexture(480,320,24);view.targetTexture=target;
        var capture=new Texture2D(480,320,TextureFormat.RGB24,false);
        Action draw=()=>{
            view.Render();RenderTexture.active=target;
            capture.ReadPixels(new Rect(0,0,480,320),0,0);capture.Apply();RenderTexture.active=null;
        };
        draw();var wet=capture.GetPixels32();
        File.WriteAllBytes(Path.Combine(audit,"../runoff-cabin.png"),capture.EncodeToPNG());
        ((MeshRenderer)Get(Get(ground,"mesh"),"renderer")).enabled=false;
        draw();var dry=capture.GetPixels32();int changed=0;
        for(int i=0;i<wet.Length;i++)if(Math.Abs(wet[i].r-dry[i].r)+Math.Abs(wet[i].g-dry[i].g)+Math.Abs(wet[i].b-dry[i].b)>8)changed++;
        Check(changed>4,"Floor liquid failed to affect the rendered scene");
        Debug.Log("RUNOFF_RENDER changedPixels="+changed);
        Check(firstSecond>initial*.30f,"Missing exit surge");
        var ocean=ground.GetType().GetField("Ocean",Flags);
        for(int cycle=1;cycle<=2;cycle++)
        {
            ocean.SetValue(ground,2f);
            Call(body,"Step",dt,2f,false,true,null,ground);
            Call(ground,"Step",dt,20f,30f,false,null);
            Check(((IList)Get(ground,"pools")).Count>0,"Leaving cabin erased earlier deposits");
            ocean.SetValue(ground,-100000f);
            actor.transform.position=new Vector3(cycle==1?.85f:-.85f,.4f,0);
            for(int i=0;i<90;i++)
            {
                Call(body,"Step",dt,2f,true,false,null,ground);
                Call(ground,"Step",dt,20f,30f,true,null);
            }
            float fresh=0;
            foreach(var pool in (IList)Get(ground,"pools"))
                if(Mathf.Abs(floor.transform.TransformPoint((Vector3)Get(pool,"Local")).x-actor.transform.position.x)<.4f)
                    fresh+=(float)Get(pool,"Water");
            Check(fresh>initial*.1f,"Repeat exit failed to form a fresh puddle");
            Debug.Log("RUNOFF_REPEAT cycle="+(cycle+1)+" freshMl="+fresh*1e6f);
        }
        Debug.Log("RUNOFF_SURGE firstSecondMl="+firstSecond*1e6f);
        ((IDisposable)body).Dispose();
        for(int i=0;i<1800;i++)Call(ground,"Step",.12f,20f,30f,true,null);
        Check(((IList)Get(ground,"pools")).Count==0,"Floor failed to dry");
        ((IDisposable)ground).Dispose();
        Debug.Log("RUNOFF_PASS loadedMl="+initial*1e6f+" remainingMl="+final*1e6f+" peakAir="+maxAir+" pools="+maxPools);
    }
}
