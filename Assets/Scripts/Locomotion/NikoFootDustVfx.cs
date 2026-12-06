using Stylized.Lighting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Niko.Locomotion
{
    public enum NikoDustBurstKind
    {
        Takeoff = 0,
        Land = 1,
        MediumLand = 2,
        HardLand = 3,
        AirWisp = 4,
    }

    /// <summary>
    /// Stylized pooled locomotion smoke, ground shockwave rings, and hard-landing debris specks
    /// migrated 1:1 from RigelFrix.github.io (world-foot-dust.js + createFootDustSampler).
    /// Renders via zero-GC pooled Graphics.DrawMesh + MaterialPropertyBlock (allocated in Awake).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(210)]
    [AddComponentMenu("Niko/Foot Dust VFX")]
    public sealed class NikoFootDustVfx : MonoBehaviour
    {
        private const int PuffPoolSize = 54;
        private const int RingPoolSize = 4;
        private const int SpeckPoolSize = 12;

        // Foot-leave detector constants (loco/procedural-pose.js)
        private const float LiftVelThreshold = 0.85f;
        private const float FootNearHeight = 0.30f;
        private const float FootHoldHeight = 0.42f;
        private const float FootCooldownSec = 0.08f;

        private static readonly Color DayHi = new(1.0f, 1.0f, 1.0f, 1.0f);
        private static readonly Color DayLo = new(0.68f, 0.70f, 0.74f, 1.0f);
        private static readonly Color NightHi = new(0.88f, 0.92f, 1.0f, 1.0f);
        private static readonly Color NightLo = new(0.52f, 0.58f, 0.72f, 1.0f);

        private static readonly int HiColorId = Shader.PropertyToID("_HiColor");
        private static readonly int LoColorId = Shader.PropertyToID("_LoColor");
        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
        private static readonly int ClipId = Shader.PropertyToID("_Clip");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");
        private static readonly int EffectTimeId = Shader.PropertyToID("_EffectTime");
        private static readonly int StyleId = Shader.PropertyToID("_Style");
        private static readonly int ProgressId = Shader.PropertyToID("_Progress");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private sealed class DustPuff
        {
            public bool Alive;
            public Vector3 Position;
            public Vector3 Velocity;
            public Vector3 TrailDir = Vector3.forward;
            public float Age;
            public float Life = 0.4f;
            public float Delay;
            public float Size0 = 0.22f;
            public float Size1 = 0.48f;
            public float ScaleX = 1f;
            public float ScaleY = 1f;
            public float AlphaMul = 1f;
            public float Seed;
            public int Style;
            public MaterialPropertyBlock Mpb;
        }

        private sealed class ImpactRing
        {
            public bool Alive;
            public Vector3 Position;
            public float YawDeg;
            public float Age;
            public float Life = 0.45f;
            public float Delay;
            public float Size0 = 0.5f;
            public float Size1 = 2.8f;
            public float AlphaMul = 0.85f;
            public float Seed;
            public MaterialPropertyBlock Mpb;
        }

        private sealed class DebrisSpeck
        {
            public bool Alive;
            public Vector3 Position;
            public Vector3 Velocity;
            public Vector3 Euler;
            public Vector3 SpinDeg;
            public float FloorY;
            public float Age;
            public float Life = 0.55f;
            public float Size = 1f;
            public MaterialPropertyBlock Mpb;
        }

        private struct FootTrack
        {
            public float PrevY;
            public bool PrevNear;
            public float Cool;
            public bool Primed;
        }

        [Header("Optional Materials (Auto-Created From Shaders When Empty)")]
        [SerializeField] private Material dustMaterial;
        [SerializeField] private Material ringMaterial;
        [SerializeField] private Material speckMaterial;

        [Header("Tuning")]
        [SerializeField] private bool enableVfx = true;
        [Range(0.25f, 2f)] [SerializeField] private float globalScale = 1.0f;

        private DustPuff[] puffs;
        private ImpactRing[] rings;
        private DebrisSpeck[] specks;

        private Mesh quadMesh;
        private Mesh ringMesh;
        private Mesh speckMesh;

        private Material runtimeDustMat;
        private Material runtimeRingMat;
        private Material runtimeSpeckMat;

        private StylizedSceneLighting sceneLighting;
        private FootTrack leftFootTrack;
        private FootTrack rightFootTrack;
        private float clock;
        private int totalSpawns;

        public int ActivePuffCount
        {
            get
            {
                if (puffs == null) return 0;
                int count = 0;
                for (int i = 0; i < puffs.Length; i++)
                {
                    if (puffs[i].Alive) count++;
                }
                return count;
            }
        }

        public int TotalSpawnCount => totalSpawns;

        private void Awake()
        {
            puffs = new DustPuff[PuffPoolSize];
            for (int i = 0; i < PuffPoolSize; i++)
            {
                puffs[i] = new DustPuff { Mpb = new MaterialPropertyBlock() };
            }

            rings = new ImpactRing[RingPoolSize];
            for (int i = 0; i < RingPoolSize; i++)
            {
                rings[i] = new ImpactRing { Mpb = new MaterialPropertyBlock() };
            }

            specks = new DebrisSpeck[SpeckPoolSize];
            for (int i = 0; i < SpeckPoolSize; i++)
            {
                specks[i] = new DebrisSpeck { Mpb = new MaterialPropertyBlock() };
            }

            quadMesh = BuildBillboardQuad();
            ringMesh = BuildGroundRingQuad();
            speckMesh = BuildOctahedronSpeck(0.032f);

            EnsureMaterials();
            sceneLighting = FindAnyObjectByType<StylizedSceneLighting>();
        }

        private void OnDestroy()
        {
            if (quadMesh != null) Destroy(quadMesh);
            if (ringMesh != null) Destroy(ringMesh);
            if (speckMesh != null) Destroy(speckMesh);
            if (runtimeDustMat != null) Destroy(runtimeDustMat);
            if (runtimeRingMat != null) Destroy(runtimeRingMat);
            if (runtimeSpeckMat != null) Destroy(runtimeSpeckMat);
        }

        private void EnsureMaterials()
        {
            if (dustMaterial == null)
            {
                Shader s = Shader.Find("Stylized/Locomotion Dust");
                if (s != null)
                {
                    runtimeDustMat = new Material(s) { name = "NikoFootDust_Runtime" };
                    dustMaterial = runtimeDustMat;
                }
            }

            if (ringMaterial == null)
            {
                Shader s = Shader.Find("Stylized/Impact Ring");
                if (s != null)
                {
                    runtimeRingMat = new Material(s) { name = "NikoImpactRing_Runtime" };
                    ringMaterial = runtimeRingMat;
                }
            }

            if (speckMaterial == null)
            {
                Shader s = Shader.Find("Universal Render Pipeline/Unlit");
                if (s != null)
                {
                    runtimeSpeckMat = new Material(s) { name = "NikoDustSpeck_Runtime" };
                    runtimeSpeckMat.SetFloat("_Surface", 1f);
                    runtimeSpeckMat.SetFloat("_Blend", 0f);
                    runtimeSpeckMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    runtimeSpeckMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    runtimeSpeckMat.SetFloat("_ZWrite", 0f);
                    runtimeSpeckMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    runtimeSpeckMat.renderQueue = (int)RenderQueue.Transparent + 12;
                    speckMaterial = runtimeSpeckMat;
                }
            }
        }

        /// <summary>
        /// Samples LeftFoot and RightFoot lift events during sprinting to spawn trailing dust puffs
        /// (exact port of createFootDustSampler in loco/procedural-pose.js).
        /// </summary>
        public void SampleFootLeave(
            Transform leftFoot,
            Transform rightFoot,
            float groundY,
            Vector3 moveDir,
            Vector3 fallbackForward,
            bool sprinting,
            float dt)
        {
            if (!enableVfx || dt <= 1e-5f) return;

            SampleSingleFoot(ref leftFootTrack, leftFoot, groundY, moveDir, fallbackForward, sprinting, dt, isLeft: true);
            SampleSingleFoot(ref rightFootTrack, rightFoot, groundY, moveDir, fallbackForward, sprinting, dt, isLeft: false);
        }

        private void SampleSingleFoot(
            ref FootTrack track,
            Transform bone,
            float groundY,
            Vector3 moveDir,
            Vector3 fallbackForward,
            bool sprinting,
            float dt,
            bool isLeft)
        {
            track.Cool = Mathf.Max(0f, track.Cool - dt);
            if (bone == null) return;

            Vector3 pos = bone.position;
            float y = pos.y;
            float dy = (y - track.PrevY) / dt;
            bool nearGround = y <= groundY + FootNearHeight;
            bool leaving = track.PrevNear && dy > LiftVelThreshold;

            if (sprinting && leaving && track.Cool <= 0f && track.Primed)
            {
                Vector3 spawnPos = new(pos.x, groundY + 0.05f, pos.z);
                Vector3 dir = new(moveDir.x, 0f, moveDir.z);
                if (dir.sqrMagnitude < 1e-6f)
                {
                    dir = new Vector3(-fallbackForward.x, 0f, -fallbackForward.z);
                }
                else
                {
                    dir.Normalize();
                }

                SpawnFootStep(spawnPos, dir, isLeft);
                track.Cool = FootCooldownSec;
            }

            track.PrevY = y;
            track.PrevNear = nearGround || (dy <= 0f && y <= groundY + FootHoldHeight);
            track.Primed = true;
        }

        /// <summary>
        /// Spawns a 2-piece sprint foot-leave smoke kick opposite travel direction
        /// (style 0 organic puff + style 1 arc or style 2 thin wisp).
        /// </summary>
        public void SpawnFootStep(Vector3 groundPos, Vector3 moveDir, bool isLeftFoot)
        {
            if (!enableVfx || puffs == null) return;
            totalSpawns++;
            _ = isLeftFoot;

            Vector3 back = new(moveDir.x, 0f, moveDir.z);
            back = back.sqrMagnitude < 1e-6f ? Vector3.forward : (-back.normalized);
            Vector3 right = Vector3.Cross(Vector3.up, back);
            right = right.sqrMagnitude < 1e-6f ? Vector3.right : right.normalized;

            int styleB = Random.value < 0.55f ? 1 : 2;
            for (int i = 0; i < 2; i++)
            {
                DustPuff p = TakePuff();
                int style = i == 0 ? 0 : styleB;
                p.Alive = true;
                p.Age = 0f;
                p.Delay = i * 0.02f;
                p.Style = style;
                p.TrailDir = back;
                p.Life = style == 2 ? Random.Range(0.28f, 0.38f) : Random.Range(0.34f, 0.46f);
                p.Seed = Random.Range(0f, 50f);
                p.AlphaMul = 0.78f;

                if (style == 0)
                {
                    p.Size0 = Random.Range(0.22f, 0.28f);
                    p.Size1 = Random.Range(0.44f, 0.58f);
                    p.ScaleX = 1.0f;
                    p.ScaleY = 1.08f;
                }
                else if (style == 1)
                {
                    p.Size0 = Random.Range(0.26f, 0.34f);
                    p.Size1 = Random.Range(0.56f, 0.72f);
                    p.ScaleX = 1.40f;
                    p.ScaleY = 0.86f;
                }
                else
                {
                    p.Size0 = Random.Range(0.30f, 0.38f);
                    p.Size1 = Random.Range(0.66f, 0.84f);
                    p.ScaleX = 1.75f;
                    p.ScaleY = 0.56f;
                }

                float backOff = Random.Range(0.12f, 0.22f) + i * 0.06f;
                float sideOff = Random.Range(-0.04f, 0.04f);
                p.Position = new Vector3(
                    groundPos.x + back.x * backOff + right.x * sideOff,
                    groundPos.y + Random.Range(0.12f, 0.18f),
                    groundPos.z + back.z * backOff + right.z * sideOff);

                float kick = style == 0 ? Random.Range(2.4f, 3.5f) : Random.Range(3.2f, 4.6f);
                float lift = style == 2 ? Random.Range(0.25f, 0.50f) : Random.Range(0.45f, 0.85f);
                float sideSpread = style == 0 ? 0.35f : 0.55f;
                p.Velocity = back * kick + right * Random.Range(-sideSpread * 0.5f, sideSpread * 0.5f) + Vector3.up * lift;
            }
        }

        /// <summary>
        /// Spawns stylized jump takeoff, landing, medium-land ring, hard-land dual-ring + pebbles, or fall air-wisp bursts.
        /// </summary>
        public void SpawnBurst(Vector3 pos, NikoDustBurstKind kind, Vector3 moveDir, float intensity = 1f)
        {
            if (!enableVfx || puffs == null) return;
            intensity = Mathf.Clamp(intensity, 0.45f, 1.5f);
            totalSpawns++;

            Vector3 back = new(moveDir.x, 0f, moveDir.z);
            back = back.sqrMagnitude < 1e-6f ? Vector3.forward : (-back.normalized);

            switch (kind)
            {
                case NikoDustBurstKind.AirWisp:
                    SpawnAirWisp(pos, back);
                    break;
                case NikoDustBurstKind.Takeoff:
                    SpawnTakeoff(pos, back, intensity);
                    break;
                case NikoDustBurstKind.MediumLand:
                    SpawnMediumLand(pos, intensity);
                    break;
                case NikoDustBurstKind.HardLand:
                    SpawnHardLand(pos, intensity);
                    break;
                default:
                    SpawnNormalLand(pos, intensity);
                    break;
            }
        }

        private void SpawnAirWisp(Vector3 pos, Vector3 back)
        {
            DustPuff p = TakePuff();
            p.Alive = true;
            p.Age = 0f;
            p.Delay = 0f;
            p.Style = 2;
            p.AlphaMul = 0.72f;
            p.TrailDir = Vector3.up;
            p.Life = Random.Range(0.24f, 0.34f);
            p.Size0 = Random.Range(0.18f, 0.24f);
            p.Size1 = Random.Range(0.46f, 0.60f);
            p.ScaleX = 1.65f;
            p.ScaleY = 0.55f;
            p.Seed = Random.Range(0f, 50f);
            p.Position = new Vector3(pos.x + Random.Range(-0.09f, 0.09f), pos.y + 0.04f, pos.z + Random.Range(-0.09f, 0.09f));
            p.Velocity = new Vector3(
                back.x * Random.Range(0.4f, 0.9f) + Random.Range(-0.2f, 0.2f),
                Random.Range(1.1f, 1.9f),
                back.z * Random.Range(0.4f, 0.9f) + Random.Range(-0.2f, 0.2f));
        }

        private void SpawnTakeoff(Vector3 pos, Vector3 back, float intensity)
        {
            float baseAng = Mathf.Atan2(back.z, back.x);
            float sc = 0.72f + intensity * 0.22f;

            for (int i = 0; i < 2; i++)
            {
                bool isArc = i == 1;
                float angOff = isArc ? 0.55f : -0.55f;
                float a = baseAng + angOff + Random.Range(-0.125f, 0.125f);
                Vector3 dir = new(Mathf.Cos(a), 0f, Mathf.Sin(a));

                DustPuff p = TakePuff();
                p.Alive = true;
                p.Age = 0f;
                p.Delay = i * 0.015f;
                p.Style = isArc ? 1 : 0;
                p.AlphaMul = 0.55f + Mathf.Min(0.20f, intensity * 0.15f);
                p.TrailDir = dir;
                p.Life = Random.Range(0.24f, 0.30f);
                p.Size0 = (isArc ? 0.18f : 0.15f) * sc;
                p.Size1 = (isArc ? 0.40f : 0.34f) * sc;
                p.ScaleX = isArc ? 1.32f : 1.0f;
                p.ScaleY = isArc ? 0.82f : 1.05f;
                p.Seed = Random.Range(0f, 50f);

                float rad = isArc ? 0.15f : 0.13f;
                p.Position = new Vector3(pos.x + dir.x * rad, pos.y + Random.Range(0.07f, 0.11f), pos.z + dir.z * rad);
                float kick = ((isArc ? 1.75f : 1.35f) + Random.Range(0f, 0.4f)) * (0.8f + intensity * 0.2f);
                float lift = ((isArc ? 0.22f : 0.35f) + Random.Range(0f, 0.18f)) * sc;
                p.Velocity = new Vector3(dir.x * kick, lift, dir.z * kick);
            }
        }

        private void SpawnMediumLand(Vector3 pos, float intensity)
        {
            ImpactRing r = TakeRing();
            r.Alive = true;
            r.Age = 0f;
            r.Delay = 0f;
            r.Life = 0.32f;
            r.Size0 = 0.45f;
            r.Size1 = 1.75f * (0.85f + intensity * 0.2f);
            r.AlphaMul = 0.74f;
            r.Seed = Random.Range(0f, 40f);
            r.Position = new Vector3(pos.x, pos.y + 0.032f, pos.z);
            r.YawDeg = Random.Range(0f, 360f);

            const int count = 6;
            float baseSpin = Random.Range(0f, Mathf.PI * 2f);
            float sc = 0.78f + intensity * 0.22f;
            for (int i = 0; i < count; i++)
            {
                float a = baseSpin + (i / (float)count) * Mathf.PI * 2f + Random.Range(-0.12f, 0.12f);
                Vector3 dir = new(Mathf.Cos(a), 0f, Mathf.Sin(a));
                int style = i % 2 == 0 ? 1 : 2;

                DustPuff p = TakePuff();
                p.Alive = true;
                p.Age = 0f;
                p.Delay = i * 0.01f;
                p.Style = style;
                p.AlphaMul = 0.84f;
                p.TrailDir = dir;
                p.Life = Random.Range(0.30f, 0.40f);
                p.Size0 = 0.24f * sc;
                p.Size1 = (style == 1 ? 0.68f : 0.78f) * sc;
                p.ScaleX = style == 1 ? 1.38f : 1.68f;
                p.ScaleY = style == 1 ? 0.84f : 0.56f;
                p.Seed = Random.Range(0f, 50f);
                p.Position = new Vector3(pos.x + dir.x * 0.18f, pos.y + Random.Range(0.07f, 0.10f), pos.z + dir.z * 0.18f);
                float kick = 2.4f * (0.85f + intensity * 0.2f) + Random.Range(0f, 0.5f);
                p.Velocity = new Vector3(dir.x * kick, 0.30f * sc + Random.Range(0f, 0.14f), dir.z * kick);
            }
        }

        private void SpawnHardLand(Vector3 pos, float intensity)
        {
            // Dual staggered toon shockwave rings
            for (int i = 0; i < 2; i++)
            {
                ImpactRing r = TakeRing();
                r.Alive = true;
                r.Age = 0f;
                r.Delay = i == 0 ? 0f : 0.055f;
                r.Life = i == 0 ? 0.44f : 0.34f;
                r.Size0 = i == 0 ? 0.65f : 0.45f;
                r.Size1 = i == 0 ? 2.95f * (0.85f + intensity * 0.25f) : 1.85f * (0.85f + intensity * 0.22f);
                r.AlphaMul = i == 0 ? 0.92f : 0.72f;
                r.Seed = Random.Range(0f, 40f);
                r.Position = new Vector3(pos.x, pos.y + 0.035f, pos.z);
                r.YawDeg = Random.Range(0f, 360f);
            }

            float baseSpin = Random.Range(0f, Mathf.PI * 2f);
            float sc = 0.95f + intensity * 0.32f;

            // 10 radial impact puffs
            for (int i = 0; i < 10; i++)
            {
                float a = baseSpin + (i / 10f) * Mathf.PI * 2f + Random.Range(-0.11f, 0.11f);
                Vector3 dir = new(Mathf.Cos(a), 0f, Mathf.Sin(a));
                int style = i % 3;

                DustPuff p = TakePuff();
                p.Alive = true;
                p.Age = 0f;
                p.Delay = (i % 2) * 0.015f;
                p.Style = style;
                p.AlphaMul = 0.98f;
                p.TrailDir = dir;
                p.Life = (style == 2 ? 0.38f : 0.54f) + Random.Range(0f, 0.14f);
                p.Size0 = (style == 0 ? 0.32f : 0.38f) * sc;
                p.Size1 = (style == 0 ? 0.88f : (style == 1 ? 1.02f : 1.15f)) * sc;
                p.ScaleX = style == 0 ? 1.08f : (style == 1 ? 1.44f : 1.82f);
                p.ScaleY = style == 0 ? 1.02f : (style == 1 ? 0.86f : 0.56f);
                p.Seed = Random.Range(0f, 50f);

                float rad = Random.Range(0.22f, 0.36f);
                p.Position = new Vector3(pos.x + dir.x * rad, pos.y + Random.Range(0.08f, 0.13f), pos.z + dir.z * rad);
                float kick = (style == 0 ? 3.0f : 4.2f) * (0.85f + intensity * 0.28f) + Random.Range(0f, 0.8f);
                float lift = (style == 2 ? 0.25f : 0.52f) * sc + Random.Range(0f, 0.22f);
                p.Velocity = new Vector3(dir.x * kick, lift, dir.z * kick);
            }

            // 4 secondary slower rising billows around hands/knees
            for (int i = 0; i < 4; i++)
            {
                float a = baseSpin + (i / 4f) * Mathf.PI * 2f + 0.4f;
                Vector3 dir = new(Mathf.Cos(a), 0f, Mathf.Sin(a));
                DustPuff p = TakePuff();
                p.Alive = true;
                p.Age = 0f;
                p.Delay = 0.05f + i * 0.025f;
                p.Style = 0;
                p.AlphaMul = 0.78f;
                p.TrailDir = Vector3.up;
                p.Life = Random.Range(0.62f, 0.78f);
                p.Size0 = 0.26f * sc;
                p.Size1 = 0.78f * sc;
                p.ScaleX = 1.04f;
                p.ScaleY = 1.12f;
                p.Seed = Random.Range(0f, 50f);
                p.Position = new Vector3(pos.x + dir.x * 0.32f, pos.y + 0.12f, pos.z + dir.z * 0.32f);
                float hSpd = Random.Range(0.9f, 1.4f);
                p.Velocity = new Vector3(dir.x * hSpd, Random.Range(0.95f, 1.40f), dir.z * hSpd);
            }

            // 9 kicked-up faceted debris specks
            for (int i = 0; i < 9; i++)
            {
                float a = baseSpin + (i / 9f) * Mathf.PI * 2f + Random.Range(-0.225f, 0.225f);
                Vector3 dir = new(Mathf.Cos(a), 0f, Mathf.Sin(a));
                DebrisSpeck s = TakeSpeck();
                s.Alive = true;
                s.Age = 0f;
                s.Life = Random.Range(0.46f, 0.72f);
                s.FloorY = pos.y + 0.025f;
                s.Size = Random.Range(0.65f, 1.50f);
                float rad = Random.Range(0.18f, 0.34f);
                s.Position = new Vector3(pos.x + dir.x * rad, pos.y + 0.08f, pos.z + dir.z * rad);
                s.Euler = new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), Random.Range(0f, 360f));
                s.SpinDeg = new Vector3(Random.Range(-400f, 400f), Random.Range(-400f, 400f), Random.Range(-400f, 400f));
                float spd = Random.Range(2.1f, 4.5f) * (0.85f + intensity * 0.2f);
                s.Velocity = new Vector3(dir.x * spd, Random.Range(2.2f, 4.4f), dir.z * spd);
            }
        }

        private void SpawnNormalLand(Vector3 pos, float intensity)
        {
            bool heavyFall = intensity >= 1.08f;
            int count = heavyFall ? 7 : 3;
            float baseSpin = Random.Range(0f, Mathf.PI * 2f);
            float sc = heavyFall ? (0.85f + (intensity - 1.0f) * 0.7f) : (0.58f + intensity * 0.16f);

            for (int i = 0; i < count; i++)
            {
                float a = baseSpin + (i / (float)count) * Mathf.PI * 2f + Random.Range(-0.14f, 0.14f);
                Vector3 dir = new(Mathf.Cos(a), 0f, Mathf.Sin(a));
                int style = heavyFall ? (i % 3) : (i == 0 ? 0 : 1);

                DustPuff p = TakePuff();
                p.Alive = true;
                p.Age = 0f;
                p.Delay = (i % 2) * 0.012f;
                p.Style = style;
                p.AlphaMul = heavyFall ? 0.96f : 0.58f;
                p.TrailDir = dir;
                p.Life = heavyFall
                    ? ((style == 2 ? 0.34f : 0.44f) + Random.Range(0f, 0.10f))
                    : Random.Range(0.24f, 0.31f);
                p.Seed = Random.Range(0f, 50f);

                if (style == 0)
                {
                    p.Size0 = (heavyFall ? 0.30f : 0.22f) * sc;
                    p.Size1 = (heavyFall ? 0.74f : 0.46f) * sc;
                    p.ScaleX = 1.06f;
                    p.ScaleY = 1.02f;
                }
                else if (style == 1)
                {
                    p.Size0 = (heavyFall ? 0.35f : 0.25f) * sc;
                    p.Size1 = (heavyFall ? 0.86f : 0.54f) * sc;
                    p.ScaleX = 1.40f;
                    p.ScaleY = 0.86f;
                }
                else
                {
                    p.Size0 = 0.38f * sc;
                    p.Size1 = 0.96f * sc;
                    p.ScaleX = 1.74f;
                    p.ScaleY = 0.58f;
                }

                float rad = heavyFall ? Random.Range(0.24f, 0.34f) : Random.Range(0.14f, 0.20f);
                p.Position = new Vector3(
                    pos.x + dir.x * rad,
                    pos.y + (heavyFall ? 0.09f : 0.06f) + Random.Range(0f, 0.04f),
                    pos.z + dir.z * rad);

                float kick = heavyFall
                    ? ((style == 0 ? 2.4f : 3.25f) * (0.9f + (intensity - 1.0f) * 0.5f) + Random.Range(0f, 0.6f))
                    : Random.Range(1.45f, 1.90f);
                float lift = heavyFall
                    ? ((style == 2 ? 0.24f : 0.48f) * sc + Random.Range(0f, 0.20f))
                    : Random.Range(0.24f, 0.38f);
                p.Velocity = new Vector3(dir.x * kick, lift, dir.z * kick);
            }
        }

        private void LateUpdate()
        {
            if (!enableVfx || puffs == null) return;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 1e-6f) return;
            clock += dt;

            Camera cam = Camera.main;
            float envLight = 1f;
            float envNight = 0f;
            if (sceneLighting != null)
            {
                StylizedLightingSample s = sceneLighting.CurrentSample;
                envLight = Mathf.Clamp01(0.25f + s.Day * 0.75f);
                envNight = Mathf.Clamp01(s.Night);
            }

            float gain = 0.78f + envLight * 0.22f;
            Color hiCol = Color.Lerp(DayHi, NightHi, envNight * 0.85f) * gain;
            Color loCol = Color.Lerp(DayLo, NightLo, envNight * 0.85f) * gain;
            hiCol.a = 1f;
            loCol.a = 1f;

            // Update & render puffs
            if (dustMaterial != null && quadMesh != null)
            {
                Quaternion camRot = cam != null ? cam.transform.rotation : Quaternion.identity;
                Vector3 camRight = cam != null ? cam.transform.right : Vector3.right;
                Vector3 camUp = cam != null ? cam.transform.up : Vector3.up;

                for (int i = 0; i < puffs.Length; i++)
                {
                    DustPuff p = puffs[i];
                    if (!p.Alive) continue;

                    p.Age += dt;
                    float local = p.Age - p.Delay;
                    if (local < 0f) continue;

                    float t = Mathf.Clamp01(local / p.Life);
                    if (t >= 1f)
                    {
                        p.Alive = false;
                        continue;
                    }

                    const float spawnEnd = 0.12f;
                    const float holdEnd = 0.42f;
                    float clip;
                    float alpha;
                    float grow;

                    if (t < spawnEnd)
                    {
                        float u = t / spawnEnd;
                        grow = (u * u * (3f - 2f * u)) * 1.05f;
                        alpha = Mathf.Min(1f, u * 2.5f);
                        if (p.Style == 2) alpha *= 0.7f;
                        clip = 0f;
                    }
                    else if (t < holdEnd)
                    {
                        float u = (t - spawnEnd) / (holdEnd - spawnEnd);
                        grow = 1.05f + u * 0.35f;
                        alpha = p.Style == 2 ? 0.7f : 1f;
                        clip = u * 0.06f;
                    }
                    else
                    {
                        float u = (t - holdEnd) / (1f - holdEnd);
                        grow = 1.4f + u * 0.4f;
                        clip = 0.06f + u * u * 0.88f;
                        alpha = (p.Style == 2 ? 0.65f : 1f) * (u > 0.88f ? 1f - (u - 0.88f) / 0.12f : 1f);
                    }

                    alpha *= p.AlphaMul * (0.82f + envLight * 0.18f);

                    p.Velocity *= Mathf.Exp(-2.6f * dt);
                    p.Velocity.y += 0.25f * dt;
                    p.Position += p.Velocity * dt;

                    float size = Mathf.Lerp(p.Size0, p.Size1, Mathf.Clamp01(grow)) * globalScale;
                    Quaternion rot = camRot;
                    float sx = Vector3.Dot(p.TrailDir, camRight);
                    float sy = Vector3.Dot(p.TrailDir, camUp);
                    if (sx * sx + sy * sy > 1e-6f)
                    {
                        float deg = Mathf.Atan2(sy, sx) * Mathf.Rad2Deg;
                        rot = camRot * Quaternion.AngleAxis(deg, Vector3.forward);
                    }

                    Matrix4x4 mtx = Matrix4x4.TRS(p.Position, rot, new Vector3(size * p.ScaleX, size * p.ScaleY, size));
                    p.Mpb.SetColor(HiColorId, hiCol);
                    p.Mpb.SetColor(LoColorId, loCol);
                    p.Mpb.SetFloat(AlphaId, alpha);
                    p.Mpb.SetFloat(ClipId, clip);
                    p.Mpb.SetFloat(SeedId, p.Seed);
                    p.Mpb.SetFloat(EffectTimeId, clock);
                    p.Mpb.SetFloat(StyleId, p.Style);

                    Graphics.DrawMesh(quadMesh, mtx, dustMaterial, gameObject.layer, null, 0, p.Mpb, ShadowCastingMode.Off, false);
                }
            }

            // Update & render ground impact rings
            if (ringMaterial != null && ringMesh != null)
            {
                for (int i = 0; i < rings.Length; i++)
                {
                    ImpactRing r = rings[i];
                    if (!r.Alive) continue;

                    r.Age += dt;
                    float local = r.Age - r.Delay;
                    if (local < 0f) continue;

                    float t = Mathf.Clamp01(local / r.Life);
                    if (t >= 1f)
                    {
                        r.Alive = false;
                        continue;
                    }

                    float easeOut = 1f - (1f - t) * (1f - t);
                    float size = Mathf.Lerp(r.Size0, r.Size1, easeOut) * globalScale;
                    float fadeIn = Mathf.Min(1f, t / 0.10f);
                    float fadeOut = 1f - Smoothstep(0.35f, 1.0f, t);
                    float alpha = fadeIn * fadeOut * r.AlphaMul * (0.82f + envLight * 0.18f);

                    Matrix4x4 mtx = Matrix4x4.TRS(r.Position, Quaternion.Euler(0f, r.YawDeg, 0f), new Vector3(size, 1f, size));
                    r.Mpb.SetColor(HiColorId, hiCol);
                    r.Mpb.SetColor(LoColorId, loCol);
                    r.Mpb.SetFloat(ProgressId, easeOut);
                    r.Mpb.SetFloat(AlphaId, alpha);
                    r.Mpb.SetFloat(SeedId, r.Seed);

                    Graphics.DrawMesh(ringMesh, mtx, ringMaterial, gameObject.layer, null, 0, r.Mpb, ShadowCastingMode.Off, false);
                }
            }

            // Update & render hard-land pebbles
            if (speckMaterial != null && speckMesh != null)
            {
                Color speckBase = Color.Lerp(DayLo, NightLo, envNight * 0.85f);
                for (int i = 0; i < specks.Length; i++)
                {
                    DebrisSpeck s = specks[i];
                    if (!s.Alive) continue;

                    s.Age += dt;
                    float t = Mathf.Clamp01(s.Age / s.Life);
                    if (t >= 1f)
                    {
                        s.Alive = false;
                        continue;
                    }

                    s.Velocity.y -= 14.5f * dt;
                    float drag = Mathf.Exp(-1.6f * dt);
                    s.Velocity.x *= drag;
                    s.Velocity.z *= drag;
                    s.Position += s.Velocity * dt;
                    if (s.Position.y < s.FloorY)
                    {
                        s.Position.y = s.FloorY;
                        s.Velocity.y = Mathf.Abs(s.Velocity.y) * 0.32f;
                        s.Velocity.x *= 0.65f;
                        s.Velocity.z *= 0.65f;
                    }

                    s.Euler += s.SpinDeg * dt;
                    float fade = t > 0.65f ? 1f - (t - 0.65f) / 0.35f : 1f;
                    float sc = s.Size * (0.55f + 0.45f * fade) * globalScale;
                    Color c = speckBase;
                    c.a = 0.90f * fade;

                    Matrix4x4 mtx = Matrix4x4.TRS(s.Position, Quaternion.Euler(s.Euler), Vector3.one * sc);
                    s.Mpb.SetColor(BaseColorId, c);
                    Graphics.DrawMesh(speckMesh, mtx, speckMaterial, gameObject.layer, null, 0, s.Mpb, ShadowCastingMode.Off, false);
                }
            }
        }

        private DustPuff TakePuff()
        {
            DustPuff oldest = puffs[0];
            for (int i = 0; i < puffs.Length; i++)
            {
                if (!puffs[i].Alive) return puffs[i];
                if (puffs[i].Age > oldest.Age) oldest = puffs[i];
            }
            return oldest;
        }

        private ImpactRing TakeRing()
        {
            ImpactRing oldest = rings[0];
            for (int i = 0; i < rings.Length; i++)
            {
                if (!rings[i].Alive) return rings[i];
                if (rings[i].Age > oldest.Age) oldest = rings[i];
            }
            return oldest;
        }

        private DebrisSpeck TakeSpeck()
        {
            DebrisSpeck oldest = specks[0];
            for (int i = 0; i < specks.Length; i++)
            {
                if (!specks[i].Alive) return specks[i];
                if (specks[i].Age > oldest.Age) oldest = specks[i];
            }
            return oldest;
        }

        private static float Smoothstep(float a, float b, float x)
        {
            float u = Mathf.Clamp01((x - a) / Mathf.Max(1e-5f, b - a));
            return u * u * (3f - 2f * u);
        }

        private static Mesh BuildBillboardQuad()
        {
            Mesh m = new()
            {
                name = "NikoDustQuad",
                vertices = new[]
                {
                    new Vector3(-0.5f, -0.5f, 0f),
                    new Vector3(0.5f, -0.5f, 0f),
                    new Vector3(0.5f, 0.5f, 0f),
                    new Vector3(-0.5f, 0.5f, 0f),
                },
                uv = new[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(1f, 0f),
                    new Vector2(1f, 1f),
                    new Vector2(0f, 1f),
                },
                triangles = new[] { 0, 2, 1, 0, 3, 2 },
            };
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static Mesh BuildGroundRingQuad()
        {
            Mesh m = new()
            {
                name = "NikoImpactRingQuad",
                vertices = new[]
                {
                    new Vector3(-0.5f, 0f, -0.5f),
                    new Vector3(-0.5f, 0f, 0.5f),
                    new Vector3(0.5f, 0f, 0.5f),
                    new Vector3(0.5f, 0f, -0.5f),
                },
                uv = new[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(0f, 1f),
                    new Vector2(1f, 1f),
                    new Vector2(1f, 0f),
                },
                triangles = new[] { 0, 1, 2, 0, 2, 3 },
            };
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static Mesh BuildOctahedronSpeck(float r)
        {
            Vector3[] v =
            {
                new(0f, r, 0f),
                new(r, 0f, 0f),
                new(0f, 0f, r),
                new(-r, 0f, 0f),
                new(0f, 0f, -r),
                new(0f, -r, 0f),
            };
            int[] t =
            {
                0, 2, 1,  0, 3, 2,  0, 4, 3,  0, 1, 4,
                5, 1, 2,  5, 2, 3,  5, 3, 4,  5, 4, 1,
            };
            Mesh m = new() { name = "NikoDustSpeck", vertices = v, triangles = t };
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
