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
        private static T LoadVfx<T>(string name) where T : Object
        {
            T asset = UnityEditor.AssetDatabase.LoadAssetAtPath<T>($"Assets/Settings/VFX/{name}.asset");
            Assert.IsNotNull(asset, name);
            return asset;
        }

        [Test]
        public void SwingVariants_PresetsKeepStrokeAcrossCopies_ContactsStaySeparate()
        {
            var brush = LoadVfx<SwordSlashVariant>("SlashVariant_GildedBrush");
            var classic = LoadVfx<SwordSlashVariant>("SlashVariant_Classic");
            Assert.IsNull(classic.strokeMaterial);
            Assert.IsNull(classic.fleckMaterial);
            Assert.IsNotNull(brush.fleckMaterial);
            Assert.AreEqual("Stylized/Slash Flecks", brush.fleckMaterial.shader.name);
            Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(brush.fleckMaterial.shader));
            Assert.IsNotNull(brush.strokeMaterial);
            Assert.AreEqual("Stylized/Slash Gilded Brush", brush.strokeMaterial.shader.name);
            Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(brush.strokeMaterial.shader));
            Assert.IsNotNull(brush.strokeMaterial.GetTexture("_NoiseTex"));
            foreach (string prop in new[] { "_Age", "_Sweep", "_Phase", "_Seed", "_Color", "_HDRIntensity" })
                Assert.IsTrue(brush.strokeMaterial.HasProperty(prop), prop);
            Assert.IsNotNull(brush.strokeMaterial.GetTexture("_BrushMap"));

            foreach (SwordSlashStyleKind style in System.Enum.GetValues(typeof(SwordSlashStyleKind)))
            {
                var preset = LoadVfx<SwordSlashVfxPreset>("SwordSlash_" + style);
                var settings = preset.ToSettings().WithArcColor(Color.red).WithImpactEnabled(false);
                Assert.AreSame(brush, settings.Variant);
                Assert.IsFalse(preset.impactEnabled);
            }
            Assert.IsNull(LoadVfx<SwordSlashVfxPreset>("HitSlash_Default").variant);
            Assert.IsNull(LoadVfx<SwordSlashVfxPreset>("HitSlash_CritGold").variant);
            Assert.IsNull(SwordSlashSettings.Default.Variant);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SwingVariants_CurvedStrokeKeepsAngularPathAndAllowsWideTail(bool clockwise)
        {
            Mesh stroke = SwordSlashMeshKit.GetOrCreateStrokeArcMesh(clockwise);
            Mesh classic = SwordSlashMeshKit.GetOrCreateMainArcMesh(clockwise);
            Assert.AreSame(stroke, SwordSlashMeshKit.GetOrCreateStrokeArcMesh(clockwise));
            Assert.AreEqual(0f, classic.bounds.size.y, 0.0001f);
            Assert.Greater(stroke.bounds.size.y, 0.1f);
            var flat = classic.vertices;
            var curved = stroke.vertices;
            int rows = stroke.vertexCount / (SwordSlashMeshKit.ArcSegments + 1);
            for (int i = 0; i <= SwordSlashMeshKit.ArcSegments; i++)
            {
                int first = i * (SwordSlashMeshKit.RadialSegments + 1);
                Assert.Greater(Vector3.Dot(flat[first].normalized, curved[i * rows].normalized), 0.99999f);
                Assert.AreEqual(0.40f, curved[i * rows].magnitude, 1e-5f);
                Assert.AreEqual(1.10f, curved[(i + 1) * rows - 1].magnitude, 1e-5f);
            }
        }

        [Test]
        public void GildedBrush_TravelAndFlecksUseTheSameClock()
        {
            var brush = LoadVfx<SwordSlashVariant>("SlashVariant_GildedBrush");
            float cut = brush.lifetimeOverrideSec * brush.sweepFraction;
            Assert.AreEqual(0.12f, cut, 0.001f);
            Assert.AreEqual(0.52f, SwordSlashVariant.TipPosition(0.05f / cut), 0.02f);
            Assert.AreEqual(0.78f, SwordSlashVariant.TipPosition(0.083f / cut), 0.02f);
            for (int i = 0; i <= 100; i++)
            {
                float u = i / 100f;
                Assert.AreEqual(u, SwordSlashVariant.TipPosition(SwordSlashVariant.TipArrival(u)), 1e-5f);
            }
        }

        [Test]
        public void SwingVariants_OverlappingClassicAndBrush_UseIndependentSparkTimingAndRetire()
        {
            var host = new GameObject("VariantTest");
            var vfx = host.AddComponent<SwordSlashVfx>();
            var preset = LoadVfx<SwordSlashVfxPreset>("SwordSlash_PlayerAzure");
            var classic = LoadVfx<SwordSlashVariant>("SlashVariant_Classic");
            try
            {
                var req = new SwordSlashRequest
                {
                    AnchorTransform = host.transform, DurationSec = 0.22f,
                    Settings = preset.ToSettings(), DirectionProfile = SwordSlashDirectionProfile.Horizontal
                };
                vfx.VariantOverride = classic;
                Assert.IsTrue(vfx.PlaySlash(in req));
                vfx.VariantOverride = null;
                req.MirrorDirection = true;
                Assert.IsTrue(vfx.PlaySlash(in req));
                Assert.AreEqual(2, vfx.ActiveSlashCount);
                Assert.IsTrue(vfx.TryGetActiveMainSlashPose(0, out _, out _, out float r0, out _, out float life0));
                Assert.IsTrue(vfx.TryGetActiveMainSlashPose(1, out _, out _, out float r1, out _, out float life1));
                Assert.AreEqual(0.22f, life0, 0.001f);
                Assert.AreEqual(0.32f, life1, 0.001f);
                Assert.AreEqual(r0 * preset.variant.radiusScale, r1, 1e-4f);
                vfx.StepVfx(0.085f);
                Assert.Greater(vfx.ActiveFleckCount, 0);
                Assert.Less(vfx.ActiveFleckCount, preset.variant.tipFlecks);
                vfx.StepVfx(0.034f);
                Assert.AreEqual(preset.variant.tipFlecks, vfx.ActiveFleckCount);
                Assert.AreEqual(preset.sparkCount, vfx.TotalSparksSpawned);
                vfx.StepVfx(0.051f);
                Assert.GreaterOrEqual(vfx.ActiveFleckCount, preset.variant.breakFlecks);
                Assert.AreEqual(preset.sparkCount, vfx.TotalSparksSpawned);
                var position = host.transform.position;
                host.transform.position += Vector3.right;
                vfx.StepVfx(0.01f);
                Assert.IsTrue(vfx.TryGetActiveMainSlashPose(1, out Vector3 detached, out _, out _, out _, out _));
                Assert.AreEqual(position, detached);
                Assert.AreEqual(0, vfx.TotalImpactsPopped);
                vfx.StepVfx(0.25f);
                Assert.AreEqual(0, vfx.ActiveSlashCount);
                Assert.AreEqual(0, vfx.ActiveSparkCount);
                Assert.Greater(vfx.ActiveFleckCount, 0);
                vfx.StepVfx(0.07f);
                Assert.AreEqual(0, vfx.ActiveFleckCount);
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void GildedBrush_DetachedFlecksSurviveSlotReuseAndClear(int fps)
        {
            var host = new GameObject("FleckTest");
            var vfx = host.AddComponent<SwordSlashVfx>();
            var preset = LoadVfx<SwordSlashVfxPreset>("SwordSlash_PlayerAzure");
            try
            {
                var req = new SwordSlashRequest
                {
                    AnchorTransform = host.transform, Settings = preset.ToSettings(),
                    DirectionProfile = SwordSlashDirectionProfile.Horizontal
                };
                Assert.IsTrue(vfx.PlaySlash(in req));
                for (int i = 0; i < fps / 3; i++) vfx.StepVfx(1f / fps);
                Assert.AreEqual(0, vfx.ActiveSlashCount);
                Assert.GreaterOrEqual(vfx.ActiveFleckCount, 32);
                Assert.AreEqual(0, vfx.TotalSparksSpawned);
                host.transform.position += Vector3.right * 10f;
                req.MirrorDirection = true;
                Assert.IsTrue(vfx.PlaySlash(in req));
                vfx.StepVfx(1f / fps);
                Assert.Greater(vfx.ActiveFleckCount, preset.variant.tipFlecks);
                vfx.StepVfx(0.17f);
                Assert.GreaterOrEqual(vfx.ActiveFleckCount, preset.variant.breakFlecks);
                Assert.AreEqual(0, vfx.TotalSparksSpawned);
                vfx.ClearAll();
                vfx.StepVfx(0.2f);
                Assert.AreEqual(0, vfx.ActiveFleckCount);
                Assert.AreEqual(0, vfx.ActiveSlashCount);
                Assert.IsTrue(vfx.PlaySlash(in req));
                vfx.StepVfx(0.5f);
                Assert.AreEqual(0, vfx.ActiveFleckCount, "Skipped frames must not release stale flecks.");
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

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

            // Equip a real forward-pointing mock sword on RightHand so NPC blade-segment collision is real (no fallback ray!)
            GameObject hand = new("RightHand");
            hand.transform.SetParent(npcGo.transform, false);
            hand.transform.localPosition = new Vector3(0.18f, 1.08f, 0.35f);
            hand.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
            GameObject idx = new("RightHandIndex1"); idx.transform.SetParent(hand.transform, false); idx.transform.localPosition = new Vector3(0.03f, 0.08f, 0.01f);
            GameObject mid = new("RightHandMiddle1"); mid.transform.SetParent(hand.transform, false); mid.transform.localPosition = new Vector3(0.0f, 0.09f, 0.0f);
            GameObject pnk = new("RightHandPinky1"); pnk.transform.SetParent(hand.transform, false); pnk.transform.localPosition = new Vector3(-0.03f, 0.075f, 0.01f);
            GameObject thm = new("RightHandThumb1"); thm.transform.SetParent(hand.transform, false); thm.transform.localPosition = new Vector3(0.04f, 0.04f, 0.03f);
            GameObject mockSword = new("RegressionMockSword");
            GameObject bBase = new("BladeBase"); bBase.transform.SetParent(mockSword.transform, false); bBase.transform.localPosition = new Vector3(0f, 0.16f, 0f);
            GameObject bTip = new("BladeTip"); bTip.transform.SetParent(mockSword.transform, false); bTip.transform.localPosition = new Vector3(0f, 1.05f, 0f);
            HumanoidWeaponMount mount = npcGo.AddComponent<HumanoidWeaponMount>();
            mount.ResolveBonesAndSockets(forceRefresh: true);
            mount.Equip(WeaponHandSlot.RightHand, mockSword);

            // Prove zero coupling: mutate HitConfirmedSlashVfx settings aggressively; Main Swing Slash must stay untouched!
            hitSlashVfx.FixedWorldWidth = 3.80f;
            hitSlashVfx.VerticalOffset = 1.50f;
            hitSlashVfx.RollOffsetDegrees = 35f;

            GameObject farWhiffTarget = new("FarWhiffTarget");
            farWhiffTarget.transform.position = new Vector3(0f, 0f, 12.0f);

            GameObject validTarget = CreateTargetGo("ValidPlayerTarget", CombatFaction.Player, hp: 100f);
            validTarget.transform.position = new Vector3(0f, 1.0f, 1.85f);

            GameObject invalidTarget = CreateTargetGo("InvulnPlayerTarget", CombatFaction.Player, hp: 100f, invuln: true);
            invalidTarget.transform.position = new Vector3(0f, 1.0f, 1.85f);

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
                Assert.AreEqual(0, mainSwingVfx.TotalImpactsPopped, "Case 1 (No Target): Main Swing Slash MUST NOT draw the Step 7 impact line on swings/whiffs.");
                Assert.AreEqual(1.65f, case1MainRadius, 1e-3f, "Main Swing Slash radius must match locked 1.65 baseline.");
                Assert.AreEqual(0.22f, case1MainLife, 1e-3f, "Main Swing Slash lifetime must match snappy 0.22s appear/disappear baseline.");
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
                Assert.AreEqual(0, mainSwingVfx.TotalImpactsPopped, "Main Swing Slash must NEVER draw the Step 7 impact line across whiff, hit, or invalid target cases.");
                Assert.AreEqual(case1MainRadius, case3MainRadius, 1e-4f);
                Assert.AreEqual(case1MainLife, case3MainLife, 1e-4f);
                Assert.AreEqual(case1MainCw, case3MainCw);
                Assert.Less(Vector3.Distance(case1MainPos, case3MainPos), 0.05f);
                Assert.AreEqual(1, hitSlashVfx.TotalHitSlashesPlayed, "Case 3 (Invalid Target): Hit Slash MUST NOT increment on invalid target.");
            }
            finally
            {
                Object.DestroyImmediate(mockSword);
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
            vfx.AllowImpactLineOnSwing = true;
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
            vfx.AllowImpactLineOnSwing = true;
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
            vfx.AllowImpactLineOnSwing = true;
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
                vfx.AllowImpactLineOnSwing = true;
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
                vfx.AllowImpactLineOnSwing = true;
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
                Assert.IsFalse(vfx.AllowImpactLineOnSwing, "Main Swing Slash must disable the Step 7 impact line by default.");
                // Even if caller passes CreateForStyle (which defaults ImpactEnabled=true), AllowImpactLineOnSwing=false suppresses it!
                var req = new SwordSlashRequest
                {
                    AnchorTransform = go.transform,
                    Radius = 1.0f,
                    DurationSec = 0.40f,
                    Clockwise = true,
                    Settings = SwordSlashSettings.CreateForStyle(SwordSlashStyleKind.EnemySteel)
                };

                Assert.IsTrue(vfx.PlaySlash(in req));
                const float dt = 1f / 120f;
                for (int i = 0; i < 48; i++)
                {
                    vfx.StepVfx(dt);
                    Assert.AreEqual(0, vfx.ActiveImpactCount, "No Step 7 impact line may appear on Main Swing Slash by default.");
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
            vfx.AllowImpactLineOnSwing = true;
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
        public void HitConfirmed_ValidHitAndCritHit_SpawnAtAuthoritativeHitPoint_CritKeepsPaleImpact()
        {
            GameObject attacker = new("TestAttacker");
            HitConfirmedSlashVfx vfx = attacker.AddComponent<HitConfirmedSlashVfx>();
            GameObject enemy = CreateTargetGo("ValidEnemy", CombatFaction.Enemy, hp: 200f);
            enemy.transform.position = new Vector3(4f, 0f, 0f);

            try
            {
                Vector3 hitPt = new(3.5f, 0.9f, 0f);
                // Authoritative spawn at HitPoint + SurfaceNormalOffset along HitNormal (Vector3.left in helper)
                Vector3 expectedPos = hitPt + Vector3.left * vfx.SurfaceNormalOffset;

                Assert.IsTrue(ResolveAndPresentHitSlash(vfx, attacker.transform, enemy.GetComponent<Collider>(), swingId: 10, isCrit: false, hitPointOverride: hitPt));
                Assert.AreEqual(1, vfx.ActiveSlashCount);
                Assert.IsTrue(vfx.TryGetActiveSlashState(0, out Vector3 wPos, out _, out float rad, out bool cw, out bool isCrit, out Color arcCol, out Color impCol, out int sId, out int tId, out _));
                Assert.Less(Vector3.Distance(wPos, expectedPos), 0.01f);
                Assert.AreEqual(vfx.FixedWorldWidth * 0.5f, rad, 1e-3f);
                Assert.IsTrue(cw);
                Assert.IsFalse(isCrit);
                Assert.AreEqual(Color.white, arcCol, "Normal Hit Slash restores clean Candletales painterly white look.");
                Assert.AreEqual(Color.white, impCol);
                Assert.AreEqual(10, sId);
                Assert.AreEqual(enemy.GetInstanceID(), tId);

                vfx.ClearAll();

                Assert.IsTrue(ResolveAndPresentHitSlash(vfx, attacker.transform, enemy.GetComponent<Collider>(), swingId: 11, isCrit: true, hitPointOverride: hitPt));
                Assert.IsTrue(vfx.TryGetActiveSlashState(0, out _, out _, out _, out _, out isCrit, out arcCol, out impCol, out _, out _, out _));
                Assert.IsTrue(isCrit);
                Assert.Greater(arcCol.r, 0.95f);
                Assert.Greater(arcCol.g, 0.65f);
                Assert.Less(arcCol.b, 0.30f);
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
                Assert.Less(Vector3.Distance(wPos, preDeathAim + Vector3.left * vfx.SurfaceNormalOffset), 0.01f);

                Object.DestroyImmediate(fragile);
                fragile = null;
                vfx.StepVfx(0.16f); // peak region in 0.58s crit lifetime
                Assert.AreEqual(1, vfx.ActiveSlashCount);
                Assert.AreEqual(1, vfx.ActiveImpactCount);
                vfx.StepVfx(0.20f); // still visibly lingering at 0.36s for clear readability
                Assert.AreEqual(1, vfx.ActiveSlashCount);
                vfx.StepVfx(0.30f); // retired cleanly past 0.58s
                Assert.AreEqual(0, vfx.ActiveSlashCount);
            }
            finally
            {
                Object.DestroyImmediate(attacker);
                if (fragile != null) Object.DestroyImmediate(fragile);
            }
        }

        [Test]
        public void HitConfirmed_TargetObjectSpaceAnchoring_TracksTargetNotAttackerOrCamera()
        {
            GameObject attacker = new("TestAttacker");
            HitConfirmedSlashVfx vfx = attacker.AddComponent<HitConfirmedSlashVfx>();
            GameObject target = CreateTargetGo("MovingTarget", CombatFaction.Enemy, hp: 200f);
            target.transform.SetPositionAndRotation(new Vector3(3f, 0f, 2f), Quaternion.identity);

            GameObject camGo = new("TestCamera");
            Camera cam = camGo.AddComponent<Camera>();
            camGo.transform.SetPositionAndRotation(new Vector3(0f, 5f, -6f), Quaternion.LookRotation(new Vector3(0f, -0.5f, 1f), Vector3.up));

            try
            {
                Assert.IsTrue(vfx.OverlayOnTopOfCharacter, "Hit-Confirmed Slash must layer on top of the struck character by default.");
                Assert.IsTrue(vfx.AnchorToTargetObjectSpace);
                Assert.IsTrue(ResolveAndPresentHitSlash(vfx, attacker.transform, target.GetComponent<Collider>(), swingId: 40, isCrit: false, viewCam: cam));
                Assert.IsTrue(vfx.TryGetActiveSlashState(0, out Vector3 spawnPos, out Quaternion spawnRot, out float spawnRad, out _, out _, out _, out _, out _, out _, out _));
                Assert.IsTrue(vfx.TryGetActiveHitTargetSpaceState(0, out bool inTargetOS, out Transform targetAnchor, out Vector3 localPosOS, out _, out _, out _));
                Assert.IsTrue(inTargetOS);
                Assert.AreSame(target.transform, targetAnchor);

                // 1. Moving/rotating attacker and camera while target stays still MUST NOT drag or re-orient the Hit Slash
                attacker.transform.SetPositionAndRotation(new Vector3(-25f, 10f, -15f), Quaternion.Euler(0f, 145f, 0f));
                camGo.transform.SetPositionAndRotation(new Vector3(18f, 12f, 22f), Quaternion.Euler(35f, 210f, 0f));
                vfx.StepVfx(0.04f);
                Assert.IsTrue(vfx.TryGetActiveSlashState(0, out Vector3 afterAttackerMovePos, out Quaternion afterAttackerMoveRot, out float afterRad, out _, out _, out _, out _, out _, out _, out _));
                Assert.Less(Vector3.Distance(spawnPos, afterAttackerMovePos), 1e-4f, "Attacker/camera motion must NOT drag target-local Hit Slash.");
                Assert.Less(Quaternion.Angle(spawnRot, afterAttackerMoveRot), 1e-4f);
                Assert.AreEqual(spawnRad, afterRad, 1e-4f);

                // 2. Moving/rotating the struck target carries position in target object space while CameraOverlayDirectional stays readable (never spins edge-on)!
                target.transform.SetPositionAndRotation(new Vector3(8.5f, 1.2f, -4.0f), Quaternion.Euler(0f, 72f, 0f));
                vfx.StepVfx(0.04f);
                Assert.IsTrue(vfx.TryGetActiveSlashState(0, out Vector3 trackedPos, out Quaternion trackedRot, out _, out _, out _, out _, out _, out _, out _, out _));
                Vector3 expectedPos = target.transform.TransformPoint(localPosOS);
                Assert.Less(Vector3.Distance(trackedPos, expectedPos), 1e-4f, "Hit Slash position must stay anchored at its exact object-space point on the target.");
                Assert.Less(Quaternion.Angle(trackedRot, spawnRot), 1e-3f, "CameraOverlayDirectional visualizer plane must not spin edge-on when the target rotates.");
            }
            finally
            {
                Object.DestroyImmediate(attacker);
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(camGo);
            }
        }

        [Test]
        public void HitConfirmed_CameraOverlayDirectional_MatchesAll8AttackDirectionsWithoutFlipOrSkew()
        {
            GameObject camGo = new("TestIsoCam");
            Camera cam = camGo.AddComponent<Camera>();
            camGo.transform.SetPositionAndRotation(new Vector3(12.9f, 11.45f, 7.9f), Quaternion.Euler(45.7f, 225f, 0f));

            GameObject host = new("TestDirHost");
            HitConfirmedSlashVfx vfx = host.AddComponent<HitConfirmedSlashVfx>();
            vfx.OrientationMode = SwordSlashOrientationMode.CameraOverlayDirectional;
            vfx.RandomAngleJitterDegrees = 0f;

            try
            {
                Vector2[] screenDirs =
                {
                    new(1f, 0f), new(0.7071f, 0.7071f), new(0.7071f, -0.7071f),
                    new(-1f, 0f), new(-0.7071f, 0.7071f), new(-0.7071f, -0.7071f),
                    new(0f, -1f), new(0f, 1f)
                };

                for (int i = 0; i < screenDirs.Length; i++)
                {
                    vfx.ClearAll();
                    Vector3 worldDir = (cam.transform.right * screenDirs[i].x + cam.transform.up * screenDirs[i].y).normalized;
                    var ctx = new SwordSlashHitContext
                    {
                        SwingId = 400 + i,
                        AttackerId = 1,
                        TargetId = 2,
                        HitPoint = new Vector3(5f, 1.5f, 0f),
                        HitNormal = Vector3.back,
                        AttackDirection = worldDir,
                        DamageDealt = 25f,
                        Accepted = true,
                        ViewCamera = cam
                    };

                    Assert.IsTrue(vfx.PlayAtHit(in ctx));
                    Assert.IsTrue(vfx.TryGetActiveSlashState(0, out _, out Quaternion wRot, out _, out bool cw, out _, out _, out _, out _, out _, out _));

                    // Plane normal (+Y) must face directly toward camera (-camForward) with zero edge-on skew
                    Assert.Greater(Vector3.Dot(wRot * Vector3.up, -cam.transform.forward), 0.999f, $"Dir {i}: plane normal must face camera.");

                    // Effective slash sweep direction (CW -> local +X, CCW -> local -X) must match AttackDirection cleanly!
                    Vector3 effectiveTravelDir = cw ? (wRot * Vector3.right) : (wRot * Vector3.left);
                    Assert.Less(Vector3.Angle(effectiveTravelDir, worldDir), 0.5f, $"Dir {i}: travel vector must match screen AttackDirection accurately.");
                }
            }
            finally
            {
                Object.DestroyImmediate(host);
                Object.DestroyImmediate(camGo);
            }
        }

        [Test]
        public void HitConfirmed_RandomDirectionAngle_VariesWithinBoundsAroundHitSlashAngle()
        {
            GameObject camGo = new("TestCamera");
            Camera cam = camGo.AddComponent<Camera>();
            camGo.transform.SetPositionAndRotation(new Vector3(0f, 0f, -10f), Quaternion.identity);

            GameObject host = new("TestRandomAngleHost");
            HitConfirmedSlashVfx vfx = host.AddComponent<HitConfirmedSlashVfx>();
            GameObject target = CreateTargetGo("RandomAngleTarget", CombatFaction.Enemy, hp: 500f);
            target.transform.SetPositionAndRotation(new Vector3(2f, 0f, 3f), Quaternion.Euler(0f, 20f, 0f));

            try
            {
                Assert.AreEqual(0f, vfx.RandomAngleJitterDegrees, 1e-5f,
                    "Default random angle jitter must be 0 so Hit-Confirmed VFX matches Main Swing Slash deterministically.");

                // Explicitly opt in to jitter to verify bounded anti-repeat behavior if ever configured manually
                const float maxYawJitter = 16f;
                vfx.RandomAngleJitterDegrees = maxYawJitter;

                Vector3 hitNormal = new(0f, 0f, -1f);
                Vector3 hitSlashDir = new Vector3(1f, 0.25f, 0f).normalized;

                float minRolled = float.MaxValue;
                float maxRolled = float.MinValue;
                float prevRolled = float.NaN;
                int distinctConsecutive = 0;

                for (int i = 0; i < 12; i++)
                {
                    vfx.ClearAll();
                    var ctx = new SwordSlashHitContext
                    {
                        SwingId = 300 + i,
                        AttackerId = 1,
                        TargetId = target.GetInstanceID(),
                        TargetTransform = target.transform,
                        HitPoint = new Vector3(2f, 1.15f, 2.65f),
                        TargetAimPoint = new Vector3(2f, 1.15f, 3.0f),
                        HitNormal = hitNormal,
                        AttackDirection = hitSlashDir,
                        DamageDealt = 25f,
                        Accepted = true,
                        ViewCamera = cam
                    };
                    Assert.IsTrue(vfx.PlayAtHit(in ctx));
                    Assert.IsTrue(vfx.TryGetActiveSlashState(0, out _, out Quaternion wRot, out _, out bool cw, out _, out _, out _, out _, out _, out _));
                    Assert.IsTrue(vfx.TryGetActiveHitTargetSpaceState(0, out bool inTargetOS, out Transform anchor, out _, out _, out _, out float randYaw));

                    Assert.IsTrue(inTargetOS);
                    Assert.AreSame(target.transform, anchor);
                    Assert.LessOrEqual(Mathf.Abs(randYaw), maxYawJitter + 0.01f, "Random direction angle must stay within configured jitter around hit slash angle.");

                    Vector3 travelAxis = cw ? (wRot * Vector3.right) : (wRot * Vector3.left);
                    float angleFromSlash = Vector3.Angle(travelAxis, hitSlashDir);
                    Assert.LessOrEqual(angleFromSlash, maxYawJitter + 0.5f, "Hit slash travel axis must stay guided by the incoming hit slash angle.");

                    if (randYaw < minRolled) minRolled = randYaw;
                    if (randYaw > maxRolled) maxRolled = randYaw;
                    if (!float.IsNaN(prevRolled) && Mathf.Abs(randYaw - prevRolled) > 3f) distinctConsecutive++;
                    prevRolled = randYaw;
                }

                Assert.Greater(maxRolled - minRolled, 10f, "Repeated hits must visibly vary their randomized direction angle.");
                Assert.GreaterOrEqual(distinctConsecutive, 8, "Anti-repeat jitter should produce fresh angles across consecutive hits.");
            }
            finally
            {
                Object.DestroyImmediate(host);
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
            vfx.OrientationMode = SwordSlashOrientationMode.CameraOverlayDirectional;
            vfx.RandomAngleJitterDegrees = 0f;
            vfx.FixedWorldWidth = 2.0f;

            try
            {
                var leftCtx = new SwordSlashHitContext
                {
                    SwingId = 50, TargetId = 1, HitPoint = Vector3.zero, TargetAimPoint = Vector3.zero,
                    AttackDirection = Vector3.right, DamageDealt = 25f, Accepted = true, ViewCamera = cam
                };
                Assert.IsTrue(vfx.PlayAtHit(in leftCtx));
                vfx.StepVfx(0.070f);
                Assert.IsTrue(vfx.TryGetActiveSlashState(0, out _, out _, out _, out bool cwLeft, out _, out _, out _, out _, out _, out _));
                Assert.IsTrue(vfx.TryGetActiveImpactState(0, out _, out _, out _, out _, out Vector3 tipRight, out _, out _));
                Assert.IsTrue(cwLeft);
                Assert.Greater(tipRight.x, 0.8f);
                Assert.AreEqual(0, vfx.ActiveSparkCount, "Straight-line Hit-Confirmed VFX must not spawn circular ring sparks.");
                vfx.ClearAll();

                var rightCtx = new SwordSlashHitContext
                {
                    SwingId = 51, TargetId = 1, HitPoint = Vector3.zero, TargetAimPoint = Vector3.zero,
                    AttackDirection = Vector3.left, DamageDealt = 25f, Accepted = true, ViewCamera = cam
                };
                Assert.IsTrue(vfx.PlayAtHit(in rightCtx));
                vfx.StepVfx(0.070f);
                Assert.IsTrue(vfx.TryGetActiveSlashState(0, out _, out _, out _, out bool cwRight, out _, out _, out _, out _, out _, out _));
                Assert.IsTrue(vfx.TryGetActiveImpactState(0, out _, out _, out Vector3 scaleRight, out _, out Vector3 tipLeft, out _, out _));
                Assert.IsFalse(cwRight);
                Assert.Less(tipLeft.x, -0.8f);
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
            vfx.MaxWidth = 2.20f;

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
                    Assert.AreEqual(10 + vfx.SortingOrderOffset, sortOrd);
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
                TargetTransform = res.TargetRoot,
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

        // =========================================================================
        // TRUE WORLD-SPACE 3D HIT-CONFIRMED SLASH & DEDUP LIFECYCLE TESTS
        // =========================================================================

        [Test]
        public void WorldSpaceHitSlash_SpawnsAtExactHitPointWithSmallNormalOffset_NotPulledToAimPoint()
        {
            GameObject host = new("TestWorldHitPosHost");
            HitConfirmedSlashVfx vfx = host.AddComponent<HitConfirmedSlashVfx>();

            try
            {
                Assert.AreEqual(0f, vfx.HitPointBlend, 1e-5f, "Default HitPointBlend must be 0 so HitPoint is authoritative.");
                Assert.AreEqual(SwordSlashOrientationMode.CameraOverlayDirectional, vfx.OrientationMode);
                Assert.IsTrue(vfx.OverlayOnTopOfCharacter);

                Vector3 hitPt = new(2.40f, 0.65f, 1.30f);
                Vector3 farAimPt = new(2.00f, 1.65f, 0.90f);
                Vector3 hitNormal = new Vector3(0f, 0f, -1f);

                var ctx = new SwordSlashHitContext
                {
                    SwingId = 201,
                    AttackerId = 10,
                    TargetId = 20,
                    HitPoint = hitPt,
                    TargetAimPoint = farAimPt,
                    HitNormal = hitNormal,
                    AttackDirection = Vector3.right,
                    DamageDealt = 25f,
                    Accepted = true
                };

                Assert.IsTrue(vfx.PlayAtHit(in ctx));
                Assert.IsTrue(vfx.TryGetActiveSlashState(0, out Vector3 spawnPos, out _, out _, out _, out _, out _, out _, out _, out _, out _));

                Vector3 expected = hitPt + hitNormal * vfx.SurfaceNormalOffset;
                Assert.Less(Vector3.Distance(spawnPos, expected), 1e-4f, "Hit Slash must spawn directly at HitPoint + normal offset.");
                Assert.Greater(Vector3.Distance(spawnPos, farAimPt), 0.90f, "Hit Slash must NOT be pulled away from HitPoint toward TargetAimPoint.");
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void WorldSpaceHitSlash_OrientationFollowsHitNormalAndAttackDirection_WithDegenerateVectorSafety()
        {
            GameObject host = new("TestWorldHitOrientHost");
            HitConfirmedSlashVfx vfx = host.AddComponent<HitConfirmedSlashVfx>();

            try
            {
                // Explicitly test ImpactPlaneWorldSpace mode collision plane basis (HitNormal + projected AttackDirection)
                vfx.OrientationMode = SwordSlashOrientationMode.ImpactPlaneWorldSpace;
                // An open scene's camera can otherwise tilt this deliberately unadjusted basis.
                vfx.MaxEdgeOnReadabilityTiltDeg = 0f;
                vfx.RandomAngleJitterDegrees = 0f;
                vfx.ImpactAngleOffsetDegrees = 0f;
                vfx.ImpactCrossPitchDegrees = 0f;

                // 1. Horizontal slash across front-facing surface (N = -Z, D = +X)
                var ctx1 = new SwordSlashHitContext
                {
                    SwingId = 210, AttackerId = 1, TargetId = 10,
                    HitPoint = new Vector3(1f, 1f, 1f),
                    HitNormal = new Vector3(0f, 0f, -1f),
                    AttackDirection = new Vector3(1f, 0f, 0f),
                    DamageDealt = 25f, Accepted = true
                };
                Assert.IsTrue(vfx.PlayAtHit(in ctx1));
                Assert.IsTrue(vfx.TryGetActiveSlashState(0, out _, out Quaternion rot1, out _, out _, out _, out _, out _, out _, out _, out _));
                Assert.Greater(Vector3.Dot(rot1 * Vector3.up, ctx1.HitNormal.normalized), 0.999f, "Slash plane normal (+Y) must align with HitNormal.");
                Assert.Greater(Vector3.Dot(rot1 * Vector3.right, ctx1.AttackDirection.normalized), 0.999f, "Slash sweep axis (+X) must align with projected AttackDirection.");

                vfx.ClearAll();

                // 2. Oblique 3D surface normal & angled diagonal attack direction
                Vector3 n2 = new Vector3(0.6f, 0.8f, 0f).normalized;
                Vector3 d2 = new Vector3(0.2f, -0.5f, 0.85f).normalized;
                Vector3 expectedTangent2 = Vector3.ProjectOnPlane(d2, n2).normalized;
                var ctx2 = new SwordSlashHitContext
                {
                    SwingId = 211, AttackerId = 1, TargetId = 10,
                    HitPoint = new Vector3(-2f, 1.4f, 3f),
                    HitNormal = n2,
                    AttackDirection = d2,
                    DamageDealt = 25f, Accepted = true
                };
                Assert.IsTrue(vfx.PlayAtHit(in ctx2));
                Assert.IsTrue(vfx.TryGetActiveSlashState(0, out _, out Quaternion rot2, out _, out _, out _, out _, out _, out _, out _, out _));
                Assert.Greater(Vector3.Dot(rot2 * Vector3.up, n2), 0.999f, "Oblique plane normal must match HitNormal.");
                Assert.Greater(Vector3.Dot(rot2 * Vector3.right, expectedTangent2), 0.999f, "Oblique sweep axis must match AttackDirection projected onto impact plane.");

                vfx.ClearAll();

                // 3. Configurable cross-cut rotational offset separates Hit Slash orientation from raw AttackDirection
                vfx.ImpactAngleOffsetDegrees = 26f;
                vfx.ImpactCrossPitchDegrees = 0f;
                Assert.IsTrue(vfx.PlayAtHit(in ctx1));
                Assert.IsTrue(vfx.TryGetActiveSlashState(0, out _, out Quaternion rotOffset, out _, out _, out _, out _, out _, out _, out _, out _));
                Assert.Greater(Vector3.Dot(rotOffset * Vector3.up, ctx1.HitNormal.normalized), 0.999f, "Yaw roll around HitNormal must preserve impact plane normal.");
                Assert.AreEqual(26f, Vector3.Angle(rotOffset * Vector3.right, ctx1.AttackDirection.normalized), 0.25f, "Configurable cross-cut angle offset must rotate Hit Slash away from Main Swing direction.");

                vfx.ClearAll();

                // 4. Degenerate parallel thrust (AttackDirection == -HitNormal): must produce finite orthonormal quaternion without NaN or flip!
                vfx.ImpactAngleOffsetDegrees = 0f;
                vfx.ImpactCrossPitchDegrees = 0f;
                var ctx3 = new SwordSlashHitContext
                {
                    SwingId = 212, AttackerId = 1, TargetId = 10,
                    HitPoint = Vector3.up,
                    HitNormal = Vector3.up,
                    AttackDirection = Vector3.down,
                    DamageDealt = 25f, Accepted = true
                };
                Assert.IsTrue(vfx.PlayAtHit(in ctx3));
                Assert.IsTrue(vfx.TryGetActiveSlashState(0, out _, out Quaternion rot3, out _, out _, out _, out _, out _, out _, out _, out _));
                Assert.IsFalse(float.IsNaN(rot3.x) || float.IsNaN(rot3.y) || float.IsNaN(rot3.z) || float.IsNaN(rot3.w));
                Assert.Greater(Vector3.Dot(rot3 * Vector3.up, Vector3.up), 0.999f, "Degenerate parallel vectors must safely preserve HitNormal.");
                Assert.AreEqual(0f, Vector3.Dot(rot3 * Vector3.right, rot3 * Vector3.up), 1e-4f, "Basis must stay orthonormal.");
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void WorldSpaceHitSlash_CameraAngleAndMotion_DoNotOverrideOrDragWorldSpace3DOrientation()
        {
            GameObject host = new("TestCameraIndependenceHost");
            HitConfirmedSlashVfx vfx = host.AddComponent<HitConfirmedSlashVfx>();
            GameObject camA = new("CamA");
            Camera cA = camA.AddComponent<Camera>();
            camA.transform.SetPositionAndRotation(new Vector3(5f, 8f, -8f), Quaternion.LookRotation(new Vector3(-0.4f, -0.6f, 0.7f).normalized, Vector3.up));

            GameObject camB = new("CamB");
            Camera cB = camB.AddComponent<Camera>();
            camB.transform.SetPositionAndRotation(new Vector3(-7f, 6f, -6f), Quaternion.LookRotation(new Vector3(0.6f, -0.5f, 0.6f).normalized, Vector3.up));

            try
            {
                vfx.OrientationMode = SwordSlashOrientationMode.ImpactPlaneWorldSpace;
                vfx.RandomAngleJitterDegrees = 0f;

                // Both cameras have non-edge-on views of HitNormal = (0, 0, -1): geometry-driven world orientation MUST be identical!
                var ctxA = new SwordSlashHitContext
                {
                    SwingId = 220, AttackerId = 1, TargetId = 10,
                    HitPoint = new Vector3(1.5f, 1.2f, 2.0f),
                    HitNormal = new Vector3(0f, 0f, -1f),
                    AttackDirection = new Vector3(0.8f, 0.6f, 0f).normalized,
                    DamageDealt = 25f, Accepted = true, ViewCamera = cA
                };
                Assert.IsTrue(vfx.PlayAtHit(in ctxA));
                Assert.IsTrue(vfx.TryGetActiveSlashState(0, out Vector3 posA, out Quaternion rotA, out _, out _, out _, out _, out _, out _, out _, out _));

                var ctxB = ctxA;
                ctxB.SwingId = 221;
                ctxB.ViewCamera = cB;
                Assert.IsTrue(vfx.PlayAtHit(in ctxB));
                Assert.IsTrue(vfx.TryGetActiveSlashState(1, out Vector3 posB, out Quaternion rotB, out _, out _, out _, out _, out _, out _, out _, out _));

                Assert.Less(Vector3.Distance(posA, posB), 1e-4f);
                Assert.Less(Quaternion.Angle(rotA, rotB), 0.01f, "World-space impact orientation must derive from collision geometry, not arbitrary camera rotation.");

                // Moving/rotating camera while active MUST NOT drag or re-orient the spawned slash
                camA.transform.SetPositionAndRotation(new Vector3(-20f, 15f, 25f), Quaternion.Euler(40f, 195f, 0f));
                vfx.StepVfx(0.10f);
                Assert.IsTrue(vfx.TryGetActiveSlashState(0, out Vector3 posAfter, out Quaternion rotAfter, out _, out _, out _, out _, out _, out _, out _, out _));
                Assert.AreEqual(posA, posAfter);
                Assert.Less(Quaternion.Angle(rotA, rotAfter), 1e-4f);

                // Verify NO Canvas / RectTransform screen-space UI components exist anywhere on host
                Assert.IsNull(host.GetComponentInChildren<Canvas>());
                Assert.IsNull(host.GetComponentInChildren<RectTransform>());
            }
            finally
            {
                Object.DestroyImmediate(host);
                Object.DestroyImmediate(camA);
                Object.DestroyImmediate(camB);
            }
        }

        [Test]
        public void WorldSpaceHitSlash_ScopedDeduplication_SupportsMultipleAttackersRapidSwingsAndStaleExpiry()
        {
            GameObject host = new("TestDedupLifecycleHost");
            HitConfirmedSlashVfx vfx = host.AddComponent<HitConfirmedSlashVfx>();

            try
            {
                // Attacker 101 swing 1 hits Target 500 -> accepted; duplicate on same (101, 1, 500) -> rejected!
                var ctxA1 = new SwordSlashHitContext
                {
                    AttackerId = 101, SwingId = 1, TargetId = 500,
                    HitPoint = Vector3.up, HitNormal = Vector3.back, AttackDirection = Vector3.right,
                    DamageDealt = 25f, Accepted = true
                };
                Assert.IsTrue(vfx.PlayAtHit(in ctxA1));
                Assert.IsFalse(vfx.PlayAtHit(in ctxA1), "Duplicate (Attacker, Swing, Target) must be suppressed.");

                // Attacker 202 with same SwingId = 1 hitting same Target 500 -> NOT suppressed!
                var ctxB1 = ctxA1;
                ctxB1.AttackerId = 202;
                Assert.IsTrue(vfx.PlayAtHit(in ctxB1), "Different attacker with same SwingId must NOT be suppressed.");

                // Attacker 101 rapid next swing (SwingId = 2) hitting same Target 500 -> NOT suppressed!
                var ctxA2 = ctxA1;
                ctxA2.SwingId = 2;
                Assert.IsTrue(vfx.PlayAtHit(in ctxA2), "Rapid subsequent swing must generate its own Hit Slash.");

                // Explicit NotifySwingEnded clears swing 1 so even a reused SwingId = 1 is never indefinitely suppressed
                vfx.NotifySwingEnded(101, 1);
                Assert.IsTrue(vfx.PlayAtHit(in ctxA1), "Ended swing must not indefinitely suppress a future reused SwingId.");

                // Stale TTL expiry (> 3.0s) also expires old entries cleanly
                vfx.StepVfx(3.2f);
                Assert.IsTrue(vfx.PlayAtHit(in ctxA2), "Expired dedup record must not indefinitely suppress future hits.");

                Assert.AreEqual(5, vfx.TotalHitSlashesPlayed);
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        // =========================================================================
        // MAIN SWING SLASH VS HIT-CONFIRMED SLASH VISUAL SEPARATION TESTS
        // =========================================================================

        [Test]
        public void VisualSeparation_MainSwingDirectionalProfiles_ProduceDistinctCharacterLocalOrientationsAndMirrors()
        {
            GameObject attacker = new("TestLocalAttacker");
            attacker.transform.SetPositionAndRotation(new Vector3(2f, 0f, -1f), Quaternion.Euler(0f, 35f, 0f));
            SwordSlashVfx mainSlash = attacker.AddComponent<SwordSlashVfx>();

            try
            {
                Quaternion PlayProfile(SwordSlashDirectionProfile profile, bool mirror, out Vector3 scale, out bool cw)
                {
                    mainSlash.ClearAll();
                    var req = new SwordSlashRequest
                    {
                        AnchorTransform = attacker.transform,
                        LocalOriginOffset = new Vector3(0f, 1.15f, 0.25f),
                        DirectionProfile = profile,
                        MirrorDirection = mirror,
                        Radius = 1.60f,
                        DurationSec = 0.38f,
                        Settings = SwordSlashSettings.CreateForStyle(SwordSlashStyleKind.PlayerAzure)
                    };
                    Assert.IsTrue(mainSlash.PlaySlash(in req));
                    Assert.IsTrue(mainSlash.TryGetActiveMainSlashPose(0, out _, out Quaternion rot, out _, out cw, out _));
                    Assert.IsTrue(mainSlash.TryGetActiveMainSlashVisualState(0, out _, out _, out scale, out _, out _, out SwordSlashDirectionProfile activeProf));
                    Assert.AreEqual(profile, activeProf);
                    return rot;
                }

                Quaternion rotHorizL = PlayProfile(SwordSlashDirectionProfile.Horizontal, false, out _, out bool cwHorizL);
                Quaternion rotHorizR = PlayProfile(SwordSlashDirectionProfile.Horizontal, true, out _, out bool cwHorizR);
                Quaternion rotDiagAsc = PlayProfile(SwordSlashDirectionProfile.DiagonalAscending, false, out _, out _);
                Quaternion rotDiagDesc = PlayProfile(SwordSlashDirectionProfile.DiagonalDescending, false, out _, out _);
                Quaternion rotVertDown = PlayProfile(SwordSlashDirectionProfile.Vertical, false, out _, out bool cwVertDown);
                Quaternion rotVertUp = PlayProfile(SwordSlashDirectionProfile.Vertical, true, out _, out bool cwVertUp);
                Quaternion rotThrust = PlayProfile(SwordSlashDirectionProfile.ForwardThrust, false, out Vector3 thrustScale, out _);

                Assert.IsTrue(cwHorizL);
                Assert.IsFalse(cwHorizR, "Mirrored horizontal slash must invert sweep handedness.");
                Assert.IsTrue(cwVertDown);
                Assert.IsFalse(cwVertUp, "Mirrored vertical slash must reverse downward cleave into upward cut.");

                Assert.Greater(Quaternion.Angle(rotHorizL, rotDiagAsc), 25f, "DiagonalAscending must differ clearly from Horizontal.");
                Assert.Greater(Quaternion.Angle(rotDiagAsc, rotDiagDesc), 50f, "DiagonalAscending and DiagonalDescending must tilt oppositely.");
                Assert.Greater(Quaternion.Angle(rotHorizL, rotVertDown), 70f, "Vertical overhead cleave must rotate sharply into the vertical plane.");
                Assert.Greater(thrustScale.z / Mathf.Max(0.01f, thrustScale.x), 3.0f, "ForwardThrust must strongly elongate forward along character +Z.");
                Assert.Less(Vector3.Angle(rotThrust * Vector3.forward, attacker.transform.forward), 18f, "ForwardThrust must align with attacker facing, not camera.");
            }
            finally
            {
                Object.DestroyImmediate(attacker);
            }
        }

        [Test]
        public void VisualSeparation_AttackerTurnsAndMoves_MainSwingFollowsCharacterLocal_HitSlashStaysWorldAnchored()
        {
            GameObject attacker = new("TestMovingAttacker");
            attacker.transform.SetPositionAndRotation(new Vector3(0f, 0f, 0f), Quaternion.identity);
            SwordSlashVfx mainSlash = attacker.AddComponent<SwordSlashVfx>();
            HitConfirmedSlashVfx hitSlash = attacker.AddComponent<HitConfirmedSlashVfx>();

            try
            {
                var swingReq = new SwordSlashRequest
                {
                    AnchorTransform = attacker.transform,
                    LocalOriginOffset = new Vector3(0f, 1.15f, 0.25f),
                    DirectionProfile = SwordSlashDirectionProfile.Horizontal,
                    SwingId = 77,
                    Radius = 1.65f,
                    DurationSec = 0.40f,
                    Settings = SwordSlashSettings.CreateForStyle(SwordSlashStyleKind.EnemySteel)
                };
                Assert.IsTrue(mainSlash.PlaySlash(in swingReq));
                Assert.IsTrue(mainSlash.TryGetActiveMainSlashPose(0, out Vector3 swingStartPos, out Quaternion swingStartRot, out _, out _, out _));

                var hitCtx = new SwordSlashHitContext
                {
                    AttackerId = attacker.GetInstanceID(),
                    SwingId = 77,
                    TargetId = 999,
                    HitPoint = new Vector3(0.4f, 1.1f, 1.4f),
                    TargetAimPoint = new Vector3(0.0f, 1.2f, 1.6f),
                    HitNormal = new Vector3(0f, 0f, -1f),
                    AttackDirection = new Vector3(1f, 0f, 0f),
                    DamageDealt = 25f,
                    Accepted = true
                };
                Assert.IsTrue(hitSlash.PlayAtHit(in hitCtx));
                Assert.IsTrue(hitSlash.TryGetActiveSlashState(0, out Vector3 hitStartPos, out Quaternion hitStartRot, out _, out _, out _, out _, out _, out _, out _, out _));

                // Move & rotate attacker sharply mid-swing
                attacker.transform.SetPositionAndRotation(new Vector3(5f, 0f, -3f), Quaternion.Euler(0f, 110f, 0f));
                mainSlash.StepVfx(0.05f);
                hitSlash.StepVfx(0.05f);

                Assert.IsTrue(mainSlash.TryGetActiveMainSlashPose(0, out Vector3 swingMovedPos, out Quaternion swingMovedRot, out _, out _, out _));
                Assert.IsTrue(hitSlash.TryGetActiveSlashState(0, out Vector3 hitMovedPos, out Quaternion hitMovedRot, out _, out _, out _, out _, out _, out _, out _, out _));

                // Main Swing Slash tracks character-local transform
                Assert.Greater(Vector3.Distance(swingStartPos, swingMovedPos), 4.0f, "Character-local Main Swing Slash must move with attacker.");
                Assert.Greater(Quaternion.Angle(swingStartRot, swingMovedRot), 90f, "Character-local Main Swing Slash must turn with attacker facing.");

                // Hit-Confirmed Slash remains strictly anchored at its world-space collision point
                Assert.AreEqual(hitStartPos, hitMovedPos, "World-anchored Hit-Confirmed Slash must NOT follow attacker position.");
                Assert.Less(Quaternion.Angle(hitStartRot, hitMovedRot), 1e-4f, "World-anchored Hit-Confirmed Slash must NOT rotate with attacker.");
            }
            finally
            {
                Object.DestroyImmediate(attacker);
            }
        }

        [Test]
        public void VisualSeparation_SimultaneousHit_PreservesApprovedSlashLookAndSupportsOptionalYield()
        {
            GameObject attacker = new("TestSimultaneousHost");
            SwordSlashVfx mainSlash = attacker.AddComponent<SwordSlashVfx>();
            HitConfirmedSlashVfx hitSlash = attacker.AddComponent<HitConfirmedSlashVfx>();

            try
            {
                // Approved Candletales Main Swing Slash look must NEVER be dimmed by default
                Assert.AreEqual(1.0f, mainSlash.SwingOpacityMultiplier, 1e-4f);
                Assert.AreEqual(1.0f, mainSlash.SwingEdgeIntensityMultiplier, 1e-4f);
                Assert.IsFalse(mainSlash.YieldVisibilityOnConfirmedHit);

                // Opt in to optional hit-yield ducking to verify clean runtime separation when enabled
                mainSlash.YieldVisibilityOnConfirmedHit = true;

                var swingReq = new SwordSlashRequest
                {
                    AnchorTransform = attacker.transform,
                    LocalOriginOffset = new Vector3(0f, 1.15f, 0.25f),
                    DirectionProfile = SwordSlashDirectionProfile.Horizontal,
                    SwingId = 88,
                    Radius = 1.65f,
                    DurationSec = 0.40f,
                    Settings = SwordSlashSettings.CreateForStyle(SwordSlashStyleKind.PlayerAzure)
                };
                Assert.IsTrue(mainSlash.PlaySlash(in swingReq));
                Assert.IsTrue(mainSlash.TryGetActiveMainSlashVisualState(0, out _, out Quaternion mainRot, out Vector3 mainScale, out float mainOpacityBeforeHit, out bool yieldedBefore, out _));
                Assert.IsFalse(yieldedBefore);

                var hitCtx = new SwordSlashHitContext
                {
                    AttackerId = attacker.GetInstanceID(),
                    SwingId = 88,
                    TargetId = 777,
                    HitPoint = new Vector3(0.2f, 1.15f, 1.45f),
                    HitNormal = new Vector3(0f, 0f, -1f),
                    AttackDirection = new Vector3(1f, 0f, 0f),
                    DamageDealt = 25f,
                    Accepted = true
                };
                Assert.IsTrue(hitSlash.PlayAtHit(in hitCtx));
                mainSlash.NotifyHitConfirmedYield(88);

                // Step briefly so optional Main Swing hit-yield ducks cleanly while Hit Slash punctuates immediately
                mainSlash.StepVfx(0.05f);
                hitSlash.StepVfx(0.05f);

                Assert.IsTrue(mainSlash.TryGetActiveMainSlashVisualState(0, out _, out _, out _, out float mainOpacityAfterHit, out bool yieldedAfter, out _));
                Assert.IsTrue(hitSlash.TryGetActiveHitVisualMetrics(0, out _, out _, out Vector3 hitScale, out float hitOpacity, out _, out float hitHdr, out float hitLife));

                Assert.IsTrue(yieldedAfter, "Opt-in Main Swing hit-yield must activate when hit confirms.");
                Assert.Less(mainOpacityAfterHit, mainOpacityBeforeHit, "Opt-in Main Swing hit-yield must reduce opacity when hit confirms.");
                Assert.Greater(hitOpacity, mainOpacityAfterHit, "Hit-Confirmed Slash must remain full opacity while Main Swing yields.");
                Assert.Greater(hitHdr, 3.2f, "Hit-Confirmed Slash must keep crisp HDR leading edge punch.");
                Assert.Less(hitScale.magnitude, mainScale.magnitude, "Hit-Confirmed Slash base radius stays centered around contact point.");
                Assert.GreaterOrEqual(hitLife, 0.48f, "Hit-Confirmed VFX must animate noticeably slower (~0.52s) than the snappy Main Swing Slash (~0.22s) so it reads clearly.");
                Assert.IsTrue(hitSlash.OverlayOnTopOfCharacter, "Hit-Confirmed Slash must layer cleanly on top of the character.");
                Assert.IsFalse(mainSlash.AllowImpactLineOnSwing, "Main Swing Slash must NOT draw the Step 7 impact line.");

                // Verify Main and Hit meshes are strictly isolated instances that both preserve the approved R_in=0.58..1.00 Candletales geometry
                Mesh mainArcMesh = SwordSlashMeshKit.GetOrCreateMainArcMesh(true);
                Mesh hitArcMesh = SwordSlashMeshKit.GetOrCreateHitMainArcMesh(true);
                Assert.AreNotSame(mainArcMesh, hitArcMesh);
                VerifyFlatArcGeometry(mainArcMesh, SwordSlashMeshKit.MainInnerRadius, SwordSlashMeshKit.MainOuterRadius);
                VerifyFlatArcGeometry(hitArcMesh, SwordSlashMeshKit.MainInnerRadius, SwordSlashMeshKit.MainOuterRadius);
            }
            finally
            {
                Object.DestroyImmediate(attacker);
            }
        }

        [Test]
        public void HitConfirmedSlash_OverlayVisibilityRefinement_PreservesGeometryPositionDirectionAndHardensAllFiveMaterials()
        {
            GameObject attacker = new("TestOverlayAttacker");
            GameObject target = new("TestOverlayStruckTarget");
            GameObject camGo = new("TestOverlayGameplayCam");

            target.transform.SetPositionAndRotation(new Vector3(4.0f, 0.0f, 2.5f), Quaternion.Euler(0f, 25f, 0f));
            Camera cam = camGo.AddComponent<Camera>();
            camGo.transform.SetPositionAndRotation(new Vector3(4.0f, 7.5f, -4.5f), Quaternion.LookRotation((target.transform.position + Vector3.up * 1.2f - new Vector3(4.0f, 7.5f, -4.5f)).normalized, Vector3.up));

            HitConfirmedSlashVfx hitVfx = attacker.AddComponent<HitConfirmedSlashVfx>();
            Material hitMainAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Stylized/HitSlashMain.mat");
            Material hitEdgeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Stylized/HitSlashEdge.mat");
            Material hitWindAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Stylized/HitSlashWind.mat");
            Material hitSparkAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Stylized/HitSlashSpark.mat");
            Material hitImpactAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Stylized/HitSlashImpact.mat");
            SwordSlashVfxPreset hitDefaultPreset = UnityEditor.AssetDatabase.LoadAssetAtPath<SwordSlashVfxPreset>("Assets/Settings/VFX/HitSlash_Default.asset");
            SwordSlashVfxPreset hitCritPreset = UnityEditor.AssetDatabase.LoadAssetAtPath<SwordSlashVfxPreset>("Assets/Settings/VFX/HitSlash_CritGold.asset");

            // Main Swing Slash material assets must stay strictly depth-tested & untouched (zero overlay contrast)
            Material mainSwingAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Stylized/SlashMain.mat");
            Material mainEdgeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Stylized/SlashEdge.mat");
            Material mainImpactAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Stylized/SlashImpact.mat");

            try
            {
                Assert.IsNotNull(hitMainAsset);
                Assert.IsNotNull(mainSwingAsset);
                Assert.AreEqual(4, Mathf.RoundToInt(mainSwingAsset.GetFloat("_ZTest")), "Main Swing Slash must stay ZTest LEqual.");
                Assert.AreEqual(0f, mainSwingAsset.GetFloat("_OverlayContrast"), 1e-4f, "Main Swing Slash must keep zero overlay contrast.");
                Assert.AreEqual(0f, mainEdgeAsset.GetFloat("_OverlayContrast"), 1e-4f, "Main Swing Edge must stay pure additive.");
                Assert.AreEqual(0f, mainImpactAsset.GetFloat("_OverlayContrast"), 1e-4f, "Main Swing Impact must stay pure additive.");

                hitVfx.ConfigureTemplates(hitDefaultPreset, hitCritPreset, hitMainAsset, hitEdgeAsset, hitWindAsset, hitSparkAsset, hitImpactAsset);
                hitVfx.RandomAngleJitterDegrees = 0f;
                hitVfx.EnsurePoolBuilt();

                // 1. Verify all 5 runtime-created pooled material instances retain ZTest Always, queues > 3200, and overlay contrast
                Assert.IsTrue(hitVfx.TryGetPooledMaterialOverlayState(
                    0,
                    out UnityEngine.Rendering.CompareFunction windZ, out int windQ, out float windC,
                    out UnityEngine.Rendering.CompareFunction mainZ, out int mainQ, out float mainC,
                    out UnityEngine.Rendering.CompareFunction edgeZ, out int edgeQ, out float edgeC,
                    out UnityEngine.Rendering.CompareFunction sparkZ, out int sparkQ, out float sparkC,
                    out UnityEngine.Rendering.CompareFunction impactZ, out int impactQ, out float impactC));

                Assert.AreEqual(UnityEngine.Rendering.CompareFunction.Always, windZ);
                Assert.AreEqual(UnityEngine.Rendering.CompareFunction.Always, mainZ);
                Assert.AreEqual(UnityEngine.Rendering.CompareFunction.Always, edgeZ);
                Assert.AreEqual(UnityEngine.Rendering.CompareFunction.Always, sparkZ);
                Assert.AreEqual(UnityEngine.Rendering.CompareFunction.Always, impactZ);

                Assert.Greater(windQ, 3200, "Hit-Confirmed Slash overlay queues must draw strictly above Parry/Hit flashes (3200) and Main Swing Slash (3000..3040).");
                Assert.Less(windQ, mainQ);
                Assert.Less(mainQ, edgeQ);
                Assert.Less(edgeQ, sparkQ);
                Assert.Less(sparkQ, impactQ);

                Assert.Greater(mainC, 0.5f, "Hit Main runtime material must apply target-overlay contrast framing.");
                Assert.Greater(edgeC, 0.5f, "Hit Edge runtime material must apply target-overlay contrast framing.");
                Assert.Greater(impactC, 0.5f, "Hit Impact runtime material must apply target-overlay contrast framing.");
                Assert.Greater(sparkC, 0.4f, "Hit Spark runtime material must apply target-overlay contrast framing.");
                Assert.Greater(windC, 0.1f, "Hit Wind runtime material must apply subtle overlay framing.");

                // 2. Spawn at authoritative collision HitPoint (distinct from TargetAimPoint) in CameraOverlayDirectional mode
                Vector3 hitPoint = target.transform.TransformPoint(new Vector3(0.24f, 1.32f, -0.20f));
                Vector3 aimPoint = target.transform.position + Vector3.up * 1.15f;
                Vector3 hitNormal = new Vector3(0.1f, 0.0f, -1.0f).normalized;

                var ctx = new SwordSlashHitContext
                {
                    AttackerId = attacker.GetInstanceID(),
                    SwingId = 501,
                    TargetId = target.GetInstanceID(),
                    TargetTransform = target.transform,
                    HitPoint = hitPoint,
                    TargetAimPoint = aimPoint,
                    HitNormal = hitNormal,
                    AttackDirection = new Vector3(0.85f, -0.35f, 0.2f).normalized,
                    DamageDealt = 30f,
                    Accepted = true,
                    ViewCamera = cam
                };
                Assert.IsTrue(hitVfx.PlayAtHit(in ctx));
                Assert.IsTrue(hitVfx.TryGetActiveSlashState(0, out Vector3 spawnPos, out Quaternion spawnRot, out float radius, out bool cw, out _, out _, out _, out _, out _, out _));

                // 3. Position matches exact authoritative HitPoint with zero offsets, NOT shifted toward TargetAimPoint
                Assert.AreEqual(0f, hitVfx.SurfaceNormalOffset, 1e-5f, "Default SurfaceNormalOffset must be 0.");
                Assert.AreEqual(0f, hitVfx.VerticalOffset, 1e-5f, "Default VerticalOffset must be 0.");
                Assert.AreEqual(0f, hitVfx.HitPointBlend, 1e-5f, "Default HitPointBlend must be 0.");
                Assert.Less(Vector3.Distance(spawnPos, hitPoint), 1e-4f, "Hit Slash must originate at exact authoritative collision HitPoint.");
                Assert.AreEqual(hitVfx.FixedWorldWidth * 0.5f, radius, 1e-4f, "Hit Slash must preserve exact approved proportions.");

                // 4. Move target (recoil/knockback) AND rotate target sharply: position follows hit point cleanly, rotation stays locked!
                Vector3 recoilDelta = new(0.65f, 0.05f, 0.90f);
                target.transform.position += recoilDelta;
                target.transform.rotation = Quaternion.Euler(0f, 145f, 0f);

                // 5. Also orbit camera sharply mid-slash: established straight-line direction must NOT shift!
                camGo.transform.SetPositionAndRotation(new Vector3(-6.0f, 9.0f, 10.0f), Quaternion.Euler(35f, 150f, 0f));

                hitVfx.StepVfx(0.14f);
                Assert.IsTrue(hitVfx.StraightImpactLineOnly, "Hit-Confirmed VFX must default to the original straight-line impact design.");
                Assert.IsTrue(hitVfx.TryGetActiveSlashState(0, out Vector3 trackedPos, out Quaternion trackedRot, out _, out bool cwAfter, out _, out _, out _, out _, out _, out _));
                Assert.IsTrue(hitVfx.TryGetActiveHitTargetSpaceState(0, out bool anchoredOS, out Transform anchorT, out Vector3 localOS, out _, out _, out _));
                Assert.IsTrue(hitVfx.TryGetSlotRendererVisibility(0, out bool windOn, out bool mainOn, out bool edgeOn, out bool sparkOn, out bool impactOn));
                Assert.IsTrue(hitVfx.TryGetActiveImpactState(0, out Vector3 impactAnchorWS, out Quaternion impactRotWS, out Vector3 impactScaleWS, out Vector3 leftEndWS, out Vector3 rightEndWS, out float impactAlpha, out Color impactCol));

                Assert.IsFalse(windOn, "Hit-Confirmed VFX must NOT draw curved Wind arc.");
                Assert.IsFalse(mainOn, "Hit-Confirmed VFX must NOT draw curved Main crescent slash.");
                Assert.IsFalse(edgeOn, "Hit-Confirmed VFX must NOT draw curved Edge crescent slash.");
                Assert.IsFalse(sparkOn, "Hit-Confirmed VFX must NOT draw circular ring sparks.");
                Assert.IsTrue(impactOn, "Hit-Confirmed VFX must draw the original straight Impact Line over the target.");
                Assert.Greater(impactAlpha, 0.5f);
                Assert.AreEqual(Color.white, impactCol);

                // Straight impact line pivot sits directly on the exact authoritative collision point (zero plane/normal/ring offsets!)
                Assert.Less(Vector3.Distance(impactAnchorWS, trackedPos), 1e-4f,
                    "Straight impact line must be centered directly at the exact authoritative target collision point.");
                Assert.Greater(Vector3.Distance(leftEndWS, rightEndWS), 1.0f,
                    "Straight impact line must preserve original elongated needle proportions.");
                Assert.Less(impactScaleWS.z / Mathf.Max(0.001f, impactScaleWS.x), 0.05f,
                    "Straight impact line must remain razor-thin and straight.");
                Assert.Less(Vector3.Angle((rightEndWS - leftEndWS).normalized, impactRotWS * Vector3.right), 0.1f,
                    "Straight impact line must stay strictly straight along its directional axis.");

                Assert.IsTrue(anchoredOS);
                Assert.AreSame(target.transform, anchorT);
                Assert.Less(Vector3.Distance(trackedPos, target.transform.TransformPoint(localOS)), 1e-4f,
                    "Hit-Confirmed VFX must track target-local contact point without drifting during recoil/movement.");
                Assert.Less(Quaternion.Angle(spawnRot, trackedRot), 1e-4f,
                    "Target rotation and camera movement must NEVER alter the established straight impact line direction.");
                Assert.AreEqual(cw, cwAfter);

                // 6. Toggling OverlayOnTopOfCharacter off/on updates all 5 live runtime materials cleanly
                hitVfx.OverlayOnTopOfCharacter = false;
                Assert.IsTrue(hitVfx.TryGetPooledMaterialOverlayState(
                    0,
                    out windZ, out windQ, out windC,
                    out mainZ, out mainQ, out mainC,
                    out edgeZ, out edgeQ, out edgeC,
                    out sparkZ, out sparkQ, out sparkC,
                    out impactZ, out impactQ, out impactC));
                Assert.AreEqual(UnityEngine.Rendering.CompareFunction.LessEqual, mainZ);
                Assert.AreEqual(UnityEngine.Rendering.CompareFunction.LessEqual, impactZ);
                Assert.AreEqual(0f, mainC, 1e-4f);
                Assert.AreEqual(3010, mainQ);

                hitVfx.OverlayOnTopOfCharacter = true;
                Assert.IsTrue(hitVfx.TryGetPooledMaterialOverlayState(
                    0,
                    out windZ, out windQ, out windC,
                    out mainZ, out mainQ, out mainC,
                    out edgeZ, out edgeQ, out edgeC,
                    out sparkZ, out sparkQ, out sparkC,
                    out impactZ, out impactQ, out impactC));
                Assert.AreEqual(UnityEngine.Rendering.CompareFunction.Always, mainZ);
                Assert.AreEqual(UnityEngine.Rendering.CompareFunction.Always, impactZ);
                Assert.Greater(mainC, 0.5f);
                Assert.AreEqual(3254, mainQ);
            }
            finally
            {
                Object.DestroyImmediate(attacker);
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(camGo);
            }
        }

        [Test]
        public void HitConfirmedSlash_ExactHitPoint_MatchesMainSwingDirectionAndHandedness_ProportionallyLargerWithZeroJitter()
        {
            GameObject attacker = new("TestExactAttacker");
            GameObject target = new("TestExactTarget");
            GameObject camGo = new("TestGameplayIsoCam");

            attacker.transform.SetPositionAndRotation(new Vector3(1.5f, 0f, -0.5f), Quaternion.Euler(0f, 62f, 0f));
            target.transform.SetPositionAndRotation(new Vector3(3.2f, 0f, 0.8f), Quaternion.Euler(0f, -118f, 0f));
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 7.75f;
            camGo.transform.SetPositionAndRotation(new Vector3(12.9f, 11.45f, 7.9f), Quaternion.Euler(45.7f, 225f, 0f));

            SwordSlashVfx mainVfx = attacker.AddComponent<SwordSlashVfx>();
            HitConfirmedSlashVfx hitVfx = attacker.AddComponent<HitConfirmedSlashVfx>();
            SwordSlashVfxPreset hitDefaultPreset = UnityEditor.AssetDatabase.LoadAssetAtPath<SwordSlashVfxPreset>("Assets/Settings/VFX/HitSlash_Default.asset");
            SwordSlashVfxPreset hitCritPreset = UnityEditor.AssetDatabase.LoadAssetAtPath<SwordSlashVfxPreset>("Assets/Settings/VFX/HitSlash_CritGold.asset");

            try
            {
                // 1. Default configuration enforces exact HitPoint, zero offsets, zero random jitter, straight-line overlay
                Assert.AreEqual(0f, hitVfx.HitPointBlend, 1e-5f);
                Assert.AreEqual(0f, hitVfx.SurfaceNormalOffset, 1e-5f);
                Assert.AreEqual(0f, hitVfx.VerticalOffset, 1e-5f);
                Assert.AreEqual(0f, hitVfx.RandomAngleJitterDegrees, 1e-5f);
                Assert.IsTrue(hitVfx.StraightImpactLineOnly);
                Assert.IsTrue(hitVfx.OverlayOnTopOfCharacter);
                Assert.IsTrue(hitVfx.AnchorToTargetObjectSpace);

                Assert.IsNotNull(hitDefaultPreset, "HitSlash_Default.asset must exist.");
                Assert.IsNotNull(hitCritPreset, "HitSlash_CritGold.asset must exist.");
                Assert.AreEqual(2.65f, hitDefaultPreset.impactScale, 0.01f, "Normal Hit-Confirmed preset should be prominently scaled up (2.65x).");
                Assert.AreEqual(2.95f, hitCritPreset.impactScale, 0.01f, "Crit Hit-Confirmed preset should be prominently scaled up (2.95x).");
                Assert.AreEqual(0.52f, hitDefaultPreset.totalLifetimeSec, 0.01f, "Normal Hit-Confirmed preset should animate slower (0.52s) for clear readability.");
                Assert.AreEqual(0.58f, hitCritPreset.totalLifetimeSec, 0.01f, "Crit Hit-Confirmed preset should animate slower (0.58s) for clear readability.");

                // Main Slash snappy appear-and-disappear envelope verification
                Assert.AreEqual(0.22f, SwordSlashSettings.CreateForStyle(SwordSlashStyleKind.PlayerAzure).TotalLifetimeSec, 0.01f);
                Assert.AreEqual(0.0f, SwordSlashVfx.EvaluateAppearDisappearFade(0.00f), 1e-4f);
                Assert.AreEqual(1.0f, SwordSlashVfx.EvaluateAppearDisappearFade(0.35f), 1e-4f);
                Assert.Less(SwordSlashVfx.EvaluateAppearDisappearFade(0.88f), 0.35f);
                Assert.AreEqual(0.0f, SwordSlashVfx.EvaluateAppearDisappearFade(1.00f), 1e-4f);

                hitVfx.ConfigureTemplates(hitDefaultPreset, hitCritPreset);

                // 2. Verify ALL attack directional profiles + mirrored CW/CCW variants match Main Swing Slash direction identically
                var cases = new (SwordSlashDirectionProfile profile, bool mirror)[]
                {
                    (SwordSlashDirectionProfile.Horizontal, false),
                    (SwordSlashDirectionProfile.Horizontal, true),
                    (SwordSlashDirectionProfile.DiagonalAscending, false),
                    (SwordSlashDirectionProfile.DiagonalAscending, true),
                    (SwordSlashDirectionProfile.DiagonalDescending, false),
                    (SwordSlashDirectionProfile.DiagonalDescending, true),
                    (SwordSlashDirectionProfile.Vertical, false),
                    (SwordSlashDirectionProfile.Vertical, true),
                    (SwordSlashDirectionProfile.ForwardThrust, false)
                };

                Vector3 exactHitPoint = target.transform.TransformPoint(new Vector3(-0.26f, 1.48f, 0.19f));
                Vector3 farAimPoint = target.transform.position + new Vector3(0.40f, 0.60f, -0.35f);

                for (int i = 0; i < cases.Length; i++)
                {
                    mainVfx.ClearAll();
                    hitVfx.ClearAll();

                    int swingId = 900 + i;
                    var swingReq = new SwordSlashRequest
                    {
                        AnchorTransform = attacker.transform,
                        LocalOriginOffset = new Vector3(0f, 1.15f, 0.25f),
                        DirectionProfile = cases[i].profile,
                        MirrorDirection = cases[i].mirror,
                        SwingId = swingId,
                        Radius = 1.65f,
                        DurationSec = 0.38f,
                        Settings = SwordSlashSettings.CreateForStyle(SwordSlashStyleKind.PlayerAzure)
                    };
                    Assert.IsTrue(mainVfx.PlaySlash(in swingReq));
                    Assert.IsTrue(mainVfx.TryGetSwingOrientation(swingId, out Quaternion mainRot, out bool mainCw, out SwordSlashDirectionProfile mainProf));
                    Assert.AreEqual(cases[i].profile, mainProf);
                    Assert.AreEqual(!cases[i].mirror, mainCw);

                    // Intentionally pass an unrelated HitNormal & AttackDirection to prove HitConfirmedSlashVfx reuses Main Swing Slash directly
                    var hitCtx = new SwordSlashHitContext
                    {
                        AttackerId = attacker.GetInstanceID(),
                        SwingId = swingId,
                        TargetId = target.GetInstanceID(),
                        TargetTransform = target.transform,
                        HitPoint = exactHitPoint,
                        TargetAimPoint = farAimPoint,
                        HitNormal = new Vector3(0.3f, 0.9f, -0.3f).normalized,
                        AttackDirection = new Vector3(-0.2f, 0.95f, 0.2f).normalized,
                        DamageDealt = 30f,
                        Accepted = true,
                        ViewCamera = cam,
                        HasMainSwingOrientation = true,
                        MainSwingWorldRot = mainRot,
                        MainSwingClockwise = mainCw,
                        MainSwingDirectionProfile = mainProf
                    };

                    Assert.IsTrue(hitVfx.PlayAtHit(in hitCtx));
                    hitVfx.StepVfx(0.1456f); // exact peak age a = 0.28 of 0.52s

                    Assert.IsTrue(hitVfx.TryGetActiveSlashState(0, out Vector3 spawnPos, out _, out _, out bool hitCw, out _, out _, out _, out _, out _, out _));
                    Assert.IsTrue(hitVfx.TryGetActiveHitTargetSpaceState(0, out bool inTargetOS, out Transform anchorT, out Vector3 localOS, out _, out _, out float randDeg));
                    Assert.IsTrue(hitVfx.TryGetActiveImpactState(0, out Vector3 impactAnchorWS, out _, out _, out Vector3 leftEndWS, out Vector3 rightEndWS, out float alpha, out Color impCol));

                    Assert.IsTrue(inTargetOS);
                    Assert.AreSame(target.transform, anchorT);
                    Assert.AreEqual(0f, randDeg, 1e-5f, $"Case {i} ({cases[i].profile}, mirror={cases[i].mirror}): random rotation must be strictly 0.");
                    Assert.AreEqual(mainCw, hitCw, $"Case {i}: CW/CCW handedness must match Main Swing Slash identically.");
                    Assert.Less(Vector3.Distance(spawnPos, exactHitPoint), 1e-4f, $"Case {i}: spawnPos must equal exact authoritative HitPoint.");
                    Assert.Less(Vector3.Distance(impactAnchorWS, exactHitPoint), 1e-4f, $"Case {i}: straight impact line pivot must sit on exact authoritative HitPoint (zero offset).");
                    Assert.Greater(Vector3.Distance(impactAnchorWS, farAimPoint), 0.70f, $"Case {i}: must NOT shift toward TargetAimPoint.");
                    Assert.Greater(alpha, 0.90f);
                    Assert.AreEqual(Color.white, impCol);

                    // Compute exact expected screen-projected direction of the Main Swing Slash
                    Vector3 mainDirWS = mainProf == SwordSlashDirectionProfile.ForwardThrust
                        ? (mainRot * Vector3.forward)
                        : (mainCw ? (mainRot * Vector3.right) : (mainRot * Vector3.left));
                    Vector3 expectedScreenDir = (cam.transform.right * Vector3.Dot(mainDirWS, cam.transform.right) +
                                                 cam.transform.up * Vector3.Dot(mainDirWS, cam.transform.up)).normalized;
                    Vector3 actualLineDir = (rightEndWS - leftEndWS).normalized;
                    Assert.Less(Vector3.Angle(actualLineDir, expectedScreenDir), 0.5f,
                        $"Case {i} ({cases[i].profile}, mirror={cases[i].mirror}): Hit-Confirmed straight line direction must match Main Swing Slash direction.");

                    // Verify target-local contact tracking during recoil/movement on first case
                    if (i == 0)
                    {
                        Vector3 recoilMove = new(1.15f, -0.08f, -0.75f);
                        target.transform.position += recoilMove;
                        hitVfx.StepVfx(0.02f);
                        Assert.IsTrue(hitVfx.TryGetActiveImpactState(0, out Vector3 recoiledAnchorWS, out _, out _, out _, out _, out _, out _));
                        Assert.Less(Vector3.Distance(recoiledAnchorWS, target.transform.TransformPoint(localOS)), 1e-4f,
                            "Hit-Confirmed VFX must follow target recoil while staying pinned to the exact original contact point.");
                        target.transform.position -= recoilMove;
                    }
                }

                // 3. Repeated identical hits produce zero rotation variance (deterministic)
                hitVfx.ClearAll();
                Quaternion firstRot = Quaternion.identity;
                var repeatReq = new SwordSlashRequest
                {
                    AnchorTransform = attacker.transform,
                    DirectionProfile = SwordSlashDirectionProfile.DiagonalAscending,
                    MirrorDirection = false,
                    SwingId = 950,
                    Radius = 1.65f,
                    DurationSec = 0.38f,
                    Settings = SwordSlashSettings.CreateForStyle(SwordSlashStyleKind.PlayerAzure)
                };
                Assert.IsTrue(mainVfx.PlaySlash(in repeatReq));
                Assert.IsTrue(mainVfx.TryGetSwingOrientation(950, out Quaternion repMainRot, out bool repMainCw, out SwordSlashDirectionProfile repProf));

                for (int r = 0; r < 6; r++)
                {
                    hitVfx.ClearAll();
                    var repCtx = new SwordSlashHitContext
                    {
                        AttackerId = attacker.GetInstanceID(),
                        SwingId = 950 + r,
                        TargetId = target.GetInstanceID(),
                        TargetTransform = target.transform,
                        HitPoint = exactHitPoint,
                        HitNormal = Vector3.back,
                        AttackDirection = Vector3.right,
                        DamageDealt = 25f,
                        Accepted = true,
                        ViewCamera = cam,
                        HasMainSwingOrientation = true,
                        MainSwingWorldRot = repMainRot,
                        MainSwingClockwise = repMainCw,
                        MainSwingDirectionProfile = repProf
                    };
                    Assert.IsTrue(hitVfx.PlayAtHit(in repCtx));
                    Assert.IsTrue(hitVfx.TryGetActiveSlashState(0, out _, out Quaternion curRot, out _, out _, out _, out _, out _, out _, out _, out _));
                    if (r == 0) firstRot = curRot;
                    else Assert.Less(Quaternion.Angle(firstRot, curRot), 1e-4f, "Repeated identical hits must have zero random angle drift.");
                }

                // 4. Proportional scale increase preserves exact straight-line aspect ratio & geometry across 1.0x vs 1.65x vs 1.80x
                SwordSlashVfxPreset baseline1x = ScriptableObject.CreateInstance<SwordSlashVfxPreset>();
                try
                {
                    SwordSlashSettings def1x = HitConfirmedSlashVfx.CreateCompactHitImpactDefaults(false);
                    baseline1x.impactEnabled = true;
                    baseline1x.impactColor = def1x.ImpactColor;
                    baseline1x.impactHDRIntensity = def1x.ImpactHDRIntensity;
                    baseline1x.impactLength = def1x.ImpactLength;
                    baseline1x.impactThickness = def1x.ImpactThickness;
                    baseline1x.impactScale = 1.00f;
                    baseline1x.impactAnchorOffset = Vector2.zero;
                    baseline1x.impactStartAge = def1x.ImpactStartAge;
                    baseline1x.impactPeakAge = def1x.ImpactPeakAge;
                    baseline1x.impactEndAge = def1x.ImpactEndAge;
                    baseline1x.totalLifetimeSec = def1x.TotalLifetimeSec;
                    baseline1x.windAlpha = 0f;
                    baseline1x.sparkCount = 0;

                    Vector3 SampleScaleForPreset(SwordSlashVfxPreset preset, bool isCrit, int id, out float lineLen)
                    {
                        hitVfx.ClearAll();
                        var scCtx = new SwordSlashHitContext
                        {
                            AttackerId = attacker.GetInstanceID(),
                            SwingId = id,
                            TargetId = target.GetInstanceID(),
                            TargetTransform = target.transform,
                            HitPoint = exactHitPoint,
                            HitNormal = Vector3.back,
                            AttackDirection = Vector3.right,
                            IsCrit = isCrit,
                            DamageDealt = 25f,
                            Accepted = true,
                            ViewCamera = cam,
                            PresetOverride = preset,
                            HasMainSwingOrientation = true,
                            MainSwingWorldRot = repMainRot,
                            MainSwingClockwise = repMainCw,
                            MainSwingDirectionProfile = repProf
                        };
                        Assert.IsTrue(hitVfx.PlayAtHit(in scCtx));
                        hitVfx.StepVfx(preset.totalLifetimeSec * preset.impactPeakAge); // exact peak age
                        Assert.IsTrue(hitVfx.TryGetActiveImpactState(0, out _, out _, out Vector3 qScale, out Vector3 lEnd, out Vector3 rEnd, out _, out Color col));
                        Assert.AreEqual(Color.white, col, "Straight impact line color must remain white.");
                        lineLen = Vector3.Distance(lEnd, rEnd);
                        return qScale;
                    }

                    Vector3 scale1x = SampleScaleForPreset(baseline1x, false, 980, out float len1x);
                    Vector3 scaleNormal = SampleScaleForPreset(hitDefaultPreset, false, 981, out float lenNormal);
                    Vector3 scaleCrit = SampleScaleForPreset(hitCritPreset, true, 982, out float lenCrit);

                    Assert.AreEqual(2.65f, lenNormal / len1x, 0.01f, "Normal preset must scale straight-line length proportionally by 2.65x.");
                    Assert.AreEqual(2.65f, scaleNormal.z / scale1x.z, 0.01f, "Normal preset must scale straight-line thickness proportionally by 2.65x.");
                    Assert.AreEqual(2.95f, lenCrit / len1x, 0.01f, "Crit preset must scale straight-line length proportionally by 2.95x.");
                    Assert.AreEqual(2.95f, scaleCrit.z / scale1x.z, 0.01f, "Crit preset must scale straight-line thickness proportionally by 2.95x.");

                    float aspect1x = scale1x.x / scale1x.z;
                    float aspectNormal = scaleNormal.x / scaleNormal.z;
                    float aspectCrit = scaleCrit.x / scaleCrit.z;
                    Assert.AreEqual(aspect1x, aspectNormal, 1e-3f, "Scaling Hit-Confirmed VFX up must preserve its exact straight-line aspect ratio.");
                    Assert.AreEqual(aspect1x, aspectCrit, 1e-3f, "Crit Hit-Confirmed VFX must preserve its exact straight-line aspect ratio.");
                }
                finally
                {
                    Object.DestroyImmediate(baseline1x);
                }
            }
            finally
            {
                Object.DestroyImmediate(attacker);
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(camGo);
            }
        }

        [Test]
        public void MainSwingSlash_EndpointRefinement_TapersBothArcTipsAndConfiguresShaderParameters()
        {
            Mesh[] mainMeshes =
            {
                SwordSlashMeshKit.GetOrCreateMainArcMesh(clockwise: true),
                SwordSlashMeshKit.GetOrCreateMainArcMesh(clockwise: false)
            };

            int rows = SwordSlashMeshKit.RadialSegments + 1;
            int midCol = SwordSlashMeshKit.ArcSegments / 2;
            int endCol = SwordSlashMeshKit.ArcSegments;

            for (int m = 0; m < mainMeshes.Length; m++)
            {
                Vector3[] verts = mainMeshes[m].vertices;
                float RadialWidthAtCol(int col)
                {
                    Vector3 inner = verts[col * rows + 0];
                    Vector3 outer = verts[col * rows + (rows - 1)];
                    return Mathf.Sqrt(outer.x * outer.x + outer.z * outer.z) - Mathf.Sqrt(inner.x * inner.x + inner.z * inner.z);
                }

                float tailWidth = RadialWidthAtCol(0);
                float midWidth = RadialWidthAtCol(midCol);
                float headWidth = RadialWidthAtCol(endCol);

                Assert.AreEqual(SwordSlashMeshKit.MainOuterRadius - SwordSlashMeshKit.MainInnerRadius, midWidth, 1e-3f,
                    "Central sweep width must remain full original [0.58..1.00] thickness.");
                Assert.Greater(tailWidth, 0.02f, "Tail tip must avoid degenerate zero-area triangles.");
                Assert.Greater(headWidth, 0.02f, "Head tip must avoid degenerate zero-area triangles.");
                Assert.Less(tailWidth / midWidth, 0.20f, "Tail endpoint must physically taper into a sleek pointed tip.");
                Assert.Less(headWidth / midWidth, 0.20f, "Head endpoint must physically taper into a sleek pointed tip.");
            }

            // Wind arc mesh also tapers both terminal tips while preserving central [0.50..1.12] width
            Mesh windCw = SwordSlashMeshKit.GetOrCreateWindArcMesh(clockwise: true);
            Vector3[] wVerts = windCw.vertices;
            float wMid = Mathf.Sqrt(wVerts[midCol * rows + (rows - 1)].x * wVerts[midCol * rows + (rows - 1)].x + wVerts[midCol * rows + (rows - 1)].z * wVerts[midCol * rows + (rows - 1)].z)
                       - Mathf.Sqrt(wVerts[midCol * rows].x * wVerts[midCol * rows].x + wVerts[midCol * rows].z * wVerts[midCol * rows].z);
            float wTail = Mathf.Sqrt(wVerts[rows - 1].x * wVerts[rows - 1].x + wVerts[rows - 1].z * wVerts[rows - 1].z)
                        - Mathf.Sqrt(wVerts[0].x * wVerts[0].x + wVerts[0].z * wVerts[0].z);
            float wHead = Mathf.Sqrt(wVerts[endCol * rows + (rows - 1)].x * wVerts[endCol * rows + (rows - 1)].x + wVerts[endCol * rows + (rows - 1)].z * wVerts[endCol * rows + (rows - 1)].z)
                        - Mathf.Sqrt(wVerts[endCol * rows].x * wVerts[endCol * rows].x + wVerts[endCol * rows].z * wVerts[endCol * rows].z);
            Assert.AreEqual(SwordSlashMeshKit.WindOuterRadius - SwordSlashMeshKit.WindInnerRadius, wMid, 1e-3f);
            Assert.Less(wTail / wMid, 0.26f);
            Assert.Less(wHead / wMid, 0.26f);

            // Verify configurable endpoint shader parameters exist on SlashMain, SlashEdge, SlashWind and all Main presets
            string[] matPaths =
            {
                "Assets/Materials/Stylized/SlashMain.mat",
                "Assets/Materials/Stylized/SlashEdge.mat",
                "Assets/Materials/Stylized/SlashWind.mat"
            };
            for (int i = 0; i < matPaths.Length; i++)
            {
                Material mat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(matPaths[i]);
                Assert.IsNotNull(mat, $"Missing material {matPaths[i]}");
                Assert.IsTrue(mat.HasProperty("_TipTaperLength"), $"{matPaths[i]} missing _TipTaperLength");
                Assert.IsTrue(mat.HasProperty("_TipBreakupStrength"), $"{matPaths[i]} missing _TipBreakupStrength");
                Assert.IsTrue(mat.HasProperty("_TipSoftness"), $"{matPaths[i]} missing _TipSoftness");
                Assert.Greater(mat.GetFloat("_TipTaperLength"), 0.10f);
                Assert.Greater(mat.GetFloat("_TipBreakupStrength"), 0.30f);
                Assert.Greater(mat.GetFloat("_TipSoftness"), 0.03f);
            }

            string[] presetPaths =
            {
                "Assets/Settings/VFX/SwordSlash_EnemySteel.asset",
                "Assets/Settings/VFX/SwordSlash_PlayerAzure.asset",
                "Assets/Settings/VFX/SwordSlash_HeavyGold.asset",
                "Assets/Settings/VFX/SwordSlash_DeflectCounter.asset",
                "Assets/Settings/VFX/SwordSlash_PerilousCrimson.asset"
            };
            for (int i = 0; i < presetPaths.Length; i++)
            {
                SwordSlashVfxPreset p = UnityEditor.AssetDatabase.LoadAssetAtPath<SwordSlashVfxPreset>(presetPaths[i]);
                Assert.IsNotNull(p, $"Missing preset {presetPaths[i]}");
                Assert.AreEqual(SwordSlashSettings.DefaultTipTaperLength, p.tipTaperLength, 0.02f);
                Assert.AreEqual(SwordSlashSettings.DefaultTipBreakupStrength, p.tipBreakupStrength, 0.02f);
                Assert.AreEqual(SwordSlashSettings.DefaultTipSoftness, p.tipSoftness, 0.02f);
            }
        }

        [Test]
        public void HitConfirmedSlash_MidpointCenteredOnExactHitPoint_AcrossAnimationAndTargetRecoilAndAllAttackAngles()
        {
            // 1. Verify HitSlashImpactLineQuad is strictly midpoint-centered [-0.5, +0.5] and isolated from Step 7's [-0.14, +0.86]
            Mesh hitQuad = SwordSlashMeshKit.GetOrCreateHitImpactLineQuadMesh();
            Mesh step7Quad = SwordSlashMeshKit.GetOrCreateImpactLineQuadMesh();
            Assert.AreNotSame(hitQuad, step7Quad);

            float hitMinX = float.MaxValue, hitMaxX = float.MinValue;
            foreach (Vector3 v in hitQuad.vertices)
            {
                if (v.x < hitMinX) hitMinX = v.x;
                if (v.x > hitMaxX) hitMaxX = v.x;
            }
            Assert.AreEqual(-0.50f, hitMinX, 1e-4f, "Hit-Confirmed quad must extend -0.50 from midpoint.");
            Assert.AreEqual(+0.50f, hitMaxX, 1e-4f, "Hit-Confirmed quad must extend +0.50 from midpoint.");
            Assert.AreEqual(0.0f, (hitMinX + hitMaxX) * 0.5f, 1e-5f, "Hit-Confirmed quad geometric center must lie at local x = 0.");

            Material hitImpactMat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Stylized/HitSlashImpact.mat");
            Material step7ImpactMat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Stylized/SlashImpact.mat");
            Assert.IsNotNull(hitImpactMat);
            Assert.IsNotNull(step7ImpactMat);
            Assert.AreEqual(1.0f, hitImpactMat.GetFloat("_CenteredProfile"), 1e-4f, "HitSlashImpact.mat must enable symmetric midpoint luminance profile.");
            Assert.AreEqual(0.0f, step7ImpactMat.GetFloat("_CenteredProfile"), 1e-4f, "Step 7 SlashImpact.mat must preserve its asymmetric baseline.");

            GameObject attacker = new("TestMidpointAttacker");
            GameObject target = new("TestMidpointTarget");
            GameObject camGo = new("TestMidpointCam");
            attacker.transform.SetPositionAndRotation(new Vector3(0.5f, 0f, -0.5f), Quaternion.Euler(0f, 38f, 0f));
            target.transform.SetPositionAndRotation(new Vector3(2.8f, 0f, 1.4f), Quaternion.Euler(0f, -142f, 0f));
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 7.75f;
            camGo.transform.SetPositionAndRotation(new Vector3(12.9f, 11.45f, 7.9f), Quaternion.Euler(45.7f, 225f, 0f));

            SwordSlashVfx mainVfx = attacker.AddComponent<SwordSlashVfx>();
            HitConfirmedSlashVfx hitVfx = attacker.AddComponent<HitConfirmedSlashVfx>();
            SwordSlashVfxPreset hitDefaultPreset = UnityEditor.AssetDatabase.LoadAssetAtPath<SwordSlashVfxPreset>("Assets/Settings/VFX/HitSlash_Default.asset");

            try
            {
                hitVfx.ConfigureTemplates(hitDefaultPreset, null, null, null, null, null, hitImpactMat);

                var profiles = new (SwordSlashDirectionProfile prof, bool mirror)[]
                {
                    (SwordSlashDirectionProfile.Horizontal, false),
                    (SwordSlashDirectionProfile.Horizontal, true),
                    (SwordSlashDirectionProfile.DiagonalAscending, false),
                    (SwordSlashDirectionProfile.DiagonalDescending, true),
                    (SwordSlashDirectionProfile.Vertical, false),
                    (SwordSlashDirectionProfile.ForwardThrust, false)
                };

                Vector3 exactHitPoint = target.transform.TransformPoint(new Vector3(0.18f, 1.38f, -0.22f));
                Vector3 targetLocalHit = target.transform.InverseTransformPoint(exactHitPoint);

                for (int i = 0; i < profiles.Length; i++)
                {
                    mainVfx.ClearAll();
                    hitVfx.ClearAll();
                    int swingId = 1200 + i;

                    var swingReq = new SwordSlashRequest
                    {
                        AnchorTransform = attacker.transform,
                        LocalOriginOffset = new Vector3(0f, 1.15f, 0.25f),
                        DirectionProfile = profiles[i].prof,
                        MirrorDirection = profiles[i].mirror,
                        SwingId = swingId,
                        Radius = 1.65f,
                        DurationSec = 0.22f,
                        Settings = SwordSlashSettings.CreateForStyle(SwordSlashStyleKind.PlayerAzure)
                    };
                    Assert.IsTrue(mainVfx.PlaySlash(in swingReq));
                    Assert.IsTrue(mainVfx.TryGetSwingOrientation(swingId, out Quaternion mainRot, out bool mainCw, out SwordSlashDirectionProfile mainProf));

                    var hitCtx = new SwordSlashHitContext
                    {
                        AttackerId = attacker.GetInstanceID(),
                        SwingId = swingId,
                        TargetId = target.GetInstanceID(),
                        TargetTransform = target.transform,
                        HitPoint = exactHitPoint,
                        TargetAimPoint = target.transform.position + Vector3.up * 0.90f,
                        HitNormal = Vector3.back,
                        AttackDirection = Vector3.right,
                        DamageDealt = 25f,
                        Accepted = true,
                        ViewCamera = cam,
                        HasMainSwingOrientation = true,
                        MainSwingWorldRot = mainRot,
                        MainSwingClockwise = mainCw,
                        MainSwingDirectionProfile = mainProf
                    };
                    Assert.IsTrue(hitVfx.PlayAtHit(in hitCtx));

                    Vector3 mainDirWS = mainProf == SwordSlashDirectionProfile.ForwardThrust
                        ? (mainRot * Vector3.forward)
                        : (mainCw ? (mainRot * Vector3.right) : (mainRot * Vector3.left));
                    Vector3 expectedScreenDir = (cam.transform.right * Vector3.Dot(mainDirWS, cam.transform.right) +
                                                 cam.transform.up * Vector3.Dot(mainDirWS, cam.transform.up)).normalized;

                    // Sample across full lifecycle (strike-in, peak, linger, fade) + mid-flight target recoil
                    float[] stepDts = { 0.05f, 0.0956f, 0.16f, 0.14f };
                    for (int s = 0; s < stepDts.Length; s++)
                    {
                        if (s == 2)
                        {
                            // Simulate heavy target knockback/recoil displacement mid-effect
                            target.transform.position += new Vector3(-0.85f, 0.04f, 0.65f);
                        }
                        hitVfx.StepVfx(stepDts[s]);

                        Assert.IsTrue(hitVfx.TryGetActiveHitTargetSpaceState(0, out bool anchoredOS, out Transform anchorT, out Vector3 localOS, out _, out _, out float randDeg));
                        Assert.IsTrue(hitVfx.TryGetActiveImpactState(0, out Vector3 anchorWS, out _, out _, out Vector3 leftEndWS, out Vector3 rightEndWS, out _, out _));

                        Vector3 expectedCenterWS = target.transform.TransformPoint(targetLocalHit);
                        Vector3 geometricMidpointWS = (leftEndWS + rightEndWS) * 0.5f;
                        float leftHalfLen = Vector3.Distance(expectedCenterWS, leftEndWS);
                        float rightHalfLen = Vector3.Distance(expectedCenterWS, rightEndWS);

                        Assert.IsTrue(anchoredOS);
                        Assert.AreSame(target.transform, anchorT);
                        Assert.Less(Vector3.Distance(localOS, targetLocalHit), 1e-4f);
                        Assert.AreEqual(0f, randDeg, 1e-5f, "Zero random angle jitter allowed.");
                        Assert.Less(Vector3.Distance(anchorWS, expectedCenterWS), 1e-4f, $"Profile {i} step {s}: pivot must stay on exact target-local HitPoint.");
                        Assert.Less(Vector3.Distance(geometricMidpointWS, expectedCenterWS), 1e-4f,
                            $"Profile {i} step {s}: geometric midpoint of straight impact line must align directly with HitPoint (not offset from first endpoint).");
                        Assert.AreEqual(leftHalfLen, rightHalfLen, 1e-4f,
                            $"Profile {i} step {s}: left and right halves must extend symmetrically around HitPoint.");
                        Assert.Less(Vector3.Angle((rightEndWS - leftEndWS).normalized, expectedScreenDir), 0.5f,
                            $"Profile {i} step {s}: straight impact line angle must match Main Swing Slash direction.");
                    }

                    // Restore target position for next profile
                    target.transform.position = new Vector3(2.8f, 0f, 1.4f);
                }
            }
            finally
            {
                Object.DestroyImmediate(attacker);
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(camGo);
            }
        }
    }
}
