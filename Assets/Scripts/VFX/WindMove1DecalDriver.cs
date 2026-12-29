using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Thin per-instance animator for a URP <see cref="DecalProjector"/> using
    /// <c>Stylized/Ground Crack Decal</c>. Drives the continuous Voronoi corridor unzip
    /// (<c>_Reveal</c> from V=0 -> 1 synced to the 0.16s EaseOutExpo wavefront), floor hold,
    /// dry-edge dissolve (<see cref="DecalProjector.fadeFactor"/>), and smooth multi-cast cross-fade.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(DecalProjector))]
    [AddComponentMenu("Ethereal Star/VFX/Wind Move 1 Decal Driver")]
    public sealed class WindMove1DecalDriver : MonoBehaviour
    {
        private static readonly int RevealId = Shader.PropertyToID("_Reveal");
        private static readonly int FrontGlintId = Shader.PropertyToID("_FrontGlint");

        [Header("References")]
        [SerializeField] private DecalProjector decalProjector;

        [Header("Timing (Seconds)")]
        [SerializeField, Min(0f)] private float delaySec = 0.0f;
        [SerializeField, Min(0.02f)] private float revealDurationSec = 0.16f;
        [SerializeField, Min(0f)] private float holdDurationSec = 1.90f;
        [SerializeField, Min(0.05f)] private float fadeDurationSec = 0.65f;

        [Header("Fracture Unzip Shaping")]
        [SerializeField, Range(0.8f, 1.25f)] private float revealEndValue = 1.15f;
        [SerializeField, Range(0f, 1.5f)] private float frontGlintPeak = 0.45f;
        [SerializeField, Min(0.05f)] private float frontGlintDurationSec = 0.22f;

        private Material runtimeMaterial;
        private Vector3 authoredSize = new Vector3(4.8f, 9.2f, 1.8f);
        private bool authoredSizeCaptured;
        private bool active;
        private float elapsed;
        private bool earlyFading;
        private float earlyFadeElapsed;
        private float earlyFadeDuration;
        private float earlyFadeStartFactor;

        public DecalProjector Projector => decalProjector != null ? decalProjector : (decalProjector = GetComponent<DecalProjector>());
        public bool IsActive => active;
        public float TotalDuration => delaySec + revealDurationSec + holdDurationSec + fadeDurationSec;

        private void Awake()
        {
            if (decalProjector == null) decalProjector = GetComponent<DecalProjector>();
            CaptureAuthoredSize();
            EnsureRuntimeMaterial();
        }

        private void OnDestroy()
        {
            if (runtimeMaterial != null)
            {
                if (Application.isPlaying) Destroy(runtimeMaterial);
                else DestroyImmediate(runtimeMaterial);
                runtimeMaterial = null;
            }
        }

        /// <summary>
        /// Aligns the single elongated Voronoi URP <see cref="DecalProjector"/> flush to the floor
        /// corridor and begins unzipping forward from V = 0 -> 1 in sync with the wavefront.
        /// </summary>
        public void PlayCorridor(
            Vector3 groundCenter,
            Vector3 groundNormal,
            Vector3 strikeForward,
            float widthMeters,
            float lengthMeters)
        {
            DecalProjector proj = Projector;
            if (proj == null) return;

            CaptureAuthoredSize();
            EnsureRuntimeMaterial();

            Vector3 normal = groundNormal.sqrMagnitude > 1e-5f ? groundNormal.normalized : Vector3.up;
            Vector3 projectedForward = Vector3.ProjectOnPlane(strikeForward, normal);
            if (projectedForward.sqrMagnitude < 1e-5f)
            {
                projectedForward = Vector3.ProjectOnPlane(Vector3.forward, normal);
                if (projectedForward.sqrMagnitude < 1e-5f) projectedForward = Vector3.right;
            }
            projectedForward.Normalize();

            transform.SetPositionAndRotation(groundCenter, Quaternion.LookRotation(-normal, projectedForward));

            proj.pivot = Vector3.zero;
            proj.size = new Vector3(
                Mathf.Max(0.8f, widthMeters),
                Mathf.Max(1.0f, lengthMeters),
                Mathf.Max(1.4f, authoredSize.z));
            proj.fadeFactor = 1f;

            elapsed = 0f;
            earlyFading = false;
            earlyFadeElapsed = 0f;
            active = true;

            if (delaySec > 0.0001f)
            {
                proj.enabled = false;
                ApplyShaderState(0f, 0f);
            }
            else
            {
                proj.enabled = true;
                ApplyShaderState(0.04f, frontGlintPeak);
            }
        }

        /// <summary>Smoothly cross-fades this fracture out early when a new multi-cast replaces it.</summary>
        public void BeginEarlyFadeOut(float durationSec = 0.24f)
        {
            if (!active || earlyFading) return;
            DecalProjector proj = Projector;
            earlyFading = true;
            earlyFadeElapsed = 0f;
            earlyFadeDuration = Mathf.Max(0.06f, durationSec);
            earlyFadeStartFactor = proj != null ? proj.fadeFactor : 1f;
        }

        public void StopAndReset()
        {
            active = false;
            earlyFading = false;
            elapsed = 0f;
            if (decalProjector != null)
            {
                decalProjector.fadeFactor = 1f;
                decalProjector.enabled = false;
            }
            ApplyShaderState(0f, 0f);
        }

        public void Tick(float deltaTime)
        {
            if (!active || deltaTime < 0f) return;

            DecalProjector proj = Projector;
            if (proj == null)
            {
                active = false;
                return;
            }

            if (earlyFading)
            {
                earlyFadeElapsed += deltaTime;
                float u = Mathf.Clamp01(earlyFadeElapsed / earlyFadeDuration);
                float fade = earlyFadeStartFactor * (1f - u * u);
                proj.fadeFactor = fade;
                if (u >= 1f)
                {
                    active = false;
                    earlyFading = false;
                    proj.fadeFactor = 0f;
                    proj.enabled = false;
                }
                return;
            }

            elapsed += deltaTime;
            if (elapsed < delaySec)
            {
                if (proj.enabled) proj.enabled = false;
                return;
            }

            if (!proj.enabled) proj.enabled = true;

            float t = elapsed - delaySec;
            float revealT = Mathf.Clamp01(t / Mathf.Max(0.01f, revealDurationSec));
            // Snappy EaseOutExpo unzip synced to the wavefront
            float revealEase = revealT >= 1f ? 1f : 1f - Mathf.Pow(2f, -8f * revealT);
            float reveal = revealEase * revealEndValue;

            float glintT = Mathf.Clamp01(t / Mathf.Max(0.01f, frontGlintDurationSec));
            float glint = frontGlintPeak * Mathf.Pow(1f - glintT, 2.2f);

            float fadeStart = revealDurationSec + holdDurationSec;
            float fadeFactor = 1f;
            if (t >= fadeStart)
            {
                float fadeT = Mathf.Clamp01((t - fadeStart) / Mathf.Max(0.01f, fadeDurationSec));
                fadeFactor = 1f - fadeT * fadeT;
            }

            ApplyShaderState(reveal, glint);
            proj.fadeFactor = fadeFactor;

            if (t >= fadeStart + fadeDurationSec)
            {
                active = false;
                proj.fadeFactor = 0f;
                proj.enabled = false;
            }
        }

        private void CaptureAuthoredSize()
        {
            if (authoredSizeCaptured || decalProjector == null) return;
            authoredSize = decalProjector.size;
            authoredSizeCaptured = true;
        }

        private void EnsureRuntimeMaterial()
        {
            if (runtimeMaterial != null || decalProjector == null || decalProjector.material == null) return;
            runtimeMaterial = new Material(decalProjector.material)
            {
                name = decalProjector.material.name + " (RuntimeInstance)",
                hideFlags = HideFlags.DontSave,
                enableInstancing = true,
                renderQueue = 2000 // Must stay in RenderQueueRange.opaque (0..2500) for URP ScreenSpace decals!
            };
            decalProjector.material = runtimeMaterial;
        }

        private void ApplyShaderState(float reveal, float frontGlint)
        {
            if (runtimeMaterial == null) return;
            runtimeMaterial.SetFloat(RevealId, reveal);
            runtimeMaterial.SetFloat(FrontGlintId, frontGlint);
        }
    }
}
