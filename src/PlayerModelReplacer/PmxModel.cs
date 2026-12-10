using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace MikuPlayerReplacer
{
    // ----------------------------------------------------------------------
    // PMX 2.0 / 2.1 reader
    //
    // Geometry and skeleton plus optional native physics metadata. Morphs and
    // display frames are skipped to reach rigid bodies and joint connections.
    // ----------------------------------------------------------------------

    internal sealed class PmxBone
    {
        public string Name;
        public string EnglishName;
        public int Parent = -1;
        public Vector3 Position;
        public bool Ik;
        // PMX "inherit rotation" (付与親). Twist helpers (腕捩1/2/3,
        // 手首捩1/2/3) are separate children of the segment bone, not
        // children of the main twist bone, and copy a fraction of its
        // rotation. Without this the twist gradient the model was
        // skinned for is lost and the whole roll bunches at the joint.
        public bool InheritsRotation;
        public int InheritParent = -1;
        public float InheritRatio;
        // Bone tail: either a bone index or an offset. Kept because MMD cloth
        // rigs put one bone per skirt panel; the tail is that panel's length.
        public int TailBone = -1;
        public Vector3 Tail;
    }

    internal sealed class PmxMaterial
    {
        public PmxPbrData Pbr;
        public string Name;
        public string EnglishName;
        public string Texture;
        // MMD shades a material as diffuse * texture. The tint is per material and
        // is what makes a recoloured part (pink bodysuit, green wing, coloured eye
        // highlight) read correctly; alpha < 1 makes the material translucent.
        public Vector4 Diffuse = new Vector4(1f, 1f, 1f, 1f);
        public Vector3 Specular;
        public float SpecularStrength;
        public Vector3 Ambient;
        public byte Flags;
        public string Sphere;
        public byte SphereMode;
        public int ToonIndex=-1;
        public bool SharedToon;
        public string ToonTexture;
        public bool NoCull;
        public float Alpha = 1f;
        public int SurfaceCount;
    }

    internal sealed class PmxData
    {
        public bool VrmSpringDefined;
        public readonly Dictionary<int, NativeSpring> Springs = new Dictionary<int, NativeSpring>();
        public string Name;
        public string Comment;
        public readonly List<PmxBone> Bones = new List<PmxBone>();
        public readonly List<PmxMaterial> Materials = new List<PmxMaterial>();
        public readonly List<string> Textures = new List<string>();
        public Vector3[] Positions;
        public Vector3[] Normals;
        public Vector2[] Uvs;
        public int[][] VertexBones;
        public float[][] VertexWeights;
        public int[] Indices;
        // VRM bones carry a bind rotation; PMX bones do not. When these are set the
        // converter takes the local transform from them instead of assuming an
        // identity rotation at the parent-relative offset.
        public bool AlreadyUnitySpace;
        public Vector3[] BoneWorldPos;
        public Quaternion[] BoneWorldRot;
        public Vector3[] BoneLocalPos;
        public readonly List<PmxRigidBody> RigidBodies = new List<PmxRigidBody>();
        public readonly List<PmxJoint> Joints = new List<PmxJoint>();
        public bool PhysicsMetadataAvailable;
        public string PhysicsMetadataError;
        public long PhysicsMetadataOffset;
    }

    // PMX rigid bodies and joints are MMD's physics description of a bone chain:
    // a mode-0 body is welded to its bone, mode 1/2 bodies are simulated, and a
    // joint couples two bodies. The graph below is all a converter needs to find
    // the strands the author intended, without guessing from names or geometry.
    internal sealed class NativeSpringCollider
    {
        public string BoneName;
        public Vector3 Offset;
        public float Radius;
    }
    internal sealed class NativeSpring
    {
        public float Drag, Stiffness, Gravity, Radius;
        public Vector3 GravityDirection;
        public readonly List<NativeSpringCollider> Colliders = new List<NativeSpringCollider>();
    }
    internal sealed class PmxRigidBody
    {
        public string Name, EnglishName;
        public int Bone, Mode;
        public int Group;
        // Normalized excluded groups. The PMX uint16 stores Bullet INCLUDED
        // groups verbatim; PMXEditor's non-collision checkboxes invert that UI.
        public int NonCollisionMask;
        public int Shape;             // 0 sphere, 1 box, 2 capsule
        public Vector3 Size;
        public Vector3 Position;
        public Vector3 Rotation;
        public float Mass;
        public float MoveDamping;
        public float RotationDamping;
        public float Bounce;
        public float Friction;
        public bool HasJoint;
    }

    internal sealed class PmxJoint
    {
        public string Name, EnglishName;
        public int Type;
        public int RigidA, RigidB;
        public Vector3 Position;
        public Vector3 Rotation;
        public Vector3 MoveMin, MoveMax;
        public Vector3 RotationMin, RotationMax;
        public Vector3 SpringMove, SpringRotation;
    }

    // PMX texture references are relative to the model file, but exporters
    // disagree on separators, case, leading "./" and whether they write an
    // absolute path. Normalise once so lookups are predictable.
    internal static class TexturePaths
    {
        public static string Normalize(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return "";
            }
            string s = path.Trim().Trim('"').Replace('\\', '/');
            if (s.Length > 1 && s[1] == ':')
            {
                s = s.Substring(2);
            }
            s = s.TrimStart('/');
            string[] parts = s.Split('/');
            List<string> stack = new List<string>();
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i];
                if (p.Length == 0 || p == ".")
                {
                    continue;
                }
                if (p == "..")
                {
                    if (stack.Count == 0)
                    {
                        // Escapes the model folder; only the name is usable.
                        return BaseName(s);
                    }
                    stack.RemoveAt(stack.Count - 1);
                    continue;
                }
                stack.Add(p);
            }
            return stack.Count == 0 ? "" : string.Join("/", stack.ToArray());
        }

        public static string BaseName(string normalized)
        {
            int slash = normalized.LastIndexOf('/');
            return slash >= 0 ? normalized.Substring(slash + 1) : normalized;
        }
    }

    internal static class PmxReader
    {
        public static PmxData Read(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            using (MemoryStream ms = new MemoryStream(bytes, false))
            using (BinaryReader br = new BinaryReader(ms, Encoding.UTF8))
            {
                string magic = Encoding.ASCII.GetString(br.ReadBytes(4));
                if (magic != "PMX ")
                {
                    throw new InvalidDataException("Not a PMX file: " + magic);
                }

                float version = br.ReadSingle();
                if (version < 2.0f || version > 2.2f)
                {
                    throw new InvalidDataException("Unsupported PMX version " + version);
                }

                int globals = br.ReadByte();
                if (globals < 8)
                {
                    throw new InvalidDataException("Truncated PMX header");
                }

                byte encoding = br.ReadByte();
                bool utf8 = encoding == 1;
                int addUv = br.ReadByte();
                int vertexIndexSize = br.ReadByte();
                int textureIndexSize = br.ReadByte();
                int materialIndexSize = br.ReadByte();
                int boneIndexSize = br.ReadByte();
                int morphIndexSize = br.ReadByte();
                int rigidIndexSize = br.ReadByte();
                if (globals > 8) br.ReadBytes(globals - 8);
                // PMX 2.1 adds a few more global bytes; they are unused here.

                PmxData data = new PmxData();
                data.Name = ReadText(br, utf8);
                data.Comment = ReadText(br, utf8);
                ReadText(br, utf8); // english name
                ReadText(br, utf8); // english comment

                // ---- vertices
                int vertexCount = br.ReadInt32();
                if (vertexCount < 0 || vertexCount > 4000000)
                {
                    throw new InvalidDataException("Bad PMX vertex count " + vertexCount);
                }

                data.Positions = new Vector3[vertexCount];
                data.Normals = new Vector3[vertexCount];
                data.Uvs = new Vector2[vertexCount];
                data.VertexBones = new int[vertexCount][];
                data.VertexWeights = new float[vertexCount][];

                for (int i = 0; i < vertexCount; i++)
                {
                    Vector3 pos = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                    Vector3 nrm = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                    Vector2 uv = new Vector2(br.ReadSingle(), br.ReadSingle());
                    data.Positions[i] = pos;
                    data.Normals[i] = nrm;
                    data.Uvs[i] = uv;

                    if (addUv > 0)
                    {
                        br.ReadBytes(addUv * 16);
                    }

                    int[] bi = new int[4];
                    float[] bw = new float[4];
                    byte weightType = br.ReadByte();
                    switch (weightType)
                    {
                        case 0: // BDEF1
                            bi[0] = ReadIndex(br, boneIndexSize);
                            bw[0] = 1f;
                            break;
                        case 1: // BDEF2
                            bi[0] = ReadIndex(br, boneIndexSize);
                            bi[1] = ReadIndex(br, boneIndexSize);
                            bw[0] = br.ReadSingle();
                            bw[1] = 1f - bw[0];
                            break;
                        case 2: // BDEF4
                            bi[0] = ReadIndex(br, boneIndexSize);
                            bi[1] = ReadIndex(br, boneIndexSize);
                            bi[2] = ReadIndex(br, boneIndexSize);
                            bi[3] = ReadIndex(br, boneIndexSize);
                            bw[0] = br.ReadSingle();
                            bw[1] = br.ReadSingle();
                            bw[2] = br.ReadSingle();
                            bw[3] = br.ReadSingle();
                            break;
                        case 3: // SDEF: treat as BDEF2, the two correction spheres are unused
                            bi[0] = ReadIndex(br, boneIndexSize);
                            bi[1] = ReadIndex(br, boneIndexSize);
                            bw[0] = br.ReadSingle();
                            bw[1] = 1f - bw[0];
                            br.ReadBytes(36); // C, R0, R1
                            break;
                        case 4: // QDEF
                            bi[0] = ReadIndex(br, boneIndexSize);
                            bi[1] = ReadIndex(br, boneIndexSize);
                            bi[2] = ReadIndex(br, boneIndexSize);
                            bi[3] = ReadIndex(br, boneIndexSize);
                            bw[0] = br.ReadSingle();
                            bw[1] = br.ReadSingle();
                            bw[2] = br.ReadSingle();
                            bw[3] = br.ReadSingle();
                            break;
                        default:
                            throw new InvalidDataException("Unknown PMX weight type " + weightType);
                    }
                    br.ReadSingle(); // edge scale

                    float sum = bw[0] + bw[1] + bw[2] + bw[3];
                    if (sum > 1e-6f && Math.Abs(sum - 1f) > 1e-4f)
                    {
                        bw[0] /= sum;
                        bw[1] /= sum;
                        bw[2] /= sum;
                        bw[3] /= sum;
                    }
                    data.VertexBones[i] = bi;
                    data.VertexWeights[i] = bw;
                }

                // ---- faces
                int indexCount = br.ReadInt32();
                if (indexCount < 0 || indexCount > 12000000)
                {
                    throw new InvalidDataException("Bad PMX face count " + indexCount);
                }
                data.Indices = new int[indexCount];
                for (int i = 0; i < indexCount; i++)
                {
                    // Vertex indices are unsigned in PMX (a 2-byte index can address
                    // up to 65535 vertices); the other index kinds are signed.
                    data.Indices[i] = ReadVertexIndex(br, vertexIndexSize);
                }

                // ---- textures
                int textureCount = br.ReadInt32();
                for (int i = 0; i < textureCount; i++)
                {
                    data.Textures.Add(ReadText(br, utf8));
                }

                // ---- materials
                int materialCount = br.ReadInt32();
                for (int i = 0; i < materialCount; i++)
                {
                    PmxMaterial m = new PmxMaterial();
                    m.Name = ReadText(br, utf8);
                    m.EnglishName = ReadText(br, utf8);
                    m.Diffuse = new Vector4(br.ReadSingle(), br.ReadSingle(),
                        br.ReadSingle(), br.ReadSingle());
                    m.Specular = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                    m.SpecularStrength = br.ReadSingle();
                    m.Ambient = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                    byte flags = br.ReadByte();
                    m.Flags = flags;
                    m.NoCull = (flags & 1) != 0;
                    br.ReadBytes(16 + 4); // edge colour, edge size
                    int textureIndex = ReadIndex(br, textureIndexSize);
                    int sphereIndex = ReadIndex(br, textureIndexSize);
                    m.SphereMode = br.ReadByte();
                    byte toonFlag = br.ReadByte();
                    m.SharedToon=toonFlag!=0;
                    if (toonFlag == 0)
                    {
                        m.ToonIndex=ReadIndex(br, textureIndexSize);
                        if(m.ToonIndex>=0 && m.ToonIndex<data.Textures.Count)m.ToonTexture=data.Textures[m.ToonIndex];
                    }
                    else
                    {
                        m.ToonIndex=br.ReadByte();
                    }
                    ReadText(br, utf8); // memo
                    m.SurfaceCount = br.ReadInt32();
                    m.Alpha = m.Diffuse.w;
                    if (textureIndex >= 0 && textureIndex < data.Textures.Count)
                    {
                        m.Texture = data.Textures[textureIndex];
                    }
                    if (sphereIndex >= 0 && sphereIndex < data.Textures.Count)
                    {
                        m.Sphere = data.Textures[sphereIndex];
                    }
                    data.Materials.Add(m);
                }

                // ---- bones
                int boneCount = br.ReadInt32();
                for (int i = 0; i < boneCount; i++)
                {
                    PmxBone b = new PmxBone();
                    b.Name = ReadText(br, utf8);
                    b.EnglishName = ReadText(br, utf8);
                    b.Position = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                    b.Parent = ReadIndex(br, boneIndexSize);
                    br.ReadInt32(); // deform layer
                    ushort flags = br.ReadUInt16();
                    b.Ik = (flags & 0x0020) != 0;

                    if ((flags & 0x0001) != 0)
                    {
                        b.TailBone = ReadIndex(br, boneIndexSize); // tail bone
                    }
                    else
                    {
                        b.Tail = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                    }
                    b.InheritsRotation = (flags & 0x0100) != 0;
                    if ((flags & (0x0100 | 0x0200)) != 0)
                    {
                        b.InheritParent = ReadIndex(br, boneIndexSize);
                        b.InheritRatio = br.ReadSingle();
                    }
                    if ((flags & 0x0400) != 0)
                    {
                        br.ReadBytes(12); // fixed axis
                    }
                    if ((flags & 0x0800) != 0)
                    {
                        br.ReadBytes(24); // local axis X/Z
                    }
                    if ((flags & 0x2000) != 0)
                    {
                        br.ReadBytes(4); // external parent key
                    }
                    if (b.Ik)
                    {
                        ReadIndex(br, boneIndexSize); // target
                        br.ReadInt32();               // loop count
                        br.ReadSingle();              // limit angle
                        int links = br.ReadInt32();
                        for (int k = 0; k < links; k++)
                        {
                            ReadIndex(br, boneIndexSize);
                            if (br.ReadByte() != 0)
                            {
                                br.ReadBytes(24); // limit min/max
                            }
                        }
                    }
                    data.Bones.Add(b);
                }
                // Tail-bone references point forward in the list, so they are
                // turned into offsets once every bone position is known.
                for (int i = 0; i < data.Bones.Count; i++)
                {
                    int tail = data.Bones[i].TailBone;
                    if (tail >= 0 && tail < data.Bones.Count)
                    {
                        data.Bones[i].Tail = data.Bones[tail].Position
                            - data.Bones[i].Position;
                    }
                }

                data.PhysicsMetadataOffset=br.BaseStream.Position;
                ReadPhysicsMetadata(br, data, utf8, vertexIndexSize, materialIndexSize,
                    boneIndexSize, morphIndexSize, rigidIndexSize);
                PmxPbrDiscovery.Apply(data,path);
                return data;
            }
        }

        private static int MetadataCount(BinaryReader br)
        {
            int n=br.ReadInt32();
            if(n<0 || n>1000000) throw new InvalidDataException("Invalid optional metadata count");
            return n;
        }
        private static string MetadataText(BinaryReader br,bool utf8)
        {
            int bytes=br.ReadInt32();
            if(bytes<0 || bytes>1048576 || bytes>br.BaseStream.Length-br.BaseStream.Position)
                throw new InvalidDataException("Invalid optional metadata text length");
            return (utf8?Encoding.UTF8:Encoding.Unicode).GetString(br.ReadBytes(bytes));
        }
        private static void SkipMetadata(BinaryReader br, long bytes)
        {
            if(bytes<0 || bytes>br.BaseStream.Length-br.BaseStream.Position) throw new EndOfStreamException();
            br.BaseStream.Seek(bytes,SeekOrigin.Current);
        }
        private static void ReadPhysicsMetadata(BinaryReader br, PmxData data, bool utf8,
            int vertexSize, int materialSize, int boneSize, int morphSize, int rigidSize)
        {
            if(br.BaseStream.Position==br.BaseStream.Length) return;
            // Optional metadata must never make an otherwise usable mesh unloadable.
            try
            {
                int morphs=MetadataCount(br);
                for(int i=0;i<morphs;i++)
                {
                    MetadataText(br,utf8); MetadataText(br,utf8); br.ReadByte(); int type=br.ReadByte();
                    int entries=MetadataCount(br), size;
                    if(type==0 || type==9) size=morphSize+4;
                    else if(type==1) size=vertexSize+12;
                    else if(type==2) size=boneSize+28;
                    else if(type>=3 && type<=7) size=vertexSize+16;
                    else if(type==8) size=materialSize+113;
                    else if(type==10) size=rigidSize+25;
                    else throw new InvalidDataException("Unknown morph type " + type);
                    SkipMetadata(br,(long)size*entries);
                }
                int frames=MetadataCount(br);
                for(int i=0;i<frames;i++)
                {
                    MetadataText(br,utf8); MetadataText(br,utf8); br.ReadByte(); int entries=MetadataCount(br);
                    for(int j=0;j<entries;j++)
                    {
                        int type=br.ReadByte();
                        if(type>1) throw new InvalidDataException("Invalid display frame type");
                        SkipMetadata(br,type==0?boneSize:morphSize);
                    }
                }
                List<PmxRigidBody> bodies=new List<PmxRigidBody>();
                int count=MetadataCount(br);
                for(int i=0;i<count;i++)
                {
                    PmxRigidBody body=new PmxRigidBody();
                    body.Name=MetadataText(br,utf8); body.EnglishName=MetadataText(br,utf8);
                    body.Bone=ReadIndex(br,boneSize);
                    body.Group=br.ReadByte();
                    // three.js MMDParser reads groupTarget as uint16 and MMDPhysics
                    // passes it directly to Bullet.addRigidBody(group, mask).
                    body.NonCollisionMask=(~br.ReadUInt16())&0xffff;
                    body.Shape=br.ReadByte();
                    body.Size=new Vector3(br.ReadSingle(),br.ReadSingle(),br.ReadSingle());
                    body.Position=new Vector3(br.ReadSingle(),br.ReadSingle(),br.ReadSingle());
                    body.Rotation=new Vector3(br.ReadSingle(),br.ReadSingle(),br.ReadSingle());
                    body.Mass=br.ReadSingle();
                    body.MoveDamping=br.ReadSingle();
                    body.RotationDamping=br.ReadSingle();
                    body.Bounce=br.ReadSingle();
                    body.Friction=br.ReadSingle();
                    body.Mode=br.ReadByte();
                    if(body.Mode>2) throw new InvalidDataException("Invalid rigid body mode");
                    if(body.Shape>2) throw new InvalidDataException("Invalid rigid body shape");
                    bodies.Add(body);
                }
                List<PmxJoint> jointList=new List<PmxJoint>();
                int joints=MetadataCount(br);
                for(int i=0;i<joints;i++)
                {
                    PmxJoint joint=new PmxJoint();
                    joint.Name=MetadataText(br,utf8); joint.EnglishName=MetadataText(br,utf8);
                    joint.Type=br.ReadByte();
                    if(joint.Type>5) throw new InvalidDataException("Unknown joint type");
                    joint.RigidA=ReadIndex(br,rigidSize); joint.RigidB=ReadIndex(br,rigidSize);
                    joint.Position=new Vector3(br.ReadSingle(),br.ReadSingle(),br.ReadSingle());
                    joint.Rotation=new Vector3(br.ReadSingle(),br.ReadSingle(),br.ReadSingle());
                    joint.MoveMin=new Vector3(br.ReadSingle(),br.ReadSingle(),br.ReadSingle());
                    joint.MoveMax=new Vector3(br.ReadSingle(),br.ReadSingle(),br.ReadSingle());
                    joint.RotationMin=new Vector3(br.ReadSingle(),br.ReadSingle(),br.ReadSingle());
                    joint.RotationMax=new Vector3(br.ReadSingle(),br.ReadSingle(),br.ReadSingle());
                    joint.SpringMove=new Vector3(br.ReadSingle(),br.ReadSingle(),br.ReadSingle());
                    joint.SpringRotation=new Vector3(br.ReadSingle(),br.ReadSingle(),br.ReadSingle());
                    jointList.Add(joint);
                    if(joint.RigidA>=0 && joint.RigidA<bodies.Count) bodies[joint.RigidA].HasJoint=true;
                    if(joint.RigidB>=0 && joint.RigidB<bodies.Count) bodies[joint.RigidB].HasJoint=true;
                }
                data.RigidBodies.AddRange(bodies);
                data.Joints.AddRange(jointList);
                data.PhysicsMetadataAvailable=true;
            }
            catch(EndOfStreamException error) { data.PhysicsMetadataError=error.Message; }
            catch(InvalidDataException error) { data.PhysicsMetadataError=error.Message; }
        }

        private static string ReadText(BinaryReader br, bool utf8)
        {
            int length = br.ReadInt32();
            if (length < 0 || length > 16 * 1024 * 1024)
            {
                throw new InvalidDataException("Bad PMX string length " + length);
            }
            byte[] bytes = br.ReadBytes(length);
            return utf8 ? Encoding.UTF8.GetString(bytes) : Encoding.Unicode.GetString(bytes);
        }

        private static int ReadVertexIndex(BinaryReader br, int size)
        {
            switch (size)
            {
                case 1:
                    return br.ReadByte();
                case 2:
                    return br.ReadUInt16();
                case 4:
                    long v = br.ReadUInt32();
                    return v > int.MaxValue ? int.MaxValue : (int)v;
                default:
                    throw new InvalidDataException("Bad PMX index size " + size);
            }
        }

        private static int ReadIndex(BinaryReader br, int size)
        {
            switch (size)
            {
                case 1:
                    return br.ReadSByte();
                case 2:
                    return br.ReadInt16();
                case 4:
                    return br.ReadInt32();
                default:
                    throw new InvalidDataException("Bad PMX index size " + size);
            }
        }
    }

    // ----------------------------------------------------------------------
    // PMX -> ModelData
    //
    // MMD model space is mapped to the game's player_view space with a uniform
    // 0.08 scale and a 180 degree turn about Y:
    //
    //     game = (-0.08 x, 0.08 y, -0.08 z)
    //
    // This is the same mapping the offline Blender conversion uses (verified
    // bone for bone against the shipped miku_model.bin: 18 core bones, 0.0000 m
    // residual). It is a pure rotation, so triangle winding is unchanged.
    // ----------------------------------------------------------------------

    internal static class PmxConverter
    {
        public const float UnitScale = 0.08f;

        private static Dictionary<string, string> _nameMap;

        private static readonly string[,] FingerMap =
        {
            { "親指０", "thumb_base" },
            { "親指１", "thumb_mid" },
            { "親指２", "thumb_tip" },
            { "人指１", "point_base" },
            { "人指２", "point_mid" },
            { "人指３", "point_tip" },
            { "中指１", "midl_base" },
            { "中指２", "midl_mid" },
            { "中指３", "midl_tip" },
            { "薬指１", "ring_base" },
            { "薬指２", "ring_mid" },
            { "薬指３", "ring_tip" },
            { "小指１", "pinky_base" },
            { "小指２", "pinky_mid" },
            { "小指３", "pinky_tip" },
        };

        private static Dictionary<string, string> NameMap
        {
            get
            {
                if (_nameMap != null)
                {
                    return _nameMap;
                }
                Dictionary<string, string> map =
                    new Dictionary<string, string>(StringComparer.Ordinal);
                map["全ての親"] = "miku_root";
                map["操作中心"] = "miku_center";
                map["センター"] = "miku_center_ctrl";
                map["グルーブ"] = "miku_groove";
                map["腰"] = "hips";
                map["下半身"] = "lower_body";
                map["上半身"] = "spine_1";
                map["上半身2"] = "chest";
                map["首"] = "neck";
                map["頭"] = "head_rig";

                string[] core = { "肩P.", "肩.", "肩C.", "腕.", "腕捩.", "ひじ.", "手首.",
                                  "足.", "ひざ.", "足首.", "つま先." };
                for (int s = 0; s < 2; s++)
                {
                    string side = s == 0 ? "L" : "R";
                    map["肩P." + side] = "clav_P_" + side;
                    map["肩." + side] = "clav_" + side;
                    map["肩C." + side] = "clav_C_" + side;
                    map["腕." + side] = "shoulder_" + side;
                    map["腕捩." + side] = "arm_twist_" + side;
                    map["ひじ." + side] = "elbow_" + side;
                    map["手首." + side] = "hand_" + side;
                    map["足." + side] = "thigh_" + side;
                    map["ひざ." + side] = "calf_" + side;
                    map["足首." + side] = "ankle_" + side;
                    map["つま先." + side] = side == "L" ? "toe_L_rig" : "toe_R";
                    map["足先." + side] = side == "L" ? "toe_L_rig" : "toe_R";

                    for (int f = 0; f < FingerMap.GetLength(0); f++)
                    {
                        string en = FingerMap[f, 1];
                        // The right-hand tip bones carry a _rig suffix in the game rig.
                        string suffix = side == "R" && en.EndsWith("_tip") ? "_rig" : "";
                        map[FingerMap[f, 0] + "." + side] =
                            "hand_" + side + "_" + en + suffix;
                    }
                }
                _nameMap = map;
                return map;
            }
        }

        // PMX stores halfwidth katakana in the names MMD authors typed with a
        // Japanese IME: ﾈｸﾀｲ / ｽｶｰﾄ instead of ネクタイ / スカート. The keyword
        // lists below are fullwidth, so every name is folded to fullwidth before
        // matching. Nothing is renamed - this is only the comparison key.
        private const string HalfwidthKatakana =
            "。「」、・ヲァィゥェォャュョッーアイウエオカキクケコサシスセソタチツテト"
            + "ナニヌネノハヒフヘホマミムメモヤユヨラリルレロワン゛゜";

        public static string NormalizeText(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text ?? "";
            }
            bool halfwidth = false;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] >= '｡' && text[i] <= 'ﾟ')
                {
                    halfwidth = true;
                    break;
                }
            }
            if (!halfwidth)
            {
                return text;
            }
            StringBuilder sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c < '｡' || c > 'ﾟ')
                {
                    sb.Append(c);
                    continue;
                }
                char full = HalfwidthKatakana[c - '｡'];
                // ﾞ/ﾟ combine with the preceding kana, as the IME would render them.
                if ((full == '゛' || full == '゜') && sb.Length > 0)
                {
                    char voiced = Voice(sb[sb.Length - 1], full == '゜');
                    if (voiced != sb[sb.Length - 1])
                    {
                        sb[sb.Length - 1] = voiced;
                        continue;
                    }
                }
                sb.Append(full);
            }
            return sb.ToString();
        }

        private static char Voice(char kana, bool handakuten)
        {
            if (handakuten)
            {
                switch (kana)
                {
                    case 'ハ': return 'パ'; case 'ヒ': return 'ピ'; case 'フ': return 'プ';
                    case 'ヘ': return 'ペ'; case 'ホ': return 'ポ';
                }
                return kana;
            }
            switch (kana)
            {
                case 'カ': return 'ガ'; case 'キ': return 'ギ'; case 'ク': return 'グ';
                case 'ケ': return 'ゲ'; case 'コ': return 'ゴ';
                case 'サ': return 'ザ'; case 'シ': return 'ジ'; case 'ス': return 'ズ';
                case 'セ': return 'ゼ'; case 'ソ': return 'ゾ';
                case 'タ': return 'ダ'; case 'チ': return 'ヂ'; case 'ツ': return 'ヅ';
                case 'テ': return 'デ'; case 'ト': return 'ド';
                case 'ハ': return 'バ'; case 'ヒ': return 'ビ'; case 'フ': return 'ブ';
                case 'ヘ': return 'ベ'; case 'ホ': return 'ボ';
                case 'ウ': return 'ヴ';
            }
            return kana;
        }

        /// <summary>Normalise both MMD naming styles to "bone.L" / "bone.R".</summary>
        public static string Canon(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return "";
            }
            name = NormalizeText(name).Replace("．", ".").Trim();
            if (name.EndsWith(".L") || name.EndsWith(".R"))
            {
                return name;
            }
            if (name.Length > 1 && name[0] == '左')
            {
                return name.Substring(1) + ".L";
            }
            if (name.Length > 1 && name[0] == '右')
            {
                return name.Substring(1) + ".R";
            }
            return name;
        }

        internal static bool IsHumanoidBone(PmxBone bone){return bone!=null&&(MapBone(bone.Name)!=null||MapBone(bone.EnglishName)!=null);}
        private static string MapBone(string name)
        {
            bool viaD;
            return MapBone(name, out viaD);
        }

        /// <summary>
        /// Maps a PMX bone name onto the game's bone name. <paramref name="viaD"/> is
        /// set when the match only worked after dropping the "D" of a MMD deform copy
        /// (左足D, ひざD.L ...). Those copies stand at the same spot as the real bone,
        /// so they must be folded into it instead of becoming a second target bone.
        /// </summary>
        private static string MapBone(string name, out bool viaD)
        {
            viaD = false;
            string canon = Canon(name);
            string mapped;
            if (NameMap.TryGetValue(canon, out mapped))
            {
                return mapped;
            }
            string stripped = StripDeformSuffix(canon);
            if (stripped != null && NameMap.TryGetValue(stripped, out mapped))
            {
                viaD = true;
                return mapped;
            }
            // A VRM already arrives with the game's own bone names (VrmReader builds
            // them from the humanoid map), so the target name is the source name.
            if (InternalNames.Contains(canon))
            {
                return canon;
            }
            return null;
        }

        /// <summary>The names the importer renames every rig to (VrmReader emits
        /// these directly). Kept next to NameMap so a VRM bone is claimed by the
        /// retarget instead of being folded into its nearest kept ancestor.</summary>
        private static readonly HashSet<string> InternalNames = BuildInternalNames();

        private static HashSet<string> BuildInternalNames()
        {
            HashSet<string> set = new HashSet<string>(StringComparer.Ordinal)
            {
                "hips", "lower_body", "spine_1", "chest", "neck", "head_rig",
                "toe_L_rig", "toe_R",
                "miku_root", "miku_center", "miku_center_ctrl", "miku_groove"
            };
            string[] core =
            {
                "clav_P_", "clav_C_", "clav_", "shoulder_", "arm_twist_",
                "elbow_", "hand_", "thigh_", "calf_", "ankle_"
            };
            string[] sides = { "L", "R" };
            for (int s = 0; s < sides.Length; s++)
            {
                for (int c = 0; c < core.Length; c++)
                {
                    set.Add(core[c] + sides[s]);
                }
                string[] fingers = { "thumb", "point", "midl", "ring", "pinky" };
                string[] parts = { "base", "mid", "tip" };
                for (int f = 0; f < fingers.Length; f++)
                {
                    for (int p = 0; p < parts.Length; p++)
                    {
                        set.Add("hand_" + sides[s] + "_" + fingers[f] + "_" + parts[p]);
                    }
                    // The game rig names the right-hand tips with a _rig suffix.
                    if (sides[s] == "R")
                    {
                        set.Add("hand_R_" + fingers[f] + "_tip_rig");
                    }
                }
            }
            return set;
        }

        /// <summary>
        /// Standard MMD rigs hide helper bones that must follow a regular limb bone:
        /// the "W" copies (腕W / ひじW) are IK-driven duplicates of the upper arm and
        /// forearm, and ひじ補助(+)/ひじ補助1 is the elbow crease helper. They are not
        /// in NameMap (they must not claim the game bone name), but their weights have
        /// to land on the limb bone — folding them into the nearest ancestor instead
        /// leaves the upper arm on the clavicle and the elbow crease on the upper arm,
        /// which is what makes imported arms collapse when they move.
        /// </summary>
        private static string FoldTarget(string name)
        {
            string canon = Canon(name);
            string side = "";
            string stem = canon;
            if (canon.EndsWith(".L") || canon.EndsWith(".R"))
            {
                side = canon.Substring(canon.Length - 2);
                stem = canon.Substring(0, canon.Length - 2);
            }
            string mapped;
            if (stem.StartsWith("ひじ補助") &&
                NameMap.TryGetValue("ひじ" + side, out mapped))
            {
                return mapped;
            }
            // menbou's "塗" (painted) copies — 左肩塗 / 左腕塗 — are the visible
            // limb skin. They stand exactly on the joint they are named after and
            // carry most of the upper-arm vertices, so folding them into the
            // nearest kept ancestor (the chest) leaves the arm skin on the torso
            // while 腕 swings: the upper arm folds in half as soon as it moves.
            if (stem.Length > 1 && stem.EndsWith("塗", StringComparison.Ordinal))
            {
                string baseName = stem.Substring(0, stem.Length - 1);
                if ((baseName == "肩" || baseName == "腕" || baseName == "ひじ" ||
                     baseName == "手首") &&
                    NameMap.TryGetValue(baseName + side, out mapped))
                {
                    return mapped;
                }
            }
            // Only the arm/neck copies seen in standard rigs; a bone that merely
            // happens to end in W must not be pulled onto an unrelated limb.
            if (stem.Length > 1 && stem.EndsWith("W"))
            {
                string baseName = stem.Substring(0, stem.Length - 1);
                // Sour's cuff helper 手W is rooted along the forearm. It is
                // not the wrist joint: folding to the shoulder separates the
                // sleeve, and pinning to the hand adds the full wrist bend.
                if (baseName == "手" && NameMap.TryGetValue("ひじ" + side, out mapped))
                    return mapped;
                if ((baseName == "腕" || baseName == "ひじ" || baseName == "手首" ||
                     baseName == "首") &&
                    NameMap.TryGetValue(baseName + side, out mapped))
                {
                    return mapped;
                }
            }
            return null;
        }

        private static string StripDeformSuffix(string canon)
        {
            if(canon.EndsWith(".L",StringComparison.Ordinal)||canon.EndsWith(".R",StringComparison.Ordinal))
            {
                string side=canon.Substring(canon.Length-2),stem=canon.Substring(0,canon.Length-2);
                if(stem=="足元")return "足"+side;
                if(stem=="ひざ元"||stem=="ひざ補助元")return "ひざ"+side;
            }
            if (canon.Length >= 3 &&
                (canon.EndsWith(".L") || canon.EndsWith(".R")) &&
                canon[canon.Length - 3] == 'D')
            {
                return canon.Substring(0, canon.Length - 3) + canon.Substring(canon.Length - 2);
            }
            if (canon.Length > 1 && canon.EndsWith("D"))
            {
                return canon.Substring(0, canon.Length - 1);
            }
            // The YYB "NT" rig names its deform copies with a trailing M instead
            // of D: the visible arm skin is weighted to 腕M / ひじM, sitting at
            // the exact position of the animated 腕 / ひじ. Without this they fold
            // into the nearest ancestor (the clavicle), so half of the upper arm
            // follows the shoulder and half follows the chest and the arm tears
            // apart as soon as it moves. Only strip the M when the remainder is a
            // bone this converter knows, so ordinary names ending in M are safe.
            if (canon.Length >= 3 &&
                (canon.EndsWith(".L") || canon.EndsWith(".R")) &&
                canon[canon.Length - 3] == 'M')
            {
                string strippedSide = canon.Substring(0, canon.Length - 3) + canon.Substring(canon.Length - 2);
                if (NameMap.ContainsKey(strippedSide))
                {
                    return strippedSide;
                }
            }
            if (canon.Length > 1 && canon.EndsWith("M"))
            {
                string strippedCenter = canon.Substring(0, canon.Length - 1);
                if (NameMap.ContainsKey(strippedCenter))
                {
                    return strippedCenter;
                }
            }
            return null;
        }

        // Hair is what hangs off the head. 髪 and 髮 are the same kanji in the two
        // Japanese encodings MMD authors use, and models mix them freely (sour暄's
        // rig is 髮親/左髮1..20 while the same file's ornaments say 髪飾り), so both
        // have to be recognised.
        private static readonly string[] HairKeywords =
        {
            "髪", "髮", "ヘア", "hair", "ツインテ", "twin", "テール", "tail", "三つ編",
            "braid", "リボン", "ribbon", "アホ毛", "もみあげ", "ポニー", "ponytail",
            "ウィッグ", "wig", "头发", "頭髮", "前发", "劉海", "刘海", "后发", "後髮", "侧发",
            "发絮", "发毛", "发团", "发束", "发丝", "发梢", "髮束", "髮絲", "髮梢", "马尾", "馬尾", "maegami", "fringe", "bangs"
        };

        // Hair that may drift a little but must never flap: the fringe in front of
        // the face and the sideburn strands beside it. The scalp shell and a short
        // bob have no keyword here on purpose - they stay welded to the head.
        private static readonly string[] LightHairKeywords =
        {
            "前髪", "前髮", "前发", "刘海", "劉海", "もみあげ", "横髪", "横髮", "側髪", "側髮",
            "サイド", "鬓角", "鬢角", "アホ毛", "ahoge", "maegami", "fringe", "bangs"
        };

        // Long, thin accessories that hang from the body. They are simulated with
        // the same strand solver as the hair, but unlike hair they are not part of
        // the head and must not be hidden with it in first person. Names here are
        // matched as substrings, so "ネクタイ親" and "Tie_0_1" both hit.
        private static readonly string[] ChainKeywords =
        {
            "ネクタイ", "necktie", "tie", "リボン", "ribbon", "マフラー", "muffler",
            "スカーフ", "scarf", "ストール", "stole", "ケープ", "cape", "マント",
            "mantle", "コート", "coat", "ローブ", "robe", "ジャケット", "jacket",
            "上着", "外套", "披风", "斗篷",
            "ネックレス", "necklace", "ペンダント", "pendant", "垂れ", "紐", "ひも",
            "ストラップ", "strap", "吊り", "吊",
            // Costume tails swing from the hips like an accessory, not like a
            // skirt panel (which the solver drives against the legs).
            "しっぽ", "尻尾", "尾巴",
            // Skirts and the lower half of long clothes. These bones ship with
            // their own rig in most MMD models (the 10th anniversary Miku has an
            // 18 x 8 skirt lattice), so they are simulated rather than folded
            // rigidly into the hips. "裾" and sleeve hems are deliberately absent:
            // the cuffs must keep the model author's shape.
            "スカート", "skirt", "裙", "ペチコート", "petticoat", "フリル", "frill"
        };

        public const int MotionHair = 1, MotionLightHair = 2, MotionSkirt = 4,
            MotionClothes = 8, MotionAccessory = 16;

        private static int ClassifyMotionName(string name)
        {
            if (string.IsNullOrEmpty(name)) return 0;
            name = NormalizeText(name);
            // Fabric names win over incidental "hair" in imported cloth labels.
            if (IsSkirtName(name)) return MotionSkirt;
            if (IsClothesName(name)) return MotionClothes;
            if (name.Contains("飘带") || name.Contains("飄帶") || name.Contains("项圈带")
                || name.Contains("尾巴") || name.Contains("兔耳") || name.Contains("蝴蝶结")) return MotionAccessory;
            if (IsHairName(name)) return MotionHair | (IsLightHairName(name) ? MotionLightHair : 0);
            return IsPhysicsChainName(name) ? MotionAccessory : 0;
        }
        public static int MotionKind(BoneData bone)
        { return bone.SecondaryMotion >= 0 ? bone.SecondaryMotion : ClassifyMotionName(bone.Name); }
        public static bool IsSecondaryHair(BoneData bone) { return (MotionKind(bone) & MotionHair) != 0; }
        public static bool IsSecondarySkirt(BoneData bone) { return (MotionKind(bone) & MotionSkirt) != 0; }
        public static bool IsSecondaryClothes(BoneData bone) { return (MotionKind(bone) & MotionClothes) != 0; }

        private static int ResolveMotionKind(PmxData source, int index, int[] kinds, byte[] state, List<int>[] children)
        {
            if (state[index] == 2) return kinds[index];
            if (state[index] == 1) return 0; // Invalid parent cycles do not recurse forever.
            state[index] = 1;
            PmxBone bone = source.Bones[index];
            int kind = 0;
            if (!bone.Ik && MapBone(bone.Name) == null && FoldTarget(bone.Name) == null
                && (bone.Name == null || !bone.Name.Contains("固定")))
            {
                kind = ClassifyMotionName(bone.Name);
                if (kind == 0) kind = ClassifyMotionName(bone.EnglishName);
                // A long hanging sleeve can have only the generic name 袖.
                // Keep short fitted cuffs on the existing limb-folding path.
                if (kind == 0 && bone.Name != null && bone.Name.StartsWith("袖", StringComparison.Ordinal))
                {
                    int current=index, links=0;
                    while (links<4 && children[current]!=null && children[current].Count==1)
                    { current=children[current][0]; links++; }
                    if (links>=4) kind=MotionClothes;
                }
                if (bone.Parent >= 0 && bone.Parent < kinds.Length)
                {
                    int parentKind=ResolveMotionKind(source,bone.Parent,kinds,state,children);
                    // Exporters insert untranslated intermediate/end bones. Their
                    // simulated type follows the chain, without renaming the bone.
                    if (kind==0) kind=parentKind;
                    if ((parentKind & MotionClothes)!=0 && bone.Name!=null && bone.Name.Contains("袖")) kind=MotionClothes;
                }
            }
            kinds[index]=kind; state[index]=2; return kind;
        }

        public static SoftBoneSettings[] BuildSoftMotion(PmxData source)
        {
            var result=new SoftBoneSettings[source.Bones.Count];
            foreach(var body in source.RigidBodies)
            {
                int i=body.Bone;
                if(body.Mode==0 || i<0 || i>=result.Length)continue;
                var bone=source.Bones[i];
                if(bone.Ik || MapBone(bone.Name)!=null || MapBone(bone.EnglishName)!=null || FoldTarget(bone.Name)!=null)continue;
                int kind=SoftBoneSettings.Identify(bone.Name+" "+bone.EnglishName+" "+body.Name+" "+body.EnglishName);
                if(kind==0)continue;
                // A dynamic body without a joint is not an attached soft part.
                PmxJoint attached=null;
                foreach(var joint in source.Joints)
                {
                    if(joint.Type!=0 || joint.RigidA<0 || joint.RigidB<0 || joint.RigidA>=source.RigidBodies.Count || joint.RigidB>=source.RigidBodies.Count)continue;
                    if((source.RigidBodies[joint.RigidA]==body || source.RigidBodies[joint.RigidB]==body)
                        && joint.RigidA!=joint.RigidB){attached=joint;break;}
                }
                if(attached==null)continue;
                var settings=SoftBoneSettings.Create(kind,body.RotationDamping);
                // Conservative swing envelope inside the authored joint's widest
                // angular range. This is secondary bone motion, not a Bullet port.
                float range=Mathf.Max(attached.RotationMin.magnitude,attached.RotationMax.magnitude)*MmsMath.Rad2Deg;
                settings.Limit=Mathf.Min(settings.Limit,range);
                if(attached.SpringRotation.sqrMagnitude>1e-6f)settings.Frequency=Mathf.Clamp(Mathf.Sqrt(attached.SpringRotation.magnitude/Mathf.Max(.1f,body.Mass)),6f,18f);
                if(result[i]==null || settings.Limit<result[i].Limit)result[i]=settings;
            }
            return result;
        }

        public static int[] ClassifySecondaryMotion(PmxData source)
        {
            if(!source.AlreadyUnitySpace)return ClassifyPmxStructure(source);
            int count=source.Bones.Count;
            int[] kinds=new int[count]; byte[] state=new byte[count];
            List<int>[] children=new List<int>[count];
            for(int i=0;i<count;i++)
            {
                int parent=source.Bones[i].Parent;
                if(parent<0 || parent>=count) continue;
                if(children[parent]==null) children[parent]=new List<int>();
                children[parent].Add(i);
            }
            for(int i=0;i<count;i++) ResolveMotionKind(source,i,kinds,state,children);
            InferSecondaryMotion(source,kinds,children);
            if(source.VrmSpringDefined)
                for(int i=0;i<count;i++)
                {
                    if(!source.Springs.ContainsKey(i)) { kinds[i]=0; continue; }
                    if(kinds[i]!=0)continue;
                    int parent=source.Bones[i].Parent;
                    kinds[i]=MotionAccessory;
                    for(int guard=0;parent>=0&&parent<count&&guard<count;guard++,parent=source.Bones[parent].Parent)
                    {
                        string mapped=MapBone(source.Bones[parent].Name)??source.Bones[parent].Name;
                        if(mapped=="head_rig"){kinds[i]=MotionHair;break;}
                        if(mapped=="hips"){kinds[i]=MotionSkirt;break;}
                    }
                }
            return kinds;
        }

        // PMX has no hair/clothes enum. Infer roles from authored attachment
        // topology and skinned geometry, never secondary-bone/material names.
        public static int[] ClassifyPmxStructure(PmxData source)
        {
            int n=source.Bones.Count,m=source.RigidBodies.Count;
            var kinds=new int[n];var mapped=new string[n];var attachment=new string[n];
            var dynamic=new bool[n];var physical=new bool[n];
            var bodyRole=new string[m];var graph=new List<int>[m];
            float headY=0f;Vector3 head=Vector3.zero;bool hasHead=false;
            float lo=float.MaxValue,hi=float.MinValue;
            foreach(var pos in source.Positions){lo=Math.Min(lo,pos.y);hi=Math.Max(hi,pos.y);}
            float height=Math.Max(.001f,hi-lo);
            for(int i=0;i<n;i++)
            {
                mapped[i]=MapBone(source.Bones[i].Name)??MapBone(source.Bones[i].EnglishName);
                if(mapped[i]=="head_rig"){head=source.Bones[i].Position;headY=head.y;hasHead=true;}
                attachment[i]=Attachment(source,source.Bones[i].Parent);
            }
            foreach(var joint in source.Joints)
            {
                int a=joint.RigidA,b=joint.RigidB;if(a<0||b<0||a>=m||b>=m||a==b)continue;
                if(graph[a]==null)graph[a]=new List<int>();if(graph[b]==null)graph[b]=new List<int>();
                graph[a].Add(b);graph[b].Add(a);
            }
            var queue=new Queue<int>();
            for(int i=0;i<m;i++)
            {
                var body=source.RigidBodies[i];int b=body.Bone;if(b<0||b>=n)continue;
                physical[b]=true;if(body.Mode!=0)dynamic[b]=true;
                // Seed all animated body proxies together. A breadth-first walk
                // assigns the nearest authored anchor without crossing another.
                if(body.Mode==0){bodyRole[i]=mapped[b]??attachment[b];if(bodyRole[i]!=null)queue.Enqueue(i);}
            }
            while(queue.Count>0)
            {
                int a=queue.Dequeue();if(graph[a]==null)continue;
                foreach(int b in graph[a])if(bodyRole[b]==null && source.RigidBodies[b].Mode!=0)
                {bodyRole[b]=bodyRole[a];queue.Enqueue(b);}
            }
            for(int i=0;i<m;i++)
            {
                var body=source.RigidBodies[i];int b=body.Bone;if(b<0||b>=n||mapped[b]!=null||source.Bones[b].Ik)continue;
                string anchor=bodyRole[i]??attachment[b];if(anchor==null)continue;
                if(anchor=="head_rig")kinds[b]=MotionHair;
                else if(body.Mode!=0)
                    kinds[b]=anchor=="hips"||anchor=="lower_body"?MotionSkirt:
                        anchor=="chest"||anchor.StartsWith("spine",StringComparison.Ordinal)||anchor.StartsWith("arm_",StringComparison.Ordinal)||anchor.StartsWith("forearm_",StringComparison.Ordinal)?MotionClothes:MotionAccessory;
            }
            // Disconnected indexed mesh pieces are evidence for anonymous or
            // unrigged long hair. Use crown attachment, downward extent and
            // weighted ownership; body skin and shoulder garments are excluded.
            if(hasHead && source.Indices!=null && source.VertexBones!=null)
            {
                int vCount=source.Positions.Length;var parent=new int[vCount];for(int v=0;v<vCount;v++)parent[v]=v;
                for(int t=0;t+2<source.Indices.Length;t+=3){StructuralUnion(parent,source.Indices[t],source.Indices[t+1]);StructuralUnion(parent,source.Indices[t],source.Indices[t+2]);}
                var pieces=new Dictionary<int,List<int>>();
                for(int v=0;v<vCount;v++){int root=StructuralRoot(parent,v);List<int> list;if(!pieces.TryGetValue(root,out list)){list=new List<int>();pieces[root]=list;}list.Add(v);}
                var evidence=new float[n];var total=new float[n];
                foreach(var piece in pieces.Values)
                {
                    float top=float.MinValue,bottom=float.MaxValue;Vector3 crown=Vector3.zero;int crownCount=0;float bodyWeight=0f;
                    foreach(int v in piece){top=Math.Max(top,source.Positions[v].y);bottom=Math.Min(bottom,source.Positions[v].y);}
                    if(top<headY-height*.035f || top-bottom<height*.13f)continue;
                    foreach(int v in piece)
                    {
                        if(source.Positions[v].y>top-height*.05f){crown+=source.Positions[v];crownCount++;}
                        for(int k=0;k<4;k++){int b=source.VertexBones[v][k];if(b>=0&&b<n&&mapped[b]!=null&&mapped[b]!="head_rig")bodyWeight+=source.VertexWeights[v][k];}
                    }
                    if(crownCount==0 || bodyWeight>piece.Count*.2f || (crown/crownCount-head).sqrMagnitude>height*height*.04f)continue;
                    foreach(int v in piece)for(int k=0;k<4;k++){int b=source.VertexBones[v][k];if(b>=0&&b<n)evidence[b]+=source.VertexWeights[v][k];}
                }
                for(int v=0;v<vCount;v++)for(int k=0;k<4;k++){int b=source.VertexBones[v][k];if(b>=0&&b<n)total[b]+=source.VertexWeights[v][k];}
                for(int i=0;i<n;i++)if(mapped[i]==null&&!source.Bones[i].Ik&&evidence[i]>.05f&&evidence[i]>=total[i]*.65f)kinds[i]=MotionHair;
            }
            // Propagate only down a secondary branch, stopping at primary body
            // controls. Bone ordering is not assumed to be parent-first.
            for(int pass=0;pass<n;pass++)
            {
                bool changed=false;for(int i=0;i<n;i++)
                {int p=source.Bones[i].Parent;if(kinds[i]==0&&mapped[i]==null&&!source.Bones[i].Ik&&p>=0&&p<n&&kinds[p]!=0){kinds[i]=kinds[p];changed=true;}}
                if(!changed)break;
            }
            // YYB long hair uses 右/左HZ*, HA*, HB*, HC* bones. They are parented
            // to the head but are not named with the usual 髪/HAIR keywords, so
            // the generic pass leaves them undriven and the long cards hang.
            if((source.Name ?? "").IndexOf("YYB",StringComparison.OrdinalIgnoreCase)>=0)
                for(int i=0;i<n;i++)
                {
                    string nm=source.Bones[i].Name;
                    if(nm!=null && nm.Length>=3 && (nm[0]=='右'||nm[0]=='左')
                        && nm[1]=='H' && char.IsLetter(nm[2])) kinds[i]|=MotionHair;
                }
            return kinds;
        }
        static int StructuralRoot(int[] parent,int v){while(parent[v]!=v){parent[v]=parent[parent[v]];v=parent[v];}return v;}
        static void StructuralUnion(int[] parent,int a,int b){if(a<0||b<0||a>=parent.Length||b>=parent.Length)return;a=StructuralRoot(parent,a);b=StructuralRoot(parent,b);if(a!=b)parent[b]=a;}
        public static bool[] AuthoredHairBones(PmxData source,int[] kinds)
        {
            var result=new bool[source.Bones.Count];
            foreach(var body in source.RigidBodies)if(body.Bone>=0&&body.Bone<result.Length&&(kinds[body.Bone]&MotionHair)!=0)result[body.Bone]=true;
            return result;
        }

        /// <summary>
        /// True when the PMX ships an authored MMD rig for the <em>long</em> hair:
        /// a simulated rigid body (mode 1/2), coupled by a joint, drives a
        /// hair-named bone whose chain reaches away from the scalp. Such a model
        /// already has working tail physics and must not have its hair
        /// re-weighted onto the synthetic bundle solver, which only knows the
        /// long shells it can find and leaves the rest rigid. A model with
        /// physics only on the fringe (YYB Miku) keeps the synthetic tails.
        /// </summary>
        /// <summary>
        /// Direction a simulated one-bone piece hangs, taken from the joint graph
        /// instead of the bone tail. Auto-generated cloth rigs (a static waistband
        /// ring plus a lattice of mode-1 bodies, every bone parented to the hips)
        /// write the tail as a token millimetre offset that points anywhere; what
        /// MMD actually uses is the joint to the ring below. Returns, per bone,
        /// the offset to the lowest joined neighbour (PMX model space, unscaled).
        /// </summary>
        public static bool[] BuildGraphTails(PmxData source, Vector3[] tails)
        {
            int n = source == null ? 0 : source.Bones.Count;
            bool[] has = new bool[n];
            if (n == 0 || source.Joints.Count == 0 || tails == null || tails.Length < n) return has;
            List<int>[] joints = new List<int>[n];
            for (int j = 0; j < source.Joints.Count; j++)
            {
                PmxJoint joint = source.Joints[j];
                int a = joint.RigidA >= 0 && joint.RigidA < source.RigidBodies.Count
                    ? source.RigidBodies[joint.RigidA].Bone : -1;
                int b = joint.RigidB >= 0 && joint.RigidB < source.RigidBodies.Count
                    ? source.RigidBodies[joint.RigidB].Bone : -1;
                if (a < 0 || b < 0 || a == b || a >= n || b >= n) continue;
                if (joints[a] == null) joints[a] = new List<int>();
                if (joints[b] == null) joints[b] = new List<int>();
                joints[a].Add(b);
                joints[b].Add(a);
            }
            for (int i = 0; i < n; i++)
            {
                if (joints[i] == null) continue;
                int best = -1, above = -1;
                // A "below" neighbour has to be clearly lower; a ring neighbour
                // sits at the same height and must not become the segment.
                float bestDrop = 0.05f, bestRise = 0.05f;
                for (int k = 0; k < joints[i].Count; k++)
                {
                    int other = joints[i][k];
                    float drop = source.Bones[i].Position.y - source.Bones[other].Position.y;
                    if (drop > bestDrop)
                    {
                        bestDrop = drop;
                        best = other;
                    }
                    else if (-drop > bestRise)
                    {
                        bestRise = -drop;
                        above = other;
                    }
                }
                if (best < 0)
                {
                    // The hem ring has nothing below it. It hangs the same way as
                    // the ring it joins: continue downward past the link above.
                    if (above < 0) continue;
                    tails[i] = source.Bones[i].Position - source.Bones[above].Position;
                }
                else
                {
                    tails[i] = source.Bones[best].Position - source.Bones[i].Position;
                }
                has[i] = true;
            }
            return has;
        }

        /// <summary>
        /// Fills the game-space rest position of every bone, moving the bones MMD
        /// drives with a rigid body onto that body. Rigid bodies normally sit
        /// within a few centimetres of their bone (the body is a box around the
        /// joint, and the head/limb bodies of the sample rigs are 0.1-0.25 m off),
        /// but lattice rigs (the YYB sailor collar) park the bone object a metre
        /// from the cloth it skins and let the body decide where the joint is; the
        /// mesh would then swing on a metre-long lever. Only simulated cloth and
        /// hair bones are eligible - the game-driven bones (head, arms, legs) keep
        /// their pivot because the converter retargets their rotation, never a body.
        /// Bind poses are built from these transforms afterwards, so the mesh does
        /// not move at rest. Also marks which bones MMD itself simulates (mode 1/2).
        /// </summary>
        private static void ApplyRigidBodyPlacement(PmxData src, int[] kind, bool[] physicsDriven,
            Vector3[] worldPos)
        {
            int n = src.Bones.Count;
            for (int i = 0; i < n; i++)
            {
                worldPos[i] = src.AlreadyUnitySpace ? src.Bones[i].Position : ToGame(src.Bones[i].Position);
            }
            // -1 marks a bone without a dynamic body; it is never moved.
            float[] nearest = new float[n];
            Vector3[] nearestPos = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                nearest[i] = -1f;
            }
            for (int b = 0; b < src.RigidBodies.Count; b++)
            {
                PmxRigidBody body = src.RigidBodies[b];
                if (body.Mode == 0 || body.Bone < 0 || body.Bone >= n) continue;
                physicsDriven[body.Bone] = true;
                Vector3 pos = ToGame(body.Position);
                float distance = (pos - worldPos[body.Bone]).sqrMagnitude;
                if (distance < nearest[body.Bone] || nearest[body.Bone] < 0f)
                {
                    nearest[body.Bone] = distance;
                    nearestPos[body.Bone] = pos;
                }
            }
            // 0.4 m in game space: well above the 0.25 m of the most off-centre
            // ordinary body in the installed models, and still less than half of
            // the broken lattice's metre.
            for (int i = 0; i < n; i++)
            {
                if (kind[i] != 0 && nearest[i] > 0.16f)
                {
                    worldPos[i] = nearestPos[i];
                }
            }
        }

        /// <summary>
        /// The parent MMD's joint graph implies for a lattice cloth bone, when it
        /// disagrees with the PMX transform parent. The YYB collar chains
        /// 后_0→…→后_5 by joints but parents 后_3 to the skirt hem, so the strand
        /// builder hangs the lower collar rows off a simulated skirt bone. Only
        /// bones MMD drives with a body whose PMX parent is itself simulated cloth
        /// are considered (the author detaching one panel from an unrelated bone);
        /// a bone whose parent already is a joint neighbour keeps its hierarchy
        /// parent, which covers every ordinary skirt and hair chain. The bone must
        /// also be one whose pivot was broken (moved onto its body): of the 44
        /// installed models only the YYB collar places a cloth bone a metre away
        /// from its body, so every other rig keeps its authored hierarchy even
        /// where its joints cross to another panel.
        /// </summary>
        private static int[] BuildPhysicsParents(PmxData src, int[] kind, bool[] physicsDriven,
            bool[] keep, Vector3[] worldPos)
        {
            int n = src.Bones.Count;
            int[] parent = new int[n];
            for (int i = 0; i < n; i++)
            {
                parent[i] = -1;
            }
            if (src.Joints.Count == 0 || worldPos == null) return parent;

            List<int>[] joined = new List<int>[n];
            for (int j = 0; j < src.Joints.Count; j++)
            {
                PmxJoint joint = src.Joints[j];
                if (joint.RigidA < 0 || joint.RigidA >= src.RigidBodies.Count) continue;
                if (joint.RigidB < 0 || joint.RigidB >= src.RigidBodies.Count) continue;
                int a = src.RigidBodies[joint.RigidA].Bone;
                int b = src.RigidBodies[joint.RigidB].Bone;
                if (a < 0 || a >= n || b < 0 || b >= n || a == b) continue;
                if (joined[a] == null) joined[a] = new List<int>();
                if (joined[b] == null) joined[b] = new List<int>();
                joined[a].Add(b);
                joined[b].Add(a);
            }

            for (int i = 0; i < n; i++)
            {
                if (!physicsDriven[i] || kind[i] == 0 || joined[i] == null) continue;
                // Only a bone whose pivot was broken in the file (and therefore
                // moved onto its body) has a hierarchy parent its author cannot
                // have meant to drive it.
                if ((worldPos[i] - ToGame(src.Bones[i].Position)).sqrMagnitude <= 1e-6f)
                {
                    continue;
                }
                int p = src.Bones[i].Parent;
                if (p < 0 || p >= n || kind[p] == 0) continue;
                List<int> members = joined[i];
                bool parentJoined = false;
                for (int k = 0; k < members.Count; k++)
                {
                    if (members[k] == p)
                    {
                        parentJoined = true;
                        break;
                    }
                }
                if (parentJoined) continue;
                // The row above: the joined neighbour furthest up. Ring neighbours
                // sit at the same height, so a 1 cm floor leaves only real rows.
                int above = -1;
                float bestRise = 0.01f;
                for (int k = 0; k < members.Count; k++)
                {
                    int other = members[k];
                    if (!keep[other] || kind[other] == 0) continue;
                    if ((kind[other] & ~MotionLightHair) != (kind[i] & ~MotionLightHair)) continue;
                    float rise = worldPos[other].y - worldPos[i].y;
                    if (rise > bestRise)
                    {
                        bestRise = rise;
                        above = other;
                    }
                }
                if (above < 0) continue;
                // Adopting a bone from its own subtree would make a cycle.
                bool cycle = false;
                int walk = above;
                for (int guard = 0; walk >= 0 && walk < n && guard <= n; guard++)
                {
                    if (walk == i)
                    {
                        cycle = true;
                        break;
                    }
                    walk = src.Bones[walk].Parent;
                }
                if (!cycle) parent[i] = above;
            }
            return parent;
        }

        public static bool HasNativeHairPhysics(PmxData source)
        {return source!=null && HasNativeHairPhysicsFromKinds(source,ClassifySecondaryMotion(source));}
        static bool HasNativeHairPhysicsFromKinds(PmxData source,int[] kinds)
        {
            if(source==null || source.RigidBodies.Count==0) return false;
            int n=source.Bones.Count;
            HashSet<int> joined=new HashSet<int>();
            for(int j=0;j<source.Joints.Count;j++)
            {
                PmxJoint joint=source.Joints[j];
                if(joint.RigidA>=0 && joint.RigidA<source.RigidBodies.Count) joined.Add(source.RigidBodies[joint.RigidA].Bone);
                if(joint.RigidB>=0 && joint.RigidB<source.RigidBodies.Count) joined.Add(source.RigidBodies[joint.RigidB].Bone);
            }
            bool[] hair=Array.ConvertAll(kinds,kind=>(kind&MotionHair)!=0);
            List<int>[] children=new List<int>[n];
            for(int i=0;i<n;i++)
            {
                int p=source.Bones[i].Parent;
                if(!hair[i] || p<0 || p>=n) continue;
                if(children[p]==null) children[p]=new List<int>();
                children[p].Add(i);
            }
            // The chain is measured in PMX units (1000 units ~ 71 m in game,
            // i.e. one game metre is 12.5 units). 3 units ~ 0.24 m: a fringe
            // strand is under one unit, a real tail several.
            for(int b=0;b<source.RigidBodies.Count;b++)
            {
                PmxRigidBody body=source.RigidBodies[b];
                if(body.Mode==0 || body.Bone<0 || body.Bone>=n || !joined.Contains(body.Bone)) continue;
                if(!hair[body.Bone]) continue;
                int root=body.Bone, guard=0;
                while(guard++<n)
                {
                    int p=source.Bones[root].Parent;
                    if(p<0 || p>=n || !hair[p]) break;
                    root=p;
                }
                float span=0f; int cur=root; guard=0;
                while(guard++<64 && children[cur]!=null && children[cur].Count>0)
                {
                    int next=children[cur][0];
                    Vector3 a=source.Bones[cur].Position, c=source.Bones[next].Position;
                    Vector3 d=c-a;
                    span+=(float)Math.Sqrt(d.x*d.x+d.y*d.y+d.z*d.z);
                    cur=next;
                    if(children[cur]==null || children[cur].Count!=1) break;
                }
                if(span>=3f) return true;
            }
            return false;
        }

        private static readonly string[] InferenceExcludedNames={"固定","eye","mouth","jaw","teeth","tongue","brow","breast","bust","butt","目","口","舌","歯","眉","胸","臀","センター先"};
        private static readonly string[] GarmentMaterialNames={"cloth","dress","fabric","sleeve","garment","衣服","衣装","布料","着物","ワンピース"};
        private static bool CanInferMotion(PmxBone bone)
        {
            if(bone.Ik || MapBone(bone.Name)!=null || MapBone(bone.EnglishName)!=null || FoldTarget(bone.Name)!=null) return false;
            string label=NormalizeText(bone.Name+" "+bone.EnglishName).ToLowerInvariant();
            return !ContainsKeyword(label,InferenceExcludedNames);
        }
        private static bool IsRootControl(PmxData source,int index)
        {
            // Root-level helper markers such as センター先/Y先 sit at the model
            // origin and drive rig controls, not cloth. Their few weighted
            // vertices are enough to pull a visible spike across the skirt.
            // Check the whole branch: the Y-tip markers are children of センター先.
            for(int guard=0;index>=0 && index<source.Bones.Count && guard<source.Bones.Count;guard++)
            {
                PmxBone bone=source.Bones[index];
                if(bone.Parent<0 || bone.Parent>=source.Bones.Count) return false;
                PmxBone parent=source.Bones[bone.Parent];
                string mapped=MapBone(parent.Name) ?? MapBone(parent.EnglishName);
                if(mapped=="miku_root" && bone.Position.sqrMagnitude<0.0004f) return true;
                index=bone.Parent;
            }
            return false;
        }
        private static int MaterialMotionKind(PmxMaterial material)
        {
            int kind=ClassifyMotionName(material.Name);
            if(kind==0) kind=ClassifyMotionName(material.EnglishName);
            if(kind==0) kind=ClassifyMotionName(TexturePaths.BaseName(material.Texture ?? ""));
            string label=NormalizeText(material.Name+" "+material.EnglishName+" "+material.Texture).ToLowerInvariant();
            if(kind==0 && ContainsKeyword(label,GarmentMaterialNames)) kind=MotionClothes;
            return kind;
        }
        private static string Attachment(PmxData source,int bone)
        {
            for(int guard=0;bone>=0 && bone<source.Bones.Count && guard<source.Bones.Count;guard++)
            {
                string mapped=MapBone(source.Bones[bone].Name) ?? MapBone(source.Bones[bone].EnglishName);
                if(mapped!=null) return mapped;
                bone=source.Bones[bone].Parent;
            }
            return null;
        }
        private static void InferSecondaryMotion(PmxData source,int[] kinds,List<int>[] children)
        {
            int n=kinds.Length;
            float[] total=new float[n], hair=new float[n], explicitHair=new float[n], skirt=new float[n], clothes=new float[n], accessory=new float[n];
            bool[] dynamic=new bool[n], anchored=new bool[n];
            int[] physicalName=new int[n];
            foreach(PmxRigidBody body in source.RigidBodies)
            {
                if(body.Bone<0 || body.Bone>=n) continue;
                if(body.Mode==0) anchored[body.Bone]=true;
                else
                {
                    // Mode 1/2 bodies are simulated whether or not a joint couples
                    // them to another body; a free body still swings its bone.
                    dynamic[body.Bone]=true;
                    physicalName[body.Bone]=ClassifyMotionName(body.Name);
                    if(physicalName[body.Bone]==0) physicalName[body.Bone]=ClassifyMotionName(body.EnglishName);
                }
            }
            if(source.Positions==null || source.VertexBones==null || source.VertexWeights==null || source.Indices==null) return;
            int[] stamps=new int[source.Positions.Length]; int cursor=0;
            for(int m=0;m<source.Materials.Count;m++)
            {
                PmxMaterial material=source.Materials[m]; int kind=MaterialMotionKind(material);
                bool labelledHair=(ClassifyMotionName(material.Name)&MotionHair)!=0 || (ClassifyMotionName(material.EnglishName)&MotionHair)!=0;
                int end=(int)Math.Min(source.Indices.Length,(long)cursor+Math.Max(0,material.SurfaceCount));
                for(int at=cursor;at<end;at++)
                {
                    int v=source.Indices[at];
                    if(v<0 || v>=stamps.Length || stamps[v]==m+1) continue;
                    stamps[v]=m+1;
                    for(int k=0;k<4;k++)
                    {
                        int b=source.VertexBones[v][k]; float w=source.VertexWeights[v][k];
                        if(b<0 || b>=n || w<=0f) continue;
                        total[b]+=w;
                        if((kind&MotionHair)!=0) hair[b]+=w;
                        if(labelledHair) explicitHair[b]+=w;
                        if((kind&MotionSkirt)!=0) skirt[b]+=w;
                        if((kind&MotionClothes)!=0) clothes[b]+=w;
                        if((kind&MotionAccessory)!=0) accessory[b]+=w;
                    }
                }
                cursor=end;
            }
            float lo=float.MaxValue, hi=float.MinValue, hips=0f;
            Vector3 head=Vector3.zero; bool hasHead=false;
            foreach(Vector3 position in source.Positions) { lo=Math.Min(lo,position.y); hi=Math.Max(hi,position.y); }
            float height=Math.Max(hi-lo,0.001f);
            for(int i=0;i<n;i++)
                if(MapBone(source.Bones[i].Name)=="hips" || MapBone(source.Bones[i].Name)=="lower_body") { hips=source.Bones[i].Position.y; break; }
            for(int i=0;i<n;i++)
                if(MapBone(source.Bones[i].Name)=="head_rig") { head=source.Bones[i].Position; hasHead=true; break; }
            for(int i=0;i<n;i++)
            {
                if(!CanInferMotion(source.Bones[i]) || total[i]<0.05f) continue;
                // Cloth-generation tools can name a hair rig 裙_0_0. Actual
                // hair-labelled material ownership is stronger than that name.
                if((kinds[i]&(MotionSkirt|MotionClothes))!=0 && explicitHair[i]>=total[i]*.8f)
                    kinds[i]=MotionHair;
                if(kinds[i]!=0 || IsRootControl(source,i))continue;
                int kind=0; float required=total[i]*0.65f;
                if(hair[i]>=required) kind=MotionHair;
                else if(skirt[i]>=required) kind=MotionSkirt;
                else if(clothes[i]>=required) kind=MotionClothes;
                else if(accessory[i]>=required) kind=MotionAccessory;
                bool hasChain=children[i]!=null && children[i].Count>0;
                if(kind!=0 && kind!=MotionHair && (!hasChain && !dynamic[i] || anchored[i] && !dynamic[i])) kind=0;
                // A129 kept name/geometry for the kind, but long hair still has
                // to be driven by its authored MMD chains. Without the rigid-body
                // ownership pass those bones never become strand chains and the
                // long hair is left rigid.
                if(kind==0 && dynamic[i]) kind=physicalName[i];
                if(kind==0 && dynamic[i])
                {
                    // Anonymous physical chains: use body attachment and reach,
                    // never a spatial guess on an isolated chest/face joint.
                    int links=1,current=i; Vector3 start=source.Bones[i].Position;
                    float reach=0f,minY=start.y;
                    while(links<64 && children[current]!=null && children[current].Count==1)
                    {
                        int child=children[current][0];
                        if(!CanInferMotion(source.Bones[child])) break;
                        Vector3 pos=source.Bones[child].Position;
                        Vector3 delta=pos-start;
                        float distance=(float)Math.Sqrt(delta.x*delta.x+delta.y*delta.y+delta.z*delta.z);
                        reach=Math.Max(reach,distance); minY=Math.Min(minY,pos.y);
                        current=child; links++;
                    }
                    string attachment=Attachment(source,source.Bones[i].Parent);
                    Vector3 toHead=start-head;
                    bool nearHead=hasHead && toHead.sqrMagnitude<height*height*0.0225f
                        && (attachment==null || attachment.StartsWith("miku_",StringComparison.Ordinal));
                    if((attachment=="head_rig" || nearHead) && links>=2 && reach>=height*0.05f)
                        // Only the fringe/ahoge names are leashed. Short chains
                        // elsewhere (side locks, buns) simulate without a limit.
                        kind=MotionHair;
                    else if(links>=3 && reach>=height*0.05f && (attachment=="hips" || attachment=="lower_body") && minY<hips-height*0.02f)
                        kind=MotionSkirt;
                    else if(links>=3 && reach>=height*0.06f && attachment!=null
                        && ((attachment.StartsWith("spine",StringComparison.Ordinal) || attachment=="chest") && minY<hips
                            || attachment.StartsWith("arm_",StringComparison.Ordinal)
                            || attachment.StartsWith("forearm_",StringComparison.Ordinal))) kind=MotionClothes;
                }
                kinds[i]=kind;
            }
            // Forward traversal fills anonymous bridge/tip nodes only after a
            // confident seed. Body controls and explicitly fixed anchors stop it.
            Queue<int> pending=new Queue<int>();
            for(int i=0;i<n;i++) if(kinds[i]!=0) pending.Enqueue(i);
            while(pending.Count>0)
            {
                int parent=pending.Dequeue(); if(children[parent]==null) continue;
                foreach(int child in children[parent])
                {
                    if(kinds[child]!=0 || !CanInferMotion(source.Bones[child]) || IsRootControl(source,child) || anchored[child] && !dynamic[child]) continue;
                    kinds[child]=kinds[parent]; pending.Enqueue(child);
                }
            }
        }

        private static bool ContainsKeyword(string lower, string[] keywords)
        {
            for (int i = 0; i < keywords.Length; i++)
            {
                string key = keywords[i]; // Keywords are normalized constants.
                if (lower.IndexOf(key, StringComparison.Ordinal) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        public static bool IsHairName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }
            name = NormalizeText(name);
            if (ContainsKeyword(name.ToLowerInvariant(), HairKeywords)) return true;
            // Chinese numbered chains: 发1 / 发A2, without matching 发射器.
            string value = name.TrimStart('左', '右');
            if (value.Length < 2 || value[0] != '发') return false;
            for (int i=1;i<value.Length;i++)
                if (!char.IsDigit(value[i]) && !(value[i]>='A' && value[i]<='Z')
                    && !(value[i]>='a' && value[i]<='z') && value[i]!='_' && value[i]!='.') return false;
            return true;
        }

        /// <summary>Fringe or sideburn hair: it is simulated with a much stiffer,
        /// shorter leash than a tail, so it drifts instead of flipping around.</summary>
        public static bool IsLightHairName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }
            return ContainsKeyword(NormalizeText(name).ToLowerInvariant(), LightHairKeywords);
        }

        private static readonly string[] SkirtKeywords =
        {
            "スカート", "skirt", "裙", "ペチコート", "petticoat", "フリル", "frill"
        };

        private static readonly string[] ClothesKeywords =
        {
            "ケープ", "cape", "マント", "mantle", "コート", "coat", "ローブ", "robe",
            "ジャケット", "jacket", "上着", "外套", "披风", "斗篷", "长袖", "長袖", "袖摆", "袖擺", "振袖"
        };

        /// <summary>A skirt or petticoat panel chain. These swing like the hair, but
        /// they are driven by the SkirtPhysics switch and collide with the legs.</summary>
        public static bool IsSkirtName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }
            return ContainsKeyword(NormalizeText(name).ToLowerInvariant(), SkirtKeywords);
        }

        /// <summary>A cape, coat, mantle or robe chain: cloth like the skirt, but it
        /// hangs from the shoulders and is driven by the ClothesPhysics switch. Call
        /// this only after IsSkirtName, because "petticoat" also contains "coat".</summary>
        public static bool IsClothesName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }
            return ContainsKeyword(NormalizeText(name).ToLowerInvariant(), ClothesKeywords);
        }

        /// <summary>Hair or a hanging accessory such as a necktie. These bones are
        /// kept for the strand simulation; hair alone is also head geometry.</summary>
        public static bool IsPhysicsChainName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }
            string lower = NormalizeText(name).ToLowerInvariant();
            if (IsHairName(lower) || IsSkirtName(lower) || IsClothesName(lower) || ContainsKeyword(lower, ChainKeywords))
            {
                return true;
            }
            // YYB's 10th anniversary Miku names its necktie chain D1..D9. A bare
            // D plus digits is never a body bone, so it is safe to treat as cloth.
            if (lower.Length > 1 && lower[0] == 'd')
            {
                for (int i = 1; i < lower.Length; i++)
                {
                    if (lower[i] < '0' || lower[i] > '9')
                    {
                        return false;
                    }
                }
                return true;
            }
            return false;
        }

        /// <summary>MMD twist helpers: 腕捩1/2/3 and 手捩1/2/3 (optionally
        /// prefixed with 左/右). They are siblings of the main twist bone and
        /// carry its rotation at 25/50/75%, which is how the limb skin twists in
        /// a gradient. They are unmapped, so without this they would be folded
        /// away and the plug-in could only rotate one joint - the whole forearm
        /// or upper arm would turn at once.</summary>
        public static bool IsTwistHelperName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }
            int at = name.IndexOf("捩", StringComparison.Ordinal);
            if (at <= 0 || at + 1 >= name.Length)
            {
                return false;
            }
            char limb = name[at - 1];
            if (limb != '腕' && limb != '手' && limb != '首')
            {
                return false;
            }
            for (int i = at + 1; i < name.Length; i++)
            {
                if (name[i] < '0' || name[i] > '9')
                {
                    return false;
                }
            }
            return true;
        }

        private static void MarkAncestors(PmxData src, bool[] keep)
        {
            int n = keep.Length;
            for (int i = 0; i < n; i++)
            {
                if (!keep[i])
                {
                    continue;
                }
                int p = src.Bones[i].Parent;
                int guard = 0;
                while (p >= 0 && p < n && !keep[p] && guard++ < n)
                {
                    keep[p] = true;
                    p = src.Bones[p].Parent;
                }
            }
        }

        private static Vector3 ToGame(Vector3 p)
        {
            return new Vector3(-p.x * UnitScale, p.y * UnitScale, -p.z * UnitScale);
        }

        /// <summary>Rotate a direction into game space (scale-free).</summary>
        public static Vector3 DirToGame(Vector3 p)
        {
            return new Vector3(-p.x, p.y, -p.z);
        }

        public static ModelData Convert(PmxData src, string modelName)
        {
            if (src == null || src.Bones.Count == 0)
            {
                throw new InvalidDataException("PMX has no bones");
            }

            int boneCount = src.Bones.Count;
            string[] mapped = new string[boneCount];
            bool[] deformCopy = new bool[boneCount];
            Dictionary<string, List<int>> claims = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            for (int i = 0; i < boneCount; i++)
            {
                bool viaD;
                string game = MapBone(src.Bones[i].Name, out viaD);
                deformCopy[i] = viaD;
                mapped[i] = game;
                if (game != null)
                {
                    List<int> list;
                    if (!claims.TryGetValue(game, out list))
                    {
                        list = new List<int>();
                        claims[game] = list;
                    }
                    list.Add(i);
                }
            }

            // MMD rigs often skin the legs to "D" deform copies (左足D, 左ひざD ...)
            // that stand at exactly the same position as the standard bone and copy its
            // motion. Only the standard bone is driven by the game, so fold the copy
            // into it; otherwise the mesh would stay put while 左足 rotates.
            int[] keeper = new int[boneCount];
            for (int i = 0; i < boneCount; i++)
            {
                keeper[i] = i;
            }
            foreach (KeyValuePair<string, List<int>> claim in claims)
            {
                if (claim.Value.Count < 2)
                {
                    continue;
                }
                int best = claim.Value[0];
                for (int k = 0; k < claim.Value.Count; k++)
                {
                    if (!deformCopy[claim.Value[k]])
                    {
                        best = claim.Value[k];
                        break;
                    }
                }
                for (int k = 0; k < claim.Value.Count; k++)
                {
                    int index = claim.Value[k];
                    keeper[index] = best;
                    if (index != best)
                    {
                        mapped[index] = null;
                    }
                }
            }

            // Only the bones the game rig drives are kept, plus the hair and
            // hanging-accessory chains that get simulated. MMD rigs carry hundreds
            // of helper, physics and morph bones; a SkinnedMeshRenderer cannot skin
            // that many. Every other bone is folded into its nearest kept ancestor:
            // at rest the two are identical, so the mesh is unchanged, and none of
            // them are animated anyway.
            bool[] keep = new bool[boneCount];
            int[] secondaryMotion = ClassifySecondaryMotion(src);
            bool[] authoredHair=AuthoredHairBones(src,secondaryMotion);
            var authoredBody=new PmxRigidBody[boneCount];
            foreach(var definition in src.RigidBodies)
                if(definition.Bone>=0 && definition.Bone<boneCount && (authoredBody[definition.Bone]==null || definition.Mode>authoredBody[definition.Bone].Mode))authoredBody[definition.Bone]=definition;
            bool[] anchoredByJoint=new bool[boneCount];
            foreach(var joint in src.Joints)
            {
                if(joint.Type!=0 || joint.RigidA<0 || joint.RigidB<0 || joint.RigidA>=src.RigidBodies.Count || joint.RigidB>=src.RigidBodies.Count)continue;
                if(joint.MoveMin.sqrMagnitude+joint.MoveMax.sqrMagnitude+joint.RotationMin.sqrMagnitude+joint.RotationMax.sqrMagnitude>1e-10f)continue;
                var ra=src.RigidBodies[joint.RigidA];var rb=src.RigidBodies[joint.RigidB];
                if(ra.Mode==0 && rb.Bone>=0 && rb.Bone<boneCount)anchoredByJoint[rb.Bone]=true;
                if(rb.Mode==0 && ra.Bone>=0 && ra.Bone<boneCount)anchoredByJoint[ra.Bone]=true;
            }
            SoftBoneSettings[] softMotion = BuildSoftMotion(src);
            bool[] rigidSleeve=new bool[boneCount];
            string identity=(src.Name??"")+" "+modelName;
            if(identity.IndexOf("Skadi",StringComparison.OrdinalIgnoreCase)>=0 || identity.Contains("濁心スカジ") || identity.Contains("浊心斯卡蒂"))
            {
                int offset=0;
                foreach(var material in src.Materials)
                {
                    string label=(material.Name??"").ToLowerInvariant();
                    if(label.Contains("sleeve") || label.Contains("袖"))
                        for(int t=offset;t<offset+material.SurfaceCount;t++)
                        {
                            int v=src.Indices[t];
                            for(int k=0;k<4;k++)
                            {int bone=src.VertexBones[v][k];if(bone>=0 && bone<boneCount && mapped[bone]==null && (secondaryMotion[bone]&MotionHair)==0 && src.VertexWeights[v][k]>.01f)rigidSleeve[bone]=true;}
                        }
                    offset+=material.SurfaceCount;
                }
                for(int i=0;i<boneCount;i++)if(rigidSleeve[i])secondaryMotion[i]=0;
            }
            for (int i = 0; i < boneCount; i++)
            {
                if (mapped[i] != null || secondaryMotion[i] != 0 || softMotion[i] != null
                    || IsTwistHelperName(src.Bones[i].Name))
                {
                    keep[i] = true;
                }
            }
            MarkAncestors(src, keep);
            foreach(NativeSpring spring in src.Springs.Values)
                foreach(NativeSpringCollider collider in spring.Colliders)
                    for(int i=0;i<boneCount;i++) if(src.Bones[i].Name==collider.BoneName) keep[i]=true;
            MarkAncestors(src, keep);

            // A weighted bone whose whole chain is unmapped (no standard names at
            // all) still has to have somewhere to hang: keep the top of that chain.
            bool[] weighted = new bool[boneCount];
            bool anyWeighted = false;
            for (int i = 0; i < src.VertexBones.Length && !anyWeighted; i++)
            {
                int[] bi = src.VertexBones[i];
                float[] bw = src.VertexWeights[i];
                for (int k = 0; k < 4; k++)
                {
                    if (bw[k] > 1e-4f && bi[k] >= 0 && bi[k] < boneCount)
                    {
                        weighted[bi[k]] = true;
                        anyWeighted = true;
                    }
                }
            }
            if (anyWeighted)
            {
                bool changed = false;
                for (int i = 0; i < boneCount; i++)
                {
                    if (!weighted[i] || keep[i])
                    {
                        continue;
                    }
                    int top = i;
                    int p = src.Bones[i].Parent;
                    int guard = 0;
                    while (p >= 0 && p < boneCount && guard++ < boneCount)
                    {
                        top = p;
                        p = src.Bones[p].Parent;
                    }
                    if (!keep[top])
                    {
                        keep[top] = true;
                        changed = true;
                    }
                }
                if (changed)
                {
                    MarkAncestors(src, keep);
                }
            }

            // MMD moves a physics bone with its rigid body, not through its
            // transform parent, and auto-generated lattice rigs rely on that: a
            // collar row can be parented to the skirt hem while its joints chain
            // it to the row above, and the bone object can sit far from the cloth
            // it skins. Take the body's position for the bone and the joint
            // graph's row for its simulation parent. Bind poses are rebuilt from
            // these transforms, so the mesh is unchanged at rest; only the pivots
            // the cloth swings around move.
            bool[] physicsDriven = new bool[boneCount];
            Vector3[] worldPos = new Vector3[boneCount];
            ApplyRigidBodyPlacement(src, secondaryMotion, physicsDriven, worldPos);
            int[] physicsParent = BuildPhysicsParents(src, secondaryMotion, physicsDriven, keep, worldPos);
            // A deform copy may survive because an accessory is parented to it.
            // Folding only its skin weights left this retained transform static,
            // so e.g. a shoelace anchor stayed behind while the calf animated.
            var followsCanonical=new bool[boneCount];
            for(int i=0;i<boneCount;i++)if(keep[i]&&keeper[i]!=i&&keep[keeper[i]])
            {
                int canonical=keeper[i];bool cycle=false;
                for(int ancestor=canonical,guard=0;ancestor>=0&&ancestor<boneCount&&guard++<boneCount;ancestor=physicsParent[ancestor]>=0?physicsParent[ancestor]:src.Bones[ancestor].Parent)if(ancestor==i){cycle=true;break;}
                if(!cycle){physicsParent[i]=canonical;followsCanonical[i]=true;}
            }


            // VRM bind rotations, conjugated into game space (the same 180 degree Y
            // rotation the positions get from ToGame). PMX leaves this null.
            Quaternion[] boneWorldRot = null;
            if (src.BoneWorldRot != null && src.BoneWorldRot.Length == boneCount)
            {
                boneWorldRot = new Quaternion[boneCount];
                for (int i = 0; i < boneCount; i++)
                {
                    Quaternion q = src.BoneWorldRot[i];
                    boneWorldRot[i] = src.AlreadyUnitySpace
                        ? q
                        : new Quaternion(-q.x, q.y, -q.z, q.w);
                }
            }

            int[] newIndex = new int[boneCount];
            for (int i = 0; i < boneCount; i++)
            {
                newIndex[i] = -1;
            }
            List<int> order = new List<int>();
            // Depth-first from the roots keeps every parent before its children.
            int[] childCount = new int[boneCount];
            for (int i = 0; i < boneCount; i++)
            {
                int p = physicsParent[i] >= 0 ? physicsParent[i] : src.Bones[i].Parent;
                if (p >= 0 && p < boneCount)
                {
                    childCount[p]++;
                }
            }
            int[] childCursor = new int[boneCount];
            int[][] children = new int[boneCount][];
            for (int i = 0; i < boneCount; i++)
            {
                children[i] = childCount[i] > 0 ? new int[childCount[i]] : null;
            }
            for (int i = 0; i < boneCount; i++)
            {
                int p = physicsParent[i] >= 0 ? physicsParent[i] : src.Bones[i].Parent;
                if (p >= 0 && p < boneCount && children[p] != null)
                {
                    children[p][childCursor[p]++] = i;
                }
            }

            Stack<int> stack = new Stack<int>();
            for (int i = boneCount - 1; i >= 0; i--)
            {
                int p = physicsParent[i] >= 0 ? physicsParent[i] : src.Bones[i].Parent;
                if (keep[i] && (p < 0 || p >= boneCount || !keep[p]))
                {
                    stack.Push(i);
                }
            }
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                if (newIndex[i] >= 0)
                {
                    continue;
                }
                newIndex[i] = order.Count;
                order.Add(i);
                int[] kids = children[i];
                if (kids != null)
                {
                    for (int k = kids.Length - 1; k >= 0; k--)
                    {
                        if (keep[kids[k]] && newIndex[kids[k]] < 0)
                        {
                            stack.Push(kids[k]);
                        }
                    }
                }
            }

            Dictionary<string, int> keptByName =
                new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < boneCount; i++)
            {
                if (mapped[i] != null && newIndex[i] >= 0)
                {
                    keptByName[mapped[i]] = newIndex[i];
                }
            }

            // Dropped bones are folded into their nearest kept ancestor. Duplicate
            // claims (the "D" copies) start at the bone that owns the game name.
            // MMD helper bones override that with the limb bone they belong to.
            int[] resolve = new int[boneCount];
            string[] foldTargets = new string[boneCount];
            for (int i = 0; i < boneCount; i++) foldTargets[i] = FoldTarget(src.Bones[i].Name);
            // Co-located numbered upper-arm driver (e.g. HDO IA's 腕２)
            // is a parallel deformation chain. Its elbow helper lies along the
            // upper arm, so walking through this alias carries both with it.
            for (int i = 0; i < boneCount; i++)
            {
                string canon = Canon(src.Bones[i].Name);
                if (canon != "腕２.L" && canon != "腕２.R" && canon != "腕2.L" && canon != "腕2.R") continue;
                string target = canon.EndsWith(".L") ? "shoulder_L" : "shoulder_R";
                for (int j = 0; j < boneCount; j++)
                    if (mapped[j] == target && (src.Bones[j].Position-src.Bones[i].Position).sqrMagnitude < 0.0001f)
                    { foldTargets[i] = target; break; }
            }
            for (int i = 0; i < boneCount; i++)
            {
                string fold = foldTargets[i];
                int foldIndex;
                if (fold != null && keptByName.TryGetValue(fold, out foldIndex))
                {
                    resolve[i] = foldIndex;
                    continue;
                }
                int p = keeper[i];
                int guard = 0;
                bool resolvedAlias = false;
                while (p >= 0 && p < boneCount && guard++ <= boneCount)
                {
                    p = keeper[p];
                    if (p < 0 || p >= boneCount)
                    {
                        break;
                    }
                    // Apply a helper alias while walking ancestors too. A sleeve
                    // below 手W/ひじW must follow that limb, not skip all helpers
                    // and land on the first retained shoulder bone.
                    string ancestorFold = foldTargets[p];
                    if (ancestorFold != null && keptByName.TryGetValue(ancestorFold, out foldIndex))
                    {
                        resolve[i] = foldIndex;
                        resolvedAlias = true;
                        break;
                    }
                    if (keep[p]) break;
                    p = src.Bones[p].Parent;
                }
                if (!resolvedAlias) resolve[i] = p >= 0 && p < boneCount ? newIndex[p] : -1;
            }

            ModelData model = new ModelData();
            Vector3 leftEye=Vector3.zero,rightEye=Vector3.zero;bool hasLeftEye=false,hasRightEye=false;
            foreach(var eye in src.Bones)
            {
                foreach(string raw in new[]{eye.Name,eye.EnglishName})
                {
                    string n=(raw??"").ToLowerInvariant().Replace("_","").Replace(".","").Replace("-","").Replace(" ","");
                    bool left=n=="左目"||n=="左眼"||n=="lefteye"||n=="eyel"||n=="eyeleft"||n=="目l"||n=="眼l";
                    bool right=n=="右目"||n=="右眼"||n=="righteye"||n=="eyer"||n=="eyeright"||n=="目r"||n=="眼r";
                    if(left&&!hasLeftEye){leftEye=src.AlreadyUnitySpace?eye.Position:ToGame(eye.Position);hasLeftEye=true;}
                    if(right&&!hasRightEye){rightEye=src.AlreadyUnitySpace?eye.Position:ToGame(eye.Position);hasRightEye=true;}
                }
            }
            if(hasLeftEye&&hasRightEye){model.HasEyeAnchor=true;model.EyePosition=(leftEye+rightEye)*.5f;}
            model.VrmSource = src.AlreadyUnitySpace;
            model.PreserveYybHairLayout=(src.Name ?? "").IndexOf("YYB",StringComparison.OrdinalIgnoreCase)>=0;
            model.HasAuthoredSpringDefinition = src.VrmSpringDefined;
            model.HasNativeHairPhysics=HasNativeHairPhysicsFromKinds(src,secondaryMotion);
            // Lattice cloth rigs point their bones' joints at the ring below; that
            // is the only usable segment direction such a bone has.
            Vector3[] graphTails=new Vector3[boneCount];
            bool[] hasGraphTail=BuildGraphTails(src,graphTails);
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            for (int n = 0; n < order.Count; n++)
            {
                int i = order[n];
                PmxBone pb = src.Bones[i];
                BoneData b = new BoneData();

                string boneName = mapped[i];
                if (string.IsNullOrEmpty(boneName))
                {
                    // Unmapped bones keep their PMX name, which the hair scan and
                    // the diagnostics rely on.
                    boneName = string.IsNullOrEmpty(pb.Name) ? "pmx_bone_" + i : pb.Name;
                }
                if (!names.Add(boneName))
                {
                    string baseName = boneName;
                    int suffix = 2;
                    while (!names.Add(boneName = baseName + "_" + suffix))
                    {
                        suffix++;
                    }
                }
                b.Name = boneName;
                b.AuthoredKinematic=anchoredByJoint[i];
                if(authoredBody[i]!=null)
                {b.AuthoredBodyMode=authoredBody[i].Mode;b.AuthoredMass=authoredBody[i].Mass;b.AuthoredDrag=authoredBody[i].MoveDamping;}
                b.SecondaryMotion = secondaryMotion[i];
                b.InferredHair=!src.AlreadyUnitySpace && (secondaryMotion[i]&MotionHair)!=0 && !authoredHair[i];
                b.SoftMotion = softMotion[i];
                NativeSpring spring;
                if(src.Springs.TryGetValue(i,out spring)) b.Spring=spring;
                b.IkControl = pb.Ik;
                b.PhysicsDriven = physicsDriven[i] && !rigidSleeve[i];

                int newParent = -1;
                int parentPmx = physicsParent[i] >= 0 ? physicsParent[i] : pb.Parent;
                if (parentPmx >= 0 && parentPmx < boneCount && newIndex[parentPmx] >= 0)
                {
                    newParent = newIndex[parentPmx];
                }
                b.Parent = newParent;
                if (!followsCanonical[i] && pb.InheritsRotation && pb.InheritParent >= 0 &&
                    pb.InheritParent < boneCount && newIndex[pb.InheritParent] >= 0)
                {
                    b.InheritsRotation = true;
                    b.InheritParent = newIndex[pb.InheritParent];
                    b.InheritRatio = pb.InheritRatio;
                }

                Vector3 world = worldPos[i];
                Vector3 parentWorld = newParent >= 0
                    ? worldPos[parentPmx]
                    : Vector3.zero;
                if (boneWorldRot != null)
                {
                    // VRM: bones have a real bind rotation, so the local transform is
                    // expressed in the parent's bind frame instead of a plain offset.
                    Quaternion parentRot = parentPmx >= 0
                        ? boneWorldRot[parentPmx]
                        : Quaternion.identity;
#if MMS_OFFLINE_PROBE
                    // Unity's native inverse is unavailable outside the player.
                    float norm = parentRot.x*parentRot.x + parentRot.y*parentRot.y
                        + parentRot.z*parentRot.z + parentRot.w*parentRot.w;
                    Quaternion invParent = norm > 1e-12f ? new Quaternion(-parentRot.x/norm,
                        -parentRot.y/norm, -parentRot.z/norm, parentRot.w/norm) : Quaternion.identity;
#else
                    Quaternion invParent = Quaternion.Inverse(parentRot);
#endif
                    b.LocalPos = invParent * (world - parentWorld);
                    b.LocalRot = invParent * boneWorldRot[i];
                }
                else
                {
                    b.LocalPos = world - parentWorld;
                    b.LocalRot = Quaternion.identity;
                }
                // A tail is a direction, so the same mirror/scale applies without
                // the parent offset.
                b.Tail = ToGame(pb.Tail);
                b.GraphTail = ToGame(graphTails[i]);
                b.HasGraphTail = hasGraphTail[i] && !rigidSleeve[i];
                model.Bones.Add(b);
            }

            foreach(var joint in src.Joints)
            {
                if(joint.Type!=0 || joint.RigidA<0 || joint.RigidB<0 || joint.RigidA>=src.RigidBodies.Count || joint.RigidB>=src.RigidBodies.Count)continue;
                int sa=src.RigidBodies[joint.RigidA].Bone,sb=src.RigidBodies[joint.RigidB].Bone;
                if(sa<0||sb<0||sa>=boneCount||sb>=boneCount || (secondaryMotion[sa]&MotionHair)==0 || (secondaryMotion[sb]&MotionHair)==0)continue;
                int ra=resolve[sa],rb=resolve[sb];if(ra!=rb && ra>=0 && rb>=0)model.HairLinks.Add(new HairDistanceLink{A=ra,B=rb});
            }

            if(!src.AlreadyUnitySpace && src.RigidBodies.Count>0)
                model.MmdHair=new MmdHairDefinition(src.RigidBodies.ToArray(),src.Joints.ToArray(),(int[])resolve.Clone(),
                    Array.ConvertAll(secondaryMotion,kind=>(kind&MotionHair)!=0),(bool[])anchoredByJoint.Clone()){SourceBones=src.Bones.ToArray(),PhysicsParents=(int[])physicsParent.Clone()};

            // ---- materials
            for (int i = 0; i < src.Materials.Count; i++)
            {
                PmxMaterial pm = src.Materials[i];
                MaterialData m = new MaterialData();
                m.Name = pm.Name;
                m.Pbr=pm.Pbr;
                string materialName=(pm.Name??"").ToLowerInvariant();
                bool baseFace=materialName=="顔"||materialName=="顔エッジ"
                    ||materialName=="face"||materialName=="face edge"||materialName=="脸"||materialName=="臉";
                m.FlatFace=!src.AlreadyUnitySpace && baseFace && pm.Alpha>=.999f
                    && !pm.SharedToon && pm.ToonIndex<0 && (pm.Flags&8)==0;
                // Keep the directory part: tex/hair.png and spa/hair.png are
                // different files and MMD resolves them relative to the model.
                m.Texture = TexturePaths.Normalize(pm.Texture);
                m.Sphere=TexturePaths.Normalize(pm.Sphere);m.SphereMode=pm.SphereMode;
                m.PmxSpecular=new Color(pm.Specular.x,pm.Specular.y,pm.Specular.z,1);m.PmxSpecularPower=pm.SpecularStrength;
                m.Cull = pm.NoCull ? 0 : 2;
                m.Diffuse = new Color(pm.Diffuse.x, pm.Diffuse.y, pm.Diffuse.z, 1f);
                m.Alpha = Mathf.Clamp01(pm.Alpha);
                model.Materials.Add(m);
            }

            // ---- face -> material assignment
            // PMX stores the per-material index counts, and faces are usually in
            // material order; trust the counts when they add up, otherwise fall
            // back to the flat face list with material 0.
            int triangleCount = src.Indices.Length / 3;
            int[] triangleMaterial = new int[triangleCount];
            int cursor = 0;
            bool countsOk = true;
            int total = 0;
            for (int i = 0; i < src.Materials.Count; i++)
            {
                total += src.Materials[i].SurfaceCount;
            }
            if (total != src.Indices.Length)
            {
                countsOk = false;
            }
            if (countsOk)
            {
                int t = 0;
                for (int mi = 0; mi < src.Materials.Count; mi++)
                {
                    int faces = src.Materials[mi].SurfaceCount / 3;
                    for (int k = 0; k < faces && t < triangleCount; k++)
                    {
                        triangleMaterial[t++] = mi;
                    }
                }
                cursor = t;
            }
            for (; cursor < triangleCount; cursor++)
            {
                triangleMaterial[cursor] = 0;
            }

            // ---- head / body split
            int headPmxBone = -1;
            for (int i = 0; i < boneCount; i++)
            {
                if (string.Equals(mapped[i], "head_rig", StringComparison.Ordinal))
                {
                    headPmxBone = i;
                    break;
                }
            }

            bool[] headBones = new bool[boneCount];
            if (headPmxBone >= 0)
            {
                for (int i = 0; i < boneCount; i++)
                {
                    // Face bones (eyes, jaw, ...) belong to the head mesh. Imported
                    // hair goes there too: a fringe hanging in front of the face would
                    // otherwise stay visible (and block the camera) in first person.
                    if ((secondaryMotion[i] & MotionHair) != 0)
                    {
                        headBones[i] = true;
                        continue;
                    }
                    int p = i;
                    int guard = 0;
                    while (p >= 0 && p < boneCount && guard++ <= boneCount)
                    {
                        if (p == headPmxBone)
                        {
                            headBones[i] = true;
                            break;
                        }
                        p = src.Bones[p].Parent;
                    }
                }
            }

            bool[] headTriangle = new bool[triangleCount];
            int headFaces = 0;
            if (headPmxBone >= 0)
            {
                for (int t = 0; t < triangleCount; t++)
                {
                    bool all = true;
                    for (int k = 0; k < 3 && all; k++)
                    {
                        int v = src.Indices[t * 3 + k];
                        int dom = DominantBone(src, v);
                        if (dom < 0 || !headBones[dom])
                        {
                            all = false;
                        }
                    }
                    if (all)
                    {
                        headTriangle[t] = true;
                        headFaces++;
                    }
                }
            }

            // MMD's zero-alpha expression surfaces overlap the neutral face.
            // Preserve their authored invisibility, while retaining the existing
            // treatment of optional zero-alpha clothing. No model-name rules.
            int[] headByMaterial=new int[src.Materials.Count],allByMaterial=new int[src.Materials.Count];
            for(int t=0;t<triangleCount;t++)
            {int m=triangleMaterial[t];if(m>=0 && m<allByMaterial.Length){allByMaterial[m]++;if(headTriangle[t])headByMaterial[m]++;}}
            for(int m=0;m<allByMaterial.Length;m++)
                model.Materials[m].AuthoredHiddenHead=src.Materials[m].Alpha<=.02f && (model.Materials[m].Name.ToLowerInvariant().Contains("face")||model.Materials[m].Name.Contains("顔")||model.Materials[m].Name.Contains("脸")) && allByMaterial[m]>0
                    && headByMaterial[m]>=allByMaterial[m]*.9f;

            string safeName = string.IsNullOrEmpty(modelName) ? "Model" : modelName.Trim();
            if (safeName == "Miku")
            {
                safeName = "PMX_Miku";
            }

            Vector3[] shadingNormals=src.Normals;
            MeshData body = BuildMesh(src, resolve, triangleMaterial, headTriangle, false,
                safeName + "_Body", MeshData.RoleBody,shadingNormals);
            model.Meshes.Add(body);
            if (headFaces > 0)
            {
                MeshData head = BuildMesh(src, resolve, triangleMaterial, headTriangle, true,
                    safeName + "_Head", MeshData.RoleHead,shadingNormals);
                model.Meshes.Add(head);
            }

            return model;
        }

        private static int DominantBone(PmxData src, int vertex)
        {
            int[] bi = src.VertexBones[vertex];
            float[] bw = src.VertexWeights[vertex];
            int best = -1;
            float bestW = 0f;
            for (int k = 0; k < 4; k++)
            {
                if (bw[k] > bestW)
                {
                    bestW = bw[k];
                    best = bi[k];
                }
            }
            return best;
        }

        private static MeshData BuildMesh(PmxData src, int[] resolve, int[] triangleMaterial,
                                          bool[] headTriangle, bool wantHead, string name, int role,Vector3[] shadingNormals)
        {
            int triangleCount = triangleMaterial.Length;
            int[] remap = new int[src.Positions.Length];
            for (int i = 0; i < remap.Length; i++)
            {
                remap[i] = -1;
            }

            List<int> used = new List<int>();
            Dictionary<int, List<int>> subFaces = new Dictionary<int, List<int>>();

            for (int t = 0; t < triangleCount; t++)
            {
                if (headTriangle[t] != wantHead)
                {
                    continue;
                }
                int mi = triangleMaterial[t];
                List<int> list;
                if (!subFaces.TryGetValue(mi, out list))
                {
                    list = new List<int>();
                    subFaces[mi] = list;
                }
                for (int k = 0; k < 3; k++)
                {
                    int v = src.Indices[t * 3 + k];
                    if (remap[v] < 0)
                    {
                        remap[v] = used.Count;
                        used.Add(v);
                    }
                    list.Add(remap[v]);
                }
            }

            MeshData md = new MeshData();
            md.Name = name;
            md.Role = role;
            int n = used.Count;
            md.Vertices = new Vector3[n];
            md.Normals = new Vector3[n];
            md.Uvs = new Vector2[n];
            md.Weights = new BoneWeight[n];
            // Four reusable scratch slots instead of two tiny arrays per vertex.
            // Only [0,count) is read; each newly used slot is overwritten.
            int[] idx = new int[4];
            float[] wgt = new float[4];

            for (int i = 0; i < n; i++)
            {
                int v = used[i];
                md.Vertices[i] = src.AlreadyUnitySpace ? src.Positions[v] : ToGame(src.Positions[v]);
                Vector3 nrm = src.AlreadyUnitySpace ? shadingNormals[v] : DirToGame(shadingNormals[v]);
                md.Normals[i] = nrm.sqrMagnitude > 1e-8f ? nrm.normalized : Vector3.up;
                // PMX UV origin is the top-left corner; Unity's is bottom-left.
                md.Uvs[i] = new Vector2(src.Uvs[v].x, 1f - src.Uvs[v].y);

                int[] bi = src.VertexBones[v];
                float[] bw = src.VertexWeights[v];
                // Several PMX bones can fold into one kept bone, so merge first and
                // then keep the four heaviest influences.
                int count = 0;
                for (int k = 0; k < 4; k++)
                {
                    if (bw[k] <= 1e-5f)
                    {
                        continue;
                    }
                    int nb = resolve[bi[k]];
                    if (nb < 0)
                    {
                        continue;
                    }
                    int found = -1;
                    for (int j = 0; j < count; j++)
                    {
                        if (idx[j] == nb)
                        {
                            found = j;
                            break;
                        }
                    }
                    if (found >= 0)
                    {
                        wgt[found] += bw[k];
                    }
                    else if (count < 4)
                    {
                        idx[count] = nb;
                        wgt[count] = bw[k];
                        count++;
                    }
                    else
                    {
                        int min = 0;
                        for (int j = 1; j < 4; j++)
                        {
                            if (wgt[j] < wgt[min])
                            {
                                min = j;
                            }
                        }
                        if (bw[k] > wgt[min])
                        {
                            idx[min] = nb;
                            wgt[min] = bw[k];
                        }
                    }
                }

                float sum = 0f;
                for (int j = 0; j < count; j++)
                {
                    sum += wgt[j];
                }
                if (sum <= 1e-6f)
                {
                    idx[0] = 0;
                    wgt[0] = 1f;
                    count = 1;
                    sum = 1f;
                }

                BoneWeight w = new BoneWeight();
                for (int j = 0; j < count; j++)
                {
                    float weight = wgt[j] / sum;
#if ANDROID_PORT
                    if (j == 0)
                    {
                        w.m_BoneIndex0 = idx[j]; w.m_Weight0 = weight;
                    }
                    else if (j == 1)
                    {
                        w.m_BoneIndex1 = idx[j]; w.m_Weight1 = weight;
                    }
                    else if (j == 2)
                    {
                        w.m_BoneIndex2 = idx[j]; w.m_Weight2 = weight;
                    }
                    else
                    {
                        w.m_BoneIndex3 = idx[j]; w.m_Weight3 = weight;
                    }
#else
                    if (j == 0)
                    {
                        w.boneIndex0 = idx[j]; w.weight0 = weight;
                    }
                    else if (j == 1)
                    {
                        w.boneIndex1 = idx[j]; w.weight1 = weight;
                    }
                    else if (j == 2)
                    {
                        w.boneIndex2 = idx[j]; w.weight2 = weight;
                    }
                    else
                    {
                        w.boneIndex3 = idx[j]; w.weight3 = weight;
                    }
#endif
                }
                md.Weights[i] = w;
            }

            List<int> keys = new List<int>(subFaces.Keys);
            keys.Sort();
            md.SubMeshMaterials = new int[keys.Count];
            md.Indices = new int[keys.Count][];
            for (int s = 0; s < keys.Count; s++)
            {
                md.SubMeshMaterials[s] = keys[s];
                md.Indices[s] = subFaces[keys[s]].ToArray();
            }
            return md;
        }
    }

    // ----------------------------------------------------------------------
    // BMP / TGA decoding, for the texture formats Unity's LoadImage rejects.
    // Both return null when the data is not a format they understand.
    // ----------------------------------------------------------------------

    internal static class TextureDecoder
    {
        internal sealed class Pixels
        {
            public Color32[] Colors;public int Width,Height;
            public Texture2D Upload()
            {
                var texture=new Texture2D(Width,Height,TextureFormat.RGBA32,true,false);
                try{texture.SetPixels32(Colors);texture.Apply(true,false);return texture;}
                catch{UnityEngine.Object.Destroy(texture);throw;}
            }
        }
        public static Texture2D Decode(byte[] data)
        {var pixels=DecodePixels(data);return pixels==null?null:pixels.Upload();}
        public static Pixels DecodePixels(byte[] data)
        {
            if (data == null || data.Length < 26)
            {
                return null;
            }
            if (data[0] == (byte)'B' && data[1] == (byte)'M')
            {
                return DecodeBmp(data);
            }
            if (data.Length >= 128 &&
                data[0] == (byte)'D' && data[1] == (byte)'D' &&
                data[2] == (byte)'S' && data[3] == (byte)' ')
            {
                return DecodeDds(data);
            }
            return DecodeTga(data);
        }

        private static Pixels Finish(Color32[] pixels, int width, int height)
        {
            // MMD reads BMP/TGA through D3DX, which treats a file with no alpha
            // data as opaque. A 32-bit file whose alpha bytes are all zero carries
            // no usable transparency (many MMD BMPs store zero there); keeping it
            // would draw the whole material invisible.
            bool anyAlpha = false;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a != 0)
                {
                    anyAlpha = true;
                    break;
                }
            }
            if (!anyAlpha)
            {
                for (int i = 0; i < pixels.Length; i++)
                {
                    pixels[i].a = 255;
                }
            }
            return new Pixels{Colors=pixels,Width=width,Height=height};
        }

        private static Pixels DecodeBmp(byte[] d)
        {
            try
            {
                int offset = BitConverter.ToInt32(d, 10);
                int headerSize = BitConverter.ToInt32(d, 14);
                if (headerSize < 12)
                {
                    return null;
                }
                int width = BitConverter.ToInt32(d, 18);
                int height = BitConverter.ToInt32(d, 22);
                int bpp = BitConverter.ToInt16(d, 28);
                int compression = BitConverter.ToInt32(d, 30);
                if (width <= 0 || width > 8192 || height == 0 || Math.Abs(height) > 8192)
                {
                    return null;
                }
                if ((bpp != 24 && bpp != 32) || (compression != 0 && compression != 3))
                {
                    return null;
                }

                int h = Math.Abs(height);
                bool bottomUp = height > 0;
                int bytesPerPixel = bpp / 8;
                int stride = ((width * bpp + 31) / 32) * 4;
                if (offset + stride * h > d.Length)
                {
                    return null;
                }

                // Unity texture data is stored bottom-up: data row 0 is the bottom
                // row of the image. A BMP with a positive height also stores its
                // bottom row first, so those rows go straight through; only the
                // top-down (negative height) variant has to be reversed.
                Color32[] pixels = new Color32[width * h];
                for (int y = 0; y < h; y++)
                {
                    int row = bottomUp ? y : h - 1 - y;
                    int srcRow = offset + y * stride;
                    int dstRow = row * width;
                    for (int x = 0; x < width; x++)
                    {
                        int si = srcRow + x * bytesPerPixel;
                        byte b = d[si];
                        byte g = d[si + 1];
                        byte r = d[si + 2];
                        byte a = bytesPerPixel == 4 ? d[si + 3] : (byte)255;
                        pixels[dstRow + x] = new Color32(r, g, b, a);
                    }
                }
                return Finish(pixels, width, h);
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// DDS (DXT1/DXT3/DXT5), first mip only. MMD models ship DDS sheets for
        /// face and hair, and Unity's LoadImage does not understand the format:
        /// it reports success and hands back an 8x8 placeholder, which is how a
        /// whole face ended up textured with an unreadable smear. Only the base
        /// level is decoded; the game and the alpha scan use it alone.
        /// </summary>
        private static Pixels DecodeDds(byte[] d)
        {
            try
            {
                int height = BitConverter.ToInt32(d, 12);
                int width = BitConverter.ToInt32(d, 16);
                if (width <= 0 || height <= 0 || width > 8192 || height > 8192)
                {
                    return null;
                }
                string fourcc = Encoding.ASCII.GetString(d, 84, 4);
                int format;
                int blockSize;
                if (fourcc == "DXT1")
                {
                    format = 1;
                    blockSize = 8;
                }
                else if (fourcc == "DXT2" || fourcc == "DXT3")
                {
                    // DXT2 is DXT3 with premultiplied colour; the models do not
                    // use it, and reading it as DXT3 is still better than an
                    // 8x8 placeholder.
                    format = 2;
                    blockSize = 16;
                }
                else if (fourcc == "DXT4" || fourcc == "DXT5")
                {
                    format = 3;
                    blockSize = 16;
                }
                else
                {
                    return null;
                }

                int blocksX = (width + 3) / 4;
                int blocksY = (height + 3) / 4;
                const int offset = 128; // "DDS " + 31 dwords of header
                if ((long)offset + (long)blocksX * blocksY * blockSize > d.Length)
                {
                    return null;
                }

                // DDS row 0 is the top row; Unity's pixel array is bottom-up.
                Color32[] pixels = new Color32[width * height];
                Color32[] palette = new Color32[4];
                byte[] blockAlpha = new byte[16];
                for (int by = 0; by < blocksY; by++)
                {
                    for (int bx = 0; bx < blocksX; bx++)
                    {
                        int block = offset + (by * blocksX + bx) * blockSize;
                        int colorAt = format == 1 ? block : block + 8;
                        if (format == 2)
                        {
                            // 8 bytes of 4-bit alpha, one nibble per pixel.
                            ulong alphaBits = 0;
                            for (int k = 0; k < 8; k++)
                            {
                                alphaBits |= (ulong)d[block + k] << (8 * k);
                            }
                            for (int i = 0; i < 16; i++)
                            {
                                blockAlpha[i] = (byte)((int)((alphaBits >> (4 * i)) & 0xF) * 17);
                            }
                        }
                        else if (format == 3)
                        {
                            FillDxt5Alpha(d, block, blockAlpha);
                        }

                        int c0 = d[colorAt] | (d[colorAt + 1] << 8);
                        int c1 = d[colorAt + 2] | (d[colorAt + 3] << 8);
                        uint indices = (uint)(d[colorAt + 4]
                            | (d[colorAt + 5] << 8) | (d[colorAt + 6] << 16)
                            | (d[colorAt + 7] << 24));
                        Expand565(c0, out palette[0]);
                        Expand565(c1, out palette[1]);
                        bool fourColors = format != 1 || c0 > c1;
                        if (fourColors)
                        {
                            palette[2] = Mix(palette[0], palette[1], 2, 3);
                            palette[3] = Mix(palette[0], palette[1], 1, 3);
                        }
                        else
                        {
                            palette[2] = Mix(palette[0], palette[1], 1, 2);
                            palette[3] = new Color32(0, 0, 0, 0);
                        }

                        for (int y = 0; y < 4; y++)
                        {
                            int py = by * 4 + y;
                            if (py >= height)
                            {
                                break;
                            }
                            int row = height - 1 - py;
                            for (int x = 0; x < 4; x++)
                            {
                                int px = bx * 4 + x;
                                if (px >= width)
                                {
                                    break;
                                }
                                int i = y * 4 + x;
                                int ci = (int)((indices >> (2 * i)) & 0x3);
                                Color32 color = palette[ci];
                                if (format == 1)
                                {
                                    if (ci == 3 && !fourColors)
                                    {
                                        color.a = 0;
                                    }
                                    else
                                    {
                                        color.a = 255;
                                    }
                                }
                                else
                                {
                                    color.a = blockAlpha[i];
                                }
                                pixels[row * width + px] = color;
                            }
                        }
                    }
                }
                return Finish(pixels, width, height);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static void Expand565(int value, out Color32 color)
        {
            int r = (value >> 11) & 0x1F;
            int g = (value >> 5) & 0x3F;
            int b = value & 0x1F;
            color = new Color32((byte)((r << 3) | (r >> 2)),
                (byte)((g << 2) | (g >> 4)), (byte)((b << 3) | (b >> 2)), 255);
        }

        private static Color32 Mix(Color32 a, Color32 b, int wA, int wB)
        {
            return new Color32(
                (byte)((a.r * wA + b.r * wB) / (wA + wB)),
                (byte)((a.g * wA + b.g * wB) / (wA + wB)),
                (byte)((a.b * wA + b.b * wB) / (wA + wB)),
                (byte)((a.a * wA + b.a * wB) / (wA + wB)));
        }

        private static void FillDxt5Alpha(byte[] d, int block, byte[] alpha)
        {
            int a0 = d[block];
            int a1 = d[block + 1];
            ulong bits = 0;
            for (int i = 0; i < 6; i++)
            {
                bits |= (ulong)d[block + 2 + i] << (8 * i);
            }
            int[] palette = new int[8];
            palette[0] = a0;
            palette[1] = a1;
            if (a0 > a1)
            {
                for (int i = 1; i <= 6; i++)
                {
                    palette[i + 1] = ((7 - i) * a0 + i * a1) / 7;
                }
            }
            else
            {
                for (int i = 1; i <= 4; i++)
                {
                    palette[i + 1] = ((5 - i) * a0 + i * a1) / 5;
                }
                palette[6] = 0;
                palette[7] = 255;
            }
            for (int i = 0; i < 16; i++)
            {
                int ci = (int)((bits >> (3 * i)) & 0x7);
                alpha[i] = (byte)palette[ci];
            }
        }

        private static Pixels DecodeTga(byte[] d)
        {
            try
            {
                int idLength = d[0];
                int colorMapType = d[1];
                int imageType = d[2];
                if (colorMapType != 0 || (imageType != 2 && imageType != 10))
                {
                    return null;
                }
                int width = d[12] | (d[13] << 8);
                int height = d[14] | (d[15] << 8);
                int bpp = d[16];
                int descriptor = d[17];
                if (width <= 0 || height <= 0 || width > 8192 || height > 8192)
                {
                    return null;
                }
                if (bpp != 24 && bpp != 32)
                {
                    return null;
                }

                int bytesPerPixel = bpp / 8;
                int total = width * height;
                int offset = 18 + idLength;
                bool topDown = (descriptor & 0x20) != 0;
                // Descriptor bits 0-3 are the alpha-channel bit count. Zero means
                // the file carries no alpha even when it is stored as 32 bpp;
                // D3DX (and therefore MMD) reads those pixels as opaque.
                bool hasAlpha = bytesPerPixel == 4 && (descriptor & 0x0F) != 0;
                // Same orientation rule as the BMP reader: TGA's default is a
                // bottom-left origin, which already matches Unity's bottom-up pixel
                // array, so only the optional top-left origin needs reversing.
                Color32[] pixels = new Color32[total];

                if (imageType == 2)
                {
                    if (offset + total * bytesPerPixel > d.Length)
                    {
                        return null;
                    }
                    for (int i = 0; i < total; i++)
                    {
                        int si = offset + i * bytesPerPixel;
                        int y = i / width;
                        int x = i % width;
                        int row = topDown ? height - 1 - y : y;
                        byte b = d[si];
                        byte g = d[si + 1];
                        byte r = d[si + 2];
                        byte a = hasAlpha ? d[si + 3] : (byte)255;
                        pixels[row * width + x] = new Color32(r, g, b, a);
                    }
                }
                else
                {
                    int i = 0;
                    int p = offset;
                    while (i < total)
                    {
                        if (p >= d.Length)
                        {
                            return null;
                        }
                        int header = d[p++];
                        int count = (header & 0x7F) + 1;
                        if ((header & 0x80) != 0)
                        {
                            if (p + bytesPerPixel > d.Length)
                            {
                                return null;
                            }
                            byte b = d[p];
                            byte g = d[p + 1];
                            byte r = d[p + 2];
                            byte a = hasAlpha ? d[p + 3] : (byte)255;
                            p += bytesPerPixel;
                            for (int k = 0; k < count && i < total; k++, i++)
                            {
                                int y = i / width;
                                int x = i % width;
                                int row = topDown ? height - 1 - y : y;
                                pixels[row * width + x] = new Color32(r, g, b, a);
                            }
                        }
                        else
                        {
                            for (int k = 0; k < count && i < total; k++, i++)
                            {
                                if (p + bytesPerPixel > d.Length)
                                {
                                    return null;
                                }
                                byte b = d[p];
                                byte g = d[p + 1];
                                byte r = d[p + 2];
                                byte a = hasAlpha ? d[p + 3] : (byte)255;
                                p += bytesPerPixel;
                                int y = i / width;
                                int x = i % width;
                                int row = topDown ? height - 1 - y : y;
                                pixels[row * width + x] = new Color32(r, g, b, a);
                            }
                        }
                    }
                }
                return Finish(pixels, width, height);
            }
            catch (Exception)
            {
                return null;
            }
        }
    }

}
