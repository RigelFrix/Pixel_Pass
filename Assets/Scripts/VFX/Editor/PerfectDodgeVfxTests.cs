using System.Collections.Generic;
using EtherealStar.Character;
using EtherealStar.Locomotion;
using NUnit.Framework;
using EtherealStar.Vfx;
using UnityEngine;
using EtherealStar.CameraRig;

namespace EtherealStar.Vfx.Tests
{
    public sealed class PerfectDodgeVfxTests
    {
        private sealed class FakeThreat : IDodgeableThreat
        {
            public bool WindowOpen { get; set; }
            public int AttackId { get; set; } = 1;
            public bool RequiresDisplacement { get; set; }
            public Vector3 ThreatWorldPos { get; set; } = new(0f, 1.4f, 6f);

            public bool TryQueryPerfectDodgeWindow(Vector3 playerWorldPos, float maxRange, out DodgeThreatInfo info)
            {
                if (!WindowOpen)
                {
                    info = default;
                    return false;
                }

                info = new DodgeThreatInfo
                {
                    AttackId = AttackId,
                    WindowProgress01 = 0.5f,
                    PreferMirrorDodge = false,
                    RequiresDisplacement = RequiresDisplacement,
                    ThreatWorldPos = ThreatWorldPos,
                };
                return true;
            }

            public void NotifyAttackDodged(int attackId) { }
        }

        private sealed class SpyVfxModule : IPerfectDodgeVfxModule
        {
            public readonly List<PerfectDodgeEvent> Received = new();
            public int ActiveCount => Received.Count;
            public void Trigger(in PerfectDodgeEvent evt) => Received.Add(evt);
            public void TickAndRender(float dt, Camera activeCamera, int renderLayer) { }
            public void ClearAll() => Received.Clear();
            public void Dispose() => Received.Clear();
        }

        private static Mesh BuildDummyTriangleMesh()
        {
            Mesh m = new() { name = "DummyNikoMesh" };
            m.vertices = new[]
            {
                new Vector3(0f, 0f, 0f),
                new Vector3(0.4f, 1.8f, 0f),
                new Vector3(-0.4f, 1.8f, 0f),
            };
            m.normals = new[] { Vector3.back, Vector3.back, Vector3.back };
            m.triangles = new[] { 0, 1, 2 };
            m.RecalculateBounds();
            return m;
        }

        [Test]
        public void OrdinaryDodgesNeverTriggerVfx_WhileDirectionalAndNonDirectionalPerfectDodgesDispatchCorrectly()
        {
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            PerfectDodgeVfxConfig vfxCfg = ScriptableObject.CreateInstance<PerfectDodgeVfxConfig>();
            AnimationClip rollClip = new() { name = "Niko_Roll" };
            AnimationClip corkClip = new() { name = "Niko_DodgeStepFwdDiag" };
            AnimationClip corkMirrorClip = new() { name = "Niko_DodgeStepFwdDiagMirror" };
            AnimationClip skidClip = new() { name = "Niko_DodgeSkid" };
            AnimationClip skidFwdClip = new() { name = "Niko_DodgeSkidFwd" };
            AnimationClip duckClip = new() { name = "Niko_DodgeDuck" };
            AnimationClip blockClip = new() { name = "Niko_BlockCenter" };
            AnimationClip macacoClip = new() { name = "Niko_DodgeMacaco" };
            Mesh bodyMesh = BuildDummyTriangleMesh();
            GameObject rootGo = new("NikoPerfectDodgeVfxTestRoot");
            GameObject bodyGo = new("Niko_Body");
            bodyGo.transform.SetParent(rootGo.transform, false);

            try
            {
                MeshFilter mf = bodyGo.AddComponent<MeshFilter>();
                mf.sharedMesh = bodyMesh;
                bodyGo.AddComponent<MeshRenderer>();

                rollClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.1667f, 0.5f));
                corkClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.6500f, 0.5f));
                corkMirrorClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.6500f, 0.5f));
                skidClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.3000f, 0.5f));
                skidFwdClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 1.3000f, 0.5f));
                duckClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.6833f, 0.5f));
                blockClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.5833f, 0.5f));
                macacoClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 0.9167f, 0.5f));

                lib.roll = rollClip;
                lib.dodgeStepFwdDiag = corkClip;
                lib.dodgeStepFwdDiagMirror = corkMirrorClip;
                lib.dodgeStepFwdDiagLastFrame = 39;
                lib.dodgeStepFwdDiagCancelFrame = 20;
                lib.dodgeStepFwdDiagRoot = new[] { Vector2.zero, new Vector2(1.25f, 0f) };
                lib.dodgeSkid = skidClip;
                lib.dodgeSkidFwd = skidFwdClip;
                lib.dodgeSkidLastFrame = 78;
                lib.dodgeSkidCancelFrame = 10;
                lib.dodgeSkidRoot = new[] { Vector2.zero, new Vector2(1.20f, 0f) };
                lib.dodgeSkidFwdRoot = new[] { Vector2.zero, new Vector2(1.20f, 0f) };
                lib.dodgeDuck = duckClip;
                lib.blockCenter = blockClip;
                lib.dodgeMacaco = macacoClip;

                PerfectDodgeVfxDirector director = rootGo.AddComponent<PerfectDodgeVfxDirector>();
                director.ApplyConfig(vfxCfg);
                Assert.AreEqual(3, director.RegisteredModuleCount,
                    "PerfectDodgeVfxDirector must only register Afterimage, CharacterSmear, and SpeedLine (no shockwave module).");
                SpyVfxModule spy = new();
                director.RegisterModule(spy);

                CharacterLocomotionState state = new() { LockTargetActive = true, LockTargetPos = new Vector3(0f, 1.5f, 6f) };
                PoseInertiaBridge inertia = new();
                CharacterStrideClock clock = new(inertia, state, lib);
                MoveDirectionClassifier dir = new(state, cfg, inertia);
                MoveStopController stop = new(state, cfg, lib, inertia, clock);
                MoveTurn180Controller turn = new(state, cfg, lib, inertia, clock, dir);
                MoveLandingController land = new(state, cfg, lib, inertia, clock);
                MoveDodgeController dodge = new(state, cfg, lib, inertia, stop, turn, land, clock);
                dodge.PerfectDodgeConfirmed += director.HandlePerfectDodge;

                FakeThreat threat = new() { WindowOpen = false, AttackId = 1 };
                Vector3 focus = new(0f, 1.5f, 6f);

                // Verification 1: Ordinary non-perfect dodges (DodgeRoll, CenterBlock, HandstandDive) -> ZERO VFX!
                Assert.IsTrue(dodge.Request(null, rootGo.transform, focus, Vector3.right, hasLockTarget: false, threat, null, null));
                Assert.AreEqual(DodgeMode.DodgeRoll, state.DodgeMode);
                Assert.AreEqual(0, director.ActiveAfterimageCount, "Ordinary DodgeRoll must not spawn an afterimage.");
                Assert.AreEqual(0, director.ActiveCharacterSmearCount, "Ordinary DodgeRoll must not spawn character smear.");
                Assert.AreEqual(0, director.ActiveSpeedLineBurstCount, "Ordinary DodgeRoll must not spawn speed lines.");
                dodge.Cancel();

                Assert.IsTrue(dodge.Request(null, rootGo.transform, focus, Vector3.zero, hasLockTarget: true, threat, null, null));
                Assert.AreEqual(DodgeMode.CenterBlock, state.DodgeMode);
                Assert.AreEqual(0, director.ActiveAfterimageCount, "CenterBlock must not spawn Perfect Dodge VFX.");
                dodge.Cancel();

                state.OpenPerfectDodgeFollowUp(1.45f);
                Assert.IsTrue(dodge.Request(null, rootGo.transform, focus, Vector3.left, hasLockTarget: true, threat, null, null));
                Assert.AreEqual(DodgeMode.PerfectMacaco, state.DodgeMode);
                Assert.AreEqual(0, director.ActiveAfterimageCount, "Outside-threat Handstand Dive must not spawn Perfect Dodge VFX.");
                dodge.Cancel();
                state.PerfectDodgeFollowUpT = 0f;

                // Verification 2, 3, 4, 5: Directional Perfect Dodges (Forward, Backward, Left, Right) -> Afterimage + Speed Lines!
                Vector3[] directions = { Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
                int attackId = 10;
                foreach (Vector3 dodgeDir in directions)
                {
                    director.ClearAll();
                    spy.ClearAll();
                    dodge.Cancel();
                    state.PerfectDodgeFollowUpT = 0f;
                    rootGo.transform.position = new Vector3(2f, 0f, -1f);
                    threat.WindowOpen = true;
                    threat.AttackId = attackId++;

                    Assert.IsTrue(dodge.Request(null, rootGo.transform, focus, dodgeDir, hasLockTarget: false, threat, null, null));
                    Assert.AreEqual(1, director.ActiveAfterimageCount, $"Directional Perfect Dodge ({dodgeDir}) must spawn an afterimage.");
                    Assert.AreEqual(1, director.ActiveCharacterSmearCount, $"Directional Perfect Dodge ({dodgeDir}) must activate character smear.");
                    Assert.AreEqual(1, director.ActiveSpeedLineBurstCount, $"Directional Perfect Dodge ({dodgeDir}) must spawn directional speed lines.");
                    Assert.AreEqual(1, spy.Received.Count, "Custom registered IPerfectDodgeVfxModule must receive confirmed Perfect Dodge events.");
                    Assert.IsTrue(spy.Received[0].IsDirectional);
                    Assert.IsFalse(spy.Received[0].IsAerial, "Grounded directional Perfect Dodge must report IsAerial == false.");
                    Assert.AreEqual(new Vector3(2f, 0f, -1f), spy.Received[0].OriginPosition,
                        "Afterimage origin must match Niko's exact starting world position.");
                    Assert.Greater(Vector3.Dot(spy.Received[0].DodgeDirection, dodgeDir.normalized), 0.99f,
                        "Speed-line direction must match Niko's actual dodge direction.");
                }

                // Verification 6: Non-directional Perfect Dodge (neutral Duck/Limbo) -> Afterimage ONLY, zero misleading speed lines!
                director.ClearAll();
                spy.ClearAll();
                dodge.Cancel();
                threat.WindowOpen = true;
                threat.AttackId = attackId++;
                Assert.IsTrue(dodge.Request(null, rootGo.transform, focus, Vector3.zero, hasLockTarget: true, threat, null, null));
                Assert.AreEqual(1, director.ActiveAfterimageCount, "Non-directional Perfect Dodge must still spawn an afterimage.");
                Assert.AreEqual(0, director.ActiveCharacterSmearCount,
                    "Non-directional Perfect Dodge must NOT spawn directional character smear.");
                Assert.AreEqual(0, director.ActiveSpeedLineBurstCount,
                    "Non-directional Perfect Dodge must NOT spawn misleading directional speed lines.");
                Assert.IsFalse(spy.Received[0].IsDirectional);
                Assert.IsFalse(spy.Received[0].IsAerial);

                // Verification 7: Repeated Perfect Dodges stay strictly pool-bounded and clean up completely after lifetime!
                director.ClearAll();
                for (int i = 0; i < 12; i++)
                {
                    dodge.Cancel();
                    state.PerfectDodgeFollowUpT = 0f;
                    threat.WindowOpen = true;
                    threat.AttackId = attackId++;
                    Assert.IsTrue(dodge.Request(null, rootGo.transform, focus, Vector3.right, hasLockTarget: false, threat, null, null));
                    director.StepAndRender(0.01f, null);
                }
                Assert.LessOrEqual(director.ActiveAfterimageCount, vfxCfg.afterimage.poolSize,
                    "Repeated Perfect Dodges must recycle pooled afterimages without unbounded accumulation.");
                Assert.LessOrEqual(director.ActiveSpeedLineBurstCount, vfxCfg.speedLines.burstPoolSize,
                    "Repeated Perfect Dodges must recycle pooled speed-line bursts without unbounded accumulation.");

                // Advance past max lifetime -> all active VFX must expire cleanly to 0
                for (int i = 0; i < 60; i++)
                {
                    director.StepAndRender(1f / 60f, null);
                }
                Assert.AreEqual(0, director.ActiveAfterimageCount, "All afterimages must expire and clean up cleanly.");
                Assert.AreEqual(0, director.ActiveCharacterSmearCount, "Character smear must expire cleanly.");
                Assert.AreEqual(0, director.ActiveSpeedLineBurstCount, "All speed-line bursts must expire and clean up cleanly.");
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(bodyMesh);
                Object.DestroyImmediate(rollClip);
                Object.DestroyImmediate(corkClip);
                Object.DestroyImmediate(corkMirrorClip);
                Object.DestroyImmediate(skidClip);
                Object.DestroyImmediate(skidFwdClip);
                Object.DestroyImmediate(duckClip);
                Object.DestroyImmediate(blockClip);
                Object.DestroyImmediate(macacoClip);
                Object.DestroyImmediate(vfxCfg);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
            }
        }

        [Test]
        public void SpeedLineGeometryAndAfterimageHelpers_RemainOrthographicReadableAndSubtle()
        {
            // Verify live span gating prevents misleading speed lines when displacement is negligible (e.g. wall-blocked)
            Assert.IsFalse(PerfectDodgeSpeedLineModule.TryResolveLiveSpan(Vector3.zero, new Vector3(0.15f, 0f, 0f), 0.35f, out _, out _));
            Assert.IsTrue(PerfectDodgeSpeedLineModule.TryResolveLiveSpan(Vector3.zero, new Vector3(0f, 0f, -2.5f), 0.35f, out Vector3 spanDir, out float spanDist));
            Assert.AreEqual(2.5f, spanDist, 1e-4f);
            Assert.Greater(Vector3.Dot(spanDir, Vector3.back), 0.999f);

            // Verify billboard matrix stays strictly perpendicular to our angled orthographic camera view ray across all 4 directions
            Quaternion orthoCamRot = CameraOrbitMath.ComputeOrbitRotation(225f, CameraOrbitMath.DefaultPitchDegrees, Vector3.zero);
            Vector3 camFwd = orthoCamRot * Vector3.forward;
            Vector3 camRight = orthoCamRot * Vector3.right;
            const float thickness = 0.05f;

            Vector3[] testAxes = { Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
            foreach (Vector3 axis in testAxes)
            {
                Vector3 start = new(1f, 1.0f, 2f);
                Vector3 end = start + axis * 2.4f;
                Matrix4x4 m = PerfectDodgeSpeedLineModule.ComputeLineBillboardMatrix(start, end, thickness, camFwd, camRight);

                Vector3 colX = m.GetColumn(0);
                Vector3 colY = m.GetColumn(1);
                Vector3 pos = m.GetColumn(3);

                Assert.AreEqual(2.4f, colX.magnitude, 1e-3f, "Line X column must span exact start->end world length.");
                Assert.Greater(Vector3.Dot(colX.normalized, axis), 0.999f);
                Assert.AreEqual(thickness, colY.magnitude, 1e-4f, "Line Y column must preserve exact thickness.");
                Assert.That(Mathf.Abs(Vector3.Dot(colY.normalized, camFwd)), Is.LessThan(1e-3f),
                    "Line width axis must stay perpendicular to the angled orthographic camera view ray.");
                Assert.That(Vector3.Distance(pos, (start + end) * 0.5f), Is.LessThan(1e-4f));
            }

            // Verify renderer silhouette filter includes character geometry and excludes shadows/eyes/debug helpers
            Assert.IsTrue(PerfectDodgeAfterimageModule.ShouldIncludeRenderer("Niko_Body", "Stylized/Character Lit"));
            Assert.IsTrue(PerfectDodgeAfterimageModule.ShouldIncludeRenderer("Niko_Hair", "Stylized/Character Lit"));
            Assert.IsFalse(PerfectDodgeAfterimageModule.ShouldIncludeRenderer("ContactShadowDisc", "Stylized/Contact Shadow"));
            Assert.IsFalse(PerfectDodgeAfterimageModule.ShouldIncludeRenderer("Niko_Eye_L", "Stylized/Character Eyes"));
            Assert.IsFalse(PerfectDodgeAfterimageModule.ShouldIncludeRenderer("CharacterHitboxes", "Stylized/Debug Wireframe"));

            // Verify subtle afterimage opacity envelope & sliver dissolve progression
            PerfectDodgeAfterimageModule.EvaluateFadeAndDissolve(0.03f, 0.34f, 0.02f, 0.42f, 0.24f, out float earlyAlpha, out float earlyDissolve);
            PerfectDodgeAfterimageModule.EvaluateFadeAndDissolve(0.24f, 0.34f, 0.02f, 0.42f, 0.24f, out float lateAlpha, out float lateDissolve);
            PerfectDodgeAfterimageModule.EvaluateFadeAndDissolve(0.34f, 0.34f, 0.02f, 0.42f, 0.24f, out float endAlpha, out float endDissolve);

            Assert.LessOrEqual(earlyAlpha, 0.42f + 1e-4f, "Afterimage opacity must stay subtle and never exceed peakOpacity.");
            Assert.Greater(earlyAlpha, 0.25f);
            Assert.Less(lateAlpha, earlyAlpha, "Afterimage must fade smoothly over its lifetime.");
            Assert.AreEqual(0f, endAlpha, 1e-4f);
            Assert.AreEqual(0f, earlyDissolve, 1e-4f);
            Assert.Greater(lateDissolve, 0.25f, "Late release must break the afterimage apart with directional sliver dissolve.");
            Assert.AreEqual(1f, endDissolve, 1e-4f);

            // Verify character smear vector trails horizontally opposite to travel, ignores vertical Y hops, and gates out negligible displacement
            Assert.IsFalse(PerfectDodgeCharacterSmearModule.TryResolveSmearVector(
                Vector3.zero, new Vector3(0.08f, 1.5f, 0f), Vector3.zero, 1.45f, 0.15f, 0.06f, 0.30f, out _, out _));
            Assert.IsTrue(PerfectDodgeCharacterSmearModule.TryResolveSmearVector(
                Vector3.zero, new Vector3(2.0f, 1.25f, 0f), new Vector3(0.5f, 0.1f, 0f), 1.45f, 0.15f, 0.08f, 0.30f,
                out Vector3 smearVec, out float smearAlpha));
            Assert.Greater(Vector3.Dot(smearVec.normalized, Vector3.left), 0.999f, "Smear must trail horizontally backward toward Niko's wake.");
            Assert.AreEqual(0f, smearVec.y, 1e-5f, "Vertical character Y movement must not tilt or shift the world-space smear.");
            Assert.Greater(smearVec.magnitude, 0.8f, "Active dodge smear should extend to a clear, distinguishable trail.");
            Assert.LessOrEqual(smearVec.magnitude, 1.45f + 1e-4f, "Smear length must respect maxLength cap.");
            Assert.Greater(smearAlpha, 0.5f);
        }

        [Test]
        public void EnvironmentalWindRibbons_RestrictedToAerialDodges_ZeroOnGroundedPerfectDodges_StayStationaryInWorldSpace()
        {
            // 1. State classifier: ONLY aerial dodges qualify; grounded Perfect Dodges, sprinting, and normal jumps do NOT
            CharacterLocomotionState s = new();
            Assert.IsFalse(StylizedWindRibbons.IsPerfectDashState(s, out _));

            // Grounded Perfect Skid must NOT generate wind lines
            s.Dodging = true;
            s.DodgeIsPerfect = true;
            s.DodgeMode = DodgeMode.PerfectSkid;
            s.Airborne = false;
            Assert.IsFalse(StylizedWindRibbons.IsPerfectDashState(s, out _),
                "Grounded Perfect Skid must NOT trigger aerial wind lines.");

            // Grounded 360 Corkscrew / Duck must NOT generate wind lines
            s.DodgeMode = DodgeMode.DirectionalStep;
            Assert.IsFalse(StylizedWindRibbons.IsPerfectDashState(s, out _),
                "Grounded DirectionalStep Perfect Dodge must NOT trigger aerial wind lines.");
            s.DodgeMode = DodgeMode.PerfectDuck;
            Assert.IsFalse(StylizedWindRibbons.IsPerfectDashState(s, out _),
                "Grounded neutral Perfect Dodge must NOT trigger aerial wind lines.");

            // Normal non-dodge jump must NOT generate wind lines
            s.Dodging = false;
            s.DodgeIsPerfect = false;
            s.Airborne = true;
            s.JumpAirborne = true;
            Assert.IsFalse(StylizedWindRibbons.IsPerfectDashState(s, out _),
                "Ordinary non-dodge jump must NOT trigger aerial dodge wind lines.");

            // Aerial Corkscrew (active spin) MUST qualify; once grounded Land stage starts, it stops qualifying
            s.JumpAirborne = false;
            s.Rolling = true;
            s.RollAirCorkscrew = true;
            s.RollAirCorkscrewStage = AirCorkscrewStage.Loop;
            Assert.IsTrue(StylizedWindRibbons.IsPerfectDashState(s, out bool corkAirborne));
            Assert.IsTrue(corkAirborne);

            s.RollAirCorkscrewStage = AirCorkscrewStage.Land;
            s.Airborne = false;
            Assert.IsFalse(StylizedWindRibbons.IsPerfectDashState(s, out _),
                "Grounded Corkscrew Land stage must stop drawing aerial wind lines.");

            // Twist Flip before landing qualifies; after RollFlipLandFxFired stops qualifying
            s.RollAirCorkscrew = false;
            s.RollAirCorkscrewStage = AirCorkscrewStage.None;
            s.RollBranchedFlip = true;
            s.RollFlipLandFxFired = false;
            Assert.IsTrue(StylizedWindRibbons.IsPerfectDashState(s, out bool flipAirborne));
            Assert.IsTrue(flipAirborne);
            s.RollFlipLandFxFired = true;
            Assert.IsFalse(StylizedWindRibbons.IsPerfectDashState(s, out _));

            // Aerial Perfect Counterattack qualifies
            s.Rolling = false;
            s.RollBranchedFlip = false;
            s.CounterAttacking = true;
            Assert.IsTrue(StylizedWindRibbons.IsPerfectDashState(s, out bool counterAirborne));
            Assert.IsTrue(counterAirborne);

            // 2. Grounded Perfect Dodge produces ZERO wind lines; Aerial Perfect Dodge draws stationary world-space lines
            GameObject windGo = new("TestEnvironmentalWind");
            try
            {
                StylizedWindRibbons wind = windGo.AddComponent<StylizedWindRibbons>();
                wind.EnsureInitialized();

                float dt = 1f / 60f;
                Vector3 groundPos = Vector3.zero;
                wind.NotifyPerfectDodge(groundPos, Vector3.right, isDirectional: true, strengthScale: 1.15f, isAerial: false);
                Assert.IsFalse(wind.CurrentAirflowState.HasDodgeImpulse,
                    "Grounded Perfect Dodge must NOT trigger aerial wind impulse or wind lines.");
                for (int i = 0; i < 12; i++)
                {
                    groundPos += Vector3.right * (10.5f * dt);
                    wind.RecordPerfectDashSample(groundPos, Vector3.right * 10.5f, floorY: 0f, airborne: false, isPerfectDash: true, dt: dt);
                    wind.StepAndRender(dt, null);
                }
                Assert.AreEqual(0, wind.TotalJetWakesSpawned, "Grounded Perfect Dodge must generate ZERO silhouette wind lines.");
                Assert.AreEqual(0, wind.ActiveJetWakeCount, "Grounded Perfect Dodge must leave zero active wind formations.");

                // Now trigger an Aerial Perfect Dodge along +X/+Z at y = 3.2m
                Vector3 dashPos = new(0f, 3.2f, 0f);
                wind.NotifyPerfectDodge(dashPos, Vector3.right, isDirectional: true, strengthScale: 1.0f, isAerial: true);
                Assert.IsTrue(wind.CurrentAirflowState.HasDodgeImpulse, "Aerial Perfect Dodge must trigger the aerial airflow impulse.");

                Vector3 gustSample = wind.SampleAirflowVelocity(new Vector3(1.5f, 3.2f, 0f));
                Assert.Greater(gustSample.x, 2.5f, "Airflow velocity must push along the aerial Perfect Dodge direction.");

                for (int i = 0; i < 18; i++)
                {
                    Vector3 vel = new(11.5f, 0.25f, i * 0.12f);
                    dashPos += vel * dt;
                    wind.RecordPerfectDashSample(dashPos, vel, floorY: 0f, airborne: true, isPerfectDash: true, dt: dt);
                    wind.StepAndRender(dt, null);
                }

                Assert.GreaterOrEqual(wind.TotalJetWakesSpawned, 2, "Fast aerial Perfect Dodge must spawn opposing silhouette wind lines.");
                Assert.GreaterOrEqual(wind.ActiveJetWakeCount, 1);
                Assert.IsTrue(wind.TryGetFirstJetWakeMidpoint(out Vector3 wakeMidBefore));
                Assert.Greater(wakeMidBefore.y, 2.0f, "Aerial wind formations must occupy the 3D altitude of Niko's aerial trajectory.");

                // End aerial dodge & move far away — already-drawn world geometry must remain 100% stationary!
                Assert.IsTrue(wind.TryGetFirstJetWakeEndpoints(out Vector3 originBefore, out Vector3 tipBefore, out _, out int countBefore, out _, out _));
                Assert.GreaterOrEqual(countBefore, 6, "Progressive drawing must commit world-space points along Niko's aerial arc.");
                for (int i = 0; i < 15; i++)
                {
                    wind.RecordPerfectDashSample(new Vector3(85f + i * 0.5f, 0f, 40f), Vector3.zero, floorY: 0f, airborne: false, isPerfectDash: false, dt: dt);
                    wind.StepAndRender(dt, null);
                }
                Assert.IsTrue(wind.TryGetFirstJetWakeMidpoint(out Vector3 wakeMidAfter));
                Assert.IsTrue(wind.TryGetFirstJetWakeEndpoints(out Vector3 originAfter, out Vector3 tipAfter, out bool drawingAfter, out _, out _, out _));
                Assert.IsFalse(drawingAfter, "Once the aerial dodge ends, the completed wind line must detach into world space.");
                Assert.Less(Vector3.Distance(originBefore, originAfter), 1e-4f,
                    "Previously drawn origin sections must remain strictly stationary in world space.");
                Assert.Less(Vector3.Distance(tipBefore, tipAfter), 1e-4f,
                    "Completed wind-line tip must remain strictly stationary in world space after Niko leaves.");
                Assert.Less(Vector3.Distance(wakeMidBefore, wakeMidAfter), 1e-4f,
                    "Completed wind lines must preserve their exact world-space shape and position.");

                // Advance past fade lifetime -> aerial wind lines fade cleanly to 0
                for (int i = 0; i < 140; i++)
                {
                    wind.StepAndRender(dt, null);
                }
                Assert.AreEqual(0, wind.ActiveJetWakeCount, "Aerial wind lines must fade out completely after detaching.");
            }
            finally
            {
                Object.DestroyImmediate(windGo);
            }
        }

        [Test]
        public void GroundSkidMark_CarvesSubtleHumanFootScuffFromContactFoot_VariesNaturally_PersistsThenFades()
        {
            // 1. Grounded Perfect Skid state classifier (rejects ordinary movement, corkscrew, and aerial states)
            CharacterLocomotionState s = new();
            Assert.IsFalse(FootSkidMarkVfx.IsGroundedPerfectSkidState(s));

            s.Dodging = true;
            s.DodgeIsPerfect = true;
            s.DodgeMode = DodgeMode.DirectionalStep; // Corkscrew Evade is not a grounded skid
            Assert.IsFalse(FootSkidMarkVfx.IsGroundedPerfectSkidState(s));

            s.DodgeMode = DodgeMode.PerfectSkid;
            Assert.IsTrue(FootSkidMarkVfx.IsGroundedPerfectSkidState(s));

            s.Airborne = true;
            Assert.IsFalse(FootSkidMarkVfx.IsGroundedPerfectSkidState(s), "Aerial Perfect Dodges must never generate ground skid marks.");
            s.Airborne = false;

            // Verify human foot-contact weight & sole-flatness evaluation
            Assert.IsTrue(FootSkidMarkVfx.EvaluateFootSkidContact(
                new Vector3(0.3f, 0.03f, 0f), hasToe: true, new Vector3(0.45f, 0.03f, 0f),
                groundY: 0f, maxContactHeight: 0.24f, prevContactPos: Vector3.zero, hadPrev: true,
                minSpeed: 1.6f, dt: 0.05f,
                out _, out _, out _, out float plantedWeight, out float flatSole));
            Assert.IsTrue(FootSkidMarkVfx.EvaluateFootSkidContact(
                new Vector3(0.3f, 0.19f, 0f), hasToe: true, new Vector3(0.45f, 0.30f, 0f),
                groundY: 0f, maxContactHeight: 0.24f, prevContactPos: Vector3.zero, hadPrev: true,
                minSpeed: 1.6f, dt: 0.05f,
                out _, out _, out _, out float skimWeight, out float pitchedSole));
            Assert.Greater(plantedWeight, skimWeight + 0.30f, "Firmly planted foot contact must carry higher friction weight than skimming contact.");
            Assert.Greater(flatSole, pitchedSole + 0.30f, "Flat sole contact must read wider than a pitched heel/toe edge.");

            // 2. Human-shoe scuff appearance, contact-foot carving, natural non-uniform width/pressure, persistence & fade
            GameObject go = new("TestGroundSkidMark");
            try
            {
                FootSkidMarkVfx skid = go.AddComponent<FootSkidMarkVfx>();
                skid.EnsureInitialized();

                // Appearance guard: visible weathered shoe scuff tone (NOT invisible, NOT pitch-black car tire marks)
                Assert.GreaterOrEqual(skid.CoreColor.r, 0.13f, "Skid core color must stay softer than pitch-black car tire rubber.");
                Assert.LessOrEqual(skid.CoreColor.r, 0.24f, "Skid core color must preserve enough contrast to read clearly on light ground.");
                Assert.GreaterOrEqual(skid.PeakOpacity, 0.65f, "Skid opacity must stay clearly visible from the orthographic gameplay camera.");
                Assert.LessOrEqual(skid.PeakOpacity, 0.78f, "Skid opacity must stay softer than heavy opaque tire tracks.");

                float dt = 1f / 60f;
                float groundY = 0f;

                // Short slow skid with ONLY Left foot planted (Right foot lifted)
                Vector3 leftPos = new(0f, 0.14f, -0.15f);
                Vector3 rightPos = new(0f, 0.65f, 0.15f);
                skid.StepDirectFootPositions(skidEligible: false, leftPos, rightPos, groundY, dt, null);
                Assert.AreEqual(0, skid.TotalMarksCreated);

                for (int i = 0; i < 6; i++)
                {
                    leftPos.x += 2.6f * dt;
                    rightPos.x += 2.6f * dt;
                    skid.StepDirectFootPositions(skidEligible: true, leftPos, rightPos, groundY, dt, null);
                }

                Assert.AreEqual(1, skid.LeftFootMarkCount, "Planted sliding Left foot must carve a ground scuff mark.");
                Assert.AreEqual(0, skid.RightFootMarkCount, "Lifted non-contacting Right foot must NEVER carve a ground mark.");
                Assert.IsTrue(skid.TryGetLatestMarkInfo(out Vector3 slowStart, out Vector3 slowEnd, out float slowWidth, out float slowElev, out bool slowRec));
                Assert.IsTrue(slowRec);
                Assert.Greater(slowEnd.x - slowStart.x, 0.15f, "Skid mark must follow the sliding foot's true trajectory.");
                Assert.LessOrEqual(slowElev, 0.04f, "Ground skid mark must hug the ground surface instead of floating above it.");

                // Lift Left foot off ground -> mark immediately seals and stops recording
                leftPos.y = 0.60f;
                skid.StepDirectFootPositions(skidEligible: true, leftPos, rightPos, groundY, dt, null);
                Assert.IsTrue(skid.TryGetLatestMarkInfo(out _, out _, out _, out _, out bool afterLiftRec));
                Assert.IsFalse(afterLiftRec, "Lifting the foot off the ground must immediately stop extending the scuff mark.");

                // Fast sustained diagonal skid on firmly planted Left foot -> thinner human shoe scale with natural variation
                leftPos = new Vector3(4f, 0.04f, 0f);
                rightPos = new Vector3(4f, 0.65f, 0.3f);
                skid.StepDirectFootPositions(skidEligible: false, leftPos, rightPos, groundY, dt, null);
                Vector3 diag = new Vector3(1f, 0f, 1f).normalized;
                for (int i = 0; i < 18; i++)
                {
                    leftPos += diag * (9.5f * dt);
                    rightPos += diag * (9.5f * dt);
                    skid.StepDirectFootPositions(skidEligible: true, leftPos, rightPos, groundY, dt, null);
                }
                Assert.IsTrue(skid.TryGetLatestMarkInfo(out Vector3 fastStart, out Vector3 fastEnd, out float fastWidth, out float fastElev, out _));
                Assert.Greater(fastWidth, slowWidth, "Faster, firmer foot slides must carve a slightly wider friction scuff than light slow slides.");
                Assert.LessOrEqual(fastWidth, 0.15f, "Skid mark width must stay within human shoe-sole proportions (never wide car tire tracks).");
                Assert.Greater(Vector3.Dot((fastEnd - fastStart).normalized, diag), 0.96f, "Diagonal skid mark must trace the contacting foot's trajectory.");
                Assert.LessOrEqual(fastElev, 0.04f);

                Assert.IsTrue(skid.TryGetLatestMarkProfile(out float minW, out float maxW, out float minP, out float maxP, out int ptCount));
                Assert.GreaterOrEqual(ptCount, 8);
                Assert.Greater(maxW - minW, 0.006f, "Human foot scuff width must vary organically along the slide instead of forming a uniform streak.");
                Assert.Greater(maxP - minP, 0.06f, "Human foot scuff opacity/pressure must vary organically along the slide.");

                // End skid -> mark persists visibly on the ground for hold duration after Niko moves away
                skid.StepDirectFootPositions(skidEligible: false, new Vector3(30f, 0.08f, 30f), new Vector3(30f, 0.08f, 30f), groundY, 0.50f, null);
                Assert.GreaterOrEqual(skid.ActiveMarkCount, 1, "Finished scuff marks must remain grounded after Niko moves away.");

                // Advance past hold + fade duration -> all skid marks naturally fade away completely to 0
                for (int i = 0; i < 20; i++)
                {
                    skid.StepDirectFootPositions(skidEligible: false, new Vector3(30f, 0.08f, 30f), new Vector3(30f, 0.08f, 30f), groundY, 0.20f, null);
                }
                Assert.AreEqual(0, skid.ActiveMarkCount, "Skid marks must fade out completely after hold + fade duration.");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void ProgressiveSilhouetteWindLines_OriginateFromBodyEdges_StayStationaryInWorldSpace_CurveWithMomentum_AndScaleByAerialDodgeSpeed()
        {
            // 1. Aerial-dodge-only tier classifier: grounded jog, evolved sprint, ordinary jump, and grounded Perfect Dodge ALL return None;
            //    slower aerial dodge -> SubtleAerial; faster aerial dodge -> PerfectDash
            CharacterLocomotionState state = new();
            Assert.AreEqual(WindFormationTier.None, StylizedWindRibbons.ClassifyFormationTier(state, speed: 4.0f, 1.6f, 7.4f, out _),
                "Normal grounded jog must stay completely clean with zero character-drawn wind lines.");

            state.Airborne = true;
            state.JumpAirborne = true;
            Assert.AreEqual(WindFormationTier.None, StylizedWindRibbons.ClassifyFormationTier(state, speed: 5.5f, 1.6f, 7.4f, out _),
                "Ordinary non-dodge jumps must NOT generate aerial dodge wind lines.");

            state.Airborne = false;
            state.JumpAirborne = false;
            state.GaitEvolved = true;
            Assert.AreEqual(WindFormationTier.None, StylizedWindRibbons.ClassifyFormationTier(state, speed: 9.2f, 1.6f, 7.4f, out _),
                "Grounded Evolved Sprint must NOT generate aerial dodge wind lines.");

            state.GaitEvolved = false;
            state.Dodging = true;
            state.DodgeIsPerfect = true;
            state.DodgeMode = DodgeMode.PerfectSkid;
            Assert.AreEqual(WindFormationTier.None, StylizedWindRibbons.ClassifyFormationTier(state, speed: 11.0f, 1.6f, 7.4f, out _),
                "Grounded Perfect Dodge must NOT generate aerial wind lines.");

            state.Dodging = false;
            state.DodgeIsPerfect = false;
            state.Rolling = true;
            state.RollAirCorkscrew = true;
            state.RollAirCorkscrewStage = AirCorkscrewStage.Loop;
            Assert.AreEqual(WindFormationTier.SubtleAerial, StylizedWindRibbons.ClassifyFormationTier(state, speed: 4.2f, 1.6f, 7.4f, out bool slowAirDodge));
            Assert.IsTrue(slowAirDodge);
            Assert.AreEqual(WindFormationTier.PerfectDash, StylizedWindRibbons.ClassifyFormationTier(state, speed: 12.0f, 1.6f, 7.4f, out bool fastAirDodge));
            Assert.IsTrue(fastAirDodge);

            // 2. Silhouette anchor resolution on a live CharacterRigController places origins right along Niko's outer shoulders, arms, torso & legs
            GameObject rigRoot = new("TestSilhouetteRigRoot");
            GameObject windGo = new("TestProgressiveWind");
            try
            {
                GameObject armRoot = new("Armature");
                armRoot.transform.SetParent(rigRoot.transform, false);
                Transform MakeBone(string name, Vector3 localPos)
                {
                    GameObject b = new(name);
                    b.transform.SetParent(armRoot.transform, false);
                    b.transform.localPosition = localPos;
                    return b.transform;
                }

                MakeBone("Spine1", new Vector3(0f, 1.05f, 0f));
                MakeBone("Spine2", new Vector3(0f, 1.24f, 0f));
                Transform lShoulder = MakeBone("LeftArm", new Vector3(-0.22f, 1.38f, 0f));
                Transform rShoulder = MakeBone("RightArm", new Vector3(0.22f, 1.38f, 0f));
                Transform lArm = MakeBone("LeftForeArm", new Vector3(-0.36f, 1.12f, 0f));
                Transform rArm = MakeBone("RightForeArm", new Vector3(0.36f, 1.12f, 0f));
                Transform lLeg = MakeBone("LeftLeg", new Vector3(-0.14f, 0.50f, 0f));
                Transform rLeg = MakeBone("RightLeg", new Vector3(0.14f, 0.50f, 0f));

                CharacterRigController rig = rigRoot.AddComponent<CharacterRigController>();
                rig.Configure(armRoot.transform, null, null, null, null, null);

                rigRoot.transform.position = new Vector3(3f, 2.0f, 2f);
                Vector3 lsOrigin = StylizedWindRibbons.ResolveSilhouetteAnchorWorldPos(WindSilhouetteAnchor.LeftShoulder, rigRoot.transform.position, Vector3.forward, rig);
                Vector3 rsOrigin = StylizedWindRibbons.ResolveSilhouetteAnchorWorldPos(WindSilhouetteAnchor.RightShoulder, rigRoot.transform.position, Vector3.forward, rig);
                Vector3 laOrigin = StylizedWindRibbons.ResolveSilhouetteAnchorWorldPos(WindSilhouetteAnchor.LeftArmOuter, rigRoot.transform.position, Vector3.forward, rig);
                Vector3 rlOrigin = StylizedWindRibbons.ResolveSilhouetteAnchorWorldPos(WindSilhouetteAnchor.RightLegOuter, rigRoot.transform.position, Vector3.forward, rig);

                Assert.Less(lsOrigin.x, lShoulder.position.x - 0.08f, "LeftShoulder anchor must originate outside Niko's left shoulder silhouette edge.");
                Assert.Greater(rsOrigin.x, rShoulder.position.x + 0.08f, "RightShoulder anchor must originate outside Niko's right shoulder silhouette edge.");
                Assert.Less(laOrigin.x, lArm.position.x - 0.06f, "LeftArmOuter anchor must originate outside Niko's left arm silhouette edge.");
                Assert.Greater(rlOrigin.x, rLeg.position.x + 0.06f, "RightLegOuter anchor must originate outside Niko's right leg silhouette edge.");
                Assert.Less(Vector3.Distance(lsOrigin, lShoulder.position), 0.30f, "Silhouette anchor must hug Niko's body edge rather than floating far away.");
                Assert.Less(Vector3.Distance(rlOrigin, rLeg.position), 0.30f);

                // 3. Progressive world-space drawing during a sharp 90-deg aerial dodge turn (+X -> +Z):
                //    - Previously drawn points stay 100% stationary in world space while the tip follows Niko's silhouette
                //    - Early segment preserves +X heading while newly formed segment bends cleanly along +Z!
                StylizedWindRibbons wind = windGo.AddComponent<StylizedWindRibbons>();
                wind.EnsureInitialized();

                float dt = 1f / 60f;
                rigRoot.transform.position = new Vector3(0f, 2.5f, 0f);
                for (int i = 0; i < 6; i++)
                {
                    Vector3 vel = Vector3.right * 10.5f;
                    rigRoot.transform.position += vel * dt;
                    wind.RecordActorMotionSample(rigRoot.transform.position, vel, floorY: 0f, WindFormationTier.PerfectDash, airborne: true, dt: dt, rig: rig);
                    wind.StepAndRender(dt, null);
                }

                Assert.GreaterOrEqual(wind.ActiveDrawingCount, 1, "Aerial dodge movement must actively draw a silhouette wind line.");
                Assert.IsTrue(wind.TryGetFirstJetWakeEndpoints(out Vector3 drawnOriginInitial, out Vector3 drawnTipEarly, out bool drawingEarly, out int countEarly, out _, out _));
                Assert.IsTrue(drawingEarly);
                Assert.GreaterOrEqual(countEarly, 3);

                // Bank sharply 90 degrees onto +Z for 10 more frames in midair
                for (int i = 0; i < 10; i++)
                {
                    Vector3 vel = Vector3.forward * 10.5f;
                    rigRoot.transform.position += vel * dt;
                    wind.RecordActorMotionSample(rigRoot.transform.position, vel, floorY: 0f, WindFormationTier.PerfectDash, airborne: true, dt: dt, rig: rig);
                    wind.StepAndRender(dt, null);
                }

                Assert.IsTrue(wind.TryGetFirstJetWakeEndpoints(out Vector3 drawnOriginAfterTurn, out Vector3 drawnTipAfterTurn, out _, out int countAfterTurn, out _, out _));
                Assert.Less(Vector3.Distance(drawnOriginInitial, drawnOriginAfterTurn), 1e-4f,
                    "Previously drawn origin point must remain 100% stationary in world space while Niko moves and turns!");
                Assert.Greater(countAfterTurn, countEarly, "Continued aerial dodge motion must progressively commit new world-space curve points.");
                Assert.Greater(drawnTipAfterTurn.z - drawnTipEarly.z, 0.8f,
                    "Newly formed portion must progressively follow Niko's silhouette along the new +Z turn direction.");

                Vector3[] pts = new Vector3[64];
                int nPts = wind.CopyFirstJetWakeDrawPoints(pts);
                Assert.GreaterOrEqual(nPts, 8);
                Vector3 earlyDir = (pts[3] - pts[0]).normalized;
                Vector3 lateDir = (pts[nPts - 1] - pts[nPts - 4]).normalized;
                Assert.Greater(Vector3.Dot(earlyDir, Vector3.right), 0.75f, "Early frozen world-space section must preserve original +X trajectory.");
                Assert.Greater(Vector3.Dot(lateDir, Vector3.forward), 0.75f, "Newly drawn section must curve smoothly into the +Z momentum change.");

                // Validate projection & readability from Pixel_Pass's actual angled orthographic gameplay camera (yaw=225, pitch=45.71)
                Quaternion gameCamRot = CameraOrbitMath.ComputeOrbitRotation(225f, CameraOrbitMath.DefaultPitchDegrees, Vector3.zero);
                Vector3 camRight = gameCamRot * Vector3.right;
                Vector3 camUp = gameCamRot * Vector3.up;
                Vector2 ProjectOrtho(Vector3 worldPt) => new(Vector3.Dot(worldPt, camRight), Vector3.Dot(worldPt, camUp));

                Vector2 earlyScreenDir = (ProjectOrtho(pts[3]) - ProjectOrtho(pts[0])).normalized;
                Vector2 lateScreenDir = (ProjectOrtho(pts[nPts - 1]) - ProjectOrtho(pts[nPts - 4])).normalized;
                Assert.Less(Vector2.Dot(earlyScreenDir, lateScreenDir), 0.80f,
                    "90-deg aerial directional turn must read as a clear, curved screen-space bend from the 45.71-deg orthographic gameplay camera.");
                for (int k = 1; k < nPts; k++)
                {
                    Vector2 segScreen = ProjectOrtho(pts[k]) - ProjectOrtho(pts[k - 1]);
                    Assert.Greater(segScreen.magnitude, 0.01f,
                        "Every committed world-space segment must retain non-degenerate screen-space length for Stylized/Wind Ribbon extrusion.");
                }

                // 4. Aerial dodge speed scaling: slower aerial dodge (SubtleAerial) < faster aerial dodge (PerfectDash),
                //    plus orthographic camera upward arc validation during an ascending aerial Perfect Dodge!
                GameObject subtleGo = new("TestSubtleAerialDodgeWind");
                GameObject fastGo = new("TestFastAerialDodgeWind");
                try
                {
                    StylizedWindRibbons subtleWind = subtleGo.AddComponent<StylizedWindRibbons>();
                    StylizedWindRibbons fastWind = fastGo.AddComponent<StylizedWindRibbons>();
                    subtleWind.EnsureInitialized();
                    fastWind.EnsureInitialized();

                    Vector3 pSubtle = new(0f, 2.2f, 0f);
                    Vector3 pFast = new(0f, 2.5f, 0f);
                    fastWind.NotifyPerfectDodge(pFast, Vector3.right, isDirectional: true, strengthScale: 1.15f, isAerial: true);
                    for (int i = 0; i < 8; i++)
                    {
                        pSubtle += new Vector3(3.6f, 0.6f, 0f) * dt;
                        subtleWind.RecordActorMotionSample(pSubtle, new Vector3(3.6f, 0.6f, 0f), 0f, WindFormationTier.SubtleAerial, airborne: true, dt: dt, rig: null);
                        subtleWind.StepAndRender(dt, null);

                        pFast += new Vector3(12.0f, 5.5f, 2.5f) * dt;
                        fastWind.RecordActorMotionSample(pFast, new Vector3(12.0f, 5.5f, 2.5f), 0f, WindFormationTier.PerfectDash, airborne: true, dt: dt, rig: null);
                        fastWind.StepAndRender(dt, null);
                    }

                    Assert.IsTrue(subtleWind.TryGetFirstJetWakeEndpoints(out _, out _, out _, out _, out float subtleW, out float subtleOp));
                    Assert.IsTrue(fastWind.TryGetFirstJetWakeEndpoints(out Vector3 airOrigin, out Vector3 airTip, out _, out _, out float fastW, out float fastOp));
                    Assert.Less(subtleW, fastW, "Slower aerial dodges must produce thinner/subtler wind lines than faster aerial dodges.");
                    Assert.Less(subtleOp, fastOp, "Slower aerial dodges must produce softer/subtler wind lines than faster aerial dodges.");
                    Assert.GreaterOrEqual(fastWind.ActiveDrawingCount, 2, "Fast aerial Perfect Dodge must actively draw opposing silhouette-edge lines.");

                    Vector2 airOriginScreen = ProjectOrtho(airOrigin);
                    Vector2 airTipScreen = ProjectOrtho(airTip);
                    Assert.Greater(airTipScreen.y - airOriginScreen.y, 0.30f,
                        "Ascending aerial Perfect Dodge wind lines must visibly trace upward across the 45.71-deg orthographic gameplay camera.");

                    // 5. Regression: Player/PlayerModel hierarchy resolution & multi-direction aerial Perfect Dodge continuity
                    //    (moderate 4.2 m/s AirEvade / Twist Flip speed must stay continuously drawing past 0.12s in every direction!)
                    GameObject playerParent = new("TestPlayerRoot");
                    GameObject modelChild = new("PlayerModel");
                    modelChild.transform.SetParent(playerParent.transform, false);
                    GameObject multiDirWindGo = new("TestMultiDirAerialWind");
                    try
                    {
                        playerParent.AddComponent<CharacterLocomotionController>();
                        StylizedWindRibbons multiWind = multiDirWindGo.AddComponent<StylizedWindRibbons>();
                        multiWind.EnsureInitialized();
                        multiWind.SetFocusTarget(modelChild.transform);
                        Assert.IsTrue(multiWind.HasResolvedLocomotion,
                            "StylizedWindRibbons must walk up from a child FollowTarget (PlayerModel) to resolve CharacterLocomotionController on Player.");

                        Vector3[] testDirs =
                        {
                            Vector3.right,
                            Vector3.left,
                            Vector3.forward,
                            Vector3.back,
                            new Vector3(1f, 0.3f, -1f).normalized,
                            Vector3.zero, // Non-directional upward aerial Perfect Jump
                        };
                        foreach (Vector3 dir in testDirs)
                        {
                            Vector3 startPos = new(0f, 3.0f, 0f);
                            Vector3 vel = dir.sqrMagnitude > 0.01f ? dir * 4.4f : new Vector3(0f, 5.2f, -1.8f);
                            int beforeSpawns = multiWind.TotalJetWakesSpawned;
                            multiWind.NotifyPerfectDodge(startPos, dir, isDirectional: dir.sqrMagnitude > 0.01f, strengthScale: 1.0f, isAerial: true);
                            Vector3 cur = startPos;
                            for (int f = 0; f < 14; f++) // 0.23s — past prior 0.12s tier-drop detach bug!
                            {
                                cur += vel * dt;
                                multiWind.RecordPerfectDashSample(cur, vel, floorY: 0f, airborne: true, isPerfectDash: true, dt: dt);
                                multiWind.StepAndRender(dt, null);
                            }
                            Assert.Greater(multiWind.TotalJetWakesSpawned, beforeSpawns,
                                $"Aerial Perfect Dodge in direction {dir} must spawn silhouette wind lines.");
                            Assert.GreaterOrEqual(multiWind.ActiveJetWakeCount, 1,
                                $"Aerial Perfect Dodge wind lines in direction {dir} must remain visible during midair motion.");
                        }
                    }
                    finally
                    {
                        Object.DestroyImmediate(multiDirWindGo);
                        Object.DestroyImmediate(playerParent);
                    }
                }
                finally
                {
                    Object.DestroyImmediate(subtleGo);
                    Object.DestroyImmediate(fastGo);
                }
            }
            finally
            {
                Object.DestroyImmediate(rigRoot);
                Object.DestroyImmediate(windGo);
            }
        }
    }
}
