using UnityEngine;
namespace MikuPlayerReplacer
{
    // Array-only work; called on a worker before uploading mesh data.
    internal static class MeshTangents
    {
        public static Vector4[] Calculate(Vector3[] vertices,Vector3[] normals,Vector2[] uv,int[][] triangles)
        {
            if(vertices==null||normals==null||uv==null||uv.Length!=vertices.Length)return null;
            var a=new Vector3[vertices.Length];var b=new Vector3[vertices.Length];
            foreach(var indices in triangles)for(int t=0;t+2<indices.Length;t+=3)
            {
                int i=indices[t],j=indices[t+1],k=indices[t+2];var p=vertices[j]-vertices[i];var q=vertices[k]-vertices[i];var s=uv[j]-uv[i];var r=uv[k]-uv[i];float det=s.x*r.y-s.y*r.x;if(Mathf.Abs(det)<1e-12f)continue;
                Vector3 u=(p*r.y-q*s.y)/det,v=(q*s.x-p*r.x)/det;a[i]+=u;a[j]+=u;a[k]+=u;b[i]+=v;b[j]+=v;b[k]+=v;
            }
            var output=new Vector4[vertices.Length];for(int i=0;i<output.Length;i++){var n=normals[i];var t=(a[i]-n*Vector3.Dot(n,a[i])).normalized;if(t.sqrMagnitude<1e-8f)t=Vector3.Cross(n,Mathf.Abs(n.y)<.9f?Vector3.up:Vector3.right).normalized;output[i]=new Vector4(t.x,t.y,t.z,Vector3.Dot(Vector3.Cross(n,t),b[i])<0?-1:1);}return output;
        }
    }
}
