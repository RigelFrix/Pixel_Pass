using UnityEngine;

namespace EtherealStar.Locomotion
{
    /// <summary>
    /// Native ScriptableObject holding all verified RigelFrix.github.io locomotion tuning
    /// constants (loco/loco-config.js) so developers can inspect and tune movement feel
    /// directly in the Unity Inspector.
    /// </summary>
    [CreateAssetMenu(fileName = "DefaultCharacterLocomotionConfig", menuName = "Ethereal Star/Locomotion/Locomotion Config")]
    public sealed class CharacterLocomotionConfig : ScriptableObject
    {
        [Header("Gait Ladder (world-loco.js / loco-config.js)")]
        [Min(0.5f)] public float jogSpeed = 4.6f;
        [Min(0.5f)] public float runSpeed = 8.5f;
        [Min(0.5f)] public float sprintSpeed = 10.5f;
        public float stopThreshold = 5.5f;
        public float sprintEvolveTime = 0.65f;
        public float runAccel = 3.6f;
        public float sprintAccel = 6.2f;
        public float runGaitEnterOffset = 0.55f;
        public float jogAnimScale = 1.15f;
        public float runAnimScale = 1.20f;
        public float sprintAnimScale = 1.12f;
        [Tooltip("Additional exaggerated forward torso lean (degrees) when fully evolved into Sprint for orthographic readability.")]
        [Range(0f, 35f)] public float evolvedSprintLeanDeg = 18.0f;
        [Tooltip("Additional pelvis drop (meters) when grounded in Evolved Sprint so Niko runs visibly lower and leaner.")]
        [Range(0f, 0.20f)] public float evolvedSprintHipDrop = 0.08f;
        [Tooltip("Fraction of evolved forward lean countered by Neck/Head pitch so Niko keeps looking straight ahead.")]
        [Range(0f, 1f)] public float evolvedSprintHeadCounterPitchRatio = 0.78f;
        public float stopSkidFactor = 0.48f;
        public float turn180SpeedMin = 6.0f;

        [Header("Lock-On Strafe Movement (Targeted Mode — No Evolved Sprint)")]
        [Tooltip("Forward jog speed (m/s) while locked onto a target (distinct from free-roam jogSpeed).")]
        [Min(0.5f)] public float lockJogSpeed = 3.85f;
        [Tooltip("Forward run speed (m/s) while holding Shift in lock-on mode (capped below free-roam run/evolved sprint).")]
        [Min(0.5f)] public float lockRunSpeed = 6.6f;
        [Tooltip("Speed multiplier when strafing purely sideways (left/right) relative to the locked target.")]
        [Range(0.5f, 1.15f)] public float lockSideSpeedMul = 0.94f;
        [Tooltip("Speed multiplier when moving directly backward away from the locked target.")]
        [Range(0.45f, 1.05f)] public float lockBackSpeedMul = 0.84f;
        [Tooltip("Acceleration rate into lock-on Run when holding Shift.")]
        [Min(0.5f)] public float lockRunAccel = 5.2f;
        [Tooltip("Deceleration rate when slowing down in lock-on mode (releasing Shift, backpedaling, or clamping from free-roam sprint).")]
        [Min(0.5f)] public float lockDecel = 7.5f;

        [Header("Lock-On Defensive Suite: Perfect Dodge, Block & Acrobatic Step (Key.F)")]
        [Tooltip("Playback scale for DodgeDuck/DodgeLimbo clips (1.0 preserves authored 60fps 0.6833s timing).")]
        [Range(0.75f, 1.35f)] public float dodgeAnimScale = 1.0f;
        [Tooltip("Entry pose-inertia blend duration (seconds) so Niko snaps low immediately on F click.")]
        [Range(0.01f, 0.12f)] public float dodgeBlendIn = 0.045f;
        [Tooltip("Exit pose-inertia blend duration (seconds) returning into lock-on idle or strafe.")]
        [Range(0.04f, 0.22f)] public float dodgeBlendOut = 0.11f;
        [Tooltip("Smooth S-curve pose-inertia blend duration (seconds) transitioning from a directionless Perfect Dodge into a directional roll on WASD input.")]
        [Range(0.06f, 0.22f)] public float dodgeToRollBlendIn = 0.13f;
        [Tooltip("Normalized Niko_Roll entry offset when flowing out of a low directionless Perfect Dodge crouch/limbo so hips stay low into the shoulder tuck.")]
        [Range(0.0f, 0.16f)] public float dodgeToRollStartNorm = 0.08f;
        [Tooltip("Normalized roll progress span over which root yaw smoothly pivots from the dodge facing into the newly requested WASD roll direction.")]
        [Range(0.08f, 0.35f)] public float dodgeToRollYawTurnSpan = 0.22f;
        [Tooltip("Normalized clip progress after which movement or a chained second Perfect Dodge can cancel recovery.")]
        [Range(0.45f, 0.90f)] public float dodgeCancelNorm = 0.60f;
        [Tooltip("Normalized clip progress during which Niko is invulnerable to the dodged enemy strike.")]
        [Range(0.45f, 0.95f)] public float dodgeInvulnNorm = 0.72f;
        [Tooltip("Maximum horizontal distance (m) from a swinging boss within which its incoming hand opens the Perfect Dodge window.")]
        [Min(2.0f)] public float dodgeThreatRange = 4.9f;
        [Tooltip("Scale applied to authored lateral slip root motion during the duck-lunge.")]
        [Range(0.25f, 1.50f)] public float dodgeRootScale = 1.0f;
        [Tooltip("Distance multiplier on the authored ~2.55 m ground-skid travel during a Directional Perfect Skid-Dodge (WASD + F during incoming swing).")]
        [Range(0.50f, 1.50f)] public float dodgeSkidDistScale = 1.0f;
        [Tooltip("Distance multiplier on the authored ~3.33 m Goku-style Handstand-Dive Flip travel during a Directional Perfect Macaco Dodge (WASD + F during incoming swing).")]
        [Range(0.50f, 1.50f)] public float dodgeMacacoDistScale = 1.0f;

        [Tooltip("Playback scale for stylized Center Block when pressing neutral F outside the Perfect Dodge window.")]
        [Range(0.75f, 1.35f)] public float blockAnimScale = 1.0f;
        [Tooltip("Entry pose-inertia blend duration (seconds) snapping forearms up into guard.")]
        [Range(0.01f, 0.12f)] public float blockBlendIn = 0.045f;
        [Tooltip("Exit pose-inertia blend duration (seconds) returning from block to lock-on stance.")]
        [Range(0.04f, 0.22f)] public float blockBlendOut = 0.11f;
        [Tooltip("Normalized clip progress during which Niko actively guards and absorbs incoming strikes.")]
        [Range(0.45f, 0.95f)] public float blockActiveNorm = 0.72f;
        [Tooltip("Normalized clip progress after which movement or a follow-up F input can cancel block recovery.")]
        [Range(0.40f, 0.90f)] public float blockCancelNorm = 0.56f;

        [Tooltip("Playback scale for Acrobatic Directional Big-Step (Flair frames 11..26) on directional + F (e.g. S+F backstep).")]
        [Range(0.75f, 1.35f)] public float dodgeStepAnimScale = 1.0f;
        [Tooltip("Entry pose-inertia blend duration (seconds) launching into the acrobatic step.")]
        [Range(0.01f, 0.12f)] public float dodgeStepBlendIn = 0.04f;
        [Tooltip("Exit pose-inertia blend duration (seconds) settling back into lock-on stance.")]
        [Range(0.04f, 0.22f)] public float dodgeStepBlendOut = 0.12f;
        [Tooltip("Distance multiplier on the authored ~2.87 m Flair big-step root travel.")]
        [Range(0.50f, 1.50f)] public float dodgeStepDistScale = 1.0f;
        [Tooltip("Normalized clip start of airborne evade i-frames during the directional big-step.")]
        [Range(0.0f, 0.30f)] public float dodgeStepInvulnStart = 0.06f;
        [Tooltip("Normalized clip end of airborne evade i-frames during the directional big-step.")]
        [Range(0.35f, 0.85f)] public float dodgeStepInvulnEnd = 0.65f;
        [Tooltip("Normalized clip progress after which movement or another F action can cancel step recovery.")]
        [Range(0.50f, 0.92f)] public float dodgeStepCancelNorm = 0.68f;
        [Tooltip("Minimum camera-relative directional stick/WASD magnitude with F to trigger Directional Big-Step instead of neutral Dodge/Block.")]
        [Range(0.10f, 0.55f)] public float dodgeStepInputDeadzone = 0.25f;
        [Tooltip("Mini cooldown (seconds) after a directional step lands before another directional step (A/D/S/W + F) can trigger. Neutral Perfect Dodge and Center Block stay immediately available.")]
        [Range(0.0f, 1.50f)] public float dodgeStepCooldown = 0.42f;
        [Tooltip("Total duration (seconds) of the Perfect Dodge Follow-Up opening meter after landing a Perfect Dodge; any follow-up action can be triggered until this meter drains.")]
        [Range(0.30f, 3.00f)] public float perfectDodgeFollowUpWindow = 1.45f;

        [Header("Directional Step-Dodge (Sekiro Profile — Non-Destructive Toggle)")]
        [Tooltip("When true, standard directional dodge (SHIFT + WASD outside Perfect Dodge / Dodge Drive) and lock-on directional Space route into Sekiro-inspired 60fps directional step-dodges instead of DodgeRoll. Toggle false to restore directional DodgeRoll cleanly.")]
        public bool useDirectionalStepDodge = true;
        [Tooltip("Forward directional step-dodge horizontal travel distance (meters, ~3.50 m by f36 / 0.60s; scaled by stance groundDodgeDistanceMultiplier).")]
        [Range(1.5f, 5.5f)] public float stepDodgeForwardDist = 3.70f;
        [Tooltip("Lateral (Left/Right) directional step-dodge horizontal travel distance (meters, ~3.50 m by f36 / 0.60s; scaled by stance groundDodgeDistanceMultiplier).")]
        [Range(1.5f, 5.5f)] public float stepDodgeSideDist = 3.70f;
        [Tooltip("Backward directional step-dodge horizontal travel distance (meters, ~3.45 m by f36 / 0.60s; scaled by stance groundDodgeDistanceMultiplier).")]
        [Range(1.5f, 5.5f)] public float stepDodgeBackDist = 3.65f;
        [Tooltip("Entry pose-inertia blend duration (seconds) launching into a directional step-dodge.")]
        [Range(0.01f, 0.12f)] public float stepDodgeBlendIn = 0.045f;
        [Tooltip("Exit pose-inertia blend duration (seconds) settling back into idle/strafe/run.")]
        [Range(0.04f, 0.22f)] public float stepDodgeBlendOut = 0.11f;
        [Tooltip("Normalized clip end of active evade i-frames for Forward step-dodge (18/56 = 0.321 -> 0.300s @ 60fps, matching Sekiro c0000 forward step).")]
        [Range(0.10f, 0.70f)] public float stepDodgeForwardInvulnNorm = 0.321f;
        [Tooltip("Normalized clip end of active evade i-frames for Side and Back step-dodges (12/56 = 0.214 -> 0.200s @ 60fps, matching Sekiro c0000 side/back step).")]
        [Range(0.10f, 0.60f)] public float stepDodgeSideBackInvulnNorm = 0.214f;
        [Tooltip("Normalized clip progress after which Parry/Deflect can cancel a directional step-dodge (12/56 = 0.214 -> 0.200s).")]
        [Range(0.15f, 0.75f)] public float stepDodgeParryCancelNorm = 0.214f;
        [Tooltip("Normalized clip progress after which Attack, Jump, or a fresh Perfect Dodge can cancel a directional step-dodge (24/56 = 0.429 -> 0.400s).")]
        [Range(0.25f, 0.85f)] public float stepDodgeActionCancelNorm = 0.429f;
        [Tooltip("Normalized clip progress after which holding SHIFT + direction exits a forward step-dodge seamlessly into Run/Sprint (18/56 = 0.321 -> 0.300s).")]
        [Range(0.20f, 0.85f)] public float stepDodgeSprintHoldExitNorm = 0.321f;
        [Tooltip("Normalized clip progress after which directional walk/strafe or a chained step-dodge cancels late settle (36/56 = 0.643 -> 0.600s).")]
        [Range(0.35f, 0.92f)] public float stepDodgeMoveCancelNorm = 0.643f;
        [Tooltip("Optional extra post-dodge cooldown (seconds) after recovery; 0 matches Sekiro where f36 move-cancel gates chained quicksteps cleanly with zero dropped presses.")]
        [Range(0.0f, 0.60f)] public float stepDodgeCooldown = 0.00f;

        [Header("Direction Classifier (move-direction.js)")]
        public float dirChangeDot = 0.96f;
        public float dirDirectReverseDot = -0.5f;
        public float dirChordSkewSec = 0.04f;
        public float dirDirectWindowSec = 0.08f;
        public float dirArcHoldSec = 0.75f;
        public float dirStopTransferGrace = 0.10f;

        [Header("Sprint Stop (move-stop.js)")]
        public float stopAnimScale = 1.12f;
        public float stopBlendIn = 0.16f;
        public float stopBlendOut = 0.18f;
        public float stopInputUnlock = 0.45f;

        [Header("180 Stagger Turn (move-turn180.js)")]
        public float turn180ReverseDot = -0.5f;
        public float turn180ReverseGrace = 0.16f;
        public float turn180RecoveryGrace = 0.65f;
        public float turn180JoinMax = 12f / 40f;
        public float turn180JoinCarryUntil = 15f / 40f;
        public float turn180AnimScale = 1.18f;
        public float turn180CancelNorm = 0.78f;
        public float turn180BlendIn = 0.07f;
        public float turn180BlendOut = 0.12f;
        public float turn180GaitBlend = 0.50f;
        public float turn180CarryUntil = 0.30f;

        [Header("Jump & Airborne Physics (move-jump.js)")]
        public int jumpStartFrame = 0;
        public int jumpTakeoffFrame = 10;
        public int jumpTouchdownFrame = 30;
        public int jumpLandFrame = 33;
        public int jumpIdleTakeoffFrame = 10;
        public int jumpIdleTouchdownFrame = 29;
        public int jumpIdleLandFrame = 33;
        public int jumpWalkTakeoffFrame = 4;
        public int jumpWalkTouchdownFrame = 21;
        public int jumpWalkLandFrame = 24;
        public float jumpAnimScale = 1.30f;
        public float jumpIdleAnimScale = 1.40f;
        public float jumpWalkAnimScale = 1.20f;
        public float jumpHeightScale = 1.0f;
        [Tooltip("Reference world scale matching RigelFrix NIKO_SCALE=2.5 so jump apex & ballistic gravity match 1:1.")]
        public float jumpApexScale = 2.5f;
        public float fallGravity = 28.0f;
        public float terminalVel = -18.0f;
        public float ledgeDropThreshold = 0.35f;
        public float coyoteSec = 0.12f;
        [Tooltip("World Y below which falling into the abyss with no ground below rescues Niko to last safe ground.")]
        public float voidRescueY = -14.0f;
        public float idleAirSpeed = 2.6f;
        public float airAccel = 8.5f;
        public float runAirAccel = 6.8f;
        public float airBrakeAccel = 10.5f;
        public float airReleaseDrag = 1.35f;
        public float landGroundBrake = 7.0f;
        public float airBrakeCommitSec = 0.22f;
        public float airBrakeCancelSpeed = 3.8f;
        public float runLandStopMinSpeed = 3.6f;
        public int runLandExitFrame = 35;
        public float runWindupHoldScale = 0.72f;
        public float runWindupMoveFactor = 0.14f;
        public float runTakeoffBoost = 1.08f;
        public float airSteerRate = 2.3f;
        public float idleAirSteerRate = 4.5f;
        public float walkAirSteerRate = 3.4f;
        public float jumpBlendIn = 0.085f;
        public float jumpWalkBlendIn = 0.075f;
        public float jumpBlendOut = 0.095f;
        public float jumpWalkBlendOut = 0.08f;
        public float jumpIdleBlendOut = 0.18f;

        [Header("3-Tier Fall Landings (move-hard-land.js)")]
        public float mediumLandAnimScale = 1.15f;
        public float mediumLandBlendIn = 0.05f;
        public float mediumLandBlendOut = 0.14f;
        public float mediumLandMinNetDrop = 1.55f;
        public float mediumLandMinFallDist = 1.75f;
        public float mediumLandMinImpactVy = 9.6f;
        public float mediumLandCameraPunch = 0.11f;
        public float mediumLandCloakGust = 0.52f;
        public float mediumLandSlideMax = 0.28f;

        public float hardLandAnimScale = 1.08f;
        public float hardLandBlendIn = 0.055f;
        public float hardLandBlendOut = 0.14f;
        public float hardLandMinNetDrop = 2.45f;
        public float hardLandMinFallDist = 2.55f;
        public float hardLandMinImpactVy = 11.6f;
        public float hardLandCameraPunch = 0.24f;
        public float hardLandCloakGust = 1.0f;
        [Tooltip("Playback scale for directional high-fall roll (CharacterClipId.Roll) replacing stationary HardLand.")]
        [Range(0.75f, 1.80f)] public float hardFallRollAnimScale = 1.32f;
        [Tooltip("Minimum horizontal roll distance (meters) on a high fall so the landing carries physical forward tumble.")]
        [Range(1.5f, 5.0f)] public float hardFallRollMinDist = 2.85f;
        [Tooltip("Maximum horizontal roll distance (meters) when high-falling with high horizontal speed.")]
        [Range(3.5f, 8.0f)] public float hardFallRollMaxDist = 5.80f;
        [Tooltip("Normalized high-fall roll progress after which movement input can smoothly cancel stand-up into Jog/Run.")]
        [Range(0.45f, 0.92f)] public float hardFallRollCancelNorm = 0.72f;

        [Header("Forward Roll & Lock-On Directional Roll (move-roll.js)")]
        public float rollAnimScale = 1.08f;
        public float rollBlendIn = 0.06f;
        public float rollBlendOut = 0.10f;
        public float rollDistScale = 1.0f;
        [Tooltip("Playback scale for standard Space directional combat roll during Lock-On targeting (CharacterClipId.Roll).")]
        [Range(0.90f, 2.00f)] public float lockStandardRollAnimScale = 1.45f;
        [Tooltip("Horizontal travel distance (meters) covered by a standard Lock-On Space directional roll.")]
        [Range(2.0f, 6.0f)] public float lockStandardRollDist = 3.8f;
        [Tooltip("Playback scale for Perfect-Dodge Follow-Up Dive-In Roll (1.0 preserves authored 1.05s readable dive-in timing).")]
        [Range(0.75f, 1.80f)] public float lockRollAnimScale = 1.0f;
        [Tooltip("Horizontal travel distance (meters) covered by a Perfect-Dodge Follow-Up Dive-In Roll.")]
        [Range(2.0f, 6.5f)] public float lockRollDist = 4.35f;
        [Tooltip("Normalized roll progress after which movement or follow-up actions can cancel the final stand-up frames in Lock-On mode.")]
        [Range(0.55f, 0.95f)] public float lockRollCancelNorm = 0.78f;
        [Tooltip("Normalized roll start of evade i-frames during a Lock-On directional dive-roll.")]
        [Range(0.0f, 0.25f)] public float lockRollInvulnStart = 0.08f;
        [Tooltip("Normalized roll end of evade i-frames during a Lock-On directional dive-roll.")]
        [Range(0.30f, 0.85f)] public float lockRollInvulnEnd = 0.68f;
        [Tooltip("Entry PoseInertia mix duration (seconds) blending smoothly into Lock-On Dive-In Roll.")]
        [Range(0.04f, 0.18f)] public float lockRollBlendIn = 0.09f;
        [Tooltip("Exit PoseInertia mix duration (seconds) blending smoothly out of Lock-On Dive-In Roll into strafe or idle.")]
        [Range(0.06f, 0.22f)] public float lockRollBlendOut = 0.14f;
        [Tooltip("Brief cooldown (seconds) after completing a Lock-On directional roll before another lock-on roll can trigger.")]
        [Range(0.0f, 1.0f)] public float lockRollCooldown = 0.22f;
        [Tooltip("Normalized LockDiveRoll start time when pressing Space again branches into the Front Twist Flip (strictly after the dive finishes at ~f18 so spamming Space never skips the dive).")]
        [Range(0.20f, 0.45f)] public float lockDiveFlipWindowStart = 0.28f;
        [Tooltip("Normalized LockDiveRoll end time (after dive touchdown before shoulder roll commits) for the Space Front Twist Flip branch.")]
        [Range(0.32f, 0.60f)] public float lockDiveFlipWindowEnd = 0.48f;
        [Tooltip("Playback scale for the Perfect-Dodge Dive -> Space Front Twist Flip branch (1.0 preserves authored brisk 0.97s @ 60fps timing).")]
        [Range(0.75f, 1.50f)] public float lockDiveFlipAnimScale = 1.0f;
        [Tooltip("Distance multiplier on authored Front Twist Flip horizontal root travel.")]
        [Range(0.50f, 1.50f)] public float lockDiveFlipDistScale = 1.0f;
        [Tooltip("PoseInertia blend duration (seconds) transitioning from mid-dive into the Front Twist Flip rebound takeoff.")]
        [Range(0.03f, 0.16f)] public float lockDiveFlipBlendIn = 0.08f;
        [Tooltip("Normalized Front Twist Flip end of airborne evade i-frames (drops on superhero crouch touchdown).")]
        [Range(0.45f, 0.85f)] public float lockDiveFlipInvulnEnd = 0.68f;
        [Tooltip("Upward ballistic launch velocity (m/s) when chaining into the Chest-Wrap Corkscrew Drill (shoots Niko sky-high under normal fallGravity!).")]
        [Range(6.0f, 24.0f)] public float corkscrewLaunchVelY = 16.5f;
        [Tooltip("Legacy gravity override (corkscrew now uses world fallGravity directly so it drops with crisp, non-floaty weight).")]
        [Range(12.0f, 36.0f)] public float corkscrewGravity = 28.0f;
        [Tooltip("Horizontal airborne glide speed (m/s) along RollDir during the Corkscrew Drill.")]
        [Range(0.0f, 10.0f)] public float corkscrewGlideSpeed = 5.2f;
        [Tooltip("Smooth linear PoseInertia transition duration (seconds) blending from Flip Twist into the Corkscrew Drill.")]
        [Range(0.05f, 0.22f)] public float corkscrewBlendIn = 0.11f;
        [Tooltip("Smooth linear PoseInertia transition duration (seconds) blending from Corkscrew Drill touchdown into Lock-On stance.")]
        [Range(0.08f, 0.28f)] public float corkscrewBlendOut = 0.15f;
        [Tooltip("Upward aerodynamic boost velocity (m/s) when chaining mid-air out of Corkscrew into the B-Twist Aerial Evade (LockAirEvade).")]
        [Range(0.0f, 14.0f)] public float airEvadeLaunchVelY = 5.4f;
        [Tooltip("Horizontal airborne glide speed (m/s) along RollDir during the B-Twist Aerial Evade.")]
        [Range(2.0f, 14.0f)] public float airEvadeGlideSpeed = 8.4f;
        [Tooltip("PoseInertia blend duration (seconds) transitioning from Corkscrew Drill into Aerial Evade.")]
        [Range(0.04f, 0.18f)] public float airEvadeBlendIn = 0.085f;
        [Tooltip("PoseInertia blend duration (seconds) transitioning from Aerial Evade landing/completion into locomotion.")]
        [Range(0.06f, 0.22f)] public float airEvadeBlendOut = 0.12f;

        [Header("Aerial Perfect Counterattack (Projectile Catch-Spin-Throw)")]
        [Tooltip("Upward launch velocity (m/s) when initiating an Aerial Perfect Counterattack from the ground.")]
        [Range(3.0f, 14.0f)] public float counterGroundLaunchVelY = 8.4f;
        [Tooltip("Minimum upward buoyancy velocity (m/s) when initiating an Aerial Perfect Counterattack while already airborne.")]
        [Range(1.0f, 12.0f)] public float counterAirPopVelY = 5.6f;
        [Tooltip("Reduced gravity multiplier during the mid-air catch & fast B-Twist spin so Niko hangs dramatically before throwing.")]
        [Range(0.10f, 1.0f)] public float counterSpinGravityScale = 0.30f;
        [Tooltip("Backward aerial kickback speed (m/s) applied right after hurling the projectile during the recoil frames.")]
        [Range(0.0f, 12.0f)] public float counterRecoilBackSpeed = 5.4f;
        [Tooltip("Return projectile speed multiplier relative to incoming projectile speed.")]
        [Range(1.0f, 2.5f)] public float counterReturnSpeedScale = 1.45f;
        [Tooltip("Optional catch-snap freeze (seconds); 0 keeps the grab -> B-Twist spin completely fluid with no pause.")]
        [Range(0.0f, 0.10f)] public float counterCatchHitstopSec = 0.0f;
        [Tooltip("Brief whip-throw release pop (seconds) when Niko hurls the bullet back at the shooter.")]
        [Range(0.0f, 0.12f)] public float counterReleaseHitstopSec = 0.035f;
        [Tooltip("PoseInertia blend-in duration (seconds) entering PerfectCounterThrow.")]
        [Range(0.03f, 0.14f)] public float counterBlendIn = 0.055f;
        [Tooltip("PoseInertia blend-out duration (seconds) exiting PerfectCounterThrow into landing/fall.")]
        [Range(0.06f, 0.22f)] public float counterBlendOut = 0.12f;
        [Tooltip("Minimum accelerating spin duration (seconds) before grip breaks so the player has a fair, reactive click window.")]
        [Range(0.45f, 1.10f)] public float counterSpinMinDur = 0.64f;
        [Tooltip("Maximum accelerating spin duration (seconds) before centrifugal over-spin tears the projectile free.")]
        [Range(0.55f, 1.30f)] public float counterSpinMaxDur = 0.82f;
        [Tooltip("Normalized spin progress [0..1] when the timed LMB release window opens (earlier clicks are ignored).")]
        [Range(0.18f, 0.60f)] public float counterReleaseWindowStart = 0.36f;
        [Tooltip("Normalized spin progress [0..1] when the timed LMB release window closes and over-spin grip strain begins (later clicks are ignored).")]
        [Range(0.60f, 0.92f)] public float counterReleaseWindowEnd = 0.84f;
        [Tooltip("Minimum horizontal scatter yaw (deg) away from shooter when grip slips unpredictably.")]
        [Range(15f, 60f)] public float counterSlipMinScatterYawDeg = 28f;
        [Tooltip("Maximum horizontal scatter yaw (deg) away from shooter when grip slips unpredictably.")]
        [Range(40f, 120f)] public float counterSlipMaxScatterYawDeg = 78f;
        [Tooltip("Minimum vertical pitch scatter (deg) when a slipped projectile breaks loose.")]
        [Range(-20f, 10f)] public float counterSlipMinPitchDeg = -6f;
        [Tooltip("Maximum vertical pitch scatter (deg) when a slipped projectile breaks loose.")]
        [Range(8f, 45f)] public float counterSlipMaxPitchDeg = 26f;
        [Tooltip("Pre-touchdown timing window (seconds before floor impact while descending) when pressing Shift/Space/Roll arms the directional counter landing roll.")]
        [Range(0.10f, 0.45f)] public float counterLandRollPreWindowSec = 0.28f;
        [Tooltip("Post-touchdown ukemi grace window (seconds during initial Hard Landing impact) when pressing Shift/Space/Roll still converts into the directional counter landing roll.")]
        [Range(0.04f, 0.30f)] public float counterLandRollPostWindowSec = 0.18f;

        [Header("Traversal Capabilities (Feature Gates)")]
        [Tooltip("Enable ledge grabbing, hanging idle, horizontal shimmy, 180-degree push-off jump, and drop-off (LedgeHangController).")]
        public bool enableLedgeHang = true;
        [Tooltip("Enable pulling up from a ledge hang onto the top deck via neutral Space (hanging idle) or Space + clear toward-platform direction. Exits gradually via Jog -> Run -> Evolved.")]
        public bool enableLedgePullUp = true;
        [Tooltip("Enable independent low-obstacle hurdle vaulting (LedgeVaultController).")]
        public bool enableLedgeVault = true;
        [Tooltip("Enable 4-way vertical wall climbing, climb-hop, wall-kick, and short-wall direct climb-up (ClimbTraversalController). Disabled by default while wall climbing is redesigned.")]
        public bool enableClimbing = false;

        [Header("Ledge Hanging, Vaulting & Recoverable Climbing")]
        public float climbGrabAnimScale = 1.0f;
        public float climbMantleAnimScale = 1.0f;
        public float climbApproachScanDist = 2.4f;
        public float climbHangSettleSec = 0.08f;
        public float climbHangAutoClimbHoldSec = 0.14f;
        public float climbShimmySpeed = 1.05f;
        public float climbHandHalfSpan = 0.24f;
        public float climbMantleMinDy = 0.42f;
        public float climbVaultMinDy = 0.42f;
        public float climbVaultMaxDy = 1.05f;
        public float climbMantleMaxDy = 2.35f;
        public float climbBodyHeight = 2.15f;
        public float climbAirStepUp = 0.26f;
        public float climbJumpClearApexMargin = 1.05f;
        public float climbSpeedUp = 0.7302f;
        public float climbSpeedDown = 0.7302f;
        public float climbSpeedSide = 1.05f;
        public float climbHopHeight = 1.15f;
        public float climbHopDur = 0.28f;
        public float climbBlendIn = 0.08f;
        public float climbBlendOut = 0.12f;

        [Header("Ledge Hang Directional Controls")]
        [Tooltip("Minimum camera-relative input magnitude while hanging before classifying direction.")]
        [Range(0.05f, 0.50f)] public float ledgeHangInputDeadzone = 0.20f;
        [Tooltip("Minimum Dot(input, WallIn) for straight-toward idle stance without sideways drift (~0.78 = +/-38.7 deg).")]
        [Range(0.55f, 0.95f)] public float ledgePullUpTowardDot = 0.78f;
        [Tooltip("Minimum Dot(input, WallIn) required for Spacebar Pull-Up while hanging or shimmying (-0.15 allows neutral, forward, forward-diagonals, and isometric W+D/W+A lateral vectors while rejecting away-diagonals).")]
        [Range(-0.35f, 0.55f)] public float ledgeJumpPullUpTowardDot = -0.15f;
        [Tooltip("Stricter Dot(input, WallIn) hysteresis threshold keeping active shimmy locked against minor camera drift.")]
        [Range(0.65f, 0.97f)] public float ledgePullUpFromShimmyDot = 0.86f;
        [Tooltip("Minimum |Dot(input, WallRight)| required to start lateral shimmy along the ledge.")]
        [Range(0.15f, 0.60f)] public float ledgeShimmySideEnterDot = 0.32f;
        [Tooltip("Lower |Dot(input, WallRight)| hysteresis threshold to maintain active shimmy across minor camera angle changes.")]
        [Range(0.10f, 0.50f)] public float ledgeShimmySideExitDot = 0.22f;
        [Tooltip("Outward Dot(input, WallOut) cone reserved for pure away-from-wall stance (push-off prep) without sideways drift (~0.82 = +/-35 deg).")]
        [Range(0.60f, 0.95f)] public float ledgeAwayIdleDot = 0.82f;
        [Tooltip("Legacy tuning field retained for asset compatibility; directional input alone no longer auto-triggers Pull-Up (Space + toward is required).")]
        [Range(0.04f, 0.40f)] public float ledgePullUpHoldSec = 0.14f;
        [Tooltip("Legacy tuning field retained for asset compatibility; directional input alone no longer auto-triggers Pull-Up (Space + toward is required).")]
        [Range(0.08f, 0.50f)] public float ledgePullUpFromShimmyHoldSec = 0.18f;
        [Tooltip("Brief grace window (seconds) keeping shimmy animation smooth across single-frame edge probe blips.")]
        [Range(0.02f, 0.20f)] public float ledgeShimmyReleaseGraceSec = 0.08f;

        [Header("Ledge Corner Traversal & Hanging Hand IK")]
        [Tooltip("Speed multiplier relative to climbShimmySpeed while wrapping continuously around sharp corners.")]
        [Range(0.50f, 1.25f)] public float ledgeCornerArcSpeedScale = 0.92f;
        [Tooltip("Maximum angular turn rate (deg/s) on curved ledges so faceted geometry never snaps facing or position.")]
        [Range(90f, 360f)] public float ledgeCurveMaxTurnDegPerSec = 200f;
        [Tooltip("Enable targeted per-hand contact IK during ledge hanging and shimmying (disabled during pull-up, push-off, drop, and climbing).")]
        public bool enableLedgeHangHandIK = true;
        [Tooltip("Maximum IK blend weight for per-hand ledge contact correction.")]
        [Range(0f, 1f)] public float ledgeHandIKWeight = 0.92f;
        [Tooltip("Maximum height difference (m) between an individual hand's probed ledge surface and the body centerline ledge height.")]
        [Range(0.08f, 0.45f)] public float ledgeHandIKMaxHeightDelta = 0.30f;
        [Tooltip("Maximum world-space hand position correction (m) allowed per hand so outlier geometry never distorts the arm.")]
        [Range(0.08f, 0.40f)] public float ledgeHandIKMaxCorrection = 0.28f;
        [Tooltip("Vertical palm clearance offset (m) above the probed ledge top surface.")]
        [Range(-0.02f, 0.06f)] public float ledgeHandIKPalmYOffset = 0.012f;
        [Tooltip("Inward lip grip inset (m) into the ledge top surface from the outer lip edge.")]
        [Range(-0.04f, 0.08f)] public float ledgeHandIKLipInset = 0.015f;
        [Tooltip("Minimum distance (m) Niko's centerline keeps inside a genuine ledge endpoint without a connected corner.")]
        [Range(0.02f, 0.25f)] public float ledgeEndpointMinCenterMargin = 0.06f;
        [Tooltip("Inward lateral safety inset (m) keeping gripping hand IK targets strictly inside physical ledge endpoints.")]
        [Range(0.01f, 0.12f)] public float ledgeHandEdgeInset = 0.045f;
        [Tooltip("Remaining lateral ledge extent (m) below which an edge-side hand releases naturally into a one-handed hanging idle pose when the other hand has solid contact.")]
        [Range(0.08f, 0.32f)] public float ledgeHandReleaseThreshold = 0.22f;

        [Header("Ledge Push-Off 180 Jump")]
        [Tooltip("Outward horizontal launch speed (m/s) when pushing off a ledge with Jump + away input.")]
        public float ledgePushOffOutSpeed = 5.4f;
        [Tooltip("Initial upward velocity (m/s) at push-off release (peaks near mid-turn apex under fallGravity).")]
        public float ledgePushOffUpVel = 7.4f;
        [Tooltip("Minimum dot product between camera-relative input and outward wall normal for Space + away Ledge Push-Off.")]
        [Range(0.55f, 0.90f)] public float ledgePushOffOutDot = 0.60f;

        [Header("Arc Banking & Carve Lean (world-loco.js / procedural-pose.js)")]
        [Tooltip("Maximum sprint carve lean angle in radians (~0.55 rad = ~31.5 deg).")]
        public float bankMaxRad = 0.55f;
        [Tooltip("Base angular-velocity-to-bank gain at jog speed.")]
        public float bankGainBase = 0.095f;
        [Tooltip("Additional angular-velocity-to-bank gain added linearly up to sprint speed.")]
        public float bankGainSprint = 0.145f;
        [Tooltip("Exponential damp rate when leaning INTO a turn (higher = snappier entry).")]
        public float bankAttackDamp = 16.0f;
        [Tooltip("Exponential damp rate when straightening OUT of a turn (lower = smoother carry-through).")]
        public float bankReleaseDamp = 7.5f;
        [Tooltip("Athletic center-of-gravity drop in meters per radian of bank (world-niko.js leanDrop).")]
        public float bankLeanDrop = 0.12f;
        [Tooltip("Lateral hip center-of-mass shift in meters per radian of bank into the inside of the curve.")]
        public float bankHipShift = 0.14f;

        public float RunGaitEnter => jogSpeed + runGaitEnterOffset;
        public float Turn180GaitExitSpeed => jogSpeed * 1.2f;

        /// <summary>
        /// Computes the target grounded movement speed in lock-on mode for a given
        /// forward alignment against the locked target (+1 = toward, 0 = lateral, -1 = away).
        /// Lock-on mode never evolves into Sprint; Shift selects lockRunSpeed.
        /// </summary>
        public float ComputeLockOnTargetSpeed(float localForwardDot, bool isSprint)
        {
            float baseSpeed = isSprint ? lockRunSpeed : lockJogSpeed;
            float fwd = Mathf.Clamp(localForwardDot, -1f, 1f);
            float dirMul = fwd >= 0f
                ? Mathf.Lerp(lockSideSpeedMul, 1f, fwd)
                : Mathf.Lerp(lockSideSpeedMul, lockBackSpeedMul, -fwd);
            return Mathf.Max(0.5f, baseSpeed * dirMul);
        }
    }
}
