using EtherealStar.Lighting;
using UnityEngine;
using UnityEngine.Rendering;
using EtherealStar.CameraRig;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Streamlined 100% GPU-procedural rain streak renderer + lightweight ground splashes.
    ///
    /// - Rain streaks execute completely on the GPU via Graphics.DrawMeshInstancedProcedural
    ///   (1 draw call, 0 CPU drop loop, 0 Matrix4x4 uploads, 0 GC allocations)
    /// - Ground splashes are capped at 48 slots and <= 2 physics raycasts/frame
    /// - Reads StylizedSceneLighting.Active directly (single weather &amp; wind authority)
    /// - Zero draw calls and zero CPU work when rain < 0.03.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/VFX/Weather Rain System")]
    public sealed class StylizedRainSystem : MonoBehaviour
    {
        private const int MaxDropsCap = 1200;
        private const int MaxSplashesCap = 48;

        private static readonly int TintColorId = Shader.PropertyToID("_TintColor");
        private static readonly int FallDirId = Shader.PropertyToID("_FallDir");
        private static readonly int DropLenId = Shader.PropertyToID("_DropLen");
        private static readonly int DropWidthId = Shader.PropertyToID("_DropWidth");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        private static readonly int VolumeCenterId = Shader.PropertyToID("_VolumeCenter");
        private static readonly int VolumeSizeId = Shader.PropertyToID("_VolumeSize");
        private static readonly int FallVelId = Shader.PropertyToID("_FallVel");
        private static readonly int SplashParamId = Shader.PropertyToID("_SplashParam");

        [Header("Rain Pool & Appearance")]
        [SerializeField] private bool enableRain = true;
        [Range(128, MaxDropsCap)] [SerializeField] private int maxDrops = 840;
        [Range(8, MaxSplashesCap)] [SerializeField] private int maxSplashes = 48;
        [SerializeField] private Material dropMaterial;
        [SerializeField] private Material splashMaterial;
        [SerializeField] private Color dayDropTint = new(0.87f, 0.92f, 0.98f, 1f);
        [SerializeField] private Color nightDropTint = new(0.56f, 0.66f, 0.80f, 1f);
        [Range(0.2f, 2.2f)] [SerializeField] private float baseDropLength = 0.92f;
        [Range(0.008f, 0.08f)] [SerializeField] private float baseDropWidth = 0.022f;
        [Range(0.1f, 1f)] [SerializeField] private float maxDropOpacity = 0.54f;
        [Range(0.1f, 1f)] [SerializeField] private float maxSplashOpacity = 0.56f;

        [Header("Grounding")]
        [SerializeField] private LayerMask groundLayers = ~0;
        [SerializeField] private Transform focusTarget = null;

        private struct SplashState
        {
            public Vector3 Position;
            public float Age;
            public float Duration;
            public float Radius;
            public float Spin;
            public float Intensity;
            public bool Active;
        }

        private Mesh dropQuadMesh;
        private Mesh splashQuadMesh;
        private Material runtimeDropMat;
        private Material runtimeSplashMat;

        private SplashState[] splashes;
        private Matrix4x4[] splashMatrices;
        private Vector4[] splashParams;
        private MaterialPropertyBlock dropMpb;
        private MaterialPropertyBlock splashMpb;
        private readonly RaycastHit[] rayHits = new RaycastHit[4];

        private Camera cachedMainCamera;
        private float splashCarry;
        private int splashCursor;
        private float rainClock;

        public bool EnableRain
        {
            get => enableRain;
            set => enableRain = value;
        }

        private void Awake()
        {
            EnsureMaterials();
            dropQuadMesh = CreateDropQuadMesh();
            splashQuadMesh = CreateSplashQuadMesh();

            int splashCap = Mathf.Clamp(maxSplashes, 8, MaxSplashesCap);
            splashes = new SplashState[splashCap];
            splashMatrices = new Matrix4x4[splashCap];
            splashParams = new Vector4[splashCap];

            dropMpb = new MaterialPropertyBlock();
            splashMpb = new MaterialPropertyBlock();
        }

        private void OnDestroy()
        {
            if (dropQuadMesh != null) Destroy(dropQuadMesh);
            if (splashQuadMesh != null) Destroy(splashQuadMesh);
            if (runtimeDropMat != null) Destroy(runtimeDropMat);
            if (runtimeSplashMat != null) Destroy(runtimeSplashMat);
        }

        private void EnsureMaterials()
        {
            if (dropMaterial == null)
            {
                Shader sh = Shader.Find("Stylized/Rain Drop");
                if (sh != null)
                {
                    runtimeDropMat = new Material(sh) { name = "Runtime_StylizedRainDrop" };
                    dropMaterial = runtimeDropMat;
                }
            }

            if (splashMaterial == null)
            {
                Shader sh = Shader.Find("Stylized/Rain Splash");
                if (sh != null)
                {
                    runtimeSplashMat = new Material(sh) { name = "Runtime_StylizedRainSplash", enableInstancing = true };
                    splashMaterial = runtimeSplashMat;
                }
            }
            else if (!splashMaterial.enableInstancing)
            {
                splashMaterial.enableInstancing = true;
            }
        }

        private static Mesh CreateDropQuadMesh()
        {
            Mesh mesh = new Mesh { name = "StylizedRainDropQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3( 0.5f, -0.5f, 0f),
                new Vector3(-0.5f,  0.5f, 0f),
                new Vector3( 0.5f,  0.5f, 0f),
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
            };
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 4f);
            return mesh;
        }

        private static Mesh CreateSplashQuadMesh()
        {
            Mesh mesh = new Mesh { name = "StylizedRainSplashQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, 0f, -0.5f),
                new Vector3( 0.5f, 0f, -0.5f),
                new Vector3(-0.5f, 0f,  0.5f),
                new Vector3( 0.5f, 0f,  0.5f),
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
            };
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
            return mesh;
        }

        private void LateUpdate()
        {
            if (!enableRain || !Application.isPlaying) return;
            if (dropMaterial == null || splashMaterial == null || splashes == null) return;

            StylizedSceneLighting lighting = StylizedSceneLighting.Active;
            if (lighting == null) return;

            StylizedLightingSample sample = lighting.CurrentSample;
            float rain = sample.Rain;
            if (rain < 0.03f)
            {
                ClearActiveSplashes();
                return;
            }

            if (cachedMainCamera == null || !cachedMainCamera.isActiveAndEnabled)
            {
                cachedMainCamera = Camera.main;
            }
            Camera cam = cachedMainCamera;
            if (cam == null) return;

            float dt = Mathf.Clamp(Time.deltaTime, 0f, 0.05f);
            rainClock += dt;

            Vector3 center = ResolveFocusCenter(cam);
            float volumeRadius = ResolveVolumeRadius(cam);
            float minY = center.y - 3.5f;
            float boxH = 18.0f;

            Vector3 wDir = lighting.WindDirection;
            float wind = sample.Wind * (1f + sample.Gust * 0.55f);
            float fallSpeed = 14.5f + rain * 6.0f;
            Vector3 fallVelocity = wDir * (0.45f + wind * 2.15f) + Vector3.down * fallSpeed;
            Vector3 fallDirNorm = fallVelocity.normalized;

            int dropCap = Mathf.Clamp(maxDrops, 128, MaxDropsCap);
            int activeDrops = Mathf.Clamp(Mathf.RoundToInt(dropCap * Mathf.Pow(rain, 0.85f)), 48, dropCap);

            Color tint = Color.Lerp(nightDropTint, dayDropTint, Mathf.Clamp01(sample.Day * 0.85f + 0.15f));
            float flash = sample.Lightning;
            if (flash > 0.01f)
            {
                tint = Color.Lerp(tint, Color.white, Mathf.Clamp01(flash * 0.65f));
            }

            float orthoScale = cam.orthographic ? Mathf.Clamp(cam.orthographicSize / 6.5f, 0.55f, 2.2f) : 1.0f;
            float dropWidth = baseDropWidth * orthoScale;
            float dropLen = baseDropLength * (0.85f + rain * 0.35f + wind * 0.08f);
            float dropOpacity = maxDropOpacity * Mathf.Lerp(0.35f, 1.0f, rain) * (1f + flash * 0.35f);

            dropMpb.SetColor(TintColorId, tint);
            dropMpb.SetVector(FallDirId, new Vector4(fallDirNorm.x, fallDirNorm.y, fallDirNorm.z, 0f));
            dropMpb.SetFloat(DropLenId, dropLen);
            dropMpb.SetFloat(DropWidthId, dropWidth);
            dropMpb.SetFloat(OpacityId, Mathf.Clamp01(dropOpacity));
            dropMpb.SetVector(VolumeCenterId, new Vector4(center.x, center.y, center.z, rainClock));
            dropMpb.SetVector(VolumeSizeId, new Vector4(volumeRadius * 2f, boxH, volumeRadius * 2f, minY));
            dropMpb.SetVector(FallVelId, new Vector4(fallVelocity.x, fallVelocity.y, fallVelocity.z, 0f));

            // 1 single GPU-procedural draw call for all raindrops — 0 CPU drop loop!
            Bounds drawBounds = new Bounds(
                new Vector3(center.x, minY + boxH * 0.5f, center.z),
                new Vector3(volumeRadius * 2.2f, boxH + 4f, volumeRadius * 2.2f));
            Graphics.DrawMeshInstancedProcedural(
                dropQuadMesh,
                0,
                dropMaterial,
                drawBounds,
                activeDrops,
                dropMpb,
                ShadowCastingMode.Off,
                receiveShadows: false,
                layer: gameObject.layer,
                camera: null,
                lightProbeUsage: LightProbeUsage.Off);

            // Lightweight ground splashes (max 2 raycasts/frame)
            UpdateAndDrawSplashes(dt, rain, center, volumeRadius * 0.80f, tint);
        }

        private void UpdateAndDrawSplashes(float dt, float rain, Vector3 center, float radius, Color tint)
        {
            for (int i = 0; i < splashes.Length; i++)
            {
                if (!splashes[i].Active) continue;
                splashes[i].Age += dt;
                if (splashes[i].Age >= splashes[i].Duration)
                {
                    splashes[i].Active = false;
                }
            }

            splashCarry += dt * Mathf.Lerp(12f, 52f, rain);
            int toSpawn = Mathf.Min(Mathf.FloorToInt(splashCarry), 2);
            splashCarry -= toSpawn;

            Transform ignoredPlayerRoot = ResolveIgnoredPlayerRoot();

            for (int s = 0; s < toSpawn; s++)
            {
                float x = center.x + Random.Range(-radius, radius);
                float z = center.z + Random.Range(-radius, radius);
                Vector3 origin = new Vector3(x, center.y + 14f, z);
                int hits = Physics.RaycastNonAlloc(origin, Vector3.down, rayHits, 32f, groundLayers, QueryTriggerInteraction.Ignore);
                if (hits <= 0) continue;

                int best = -1;
                float bestY = float.NegativeInfinity;
                for (int h = 0; h < hits; h++)
                {
                    RaycastHit hit = rayHits[h];
                    if (hit.normal.y < 0.65f) continue;
                    if (IsIgnoredCharacterHit(hit.collider, ignoredPlayerRoot)) continue;
                    if (hit.point.y > bestY)
                    {
                        bestY = hit.point.y;
                        best = h;
                    }
                }

                if (best < 0) continue;

                ref SplashState slot = ref splashes[splashCursor];
                splashCursor = (splashCursor + 1) % splashes.Length;

                slot.Position = rayHits[best].point;
                slot.Age = 0f;
                slot.Duration = Random.Range(0.22f, 0.36f);
                slot.Radius = Random.Range(0.18f, 0.30f) * (0.85f + rain * 0.3f);
                slot.Spin = Random.Range(0f, Mathf.PI * 2f);
                slot.Intensity = Random.Range(0.65f, 1.0f);
                slot.Active = true;
            }

            int splashCount = 0;
            for (int i = 0; i < splashes.Length; i++)
            {
                if (!splashes[i].Active) continue;
                SplashState sp = splashes[i];
                splashMatrices[splashCount] = Matrix4x4.Translate(sp.Position);
                splashParams[splashCount] = new Vector4(
                    Mathf.Clamp01(sp.Age / sp.Duration),
                    sp.Radius,
                    sp.Spin,
                    sp.Intensity);
                splashCount++;
            }

            if (splashCount > 0)
            {
                splashMpb.SetColor(TintColorId, tint);
                splashMpb.SetFloat(OpacityId, maxSplashOpacity * Mathf.Lerp(0.45f, 1.0f, rain));
                splashMpb.SetVectorArray(SplashParamId, splashParams);
                Graphics.DrawMeshInstanced(
                    splashQuadMesh,
                    0,
                    splashMaterial,
                    splashMatrices,
                    splashCount,
                    splashMpb,
                    ShadowCastingMode.Off,
                    receiveShadows: false,
                    layer: gameObject.layer,
                    camera: null,
                    lightProbeUsage: LightProbeUsage.Off);
            }
        }

        private Vector3 ResolveFocusCenter(Camera cam)
        {
            if (focusTarget != null) return focusTarget.position;
            if (GameCameraController.Active != null && GameCameraController.Active.FollowTarget != null)
            {
                return GameCameraController.Active.FollowTarget.position;
            }

            Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (Mathf.Abs(ray.direction.y) > 0.001f)
            {
                float t = -ray.origin.y / ray.direction.y;
                if (t > 0f && t < 180f)
                {
                    return ray.origin + ray.direction * t;
                }
            }

            return cam.transform.position + cam.transform.forward * 14f;
        }

        private void ClearActiveSplashes()
        {
            if (splashes == null) return;
            for (int i = 0; i < splashes.Length; i++)
            {
                splashes[i].Active = false;
            }
            splashCarry = 0f;
        }

        private Transform ResolveIgnoredPlayerRoot()
        {
            if (GameCameraController.Active != null && GameCameraController.Active.PlayerRoot != null)
            {
                return GameCameraController.Active.PlayerRoot;
            }
            return focusTarget != null ? focusTarget.root : null;
        }

        private static bool IsIgnoredCharacterHit(Collider col, Transform playerRoot)
        {
            if (col == null) return false;
            Transform t = col.transform;
            if (playerRoot != null && (t == playerRoot || t.IsChildOf(playerRoot)))
            {
                return true;
            }
            return col.gameObject.layer == 7; // Player layer
        }

        private static float ResolveVolumeRadius(Camera cam)
        {
            if (cam.orthographic)
            {
                float halfH = cam.orthographicSize;
                float halfW = halfH * Mathf.Max(cam.aspect, 1f);
                return Mathf.Clamp(Mathf.Sqrt(halfW * halfW + halfH * halfH) * 1.45f, 9f, 28f);
            }

            return 16f;
        }
    }
}
