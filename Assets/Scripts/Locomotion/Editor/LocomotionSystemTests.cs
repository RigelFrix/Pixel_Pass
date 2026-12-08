using Niko.Character;
using Niko.DevGym.Editor;
using NUnit.Framework;
using Stylized.Vfx;
using UnityEngine;

namespace Niko.Locomotion.Editor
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
            NikoLocoConfig cfg = ScriptableObject.CreateInstance<NikoLocoConfig>();
            try
            {
                NikoLocoState state = new()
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
                Assert.AreEqual(NikoDirectionKind.Direct180, direct.Kind);

                // Reset and test gradual A -> W -> D arc => Arc (never Direct180)
                state.MoveDir = Vector3.left;
                dir.SyncTravel(Vector3.left);
                dir.Evaluate(Vector3.left, 0.05f);
                dir.Evaluate(Vector3.left, 0.05f);
                DirectionEvalResult stepW = dir.Evaluate(Vector3.forward, 0.05f);
                Assert.AreEqual(NikoDirectionKind.Arc, stepW.Kind);
                DirectionEvalResult stepD = dir.Evaluate(Vector3.right, 0.05f);
                Assert.AreEqual(NikoDirectionKind.Arc, stepD.Kind);
            }
            finally
            {
                Object.DestroyImmediate(cfg);
            }
        }

        [Test]
        public void DirectionClassifier_SameFingerReleaseGap_PreservesCommitFor180()
        {
            NikoLocoConfig cfg = ScriptableObject.CreateInstance<NikoLocoConfig>();
            try
            {
                NikoLocoState state = new()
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
                Assert.AreEqual(NikoDirectionKind.Direct180, rev.Kind);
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
            NikoLocoConfig cfg = ScriptableObject.CreateInstance<NikoLocoConfig>();
            NikoAnimationLibrary lib = ScriptableObject.CreateInstance<NikoAnimationLibrary>();
            try
            {
                lib.turn180YawDeltaDeg = -180f; // Three.js RH right turn
                NikoLocoState state = new();
                PoseInertiaBridge inertia = new();
                NikoStrideClock clock = new(inertia, state, lib);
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
            NikoLocoConfig cfg = ScriptableObject.CreateInstance<NikoLocoConfig>();
            NikoAnimationLibrary lib = ScriptableObject.CreateInstance<NikoAnimationLibrary>();
            try
            {
                NikoLocoState state = new();
                PoseInertiaBridge inertia = new();
                NikoStrideClock clock = new(inertia, state, lib);
                MoveLandingController land = new(state, cfg, lib, inertia, clock);

                Assert.AreEqual(NikoLandingTier.Normal, land.Classify(netDrop: 0.9f, fallDist: 1.4f, impactVy: 8.0f));
                Assert.AreEqual(NikoLandingTier.Medium, land.Classify(netDrop: 1.8f, fallDist: 2.0f, impactVy: 10.5f));
                Assert.AreEqual(NikoLandingTier.Hard, land.Classify(netDrop: 2.8f, fallDist: 3.0f, impactVy: 13.0f));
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
            NikoLocoConfig cfg = ScriptableObject.CreateInstance<NikoLocoConfig>();
            NikoAnimationLibrary lib = ScriptableObject.CreateInstance<NikoAnimationLibrary>();
            AnimationClip dummyRoll = new();
            try
            {
                lib.roll = dummyRoll;
                NikoLocoState state = new();
                PoseInertiaBridge inertia = new();
                NikoStrideClock clock = new(inertia, state, lib);
                MoveDirectionClassifier dir = new(state, cfg, inertia);
                MoveStopController stop = new(state, cfg, lib, inertia, clock);
                MoveTurn180Controller turn = new(state, cfg, lib, inertia, clock, dir);
                MoveLandingController land = new(state, cfg, lib, inertia, clock);
                MoveRollController roll = new(state, cfg, lib, inertia, clock, stop, turn, land);

                // Jogging -> rejected
                state.GaitLevel = 0f;
                state.SpeedMeter = cfg.jogSpeed;
                Assert.AreEqual("not-running", roll.RejectReason(hasLockTarget: false));

                // Running -> allowed
                state.GaitLevel = 1f;
                state.SpeedMeter = cfg.runSpeed;
                Assert.IsNull(roll.RejectReason(hasLockTarget: false));

                // Locked on -> rejected
                Assert.AreEqual("lock", roll.RejectReason(hasLockTarget: true));
            }
            finally
            {
                Object.DestroyImmediate(dummyRoll);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void JumpController_CompletesTakeoffApexTouchdownAndAllowsSecondJump()
        {
            NikoLocoConfig cfg = ScriptableObject.CreateInstance<NikoLocoConfig>();
            NikoAnimationLibrary lib = ScriptableObject.CreateInstance<NikoAnimationLibrary>();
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

                NikoLocoState state = new();
                PoseInertiaBridge inertia = new();
                NikoStrideClock clock = new(inertia, state, lib);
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
        public void ClimbSystem_RoutesVaultShortWallHangAndTallCliff_WithBallisticApexGuard()
        {
            NikoLocoConfig cfg = ScriptableObject.CreateInstance<NikoLocoConfig>();
            NikoAnimationLibrary lib = ScriptableObject.CreateInstance<NikoAnimationLibrary>();
            GameObject rootGo = new("TestClimbRoot");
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

                float wallTopY = 0.85f;
                // Flat floor for z < 1.0, raised platform of height wallTopY for z >= 1.0
                float SampleStep(float x, float z, float refY) => z >= 1.0f ? wallTopY : 0f;

                ClimbSurfaceProbe probe = new(SampleStep, lib.climbTopLandingInset, lib.climbWallStandOff);

                // Verify Unity LH WallRight: facing +Z -> right is +X
                Vector3 right = MoveClimbController.WallRight(Vector3.forward);
                Assert.AreEqual(1f, right.x, 1e-4f);
                Assert.AreEqual(0f, right.z, 1e-4f);

                // 1. Grounded low block (0.85m) -> Vault
                NikoLocoState state = new();
                MoveClimbController climb = new(state, cfg, lib, new PoseInertiaBridge(), null, probe);
                rootGo.transform.position = new Vector3(0f, 0f, 0.45f);
                Assert.IsTrue(climb.TryAttach(null, rootGo.transform, null, Vector3.forward, false, false, true, p => rootGo.transform.position = p));
                Assert.AreEqual(NikoClimbMode.Vault, state.ClimbMode, "0.85m obstacle must route to Vault.");

                // 2. Airborne knee/waist contact (dy = 0.75m) on TALL 2.55m block -> instant Vault (NOT full hang!)
                wallTopY = 2.55f;
                state = new NikoLocoState { JumpAirborne = true, VelY = -1.0f };
                climb = new MoveClimbController(state, cfg, lib, new PoseInertiaBridge(), null, probe);
                rootGo.transform.position = new Vector3(0f, 1.80f, 0.45f);
                Assert.IsTrue(climb.TryAttach(null, rootGo.transform, null, Vector3.forward, true, false, false, p => rootGo.transform.position = p));
                Assert.AreEqual(NikoClimbMode.Vault, state.ClimbMode, "Airborne knee/waist contact (0.75m dy) on tall 2.55m block must Vault.");

                // 3. Ballistic apex-clearance guard: mid-jump clearing 0.85m + 0.06m must NOT snatch wall
                wallTopY = 0.85f;
                state = new NikoLocoState { JumpAirborne = true, VelY = 6.5f, JumpGravity = 28f };
                climb = new MoveClimbController(state, cfg, lib, new PoseInertiaBridge(), null, probe);
                rootGo.transform.position = new Vector3(0f, 0.30f, 0.45f); // apex = 0.30 + 42.25/56 = 1.05m >= 0.91m
                Assert.IsFalse(climb.TryAttach(null, rootGo.transform, null, Vector3.forward, true, false, false, p => rootGo.transform.position = p),
                    "Jump whose ballistic apex clears topY + 0.06m must NOT attach to climb.");

                // 4. Short wall (1.40m < lipOffsetY + 0.02m) -> direct height-matched ClimbUp (NEVER overhead hang)
                wallTopY = 1.40f;
                state = new NikoLocoState();
                climb = new MoveClimbController(state, cfg, lib, new PoseInertiaBridge(), null, probe);
                rootGo.transform.position = new Vector3(0f, 0f, 0.45f);
                Assert.IsTrue(climb.TryAttach(null, rootGo.transform, null, Vector3.forward, false, false, true, p => rootGo.transform.position = p));
                Assert.AreEqual(NikoClimbMode.ClimbUp, state.ClimbMode, "Short wall (< lipOffsetY + 0.02m) must skip overhead hang and enter ClimbUp directly.");
                Assert.Greater(state.ClimbStartTime, 0.25f, "Short wall ClimbUp must enter on a height/toe-matched frame, not frame 0.");

                // 5. Mid ledge (2.05m >= lipOffsetY + 0.02m, airborne chest/head contact dy = 1.45m) -> Grab targeting Hang, Space ignored during Grab
                wallTopY = 2.05f;
                state = new NikoLocoState { JumpAirborne = true, VelY = -0.5f };
                climb = new MoveClimbController(state, cfg, lib, new PoseInertiaBridge(), null, probe);
                rootGo.transform.position = new Vector3(0f, 0.60f, 0.45f);
                Assert.IsTrue(climb.TryAttach(null, rootGo.transform, null, Vector3.forward, true, false, false, p => rootGo.transform.position = p));
                Assert.AreEqual(NikoClimbMode.Grab, state.ClimbMode);
                Assert.AreEqual(NikoClimbStage.GrabSettle, state.ClimbStage);
                climb.OnJumpPressed(null, rootGo.transform, null, Vector3.zero, false, p => rootGo.transform.position = p);
                Assert.AreEqual(NikoClimbMode.Grab, state.ClimbMode, "Space during Grab must be ignored (no delayed input queue).");

                // 6. Tall cliff (5.40m > 2.35m): walking on ground must NOT auto-attach; jumping onto it enters WallGrab
                wallTopY = 5.40f;
                state = new NikoLocoState();
                climb = new MoveClimbController(state, cfg, lib, new PoseInertiaBridge(), null, probe);
                rootGo.transform.position = new Vector3(0f, 0f, 0.45f);
                Assert.IsFalse(climb.TryAttach(null, rootGo.transform, null, Vector3.forward, false, false, true, p => rootGo.transform.position = p),
                    "Walking into a tall 5.40m cliff on ground must not auto-attach without jumping.");

                state = new NikoLocoState { JumpAirborne = true, VelY = 1.0f };
                climb = new MoveClimbController(state, cfg, lib, new PoseInertiaBridge(), null, probe);
                rootGo.transform.position = new Vector3(0f, 0.80f, 0.45f);
                Assert.IsTrue(climb.TryAttach(null, rootGo.transform, null, Vector3.forward, true, false, false, p => rootGo.transform.position = p));
                Assert.AreEqual(NikoClimbMode.Grab, state.ClimbMode);
                Assert.AreEqual(NikoClimbStage.WallGrab, state.ClimbStage, "Airborne contact on tall cliff (> 2.35m) must enter WallGrab for 4-way wall climbing.");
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
                bool solved = NikoFootIK.SolveTwoBoneLeg(hipGo.transform, kneeGo.transform, ankleGo.transform, target, Vector3.forward, 1f);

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
            Assert.AreEqual(0f, NikoWindTearVfx.ComputeTargetStrength(sprint: 0f, speed: 4.6f, velY: 0f, airborne: false), 1e-4f);

            // Sprinting (> 6.5 m/s, sprint = 1) activates full wind tears
            Assert.AreEqual(1f, NikoWindTearVfx.ComputeTargetStrength(sprint: 1f, speed: 10.5f, velY: 0f, airborne: false), 1e-4f);

            // Fast fall (velY = -12.5) activates downward wind tears even with zero horizontal speed
            float fallStrength = NikoWindTearVfx.ComputeTargetStrength(sprint: 0f, speed: 0f, velY: -12.5f, airborne: true);
            Assert.Greater(fallStrength, 0.5f);

            // Screen-space alignment: camera looking +Z (identity), vertical downward axis (0, -1, 0) must rotate local +X to (0, -1, 0)
            Quaternion rotDown = NikoWindTearVfx.ComputeStreakRotation(Vector3.down, Quaternion.identity);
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

                NikoMoveCollider mover = playerGo.AddComponent<NikoMoveCollider>();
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
            }
            finally
            {
                Object.DestroyImmediate(cliffGo);
                Object.DestroyImmediate(playerGo);
                Physics.SyncTransforms();
            }
        }

        [Test]
        public void NikoHitboxes_TracksBonesAndDetectsSphereOverlap()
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

                NikoHitboxes hb = root.AddComponent<NikoHitboxes>();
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
            NikoLocoConfig cfg = ScriptableObject.CreateInstance<NikoLocoConfig>();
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

                NikoRigController rig = root.AddComponent<NikoRigController>();
                rig.Configure(armature.transform, null, null, null, null, null);

                // 1. Right turn (+Z -> +X): MoveDirectionClassifier yields PathOmega > 0 => Bank < 0 => leans RIGHT (+X)
                NikoLocoState state = new()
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
                NikoProceduralPose.ApplySprintArcPose(rig, root.transform, state, hasLockTarget: false, cfg, 1f);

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
                NikoProceduralPose.ApplySprintArcPose(rig, root.transform, state, hasLockTarget: false, cfg, 1f);

                Assert.Less(spine2.transform.up.x, -0.40f, "Upper torso must visibly bank leftward (-X) when turning left.");
                Assert.Less(hips.transform.position.x, -0.03f, "Hips CoM must shift leftward into the curve.");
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
            NikoLocoConfig cfg = ScriptableObject.CreateInstance<NikoLocoConfig>();
            try
            {
                // 1. Exact RigelFrix Run jump arc parity (NIKO_SCALE = 2.5, authoredUpMax = 0.5817 -> apex ~1.454m)
                NikoGravityPhysics.ComputeJumpArc(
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
                    float dy = NikoGravityPhysics.IntegrateVertical(vy, g, cfg.terminalVel, dt, out vy);
                    y += dy;
                    if (y > peakY) peakY = y;
                }
                Assert.AreEqual(apexWorld, peakY, 0.015f, "Velocity-Verlet jump must hit exact authored apex.");
                Assert.AreEqual(cfg.terminalVel, vy, 1e-4f, "Free-fall velocity must clamp smoothly at terminalVel (-18 m/s).");

                // 3. Free-fall off a cliff conserves horizontal sprint momentum even after releasing WASD
                NikoLocoState state = new()
                {
                    MoveDir = Vector3.forward,
                    SpeedMeter = cfg.sprintSpeed,
                    GaitEvolved = true,
                    GaitLevel = 2f,
                };
                NikoGravityPhysics grav = new(state, cfg);
                grav.RecordSafeGround(new Vector3(5f, 2f, 5f), 90f);
                grav.BeginFreeFall(new Vector3(5f, 2f, 5f));

                Assert.IsTrue(state.Falling);
                Assert.AreEqual(cfg.sprintSpeed, state.AirVel.z, 1e-3f, "Ledge drop must conserve horizontal velocity.");

                // Release WASD for 0.1s mid-fall: gentle airReleaseDrag (2.2/s), never instant ground stop!
                Vector3 delta = grav.StepFreeFallHorizontal(Vector3.zero, 0.1f);
                Assert.Greater(delta.z, 0.75f, "Releasing input mid-fall must conserve forward drift.");
                Assert.Greater(state.SpeedMeter, 7.5f, "Air drag must decelerate gradually, not freeze mid-air.");

                // 4. Swept touchdown & abyss void rescue
                Assert.IsTrue(NikoGravityPhysics.HasTouchedFloor(prevY: 0.25f, currentY: -0.04f, velY: -18f, hasFloor: true, floorY: 0f));
                Assert.IsFalse(NikoGravityPhysics.HasTouchedFloor(prevY: 0.25f, currentY: 0.20f, velY: 5f, hasFloor: true, floorY: 0f));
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
            NikoLocoConfig cfg = ScriptableObject.CreateInstance<NikoLocoConfig>();
            try
            {
                NikoLocoState state = new()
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
                Assert.AreNotEqual(NikoDirectionKind.Arc, walkW.Kind, "Walking turn must not classify as Arc.");

                dir.StepSteering(Vector3.forward, 0.016f, recentMoveGap: false, walkW, currentFaceYawRad: -Mathf.PI * 0.5f);
                Assert.AreEqual(0f, state.PathOmega, 1e-4f, "Walking turn must steer directly without curved PathOmega.");
                Assert.Greater(Vector3.Dot(state.MoveDir, Vector3.forward), 0.99f, "Walking MoveDir must align directly to input.");

                // At running speed, the same turn cleanly enables arc steering
                state.SpeedMeter = cfg.runSpeed;
                state.Sprint = 0.65f;
                DirectionEvalResult runD = dir.Evaluate(Vector3.right, 0.016f);
                Assert.IsTrue(dir.IsArcTurnEligible(), "Running speed must enable arc turns.");
                Assert.IsTrue(runD.ArcActive);
                Assert.AreEqual(NikoDirectionKind.Arc, runD.Kind);
            }
            finally
            {
                Object.DestroyImmediate(cfg);
            }
        }

        [Test]
        public void AirborneControl_ReducesRotationAndLateralWhipWhilePreservingMidairControl()
        {
            NikoLocoConfig cfg = ScriptableObject.CreateInstance<NikoLocoConfig>();
            try
            {
                // 1. Free-fall sideways pull from running speed retains forward momentum while allowing controlled lateral adjustment
                NikoLocoState state = new()
                {
                    MoveDir = Vector3.forward,
                    YawRad = 0f,
                    SpeedMeter = cfg.runSpeed,
                    ShiftHeld = true,
                    GaitLevel = 1f,
                };
                NikoGravityPhysics grav = new(state, cfg);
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
        public void ClimbHang_RespondsToSpaceAfterCatchAndFreshForwardInput()
        {
            NikoLocoConfig cfg = ScriptableObject.CreateInstance<NikoLocoConfig>();
            NikoAnimationLibrary lib = ScriptableObject.CreateInstance<NikoAnimationLibrary>();
            GameObject rootGo = new("TestClimbHangRoot");
            try
            {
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

                // 1. Space pressed AFTER hands catch lip (t >= GrabContactTime) during Grab immediately triggers ClimbUp
                NikoLocoState state = new() { JumpAirborne = true, VelY = -0.5f };
                MoveClimbController climb = new(state, cfg, lib, new PoseInertiaBridge(), null, probe);
                rootGo.transform.position = new Vector3(0f, 1.00f, 0.45f);
                Assert.IsTrue(climb.TryAttach(null, rootGo.transform, null, Vector3.forward, true, false, false, p => rootGo.transform.position = p));
                Assert.AreEqual(NikoClimbMode.Grab, state.ClimbMode);

                // Advance past GrabContactTime (0.2333s) while still inside Grab clip (0.5667s)
                for (int i = 0; i < 16; i++)
                {
                    climb.Step(null, rootGo.transform, null, 1f / 60f, Vector3.zero, _ => 0f, p => rootGo.transform.position = p);
                }
                Assert.AreEqual(NikoClimbMode.Grab, state.ClimbMode, "Still inside Grab settle window after hand contact.");
                climb.OnJumpPressed(null, rootGo.transform, null, Vector3.zero, false, p => rootGo.transform.position = p);
                Assert.AreEqual(NikoClimbMode.ClimbUp, state.ClimbMode, "Pressing Space after hand contact must trigger ClimbUp immediately.");

                // 2. Settled in Hang: fresh angled forward input (~60 deg, dot = 0.50 > 0.35) triggers ClimbUp immediately on first frame
                state = new NikoLocoState { JumpAirborne = true, VelY = -0.5f };
                climb = new MoveClimbController(state, cfg, lib, new PoseInertiaBridge(), null, probe);
                rootGo.transform.position = new Vector3(0f, 1.00f, 0.45f);
                Assert.IsTrue(climb.TryAttach(null, rootGo.transform, null, Vector3.forward, true, false, false, p => rootGo.transform.position = p));
                for (int i = 0; i < 40; i++)
                {
                    climb.Step(null, rootGo.transform, null, 1f / 60f, Vector3.zero, _ => 0f, p => rootGo.transform.position = p);
                }
                Assert.AreEqual(NikoClimbMode.Hang, state.ClimbMode);

                Vector3 angledToward = new Vector3(0.85f, 0f, 0.50f).normalized; // dot ~ 0.50 with +Z
                climb.Step(null, rootGo.transform, null, 1f / 60f, angledToward, _ => 0f, p => rootGo.transform.position = p);
                Assert.AreEqual(NikoClimbMode.ClimbUp, state.ClimbMode, "Fresh toward-ledge input while hanging must trigger ClimbUp without stalling.");
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void ClimbUpExit_StartsAtSlowerJogSpeedEvenWithShiftAndPriorEvolvedSprint()
        {
            NikoLocoConfig cfg = ScriptableObject.CreateInstance<NikoLocoConfig>();
            NikoAnimationLibrary lib = ScriptableObject.CreateInstance<NikoAnimationLibrary>();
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

                float SampleStep(float x, float z, float refY) => z >= 1.0f ? 2.60f : 0f;
                ClimbSurfaceProbe probe = new(SampleStep, lib.climbTopLandingInset, lib.climbWallStandOff);

                // Start from full Evolved Sprint with Shift held into a ledge grab & climb-up
                NikoLocoState state = new()
                {
                    JumpAirborne = true,
                    VelY = -0.5f,
                    ShiftHeld = true,
                    GaitEvolved = true,
                    GaitLevel = 2f,
                    GaitTier = NikoGaitTier.Sprint,
                    RunEvolveT = cfg.sprintEvolveTime,
                    SpeedMeter = cfg.sprintSpeed,
                };
                MoveClimbController climb = new(state, cfg, lib, new PoseInertiaBridge(), null, probe);
                rootGo.transform.position = new Vector3(0f, 1.00f, 0.45f);
                Assert.IsTrue(climb.TryAttach(null, rootGo.transform, null, Vector3.forward, true, false, false, p => rootGo.transform.position = p));

                // Step through Grab -> Hang -> ClimbUp -> TopOutExit while continuously holding Shift + Forward
                bool exitedClimb = false;
                for (int i = 0; i < 240; i++)
                {
                    bool still = climb.Step(null, rootGo.transform, null, 1f / 60f, Vector3.forward, _ => 2.60f, p => rootGo.transform.position = p);
                    if (!still)
                    {
                        exitedClimb = true;
                        break;
                    }
                }

                Assert.IsTrue(exitedClimb, "ClimbUp must finish and hand off cleanly to grounded locomotion.");
                Assert.AreEqual(NikoGaitTier.Jog, state.GaitTier, "Post-ClimbUp must start in Jog tier, never jumping straight to Run/Sprint.");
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
    }
}
