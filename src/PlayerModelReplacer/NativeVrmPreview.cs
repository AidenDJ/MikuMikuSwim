using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using VRM;

namespace MikuPlayerReplacer
{
    // A PDA still image does not need a second avatar, physics, erased meshes or
    // SDK behaviours. Bake only the source rest pose, a few milliseconds per frame.
    internal sealed class NativeVrmPreview : IDisposable
    {
        public GameObject Root;
        public readonly List<Renderer> Renderers=new List<Renderer>();
        public double MaxStepMs;
        private readonly NativeVrmAsset _asset;
        private readonly IList<Material> _materials;
        private readonly Renderer[] _sources;
        private readonly Dictionary<Transform,Transform> _nodes=new Dictionary<Transform,Transform>();
        private readonly List<Mesh> _meshes=new List<Mesh>();
        private readonly int _layer;
        private int _cursor;
        public NativeVrmPreview(NativeVrmAsset asset,IList<Material> materials,int layer)
        {
            _asset=asset;_materials=materials;_layer=layer;
            Root=new GameObject("NativeVRM_StaticPreview");Root.SetActive(false);Root.layer=layer;
            var source=asset.Instance.transform;Root.transform.localPosition=source.localPosition;
            Root.transform.localRotation=source.localRotation;Root.transform.localScale=source.localScale;
            _nodes[source]=Root.transform;
            _sources=asset.Instance.GetComponentsInChildren<Renderer>(true).Where(r=>{
                int index;FirstPersonFlag flag;
                return !asset.NodeIndices.TryGetValue(r.transform,out index)||!asset.ViewFlags.TryGetValue(index,out flag)||flag!=FirstPersonFlag.FirstPersonOnly;
            }).ToArray();
        }
        private Transform Map(Transform source)
        {
            Transform node;if(_nodes.TryGetValue(source,out node))return node;
            var parent=Map(source.parent);node=new GameObject(source.name).transform;node.gameObject.layer=_layer;
            node.SetParent(parent,false);node.localPosition=source.localPosition;node.localRotation=source.localRotation;node.localScale=source.localScale;
            _nodes[source]=node;return node;
        }
        public bool Step()
        {
            var watch=Stopwatch.StartNew();
            do
            {
                if(_cursor>=_sources.Length)break;
                var source=_sources[_cursor++];var skin=source as SkinnedMeshRenderer;
                var filter=source.GetComponent<MeshFilter>();Mesh mesh;
                if(skin!=null && skin.sharedMesh!=null)
                {mesh=new Mesh();skin.BakeMesh(mesh);if(mesh.tangents.Length!=mesh.vertexCount)mesh.RecalculateTangents();}
                else if(filter!=null && filter.sharedMesh!=null)mesh=UnityEngine.Object.Instantiate(filter.sharedMesh);
                else continue;
                _meshes.Add(mesh);mesh.name=source.name+"_preview";
                var node=Map(source.transform);node.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
                var renderer=node.gameObject.AddComponent<MeshRenderer>();var slots=source.sharedMaterials;
                for(int i=0;i<slots.Length;i++)
                    for(int m=0;m<_asset.Instance.Materials.Count;m++)if(slots[i]==_asset.Instance.Materials[m]){slots[i]=_materials[m];break;}
                renderer.sharedMaterials=slots;renderer.enabled=false;renderer.shadowCastingMode=ShadowCastingMode.Off;
                renderer.receiveShadows=false;Renderers.Add(renderer);
            }while(watch.Elapsed.TotalMilliseconds<4);
            MaxStepMs=Math.Max(MaxStepMs,watch.Elapsed.TotalMilliseconds);return _cursor>=_sources.Length;
        }
        public GameObject Take()
        {var root=Root;Root=null;_meshes.Clear();return root;}
        public void Dispose()
        {
            foreach(var mesh in _meshes)if(mesh!=null)UnityEngine.Object.Destroy(mesh);
            _meshes.Clear();if(Root!=null)UnityEngine.Object.Destroy(Root);Root=null;
        }
    }
}
