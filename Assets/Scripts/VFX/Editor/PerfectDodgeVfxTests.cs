using System.Collections.Generic;
using Niko.Locomotion;
using NUnit.Framework;
using Stylized.Vfx;
using UnityEngine;

namespace Stylized.Vfx.Tests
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
            NikoLocoConfig cfg = ScriptableObject.CreateInstance<NikoLocoConfig>();
            NikoAnimationLibrary lib = ScriptableObject.CreateInstance<NikoAnimationLibrary>();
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
                SpyVfxModule spy = new();
                director.RegisterModule(spy);

                NikoLocoState state = new() { LockTargetActive = true, LockTargetPos = new Vector3(0f, 1.5f, 6f) };
                PoseInertiaBridge inertia = new();
                NikoStrideClock clock = new(inertia, state, lib);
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
                Assert.AreEqual(NikoDodgeMode.DodgeRoll, state.DodgeMode);
                Assert.AreEqual(0, director.ActiveAfterimageCount, "Ordinary DodgeRoll must not spawn an afterimage.");
                Assert.AreEqual(0, director.ActiveCharacterSmearCount, "Ordinary DodgeRoll must not spawn character smear.");
                Assert.AreEqual(0, director.ActiveSpeedLineBurstCount, "Ordinary DodgeRoll must not spawn speed lines.");
                Assert.AreEqual(0, director.ActiveSmokeBurstCount, "Ordinary DodgeRoll must not spawn an explosive Perfect Dodge smoke burst.");
                dodge.Cancel();

                Assert.IsTrue(dodge.Request(null, rootGo.transform, focus, Vector3.zero, hasLockTarget: true, threat, null, null));
                Assert.AreEqual(NikoDodgeMode.CenterBlock, state.DodgeMode);
                Assert.AreEqual(0, director.ActiveAfterimageCount, "CenterBlock must not spawn Perfect Dodge VFX.");
                dodge.Cancel();

                state.OpenPerfectDodgeFollowUp(1.45f);
                Assert.IsTrue(dodge.Request(null, rootGo.transform, focus, Vector3.left, hasLockTarget: true, threat, null, null));
                Assert.AreEqual(NikoDodgeMode.PerfectMacaco, state.DodgeMode);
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
                    Assert.AreEqual(1, director.ActiveSmokeBurstCount, $"Directional Perfect Dodge ({dodgeDir}) must trigger an explosive smoke burst.");
                    Assert.AreEqual(1, spy.Received.Count, "Custom registered IPerfectDodgeVfxModule must receive confirmed Perfect Dodge events.");
                    Assert.IsTrue(spy.Received[0].IsDirectional);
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
                Assert.AreEqual(1, director.ActiveSmokeBurstCount,
                    "Non-directional Perfect Dodge must still emit an outward radial explosive smoke burst.");
                Assert.IsFalse(spy.Received[0].IsDirectional);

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
                Assert.LessOrEqual(director.ActiveSmokeBurstCount, vfxCfg.smokeBurst.burstPoolSize,
                    "Repeated Perfect Dodges must recycle pooled smoke bursts without unbounded accumulation.");

                // Advance past max lifetime -> all active VFX must expire cleanly to 0
                for (int i = 0; i < 60; i++)
                {
                    director.StepAndRender(1f / 60f, null);
                }
                Assert.AreEqual(0, director.ActiveAfterimageCount, "All afterimages must expire and clean up cleanly.");
                Assert.AreEqual(0, director.ActiveCharacterSmearCount, "Character smear must expire cleanly.");
                Assert.AreEqual(0, director.ActiveSpeedLineBurstCount, "All speed-line bursts must expire and clean up cleanly.");
                Assert.AreEqual(0, director.ActiveSmokeBurstCount, "Explosive smoke bursts must disperse and expire completely with zero lingering steam.");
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
            Assert.IsFalse(PerfectDodgeAfterimageModule.ShouldIncludeRenderer("Niko_Eye_L", "Stylized/Niko Eyes"));
            Assert.IsFalse(PerfectDodgeAfterimageModule.ShouldIncludeRenderer("NikoHitboxes", "Stylized/Debug Wireframe"));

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
        public void EnvironmentalWindRibbons_FormDetachedJetWakeAlongPerfectDashPath_AndCoupleWithExplosiveSmokeBurst()
        {
            // 1. State classifier: grounded & aerial Perfect Dashes qualify; normal locomotion / non-perfect dodge do not
            NikoLocoState s = new();
            Assert.IsFalse(StylizedWindRibbons.IsPerfectDashState(s, out _));

            s.Dodging = true;
            s.DodgeIsPerfect = true;
            s.DodgeMode = NikoDodgeMode.PerfectSkid;
            Assert.IsTrue(StylizedWindRibbons.IsPerfectDashState(s, out bool skidAirborne));
            Assert.IsFalse(skidAirborne);

            s.Dodging = false;
            s.Rolling = true;
            s.RollAirCorkscrew = true;
            Assert.IsTrue(StylizedWindRibbons.IsPerfectDashState(s, out bool corkAirborne));
            Assert.IsTrue(corkAirborne);

            s.Rolling = false;
            s.RollAirCorkscrew = false;
            s.CounterAttacking = true;
            Assert.IsTrue(StylizedWindRibbons.IsPerfectDashState(s, out bool counterAirborne));
            Assert.IsTrue(counterAirborne);

            // 2. Jet-wake environmental wind spawns along Niko's traveled path and remains completely detached afterward
            GameObject windGo = new("TestEnvironmentalWind");
            GameObject actorGo = new("TestSmokeActor");
            PerfectDodgeVfxConfig cfg = ScriptableObject.CreateInstance<PerfectDodgeVfxConfig>();
            try
            {
                StylizedWindRibbons wind = windGo.AddComponent<StylizedWindRibbons>();
                wind.EnsureInitialized();

                // Simulate an aerial curved Perfect Dash traveling along +X/+Z at y = 3.2m
                Vector3 dashPos = new(0f, 3.2f, 0f);
                wind.NotifyPerfectDodge(dashPos, Vector3.right, isDirectional: true, strengthScale: 1.0f);
                Assert.IsTrue(wind.CurrentAirflowState.HasDodgeImpulse, "Perfect Dodge must trigger an environmental airflow impulse.");

                Vector3 gustSample = wind.SampleAirflowVelocity(new Vector3(1.5f, 3.2f, 0f));
                Assert.Greater(gustSample.x, 2.5f, "Shared airflow velocity must push strongly along the Perfect Dodge direction.");

                float dt = 1f / 60f;
                for (int i = 0; i < 18; i++)
                {
                    Vector3 vel = new(11.5f, 0.25f, i * 0.12f);
                    dashPos += vel * dt;
                    wind.RecordPerfectDashSample(dashPos, vel, floorY: 0f, airborne: true, isPerfectDash: true, dt: dt);
                    wind.StepAndRender(dt, null);
                }

                Assert.GreaterOrEqual(wind.TotalJetWakesSpawned, 2, "Fast aerial Perfect Dash must spawn flanking environmental jet-wake wind formations.");
                Assert.GreaterOrEqual(wind.ActiveJetWakeCount, 1);
                Assert.IsTrue(wind.TryGetFirstJetWakeMidpoint(out Vector3 wakeMidBefore));
                Assert.Greater(wakeMidBefore.y, 2.0f, "Aerial jet-wake wind formations must occupy the 3D altitude behind Niko's aerial trajectory.");

                // End dash and move far away — already-emitted wind formations must stay in the environment and NEVER track Niko!
                for (int i = 0; i < 15; i++)
                {
                    wind.RecordPerfectDashSample(new Vector3(85f + i * 0.5f, 0f, 40f), Vector3.zero, floorY: 0f, airborne: false, isPerfectDash: false, dt: dt);
                    wind.StepAndRender(dt, null);
                }
                Assert.IsTrue(wind.TryGetFirstJetWakeMidpoint(out Vector3 wakeMidAfter));
                Assert.Less(Vector3.Distance(wakeMidBefore, wakeMidAfter), 3.0f,
                    "Emitted jet-wake wind lines must remain suspended in the environment where Niko passed, never following Niko.");

                // 3. Directional smoke-and-wind shockwave barrier surges along a diagonal dash direction, stays compact, never trails Niko, and cleans up rapidly
                PerfectDodgeSmokeBurstModule smoke = new(cfg.smokeBurst);
                try
                {
                    Vector3 diagDir = new Vector3(1f, 0f, 1f).normalized;
                    smoke.Trigger(new PerfectDodgeEvent(
                        actorGo.transform,
                        Vector3.zero,
                        Quaternion.identity,
                        diagDir,
                        isDirectional: true,
                        expectedDuration: 0.45f,
                        attackId: 42,
                        activatedDodgeDrive: true));

                    int expectedPuffs = cfg.smokeBurst.billowCount + cfg.smokeBurst.fleckCount;
                    Assert.LessOrEqual(expectedPuffs, 10, "Controlled directional shockwave must keep puff count compact (no heavy smoke cloud clutter).");
                    Assert.AreEqual(1, smoke.ActiveCount);
                    Assert.AreEqual(1, smoke.ActiveBarrierCount, "Directional Perfect Dash must spawn the curved 3D smoke-and-wind shockwave barrier.");
                    Assert.AreEqual(expectedPuffs, smoke.ActivePuffCount);

                    // Move actor far away while stepping — shockwave must surge strictly along diagDir and NEVER spawn trailing smoke
                    for (int i = 0; i < 10; i++)
                    {
                        actorGo.transform.position += diagDir * 0.40f;
                        wind.StepAndRender(dt, null);
                        smoke.TickAndRender(dt, null, 0);
                    }
                    Assert.AreEqual(1, smoke.TotalBurstsSpawned, "Moving after a Perfect Dash must NEVER spawn continuous smoke trails.");
                    Assert.IsTrue(smoke.TryGetActiveShockwaveCentroid(out Vector3 shockOrigin, out Vector3 barrierApex, out Vector3 avgPuffPos));
                    Vector3 barrierDelta = barrierApex - shockOrigin;
                    barrierDelta.y = 0f;
                    Vector3 puffDelta = avgPuffPos - shockOrigin;
                    puffDelta.y = 0f;
                    Assert.Greater(barrierDelta.magnitude, 1.0f, "Shockwave barrier must visibly surge forward from the dash origin.");
                    Assert.Greater(Vector3.Dot(barrierDelta.normalized, diagDir), 0.90f,
                        "Directional smoke shockwave barrier must expand directly along Niko's dash direction (including diagonals).");
                    Assert.Greater(Vector3.Dot(puffDelta.normalized, diagDir), 0.65f,
                        "Sculpted shockwave smoke billows must expand directionally forward rather than forming a symmetric round cloud.");

                    // Advance past short shockwave lifetime -> barrier & puffs break apart cleanly to 0
                    for (int i = 0; i < 120; i++)
                    {
                        wind.StepAndRender(dt, null);
                        smoke.TickAndRender(dt, null, 0);
                    }
                    Assert.AreEqual(0, smoke.ActiveCount);
                    Assert.AreEqual(0, smoke.ActiveBarrierCount);
                    Assert.AreEqual(0, smoke.ActivePuffCount);
                    Assert.AreEqual(0, wind.ActiveJetWakeCount, "Jet-wake wind lines must expire cleanly after dispersing.");

                    // Directionless Perfect Dodge must NOT spawn a directional barrier wall
                    smoke.Trigger(new PerfectDodgeEvent(
                        actorGo.transform,
                        Vector3.zero,
                        Quaternion.identity,
                        Vector3.zero,
                        isDirectional: false,
                        expectedDuration: 0.35f,
                        attackId: 43,
                        activatedDodgeDrive: false));
                    Assert.AreEqual(0, smoke.ActiveBarrierCount, "Directionless dodge must not spawn a directional wall barrier.");
                    Assert.LessOrEqual(smoke.ActivePuffCount, 6);
                }
                finally
                {
                    smoke.Dispose();
                }
            }
            finally
            {
                Object.DestroyImmediate(windGo);
                Object.DestroyImmediate(actorGo);
                Object.DestroyImmediate(cfg);
            }
        }

        [Test]
        public void GroundSkidMark_CarvesDarkSurfaceConformingLineFromContactFoot_ScalesWithSpeed_PersistsThenFades()
        {
            // 1. Grounded Perfect Skid state classifier (rejects ordinary movement, corkscrew, and aerial states)
            NikoLocoState s = new();
            Assert.IsFalse(NikoSkidFootTrailVfx.IsGroundedPerfectSkidState(s));

            s.Dodging = true;
            s.DodgeIsPerfect = true;
            s.DodgeMode = NikoDodgeMode.DirectionalStep; // Corkscrew Evade is not a grounded skid
            Assert.IsFalse(NikoSkidFootTrailVfx.IsGroundedPerfectSkidState(s));

            s.DodgeMode = NikoDodgeMode.PerfectSkid;
            Assert.IsTrue(NikoSkidFootTrailVfx.IsGroundedPerfectSkidState(s));

            s.Airborne = true;
            Assert.IsFalse(NikoSkidFootTrailVfx.IsGroundedPerfectSkidState(s), "Aerial Perfect Dashes must never generate ground skid marks.");
            s.Airborne = false;

            // 2. Contact-foot trajectory carving, surface conformity, force-scaled width, persistence, and gradual fade
            GameObject go = new("TestGroundSkidMark");
            try
            {
                NikoSkidFootTrailVfx skid = go.AddComponent<NikoSkidFootTrailVfx>();
                skid.EnsureInitialized();

                float dt = 1f / 60f;
                float groundY = 0f;

                // Short slow skid with ONLY Left foot planted (Right foot lifted)
                Vector3 leftPos = new(0f, 0.08f, -0.15f);
                Vector3 rightPos = new(0f, 0.65f, 0.15f);
                skid.StepDirectFootPositions(skidEligible: false, leftPos, rightPos, groundY, dt, null);
                Assert.AreEqual(0, skid.TotalMarksCreated);

                for (int i = 0; i < 6; i++)
                {
                    leftPos.x += 2.6f * dt;
                    rightPos.x += 2.6f * dt;
                    skid.StepDirectFootPositions(skidEligible: true, leftPos, rightPos, groundY, dt, null);
                }

                Assert.AreEqual(1, skid.LeftFootMarkCount, "Planted sliding Left foot must carve a ground skid mark.");
                Assert.AreEqual(0, skid.RightFootMarkCount, "Lifted non-contacting Right foot must NEVER carve a ground mark.");
                Assert.IsTrue(skid.TryGetLatestMarkInfo(out Vector3 slowStart, out Vector3 slowEnd, out float slowWidth, out float slowElev, out bool slowRec));
                Assert.IsTrue(slowRec);
                Assert.Greater(slowEnd.x - slowStart.x, 0.15f, "Skid mark must follow the sliding foot's true trajectory.");
                Assert.LessOrEqual(slowElev, 0.04f, "Ground skid mark must hug the ground surface instead of floating above it.");

                // Lift Left foot off ground -> mark immediately seals and stops recording
                leftPos.y = 0.60f;
                skid.StepDirectFootPositions(skidEligible: true, leftPos, rightPos, groundY, dt, null);
                Assert.IsTrue(skid.TryGetLatestMarkInfo(out _, out _, out _, out _, out bool afterLiftRec));
                Assert.IsFalse(afterLiftRec, "Lifting the foot off the ground must immediately stop extending the skid mark.");

                // Fast sustained diagonal skid on Left foot -> thicker mark than slow light skid
                leftPos = new Vector3(4f, 0.08f, 0f);
                rightPos = new Vector3(4f, 0.65f, 0.3f);
                skid.StepDirectFootPositions(skidEligible: false, leftPos, rightPos, groundY, dt, null);
                Vector3 diag = new Vector3(1f, 0f, 1f).normalized;
                for (int i = 0; i < 16; i++)
                {
                    leftPos += diag * (9.5f * dt);
                    rightPos += diag * (9.5f * dt);
                    skid.StepDirectFootPositions(skidEligible: true, leftPos, rightPos, groundY, dt, null);
                }
                Assert.IsTrue(skid.TryGetLatestMarkInfo(out Vector3 fastStart, out Vector3 fastEnd, out float fastWidth, out float fastElev, out _));
                Assert.Greater(fastWidth, slowWidth, "Faster, sustained skids must carve a visibly thicker friction mark.");
                Assert.Greater(Vector3.Dot((fastEnd - fastStart).normalized, diag), 0.98f, "Diagonal skid mark must trace the exact diagonal foot trajectory.");
                Assert.LessOrEqual(fastElev, 0.04f);

                // End skid -> mark persists visibly on the ground for hold duration after Niko moves away
                skid.StepDirectFootPositions(skidEligible: false, new Vector3(30f, 0.08f, 30f), new Vector3(30f, 0.08f, 30f), groundY, 0.60f, null);
                Assert.GreaterOrEqual(skid.ActiveMarkCount, 1, "Finished skid marks must remain on the ground after Niko moves away.");

                // Advance past hold + fade duration -> all skid marks gradually fade away completely to 0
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
    }
}
