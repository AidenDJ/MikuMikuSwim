using System;using System.Collections;using System.IO;using System.Linq;using System.Reflection;using UnityEditor;using UnityEngine;
public static class ValidatePmxCollisionMasks {
 public static void Run(){try{
 string root=Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).Parent.FullName;var asm=Assembly.LoadFile(Path.Combine(root,"build/adaptive-ik/PlayerModelReplacer.dll"));string catalog="G:/Subnautica/BepInEx/plugins/PlayerModelReplacer/Models";string folder=Directory.GetDirectories(catalog,"*",SearchOption.AllDirectories).First(p=>Path.GetFileName(p)=="Nikke-Rapi");string file=Directory.GetFiles(folder,"*.pmx",SearchOption.AllDirectories).First();var source=asm.GetType("MikuPlayerReplacer.PmxReader").GetMethod("Read").Invoke(null,new object[]{file});int tested=0;
 foreach(var body in (IList)source.GetType().GetField("RigidBodies").GetValue(source)){var t=body.GetType();if((int)t.GetField("Group").GetValue(body)!=7||(int)t.GetField("Mode").GetValue(body)!=2)continue;int excluded=(int)t.GetField("NonCollisionMask").GetValue(body);
 // Fixture independently inspected from the original PMX: group 7 bodies
 // store raw 0xff7f. Bullet includes group 0 but excludes self group 7.
 if(excluded!=0x80||(excluded&1)!=0||(excluded&(1<<7))==0)throw new Exception("PMX included mask interpreted backwards: "+excluded.ToString("X4"));tested++;}
 if(tested!=74)throw new Exception("Unexpected Rapi fixture coverage "+tested);Debug.Log("PMX_COLLISION_MASK_ALL_PASS bodies="+tested+" raw=FF7F excluded=0080 body0=enabled self7=disabled");EditorApplication.Exit(0);
 }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
}
