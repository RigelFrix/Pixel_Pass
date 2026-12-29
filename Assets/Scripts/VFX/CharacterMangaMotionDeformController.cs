using System.Collections.Generic;
using EtherealStar.Character;
using EtherealStar.Combat;
using EtherealStar.Locomotion;
using UnityEngine;
using EtherealStar.CameraRig;
using EtherealStar.Diagnostics;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Sequence-controlled, strictly opt-in Colorized Manga Motion Deformation &amp; Outline Smearing
    /// coordinator attached to Niko (or any character rendered with <c>Stylized/Character Lit</c>).
    ///
    /// - Disabled for general locomotion, walking/running, dodges, Perfect Dodges, jumping/landing,
    ///   punches, kicks, and generic aerial movement unless explicitly opted-in via config or a
    ///   sequence driver call (<see cref="DriveSequenceFrame"/> / <see cref="TriggerAction"/>).
    /// - Active application: Niko's projectile counterattack spin-and-swing sequence
    ///   (<see cref="ProjectileCounterController.IsSpinning"/>), following Niko's live 3D rotational
    ///   swing tangent and body drift, peaking during the strongest portion of the swing, tapering
    ///   smoothly as he approaches release, and restoring his normal appearance during release/recovery.
    /// - Strictly visual (non-destructive MPB writes at execution order 228; zero GPU cost at rest).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(228)]
    [AddComponentMenu("Ethereal Star/VFX/Manga Motion Deformation Controller")]
    public sealed class CharacterMangaMotionDeformController : MonoBehaviour
    {
        private static readonly int PivotWSId = Shader.PropertyToID("_MangaDeformPivotWS");
        private static readonly int DirWSId = Shader.PropertyToID("_MangaDeformDirWS");
        private static readonly int DeformParamsId = Shader.PropertyToID("_MangaDeformParams");
        private static readonly int SmearParamsId = Shader.PropertyToID("_MangaSmearParams");
        private static readonly int AccentColorId = Shader.PropertyToID("_MangaAccentColor");

        [Header("Configuration")]
        [Tooltip("Editable Manga Motion Deformation config asset (Create -> Niko -> VFX -> Manga Motion Deformation Config). Uses opt-in defaults if unassigned.")]
        [SerializeField] private MangaMotionDeformConfig config;

        [Header("References (Auto-Resolved)")]
        [SerializeField] private CharacterLocomotionController locomotion;
        [SerializeField] private CharacterRigController rigController;

        [Header("Character Proportions")]
        [Range(0.8f, 3.5f)]
        [SerializeField] private float characterHeight = 2.12f;

        private readonly List<Renderer> boundRenderers = new(24);
        private MaterialPropertyBlock sharedMpb;
        private MangaMotionDeformConfig runtimeFallbackConfig;
        private MangaContourEchoRenderer echoRenderer;

        private bool subscribed;
        private int lastHierarchyChildCount = -1;
        private bool shaderBlockDirty;

        // Live sequence-driven state (e.g., Projectile Counterattack Spin & Swing)
        private bool sequenceDrivenThisFrame;
        private bool wasCounterSpinning;
        private int counterSpinEchoesCaptured;
        private float sequenceTargetEnvelope;
        private Vector3 sequenceTargetDirWS = Vector3.forward;
        private MangaDeformActionKind sequenceActionKind = MangaDeformActionKind.ProjectileCounterSpin;
        private MangaMotionDeformConfig.ActionProfile sequenceProfile;

        // Optional explicit one-shot action burst state (strictly opt-in via enabled profiles)
        private bool actionBurstActive;
        private MangaDeformActionKind activeActionKind = MangaDeformActionKind.ProjectileCounterSpin;
        private MangaMotionDeformConfig.ActionProfile activeProfile;
        private float actionAge;
        private float actionIntensityScale = 1f;
        private bool actionTrackLiveVelocity = true;
        private Vector3 actionDirectionWS = Vector3.forward;

        private int echoesRemaining;
        private Vector3 lastEchoWorldPos;
        private float echoElapsedSinceLast;

        // Smoothed visual deformation output (recovers smoothly back to 0)
        private float lastActiveRecoveryTime = 0.16f;
        private float currentIntensity;
        private float currentStretch;
        private float currentHorizSquash;
        private float currentVertSquash;
        private float currentWhipBend;
        private float currentOutlineBoost;
        private float currentContourDisp;
        private float currentColorBlend;
        private float currentHatchStrength;
        private Color currentAccentColor = new(0.24f, 0.78f, 1.0f, 1f);
        private Vector3 currentDirWS = Vector3.forward;
        private float animPhase;

        // Optional kinematic state (only sampled when opt-in velocity tracking / auto triggers are enabled)
        private bool motionSampled;
        private Vector3 prevWorldPos;
        private Vector3 smoothedVelWS;
        private bool prevNormalDodging;
        private bool prevAttacking;
        private CharacterClipId prevAttackClip;
        private bool prevAerialManeuver;
        private bool prevTurning180;
        private int totalTriggers;

        public MangaMotionDeformConfig Config => config != null ? config : EnsureRuntimeFallbackConfig();
        public float CurrentIntensity => currentIntensity;
        public Vector3 CurrentDirectionWS => currentDirWS;
        public float CurrentStretch => currentStretch;
        public float CurrentContourDisplacement => currentContourDisp;
        public float CurrentOutlineBoost => currentOutlineBoost;
        public MangaDeformActionKind ActiveActionKind => activeActionKind;
        public bool IsSequenceActive => sequenceDrivenThisFrame || wasCounterSpinning;
        public int ActiveEchoCount => echoRenderer != null ? echoRenderer.ActiveEchoCount : 0;
        public int TotalEchoesSpawned => echoRenderer != null ? echoRenderer.TotalEchoesSpawned : 0;
        public int TotalTriggers => totalTriggers;
        public int BoundRendererCount => boundRenderers.Count;

        private void Awake()
        {
            sharedMpb = new MaterialPropertyBlock();
            echoRenderer = new MangaContourEchoRenderer();
            ResolveReferences();
            RefreshBoundRenderers(force: true);
        }

        private void OnEnable()
        {
            ResolveReferences();
            Subscribe();
            motionSampled = false;
            prevWorldPos = ResolveActorRoot().position;
        }

        private void OnDisable()
        {
            Unsubscribe();
            ClearAll();
        }

        private void OnDestroy()
        {
            Unsubscribe();
            ClearShaderProperties();
            echoRenderer?.Dispose();
            echoRenderer = null;
            if (runtimeFallbackConfig != null)
            {
                if (Application.isPlaying) Destroy(runtimeFallbackConfig);
                else DestroyImmediate(runtimeFallbackConfig);
                runtimeFallbackConfig = null;
            }
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying) return;
            float dt = Mathf.Clamp(Time.deltaTime, 0f, 0.05f);
            if (dt <= 1e-6f) return;

            Camera activeCam = GameCameraController.Active != null && GameCameraController.Active.DrivenCamera != null
                ? GameCameraController.Active.DrivenCamera
                : (Camera.main != null ? Camera.main : (Camera.allCamerasCount > 0 ? Camera.allCameras[0] : null));

            StepDeformation(dt, activeCam);
        }

        /// <summary>Assigns an Inspector or test config asset programmatically.</summary>
        public void Configure(MangaMotionDeformConfig customConfig)
        {
            config = customConfig;
        }

        /// <summary>
        /// Pure envelope curve for the projectile counterattack spin-and-swing sequence over normalized
        /// spin progress <paramref name="spinU"/> in [0, 1]:
        ///   - Ramps swiftly into peak rotational force during early spin (<c>0..counterSpinRampInEnd</c>).
        ///   - Emphasizes strongest deformation through the most powerful swing (<c>rampIn..taperStart</c>).
        ///   - Gradually reduces deformation approaching projectile release (<c>taperStart..taperEnd</c>).
        /// </summary>
        public static float EvaluateCounterSpinEnvelope(float spinU, MangaMotionDeformConfig cfg)
        {
            if (cfg == null) return 0f;
            float u = Mathf.Clamp01(spinU);
            if (u <= 0.001f) return 0f;

            float rampEnd = Mathf.Clamp(cfg.counterSpinRampInEnd, 0.04f, 0.35f);
            float taperStart = Mathf.Clamp(cfg.counterSpinTaperStart, rampEnd + 0.08f, 0.85f);
            float taperEnd = Mathf.Clamp(cfg.counterSpinTaperEnd, taperStart + 0.06f, 1.0f);

            if (u < rampEnd)
            {
                return EaseOutCubic(u / rampEnd);
            }
            if (u <= taperStart)
            {
                // Slight surge into the peak accelerating portion of the diagonal swing
                float midU = (u - rampEnd) / Mathf.Max(0.01f, taperStart - rampEnd);
                return Mathf.Lerp(0.92f, 1.04f, Mathf.Sin(midU * Mathf.PI));
            }
            float outT = Smoothstep(taperStart, taperEnd, u);
            return Mathf.Lerp(0.96f, 0.22f, outT);
        }

        /// <summary>
        /// Opt-in reusable per-frame sequence driver: lets any animation sequence or gameplay state
        /// explicitly drive deformation intensity, 3D direction, and rotational echo capture on selected
        /// frames, then restore smoothly to rest the moment driving stops.
        /// </summary>
        public bool DriveSequenceFrame(
            MangaDeformActionKind kind,
            Vector3 worldDirection,
            float normalizedEnvelope01,
            bool captureEchoNow = false)
        {
            MangaMotionDeformConfig cfg = Config;
            if (cfg == null || !cfg.enableDeformation || cfg.globalIntensityScale <= 0.001f)
            {
                return false;
            }

            MangaMotionDeformConfig.ActionProfile profile = cfg.GetProfile(kind);
            if (profile == null || !profile.enabled || profile.intensity <= 0.001f)
            {
                return false;
            }

            Vector3 dir = worldDirection.sqrMagnitude > 1e-4f ? worldDirection.normalized : transform.forward;
            if (!sequenceDrivenThisFrame && currentIntensity < 0.06f)
            {
                currentDirWS = dir;
            }

            sequenceDrivenThisFrame = true;
            sequenceActionKind = kind;
            sequenceProfile = profile;
            activeActionKind = kind;
            sequenceTargetEnvelope = Mathf.Clamp01(normalizedEnvelope01);
            sequenceTargetDirWS = dir;

            if (captureEchoNow && cfg.enableContourEchoes && profile.echoCount > 0)
            {
                TryCaptureEchoSnapshot(dir, profile, 1f);
            }
            return true;
        }

        /// <summary>
        /// Explicitly ends an active driven sequence so the character recovers smoothly back to normal
        /// proportions without snapping.
        /// </summary>
        public void EndSequence()
        {
            sequenceDrivenThisFrame = false;
            sequenceTargetEnvelope = 0f;
            wasCounterSpinning = false;
            counterSpinEchoesCaptured = 0;
        }

        /// <summary>
        /// Reusable opt-in one-shot action trigger for future explicitly enabled actions.
        /// Returns false and performs zero work whenever the requested profile is disabled.
        /// </summary>
        public bool TriggerAction(
            MangaDeformActionKind kind,
            Vector3 worldDirection,
            float intensityScale = 1f,
            bool trackLiveVelocity = true)
        {
            MangaMotionDeformConfig cfg = Config;
            if (cfg == null || !cfg.enableDeformation || cfg.globalIntensityScale <= 0.001f)
            {
                return false;
            }

            MangaMotionDeformConfig.ActionProfile profile = cfg.GetProfile(kind);
            if (profile == null || !profile.enabled || profile.intensity <= 0.001f)
            {
                return false;
            }

            if (actionBurstActive && GetActionPriority(kind) < GetActionPriority(activeActionKind) && actionAge < activeProfile.duration * 0.65f)
            {
                return false;
            }

            Vector3 dir = worldDirection.sqrMagnitude > 1e-4f
                ? worldDirection.normalized
                : (smoothedVelWS.sqrMagnitude > 0.25f ? smoothedVelWS.normalized : transform.forward);

            activeActionKind = kind;
            activeProfile = profile;
            actionBurstActive = true;
            actionAge = 0f;
            actionIntensityScale = Mathf.Clamp(intensityScale, 0.20f, 1.50f);
            actionTrackLiveVelocity = trackLiveVelocity;
            actionDirectionWS = dir;
            if (currentIntensity < 0.08f)
            {
                currentDirWS = dir;
            }

            echoesRemaining = cfg.enableContourEchoes ? Mathf.Clamp(profile.echoCount, 0, 4) : 0;
            lastEchoWorldPos = transform.position;
            echoElapsedSinceLast = 0f;
            totalTriggers++;

            DevLog.Event("MangaDeform", "Trigger",
                $"kind={kind} dir=({dir.x:F2},{dir.y:F2},{dir.z:F2}) int={profile.intensity * actionIntensityScale:F2}");
            return true;
        }

        /// <summary>Clears all active deformation and echoes immediately (e.g. arena warp / disable).</summary>
        public void ClearAll()
        {
            sequenceDrivenThisFrame = false;
            sequenceTargetEnvelope = 0f;
            wasCounterSpinning = false;
            counterSpinEchoesCaptured = 0;
            actionBurstActive = false;
            actionAge = 0f;
            echoesRemaining = 0;
            currentIntensity = 0f;
            currentStretch = 0f;
            currentHorizSquash = 0f;
            currentVertSquash = 0f;
            currentWhipBend = 0f;
            currentOutlineBoost = 0f;
            currentContourDisp = 0f;
            currentColorBlend = 0f;
            currentHatchStrength = 0f;
            motionSampled = false;
            smoothedVelWS = Vector3.zero;
            echoRenderer?.ClearAll();
            ClearShaderProperties();
            shaderBlockDirty = false;
        }

        /// <summary>
        /// Deterministic per-frame step callable from EditMode tests or <see cref="LateUpdate"/>.
        /// Drives the opted-in projectile counterattack spin-and-swing sequence, updates smooth
        /// release/recovery settling, applies non-destructive MPB deformation, and renders contour echoes.
        /// </summary>
        public void StepDeformation(float dt, Camera activeCamera)
        {
            if (dt < 0f) return;
            if (sharedMpb == null) sharedMpb = new MaterialPropertyBlock();
            if (echoRenderer == null) echoRenderer = new MangaContourEchoRenderer();

            MangaMotionDeformConfig cfg = Config;
            if (cfg == null || !cfg.enableDeformation || cfg.globalIntensityScale <= 0.001f)
            {
                if (shaderBlockDirty || currentIntensity > 0f) ClearAll();
                return;
            }

            RefreshBoundRenderers(force: false);

            // 1. Track kinematic position only for optional trajectory/velocity tracking
            Vector3 currPos = transform.position;
            Vector3 rawVel = Vector3.zero;
            Vector3 accelWS = Vector3.zero;
            if (motionSampled && dt > 1e-4f)
            {
                rawVel = Vector3.ClampMagnitude((currPos - prevWorldPos) / dt, 36f);
                Vector3 prevSmooth = smoothedVelWS;
                smoothedVelWS = Vector3.Lerp(smoothedVelWS, rawVel, 1f - Mathf.Exp(-24f * dt));
                accelWS = (smoothedVelWS - prevSmooth) / dt;
            }
            prevWorldPos = currPos;
            motionSampled = true;

            // 2. Drive the explicitly opted-in Projectile Counterattack Spin & Swing sequence
            ObserveProjectileCounterSpin(cfg);

            // 3. Optional additional locomotion hooks ONLY if explicitly opted-in via allowAutoLocomotionTriggers
            if (cfg.allowAutoLocomotionTriggers)
            {
                ObserveOptionalLocomotionTransitions(cfg, smoothedVelWS);
            }

            // 4. Resolve target deformation envelope & direction
            float targetIntensity = 0f;
            Vector3 targetDirWS = currentDirWS;
            MangaMotionDeformConfig.ActionProfile evalProfile = null;

            if (sequenceDrivenThisFrame && sequenceProfile != null)
            {
                evalProfile = sequenceProfile;
                targetIntensity = Mathf.Clamp01(sequenceProfile.intensity * cfg.globalIntensityScale * sequenceTargetEnvelope);
                targetDirWS = sequenceTargetDirWS;
                // Consume per-frame flag so stopping the sequence cleanly initiates smooth recovery on the next frame
                sequenceDrivenThisFrame = false;
            }
            else if (actionBurstActive && activeProfile != null)
            {
                actionAge += dt;
                float holdDur = Mathf.Max(0.04f, activeProfile.duration);
                float recDur = Mathf.Max(0.04f, activeProfile.recoveryTime);
                float totalDur = holdDur + recDur;

                if (actionAge >= totalDur)
                {
                    actionBurstActive = false;
                    echoesRemaining = 0;
                }
                else
                {
                    if (actionTrackLiveVelocity && rawVel.sqrMagnitude > 2.25f)
                    {
                        actionDirectionWS = Vector3.Slerp(actionDirectionWS, rawVel.normalized, 1f - Mathf.Exp(-18f * dt));
                    }

                    float env;
                    float atk = Mathf.Max(0.005f, activeProfile.attackTime);
                    if (actionAge < atk) env = EaseOutCubic(actionAge / atk);
                    else if (actionAge < holdDur) env = Mathf.Lerp(1f, 0.78f, Mathf.Pow((actionAge - atk) / Mathf.Max(0.01f, holdDur - atk), 2f));
                    else env = 0.78f * (1f - Smoothstep(0f, 1f, Mathf.Clamp01((actionAge - holdDur) / recDur)));

                    targetIntensity = Mathf.Clamp01(activeProfile.intensity * actionIntensityScale * cfg.globalIntensityScale * env);
                    targetDirWS = actionDirectionWS;
                    evalProfile = activeProfile;

                    if (echoesRemaining > 0 && cfg.enableContourEchoes && actionAge < holdDur * 0.92f)
                    {
                        echoElapsedSinceLast += dt;
                        float moved = Vector3.Distance(currPos, lastEchoWorldPos);
                        float spacing = Mathf.Max(0.18f, activeProfile.echoSpacingMeters);
                        float maxInterval = Mathf.Max(0.035f, holdDur / Mathf.Max(1, activeProfile.echoCount + 1));
                        if (moved >= spacing || echoElapsedSinceLast >= maxInterval)
                        {
                            if (TryCaptureEchoSnapshot(actionDirectionWS, activeProfile, actionIntensityScale))
                            {
                                echoesRemaining--;
                                lastEchoWorldPos = currPos;
                                echoElapsedSinceLast = 0f;
                            }
                        }
                    }
                }
            }
            else if (cfg.allowAutoLocomotionTriggers && cfg.highSpeedAcceleration != null && cfg.highSpeedAcceleration.enabled)
            {
                float motionDrive = EvaluateContinuousMotionDrive(cfg, smoothedVelWS, accelWS, out Vector3 motionDir);
                if (motionDrive > 0.01f)
                {
                    evalProfile = cfg.highSpeedAcceleration;
                    targetIntensity = Mathf.Clamp01(evalProfile.intensity * cfg.globalIntensityScale * motionDrive);
                    targetDirWS = motionDir;
                    activeActionKind = MangaDeformActionKind.HighSpeedAcceleration;
                }
            }

            // 5. Smoothly track active rotational deformation & restore cleanly during release/recovery
            if (evalProfile != null && evalProfile.recoveryTime > 0.02f)
            {
                lastActiveRecoveryTime = evalProfile.recoveryTime;
            }
            float recoveryRate = lastActiveRecoveryTime > 0.02f
                ? (3.2f / lastActiveRecoveryTime)
                : Mathf.Max(8f, cfg.recoverySmoothRate);
            float rate = targetIntensity > currentIntensity
                ? Mathf.Max(26f, cfg.recoverySmoothRate * 2.2f)
                : Mathf.Max(10f, recoveryRate);
            float damp = 1f - Mathf.Exp(-rate * dt);

            currentIntensity = Mathf.Lerp(currentIntensity, targetIntensity, damp);
            if (targetIntensity <= 0.001f && currentIntensity < 0.005f)
            {
                currentIntensity = 0f;
            }

            if (targetDirWS.sqrMagnitude > 1e-4f)
            {
                // Crisp rotational tracking so deformation stays aligned to the live spin tangent
                currentDirWS = Vector3.Slerp(currentDirWS, targetDirWS.normalized, 1f - Mathf.Exp(-30f * dt)).normalized;
            }

            if (evalProfile != null && targetIntensity > 0.001f)
            {
                float signBend = activeActionKind == MangaDeformActionKind.ProjectileCounterSpin
                                 && locomotion != null
                                 && locomotion.CounterController != null
                    ? evalProfile.whipBend * (locomotion.CounterController.LastSpinSign >= 0f ? 1f : -1f)
                    : evalProfile.whipBend;
                currentStretch = Mathf.Lerp(currentStretch, evalProfile.directionalStretch, damp);
                currentHorizSquash = Mathf.Lerp(currentHorizSquash, evalProfile.horizontalSquash, damp);
                currentVertSquash = Mathf.Lerp(currentVertSquash, evalProfile.verticalSquash, damp);
                currentWhipBend = Mathf.Lerp(currentWhipBend, signBend, damp);
                currentOutlineBoost = Mathf.Lerp(currentOutlineBoost, cfg.enableOutlineSmearing ? evalProfile.outlineThicknessBoost : 0f, damp);
                currentContourDisp = Mathf.Lerp(currentContourDisp, cfg.enableOutlineSmearing ? evalProfile.contourDisplacement : 0f, damp);
                currentColorBlend = Mathf.Lerp(currentColorBlend, evalProfile.colorBlend, damp);
                currentHatchStrength = Mathf.Lerp(currentHatchStrength, evalProfile.hatchStrength, damp);
                currentAccentColor = Color.Lerp(currentAccentColor, evalProfile.accentColor, damp);
            }
            else if (currentIntensity <= 0.001f)
            {
                currentStretch = 0f;
                currentHorizSquash = 0f;
                currentVertSquash = 0f;
                currentWhipBend = 0f;
                currentOutlineBoost = 0f;
                currentContourDisp = 0f;
                currentColorBlend = 0f;
                currentHatchStrength = 0f;
            }

            float fpsScale = Mathf.Clamp(cfg.sakugaStepFps, 8f, 36f) / 20f;
            animPhase += dt * fpsScale;

            // 6. Push deformation parameters non-destructively to Niko's renderers (body, clothes, hair, eyes)
            if (currentIntensity > 0.001f)
            {
                ApplyShaderProperties();
                shaderBlockDirty = true;
            }
            else if (shaderBlockDirty)
            {
                ClearShaderProperties();
                shaderBlockDirty = false;
            }

            // 7. Tick & render short-lived rotational colorized manga contour echoes
            echoRenderer.TickAndRender(dt, animPhase, activeCamera, gameObject.layer);
        }

        private void ObserveProjectileCounterSpin(MangaMotionDeformConfig cfg)
        {
            if (locomotion == null || locomotion.CounterController == null) return;
            if (!cfg.enableProjectileCounterSpin || cfg.projectileCounterSpin == null || !cfg.projectileCounterSpin.enabled)
            {
                wasCounterSpinning = false;
                return;
            }

            ProjectileCounterController counter = locomotion.CounterController;
            if (counter.IsSpinning)
            {
                float u = counter.LiveSpinProgress01;
                if (!wasCounterSpinning)
                {
                    wasCounterSpinning = true;
                    counterSpinEchoesCaptured = 0;
                    totalTriggers++;
                    DevLog.Event("MangaDeform", "CounterSpinStart", $"u={u:F2} spinSign={counter.LastSpinSign:F0}");
                }

                float env = EvaluateCounterSpinEnvelope(u, cfg);

                // Follow Niko's real 3D rotational swing tangent blended with his aerial drift momentum
                Vector3 tangent = counter.LastSwingTangentDirection;
                Vector3 drift = counter.LiveBodyDriftVelocity;
                Vector3 driftDir = drift.sqrMagnitude > 0.25f ? drift.normalized : Vector3.zero;
                Vector3 swingDir = tangent * 0.84f + driftDir * 0.22f;
                if (swingDir.sqrMagnitude < 1e-4f) swingDir = transform.forward;
                swingDir.Normalize();

                // Capture spaced rotational echoes strictly during the peak swing window [echoStartU..echoEndU]
                bool captureEchoNow = false;
                int maxEchoes = cfg.enableContourEchoes ? Mathf.Clamp(cfg.projectileCounterSpin.echoCount, 0, 4) : 0;
                if (maxEchoes > 0 && counterSpinEchoesCaptured < maxEchoes)
                {
                    float startU = Mathf.Clamp(cfg.counterSpinEchoStartU, 0.04f, 0.45f);
                    float endU = Mathf.Clamp(cfg.counterSpinEchoEndU, startU + 0.08f, 0.88f);
                    float slotFrac = maxEchoes == 1 ? 0.5f : (counterSpinEchoesCaptured / (float)Mathf.Max(1, maxEchoes - 1));
                    float thresholdU = Mathf.Lerp(startU, endU, slotFrac);
                    if (u >= thresholdU && u <= endU + 0.08f)
                    {
                        captureEchoNow = true;
                        counterSpinEchoesCaptured++;
                    }
                }

                DriveSequenceFrame(MangaDeformActionKind.ProjectileCounterSpin, swingDir, env, captureEchoNow);
            }
            else if (wasCounterSpinning)
            {
                // Released or slipped -> immediately hand off to smooth recovery back to Niko's normal appearance
                wasCounterSpinning = false;
                counterSpinEchoesCaptured = 0;
                DevLog.Event("MangaDeform", "CounterSpinEnd", $"released={locomotion.State?.CounterReleased} slipped={counter.IsSlipped}");
            }
        }

        private void ObserveOptionalLocomotionTransitions(MangaMotionDeformConfig cfg, Vector3 velWS)
        {
            if (locomotion == null || locomotion.State == null) return;
            CharacterLocomotionState s = locomotion.State;

            bool normalDodgingNow = (s.Dodging && !s.DodgeIsPerfect) || (s.Rolling && !s.RollIsPerfectFollowUp);
            if (normalDodgingNow && !prevNormalDodging)
            {
                Vector3 dir = s.Dodging
                    ? (s.DodgeStepDir.sqrMagnitude > 1e-4f ? s.DodgeStepDir : transform.forward)
                    : (s.RollDir.sqrMagnitude > 1e-4f ? s.RollDir : transform.forward);
                TriggerAction(MangaDeformActionKind.NormalDodge, dir, 1f, trackLiveVelocity: true);
            }
            prevNormalDodging = normalDodgingNow;

            bool attackTriggered = s.Attacking && (!prevAttacking || s.AttackClip != prevAttackClip);
            if (attackTriggered)
            {
                Vector3 atkDir = s.AttackDir.sqrMagnitude > 1e-4f ? s.AttackDir : transform.forward;
                bool isPunch = CharacterAttackController.IsSmashPunchClip(s.AttackClip);
                MangaDeformActionKind kind = isPunch ? MangaDeformActionKind.PunchAttack : MangaDeformActionKind.KickAttack;
                TriggerAction(kind, atkDir, isPunch ? 1.05f : 0.90f, trackLiveVelocity: false);
            }
            prevAttacking = s.Attacking;
            prevAttackClip = s.AttackClip;

            bool aerialNow = (s.Rolling && (s.RollBranchedFlip || s.RollAirCorkscrew || s.RollAirEvade || s.RollPerfectJump))
                             || s.StuntPlaying;
            if (aerialNow && !prevAerialManeuver)
            {
                Vector3 airDir = new Vector3(velWS.x, s.VelY, velWS.z);
                if (airDir.sqrMagnitude < 1.0f) airDir = (s.RollDir + Vector3.up * 0.65f).normalized;
                TriggerAction(MangaDeformActionKind.AerialManeuver, airDir, 1f, trackLiveVelocity: true);
            }
            prevAerialManeuver = aerialNow;

            if (s.Turning180 && !prevTurning180 && s.Turn180StartSpeed > 6.5f)
            {
                Vector3 turnDir = s.Turn180TargetDir.sqrMagnitude > 1e-4f ? s.Turn180TargetDir : transform.forward;
                TriggerAction(MangaDeformActionKind.HighSpeedAcceleration, turnDir, 1.15f, trackLiveVelocity: true);
            }
            prevTurning180 = s.Turning180;
        }

        private float EvaluateContinuousMotionDrive(
            MangaMotionDeformConfig cfg,
            Vector3 velWS,
            Vector3 accelWS,
            out Vector3 dirWS)
        {
            dirWS = currentDirWS;
            Vector3 flatVel = new Vector3(velWS.x, 0f, velWS.z);
            Vector3 flatAccel = new Vector3(accelWS.x, 0f, accelWS.z);
            float speed = flatVel.magnitude;
            float accelMag = flatAccel.magnitude;

            float drive = 0f;
            if (accelMag > cfg.minAccelerationForMotionStretch && speed > 3.2f)
            {
                drive = Mathf.InverseLerp(cfg.minAccelerationForMotionStretch, cfg.minAccelerationForMotionStretch * 2.2f, accelMag);
                dirWS = flatAccel.normalized;
            }
            if (locomotion != null && locomotion.State != null)
            {
                CharacterLocomotionState s = locomotion.State;
                if (s.GaitEvolved && speed >= cfg.minSprintSpeedForMotionStretch && !s.IsInTraversal)
                {
                    float sprintDrive = Mathf.InverseLerp(cfg.minSprintSpeedForMotionStretch, cfg.minSprintSpeedForMotionStretch + 2.4f, speed) * 0.62f;
                    if (sprintDrive > drive)
                    {
                        drive = sprintDrive;
                        dirWS = flatVel.normalized;
                    }
                }
            }
            return Mathf.Clamp01(drive);
        }

        private void HandlePerfectDodgeConfirmed(PerfectDodgeEvent evt)
        {
            MangaMotionDeformConfig cfg = Config;
            if (cfg == null || !cfg.allowAutoLocomotionTriggers) return;

            if (evt.IsDirectional)
            {
                MangaDeformActionKind kind = evt.IsAerial
                    ? MangaDeformActionKind.AerialManeuver
                    : MangaDeformActionKind.DirectionalPerfectDodge;
                TriggerAction(kind, evt.DodgeDirection, 1f, trackLiveVelocity: true);
            }
            else
            {
                Vector3 dir = evt.DodgeDirection.sqrMagnitude > 1e-4f ? evt.DodgeDirection : transform.forward;
                TriggerAction(MangaDeformActionKind.NeutralPerfectDodge, dir, 1f, trackLiveVelocity: false);
            }
        }

        private void HandleAttackImpact(Vector3 worldImpactPos, Vector3 attackDir)
        {
            MangaMotionDeformConfig cfg = Config;
            if (cfg == null || !cfg.allowAutoLocomotionTriggers) return;
            TriggerAction(MangaDeformActionKind.PowerfulImpact, attackDir, 1f, trackLiveVelocity: false);
        }

        private bool TryCaptureEchoSnapshot(Vector3 dirWS, MangaMotionDeformConfig.ActionProfile profile, float scale)
        {
            if (echoRenderer == null) return false;
            Vector3 pivot = ResolvePivotWorldPos();
            return echoRenderer.CaptureEcho(ResolveActorRoot(), pivot, characterHeight, dirWS, profile, scale * Config.globalIntensityScale);
        }

        private Transform ResolveActorRoot() => locomotion != null ? locomotion.transform : transform;

        private Vector3 ResolvePivotWorldPos()
        {
            if (rigController != null && rigController.TryGetBone("Spine1", out Transform spine) && spine != null)
            {
                return spine.position;
            }
            return ResolveActorRoot().position + Vector3.up * (characterHeight * 0.48f);
        }

        private void ApplyShaderProperties()
        {
            Vector3 pivot = ResolvePivotWorldPos();
            Vector4 pivotVec = new(pivot.x, pivot.y, pivot.z, characterHeight);
            Vector4 dirVec = new(currentDirWS.x, currentDirWS.y, currentDirWS.z, currentWhipBend);
            Vector4 deformVec = new(currentIntensity, currentStretch, currentHorizSquash, currentVertSquash);
            Vector4 smearVec = new(currentContourDisp, currentOutlineBoost, currentColorBlend, animPhase);
            Color accent = new(currentAccentColor.r, currentAccentColor.g, currentAccentColor.b, currentHatchStrength);

            for (int i = 0; i < boundRenderers.Count; i++)
            {
                Renderer r = boundRenderers[i];
                if (r == null || !r.enabled) continue;
                r.GetPropertyBlock(sharedMpb);
                sharedMpb.SetVector(PivotWSId, pivotVec);
                sharedMpb.SetVector(DirWSId, dirVec);
                sharedMpb.SetVector(DeformParamsId, deformVec);
                sharedMpb.SetVector(SmearParamsId, smearVec);
                sharedMpb.SetColor(AccentColorId, accent);
                r.SetPropertyBlock(sharedMpb);
            }
        }

        private void ClearShaderProperties()
        {
            if (sharedMpb == null) return;
            for (int i = 0; i < boundRenderers.Count; i++)
            {
                Renderer r = boundRenderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(sharedMpb);
                sharedMpb.SetVector(DeformParamsId, Vector4.zero);
                sharedMpb.SetVector(SmearParamsId, Vector4.zero);
                r.SetPropertyBlock(sharedMpb);
            }
        }

        private void RefreshBoundRenderers(bool force)
        {
            Transform actorRoot = ResolveActorRoot();
            int childCount = actorRoot.childCount;
            if (!force && childCount == lastHierarchyChildCount && boundRenderers.Count > 0)
            {
                return;
            }
            lastHierarchyChildCount = childCount;
            boundRenderers.Clear();

            Renderer[] all = actorRoot.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Renderer r = all[i];
                if (ShouldApplyToRenderer(r))
                {
                    boundRenderers.Add(r);
                }
            }
        }

        public static bool ShouldApplyToRenderer(Renderer r)
        {
            if (r == null) return false;
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer || r is SpriteRenderer)
            {
                return false;
            }
            string n = r.gameObject.name;
            if (n.IndexOf("Shadow", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Hitbox", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Ring", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Telegraph", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return false;
            }
            Material mat = r.sharedMaterial;
            if (mat != null && mat.shader != null)
            {
                string sn = mat.shader.name;
                if (sn.IndexOf("Character Lit", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sn.IndexOf("Character Eyes", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return r is SkinnedMeshRenderer || r is MeshRenderer;
        }

        private static int GetActionPriority(MangaDeformActionKind kind)
        {
            return kind switch
            {
                MangaDeformActionKind.ProjectileCounterSpin => 6,
                MangaDeformActionKind.PowerfulImpact => 5,
                MangaDeformActionKind.DirectionalPerfectDodge => 4,
                MangaDeformActionKind.PunchAttack => 4,
                MangaDeformActionKind.AerialManeuver => 3,
                MangaDeformActionKind.KickAttack => 3,
                MangaDeformActionKind.NeutralPerfectDodge => 3,
                MangaDeformActionKind.NormalDodge => 2,
                _ => 1,
            };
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
                Transform actorRoot = ResolveActorRoot();
                rigController = actorRoot.GetComponent<CharacterRigController>();
                if (rigController == null) rigController = actorRoot.GetComponentInChildren<CharacterRigController>(true);
            }
        }

        private void Subscribe()
        {
            if (subscribed || locomotion == null) return;
            locomotion.OnPerfectDodgeConfirmed += HandlePerfectDodgeConfirmed;
            locomotion.OnAttackImpact += HandleAttackImpact;
            subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!subscribed || locomotion == null) return;
            locomotion.OnPerfectDodgeConfirmed -= HandlePerfectDodgeConfirmed;
            locomotion.OnAttackImpact -= HandleAttackImpact;
            subscribed = false;
        }

        private MangaMotionDeformConfig EnsureRuntimeFallbackConfig()
        {
            if (runtimeFallbackConfig == null)
            {
                runtimeFallbackConfig = ScriptableObject.CreateInstance<MangaMotionDeformConfig>();
                runtimeFallbackConfig.name = "RuntimeDefaultMangaMotionDeformConfig";
            }
            return runtimeFallbackConfig;
        }

        private static float EaseOutCubic(float t)
        {
            float c = 1f - Mathf.Clamp01(t);
            return 1f - c * c * c;
        }

        private static float Smoothstep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(1e-5f, edge1 - edge0));
            return t * t * (3f - 2f * t);
        }
    }
}
