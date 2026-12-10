namespace MikuPlayerReplacer
{
    using UnityEngine;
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

        /// <summary>
        /// <c>Quaternion.normalized</c> is stripped from the mobile metadata, so
        /// both platforms normalise through here. A degenerate rotation becomes
        /// identity, matching Unity's behaviour.
        /// </summary>
        public static Quaternion NormalizeQuaternion(Quaternion value)
        {
            float magnitude = (float)System.Math.Sqrt(value.x * value.x + value.y * value.y
                + value.z * value.z + value.w * value.w);
            if (magnitude < 1e-6f) return Quaternion.identity;
            return new Quaternion(value.x / magnitude, value.y / magnitude, value.z / magnitude, value.w / magnitude);
        }
    }

    /// <summary>
    /// Builds and edits <see cref="UnityEngine.BoneWeight"/> values without its
    /// property setters. On desktop the properties are writable; the Android
    /// IL2CPP metadata keeps the properties read-only and exposes the backing
    /// fields instead, so every skin-weight write goes through here.
    /// </summary>
    internal static class MmsBoneWeight
    {
        public static BoneWeight Create(int bone0, int bone1, int bone2, int bone3,
            float weight0, float weight1, float weight2, float weight3)
        {
#if ANDROID_PORT
            return new BoneWeight
            {
                m_BoneIndex0 = bone0, m_BoneIndex1 = bone1, m_BoneIndex2 = bone2, m_BoneIndex3 = bone3,
                m_Weight0 = weight0, m_Weight1 = weight1, m_Weight2 = weight2, m_Weight3 = weight3,
            };
#else
            return new BoneWeight
            {
                boneIndex0 = bone0, boneIndex1 = bone1, boneIndex2 = bone2, boneIndex3 = bone3,
                weight0 = weight0, weight1 = weight1, weight2 = weight2, weight3 = weight3,
            };
#endif
        }

        public static void SetSlot(ref BoneWeight weight, int slot, int bone, float value)
        {
#if ANDROID_PORT
            switch (slot)
            {
                case 0: weight.m_BoneIndex0 = bone; weight.m_Weight0 = value; break;
                case 1: weight.m_BoneIndex1 = bone; weight.m_Weight1 = value; break;
                case 2: weight.m_BoneIndex2 = bone; weight.m_Weight2 = value; break;
                default: weight.m_BoneIndex3 = bone; weight.m_Weight3 = value; break;
            }
#else
            switch (slot)
            {
                case 0: weight.boneIndex0 = bone; weight.weight0 = value; break;
                case 1: weight.boneIndex1 = bone; weight.weight1 = value; break;
                case 2: weight.boneIndex2 = bone; weight.weight2 = value; break;
                default: weight.boneIndex3 = bone; weight.weight3 = value; break;
            }
#endif
        }
    }

    /// <summary>
    /// Graphics helpers whose desktop members are stripped from the mobile
    /// metadata (GL.sRGBWrite, GL.LINES) or only expose a setter
    /// (Renderer.receiveShadows). Keeping one call site per operation lets the
    /// shared drawing code stay identical on both platforms.
    /// </summary>
    internal static class MmsGraphics
    {
        /// <summary>Line primitive value of <c>GL.LINES</c>.</summary>
        public const int Lines = 1;

        public static bool SRGBWrite
        {
            get
            {
#if ANDROID_PORT
                // GL.sRGBWrite is stripped; the mobile player writes linear data
                // through the temporary render target anyway.
                return false;
#else
                return GL.sRGBWrite;
#endif
            }
            set
            {
#if !ANDROID_PORT
                GL.sRGBWrite = value;
#endif
            }
        }

        public static string ReceiveShadows(Renderer renderer)
        {
#if ANDROID_PORT
            // The getter is stripped from the mobile metadata.
            return "n/a";
#else
            return renderer != null ? renderer.receiveShadows.ToString() : "n/a";
#endif
        }

        public static string Format(Quaternion value)
        {
#if ANDROID_PORT
            return value.ToString();
#else
            return value.ToString("F5");
#endif
        }

        public static string Format(Matrix4x4 value)
        {
#if ANDROID_PORT
            return value.ToString();
#else
            return value.ToString("F5");
#endif
        }

        /// <summary>Rough decoded-texture footprint, used to budget PBR image loads.</summary>
        public static ulong EstimateDecodeBytes(byte[] bytes)
        {
            if (bytes == null) return 0;
#if ANDROID_PORT
            // No sidecar decoder on Android: assume RGBA at the encoded size.
            return (ulong)bytes.Length * 4UL;
#else
            return (ulong)CompactVrmTextureDeserializer.EstimateDecodeBytes(bytes);
#endif
        }
    }
}
