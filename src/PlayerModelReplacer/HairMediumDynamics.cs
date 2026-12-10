using UnityEngine;
namespace MikuPlayerReplacer
{
    internal static class HairMediumDynamics
    {
        // Flow follows the same exponential drag as particle velocity. This is
        // linear in velocity or displacement history, avoiding a float roundtrip
        // through v/dt and back for the existing position-based constraints.
        public static Vector3 FollowFlow(Vector3 flowDisplacement,Vector3 axis,float alongDecay,float acrossDecay)
        {
            float parallel=MmsVector.Dot(flowDisplacement,axis);
            Vector3 along=MmsVector.Mul(axis,parallel);
            return MmsVector.Add(MmsVector.Mul(along,(1f-alongDecay)),MmsVector.Mul((MmsVector.Sub(flowDisplacement,along)),(1f-acrossDecay)));
        }
    }
}
