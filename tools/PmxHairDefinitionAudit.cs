using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Globalization;
class PmxHairDefinitionAudit
{
    static object F(object o,string n){return o.GetType().GetField(n).GetValue(o);}
    static string V(object v,double scale){return string.Join(" ",new[]{"x","y","z"}.SelectAxis(v,scale));}
    static string Q(object value){return "\""+Convert.ToString(value,CultureInfo.InvariantCulture).Replace("\"","\"\"")+"\"";}
    static int Main(string[] args)
    {
        try
        {
            AppDomain.CurrentDomain.AssemblyResolve+=(sender,e)=>{string n=new AssemblyName(e.Name).Name+".dll";foreach(string dir in new[]{Path.GetDirectoryName(args[0]),args[1],args[2]}){string p=Path.Combine(dir,n);if(File.Exists(p))return Assembly.LoadFrom(p);}return null;};
            var asm=Assembly.LoadFrom(args[0]);var source=asm.GetType("MikuPlayerReplacer.PmxReader").GetMethod("Read").Invoke(null,new object[]{args[3]});
            var bodies=(IList)F(source,"RigidBodies");var bones=(IList)F(source,"Bones");var joints=(IList)F(source,"Joints");
            using(var file=new StreamWriter(args[4],false,new System.Text.UTF8Encoding(true)))
            {
                file.WriteLine("joint,bodyA,boneA,modeA,bodyB,boneB,modeB,rotationMinDeg,rotationMaxDeg,jointFrameDeg,moveMinM,moveMaxM,massB,linearDampingB,angularDampingB,frictionB,restitutionB,groupB,excludeMaskB,springTranslation,springRotation");
                foreach(var joint in joints)
                {
                    int a=(int)F(joint,"RigidA"),b=(int)F(joint,"RigidB");if(a<0||b<0||a>=bodies.Count||b>=bodies.Count)continue;
                    var ba=bodies[a];var bb=bodies[b];int ia=(int)F(ba,"Bone"),ib=(int)F(bb,"Bone");
                    string na=ia>=0&&ia<bones.Count?(string)F(bones[ia],"Name"):"none",nb=ib>=0&&ib<bones.Count?(string)F(bones[ib],"Name"):"none";
                    var row=new object[]{F(joint,"Name"),a,na,F(ba,"Mode"),b,nb,F(bb,"Mode"),V(F(joint,"RotationMin"),180/Math.PI),V(F(joint,"RotationMax"),180/Math.PI),V(F(joint,"Rotation"),180/Math.PI),V(F(joint,"MoveMin"),.08),V(F(joint,"MoveMax"),.08),F(bb,"Mass"),F(bb,"MoveDamping"),F(bb,"RotationDamping"),F(bb,"Friction"),F(bb,"Bounce"),F(bb,"Group"),F(bb,"NonCollisionMask"),V(F(joint,"SpringMove"),1),V(F(joint,"SpringRotation"),1)};
                    file.WriteLine(string.Join(",",Array.ConvertAll(row,Q)));
                    if(nb.Contains("劉海")||nb.Contains("刘海")||nb.Contains("側長髮"))Console.WriteLine(nb+" mode="+F(bb,"Mode")+" anchor="+na+" angularDeg=["+row[7]+"]..["+row[8]+"] damping="+row[14]+" spring="+row[20]);
                }
            }
            Console.WriteLine("PMX_AUTHOR_AUDIT_PASS bodies="+bodies.Count+" joints="+joints.Count+" file="+args[4]);return 0;
        }
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
static class AuditAxis
{
    public static string[] SelectAxis(this string[] axes,object vector,double scale){return Array.ConvertAll(axes,a=>(Convert.ToDouble(vector.GetType().GetField(a).GetValue(vector))*scale).ToString("0.####",CultureInfo.InvariantCulture));}
}
