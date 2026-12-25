using System.Collections.Generic;
using System.IO;
using EtherealStar.Combat;
using EtherealStar.Npc;
using EtherealStar.Vfx;
using NUnit.Framework;
using UnityEngine;

namespace EtherealStar.Vfx.Tests
{
    public sealed class SwordSlashVfxTests
    {
        [Test]
        public void SwordSlashTexturesAndMeshes_MatchSpecSteps1And5()
        {
            Assert.IsTrue(File.Exists("Assets/Textures/VFX/SwordSlash/TexMain.png"), "Expected TexMain.png texture.");
            Assert.IsTrue(File.Exists("Assets/Textures/VFX/SwordSlash/TexEdge.png"), "Expected TexEdge.png texture.");
            Assert.IsTrue(File.Exists("Assets/Textures/VFX/SwordSlash/TexNoise.png"), "Expected TexNoise.png texture.");

            Mesh mainCw = SwordSlashMeshKit.GetOrCreateMainArcMesh(clockwise: true);
            Mesh mainCcw = SwordSlashMeshKit.GetOrCreateMainArcMesh(clockwise: false);
            Mesh windCw = SwordSlashMeshKit.GetOrCreateWindArcMesh(clockwise: true);

            Assert.IsNotNull(mainCw);
            Assert.IsNotNull(mainCcw);
            Assert.IsNotNull(windCw);

            int expectedVerts = (SwordSlashMeshKit.ArcSegments + 1) * (SwordSlashMeshKit.RadialSegments + 1);
            int expectedTris = SwordSlashMeshKit.ArcSegments * SwordSlashMeshKit.RadialSegments * 6;
            Assert.AreEqual(expectedVerts, mainCw.vertexCount);
            Assert.AreEqual(expectedTris, mainCw.triangles.Length);
            Assert.AreEqual(expectedVerts, windCw.vertexCount);

            // Verify Step 1 flat uniform radii (R_in = 0.58, R_out = 1.00), square [0..1]^2 UVs, flat y = 0, zero NaN
            VerifyFlatArcGeometry(mainCw, SwordSlashMeshKit.MainInnerRadius, SwordSlashMeshKit.MainOuterRadius);
            VerifyFlatArcGeometry(windCw, SwordSlashMeshKit.WindInnerRadius, SwordSlashMeshKit.WindOuterRadius);

            // Verify Step 6 clockwise tangent convention:
            //   left  (180 deg) -> tangent (0, 0, +1)
            //   top   ( 90 deg) -> tangent (+1, 0, 0)
            //   right (  0 deg) -> tangent (0, 0, -1)
            const float span = 230f;
            SwordSlashMeshKit.SampleRingPointAndTangent(true, (205f - 180f) / span, 0.79f, out Vector3 pLeft, out Vector3 tLeft);
            SwordSlashMeshKit.SampleRingPointAndTangent(true, (205f - 90f) / span, 0.79f, out Vector3 pTop, out Vector3 tTop);
            SwordSlashMeshKit.SampleRingPointAndTangent(true, (205f - 0f) / span, 0.79f, out Vector3 pRight, out Vector3 tRight);

            Assert.AreEqual(0.79f, pTop.magnitude, 1e-3f);
            Assert.Less(Vector3.Distance(tLeft, new Vector3(0f, 0f, 1f)), 1e-3f);
            Assert.Less(Vector3.Distance(tTop, new Vector3(1f, 0f, 0f)), 1e-3f);
            Assert.Less(Vector3.Distance(tRight, new Vector3(0f, 0f, -1f)), 1e-3f);
        }

        [Test]
        public void SwordSlashMasterTimeline_MatchesEverySpecTimestampRow()
        {
            AssertRow(0.00f, expOffset: 1.00f, expErosion: 0.30f, expEdgeFade: 0.00f, expErosionWind: 0.05f, expWindAlpha: 0.00f);
            AssertRow(0.10f, expOffset: 0.80f, expErosion: 0.30f, expEdgeFade: 1.00f, expErosionWind: 0.05f, expWindAlpha: 0.35f);
            AssertRow(0.25f, expOffset: 0.50f, expErosion: 0.30f, expEdgeFade: 1.00f, expErosionWind: 0.07f, expWindAlpha: 0.35f, windErosionTol: 0.05f);
            AssertRow(0.50f, expOffset: 0.00f, expErosion: 0.30f, expEdgeFade: 0.84f, expErosionWind: 0.23f, expWindAlpha: 0.35f, edgeTol: 0.12f, windErosionTol: 0.06f);
            AssertRow(0.65f, expOffset: 0.00f, expErosion: 0.51f, expEdgeFade: 0.00f, expErosionWind: 0.36f, expWindAlpha: 0.35f, windErosionTol: 0.04f);
            AssertRow(0.75f, expOffset: 0.00f, expErosion: 0.65f, expEdgeFade: 0.00f, expErosionWind: 0.44f, expWindAlpha: 0.32f, windErosionTol: 0.04f, windAlphaTol: 0.05f);
            AssertRow(1.00f, expOffset: 0.00f, expErosion: 1.00f, expEdgeFade: 0.00f, expErosionWind: 0.55f, expWindAlpha: 0.00f);
        }

        [Test]
        public void SwordSlashVfx_Emits24TangentSparksOverFirstHalf_AndRetiresCleanly()
        {
            GameObject go = new("TestSlashVfxHost");
            SwordSlashVfx vfx = go.AddComponent<SwordSlashVfx>();

            try
            {
                var req = new SwordSlashRequest
                {
                    AnchorTransform = go.transform,
                    LocalOriginOffset = new Vector3(0f, 1.16f, 0.26f),
                    LocalPlaneEuler = new Vector3(6f, 4f, 10f),
                    Radius = 1.65f,
                    DurationSec = 0.40f,
                    Clockwise = true,
                    Settings = SwordSlashSettings.CreateForStyle(SwordSlashStyleKind.EnemySteel)
                };

                Assert.IsTrue(vfx.PlaySlash(in req));
                Assert.AreEqual(1, vfx.ActiveSlashCount);
                Assert.AreEqual(0, vfx.TotalSparksSpawned, "Sparks must not spawn ahead of the slash head at a=0.");

                // Advance through 0.40s (a = 1.00)
                const float dt = 1f / 120f;
                for (int i = 0; i < 48; i++)
                {
                    vfx.StepVfx(dt);
                }

                Assert.AreEqual(0, vfx.ActiveSlashCount, "Main slash must finish cleanly at a = 1.00 (0.40s).");
                Assert.AreEqual(24, vfx.TotalSparksSpawned, "Spec Step 6 requires 24 tangent sparks over a in [0.03, 0.48].");

                // Advance past a = 1.12 (0.45s): all sparks must be dead by a <= 1.10
                for (int i = 0; i < 8; i++)
                {
                    vfx.StepVfx(dt);
                }

                Assert.AreEqual(0, vfx.ActiveSparkCount, "All sparks must retire by a <= 1.10.");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Regression_ThreeCases_MainSwingSlashIdenticalToBaseline_HitSlashOnlyOnValidHit()
        {
            GameObject npcGo = new("TestNpcMainAndHitSlash");
            HumanoidNpcCombatConfig cfg = HumanoidNpcCombatConfig.CreateRuntimeDefault();
            cfg.locomotion.groundLayers = 0;

            HumanoidNpcMotor motor = npcGo.AddComponent<HumanoidNpcMotor>();
            HumanoidNpcAnimationDriver anim = npcGo.AddComponent<HumanoidNpcAnimationDriver>();
            SwordSlashVfx mainSwingVfx = npcGo.AddComponent<SwordSlashVfx>();
            HitConfirmedSlashVfx hitSlashVfx = npcGo.AddComponent<HitConfirmedSlashVfx>();
            HumanoidNpcCombatExecutor exec = npcGo.AddComponent<HumanoidNpcCombatExecutor>();
            HumanoidNpcBrain brain = npcGo.AddComponent<HumanoidNpcBrain>();

            // Prove zero coupling: mutate HitConfirmedSlashVfx settings aggressively; Main Swing Slash must stay untouched!
            hitSlashVfx.FixedWorldWidth = 3.80f;
            hitSlashVfx.VerticalOffset = 1.50f;
            hitSlashVfx.RollOffsetDegrees = 35f;

            GameObject farWhiffTarget = new("FarWhiffTarget");
            farWhiffTarget.transform.position = new Vector3(0f, 0f, 12.0f);

            GameObject validTarget = CreateTargetGo("ValidPlayerTarget", CombatFaction.Player, hp: 100f);
            validTarget.transform.position = new Vector3(0f, 0f, 1.85f);

            GameObject invalidTarget = CreateTargetGo("InvulnPlayerTarget", CombatFaction.Player, hp: 100f, invuln: true);
            invalidTarget.transform.position = new Vector3(0f, 0f, 1.85f);

            try
            {
                brain.Configure(cfg, motor, exec, anim);
                brain.EnsureInitialized();

                NpcAttackDefinition animeSlash = cfg.attacks.Find(a => a.attackId == "AnimeInwardSlash");
                Assert.IsNotNull(animeSlash);
                Assert.IsTrue(animeSlash.enableSwordSlashVfx);

                // Verify Main and Hit cached meshes are strictly separate instances
                Assert.AreNotSame(SwordSlashMeshKit.GetOrCreateMainArcMesh(true), SwordSlashMeshKit.GetOrCreateHitMainArcMesh(true));
                Assert.AreNotSame(SwordSlashMeshKit.GetOrCreateWindArcMesh(true), SwordSlashMeshKit.GetOrCreateHitWindArcMesh(true));
                Assert.AreNotSame(SwordSlashMeshKit.GetOrCreateImpactLineQuadMesh(), SwordSlashMeshKit.GetOrCreateHitImpactLineQuadMesh());

                // --- CASE 1: Swing with NO target (whiff) ---
                npcGo.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                brain.SetTarget(farWhiffTarget.transform);
                Assert.IsTrue(exec.TryStartAttack(animeSlash, farWhiffTarget.transform));

                Vector3 case1MainPos = Vector3.zero;
                Quaternion case1MainRot = Quaternion.identity;
                float case1MainRadius = 0f;
                bool case1MainCw = false;
                float case1MainLife = 0f;
                bool capturedCase1 = false;

                for (int i = 0; i < 90; i++)
                {
                    brain.StepNpc(1f / 60f);
                    mainSwingVfx.StepVfx(1f / 60f);
                    hitSlashVfx.StepVfx(1f / 60f);
                    if (!capturedCase1 && mainSwingVfx.TryGetActiveMainSlashPose(0, out case1MainPos, out case1MainRot, out case1MainRadius, out case1MainCw, out case1MainLife))
                    {
                        capturedCase1 = true;
                    }
                }

                Assert.IsTrue(capturedCase1, "Case 1 (No Target): Main Swing Slash MUST fire at approved swing beat.");
                Assert.AreEqual(1, mainSwingVfx.TotalSlashesPlayed);
                Assert.AreEqual(1.65f, case1MainRadius, 1e-3f, "Main Swing Slash radius must match locked 1.65 baseline.");
                Assert.AreEqual(0.40f, case1MainLife, 1e-3f, "Main Swing Slash lifetime must match locked 0.40s baseline.");
                Assert.IsTrue(case1MainCw, "Main Swing Slash sweep direction must match locked CW baseline.");
                Assert.AreEqual(0, hitSlashVfx.TotalHitSlashesPlayed, "Case 1 (No Target): Hit Slash MUST NOT fire.");

                // --- CASE 2: Swing hitting VALID target ---
                for (int i = 0; i < 120; i++) exec.StepCombat(1f / 60f, validTarget.transform);
                npcGo.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                brain.SetTarget(validTarget.transform);
                mainSwingVfx.ClearAll();
                hitSlashVfx.ClearAll();

                Assert.IsTrue(exec.TryStartAttack(animeSlash, validTarget.transform));
                Vector3 case2MainPos = Vector3.zero;
                Quaternion case2MainRot = Quaternion.identity;
                float case2MainRadius = 0f;
                bool case2MainCw = false;
                float case2MainLife = 0f;
                bool capturedCase2 = false;

                for (int i = 0; i < 90; i++)
                {
                    brain.StepNpc(1f / 60f);
                    mainSwingVfx.StepVfx(1f / 60f);
                    hitSlashVfx.StepVfx(1f / 60f);
                    if (!capturedCase2 && mainSwingVfx.TryGetActiveMainSlashPose(0, out case2MainPos, out case2MainRot, out case2MainRadius, out case2MainCw, out case2MainLife))
                    {
                        capturedCase2 = true;
                    }
                }

                Assert.IsTrue(capturedCase2);
                Assert.AreEqual(2, mainSwingVfx.TotalSlashesPlayed, "Case 2 (Valid Hit): Main Swing Slash must fire identically.");
                Assert.AreEqual(case1MainRadius, case2MainRadius, 1e-4f);
                Assert.AreEqual(case1MainLife, case2MainLife, 1e-4f);
                Assert.AreEqual(case1MainCw, case2MainCw);
                Assert.Less(Vector3.Distance(case1MainPos, case2MainPos), 0.05f, "Main Swing Slash position must match baseline.");
                Assert.Less(Quaternion.Angle(case1MainRot, case2MainRot), 2.0f, "Main Swing Slash rotation must match baseline.");
                Assert.AreEqual(1, hitSlashVfx.TotalHitSlashesPlayed, "Case 2 (Valid Hit): Isolated Hit Slash must fire once at target.");

                // --- CASE 3: Swing hitting INVALID (invulnerable) target ---
                for (int i = 0; i < 120; i++) exec.StepCombat(1f / 60f, invalidTarget.transform);
                npcGo.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                brain.SetTarget(invalidTarget.transform);
                mainSwingVfx.ClearAll();
                hitSlashVfx.ClearAll();

                Assert.IsTrue(exec.TryStartAttack(animeSlash, invalidTarget.transform));
                Vector3 case3MainPos = Vector3.zero;
                Quaternion case3MainRot = Quaternion.identity;
                float case3MainRadius = 0f;
                bool case3MainCw = false;
                float case3MainLife = 0f;
                bool capturedCase3 = false;

                for (int i = 0; i < 90; i++)
                {
                    brain.StepNpc(1f / 60f);
                    mainSwingVfx.StepVfx(1f / 60f);
                    hitSlashVfx.StepVfx(1f / 60f);
                    if (!capturedCase3 && mainSwingVfx.TryGetActiveMainSlashPose(0, out case3MainPos, out case3MainRot, out case3MainRadius, out case3MainCw, out case3MainLife))
                    {
                        capturedCase3 = true;
                    }
                }

                Assert.IsTrue(capturedCase3);
                Assert.AreEqual(3, mainSwingVfx.TotalSlashesPlayed, "Case 3 (Invalid Target): Main Swing Slash must still fire identically to baseline.");
                Assert.AreEqual(case1MainRadius, case3MainRadius, 1e-4f);
                Assert.AreEqual(case1MainLife, case3MainLife, 1e-4f);
                Assert.AreEqual(case1MainCw, case3MainCw);
                Assert.Less(Vector3.Distance(case1MainPos, case3MainPos), 0.05f);
                Assert.AreEqual(1, hitSlashVfx.TotalHitSlashesPlayed, "Case 3 (Invalid Target): Hit Slash MUST NOT increment on invalid target.");
            }
            finally
            {
                Object.DestroyImmediate(farWhiffTarget);
                Object.DestroyImmediate(validTarget);
                Object.DestroyImmediate(invalidTarget);
                Object.DestroyImmediate(npcGo);
                Object.DestroyImmediate(cfg);
            }
        }

        private static void VerifyFlatArcGeometry(Mesh mesh, float expectedRIn, float expectedROut)
        {
            Vector3[] verts = mesh.vertices;
            Vector2[] uvs = mesh.uv;
            float minU = float.MaxValue, maxU = float.MinValue;
            float minV = float.MaxValue, maxV = float.MinValue;
            float minR = float.MaxValue, maxR = float.MinValue;

            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 p = verts[i];
                Assert.IsFalse(float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z));
                Assert.AreEqual(0f, p.y, 1e-5f, "Arc mesh must lie flat in the local slash plane.");

                float r = Mathf.Sqrt(p.x * p.x + p.z * p.z);
                if (r < minR) minR = r;
                if (r > maxR) maxR = r;
                if (uvs[i].x < minU) minU = uvs[i].x;
                if (uvs[i].x > maxU) maxU = uvs[i].x;
                if (uvs[i].y < minV) minV = uvs[i].y;
                if (uvs[i].y > maxV) maxV = uvs[i].y;
            }

            Assert.AreEqual(expectedRIn, minR, 1e-3f);
            Assert.AreEqual(expectedROut, maxR, 1e-3f);
            Assert.AreEqual(0f, minU, 1e-4f);
            Assert.AreEqual(1f, maxU, 1e-4f);
            Assert.AreEqual(0f, minV, 1e-4f);
            Assert.AreEqual(1f, maxV, 1e-4f);
        }

        private static void AssertRow(
            float a,
            float expOffset,
            float expErosion,
            float expEdgeFade,
            float expErosionWind,
            float expWindAlpha,
            float edgeTol = 0.01f,
            float windErosionTol = 0.02f,
            float windAlphaTol = 0.01f)
        {
            SwordSlashTimelineSample s = SwordSlashTimelineSample.Evaluate(a, 0.35f);
            Assert.AreEqual(expOffset, s.Offset, 0.01f, $"offset at a={a}");
            Assert.AreEqual(expErosion, s.Erosion, 0.01f, $"erosion at a={a}");
            Assert.AreEqual(expEdgeFade, s.EdgeFade, edgeTol, $"edgeFade at a={a}");
            Assert.AreEqual(expErosionWind, s.ErosionWind, windErosionTol, $"erosionWind at a={a}");
            Assert.AreEqual(expWindAlpha, s.WindAlpha, windAlphaTol, $"windAlpha at a={a}");
        }

        // =========================================================================
        // STEP 7: TANGENT IMPACT LINE TESTS (All 8 required verification cases)
        // =========================================================================

        [Test]
        public void Step7_NormalSlash_ImpactLinePopsOnce_WithCorrectTimingAndGeometry()
        {
            Mesh quad = SwordSlashMeshKit.GetOrCreateImpactLineQuadMesh();
            Assert.IsNotNull(quad);
            Assert.AreEqual(4, quad.vertexCount, "Step 7 must be exactly 1 flat quad (4 vertices).");
            Assert.AreEqual(6, quad.triangles.Length, "Step 7 must be exactly 1 flat quad (2 triangles).");

            GameObject go = new("TestStep7Normal");
            SwordSlashVfx vfx = go.AddComponent<SwordSlashVfx>();
            try
            {
                var req = new SwordSlashRequest
                {
                    AnchorTransform = go.transform,
                    LocalOriginOffset = Vector3.zero,
                    LocalPlaneEuler = Vector3.zero,
                    Radius = 1.0f,
                    DurationSec = 0.40f,
                    Clockwise = true,
                    Settings = SwordSlashSettings.CreateForStyle(SwordSlashStyleKind.EnemySteel)
                };

                Assert.IsTrue(vfx.PlayNormal(in req));

                // a = 0.05 (0.02s): before impactStartAge (0.10) -> invisible
                vfx.StepVfx(0.02f);
                Assert.AreEqual(0, vfx.ActiveImpactCount);

                // a = 0.34 (0.136s): peak -> visible, alpha ~1.0, full length, extending far past +1.0 on right
                vfx.StepVfx(0.116f);
                Assert.AreEqual(1, vfx.ActiveImpactCount);
                Assert.AreEqual(1, vfx.TotalImpactsPopped);
                Assert.IsTrue(vfx.TryGetActiveImpactState(
                    0, out Vector3 anchorWS, out _, out Vector3 scaleWS, out Vector3 leftWS, out Vector3 rightWS, out float alpha, out Color impColor));

                Assert.AreEqual(1.0f, alpha, 0.02f);
                Assert.AreEqual(Color.white, impColor);
                Assert.AreEqual(0.995f, anchorWS.z, 0.01f, "Anchor Y (Z in XZ slash plane) must be tangent to outer rim.");
                Assert.AreEqual(-0.664f, leftWS.x, 0.02f);
                Assert.AreEqual(1.796f, rightWS.x, 0.02f, "Peak line must extend well past R_out (+1.0) on the right.");
                Assert.AreEqual(0.035f, scaleWS.z, 0.002f, "Peak thickness/radius must match 0.035.");

                // a = 0.55 (0.22s): past impactEndAge (0.51) -> gone while arc still eroding!
                vfx.StepVfx(0.084f);
                Assert.AreEqual(0, vfx.ActiveImpactCount, "Impact line must disappear while arc is still eroding.");
                Assert.AreEqual(1, vfx.ActiveSlashCount, "Main arc must still be active and eroding at a=0.55.");
                Assert.AreEqual(1, vfx.TotalImpactsPopped, "Impact line must pop exactly once per slash.");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Step7_CritSlash_ArcGold_ImpactLineStaysPaleWhite()
        {
            GameObject go = new("TestStep7Crit");
            SwordSlashVfx vfx = go.AddComponent<SwordSlashVfx>();
            try
            {
                SwordSlashSettings goldSettings = SwordSlashSettings.CreateForStyle(SwordSlashStyleKind.HeavyGold);
                Assert.Greater(goldSettings.Color.r, 0.95f);
                Assert.Less(goldSettings.Color.b, 0.35f, "Crit arc color must be gold.");
                Assert.AreEqual(Color.white, goldSettings.ImpactColor, "Crit preset ImpactColor must remain pale white.");

                var req = new SwordSlashRequest
                {
                    AnchorTransform = go.transform,
                    Radius = 1.0f,
                    DurationSec = 0.40f,
                    Clockwise = true,
                    Settings = SwordSlashSettings.CreateForStyle(SwordSlashStyleKind.EnemySteel)
                };

                Assert.IsTrue(vfx.PlayCrit(in req));
                vfx.StepVfx(0.136f); // a = 0.34 peak

                Assert.IsTrue(vfx.TryGetActiveImpactState(0, out _, out _, out _, out _, out _, out float alpha, out Color impCol));
                Assert.Greater(alpha, 0.95f);
                Assert.AreEqual(1.0f, impCol.r, 1e-4f);
                Assert.AreEqual(1.0f, impCol.g, 1e-4f);
                Assert.AreEqual(1.0f, impCol.b, 1e-4f, "PlayCrit must NOT tint the Step 7 impact line gold.");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Step7_FlipX_MirrorsImpactLineToExtendLeft()
        {
            GameObject go = new("TestStep7FlipX");
            SwordSlashVfx vfx = go.AddComponent<SwordSlashVfx>();
            try
            {
                var req = new SwordSlashRequest
                {
                    AnchorTransform = go.transform,
                    Radius = 1.0f,
                    DurationSec = 0.40f,
                    Clockwise = false, // Flip X!
                    Settings = SwordSlashSettings.CreateForStyle(SwordSlashStyleKind.EnemySteel)
                };

                Assert.IsTrue(vfx.PlaySlash(in req));
                vfx.StepVfx(0.136f); // a = 0.34 peak

                Assert.IsTrue(vfx.TryGetActiveImpactState(
                    0, out Vector3 anchorWS, out _, out _, out Vector3 shortEndWS, out Vector3 longTipWS, out _, out _));

                Assert.AreEqual(+0.32f, anchorWS.x, 0.01f, "Flipped anchor X must mirror from -0.32 to +0.32.");
                Assert.AreEqual(0.995f, anchorWS.z, 0.01f);
                Assert.AreEqual(+0.664f, shortEndWS.x, 0.02f, "Short taper end must mirror to upper-right.");
                Assert.AreEqual(-1.796f, longTipWS.x, 0.02f, "Long tapered tip must mirror to extend past -1.0 on the LEFT.");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Step7_Rotations0_90_180_270_RotateLineInLockstepWithArc()
        {
            float[] angles = { 0f, 90f, 180f, 270f };
            Vector3 baseAnchorLocal = new(-0.32f, 0.03f, 0.995f);
            Vector3 baseRightTipLocal = new(1.796f, 0.03f, 0.995f);

            for (int i = 0; i < angles.Length; i++)
            {
                GameObject go = new($"TestStep7Rot_{angles[i]}");
                go.transform.rotation = Quaternion.Euler(0f, angles[i], 0f);
                SwordSlashVfx vfx = go.AddComponent<SwordSlashVfx>();
                try
                {
                    var req = new SwordSlashRequest
                    {
                        AnchorTransform = go.transform,
                        Radius = 1.0f,
                        DurationSec = 0.40f,
                        Clockwise = true,
                        Settings = SwordSlashSettings.CreateForStyle(SwordSlashStyleKind.EnemySteel)
                    };

                    Assert.IsTrue(vfx.PlaySlash(in req));
                    vfx.StepVfx(0.136f); // a = 0.34 peak

                    Assert.IsTrue(vfx.TryGetActiveImpactState(
                        0, out Vector3 anchorWS, out _, out _, out _, out Vector3 rightWS, out _, out _));

                    Quaternion rot = Quaternion.Euler(0f, angles[i], 0f);
                    Vector3 expAnchor = rot * baseAnchorLocal;
                    Vector3 expTip = rot * baseRightTipLocal;

                    Assert.Less(Vector3.Distance(anchorWS, expAnchor), 0.02f, $"Anchor mismatch at rot={angles[i]} deg");
                    Assert.Less(Vector3.Distance(rightWS, expTip), 0.03f, $"Right tip mismatch at rot={angles[i]} deg");
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void Step7_Scales05x_1x_2x_ScaleProportionallyAndStayThin()
        {
            float[] scales = { 0.5f, 1.0f, 2.0f };
            for (int i = 0; i < scales.Length; i++)
            {
                float sc = scales[i];
                GameObject go = new($"TestStep7Scale_{sc}");
                go.transform.localScale = Vector3.one * sc;
                SwordSlashVfx vfx = go.AddComponent<SwordSlashVfx>();
                try
                {
                    var req = new SwordSlashRequest
                    {
                        AnchorTransform = go.transform,
                        Radius = 1.0f,
                        DurationSec = 0.40f,
                        Clockwise = true,
                        Settings = SwordSlashSettings.CreateForStyle(SwordSlashStyleKind.EnemySteel)
                    };

                    Assert.IsTrue(vfx.PlaySlash(in req));
                    vfx.StepVfx(0.136f); // a = 0.34 peak

                    Assert.IsTrue(vfx.TryGetActiveImpactState(
                        0, out Vector3 anchorWS, out _, out Vector3 quadScale, out Vector3 leftWS, out Vector3 rightWS, out _, out _));

                    Assert.AreEqual(0.995f * sc, anchorWS.z, 0.01f * sc);
                    Assert.AreEqual(2.46f * sc, Vector3.Distance(leftWS, rightWS), 0.03f * sc);
                    Assert.AreEqual(0.035f, quadScale.z / sc, 0.002f, "Thickness/radius ratio must stay 0.035 across all scales.");
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void Step7_ImpactDisabled_ReproducesExactBaselineSteps1To6()
        {
            GameObject go = new("TestStep7Disabled");
            SwordSlashVfx vfx = go.AddComponent<SwordSlashVfx>();
            try
            {
                SwordSlashSettings disabled = SwordSlashSettings.CreateForStyle(SwordSlashStyleKind.EnemySteel).WithImpactEnabled(false);
                var req = new SwordSlashRequest
                {
                    AnchorTransform = go.transform,
                    Radius = 1.0f,
                    DurationSec = 0.40f,
                    Clockwise = true,
                    Settings = disabled
                };

                Assert.IsTrue(vfx.PlaySlash(in req));
                const float dt = 1f / 120f;
                for (int i = 0; i < 48; i++)
                {
                    vfx.StepVfx(dt);
                    Assert.AreEqual(0, vfx.ActiveImpactCount, "No impact line may ever appear when impactEnabled is false.");
                }

                Assert.AreEqual(0, vfx.TotalImpactsPopped);
                Assert.AreEqual(24, vfx.TotalSparksSpawned, "Steps 1-6 spark count must be unchanged.");
                Assert.AreEqual(0, vfx.ActiveSlashCount);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Step7_Pool20Plays_NoStuckLineNoLeakAndHiddenBetweenPlays()
        {
            GameObject go = new("TestStep7Pool20");
            SwordSlashVfx vfx = go.AddComponent<SwordSlashVfx>();
            try
            {
                var req = new SwordSlashRequest
                {
                    AnchorTransform = go.transform,
                    Radius = 1.0f,
                    DurationSec = 0.40f,
                    Clockwise = true,
                    Settings = SwordSlashSettings.CreateForStyle(SwordSlashStyleKind.EnemySteel)
                };

                for (int play = 1; play <= 20; play++)
                {
                    // Between plays: zero active slashes, zero visible impact lines
                    Assert.AreEqual(0, vfx.ActiveSlashCount, $"Stuck slash before play {play}");
                    Assert.AreEqual(0, vfx.ActiveImpactCount, $"Stuck impact line before play {play}");

                    Assert.IsTrue(vfx.PlaySlash(in req));
                    Assert.AreEqual(0, vfx.ActiveImpactCount, $"Impact visible immediately at a=0 on play {play}");

                    // Step to peak (a = 0.34)
                    vfx.StepVfx(0.136f);
                    Assert.AreEqual(1, vfx.ActiveImpactCount, $"Impact missing at peak on play {play}");

                    // Step past impact end (a = 0.60)
                    vfx.StepVfx(0.104f);
                    Assert.AreEqual(0, vfx.ActiveImpactCount, $"Impact stuck past endAge on play {play}");

                    // Finish slash + lingering sparks (a = 1.15)
                    vfx.StepVfx(0.220f);
                    Assert.AreEqual(0, vfx.ActiveSlashCount);
                    Assert.AreEqual(0, vfx.ActiveImpactCount);
                    Assert.AreEqual(0, vfx.ActiveSparkCount);
                }

                Assert.AreEqual(20, vfx.TotalSlashesPlayed);
                Assert.AreEqual(20, vfx.TotalImpactsPopped);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // =========================================================================
        // ISOLATED HIT SLASH (HitConfirmedSlashVfx) TESTS
        // =========================================================================

        [Test]
        public void HitConfirmed_WhiffMissDodgeFriendlyInvulnerableDeadEnv_NeverSpawnSlash()
        {
            GameObject attacker = new("TestAttacker");
            HitConfirmedSlashVfx vfx = attacker.AddComponent<HitConfirmedSlashVfx>();
            GameObject friendly = CreateTargetGo("Friendly", CombatFaction.Player, hp: 100f);
            GameObject invuln = CreateTargetGo("Invuln", CombatFaction.Enemy, hp: 100f, invuln: true);
            GameObject dodging = CreateTargetGo("Dodging", CombatFaction.Enemy, hp: 100f, dodging: true);
            GameObject dead = CreateTargetGo("Dead", CombatFaction.Enemy, hp: 100f, dead: true);
            GameObject blocked = CreateTargetGo("Blocked", CombatFaction.Enemy, hp: 100f, blocking: true);
            GameObject envWall = new("EnvWall");
            BoxCollider envCol = envWall.AddComponent<BoxCollider>();

            try
            {
                Assert.IsFalse(ResolveAndPresentHitSlash(vfx, attacker.transform, null, swingId: 1, isCrit: false));
                Assert.IsFalse(ResolveAndPresentHitSlash(vfx, attacker.transform, dodging.GetComponent<Collider>(), swingId: 2, isCrit: false));
                Assert.IsFalse(ResolveAndPresentHitSlash(vfx, attacker.transform, friendly.GetComponent<Collider>(), swingId: 3, isCrit: false));
                Assert.IsFalse(ResolveAndPresentHitSlash(vfx, attacker.transform, invuln.GetComponent<Collider>(), swingId: 4, isCrit: false));
                Assert.IsFalse(ResolveAndPresentHitSlash(vfx, attacker.transform, dead.GetComponent<Collider>(), swingId: 5, isCrit: false));
                Assert.IsFalse(ResolveAndPresentHitSlash(vfx, attacker.transform, envCol, swingId: 6, isCrit: false));
                Assert.IsFalse(ResolveAndPresentHitSlash(vfx, attacker.transform, blocked.GetComponent<Collider>(), swingId: 7, isCrit: false));

                var zeroCtx = new SwordSlashHitContext
                {
                    SwingId = 8, TargetId = 88, HitPoint = Vector3.zero, TargetAimPoint = Vector3.up,
                    AttackDirection = Vector3.right, DamageDealt = 0f, ShieldDamageDealt = 0f, Accepted = true
                };
                Assert.IsFalse(vfx.PlayAtHit(in zeroCtx));

                Assert.AreEqual(0, vfx.TotalHitSlashesPlayed, "None of the rejected cases may spawn a Hit Slash.");

                vfx.SpawnOnZeroDamageHit = true;
                Assert.IsTrue(vfx.PlayAtHit(in zeroCtx));
                Assert.AreEqual(1, vfx.TotalHitSlashesPlayed);
            }
            finally
            {
                Object.DestroyImmediate(attacker);
                Object.DestroyImmediate(friendly);
                Object.DestroyImmediate(invuln);
                Object.DestroyImmediate(dodging);
                Object.DestroyImmediate(dead);
                Object.DestroyImmediate(blocked);
                Object.DestroyImmediate(envWall);
            }
        }

        [Test]
        public void HitConfirmed_ValidHitAndCritHit_SpawnAtBlendedTargetPos_CritKeepsPaleImpact()
        {
            GameObject attacker = new("TestAttacker");
            HitConfirmedSlashVfx vfx = attacker.AddComponent<HitConfirmedSlashVfx>();
            GameObject enemy = CreateTargetGo("ValidEnemy", CombatFaction.Enemy, hp: 200f);
            enemy.transform.position = new Vector3(4f, 0f, 0f);

            try
            {
                Vector3 hitPt = new(3.5f, 0.9f, 0f);
                Vector3 aimPt = enemy.GetComponent<CombatTargetEntity>().AimPointWorld;
                Vector3 expectedPos = Vector3.Lerp(hitPt, aimPt, 0.65f);

                Assert.IsTrue(ResolveAndPresentHitSlash(vfx, attacker.transform, enemy.GetComponent<Collider>(), swingId: 10, isCrit: false, hitPointOverride: hitPt));
                Assert.AreEqual(1, vfx.ActiveSlashCount);
                Assert.IsTrue(vfx.TryGetActiveSlashState(0, out Vector3 wPos, out _, out float rad, out bool cw, out bool isCrit, out Color arcCol, out Color impCol, out int sId, out int tId, out _));
                Assert.Less(Vector3.Distance(wPos, expectedPos), 0.01f);
                Assert.AreEqual(vfx.FixedWorldWidth * 0.5f, rad, 1e-3f);
                Assert.IsTrue(cw);
                Assert.IsFalse(isCrit);
                Assert.AreEqual(Color.white, arcCol);
                Assert.AreEqual(Color.white, impCol);
                Assert.AreEqual(10, sId);
                Assert.AreEqual(enemy.GetInstanceID(), tId);

                vfx.ClearAll();

                Assert.IsTrue(ResolveAndPresentHitSlash(vfx, attacker.transform, enemy.GetComponent<Collider>(), swingId: 11, isCrit: true, hitPointOverride: hitPt));
                Assert.IsTrue(vfx.TryGetActiveSlashState(0, out _, out _, out _, out _, out isCrit, out arcCol, out impCol, out _, out _, out _));
                Assert.IsTrue(isCrit);
                Assert.Greater(arcCol.r, 0.95f);
                Assert.Less(arcCol.b, 0.35f);
                Assert.AreEqual(Color.white, impCol);
            }
            finally
            {
                Object.DestroyImmediate(attacker);
                Object.DestroyImmediate(enemy);
            }
        }

        [Test]
        public void HitConfirmed_MultiChildColliders_MultiTargets_AndSecondSwingReuse()
        {
            GameObject attacker = new("TestAttacker");
            HitConfirmedSlashVfx vfx = attacker.AddComponent<HitConfirmedSlashVfx>();

            GameObject t1 = CreateTargetGo("MultiColliderEnemy", CombatFaction.Enemy, hp: 200f);
            GameObject cA = new("ChildColA"); cA.transform.SetParent(t1.transform, false); BoxCollider colA = cA.AddComponent<BoxCollider>();
            GameObject cB = new("ChildColB"); cB.transform.SetParent(t1.transform, false); BoxCollider colB = cB.AddComponent<BoxCollider>();
            GameObject cC = new("ChildColC"); cC.transform.SetParent(t1.transform, false); BoxCollider colC = cC.AddComponent<BoxCollider>();

            GameObject t2 = CreateTargetGo("Enemy2", CombatFaction.Enemy, hp: 200f);
            t2.transform.position = new Vector3(2f, 0f, 0f);
            GameObject t3 = CreateTargetGo("Enemy3", CombatFaction.Enemy, hp: 200f);
            t3.transform.position = new Vector3(4f, 0f, 0f);

            try
            {
                var hitSet = new HashSet<int>();
                Assert.IsTrue(ResolveAndPresentHitSlash(vfx, attacker.transform, colA, swingId: 20, isCrit: false, sharedSwingSet: hitSet));
                Assert.IsFalse(ResolveAndPresentHitSlash(vfx, attacker.transform, colB, swingId: 20, isCrit: false, sharedSwingSet: hitSet));
                Assert.IsFalse(ResolveAndPresentHitSlash(vfx, attacker.transform, colC, swingId: 20, isCrit: false, sharedSwingSet: hitSet));
                Assert.AreEqual(1, vfx.TotalHitSlashesPlayed);

                Assert.IsTrue(ResolveAndPresentHitSlash(vfx, attacker.transform, t2.GetComponent<Collider>(), swingId: 20, isCrit: false, sharedSwingSet: hitSet));
                Assert.IsTrue(ResolveAndPresentHitSlash(vfx, attacker.transform, t3.GetComponent<Collider>(), swingId: 20, isCrit: false, sharedSwingSet: hitSet));
                Assert.AreEqual(3, vfx.TotalHitSlashesPlayed);
                Assert.AreEqual(3, vfx.ActiveSlashCount);

                var hitSet2 = new HashSet<int>();
                Assert.IsTrue(ResolveAndPresentHitSlash(vfx, attacker.transform, colA, swingId: 21, isCrit: false, sharedSwingSet: hitSet2));
                Assert.AreEqual(4, vfx.TotalHitSlashesPlayed);
            }
            finally
            {
                Object.DestroyImmediate(attacker);
                Object.DestroyImmediate(t1);
                Object.DestroyImmediate(t2);
                Object.DestroyImmediate(t3);
            }
        }

        [Test]
        public void HitConfirmed_KillingBlow_SnapshotsPreDeathPosAndSurvivesTargetDisable()
        {
            GameObject attacker = new("TestAttacker");
            HitConfirmedSlashVfx vfx = attacker.AddComponent<HitConfirmedSlashVfx>();
            GameObject fragile = CreateTargetGo("FragileEnemy", CombatFaction.Enemy, hp: 15f, disableOnDeath: true);
            fragile.transform.position = new Vector3(6f, 0f, 3f);

            try
            {
                Vector3 preDeathAim = fragile.GetComponent<CombatTargetEntity>().AimPointWorld;
                Assert.IsTrue(ResolveAndPresentHitSlash(vfx, attacker.transform, fragile.GetComponent<Collider>(), swingId: 30, isCrit: true, damage: 50f, hitPointOverride: preDeathAim));

                Assert.IsFalse(fragile.activeSelf);
                Assert.IsFalse(fragile.GetComponent<CombatTargetEntity>().IsAlive);
                Assert.AreEqual(1, vfx.ActiveSlashCount);
                Assert.IsTrue(vfx.TryGetActiveSlashState(0, out Vector3 wPos, out _, out _, out _, out _, out _, out _, out _, out _, out _));
                Assert.Less(Vector3.Distance(wPos, preDeathAim), 0.01f);

                Object.DestroyImmediate(fragile);
                fragile = null;
                vfx.StepVfx(0.136f);
                Assert.AreEqual(1, vfx.ActiveSlashCount);
                Assert.AreEqual(1, vfx.ActiveImpactCount);
                vfx.StepVfx(0.30f);
                Assert.AreEqual(0, vfx.ActiveSlashCount);
            }
            finally
            {
                Object.DestroyImmediate(attacker);
                if (fragile != null) Object.DestroyImmediate(fragile);
            }
        }

        [Test]
        public void HitConfirmed_WorldSpaceIndependence_MovingAttackerTargetCameraDoesNotDragSlash()
        {
            GameObject attacker = new("TestAttacker");
            HitConfirmedSlashVfx vfx = attacker.AddComponent<HitConfirmedSlashVfx>();
            GameObject target = CreateTargetGo("MovingTarget", CombatFaction.Enemy, hp: 200f);
            target.transform.position = new Vector3(3f, 0f, 2f);

            GameObject camGo = new("TestCamera");
            Camera cam = camGo.AddComponent<Camera>();
            camGo.transform.SetPositionAndRotation(new Vector3(0f, 5f, -6f), Quaternion.LookRotation(new Vector3(0f, -0.5f, 1f), Vector3.up));

            try
            {
                Assert.IsTrue(ResolveAndPresentHitSlash(vfx, attacker.transform, target.GetComponent<Collider>(), swingId: 40, isCrit: false, viewCam: cam));
                Assert.IsTrue(vfx.TryGetActiveSlashState(0, out Vector3 spawnPos, out Quaternion spawnRot, out float spawnRad, out _, out _, out _, out _, out _, out _, out _));

                attacker.transform.SetPositionAndRotation(new Vector3(-25f, 10f, -15f), Quaternion.Euler(0f, 145f, 0f));
                target.transform.SetPositionAndRotation(new Vector3(40f, 5f, 30f), Quaternion.Euler(0f, -90f, 0f));
                camGo.transform.SetPositionAndRotation(new Vector3(18f, 12f, 22f), Quaternion.Euler(35f, 210f, 0f));

                vfx.StepVfx(0.136f);
                Assert.IsTrue(vfx.TryGetActiveSlashState(0, out Vector3 midPos, out Quaternion midRot, out float midRad, out _, out _, out _, out _, out _, out _, out _));

                Assert.AreEqual(spawnPos, midPos);
                Assert.Less(Quaternion.Angle(spawnRot, midRot), 1e-4f);
                Assert.AreEqual(spawnRad, midRad, 1e-4f);
            }
            finally
            {
                Object.DestroyImmediate(attacker);
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(camGo);
            }
        }

        [Test]
        public void HitConfirmed_AttackerLeftVsRight_MirrorsArcSparksAndImpactLineCleanly()
        {
            GameObject camGo = new("TestCamera");
            Camera cam = camGo.AddComponent<Camera>();
            camGo.transform.SetPositionAndRotation(new Vector3(0f, 0f, -10f), Quaternion.identity);

            GameObject host = new("TestHitVfxHost");
            HitConfirmedSlashVfx vfx = host.AddComponent<HitConfirmedSlashVfx>();

            try
            {
                var leftCtx = new SwordSlashHitContext
                {
                    SwingId = 50, TargetId = 1, HitPoint = Vector3.zero, TargetAimPoint = Vector3.zero,
                    AttackDirection = Vector3.right, DamageDealt = 25f, Accepted = true, ViewCamera = cam
                };
                Assert.IsTrue(vfx.PlayAtHit(in leftCtx));
                vfx.StepVfx(0.136f);
                Assert.IsTrue(vfx.TryGetActiveSlashState(0, out _, out _, out _, out bool cwLeft, out _, out _, out _, out _, out _, out _));
                Assert.IsTrue(vfx.TryGetActiveImpactState(0, out _, out _, out _, out _, out Vector3 tipRight, out _, out _));
                Assert.IsTrue(cwLeft);
                Assert.Greater(tipRight.x, 1.0f);
                Assert.Greater(vfx.ActiveSparkCount, 0);
                vfx.ClearAll();

                var rightCtx = new SwordSlashHitContext
                {
                    SwingId = 51, TargetId = 1, HitPoint = Vector3.zero, TargetAimPoint = Vector3.zero,
                    AttackDirection = Vector3.left, DamageDealt = 25f, Accepted = true, ViewCamera = cam
                };
                Assert.IsTrue(vfx.PlayAtHit(in rightCtx));
                vfx.StepVfx(0.136f);
                Assert.IsTrue(vfx.TryGetActiveSlashState(0, out _, out _, out _, out bool cwRight, out _, out _, out _, out _, out _, out _));
                Assert.IsTrue(vfx.TryGetActiveImpactState(0, out _, out _, out Vector3 scaleRight, out _, out Vector3 tipLeft, out _, out _));
                Assert.IsFalse(cwRight);
                Assert.Less(tipLeft.x, -1.0f);
                Assert.Greater(scaleRight.x, 0f);
            }
            finally
            {
                Object.DestroyImmediate(host);
                Object.DestroyImmediate(camGo);
            }
        }

        [Test]
        public void HitConfirmed_Rapid20AlternatingHits_PoolResetsColorCritFlipAndSortingCleanly()
        {
            GameObject camGo = new("TestCamera");
            Camera cam = camGo.AddComponent<Camera>();
            camGo.transform.SetPositionAndRotation(new Vector3(0f, 0f, -10f), Quaternion.identity);

            GameObject host = new("TestHitVfxHost");
            HitConfirmedSlashVfx vfx = host.AddComponent<HitConfirmedSlashVfx>();
            vfx.ScaleMode = SwordSlashScaleMode.FitTarget;

            try
            {
                for (int i = 1; i <= 20; i++)
                {
                    bool expectCrit = (i % 2) == 0;
                    bool attackerOnLeft = (i % 3) != 0;
                    var ctx = new SwordSlashHitContext
                    {
                        SwingId = 100 + i,
                        TargetId = 500 + (i % 4),
                        HitPoint = new Vector3(i * 0.5f, 1f, 0f),
                        TargetAimPoint = new Vector3(i * 0.5f, 1.2f, 0f),
                        AttackDirection = attackerOnLeft ? Vector3.right : Vector3.left,
                        IsCrit = expectCrit,
                        DamageDealt = 25f,
                        Accepted = true,
                        TargetRadius = 1.0f,
                        SortingOrder = 10,
                        ViewCamera = cam
                    };

                    Assert.IsTrue(vfx.PlayAtHit(in ctx));
                    vfx.StepVfx(0.04f);
                }

                int aliveChecked = 0;
                for (int s = 0; s < 16; s++)
                {
                    if (!vfx.TryGetActiveSlashState(s, out _, out _, out float rad, out _, out bool isCrit, out Color arcCol, out Color impCol, out _, out _, out int sortOrd))
                        continue;
                    aliveChecked++;
                    Assert.AreEqual(12, sortOrd);
                    Assert.AreEqual(1.1f, rad, 0.05f);
                    Assert.AreEqual(Color.white, impCol);
                    if (isCrit) Assert.Less(arcCol.b, 0.35f);
                    else Assert.AreEqual(Color.white, arcCol);
                }
                Assert.Greater(aliveChecked, 0);

                for (int k = 0; k < 60; k++) vfx.StepVfx(1f / 60f);
                Assert.AreEqual(0, vfx.ActiveSlashCount);
                Assert.AreEqual(0, vfx.ActiveImpactCount);
                Assert.AreEqual(0, vfx.ActiveSparkCount);
                Assert.AreEqual(20, vfx.TotalHitSlashesPlayed);
            }
            finally
            {
                Object.DestroyImmediate(host);
                Object.DestroyImmediate(camGo);
            }
        }

        private static GameObject CreateTargetGo(
            string name,
            CombatFaction faction,
            float hp,
            bool invuln = false,
            bool dodging = false,
            bool dead = false,
            bool blocking = false,
            bool disableOnDeath = false)
        {
            GameObject go = new(name);
            go.AddComponent<BoxCollider>();
            CombatTargetEntity e = go.AddComponent<CombatTargetEntity>();
            e.Configure(faction, hp, 0f, invuln, dead, blocking, dodging, disableOnDeath, new Vector3(0f, 1.10f, 0f), 0.55f);
            return go;
        }

        private static bool ResolveAndPresentHitSlash(
            HitConfirmedSlashVfx vfx,
            Transform attacker,
            Collider targetCol,
            int swingId,
            bool isCrit,
            float damage = 25f,
            Vector3? hitPointOverride = null,
            Camera viewCam = null,
            HashSet<int> sharedSwingSet = null)
        {
            Vector3 hitPt = hitPointOverride ?? (targetCol != null ? targetCol.bounds.center : Vector3.zero);
            bool accepted = CombatHitResolver.TryResolveColliderHit(
                targetCol, attacker, CombatFaction.Player, swingId,
                hitPt, Vector3.left, Vector3.right,
                damage, 1.0f, 0.04f, isCrit, false, false,
                sharedSwingSet ?? new HashSet<int>(),
                out CombatHitResult res);
            if (!accepted) return false;

            var ctx = new SwordSlashHitContext
            {
                SwingId = res.SwingId,
                AttackerId = res.AttackerId,
                TargetId = res.TargetId,
                HitPoint = res.HitPoint,
                TargetAimPoint = res.TargetAimPoint,
                HitNormal = res.HitNormal,
                AttackDirection = res.AttackDirection,
                IsCrit = res.IsCrit,
                DamageDealt = res.DamageDealt,
                ShieldDamageDealt = res.ShieldDamageDealt,
                Accepted = res.Accepted,
                WasBlocked = res.WasBlocked,
                TargetRadius = res.TargetRadius,
                SortingLayerId = res.SortingLayerId,
                SortingOrder = res.SortingOrder,
                ViewCamera = viewCam
            };
            return vfx.PlayAtHit(in ctx);
        }
    }
}
