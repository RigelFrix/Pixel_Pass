using UnityEngine;

namespace EtherealStar.CameraRig
{
    /// <summary>
    /// Editable ScriptableObject holding the camera framing, follow, orbit, cursor peek, and lock-on
    /// parameters migrated directly from RigelFrix.github.io (world-camera.js / world-input.js / lock-on.js).
    /// </summary>
    [CreateAssetMenu(menuName = "Ethereal Star/Camera/Camera Rig Settings", fileName = "CameraRigSettings")]
    public sealed class CameraRigSettings : ScriptableObject
    {
        [Header("Spherical Framing (RigelFrix Default)")]
        [Range(10.31f, 80.21f)]
        [Tooltip("Downward elevation angle in degrees. RigelFrix default is atan2(58, sqrt(40^2 + 40^2)) = 45.71 deg.")]
        public float pitchDegrees = 45.71f;

        [Tooltip("Initial horizontal look yaw in degrees (0 = looking +Z; 225 = RigelFrix (40, 58, 40) diagonal).")]
        public float initialYawDegrees = 225f;

        [Min(1f)]
        [Tooltip("Orthographic distance from anchor to camera along the view ray. Keep well inside Near/Far Clip Planes.")]
        public float followDistance = 16f;

        [Tooltip("Optional world offset applied to the Follow Target position before framing.")]
        public Vector3 focusOffset = Vector3.zero;

        [Min(0f)]
        [Tooltip("Height above Follow Target used as the chest point for lock-on safe-viewport checks (RigelFrix: 1.2 m).")]
        public float playerChestHeight = 1.2f;

        [Min(0.1f)]
        [Tooltip("Fallback orthographic half-height used only when PixelPerfectGrid is absent or not driving size (RigelFrix: 7.75).")]
        public float fallbackOrthographicSize = 7.75f;

        [Min(1f)]
        [Tooltip("Visible world height used when the driven Camera is switched to Perspective mode (RigelFrix: 16).")]
        public float perspectiveViewHeight = 16f;

        [Min(0.001f)]
        [Tooltip("Near clip plane applied to the driven camera. Preserves PixelPass depth-outline calibration.")]
        public float nearClipPlane = 0.001f;

        [Min(1f)]
        [Tooltip("Far clip plane applied to the driven camera. Preserves PixelPass depth-outline calibration (44.52).")]
        public float farClipPlane = 44.52f;

        [Header("Follow & Keep-In-Frame")]
        [Min(0.01f)]
        [Tooltip("Follow exponential damping rate while idle (RigelFrix: 6/s).")]
        public float minFollowResponsiveness = 6f;

        [Min(0.01f)]
        [Tooltip("Follow exponential damping rate at or above Speed For Max Follow Response (RigelFrix: 18/s).")]
        public float maxFollowResponsiveness = 18f;

        [Min(0.1f)]
        [Tooltip("Player speed (m/s) where follow damping reaches maximum responsiveness (RigelFrix: 8 m/s).")]
        public float speedForMaxFollowResponse = 8f;

        [Tooltip("Pulls the camera anchor back toward the player if they would drift past Frame Safe Extent Fraction.")]
        public bool keepPlayerInFrame = true;

        [Range(0.1f, 0.48f)]
        [Tooltip("Max fraction of visible half-width/half-height the player may drift from screen center (RigelFrix: 0.35).")]
        public float frameSafeExtentFraction = 0.35f;

        [Tooltip("Clamps the follow anchor inside World Bounds on XZ (RigelFrix island: +/-38 m; dev gym: +/-85 m).")]
        public bool useWorldBounds = false;

        [Tooltip("XZ center of the playable camera bounds when Use World Bounds is enabled.")]
        public Vector2 worldBoundsCenter = Vector2.zero;

        [Tooltip("XZ half-extents of the playable camera bounds when Use World Bounds is enabled.")]
        public Vector2 worldBoundsHalfExtents = new Vector2(38f, 38f);

        [Tooltip("Reduced-motion accessibility mode (RigelFrix prefers-reduced-motion): instant follow, disables cursor peek and shake.")]
        public bool reducedMotion = false;

        [Header("Orbit Input")]
        [Min(0f)]
        [Tooltip("Horizontal orbit sensitivity in degrees per pixel during RMB drag (RigelFrix: 0.12 deg/px).")]
        public float mouseOrbitSensitivity = 0.12f;

        [Min(0f)]
        [Tooltip("Horizontal orbit speed in degrees per second for gamepad right stick.")]
        public float gamepadOrbitSensitivity = 120f;

        [Tooltip("Inverts horizontal RMB / stick orbit direction.")]
        public bool invertOrbitHorizontal = false;

        [Min(0.01f)]
        [Tooltip("Yaw exponential damping rate in free-look mode (RigelFrix: 14/s).")]
        public float freeLookYawResponsiveness = 14f;

        [Min(0.01f)]
        [Tooltip("Yaw exponential damping rate while tracking a locked-on target (RigelFrix: 10/s).")]
        public float lockOnYawResponsiveness = 10f;

        [Tooltip("Keeps the OS cursor visible and unlocked during gameplay for pointer orbit, peek, and MMB aiming.")]
        public bool showCursorInGame = true;

        [Header("Cursor Peek (Subtle Mouse Pan)")]
        [Tooltip("Enables subtle bounded camera shift toward the mouse cursor after the mouse moves over the game viewport.")]
        public bool enableCursorPeek = true;

        [Min(0f)]
        [Tooltip("Overall cursor peek multiplier in free-look mode (RigelFrix: 1.0).")]
        public float cursorPeekStrength = 1f;

        [Range(0f, 1f)]
        [Tooltip("Reduced cursor peek multiplier during lock-on (RigelFrix: 0.35).")]
        public float lockOnPeekStrength = 0.35f;

        [Min(0.01f)]
        [Tooltip("Exponential damping rate for cursor peek and recentering (RigelFrix: 6/s).")]
        public float cursorPeekResponsiveness = 6f;

        [Tooltip("Maximum cursor peek as a fraction of visible half-extents (RigelFrix: X=0.10, Y=0.07).")]
        public Vector2 cursorPeekViewportFraction = new Vector2(0.10f, 0.07f);

        [Tooltip("Hard world-meter ceiling on cursor peek at any zoom or aspect ratio (RigelFrix: X=0.80 m, Y=0.45 m screen-vertical).")]
        public Vector2 cursorPeekMaxWorldMeters = new Vector2(0.80f, 0.45f);

        [Tooltip("Recenters cursor peek when hovering Unity UI elements.")]
        public bool recenterPeekOverUI = true;

        [Tooltip("Recenters cursor peek while dragging RMB to orbit.")]
        public bool recenterPeekWhileOrbiting = true;

        [Header("Lock-On Framing")]
        [Range(0f, 1f)]
        [Tooltip("Blend weight between player anchor and lock-on target focus point (RigelFrix: 0.5).")]
        public float lockOnMidpointWeight = 0.5f;

        [Min(1f)]
        [Tooltip("Maximum distance (m) before lock-on breaks (RigelFrix: 18 m).")]
        public float maxLockOnDistance = 18f;

        [Range(0f, 0.45f)]
        [Tooltip("Safe viewport edge padding required for both player and lock-on target (RigelFrix: 0.08).")]
        public float lockOnSafeViewportPadding = 0.08f;

        [Min(0f)]
        [Tooltip("While yaw is still turning by more than this angle (deg) toward a locked target, viewport auto-break waits (RigelFrix: 18 deg).")]
        public float lockOnYawValidationAngle = 18f;

        [Min(0f)]
        [Tooltip("Grace time (s) a lock-on target can stay outside range/viewport before clearing (RigelFrix: 0.2 s).")]
        public float lockOnLostDelay = 0.2f;

        [Range(1, 12)]
        [Tooltip("Binary-search iterations used to clamp lock-on cursor peek inside the safe viewport (RigelFrix: 6).")]
        public int lockOnPeekClampIterations = 6;

        [Header("Context-Aware Camera Director")]
        [Tooltip("Situational awareness, dynamic 1v1 & multi-enemy framing, dodge threat response, bounded zoom, and soft-focus settings.")]
        public CameraContextSettings context = new CameraContextSettings();

        private void OnEnable()
        {
            context ??= new CameraContextSettings();
            context.EnsureDefaultsIfUninitialized();
        }

        private void OnValidate()
        {
            pitchDegrees = Mathf.Clamp(pitchDegrees, CameraOrbitMath.MinPitchDegrees, CameraOrbitMath.MaxPitchDegrees);
            followDistance = Mathf.Max(1f, followDistance);
            playerChestHeight = Mathf.Max(0f, playerChestHeight);
            fallbackOrthographicSize = Mathf.Max(0.1f, fallbackOrthographicSize);
            perspectiveViewHeight = Mathf.Max(1f, perspectiveViewHeight);
            nearClipPlane = Mathf.Max(0.001f, nearClipPlane);
            farClipPlane = Mathf.Max(nearClipPlane + 0.5f, farClipPlane);
            minFollowResponsiveness = Mathf.Max(0.01f, minFollowResponsiveness);
            maxFollowResponsiveness = Mathf.Max(minFollowResponsiveness, maxFollowResponsiveness);
            speedForMaxFollowResponse = Mathf.Max(0.1f, speedForMaxFollowResponse);
            frameSafeExtentFraction = Mathf.Clamp(frameSafeExtentFraction, 0.1f, 0.48f);
            worldBoundsHalfExtents = new Vector2(
                Mathf.Max(0.5f, worldBoundsHalfExtents.x),
                Mathf.Max(0.5f, worldBoundsHalfExtents.y));
            mouseOrbitSensitivity = Mathf.Max(0f, mouseOrbitSensitivity);
            gamepadOrbitSensitivity = Mathf.Max(0f, gamepadOrbitSensitivity);
            freeLookYawResponsiveness = Mathf.Max(0.01f, freeLookYawResponsiveness);
            lockOnYawResponsiveness = Mathf.Max(0.01f, lockOnYawResponsiveness);
            cursorPeekStrength = Mathf.Max(0f, cursorPeekStrength);
            lockOnPeekStrength = Mathf.Clamp01(lockOnPeekStrength);
            cursorPeekResponsiveness = Mathf.Max(0.01f, cursorPeekResponsiveness);
            cursorPeekViewportFraction = new Vector2(
                Mathf.Clamp01(cursorPeekViewportFraction.x),
                Mathf.Clamp01(cursorPeekViewportFraction.y));
            cursorPeekMaxWorldMeters = new Vector2(
                Mathf.Max(0f, cursorPeekMaxWorldMeters.x),
                Mathf.Max(0f, cursorPeekMaxWorldMeters.y));
            maxLockOnDistance = Mathf.Max(1f, maxLockOnDistance);
            lockOnSafeViewportPadding = Mathf.Clamp(lockOnSafeViewportPadding, 0f, 0.45f);
            lockOnYawValidationAngle = Mathf.Max(0f, lockOnYawValidationAngle);
            lockOnLostDelay = Mathf.Max(0f, lockOnLostDelay);
            lockOnPeekClampIterations = Mathf.Clamp(lockOnPeekClampIterations, 1, 12);
            context ??= new CameraContextSettings();
            context.EnsureDefaultsIfUninitialized();
        }
    }
}
