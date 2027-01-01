using UnityEngine;

namespace EtherealStar.Combat
{
    /// <summary>
    /// Reusable lightweight recoil &amp; optional pushback responder for training dummies and
    /// targetable arena props implementing <see cref="ICombatImpactReceiver"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Combat/Combat Impact Dummy Responder")]
    public sealed class CombatImpactDummyResponder : MonoBehaviour, ICombatImpactReceiver
    {
        [Header("Reaction Tuning")]
        [Range(0f, 0.95f)]
        [SerializeField] private float resistance = 0.08f;

        [Range(5f, 55f)]
        [SerializeField] private float maxTiltDeg = 34f;

        [Min(0f)]
        [SerializeField] private float maxSlideDistance = 0.45f;

        [Tooltip("Anchored wooden post dummies keep this false so they whip back and recover upright; enable for free-standing props.")]
        [SerializeField] private bool allowGroundedSlide = false;

        [Range(0.8f, 8f)]
        [SerializeField] private float springFreq = 3.2f;

        [Range(0.15f, 1.2f)]
        [SerializeField] private float springDamping = 0.36f;

        private SecondOrderSpring3 tiltSpring;
        private Quaternion restLocalRotation = Quaternion.identity;
        private Vector3 restWorldPos;
        private Vector3 slideVelocity;
        private bool restCaptured;
        private float recoilIntensity01;

        public Vector3 CurrentImpactVelocity
        {
            get
            {
                if (allowGroundedSlide && slideVelocity.sqrMagnitude > 1e-4f)
                    return slideVelocity;

                // Report effective upper-body recoil tip velocity even when anchored so target-reactive wind lines respond
                Vector3 tipLocal = new Vector3(-tiltSpring.Velocity.y, 0f, tiltSpring.Velocity.x) * (Mathf.Deg2Rad * 1.45f);
                return transform.parent != null ? transform.parent.TransformVector(tipLocal) : tipLocal;
            }
        }

        public float CurrentRecoilIntensity01 => recoilIntensity01;
        public bool IsAllowingGroundedSlide => allowGroundedSlide;

        private void Awake()
        {
            CaptureRestIfNeeded();
            tiltSpring.Configure(springFreq, springDamping, 0.9f);
            tiltSpring.Reset(Vector3.zero);
        }

        private void CaptureRestIfNeeded()
        {
            if (restCaptured) return;
            restLocalRotation = transform.localRotation;
            restWorldPos = transform.position;
            restCaptured = true;
        }

        public CombatImpactReactionReport ReceiveCombatImpact(in CombatImpactHit hit)
        {
            CaptureRestIfNeeded();
            tiltSpring.Configure(springFreq, springDamping, 0.9f);

            Vector3 dir = hit.ImpactDirection.sqrMagnitude > 1e-4f ? hit.ImpactDirection.normalized : transform.forward;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) dir = Vector3.forward;
            dir.Normalize();

            float impulse = Mathf.Clamp(hit.ImpulseStrength > 0.01f ? hit.ImpulseStrength : 1f, 0.45f, 1.65f);
            float scaleFactor = (1f - Mathf.Clamp01(resistance)) * impulse;

            // Express punch direction in parent-local axes so tilt kicks cleanly away from attacker
            Vector3 localDir = transform.parent != null
                ? transform.parent.InverseTransformDirection(dir)
                : dir;
            // Pitch backward away from hit direction: local +Z push -> +X tilt, local +X push -> -Z tilt
            Vector3 kickAxis = new Vector3(localDir.z, 0f, -localDir.x) * (maxTiltDeg * 14f * scaleFactor);
            tiltSpring.AddVelocityImpulse(kickAxis);

            float appliedPushSpeed = 0f;
            if (allowGroundedSlide && maxSlideDistance > 0.01f)
            {
                appliedPushSpeed = Mathf.Clamp(maxSlideDistance * 7.2f * scaleFactor, 0f, 10f);
                slideVelocity = dir * appliedPushSpeed;
            }

            float recoilW = Mathf.Clamp01(0.65f * scaleFactor + 0.30f);
            recoilIntensity01 = Mathf.Max(recoilIntensity01, recoilW);

            return new CombatImpactReactionReport
            {
                Accepted = true,
                AppliedPushbackSpeed = appliedPushSpeed,
                RecoilWeight01 = recoilW,
                Resistance01 = Mathf.Clamp01(resistance),
                TargetVelocityAfterHit = CurrentImpactVelocity
            };
        }

        private void Update()
        {
            StepReaction(Time.deltaTime);
        }

        /// <summary>Deterministic update entry point (also used directly in EditMode tests).</summary>
        public void StepReaction(float dt)
        {
            if (dt <= 0f || !restCaptured) return;
            if (tiltSpring.IsSettled && slideVelocity.sqrMagnitude < 1e-5f && recoilIntensity01 <= 1e-4f)
            {
                return;
            }

            Vector3 tiltDeg = tiltSpring.Step(dt, Vector3.zero);
            float tiltMag = tiltDeg.magnitude;
            if (tiltMag > maxTiltDeg)
            {
                tiltDeg *= maxTiltDeg / tiltMag;
            }

            Quaternion baseRot = restLocalRotation;
            Vector3 worldTilt = new Vector3(tiltDeg.x, 0f, tiltDeg.z);
            transform.localRotation = Quaternion.Euler(worldTilt) * baseRot;

            if (allowGroundedSlide && slideVelocity.sqrMagnitude > 1e-5f)
            {
                Vector3 nextPos = transform.position + slideVelocity * dt;
                Vector3 offset = nextPos - restWorldPos;
                offset.y = 0f;
                if (offset.magnitude > maxSlideDistance)
                {
                    offset = offset.normalized * maxSlideDistance;
                    nextPos = new Vector3(restWorldPos.x + offset.x, transform.position.y, restWorldPos.z + offset.z);
                }
                transform.position = nextPos;
                slideVelocity *= Mathf.Exp(-7.5f * dt);
                if (slideVelocity.sqrMagnitude < 1e-5f) slideVelocity = Vector3.zero;
            }

            float tiltNorm = maxTiltDeg > 1f ? Mathf.Clamp01(tiltDeg.magnitude / maxTiltDeg) : 0f;
            float slideNorm = allowGroundedSlide ? Mathf.Clamp01(slideVelocity.magnitude / 5f) : 0f;
            recoilIntensity01 = Mathf.Max(tiltNorm, slideNorm);

            if (tiltSpring.IsSettled && slideVelocity.sqrMagnitude < 1e-5f)
            {
                transform.localRotation = restLocalRotation;
                recoilIntensity01 = 0f;
            }
        }
    }
}
