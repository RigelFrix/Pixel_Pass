using UnityEngine;

namespace Niko.Locomotion
{
    /// <summary>
    /// Native ScriptableObject holding all verified RigelFrix.github.io locomotion tuning
    /// constants (loco/loco-config.js) so developers can inspect and tune movement feel
    /// directly in the Unity Inspector.
    /// </summary>
    [CreateAssetMenu(fileName = "DefaultNikoLocoConfig", menuName = "Niko/Locomotion Config")]
    public sealed class NikoLocoConfig : ScriptableObject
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

        [Header("Forward Roll (move-roll.js)")]
        public float rollAnimScale = 1.08f;
        public float rollBlendIn = 0.06f;
        public float rollBlendOut = 0.10f;
        public float rollDistScale = 1.0f;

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
    }
}
