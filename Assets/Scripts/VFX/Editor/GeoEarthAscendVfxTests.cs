using EtherealStar.Boss;
using EtherealStar.Boss.Editor;
using EtherealStar.Vfx;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EtherealStar.Vfx.Tests
{
    public sealed class GeoEarthAscendVfxTests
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
        public void GeoEarthAscendVfx_ProgressivelyAscendsWaveRowsCracksEarthEruptsCraterAndFadesCleanly()
        {
            var vfx = new GeoEarthAscendVfx();
            GeoEarthAscendSettings settings = GeoEarthAscendSettings.Default;

            try
            {
                vfx.TriggerEarthAscend(
                    originPos: Vector3.zero,
                    targetCentre: new Vector3(0f, 0f, 4.2f),
                    targetNormal: Vector3.up,
                    eruptionRadius: 1.15f,
                    eruptionHeight: 2.15f,
                    travelDuration: 0.40f,
                    groundSampler: FlatGroundSampler,
                    settings: in settings);

                Assert.IsTrue(vfx.HasActiveEffects);
                Assert.AreEqual(1, vfx.TotalTriggers);

                // Early stomp plant (t=0.05s): foot origin slabs, ground crack fissure, and initial wave row emerge
                vfx.SyncPrimaryCombatClock(0.05f, 0f, 1f);
                vfx.StepAndRender(0.05f, in settings, activeCam: null);
                Assert.IsTrue(vfx.HasActiveGroundCracks, "Earth crack fissure must open immediately on stomp plant.");
                Assert.GreaterOrEqual(vfx.ActiveFootSlabCount, 6, "Stomp foot origin must heave a ring of Voronoi slabs.");
                int earlyWaveCount = vfx.ActiveWaveSlabCount;

                // Mid-travel (t=0.30s): progressive arched seismic wave rows ascend upward across corridor + telegraph pebbles hover
                for (int step = 0; step < 5; step++)
                {
                    float t = 0.10f + step * 0.05f;
                    vfx.SyncPrimaryCombatClock(t, 0f, 1f);
                    vfx.StepAndRender(0.05f, in settings, activeCam: null);
                }
                Assert.Greater(vfx.ActiveWaveSlabCount, earlyWaveCount,
                    "Traveling seismic wave must progressively raise additional rock rows across the ground.");
                Assert.Greater(vfx.MaxWaveSlabElevation, 0.35f,
                    "Ascending seismic wave slabs must visibly lift upward out of the earth.");
                Assert.GreaterOrEqual(vfx.ActivePebbleCount, 8,
                    "Telegraph & wave-crest pebbles must lift during seismic travel.");

                // Eruption Impact (t=0.46s, spikeRise=1.0): full crater collar + ascending monolith spires + ballistic shard burst!
                vfx.SyncPrimaryCombatClock(0.46f, 1f, 1f);
                vfx.StepAndRender(0.06f, in settings, activeCam: null);
                Assert.GreaterOrEqual(vfx.ActiveCraterSlabCount, 10,
                    "Target impact must erupt a circular crater collar of Voronoi slabs.");
                Assert.GreaterOrEqual(vfx.ActiveAscendSpireCount, 7,
                    "Target impact must ascend jagged faceted monolith spires.");
                Assert.GreaterOrEqual(vfx.MaxSpireElevation, 2.0f,
                    "Peak earth-ascend monolith height must match eruptionHeight.");
                Assert.GreaterOrEqual(vfx.ActivePebbleCount, 20,
                    "Target impact must launch ballistic faceted pebbles.");
                Assert.GreaterOrEqual(vfx.ActiveDustCount, 4,
                    "Target impact must emit restrained warm terracotta dust puffs.");

                // Second overlapping trigger while first fades cleanly (verifies 2-slot zero-GC ring)
                vfx.TriggerEarthAscend(
                    originPos: new Vector3(1.5f, 0f, 0f),
                    targetCentre: new Vector3(1.5f, 0f, 3.8f),
                    targetNormal: Vector3.up,
                    eruptionRadius: 1.15f,
                    eruptionHeight: 2.15f,
                    travelDuration: 0.40f,
                    groundSampler: FlatGroundSampler,
                    settings: in settings);
                Assert.AreEqual(2, vfx.TotalTriggers);

                vfx.ReleasePrimaryToAutonomousFade();
                for (int i = 0; i < 120; i++)
                {
                    vfx.StepAndRender(0.04f, in settings, activeCam: null);
                }
                Assert.IsFalse(vfx.HasActiveEffects,
                    "All ground cracks, slabs, spires, pebbles, and dust must settle and deactivate cleanly.");
            }
            finally
            {
                vfx.Dispose();
            }
        }

        [Test]
        public void ColossusBoss_StompOnlyDrill_DrivesGeoEarthAscendVfxWhilePreservingExactHitTiming()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ColossusBossSetupTool.BossPrefabPath);
            Assert.IsNotNull(prefab);

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            GameObject boss = Object.Instantiate(prefab);
            GameObject player = new("GeoStompTestTarget");
            ColossusBossConfig cfg = ScriptableObject.CreateInstance<ColossusBossConfig>();

            try
            {
                floor.transform.localScale = new Vector3(24f, 1f, 24f);
                floor.transform.position = Vector3.down * 0.5f;
                boss.transform.localScale = Vector3.one * 1.95f;
                player.transform.position = Vector3.forward * 3.2f;
                Physics.SyncTransforms();

                cfg.drill = RegentDrill.StompOnly;
                cfg.enableSeismicWaveVfx = false;
                cfg.enableGeoEarthAscendVfx = true;
                var beat = new RegentStrike(RegentAttack.RiftStomp, cfg, false);

                ColossusBossController ctrl = boss.GetComponent<ColossusBossController>();
                ctrl.Configure(cfg, null, null);
                var so = new SerializedObject(ctrl);
                so.FindProperty("playerTarget").objectReferenceValue = player.transform;
                so.ApplyModifiedPropertiesWithoutUndo();

                int hits = 0;
                ctrl.OnHitPlayer += (_, _) => hits++;

                bool sawWaveAscend = false;
                bool sawEruptionAscend = false;

                for (int frame = 0; frame < 60; frame++)
                {
                    ctrl.StepBoss(1f / 30f, frame / 30f);
                    if (ctrl.PunchTime < beat.Impact) Assert.AreEqual(0, hits, "Stomp must not damage player before Impact.");

                    GeoEarthAscendVfx vfx = ctrl.EarthAscendVfx;
                    if (vfx != null && vfx.HasActiveEffects)
                    {
                        if (vfx.ActiveWaveSlabCount > 0 && vfx.HasActiveGroundCracks) sawWaveAscend = true;
                        if (vfx.ActiveAscendSpireCount >= 5 && vfx.ActiveCraterSlabCount >= 8) sawEruptionAscend = true;
                    }
                }

                Assert.IsTrue(sawWaveAscend, "Boss RiftStomp must drive rising beveled seismic wave slabs & earth cracks during travel.");
                Assert.IsTrue(sawEruptionAscend, "Boss RiftStomp must erupt crater collar slabs & ascending monolith spires at Impact.");
                Assert.AreEqual(1, hits, "Reworked stomp visual must preserve exact single-hit combat timing.");
            }
            finally
            {
                Object.DestroyImmediate(boss);
                Object.DestroyImmediate(player);
                Object.DestroyImmediate(floor);
                Object.DestroyImmediate(cfg);
            }
        }
    }
}
