using UnityEngine;
namespace MikuPlayerReplacer
{
    // Body bones do not change during the cloth solve. Read Unity transforms
    // once per solve, rather than once per sample, collider and constraint pass.
    //
    // The matrices are unpacked into plain floats. The collision loop runs a
    // few thousand times a frame on the phone and every Unity struct access in
    // it is a managed call the JIT rarely manages to inline (Matrix4x4.m00 is a
    // method, and so are the Vector3 operators and MultiplyPoint3x4), which is
    // most of what a sample costs there. Reading our own fields is one
    // instruction each, and the arithmetic is the same to the last bit.
    internal struct ClothCollisionPose
    {
        // local -> world, row major 3x4
        internal float L00, L01, L02, L03;
        internal float L10, L11, L12, L13;
        internal float L20, L21, L22, L23;
        // world -> local, row major 3x4
        internal float W00, W01, W02, W03;
        internal float W10, W11, W12, W13;
        internal float W20, W21, W22, W23;
        internal Quaternion InverseRotation;
        internal float Ox, Oy, Oz;
        internal float Scale;
        internal bool Valid;
        internal Vector3 Origin { get { return new Vector3(Ox, Oy, Oz); } }

        internal ClothCollisionPose(Matrix4x4 l, Matrix4x4 w,
            Quaternion inverseRotation, float scale)
        {
            L00 = l.m00; L01 = l.m01; L02 = l.m02; L03 = l.m03;
            L10 = l.m10; L11 = l.m11; L12 = l.m12; L13 = l.m13;
            L20 = l.m20; L21 = l.m21; L22 = l.m22; L23 = l.m23;
            W00 = w.m00; W01 = w.m01; W02 = w.m02; W03 = w.m03;
            W10 = w.m10; W11 = w.m11; W12 = w.m12; W13 = w.m13;
            W20 = w.m20; W21 = w.m21; W22 = w.m22; W23 = w.m23;
            InverseRotation = inverseRotation;
            Scale = scale;
            Ox = L03; Oy = L13; Oz = L23;
            Valid = true;
        }
        internal static ClothCollisionPose Capture(Transform bone)
        {
            return bone == null ? new ClothCollisionPose() : new ClothCollisionPose(
                bone.localToWorldMatrix, bone.worldToLocalMatrix,
                Quaternion.Inverse(bone.rotation), bone.lossyScale.x);
        }
        internal Vector3 ToLocal(Vector3 p)
        {
            float x = p.x, y = p.y, z = p.z;
            return new Vector3(
                W00 * x + W01 * y + W02 * z + W03,
                W10 * x + W11 * y + W12 * z + W13,
                W20 * x + W21 * y + W22 * z + W23);
        }
        internal Vector3 ToWorld(Vector3 p)
        {
            float x = p.x, y = p.y, z = p.z;
            return new Vector3(
                L00 * x + L01 * y + L02 * z + L03,
                L10 * x + L11 * y + L12 * z + L13,
                L20 * x + L21 * y + L22 * z + L23);
        }
        internal Vector3 DirectionToLocal(Vector3 direction)
        {
            return InverseRotation * direction;
        }
    }
}
