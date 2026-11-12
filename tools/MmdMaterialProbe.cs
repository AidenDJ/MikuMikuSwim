using System;
namespace MikuPlayerReplacer
{
    internal static class MmdMaterialProbe
    {
        public static void Main(string[] args)
        {
            var source=PmxReader.Read(args[0]);
            var original=(UnityEngine.Vector3[])source.Normals.Clone();
            var model=PmxConverter.Convert(source,"material-check");
            int faces=0;
            for(int i=0;i<source.Materials.Count;i++)
            {
                var material=source.Materials[i];var converted=model.Materials[i];
                if(material.Name=="顔"||material.Name=="顔エッジ")
                {
                    if(material.SharedToon||material.ToonIndex!=-1||(material.Flags&8)!=0||!converted.FlatFace)
                        throw new Exception("Face author settings not retained");
                    faces++;
                }
                if(material.Name=="体" && converted.FlatFace)throw new Exception("Body made flat");
                if(material.Name=="頭髪" && (material.ToonIndex<0||string.IsNullOrEmpty(material.ToonTexture)||converted.FlatFace))
                    throw new Exception("Authored hair toon definition lost");
            }
            if(faces!=2)throw new Exception("Expected both Lat face materials");
            for(int i=0;i<original.Length;i++)
                if(original[i].x!=source.Normals[i].x||original[i].y!=source.Normals[i].y||original[i].z!=source.Normals[i].z)
                    throw new Exception("Source normals modified");
            Console.WriteLine("LAT_MMD_MATERIALS=PASS faces="+faces+" normals=original");
        }
    }
}
