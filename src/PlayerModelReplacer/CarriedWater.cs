using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace MikuPlayerReplacer
{
    // Game water simulation. The model is sampled read-only after retargeting.
    internal sealed class CarriedWater : IDisposable
    {
        const int TrailLength = 12, ProbeLimit = 96, FlightLimit = 320, SweepsPerTick = 120;
        const float StepTime = 1f / 30f, Gravity = 9.81f, Density = 998f, Tension = .072f;
        const float LooseDepth = .00026f;
        const float FilmDepth = .00022f, MinimumDrop = .0018f, MaximumDrop = .008f;
        static readonly Vector3 Centre = Vector3.one / 3;
        readonly List<Probe> probes = new List<Probe>(ProbeLimit);
        readonly List<SurfaceFlowStamp> moisture = new List<SurfaceFlowStamp>(ProbeLimit);
        readonly Flight[] flights = new Flight[FlightLimit];
        readonly ParticleSystem.Particle[] particles = new ParticleSystem.Particle[FlightLimit + ProbeLimit * 4];
        readonly RaycastHit[] hits = new RaycastHit[24];
        readonly WetSurfaceFilm film;
        readonly WaterEnvironment lighting;
        readonly MaterialPropertyBlock lightBlock = new MaterialPropertyBlock();
        readonly GameObject root;
        readonly ParticleSystem system;
        readonly ParticleSystemRenderer renderer;
        readonly Material material;
        readonly Mesh sphere;
        readonly RunoffMesh attached;
        readonly Transform owner;
        int flightCursor, sweepCursor, probeCursor, flightCount;
        float accumulated, poseElapsed, clock;
        Vector3 lastOwnerPosition;
        bool disposed;
        public float Wetness { get; private set; }
        public float CarriedVolume { get; private set; }
        internal int AirborneCount => flightCount;
        internal static float SphereVolume(float d) => MmsMath.PI * d * d * d / 6;
        static float Diameter(float v) => Mathf.Pow(6 * v / MmsMath.PI, 1f / 3);

        sealed class Surface
        {
            public readonly SkinnedMeshRenderer Skin;
            public readonly Vector3[] Vertices;
            public readonly int[] Triangles;
            public readonly Task<int[]> Topology;
            readonly Transform[] bones;
            readonly BoneWeight[] weights;
            readonly Matrix4x4[] bind, pose;
            readonly int[] poseStamp;
            int stamp;
            const int CacheSize = 512;
            readonly Vector3[] vertexPositions = new Vector3[CacheSize];
            readonly int[] vertexIds = new int[CacheSize], vertexFrames = new int[CacheSize];

            public Surface(SkinnedMeshRenderer skin)
            {
                Skin = skin;
                var mesh = skin.sharedMesh;
                Vertices = mesh.vertices;
                Triangles = mesh.triangles;
                bones = skin.bones;
                weights = mesh.boneWeights;
                bind = mesh.bindposes;
                pose = new Matrix4x4[Math.Min(bones.Length, bind.Length)];
                poseStamp = new int[pose.Length];
                Topology = Task.Run(() => Connect(Triangles));
            }

            static int[] Connect(int[] triangles)
            {
                var adjacent = new int[triangles.Length];
                var edges = new Dictionary<ulong, int>();
                for (int i = 0; i < adjacent.Length; i++)
                {
                    adjacent[i] = -1;
                    int face = i - i % 3;
                    int a = triangles[face + (i + 1) % 3], b = triangles[face + (i + 2) % 3];
                    ulong key = ((ulong)(uint)Math.Min(a, b) << 32) | (uint)Math.Max(a, b);
                    int earlier;
                    if (!edges.TryGetValue(key, out earlier)) edges.Add(key, i);
                    else if (adjacent[earlier] < 0)
                    {
                        adjacent[i] = earlier / 3;
                        adjacent[earlier] = face / 3;
                    }
                }
                return adjacent;
            }

            public void Refresh() { stamp++; }
            Vector3 Weighted(Vector3 vertex, int bone, float amount)
            {
                if (amount <= 0) return Vector3.zero;
                if (bone >= pose.Length || bones[bone] == null)
                    return Skin.transform.TransformPoint(vertex) * amount;
                if (poseStamp[bone] != stamp)
                {
                    pose[bone] = bones[bone].localToWorldMatrix * bind[bone];
                    poseStamp[bone] = stamp;
                }
                return pose[bone].MultiplyPoint3x4(vertex) * amount;
            }

            Vector3 Point(int index)
            {
                int slot = index & (CacheSize - 1);
                if (vertexFrames[slot] == stamp && vertexIds[slot] == index)
                    return vertexPositions[slot];
                vertexFrames[slot] = stamp;
                vertexIds[slot] = index;
                return vertexPositions[slot] = SkinPoint(index);
            }

            Vector3 SkinPoint(int index)
            {
                Vector3 v = Vertices[index];
                if (index >= weights.Length) return Skin.transform.TransformPoint(v);
                var w = weights[index];
                if (w.weight0 <= 0) return Skin.transform.TransformPoint(v);
                return Weighted(v, w.boneIndex0, w.weight0) + Weighted(v, w.boneIndex1, w.weight1)
                    + Weighted(v, w.boneIndex2, w.weight2) + Weighted(v, w.boneIndex3, w.weight3);
            }

            public Triangle Face(int index, bool rest = false)
            {
                int offset = index * 3;
                int a = Triangles[offset], b = Triangles[offset + 1], c = Triangles[offset + 2];
                return rest ? new Triangle(Vertices[a], Vertices[b], Vertices[c])
                    : new Triangle(Point(a), Point(b), Point(c));
            }
        }

        struct Triangle
        {
            public readonly Vector3 A, B, C;
            public Triangle(Vector3 a, Vector3 b, Vector3 c) { A = a; B = b; C = c; }
            public Vector3 Normal => Vector3.Cross(B - A, C - A).normalized;
            public Vector3 Point(Vector3 bary) => A * bary.x + B * bary.y + C * bary.z;
            public Vector3 Coordinates(Vector3 p)
            {
                Vector3 u = B - A, v = C - A, r = p - A;
                float uu = Vector3.Dot(u, u), uv = Vector3.Dot(u, v), vv = Vector3.Dot(v, v);
                float den = uu * vv - uv * uv;
                if (den <= 1e-16f) return Centre;
                float b = (vv * Vector3.Dot(u, r) - uv * Vector3.Dot(v, r)) / den;
                float c = (uu * Vector3.Dot(v, r) - uv * Vector3.Dot(u, r)) / den;
                return new Vector3(1 - b - c, b, c);
            }
        }

        sealed class Probe
        {
            public Surface Surface;
            public int Seed, Face;
            public Vector3 Bary = Centre, Previous, AnchorVelocity, Flow;
            public float Area, Water, Loose, Mobile, Damp;
            // Barycentric samples follow animation as the rivulet bends around the mesh.
            public readonly int[] TrailFaces = new int[TrailLength];
            public readonly Vector3[] TrailPoints = new Vector3[TrailLength];
            public int TrailCount;
            public bool Tracked, Immersed;
        }

        struct Flight
        {
            public Vector3 Position, Trace, Velocity;
            public float Volume, Age;
            public bool Secondary, Stream;
        }

        public CarriedWater(Transform owner, SkinnedMeshRenderer[] skins)
        {
            this.owner = owner;
            lastOwnerPosition = owner.position;
            film = new WetSurfaceFilm(skins) { LocalWetOnly = true, Visible = false };
            film.SetMoisture(moisture);
            lighting = new WaterEnvironment(owner);
            root = new GameObject("MMS_CarriedWater") { hideFlags = HideFlags.DontSave, layer = owner.gameObject.layer };
            material = new Material(WaterEffectShaders.Drop);
            material.SetFloat("_Rivulet", 2);
            material.SetFloat("_LabClear", 1);
            material.SetFloat("_WaterClip", 1);
            attached = new RunoffMesh("MMS Attached rivulets", ProbeLimit * (TrailLength + 1), owner.gameObject.layer);
            sphere = MakeSphere();
            system = root.AddComponent<ParticleSystem>();
            var main = system.main;
            main.playOnAwake = false;
            main.startSize3D = true;
            main.maxParticles = particles.Length;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.simulationSpeed = 0;
            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = false;
            renderer = root.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = sphere;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = false;
            WaterSceneCopy.Acquire((1 << root.layer) | 1);
            system.Play();
        }

        public System.Collections.IEnumerator Prepare(SkinnedMeshRenderer[] skins)
        {
            int remaining = ProbeLimit;
            int count = skins.Length;
            foreach (var skin in skins)
            {
                int quota = remaining / Math.Max(1, count--);
                if (quota == 0 || skin == null || skin.sharedMesh == null || !skin.sharedMesh.isReadable) continue;
                var surface = new Surface(skin);
                surface.Refresh();
                int faces = surface.Triangles.Length / 3;
                var areas = new float[faces];
                float total = 0;
                var scale = skin.transform.lossyScale;
                for (int i = 0; i < faces; i++)
                {
                    var t = surface.Face(i, true);
                    total += .5f * Vector3.Cross(Vector3.Scale(t.B - t.A, scale), Vector3.Scale(t.C - t.A, scale)).magnitude;
                    areas[i] = total;
                }
                quota = Math.Min(faces, quota);
                if (total > 0 && quota > 0)
                {
                    int face = 0;
                    for (int i = 0; i < quota; i++)
                    {
                        while (face < faces - 1 && areas[face] < total * (i + .5f) / quota) face++;
                        probes.Add(new Probe { Surface = surface, Seed = face, Face = face, Area = total / quota });
                    }
                    remaining -= quota;
                }
                yield return null;
            }
            float area = 0;
            foreach (var probe in probes) area += probe.Area;
            foreach (var probe in probes)
                probe.Area *= Mathf.Min(1, 2.8f / Mathf.Max(area, .001f));
            while (!film.PrepareNext()) yield return null;
        }

        public void RestoreWetness(float wet)
        {
            Wetness = Mathf.Clamp01(wet);
            foreach (var probe in probes)
            {
                probe.Mobile = 0;
                probe.TrailCount = 0;
                probe.Damp = Wetness;
                probe.Loose = probe.Area * LooseDepth * Wetness;
                probe.Water = probe.Area * FilmDepth * Wetness + probe.Loose;
            }
        }

        public void InvalidateVisibility() { film.InvalidateVisibility(); }

        public bool Step(float dt, float sea, bool interior, bool underwater, Camera camera, CarriedWaterGround ground)
        {
            if (dt <= 0) return renderer.enabled || film.VisibleSurfaces > 0;
            clock += dt;
            poseElapsed += dt;
            accumulated = Mathf.Min(StepTime * 3, accumulated + dt);
            Vector3 ownerPosition = owner.position;
            if ((ownerPosition - lastOwnerPosition).sqrMagnitude > 16)
            {
                if (flightCount > 0) Array.Clear(flights, 0, flights.Length);
                flightCount = 0;
                foreach (var probe in probes) probe.Tracked = false;
            }
            lastOwnerPosition = ownerPosition;
            // A dry rig far above the water, or in a dry room, has no work
            // until it approaches the surface or receives carried water again.
            if (!underwater && Wetness <= 0 && flightCount == 0
                && (interior || float.IsNaN(sea) || ownerPosition.y > sea + 4))
            {
                if (renderer.enabled) system.SetParticles(particles, 0);
                renderer.enabled = false;
                attached.Begin(); attached.End();
                if (film.Visible) { film.Visible = false; film.Step(0, sea, interior, clock); }
                accumulated = poseElapsed = 0;
                return false;
            }
            Surface last = null;
            foreach (var probe in probes)
            {
                if (last == probe.Surface) continue;
                last = probe.Surface;
                last.Refresh();
            }
            bool fullyImmersed = underwater && !interior;
            if (fullyImmersed && !float.IsNaN(sea))
                foreach (var probe in probes)
                    if (probe.Surface.Skin && probe.Surface.Skin.bounds.max.y > sea)
                    { fullyImmersed = false; break; }
            if (fullyImmersed)
            {
                if (renderer.enabled) system.SetParticles(particles, 0);
                renderer.enabled = false;
                attached.Begin(); attached.End();
                if (flightCount > 0) Array.Clear(flights, 0, flights.Length);
                flightCount = 0;
                foreach (var probe in probes)
                {
                    probe.Loose = probe.Area * LooseDepth;
                    probe.Water = probe.Area * FilmDepth + probe.Loose;
                    probe.Mobile = 0;
                    probe.Flow = Vector3.zero;
                    probe.TrailCount = 0;
                    probe.Face = probe.Seed;
                    probe.Bary = Centre;
                    probe.Damp = 1;
                    probe.Immersed = true;
                    probe.Tracked = false;
                }
                Wetness = 1;
                CarriedVolume = 0;
                foreach (var probe in probes) CarriedVolume += probe.Water;
                if (film.Visible) { film.Visible = false; film.Step(0, sea, interior, clock); }
                accumulated = poseElapsed = 0;
                return false;
            }

            // Skin poses arrive once per rendered frame. Measure anchor velocity once
            // using real elapsed time, even if the fluid catches up several ticks.
            bool simulate = accumulated >= StepTime;
            if (simulate)
            {
                float elapsed = Mathf.Min(StepTime * 3, poseElapsed);
                poseElapsed = 0;
                int count = probes.Count;
                int start = count == 0 ? 0 : probeCursor++ % count;
                int splashes = 2;
                float wet = 0, volume = 0;
                for (int n = 0; n < count; n++)
                {
                    var probe = probes[(start + n) % count];
                    UpdateProbe(probe, elapsed, sea, interior, ref splashes);
                    wet += probe.Damp;
                    volume += probe.Water;
                }
                Wetness = wet / Mathf.Max(1, count);
                CarriedVolume = volume;
                while (accumulated >= StepTime)
                {
                    SimulateFlight(StepTime, sea, interior, ground);
                    accumulated -= StepTime;
                }
            }
            return Render(sea, interior, camera);
        }

        void UpdateProbe(Probe probe, float dt, float sea, bool interior, ref int splashBudget)
        {
            if (probe.Surface.Skin == null) return;
            var face = probe.Surface.Face(probe.Face);
            Vector3 point = face.Point(probe.Bary), normal = face.Normal;
            Vector3 displacement = point - probe.Previous;
            bool tracked = probe.Tracked && displacement.sqrMagnitude < 4;
            Vector3 speed = tracked ? Vector3.ClampMagnitude(displacement / dt, 10) : Vector3.zero;
            Vector3 acceleration = tracked ? Vector3.ClampMagnitude((speed - probe.AnchorVelocity) / dt, 40) : Vector3.zero;
            bool immersed = !interior && !float.IsNaN(sea) && point.y < sea + (probe.Immersed ? .012f : -.008f);
            float capacity = probe.Area * FilmDepth;
            if (immersed)
            {
                if (!probe.Immersed && tracked && speed.y < -.65f && splashBudget > 0)
                {
                    Vector3 contact = Vector3.Lerp(probe.Previous, point, Mathf.InverseLerp(probe.Previous.y, point.y, sea));
                    contact.y = sea + .006f;
                    float lifted = SphereVolume(Mathf.Lerp(.004f, .009f, Mathf.InverseLerp(.65f, 4, -speed.y)));
                    if (Spray(contact, Vector3.up, speed, Vector3.zero, lifted, 1) > 0) splashBudget--;
                }
                probe.Loose = probe.Area * LooseDepth;
                probe.Water = capacity + probe.Loose;
                probe.Mobile = 0;
                probe.TrailCount = 0;
                probe.Damp = 1;
                probe.Flow = Vector3.zero;
                probe.Face = probe.Seed;
                probe.Bary = Centre;
                point = probe.Surface.Face(probe.Face).Point(Centre);
            }
            else
            {
                // Water is stored as cubic metres. Gravity drains the excess coating
                // into a mobile parcel, leaving a slowly evaporating pinned film.
                // The outer coating drains as finite slugs. The remaining film feeds
                // capillary beads separately, so a missed emission stays on the skin.
                float drainRate = 2f + Mathf.Min(5f, speed.magnitude);
                float slug = probe.Loose * (1 - Mathf.Exp(-dt * drainRate));
                if (slug >= SphereVolume(MinimumDrop))
                {
                    probe.Loose -= slug;
                    probe.Mobile += slug;
                }
                else probe.Loose = 0; // Residue joins the film, preserving total water.
                float evaporated = Mathf.Min(probe.Water - probe.Loose, probe.Area * .00000035f * dt);
                probe.Water -= evaporated;
                probe.Mobile = Mathf.Min(probe.Mobile, probe.Water);
                Vector3 effective = Vector3.down * Gravity - acceleration;
                Vector3 tangent = Vector3.ProjectOnPlane(effective, normal);
                float depth = (probe.Water - probe.Mobile - probe.Loose) / Mathf.Max(1e-8f, probe.Area);
                const float residual = .000018f;
                float excess = Mathf.Max(0, depth - residual);
                // Laminar gravity-film mean speed, limited for unresolved folds.
                float filmSpeed = Mathf.Min(.6f, tangent.magnitude * excess * excess / .000003f);
                float patchLength = Mathf.Max(.02f, Mathf.Sqrt(probe.Area));
                float feed = probe.Area * excess * (1 - Mathf.Exp(-filmSpeed * dt / patchLength));
                probe.Mobile += feed;
                probe.Damp = Mathf.Max(Mathf.Clamp01(depth / residual), probe.Damp - dt / 85);
                if (probe.Mobile >= SphereVolume(MinimumDrop))
                {
                    float diameter = Mathf.Min(MaximumDrop, Diameter(probe.Mobile));
                    float pinning = 1.2f * Tension / (Density * diameter * diameter);
                    Vector3 drive = tangent * Mathf.Max(0, 1 - pinning / Mathf.Max(.001f, tangent.magnitude));
                    probe.Flow = Vector3.ClampMagnitude((Vector3.ProjectOnPlane(probe.Flow, normal) + drive * dt) / (1 + dt * 12), .8f);
                    int previousFace = probe.Face;
                    Vector3 previousBary = probe.Bary;
                    bool edge = MoveOnSkin(probe, point + probe.Flow * dt);
                    var outlet = probe.Surface.Face(probe.Face);
                    Vector3 head = outlet.Point(probe.Bary);
                    if ((head - point).sqrMagnitude > .000001f)
                    {
                        for (int i = TrailLength - 1; i > 0; i--)
                        {
                            probe.TrailFaces[i] = probe.TrailFaces[i-1];
                            probe.TrailPoints[i] = probe.TrailPoints[i-1];
                        }
                        probe.TrailFaces[0] = previousFace;
                        probe.TrailPoints[0] = previousBary;
                        probe.TrailCount = Math.Min(TrailLength, probe.TrailCount + 1);
                    }
                    if ((edge && probe.Flow.sqrMagnitude > .0025f) || Vector3.Dot(effective, outlet.Normal) > pinning)
                    {
                        float release = Mathf.Min(probe.Mobile, SphereVolume(MaximumDrop));
                        if (Launch(head + outlet.Normal * diameter * .51f, speed + probe.Flow, release, false))
                        {
                            probe.Water -= release;
                            probe.Mobile -= release;
                            if (edge)
                            {
                                probe.Face = probe.Seed;
                                probe.Bary = Centre;
                                probe.Flow = Vector3.zero;
                                probe.TrailCount = 0;
                            }
                        }
                    }
                    point = probe.Surface.Face(probe.Face).Point(probe.Bary);
                }
            }
            probe.Immersed = immersed;
            probe.Tracked = true;
            probe.Previous = point;
            probe.AnchorVelocity = speed;
        }

        static bool MoveOnSkin(Probe probe, Vector3 target)
        {
            var topology = probe.Surface.Topology;
            for (int hop = 0; hop < 5; hop++)
            {
                var bary = probe.Surface.Face(probe.Face).Coordinates(target);
                int side = bary.x < bary.y ? 0 : 1;
                if (bary.z < bary[side]) side = 2;
                if (bary[side] >= 0) { probe.Bary = bary; return false; }
                int next = topology.Status == TaskStatus.RanToCompletion ? topology.Result[probe.Face * 3 + side] : -1;
                if (next >= 0) { probe.Face = next; continue; }
                probe.Bary = ClampBary(bary);
                return true;
            }
            probe.Bary = ClampBary(probe.Surface.Face(probe.Face).Coordinates(target));
            return false;
        }

        static Vector3 ClampBary(Vector3 bary)
        {
            bary = Vector3.Max(bary, Vector3.zero);
            return bary / Mathf.Max(.0001f, bary.x + bary.y + bary.z);
        }

        bool Launch(Vector3 point, Vector3 speed, float volume, bool secondary)
        {
            return LaunchParcel(point, speed, volume, secondary, false);
        }

        bool LaunchParcel(Vector3 point, Vector3 speed, float volume, bool secondary, bool stream)
        {
            if (flightCount == flights.Length || volume <= 0) return false;
            for (int i = 0; i < flights.Length; i++)
            {
                int index = flightCursor++ % flights.Length;
                if (flights[index].Volume > 0) continue;
                flights[index] = new Flight { Position = point, Trace = point, Velocity = speed, Volume = volume, Secondary = secondary, Stream = stream };
                flightCount++;
                return true;
            }
            return false;
        }

        float Spray(Vector3 point, Vector3 normal, Vector3 impactSpeed, Vector3 surfaceSpeed, float volume, float fraction)
        {
            float each = volume * fraction / 3;
            float normalSpeed = Mathf.Max(0, Vector3.Dot(-impactSpeed, normal));
            if (each < SphereVolume(.0012f) || normalSpeed < .35f) return 0;
            Vector3 tangent = Vector3.ProjectOnPlane(impactSpeed, normal);
            Vector3 across = Vector3.Cross(normal, tangent.normalized);
            if (across.sqrMagnitude < .1f)
                across = Vector3.Cross(normal, Mathf.Abs(normal.y) < .9f ? Vector3.up : Vector3.right).normalized;
            float emitted = 0;
            for (int i = -1; i <= 1; i++)
            {
                Vector3 velocity = surfaceSpeed + tangent * .28f
                    + (normal * (.31f + .13f * (1 - Mathf.Abs(i))) + across * (i * .31f)) * normalSpeed;
                if (Launch(point + normal * .002f, velocity, each, true)) emitted += each;
            }
            return emitted;
        }

        static float Weber(float volume, float normalSpeed) => Density * normalSpeed * normalSpeed * Diameter(volume) / Tension;

        void SimulateFlight(float dt, float sea, bool interior, CarriedWaterGround ground)
        {
            if (flightCount == 0) return;
            for (int i = 0; i < flights.Length; i++)
            {
                ref Flight drop = ref flights[i];
                if (drop.Volume <= 0) continue;
                drop.Age += dt;
                drop.Velocity += Vector3.down * (Gravity * dt);
                // Quadratic drag of a small water sphere in air.
                float drag = .00042f / Mathf.Max(.0012f, Diameter(drop.Volume));
                drop.Velocity /= 1 + drag * drop.Velocity.magnitude * dt;
                drop.Position += drop.Velocity * dt;
            }
            for (int scan = 0, rays = 0; scan < flights.Length && rays < SweepsPerTick; scan++)
            {
                int i = sweepCursor++ % flights.Length;
                var drop = flights[i];
                if (drop.Volume <= 0) continue;
                rays++;
                bool ocean = !interior && !float.IsNaN(sea) && drop.Position.y <= sea;
                Vector3 end = ocean ? Vector3.Lerp(drop.Trace, drop.Position, Mathf.InverseLerp(drop.Trace.y, drop.Position.y, sea)) : drop.Position;
                RaycastHit hit;
                if (Impact(drop.Trace, end, out hit))
                {
                    flights[i] = default(Flight);
                    flightCount--;
                    Vector3 surfaceSpeed = hit.rigidbody != null ? hit.rigidbody.GetPointVelocity(hit.point) : Vector3.zero;
                    Vector3 relative = drop.Velocity - surfaceSpeed;
                    float fraction = Mathf.Lerp(0, .33f, Mathf.InverseLerp(28, 145, Weber(drop.Volume, Mathf.Max(0, Vector3.Dot(-relative, hit.normal)))));
                    float spray = !drop.Secondary && fraction > 0 ? Spray(hit.point, hit.normal, relative, surfaceSpeed, drop.Volume, fraction) : 0;
                    ground.Deposit(hit, drop.Volume - spray, relative);
                }
                else if (ocean || drop.Age > 3)
                {
                    flights[i] = default(Flight);
                    flightCount--;
                    if (ocean && !drop.Secondary && Weber(drop.Volume, -drop.Velocity.y) > 28)
                        Spray(end, Vector3.up, drop.Velocity, Vector3.zero, drop.Volume, .2f);
                }
                else flights[i].Trace = end;
            }
        }

        bool Impact(Vector3 from, Vector3 end, out RaycastHit best)
        {
            best = default(RaycastHit);
            Vector3 delta = end - from;
            float length = delta.magnitude;
            if (length < .00001f) return false;
            int count = Physics.RaycastNonAlloc(from, delta / length, hits, length, ~0, QueryTriggerInteraction.Ignore);
            float closest = float.PositiveInfinity;
            var player = Player.main;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.collider == null || hit.distance >= closest || hit.collider.transform.IsChildOf(owner)
                    || (player != null && hit.collider.transform.IsChildOf(player.transform))) continue;
                best = hit;
                closest = hit.distance;
            }
            return best.collider != null;
        }

        bool Render(float sea, bool interior, Camera camera)
        {
            int count = 0;
            attached.Begin();
            moisture.Clear();
            foreach (var probe in probes)
            {
                var skin = probe.Surface.Skin;
                if (skin == null || !skin.enabled || !skin.gameObject.activeInHierarchy || skin.shadowCastingMode == ShadowCastingMode.ShadowsOnly || probe.Immersed || probe.Damp <= .005f) continue;
                var face = probe.Surface.Face(probe.Face);
                var rest = probe.Surface.Face(probe.Seed, true);
                moisture.Add(new SurfaceFlowStamp
                {
                    Source = skin, RestA = rest.Point(Centre), RestNormal = rest.Normal,
                    Width = Mathf.Clamp(Mathf.Sqrt(probe.Area) * 1.2f, .035f, .38f), Amount = probe.Damp
                });
                if (probe.Water < SphereVolume(MinimumDrop)) continue;
                Vector3 point = face.Point(probe.Bary), normal = face.Normal;
                if (!VisiblePoint(point, sea, interior, camera)) continue;
                float size = Mathf.Clamp(Diameter(Mathf.Max(probe.Mobile, probe.Water * .004f)), MinimumDrop, MaximumDrop);
                Vector3 direction = probe.Flow.sqrMagnitude > .0001f ? probe.Flow.normalized : Vector3.Cross(normal, Mathf.Abs(normal.y) < .9f ? Vector3.up : Vector3.right).normalized;
                if (normal.sqrMagnitude < .1f || direction.sqrMagnitude < .1f) continue;
                float stretch = 1 + probe.Flow.magnitude * 2;
                Vector3 end = point + normal * size * .20f;
                for (int i = 0; i < probe.TrailCount && probe.Mobile >= SphereVolume(MinimumDrop); i++)
                {
                    var segment = probe.Surface.Face(probe.TrailFaces[i]);
                    Vector3 start = segment.Point(probe.TrailPoints[i]) + segment.Normal * size * .20f;
                    Vector3 axis = end - start;
                    float length = axis.magnitude;
                    if (length > .08f) break;
                    if (length > .0005f)
                    {
                        float width = size * Mathf.Lerp(.68f, .23f, (float)i / TrailLength);
                        attached.Add((start + end) * .5f, Quaternion.FromToRotation(Vector3.up, axis / length),
                            new Vector3(width * .5f, length * .52f + width * .24f, width * .5f), .98f);
                    }
                    end = start;
                }
                attached.Add(point + normal * size * .26f, Quaternion.LookRotation(direction, normal),
                    new Vector3(size * .5f / Mathf.Sqrt(stretch), size * .32f, size * .5f * stretch), 1);
            }
            bool attachedVisible = attached.End();
            foreach (var drop in flights)
            {
                if (drop.Volume <= 0 || !VisiblePoint(drop.Position, sea, interior, camera)) continue;
                float size = Diameter(drop.Volume);
                float stretch = drop.Stream ? Mathf.Clamp(drop.Velocity.magnitude * StepTime / size, 1, 9) : 1 + Mathf.Min(.5f, drop.Velocity.magnitude * .08f);
                var rotation = drop.Velocity.sqrMagnitude > .001f ? Quaternion.FromToRotation(Vector3.up, drop.Velocity.normalized) : Quaternion.identity;
                particles[count++] = Particle(drop.Position, new Vector3(size / Mathf.Sqrt(stretch), size * stretch, size / Mathf.Sqrt(stretch)), rotation);
            }
            material.SetFloat("_DryInterior", interior || float.IsNaN(sea) ? 1 : 0);
            material.SetFloat("_WaterY", float.IsNaN(sea) ? -100000 : sea);
            if (count > 0 || renderer.enabled) system.SetParticles(particles, count);
            renderer.enabled = count > 0;
            if (renderer.enabled)
            {
                lighting.Apply(renderer, lightBlock);
                renderer.SetPropertyBlock(lightBlock);
            }
            film.Visible = moisture.Count > 0;
            film.ViewCamera = camera;
            film.Step(film.Visible ? 1 : 0, sea, interior || float.IsNaN(sea), clock);
            return attachedVisible || renderer.enabled || film.VisibleSurfaces > 0;
        }

        static bool VisiblePoint(Vector3 point, float sea, bool interior, Camera camera)
        {
            if (!interior && !float.IsNaN(sea) && point.y < sea) return false;
            if (camera == null) return true;
            Vector3 offset = point - camera.transform.position;
            return offset.sqrMagnitude > .016f && offset.sqrMagnitude < 144 && Vector3.Dot(offset, camera.transform.forward) > -.03f;
        }

        static ParticleSystem.Particle Particle(Vector3 position, Vector3 size, Quaternion rotation)
        {
            return new ParticleSystem.Particle { position = position, startSize3D = size, rotation3D = rotation.eulerAngles,
                startColor = Color.white, startLifetime = 1, remainingLifetime = 1 };
        }

        static Mesh MakeSphere()
        {
            const int rings = 6, sides = 10;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            for (int y = 0; y <= rings; y++)
            for (int x = 0; x <= sides; x++)
            {
                float latitude = MmsMath.PI * y / rings, longitude = 2 * MmsMath.PI * x / sides;
                Vector3 normal = new Vector3(Mathf.Sin(latitude) * Mathf.Cos(longitude), Mathf.Cos(latitude), Mathf.Sin(latitude) * Mathf.Sin(longitude));
                normals.Add(normal);
                vertices.Add(normal * .5f);
                uv.Add(new Vector2(x / (float)sides, y / (float)rings));
                if (x == sides || y == rings) continue;
                int i = vertices.Count - 1, j = i + sides + 1;
                triangles.Add(i); triangles.Add(i + 1); triangles.Add(j);
                triangles.Add(i + 1); triangles.Add(j + 1); triangles.Add(j);
            }
            var mesh = new Mesh { name = "MMS_WaterParcel" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            return mesh;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            renderer.enabled = false;
            attached.Dispose();
            film.Dispose();
            lighting.Dispose();
            WaterSceneCopy.Release();
            WaterEffectsLifetime.Release(root);
            WaterEffectsLifetime.Release(sphere);
            WaterEffectsLifetime.Release(material);
        }
    }
}
