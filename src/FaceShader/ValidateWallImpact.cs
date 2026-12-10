using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class ValidateWallImpact
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
    static object Field(object obj,string name)=>obj.GetType().GetField(name,Flags).GetValue(obj);
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    struct Result{public float Offset,Spread;}
    static Result Strike(Type type,Transform actor,float size,Vector3 velocity)
    {
        var water=Activator.CreateInstance(type,Flags,null,new object[]{actor},null);
        try
        {
            var point=new Vector3(.27f,.28f,0);
            Check((bool)type.GetMethod("TraceImpact").Invoke(water,new object[]{point-velocity*.1f,point+velocity*.1f,size,velocity}),"No wall hit");
            float total=0,offset=0,moment=0;float cellArea=(float)type.GetField("Area",BindingFlags.NonPublic|BindingFlags.Static).GetRawConstantValue();
            foreach(var p in (IList)Field(water,"patches"))
            {
                var t=(Transform)Field(p,"Transform");var depth=(float[])Field(p,"Depth");
                int n=(int)Math.Sqrt(depth.Length);
                for(int i=0;i<depth.Length;i++)
                {
                    if(depth[i]<=0)continue;
                    Vector3 delta=t.TransformPoint(new Vector3(2*(i%n+.5f)/n-1,2*(i/n+.5f)/n-1,0))-point;
                    total+=depth[i];offset+=depth[i]*delta.x;moment+=depth[i]*delta.sqrMagnitude;
                }
            }
            float expected=Mathf.PI*size*size*size/6;
            Check(Math.Abs(total*cellArea-expected)<expected*.001f,"Impact volume mismatch");
            return new Result{Offset=offset/total,Spread=Mathf.Sqrt(moment/total)};
        }
        finally{((IDisposable)water).Dispose();}
    }
    public static void Run()
    {
        string dir=Path.GetFullPath(Path.Combine(Application.dataPath,"../../legacy-impact"));
        AppDomain.CurrentDomain.AssemblyResolve+=(s,a)=>{
            foreach(var root in new[]{dir,"G:/Subnautica/BepInEx/core","G:/Subnautica/Subnautica_Data/Managed"})
            {
                var p=Path.Combine(root,new AssemblyName(a.Name).Name+".dll");
                if(File.Exists(p))return Assembly.LoadFile(p);
            }return null;
        };
        var asm=Assembly.LoadFile(Path.Combine(dir,"MMS.Player.Audit.dll"));
        var type=asm.GetType("MikuPlayerReplacer.WetGroundPuddles",true);
        var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.transform.position=Vector3.forward*.05f;wall.transform.localScale=new Vector3(5,5,.1f);
        Physics.SyncTransforms();var actor=new GameObject("impact test").transform;
        var small=Strike(type,actor,.005f,Vector3.forward);
        var large=Strike(type,actor,.018f,Vector3.forward*4);
        var slow=Strike(type,actor,.012f,Vector3.forward*.4f);
        var fast=Strike(type,actor,.012f,Vector3.forward*4);
        var left=Strike(type,actor,.018f,new Vector3(-3,0,2));
        var right=Strike(type,actor,.018f,new Vector3(3,0,2));
        Check(large.Spread>small.Spread*1.4f && fast.Spread>slow.Spread*1.15f,"Size or speed did not change spread");
        Check(left.Offset<-.003f && right.Offset>.003f,"Momentum did not reverse the footprint");
        Debug.Log("WALL_IMPACT_PASS small="+small.Spread+" large="+large.Spread+" slow="+slow.Spread+" fast="+fast.Spread+" left="+left.Offset+" right="+right.Offset);
    }
}
