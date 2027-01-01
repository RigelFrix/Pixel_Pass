using System.Collections.Generic;
using EtherealStar.Character;
using EtherealStar.Combat;
using EtherealStar.Locomotion;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;
using EtherealStar.CameraRig;
using EtherealStar.Diagnostics;
using EtherealStar.ScreenImpact;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Selects which modular hit-impact visual presentation plays on confirmed smash punches,
    /// preserving the original anime look, the Vefects Overview look, and the unified Hybrid fusion.
    /// </summary>
    public enum MeleeImpactStyle
    {
        OriginalAnime = 0,
        VefectsOverview = 1,
        AnimeVefectsHybrid = 2
    }

    /// <summary>
    /// Decoupled coordinator connecting Niko's single-source-of-truth <c>OnAttackConfirmedHit</c>
    /// event to Pixel_Pass's single <see cref="ScreenImpactDirector"/> pipeline (both the preserved
    /// original anime Procedural Kinetic Impact and the new Vefects Overview reference impact), the
    /// slow contact-centered Circular Radial Pressure Wave (<see cref="CombatImpactReleaseVfx"/>),
    /// and the coherent Bilateral Collision Pressure Wind (<see cref="CombatRadialWindVfx"/>).
    ///
    /// - Strictly confirmed-contact only: missed punches never trigger Screen Impact, radial waves,
    ///   smoke, or bilateral impact wind.
    /// - Strictly single-fire per hit via single-shot arming + <c>HitId</c> deduplication.
    /// - Independently configurable radial wave, bilateral wind, smoke, and Screen Impact layers.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(222)]
    [AddComponentMenu("Ethereal Star/VFX/Melee Impact VFX Driver")]
    public sealed class MeleeImpactVfxDriver : MonoBehaviour
    {
        [Header("Screen Impact Configuration")]
        [Tooltip("Preserved original anime impact preset (Assets/Scripts/ScreenImpact/Presets/HitImpact_AnimePunch.asset).")]
        [FormerlySerializedAs("animePunchPreset")]
        [SerializeField] private ScreenImpactPreset originalAnimePreset;

        [Tooltip("New Vefects Overview reference impact preset (Assets/Scripts/ScreenImpact/Presets/HitImpact_VefectsOverview.asset).")]
        [SerializeField] private ScreenImpactPreset vefectsOverviewPreset;

        [Tooltip("Unified Hybrid preset: Original Anime hit-impact look fused with Vefects polar blue-noise radial character streaks (HitImpact_AnimeVefectsHybrid.asset).")]
        [SerializeField] private ScreenImpactPreset hybridImpactPreset;

        [Tooltip("Choose between AnimeVefectsHybrid (recommended mix), OriginalAnime, or VefectsOverview.")]
        [SerializeField] private MeleeImpactStyle activeImpactStyle = MeleeImpactStyle.AnimeVefectsHybrid;

        [Tooltip("Optional Play Mode hotkey (M) to cycle live through AnimeVefectsHybrid → OriginalAnime → VefectsOverview.")]
        [SerializeField] private bool enableStyleToggleKey = true;

        [SerializeField] private Key styleToggleKey = Key.M;

        [Tooltip("Explicit scene ScreenImpactDirector (falls back to ScreenImpactDirector.Active if unassigned; never creates duplicates).")]
        [SerializeField] private ScreenImpactDirector screenImpactDirector;

        [Header("References")]
        [SerializeField] private CharacterLocomotionController locomotion;
        [SerializeField] private CharacterRigController rigController;

        [Header("Target Contact Resolution (Direct Fallback / Validation)")]
        [Tooltip("When true (required for gameplay), impact presentation ONLY activates on confirmed physical contact with a valid combat target.")]
        [SerializeField] private bool requireValidTargetHit = true;

        [Range(0.30f, 1.35f)]
        [Tooltip("Tight fist sweep capsule radius (meters) along Niko's punch arc.")]
        [SerializeField] private float strikeRadius = 0.60f;

        [Range(0.20f, 1.20f)]
        [Tooltip("Forward fist reach (meters) beyond contact offset.")]
        [SerializeField] private float strikeForwardReach = 0.50f;

        [Range(0f, 1.20f)]
        [Tooltip("Downward sweep extent (meters) along DekuSmashPunch's diagonal downward arc.")]
        [SerializeField] private float strikeDownwardSweep = 0.68f;

        [SerializeField] private LayerMask targetLayers = ~0;

        [Header("Layer Switches")]
        [FormerlySerializedAs("enablePunchImpactVfx")]
        [SerializeField] private bool enableMeleeImpactVfx = true;
        [SerializeField] private bool enableReleasePressureVfx = true;
        [SerializeField] private bool enableContactSmokeVfx = true;
        [SerializeField] private bool enableRadialWaveVfx = true;
        [SerializeField] private bool enableTargetWindVfx = true;
        [SerializeField] private bool enableRearBackblastWind = true;

        [Header("Compact 3D Radial Smoke Wave & Connecting Line")]
        [Range(0.30f, 1.20f)]
        [Tooltip("Total visible expansion duration (seconds) of the compact 3D radial smoke wave.")]
        [SerializeField] private float radialWaveDuration = 0.58f;

        [Range(0.20f, 1.20f)]
        [Tooltip("Starting world radius (meters) right around the confirmed fist contact point.")]
        [SerializeField] private float radialWaveStartRadius = 0.42f;

        [Range(1.2f, 7.0f)]
        [Tooltip("Compact final expanded world radius (meters) at 1x target scale (frames the impact cleanly without filling the screen).")]
        [SerializeField] private float radialWaveEndRadius = 2.45f;

        [Range(0.05f, 0.25f)]
        [Tooltip("Normalized calligraphic radial wave thickness.")]
        [SerializeField] private float radialWaveThickness = 0.115f;

        [Range(0.25f, 1.00f)]
        [Tooltip("Peak opacity of the compact radial smoke wave.")]
        [SerializeField] private float radialWaveOpacity = 0.96f;

        [Range(0.00f, 0.25f)]
        [Tooltip("Staggered delay (seconds) after contact before the radial wave visibly opens out of the impact core.")]
        [SerializeField] private float radialWaveDelaySec = 0.085f;

        [Tooltip("Draws a sleek directional connecting line linking the hit contact point straight to the target's knockback travel.")]
        [SerializeField] private bool enableImpactConnectingLine = true;

        [Range(0.14f, 0.75f)]
        [Tooltip("Outer aura width (meters) of the directional impact connecting line (inner core remains razor-crisp).")]
        [SerializeField] private float connectingLineWidth = 0.34f;

        [Range(0.20f, 1.00f)]
        [Tooltip("Peak opacity of the directional impact connecting line.")]
        [SerializeField] private float connectingLineOpacity = 0.94f;

        [Tooltip("Bright-white 2D-Strip-to-3D Inner Wind-Tear material (M_RadialWindWave_InnerFast.mat) replacing the legacy procedural radial ring.")]
        [SerializeField] private Material radialWaveInnerMaterial;

        [Tooltip("Bright-white 2D-Strip-to-3D Outer Air/Smoke Wave material (M_RadialWindWave_OuterHeavy.mat) replacing the legacy procedural radial ring.")]
        [SerializeField] private Material radialWaveOuterMaterial;

        [Header("Bilateral Wind Tuning")]
        [Range(0.35f, 1.65f)]
        [Tooltip("Scale multiplier for rear counter-pressure wind formations rushing behind Niko (-punchDir).")]
        [SerializeField] private float rearWindIntensityScale = 1.0f;

        private readonly List<Renderer> attackerRendererScratch = new(16);
        private readonly List<Renderer> targetRendererScratch = new(24);
        private CombatImpactReleaseVfx releaseVfx;
        private CombatRadialWindVfx radialWindVfx;
        private ScreenImpactPreset runtimeFallbackAnimePreset;
        private ScreenImpactPreset runtimeFallbackVefectsPreset;
        private ScreenImpactPreset runtimeFallbackHybridPreset;
        private bool armedForNextPunch;
        private bool hasPendingRelease;
        private float releaseCountdown;
        private Vector3 pendingReleaseContact;
        private Vector3 pendingReleaseDir;
        private Vector3 pendingReleaseTargetPos;
        private Transform pendingReleaseTargetRoot;
        private Vector3 pendingReleaseTargetCenterOffset;
        private float pendingReleaseTargetRadius;
        private float pendingReleaseIntensity;
        private float pendingReleaseSeed;
        private Color pendingReleasePaper;
        private Color pendingReleaseAccent;
        private Color pendingReleaseRim;
        private bool pendingReleaseIncludeRibbons;
        private int lastProcessedHitId;
        private int totalImpactsTriggered;
        private int totalMissedPunches;
        private Transform lastHitTarget;
        private Vector3 lastConfirmedContactPos;
        private float lastIntensity;
        private int lastProceduralStyle;
        private CombatImpactReactionReport lastReactionReport;
        private bool subscribed;

        public bool IsArmedForNextPunch => armedForNextPunch;
        public bool RequireValidTargetHit
        {
            get => requireValidTargetHit;
            set => requireValidTargetHit = value;
        }
        public int TotalImpactsTriggered => totalImpactsTriggered;
        public int TotalMissedPunches => totalMissedPunches;
        public Transform LastHitTarget => lastHitTarget;
        public Vector3 LastConfirmedContactPos => lastConfirmedContactPos;
        public float LastIntensity => lastIntensity;
        public int LastProceduralStyle => lastProceduralStyle;
        public CombatImpactReactionReport LastReactionReport => lastReactionReport;
        public int ActiveSmokeCount => releaseVfx != null ? releaseVfx.ActiveSmokeCount : 0;
        public int ActiveRadialWaveCount => releaseVfx != null ? releaseVfx.ActiveRadialWaveCount : 0;
        public Vector3 PrimaryRadialWaveWorldNormal => releaseVfx != null ? releaseVfx.PrimaryRadialWaveWorldNormal : Vector3.forward;
        public Vector3 LastRadialWaveOrigin => releaseVfx != null ? releaseVfx.LastRadialWaveOrigin : Vector3.zero;
        public float PrimaryRadialWaveProgress => releaseVfx != null ? releaseVfx.PrimaryRadialWaveProgress : 0f;
        public float PrimaryRadialWaveRadius => releaseVfx != null ? releaseVfx.PrimaryRadialWaveRadius : 0f;
        public int ActiveTargetWindCount => radialWindVfx != null ? radialWindVfx.ActiveRibbonCount : 0;
        public int ActiveForwardWindCount => radialWindVfx != null ? radialWindVfx.ActiveForwardWindCount : 0;
        public int ActiveRearWindCount => radialWindVfx != null ? radialWindVfx.ActiveRearWindCount : 0;
        public int DrawingTargetWindCount => radialWindVfx != null ? radialWindVfx.DrawingBarrierOrPeelCount : 0;
        public int VisibleTargetWindCount => radialWindVfx != null ? radialWindVfx.VisibleRibbonCount : 0;
        public float PeakRadialWindBladeWidth => radialWindVfx != null ? radialWindVfx.PeakSampledBladeWidth : 0f;
        public float MaxForwardWindExtent => radialWindVfx != null ? radialWindVfx.MaxForwardExtentAlongPunch : 0f;
        public float MaxRearWindExtent => radialWindVfx != null ? radialWindVfx.MaxRearExtentBehindAttacker : 0f;
        public bool HasActiveContactSmokeVfx => releaseVfx != null && releaseVfx.HasActiveSmoke;
        public bool HasActiveRadialWaveVfx => releaseVfx != null && releaseVfx.HasActiveRadialWave;
        public bool HasActiveConnectingLineVfx => releaseVfx != null && releaseVfx.HasActiveConnectingLine;
        public bool IsRadialWaveExpanding => releaseVfx != null && releaseVfx.IsRadialWaveExpanding;
        public bool HasActiveReleaseVfx => releaseVfx != null && releaseVfx.HasActiveReleaseWave;
        public bool HasActiveTargetWindVfx => radialWindVfx != null && radialWindVfx.HasActiveEffects;
        public ScreenImpactPreset AssignedPreset => originalAnimePreset;
        public ScreenImpactPreset AssignedVefectsPreset => vefectsOverviewPreset;
        public ScreenImpactPreset AssignedHybridPreset => hybridImpactPreset;
        public ScreenImpactDirector AssignedDirector => screenImpactDirector;
        public Material RadialWaveInnerMaterial => radialWaveInnerMaterial;
        public Material RadialWaveOuterMaterial => radialWaveOuterMaterial;

        public void ConfigureRadialWaveMaterials(Material innerFastMat, Material outerHeavyMat)
        {
            if (innerFastMat != null) radialWaveInnerMaterial = innerFastMat;
            if (outerHeavyMat != null) radialWaveOuterMaterial = outerHeavyMat;
            releaseVfx?.ConfigureRadialWaveMaterials(radialWaveInnerMaterial, radialWaveOuterMaterial);
        }
        public MeleeImpactStyle ActiveImpactStyle
        {
            get => activeImpactStyle;
            set => activeImpactStyle = value;
        }
        public ScreenImpactPreset EffectivePreset => ResolvePreset();

        private void Awake()
        {
            if (strikeRadius < 0.25f) strikeRadius = 0.60f;
            if (strikeForwardReach < 0.15f) strikeForwardReach = 0.50f;
            if (strikeDownwardSweep < 0.05f) strikeDownwardSweep = 0.68f;
            if (targetLayers.value == 0) targetLayers = ~0;
            if (radialWaveDuration <= 0.05f) radialWaveDuration = 0.58f;
            if (radialWaveStartRadius <= 0.05f) radialWaveStartRadius = 0.42f;
            if (radialWaveEndRadius <= 0.50f) radialWaveEndRadius = 2.45f;
            if (radialWaveThickness <= 0.02f) radialWaveThickness = 0.115f;
            if (radialWaveOpacity <= 0.05f) radialWaveOpacity = 0.96f;
            if (connectingLineWidth <= 0.04f) connectingLineWidth = 0.34f;
            if (connectingLineOpacity <= 0.05f) connectingLineOpacity = 0.94f;
            if (rearWindIntensityScale <= 0.05f) rearWindIntensityScale = 1.0f;

            ResolveReferences();
            EnsureReleaseVfx();
        }

        private void OnEnable()
        {
            ResolveReferences();
            Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
            armedForNextPunch = false;
            hasPendingRelease = false;
            releaseVfx?.ClearAll();
            radialWindVfx?.ClearAll();
        }

        private void OnDestroy()
        {
            Unsubscribe();
            releaseVfx?.Dispose();
            releaseVfx = null;
            radialWindVfx?.Dispose();
            radialWindVfx = null;
            if (runtimeFallbackAnimePreset != null)
            {
                if (Application.isPlaying) Destroy(runtimeFallbackAnimePreset);
                else DestroyImmediate(runtimeFallbackAnimePreset);
                runtimeFallbackAnimePreset = null;
            }
            if (runtimeFallbackVefectsPreset != null)
            {
                if (Application.isPlaying) Destroy(runtimeFallbackVefectsPreset);
                else DestroyImmediate(runtimeFallbackVefectsPreset);
                runtimeFallbackVefectsPreset = null;
            }
            if (runtimeFallbackHybridPreset != null)
            {
                if (Application.isPlaying) Destroy(runtimeFallbackHybridPreset);
                else DestroyImmediate(runtimeFallbackHybridPreset);
                runtimeFallbackHybridPreset = null;
            }
        }

        private void LateUpdate()
        {
            if (enableStyleToggleKey && enableMeleeImpactVfx)
            {
                Keyboard kb = Keyboard.current;
                if (kb != null && kb[styleToggleKey].wasPressedThisFrame)
                {
                    ToggleImpactStyle();
                }
            }

            if (armedForNextPunch && locomotion != null && locomotion.State != null && !locomotion.State.Attacking)
            {
                armedForNextPunch = false;
            }

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            Camera activeCam = GameCameraController.Active != null && GameCameraController.Active.DrivenCamera != null
                ? GameCameraController.Active.DrivenCamera
                : (Camera.main != null ? Camera.main : (Camera.allCamerasCount > 0 ? Camera.allCameras[0] : null));

            StepReleaseVfx(dt, activeCam);
        }

        /// <summary>
        /// Arms the procedural collision impact exclusively for the punch that was just started.
        /// Consumed once on confirmed hit (<c>OnAttackConfirmedHit</c>) or cleared immediately on miss/abort.
        /// </summary>
        public void ArmForNextPunchImpact()
        {
            if (!enableMeleeImpactVfx) return;
            armedForNextPunch = true;
            DevLog.Event("PunchImpactVfx", "Armed");
        }

        /// <summary>Clears any pending single-shot arm (e.g. when triggering a plain J punch for comparison).</summary>
        public void DisarmPendingImpact()
        {
            armedForNextPunch = false;
        }

        /// <summary>Stops active release visuals and clears pending arm state (e.g. on arena warp).</summary>
        public void ClearAll()
        {
            armedForNextPunch = false;
            hasPendingRelease = false;
            releaseVfx?.ClearAll();
            radialWindVfx?.ClearAll();
            ResolveDirector()?.Stop();
        }

        /// <summary>
        /// Cycles live through AnimeVefectsHybrid → OriginalAnime → VefectsOverview without mutating presets.
        /// </summary>
        public MeleeImpactStyle ToggleImpactStyle()
        {
            activeImpactStyle = activeImpactStyle switch
            {
                MeleeImpactStyle.AnimeVefectsHybrid => MeleeImpactStyle.OriginalAnime,
                MeleeImpactStyle.OriginalAnime => MeleeImpactStyle.VefectsOverview,
                _ => MeleeImpactStyle.AnimeVefectsHybrid,
            };
            DevLog.Action("PunchImpactVfx", "StyleToggle", $"style={activeImpactStyle}");
            return activeImpactStyle;
        }

        /// <summary>Assigns preset and director programmatically (used by setup tools and unit tests).</summary>
        public void Configure(ScreenImpactPreset preset, ScreenImpactDirector director)
        {
            if (preset != null)
            {
                bool hasFlashes = preset.Flashes != null && preset.Flashes.Count > 0;
                bool isVefects = hasFlashes && preset.Flashes[0].animeStage == ScreenImpactAnimeStage.VefectsOverview;
                bool isHybrid = hasFlashes && preset.Flashes[0].animeStage == ScreenImpactAnimeStage.ProceduralCollision
                    && preset.Flashes[0].animeCharStreakWarp > 0.0005f;
                if (isVefects)
                {
                    vefectsOverviewPreset = preset;
                    activeImpactStyle = MeleeImpactStyle.VefectsOverview;
                }
                else if (isHybrid)
                {
                    hybridImpactPreset = preset;
                    activeImpactStyle = MeleeImpactStyle.AnimeVefectsHybrid;
                }
                else
                {
                    originalAnimePreset = preset;
                    activeImpactStyle = MeleeImpactStyle.OriginalAnime;
                }
            }
            if (director != null) screenImpactDirector = director;
        }

        /// <summary>Assigns preserved original, Vefects Overview, and Hybrid presets explicitly.</summary>
        public void ConfigurePresets(
            ScreenImpactPreset originalAnimePreset,
            ScreenImpactPreset vefectsPreset,
            ScreenImpactDirector director,
            MeleeImpactStyle initialStyle = MeleeImpactStyle.AnimeVefectsHybrid,
            ScreenImpactPreset hybridPreset = null)
        {
            if (originalAnimePreset != null) this.originalAnimePreset = originalAnimePreset;
            if (vefectsPreset != null) vefectsOverviewPreset = vefectsPreset;
            if (hybridPreset != null) hybridImpactPreset = hybridPreset;
            if (director != null) screenImpactDirector = director;
            activeImpactStyle = initialStyle;
        }

        /// <summary>
        /// Primary confirmed-contact handler wired to <see cref="CharacterLocomotionController.OnAttackConfirmedHit"/>.
        /// Uses the combat system's already-confirmed target, contact point, surface normal, attack direction,
        /// renderers, and reaction report with zero duplicate physics overlap or double firing.
        /// </summary>
        public bool TryHandleConfirmedPunchHit(in ConfirmedCombatHit hit)
        {
            if (!enableMeleeImpactVfx || !armedForNextPunch || !hit.IsSmashPunch)
                return false;

            if (hit.TargetRoot == null && requireValidTargetHit)
            {
                armedForNextPunch = false;
                totalMissedPunches++;
                lastHitTarget = null;
                return false;
            }

            // Strictly single-fire per confirmed HitId
            if (hit.HitId > 0 && hit.HitId == lastProcessedHitId)
                return false;

            armedForNextPunch = false;
            if (hit.HitId > 0) lastProcessedHitId = hit.HitId;

            return ExecuteConfirmedImpact(in hit);
        }

        /// <summary>
        /// Direct deterministic entry point for EditMode tests and standalone verification.
        /// Validates genuine target contact via <see cref="CombatImpactTargetResolver.TryResolveStrikeTarget"/>
        /// and never triggers successful-hit VFX on a missed swing.
        /// </summary>
        public bool TryHandlePunchImpact(Vector3 worldImpactPos, Vector3 attackDir)
        {
            if (!enableMeleeImpactVfx || !armedForNextPunch)
                return false;

            if (locomotion != null && locomotion.State != null && !CharacterAttackController.IsSmashPunchClip(locomotion.State.AttackClip))
                return false;

            // Single-shot consume immediately so it can never fire twice on the same punch
            armedForNextPunch = false;

            Vector3 dir = attackDir.sqrMagnitude > 1e-4f ? attackDir.normalized : transform.forward;
            Vector3? liveHandPos = null;
            if (rigController != null && rigController.TryGetBone("RightHand", out Transform rightHand) && rightHand != null)
            {
                liveHandPos = rightHand.position;
            }

            float attackerSpeed = locomotion != null && locomotion.State != null
                ? Mathf.Max(locomotion.State.SpeedMeter, locomotion.State.AirVel.magnitude)
                : 8.5f;

            Transform attackerRoot = locomotion != null ? locomotion.transform : transform;
            bool hitTarget = CombatImpactTargetResolver.TryResolveStrikeTarget(
                attackerRoot,
                worldImpactPos,
                dir,
                liveHandPos,
                attackerSpeed,
                strikeRadius,
                strikeForwardReach,
                strikeDownwardSweep,
                targetLayers,
                targetRendererScratch,
                out ResolvedCombatImpactTarget target);

            if (!hitTarget && requireValidTargetHit)
            {
                totalMissedPunches++;
                lastHitTarget = null;
                DevLog.Event("PunchImpactVfx", "Miss",
                    $"pos=({worldImpactPos.x:F2},{worldImpactPos.y:F2},{worldImpactPos.z:F2}) dir=({dir.x:F2},{dir.z:F2}) noValidTarget");
                return false;
            }

            Vector3 attackerCenter = ResolveAttackerCenterWorld(attackerRoot);
            Vector3 contactPos = hitTarget ? target.ContactWorldPos : worldImpactPos;
            Vector3 surfaceNormal = hitTarget ? target.SurfaceNormal : -dir;
            Vector3 targetCenter = hitTarget ? target.TargetCenterWorld : (worldImpactPos + dir * 0.75f);
            Vector3 targetForward = hitTarget ? target.TargetForward : -dir;
            float targetRadius = hitTarget ? target.TargetWorldRadius : 0.75f;
            float intensity = hitTarget ? target.Intensity : 0.95f;

            CombatImpactReactionReport reactionReport = default;
            if (hitTarget && target.ImpactReceiver != null)
            {
                var combatHit = new CombatImpactHit
                {
                    ContactWorldPos = contactPos,
                    SurfaceNormal = surfaceNormal,
                    ImpactDirection = dir,
                    AttackerWorldPos = attackerCenter,
                    ImpulseStrength = intensity,
                    HitstopSec = 0.072f,
                    AttackerRoot = attackerRoot,
                    ForceHeavyStaggerOverride = true,
                };
                reactionReport = target.ImpactReceiver.ReceiveCombatImpact(in combatHit);
                if (reactionReport.Accepted)
                {
                    intensity = Mathf.Clamp(intensity * Mathf.Lerp(0.95f, 1.08f, reactionReport.RecoilWeight01), 0.65f, 1.52f);
                }
            }

            var confirmed = new ConfirmedCombatHit
            {
                HitId = 0,
                AttackClipId = (int)CharacterClipId.DekuSmashPunch,
                IsSmashPunch = true,
                AttackerRoot = attackerRoot,
                TargetRoot = hitTarget ? target.TargetRoot : null,
                HitCollider = hitTarget ? target.HitCollider : null,
                ImpactReceiver = hitTarget ? target.ImpactReceiver : null,
                AttackerWorldPos = attackerCenter,
                ContactWorldPos = contactPos,
                SurfaceNormal = surfaceNormal,
                ImpactDirection = dir,
                TargetCenterWorld = targetCenter,
                TargetForward = targetForward,
                TargetWorldRadius = targetRadius,
                Intensity = intensity,
                HitstopSec = 0.072f,
                IsBoss = hitTarget && target.IsBoss,
                TargetWasAttacking = hitTarget && target.TargetWasAttacking,
                ForceHeavyStaggerOverride = true,
                TargetRenderers = hitTarget ? target.TargetRenderers : null,
                ReactionReport = reactionReport,
            };

            return ExecuteConfirmedImpact(in confirmed);
        }

        private bool ExecuteConfirmedImpact(in ConfirmedCombatHit hit)
        {
            ScreenImpactDirector director = ResolveDirector();
            ScreenImpactPreset preset = ResolvePreset();
            if (director == null || preset == null)
            {
                DevLog.Warn("PunchImpactVfx", $"Skipped impact (director={(director != null)} preset={(preset != null)}).");
                return false;
            }

            Transform attackerRoot = hit.AttackerRoot != null ? hit.AttackerRoot : (locomotion != null ? locomotion.transform : transform);
            Renderer[] attackerRenderers = CollectAttackerRenderers();
            Vector3 attackerCenter = hit.AttackerWorldPos.sqrMagnitude > 1e-4f
                ? hit.AttackerWorldPos
                : ResolveAttackerCenterWorld(attackerRoot);

            Vector3 dir = hit.ImpactDirection.sqrMagnitude > 1e-4f ? hit.ImpactDirection.normalized : transform.forward;
            Vector3 contactPos = hit.ContactWorldPos;
            Vector3 surfaceNormal = hit.SurfaceNormal.sqrMagnitude > 1e-4f ? hit.SurfaceNormal.normalized : -dir;
            Vector3 targetCenter = hit.TargetCenterWorld.sqrMagnitude > 1e-4f ? hit.TargetCenterWorld : (contactPos + dir * 0.75f);
            Vector3 targetForward = hit.TargetForward.sqrMagnitude > 1e-4f ? hit.TargetForward.normalized : -dir;
            float targetRadius = Mathf.Clamp(hit.TargetWorldRadius > 0.1f ? hit.TargetWorldRadius : 0.75f, 0.35f, 4.5f);
            float intensity = Mathf.Clamp(hit.Intensity > 0.05f ? hit.Intensity : 1.0f, 0.65f, 1.55f);
            int targetId = hit.TargetRoot != null ? hit.TargetRoot.GetInstanceID() : 0;

            float seed = ComputeProceduralHitSeed(totalImpactsTriggered + 1, contactPos, dir, targetId);
            ExtractReleasePalette(preset, out Color fxPaper, out Color fxAccent, out Color fxRim);

            lastReactionReport = hit.ReactionReport;
            lastConfirmedContactPos = contactPos;

            // 1. Compact contact-centered radial smoke burst (kept restrained so circular wave & bilateral wind read cleanly)
            if (enableContactSmokeVfx)
            {
                EnsureReleaseVfx();
                releaseVfx.TriggerContactSmoke(
                    contactPos,
                    surfaceNormal,
                    dir,
                    targetRadius,
                    intensity * 0.80f,
                    seed,
                    fxPaper,
                    fxAccent);
            }

            // 2. Spatially adaptive dual-actor Screen Impact synchronized to real 3D collision & orthographic depth
            var context = new ScreenImpactCollisionContext
            {
                ContactWorldPos = contactPos,
                ImpactDirection = dir,
                AttackerWorldPos = attackerCenter,
                TargetWorldPos = targetCenter,
                TargetForward = targetForward,
                TargetWorldRadius = targetRadius,
                Intensity = intensity,
                ProceduralSeed = seed,
                StyleOverride = -1,
                AttackerRenderers = attackerRenderers,
                TargetRenderers = hit.TargetRenderers
            };

            director.PlayCollision(preset, in context);
            totalImpactsTriggered++;
            lastHitTarget = hit.TargetRoot;
            lastIntensity = intensity;
            lastProceduralStyle = director.ResolvedProceduralStyle;

            float releaseDelaySec = ComputeReleaseDelaySec(preset, director.ActiveDurationScale);
            float windRevealDelaySec = ComputeWindRevealDelaySec(preset, director.ActiveDurationScale);
            bool isVefectsStage = preset.Flashes != null && preset.Flashes.Count > 0
                && preset.Flashes[0].animeStage == ScreenImpactAnimeStage.VefectsOverview;

            // 3. Compact 3D Calligraphic Radial Smoke Wave + Directional Impact Connecting Line
            if (enableRadialWaveVfx)
            {
                EnsureReleaseVfx();
                var waveSettings = new CombatImpactReleaseVfx.RadialWaveSettings
                {
                    Duration = radialWaveDuration > 0.05f ? radialWaveDuration : 0.58f,
                    StartRadius = radialWaveStartRadius > 0.05f ? radialWaveStartRadius : 0.42f,
                    EndRadius = radialWaveEndRadius > 0.50f ? radialWaveEndRadius : 2.45f,
                    Thickness = radialWaveThickness > 0.02f ? radialWaveThickness : 0.115f,
                    Opacity = radialWaveOpacity > 0.05f ? radialWaveOpacity : 0.96f,
                    DelaySec = isVefectsStage
                        ? Mathf.Max(radialWaveDelaySec, releaseDelaySec * 0.96f)
                        : Mathf.Max(radialWaveDelaySec, releaseDelaySec * 0.62f),
                    EnableConnectingLine = enableImpactConnectingLine,
                    ConnectingLineWidth = connectingLineWidth > 0.04f ? connectingLineWidth : 0.34f,
                    ConnectingLineOpacity = connectingLineOpacity > 0.05f ? connectingLineOpacity : 0.94f,
                };
                releaseVfx.TriggerCircularRadialWave(
                    contactPos,
                    dir,
                    targetRadius,
                    intensity,
                    seed,
                    fxPaper,
                    fxRim,
                    in waveSettings,
                    surfaceNormal,
                    trackedTarget: hit.TargetRoot,
                    targetCenterWorld: targetCenter);
            }

            // 4. Coherent Bilateral Pressure Wind: erupts from contact across BOTH sides (boss knockback + behind Niko!)
            if (enableTargetWindVfx && hit.TargetRoot != null)
            {
                EnsureRadialWindVfx();
                radialWindVfx.TriggerRadialBurst(
                    hit.TargetRoot,
                    hit.ImpactReceiver,
                    contactPos,
                    surfaceNormal,
                    dir,
                    targetCenter,
                    targetRadius,
                    intensity,
                    seed,
                    fxPaper,
                    fxAccent,
                    fxRim,
                    windRevealDelaySec,
                    attackerWorldPos: attackerCenter,
                    includeRearBackblast: enableRearBackblastWind,
                    rearWindScale: rearWindIntensityScale > 0.05f ? rearWindIntensityScale : 1.0f,
                    includeFastEpicenterRing: !enableRadialWaveVfx);
            }

            // 5. Queue sweep-return shock ring accent (omits redundant static thin ribbons when bilateral wind is active)
            if (enableReleasePressureVfx)
            {
                EnsureReleaseVfx();
                pendingReleasePaper = fxPaper;
                pendingReleaseAccent = fxAccent;
                pendingReleaseRim = fxRim;
                pendingReleaseContact = contactPos;
                pendingReleaseDir = dir;
                pendingReleaseTargetPos = targetCenter;
                pendingReleaseTargetRoot = hit.TargetRoot;
                pendingReleaseTargetCenterOffset = pendingReleaseTargetRoot != null
                    ? (targetCenter - pendingReleaseTargetRoot.position)
                    : Vector3.zero;
                pendingReleaseTargetRadius = targetRadius;
                pendingReleaseIntensity = intensity;
                pendingReleaseSeed = seed;
                pendingReleaseIncludeRibbons = !(enableTargetWindVfx && hit.TargetRoot != null);
                releaseCountdown = releaseDelaySec;
                hasPendingRelease = true;
            }

            DevLog.Action("PunchImpactVfx", "Trigger",
                $"hitId={hit.HitId} target={(lastHitTarget != null ? lastHitTarget.name : "none")} boss={hit.IsBoss} " +
                $"style={lastProceduralStyle} intensity={intensity:F2} seed={seed:F2} " +
                $"recoil={lastReactionReport.Accepted} pushSpd={lastReactionReport.AppliedPushbackSpeed:F2} " +
                $"smoke={ActiveSmokeCount} radWave={ActiveRadialWaveCount} fwdWind={ActiveForwardWindCount} rearWind={ActiveRearWindCount} " +
                $"contact=({contactPos.x:F2},{contactPos.y:F2},{contactPos.z:F2}) dir=({dir.x:F2},{dir.z:F2}) " +
                $"atkR={attackerRenderers.Length} tgtR={(hit.TargetRenderers != null ? hit.TargetRenderers.Length : 0)}");
            return true;
        }

        /// <summary>Steps delayed release trigger and active world-space wave/smoke/wind VFX (callable from tests).</summary>
        public void StepReleaseVfx(float dt, Camera activeCamera)
        {
            if (dt < 0f) return;

            if (hasPendingRelease)
            {
                releaseCountdown -= dt;
                if (releaseCountdown <= 0f)
                {
                    hasPendingRelease = false;
                    EnsureReleaseVfx();
                    Vector3 liveTargetCenter = pendingReleaseTargetRoot != null
                        ? (pendingReleaseTargetRoot.position + pendingReleaseTargetCenterOffset)
                        : pendingReleaseTargetPos;
                    releaseVfx.TriggerCollision(
                        pendingReleaseContact,
                        pendingReleaseDir,
                        liveTargetCenter,
                        pendingReleaseTargetRadius,
                        pendingReleaseIntensity,
                        pendingReleaseSeed,
                        pendingReleasePaper,
                        pendingReleaseAccent,
                        pendingReleaseRim,
                        pendingReleaseIncludeRibbons);
                }
            }

            releaseVfx?.TickAndRender(dt, activeCamera, gameObject.layer);
            radialWindVfx?.TickAndRender(dt, activeCamera, gameObject.layer);
        }

        public static bool ShouldIncludeSubjectRenderer(Renderer r)
        {
            return CombatImpactTargetResolver.ShouldIncludeActorRenderer(r);
        }

        public static float ComputeReleaseDelaySec(ScreenImpactPreset preset, float durationScale = 1f)
        {
            float scale = Mathf.Max(0.25f, durationScale);
            if (preset == null || preset.Flashes == null || preset.Flashes.Count == 0)
                return 0.135f * scale;

            float accum = 0f;
            IReadOnlyList<ScreenImpactTintFlash> steps = preset.Flashes;
            for (int i = 0; i < steps.Count; i++)
            {
                float dur = Mathf.Max(0.01f, steps[i].duration);
                if (steps[i].animeStage == ScreenImpactAnimeStage.VefectsOverview)
                {
                    // Synchronized to f_0038..f_0040: circular wave blooms right as Beat 2 black ring opens into Beat 3!
                    return (accum + dur * 0.56f) * scale;
                }
                if (steps[i].animeStage == ScreenImpactAnimeStage.ProceduralCollision)
                {
                    return (accum + dur * 0.445f) * scale;
                }
                if (steps[i].animeStage == ScreenImpactAnimeStage.ReleaseBlur)
                {
                    return accum * scale;
                }
                accum += dur;
            }
            return accum * scale;
        }

        public static float ComputeWindRevealDelaySec(ScreenImpactPreset preset, float durationScale = 1f)
        {
            if (preset != null && preset.Flashes != null && preset.Flashes.Count > 0
                && preset.Flashes[0].animeStage == ScreenImpactAnimeStage.VefectsOverview)
            {
                return Mathf.Max(0.155f, ComputeReleaseDelaySec(preset, durationScale) + 0.018f);
            }
            return Mathf.Max(0.090f, ComputeReleaseDelaySec(preset, durationScale) - 0.015f);
        }

        public static float ComputeProceduralHitSeed(int hitNumber, Vector3 contactPos, Vector3 attackDir, int targetInstanceId)
        {
            float angleTerm = Mathf.Atan2(attackDir.z, attackDir.x) * 3.17f;
            float spatialTerm = contactPos.x * 0.73f + contactPos.y * 1.19f + contactPos.z * 0.59f;
            float targetTerm = (targetInstanceId & 0xFF) * 0.137f;
            float raw = hitNumber * 1.6180339f + angleTerm + spatialTerm + targetTerm;
            return Mathf.Repeat(Mathf.Abs(raw), 997f) + 0.13f;
        }

        private void HandleConfirmedCombatHit(ConfirmedCombatHit hit)
        {
            TryHandleConfirmedPunchHit(in hit);
        }

        private void HandleAttackMissed(CharacterClipId clipId)
        {
            if (armedForNextPunch && CharacterAttackController.IsSmashPunchClip(clipId))
            {
                armedForNextPunch = false;
                totalMissedPunches++;
                lastHitTarget = null;
                DevLog.Event("PunchImpactVfx", "MissDisarmed", $"clip={clipId}");
            }
        }

        private Renderer[] CollectAttackerRenderers()
        {
            Transform searchRoot = rigController != null
                ? rigController.transform
                : (locomotion != null ? locomotion.transform : transform);
            return CombatImpactTargetResolver.CollectActorRenderers(searchRoot, attackerRendererScratch);
        }

        private Vector3 ResolveAttackerCenterWorld(Transform attackerRoot)
        {
            if (rigController != null && rigController.TryGetBone("Spine1", out Transform spine) && spine != null)
            {
                return spine.position;
            }
            Vector3 fallbackRoot = attackerRoot != null
                ? attackerRoot.position
                : (locomotion != null ? locomotion.transform.position : transform.position);
            return fallbackRoot + Vector3.up * 1.05f;
        }

        private static void ExtractReleasePalette(
            ScreenImpactPreset preset,
            out Color paper,
            out Color accent,
            out Color rim)
        {
            paper = ScreenImpactTintFlash.DefaultSignaturePaper;
            accent = ScreenImpactTintFlash.DefaultSignatureEmber;
            rim = ScreenImpactTintFlash.DefaultSignatureCyan;
            if (preset == null || preset.Flashes == null || preset.Flashes.Count == 0)
                return;

            ScreenImpactTintFlash s = preset.Flashes[0];
            if (s.animeStage == ScreenImpactAnimeStage.VefectsOverview)
            {
                paper = s.animePaperColor.a > 0.01f ? s.animePaperColor : ScreenImpactTintFlash.DefaultVefectsPaper;
                accent = s.vefectsZapColor.a > 0.01f ? s.vefectsZapColor : ScreenImpactTintFlash.DefaultVefectsZapCrimson;
                rim = new Color(0.84f, 0.96f, 1.0f, 1f);
                return;
            }

            if (s.animePaperColor.a > 0.01f) paper = s.animePaperColor;
            if (s.animeAccentColor.a > 0.01f) accent = s.animeAccentColor;
            if (s.animeRimColorA.a > 0.01f) rim = s.animeRimColorA;
        }

        private void ResolveReferences()
        {
            if (locomotion == null)
            {
                locomotion = GetComponent<CharacterLocomotionController>();
                if (locomotion == null) locomotion = GetComponentInParent<CharacterLocomotionController>();
            }
            if (rigController == null)
            {
                rigController = GetComponent<CharacterRigController>();
                if (rigController == null) rigController = GetComponentInChildren<CharacterRigController>(true);
                if (rigController == null && locomotion != null) rigController = locomotion.GetComponentInChildren<CharacterRigController>(true);
            }
        }

        private ScreenImpactDirector ResolveDirector()
        {
            if (screenImpactDirector != null)
                return screenImpactDirector;
            if (ScreenImpactDirector.Active != null)
            {
                screenImpactDirector = ScreenImpactDirector.Active;
                return screenImpactDirector;
            }
            screenImpactDirector = FindAnyObjectByType<ScreenImpactDirector>();
            return screenImpactDirector;
        }

        private ScreenImpactPreset ResolvePreset()
        {
            if (activeImpactStyle == MeleeImpactStyle.AnimeVefectsHybrid)
            {
                if (hybridImpactPreset != null)
                    return hybridImpactPreset;
                if (runtimeFallbackHybridPreset == null)
                    runtimeFallbackHybridPreset = ScreenImpactPreset.CreateRuntimeAnimeVefectsHybridDefault();
                return runtimeFallbackHybridPreset;
            }

            if (activeImpactStyle == MeleeImpactStyle.VefectsOverview)
            {
                if (vefectsOverviewPreset != null)
                    return vefectsOverviewPreset;
                if (runtimeFallbackVefectsPreset == null)
                    runtimeFallbackVefectsPreset = ScreenImpactPreset.CreateRuntimeVefectsOverviewDefault();
                return runtimeFallbackVefectsPreset;
            }

            if (originalAnimePreset != null)
                return originalAnimePreset;
            if (runtimeFallbackAnimePreset == null)
                runtimeFallbackAnimePreset = ScreenImpactPreset.CreateRuntimeAnimePunchDefault();
            return runtimeFallbackAnimePreset;
        }

        private void EnsureReleaseVfx()
        {
            if (releaseVfx == null)
            {
                releaseVfx = new CombatImpactReleaseVfx();
            }
            releaseVfx.ConfigureRadialWaveMaterials(radialWaveInnerMaterial, radialWaveOuterMaterial);
        }

        private void EnsureRadialWindVfx()
        {
            if (radialWindVfx == null)
                radialWindVfx = new CombatRadialWindVfx();
        }

        private void Subscribe()
        {
            if (subscribed || locomotion == null) return;
            locomotion.OnAttackConfirmedHit += HandleConfirmedCombatHit;
            locomotion.OnAttackMissed += HandleAttackMissed;
            subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!subscribed || locomotion == null) return;
            locomotion.OnAttackConfirmedHit -= HandleConfirmedCombatHit;
            locomotion.OnAttackMissed -= HandleAttackMissed;
            subscribed = false;
        }
    }
}
