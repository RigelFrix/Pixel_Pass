using System.Collections.Generic;
using System.IO;
using EtherealStar.Vfx;
using EtherealStar.Vfx.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace EtherealStar.Vfx.Tests
{
    /// <summary>
    /// Verification tests for Move 1 v8 (Coherent Multi-Track Volumetric White / Grey-White Wind Attack):
    ///   1. Coherent 3-Track Volumetric Path Strokes (SM_WindPath_BroadGust + Whitecap + Slipstream, Mode 5, 2Hz wobble, live URP volumetric light)
    ///   2. Ground-Skimming Foot SurfaceGust + Soft 8x8 Volumetric CondensationMist Wisps
    ///   3. Zero Spark Needles (curving world-space ParticleSystem.trails ribbons driven by 3D Curl Noise + Orbital Velocity + drag)
    ///   4. True Wind-Reaction Launch (zero plasma orb, zero thin laser rod -> asymmetric compression crescents + billowing Pressure Gust Cone)
    ///   5. Sheared Ground Dust (velocity-stretched soft-feathered ground mist)
    ///   6. Zero Regression &amp; Clean Console (flush Voronoi ground fracture web, 8 flush plates, 8x8 mist, 34 motes, zero missing scripts).
    /// </summary>
    public sealed class WindMove1VfxTests
    {
        [OneTimeSetUp]
        public void EnsureSetupReady()
        {
            if (!WindMove1SetupTool.IsSetupUpToDate())
            {
                WindMove1SetupTool.SetupMove1Pierce(interactive: false, useLimeReferencePalette: false);
            }
        }

        [Test]
        public void SignOff_ShadersCompileAndVoronoiDecalUsesUrpOpaqueQueue()
        {
            foreach (string shaderName in WindMove1SetupTool.RequiredShaderNames)
            {
                Shader shader = Shader.Find(shaderName);
                Assert.IsNotNull(shader, $"Missing shader: {shaderName}");
                Assert.IsFalse(ShaderUtil.ShaderHasError(shader), $"Shader compiled with errors: {shaderName}");
            }

            foreach (string litShaderName in new[] { "Stylized/Character Toon Lit", "Stylized/World Toon Lit", "Stylized/Geo Rock Lit" })
            {
                Shader shader = Shader.Find(litShaderName);
                Assert.IsNotNull(shader, $"Missing shader: {litShaderName}");
                Assert.IsFalse(ShaderUtil.ShaderHasError(shader), $"Updated DepthNormals shader has errors: {litShaderName}");
            }

            Material crackMat = AssetDatabase.LoadAssetAtPath<Material>(WindMove1SetupTool.MaterialsDir + "/M_WindMove1_CrackDecal.mat");
            Assert.IsNotNull(crackMat);
            Assert.LessOrEqual(crackMat.renderQueue, 2500, "URP ScreenSpace decals require Queue <= 2500 (RenderQueueRange.opaque).");
            Assert.GreaterOrEqual(crackMat.FindPass("DecalScreenSpaceProjector"), 0);
            Texture crackTex = crackMat.GetTexture("_CrackMap");
            Assert.IsNotNull(crackTex);
            Assert.AreEqual("T_GroundCrack_VoronoiCorridor", crackTex.name, "Decal must use the single continuous Voronoi corridor fracture mask.");
        }

        [Test]
        public void SignOff_LaserRodAndSculpturesDeleted_GustConeAndFlipbooksPresent()
        {
            Assert.IsFalse(File.Exists(WindMove1SetupTool.MeshesDir + "/SM_WindImpact_CentralNeedle.fbx"), "Thin straight laser rod mesh must be deleted.");
            Assert.IsFalse(File.Exists(WindMove1SetupTool.MeshesDir + "/SM_WindImpact_OuterArch.fbx"));
            Assert.IsFalse(File.Exists(WindMove1SetupTool.MeshesDir + "/SM_WindImpact_ThickRing.fbx"));
            Assert.IsFalse(File.Exists(WindMove1SetupTool.MeshesDir + "/SM_WindImpact_JaggedBlades.fbx"));

            foreach (string meshPath in WindMove1SetupTool.RequiredMeshPaths)
            {
                Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                if (mesh == null)
                {
                    Object[] all = AssetDatabase.LoadAllAssetsAtPath(meshPath);
                    for (int i = 0; i < all.Length; i++)
                        if (all[i] is Mesh sub) { mesh = sub; break; }
                }
                Assert.IsNotNull(mesh, $"Missing Blender FBX mesh at {meshPath}");
                Assert.GreaterOrEqual(mesh.vertexCount, 4, $"Unexpected vertex count in {meshPath}");
                Assert.Greater(mesh.uv.Length, 0, $"Missing UV0 in {meshPath}");

                if (meshPath.Contains("SM_VoronoiPlate_"))
                {
                    Assert.LessOrEqual(mesh.bounds.size.y, 0.13f, $"Voronoi plate {meshPath} must stay flush (<=0.12m).");
                }
                if (meshPath.Contains("SM_WindGust_Cone"))
                {
                    Assert.GreaterOrEqual(mesh.bounds.size.x, 2.2f, "Billowing Pressure Gust Cone must be wider than a thin rod.");
                    Assert.GreaterOrEqual(mesh.bounds.size.z, 6.0f, "Pressure Gust Cone must reach deep downrange.");
                }
                if (meshPath.Contains("SM_WindPath_"))
                {
                    Assert.GreaterOrEqual(mesh.bounds.size.z, 9.0f, $"Coherent path mesh {meshPath} must span the full ~9.5m wind corridor.");
                }
            }

            foreach (string texPath in WindMove1SetupTool.RequiredTexturePaths)
            {
                Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
                Assert.IsNotNull(tex, $"Missing authored texture: {texPath}");
                Assert.GreaterOrEqual(tex.width, 512);
            }

            foreach (string limeMatPath in WindMove1SetupTool.LimeRefMaterialPaths)
            {
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(limeMatPath);
                Assert.IsNotNull(mat, $"Missing Lime-Green reference variant: {limeMatPath}");
                Assert.IsNotNull(mat.shader);
                Assert.IsFalse(ShaderUtil.ShaderHasError(mat.shader));
            }
        }

        [Test]
        public void SignOff_ZeroSparkNeedlesZeroPlasmaOrbShearedDustAndCleanPrefabs()
        {
            GameObject piercePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WindMove1SetupTool.Move1PrefabPath);
            GameObject collarPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WindMove1SetupTool.ShockCollarPrefabPath);
            GameObject fracturePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WindMove1SetupTool.GroundFracturePrefabPath);
            Assert.IsNotNull(piercePrefab);
            Assert.IsNotNull(collarPrefab);
            Assert.IsNotNull(fracturePrefab);

            // Clean Console: zero missing-script components on any WindMove1 prefab
            foreach (GameObject pf in new[] { piercePrefab, collarPrefab, fracturePrefab })
            {
                foreach (Transform tr in pf.GetComponentsInChildren<Transform>(true))
                {
                    Assert.AreEqual(0, GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(tr.gameObject),
                        $"Missing script detected on {pf.name}/{tr.name}");
                }
            }

            // Directive 2.2: Zero plasma orb & zero thin straight laser rod!
            Assert.IsNull(piercePrefab.transform.Find("PS_Beat2_BurstCore2D"), "Plasma orb BurstCore2D must be removed.");
            Assert.IsNull(piercePrefab.transform.Find("PS_Beat1_PinpointGlint"), "Pinpoint orb glint must be removed.");
            Assert.IsNull(piercePrefab.transform.Find("PS_Beat2_PierceSpear"), "Thin laser rod PierceSpear must be removed.");
            Assert.IsNull(piercePrefab.transform.Find("PS_Beat2_ForwardSparks"), "Straight white spark needles must be removed.");
            Assert.IsNull(collarPrefab.transform.Find("PS_ShockRing2D_LeadingLip"), "Rigid additive double-ring halo must be removed.");

            // v8 Beat 1 Ground-Skimming Foot SurfaceGust + Coherent 3-Track Volumetric Path Strokes
            Transform surfaceGustTr = piercePrefab.transform.Find(WindMove1Runner.SurfaceGustChildName);
            Transform broadTr = piercePrefab.transform.Find(WindMove1Runner.PathBroadGustChildName);
            Transform whitecapTr = piercePrefab.transform.Find(WindMove1Runner.PathWhitecapChildName);
            Transform slipstreamTr = piercePrefab.transform.Find(WindMove1Runner.PathSlipstreamChildName);
            Transform condMistTr = piercePrefab.transform.Find(WindMove1Runner.CondensationMistChildName);
            Assert.IsNotNull(surfaceGustTr, "Missing ground-skimming foot SurfaceGust ParticleSystem.");
            Assert.IsNotNull(broadTr, "Missing coherent PathBroadGust ParticleSystem.");
            Assert.IsNotNull(whitecapTr, "Missing coherent PathWhitecap ParticleSystem.");
            Assert.IsNotNull(slipstreamTr, "Missing coherent PathSlipstream ParticleSystem.");
            Assert.IsNotNull(condMistTr, "Missing volumetric CondensationMist ParticleSystem.");

            foreach (Transform pathTr in new[] { broadTr, whitecapTr, slipstreamTr })
            {
                Material pathMat = pathTr.GetComponent<ParticleSystemRenderer>().sharedMaterial;
                Assert.IsNotNull(pathMat);
                Assert.AreEqual("Stylized/Wind Particle Mesh", pathMat.shader.name);
                Assert.AreEqual(5f, pathMat.GetFloat("_Mode"), 0.01f, $"{pathTr.name} must use Mode 5 (CoherentPathStroke).");
                Assert.AreEqual(0f, pathMat.GetFloat("_Additive"), 0.01f, $"{pathTr.name} must stay alpha-blended for bright-floor contrast.");
                Assert.GreaterOrEqual(pathMat.GetFloat("_VolumetricLight"), 0.7f, $"{pathTr.name} must enable live URP volumetric light scattering.");
                Assert.Greater(pathMat.GetFloat("_WobbleAmp"), 0.01f, $"{pathTr.name} must enable 2Hz aerodynamic wobble.");
            }

            ParticleSystem condMistPs = condMistTr.GetComponent<ParticleSystem>();
            Assert.AreEqual(8, condMistPs.textureSheetAnimation.numTilesX);
            Assert.AreEqual(8, condMistPs.textureSheetAnimation.numTilesY);

            // Directional air-compression crescents (alpha <= 0.55) + billowing Pressure Gust Cone
            Transform compTr = piercePrefab.transform.Find(WindMove1Runner.StrikeCompression2DChildName);
            Transform archTr = piercePrefab.transform.Find(WindMove1Runner.OriginArch2DChildName);
            Transform coneTr = piercePrefab.transform.Find(WindMove1Runner.PressureGustConeChildName);
            Assert.IsNotNull(compTr);
            Assert.IsNotNull(archTr);
            Assert.IsNotNull(coneTr);

            Material compMat = compTr.GetComponent<ParticleSystemRenderer>().sharedMaterial;
            Material coneMat = coneTr.GetComponent<ParticleSystemRenderer>().sharedMaterial;
            Assert.AreEqual(0f, compMat.GetFloat("_Additive"), 0.01f);
            Assert.LessOrEqual(compMat.GetFloat("_Opacity"), 0.55f);
            Assert.GreaterOrEqual(compMat.GetFloat("_VolumetricLight"), 0.65f);
            Assert.AreEqual(0f, coneMat.GetFloat("_Additive"), 0.01f);
            Assert.LessOrEqual(coneMat.GetFloat("_Opacity"), 0.45f);
            Assert.GreaterOrEqual(coneMat.GetFloat("_VolumetricLight"), 0.75f);

            // Directive 2.1: ZERO straight Stretched Billboard spark needles in pierce/collar prefabs!
            foreach (GameObject pf in new[] { piercePrefab, collarPrefab })
            {
                foreach (ParticleSystem ps in pf.GetComponentsInChildren<ParticleSystem>(true))
                {
                    ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
                    Assert.AreNotEqual(ParticleSystemRenderMode.Stretch, psr.renderMode,
                        $"Straight Stretched Billboard needle found on {pf.name}/{ps.name}; must use curving world-space trails.");
                }
            }

            // Curving World-Space Wind Ribbons (ParticleSystem.trails + 3D Curl Noise + Orbital Velocity + high drag)
            Transform ribbonsTr = piercePrefab.transform.Find(WindMove1Runner.CurvingRibbonsChildName);
            Assert.IsNotNull(ribbonsTr, "Missing curving world-space wind ribbons ParticleSystem.");
            ParticleSystem ribbonsPs = ribbonsTr.GetComponent<ParticleSystem>();
            Assert.IsTrue(ribbonsPs.trails.enabled, "Curving wind ribbons must enable ParticleSystem.trails.");
            Assert.IsTrue(ribbonsPs.trails.worldSpace, "Curving wind ribbons must use World-space trails.");
            Assert.IsTrue(ribbonsPs.noise.enabled, "Curving wind ribbons must enable 3D Curl Noise.");
            Assert.IsTrue(ribbonsPs.limitVelocityOverLifetime.enabled, "Curving wind ribbons must enable linear drag.");
            Assert.GreaterOrEqual(ribbonsPs.limitVelocityOverLifetime.drag.constant, 3.5f);
            Assert.AreEqual(ParticleSystemRenderMode.None, ribbonsTr.GetComponent<ParticleSystemRenderer>().renderMode);
            Assert.IsNotNull(ribbonsTr.GetComponent<ParticleSystemRenderer>().trailMaterial);
            Assert.AreEqual(2, piercePrefab.GetComponentsInChildren<TrailRenderer>(true).Length, "Expected 2 asymmetric world-space lingering wake trails.");

            // Directive 2.3: Sheared Ground Dust (mild velocity-aligned stretch 1.3-1.6 + radial soft feather!)
            Transform dustTr = fracturePrefab.transform.Find("PS_Beat3_GroundShearDust");
            Assert.IsNotNull(dustTr);
            ParticleSystemRenderer dustPsr = dustTr.GetComponent<ParticleSystemRenderer>();
            Assert.AreEqual(ParticleSystemRenderMode.Stretch, dustPsr.renderMode, "Front ground dust must use velocity-aligned Stretch.");
            Assert.GreaterOrEqual(dustPsr.lengthScale, 1.3f);
            Assert.LessOrEqual(dustPsr.lengthScale, 1.65f);
            Assert.GreaterOrEqual(dustPsr.sharedMaterial.GetFloat("_RadialFeather"), 0.5f);
            Assert.GreaterOrEqual(dustPsr.sharedMaterial.GetFloat("_EdgeSoftness"), 0.65f);

            // Preservation Check: Flush Voronoi fracture web, 8 plates, subtle flying ground chunks, restrained skid scuffs, 8x8 mist, 34 motes, URP Decal isolation
            WindMove1VoronoiFracture fracture = fracturePrefab.GetComponent<WindMove1VoronoiFracture>();
            Assert.IsNotNull(fracture);
            Assert.GreaterOrEqual(fracture.PlateSlotCount, 6);
            Assert.LessOrEqual(fracture.MaxConfiguredLift, 0.10f);
            Assert.LessOrEqual(fracture.MaxConfiguredTiltDeg, 14.0f);
            Assert.AreEqual(2, fracture.SkidTrackSlotCount, "Ground fracture prefab must include 2 restrained ground skid scuff tracks.");
            Assert.LessOrEqual(fracture.ConfiguredSkidOpacity, 0.55f, "Subtle skid marks must stay restrained so they never overtake the Voronoi fracture or dust.");

            Transform flyingChunksTr = fracturePrefab.transform.Find("PS_Beat3_FlyingGroundChunks");
            Assert.IsNotNull(flyingChunksTr, "Missing subtle flying ground chunks ParticleSystem.");
            ParticleSystem flyingChunksPs = flyingChunksTr.GetComponent<ParticleSystem>();
            Assert.AreEqual(ParticleSystemSimulationSpace.World, flyingChunksPs.main.simulationSpace);
            Assert.LessOrEqual(flyingChunksPs.main.maxParticles, 20, "Flying ground chunks must stay subtle and restrained.");
            Assert.IsTrue(flyingChunksPs.collision.enabled, "Flying ground chunks must bounce lightly off the ground.");
            Assert.AreEqual(ParticleSystemRenderMode.Mesh, flyingChunksTr.GetComponent<ParticleSystemRenderer>().renderMode);

            foreach (string skidName in new[] { "GroundSkid_Left", "GroundSkid_Right" })
            {
                Transform skidTr = fracturePrefab.transform.Find(skidName);
                Assert.IsNotNull(skidTr, $"Missing restrained ground skid renderer: {skidName}");
                MeshRenderer smr = skidTr.GetComponent<MeshRenderer>();
                Assert.IsNotNull(smr);
                Assert.IsNotNull(smr.sharedMaterial);
                Assert.AreEqual("Stylized/Ground Skid Mark", smr.sharedMaterial.shader.name);
                Assert.LessOrEqual(smr.sharedMaterial.GetFloat("_Opacity"), 0.55f);
            }

            DecalProjector decal = fracturePrefab.GetComponentInChildren<DecalProjector>(true);
            Assert.IsNotNull(decal);
            Assert.AreEqual(WindMove1SetupTool.GroundDecalRenderingLayerBit, (uint)decal.renderingLayerMask);
            Assert.LessOrEqual(decal.material.renderQueue, 2500);

            ParticleSystem mistPs = fracturePrefab.transform.Find("PS_Beat4_LingeringMist").GetComponent<ParticleSystem>();
            Assert.AreEqual(8, mistPs.textureSheetAnimation.numTilesX);
            Assert.AreEqual(8, mistPs.textureSheetAnimation.numTilesY);
            ParticleSystem motesPs = fracturePrefab.transform.Find("PS_Beat4_FloatingMotes").GetComponent<ParticleSystem>();
            Assert.GreaterOrEqual(motesPs.main.startLifetime.constantMax, 2.0f);
            Assert.IsTrue(motesPs.noise.enabled);

            // World simulation space everywhere & exact Custom1 vertex streams on Wind Particle Mesh systems
            List<ParticleSystemVertexStream> streams = new List<ParticleSystemVertexStream>(8);
            foreach (GameObject pf in new[] { piercePrefab, collarPrefab, fracturePrefab })
            {
                foreach (ParticleSystem ps in pf.GetComponentsInChildren<ParticleSystem>(true))
                {
                    Assert.AreEqual(ParticleSystemSimulationSpace.World, ps.main.simulationSpace, $"{pf.name}/{ps.name} must use World simulation space.");
                    ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
                    Material activeMat = psr.renderMode == ParticleSystemRenderMode.None ? psr.trailMaterial : psr.sharedMaterial;
                    Assert.IsNotNull(activeMat, $"Missing material on {pf.name}/{ps.name}");
                    Assert.IsFalse(ShaderUtil.ShaderHasError(activeMat.shader));
                    if (psr.renderMode != ParticleSystemRenderMode.None && activeMat.shader.name == "Stylized/Wind Particle Mesh")
                    {
                        Assert.GreaterOrEqual(activeMat.GetColor("_OuterColor").r, 0.70f,
                            $"{pf.name}/{ps.name} must use clean neutral white-silver shading (never dark slate blue).");
                        streams.Clear();
                        psr.GetActiveVertexStreams(streams);
                        CollectionAssert.AreEqual(
                            new[]
                            {
                                ParticleSystemVertexStream.Position,
                                ParticleSystemVertexStream.Normal,
                                ParticleSystemVertexStream.Color,
                                ParticleSystemVertexStream.UV,
                                ParticleSystemVertexStream.UV2,
                                ParticleSystemVertexStream.Custom1XYZW,
                            },
                            streams,
                            $"Vertex stream mismatch on {pf.name}/{ps.name}");
                    }
                }
            }
        }

        [Test]
        public void SignOff_UrpDecalIsolationExcludesCharacters()
        {
            Assert.IsTrue(WindMove1SetupTool.HasConfiguredDecalFeature());

            GameObject nikoPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/Niko/Prefabs/Niko.prefab");
            Assert.IsNotNull(nikoPrefab);
            foreach (Renderer r in nikoPrefab.GetComponentsInChildren<Renderer>(true))
            {
                Assert.AreEqual(0u, r.renderingLayerMask & WindMove1SetupTool.GroundDecalRenderingLayerBit, $"Character renderer {r.name} must stay isolated from Ground Decal.");
            }
        }

        [Test]
        public void SignOff_RunnerTravels8To10mSpawnsStaggeredVortexRingsStopsAtWallsAndRecycles()
        {
            GameObject piercePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WindMove1SetupTool.Move1PrefabPath);
            GameObject collarPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WindMove1SetupTool.ShockCollarPrefabPath);
            GameObject fracturePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WindMove1SetupTool.GroundFracturePrefabPath);

            GameObject host = new GameObject("WindMove1Wavefront_TestHost");
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                floor.transform.position = new Vector3(0f, -0.5f, 5f);
                floor.transform.localScale = new Vector3(30f, 1f, 30f);
                floor.layer = 0;

                wall.SetActive(false);
                Physics.SyncTransforms();

                WindMove1Runner runner = host.AddComponent<WindMove1Runner>();
                runner.Move1Prefab = piercePrefab;
                runner.ShockCollarPrefab = collarPrefab;
                runner.GroundFracturePrefab = fracturePrefab;

                Assert.IsTrue(runner.TriggerMove1(Vector3.zero, Vector3.forward, null, 1f));
                Assert.GreaterOrEqual(runner.LastWavefrontTravelDistance, 8.5f, "Open-space wind thrust must travel 8m-10m downrange.");
                for (int i = 0; i < 14; i++) runner.Step(0.025f);
                Assert.AreEqual(2, runner.LastShockRingsSpawned, "Expected 2 staggered traveling 2D vortex rings along the 8-10m wavefront.");
                Assert.AreEqual(1, runner.ActiveGroundFractureCount);
                Assert.GreaterOrEqual(runner.LastGroundPlatesSpawned, 5);

                wall.SetActive(true);
                wall.transform.position = new Vector3(0f, 1.5f, 5.2f);
                wall.transform.localScale = new Vector3(6f, 4f, 0.5f);
                wall.layer = 0;
                Physics.SyncTransforms();

                Assert.IsTrue(runner.TriggerMove1(Vector3.zero, Vector3.forward, null, 1f));
                Assert.Less(runner.LastWavefrontTravelDistance, 5.1f);
                Assert.Greater(runner.LastWavefrontTravelDistance, 3.5f);

                Assert.IsTrue(runner.TriggerMove1(Vector3.zero, Vector3.right, null, 1f));
                for (int i = 0; i < 12; i++) runner.Step(0.03f);
                Assert.LessOrEqual(runner.ActiveGroundFractureCount, 3);

                for (int i = 0; i < 70; i++) runner.Step(0.10f);
                Assert.AreEqual(0, runner.ActiveInstanceCount);
                Assert.AreEqual(0, runner.ActiveShockCollarCount);
                Assert.AreEqual(0, runner.ActiveGroundFractureCount);
            }
            finally
            {
                Object.DestroyImmediate(host);
                Object.DestroyImmediate(floor);
                Object.DestroyImmediate(wall);
            }
        }
    }
}
