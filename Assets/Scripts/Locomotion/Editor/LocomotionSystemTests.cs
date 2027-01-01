using EtherealStar.Character;
using EtherealStar.Combat;
using EtherealStar.DevGym.Editor;
using EtherealStar.Locomotion.Editor;
using NUnit.Framework;
using EtherealStar.Vfx;
using UnityEditor;
using UnityEngine;
using EtherealStar.CameraRig;
using EtherealStar.DevGym;

namespace EtherealStar.Locomotion.Tests
{
    public sealed class LocomotionSystemTests
    {
        [Test]
        public void GltfWorldDeltaToUnity_PreservesYawPitchAndRollOnAllThreeAxes()
        {
            float s = Mathf.Sin(Mathf.PI * 0.25f);
            float c = Mathf.Cos(Mathf.PI * 0.25f);

            // 1. Identity stays identity
            Quaternion idUnity = NikoJsonClipImporter.GltfWorldDeltaToUnity(Quaternion.identity);
            Assert.Less(Quaternion.Angle(Quaternion.identity, idUnity), 1e-3f);

            // 2. Yaw right 90 deg: glTF RH forward (+X) -> right (+Z) is +90 deg about -Y => (0, -s, 0, c)
            //    Unity LH forward (+Z) -> right (+X) is +90 deg about +Y => (0, +s, 0, c)
            Quaternion yawUnity = NikoJsonClipImporter.GltfWorldDeltaToUnity(new Quaternion(0f, -s, 0f, c));
            Vector3 rotatedFwd = yawUnity * Vector3.forward;
            Assert.AreEqual(1f, rotatedFwd.x, 1e-4f, "Yaw right must rotate +Z forward to +X right.");
            Assert.AreEqual(0f, rotatedFwd.z, 1e-4f);

            // 3. Pitch forward 90 deg: glTF RH up (+Y) -> forward (+X) is +90 deg about -Z => (0, 0, -s, c)
            //    Unity LH up (+Y) -> forward (+Z) is +90 deg about +X => (+s, 0, 0, c)
            Quaternion pitchUnity = NikoJsonClipImporter.GltfWorldDeltaToUnity(new Quaternion(0f, 0f, -s, c));
            Vector3 rotatedUpPitch = pitchUnity * Vector3.up;
            Assert.AreEqual(1f, rotatedUpPitch.z, 1e-4f, "Pitch forward must rotate +Y up to +Z forward.");
            Assert.AreEqual(0f, rotatedUpPitch.y, 1e-4f);

            // 4. Roll right 90 deg: glTF RH up (+Y) -> right (+Z) is +90 deg about +X => (+s, 0, 0, c)
            //    Unity LH up (+Y) -> right (+X) is -90 deg about +Z => (0, 0, -s, c)
            Quaternion rollUnity = NikoJsonClipImporter.GltfWorldDeltaToUnity(new Quaternion(s, 0f, 0f, c));
            Vector3 rotatedUpRoll = rollUnity * Vector3.up;
            Assert.AreEqual(1f, rotatedUpRoll.x, 1e-4f, "Roll right must rotate +Y up to +X right.");
            Assert.AreEqual(0f, rotatedUpRoll.y, 1e-4f);
        }

        [Test]
        public void MirrorGltfWorldDelta_PreservesPitchAndFlipsYawAndRoll()
        {
            float s = Mathf.Sin(Mathf.PI * 0.25f);
            float c = Mathf.Cos(Mathf.PI * 0.25f);

            // Pitch about Z stays identical
            Quaternion pitchMir = NikoJsonClipImporter.MirrorGltfWorldDelta(new Quaternion(0f, 0f, -s, c));
            Assert.AreEqual(-s, pitchMir.z, 1e-4f);

            // Yaw about Y flips sign
            Quaternion yawMir = NikoJsonClipImporter.MirrorGltfWorldDelta(new Quaternion(0f, -s, 0f, c));
            Assert.AreEqual(s, yawMir.y, 1e-4f);

            // Roll about X flips sign
            Quaternion rollMir = NikoJsonClipImporter.MirrorGltfWorldDelta(new Quaternion(s, 0f, 0f, c));
            Assert.AreEqual(-s, rollMir.x, 1e-4f);

            Assert.AreEqual("RightUpLeg", NikoJsonClipImporter.SwapLeftRightBoneName("LeftUpLeg"));
            Assert.AreEqual("LeftFoot", NikoJsonClipImporter.SwapLeftRightBoneName("RightFoot"));
            Assert.AreEqual("Spine2", NikoJsonClipImporter.SwapLeftRightBoneName("Spine2"));
        }

        [Test]
        public void DirectionClassifier_DistinguishesDirect180FromGradualArc()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            try
            {
                CharacterLocomotionState state = new()
                {
                    MoveDir = Vector3.forward,
                    WasMoving = true,
                    SpeedMeter = 9.5f,
                };
                MoveDirectionClassifier dir = new(state, cfg, new PoseInertiaBridge());

                // Establish forward travel
                dir.Evaluate(Vector3.forward, 0.05f);
                dir.Evaluate(Vector3.forward, 0.05f);

                // Direct opposite press (S) => Direct180
                DirectionEvalResult direct = dir.Evaluate(Vector3.back, 0.016f);
                Assert.AreEqual(MoveDirectionKind.Direct180, direct.Kind);

                // Reset and test gradual A -> W -> D arc => Arc (never Direct180)
                state.MoveDir = Vector3.left;
                dir.SyncTravel(Vector3.left);
                dir.Evaluate(Vector3.left, 0.05f);
                dir.Evaluate(Vector3.left, 0.05f);
                DirectionEvalResult stepW = dir.Evaluate(Vector3.forward, 0.05f);
                Assert.AreEqual(MoveDirectionKind.Arc, stepW.Kind);
                DirectionEvalResult stepD = dir.Evaluate(Vector3.right, 0.05f);
                Assert.AreEqual(MoveDirectionKind.Arc, stepD.Kind);
            }
            finally
            {
                Object.DestroyImmediate(cfg);
            }
        }

        [Test]
        public void DirectionClassifier_SameFingerReleaseGap_PreservesCommitFor180()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            try
            {
                CharacterLocomotionState state = new()
                {
                    MoveDir = Vector3.forward,
                    WasMoving = true,
                    SpeedMeter = 9.8f,
                    ShiftHeld = true,
                };
                MoveDirectionClassifier dir = new(state, cfg, new PoseInertiaBridge());

                dir.Evaluate(Vector3.forward, 0.05f);
                dir.ArmCommit(Vector3.forward, 9.8f, wasFast: true, fromEvolved: true);

                // Simulate 80ms neutral finger-transfer gap (under 160ms turn180ReverseGrace)
                state.WasMoving = false;
                state.Stopping = true;
                dir.Evaluate(Vector3.zero, 0.08f);
                dir.TickCommit(0.08f);

                // Press opposite direction while commit is still live
                DirectionEvalResult rev = dir.Evaluate(Vector3.back, 0.016f);
                Assert.IsTrue(rev.CommitLive, "Commit window should still be live at 80ms.");
                Assert.AreEqual(MoveDirectionKind.Direct180, rev.Kind);
                Assert.LessOrEqual(rev.TravelDot, -0.99f);
            }
            finally
            {
                Object.DestroyImmediate(cfg);
            }
        }

        [Test]
        public void Turn180_FlipsRhYawDeltaToUnityLhAndRespectsCancelThreshold()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            try
            {
                lib.turn180YawDeltaDeg = -180f; // Three.js RH right turn
                CharacterLocomotionState state = new();
                PoseInertiaBridge inertia = new();
                CharacterStrideClock clock = new(inertia, state, lib);
                MoveDirectionClassifier dir = new(state, cfg, inertia);
                MoveTurn180Controller turn = new(state, cfg, lib, inertia, clock, dir);

                Assert.AreEqual(Mathf.PI, turn.AuthoredYawDeltaUnityRad(), 1e-4f,
                    "Three.js -180 deg RH yaw delta must flip to +PI in Unity LH.");

                state.Turning180 = true;
                state.Turn180Dur = 1.0f;
                state.Turn180Timer = 0.50f;
                Assert.IsFalse(turn.CanCancel(), "Cannot cancel Turn180 at 50% progress.");

                state.Turn180Timer = 0.80f;
                Assert.IsTrue(turn.CanCancel(), "Can cancel Turn180 past 78% progress.");
            }
            finally
            {
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void LandingController_ClassifiesNormalMediumAndHardTiers()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            try
            {
                CharacterLocomotionState state = new();
                PoseInertiaBridge inertia = new();
                CharacterStrideClock clock = new(inertia, state, lib);
                MoveLandingController land = new(state, cfg, lib, inertia, clock);

                Assert.AreEqual(LandingTier.Normal, land.Classify(netDrop: 0.9f, fallDist: 1.4f, impactVy: 8.0f));
                Assert.AreEqual(LandingTier.Medium, land.Classify(netDrop: 1.8f, fallDist: 2.0f, impactVy: 10.5f));
                Assert.AreEqual(LandingTier.Hard, land.Classify(netDrop: 2.8f, fallDist: 3.0f, impactVy: 13.0f));
            }
            finally
            {
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void RollController_RejectsIdleAndJog_AllowsRunAndSprint()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip dummyRoll = new();
            try
            {
                lib.roll = dummyRoll;
                CharacterLocomotionState state = new();
                PoseInertiaBridge inertia = new();
                CharacterStrideClock clock = new(inertia, state, lib);
                MoveDirectionClassifier dir = new(state, cfg, inertia);
                MoveStopController stop = new(state, cfg, lib, inertia, clock);
                MoveTurn180Controller turn = new(state, cfg, lib, inertia, clock, dir);
                MoveLandingController land = new(state, cfg, lib, inertia, clock);
                MoveRollController roll = new(state, cfg, lib, inertia, clock, stop, turn, land);

                // Jogging in free-roam -> rejected
                state.GaitLevel = 0f;
                state.SpeedMeter = cfg.jogSpeed;
                Assert.AreEqual("not-running", roll.RejectReason(hasLockTarget: false));

                // Running in free-roam -> allowed
                state.GaitLevel = 1f;
                state.SpeedMeter = cfg.runSpeed;
                Assert.IsNull(roll.RejectReason(hasLockTarget: false));

                // Locked on (Space directional roll) -> allowed even from LockIdle / jog without sprinting!
                state.GaitLevel = 0f;
                state.SpeedMeter = 0f;
                state.LockTargetActive = true;
                state.LockTargetPos = new Vector3(0f, 1.65f, 4.0f);
                Assert.IsNull(roll.RejectReason(hasLockTarget: true), "Lock-on Space directional roll must be allowed from idle/jog.");

                GameObject rootGo = new("LockRollTestRoot");
                AnimationClip dummyDiveRoll = new() { name = "Niko_LockDiveRoll" };
                try
                {
                    dummyRoll.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.1667f, 0.5f));
                    dummyDiveRoll.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.0500f, 0.5f));
                    lib.lockDiveRoll = dummyDiveRoll;
                    lib.lockDiveRollLastFrame = 63;
                    lib.lockDiveRollCancelFrame = 50;
                    lib.lockDiveRollRoot = new[] { Vector2.zero, new Vector2(1.00f, 0f), new Vector2(2.02f, 0f), new Vector2(2.02f, 0f) };

                    // Standard Lock-On Space roll (no Perfect Dodge) must play standard Roll, NOT Dive-In Roll
                    Vector3 diagInput = new Vector3(-1f, 0f, -1f).normalized;
                    Assert.IsTrue(roll.Request(null, rootGo.transform, diagInput, hasLockTarget: true));
                    Assert.IsTrue(state.Rolling);
                    Assert.IsTrue(state.RollFromLock);
                    Assert.IsFalse(state.RollIsPerfectFollowUp, "Standard Lock-On Space roll must not enter Perfect-Dodge Dive-In Follow-Up.");
                    Assert.AreEqual(CharacterClipId.Roll, roll.ActiveClipId(), "Standard Lock-On Space roll must play standard Roll clip.");
                    Assert.Greater(Vector3.Dot(rootGo.transform.forward, diagInput), 0.99f,
                        "Lock-on directional roll must face directly into the camera-relative roll direction.");

                    Vector3 totalDelta = Vector3.zero;
                    bool sawInvuln = false;
                    bool droppedInvulnBeforeEnd = false;
                    bool stillRolling = true;
                    for (int i = 0; i < 80 && stillRolling; i++)
                    {
                        totalDelta += roll.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, hasLockTarget: true, out stillRolling);
                        Assert.IsFalse(roll.CanBranchDiveToTwistFlip(), "Standard Lock-On Roll must never branch into Front Twist Flip.");
                        if (state.RollInvulnerable && state.IsEvadeInvulnerable) sawInvuln = true;
                        if (stillRolling && sawInvuln && !state.RollInvulnerable) droppedInvulnBeforeEnd = true;
                    }
                    Assert.IsFalse(stillRolling);
                    Assert.IsFalse(state.Rolling);
                    Assert.IsFalse(state.RollFromLock);
                    Assert.IsFalse(state.RollInvulnerable);
                    Assert.IsFalse(state.GaitEvolved, "Lock-on roll must never enter Evolved Sprint.");
                    Assert.IsTrue(sawInvuln, "Lock-on directional roll must grant evade i-frames during tumble.");
                    Assert.IsTrue(droppedInvulnBeforeEnd, "Lock-on roll must drop i-frames during stand-up recovery.");
                    Assert.AreEqual(cfg.lockStandardRollDist, totalDelta.magnitude, 0.20f, "Standard Lock-on directional roll should cover lockStandardRollDist.");
                    Assert.Greater(Vector3.Dot(totalDelta.normalized, diagInput), 0.99f, "Lock-on roll must travel cleanly along live directional input.");

                    // Brief post-roll cooldown prevents immediate macro spam, then unlocks
                    Assert.AreEqual("roll-cooldown", roll.RejectReason(hasLockTarget: true));
                    for (int i = 0; i < 16; i++) roll.TickCooldown(1f / 60f);
                    Assert.IsNull(roll.RejectReason(hasLockTarget: true));
                }
                finally
                {
                    Object.DestroyImmediate(dummyDiveRoll);
                    Object.DestroyImmediate(rootGo);
                }
            }
            finally
            {
                Object.DestroyImmediate(dummyRoll);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void LockDiveRoll_BranchesIntoFrontTwistFlipOnSecondSpaceDuringDive()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip dummyMacaco = new() { name = "Niko_DodgeMacaco" };
            AnimationClip dummyMacacoMirror = new() { name = "Niko_DodgeMacacoMirror" };
            AnimationClip dummyTwistFlip = new() { name = "Niko_LockDiveTwistFlip" };
            GameObject rootGo = new("DiveTwistFlipTestRoot");
            try
            {
                dummyMacaco.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.9167f, 0.5f));
                dummyMacacoMirror.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.9167f, 0.5f));
                dummyTwistFlip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.8833f, 0.5f));
                lib.dodgeMacaco = dummyMacaco;
                lib.dodgeMacacoMirror = dummyMacacoMirror;
                lib.dodgeMacacoLastFrame = 55;
                lib.dodgeMacacoCancelFrame = 30;
                lib.dodgeMacacoRoot = new[] { Vector2.zero, new Vector2(1.11f, 0f), new Vector2(1.41f, 0f), new Vector2(2.46f, 0f), new Vector2(2.55f, 0f) };
                lib.lockDiveTwistFlip = dummyTwistFlip;
                lib.lockDiveTwistFlipLastFrame = 53;
                lib.lockDiveTwistFlipCancelFrame = 39;
                lib.lockDiveTwistFlipRoot = new[] { Vector2.zero, new Vector2(0.95f, 0f), new Vector2(1.75f, 0f), new Vector2(1.75f, 0f) };

                CharacterLocomotionState state = new();
                PoseInertiaBridge inertia = new();
                CharacterStrideClock clock = new(inertia, state, lib);
                MoveDirectionClassifier dir = new(state, cfg, inertia);
                MoveStopController stop = new(state, cfg, lib, inertia, clock);
                MoveTurn180Controller turn = new(state, cfg, lib, inertia, clock, dir);
                MoveLandingController land = new(state, cfg, lib, inertia, clock);
                MoveRollController roll = new(state, cfg, lib, inertia, clock, stop, turn, land);

                // 1. Airborne Perfect Dodge variant (timed Space during incoming swing) -> direct directional Front Twist Flip + opens follow-up meter
                Vector3 flipDir = new Vector3(-1f, 0f, 1f).normalized;
                Assert.IsTrue(roll.RequestPerfectTwistFlip(null, rootGo.transform, flipDir, airbornePerfectDodge: true, dodgedAttackId: 7));
                Assert.IsTrue(state.Rolling);
                Assert.IsTrue(state.RollBranchedFlip);
                Assert.IsTrue(state.HasPerfectDodgeFollowUp, "Airborne Perfect Dodge Space must open the Perfect Dodge Follow-Up meter.");
                Assert.AreEqual(CharacterClipId.LockDiveTwistFlip, roll.ActiveClipId());
                Assert.Greater(Vector3.Dot(rootGo.transform.forward, flipDir), 0.99f, "Front Twist Flip must face directly into player movement input.");

                Vector3 flipDelta = Vector3.zero;
                bool sawInvuln = false;
                bool droppedInvulnBeforeEnd = false;
                bool stillRolling = true;
                for (int i = 0; i < 80 && stillRolling; i++)
                {
                    flipDelta += roll.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, hasLockTarget: true, out stillRolling);
                    if (state.RollInvulnerable && state.IsEvadeInvulnerable) sawInvuln = true;
                    if (stillRolling && sawInvuln && !state.RollInvulnerable) droppedInvulnBeforeEnd = true;
                }
                Assert.IsFalse(stillRolling);
                Assert.IsFalse(state.Rolling);
                Assert.IsTrue(sawInvuln, "Airborne Front Twist Flip must grant airborne evade i-frames.");
                Assert.IsTrue(droppedInvulnBeforeEnd, "Front Twist Flip must drop i-frames on superhero crouch touchdown.");
                Assert.Greater(flipDelta.magnitude, 3.0f, "Stylized Front Twist Flip must carry authored directional root travel.");
                Assert.Greater(Vector3.Dot(flipDelta.normalized, flipDir), 0.99f);

                // 2. Mid-Flip-Twist Space chain -> 3-Phase Spliced High-Launch Acrobatic Corkscrew Drill
                //    (Start: Ball -> Corkscrew, Loop: Fast 0.30s/rev spin indefinitely while airborne, Land: Open-out -> Crouch -> Recovery)
                AnimationClip dummyCorkStart = new() { name = "Niko_LockAirCorkscrewStart" };
                AnimationClip dummyCorkscrew = new() { name = "Niko_LockAirCorkscrew" };
                AnimationClip dummyCorkLand = new() { name = "Niko_LockAirCorkscrewLand" };
                try
                {
                    dummyCorkStart.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 1.12f, 0.2167f, 1.12f));
                    dummyCorkscrew.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 1.12f, 0.2000f, 1.12f));
                    dummyCorkLand.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 1.12f, 0.5667f, 1.02f));
                    lib.lockAirCorkscrewStart = dummyCorkStart;
                    lib.lockAirCorkscrewStartLastFrame = 13;
                    lib.lockAirCorkscrew = dummyCorkscrew;
                    lib.lockAirCorkscrewLastFrame = 12;
                    lib.lockAirCorkscrewCancelFrame = 0;
                    lib.lockAirCorkscrewRoot = new[] { Vector2.zero, Vector2.zero };
                    lib.lockAirCorkscrewLand = dummyCorkLand;
                    lib.lockAirCorkscrewLandLastFrame = 34;
                    lib.lockAirCorkscrewLandTouchdownFrame = 14;
                    lib.lockAirCorkscrewLandCancelFrame = 23;

                    rootGo.transform.position = Vector3.zero;
                    Assert.IsTrue(roll.RequestPerfectTwistFlip(null, rootGo.transform, Vector3.forward, airbornePerfectDodge: true, dodgedAttackId: 10));
                    Assert.IsFalse(roll.CanChainAirCorkscrew(), "Frame 0 must not immediately double-trigger corkscrew.");
                    stillRolling = true;
                    for (int i = 0; i < 12 && stillRolling; i++)
                    {
                        roll.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, hasLockTarget: true, out stillRolling);
                    }
                    Assert.IsTrue(roll.CanChainAirCorkscrew(), "Mid-air Flip Twist must allow Space chain into Chest-Wrap Corkscrew on perfect timing.");

                    Vector3 corkDir = Vector3.right;
                    Assert.IsTrue(roll.TriggerAirCorkscrewDodge(null, rootGo.transform, corkDir, dodgedAttackId: 11));
                    Assert.IsTrue(state.RollAirCorkscrew);
                    Assert.AreEqual(AirCorkscrewStage.Start, state.RollAirCorkscrewStage, "Corkscrew must begin in Ball -> Corkscrew Start stage.");
                    Assert.AreEqual(CharacterClipId.LockAirCorkscrewStart, roll.ActiveClipId());
                    Assert.IsTrue(state.Airborne, "Corkscrew launch must enter real ballistic airborne state.");
                    Assert.AreEqual(cfg.corkscrewLaunchVelY, state.VelY, 1e-3f, "Corkscrew launch must shoot Niko upward at corkscrewLaunchVelY.");
                    Assert.IsFalse(roll.CanChainAirCorkscrew(), "Cannot double-chain corkscrew from itself.");

                    // Flat ground (floorY = 0): Start (Ball -> Cork) -> Fast Loop (multiple spins) -> Pre-Land Open-Out -> Grounded Land Crouch -> Recovery
                    float peakY = 0f;
                    float flatAirTime = 0f;
                    float flatLoopTime = 0f;
                    bool sawStart = false;
                    bool sawLoop = false;
                    bool sawAirOpenOut = false;
                    bool sawGroundedLand = false;
                    bool sawRecoveryCancel = false;
                    bool corkSawInvuln = false;
                    Vector3 corkHoriz = Vector3.zero;
                    bool stillCork = true;
                    for (int i = 0; i < 240 && stillCork; i++)
                    {
                        if (state.RollAirCorkscrewStage == AirCorkscrewStage.Start) sawStart = true;
                        if (state.RollAirCorkscrewStage == AirCorkscrewStage.Loop)
                        {
                            sawLoop = true;
                            Assert.AreEqual(CharacterClipId.LockAirCorkscrew, roll.ActiveClipId());
                        }
                        if (state.RollAirCorkscrewStage == AirCorkscrewStage.Land)
                        {
                            Assert.AreEqual(CharacterClipId.LockAirCorkscrewLand, roll.ActiveClipId());
                            if (!state.RollFlipLandFxFired) sawAirOpenOut = true;
                            else sawGroundedLand = true;
                        }
                        if (roll.CanCancelRecovery()) sawRecoveryCancel = true;

                        stillCork = roll.StepAirCorkscrew(
                            null,
                            rootGo.transform,
                            1f / 60f,
                            Vector3.zero,
                            hasLockTarget: true,
                            _ => 0f,
                            delta => { corkHoriz += delta; rootGo.transform.position += delta; },
                            y => { Vector3 p = rootGo.transform.position; p.y = y; rootGo.transform.position = p; });
                        if (stillCork)
                        {
                            if (state.Airborne) flatAirTime += 1f / 60f;
                            if (state.RollAirCorkscrewStage == AirCorkscrewStage.Loop) flatLoopTime += 1f / 60f;
                            if (rootGo.transform.position.y > peakY) peakY = rootGo.transform.position.y;
                            if (state.RollInvulnerable && state.IsEvadeInvulnerable) corkSawInvuln = true;
                        }
                    }
                    Assert.IsFalse(stillCork, "Corkscrew must complete landing crouch & recovery cleanly.");
                    Assert.IsFalse(state.RollAirCorkscrew);
                    Assert.AreEqual(AirCorkscrewStage.None, state.RollAirCorkscrewStage);
                    Assert.IsFalse(state.Airborne);
                    Assert.AreEqual(0f, rootGo.transform.position.y, 0.02f);
                    Assert.IsTrue(sawStart, "Must play Ball -> Corkscrew Start clip.");
                    Assert.IsTrue(sawLoop, "Must transition seamlessly into fast Corkscrew Loop clip.");
                    Assert.IsTrue(sawAirOpenOut, "Must open out of corkscrew mid-air right before hitting floor.");
                    Assert.IsTrue(sawGroundedLand, "Must play grounded landing crouch & recovery on floor.");
                    Assert.IsTrue(sawRecoveryCancel, "Late landing recovery tail must open early cancel.");
                    Assert.Greater(peakY, 4.5f, "Corkscrew launch must shoot Niko sky-high under full fallGravity.");
                    Assert.Greater(flatLoopTime, 0.65f, "Fast 0.20s/rev loop must spin 3+ crisp revolutions before pre-land open-out.");
                    Assert.IsTrue(corkSawInvuln, "Air Corkscrew chain must grant airborne evade i-frames.");
                    Assert.Greater(corkHoriz.magnitude, 3.5f);
                    Assert.Greater(Vector3.Dot(corkHoriz.normalized, corkDir), 0.99f);

                    // Elevated drop (floorY = -4.0): Loop spins indefinitely longer until approaching lower ground!
                    rootGo.transform.position = Vector3.zero;
                    Assert.IsTrue(roll.RequestPerfectTwistFlip(null, rootGo.transform, Vector3.forward, airbornePerfectDodge: true, dodgedAttackId: 12));
                    stillRolling = true;
                    for (int i = 0; i < 12 && stillRolling; i++)
                    {
                        roll.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, hasLockTarget: true, out stillRolling);
                    }
                    Assert.IsTrue(roll.TriggerAirCorkscrewDodge(null, rootGo.transform, corkDir, dodgedAttackId: 13));
                    float dropLoopTime = 0f;
                    stillCork = true;
                    for (int i = 0; i < 300 && stillCork; i++)
                    {
                        stillCork = roll.StepAirCorkscrew(
                            null,
                            rootGo.transform,
                            1f / 60f,
                            Vector3.zero,
                            hasLockTarget: true,
                            _ => -4.0f,
                            delta => rootGo.transform.position += delta,
                            y => { Vector3 p = rootGo.transform.position; p.y = y; rootGo.transform.position = p; });
                        if (stillCork && state.RollAirCorkscrewStage == AirCorkscrewStage.Loop) dropLoopTime += 1f / 60f;
                    }
                    Assert.IsFalse(stillCork);
                    Assert.AreEqual(-4.0f, rootGo.transform.position.y, 0.02f);
                    Assert.Greater(dropLoopTime, flatLoopTime + 0.25f, "Corkscrew Loop must continue spinning indefinitely until approaching lower ground.");
                    rootGo.transform.position = Vector3.zero;
                }
                finally
                {
                    Object.DestroyImmediate(dummyCorkStart);
                    Object.DestroyImmediate(dummyCorkscrew);
                    Object.DestroyImmediate(dummyCorkLand);
                }

                // 2b. Mid-Flip-Twist RMB/F branch -> Perfect Dodge Dive-In Handstand Flip (DodgeMacaco) with frame-0 i-frames & Dodge Drive refresh
                rootGo.transform.position = Vector3.zero;
                Assert.IsTrue(roll.RequestPerfectTwistFlip(null, rootGo.transform, Vector3.forward, airbornePerfectDodge: true, dodgedAttackId: 14));
                Assert.IsFalse(roll.CanChainFlipToDiveRoll(), "Frame 0 must not immediately double-trigger Handstand Dive.");
                stillRolling = true;
                for (int i = 0; i < 12 && stillRolling; i++)
                {
                    roll.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, hasLockTarget: true, out stillRolling);
                }
                Assert.IsTrue(roll.CanChainFlipToDiveRoll(), "Mid-air Flip Twist must allow RMB/F Perfect Dodge branch into DodgeMacaco Handstand Dive.");

                Vector3 diveBranchDir = Vector3.left;
                Assert.IsTrue(roll.TriggerFlipDiveRollDodge(null, rootGo.transform, diveBranchDir, dodgedAttackId: 15));
                Assert.IsFalse(state.RollBranchedFlip);
                Assert.AreEqual(CharacterClipId.DodgeMacaco, roll.ActiveClipId(), "RMB/F branch from Twist Flip must switch cleanly to DodgeMacaco Handstand Dive.");
                Assert.IsTrue(state.RollInvulnerable && state.IsEvadeInvulnerable, "Handstand Dive Perfect Dodge branch must grant immediate frame-0 i-frames.");
                Assert.IsTrue(state.HasPerfectDodgeFollowUp, "Handstand Dive Perfect Dodge branch must refresh Dodge Drive.");
                Assert.AreEqual(15, state.DodgeLastHitIndex);
                Assert.IsFalse(roll.CanChainFlipToDiveRoll(), "Cannot re-branch Twist Flip -> Handstand Dive once already diving.");

                Vector3 diveBranchDelta = Vector3.zero;
                bool diveDroppedInvuln = false;
                stillRolling = true;
                for (int i = 0; i < 80 && stillRolling; i++)
                {
                    diveBranchDelta += roll.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, hasLockTarget: true, out stillRolling);
                    if (stillRolling && !state.RollInvulnerable) diveDroppedInvuln = true;
                }
                Assert.IsFalse(stillRolling);
                Assert.IsTrue(diveDroppedInvuln, "Handstand Dive must drop i-frames during stand-up recovery.");
                Assert.Greater(diveBranchDelta.magnitude, 2.5f);
                Assert.Greater(Vector3.Dot(diveBranchDelta.normalized, diveBranchDir), 0.99f);

                // 3. Neutral Perfect Jump Dodge (no directional input, unlocked via F + perfect timing) -> plays LockPerfectJump in-place with airborne i-frames
                AnimationClip dummyPerfectJump = new() { name = "Niko_LockPerfectJump" };
                try
                {
                    dummyPerfectJump.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.8500f, 0.5f));
                    lib.lockPerfectJump = dummyPerfectJump;
                    lib.lockPerfectJumpLastFrame = 51;
                    lib.lockPerfectJumpCancelFrame = 37;

                    Assert.IsTrue(roll.RequestPerfectJumpDodge(null, rootGo.transform, new Vector3(0f, 1.65f, 5f), dodgedAttackId: 9));
                    Assert.IsTrue(state.Rolling);
                    Assert.IsTrue(state.RollPerfectJump);
                    Assert.AreEqual(CharacterClipId.LockPerfectJump, roll.ActiveClipId());
                    Assert.IsTrue(state.HasPerfectDodgeFollowUp, "Perfect Jump Dodge must refresh the Perfect Dodge unlock timer.");

                    Vector3 jumpDelta = Vector3.zero;
                    bool jumpSawInvuln = false;
                    bool jumpDroppedInvuln = false;
                    stillRolling = true;
                    for (int i = 0; i < 60 && stillRolling; i++)
                    {
                        jumpDelta += roll.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, hasLockTarget: true, out stillRolling);
                        if (state.RollInvulnerable && state.IsEvadeInvulnerable) jumpSawInvuln = true;
                        if (stillRolling && jumpSawInvuln && !state.RollInvulnerable) jumpDroppedInvuln = true;
                    }
                    Assert.IsFalse(stillRolling);
                    Assert.IsFalse(state.RollPerfectJump);
                    Assert.IsTrue(jumpSawInvuln, "Neutral Perfect Jump Dodge must grant airborne evade i-frames.");
                    Assert.IsTrue(jumpDroppedInvuln, "Neutral Perfect Jump Dodge must drop i-frames on landing catch.");
                    Assert.AreEqual(0f, jumpDelta.magnitude, 1e-4f, "Neutral Perfect Jump Dodge must remain in-place with zero horizontal drift.");
                }
                finally
                {
                    Object.DestroyImmediate(dummyPerfectJump);
                }

                // 3. Space while in Perfect Dodge state / active follow-up meter -> drains meter, then consumes into directional Front Twist Flip
                state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);
                Assert.AreEqual(1f, state.PerfectDodgeFollowUpNorm, 1e-4f);
                MoveDodgeController dodge = new(state, cfg, lib, inertia, stop, turn, land);
                dodge.TickCooldown(0.25f);
                Assert.IsTrue(state.HasPerfectDodgeFollowUp);
                Assert.Less(state.PerfectDodgeFollowUpNorm, 0.90f, "Perfect Dodge follow-up meter must drain smoothly over time.");

                Vector3 followDir = new Vector3(1f, 0f, 1f).normalized;
                Assert.IsTrue(roll.RequestPerfectTwistFlip(null, rootGo.transform, followDir, airbornePerfectDodge: false));
                Assert.IsFalse(state.HasPerfectDodgeFollowUp, "Triggering Perfect-Dodge Follow-Up Twist Flip must consume the follow-up meter.");
                Assert.AreEqual(CharacterClipId.LockDiveTwistFlip, roll.ActiveClipId());
                Assert.Greater(Vector3.Dot(rootGo.transform.forward, followDir), 0.99f);
                roll.CancelForAction(null);

                // 3. Legacy LockDiveRoll anti-spam post-dive branch still rejects mid-dive spam and accepts post-dive window
                for (int i = 0; i < 20; i++) roll.TickCooldown(1f / 60f);
                Assert.IsTrue(roll.Request(null, rootGo.transform, Vector3.forward, hasLockTarget: true, isPerfectDodgeFollowUp: true));
                stillRolling = true;
                for (int i = 0; i < 10 && stillRolling; i++)
                {
                    roll.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, hasLockTarget: true, out stillRolling);
                }
                Assert.IsFalse(roll.CanBranchDiveToTwistFlip(), "Spamming Space mid-dive must not skip the dive.");
                for (int i = 0; i < 12 && stillRolling; i++)
                {
                    roll.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, hasLockTarget: true, out stillRolling);
                }
                Assert.IsTrue(roll.CanBranchDiveToTwistFlip(), "Post-dive window accepts branch.");
                for (int i = 0; i < 16 && stillRolling; i++)
                {
                    roll.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, hasLockTarget: true, out stillRolling);
                }
                Assert.IsFalse(roll.CanBranchDiveToTwistFlip(), "Once Niko enters the ground shoulder roll, Space must not branch to Front Twist Flip.");
                Assert.IsFalse(roll.TriggerDiveTwistFlip(null, rootGo.transform, Vector3.forward));
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(dummyMacaco);
                Object.DestroyImmediate(dummyMacacoMirror);
                Object.DestroyImmediate(dummyTwistFlip);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void JumpController_CompletesTakeoffApexTouchdownAndAllowsSecondJump()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip dummyJump = new();
            AnimationClip dummyIdleJump = new();
            GameObject rootGo = new("TestJumpRoot");
            try
            {
                // Make non-zero dummy clip lengths
                dummyJump.SetCurve("", typeof(Transform), "m_LocalPosition.x", AnimationCurve.Linear(0f, 0f, 1.2667f, 0f));
                dummyIdleJump.SetCurve("", typeof(Transform), "m_LocalPosition.x", AnimationCurve.Linear(0f, 0f, 1.2667f, 0f));
                lib.jump = dummyJump;
                lib.jumpIdle = dummyIdleJump;

                CharacterLocomotionState state = new();
                PoseInertiaBridge inertia = new();
                CharacterStrideClock clock = new(inertia, state, lib);
                MoveDirectionClassifier dir = new(state, cfg, inertia);
                MoveStopController stop = new(state, cfg, lib, inertia, clock);
                MoveTurn180Controller turn = new(state, cfg, lib, inertia, clock, dir);
                MoveLandingController land = new(state, cfg, lib, inertia, clock);
                MoveJumpController jump = new(state, cfg, lib, inertia, clock, stop, turn, land);

                // Launch standing idle jump from Y = 0
                Assert.IsTrue(jump.Request(null, rootGo.transform, Vector3.zero, hasLockTarget: false));
                Assert.IsTrue(state.Jumping);

                float peakY = 0f;
                bool touchedDown = false;
                const float dt = 1f / 60f;

                for (int step = 0; step < 180 && state.Jumping; step++)
                {
                    jump.Step(
                        rig: null,
                        root: rootGo.transform,
                        cameraImpulse: null,
                        footDust: null,
                        dt: dt,
                        liveInput: Vector3.zero,
                        hasLockTarget: false,
                        sampleFloor: (Vector3 _, out float floorY) =>
                        {
                            floorY = 0f;
                            return true;
                        },
                        moveRoot: delta =>
                        {
                            Vector3 next = rootGo.transform.position + delta;
                            CollisionFlags flags = CollisionFlags.None;
                            // Simulate CharacterController stopping slightly above floor (0.02m skin)
                            if (next.y <= 0.02f && delta.y < 0f)
                            {
                                next.y = 0.02f;
                                flags |= CollisionFlags.Below;
                            }
                            rootGo.transform.position = next;
                            return flags;
                        },
                        snapRootY: y =>
                        {
                            Vector3 p = rootGo.transform.position;
                            p.y = y;
                            rootGo.transform.position = p;
                        });

                    peakY = Mathf.Max(peakY, rootGo.transform.position.y);
                    if (state.JumpLanded) touchedDown = true;
                }

                Assert.Greater(peakY, 0.85f, "Jump must physically lift the root above 0.85 m.");
                Assert.IsTrue(touchedDown, "Jump must detect touchdown cleanly without hovering.");
                Assert.IsFalse(state.Jumping, "Jump must finish cleanly after landing recovery.");
                Assert.IsFalse(state.Airborne, "Airborne flag must clear on landing.");
                Assert.IsNull(jump.RejectReason(hasLockTarget: false), "Second jump must be immediately eligible.");

                // Lock-On mode: neutral Space (no directional input) allows regular JumpIdle; directional Space rejects for combat roll
                Assert.AreEqual("lock-dir", jump.RejectReason(hasLockTarget: true, hasMoveInput: true),
                    "Directional WASD + Space in Lock-On must reject regular jump so combat roll owns it.");
                Assert.IsNull(jump.RejectReason(hasLockTarget: true, hasMoveInput: false),
                    "Neutral Space (no directional input) in Lock-On must allow regular Jump.");
                Assert.IsTrue(jump.Request(null, rootGo.transform, Vector3.zero, hasLockTarget: true));
                Assert.IsTrue(state.Jumping);
                Assert.AreEqual(JumpVariant.Idle, state.JumpVariant);
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(dummyJump);
                Object.DestroyImmediate(dummyIdleJump);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void MovementGym_ThreeToUnityMapping_MatchesRigelFrixScreenProjection()
        {
            // RigelFrix Three.js camera (camYaw = 45 deg):
            //   screenUp_Three    = (-0.7071, 0, -0.7071)
            //   screenRight_Three = (+0.7071, 0, -0.7071)
            // Unity camera (yaw = 225 deg):
            CameraOrbitMath.ComputeGroundAxes(225f, out Vector3 screenFwdUnity, out Vector3 screenRightUnity);
            float invSqrt2 = Mathf.Sqrt(0.5f);

            (string name, Vector3 threePos)[] landmarks =
            {
                ("WestDropTower",  new Vector3(-28f, 2.6f, -18f)),
                ("EastWaveHill",   new Vector3(44f,  0.0f,  -6f)),
                ("NorthBossRing",  new Vector3(0f,   0.0f, -28f)),
                ("SouthRunway",    new Vector3(0f,   0.0f,  45f)),
                ("HubSpawn",       new Vector3(0f,   0.0f,   5f)),
            };

            for (int i = 0; i < landmarks.Length; i++)
            {
                Vector3 t = landmarks[i].threePos;
                float expectedRight = invSqrt2 * (t.x - t.z);
                float expectedUp = invSqrt2 * (-t.x - t.z);

                Vector3 u = MovementGymBuilder.ThreeToUnity(t.x, t.y, t.z);
                float actualRight = Vector3.Dot(new Vector3(u.x, 0f, u.z), screenRightUnity);
                float actualUp = Vector3.Dot(new Vector3(u.x, 0f, u.z), screenFwdUnity);

                Assert.AreEqual(expectedRight, actualRight, 1e-3f, $"{landmarks[i].name} screen-right mismatch.");
                Assert.AreEqual(expectedUp, actualUp, 1e-3f, $"{landmarks[i].name} screen-up mismatch.");
                Assert.AreEqual(t.y, u.y, 1e-4f, $"{landmarks[i].name} elevation mismatch.");
            }
        }

        [Test]
        public void TraversalSeparation_RoutesVaultAndHangByDefault_AndGatesClimbingBehindConfig()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            GameObject rootGo = new("TestClimbRoot");
            try
            {
                Assert.IsTrue(cfg.enableLedgeHang, "Ledge hanging must be enabled by default.");
                Assert.IsTrue(cfg.enableLedgeVault, "Low-obstacle vaulting must remain enabled by default.");
                Assert.IsFalse(cfg.enableClimbing, "Vertical climbing must be disabled by default.");

                lib.climbLipOffsetY = 1.7335f;
                lib.climbLipOffsetOut = 0.3644f;
                lib.climbTopLandingInset = 0.4527f;
                lib.climbWallStandOff = 0.40f;
                lib.climbUpLastFrame = 3;
                lib.climbUpRootTimes = new[] { 0f, 0.5f, 1.0f, 1.541f };
                lib.climbUpCurve = new[] { 0f, 0.35f, 0.85f, 1.0f };
                lib.climbFwdCurve = new[] { 0f, 0.15f, 0.70f, 1.0f };
                lib.climbToeFloor = new[] { 0.05f, 0.45f, 0.90f, 1.70f };

                float wallTopY = 0.85f;
                float SampleStep(float x, float z, float refY) => z >= 1.0f ? wallTopY : 0f;
                ClimbSurfaceProbe probe = new(SampleStep, lib.climbTopLandingInset, lib.climbWallStandOff);

                // Verify Unity LH WallRight: facing +Z -> right is +X
                Vector3 right = ClimbSurfaceProbe.WallRight(Vector3.forward);
                Assert.AreEqual(1f, right.x, 1e-4f);
                Assert.AreEqual(0f, right.z, 1e-4f);

                // 1. Grounded low block (0.85m) -> independent LedgeVaultController
                CharacterLocomotionState state = new();
                LedgeVaultController vault = new(state, cfg, lib, new PoseInertiaBridge(), null, probe);
                rootGo.transform.position = new Vector3(0f, 0f, 0.45f);
                Assert.IsTrue(vault.TryAttach(null, rootGo.transform, null, Vector3.forward, false, false, true));
                Assert.IsTrue(state.Vaulting, "0.85m obstacle must route to independent Vault.");
                Assert.IsFalse(state.LedgeHanging);
                Assert.IsFalse(state.Climbing);

                // 2. Airborne knee/waist contact (dy = 0.75m) on TALL 2.55m block -> instant Vault
                wallTopY = 2.55f;
                state = new CharacterLocomotionState { JumpAirborne = true, VelY = -1.0f };
                vault = new LedgeVaultController(state, cfg, lib, new PoseInertiaBridge(), null, probe);
                rootGo.transform.position = new Vector3(0f, 1.80f, 0.45f);
                Assert.IsTrue(vault.TryAttach(null, rootGo.transform, null, Vector3.forward, true, false, false));
                Assert.IsTrue(state.Vaulting, "Airborne knee/waist contact (0.75m dy) on tall 2.55m block must Vault.");

                // 3. Ballistic apex-clearance guard: mid-jump clearing 0.85m + 0.06m must NOT snatch wall
                wallTopY = 0.85f;
                state = new CharacterLocomotionState { JumpAirborne = true, VelY = 6.5f, JumpGravity = 28f };
                vault = new LedgeVaultController(state, cfg, lib, new PoseInertiaBridge(), null, probe);
                rootGo.transform.position = new Vector3(0f, 0.30f, 0.45f);
                Assert.IsFalse(vault.TryAttach(null, rootGo.transform, null, Vector3.forward, true, false, false),
                    "Jump whose ballistic apex clears topY + 0.06m must NOT attach to vault.");

                // 4. Short wall (1.40m < lipOffsetY + 0.02m): LedgeHang rejects (no floating overhead hang), disabled Climb rejects
                wallTopY = 1.40f;
                state = new CharacterLocomotionState();
                LedgeHangController hang = new(state, cfg, lib, new PoseInertiaBridge(), probe);
                ClimbTraversalController climb = new(state, cfg, lib, new PoseInertiaBridge(), null, probe);
                rootGo.transform.position = new Vector3(0f, 0f, 0.45f);
                Assert.IsFalse(hang.TryAttach(null, rootGo.transform, null, Vector3.forward, false, false, true),
                    "Short wall (< lipOffsetY + 0.02m) must NEVER clamp into overhead hang.");
                Assert.IsFalse(climb.TryAttach(null, rootGo.transform, null, Vector3.forward, false, false, true),
                    "Disabled climbing must not trigger short-wall direct climb-up in default gameplay.");

                // 5. Mid ledge (2.05m >= lipOffsetY + 0.02m, airborne dy = 1.45m) -> independent LedgeHangController (Climbing stays false)
                wallTopY = 2.05f;
                state = new CharacterLocomotionState { JumpAirborne = true, VelY = -0.5f };
                hang = new LedgeHangController(state, cfg, lib, new PoseInertiaBridge(), probe);
                rootGo.transform.position = new Vector3(0f, 0.60f, 0.45f);
                Assert.IsTrue(hang.TryAttach(null, rootGo.transform, null, Vector3.forward, true, false, false));
                Assert.IsTrue(state.LedgeHanging);
                Assert.AreEqual(LedgeHangStage.Grab, state.LedgeHangStage);
                Assert.IsFalse(state.Climbing, "Ledge hanging must NOT set state.Climbing.");

                // 6. Tall cliff (5.40m > 2.35m): blocked by default when enableClimbing == false, recoverable when enableClimbing == true
                wallTopY = 5.40f;
                state = new CharacterLocomotionState { JumpAirborne = true, VelY = 1.0f };
                hang = new LedgeHangController(state, cfg, lib, new PoseInertiaBridge(), probe);
                climb = new ClimbTraversalController(state, cfg, lib, new PoseInertiaBridge(), null, probe);
                rootGo.transform.position = new Vector3(0f, 0.80f, 0.45f);
                Assert.IsFalse(hang.TryAttach(null, rootGo.transform, null, Vector3.forward, true, false, false),
                    "Far below tall cliff lip must not trigger ledge hang.");
                Assert.IsFalse(climb.TryAttach(null, rootGo.transform, null, Vector3.forward, true, false, false),
                    "Tall cliff wall-climbing must stay disabled when enableClimbing is false.");

                cfg.enableClimbing = true;
                Assert.IsTrue(climb.TryAttach(null, rootGo.transform, null, Vector3.forward, true, false, false),
                    "Re-enabling enableClimbing must recover tall cliff WallGrab cleanly.");
                Assert.IsTrue(state.Climbing);
                Assert.AreEqual(ClimbMode.WallGrab, state.ClimbMode);
                Assert.IsFalse(state.LedgeHanging);
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void FootIK_TwoBoneLegSolver_ReachesTargetWithForwardKneeBend()
        {
            GameObject hipGo = new("Hip");
            GameObject kneeGo = new("Knee");
            GameObject ankleGo = new("Ankle");
            try
            {
                hipGo.transform.position = new Vector3(0f, 1.0f, 0f);
                kneeGo.transform.SetParent(hipGo.transform, false);
                kneeGo.transform.localPosition = new Vector3(0f, -0.45f, 0.02f);
                ankleGo.transform.SetParent(kneeGo.transform, false);
                ankleGo.transform.localPosition = new Vector3(0f, -0.45f, -0.02f);

                // Raise ground target 0.15m upward (simulating stepping onto a stair/slope)
                Vector3 target = new(0f, 0.25f, 0f);
                bool solved = CharacterFootIK.SolveTwoBoneLeg(hipGo.transform, kneeGo.transform, ankleGo.transform, target, Vector3.forward, 1f);

                Assert.IsTrue(solved);
                Assert.Less(Vector3.Distance(ankleGo.transform.position, target), 0.01f, "Ankle must reach the raised ground target.");
                Assert.Greater(kneeGo.transform.position.z, hipGo.transform.position.z + 0.05f, "Knee must bend forward (+Z), never backward.");
            }
            finally
            {
                Object.DestroyImmediate(hipGo);
            }
        }

        [Test]
        public void WindStreaks_ActivationCurvesAndScreenSpaceAxisAlignment_MatchRigelFrix()
        {
            // Jogging must NOT emit wind tears
            Assert.AreEqual(0f, SprintWindTearVfx.ComputeTargetStrength(sprint: 0f, speed: 4.6f, velY: 0f, airborne: false), 1e-4f);

            // Sprinting (> 6.5 m/s, sprint = 1) activates full wind tears
            Assert.AreEqual(1f, SprintWindTearVfx.ComputeTargetStrength(sprint: 1f, speed: 10.5f, velY: 0f, airborne: false), 1e-4f);

            // Fast fall (velY = -12.5) activates downward wind tears even with zero horizontal speed
            float fallStrength = SprintWindTearVfx.ComputeTargetStrength(sprint: 0f, speed: 0f, velY: -12.5f, airborne: true);
            Assert.Greater(fallStrength, 0.5f);

            // Screen-space alignment: camera looking +Z (identity), vertical downward axis (0, -1, 0) must rotate local +X to (0, -1, 0)
            Quaternion rotDown = SprintWindTearVfx.ComputeStreakRotation(Vector3.down, Quaternion.identity);
            Vector3 streakDir = rotDown * Vector3.right;
            Assert.AreEqual(0f, streakDir.x, 1e-4f);
            Assert.AreEqual(-1f, streakDir.y, 1e-4f);

            // Ambient wind ribbon head/tail cubic wipe stays ordered (head >= tail) across full lifetime
            for (int i = 0; i <= 10; i++)
            {
                float t = i / 10f;
                float head = StylizedWindRibbons.EaseOutCubic(Mathf.Min(1f, t / 0.62f));
                float tail = StylizedWindRibbons.EaseInCubic(Mathf.Clamp01((t - 0.38f) / 0.62f));
                Assert.GreaterOrEqual(head + 1e-5f, tail, $"Ribbon head must stay ahead of tail at t={t:F2}.");
            }
        }

        [Test]
        public void MoveCollider_FlatBottomCylinder_BlocksWallsAndNeverSnagsCliffEdges()
        {
            GameObject cliffGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            GameObject playerGo = new("TestMovePlayer");
            try
            {
                // 2.6m tall cliff block spanning X [-2..+2], Y [0..2.6], Z [-2..+2]
                cliffGo.transform.position = new Vector3(0f, 1.3f, 0f);
                cliffGo.transform.localScale = new Vector3(4f, 2.6f, 4f);
                Physics.SyncTransforms();

                CharacterMoveCollider mover = playerGo.AddComponent<CharacterMoveCollider>();
                mover.BodyRadius = 0.36f;
                mover.GroundStepUp = 0.45f;
                mover.AirStepUp = 0.26f;

                // 1. At ground level (Y = 0), walking into cliff face at X = +2 must push out to X >= 2.36
                playerGo.transform.position = new Vector3(2.80f, 0f, 0f);
                CollisionFlags wallFlags = mover.Move(new Vector3(-1.0f, 0f, 0f), airborne: false, velY: 0f);
                Assert.IsTrue((wallFlags & CollisionFlags.Sides) != 0);
                Assert.GreaterOrEqual(playerGo.transform.position.x, 2.35f, "Wall must keep bodyRadius=0.36m clearance.");

                // 2. Standing on cliff top (Y = 2.6), stepping 0.05m past edge (X = 2.05) and dropping must fall cleanly (zero lip snag!)
                playerGo.transform.position = new Vector3(2.05f, 2.60f, 0f);
                mover.Move(new Vector3(0f, -0.40f, 0f), airborne: true, velY: -4f);
                Assert.AreEqual(2.20f, playerGo.transform.position.y, 1e-3f, "Flat-bottom cylinder must descend cleanly off cliff lip.");
                Assert.GreaterOrEqual(playerGo.transform.position.x, 2.35f, "Once below cliffTop - airStepUp, body clears vertical cliff face.");

                // 3. Fast diagonal drop onto the solid cliff deck (X = 0, Y = 2.8 -> dy = -0.75) must NEVER tunnel below Y = 2.60
                playerGo.transform.position = new Vector3(0.40f, 2.80f, 0f);
                CollisionFlags dropFlags = mover.Move(new Vector3(-0.35f, -0.75f, 0f), airborne: true, velY: -15f);
                Assert.IsTrue((dropFlags & CollisionFlags.Below) != 0, "Downward floor sweep must catch fast falls onto terrain/platforms.");
                Assert.AreEqual(2.60f, playerGo.transform.position.y, 1e-3f, "Fast diagonal fall must clamp cleanly onto top deck without phasing through.");
            }
            finally
            {
                Object.DestroyImmediate(cliffGo);
                Object.DestroyImmediate(playerGo);
                Physics.SyncTransforms();
            }
        }

        [Test]
        public void CharacterHitboxes_TracksBonesAndDetectsSphereOverlap()
        {
            GameObject root = new("TestHitboxRoot");
            try
            {
                GameObject head = new("Head");
                head.transform.SetParent(root.transform, false);
                head.transform.localPosition = new Vector3(0f, 1.70f, 0f);

                GameObject hips = new("Hips");
                hips.transform.SetParent(root.transform, false);
                hips.transform.localPosition = new Vector3(0f, 1.00f, 0f);

                CharacterHitboxes hb = root.AddComponent<CharacterHitboxes>();
                hb.RefreshNow();

                Assert.IsTrue(hb.TryGetSegmentCenter("head", out Vector3 headCenter));
                Assert.AreEqual(1.84f, headCenter.y, 1e-3f, "Head OBB offset (+0.14m Y) must match world-niko-hitboxes.js.");
                Assert.IsTrue(hb.TrySamplePoint(out Vector3 samplePt, "head"));
                Assert.Less((samplePt - headCenter).magnitude, 0.35f);
                Assert.IsTrue(hb.TestSphereOverlap(headCenter, 0.15f, out string hitSeg));
                Assert.AreEqual("head", hitSeg);
                Assert.IsFalse(hb.TestSphereOverlap(new Vector3(10f, 10f, 10f), 0.15f, out _));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void SprintArcPose_BanksInwardOnRightAndLeftTurnsWithLeanDrop()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            GameObject root = new("TestBankRoot");
            try
            {
                GameObject armature = new("Armature");
                armature.transform.SetParent(root.transform, false);

                GameObject hips = new("Hips");
                hips.transform.SetParent(armature.transform, false);
                hips.transform.localPosition = new Vector3(0f, 1.0f, 0f);

                GameObject spine = new("Spine");
                spine.transform.SetParent(hips.transform, false);
                spine.transform.localPosition = new Vector3(0f, 0.2f, 0f);

                GameObject spine1 = new("Spine1");
                spine1.transform.SetParent(spine.transform, false);
                spine1.transform.localPosition = new Vector3(0f, 0.2f, 0f);

                GameObject spine2 = new("Spine2");
                spine2.transform.SetParent(spine1.transform, false);
                spine2.transform.localPosition = new Vector3(0f, 0.2f, 0f);

                GameObject head = new("Head");
                head.transform.SetParent(spine2.transform, false);
                head.transform.localPosition = new Vector3(0f, 0.25f, 0f);

                CharacterRigController rig = root.AddComponent<CharacterRigController>();
                rig.Configure(armature.transform, null, null, null, null, null);

                // 1. Right turn (+Z -> +X): MoveDirectionClassifier yields PathOmega > 0 => Bank < 0 => leans RIGHT (+X)
                CharacterLocomotionState state = new()
                {
                    MoveDir = Vector3.forward,
                    WasMoving = true,
                    SpeedMeter = cfg.sprintSpeed,
                    Sprint = 1f,
                };
                MoveDirectionClassifier dir = new(state, cfg, new PoseInertiaBridge());
                DirectionEvalResult evalR = dir.Evaluate(Vector3.right, 0.016f);
                dir.StepSteering(Vector3.right, 0.016f, recentMoveGap: false, evalR, currentFaceYawRad: 0f);
                Assert.Greater(state.PathOmega, 0f, "Turning right (+Z -> +X) must produce positive PathOmega in Unity LH.");

                state.Bank = -cfg.bankMaxRad;
                CharacterProceduralPose.ApplySprintArcPose(rig, root.transform, state, hasLockTarget: false, cfg, 1f);

                Assert.Greater(hips.transform.up.x, 0.15f, "Hips must bank rightward (+X) when turning right.");
                Assert.Greater(spine2.transform.up.x, 0.40f, "Upper torso must visibly bank rightward (+X) when turning right.");
                Assert.Less(head.transform.up.x, spine2.transform.up.x, "Head must counter-stabilize toward upright.");
                Assert.Greater(hips.transform.position.x, 0.03f, "Hips CoM must shift rightward into the curve.");
                Assert.Less(hips.transform.position.y, 1.0f, "LeanDrop must lower hips during banked sprint turns.");

                // 2. Reset pose and verify Left turn (+Z -> -X): Bank > 0 => symmetric leftward (-X) lean
                hips.transform.localPosition = new Vector3(0f, 1.0f, 0f);
                hips.transform.localRotation = Quaternion.identity;
                spine.transform.localRotation = Quaternion.identity;
                spine1.transform.localRotation = Quaternion.identity;
                spine2.transform.localRotation = Quaternion.identity;
                head.transform.localRotation = Quaternion.identity;

                state.MoveDir = Vector3.forward;
                DirectionEvalResult evalL = dir.Evaluate(Vector3.left, 0.016f);
                dir.StepSteering(Vector3.left, 0.016f, recentMoveGap: false, evalL, currentFaceYawRad: 0f);
                Assert.Less(state.PathOmega, 0f, "Turning left (+Z -> -X) must produce negative PathOmega in Unity LH.");

                state.Bank = cfg.bankMaxRad;
                CharacterProceduralPose.ApplySprintArcPose(rig, root.transform, state, hasLockTarget: false, cfg, 1f);

                Assert.Less(spine2.transform.up.x, -0.40f, "Upper torso must visibly bank leftward (-X) when turning left.");
                Assert.Less(hips.transform.position.x, -0.03f, "Hips CoM must shift leftward into the curve.");

                // 3. Straight-line Evolved Sprint (GaitLevel = 2, Bank = 0): lower hips + exaggerated forward lean + head counter-pitch
                hips.transform.localPosition = new Vector3(0f, 1.0f, 0f);
                hips.transform.localRotation = Quaternion.identity;
                spine.transform.localRotation = Quaternion.identity;
                spine1.transform.localRotation = Quaternion.identity;
                spine2.transform.localRotation = Quaternion.identity;
                head.transform.localRotation = Quaternion.identity;

                state.Bank = 0f;
                state.ChestTwist = 0f;
                state.TurnLead = 0f;
                state.GaitLevel = 2f;
                state.GaitEvolved = true;
                CharacterProceduralPose.ApplySprintArcPose(rig, root.transform, state, hasLockTarget: false, cfg, 1f);

                Assert.Less(hips.transform.position.y, 0.95f, "Grounded Evolved Sprint must drop hips lower for an aggressive silhouette.");
                Assert.Greater(spine2.transform.up.z, 0.35f, "Grounded Evolved Sprint must add strong exaggerated forward torso lean.");
                Assert.Less(head.transform.up.z, spine2.transform.up.z, "Head must counter-pitch upward so Niko looks forward instead of down.");
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(cfg);
            }
        }

        [Test]
        public void GravityPhysics_MatchesRigelFrixBallisticsFreeFallMomentumAndVoidRescue()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            try
            {
                // 1. Exact RigelFrix Run jump arc parity (NIKO_SCALE = 2.5, authoredUpMax = 0.5817 -> apex ~1.454m)
                CharacterGravityPhysics.ComputeJumpArc(
                    authoredUpMax: 0.5817f,
                    apexScale: cfg.jumpApexScale,
                    heightScale: cfg.jumpHeightScale,
                    takeoffFrame: cfg.jumpTakeoffFrame,
                    touchFrame: cfg.jumpTouchdownFrame,
                    animRate: cfg.jumpAnimScale,
                    out float apexWorld,
                    out float jumpV0,
                    out float jumpGravity);

                Assert.AreEqual(1.45425f, apexWorld, 1e-3f, "Run jump apex must match RigelFrix NIKO_SCALE=2.5.");
                Assert.AreEqual(44.23f, jumpGravity, 0.25f, "Run jump ballistic gravity must match move-jump.js.");
                Assert.AreEqual(11.34f, jumpV0, 0.10f, "Run jump launch v0 must match move-jump.js.");

                // 2. Velocity-Verlet integration reaches exact apex and clamps at terminalVel (-18 m/s)
                float y = 0f;
                float vy = jumpV0;
                float peakY = 0f;
                const float dt = 1f / 120f;
                for (int i = 0; i < 600; i++)
                {
                    float g = (vy < 0f && y < 0f) ? cfg.fallGravity : jumpGravity;
                    float dy = CharacterGravityPhysics.IntegrateVertical(vy, g, cfg.terminalVel, dt, out vy);
                    y += dy;
                    if (y > peakY) peakY = y;
                }
                Assert.AreEqual(apexWorld, peakY, 0.015f, "Velocity-Verlet jump must hit exact authored apex.");
                Assert.AreEqual(cfg.terminalVel, vy, 1e-4f, "Free-fall velocity must clamp smoothly at terminalVel (-18 m/s).");

                // 3. Free-fall off a cliff conserves horizontal sprint momentum even after releasing WASD
                CharacterLocomotionState state = new()
                {
                    MoveDir = Vector3.forward,
                    SpeedMeter = cfg.sprintSpeed,
                    GaitEvolved = true,
                    GaitLevel = 2f,
                };
                CharacterGravityPhysics grav = new(state, cfg);
                grav.RecordSafeGround(new Vector3(5f, 2f, 5f), 90f);
                grav.BeginFreeFall(new Vector3(5f, 2f, 5f));

                Assert.IsTrue(state.Falling);
                Assert.AreEqual(cfg.sprintSpeed, state.AirVel.z, 1e-3f, "Ledge drop must conserve horizontal velocity.");

                // Release WASD for 0.1s mid-fall: gentle airReleaseDrag (2.2/s), never instant ground stop!
                Vector3 delta = grav.StepFreeFallHorizontal(Vector3.zero, 0.1f);
                Assert.Greater(delta.z, 0.75f, "Releasing input mid-fall must conserve forward drift.");
                Assert.Greater(state.SpeedMeter, 7.5f, "Air drag must decelerate gradually, not freeze mid-air.");

                // 4. Swept touchdown & abyss void rescue
                Assert.IsTrue(CharacterGravityPhysics.HasTouchedFloor(prevY: 0.25f, currentY: -0.04f, velY: -18f, hasFloor: true, floorY: 0f));
                Assert.IsFalse(CharacterGravityPhysics.HasTouchedFloor(prevY: 0.25f, currentY: 0.20f, velY: 5f, hasFloor: true, floorY: 0f));
                Assert.IsTrue(grav.ShouldRescueFromVoid(currentY: cfg.voidRescueY - 0.5f, hasFloor: false));
                Assert.IsFalse(grav.ShouldRescueFromVoid(currentY: cfg.voidRescueY - 0.5f, hasFloor: true));
            }
            finally
            {
                Object.DestroyImmediate(cfg);
            }
        }

        [Test]
        public void WalkingGait_DoesNotTriggerArcTurnsOrPathCurvature()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            try
            {
                CharacterLocomotionState state = new()
                {
                    MoveDir = Vector3.left,
                    WasMoving = true,
                    SpeedMeter = cfg.jogSpeed,
                    Sprint = 0f,
                };
                MoveDirectionClassifier dir = new(state, cfg, new PoseInertiaBridge());
                dir.SyncTravel(Vector3.left);
                dir.Evaluate(Vector3.left, 0.05f);

                // Gradual A -> W -> D while walking must NOT trigger Arc steering or curved PathOmega
                DirectionEvalResult walkW = dir.Evaluate(Vector3.forward, 0.016f);
                Assert.IsFalse(dir.IsArcTurnEligible(), "Walking speed must not be eligible for arc turns.");
                Assert.IsFalse(walkW.ArcActive, "Walking turn must not activate ArcActive.");
                Assert.IsFalse(state.ArcSteering, "Walking turn must keep ArcSteering false.");
                Assert.AreNotEqual(MoveDirectionKind.Arc, walkW.Kind, "Walking turn must not classify as Arc.");

                dir.StepSteering(Vector3.forward, 0.016f, recentMoveGap: false, walkW, currentFaceYawRad: -Mathf.PI * 0.5f);
                Assert.AreEqual(0f, state.PathOmega, 1e-4f, "Walking turn must steer directly without curved PathOmega.");
                Assert.Greater(Vector3.Dot(state.MoveDir, Vector3.forward), 0.99f, "Walking MoveDir must align directly to input.");

                // At running speed, the same turn cleanly enables arc steering
                state.SpeedMeter = cfg.runSpeed;
                state.Sprint = 0.65f;
                DirectionEvalResult runD = dir.Evaluate(Vector3.right, 0.016f);
                Assert.IsTrue(dir.IsArcTurnEligible(), "Running speed must enable arc turns.");
                Assert.IsTrue(runD.ArcActive);
                Assert.AreEqual(MoveDirectionKind.Arc, runD.Kind);
            }
            finally
            {
                Object.DestroyImmediate(cfg);
            }
        }

        [Test]
        public void AirborneControl_ReducesRotationAndLateralWhipWhilePreservingMidairControl()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            try
            {
                // 1. Free-fall sideways pull from running speed retains forward momentum while allowing controlled lateral adjustment
                CharacterLocomotionState state = new()
                {
                    MoveDir = Vector3.forward,
                    YawRad = 0f,
                    SpeedMeter = cfg.runSpeed,
                    ShiftHeld = true,
                    GaitLevel = 1f,
                };
                CharacterGravityPhysics grav = new(state, cfg);
                grav.BeginFreeFall(new Vector3(0f, 5f, 0f));

                // Pull 90 deg right for 0.25s in midair
                const float dt = 1f / 60f;
                for (int i = 0; i < 15; i++)
                {
                    grav.StepFreeFallHorizontal(Vector3.right, dt);
                }

                // Player still gets noticeable midair steer & yaw turn, but cannot whip 90 deg instantaneously
                Assert.Greater(state.AirVel.x, 0.4f, "Player must retain usable midair lateral influence.");
                Assert.Greater(state.AirVel.z, 5.0f, "Airborne forward momentum must stay weighted rather than collapsing immediately.");
                Assert.Greater(state.YawRad, 0.35f, "Airborne yaw must still respond to directional input.");
                Assert.Less(state.YawRad, 0.70f, "Airborne rotation rate must be restrained (~2.3 rad/s * 0.25s = ~0.575 rad).");
            }
            finally
            {
                Object.DestroyImmediate(cfg);
            }
        }

        [Test]
        public void LedgeHang_GrabsShimmiesPullsUpDropsAndNeverTriggersWallClimbing()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            GameObject rootGo = new("TestLedgeHangRoot");
            try
            {
                Assert.IsTrue(cfg.enableLedgeHang);
                Assert.IsTrue(cfg.enableLedgePullUp, "Ledge pull-up from hang must be enabled by default.");
                Assert.IsFalse(cfg.enableClimbing, "Vertical wall climbing must stay disabled by default.");

                lib.climbLipOffsetY = 1.7335f;
                lib.climbLipOffsetOut = 0.3644f;
                lib.climbTopLandingInset = 0.4527f;
                lib.climbWallStandOff = 0.40f;
                lib.climbGrabContactTime = 7f / 30f;
                lib.climbUpLastFrame = 3;
                lib.climbUpRootTimes = new[] { 0f, 0.5f, 1.0f, 1.541f };
                lib.climbUpCurve = new[] { 0f, 0.35f, 0.85f, 1.0f };
                lib.climbFwdCurve = new[] { 0f, 0.15f, 0.70f, 1.0f };
                lib.climbToeFloor = new[] { 0.05f, 0.45f, 0.90f, 1.70f };

                float SampleStep(float x, float z, float refY) => z >= 1.0f ? 2.60f : 0f;
                ClimbSurfaceProbe probe = new(SampleStep, lib.climbTopLandingInset, lib.climbWallStandOff);
                const float dt = 1f / 60f;

                bool StepHang(LedgeHangController h, Vector3 input) => h.Step(
                    rig: null,
                    rootTransform: rootGo.transform,
                    cameraImpulse: null,
                    dustVfx: null,
                    dt: dt,
                    liveInput: input,
                    probeFloor: (Vector3 _, out float floorY) => { floorY = 0f; return true; },
                    moveRoot: delta => { rootGo.transform.position += delta; return CollisionFlags.None; },
                    setRootPos: p => rootGo.transform.position = p,
                    snapRootY: y => { Vector3 p = rootGo.transform.position; p.y = y; rootGo.transform.position = p; });

                // 1. Grab -> Settle into Hang -> Shimmy Left/Right -> Backward input never triggers wall climb -> DropOff
                CharacterLocomotionState state = new() { JumpAirborne = true, VelY = -0.5f };
                LedgeHangController hang = new(state, cfg, lib, new PoseInertiaBridge(), probe);
                rootGo.transform.position = new Vector3(0f, 1.00f, 0.45f);
                Assert.IsTrue(hang.TryAttach(null, rootGo.transform, null, Vector3.forward, true, false, false));
                Assert.IsTrue(state.LedgeHanging && state.IsLedgeGrabbing);
                Assert.IsFalse(state.Climbing, "Ledge hanging must never set vertical wall-climbing state.");

                for (int i = 0; i < 40; i++) StepHang(hang, Vector3.zero);
                Assert.AreEqual(LedgeHangStage.Hang, state.LedgeHangStage);
                Assert.AreEqual(CharacterClipId.ClimbHang, state.LedgeHangMotion);

                // Backward input on tall ledge must NOT switch into vertical wall climbing
                for (int i = 0; i < 12; i++) StepHang(hang, Vector3.back);
                Assert.IsTrue(state.LedgeHanging);
                Assert.AreEqual(LedgeHangStage.Hang, state.LedgeHangStage);
                Assert.IsFalse(state.Climbing);

                // Right & Left lateral shimmy
                float xStart = rootGo.transform.position.x;
                for (int i = 0; i < 20; i++) StepHang(hang, Vector3.right);
                float xAfterRight = rootGo.transform.position.x;
                Assert.Greater(xAfterRight, xStart + 0.15f);
                Assert.AreEqual(CharacterClipId.ClimbShimmyRight, state.LedgeHangMotion);

                for (int i = 0; i < 20; i++) StepHang(hang, Vector3.left);
                Assert.Less(rootGo.transform.position.x, xAfterRight - 0.15f);
                Assert.AreEqual(CharacterClipId.ClimbShimmyLeft, state.LedgeHangMotion);

                // Explicit DropOff exits safely into airborne falling
                hang.DropOff(null, rootGo.transform, _ => 0f, p => rootGo.transform.position = p);
                Assert.IsFalse(state.LedgeHanging);
                Assert.IsTrue(state.Falling && state.Airborne);

                // 2. Directional-only toward-wall input must NEVER trigger Pull-Up;
                //    neutral Space (hanging idle) or Space + clear toward-platform triggers Pull-Up onto deck at Jog speed
                //    (and spamming Space during Pull-Up never restarts or glitches it)
                state = new CharacterLocomotionState { JumpAirborne = true, VelY = -0.5f, ShiftHeld = true };
                hang = new LedgeHangController(state, cfg, lib, new PoseInertiaBridge(), probe);
                rootGo.transform.position = new Vector3(0f, 1.00f, 0.45f);
                Assert.IsTrue(hang.TryAttach(null, rootGo.transform, null, Vector3.forward, true, false, false));
                for (int i = 0; i < 40; i++) StepHang(hang, Vector3.zero);

                // Holding straight toward the platform without pressing Space must NEVER auto-pull-up
                for (int i = 0; i < 45; i++)
                {
                    StepHang(hang, Vector3.forward);
                    Assert.AreEqual(LedgeHangStage.Hang, state.LedgeHangStage,
                        "Directional input toward the platform without Space must never initiate Pull-Up.");
                }

                // Neutral Space in hanging idle commits Pull-Up cleanly, and spamming Space never resets it
                Assert.IsTrue(hang.OnJumpPressed(null, rootGo.transform, null, Vector3.zero),
                    "Neutral Space in hanging idle must trigger Ledge PullUp.");
                Assert.AreEqual(LedgeHangStage.PullUp, state.LedgeHangStage);
                StepHang(hang, Vector3.zero);
                float pullTimerAfterStep = state.LedgeHangTimer;
                Assert.IsTrue(hang.OnJumpPressed(null, rootGo.transform, null, Vector3.zero));
                Assert.AreEqual(pullTimerAfterStep, state.LedgeHangTimer, 1e-5f,
                    "Spamming Spacebar during Pull-Up must not reset or restart Pull-Up.");
                Assert.IsFalse(state.Climbing, "Ledge PullUp is owned by LedgeHangController, not ClimbTraversalController.");

                // DropOff must NOT interrupt a committed Pull-Up
                hang.DropOff(null, rootGo.transform, _ => 0f, p => rootGo.transform.position = p);
                Assert.AreEqual(LedgeHangStage.PullUp, state.LedgeHangStage,
                    "DropOff must not cancel an already-committed Pull-Up.");

                bool finishedPullUp = false;
                for (int i = 0; i < 180; i++)
                {
                    if (!StepHang(hang, Vector3.forward))
                    {
                        finishedPullUp = true;
                        break;
                    }
                }
                Assert.IsTrue(finishedPullUp, "Ledge PullUp must finish cleanly onto the deck.");
                Assert.IsFalse(state.LedgeHanging);
                Assert.AreEqual(LocomotionGaitTier.Jog, state.GaitTier, "Post-PullUp must start in Jog for gradual Jog -> Run -> Evolved acceleration.");
                Assert.Less(state.SpeedMeter, cfg.jogSpeed);
                Assert.Greater(state.SpeedMeter, cfg.jogSpeed * 0.60f);
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void LedgePushOff_CameraRelativeOutwardInputAndJump_ExecutesSynchronized180TurnAndAirborneHandoff()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip dummyPushOff = new();
            AnimationClip dummyPushOffMirror = new();
            GameObject rootGo = new("TestLedgePushOffRoot");
            try
            {
                dummyPushOff.SetCurve("", typeof(Transform), "m_LocalPosition.x", AnimationCurve.Linear(0f, 0f, 0.7333f, 0f));
                dummyPushOffMirror.SetCurve("", typeof(Transform), "m_LocalPosition.x", AnimationCurve.Linear(0f, 0f, 0.7333f, 0f));
                lib.ledgePushOff = dummyPushOff;
                lib.ledgePushOffMirror = dummyPushOffMirror;
                lib.ledgePushOffYawDeltaDeg = -180f;
                lib.ledgePushOffYawCurve = new[] { 0f, 0.05f, 0.28f, 0.65f, 0.92f, 1f };
                lib.climbLipOffsetY = 1.7335f;
                lib.climbLipOffsetOut = 0.3644f;
                lib.climbTopLandingInset = 0.4527f;
                lib.climbWallStandOff = 0.40f;
                lib.climbGrabContactTime = 7f / 30f;

                const float dt = 1f / 60f;

                // 1. +Z Ledge (WallIn = +Z, WallOut = -Z) — camera-relative outward input (-Z) + Jump
                float SampleLedgeZ(float x, float z, float refY) => z >= 1.0f ? 3.50f : 0f;
                ClimbSurfaceProbe probeZ = new(SampleLedgeZ, lib.climbTopLandingInset, lib.climbWallStandOff);
                CharacterLocomotionState state = new() { JumpAirborne = true, VelY = -0.5f };
                PoseInertiaBridge inertia = new();
                CharacterStrideClock clock = new(inertia, state, lib);
                MoveLandingController landing = new(state, cfg, lib, inertia, clock);
                LedgeHangController hang = new(state, cfg, lib, inertia, probeZ, clock, landing);

                bool StepHang(LedgeHangController h, Vector3 input, float floorHeight) => h.Step(
                    rig: null,
                    rootTransform: rootGo.transform,
                    cameraImpulse: null,
                    dustVfx: null,
                    dt: dt,
                    liveInput: input,
                    probeFloor: (Vector3 _, out float floorY) => { floorY = floorHeight; return true; },
                    moveRoot: delta =>
                    {
                        Vector3 next = rootGo.transform.position + delta;
                        CollisionFlags flags = CollisionFlags.None;
                        if (next.y <= floorHeight && delta.y < 0f)
                        {
                            next.y = floorHeight;
                            flags |= CollisionFlags.Below;
                        }
                        rootGo.transform.position = next;
                        return flags;
                    },
                    setRootPos: p => rootGo.transform.position = p,
                    snapRootY: y => { Vector3 p = rootGo.transform.position; p.y = y; rootGo.transform.position = p; });

                rootGo.transform.position = new Vector3(0f, 1.90f, 0.45f);
                Assert.IsTrue(hang.TryAttach(null, rootGo.transform, null, Vector3.forward, true, false, false));
                for (int i = 0; i < 40; i++) StepHang(hang, Vector3.zero, -10f);
                Assert.AreEqual(LedgeHangStage.Hang, state.LedgeHangStage);

                Vector3 startHangPos = rootGo.transform.position;
                float startYaw = state.YawRad;

                // Press Jump + outward camera-relative input (-Z)
                Assert.IsTrue(hang.OnJumpPressed(null, rootGo.transform, null, Vector3.back));
                Assert.IsTrue(state.IsLedgePushingOff, "Outward input + Jump must enter LedgePushOff stage.");
                Assert.AreEqual(CharacterClipId.LedgePushOff, state.LedgeHangMotion);
                Assert.IsFalse(state.LedgePushOffMirror);
                Assert.IsFalse(state.Climbing);

                // Repeat Jump press and DropOff during active PushOff must NOT re-trigger or cancel it
                float timerBeforeRepeat = state.LedgeHangTimer;
                Assert.IsTrue(hang.OnJumpPressed(null, rootGo.transform, null, Vector3.back));
                Assert.AreEqual(timerBeforeRepeat, state.LedgeHangTimer, 1e-5f, "Repeat Jump during PushOff must not reset timer.");
                hang.DropOff(null, rootGo.transform, _ => -10f, p => rootGo.transform.position = p);
                Assert.IsTrue(state.IsLedgePushingOff, "DropOff must not cancel active PushOff.");

                float peakY = startHangPos.y;
                bool handedOffToFall = false;
                for (int i = 0; i < 90; i++)
                {
                    bool stillHanging = StepHang(hang, Vector3.zero, -10f);
                    peakY = Mathf.Max(peakY, rootGo.transform.position.y);
                    if (!stillHanging)
                    {
                        handedOffToFall = true;
                        break;
                    }
                }

                Assert.IsTrue(handedOffToFall, "PushOff must complete cleanly and hand off to airborne Falling.");
                Assert.IsFalse(state.LedgeHanging);
                Assert.IsFalse(state.IsLedgePushingOff);
                Assert.IsFalse(state.Climbing);
                Assert.IsTrue(state.Falling && state.Airborne, "PushOff must transition naturally into Falling airborne state.");
                Assert.GreaterOrEqual(state.FallFromGait, 1, "PushOff airborne handoff must keep athletic FallRun gait instead of snapping to FallIdle.");
                Assert.AreEqual(1f, state.FallFastMix, 1e-4f, "PushOff airborne handoff must enter FallRun cleanly.");
                Assert.AreEqual(0f, state.FallTime, 1e-4f, "FallRun must start at phase 0 matching LedgePushOff[-1].");
                Assert.Greater(peakY, startHangPos.y + 0.65f, "PushOff must produce a deliberate upward arc.");
                Assert.Less(rootGo.transform.position.z, startHangPos.z - 2.0f, "PushOff must propel Niko well clear of the +Z wall (-Z).");

                float yawDiffDeg = Mathf.Abs(Mathf.DeltaAngle(startYaw * Mathf.Rad2Deg, state.YawRad * Mathf.Rad2Deg));
                Assert.AreEqual(180f, yawDiffDeg, 2.0f, "PushOff must complete an approximately 180-degree rotation away from the ledge.");

                // 2. Rotated +X Ledge (WallIn = +X, WallOut = -X) + diagonal outward-left input selects mirrored turn
                float SampleLedgeX(float x, float z, float refY) => x >= 1.0f ? 3.50f : 0f;
                ClimbSurfaceProbe probeX = new(SampleLedgeX, lib.climbTopLandingInset, lib.climbWallStandOff);
                state = new CharacterLocomotionState { JumpAirborne = true, VelY = -0.5f };
                hang = new LedgeHangController(state, cfg, lib, inertia, probeX, clock, landing);
                rootGo.transform.position = new Vector3(0.45f, 1.90f, 0f);
                Assert.IsTrue(hang.TryAttach(null, rootGo.transform, null, Vector3.right, true, false, false));
                for (int i = 0; i < 40; i++) StepHang(hang, Vector3.zero, -10f);
                Assert.AreEqual(LedgeHangStage.Hang, state.LedgeHangStage);

                // For WallIn = +X, WallRight = -Z, so WallLeft = +Z. Pull outward-left (-X + 0.45 * +Z) + Jump
                Vector3 outwardLeftX = new Vector3(-1f, 0f, 0.45f).normalized;
                Assert.IsTrue(hang.OnJumpPressed(null, rootGo.transform, null, outwardLeftX));
                Assert.IsTrue(state.IsLedgePushingOff);
                Assert.IsTrue(state.LedgePushOffMirror, "Pulling outward-left must select mirrored left-shoulder PushOff.");
                Assert.AreEqual(CharacterClipId.LedgePushOffMirror, state.LedgeHangMotion);
                Assert.Less(state.LedgePushOffYawDeltaRad, -2.2f, "Mirrored PushOff must rotate counter-clockwise in Unity LH.");

                // 3. Early floor landing during PushOff on a lower ledge (topY = 2.05m, floor = 0m) lands cleanly
                float SampleLowLedgeZ(float x, float z, float refY) => z >= 1.0f ? 2.05f : 0f;
                ClimbSurfaceProbe probeLow = new(SampleLowLedgeZ, lib.climbTopLandingInset, lib.climbWallStandOff);
                state = new CharacterLocomotionState { JumpAirborne = true, VelY = -0.5f };
                landing = new MoveLandingController(state, cfg, lib, inertia, clock);
                hang = new LedgeHangController(state, cfg, lib, inertia, probeLow, clock, landing);
                rootGo.transform.position = new Vector3(0f, 0.45f, 0.45f);
                Assert.IsTrue(hang.TryAttach(null, rootGo.transform, null, Vector3.forward, true, false, false));
                for (int i = 0; i < 40; i++) StepHang(hang, Vector3.zero, 0f);
                Assert.IsTrue(hang.OnJumpPressed(null, rootGo.transform, null, Vector3.back));

                bool exitedEarly = false;
                for (int i = 0; i < 90; i++)
                {
                    if (!StepHang(hang, Vector3.zero, 0f))
                    {
                        exitedEarly = true;
                        break;
                    }
                }
                Assert.IsTrue(exitedEarly, "PushOff must exit cleanly upon touching floor.");
                Assert.IsFalse(state.LedgeHanging);
                Assert.IsFalse(state.Airborne, "Touching floor during PushOff must clear Airborne cleanly.");
                Assert.AreEqual(0f, rootGo.transform.position.y, 0.03f, "Early floor landing must seat root at floor height.");

                // 4. Ledge-to-ledge catch: pushing off +Z ledge (z >= 1.0) across a gap catches opposite -Z ledge (z <= -2.0)
                float SampleFacingLedges(float x, float z, float refY) => (z >= 1.0f || z <= -2.0f) ? 2.60f : 0f;
                ClimbSurfaceProbe probeGap = new(SampleFacingLedges, lib.climbTopLandingInset, lib.climbWallStandOff);
                state = new CharacterLocomotionState { JumpAirborne = true, VelY = -0.5f };
                landing = new MoveLandingController(state, cfg, lib, inertia, clock);
                hang = new LedgeHangController(state, cfg, lib, inertia, probeGap, clock, landing);
                rootGo.transform.position = new Vector3(0f, 1.00f, 0.45f);
                Assert.IsTrue(hang.TryAttach(null, rootGo.transform, null, Vector3.forward, true, false, false));
                for (int i = 0; i < 40; i++) StepHang(hang, Vector3.zero, 0f);
                Assert.AreEqual(LedgeHangStage.Hang, state.LedgeHangStage);
                Assert.Greater(state.LedgeWallIn.z, 0.9f, "Initial hang must face +Z ledge.");

                // Trigger 180 PushOff away (-Z) toward opposite ledge at z = -2.0
                Assert.IsTrue(hang.OnJumpPressed(null, rootGo.transform, null, Vector3.back));
                Assert.AreEqual(LedgeHangStage.PushOff, state.LedgeHangStage);

                bool caughtOppositeLedge = false;
                for (int i = 0; i < 90; i++)
                {
                    StepHang(hang, Vector3.back, 0f);
                    if (state.LedgeHangStage == LedgeHangStage.Grab && state.LedgeWallIn.z < -0.9f)
                    {
                        caughtOppositeLedge = true;
                        break;
                    }
                }
                Assert.IsTrue(caughtOppositeLedge, "180 PushOff reaching an opposite ledge must catch and hang on it.");
                Assert.IsTrue(state.LedgeHanging);
                Assert.Less(state.LedgeWallIn.z, -0.9f, "Caught opposite ledge must face -Z.");
                Assert.IsFalse(state.Climbing);
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(dummyPushOff);
                Object.DestroyImmediate(dummyPushOffMirror);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void LedgeHang_DirectionalInput_CameraRotationAndLedgeOrientationInvariant()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            GameObject rootGo = new("TestLedgeDirRoot");
            try
            {
                lib.climbLipOffsetY = 1.7335f;
                lib.climbLipOffsetOut = 0.3644f;
                lib.climbTopLandingInset = 0.4527f;
                lib.climbWallStandOff = 0.40f;
                lib.climbGrabContactTime = 7f / 30f;
                lib.climbUpLastFrame = 3;
                lib.climbUpRootTimes = new[] { 0f, 0.45f, 0.90f, 1.35f };
                lib.climbUpCurve = new[] { 0f, 0.40f, 0.90f, 1.0f };
                lib.climbFwdCurve = new[] { 0f, 0.15f, 0.80f, 1.0f };
                lib.climbToeFloor = new[] { 0.05f, 0.45f, 1.10f, 1.75f };

                // 1. Verify classifier across multiple camera yaws and ledge orientations (cardinal + 45 deg diagonal)
                float[] cameraYaws = { 0f, 25f, 45f, 90f, 135f, 180f, 225f, 270f, 315f };
                Vector3[] ledgeNormals =
                {
                    Vector3.forward,
                    Vector3.back,
                    Vector3.right,
                    Vector3.left,
                    new Vector3(1f, 0f, 1f).normalized,
                    new Vector3(-1f, 0f, 1f).normalized,
                };

                for (int w = 0; w < ledgeNormals.Length; w++)
                {
                    Vector3 wallIn = ledgeNormals[w];
                    Vector3 wallOut = -wallIn;
                    Vector3 wallRight = ClimbSurfaceProbe.WallRight(wallIn);

                    // Diagonal 45-deg forward-side input must prioritize Shimmy (never accidental Pull-Up!)
                    Vector3 diagRight = (wallIn + wallRight).normalized;
                    Vector3 diagLeft = (wallIn - wallRight).normalized;
                    LedgeHangInputClassification cDiagR = LedgeHangController.ClassifyHangInput(diagRight, wallIn, false, 0, cfg);
                    LedgeHangInputClassification cDiagL = LedgeHangController.ClassifyHangInput(diagLeft, wallIn, false, 0, cfg);
                    Assert.AreEqual(LedgeHangIntent.ShimmyRight, cDiagR.Intent, $"45-deg diag right on wall {w} must ShimmyRight.");
                    Assert.AreEqual(LedgeHangIntent.ShimmyLeft, cDiagL.Intent, $"45-deg diag left on wall {w} must ShimmyLeft.");

                    // Mid-shimmy camera drift (input angled 33 deg from WallIn, dot = 0.838) stays locked in Shimmy via hysteresis
                    Vector3 driftedTowardRight = (wallIn * Mathf.Cos(33f * Mathf.Deg2Rad) + wallRight * Mathf.Sin(33f * Mathf.Deg2Rad)).normalized;
                    LedgeHangInputClassification cHyst = LedgeHangController.ClassifyHangInput(driftedTowardRight, wallIn, wasShimmying: true, activeShimmySign: 1, cfg);
                    Assert.AreEqual(LedgeHangIntent.ShimmyRight, cHyst.Intent, $"Active shimmy hysteresis on wall {w} must resist camera drift.");

                    // Pure toward-top input classifies as PullUp
                    LedgeHangInputClassification cPull = LedgeHangController.ClassifyHangInput(wallIn, wallIn, false, 0, cfg);
                    Assert.AreEqual(LedgeHangIntent.PullUp, cPull.Intent);

                    // Pure away input classifies as Away (push-off prep, no sideways drift)
                    LedgeHangInputClassification cAway = LedgeHangController.ClassifyHangInput(wallOut, wallIn, false, 0, cfg);
                    Assert.AreEqual(LedgeHangIntent.Away, cAway.Intent);

                    // For every camera yaw, verify camera-relative projection resolves shimmy, Space+Toward Pull-Up,
                    // Space+Away Push-Off, and rejects neutral/lateral/45-deg ambiguous Space presses cleanly
                    for (int c = 0; c < cameraYaws.Length; c++)
                    {
                        CameraOrbitMath.ComputeGroundAxes(cameraYaws[c], out Vector3 camFwd, out Vector3 camRight);
                        // Player aims screen stick toward wallRight in camera space:
                        Vector2 stickRight = new Vector2(Vector3.Dot(wallRight, camRight), Vector3.Dot(wallRight, camFwd));
                        Vector3 worldRight = camFwd * stickRight.y + camRight * stickRight.x;
                        LedgeHangInputClassification cCam = LedgeHangController.ClassifyHangInput(worldRight, wallIn, false, 0, cfg);
                        Assert.AreEqual(LedgeHangIntent.ShimmyRight, cCam.Intent,
                            $"Camera yaw {cameraYaws[c]} on wall {w} must resolve sideways camera-relative input as ShimmyRight.");
                        Assert.AreEqual(LedgeHangIntent.PullUp, LedgeHangController.ClassifyJumpAction(worldRight, wallIn, cfg),
                            $"Non-away lateral + Space (e.g. isometric W+D) on camera yaw {cameraYaws[c]} wall {w} must pull up cleanly.");

                        // Player aims screen stick toward wallIn (platform) -> Space triggers PullUp
                        Vector2 stickToward = new Vector2(Vector3.Dot(wallIn, camRight), Vector3.Dot(wallIn, camFwd));
                        Vector3 worldToward = camFwd * stickToward.y + camRight * stickToward.x;
                        Assert.AreEqual(LedgeHangIntent.PullUp, LedgeHangController.ClassifyJumpAction(worldToward, wallIn, cfg),
                            $"Space + toward-platform on camera yaw {cameraYaws[c]} wall {w} must classify as PullUp.");

                        // Player aims screen stick toward wallOut (away) -> Space triggers PushOff (Away)
                        Vector2 stickAway = new Vector2(Vector3.Dot(wallOut, camRight), Vector3.Dot(wallOut, camFwd));
                        Vector3 worldAway = camFwd * stickAway.y + camRight * stickAway.x;
                        Assert.AreEqual(LedgeHangIntent.Away, LedgeHangController.ClassifyJumpAction(worldAway, wallIn, cfg),
                            $"Space + away-from-wall on camera yaw {cameraYaws[c]} wall {w} must classify as Away (PushOff).");
                    }

                    // Neutral Space, Space + Forward, Space + Left + Forward, and Space + Right + Forward -> PullUp;
                    // pure sideways and ambiguous 45-deg away-diagonals + Space -> Idle (ignored cleanly)
                    Assert.AreEqual(LedgeHangIntent.PullUp, LedgeHangController.ClassifyJumpAction(Vector3.zero, wallIn, cfg));
                    Assert.AreEqual(LedgeHangIntent.PullUp, LedgeHangController.ClassifyJumpAction(diagRight, wallIn, cfg));
                    Assert.AreEqual(LedgeHangIntent.PullUp, LedgeHangController.ClassifyJumpAction(diagLeft, wallIn, cfg));
                    Assert.AreEqual(LedgeHangIntent.Idle, LedgeHangController.ClassifyJumpAction((wallOut + wallRight).normalized, wallIn, cfg));
                    Assert.AreEqual(LedgeHangIntent.Idle, LedgeHangController.ClassifyJumpAction((wallOut - wallRight).normalized, wallIn, cfg));
                }

                // 2. Full controller simulation: diagonal shimmy + mid-shimmy camera orbit drift never triggers Pull-Up;
                //    sideways+Jump does not misfire Pull-Up; releasing input smoothly returns to ClimbHang.
                float SampleStep(float x, float z, float refY) => z >= 1.0f ? 2.60f : 0f;
                ClimbSurfaceProbe probe = new(SampleStep, lib.climbTopLandingInset, lib.climbWallStandOff);
                const float dt = 1f / 60f;

                CharacterLocomotionState state = new() { JumpAirborne = true, VelY = -0.5f };
                LedgeHangController hang = new(state, cfg, lib, new PoseInertiaBridge(), probe);
                rootGo.transform.position = new Vector3(0f, 1.00f, 0.45f);
                Assert.IsTrue(hang.TryAttach(null, rootGo.transform, null, Vector3.forward, true, false, false));

                bool StepHang(Vector3 input) => hang.Step(
                    rig: null,
                    rootTransform: rootGo.transform,
                    cameraImpulse: null,
                    dustVfx: null,
                    dt: dt,
                    liveInput: input,
                    probeFloor: (Vector3 _, out float floorY) => { floorY = 0f; return true; },
                    moveRoot: delta => { rootGo.transform.position += delta; return CollisionFlags.None; },
                    setRootPos: p => rootGo.transform.position = p,
                    snapRootY: y => { Vector3 p = rootGo.transform.position; p.y = y; rootGo.transform.position = p; });

                for (int i = 0; i < 40; i++) StepHang(Vector3.zero);
                Assert.AreEqual(LedgeHangStage.Hang, state.LedgeHangStage);

                // Simulate a 45-deg isometric camera single-key press (toward = +0.707, side = +0.707) for 30 frames
                Vector3 isoDiagRight = new Vector3(1f, 0f, 1f).normalized;
                float xBefore = rootGo.transform.position.x;
                for (int i = 0; i < 30; i++)
                {
                    StepHang(isoDiagRight);
                    Assert.AreEqual(LedgeHangStage.Hang, state.LedgeHangStage,
                        "Diagonal lateral shimmy on rotated/isometric camera must NEVER trigger accidental Pull-Up.");
                }
                Assert.Greater(rootGo.transform.position.x, xBefore + 0.30f, "Diagonal lateral shimmy must move smoothly right.");
                Assert.AreEqual(CharacterClipId.ClimbShimmyRight, state.LedgeHangMotion);
                Assert.Greater(state.LedgeHangShimmyBlend, 0.85f);

                // Ambiguous 45-deg away-diagonal + Space must not misfire Pull-Up or Push-Off
                Assert.IsFalse(hang.OnJumpPressed(null, rootGo.transform, null, new Vector3(1f, 0f, -1f).normalized),
                    "Ambiguous 45-deg away-diagonal + Space must not misfire Pull-Up or Push-Off.");
                Assert.AreEqual(LedgeHangStage.Hang, state.LedgeHangStage);

                // Orbit camera slightly mid-shimmy (+12 deg closer toward wall: 33 deg off WallIn) -> still shimmies!
                Vector3 orbited = new Vector3(Mathf.Sin(33f * Mathf.Deg2Rad), 0f, Mathf.Cos(33f * Mathf.Deg2Rad)).normalized;
                for (int i = 0; i < 15; i++)
                {
                    StepHang(orbited);
                    Assert.AreEqual(LedgeHangStage.Hang, state.LedgeHangStage,
                        "Minor camera angle change mid-shimmy must not flip shimmy into Pull-Up.");
                }

                // Release directional input -> returns cleanly to ClimbHang with continuous idle time & smooth blend-out
                float idleBeforeRelease = state.LedgeHangIdleTime;
                for (int i = 0; i < 20; i++) StepHang(Vector3.zero);
                Assert.AreEqual(LedgeHangStage.Hang, state.LedgeHangStage);
                Assert.AreEqual(CharacterClipId.ClimbHang, state.LedgeHangMotion);
                Assert.Greater(state.LedgeHangIdleTime, idleBeforeRelease, "Returning to hang idle must not snap/reset idle clock.");
                Assert.Less(state.LedgeHangShimmyBlend, 0.10f, "Shimmy blend must smoothly decay back to hanging idle.");
                Assert.IsFalse(state.Climbing, "Vertical wall climbing must stay disabled.");
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void LedgeHang_CornersAndCurves_TraverseContinuouslyWithoutPhaseAcceleration()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            GameObject rootGo = new("TestLedgeCornerRoot");
            try
            {
                lib.climbLipOffsetY = 1.7335f;
                lib.climbLipOffsetOut = 0.3644f;
                lib.climbTopLandingInset = 0.4527f;
                lib.climbWallStandOff = 0.40f;
                lib.climbSideStrideMeters = 0.541f;
                lib.climbGrabContactTime = 7f / 30f;

                // 0. Exact edge line intersection check for 90-deg cube corner at (2, 1)
                Assert.IsTrue(LedgeHangController.TryIntersectEdgeLinesXZ(
                    new Vector3(1.8f, 0f, 1.0f), Vector3.forward,
                    new Vector3(2.0f, 0f, 1.5f), Vector3.left,
                    out Vector3 cornerXZ));
                Assert.AreEqual(2.0f, cornerXZ.x, 1e-4f);
                Assert.AreEqual(1.0f, cornerXZ.z, 1e-4f);

                const float dt = 1f / 60f;
                float expectedMaxStep = cfg.climbShimmySpeed * dt * 1.45f;
                float expectedMaxPhaseStep = (cfg.climbShimmySpeed * dt / lib.climbSideStrideMeters) * 1.35f;

                // 1. Sharp 90-degree OUTER corner on a cube-shaped platform: X in [-2..+2], Z in [1..5], TopY = 2.60
                float SampleCube(float x, float z, float refY) => (x >= -2.0f && x <= 2.0f && z >= 1.0f && z <= 5.0f) ? 2.60f : 0f;
                ClimbSurfaceProbe cubeProbe = new(SampleCube, lib.climbTopLandingInset, lib.climbWallStandOff);
                CharacterLocomotionState state = new() { JumpAirborne = true, VelY = -0.5f };
                LedgeHangController hang = new(state, cfg, lib, new PoseInertiaBridge(), cubeProbe);
                rootGo.transform.position = new Vector3(1.65f, 1.00f, 0.45f);
                Assert.IsTrue(hang.TryAttach(null, rootGo.transform, null, Vector3.forward, true, false, false));

                bool StepHang(LedgeHangController h, Vector3 input) => h.Step(
                    rig: null,
                    rootTransform: rootGo.transform,
                    cameraImpulse: null,
                    dustVfx: null,
                    dt: dt,
                    liveInput: input,
                    probeFloor: (Vector3 _, out float floorY) => { floorY = 0f; return true; },
                    moveRoot: delta => { rootGo.transform.position += delta; return CollisionFlags.None; },
                    setRootPos: p => rootGo.transform.position = p,
                    snapRootY: y => { Vector3 p = rootGo.transform.position; p.y = y; rootGo.transform.position = p; });

                for (int i = 0; i < 40; i++) StepHang(hang, Vector3.zero);
                Assert.AreEqual(LedgeHangStage.Hang, state.LedgeHangStage);
                Assert.Greater(state.LedgeWallIn.z, 0.9f, "Initial hang must face +Z south cube face.");

                bool sawCornerTransition = false;
                float maxPosStep = 0f;
                float maxPhaseDelta = 0f;

                // Hold steady right-along-current-face shimmy around the 90-deg outer corner onto the east face (WallIn = -X)
                for (int i = 0; i < 95; i++)
                {
                    Vector3 prevPos = rootGo.transform.position;
                    float prevPhase = state.LedgeHangShimmyPhase;
                    Vector3 rightAlongFace = ClimbSurfaceProbe.WallRight(state.LedgeWallIn);
                    StepHang(hang, rightAlongFace);

                    Assert.IsTrue(state.LedgeHanging && state.LedgeHangStage == LedgeHangStage.Hang,
                        "Outer corner traversal must stay continuously in Hang without re-grabbing or dropping.");
                    Assert.IsFalse(state.Climbing);
                    if (state.LedgeCornerTransitioning) sawCornerTransition = true;

                    float posStep = Vector2.Distance(new Vector2(prevPos.x, prevPos.z), new Vector2(rootGo.transform.position.x, rootGo.transform.position.z));
                    float phaseDelta = state.LedgeHangShimmyPhase - prevPhase;
                    if (phaseDelta < -0.5f) phaseDelta += 1f;
                    maxPosStep = Mathf.Max(maxPosStep, posStep);
                    maxPhaseDelta = Mathf.Max(maxPhaseDelta, Mathf.Abs(phaseDelta));
                }

                Assert.IsTrue(sawCornerTransition, "Cube corner must engage continuous corner arc traversal.");
                Assert.Less(state.LedgeWallIn.x, -0.90f, "Niko must smoothly transition onto the perpendicular east cube face (WallIn = -X).");
                Assert.Greater(rootGo.transform.position.z, 1.15f, "Niko must continue shimmying past the corner onto the adjacent face.");
                Assert.LessOrEqual(maxPosStep, expectedMaxStep, "Outer corner traversal must never teleport or jump root position.");
                Assert.LessOrEqual(maxPhaseDelta, expectedMaxPhaseStep, "Outer corner traversal must never accelerate shimmy animation phase.");

                // 2. Gradually curved cylindrical platform (center (0, 4), radius 3.0m)
                float SampleCylinder(float x, float z, float refY)
                {
                    float dx = x;
                    float dz = z - 4.0f;
                    return (dx * dx + dz * dz <= 9.0f) ? 2.60f : 0f;
                }
                ClimbSurfaceProbe cylProbe = new(SampleCylinder, lib.climbTopLandingInset, lib.climbWallStandOff);
                state = new CharacterLocomotionState { JumpAirborne = true, VelY = -0.5f };
                hang = new LedgeHangController(state, cfg, lib, new PoseInertiaBridge(), cylProbe);
                rootGo.transform.position = new Vector3(0f, 1.00f, 0.45f);
                Assert.IsTrue(hang.TryAttach(null, rootGo.transform, null, Vector3.forward, true, false, false));
                for (int i = 0; i < 40; i++) StepHang(hang, Vector3.zero);

                float startYawDeg = state.LedgeWallYaw * Mathf.Rad2Deg;
                float maxCurvePhaseDelta = 0f;
                for (int i = 0; i < 80; i++)
                {
                    float prevPhase = state.LedgeHangShimmyPhase;
                    Vector3 rightAlongCurve = ClimbSurfaceProbe.WallRight(state.LedgeWallIn);
                    StepHang(hang, rightAlongCurve);
                    float phaseDelta = state.LedgeHangShimmyPhase - prevPhase;
                    if (phaseDelta < -0.5f) phaseDelta += 1f;
                    maxCurvePhaseDelta = Mathf.Max(maxCurvePhaseDelta, Mathf.Abs(phaseDelta));
                }
                float curveYawTravel = Mathf.Abs(Mathf.DeltaAngle(startYawDeg, state.LedgeWallYaw * Mathf.Rad2Deg));
                Assert.Greater(curveYawTravel, 18f, "Curved ledge shimmy must smoothly rotate facing along the curved wall.");
                Assert.LessOrEqual(maxCurvePhaseDelta, expectedMaxPhaseStep, "Curved ledge shimmy must keep constant animation cadence.");

                // 3. Sharp 90-degree INNER (concave) L-wall corner: z >= 1.0 OR x >= 2.0
                float SampleInnerL(float x, float z, float refY) => (z >= 1.0f || x >= 2.0f) ? 2.60f : 0f;
                ClimbSurfaceProbe innerProbe = new(SampleInnerL, lib.climbTopLandingInset, lib.climbWallStandOff);
                state = new CharacterLocomotionState { JumpAirborne = true, VelY = -0.5f };
                hang = new LedgeHangController(state, cfg, lib, new PoseInertiaBridge(), innerProbe);
                rootGo.transform.position = new Vector3(1.35f, 1.00f, 0.45f);
                Assert.IsTrue(hang.TryAttach(null, rootGo.transform, null, Vector3.forward, true, false, false));
                for (int i = 0; i < 40; i++) StepHang(hang, Vector3.zero);

                bool sawInnerCorner = false;
                for (int i = 0; i < 70; i++)
                {
                    Vector3 rightAlongFace = ClimbSurfaceProbe.WallRight(state.LedgeWallIn);
                    StepHang(hang, rightAlongFace);
                    if (state.LedgeCornerTransitioning && state.LedgeCornerIsInner) sawInnerCorner = true;
                }
                Assert.IsTrue(sawInnerCorner, "Concave L-wall must engage continuous inner-corner transition.");
                Assert.Greater(state.LedgeWallIn.x, 0.85f, "Inner corner must transition cleanly onto perpendicular +X wall.");
                Assert.Less(rootGo.transform.position.x, 1.90f, "Inner corner wrap must keep body clear of the perpendicular wall.");

                // 4. Post-corner held-key Pull-Up guard: holding the previous shimmy key (+X, now aligned with +X WallIn)
                //    after completing the 90-deg inner corner must NOT straight-up pull up!
                for (int i = 0; i < 30; i++)
                {
                    StepHang(hang, Vector3.right);
                    Assert.AreEqual(LedgeHangStage.Hang, state.LedgeHangStage,
                        "Key still held from before a 90-deg corner must not immediately trigger Pull-Up on the new face.");
                }

                // And shimmying laterally along the new +X face (WallRight = -Z) works immediately!
                float zBeforeNewFaceShimmy = rootGo.transform.position.z;
                for (int i = 0; i < 20; i++) StepHang(hang, Vector3.back);
                Assert.Less(rootGo.transform.position.z, zBeforeNewFaceShimmy - 0.15f,
                    "Shimmying along the perpendicular face after a 90-deg corner must remain immediately responsive.");

                // 5. Corner-adjacent grab recovery: grabbing within 15cm of a cube corner (skewed 45-deg initial normal)
                //    must still allow shimmying away onto the flat face without deadlocking on normalAngleDeg > 22 deg.
                state = new CharacterLocomotionState { JumpAirborne = true, VelY = -0.5f };
                hang = new LedgeHangController(state, cfg, lib, new PoseInertiaBridge(), cubeProbe);
                rootGo.transform.position = new Vector3(1.88f, 1.00f, 0.45f);
                Assert.IsTrue(hang.TryAttach(null, rootGo.transform, null, Vector3.forward, true, false, false));
                for (int i = 0; i < 40; i++) StepHang(hang, Vector3.zero);
                float xBeforeAway = rootGo.transform.position.x;
                for (int i = 0; i < 25; i++) StepHang(hang, Vector3.left);
                Assert.Less(rootGo.transform.position.x, xBeforeAway - 0.15f,
                    "Grabbing near a 90-deg cube corner must never deadlock shimmying back onto the flat face.");
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void LedgeHandIK_AdaptsIndependentlyToUnevenLedgesAndYieldsOutsideHang()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            GameObject root = new("TestHandIKRoot");
            try
            {
                GameObject armature = new("Armature");
                armature.transform.SetParent(root.transform, false);

                Transform BuildArm(string prefix, float sideX)
                {
                    GameObject upper = new(prefix + "Arm");
                    upper.transform.SetParent(armature.transform, false);
                    upper.transform.position = new Vector3(sideX * 0.22f, 2.30f, 0.64f);

                    GameObject fore = new(prefix + "ForeArm");
                    fore.transform.SetParent(upper.transform, false);
                    fore.transform.position = new Vector3(sideX * 0.24f, 2.48f, 0.82f);

                    GameObject hand = new(prefix + "Hand");
                    hand.transform.SetParent(fore.transform, false);
                    hand.transform.position = new Vector3(sideX * 0.23f, 2.60f, 0.96f);
                    return hand.transform;
                }

                Transform lHand = BuildArm("Left", -1f);
                Transform rHand = BuildArm("Right", +1f);

                CharacterRigController rig = root.AddComponent<CharacterRigController>();
                rig.Configure(armature.transform, null, null, null, null, null);

                // Uneven stepped ledge at z >= 1.0: left side TopY = 2.55m, right side TopY = 2.73m (+18cm step!)
                float SampleUnevenLedge(float x, float z, float refY)
                {
                    if (z < 1.0f) return 0f;
                    return x < 0f ? 2.55f : 2.73f;
                }
                ClimbSurfaceProbe probe = new(SampleUnevenLedge);

                CharacterLocomotionState state = new()
                {
                    LedgeHanging = true,
                    LedgeHangStage = LedgeHangStage.Hang,
                    LedgeWallIn = Vector3.forward,
                    LedgeWallOut = Vector3.back,
                    LedgeWallYaw = 0f,
                    LedgeTopY = 2.64f,
                    LedgeBaseY = 0f,
                    LedgeLipPos = new Vector3(0f, 2.64f, 1.0f),
                };

                CharacterLedgeHandIK handIK = new();
                const float dt = 1f / 60f;
                for (int i = 0; i < 30; i++)
                {
                    // Re-seed authored flat hang hand pose each frame just like PlayableGraph.Evaluate()
                    rig.TryGetBone("LeftArm", out Transform lu);
                    rig.TryGetBone("LeftForeArm", out Transform lf);
                    rig.TryGetBone("RightArm", out Transform ru);
                    rig.TryGetBone("RightForeArm", out Transform rf);
                    lu.localRotation = Quaternion.identity;
                    lf.localRotation = Quaternion.identity;
                    ru.localRotation = Quaternion.identity;
                    rf.localRotation = Quaternion.identity;

                    handIK.Apply(rig, root.transform, state, cfg, null, probe, dt);
                }

                Assert.Greater(handIK.Activity, 0.85f, "LedgeHandIK must engage cleanly during Hang.");
                Assert.IsTrue(handIK.LeftHasContact && handIK.RightHasContact, "Both hands must find independent lip contact.");
                Assert.AreEqual(2.55f + cfg.ledgeHandIKPalmYOffset, lHand.position.y, 0.03f,
                    "Left hand must seat onto the lower 2.55m left ledge surface.");
                Assert.AreEqual(2.73f + cfg.ledgeHandIKPalmYOffset, rHand.position.y, 0.03f,
                    "Right hand must independently reach up onto the higher 2.73m right ledge surface.");
                Assert.Greater(rHand.position.y, lHand.position.y + 0.12f,
                    "Left and right hands must adapt independently to uneven surface heights.");

                // Transitioning into PullUp, PushOff, or Climbing must immediately release hanging hand IK
                state.LedgeHangStage = LedgeHangStage.PullUp;
                handIK.Apply(rig, root.transform, state, cfg, null, probe, dt);
                Assert.AreEqual(0f, handIK.Activity, 1e-5f, "LedgeHandIK must yield immediately during PullUp.");

                state.LedgeHangStage = LedgeHangStage.PushOff;
                handIK.Apply(rig, root.transform, state, cfg, null, probe, dt);
                Assert.AreEqual(0f, handIK.Activity, 1e-5f, "LedgeHandIK must yield immediately during PushOff.");

                state.LedgeHangStage = LedgeHangStage.Hang;
                state.Climbing = true;
                handIK.Apply(rig, root.transform, state, cfg, null, probe, dt);
                Assert.AreEqual(0f, handIK.Activity, 1e-5f, "LedgeHandIK must never run during vertical climbing.");
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(cfg);
            }
        }

        [Test]
        public void LedgeEndpoint_ClampsTravelAndHandsAndGracefullyReleasesUnsupportedHand()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            GameObject root = new("TestLedgeEndpointRoot");
            try
            {
                lib.climbLipOffsetY = 1.7335f;
                lib.climbLipOffsetOut = 0.3644f;
                lib.climbTopLandingInset = 0.4527f;
                lib.climbWallStandOff = 0.40f;
                lib.climbSideStrideMeters = 0.541f;
                lib.climbGrabContactTime = 7f / 30f;

                // Build test upper-body rig (Spine1/2, Shoulders, Arms/ForeArms/Hands)
                GameObject armature = new("Armature");
                armature.transform.SetParent(root.transform, false);
                GameObject spine1 = new("Spine1");
                spine1.transform.SetParent(armature.transform, false);
                GameObject spine2 = new("Spine2");
                spine2.transform.SetParent(spine1.transform, false);

                Transform BuildArm(string prefix, float sideX)
                {
                    GameObject sh = new(prefix + "Shoulder");
                    sh.transform.SetParent(spine2.transform, false);
                    sh.transform.localPosition = new Vector3(sideX * 0.14f, 1.44f, 0f);

                    GameObject upper = new(prefix + "Arm");
                    upper.transform.SetParent(sh.transform, false);
                    upper.transform.localPosition = new Vector3(sideX * 0.08f, 0f, 0f);

                    GameObject fore = new(prefix + "ForeArm");
                    fore.transform.SetParent(upper.transform, false);
                    fore.transform.localPosition = new Vector3(sideX * 0.02f, 0.18f, 0.18f);

                    GameObject hand = new(prefix + "Hand");
                    hand.transform.SetParent(fore.transform, false);
                    hand.transform.localPosition = new Vector3(-sideX * 0.01f, 0.12f, 0.18f);
                    return hand.transform;
                }

                Transform lHand = BuildArm("Left", -1f);
                Transform rHand = BuildArm("Right", +1f);

                CharacterRigController rig = root.AddComponent<CharacterRigController>();
                rig.Configure(armature.transform, null, null, null, null, null);

                // Genuine straight ledge ending at X = +/-1.50 (thin 0.55m depth -> no traversable perpendicular face!)
                float SampleStraightWall(float x, float z, float refY) =>
                    (x >= -1.50f && x <= 1.50f && z >= 1.00f && z <= 1.55f) ? 2.60f : 0f;
                ClimbSurfaceProbe wallProbe = new(SampleStraightWall, lib.climbTopLandingInset, lib.climbWallStandOff);

                // 1. MeasureLedgeExtent detects exact physical distance to the right endpoint
                float measuredRight = wallProbe.MeasureLedgeExtent(
                    new Vector3(1.15f, 2.60f, 1.00f), Vector3.forward, 2.60f, 0f, Vector3.right, 0.65f, lib.climbLipOffsetY + 0.02f);
                Assert.AreEqual(0.35f, measuredRight, 0.04f, "MeasureLedgeExtent must detect physical ledge end at X=1.50.");

                CharacterLocomotionState state = new() { JumpAirborne = true, VelY = -0.5f };
                LedgeHangController hang = new(state, cfg, lib, new PoseInertiaBridge(), wallProbe);
                root.transform.position = new Vector3(1.10f, 1.00f, 0.45f);
                Assert.IsTrue(hang.TryAttach(rig, root.transform, null, Vector3.forward, true, false, false));

                const float dt = 1f / 60f;
                bool StepHang(Vector3 input) => hang.Step(
                    rig: rig,
                    rootTransform: root.transform,
                    cameraImpulse: null,
                    dustVfx: null,
                    dt: dt,
                    liveInput: input,
                    probeFloor: (Vector3 _, out float floorY) => { floorY = 0f; return true; },
                    moveRoot: delta => { root.transform.position += delta; return CollisionFlags.None; },
                    setRootPos: p => root.transform.position = p,
                    snapRootY: y => { Vector3 p = root.transform.position; p.y = y; root.transform.position = p; });

                for (int i = 0; i < 40; i++) StepHang(Vector3.zero);
                Assert.AreEqual(LedgeHangStage.Hang, state.LedgeHangStage);

                // 2. Shimmy right all the way to the genuine right endpoint (X = 1.50)
                CharacterLedgeHandIK handIK = new();
                void ResetAuthPose()
                {
                    spine1.transform.localRotation = Quaternion.identity;
                    spine2.transform.localRotation = Quaternion.identity;
                    foreach (string bn in new[] { "LeftShoulder", "RightShoulder", "LeftArm", "LeftForeArm", "LeftHand", "RightArm", "RightForeArm", "RightHand" })
                    {
                        if (rig.TryGetBone(bn, out Transform t) && t != null) t.localRotation = Quaternion.identity;
                    }
                }

                for (int i = 0; i < 60; i++)
                {
                    StepHang(Vector3.right);
                    ResetAuthPose();
                    handIK.Apply(rig, root.transform, state, cfg, null, wallProbe, dt);
                }

                // Niko must stop inside the physical ledge boundary (never stepping past X = 1.50!)
                Assert.IsTrue(state.LedgeHanging && state.LedgeHangStage == LedgeHangStage.Hang);
                Assert.IsFalse(state.LedgeRightHasCorner, "Thin straight wall end must be classified as a genuine endpoint, not a corner.");
                Assert.LessOrEqual(root.transform.position.x, 1.50f - cfg.ledgeEndpointMinCenterMargin + 0.03f,
                    "Centerline must stay cleanly inside the genuine ledge endpoint.");
                Assert.Less(state.LedgeHangShimmyBlend, 0.25f,
                    "At a genuine ledge endpoint, shimmy blend must settle instead of marching in place.");

                // Right hand has no valid ledge past X=1.50 -> authored one-handed clip takes over
                // (`LedgeRightReleaseWeight -> 1`), Right hand IK cleanly yields (`RightIKWeight -> 0`)
                // so IK NEVER fights the authored release pose, while Left hand keeps solid IK contact!
                Assert.Greater(state.LedgeRightReleaseWeight, 0.85f,
                    "At a genuine right endpoint, authored one-handed release weight must ramp cleanly toward 1.");
                Assert.IsTrue(handIK.LeftHasContact && handIK.LeftIKWeight > 0.80f,
                    "Supported left hand must maintain solid IK contact at right endpoint.");
                Assert.IsTrue(handIK.RightReleased, "Right hand must report released state.");
                Assert.Less(handIK.RightIKWeight, 0.05f,
                    "Released right hand must fade IK weight to 0 so IK never fights the authored release animation.");

                // 2b. Verify shimmy reach lift coordination: lifting RightHand +8cm mid-stride fades Right IK to 0
                //     while planted LeftHand maintains full IK contact, then Right IK smoothly re-engages on plant!
                root.transform.position = new Vector3(0f, 2.60f - lib.climbLipOffsetY, 1.00f - lib.climbLipOffsetOut);
                state.LedgeLipPos = new Vector3(0f, 2.60f, 1.00f);
                state.LedgeLeftExtent = 0.65f;
                state.LedgeRightExtent = 0.65f;
                state.LedgeLeftReleaseWeight = 0f;
                state.LedgeRightReleaseWeight = 0f;
                handIK.Reset();
                for (int i = 0; i < 20; i++)
                {
                    ResetAuthPose();
                    handIK.Apply(rig, root.transform, state, cfg, null, wallProbe, dt);
                }
                Assert.Greater(handIK.LeftIKWeight, 0.80f);
                Assert.Greater(handIK.RightIKWeight, 0.80f);

                // Simulate authored shimmy reach lifting RightHand +8cm above the lip
                Vector3 origRHandLocalPos = rHand.localPosition;
                for (int i = 0; i < 20; i++)
                {
                    ResetAuthPose();
                    rHand.localPosition = origRHandLocalPos + new Vector3(0f, 0.085f, -0.04f);
                    handIK.Apply(rig, root.transform, state, cfg, null, wallProbe, dt);
                }
                Assert.Greater(handIK.LeftIKWeight, 0.80f, "Planted left hand must hold IK contact while right hand lifts to reach.");
                Assert.Less(handIK.RightIKWeight, 0.05f, "Lifted reaching right hand must fade IK to 0 instead of fighting the shimmy arc.");
                Assert.Greater(rHand.position.y, 2.66f, "Lifted reaching right hand must remain at its authored reach height.");
                rHand.localPosition = origRHandLocalPos;

                // 3. Reversing shimmy back left away from the right endpoint smoothly drops release weight
                //    and restores two-handed contact without stale-target snapping!
                root.transform.position = new Vector3(1.42f, 2.60f - lib.climbLipOffsetY, 1.00f - lib.climbLipOffsetOut);
                state.LedgeLipPos = new Vector3(1.42f, 2.60f, 1.00f);
                state.LedgeRightReleaseWeight = 1f;
                for (int i = 0; i < 35; i++)
                {
                    StepHang(Vector3.left);
                    ResetAuthPose();
                    handIK.Apply(rig, root.transform, state, cfg, null, wallProbe, dt);
                }
                Assert.Less(state.LedgeRightReleaseWeight, 0.05f,
                    "Returning onto continuous ledge geometry must blend one-handed release weight back to 0.");
                Assert.IsTrue(handIK.LeftHasContact && handIK.RightHasContact,
                    "Returning onto continuous ledge geometry must re-establish solid two-hand IK contact.");
                Assert.IsFalse(handIK.RightReleased, "Right hand release must clear smoothly once back on the ledge.");
                Assert.AreEqual(2.60f + cfg.ledgeHandIKPalmYOffset, rHand.position.y, 0.04f,
                    "Re-acquired right hand must seat cleanly back onto the 2.60m ledge lip.");

                // 4. Narrow ledge (0.40m wide, X in [-0.20..+0.20]) where BOTH hands approach endpoints:
                //    Both hands clamp strictly inside [-0.20..+0.20] and NEVER release both hands simultaneously!
                float SampleNarrowPillar(float x, float z, float refY) =>
                    (x >= -0.20f && x <= 0.20f && z >= 1.00f && z <= 1.55f) ? 2.60f : 0f;
                ClimbSurfaceProbe narrowProbe = new(SampleNarrowPillar, lib.climbTopLandingInset, lib.climbWallStandOff);
                root.transform.position = new Vector3(0f, 2.60f - lib.climbLipOffsetY, 1.00f - lib.climbLipOffsetOut);
                state.LedgeLipPos = new Vector3(0f, 2.60f, 1.00f);
                state.LedgeTopY = 2.60f;
                state.LedgeLeftExtent = 0.20f;
                state.LedgeRightExtent = 0.20f;
                state.LedgeLeftHasCorner = false;
                state.LedgeRightHasCorner = false;
                state.LedgeLeftReleaseWeight = 0f;
                state.LedgeRightReleaseWeight = 0f;

                handIK.Reset();
                for (int i = 0; i < 25; i++)
                {
                    ResetAuthPose();
                    handIK.Apply(rig, root.transform, state, cfg, null, narrowProbe, dt);
                }
                Assert.IsFalse(handIK.LeftReleased && handIK.RightReleased,
                    "Must never release both hands simultaneously on a narrow ledge.");
                Assert.GreaterOrEqual(lHand.position.x, -0.20f + cfg.ledgeHandEdgeInset - 0.03f,
                    "Left hand must clamp inside the left boundary of a narrow ledge.");
                Assert.LessOrEqual(rHand.position.x, 0.20f - cfg.ledgeHandEdgeInset + 0.03f,
                    "Right hand must clamp inside the right boundary of a narrow ledge.");
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void LedgeEndpoint_StationaryOneHandedIdle_StaysStableAtBothEndsAndOuterCorners()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            GameObject root = new("TestLedgeEdgeIdleRoot");
            try
            {
                lib.climbLipOffsetY = 1.7335f;
                lib.climbLipOffsetOut = 0.3644f;
                lib.climbTopLandingInset = 0.4527f;
                lib.climbWallStandOff = 0.40f;
                lib.climbSideStrideMeters = 0.541f;
                lib.climbGrabContactTime = 7f / 30f;

                GameObject armature = new("Armature");
                armature.transform.SetParent(root.transform, false);
                GameObject spine1 = new("Spine1");
                spine1.transform.SetParent(armature.transform, false);
                GameObject spine2 = new("Spine2");
                spine2.transform.SetParent(spine1.transform, false);

                void BuildArm(string prefix, float sideX)
                {
                    GameObject sh = new(prefix + "Shoulder");
                    sh.transform.SetParent(spine2.transform, false);
                    sh.transform.localPosition = new Vector3(sideX * 0.14f, 1.44f, 0f);

                    GameObject upper = new(prefix + "Arm");
                    upper.transform.SetParent(sh.transform, false);
                    upper.transform.localPosition = new Vector3(sideX * 0.08f, 0f, 0f);

                    GameObject fore = new(prefix + "ForeArm");
                    fore.transform.SetParent(upper.transform, false);
                    fore.transform.localPosition = new Vector3(sideX * 0.02f, 0.18f, 0.18f);

                    GameObject hand = new(prefix + "Hand");
                    hand.transform.SetParent(fore.transform, false);
                    hand.transform.localPosition = new Vector3(-sideX * 0.01f, 0.12f, 0.18f);
                }

                BuildArm("Left", -1f);
                BuildArm("Right", +1f);

                CharacterRigController rig = root.AddComponent<CharacterRigController>();
                rig.Configure(armature.transform, null, null, null, null, null);

                void ResetAuthPose()
                {
                    spine1.transform.localRotation = Quaternion.identity;
                    spine2.transform.localRotation = Quaternion.identity;
                    foreach (string bn in new[] { "LeftShoulder", "RightShoulder", "LeftArm", "LeftForeArm", "LeftHand", "RightArm", "RightForeArm", "RightHand" })
                    {
                        if (rig.TryGetBone(bn, out Transform t) && t != null) t.localRotation = Quaternion.identity;
                    }
                }

                const float dt = 1f / 60f;

                // 1. Straight wall ending at X = +/-1.50 (thin 0.55m depth -> genuine endpoints on both ends)
                float SampleStraightWall(float x, float z, float refY) =>
                    (x >= -1.50f && x <= 1.50f && z >= 1.00f && z <= 1.55f) ? 2.60f : 0f;
                ClimbSurfaceProbe wallProbe = new(SampleStraightWall, lib.climbTopLandingInset, lib.climbWallStandOff);

                CharacterLocomotionState state = new() { JumpAirborne = true, VelY = -0.5f };
                LedgeHangController hang = new(state, cfg, lib, new PoseInertiaBridge(), wallProbe);
                CharacterLedgeHandIK handIK = new();

                bool StepHang(LedgeHangController h, Vector3 input) => h.Step(
                    rig: rig,
                    rootTransform: root.transform,
                    cameraImpulse: null,
                    dustVfx: null,
                    dt: dt,
                    liveInput: input,
                    probeFloor: (Vector3 _, out float floorY) => { floorY = 0f; return true; },
                    moveRoot: delta => { root.transform.position += delta; return CollisionFlags.None; },
                    setRootPos: p => root.transform.position = p,
                    snapRootY: y => { Vector3 p = root.transform.position; p.y = y; root.transform.position = p; });

                // 1a. Shimmy right to ~0.16m from right endpoint, STOP, and stay idle for 3 full seconds (180 frames)
                root.transform.position = new Vector3(1.10f, 1.00f, 0.45f);
                Assert.IsTrue(hang.TryAttach(rig, root.transform, null, Vector3.forward, true, false, false));
                for (int i = 0; i < 40; i++) StepHang(hang, Vector3.zero);

                for (int i = 0; i < 45 && root.transform.position.x < 1.34f; i++)
                {
                    StepHang(hang, Vector3.right);
                    ResetAuthPose();
                    handIK.Apply(rig, root.transform, state, cfg, null, wallProbe, dt);
                }

                for (int i = 0; i < 180; i++)
                {
                    StepHang(hang, Vector3.zero);
                    ResetAuthPose();
                    handIK.Apply(rig, root.transform, state, cfg, null, wallProbe, dt);
                    if (i >= 45)
                    {
                        Assert.AreEqual(0f, state.LedgeHangShimmyBlend, 1e-4f,
                            "Stationary edge idle must not keep blending shimmy animation.");
                        Assert.Greater(state.LedgeRightReleaseWeight, 0.98f,
                            "Unsupported right hand must stay settled in one-handed idle without popping back up.");
                        Assert.AreEqual(CharacterClipId.ClimbHangOneHandL, state.LedgeHangMotion,
                            "Settled right-edge idle must select ClimbHangOneHandL.");
                        Assert.Less(handIK.RightIKWeight, 0.01f,
                            "Released right hand IK must stay at 0 throughout extended stationary idle.");
                        Assert.Greater(handIK.LeftIKWeight, 0.80f,
                            "Supporting left hand must retain solid IK contact throughout extended idle.");
                        Assert.Less(Vector3.Angle(state.LedgeWallIn, Vector3.forward), 4f,
                            "One-sided edge tangent refinement must keep WallIn square at ledge endpoints.");
                    }
                }

                // 1b. Shimmy left to the left endpoint, STOP, stay idle for 3s, then resume shimmying right
                for (int i = 0; i < 200 && root.transform.position.x > -1.36f; i++)
                {
                    StepHang(hang, Vector3.left);
                    ResetAuthPose();
                    handIK.Apply(rig, root.transform, state, cfg, null, wallProbe, dt);
                }

                for (int i = 0; i < 180; i++)
                {
                    StepHang(hang, Vector3.zero);
                    ResetAuthPose();
                    handIK.Apply(rig, root.transform, state, cfg, null, wallProbe, dt);
                    if (i >= 45)
                    {
                        Assert.AreEqual(0f, state.LedgeHangShimmyBlend, 1e-4f,
                            "Stationary left-edge idle must settle shimmy blend to 0.");
                        Assert.Greater(state.LedgeLeftReleaseWeight, 0.98f,
                            "Unsupported left hand must stay settled in one-handed idle.");
                        Assert.AreEqual(CharacterClipId.ClimbHangOneHandR, state.LedgeHangMotion,
                            "Settled left-edge idle must select ClimbHangOneHandR.");
                        Assert.Less(handIK.LeftIKWeight, 0.01f,
                            "Released left hand IK must stay at 0 throughout extended idle.");
                        Assert.Greater(handIK.RightIKWeight, 0.80f,
                            "Supporting right hand must maintain solid IK contact at left endpoint.");
                    }
                }

                // Resume shimmying right away from left endpoint -> smooth recovery to two-handed contact
                for (int i = 0; i < 40; i++)
                {
                    StepHang(hang, Vector3.right);
                    ResetAuthPose();
                    handIK.Apply(rig, root.transform, state, cfg, null, wallProbe, dt);
                }
                Assert.Less(state.LedgeLeftReleaseWeight, 0.05f,
                    "Resuming shimmy away from left endpoint must smoothly restore two-handed hang.");
                Assert.IsTrue(handIK.LeftHasContact && handIK.RightHasContact,
                    "Both hands must regain valid IK contact once back on continuous ledge geometry.");

                // 2. Stopping right near a 90-deg cube outer corner must settle into one-handed idle
                //    (not grip invisible continuation past the corner), and pressing right still wraps the corner!
                float SampleCube(float x, float z, float refY) =>
                    (x >= -1.00f && x <= 1.00f && z >= 1.00f && z <= 3.00f) ? 2.60f : 0f;
                ClimbSurfaceProbe cubeProbe = new(SampleCube, lib.climbTopLandingInset, lib.climbWallStandOff);

                state = new CharacterLocomotionState { JumpAirborne = true, VelY = -0.5f };
                hang = new LedgeHangController(state, cfg, lib, new PoseInertiaBridge(), cubeProbe);
                handIK.Reset();

                root.transform.position = new Vector3(0.55f, 1.00f, 0.45f);
                Assert.IsTrue(hang.TryAttach(rig, root.transform, null, Vector3.forward, true, false, false));
                for (int i = 0; i < 40; i++) StepHang(hang, Vector3.zero);

                // Shimmy right until ~0.14m from the 90-deg outer corner (X = 1.00) and STOP
                for (int i = 0; i < 35 && root.transform.position.x < 0.86f; i++)
                {
                    StepHang(hang, Vector3.right);
                    ResetAuthPose();
                    handIK.Apply(rig, root.transform, state, cfg, null, cubeProbe, dt);
                }

                for (int i = 0; i < 90; i++)
                {
                    StepHang(hang, Vector3.zero);
                    ResetAuthPose();
                    handIK.Apply(rig, root.transform, state, cfg, null, cubeProbe, dt);
                }

                Assert.IsTrue(state.LedgeRightHasCorner, "Cube edge must still recognize the connected 90-deg corner.");
                Assert.Greater(state.LedgeRightReleaseWeight, 0.95f,
                    "Stopping near an outer 90-deg corner with right hand over empty air must settle into one-handed idle.");
                Assert.AreEqual(CharacterClipId.ClimbHangOneHandL, state.LedgeHangMotion);
                Assert.Less(handIK.RightIKWeight, 0.02f,
                    "Released right hand near an outer corner must not grip invisible space.");
                Assert.Greater(handIK.LeftIKWeight, 0.80f,
                    "Supporting left hand must stay firmly anchored on the cube face.");

                // Now push right to traverse around the 90-deg outer corner onto Face 2 (WallIn = Vector3.left)
                bool wrapped = false;
                for (int i = 0; i < 120; i++)
                {
                    StepHang(hang, Vector3.right);
                    ResetAuthPose();
                    handIK.Apply(rig, root.transform, state, cfg, null, cubeProbe, dt);
                    if (!state.LedgeCornerTransitioning && Vector3.Dot(state.LedgeWallIn, Vector3.left) > 0.90f)
                    {
                        wrapped = true;
                        break;
                    }
                }
                Assert.IsTrue(wrapped, "Pushing right from stationary one-handed corner idle must smoothly wrap around the 90-deg corner.");
                Assert.Less(state.LedgeRightReleaseWeight, 0.05f,
                    "Wrapping onto the connected perpendicular face must smoothly restore two-handed hang.");
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void LedgeHang_Transitions_GrabAndShimmySettleAndPushOffToFallAreContinuous()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            GameObject root = new("TestLedgeTransitionRoot");
            try
            {
                lib.climbLipOffsetY = 1.7335f;
                lib.climbLipOffsetOut = 0.3644f;
                lib.climbTopLandingInset = 0.4527f;
                lib.climbWallStandOff = 0.40f;
                lib.climbSideStrideMeters = 0.541f;
                lib.climbGrabContactTime = 7f / 30f;

                GameObject armature = new("Armature");
                armature.transform.SetParent(root.transform, false);
                GameObject hips = new("Hips");
                hips.transform.SetParent(armature.transform, false);
                GameObject spine1 = new("Spine1");
                spine1.transform.SetParent(hips.transform, false);
                GameObject spine2 = new("Spine2");
                spine2.transform.SetParent(spine1.transform, false);

                void BuildArm(string prefix, float sideX)
                {
                    GameObject sh = new(prefix + "Shoulder");
                    sh.transform.SetParent(spine2.transform, false);
                    sh.transform.localPosition = new Vector3(sideX * 0.14f, 1.44f, 0f);
                    GameObject upper = new(prefix + "Arm");
                    upper.transform.SetParent(sh.transform, false);
                    upper.transform.localPosition = new Vector3(sideX * 0.08f, 0f, 0f);
                    GameObject fore = new(prefix + "ForeArm");
                    fore.transform.SetParent(upper.transform, false);
                    fore.transform.localPosition = new Vector3(sideX * 0.02f, 0.18f, 0.18f);
                    GameObject hand = new(prefix + "Hand");
                    hand.transform.SetParent(fore.transform, false);
                    hand.transform.localPosition = new Vector3(-sideX * 0.01f, 0.12f, 0.18f);
                }

                BuildArm("Left", -1f);
                BuildArm("Right", +1f);

                CharacterRigController rig = root.AddComponent<CharacterRigController>();
                rig.Configure(armature.transform, null, null, null, null, null);

                float SampleWall(float x, float z, float refY) => z >= 1.0f ? 2.60f : 0f;
                ClimbSurfaceProbe probe = new(SampleWall, lib.climbTopLandingInset, lib.climbWallStandOff);
                PoseInertiaBridge inertia = new();
                CharacterLocomotionState state = new() { JumpAirborne = true, VelY = -0.5f };
                LedgeHangController hang = new(state, cfg, lib, inertia, probe);
                CharacterLedgeHandIK handIK = new();

                const float dt = 1f / 60f;
                bool StepHang(Vector3 input) => hang.Step(
                    rig: rig,
                    rootTransform: root.transform,
                    cameraImpulse: null,
                    dustVfx: null,
                    dt: dt,
                    liveInput: input,
                    probeFloor: (Vector3 _, out float floorY) => { floorY = 0f; return true; },
                    moveRoot: delta => { root.transform.position += delta; return CollisionFlags.None; },
                    setRootPos: p => root.transform.position = p,
                    snapRootY: y => { Vector3 p = root.transform.position; p.y = y; root.transform.position = p; });

                void ResetAuthPose()
                {
                    foreach (string bn in new[] { "LeftArm", "LeftForeArm", "LeftHand", "RightArm", "RightForeArm", "RightHand" })
                    {
                        if (rig.TryGetBone(bn, out Transform t) && t != null) t.localRotation = Quaternion.identity;
                    }
                }

                // 1. Grab -> Hang triggers PoseInertia bridge (no 1-frame snap) and smoothly ramps Hand IK
                root.transform.position = new Vector3(0f, 1.00f, 0.45f);
                Assert.IsTrue(hang.TryAttach(rig, root.transform, null, Vector3.forward, true, false, false));

                bool settled = false;
                for (int i = 0; i < 60; i++)
                {
                    StepHang(Vector3.zero);
                    inertia.Apply(rig, dt);
                    ResetAuthPose();
                    handIK.Apply(rig, root.transform, state, cfg, inertia, probe, dt);
                    if (state.LedgeHangStage == LedgeHangStage.Hang)
                    {
                        settled = true;
                        Assert.IsTrue(inertia.Active && inertia.Kind == "climb-in",
                            "Grab -> Hang transition must engage a smooth PoseInertia bridge instead of hard-cutting.");
                        break;
                    }
                }
                Assert.IsTrue(settled, "Grab must settle into Hang.");

                for (int i = 0; i < 30; i++)
                {
                    StepHang(Vector3.zero);
                    inertia.Apply(rig, dt);
                    ResetAuthPose();
                    handIK.Apply(rig, root.transform, state, cfg, inertia, probe, dt);
                }
                Assert.IsTrue(handIK.LeftHasContact && handIK.RightHasContact && handIK.Activity > 0.85f);

                // 2. Shimmy -> Hanging Idle from mid-stride lifted phase (0.25):
                //    Must ease out smoothly (no frame-1 cliff), finish placing lifted hand to planted phase 0.5,
                //    and keep valid hand IK contact continuously active without resetting!
                for (int i = 0; i < 20; i++)
                {
                    StepHang(Vector3.right);
                    ResetAuthPose();
                    handIK.Apply(rig, root.transform, state, cfg, inertia, probe, dt);
                }
                state.LedgeHangShimmyPhase = 0.25f;

                // Frame 1 of releasing directional input -> smooth S-curve entry (> 0.90, not an exponential drop!)
                StepHang(Vector3.zero);
                ResetAuthPose();
                handIK.Apply(rig, root.transform, state, cfg, inertia, probe, dt);
                Assert.Greater(state.LedgeHangShimmyBlend, 0.90f,
                    "Releasing shimmy input must ease out smoothly on frame 1 instead of snapping exponentially.");
                Assert.Greater(handIK.Activity, 0.85f,
                    "Shimmy -> Hang idle settle must never reset or drop valid hand IK activity.");

                // Complete settle (~0.25s) -> blend reaches 0, phase settles onto planted 0.50, both hands stay anchored
                for (int i = 0; i < 16; i++)
                {
                    StepHang(Vector3.zero);
                    ResetAuthPose();
                    handIK.Apply(rig, root.transform, state, cfg, inertia, probe, dt);
                }
                Assert.AreEqual(0f, state.LedgeHangShimmyBlend, 1e-4f,
                    "Shimmy blend must settle cleanly to 0 within ~0.22s.");
                Assert.AreEqual(0.5f, state.LedgeHangShimmyPhase, 0.04f,
                    "Mid-stride shimmy phase (0.25) must glide smoothly to planted double-support phase (0.50) during settle.");
                Assert.IsTrue(handIK.LeftHasContact && handIK.RightHasContact,
                    "Valid hand contact targets must stay intact throughout Shimmy -> Hang idle.");
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void LedgeHang_DirectionalPullUp_FromShimmyClickHoldAndEndpoints()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            GameObject root = new("TestDirectionalPullUpRoot");
            try
            {
                lib.climbLipOffsetY = 1.7335f;
                lib.climbLipOffsetOut = 0.3644f;
                lib.climbTopLandingInset = 0.4527f;
                lib.climbWallStandOff = 0.40f;
                lib.climbSideStrideMeters = 0.541f;
                lib.climbGrabContactTime = 7f / 30f;
                lib.climbUpLastFrame = 3;
                lib.climbUpRootTimes = new[] { 0f, 0.45f, 0.90f, 1.35f };
                lib.climbUpCurve = new[] { 0f, 0.35f, 0.85f, 1.0f };
                lib.climbFwdCurve = new[] { 0f, 0.15f, 0.70f, 1.0f };
                lib.climbToeFloor = new[] { 0.05f, 0.45f, 0.90f, 1.70f };

                float SampleWall(float x, float z, float refY) =>
                    (x >= -1.50f && x <= 1.50f && z >= 1.00f && z <= 2.20f) ? 2.60f : 0f;
                ClimbSurfaceProbe probe = new(SampleWall, lib.climbTopLandingInset, lib.climbWallStandOff);
                const float dt = 1f / 60f;

                bool StepHang(LedgeHangController h, Vector3 input, bool jumpHeld = false) => h.Step(
                    rig: null,
                    rootTransform: root.transform,
                    cameraImpulse: null,
                    dustVfx: null,
                    dt: dt,
                    liveInput: input,
                    probeFloor: (Vector3 _, out float floorY) => { floorY = 0f; return true; },
                    moveRoot: delta => { root.transform.position += delta; return CollisionFlags.None; },
                    setRootPos: p => root.transform.position = p,
                    snapRootY: y => { Vector3 p = root.transform.position; p.y = y; root.transform.position = p; },
                    jumpHeld: jumpHeld);

                // 1. Space held BEFORE grabbing (carried over from jump-to-grab) must NOT auto-pull-up on Hang
                CharacterLocomotionState state = new() { JumpAirborne = true, VelY = -0.5f };
                LedgeHangController hang = new(state, cfg, lib, new PoseInertiaBridge(), probe);
                root.transform.position = new Vector3(0f, 1.00f, 0.45f);
                Assert.IsTrue(hang.TryAttach(null, root.transform, null, Vector3.forward, true, false, false));
                for (int i = 0; i < 45; i++) StepHang(hang, Vector3.forward, jumpHeld: true);
                Assert.AreEqual(LedgeHangStage.Hang, state.LedgeHangStage,
                    "Jump Space carried over from before grabbing must not accidentally trigger Pull-Up.");

                // 2. Quick click Space + Left + Forward during active left shimmy pulls up from Niko's actual position
                for (int i = 0; i < 25; i++) StepHang(hang, Vector3.left, jumpHeld: false);
                float xBeforeLeftPull = root.transform.position.x;
                Assert.Less(xBeforeLeftPull, -0.30f, "Niko must have shimmied left before pulling up.");
                Vector3 leftFwd = (Vector3.left + Vector3.forward).normalized;
                Assert.IsTrue(hang.OnJumpPressed(null, root.transform, null, leftFwd),
                    "Space + Left + Forward during left shimmy must immediately initiate Pull-Up.");
                Assert.AreEqual(LedgeHangStage.PullUp, state.LedgeHangStage);
                Assert.AreEqual(xBeforeLeftPull, state.LedgeTopPos.x, 0.05f,
                    "Directional Pull-Up must mantle onto the platform at Niko's actual lateral ledge position.");

                // 3. Hold Space on ambiguous away-diagonal (no pull-up!), release Space while continuing Right
                //    (no delayed queue!), then hold Space and tilt into Right + Forward (or isometric W+D) -> Pull-Up!
                state = new CharacterLocomotionState { JumpAirborne = true, VelY = -0.5f };
                hang = new LedgeHangController(state, cfg, lib, new PoseInertiaBridge(), probe);
                root.transform.position = new Vector3(0f, 1.00f, 0.45f);
                Assert.IsTrue(hang.TryAttach(null, root.transform, null, Vector3.forward, true, false, false));
                for (int i = 0; i < 40; i++) StepHang(hang, Vector3.zero, jumpHeld: false);

                // Press & hold Space on ambiguous 45-deg away-right diagonal -> must NOT pull up or push off
                Vector3 awayRightDiag = (Vector3.back + Vector3.right).normalized;
                Assert.IsFalse(hang.OnJumpPressed(null, root.transform, null, awayRightDiag));
                for (int i = 0; i < 10; i++) StepHang(hang, awayRightDiag, jumpHeld: true);
                Assert.AreEqual(LedgeHangStage.Hang, state.LedgeHangStage);

                // Release Space while continuing Right, then press diagonal Forward+Right without Space -> must NOT pull up
                Vector3 rightFwd = (Vector3.right + Vector3.forward).normalized;
                for (int i = 0; i < 10; i++) StepHang(hang, Vector3.right, jumpHeld: false);
                for (int i = 0; i < 10; i++) StepHang(hang, rightFwd, jumpHeld: false);
                Assert.AreEqual(LedgeHangStage.Hang, state.LedgeHangStage,
                    "Releasing Space must clear hold state immediately with no delayed Pull-Up.");

                // Now press Space on away-right diagonal and hold it while tilting into Right + Forward -> triggers Pull-Up!
                Assert.IsFalse(hang.OnJumpPressed(null, root.transform, null, awayRightDiag));
                StepHang(hang, awayRightDiag, jumpHeld: true);
                Assert.AreEqual(LedgeHangStage.Hang, state.LedgeHangStage);
                float xBeforeRightPull = root.transform.position.x;
                StepHang(hang, rightFwd, jumpHeld: true);
                Assert.AreEqual(LedgeHangStage.PullUp, state.LedgeHangStage,
                    "Holding Space pressed during hang and tilting into Right + Forward must trigger Pull-Up.");
                Assert.AreEqual(xBeforeRightPull, state.LedgeTopPos.x, 0.05f,
                    "Held directional Pull-Up must preserve Niko's actual right-side position along the ledge.");

                // 3b. Isometric 225-deg MovementGym camera: W + D + Space pulls up reliably on front/side wall faces
                CameraOrbitMath.ComputeGroundAxes(225f, out Vector3 isoW, out Vector3 isoD);
                Vector3 isoWD = (isoW + isoD).normalized; // (-1, 0, 0)
                Assert.AreEqual(LedgeHangIntent.PullUp, LedgeHangController.ClassifyJumpAction(isoWD, Vector3.left, cfg),
                    "Isometric W+D+Space on WallIn=-X must PullUp.");
                Assert.AreEqual(LedgeHangIntent.PullUp, LedgeHangController.ClassifyJumpAction(isoWD, Vector3.back, cfg),
                    "Isometric W+D+Space on WallIn=-Z (toward=0) must PullUp.");
                Assert.AreEqual(LedgeHangIntent.PullUp, LedgeHangController.ClassifyJumpAction(isoWD, Vector3.forward, cfg),
                    "Isometric W+D+Space on WallIn=+Z (toward=0) must PullUp.");
                Assert.AreEqual(LedgeHangIntent.Away, LedgeHangController.ClassifyJumpAction(isoWD, Vector3.right, cfg),
                    "Isometric W+D+Space when WallIn=+X (straight away) must PushOff.");

                // 4. Pull-Up near a ledge endpoint from settled one-handed edge idle
                state = new CharacterLocomotionState { JumpAirborne = true, VelY = -0.5f };
                hang = new LedgeHangController(state, cfg, lib, new PoseInertiaBridge(), probe);
                root.transform.position = new Vector3(1.25f, 1.00f, 0.45f);
                Assert.IsTrue(hang.TryAttach(null, root.transform, null, Vector3.forward, true, false, false));
                for (int i = 0; i < 40; i++) StepHang(hang, Vector3.zero, jumpHeld: false);
                for (int i = 0; i < 40; i++) StepHang(hang, Vector3.right, jumpHeld: false);
                for (int i = 0; i < 45; i++) StepHang(hang, Vector3.zero, jumpHeld: false);
                Assert.Greater(state.LedgeRightReleaseWeight, 0.85f, "Must settle into one-handed edge idle near right endpoint.");
                float xAtEdge = root.transform.position.x;

                Assert.IsTrue(hang.OnJumpPressed(null, root.transform, null, rightFwd),
                    "Space + Right + Forward near a ledge endpoint must pull up cleanly from one-handed idle.");
                Assert.AreEqual(LedgeHangStage.PullUp, state.LedgeHangStage);
                Assert.AreEqual(0f, state.LedgeRightReleaseWeight, 1e-4f, "Starting Pull-Up must clear one-handed release weights.");
                Assert.AreEqual(xAtEdge, state.LedgeTopPos.x, 0.05f, "Endpoint Pull-Up must climb from Niko's actual edge position.");
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void RunningFlipKick_JsonAndLibraryMetadata_AreValidAndOrdered()
        {
            string jsonPath = System.IO.Path.Combine(Application.dataPath, "Characters", "Niko", "Data", "running-flip-kick.json");
            string altJsonPath = System.IO.Path.Combine(Application.dataPath, "Characters", "Niko", "Data", "running-flip-kick-alt.json");
            Assert.IsTrue(System.IO.File.Exists(jsonPath), "running-flip-kick.json must exist in Assets/Characters/Niko/Data.");
            Assert.IsTrue(System.IO.File.Exists(altJsonPath), "running-flip-kick-alt.json must exist in Assets/Characters/Niko/Data.");

            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip dummy = new();
            AnimationClip dummyAlt = new();
            try
            {
                lib.runningFlipKick = dummy;
                lib.runningFlipKickAlt = dummyAlt;
                Assert.AreSame(dummy, lib.GetClip(CharacterClipId.RunningFlipKick),
                    "CharacterAnimationLibrary.GetClip must resolve CharacterClipId.RunningFlipKick.");
                Assert.AreSame(dummyAlt, lib.GetClip(CharacterClipId.RunningFlipKickAlt),
                    "CharacterAnimationLibrary.GetClip must resolve CharacterClipId.RunningFlipKickAlt.");
                Assert.Less(lib.runningFlipKickTakeoffFrame, lib.runningFlipKickFlipApexFrame);
                Assert.Less(lib.runningFlipKickFlipApexFrame, lib.runningFlipKickContactFrame);
                Assert.Less(lib.runningFlipKickContactFrame, lib.runningFlipKickFollowThroughFrame);
                Assert.Less(lib.runningFlipKickFollowThroughFrame, lib.runningFlipKickLandFrame);
                Assert.Less(lib.runningFlipKickLandFrame, lib.runningFlipKickLastFrame);
                Assert.Greater(lib.runningFlipKickContactLocalOffset.z, 0.5f,
                    "Striking foot contact offset must project clearly forward along the ball-return trajectory.");
                Assert.Greater(lib.runningFlipKickAltContactLocalOffset.z, 0.5f,
                    "Alt mid-air striking foot contact offset must project clearly forward along the ball-return trajectory.");
            }
            finally
            {
                Object.DestroyImmediate(dummy);
                Object.DestroyImmediate(dummyAlt);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void ClimbTraversal_RecoverableClimbUpExit_StartsAtSlowerJogSpeedWhenEnabled()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            GameObject rootGo = new("TestClimbExitRoot");
            try
            {
                lib.climbLipOffsetY = 1.7335f;
                lib.climbLipOffsetOut = 0.3644f;
                lib.climbTopLandingInset = 0.4527f;
                lib.climbWallStandOff = 0.40f;
                lib.climbUpLastFrame = 3;
                lib.climbUpRootTimes = new[] { 0f, 0.5f, 1.0f, 1.541f };
                lib.climbUpCurve = new[] { 0f, 0.35f, 0.85f, 1.0f };
                lib.climbFwdCurve = new[] { 0f, 0.15f, 0.70f, 1.0f };
                lib.climbToeFloor = new[] { 0.05f, 0.45f, 0.90f, 1.70f };

                float SampleStep(float x, float z, float refY) => z >= 1.0f ? 1.40f : 0f;
                ClimbSurfaceProbe probe = new(SampleStep, lib.climbTopLandingInset, lib.climbWallStandOff);

                // Verify climbing is blocked in default config (enableClimbing == false)
                CharacterLocomotionState state = new()
                {
                    ShiftHeld = true,
                    GaitEvolved = true,
                    GaitLevel = 2f,
                    GaitTier = LocomotionGaitTier.Sprint,
                    RunEvolveT = cfg.sprintEvolveTime,
                    SpeedMeter = cfg.sprintSpeed,
                };
                ClimbTraversalController climb = new(state, cfg, lib, new PoseInertiaBridge(), null, probe);
                rootGo.transform.position = new Vector3(0f, 0f, 0.45f);
                Assert.IsFalse(climb.TryAttach(null, rootGo.transform, null, Vector3.forward, false, false, true),
                    "Climbing must stay inactive in normal gameplay while enableClimbing is false.");

                // Explicitly enable isolated climbing to verify recoverable Jog -> Run -> Evolved exit progression
                cfg.enableClimbing = true;
                Assert.IsTrue(climb.TryAttach(null, rootGo.transform, null, Vector3.forward, false, false, true));
                Assert.IsTrue(state.Climbing);
                Assert.AreEqual(ClimbMode.ClimbUp, state.ClimbMode);

                bool exitedClimb = false;
                for (int i = 0; i < 240; i++)
                {
                    bool still = climb.Step(null, rootGo.transform, 1f / 60f, Vector3.forward, _ => 1.40f, p => rootGo.transform.position = p);
                    if (!still)
                    {
                        exitedClimb = true;
                        break;
                    }
                }

                Assert.IsTrue(exitedClimb, "Recoverable ClimbUp must finish and hand off cleanly to grounded locomotion.");
                Assert.AreEqual(LocomotionGaitTier.Jog, state.GaitTier, "Post-ClimbUp must start in Jog tier, never jumping straight to Run/Sprint.");
                Assert.AreEqual(0f, state.GaitLevel, 1e-4f, "Post-ClimbUp GaitLevel must start at 0 (Jog).");
                Assert.IsFalse(state.GaitEvolved, "Prior Evolved Sprint must not leak across a ClimbUp.");
                Assert.AreEqual(0f, state.RunEvolveT, 1e-4f, "RunEvolveT must reset so Run -> Evolved progresses naturally.");
                Assert.Greater(state.SpeedMeter, cfg.jogSpeed * 0.60f, "Exit speed must preserve smooth forward jogging momentum.");
                Assert.Less(state.SpeedMeter, cfg.jogSpeed, "Exit speed must start below full jogSpeed so acceleration feels gradual.");
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void KickCombo_ConsumesOneGroundedAttackPerClick(int clickCount)
        {
            CharacterAnimationLibrary library = AssetDatabase.LoadAssetAtPath<CharacterAnimationLibrary>(
                "Assets/Characters/Niko/NikoAnimationLibrary.asset");
            Assert.IsNotNull(library.GetClip(CharacterClipId.LowKick));
            Assert.IsNotNull(library.GetClip(CharacterClipId.HighKick));

            GameObject player = new("KickComboTest");
            try
            {
                Transform root = player.transform;
                CharacterLocomotionState state = new();
                CharacterAttackController attack = new(state, null, library, null, null);
                var started = new System.Collections.Generic.List<CharacterClipId>();
                var impacts = new System.Collections.Generic.List<CharacterClipId>();
                Vector3 predictedImpact = Vector3.zero;
                attack.OnAttackStarted += (_, _, _, contact) =>
                {
                    started.Add(state.AttackClip);
                    predictedImpact = contact;
                };
                attack.OnAttackImpact += (contact, _) =>
                {
                    impacts.Add(state.AttackClip);
                    if (!CharacterAttackController.IsGroundedAttackClip(state.AttackClip))
                    {
                        Assert.Less(Vector3.Distance(predictedImpact, contact), 0.001f);
                    }
                };
                bool ProbeFloor(Vector3 _, out float y) { y = 0f; return true; }
                CollisionFlags MoveRoot(Vector3 delta) { root.position += delta; return CollisionFlags.None; }
                void SnapRoot(float y) { root.position = new Vector3(root.position.x, y, root.position.z); }

                state.Airborne = true;
                Assert.IsFalse(attack.RequestKickCombo(null, root, Vector3.right));
                state.Airborne = false;
                for (int i = 0; i < clickCount; i++)
                {
                    Assert.IsTrue(attack.RequestKickCombo(null, root, Vector3.right));
                }
                if (clickCount == 3) Assert.IsFalse(attack.RequestKickCombo(null, root, Vector3.right));

                bool sawRecovery = false;
                for (int i = 0; i < 480 && state.Attacking; i++)
                {
                    attack.StepAirborne(null, root, null, null, 1f / 60f, Vector3.zero,
                        ProbeFloor, MoveRoot, SnapRoot, out _);
                    if (state.AttackInRecovery)
                    {
                        sawRecovery = true;
                        Assert.IsFalse(attack.RequestKickCombo(null, root, Vector3.right));
                    }
                }

                Assert.IsFalse(state.Attacking);
                Assert.AreEqual(clickCount, started.Count);
                CollectionAssert.AreEqual(started, impacts);
                Assert.AreEqual(CharacterClipId.LowKick, started[0]);
                if (clickCount >= 2) Assert.AreEqual(CharacterClipId.HighKick, started[1]);
                if (clickCount == 3) Assert.IsTrue(CharacterAttackController.IsGroundedAttackClip(started[2]));
                Assert.AreEqual(clickCount == 3, sawRecovery);
                Assert.IsTrue(attack.RequestKickCombo(null, root, Vector3.right));
                Assert.AreEqual(CharacterClipId.LowKick, state.AttackClip);
            }
            finally
            {
                Object.DestroyImmediate(player);
            }
        }

        [Test]
        public void AttackController_RunningFlipKick_StartsStepsFiresImpactOnceAndHandsOffCleanly()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip dummyKick = new();
            AnimationClip dummyKickAlt = new();
            AnimationClip dummyGroundedKick = new();
            AnimationClip dummyGroundedKickAlt = new();
            AnimationClip dummyRecovery = new();
            GameObject rootGo = new("TestAttackRoot");
            try
            {
                dummyKick.SetCurve("", typeof(Transform), "m_LocalPosition.x", AnimationCurve.Linear(0f, 0f, 0.7333f, 0f));
                dummyKickAlt.SetCurve("", typeof(Transform), "m_LocalPosition.x", AnimationCurve.Linear(0f, 0f, 0.7333f, 0f));
                dummyGroundedKick.SetCurve("", typeof(Transform), "m_LocalPosition.x", AnimationCurve.Linear(0f, 0f, 1.1167f, 0f));
                dummyGroundedKickAlt.SetCurve("", typeof(Transform), "m_LocalPosition.x", AnimationCurve.Linear(0f, 0f, 1.1167f, 0f));
                dummyRecovery.SetCurve("", typeof(Transform), "m_LocalPosition.x", AnimationCurve.Linear(0f, 0f, 0.75f, 0f));
                lib.runningFlipKick = dummyKick;
                lib.runningFlipKickAlt = dummyKickAlt;
                lib.runningFlipKickLastFrame = 44;
                lib.runningFlipKickTakeoffFrame = 4;
                lib.runningFlipKickFlipApexFrame = 11;
                lib.runningFlipKickContactFrame = 18;
                lib.runningFlipKickFollowThroughFrame = 27;
                lib.runningFlipKickLandFrame = 39;
                lib.runningFlipKickContactLocalOffset = new Vector3(-0.22f, 2.12f, 0.91f);
                lib.runningFlipKickAltContactLocalOffset = new Vector3(-0.29f, 2.05f, 0.85f);
                lib.groundedTornadoKick = dummyGroundedKick;
                lib.groundedTornadoKickAlt = dummyGroundedKickAlt;
                lib.groundedTornadoKickLastFrame = 67;
                lib.groundedTornadoKickPivotFrame = 10;
                lib.groundedTornadoKickTakeoffFrame = 28;
                lib.groundedTornadoKickContactFrame = 40;
                lib.groundedTornadoKickFollowThroughFrame = 48;
                lib.groundedTornadoKickLandFrame = 60;
                lib.groundedTornadoKickContactLocalOffset = new Vector3(-0.22f, 2.12f, 0.91f);
                lib.groundedTornadoKickAltContactLocalOffset = new Vector3(-0.29f, 2.05f, 0.85f);
                lib.groundedTornadoKickRoot = new[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(1.44f, 0f),
                    new Vector2(3.42f, 0f),
                };
                lib.groundedTornadoKickAltRoot = lib.groundedTornadoKickRoot;
                lib.flipKickRecovery = dummyRecovery;
                lib.flipKickRecoveryLastFrame = 45;
                lib.flipKickRecoveryRollStartFrame = 7;
                lib.flipKickRecoveryRollApexFrame = 18;
                lib.flipKickRecoveryHandPushFrame = 29;
                lib.flipKickRecoveryCancelFrame = 37;
                lib.flipKickRecoveryRoot = new[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(1.28f, 0f),
                    new Vector2(2.56f, 0f),
                };

                CharacterLocomotionState state = new();
                PoseInertiaBridge inertia = new();
                CharacterStrideClock clock = new(inertia, state, lib);
                CharacterAttackController attack = new(state, cfg, lib, inertia, clock);

                int startedCount = 0;
                int impactCount = 0;
                Vector3 impactPos = Vector3.zero;
                Vector3 impactDir = Vector3.zero;
                attack.OnAttackStarted += (_, _, _, _) => startedCount++;
                attack.OnAttackImpact += (p, d) => { impactCount++; impactPos = p; impactDir = d; };

                // 1a. Grounded non-evolved Jog/Run must reject ("requires-evolved-sprint")
                state.GaitEvolved = false;
                Assert.AreEqual("requires-evolved-sprint", attack.RejectReason(false));
                Assert.IsFalse(attack.RequestFlipKick(null, rootGo.transform, Vector3.forward, false));
                Assert.IsFalse(state.Attacking);

                // 1b. Grounded Evolved Sprint randomly selects between GroundedTornadoKick & GroundedTornadoKickAlt
                //     with identical length, launch, impact, and recovery-stagger output!
                state.GaitEvolved = true;
                state.ShiftHeld = true;
                state.SpeedMeter = cfg.sprintSpeed;
                rootGo.transform.position = Vector3.zero;
                bool sawPrimaryGnd = false;
                bool sawAltGnd = false;
                Random.State savedRng = Random.state;
                Random.InitState(12345);
                for (int trial = 0; trial < 24; trial++)
                {
                    Assert.IsTrue(attack.RequestFlipKick(null, rootGo.transform, Vector3.forward, false));
                    Assert.IsTrue(CharacterAttackController.IsGroundedAttackClip(state.AttackClip));
                    Assert.AreEqual(1.1167f, state.AttackDur, 0.01f, "Both grounded variants must share identical duration.");
                    if (state.AttackClip == CharacterClipId.GroundedTornadoKick) sawPrimaryGnd = true;
                    if (state.AttackClip == CharacterClipId.GroundedTornadoKickAlt) sawAltGnd = true;
                    attack.Cancel(null, null);
                }
                Random.state = savedRng;
                Assert.IsTrue(sawPrimaryGnd && sawAltGnd, "Grounded Evolved Sprint must randomly trigger both grounded variants.");
                startedCount = 0;
                impactCount = 0;

                Assert.IsTrue(attack.RequestFlipKick(null, rootGo.transform, Vector3.forward, false));
                Assert.IsTrue(state.Attacking);
                Assert.IsTrue(CharacterAttackController.IsGroundedAttackClip(state.AttackClip));
                Assert.IsFalse(state.Airborne, "Grounded Tornado Kick must start grounded during pivot wind-up.");

                bool gndSawLaunch = false;
                bool gndSawRecovery = false;
                bool gndFinished = false;
                for (int i = 0; i < 240; i++)
                {
                    bool still = attack.StepAirborne(
                        null,
                        rootGo.transform,
                        null,
                        null,
                        1f / 60f,
                        Vector3.forward,
                        (Vector3 _, out float floorY) => { floorY = 0f; return true; },
                        delta =>
                        {
                            Vector3 next = rootGo.transform.position + delta;
                            CollisionFlags flags = CollisionFlags.None;
                            if (next.y <= 0f && delta.y < 0f) { next.y = 0f; flags |= CollisionFlags.Below; }
                            rootGo.transform.position = next;
                            return flags;
                        },
                        y => { Vector3 p = rootGo.transform.position; p.y = y; rootGo.transform.position = p; },
                        out _);
                    if (state.Airborne && state.VelY > 4.0f) gndSawLaunch = true;
                    if (state.AttackInRecovery && state.AttackClip == CharacterClipId.FlipKickRecovery) gndSawRecovery = true;
                    if (!still) { gndFinished = true; break; }
                }
                Assert.IsTrue(gndSawLaunch, "Grounded Tornado Kick must launch upward into mid-air at takeoffFrame.");
                Assert.IsTrue(gndSawRecovery, "Grounded Tornado Kick must land seamlessly into FlipKickRecovery roll-out.");
                Assert.IsTrue(gndFinished);
                Assert.AreEqual(1, impactCount, "Grounded Tornado Kick must fire OnAttackImpact exactly once.");
                startedCount = 0;
                impactCount = 0;

                // 2. Mid-air Run jump (JumpFromGait = 1 < 2) must reject ("requires-evolved-sprint")
                state.Jumping = true;
                state.JumpAirborne = true;
                state.JumpLanded = false;
                state.Airborne = true;
                state.JumpFromGait = 1;
                Assert.AreEqual("requires-evolved-sprint", attack.RejectReason(false));
                Assert.IsFalse(attack.RequestFlipKick(null, rootGo.transform, Vector3.forward, false));

                // 3a. Mid-air Evolved Sprint randomly selects between RunningFlipKick & RunningFlipKickAlt
                //     with identical duration (0.7333s) and gameplay output!
                state.JumpFromGait = 2;
                state.SpeedMeter = cfg.sprintSpeed;
                state.ShiftHeld = true;
                rootGo.transform.position = new Vector3(0f, 1.25f, 0f);
                Vector3 launchDir = new Vector3(1f, 0f, 1f).normalized;

                bool sawPrimaryMid = false;
                bool sawAltMid = false;
                Random.State savedMidRng = Random.state;
                Random.InitState(54321);
                for (int trial = 0; trial < 24; trial++)
                {
                    state.Jumping = true;
                    state.JumpAirborne = true;
                    state.JumpLanded = false;
                    state.Airborne = true;
                    state.JumpFromGait = 2;
                    state.AttackAirUsed = false;
                    Assert.IsTrue(attack.RequestFlipKick(null, rootGo.transform, launchDir, false));
                    Assert.IsTrue(CharacterAttackController.IsMidAirAttackClip(state.AttackClip));
                    Assert.AreEqual(0.7333f, state.AttackDur, 0.01f, "Both mid-air variants must share identical duration.");
                    if (state.AttackClip == CharacterClipId.RunningFlipKick) sawPrimaryMid = true;
                    if (state.AttackClip == CharacterClipId.RunningFlipKickAlt) sawAltMid = true;
                    attack.Cancel(null, null);
                }
                Random.state = savedMidRng;
                Assert.IsTrue(sawPrimaryMid && sawAltMid, "Mid-air Evolved Sprint must randomly trigger both mid-air variants.");
                startedCount = 0;
                impactCount = 0;

                // 3b. Mid-air Evolved Sprint jump (JumpFromGait = 2) succeeds, pops upward, fires impact once + hitstop, lands cleanly
                state.Jumping = true;
                state.JumpAirborne = true;
                state.JumpLanded = false;
                state.Airborne = true;
                state.JumpFromGait = 2;
                state.AttackAirUsed = false;
                Assert.IsTrue(attack.RequestFlipKick(null, rootGo.transform, launchDir, false));
                Assert.IsTrue(CharacterAttackController.IsMidAirAttackClip(state.AttackClip));
                Assert.IsTrue(state.Attacking);
                Assert.IsTrue(state.AttackAirUsed);
                Assert.IsTrue(state.IsInSpecialMove);
                Assert.IsTrue(state.IsBusyForAim);
                Assert.Greater(state.VelY, 3.8f, "Mid-air flip-kick must apply an upward anime flip pop.");
                Assert.AreEqual(1, startedCount);
                Assert.IsFalse(attack.RequestFlipKick(null, rootGo.transform, Vector3.back, false), "Re-triggering while active must reject with no input queue.");

                const float dt = 1f / 60f;
                bool finishedToGround = false;
                bool sawHitstop = false;
                bool sawRecoveryRoll = false;
                Vector3 recoveryStartPos = Vector3.zero;
                for (int i = 0; i < 200; i++)
                {
                    bool wasInRec = state.AttackInRecovery;
                    bool still = attack.StepAirborne(
                        null,
                        rootGo.transform,
                        null,
                        null,
                        dt,
                        launchDir,
                        (Vector3 _, out float floorY) => { floorY = 0f; return true; },
                        delta =>
                        {
                            Vector3 next = rootGo.transform.position + delta;
                            CollisionFlags flags = CollisionFlags.None;
                            if (next.y <= 0f && delta.y < 0f)
                            {
                                next.y = 0f;
                                flags |= CollisionFlags.Below;
                            }
                            rootGo.transform.position = next;
                            return flags;
                        },
                        y => { Vector3 p = rootGo.transform.position; p.y = y; rootGo.transform.position = p; },
                        out _);
                    if (state.AttackHitstopT > 0f) sawHitstop = true;
                    if (!wasInRec && state.AttackInRecovery) recoveryStartPos = rootGo.transform.position;
                    if (state.AttackInRecovery && state.AttackClip == CharacterClipId.FlipKickRecovery) sawRecoveryRoll = true;
                    if (!still)
                    {
                        finishedToGround = true;
                        break;
                    }
                }

                Assert.IsTrue(finishedToGround, "Mid-air flip-kick over ground must complete parkour roll-out and exit cleanly.");
                Assert.IsTrue(sawHitstop, "Anime impact must trigger crisp local hitstop freeze.");
                Assert.IsTrue(sawRecoveryRoll, "Touching ground after kick must transition into parkour shoulder-roll recovery clip.");
                Assert.Greater(Vector3.Distance(recoveryStartPos, rootGo.transform.position), 3.0f,
                    "Parkour roll recovery must carry forward along flipKickRecoveryRoot.x (never stall in place).");
                Assert.IsFalse(state.Attacking);
                Assert.IsFalse(state.AttackInRecovery);
                Assert.IsFalse(state.AttackAirUsed, "Landing on ground must refresh mid-air attack charge.");
                Assert.IsFalse(state.Airborne);
                Assert.IsTrue(state.GaitEvolved, "Landing while holding Shift + directional input must preserve Evolved Sprint flow.");
                Assert.AreEqual(1, impactCount, "OnAttackImpact must fire exactly once per kick.");
                Assert.Greater(Vector3.Dot(impactDir, launchDir), 0.99f, "Impact kick direction must align with launch direction.");
                Assert.Greater(impactPos.y, 2.5f, "Mid-air impact position must reflect airborne altitude + high-kick contact offset.");

                // 4. High-altitude Evolved Sprint free-fall exits into FallRun and blocks a second mid-air kick ("air-used")
                state.Falling = true;
                state.Airborne = true;
                state.FallFromGait = 2;
                state.VelY = -2.0f;
                rootGo.transform.position = new Vector3(0f, 18.0f, 0f);
                Assert.IsTrue(attack.RequestFlipKick(null, rootGo.transform, Vector3.forward, false));

                bool finishedInAir = false;
                for (int i = 0; i < 120; i++)
                {
                    bool still = attack.StepAirborne(
                        null,
                        rootGo.transform,
                        null,
                        null,
                        dt,
                        Vector3.forward,
                        (Vector3 _, out float floorY) => { floorY = 0f; return true; },
                        delta => { rootGo.transform.position += delta; return CollisionFlags.None; },
                        _ => { },
                        out _);
                    if (!still)
                    {
                        finishedInAir = true;
                        break;
                    }
                }

                Assert.IsTrue(finishedInAir);
                Assert.IsFalse(state.Attacking);
                Assert.IsTrue(state.Falling && state.Airborne, "Finishing high in mid-air must hand off cleanly to airborne FallRun.");
                Assert.IsTrue(state.AttackAirUsed, "Airborne finish must keep AttackAirUsed locked until landing.");
                Assert.AreEqual("air-used", attack.RejectReason(false), "Second mid-air flip-kick before landing must be rejected.");

                // 5. Verify restrained solid-body Squash & Stretch curves (<= 12% peak limb, <= 6% spine, settles to 1.0 before TouchdownEnableNorm)
                CharacterAttackController.SegmentedSquashStretch midBow = CharacterAttackController.EvaluateMidAirSegmentedSquashStretch(11f / 44f);
                CharacterAttackController.EvaluateAnimeSquashStretch(0.44f, out float whipSy, out float whipLeg);
                CharacterAttackController.EvaluateAnimeSquashStretch(0.84f, out float seamSy, out float seamLeg);
                CharacterAttackController.SegmentedSquashStretch gndTakeoff = CharacterAttackController.EvaluateGroundedSegmentedSquashStretch(28f / 67f, 28f / 67f, 40f / 67f);
                CharacterAttackController.SegmentedSquashStretch midImpact = CharacterAttackController.EvaluateMidAirSegmentedSquashStretch(0.44f);
                Assert.Greater(midBow.SpineSy, 1.02f, "Aerial bow-draw should subtly open torso.");
                Assert.Greater(midBow.ArmsSy, 1.03f, "Aerial bow-draw should subtly extend arms.");
                Assert.Less(midBow.RightLegSy, 0.96f, "Cocked right kicking leg should subtly compress during bow-draw.");
                Assert.Greater(whipSy, 1.06f, "Horizontal volley snap should add subtle impact stretch.");
                Assert.LessOrEqual(whipSy, 1.12f, "Body stretch must stay restrained (no rubbery mesh distortion).");
                Assert.GreaterOrEqual(whipLeg, 1.09f, "Kicking leg should receive subtle peak whip emphasis.");
                Assert.LessOrEqual(whipLeg, 1.13f, "Kicking leg stretch must stay <= 13% solid-body clamp.");
                Assert.Greater(gndTakeoff.LeftLegSy, 1.05f, "Grounded takeoff push-off leg should subtly elongate.");
                Assert.Greater(midImpact.SpineSy, 1.04f, "Torso spine chain should subtly elongate on impact arch.");
                Assert.LessOrEqual(midImpact.SpineSy, 1.08f, "Torso stretch must stay restrained.");
                Assert.Greater(midImpact.ArmsSy, 1.04f, "Windmill arms should subtly extend on opposing fling.");
                Assert.AreEqual(1.0f, seamSy, 1e-4f, "Body scale must settle to 1.0 before TouchdownEnableNorm for a zero-pop seam.");
                Assert.AreEqual(1.0f, seamLeg, 1e-4f);

                Assert.AreEqual(1.00f, StylizedSkinnedSmear.ClassifyLegMaskWeight("RightFoot", out bool rF, out _), 1e-4f);
                Assert.IsTrue(rF);
                Assert.AreEqual(0.68f, StylizedSkinnedSmear.ClassifyLegMaskWeight("RightLeg", out _, out _), 1e-4f);
                Assert.AreEqual(0.14f, StylizedSkinnedSmear.ClassifyLegMaskWeight("RightUpLeg", out _, out _), 1e-4f);
                Assert.AreEqual(0.00f, StylizedSkinnedSmear.ClassifyLegBoneLagWeight("Hips"), 1e-4f,
                    "Hips must not lag during a 360-deg aerial spin smear.");

                // 6. Fall-recovery stagger lock: during AttackInRecovery, jump/roll/ledge-hang/vault/wall-climb are all blocked,
                //    sideways input cannot steer or early-cancel recovery, and hitting a wall arrests roll carry cleanly.
                MoveStopController stop = new(state, cfg, lib, inertia, clock);
                MoveDirectionClassifier dirCls = new(state, cfg, inertia);
                MoveTurn180Controller turn = new(state, cfg, lib, inertia, clock, dirCls);
                MoveLandingController land = new(state, cfg, lib, inertia, clock);
                MoveJumpController jumpCtrl = new(state, cfg, lib, inertia, clock, stop, turn, land);
                MoveRollController rollCtrl = new(state, cfg, lib, inertia, clock, stop, turn, land);
                lib.jump = dummyKick;
                lib.roll = dummyRecovery;
                ClimbSurfaceProbe wallProbe = new((x, z, _) => z >= 0.8f ? 2.4f : 0f, 0.45f, 0.40f);
                LedgeHangController hangCtrl = new(state, cfg, lib, inertia, wallProbe, clock, land);
                LedgeVaultController vaultCtrl = new(state, cfg, lib, inertia, clock, wallProbe);
                ClimbTraversalController climbCtrl = new(state, cfg, lib, inertia, clock, wallProbe, jumpCtrl);

                state.Attacking = true;
                state.AttackInRecovery = true;
                state.AttackClip = CharacterClipId.FlipKickRecovery;
                state.AttackTimer = 0f;
                state.AttackDur = 0.75f;
                state.AttackDir = Vector3.forward;
                state.Airborne = false;
                state.Falling = false;
                rootGo.transform.position = new Vector3(0f, 0f, 0.25f);

                Assert.AreEqual("busy-attack", jumpCtrl.RejectReason(false), "Jump must be rejected during fall-recovery stagger.");
                Assert.AreEqual("busy-attack", rollCtrl.RejectReason(false), "Roll must be rejected during fall-recovery stagger.");
                Assert.IsFalse(hangCtrl.TryAttach(null, rootGo.transform, null, Vector3.forward, false, false, true),
                    "Ledge hang must be blocked during fall-recovery stagger.");
                Assert.IsFalse(vaultCtrl.TryAttach(null, rootGo.transform, null, Vector3.forward, false, false, true),
                    "Ledge vault must be blocked during fall-recovery stagger.");
                cfg.enableClimbing = true;
                Assert.IsFalse(climbCtrl.TryAttach(null, rootGo.transform, null, Vector3.forward, false, false, true),
                    "Wall climbing must be blocked during fall-recovery stagger.");
                cfg.enableClimbing = false;

                // Stepping to full completion with strong sideways input must NOT steer AttackDir or early-cancel before norm >= 1f
                CharacterAttackController staggerAttack = new(state, cfg, lib, inertia, clock);
                int staggerTicks = 0;
                bool wallHitTriggered = false;
                float wallPosZ = 0f;
                for (int i = 0; i < 60; i++)
                {
                    bool stillRec = staggerAttack.StepAirborne(
                        null,
                        rootGo.transform,
                        null,
                        null,
                        dt,
                        Vector3.right,
                        (Vector3 _, out float floorY) => { floorY = 0f; return true; },
                        delta =>
                        {
                            Vector3 next = rootGo.transform.position + delta;
                            if (next.z >= 0.65f)
                            {
                                next.z = 0.65f;
                                rootGo.transform.position = next;
                                wallHitTriggered = true;
                                wallPosZ = next.z;
                                return CollisionFlags.Sides;
                            }
                            rootGo.transform.position = next;
                            return CollisionFlags.None;
                        },
                        y => { Vector3 p = rootGo.transform.position; p.y = y; rootGo.transform.position = p; },
                        out _);
                    staggerTicks++;
                    if (stillRec)
                    {
                        Assert.Greater(Vector3.Dot(state.AttackDir, Vector3.forward), 0.999f,
                            "Fall-recovery stagger must ignore directional steering.");
                    }
                    else
                    {
                        break;
                    }
                }
                Assert.GreaterOrEqual(staggerTicks, 45, "Fall-recovery stagger must run to full completion (no early move-cancel).");
                Assert.IsTrue(wallHitTriggered);
                Assert.AreEqual(wallPosZ, rootGo.transform.position.z, 1e-4f, "Wall contact during recovery must halt forward roll carry cleanly.");
                Assert.IsFalse(state.Attacking);
                Assert.IsFalse(state.AttackInRecovery);
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(dummyKick);
                Object.DestroyImmediate(dummyKickAlt);
                Object.DestroyImmediate(dummyGroundedKick);
                Object.DestroyImmediate(dummyGroundedKickAlt);
                Object.DestroyImmediate(dummyRecovery);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void DekuSmashPunch_JsonLibraryAndController_LaunchesImpactsAndRecoversCleanly()
        {
            string jsonPath = System.IO.Path.Combine(Application.dataPath, "Characters", "Niko", "Data", "deku-smash-punch.json");
            Assert.IsTrue(System.IO.File.Exists(jsonPath), "deku-smash-punch.json must exist in Assets/Characters/Niko/Data.");

            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip dummyPunch = new();
            AnimationClip dummyRecovery = new();
            GameObject rootGo = new("TestDekuPunchRoot");
            try
            {
                dummyPunch.SetCurve("", typeof(Transform), "m_LocalPosition.x", AnimationCurve.Linear(0f, 0f, 1.3833f, 0f));
                dummyRecovery.SetCurve("", typeof(Transform), "m_LocalPosition.x", AnimationCurve.Linear(0f, 0f, 0.7500f, 0f));
                lib.dekuSmashPunch = dummyPunch;
                lib.flipKickRecovery = dummyRecovery;
                lib.dekuSmashPunchLastFrame = 83;
                lib.dekuSmashPunchCrouchFrame = 11;
                lib.dekuSmashPunchTakeoffFrame = 18;
                lib.dekuSmashPunchWindupApexFrame = 40;
                lib.dekuSmashPunchContactFrame = 48;
                lib.dekuSmashPunchFollowThroughFrame = 56;
                lib.dekuSmashPunchLandFrame = 74;
                lib.dekuSmashPunchContactLocalOffset = new Vector3(0.0313f, 1.2042f, 1.0098f);
                lib.dekuSmashPunchRoot = new[] { new Vector2(0f, 0f), new Vector2(0.42f, 0f), new Vector2(1.90f, 0f) };
                lib.flipKickRecoveryLastFrame = 45;
                lib.flipKickRecoveryRoot = new[] { new Vector2(0f, 0f), new Vector2(1.40f, 0f), new Vector2(2.60f, 0f) };

                Assert.AreSame(dummyPunch, lib.GetClip(CharacterClipId.DekuSmashPunch),
                    "CharacterAnimationLibrary.GetClip must resolve CharacterClipId.DekuSmashPunch.");
                Assert.Less(lib.dekuSmashPunchCrouchFrame, lib.dekuSmashPunchTakeoffFrame);
                Assert.Less(lib.dekuSmashPunchTakeoffFrame, lib.dekuSmashPunchWindupApexFrame);
                Assert.Less(lib.dekuSmashPunchWindupApexFrame, lib.dekuSmashPunchContactFrame);
                Assert.Less(lib.dekuSmashPunchContactFrame, lib.dekuSmashPunchLandFrame);
                Assert.Greater(lib.dekuSmashPunchContactLocalOffset.z, 0.82f);

                CharacterLocomotionState state = new();
                PoseInertiaBridge inertia = new();
                CharacterStrideClock clock = new(inertia, state, lib);
                CharacterAttackController attack = new(state, cfg, lib, inertia, clock);

                int impactCount = 0;
                attack.OnAttackImpact += (_, _) => impactCount++;

                // Grounded idle (no evolved sprint required!) must succeed cleanly
                state.GaitEvolved = false;
                state.Airborne = false;
                rootGo.transform.position = Vector3.zero;
                Assert.IsNull(attack.RejectPunchReason(false));
                Assert.IsTrue(attack.RequestSmashPunch(null, rootGo.transform, Vector3.forward, false));
                Assert.IsTrue(state.Attacking);
                Assert.AreEqual(CharacterClipId.DekuSmashPunch, state.AttackClip);
                Assert.IsFalse(state.Airborne, "Deku Smash Punch must begin grounded in deep tiger crouch.");

                bool sawLaunch = false;
                bool sawHitstop = false;
                bool sawRecovery = false;
                bool finished = false;
                for (int i = 0; i < 240; i++)
                {
                    bool still = attack.StepAirborne(
                        null,
                        rootGo.transform,
                        null,
                        null,
                        1f / 60f,
                        Vector3.forward,
                        (Vector3 _, out float floorY) => { floorY = 0f; return true; },
                        delta =>
                        {
                            Vector3 next = rootGo.transform.position + delta;
                            CollisionFlags flags = CollisionFlags.None;
                            if (next.y <= 0f && delta.y < 0f) { next.y = 0f; flags |= CollisionFlags.Below; }
                            rootGo.transform.position = next;
                            return flags;
                        },
                        y => { Vector3 p = rootGo.transform.position; p.y = y; rootGo.transform.position = p; },
                        out _);
                    if (state.Airborne && state.VelY > 5.0f) sawLaunch = true;
                    if (state.AttackHitstopT > 0f) sawHitstop = true;
                    if (state.AttackInRecovery && state.AttackClip == CharacterClipId.FlipKickRecovery) sawRecovery = true;
                    if (!still) { finished = true; break; }
                }

                Assert.IsTrue(sawLaunch, "Deku Smash Punch must launch into mid-air at takeoffFrame.");
                Assert.IsTrue(sawHitstop, "Deku Smash Punch must trigger impact hitstop at contactFrame.");
                Assert.IsTrue(sawRecovery, "Deku Smash Punch touchdown must chain into FlipKickRecovery parkour shoulder roll.");
                Assert.IsTrue(finished, "Deku Smash Punch + landing recovery must complete cleanly and restore grounded control.");
                Assert.AreEqual(1, impactCount, "Deku Smash Punch must fire OnAttackImpact exactly once.");
                Assert.IsFalse(state.Attacking);
                Assert.IsFalse(state.AttackInRecovery);
                Assert.IsFalse(state.Airborne);

                CharacterAttackController.SegmentedSquashStretch crouchSeg = CharacterAttackController.EvaluateDekuSmashSegmentedSquashStretch(11f / 83f);
                CharacterAttackController.SegmentedSquashStretch smashSeg = CharacterAttackController.EvaluateDekuSmashSegmentedSquashStretch(51f / 83f);
                CharacterAttackController.SegmentedSquashStretch seamSeg = CharacterAttackController.EvaluateDekuSmashSegmentedSquashStretch(0.89f);
                Assert.Less(crouchSeg.SpineSy, 0.96f, "Crouch anticipation should subtly compress torso.");
                Assert.GreaterOrEqual(crouchSeg.SpineSy, 0.90f, "Crouch compression must stay within restrained solid-body bounds.");
                Assert.Greater(smashSeg.ArmsSy, 1.08f, "Detroit Smash impact should subtly accentuate punching arm.");
                Assert.LessOrEqual(smashSeg.ArmsSy, 1.13f, "Detroit Smash stretch must stay <= 13% solid-body clamp.");
                Assert.AreEqual(1.0f, seamSeg.PelvisSy, 1e-4f, "Body scale must settle to 1.0 before touchdown seam.");
                Assert.AreEqual(1.0f, seamSeg.ArmsSy, 1e-4f);
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(dummyPunch);
                Object.DestroyImmediate(dummyRecovery);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void KickCombo_ThreeHitLmbChain_TransitionsAtChainTimeThroughHeroicTornadoLanding()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip lowClip = new() { name = "Niko_LowKick_Test" };
            lowClip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 0.9500f, 0f));
            AnimationClip highClip = new() { name = "Niko_HighKick_Test" };
            highClip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 0.9333f, 0f));
            AnimationClip torClip = new() { name = "Niko_ComboTornadoKick_Test" };
            torClip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 1.3500f, 0f));

            lib.lowKick = new GroundKickClipData
            {
                clip = lowClip,
                contactTime = 16f / 60f,
                chainTime = 32f / 60f,
                contactLocalOffset = new Vector3(-0.09f, 0.75f, 1.10f),
                root = new[] { Vector2.zero, new Vector2(0.43f, -0.14f) },
            };
            lib.highKick = new GroundKickClipData
            {
                clip = highClip,
                contactTime = 16f / 60f,
                chainTime = 36f / 60f,
                contactLocalOffset = new Vector3(-0.16f, 1.72f, 1.01f),
                root = new[] { Vector2.zero, new Vector2(0.24f, 0.02f) },
            };
            lib.comboTornadoKick = torClip;
            lib.comboTornadoKickLastFrame = 81;
            lib.comboTornadoKickPivotFrame = 6;
            lib.comboTornadoKickTakeoffFrame = 18;
            lib.comboTornadoKickContactFrame = 29;
            lib.comboTornadoKickFollowThroughFrame = 37;
            lib.comboTornadoKickLandFrame = 47;
            lib.comboTornadoKickContactLocalOffset = new Vector3(-0.34f, 2.14f, 0.85f);
            lib.comboTornadoKickRoot = new[] { Vector2.zero, new Vector2(1.49f, 0f) };

            GameObject rootGo = new("NikoComboTestRoot");
            try
            {
                CharacterLocomotionState state = new();
                CharacterStrideClock clock = new(null, state, lib);
                CharacterAttackController attack = new(state, cfg, lib, null, clock);

                int impactCount = 0;
                attack.OnAttackImpact += (_, _) => impactCount++;

                // 3 rapid LMB clicks -> full Low -> High -> ComboTornadoKick chain
                Assert.IsTrue(attack.RequestKickCombo(null, rootGo.transform, Vector3.forward));
                Assert.AreEqual(CharacterClipId.LowKick, state.AttackClip);
                Assert.IsTrue(attack.RequestKickCombo(null, rootGo.transform, Vector3.forward));
                Assert.IsTrue(attack.RequestKickCombo(null, rootGo.transform, Vector3.forward));
                Assert.IsFalse(attack.RequestKickCombo(null, rootGo.transform, Vector3.forward), "Combo caps cleanly at 3 hits.");

                bool sawHigh = false;
                bool sawTornado = false;
                bool sawTornadoAirborne = false;
                bool sawTornadoLand = false;
                bool finished = false;
                const float dt = 1f / 60f;

                for (int step = 0; step < 260; step++)
                {
                    bool active = attack.StepAirborne(
                        null,
                        rootGo.transform,
                        null,
                        null,
                        dt,
                        Vector3.zero,
                        (Vector3 _, out float fy) => { fy = 0f; return true; },
                        delta =>
                        {
                            rootGo.transform.position += delta;
                            return rootGo.transform.position.y <= 0.001f ? CollisionFlags.Below : CollisionFlags.None;
                        },
                        y =>
                        {
                            Vector3 p = rootGo.transform.position;
                            p.y = y;
                            rootGo.transform.position = p;
                        },
                        out _);

                    if (state.AttackClip == CharacterClipId.HighKick) sawHigh = true;
                    if (state.AttackClip == CharacterClipId.ComboTornadoKick)
                    {
                        sawTornado = true;
                        if (state.Airborne && rootGo.transform.position.y > 0.25f) sawTornadoAirborne = true;
                        if (state.AttackLandFired) sawTornadoLand = true;
                    }
                    if (!active)
                    {
                        finished = true;
                        break;
                    }
                }

                Assert.IsTrue(sawHigh, "Second click must chain into HighKick.");
                Assert.IsTrue(sawTornado, "Third click must chain into ComboTornadoKick.");
                Assert.IsTrue(sawTornadoAirborne, "ComboTornadoKick must achieve real aerial vertical lift.");
                Assert.IsTrue(sawTornadoLand, "ComboTornadoKick must complete its grounded heroic landing phase.");
                Assert.IsTrue(finished, "Full 3-hit LMB combo must complete cleanly.");
                Assert.AreEqual(3, impactCount, "All 3 combo hits must fire OnAttackImpact exactly once each.");
                Assert.IsFalse(state.Attacking);
                Assert.IsFalse(state.Airborne);

                // Solid-body Squash & Stretch bounds verification for all 3 combo hits (and 1.00 supporting leg + idle recovery)
                CharacterAttackController.SegmentedSquashStretch lowPeak = CharacterAttackController.EvaluateComboKickSegmentedSquashStretch(16f / 57f, 16f / 57f, false);
                CharacterAttackController.SegmentedSquashStretch highPeak = CharacterAttackController.EvaluateComboKickSegmentedSquashStretch(16f / 56f, 16f / 56f, true);
                CharacterAttackController.SegmentedSquashStretch lowRec = CharacterAttackController.EvaluateComboKickSegmentedSquashStretch(0.85f, 16f / 57f, false);
                CharacterAttackController.SegmentedSquashStretch torPeak = CharacterAttackController.EvaluateComboTornadoSegmentedSquashStretch(29f / 81f);
                CharacterAttackController.SegmentedSquashStretch torLand = CharacterAttackController.EvaluateComboTornadoSegmentedSquashStretch(54f / 81f);
                Assert.Greater(lowPeak.RightLegSy, 1.07f);
                Assert.LessOrEqual(lowPeak.RightLegSy, 1.13f);
                Assert.AreEqual(1.0f, lowPeak.PelvisSy, 1e-4f, "Grounded kick must never scale pelvis off supporting foot.");
                Assert.AreEqual(1.0f, lowPeak.LeftLegSy, 1e-4f, "Grounded LowKick must never scale planted Left supporting leg.");
                Assert.Greater(highPeak.RightLegSy, 1.09f);
                Assert.LessOrEqual(highPeak.RightLegSy, 1.13f);
                Assert.AreEqual(1.0f, highPeak.PelvisSy, 1e-4f, "Grounded 360-spin HighKick must never scale pelvis off supporting foot.");
                Assert.AreEqual(1.0f, highPeak.LeftLegSy, 1e-4f, "Grounded 360-spin HighKick must never scale planted Left supporting leg.");
                Assert.AreEqual(1.0f, lowRec.RightLegSy, 1e-4f, "Idle recovery tail must keep solid 1.00 proportions.");
                Assert.Greater(torPeak.RightLegSy, 1.09f);
                Assert.LessOrEqual(torPeak.RightLegSy, 1.13f);
                Assert.AreEqual(1.0f, torLand.PelvisSy, 1e-4f, "Grounded 3-point tripod landing must preserve exact 1.00 pelvis scale.");
                Assert.AreEqual(1.0f, torLand.RightLegSy, 1e-4f, "Grounded 3-point tripod landing must preserve exact 1.00 RightLeg scale.");
                Assert.AreEqual(1.0f, torLand.LeftLegSy, 1e-4f, "Grounded 3-point tripod landing must preserve exact 1.00 LeftLeg scale.");
                Assert.AreEqual(1.0f, torLand.ArmsSy, 1e-4f, "Grounded 3-point tripod landing must preserve exact 1.00 Arms scale for floor fingertip contact.");
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(lowClip);
                Object.DestroyImmediate(highClip);
                Object.DestroyImmediate(torClip);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void KickCombo_StopsOrLateChains_PlaysIdleRecoveryWhenStoppedAndChainsWithoutDelay()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip lowClip = new() { name = "Niko_LowKick_RecTest" };
            lowClip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 0.9500f, 0f));
            AnimationClip highClip = new() { name = "Niko_HighKick_RecTest" };
            highClip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 0.9333f, 0f));
            AnimationClip torClip = new() { name = "Niko_ComboTornadoKick_RecTest" };
            torClip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 1.3500f, 0f));

            lib.lowKick = new GroundKickClipData
            {
                clip = lowClip,
                contactTime = 16f / 60f,
                chainTime = 32f / 60f,
                contactLocalOffset = new Vector3(-0.09f, 0.75f, 1.10f),
                root = new[] { Vector2.zero, new Vector2(0.43f, -0.14f) },
            };
            lib.highKick = new GroundKickClipData
            {
                clip = highClip,
                contactTime = 16f / 60f,
                chainTime = 36f / 60f,
                contactLocalOffset = new Vector3(-0.16f, 1.72f, 1.01f),
                root = new[] { Vector2.zero, new Vector2(0.24f, 0.02f) },
            };
            lib.comboTornadoKick = torClip;
            lib.comboTornadoKickLastFrame = 81;
            lib.comboTornadoKickTakeoffFrame = 18;
            lib.comboTornadoKickContactFrame = 29;
            lib.comboTornadoKickLandFrame = 47;
            lib.comboTornadoKickRoot = new[] { Vector2.zero, new Vector2(1.49f, 0f) };

            GameObject rootGo = new("NikoComboRecTestRoot");
            try
            {
                CharacterLocomotionState state = new();
                CharacterStrideClock clock = new(null, state, lib);
                CharacterAttackController attack = new(state, cfg, lib, null, clock);
                const float dt = 1f / 60f;

                bool StepOne() => attack.StepAirborne(
                    null, rootGo.transform, null, null, dt, Vector3.zero,
                    (Vector3 _, out float fy) => { fy = 0f; return true; },
                    delta => { rootGo.transform.position += delta; return CollisionFlags.Below; },
                    y => { Vector3 p = rootGo.transform.position; p.y = y; rootGo.transform.position = p; },
                    out _);

                // Outcome A: Single LMB click -> plays LowKick + full idle recovery (to ~0.950s) without chaining into HighKick
                Assert.IsTrue(attack.RequestKickCombo(null, rootGo.transform, Vector3.forward));
                int lowSteps = 0;
                while (StepOne() && lowSteps < 120)
                {
                    Assert.AreEqual(CharacterClipId.LowKick, state.AttackClip, "Single click must stay in LowKick through its idle recovery.");
                    lowSteps++;
                }
                Assert.Greater(lowSteps, 52, "Single LowKick must play its dedicated idle recovery tail to completion.");
                Assert.IsFalse(state.Attacking);

                // Outcome B: 2 LMB clicks -> skips LowKick idle recovery at chainTime (~0.533s), plays HighKick + full idle recovery
                Assert.IsTrue(attack.RequestKickCombo(null, rootGo.transform, Vector3.forward));
                Assert.IsTrue(attack.RequestKickCombo(null, rootGo.transform, Vector3.forward));
                int stepsBeforeHigh = 0;
                int highSteps = 0;
                bool enteredHigh = false;
                for (int i = 0; i < 140; i++)
                {
                    bool active = StepOne();
                    if (!enteredHigh && state.AttackClip == CharacterClipId.HighKick)
                    {
                        enteredHigh = true;
                        stepsBeforeHigh = i;
                    }
                    else if (enteredHigh && active)
                    {
                        Assert.AreEqual(CharacterClipId.HighKick, state.AttackClip, "2-hit combo must play HighKick idle recovery without Tornado.");
                        highSteps++;
                    }
                    if (!active) break;
                }
                Assert.IsTrue(enteredHigh);
                Assert.Less(stepsBeforeHigh, 40, "Continuing to HighKick must transition at chainTime instead of playing LowKick idle recovery.");
                Assert.Greater(highSteps, 48, "Stopping after HighKick must play its dedicated idle recovery to completion.");
                Assert.IsFalse(state.Attacking);

                // Outcome C: Late click deep in idle settle restarts fresh LowKick immediately without waiting
                Assert.IsTrue(attack.RequestKickCombo(null, rootGo.transform, Vector3.forward));
                for (int i = 0; i < 50; i++) StepOne();
                Assert.IsTrue(state.Attacking && state.AttackTimer > lib.lowKick.chainTime + 0.22f);
                Assert.IsTrue(attack.RequestKickCombo(null, rootGo.transform, Vector3.right), "Click deep in idle settle must restart Hit 1 immediately.");
                Assert.AreEqual(CharacterClipId.LowKick, state.AttackClip);
                Assert.AreEqual(0f, state.AttackTimer, 1e-4f);
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(lowClip);
                Object.DestroyImmediate(highClip);
                Object.DestroyImmediate(torClip);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void LockOnMovement_UsesDistinctTargetedSpeedsAndNeverEvolvesSprint()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            try
            {
                // 1. Targeted lock-on speeds must be distinct from free-roam jog/run/evolved speeds
                float lockJogFwd = cfg.ComputeLockOnTargetSpeed(1f, isSprint: false);
                float lockJogSide = cfg.ComputeLockOnTargetSpeed(0f, isSprint: false);
                float lockJogBack = cfg.ComputeLockOnTargetSpeed(-1f, isSprint: false);
                float lockRunFwd = cfg.ComputeLockOnTargetSpeed(1f, isSprint: true);
                float lockRunSide = cfg.ComputeLockOnTargetSpeed(0f, isSprint: true);
                float lockRunBack = cfg.ComputeLockOnTargetSpeed(-1f, isSprint: true);

                Assert.Less(lockJogFwd, cfg.jogSpeed, "Lock-on jog should be distinct from (more controlled than) free-roam jog.");
                Assert.Less(lockRunFwd, cfg.runSpeed, "Lock-on run must be distinct from free-roam run.");
                Assert.Less(lockRunFwd, cfg.sprintSpeed, "Lock-on run must stay well below free-roam evolved sprint.");
                Assert.Greater(lockRunFwd, lockJogFwd, "Shift in lock-on mode must still accelerate from Lock-Jog to Lock-Run.");
                Assert.Greater(lockJogFwd, lockJogSide, "Forward lock-on movement should be slightly faster than lateral strafe.");
                Assert.Greater(lockJogSide, lockJogBack, "Lateral strafe should be slightly faster than backpedaling.");
                Assert.Greater(lockRunFwd, lockRunSide);
                Assert.Greater(lockRunSide, lockRunBack);

                // 2. Verify jump landing while locked on NEVER restores Evolved Sprint
                CharacterLocomotionState state = new()
                {
                    LockTargetActive = true,
                    ShiftHeld = true,
                    Jumping = true,
                    JumpVariant = JumpVariant.Run,
                    JumpFromGait = 2,
                    JumpEntrySpeed = cfg.sprintSpeed,
                    SpeedMeter = cfg.sprintSpeed,
                    GaitEvolved = true,
                    GaitLevel = 2f,
                    GaitTier = LocomotionGaitTier.Sprint,
                    RunEvolveT = cfg.sprintEvolveTime,
                };
                CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
                GameObject rootGo = new("LockOnTestRoot");
                try
                {
                    PoseInertiaBridge inertia = new();
                    CharacterStrideClock clock = new(inertia, state, lib);
                    MoveDirectionClassifier dir = new(state, cfg, inertia);
                    MoveStopController stop = new(state, cfg, lib, inertia, clock);
                    MoveTurn180Controller turn = new(state, cfg, lib, inertia, clock, dir);
                    MoveLandingController land = new(state, cfg, lib, inertia, clock);
                    MoveJumpController jump = new(state, cfg, lib, inertia, clock, stop, turn, land);

                    jump.FinishLanding(null, rootGo.transform, Vector3.forward, chaining: false, hasLockTarget: true);
                    Assert.IsFalse(state.GaitEvolved, "Landing while locked on must never enter Evolved Sprint.");
                    Assert.AreEqual(0f, state.RunEvolveT, 1e-5f, "Lock-on landing must zero RunEvolveT.");
                    Assert.LessOrEqual(state.SpeedMeter, cfg.lockRunSpeed + 1e-4f, "Lock-on landing speed must cap at lockRunSpeed.");
                    Assert.AreNotEqual(LocomotionGaitTier.Sprint, state.GaitTier, "Lock-on landing must not enter Sprint gait tier.");

                    // 3. Verify arc directional input & arc steering are completely disabled in lock-on mode even at lockRunSpeed
                    state.LockTargetActive = true;
                    state.SpeedMeter = cfg.lockRunSpeed;
                    state.WasMoving = true;
                    state.MoveDir = Vector3.left;
                    dir.SyncTravel(Vector3.left);
                    Assert.IsFalse(dir.IsArcTurnEligible(), "Arc turns must never be eligible while locked onto a target.");
                    DirectionEvalResult stepW = dir.Evaluate(Vector3.forward, 0.05f);
                    Assert.AreNotEqual(MoveDirectionKind.Arc, stepW.Kind, "Lock-on directional input must not classify as Arc.");
                    Assert.IsFalse(stepW.ArcActive, "Lock-on directional input must never activate ArcSteering.");
                    Assert.IsFalse(state.ArcSteering);
                    dir.StepSteering(Vector3.right, 0.016f, recentMoveGap: false, stepW, currentFaceYawRad: 0f);
                    Assert.AreEqual(0f, state.PathOmega, 1e-5f, "Lock-on steering must not accumulate arc PathOmega.");
                    Assert.Greater(Vector3.Dot(state.MoveDir, Vector3.right), 0.999f, "Lock-on steering must track input direction directly.");
                }
                finally
                {
                    Object.DestroyImmediate(rootGo);
                    Object.DestroyImmediate(lib);
                }
            }
            finally
            {
                Object.DestroyImmediate(cfg);
            }
        }

        private sealed class FakeDodgeThreat : IDodgeableThreat
        {
            public bool WindowOpen;
            public int AttackId = 1;
            public bool PreferMirror;
            public int LastDodgedAttackId;
            public Vector3? ThreatWorldPosOverride;

            public bool TryQueryPerfectDodgeWindow(Vector3 playerPos, float maxThreatRange, out DodgeThreatInfo threat)
            {
                if (!WindowOpen)
                {
                    threat = default;
                    return false;
                }

                threat = new DodgeThreatInfo
                {
                    AttackId = AttackId,
                    ThreatWorldPos = ThreatWorldPosOverride ?? (playerPos + Vector3.forward * 1.2f),
                    PreferMirrorDodge = PreferMirror,
                    WindowProgress01 = 0.5f,
                };
                return true;
            }

            public void NotifyAttackDodged(int attackId)
            {
                LastDodgedAttackId = attackId;
                WindowOpen = false;
            }
        }

        [Test]
        public void NeutralPerfectDodge_IncludesDodgeSkidFwdExclusively_NeverTriggersOnDirectionalOrArmed()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip duckClip = new() { name = "Niko_DodgeDuck" };
            AnimationClip duckMirrorClip = new() { name = "Niko_DodgeDuckMirror" };
            AnimationClip duckAltClip = new() { name = "Niko_DodgeDuckAlt" };
            AnimationClip duckAltMirrorClip = new() { name = "Niko_DodgeDuckAltMirror" };
            AnimationClip skidFwdClip = new() { name = "Niko_DodgeSkidFwd" };
            AnimationClip skidFwdMirrorClip = new() { name = "Niko_DodgeSkidFwdMirror" };
            AnimationClip limboClip = new() { name = "Niko_DodgeLimbo" };
            AnimationClip skidClip = new() { name = "Niko_DodgeSkid" };
            AnimationClip skidMirrorClip = new() { name = "Niko_DodgeSkidMirror" };
            AnimationClip skidAltClip = new() { name = "Niko_DodgeSkidAlt" };
            AnimationClip skidBackDiagClip = new() { name = "Niko_DodgeSkidBackDiag" };
            AnimationClip rollClip = new() { name = "Niko_Roll" };
            GameObject rootGo = new("NeutralSkidFwdExclusiveRoot");
            try
            {
                AnimationCurve c130 = AnimationCurve.Linear(0f, 0.5f, 1.3000f, 0.5f);
                duckClip.SetCurve("Hips", typeof(Transform), "localPosition.y", c130);
                duckMirrorClip.SetCurve("Hips", typeof(Transform), "localPosition.y", c130);
                duckAltClip.SetCurve("Hips", typeof(Transform), "localPosition.y", c130);
                duckAltMirrorClip.SetCurve("Hips", typeof(Transform), "localPosition.y", c130);
                skidFwdClip.SetCurve("Hips", typeof(Transform), "localPosition.y", c130);
                skidFwdMirrorClip.SetCurve("Hips", typeof(Transform), "localPosition.y", c130);
                limboClip.SetCurve("Hips", typeof(Transform), "localPosition.y", c130);
                skidClip.SetCurve("Hips", typeof(Transform), "localPosition.y", c130);
                skidMirrorClip.SetCurve("Hips", typeof(Transform), "localPosition.y", c130);
                skidAltClip.SetCurve("Hips", typeof(Transform), "localPosition.y", c130);
                skidBackDiagClip.SetCurve("Hips", typeof(Transform), "localPosition.y", c130);
                rollClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.4f, 1.1667f, 0.4f));

                lib.dodgeDuck = duckClip;
                lib.dodgeDuckMirror = duckMirrorClip;
                lib.dodgeDuckLastFrame = 78;
                lib.dodgeDuckCancelFrame = 10;
                lib.dodgeDuckRoot = new[] { Vector2.zero, new Vector2(0.03f, -0.04f), Vector2.zero };

                lib.dodgeDuckAlt = duckAltClip;
                lib.dodgeDuckAltMirror = duckAltMirrorClip;
                lib.dodgeDuckAltLastFrame = 78;
                lib.dodgeDuckAltCancelFrame = 10;
                lib.dodgeDuckAltRoot = new[] { Vector2.zero, new Vector2(-0.01f, -0.01f), Vector2.zero };

                lib.dodgeSkidFwd = skidFwdClip;
                lib.dodgeSkidFwdMirror = skidFwdMirrorClip;
                lib.dodgeSkidFwdLastFrame = 78;
                lib.dodgeSkidFwdCancelFrame = 10;
                lib.dodgeSkidFwdRoot = new[] { Vector2.zero, new Vector2(-0.045f, 0.002f), Vector2.zero };

                lib.dodgeLimbo = limboClip;
                lib.dodgeSkid = skidClip;
                lib.dodgeSkidMirror = skidMirrorClip;
                lib.dodgeSkidRoot = new[] { Vector2.zero, new Vector2(1.18f, 0f) };
                lib.dodgeSkidAlt = skidAltClip;
                lib.dodgeSkidAltRoot = new[] { Vector2.zero, new Vector2(1.18f, 0f) };
                lib.dodgeSkidBackDiag = skidBackDiagClip;
                lib.dodgeSkidBackDiagRoot = new[] { Vector2.zero, new Vector2(1.18f, 0f) };
                lib.roll = rollClip;

                CharacterLocomotionState state = new() { LockTargetActive = true };
                PoseInertiaBridge inertia = new();
                CharacterStrideClock clock = new(inertia, state, lib);
                MoveDirectionClassifier dir = new(state, cfg, inertia);
                MoveStopController stop = new(state, cfg, lib, inertia, clock);
                MoveTurn180Controller turn = new(state, cfg, lib, inertia, clock, dir);
                MoveLandingController land = new(state, cfg, lib, inertia, clock);
                MoveDodgeController dodge = new(state, cfg, lib, inertia, stop, turn, land, clock);

                FakeDodgeThreat threat = new() { WindowOpen = true, AttackId = 1, PreferMirror = false };
                Vector3 bossFocus = new(0f, 1.65f, 4.0f);
                int nextId = 500;

                // 1. Directional WASD inputs (all 8 directions, both first activation & in Dodge Drive) must NEVER trigger DodgeSkidFwd!
                Vector3[] allDirs =
                {
                    Vector3.forward,
                    new Vector3(-1f, 0f, 1f).normalized,
                    new Vector3(1f, 0f, 1f).normalized,
                    Vector3.left,
                    Vector3.right,
                    Vector3.back,
                    new Vector3(-1f, 0f, -1f).normalized,
                    new Vector3(1f, 0f, -1f).normalized,
                };
                for (int pass = 0; pass < 2; pass++)
                {
                    foreach (Vector3 inputDir in allDirs)
                    {
                        dodge.Cancel();
                        if (pass == 0) state.PerfectDodgeFollowUpT = 0f;
                        else state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);

                        threat.WindowOpen = true;
                        threat.AttackId = nextId++;
                        Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, inputDir, hasLockTarget: true, threat, null, null));
                        Assert.AreEqual(DodgeMode.PerfectSkid, state.DodgeMode);
                        Assert.AreNotEqual(DodgeMode.PerfectSkidFwd, state.DodgeMode);
                        CharacterClipId cid = dodge.ActiveClipId();
                        Assert.AreNotEqual(CharacterClipId.DodgeSkidFwd, cid, $"Directional input {inputDir} must never play DodgeSkidFwd.");
                        Assert.AreNotEqual(CharacterClipId.DodgeSkidFwdMirror, cid, $"Directional input {inputDir} must never play DodgeSkidFwdMirror.");
                    }
                }

                // 2. Neutral (zero-WASD) Perfect Dodge randomly selects across {PerfectDuck, PerfectDuckAlt, PerfectSkidFwd}
                //    with non-repeating Hit 1 -> Hit 2 style alternation, and NEVER picks PerfectLimbo!
                Assert.IsTrue(MoveDodgeController.IsDirectionlessPerfectDodge(DodgeMode.PerfectSkidFwd));
                bool sawDuck = false, sawDuckAlt = false, sawSkidFwd = false;
                for (int trial = 0; trial < 45; trial++)
                {
                    dodge.Cancel();
                    threat.WindowOpen = true;
                    threat.AttackId = nextId++;
                    threat.PreferMirror = false;
                    Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.zero, hasLockTarget: true, threat, null, null));
                    DodgeMode hit1 = state.DodgeMode;
                    Assert.AreNotEqual(DodgeMode.PerfectLimbo, hit1, "Neutral Perfect Dodge must never pick PerfectLimbo.");
                    Assert.IsTrue(MoveDodgeController.IsDirectionlessPerfectDodge(hit1));
                    if (hit1 == DodgeMode.PerfectDuck) sawDuck = true;
                    else if (hit1 == DodgeMode.PerfectDuckAlt) sawDuckAlt = true;
                    else if (hit1 == DodgeMode.PerfectSkidFwd)
                    {
                        sawSkidFwd = true;
                        Assert.AreEqual(CharacterClipId.DodgeSkidFwd, dodge.ActiveClipId());
                    }

                    // Step past cancel window (f10 @ 60fps = 0.167s) and verify neutral slip stays tight in-place
                    Vector3 slip = Vector3.zero;
                    for (int f = 0; f < 12; f++)
                    {
                        slip += dodge.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, out _);
                    }
                    Assert.Less(slip.magnitude, 0.35f, "Neutral Perfect Dodge must stay tightly in-place (zero 2.55m forward skid).");

                    // Chain Hit 2 -> must never repeat Hit 1's style back-to-back!
                    threat.WindowOpen = true;
                    threat.AttackId = nextId++;
                    threat.PreferMirror = true;
                    Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.zero, hasLockTarget: true, threat, null, null));
                    Assert.AreNotEqual(hit1, state.DodgeMode, "Chained neutral Perfect Dodge must alternate styles without repeating.");
                    Assert.AreNotEqual(DodgeMode.PerfectLimbo, state.DodgeMode);
                    if (state.DodgeMode == DodgeMode.PerfectSkidFwd)
                    {
                        sawSkidFwd = true;
                        Assert.AreEqual(CharacterClipId.DodgeSkidFwdMirror, dodge.ActiveClipId());
                    }
                }
                Assert.IsTrue(sawDuck, "Neutral Perfect Dodge pool must include PerfectDuck.");
                Assert.IsTrue(sawDuckAlt, "Neutral Perfect Dodge pool must include PerfectDuckAlt.");
                Assert.IsTrue(sawSkidFwd, "Neutral Perfect Dodge pool must include exclusive DodgeSkidFwd.");

                // 3. Verify PerfectSkidFwd (isolated) supports late-WASD transition into directional DodgeRoll!
                lib.dodgeDuck = null;
                lib.dodgeDuckAlt = null;
                dodge.Cancel();
                threat.WindowOpen = true;
                threat.AttackId = nextId++;
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.zero, hasLockTarget: false, threat, null, null));
                Assert.AreEqual(DodgeMode.PerfectSkidFwd, state.DodgeMode);
                Assert.AreEqual(CharacterClipId.DodgeSkidFwd, dodge.ActiveClipId());
                for (int f = 0; f < 10; f++) dodge.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, out _);
                dodge.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.left, out bool stillAfterLateWasd);
                Assert.IsTrue(stillAfterLateWasd);
                Assert.AreEqual(DodgeMode.DodgeRoll, state.DodgeMode, "Late WASD during neutral PerfectSkidFwd must transition into DodgeRoll.");
                Assert.IsTrue(dodge.IsRollFromPerfectDodge);

                // 4. Armed stance (!canPerfectDodge) cleanly excludes neutral Perfect Dodge including DodgeSkidFwd!
                dodge.Cancel();
                state.ActiveCapabilities = CombatStanceCapabilities.CreateArmedDefault();
                threat.WindowOpen = true;
                threat.AttackId = nextId++;
                Assert.IsFalse(dodge.Request(null, rootGo.transform, bossFocus, Vector3.zero, hasLockTarget: true, threat, null, null),
                    "Armed stance while locked-on (without block) must exclude neutral Perfect Dodge (including DodgeSkidFwd).");
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.zero, hasLockTarget: false, threat, null, null));
                Assert.AreEqual(DodgeMode.DodgeRoll, state.DodgeMode, "Armed stance unlocked neutral dodge must fall back to ordinary DodgeRoll.");
                Assert.IsFalse(state.IsPerfectDodging);
                Assert.AreNotEqual(CharacterClipId.DodgeSkidFwd, dodge.ActiveClipId());
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(duckClip);
                Object.DestroyImmediate(duckMirrorClip);
                Object.DestroyImmediate(duckAltClip);
                Object.DestroyImmediate(duckAltMirrorClip);
                Object.DestroyImmediate(skidFwdClip);
                Object.DestroyImmediate(skidFwdMirrorClip);
                Object.DestroyImmediate(limboClip);
                Object.DestroyImmediate(skidClip);
                Object.DestroyImmediate(skidMirrorClip);
                Object.DestroyImmediate(skidAltClip);
                Object.DestroyImmediate(skidBackDiagClip);
                Object.DestroyImmediate(rollClip);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void LockOnPerfectDodge_TriggersOnlyDuringIncomingSwingWindowAndChainsMirroredHit2()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip duckClip = new() { name = "Niko_DodgeDuck" };
            AnimationClip duckMirrorClip = new() { name = "Niko_DodgeDuckMirror" };
            AnimationClip duckAltClip = new() { name = "Niko_DodgeDuckAlt" };
            AnimationClip duckAltMirrorClip = new() { name = "Niko_DodgeDuckAltMirror" };
            AnimationClip limboClip = new() { name = "Niko_DodgeLimbo" };
            AnimationClip limboMirrorClip = new() { name = "Niko_DodgeLimboMirror" };
            GameObject rootGo = new("DodgeTestRoot");
            try
            {
                duckClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.6833f, 0.5f));
                duckMirrorClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.6833f, 0.5f));
                duckAltClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.6833f, 0.5f));
                duckAltMirrorClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.6833f, 0.5f));
                limboClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.6833f, 0.5f));
                limboMirrorClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.6833f, 0.5f));
                lib.dodgeDuck = duckClip;
                lib.dodgeDuckMirror = duckMirrorClip;
                lib.dodgeDuckRoot = new[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(0.062f, -0.225f),
                    new Vector2(0.075f, -0.260f),
                };
                lib.dodgeDuckAlt = duckAltClip;
                lib.dodgeDuckAltMirror = duckAltMirrorClip;
                lib.dodgeDuckAltRoot = new[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(0.055f, -0.215f),
                    new Vector2(0.068f, -0.250f),
                };
                // Keep dodgeLimbo assigned on the library to prove neutral Perfect Dodge NEVER picks PerfectLimbo!
                lib.dodgeLimbo = limboClip;
                lib.dodgeLimboMirror = limboMirrorClip;
                lib.dodgeLimboRoot = new[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(-0.185f, -0.085f),
                    new Vector2(-0.145f, -0.095f),
                };

                CharacterLocomotionState state = new() { LockTargetActive = true };
                PoseInertiaBridge inertia = new();
                CharacterStrideClock clock = new(inertia, state, lib);
                MoveDirectionClassifier dir = new(state, cfg, inertia);
                MoveStopController stop = new(state, cfg, lib, inertia, clock);
                MoveTurn180Controller turn = new(state, cfg, lib, inertia, clock, dir);
                MoveLandingController land = new(state, cfg, lib, inertia, clock);
                MoveDodgeController dodge = new(state, cfg, lib, inertia, stop, turn, land);

                FakeDodgeThreat threat = new() { WindowOpen = false, AttackId = 1, PreferMirror = false };
                Vector3 bossFocus = new(0f, 1.65f, 3.0f);

                // 1. Free-roam neutral dodge without incoming threat stays rejected; with incoming threat allows Perfect Dodge without lock-on!
                threat.WindowOpen = false;
                Assert.IsFalse(dodge.Request(null, rootGo.transform, bossFocus, Vector3.zero, hasLockTarget: false, threat, null, null));
                Assert.IsFalse(state.Dodging);

                threat.WindowOpen = true;
                threat.AttackId = 99;
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.zero, hasLockTarget: false, threat, null, null),
                    "Free-roam incoming threat must allow immediate Perfect Dodge without requiring target lock-on.");
                Assert.IsTrue(state.Dodging);
                Assert.IsTrue(state.DodgeInvulnerable);
                Assert.AreNotEqual(DodgeMode.PerfectLimbo, state.DodgeMode, "Neutral Perfect Dodge must never pick PerfectLimbo.");
                Assert.IsFalse(state.DodgeUseLimbo);
                Assert.AreEqual(99, threat.LastDodgedAttackId);
                dodge.Cancel();

                // 2. Rejected in lock-on when enemy is NOT swinging
                threat.WindowOpen = false;
                Assert.IsFalse(dodge.Request(null, rootGo.transform, bossFocus, Vector3.zero, hasLockTarget: true, threat, null, null));
                Assert.IsFalse(state.Dodging);

                // 3. Triggers Hit 1 dodge (strictly PerfectDuck or PerfectDuckAlt, non-mirrored Left slip — never PerfectLimbo!)
                threat.WindowOpen = true;
                threat.AttackId = 1;
                threat.PreferMirror = false;
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.zero, hasLockTarget: true, threat, null, null));
                Assert.IsTrue(state.Dodging);
                Assert.IsFalse(state.DodgeMirror);
                Assert.IsTrue(state.DodgeInvulnerable);
                Assert.AreEqual(1, threat.LastDodgedAttackId, "Boss swing must be notified as cleanly dodged.");
                DodgeMode hit1Mode = state.DodgeMode;
                Assert.IsTrue(hit1Mode == DodgeMode.PerfectDuck || hit1Mode == DodgeMode.PerfectDuckAlt,
                    $"Neutral Perfect Dodge must pick strictly PerfectDuck or PerfectDuckAlt, got {hit1Mode}.");
                Assert.IsFalse(state.DodgeUseLimbo);
                Assert.AreEqual(hit1Mode == DodgeMode.PerfectDuckAlt ? CharacterClipId.DodgeDuckAlt : CharacterClipId.DodgeDuck, dodge.ActiveClipId());

                // Step past dodgeCancelNorm (~0.45s) and verify lateral left slip occurred
                Vector3 totalDelta = Vector3.zero;
                for (int i = 0; i < 28; i++)
                {
                    totalDelta += dodge.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, out _);
                }
                Assert.Less(totalDelta.x, -0.10f, "Non-mirrored dodge should slip laterally to Niko's Left (-X).");

                // 4. Hit 2 incoming swing opens -> immediate mirrored chain dodge alternating strictly between PerfectDuck <-> PerfectDuckAlt!
                threat.WindowOpen = true;
                threat.AttackId = 2;
                threat.PreferMirror = true;
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.zero, hasLockTarget: true, threat, null, null));
                Assert.IsTrue(state.Dodging);
                Assert.IsTrue(state.DodgeMirror);
                Assert.AreNotEqual(hit1Mode, state.DodgeMode, "Chained Hit 2 dodge should alternate between PerfectDuck and PerfectDuckAlt.");
                Assert.IsTrue(state.DodgeMode == DodgeMode.PerfectDuck || state.DodgeMode == DodgeMode.PerfectDuckAlt,
                    $"Chained neutral Perfect Dodge must stay within PerfectDuck/PerfectDuckAlt, got {state.DodgeMode}.");
                Assert.IsFalse(state.DodgeUseLimbo);
                Assert.AreEqual(2, threat.LastDodgedAttackId);
                Assert.AreEqual(state.DodgeMode == DodgeMode.PerfectDuckAlt ? CharacterClipId.DodgeDuckAltMirror : CharacterClipId.DodgeDuckMirror, dodge.ActiveClipId());

                // Run to completion and verify clean exit
                Vector3 mirrorDelta = Vector3.zero;
                bool stillDodging = true;
                for (int i = 0; i < 60 && stillDodging; i++)
                {
                    mirrorDelta += dodge.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, out stillDodging);
                }
                Assert.IsFalse(stillDodging);
                Assert.IsFalse(state.Dodging);
                Assert.IsFalse(state.DodgeInvulnerable);
                Assert.Greater(mirrorDelta.x, 0.10f, "Mirrored dodge should slip laterally to Niko's Right (+X).");
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(duckClip);
                Object.DestroyImmediate(duckMirrorClip);
                Object.DestroyImmediate(duckAltClip);
                Object.DestroyImmediate(duckAltMirrorClip);
                Object.DestroyImmediate(limboClip);
                Object.DestroyImmediate(limboMirrorClip);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void LockOnDefensiveF_TriggersBlockOnNeutralAndDefaultStepOnDirectionalOutsideSwing()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip duckClip = new() { name = "Niko_DodgeDuck" };
            AnimationClip blockClip = new() { name = "Niko_BlockCenter" };
            AnimationClip rollClip = new() { name = "Niko_Roll" };
            AnimationClip corkClip = new() { name = "Niko_DodgeStepFwdDiag" };
            AnimationClip corkMirrorClip = new() { name = "Niko_DodgeStepFwdDiagMirror" };
            GameObject rootGo = new("DefensiveFTestRoot");
            try
            {
                duckClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.6833f, 0.5f));
                blockClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.5833f, 0.5f));
                rollClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.1667f, 0.5f));
                corkClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.6500f, 0.5f));
                corkMirrorClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.6500f, 0.5f));

                lib.dodgeDuck = duckClip;
                lib.dodgeDuckRoot = new[] { Vector2.zero, new Vector2(0.06f, -0.24f) };
                lib.blockCenter = blockClip;
                lib.blockCenterRoot = new[] { Vector2.zero, new Vector2(-0.045f, 0f), new Vector2(-0.0315f, 0f) };
                lib.roll = rollClip;
                lib.dodgeStepFwdDiag = corkClip;
                lib.dodgeStepFwdDiagMirror = corkMirrorClip;
                lib.dodgeStepFwdDiagLastFrame = 39;
                lib.dodgeStepFwdDiagCancelFrame = 20;
                lib.dodgeStepFwdDiagRoot = new[] { Vector2.zero, new Vector2(1.18f, 0f) };

                CharacterLocomotionState state = new() { LockTargetActive = true, LockTargetPos = new Vector3(0f, 1.65f, 3.5f) };
                PoseInertiaBridge inertia = new();
                CharacterStrideClock clock = new(inertia, state, lib);
                MoveDirectionClassifier dir = new(state, cfg, inertia);
                MoveStopController stop = new(state, cfg, lib, inertia, clock);
                MoveTurn180Controller turn = new(state, cfg, lib, inertia, clock, dir);
                MoveLandingController land = new(state, cfg, lib, inertia, clock);
                MoveDodgeController dodge = new(state, cfg, lib, inertia, stop, turn, land);

                FakeDodgeThreat threat = new() { WindowOpen = false, AttackId = 1 };
                Vector3 bossFocus = new(0f, 1.65f, 3.5f);

                // 1. Neutral F outside swing window -> Standard Center Block
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.zero, hasLockTarget: true, threat, null, null));
                Assert.IsTrue(state.Dodging);
                Assert.AreEqual(DodgeMode.CenterBlock, state.DodgeMode);
                Assert.AreEqual(CharacterClipId.BlockCenter, dodge.ActiveClipId());
                Assert.IsTrue(state.Blocking, "Center Block must activate active guard state.");
                Assert.IsFalse(state.IsPerfectDodging);
                Assert.IsFalse(state.DodgeInvulnerable, "Standard Center Block must guard rather than grant full perfect-dodge whiff i-frames.");

                bool stillActive = true;
                for (int i = 0; i < 60 && stillActive; i++)
                {
                    dodge.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, out stillActive);
                }
                Assert.IsFalse(stillActive);
                Assert.IsFalse(state.Blocking);

                // 2. Directional inputs outside swing window (without Dodge Drive) -> Combat Roll (CharacterClipId.Roll), replacing backstep entirely!
                Vector3[] dirCases =
                {
                    Vector3.back,
                    Vector3.forward,
                    Vector3.left,
                    Vector3.right,
                    new Vector3(1f, 0f, -1f).normalized,
                };
                foreach (Vector3 dirInput in dirCases)
                {
                    dodge.Cancel();
                    Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, dirInput, hasLockTarget: true, threat, null, null));
                    Assert.AreEqual(DodgeMode.DodgeRoll, state.DodgeMode,
                        $"Directional dodge ({dirInput}) outside threat without Dodge Drive must perform DodgeRoll (never backstep).");
                    Assert.AreEqual(CharacterClipId.Roll, dodge.ActiveClipId());
                    Assert.Greater(Vector3.Dot(state.DodgeStepDir, dirInput.normalized), 0.99f);
                    Assert.IsFalse(state.IsPerfectDodging, "Default outside-threat DodgeRoll must NOT count as a Perfect Dodge.");
                    Assert.IsFalse(state.DodgeInvulnerable, "Default outside-threat DodgeRoll must NOT grant Perfect Dodge i-frames.");
                    Assert.IsFalse(state.HasPerfectDodgeFollowUp, "Default outside-threat DodgeRoll must NOT open Dodge Drive.");
                }
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(duckClip);
                Object.DestroyImmediate(blockClip);
                Object.DestroyImmediate(rollClip);
                Object.DestroyImmediate(corkClip);
                Object.DestroyImmediate(corkMirrorClip);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void DodgeLeanBack_LocksDuringDodgeFrames0To5ThenAllowsRecoveryOverwriteByAnyAction()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip duckClip = new() { name = "Niko_DodgeDuck" };
            AnimationClip duckMirrorClip = new() { name = "Niko_DodgeDuckMirror" };
            AnimationClip limboClip = new() { name = "Niko_DodgeLimbo" };
            AnimationClip limboMirrorClip = new() { name = "Niko_DodgeLimboMirror" };
            AnimationClip stepBackClip = new() { name = "Niko_DodgeStepBack" };
            GameObject rootGo = new("LeanBackCancelTestRoot");
            try
            {
                duckClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.3000f, 0.5f));
                duckMirrorClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.3000f, 0.5f));
                limboClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.3000f, 0.5f));
                limboMirrorClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.3000f, 0.5f));
                stepBackClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.6333f, 0.5f));

                // First verify neutral Perfect Dodge rejects when ONLY dodgeLimbo is present (removed from neutral pool)
                lib.dodgeLimbo = limboClip;
                lib.dodgeLimboMirror = limboMirrorClip;
                lib.dodgeLimboLastFrame = 78;
                lib.dodgeLimboCancelFrame = 10;
                lib.dodgeLimboRoot = new[] { Vector2.zero, new Vector2(-0.10f, 0.0f), Vector2.zero };

                CharacterLocomotionState state = new() { LockTargetActive = true, LockTargetPos = new Vector3(0f, 1.65f, 3.0f) };
                PoseInertiaBridge inertia = new();
                CharacterStrideClock clock = new(inertia, state, lib);
                MoveDirectionClassifier dir = new(state, cfg, inertia);
                MoveStopController stop = new(state, cfg, lib, inertia, clock);
                MoveTurn180Controller turn = new(state, cfg, lib, inertia, clock, dir);
                MoveLandingController land = new(state, cfg, lib, inertia, clock);
                MoveDodgeController dodge = new(state, cfg, lib, inertia, stop, turn, land);

                FakeDodgeThreat threat = new() { WindowOpen = true, AttackId = 1 };
                Vector3 bossFocus = new(0f, 1.65f, 3.0f);

                Assert.IsFalse(dodge.Request(null, rootGo.transform, bossFocus, Vector3.zero, hasLockTarget: true, threat, null, null),
                    "Neutral Perfect Dodge must NOT trigger from DodgeLimbo alone once removed from the neutral pool.");

                // Now populate DodgeDuck (Lean-Front) alongside DodgeLimbo: neutral Perfect Dodge picks PerfectDuck, never PerfectLimbo
                lib.dodgeDuck = duckClip;
                lib.dodgeDuckMirror = duckMirrorClip;
                lib.dodgeDuckLastFrame = 78;
                lib.dodgeDuckCancelFrame = 10;
                lib.dodgeDuckRoot = new[] { Vector2.zero, new Vector2(0.06f, -0.18f), Vector2.zero };

                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.zero, hasLockTarget: true, threat, null, null));
                Assert.AreEqual(DodgeMode.PerfectDuck, state.DodgeMode);
                Assert.IsFalse(state.DodgeUseLimbo);

                // During dodge snap frames 0..5 (0..8 @ 60fps < 0.167s), recovery cancel must stay locked
                for (int i = 0; i < 8; i++)
                {
                    dodge.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, out bool still);
                    Assert.IsTrue(still);
                    Assert.IsFalse(dodge.CanCancelRecovery(), $"Frame {i} (inside 0..5 dodge snap) must remain non-cancelable.");
                }

                // Right past frame 5 (frame 10 @ 60fps >= 0.1667s), recovery phase opens for any action overwrite!
                for (int i = 0; i < 3; i++)
                {
                    dodge.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, out _);
                }
                Assert.IsTrue(dodge.CanCancelRecovery(), "Past source frame 5 (f10 @ 60fps), recovery must be overwritable by other actions.");

                // Action overwrite cleanly exits PerfectDuck recovery
                dodge.CancelForAction(null);
                Assert.IsFalse(state.Dodging);
                Assert.AreEqual(DodgeMode.None, state.DodgeMode);

                // Without any cancel input, full 1.30s recovery plays out to idle while capping i-frames cleanly at ~0.50s
                threat.WindowOpen = true;
                threat.AttackId = 2;
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.zero, hasLockTarget: true, threat, null, null));
                bool droppedInvulnBeforeEnd = false;
                bool stillDodging = true;
                for (int i = 0; i < 90 && stillDodging; i++)
                {
                    dodge.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, out stillDodging);
                    if (stillDodging && !state.DodgeInvulnerable) droppedInvulnBeforeEnd = true;
                }
                Assert.IsFalse(stillDodging, "Uninterrupted recovery must complete naturally back to idle.");
                Assert.IsTrue(droppedInvulnBeforeEnd, "Late standing recovery frames must not remain invulnerable.");

                // Verify DodgeDuckAlt (one-hand-down lean-front variant) locks 0..5 and opens recovery cancel at f10 too
                AnimationClip duckAltClip = new() { name = "Niko_DodgeDuckAlt" };
                AnimationClip duckAltMirrorClip = new() { name = "Niko_DodgeDuckAltMirror" };
                try
                {
                    duckAltClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.3000f, 0.5f));
                    duckAltMirrorClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.3000f, 0.5f));
                    lib.dodgeDuck = null;
                    lib.dodgeDuckMirror = null;
                    lib.dodgeDuckAlt = duckAltClip;
                    lib.dodgeDuckAltMirror = duckAltMirrorClip;
                    lib.dodgeDuckAltLastFrame = 78;
                    lib.dodgeDuckAltCancelFrame = 10;

                    threat.WindowOpen = true;
                    threat.AttackId = 3;
                    threat.PreferMirror = true;
                    Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.zero, hasLockTarget: true, threat, null, null));
                    Assert.AreEqual(DodgeMode.PerfectDuckAlt, state.DodgeMode);
                    Assert.AreEqual(CharacterClipId.DodgeDuckAltMirror, dodge.ActiveClipId());
                    for (int i = 0; i < 8; i++) dodge.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, out _);
                    Assert.IsFalse(dodge.CanCancelRecovery());
                    for (int i = 0; i < 3; i++) dodge.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, out _);
                    Assert.IsTrue(dodge.CanCancelRecovery());
                    dodge.Cancel();
                }
                finally
                {
                    Object.DestroyImmediate(duckAltClip);
                    Object.DestroyImmediate(duckAltMirrorClip);
                }

                // Verify standard Backstep Dash (athletic shinobi backstep) routes cleanly to DodgeStepBack outside threat window
                lib.dodgeStepBack = stepBackClip;
                lib.dodgeStepBackLastFrame = 38;
                lib.dodgeStepBackCancelFrame = 18;
                lib.dodgeStepBackRoot = new[] { Vector2.zero, new Vector2(-1.69f, 0f) };
                cfg.useDirectionalStepDodge = true;
                state.PerfectDodgeFollowUpT = 0f;
                threat.WindowOpen = false;
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, new Vector3(0f, 0f, -1f), hasLockTarget: true, threat, null, null),
                    "Backward directional input outside threat window must trigger standard Backstep Dash.");
                Assert.AreEqual(DodgeMode.DirectionalStep, state.DodgeMode);
                Assert.AreEqual(CharacterClipId.DodgeStepBack, dodge.ActiveClipId());
                dodge.Cancel();

                // Verify CharacterHeadAim yields immediately when state.Dodging is active (never fights authored dodge head pose)
                GameObject aimRoot = new("HeadAimDodgeYieldRoot");
                try
                {
                    GameObject armGo = new("Armature");
                    armGo.transform.SetParent(aimRoot.transform, false);
                    GameObject neckGo = new("Neck");
                    neckGo.transform.SetParent(armGo.transform, false);
                    neckGo.transform.localPosition = new Vector3(0f, 1.45f, 0f);
                    GameObject headGo = new("Head");
                    headGo.transform.SetParent(neckGo.transform, false);
                    headGo.transform.localPosition = new Vector3(0f, 0.15f, 0f);

                    CharacterRigController rig = aimRoot.AddComponent<CharacterRigController>();
                    rig.Configure(armGo.transform, null, null, null, null, null);

                    CharacterHeadAim headAim = new();
                    CharacterLocomotionState aimState = new()
                    {
                        LockTargetActive = true,
                        LockTargetPos = new Vector3(3.0f, 2.2f, 2.0f),
                        Dodging = false,
                    };
                    for (int i = 0; i < 20; i++)
                    {
                        neckGo.transform.localRotation = Quaternion.identity;
                        headGo.transform.localRotation = Quaternion.identity;
                        headAim.Apply(rig, aimRoot.transform, aimState, 1f / 60f);
                    }
                    float yawBeforeDodge = Quaternion.Angle(Quaternion.identity, headGo.transform.localRotation);
                    Assert.Greater(yawBeforeDodge, 10f, "CharacterHeadAim should track the locked target during normal stance.");

                    aimState.Dodging = true;
                    for (int i = 0; i < 15; i++)
                    {
                        neckGo.transform.localRotation = Quaternion.identity;
                        headGo.transform.localRotation = Quaternion.identity;
                        headAim.Apply(rig, aimRoot.transform, aimState, 1f / 60f);
                    }
                    float yawDuringDodge = Quaternion.Angle(Quaternion.identity, headGo.transform.localRotation);
                    Assert.Less(yawDuringDodge, 1.5f, "CharacterHeadAim must yield quickly to 0 during active dodges.");
                }
                finally
                {
                    Object.DestroyImmediate(aimRoot);
                }
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(duckClip);
                Object.DestroyImmediate(duckMirrorClip);
                Object.DestroyImmediate(limboClip);
                Object.DestroyImmediate(limboMirrorClip);
                Object.DestroyImmediate(stepBackClip);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void LockOnPerfectSkid_TriggersOnDirectionalInputDuringSwingAndChainsCleanly()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip skidClip = new() { name = "Niko_DodgeSkid" };
            AnimationClip skidMirrorClip = new() { name = "Niko_DodgeSkidMirror" };
            AnimationClip stepClip = new() { name = "Niko_DodgeStep" };
            GameObject rootGo = new("PerfectSkidTestRoot");
            try
            {
                skidClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.3000f, 0.5f));
                skidMirrorClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.3000f, 0.5f));
                stepClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.3000f, 0.5f));

                lib.dodgeSkid = skidClip;
                lib.dodgeSkidMirror = skidMirrorClip;
                lib.dodgeSkidLastFrame = 78;
                lib.dodgeSkidCancelFrame = 10;
                lib.dodgeSkidRoot = new[]
                {
                    Vector2.zero,
                    new Vector2(0.85f, 0f),
                    new Vector2(1.18f, 0f),
                    new Vector2(1.18f, 0f),
                };
                // Leave step clips unassigned for parts 1..3 so PerfectSkid kinematics & pelvis easing run deterministically.

                CharacterLocomotionState state = new()
                {
                    LockTargetActive = true,
                    LockTargetPos = new Vector3(0f, 1.65f, 3.5f),
                    DodgeStepCooldownT = 0.35f, // Active normal step cooldown must NOT block a timed Perfect Skid-Dodge
                };
                PoseInertiaBridge inertia = new();
                CharacterStrideClock clock = new(inertia, state, lib);
                MoveDirectionClassifier dir = new(state, cfg, inertia);
                MoveStopController stop = new(state, cfg, lib, inertia, clock);
                MoveTurn180Controller turn = new(state, cfg, lib, inertia, clock, dir);
                MoveLandingController land = new(state, cfg, lib, inertia, clock);
                MoveDodgeController dodge = new(state, cfg, lib, inertia, stop, turn, land);

                FakeDodgeThreat threat = new() { WindowOpen = true, AttackId = 1, PreferMirror = false };
                Vector3 bossFocus = new(0f, 1.65f, 3.5f);

                // 1. D + F during incoming swing -> PerfectSkid (unmirrored Right hand down), bypasses normal step cooldown
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.right, hasLockTarget: true, threat, null, null));
                Assert.IsTrue(state.Dodging);
                Assert.IsTrue(state.IsPerfectDodging);
                Assert.AreEqual(DodgeMode.PerfectSkid, state.DodgeMode);
                Assert.AreEqual(CharacterClipId.DodgeSkid, dodge.ActiveClipId(), "Rightward Perfect Skid should use unmirrored DodgeSkid.");
                Assert.IsTrue(state.DodgeInvulnerable);
                Assert.AreEqual(1, threat.LastDodgedAttackId, "Boss swing must be notified as dodged on Perfect Skid.");

                // During 0..5 snap frames (0..8 @ 60fps), held D must NOT self-cancel the skid and CanCancelRecovery stays locked
                Vector3 rightSkidDelta = Vector3.zero;
                for (int i = 0; i < 8; i++)
                {
                    rightSkidDelta += dodge.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.right, out bool still);
                    Assert.IsTrue(still);
                    Assert.IsFalse(dodge.CanCancelRecovery());
                }
                for (int i = 0; i < 4; i++)
                {
                    rightSkidDelta += dodge.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.right, out bool still);
                    Assert.IsTrue(still, "Held WASD must not cancel PerfectSkid before skid braking completes.");
                }
                Assert.IsTrue(dodge.CanCancelRecovery(), "Past f10 (0.167s), explicit actions and Hit 2 dodges can cancel PerfectSkid recovery.");
                Assert.Greater(rightSkidDelta.x, 0.5f, "D+F Perfect Skid must skid Niko cleanly to the Right (+X).");

                // 2. Hit 2 incoming swing -> A + F chains cleanly into mirrored DodgeSkidMirror skidding Left (-X)
                threat.WindowOpen = true;
                threat.AttackId = 2;
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.left, hasLockTarget: true, threat, null, null));
                Assert.AreEqual(DodgeMode.PerfectSkid, state.DodgeMode);
                Assert.AreEqual(CharacterClipId.DodgeSkidMirror, dodge.ActiveClipId(), "Leftward Perfect Skid must use mirrored DodgeSkidMirror.");
                Assert.AreEqual(2, threat.LastDodgedAttackId);

                Vector3 leftSkidDelta = Vector3.zero;
                bool droppedInvulnBeforeEnd = false;
                bool stillDodging = true;
                for (int i = 0; i < 90 && stillDodging; i++)
                {
                    leftSkidDelta += dodge.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, out stillDodging);
                    if (stillDodging && !state.DodgeInvulnerable) droppedInvulnBeforeEnd = true;
                }
                Assert.IsFalse(stillDodging);
                Assert.IsTrue(droppedInvulnBeforeEnd, "Late recovery of PerfectSkid must drop invulnerability before completing.");
                Assert.Less(leftSkidDelta.x, -2.0f, "A+F Perfect Skid must propel Niko ~2.55 m to the Left (-X).");

                // 3. Backward Perfect Skid (S + F) rotates pelvis sideways (~+82 deg unmirrored) so legs align vertically
                // against the camera, then smoothly eases back to 0 deg into the animation's end pose.
                threat.WindowOpen = true;
                threat.AttackId = 3;
                threat.PreferMirror = false;
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.back, hasLockTarget: true, threat, null, null));
                Assert.AreEqual(DodgeMode.PerfectSkid, state.DodgeMode);
                Assert.AreEqual(82f * Mathf.Deg2Rad, state.DodgeStepPelvisYawRad, 0.02f,
                    "Pure backward PerfectSkid must rotate pelvis ~82 deg sideways so legs/feet align vertically against camera.");

                float skidActiveYaw = 0f;
                float midRecoveryYaw = 0f;
                float lateRecoveryYaw = 0f;
                stillDodging = true;
                for (int i = 0; i < 90 && stillDodging; i++)
                {
                    dodge.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, out stillDodging);
                    if (i == 12) skidActiveYaw = dodge.ActivePelvisYawRad();
                    if (i == 42) midRecoveryYaw = dodge.ActivePelvisYawRad();
                    if (i == 66) lateRecoveryYaw = dodge.ActivePelvisYawRad();
                }
                Assert.AreEqual(82f * Mathf.Deg2Rad, skidActiveYaw, 0.03f, "Pelvis must hold full sideways alignment during active backward skid.");
                Assert.Less(midRecoveryYaw, skidActiveYaw * 0.75f, "Pelvis sideways rotation must smoothly ease out during stand-up recovery.");
                Assert.Greater(midRecoveryYaw, 0.1f, "Mid-recovery unwind should still be easing gradually rather than snapping.");
                Assert.AreEqual(0f, lateRecoveryYaw, 0.02f, "Pelvis must finish easing cleanly to 0 deg before animation end pose.");

                // 4. Even when legacy Corkscrew Evade clips (DodgeStepFwdDiag / Mirror) remain populated on the library,
                //    directional WASD + Dodge during an incoming threat must ALWAYS use PerfectSkid across ALL directions
                //    both when activating Dodge Drive and while Dodge Drive is active (Standing Corkscrew Evade removed).
                AnimationClip corkClip = new() { name = "Niko_DodgeStepFwdDiag" };
                AnimationClip corkMirrorClip = new() { name = "Niko_DodgeStepFwdDiagMirror" };
                try
                {
                    corkClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.6500f, 0.5f));
                    corkMirrorClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.6500f, 0.5f));
                    lib.dodgeStepFwdDiag = corkClip;
                    lib.dodgeStepFwdDiagMirror = corkMirrorClip;
                    lib.dodgeStepFwdDiagLastFrame = 39;
                    lib.dodgeStepFwdDiagCancelFrame = 20;
                    lib.dodgeStepFwdDiagRoot = new[] { Vector2.zero, new Vector2(0.70f, 0f), new Vector2(1.18f, 0f) };

                    int nextId = 10;
                    // First lateral Perfect Dodge activating Dodge Drive (Right, Left) -> PerfectSkid (never Corkscrew Evade)!
                    (Vector3 dirInput, CharacterClipId expectedClip)[] openerCases =
                    {
                        (Vector3.right, CharacterClipId.DodgeSkid),
                        (Vector3.left, CharacterClipId.DodgeSkidMirror),
                    };
                    foreach (var (dirInput, expectedClip) in openerCases)
                    {
                        dodge.Cancel();
                        state.PerfectDodgeFollowUpT = 0f;
                        threat.WindowOpen = true;
                        threat.AttackId = nextId++;
                        Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, dirInput, hasLockTarget: true, threat, null, null));
                        Assert.IsTrue(state.IsPerfectDodging, "First lateral Perfect Dodge must be a Perfect Dodge.");
                        Assert.IsTrue(state.DodgeInvulnerable, "First lateral Perfect Dodge must grant immediate frame-0 i-frames.");
                        Assert.IsTrue(state.HasPerfectDodgeFollowUp, "First lateral Perfect Dodge must activate Dodge Drive.");
                        Assert.AreEqual(DodgeMode.PerfectSkid, state.DodgeMode,
                            $"First lateral Perfect Dodge ({dirInput}) activating Dodge Drive must trigger PerfectSkid, never Corkscrew Evade.");
                        Assert.AreEqual(expectedClip, dodge.ActiveClipId());
                        Assert.AreNotEqual(CharacterClipId.DodgeStepFwdDiag, dodge.ActiveClipId());
                        Assert.AreNotEqual(CharacterClipId.DodgeStepFwdDiagMirror, dodge.ActiveClipId());
                        Assert.AreEqual(threat.AttackId, threat.LastDodgedAttackId);
                    }

                    // Backward (S) & Pure Forward (W) Perfect Dodge ALWAYS use PerfectSkid (never Corkscrew), even on Dodge Drive activation!
                    foreach (Vector3 skidDir in new[] { Vector3.back, Vector3.forward })
                    {
                        dodge.Cancel();
                        state.PerfectDodgeFollowUpT = 0f;
                        threat.WindowOpen = true;
                        threat.AttackId = nextId++;
                        Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, skidDir, hasLockTarget: true, threat, null, null));
                        Assert.IsTrue(state.IsPerfectDodging);
                        Assert.IsTrue(state.DodgeInvulnerable);
                        Assert.IsTrue(state.HasPerfectDodgeFollowUp);
                        Assert.AreEqual(DodgeMode.PerfectSkid, state.DodgeMode,
                            $"Backward/Forward Perfect Dodge ({skidDir}) must always use PerfectSkid, never Corkscrew.");
                        Assert.AreEqual(threat.AttackId, threat.LastDodgedAttackId);
                    }

                    // While Dodge Drive is active, chained Hit 2 (and Hit 3) lateral/backward Perfect Dodges must ALWAYS use PerfectSkid
                    for (int chainIdx = 0; chainIdx < 2; chainIdx++)
                    {
                        for (int i = 0; i < 24; i++) dodge.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, out _);
                        Assert.IsTrue(dodge.CanCancelRecovery());
                        Assert.IsTrue(state.HasPerfectDodgeFollowUp, "Dodge Drive must remain open across directional chains.");
                        threat.WindowOpen = true;
                        threat.AttackId = nextId++;
                        Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.right, hasLockTarget: true, threat, null, null));
                        Assert.IsTrue(state.IsPerfectDodging);
                        Assert.AreEqual(DodgeMode.PerfectSkid, state.DodgeMode,
                            "Directional Perfect Dodge while in Dodge Drive must always use PerfectSkid, never DirectionalStep.");
                        Assert.AreEqual(CharacterClipId.DodgeSkid, dodge.ActiveClipId());
                    }

                    // After Dodge Drive expires, a fresh directional Perfect Dodge still uses PerfectSkid (never Corkscrew Evade)
                    dodge.Cancel();
                    state.PerfectDodgeFollowUpT = 0f;
                    threat.WindowOpen = true;
                    threat.AttackId = nextId++;
                    Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.left, hasLockTarget: true, threat, null, null));
                    Assert.AreEqual(DodgeMode.PerfectSkid, state.DodgeMode,
                        "After Dodge Drive expires, a fresh directional Perfect Dodge must still use PerfectSkid, never Corkscrew Evade.");
                    Assert.AreEqual(CharacterClipId.DodgeSkidMirror, dodge.ActiveClipId());

                    // 5. Directional Perfect Skid routing (while in Dodge Drive):
                    //    - Lateral (A+F / D+F): 50/50 random & alternating between DodgeSkid and opposite-facing DodgeSkidAlt
                    //    - Backward (S+F): ALWAYS original lean-forward DodgeSkid
                    //    - Forward (W+F / W+A+F / W+D+F): ALWAYS exaggerated lean-back DodgeSkidFwd / Mirror!
                    AnimationClip skidAltClip = new() { name = "Niko_DodgeSkidAlt" };
                    AnimationClip skidAltMirrorClip = new() { name = "Niko_DodgeSkidAltMirror" };
                    AnimationClip skidFwdClip = new() { name = "Niko_DodgeSkidFwd" };
                    AnimationClip skidFwdMirrorClip = new() { name = "Niko_DodgeSkidFwdMirror" };
                    try
                    {
                        skidAltClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.3000f, 0.5f));
                        skidAltMirrorClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.3000f, 0.5f));
                        skidFwdClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.3000f, 0.5f));
                        skidFwdMirrorClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.3000f, 0.5f));
                        lib.dodgeSkidAlt = skidAltClip;
                        lib.dodgeSkidAltMirror = skidAltMirrorClip;
                        lib.dodgeSkidAltLastFrame = 78;
                        lib.dodgeSkidAltCancelFrame = 10;
                        lib.dodgeSkidAltRoot = new[] { Vector2.zero, new Vector2(0.85f, 0f), new Vector2(1.18f, 0f) };
                        lib.dodgeSkidFwd = skidFwdClip;
                        lib.dodgeSkidFwdMirror = skidFwdMirrorClip;
                        lib.dodgeSkidFwdLastFrame = 78;
                        lib.dodgeSkidFwdCancelFrame = 10;
                        lib.dodgeSkidFwdRoot = new[] { Vector2.zero, new Vector2(0.85f, 0f), new Vector2(1.18f, 0f) };

                        // Lateral (A+F / D+F) -> ALWAYS DodgeSkid / DodgeSkidMirror (DodgeSkidAlt removed from Perfect Dodge!)
                        for (int trial = 0; trial < 8; trial++)
                        {
                            dodge.Cancel();
                            state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);
                            threat.WindowOpen = true;
                            threat.AttackId = nextId++;
                            Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.right, hasLockTarget: true, threat, null, null));
                            Assert.AreEqual(DodgeMode.PerfectSkid, state.DodgeMode);
                            Assert.AreEqual(CharacterClipId.DodgeSkid, dodge.ActiveClipId(),
                                "Lateral Right PerfectSkid must use DodgeSkid (DodgeSkidAlt was removed from Perfect Dodge).");
                            Assert.IsFalse(state.DodgeSkidUseAlt);
                        }

                        // Chained Hit 2 lateral Left Perfect Skid -> DodgeSkidMirror (never DodgeSkidAltMirror!)
                        for (int i = 0; i < 12; i++) dodge.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, out _);
                        threat.WindowOpen = true;
                        threat.AttackId = nextId++;
                        Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.left, hasLockTarget: true, threat, null, null));
                        Assert.AreEqual(DodgeMode.PerfectSkid, state.DodgeMode);
                        Assert.AreEqual(CharacterClipId.DodgeSkidMirror, dodge.ActiveClipId(),
                            "Lateral Left PerfectSkid must use DodgeSkidMirror (never DodgeSkidAltMirror).");
                        Assert.IsFalse(state.DodgeSkidUseAlt);

                        // Backward S + F in Dodge Drive -> ALWAYS original lean-forward DodgeSkid
                        for (int trial = 0; trial < 4; trial++)
                        {
                            dodge.Cancel();
                            state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);
                            threat.WindowOpen = true;
                            threat.AttackId = nextId++;
                            Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.back, hasLockTarget: true, threat, null, null));
                            Assert.AreEqual(DodgeMode.PerfectSkid, state.DodgeMode);
                            Assert.AreEqual(CharacterClipId.DodgeSkid, dodge.ActiveClipId(),
                                "Backward Perfect Skid (S+F) must always use original lean-forward DodgeSkid.");
                        }

                        // Forward W + F & Diagonal-Forward W + A + F / W + D + F -> DodgeSkid / Mirror (NEVER neutral-exclusive DodgeSkidFwd!)
                        dodge.Cancel();
                        state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);
                        threat.WindowOpen = true;
                        threat.AttackId = nextId++;
                        Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.forward, hasLockTarget: true, threat, null, null));
                        Assert.AreEqual(DodgeMode.PerfectSkid, state.DodgeMode);
                        Assert.AreEqual(CharacterClipId.DodgeSkid, dodge.ActiveClipId(),
                            "Forward Perfect Skid (W+F) must route to DodgeSkid (DodgeSkidFwd is exclusive to neutral Perfect Dodge).");

                        dodge.Cancel();
                        state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);
                        threat.WindowOpen = true;
                        threat.AttackId = nextId++;
                        Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, new Vector3(-0.707f, 0f, 0.707f), hasLockTarget: true, threat, null, null));
                        Assert.AreEqual(DodgeMode.PerfectSkid, state.DodgeMode);
                        Assert.AreEqual(CharacterClipId.DodgeSkidMirror, dodge.ActiveClipId(),
                            "Diagonal Forward-Left Perfect Skid (W+A+F) must route to DodgeSkidMirror, never DodgeSkidFwd.");

                        dodge.Cancel();
                        state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);
                        threat.WindowOpen = true;
                        threat.AttackId = nextId++;
                        Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, new Vector3(0.707f, 0f, 0.707f), hasLockTarget: true, threat, null, null));
                        Assert.AreEqual(DodgeMode.PerfectSkid, state.DodgeMode);
                        Assert.AreEqual(CharacterClipId.DodgeSkid, dodge.ActiveClipId(),
                            "Diagonal Forward-Right Perfect Skid (W+D+F) must route to DodgeSkid, never DodgeSkidFwd.");
                    }
                    finally
                    {
                        Object.DestroyImmediate(skidAltClip);
                        Object.DestroyImmediate(skidAltMirrorClip);
                        Object.DestroyImmediate(skidFwdClip);
                        Object.DestroyImmediate(skidFwdMirrorClip);
                    }
                }
                finally
                {
                    Object.DestroyImmediate(corkClip);
                    Object.DestroyImmediate(corkMirrorClip);
                }
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(skidClip);
                Object.DestroyImmediate(skidMirrorClip);
                Object.DestroyImmediate(stepClip);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void HandstandDive_UnlocksAsDodgeDriveUpgradeWhileDefaultDirectionalFRemainsStepBack()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip macacoClip = new() { name = "Niko_DodgeMacaco" };
            AnimationClip macacoMirrorClip = new() { name = "Niko_DodgeMacacoMirror" };
            AnimationClip blockClip = new() { name = "Niko_BlockCenter" };
            AnimationClip rollClip = new() { name = "Niko_Roll" };
            AnimationClip corkClip = new() { name = "Niko_DodgeStepFwdDiag" };
            AnimationClip corkMirrorClip = new() { name = "Niko_DodgeStepFwdDiagMirror" };
            AnimationClip skidClip = new() { name = "Niko_DodgeSkid" };
            AnimationClip duckClip = new() { name = "Niko_DodgeDuck" };
            GameObject rootGo = new("HandstandDiveTestRoot");
            try
            {
                macacoClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.9167f, 0.5f));
                macacoMirrorClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.9167f, 0.5f));
                blockClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.5833f, 0.5f));
                rollClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.1667f, 0.5f));
                corkClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.6500f, 0.5f));
                corkMirrorClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.6500f, 0.5f));
                skidClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.3000f, 0.5f));
                duckClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.6833f, 0.5f));

                lib.dodgeMacaco = macacoClip;
                lib.dodgeMacacoMirror = macacoMirrorClip;
                lib.dodgeMacacoLastFrame = 55;
                lib.dodgeMacacoCancelFrame = 30;
                lib.dodgeMacacoRoot = new[]
                {
                    Vector2.zero,
                    new Vector2(1.11f, 0f),
                    new Vector2(1.41f, 0f),
                    new Vector2(2.46f, 0f),
                    new Vector2(2.55f, 0f),
                    new Vector2(2.55f, 0f),
                };
                lib.dodgeMacacoYawCurve = System.Array.Empty<float>();
                lib.dodgeMacacoYawDeltaDeg = 0f;
                lib.blockCenter = blockClip;
                lib.blockCenterLastFrame = 35;
                lib.roll = rollClip;
                lib.dodgeStepFwdDiag = corkClip;
                lib.dodgeStepFwdDiagMirror = corkMirrorClip;
                lib.dodgeStepFwdDiagLastFrame = 39;
                lib.dodgeStepFwdDiagCancelFrame = 20;
                lib.dodgeStepFwdDiagRoot = new[] { Vector2.zero, new Vector2(1.18f, 0f) };
                lib.dodgeSkid = skidClip;
                lib.dodgeSkidLastFrame = 78;
                lib.dodgeSkidCancelFrame = 10;
                lib.dodgeDuck = duckClip;

                CharacterLocomotionState state = new()
                {
                    LockTargetActive = false,
                    LockTargetPos = new Vector3(0f, 1.65f, 4.0f),
                    YawRad = 0f, // facing +Z
                };
                PoseInertiaBridge inertia = new();
                CharacterStrideClock clock = new(inertia, state, lib);
                MoveDirectionClassifier dir = new(state, cfg, inertia);
                MoveStopController stop = new(state, cfg, lib, inertia, clock);
                MoveTurn180Controller turn = new(state, cfg, lib, inertia, clock, dir);
                MoveLandingController land = new(state, cfg, lib, inertia, clock);
                MoveDodgeController dodge = new(state, cfg, lib, inertia, stop, turn, land);

                FakeDodgeThreat threat = new() { WindowOpen = false, AttackId = 1, PreferMirror = false };
                Vector3 bossFocus = new(0f, 1.65f, 4.0f);

                // 1. Free-roam (unlocked) neutral & directional dodge without Dodge Drive -> Combat Roll (NEVER Backstep or Handstand Dive!)
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.zero, hasLockTarget: false, threat, null, null),
                    "Neutral Shift outside Lock-On must perform a lock-free Combat Roll.");
                Assert.AreEqual(DodgeMode.DodgeRoll, state.DodgeMode);
                Assert.AreEqual(CharacterClipId.Roll, dodge.ActiveClipId());
                Assert.IsFalse(state.IsPerfectDodging);
                Assert.IsFalse(state.DodgeInvulnerable);
                dodge.Cancel();

                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.back, hasLockTarget: false, threat, null, null),
                    "Free-roam directional dodge without Dodge Drive must perform Combat Roll.");
                Assert.AreEqual(DodgeMode.DodgeRoll, state.DodgeMode,
                    "Free-roam default WASD+Shift must perform DodgeRoll, never Backstep or Handstand Dive.");
                Assert.AreEqual(CharacterClipId.Roll, dodge.ActiveClipId());
                Assert.IsFalse(state.IsPerfectDodging);
                Assert.IsFalse(state.DodgeInvulnerable);
                Assert.IsFalse(state.HasPerfectDodgeFollowUp);
                dodge.Cancel();

                // 2. Locked-on WITHOUT Dodge Drive outside threat window:
                //    - Directional S + Shift -> Combat Roll (CharacterClipId.Roll)
                //    - Neutral Shift -> CenterBlock
                state.LockTargetActive = true;
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.back, hasLockTarget: true, threat, null, null));
                Assert.AreEqual(DodgeMode.DodgeRoll, state.DodgeMode,
                    "Locked-on directional dodge outside threat without Dodge Drive must perform DodgeRoll.");
                Assert.AreEqual(CharacterClipId.Roll, dodge.ActiveClipId());
                Assert.IsFalse(state.IsPerfectDodging);
                Assert.IsFalse(state.DodgeInvulnerable);
                Assert.IsFalse(state.HasPerfectDodgeFollowUp);
                dodge.Cancel();

                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.zero, hasLockTarget: true, threat, null, null));
                Assert.AreEqual(DodgeMode.CenterBlock, state.DodgeMode, "Neutral Shift outside threat window must trigger CenterBlock.");
                dodge.Cancel();

                // 3. First Backward Perfect Dodge (S + Shift) -> ALWAYS PerfectSkid (DodgeSkid, never Corkscrew), opening Dodge Drive!
                threat.WindowOpen = true;
                threat.AttackId = 10;
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.back, hasLockTarget: true, threat, null, null));
                Assert.AreEqual(DodgeMode.PerfectSkid, state.DodgeMode,
                    "Backward Perfect Dodge must always use lean-forward hands-down PerfectSkid, never Corkscrew.");
                Assert.AreEqual(CharacterClipId.DodgeSkid, dodge.ActiveClipId());
                Assert.IsTrue(state.IsPerfectDodging);
                Assert.IsTrue(state.DodgeInvulnerable);
                Assert.IsTrue(state.HasPerfectDodgeFollowUp, "First backward Perfect Dodge must activate Dodge Drive buff.");
                Assert.AreEqual(10, threat.LastDodgedAttackId);
                dodge.Cancel();

                // 4. While Dodge Drive is active, directional WASD + Shift OUTSIDE threat upgrades from Roll -> Handstand Dive!
                threat.WindowOpen = false;
                Assert.IsTrue(state.HasPerfectDodgeFollowUp);
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.right, hasLockTarget: true, threat, null, null));
                Assert.AreEqual(DodgeMode.PerfectMacaco, state.DodgeMode,
                    "While Dodge Drive is active, outside-threat directional F must upgrade to Handstand Dive.");
                Assert.AreEqual(CharacterClipId.DodgeMacaco, dodge.ActiveClipId(), "Rightward Handstand Dive should use unmirrored DodgeMacaco.");
                Assert.IsFalse(state.IsPerfectDodging, "Outside-threat Handstand Dive buff must NOT count as a Perfect Dodge.");
                Assert.IsFalse(state.DodgeInvulnerable, "Outside-threat Handstand Dive must NOT grant Perfect Dodge i-frames.");
                Assert.AreEqual(10, threat.LastDodgedAttackId, "Outside-threat Handstand Dive must NOT notify threat whiff.");
                Assert.AreEqual(Mathf.PI * 0.5f, state.YawRad, 0.02f, "D+F handstand dive starts facing straight into Right (+X).");

                // Held WASD steers the handstand spring-off toward Forward (+Z) without self-canceling mid-dive
                Vector3 rightDelta = Vector3.zero;
                for (int i = 0; i < 32; i++)
                {
                    Vector3 liveSteer = i < 18 ? Vector3.right : Vector3.forward;
                    rightDelta += dodge.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, liveSteer, out bool still);
                    Assert.IsTrue(still, "Held WASD must never self-cancel Handstand Dive while diving/handstanding.");
                    Assert.IsFalse(state.DodgeInvulnerable);
                }
                Assert.IsTrue(dodge.CanCancelRecovery(), "Past f30 (0.500s), explicit Perfect Dodge / actions can cancel Handstand Dive recovery.");
                Assert.Greater(rightDelta.x, 1.5f, "D+F Handstand Dive must dive Niko cleanly Right (+X).");
                Assert.Greater(rightDelta.z, 0.5f, "Holding Forward (+Z) during the handstand must steer the spring-off travel toward +Z.");

                // 5. Leftward A + F while in Dodge Drive outside threat -> mirrored DodgeMacacoMirror diving Left (-X)
                dodge.Cancel();
                state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.left, hasLockTarget: true, threat, null, null));
                Assert.AreEqual(DodgeMode.PerfectMacaco, state.DodgeMode);
                Assert.AreEqual(CharacterClipId.DodgeMacacoMirror, dodge.ActiveClipId(), "Leftward Handstand Dive must use mirrored DodgeMacacoMirror.");
                Vector3 leftDelta = Vector3.zero;
                bool stillDodging = true;
                for (int i = 0; i < 65 && stillDodging; i++)
                {
                    leftDelta += dodge.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, out stillDodging);
                }
                Assert.IsFalse(stillDodging);
                Assert.Less(leftDelta.x, -2.0f, "A+F Handstand Dive must propel Niko cleanly Left (-X).");

                // 6. Pure backward S + F while in Dodge Drive outside threat dives straight back (-Z) & squares to boss on stand-up
                rootGo.transform.position = Vector3.zero;
                state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.back, hasLockTarget: true, threat, null, null));
                Assert.AreEqual(DodgeMode.PerfectMacaco, state.DodgeMode);
                Vector3 backDelta = Vector3.zero;
                float midHandstandYawAbs = 0f;
                stillDodging = true;
                for (int i = 0; i < 65 && stillDodging; i++)
                {
                    backDelta += dodge.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, out stillDodging);
                    if (i == 22) midHandstandYawAbs = Mathf.Abs(CharacterLocomotionState.WrapYawRad(state.YawRad));
                }
                Assert.Less(backDelta.z, -2.0f, "S+F Handstand Dive must dive cleanly backward (-Z).");
                Assert.AreEqual(Mathf.PI, midHandstandYawAbs, 0.08f, "Mid-handstand must hold straight directional heading along diveDir.");
                Assert.AreEqual(0f, Mathf.Abs(CharacterLocomotionState.WrapYawRad(state.YawRad)), 0.12f,
                    "After stand-up recovery while locked-on, Handstand Dive must square Niko cleanly back toward the locked boss.");

                // 7. Outside-threat diagonal forward without Dodge Drive -> DodgeRoll (never Corkscrew or Step);
                //    Activating Dodge Drive with ANY directional Perfect Dodge (W, W+A, W+D) -> Standing Corkscrew Evade;
                //    While Dodge Drive IS active: W+D stays Corkscrew Evade, Lateral/Backward -> PerfectSkid, Neutral -> PerfectDuck!
                Vector3 fwdLeft = new Vector3(-1f, 0f, 1f).normalized;
                Vector3 fwdRight = new Vector3(1f, 0f, 1f).normalized;

                state.PerfectDodgeFollowUpT = 0f;
                threat.WindowOpen = false;
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, fwdLeft, hasLockTarget: true, threat, null, null));
                Assert.AreEqual(DodgeMode.DodgeRoll, state.DodgeMode);
                Assert.AreEqual(CharacterClipId.Roll, dodge.ActiveClipId(),
                    "Outside-threat directional dodge without Dodge Drive must always perform Combat Roll.");
                Assert.IsFalse(state.IsPerfectDodging);
                dodge.Cancel();

                // Pure forward W + Shift Perfect Dodge activating Dodge Drive -> PerfectSkid (DodgeSkid, never Corkscrew or neutral-only DodgeSkidFwd)!
                state.PerfectDodgeFollowUpT = 0f;
                threat.WindowOpen = true;
                threat.AttackId = 18;
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.forward, hasLockTarget: true, threat, null, null));
                Assert.AreEqual(DodgeMode.PerfectSkid, state.DodgeMode,
                    "Pure forward Perfect Dodge must use PerfectSkid (DodgeSkid), never Corkscrew or DodgeSkidFwd.");
                Assert.AreNotEqual(CharacterClipId.DodgeSkidFwd, dodge.ActiveClipId());
                Assert.IsTrue(state.IsPerfectDodging);
                Assert.IsTrue(state.HasPerfectDodgeFollowUp);
                dodge.Cancel();

                // Diagonal Forward-Left W + A + Shift Perfect Dodge -> PerfectSkid (never Corkscrew or DodgeSkidFwd!)
                state.PerfectDodgeFollowUpT = 0f;
                threat.WindowOpen = true;
                threat.AttackId = 19;
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, fwdLeft, hasLockTarget: true, threat, null, null));
                Assert.AreEqual(DodgeMode.PerfectSkid, state.DodgeMode);
                Assert.AreNotEqual(CharacterClipId.DodgeStepFwdDiag, dodge.ActiveClipId(),
                    "Diagonal Forward-Left Perfect Dodge must never trigger Standing Corkscrew Evade.");
                Assert.AreNotEqual(CharacterClipId.DodgeStepFwdDiagMirror, dodge.ActiveClipId());
                Assert.AreNotEqual(CharacterClipId.DodgeSkidFwd, dodge.ActiveClipId());
                Assert.AreNotEqual(CharacterClipId.DodgeSkidFwdMirror, dodge.ActiveClipId());
                Assert.IsTrue(state.IsPerfectDodging);
                Assert.IsTrue(state.HasPerfectDodgeFollowUp);
                dodge.Cancel();

                // Diagonal Forward-Right W + D + Shift Perfect Dodge (while Dodge Drive is active) -> PerfectSkid (never Corkscrew or DodgeSkidFwd!)
                state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);
                threat.WindowOpen = true;
                threat.AttackId = 20;
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, fwdRight, hasLockTarget: true, threat, null, null));
                Assert.AreEqual(DodgeMode.PerfectSkid, state.DodgeMode);
                Assert.AreNotEqual(CharacterClipId.DodgeStepFwdDiag, dodge.ActiveClipId(),
                    "Diagonal Forward-Right Perfect Dodge must never trigger Standing Corkscrew Evade during Dodge Drive.");
                Assert.AreNotEqual(CharacterClipId.DodgeStepFwdDiagMirror, dodge.ActiveClipId());
                Assert.AreNotEqual(CharacterClipId.DodgeSkidFwd, dodge.ActiveClipId());
                Assert.AreNotEqual(CharacterClipId.DodgeSkidFwdMirror, dodge.ActiveClipId());
                Assert.IsTrue(state.IsPerfectDodging);
                dodge.Cancel();

                state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);
                threat.WindowOpen = true;
                threat.AttackId = 21;
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.right, hasLockTarget: true, threat, null, null));
                Assert.AreEqual(DodgeMode.PerfectSkid, state.DodgeMode,
                    "Directional Perfect Dodge while in Dodge Drive must trigger PerfectSkid, never DirectionalStep or Handstand Dive.");
                Assert.IsTrue(state.IsPerfectDodging);
                Assert.IsTrue(state.DodgeInvulnerable);
                Assert.AreEqual(21, threat.LastDodgedAttackId);

                dodge.Cancel();
                threat.WindowOpen = true;
                threat.AttackId = 22;
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.zero, hasLockTarget: true, threat, null, null));
                Assert.AreEqual(DodgeMode.PerfectDuck, state.DodgeMode);
                Assert.IsTrue(state.IsPerfectDodging);
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(macacoClip);
                Object.DestroyImmediate(macacoMirrorClip);
                Object.DestroyImmediate(blockClip);
                Object.DestroyImmediate(rollClip);
                Object.DestroyImmediate(corkClip);
                Object.DestroyImmediate(corkMirrorClip);
                Object.DestroyImmediate(skidClip);
                Object.DestroyImmediate(duckClip);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void RestoredShiftBehavior_HoldSprintsTapDodgesAndDoubleTapInDodgeDriveCancelsIntoEvolvedSprint()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip rollClip = new() { name = "Niko_Roll" };
            AnimationClip corkClip = new() { name = "Niko_DodgeStepFwdDiag" };
            AnimationClip corkMirrorClip = new() { name = "Niko_DodgeStepFwdDiagMirror" };
            AnimationClip skidClip = new() { name = "Niko_DodgeSkid" };
            AnimationClip macacoClip = new() { name = "Niko_DodgeMacaco" };
            AnimationClip duckClip = new() { name = "Niko_DodgeDuck" };
            GameObject rootGo = new("DodgeDriveDoubleTapRoot");
            try
            {
                rollClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.1667f, 0.5f));
                corkClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.6500f, 0.5f));
                corkMirrorClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.6500f, 0.5f));
                skidClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.3000f, 0.5f));
                macacoClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.9167f, 0.5f));
                duckClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.6833f, 0.5f));

                lib.roll = rollClip;
                lib.dodgeStepFwdDiag = corkClip;
                lib.dodgeStepFwdDiagMirror = corkMirrorClip;
                lib.dodgeStepFwdDiagLastFrame = 39;
                lib.dodgeStepFwdDiagCancelFrame = 20;
                lib.dodgeStepFwdDiagRoot = new[] { Vector2.zero, new Vector2(1.18f, 0f) };
                lib.dodgeSkid = skidClip;
                lib.dodgeSkidLastFrame = 78;
                lib.dodgeSkidCancelFrame = 10;
                lib.dodgeMacaco = macacoClip;
                lib.dodgeMacacoLastFrame = 55;
                lib.dodgeMacacoCancelFrame = 30;
                lib.dodgeDuck = duckClip;
                lib.dodgeDuckLastFrame = 41;
                lib.dodgeDuckCancelFrame = 16;

                bool tapPending = false;
                float tapElapsed = 0f;
                Vector3 tapDir = Vector3.zero;

                // Scenarios 1 & 2: Restored original hold-SHIFT behavior (holding Shift never dodges/backsteps; releasing exits ShiftHeld).
                CharacterLocomotionController.ShiftDodgeResolution rHoldStart = CharacterLocomotionController.ResolveShiftTapHoldDodge(
                    hasIncomingThreat: false,
                    busyBlockingInput: false,
                    suppressNewTapArm: false,
                    shiftJustPressed: true,
                    shiftHeld: true,
                    shiftJustReleased: false,
                    liveInput: Vector3.forward,
                    dt: 1f / 60f,
                    tapMaxSec: 0.20f,
                    ref tapPending,
                    ref tapElapsed,
                    ref tapDir);
                Assert.IsFalse(rHoldStart.TriggerDodge, "Holding Shift to run/sprint must never trigger a dodge on press.");
                for (int i = 0; i < 16; i++)
                {
                    CharacterLocomotionController.ShiftDodgeResolution rHold = CharacterLocomotionController.ResolveShiftTapHoldDodge(
                        hasIncomingThreat: false,
                        busyBlockingInput: false,
                        suppressNewTapArm: false,
                        shiftJustPressed: false,
                        shiftHeld: true,
                        shiftJustReleased: false,
                        liveInput: Vector3.forward,
                        dt: 1f / 60f,
                        tapMaxSec: 0.20f,
                        ref tapPending,
                        ref tapElapsed,
                        ref tapDir);
                    Assert.IsFalse(rHold.TriggerDodge, "Holding Shift past tapMaxSec must never trigger a backstep or step.");
                }
                Assert.IsFalse(tapPending, "Holding Shift past tapMaxSec must commit cleanly to normal Sprint.");

                // Quick tap Shift (<= tapMaxSec) triggers Dodge preserving buffered WASD direction.
                CharacterLocomotionController.ResolveShiftTapHoldDodge(
                    hasIncomingThreat: false,
                    busyBlockingInput: false,
                    suppressNewTapArm: false,
                    shiftJustPressed: true,
                    shiftHeld: true,
                    shiftJustReleased: false,
                    liveInput: Vector3.right,
                    dt: 1f / 60f,
                    tapMaxSec: 0.20f,
                    ref tapPending,
                    ref tapElapsed,
                    ref tapDir);
                CharacterLocomotionController.ShiftDodgeResolution rQuickTap = CharacterLocomotionController.ResolveShiftTapHoldDodge(
                    hasIncomingThreat: false,
                    busyBlockingInput: false,
                    suppressNewTapArm: false,
                    shiftJustPressed: false,
                    shiftHeld: false,
                    shiftJustReleased: true,
                    liveInput: Vector3.zero,
                    dt: 0.06f,
                    tapMaxSec: 0.20f,
                    ref tapPending,
                    ref tapElapsed,
                    ref tapDir);
                Assert.IsTrue(rQuickTap.TriggerDodge, "Quickly tapping Shift must trigger a dodge.");
                Assert.Greater(Vector3.Dot(rQuickTap.DodgeInput.normalized, Vector3.right), 0.99f,
                    "Quick tap release must preserve buffered directional input.");

                // Incoming threat triggers IMMEDIATE frame-0 Perfect Dodge (0 ms latency).
                CharacterLocomotionController.ShiftDodgeResolution rThreat = CharacterLocomotionController.ResolveShiftTapHoldDodge(
                    hasIncomingThreat: true,
                    busyBlockingInput: false,
                    suppressNewTapArm: false,
                    shiftJustPressed: true,
                    shiftHeld: true,
                    shiftJustReleased: false,
                    liveInput: Vector3.left,
                    dt: 1f / 60f,
                    tapMaxSec: 0.20f,
                    ref tapPending,
                    ref tapElapsed,
                    ref tapDir);
                Assert.IsTrue(rThreat.TriggerDodge, "Incoming threat must trigger frame-0 Perfect Dodge immediately.");

                // --- Double-Tap SHIFT detector unit verification (Scenarios 4, 6, 7) ---
                bool dtArmed = false;
                float dtElapsed = 0f;

                // Scenario 7: Attempting double-tap OUTSIDE Dodge Drive must never trigger!
                Assert.IsFalse(CharacterLocomotionController.ResolveDodgeDriveDoubleTap(false, false, true, 1f / 60f, 0.28f, ref dtArmed, ref dtElapsed));
                Assert.IsFalse(CharacterLocomotionController.ResolveDodgeDriveDoubleTap(false, false, true, 0.08f, 0.28f, ref dtArmed, ref dtElapsed));
                Assert.IsFalse(dtArmed, "Outside Dodge Drive, double-tap detector must remain disarmed.");

                // Single press inside active Dodge Drive arms the window without triggering sprint.
                Assert.IsFalse(CharacterLocomotionController.ResolveDodgeDriveDoubleTap(true, false, true, 1f / 60f, 0.28f, ref dtArmed, ref dtElapsed));
                Assert.IsTrue(dtArmed, "First Shift press inside active Dodge Drive should arm the double-tap window.");

                // Scenario 6: Pressing too slowly (> 0.28s) expires the window without triggering sprint!
                for (int i = 0; i < 20; i++) // 0.333s > 0.28s
                {
                    Assert.IsFalse(CharacterLocomotionController.ResolveDodgeDriveDoubleTap(true, false, false, 1f / 60f, 0.28f, ref dtArmed, ref dtElapsed));
                }
                Assert.IsFalse(dtArmed, "Slow gap exceeding doubleTapWindowSec must expire cleanly.");
                // Next press only starts a fresh first-tap wait (no sprint!)
                Assert.IsFalse(CharacterLocomotionController.ResolveDodgeDriveDoubleTap(true, false, true, 1f / 60f, 0.28f, ref dtArmed, ref dtElapsed));
                Assert.IsTrue(dtArmed);

                // Scenario 4: Rapid second press within 0.28s triggers immediately!
                Assert.IsFalse(CharacterLocomotionController.ResolveDodgeDriveDoubleTap(true, false, false, 0.08f, 0.28f, ref dtArmed, ref dtElapsed));
                Assert.IsTrue(CharacterLocomotionController.ResolveDodgeDriveDoubleTap(true, false, true, 0.04f, 0.28f, ref dtArmed, ref dtElapsed),
                    "Second Shift press inside doubleTapWindowSec during active Dodge Drive must trigger Evolved Sprint immediately.");
                Assert.IsFalse(dtArmed, "Detector must disarm immediately after triggering to prevent duplicate transitions.");

                // --- Full MoveDodgeController verification (Scenarios 3, 4, 5, 7, 8) ---
                CharacterLocomotionState state = new()
                {
                    LockTargetActive = false,
                    YawRad = 0f,
                    ShiftHeld = false,
                };
                Assert.IsFalse(state.SprintIntentActive, "Restored SHIFT behavior must keep SprintIntentActive false when Shift is not held.");

                PoseInertiaBridge inertia = new();
                CharacterStrideClock clock = new(inertia, state, lib);
                MoveDirectionClassifier dir = new(state, cfg, inertia);
                MoveStopController stop = new(state, cfg, lib, inertia, clock);
                MoveTurn180Controller turn = new(state, cfg, lib, inertia, clock, dir);
                MoveLandingController land = new(state, cfg, lib, inertia, clock);
                MoveDodgeController dodge = new(state, cfg, lib, inertia, stop, turn, land, clock);

                // Scenario 3 & 7: Non-perfect dodge without Dodge Drive completes normally and NEVER allows CancelIntoEvolvedSprint!
                Assert.IsTrue(dodge.Request(null, rootGo.transform, Vector3.zero, Vector3.right, hasLockTarget: false, null, null, null));
                Assert.IsTrue(state.Dodging);
                Assert.IsFalse(state.HasPerfectDodgeFollowUp);
                Assert.IsFalse(dodge.CancelIntoEvolvedSprint(null, rootGo.transform, Vector3.forward, null, null),
                    "Double-tap Evolved Sprint cancel must be rejected outside Dodge Drive.");
                bool stillDodging = true;
                for (int i = 0; i < 90 && stillDodging; i++)
                {
                    dodge.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.zero, out stillDodging);
                }
                Assert.IsFalse(stillDodging, "Uninterrupted dodge must finish its normal recovery cleanly.");
                Assert.IsFalse(state.GaitEvolved);
                Assert.IsFalse(state.DodgeDriveSprintActive);

                // Scenarios 4, 5, 8: Perfect Dodge opens Dodge Drive -> Double-Tap SHIFT cancels active dodge & Dodge Drive into Evolved Sprint!
                FakeDodgeThreat gunnerThreat = new() { WindowOpen = true, AttackId = 42, PreferMirror = false };
                Assert.IsTrue(dodge.Request(null, rootGo.transform, new Vector3(0f, 1.4f, 16f), Vector3.right, hasLockTarget: false, gunnerThreat, null, null));
                Assert.IsTrue(state.Dodging);
                Assert.IsTrue(state.IsPerfectDodging);
                Assert.IsTrue(state.HasPerfectDodgeFollowUp, "Perfect Dodge must open Dodge Drive.");

                // Advance 4 frames mid-dodge, then trigger Dodge-Drive Evolved Sprint cancel heading forward-left!
                for (int i = 0; i < 4; i++)
                {
                    dodge.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.right, out _);
                }
                Assert.IsTrue(state.Dodging, "Niko must still be mid-dodge before double-tap cancel.");

                Vector3 intendedDir = new Vector3(-1f, 0f, 1f).normalized;
                Assert.IsTrue(dodge.CancelIntoEvolvedSprint(null, rootGo.transform, intendedDir, null, null),
                    "Double-tap SHIFT during active Dodge Drive must immediately cancel into Evolved Sprint.");

                // Scenario 5: Active dodge and remaining Dodge Drive are genuinely terminated (not running underneath!).
                Assert.IsFalse(state.Dodging, "Active dodge must be immediately cancelled.");
                Assert.AreEqual(DodgeMode.None, state.DodgeMode);
                Assert.AreEqual(0f, state.DodgeWeight, 1e-4f);
                Assert.IsFalse(state.DodgeInvulnerable);
                Assert.IsFalse(state.HasPerfectDodgeFollowUp, "Remaining Dodge Drive must be consumed immediately.");
                Assert.AreEqual(0f, state.PerfectDodgeFollowUpT, 1e-4f);
                Vector3 residualDodgeDelta = dodge.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, intendedDir, out bool residualActive);
                Assert.IsFalse(residualActive);
                Assert.AreEqual(Vector3.zero, residualDodgeDelta, "Cancelled dodge must emit zero residual movement.");

                // Duplicate transition must be blocked once Dodge Drive is consumed.
                Assert.IsFalse(dodge.CancelIntoEvolvedSprint(null, rootGo.transform, intendedDir, null, null),
                    "Second transition attempt after Dodge Drive is consumed must be rejected.");

                // Scenario 8: Evolved Sprint is immediately active with preserved direction and sprint momentum!
                Assert.IsTrue(state.GaitEvolved, "Evolved Sprint must activate immediately.");
                Assert.AreEqual(LocomotionGaitTier.Sprint, state.GaitTier);
                Assert.AreEqual(2f, state.GaitLevel, 1e-4f);
                Assert.IsTrue(state.DodgeDriveSprintActive);
                Assert.IsTrue(state.SprintIntentActive, "Quick double-tap release must keep Dodge-Drive Evolved Sprint active while moving.");
                Assert.GreaterOrEqual(state.SpeedMeter, cfg.sprintSpeed * 0.93f, "Transition must preserve high sprint momentum.");
                Assert.Greater(Vector3.Dot(state.MoveDir, intendedDir), 0.99f, "Transition must steer cleanly into the player's intended direction.");
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(rollClip);
                Object.DestroyImmediate(corkClip);
                Object.DestroyImmediate(corkMirrorClip);
                Object.DestroyImmediate(skidClip);
                Object.DestroyImmediate(macacoClip);
                Object.DestroyImmediate(duckClip);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void LockFreeDodging_WorksInExplorationFreeAimAndIncomingProjectilesWithoutLockOn()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip rollClip = new() { name = "Niko_Roll" };
            AnimationClip corkClip = new() { name = "Niko_DodgeStepFwdDiag" };
            AnimationClip corkMirrorClip = new() { name = "Niko_DodgeStepFwdDiagMirror" };
            AnimationClip skidClip = new() { name = "Niko_DodgeSkid" };
            AnimationClip macacoClip = new() { name = "Niko_DodgeMacaco" };
            AnimationClip duckClip = new() { name = "Niko_DodgeDuck" };
            GameObject rootGo = new("LockFreeDodgeTestRoot");
            try
            {
                rollClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.1667f, 0.5f));
                corkClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.6500f, 0.5f));
                corkMirrorClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.6500f, 0.5f));
                skidClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.3000f, 0.5f));
                macacoClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.9167f, 0.5f));
                duckClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.6833f, 0.5f));

                lib.roll = rollClip;
                lib.dodgeStepFwdDiag = corkClip;
                lib.dodgeStepFwdDiagMirror = corkMirrorClip;
                lib.dodgeStepFwdDiagLastFrame = 39;
                lib.dodgeStepFwdDiagCancelFrame = 20;
                lib.dodgeStepFwdDiagRoot = new[] { Vector2.zero, new Vector2(1.18f, 0f) };
                lib.dodgeSkid = skidClip;
                lib.dodgeSkidLastFrame = 78;
                lib.dodgeSkidCancelFrame = 10;
                lib.dodgeMacaco = macacoClip;
                lib.dodgeMacacoLastFrame = 55;
                lib.dodgeMacacoCancelFrame = 30;
                lib.dodgeDuck = duckClip;
                lib.dodgeDuckLastFrame = 41;
                lib.dodgeDuckCancelFrame = 16;

                CharacterLocomotionState state = new()
                {
                    LockTargetActive = false,
                    YawRad = Mathf.PI * 0.5f, // facing +X initially
                };
                PoseInertiaBridge inertia = new();
                CharacterStrideClock clock = new(inertia, state, lib);
                MoveDirectionClassifier dir = new(state, cfg, inertia);
                MoveStopController stop = new(state, cfg, lib, inertia, clock);
                MoveTurn180Controller turn = new(state, cfg, lib, inertia, clock, dir);
                MoveLandingController land = new(state, cfg, lib, inertia, clock);
                MoveDodgeController dodge = new(state, cfg, lib, inertia, stop, turn, land, clock);

                // Scenario 9a: Neutral Free-Aim dodge rolls cleanly away from the Free-Aim enemy without Lock-On (never Backstep!).
                Vector3 gunnerFocus = new(0f, 1.4f, 16f);
                Assert.IsTrue(
                    dodge.Request(null, rootGo.transform, gunnerFocus, Vector3.zero, hasLockTarget: false, null, null, null, hasFreeAimFocus: true),
                    "Neutral Free-Aim Shift must trigger a Combat Roll away from the detected enemy.");
                Assert.AreEqual(DodgeMode.DodgeRoll, state.DodgeMode);
                Assert.AreEqual(CharacterClipId.Roll, dodge.ActiveClipId());
                Assert.Greater(Vector3.Dot(state.DodgeStepDir, Vector3.back), 0.99f);
                dodge.Cancel();

                // Scenario 9b: Free-roam projectile detected via DodgeThreatRegistry -> PerfectSkid activates Dodge Drive without Lock-On (never Corkscrew Evade)!
                FakeDodgeThreat gunnerThreat = new() { WindowOpen = true, AttackId = 77, PreferMirror = false };
                DodgeThreatRegistry.Register(gunnerThreat);
                try
                {
                    Assert.IsTrue(
                        DodgeThreatRegistry.TryQueryMostUrgentThreat(rootGo.transform.position, cfg.dodgeThreatRange, null, out IDodgeableThreat resolvedThreat, out DodgeThreatInfo info),
                        "Free-roam threat registry must detect approaching projectiles without lock-on.");
                    Assert.AreSame(gunnerThreat, resolvedThreat);
                    Assert.AreEqual(77, info.AttackId);

                    Assert.IsTrue(
                        dodge.Request(null, rootGo.transform, gunnerFocus, Vector3.right, hasLockTarget: false, resolvedThreat, null, null, hasFreeAimFocus: true));
                    Assert.AreEqual(DodgeMode.PerfectSkid, state.DodgeMode);
                    Assert.AreEqual(CharacterClipId.DodgeSkid, dodge.ActiveClipId(),
                        "Activating Dodge Drive with a rightward Perfect Dodge must launch PerfectSkid, never Corkscrew Evade.");
                    Assert.IsTrue(state.IsPerfectDodging);
                    Assert.IsTrue(state.DodgeInvulnerable);
                    Assert.IsTrue(state.HasPerfectDodgeFollowUp, "Perfect Dodge in Free-Aim must open Dodge Drive without requiring Lock-On.");
                    Assert.AreEqual(77, gunnerThreat.LastDodgedAttackId);
                    dodge.Cancel();

                    // Scenario 9c: Handstand Dive launched during Free-Aim Dodge Drive can also be double-tap cancelled into Evolved Sprint!
                    gunnerThreat.WindowOpen = false;
                    Assert.IsTrue(
                        dodge.Request(null, rootGo.transform, gunnerFocus, Vector3.left, hasLockTarget: false, gunnerThreat, null, null, hasFreeAimFocus: true));
                    Assert.AreEqual(DodgeMode.PerfectMacaco, state.DodgeMode,
                        "Dodge Drive earned in Free-Aim must unlock Handstand Dive without requiring Lock-On.");
                    Assert.IsTrue(dodge.CancelIntoEvolvedSprint(null, rootGo.transform, Vector3.zero, null, null),
                        "Double-tap SHIFT during Dodge Drive Handstand Dive must cancel into Evolved Sprint along the dive direction.");
                    Assert.IsFalse(state.Dodging);
                    Assert.IsTrue(state.GaitEvolved);
                    Assert.Greater(Vector3.Dot(state.MoveDir, Vector3.left), 0.99f,
                        "Without directional input, double-tap cancel must preserve the active dodge's momentum direction.");

                    // Scenario 9d: Incompatible states still reject dodge cleanly (Attacking, Airborne, Traversal).
                    state.Attacking = true;
                    Assert.IsFalse(dodge.Request(null, rootGo.transform, Vector3.zero, Vector3.right, hasLockTarget: false, resolvedThreat, null, null));
                    state.Attacking = false;

                    state.Airborne = true;
                    Assert.IsFalse(dodge.Request(null, rootGo.transform, Vector3.zero, Vector3.right, hasLockTarget: false, resolvedThreat, null, null));
                    state.Airborne = false;

                    state.LedgeHanging = true;
                    Assert.IsFalse(dodge.Request(null, rootGo.transform, Vector3.zero, Vector3.right, hasLockTarget: false, resolvedThreat, null, null));
                    state.LedgeHanging = false;
                }
                finally
                {
                    DodgeThreatRegistry.Unregister(gunnerThreat);
                }
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(rollClip);
                Object.DestroyImmediate(corkClip);
                Object.DestroyImmediate(corkMirrorClip);
                Object.DestroyImmediate(skidClip);
                Object.DestroyImmediate(macacoClip);
                Object.DestroyImmediate(duckClip);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void AirEvade_ChainsMidAirAfterCorkscrewOnFreshPerfectDodgeAndSteersGlidesAndLandsCleanly()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip flipClip = new() { name = "Niko_LockDiveTwistFlip" };
            AnimationClip corkStartClip = new() { name = "Niko_LockAirCorkscrewStart" };
            AnimationClip corkLoopClip = new() { name = "Niko_LockAirCorkscrew" };
            AnimationClip corkLandClip = new() { name = "Niko_LockAirCorkscrewLand" };
            AnimationClip airEvadeClip = new() { name = "Niko_LockAirEvade" };
            GameObject rootGo = new("AirEvadeChainTestRoot");
            try
            {
                flipClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.8833f, 0.5f));
                corkStartClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.52f, 0.2167f, 0.52f));
                corkLoopClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.52f, 0.2000f, 0.52f));
                corkLandClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.52f, 0.5667f, 0.52f));
                airEvadeClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.52f, 0.7667f, 0.47f));

                lib.lockDiveTwistFlip = flipClip;
                lib.lockAirCorkscrewStart = corkStartClip;
                lib.lockAirCorkscrew = corkLoopClip;
                lib.lockAirCorkscrewLand = corkLandClip;
                lib.lockAirEvade = airEvadeClip;
                lib.lockAirEvadeLastFrame = 46;
                lib.lockAirEvadeCancelFrame = 34;

                CharacterLocomotionState state = new()
                {
                    LockTargetActive = true,
                    LockTargetPos = new Vector3(0f, 1.5f, 10f),
                    Rolling = true,
                    RollFromLock = true,
                    RollIsPerfectFollowUp = true,
                    RollBranchedFlip = true,
                    RollDur = 0.8833f,
                    RollTimer = 0.25f,
                    RollDir = Vector3.forward,
                };

                PoseInertiaBridge inertia = new();
                CharacterStrideClock clock = new(inertia, state, lib);
                MoveDirectionClassifier dir = new(state, cfg, inertia);
                MoveStopController stop = new(state, cfg, lib, inertia, clock);
                MoveTurn180Controller turn = new(state, cfg, lib, inertia, clock, dir);
                MoveLandingController land = new(state, cfg, lib, inertia, clock);
                MoveRollController roll = new(state, cfg, lib, inertia, clock, stop, turn, land);

                // Before entering Corkscrew, AirEvade cannot chain directly from Twist Flip
                Assert.IsFalse(roll.CanChainAirEvade(), "AirEvade must only chain from active airborne Corkscrew.");

                // 1. Chain Twist Flip -> Air Corkscrew on incoming attack #10
                FakeDodgeThreat threat = new() { WindowOpen = true, AttackId = 10 };
                Assert.IsTrue(roll.TriggerAirCorkscrewDodge(null, rootGo.transform, Vector3.forward, threat, dodgedAttackId: 10));
                Assert.IsTrue(state.RollAirCorkscrew);
                Assert.IsFalse(roll.CanChainAirEvade(), "Anti-double-trigger guard must wait >= 0.06s into Corkscrew.");

                // Step 12 frames (0.20s) upward in Corkscrew flight
                for (int i = 0; i < 12; i++)
                {
                    Assert.IsTrue(roll.StepAirCorkscrew(
                        null,
                        rootGo.transform,
                        1f / 60f,
                        Vector3.forward,
                        hasLockTarget: true,
                        _ => 0f,
                        delta => rootGo.transform.position += delta,
                        y => { Vector3 p = rootGo.transform.position; p.y = y; rootGo.transform.position = p; }));
                }
                Assert.Greater(rootGo.transform.position.y, 1.5f, "Corkscrew must launch Niko well above ground.");
                Assert.IsTrue(roll.CanChainAirEvade(), "Mid-air Corkscrew flight must allow chaining into Aerial Evade.");

                // 2. Click Perfect Dodge again during Corkscrew against fresh attack #11 -> chains into LockAirEvade!
                threat.AttackId = 11;
                Vector3 evadeDir = Vector3.right;
                float yBeforeEvade = rootGo.transform.position.y;
                Assert.IsTrue(roll.TriggerAirEvadeDodge(null, rootGo.transform, evadeDir, threat, dodgedAttackId: 11));
                Assert.IsFalse(state.RollAirCorkscrew, "Corkscrew must hand off cleanly to AirEvade.");
                Assert.IsTrue(state.RollAirEvade);
                Assert.AreEqual(CharacterClipId.LockAirEvade, roll.ActiveClipId());
                Assert.IsTrue(state.RollInvulnerable, "AirEvade must grant evade i-frames.");
                Assert.AreEqual(11, threat.LastDodgedAttackId, "Fresh incoming attack must be whiffed.");
                Assert.IsTrue(state.HasPerfectDodgeFollowUp, "AirEvade must refresh Dodge Drive.");
                Assert.Greater(Vector3.Dot(state.RollDir, evadeDir), 0.99f, "AirEvade must steer into live directional input.");
                Assert.GreaterOrEqual(state.VelY, cfg.airEvadeLaunchVelY - 0.01f, "AirEvade must provide crisp mid-air buoyancy pop.");
                Assert.IsFalse(roll.CanChainAirEvade(), "Cannot recursively re-trigger AirEvade on itself.");

                // 3. Step AirEvade to completion (glides right + stays aloft, then transitions cleanly to landing or airborne fall!)
                float xBefore = rootGo.transform.position.x;
                bool stillEvading = true;
                for (int i = 0; i < 65 && stillEvading; i++)
                {
                    stillEvading = roll.StepAirEvade(
                        null,
                        rootGo.transform,
                        1f / 60f,
                        evadeDir,
                        hasLockTarget: true,
                        _ => 0f,
                        delta => rootGo.transform.position += delta,
                        y => { Vector3 p = rootGo.transform.position; p.y = y; rootGo.transform.position = p; });
                }
                Assert.IsFalse(stillEvading, "AirEvade must finish cleanly within its duration or on touchdown.");
                Assert.IsFalse(state.Rolling);
                Assert.IsFalse(state.RollAirEvade);
                Assert.Greater(rootGo.transform.position.x - xBefore, 3.0f, "AirEvade must deliver sweeping horizontal evasion distance.");
                Assert.GreaterOrEqual(rootGo.transform.position.y, -0.001f, "AirEvade must never clip below floor.");
                Assert.IsTrue(!state.Airborne || state.Falling, "Ending AirEvade above floor must transition cleanly into real gravity falling.");
                Assert.Greater(yBeforeEvade, 0f);
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(flipClip);
                Object.DestroyImmediate(corkStartClip);
                Object.DestroyImmediate(corkLoopClip);
                Object.DestroyImmediate(corkLandClip);
                Object.DestroyImmediate(airEvadeClip);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void DodgeDrive_PerfectJumpAndTwistFlip_TriggerWithoutTargetLock()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip jumpClip = new() { name = "Niko_LockPerfectJump" };
            AnimationClip flipClip = new() { name = "Niko_LockDiveTwistFlip" };
            GameObject rootGo = new("UnlockedPerfectJumpRoot");
            try
            {
                jumpClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.8500f, 0.5f));
                flipClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.8833f, 0.5f));
                lib.lockPerfectJump = jumpClip;
                lib.lockPerfectJumpLastFrame = 51;
                lib.lockPerfectJumpCancelFrame = 37;
                lib.lockDiveTwistFlip = flipClip;
                lib.lockDiveTwistFlipLastFrame = 53;
                lib.lockDiveTwistFlipCancelFrame = 39;

                CharacterLocomotionState state = new();
                PoseInertiaBridge inertia = new();
                CharacterStrideClock stride = new(inertia, state, lib);
                MoveDirectionClassifier dir = new(state, cfg, inertia);
                MoveStopController stop = new(state, cfg, lib, inertia, stride);
                MoveTurn180Controller turn = new(state, cfg, lib, inertia, stride, dir);
                MoveLandingController land = new(state, cfg, lib, inertia, stride);
                MoveRollController roll = new(state, cfg, lib, inertia, stride, stop, turn, land);

                rootGo.transform.position = new Vector3(12f, 0f, -4f);
                FakeDodgeThreat threat = new()
                {
                    WindowOpen = true,
                    AttackId = 31,
                    ThreatWorldPosOverride = new Vector3(18f, 1.4f, -4f),
                };

                // 1. Without Dodge Drive active -> Space must NOT trigger Perfect Jump or Twist Flip
                CharacterLocomotionController.SpacePerfectDodgeKind lockedOut = CharacterLocomotionController.ResolveSpacePerfectDodge(
                    jumpDodgesUnlocked: false,
                    isCurrentlyPerfectDodging: false,
                    lastDodgedAttackId: 0,
                    hasDirectionInput: false,
                    hasPerfectJumpClip: true,
                    hasTwistFlipClip: true,
                    playerPos: rootGo.transform.position,
                    maxThreatRange: cfg.dodgeThreatRange,
                    threatSource: threat,
                    out _);
                Assert.AreEqual(CharacterLocomotionController.SpacePerfectDodgeKind.None, lockedOut,
                    "Perfect Jump must remain gated on Dodge Drive.");

                // 2. Dodge Drive open + NO target lock + Neutral Space during incoming threat -> Perfect Jump facing the threat!
                state.LockTargetActive = false;
                state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);
                CharacterLocomotionController.SpacePerfectDodgeKind neutralKind = CharacterLocomotionController.ResolveSpacePerfectDodge(
                    jumpDodgesUnlocked: state.HasPerfectDodgeFollowUp,
                    isCurrentlyPerfectDodging: state.IsPerfectDodging,
                    lastDodgedAttackId: state.DodgeLastHitIndex,
                    hasDirectionInput: false,
                    hasPerfectJumpClip: true,
                    hasTwistFlipClip: true,
                    playerPos: rootGo.transform.position,
                    maxThreatRange: cfg.dodgeThreatRange,
                    threatSource: threat,
                    out DodgeThreatInfo spaceThreat);
                Assert.AreEqual(CharacterLocomotionController.SpacePerfectDodgeKind.PerfectJump, neutralKind,
                    "Neutral Space during Dodge Drive + incoming threat must trigger Perfect Jump without target lock.");

                Vector3 faceFocus = CharacterLocomotionController.ResolvePerfectJumpFaceFocus(
                    hasLockTarget: false,
                    lockTargetFocus: Vector3.zero,
                    threatWorldPos: spaceThreat.ThreatWorldPos,
                    hasFreeAimFocus: false,
                    freeAimFocus: Vector3.zero,
                    playerPos: rootGo.transform.position,
                    currentYawRad: 0f);
                Assert.IsTrue(roll.RequestPerfectJumpDodge(null, rootGo.transform, faceFocus, threat, spaceThreat.AttackId));
                Assert.IsTrue(state.Rolling);
                Assert.IsTrue(state.RollPerfectJump);
                Assert.AreEqual(CharacterClipId.LockPerfectJump, roll.ActiveClipId());
                Assert.AreEqual(31, threat.LastDodgedAttackId);
                Assert.Greater(Vector3.Dot(state.RollDir, Vector3.right), 0.99f,
                    "Unlocked Perfect Jump must face the incoming threat rather than world origin (0,0,0).");

                // 3. Dodge Drive open + NO target lock + Directional WASD + Space -> Front Twist Flip!
                roll.CancelForAction(null);
                threat.AttackId = 32;
                CharacterLocomotionController.SpacePerfectDodgeKind dirKind = CharacterLocomotionController.ResolveSpacePerfectDodge(
                    jumpDodgesUnlocked: state.HasPerfectDodgeFollowUp,
                    isCurrentlyPerfectDodging: false,
                    lastDodgedAttackId: state.DodgeLastHitIndex,
                    hasDirectionInput: true,
                    hasPerfectJumpClip: true,
                    hasTwistFlipClip: true,
                    playerPos: rootGo.transform.position,
                    maxThreatRange: cfg.dodgeThreatRange,
                    threatSource: threat,
                    out DodgeThreatInfo flipThreat);
                Assert.AreEqual(CharacterLocomotionController.SpacePerfectDodgeKind.TwistFlip, dirKind,
                    "Directional Space during Dodge Drive + incoming threat must trigger Front Twist Flip without target lock.");
                Assert.IsTrue(roll.RequestPerfectTwistFlip(null, rootGo.transform, Vector3.left, airbornePerfectDodge: true, threat, flipThreat.AttackId));
                Assert.IsTrue(state.RollBranchedFlip);
                Assert.AreEqual(CharacterClipId.LockDiveTwistFlip, roll.ActiveClipId());
                Assert.AreEqual(32, threat.LastDodgedAttackId);
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(jumpClip);
                Object.DestroyImmediate(flipClip);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void PerfectCounterattack_CatchesIncomingBullet_SpinsThrowsBackAndRecoils()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip counterClip = new() { name = "Niko_PerfectCounterThrow" };
            GameObject playerGo = new("CounterTestPlayer");
            GameObject shooterGo = new("CounterTestShooter");
            GameObject bulletGo = new("CounterTestBullet");
            try
            {
                counterClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.50f, 0.9833f, 0.50f));
                lib.perfectCounterThrow = counterClip;
                lib.perfectCounterThrowMirror = counterClip;
                lib.perfectCounterThrowLastFrame = 59;
                lib.perfectCounterThrowCatchFrame = 8;
                lib.perfectCounterThrowReleaseFrame = 36;
                lib.perfectCounterThrowCancelFrame = 50;

                CharacterLocomotionState state = new();
                PoseInertiaBridge inertia = new();
                CharacterStrideClock stride = new(inertia, state, lib);
                MoveDirectionClassifier dir = new(state, cfg, inertia);
                MoveStopController stop = new(state, cfg, lib, inertia, stride);
                MoveTurn180Controller turn = new(state, cfg, lib, inertia, stride, dir);
                MoveLandingController land = new(state, cfg, lib, inertia, stride);
                ProjectileCounterController counter = new(state, cfg, lib, inertia, stop, turn, land);

                playerGo.transform.position = Vector3.zero;
                shooterGo.transform.position = new Vector3(0f, 0f, 16f);

                EtherealStar.DevGym.TestCubeMissile missile = bulletGo.AddComponent<EtherealStar.DevGym.TestCubeMissile>();
                missile.Launch(
                    owner: shooterGo.transform,
                    targetPlayer: playerGo.transform,
                    targetHitboxes: null,
                    impulse: null,
                    launchOrigin: new Vector3(0f, 1.3f, 4.0f),
                    launchDirection: Vector3.back,
                    launchSpeed: 40f,
                    launchHomingDegPerSec: 0f,
                    launchHitRadius: 0.42f,
                    launchNearMissRadius: 1.65f,
                    launchMaxLifetime: 3.5f,
                    launchWorldLayers: 0,
                    visualScale: 0.65f);

                bool counterHitCallbackFired = false;
                bool counterEventFired = false;
                bool throwReleasedEventFired = false;
                counter.PerfectCounterConfirmed += _ => counterEventFired = true;
                counter.OnCounterThrowReleased += (_, _) => throwReleasedEventFired = true;

                FakeCounterThreat threat = new()
                {
                    OnHit = _ => counterHitCallbackFired = true,
                };
                CounterProjectileInfo info = new()
                {
                    AttackId = 77,
                    Projectile = missile,
                    ShooterTransform = shooterGo.transform,
                    ShooterAimPoint = new Vector3(0f, 1.8f, 16f),
                    ProjectileWorldPos = missile.WorldPosition,
                    ProjectileSurfaceRadius = missile.SurfaceRadius,
                    ReturnSpeed = 58f,
                    WindowProgress01 = 0.75f,
                };

                // 0. Eligibility gate: MUST REJECT on-foot, grounded Dodge Drive, grounded roll/macaco, and post-land flips!
                Assert.IsFalse(ProjectileCounterController.IsEligibleAerialState(state),
                    "Counterattack must NOT trigger on foot.");
                Assert.IsFalse(counter.TryStart(null, playerGo.transform, threat, info, Vector3.right),
                    "TryStart must reject when Niko is on foot.");

                // Grounded Dodge Drive (active dodge or standing with Dodge Drive buff) -> MUST REJECT
                state.OpenPerfectDodgeFollowUp(2.5f);
                Assert.IsFalse(ProjectileCounterController.IsEligibleAerialState(state),
                    "Counterattack must NOT trigger on foot even when Dodge Drive is active.");
                state.Dodging = true;
                Assert.IsFalse(ProjectileCounterController.IsEligibleAerialState(state),
                    "Counterattack must NOT trigger while performing a grounded dodge.");
                state.Dodging = false;

                // Grounded roll / Handstand Dive -> MUST REJECT; Air Flip / Air Corkscrew / Aerial Evade -> MUST ALLOW
                state.Rolling = true;
                Assert.IsFalse(ProjectileCounterController.IsEligibleAerialState(state),
                    "Grounded roll/macaco must NOT allow aerial counterattack.");
                state.RollBranchedFlip = true;
                state.RollFlipLandFxFired = false;
                Assert.IsTrue(ProjectileCounterController.IsEligibleAerialState(state),
                    "Mid-air Air Flip must allow aerial counterattack.");
                state.RollFlipLandFxFired = true;
                Assert.IsFalse(ProjectileCounterController.IsEligibleAerialState(state),
                    "Post-touchdown Air Flip landing must NOT allow aerial counterattack.");
                state.RollBranchedFlip = false;
                state.RollFlipLandFxFired = false;

                state.RollAirCorkscrew = true;
                state.RollAirCorkscrewStage = AirCorkscrewStage.Loop;
                state.Airborne = true;
                Assert.IsTrue(ProjectileCounterController.IsEligibleAerialState(state),
                    "Mid-air Air Corkscrew must allow aerial counterattack.");
                state.RollAirCorkscrew = false;
                state.RollAirCorkscrewStage = AirCorkscrewStage.None;

                state.RollAirEvade = true;
                Assert.IsTrue(ProjectileCounterController.IsEligibleAerialState(state),
                    "Mid-air Aerial Evade must allow aerial counterattack.");

                // 0b. Directional input & flank-area checks (bullet approaches along -Z at x=0):
                playerGo.transform.position = new Vector3(0f, 1.2f, 0f);
                Assert.IsFalse(counter.TryStart(null, playerGo.transform, threat, info, Vector3.zero),
                    "Req 1: Neutral input (no WASD direction) must NOT trigger directional counterattack.");
                Assert.IsTrue(ProjectileCounterController.TryResolveDirectionalFlankDodge(
                    new Vector3(0.3f, 1.2f, 0f), Vector3.forward, Vector3.forward, in info,
                    out _, out _, out float fwdSign, out _, out _, out _),
                    "All 4 primary WASD directions (including forward W) must resolve cleanly onto the safe flank.");
                Assert.Greater(fwdSign, 0f, "Camera-aligned W from right-biased position must pick safe right flank without crossing.");

                // Req 2: Far on left side (x=-1.8) pressing RIGHT crosses head-on through the bullet -> REJECT!
                Assert.IsFalse(ProjectileCounterController.TryResolveDirectionalFlankDodge(
                    new Vector3(-1.8f, 1.2f, 0f), Vector3.forward, Vector3.right, in info,
                    out _, out _, out _, out _, out _, out _),
                    "Req 2: Crossing through the projectile's front face from far on the opposite side must be rejected.");

                // Req 1+2 Left side-dodge input -> resolves to LEFT (-X) mirror CW!
                Assert.IsTrue(ProjectileCounterController.TryResolveDirectionalFlankDodge(
                    new Vector3(0f, 1.2f, 0f), Vector3.forward, Vector3.left, in info,
                    out _, out Vector3 leftEvadeDir, out float leftSign, out _, out Vector3 leftTarget, out _),
                    "Left directional input at bullet flank must resolve cleanly.");
                Assert.Less(leftSign, 0f, "Left input must pick CW mirrored Left-side evade.");
                Assert.Less(leftEvadeDir.x, -0.9f);
                Assert.Less(leftTarget.x, -0.9f, "Left dodge must place Niko on the LEFT side of the projectile.");

                // 1. Start Aerial Perfect Counterattack with RIGHT input -> claims interception WITHOUT stopping/warping bullet!
                Assert.IsTrue(counter.TryStart(null, playerGo.transform, threat, info, Vector3.right));
                Assert.IsTrue(state.CounterAttacking);
                Assert.IsFalse(state.CounterMirror, "Right input must play unmirrored RightHand CCW spin.");
                Assert.IsFalse(state.Rolling, "Starting counterattack from Aerial Evade must cleanly clear Rolling.");
                Assert.IsTrue(state.CounterInvulnerable);
                Assert.IsTrue(state.IsEvadeInvulnerable);
                Assert.IsTrue(state.HasPerfectDodgeFollowUp);
                Assert.IsTrue(counterEventFired, "Perfect Counterattack must notify PerfectDodgeVfxDirector.");
                Assert.IsTrue(missile.IsCounterIntercepting, "At TryStart, bullet must enter non-stopping interception (NOT frozen catch).");
                Assert.IsFalse(missile.IsCounterCaught, "Bullet must NOT snap/freeze into caught state before physical flank contact.");
                Assert.AreEqual(40f, missile.Velocity.magnitude, 0.1f, "Incoming bullet speed must remain 100% unaltered at TryStart.");
                Assert.AreEqual(77, threat.LastCaughtAttackId);

                // 2. Step through real-flight intercept (bullet stays at 100% unaltered 40 m/s on x==0 until contact!),
                //    coupled 540-deg CCW spin (zero speed drop to 0!), exact-position release, and backward recoil!
                bool sawPreCatchStraightFlight = false;
                bool sawSpin = false;
                float minSpinSpeed = float.PositiveInfinity;
                float minSpinCubeY = float.PositiveInfinity;
                float maxSpinCubeY = float.NegativeInfinity;
                Vector3 lastSpinBulletPos = Vector3.zero;
                Vector3 releasedAtPos = Vector3.zero;
                float xAtRelease = 0f;
                float maxXAfterRelease = 0f;
                bool stillCountering = true;
                counter.OnCounterThrowReleased += (pos, _) => releasedAtPos = pos;

                for (int i = 0; i < 160 && stillCountering; i++)
                {
                    bool wasReleased = state.CounterReleased;
                    stillCountering = counter.Step(
                        null,
                        playerGo.transform,
                        1f / 60f,
                        Vector3.zero,
                        hasLockTarget: false,
                        _ => 0f,
                        delta => playerGo.transform.position += delta,
                        y => { Vector3 p = playerGo.transform.position; p.y = y; playerGo.transform.position = p; });
                    counter.ApplyPostPose(null, playerGo.transform, null, 1f / 60f);

                    // Player clicks LMB inside the timed accelerating release window
                    if (counter.IsReleaseWindowOpen && state.CounterReleaseWindowProgress01 >= 0.85f)
                    {
                        Assert.IsTrue(counter.TryTriggerTimedRelease(null, playerGo.transform), "Clicking inside release window must trigger throw.");
                    }

                    if (!state.CounterCaught)
                    {
                        sawPreCatchStraightFlight = true;
                        Assert.Less(Mathf.Abs(missile.WorldPosition.x), 0.005f,
                            "Before flank contact, bullet must fly straight along its true incoming line with ZERO magnetic pull!");
                        Assert.AreEqual(40f, missile.Velocity.magnitude, 0.2f,
                            "Before flank contact, bullet must retain its exact unmodified incoming speed!");
                    }
                    else if (!state.CounterReleased)
                    {
                        sawSpin = true;
                        lastSpinBulletPos = missile.WorldPosition;
                        minSpinSpeed = Mathf.Min(minSpinSpeed, missile.Velocity.magnitude);
                        minSpinCubeY = Mathf.Min(minSpinCubeY, missile.WorldPosition.y);
                        maxSpinCubeY = Mathf.Max(maxSpinCubeY, missile.WorldPosition.y);
                    }

                    if (!wasReleased && state.CounterReleased)
                    {
                        xAtRelease = playerGo.transform.position.x;
                        maxXAfterRelease = xAtRelease;
                    }
                    if (state.CounterReleased)
                    {
                        maxXAfterRelease = Mathf.Max(maxXAfterRelease, playerGo.transform.position.x);
                    }
                    if (missile.IsActive)
                    {
                        missile.Step(1f / 60f);
                    }
                }

                Assert.IsTrue(sawPreCatchStraightFlight, "Intercept phase must let the bullet travel straight along its incoming line.");
                Assert.IsTrue(sawSpin, "Counterattack must execute coupled orbital spin phase.");
                Assert.Greater(minSpinSpeed, 15f, "Projectile speed must remain continuous throughout the spin (never drop to 0).");
                Assert.Greater(maxSpinCubeY - minSpinCubeY, 1.0f, "Diagonal 42-deg swing must produce clear vertical height travel.");
                Assert.Less(Vector3.Distance(lastSpinBulletPos, releasedAtPos), 0.95f,
                    "Release must occur seamlessly from the live orbital position with zero inward wrist snap.");
                Assert.IsFalse(stillCountering, "Aerial Perfect Counterattack must finish cleanly.");
                Assert.IsTrue(throwReleasedEventFired, "Counterattack must release the caught projectile at releaseFrame.");
                Assert.Greater(maxXAfterRelease, xAtRelease + 0.65f,
                    "Post-release aerial carry must preserve Niko's chosen Right (+X) directional momentum.");

                // Continue stepping the returned bullet until it slams back into the shooter
                for (int i = 0; i < 45 && missile.IsActive; i++)
                {
                    missile.Step(1f / 60f);
                }
                Assert.IsTrue(counterHitCallbackFired, "Returned projectile must rocket straight back and hit the shooter.");
            }
            finally
            {
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(shooterGo);
                Object.DestroyImmediate(bulletGo);
                Object.DestroyImmediate(counterClip);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void PerfectCounterattack_LargeProjectile_RightAndLeftSides_PreserveMomentumAndMirrorSymmetry()
        {
            // Independently verify BOTH Right-side (CCW, RightHand) and Left-side (CW, LeftHand) catches
            // against a giant 2.15m TestMissileDrone cube (speed=38 m/s, surfaceRadius=1.075m).
            RunLargeProjectileSideVerification(
                Vector3.right,
                expectedMirror: false,
                out float rightCatchNikoX,
                out float rightCatchNikoZ,
                out Vector3 rightEndNikoPos,
                out float rightMinSpinAngle,
                out float rightMaxSpinAngle,
                out float rightMinCubeY,
                out float rightMaxCubeY,
                out float rightPeakTiltDeg,
                out Vector3 rightReleasePos,
                out float rightMinSpeed,
                out float rightOrbitR,
                out Vector3 rightExitAirVel,
                out bool rightHitShooter);

            RunLargeProjectileSideVerification(
                Vector3.left,
                expectedMirror: true,
                out float leftCatchNikoX,
                out float leftCatchNikoZ,
                out Vector3 leftEndNikoPos,
                out float leftMinSpinAngle,
                out float leftMaxSpinAngle,
                out float leftMinCubeY,
                out float leftMaxCubeY,
                out float leftPeakTiltDeg,
                out Vector3 leftReleasePos,
                out float leftMinSpeed,
                out float leftOrbitR,
                out Vector3 leftExitAirVel,
                out bool leftHitShooter);

            // 1. Both sides honor giant cube physical surface radius (0.70 + 1.075 + 0.03 = 1.805m)
            Assert.AreEqual(1.805f, rightOrbitR, 0.08f, "Right-side orbit radius must match arm reach + giant cube half-extent.");
            Assert.AreEqual(1.805f, leftOrbitR, 0.08f, "Left-side orbit radius must match arm reach + giant cube half-extent.");

            // 2. Opposite flanks at catch AND symmetric full-body directional aerial drift!
            Assert.Greater(rightCatchNikoX, 1.60f, "Right-side catch must place Niko on the +X right flank of the 2.15m cube.");
            Assert.Less(leftCatchNikoX, -1.60f, "Left-side catch must place Niko on the -X left flank of the 2.15m cube.");
            Assert.AreEqual(0f, rightCatchNikoX + leftCatchNikoX, 0.08f, "Left and Right flank positions must be exact X mirrors.");
            Assert.Less(rightCatchNikoZ, -0.35f, "Right-side intercept must visibly drift alongside (-Z) with the incoming cube.");
            Assert.Less(leftCatchNikoZ, -0.35f, "Left-side intercept must visibly drift alongside (-Z) with the incoming cube.");
            Assert.Greater(rightEndNikoPos.x, 5.0f, "Right-side WASD drift must visibly carry Niko's entire body far in +X.");
            Assert.Less(leftEndNikoPos.x, -5.0f, "Left-side WASD drift must visibly carry Niko's entire body far in -X.");
            Assert.AreEqual(0f, rightEndNikoPos.x + leftEndNikoPos.x, 0.15f, "Right and Left body drift must mirror symmetrically.");

            // 3. Opposite rotational senses (Right = +540 deg CCW, Left = -540 deg CW) & bold 42-deg diagonal swing!
            Assert.Greater(rightMaxSpinAngle, 500f, "Right-side catch must spin +540 deg CCW.");
            Assert.GreaterOrEqual(rightMinSpinAngle, -1f);
            Assert.Less(leftMinSpinAngle, -500f, "Left-side catch must spin -540 deg CW.");
            Assert.LessOrEqual(leftMaxSpinAngle, 1f);
            Assert.Greater(rightPeakTiltDeg, 40f, "Right-side swing must reach full 42-deg diagonal tilt.");
            Assert.Greater(leftPeakTiltDeg, 40f, "Left-side swing must reach full 42-deg diagonal tilt.");
            Assert.Greater(rightMaxCubeY - rightMinCubeY, 1.60f, "Right-side 42-deg diagonal swing must produce >= 1.6m vertical travel.");
            Assert.Greater(leftMaxCubeY - leftMinCubeY, 1.60f, "Left-side 42-deg diagonal swing must produce >= 1.6m vertical travel.");
            Assert.Greater(rightReleasePos.y, 2.60f, "Right-side low-to-high diagonal throw must release visibly elevated above catch (1.5m).");
            Assert.Greater(leftReleasePos.y, 2.60f, "Left-side low-to-high diagonal throw must release visibly elevated above catch (1.5m).");

            // 4. Mirror-symmetric release positions, continuous high speed, and momentum handoff into recovery
            Assert.AreEqual(0f, rightReleasePos.x + leftReleasePos.x, 0.15f, "Release X positions must mirror symmetrically across sides.");
            Assert.Greater(rightReleasePos.x, 2.0f, "Right-side CCW 540-deg throw must release well to the +X side after drifting right.");
            Assert.Less(leftReleasePos.x, -2.0f, "Left-side CW 540-deg throw must release well to the -X side after drifting left.");
            Assert.Greater(rightMinSpeed, 18f, "Right-side projectile must preserve continuous speed throughout catch and spin.");
            Assert.Greater(leftMinSpeed, 18f, "Left-side projectile must preserve continuous speed throughout catch and spin.");
            Assert.IsTrue(rightHitShooter, "Right-side counter throw must slam the giant cube back into the drone.");
            Assert.IsTrue(leftHitShooter, "Left-side counter throw must slam the giant cube back into the drone.");
            Assert.GreaterOrEqual(rightExitAirVel.x, 0f);
            Assert.LessOrEqual(leftExitAirVel.x, 0f);
        }

        [Test]
        public void PerfectCounterattack_AllFourWasdDirections_CarryBodyMomentumAndDiagonalSwing()
        {
            Vector3[] wasdDirs = { Vector3.forward, Vector3.back, Vector3.right, Vector3.left };
            float[] minExpectedProj = { 2.8f, 6.0f, 5.0f, 5.0f };

            for (int d = 0; d < wasdDirs.Length; d++)
            {
                Vector3 dir = wasdDirs[d];
                bool expectMirror = dir.x < -0.25f;
                RunLargeProjectileSideVerification(
                    dir,
                    expectedMirror: expectMirror,
                    out _, out _,
                    out Vector3 endPos,
                    out _, out _,
                    out float minCubeY,
                    out float maxCubeY,
                    out float peakTilt,
                    out Vector3 releasePos,
                    out float minSpeed,
                    out _, out _,
                    out bool hitShooter);

                Vector3 netHoriz = new(endPos.x, 0f, endPos.z);
                float alongChosen = Vector3.Dot(netHoriz, dir);
                Assert.Greater(alongChosen, minExpectedProj[d],
                    $"WASD direction {dir} must carry Niko's entire body strongly in that direction (got {alongChosen:F2}m).");
                Assert.Greater(peakTilt, 40f, $"WASD direction {dir} must execute the 42-deg diagonal swing.");
                Assert.Greater(maxCubeY - minCubeY, 1.60f, $"WASD direction {dir} must trace a bold diagonal vertical arc.");
                Assert.Greater(releasePos.y, 2.60f, $"WASD direction {dir} must finish elevated above catch height.");
                Assert.Greater(minSpeed, 18f, $"WASD direction {dir} must keep continuous projectile speed throughout.");
                Assert.IsTrue(hitShooter, $"WASD direction {dir} must cleanly launch the cube back into the drone.");
            }
        }

        private static void RunLargeProjectileSideVerification(
            Vector3 sideInput,
            bool expectedMirror,
            out float nikoCatchX,
            out float nikoCatchZ,
            out Vector3 nikoEndPos,
            out float minSpinAngleDeg,
            out float maxSpinAngleDeg,
            out float minSpinCubeY,
            out float maxSpinCubeY,
            out float peakDiagonalTiltDeg,
            out Vector3 releaseWorldPos,
            out float minObservedSpeed,
            out float observedOrbitR,
            out Vector3 exitAirVel,
            out bool hitShooter)
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip counterClip = new() { name = "Niko_PerfectCounterThrow" };
            GameObject playerGo = new("LargeCubePlayer");
            GameObject droneGo = new("LargeCubeDrone");
            GameObject cubeGo = new("LargeCubeMissile");
            try
            {
                counterClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.50f, 0.9833f, 0.50f));
                lib.perfectCounterThrow = counterClip;
                lib.perfectCounterThrowMirror = counterClip;
                lib.perfectCounterThrowLastFrame = 59;
                lib.perfectCounterThrowCatchFrame = 8;
                lib.perfectCounterThrowReleaseFrame = 36;
                lib.perfectCounterThrowCancelFrame = 50;

                CharacterLocomotionState state = new() { Airborne = true };
                PoseInertiaBridge inertia = new();
                CharacterStrideClock stride = new(inertia, state, lib);
                MoveDirectionClassifier dir = new(state, cfg, inertia);
                MoveStopController stop = new(state, cfg, lib, inertia, stride);
                MoveTurn180Controller turn = new(state, cfg, lib, inertia, stride, dir);
                MoveLandingController land = new(state, cfg, lib, inertia, stride);
                ProjectileCounterController counter = new(state, cfg, lib, inertia, stop, turn, land);

                playerGo.transform.position = new Vector3(0f, 1.2f, 0f);
                droneGo.transform.position = new Vector3(0f, 0f, 18f);

                EtherealStar.DevGym.TestCubeMissile missile = cubeGo.AddComponent<EtherealStar.DevGym.TestCubeMissile>();
                missile.Launch(
                    owner: droneGo.transform,
                    targetPlayer: playerGo.transform,
                    targetHitboxes: null,
                    impulse: null,
                    launchOrigin: new Vector3(0f, 1.5f, 6.0f),
                    launchDirection: Vector3.back,
                    launchSpeed: 38f,
                    launchHomingDegPerSec: 0f,
                    launchHitRadius: 1.05f,
                    launchNearMissRadius: 2.65f,
                    launchMaxLifetime: 4.5f,
                    launchWorldLayers: 0,
                    visualScale: 2.15f);

                bool hit = false;
                Vector3 relPos = Vector3.zero;
                counter.OnCounterThrowReleased += (p, _) => relPos = p;
                FakeCounterThreat threat = new() { OnHit = _ => hit = true };
                CounterProjectileInfo info = new()
                {
                    AttackId = expectedMirror ? 92 : 91,
                    Projectile = missile,
                    ShooterTransform = droneGo.transform,
                    ShooterAimPoint = new Vector3(0f, 2.0f, 18f),
                    ProjectileWorldPos = missile.WorldPosition,
                    ProjectileSurfaceRadius = missile.SurfaceRadius,
                    ReturnSpeed = 55.1f,
                    WindowProgress01 = 0.65f,
                };

                Assert.IsTrue(counter.TryStart(null, playerGo.transform, threat, info, sideInput));
                Assert.AreEqual(expectedMirror, state.CounterMirror);
                observedOrbitR = counter.ActiveOrbitRadius;

                nikoCatchX = 0f;
                nikoCatchZ = 0f;
                minSpinAngleDeg = 0f;
                maxSpinAngleDeg = 0f;
                minSpinCubeY = float.PositiveInfinity;
                maxSpinCubeY = float.NegativeInfinity;
                peakDiagonalTiltDeg = 0f;
                minObservedSpeed = float.PositiveInfinity;
                Vector3 prevCubePos = missile.WorldPosition;
                bool capturedCatch = false;
                const float dt = 1f / 60f;

                bool stillCountering = true;
                for (int i = 0; i < 180 && stillCountering; i++)
                {
                    stillCountering = counter.Step(
                        null,
                        playerGo.transform,
                        dt,
                        Vector3.zero,
                        hasLockTarget: false,
                        _ => 0f,
                        delta => playerGo.transform.position += delta,
                        y => { Vector3 p = playerGo.transform.position; p.y = y; playerGo.transform.position = p; });
                    counter.ApplyPostPose(null, playerGo.transform, null, dt);

                    if (counter.IsReleaseWindowOpen && state.CounterReleaseWindowProgress01 >= 0.90f)
                    {
                        Assert.IsTrue(counter.TryTriggerTimedRelease(null, playerGo.transform));
                    }

                    if (!state.CounterCaught)
                    {
                        Assert.Less(Mathf.Abs(missile.WorldPosition.x), 0.005f,
                            "Giant cube must fly 100% straight along x==0 before side contact.");
                        Assert.AreEqual(38f, missile.Velocity.magnitude, 0.2f,
                            "Giant cube must keep 100% real 38 m/s flight speed before contact.");
                    }
                    else
                    {
                        if (!capturedCatch)
                        {
                            capturedCatch = true;
                            nikoCatchX = playerGo.transform.position.x;
                            nikoCatchZ = playerGo.transform.position.z;
                        }

                        if (!state.CounterReleased)
                        {
                            minSpinAngleDeg = Mathf.Min(minSpinAngleDeg, counter.LastSpinAngleDeg);
                            maxSpinAngleDeg = Mathf.Max(maxSpinAngleDeg, counter.LastSpinAngleDeg);
                            minSpinCubeY = Mathf.Min(minSpinCubeY, missile.WorldPosition.y);
                            maxSpinCubeY = Mathf.Max(maxSpinCubeY, missile.WorldPosition.y);
                            peakDiagonalTiltDeg = Mathf.Max(peakDiagonalTiltDeg, counter.LastDiagonalTiltDeg);
                            minObservedSpeed = Mathf.Min(minObservedSpeed, missile.Velocity.magnitude);

                            float stepDist = Vector3.Distance(missile.WorldPosition, prevCubePos);
                            Assert.Less(stepDist, 1.50f, "Giant cube must never teleport/snap between frames during spin.");

                            float gripToCube = Vector3.Distance(counter.LastGripContactPoint, missile.WorldPosition);
                            Assert.AreEqual(missile.SurfaceRadius + ProjectileCounterController.PalmSurfaceMargin, gripToCube, 0.25f,
                                "Explicit grip anchor must remain consistently seated on the giant cube's side wall.");
                        }
                    }

                    prevCubePos = missile.WorldPosition;
                    if (missile.IsActive)
                    {
                        missile.Step(dt);
                    }
                }

                Assert.IsTrue(capturedCatch, "Must reach physical side contact.");
                for (int i = 0; i < 80 && missile.IsActive; i++)
                {
                    missile.Step(dt);
                }

                nikoEndPos = playerGo.transform.position;
                exitAirVel = state.AirVel;
                releaseWorldPos = relPos;
                hitShooter = hit;
            }
            finally
            {
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(droneGo);
                Object.DestroyImmediate(cubeGo);
                Object.DestroyImmediate(counterClip);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void HighFallLanding_TiersAndRollSelection_PreservesNormalAndMedium_ReplacesHardWithDirectionalRoll()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip rollClip = new() { name = "MockRoll" };
            AnimationClip hardClip = new() { name = "MockHardLand" };
            AnimationClip medClip = new() { name = "MockMediumLand" };
            AnimationClip jogClip = new() { name = "MockJog" };
            GameObject rootGo = new("HighFallTierRoot");
            try
            {
                rollClip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 1.1667f, 0f));
                hardClip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 1.2333f, 0f));
                medClip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 0.70f, 0f));
                jogClip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 0.65f, 0f));

                lib.roll = rollClip;
                lib.hardLand = hardClip;
                lib.mediumLand = medClip;
                lib.jog = jogClip;

                // 1. Normal fall: returns false (handled by normal cushion path)
                CharacterLocomotionState state = new() { Falling = true, Airborne = true, AirVel = new Vector3(4f, 0f, 0f) };
                PoseInertiaBridge inertia = new();
                CharacterStrideClock clock = new(inertia, state, lib);
                MoveLandingController landing = new(state, cfg, lib, inertia, clock);

                bool normalStarted = landing.TryStartImpact(
                    null, rootGo.transform, null, null,
                    impactVy: 8.0f, netDrop: 0.9f, fallDist: 1.4f,
                    moveDir: Vector3.forward, entrySpeed: 4f, fromGait: 0, mirror: false, liveInput: Vector3.forward);
                Assert.IsFalse(normalStarted, "Normal fall must preserve standard cushion landing.");
                Assert.AreEqual(LandingTier.Normal, state.LandingTier);
                Assert.IsFalse(state.HardLanding);
                Assert.IsFalse(state.MediumLanding);

                // 2. Medium fall: triggers MediumLanding, NOT HardRoll
                state = new CharacterLocomotionState { Falling = true, Airborne = true, AirVel = new Vector3(0f, 0f, 5f) };
                clock = new CharacterStrideClock(inertia, state, lib);
                landing = new MoveLandingController(state, cfg, lib, inertia, clock);
                bool medStarted = landing.TryStartImpact(
                    null, rootGo.transform, null, null,
                    impactVy: 10.5f, netDrop: 1.8f, fallDist: 2.0f,
                    moveDir: Vector3.forward, entrySpeed: 5f, fromGait: 1, mirror: false, liveInput: Vector3.forward);
                Assert.IsTrue(medStarted, "Medium fall must still trigger MediumLanding.");
                Assert.AreEqual(LandingTier.Medium, state.LandingTier);
                Assert.IsTrue(state.MediumLanding);
                Assert.IsFalse(state.HardLanding);
                Assert.IsFalse(state.HardLandIsRoll);

                // 3. Hard fall with Roll clip available: triggers directional high-fall roll instead of stationary HardLand
                state = new CharacterLocomotionState { Falling = true, Airborne = true, AirVel = new Vector3(6f, 0f, 0f) };
                clock = new CharacterStrideClock(inertia, state, lib);
                landing = new MoveLandingController(state, cfg, lib, inertia, clock);
                bool hardRollStarted = landing.TryStartImpact(
                    null, rootGo.transform, null, null,
                    impactVy: 14.5f, netDrop: 3.2f, fallDist: 3.4f,
                    moveDir: Vector3.right, entrySpeed: 6f, fromGait: 1, mirror: false, liveInput: Vector3.zero);
                Assert.IsTrue(hardRollStarted, "High fall must trigger impact controller.");
                Assert.AreEqual(LandingTier.Hard, state.LandingTier);
                Assert.IsTrue(state.HardLanding);
                Assert.IsTrue(state.HardLandIsRoll, "High fall must select directional roll instead of stationary HardLand when Roll clip exists.");
                Assert.GreaterOrEqual(state.HardLandRollDist, cfg.hardFallRollMinDist);

                // 4. Hard fall fallback when Roll clip is missing: falls back cleanly to stationary HardLand
                lib.roll = null;
                state = new CharacterLocomotionState { Falling = true, Airborne = true, AirVel = new Vector3(6f, 0f, 0f) };
                clock = new CharacterStrideClock(inertia, state, lib);
                landing = new MoveLandingController(state, cfg, lib, inertia, clock);
                bool fallbackStarted = landing.TryStartImpact(
                    null, rootGo.transform, null, null,
                    impactVy: 14.5f, netDrop: 3.2f, fallDist: 3.4f,
                    moveDir: Vector3.right, entrySpeed: 6f, fromGait: 1, mirror: false, liveInput: Vector3.zero);
                Assert.IsTrue(fallbackStarted);
                Assert.IsTrue(state.HardLanding);
                Assert.IsFalse(state.HardLandIsRoll, "Without Roll clip, Hard fall should fall back to stationary HardLand.");
                Vector3 fallbackDelta = landing.StepHorizontalDelta(null, 1f / 60f, Vector3.zero, out _);
                Assert.AreEqual(0f, fallbackDelta.magnitude, 1e-4f, "Stationary HardLand fallback should not translate.");
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(rollClip);
                Object.DestroyImmediate(hardClip);
                Object.DestroyImmediate(medClip);
                Object.DestroyImmediate(jogClip);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void HighFallLanding_DirectionalRoll_CarriesMomentumAndMovementDirectionIntoRecovery()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip rollClip = new() { name = "MockRoll" };
            AnimationClip jogClip = new() { name = "MockJog" };
            AnimationClip runClip = new() { name = "MockRun" };
            GameObject rootGo = new("HighFallRollRoot");
            try
            {
                rollClip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 1.1667f, 0f));
                jogClip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 0.65f, 0f));
                runClip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 0.55f, 0f));
                lib.roll = rollClip;
                lib.jog = jogClip;
                lib.run = runClip;

                const float dt = 1f / 60f;

                Vector3 SimulateRoll(Vector3 airVel, Vector3 liveInput, Vector3 moveDir, float entrySpeed, float impactVy, out CharacterLocomotionState outState, bool holdInputThroughCancel = false)
                {
                    rootGo.transform.position = Vector3.zero;
                    rootGo.transform.rotation = Quaternion.identity;
                    outState = new CharacterLocomotionState
                    {
                        Falling = true,
                        Airborne = true,
                        AirVel = airVel,
                        MoveDir = moveDir,
                        YawRad = 0f,
                        ShiftHeld = holdInputThroughCancel,
                    };
                    PoseInertiaBridge inertia = new();
                    CharacterStrideClock clock = new(inertia, outState, lib);
                    MoveLandingController landing = new(outState, cfg, lib, inertia, clock);

                    bool started = landing.TryStartImpact(
                        null, rootGo.transform, null, null,
                        impactVy: impactVy, netDrop: 4.5f, fallDist: 4.8f,
                        moveDir: moveDir, entrySpeed: entrySpeed, fromGait: 1, mirror: false, liveInput: liveInput);
                    Assert.IsTrue(started);
                    Assert.IsTrue(outState.HardLandIsRoll);

                    Vector3 totalDelta = Vector3.zero;
                    Vector3 stepInput = holdInputThroughCancel ? liveInput : Vector3.zero;
                    for (int i = 0; i < 120 && landing.IsActive; i++)
                    {
                        Vector3 d = landing.StepHorizontalDelta(null, dt, stepInput, out _);
                        totalDelta += d;
                        rootGo.transform.position += d;
                    }
                    return totalDelta;
                }

                // Case A: High fall with Eastward AirVel (+X) and neutral input rolls East and travels >= 3.0m
                Vector3 eastTravel = SimulateRoll(new Vector3(8.0f, 0f, 0f), Vector3.zero, Vector3.forward, 8.0f, 15.0f, out CharacterLocomotionState eastState);
                Assert.Greater(eastTravel.x, 3.0f, "Eastward high-fall momentum must carry Niko well over 3m East.");
                Assert.AreEqual(0f, eastTravel.z, 0.05f, "Pure Eastward momentum roll must not drift laterally.");
                Assert.AreEqual(90f, Mathf.DeltaAngle(0f, eastState.YawRad * Mathf.Rad2Deg), 1.0f, "Root yaw must align with Eastward roll direction.");
                Assert.IsFalse(eastState.HardLanding, "High-fall roll must complete cleanly.");
                Assert.IsFalse(eastState.HardLandIsRoll);

                // Case B: Diagonal South-West AirVel carries Niko strictly SW
                Vector3 swDir = new Vector3(-1f, 0f, -1f).normalized;
                Vector3 swTravel = SimulateRoll(swDir * 7.5f, Vector3.zero, Vector3.forward, 7.5f, 14.5f, out _);
                Assert.Greater(swTravel.magnitude, 3.0f, "SW momentum roll must translate cleanly along diagonal.");
                Assert.Greater(Vector3.Dot(swTravel.normalized, swDir), 0.99f, "SW roll displacement must match airborne travel direction.");

                // Case C: Vertical drop (AirVel = 0) with live West input rolls West
                Vector3 westTravel = SimulateRoll(Vector3.zero, Vector3.left, Vector3.forward, 0f, 14.0f, out CharacterLocomotionState westState);
                Assert.Less(westTravel.x, -cfg.hardFallRollMinDist + 0.05f, "Vertical drop with West input must roll West.");
                Assert.AreEqual(0f, westTravel.z, 0.05f);
                Assert.AreEqual(-90f, Mathf.DeltaAngle(0f, westState.YawRad * Mathf.Rad2Deg), 1.0f);

                // Case D: Faster momentum carries further than low-speed vertical drop
                Assert.Greater(eastTravel.magnitude, westTravel.magnitude + 0.4f,
                    "Higher horizontal fall momentum must produce longer roll carry distance than vertical drop.");

                // Case E: Holding directional input through stand-up blends smoothly and cancels into run/jog with carried speed
                Vector3 blendedTravel = SimulateRoll(new Vector3(0f, 0f, 7.0f), Vector3.right, Vector3.forward, 7.0f, 14.5f, out CharacterLocomotionState cancelState, holdInputThroughCancel: true);
                Assert.Greater(blendedTravel.z, 1.5f, "Forward momentum must still dominate initial roll carry.");
                Assert.Greater(blendedTravel.x, 0.6f, "Live right steering input must blend naturally into roll + stand-up.");
                Assert.IsFalse(cancelState.HardLanding, "Holding input must cancel roll cleanly during stand-up recovery.");
                Assert.GreaterOrEqual(cancelState.SpeedMeter, cfg.jogSpeed * 0.90f, "Roll recovery must preserve running speed instead of dead-stopping.");
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(rollClip);
                Object.DestroyImmediate(jogClip);
                Object.DestroyImmediate(runClip);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void PerfectCounterattack_TimedMouseClick_AcceptsOnlyInsideWindow_AndRejectsEarlyClicks()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip counterClip = new() { name = "Niko_PerfectCounterThrow" };
            AnimationClip slipClip = new() { name = "Niko_PerfectCounterSlip" };
            GameObject playerGo = new("TimedReleasePlayer");
            GameObject droneGo = new("TimedReleaseDrone");
            GameObject cubeGo = new("TimedReleaseCube");
            try
            {
                counterClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.50f, 0.9833f, 0.50f));
                slipClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.55f, 0.6500f, 0.55f));
                lib.perfectCounterThrow = counterClip;
                lib.perfectCounterThrowMirror = counterClip;
                lib.perfectCounterSlip = slipClip;
                lib.perfectCounterSlipMirror = slipClip;

                CharacterLocomotionState state = new() { Airborne = true };
                PoseInertiaBridge inertia = new();
                CharacterStrideClock stride = new(inertia, state, lib);
                MoveDirectionClassifier dir = new(state, cfg, inertia);
                MoveStopController stop = new(state, cfg, lib, inertia, stride);
                MoveTurn180Controller turn = new(state, cfg, lib, inertia, stride, dir);
                MoveLandingController land = new(state, cfg, lib, inertia, stride);
                ProjectileCounterController counter = new(state, cfg, lib, inertia, stop, turn, land);

                playerGo.transform.position = new Vector3(0f, 1.8f, 0f);
                droneGo.transform.position = new Vector3(0f, 0f, 18f);

                EtherealStar.DevGym.TestCubeMissile missile = cubeGo.AddComponent<EtherealStar.DevGym.TestCubeMissile>();
                missile.Launch(droneGo.transform, playerGo.transform, null, null,
                    new Vector3(0f, 1.8f, 6.0f), Vector3.back, 38f, 0f, 1.05f, 2.65f, 4.5f, 0, 2.15f);

                bool hitShooter = false;
                FakeCounterThreat threat = new() { OnHit = _ => hitShooter = true };
                CounterProjectileInfo info = new()
                {
                    AttackId = 301,
                    Projectile = missile,
                    ShooterTransform = droneGo.transform,
                    ShooterAimPoint = new Vector3(0f, 2.0f, 18f),
                    ProjectileWorldPos = missile.WorldPosition,
                    ProjectileSurfaceRadius = missile.SurfaceRadius,
                    ReturnSpeed = 55f,
                    WindowProgress01 = 0.6f,
                };

                Assert.IsTrue(counter.TryStart(null, playerGo.transform, threat, info, Vector3.right));

                // Early click during Stage 0 intercept must be strictly ignored
                Assert.IsFalse(counter.TryTriggerTimedRelease(null, playerGo.transform),
                    "Early click during intercept must NOT release or queue a throw.");

                const float dt = 1f / 60f;
                bool testedEarlySpinClick = false;
                bool clickedInWindow = false;
                for (int i = 0; i < 120 && state.CounterAttacking; i++)
                {
                    counter.Step(null, playerGo.transform, dt, Vector3.zero, false, _ => 0f,
                        d => playerGo.transform.position += d,
                        y => { Vector3 p = playerGo.transform.position; p.y = y; playerGo.transform.position = p; });
                    if (missile.IsActive) missile.Step(dt);

                    // Early click during initial spin acceleration (u < counterReleaseWindowStart) must be strictly ignored
                    if (counter.IsSpinning && !counter.IsReleaseWindowOpen && counter.LiveSpinProgress01 > 0.08f && counter.LiveSpinProgress01 < cfg.counterReleaseWindowStart && !testedEarlySpinClick)
                    {
                        testedEarlySpinClick = true;
                        Assert.IsFalse(counter.TryTriggerTimedRelease(null, playerGo.transform),
                            "Early click before release window opens must be strictly rejected.");
                        Assert.IsFalse(state.CounterReleased, "Early click must NOT trigger release.");
                    }

                    // Click cleanly inside the release window -> immediate directional throw toward shooter!
                    if (counter.IsReleaseWindowOpen && state.CounterReleaseWindowProgress01 >= 0.40f && !clickedInWindow)
                    {
                        clickedInWindow = true;
                        Assert.IsTrue(counter.TryTriggerTimedRelease(null, playerGo.transform),
                            "Click inside active release window must immediately trigger throw.");
                        Assert.IsTrue(state.CounterReleased);
                        Assert.IsFalse(state.CounterSlipped);
                        Assert.IsTrue(missile.IsCounterReturned, "Timed click must launch projectile back toward shooter.");
                        Assert.IsTrue(state.CounterLandingPending, "Release must arm independent Beat 2 landing roll recovery.");
                        break;
                    }
                }

                Assert.IsTrue(testedEarlySpinClick, "Test must verify early spin click rejection.");
                Assert.IsTrue(clickedInWindow, "Test must reach and click inside active release window.");

                for (int i = 0; i < 80 && missile.IsActive; i++) missile.Step(dt);
                Assert.IsTrue(hitShooter, "Timed release must slam projectile into the shooter.");
            }
            finally
            {
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(droneGo);
                Object.DestroyImmediate(cubeGo);
                Object.DestroyImmediate(counterClip);
                Object.DestroyImmediate(slipClip);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void PerfectCounterattack_MissedReleaseWindow_SlipsUnpredictably_AndRejectsLateClicks()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip counterClip = new() { name = "Niko_PerfectCounterThrow" };
            AnimationClip slipClip = new() { name = "Niko_PerfectCounterSlip" };
            GameObject playerGo = new("SlipPlayer");
            GameObject droneGo = new("SlipDrone");
            GameObject cubeA = new("SlipCubeA");
            GameObject cubeB = new("SlipCubeB");
            try
            {
                counterClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.50f, 0.9833f, 0.50f));
                slipClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.55f, 0.6500f, 0.55f));
                lib.perfectCounterThrow = counterClip;
                lib.perfectCounterThrowMirror = counterClip;
                lib.perfectCounterSlip = slipClip;
                lib.perfectCounterSlipMirror = slipClip;

                Vector3 RunMissedCounter(GameObject cubeObj, Vector3 sideInput, float[] rngSeq, out bool hitShooter, out bool testedLateClick, out CharacterLocomotionState outState)
                {
                    playerGo.transform.position = new Vector3(0f, 2.0f, 0f);
                    droneGo.transform.position = new Vector3(0f, 0f, 18f);
                    outState = new CharacterLocomotionState { Airborne = true };
                    PoseInertiaBridge inertia = new();
                    CharacterStrideClock stride = new(inertia, outState, lib);
                    MoveDirectionClassifier dir = new(outState, cfg, inertia);
                    MoveStopController stop = new(outState, cfg, lib, inertia, stride);
                    MoveTurn180Controller turn = new(outState, cfg, lib, inertia, stride, dir);
                    MoveLandingController land = new(outState, cfg, lib, inertia, stride);
                    ProjectileCounterController counter = new(outState, cfg, lib, inertia, stop, turn, land);

                    int rngIdx = 0;
                    counter.Random01Provider = () => rngSeq[rngIdx++ % rngSeq.Length];

                    EtherealStar.DevGym.TestCubeMissile missile = cubeObj.AddComponent<EtherealStar.DevGym.TestCubeMissile>();
                    missile.Launch(droneGo.transform, playerGo.transform, null, null,
                        new Vector3(0f, 2.0f, 6.0f), Vector3.back, 38f, 0f, 1.05f, 2.65f, 4.5f, 0, 2.15f);

                    bool shooterHit = false;
                    Vector3 recordedSlipVel = Vector3.zero;
                    bool slipEventFired = false;
                    counter.OnCounterGripSlipped += (_, v) => { slipEventFired = true; recordedSlipVel = v; };
                    FakeCounterThreat threat = new() { OnHit = _ => shooterHit = true };
                    CounterProjectileInfo info = new()
                    {
                        AttackId = 401,
                        Projectile = missile,
                        ShooterTransform = droneGo.transform,
                        ShooterAimPoint = new Vector3(0f, 2.0f, 18f),
                        ProjectileWorldPos = missile.WorldPosition,
                        ProjectileSurfaceRadius = missile.SurfaceRadius,
                        ReturnSpeed = 55f,
                        WindowProgress01 = 0.6f,
                    };

                    Assert.IsTrue(counter.TryStart(null, playerGo.transform, threat, info, sideInput));

                    const float dt = 1f / 60f;
                    testedLateClick = false;
                    for (int i = 0; i < 150 && !outState.CounterSlipped; i++)
                    {
                        counter.Step(null, playerGo.transform, dt, Vector3.zero, false, _ => 0f,
                            d => playerGo.transform.position += d,
                            y => { Vector3 p = playerGo.transform.position; p.y = y; playerGo.transform.position = p; });
                        if (missile.IsActive) missile.Step(dt);

                        // Late click AFTER window closed (during over-spin strain) must be strictly ignored!
                        if (counter.IsSpinning && !counter.IsReleaseWindowOpen && counter.LiveSpinProgress01 > cfg.counterReleaseWindowEnd + 0.02f && !testedLateClick)
                        {
                            testedLateClick = true;
                            Assert.IsFalse(counter.TryTriggerTimedRelease(null, playerGo.transform),
                                "Late click after release window closes must NOT trigger a throw.");
                            Assert.IsFalse(outState.CounterReleased);
                        }
                    }

                    Assert.IsTrue(slipEventFired, "Missing the release window must trigger grip slip.");
                    Assert.IsTrue(outState.CounterSlipped, "State must record CounterSlipped.");
                    Assert.IsTrue(missile.IsCounterSlipped, "Projectile must enter slipped breakaway flight.");
                    Assert.IsFalse(missile.IsCounterReturned, "Slipped projectile must NOT home onto the shooter.");
                    Assert.IsTrue(outState.CounterLandingPending, "Grip slip must still arm independent Beat 2 landing roll window.");

                    for (int i = 0; i < 60 && missile.IsActive; i++) missile.Step(dt);
                    hitShooter = shooterHit;
                    return recordedSlipVel;
                }

                // Right-side miss vs Left-side miss with distinct RNG streams -> unpredictable non-homing scatter!
                Vector3 slipVelA = RunMissedCounter(cubeA, Vector3.right, new[] { 0.85f, 0.25f, 0.75f }, out bool hitA, out bool lateA, out CharacterLocomotionState stateA);
                Vector3 slipVelB = RunMissedCounter(cubeB, Vector3.left, new[] { 0.15f, 0.80f, 0.20f }, out bool hitB, out bool lateB, out CharacterLocomotionState stateB);

                Assert.IsTrue(lateA && lateB, "Both sides must reach post-window over-spin strain and reject late clicks.");
                Assert.IsFalse(hitA, "Slipped projectile A must not auto-hit the shooter.");
                Assert.IsFalse(hitB, "Slipped projectile B must not auto-hit the shooter.");
                Assert.IsFalse(stateA.CounterMirror);
                Assert.IsTrue(stateB.CounterMirror);

                Vector3 flatA = new Vector3(slipVelA.x, 0f, slipVelA.z).normalized;
                Vector3 flatB = new Vector3(slipVelB.x, 0f, slipVelB.z).normalized;
                Assert.GreaterOrEqual(Vector3.Angle(Vector3.forward, flatA), cfg.counterSlipMinScatterYawDeg - 0.5f,
                    "Slipped trajectory must scatter well away from shooter.");
                Assert.GreaterOrEqual(Vector3.Angle(Vector3.forward, flatB), cfg.counterSlipMinScatterYawDeg - 0.5f,
                    "Slipped trajectory must scatter well away from shooter.");
                Assert.Greater(Vector3.Angle(slipVelA.normalized, slipVelB.normalized), 25f,
                    "Different random draws must produce genuinely unpredictable distinct slip trajectories.");
            }
            finally
            {
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(droneGo);
                Object.DestroyImmediate(cubeA);
                Object.DestroyImmediate(cubeB);
                Object.DestroyImmediate(counterClip);
                Object.DestroyImmediate(slipClip);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void PerfectCounterattack_TimedLandingRoll_RequiresRollButtonInWindow_ElseHardLands_IndependentOfThrowOrSlip()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip rollClip = new() { name = "MockRoll" };
            AnimationClip hardClip = new() { name = "MockHardLand" };
            AnimationClip jogClip = new() { name = "MockJog" };
            GameObject rootGo = new("CounterLandingTestRoot");
            try
            {
                rollClip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 1.1667f, 0f));
                hardClip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 1.2333f, 0f));
                jogClip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 0.65f, 0f));
                lib.roll = rollClip;
                lib.hardLand = hardClip;
                lib.jog = jogClip;

                const float dt = 1f / 60f;

                // 1. Pre-touchdown early press rejected (while ascending / high above floor),
                //    then timely press inside pre-touchdown window arms directional roll carrying momentum!
                CharacterLocomotionState state1 = new()
                {
                    Airborne = true,
                    Falling = true,
                    VelY = 2.0f,
                    CounterLandingPending = true,
                    CounterLandingCarryVel = new Vector3(7.5f, 0f, 0f),
                    CounterLandingPeakY = 3.2f,
                };
                rootGo.transform.position = new Vector3(0f, 3.0f, 0f);
                PoseInertiaBridge inertia1 = new();
                CharacterStrideClock clock1 = new(inertia1, state1, lib);
                MoveLandingController land1 = new(state1, cfg, lib, inertia1, clock1);

                MoveLandingController.UpdateCounterLandingPreWindow(state1, cfg, rootGo.transform.position.y, 0f);
                Assert.IsFalse(state1.CounterLandingWindowOpen, "Window must NOT be open while still ascending high above floor.");
                Assert.IsFalse(land1.TryAcceptCounterLandingRollInput(null, rootGo.transform, null, null, Vector3.right),
                    "Early roll press high in the air must be strictly rejected.");

                // Simulate ballistic fall until descending into the pre-touchdown window
                bool armedInWindow = false;
                for (int i = 0; i < 90 && rootGo.transform.position.y > 0.02f; i++)
                {
                    float nextY = rootGo.transform.position.y + state1.VelY * dt - 0.5f * cfg.fallGravity * dt * dt;
                    state1.VelY -= cfg.fallGravity * dt;
                    if (nextY <= 0f)
                    {
                        rootGo.transform.position = new Vector3(rootGo.transform.position.x, 0f, rootGo.transform.position.z);
                        break;
                    }
                    rootGo.transform.position = new Vector3(rootGo.transform.position.x, nextY, rootGo.transform.position.z);
                    MoveLandingController.UpdateCounterLandingPreWindow(state1, cfg, nextY, 0f);
                    if (state1.CounterLandingWindowOpen && !armedInWindow)
                    {
                        armedInWindow = land1.TryAcceptCounterLandingRollInput(null, rootGo.transform, null, null, Vector3.zero);
                    }
                }
                Assert.IsTrue(armedInWindow, "Timely pre-touchdown roll press must arm the directional landing roll.");
                Assert.IsTrue(land1.StartCounterLanding(null, rootGo.transform, null, null, Mathf.Abs(state1.VelY), state1.CounterLandingCarryVel, Vector3.zero));
                Assert.IsTrue(state1.HardLanding && state1.HardLandIsRoll, "Armed pre-touchdown roll must trigger directional landing roll on impact.");

                Vector3 rollDisp = Vector3.zero;
                for (int i = 0; i < 120 && land1.IsActive; i++)
                {
                    rollDisp += land1.StepHorizontalDelta(null, dt, Vector3.zero, out _);
                }
                Assert.Greater(rollDisp.x, 3.0f, "Timed counter landing roll must carry Niko's remaining +X momentum into travel.");

                // 2. Post-touchdown impact grace press (ukemi right on impact <= counterLandRollPostWindowSec) converts HardLand -> Directional Roll!
                CharacterLocomotionState state2 = new()
                {
                    Airborne = true,
                    Falling = true,
                    CounterSlipped = true, // Independent of Beat 1 slip!
                    CounterLandingPending = true,
                    CounterLandingCarryVel = new Vector3(0f, 0f, -6.5f),
                    CounterLandingPeakY = 2.8f,
                };
                rootGo.transform.position = Vector3.zero;
                PoseInertiaBridge inertia2 = new();
                CharacterStrideClock clock2 = new(inertia2, state2, lib);
                MoveLandingController land2 = new(state2, cfg, lib, inertia2, clock2);

                Assert.IsTrue(land2.StartCounterLanding(null, rootGo.transform, null, null, 13.5f, state2.CounterLandingCarryVel, Vector3.zero));
                Assert.IsTrue(state2.HardLanding && !state2.HardLandIsRoll, "Without pre-press, touchdown starts stationary HardLand with brief grace.");
                Assert.IsTrue(state2.CounterLandingWindowOpen && state2.CounterLandingPostGraceT > 0f);
                land2.StepHorizontalDelta(null, 0.04f, Vector3.zero, out _); // still inside 0.12s grace
                Assert.IsTrue(land2.TryAcceptCounterLandingRollInput(null, rootGo.transform, null, null, Vector3.zero),
                    "Pressing Roll inside post-touchdown ukemi grace must convert HardLand into Directional Roll even after a grip slip!");
                Assert.IsTrue(state2.HardLanding && state2.HardLandIsRoll);
                Assert.Less(state2.HardLandRollDir.z, -0.95f, "Converted roll must carry the -Z counter momentum.");

                // 3. Missing BOTH pre-touchdown and post-touchdown grace -> locked into stationary HardLand; late press rejected!
                CharacterLocomotionState state3 = new()
                {
                    Airborne = true,
                    Falling = true,
                    CounterReleased = true,
                    CounterSlipped = false, // Even after a successful throw!
                    CounterLandingPending = true,
                    CounterLandingCarryVel = new Vector3(6.0f, 0f, 0f),
                    CounterLandingPeakY = 3.0f,
                };
                rootGo.transform.position = Vector3.zero;
                PoseInertiaBridge inertia3 = new();
                CharacterStrideClock clock3 = new(inertia3, state3, lib);
                MoveLandingController land3 = new(state3, cfg, lib, inertia3, clock3);

                Assert.IsTrue(land3.StartCounterLanding(null, rootGo.transform, null, null, 14.0f, state3.CounterLandingCarryVel, Vector3.zero));
                // Advance past the 0.18s post-impact grace without pressing Shift/Space/Roll
                for (int i = 0; i < 15; i++)
                {
                    Vector3 d = land3.StepHorizontalDelta(null, dt, Vector3.zero, out _);
                    Assert.AreEqual(0f, d.magnitude, 1e-4f, "Stationary HardLand must not roll horizontally.");
                }
                Assert.IsFalse(state3.CounterLandingPending, "Grace window must expire cleanly.");
                Assert.IsFalse(state3.CounterLandingWindowOpen);
                Assert.IsFalse(land3.TryAcceptCounterLandingRollInput(null, rootGo.transform, null, null, Vector3.right, "Shift"),
                    "Late Shift/Space/Roll press after grace expires must be strictly rejected.");
                Assert.IsTrue(state3.HardLanding && !state3.HardLandIsRoll, "Missed roll button must remain committed to Hard Landing animation.");
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(rollClip);
                Object.DestroyImmediate(hardClip);
                Object.DestroyImmediate(jogClip);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void PerfectCounterattack_LandingRollInputResolver_AcceptsFreshShiftSpaceOrRoll_NeverHeldWithoutPress()
        {
            Assert.IsTrue(
                CharacterLocomotionController.TryResolveCounterLandingRollTrigger(
                    shiftJustPressed: true, jumpPressed: false, rollPressed: false, customDodgeKeyPressed: false, out string srcShift),
                "Fresh Shift press must immediately trigger the timed counter landing roll.");
            Assert.AreEqual("Shift", srcShift);

            Assert.IsTrue(
                CharacterLocomotionController.TryResolveCounterLandingRollTrigger(
                    shiftJustPressed: false, jumpPressed: true, rollPressed: false, customDodgeKeyPressed: false, out string srcSpace),
                "Fresh Space press must immediately trigger the timed counter landing roll.");
            Assert.AreEqual("Space", srcSpace);

            Assert.IsTrue(
                CharacterLocomotionController.TryResolveCounterLandingRollTrigger(
                    shiftJustPressed: false, jumpPressed: false, rollPressed: true, customDodgeKeyPressed: false, out string srcRoll),
                "Dedicated Roll key (R / Gamepad East) must remain supported as an alias.");
            Assert.AreEqual("Roll", srcRoll);

            Assert.IsFalse(
                CharacterLocomotionController.TryResolveCounterLandingRollTrigger(
                    shiftJustPressed: false, jumpPressed: false, rollPressed: false, customDodgeKeyPressed: false, out string srcNone),
                "No fresh press (e.g. merely holding Shift from earlier) must NEVER auto-trigger the landing roll.");
            Assert.IsNull(srcNone);
        }

        [Test]
        public void PerfectCounterattack_UnlockedCursorAim_FliesStraightToCursorPoint_NeverAutoRedirectsToShooter()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip counterClip = new() { name = "Niko_PerfectCounterThrow" };
            GameObject playerGo = new("CursorAimPlayer");
            GameObject droneGo = new("CursorAimDrone");
            GameObject cubeGo = new("CursorAimCube");
            try
            {
                counterClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.50f, 0.9833f, 0.50f));
                lib.perfectCounterThrow = counterClip;
                lib.perfectCounterThrowMirror = counterClip;

                CharacterLocomotionState state = new() { Airborne = true };
                PoseInertiaBridge inertia = new();
                CharacterStrideClock stride = new(inertia, state, lib);
                MoveDirectionClassifier dir = new(state, cfg, inertia);
                MoveStopController stop = new(state, cfg, lib, inertia, stride);
                MoveTurn180Controller turn = new(state, cfg, lib, inertia, stride, dir);
                MoveLandingController land = new(state, cfg, lib, inertia, stride);
                ProjectileCounterController counter = new(state, cfg, lib, inertia, stop, turn, land);

                playerGo.transform.position = new Vector3(0f, 1.8f, 0f);
                droneGo.transform.position = new Vector3(0f, 0f, 18f);

                EtherealStar.DevGym.TestCubeMissile missile = cubeGo.AddComponent<EtherealStar.DevGym.TestCubeMissile>();
                missile.Launch(droneGo.transform, playerGo.transform, null, null,
                    new Vector3(0f, 1.8f, 6.0f), Vector3.back, 38f, 0f, 1.05f, 2.65f, 4.5f, 0, 2.15f);

                bool hitOriginalShooter = false;
                Vector3 releasePos = Vector3.zero;
                Vector3 releaseDir = Vector3.zero;
                counter.OnCounterThrowReleased += (p, d) => { releasePos = p; releaseDir = d; };
                FakeCounterThreat threat = new() { OnHit = _ => hitOriginalShooter = true };
                CounterProjectileInfo info = new()
                {
                    AttackId = 501,
                    Projectile = missile,
                    ShooterTransform = droneGo.transform,
                    ShooterAimPoint = new Vector3(0f, 2.0f, 18f),
                    ProjectileWorldPos = missile.WorldPosition,
                    ProjectileSurfaceRadius = missile.SurfaceRadius,
                    ReturnSpeed = 55f,
                    WindowProgress01 = 0.6f,
                };

                Assert.IsTrue(counter.TryStart(null, playerGo.transform, threat, info, Vector3.right));

                // Cursor aims far West & elevated (-18, 5.5, -8) — completely away from shooter at (0, 0, 18)!
                Vector3 cursorAimPoint = new(-18f, 5.5f, -8f);
                const float dt = 1f / 60f;
                bool released = false;
                for (int i = 0; i < 120 && !released; i++)
                {
                    counter.Step(null, playerGo.transform, dt, Vector3.zero, false, _ => 0f,
                        d => playerGo.transform.position += d,
                        y => { Vector3 p = playerGo.transform.position; p.y = y; playerGo.transform.position = p; });
                    if (missile.IsActive) missile.Step(dt);

                    if (counter.IsReleaseWindowOpen && state.CounterReleaseWindowProgress01 >= 0.50f)
                    {
                        released = counter.TryTriggerTimedRelease(
                            null, playerGo.transform, null, null, CounterThrowAim.FreeAim(cursorAimPoint));
                    }
                }

                Assert.IsTrue(released, "Timed click in release window must release toward cursor.");
                Vector3 expectedDir = (cursorAimPoint - releasePos).normalized;
                Assert.Less(Vector3.Angle(expectedDir, releaseDir), 0.5f,
                    "Unlocked counter throw must launch strictly toward the cursor world aim point.");
                Assert.Less(Vector3.Angle(expectedDir, missile.Velocity.normalized), 0.5f,
                    "Projectile velocity must match the cursor aim vector immediately at release.");

                // Step past the cursor point and verify ZERO homing toward the original shooter and NO mid-air detonation!
                Vector3 launchVelDir = missile.Velocity.normalized;
                bool stayedActivePastCursor = false;
                for (int i = 0; i < 45 && missile.IsActive; i++)
                {
                    missile.Step(dt);
                    Assert.Less(Vector3.Angle(launchVelDir, missile.Velocity.normalized), 0.1f,
                        "Unlocked free-aim projectile must fly strictly straight without auto-redirecting toward shooter.");
                    if (Vector3.Dot(missile.WorldPosition - cursorAimPoint, launchVelDir) > 1.0f)
                    {
                        stayedActivePastCursor = true;
                    }
                }

                Assert.IsTrue(stayedActivePastCursor, "Free-aim projectile must continue flying past an empty cursor point rather than exploding in mid-air.");
                Assert.IsFalse(hitOriginalShooter, "Unlocked cursor throw aimed away from shooter must NEVER hit the shooter.");
            }
            finally
            {
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(droneGo);
                Object.DestroyImmediate(cubeGo);
                Object.DestroyImmediate(counterClip);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void PerfectCounterattack_LockedTargetAim_PrioritizesLockedEnemyOverCursorAndOriginalShooter()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip counterClip = new() { name = "Niko_PerfectCounterThrow" };
            GameObject playerGo = new("LockAimPlayer");
            GameObject shooterGo = new("OriginalShooterDrone");
            GameObject lockedTargetGo = new("LockedOtherEnemy");
            GameObject cubeGo = new("LockAimCube");
            try
            {
                counterClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.50f, 0.9833f, 0.50f));
                lib.perfectCounterThrow = counterClip;
                lib.perfectCounterThrowMirror = counterClip;

                CharacterLocomotionState state = new() { Airborne = true, LockTargetActive = true };
                PoseInertiaBridge inertia = new();
                CharacterStrideClock stride = new(inertia, state, lib);
                MoveDirectionClassifier dir = new(state, cfg, inertia);
                MoveStopController stop = new(state, cfg, lib, inertia, stride);
                MoveTurn180Controller turn = new(state, cfg, lib, inertia, stride, dir);
                MoveLandingController land = new(state, cfg, lib, inertia, stride);
                ProjectileCounterController counter = new(state, cfg, lib, inertia, stop, turn, land);

                playerGo.transform.position = new Vector3(0f, 1.8f, 0f);
                shooterGo.transform.position = new Vector3(0f, 0f, 18f);
                lockedTargetGo.transform.position = new Vector3(-14f, 0f, 4f);
                Vector3 lockedFocus = new(-14f, 2.2f, 4f);

                EtherealStar.DevGym.TestCubeMissile missile = cubeGo.AddComponent<EtherealStar.DevGym.TestCubeMissile>();
                missile.Launch(shooterGo.transform, playerGo.transform, null, null,
                    new Vector3(0f, 1.8f, 6.0f), Vector3.back, 38f, 0f, 1.05f, 2.65f, 4.5f, 0, 2.15f);

                bool originalShooterNotified = false;
                bool lockedTargetHit = false;
                Vector3 hitPos = Vector3.zero;
                missile.OnCounterHitTarget += (_, p) => { lockedTargetHit = true; hitPos = p; };
                FakeCounterThreat threat = new() { OnHit = _ => originalShooterNotified = true };
                CounterProjectileInfo info = new()
                {
                    AttackId = 502,
                    Projectile = missile,
                    ShooterTransform = shooterGo.transform,
                    ShooterAimPoint = new Vector3(0f, 2.0f, 18f),
                    ProjectileWorldPos = missile.WorldPosition,
                    ProjectileSurfaceRadius = missile.SurfaceRadius,
                    ReturnSpeed = 55f,
                    WindowProgress01 = 0.6f,
                };

                Assert.IsTrue(counter.TryStart(null, playerGo.transform, threat, info, Vector3.right));

                const float dt = 1f / 60f;
                bool released = false;
                for (int i = 0; i < 120 && !released; i++)
                {
                    counter.Step(null, playerGo.transform, dt, Vector3.zero, true, _ => 0f,
                        d => playerGo.transform.position += d,
                        y => { Vector3 p = playerGo.transform.position; p.y = y; playerGo.transform.position = p; });
                    if (missile.IsActive) missile.Step(dt);

                    if (counter.IsReleaseWindowOpen && state.CounterReleaseWindowProgress01 >= 0.50f)
                    {
                        released = counter.TryTriggerTimedRelease(
                            null, playerGo.transform, null, null,
                            CounterThrowAim.Locked(lockedTargetGo.transform, lockedFocus));
                    }
                }

                Assert.IsTrue(released);
                for (int i = 0; i < 80 && missile.IsActive; i++) missile.Step(dt);

                Assert.IsTrue(lockedTargetHit, "Manual lock-on must prioritize and slam the projectile into the locked target.");
                Assert.Less(Vector3.Distance(hitPos, lockedFocus), 2.5f, "Impact must occur at the locked target's position.");
                Assert.IsFalse(originalShooterNotified, "Original shooter must not be notified when a different locked target was hit.");
            }
            finally
            {
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(shooterGo);
                Object.DestroyImmediate(lockedTargetGo);
                Object.DestroyImmediate(cubeGo);
                Object.DestroyImmediate(counterClip);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void OrthographicCursorAim_ResolveAimPointFromRay_HandlesDistancesElevationsAndDirectTargetHits()
        {
            GameObject camGo = new("OrthoAimCam");
            GameObject floorGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            GameObject cliffGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            GameObject enemyGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            try
            {
                Camera cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = 7.75f;
                cam.nearClipPlane = -40f;
                cam.farClipPlane = 160f;
                Vector3 anchor = new(0f, 1.2f, 0f);
                Vector3 camOffset = CameraOrbitMath.ComputeOrbitOffset(225f, CameraOrbitMath.DefaultPitchDegrees, 16f);
                camGo.transform.position = anchor + camOffset;
                camGo.transform.LookAt(anchor, Vector3.up);

                // Flat arena floor at y = 0, elevated cliff deck at y = 5.4, hovering targetable enemy at (4, 3.4, 8)
                floorGo.transform.position = new Vector3(0f, -0.5f, 0f);
                floorGo.transform.localScale = new Vector3(120f, 1f, 120f);
                cliffGo.transform.position = new Vector3(-8f, 2.7f, 8f);
                cliffGo.transform.localScale = new Vector3(10f, 5.4f, 10f);
                enemyGo.transform.position = new Vector3(4f, 3.4f, 8f);
                enemyGo.transform.localScale = Vector3.one * 2.0f;
                enemyGo.AddComponent<CameraTargetable>();
                Physics.SyncTransforms();

                RaycastHit[] buf = new RaycastHit[16];

                // 1. Direct ray aimed at the hovering targetable enemy resolves to the exact 3D enemy surface point
                Vector3 enemyScreen = cam.WorldToScreenPoint(enemyGo.transform.position);
                Assert.IsTrue(GameCameraController.ResolveAimPointFromRay(
                    cam.ScreenPointToRay(enemyScreen),
                    playerBaseY: 0f,
                    fallbackAimPlaneY: 2.5f,
                    ignoreRootA: null,
                    ignoreRootB: null,
                    raycastLayers: ~0,
                    hitBuffer: buf,
                    out Vector3 enemyAim));
                Assert.Less(Vector3.Distance(enemyAim, enemyGo.transform.position), 1.15f,
                    "Hovering cursor directly on an elevated enemy must resolve to that enemy's exact 3D position.");

                // 2. Ray aimed at the 5.4m elevated cliff top deck pitches UP above the cliff surface
                Vector3 cliffTopPt = new(-8f, 5.4f, 8f);
                Vector3 cliffScreen = cam.WorldToScreenPoint(cliffTopPt);
                Assert.IsTrue(GameCameraController.ResolveAimPointFromRay(
                    cam.ScreenPointToRay(cliffScreen),
                    playerBaseY: 0f,
                    fallbackAimPlaneY: 2.5f,
                    ignoreRootA: null,
                    ignoreRootB: null,
                    raycastLayers: ~0,
                    hitBuffer: buf,
                    out Vector3 cliffAim));
                Assert.Greater(cliffAim.y, 5.8f, "Aiming up onto a 5.4m cliff deck must elevate the aim point cleanly above the deck.");

                // 3. Ray aimed at same-level open ground (far away) stays level on fallbackAimPlaneY under the exact cursor pixel!
                Vector3 openPlanePt = new(14f, 2.5f, -6f);
                Vector3 openScreen = cam.WorldToScreenPoint(openPlanePt);
                Assert.IsTrue(GameCameraController.ResolveAimPointFromRay(
                    cam.ScreenPointToRay(openScreen),
                    playerBaseY: 0f,
                    fallbackAimPlaneY: 2.5f,
                    ignoreRootA: null,
                    ignoreRootB: null,
                    raycastLayers: ~0,
                    hitBuffer: buf,
                    out Vector3 openAim));
                Assert.AreEqual(2.5f, openAim.y, 0.02f, "Open same-level ground aim must keep level flight at release elevation.");
                Assert.Less(Vector3.Distance(openAim, openPlanePt), 0.10f, "Orthographic open-ground aim must match the exact screen cursor ray.");

                // 4. Aiming DOWN from the 5.4m cliff onto y=0 floor pitches down cleanly!
                Vector3 lowerFloorPt = new(12f, 0f, -8f);
                Vector3 lowerScreen = cam.WorldToScreenPoint(lowerFloorPt);
                Assert.IsTrue(GameCameraController.ResolveAimPointFromRay(
                    cam.ScreenPointToRay(lowerScreen),
                    playerBaseY: 5.4f,
                    fallbackAimPlaneY: 7.8f,
                    ignoreRootA: null,
                    ignoreRootB: null,
                    raycastLayers: ~0,
                    hitBuffer: buf,
                    out Vector3 lowerAim));
                Assert.Less(lowerAim.y, 1.5f, "Aiming down from an elevated cliff onto lower ground must pitch down cleanly.");
            }
            finally
            {
                Object.DestroyImmediate(camGo);
                Object.DestroyImmediate(floorGo);
                Object.DestroyImmediate(cliffGo);
                Object.DestroyImmediate(enemyGo);
            }
        }

        [Test]
        public void DirectionlessPerfectDodge_DirectionalInputTransitionsToSmoothRoll_WhileNoInputStaysUnchanged()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip duckClip = new() { name = "Niko_DodgeDuck" };
            AnimationClip duckAltClip = new() { name = "Niko_DodgeDuckAlt" };
            AnimationClip limboClip = new() { name = "Niko_DodgeLimbo" };
            AnimationClip rollClip = new() { name = "Niko_Roll" };
            AnimationClip jogClip = new() { name = "Niko_Jog" };
            AnimationClip runClip = new() { name = "Niko_Run" };
            GameObject rootGo = new("DirectionlessDodgeToRollRoot");
            try
            {
                duckClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.45f, 1.3000f, 0.45f));
                duckAltClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.44f, 1.3000f, 0.44f));
                limboClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.42f, 1.3000f, 0.42f));
                rollClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.40f, 1.1667f, 0.40f));
                jogClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.50f, 0.65f, 0.50f));
                runClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.50f, 0.55f, 0.50f));

                lib.dodgeDuck = duckClip;
                lib.dodgeDuckLastFrame = 78;
                lib.dodgeDuckCancelFrame = 10;
                lib.dodgeDuckAlt = duckAltClip;
                lib.dodgeDuckAltLastFrame = 78;
                lib.dodgeDuckAltCancelFrame = 10;
                lib.dodgeLimbo = limboClip;
                lib.dodgeLimboLastFrame = 78;
                lib.dodgeLimboCancelFrame = 10;
                lib.roll = rollClip;
                lib.jog = jogClip;
                lib.run = runClip;

                const float dt = 1f / 60f;
                Vector3 threatPos = new(0f, 1.6f, 4f);

                // Case 1: Directionless Perfect Dodge with NO subsequent directional input -> stays unchanged full dodge to idle
                {
                    CharacterLocomotionState state = new();
                    PoseInertiaBridge inertia = new();
                    CharacterStrideClock stride = new(inertia, state, lib);
                    MoveDirectionClassifier dir = new(state, cfg, inertia);
                    MoveStopController stop = new(state, cfg, lib, inertia, stride);
                    MoveTurn180Controller turn = new(state, cfg, lib, inertia, stride, dir);
                    MoveLandingController land = new(state, cfg, lib, inertia, stride);
                    MoveDodgeController dodge = new(state, cfg, lib, inertia, stop, turn, land, stride);

                    rootGo.transform.position = Vector3.zero;
                    rootGo.transform.rotation = Quaternion.identity;
                    FakeDodgeThreat threat = new() { WindowOpen = true, AttackId = 601 };

                    Assert.IsTrue(dodge.Request(null, rootGo.transform, threatPos, Vector3.zero, hasLockTarget: false, threat, null, null));
                    Assert.IsTrue(MoveDodgeController.IsDirectionlessPerfectDodge(state.DodgeMode));
                    Assert.AreNotEqual(DodgeMode.PerfectLimbo, state.DodgeMode);

                    bool still = true;
                    int frames = 0;
                    for (int i = 0; i < 100 && still; i++)
                    {
                        dodge.StepHorizontalDelta(null, rootGo.transform, dt, Vector3.zero, out still);
                        if (still)
                        {
                            Assert.AreNotEqual(DodgeMode.DodgeRoll, state.DodgeMode,
                                "Directionless Perfect Dodge with no movement input must never switch to a roll.");
                        }
                        frames++;
                    }
                    Assert.IsFalse(still, "Uninterrupted directionless dodge must complete naturally.");
                    Assert.GreaterOrEqual(frames, 75, "Full 1.30s directionless dodge must play to completion without input.");
                    Assert.AreEqual(0f, state.SpeedMeter, 1e-4f, "No input must finish cleanly to idle.");
                }

                // Case 2: Directionless Perfect Dodge followed by directional WASD input (West, -90 deg) before dodge ends ->
                //         transitions smoothly into a directional roll with smooth yaw turn (no 1-frame snap), preserved
                //         i-frames & Dodge Drive, full travel along -X, then smooth recovery into Jog/Run!
                {
                    CharacterLocomotionState state = new() { ShiftHeld = true };
                    PoseInertiaBridge inertia = new();
                    CharacterStrideClock stride = new(inertia, state, lib);
                    MoveDirectionClassifier dir = new(state, cfg, inertia);
                    MoveStopController stop = new(state, cfg, lib, inertia, stride);
                    MoveTurn180Controller turn = new(state, cfg, lib, inertia, stride, dir);
                    MoveLandingController land = new(state, cfg, lib, inertia, stride);
                    MoveDodgeController dodge = new(state, cfg, lib, inertia, stop, turn, land, stride);

                    rootGo.transform.position = Vector3.zero;
                    rootGo.transform.rotation = Quaternion.identity;
                    FakeDodgeThreat threat = new() { WindowOpen = true, AttackId = 602 };

                    Assert.IsTrue(dodge.Request(null, rootGo.transform, threatPos, Vector3.zero, hasLockTarget: false, threat, null, null));
                    Assert.IsTrue(MoveDodgeController.IsDirectionlessPerfectDodge(state.DodgeMode));
                    float initialYawDeg = state.YawRad * Mathf.Rad2Deg;

                    // Step 6 frames (~0.10s) neutral during initial duck snap
                    for (int i = 0; i < 6; i++)
                    {
                        dodge.StepHorizontalDelta(null, rootGo.transform, dt, Vector3.zero, out bool stillInit);
                        Assert.IsTrue(stillInit);
                        Assert.IsTrue(MoveDodgeController.IsDirectionlessPerfectDodge(state.DodgeMode));
                    }

                    // Now player presses West (-X) while the directionless Perfect Dodge is still playing!
                    bool transitionedToRoll = false;
                    float maxSingleFrameYawStepDeg = 0f;
                    float prevYawDeg = state.YawRad * Mathf.Rad2Deg;
                    Vector3 totalRollTravel = Vector3.zero;
                    bool stillDodging = true;
                    bool sawInvulnDuringRoll = false;
                    bool sawInvulnDropBeforeExit = false;

                    for (int i = 0; i < 90 && stillDodging; i++)
                    {
                        Vector3 d = dodge.StepHorizontalDelta(null, rootGo.transform, dt, Vector3.left, out stillDodging);
                        rootGo.transform.position += d;

                        if (!transitionedToRoll && state.DodgeMode == DodgeMode.DodgeRoll)
                        {
                            transitionedToRoll = true;
                            Assert.IsTrue(stillDodging, "Directional input during directionless dodge must NOT exit to walking — must stay in DodgeRoll!");
                            Assert.IsTrue(dodge.IsRollFromPerfectDodge);
                            Assert.IsTrue(state.IsPerfectDodging, "Transition roll must preserve Perfect Dodge state.");
                            Assert.IsTrue(state.DodgeInvulnerable, "Transition roll must preserve remaining Perfect Dodge invulnerability.");
                            Assert.AreEqual(602, state.DodgeLastHitIndex, "Transition roll must preserve dodged attackId.");
                            Assert.IsTrue(state.HasPerfectDodgeFollowUp, "Transition roll must keep Dodge Drive open.");
                            Assert.AreEqual("dodge-to-roll", inertia.Kind, "Transition must use smooth S-curve dodge-to-roll PoseInertia blend.");
                            Assert.AreEqual(initialYawDeg, state.YawRad * Mathf.Rad2Deg, 1.0f,
                                "Transition frame must NOT snap root yaw by 90 degrees in a single frame.");
                        }

                        if (transitionedToRoll)
                        {
                            totalRollTravel += d;
                            if (state.DodgeInvulnerable) sawInvulnDuringRoll = true;
                            else sawInvulnDropBeforeExit = true;

                            float curYawDeg = state.YawRad * Mathf.Rad2Deg;
                            float yawStep = Mathf.Abs(Mathf.DeltaAngle(prevYawDeg, curYawDeg));
                            maxSingleFrameYawStepDeg = Mathf.Max(maxSingleFrameYawStepDeg, yawStep);
                            prevYawDeg = curYawDeg;
                        }
                    }

                    Assert.IsTrue(transitionedToRoll, "WASD input before directionless dodge finishes must transition into DodgeRoll.");
                    Assert.IsFalse(stillDodging, "Transition roll must finish cleanly into locomotion.");
                    Assert.Less(maxSingleFrameYawStepDeg, 22f, "Root yaw pivot into the directional roll must be smooth (no abrupt snap).");
                    Assert.AreEqual(-90f, Mathf.DeltaAngle(0f, state.YawRad * Mathf.Rad2Deg), 3.0f,
                        "Roll must complete facing the newly requested West (-X) movement direction.");
                    Assert.Less(totalRollTravel.x, -2.5f, "Roll must carry Niko cleanly along the newly requested -X direction.");
                    Assert.AreEqual(0f, totalRollTravel.z, 0.10f);
                    Assert.IsTrue(sawInvulnDuringRoll, "Preserved Perfect Dodge i-frames must remain active into the roll.");
                    Assert.IsTrue(sawInvulnDropBeforeExit, "Preserved i-frames must expire naturally before the roll ends.");
                    Assert.AreEqual(LocomotionGaitTier.Run, state.GaitTier, "Holding Shift on roll exit must smoothly recover into Run.");
                    Assert.GreaterOrEqual(state.SpeedMeter, cfg.jogSpeed * 1.10f, "Roll exit must preserve carried locomotion momentum.");
                    Assert.AreEqual("dodge-out", inertia.Kind, "Roll exit must blend smoothly into locomotion.");
                }
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(duckClip);
                Object.DestroyImmediate(duckAltClip);
                Object.DestroyImmediate(limboClip);
                Object.DestroyImmediate(rollClip);
                Object.DestroyImmediate(jogClip);
                Object.DestroyImmediate(runClip);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void DirectionalStepDodge_WhenEnabled_RoutesFourCardinalsWithSekiroCurveIFramesCancelsAndSprintExit()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip stepFwdClip = new() { name = "Niko_DodgeStepFwd" };
            AnimationClip stepFreeFwdClip = new() { name = "Niko_DodgeStepFreeFwd" };
            AnimationClip stepFwdDiagClip = new() { name = "Niko_DodgeStepFwdDiag" };
            AnimationClip stepFwdDiagMirrorClip = new() { name = "Niko_DodgeStepFwdDiagMirror" };
            AnimationClip stepBackClip = new() { name = "Niko_DodgeStepBack" };
            AnimationClip stepBackMirrorClip = new() { name = "Niko_DodgeStepBackMirror" };
            AnimationClip stepLeftClip = new() { name = "Niko_DodgeStepLeft" };
            AnimationClip stepRightClip = new() { name = "Niko_DodgeStepRight" };
            AnimationClip rollClip = new() { name = "Niko_Roll" };
            AnimationClip blockClip = new() { name = "Niko_BlockCenter" };
            AnimationClip skidClip = new() { name = "Niko_DodgeSkid" };
            AnimationClip macacoClip = new() { name = "Niko_DodgeMacaco" };
            AnimationClip runClip = new() { name = "Niko_Run" };
            AnimationClip jogClip = new() { name = "Niko_Jog" };
            GameObject rootGo = new("SekiroStepDodgeTestRoot");
            try
            {
                const float stepDur = 56f / 60f; // exact native 60fps 57-frame Sekiro-profile clip (0.93333s)
                stepFwdClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, stepDur, 0.5f));
                stepFreeFwdClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, stepDur, 0.5f));
                stepFwdDiagClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, stepDur, 0.5f));
                stepFwdDiagMirrorClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, stepDur, 0.5f));
                stepBackClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, stepDur, 0.5f));
                stepBackMirrorClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, stepDur, 0.5f));
                stepLeftClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, stepDur, 0.5f));
                stepRightClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, stepDur, 0.5f));
                rollClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.1667f, 0.5f));
                blockClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.5833f, 0.5f));
                skidClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.3000f, 0.5f));
                macacoClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.9167f, 0.5f));
                runClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.65f, 0.5f));
                jogClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.72f, 0.5f));

                // Front-loaded Sekiro-profile 6-point root curve (~78% by f24/43%, ~95% by f36/64%, 100% by f46/82%)
                Vector2[] fwdRoot = { new(0f, 0f), new(0.68f, 0f), new(1.36f, 0f), new(1.62f, 0f), new(1.717f, 0f), new(1.717f, 0f) };
                Vector2[] backRoot = { new(0f, 0f), new(-0.56f, 0f), new(-1.28f, 0f), new(-1.60f, 0f), new(-1.694f, 0f), new(-1.694f, 0f) };
                Vector2[] leftRoot = { new(0f, 0f), new(0f, -0.62f), new(0f, -1.26f), new(0f, -1.61f), new(0f, -1.717f), new(0f, -1.717f) };

                lib.dodgeStepFwd = stepFwdClip;
                lib.dodgeStepFwdLastFrame = 56;
                lib.dodgeStepFwdCancelFrame = 24;
                lib.dodgeStepFwdRoot = fwdRoot;
                lib.dodgeStepFreeFwd = stepFreeFwdClip;
                lib.dodgeStepFreeFwdLastFrame = 56;
                lib.dodgeStepFreeFwdCancelFrame = 24;
                lib.dodgeStepFreeFwdRoot = fwdRoot;
                lib.dodgeStepFwdDiag = stepFwdDiagClip;
                lib.dodgeStepFwdDiagMirror = stepFwdDiagMirrorClip;
                lib.dodgeStepFwdDiagLastFrame = 56;
                lib.dodgeStepFwdDiagCancelFrame = 24;
                lib.dodgeStepFwdDiagRoot = fwdRoot;
                lib.dodgeStepBack = stepBackClip;
                lib.dodgeStepBackMirror = stepBackMirrorClip;
                lib.dodgeStepBackLastFrame = 56;
                lib.dodgeStepBackCancelFrame = 24;
                lib.dodgeStepBackRoot = backRoot;
                lib.dodgeStepLeft = stepLeftClip;
                lib.dodgeStepRight = stepRightClip;
                lib.dodgeStepLeftLastFrame = 56;
                lib.dodgeStepLeftCancelFrame = 24;
                lib.dodgeStepLeftRoot = leftRoot;
                lib.roll = rollClip;
                lib.blockCenter = blockClip;
                lib.dodgeSkid = skidClip;
                lib.dodgeMacaco = macacoClip;
                lib.run = runClip;
                lib.jog = jogClip;

                Assert.IsTrue(cfg.useDirectionalStepDodge, "useDirectionalStepDodge must default to true.");
                Assert.AreEqual(0f, cfg.stepDodgeCooldown, 1e-5f, "Default stepDodgeCooldown must be 0 so chained steps at f36 never drop inputs.");

                CharacterLocomotionState state = new() { LockTargetActive = true, LockTargetPos = new Vector3(0f, 1.5f, 6f) };
                PoseInertiaBridge inertia = new();
                CharacterStrideClock clock = new(inertia, state, lib);
                MoveDirectionClassifier dir = new(state, cfg, inertia);
                MoveStopController stop = new(state, cfg, lib, inertia, clock);
                MoveTurn180Controller turn = new(state, cfg, lib, inertia, clock, dir);
                MoveLandingController land = new(state, cfg, lib, inertia, clock);
                MoveDodgeController dodge = new(state, cfg, lib, inertia, stop, turn, land, clock);

                FakeDodgeThreat threat = new() { WindowOpen = false, AttackId = 1 };
                Vector3 bossFocus = new(0f, 1.5f, 6f);

                // 1. Locked-on 4 cardinal inputs select matching clips, preserve target facing, front-loaded curve, i-frames & live lateral orbit
                (Vector3 input, DodgeStepDirection expectedDir, CharacterClipId expectedClip, float expectedDist, float expectedInvulnNorm)[] cases =
                {
                    (Vector3.forward, DodgeStepDirection.Forward, CharacterClipId.DodgeStepFwd, cfg.stepDodgeForwardDist, cfg.stepDodgeForwardInvulnNorm),
                    (Vector3.back,    DodgeStepDirection.Back,    CharacterClipId.DodgeStepBack, cfg.stepDodgeBackDist, cfg.stepDodgeSideBackInvulnNorm),
                    (Vector3.left,    DodgeStepDirection.Left,    CharacterClipId.DodgeStepLeft, cfg.stepDodgeSideDist, cfg.stepDodgeSideBackInvulnNorm),
                    (Vector3.right,   DodgeStepDirection.Right,   CharacterClipId.DodgeStepRight, cfg.stepDodgeSideDist, cfg.stepDodgeSideBackInvulnNorm),
                };

                foreach (var tc in cases)
                {
                    rootGo.transform.position = Vector3.zero;
                    state.DodgeStepCooldownT = 0f;
                    Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, tc.input, hasLockTarget: true, threat, null, null));
                    Assert.AreEqual(DodgeMode.DirectionalStep, state.DodgeMode);
                    Assert.AreEqual(tc.expectedDir, state.DodgeStepKind);
                    Assert.AreEqual(tc.expectedClip, dodge.ActiveClipId());
                    Assert.AreEqual(stepDur, state.DodgeDur, 1e-4f, "Step-dodge must play at native 60fps with zero playback speed multiplier.");
                    Assert.IsFalse(state.IsPerfectDodging);
                    Assert.IsFalse(state.HasPerfectDodgeFollowUp);
                    Assert.IsTrue(state.DodgeInvulnerable, "Evade i-frames must open on frame 0.");
                    Assert.AreEqual(0f, Mathf.DeltaAngle(0f, state.YawRad * Mathf.Rad2Deg), 1.5f,
                        "Locked-on directional step-dodge must start facing the locked target.");

                    float pathLen = 0f;
                    float distAt43Pct = 0f;
                    bool sawInvulnDrop = false;
                    bool parryLockedEarly = false;
                    bool parryOpenMid = false;
                    bool actionLockedMid = false;
                    bool actionOpenAt24 = false;
                    bool chainLockedBefore36 = false;
                    bool chainOpenAt36 = false;
                    bool still = true;
                    const float dt = 1f / 60f;
                    for (int f = 1; f <= 65 && still; f++)
                    {
                        float normBefore = Mathf.Clamp01(state.DodgeTimer / state.DodgeDur);
                        if (f == 6) parryLockedEarly = !dodge.CanCancelForParry();
                        if (f == 13)
                        {
                            parryOpenMid = dodge.CanCancelForParry();
                            actionLockedMid = !dodge.CanCancelRecovery();
                        }
                        if (f == 25)
                        {
                            actionOpenAt24 = dodge.CanCancelRecovery();
                            chainLockedBefore36 = !dodge.CanChainNextAction(DodgeMode.DirectionalStep, 0, nextIsPerfect: false);
                        }
                        if (f == 37) chainOpenAt36 = dodge.CanChainNextAction(DodgeMode.DirectionalStep, 0, nextIsPerfect: false);

                        Vector3 frameDelta = dodge.StepHorizontalDelta(null, rootGo.transform, dt, Vector3.zero, out still);
                        rootGo.transform.position += frameDelta;
                        pathLen += frameDelta.magnitude;

                        float normAfter = Mathf.Clamp01(state.DodgeTimer / state.DodgeDur);
                        if (normBefore < 0.43f && normAfter >= 0.43f) distAt43Pct = pathLen;
                        if (normAfter > tc.expectedInvulnNorm + 0.03f && !state.DodgeInvulnerable) sawInvulnDrop = true;
                    }

                    Assert.IsFalse(still, "Step-dodge must finish cleanly.");
                    Assert.AreEqual(tc.expectedDist, pathLen, 0.08f, $"Total arc travel for {tc.expectedDir} must match configured distance.");
                    Assert.Greater(distAt43Pct / tc.expectedDist, 0.72f, $"Step-dodge {tc.expectedDir} must be strongly front-loaded (>= 72% by f24/43%).");
                    Assert.IsTrue(sawInvulnDrop, "Step-dodge i-frames must expire cleanly after the Sekiro window.");
                    Assert.IsTrue(parryLockedEarly, "Parry cancel must stay locked during early burst frames (zero queued input).");
                    Assert.IsTrue(parryOpenMid, "Parry cancel must open at Sekiro's f12/0.20s window.");
                    Assert.IsTrue(actionLockedMid, "Attack/action cancel must stay locked before f24.");
                    Assert.IsTrue(actionOpenAt24, "Attack/action cancel must open at Sekiro's f24/0.40s window.");
                    Assert.IsTrue(chainLockedBefore36, "Chained non-perfect step must stay gated before f36/0.60s.");
                    Assert.IsTrue(chainOpenAt36, "Chained quickstep must open cleanly at Sekiro's f36/0.60s move-cancel window.");

                    if (tc.expectedDir == DodgeStepDirection.Left || tc.expectedDir == DodgeStepDirection.Right)
                    {
                        // Lock-on lateral quickstep must curve around the enemy's flank (maintaining ~6m combat radius instead of drifting to 7.05m straight chord!)
                        Vector3 endPos = rootGo.transform.position;
                        float endRadius = new Vector2(endPos.x - bossFocus.x, endPos.z - bossFocus.z).magnitude;
                        Assert.Less(endRadius, 6.25f, "Locked-on lateral step-dodge must orbit cleanly around the target instead of drifting outward on a straight chord.");
                        Assert.Greater(endPos.z, 0.85f, "Locked-on lateral orbit must curve forward around the target's flank (+Z).");
                        Vector3 endToTarget = (bossFocus - endPos);
                        endToTarget.y = 0f;
                        float expectedEndYawDeg = Mathf.Atan2(endToTarget.x, endToTarget.z) * Mathf.Rad2Deg;
                        Assert.AreEqual(0f, Mathf.DeltaAngle(expectedEndYawDeg, state.YawRad * Mathf.Rad2Deg), 5.0f,
                            "Niko must remain continuously aimed at the locked target along the lateral orbit arc.");
                    }
                    else
                    {
                        Assert.Greater(Vector3.Dot(rootGo.transform.position.normalized, tc.input.normalized), 0.99f);
                    }
                }

                // 2. Completing a step-dodge with default stepDodgeCooldown=0 allows immediate chaining (zero dropped presses),
                //    while optional non-zero cooldown still gates step without blocking CenterBlock.
                Assert.IsNull(dodge.RejectReason(true, true, false, 0, out DodgeMode chainMode));
                Assert.AreEqual(DodgeMode.DirectionalStep, chainMode);
                state.DodgeStepCooldownT = 0.10f;
                Assert.AreEqual("step-cooldown", dodge.RejectReason(true, true, false, 0, out _));
                Assert.IsNull(dodge.RejectReason(true, false, false, 0, out DodgeMode blockMode));
                Assert.AreEqual(DodgeMode.CenterBlock, blockMode);
                state.DodgeStepCooldownT = 0f;

                // 3. Free-Roam (unlocked, without target lock) directional input aligns facing into input
                //    and plays the restored Sekiro-style forward quickstep (`DodgeStepFreeFwd`), while locked-on `W` stays on `DodgeStepFwd`!
                rootGo.transform.position = Vector3.zero;
                state.LockTargetActive = false;
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, Vector3.left, hasLockTarget: false, threat, null, null));
                Assert.AreEqual(DodgeMode.DirectionalStep, state.DodgeMode);
                Assert.AreEqual(DodgeStepDirection.Forward, state.DodgeStepKind);
                Assert.IsTrue(state.DodgeStepUseFreeRoam);
                Assert.AreEqual(CharacterClipId.DodgeStepFreeFwd, dodge.ActiveClipId(),
                    "Unlocked Free-Roam camera dash without target lock must use Sekiro-style DodgeStepFreeFwd.");
                Assert.AreEqual(-90f, Mathf.DeltaAngle(0f, state.YawRad * Mathf.Rad2Deg), 1.5f);

                // 4. Holding SHIFT + direction exits Forward step-dodge seamlessly into Run right at f18 (stepDodgeSprintHoldExitNorm)
                state.ShiftHeld = true;
                bool stillStep = true;
                int exitFrame = 0;
                for (int f = 1; f <= 56 && stillStep; f++)
                {
                    dodge.StepHorizontalDelta(null, rootGo.transform, 1f / 60f, Vector3.left, out stillStep);
                    if (!stillStep) exitFrame = f;
                }
                Assert.IsFalse(stillStep);
                Assert.LessOrEqual(exitFrame, 20, "Holding SHIFT + direction must exit forward step-dodge seamlessly into Run right at Sekiro's f18 window.");
                Assert.AreEqual(LocomotionGaitTier.Run, state.GaitTier);
                Assert.Greater(state.SpeedMeter, cfg.jogSpeed);

                // 5. Lock-On Space + WASD helper routes cleanly to DirectionalStep when enabled
                state.LockTargetActive = true;
                state.ShiftHeld = false;
                state.DodgeStepCooldownT = 0f;
                Assert.IsTrue(dodge.RequestLockOnDirectionalStep(null, rootGo.transform, bossFocus, Vector3.right, null, null));
                Assert.AreEqual(DodgeMode.DirectionalStep, state.DodgeMode);
                Assert.AreEqual(DodgeStepDirection.Right, state.DodgeStepKind);
                Assert.AreEqual(CharacterClipId.DodgeStepRight, dodge.ActiveClipId());
                dodge.Cancel();

                // 6. Locked-on Diagonal-Backward (S+A / S+D) routes cleanly to repurposed DodgeStepBack / DodgeStepBackMirror!
                state.DodgeStepCooldownT = 0f;
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, new Vector3(0.707f, 0f, -0.707f), hasLockTarget: true, threat, null, null));
                Assert.AreEqual(DodgeMode.DirectionalStep, state.DodgeMode);
                Assert.AreEqual(DodgeStepDirection.Back, state.DodgeStepKind);
                Assert.AreEqual(CharacterClipId.DodgeStepBack, dodge.ActiveClipId(),
                    "Locked-on Diagonal Backward-Right (S+D) must route to unmirrored DodgeStepBack.");
                dodge.Cancel();

                state.DodgeStepCooldownT = 0f;
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, new Vector3(-0.707f, 0f, -0.707f), hasLockTarget: true, threat, null, null));
                Assert.AreEqual(DodgeMode.DirectionalStep, state.DodgeMode);
                Assert.AreEqual(DodgeStepDirection.Back, state.DodgeStepKind);
                Assert.AreEqual(CharacterClipId.DodgeStepBackMirror, dodge.ActiveClipId(),
                    "Locked-on Diagonal Backward-Left (S+A) must route to mirrored DodgeStepBackMirror.");
                dodge.Cancel();

                // 7. Locked-on Forward-Diagonal (W+D / W+A) routes cleanly to original 60fps DodgeStepFwdDiag / DodgeStepFwdDiagMirror!
                state.DodgeStepCooldownT = 0f;
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, new Vector3(0.707f, 0f, 0.707f), hasLockTarget: true, threat, null, null));
                Assert.AreEqual(DodgeMode.DirectionalStep, state.DodgeMode);
                Assert.AreEqual(DodgeStepDirection.Forward, state.DodgeStepKind);
                Assert.IsFalse(state.IsPerfectDodging);
                Assert.AreEqual(CharacterClipId.DodgeStepFwdDiag, dodge.ActiveClipId(),
                    "Locked-on Forward-Diagonal Right (W+D) must route to unmirrored DodgeStepFwdDiag.");
                dodge.Cancel();

                state.DodgeStepCooldownT = 0f;
                Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, new Vector3(-0.707f, 0f, 0.707f), hasLockTarget: true, threat, null, null));
                Assert.AreEqual(DodgeMode.DirectionalStep, state.DodgeMode);
                Assert.AreEqual(DodgeStepDirection.Forward, state.DodgeStepKind);
                Assert.IsFalse(state.IsPerfectDodging);
                Assert.AreEqual(CharacterClipId.DodgeStepFwdDiagMirror, dodge.ActiveClipId(),
                    "Locked-on Forward-Diagonal Left (W+A) must route to mirrored DodgeStepFwdDiagMirror.");
                dodge.Cancel();
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(stepFwdClip);
                Object.DestroyImmediate(stepFreeFwdClip);
                Object.DestroyImmediate(stepFwdDiagClip);
                Object.DestroyImmediate(stepFwdDiagMirrorClip);
                Object.DestroyImmediate(stepBackClip);
                Object.DestroyImmediate(stepBackMirrorClip);
                Object.DestroyImmediate(stepLeftClip);
                Object.DestroyImmediate(stepRightClip);
                Object.DestroyImmediate(rollClip);
                Object.DestroyImmediate(blockClip);
                Object.DestroyImmediate(skidClip);
                Object.DestroyImmediate(macacoClip);
                Object.DestroyImmediate(runClip);
                Object.DestroyImmediate(jogClip);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void DirectionalStepDodge_WhenToggleDisabled_RestoresOriginalDirectionalDodgeRoll()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            AnimationClip stepFwdClip = new() { name = "Niko_DodgeStepFwd" };
            AnimationClip stepBackClip = new() { name = "Niko_DodgeStepBack" };
            AnimationClip stepLeftClip = new() { name = "Niko_DodgeStepLeft" };
            AnimationClip stepRightClip = new() { name = "Niko_DodgeStepRight" };
            AnimationClip rollClip = new() { name = "Niko_Roll" };
            GameObject rootGo = new("StepDodgeToggleOffTestRoot");
            try
            {
                stepFwdClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 56f / 60f, 0.5f));
                stepBackClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 56f / 60f, 0.5f));
                stepLeftClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 56f / 60f, 0.5f));
                stepRightClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 56f / 60f, 0.5f));
                rollClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.1667f, 0.5f));

                lib.dodgeStepFwd = stepFwdClip;
                lib.dodgeStepBack = stepBackClip;
                lib.dodgeStepLeft = stepLeftClip;
                lib.dodgeStepRight = stepRightClip;
                lib.roll = rollClip;

                cfg.useDirectionalStepDodge = false;

                CharacterLocomotionState state = new() { LockTargetActive = true, LockTargetPos = new Vector3(0f, 1.5f, 6f) };
                PoseInertiaBridge inertia = new();
                CharacterStrideClock clock = new(inertia, state, lib);
                MoveDirectionClassifier dir = new(state, cfg, inertia);
                MoveStopController stop = new(state, cfg, lib, inertia, clock);
                MoveTurn180Controller turn = new(state, cfg, lib, inertia, clock, dir);
                MoveLandingController land = new(state, cfg, lib, inertia, clock);
                MoveDodgeController dodge = new(state, cfg, lib, inertia, stop, turn, land, clock);

                FakeDodgeThreat threat = new() { WindowOpen = false, AttackId = 1 };
                Vector3 bossFocus = new(0f, 1.5f, 6f);

                foreach (Vector3 input in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
                {
                    dodge.Cancel();
                    Assert.IsTrue(dodge.Request(null, rootGo.transform, bossFocus, input, hasLockTarget: true, threat, null, null));
                    Assert.AreEqual(DodgeMode.DodgeRoll, state.DodgeMode,
                        "Toggling useDirectionalStepDodge=false must cleanly restore original directional DodgeRoll.");
                    Assert.AreEqual(CharacterClipId.Roll, dodge.ActiveClipId());
                }

                dodge.Cancel();
                Assert.IsFalse(dodge.RequestLockOnDirectionalStep(null, rootGo.transform, bossFocus, Vector3.right, null, null),
                    "Lock-on Space step helper must return false when useDirectionalStepDodge is disabled so MoveRollController handles it.");
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(stepFwdClip);
                Object.DestroyImmediate(stepBackClip);
                Object.DestroyImmediate(stepLeftClip);
                Object.DestroyImmediate(stepRightClip);
                Object.DestroyImmediate(rollClip);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        private sealed class FakeCounterThreat : ICounterableProjectileThreat
        {
            public int LastCaughtAttackId;
            public System.Action<Vector3> OnHit;

            public bool TryQueryCounterableProjectile(Vector3 playerPos, float maxRange, out CounterProjectileInfo info)
            {
                info = default;
                return false;
            }

            public void NotifyProjectileCounterCaught(int attackId) => LastCaughtAttackId = attackId;
            public void NotifyCounterProjectileHit(int attackId, Vector3 hitPoint) => OnHit?.Invoke(hitPoint);
        }
    }
}
