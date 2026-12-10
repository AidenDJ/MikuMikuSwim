using System;using System.Collections.Generic;using System.Threading.Tasks;using UnityEngine;
namespace MikuPlayerReplacer {
 internal sealed class SurfaceDrainage {
  sealed class KeyHash:IEqualityComparer<long>{public bool Equals(long a,long b){return a==b;}public int GetHashCode(long v){unchecked{ulong x=(ulong)v;x^=x>>33;x*=0xff51afd7ed558ccdUL;x^=x>>33;return (int)x;}}}
  public sealed class Track {public int Node,Next=-1,Face,Steps,Generation;public float Radius,T,Time,TrailDistance,FlowPhase;public bool Outlet,Initialized;public Vector3 Bary,Position,Normal,Velocity,RelativeVelocity,AnchorVelocity,Acceleration;public readonly int[] Trail=new int[8];public readonly Vector3[] TrailBary=new Vector3[8];}
  public readonly SkinnedMeshRenderer Source;readonly Vector3[] positions,normals;readonly BoneWeight[] weights;readonly Transform[] bones;readonly Matrix4x4[] matrices,binds;readonly int[] triangles;readonly float[] rough;Task build;int[] representative,neighbors,incidentOffset,incidents;
  Vector3[] worldPoints,worldNormals;int[] pointEpoch,normalEpoch,matrixEpoch;int epoch;
  WaterSurfaceContacts contacts;
  public bool TraceContact(Vector3 from,Vector3 to,int skipFace,ref float fraction,out int face,out Vector3 barycentric)
  {
   if(Ready&&contacts!=null)return contacts.Trace(from,to,epoch,skipFace,ref fraction,out face,out barycentric);
   face=-1;barycentric=Vector3.zero;return false;
  }
  public bool Ready{get{if(build.IsFaulted)throw new InvalidOperationException("Surface topology",build.Exception);return build.IsCompleted;}}
  public SurfaceDrainage(SkinnedMeshRenderer source){Source=source;var mesh=source.sharedMesh;positions=mesh.vertices;normals=mesh.normals;weights=mesh.boneWeights;bones=source.bones;binds=mesh.bindposes;matrices=new Matrix4x4[bones.Length];triangles=mesh.triangles;rough=new float[positions.Length];var mats=source.sharedMaterials;for(int s=0;s<mesh.subMeshCount;s++){var m=s<mats.Length?mats[s]:null;float r=m!=null&&m.HasProperty("_Glossiness")?1-m.GetFloat("_Glossiness"):.6f;foreach(int v in mesh.GetTriangles(s))rough[v]=r;}
   build=Task.Run(()=>{representative=new int[positions.Length];var weld=new Dictionary<Vector3Int,int>();for(int i=0;i<positions.Length;i++){var p=positions[i];var key=new Vector3Int((int)Math.Round(p.x*10000),(int)Math.Round(p.y*10000),(int)Math.Round(p.z*10000));int v;if(!weld.TryGetValue(key,out v)){v=i;weld.Add(key,v);}representative[i]=v;}neighbors=new int[triangles.Length];for(int i=0;i<neighbors.Length;i++)neighbors[i]=-1;var edges=new Dictionary<long,int>(new KeyHash());var degree=new int[positions.Length];for(int f=0;f<triangles.Length/3;f++)for(int j=0;j<3;j++){degree[representative[triangles[f*3+j]]]++;int a=representative[triangles[f*3+(j+1)%3]],b=representative[triangles[f*3+(j+2)%3]];if(a==b)continue;long key=((long)Math.Min(a,b)<<32)|(uint)Math.Max(a,b);int prev;if(edges.TryGetValue(key,out prev)){if(neighbors[prev]<0){neighbors[prev]=f;neighbors[f*3+j]=prev/3;}}else edges.Add(key,f*3+j);}incidentOffset=new int[positions.Length+1];for(int i=0;i<positions.Length;i++)incidentOffset[i+1]=incidentOffset[i]+degree[i];incidents=new int[triangles.Length];var cursor=(int[])incidentOffset.Clone();for(int f=0;f<triangles.Length/3;f++)for(int j=0;j<3;j++)incidents[cursor[representative[triangles[f*3+j]]]++]=f;contacts=new WaterSurfaceContacts(this,positions,weights,binds,bones,triangles);});Refresh();
  }
  public void Refresh(){if(worldPoints==null){worldPoints=new Vector3[positions.Length];worldNormals=new Vector3[positions.Length];pointEpoch=new int[positions.Length];normalEpoch=new int[positions.Length];matrixEpoch=new int[bones.Length];}if(epoch==int.MaxValue){Array.Clear(pointEpoch,0,pointEpoch.Length);Array.Clear(normalEpoch,0,normalEpoch.Length);Array.Clear(matrixEpoch,0,matrixEpoch.Length);epoch=0;}epoch++;}
  Vector3 Skin(int v,bool normal){if(normal?normalEpoch[v]==epoch:pointEpoch[v]==epoch)return normal?worldNormals[v]:worldPoints[v];var w=v<weights.Length?weights[v]:default(BoneWeight);Vector3 p=normal?(v<normals.Length?normals[v]:Vector3.up):positions[v];Vector3 sum=w.weight0+w.weight1+w.weight2+w.weight3>0?Vector3.zero:(normal?Source.transform.TransformDirection(p):Source.transform.TransformPoint(p));Add(ref sum,w.boneIndex0,w.weight0,p,normal);Add(ref sum,w.boneIndex1,w.weight1,p,normal);Add(ref sum,w.boneIndex2,w.weight2,p,normal);Add(ref sum,w.boneIndex3,w.weight3,p,normal);if(normal){worldNormals[v]=sum.normalized;normalEpoch[v]=epoch;return worldNormals[v];}worldPoints[v]=sum;pointEpoch[v]=epoch;return sum;}
  void Add(ref Vector3 sum,int b,float w,Vector3 p,bool normal){if(w<=0||b<0||b>=matrices.Length||b>=binds.Length)return;if(matrixEpoch[b]!=epoch){matrices[b]=bones[b]!=null?bones[b].localToWorldMatrix*binds[b]:Source.transform.localToWorldMatrix;matrixEpoch[b]=epoch;}sum+=(normal?matrices[b].MultiplyVector(p):matrices[b].MultiplyPoint3x4(p))*w;}
  public Vector3 Point(int v){return Skin(v,false);}public Vector3 Normal(int v){return Skin(v,true);}
  public Vector3 FaceCentre(int face){return At(face,Vector3.one/3);}
  Vector3 At(int face,Vector3 bary){return Point(triangles[face*3])*bary.x+Point(triangles[face*3+1])*bary.y+Point(triangles[face*3+2])*bary.z;}
  Vector3 N(int face,Vector3 bary){return (Normal(triangles[face*3])*bary.x+Normal(triangles[face*3+1])*bary.y+Normal(triangles[face*3+2])*bary.z).normalized;}
  Vector3 Bary(int face,Vector3 p){Vector3 a=Point(triangles[face*3]),u=Point(triangles[face*3+1])-a,v=Point(triangles[face*3+2])-a,w=p-a;float aa=Vector3.Dot(u,u),bb=Vector3.Dot(u,v),cc=Vector3.Dot(v,v),d=aa*cc-bb*bb;if(Mathf.Abs(d)<1e-14f)return new Vector3(1,0,0);float y=(cc*Vector3.Dot(w,u)-bb*Vector3.Dot(w,v))/d,z=(aa*Vector3.Dot(w,v)-bb*Vector3.Dot(w,u))/d;return new Vector3(1-y-z,y,z);}
  public Track Start(int vertex){var t=new Track();Reset(t,vertex);return t;}
  public int[] SeedFaces(int count){int faces=triangles.Length/3;count=Math.Min(count,faces);var cumulative=new float[faces];float area=0;for(int f=0;f<faces;f++){int k=f*3;area+=Vector3.Cross(positions[triangles[k+1]]-positions[triangles[k]],positions[triangles[k+2]]-positions[triangles[k]]).magnitude;cumulative[f]=area;}var result=new int[count];int cursor=0;for(int i=0;i<count;i++){float target=area*(i+.5f)/count;while(cursor<faces-1&&cumulative[cursor]<target)cursor++;result[i]=cursor;}return result;}
  public Track StartFace(int face){var t=new Track();ResetFace(t,face);return t;}
  public void ResetFace(Track t,int face){t.Node=triangles[face*3];t.Face=face;t.Generation++;float a=.22f+.2f*(.5f+.5f*Mathf.Sin(t.Node*.73f+t.Generation*1.73f)),b=.22f+.2f*(.5f+.5f*Mathf.Sin(t.Node*.31f+t.Generation*2.39f));t.Bary=new Vector3(a,b,1-a-b);t.Outlet=false;t.Initialized=false;t.RelativeVelocity=t.AnchorVelocity=t.Acceleration=Vector3.zero;t.Steps=0;t.Time=t.TrailDistance=0;t.Position=At(face,t.Bary);t.Normal=N(face,t.Bary);for(int i=0;i<8;i++){t.Trail[i]=face;t.TrailBary[i]=t.Bary;}}
  public void Reset(Track t,int vertex){int rep=representative[vertex],face=incidentOffset[rep]<incidentOffset[rep+1]?incidents[incidentOffset[rep]]:0;float best=-float.MaxValue;Vector3 p=Point(vertex);for(int k=incidentOffset[rep];k<incidentOffset[rep+1];k++){int f=incidents[k];Vector3 centre=At(f,Vector3.one/3);float score=Vector3.Dot((centre-p).normalized,Vector3.down);if(score>best){best=score;face=f;}}t.Node=vertex;t.Face=face;t.Bary=Bary(face,p)*.9998f+Vector3.one*(.0002f/3);t.Outlet=false;t.Initialized=false;t.RelativeVelocity=t.AnchorVelocity=t.Acceleration=Vector3.zero;t.Steps=0;t.Time=t.TrailDistance=0;t.Position=At(face,t.Bary);t.Normal=N(face,t.Bary);for(int i=0;i<8;i++){t.Trail[i]=face;t.TrailBary[i]=t.Bary;}}
  public Track StartAttached(Track source,float radius){var t=StartFace(source.Face);t.Bary=source.Bary;t.Position=At(t.Face,t.Bary);t.Normal=N(t.Face,t.Bary);t.Radius=radius;for(int k=0;k<8;k++){t.Trail[k]=t.Face;t.TrailBary[k]=t.Bary;}return t;}
  public Track StartAttachedWithPhase(Track source,float radius,float flowPhase)
  {
   var track=StartAttached(source,radius);
   track.FlowPhase=flowPhase;
   return track;
  }
  public Track StartRunoff(Track source,float radius,float phase,System.Random random)
  {
   int face=source.Face;
   Vector3 origin=source.Position;
   int steps=random.Next(2,9);
   for(int i=0;i<steps;i++)
   {
    int next=neighbors[face*3+random.Next(3)];
    if(next>=0&&(FaceCentre(next)-origin).sqrMagnitude<.0144f)face=next;
   }
   float a=(float)random.NextDouble(),b=(float)random.NextDouble();
   if(a+b>1){a=1-a;b=1-b;}
   var track=StartAt(face,new Vector3(a,b,1-a-b),radius,phase,source.RelativeVelocity);
   return track;
  }

  public Track StartAt(int face,Vector3 barycentric,float radius,float phase,Vector3 velocity)
  {
   var track=StartFace(face);
   track.Bary=barycentric*.9997f+Vector3.one*.0001f;
   track.Position=At(face,track.Bary);
   track.Normal=N(face,track.Bary);
   track.RelativeVelocity=Vector3.ClampMagnitude(Vector3.ProjectOnPlane(velocity,track.Normal),1.2f);
   track.Radius=radius;
   track.FlowPhase=phase;
   for(int i=0;i<8;i++)track.TrailBary[i]=track.Bary;
   return track;
  }
  public void Advance(Track t,float dt,float fallback){if(dt<=0)return;Vector3 current=At(t.Face,t.Bary),surfaceVelocity=t.Initialized?Vector3.ClampMagnitude((current-t.Position)/dt,8):Vector3.zero;Vector3 acceleration=t.Initialized?Vector3.ClampMagnitude((surfaceVelocity-t.AnchorVelocity)/dt,25):Vector3.zero;t.Acceleration=Vector3.Lerp(t.Acceleration,acceleration,1-Mathf.Exp(-dt*12));t.AnchorVelocity=surfaceVelocity;t.Initialized=true;t.Time+=dt;Vector3 n=N(t.Face,t.Bary);if(!t.Outlet){int i=t.Face*3;float r=rough[triangles[i]]*t.Bary.x+rough[triangles[i+1]]*t.Bary.y+rough[triangles[i+2]]*t.Bary.z;Vector3 force=Vector3.ProjectOnPlane(Vector3.down*9.81f-t.Acceleration*.65f,n);Vector3 sideways=Vector3.Cross(n,force.normalized);float heterogeneity=Mathf.Sin(t.Node*.731f+t.Generation*.37f+current.x*27+current.y*19+current.z*23+t.Time*1.4f+t.FlowPhase);if(t.Radius>0){float pin=.0000054f/Mathf.Max(.00000001f,t.Radius*t.Radius);float drive=force.magnitude;force*=drive>pin?1-pin/drive:0;}force+=sideways*(heterogeneity*(t.Radius>0?force.magnitude*.13f:(.8f+2*r)));t.RelativeVelocity=Vector3.ClampMagnitude(Vector3.ProjectOnPlane((t.RelativeVelocity+force*dt)/(1+dt*(12+20*r)*(.6f+.8f*Mathf.Abs(Mathf.Sin(t.Node*.713f)))),n),1.2f);if(Vector3.Dot(n,Vector3.down)>.55f&&(t.Radius<=0||9.81f*Vector3.Dot(n,Vector3.down)>.0000108f/Mathf.Max(1e-8f,t.Radius*t.Radius)))t.Outlet=true;else if(t.RelativeVelocity.sqrMagnitude>1e-12f)Move(t,t.RelativeVelocity*dt);}
   Vector3 next=At(t.Face,t.Bary);t.Position=next;t.Normal=N(t.Face,t.Bary);t.Velocity=surfaceVelocity+t.RelativeVelocity;float moved=Vector3.Distance(next,current);t.TrailDistance+=moved;if(t.TrailDistance>.012f){t.TrailDistance=0;for(int k=0;k<7;k++){t.Trail[k]=t.Trail[k+1];t.TrailBary[k]=t.TrailBary[k+1];}t.Trail[7]=t.Face;t.TrailBary[7]=t.Bary;t.Steps++;}}
  void Move(Track t,Vector3 displacement){for(int iteration=0;iteration<(t.Radius>0?32:8);iteration++){Vector3 start=At(t.Face,t.Bary);var wanted=Bary(t.Face,start+displacement);int edge=-1;float fraction=1;for(int j=0;j<3;j++)if(wanted[j]<0){float f=t.Bary[j]/Mathf.Max(1e-8f,t.Bary[j]-wanted[j]);if(f<fraction){fraction=f;edge=j;}}if(edge<0){t.Bary=wanted;return;}Vector3 crossing=Vector3.Lerp(start,start+displacement,fraction);var bary=Vector3.Lerp(t.Bary,wanted,fraction);bary[edge]=0;t.Bary=bary;int adjacent=neighbors[t.Face*3+edge];if(adjacent<0){Vector3 ea=Point(triangles[t.Face*3+(edge+1)%3]),eb=Point(triangles[t.Face*3+(edge+2)%3]);Vector3 axis=eb-ea;float length=axis.magnitude;Vector3 along=length>1e-7f?axis/length:Vector3.zero;if(Mathf.Abs(Vector3.Dot(along,Vector3.down))>.5f&&Vector3.ProjectOnPlane(t.RelativeVelocity,along).magnitude<.12f){float coordinate=Vector3.Dot(start+displacement-ea,along);t.Bary=Bary(t.Face,ea+along*Mathf.Clamp(coordinate,0,length));t.RelativeVelocity=Vector3.Project(t.RelativeVelocity,along);if(coordinate<0||coordinate>length)t.Outlet=true;return;}t.Outlet=true;return;}displacement*=1-fraction;t.Face=adjacent;t.Bary=Bary(adjacent,crossing)*.99999f+Vector3.one*(.00001f/3);Vector3 normal=N(adjacent,t.Bary);displacement=Vector3.ProjectOnPlane(displacement,normal);t.RelativeVelocity=Vector3.ProjectOnPlane(t.RelativeVelocity,normal);}}
  // Predict only within the current triangle between fixed-rate transport ticks.
  // This keeps rendered attached packets moving every frame without changing mass.
  public Vector3 PacketHead(Track t,float ahead,bool rest){Vector3 bary=t.Bary;if(!t.Outlet&&ahead>0){bary=Bary(t.Face,At(t.Face,t.Bary)+t.RelativeVelocity*Mathf.Min(ahead,1f/30));bary=new Vector3(Mathf.Max(0,bary.x),Mathf.Max(0,bary.y),Mathf.Max(0,bary.z));bary/=Mathf.Max(1e-6f,bary.x+bary.y+bary.z);}if(!rest)return At(t.Face,bary)+N(t.Face,bary)*.002f;return positions[triangles[t.Face*3]]*bary.x+positions[triangles[t.Face*3+1]]*bary.y+positions[triangles[t.Face*3+2]]*bary.z;}
  public Vector3 RestVertex(int vertex){return positions[vertex];}
  public Vector3 RestVertexNormal(int vertex){return normals[vertex];}
  public Vector3 TrailRest(Track t,int k){int face=k==7?t.Face:t.Trail[k];Vector3 b=k==7?t.Bary:t.TrailBary[k];return positions[triangles[face*3]]*b.x+positions[triangles[face*3+1]]*b.y+positions[triangles[face*3+2]]*b.z;}
  public Vector3 TrailRestNormal(Track t,int k){int face=k==7?t.Face:t.Trail[k];Vector3 b=k==7?t.Bary:t.TrailBary[k];return (normals[triangles[face*3]]*b.x+normals[triangles[face*3+1]]*b.y+normals[triangles[face*3+2]]*b.z).normalized;}
  public Vector3 TrailNormal(Track t,int k){return N(k==7?t.Face:t.Trail[k],k==7?t.Bary:t.TrailBary[k]);}
  public Vector3 TrailPoint(Track t,int k){return At(k==7?t.Face:t.Trail[k],k==7?t.Bary:t.TrailBary[k])+N(k==7?t.Face:t.Trail[k],k==7?t.Bary:t.TrailBary[k])*.002f;}
 }
}
