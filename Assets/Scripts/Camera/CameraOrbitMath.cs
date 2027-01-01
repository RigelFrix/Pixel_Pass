using UnityEngine;

namespace EtherealStar.CameraRig
{
    /// <summary>
    /// Pure math utilities for the migrated RigelFrix camera system: spherical orbit geometry,
    /// ground-plane movement axes, exponential damping, keep-in-frame clamping, meter-capped
    /// cursor peek, wheel zoom conversion, and padded safe-viewport validation.
    /// Kept stateless so every invariant can be verified directly by EditMode unit tests.
    /// </summary>
    public static class CameraOrbitMath
    {
        /// <summary>RigelFrix default pitch: atan2(58, sqrt(40^2 + 40^2)) in degrees.</summary>
        public const float DefaultPitchDegrees = 45.710593f;

        /// <summary>RigelFrix minimum pitch: 0.18 rad in degrees.</summary>
        public const float MinPitchDegrees = 10.31324f;

        /// <summary>RigelFrix maximum pitch: 1.40 rad in degrees.</summary>
        public const float MaxPitchDegrees = 80.21409f;

        /// <summary>
        /// Computes ground-plane forward (screen-up) and right (screen-right) unit vectors for a
        /// Unity look yaw in degrees (0 = looking +Z, 90 = looking +X).
        /// </summary>
        public static void ComputeGroundAxes(float yawDegrees, out Vector3 screenForward, out Vector3 screenRight)
        {
            float yawRad = yawDegrees * Mathf.Deg2Rad;
            float sin = Mathf.Sin(yawRad);
            float cos = Mathf.Cos(yawRad);

            screenForward = new Vector3(sin, 0f, cos);
            screenRight = new Vector3(cos, 0f, -sin);
        }

        /// <summary>
        /// Computes the camera offset vector FROM the framing anchor TO the camera position on a sphere
        /// of radius <paramref name="distance"/> at elevation <paramref name="pitchDegrees"/> looking along
        /// <paramref name="yawDegrees"/>.
        /// </summary>
        public static Vector3 ComputeOrbitOffset(float yawDegrees, float pitchDegrees, float distance)
        {
            float clampedPitch = Mathf.Clamp(pitchDegrees, MinPitchDegrees, MaxPitchDegrees);
            float pitchRad = clampedPitch * Mathf.Deg2Rad;
            float clampedDistance = Mathf.Max(0.1f, distance);

            ComputeGroundAxes(yawDegrees, out Vector3 screenForward, out _);

            float horizontalBack = Mathf.Cos(pitchRad) * clampedDistance;
            float height = Mathf.Sin(pitchRad) * clampedDistance;

            return (-screenForward * horizontalBack) + (Vector3.up * height);
        }

        /// <summary>
        /// Computes camera rotation looking straight down at the framing anchor along
        /// (<paramref name="yawDegrees"/>, <paramref name="pitchDegrees"/>), plus any extra local Euler offset.
        /// </summary>
        public static Quaternion ComputeOrbitRotation(float yawDegrees, float pitchDegrees, Vector3 localEulerOffset)
        {
            float clampedPitch = Mathf.Clamp(pitchDegrees, MinPitchDegrees, MaxPitchDegrees);
            Quaternion baseRotation = Quaternion.Euler(clampedPitch, yawDegrees, 0f);
            return localEulerOffset.sqrMagnitude > 0.000001f
                ? baseRotation * Quaternion.Euler(localEulerOffset)
                : baseRotation;
        }

        /// <summary>Computes Unity look yaw in degrees from a horizontal world direction.</summary>
        public static float YawDegreesFromDirection(Vector3 worldDirection)
        {
            return Mathf.Atan2(worldDirection.x, worldDirection.z) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// Computes focus distance for a perspective camera so visible vertical height at the anchor
        /// matches <paramref name="viewHeight"/> (mirrors world-camera.js getFocusDist).
        /// </summary>
        public static float ComputePerspectiveFocusDistance(float viewHeight, float verticalFovDegrees)
        {
            float clampedFov = Mathf.Clamp(verticalFovDegrees, 5f, 120f);
            float halfTan = Mathf.Tan(clampedFov * 0.5f * Mathf.Deg2Rad);
            return (Mathf.Max(0.5f, viewHeight) * 0.5f) / Mathf.Max(0.0001f, halfTan);
        }

        /// <summary>Computes visible half-width and half-height in world meters at the anchor plane.</summary>
        public static void ComputeVisibleHalfExtents(
            bool isOrthographic,
            float orthographicSize,
            float verticalFovDegrees,
            float aspect,
            float focusDistance,
            out float halfWidth,
            out float halfHeight)
        {
            float safeAspect = Mathf.Max(0.01f, aspect);
            if (isOrthographic)
            {
                halfHeight = Mathf.Max(0.05f, orthographicSize);
            }
            else
            {
                float clampedFov = Mathf.Clamp(verticalFovDegrees, 5f, 120f);
                halfHeight = Mathf.Max(0.05f, Mathf.Max(0.1f, focusDistance) * Mathf.Tan(clampedFov * 0.5f * Mathf.Deg2Rad));
            }

            halfWidth = halfHeight * safeAspect;
        }

        /// <summary>
        /// Pulls <paramref name="anchor"/> toward <paramref name="playerPoint"/> along screen-right and
        /// pitch-compensated screen-forward whenever the player would drift past
        /// <paramref name="safeExtentFraction"/> of visible half-extents (mirrors world-camera.js keepInFrame).
        /// </summary>
        public static Vector3 KeepPlayerInFrame(
            Vector3 anchor,
            Vector3 playerPoint,
            Vector3 screenRight,
            Vector3 screenForward,
            float pitchDegrees,
            float halfWidth,
            float halfHeight,
            float safeExtentFraction)
        {
            float fraction = Mathf.Clamp(safeExtentFraction, 0.05f, 0.85f);
            float reachX = Mathf.Max(0.05f, halfWidth * fraction);
            float reachY = Mathf.Max(0.05f, halfHeight * fraction);

            float tilt = Mathf.Max(0.1f, Mathf.Sin(Mathf.Clamp(pitchDegrees, MinPitchDegrees, MaxPitchDegrees) * Mathf.Deg2Rad));
            Vector3 offsetFromAnchor = playerPoint - anchor;

            float across = Vector3.Dot(offsetFromAnchor, screenRight);
            float upOnScreen = Vector3.Dot(offsetFromAnchor, screenForward) * tilt;

            if (Mathf.Abs(across) > reachX)
            {
                anchor += screenRight * (across - (Mathf.Sign(across) * reachX));
            }

            if (Mathf.Abs(upOnScreen) > reachY)
            {
                anchor += screenForward * ((upOnScreen - (Mathf.Sign(upOnScreen) * reachY)) / tilt);
            }

            return anchor;
        }

        /// <summary>
        /// Computes the desired ground-plane cursor peek world offset, capped by both viewport fraction
        /// and world-meter ceilings and compensated vertically by 1 / sin(pitch) so screen-vertical pan
        /// stays subtle at every zoom and aspect ratio (mirrors world-camera.js follow).
        /// </summary>
        public static Vector3 ComputeCursorPeekGoal(
            Vector2 cursorViewportBias,
            Vector3 screenRight,
            Vector3 screenForward,
            float pitchDegrees,
            float halfWidth,
            float halfHeight,
            Vector2 viewportFractionCaps,
            Vector2 maxWorldMeters,
            float strength)
        {
            if (strength <= 0.0001f || cursorViewportBias.sqrMagnitude <= 0.000001f)
            {
                return Vector3.zero;
            }

            float biasX = Mathf.Clamp(cursorViewportBias.x, -1f, 1f);
            float biasY = Mathf.Clamp(cursorViewportBias.y, -1f, 1f);
            float tilt = Mathf.Max(0.1f, Mathf.Sin(Mathf.Clamp(pitchDegrees, MinPitchDegrees, MaxPitchDegrees) * Mathf.Deg2Rad));

            float peekX = Mathf.Min(halfWidth * Mathf.Clamp01(viewportFractionCaps.x), Mathf.Max(0f, maxWorldMeters.x));
            float peekY = Mathf.Min(halfHeight * Mathf.Clamp01(viewportFractionCaps.y), Mathf.Max(0f, maxWorldMeters.y)) / tilt;

            return (screenRight * (biasX * peekX * strength)) +
                   (screenForward * (biasY * peekY * strength));
        }

        /// <summary>
        /// Speed-adaptive exponential follow damping rate matching RigelFrix (6/s idle -> 18/s at 8 m/s).
        /// </summary>
        public static float ComputeFollowResponsiveness(
            float playerSpeed,
            float speedForMaxResponse,
            float minResponsiveness,
            float maxResponsiveness)
        {
            float t = Mathf.Clamp01(Mathf.Max(0f, playerSpeed) / Mathf.Max(0.1f, speedForMaxResponse));
            return Mathf.Lerp(minResponsiveness, maxResponsiveness, t);
        }

        /// <summary>
        /// Converts a mouse wheel scroll delta (positive = scroll up / zoom in) into a multiplicative
        /// magnification factor (&gt; 1 zooms in, &lt; 1 zooms out), matching world-input.js.
        /// </summary>
        public static float ComputeWheelMagnificationFactor(float scrollDeltaY, float maxClampedDelta, float sensitivity)
        {
            float clampLimit = Mathf.Max(1f, maxClampedDelta);
            float clamped = Mathf.Clamp(scrollDeltaY, -clampLimit, clampLimit);
            return Mathf.Exp(clamped * Mathf.Max(0f, sensitivity));
        }

        /// <summary>
        /// Converts RigelFrix magnification (1.7 = zoomed in, 0.7 = zoomed out) into PixelPerfectGrid's
        /// coverage multiplier (lower = zoomed in, higher = zoomed out).
        /// </summary>
        public static float MagnificationToCoverageMultiplier(float magnification)
        {
            return 1f / Mathf.Max(0.05f, magnification);
        }

        /// <summary>
        /// Projects <paramref name="worldPoint"/> through a candidate camera pose and verifies it lies
        /// within the near/far planes and padded [padding .. 1 - padding] viewport rectangle.
        /// </summary>
        public static bool IsPointInSafeViewport(
            Matrix4x4 projectionMatrix,
            Vector3 cameraPosition,
            Quaternion cameraRotation,
            float nearClipPlane,
            float farClipPlane,
            Vector3 worldPoint,
            float viewportPadding)
        {
            Vector3 cameraForward = cameraRotation * Vector3.forward;
            float depth = Vector3.Dot(worldPoint - cameraPosition, cameraForward);
            if (depth <= nearClipPlane || depth >= farClipPlane)
            {
                return false;
            }

            // Unity's camera projection expects OpenGL-style view space where forward is -Z.
            Matrix4x4 cameraToWorld = Matrix4x4.TRS(cameraPosition, cameraRotation, Vector3.one);
            Matrix4x4 worldToCamera = Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * cameraToWorld.inverse;
            Vector4 clipPoint = projectionMatrix * (worldToCamera * new Vector4(worldPoint.x, worldPoint.y, worldPoint.z, 1f));
            if (Mathf.Abs(clipPoint.w) <= 0.0001f)
            {
                return false;
            }

            float vx = ((clipPoint.x / clipPoint.w) + 1f) * 0.5f;
            float vy = ((clipPoint.y / clipPoint.w) + 1f) * 0.5f;
            float pad = Mathf.Clamp(viewportPadding, 0f, 0.45f);
            return vx >= pad && vx <= 1f - pad && vy >= pad && vy <= 1f - pad;
        }

        public static float Damp(float current, float target, float responsiveness, float deltaTime)
        {
            float t = 1f - Mathf.Exp(-Mathf.Max(0.01f, responsiveness) * Mathf.Max(0f, deltaTime));
            return Mathf.Lerp(current, target, t);
        }

        public static float DampAngle(float currentDegrees, float targetDegrees, float responsiveness, float deltaTime)
        {
            float t = 1f - Mathf.Exp(-Mathf.Max(0.01f, responsiveness) * Mathf.Max(0f, deltaTime));
            return Mathf.LerpAngle(currentDegrees, targetDegrees, t);
        }

        public static Vector3 Damp(Vector3 current, Vector3 target, float responsiveness, float deltaTime)
        {
            float t = 1f - Mathf.Exp(-Mathf.Max(0.01f, responsiveness) * Mathf.Max(0f, deltaTime));
            return Vector3.Lerp(current, target, t);
        }
    }
}
