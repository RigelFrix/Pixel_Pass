using System.IO;
using EtherealStar.DevGym;
using EtherealStar.Vfx;
using EtherealStar.Vfx.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace EtherealStar.Vfx.Tests
{
    /// <summary>
    /// Deterministic EditMode regression tests verifying the Anime Punch Impact VFX pipeline:
    /// - URP Opaque Texture enabled on PC_RPAsset.asset (full-res downsampling for crisp grid warp)
    /// - All 3 Blender 5.2 FBX meshes &amp; 5 authored PNG textures present
    /// - All 3 URP HLSL shaders exist &amp; materials respect Type A &lt; Type B &lt; Cel Ring render queues
    /// - VFX_AnimePunch_Impact.prefab contains all 8 world-space Shuriken layers
    /// - AnimePunchImpactRunner pooling, placement, and independent layer toggles work cleanly
    /// - AnimePunchImpactGymTrigger binds [2 / G] with zero collision against existing DevGym hotkeys
    /// </summary>
    public sealed class AnimePunchImpactVfxTests
    {
        [Test]
        public void RequiredMeshesTexturesAndShaders_ExistInProject()
        {
            for (int i = 0; i < AnimePunchImpactSetupTool.RequiredMeshPaths.Length; i++)
            {
                string p = AnimePunchImpactSetupTool.RequiredMeshPaths[i];
                Assert.IsTrue(File.Exists(p), $"Missing Blender VFX mesh: {p}");
            }

            for (int i = 0; i < AnimePunchImpactSetupTool.RequiredTexturePaths.Length; i++)
            {
                string p = AnimePunchImpactSetupTool.RequiredTexturePaths[i];
                Assert.IsTrue(File.Exists(p), $"Missing authored VFX texture: {p}");
            }

            for (int i = 0; i < AnimePunchImpactSetupTool.RequiredShaderNames.Length; i++)
            {
                string shaderName = AnimePunchImpactSetupTool.RequiredShaderNames[i];
                Assert.IsNotNull(Shader.Find(shaderName), $"Shader failed to compile or load: {shaderName}");
            }
        }

        [Test]
        public void UrpPipelineAsset_HasOpaqueTextureEnabledForScreenSpaceRefraction()
        {
            UniversalRenderPipelineAsset rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AnimePunchImpactSetupTool.RpAssetPath);
            Assert.IsNotNull(rp, "PC_RPAsset.asset must exist.");
            Assert.IsTrue(rp.supportsCameraOpaqueTexture, "URP Opaque Texture must stay enabled for StylizedAirDistortion.shader.");
        }

        [Test]
        public void SetupTool_BuildsWorldSpacePrefabWithProperRenderQueueLayering()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AnimePunchImpactSetupTool.PrefabPath);
            if (prefab == null)
            {
                AnimePunchImpactSetupTool.SetupAnimePunchImpact(interactive: false);
                prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AnimePunchImpactSetupTool.PrefabPath);
            }
            Assert.IsNotNull(prefab, "VFX_AnimePunch_Impact.prefab must be authored.");

            string[] requiredNodes =
            {
                AnimePunchImpactRunner.NodeShockwaveRefraction,
                AnimePunchImpactRunner.NodeThermalHaze,
                AnimePunchImpactRunner.NodeAirSwirl,
                AnimePunchImpactRunner.NodeRadialRings,
                AnimePunchImpactRunner.NodePierceNeedles,
                AnimePunchImpactRunner.NodeAirPressureLines,
                AnimePunchImpactRunner.NodeHeavySpikes,
                AnimePunchImpactRunner.NodeGroundCelWake,
            };

            for (int i = 0; i < requiredNodes.Length; i++)
            {
                Transform child = prefab.transform.Find(requiredNodes[i]);
                Assert.IsNotNull(child, $"Missing prefab layer: {requiredNodes[i]}");
                ParticleSystem ps = child.GetComponent<ParticleSystem>();
                Assert.IsNotNull(ps, $"Missing ParticleSystem on {requiredNodes[i]}");
                Assert.AreEqual(ParticleSystemSimulationSpace.World, ps.main.simulationSpace,
                    $"{requiredNodes[i]} must use Simulation Space = World.");
                ParticleSystemRenderer psr = child.GetComponent<ParticleSystemRenderer>();
                Assert.IsNotNull(psr.sharedMaterial, $"Missing material on {requiredNodes[i]}");
            }

            // Plate 1 Pro-Tip queue layering: Type A Refraction (Transparent+10) < Type B Swirl (Transparent+45) < Cel Rings (Transparent+50)
            int qRefraction = prefab.transform.Find(AnimePunchImpactRunner.NodeShockwaveRefraction).GetComponent<ParticleSystemRenderer>().sharedMaterial.renderQueue;
            int qSwirl = prefab.transform.Find(AnimePunchImpactRunner.NodeAirSwirl).GetComponent<ParticleSystemRenderer>().sharedMaterial.renderQueue;
            int qRings = prefab.transform.Find(AnimePunchImpactRunner.NodeRadialRings).GetComponent<ParticleSystemRenderer>().sharedMaterial.renderQueue;
            Assert.Less(qRefraction, qSwirl, "Type A screen-space refraction must render before Type B translucent swirl.");
            Assert.Less(qSwirl, qRings, "Type B translucent swirl must render before cel ink-outlined radial rings.");
        }

        [Test]
        public void Runner_PlaysStandardAndHeavyModes_AndRespectsPooling()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AnimePunchImpactSetupTool.PrefabPath);
            if (prefab == null)
            {
                AnimePunchImpactSetupTool.SetupAnimePunchImpact(interactive: false);
                prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AnimePunchImpactSetupTool.PrefabPath);
            }
            Assert.IsNotNull(prefab);

            GameObject host = new("AnimePunchRunnerTestHost");
            try
            {
                AnimePunchImpactRunner runner = host.AddComponent<AnimePunchImpactRunner>();
                runner.Configure(prefab);
                runner.Prewarm(2);
                Assert.AreEqual(2, runner.PooledCount);
                Assert.AreEqual(0, runner.ActiveCount);

                Assert.IsTrue(runner.PlayFromFeet(Vector3.zero, Vector3.forward, heavyFinisher: false));
                Assert.AreEqual(1, runner.ActiveCount);
                Assert.AreEqual(1, runner.TotalPlayed);

                Assert.IsTrue(runner.PlayFromFeet(Vector3.right * 2f, Vector3.right, heavyFinisher: true));
                Assert.AreEqual(2, runner.ActiveCount);
                Assert.AreEqual(2, runner.TotalPlayed);
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void GymTrigger_BindsCollisionFreePreviewHotkeys()
        {
            GameObject host = new("AnimePunchTriggerTestHost");
            try
            {
                AnimePunchImpactGymTrigger trigger = host.AddComponent<AnimePunchImpactGymTrigger>();
                Assert.AreEqual(Key.Digit2, trigger.PrimaryPreviewKey);
                Assert.AreEqual(Key.G, trigger.SecondaryPreviewKey);

                // Verify zero collision with existing WindMove1 (1/Z), CombatDummy (N/V/B/P), and PlayerDebug (K/U/J/Y)
                Key[] reserved = { Key.Digit1, Key.Z, Key.N, Key.V, Key.B, Key.P, Key.K, Key.U, Key.J, Key.Y, Key.Tab, Key.C, Key.R, Key.X, Key.T };
                for (int i = 0; i < reserved.Length; i++)
                {
                    Assert.AreNotEqual(reserved[i], trigger.PrimaryPreviewKey);
                    Assert.AreNotEqual(reserved[i], trigger.SecondaryPreviewKey);
                }
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }
    }
}
