using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace EtherealStar.CameraRig.Tests
{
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

        private static CameraPlayerSnapshot MakePlayer(
            Vector3 pos,
            Vector3 moveDir = default,
            float speed = 0f,
            Vector3 facing = default,
            bool dodging = false,
            bool attacking = false,
            Transform manualLock = null,
            Vector3 manualLockFocus = default)
        {
            Vector3 normMove = moveDir.sqrMagnitude > 1e-4f ? moveDir.normalized : Vector3.zero;
            Vector3 normFace = facing.sqrMagnitude > 1e-4f ? facing.normalized : Vector3.forward;
            return new CameraPlayerSnapshot
            {
                Position = pos,
                FocusPoint = pos,
                PlanarVelocity = normMove * speed,
                MoveDirection = normMove,
                FacingDirection = normFace,
                PlanarSpeed = speed,
                IsDodging = dodging,
                DodgeDirection = dodging ? normMove : Vector3.zero,
                IsAttacking = attacking,
                AttackDirection = attacking ? normFace : Vector3.zero,
                HasManualLockOn = manualLock != null,
                ManualLockTarget = manualLock,
                ManualLockFocusPoint = manualLockFocus,
            };
        }

        private static CameraCombatActorSnapshot MakeEnemy(
            int id,
            Transform tr,
            Vector3 pos,
            CameraEnemyAwareness awareness,
            bool imminentThreat = false,
            float urgency = 0f,
            Vector3? threatWorldPos = null,
            bool isBoss = false)
        {
            Vector3 focus = pos + Vector3.up * 1.5f;
            return new CameraCombatActorSnapshot
            {
                ActorId = id,
                ActorTransform = tr,
                FocusPoint = focus,
                Velocity = Vector3.zero,
                BodyRadius = isBoss ? 1.1f : 0.6f,
                BodyHeight = isBoss ? 3.2f : 2.0f,
                Awareness = awareness,
                HasImminentThreat = imminentThreat,
                ThreatUrgency01 = urgency,
                ThreatWorldPos = threatWorldPos ?? focus,
                IsBoss = isBoss,
            };
        }

        [Test]
        public void ContextCamera_Scenario1And2_ExplorationIgnoresDistantEnemiesAndAnticipatesAwareEnemy()
        {
            GameObject host = new GameObject("ContextCameraTest_S12");
            GameObject enemyGo = new GameObject("Enemy_S12");
            try
            {
                CameraContextDirector director = host.AddComponent<CameraContextDirector>();
                CameraContextSettings cfg = new CameraContextSettings();
                var actors = new List<CameraCombatActorSnapshot>();

                // Scenario 1: Exploring freely with no nearby aware enemies (distant enemy at 40m ignored)
                actors.Add(MakeEnemy(1, enemyGo.transform, new Vector3(0f, 0f, 40f), CameraEnemyAwareness.Unaware));
                CameraPlayerSnapshot exploring = MakePlayer(Vector3.zero, Vector3.right, speed: 6.5f, facing: Vector3.right);
                CameraContextOutput outExplore = default;
                for (int i = 0; i < 30; i++)
                {
                    outExplore = director.EvaluateStep(exploring, actors, 225f, CameraOrbitMath.DefaultPitchDegrees, 13.7f, 7.75f, false, false, 1f / 60f, cfg);
                }

                Assert.AreEqual(CameraContextState.Exploration, outExplore.State);
                Assert.AreEqual(CameraFocusMode.AwarenessOnly, outExplore.FocusMode);
                Assert.Greater(outExplore.SmoothedAnchorOffset.x, 0.5f, "Exploration should smoothly look ahead in Niko's movement direction.");
                Assert.That(outExplore.DesiredZoomMultiplier, Is.EqualTo(1f).Within(0.02f));
                Assert.IsFalse(outExplore.HasSoftYawGoal, "Exploration must not apply unsolicited soft yaw.");

                // Scenario 2: Enemy becomes Aware of Niko (combat initiation anticipation — gradual, no snap)
                actors[0] = MakeEnemy(1, enemyGo.transform, new Vector3(0f, 0f, 12f), CameraEnemyAwareness.Aware, isBoss: true);
                CameraPlayerSnapshot standing = MakePlayer(Vector3.zero, Vector3.zero, 0f, Vector3.forward);
                CameraContextOutput firstTick = director.EvaluateStep(standing, actors, 225f, CameraOrbitMath.DefaultPitchDegrees, 13.7f, 7.75f, false, false, 1f / 60f, cfg);
                Assert.AreEqual(CameraContextState.EncounterAnticipation, firstTick.State);
                Assert.AreEqual(CameraFocusMode.SoftFocus, firstTick.FocusMode);

                CameraContextOutput settled = firstTick;
                for (int i = 0; i < 45; i++)
                {
                    settled = director.EvaluateStep(standing, actors, 225f, CameraOrbitMath.DefaultPitchDegrees, 13.7f, 7.75f, false, false, 1f / 60f, cfg);
                }

                Assert.Greater(settled.SmoothedAnchorOffset.z, firstTick.SmoothedAnchorOffset.z + 0.8f,
                    "Anticipation should gradually shift focus toward the newly aware enemy rather than snapping on frame 1.");
                Assert.Greater(settled.SmoothedAnchorOffset.z, 1.5f);
            }
            finally
            {
                Object.DestroyImmediate(enemyGo);
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void ContextCamera_Scenario3_OneOnOneDuelFramesBothAndBoundsZoomAcrossDistance()
        {
            GameObject host = new GameObject("ContextCameraTest_S3");
            GameObject bossGo = new GameObject("Boss_S3");
            try
            {
                CameraContextDirector director = host.AddComponent<CameraContextDirector>();
                CameraContextSettings cfg = new CameraContextSettings();
                var actors = new List<CameraCombatActorSnapshot>
                {
                    MakeEnemy(10, bossGo.transform, new Vector3(0f, 0f, 3.5f), CameraEnemyAwareness.Engaged, isBoss: true)
                };

                // Close quarters 1v1 duel
                CameraPlayerSnapshot player = MakePlayer(Vector3.zero, Vector3.zero, 0f, Vector3.forward);
                CameraContextOutput closeOut = default;
                for (int i = 0; i < 60; i++)
                {
                    closeOut = director.EvaluateStep(player, actors, 0f, CameraOrbitMath.DefaultPitchDegrees, 11.5f, 6.5f, false, false, 1f / 60f, cfg);
                }

                Assert.AreEqual(CameraContextState.DuelOneOnOne, closeOut.State);
                Assert.AreEqual(CameraFocusMode.SoftFocus, closeOut.FocusMode);
                Assert.Greater(closeOut.SmoothedAnchorOffset.z, 0.8f, "1v1 duel must pull anchor toward midpoint between Niko and boss.");
                Assert.LessOrEqual(closeOut.DesiredZoomMultiplier, 1.02f, "Close 1v1 should stay comfortably intimate.");
                Assert.IsFalse(closeOut.HasSoftYawGoal, "Unlocked 1v1 must preserve player's manual camera angle without unsolicited auto-yaw.");

                // Separate far apart (18m) -> zoom widens smoothly to keep both visible, strictly capped by maxCombatZoomOutMultiplier
                actors[0] = MakeEnemy(10, bossGo.transform, new Vector3(0f, 0f, 18f), CameraEnemyAwareness.Engaged, isBoss: true);
                CameraContextOutput farOut = default;
                for (int i = 0; i < 90; i++)
                {
                    farOut = director.EvaluateStep(player, actors, 45f, CameraOrbitMath.DefaultPitchDegrees, 11.5f, 6.5f, false, false, 1f / 60f, cfg);
                }

                Assert.AreEqual(CameraContextState.DuelOneOnOne, farOut.State);
                Assert.Greater(farOut.DesiredZoomMultiplier, closeOut.DesiredZoomMultiplier + 0.10f,
                    "Separating in 1v1 must adapt orthographic framing wider.");
                Assert.LessOrEqual(farOut.DesiredZoomMultiplier, cfg.maxCombatZoomOutMultiplier + 0.001f,
                    "Combat zoom-out must never exceed maxCombatZoomOutMultiplier even at wide separation.");
                Assert.LessOrEqual(farOut.SmoothedAnchorOffset.magnitude, cfg.maxTargetFramingPullMeters + 0.05f,
                    "Framing pull must stay bounded so Niko never drifts too far off center.");
            }
            finally
            {
                Object.DestroyImmediate(bossGo);
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void ContextCamera_Scenario4And5_DodgeAndRearOffAxisThreatRespondWithoutForcingLockOn()
        {
            GameObject host = new GameObject("ContextCameraTest_S45");
            GameObject attackerGo = new GameObject("RearAttacker_S45");
            try
            {
                CameraContextDirector director = host.AddComponent<CameraContextDirector>();
                CameraContextSettings cfg = new CameraContextSettings();

                // Attacker behind & to the left of Niko (-X, -Z) while camera looks +Z (yaw=0) and Niko faces +Z (NO manual lock-on!)
                Vector3 rearThreatPos = new Vector3(-4.5f, 1.4f, -4.5f);
                var actors = new List<CameraCombatActorSnapshot>
                {
                    MakeEnemy(20, attackerGo.transform, new Vector3(-5f, 0f, -5f), CameraEnemyAwareness.Attacking, imminentThreat: true, urgency: 0.85f, threatWorldPos: rearThreatPos)
                };

                // Scenario 5: Off-axis rear attack detected even without manual lock-on
                CameraPlayerSnapshot dodgingRight = MakePlayer(Vector3.zero, Vector3.right, speed: 5f, facing: Vector3.forward, dodging: true);
                CameraContextOutput dodgeOut = default;
                for (int i = 0; i < 15; i++)
                {
                    dodgeOut = director.EvaluateStep(dodgingRight, actors, 0f, CameraOrbitMath.DefaultPitchDegrees, 13.7f, 7.75f, false, false, 1f / 60f, cfg);
                }

                Assert.AreEqual(CameraContextState.ThreatDodgeResponse, dodgeOut.State);
                Assert.AreEqual(CameraFocusMode.SoftFocus, dodgeOut.FocusMode, "Threat response must NOT force ManualLockOn.");
                Assert.Less(dodgeOut.SmoothedAnchorOffset.z, -0.5f, "Focus must shift toward the rear threat source.");
                Assert.IsFalse(dodgeOut.HasSoftYawGoal, "Incoming off-axis threat must communicate danger via framing without forcing unlocked yaw rotation.");

                // After threat passes and hold expires, camera smoothly returns to normal DuelOneOnOne composition
                actors[0] = MakeEnemy(20, attackerGo.transform, new Vector3(-5f, 0f, -5f), CameraEnemyAwareness.Engaged, imminentThreat: false, urgency: 0.2f);
                CameraPlayerSnapshot postDodge = MakePlayer(Vector3.zero, Vector3.zero, 0f, Vector3.forward, dodging: false);
                CameraContextOutput recovered = default;
                for (int i = 0; i < 60; i++)
                {
                    recovered = director.EvaluateStep(postDodge, actors, 0f, CameraOrbitMath.DefaultPitchDegrees, 13.7f, 7.75f, false, false, 1f / 60f, cfg);
                }

                Assert.AreEqual(CameraContextState.DuelOneOnOne, recovered.State,
                    "Camera must return smoothly to regular combat framing once the threat response expires.");
            }
            finally
            {
                Object.DestroyImmediate(attackerGo);
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void ContextCamera_Scenario6_MultiEnemyPrioritizesActiveAttackerWithHysteresisAndBoundedFrame()
        {
            GameObject host = new GameObject("ContextCameraTest_S6");
            GameObject enemyA = new GameObject("EnemyA_Flanker");
            GameObject enemyB = new GameObject("EnemyB_Attacker");
            GameObject enemyC = new GameObject("EnemyC_Distant");
            try
            {
                CameraContextDirector director = host.AddComponent<CameraContextDirector>();
                CameraContextSettings cfg = new CameraContextSettings();
                CameraPlayerSnapshot player = MakePlayer(Vector3.zero, Vector3.zero, 0f, Vector3.forward);

                // Start engaged with Enemy A (close) and Enemy B (slightly farther)
                var actors = new List<CameraCombatActorSnapshot>
                {
                    MakeEnemy(101, enemyA.transform, new Vector3(4f, 0f, 0f), CameraEnemyAwareness.Engaged),
                    MakeEnemy(102, enemyB.transform, new Vector3(-6f, 0f, 4f), CameraEnemyAwareness.Engaged),
                    MakeEnemy(103, enemyC.transform, new Vector3(0f, 0f, 20f), CameraEnemyAwareness.Engaged),
                };

                CameraContextOutput out1 = director.EvaluateStep(player, actors, 225f, CameraOrbitMath.DefaultPitchDegrees, 13.7f, 7.75f, false, false, 1f / 60f, cfg);
                Assert.AreEqual(CameraContextState.MultiEnemyCombat, out1.State);
                Assert.AreEqual(enemyA.transform, out1.PrimaryFocusEnemy, "Closest engaged enemy A should start as primary focus.");

                // Enemy B moves slightly closer than A (non-imminent) inside cooldown -> hysteresis prevents ping-ponging!
                actors[1] = MakeEnemy(102, enemyB.transform, new Vector3(-3.8f, 0f, 0f), CameraEnemyAwareness.Engaged);
                CameraContextOutput outHyst = director.EvaluateStep(player, actors, 225f, CameraOrbitMath.DefaultPitchDegrees, 13.7f, 7.75f, false, false, 0.1f, cfg);
                Assert.AreEqual(enemyA.transform, outHyst.PrimaryFocusEnemy, "Hysteresis must stop rapid focus ping-ponging on minor movement.");

                // Now Enemy B launches an imminent attack -> immediate threat priority switch!
                actors[1] = MakeEnemy(102, enemyB.transform, new Vector3(-5f, 0f, 3f), CameraEnemyAwareness.Attacking, imminentThreat: true, urgency: 0.90f);
                CameraContextOutput outAttack = director.EvaluateStep(player, actors, 225f, CameraOrbitMath.DefaultPitchDegrees, 13.7f, 7.75f, false, false, 0.05f, cfg);
                Assert.AreEqual(enemyB.transform, outAttack.PrimaryFocusEnemy, "An enemy with an imminent attack must take focus priority.");
                Assert.LessOrEqual(outAttack.DesiredZoomMultiplier, cfg.maxCombatZoomOutMultiplier + 0.001f,
                    "Multi-enemy combat must not zoom excessively to fit distant Enemy C.");
            }
            finally
            {
                Object.DestroyImmediate(enemyA);
                Object.DestroyImmediate(enemyB);
                Object.DestroyImmediate(enemyC);
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void ContextCamera_Scenario7And8_PursuitAndRetreatRespectMovementDirection()
        {
            GameObject host = new GameObject("ContextCameraTest_S78");
            GameObject enemyGo = new GameObject("Enemy_S78");
            try
            {
                CameraContextDirector director = host.AddComponent<CameraContextDirector>();
                CameraContextSettings cfg = new CameraContextSettings();
                var actors = new List<CameraCombatActorSnapshot>
                {
                    MakeEnemy(30, enemyGo.transform, new Vector3(0f, 0f, 10f), CameraEnemyAwareness.Engaged)
                };

                // Scenario 8: Chasing enemy (+Z toward enemy at +10 Z)
                CameraPlayerSnapshot chasing = MakePlayer(Vector3.zero, Vector3.forward, speed: 7.5f, facing: Vector3.forward);
                CameraContextOutput pursueOut = default;
                for (int i = 0; i < 45; i++)
                {
                    pursueOut = director.EvaluateStep(chasing, actors, 0f, CameraOrbitMath.DefaultPitchDegrees, 13.7f, 7.75f, false, false, 1f / 60f, cfg);
                }

                Assert.AreEqual(CameraContextState.Pursuit, pursueOut.State);
                Assert.Greater(pursueOut.SmoothedAnchorOffset.z, 2.0f, "Pursuit must frame generously ahead along the chase.");

                // Scenario 7: Running away from pursuing enemy (-Z away from enemy at +10 Z)
                CameraPlayerSnapshot retreating = MakePlayer(Vector3.zero, Vector3.back, speed: 8.0f, facing: Vector3.back);
                CameraContextOutput retreatOut = default;
                for (int i = 0; i < 60; i++)
                {
                    retreatOut = director.EvaluateStep(retreating, actors, 0f, CameraOrbitMath.DefaultPitchDegrees, 13.7f, 7.75f, false, false, 1f / 60f, cfg);
                }

                Assert.AreEqual(CameraContextState.Retreat, retreatOut.State);
                Assert.Less(retreatOut.SmoothedAnchorOffset.z, pursueOut.SmoothedAnchorOffset.z - 2.0f,
                    "Retreat must shift framing in the escape direction so camera does not work against fleeing.");
                Assert.IsFalse(retreatOut.HasSoftYawGoal, "Retreat must not hijack yaw while running away.");
            }
            finally
            {
                Object.DestroyImmediate(enemyGo);
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void ContextCamera_Scenario9And10_ManualLockToggleAttackStabilityOrbitYieldAndDisengagement()
        {
            GameObject host = new GameObject("ContextCameraTest_S910");
            GameObject bossGo = new GameObject("Boss_S910");
            try
            {
                CameraContextDirector director = host.AddComponent<CameraContextDirector>();
                CameraContextSettings cfg = new CameraContextSettings();
                var actors = new List<CameraCombatActorSnapshot>
                {
                    MakeEnemy(40, bossGo.transform, new Vector3(0f, 0f, 6f), CameraEnemyAwareness.Engaged, isBoss: true)
                };

                // Scenario 9a: Manual Lock-On ON vs OFF distinction
                CameraPlayerSnapshot lockedPlayer = MakePlayer(Vector3.zero, Vector3.zero, 0f, Vector3.forward, manualLock: bossGo.transform, manualLockFocus: bossGo.transform.position);
                CameraContextOutput lockedOut = director.EvaluateStep(lockedPlayer, actors, 0f, CameraOrbitMath.DefaultPitchDegrees, 13.7f, 7.75f, false, false, 1f / 60f, cfg);
                Assert.AreEqual(CameraFocusMode.ManualLockOn, lockedOut.FocusMode);
                Assert.IsFalse(lockedOut.HasSoftYawGoal, "Soft yaw must yield to deliberate manual lock-on.");

                // Scenario 9b: Manual Lock-On OFF -> SoftFocus + PlayerAttackFocus stabilizes camera during combos
                CameraPlayerSnapshot attackingPlayer = MakePlayer(Vector3.zero, Vector3.zero, 0f, Vector3.forward, attacking: true);
                CameraContextOutput attackOut = director.EvaluateStep(attackingPlayer, actors, 0f, CameraOrbitMath.DefaultPitchDegrees, 13.7f, 7.75f, false, false, 1f / 60f, cfg);
                Assert.AreEqual(CameraFocusMode.SoftFocus, attackOut.FocusMode);
                Assert.AreEqual(CameraContextState.PlayerAttackFocus, attackOut.State);
                Assert.Less(attackOut.FollowResponsivenessScale, 1f, "Attacking should calm camera responsiveness for strike readability.");

                // Scenario 9c: Manual RMB orbit immediately suppresses soft yaw assist
                CameraPlayerSnapshot idleDuel = MakePlayer(Vector3.zero, Vector3.zero, 0f, Vector3.forward);
                CameraContextOutput orbitYieldOut = director.EvaluateStep(idleDuel, actors, 0f, CameraOrbitMath.DefaultPitchDegrees, 13.7f, 7.75f, manualOrbitActive: true, false, 1f / 60f, cfg);
                Assert.IsFalse(orbitYieldOut.HasSoftYawGoal, "Manual player orbit must immediately suppress soft yaw.");

                // Scenario 10: Enemy stops engaging -> enters Disengaging grace period first, then returns smoothly to Exploration
                actors.Clear();
                CameraContextOutput justEnded = director.EvaluateStep(idleDuel, actors, 225f, CameraOrbitMath.DefaultPitchDegrees, 13.7f, 7.75f, false, false, 0.1f, cfg);
                Assert.AreEqual(CameraContextState.Disengaging, justEnded.State,
                    "Combat end must enter Disengaging grace state rather than snapping immediately to Exploration.");

                CameraContextOutput afterGrace = justEnded;
                for (int i = 0; i < 40; i++)
                {
                    afterGrace = director.EvaluateStep(idleDuel, actors, 225f, CameraOrbitMath.DefaultPitchDegrees, 13.7f, 7.75f, false, false, 0.08f, cfg);
                }

                Assert.AreEqual(CameraContextState.Exploration, afterGrace.State, "After grace expires, camera must return cleanly to Exploration.");
                Assert.AreEqual(CameraFocusMode.AwarenessOnly, afterGrace.FocusMode);
                Assert.That(afterGrace.DesiredZoomMultiplier, Is.EqualTo(1f).Within(0.02f));
            }
            finally
            {
                Object.DestroyImmediate(bossGo);
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void ContextCamera_GunnerRapidFireAndChainedDodges_StayCalmWithoutAnchorWhipOrYawPingPong()
        {
            GameObject host = new GameObject("ContextCameraTest_GunnerCalm");
            GameObject gunnerGo = new GameObject("Gunner_Calm");
            try
            {
                CameraContextDirector director = host.AddComponent<CameraContextDirector>();
                CameraContextSettings cfg = new CameraContextSettings();
                Vector3 gunnerPos = new Vector3(0f, 0f, 12f);

                // Settle into 1v1 combat facing the gunner at a comfortable three-quarter camera angle (yaw = 26 deg)
                var actors = new List<CameraCombatActorSnapshot>
                {
                    MakeEnemy(50, gunnerGo.transform, gunnerPos, CameraEnemyAwareness.Attacking, imminentThreat: false, urgency: 0.55f)
                };
                CameraPlayerSnapshot idleFacing = MakePlayer(Vector3.zero, Vector3.zero, 0f, Vector3.forward);
                CameraContextOutput prev = default;
                for (int i = 0; i < 60; i++)
                {
                    prev = director.EvaluateStep(idleFacing, actors, 26f, CameraOrbitMath.DefaultPitchDegrees, 13.7f, 7.75f, false, false, 1f / 60f, cfg);
                }

                // Simulate 3 consecutive 0.48s gunner shots with alternating left/right/back dodges
                float maxFrameAnchorJump = 0f;
                float minZoom = prev.DesiredZoomMultiplier;
                float maxZoom = prev.DesiredZoomMultiplier;
                bool anyUnsolicitedYawAssist = false;

                for (int frame = 0; frame < 90; frame++)
                {
                    int cycleFrame = frame % 29; // ~0.48s per shot at 60 fps
                    bool bulletInWindow = cycleFrame >= 14 && cycleFrame <= 28;
                    bool dodgingNow = cycleFrame >= 20 && cycleFrame <= 27;
                    Vector3 dodgeDir = (frame / 29) switch
                    {
                        0 => Vector3.left,
                        1 => Vector3.right,
                        _ => Vector3.back,
                    };

                    actors[0] = MakeEnemy(
                        50,
                        gunnerGo.transform,
                        gunnerPos,
                        CameraEnemyAwareness.Attacking,
                        imminentThreat: bulletInWindow,
                        urgency: bulletInWindow ? 0.90f : 0.55f,
                        threatWorldPos: gunnerPos + Vector3.up * 1.5f);

                    CameraPlayerSnapshot p = MakePlayer(
                        Vector3.zero,
                        dodgingNow ? dodgeDir : Vector3.zero,
                        dodgingNow ? 8.5f : 0f,
                        Vector3.forward,
                        dodging: dodgingNow);

                    CameraContextOutput cur = director.EvaluateStep(p, actors, 26f, CameraOrbitMath.DefaultPitchDegrees, 13.7f, 7.75f, false, false, 1f / 60f, cfg);
                    maxFrameAnchorJump = Mathf.Max(maxFrameAnchorJump, Vector3.Distance(cur.SmoothedAnchorOffset, prev.SmoothedAnchorOffset));
                    minZoom = Mathf.Min(minZoom, cur.DesiredZoomMultiplier);
                    maxZoom = Mathf.Max(maxZoom, cur.DesiredZoomMultiplier);
                    if (cur.HasSoftYawGoal)
                    {
                        anyUnsolicitedYawAssist = true;
                    }

                    prev = cur;
                }

                Assert.Less(maxFrameAnchorJump, 0.08f, "Chained dodges against a frontal gunner must never whip the camera anchor.");
                Assert.Less(maxZoom - minZoom, 0.06f, "Chained dodges against a frontal gunner must not pump orthographic zoom.");
                Assert.IsFalse(anyUnsolicitedYawAssist, "Frontal gunner inside comfortable yaw deadzone must not ping-pong camera yaw during dodges.");
            }
            finally
            {
                Object.DestroyImmediate(gunnerGo);
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void ContextCamera_EncounterPrepUsesAvailableScreenSpaceBeforeZoomingOrEnteringFreeAim()
        {
            GameObject host = new GameObject("ContextCameraTest_EncounterPrep");
            GameObject gunnerGo = new GameObject("Gunner_EncounterPrep");
            try
            {
                CameraContextDirector director = host.AddComponent<CameraContextDirector>();
                CameraContextSettings cfg = new CameraContextSettings();
                const float halfW = 13.7f;
                const float halfH = 7.75f;
                const float baseSafe = 0.35f;

                // --- Case A (Scenarios 1 & 2): Enemy at 11.5m fits inside expanded 1.0x screen coverage without zooming ---
                var actors = new List<CameraCombatActorSnapshot>
                {
                    MakeEnemy(70, gunnerGo.transform, new Vector3(0f, 0f, 40f), CameraEnemyAwareness.Unaware)
                };
                CameraPlayerSnapshot exploring = MakePlayer(Vector3.zero, Vector3.right, speed: 5.5f, facing: Vector3.right);
                CameraContextOutput exploreOut = default;
                for (int i = 0; i < 15; i++)
                {
                    exploreOut = director.EvaluateStep(exploring, actors, 0f, CameraOrbitMath.DefaultPitchDegrees, halfW, halfH, false, false, 1f / 60f, cfg, baseSafe);
                }
                Assert.AreEqual(CameraContextState.Exploration, exploreOut.State);
                Assert.That(exploreOut.EffectiveSafeExtentFraction, Is.EqualTo(baseSafe).Within(0.01f));

                // Enemy detects Niko at 11.5m along camera forward (outside 0.35 exploration framing, inside 0.66 combat coverage at 1.0x zoom)
                actors[0] = MakeEnemy(70, gunnerGo.transform, new Vector3(0f, 0f, 11.5f), CameraEnemyAwareness.Engaged);
                CameraPlayerSnapshot standing = MakePlayer(Vector3.zero, Vector3.zero, 0f, Vector3.forward);

                CameraContextOutput firstDetect = director.EvaluateStep(standing, actors, 0f, CameraOrbitMath.DefaultPitchDegrees, halfW, halfH, false, false, 1f / 60f, cfg, baseSafe);
                Assert.AreEqual(CameraContextState.EncounterAnticipation, firstDetect.State,
                    "Newly detected enemy outside comfortable framing must enter EncounterAnticipation before Free-Aim.");
                Assert.Greater(firstDetect.EffectiveSafeExtentFraction, baseSafe,
                    "Camera must immediately begin expanding available screen coverage on detection.");

                CameraContextOutput settledMedium = firstDetect;
                float peakZoomMedium = firstDetect.DesiredZoomMultiplier;
                for (int i = 0; i < 60; i++)
                {
                    settledMedium = director.EvaluateStep(standing, actors, 0f, CameraOrbitMath.DefaultPitchDegrees, halfW, halfH, false, false, 1f / 60f, cfg, baseSafe);
                    peakZoomMedium = Mathf.Max(peakZoomMedium, settledMedium.DesiredZoomMultiplier);
                }

                Assert.AreEqual(CameraContextState.DuelOneOnOne, settledMedium.State,
                    "Once both characters fit comfortably within expanded screen coverage, camera must transition into Free-Aim (DuelOneOnOne).");
                Assert.Greater(settledMedium.EffectiveSafeExtentFraction, 0.58f,
                    "Combat framing must utilize expanded comfortable screen coverage instead of staying cramped at 0.35.");
                Assert.LessOrEqual(peakZoomMedium, 1.02f,
                    "When both characters already fit comfortably in available screen coverage, camera must NOT zoom out unnecessarily.");

                // --- Case B (Scenario 3): Far Gunner at 18m expands screen space FIRST, then gradually adjusts zoom, then enters Free-Aim ---
                director.ResetState();
                actors[0] = MakeEnemy(71, gunnerGo.transform, new Vector3(0f, 0f, 18f), CameraEnemyAwareness.Engaged);

                CameraContextOutput earlyPrep = default;
                for (int i = 0; i < 6; i++) // 0.10s into detection
                {
                    earlyPrep = director.EvaluateStep(standing, actors, 0f, CameraOrbitMath.DefaultPitchDegrees, halfW, halfH, false, false, 1f / 60f, cfg, baseSafe);
                }
                Assert.AreEqual(CameraContextState.EncounterAnticipation, earlyPrep.State,
                    "Far Gunner detection must stay in EncounterAnticipation while expanding screen space first.");
                Assert.Greater(earlyPrep.EffectiveSafeExtentFraction, baseSafe + 0.04f,
                    "Early EncounterAnticipation must expand available screen coverage first.");
                Assert.LessOrEqual(earlyPrep.DesiredZoomMultiplier, 1.02f,
                    "Early EncounterAnticipation must expand screen coverage before zooming out.");

                CameraContextOutput settledFar = earlyPrep;
                for (int i = 0; i < 75; i++)
                {
                    settledFar = director.EvaluateStep(standing, actors, 0f, CameraOrbitMath.DefaultPitchDegrees, halfW, halfH, false, false, 1f / 60f, cfg, baseSafe);
                }
                Assert.AreEqual(CameraContextState.DuelOneOnOne, settledFar.State,
                    "After expanding screen coverage and adjusting zoom, camera must transition smoothly into Free-Aim.");
                Assert.Greater(settledFar.DesiredZoomMultiplier, 1.08f,
                    "Far Gunner that cannot fit at 1.0x must gradually adjust orthographic zoom outward.");
                Assert.LessOrEqual(settledFar.DesiredZoomMultiplier, cfg.maxCombatZoomOutMultiplier + 0.001f);
                CameraOrbitMath.ComputeGroundAxes(0f, out Vector3 fwd, out Vector3 right);
                Assert.IsTrue(
                    CameraContextMath.ArePlayerAndEnemyFramedComfortably(
                        standing.FocusPoint,
                        actors[0],
                        settledFar.SmoothedAnchorOffset,
                        right,
                        fwd,
                        CameraOrbitMath.DefaultPitchDegrees,
                        halfW,
                        halfH,
                        settledFar.DesiredZoomMultiplier,
                        cfg),
                    "Both Niko and the 18m Gunner must sit comfortably inside the viewport once framing settles.");

                // --- Case C (Scenario 4): Immediate projectile + dodge during EncounterAnticipation never waits for Free-Aim transition ---
                director.ResetState();
                actors[0] = MakeEnemy(72, gunnerGo.transform, new Vector3(0f, 0f, 18f), CameraEnemyAwareness.Attacking, imminentThreat: true, urgency: 0.95f, threatWorldPos: new Vector3(0f, 1.4f, 18f));
                CameraContextOutput tick0 = director.EvaluateStep(standing, actors, 0f, CameraOrbitMath.DefaultPitchDegrees, halfW, halfH, false, false, 1f / 60f, cfg, baseSafe);
                Assert.AreEqual(CameraContextState.EncounterAnticipation, tick0.State);

                CameraPlayerSnapshot dodgingEarly = MakePlayer(Vector3.zero, Vector3.right, speed: 6f, facing: Vector3.forward, dodging: true);
                CameraContextOutput dodgeMidPrep = director.EvaluateStep(dodgingEarly, actors, 0f, CameraOrbitMath.DefaultPitchDegrees, halfW, halfH, false, false, 1f / 60f, cfg, baseSafe);
                Assert.AreEqual(CameraContextState.ThreatDodgeResponse, dodgeMidPrep.State,
                    "Dodging an incoming projectile mid-EncounterAnticipation must immediately enter ThreatDodgeResponse without waiting for Free-Aim.");
            }
            finally
            {
                Object.DestroyImmediate(gunnerGo);
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void CameraControlPriority_ManualRmbPreservesAngleAndLockOnSupportsNonFightingOrbitOffset()
        {
            const float dt = 1f / 60f;
            const float freeResp = 14f;
            const float lockResp = 10f;

            float currentYaw = 225f;
            float targetYaw = 225f;
            float lockOffset = 0f;
            bool wasOrbitingLocked = false;

            // Verification 1: Rotate camera with RMB while Niko stands still -> never fights input
            for (int i = 0; i < 20; i++)
            {
                GameCameraController.StepYawAuthority(
                    ref currentYaw, ref targetYaw, ref lockOffset, ref wasOrbitingLocked,
                    hasActiveLockOn: false, hasBaseLockYaw: false, baseLockYawDegrees: 0f,
                    isOrbitDragging: true, manualYawDeltaDegrees: 2.5f,
                    allowSoftYawAssist: false, hasSoftYawGoal: true, softYawGoalDegrees: 0f, softYawMaxSpeedDegPerSec: 30f,
                    freeResp, lockResp, reducedMotion: false, dt);
            }
            Assert.That(targetYaw, Is.EqualTo(275f).Within(0.01f), "Manual RMB drag must accumulate cleanly without fighting.");

            // Verification 2: Release RMB -> settles onto chosen angle and preserves it indefinitely (180 frames)
            for (int i = 0; i < 180; i++)
            {
                GameCameraController.StepYawAuthority(
                    ref currentYaw, ref targetYaw, ref lockOffset, ref wasOrbitingLocked,
                    hasActiveLockOn: false, hasBaseLockYaw: false, baseLockYawDegrees: 0f,
                    isOrbitDragging: false, manualYawDeltaDegrees: 0f,
                    allowSoftYawAssist: false, hasSoftYawGoal: true, softYawGoalDegrees: 15f, softYawMaxSpeedDegPerSec: 30f,
                    freeResp, lockResp, reducedMotion: false, dt);
            }
            Assert.That(Mathf.DeltaAngle(275f, currentYaw), Is.EqualTo(0f).Within(0.05f),
                "Releasing RMB must preserve the player's selected camera angle indefinitely with zero auto-recentering.");

            // Verification 8: Activate Manual Lock-On -> camera smoothly tracks target yaw as target circles Niko
            for (int i = 0; i < 90; i++)
            {
                GameCameraController.StepYawAuthority(
                    ref currentYaw, ref targetYaw, ref lockOffset, ref wasOrbitingLocked,
                    hasActiveLockOn: true, hasBaseLockYaw: true, baseLockYawDegrees: 10f,
                    isOrbitDragging: false, manualYawDeltaDegrees: 0f,
                    allowSoftYawAssist: false, hasSoftYawGoal: false, softYawGoalDegrees: 0f, softYawMaxSpeedDegPerSec: 0f,
                    freeResp, lockResp, reducedMotion: false, dt);
            }
            Assert.That(Mathf.DeltaAngle(10f, currentYaw), Is.EqualTo(0f).Within(0.5f),
                "Manual Lock-On must automatically orient toward the locked target.");

            // Target circles from 10 deg -> 55 deg
            for (int i = 0; i < 90; i++)
            {
                GameCameraController.StepYawAuthority(
                    ref currentYaw, ref targetYaw, ref lockOffset, ref wasOrbitingLocked,
                    hasActiveLockOn: true, hasBaseLockYaw: true, baseLockYawDegrees: 55f,
                    isOrbitDragging: false, manualYawDeltaDegrees: 0f,
                    allowSoftYawAssist: false, hasSoftYawGoal: false, softYawGoalDegrees: 0f, softYawMaxSpeedDegPerSec: 0f,
                    freeResp, lockResp, reducedMotion: false, dt);
            }
            Assert.That(Mathf.DeltaAngle(55f, currentYaw), Is.EqualTo(0f).Within(0.5f),
                "Manual Lock-On must smoothly compensate when the target circles Niko.");

            // Verification 9: Manual RMB drag while locked on overrides auto-yaw cleanly and preserves relative offset
            for (int i = 0; i < 15; i++)
            {
                GameCameraController.StepYawAuthority(
                    ref currentYaw, ref targetYaw, ref lockOffset, ref wasOrbitingLocked,
                    hasActiveLockOn: true, hasBaseLockYaw: true, baseLockYawDegrees: 55f,
                    isOrbitDragging: true, manualYawDeltaDegrees: 3f,
                    allowSoftYawAssist: false, hasSoftYawGoal: false, softYawGoalDegrees: 0f, softYawMaxSpeedDegPerSec: 0f,
                    freeResp, lockResp, reducedMotion: false, dt);
            }
            Assert.That(lockOffset, Is.EqualTo(45f).Within(1.0f),
                "Manual RMB orbit while locked on must accumulate a clean relative viewing offset.");

            // Hold RMB still while enemy moves -> must NOT rotate against held manual control
            float yawBeforeHold = targetYaw;
            for (int i = 0; i < 15; i++)
            {
                GameCameraController.StepYawAuthority(
                    ref currentYaw, ref targetYaw, ref lockOffset, ref wasOrbitingLocked,
                    hasActiveLockOn: true, hasBaseLockYaw: true, baseLockYawDegrees: 70f,
                    isOrbitDragging: true, manualYawDeltaDegrees: 0f,
                    allowSoftYawAssist: false, hasSoftYawGoal: false, softYawGoalDegrees: 0f, softYawMaxSpeedDegPerSec: 0f,
                    freeResp, lockResp, reducedMotion: false, dt);
            }
            Assert.That(Mathf.DeltaAngle(yawBeforeHold, targetYaw), Is.EqualTo(0f).Within(0.01f),
                "Holding RMB while locked on must disable automatic lock-on rotation so it never fights manual input.");

            // Release RMB -> target now moves 70 -> 100 deg; camera tracks while maintaining chosen relative viewing offset
            float preservedOffset = lockOffset;
            for (int i = 0; i < 90; i++)
            {
                GameCameraController.StepYawAuthority(
                    ref currentYaw, ref targetYaw, ref lockOffset, ref wasOrbitingLocked,
                    hasActiveLockOn: true, hasBaseLockYaw: true, baseLockYawDegrees: 100f,
                    isOrbitDragging: false, manualYawDeltaDegrees: 0f,
                    allowSoftYawAssist: false, hasSoftYawGoal: false, softYawGoalDegrees: 0f, softYawMaxSpeedDegPerSec: 0f,
                    freeResp, lockResp, reducedMotion: false, dt);
            }
            Assert.That(Mathf.DeltaAngle(100f + preservedOffset, currentYaw), Is.EqualTo(0f).Within(0.5f),
                "After releasing RMB during Manual Lock-On, tracking must preserve the player's chosen relative viewing angle.");
        }

        [Test]
        public void MovementFirstFraming_LeadsRunAndEvolvedSprintAndTreatsEnemyAsSecondaryWithoutAutoYaw()
        {
            GameObject host = new GameObject("ContextCameraTest_MovementFirst");
            GameObject enemyGo = new GameObject("Enemy_MovementFirst");
            try
            {
                CameraContextDirector director = host.AddComponent<CameraContextDirector>();
                CameraContextSettings cfg = new CameraContextSettings();
                const float halfW = 13.7f;
                const float halfH = 7.75f;
                const float dt = 1f / 60f;
                var actors = new List<CameraCombatActorSnapshot>();

                // Verification 3: Move Niko (+X) perpendicular to camera facing (+Z, yaw=0) -> look-ahead along +X, zero auto-yaw
                CameraPlayerSnapshot runRight = MakePlayer(Vector3.zero, Vector3.right, speed: 8.2f, facing: Vector3.right);
                CameraContextOutput runOut = default;
                for (int i = 0; i < 90; i++)
                {
                    runOut = director.EvaluateStep(runRight, actors, 0f, CameraOrbitMath.DefaultPitchDegrees, halfW, halfH, false, false, dt, cfg);
                }
                Assert.AreEqual(CameraContextState.Exploration, runOut.State);
                Assert.Greater(runOut.SmoothedAnchorOffset.x, 2.0f, "Normal run must provide generous forward look-ahead along Niko's movement direction.");
                Assert.IsFalse(runOut.HasSoftYawGoal, "Movement perpendicular to camera facing must NOT forcibly rotate camera yaw.");

                // Verification 4: Evolved Sprint (10.5 m/s) extends forward look-ahead further, and direction reversal adapts smoothly
                CameraPlayerSnapshot sprintRight = MakePlayer(Vector3.zero, Vector3.right, speed: 10.5f, facing: Vector3.right);
                CameraContextOutput sprintOut = default;
                for (int i = 0; i < 90; i++)
                {
                    sprintOut = director.EvaluateStep(sprintRight, actors, 0f, CameraOrbitMath.DefaultPitchDegrees, halfW, halfH, false, false, dt, cfg);
                }
                Assert.Greater(sprintOut.SmoothedAnchorOffset.x, runOut.SmoothedAnchorOffset.x + 0.8f,
                    "Evolved Sprint must provide wider forward visibility than normal running.");
                Assert.IsFalse(sprintOut.HasSoftYawGoal);

                CameraPlayerSnapshot sprintBackLeft = MakePlayer(Vector3.zero, new Vector3(-1f, 0f, -1f), speed: 10.5f, facing: new Vector3(-1f, 0f, -1f));
                CameraContextOutput turnedOut = default;
                for (int i = 0; i < 120; i++)
                {
                    turnedOut = director.EvaluateStep(sprintBackLeft, actors, 0f, CameraOrbitMath.DefaultPitchDegrees, halfW, halfH, false, false, dt, cfg);
                }
                Assert.Less(turnedOut.SmoothedAnchorOffset.x, -1.8f, "Changing direction during Evolved Sprint must adapt framing along the new direction.");
                Assert.Less(turnedOut.SmoothedAnchorOffset.z, -1.8f);
                Assert.IsFalse(turnedOut.HasSoftYawGoal);

                // Verification 5: Fighting an engaged enemy without manual lock-on -> movement stays primary, enemy secondary, zero auto-yaw
                actors.Add(MakeEnemy(90, enemyGo.transform, new Vector3(0f, 0f, 8f), CameraEnemyAwareness.Engaged));
                CameraPlayerSnapshot strafeFight = MakePlayer(Vector3.zero, Vector3.right, speed: 6.5f, facing: Vector3.forward);
                CameraContextOutput fightOut = default;
                for (int i = 0; i < 90; i++)
                {
                    fightOut = director.EvaluateStep(strafeFight, actors, 0f, CameraOrbitMath.DefaultPitchDegrees, halfW, halfH, false, false, dt, cfg);
                }
                Assert.AreEqual(CameraContextState.DuelOneOnOne, fightOut.State);
                Assert.Greater(fightOut.SmoothedAnchorOffset.x, 0.8f, "Unlocked combat framing must keep Niko's movement direction influential.");
                Assert.Greater(fightOut.SmoothedAnchorOffset.z, 1.5f, "Engaged enemy must influence framing as a secondary reference.");
                Assert.IsFalse(fightOut.HasSoftYawGoal, "Unlocked combat must NEVER force automatic camera yaw rotation.");

                // Verification 6: Pursuing a retreating enemy frames both pursuit direction and retreating enemy; disengagement clears influence
                CameraCombatActorSnapshot retreatingEnemy = MakeEnemy(90, enemyGo.transform, new Vector3(4f, 0f, 11f), CameraEnemyAwareness.Engaged);
                retreatingEnemy.Velocity = new Vector3(2f, 0f, 5f);
                actors[0] = retreatingEnemy;
                CameraPlayerSnapshot pursuing = MakePlayer(Vector3.zero, new Vector3(0.3f, 0f, 0.95f), speed: 8.5f, facing: Vector3.forward);
                CameraContextOutput pursueOut = default;
                for (int i = 0; i < 75; i++)
                {
                    pursueOut = director.EvaluateStep(pursuing, actors, 0f, CameraOrbitMath.DefaultPitchDegrees, halfW, halfH, false, false, dt, cfg);
                }
                Assert.AreEqual(CameraContextState.Pursuit, pursueOut.State);
                Assert.Greater(pursueOut.SmoothedAnchorOffset.z, 2.5f, "Pursuit must frame generously along Niko's chase direction.");
                Assert.Greater(pursueOut.SmoothedAnchorOffset.x, 0.8f, "Retreating enemy must stay framed as a secondary reference during pursuit.");
                Assert.IsFalse(pursueOut.HasSoftYawGoal, "Pursuit must not force automatic camera yaw.");

                // Nearby enemy becomes Unaware (encounter ended) -> proximity alone must NOT keep it influential
                actors[0] = MakeEnemy(90, enemyGo.transform, new Vector3(4f, 0f, 6f), CameraEnemyAwareness.Unaware);
                CameraPlayerSnapshot idlePostFight = MakePlayer(Vector3.zero, Vector3.zero, speed: 0f, facing: Vector3.forward);
                CameraContextOutput postFight = default;
                for (int i = 0; i < 150; i++)
                {
                    postFight = director.EvaluateStep(idlePostFight, actors, 0f, CameraOrbitMath.DefaultPitchDegrees, halfW, halfH, false, false, 0.04f, cfg);
                }
                Assert.AreEqual(CameraContextState.Exploration, postFight.State, "Unaware nearby enemy must not keep combat framing active by proximity alone.");
                Assert.That(postFight.SmoothedAnchorOffset.magnitude, Is.LessThan(0.1f),
                    "Enemy influence must fade away completely once the encounter ends.");

                // Verification 7: Incoming off-axis rear attack communicates danger via temporary framing WITHOUT auto-yaw or overriding RMB
                actors[0] = MakeEnemy(90, enemyGo.transform, new Vector3(-6f, 0f, -6f), CameraEnemyAwareness.Attacking,
                    imminentThreat: true, urgency: 0.92f, threatWorldPos: new Vector3(-5.5f, 1.4f, -5.5f));
                CameraPlayerSnapshot dodgingThreat = MakePlayer(Vector3.zero, Vector3.right, speed: 6f, facing: Vector3.forward, dodging: true);
                CameraContextOutput threatOut = default;
                for (int i = 0; i < 20; i++)
                {
                    threatOut = director.EvaluateStep(dodgingThreat, actors, 0f, CameraOrbitMath.DefaultPitchDegrees, halfW, halfH, manualOrbitActive: true, false, dt, cfg);
                }
                Assert.AreEqual(CameraContextState.ThreatDodgeResponse, threatOut.State);
                Assert.Less(threatOut.SmoothedAnchorOffset.z, -0.5f, "Incoming off-axis attack must temporarily bias framing toward the threat.");
                Assert.IsFalse(threatOut.HasSoftYawGoal, "Threat response must NEVER force camera yaw rotation or fight manual RMB.");
            }
            finally
            {
                Object.DestroyImmediate(enemyGo);
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void ManualLockOn_TopEdgeTargetZoomsOutAndDefersPrematureViewportSnapOff()
        {
            GameObject host = new GameObject("ContextCameraTest_TopEdgeLock");
            GameObject dummyGo = new GameObject("TopEdgeTarget");
            try
            {
                CameraContextDirector director = host.AddComponent<CameraContextDirector>();
                CameraContextSettings cfg = new CameraContextSettings();
                const float halfW = 13.7f;
                const float halfH = 7.75f;
                const float dt = 1f / 60f;

                // Target at top edge of screen (16.5m straight ahead along +Z while yaw = 0), NOT registered as ICameraCombatActor
                dummyGo.transform.position = new Vector3(0f, 0f, 16.5f);
                Vector3 targetFocus = new Vector3(0f, 1.8f, 16.5f);
                var emptyActors = new List<CameraCombatActorSnapshot>();
                CameraPlayerSnapshot lockedStanding = MakePlayer(
                    Vector3.zero,
                    Vector3.zero,
                    speed: 0f,
                    facing: Vector3.forward,
                    manualLock: dummyGo.transform,
                    manualLockFocus: targetFocus);

                CameraContextOutput lockOut = default;
                for (int i = 0; i < 60; i++)
                {
                    lockOut = director.EvaluateStep(lockedStanding, emptyActors, 0f, CameraOrbitMath.DefaultPitchDegrees, halfW, halfH, false, false, dt, cfg, 0.35f);
                }

                Assert.AreEqual(CameraFocusMode.ManualLockOn, lockOut.FocusMode);
                Assert.Greater(lockOut.DesiredZoomMultiplier, 1.15f,
                    "Locking onto a top-edge target must trigger bounded orthographic zoom-out even for non-ICameraCombatActor targets.");
                Assert.LessOrEqual(lockOut.DesiredZoomMultiplier, cfg.maxCombatZoomOutMultiplier + 0.001f);
                Assert.Greater(lockOut.EffectiveSafeExtentFraction, 0.58f,
                    "Lock-on must expand KeepPlayerInFrame coverage so midpoint framing is not choked back to 0.35.");

                // Verify settled midpoint + bounded zoom puts both player chest and top-edge target safely inside [0.08..0.92]
                float zoomedHalfH = halfH * lockOut.DesiredZoomMultiplier;
                float zoomedHalfW = halfW * lockOut.DesiredZoomMultiplier;
                CameraOrbitMath.ComputeGroundAxes(0f, out Vector3 fwd, out Vector3 right);
                Vector3 desiredMidpoint = Vector3.Lerp(Vector3.zero, targetFocus, 0.5f);
                Vector3 clampedMidpoint = CameraOrbitMath.KeepPlayerInFrame(
                    desiredMidpoint, Vector3.zero, right, fwd, CameraOrbitMath.DefaultPitchDegrees, zoomedHalfW, zoomedHalfH, lockOut.EffectiveSafeExtentFraction);
                Vector3 camOffset = CameraOrbitMath.ComputeOrbitOffset(0f, CameraOrbitMath.DefaultPitchDegrees, 16f);
                Quaternion camRot = CameraOrbitMath.ComputeOrbitRotation(0f, CameraOrbitMath.DefaultPitchDegrees, Vector3.zero);
                Matrix4x4 proj = Matrix4x4.Ortho(-zoomedHalfW, zoomedHalfW, -zoomedHalfH, zoomedHalfH, 0.001f, 160f);

                Assert.IsTrue(
                    CameraOrbitMath.IsPointInSafeViewport(proj, clampedMidpoint + camOffset, camRot, 0.001f, 160f, new Vector3(0f, 1.2f, 0f), 0.08f),
                    "Niko must sit comfortably inside the safe viewport after top-edge lock-on settles.");
                Assert.IsTrue(
                    CameraOrbitMath.IsPointInSafeViewport(proj, clampedMidpoint + camOffset, camRot, 0.001f, 160f, targetFocus, 0.08f),
                    "Top-edge lock-on target must sit comfortably inside the safe viewport after zoom-out settles.");

                // Verify viewport break is deferred while acquiring, panning, or zooming out, and active once settled
                Assert.IsTrue(GameCameraController.ShouldDeferLockOnViewportBreak(false, 0.50f, 0f, 18f, 0f, 1.0f, 1.0f));
                Assert.IsTrue(GameCameraController.ShouldDeferLockOnViewportBreak(false, 0f, 0f, 18f, 1.5f, 1.0f, 1.0f));
                Assert.IsTrue(GameCameraController.ShouldDeferLockOnViewportBreak(false, 0f, 0f, 18f, 0f, 1.30f, 1.05f));
                Assert.IsFalse(GameCameraController.ShouldDeferLockOnViewportBreak(false, 0f, 2f, 18f, 0.05f, 1.30f, 1.29f));
            }
            finally
            {
                Object.DestroyImmediate(dummyGo);
                Object.DestroyImmediate(host);
            }
        }
    }
}
