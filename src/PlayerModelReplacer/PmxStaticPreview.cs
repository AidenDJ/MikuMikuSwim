using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
namespace MikuPlayerReplacer
{
    internal sealed class PmxStaticPreview:IDisposable
    {
        public GameObject Root;public readonly List<Renderer> Renderers=new List<Renderer>();
        private readonly ModelData _data;private readonly IList<Material> _materials;private readonly int _layer;
        private int _meshIndex,_stage,_slot;private Mesh _mesh;private GameObject _node;private readonly List<Mesh> _owned=new List<Mesh>();
        public PmxStaticPreview(ModelData data,IList<Material> materials,int layer){_data=data;_materials=materials;_layer=layer;Root=new GameObject("PMX_StaticPreview");Root.layer=layer;Root.SetActive(false);}
        public bool Step()
        {
            if(_meshIndex>=_data.Meshes.Count)return true;var md=_data.Meshes[_meshIndex];
            if(_stage==0){_node=new GameObject(md.Name);_node.layer=_layer;_node.transform.SetParent(Root.transform,false);_mesh=new Mesh{name=md.Name,indexFormat=IndexFormat.UInt32};_owned.Add(_mesh);_mesh.vertices=md.Vertices;_stage++;return false;}
            if(_stage==1){_mesh.normals=md.Normals;_mesh.uv=md.Uvs;if(md.Tangents!=null)_mesh.tangents=md.Tangents;_mesh.subMeshCount=md.Indices.Length;_stage++;return false;}
            if(_stage==2){var watch=System.Diagnostics.Stopwatch.StartNew();while(_slot<md.Indices.Length){int material=md.SubMeshMaterials[_slot];_mesh.SetTriangles(_data.Materials[material].AuthoredHiddenHead?new int[0]:md.Indices[_slot],_slot,false);_slot++;if(watch.ElapsedMilliseconds>=3)return false;}_stage++;return false;}
            _mesh.RecalculateBounds();_node.AddComponent<MeshFilter>().sharedMesh=_mesh;var renderer=_node.AddComponent<MeshRenderer>();var slots=new Material[md.SubMeshMaterials.Length];for(int s=0;s<slots.Length;s++)slots[s]=_materials[md.SubMeshMaterials[s]];renderer.sharedMaterials=slots;renderer.enabled=false;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;Renderers.Add(renderer);_meshIndex++;_stage=_slot=0;return false;
        }
        public GameObject Take(){var result=Root;Root=null;_owned.Clear();return result;}
        public void Dispose(){foreach(var mesh in _owned)if(mesh!=null)UnityEngine.Object.Destroy(mesh);_owned.Clear();if(Root!=null)UnityEngine.Object.Destroy(Root);Root=null;}
    }
}
