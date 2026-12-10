using UnityEngine;
namespace MikuPlayerReplacer
{
    // Keeps the previous character animated while the replacement is staged.
    // All references belong to the retired rig; no mutable loader state is read.
    internal sealed class ModelSwitchPose:MonoBehaviour
    {
        private Transform _anchor;private Vector3 _lastAnchor;private Camera _camera;private Vector3 _cameraOffset,_lastCameraPosition;private Quaternion _cameraRotation=Quaternion.identity,_lastCameraRotation;private bool _cameraApplied;
        public void CaptureCamera(Camera camera,bool moved,Vector3 offset,Quaternion rotation){if(!moved)return;_camera=camera;_cameraOffset=offset;_cameraRotation=rotation;}
        public void TickFinal(){LateUpdate();if(_camera==null)return;var t=_camera.transform;if(_cameraApplied){if((t.localPosition-_lastCameraPosition).sqrMagnitude<1e-8f)t.localPosition-=_cameraOffset;if(Quaternion.Angle(t.localRotation,_lastCameraRotation)<.01f)t.localRotation*=Quaternion.Inverse(_cameraRotation);}t.localPosition+=_cameraOffset;t.localRotation*=_cameraRotation;_lastCameraPosition=t.localPosition;_lastCameraRotation=t.localRotation;_cameraApplied=true;}
        private Transform[] _source,_target;private Quaternion[] _offset;
        public void Bind(Transform[] source,Transform[] target)
        {
            _source=source;_target=target;foreach(var t in source)if(t!=null){_anchor=t;_lastAnchor=t.position;break;}_offset=new Quaternion[source.Length];
            for(int i=0;i<source.Length;i++)if(source[i]!=null&&target[i]!=null)_offset[i]=Quaternion.Inverse(source[i].rotation)*target[i].rotation;
        }
        private void LateUpdate()
        {
            if(_source==null)return;
            if(_anchor!=null){transform.position+=_anchor.position-_lastAnchor;_lastAnchor=_anchor.position;}
            for(int i=0;i<_source.Length;i++)if(_source[i]!=null&&_target[i]!=null)_target[i].rotation=_source[i].rotation*_offset[i];
        }
    }
}
