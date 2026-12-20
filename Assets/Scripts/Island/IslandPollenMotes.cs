using EtherealStar.Lighting;
using UnityEngine;

namespace EtherealStar.World.Island
{
    /// <summary>
    /// Exact 1:1 port of RigelFrix.github.io's 140 drifting golden pollen motes (world-stops.js:706-734).
    /// Drawn in a single GPU-instanced DrawMeshInstanced batch with zero per-frame heap allocations.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Island/Island Pollen Motes")]
    public sealed class IslandPollenMotes : MonoBehaviour
    {
        private static readonly int InstanceColorId = Shader.PropertyToID("_InstanceColor");

        [SerializeField] private Material moteMaterial;
        [SerializeField] [Range(20, 300)] private int moteCount = 140;
        [SerializeField] private float spreadHalfExtent = 20f;
        [SerializeField] private float minHeight = 1.0f;
        [SerializeField] private float maxHeight = 12.0f;
        [SerializeField] private float moteSize = 0.24f;
        [SerializeField] private Color moteColor = new(1.0f, 0.965f, 0.847f, 0.72f); // #fff6d8

        private Mesh quadMesh;
        private Vector3[] positions;
        private float[] riseSpeeds;
        private float[] phases;
        private float[] sizes;
        private Matrix4x4[] matrices;
        private Vector4[] colors;
        private MaterialPropertyBlock mpb;

        public void Configure(Material material, int count = 140)
        {
            moteMaterial = material;
            moteCount = Mathf.Clamp(count, 20, 300);
            InitializeField();
        }

        private void Awake()
        {
            InitializeField();
        }

        private void OnDestroy()
        {
            if (quadMesh != null)
            {
                if (Application.isPlaying) Destroy(quadMesh);
                else DestroyImmediate(quadMesh);
                quadMesh = null;
            }
        }

        private void InitializeField()
        {
            int n = Mathf.Clamp(moteCount, 20, 300);
            positions = new Vector3[n];
            riseSpeeds = new float[n];
            phases = new float[n];
            sizes = new float[n];
            matrices = new Matrix4x4[n];
            colors = new Vector4[n];
            mpb ??= new MaterialPropertyBlock();

            if (quadMesh == null)
            {
                quadMesh = BuildUnitQuad();
            }

            System.Random rng = new(4217);
            for (int i = 0; i < n; i++)
            {
                float x = ((float)rng.NextDouble() * 2f - 1f) * spreadHalfExtent;
                float y = minHeight + (float)rng.NextDouble() * (maxHeight - minHeight);
                float z = ((float)rng.NextDouble() * 2f - 1f) * spreadHalfExtent;
                positions[i] = new Vector3(x, y, z);
                riseSpeeds[i] = 0.12f + (float)rng.NextDouble() * 0.35f;
                phases[i] = (float)rng.NextDouble() * Mathf.PI * 2f;
                sizes[i] = moteSize * (0.72f + (float)rng.NextDouble() * 0.56f);
            }
        }

        private void Update()
        {
            if (!Application.isPlaying || moteMaterial == null || quadMesh == null || positions == null)
            {
                return;
            }

            StylizedSceneLighting lighting = StylizedSceneLighting.Active;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            float t = Time.time;
            float windMul = 1.0f;
            float visScale = 1.0f;
            Vector3 windDir = new(-0.5708f, 0f, 0.8211f);
            if (lighting != null)
            {
                StylizedLightingSample s = lighting.CurrentSample;
                windMul = Mathf.Max(0.4f, s.Wind * (1f + s.Gust * 0.45f));
                windDir = lighting.WindDirection;
                // Fade pollen motes gently during rain or deep night while keeping sunlit & dusk golden warmth
                visScale = Mathf.Lerp(0.35f, 1.0f, s.Day) * (1f - Mathf.Clamp01(s.Rain) * 0.85f);
            }

            if (visScale <= 0.02f) return;

            int n = positions.Length;
            float spanY = Mathf.Max(1f, maxHeight - minHeight);
            float driftDx = windDir.x * 0.16f * windMul * dt;
            float driftDz = windDir.z * 0.16f * windMul * dt;
            for (int i = 0; i < n; i++)
            {
                Vector3 p = positions[i];
                float phase = phases[i];

                p.y += riseSpeeds[i] * dt;
                p.x += driftDx + Mathf.Sin(t * 0.65f + phase) * 0.10f * dt;
                p.z += driftDz + Mathf.Cos(t * 0.52f + phase * 1.3f) * 0.10f * dt;

                if (p.y > maxHeight) p.y = minHeight + (p.y - maxHeight) % spanY;
                if (p.x > spreadHalfExtent) p.x -= spreadHalfExtent * 2f;
                else if (p.x < -spreadHalfExtent) p.x += spreadHalfExtent * 2f;
                if (p.z > spreadHalfExtent) p.z -= spreadHalfExtent * 2f;
                else if (p.z < -spreadHalfExtent) p.z += spreadHalfExtent * 2f;

                positions[i] = p;

                // Softly fade near bottom/top wrap bounds + gentle sparkle twinkle
                float heightFade = Mathf.Clamp01((p.y - minHeight) / 1.2f) * Mathf.Clamp01((maxHeight - p.y) / 1.5f);
                float twinkle = 0.65f + 0.35f * Mathf.Sin(t * 2.3f + phase * 2.1f);
                float alpha = moteColor.a * heightFade * twinkle * visScale;

                matrices[i] = Matrix4x4.TRS(p, Quaternion.identity, Vector3.one * sizes[i]);
                colors[i] = new Vector4(moteColor.r, moteColor.g, moteColor.b, alpha);
            }

            mpb.SetVectorArray(InstanceColorId, colors);
            Graphics.DrawMeshInstanced(
                quadMesh,
                0,
                moteMaterial,
                matrices,
                n,
                mpb,
                UnityEngine.Rendering.ShadowCastingMode.Off,
                receiveShadows: false,
                layer: gameObject.layer);
        }

        private static Mesh BuildUnitQuad()
        {
            Mesh m = new() { name = "PollenMoteQuad" };
            m.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3( 0.5f, -0.5f, 0f),
                new Vector3( 0.5f,  0.5f, 0f),
                new Vector3(-0.5f,  0.5f, 0f),
            };
            m.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f),
            };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 80f);
            return m;
        }
    }
}
