using System;
using System.IO;
using UnityEngine;
namespace MikuPlayerReplacer
{
    internal static class CompatibilityBatchProbe
    {
        public static void Main(string[] args)
        {
            try { Run(args); }
            catch(Exception e) { Console.WriteLine("FAILED "+e.GetType().FullName+" "+e.Message+"\n"+e.StackTrace); Environment.ExitCode=1; }
        }
        private static void Run(string[] args)
        {
            Console.OutputEncoding = new System.Text.UTF8Encoding(false);
            int count=0;
            foreach(string path in File.ReadAllLines(args[0]))
            {
                bool vrm=Path.GetExtension(path).Equals(".vrm",StringComparison.OrdinalIgnoreCase);
                PmxData source=vrm?VrmReader.Read(path,180f,true):PmxReader.Read(path);
                ModelData model=PmxConverter.Convert(source,"compatibility-batch");
                if(vrm && source.VrmSpringDefined)
                {
                    int[] kinds=PmxConverter.ClassifySecondaryMotion(source);
                    for(int i=0;i<kinds.Length;i++)
                        if(kinds[i]!=0 && !source.Springs.ContainsKey(i)) throw new Exception("Undeclared spring simulated");
                    int carried=0;
                    foreach(BoneData bone in model.Bones)if(bone.Spring!=null)carried++;
                    if(carried!=source.Springs.Count)throw new Exception("Authored spring bone lost");
                    if(!model.HasAuthoredSpringDefinition)throw new Exception("Spring authority flag lost");
                    foreach(NativeSpring spring in source.Springs.Values)
                    {
                        if(float.IsNaN(spring.Drag)||spring.Drag<0||spring.Drag>1
                            ||float.IsNaN(spring.Stiffness)||spring.Stiffness<0
                            ||float.IsNaN(spring.Radius)||spring.Radius<0)
                            throw new Exception("Invalid native spring parameters");
                        foreach(NativeSpringCollider collider in spring.Colliders)
                            if(!model.Bones.Exists(b=>b.Name==collider.BoneName))
                                throw new Exception("Authored collider anchor lost: "+collider.BoneName);
                    }
                    Console.WriteLine("SPRINGS declared="+source.Springs.Count+" carried="+carried);
                }
                if(model.VrmSource!=vrm) throw new Exception("Source format flag lost");
                int vertices=0;
                foreach(MeshData mesh in model.Meshes)
                {
                    vertices+=mesh.Vertices.Length;
                    foreach(BoneWeight w in mesh.Weights)
                    {
                        float sum=w.weight0+w.weight1+w.weight2+w.weight3;
                        if(float.IsNaN(sum)||Math.Abs(sum-1f)>.001f) throw new Exception("Invalid skin weight: "+path);
                        int[] indices={w.boneIndex0,w.boneIndex1,w.boneIndex2,w.boneIndex3};
                        foreach(int index in indices) if(index<0||index>=model.Bones.Count) throw new Exception("Invalid bone index");
                    }
                }
                if(vertices==0) throw new Exception("Empty mesh");
                // Verify that the numbered upper-arm helpers really increase
                // the driven upper-arm skin, instead of remaining on clavicles.
                if(path.IndexOf("HDO IA",StringComparison.OrdinalIgnoreCase)>=0)
                {
                    for(int side=0;side<2;side++)
                    {
                        string target=side==0?"shoulder_L":"shoulder_R";
                        int bone=model.Bones.FindIndex(b=>b.Name==target);
                        float total=0;
                        foreach(MeshData mesh in model.Meshes) foreach(BoneWeight w in mesh.Weights)
                        { if(w.boneIndex0==bone)total+=w.weight0; if(w.boneIndex1==bone)total+=w.weight1;
                          if(w.boneIndex2==bone)total+=w.weight2; if(w.boneIndex3==bone)total+=w.weight3; }
                        if(total<300)throw new Exception("Numbered arm helper not carried: "+target);
                    }
                }
                Console.WriteLine("PASS "+Path.GetFileName(path)+" vertices="+vertices+" bones="+model.Bones.Count+" vrm="+vrm);
                count++;
            }
            Console.WriteLine("BATCH_PASS="+count);
        }
    }
}
