using NUnit.Framework;
using UnityEngine;

/// <summary>
/// EditMode unit tests verifying the migrated RigelFrix camera invariants:
/// spherical orbit geometry, keep-in-frame framing, meter-capped cursor peek,
/// speed-adaptive follow damping, wheel/pinch zoom mapping, safe-viewport checks,
/// and damped landing dip / unsnapped hit shake.
/// </summary>
public sealed class CameraSystemTests
{
    [Test]
    public void SphericalOrbitAxes_MatchRigelFrixPitchAndLookDirection()
    {
        const float yaw = 225f;
        const float pitch = CameraOrbitMath.DefaultPitchDegrees;
        const float distance = 16f;

        CameraOrbitMath.ComputeGroundAxes(yaw, out Vector3 screenForward, out Vector3 screenRight);
        Vector3 offset = CameraOrbitMath.ComputeOrbitOffset(yaw, pitch, distance);
        Quaternion rotation = CameraOrbitMath.ComputeOrbitRotation(yaw, pitch, Vector3.zero);

        Assert.That(Vector3.Dot(screenForward, screenRight), Is.EqualTo(0f).Within(1e-5f));
        Assert.That(screenForward.y, Is.EqualTo(0f).Within(1e-5f));
        Assert.That(screenRight.y, Is.EqualTo(0f).Within(1e-5f));
        Assert.That(offset.magnitude, Is.EqualTo(distance).Within(1e-4f));

        // Camera placed at (anchor + offset) with rotation must look directly at anchor.
        Vector3 forward = rotation * Vector3.forward;
        Vector3 toAnchor = (-offset).normalized;
        Assert.That(Vector3.Dot(forward, toAnchor), Is.EqualTo(1f).Within(1e-5f));

        // RigelFrix (40, 58, 40) places camera in +X, +Y, +Z looking toward -X, -Z.
        Assert.Greater(offset.x, 0f);
        Assert.Greater(offset.y, 0f);
        Assert.Greater(offset.z, 0f);
    }

    [Test]
    public void KeepPlayerInFrame_PullsAnchorOnlyOutsideSafeExtent()
    {
        CameraOrbitMath.ComputeGroundAxes(0f, out Vector3 screenForward, out Vector3 screenRight);
        const float pitch = CameraOrbitMath.DefaultPitchDegrees;
        const float halfW = 10f;
        const float halfH = 6f;
        const float safeFraction = 0.35f; // reachX = 3.5, reachY = 2.1

        // Inside safe region: anchor must stay unchanged.
        Vector3 insideAnchor = Vector3.zero;
        Vector3 playerInside = new Vector3(2f, 0f, 1f);
        Vector3 resultInside = CameraOrbitMath.KeepPlayerInFrame(
            insideAnchor, playerInside, screenRight, screenForward, pitch, halfW, halfH, safeFraction);
        Assert.That(Vector3.Distance(resultInside, insideAnchor), Is.LessThan(1e-5f));

        // Outside safe region along +X: anchor must pull to keep player at exactly +3.5 m.
        Vector3 playerFarRight = new Vector3(8f, 0f, 0f);
        Vector3 resultRight = CameraOrbitMath.KeepPlayerInFrame(
            Vector3.zero, playerFarRight, screenRight, screenForward, pitch, halfW, halfH, safeFraction);
        Assert.That(playerFarRight.x - resultRight.x, Is.EqualTo(3.5f).Within(1e-4f));
    }

    [Test]
    public void CursorPeek_EnforcesViewportFractionAndWorldMeterCaps()
    {
        CameraOrbitMath.ComputeGroundAxes(0f, out Vector3 screenForward, out Vector3 screenRight);
        const float pitch = CameraOrbitMath.DefaultPitchDegrees;
        Vector2 fractionCaps = new Vector2(0.10f, 0.07f);
        Vector2 meterCaps = new Vector2(0.80f, 0.45f);
        float sinPitch = Mathf.Sin(pitch * Mathf.Deg2Rad);

        // Large viewport (halfW=20, halfH=12): world-meter caps (0.80 m / 0.45 m) must win.
        Vector3 widePeek = CameraOrbitMath.ComputeCursorPeekGoal(
            Vector2.one, screenRight, screenForward, pitch, 20f, 12f, fractionCaps, meterCaps, 1f);
        Assert.That(widePeek.x, Is.EqualTo(0.80f).Within(1e-4f));
        Assert.That(widePeek.z * sinPitch, Is.EqualTo(0.45f).Within(1e-4f));

        // Tight viewport (halfW=4, halfH=3): viewport fraction caps (0.40 m / 0.21 m) must win.
        Vector3 tightPeek = CameraOrbitMath.ComputeCursorPeekGoal(
            Vector2.one, screenRight, screenForward, pitch, 4f, 3f, fractionCaps, meterCaps, 1f);
        Assert.That(tightPeek.x, Is.EqualTo(0.40f).Within(1e-4f));
        Assert.That(tightPeek.z * sinPitch, Is.EqualTo(0.21f).Within(1e-4f));

        // Lock-on strength 0.35 scales peek proportionally.
        Vector3 lockOnPeek = CameraOrbitMath.ComputeCursorPeekGoal(
            Vector2.one, screenRight, screenForward, pitch, 20f, 12f, fractionCaps, meterCaps, 0.35f);
        Assert.That(lockOnPeek.x, Is.EqualTo(0.80f * 0.35f).Within(1e-4f));
    }

    [Test]
    public void FollowResponsiveness_ScalesLinearlyFrom6To18()
    {
        Assert.That(CameraOrbitMath.ComputeFollowResponsiveness(0f, 8f, 6f, 18f), Is.EqualTo(6f).Within(1e-4f));
        Assert.That(CameraOrbitMath.ComputeFollowResponsiveness(4f, 8f, 6f, 18f), Is.EqualTo(12f).Within(1e-4f));
        Assert.That(CameraOrbitMath.ComputeFollowResponsiveness(12f, 8f, 6f, 18f), Is.EqualTo(18f).Within(1e-4f));
    }

    [Test]
    public void WheelZoomAndCoverageConversion_MatchRigelFrixBounds()
    {
        // Positive Unity scroll (wheel up / zoom in) shrinks coverage factor (< 1).
        float zoomInCoverage = CameraZoomController.ComputeWheelCoverageFactor(120f, 0.0015f);
        float zoomOutCoverage = CameraZoomController.ComputeWheelCoverageFactor(-120f, 0.0015f);
        Assert.Less(zoomInCoverage, 1f);
        Assert.Greater(zoomOutCoverage, 1f);
        Assert.That(zoomInCoverage * zoomOutCoverage, Is.EqualTo(1f).Within(1e-5f));

        // RigelFrix magnification bounds 0.7..1.7 map cleanly to 1.4286..0.5882 coverage multipliers.
        Assert.That(CameraOrbitMath.MagnificationToCoverageMultiplier(1.7f), Is.EqualTo(0.588235f).Within(1e-4f));
        Assert.That(CameraOrbitMath.MagnificationToCoverageMultiplier(0.7f), Is.EqualTo(1.428571f).Within(1e-4f));

        // Unity 6 InputSystem normalized notch scroll (+-1.0) scales to browser WheelEvent units (+-120),
        // while already-scaled raw pixel deltas stay untouched.
        Assert.That(CameraInputHandler.NormalizeScrollWheelToPixelUnits(1f), Is.EqualTo(120f).Within(1e-4f));
        Assert.That(CameraInputHandler.NormalizeScrollWheelToPixelUnits(-1f), Is.EqualTo(-120f).Within(1e-4f));
        Assert.That(CameraInputHandler.NormalizeScrollWheelToPixelUnits(120f), Is.EqualTo(120f).Within(1e-4f));
        Assert.That(CameraInputHandler.NormalizeScrollWheelToPixelUnits(0f), Is.EqualTo(0f).Within(1e-6f));
    }

    [Test]
    public void SafeViewportCheck_EnforcesPaddingAndClipPlanes()
    {
        const float orthoSize = 5f;
        const float aspect = 16f / 9f;
        const float near = 0.1f;
        const float far = 50f;
        Matrix4x4 proj = Matrix4x4.Ortho(-orthoSize * aspect, orthoSize * aspect, -orthoSize, orthoSize, near, far);
        Vector3 camPos = new Vector3(0f, 0f, -10f);
        Quaternion camRot = Quaternion.identity;

        Assert.IsTrue(CameraOrbitMath.IsPointInSafeViewport(proj, camPos, camRot, near, far, Vector3.zero, 0.08f));
        Assert.IsFalse(CameraOrbitMath.IsPointInSafeViewport(proj, camPos, camRot, near, far, new Vector3(0f, 4.9f, 0f), 0.08f));
        Assert.IsFalse(CameraOrbitMath.IsPointInSafeViewport(proj, camPos, camRot, near, far, new Vector3(0f, 0f, -11f), 0.08f));
        Assert.IsFalse(CameraOrbitMath.IsPointInSafeViewport(proj, camPos, camRot, near, far, new Vector3(0f, 0f, 60f), 0.08f));
    }

    [Test]
    public void ImpulseFeedback_EvaluatesDipAndUnsnappedShakeAndRespectsReducedMotion()
    {
        GameObject host = new GameObject("CameraImpulseTestHost");
        try
        {
            CameraImpulseFeedback feedback = host.AddComponent<CameraImpulseFeedback>();
            feedback.AddVerticalImpact(0.24f);
            feedback.AddShake(0.30f);

            feedback.StepAndEvaluate(
                Quaternion.identity,
                0.1f,
                reducedMotion: false,
                out Vector3 snapped,
                out Vector3 unsnapped,
                deterministicShakeSample: new Vector2(0.5f, -0.5f));

            // Vertical landing dip defaults to snapped -0.45 * 0.24 = -0.108 m, no X/Z rattle.
            Assert.That(snapped.x, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(snapped.y, Is.EqualTo(-0.24f * 0.45f).Within(1e-4f));
            Assert.That(snapped.z, Is.EqualTo(0f).Within(1e-5f));

            // Screen shake defaults to unsnapped camera-plane XY.
            Assert.That(unsnapped.x, Is.EqualTo(0.15f).Within(1e-4f));
            Assert.That(unsnapped.y, Is.EqualTo(-0.15f).Within(1e-4f));
            Assert.That(feedback.CurrentShakeAmplitude, Is.EqualTo(0.30f - 0.18f).Within(1e-4f));

            // Reduced motion suppresses and resets both channels immediately.
            feedback.StepAndEvaluate(Quaternion.identity, 0.1f, reducedMotion: true, out snapped, out unsnapped);
            Assert.That(snapped, Is.EqualTo(Vector3.zero));
            Assert.That(unsnapped, Is.EqualTo(Vector3.zero));
            Assert.IsFalse(feedback.HasActiveFeedback);
        }
        finally
        {
            Object.DestroyImmediate(host);
        }
    }
}
