using System.Collections.Generic;
using UnityEngine;
namespace MikuPlayerReplacer
{
    // Own only the visibility changes made by MMS. Animation may enable a mask
    // again after LateUpdate, so enforce hiding again immediately before culling.
    internal sealed class MaskVisibilityState
    {
        private readonly Dictionary<Renderer,bool> saved=new Dictionary<Renderer,bool>();
        internal static bool ShouldHide(bool cinematic,int view,float blend)
        {return cinematic||(view!=0&&blend>.25f);}
        public void Apply(Renderer[] renderers,bool hide)
        {
            if(!hide){Restore();return;}
            if(renderers==null)return;
            foreach(var renderer in renderers)if(renderer!=null){if(!saved.ContainsKey(renderer))saved.Add(renderer,renderer.enabled);renderer.enabled=false;}
        }
        public void Restore()
        {foreach(var pair in saved)if(pair.Key!=null)pair.Key.enabled=pair.Value;saved.Clear();}
    }
}
