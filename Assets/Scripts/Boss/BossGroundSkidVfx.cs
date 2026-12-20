using UnityEngine;
using UnityEngine.Rendering;

namespace Niko.Boss
{
    /// <summary>
    /// Ground-contact knockback skidding VFX for massive creatures (<see cref="ColossusBossController"/>):
    ///   1. Twin terrain-conforming heavy ground-gouge trenches carved directly along both actual sliding
    ///      feet (<c>Stylized/Boss Ground Gouge</c>) with churned dark core &amp; raised scraped stone berms.
    ///   2. Ballistic lifting rocks, stone shards, and earth clods displaced directly from each scraping foot's
    ///      ground contact point—scattering primarily along the knockback direction with outward plow spray,
    ///      tumble spin, real gravity, terrain bounce, and speed-responsive emission density.
    ///   3. Subtle ground-level skid dust wisps hugging the sliding soles without obscuring the boss.
    ///
    /// Zero per-frame heap allocations; all strip meshes, rock slots, and dust quads are pre-allocated.
    /// </summary>
    public sealed class BossGroundSkidVfx
    {
        public delegate bool GroundSampleFunc(Vector3 worldPos, float bodyScale, out Vector3 groundPoint, out Vector3 groundNormal);

        private const int MaxGougeStrips = 8;
        private const int MaxPointsPerStrip = 64;
        private const int MaxVertsPerStrip = MaxPointsPerStrip * 2;
        private const int MaxIndicesPerStrip = (MaxPointsPerStrip - 1) * 6;
        private const int MaxRocks = 48;
        private const int MaxDust = 16;
        private const int RockMeshVariants = 3;

        private static readonly int FadeId = Shader.PropertyToID("_Fade");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int HiColorId = Shader.PropertyToID("_HiColor");
        private static readonly int LoColorId = Shader.PropertyToID("_LoColor");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
        private static readonly int ProgressId = Shader.PropertyToID("_Progress");
        private static readonly int ModeId = Shader.PropertyToID("_Mode");
        private static readonly int AspectStretchId = Shader.PropertyToID("_AspectStretch");

        private struct GougePoint
        {
            public Vector3 Position;
            public Vector3 Normal;
            public Vector3 Forward;
            public float Distance;
            public float HalfWidth;
            public float Pressure;
        }

        private sealed class GougeStrip
        {
            public bool Alive;
            public bool Recording;
            public float SealedAge;
            public float HoldDuration;
            public float FadeDuration;
            public float Seed;
            public int PointCount;
            public bool MeshDirty;
            public readonly GougePoint[] Points = new GougePoint[MaxPointsPerStrip];
            public Vector3[] Verts;
            public Vector2[] Uvs;
            public Color[] Colors;
            public int[] Tris;
            public Mesh Mesh;
            public MaterialPropertyBlock Mpb;
        }

        private struct FootTracker
        {
            public bool Primed;
            public Vector3 PrevGroundPos;
            public GougeStrip ActiveStrip;
        }

        private struct RockFragment
        {
            public bool Alive;
            public int Variant;
            public float Age;
            public float MaxLife;
            public float RestTimer;
            public float FloorY;
            public float BaseScale;
            public Vector3 ScaleAspect;
            public Vector3 Position;
            public Vector3 Velocity;
            public Quaternion Rotation;
            public Vector3 AngularVelDeg;
            public int Bounces;
            public Color Tint;
        }

        private struct SkidDustWisp
        {
            public bool Alive;
            public float Age;
            public float Life;
            public float Size0;
            public float Size1;
            public float Seed;
            public float BaseAlpha;
            public Vector3 Position;
            public Vector3 Velocity;
        }

        private readonly GougeStrip[] strips = new GougeStrip[MaxGougeStrips];
        private readonly RockFragment[] rocks = new RockFragment[MaxRocks];
        private readonly SkidDustWisp[] dust = new SkidDustWisp[MaxDust];
        private readonly Mesh[] rockMeshes = new Mesh[RockMeshVariants];
        private readonly MaterialPropertyBlock rockMpb = new();
        private readonly MaterialPropertyBlock dustMpb = new();
        private Mesh dustQuad;
        private Material gougeMaterial;
        private Material rockMaterial;
        private Material dustMaterial;

        private FootTracker leftFoot;
        private FootTracker rightFoot;
        private bool wasSkidding;
        private float rockSpawnAccum;
        private float dustSpawnAccum;
        private uint rngState = 0x5EED1234u;
        private int totalGougeStripsCreated;
        private int totalGougePointsRecorded;
        private int totalRocksSpawned;
        private float maxRockElevationObserved;
        private bool disposed;

        public int ActiveGougeStripCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < strips.Length; i++)
                {
                    if (strips[i] != null && strips[i].Alive && strips[i].PointCount >= 2) c++;
                }
                return c;
            }
        }

        public int ActiveRockCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < rocks.Length; i++)
                {
                    if (rocks[i].Alive) c++;
                }
                return c;
            }
        }

        public int ActiveDustCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < dust.Length; i++)
                {
                    if (dust[i].Alive) c++;
                }
                return c;
            }
        }

        public int TotalGougeStripsCreated => totalGougeStripsCreated;
        public int TotalGougePointsRecorded => totalGougePointsRecorded;
        public int TotalRocksSpawned => totalRocksSpawned;
        public float MaxRockElevationObserved => maxRockElevationObserved;
        public bool HasActiveEffects => ActiveGougeStripCount > 0 || ActiveRockCount > 0 || ActiveDustCount > 0;

        public BossGroundSkidVfx()
        {
            for (int i = 0; i < MaxGougeStrips; i++)
            {
                strips[i] = CreateStrip(i);
            }
            for (int i = 0; i < RockMeshVariants; i++)
            {
                rockMeshes[i] = BuildChiseledRockMesh(i);
            }
            dustQuad = BuildUnitQuad();
            EnsureMaterials();
        }

        /// <summary>
        /// Emits a forceful burst of ground-displaced rocks &amp; dust right at a foot-stomp catch point.
        /// </summary>
        public void TriggerStompBurst(
            Vector3 bossRootPos,
            Transform leftFootBone,
            Transform rightFootBone,
            Vector3 slideDir,
            float bodyScale,
            ColossusBossConfig config,
            GroundSampleFunc groundSampler)
        {
            if (disposed || config == null || !config.enableGroundSkidVfx) return;
            EnsureMaterials();

            Vector3 dir = slideDir.sqrMagnitude > 1e-4f ? new Vector3(slideDir.x, 0f, slideDir.z).normalized : Vector3.back;
            Vector3 footA = ResolveFootWorld(leftFootBone, bossRootPos, Quaternion.identity, -0.45f * bodyScale, 0.25f * bodyScale);
            Vector3 footB = ResolveFootWorld(rightFootBone, bossRootPos, Quaternion.identity, 0.45f * bodyScale, -0.25f * bodyScale);

            SampleFloor(footA, bodyScale, groundSampler, out Vector3 gA, out Vector3 nA);
            SampleFloor(footB, bodyScale, groundSampler, out Vector3 gB, out Vector3 nB);

            for (int i = 0; i < 3; i++)
            {
                SpawnRock(gA, nA, dir, 6.5f, bodyScale, config, isBurstChunk: true);
                SpawnRock(gB, nB, dir, 6.5f, bodyScale, config, isBurstChunk: true);
            }
            SpawnDust(gA, dir, 5.5f, bodyScale);
            SpawnDust(gB, dir, 5.5f, bodyScale);
        }

        public void StepAndRender(
            float dt,
            Transform bossTransform,
            Transform leftFootBone,
            Transform rightFootBone,
            Vector3 horizontalPushVel,
            float bodyScale,
            ColossusBossConfig config,
            GroundSampleFunc groundSampler,
            Camera activeCamera,
            int renderLayer)
        {
            if (disposed || dt < 0f || bossTransform == null) return;
            EnsureMaterials();

            bool enabled = config == null || config.enableGroundSkidVfx;
            float minSpeed = config != null ? Mathf.Max(0.4f, config.skidMinSpeed) : 1.8f;
            float baseWidth = config != null ? Mathf.Max(0.16f, config.skidMarkWidth) : 0.58f;
            float holdSec = config != null ? Mathf.Max(0.4f, config.skidMarkHoldSec) : 3.2f;
            float fadeSec = config != null ? Mathf.Max(0.4f, config.skidMarkFadeSec) : 2.0f;
            float rockRate = config != null ? Mathf.Max(0f, config.skidRockSpawnRate) : 30f;

            Vector3 flatVel = new Vector3(horizontalPushVel.x, 0f, horizontalPushVel.z);
            float slideSpeed = flatVel.magnitude;
            bool skiddingNow = enabled && slideSpeed >= minSpeed;

            if (skiddingNow)
            {
                Vector3 slideDir = flatVel / slideSpeed;
                float speed01 = Mathf.Clamp01((slideSpeed - minSpeed) / Mathf.Max(2f, 16f - minSpeed));
                float maxFootH = 0.78f * Mathf.Max(0.8f, bodyScale);

                Vector3 leftWorld = ResolveFootWorld(leftFootBone, bossTransform.position, bossTransform.rotation, -0.42f * bodyScale, 0.24f * bodyScale);
                Vector3 rightWorld = ResolveFootWorld(rightFootBone, bossTransform.position, bossTransform.rotation, 0.42f * bodyScale, -0.24f * bodyScale);

                bool leftContact = UpdateFootGouge(
                    ref leftFoot, leftWorld, slideDir, slideSpeed, speed01,
                    bodyScale, maxFootH, baseWidth, holdSec, fadeSec, groundSampler, out Vector3 leftGround, out Vector3 leftNormal);
                bool rightContact = UpdateFootGouge(
                    ref rightFoot, rightWorld, slideDir, slideSpeed, speed01,
                    bodyScale, maxFootH, baseWidth, holdSec, fadeSec, groundSampler, out Vector3 rightGround, out Vector3 rightNormal);

                // Initial plow burst right when heavy high-speed skidding erupts
                if (!wasSkidding && speed01 > 0.35f)
                {
                    int burstCount = Mathf.RoundToInt(Mathf.Lerp(4f, 8f, speed01));
                    for (int i = 0; i < burstCount; i++)
                    {
                        bool useLeft = (i % 2 == 0) ? leftContact : !rightContact;
                        Vector3 gPos = useLeft ? leftGround : rightGround;
                        Vector3 gNrm = useLeft ? leftNormal : rightNormal;
                        SpawnRock(gPos, gNrm, slideDir, slideSpeed, bodyScale, config, isBurstChunk: true);
                    }
                    if (leftContact) SpawnDust(leftGround, slideDir, slideSpeed, bodyScale);
                    if (rightContact) SpawnDust(rightGround, slideDir, slideSpeed, bodyScale);
                }

                // Continuous speed-coupled rock displacement & ground dust along contacting feet
                if (leftContact || rightContact)
                {
                    float effectiveRate = rockRate * Mathf.Lerp(0.28f, 1.35f, speed01);
                    rockSpawnAccum += effectiveRate * dt;
                    int safety = 0;
                    while (rockSpawnAccum >= 1f && safety < 6)
                    {
                        rockSpawnAccum -= 1f;
                        safety++;
                        bool pickLeft = (leftContact && rightContact) ? (NextFloat() < 0.5f) : leftContact;
                        SpawnRock(
                            pickLeft ? leftGround : rightGround,
                            pickLeft ? leftNormal : rightNormal,
                            slideDir,
                            slideSpeed,
                            bodyScale,
                            config,
                            isBurstChunk: false);
                    }

                    dustSpawnAccum += Mathf.Lerp(5f, 18f, speed01) * dt;
                    if (dustSpawnAccum >= 1f)
                    {
                        dustSpawnAccum -= 1f;
                        bool pickLeft = (leftContact && rightContact) ? (NextFloat() < 0.5f) : leftContact;
                        SpawnDust(pickLeft ? leftGround : rightGround, slideDir, slideSpeed, bodyScale);
                    }
                }
            }
            else if (wasSkidding)
            {
                SealFoot(ref leftFoot);
                SealFoot(ref rightFoot);
                rockSpawnAccum = 0f;
                dustSpawnAccum = 0f;
            }

            wasSkidding = skiddingNow;

            StepAndRenderGouges(dt, activeCamera, renderLayer);
            StepAndRenderRocks(dt, activeCamera, renderLayer);
            StepAndRenderDust(dt, activeCamera, renderLayer);
        }

        public void ClearAll()
        {
            SealFoot(ref leftFoot);
            SealFoot(ref rightFoot);
            leftFoot.Primed = false;
            rightFoot.Primed = false;
            wasSkidding = false;
            rockSpawnAccum = 0f;
            dustSpawnAccum = 0f;

            for (int i = 0; i < strips.Length; i++)
            {
                if (strips[i] != null)
                {
                    strips[i].Alive = false;
                    strips[i].Recording = false;
                    strips[i].PointCount = 0;
                }
            }
            for (int i = 0; i < rocks.Length; i++) rocks[i].Alive = false;
            for (int i = 0; i < dust.Length; i++) dust[i].Alive = false;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ClearAll();
            for (int i = 0; i < strips.Length; i++)
            {
                if (strips[i]?.Mesh != null) SafeDestroy(strips[i].Mesh);
            }
            for (int i = 0; i < rockMeshes.Length; i++)
            {
                if (rockMeshes[i] != null) SafeDestroy(rockMeshes[i]);
                rockMeshes[i] = null;
            }
            if (dustQuad != null) SafeDestroy(dustQuad);
            dustQuad = null;
            if (gougeMaterial != null) SafeDestroy(gougeMaterial);
            if (rockMaterial != null) SafeDestroy(rockMaterial);
            if (dustMaterial != null) SafeDestroy(dustMaterial);
            gougeMaterial = null;
            rockMaterial = null;
            dustMaterial = null;
        }

        private bool UpdateFootGouge(
            ref FootTracker tracker,
            Vector3 footWorldPos,
            Vector3 slideDir,
            float slideSpeed,
            float speed01,
            float bodyScale,
            float maxFootHeight,
            float baseWidth,
            float holdSec,
            float fadeSec,
            GroundSampleFunc groundSampler,
            out Vector3 groundPos,
            out Vector3 groundNormal)
        {
            SampleFloor(footWorldPos, bodyScale, groundSampler, out groundPos, out groundNormal);
            float heightAboveFloor = footWorldPos.y - groundPos.y;
            if (heightAboveFloor > maxFootHeight)
            {
                SealFoot(ref tracker);
                tracker.Primed = false;
                return false;
            }

            float contactWeight = 1f - Mathf.Clamp01(Mathf.Max(0f, heightAboveFloor) / Mathf.Max(0.15f, maxFootHeight));
            float halfW = baseWidth * 0.5f * Mathf.Lerp(0.75f, 1.25f, bodyScale - 0.8f) * Mathf.Lerp(0.78f, 1.18f, speed01);
            float pressure = Mathf.Clamp01(Mathf.Lerp(0.45f, 1.0f, speed01) * Mathf.Lerp(0.65f, 1.0f, contactWeight));
            float minSpacing = Mathf.Clamp(0.16f * bodyScale, 0.14f, 0.34f);

            if (tracker.ActiveStrip == null || !tracker.ActiveStrip.Recording || tracker.ActiveStrip.PointCount >= MaxPointsPerStrip)
            {
                tracker.ActiveStrip = AllocateStrip(holdSec, fadeSec);
                totalGougeStripsCreated++;
                Vector3 entryPos = tracker.Primed
                    ? Vector3.Lerp(tracker.PrevGroundPos, groundPos, 0.35f)
                    : (groundPos - slideDir * (0.14f * bodyScale));
                AppendGougePoint(tracker.ActiveStrip, entryPos, groundNormal, slideDir, halfW * 0.82f, pressure * 0.65f);
            }

            GougeStrip strip = tracker.ActiveStrip;
            Vector3 lastPos = strip.Points[strip.PointCount - 1].Position;
            float dist = Vector3.Distance(lastPos, groundPos);
            if (dist >= minSpacing)
            {
                Vector3 fwd = groundPos - lastPos;
                fwd.y = 0f;
                fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : slideDir;
                AppendGougePoint(strip, groundPos, groundNormal, fwd, halfW, pressure);
            }
            else if (strip.PointCount >= 2)
            {
                // Update live trailing tip cleanly so the trench tracks the sliding foot continuously
                int idx = strip.PointCount - 1;
                Vector3 prevPos = strip.Points[idx - 1].Position;
                strip.Points[idx].Position = groundPos;
                strip.Points[idx].Normal = groundNormal;
                strip.Points[idx].Distance = strip.Points[idx - 1].Distance + Vector3.Distance(prevPos, groundPos);
                strip.Points[idx].HalfWidth = halfW;
                strip.Points[idx].Pressure = pressure;
                strip.MeshDirty = true;
            }

            tracker.PrevGroundPos = groundPos;
            tracker.Primed = true;
            return true;
        }

        private void AppendGougePoint(GougeStrip s, Vector3 pos, Vector3 normal, Vector3 fwd, float halfW, float pressure)
        {
            if (s == null || s.PointCount >= MaxPointsPerStrip) return;
            float dist = s.PointCount == 0
                ? 0f
                : s.Points[s.PointCount - 1].Distance + Vector3.Distance(s.Points[s.PointCount - 1].Position, pos);

            s.Points[s.PointCount] = new GougePoint
            {
                Position = pos,
                Normal = normal.sqrMagnitude > 1e-4f ? normal.normalized : Vector3.up,
                Forward = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward,
                Distance = dist,
                HalfWidth = halfW,
                Pressure = pressure
            };
            s.PointCount++;
            s.MeshDirty = true;
            totalGougePointsRecorded++;
        }

        private void SealFoot(ref FootTracker tracker)
        {
            if (tracker.ActiveStrip != null)
            {
                tracker.ActiveStrip.Recording = false;
                tracker.ActiveStrip = null;
            }
        }

        private GougeStrip AllocateStrip(float holdSec, float fadeSec)
        {
            GougeStrip best = null;
            float oldestAge = -1f;
            for (int i = 0; i < strips.Length; i++)
            {
                GougeStrip s = strips[i];
                if (!s.Alive)
                {
                    best = s;
                    break;
                }
                if (!s.Recording && s.SealedAge > oldestAge)
                {
                    oldestAge = s.SealedAge;
                    best = s;
                }
            }
            best ??= strips[0];
            best.Alive = true;
            best.Recording = true;
            best.SealedAge = 0f;
            best.HoldDuration = holdSec;
            best.FadeDuration = fadeSec;
            best.Seed = 1f + NextFloat() * 97f;
            best.PointCount = 0;
            best.MeshDirty = false;
            return best;
        }

        private void StepAndRenderGouges(float dt, Camera activeCamera, int renderLayer)
        {
            bool canDraw = activeCamera != null && gougeMaterial != null;
            for (int i = 0; i < strips.Length; i++)
            {
                GougeStrip s = strips[i];
                if (s == null || !s.Alive) continue;

                float fade = 1f;
                if (!s.Recording)
                {
                    s.SealedAge += dt;
                    if (s.SealedAge > s.HoldDuration)
                    {
                        float f = (s.SealedAge - s.HoldDuration) / Mathf.Max(0.1f, s.FadeDuration);
                        if (f >= 1f)
                        {
                            s.Alive = false;
                            continue;
                        }
                        fade = 1f - f;
                    }
                }

                if (s.PointCount < 2) continue;
                if (s.MeshDirty)
                {
                    RebuildGougeMesh(s);
                    s.MeshDirty = false;
                }
                if (!canDraw) continue;

                s.Mpb.SetFloat(FadeId, fade);
                s.Mpb.SetFloat(OpacityId, 0.90f);
                s.Mpb.SetFloat(SeedId, s.Seed);

                Graphics.DrawMesh(
                    s.Mesh,
                    Matrix4x4.identity,
                    gougeMaterial,
                    renderLayer,
                    activeCamera,
                    0,
                    s.Mpb,
                    ShadowCastingMode.Off,
                    receiveShadows: false,
                    probeAnchor: null,
                    lightProbeUsage: LightProbeUsage.Off);
            }
        }

        private static void RebuildGougeMesh(GougeStrip s)
        {
            int count = s.PointCount;
            Vector3 boundsMin = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
            Vector3 boundsMax = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);

            for (int i = 0; i < count; i++)
            {
                GougePoint p = s.Points[i];
                Vector3 fwd = p.Forward;
                if (i > 0 && i < count - 1)
                {
                    Vector3 avg = s.Points[i + 1].Position - s.Points[i - 1].Position;
                    avg.y = 0f;
                    if (avg.sqrMagnitude > 1e-5f) fwd = avg.normalized;
                }
                Vector3 side = Vector3.Cross(p.Normal, fwd);
                if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
                side.Normalize();

                // Softly taper start and finish tips so trenches never end in flat razor rectangles
                float endTaper = 1f;
                if (i == 0) endTaper = 0.55f;
                else if (i == count - 1 && !s.Recording) endTaper = 0.72f;

                Vector3 lifted = p.Position + p.Normal * 0.022f;
                float w = p.HalfWidth * endTaper;
                Vector3 vL = lifted - side * w;
                Vector3 vR = lifted + side * w;

                s.Verts[i * 2] = vL;
                s.Verts[i * 2 + 1] = vR;
                s.Uvs[i * 2] = new Vector2(p.Distance, 0f);
                s.Uvs[i * 2 + 1] = new Vector2(p.Distance, 1f);

                float pr = p.Pressure * endTaper;
                float seedFrag = Mathf.Repeat(s.Seed * 0.013f, 1f);
                Color col = new Color(pr, 1f, seedFrag, 1f);
                s.Colors[i * 2] = col;
                s.Colors[i * 2 + 1] = col;

                boundsMin = Vector3.Min(boundsMin, Vector3.Min(vL, vR));
                boundsMax = Vector3.Max(boundsMax, Vector3.Max(vL, vR));
            }

            // Collapse unused vertices safely into last point so single pre-allocated mesh draws cleanly
            Vector3 tailPos = s.Verts[(count - 1) * 2];
            for (int i = count; i < MaxPointsPerStrip; i++)
            {
                s.Verts[i * 2] = tailPos;
                s.Verts[i * 2 + 1] = tailPos;
                s.Colors[i * 2] = Color.clear;
                s.Colors[i * 2 + 1] = Color.clear;
            }

            int triCount = (count - 1) * 6;
            for (int i = 0; i < count - 1; i++)
            {
                int b = i * 2;
                int t = i * 6;
                s.Tris[t] = b;
                s.Tris[t + 1] = b + 2;
                s.Tris[t + 2] = b + 1;
                s.Tris[t + 3] = b + 1;
                s.Tris[t + 4] = b + 2;
                s.Tris[t + 5] = b + 3;
            }
            for (int i = triCount; i < MaxIndicesPerStrip; i++)
            {
                s.Tris[i] = 0;
            }

            s.Mesh.vertices = s.Verts;
            s.Mesh.uv = s.Uvs;
            s.Mesh.colors = s.Colors;
            s.Mesh.triangles = s.Tris;
            Vector3 center = (boundsMin + boundsMax) * 0.5f;
            Vector3 size = (boundsMax - boundsMin) + Vector3.one * 2f;
            s.Mesh.bounds = new Bounds(center, size);
        }

        private void SpawnRock(
            Vector3 groundPos,
            Vector3 groundNormal,
            Vector3 slideDir,
            float slideSpeed,
            float bodyScale,
            ColossusBossConfig config,
            bool isBurstChunk)
        {
            int idx = -1;
            float oldest = -1f;
            for (int i = 0; i < rocks.Length; i++)
            {
                if (!rocks[i].Alive)
                {
                    idx = i;
                    break;
                }
                if (rocks[i].Age > oldest)
                {
                    oldest = rocks[i].Age;
                    idx = i;
                }
            }
            if (idx < 0) return;

            float speed01 = Mathf.Clamp01((slideSpeed - 1.5f) / 14f);
            float sizeMul = (config != null ? config.skidRockSizeScale : 1f) * Mathf.Lerp(0.80f, 1.30f, bodyScale - 0.8f);
            float launchMul = config != null ? config.skidRockLaunchSpeed : 6.2f;

            Vector3 side = Vector3.Cross(Vector3.up, slideDir);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
            side.Normalize();

            float sideSign = NextFloat() < 0.5f ? -1f : 1f;
            float latOffset = sideSign * Mathf.Lerp(0.18f, 0.56f, NextFloat()) * bodyScale;
            float fwdOffset = Mathf.Lerp(-0.15f, 0.45f, NextFloat()) * bodyScale;

            float baseScale = (isBurstChunk ? Mathf.Lerp(0.17f, 0.34f, NextFloat()) : Mathf.Lerp(0.08f, 0.24f, NextFloat())) *
                              sizeMul * Mathf.Lerp(0.75f, 1.18f, speed01);

            // Scatter primarily along travel direction with outward lateral spray & upward kick from the scraping sole
            float forwardVel = slideSpeed * Mathf.Lerp(0.38f, 0.92f, NextFloat()) + launchMul * Mathf.Lerp(0.15f, 0.55f, NextFloat());
            float lateralVel = sideSign * launchMul * Mathf.Lerp(0.24f, 0.78f, NextFloat()) * Mathf.Lerp(0.65f, 1.25f, speed01);
            float upVel = launchMul * Mathf.Lerp(0.45f, 1.18f, NextFloat()) * Mathf.Lerp(0.60f, 1.28f, speed01) * (isBurstChunk ? 1.15f : 1f);

            float shade = Mathf.Lerp(0.36f, 0.62f, NextFloat());
            Color rockTint = new Color(shade * 1.03f, shade * 0.99f, shade * 0.92f, 1f);

            rocks[idx] = new RockFragment
            {
                Alive = true,
                Variant = (totalRocksSpawned + idx) % RockMeshVariants,
                Age = 0f,
                MaxLife = Mathf.Lerp(1.65f, 2.55f, NextFloat()),
                RestTimer = 0f,
                FloorY = groundPos.y,
                BaseScale = baseScale,
                ScaleAspect = new Vector3(
                    Mathf.Lerp(0.75f, 1.35f, NextFloat()),
                    Mathf.Lerp(0.55f, 1.05f, NextFloat()),
                    Mathf.Lerp(0.75f, 1.35f, NextFloat())),
                Position = groundPos + side * latOffset + slideDir * fwdOffset + groundNormal * (baseScale * 0.45f),
                Velocity = slideDir * forwardVel + side * lateralVel + Vector3.up * upVel,
                Rotation = Quaternion.Euler(NextFloat() * 360f, NextFloat() * 360f, NextFloat() * 360f),
                AngularVelDeg = new Vector3(
                    Mathf.Lerp(-540f, 540f, NextFloat()),
                    Mathf.Lerp(-540f, 540f, NextFloat()),
                    Mathf.Lerp(-540f, 540f, NextFloat())),
                Bounces = 0,
                Tint = rockTint
            };
            totalRocksSpawned++;
        }

        private void StepAndRenderRocks(float dt, Camera activeCamera, int renderLayer)
        {
            bool canDraw = activeCamera != null && rockMaterial != null;
            for (int i = 0; i < rocks.Length; i++)
            {
                if (!rocks[i].Alive) continue;

                RockFragment r = rocks[i];
                r.Age += dt;
                if (r.Age >= r.MaxLife)
                {
                    rocks[i].Alive = false;
                    continue;
                }

                float floorY = r.FloorY + r.BaseScale * 0.35f;
                if (r.Bounces < 3 || r.Velocity.sqrMagnitude > 0.08f)
                {
                    r.Velocity.y -= 22.0f * dt;
                    r.Position += r.Velocity * dt;
                    r.Rotation = Quaternion.Euler(r.AngularVelDeg * dt) * r.Rotation;

                    float elev = r.Position.y - r.FloorY;
                    if (elev > maxRockElevationObserved) maxRockElevationObserved = elev;

                    if (r.Position.y <= floorY)
                    {
                        r.Position.y = floorY;
                        if (r.Velocity.y < -1.2f && r.Bounces < 2)
                        {
                            r.Velocity.y = -r.Velocity.y * 0.34f;
                            r.Velocity.x *= 0.58f;
                            r.Velocity.z *= 0.58f;
                            r.AngularVelDeg *= 0.55f;
                            r.Bounces++;
                        }
                        else
                        {
                            r.Velocity = Vector3.zero;
                            r.AngularVelDeg = Vector3.zero;
                            r.Bounces = 3;
                        }
                    }
                }
                else
                {
                    r.RestTimer += dt;
                }

                rocks[i] = r;
                if (!canDraw) continue;

                float lifeU = r.Age / Mathf.Max(0.1f, r.MaxLife);
                float shrink = 1f - Smoothstep(0.72f, 1.0f, lifeU);
                if (shrink <= 0.02f) continue;

                Vector3 sc = r.ScaleAspect * (r.BaseScale * shrink);
                Vector3 drawPos = r.Position - Vector3.up * ((1f - shrink) * r.BaseScale * 0.35f);
                rockMpb.SetColor(BaseColorId, r.Tint);

                Graphics.DrawMesh(
                    rockMeshes[r.Variant],
                    Matrix4x4.TRS(drawPos, r.Rotation, sc),
                    rockMaterial,
                    renderLayer,
                    activeCamera,
                    0,
                    rockMpb,
                    ShadowCastingMode.On,
                    receiveShadows: true,
                    probeAnchor: null,
                    lightProbeUsage: LightProbeUsage.Off);
            }
        }

        private void SpawnDust(Vector3 groundPos, Vector3 slideDir, float slideSpeed, float bodyScale)
        {
            int idx = -1;
            float oldest = -1f;
            for (int i = 0; i < dust.Length; i++)
            {
                if (!dust[i].Alive)
                {
                    idx = i;
                    break;
                }
                if (dust[i].Age > oldest)
                {
                    oldest = dust[i].Age;
                    idx = i;
                }
            }
            if (idx < 0) return;

            Vector3 side = Vector3.Cross(Vector3.up, slideDir);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
            side.Normalize();
            float sgn = NextFloat() < 0.5f ? -1f : 1f;

            dust[idx] = new SkidDustWisp
            {
                Alive = true,
                Age = 0f,
                Life = Mathf.Lerp(0.32f, 0.48f, NextFloat()),
                Size0 = 0.42f * bodyScale,
                Size1 = Mathf.Lerp(1.15f, 1.65f, NextFloat()) * bodyScale,
                Seed = 1f + NextFloat() * 75f,
                BaseAlpha = Mathf.Lerp(0.30f, 0.44f, Mathf.Clamp01(slideSpeed / 14f)),
                Position = groundPos + side * (sgn * 0.25f * bodyScale) + Vector3.up * (0.16f * bodyScale),
                Velocity = slideDir * (slideSpeed * 0.22f) + side * (sgn * 1.4f) + Vector3.up * Mathf.Lerp(0.65f, 1.35f, NextFloat())
            };
        }

        private void StepAndRenderDust(float dt, Camera activeCamera, int renderLayer)
        {
            bool canDraw = activeCamera != null && dustMaterial != null && dustQuad != null;
            for (int i = 0; i < dust.Length; i++)
            {
                if (!dust[i].Alive) continue;

                SkidDustWisp d = dust[i];
                d.Age += dt;
                float u = d.Age / Mathf.Max(0.08f, d.Life);
                if (u >= 1f)
                {
                    dust[i].Alive = false;
                    continue;
                }

                d.Velocity *= Mathf.Exp(-3.5f * dt);
                d.Position += d.Velocity * dt;
                dust[i] = d;

                if (!canDraw) continue;

                float ease = 1f - (1f - u) * (1f - u);
                float size = Mathf.Lerp(d.Size0, d.Size1, ease);
                Quaternion rot = Quaternion.LookRotation(activeCamera.transform.forward, activeCamera.transform.up);

                dustMpb.SetColor(HiColorId, new Color(0.82f, 0.79f, 0.74f, 1f));
                dustMpb.SetColor(LoColorId, new Color(0.46f, 0.43f, 0.39f, 1f));
                dustMpb.SetColor(RimColorId, new Color(0.92f, 0.89f, 0.84f, 1f));
                dustMpb.SetFloat(AlphaId, d.BaseAlpha);
                dustMpb.SetFloat(ProgressId, u);
                dustMpb.SetFloat(SeedId, d.Seed);
                dustMpb.SetFloat(ModeId, 1f);
                dustMpb.SetFloat(AspectStretchId, 1.35f);

                Graphics.DrawMesh(
                    dustQuad,
                    Matrix4x4.TRS(d.Position, rot, new Vector3(size * 1.3f, size, 1f)),
                    dustMaterial,
                    renderLayer,
                    activeCamera,
                    0,
                    dustMpb,
                    ShadowCastingMode.Off,
                    receiveShadows: false,
                    probeAnchor: null,
                    lightProbeUsage: LightProbeUsage.Off);
            }
        }

        private static Vector3 ResolveFootWorld(
            Transform footBone,
            Vector3 rootPos,
            Quaternion rootRot,
            float fallbackSideX,
            float fallbackFwdZ)
        {
            if (footBone != null) return footBone.position;
            return rootPos + rootRot * new Vector3(fallbackSideX, 0.10f, fallbackFwdZ);
        }

        private static void SampleFloor(
            Vector3 probePos,
            float bodyScale,
            GroundSampleFunc sampler,
            out Vector3 groundPos,
            out Vector3 groundNormal)
        {
            if (sampler != null && sampler(probePos, bodyScale, out groundPos, out groundNormal))
            {
                return;
            }
            groundPos = new Vector3(probePos.x, 0f, probePos.z);
            groundNormal = Vector3.up;
        }

        private void EnsureMaterials()
        {
            if (gougeMaterial == null)
            {
                Shader sh = Shader.Find("Stylized/Boss Ground Gouge");
                if (sh != null)
                {
                    gougeMaterial = new Material(sh) { name = "Runtime_BossGroundGouge" };
                }
            }
            if (rockMaterial == null)
            {
                Shader sh = Shader.Find("Stylized/World Toon Lit") ?? Shader.Find("Universal Render Pipeline/Lit");
                if (sh != null)
                {
                    rockMaterial = new Material(sh) { name = "Runtime_BossSkidRockDebris" };
                    rockMaterial.SetColor(BaseColorId, new Color(0.50f, 0.48f, 0.44f, 1f));
                }
            }
            if (dustMaterial == null)
            {
                Shader sh = Shader.Find("Stylized/Impact Smoke Burst");
                if (sh != null)
                {
                    dustMaterial = new Material(sh) { name = "Runtime_BossSkidDust" };
                }
            }
        }

        private static GougeStrip CreateStrip(int index)
        {
            Mesh m = new Mesh { name = $"BossGroundGougeStrip_{index}" };
            m.MarkDynamic();
            var verts = new Vector3[MaxVertsPerStrip];
            var uvs = new Vector2[MaxVertsPerStrip];
            var cols = new Color[MaxVertsPerStrip];
            var tris = new int[MaxIndicesPerStrip];
            m.vertices = verts;
            m.uv = uvs;
            m.colors = cols;
            m.triangles = tris;
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 40f);

            return new GougeStrip
            {
                Mesh = m,
                Verts = verts,
                Uvs = uvs,
                Colors = cols,
                Tris = tris,
                Mpb = new MaterialPropertyBlock()
            };
        }

        /// <summary>
        /// Generates a crisp flat-shaded faceted angular rock chunk matching Pixel_Pass's beveled stone style.
        /// </summary>
        private static Mesh BuildChiseledRockMesh(int variant)
        {
            // Base icosahedron vertices perturbed deterministically per variant into angular chiseled stone shards
            const float t = 1.61803399f;
            Vector3[] raw =
            {
                new(-1,  t,  0), new( 1,  t,  0), new(-1, -t,  0), new( 1, -t,  0),
                new( 0, -1,  t), new( 0,  1,  t), new( 0, -1, -t), new( 0,  1, -t),
                new( t,  0, -1), new( t,  0,  1), new(-t,  0, -1), new(-t,  0,  1),
            };

            for (int i = 0; i < raw.Length; i++)
            {
                Vector3 v = raw[i].normalized;
                float h = Mathf.Sin((i + 1) * 12.9898f + variant * 78.233f) * 43758.5453f;
                float r = Mathf.Lerp(0.72f, 1.18f, h - Mathf.Floor(h));
                if (variant == 1 && v.y < 0f) r *= 0.80f;
                if (variant == 2 && Mathf.Abs(v.x) > 0.4f) r *= 1.12f;
                raw[i] = v * (0.55f * r);
            }

            int[] idx =
            {
                0,11,5,  0,5,1,   0,1,7,   0,7,10,  0,10,11,
                1,5,9,   5,11,4,  11,10,2, 10,7,6,  7,1,8,
                3,9,4,   3,4,2,   3,2,6,   3,6,8,   3,8,9,
                4,9,5,   2,4,11,  6,2,10,  8,6,7,   9,8,1
            };

            // Split vertices per face for crisp flat-shaded cel rock planes
            Vector3[] verts = new Vector3[idx.Length];
            Vector3[] norms = new Vector3[idx.Length];
            Color[] cols = new Color[idx.Length];
            int[] tris = new int[idx.Length];

            for (int f = 0; f < idx.Length; f += 3)
            {
                Vector3 a = raw[idx[f]];
                Vector3 b = raw[idx[f + 1]];
                Vector3 c = raw[idx[f + 2]];
                Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                float shade = Mathf.Lerp(0.84f, 1.06f, n.y * 0.5f + 0.5f);
                Color fc = new Color(shade, shade, shade, 1f);

                verts[f] = a; verts[f + 1] = b; verts[f + 2] = c;
                norms[f] = n; norms[f + 1] = n; norms[f + 2] = n;
                cols[f] = fc; cols[f + 1] = fc; cols[f + 2] = fc;
                tris[f] = f; tris[f + 1] = f + 1; tris[f + 2] = f + 2;
            }

            Mesh m = new Mesh { name = $"BossChiseledRock_{variant}" };
            m.vertices = verts;
            m.normals = norms;
            m.colors = cols;
            m.triangles = tris;
            m.RecalculateBounds();
            return m;
        }

        private static Mesh BuildUnitQuad()
        {
            Mesh m = new Mesh { name = "BossSkidDustQuad" };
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

        private float NextFloat()
        {
            rngState ^= rngState << 13;
            rngState ^= rngState >> 17;
            rngState ^= rngState << 5;
            return (rngState & 0x00FFFFFFu) / 16777216f;
        }

        private static float Smoothstep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(1e-5f, edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static void SafeDestroy(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }
    }
}
