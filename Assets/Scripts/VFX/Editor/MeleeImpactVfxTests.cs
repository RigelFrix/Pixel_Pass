using System.IO;
using System.Text.RegularExpressions;
using EtherealStar.Locomotion;
using NUnit.Framework;
using EtherealStar.Vfx;
using UnityEngine;
using EtherealStar.CameraRig;
using EtherealStar.Combat;
using EtherealStar.DevGym;
using EtherealStar.ScreenImpact;

namespace EtherealStar.Vfx.Tests
{
    public sealed class MeleeImpactVfxTests
    {
        [Test]
        public void ProceduralCollisionImpact_AdvancesContinuouslyWithBothActors_AndClearsCleanly()
        {
            ScreenImpactFrameState.Clear();
            GameObject camGo = new("TestOrthoCam");
            GameObject dirGo = new("TestScreenImpactDirector");
            GameObject attackerGo = new("Niko_Body");
            GameObject targetGo = new("Enemy_Chassis");
            Mesh dummyMesh = BuildDummyMesh();
            ScreenImpactPreset preset = ScreenImpactPreset.CreateRuntimeAnimePunchDefault();

            try
            {
                Camera cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = 7f;
                cam.aspect = 16f / 9f;
                cam.transform.rotation = CameraOrbitMath.ComputeOrbitRotation(225f, CameraOrbitMath.DefaultPitchDegrees, Vector3.zero);
                cam.transform.position = -(cam.transform.forward * 25f);

                attackerGo.AddComponent<MeshFilter>().sharedMesh = dummyMesh;
                MeshRenderer attackerRenderer = attackerGo.AddComponent<MeshRenderer>();
                targetGo.AddComponent<MeshFilter>().sharedMesh = dummyMesh;
                MeshRenderer targetRenderer = targetGo.AddComponent<MeshRenderer>();

                ScreenImpactDirector director = dirGo.AddComponent<ScreenImpactDirector>();

                Assert.AreEqual(1, preset.Flashes.Count, "Default procedural collision preset uses one continuous expressive kinetic step.");
                Assert.AreEqual(ScreenImpactAnimeStage.ProceduralCollision, preset.Flashes[0].animeStage);
                Assert.AreEqual(ScreenImpactProceduralStyle.Auto, preset.Flashes[0].animeProceduralStyle);
                Assert.IsTrue(preset.Flashes[0].animeSubjectSilhouetteOnly);

                var ctx = new ScreenImpactCollisionContext
                {
                    ContactWorldPos = new Vector3(0.4f, 1.3f, 0f),
                    ImpactDirection = Vector3.right,
                    AttackerWorldPos = new Vector3(-0.6f, 1.1f, 0f),
                    TargetWorldPos = new Vector3(1.1f, 1.3f, 0f),
                    TargetForward = Vector3.left,
                    TargetWorldRadius = 1.2f,
                    Intensity = 1.18f,
                    ProceduralSeed = 7.42f,
                    StyleOverride = -1,
                    AttackerRenderers = new Renderer[] { attackerRenderer },
                    TargetRenderers = new Renderer[] { targetRenderer }
                };

                director.PlayCollision(preset, in ctx);
                Assert.IsTrue(director.IsPlaying);

                // Phase 1: Contact Compression & Ignition (u ~ 0.06)
                director.Step(0.018f);
                Assert.IsTrue(ScreenImpactFrameState.IsActive);
                Assert.AreEqual(ScreenImpactAnimeStage.ProceduralCollision, ScreenImpactFrameState.AnimeStage);
                Assert.IsTrue(ScreenImpactFrameState.SubjectSilhouetteOnly);
                Assert.IsFalse(ScreenImpactFrameState.SilhouetteFloor,
                    "Procedural dual-actor silhouette must never enable legacy full-scene SilhouetteFloor.");
                Assert.AreEqual(1, ScreenImpactFrameState.SubjectRenderers?.Length);
                Assert.AreEqual(1, ScreenImpactFrameState.TargetRenderers?.Length);
                Assert.Greater(ScreenImpactFrameState.AnimeStepNormalizedTime, 0.02f);
                Assert.Less(ScreenImpactFrameState.AnimeStepNormalizedTime, 0.14f);

                // Phase 2: Peak Fracture (u ~ 0.25)
                director.Step(0.060f);
                Assert.That(ScreenImpactFrameState.AnimeStepNormalizedTime, Is.InRange(0.18f, 0.36f));
                Assert.Greater(ScreenImpactFrameState.ProceduralIntensity, 1.0f);
                Assert.Greater(ScreenImpactFrameState.TargetScreenRadius, 0.05f);

                // Phase 3-4: Organic Sweep & Velocity Release (u ~ 0.65)
                director.Step(0.120f);
                Assert.That(ScreenImpactFrameState.AnimeStepNormalizedTime, Is.InRange(0.50f, 0.85f));
                Assert.Greater(ScreenImpactFrameState.AnimeBlurStrength, 0.01f);

                // Past end -> 100% clean reset
                director.Step(0.300f);
                Assert.IsFalse(director.IsPlaying);
                Assert.IsFalse(ScreenImpactFrameState.IsActive, "Impact frame must clear cleanly at completion.");
                Assert.AreEqual(ScreenImpactAnimeStage.Off, ScreenImpactFrameState.AnimeStage);
                Assert.AreEqual(0f, ScreenImpactFrameState.FlashAmount, 1e-5f);
                Assert.AreEqual(0f, ScreenImpactFrameState.AnimeBlurStrength, 1e-5f);
                Assert.IsNull(ScreenImpactFrameState.SubjectRenderers);
                Assert.IsNull(ScreenImpactFrameState.TargetRenderers);
            }
            finally
            {
                ScreenImpactFrameState.Clear();
                Object.DestroyImmediate(camGo);
                Object.DestroyImmediate(dirGo);
                Object.DestroyImmediate(attackerGo);
                Object.DestroyImmediate(targetGo);
                Object.DestroyImmediate(dummyMesh);
                Object.DestroyImmediate(preset);
            }
        }

        [Test]
        public void CollisionProjectionAndStyleAdaptation_RespondToCameraYawTargetSizeAndAngle()
        {
            GameObject camGo = new("TestOrbitOrthoCam");
            try
            {
                Camera cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = 7f;
                cam.aspect = 16f / 9f;

                float[] yaws = { 0f, 45f, 135f, 225f, 315f };
                Vector3[] worldDirs =
                {
                    Vector3.forward,
                    Vector3.back,
                    Vector3.right,
                    Vector3.left,
                    new Vector3(1f, 0f, 1f).normalized,
                    new Vector3(-1f, 0f, 1f).normalized,
                };

                foreach (float yaw in yaws)
                {
                    cam.transform.rotation = CameraOrbitMath.ComputeOrbitRotation(yaw, CameraOrbitMath.DefaultPitchDegrees, Vector3.zero);
                    cam.transform.position = -(cam.transform.forward * 25f);

                    foreach (Vector3 dir in worldDirs)
                    {
                        Vector3 contact = new Vector3(0f, 1.3f, 0f);
                        bool okFwd = ScreenImpactDirector.ProjectCollisionToScreen(
                            cam, contact, dir, contact - dir, contact + dir, 0.85f,
                            out Vector2 cUvFwd, out Vector2 sDirFwd, out Vector2 tUvFwd, out Vector2 aUvFwd, out float smallR, out _);
                        bool okRev = ScreenImpactDirector.ProjectCollisionToScreen(
                            cam, contact, -dir, contact + dir, contact - dir, 2.35f,
                            out _, out Vector2 sDirRev, out _, out _, out float bossR, out _);

                        Assert.IsTrue(okFwd && okRev);
                        Assert.AreEqual(1f, sDirFwd.magnitude, 1e-3f);
                        Assert.Less(Vector2.Dot(sDirFwd, sDirRev), -0.99f,
                            $"Opposite strike directions must project opposite at yaw={yaw} dir={dir}.");
                        Assert.Greater(bossR, smallR * 1.4f,
                            "Giant boss target must project a substantially larger screen radius than a small dummy.");
                        Assert.Greater((tUvFwd - aUvFwd).sqrMagnitude, 1e-4f,
                            "Attacker and target UVs must remain distinct in screen space.");
                        Assert.That(cUvFwd.x, Is.InRange(0.05f, 0.95f));
                        Assert.That(cUvFwd.y, Is.InRange(0.05f, 0.95f));
                    }
                }

                // Procedural style selector must produce varied compositions across distinct hits
                int distinctStylesMask = 0;
                for (int i = 0; i < 16; i++)
                {
                    float angle = i * 0.41f;
                    Vector2 sDir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    int style = ScreenImpactDirector.SelectProceduralStyle(i * 1.37f + 0.5f, 0.95f, 0.85f, sDir);
                    Assert.That(style, Is.InRange(0, 3));
                    distinctStylesMask |= (1 << style);
                }
                Assert.AreEqual(0b1111, distinctStylesMask,
                    "Procedural style adaptation should utilize all 4 distinct graphic compositions across varied impacts.");
            }
            finally
            {
                Object.DestroyImmediate(camGo);
            }
        }

        [Test]
        public void PunchImpactDriver_RequiresRealTargetContact_IgnoresMissesAndPlainJPunches_AndExtractsTargetRenderers()
        {
            ScreenImpactFrameState.Clear();
            GameObject rootGo = new("TestNikoPunchDriverRoot");
            GameObject bodyGo = new("Niko_Body");
            GameObject shadowGo = new("ContactShadowDisc");
            GameObject targetRoot = new("TrainingDummy_Test");
            GameObject targetMeshGo = new("MailTorso");
            GameObject targetRingGo = new("BossTargetRing");
            GameObject targetLaserGo = new("TelegraphLaser");
            GameObject dirGo = new("TestSceneDirector");
            Mesh dummyMesh = BuildDummyMesh();
            ScreenImpactPreset preset = ScreenImpactPreset.CreateRuntimeAnimePunchDefault();

            try
            {
                rootGo.transform.position = Vector3.zero;
                bodyGo.transform.SetParent(rootGo.transform, false);
                shadowGo.transform.SetParent(rootGo.transform, false);
                bodyGo.AddComponent<MeshFilter>().sharedMesh = dummyMesh;
                MeshRenderer bodyRend = bodyGo.AddComponent<MeshRenderer>();
                shadowGo.AddComponent<MeshFilter>().sharedMesh = dummyMesh;
                MeshRenderer shadowRend = shadowGo.AddComponent<MeshRenderer>();

                // Set up a genuine targetable dummy with real CapsuleCollider + solid mesh + excluded VFX children
                targetRoot.transform.position = new Vector3(0f, 0f, 1.4f);
                CapsuleCollider targetCol = targetRoot.AddComponent<CapsuleCollider>();
                targetCol.radius = 0.48f;
                targetCol.height = 1.95f;
                targetCol.center = new Vector3(0f, 0.975f, 0f);
                targetRoot.AddComponent<CameraTargetable>();

                targetMeshGo.transform.SetParent(targetRoot.transform, false);
                targetMeshGo.AddComponent<MeshFilter>().sharedMesh = dummyMesh;
                MeshRenderer targetMeshRend = targetMeshGo.AddComponent<MeshRenderer>();

                targetRingGo.transform.SetParent(targetRoot.transform, false);
                targetRingGo.AddComponent<MeshFilter>().sharedMesh = dummyMesh;
                MeshRenderer targetRingRend = targetRingGo.AddComponent<MeshRenderer>();

                targetLaserGo.transform.SetParent(targetRoot.transform, false);
                targetLaserGo.AddComponent<MeshFilter>().sharedMesh = dummyMesh;
                MeshRenderer targetLaserRend = targetLaserGo.AddComponent<MeshRenderer>();

                Physics.SyncTransforms();

                Assert.IsTrue(MeleeImpactVfxDriver.ShouldIncludeSubjectRenderer(bodyRend));
                Assert.IsFalse(MeleeImpactVfxDriver.ShouldIncludeSubjectRenderer(shadowRend));
                Assert.IsTrue(CombatImpactTargetResolver.ShouldIncludeActorRenderer(targetMeshRend));
                Assert.IsFalse(CombatImpactTargetResolver.ShouldIncludeActorRenderer(targetRingRend),
                    "Lock-on target rings must be excluded from target silhouette extraction.");
                Assert.IsFalse(CombatImpactTargetResolver.ShouldIncludeActorRenderer(targetLaserRend),
                    "Telegraph lasers must be excluded from target silhouette extraction.");

                ScreenImpactDirector director = dirGo.AddComponent<ScreenImpactDirector>();
                MeleeImpactVfxDriver driver = rootGo.AddComponent<MeleeImpactVfxDriver>();
                driver.Configure(preset, director);
                Assert.IsTrue(driver.RequireValidTargetHit, "Target hit validation must be enabled by default.");

                // 1. Plain J punch (unarmed) even directly into target -> must NOT trigger impact
                driver.DisarmPendingImpact();
                Assert.IsFalse(driver.TryHandlePunchImpact(new Vector3(0f, 1.4f, 1.0f), Vector3.forward));
                Assert.AreEqual(0, driver.TotalImpactsTriggered);
                Assert.IsFalse(director.IsPlaying);

                // 2. Armed LMB punch MISSED into empty air (far away from target) -> must NOT trigger impact!
                driver.ArmForNextPunchImpact();
                Assert.IsFalse(driver.TryHandlePunchImpact(new Vector3(12f, 1.4f, 0f), Vector3.right));
                Assert.IsFalse(driver.IsArmedForNextPunch, "Missed punch must still consume single-shot arm.");
                Assert.AreEqual(0, driver.TotalImpactsTriggered);
                Assert.AreEqual(1, driver.TotalMissedPunches);
                Assert.IsFalse(director.IsPlaying, "Missed punches must never trigger hit-impact frames.");

                // 3. Armed LMB punch facing AWAY from target -> must NOT trigger impact!
                driver.ArmForNextPunchImpact();
                Assert.IsFalse(driver.TryHandlePunchImpact(new Vector3(0f, 1.4f, -0.5f), Vector3.back));
                Assert.AreEqual(0, driver.TotalImpactsTriggered);
                Assert.AreEqual(2, driver.TotalMissedPunches);
                Assert.IsFalse(director.IsPlaying);

                // 4. Armed LMB punch CONNECTING with TrainingDummy_Test -> triggers ONCE with target participating!
                driver.ArmForNextPunchImpact();
                Assert.IsTrue(driver.TryHandlePunchImpact(new Vector3(0f, 1.6f, 1.0f), Vector3.forward));
                Assert.IsFalse(driver.IsArmedForNextPunch);
                Assert.AreEqual(1, driver.TotalImpactsTriggered);
                Assert.AreEqual(targetRoot.transform, driver.LastHitTarget);
                Assert.IsTrue(director.IsPlaying);

                director.Step(0.02f);
                Assert.AreEqual(1, ScreenImpactFrameState.SubjectRenderers?.Length, "Niko renderer must be present.");
                Assert.AreEqual(1, ScreenImpactFrameState.TargetRenderers?.Length,
                    "Struck target body mesh (excluding ring/laser) must participate in dual-actor silhouette.");
                Assert.AreSame(targetMeshRend, ScreenImpactFrameState.TargetRenderers[0]);

                // Duplicate contact call without fresh arm must be ignored
                Assert.IsFalse(driver.TryHandlePunchImpact(new Vector3(0f, 1.6f, 1.0f), Vector3.forward));
                Assert.AreEqual(1, driver.TotalImpactsTriggered);

                // Staggered sequence check: Contact smoke fires immediately; circular radial wave, release rings & bilateral wind stagger cleanly
                float releaseDelay = MeleeImpactVfxDriver.ComputeReleaseDelaySec(preset, director.ActiveDurationScale);
                float windRevealDelay = MeleeImpactVfxDriver.ComputeWindRevealDelaySec(preset, director.ActiveDurationScale);
                Assert.Greater(releaseDelay, 0.08f);
                Assert.Greater(windRevealDelay, 0.08f);
                Assert.IsTrue(driver.HasActiveContactSmokeVfx, "Contact smoke must erupt immediately on contact.");
                Assert.IsTrue(driver.HasActiveRadialWaveVfx, "Slow circular radial pressure wave must queue on confirmed contact.");
                Assert.Greater(driver.ActiveForwardWindCount, 0, "Forward boss-side pressure wind must queue on confirmed contact.");
                Assert.Greater(driver.ActiveRearWindCount, 0, "Rear behind-Niko backblast wind must queue on confirmed contact.");

                driver.StepReleaseVfx(releaseDelay * 0.45f, null);
                Assert.IsFalse(driver.HasActiveReleaseVfx, "Release shock rings must stay queued until sweep-return.");
                Assert.IsFalse(driver.IsRadialWaveExpanding, "Circular radial pressure wave must wait cleanly behind Screen Impact peak.");
                Assert.AreEqual(0, driver.DrawingTargetWindCount,
                    "Staggered bilateral wind ribbons must hold back during Screen Impact peak so effects do not overlap.");

                driver.StepReleaseVfx(releaseDelay * 0.90f, null);
                Assert.IsTrue(driver.HasActiveReleaseVfx, "Release shock rings must erupt right on sweep-return.");
                Assert.IsTrue(driver.IsRadialWaveExpanding, "Circular radial pressure wave must visibly open right as Screen Impact clears.");
                Assert.Greater(driver.DrawingTargetWindCount, 0,
                    "Bilateral wind ribbons must progressively begin drawing right as Screen Impact clears.");

                for (int i = 0; i < 85; i++)
                {
                    driver.StepReleaseVfx(1f / 60f, null);
                }
                Assert.IsFalse(driver.HasActiveReleaseVfx, "Release VFX must clean up completely.");
                Assert.IsFalse(driver.HasActiveRadialWaveVfx, "Circular radial pressure wave must clean up completely.");
                Assert.IsFalse(driver.HasActiveContactSmokeVfx, "Contact smoke must clean up completely.");
                Assert.IsFalse(driver.HasActiveTargetWindVfx, "Bilateral radial pressure wind must clean up completely.");
            }
            finally
            {
                ScreenImpactFrameState.Clear();
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(targetRoot);
                Object.DestroyImmediate(dirGo);
                Object.DestroyImmediate(dummyMesh);
                Object.DestroyImmediate(preset);
            }
        }

        [Test]
        public void SceneAndPresetConfiguration_BothScenesWireSingleDirectorAndProceduralPreset()
        {
            string presetPath = "Assets/Scripts/ScreenImpact/Presets/HitImpact_AnimePunch.asset";
            Assert.IsTrue(File.Exists(presetPath));
            string presetYaml = File.ReadAllText(presetPath);
            StringAssert.Contains("animeStage: 6", presetYaml,
                "HitImpact_AnimePunch.asset must use ProceduralCollision (stage 6).");
            StringAssert.Contains("animeProceduralStyle: -1", presetYaml,
                "HitImpact_AnimePunch.asset should default to Auto procedural style (-1).");
            StringAssert.Contains("animeTargetEmphasis:", presetYaml,
                "HitImpact_AnimePunch.asset must serialize editable target emphasis.");

            string hybridPresetPath = "Assets/Scripts/ScreenImpact/Presets/HitImpact_AnimeVefectsHybrid.asset";
            Assert.IsTrue(File.Exists(hybridPresetPath));
            string hybridYaml = File.ReadAllText(hybridPresetPath);
            StringAssert.Contains("animeStage: 6", hybridYaml,
                "HitImpact_AnimeVefectsHybrid.asset must use ProceduralCollision (stage 6).");
            StringAssert.Contains("animeCharStreakWarp:", hybridYaml,
                "HitImpact_AnimeVefectsHybrid.asset must serialize Vefects character streak warp.");
            StringAssert.Contains("animeHybridSceneReadability:", hybridYaml,
                "HitImpact_AnimeVefectsHybrid.asset must serialize Vefects scene & character readability.");

            string vefectsPresetPath = "Assets/Scripts/ScreenImpact/Presets/HitImpact_VefectsOverview.asset";
            Assert.IsTrue(File.Exists(vefectsPresetPath));
            string vefectsYaml = File.ReadAllText(vefectsPresetPath);
            StringAssert.Contains("animeStage: 7", vefectsYaml,
                "HitImpact_VefectsOverview.asset must use VefectsOverview (stage 7).");

            string[] scenes =
            {
                "Assets/Scenes/MovementGym.unity",
                "Assets/Scenes/Island.unity",
            };

            foreach (string scenePath in scenes)
            {
                Assert.IsTrue(File.Exists(scenePath), $"Expected scene file at {scenePath}.");
                string yaml = File.ReadAllText(scenePath);

                int directorCount = Regex.Matches(yaml, @"Assembly-CSharp::EtherealStar\.ScreenImpact\.ScreenImpactDirector\b").Count;
                int driverCount = Regex.Matches(yaml, @"Assembly-CSharp::EtherealStar\.Vfx\.MeleeImpactVfxDriver\b").Count;

                Assert.AreEqual(1, directorCount, $"{scenePath} must explicitly contain exactly 1 ScreenImpactDirector.");
                Assert.AreEqual(1, driverCount, $"{scenePath} must explicitly contain exactly 1 MeleeImpactVfxDriver.");
                StringAssert.Contains("c91d4a7e3f5b42809e6c1a2d8b4f7031", yaml,
                    $"{scenePath} must reference HitImpact_AnimePunch.asset explicitly.");
                StringAssert.Contains("testAttackKey: 35", yaml,
                    $"{scenePath} must bind temporary Tornado Kick test key to U (35).");
                StringAssert.Contains("testPunchKey: 24", yaml,
                    $"{scenePath} must preserve plain DekuSmashPunch on J (24).");
                StringAssert.Contains("testLmbAnimeImpactPunch: 1", yaml,
                    $"{scenePath} must enable dedicated LMB impact-punch test routing.");
                StringAssert.Contains("radialWaveDelaySec: 0.13", yaml,
                    $"{scenePath} must delay slow circular radial wave past the Screen Impact peak to prevent center clutter.");
                if (scenePath.Contains("MovementGym"))
                {
                    StringAssert.Contains("4f8a2e61c3d94b75a0e1d6c8f3b29047", yaml,
                        "MovementGym.unity must wire CombatImpactDummyResponder onto TrainingDummy_Hub.");
                }
            }
        }

        [Test]
        public void LockedOnSmashPunch_FacesTargetCalibratesLeapAndConnectsWithoutOvershoot()
        {
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            GameObject nikoGo = new("TestNikoLockedPunch");
            GameObject targetGo = new("TestBossTarget");
            AnimationClip dummyPunch = new() { name = "DummySmashPunch" };
            AnimationClip dummyRecovery = new() { name = "DummyRecovery" };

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
                lib.dekuSmashPunchContactLocalOffset = new Vector3(0.0315f, 1.1966f, 1.0097f);
                lib.dekuSmashPunchRoot = new[] { new Vector2(0f, 0f), new Vector2(0.42f, 0f), new Vector2(1.90f, 0f) };
                lib.flipKickRecoveryLastFrame = 45;
                lib.flipKickRecoveryRoot = new[] { new Vector2(0f, 0f), new Vector2(1.40f, 0f), new Vector2(2.60f, 0f) };

                // Target placed strictly at +X while Niko faces +Z and holds strafe left (-Z)
                targetGo.transform.position = new Vector3(3.2f, 0f, 0f);
                CapsuleCollider targetCol = targetGo.AddComponent<CapsuleCollider>();
                targetCol.radius = 0.85f;
                targetCol.height = 3.2f;
                targetCol.center = new Vector3(0f, 1.6f, 0f);
                targetGo.AddComponent<CameraTargetable>();
                Physics.SyncTransforms();

                CharacterLocomotionState state = new();
                CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
                try
                {
                    EtherealStar.Combat.CharacterAttackController attack = new(state, cfg, lib, null, null);
                    Assert.IsNull(attack.RejectPunchReason(hasLockTarget: true),
                        "Locked-on DekuSmashPunch must no longer be rejected when grounded.");

                    nikoGo.transform.position = Vector3.zero;
                    nikoGo.transform.rotation = Quaternion.LookRotation(Vector3.forward);
                    Vector3 impactPos = Vector3.zero;
                    Vector3 impactDir = Vector3.zero;
                    attack.OnAttackImpact += (p, d) => { impactPos = p; impactDir = d; };

                    Assert.IsTrue(attack.RequestSmashPunch(null, nikoGo.transform, Vector3.back, true, targetGo.transform, targetGo.transform.position + Vector3.up * 1.6f));
                    Assert.Greater(Vector3.Dot(nikoGo.transform.forward, Vector3.right), 0.99f,
                        "Locked-on punch must turn Niko straight toward the locked entity rather than strafe input.");
                    Assert.Greater(Vector3.Dot(state.AttackDir, Vector3.right), 0.99f);

                    // Step until contact frame fires and confirm Niko never overshoots past the target center
                    bool fired = false;
                    for (int i = 0; i < 90 && !fired; i++)
                    {
                        attack.StepAirborne(
                            null, nikoGo.transform, null, null, 1f / 60f, Vector3.zero,
                            (Vector3 _, out float fy) => { fy = 0f; return true; },
                            delta => { nikoGo.transform.position += delta; return CollisionFlags.None; },
                            y => { var p = nikoGo.transform.position; p.y = y; nikoGo.transform.position = p; },
                            out _);
                        fired = state.AttackImpactFired;
                    }

                    Assert.IsTrue(fired, "Locked-on smash punch must reach its contact frame cleanly.");
                    Assert.Greater(Vector3.Dot(impactDir, Vector3.right), 0.95f);
                    Assert.Less(nikoGo.transform.position.x, targetGo.transform.position.x - 0.15f,
                        "Contact braking must stop Niko flush at the target surface instead of passing through its center.");
                    Assert.Greater(impactPos.x, 1.4f, "Fist contact point must reach near the target's physical surface.");
                }
                finally
                {
                    Object.DestroyImmediate(cfg);
                }
            }
            finally
            {
                Object.DestroyImmediate(nikoGo);
                Object.DestroyImmediate(targetGo);
                Object.DestroyImmediate(lib);
                Object.DestroyImmediate(dummyPunch);
                Object.DestroyImmediate(dummyRecovery);
            }
        }

        private sealed class FakeMovingImpactReceiver : MonoBehaviour, EtherealStar.Combat.ICombatImpactReceiver
        {
            public Vector3 Velocity;
            public float Recoil01;
            public EtherealStar.Combat.CombatImpactReactionReport ReceiveCombatImpact(in EtherealStar.Combat.CombatImpactHit hit)
            {
                return new EtherealStar.Combat.CombatImpactReactionReport
                {
                    Accepted = true,
                    AppliedPushbackSpeed = Velocity.magnitude,
                    RecoilWeight01 = Recoil01,
                    Resistance01 = 0f,
                    TargetVelocityAfterHit = Velocity
                };
            }
            public Vector3 CurrentImpactVelocity => Velocity;
            public float CurrentRecoilIntensity01 => Recoil01;
        }

        [Test]
        public void ContactSmokeAndTargetWindVfx_SyncWithTargetRecoilRespectBudgetAndCleanUp()
        {
            GameObject camGo = new("TestWindCam");
            GameObject tgtStaticGo = new("TargetStatic");
            GameObject tgtRecoilGo = new("TargetRecoiling");
            CombatImpactReleaseVfx smokeAndRelease = new();
            CombatTargetWindVfx windStatic = new();
            CombatTargetWindVfx windRecoil = new();

            try
            {
                Camera cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = 7f;
                cam.transform.rotation = CameraOrbitMath.ComputeOrbitRotation(225f, CameraOrbitMath.DefaultPitchDegrees, Vector3.zero);
                cam.transform.position = -(cam.transform.forward * 25f);

                // 1. Contact-centered smoke burst spawns within restrained budget (8 elements) and clears within 0.55s
                smokeAndRelease.TriggerContactSmoke(
                    Vector3.zero, Vector3.back, Vector3.forward, 1.1f, 1.15f, 3.2f, Color.white, Color.red);
                Assert.AreEqual(8, smokeAndRelease.ActiveSmokeCount);
                Assert.LessOrEqual(smokeAndRelease.EstimatedDrawCalls, 14);

                for (int i = 0; i < 40; i++)
                {
                    smokeAndRelease.TickAndRender(1f / 60f, cam, 0);
                }
                Assert.AreEqual(0, smokeAndRelease.ActiveSmokeCount, "Contact smoke must dissipate cleanly with zero lingering clutter.");

                // 2. Target-reactive wind lines hold back during Screen Impact reveal delay, reveal progressively,
                //    stay within strict budget (<= 9 active / <= 12 pool), and stretch further when target recoils backward
                FakeMovingImpactReceiver staticRec = tgtStaticGo.AddComponent<FakeMovingImpactReceiver>();
                FakeMovingImpactReceiver movingRec = tgtRecoilGo.AddComponent<FakeMovingImpactReceiver>();
                movingRec.Velocity = Vector3.forward * 9.0f;
                movingRec.Recoil01 = 1.0f;

                const float revealDelay = 0.12f;
                windStatic.TriggerTargetWind(tgtStaticGo.transform, staticRec, Vector3.zero, Vector3.back, Vector3.forward,
                    Vector3.up * 1.2f, 1.0f, 1.0f, 2.5f, Color.white, Color.red, Color.cyan, revealDelay);
                windRecoil.TriggerTargetWind(tgtRecoilGo.transform, movingRec, Vector3.zero, Vector3.back, Vector3.forward,
                    Vector3.up * 1.2f, 1.0f, 1.0f, 2.5f, Color.white, Color.red, Color.cyan, revealDelay);

                Assert.LessOrEqual(windRecoil.ActiveRibbonCount, 12, "Target wind ribbons must stay within strict 12-slot budget.");

                // First 6 frames (~0.10s < 0.12s revealDelay): ZERO ribbons drawing during Screen Impact peak!
                for (int i = 0; i < 6; i++)
                {
                    tgtRecoilGo.transform.position += movingRec.Velocity * (1f / 60f);
                    windStatic.TickAndRender(1f / 60f, cam, 0);
                    windRecoil.TickAndRender(1f / 60f, cam, 0);
                }
                Assert.AreEqual(0, windRecoil.DrawingRibbonCount,
                    "No target wind lines should draw during the initial Screen Impact peak window.");

                // Step just past revealDelay (t ~ 0.15s): early wrap arcs begin progressively
                for (int i = 0; i < 3; i++)
                {
                    tgtRecoilGo.transform.position += movingRec.Velocity * (1f / 60f);
                    windStatic.TickAndRender(1f / 60f, cam, 0);
                    windRecoil.TickAndRender(1f / 60f, cam, 0);
                }
                int earlyDrawing = windRecoil.DrawingRibbonCount;
                Assert.Greater(earlyDrawing, 0, "Wrap arcs must begin forming right after Screen Impact clears.");
                Assert.Less(earlyDrawing, windRecoil.ActiveRibbonCount,
                    "Wind lines must reveal progressively rather than firing all slots simultaneously.");

                // Continue through recoil skid (t ~ 0.35s): peeling streams engage and stretch dynamically with pushback
                for (int i = 0; i < 12; i++)
                {
                    tgtRecoilGo.transform.position += movingRec.Velocity * (1f / 60f);
                    windStatic.TickAndRender(1f / 60f, cam, 0);
                    windRecoil.TickAndRender(1f / 60f, cam, 0);
                }

                float staticMaxArc = windStatic.GetMaxDrawnArcLength();
                float recoilMaxArc = windRecoil.GetMaxDrawnArcLength();
                Assert.Greater(recoilMaxArc, staticMaxArc * 1.15f,
                    $"Recoiling target must stretch wind ribbons noticeably further (recoil={recoilMaxArc:F2}m vs static={staticMaxArc:F2}m).");

                // Wait for full detach & fadeout (~1.05s total)
                for (int i = 0; i < 60; i++)
                {
                    windStatic.TickAndRender(1f / 60f, cam, 0);
                    windRecoil.TickAndRender(1f / 60f, cam, 0);
                }
                Assert.AreEqual(0, windStatic.ActiveRibbonCount, "Static target wind lines must expire cleanly.");
                Assert.AreEqual(0, windRecoil.ActiveRibbonCount, "Recoil target wind lines must expire cleanly.");
            }
            finally
            {
                smokeAndRelease.Dispose();
                windStatic.Dispose();
                windRecoil.Dispose();
                Object.DestroyImmediate(camGo);
                Object.DestroyImmediate(tgtStaticGo);
                Object.DestroyImmediate(tgtRecoilGo);
            }
        }

        [Test]
        public void ThickRadialPressureWindVfx_FormsBroad3DBladesStretchesWithBossKnockbackAndClears()
        {
            GameObject camGo = new("TestRadialWindCam");
            GameObject staticTargetGo = new("StaticTarget");
            GameObject bossKnockbackGo = new("BossKnockbackTarget");
            CombatRadialWindVfx radialStatic = new();
            CombatRadialWindVfx radialBoss = new();

            try
            {
                Camera cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = 7f;
                cam.transform.rotation = CameraOrbitMath.ComputeOrbitRotation(225f, CameraOrbitMath.DefaultPitchDegrees, Vector3.zero);
                cam.transform.position = -(cam.transform.forward * 25f);

                FakeMovingImpactReceiver staticRec = staticTargetGo.AddComponent<FakeMovingImpactReceiver>();
                FakeMovingImpactReceiver bossRec = bossKnockbackGo.AddComponent<FakeMovingImpactReceiver>();
                bossRec.Velocity = Vector3.forward * 18.0f;
                bossRec.Recoil01 = 1.0f;

                const float barrierDelay = 0.12f;
                Vector3 attackerPos = new Vector3(0f, 1.2f, -1.2f);
                radialStatic.TriggerRadialBurst(
                    staticTargetGo.transform, staticRec, Vector3.zero, Vector3.back, Vector3.forward,
                    Vector3.up * 1.8f, 1.65f, 1.25f, 4.2f, Color.white, Color.red, Color.cyan, barrierDelay,
                    attackerWorldPos: attackerPos, includeRearBackblast: true, rearWindScale: 1f, includeFastEpicenterRing: false);
                radialBoss.TriggerRadialBurst(
                    bossKnockbackGo.transform, bossRec, Vector3.zero, Vector3.back, Vector3.forward,
                    Vector3.up * 1.8f, 1.65f, 1.25f, 4.2f, Color.white, Color.red, Color.cyan, barrierDelay,
                    attackerWorldPos: attackerPos, includeRearBackblast: true, rearWindScale: 1f, includeFastEpicenterRing: false);

                Assert.IsFalse(radialBoss.HasActiveRing, "Legacy fast epicenter ring stays off when dedicated slow circular wave owns the shock ring.");
                Assert.AreEqual(12, radialBoss.ActiveRibbonCount, "Bilateral wind uses 3 hero swooshes + 3 barrier arcs + 2 knockback peel + 4 rear backblast ribbons.");
                Assert.AreEqual(8, radialBoss.ActiveForwardWindCount);
                Assert.AreEqual(4, radialBoss.ActiveRearWindCount);
                Assert.LessOrEqual(radialBoss.EstimatedDrawCalls, 12);

                // During initial contact / Screen Impact peak (t ~ 0.067s): hero swooshes expand with thick world-space blades,
                // while staggered barrier, peel & rear ribbons hold back cleanly until after peak!
                for (int i = 0; i < 4; i++)
                {
                    bossKnockbackGo.transform.position += bossRec.Velocity * (1f / 60f);
                    radialStatic.TickAndRender(1f / 60f, cam, 0);
                    radialBoss.TickAndRender(1f / 60f, cam, 0);
                }
                Assert.Greater(radialBoss.PeakSampledBladeWidth, 0.80f,
                    $"Hero 3D pressure swooshes must be genuinely broad world-space ribbons, not thin hairlines (got {radialBoss.PeakSampledBladeWidth:F2}m).");
                Assert.AreEqual(0, radialBoss.DrawingBarrierOrPeelCount,
                    "Staggered barrier, peel, and rear ribbons must hold back during Screen Impact peak.");

                // Advance through knockback skid (t ~ 0.45s): BOTH forward boss-side AND rear behind-Niko wind expand dramatically!
                for (int i = 0; i < 23; i++)
                {
                    bossRec.Velocity *= Mathf.Exp(-2.65f / 60f);
                    bossKnockbackGo.transform.position += bossRec.Velocity * (1f / 60f);
                    radialStatic.TickAndRender(1f / 60f, cam, 0);
                    radialBoss.TickAndRender(1f / 60f, cam, 0);
                }
                Assert.Greater(radialBoss.GetMaxPeelArcLength(), radialStatic.GetMaxPeelArcLength() * 1.20f,
                    "Knockback peel ribbons must visibly stretch further along a fast-skidding boss.");
                Assert.Greater(radialBoss.MaxForwardExtentAlongPunch, 2.5f,
                    $"Forward pressure wind must extend outward on the boss side (+punchDir, got {radialBoss.MaxForwardExtentAlongPunch:F2}m).");
                Assert.Greater(radialBoss.MaxRearExtentBehindAttacker, 2.5f,
                    $"Rear backblast wind must sweep clearly behind Niko (-punchDir, got {radialBoss.MaxRearExtentBehindAttacker:F2}m).");

                // Full expiration -> zero lingering effects
                for (int i = 0; i < 60; i++)
                {
                    radialStatic.TickAndRender(1f / 60f, cam, 0);
                    radialBoss.TickAndRender(1f / 60f, cam, 0);
                }
                Assert.IsFalse(radialStatic.HasActiveEffects, "Static radial wind burst must expire cleanly.");
                Assert.IsFalse(radialBoss.HasActiveEffects, "Boss radial wind burst must expire cleanly.");
            }
            finally
            {
                radialStatic.Dispose();
                radialBoss.Dispose();
                Object.DestroyImmediate(camGo);
                Object.DestroyImmediate(staticTargetGo);
                Object.DestroyImmediate(bossKnockbackGo);
            }
        }

        [Test]
        public void GeneralImpactResponders_DummyGunnerAndDrone_ReactAndRecoverCleanly()
        {
            GameObject dummyGo = new("TestDummy");
            GameObject gunnerGo = new("TestGunner");
            GameObject droneGo = new("TestDrone");

            try
            {
                var dummy = dummyGo.AddComponent<EtherealStar.Combat.CombatImpactDummyResponder>();
                var gunner = gunnerGo.AddComponent<EtherealStar.DevGym.TestGunnerRobot>();
                var drone = droneGo.AddComponent<EtherealStar.DevGym.TestMissileDrone>();

                var hit = new EtherealStar.Combat.CombatImpactHit
                {
                    ContactWorldPos = new Vector3(0f, 1.3f, 0f),
                    SurfaceNormal = Vector3.back,
                    ImpactDirection = Vector3.forward,
                    AttackerWorldPos = new Vector3(0f, 1.2f, -1.5f),
                    ImpulseStrength = 1.15f,
                    HitstopSec = 0.072f
                };

                Quaternion dummyRest = dummyGo.transform.localRotation;
                var dummyReport = dummy.ReceiveCombatImpact(in hit);
                Assert.IsTrue(dummyReport.Accepted);
                for (int i = 0; i < 6; i++) dummy.StepReaction(1f / 60f);
                Assert.Greater(Quaternion.Angle(dummyRest, dummyGo.transform.localRotation), 4.0f,
                    "Training dummy must visibly tilt backward when punched.");
                for (int i = 0; i < 150; i++) dummy.StepReaction(1f / 60f);
                Assert.Less(Quaternion.Angle(dummyRest, dummyGo.transform.localRotation), 1.5f,
                    "Training dummy must spring back upright cleanly.");

                Vector3 gunnerStart = gunnerGo.transform.position;
                var gunnerReport = gunner.ReceiveCombatImpact(in hit);
                Assert.IsTrue(gunnerReport.Accepted);
                Assert.Greater(gunnerReport.AppliedPushbackSpeed, 1.0f);
                for (int i = 0; i < 30; i++) gunner.StepGunner(1f / 60f);
                Assert.Greater(gunnerGo.transform.position.z - gunnerStart.z, 0.35f,
                    "Gunner robot must slide backward along punch force.");

                Vector3 droneStart = droneGo.transform.position;
                var droneReport = drone.ReceiveCombatImpact(in hit);
                Assert.IsTrue(droneReport.Accepted);
                Assert.Greater(droneReport.AppliedPushbackSpeed, 2.0f);
                for (int i = 0; i < 10; i++) drone.Step(1f / 60f);
                Assert.Greater(droneGo.transform.position.z - droneStart.z, 0.30f,
                    "Missile drone must knock backward when punched.");
            }
            finally
            {
                Object.DestroyImmediate(dummyGo);
                Object.DestroyImmediate(gunnerGo);
                Object.DestroyImmediate(droneGo);
            }
        }

        [Test]
        public void SpatiallyAdaptiveScreenImpact_RespondsToTrueOrthoDepthAndAvailableViewportSpace()
        {
            ScreenImpactFrameState.Clear();
            GameObject camGo = new("TestSpatialOrthoCam");
            GameObject dirGo = new("TestSpatialDirector");
            ScreenImpactPreset preset = ScreenImpactPreset.CreateRuntimeAnimePunchDefault();

            try
            {
                Camera cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = 7f;
                cam.aspect = 16f / 9f;
                // Camera looks along +Z from (0, 12, -20) pitched down
                cam.transform.position = new Vector3(0f, 12f, -20f);
                cam.transform.LookAt(Vector3.zero);
                Vector3 camFwd = cam.transform.forward;
                Vector3 camRight = cam.transform.right;

                // 1. True orthographic physical depth order along camFwd (not screen Y!)
                Vector3 center = new Vector3(0f, 1.5f, 0f);
                var deepSpatial = ScreenImpactDirector.ComputeSpatialComposition(
                    cam, center, center - camFwd * 1.6f, center + camFwd * 1.6f, 1.2f,
                    new Vector2(0.50f, 0.50f), new Vector2(0.50f, 0.44f), new Vector2(0.50f, 0.56f), Vector2.up);
                var nearSpatial = ScreenImpactDirector.ComputeSpatialComposition(
                    cam, center, center + camFwd * 1.6f, center - camFwd * 1.6f, 1.2f,
                    new Vector2(0.50f, 0.50f), new Vector2(0.50f, 0.56f), new Vector2(0.50f, 0.44f), Vector2.down);
                var lateralSpatial = ScreenImpactDirector.ComputeSpatialComposition(
                    cam, center, center - camRight * 1.6f, center + camRight * 1.6f, 1.2f,
                    new Vector2(0.50f, 0.50f), new Vector2(0.42f, 0.50f), new Vector2(0.58f, 0.50f), Vector2.right);

                Assert.Greater(deepSpatial.DepthOrder, 0.45f, "Target physically farther along ortho camera forward must report positive DepthOrder.");
                Assert.Less(nearSpatial.DepthOrder, -0.45f, "Target physically closer to ortho camera must report negative DepthOrder.");
                Assert.Less(Mathf.Abs(lateralSpatial.DepthOrder), 0.10f, "Side-by-side collision must report near-zero DepthOrder.");

                // 2. Viewport clearance adaptation: boss cramped near right edge vs cramped near left edge
                var rightEdgeSpatial = ScreenImpactDirector.ComputeSpatialComposition(
                    cam, center, center - camRight, center + camRight, 1.2f,
                    new Vector2(0.84f, 0.52f), new Vector2(0.76f, 0.52f), new Vector2(0.90f, 0.52f), Vector2.right);
                var leftEdgeSpatial = ScreenImpactDirector.ComputeSpatialComposition(
                    cam, center, center + camRight, center - camRight, 1.2f,
                    new Vector2(0.16f, 0.52f), new Vector2(0.24f, 0.52f), new Vector2(0.10f, 0.52f), Vector2.left);

                Assert.Less(rightEdgeSpatial.FwdVsRearBalance, -0.35f,
                    "Boss cramped near right border must report negative FwdVsRearBalance (more open space behind Niko).");
                Assert.Less(rightEdgeSpatial.OpenSpaceDir.x, -0.50f,
                    "OpenSpaceDir must point left into the available viewport expanse when collision sits on the right edge.");
                Assert.Greater(leftEdgeSpatial.OpenSpaceDir.x, 0.50f,
                    "OpenSpaceDir must point right into the available viewport expanse when collision sits on the left edge.");

                // 3. Verify ScreenImpactDirector publishes spatial uniforms to ScreenImpactFrameState
                ScreenImpactDirector director = dirGo.AddComponent<ScreenImpactDirector>();
                var ctx = new ScreenImpactCollisionContext
                {
                    ContactWorldPos = center + camRight * 7.5f,
                    ImpactDirection = camRight,
                    AttackerWorldPos = center + camRight * 6.0f,
                    TargetWorldPos = center + camRight * 8.6f,
                    TargetForward = -camRight,
                    TargetWorldRadius = 1.4f,
                    Intensity = 1.2f,
                    ProceduralSeed = 3.5f,
                    StyleOverride = -1,
                };
                director.PlayCollision(preset, in ctx);
                director.Step(0.02f);
                Assert.Less(ScreenImpactFrameState.ProceduralSpatialOpenSpace.x, -0.35f,
                    "Published spatial open-space vector must steer graphic composition away from the cramped right edge.");
            }
            finally
            {
                ScreenImpactFrameState.Clear();
                Object.DestroyImmediate(camGo);
                Object.DestroyImmediate(dirGo);
                Object.DestroyImmediate(preset);
            }
        }

        [Test]
        public void CircularRadialPressureWave_SpawnsAtExactContactPointExpandsGraduallyAndClears()
        {
            GameObject camGo = new("TestWaveCam");
            CombatImpactReleaseVfx vfx = new();
            try
            {
                Camera cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = 7f;
                cam.transform.rotation = CameraOrbitMath.ComputeOrbitRotation(225f, CameraOrbitMath.DefaultPitchDegrees, Vector3.zero);
                cam.transform.position = -(cam.transform.forward * 25f);

                Vector3 exactContact = new Vector3(3.4f, 2.1f, -1.8f);
                var settings = CombatImpactReleaseVfx.RadialWaveSettings.Default;
                vfx.TriggerCircularRadialWave(exactContact, Vector3.right, 1.5f, 1.2f, 2.7f, Color.white, Color.cyan, in settings);

                Assert.IsTrue(vfx.HasActiveRadialWave);
                Assert.AreEqual(2, vfx.ActiveRadialWaveCount, "Primary slow circular wave + staggered harmonic echo ring.");
                Assert.Less(Vector3.Distance(exactContact, vfx.LastRadialWaveOrigin), 1e-4f,
                    "Circular radial pressure wave must spawn at the exact confirmed world contact point.");

                // Before staggered delay (0.05s < 0.085s): held cleanly behind Screen Impact peak
                for (int i = 0; i < 3; i++) vfx.TickAndRender(1f / 60f, cam, 0);
                Assert.IsFalse(vfx.IsRadialWaveExpanding);

                // Mid-early expansion (~0.25s): visibly expanding at a compact, controlled scale (not oversized!)
                for (int i = 0; i < 12; i++) vfx.TickAndRender(1f / 60f, cam, 0);
                Assert.IsTrue(vfx.IsRadialWaveExpanding);
                float rEarly = vfx.PrimaryRadialWaveRadius;
                float uEarly = vfx.PrimaryRadialWaveProgress;
                Assert.That(uEarly, Is.InRange(0.14f, 0.48f));
                Assert.Greater(rEarly, 0.90f);

                // Mid-late expansion (~0.50s): continues expanding steadily while staying compact and controlled
                for (int i = 0; i < 14; i++) vfx.TickAndRender(1f / 60f, cam, 0);
                Assert.IsTrue(vfx.HasActiveRadialWave, "Compact radial wave must remain clearly readable through mid-late expansion.");
                Assert.Greater(vfx.PrimaryRadialWaveRadius, rEarly + 0.55f,
                    "Compact radial wave must continue expanding steadily across its lifetime.");
                Assert.LessOrEqual(vfx.PrimaryRadialWaveRadius, 3.60f,
                    $"Compact radial wave must stay controlled rather than growing oversized (got radius={vfx.PrimaryRadialWaveRadius:F2}m).");

                // Full completion (~1.05s): cleanly dissipated
                for (int i = 0; i < 36; i++) vfx.TickAndRender(1f / 60f, cam, 0);
                Assert.IsFalse(vfx.HasActiveRadialWave, "Circular radial wave must clean up completely after expansion.");
                Assert.IsFalse(vfx.HasActiveConnectingLine, "Directional connecting line must clean up completely after expansion.");
            }
            finally
            {
                vfx.Dispose();
                Object.DestroyImmediate(camGo);
            }
        }

        [Test]
        public void SmashPunch_ConfirmedHitVsMiss_GatesAllEffectsAndTransitionsNikoIntoInPlaceDownwardFall()
        {
            ScreenImpactFrameState.Clear();
            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
            ScreenImpactPreset preset = ScreenImpactPreset.CreateRuntimeAnimePunchDefault();
            AnimationClip dummyPunch = new() { name = "DummySmashPunch" };
            AnimationClip dummyRecovery = new() { name = "DummyRecovery" };
            AnimationClip dummyFall = new() { name = "DummyFallIdle" };
            AnimationClip dummyHardLand = new() { name = "DummyHardLand" };
            GameObject nikoGo = new("TestNikoConfirmedVsMiss");
            GameObject bodyGo = new("Niko_Body");
            GameObject dirGo = new("TestDirector");
            GameObject bossGo = new("TestBossForPunch");
            GameObject bossMeshGo = new("BossMesh");
            Mesh dummyMesh = BuildDummyMesh();

            try
            {
                dummyPunch.SetCurve("", typeof(Transform), "m_LocalPosition.x", AnimationCurve.Linear(0f, 0f, 1.3833f, 0f));
                dummyRecovery.SetCurve("", typeof(Transform), "m_LocalPosition.x", AnimationCurve.Linear(0f, 0f, 0.7500f, 0f));
                dummyFall.SetCurve("", typeof(Transform), "m_LocalPosition.x", AnimationCurve.Linear(0f, 0f, 0.8000f, 0f));
                dummyHardLand.SetCurve("", typeof(Transform), "m_LocalPosition.x", AnimationCurve.Linear(0f, 0f, 1.1000f, 0f));

                lib.dekuSmashPunch = dummyPunch;
                lib.flipKickRecovery = dummyRecovery;
                lib.fallIdle = dummyFall;
                lib.hardLand = dummyHardLand;
                lib.dekuSmashPunchLastFrame = 83;
                lib.dekuSmashPunchCrouchFrame = 11;
                lib.dekuSmashPunchTakeoffFrame = 18;
                lib.dekuSmashPunchWindupApexFrame = 40;
                lib.dekuSmashPunchContactFrame = 48;
                lib.dekuSmashPunchFollowThroughFrame = 56;
                lib.dekuSmashPunchLandFrame = 74;
                lib.dekuSmashPunchContactLocalOffset = new Vector3(0.0315f, 1.1966f, 1.0097f);
                lib.dekuSmashPunchRoot = new[] { new Vector2(0f, 0f), new Vector2(0.42f, 0f), new Vector2(1.90f, 0f) };
                lib.flipKickRecoveryLastFrame = 45;
                lib.flipKickRecoveryRoot = new[] { new Vector2(0f, 0f), new Vector2(1.40f, 0f), new Vector2(2.60f, 0f) };

                bodyGo.transform.SetParent(nikoGo.transform, false);
                bodyGo.AddComponent<MeshFilter>().sharedMesh = dummyMesh;
                bodyGo.AddComponent<MeshRenderer>();

                ScreenImpactDirector director = dirGo.AddComponent<ScreenImpactDirector>();
                MeleeImpactVfxDriver driver = nikoGo.AddComponent<MeleeImpactVfxDriver>();
                driver.Configure(preset, director);

                // Boss target with collider + responder
                CapsuleCollider bossCol = bossGo.AddComponent<CapsuleCollider>();
                bossCol.radius = 0.90f;
                bossCol.height = 3.6f;
                bossCol.center = new Vector3(0f, 1.8f, 0f);
                bossGo.AddComponent<CameraTargetable>();
                FakeMovingImpactReceiver bossReceiver = bossGo.AddComponent<FakeMovingImpactReceiver>();
                bossReceiver.Velocity = Vector3.right * 14f;
                bossReceiver.Recoil01 = 1f;
                bossMeshGo.transform.SetParent(bossGo.transform, false);
                bossMeshGo.AddComponent<MeshFilter>().sharedMesh = dummyMesh;
                bossMeshGo.AddComponent<MeshRenderer>();

                CharacterLocomotionState state = new();
                EtherealStar.Combat.CharacterAttackController attack = new(state, cfg, lib, null, null);
                int confirmedCount = 0;
                int missedCount = 0;
                attack.OnAttackConfirmedHit += hit =>
                {
                    confirmedCount++;
                    driver.TryHandleConfirmedPunchHit(in hit);
                };
                attack.OnAttackMissed += _ =>
                {
                    missedCount++;
                    driver.DisarmPendingImpact();
                };

                // --- CASE A: MISSED PUNCH into empty air (boss placed far away at x=25) ---
                bossGo.transform.position = new Vector3(25f, 0f, 0f);
                nikoGo.transform.position = Vector3.zero;
                nikoGo.transform.rotation = Quaternion.LookRotation(Vector3.right);
                Physics.SyncTransforms();

                Assert.IsTrue(attack.RequestSmashPunch(null, nikoGo.transform, Vector3.right, hasLockTarget: false));
                driver.ArmForNextPunchImpact();

                bool sawMissedRollRecovery = false;
                for (int i = 0; i < 160 && state.Attacking; i++)
                {
                    attack.StepAirborne(
                        null, nikoGo.transform, null, null, 1f / 60f, Vector3.zero,
                        (Vector3 _, out float fy) => { fy = 0f; return true; },
                        delta => { nikoGo.transform.position += delta; return CollisionFlags.None; },
                        y => { var p = nikoGo.transform.position; p.y = y; nikoGo.transform.position = p; },
                        out _);
                    if (state.AttackInRecovery) sawMissedRollRecovery = true;
                }

                Assert.AreEqual(0, confirmedCount, "Missed punch must NEVER raise OnAttackConfirmedHit.");
                Assert.AreEqual(1, missedCount, "Missed punch must raise OnAttackMissed cleanly once.");
                Assert.AreEqual(0, driver.TotalImpactsTriggered, "Missed punch must trigger ZERO hit-impact presentations.");
                Assert.IsFalse(director.IsPlaying, "Missed punch must NEVER activate Screen Impact.");
                Assert.IsFalse(driver.HasActiveRadialWaveVfx, "Missed punch must NEVER spawn circular radial wave.");
                Assert.IsFalse(driver.HasActiveTargetWindVfx, "Missed punch must NEVER spawn impact wind.");
                Assert.IsTrue(sawMissedRollRecovery, "Missed punch must retain Niko's normal forward dive-roll recovery.");

                // --- CASE B: CONFIRMED HIT on boss -> triggers ONCE + Niko stays near impact & falls straight down! ---
                bossGo.transform.position = new Vector3(3.4f, 0f, 0f);
                nikoGo.transform.position = Vector3.zero;
                nikoGo.transform.rotation = Quaternion.LookRotation(Vector3.right);
                Physics.SyncTransforms();

                Assert.IsTrue(attack.RequestSmashPunch(null, nikoGo.transform, Vector3.right, true, bossGo.transform, bossGo.transform.position + Vector3.up * 1.8f));
                driver.ArmForNextPunchImpact();

                bool sawHold = false;
                bool sawFalling = false;
                bool sawLandedCollapse = false;
                bool enteredForwardRollAfterHit = false;
                Vector3 impactRootPos = Vector3.zero;

                for (int i = 0; i < 220 && state.Attacking; i++)
                {
                    bool prevConfirmed = state.AttackConfirmedHit;
                    attack.StepAirborne(
                        null, nikoGo.transform, null, null, 1f / 60f, Vector3.zero,
                        (Vector3 _, out float fy) => { fy = 0f; return true; },
                        delta => { nikoGo.transform.position += delta; return CollisionFlags.None; },
                        y => { var p = nikoGo.transform.position; p.y = y; nikoGo.transform.position = p; },
                        out _);
                    if (!prevConfirmed && state.AttackConfirmedHit)
                    {
                        impactRootPos = nikoGo.transform.position;
                    }
                    if (attack.ActivePunchPostImpactPhase == EtherealStar.Combat.CharacterAttackController.PunchPostImpactPhase.Hold) sawHold = true;
                    if (attack.ActivePunchPostImpactPhase == EtherealStar.Combat.CharacterAttackController.PunchPostImpactPhase.Falling) sawFalling = true;
                    if (attack.ActivePunchPostImpactPhase == EtherealStar.Combat.CharacterAttackController.PunchPostImpactPhase.LandedRecovery) sawLandedCollapse = true;
                    if (state.AttackInRecovery) enteredForwardRollAfterHit = true;
                }

                float postContactHorizTravel = Vector2.Distance(
                    new Vector2(impactRootPos.x, impactRootPos.z),
                    new Vector2(nikoGo.transform.position.x, nikoGo.transform.position.z));

                Assert.AreEqual(1, confirmedCount, "Confirmed punch must raise OnAttackConfirmedHit strictly ONCE.");
                Assert.AreEqual(1, driver.TotalImpactsTriggered, "Confirmed punch must fire impact presentation strictly ONCE.");
                Assert.IsTrue(director.IsPlaying, "Confirmed punch must activate Screen Impact.");
                Assert.IsTrue(driver.HasActiveRadialWaveVfx, "Confirmed punch must spawn slow circular radial wave.");
                Assert.Greater(driver.ActiveForwardWindCount, 0);
                Assert.Greater(driver.ActiveRearWindCount, 0);
                Assert.IsTrue(sawHold, "Niko must preserve the impact follow-through pose briefly before transitioning into the fall.");
                Assert.IsTrue(sawFalling, "Niko must transition into a controlled downward fall after confirmed contact.");
                Assert.IsTrue(sawLandedCollapse, "Niko must finish the downward fall in a stationary grounded collapse recovery.");
                Assert.IsFalse(enteredForwardRollAfterHit, "Niko must NOT continue forward into FlipKickRecovery roll after a confirmed hit.");
                Assert.Less(postContactHorizTravel, 0.50f,
                    $"Niko must retain his position around the impact area while falling down (drifted {postContactHorizTravel:F2}m).");
                Assert.AreEqual(0f, nikoGo.transform.position.y, 0.05f, "Niko must land cleanly on the floor directly beneath the impact zone.");
            }
            finally
            {
                ScreenImpactFrameState.Clear();
                Object.DestroyImmediate(nikoGo);
                Object.DestroyImmediate(dirGo);
                Object.DestroyImmediate(bossGo);
                Object.DestroyImmediate(dummyMesh);
                Object.DestroyImmediate(lib);
                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(preset);
                Object.DestroyImmediate(dummyPunch);
                Object.DestroyImmediate(dummyRecovery);
                Object.DestroyImmediate(dummyFall);
                Object.DestroyImmediate(dummyHardLand);
            }
        }

        [Test]
        public void VefectsOverviewAndHybridImpact_PreserveOriginalAnimePublishUniformsAndCycleAllThreeStyles()
        {
            ScreenImpactFrameState.Clear();
            GameObject dirGo = new("TestVefectsOverviewDirector");
            GameObject driverGo = new("TestVefectsOverviewDriver");
            ScreenImpactPreset originalPreset = ScreenImpactPreset.CreateRuntimeAnimePunchDefault();
            ScreenImpactPreset vefectsPreset = ScreenImpactPreset.CreateRuntimeVefectsOverviewDefault();
            ScreenImpactPreset hybridPreset = ScreenImpactPreset.CreateRuntimeAnimeVefectsHybridDefault();

            try
            {
                // 1. Original anime preset remains pure Stage 6 ProceduralCollision with zero hybrid overrides
                Assert.AreEqual(ScreenImpactAnimeStage.ProceduralCollision, originalPreset.Flashes[0].animeStage);
                Assert.AreEqual(0f, originalPreset.Flashes[0].animeCharStreakWarp, 1e-5f);
                Assert.AreEqual(0f, originalPreset.Flashes[0].animeHybridSceneReadability, 1e-5f);
                Assert.AreEqual(0.30f, originalPreset.Flashes[0].duration, 1e-4f);

                // 2. Hybrid preset uses Stage 6 ProceduralCollision + Vefects streaks + readable inverted scene/actors
                ScreenImpactTintFlash hybridStep = hybridPreset.Flashes[0];
                Assert.AreEqual(ScreenImpactAnimeStage.ProceduralCollision, hybridStep.animeStage);
                Assert.Greater(hybridStep.animeCharStreakWarp, 0.03f);
                Assert.Greater(hybridStep.animeCharStreakChroma, 0.25f);
                Assert.Greater(hybridStep.animeCharStreakAfterglow, 0.5f);
                Assert.Greater(hybridStep.animeHybridSceneReadability, 0.55f);

                // 3. Vefects Overview preset uses dedicated Stage 7 with Overview Scene defaults
                ScreenImpactTintFlash overviewStep = vefectsPreset.Flashes[0];
                Assert.AreEqual(ScreenImpactAnimeStage.VefectsOverview, overviewStep.animeStage);
                Assert.AreEqual(0.30f, overviewStep.duration, 1e-4f);
                Assert.Greater(overviewStep.vefectsWarpStrength, 0.03f);
                Assert.Greater(overviewStep.vefectsRingAmplitude, 1.5f);
                Assert.Greater(overviewStep.vefectsRingSpikes, 0.05f);
                Assert.Greater(overviewStep.vefectsZapIntensity, 0.5f);

                // 4. Sanitizing an uninitialized VefectsOverview step fills safe defaults while honoring explicit 0 overrides
                ScreenImpactTintFlash uninit = default;
                uninit.animeStage = ScreenImpactAnimeStage.VefectsOverview;
                ScreenImpactTintFlash.SanitizeVefectsOverviewSettings(ref uninit);
                Assert.AreEqual(ScreenImpactTintFlash.DefaultVefectsWarpStrength, uninit.vefectsWarpStrength, 1e-5f);
                Assert.AreEqual(ScreenImpactTintFlash.DefaultVefectsRingAmplitude, uninit.vefectsRingAmplitude, 1e-5f);

                ScreenImpactTintFlash zeroZap = ScreenImpactTintFlash.CreateVefectsOverviewStep();
                zeroZap.vefectsZapIntensity = 0f;
                ScreenImpactTintFlash.SanitizeVefectsOverviewSettings(ref zeroZap);
                Assert.AreEqual(0f, zeroZap.vefectsZapIntensity, 1e-5f,
                    "Explicitly disabling crimson Zap (0) must remain honored.");

                // 5. Director publishes pure Original (warp=0), Hybrid (warp>0 on Stage 6), and VefectsOverview (Stage 7)
                ScreenImpactDirector director = dirGo.AddComponent<ScreenImpactDirector>();
                var ctx = new ScreenImpactCollisionContext
                {
                    ContactWorldPos = new Vector3(0.5f, 1.4f, 0f),
                    ImpactDirection = Vector3.right,
                    AttackerWorldPos = new Vector3(-0.6f, 1.2f, 0f),
                    TargetWorldPos = new Vector3(1.5f, 1.5f, 0f),
                    TargetForward = Vector3.left,
                    TargetWorldRadius = 1.4f,
                    Intensity = 1.25f,
                    ProceduralSeed = 3.14f,
                    StyleOverride = -1,
                };

                director.PlayCollision(originalPreset, in ctx);
                director.Step(0.03f);
                Assert.AreEqual(ScreenImpactAnimeStage.ProceduralCollision, ScreenImpactFrameState.AnimeStage);
                Assert.AreEqual(0f, ScreenImpactFrameState.VefectsParamsA.x, 1e-5f,
                    "OriginalAnime must publish 0 character streak warp so its classic look stays untouched.");
                Assert.AreEqual(0f, ScreenImpactFrameState.VefectsParamsB.y, 1e-5f,
                    "OriginalAnime must publish 0 scene readability so its classic opaque graphic look stays untouched.");

                director.PlayCollision(hybridPreset, in ctx);
                director.Step(0.03f);
                Assert.AreEqual(ScreenImpactAnimeStage.ProceduralCollision, ScreenImpactFrameState.AnimeStage);
                Assert.AreEqual(hybridStep.animeCharStreakWarp, ScreenImpactFrameState.VefectsParamsA.x, 1e-4f);
                Assert.AreEqual(hybridStep.animeCharStreakChroma, ScreenImpactFrameState.VefectsParamsA.w, 1e-4f);
                Assert.AreEqual(hybridStep.animeCharStreakAfterglow, ScreenImpactFrameState.VefectsParamsB.x, 1e-4f);
                Assert.AreEqual(hybridStep.animeHybridSceneReadability, ScreenImpactFrameState.VefectsParamsB.y, 1e-4f);

                director.PlayCollision(vefectsPreset, in ctx);
                director.Step(0.03f);
                Assert.IsTrue(ScreenImpactFrameState.IsActive);
                Assert.AreEqual(ScreenImpactAnimeStage.VefectsOverview, ScreenImpactFrameState.AnimeStage);
                Assert.AreEqual(overviewStep.vefectsWarpStrength, ScreenImpactFrameState.VefectsParamsA.x, 1e-4f);
                Assert.AreEqual(overviewStep.vefectsRingAmplitude, ScreenImpactFrameState.VefectsParamsA.y, 1e-4f);
                Assert.AreEqual(overviewStep.vefectsRingSpikes, ScreenImpactFrameState.VefectsParamsA.z, 1e-4f);
                Assert.AreEqual(overviewStep.vefectsZapIntensity, ScreenImpactFrameState.VefectsParamsA.w, 1e-4f);
                Assert.AreEqual(overviewStep.vefectsZapColor, ScreenImpactFrameState.VefectsZapColor);

                // 6. Vefects release/wind delays stagger behind the Beat 2 spiky ring reveal
                float vefectsRelease = MeleeImpactVfxDriver.ComputeReleaseDelaySec(vefectsPreset, 1f);
                float originalRelease = MeleeImpactVfxDriver.ComputeReleaseDelaySec(originalPreset, 1f);
                Assert.Greater(vefectsRelease, originalRelease,
                    "Vefects Overview release wave should open at Beat 2->3 (~0.168s) after the black spiky ring expands.");

                // 7. Driver cycles cleanly through all 3 styles without mutating presets
                MeleeImpactVfxDriver driver = driverGo.AddComponent<MeleeImpactVfxDriver>();
                driver.ConfigurePresets(originalPreset, vefectsPreset, director, MeleeImpactStyle.AnimeVefectsHybrid, hybridPreset);
                Assert.AreEqual(MeleeImpactStyle.AnimeVefectsHybrid, driver.ActiveImpactStyle);
                Assert.AreSame(hybridPreset, driver.EffectivePreset);
                Assert.AreEqual(MeleeImpactStyle.OriginalAnime, driver.ToggleImpactStyle());
                Assert.AreSame(originalPreset, driver.EffectivePreset);
                Assert.AreEqual(MeleeImpactStyle.VefectsOverview, driver.ToggleImpactStyle());
                Assert.AreSame(vefectsPreset, driver.EffectivePreset);
                Assert.AreEqual(MeleeImpactStyle.AnimeVefectsHybrid, driver.ToggleImpactStyle());
                Assert.AreSame(hybridPreset, driver.EffectivePreset);

                director.Stop();
                Assert.IsFalse(ScreenImpactFrameState.IsActive);
            }
            finally
            {
                ScreenImpactFrameState.Clear();
                Object.DestroyImmediate(dirGo);
                Object.DestroyImmediate(driverGo);
                Object.DestroyImmediate(originalPreset);
                Object.DestroyImmediate(vefectsPreset);
                Object.DestroyImmediate(hybridPreset);
            }
        }

        [Test]
        public void RadialWaveOrientsToWorldSpaceImpactPlane_IndependentOfCameraOrbit_AndDirectionalBlurCohesionPublishes()
        {
            ScreenImpactFrameState.Clear();
            GameObject camGo = new("TestWaveOrientCam");
            GameObject dirGo = new("TestSmokeDirBlurDirector");
            GameObject targetGo = new("TrackedKnockbackTarget");
            CombatImpactReleaseVfx vfx = new();
            ScreenImpactPreset hybridPreset = ScreenImpactPreset.CreateRuntimeAnimeVefectsHybridDefault();
            ScreenImpactPreset originalPreset = ScreenImpactPreset.CreateRuntimeAnimePunchDefault();
            ScreenImpactPreset vefectsPreset = ScreenImpactPreset.CreateRuntimeVefectsOverviewDefault();

            try
            {
                Camera cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = 7f;
                cam.transform.rotation = CameraOrbitMath.ComputeOrbitRotation(45f, CameraOrbitMath.DefaultPitchDegrees, Vector3.zero);
                cam.transform.position = -(cam.transform.forward * 25f);

                // 1. Trigger compact 3D radial wave + directional connecting line for a punch along +X
                targetGo.transform.position = new Vector3(2.4f, 0f, 0.2f);
                Vector3 contact = new Vector3(1.5f, 1.4f, 0.2f);
                Vector3 targetCenter = new Vector3(2.4f, 1.6f, 0.2f);
                Vector3 punchDir = Vector3.right;
                Vector3 surfaceNormal = new Vector3(-0.96f, 0.28f, 0f).normalized;
                Vector3 expectedNormal = CombatImpactReleaseVfx.ComputeImpactWavePlaneNormal(punchDir, surfaceNormal);

                var waveSettings = CombatImpactReleaseVfx.RadialWaveSettings.Default;
                waveSettings.DelaySec = 0f;
                vfx.TriggerCircularRadialWave(contact, punchDir, 1.4f, 1.15f, 2.3f, Color.white, Color.cyan, in waveSettings, surfaceNormal, targetGo.transform, targetCenter);

                Assert.AreEqual(2, vfx.ActiveRadialWaveCount);
                Assert.IsTrue(vfx.HasActiveConnectingLine, "Impact must spawn the sleek connecting line from contact to target.");
                Assert.IsTrue(vfx.Has3DRadialWaveMesh,
                    "Radial wave must use a true 3D curved shockwave shell mesh rather than a flat 2D quad.");
                Assert.GreaterOrEqual(vfx.RadialWaveMeshLocalDepth, 0.95f,
                    "3D radial wave shell must carry genuine axial depth so side/oblique camera angles never collapse flat.");
                Assert.Greater(Mathf.Abs(Vector3.Dot(vfx.PrimaryRadialWaveWorldNormal, expectedNormal)), 0.999f,
                    "Radial wave plane normal must align directly with the world-space impact contact direction/normal.");

                // Render with camera at yaw=45°, then orbit camera to yaw=135° and yaw=225° at the exact same dt=0 step:
                // world-space rotation and plane normal must stay 100% locked to the impact contact plane (zero billboarding!).
                vfx.TickAndRender(0.05f, cam, 0);
                float initialLineLen = vfx.ConnectingLineLength;
                Quaternion rotYaw45 = vfx.PrimaryRadialWaveWorldRotation;
                Vector3 normalYaw45 = rotYaw45 * Vector3.forward;
                Assert.Greater(Mathf.Abs(Vector3.Dot(normalYaw45, expectedNormal)), 0.999f,
                    "Rendered quad plane normal must match impact plane normal rather than tilting toward camera.");

                cam.transform.rotation = CameraOrbitMath.ComputeOrbitRotation(135f, CameraOrbitMath.DefaultPitchDegrees, Vector3.zero);
                cam.transform.position = -(cam.transform.forward * 25f);
                vfx.TickAndRender(0f, cam, 0);
                Quaternion rotYaw135 = vfx.PrimaryRadialWaveWorldRotation;

                cam.transform.rotation = CameraOrbitMath.ComputeOrbitRotation(225f, CameraOrbitMath.DefaultPitchDegrees, Vector3.zero);
                cam.transform.position = -(cam.transform.forward * 25f);
                vfx.TickAndRender(0f, cam, 0);
                Quaternion rotYaw225 = vfx.PrimaryRadialWaveWorldRotation;

                Assert.Less(Quaternion.Angle(rotYaw45, rotYaw135), 0.01f,
                    "Orbiting the gameplay camera by 90 degrees must NOT change the radial wave's world-space orientation.");
                Assert.Less(Quaternion.Angle(rotYaw45, rotYaw225), 0.01f,
                    "Orbiting the gameplay camera by 180 degrees must NOT change the radial wave's world-space orientation.");

                // Move knocked-back target along +X (+punchDir): connecting line must visibly stretch from contact -> live target!
                targetGo.transform.position += Vector3.right * 3.8f;
                vfx.TickAndRender(0.08f, cam, 0);
                Assert.Less(Vector3.Distance(contact, vfx.ConnectingLineStart), 1e-4f,
                    "Connecting line must remain anchored at the confirmed contact point.");
                Assert.Greater(vfx.ConnectingLineLength, initialLineLen + 3.0f,
                    $"Connecting line must stretch live toward the target's knockback travel (len={vfx.ConnectingLineLength:F2}m vs init={initialLineLen:F2}m).");

                // Clean settle
                for (int i = 0; i < 65; i++)
                {
                    vfx.TickAndRender(1f / 60f, cam, 0);
                }
                Assert.IsFalse(vfx.HasActiveRadialWave);
                Assert.IsFalse(vfx.HasActiveConnectingLine);

                // 2. Verify sequence-wide directional blur cohesion remains intact across all 3 modes
                ScreenImpactDirector director = dirGo.AddComponent<ScreenImpactDirector>();
                var ctx = new ScreenImpactCollisionContext
                {
                    ContactWorldPos = new Vector3(0.5f, 1.4f, 0f),
                    ImpactDirection = Vector3.right,
                    AttackerWorldPos = new Vector3(-0.6f, 1.2f, 0f),
                    TargetWorldPos = new Vector3(1.5f, 1.5f, 0f),
                    TargetForward = Vector3.left,
                    TargetWorldRadius = 1.4f,
                    Intensity = 1.2f,
                    ProceduralSeed = 4.2f,
                    StyleOverride = -1,
                };

                director.PlayCollision(hybridPreset, in ctx);
                director.Step(0.02f);
                Assert.AreEqual(ScreenImpactTintFlash.DefaultDirectionalBlurCohesion, ScreenImpactFrameState.VefectsParamsB.z, 1e-4f,
                    "Hybrid mode must publish directional blur cohesion in VefectsParamsB.z.");

                director.PlayCollision(originalPreset, in ctx);
                director.Step(0.02f);
                Assert.AreEqual(ScreenImpactTintFlash.DefaultDirectionalBlurCohesion, ScreenImpactFrameState.VefectsParamsB.z, 1e-4f,
                    "OriginalAnime mode must publish directional blur cohesion in VefectsParamsB.z.");

                director.PlayCollision(vefectsPreset, in ctx);
                director.Step(0.02f);
                Assert.Greater(ScreenImpactFrameState.VefectsParamsB.w, 0.5f,
                    "VefectsOverview mode must publish directional blur cohesion in VefectsParamsB.w.");

                // Verify explicit 0 cohesion override is honored cleanly
                ScreenImpactTintFlash zeroBlurStep = ScreenImpactTintFlash.CreateAnimeVefectsHybridStep();
                zeroBlurStep.animeDirectionalBlurCohesion = 0f;
                var zeroReq = new ScreenImpactRequest
                {
                    Priority = 30,
                    Flashes = new[] { zeroBlurStep },
                    HasCollisionContext = true,
                    UseWorldImpactPoint = true,
                    WorldImpactPoint = ctx.ContactWorldPos,
                    WorldImpactDirection = ctx.ImpactDirection,
                    AttackerWorldPos = ctx.AttackerWorldPos,
                    TargetWorldPos = ctx.TargetWorldPos,
                    TargetWorldRadius = ctx.TargetWorldRadius,
                    ImpactIntensity = 1f,
                };
                director.Play(in zeroReq);
                director.Step(0.02f);
                Assert.AreEqual(0f, ScreenImpactFrameState.VefectsParamsB.z, 1e-5f,
                    "Explicitly disabling directional blur cohesion (0) must remain honored.");

                // Verify serialized preset assets contain explicit animeDirectionalBlurCohesion
                StringAssert.Contains("animeDirectionalBlurCohesion:", File.ReadAllText("Assets/Scripts/ScreenImpact/Presets/HitImpact_AnimeVefectsHybrid.asset"));
                StringAssert.Contains("animeDirectionalBlurCohesion:", File.ReadAllText("Assets/Scripts/ScreenImpact/Presets/HitImpact_AnimePunch.asset"));
                StringAssert.Contains("animeDirectionalBlurCohesion:", File.ReadAllText("Assets/Scripts/ScreenImpact/Presets/HitImpact_VefectsOverview.asset"));

                director.Stop();
                Assert.IsFalse(ScreenImpactFrameState.IsActive);
            }
            finally
            {
                ScreenImpactFrameState.Clear();
                vfx.Dispose();
                Object.DestroyImmediate(camGo);
                Object.DestroyImmediate(dirGo);
                Object.DestroyImmediate(targetGo);
                Object.DestroyImmediate(hybridPreset);
                Object.DestroyImmediate(originalPreset);
                Object.DestroyImmediate(vefectsPreset);
            }
        }

        private static Mesh BuildDummyMesh()
        {
            Mesh m = new() { name = "DummySubjectMesh" };
            m.vertices = new[] { Vector3.zero, new Vector3(0.4f, 1.8f, 0f), new Vector3(-0.4f, 1.8f, 0f) };
            m.triangles = new[] { 0, 1, 2 };
            m.RecalculateBounds();
            return m;
        }
    }
}
