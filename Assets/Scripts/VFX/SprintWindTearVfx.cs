using EtherealStar.Character;
using EtherealStar.Lighting;
using UnityEngine;
using UnityEngine.Rendering;
using EtherealStar.Locomotion;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Stylized anime sprint / fast-jump / fast-fall wind tear streaks around Niko,
    /// migrated 1:1 from RigelFrix.github.io (world-wind-tear.js + world-niko-hitboxes.js sampling).
    /// Renders 32 pooled quads via zero-GC Graphics.DrawMesh + MaterialPropertyBlock (allocated in Awake).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(215)]
    [AddComponentMenu("Ethereal Star/VFX/Sprint Wind Tear VFX")]
    public sealed class SprintWindTearVfx : MonoBehaviour
    {
        private const int PoolSize = 32;

        private static readonly Color DayHi = new(1.0f, 1.0f, 1.0f, 1f);
        private static readonly Color DayLo = new(0.78f, 0.82f, 0.90f, 1f);
        private static readonly Color NightHi = new(0.90f, 0.93f, 1.0f, 1f);
        private static readonly Color NightLo = new(0.55f, 0.62f, 0.78f, 1f);

        private static readonly int HiColorId = Shader.PropertyToID("_HiColor");
        private static readonly int LoColorId = Shader.PropertyToID("_LoColor");
        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
        private static readonly int ClipId = Shader.PropertyToID("_Clip");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");
        private static readonly int EffectTimeId = Shader.PropertyToID("_EffectTime");

        private static readonly string[] BoneNames =
        {
            "Hips", "Spine", "Spine1", "Spine2", "Neck", "Head",
            "LeftShoulder", "RightShoulder", "LeftArm", "RightArm",
            "LeftForeArm", "RightForeArm", "LeftHand", "RightHand",
            "LeftUpLeg", "RightUpLeg", "LeftLeg", "RightLeg",
            "LeftFoot", "RightFoot",
        };

        private readonly struct BodySegmentDef
        {
            public readonly string From;
            public readonly string To;
            public readonly float Radius;
            public readonly Vector3 LocalOffset;
            public readonly bool IsSpan;

            public BodySegmentDef(string bone, float radius, Vector3 localOffset)
            {
                From = bone;
                To = null;
                Radius = radius;
                LocalOffset = localOffset;
                IsSpan = false;
            }

            public BodySegmentDef(string from, string to, float radius)
            {
                From = from;
                To = to;
                Radius = radius;
                LocalOffset = Vector3.zero;
                IsSpan = true;
            }
        }

        // Exact 15 Mixamo body segments from world-niko-hitboxes.js
        private static readonly BodySegmentDef[] BodySegments =
        {
            new("Head", 0.16f, new Vector3(0f, 0.14f, 0.02f)),
            new("Spine1", "Neck", 0.18f),
            new("Hips", 0.17f, new Vector3(0f, 0.02f, 0f)),
            new("LeftArm", "LeftForeArm", 0.07f),
            new("LeftForeArm", "LeftHand", 0.06f),
            new("LeftHand", 0.07f, Vector3.zero),
            new("RightArm", "RightForeArm", 0.07f),
            new("RightForeArm", "RightHand", 0.06f),
            new("RightHand", 0.07f, Vector3.zero),
            new("LeftUpLeg", "LeftLeg", 0.09f),
            new("LeftLeg", "LeftFoot", 0.07f),
            new("LeftFoot", "LeftToeBase", 0.07f),
            new("RightUpLeg", "RightLeg", 0.09f),
            new("RightLeg", "RightFoot", 0.07f),
            new("RightFoot", "RightToeBase", 0.07f),
        };

        private sealed class Streak
        {
            public bool Alive;
            public Vector3 Position;
            public Vector3 Velocity;
            public Vector3 Axis = Vector3.forward;
            public float Age;
            public float Life = 0.28f;
            public float Len0 = 0.35f;
            public float Len1 = 0.90f;
            public float Thick = 0.08f;
            public float BaseAlpha = 1f;
            public float Seed;
            public MaterialPropertyBlock Mpb;
        }

        [Header("Optional Material (Auto-Created From Shader When Empty)")]
        [SerializeField] private Material windTearMaterial;

        [Header("Tuning")]
        [SerializeField] private bool enableWindTears = true;
        [Range(0.25f, 2f)] [SerializeField] private float globalScale = 1.0f;
        [Range(0.25f, 2f)] [SerializeField] private float densityScale = 1.0f;

        private Streak[] pool;
        private Mesh quadMesh;
        private Material runtimeMaterial;
        private StylizedSceneLighting sceneLighting;
        private CharacterHitboxes characterHitboxes;

        private float effectClock;
        private float spawnAcc;
        private float strength;
        private int totalSpawnCount;
        private Vector3 travelFwd = Vector3.forward;
        private Vector3 travelRight = Vector3.right;
        private Vector3 travelOrthoUp = Vector3.up;

        public float Strength => strength;
        public int SpawnCount => totalSpawnCount;

        private void Awake()
        {
            pool = new Streak[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                pool[i] = new Streak
                {
                    Seed = Random.value * 50f,
                    Mpb = new MaterialPropertyBlock(),
                };
            }

            quadMesh = BuildUnitQuad();
            EnsureMaterial();
            sceneLighting = FindAnyObjectByType<StylizedSceneLighting>();
            characterHitboxes = GetComponent<CharacterHitboxes>() ?? GetComponentInParent<CharacterHitboxes>();
        }

        private void OnDestroy()
        {
            if (quadMesh != null) Destroy(quadMesh);
            if (runtimeMaterial != null) Destroy(runtimeMaterial);
        }

        private void EnsureMaterial()
        {
            if (windTearMaterial != null) return;
            Shader sh = Shader.Find("Stylized/Wind Tear");
            if (sh == null)
            {
                sh = Shader.Find("Universal Render Pipeline/Unlit");
            }
            if (sh != null)
            {
                runtimeMaterial = new Material(sh) { name = "Runtime_StylizedWindTear" };
                windTearMaterial = runtimeMaterial;
            }
        }

        private static Mesh BuildUnitQuad()
        {
            Mesh m = new() { name = "SprintWindTearQuad" };
            m.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f),
            };
            m.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f),
            };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// Pure activation strength curve matching world-wind-tear.js lines 310-321:
        /// active during sprint (>6.5 m/s, sprint >0.45), airborne sprint jumps, or fast falls (velY &lt; -9.5).
        /// </summary>
        public static float ComputeTargetStrength(float sprint, float speed, float velY, bool airborne)
        {
            float groundTarget = (sprint > 0.45f && speed > 6.5f)
                ? SmoothStep(0.45f, 1.0f, sprint)
                : 0f;

            float airTarget = 0f;
            if (airborne)
            {
                if (sprint > 0.45f && speed > 6.5f)
                {
                    airTarget = Mathf.Max(airTarget, SmoothStep(0.45f, 1.0f, sprint) * 0.92f);
                }
                if (velY < -9.5f)
                {
                    airTarget = Mathf.Max(airTarget, SmoothStep(9.5f, 15.0f, -velY));
                }
            }

            return Mathf.Max(groundTarget, airTarget);
        }

        /// <summary>
        /// Computes billboard rotation with local +X aligned along the screen-space projection of <paramref name="worldAxis"/>.
        /// </summary>
        public static Quaternion ComputeStreakRotation(Vector3 worldAxis, Quaternion cameraRotation)
        {
            Vector3 camRight = cameraRotation * Vector3.right;
            Vector3 camUp = cameraRotation * Vector3.up;
            float sx = Vector3.Dot(worldAxis, camRight);
            float sy = Vector3.Dot(worldAxis, camUp);
            if (sx * sx + sy * sy <= 1e-6f)
            {
                return cameraRotation;
            }
            float angleDeg = Mathf.Atan2(sy, sx) * Mathf.Rad2Deg;
            return cameraRotation * Quaternion.AngleAxis(angleDeg, Vector3.forward);
        }

        /// <summary>
        /// Steps sprint/jump/fall wind tear emission, drift, dissolve, and renders all active streaks.
        /// Called from CharacterLocomotionController.LateUpdate after pose evaluation.
        /// </summary>
        public void StepAndRender(
            CharacterRigController rig,
            Transform rootTransform,
            Vector3 moveDir,
            float facingYawRad,
            float sprint,
            float speed,
            float velY,
            bool airborne,
            float dt)
        {
            if (!enableWindTears || pool == null || windTearMaterial == null || quadMesh == null) return;
            if (dt <= 1e-6f) return;

            effectClock += dt;

            // Read daylight/night factor from active RigelFrix lighting rig
            float envLight = 1f;
            float envNight = 0f;
            if (sceneLighting != null)
            {
                StylizedLightingSample sample = sceneLighting.CurrentSample;
                envLight = Mathf.Clamp01(sample.Day * (1f - sample.Storm * 0.35f));
                envNight = Mathf.Clamp01(sample.Night);
            }

            float target = ComputeTargetStrength(sprint, speed, velY, airborne);
            strength = Mathf.Lerp(strength, target, 1f - Mathf.Exp(-(target > strength ? 14f : 8f) * dt));

            // True 3D travel axis: combines horizontal moveDir * speed with vertical velY during jumps/falls
            float hLen = Mathf.Sqrt(moveDir.x * moveDir.x + moveDir.z * moveDir.z);
            float fx = hLen > 1e-4f ? moveDir.x / hLen : Mathf.Sin(facingYawRad);
            float fz = hLen > 1e-4f ? moveDir.z / hLen : Mathf.Cos(facingYawRad);
            float hSpd = airborne ? Mathf.Max(0f, speed) : Mathf.Max(1f, speed);
            float vSpd = airborne ? velY : 0f;

            travelFwd = new Vector3(fx * hSpd, vSpd, fz * hSpd);
            if (travelFwd.sqrMagnitude < 1e-6f)
            {
                travelFwd = new Vector3(Mathf.Sin(facingYawRad), 0f, Mathf.Cos(facingYawRad));
            }
            else
            {
                travelFwd.Normalize();
            }

            Vector3 refAxis = Mathf.Abs(travelFwd.y) > 0.92f ? Vector3.right : Vector3.up;
            travelRight = Vector3.Cross(refAxis, travelFwd).normalized;
            travelOrthoUp = Vector3.Cross(travelFwd, travelRight).normalized;

            if (strength > 0.08f)
            {
                spawnAcc += dt * (6f + strength * 18f) * densityScale;
                while (spawnAcc >= 1f)
                {
                    spawnAcc -= 1f;
                    EmitOne(rig, rootTransform, Mathf.Max(0.5f, strength));
                }
            }
            else
            {
                spawnAcc = 0f;
            }

            Camera cam = Camera.main;
            if (cam == null) return;
            Quaternion camRot = cam.transform.rotation;

            float gain = 0.8f + Mathf.Clamp01(envLight) * 0.2f;
            Color hiCol = Color.Lerp(DayHi, NightHi, Mathf.Clamp01(envNight) * 0.7f) * gain;
            Color loCol = Color.Lerp(DayLo, NightLo, Mathf.Clamp01(envNight) * 0.7f) * gain;
            hiCol.a = 1f;
            loCol.a = 1f;

            float velDamp = Mathf.Exp(-3.2f * dt);

            for (int i = 0; i < PoolSize; i++)
            {
                Streak s = pool[i];
                if (!s.Alive) continue;

                s.Age += dt;
                float t = Mathf.Clamp01(s.Age / Mathf.Max(0.01f, s.Life));
                if (t >= 1f)
                {
                    s.Alive = false;
                    continue;
                }

                const float spawnEnd = 0.10f;
                const float holdEnd = 0.45f;
                float clip;
                float alpha;
                float grow;

                if (t < spawnEnd)
                {
                    float u = t / spawnEnd;
                    grow = u * u * (3f - 2f * u);
                    alpha = Mathf.Min(1f, u * 3f);
                    clip = 0f;
                }
                else if (t < holdEnd)
                {
                    float u = (t - spawnEnd) / (holdEnd - spawnEnd);
                    grow = 1f + u * 0.55f;
                    alpha = 1f;
                    clip = u * 0.10f;
                }
                else
                {
                    float u = (t - holdEnd) / (1f - holdEnd);
                    grow = 1.55f + u * 0.50f;
                    clip = 0.10f + u * u * 0.85f;
                    alpha = u > 0.85f ? 1f - (u - 0.85f) / 0.15f : 1f;
                }

                alpha *= s.BaseAlpha * (0.85f + envLight * 0.15f);

                s.Velocity *= velDamp;
                s.Position += s.Velocity * dt;

                float len = Mathf.Lerp(s.Len0, s.Len1, Mathf.Clamp01(grow)) * globalScale;
                float thick = s.Thick * (0.95f + s.BaseAlpha * 0.35f) * globalScale;

                Quaternion rot = ComputeStreakRotation(s.Axis, camRot);
                Matrix4x4 trs = Matrix4x4.TRS(s.Position, rot, new Vector3(len, thick, 1f));

                s.Mpb.SetColor(HiColorId, hiCol);
                s.Mpb.SetColor(LoColorId, loCol);
                s.Mpb.SetFloat(AlphaId, alpha);
                s.Mpb.SetFloat(ClipId, clip);
                s.Mpb.SetFloat(SeedId, s.Seed);
                s.Mpb.SetFloat(EffectTimeId, effectClock);

                Graphics.DrawMesh(
                    quadMesh,
                    trs,
                    windTearMaterial,
                    gameObject.layer,
                    null,
                    0,
                    s.Mpb,
                    ShadowCastingMode.Off,
                    receiveShadows: false,
                    probeAnchor: null,
                    lightProbeUsage: LightProbeUsage.Off);
            }
        }

        private void EmitOne(CharacterRigController rig, Transform rootTransform, float alphaScale)
        {
            // ~40% lead ahead of motion, ~60% trail behind
            float leadSign = Random.value < 0.40f ? 1f : -1f;
            Vector3 along = travelFwd * leadSign;

            // Sample directly from unified CharacterHitboxes (world-niko-hitboxes.js) when available
            if (characterHitboxes == null)
            {
                characterHitboxes = GetComponent<CharacterHitboxes>() ?? GetComponentInParent<CharacterHitboxes>();
            }
            if (characterHitboxes != null && characterHitboxes.TrySamplePoint(out Vector3 spawnPos))
            {
                spawnPos += along * (0.05f + Random.value * 0.18f);
            }
            else if (TrySampleBodyPoint(rig, rootTransform, out spawnPos))
            {
                spawnPos += along * (0.05f + Random.value * 0.18f);
            }
            else if (rootTransform != null)
            {
                Vector3 rp = rootTransform.position;
                spawnPos = new Vector3(
                    rp.x + (Random.value - 0.5f) * 0.7f,
                    rp.y + 0.25f + Random.value * 1.9f,
                    rp.z + (Random.value - 0.5f) * 0.7f) + along * (0.10f + Random.value * 0.15f);
            }
            else
            {
                return;
            }

            Streak s = TakeSlot();
            totalSpawnCount++;
            s.Alive = true;
            s.Age = 0f;
            s.Life = 0.20f + Random.value * 0.16f;
            s.Len0 = 0.32f + Random.value * 0.20f;
            s.Len1 = 0.82f + Random.value * 0.58f;
            s.Thick = 0.055f + Random.value * 0.05f;
            s.BaseAlpha = Mathf.Clamp(alphaScale, 0.35f, 1f);
            s.Axis = travelFwd;
            s.Seed = Random.value * 50f;
            s.Position = spawnPos;

            float drift = (1.2f + Random.value * 1.8f) * leadSign;
            s.Velocity = travelFwd * drift +
                         travelRight * ((Random.value - 0.5f) * 0.5f) +
                         travelOrthoUp * ((Random.value - 0.5f) * 0.35f);
        }

        private bool TrySampleBodyPoint(CharacterRigController rig, Transform rootTransform, out Vector3 point)
        {
            point = Vector3.zero;
            if (rig == null) return false;

            // 85% prefer oriented body-segment spans (head/torso/arms/legs/feet)
            if (Random.value < 0.85f)
            {
                BodySegmentDef seg = BodySegments[Random.Range(0, BodySegments.Length)];
                if (seg.IsSpan)
                {
                    if (rig.TryGetBone(seg.From, out Transform a) && a != null &&
                        rig.TryGetBone(seg.To, out Transform b) && b != null)
                    {
                        Vector3 p = Vector3.Lerp(a.position, b.position, Random.value);
                        point = p + Random.onUnitSphere * seg.Radius;
                        return true;
                    }
                }
                else if (rig.TryGetBone(seg.From, out Transform bone) && bone != null)
                {
                    Vector3 center = bone.position + bone.rotation * seg.LocalOffset;
                    point = center + Random.onUnitSphere * seg.Radius;
                    return true;
                }
            }

            // Bone fallback with radial push away from torso center
            string boneName = BoneNames[Random.Range(0, BoneNames.Length)];
            if (rig.TryGetBone(boneName, out Transform picked) && picked != null)
            {
                Vector3 bp = picked.position;
                Vector3 center = rootTransform != null ? rootTransform.position + Vector3.up * 1.05f : bp;
                Vector3 outward = bp - center;
                if (outward.sqrMagnitude > 1e-6f)
                {
                    bp += outward.normalized * (0.06f + Random.value * 0.18f);
                }
                bp += new Vector3(
                    (Random.value - 0.5f) * 0.12f,
                    (Random.value - 0.5f) * 0.10f,
                    (Random.value - 0.5f) * 0.12f);
                point = bp;
                return true;
            }

            return false;
        }

        private Streak TakeSlot()
        {
            Streak oldest = pool[0];
            for (int i = 0; i < PoolSize; i++)
            {
                if (!pool[i].Alive) return pool[i];
                if (pool[i].Age > oldest.Age) oldest = pool[i];
            }
            return oldest;
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(1e-5f, edge1 - edge0));
            return t * t * (3f - 2f * t);
        }
    }
}
