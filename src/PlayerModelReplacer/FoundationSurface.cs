using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MikuPlayerReplacer
{
    internal static class FoundationSurface
    {
        private static readonly Dictionary<Mesh,MeshCollider> surfaces = new Dictionary<Mesh,MeshCollider>();
        private static Scene scene;

        internal static Vector3 VisiblePoint(RaycastHit hit)
        {
            if (!(hit.collider is BoxCollider) || hit.collider.name!="BaseFoundationPlatform") return hit.point;
            var filter=hit.collider.GetComponent<MeshFilter>();
            return filter && TryPoint(filter,hit.point,out var point) ? point : hit.point;
        }

        internal static bool TryPoint(MeshFilter filter,Vector3 point,out Vector3 result)
        {
            result=point;
            var mesh=filter.sharedMesh;
            if (!mesh || !Application.isPlaying) return false;
            if (!surfaces.TryGetValue(mesh,out var proxy))
            {
                // Use the original shared mesh in an isolated physics scene.
                // The game can keep its unreadable mesh and its coarse collider.
                if (!scene.IsValid()) scene=SceneManager.CreateScene("MMS foundation support",new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                var node=new GameObject("MMS foundation support mesh");
                SceneManager.MoveGameObjectToScene(node,scene);
                proxy=node.AddComponent<MeshCollider>();
                proxy.sharedMesh=mesh;
                surfaces.Add(mesh,proxy);
                Physics.SyncTransforms();
            }
            Transform surface=filter.transform;
            Vector3 origin=surface.InverseTransformPoint(point+Vector3.up*.045f);
            Vector3 down=surface.InverseTransformVector(Vector3.down);
            if (!proxy.Raycast(new Ray(origin,down.normalized),out var hit,down.magnitude*.203f)) return false;
            if (surface.TransformDirection(hit.normal).y<.55f) return false;
            result=surface.TransformPoint(hit.point);
            return true;
        }
    }
}
