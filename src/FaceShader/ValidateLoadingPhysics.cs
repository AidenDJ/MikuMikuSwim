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
            ValidateHairGraph(assembly);
            var hair=assembly.GetType("MikuPlayerReplacer.HairMotion",true);
            var contact=hair.GetMethod("Contact");
            Vector3 sample=new Vector3(.1f,0,0),pushed=new Vector3(.14f,0,0),overlap=new Vector3(.04f,0,0);
            var same=(Vector3)contact.Invoke(null,new object[]{sample,pushed,overlap});
            if(Vector3.Distance(same,sample)>1e-6f)throw new Exception("Authored hair overlap produces constant collision impulse");
            var extra=(Vector3)contact.Invoke(null,new object[]{sample,new Vector3(.17f,0,0),overlap});
            if(Mathf.Abs(extra.x-.13f)>1e-6f)throw new Exception("Additional hair penetration was ignored");
            var other=(Vector3)contact.Invoke(null,new object[]{sample,pushed,-overlap});
            if(Vector3.Distance(other,pushed)>1e-6f)throw new Exception("Opposing rest contact suppressed a new collision");
            var capsule=assembly.GetType("MikuPlayerReplacer.HairCapsuleContact").GetMethod("Resolve");
            Vector3 origin=new Vector3(-.2f,0,0),end=new Vector3(.2f,0,0);
            var resolved=(Vector3)capsule.Invoke(null,new object[]{origin,end,Vector3.zero,Vector3.zero,new Vector3(0,-.1f,0),new Vector3(0,.1f,0),.4f,.08f,Vector3.back});
            if(Mathf.Abs(Vector3.Distance(origin,resolved)-.4f)>1e-5f)throw new Exception("Hair contact stretched segment");
            Vector3 middle=(origin+resolved)*.5f;
            if(new Vector2(middle.x,middle.z).magnitude<.079f)throw new Exception("Hair midpoint still crosses torso capsule");
            for(int step=0;step<100;step++)resolved=(Vector3)capsule.Invoke(null,new object[]{origin,resolved,Vector3.zero,Vector3.zero,new Vector3(0,-.1f,0),new Vector3(0,.1f,0),.4f,.08f,Vector3.back});
            if(Mathf.Abs(Vector3.Distance(origin,resolved)-.4f)>1e-5f)throw new Exception("Repeated hair contact drifted length");
            Debug.Log("HAIR_FIXED_LENGTH_CONTACT_PASS midpoint=outside iterations=100 stretch=0");
            var scalpType=assembly.GetType("MikuPlayerReplacer.HairScalpAttachment");
            var scalpRoot=new GameObject("scalp-attachment");
            var scalpRest=Enumerable.Range(0,9).Select(i=>new Vector3(0,-i*.03f,0)).ToArray();
            var scalpPoints=(Vector3[])scalpRest.Clone();var scalpPrevious=(Vector3[])scalpRest.Clone();var scalpVelocity=Enumerable.Repeat(Vector3.one,9).ToArray();
            scalpRoot.transform.SetPositionAndRotation(new Vector3(2,1,-3),Quaternion.Euler(90,120,50));
            int pinned=(int)scalpType.GetMethod("Pin").Invoke(null,new object[]{scalpPoints,scalpPrevious,scalpVelocity,scalpRest,Enumerable.Repeat(.03f,8).ToArray(),scalpRoot.transform});
            if(pinned<3 || pinned>=8)throw new Exception("Scalp attachment did not preserve a free tip");
            for(int i=1;i<=pinned;i++)if(Vector3.Distance(scalpPoints[i],scalpRoot.transform.TransformPoint(scalpRest[i]))>1e-6f || scalpVelocity[i]!=Vector3.zero)throw new Exception("Scalp lifts during swim/cinematic roll");
            UnityEngine.Object.DestroyImmediate(scalpRoot);Debug.Log("SCALP_ATTACHMENT_PASS swimPitch=90 roll=50 pinned="+pinned+" freeTip=1");
            var sliceType=assembly.GetType("MikuPlayerReplacer.HairSliceContact");
            var poseType=assembly.GetType("MikuPlayerReplacer.ClothCollisionPose");
            foreach(float pitch in new[]{0f,90f})
            {
                Quaternion rotation=Quaternion.Euler(pitch,30,15);var matrix=Matrix4x4.TRS(new Vector3(1,2,3),rotation,Vector3.one);
                var pose=Activator.CreateInstance(poseType,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,new object[]{matrix,matrix.inverse,Quaternion.Inverse(rotation),1f},null);
                Vector3[] sliceFrames={new Vector3(0,-.25f,0),new Vector3(0,.25f,0)};Vector2[] radii={new Vector2(.2f,.08f),new Vector2(.2f,.08f)};
                var resolve=sliceType.GetMethod("Resolve");
                Vector3 outside=matrix.MultiplyPoint3x4(new Vector3(0,0,-.1f));
                var unchanged=(Vector3)resolve.Invoke(null,new object[]{matrix.MultiplyPoint3x4(new Vector3(0,0,-.2f)),outside,Vector3.zero,Vector3.zero,.1f,rotation*Vector3.down,pose,sliceFrames,radii,-.5f,.5f,.1f,0f});
                if(Vector3.Distance(outside,unchanged)>.00001f)throw new Exception("Flat back still inflated to maximum body radius");
                Vector3 rootPoint=matrix.MultiplyPoint3x4(new Vector3(0,0,-.12f));
                var sliceContact=(Vector3)resolve.Invoke(null,new object[]{rootPoint,matrix.MultiplyPoint3x4(Vector3.zero),Vector3.zero,Vector3.zero,.12f,rotation*Vector3.down,pose,sliceFrames,radii,-.5f,.5f,.1f,0f});
                if(Mathf.Abs(Vector3.Distance(rootPoint,sliceContact)-.12f)>.00001f || matrix.inverse.MultiplyPoint3x4(sliceContact).z>-.079f)throw new Exception("Elliptical hair contact failed");
                Debug.Log("HAIR_ELLIPSE_CONTACT_PASS pitch="+pitch+" outsideUnchanged=1 lengthPreserved=1");
            }
            var longRoot=new GameObject("long-first-bone");var longPoints=new[]{Vector3.zero,new Vector3(0,-.18f,0),new Vector3(0,-.36f,0)};
            var longBefore=(Vector3[])longPoints.Clone();var longPrevious=(Vector3[])longPoints.Clone();var longVelocity=Enumerable.Repeat(Vector3.down,3).ToArray();
            int longPinned=(int)scalpType.GetMethod("Pin").Invoke(null,new object[]{longPoints,longPrevious,longVelocity,longBefore,new[]{.18f,.18f},longRoot.transform});
            if(longPinned!=0 || !longPoints.SequenceEqual(longBefore) || longVelocity[1]!=Vector3.down)throw new Exception("Long first hair bone cannot hang freely");
            UnityEngine.Object.DestroyImmediate(longRoot);Debug.Log("LONG_FIRST_HAIR_BONE_PASS pinned=0 velocityPreserved=1");
            var reader=assembly.GetType("MikuPlayerReplacer.PmxReader",true);
            var converter=assembly.GetType("MikuPlayerReplacer.PmxConverter",true);
            foreach(string file in Directory.GetFiles("G:/Subnautica/BepInEx/plugins/PlayerModelReplacer/Models/YYB Hatsune Miku_10th new model","*.pmx"))
            {
                var source=reader.GetMethod("Read").Invoke(null,new object[]{file});
                var converted=converter.GetMethod("Convert").Invoke(null,new[]{source,(object)Path.GetFileNameWithoutExtension(file)});
                ValidateHairDefinitions(converted,Path.GetFileName(file));
                bool hasEyes=(bool)converted.GetType().GetField("HasEyeAnchor").GetValue(converted);
                Vector3 eyePosition=(Vector3)converted.GetType().GetField("EyePosition").GetValue(converted);
                if(!hasEyes || float.IsNaN(eyePosition.y))throw new Exception("PMX eye anchor was not preserved");
                Debug.Log("PMX_EYE_ANCHOR_PASS "+Path.GetFileName(file)+" eye="+eyePosition);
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
            foreach(string folder in new[]{"Nikke-Rapi","琳奈_泳装"})
            {
                string file=Directory.GetFiles("G:/Subnautica/BepInEx/plugins/PlayerModelReplacer/Models/"+folder,"*.pmx",SearchOption.AllDirectories).First();
                var source=reader.GetMethod("Read").Invoke(null,new object[]{file});
                var converted=converter.GetMethod("Convert").Invoke(null,new[]{source,(object)folder});
                ValidateHairDefinitions(converted,folder);
                if(!(bool)converted.GetType().GetField("HasEyeAnchor").GetValue(converted))throw new Exception("Reported model has no eye anchor: "+folder);
                Debug.Log("REPORTED_MODEL_EYE_PASS "+folder+" position="+converted.GetType().GetField("EyePosition").GetValue(converted));
            }
            ValidateSkadiSleeves(assembly,reader,converter);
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
    static void ValidateSkadiSleeves(Assembly assembly,Type reader,Type converter)
    {
        string file=Directory.GetFiles("G:/Subnautica/BepInEx/plugins/PlayerModelReplacer/Models/Skadi the Corrupting Heart","*.pmx",SearchOption.AllDirectories).First();
        var source=reader.GetMethod("Read").Invoke(null,new object[]{file});
        var data=converter.GetMethod("Convert").Invoke(null,new[]{source,(object)"Skadi"});
        Func<object,string,object> get=(obj,name)=>obj.GetType().GetField(name).GetValue(obj);
        var metadata=(IList)get(data,"Bones");var root=new GameObject("skadi-rim-validation");
        var bones=new Transform[metadata.Count];var index=new System.Collections.Generic.Dictionary<string,int>();
        for(int i=0;i<bones.Length;i++)
        {
            var item=metadata[i];string name=(string)get(item,"Name");int parent=(int)get(item,"Parent");
            bones[i]=new GameObject(name).transform;bones[i].SetParent(parent>=0?bones[parent]:root.transform,false);
            bones[i].localPosition=(Vector3)get(item,"LocalPos");bones[i].localRotation=(Quaternion)get(item,"LocalRot");index[name]=i;
        }
        int changed=0;
        foreach(var mesh in (IList)get(data,"Meshes"))
        {
            var slots=(int[])get(mesh,"SubMeshMaterials");var meshTriangles=(int[][])get(mesh,"Indices");var allMaterials=(IList)get(data,"Materials");
            foreach(int slot in Enumerable.Range(0,slots.Length))
                if(((string)get(allMaterials[slots[slot]],"Name")).ToLowerInvariant().Contains("sleeve"))
                    foreach(int v in meshTriangles[slot])
                    {
                        var bw=((BoneWeight[])get(mesh,"Weights"))[v];
                        int[] ids={bw.boneIndex0,bw.boneIndex1,bw.boneIndex2,bw.boneIndex3};float[] ws={bw.weight0,bw.weight1,bw.weight2,bw.weight3};
                        for(int k=0;k<4;k++)if(ws[k]>.001f && (int)get(metadata[ids[k]],"SecondaryMotion")!=0)throw new Exception("Skadi sleeve remains bound to simulated secondary motion");
                    }
            var before=(Vector3[])((Vector3[])get(mesh,"Vertices")).Clone();
            var beforeWeights=(BoneWeight[])((BoneWeight[])get(mesh,"Weights")).Clone();
            changed+=(int)assembly.GetType("MikuPlayerReplacer.SleeveRimBinding").GetMethod("Apply").Invoke(null,new object[]{mesh,get(data,"Materials"),bones,index,root.transform});
            if(!before.SequenceEqual((Vector3[])get(mesh,"Vertices")))throw new Exception("Cuff repair moved authored geometry");
            var slotMaterials=(int[])get(mesh,"SubMeshMaterials");var triangles=(int[][])get(mesh,"Indices");var mats=(IList)get(data,"Materials");
            for(int sub=0;sub<slotMaterials.Length;sub++)
                if(((string)get(mats[slotMaterials[sub]],"Name")).ToLowerInvariant().Contains("glove"))
                    foreach(int v in triangles[sub])if(!beforeWeights[v].Equals(((BoneWeight[])get(mesh,"Weights"))[v]))throw new Exception("Sleeve repair modified glove weights");
            foreach(var weight in (BoneWeight[])get(mesh,"Weights"))
                if(Mathf.Abs(weight.weight0+weight.weight1+weight.weight2+weight.weight3-1)>1e-4f)throw new Exception("Cuff repair broke normalized skin weights");
        }
        if(changed==0)throw new Exception("Skadi wrist rim was not detected");
        UnityEngine.Object.DestroyImmediate(root);Debug.Log("SKADI_SLEEVE_RIM_PASS changed="+changed+" verticesMoved=0 weights=normalized");
    }

    static void ValidateHairGraph(Assembly assembly)
    {
        var solve=assembly.GetType("MikuPlayerReplacer.HairLinkConstraint",true).GetMethod("Corrections");
        foreach(float pitch in new[]{0f,90f,180f})
        {
            Quaternion turn=Quaternion.Euler(pitch,120,35);
            Vector3 offset=new Vector3(1,2,-3),a=offset,b=offset+turn*Vector3.right*.5f;
            for(int i=0;i<200;i++)
            {
                object[] args={a,b,.12f,0f,1f,Vector3.zero,Vector3.zero};solve.Invoke(null,args);
                if((Vector3)args[5]!=Vector3.zero)throw new Exception("Hair graph moves the animated attachment");
                a+=(Vector3)args[5];b+=(Vector3)args[6];
            }
            if(Vector3.Distance(a,b)>.130f || Vector3.Distance(a,b)<.119f)throw new Exception("Hair graph does not converge in rotated body frame");
            object[] weighted={Vector3.zero,turn*Vector3.right*.5f,.12f,1f,3f,Vector3.zero,Vector3.zero};solve.Invoke(null,weighted);
            Vector3 da=(Vector3)weighted[5],db=(Vector3)weighted[6];
            if((da*3+db).magnitude>1e-6f || Vector3.Cross(da,turn*Vector3.right).magnitude>1e-6f)throw new Exception("Hair graph ignores mass or orientation");
            object[] slack={Vector3.zero,turn*Vector3.right*.12f,.12f,1f,1f,Vector3.zero,Vector3.zero};solve.Invoke(null,slack);
            if((Vector3)slack[5]!=Vector3.zero || (Vector3)slack[6]!=Vector3.zero)throw new Exception("Hair graph pumps a resting strand");
        }
        Debug.Log("HAIR_GRAPH_CONSTRAINT_PASS anchor=fixed mass=weighted pitch=0,90,180 convergence=200 restImpulse=0");
    }

    static void ValidateHairDefinitions(object model,string name)
    {
        var bones=(IList)model.GetType().GetField("Bones").GetValue(model);int fixedRoots=0,dynamicBones=0;
        foreach(var bone in bones)
        {
            var type=bone.GetType();int kind=(int)type.GetField("SecondaryMotion").GetValue(bone);
            if((kind&1)==0)continue;
            int mode=(int)type.GetField("AuthoredBodyMode").GetValue(bone);
            float drag=(float)type.GetField("AuthoredDrag").GetValue(bone);
            if(float.IsNaN(drag)||drag<0||drag>1)throw new Exception("Invalid authored damping");
            if(mode==0 || (bool)type.GetField("AuthoredKinematic").GetValue(bone))fixedRoots++;else if(mode>0)dynamicBones++;
        }
        var links=(IList)model.GetType().GetField("HairLinks").GetValue(model);
        foreach(var link in links)
        {
            int a=(int)link.GetType().GetField("A").GetValue(link),b=(int)link.GetType().GetField("B").GetValue(link);
            if(a<0||b<0||a>=bones.Count||b>=bones.Count||a==b)throw new Exception("Invalid hair graph indices");
        }
        Debug.Log("GENERIC_HAIR_DEFINITION_PASS "+name+" kinematic="+fixedRoots+" dynamic="+dynamicBones+" links="+links.Count);
    }

}
