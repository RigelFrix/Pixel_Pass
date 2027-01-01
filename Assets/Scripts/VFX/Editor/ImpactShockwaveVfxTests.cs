using System.Collections.Generic;
using EtherealStar.Combat;
using EtherealStar.Locomotion;
using EtherealStar.Vfx;
using EtherealStar.Vfx.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace EtherealStar.Vfx.Tests
{
    /// <summary>
    /// Verification tests for the 9-layer Anime Impact Shockwave Hit VFX and keyboard-bound
    /// 3-hit kick combo confirmed-hit integration.
    /// </summary>
    public sealed class ImpactShockwaveVfxTests
    {
        [OneTimeSetUp]
        public void EnsureSetupReady()
        {
            if (!System.IO.File.Exists(ImpactShockwaveSetupTool.RootDir + "/.impact-shockwave-v2") ||
                AssetDatabase.LoadAssetAtPath<GameObject>(ImpactShockwaveSetupTool.PrefabPath) == null ||
                AssetDatabase.LoadAssetAtPath<ImpactShockwavePreset>(ImpactShockwaveSetupTool.LightPresetPath) == null ||
                AssetDatabase.LoadAssetAtPath<ImpactShockwavePreset>(ImpactShockwaveSetupTool.MediumPresetPath) == null ||
                AssetDatabase.LoadAssetAtPath<ImpactShockwavePreset>(ImpactShockwaveSetupTool.HeavyPresetPath) == null)
            {
                ImpactShockwaveSetupTool.SetupImpactShockwave(interactive: false);
            }
        }

        [Test]
        public void SignOff_ShadersTexturesAndPresetsReady()
        {
            foreach (string shaderName in ImpactShockwaveSetupTool.RequiredShaderNames)
            {
                Shader shader = Shader.Find(shaderName);
                Assert.IsNotNull(shader, $"Missing shader: {shaderName}");
                Assert.IsFalse(ShaderUtil.ShaderHasError(shader), $"Shader compiled with errors: {shaderName}");
            }

            foreach (string texPath in ImpactShockwaveSetupTool.RequiredTexturePaths)
            {
                Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
                Assert.IsNotNull(tex, $"Missing authored shockwave texture: {texPath}");
                Assert.GreaterOrEqual(tex.width, 256);
            }

            ImpactShockwavePreset lightP = AssetDatabase.LoadAssetAtPath<ImpactShockwavePreset>(ImpactShockwaveSetupTool.LightPresetPath);
            ImpactShockwavePreset medP = AssetDatabase.LoadAssetAtPath<ImpactShockwavePreset>(ImpactShockwaveSetupTool.MediumPresetPath);
            ImpactShockwavePreset heavyP = AssetDatabase.LoadAssetAtPath<ImpactShockwavePreset>(ImpactShockwaveSetupTool.HeavyPresetPath);
            Assert.IsNotNull(lightP);
            Assert.IsNotNull(medP);
            Assert.IsNotNull(heavyP);
            Assert.Less(lightP.WorldScale, medP.WorldScale);
            Assert.Less(medP.WorldScale, heavyP.WorldScale);
            Assert.IsFalse(lightP.UseScreenImpactFrame);
            Assert.IsTrue(heavyP.UseScreenImpactFrame);
            Assert.IsNotNull(heavyP.ScreenImpactPreset);

            foreach (ImpactShockwavePreset p in new[] { lightP, medP, heavyP })
            {
                Assert.AreEqual(ImpactShockwaveOrientationMode.CameraBillboard, p.OrientationMode, $"{p.name} must face camera flat on screen.");
                Assert.IsTrue(p.RenderOnTopOfTarget, $"{p.name} must draw on top of the struck target (ZTest Always).");
                Assert.IsTrue(p.AnchorToTargetHitArea, $"{p.name} must anchor to the struck target hit area.");
            }
        }

        [Test]
        public void SignOff_PrefabHasAllNineStaggeredLayersAndExactRingVertexStreams()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ImpactShockwaveSetupTool.PrefabPath);
            Assert.IsNotNull(prefab);

            string[] expectedLayers =
            {
                ImpactShockwaveRunner.FlashChildName,
                ImpactShockwaveRunner.HitCoreChildName,
                ImpactShockwaveRunner.InkEdgeChildName,
                ImpactShockwaveRunner.WhiteRingChildName,
                ImpactShockwaveRunner.LeadingEdgeChildName,
                ImpactShockwaveRunner.ImpactLinesChildName,
                ImpactShockwaveRunner.InkLinesChildName,
                ImpactShockwaveRunner.WhiteChipsChildName,
                ImpactShockwaveRunner.TwinklesChildName,
            };

            foreach (Transform tr in prefab.GetComponentsInChildren<Transform>(true))
            {
                Assert.AreEqual(0, GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(tr.gameObject),
                    $"Missing script on {tr.name}");
            }

            int prevQueue = 3267;
            for (int i = 0; i < expectedLayers.Length; i++)
            {
                Transform child = prefab.transform.Find(expectedLayers[i]);
                Assert.IsNotNull(child, $"Missing shockwave layer: {expectedLayers[i]}");
                ParticleSystem ps = child.GetComponent<ParticleSystem>();
                Assert.IsNotNull(ps, $"Missing ParticleSystem on {expectedLayers[i]}");
                ParticleSystemRenderer psr = child.GetComponent<ParticleSystemRenderer>();
                Assert.IsNotNull(psr.sharedMaterial, $"Missing material on {expectedLayers[i]}");
                Assert.IsFalse(ShaderUtil.ShaderHasError(psr.sharedMaterial.shader));
                Assert.AreEqual((float)UnityEngine.Rendering.CompareFunction.Always, psr.sharedMaterial.GetFloat("_ZTest"), 0.01f,
                    $"{expectedLayers[i]} must use ZTest Always for crisp on-screen hit contact overlay.");
                Assert.Greater(psr.sharedMaterial.renderQueue, prevQueue,
                    $"{expectedLayers[i]} must use strictly increasing overlay render queues (3268..3276).");
                prevQueue = psr.sharedMaterial.renderQueue;
            }

            // Verify staggered micro-delays matching ParticleFX Studio
            Assert.AreEqual(0.02f, prefab.transform.Find(ImpactShockwaveRunner.FlashChildName).GetComponent<ParticleSystem>().main.startDelay.constant, 0.005f);
            Assert.AreEqual(0.04f, prefab.transform.Find(ImpactShockwaveRunner.InkEdgeChildName).GetComponent<ParticleSystem>().main.startDelay.constant, 0.005f);
            Assert.AreEqual(0.03f, prefab.transform.Find(ImpactShockwaveRunner.WhiteChipsChildName).GetComponent<ParticleSystem>().main.startDelay.constant, 0.005f);
            Assert.AreEqual(0.05f, prefab.transform.Find(ImpactShockwaveRunner.TwinklesChildName).GetComponent<ParticleSystem>().main.startDelay.constant, 0.005f);

            // Verify heavy drag (4-5) on radial bursts
            Assert.GreaterOrEqual(prefab.transform.Find(ImpactShockwaveRunner.ImpactLinesChildName).GetComponent<ParticleSystem>().limitVelocityOverLifetime.drag.constant, 3.8f);
            Assert.GreaterOrEqual(prefab.transform.Find(ImpactShockwaveRunner.InkLinesChildName).GetComponent<ParticleSystem>().limitVelocityOverLifetime.drag.constant, 3.8f);
            Assert.GreaterOrEqual(prefab.transform.Find(ImpactShockwaveRunner.TwinklesChildName).GetComponent<ParticleSystem>().limitVelocityOverLifetime.drag.constant, 4.8f);

            // Verify exact 5 vertex streams on the 3 analytical SDF ring cards
            List<ParticleSystemVertexStream> streams = new List<ParticleSystemVertexStream>(8);
            string[] ringLayers =
            {
                ImpactShockwaveRunner.InkEdgeChildName,
                ImpactShockwaveRunner.WhiteRingChildName,
                ImpactShockwaveRunner.LeadingEdgeChildName,
            };
            foreach (string ringName in ringLayers)
            {
                ParticleSystemRenderer psr = prefab.transform.Find(ringName).GetComponent<ParticleSystemRenderer>();
                Assert.AreEqual(ImpactShockwaveSetupTool.RingShaderName, psr.sharedMaterial.shader.name);
                streams.Clear();
                psr.GetActiveVertexStreams(streams);
                CollectionAssert.AreEqual(
                    new[]
                    {
                        ParticleSystemVertexStream.Position,
                        ParticleSystemVertexStream.Normal,
                        ParticleSystemVertexStream.Color,
                        ParticleSystemVertexStream.UV,
                        ParticleSystemVertexStream.Custom1XYZW,
                    },
                    streams,
                    $"Vertex stream mismatch on {ringName}");
            }
        }

        [Test]
        public void SignOff_RunnerPoolsPlaysStepsChromaticEnvelopeAndRecycles()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ImpactShockwaveSetupTool.PrefabPath);
            ImpactShockwavePreset preset = AssetDatabase.LoadAssetAtPath<ImpactShockwavePreset>(ImpactShockwaveSetupTool.MediumPresetPath);

            GameObject host = new GameObject("ImpactShockwaveRunner_TestHost");
            try
            {
                ImpactShockwaveRunner runner = host.AddComponent<ImpactShockwaveRunner>();
                runner.ShockwavePrefab = prefab;
                runner.DefaultPreset = preset;

                Assert.IsTrue(runner.Play(new Vector3(0f, 1.2f, 2f), Vector3.back, Vector3.forward, preset, 1f));
                Assert.AreEqual(1, runner.ActiveInstanceCount);
                Assert.AreEqual(1, runner.TotalPlayedCount);

                // Step into chromatic peak (0.05s) and verify radial CA decays to 0 by 0.35s
                runner.Step(0.038f);
                Assert.Greater(runner.CurrentChromaticIntensity, 0.15f);
                for (int i = 0; i < 12; i++) runner.Step(0.035f);
                Assert.AreEqual(0f, runner.CurrentChromaticIntensity, 0.001f);

                // Step past full shockwave duration to verify pool recycling
                for (int i = 0; i < 20; i++) runner.Step(0.05f);
                Assert.AreEqual(0, runner.ActiveInstanceCount);
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void SignOff_KickComboConfirmsTargetHitTriggersShockwaveAndSkipsWhiffsAndSmashPunches()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ImpactShockwaveSetupTool.PrefabPath);
            ImpactShockwavePreset lightP = AssetDatabase.LoadAssetAtPath<ImpactShockwavePreset>(ImpactShockwaveSetupTool.LightPresetPath);
            ImpactShockwavePreset medP = AssetDatabase.LoadAssetAtPath<ImpactShockwavePreset>(ImpactShockwaveSetupTool.MediumPresetPath);
            ImpactShockwavePreset heavyP = AssetDatabase.LoadAssetAtPath<ImpactShockwavePreset>(ImpactShockwaveSetupTool.HeavyPresetPath);

            GameObject rootGo = new GameObject("NikoKickTest_Root");
            GameObject dummyGo = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            try
            {
                dummyGo.name = "KickTest_Dummy";
                dummyGo.transform.position = new Vector3(0f, 1.0f, 1.15f);
                CombatImpactDummyResponder dummyResponder = dummyGo.AddComponent<CombatImpactDummyResponder>();
                Physics.SyncTransforms();

                ImpactShockwaveRunner runner = rootGo.AddComponent<ImpactShockwaveRunner>();
                runner.ShockwavePrefab = prefab;
                runner.DefaultPreset = medP;

                ImpactShockwaveHitDriver driver = rootGo.AddComponent<ImpactShockwaveHitDriver>();
                driver.Configure(runner, lightP, medP, heavyP);

                // Verify driver strictly ignores DekuSmashPunch (owned by MeleeImpactVfxDriver)
                var fakeSmash = new ConfirmedCombatHit
                {
                    HitId = 999,
                    AttackClipId = (int)CharacterClipId.DekuSmashPunch,
                    IsSmashPunch = true,
                    TargetRoot = dummyGo.transform,
                    ContactWorldPos = dummyGo.transform.position,
                    SurfaceNormal = Vector3.back,
                    ImpactDirection = Vector3.forward,
                    Intensity = 1.0f,
                };
                Assert.IsFalse(driver.TryHandleConfirmedHit(in fakeSmash), "ImpactShockwaveHitDriver must never steal DekuSmashPunch hits.");

                // Build minimal kick library and verify LowKick hits the dummy and triggers shockwave!
                CharacterLocomotionState state = new CharacterLocomotionState();
                CharacterLocomotionConfig cfg = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
                CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
                AnimationClip lowClip = new AnimationClip { name = "LowKick_Test" };
                lowClip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 0.55f, 0f));
                lib.lowKick = new GroundKickClipData
                {
                    clip = lowClip,
                    contactTime = 0.20f,
                    chainTime = 0.32f,
                    contactLocalOffset = new Vector3(0f, 0.95f, 0.85f),
                    root = new[] { Vector2.zero, new Vector2(0.25f, 0f) },
                };

                CharacterAttackController attack = new CharacterAttackController(state, cfg, lib, null, null);
                int confirmedCount = 0;
                int missedCount = 0;
                attack.OnAttackConfirmedHit += hit =>
                {
                    confirmedCount++;
                    Assert.IsFalse(hit.IsSmashPunch);
                    Assert.AreEqual(dummyGo.transform, hit.TargetRoot);
                    driver.TryHandleConfirmedHit(in hit);
                };
                attack.OnAttackMissed += _ => missedCount++;

                // 1. Target in front -> confirmed kick hit fires shockwave + recoils dummy!
                Assert.IsTrue(attack.RequestKickCombo(null, rootGo.transform, Vector3.forward));
                for (int i = 0; i < 20; i++)
                {
                    if (!attack.StepAirborne(null, rootGo.transform, null, null, 0.02f, Vector3.zero, (Vector3 p, out float fy) => { fy = 0f; return true; }, null, null, out _))
                        break;
                }
                Assert.AreEqual(1, confirmedCount, "Kick striking a target must emit OnAttackConfirmedHit.");
                Assert.AreEqual(1, driver.TotalTriggered, "Confirmed kick hit must trigger Impact Shockwave VFX.");
                Assert.Greater(dummyResponder.CurrentRecoilIntensity01, 0.01f, "Struck target must receive physical recoil.");

                // 2. Move target far away -> open-air whiff must NOT fire shockwave!
                dummyGo.transform.position = new Vector3(0f, 1.0f, 15.0f);
                Physics.SyncTransforms();
                attack.Cancel();
                Assert.IsTrue(attack.RequestKickCombo(null, rootGo.transform, Vector3.forward));
                for (int i = 0; i < 20; i++)
                {
                    if (!attack.StepAirborne(null, rootGo.transform, null, null, 0.02f, Vector3.zero, (Vector3 p, out float fy) => { fy = 0f; return true; }, null, null, out _))
                        break;
                }
                Assert.AreEqual(1, confirmedCount, "Open-air kick whiff must NOT emit OnAttackConfirmedHit.");
                Assert.AreEqual(1, missedCount, "Open-air kick whiff must emit OnAttackMissed.");
                Assert.AreEqual(1, driver.TotalTriggered, "Open-air kick whiff must NOT trigger Impact Shockwave VFX.");

                Object.DestroyImmediate(cfg);
                Object.DestroyImmediate(lib);
                Object.DestroyImmediate(lowClip);
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
                Object.DestroyImmediate(dummyGo);
            }
        }

        [Test]
        public void SignOff_LocomotionDefaultKickComboKeyIsK()
        {
            GameObject go = new GameObject("LocoKeyCheck");
            try
            {
                CharacterLocomotionController loco = go.AddComponent<CharacterLocomotionController>();
                Assert.AreEqual(Key.K, loco.KickComboKey, "3-hit kick combo keyboard binding should default to Key.K.");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
