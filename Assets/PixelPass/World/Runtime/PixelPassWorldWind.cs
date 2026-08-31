using UnityEngine;
using UnityEngine.Rendering;

namespace PixelPass.World
{
    /// <summary>
    /// Scene-wide vegetation wind (3DPixelArt_Tutorial_Vegetation). One scrolling noise field
    /// shared by grass and future foliage shaders.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("Pixel Pass/World Wind")]
    [DefaultExecutionOrder(-399)]
    public sealed class PixelPassWorldWind : MonoBehaviour
    {
        public const string DefaultWindNoisePath = "Assets/PixelPass/World/Textures/VegetationWindNoise.asset";

        private static readonly int WindNoiseId = Shader.PropertyToID("_PPWindNoise");
        private static readonly int WindParamsId = Shader.PropertyToID("_PPWindParams");
        private static readonly int WindDirectionId = Shader.PropertyToID("_PPWindDirection");
        private static readonly int WindMipLevelId = Shader.PropertyToID("_PPWindMipLevel");

        [SerializeField] private bool windEnabled = true;
        [SerializeField] private Texture2D windNoise;
        [SerializeField] private float windScale = 0.025f;
        [SerializeField] private float windSpeed = 0.075f;
        [SerializeField] private float windStrength = 0.4f;
        [SerializeField] private Vector3 windDirection = Vector3.forward;
        [Range(0f, 1f)]
        [SerializeField] private float swayBack = 1f;
        [Range(0f, 4f)]
        [SerializeField] private float noiseMipLevel = 2f;

        private bool m_Subscribed;

        public static PixelPassWorldWind Active { get; private set; }

        public Texture2D WindNoise => windNoise;

        private void OnEnable()
        {
            Active = this;
            EnsureSubscribed();
            Publish();
        }

        private void OnDisable()
        {
            if (Active == this)
                Active = null;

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

        public void ApplyTutorialDefaults()
        {
            windScale = 0.025f;
            windSpeed = 0.075f;
            windStrength = 0.4f;
            windDirection = Vector3.forward;
            swayBack = 1f;
            noiseMipLevel = 2f;
        }

        public void Publish()
        {
            bool active = windEnabled && windNoise != null;
            if (active)
                Shader.SetGlobalTexture(WindNoiseId, windNoise);

            Shader.SetGlobalVector(
                WindParamsId,
                new Vector4(windScale, windSpeed, windStrength, swayBack));

            Vector3 dir = windDirection.sqrMagnitude > 1e-6f ? windDirection.normalized : Vector3.forward;
            Shader.SetGlobalVector(
                WindDirectionId,
                new Vector4(dir.x, dir.y, dir.z, active ? 1f : 0f));

            Shader.SetGlobalFloat(WindMipLevelId, Mathf.Max(0f, noiseMipLevel));
        }

        private static void ClearGlobals()
        {
            Shader.SetGlobalVector(WindDirectionId, Vector4.zero);
            Shader.SetGlobalFloat(WindMipLevelId, 2f);
        }
    }
}
