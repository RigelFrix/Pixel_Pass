using EtherealStar.CameraRig;
using EtherealStar.Combat;
using EtherealStar.Lighting;
using UnityEngine;
using UnityEngine.Rendering;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Reusable, zero-GC pooled anime speed-line VFX for fast melee attacks, spins, and high-speed
    /// blitz dashes. Keeps the character's 3D mesh and weapon 100% crisp (zero mesh smearing/warping)
    /// while streaming dual-polarity anime speed needles (bright white/silver + crisp dark ink contrast
    /// lines) along both body blitz trajectories and fast weapon blade sweeps.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(172)]
    [AddComponentMenu("Ethereal Star/VFX/Combat Speed Lines VFX")]
    public sealed class CombatSpeedLinesVfx : MonoBehaviour
    {
        private const int PoolSize = 72;

        private static readonly Color WhiteHiDay = new(1.00f, 1.00f, 0.99f, 1f);
        private static readonly Color WhiteLoDay = new(0.92f, 0.92f, 0.91f, 1f);
        private static readonly Color WhiteHiNight = new(0.92f, 0.96f, 1.00f, 1f);
        private static readonly Color WhiteLoNight = new(0.56f, 0.66f, 0.84f, 1f);
        private static readonly Color InkHi = new(0.11f, 0.12f, 0.16f, 1f);
        private static readonly Color InkLo = new(0.043f, 0.043f, 0.063f, 1f); // #0b0b10

        private static readonly int HiColorId = Shader.PropertyToID("_HiColor");
        private static readonly int LoColorId = Shader.PropertyToID("_LoColor");
        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
        private static readonly int ClipId = Shader.PropertyToID("_Clip");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");
        private static readonly int EffectTimeId = Shader.PropertyToID("_EffectTime");

        private sealed class SpeedLine
        {
            public bool Alive;
            public bool IsInkLine;
            public Vector3 Position;
            public Vector3 Velocity;
            public Vector3 Axis = Vector3.forward;
            public float Age;
            public float Life = 0.22f;
            public float Len0 = 0.85f;
            public float Len1 = 2.20f;
            public float Thick = 0.055f;
            public float BaseAlpha = 0.92f;
            public float Drag = 5.2f;
            public float Seed;
            public MaterialPropertyBlock Mpb;
        }

        [Header("References")]
        [SerializeField] private HumanoidWeaponMount weaponMount;
        [SerializeField] private Material speedLineMaterial;

        [Header("Anime Speed Line Tuning")]
        [SerializeField] private bool enableSpeedLines = true;
        [Range(0.25f, 2.5f)] [SerializeField] private float densityScale = 1.15f;
        [Range(0.35f, 2.5f)] [SerializeField] private float lengthScale = 1.0f;
        [Range(0f, 0.65f)]
        [Tooltip("Fraction of dark #0b0b10 anime ink lines mixed with bright white streaks so speed blitzes pop sharply on bright daytime floors.")]
        [SerializeField] private float inkContrastRatio = 0.22f;

        [Tooltip("Body horizontal speed (m/s) above which full-body linear speed-blitz lines stream along the rush corridor.")]
        [Min(2f)] [SerializeField] private float blitzBodySpeedThreshold = 7.5f;

        [Tooltip("Weapon tip speed (m/s) above which weapon-tangent speed lines whip along the swing arc.")]
        [Min(2f)] [SerializeField] private float bladeSweepSpeedThreshold = 5.5f;

        private SpeedLine[] pool;
        private Mesh quadMesh;
        private Material runtimeMaterial;
        private StylizedSceneLighting sceneLighting;
        private bool initialized;

        private float effectClock;
        private float bodySpawnAcc;
        private float bladeSpawnAcc;
        private bool hasPrevPose;
        private Vector3 prevRootPos;
        private bool hasPrevRightTip;
        private Vector3 prevRightTipPos;
        private bool hasPrevLeftTip;
        private Vector3 prevLeftTipPos;
        private uint rngState = 0x7A4B91C3u;

        private int totalSpawnedCount;
        private int totalInkSpawnedCount;
        private int totalBlitzSpawnedCount;
        private float lastEnvelope01;

        public int ActiveLineCount
        {
            get
            {
                if (pool == null) return 0;
                int c = 0;
                for (int i = 0; i < pool.Length; i++)
                    if (pool[i].Alive) c++;
                return c;
            }
        }

        public int TotalSpawnedCount => totalSpawnedCount;
        public int TotalInkSpawnedCount => totalInkSpawnedCount;
        public int TotalBlitzSpawnedCount => totalBlitzSpawnedCount;
        public float LastEnvelope01 => lastEnvelope01;
        public bool HasActiveLines => ActiveLineCount > 0;

        public void Configure(HumanoidWeaponMount mount = null, Material customMaterial = null)
        {
            if (mount != null) weaponMount = mount;
            if (customMaterial != null) speedLineMaterial = customMaterial;
            EnsureInitialized();
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnDisable()
        {
            ResetEmission(clearActiveLines: true);
        }

        private void OnDestroy()
        {
            if (quadMesh != null)
            {
                if (Application.isPlaying) Destroy(quadMesh);
                else DestroyImmediate(quadMesh);
                quadMesh = null;
            }
            if (runtimeMaterial != null)
            {
                if (Application.isPlaying) Destroy(runtimeMaterial);
                else DestroyImmediate(runtimeMaterial);
                runtimeMaterial = null;
            }
        }

        public void EnsureInitialized()
        {
            if (initialized) return;

            if (weaponMount == null) weaponMount = GetComponent<HumanoidWeaponMount>();
            if (sceneLighting == null) sceneLighting = FindAnyObjectByType<StylizedSceneLighting>();

            rngState ^= (uint)(GetInstanceID() * 2654435761u);
            if (rngState == 0u) rngState = 0x7A4B91C3u;

            pool = new SpeedLine[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                pool[i] = new SpeedLine
                {
                    Seed = NextFloat01() * 64f,
                    Mpb = new MaterialPropertyBlock(),
                };
            }

            quadMesh = BuildUnitQuad();
            EnsureMaterial();
            initialized = true;
        }

        /// <summary>
        /// Stops new speed-line tracking cleanly (leaves existing streaks to dissolve unless
        /// <paramref name="clearActiveLines"/> is true).
        /// </summary>
        public void ResetEmission(bool clearActiveLines = false)
        {
            hasPrevPose = false;
            hasPrevRightTip = false;
            hasPrevLeftTip = false;
            bodySpawnAcc = 0f;
            bladeSpawnAcc = 0f;
            lastEnvelope01 = 0f;

            if (clearActiveLines && pool != null)
            {
                for (int i = 0; i < pool.Length; i++)
                {
                    pool[i].Alive = false;
                }
            }
        }

        /// <summary>
        /// Steps speed-line emission, ballistic drag drift, and stylized GPU rendering.
        /// Call from LateUpdate right after Animator pose evaluation (also callable directly in EditMode tests).
        /// </summary>
        public void StepAndRender(
            float dt,
            float envelope01,
            float intensityScale,
            Vector3 fallbackForward,
            bool isBlitzRush,
            Camera activeCamera = null)
        {
            if (!enableSpeedLines) return;
            if (!initialized) EnsureInitialized();
            if (dt <= 1e-6f || pool == null || quadMesh == null) return;

            effectClock += dt;

            float env = Mathf.Clamp01(envelope01) * Mathf.Clamp(intensityScale, 0f, 2.2f);
            lastEnvelope01 = env;

            Vector3 currRootPos = transform.position;
            Vector3 flatFwd = fallbackForward.sqrMagnitude > 1e-4f
                ? new Vector3(fallbackForward.x, 0f, fallbackForward.z).normalized
                : (transform.forward.sqrMagnitude > 1e-4f ? new Vector3(transform.forward.x, 0f, transform.forward.z).normalized : Vector3.forward);

            Vector3 rBase = Vector3.zero;
            Vector3 rTip = Vector3.zero;
            bool hasRightBlade = weaponMount != null && weaponMount.TryGetWeaponBladeSegment(WeaponHandSlot.RightHand, out rBase, out rTip);
            Vector3 lBase = Vector3.zero;
            Vector3 lTip = Vector3.zero;
            bool hasLeftBlade = weaponMount != null && weaponMount.TryGetWeaponBladeSegment(WeaponHandSlot.LeftHand, out lBase, out lTip);

            if (env > 0.02f)
            {
                // 1. Full-body speed-blitz corridor lines (sub-stepped across prevRoot -> currRoot so 43 m/s dashes never gap!)
                Vector3 bodyDelta = hasPrevPose ? (currRootPos - prevRootPos) : Vector3.zero;
                Vector3 bodyFlatDelta = new Vector3(bodyDelta.x, 0f, bodyDelta.z);
                float bodyDist = bodyFlatDelta.magnitude;
                float bodySpeed = bodyDist / dt;

                if (bodySpeed >= blitzBodySpeedThreshold || (isBlitzRush && env > 0.25f))
                {
                    Vector3 rushDir = bodyDist > 0.015f ? (bodyFlatDelta / bodyDist) : flatFwd;
                    float speedNorm = Mathf.Clamp01((Mathf.Max(bodySpeed, isBlitzRush ? 18f : 0f) - blitzBodySpeedThreshold) / 28f);
                    float effStr = Mathf.Clamp(env * Mathf.Lerp(0.75f, 1.35f, speedNorm), 0.35f, 1.85f);

                    // Distance-driven + time-driven emission guarantees crisp continuous lines even at 43 m/s
                    float distLines = bodyDist * (isBlitzRush ? 3.8f : 1.9f) * densityScale;
                    float timeLines = dt * (isBlitzRush ? 42f : 20f) * effStr * densityScale;
                    bodySpawnAcc += Mathf.Max(distLines, timeLines);

                    int toEmit = Mathf.Min(10, Mathf.FloorToInt(bodySpawnAcc));
                    if (toEmit > 0)
                    {
                        bodySpawnAcc -= toEmit;
                        Vector3 segStart = hasPrevPose ? prevRootPos : currRootPos;
                        for (int i = 0; i < toEmit; i++)
                        {
                            float t = toEmit > 1 ? (i + NextFloat01()) / toEmit : NextFloat01();
                            Vector3 sampleOrigin = Vector3.Lerp(segStart, currRootPos, t);
                            EmitBodyBlitzLine(sampleOrigin, rushDir, effStr, isBlitzRush);
                        }
                    }
                }

                // 2. Crisp weapon-tangent speed lines for fast sword swings & lance tip rush
                if (hasRightBlade && hasPrevRightTip)
                {
                    EmitBladeSweepLines(rBase, rTip, prevRightTipPos, dt, env, isBlitzRush);
                }
                if (hasLeftBlade && hasPrevLeftTip)
                {
                    EmitBladeSweepLines(lBase, lTip, prevLeftTipPos, dt, env, isBlitzRush);
                }
            }
            else
            {
                bodySpawnAcc = 0f;
                bladeSpawnAcc = 0f;
            }

            hasPrevPose = true;
            prevRootPos = currRootPos;
            hasPrevRightTip = hasRightBlade;
            if (hasRightBlade) prevRightTipPos = rTip;
            hasPrevLeftTip = hasLeftBlade;
            if (hasLeftBlade) prevLeftTipPos = lTip;

            RenderAndAdvancePool(dt, activeCamera);
        }

        private void EmitBodyBlitzLine(Vector3 rootPos, Vector3 rushDir, float strength, bool isBlitzRush)
        {
            SpeedLine line = AcquireSlot();
            if (line == null) return;

            Vector3 up = Vector3.up;
            Vector3 right = Vector3.Cross(up, rushDir);
            if (right.sqrMagnitude < 1e-4f) right = Vector3.right;
            else right.Normalize();

            // Distribute cylindrically around the character's torso, shoulders, thighs, and weapon corridor
            float angle = NextFloat01() * Mathf.PI * 2f;
            float sideBias = Mathf.Cos(angle);
            float vertBias = Mathf.Sin(angle);

            float radialDist = Mathf.Lerp(isBlitzRush ? 0.30f : 0.36f, isBlitzRush ? 0.96f : 0.78f, NextFloat01());
            float centerHeight = Mathf.Lerp(0.32f, 1.82f, 0.5f + vertBias * 0.44f);
            float forwardJitter = Mathf.Lerp(-0.65f, 0.55f, NextFloat01());

            Vector3 spawnPos = rootPos
                + right * (sideBias * radialDist)
                + up * centerHeight
                + rushDir * forwardJitter;

            // Slight outward cone flare so the speed-line corridor reads dynamically from angled orthographic camera
            Vector3 axis = (rushDir + right * (sideBias * 0.045f) + up * ((NextFloat01() - 0.5f) * 0.035f)).normalized;
            bool isInk = NextFloat01() < inkContrastRatio;

            float baseLen = isBlitzRush
                ? Mathf.Lerp(1.35f, 2.85f, NextFloat01())
                : Mathf.Lerp(0.75f, 1.55f, NextFloat01());
            float finalLen = baseLen * Mathf.Lerp(1.20f, 1.55f, NextFloat01()) * lengthScale;
            float thick = isInk
                ? Mathf.Lerp(0.026f, 0.056f, NextFloat01())
                : Mathf.Lerp(0.034f, 0.078f, NextFloat01());

            line.Alive = true;
            line.IsInkLine = isInk;
            line.Position = spawnPos;
            line.Axis = axis;
            // Drift slightly backward relative to rush direction with fast drag so lines hang cleanly in the wake
            line.Velocity = -axis * Mathf.Lerp(2.2f, 5.8f, NextFloat01()) * Mathf.Clamp(strength, 0.6f, 1.5f);
            line.Age = 0f;
            line.Life = isBlitzRush ? Mathf.Lerp(0.18f, 0.32f, NextFloat01()) : Mathf.Lerp(0.14f, 0.24f, NextFloat01());
            line.Len0 = baseLen * lengthScale;
            line.Len1 = finalLen;
            line.Thick = thick;
            line.BaseAlpha = isInk ? Mathf.Lerp(0.78f, 0.94f, NextFloat01()) : Mathf.Lerp(0.82f, 0.98f, NextFloat01());
            line.Drag = isBlitzRush ? 5.6f : 4.8f;
            line.Seed = NextFloat01() * 97f;

            totalSpawnedCount++;
            if (isInk) totalInkSpawnedCount++;
            if (isBlitzRush) totalBlitzSpawnedCount++;
        }

        private void EmitBladeSweepLines(
            Vector3 bladeBase,
            Vector3 bladeTip,
            Vector3 prevTip,
            float dt,
            float strength,
            bool isBlitzRush)
        {
            Vector3 tipDelta = bladeTip - prevTip;
            float tipDist = tipDelta.magnitude;
            float tipSpeed = tipDist / dt;
            if (tipSpeed < bladeSweepSpeedThreshold) return;

            Vector3 sweepDir = tipDelta / Mathf.Max(1e-5f, tipDist);
            float speedNorm = Mathf.Clamp01((tipSpeed - bladeSweepSpeedThreshold) / 22f);
            bladeSpawnAcc += (tipDist * 2.6f + dt * 24f * speedNorm) * Mathf.Clamp(strength, 0.5f, 1.5f) * densityScale;

            int count = Mathf.Min(5, Mathf.FloorToInt(bladeSpawnAcc));
            if (count <= 0) return;
            bladeSpawnAcc -= count;

            for (int i = 0; i < count; i++)
            {
                SpeedLine line = AcquireSlot();
                if (line == null) return;

                float alongBlade = Mathf.Lerp(0.38f, 1.02f, NextFloat01());
                Vector3 bladePt = Vector3.Lerp(bladeBase, bladeTip, alongBlade);
                float backT = NextFloat01();
                Vector3 spawnPos = bladePt - tipDelta * (backT * 0.65f);
                bool isInk = NextFloat01() < (inkContrastRatio * 0.85f);

                float len0 = Mathf.Lerp(0.45f, 1.05f, speedNorm) * lengthScale;
                float len1 = len0 * (isBlitzRush ? 1.85f : 1.50f);

                line.Alive = true;
                line.IsInkLine = isInk;
                line.Position = spawnPos;
                line.Axis = sweepDir;
                line.Velocity = -sweepDir * Mathf.Lerp(1.5f, 4.2f, speedNorm);
                line.Age = 0f;
                line.Life = Mathf.Lerp(0.11f, 0.21f, NextFloat01());
                line.Len0 = len0;
                line.Len1 = len1;
                line.Thick = isInk
                    ? Mathf.Lerp(0.022f, 0.044f, NextFloat01())
                    : Mathf.Lerp(0.028f, 0.062f, NextFloat01());
                line.BaseAlpha = isInk ? 0.84f : 0.94f;
                line.Drag = 6.2f;
                line.Seed = NextFloat01() * 97f;

                totalSpawnedCount++;
                if (isInk) totalInkSpawnedCount++;
            }
        }

        private void RenderAndAdvancePool(float dt, Camera activeCamera)
        {
            Camera cam = activeCamera != null ? activeCamera : ResolveActiveCamera();
            Quaternion camRot = cam != null ? cam.transform.rotation : Quaternion.identity;
            bool canDraw = cam != null && speedLineMaterial != null;

            float envNight = 0f;
            if (sceneLighting != null)
            {
                envNight = Mathf.Clamp01(sceneLighting.CurrentSample.Night);
            }

            Color whiteHi = Color.Lerp(WhiteHiDay, WhiteHiNight, envNight * 0.85f);
            Color whiteLo = Color.Lerp(WhiteLoDay, WhiteLoNight, envNight * 0.85f);
            int layer = gameObject.layer;

            for (int i = 0; i < pool.Length; i++)
            {
                SpeedLine s = pool[i];
                if (!s.Alive) continue;

                s.Age += dt;
                if (s.Age >= s.Life)
                {
                    s.Alive = false;
                    continue;
                }

                float t = s.Age / Mathf.Max(1e-4f, s.Life);
                float dragDecay = Mathf.Exp(-s.Drag * dt);
                s.Velocity *= dragDecay;
                s.Position += s.Velocity * dt;

                if (!canDraw) continue;

                // Snappy anime ease-out stretch + clean procedural erosion dissolve
                float stretchT = 1f - (1f - t) * (1f - t);
                float len = Mathf.Lerp(s.Len0, s.Len1, stretchT);
                float thick = s.Thick * Mathf.Lerp(1.08f, 0.28f, t);

                float fadeIn = Mathf.Clamp01(t / 0.12f);
                float fadeOut = 1f - SmoothStep(0.32f, 1.0f, t);
                float alpha = s.BaseAlpha * fadeIn * fadeOut;
                float clip = SmoothStep(0.38f, 1.0f, t) * 0.94f;

                if (alpha <= 0.015f) continue;

                Quaternion rot = SprintWindTearVfx.ComputeStreakRotation(s.Axis, camRot);
                Matrix4x4 mtx = Matrix4x4.TRS(s.Position, rot, new Vector3(len, thick, 1f));

                s.Mpb.SetColor(HiColorId, s.IsInkLine ? InkHi : whiteHi);
                s.Mpb.SetColor(LoColorId, s.IsInkLine ? InkLo : whiteLo);
                s.Mpb.SetFloat(AlphaId, alpha);
                s.Mpb.SetFloat(ClipId, clip);
                s.Mpb.SetFloat(SeedId, s.Seed);
                s.Mpb.SetFloat(EffectTimeId, effectClock);

                Graphics.DrawMesh(
                    quadMesh,
                    mtx,
                    speedLineMaterial,
                    layer,
                    cam,
                    0,
                    s.Mpb,
                    ShadowCastingMode.Off,
                    receiveShadows: false,
                    probeAnchor: null,
                    lightProbeUsage: LightProbeUsage.Off);
            }
        }

        private SpeedLine AcquireSlot()
        {
            SpeedLine oldest = null;
            float maxAgeRatio = -1f;
            for (int i = 0; i < pool.Length; i++)
            {
                if (!pool[i].Alive) return pool[i];
                float ratio = pool[i].Age / Mathf.Max(0.01f, pool[i].Life);
                if (ratio > maxAgeRatio)
                {
                    maxAgeRatio = ratio;
                    oldest = pool[i];
                }
            }
            return oldest;
        }

        private void EnsureMaterial()
        {
            if (speedLineMaterial != null) return;
            Shader sh = Shader.Find("Stylized/Wind Tear");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh != null)
            {
                runtimeMaterial = new Material(sh) { name = "Runtime_CombatSpeedLines" };
                speedLineMaterial = runtimeMaterial;
            }
        }

        private static Mesh BuildUnitQuad()
        {
            Mesh m = new() { name = "CombatSpeedLineQuad" };
            m.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3( 0.5f, -0.5f, 0f),
                new Vector3( 0.5f,  0.5f, 0f),
                new Vector3(-0.5f,  0.5f, 0f),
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

        private static Camera ResolveActiveCamera()
        {
            if (GameCameraController.Active != null && GameCameraController.Active.DrivenCamera != null)
                return GameCameraController.Active.DrivenCamera;
            if (Camera.main != null)
                return Camera.main;
            return Camera.allCamerasCount > 0 ? Camera.allCameras[0] : null;
        }

        private float NextFloat01()
        {
            uint x = rngState;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            rngState = x;
            return (x & 0x00FFFFFFu) / 16777216f;
        }

        private static float SmoothStep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / Mathf.Max(1e-5f, b - a));
            return t * t * (3f - 2f * t);
        }
    }
}
