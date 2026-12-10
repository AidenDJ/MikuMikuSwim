using System;using System.Collections.Generic;using UnityEngine;using UnityEngine.Rendering;
namespace MikuPlayerReplacer {
 // Bounded near-body PBF experiment. Density projection and sparse isosurface;
 // ordinary drizzle remains in the cheaper particle/stream batches.
 internal sealed class LocalWaterFluid:IDisposable {
  public const float ParcelVolume=.000004f,BurstVolume=ParcelVolume*4;const int Capacity=24;const float H=.06f,Rest=2.4f,Cell=.024f,Radius=.048f,Iso=.28f;
  struct Parcel{public bool Live;public Vector3 P,V,Old,Trace;public float Age;}
  struct Node{public float D;public Vector3 G;}
  readonly Parcel[] particles=new Parcel[Capacity];readonly Parcel[] surfaceParticles=new Parcel[Capacity];System.Threading.Tasks.Task buildTask;int generation,buildGeneration;float buildElapsed;Vector3 buildVelocity;bool disposed;public bool PendingBuild{get{return buildTask!=null;}}public float BuildCpuMs{get;private set;}readonly float[] lambda=new float[Capacity];readonly Vector3[] correction=new Vector3[Capacity];
  readonly Node[] field=new Node[65536];readonly int[] groups=new int[Capacity];
  readonly List<Vector3> vertices=new List<Vector3>(24000),normals=new List<Vector3>(24000);readonly List<int> indices=new List<int>(24000);readonly List<Vector2> uv=new List<Vector2>(24000);
  static readonly Vector3Int[] corners={new Vector3Int(0,0,0),new Vector3Int(1,0,0),new Vector3Int(1,1,0),new Vector3Int(0,1,0),new Vector3Int(0,0,1),new Vector3Int(1,0,1),new Vector3Int(1,1,1),new Vector3Int(0,1,1)};
  static readonly int[,] tetra={{0,5,1,6},{0,1,2,6},{0,2,3,6},{0,3,7,6},{0,7,4,6},{0,4,5,6}};
  readonly Node[] cube=new Node[8];readonly Vector3[] points=new Vector3[8];readonly int[] inside=new int[4],outside=new int[4];
  readonly Mesh mesh;readonly MeshRenderer renderer;readonly Material material;readonly MaterialPropertyBlock lighting=new MaterialPropertyBlock();readonly WaterEnvironment environment;readonly System.Random random=new System.Random();float clock,meshClock;int rayCursor;Vector3 displayOffset;
  public bool CollisionEnabled;public int Count{get;private set;}public int Triangles{get{return indices.Count/3;}}public int TotalEmitted{get;private set;}
  public LocalWaterFluid(Transform parent,Material source,int layer,WaterEnvironment environment){this.environment=environment;material=new Material(source);material.SetFloat("_Rivulet",2);var go=new GameObject("MMS_LocalFluidVolume");go.layer=layer;go.transform.SetParent(parent,false);mesh=new Mesh{name="MMS_SparseFluidSurface"};mesh.MarkDynamic();go.AddComponent<MeshFilter>().sharedMesh=mesh;renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.enabled=false;}
  float Rand(){return (float)random.NextDouble();}
  public bool Emit(Vector3 point,Vector3 velocity,Vector3 normal){int free=0;for(int i=0;i<Capacity;i++)if(!particles[i].Live)free++;if(free<4)return false;if(free==Capacity)generation++;Vector3 side=Vector3.Cross(normal,Mathf.Abs(normal.y)<.9f?Vector3.up:Vector3.right).normalized,other=Vector3.Cross(normal,side);int added=0;
   for(int i=0;i<Capacity&&added<4;i++)if(!particles[i].Live){float angle=Rand()*MmsMath.PI*2;Vector3 jitter=(side*Mathf.Cos(angle)+other*Mathf.Sin(angle))*(.02f+Rand()*.02f);Vector3 p=point+jitter+normal*(.008f+Rand()*.01f);particles[i]=new Parcel{Live=true,P=p,Old=p,Trace=p,V=velocity+normal*(.06f+Rand()*.16f)+jitter*2};added++;TotalEmitted++;}return true;}
  static float Kernel(Vector3 d){float q=1-d.sqrMagnitude/(H*H);return q>0?q*q*q:0;}
  static Vector3 Gradient(Vector3 d){float q=1-d.sqrMagnitude/(H*H);return q>0?d*(-6*q*q/(H*H)):Vector3.zero;}
  public void Clear(){generation++;for(int i=0;i<Capacity;i++)particles[i].Live=false;Count=0;displayOffset=Vector3.zero;renderer.enabled=false;}
  public void Step(float dt,float water,bool interior,WetGroundPuddles floor,bool visible){clock+=dt;meshClock+=dt;buildElapsed+=dt;if(clock>=1f/60){float h=Mathf.Min(clock,1f/30);clock=0;
    for(int i=0;i<Capacity;i++)if(particles[i].Live){var p=particles[i];p.Age+=h;if(p.Age>1.1f||(!interior&&!float.IsNaN(water)&&p.P.y<water)){p.Live=false;}else{p.Old=p.P;p.V=(p.V+Vector3.down*(9.81f*h))*Mathf.Exp(-.2f*h);p.P+=p.V*h;}particles[i]=p;}
    for(int iteration=0;iteration<2;iteration++){
     for(int i=0;i<Capacity;i++)if(particles[i].Live){float density=1,sum=0;Vector3 gi=Vector3.zero;for(int j=0;j<Capacity;j++)if(i!=j&&particles[j].Live){Vector3 d=particles[i].P-particles[j].P;density+=Kernel(d);Vector3 g=Gradient(d)/Rest;sum+=g.sqrMagnitude;gi+=g;}lambda[i]=-Mathf.Max(0,density/Rest-1)/(sum+gi.sqrMagnitude+1e-3f);}
     for(int i=0;i<Capacity;i++)if(particles[i].Live){Vector3 delta=Vector3.zero;for(int j=0;j<Capacity;j++)if(i!=j&&particles[j].Live){Vector3 d=particles[i].P-particles[j].P;float w=Kernel(d);float pressure=-.001f*H*H*Mathf.Pow(w/.75f,4);delta+=(lambda[i]+lambda[j]+pressure)*Gradient(d)/Rest;}correction[i]=Vector3.ClampMagnitude(delta,.006f);}
     for(int i=0;i<Capacity;i++)if(particles[i].Live)particles[i].P+=correction[i];
    }
    for(int i=0;i<Capacity;i++)if(particles[i].Live){Vector3 v=particles[i].Age<.05f?particles[i].V:particles[i].V+Vector3.ClampMagnitude((particles[i].P-particles[i].Old)/h-particles[i].V,.2f);Vector3 viscosity=Vector3.zero;float weight=0;for(int j=0;j<Capacity;j++)if(j!=i&&particles[j].Live){float w=Kernel(particles[i].P-particles[j].P);viscosity+=(particles[j].V-v)*w;weight+=w;}correction[i]=Vector3.ClampMagnitude(v+viscosity*(.08f/Mathf.Max(1,weight)),9);}
    for(int i=0;i<Capacity;i++)if(particles[i].Live)particles[i].V=correction[i];
   }
   if(interior||CollisionEnabled){int rays=0;for(int scan=0;scan<Capacity&&rays<4;scan++){int i=(rayCursor++&int.MaxValue)%Capacity;if(!particles[i].Live)continue;rays++;if(floor.TraceImpact(particles[i].Trace,particles[i].P,Mathf.Pow(ParcelVolume*6/MmsMath.PI,1f/3),particles[i].V))particles[i].Live=false;else particles[i].Trace=particles[i].P;}}
   Count=0;Vector3 meanVelocity=Vector3.zero;for(int i=0;i<Capacity;i++)if(particles[i].Live){Count++;meanVelocity+=particles[i].V;}displayOffset+=meanVelocity*(dt/Mathf.Max(1,Count));renderer.transform.position=displayOffset;
   renderer.enabled=visible&&Count>0;if(!renderer.enabled){if(buildTask!=null&&buildTask.IsCompleted){buildTask.GetAwaiter().GetResult();buildTask=null;}return;}material.SetFloat("_WaterY",float.IsNaN(water)?-100000:water);material.SetFloat("_DryInterior",interior?1:0);
   if(buildTask!=null&&buildTask.IsCompleted){buildTask.GetAwaiter().GetResult();buildTask=null;if(buildGeneration==generation){ApplyMesh();displayOffset=buildVelocity*buildElapsed;renderer.transform.position=displayOffset;renderer.GetPropertyBlock(lighting);if(environment!=null)environment.Apply(renderer,lighting);renderer.SetPropertyBlock(lighting);}}
   if(buildTask==null&&meshClock>=1f/15&&!disposed){meshClock=0;buildElapsed=0;buildGeneration=generation;buildVelocity=meanVelocity/Mathf.Max(1,Count);Array.Copy(particles,surfaceParticles,Capacity);buildTask=System.Threading.Tasks.Task.Run(()=>{long start=System.Diagnostics.Stopwatch.GetTimestamp();BuildSurface();BuildCpuMs=(float)((System.Diagnostics.Stopwatch.GetTimestamp()-start)*1000.0/System.Diagnostics.Stopwatch.Frequency);});}
  }
  void ApplyMesh(){mesh.Clear();mesh.SetVertices(vertices);mesh.SetNormals(normals);mesh.SetUVs(0,uv);mesh.SetTriangles(indices,0);mesh.RecalculateBounds();}

  int Root(int i){while(groups[i]!=i){groups[i]=groups[groups[i]];i=groups[i];}return i;}
  void BuildSurface(){vertices.Clear();normals.Clear();indices.Clear();uv.Clear();for(int i=0;i<Capacity;i++)groups[i]=i;
   for(int i=0;i<Capacity;i++)if(surfaceParticles[i].Live)for(int j=0;j<i;j++)if(surfaceParticles[j].Live&&(surfaceParticles[i].P-surfaceParticles[j].P).sqrMagnitude<4*Radius*Radius)groups[Root(i)]=Root(j);
   for(int i=0;i<Capacity;i++)if(surfaceParticles[i].Live)groups[i]=Root(i);
   for(int group=0;group<Capacity;group++){if(!surfaceParticles[group].Live||groups[group]!=group)continue;Vector3 min=surfaceParticles[group].P,max=min;for(int i=0;i<Capacity;i++)if(surfaceParticles[i].Live&&groups[i]==group){min=Vector3.Min(min,surfaceParticles[i].P);max=Vector3.Max(max,surfaceParticles[i].P);}Vector3Int origin=new Vector3Int(Mathf.FloorToInt(min.x/Cell)-2,Mathf.FloorToInt(min.y/Cell)-2,Mathf.FloorToInt(min.z/Cell)-2);int nx=Mathf.CeilToInt(max.x/Cell)+3-origin.x,ny=Mathf.CeilToInt(max.y/Cell)+3-origin.y,nz=Mathf.CeilToInt(max.z/Cell)+3-origin.z;
    if(nx*ny*nz>field.Length){for(int i=0;i<Capacity;i++)if(surfaceParticles[i].Live&&groups[i]==group)BuildField(i,new Vector3Int(Mathf.FloorToInt(surfaceParticles[i].P.x/Cell)-2,Mathf.FloorToInt(surfaceParticles[i].P.y/Cell)-2,Mathf.FloorToInt(surfaceParticles[i].P.z/Cell)-2),6,6,6,true);}
    else BuildField(group,origin,nx,ny,nz,false);
   }

  }
  void BuildField(int group,Vector3Int origin,int nx,int ny,int nz,bool single){int stride=nx*ny;Array.Clear(field,0,stride*nz);
   for(int i=0;i<Capacity;i++)if(surfaceParticles[i].Live&&(single?i==group:groups[i]==group)){var p=surfaceParticles[i];Vector3 local=p.P/Cell-(Vector3)origin;int cx=Mathf.FloorToInt(local.x),cy=Mathf.FloorToInt(local.y),cz=Mathf.FloorToInt(local.z);
    for(int z=Mathf.Max(0,cz-2);z<=Mathf.Min(nz-1,cz+3);z++)for(int y=Mathf.Max(0,cy-2);y<=Mathf.Min(ny-1,cy+3);y++)for(int x=Mathf.Max(0,cx-2);x<=Mathf.Min(nx-1,cx+3);x++){Vector3 d=(new Vector3(x,y,z)-local)*Cell;float q=1-d.sqrMagnitude/(Radius*Radius);if(q<=0)continue;int at=z*stride+y*nx+x;field[at].D+=q*q*q;field[at].G+=d*(-6*q*q/(Radius*Radius));}}
   for(int z=0;z<nz-1;z++)for(int y=0;y<ny-1;y++)for(int x=0;x<nx-1;x++){int mask=0;for(int k=0;k<8;k++){var c=corners[k];cube[k]=field[(z+c.z)*stride+(y+c.y)*nx+x+c.x];if(cube[k].D>=Iso)mask|=1<<k;}if(mask==0||mask==255)continue;for(int k=0;k<8;k++)points[k]=(new Vector3(x+origin.x,y+origin.y,z+origin.z)+(Vector3)corners[k])*Cell;
    for(int t=0;t<6;t++){int ni=0,no=0;for(int k=0;k<4;k++){int c=tetra[t,k];if(cube[c].D>=Iso)inside[ni++]=c;else outside[no++]=c;}if(ni==0||ni==4)continue;if(ni==1)Triangle(inside[0],outside[0],inside[0],outside[1],inside[0],outside[2]);else if(ni==3)Triangle(outside[0],inside[0],outside[0],inside[1],outside[0],inside[2]);else{Triangle(inside[0],outside[0],inside[0],outside[1],inside[1],outside[0]);Triangle(inside[1],outside[0],inside[0],outside[1],inside[1],outside[1]);}if(vertices.Count>=60000)return;}
   }
  }
  void Edge(int a,int b,out Vector3 p,out Vector3 n){float t=Mathf.Clamp01((Iso-cube[a].D)/(cube[b].D-cube[a].D));p=Vector3.Lerp(points[a],points[b],t);n=-Vector3.Lerp(cube[a].G,cube[b].G,t).normalized;}
  void Triangle(int a,int b,int c,int d,int e,int f){Vector3 p,q,r,np,nq,nr;Edge(a,b,out p,out np);Edge(c,d,out q,out nq);Edge(e,f,out r,out nr);if(Vector3.Dot(Vector3.Cross(q-p,r-p),np+nq+nr)<0){var tmp=q;q=r;r=tmp;tmp=nq;nq=nr;nr=tmp;}int start=vertices.Count;vertices.Add(p);vertices.Add(q);vertices.Add(r);normals.Add(np);normals.Add(nq);normals.Add(nr);for(int k=0;k<3;k++){indices.Add(start+k);uv.Add(new Vector2(.5f,.5f));}}
  public void Dispose(){disposed=true;generation++;WaterEffectsLifetime.Release(mesh);WaterEffectsLifetime.Release(material);if(renderer!=null)WaterEffectsLifetime.Release(renderer.gameObject);}
 }
}
