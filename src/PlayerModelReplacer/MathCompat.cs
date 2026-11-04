namespace MikuPlayerReplacer
{
    /// <summary>
    /// Mirrors the few UnityEngine.Mathf members that Unity implements as
    /// compile-time constants (PI, Deg2Rad, Rad2Deg) or that the mobile
    /// IL2CPP metadata does not keep (MoveTowardsAngle). Constants are inlined
    /// by the managed compiler and therefore absent from the game's native
    /// metadata, so the IL2CPP interop assembly does not expose them.
    /// Using these mirrors keeps desktop and Android builds identical.
    /// </summary>
    internal static class MmsMath
    {
        public const float PI = 3.14159265f;
        public const float Deg2Rad = 0.0174532925f;
        public const float Rad2Deg = 57.29578f;

        public static float MoveTowardsAngle(float current, float target, float maxDelta)
        {
            float deltaAngle = UnityEngine.Mathf.DeltaAngle(current, target);
            if (-maxDelta < deltaAngle && deltaAngle < maxDelta)
            {
                return target;
            }
            target = current + deltaAngle;
            return UnityEngine.Mathf.MoveTowards(current, target, maxDelta);
        }
    }
}
