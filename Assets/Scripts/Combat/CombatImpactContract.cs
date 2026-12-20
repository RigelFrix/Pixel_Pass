using UnityEngine;

namespace EtherealStar.Combat
{
    /// <summary>
    /// Reusable collision payload dispatched from any player attack to a struck target
    /// implementing <see cref="ICombatImpactReceiver"/>.
    /// </summary>
    public struct CombatImpactHit
    {
        public Vector3 ContactWorldPos;
        public Vector3 SurfaceNormal;
        public Vector3 ImpactDirection;
        public Vector3 AttackerWorldPos;
        public float ImpulseStrength;
        public float HitstopSec;
        public Transform AttackerRoot;
        public bool ForceHeavyStaggerOverride;
    }

    /// <summary>
    /// Single-source-of-truth confirmed combat collision payload raised strictly once when an
    /// attack physically connects with a valid combat target (never raised on missed swings).
    /// Consumed by target reactions, Screen Impact, radial pressure wave, bilateral wind, and
    /// Niko's post-impact follow-through without duplicate physics queries.
    /// </summary>
    public struct ConfirmedCombatHit
    {
        public int HitId;
        public int AttackClipId;
        public bool IsSmashPunch;
        public Transform AttackerRoot;
        public Transform TargetRoot;
        public Collider HitCollider;
        public ICombatImpactReceiver ImpactReceiver;
        public Vector3 AttackerWorldPos;
        public Vector3 ContactWorldPos;
        public Vector3 SurfaceNormal;
        public Vector3 ImpactDirection;
        public Vector3 TargetCenterWorld;
        public Vector3 TargetForward;
        public float TargetWorldRadius;
        public float Intensity;
        public float HitstopSec;
        public bool IsBoss;
        public bool TargetWasAttacking;
        public bool ForceHeavyStaggerOverride;
        public Renderer[] TargetRenderers;
        public CombatImpactReactionReport ReactionReport;
    }

    /// <summary>
    /// Telemetry returned by an <see cref="ICombatImpactReceiver"/> describing how much
    /// displacement and upper-body recoil the target actually accepted after applying mass,
    /// resistance, armor, and combat state.
    /// </summary>
    public struct CombatImpactReactionReport
    {
        public bool Accepted;
        public float AppliedPushbackSpeed;
        public float RecoilWeight01;
        public float Resistance01;
        public Vector3 TargetVelocityAfterHit;
    }

    /// <summary>
    /// General-purpose contract for enemies, bosses, props, and training dummies that visibly
    /// recoil and/or displace on confirmed combat impact and expose live velocity/recoil state
    /// so target-reactive VFX (wind lines, release rings) synchronize naturally with movement.
    /// </summary>
    public interface ICombatImpactReceiver
    {
        CombatImpactReactionReport ReceiveCombatImpact(in CombatImpactHit hit);
        Vector3 CurrentImpactVelocity { get; }
        float CurrentRecoilIntensity01 { get; }
    }

    /// <summary>
    /// Zero-GC semi-implicit second-order spring dynamics (f, zeta, r) with explicit stability
    /// clamping (t3ssel8r formulation) for crisp frame-0 recoil snaps and natural damped recovery.
    /// </summary>
    public struct SecondOrderSpring3
    {
        private Vector3 value;
        private Vector3 velocity;
        private Vector3 prevTarget;
        private float k1;
        private float k2;
        private float k3;
        private bool initialized;

        public Vector3 Value => value;
        public Vector3 Velocity => velocity;
        public bool IsSettled => value.sqrMagnitude < 1e-6f && velocity.sqrMagnitude < 1e-5f;

        public void Configure(float frequencyHz, float dampingZeta, float responseR)
        {
            float f = Mathf.Max(0.15f, frequencyHz);
            float z = Mathf.Max(0.05f, dampingZeta);
            float w = 2f * Mathf.PI * f;
            k1 = z / (Mathf.PI * f);
            k2 = 1f / (w * w);
            k3 = responseR * z / w;
        }

        public void Reset(Vector3 initialValue = default)
        {
            value = initialValue;
            prevTarget = initialValue;
            velocity = Vector3.zero;
            initialized = true;
        }

        public void AddVelocityImpulse(Vector3 impulseVel)
        {
            if (!initialized)
            {
                value = Vector3.zero;
                prevTarget = Vector3.zero;
                initialized = true;
            }
            velocity += impulseVel;
        }

        public Vector3 Step(float dt, Vector3 target)
        {
            if (!initialized)
            {
                value = target;
                prevTarget = target;
                velocity = Vector3.zero;
                initialized = true;
                return value;
            }

            float safeDt = Mathf.Clamp(dt, 0.0001f, 0.05f);
            float k2Stable = Mathf.Max(k2, safeDt * safeDt * 0.5f + safeDt * k1 * 0.5f, safeDt * k1);
            Vector3 targetVel = (target - prevTarget) / safeDt;
            prevTarget = target;

            value += velocity * safeDt;
            velocity += (target + k3 * targetVel - value - k1 * velocity) * (safeDt / k2Stable);
            return value;
        }
    }
}
