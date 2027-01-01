using System.Collections.Generic;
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
    /// Verification tests for the reusable 2D-Strip-to-3D Anime Radial Wind Wave system
    /// (<c>Assets/VFX/RadialWindWave/</c>):
    ///   1. Raw generated artwork + seamless 2048x512 linear U-Repeat / V-Clamp channel-packed textures
    ///   2. Procedural 56x6 flared 3D ring mesh with exact unwelded U=0/U=1 seam &amp; outward radial normals
    ///   3. URP shader compilation + orthographic &amp; UNITY_REVERSED_Z depth fade + top-rim guard + back-face dimming
    ///   4. World-space dual-ring prefab with exact Custom1.xyzw vertex streams &amp; matte non-emissive materials
    ///   5. Pooled runner floor-alignment, dynamic actor collider pass-through, anisotropic scale, and clean recycle
    ///   6. Standalone MovementGym [3 / O] preview trigger with zero hotkey collision
    /// </summary>
    public sealed class RadialWindWaveVfxTests
    {
        [OneTimeSetUp]
        public void EnsureSetupReady()
        {
            if (!RadialWindWaveSetupTool.IsSetupUpToDate())
            {
                RadialWindWaveSetupTool.SetupRadialWindWave(interactive: false);
            }
        }

        [Test]
        public void SignOff_RawGeneratedStripsAndPackedTexturesExistWithLinearRepeatUClampV()
        {
            Assert.IsTrue(File.Exists(RadialWindWaveSetupTool.RawInnerStripPath),
                $"Missing generated raw inner wind-tear strip: {RadialWindWaveSetupTool.RawInnerStripPath}");
            Assert.IsTrue(File.Exists(RadialWindWaveSetupTool.RawOuterStripPath),
                $"Missing generated raw outer air-dust strip: {RadialWindWaveSetupTool.RawOuterStripPath}");

            string[] packedPaths =
            {
                RadialWindWaveSetupTool.InnerStripTexPath,
                RadialWindWaveSetupTool.OuterStripTexPath,
            };

            for (int i = 0; i < packedPaths.Length; i++)
            {
                string path = packedPaths[i];
                Assert.IsTrue(File.Exists(path), $"Missing packed strip PNG: {path}");

                Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                Assert.IsNotNull(tex, $"Failed to load packed Texture2D at {path}");
                Assert.AreEqual(2048, tex.width, $"{path} must be 2048px wide (4:1 strip).");
                Assert.AreEqual(512, tex.height, $"{path} must be 512px tall (4:1 strip).");

                TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
                Assert.IsNotNull(ti);
                Assert.IsFalse(ti.sRGBTexture, $"{path} must be Linear (sRGB=false) for R/G/B channel packing.");
                Assert.AreEqual(TextureWrapMode.Repeat, ti.wrapModeU, $"{path} must wrap Repeat along U for 360-degree seam-free tiling.");
                Assert.AreEqual(TextureWrapMode.Clamp, ti.wrapModeV, $"{path} must wrap Clamp along V to preserve top padding.");
            }
        }

        [Test]
        public void SignOff_FlaredRingMeshHasExactUnwelded57x6TopologyAndOutwardNormals()
        {
            Mesh mesh = RadialStripRingMeshBuilder.BuildFlaredRingMesh();
            try
            {
                const int segs = RadialStripRingMeshBuilder.DefaultRadialSegments; // 56
                const int rings = RadialStripRingMeshBuilder.DefaultVerticalRings; // 6
                const int cols = segs + 1;                                          // 57

                Assert.AreEqual(cols * rings, mesh.vertexCount, "Expected exactly 57 x 6 = 342 vertices.");
                Assert.AreEqual(segs * (rings - 1) * 6, mesh.triangles.Length, "Expected 56 x 5 x 6 = 1680 triangle indices.");
                Assert.AreEqual(0, mesh.colors.Length, "Procedural Shuriken ring mesh must NEVER carry Float32 mesh.colors (corrupts Shuriken Color32 stream into cobalt blue + 25% alpha).");

                Vector3[] verts = mesh.vertices;
                Vector3[] norms = mesh.normals;
                Vector2[] uvs = mesh.uv;

                for (int r = 0; r < rings; r++)
                {
                    int c0 = r * cols;
                    int cLast = r * cols + segs;

                    // Column 0 (U=0) and Column 56 (U=1) must share identical 3D positions without welding
                    Assert.Less(Vector3.Distance(verts[c0], verts[cLast]), 1e-6f,
                        $"Ring {r}: seam column 0 and column {segs} must share exact 3D coordinates.");
                    Assert.AreEqual(0f, uvs[c0].x, 1e-5f);
                    Assert.AreEqual(1f, uvs[cLast].x, 1e-5f);

                    float v = r / (float)(rings - 1);
                    float expectedR = RadialStripRingMeshBuilder.EvaluateRadius(v);
                    float expectedY = RadialStripRingMeshBuilder.EvaluateHeight(v);

                    for (int c = 0; c < cols; c++)
                    {
                        int idx = r * cols + c;
                        float rad = new Vector2(verts[idx].x, verts[idx].z).magnitude;
                        Assert.AreEqual(expectedR, rad, 1e-4f);
                        Assert.AreEqual(expectedY, verts[idx].y, 1e-4f);

                        // Normals store normalized outward horizontal radial vectors
                        Assert.AreEqual(0f, norms[idx].y, 1e-5f);
                        Assert.AreEqual(1f, norms[idx].magnitude, 1e-4f);
                        Vector3 outward = new Vector3(verts[idx].x, 0f, verts[idx].z).normalized;
                        Assert.Greater(Vector3.Dot(norms[idx], outward), 0.9999f);
                    }
                }

                // Exact required cross-section control points
                Assert.AreEqual(0.75f, RadialStripRingMeshBuilder.EvaluateRadius(0.0f), 1e-4f);
                Assert.AreEqual(0.00f, RadialStripRingMeshBuilder.EvaluateHeight(0.0f), 1e-4f);
                Assert.AreEqual(1.10f, RadialStripRingMeshBuilder.EvaluateRadius(0.5f), 1e-4f);
                Assert.AreEqual(0.55f, RadialStripRingMeshBuilder.EvaluateHeight(0.5f), 1e-4f);
                Assert.AreEqual(1.25f, RadialStripRingMeshBuilder.EvaluateRadius(1.0f), 1e-4f);
                Assert.AreEqual(0.95f, RadialStripRingMeshBuilder.EvaluateHeight(1.0f), 1e-4f);
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }

            // Also verify the vertical +Z aerodynamic Mach-cone ring mesh used for speed blitzes & punches:
            //   V = 0.0 -> narrow cutting shock-front lip (r = 0.75) leading FORWARD at z = +0.25 (+Z)
            //   V = 1.0 -> wide flared ragged wind-tear skirt (r = 1.25) trailing BACKWARD at z = -0.70 (-Z)
            Mesh vertMesh = RadialStripRingMeshBuilder.BuildVerticalFlaredRingMesh();
            try
            {
                Assert.AreEqual(57 * 6, vertMesh.vertexCount);
                Assert.AreEqual(56 * 5 * 6, vertMesh.triangles.Length);
                Assert.AreEqual(0, vertMesh.colors.Length, "Vertical Shuriken ring mesh must NEVER carry Float32 mesh.colors.");
                Assert.Greater(vertMesh.bounds.size.z, 0.5f, "Vertical ring mesh must hold true 3D axial depth along Z.");
                Vector3[] vv = vertMesh.vertices;
                Vector3[] vn = vertMesh.normals;
                int[] vTris = vertMesh.triangles;

                float lipRadius = new Vector2(vv[0].x, vv[0].y).magnitude;
                float tailRadius = new Vector2(vv[5 * 57].x, vv[5 * 57].y).magnitude;
                float lipZ = vv[0].z;
                float tailZ = vv[5 * 57].z;
                Assert.AreEqual(RadialStripRingMeshBuilder.BaseRadius, lipRadius, 1e-4f, "V=0 cutting lip must have narrow base radius 0.75.");
                Assert.AreEqual(RadialStripRingMeshBuilder.CrestRadius, tailRadius, 1e-4f, "V=1 trailing skirt must have wider flared radius 1.25.");
                Assert.AreEqual(RadialStripRingMeshBuilder.VerticalLipFrontZ, lipZ, 1e-4f, "V=0 narrow cutting lip must sit at +Z front (+0.25).");
                Assert.AreEqual(RadialStripRingMeshBuilder.VerticalTailBackZ, tailZ, 1e-4f, "V=1 wide flared skirt must trail toward -Z back (-0.70).");
                Assert.Greater(lipZ, tailZ, "Narrow cutting lip (+Z) must lead strictly ahead of the wide flared trailing skirt (-Z).");
                Assert.Less(lipRadius, tailRadius, "Leading shock lip must be strictly narrower than the trailing flared skirt.");

                // Confirm front-face triangle winding faces strictly outward (+radial) so SV_IsFrontFace exterior/interior shading stays exact
                Vector3 faceN = Vector3.Cross(vv[vTris[1]] - vv[vTris[0]], vv[vTris[2]] - vv[vTris[0]]);
                Assert.Greater(Vector3.Dot(faceN, vn[vTris[0]]), 0f, "Vertical Mach-cone triangle winding must face strictly outward.");

                for (int r = 0; r < 6; r++)
                {
                    int c0 = r * 57;
                    int cLast = r * 57 + 56;
                    Assert.Less(Vector3.Distance(vv[c0], vv[cLast]), 1e-6f);
                    Assert.AreEqual(0f, vn[c0].z, 1e-5f, "Vertical ring outward normals must lie in the XY plane.");
                    Assert.AreEqual(1f, vn[c0].magnitude, 1e-4f);
                }
            }
            finally
            {
                Object.DestroyImmediate(vertMesh);
            }
        }

        [Test]
        public void SignOff_ShaderCompilesCleanlyWithOrthoReversedZDepthFadeTopGuardAndBackFaceDim()
        {
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(RadialWindWaveSetupTool.ShaderPath)
                         ?? Shader.Find(RadialWindWaveSetupTool.ShaderName);
            Assert.IsNotNull(shader, $"Missing shader '{RadialWindWaveSetupTool.ShaderName}'.");
            Assert.IsFalse(ShaderUtil.ShaderHasError(shader), "StylizedRadialSmokeRing.shader compiled with errors.");

            string src = File.ReadAllText(RadialWindWaveSetupTool.ShaderPath);
            Assert.IsTrue(src.Contains("unity_OrthoParams.w"), "Shader must branch on unity_OrthoParams.w for orthographic-safe depth fade.");
            Assert.IsTrue(src.Contains("UNITY_REVERSED_Z"), "Shader must guard UNITY_REVERSED_Z when linearizing orthographic scene depth.");
            Assert.IsTrue(src.Contains("IS_FRONT_VFACE"), "Shader must dim back-facing bowl interiors via SV_IsFrontFace / IS_FRONT_VFACE.");
            Assert.IsTrue(src.Contains("_TopGuardStart"), "Shader must apply unscrolled-V top-rim guard to prevent clipping during V-scroll.");
            Assert.IsTrue(src.Contains("_BaseFadeEnd"), "Shader must feather the V=0 leading shock lip to prevent thick funnel banding.");
            Assert.IsTrue(src.Contains("finalAlpha *= vAlpha;"), "Shader must multiply final alpha smoothly by input.color.a (never step-clamped).");
            Assert.IsTrue(src.Contains("clamp(input.customData.x, 0.0, 1.20)"), "Shader must allow Custom1.x erosion > 1.0 so every torn wisp dissolves cleanly to 0 before death.");

            UniversalRenderPipelineAsset rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(RadialWindWaveSetupTool.RpAssetPath);
            Assert.IsNotNull(rp);
            SerializedObject so = new(rp);
            Assert.IsTrue(so.FindProperty("m_RequireDepthTexture").boolValue, "PC_RPAsset must keep m_RequireDepthTexture=true for 0.18m floor depth fade.");
        }

        [Test]
        public void SignOff_DoubleRingPrefabUsesVerticalRingBrightWhiteMaterialsAndExactCustom1Streams()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RadialWindWaveSetupTool.PrefabPath);
            Mesh verticalMesh = AssetDatabase.LoadAssetAtPath<Mesh>(RadialWindWaveSetupTool.VerticalRingMeshPath);
            Assert.IsNotNull(prefab);
            Assert.IsNotNull(verticalMesh);

            Transform innerTr = prefab.transform.Find(RadialWindWaveRunner.InnerFastChildName);
            Transform outerTr = prefab.transform.Find(RadialWindWaveRunner.OuterHeavyChildName);
            Assert.IsNotNull(innerTr, "Missing PS_SmokeRing_InnerFast child emitter.");
            Assert.IsNotNull(outerTr, "Missing PS_SmokeRing_OuterHeavy child emitter.");

            ParticleSystem innerPs = innerTr.GetComponent<ParticleSystem>();
            ParticleSystem outerPs = outerTr.GetComponent<ParticleSystem>();
            // Local simulation inside unparented World-Space pool guarantees exact 3D vertical orientation along blitz/punch axis
            Assert.AreEqual(ParticleSystemSimulationSpace.Local, innerPs.main.simulationSpace);
            Assert.AreEqual(ParticleSystemSimulationSpace.Local, outerPs.main.simulationSpace);
            Assert.That(innerPs.main.startLifetime.constant, Is.InRange(0.20f, 0.28f), "InnerFast lifetime must be violently snappy (0.20-0.28s).");
            Assert.That(outerPs.main.startLifetime.constant, Is.InRange(0.28f, 0.38f), "OuterHeavy lifetime must be snappy (0.28-0.38s).");
            Assert.That(outerPs.main.startDelay.constant, Is.InRange(0.015f, 0.020f), "OuterHeavy stagger delay must be tight (0.015-0.020s).");
            Assert.AreEqual(0, verticalMesh.colors.Length, "Saved vertical ring mesh asset must have zero Float32 vertex colors.");
            Assert.GreaterOrEqual(verticalMesh.bounds.size.x, 6.5f, "Vertical mesh bounds must cover explosive v7 radial spread without frustum culling.");
            Assert.Greater(verticalMesh.vertices[0].z, verticalMesh.vertices[verticalMesh.vertexCount - 1].z,
                "Saved SM_RadialWindWaveRing_Vertical must keep narrow cutting lip at +Z ahead of wide trailing skirt at -Z.");

            // Explosive v7 radial blast scale (~1.68x-1.72x over v6) while keeping sleek axial air-slice profile
            Assert.GreaterOrEqual(innerPs.main.startSizeX.constant, 2.00f, "InnerFast must use v7 explosive radial scale (>= 2.0).");
            Assert.GreaterOrEqual(outerPs.main.startSizeX.constant, 2.60f, "OuterHeavy must use v7 explosive radial scale (>= 2.6).");

            List<ParticleSystemVertexStream> streams = new(8);
            foreach (ParticleSystem ps in new[] { innerPs, outerPs })
            {
                bool isInner = ps == innerPs;
                ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
                Assert.AreEqual(ParticleSystemRenderMode.Mesh, psr.renderMode);
                Assert.AreEqual(verticalMesh, psr.mesh);
                Assert.IsFalse(psr.enableGPUInstancing, "Single-particle vertical cone emitter must keep GPU instancing disabled.");
                Assert.That(ps.main.startSizeZ.constant, Is.InRange(0.65f, 1.10f),
                    $"{ps.name} must keep a sleek sheared air-slice axial length (0.65-1.10m), not a thick funnel.");
                Assert.IsNotNull(psr.sharedMaterial);
                Assert.AreEqual(RadialWindWaveSetupTool.ShaderName, psr.sharedMaterial.shader.name);
                Assert.IsFalse(ShaderUtil.ShaderHasError(psr.sharedMaterial.shader));
                Assert.IsNotNull(psr.sharedMaterial.GetTexture("_MainTex"));

                // Sharpened Frame-1 explosive EaseOutExpo radial spread: >= 84% of total expansion completes by t = 0.20
                AnimationCurve radCurve = ps.sizeOverLifetime.x.curve;
                Assert.IsNotNull(radCurve);
                float r0 = radCurve.Evaluate(0f);
                float r20 = radCurve.Evaluate(0.20f);
                float r100 = radCurve.Evaluate(1f);
                float burstFraction = (r20 - r0) / Mathf.Max(1e-4f, r100 - r0);
                Assert.GreaterOrEqual(burstFraction, 0.84f, $"{ps.name} must complete >= 84% of explosive radial spread by t=0.20 (got {burstFraction:P1}).");

                // Smooth gradual fade-out: instant snap-in by 4-5%, gradual fade reaching strictly 0.0 by t <= 0.95 (zero pop-off!)
                Gradient colGrad = ps.colorOverLifetime.color.gradient;
                Assert.IsNotNull(colGrad);
                Assert.LessOrEqual(colGrad.Evaluate(0.00f).a, 0.01f, $"{ps.name} alpha should start at 0 for clean snap-in.");
                Assert.GreaterOrEqual(colGrad.Evaluate(0.05f).a, 0.95f, $"{ps.name} alpha must snap to full opacity by t=0.05.");
                Assert.Less(colGrad.Evaluate(0.55f).a, 0.55f, $"{ps.name} alpha must steadily thin out through mid-life.");
                Assert.LessOrEqual(colGrad.Evaluate(0.95f).a, 0.001f, $"{ps.name} alpha must reach 0.0 strictly at t <= 0.95 before despawn.");
                Assert.LessOrEqual(colGrad.Evaluate(1.00f).a, 0.001f, $"{ps.name} alpha must remain 0.0 at t = 1.00.");

                // Custom1.x erosion must sweep >= 1.05 by t = 0.95 so every torn filament dissolves cleanly with zero hard pop
                AnimationCurve eroCurve = ps.customData.GetVector(ParticleSystemCustomData.Custom1, 0).curve;
                Assert.IsNotNull(eroCurve);
                Assert.GreaterOrEqual(eroCurve.Evaluate(0.95f), 1.05f, $"{ps.name} Custom1.x erosion must reach >= 1.05 by t=0.95.");

                // Orthographic-safe floor depth fade in 0.14-0.18m target range
                Assert.That(psr.sharedMaterial.GetFloat("_DepthFadeDistance"), Is.InRange(0.14f, 0.18f),
                    $"{ps.name} material must maintain clean 0.14-0.18m orthographic-safe floor depth fade.");

                // Airy pale-white InnerFast + cool slate-tinted OuterHeavy wind/dust skirt
                Color hi = psr.sharedMaterial.GetColor("_HighlightColor");
                Color sh = psr.sharedMaterial.GetColor("_ShadowColor");
                Assert.GreaterOrEqual(hi.r, 0.97f);
                Assert.GreaterOrEqual(hi.g, 0.98f);
                Assert.GreaterOrEqual(hi.b, 0.98f);
                Assert.GreaterOrEqual(sh.r, 0.72f, "Ring shadow must remain clean airy pale-white or cool slate.");
                Assert.GreaterOrEqual(psr.sharedMaterial.GetFloat("_WhiteBoost"), 1.12f);
                Assert.LessOrEqual(psr.sharedMaterial.GetFloat("_WhiteBoost"), 1.22f, "WhiteBoost must stay below 1.24 bloom threshold.");
                if (isInner)
                {
                    Assert.That(psr.sharedMaterial.GetFloat("_Opacity"), Is.InRange(0.55f, 0.70f),
                        "InnerFast peak opacity must stay airy (0.55-0.70).");
                }
                else
                {
                    Assert.That(psr.sharedMaterial.GetFloat("_Opacity"), Is.InRange(0.35f, 0.50f),
                        "OuterHeavy peak opacity must stay translucent (0.35-0.50).");
                }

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
                    $"Custom1 vertex stream mismatch on {ps.name} (UV2 required so Custom1XYZW never splits across TEXCOORD0.zw).");
            }

            // Confirm CombatImpactReleaseVfx punch radial wave now uses the exact same Stylized/Radial Smoke Ring system
            CombatImpactReleaseVfx releaseVfx = new();
            try
            {
                Material innerMat = AssetDatabase.LoadAssetAtPath<Material>(RadialWindWaveSetupTool.InnerMaterialPath);
                Material outerMat = AssetDatabase.LoadAssetAtPath<Material>(RadialWindWaveSetupTool.OuterMaterialPath);
                releaseVfx.ConfigureRadialWaveMaterials(innerMat, outerMat);
                Assert.IsTrue(releaseVfx.Has3DRadialWaveMesh);
                Assert.IsTrue(releaseVfx.UsesStylizedRadialWindWaveShader, "Punch radial wave must use Stylized/Radial Smoke Ring.");
            }
            finally
            {
                releaseVfx.Dispose();
            }
        }

        [Test]
        public void SignOff_RunnerAlignsVerticallyAlongAttackDirIgnoresPlayerColliderAndRecycles()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RadialWindWaveSetupTool.PrefabPath);
            GameObject host = new("RadialWindWave_TestHost");
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            GameObject player = new("TestPlayerBlockingProbe");
            try
            {
                floor.transform.position = new Vector3(0f, -0.5f, 0f);
                floor.transform.localScale = new Vector3(20f, 1f, 20f);
                floor.layer = 0;

                player.layer = 0;
                player.transform.position = Vector3.zero;
                CharacterController cc = player.AddComponent<CharacterController>();
                cc.height = 1.8f;
                cc.center = new Vector3(0f, 0.9f, 0f);
                Physics.SyncTransforms();

                RadialWindWaveRunner runner = host.AddComponent<RadialWindWaveRunner>();
                runner.Configure(prefab);
                Assert.Greater(runner.FallbackRecycleSec, 0.35f,
                    "Fallback recycle timer must outlive the slowest child ParticleSystem (0.018s delay + 0.30s life) so fade-out never clips.");

                // Takeoff aerodynamic shock cone: +Z narrow cutting lip leads FORWARD (+attackDir), -Z wide flared skirt trails BACKWARD (-attackDir)
                Assert.IsTrue(runner.TriggerWave(new Vector3(0f, 0.5f, 0f), Vector3.right, 1.0f, 1.0f, flareBackward: false));
                Assert.AreEqual(1, runner.TotalTriggeredCount);
                Assert.AreEqual(1, runner.ActiveInstanceCount);
                Assert.AreEqual(1.12f, runner.LastSpawnPosition.y, 0.05f, "Vertical wave must center at torso height above floor y=0, ignoring CharacterController.");
                Assert.Greater(Vector3.Dot(runner.LastSpawnRotation * Vector3.forward, Vector3.right), 0.999f,
                    "Takeoff cone +Z (narrow cutting lip) must lead FORWARD (+travelAxis) so the wide flared skirt (-Z) trails BACKWARD.");
                Assert.AreEqual(new Vector3(1.0f, 1.0f, 1.0f), runner.LastSpawnScale);

                // Standalone [3 / O] preview trigger must match the exact same forward +Z aerodynamic direction!
                RadialWindWaveGymTrigger gymTrigger = host.AddComponent<RadialWindWaveGymTrigger>();
                host.transform.rotation = Quaternion.LookRotation(Vector3.left, Vector3.up);
                gymTrigger.Configure(runner, null);
                Assert.IsTrue(gymTrigger.FireFromActor(landingBrakeVariant: false));
                Assert.Greater(Vector3.Dot(runner.LastSpawnRotation * Vector3.forward, Vector3.left), 0.999f,
                    "Standalone [3 / O] preview must align narrow cutting lip (+Z) along actor facing (+forward) and trailing skirt (-Z) behind.");

                // Landing compact vertical brake collar also slices FORWARD (+attackDir) with skirt sweeping backward
                Assert.IsTrue(runner.TriggerWave(new Vector3(0f, 0.2f, 9f), Vector3.forward, 0.68f, 0.74f, flareBackward: false));
                Assert.AreEqual(3, runner.TotalTriggeredCount);
                Assert.AreEqual(3, runner.ActiveInstanceCount);
                Assert.Greater(Vector3.Dot(runner.LastSpawnRotation * Vector3.forward, Vector3.forward), 0.999f,
                    "Landing brake / punch shock cone +Z (narrow cutting lip) must lead FORWARD (+travelAxis).");
                Assert.AreEqual(new Vector3(0.68f, 0.68f, 0.74f), runner.LastSpawnScale);

                // Step past fallback lifetime -> recycles cleanly to 0 active
                for (int i = 0; i < 30; i++) runner.Step(0.05f);
                Assert.AreEqual(0, runner.ActiveInstanceCount);
                Assert.AreEqual(3, runner.PooledInstanceCount);
            }
            finally
            {
                Object.DestroyImmediate(host);
                Object.DestroyImmediate(floor);
                Object.DestroyImmediate(player);
            }
        }

        [Test]
        public void SignOff_SpeedBlitzSmearDriverPoolsMeshesUpdatesDirectionAndResetsCleanly()
        {
            Shader smearShader = AssetDatabase.LoadAssetAtPath<Shader>(RadialWindWaveSetupTool.BlitzSmearShaderPath)
                              ?? Shader.Find(RadialWindWaveSetupTool.BlitzSmearShaderName);
            Assert.IsNotNull(smearShader, $"Missing shader '{RadialWindWaveSetupTool.BlitzSmearShaderName}'.");
            Assert.IsFalse(ShaderUtil.ShaderHasError(smearShader), "StylizedSpeedBlitzSmear.shader compiled with errors.");

            Material smearMat = AssetDatabase.LoadAssetAtPath<Material>(RadialWindWaveSetupTool.BlitzSmearMaterialPath);
            Assert.IsNotNull(smearMat, "Missing authored M_SpeedBlitzSmear.mat.");
            Assert.AreEqual(RadialWindWaveSetupTool.BlitzSmearShaderName, smearMat.shader.name);

            GameObject actor = new("TestBlitzSmearActor");
            GameObject meshChild = new("TestSkinnedBody");
            Mesh sourceMesh = null;
            try
            {
                meshChild.transform.SetParent(actor.transform, false);
                sourceMesh = RadialStripRingMeshBuilder.BuildVerticalFlaredRingMesh(8, 2, "TestSkinnedSource");
                SkinnedMeshRenderer smr = meshChild.AddComponent<SkinnedMeshRenderer>();
                smr.sharedMesh = sourceMesh;

                SpeedBlitzSmearDriver driver = actor.AddComponent<SpeedBlitzSmearDriver>();
                driver.Configure(smearMat);

                int expectedPoolCount = SpeedBlitzSmearDriver.SpikySmearPoolSize + SpeedBlitzSmearDriver.BlurGhostPoolSize;
                Assert.AreEqual(1, driver.BoundSkinnedMeshCount);
                Assert.AreEqual(expectedPoolCount, driver.PooledMeshCount, "Driver must preallocate fixed reusable Mesh ring buffers.");

                // Start supersonic blitz traveling +X -> trailing smear direction must strictly point -X
                driver.BeginBlitz(Vector3.right, 2.05f, 1.0f);
                Assert.IsTrue(driver.IsBlitzActive);
                Assert.AreEqual(1, driver.TotalBlitzTriggers);
                Assert.Greater(Vector3.Dot(driver.CurrentSmearDir, Vector3.left), 0.999f,
                    "Trailing smear direction must point strictly opposite blitz travel (-blitzDir).");
                Assert.GreaterOrEqual(driver.CurrentSmearLength, 1.8f);
                Assert.GreaterOrEqual(driver.ActiveSmearSlotCount, 1);
                Assert.GreaterOrEqual(driver.ActiveBlurGhostCount, 1);
                Assert.GreaterOrEqual(driver.ActiveStreakCount, 1);

                // Step through peak blitz travel frames -> staggered blur echoes + refreshed spiky snapshots reuse pooled meshes
                for (int i = 1; i <= 8; i++)
                {
                    actor.transform.position += Vector3.right * 0.95f;
                    driver.StepBlitz(0.016f, i / 9f, Vector3.right);
                }

                Assert.AreEqual(expectedPoolCount, driver.PooledMeshCount, "Stepping blitz must reuse preallocated meshes with zero extra mesh allocations.");
                Assert.GreaterOrEqual(driver.TotalBakeCalls, 4, "Peak blitz travel must bake staggered smear & directional blur snapshots.");
                Assert.GreaterOrEqual(driver.ActiveBlurGhostCount, 2, "Peak blitz window must keep multiple tightly-spaced directional blur echoes active.");

                // Second blitz after reset must still reuse the exact same pooled mesh ring buffer
                driver.ResetImmediate();
                Assert.IsFalse(driver.IsBlitzActive);
                Assert.AreEqual(0f, driver.CurrentSmearLength, 1e-5f);
                Assert.AreEqual(0f, driver.CurrentSmearFade, 1e-5f);
                Assert.AreEqual(0, driver.ActiveSmearSlotCount);
                Assert.AreEqual(0, driver.ActiveBlurGhostCount);
                Assert.AreEqual(0, driver.ActiveStreakCount);

                driver.BeginBlitz(Vector3.forward, 1.85f, 0.95f);
                Assert.Greater(Vector3.Dot(driver.CurrentSmearDir, Vector3.back), 0.999f);
                Assert.AreEqual(expectedPoolCount, driver.PooledMeshCount, "Repeated blitzes must keep pooled mesh count strictly constant.");

                // Clean completion fade-out reaches 0 active slots with zero pop or leaked state
                driver.EndBlitz(immediateClear: false);
                for (int i = 0; i < 20; i++) driver.StepAndRender(0.02f);
                Assert.IsFalse(driver.IsBlitzActive);
                Assert.AreEqual(0, driver.ActiveSmearSlotCount);
                Assert.AreEqual(0, driver.ActiveBlurGhostCount);
                Assert.AreEqual(0, driver.ActiveStreakCount);
            }
            finally
            {
                Object.DestroyImmediate(actor);
                if (sourceMesh != null) Object.DestroyImmediate(sourceMesh);
            }
        }

        [Test]
        public void SignOff_GymTriggerUsesConflictFreeHotkey3AndO()
        {
            GameObject host = new("RadialWindWaveTrigger_TestHost");
            try
            {
                RadialWindWaveGymTrigger trigger = host.AddComponent<RadialWindWaveGymTrigger>();
                Assert.AreEqual(Key.Digit3, trigger.PrimaryPreviewKey);
                Assert.AreEqual(Key.O, trigger.SecondaryPreviewKey);

                Key[] reserved =
                {
                    Key.Digit1, Key.Z, Key.Digit2, Key.G,
                    Key.N, Key.V, Key.B, Key.P,
                    Key.K, Key.U, Key.J, Key.Y,
                    Key.Tab, Key.C, Key.R, Key.X, Key.T, Key.F, Key.H, Key.M, Key.E, Key.Q
                };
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
