using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class ValidateLoadingPhysics
{
    const string Key="MMS.LoadingPhysics";
    static ValidateLoadingPhysics(){if(SessionState.GetBool(Key,false))EditorApplication.update+=Start;}
    public static void Run(){SessionState.SetBool(Key,true);EditorApplication.update+=Start;EditorApplication.isPlaying=true;}
    static async void Start()
    {
        if(!Application.isPlaying)return;EditorApplication.update-=Start;SessionState.SetBool(Key,false);
        try
        {
            string root=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
            AppDomain.CurrentDomain.AssemblyResolve+=(sender,args)=>{
                string name=new AssemblyName(args.Name).Name+".dll";
                foreach(string dir in new[]{"G:/Subnautica/BepInEx/core","G:/Subnautica/Subnautica_Data/Managed"})
                    if(File.Exists(Path.Combine(dir,name)))return Assembly.LoadFile(Path.Combine(dir,name));return null;};
            var assembly=Assembly.LoadFile(Path.Combine(root,"build/adaptive-ik/PlayerModelReplacer.dll"));
            ValidateSoftBones.Validate(assembly);
            var hair=assembly.GetType("MikuPlayerReplacer.HairMotion",true);
            var contact=hair.GetMethod("Contact");
            Vector3 sample=new Vector3(.1f,0,0),pushed=new Vector3(.14f,0,0),overlap=new Vector3(.04f,0,0);
            var same=(Vector3)contact.Invoke(null,new object[]{sample,pushed,overlap});
            if(Vector3.Distance(same,sample)>1e-6f)throw new Exception("Authored hair overlap produces constant collision impulse");
            var extra=(Vector3)contact.Invoke(null,new object[]{sample,new Vector3(.17f,0,0),overlap});
            if(Mathf.Abs(extra.x-.13f)>1e-6f)throw new Exception("Additional hair penetration was ignored");
            var other=(Vector3)contact.Invoke(null,new object[]{sample,pushed,-overlap});
            if(Vector3.Distance(other,pushed)>1e-6f)throw new Exception("Opposing rest contact suppressed a new collision");
            foreach(int fps in new[]{30,60,144})
            {
                var rootGo=new GameObject("hair-root");var rest=Enumerable.Range(0,9).Select(i=>new Vector3(.04f*Mathf.Sin(i*.6f),-i*.1f,.02f*Mathf.Sin(i*.9f))).ToArray();
                var points=(Vector3[])rest.Clone();var previous=(Vector3[])rest.Clone();var velocities=new Vector3[9];
                var lengths=Enumerable.Range(0,8).Select(i=>Vector3.Distance(rest[i],rest[i+1])).ToArray();Vector3 oldRoot=Vector3.zero;Quaternion oldTurn=Quaternion.identity;
                for(int frame=0;frame<fps*5;frame++)
                {
                    float t=(float)frame/fps;rootGo.transform.position=new Vector3(t*5,Mathf.Sin(t*11)*.05f,0);
                    rootGo.transform.rotation=Quaternion.Euler(t>2?90:0,Mathf.Sin(t*3)*170,0);
                    Vector3 position=rootGo.transform.position;Quaternion turn=rootGo.transform.rotation*Quaternion.Inverse(oldTurn);
                    hair.GetMethod("Transport").Invoke(null,new object[]{points,previous,velocities,oldRoot,position,turn,.88f});
                    hair.GetMethod("Integrate").Invoke(null,new object[]{points,previous,velocities,rest,lengths,rootGo.transform,1f/fps,1f/fps,8f,.5f,6f,10f,8f,true,0f,false});
                    for(int i=1;i<points.Length;i++)
                    {
                        if(Mathf.Abs(Vector3.Distance(points[i],points[i-1])-lengths[i-1])>.0001f)throw new Exception("Hair length changed after contact");

                        if(float.IsNaN(points[i].x))throw new Exception("Root transport injected kinetic energy");
                    }
                    oldRoot=position;oldTurn=rootGo.transform.rotation;
                }
                UnityEngine.Object.DestroyImmediate(rootGo);Debug.Log("MMD_HAIR_STABILITY_PASS fps="+fps+" frames="+fps*5+" stretch=0 finite=1");
            }
            // A mirrored curl has identical segment/span lengths: the old
            // unsigned bend solver accepted it as a valid rest pose.
            var curlRoot=new GameObject("signed-curl");
            var curl=Enumerable.Range(0,12).Select(i=>new Vector3(.08f*Mathf.Sin(i*.45f),-i*.07f,.04f*(1-Mathf.Cos(i*.45f)))).ToArray();
            var mirrored=curl.Select(v=>new Vector3(-v.x,v.y,-v.z)).ToArray();
            var history=(Vector3[])mirrored.Clone();var speed=new Vector3[curl.Length];
            var segments=Enumerable.Range(0,curl.Length-1).Select(i=>Vector3.Distance(curl[i],curl[i+1])).ToArray();
            float before=mirrored.Select((v,i)=>(v-curl[i]).sqrMagnitude).Sum();
            for(int i=0;i<600;i++)hair.GetMethod("Integrate").Invoke(null,new object[]{mirrored,history,speed,curl,segments,curlRoot.transform,1f/60,1f/60,8f,0f,0f,10f,10f,false,0f,false});
            float after=mirrored.Select((v,i)=>(v-curl[i]).sqrMagnitude).Sum();
            if(after>=before*.5f)throw new Exception("Mirrored curl remains a second stable solution: "+before+" -> "+after);
            Debug.Log("SIGNED_CURL_RECOVERY_PASS squaredError="+before+" -> "+after);
            UnityEngine.Object.DestroyImmediate(curlRoot);
            var flowRoot=new GameObject("flow-response");
            var line=Enumerable.Range(0,9).Select(i=>new Vector3(i*.1f,0,0)).ToArray();
            var states=new Vector3[2][];float separation=0;
            for(int strand=0;strand<2;strand++)
            {
                var pos=(Vector3[])line.Clone();var prev=(Vector3[])line.Clone();var vel=new Vector3[line.Length];
                for(int frame=0;frame<180;frame++)
                {
                    hair.GetMethod("IntegrateWithFlow").Invoke(null,new object[]{pos,prev,vel,line,Enumerable.Repeat(.1f,8).ToArray(),flowRoot.transform,1f/60,1f/60,5f,.45f,6f,10f,8f,false,0f,false,.03f,strand*2f,frame/60f,1f});
                    if(frame==0 && vel[8].y>-.00005f)throw new Exception("Gravity was removed from force velocity");
                    for(int j=1;j<pos.Length;j++)prev[j]=pos[j]-vel[j]; // production post-projection history
                }
                states[strand]=pos;
            }
            separation=Vector3.Distance(states[0][8],states[1][8]);
            if(separation<.005f || states[0][8].y>-.005f)throw new Exception("Hair lost independent current or gravity response: "+separation);
            Debug.Log("HAIR_FORCE_HISTORY_PASS tipY="+states[0][8].y+" strandSeparation="+separation);
            UnityEngine.Object.DestroyImmediate(flowRoot);
            var reader=assembly.GetType("MikuPlayerReplacer.PmxReader",true);
            var converter=assembly.GetType("MikuPlayerReplacer.PmxConverter",true);
            foreach(string file in Directory.GetFiles("G:/Subnautica/BepInEx/plugins/PlayerModelReplacer/Models/YYB Hatsune Miku_10th new model","*.pmx"))
            {
                var source=reader.GetMethod("Read").Invoke(null,new object[]{file});
                var converted=converter.GetMethod("Convert").Invoke(null,new[]{source,(object)Path.GetFileNameWithoutExtension(file)});
                var materials=(IList)converted.GetType().GetField("Materials").GetValue(converted);
                int hidden=0;
                foreach(var material in materials)
                {
                    bool invisible=(bool)material.GetType().GetField("AuthoredHiddenHead").GetValue(material);
                    string name=(string)material.GetType().GetField("Name").GetValue(material);
                    if(invisible)hidden++;
                    if(name=="face+" && !invisible)throw new Exception("Zero-alpha expression face still draws over neutral face");
                    if(name=="face03" && invisible)throw new Exception("Neutral face was hidden");
                }
                if(hidden==0)throw new Exception("No authored facial layer was tested");
                Debug.Log("YYB_EXPRESSION_LAYER_PASS "+Path.GetFileName(file)+" hiddenAtRest="+hidden);
            }
            var decoder=assembly.GetType("MikuPlayerReplacer.TextureDecoder",true);
            // 2x1 bottom-up 24-bit BMP. Raw decoding must be legal on a worker.
            var bmp=new byte[62];bmp[0]=66;bmp[1]=77;BitConverter.GetBytes(54).CopyTo(bmp,10);BitConverter.GetBytes(40).CopyTo(bmp,14);
            BitConverter.GetBytes(2).CopyTo(bmp,18);BitConverter.GetBytes(1).CopyTo(bmp,22);bmp[26]=1;bmp[28]=24;
            bmp[54]=30;bmp[55]=20;bmp[56]=10;bmp[57]=60;bmp[58]=50;bmp[59]=40;
            int unity=System.Threading.Thread.CurrentThread.ManagedThreadId,worker=unity;
            var raw=await Task.Run(()=>{worker=System.Threading.Thread.CurrentThread.ManagedThreadId;return decoder.GetMethod("DecodePixels").Invoke(null,new object[]{bmp});});
            if(raw==null || worker==unity)throw new Exception("Raw image decoding did not leave Unity thread");
            var texture=(Texture2D)raw.GetType().GetMethod("Upload").Invoke(raw,null);var pixels=texture.GetPixels32();
            if(texture.width!=2 || texture.height!=1 || pixels[0].r!=10 || pixels[0].b!=30 || pixels[0].a!=255 || pixels[1].r!=40)throw new Exception("BMP alpha/colour/orientation changed");
            UnityEngine.Object.DestroyImmediate(texture);
            // The real problematic model has fourteen authored 4096x4096 images.
            var plugin=assembly.GetType("MikuPlayerReplacer.TexturePrefetch",true);
            var start=plugin.GetMethod("StartTexturePrefetch",BindingFlags.Public|BindingFlags.Static);
            var pump=plugin.GetMethod("PumpTexturePrefetches",BindingFlags.Public|BindingFlags.Static);
            var take=plugin.GetMethod("TakePrefetchedTexture",BindingFlags.Public|BindingFlags.Static);
            string[] paths=Directory.GetFiles("G:/Subnautica/BepInEx/plugins/PlayerModelReplacer/Models/Nikke-Rapi","*.png",SearchOption.AllDirectories);
            foreach(string file in paths)start.Invoke(null,new object[]{file,"Rapi-load-test"});
            var pending=paths.ToList();int frames=0;double peak=0;
            while(pending.Count>0 && frames++<1800)
            {
                var watch=System.Diagnostics.Stopwatch.StartNew();pump.Invoke(null,null);peak=Math.Max(peak,watch.Elapsed.TotalMilliseconds);
                foreach(string file in pending.ToArray())
                {
                    var tex=(Texture2D)take.Invoke(null,new object[]{file});if(tex==null)continue;
                    if(tex.width!=4096 || tex.height!=4096)throw new Exception("Original 4K image was reduced");
                    UnityEngine.Object.DestroyImmediate(tex);pending.Remove(file);
                }
                await Task.Yield();
            }
            if(pending.Count!=0)throw new Exception("Texture prefetch did not complete");
            Debug.Log("PDA_REAL_4K_PREFETCH_PASS images="+paths.Length+" frames="+frames+" peakPumpMs="+peak);
            Debug.Log("LOADING_PHYSICS_ALL_PASS");EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
}
