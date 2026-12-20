using NUnit.Framework;
using UnityEngine;
using EtherealStar.Character;

namespace EtherealStar.Vfx.Tests
{
    public sealed class MangaMotionDeformTests
    {
        private static readonly int DeformParamsId = Shader.PropertyToID("_MangaDeformParams");
        private static readonly int DirWSId = Shader.PropertyToID("_MangaDeformDirWS");
        private static readonly int SmearParamsId = Shader.PropertyToID("_MangaSmearParams");
        private static readonly int SmearStretchId = Shader.PropertyToID("_SmearStretch");
        private static readonly int EyeShutId = Shader.PropertyToID("_EyeShut");

        [Test]
        public void OptInDefaults_DisableAllGlobalLocomotionDodgeAndCombatTriggers()
        {
            GameObject nikoGo = new("TestNikoOptInDefaults");
            MangaMotionDeformConfig cfg = ScriptableObject.CreateInstance<MangaMotionDeformConfig>();

            try
            {
                // Only ProjectileCounterSpin is opted-in by default; global auto triggers are OFF
                Assert.IsFalse(cfg.allowAutoLocomotionTriggers,
                    "Automatic global locomotion/dodge/combat triggers must be disabled by default.");
                Assert.IsTrue(cfg.enableProjectileCounterSpin);
                Assert.IsTrue(cfg.projectileCounterSpin.enabled);

                MangaDeformActionKind[] disabledByDefault =
                {
                    MangaDeformActionKind.DirectionalPerfectDodge,
                    MangaDeformActionKind.NeutralPerfectDodge,
                    MangaDeformActionKind.NormalDodge,
                    MangaDeformActionKind.PunchAttack,
                    MangaDeformActionKind.KickAttack,
                    MangaDeformActionKind.PowerfulImpact,
                    MangaDeformActionKind.AerialManeuver,
                    MangaDeformActionKind.HighSpeedAcceleration,
                };

                CharacterMangaMotionDeformController ctrl = nikoGo.AddComponent<CharacterMangaMotionDeformController>();
                ctrl.Configure(cfg);

                for (int i = 0; i < disabledByDefault.Length; i++)
                {
                    MangaDeformActionKind kind = disabledByDefault[i];
                    Assert.IsFalse(cfg.GetProfile(kind).enabled,
                        $"{kind} must be disabled by default under strict sequence opt-in.");
                    Assert.IsFalse(ctrl.TriggerAction(kind, Vector3.forward),
                        $"TriggerAction({kind}) must reject activation while disabled.");
                }

                // Rapid 32 m/s^2 acceleration and high-speed movement must NOT automatically deform Niko
                ctrl.StepDeformation(1f / 60f, null);
                float speed = 3.0f;
                for (int i = 0; i < 20; i++)
                {
                    speed += 32f / 60f;
                    nikoGo.transform.position += Vector3.forward * (speed / 60f);
                    ctrl.StepDeformation(1f / 60f, null);
                }

                Assert.AreEqual(0f, ctrl.CurrentIntensity, 1e-4f,
                    "General locomotion and rapid acceleration must leave Niko completely undeformed.");
                Assert.AreEqual(0, ctrl.TotalEchoesSpawned,
                    "No contour echoes may spawn during normal locomotion.");
            }
            finally
            {
                Object.DestroyImmediate(nikoGo);
                Object.DestroyImmediate(cfg);
            }
        }

        [Test]
        public void ProjectileCounterSpinSequence_FollowsRotationalSwingPeaksTapersAndRecoversCleanly()
        {
            GameObject camGo = new("TestOrthoCam");
            GameObject nikoGo = new("TestNikoCounterSpin");
            GameObject bodyGo = new("Niko_Body");
            GameObject eyesGo = new("Niko_Eyes");
            GameObject shadowGo = new("ContactShadowDisc");
            Mesh dummyMesh = BuildDummyMesh();
            Material bodyMat = CreateOptionalMaterial("Stylized/Character Lit");
            Material eyeMat = CreateOptionalMaterial("Stylized/Character Eyes");
            MangaMotionDeformConfig cfg = ScriptableObject.CreateInstance<MangaMotionDeformConfig>();

            try
            {
                Camera cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = 7f;
                cam.transform.rotation = Quaternion.Euler(45f, 225f, 0f);
                cam.transform.position = -(cam.transform.forward * 20f);

                bodyGo.transform.SetParent(nikoGo.transform, false);
                bodyGo.AddComponent<MeshFilter>().sharedMesh = dummyMesh;
                MeshRenderer bodyRend = bodyGo.AddComponent<MeshRenderer>();
                bodyRend.sharedMaterial = bodyMat;

                eyesGo.transform.SetParent(nikoGo.transform, false);
                eyesGo.AddComponent<MeshFilter>().sharedMesh = dummyMesh;
                MeshRenderer eyeRend = eyesGo.AddComponent<MeshRenderer>();
                eyeRend.sharedMaterial = eyeMat;

                shadowGo.transform.SetParent(nikoGo.transform, false);
                shadowGo.AddComponent<MeshFilter>().sharedMesh = dummyMesh;
                MeshRenderer shadowRend = shadowGo.AddComponent<MeshRenderer>();

                // Seed pre-existing MPB properties (arm smear & eye blink) to guarantee zero stomp
                MaterialPropertyBlock preBody = new();
                preBody.SetFloat(SmearStretchId, 1.25f);
                bodyRend.SetPropertyBlock(preBody);

                MaterialPropertyBlock preEyes = new();
                preEyes.SetFloat(EyeShutId, 0.50f);
                eyeRend.SetPropertyBlock(preEyes);

                // Verify envelope shape: 0 at start -> peaks in main swing -> tapers toward release
                Assert.AreEqual(0f, CharacterMangaMotionDeformController.EvaluateCounterSpinEnvelope(0f, cfg), 1e-4f);
                float envMid = CharacterMangaMotionDeformController.EvaluateCounterSpinEnvelope(0.40f, cfg);
                float envPreRelease = CharacterMangaMotionDeformController.EvaluateCounterSpinEnvelope(0.88f, cfg);
                Assert.Greater(envMid, 0.95f, "Mid-spin swing must reach peak deformation envelope.");
                Assert.Less(envPreRelease, 0.45f, "Approaching projectile release must smoothly taper deformation.");
                Assert.Greater(envMid, envPreRelease * 2.0f);

                CharacterMangaMotionDeformController ctrl = nikoGo.AddComponent<CharacterMangaMotionDeformController>();
                ctrl.Configure(cfg);

                Assert.IsTrue(CharacterMangaMotionDeformController.ShouldApplyToRenderer(bodyRend));
                Assert.IsTrue(CharacterMangaMotionDeformController.ShouldApplyToRenderer(eyeRend));
                Assert.IsFalse(CharacterMangaMotionDeformController.ShouldApplyToRenderer(shadowRend));

                // Drive rotational spin-and-swing sequence across a 360-degree diagonal orbit
                float peakObservedIntensity = 0f;
                Vector3 peakDirSample = Vector3.zero;
                Vector3 laterDirSample = Vector3.zero;
                float lateSpinIntensity = 0f;

                int totalSpinFrames = 26;
                for (int i = 1; i <= totalSpinFrames; i++)
                {
                    float u = i / (float)totalSpinFrames;
                    float theta = u * Mathf.PI * 2f;
                    // Rotating 3D diagonal swing tangent (tilted 35 deg)
                    Vector3 rotTangent = new Vector3(
                        Mathf.Cos(theta),
                        Mathf.Sin(theta) * 0.45f,
                        Mathf.Sin(theta)).normalized;

                    float env = CharacterMangaMotionDeformController.EvaluateCounterSpinEnvelope(u, cfg);
                    bool captureEcho = (i == 6 || i == 11 || i == 15);
                    Assert.IsTrue(ctrl.DriveSequenceFrame(MangaDeformActionKind.ProjectileCounterSpin, rotTangent, env, captureEcho));
                    ctrl.StepDeformation(1f / 60f, cam);

                    if (i == 11)
                    {
                        peakObservedIntensity = ctrl.CurrentIntensity;
                        peakDirSample = ctrl.CurrentDirectionWS;
                    }
                    else if (i == 24)
                    {
                        laterDirSample = ctrl.CurrentDirectionWS;
                        lateSpinIntensity = ctrl.CurrentIntensity;
                    }
                }

                Assert.Greater(peakObservedIntensity, 0.78f,
                    "Peak spin-and-swing must produce expressive manga deformation.");
                Assert.Less(lateSpinIntensity, peakObservedIntensity * 0.72f,
                    "Deformation must taper down as Niko approaches projectile release.");
                Assert.Less(Vector3.Dot(peakDirSample.normalized, laterDirSample.normalized), 0.35f,
                    "Deformation axis must dynamically rotate along Niko's live 3D swing tangent.");
                Assert.GreaterOrEqual(ctrl.TotalEchoesSpawned, 2,
                    "Peak rotational swing must capture colorized contour echoes.");

                // Verify MPBs wrote cleanly to Body & Eyes WITHOUT stomping existing properties
                MaterialPropertyBlock readBody = new();
                bodyRend.GetPropertyBlock(readBody);
                Assert.Greater(readBody.GetVector(DeformParamsId).x, 0.15f);
                Assert.Greater(readBody.GetVector(SmearParamsId).x, 0.08f);
                Vector3 writtenDir = readBody.GetVector(DirWSId);
                Assert.Greater(writtenDir.sqrMagnitude, 0.50f,
                    "Live rotational swing tangent vector must be written to _MangaDeformDirWS.");
                Assert.AreEqual(1.25f, readBody.GetFloat(SmearStretchId), 1e-4f,
                    "Existing StylizedSkinnedSmear MPB values must remain untouched.");

                MaterialPropertyBlock readEyes = new();
                eyeRend.GetPropertyBlock(readEyes);
                Assert.Greater(readEyes.GetVector(DeformParamsId).x, 0.15f,
                    "Eyes must stay synchronized with head deformation during spin.");
                Assert.AreEqual(0.50f, readEyes.GetFloat(EyeShutId), 1e-4f,
                    "Existing CharacterEyeController MPB values must remain untouched.");

                // Release & recovery: stop driving sequence -> smooth restore to exact 0 with zero artifacts
                for (int i = 0; i < 45; i++)
                {
                    ctrl.StepDeformation(1f / 60f, cam);
                }

                Assert.AreEqual(0f, ctrl.CurrentIntensity, 1e-4f,
                    "Niko must smoothly recover exact normal proportions after projectile release.");
                Assert.AreEqual(0, ctrl.ActiveEchoCount, "All rotational contour echoes must expire cleanly.");

                bodyRend.GetPropertyBlock(readBody);
                Assert.AreEqual(0f, readBody.GetVector(DeformParamsId).x, 1e-4f,
                    "Renderer deformation MPB intensity must reset cleanly to 0 after recovery.");
            }
            finally
            {
                Object.DestroyImmediate(camGo);
                Object.DestroyImmediate(nikoGo);
                Object.DestroyImmediate(dummyMesh);
                if (bodyMat != null) Object.DestroyImmediate(bodyMat);
                if (eyeMat != null) Object.DestroyImmediate(eyeMat);
                Object.DestroyImmediate(cfg);
            }
        }

        [Test]
        public void OptInExtensibility_ExplicitlyEnablingSelectedSequenceAllowsControlledActivation()
        {
            GameObject nikoGo = new("TestNikoExtensibility");
            MangaMotionDeformConfig cfg = ScriptableObject.CreateInstance<MangaMotionDeformConfig>();

            try
            {
                CharacterMangaMotionDeformController ctrl = nikoGo.AddComponent<CharacterMangaMotionDeformController>();
                ctrl.Configure(cfg);

                // Disabled by default -> refused
                Assert.IsFalse(ctrl.TriggerAction(MangaDeformActionKind.PunchAttack, Vector3.right));

                // Designer explicitly opts in PunchAttack -> activates cleanly and settles back to 0
                cfg.punchAttack.enabled = true;
                Assert.IsTrue(ctrl.TriggerAction(MangaDeformActionKind.PunchAttack, Vector3.right, 1f, trackLiveVelocity: false));
                Assert.AreEqual(MangaDeformActionKind.PunchAttack, ctrl.ActiveActionKind);

                for (int i = 0; i < 6; i++)
                {
                    ctrl.StepDeformation(1f / 60f, null);
                }
                Assert.Greater(ctrl.CurrentIntensity, 0.65f);
                Assert.Greater(Vector3.Dot(ctrl.CurrentDirectionWS, Vector3.right), 0.92f);

                for (int i = 0; i < 45; i++)
                {
                    ctrl.StepDeformation(1f / 60f, null);
                }
                Assert.AreEqual(0f, ctrl.CurrentIntensity, 1e-4f);
            }
            finally
            {
                Object.DestroyImmediate(nikoGo);
                Object.DestroyImmediate(cfg);
            }
        }

        private static Mesh BuildDummyMesh()
        {
            Mesh m = new() { name = "DummyMangaMesh" };
            m.vertices = new[] { Vector3.zero, new Vector3(0.4f, 1.8f, 0f), new Vector3(-0.4f, 1.8f, 0f) };
            m.normals = new[] { Vector3.back, Vector3.back, Vector3.back };
            m.uv = new[] { Vector2.zero, Vector2.up, Vector2.one };
            m.triangles = new[] { 0, 1, 2 };
            m.RecalculateBounds();
            return m;
        }

        private static Material CreateOptionalMaterial(string shaderName)
        {
            Shader sh = Shader.Find(shaderName);
            return sh != null ? new Material(sh) : null;
        }
    }
}
