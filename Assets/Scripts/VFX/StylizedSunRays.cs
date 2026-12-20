using EtherealStar.Lighting;
using UnityEngine;
using UnityEngine.Rendering;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Volumetric screen-blended sun god-rays & sunlit air slices migrated 1:1 from
    /// RigelFrix.github.io (world-rays.js).
    ///
    /// Renders a lightweight 16-slice horizontal volume centered on the camera's ground focus,
    /// reading Unity URP's real main-light shadow map + drifting canopy shafts + cloud shade.
    /// Zero draw calls at night, during heavy overcast/storm, or when Rays + Air Haze are off.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/VFX/Volumetric Sun Rays")]
    public sealed class StylizedSunRays : MonoBehaviour
    {
        private const int SliceCount = 8;

        private static readonly int SunRayColorId = Shader.PropertyToID("_SunRayColor");
        private static readonly int StrengthId = Shader.PropertyToID("_Strength");
        private static readonly int RayAmountId = Shader.PropertyToID("_RayAmount");
        private static readonly int SliceStepId = Shader.PropertyToID("_SliceStep");
        private static readonly int VolumeRadiusId = Shader.PropertyToID("_VolumeRadius");
        private static readonly int MinYId = Shader.PropertyToID("_MinY");
        private static readonly int MaxYId = Shader.PropertyToID("_MaxY");
        private static readonly int VolumeCenterId = Shader.PropertyToID("_VolumeCenter");
        private static readonly int LightRightId = Shader.PropertyToID("_LightRight");
        private static readonly int LightUpId = Shader.PropertyToID("_LightUp");
        private static readonly int ViewDirId = Shader.PropertyToID("_ViewDir");
        private static readonly int BeamTimeId = Shader.PropertyToID("_BeamTime");

        [Header("Volumetric Sun Rays (world-rays.js)")]
        [SerializeField] private bool enableSunRays = true;
        [SerializeField] private Material raysMaterial;
        [Range(0f, 0.25f)] [SerializeField] private float volumeAirBase = 0.035f;
        [Range(0f, 1.5f)] [SerializeField] private float volumeRaysScale = 0.50f;
        [Range(4f, 24f)] [SerializeField] private float volumeHeight = 11.5f;
        [SerializeField] private float minHeightOffset = 0.15f;
        [SerializeField] private Transform focusTarget = null;

        private Mesh sliceStackMesh;
        private Material runtimeMaterial;
        private MaterialPropertyBlock mpb;
        private Camera cachedMainCamera;

        public bool EnableSunRays
        {
            get => enableSunRays;
            set => enableSunRays = value;
        }

        private void Awake()
        {
            EnsureMaterial();
            sliceStackMesh = BuildSliceStackMesh();
            mpb = new MaterialPropertyBlock();
        }

        private void OnDestroy()
        {
            if (sliceStackMesh != null) Destroy(sliceStackMesh);
            if (runtimeMaterial != null) Destroy(runtimeMaterial);
        }

        private void EnsureMaterial()
        {
            if (raysMaterial != null) return;
            Shader sh = Shader.Find("Stylized/Sun Rays");
            if (sh != null)
            {
                runtimeMaterial = new Material(sh) { name = "Runtime_StylizedSunRays" };
                raysMaterial = runtimeMaterial;
            }
        }

        private static Mesh BuildSliceStackMesh()
        {
            // Normalized unit stack: X,Z in [-1, +1], Y in [0, 1] scaled in LateUpdate via TRS
            Vector3[] verts = new Vector3[SliceCount * 4];
            int[] tris = new int[SliceCount * 6];

            for (int i = 0; i < SliceCount; i++)
            {
                float y = (i + 0.5f) / SliceCount;
                int v = i * 4;
                verts[v + 0] = new Vector3(-1f, y, -1f);
                verts[v + 1] = new Vector3( 1f, y, -1f);
                verts[v + 2] = new Vector3(-1f, y,  1f);
                verts[v + 3] = new Vector3( 1f, y,  1f);

                int t = i * 6;
                tris[t + 0] = v + 0;
                tris[t + 1] = v + 2;
                tris[t + 2] = v + 1;
                tris[t + 3] = v + 1;
                tris[t + 4] = v + 2;
                tris[t + 5] = v + 3;
            }

            Mesh mesh = new Mesh { name = "StylizedSunRaysSliceStack" };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.bounds = new Bounds(new Vector3(0f, 0.5f, 0f), new Vector3(2f, 1f, 2f));
            return mesh;
        }

        private void LateUpdate()
        {
            if (!enableSunRays || !Application.isPlaying) return;
            if (raysMaterial == null || sliceStackMesh == null) return;

            StylizedSceneLighting lighting = StylizedSceneLighting.Active;
            if (lighting == null) return;

            StylizedLightingSample sample = lighting.CurrentSample;
            // Zero draw calls at night, in Fair/dry clear weather (Rays == 0), or heavy storm
            if (sample.IsMoon || sample.Day <= 0.02f || sample.Rays <= 0.01f) return;

            // Match world-rays.js strength & beam gating
            float clearDay = sample.Day * Mathf.Clamp01(1f - sample.Storm * 0.92f);
            float strength = volumeAirBase * clearDay * sample.Rays;
            float rayAmt = volumeRaysScale * sample.Rays * clearDay;
            if (strength + rayAmt <= 0.005f) return;

            if (cachedMainCamera == null || !cachedMainCamera.isActiveAndEnabled)
            {
                cachedMainCamera = Camera.main;
            }
            Camera cam = cachedMainCamera;
            if (cam == null) return;

            Vector3 center = ResolveFocusCenter(cam);
            float radius = ResolveVolumeRadius(cam);
            float minY = center.y + minHeightOffset;
            float maxY = minY + volumeHeight;

            // Build sun-perpendicular basis for 4-tap shadow softness & shaft projection
            Vector3 sunDir = sample.SunDirectionToSky;
            if (sunDir.sqrMagnitude < 1e-4f) sunDir = new Vector3(-0.6f, 0.7f, -0.35f).normalized;
            else sunDir.Normalize();

            Vector3 upRef = Mathf.Abs(sunDir.y) > 0.96f ? Vector3.forward : Vector3.up;
            Vector3 lightRight = Vector3.Cross(upRef, sunDir).normalized;
            Vector3 lightUp = Vector3.Cross(sunDir, lightRight).normalized;

            // Warm golden ray tint matching world-rays.js (1.0, 0.94 - gold*0.08, 0.76 - gold*0.16)
            float gold = sample.Golden;
            Color rayColor = new Color(
                1.0f,
                Mathf.Clamp01(0.94f - gold * 0.08f),
                Mathf.Clamp01(0.76f - gold * 0.16f),
                1.0f);

            mpb.SetColor(SunRayColorId, rayColor);
            mpb.SetFloat(StrengthId, strength);
            mpb.SetFloat(RayAmountId, rayAmt);
            mpb.SetFloat(SliceStepId, volumeHeight / SliceCount);
            mpb.SetFloat(VolumeRadiusId, radius);
            mpb.SetFloat(MinYId, minY);
            mpb.SetFloat(MaxYId, maxY);
            mpb.SetVector(VolumeCenterId, new Vector4(center.x, minY, center.z, 0f));
            mpb.SetVector(LightRightId, new Vector4(lightRight.x, lightRight.y, lightRight.z, 0f));
            mpb.SetVector(LightUpId, new Vector4(lightUp.x, lightUp.y, lightUp.z, 0f));
            Vector3 viewFwd = cam.transform.forward;
            mpb.SetVector(ViewDirId, new Vector4(viewFwd.x, viewFwd.y, viewFwd.z, 0f));
            mpb.SetFloat(BeamTimeId, sample.CloudPhase);

            Matrix4x4 trs = Matrix4x4.TRS(
                new Vector3(center.x, minY, center.z),
                Quaternion.identity,
                new Vector3(radius, volumeHeight, radius));

            Graphics.DrawMesh(
                sliceStackMesh,
                trs,
                raysMaterial,
                gameObject.layer,
                camera: null,
                submeshIndex: 0,
                properties: mpb,
                castShadows: ShadowCastingMode.Off,
                receiveShadows: false,
                probeAnchor: null,
                useLightProbes: false);
        }

        private Vector3 ResolveFocusCenter(Camera cam)
        {
            if (focusTarget != null) return focusTarget.position;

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

        private static float ResolveVolumeRadius(Camera cam)
        {
            if (cam.orthographic)
            {
                float halfH = cam.orthographicSize;
                float halfW = halfH * Mathf.Max(cam.aspect, 1f);
                return Mathf.Clamp(Mathf.Sqrt(halfW * halfW + halfH * halfH) * 1.45f, 10f, 28f);
            }

            return 18f;
        }
    }
}
