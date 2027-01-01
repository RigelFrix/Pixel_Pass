using UnityEngine;

namespace EtherealStar.Combat
{
    /// <summary>
    /// Inspector-editable tuning asset for Sekiro-inspired precision parry timing, anti-spam decay,
    /// deflection hitstop, posture damage, and recovery/counter windows.
    /// </summary>
    [CreateAssetMenu(
        fileName = "DefaultParryConfig",
        menuName = "Ethereal Star/Combat/Parry Config",
        order = 16)]
    public sealed class ParryConfig : ScriptableObject
    {
        [Header("Sekiro Precision Timing Windows (sec)")]
        [Tooltip("Exact window from parry press during which an incoming deflectable hit triggers a Perfect Deflect.")]
        [Range(0.08f, 0.35f)] public float perfectDeflectWindowSec = 0.22f;

        [Tooltip("Minimum shrunk perfect window when rapidly spamming parry without landing a deflection (Sekiro anti-spam).")]
        [Range(0.05f, 0.20f)] public float spamMinDeflectWindowSec = 0.10f;

        [Tooltip("Time between whiffed parries before full perfectDeflectWindowSec resets.")]
        [Range(0.25f, 1.0f)] public float spamResetSec = 0.55f;

        [Tooltip("Brief late guard grace after perfectDeflectWindowSec expires: resolves as an Imperfect/Late Guard (no attacker stagger).")]
        [Range(0.04f, 0.25f)] public float lateGuardWindowSec = 0.14f;

        [Tooltip("Recovery cooldown after a whiffed parry ends before another parry raise can begin.")]
        [Range(0.08f, 0.45f)] public float whiffRecoverySec = 0.20f;

        [Header("Deflection Response & Control Retention")]
        [Range(0.18f, 0.55f)] public float deflectPoseDurationSec = 0.34f;
        [Tooltip("Seconds after a confirmed Perfect Deflect before the player can immediately counter-slash or re-parry a multi-hit combo.")]
        [Range(0.05f, 0.25f)] public float deflectCancelableAfterSec = 0.12f;

        [Header("Hitstop & Physical Force")]
        [Range(0.02f, 0.14f)] public float normalDeflectHitstopSec = 0.068f;
        [Range(0.04f, 0.18f)] public float heavyDeflectHitstopSec = 0.098f;
        [Range(0.2f, 2.0f)] public float normalPostureDamage = 0.62f;
        [Range(0.5f, 2.5f)] public float heavyPostureDamage = 1.20f;
        [Range(1f, 12f)] public float attackerNormalDeflectPushSpeed = 4.5f;
        [Range(2f, 15f)] public float attackerHeavyDeflectPushSpeed = 7.6f;
        [Range(0f, 8f)] public float defenderHeavySlideBackSpeed = 3.2f;
        [Range(0f, 8f)] public float defenderLateGuardPushSpeed = 2.6f;

        [Header("Requirements")]
        [Tooltip("When enabled, precision sword parry requires an equipped melee weapon.")]
        public bool requireEquippedWeapon = true;

        public static ParryConfig CreateRuntimeDefault()
        {
            ParryConfig cfg = CreateInstance<ParryConfig>();
            cfg.name = "RuntimeDefaultParryConfig";
            return cfg;
        }
    }
}
