using System;
using UnityEngine;
namespace MikuPlayerReplacer
{
    internal static class VrmLatStabilityProbe
    {
        private static float Distance(Vector3 a,Vector3 b)
        {float x=a.x-b.x,y=a.y-b.y,z=a.z-b.z;return (float)Math.Sqrt(x*x+y*y+z*z);}
        private static void Check(bool value,string message){if(!value)throw new Exception(message);}
        public static void Main(string[] args)
        {
            var random=new System.Random(72);
            for(int i=0;i<10000;i++)
            {
                float angle=(float)(random.NextDouble()*Math.PI*2),length=.01f+(float)random.NextDouble();
                var point=new Vector3(length*(float)Math.Cos(angle),length*(float)Math.Sin(angle),0);
                var center=new Vector3((float)random.NextDouble(),(float)random.NextDouble(),.1f);
                float radius=(float)random.NextDouble()*1.5f;bool contact;
                var result=SpringSphere.Resolve(Vector3.zero,point,center,length,radius,new Vector3(0,-1,0),out contact);
                Check(Distance(result,Vector3.zero)>0,"Finite result");
                Check(Math.Abs(Distance(result,Vector3.zero)-length)<2e-5,"Length changed");
                if(Distance(center,Vector3.zero)+length>radius+1e-6)
                    Check(Distance(result,center)>=radius-2e-5,"Feasible collider penetration");
                bool again;var repeated=SpringSphere.Resolve(Vector3.zero,result,center,length,radius,new Vector3(0,-1,0),out again);
                Check(Distance(result,repeated)<2e-5,"Contact drift");
            }
            Console.WriteLine("SPHERE_LENGTH_CONTACT=PASS cases=10000");
        }
    }
}
