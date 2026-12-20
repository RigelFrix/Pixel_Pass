using UnityEngine;

namespace EtherealStar.CameraRig
{
    /// <summary>
    /// Dedicated camera impulse &amp; shake channel migrated from RigelFrix.github.io:
    /// 1) Clean damped vertical landing weight dip (0.45 m scale, exp(-9.5 * dt), no horizontal rattle).
    /// 2) Hit-triggered local camera XY screen shake (linear decay 1.8/s).
    /// Keeps shake on an unsnapped offset channel so it never corrupts PixelPerfectGrid damping.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Camera/Camera Impulse Feedback")]
    public sealed class CameraImpulseFeedback : MonoBehaviour
    {
        private const float VerticalImpactCutoff = 0.003f;

        [Header("Landing Impact Dip")]
        [Tooltip("Enables vertical downward camera weight dips on landings/heavy impacts.")]
        [SerializeField] private bool enableVerticalImpact = true;
        [Min(0f)]
        [Tooltip("Meters of downward camera dip per unit of impact strength (RigelFrix: 0.45 m).")]
        [SerializeField] private float verticalImpactScale = 0.45f;
        [Min(0.1f)]
        [Tooltip("Exponential decay rate per second for vertical landing dips (RigelFrix: 9.5/s).")]
        [SerializeField] private float verticalImpactDecayRate = 9.5f;
        [Tooltip("Snap vertical landing dips onto the pixel grid (false keeps dips completely unsnapped).")]
        [SerializeField] private bool snapVerticalImpactToGrid = true;

        [Header("Combat Screen Shake")]
        [Tooltip("Enables hit-triggered camera-plane XY shake (boss swings, heavy hits).")]
        [SerializeField] private bool enableScreenShake = true;
        [Min(0.1f)]
        [Tooltip("Linear decay rate per second for screen shake (RigelFrix: 1.8/s).")]
        [SerializeField] private float shakeDecayRate = 1.8f;
        [Min(0.05f)]
        [Tooltip("Upper bound on clamped shake amplitude in world units.")]
        [SerializeField] private float maxShakeAmplitude = 1f;
        [Tooltip("Keep screen shake unsnapped (PixelPass architectural convention for crisp shake).")]
        [SerializeField] private bool keepShakeUnsnapped = true;

        private float verticalImpact;
        private float shakeAmplitude;

        public static CameraImpulseFeedback Active { get; private set; }

        public float CurrentVerticalImpact => verticalImpact;
        public float CurrentShakeAmplitude => shakeAmplitude;
        public bool HasActiveFeedback => verticalImpact > 0.002f || shakeAmplitude > 0.0001f;

        private void OnEnable()
        {
            Active = this;
        }

        private void OnDisable()
        {
            if (Active == this)
            {
                Active = null;
            }

            ResetFeedback();
        }

        /// <summary>Triggers a clean vertical landing weight dip (jump ~0.042, medium land ~0.11, hard land ~0.24).</summary>
        public void AddVerticalImpact(float strength)
        {
            if (!enableVerticalImpact || strength <= 0f)
            {
                return;
            }

            verticalImpact = Mathf.Max(verticalImpact, strength);
        }

        /// <summary>Triggers hit-based camera-plane shake (boss hits ~0.25-0.28, heavy impact ~0.55).</summary>
        public void AddShake(float amount)
        {
            if (!enableScreenShake || amount <= 0f)
            {
                return;
            }

            shakeAmplitude = Mathf.Min(maxShakeAmplitude, Mathf.Max(shakeAmplitude, amount));
        }

        public void ResetFeedback()
        {
            verticalImpact = 0f;
            shakeAmplitude = 0f;
        }

        /// <summary>
        /// Evaluates and advances both feedback channels for the current frame, splitting output into
        /// pre-snap (grid-quantized) and post-snap (unsnapped) world-space offsets.
        /// </summary>
        public void StepAndEvaluate(
            Quaternion cameraRotation,
            float deltaTime,
            bool reducedMotion,
            out Vector3 snappedOffset,
            out Vector3 unsnappedOffset,
            Vector2? deterministicShakeSample = null)
        {
            snappedOffset = Vector3.zero;
            unsnappedOffset = Vector3.zero;

            if (!isActiveAndEnabled || reducedMotion)
            {
                ResetFeedback();
                return;
            }

            float dt = Mathf.Max(0f, deltaTime);

            if (enableVerticalImpact && verticalImpact > 0.002f)
            {
                Vector3 dip = new Vector3(0f, -verticalImpact * verticalImpactScale, 0f);
                if (snapVerticalImpactToGrid)
                {
                    snappedOffset += dip;
                }
                else
                {
                    unsnappedOffset += dip;
                }

                verticalImpact *= Mathf.Exp(-verticalImpactDecayRate * dt);
                if (verticalImpact < VerticalImpactCutoff)
                {
                    verticalImpact = 0f;
                }
            }

            if (enableScreenShake && shakeAmplitude > 0f)
            {
                Vector2 sample = deterministicShakeSample ?? new Vector2(Random.value - 0.5f, Random.value - 0.5f);
                Vector3 right = cameraRotation * Vector3.right;
                Vector3 up = cameraRotation * Vector3.up;
                Vector3 shake = ((right * sample.x) + (up * sample.y)) * shakeAmplitude;

                if (keepShakeUnsnapped)
                {
                    unsnappedOffset += shake;
                }
                else
                {
                    snappedOffset += shake;
                }

                shakeAmplitude = Mathf.Max(0f, shakeAmplitude - (dt * shakeDecayRate));
            }
        }

        [ContextMenu("Test Vertical Landing Dip (Hard Land 0.24)")]
        private void TestLandingDip()
        {
            AddVerticalImpact(0.24f);
        }

        [ContextMenu("Test Combat Hit Shake (Boss Hit 0.28)")]
        private void TestCombatShake()
        {
            AddShake(0.28f);
        }
    }
}
