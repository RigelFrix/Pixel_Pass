using Stylized.Lighting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stylized.Vfx
{
    /// <summary>
    /// Bruno-Simon-style ambient curling world wind ribbons migrated 1:1 from RigelFrix.github.io
    /// (world-wind.js). Thin screen-space constant-width white streaks that draw themselves along
    /// the wind, curl into vertical loops (55%), glide smoothly over terrain contours, drift
    /// downwind, and wipe cleanly from tail to head.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Stylized/Ambient Wind Ribbons")]
    public sealed class StylizedWindRibbons : MonoBehaviour
    {
        private const int Points = 80;
        private const int VertexCount = (Points + 1) * 2;

        private static readonly int HeadId = Shader.PropertyToID("_Head");
        private static readonly int TailId = Shader.PropertyToID("_Tail");
        private static readonly int WidthId = Shader.PropertyToID("_Width");
        private static readonly int DriftId = Shader.PropertyToID("_Drift");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        private static readonly int TintColorId = Shader.PropertyToID("_TintColor");

        private sealed class RibbonSlot
        {
            public Mesh Mesh;
            public Vector3[] Vertices;
            public Vector3[] NextVertices;
            public MaterialPropertyBlock Mpb;
            public float Age;
            public float Life = 2.8f;
            public bool Live;
        }

        [Header("Ribbon Pool & Appearance")]
        [SerializeField] private bool enableRibbons = true;
        [Range(1, 12)] [SerializeField] private int ribbonCount = 6;
        [SerializeField] private Material ribbonMaterial;
        [SerializeField] private Color ribbonTint = new(0.93f, 0.96f, 1.0f, 1.0f);
        [Range(0.5f, 4f)] [SerializeField] private float widthPixels = 1.7f;
        [Range(0.1f, 1f)] [SerializeField] private float maxOpacity = 0.85f;

        [Header("Wind Field & Grounding")]
        // RigelFrix Three.js WIND (0.8211, 0, -0.5708) mapped to Unity LH (z, y, x) = (-0.5708, 0, 0.8211)
        [SerializeField] private Vector3 windDirection = new(-0.5708f, 0f, 0.8211f);
        [Range(0f, 3f)] [SerializeField] private float windRate = 1.0f;
        [Range(0f, 1f)] [SerializeField] private float loopProbability = 0.55f;
        [SerializeField] private float driftSpeed = 0.9f;
        [SerializeField] private LayerMask groundLayers = ~0;
        [SerializeField] private Transform focusTarget = null;

        private RibbonSlot[] ribbons;
        private Vector3[] curvePoints;
        private float[] curveLift;
        private readonly RaycastHit[] groundHits = new RaycastHit[8];

        private Material runtimeMaterial;
        private Camera cachedMainCamera;
        private float spawnWait = 0.6f;

        public bool EnableRibbons
        {
            get => enableRibbons;
            set => enableRibbons = value;
        }

        private void Awake()
        {
            EnsureMaterial();
            curvePoints = new Vector3[Points + 1];
            curveLift = new float[Points + 1];

            int count = Mathf.Clamp(ribbonCount, 1, 12);
            ribbons = new RibbonSlot[count];
            for (int i = 0; i < count; i++)
            {
                ribbons[i] = CreateRibbonSlot(i);
            }
        }

        private void OnDestroy()
        {
            if (ribbons != null)
            {
                for (int i = 0; i < ribbons.Length; i++)
                {
                    if (ribbons[i]?.Mesh != null) Destroy(ribbons[i].Mesh);
                }
            }
            if (runtimeMaterial != null) Destroy(runtimeMaterial);
        }

        private void EnsureMaterial()
        {
            if (ribbonMaterial != null) return;
            Shader sh = Shader.Find("Stylized/Wind Ribbon");
            if (sh != null)
            {
                runtimeMaterial = new Material(sh) { name = "Runtime_StylizedWindRibbon" };
                ribbonMaterial = runtimeMaterial;
            }
        }

        private static RibbonSlot CreateRibbonSlot(int index)
        {
            Vector3[] verts = new Vector3[VertexCount];
            Vector3[] nexts = new Vector3[VertexCount];
            Vector2[] uvs = new Vector2[VertexCount];
            int[] tris = new int[Points * 6];

            for (int i = 0; i <= Points; i++)
            {
                float s = i / (float)Points;
                uvs[i * 2] = new Vector2(s, -1f);
                uvs[i * 2 + 1] = new Vector2(s, 1f);

                if (i < Points)
                {
                    int t = i * 6;
                    int v = i * 2;
                    tris[t] = v;
                    tris[t + 1] = v + 1;
                    tris[t + 2] = v + 2;
                    tris[t + 3] = v + 1;
                    tris[t + 4] = v + 3;
                    tris[t + 5] = v + 2;
                }
            }

            Mesh mesh = new() { name = $"StylizedWindRibbon_{index}" };
            mesh.MarkDynamic();
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.SetUVs(1, nexts);
            mesh.triangles = tris;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 5000f);

            return new RibbonSlot
            {
                Mesh = mesh,
                Vertices = verts,
                NextVertices = nexts,
                Mpb = new MaterialPropertyBlock(),
            };
        }

        private void LateUpdate()
        {
            if (ribbons == null || ribbonMaterial == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 1e-6f) return;

            StylizedSceneLighting lighting = StylizedSceneLighting.Active;
            float light = 1f;
            float effectiveRate = windRate;
            bool allowSpawn = enableRibbons;
            Vector3 wind;
            if (lighting != null)
            {
                StylizedLightingSample sample = lighting.CurrentSample;
                wind = lighting.WindDirection;
                light = Mathf.Clamp01(sample.Day * (1f - sample.Storm * 0.30f));
                effectiveRate = windRate * sample.Wind * (1f + sample.Gust);
                if (sample.Rain >= 0.05f || sample.Wind <= 0.55f)
                {
                    allowSpawn = false;
                }
            }
            else
            {
                wind = new Vector3(windDirection.x, 0f, windDirection.z);
                if (wind.sqrMagnitude < 1e-4f) wind = new Vector3(-0.5708f, 0f, 0.8211f);
                wind.Normalize();
            }

            if (!allowSpawn)
            {
                bool anyLive = false;
                for (int i = 0; i < ribbons.Length; i++)
                {
                    if (ribbons[i].Live) { anyLive = true; break; }
                }
                if (!anyLive) return;
            }

            if (cachedMainCamera == null || !cachedMainCamera.isActiveAndEnabled)
            {
                cachedMainCamera = Camera.main;
            }
            Camera cam = cachedMainCamera;
            if (cam == null) return;

            Vector3 across = new Vector3(wind.z, 0f, -wind.x);

            float level = focusTarget != null ? focusTarget.position.y : 0f;
            if (focusTarget == null && GameCameraController.Active != null && GameCameraController.Active.FollowTarget != null)
            {
                level = GameCameraController.Active.FollowTarget.position.y;
            }

            float spawnRate = Mathf.Max(0.12f, effectiveRate);
            spawnWait = Mathf.Min(spawnWait - dt * spawnRate, 1.5f);
            if (allowSpawn && spawnWait <= 0f && effectiveRate > 0.25f)
            {
                RibbonSlot free = FindFreeSlot();
                if (free != null)
                {
                    SpawnRibbon(free, cam, level, wind, across);
                }
                spawnWait = (0.55f + Random.value * 0.85f) / Mathf.Max(0.35f, spawnRate * 0.85f);
            }

            float opacity = maxOpacity * (0.25f + light * 0.75f);
            float dpiScale = Screen.dpi > 96f ? Mathf.Clamp(Screen.dpi / 96f, 1f, 2f) : 1f;
            float effectiveWidth = widthPixels * dpiScale;

            for (int i = 0; i < ribbons.Length; i++)
            {
                RibbonSlot slot = ribbons[i];
                if (!slot.Live) continue;

                slot.Age += dt;
                float t = slot.Age / Mathf.Max(0.1f, slot.Life);
                if (t >= 1f)
                {
                    slot.Live = false;
                    continue;
                }

                float head = EaseOutCubic(Mathf.Min(1f, t / 0.62f));
                float tail = EaseInCubic(Mathf.Clamp01((t - 0.38f) / 0.62f));
                Vector3 drift = wind * (slot.Age * driftSpeed);

                slot.Mpb.SetColor(TintColorId, ribbonTint);
                slot.Mpb.SetFloat(HeadId, head);
                slot.Mpb.SetFloat(TailId, tail);
                slot.Mpb.SetFloat(WidthId, effectiveWidth);
                slot.Mpb.SetVector(DriftId, new Vector4(drift.x, drift.y, drift.z, 0f));
                slot.Mpb.SetFloat(OpacityId, opacity);

                Graphics.DrawMesh(
                    slot.Mesh,
                    Matrix4x4.identity,
                    ribbonMaterial,
                    gameObject.layer,
                    null,
                    0,
                    slot.Mpb,
                    ShadowCastingMode.Off,
                    receiveShadows: false,
                    probeAnchor: null,
                    lightProbeUsage: LightProbeUsage.Off);
            }
        }

        private void SpawnRibbon(RibbonSlot slot, Camera cam, float level, Vector3 wind, Vector3 across)
        {
            float len = 6f + Random.value * 5f;
            bool doLoop = Random.value < loopProbability;
            float r = 0.32f + Random.value * 0.22f;
            float loopAt = len * (0.30f + Random.value * 0.35f);
            float loopCircum = Mathf.PI * 2f * r;
            float total = len + (doLoop ? loopCircum : 0f);
            float amp = 0.20f + Random.value * 0.35f;
            float freq = 0.55f + Random.value * 0.50f;
            float phase = Random.value * Mathf.PI * 2f;
            float height = 1.5f + Random.value * 1.3f;

            // Random viewport point projected onto ground plane at `level` (matching world-wind.js)
            float vx = 0.5f + (Random.value - 0.5f) * 0.75f;
            float vy = 0.55f + (Random.value - 0.5f) * 0.60f;
            Ray viewRay = cam.ViewportPointToRay(new Vector3(vx, vy, 0f));
            Vector3 centerOnPlane;
            if (Mathf.Abs(viewRay.direction.y) > 1e-4f)
            {
                float dist = (level - viewRay.origin.y) / viewRay.direction.y;
                centerOnPlane = viewRay.origin + viewRay.direction * dist;
            }
            else
            {
                centerOnPlane = cam.transform.position + cam.transform.forward * 18f;
            }

            Vector3 origin = new Vector3(centerOnPlane.x, 0f, centerOnPlane.z) - wind * (len * 0.5f);

            // Sample ground every 4th point (21 raycasts instead of 81) and linearly interpolate Y between samples
            float prevGroundY = level;
            float nextGroundY = level;
            for (int i = 0; i <= Points; i++)
            {
                float q = (i / (float)Points) * total;
                float d = q;
                float up = 0f;

                if (doLoop && q > loopAt)
                {
                    if (q > loopAt + loopCircum)
                    {
                        d = q - loopCircum;
                    }
                    else
                    {
                        float a = (q - loopAt) / r;
                        d = loopAt + r * Mathf.Sin(a);
                        up = r * (1f - Mathf.Cos(a));
                    }
                }

                Vector3 p = origin + wind * d + across * (amp * Mathf.Sin(d * freq + phase) + up * 0.3f);
                // Sample ground every 8th point (11 raycasts instead of 21) and interpolate Y smoothly
                int sub = i & 7;
                if (sub == 0)
                {
                    prevGroundY = i == 0 ? Mathf.Max(0f, SampleGroundHeight(p.x, p.z, level)) : nextGroundY;
                    int aheadIdx = Mathf.Min(Points, i + 8);
                    float aheadQ = (aheadIdx / (float)Points) * total;
                    Vector3 aheadP = origin + wind * aheadQ;
                    nextGroundY = (aheadIdx == i) ? prevGroundY : Mathf.Max(0f, SampleGroundHeight(aheadP.x, aheadP.z, level));
                    p.y = prevGroundY + height;
                }
                else
                {
                    p.y = Mathf.Lerp(prevGroundY, nextGroundY, sub * 0.125f) + height;
                }
                curvePoints[i] = p;
                curveLift[i] = up + Mathf.Sin(d * 0.9f + phase) * 0.12f;
            }

            // Smooth terrain glide: never steeper than 0.4 per unit, never dips below ground
            float stepLen = total / Points;
            for (int i = 1; i <= Points; i++)
            {
                curvePoints[i].y = Mathf.Max(curvePoints[i].y, curvePoints[i - 1].y - stepLen * 0.4f);
            }
            for (int i = Points - 1; i >= 0; i--)
            {
                curvePoints[i].y = Mathf.Max(curvePoints[i].y, curvePoints[i + 1].y - stepLen * 0.4f);
            }
            for (int i = 0; i <= Points; i++)
            {
                curvePoints[i].y += curveLift[i];
            }

            // Upload vertices + next-segment tangent targets
            Vector3[] verts = slot.Vertices;
            Vector3[] nexts = slot.NextVertices;
            for (int i = 0; i <= Points; i++)
            {
                Vector3 p = curvePoints[i];
                Vector3 n = i < Points ? curvePoints[i + 1] : (p * 2f - curvePoints[i - 1]);
                verts[i * 2] = p;
                verts[i * 2 + 1] = p;
                nexts[i * 2] = n;
                nexts[i * 2 + 1] = n;
            }

            slot.Mesh.vertices = verts;
            slot.Mesh.SetUVs(1, nexts);
            slot.Age = 0f;
            slot.Life = 2.4f + Random.value * 1.3f;
            slot.Live = true;
        }

        private float SampleGroundHeight(float x, float z, float refY)
        {
            Vector3 origin = new Vector3(x, Mathf.Max(refY + 12f, 16f), z);
            int hits = Physics.RaycastNonAlloc(origin, Vector3.down, groundHits, 32f, groundLayers, QueryTriggerInteraction.Ignore);
            float bestY = float.NegativeInfinity;
            for (int i = 0; i < hits; i++)
            {
                RaycastHit h = groundHits[i];
                if (h.collider == null || h.normal.y < 0.55f) continue;
                if (h.point.y > bestY) bestY = h.point.y;
            }
            return bestY > float.NegativeInfinity ? bestY : refY;
        }

        private RibbonSlot FindFreeSlot()
        {
            for (int i = 0; i < ribbons.Length; i++)
            {
                if (!ribbons[i].Live) return ribbons[i];
            }
            return null;
        }

        public static float EaseOutCubic(float t)
        {
            float inv = 1f - Mathf.Clamp01(t);
            return 1f - inv * inv * inv;
        }

        public static float EaseInCubic(float t)
        {
            float c = Mathf.Clamp01(t);
            return c * c * c;
        }
    }
}
