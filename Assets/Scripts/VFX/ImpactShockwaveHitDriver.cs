using EtherealStar.Combat;
using EtherealStar.Diagnostics;
using EtherealStar.Locomotion;
using UnityEngine;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Decoupled hit-reaction driver that listens to <see cref="CharacterLocomotionController.OnAttackConfirmedHit"/>
    /// and plays the 9-layer <see cref="ImpactShockwaveRunner"/> strictly when a kick combo strike
    /// (LowKick, HighKick, ComboTornadoKick, or Sprint Tornado Kick) physically connects with a valid target.
    /// Never fires on open-air misses and never conflicts with <see cref="MeleeImpactVfxDriver"/> (which owns DekuSmashPunch).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(224)]
    [AddComponentMenu("Ethereal Star/VFX/Impact Shockwave Hit Driver")]
    public sealed class ImpactShockwaveHitDriver : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private CharacterLocomotionController locomotion;
        [SerializeField] private ImpactShockwaveRunner shockwaveRunner;

        [Header("Per-Hit Combo Presets")]
        [Tooltip("Hit 1 (LowKick): crisp starter shockwave + light radial CA pulse.")]
        [SerializeField] private ImpactShockwavePreset lightHitPreset;

        [Tooltip("Hit 2 (HighKick): stronger mid-combo shockwave + medium CA pulse.")]
        [SerializeField] private ImpactShockwavePreset mediumHitPreset;

        [Tooltip("Hit 3 (ComboTornadoKick / Sprint Tornado Kick): heavy finisher shockwave + peak CA + 2-frame B&W impact snap.")]
        [SerializeField] private ImpactShockwavePreset heavyFinisherPreset;

        [Header("Switches")]
        [SerializeField] private bool enableKickHitShockwave = true;

        private bool subscribed;
        private int lastProcessedHitId;
        private int totalTriggered;
        private ImpactShockwavePreset runtimeLightFallback;
        private ImpactShockwavePreset runtimeMediumFallback;
        private ImpactShockwavePreset runtimeHeavyFallback;

        public ImpactShockwaveRunner Runner => shockwaveRunner;
        public ImpactShockwavePreset LightHitPreset => lightHitPreset;
        public ImpactShockwavePreset MediumHitPreset => mediumHitPreset;
        public ImpactShockwavePreset HeavyFinisherPreset => heavyFinisherPreset;
        public int TotalTriggered => totalTriggered;

        private void Awake()
        {
            ResolveReferences();
        }

        private void OnEnable()
        {
            ResolveReferences();
            Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void OnDestroy()
        {
            Unsubscribe();
            DestroyFallback(ref runtimeLightFallback);
            DestroyFallback(ref runtimeMediumFallback);
            DestroyFallback(ref runtimeHeavyFallback);
        }

        public void Configure(
            ImpactShockwaveRunner runner,
            ImpactShockwavePreset lightPreset,
            ImpactShockwavePreset mediumPreset,
            ImpactShockwavePreset heavyPreset,
            CharacterLocomotionController loco = null)
        {
            if (runner != null) shockwaveRunner = runner;
            if (lightPreset != null) lightHitPreset = lightPreset;
            if (mediumPreset != null) mediumHitPreset = mediumPreset;
            if (heavyPreset != null) heavyFinisherPreset = heavyPreset;
            if (loco != null) locomotion = loco;
        }

        /// <summary>
        /// Direct entry point for confirmed target hits (also callable from EditMode unit tests).
        /// Strictly rejects missed hits, smash punches, and duplicate HitIds.
        /// </summary>
        public bool TryHandleConfirmedHit(in ConfirmedCombatHit hit)
        {
            if (!enableKickHitShockwave) return false;
            if (hit.IsSmashPunch) return false;
            if (hit.TargetRoot == null) return false;

            if (hit.HitId > 0 && hit.HitId == lastProcessedHitId)
                return false;

            ResolveReferences();
            if (shockwaveRunner == null)
                return false;

            ImpactShockwavePreset preset = ResolvePresetForClip((CharacterClipId)hit.AttackClipId);
            float intensityScale = Mathf.Clamp(hit.Intensity > 0.1f ? Mathf.Lerp(0.88f, 1.18f, Mathf.InverseLerp(0.65f, 1.45f, hit.Intensity)) : 1.0f, 0.80f, 1.25f);

            bool played = shockwaveRunner.Play(
                hit.ContactWorldPos,
                hit.SurfaceNormal,
                hit.ImpactDirection,
                preset,
                intensityScale,
                hit.TargetRoot);

            if (played)
            {
                if (hit.HitId > 0) lastProcessedHitId = hit.HitId;
                totalTriggered++;
                DevLog.Event("ImpactShockwaveHit", "Confirmed",
                    $"hitId={hit.HitId} clip={(CharacterClipId)hit.AttackClipId} target={hit.TargetRoot.name} preset={preset.name}");
            }
            return played;
        }

        private ImpactShockwavePreset ResolvePresetForClip(CharacterClipId clip)
        {
            switch (clip)
            {
                case CharacterClipId.LowKick:
                    if (lightHitPreset != null) return lightHitPreset;
                    if (runtimeLightFallback == null) runtimeLightFallback = ImpactShockwavePreset.CreateRuntimeLightHit();
                    return runtimeLightFallback;

                case CharacterClipId.HighKick:
                    if (mediumHitPreset != null) return mediumHitPreset;
                    if (runtimeMediumFallback == null) runtimeMediumFallback = ImpactShockwavePreset.CreateRuntimeMediumHit();
                    return runtimeMediumFallback;

                case CharacterClipId.ComboTornadoKick:
                case CharacterClipId.GroundedTornadoKick:
                case CharacterClipId.GroundedTornadoKickAlt:
                case CharacterClipId.RunningFlipKick:
                case CharacterClipId.RunningFlipKickAlt:
                    if (heavyFinisherPreset != null) return heavyFinisherPreset;
                    if (runtimeHeavyFallback == null) runtimeHeavyFallback = ImpactShockwavePreset.CreateRuntimeHeavyFinisher();
                    return runtimeHeavyFallback;

                default:
                    if (mediumHitPreset != null) return mediumHitPreset;
                    if (runtimeMediumFallback == null) runtimeMediumFallback = ImpactShockwavePreset.CreateRuntimeMediumHit();
                    return runtimeMediumFallback;
            }
        }

        private void HandleConfirmedHit(ConfirmedCombatHit hit)
        {
            TryHandleConfirmedHit(in hit);
        }

        private void ResolveReferences()
        {
            if (locomotion == null)
                locomotion = GetComponent<CharacterLocomotionController>() ?? GetComponentInParent<CharacterLocomotionController>();
            if (shockwaveRunner == null)
                shockwaveRunner = GetComponent<ImpactShockwaveRunner>()
                                  ?? GetComponentInChildren<ImpactShockwaveRunner>(true)
                                  ?? (locomotion != null ? locomotion.GetComponentInChildren<ImpactShockwaveRunner>(true) : null)
                                  ?? FindAnyObjectByType<ImpactShockwaveRunner>();
        }

        private void Subscribe()
        {
            if (subscribed || locomotion == null) return;
            locomotion.OnAttackConfirmedHit += HandleConfirmedHit;
            subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!subscribed || locomotion == null) return;
            locomotion.OnAttackConfirmedHit -= HandleConfirmedHit;
            subscribed = false;
        }

        private static void DestroyFallback(ref ImpactShockwavePreset preset)
        {
            if (preset == null) return;
            if (Application.isPlaying) Destroy(preset);
            else DestroyImmediate(preset);
            preset = null;
        }
    }
}
