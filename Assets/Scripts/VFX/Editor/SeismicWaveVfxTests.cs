using EtherealStar.Boss;
using EtherealStar.Boss.Editor;
using EtherealStar.Vfx;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EtherealStar.Vfx.Tests
{
    public sealed class SeismicWaveVfxTests
    {
        private static bool FlatGroundSampler(Vector3 pos, float probeScale, out Vector3 point, out Vector3 normal)
        {
            point = new Vector3(pos.x, 0f, pos.z);
            normal = Vector3.up;
            return true;
        }

        [Test]
        public void GeoRockMeshKit_BuildsCleanBeveledVoronoiSlabsSpiresAndPebbles()
        {
            var kit = new GeoRockMeshKit();
            try
            {
                for (int i = 0; i < kit.SlabMeshes.Length; i++)
                {
                    Mesh m = kit.SlabMeshes[i];
                    Assert.IsNotNull(m, $"Slab mesh {i} must not be null.");
                    Assert.GreaterOrEqual(m.vertexCount, 30);
                    Assert.GreaterOrEqual(m.triangles.Length, 90);
                    Assert.Less(m.bounds.min.y, -0.20f, "Slab must anchor below y=0 so rising plates never float.");
                    Assert.Greater(m.bounds.max.y, 0.90f);

                    Color[] cols = m.colors;
                    Assert.AreEqual(m.vertexCount, cols.Length);
                    bool hasFlatFace = false;
                    bool hasBevelRidge = false;
                    bool hasBasalEmber = false;
                    for (int v = 0; v < cols.Length; v++)
                    {
                        if (cols[v].r < 0.05f) hasFlatFace = true;
                        if (cols[v].r > 0.90f) hasBevelRidge = true;
                        if (cols[v].a > 0.80f) hasBasalEmber = true;
                    }
                    Assert.IsTrue(hasFlatFace, $"Slab {i} must preserve clean flat stone faces (color.r=0).");
                    Assert.IsTrue(hasBevelRidge, $"Slab {i} must carry crisp 3D bevel highlight ridges (color.r=1).");
                    Assert.IsTrue(hasBasalEmber, $"Slab {i} must encode basal molten ember fracture weights (color.a).");
                }

                for (int i = 0; i < kit.SpireMeshes.Length; i++)
                {
                    Mesh m = kit.SpireMeshes[i];
                    Assert.IsNotNull(m, $"Spire mesh {i} must not be null.");
                    Assert.Less(m.bounds.min.y, -0.18f);
                    Assert.GreaterOrEqual(m.bounds.max.y, 0.98f);
                }

                for (int i = 0; i < kit.PebbleMeshes.Length; i++)
                {
                    Mesh m = kit.PebbleMeshes[i];
                    Assert.IsNotNull(m, $"Pebble mesh {i} must not be null.");
                    Assert.GreaterOrEqual(m.triangles.Length, 48);
                }
            }
            finally
            {
                kit.Dispose();
            }
        }

        [Test]
        public void GeoRockMeshKit_RubbleMeshes_AreLowChunkyFacetedGroundedAndZeroEmber()
        {
            var kit = new GeoRockMeshKit();
            try
            {
                Assert.AreEqual(3, kit.RubbleMeshes.Length);
                for (int i = 0; i < kit.RubbleMeshes.Length; i++)
                {
                    Mesh m = kit.RubbleMeshes[i];
                    Assert.IsNotNull(m, $"Rubble mesh {i} must not be null.");
                    Assert.GreaterOrEqual(m.vertexCount, 30);
                    Assert.GreaterOrEqual(m.triangles.Length, 90);
                    Assert.Less(m.bounds.min.y, -0.20f, "Rubble chunk must extend below y=0 so lifting chunks never float.");
                    Assert.LessOrEqual(m.bounds.max.y, 1.02f, "Rubble chunk must stay low and chunky, never spire-shaped.");

                    Color[] cols = m.colors;
                    Assert.AreEqual(m.vertexCount, cols.Length);
                    for (int v = 0; v < cols.Length; v++)
                    {
                        Assert.AreEqual(0f, cols[v].a, 1e-4f, "Seismic Wave rubble meshes must carry zero ember seam weight.");
                    }
                }
            }
            finally
            {
                kit.Dispose();
            }
        }

        [Test]
        public void SeismicWaveVfx_FullFivePhaseTimeline_WedgeAspect_TwoMassGap_LowHeight_ZeroGlow_AndCleanDissipate()
        {
            var vfx = new SeismicWaveVfx();
            SeismicWaveSettings settings = SeismicWaveSettings.Default;

            try
            {
                vfx.TriggerSeismicWave(
                    originPos: Vector3.zero,
                    targetPos: new Vector3(0f, 0f, 3.6f),
                    fallbackForward: Vector3.forward,
                    referenceRadius: 1.15f,
                    groundSampler: FlatGroundSampler,
                    settings: in settings);

                Assert.IsTrue(vfx.HasActiveEffects);
                Assert.AreEqual(1, vfx.TotalTriggers);
                Assert.IsFalse(vfx.UsesSpireMeshes, "Seismic Wave must never use tall stone spires.");
                Assert.AreEqual(0f, vfx.MaxEmissiveIntensityObserved, 1e-6f, "Seismic Wave must have zero emissive energy.");

                // Overall shape: elongated triangular wedge, narrow at origin, wider at front, length 1.5x..2.0x peak front width
                float aspectRatio = vfx.CurrentWedgeLength / Mathf.Max(0.001f, vfx.CurrentWedgePeakFrontWidth);
                Assert.GreaterOrEqual(aspectRatio, 1.50f, $"Wedge length/width ratio must be >= 1.5x (got {aspectRatio:F2}).");
                Assert.LessOrEqual(aspectRatio, 2.00f, $"Wedge length/width ratio must be <= 2.0x (got {aspectRatio:F2}).");
                Assert.GreaterOrEqual(vfx.CurrentWedgePeakFrontWidth, vfx.CurrentWedgeOriginWidth * 2.8f,
                    "Traveling front must widen substantially compared to the narrow origin.");

                float dt = 0.025f; // 50 steps across 1.25s => 2% normalized age per step
                float peakElevationOverall = 0f;

                // Phase 1: 0%..10% Origin burst (step to u = 0.06)
                for (int i = 0; i < 3; i++) vfx.StepAndRender(dt, in settings, activeCam: null);
                int originChunkCount = vfx.ActiveMainChunkCount;
                float originFootprintLen = vfx.CurrentVisibleFootprintLength;
                Assert.GreaterOrEqual(originChunkCount, 4, "0%-10% Origin burst must pop a compact cluster of chunks.");
                Assert.Less(originFootprintLen, vfx.CurrentWedgeLength * 0.36f, "Origin burst footprint must remain compact before expansion.");
                Assert.GreaterOrEqual(vfx.ActiveDustPuffCount, 3, "Origin burst must emit soft tan dust puffs around base.");
                Assert.GreaterOrEqual(vfx.ActivePebbleCount, 3, "Origin burst must pop tiny pebbles upward and outward.");

                // Phase 2: 10%..35% Wedge eruption and forward propagation (step to u = 0.26)
                for (int i = 0; i < 10; i++)
                {
                    vfx.StepAndRender(dt, in settings, activeCam: null);
                    peakElevationOverall = Mathf.Max(peakElevationOverall, vfx.MaxActiveChunkElevation);
                }
                int midPropChunkCount = vfx.ActiveMainChunkCount;
                float midPropLen = vfx.CurrentVisibleFootprintLength;
                float midPropFrontW = vfx.CurrentVisibleFrontWidth;
                Assert.Greater(midPropChunkCount, originChunkCount + 12,
                    "10%-35% Wedge propagation must progressively erupt many staggered rock chunks.");
                Assert.Greater(midPropLen, originFootprintLen * 1.8f,
                    "Wedge propagation must advance forward along the ground.");
                Assert.Greater(midPropFrontW, vfx.CurrentVisibleOriginWidth * 1.35f,
                    "Wedge footprint must widen as it travels forward.");

                // Phase 3: 35%..60% Leading crest and trailing mass separated by brief dark gap (step to u = 0.48)
                for (int i = 0; i < 11; i++)
                {
                    vfx.StepAndRender(dt, in settings, activeCam: null);
                    peakElevationOverall = Mathf.Max(peakElevationOverall, vfx.MaxActiveChunkElevation);
                }
                Assert.GreaterOrEqual(vfx.ActiveMainChunkCount, 45,
                    $"35%-60% peak wedge must display dozens of dense broken rock chunks (got {vfx.ActiveMainChunkCount}).");
                Assert.GreaterOrEqual(vfx.ActiveLargeSlabCount, 14,
                    "Peak wedge must include larger flat stone slabs near center and crest.");
                Assert.GreaterOrEqual(vfx.ActiveSmallChunkCount, 14,
                    "Peak wedge must include smaller irregular angular rocks along perimeter and flanks.");
                Assert.Greater(vfx.LeadingCrestMeanElevation, vfx.MidGapMeanElevation * 1.65f,
                    $"Leading crest ({vfx.LeadingCrestMeanElevation:F3}m) must rise well above the brief dark gap ({vfx.MidGapMeanElevation:F3}m).");
                Assert.Greater(vfx.TrailingMassMeanElevation, vfx.MidGapMeanElevation * 1.20f,
                    $"Trailing rubble mass ({vfx.TrailingMassMeanElevation:F3}m) must read distinctly behind the dark gap ({vfx.MidGapMeanElevation:F3}m).");
                float crestPeakElev = vfx.MaxActiveChunkElevation;
                Assert.LessOrEqual(peakElevationOverall, 0.96f,
                    $"Wave must stay low and ground-hugging like broken pavement, never a wall or tall spikes (got {peakElevationOverall:F2}m).");

                // Phase 4: 60%..80% Spread and settle (step to u = 0.72)
                for (int i = 0; i < 12; i++) vfx.StepAndRender(dt, in settings, activeCam: null);
                Assert.Less(vfx.MaxActiveChunkElevation, crestPeakElev * 0.78f,
                    $"60%-80% Settle phase must lower and flatten chunks into a low rubble patch (peak {crestPeakElev:F2}m -> settle {vfx.MaxActiveChunkElevation:F2}m).");
                Assert.GreaterOrEqual(vfx.ActiveDustMoteCount, 6,
                    "Settle phase must release faint pale dust motes for the dissipation tail.");

                // Phase 5a: 80%..100% Dissipate (step to u = 0.92)
                for (int i = 0; i < 10; i++) vfx.StepAndRender(dt, in settings, activeCam: null);
                Assert.LessOrEqual(vfx.ActiveLargeSlabCount, 6,
                    $"Large slabs must sink and shrink away during 80%-100% dissipate (remaining: {vfx.ActiveLargeSlabCount}).");
                Assert.GreaterOrEqual(vfx.ActiveDustMoteCount + vfx.ActivePebbleCount, 1,
                    "Tiny settled pebbles or faint pale dust motes should linger briefly in the final dissipation tail.");

                // Phase 5b: Past 100% -> Complete clean removal with zero permanent rubble pile
                for (int i = 0; i < 10; i++) vfx.StepAndRender(dt, in settings, activeCam: null);
                Assert.IsFalse(vfx.HasActiveEffects, "No permanent rubble pile or active VFX may remain after 100%.");
                Assert.AreEqual(0, vfx.ActiveMainChunkCount);
                Assert.AreEqual(0, vfx.ActivePebbleCount);
                Assert.AreEqual(0, vfx.ActiveDustPuffCount);
                Assert.AreEqual(0, vfx.ActiveDustMoteCount);
            }
            finally
            {
                vfx.Dispose();
            }
        }

        [Test]
        public void ColossusBoss_DefaultConfig_DrivesWorldSpaceSeismicWaveVfx_WhilePreservingExactStompHitTiming()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ColossusBossSetupTool.BossPrefabPath);
            ColossusBossConfig defaultCfg = AssetDatabase.LoadAssetAtPath<ColossusBossConfig>(ColossusBossSetupTool.BossConfigPath);
            Assert.IsNotNull(prefab);
            Assert.IsNotNull(defaultCfg);
            Assert.IsTrue(defaultCfg.enableSeismicWaveVfx, "DefaultColossusBossConfig must enable Seismic Wave VFX for RiftStomp.");
            Assert.IsNotNull(defaultCfg.seismicWavePreset, "DefaultColossusBossConfig must wire SeismicWave_BossStomp.asset.");
            Assert.AreEqual("SeismicWave_BossStomp", defaultCfg.seismicWavePreset.name);

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            GameObject boss = Object.Instantiate(prefab);
            GameObject player = new("SeismicWaveStompTarget");
            ColossusBossConfig testCfg = Object.Instantiate(defaultCfg);

            try
            {
                floor.transform.localScale = new Vector3(28f, 1f, 28f);
                floor.transform.position = Vector3.down * 0.5f;
                boss.transform.localScale = Vector3.one * 1.95f;
                player.transform.position = Vector3.forward * 3.2f;
                Physics.SyncTransforms();

                testCfg.drill = RegentDrill.StompOnly;
                var beat = new RegentStrike(RegentAttack.RiftStomp, testCfg, false);

                ColossusBossController ctrl = boss.GetComponent<ColossusBossController>();
                ctrl.Configure(testCfg, null, null);
                var so = new SerializedObject(ctrl);
                so.FindProperty("playerTarget").objectReferenceValue = player.transform;
                so.ApplyModifiedPropertiesWithoutUndo();

                int hits = 0;
                ctrl.OnHitPlayer += (_, _) => hits++;

                bool launched = false;
                Vector3 castOrigin = Vector3.zero;
                Vector3 castDir = Vector3.zero;
                int peakChunks = 0;
                float maxElev = 0f;

                for (int frame = 0; frame < 68; frame++)
                {
                    ctrl.StepBoss(1f / 30f, frame / 30f);
                    if (ctrl.PunchTime < beat.Impact)
                    {
                        Assert.AreEqual(0, hits, "Stomp must not damage player before beat.Impact.");
                    }

                    SeismicWaveVfx wave = ctrl.SeismicWaveVfx;
                    if (wave != null && wave.HasActiveEffects)
                    {
                        if (!launched)
                        {
                            launched = true;
                            castOrigin = wave.PrimaryOriginPos;
                            castDir = wave.PrimaryTravelDirection;
                        }
                        else
                        {
                            // World-space independence: move and turn the boss after launch and confirm wave stays locked in world space
                            if (frame == 45)
                            {
                                boss.transform.position += new Vector3(4.5f, 0f, -3.0f);
                                boss.transform.rotation = Quaternion.Euler(0f, 135f, 0f);
                            }
                            Assert.Less(Vector3.Distance(castOrigin, wave.PrimaryOriginPos), 1e-4f,
                                "Seismic Wave origin must stay anchored in world space after cast.");
                            Assert.Less(Vector3.Angle(castDir, wave.PrimaryTravelDirection), 0.01f,
                                "Seismic Wave travel direction must stay fixed at cast time.");
                        }

                        peakChunks = Mathf.Max(peakChunks, wave.ActiveMainChunkCount);
                        maxElev = Mathf.Max(maxElev, wave.MaxActiveChunkElevation);
                    }
                }

                Assert.IsTrue(launched, "Boss RiftStomp must launch the new SeismicWaveVfx.");
                Assert.GreaterOrEqual(peakChunks, 40, $"Boss Seismic Wave must erupt dozens of broken rock chunks (peak {peakChunks}).");
                Assert.LessOrEqual(maxElev, 0.96f, $"Boss Seismic Wave must stay low and ground-hugging (peak {maxElev:F2}m).");
                Assert.AreEqual(1, hits, "Reworked Boss ground attack must preserve exact single-hit combat timing.");
            }
            finally
            {
                Object.DestroyImmediate(boss);
                Object.DestroyImmediate(player);
                Object.DestroyImmediate(floor);
                Object.DestroyImmediate(testCfg);
            }
        }
    }
}
