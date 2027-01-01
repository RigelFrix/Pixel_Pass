using UnityEngine;
using UnityEngine.Rendering;

namespace PixelPass.World
{
    /// <summary>
    /// Dedicated world lighting handler. Owns the Dylearn cloudy-daylight look:
    /// a white directional sun at the demo pose, plus projected cloud shade globals.
    /// Weather systems should talk to this component later, not to cel/toon Frag.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("Pixel Pass/World Lighting")]
    [DefaultExecutionOrder(-400)]
    public class PixelPassWorldLighting : MonoBehaviour
    {
        public const string DefaultVefectsPerlinPath =
            "Assets/Vefects/Easy Impact Frames/Demo/Resources/Character/Textures/T_VFX_Perlin_2_Octaves_Equalized.tga";

        // Dylearn layer-2 scroll multiplier: 0.89 * PI / 3
        public const float DylearnLayer2ScrollMult = 0.9283185f;

        private static readonly int CloudNoiseId = Shader.PropertyToID("_PPCloudNoise");
        private static readonly int CloudParamsId = Shader.PropertyToID("_PPCloudParams");
        private static readonly int CloudParams2Id = Shader.PropertyToID("_PPCloudParams2");
        private static readonly int CloudParams3Id = Shader.PropertyToID("_PPCloudParams3");
        private static readonly int CloudDirectionId = Shader.PropertyToID("_PPCloudDirection");
        private static readonly int CloudLightDirId = Shader.PropertyToID("_PPCloudLightDir");
        private static readonly int FillLightsCloudOcclusionId = Shader.PropertyToID("_PPFillLightsCloudOcclusion");
        private static readonly int GodRayParamsId = Shader.PropertyToID("_PPGodRayParams");
        private static readonly int GodRayStepsId = Shader.PropertyToID("_PPGodRaySteps");
        private static readonly int MainLightShadowFloorId = Shader.PropertyToID("_PPMainLightShadowFloor");

        private static readonly Vector3 DylearnShineDirection = new(0.0695626f, -0.725375f, -0.684831f);
        private static readonly Vector3 DylearnLightUp = new(0.0733036f, 0.688354f, -0.721661f);

        [SerializeField] private bool cloudShadeEnabled = true;
        [SerializeField] private Texture2D cloudNoise;
        [SerializeField] private Light directionalLight;

        [Header("Cloud patch size & drift")]
        [SerializeField]
        [Tooltip("World-space size of cloud patches. Higher = larger, softer formations.")]
        private float cloudScale = 40f;

        [SerializeField] private float cloudSpeed = -0.01f;
        [SerializeField] private Vector2 cloudDirection = new(0f, -1f);

        [Header("Cloud density")]
        [SerializeField]
        [Range(0.25f, 4f)]
        [Tooltip("Power on the combined noise after the two layers merge. 1 = Dylearn. " +
                 "Above 1 = more shadow coverage. Below 1 = sparser, brighter sky.")]
        private float cloudDensity = 1f;

        [SerializeField]
        [Range(0f, 20f)]
        [Tooltip("Steepens the noise into hard shadow patches before the toon cuts.")]
        private float cloudContrast = 3.845f;

        [SerializeField]
        [Range(-1f, 1f)]
        [Tooltip("Brightness bias on the noise sample. Raises or lowers overall cloud shadow coverage.")]
        private float cloudThreshold = 0.27f;

        [SerializeField]
        [Range(0f, 1f)]
        [Tooltip("Darkest value a cloud shadow can reach.")]
        private float cloudShadowMin = 0.2f;

        [Header("Cloud formation")]
        [SerializeField]
        [Range(0f, 45f)]
        [Tooltip("Angle between the two scrolling layers. Breaks up repetition and changes patch shape.")]
        private float cloudDivergeAngle = 20f;

        [SerializeField]
        [Range(0.25f, 1.5f)]
        [Tooltip("Secondary layer world scale. Dylearn = 0.8. Lower = finer detail mixed in.")]
        private float secondaryLayerScale = 0.8f;

        [SerializeField]
        [Range(0f, 2f)]
        [Tooltip("Secondary layer scroll multiplier. Dylearn = 0.928. Mismatch breaks obvious tiling.")]
        private float secondaryScrollSpeed = DylearnLayer2ScrollMult;

        [SerializeField]
        [Range(0f, 1f)]
        [Tooltip("0 = soft average of both layers (puffy). 1 = multiply (Dylearn, sharper shadow islands).")]
        private float layerMultiplyBlend = 1f;

        [SerializeField]
        [Tooltip("Height where cloud shadows are projected from, along the sun direction.")]
        private float cloudWorldY = 50f;

        [Header("Daylight sun")]
        [SerializeField]
        [Tooltip("When enabled, this handler owns the directional light's pose and white daylight colour.")]
        private bool ownDirectionalLight = true;

        [SerializeField] private float daylightIntensity = 1f;
        [SerializeField] private Color daylightColor = Color.white;

        [Header("Unified fill lights")]
        [SerializeField]
        [Tooltip("Custom PixelPass lights are dimmed under cloud shadow, matching the main sun.")]
        private bool fillLightsCloudOcclusion = true;

        [Header("Volumetric god rays (Holland)")]
        [SerializeField] private bool godRaysEnabled = true;

        [SerializeField]
        [Range(0f, 2f)]
        private float godRayIntensity = 0.35f;

        [SerializeField]
        [Range(1f, 64f)]
        private float godRayMarchLength = 24f;

        [SerializeField]
        [Range(4, 24)]
        private int godRaySteps = 12;

        [SerializeField]
        [Range(0.25f, 4f)]
        private float godRayDepthFade = 1.25f;

        [SerializeField]
        [Range(0f, 1f)]
        [Tooltip("Remaps main-light shadow attenuation so cast shadows are not crushed to pure black.")]
        private float mainLightShadowFloor = 0.42f;

        private bool m_Subscribed;

        public Texture2D CloudNoise
        {
            get => cloudNoise;
            set => cloudNoise = value;
        }

        public Light DirectionalLight => directionalLight;

        public float CloudScale => cloudScale;
        public float CloudDensity => cloudDensity;
        public float CloudDivergeAngle => cloudDivergeAngle;
        public float SecondaryLayerScale => secondaryLayerScale;
        public float LayerMultiplyBlend => layerMultiplyBlend;
        public bool GodRaysEnabled => godRaysEnabled;
        public float GodRayIntensity => godRayIntensity;

        public static Quaternion DylearnDaylightRotation =>
            Quaternion.LookRotation(DylearnShineDirection.normalized, DylearnLightUp.normalized);

        private void OnEnable()
        {
            EnsureLightReference();
            if (ownDirectionalLight)
                ApplyDaylightSun();

            EnsureSubscribed();
            Publish();
        }

        private void OnDisable()
        {
            if (m_Subscribed)
            {
                RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
                m_Subscribed = false;
            }

            ClearGlobals();
        }

        private void LateUpdate()
        {
            Publish();
        }

        private void EnsureSubscribed()
        {
            if (m_Subscribed)
                return;

            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            m_Subscribed = true;
        }

        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            Publish();
        }

        public void ApplyDaylightSun()
        {
            EnsureLightReference();
            if (directionalLight == null)
                return;

            if (!directionalLight.gameObject.activeSelf)
                directionalLight.gameObject.SetActive(true);

            directionalLight.enabled = true;
            directionalLight.type = LightType.Directional;
            directionalLight.color = daylightColor;
            directionalLight.intensity = daylightIntensity;
            directionalLight.useColorTemperature = false;
            directionalLight.shadows = LightShadows.Soft;
            directionalLight.transform.rotation = DylearnDaylightRotation;
        }

        public void ApplyDylearnCloudDefaults()
        {
            cloudScale = 40f;
            cloudSpeed = -0.01f;
            cloudDirection = new Vector2(0f, -1f);
            cloudDensity = 1f;
            cloudContrast = 3.845f;
            cloudThreshold = 0.27f;
            cloudShadowMin = 0.2f;
            cloudDivergeAngle = 20f;
            secondaryLayerScale = 0.8f;
            secondaryScrollSpeed = DylearnLayer2ScrollMult;
            layerMultiplyBlend = 1f;
            cloudWorldY = 50f;
        }

        public void Publish()
        {
            EnsureLightReference();

            if (cloudNoise != null)
                Shader.SetGlobalTexture(CloudNoiseId, cloudNoise);

            Shader.SetGlobalVector(
                CloudParamsId,
                new Vector4(cloudScale, cloudSpeed, cloudContrast, cloudThreshold));
            Shader.SetGlobalVector(
                CloudParams2Id,
                new Vector4(
                    cloudShadowMin,
                    cloudWorldY,
                    cloudDivergeAngle,
                    cloudShadeEnabled && cloudNoise != null ? 1f : 0f));
            Shader.SetGlobalVector(
                CloudParams3Id,
                new Vector4(
                    secondaryLayerScale,
                    secondaryScrollSpeed,
                    cloudDensity,
                    layerMultiplyBlend));
            Shader.SetGlobalVector(
                CloudDirectionId,
                new Vector4(cloudDirection.x, cloudDirection.y, 0f, 0f));

            Vector3 lightDir = ResolvePublishedLightDirection();
            Shader.SetGlobalVector(CloudLightDirId, new Vector4(lightDir.x, lightDir.y, lightDir.z, 0f));

            Shader.SetGlobalFloat(FillLightsCloudOcclusionId, fillLightsCloudOcclusion ? 1f : 0f);
            Shader.SetGlobalVector(
                GodRayParamsId,
                new Vector4(
                    godRayIntensity,
                    godRayMarchLength,
                    godRayDepthFade,
                    godRaysEnabled ? 1f : 0f));
            Shader.SetGlobalInt(GodRayStepsId, Mathf.Clamp(godRaySteps, 4, 24));
            Shader.SetGlobalFloat(MainLightShadowFloorId, Mathf.Clamp01(mainLightShadowFloor));
        }

        private void EnsureLightReference()
        {
            if (directionalLight == null)
                directionalLight = GetComponent<Light>();

            if (directionalLight == null)
                directionalLight = RenderSettings.sun;

            if (directionalLight == null)
            {
                Light[] lights = FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < lights.Length; i++)
                {
                    if (lights[i] != null && lights[i].type == LightType.Directional)
                    {
                        directionalLight = lights[i];
                        break;
                    }
                }
            }
        }

        private Vector3 ResolvePublishedLightDirection()
        {
            if (directionalLight != null && directionalLight.type == LightType.Directional)
                return -directionalLight.transform.forward;

            return -DylearnShineDirection.normalized;
        }

        private static void ClearGlobals()
        {
            Shader.SetGlobalVector(CloudParams2Id, new Vector4(0.2f, 50f, 20f, 0f));
            Shader.SetGlobalVector(CloudParams3Id, new Vector4(0.8f, DylearnLayer2ScrollMult, 1f, 1f));
            Shader.SetGlobalFloat(FillLightsCloudOcclusionId, 0f);
            Shader.SetGlobalVector(GodRayParamsId, Vector4.zero);
            Shader.SetGlobalInt(GodRayStepsId, 12);
            Shader.SetGlobalFloat(MainLightShadowFloorId, 0.42f);
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            cloudScale = Mathf.Max(0.001f, cloudScale);
            cloudShadowMin = Mathf.Clamp01(cloudShadowMin);
            cloudThreshold = Mathf.Clamp(cloudThreshold, -1f, 1f);
            daylightIntensity = Mathf.Max(0f, daylightIntensity);
            if (isActiveAndEnabled)
            {
                if (ownDirectionalLight)
                    ApplyDaylightSun();
                Publish();
            }
        }
#endif
    }
}
