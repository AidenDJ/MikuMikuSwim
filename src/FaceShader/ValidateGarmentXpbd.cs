using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using MikuPlayerReplacer;

public static class ValidateGarmentXpbd
{
    static GarmentXpbd Grid()
    {
        const int cols=7,rows=9;const float size=.07f;
        int count=cols*rows;var p=new Vector3[count];var mass=new float[count];
        var anchors=new int[count];var travel=new float[count];
        var edges=new List<GarmentXpbd.Edge>();var faces=new List<GarmentXpbd.Face>();
        for(int y=0;y<rows;y++)for(int x=0;x<cols;x++)
        {
            int i=y*cols+x;p[i]=new Vector3((x-3)*size,-y*size,0);
            mass[i]=y==0?0:1;anchors[i]=x;travel[i]=y*size*1.03f;
            if(x>0)Edge(edges,p,i-1,i,1e-7f,false);
            if(y>0)Edge(edges,p,i-cols,i,1e-7f,false);
            if(y>1)Edge(edges,p,i-2*cols,i,4e-4f,true);
            if(x>1)Edge(edges,p,i-2,i,4e-4f,true);
            if(x>0&&y>0)
            {
                Edge(edges,p,i-cols-1,i,4e-6f,false);
                Edge(edges,p,i-cols,i-1,4e-6f,false);
                faces.Add(new GarmentXpbd.Face{A=i-cols-1,B=i-cols,C=i});
                faces.Add(new GarmentXpbd.Face{A=i-cols-1,B=i,C=i-1});
            }
        }
        return new GarmentXpbd(p,mass,anchors,travel,edges.ToArray(),faces.ToArray()){Frequency=120};
    }
    static void Edge(List<GarmentXpbd.Edge> e,Vector3[] p,int a,int b,float c,bool bend)
    {e.Add(new GarmentXpbd.Edge{A=a,B=b,Rest=Vector3.Distance(p[a],p[b]),Compliance=c,Bend=bend});}
    static GarmentXpbd.Medium Medium(bool wet)
    {return new GarmentXpbd.Medium{DryInterior=!wet,WaterY=100,AirGravity=9.81f,WetGravity=.8f,AirDrag=.36f,WetDrag=20,Stiffness=1};}
    static void Require(bool condition,string message){if(!condition)throw new Exception(message);}
    static float Error(GarmentXpbd g)
    {
        float error=0;foreach(var e in g.Edges)if(!e.Bend)error=Mathf.Max(error,Mathf.Abs(Vector3.Distance(g.Positions[e.A],g.Positions[e.B])/e.Rest-1));return error;
    }
    public static void Run()
    {
        try
        {
            Vector3 reference=Vector3.zero;
            foreach(int hz in new[]{120,60,30,15})
            {
                var g=Grid();var m=Medium(true);m.WaterVelocity=new Vector3(0,0,-2);
                var watch=System.Diagnostics.Stopwatch.StartNew();
                for(int frame=0;frame<hz*5;frame++)g.Step(1f/hz,m,false,0,null);
                float error=Error(g);Vector3 tip=g.Positions[g.Positions.Length-1];
                if(hz==120)reference=tip;
                Require(error<.07f,"Cloth stretch: "+error);
                Require(Vector3.Distance(reference,tip)<.035f,"Frame-rate response mismatch: "+hz+" "+Vector3.Distance(reference,tip));
                Require(tip.z<-.05f,"Water flow does not move the cloth");
                Debug.Log("GARMENT_GRID hz="+hz+" stretch="+error+" tip="+tip+" msPerFrame="+watch.Elapsed.TotalMilliseconds/(hz*5));
            }
            var air=Grid();var dry=Medium(false);
            for(int i=0;i<1200;i++)air.Step(1f/120,dry,false,0,null);
            Require(air.Sleeping,"Dry stationary cloth fails to sleep");
            for(int i=0;i<air.Targets.Length;i++)air.Targets[i]+=Vector3.forward*.05f;
            air.Step(1f/60,dry,false,0,null);Require(!air.Sleeping,"Moving anchor did not wake cloth");
            Debug.Log("GARMENT_SLEEP_WAKE_PASS");
            var falling=Grid();for(int j=0;j<falling.Targets.Length;j++){falling.Targets[j]=Quaternion.Euler(80,0,0)*falling.Targets[j];falling.Positions[j]=falling.Targets[j];}var original=(Vector3[])falling.Targets.Clone();float height=0,velocity=0;
            for(int i=0;i<120;i++)
            {
                velocity-=9.81f/120;height+=velocity/120;
                for(int j=0;j<original.Length;j++)falling.Targets[j]=original[j]+Vector3.up*height;
                falling.Step(1f/120,dry,true,0,null);
            }
            float lift=falling.Positions[falling.Positions.Length-1].y-original[original.Length-1].y-height;
            Require(lift>.015f,"Falling cloth does not lift relative to its attachment: "+lift);
            Debug.Log("GARMENT_FREEFALL_PASS lift="+lift);
            var collision=Grid();var wet=Medium(true);wet.WaterVelocity=new Vector3(0,0,-1);
            Vector3 center=new Vector3(0,-.3f,-.1f);const float radius=.16f;
            Action<GarmentXpbd> collide=g=>{for(int i=0;i<g.Positions.Length;i++)if(g.MassInverse[i]>0){var d=g.Positions[i]-center;float length=d.magnitude;if(length<radius)g.Positions[i]=center+(length>1e-8f?d/length:Vector3.forward)*radius;}};
            for(int i=0;i<600;i++)collision.Step(1f/60,wet,false,0,collide);
            float penetration=0,speed=0;
            for(int i=0;i<collision.Positions.Length;i++)if(collision.MassInverse[i]>0){penetration=Mathf.Max(penetration,radius-Vector3.Distance(collision.Positions[i],center));speed=Mathf.Max(speed,collision.Velocities[i].magnitude);}
            Require(penetration<.0001f,"Contact penetration: "+penetration);
            Require(speed<4,"Contact adds runaway velocity: "+speed);
            Debug.Log("GARMENT_CONTACT_PASS penetration="+penetration+" speed="+speed);
            var surface=Grid();var mixed=Medium(true);mixed.WaterY=-.2f;
            for(int i=0;i<240;i++){mixed.WaterY=.2f*Mathf.Sin(i*.04f);surface.Step(1f/30,mixed,true,i,null);}
            foreach(var p in surface.Positions)Require(!float.IsNaN(p.x)&&!float.IsInfinity(p.y),"Waterline transition diverged");
            for(int i=0;i<surface.Enabled.Length;i++)surface.Enabled[i]=false;
            surface.Step(1f/60,mixed,true,0,null);
            for(int i=0;i<surface.Positions.Length;i++)Require(Vector3.Distance(surface.Positions[i],surface.Targets[i])<1e-6f,"Disabled cloth did not restore targets");
            Debug.Log("GARMENT_SURFACE_TOGGLE_PASS");
            Debug.Log("GARMENT_XPBD_ALL_PASS");EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
}
