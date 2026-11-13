using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections;
using UnityEngine;
using UnityEditor;

public static class ValidateSoftBones
{
    public static void Run()
    {
        try
        {
            string workspace=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;
            AppDomain.CurrentDomain.AssemblyResolve+=(sender,args)=>{
                string name=new AssemblyName(args.Name).Name+".dll";
                foreach(string dir in new[]{"G:/Subnautica/BepInEx/core","G:/Subnautica/Subnautica_Data/Managed"})
                    if(File.Exists(Path.Combine(dir,name)))return Assembly.LoadFile(Path.Combine(dir,name));return null;};
            Validate(Assembly.LoadFile(Path.Combine(workspace,"build/adaptive-ik/PlayerModelReplacer.dll")));
            EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    public static void Validate(Assembly assembly)
    {
        var settings=assembly.GetType("MikuPlayerReplacer.SoftBoneSettings",true);
        var solver=assembly.GetType("MikuPlayerReplacer.SoftBoneMotion",true);
        var identify=settings.GetMethod("Identify");
        foreach(string n in new[]{"Ear_L","Ear_R.004","J_Sec_L_Ear1","左耳","Breast_1.L","左胸"})
            if((int)identify.Invoke(null,new object[]{n})==0)throw new Exception("Missed soft bone "+n);
        foreach(string n in new[]{"Chest","UpperChest","Back_Hair","hear.001","Fish Bone Earring","Hat"})
            if((int)identify.Invoke(null,new object[]{n})!=0)throw new Exception("Misclassified "+n);
        foreach(int kind in new[]{1,2})foreach(int fps in new[]{30,60,144})foreach(bool swim in new[]{false,true})
        {
            var root=new GameObject("soft-test");var bone=new GameObject("bone").transform;bone.SetParent(root.transform,false);
            bone.localPosition=new Vector3(.03f,.12f,.05f);bone.localRotation=Quaternion.Euler(11,-7,3);
            var rest=bone.localRotation;var pos=bone.localPosition;var scale=bone.localScale;
            var profile=settings.GetMethod("Create").Invoke(null,new object[]{kind,.5f});
            var motion=Activator.CreateInstance(solver,new object[]{bone,profile,Vector3.forward,0});
            var step=solver.GetMethod("Step");float max=0,constant=0,dt=1f/fps;
            for(int i=0;i<fps*9;i++)
            {
                float t=i*dt;
                root.transform.position=new Vector3(t<3?Mathf.Sin(t*11)*.08f:0,t<3?Mathf.Sin(t*13)*.035f:0,Mathf.Min(t,6)*5);
                root.transform.rotation=Quaternion.Euler(swim?90:0,t<3?Mathf.Sin(t*4)*50:0,t<3?Mathf.Sin(t*7)*5:0);
                step.Invoke(motion,new object[]{dt,true});
                float angle=Quaternion.Angle(rest,bone.localRotation);max=Mathf.Max(max,angle);
                if(angle>(kind==1?12.02f:22.02f) || float.IsNaN(angle))throw new Exception("Unbounded soft motion");
                if(bone.localPosition!=pos || bone.localScale!=scale)throw new Exception("Soft bone stretched");
                if(t>5 && t<5.9f)constant=Mathf.Max(constant,angle);
            }
            if(max<.05f || constant>.08f || Quaternion.Angle(rest,bone.localRotation)>.08f)throw new Exception("No response or did not settle: "+max+" "+constant);
            root.transform.position+=Vector3.one*10;step.Invoke(motion,new object[]{dt,true});
            if(Quaternion.Angle(rest,bone.localRotation)>.02f)throw new Exception("Teleport left spring impulse");
            step.Invoke(motion,new object[]{dt,false});
            if(Quaternion.Angle(rest,bone.localRotation)>.02f)throw new Exception("Disabled soft bone moved");
            Debug.Log("SOFT_RESPONSE_PASS kind="+kind+" fps="+fps+" swim="+swim+" maxDeg="+max+" constantSpeedDeg="+constant+" stretch=0");
            UnityEngine.Object.DestroyImmediate(root);
        }
        var read=assembly.GetType("MikuPlayerReplacer.PmxReader",true).GetMethod("Read");
        var converter=assembly.GetType("MikuPlayerReplacer.PmxConverter",true);
        Func<string,object> create=n=>Activator.CreateInstance(assembly.GetType("MikuPlayerReplacer."+n,true));
        Action<object,string,object> set=(o,n,v)=>o.GetType().GetField(n).SetValue(o,v);
        var fixture=create("PmxData");var torso=create("PmxBone");var breast=create("PmxBone");
        set(torso,"Name","上半身2");set(breast,"Name","左胸");set(breast,"Parent",0);
        var fixtureBones=(IList)fixture.GetType().GetField("Bones").GetValue(fixture);fixtureBones.Add(torso);fixtureBones.Add(breast);
        var anchor=create("PmxRigidBody");set(anchor,"Bone",0);
        var body=create("PmxRigidBody");set(body,"Bone",1);set(body,"Mode",1);
        var bodies=(IList)fixture.GetType().GetField("RigidBodies").GetValue(fixture);bodies.Add(anchor);bodies.Add(body);
        Func<Array> classify=()=>(Array)converter.GetMethod("BuildSoftMotion").Invoke(null,new[]{fixture});
        if(classify().GetValue(1)!=null)throw new Exception("Unattached body gained soft motion");
        var joint=create("PmxJoint");set(joint,"RigidA",0);set(joint,"RigidB",1);set(joint,"RotationMax",Vector3.one);
        ((IList)fixture.GetType().GetField("Joints").GetValue(fixture)).Add(joint);
        if(classify().GetValue(1)==null || classify().GetValue(0)!=null)throw new Exception("Authored joint classification failed");
        set(body,"Mode",0);if(classify().GetValue(1)!=null)throw new Exception("Static MMD bone gained physics");
        set(body,"Mode",1);set(joint,"RotationMax",Vector3.zero);
        if((float)settings.GetField("Limit").GetValue(classify().GetValue(1))!=0f)throw new Exception("Locked MMD joint gained swing");
        Debug.Log("PMX_SOFT_OPT_IN_PASS static=unchanged unjoined=unchanged humanoid=unchanged locked=0");
        foreach(int kind in new[]{1,2})
        {
            var root=new GameObject("soft-limit");var bone=new GameObject("soft").transform;bone.SetParent(root.transform,false);
            var profile=settings.GetMethod("Create").Invoke(null,new object[]{kind,0f});
            var motion=Activator.CreateInstance(solver,new object[]{bone,profile,Vector3.forward,0});float max=0;
            for(int i=0;i<=40;i++)
            {
                float t=i/60f;root.transform.position=new Vector3(25*t*t,0,0);
                solver.GetMethod("Step").Invoke(motion,new object[]{1f/60,true});
                max=Mathf.Max(max,Quaternion.Angle(Quaternion.identity,bone.localRotation));
            }
            float limit=kind==1?12:22;
            if(max>limit+.03f || max<limit*.9f)throw new Exception("Soft angle limit was not exercised: "+max);
            root.transform.position+=Vector3.one*20;solver.GetMethod("Step").Invoke(motion,new object[]{1f/60,true});
            if(Quaternion.Angle(Quaternion.identity,bone.localRotation)>.03f)throw new Exception("Saturated spring survived teleport");
            UnityEngine.Object.DestroyImmediate(root);Debug.Log("SOFT_SATURATION_PASS kind="+kind+" maxDeg="+max);
        }
        string models="G:/Subnautica/BepInEx/plugins/PlayerModelReplacer/Models";
        int total=0,matched=0;
        foreach(string folder in new[]{"拟花夜蛉ver1.2","芙宁娜","Nikke-Anis"})
        {
            string file=Directory.GetFiles(Path.Combine(models,folder),"*.pmx",SearchOption.AllDirectories).FirstOrDefault();
            if(file==null)continue;
            var pmx=read.Invoke(null,new object[]{file});
            var profiles=(Array)converter.GetMethod("BuildSoftMotion").Invoke(null,new object[]{pmx});
            int count=profiles.Cast<object>().Count(p=>p!=null);matched+=count;total++;
            if(count>0)
            {
                var data=converter.GetMethod("Convert").Invoke(null,new[]{pmx,(object)Path.GetFileNameWithoutExtension(file)});
                var bones=(IList)data.GetType().GetField("Bones").GetValue(data);
                int kept=bones.Cast<object>().Count(b=>b.GetType().GetField("SoftMotion").GetValue(b)!=null);
                if(kept!=count)throw new Exception("PMX conversion dropped soft bones");
                Debug.Log("PMX_SOFT_BONES_PASS "+Path.GetFileName(file)+" authored="+count+" retained="+kept);
            }
            else Debug.Log("PMX_SOFT_BONES_PASS "+Path.GetFileName(file)+" authored=0 unchanged");
        }
        if(total==0 || matched==0)throw new Exception("No authored PMX soft rig was tested");
        Debug.Log("SOFT_BONES_ALL_PASS cases=12 pmxModels="+total+" authoredBones="+matched);
    }
}
