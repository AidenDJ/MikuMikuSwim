namespace MikuPlayerReplacer
{
    internal static class CameraVisibilityPolicy
    {
        public static bool PassingThroughHead(float blend,bool insideHead){return blend<.999f&&insideHead;}
        public static int EffectiveView(int requestedView,bool vehicleFirstPerson)
        {return vehicleFirstPerson?0:requestedView;}
        public static bool FirstPerson(int requestedView,bool cinematic,bool cameraNearHead,bool pdaOpen=false)
        {
            if(cinematic && requestedView!=0)return false;
            // Blend/temporary camera offsets do not change the selected view.
            // A scripted external shot also needs the complete actor visible.
            return pdaOpen?(requestedView==0||cameraNearHead):(cinematic?cameraNearHead:requestedView==0);
        }
    }
}
