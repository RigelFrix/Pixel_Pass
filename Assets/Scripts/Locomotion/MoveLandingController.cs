using EtherealStar.Character;
using UnityEngine;
using EtherealStar.CameraRig;
using EtherealStar.Diagnostics;
using EtherealStar.Vfx;

namespace EtherealStar.Locomotion
{
    /// <summary>
    /// 3-tier fall impact controller:
    /// - Normal: light cushion spring into grounded movement.
    /// - Medium: directional half-squat + mirror (MediumLand / MediumLandMirror) with brief slide.
    /// - Hard (high fall): directional momentum-carrying parkour roll (CharacterClipId.Roll) oriented along
    ///   Niko's fall momentum / movement input, carrying speed smoothly into stand-up recovery
    ///   (falls back to stationary HardLand only if Roll clip is unavailable).
    /// </summary>
    public sealed class MoveLandingController
    {
        private readonly CharacterLocomotionState state;
        private readonly CharacterLocomotionConfig cfg;
        private readonly CharacterAnimationLibrary library;
        private readonly PoseInertiaBridge poseInertia;
        private readonly CharacterStrideClock strideClock;

        public MoveLandingController(
            CharacterLocomotionState locoState,
            CharacterLocomotionConfig config,
            CharacterAnimationLibrary animLibrary,
            PoseInertiaBridge inertia,
            CharacterStrideClock clock)
        {
            state = locoState;
            cfg = config;
            library = animLibrary;
            poseInertia = inertia;
            strideClock = clock;
        }

        public bool IsActive => state.HardLanding || state.MediumLanding;

        public LandingTier Classify(float netDrop, float fallDist, float impactVy)
        {
            if (netDrop >= cfg.hardLandMinNetDrop &&
                fallDist >= cfg.hardLandMinFallDist &&
                impactVy >= cfg.hardLandMinImpactVy)
            {
                return LandingTier.Hard;
            }

            if (netDrop >= cfg.mediumLandMinNetDrop &&
                fallDist >= cfg.mediumLandMinFallDist &&
                impactVy >= cfg.mediumLandMinImpactVy)
            {
                return LandingTier.Medium;
            }

            return LandingTier.Normal;
        }

        /// <summary>
        /// Resolves the horizontal roll direction for a high-fall landing:
        /// follows actual airborne momentum (<paramref name="airVel"/>) blended with live directional
        /// intent (<paramref name="liveInput"/>), falling back to live input, last move direction, or facing yaw.
        /// </summary>
        public static Vector3 ResolveHighFallRollDirection(
            Vector3 airVel,
            Vector3 liveInput,
            Vector3 moveDir,
            float yawRad)
        {
            Vector3 flatAir = new(airVel.x, 0f, airVel.z);
            float airSpd = flatAir.magnitude;
            Vector3 flatIn = new(liveInput.x, 0f, liveInput.z);
            bool hasIn = flatIn.sqrMagnitude > 0.04f;

            if (airSpd >= 0.75f)
            {
                Vector3 airDir = flatAir / airSpd;
                if (hasIn)
                {
                    Vector3 inDir = flatIn.normalized;
                    // Carry fall momentum forward while allowing natural directional steering into the roll
                    Vector3 blended = Vector3.Slerp(airDir, inDir, 0.35f);
                    blended.y = 0f;
                    if (blended.sqrMagnitude > 1e-4f) return blended.normalized;
                }
                return airDir;
            }

            if (hasIn)
            {
                return flatIn.normalized;
            }

            Vector3 flatMove = new(moveDir.x, 0f, moveDir.z);
            if (flatMove.sqrMagnitude > 1e-4f)
            {
                return flatMove.normalized;
            }

            Vector3 facing = new(Mathf.Sin(yawRad), 0f, Mathf.Cos(yawRad));
            return facing.sqrMagnitude > 1e-4f ? facing.normalized : Vector3.forward;
        }

        public float CancelNorm()
        {
            if (state.MediumLanding && !state.HardLanding)
            {
                return Mathf.Clamp(library.mediumLandCancelFrame / (float)Mathf.Max(1, library.mediumLandLastFrame), 0.25f, 0.95f);
            }

            if (state.HardLanding && state.HardLandIsRoll)
            {
                return Mathf.Clamp(cfg.hardFallRollCancelNorm, 0.45f, 0.92f);
            }

            return Mathf.Clamp(library.hardLandCancelFrame / (float)Mathf.Max(1, library.hardLandLastFrame), 0.35f, 0.95f);
        }

        public bool CanCancel()
        {
            if (!IsActive) return true;
            if (state.MediumLanding && !state.HardLanding)
            {
                float norm = state.MediumLandDur > 1e-4f ? state.MediumLandTimer / state.MediumLandDur : 1f;
                return norm >= CancelNorm();
            }

            float hardNorm = state.HardLandDur > 1e-4f ? state.HardLandTimer / state.HardLandDur : 1f;
            return hardNorm >= CancelNorm();
        }

        public bool TryStartImpact(
            CharacterRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx footDust,
            float impactVy,
            float netDrop,
            float fallDist,
            Vector3 moveDir,
            float entrySpeed,
            int fromGait,
            bool mirror,
            Vector3 liveInput = default)
        {
            LandingTier tier = Classify(netDrop, fallDist, impactVy);
            state.LandingTier = tier;
            if (tier == LandingTier.Hard)
            {
                return StartHard(rig, root, cameraImpulse, footDust, impactVy, netDrop, fallDist, moveDir, entrySpeed, fromGait, liveInput);
            }
            if (tier == LandingTier.Medium)
            {
                return StartMedium(rig, root, cameraImpulse, footDust, impactVy, netDrop, fallDist, moveDir, entrySpeed, fromGait, mirror);
            }
            return false;
        }

        private bool StartMedium(
            CharacterRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx footDust,
            float impactVy,
            float netDrop,
            float fallDist,
            Vector3 moveDir,
            float entrySpeed,
            int fromGait,
            bool mirror)
        {
            bool useMirror = mirror && library.mediumLandMirror != null;
            CharacterClipId clipId = useMirror ? CharacterClipId.MediumLandMirror : CharacterClipId.MediumLand;
            if (library.GetClip(clipId) == null) return false;

            float clipDur = library.GetDuration(clipId, 0.7f);
            state.HardLanding = false;
            state.HardLandIsRoll = false;
            state.HardLandWeight = 0f;
            state.HardLandTimer = 0f;
            state.HardLandRollDist = 0f;

            state.MediumLanding = true;
            state.MediumLandTimer = 0f;
            state.MediumLandDur = clipDur / Mathf.Max(0.25f, cfg.mediumLandAnimScale);
            state.MediumLandWeight = 1f;
            state.MediumLandMirror = useMirror;
            state.LandingTier = LandingTier.Medium;

            ClearAirborneAndTransient(root);
            state.FallFromGait = fromGait;
            state.FallEntrySpeed = entrySpeed;

            Vector3 dir = moveDir.sqrMagnitude > 1e-5f ? moveDir : state.MoveDir;
            float slideDist = Mathf.Clamp((entrySpeed / Mathf.Max(1f, cfg.sprintSpeed)) * cfg.mediumLandSlideMax, 0f, cfg.mediumLandSlideMax);
            float slideSpan = Mathf.Max(0.08f, state.MediumLandDur * 0.35f);
            float initSlideVel = (2f * slideDist) / slideSpan;
            if (dir.sqrMagnitude > 1e-5f && slideDist > 0.01f)
            {
                Vector3 flat = new Vector3(dir.x, 0f, dir.z).normalized;
                state.MedLandSlideVel = flat * initSlideVel;
            }
            else
            {
                state.MedLandSlideVel = Vector3.zero;
            }

            ZeroLocomotionSpeeds(preserveRun: fromGait >= 1 && state.SprintIntentActive);

            float strength = Mathf.Clamp(Mathf.Max((impactVy - 8.5f) / 4.5f, (netDrop - 1.3f) / 1.8f), 0.65f, 1.25f);
            cameraImpulse?.AddVerticalImpact(cfg.mediumLandCameraPunch * strength);
            rig?.CloakPhysics?.AddCloakGust(cfg.mediumLandCloakGust * strength);
            if (footDust != null && root != null)
            {
                footDust.SpawnBurst(root.position, DustBurstKind.MediumLand, dir, strength);
            }

            poseInertia.CaptureLive(rig);
            poseInertia.Play("medland-in", cfg.mediumLandBlendIn);

            DevLog.Action("Landing", "MediumStart", $"vy={impactVy:F2} netDrop={netDrop:F2} fallDist={fallDist:F2} mirror={useMirror}");
            return true;
        }

        /// <summary>
        /// Exact ballistic time-to-impact (seconds) for an airborne character at height
        /// <paramref name="heightAboveFloor"/> with vertical velocity <paramref name="velY"/>
        /// under downward acceleration <paramref name="gravity"/>.
        /// </summary>
        public static float ComputeTimeToImpact(float heightAboveFloor, float velY, float gravity)
        {
            float h = Mathf.Max(0f, heightAboveFloor);
            if (h <= 1e-4f) return 0f;
            float g = Mathf.Max(1f, gravity);
            if (velY >= 0f)
            {
                float tUp = velY / g;
                float hPeak = h + 0.5f * velY * tUp;
                return tUp + Mathf.Sqrt((2f * hPeak) / g);
            }

            float vyDown = -velY;
            return (-vyDown + Mathf.Sqrt(vyDown * vyDown + 2f * g * h)) / g;
        }

        /// <summary>
        /// Clears all pending post-counterattack timed landing-roll state (on resolution, teleport, or traversal attach).
        /// </summary>
        public static void ClearCounterLandingState(CharacterLocomotionState s)
        {
            if (s == null) return;
            s.CounterLandingPending = false;
            s.CounterLandingWindowOpen = false;
            s.CounterLandingWindowProgress01 = 0f;
            s.CounterLandingRollPressed = false;
            s.CounterLandingPostGraceT = 0f;
            s.CounterLandingCarryVel = Vector3.zero;
            s.CounterLandingPeakY = 0f;
        }

        /// <summary>
        /// Updates the pre-touchdown timed landing-roll window while descending after an aerial counterattack.
        /// Keeps <see cref="CharacterLocomotionState.CounterLandingWindowOpen"/> strictly false until Niko is descending
        /// within <see cref="CharacterLocomotionConfig.counterLandRollPreWindowSec"/> of touchdown so early presses never register.
        /// </summary>
        public static void UpdateCounterLandingPreWindow(CharacterLocomotionState s, CharacterLocomotionConfig config, float rootY, float floorY)
        {
            if (s == null || config == null) return;
            if (!s.CounterLandingPending || s.CounterLandingRollPressed || s.HardLanding)
            {
                if (!s.HardLanding)
                {
                    s.CounterLandingWindowOpen = false;
                    s.CounterLandingWindowProgress01 = 0f;
                }
                return;
            }

            float preWin = Mathf.Max(0.05f, config.counterLandRollPreWindowSec);
            float height = Mathf.Max(0f, rootY - floorY);
            if (s.VelY <= -0.25f)
            {
                float tti = ComputeTimeToImpact(height, s.VelY, config.fallGravity);
                if (tti <= preWin)
                {
                    s.CounterLandingWindowOpen = true;
                    s.CounterLandingWindowProgress01 = Mathf.Clamp01(1f - (tti / preWin));
                    return;
                }
            }

            s.CounterLandingWindowOpen = false;
            s.CounterLandingWindowProgress01 = 0f;
        }

        /// <summary>
        /// Processes a landing-roll press (Shift, Space, or Roll key) during an active post-counterattack landing sequence.
        /// Accepts ONLY inside the pre-touchdown descent window or the brief post-touchdown impact grace window;
        /// early or late presses return false and never arm or queue a roll.
        /// </summary>
        public bool TryAcceptCounterLandingRollInput(
            CharacterRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx footDust,
            Vector3 liveInput,
            string inputSource = "Roll")
        {
            if (!state.CounterLandingPending) return false;
            string keyTag = string.IsNullOrEmpty(inputSource) ? "Roll" : inputSource;

            // 1. Pre-touchdown descending timing window: arm roll to fire cleanly on floor contact
            if (!state.HardLanding && state.CounterLandingWindowOpen && !state.CounterLandingRollPressed)
            {
                state.CounterLandingRollPressed = true;
                state.CounterLandingWindowOpen = false;
                DevLog.Action("Counter", "CounterLandRollArmed", $"key={keyTag} progress={state.CounterLandingWindowProgress01:F2}");
                return true;
            }

            // 2. Post-touchdown ukemi grace window: convert initial HardLand crouch impact into directional roll
            if (state.HardLanding && !state.HardLandIsRoll && state.CounterLandingPostGraceT > 0f && library.GetClip(CharacterClipId.Roll) != null)
            {
                Vector3 carryVel = state.CounterLandingCarryVel;
                float carrySpd = new Vector2(carryVel.x, carryVel.z).magnitude;
                ClearCounterLandingState(state);
                bool started = StartHardRollInternal(
                    rig,
                    root,
                    cameraImpulse,
                    footDust,
                    impactVy: Mathf.Max(cfg.hardLandMinImpactVy + 1.5f, 13.5f),
                    netDrop: Mathf.Max(cfg.hardLandMinNetDrop + 0.5f, 3.0f),
                    fallDist: Mathf.Max(cfg.hardLandMinFallDist + 0.5f, 3.2f),
                    arrivalAirVel: carryVel,
                    moveDir: carrySpd > 0.25f ? new Vector3(carryVel.x, 0f, carryVel.z).normalized : state.MoveDir,
                    arrivalSpeed: Mathf.Max(carrySpd, state.FallEntrySpeed),
                    fromGait: state.ShiftHeld ? 1 : 0,
                    liveInput: liveInput,
                    logActionName: "CounterLandRollTechConverted",
                    isPostImpactConversion: true);
                if (started)
                {
                    DevLog.Action("Counter", "CounterLandRollTechKey", $"key={keyTag}");
                }
                return started;
            }

            DevLog.Info("Counter", $"CounterLandRollIgnored key={keyTag} reason={(state.HardLanding ? "late" : "early")} velY={state.VelY:F1} grace={state.CounterLandingPostGraceT:F3}s");
            return false;
        }

        /// <summary>
        /// Resolves touchdown after an Aerial Perfect Counterattack (both successful throw and missed grip slip):
        /// - If the player timed the roll button during the pre-touchdown window -> immediate Directional Landing Roll
        ///   carrying Niko's remaining aerial momentum into recovery.
        /// - Otherwise -> stationary Hard Landing with a brief post-touchdown ukemi grace window before locking in.
        /// </summary>
        public bool StartCounterLanding(
            CharacterRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx footDust,
            float impactVy,
            Vector3 carryVel,
            Vector3 liveInput)
        {
            bool timedRollHit = state.CounterLandingRollPressed;
            float peakDrop = root != null ? Mathf.Max(0f, state.CounterLandingPeakY - root.position.y) : 3.0f;
            float effImpactVy = Mathf.Max(impactVy, cfg.hardLandMinImpactVy + 1.0f);
            float effDrop = Mathf.Max(peakDrop, cfg.hardLandMinNetDrop + 0.4f);
            float carrySpd = new Vector2(carryVel.x, carryVel.z).magnitude;
            Vector3 carryDir = carrySpd > 0.25f ? new Vector3(carryVel.x, 0f, carryVel.z).normalized : state.MoveDir;

            if (timedRollHit && library.GetClip(CharacterClipId.Roll) != null)
            {
                ClearCounterLandingState(state);
                return StartHardRollInternal(
                    rig,
                    root,
                    cameraImpulse,
                    footDust,
                    effImpactVy,
                    effDrop,
                    effDrop,
                    carryVel,
                    carryDir,
                    Mathf.Max(carrySpd, state.FallEntrySpeed),
                    state.ShiftHeld ? 1 : 0,
                    liveInput,
                    logActionName: "CounterLandRollStart");
            }

            // Player has not hit Roll yet: start stationary Hard Landing and open brief post-touchdown grace window
            bool startedHard = StartHardStationaryInternal(
                rig,
                root,
                cameraImpulse,
                footDust,
                effImpactVy,
                effDrop,
                effDrop,
                carryDir,
                logActionName: "CounterHardLandStart");

            float postGrace = Mathf.Max(0f, cfg.counterLandRollPostWindowSec);
            state.CounterLandingRollPressed = false;
            state.CounterLandingPostGraceT = postGrace;
            state.CounterLandingPending = startedHard && postGrace > 1e-4f;
            state.CounterLandingWindowOpen = state.CounterLandingPending;
            state.CounterLandingWindowProgress01 = state.CounterLandingPending ? 1f : 0f;
            state.CounterLandingCarryVel = carryVel;
            return startedHard;
        }

        private bool StartHard(
            CharacterRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx footDust,
            float impactVy,
            float netDrop,
            float fallDist,
            Vector3 moveDir,
            float entrySpeed,
            int fromGait,
            Vector3 liveInput)
        {
            bool useRoll = library.GetClip(CharacterClipId.Roll) != null;
            if (!useRoll && library.GetClip(CharacterClipId.HardLand) == null) return false;

            // Capture actual airborne momentum BEFORE ClearAirborneAndTransient zeroes AirVel!
            Vector3 arrivalAirVel = state.AirVel;
            float arrivalAirSpeed = new Vector2(arrivalAirVel.x, arrivalAirVel.z).magnitude;
            float arrivalSpeed = Mathf.Max(entrySpeed, arrivalAirSpeed, state.SpeedMeter);

            if (useRoll)
            {
                return StartHardRollInternal(
                    rig,
                    root,
                    cameraImpulse,
                    footDust,
                    impactVy,
                    netDrop,
                    fallDist,
                    arrivalAirVel,
                    moveDir,
                    arrivalSpeed,
                    fromGait,
                    liveInput,
                    logActionName: "HardRollStart");
            }

            return StartHardStationaryInternal(
                rig,
                root,
                cameraImpulse,
                footDust,
                impactVy,
                netDrop,
                fallDist,
                moveDir,
                logActionName: "HardStart");
        }

        private bool StartHardRollInternal(
            CharacterRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx footDust,
            float impactVy,
            float netDrop,
            float fallDist,
            Vector3 arrivalAirVel,
            Vector3 moveDir,
            float arrivalSpeed,
            int fromGait,
            Vector3 liveInput,
            string logActionName,
            bool isPostImpactConversion = false)
        {
            if (library.GetClip(CharacterClipId.Roll) == null) return false;

            state.MediumLanding = false;
            state.MediumLandWeight = 0f;
            state.MediumLandTimer = 0f;
            state.MedLandSlideVel = Vector3.zero;

            state.HardLanding = true;
            state.HardLandIsRoll = true;
            state.HardLandTimer = 0f;
            state.HardLandWeight = 1f;
            state.LandingTier = LandingTier.Hard;

            Vector3 rollDir = ResolveHighFallRollDirection(arrivalAirVel, liveInput, moveDir, state.YawRad);
            float rollYaw = Mathf.Atan2(rollDir.x, rollDir.z);

            // Capture live mid-fall/impact pose BEFORE orienting root into the directional roll so PoseInertia
            // transitions smoothly into the forward shoulder tuck with zero visual pop!
            poseInertia.CaptureLive(rig);

            float clipDur = library.GetDuration(CharacterClipId.Roll, 1.1667f);
            float rollDur = clipDur / Mathf.Max(0.5f, cfg.hardFallRollAnimScale);
            float impactBoost = Mathf.Clamp((impactVy - cfg.hardLandMinImpactVy) * 0.25f + 1.85f, 1.85f, 3.60f);
            float effectiveSpeed = Mathf.Max(arrivalSpeed, cfg.jogSpeed * 0.95f) + impactBoost;
            float rollDist = Mathf.Clamp(
                effectiveSpeed * rollDur * 0.68f * cfg.rollDistScale,
                cfg.hardFallRollMinDist,
                cfg.hardFallRollMaxDist);

            ClearAirborneAndTransient(root);
            state.FallFromGait = fromGait;
            state.FallEntrySpeed = arrivalSpeed;
            state.HardLandDur = rollDur;
            state.HardLandRollDir = rollDir;
            state.HardLandRollDist = rollDist;
            state.YawRad = rollYaw;
            state.MoveDir = rollDir;
            if (root != null)
            {
                root.rotation = Quaternion.Euler(0f, rollYaw * Mathf.Rad2Deg, 0f);
            }

            // Preserve sprint/run readiness so carrying out of the roll feels seamless
            ZeroLocomotionSpeeds(preserveRun: fromGait >= 1 && state.SprintIntentActive);
            state.SpeedMeter = rollDist / Mathf.Max(0.15f, rollDur);
            state.Walk = 1f;
            state.Pace = 1f;

            float strength = Mathf.Clamp(Mathf.Max((impactVy - 10.5f) / 5.5f, (netDrop - 1.8f) / 3.2f), 0.75f, 1.45f);
            if (isPostImpactConversion)
            {
                // Initial HardLand touchdown already fired impact punch/dust; use a lighter roll-out kick and smooth crouch->roll blend.
                cameraImpulse?.AddVerticalImpact(cfg.hardLandCameraPunch * 0.28f * strength);
                rig?.CloakPhysics?.AddCloakGust(cfg.hardLandCloakGust * 0.55f * strength);
                if (footDust != null && root != null)
                {
                    footDust.SpawnBurst(root.position, DustBurstKind.Takeoff, -rollDir, 0.85f);
                }
                poseInertia.Play("hardland-in", Mathf.Max(0.075f, cfg.hardLandBlendIn));
            }
            else
            {
                cameraImpulse?.AddVerticalImpact(cfg.hardLandCameraPunch * 0.72f * strength);
                rig?.CloakPhysics?.AddCloakGust(cfg.hardLandCloakGust * strength);
                if (footDust != null && root != null)
                {
                    footDust.SpawnBurst(root.position, DustBurstKind.HardLand, -rollDir, strength);
                }
                poseInertia.Play("hardland-in", cfg.hardLandBlendIn);
            }

            DevLog.Action("Landing", logActionName,
                $"vy={impactVy:F2} netDrop={netDrop:F2} fallDist={fallDist:F2} dir=({rollDir.x:F2},{rollDir.z:F2}) dist={rollDist:F2}m arrSpd={arrivalSpeed:F1} dur={rollDur:F3}s");
            return true;
        }

        private bool StartHardStationaryInternal(
            CharacterRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx footDust,
            float impactVy,
            float netDrop,
            float fallDist,
            Vector3 moveDir,
            string logActionName)
        {
            if (library.GetClip(CharacterClipId.HardLand) == null) return false;

            state.MediumLanding = false;
            state.MediumLandWeight = 0f;
            state.MediumLandTimer = 0f;
            state.MedLandSlideVel = Vector3.zero;

            state.HardLanding = true;
            state.HardLandIsRoll = false;
            state.HardLandTimer = 0f;
            state.HardLandWeight = 1f;
            state.LandingTier = LandingTier.Hard;

            float hardClipDur = library.GetDuration(CharacterClipId.HardLand, 1.2333f);
            state.HardLandDur = hardClipDur / Mathf.Max(0.25f, cfg.hardLandAnimScale);
            state.HardLandRollDist = 0f;

            ClearAirborneAndTransient(root);
            ZeroLocomotionSpeeds(preserveRun: false);

            float hardStrength = Mathf.Clamp(Mathf.Max((impactVy - 10.5f) / 5.5f, (netDrop - 1.8f) / 3.2f), 0.8f, 1.5f);
            cameraImpulse?.AddVerticalImpact(cfg.hardLandCameraPunch * hardStrength);
            rig?.CloakPhysics?.AddCloakGust(cfg.hardLandCloakGust * hardStrength);
            if (footDust != null && root != null)
            {
                Vector3 dir = moveDir.sqrMagnitude > 1e-5f ? moveDir : state.MoveDir;
                footDust.SpawnBurst(root.position, DustBurstKind.HardLand, dir, hardStrength);
            }

            poseInertia.CaptureLive(rig);
            poseInertia.Play("hardland-in", cfg.hardLandBlendIn);

            DevLog.Action("Landing", logActionName, $"vy={impactVy:F2} netDrop={netDrop:F2} fallDist={fallDist:F2} strength={hardStrength:F2}");
            return true;
        }

        public void CancelToMove(CharacterRigController rig, Vector3 liveInput)
        {
            if (!IsActive) return;
            bool wasMedium = state.MediumLanding && !state.HardLanding;
            bool wasHardRoll = state.HardLanding && state.HardLandIsRoll;
            float exitCarrySpeed = wasHardRoll ? state.SpeedMeter : 0f;
            bool hasInput = liveInput.sqrMagnitude > 0.0001f;

            state.HardLanding = false;
            state.HardLandIsRoll = false;
            state.HardLandWeight = 0f;
            state.HardLandTimer = 0f;
            state.HardLandRollDist = 0f;
            state.MediumLanding = false;
            state.MediumLandWeight = 0f;
            state.MediumLandTimer = 0f;
            state.MedLandSlideVel = Vector3.zero;

            poseInertia.CaptureLive(rig);
            if ((wasMedium || wasHardRoll) && hasInput && state.SprintIntentActive)
            {
                state.GaitLevel = Mathf.Max(state.GaitLevel, 1f);
                state.GaitTier = LocomotionGaitTier.Run;
                state.GaitMix = 0.5f;
                state.SpeedMeter = Mathf.Max(state.SpeedMeter, exitCarrySpeed, cfg.jogSpeed * 1.15f);
                float p = poseInertia.MatchClipPhase(library, CharacterClipId.Run, poseInertia.SnapshotQuats);
                strideClock.SyncStridesFrom(LocomotionGaitTier.Run, p);
            }
            else if (wasHardRoll && hasInput)
            {
                state.SpeedMeter = Mathf.Max(state.SpeedMeter, Mathf.Min(exitCarrySpeed, cfg.jogSpeed * 1.10f), cfg.jogSpeed * 0.90f);
                float p = poseInertia.MatchClipPhase(library, CharacterClipId.Jog, poseInertia.SnapshotQuats);
                strideClock.SyncStridesFrom(LocomotionGaitTier.Jog, p);
            }
            else
            {
                float p = poseInertia.MatchClipPhase(library, CharacterClipId.Jog, poseInertia.SnapshotQuats);
                strideClock.SyncStridesFrom(LocomotionGaitTier.Jog, p);
            }

            poseInertia.Play(wasMedium ? "medland-out" : "hardland-out", 0.12f);
        }

        public Vector3 StepHorizontalDelta(CharacterRigController rig, float dt, Vector3 liveInput, out bool stillActive)
        {
            stillActive = false;
            if (!IsActive) return Vector3.zero;

            bool isMedium = state.MediumLanding && !state.HardLanding;
            bool hasInput = liveInput.sqrMagnitude > 0.0001f;

            if (isMedium)
            {
                state.MediumLandTimer += dt;
                float norm = Mathf.Clamp01(state.MediumLandTimer / Mathf.Max(1e-4f, state.MediumLandDur));
                state.MediumLandWeight = 1f;
                state.Walk = 0f;
                state.Pace = 0f;

                Vector3 delta = Vector3.zero;
                if (norm < 0.35f && state.MedLandSlideVel.sqrMagnitude > 0.0004f)
                {
                    delta = state.MedLandSlideVel * dt;
                    state.MedLandSlideVel *= Mathf.Exp(-12f * dt);
                    state.SpeedMeter = dt > 1e-5f ? new Vector2(delta.x, delta.z).magnitude / dt : 0f;
                }
                else
                {
                    state.MedLandSlideVel = Vector3.zero;
                    state.SpeedMeter = 0f;
                }

                if (hasInput && norm >= CancelNorm())
                {
                    CancelToMove(rig, liveInput);
                    return delta;
                }

                if (norm < 1f)
                {
                    stillActive = true;
                    return delta;
                }

                CharacterClipId ended = state.MediumLandMirror ? CharacterClipId.MediumLandMirror : CharacterClipId.MediumLand;
                state.MediumLanding = false;
                state.MediumLandWeight = 0f;
                state.MediumLandTimer = 0f;
                state.MedLandSlideVel = Vector3.zero;
                ZeroLocomotionSpeeds(preserveRun: false);
                if (poseInertia.CaptureClipEnd(library, ended))
                {
                    poseInertia.Play("medland-out", cfg.mediumLandBlendOut);
                }
                DevLog.Action("Landing", "MediumEnd", "");
                return delta;
            }

            // Directional High-Fall Roll (carries fall momentum forward into stand-up recovery!)
            if (state.HardLandIsRoll)
            {
                float dur = Mathf.Max(1e-4f, state.HardLandDur);
                float prevNorm = Mathf.Clamp01(state.HardLandTimer / dur);
                state.HardLandTimer += dt;
                float hNorm = Mathf.Clamp01(state.HardLandTimer / dur);
                state.HardLandWeight = 1f;

                // Subtle directional steering during stand-up phase (norm >= 0.60) so recovery flows into WASD
                if (hasInput && hNorm >= 0.60f)
                {
                    Vector3 flatIn = new(liveInput.x, 0f, liveInput.z);
                    if (flatIn.sqrMagnitude > 0.04f)
                    {
                        float curYaw = Mathf.Atan2(state.HardLandRollDir.x, state.HardLandRollDir.z);
                        float wishYaw = Mathf.Atan2(flatIn.x, flatIn.z);
                        float diff = CharacterLocomotionState.WrapYawRad(wishYaw - curYaw);
                        float nextYaw = CharacterLocomotionState.WrapYawRad(curYaw + Mathf.Clamp(diff, -4.5f * dt, 4.5f * dt));
                        state.YawRad = nextYaw;
                        state.HardLandRollDir = new Vector3(Mathf.Sin(nextYaw), 0f, Mathf.Cos(nextYaw)).normalized;
                    }
                }

                float prevProg = EvalHardFallRollTravel01(prevNorm);
                float curProg = EvalHardFallRollTravel01(hNorm);
                float along = (curProg - prevProg) * state.HardLandRollDist;
                Vector3 rollDelta = state.HardLandRollDir * along;

                float span = (hNorm - prevNorm) * dur;
                float liveSpeed = span > 1e-5f ? Mathf.Abs(along) / span : 0f;
                state.SpeedMeter = liveSpeed;
                state.MoveDir = state.HardLandRollDir;
                state.Walk = 1f;
                state.Pace = 1f;
                state.Sprint = Mathf.Clamp01((liveSpeed - cfg.jogSpeed) / Mathf.Max(0.001f, cfg.sprintSpeed - cfg.jogSpeed));
                state.SprintMul = Mathf.Max(1f, liveSpeed / Mathf.Max(0.5f, cfg.jogSpeed));

                if (hasInput && hNorm >= CancelNorm())
                {
                    CancelToMove(rig, liveInput);
                    return rollDelta;
                }

                if (hNorm < 1f)
                {
                    stillActive = true;
                    return rollDelta;
                }

                state.HardLanding = false;
                state.HardLandIsRoll = false;
                state.HardLandWeight = 0f;
                state.HardLandTimer = 0f;
                state.HardLandRollDist = 0f;
                ZeroLocomotionSpeeds(preserveRun: false);
                if (poseInertia.CaptureClipEnd(library, CharacterClipId.Roll))
                {
                    poseInertia.Play("hardland-out", cfg.hardLandBlendOut);
                }
                DevLog.Action("Landing", "HardRollEnd", $"dir=({state.HardLandRollDir.x:F2},{state.HardLandRollDir.z:F2})");
                return rollDelta;
            }

            // Stationary HardLand (including missed post-counterattack roll landing!)
            if (state.CounterLandingPostGraceT > 0f)
            {
                state.CounterLandingPostGraceT = Mathf.Max(0f, state.CounterLandingPostGraceT - dt);
                if (state.CounterLandingPostGraceT > 0f)
                {
                    float graceMax = Mathf.Max(1e-4f, cfg.counterLandRollPostWindowSec);
                    state.CounterLandingWindowOpen = true;
                    state.CounterLandingWindowProgress01 = Mathf.Clamp01(state.CounterLandingPostGraceT / graceMax);
                }
                else
                {
                    ClearCounterLandingState(state);
                    DevLog.Info("Counter", "CounterLandRollMissed locked=HardLand");
                }
            }

            state.HardLandTimer += dt;
            float fallbackNorm = Mathf.Clamp01(state.HardLandTimer / Mathf.Max(1e-4f, state.HardLandDur));
            state.HardLandWeight = 1f;
            state.Walk = 0f;
            state.Pace = 0f;

            if (hasInput && fallbackNorm >= CancelNorm())
            {
                ClearCounterLandingState(state);
                CancelToMove(rig, liveInput);
                return Vector3.zero;
            }

            if (fallbackNorm < 1f)
            {
                stillActive = true;
                return Vector3.zero;
            }

            ClearCounterLandingState(state);
            state.HardLanding = false;
            state.HardLandIsRoll = false;
            state.HardLandWeight = 0f;
            state.HardLandTimer = 0f;
            ZeroLocomotionSpeeds(preserveRun: false);
            if (poseInertia.CaptureClipEnd(library, CharacterClipId.HardLand))
            {
                poseInertia.Play("hardland-out", cfg.hardLandBlendOut);
            }
            DevLog.Action("Landing", "HardEnd", "");
            return Vector3.zero;
        }

        private static float EvalHardFallRollTravel01(float norm)
        {
            // Front-loaded momentum curve: carries full fall speed into the shoulder dive (0..0.82)
            // and smoothly decelerates onto the feet during the final stand-up frames (0.82..1.0).
            float u = Mathf.Clamp01(norm / 0.82f);
            return 1f - Mathf.Pow(1f - u, 1.75f);
        }

        private void ClearAirborneAndTransient(Transform root)
        {
            state.Jumping = false;
            state.JumpWeight = 0f;
            state.JumpLift = 0f;
            state.JumpAirborne = false;
            state.JumpFalling = false;
            state.JumpLanded = false;
            state.JumpTouchSpeed = 0f;
            state.JumpAirBraked = false;
            state.JumpNoInputAirT = 0f;
            state.LandCushion = 0f;
            state.LandCushionVel = 0f;
            state.Falling = false;
            state.FallTimer = 0f;
            state.FallWeight = 0f;
            state.Airborne = false;
            state.VelY = 0f;
            state.AirVel = Vector3.zero;
            if (root != null)
            {
                state.FallStartY = root.position.y;
                state.FallPeakY = root.position.y;
            }
            state.Stopping = false;
            state.StopWeight = 0f;
            state.StopTimer = 0f;
            state.Turning180 = false;
            state.Turn180Weight = 0f;
            state.Rolling = false;
            state.RollWeight = 0f;
            state.Bank = 0f;
            state.ChestTwist = 0f;
            state.PathOmega = 0f;
        }

        private void ZeroLocomotionSpeeds(bool preserveRun)
        {
            state.SpeedMeter = 0f;
            state.Walk = 0f;
            state.Pace = 0f;
            state.Sprint = 0f;
            state.SprintMul = 1f;
            state.WasSprinting = false;
            if (!preserveRun)
            {
                state.DodgeDriveSprintActive = false;
                state.GaitLevel = 0f;
                state.GaitTier = LocomotionGaitTier.Jog;
                state.GaitSprint = false;
                state.GaitEvolved = false;
                state.GaitMix = 0f;
                state.RunEvolveT = 0f;
            }
        }
    }
}
