using UnityEngine;
using UnityEngine.Rendering;

namespace EtherealStar.Vfx
{
    /// <summary>World-space flakes shed from a curved brush. One batch per actor and fleck material.</summary>
    internal sealed class SwordSlashFlecks
    {
        // Release times are absolute within the stroke, so a slow frame can cross
        // several releases without bunching all their positions and ages together.
        internal struct Emission
        {
            public SwordSlashFlecks Batch;
            public int TipCount, BreakCount;
            public float Linger;
            private int next;

            public void Release(float elapsed, float timeScale, float sweep, float lifetime,
                Vector3 origin, Quaternion rotation, Vector3 scale, float radius, bool clockwise, Color tint)
            {
                int count = TipCount + BreakCount;
                while (next < count)
                {
                    bool edge = next < TipCount;
                    float u = edge ? (next + 0.5f) / TipCount : (next - TipCount + 0.5f) / BreakCount;
                    float arc = edge ? Mathf.Lerp(0.10f, 0.93f, u) : 0f;
                    float birth = edge ? sweep * SwordSlashVariant.TipArrival(arc)
                        : sweep + u * Mathf.Min(0.04f, (lifetime - sweep) * 0.5f);
                    if (birth > elapsed) break;

                    // Interleave long and short lives across the fan. The last few
                    // specks remain suspended after the brush renderer switches off.
                    float end = edge ? Mathf.Lerp(sweep, lifetime, Batch.Random01())
                        : lifetime + Linger * ((next % 5 + Batch.Random01()) / 5f);
                    float age = (elapsed - birth) / timeScale;
                    if (age < end - birth)
                        Batch.Launch(edge, arc, age, end - birth, origin, rotation, scale, radius, clockwise, tint);
                    next++;
                }
            }
        }

        private struct Flake
        {
            public Vector3 Start, Velocity;
            public float Age, Lifetime, HalfWidth, HalfLength, Phase;
            public Color Tint;
        }

        // Keep the vertex layout and index buffer fixed as individual flakes
        // expire. Only the live vertex prefix and draw range change per frame.
        private struct Vertex
        {
            public Vector3 Center;
            public Color Color;
            public Vector4 Shape;
            public Vector3 Flight;
        }

        private const int Capacity = 192;
        private readonly Flake[] flakes = new Flake[Capacity];
        private readonly Vertex[] vertices = new Vertex[Capacity * 4];
        private readonly MeshRenderer renderer;
        private uint state;
        public Material Material { get; }
        public Mesh Mesh { get; }
        public int Count { get; private set; }

        public SwordSlashFlecks(Material material, GameObject root, int layer, uint seed)
        {
            Material = material;
            state = seed;
            if (root == null) return; // Edit Mode simulation.
            var go = new GameObject("Brush Flecks") { layer = layer, hideFlags = HideFlags.DontSave };
            go.transform.SetParent(root.transform, false);
            Mesh = new Mesh { name = "Slash Flecks", hideFlags = HideFlags.HideAndDontSave };
            Mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = Mesh;
            renderer = go.AddComponent<MeshRenderer>();
            renderer.enabled = false;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            Mesh.SetVertexBufferParams(vertices.Length,
                new VertexAttributeDescriptor(VertexAttribute.Position, dimension: 3),
                new VertexAttributeDescriptor(VertexAttribute.Color, dimension: 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, dimension: 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord1, dimension: 3));
            var indices = new int[Capacity * 6];
            for (int i = 0; i < Capacity; i++)
            {
                int v = i * 4, t = i * 6;
                indices[t] = v; indices[t + 1] = v + 2; indices[t + 2] = v + 1;
                indices[t + 3] = v + 1; indices[t + 4] = v + 2; indices[t + 5] = v + 3;
            }
            Mesh.SetTriangles(indices, 0, false);
        }

        private float Random01()
        {
            state = unchecked(state * 1664525u + 1013904223u);
            return (state >> 8) * (1f / 16777216f);
        }

        private void Launch(bool edge, float arc, float age, float life, Vector3 origin,
            Quaternion rotation, Vector3 scale, float radius, bool clockwise, Color tint)
        {
            // Most of the spray tears off the outer rim in the last half of the
            // cut. Some burns off the inside of the stroke, close to the blade.
            if (!edge) arc = Mathf.Lerp(0.20f, 0.97f, Mathf.Sqrt(Random01()));
            bool inner = !edge && Random01() < 0.26f;
            float r = inner ? Mathf.Lerp(0.64f, 0.87f, Random01()) : Mathf.Lerp(0.91f, 1.01f, Random01());
            SwordSlashMeshKit.SampleRingPointAndTangent(clockwise, arc, 1f, out var radial, out var tangent);
            Vector3 local = radial * r;
            local.y = SwordSlashMeshKit.StrokeHeight(r);
            Vector3 launch = radial * (inner ? -0.42f : 1f) + tangent * Mathf.Lerp(-0.32f, 0.72f, Random01())
                + Vector3.up * Mathf.Lerp(-0.55f, 0.94f, Random01());
            float speed = Mathf.Lerp(0.72f, 2.55f, Random01()) * radius;
            float width = Mathf.Lerp(0.0034f, 0.0074f, Random01()) * radius;
            int slot = Count;
            if (slot < Capacity) Count++;
            else
            {
                slot = 0;
                for (int i = 1; i < Count; i++)
                    if (flakes[i].Lifetime - flakes[i].Age < flakes[slot].Lifetime - flakes[slot].Age) slot = i;
            }
            flakes[slot] = new Flake
            {
                Start = origin + rotation * Vector3.Scale(local, scale) * radius,
                Velocity = rotation * launch.normalized * speed,
                Age = age, Lifetime = life, Tint = tint,
                HalfWidth = width, HalfLength = width * Mathf.Lerp(1.7f, 5.6f, Random01()),
                Phase = Random01() * (2f * Mathf.PI)
            };
        }

        public void Step(float dt)
        {
            for (int i = Count - 1; i >= 0; i--)
            {
                flakes[i].Age += dt;
                if (flakes[i].Age >= flakes[i].Lifetime) flakes[i] = flakes[--Count];
            }
        }

        public void Clear()
        {
            Count = 0;
            if (renderer != null) renderer.enabled = false;
        }

        public void Render()
        {
            if (renderer == null) return;
            renderer.enabled = Count > 0;
            if (Count == 0) return;

            Bounds bounds = new Bounds(flakes[0].Start, Vector3.zero);
            for (int i = 0; i < Count; i++)
            {
                ref readonly var flake = ref flakes[i];
                float t = flake.Age;
                float age = t / flake.Lifetime;
                // Analytic drag shortens the streak to a pinprick as it coasts.
                float drift = Mathf.Exp(-8f * t);
                Vector3 position = flake.Start + flake.Velocity * ((1f - drift) / 8f)
                    + Vector3.up * (t * (0.42f - 0.94f * t));
                bounds.Encapsulate(position);
                Vector3 flight = (flake.Velocity * drift + Vector3.up * (0.42f - 1.88f * t)).normalized;
                float glint = 0.81f + 0.19f * Mathf.Sin(49f * t + flake.Phase);
                float width = flake.HalfWidth * (1f - 0.33f * age);
                float length = Mathf.Lerp(width, flake.HalfLength, Mathf.Sqrt(drift));
                Color color = flake.Tint;
                color.a *= glint * (1f - Mathf.SmoothStep(0f, 1f, (age - 0.52f) / 0.48f));
                for (int j = 0; j < 4; j++)
                {
                    ref var v = ref vertices[i * 4 + j];
                    v.Center = position;
                    v.Flight = flight;
                    v.Shape = new Vector4((j & 1) == 0 ? -1f : 1f, j < 2 ? -1f : 1f, length, width);
                    v.Color = color;
                }
            }
            // The shader expands the vertices towards the camera from their centers.
            bounds.Expand(1.5f);
            Mesh.SetVertexBufferData(vertices, 0, 0, Count * 4);
            Mesh.SetSubMesh(0, new SubMeshDescriptor(0, Count * 6)
                { bounds = bounds, vertexCount = Count * 4 }, MeshUpdateFlags.DontRecalculateBounds);
            Mesh.bounds = bounds;
        }
    }
}
