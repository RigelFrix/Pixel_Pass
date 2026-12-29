using UnityEngine;
using UnityEngine.Rendering;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Entity-agnostic runtime settings driving <see cref="HeavyGroundSkidVfx"/> (continuous excavated
    /// ground crater/furrow, lifted 3D ground cube slabs erupting along both sides, ballistic rock
    /// shards, and low skid dust during heavy knockback slides).
    /// </summary>
    public readonly struct HeavyGroundSkidSettings
    {
        public readonly bool Enabled;
        public readonly float MinSpeed;
        public readonly float MarkWidth;
        public readonly float LiftedCubeHeight;
        public readonly float MarkHoldSec;
        public readonly float MarkFadeSec;
        public readonly float RockSpawnRate;
        public readonly float RockSizeScale;
        public readonly float RockLaunchSpeed;

        public HeavyGroundSkidSettings(
            bool enabled,
            float minSpeed,
            float markWidth,
            float markHoldSec,
            float markFadeSec,
            float rockSpawnRate,
            float rockSizeScale,
            float rockLaunchSpeed,
            float liftedCubeHeight = 0.34f)
        {
            Enabled = enabled;
            MinSpeed = Mathf.Max(0.4f, minSpeed);
            MarkWidth = Mathf.Max(0.45f, markWidth);
            LiftedCubeHeight = Mathf.Max(0.08f, liftedCubeHeight);
            MarkHoldSec = Mathf.Max(0.4f, markHoldSec);
            MarkFadeSec = Mathf.Max(0.4f, markFadeSec);
            RockSpawnRate = Mathf.Max(0f, rockSpawnRate);
            RockSizeScale = Mathf.Max(0.25f, rockSizeScale);
            RockLaunchSpeed = Mathf.Max(0.5f, rockLaunchSpeed);
        }

        public static HeavyGroundSkidSettings Default => new(true, 1.8f, 1.55f, 3.4f, 2.0f, 26f, 1.0f, 6.2f, 0.34f);
    }

    /// <summary>
    /// Ground-contact knockback plowing VFX for heavy rigged entities:
    ///   1. Single continuous excavated ground crater/furrow bed (<c>Stylized/Ground Gouge</c>) spanning the
    ///      entity's full plowing stance—hugging the terrain with dark churned earth, lengthwise drag gouges,
    ///      and jagged torn rim borders.
    ///   2. Procedural opaque 3D lifted-ground cube/slab models (<c>Stylized/World Toon Lit</c>, full depth,
    ///      shadows, and PixelPass outlines) generated along BOTH outer sides of the crater/furrow, around the
    ///      initial crater origin, and curving around the front braking rim—popping upward and tilting outward
    ///      away from the furrow like fractured terrain chunks, then sinking cleanly back into the ground on fade.
    ///   3. Ballistic lifting rocks and low ground dust ejected along both plowed sides with gravity &amp; bounce.
    ///
    /// Zero per-frame heap allocations; all furrow meshes, lifted ground cubes, rocks, and dust quads are pre-allocated.
    /// </summary>
    public sealed class HeavyGroundSkidVfx
    {
        public delegate bool GroundSampleFunc(Vector3 worldPos, float bodyScale, out Vector3 groundPoint, out Vector3 groundNormal);

        private const int MaxGougeStrips = 4;
        private const int MaxPointsPerStrip = 64;
        // 1 entry taper row + up to MaxPointsPerStrip spine rows + 1 front rounded crater cap row
        private const int MaxRowsPerStrip = MaxPointsPerStrip + 2;
        private const int ProfileColumns = 5;
        private const int MaxVertsPerStrip = MaxRowsPerStrip * ProfileColumns;
        private const int MaxIndicesPerStrip = (MaxRowsPerStrip - 1) * (ProfileColumns - 1) * 6;
        private const int MaxLiftedCubes = 96;
        private const int MaxRocks = 48;
        private const int MaxDust = 16;
        private const int CubeMeshVariants = 3;
        private const int RockMeshVariants = 3;

        // Ground-hugging excavated furrow bed cross-section (-1 = outer left torn edge .. +1 = outer right torn edge)
        private static readonly float[] ProfileLateralOffset = { -1.00f, -0.62f, 0.00f, 0.62f, 1.00f };
        private static readonly float[] ProfileUvAcross = { 0.00f, 0.19f, 0.50f, 0.81f, 1.00f };
        private static readonly float[] ProfileCavityMask = { 0.00f, 0.88f, 1.00f, 0.88f, 0.00f };

        private static readonly int FadeId = Shader.PropertyToID("_Fade");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int UseVertexColorId = Shader.PropertyToID("_UseVertexColor");
        private static readonly int HiColorId = Shader.PropertyToID("_HiColor");
        private static readonly int LoColorId = Shader.PropertyToID("_LoColor");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
        private static readonly int ProgressId = Shader.PropertyToID("_Progress");
        private static readonly int ModeId = Shader.PropertyToID("_Mode");
        private static readonly int AspectStretchId = Shader.PropertyToID("_AspectStretch");
        private static readonly int Albedo1Id = Shader.PropertyToID("_Albedo1");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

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
            public int Index;
            public int Generation;
            public bool Alive;
            public bool Recording;
            public float SealedAge;
            public float HoldDuration;
            public float FadeDuration;
            public float CurrentFade;
            public float Seed;
            public float BodyScale;
            public float MaxBuiltHalfWidth;
            public Color GroundTint;
            public int PointCount;
            public bool MeshDirty;
            public readonly GougePoint[] Points = new GougePoint[MaxPointsPerStrip];
            public Vector3[] Verts;
            public Vector3[] Normals;
            public Vector2[] Uvs;
            public Vector2[] Uv2s;
            public Color[] Colors;
            public int[] Tris;
            public Mesh Mesh;
            public MaterialPropertyBlock Mpb;
        }

        private struct FurrowTracker
        {
            public bool Primed;
            public Vector3 PrevGroundPos;
            public Vector3 LastSlideDir;
            public float LastHalfWidth;
            public float LastCubeHeight;
            public float LastScaleFactor;
            public float CubeDistanceAccum;
            public int StaggerParity;
            public GougeStrip ActiveStrip;
        }

        private struct LiftedGroundCube
        {
            public bool Alive;
            public int StripIndex;
            public int StripGeneration;
            public int Variant;
            public int SideSign; // -1 = left side of furrow, +1 = right side, 0 = front/rear crater rim
            public float Age;
            public float RiseDuration;
            public float TopElevation;
            public Vector3 GroundOrigin;
            public Vector3 GroundNormal;
            public Vector3 TargetPosition;
            public Quaternion FlatRotation;
            public Quaternion TargetRotation;
            public Vector3 TargetScale;
            public Color Tint;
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
        private readonly LiftedGroundCube[] liftedCubes = new LiftedGroundCube[MaxLiftedCubes];
        private readonly RockFragment[] rocks = new RockFragment[MaxRocks];
        private readonly SkidDustWisp[] dust = new SkidDustWisp[MaxDust];
        private readonly Mesh[] cubeMeshes = new Mesh[CubeMeshVariants];
        private readonly Mesh[] rockMeshes = new Mesh[RockMeshVariants];
        private readonly RaycastHit[] tintProbeHits = new RaycastHit[4];
        private readonly MaterialPropertyBlock cubeMpb = new();
        private readonly MaterialPropertyBlock rockMpb = new();
        private readonly MaterialPropertyBlock dustMpb = new();
        private Mesh dustQuad;
        private Material gougeMaterial;
        private Material liftedCubeMaterial;
        private Material rockMaterial;
        private Material dustMaterial;

        private FurrowTracker furrow;
        private bool wasSkidding;
        private float rockSpawnAccum;
        private float dustSpawnAccum;
        private uint rngState = 0x5EED1234u;
        private int totalGougeStripsCreated;
        private int totalGougePointsRecorded;
        private int totalLiftedCubesSpawned;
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

        public int ActiveLiftedCubeCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < liftedCubes.Length; i++)
                {
                    if (liftedCubes[i].Alive) c++;
                }
                return c;
            }
        }

        public int ActiveLeftSideCubeCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < liftedCubes.Length; i++)
                {
                    if (liftedCubes[i].Alive && liftedCubes[i].SideSign < 0) c++;
                }
                return c;
            }
        }

        public int ActiveRightSideCubeCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < liftedCubes.Length; i++)
                {
                    if (liftedCubes[i].Alive && liftedCubes[i].SideSign > 0) c++;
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

        public float ActiveFurrowMaxWidth
        {
            get
            {
                float maxW = 0f;
                for (int i = 0; i < strips.Length; i++)
                {
                    GougeStrip s = strips[i];
                    if (s != null && s.Alive && s.PointCount >= 2)
                    {
                        maxW = Mathf.Max(maxW, s.MaxBuiltHalfWidth * 2f);
                    }
                }
                return maxW;
            }
        }

        public float ActiveFurrowMaxLiftedHeight
        {
            get
            {
                float maxH = 0f;
                for (int i = 0; i < liftedCubes.Length; i++)
                {
                    if (liftedCubes[i].Alive)
                    {
                        maxH = Mathf.Max(maxH, liftedCubes[i].TopElevation);
                    }
                }
                return maxH;
            }
        }

        public bool ActiveFurrowHasBothSideLiftedCubes => ActiveLeftSideCubeCount > 0 && ActiveRightSideCubeCount > 0;
        public int TotalGougeStripsCreated => totalGougeStripsCreated;
        public int TotalGougePointsRecorded => totalGougePointsRecorded;
        public int TotalLiftedCubesSpawned => totalLiftedCubesSpawned;
        public int TotalRocksSpawned => totalRocksSpawned;
        public float MaxRockElevationObserved => maxRockElevationObserved;
        public bool HasActiveEffects => ActiveGougeStripCount > 0 || ActiveLiftedCubeCount > 0 || ActiveRockCount > 0 || ActiveDustCount > 0;

        public bool TryGetLatestStripBounds(out Vector3 startPos, out Vector3 endPos, out float stripLength)
        {
            startPos = Vector3.zero;
            endPos = Vector3.zero;
            stripLength = 0f;

            GougeStrip latest = null;
            int bestGen = -1;
            for (int i = 0; i < strips.Length; i++)
            {
                GougeStrip s = strips[i];
                if (s == null || !s.Alive || s.PointCount < 2) continue;
                if (s.Generation > bestGen)
                {
                    bestGen = s.Generation;
                    latest = s;
                }
            }

            if (latest == null) return false;
            startPos = latest.Points[0].Position;
            endPos = latest.Points[latest.PointCount - 1].Position;
            stripLength = latest.Points[latest.PointCount - 1].Distance;
            return true;
        }

        public HeavyGroundSkidVfx()
        {
            for (int i = 0; i < MaxGougeStrips; i++)
            {
                strips[i] = CreateStrip(i);
            }
            for (int i = 0; i < CubeMeshVariants; i++)
            {
                cubeMeshes[i] = BuildLiftedGroundCubeMesh(i);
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
            Vector3 actorRootPos,
            Transform leftFootBone,
            Transform rightFootBone,
            Vector3 slideDir,
            float bodyScale,
            in HeavyGroundSkidSettings settings,
            GroundSampleFunc groundSampler)
        {
            if (disposed || !settings.Enabled) return;
            EnsureMaterials();

            Vector3 dir = slideDir.sqrMagnitude > 1e-4f ? new Vector3(slideDir.x, 0f, slideDir.z).normalized : Vector3.back;
            Vector3 footA = ResolveFootWorld(leftFootBone, actorRootPos, Quaternion.identity, -0.45f * bodyScale, 0.25f * bodyScale);
            Vector3 footB = ResolveFootWorld(rightFootBone, actorRootPos, Quaternion.identity, 0.45f * bodyScale, -0.25f * bodyScale);

            SampleFloor(footA, bodyScale, groundSampler, out Vector3 gA, out Vector3 nA);
            SampleFloor(footB, bodyScale, groundSampler, out Vector3 gB, out Vector3 nB);

            for (int i = 0; i < 3; i++)
            {
                SpawnRock(gA, nA, dir, 6.5f, bodyScale, in settings, isBurstChunk: true, lateralEdgeBias: -0.35f * bodyScale);
                SpawnRock(gB, nB, dir, 6.5f, bodyScale, in settings, isBurstChunk: true, lateralEdgeBias: 0.35f * bodyScale);
            }
            SpawnDust(gA, dir, 5.5f, bodyScale, -0.35f * bodyScale);
            SpawnDust(gB, dir, 5.5f, bodyScale, 0.35f * bodyScale);
        }

        public void StepAndRender(
            float dt,
            Transform actorTransform,
            Transform leftFootBone,
            Transform rightFootBone,
            Vector3 horizontalPushVel,
            float bodyScale,
            in HeavyGroundSkidSettings settings,
            GroundSampleFunc groundSampler,
            Camera activeCamera,
            int renderLayer)
        {
            if (disposed || dt < 0f || actorTransform == null) return;
            EnsureMaterials();

            bool enabled = settings.Enabled;
            float minSpeed = Mathf.Max(0.4f, settings.MinSpeed);
            float baseWidth = Mathf.Max(0.45f, settings.MarkWidth);
            float baseCubeHeight = Mathf.Max(0.08f, settings.LiftedCubeHeight);
            float holdSec = Mathf.Max(0.4f, settings.MarkHoldSec);
            float fadeSec = Mathf.Max(0.4f, settings.MarkFadeSec);
            float rockRate = Mathf.Max(0f, settings.RockSpawnRate);

            Vector3 flatVel = new Vector3(horizontalPushVel.x, 0f, horizontalPushVel.z);
            float slideSpeed = flatVel.magnitude;
            bool skiddingNow = enabled && slideSpeed >= minSpeed;

            if (skiddingNow)
            {
                Vector3 slideDir = flatVel / slideSpeed;
                float speed01 = Mathf.Clamp01((slideSpeed - minSpeed) / Mathf.Max(2f, 16f - minSpeed));
                float scaleFactor = ComputeScaleFactor(bodyScale);

                Vector3 leftWorld = ResolveFootWorld(leftFootBone, actorTransform.position, actorTransform.rotation, -0.44f * bodyScale, 0.20f * bodyScale);
                Vector3 rightWorld = ResolveFootWorld(rightFootBone, actorTransform.position, actorTransform.rotation, 0.44f * bodyScale, -0.20f * bodyScale);

                bool groundedPlow = UpdateUnifiedFurrow(
                    actorTransform,
                    leftWorld,
                    rightWorld,
                    slideDir,
                    speed01,
                    bodyScale,
                    scaleFactor,
                    baseWidth,
                    baseCubeHeight,
                    holdSec,
                    fadeSec,
                    in settings,
                    groundSampler,
                    out Vector3 plowGround,
                    out Vector3 plowNormal,
                    out float activeHalfW);

                if (groundedPlow)
                {
                    // Initial ground-breaking rock/dust burst along both crater shoulders
                    if (!wasSkidding && speed01 > 0.30f)
                    {
                        int burstCount = Mathf.RoundToInt(Mathf.Lerp(4f, 8f, speed01));
                        for (int i = 0; i < burstCount; i++)
                        {
                            float sideSign = (i % 2 == 0) ? -1f : 1f;
                            float edgeBias = sideSign * activeHalfW * Mathf.Lerp(0.50f, 0.85f, NextFloat());
                            SpawnRock(plowGround, plowNormal, slideDir, slideSpeed, bodyScale, in settings, isBurstChunk: true, lateralEdgeBias: edgeBias);
                        }
                        SpawnDust(plowGround, slideDir, slideSpeed, bodyScale, -activeHalfW * 0.62f);
                        SpawnDust(plowGround, slideDir, slideSpeed, bodyScale, activeHalfW * 0.62f);
                    }

                    // Continuous speed-coupled rocks & low dust ejected along both lifted-cube banks
                    float effectiveRate = rockRate * Mathf.Lerp(0.28f, 1.25f, speed01);
                    rockSpawnAccum += effectiveRate * dt;
                    int safety = 0;
                    while (rockSpawnAccum >= 1f && safety < 6)
                    {
                        rockSpawnAccum -= 1f;
                        safety++;
                        float sideSign = NextFloat() < 0.5f ? -1f : 1f;
                        float edgeBias = sideSign * activeHalfW * Mathf.Lerp(0.52f, 0.88f, NextFloat());
                        SpawnRock(plowGround, plowNormal, slideDir, slideSpeed, bodyScale, in settings, isBurstChunk: false, lateralEdgeBias: edgeBias);
                    }

                    dustSpawnAccum += Mathf.Lerp(5f, 15f, speed01) * dt;
                    if (dustSpawnAccum >= 1f)
                    {
                        dustSpawnAccum -= 1f;
                        float sideSign = NextFloat() < 0.5f ? -1f : 1f;
                        SpawnDust(plowGround, slideDir, slideSpeed, bodyScale, sideSign * activeHalfW * Mathf.Lerp(0.38f, 0.78f, NextFloat()));
                    }
                }
            }
            else if (wasSkidding)
            {
                SpawnFrontBrakingRimCubes(in settings);
                SealFurrow();
                rockSpawnAccum = 0f;
                dustSpawnAccum = 0f;
            }

            wasSkidding = skiddingNow;

            StepAndRenderGouges(dt, activeCamera, renderLayer);
            StepAndRenderLiftedCubes(dt, activeCamera, renderLayer);
            StepAndRenderRocks(dt, activeCamera, renderLayer);
            StepAndRenderDust(dt, activeCamera, renderLayer);
        }

        public void ClearAll()
        {
            SealFurrow();
            furrow.Primed = false;
            furrow.CubeDistanceAccum = 0f;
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
                    strips[i].CurrentFade = 0f;
                    strips[i].MaxBuiltHalfWidth = 0f;
                }
            }
            for (int i = 0; i < liftedCubes.Length; i++) liftedCubes[i].Alive = false;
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
            for (int i = 0; i < cubeMeshes.Length; i++)
            {
                if (cubeMeshes[i] != null) SafeDestroy(cubeMeshes[i]);
                cubeMeshes[i] = null;
            }
            for (int i = 0; i < rockMeshes.Length; i++)
            {
                if (rockMeshes[i] != null) SafeDestroy(rockMeshes[i]);
                rockMeshes[i] = null;
            }
            if (dustQuad != null) SafeDestroy(dustQuad);
            dustQuad = null;
            if (gougeMaterial != null) SafeDestroy(gougeMaterial);
            if (liftedCubeMaterial != null) SafeDestroy(liftedCubeMaterial);
            if (rockMaterial != null) SafeDestroy(rockMaterial);
            if (dustMaterial != null) SafeDestroy(dustMaterial);
            gougeMaterial = null;
            liftedCubeMaterial = null;
            rockMaterial = null;
            dustMaterial = null;
        }

        private bool UpdateUnifiedFurrow(
            Transform actorTransform,
            Vector3 leftFootWorld,
            Vector3 rightFootWorld,
            Vector3 slideDir,
            float speed01,
            float bodyScale,
            float scaleFactor,
            float baseWidth,
            float baseCubeHeight,
            float holdSec,
            float fadeSec,
            in HeavyGroundSkidSettings settings,
            GroundSampleFunc groundSampler,
            out Vector3 groundPos,
            out Vector3 groundNormal,
            out float halfWidth)
        {
            Vector3 actorRootPos = actorTransform.position;
            Vector3 feetMid = (leftFootWorld + rightFootWorld) * 0.5f;
            Vector3 probeCenter = new Vector3(
                Mathf.Lerp(actorRootPos.x, feetMid.x, 0.35f),
                Mathf.Min(actorRootPos.y, feetMid.y),
                Mathf.Lerp(actorRootPos.z, feetMid.z, 0.35f));

            SampleFloor(probeCenter, bodyScale, groundSampler, out groundPos, out groundNormal);

            float minFootHeight = Mathf.Min(leftFootWorld.y, rightFootWorld.y) - groundPos.y;
            float rootHeight = actorRootPos.y - groundPos.y;
            float effectiveGroundHeight = Mathf.Min(minFootHeight, rootHeight);
            float maxPlowHeight = 1.05f * Mathf.Max(0.85f, bodyScale);

            if (effectiveGroundHeight > maxPlowHeight)
            {
                SealFurrow();
                furrow.Primed = false;
                halfWidth = baseWidth * 0.5f * scaleFactor;
                return false;
            }

            Vector3 sideAxis = ComputeSideAxis(groundNormal, slideDir);
            float footLateralSpan = Mathf.Abs(Vector3.Dot(rightFootWorld - leftFootWorld, sideAxis));
            footLateralSpan = Mathf.Clamp(footLateralSpan, 0.45f * scaleFactor, 1.35f * scaleFactor);

            float contactWeight = 1f - Mathf.Clamp01(Mathf.Max(0f, effectiveGroundHeight) / Mathf.Max(0.20f, maxPlowHeight));
            float speedWidthMul = Mathf.Lerp(0.90f, 1.12f, speed01);
            float totalWidth = baseWidth * scaleFactor * speedWidthMul;
            float stanceFloorWidth = (footLateralSpan + 0.58f * scaleFactor) * 1.32f;
            totalWidth = Mathf.Clamp(Mathf.Max(totalWidth, stanceFloorWidth), baseWidth * scaleFactor * 0.85f, baseWidth * scaleFactor * 1.30f);
            halfWidth = totalWidth * 0.5f;

            float cubeHeight = baseCubeHeight * scaleFactor * Mathf.Lerp(0.84f, 1.15f, speed01) * Mathf.Lerp(0.80f, 1.0f, contactWeight);
            float pressure = Mathf.Clamp01(Mathf.Lerp(0.58f, 1.0f, speed01) * Mathf.Lerp(0.72f, 1.0f, contactWeight));
            float minSpacing = Mathf.Clamp(0.22f * scaleFactor, 0.18f, 0.42f);

            // Teleport / discontinuity guard: never stretch an active furrow across a large jump
            if (furrow.ActiveStrip != null && furrow.ActiveStrip.Recording && furrow.ActiveStrip.PointCount > 0)
            {
                Vector3 prevRecorded = furrow.ActiveStrip.Points[furrow.ActiveStrip.PointCount - 1].Position;
                if (Vector3.Distance(prevRecorded, groundPos) > 4.5f * scaleFactor)
                {
                    SealFurrow();
                }
            }

            if (furrow.ActiveStrip == null || !furrow.ActiveStrip.Recording || furrow.ActiveStrip.PointCount >= MaxPointsPerStrip)
            {
                Color groundTint = SampleGroundSurfaceTint(groundPos, actorTransform, bodyScale);
                GougeStrip strip = AllocateStrip(holdSec, fadeSec, scaleFactor, groundTint);
                furrow.ActiveStrip = strip;
                furrow.CubeDistanceAccum = 0f;
                totalGougeStripsCreated++;

                // Only bridge from PrevGroundPos when continuing an unbroken contiguous rollover within local reach;
                // never connect a brand-new skill's furrow back to a previous sealed skid mark!
                bool canBridgePrev = furrow.Primed &&
                    Vector3.Distance(furrow.PrevGroundPos, groundPos) <= 2.2f * scaleFactor;
                Vector3 entryPos = canBridgePrev
                    ? Vector3.Lerp(furrow.PrevGroundPos, groundPos, 0.25f)
                    : (groundPos - slideDir * (0.30f * scaleFactor));
                SampleFloor(entryPos, bodyScale, groundSampler, out Vector3 entryGround, out Vector3 entryNormal);

                AppendGougePoint(strip, entryGround, entryNormal, slideDir, halfWidth * 0.86f, pressure * 0.82f);
                AppendGougePoint(strip, groundPos, groundNormal, slideDir, halfWidth, pressure);

                // Immediately erupt lifted ground cubes framing the initial crater start and both side rims
                SpawnCraterOriginCubes(strip, entryGround, entryNormal, slideDir, halfWidth, cubeHeight, scaleFactor, settings.RockSizeScale);
                SpawnFurrowSideCubePair(strip, groundPos, groundNormal, slideDir, halfWidth, cubeHeight, scaleFactor, settings.RockSizeScale, speed01);
            }
            else
            {
                GougeStrip strip = furrow.ActiveStrip;
                int lastIdx = strip.PointCount - 1;
                Vector3 anchorPos = strip.PointCount >= 2 ? strip.Points[lastIdx - 1].Position : strip.Points[lastIdx].Position;
                Vector3 lastPos = strip.Points[lastIdx].Position;
                float distFromLast = Vector3.Distance(lastPos, groundPos);
                float distFromAnchor = Vector3.Distance(anchorPos, groundPos);

                if (distFromLast >= minSpacing)
                {
                    Vector3 fwd = groundPos - lastPos;
                    fwd.y = 0f;
                    fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : slideDir;

                    AppendGougePoint(strip, groundPos, groundNormal, fwd, halfWidth, pressure);
                    furrow.CubeDistanceAccum += distFromLast;

                    // Spawn paired lifted-ground cube slabs along BOTH left & right furrow banks as the Boss plows
                    float cubeInterval = 0.48f * scaleFactor;
                    int safety = 0;
                    while (furrow.CubeDistanceAccum >= cubeInterval && safety < 4)
                    {
                        furrow.CubeDistanceAccum -= cubeInterval;
                        safety++;
                        float backT = furrow.CubeDistanceAccum / Mathf.Max(0.01f, distFromLast);
                        Vector3 spawnCenter = Vector3.Lerp(groundPos, lastPos, Mathf.Clamp01(backT));
                        SpawnFurrowSideCubePair(strip, spawnCenter, groundNormal, fwd, halfWidth, cubeHeight, scaleFactor, settings.RockSizeScale, speed01);
                    }
                }
                else if (strip.PointCount >= 2 && distFromAnchor >= 0.05f)
                {
                    Vector3 fwd = groundPos - anchorPos;
                    fwd.y = 0f;
                    Vector3 smoothFwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : strip.Points[lastIdx].Forward;

                    strip.Points[lastIdx].Position = groundPos;
                    strip.Points[lastIdx].Normal = groundNormal;
                    strip.Points[lastIdx].Forward = smoothFwd;
                    strip.Points[lastIdx].Distance = strip.Points[lastIdx - 1].Distance + distFromAnchor;
                    strip.Points[lastIdx].HalfWidth = halfWidth;
                    strip.Points[lastIdx].Pressure = pressure;
                    strip.MeshDirty = true;
                }
            }

            furrow.PrevGroundPos = groundPos;
            furrow.LastSlideDir = slideDir;
            furrow.LastHalfWidth = halfWidth;
            furrow.LastCubeHeight = cubeHeight;
            furrow.LastScaleFactor = scaleFactor;
            furrow.Primed = true;
            return true;
        }

        private void AppendGougePoint(
            GougeStrip s,
            Vector3 pos,
            Vector3 normal,
            Vector3 fwd,
            float halfW,
            float pressure)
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

        private void SealFurrow()
        {
            if (furrow.ActiveStrip != null)
            {
                furrow.ActiveStrip.Recording = false;
                furrow.ActiveStrip.MeshDirty = true;
                furrow.ActiveStrip = null;
            }
            // Clear primed state so the next skid/blitz always starts an independent furrow at its own origin
            furrow.Primed = false;
            furrow.CubeDistanceAccum = 0f;
        }

        private GougeStrip AllocateStrip(float holdSec, float fadeSec, float scaleFactor, Color groundTint)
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
            best.Generation++;
            best.Alive = true;
            best.Recording = true;
            best.SealedAge = 0f;
            best.HoldDuration = holdSec;
            best.FadeDuration = fadeSec;
            best.CurrentFade = 1f;
            best.Seed = 1f + NextFloat() * 97f;
            best.BodyScale = scaleFactor;
            best.GroundTint = groundTint;
            best.MaxBuiltHalfWidth = 0f;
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
                            s.CurrentFade = 0f;
                            continue;
                        }
                        fade = 1f - f;
                    }
                }
                s.CurrentFade = fade;

                if (s.PointCount < 2) continue;
                if (s.MeshDirty)
                {
                    RebuildGougeMesh(s);
                    s.MeshDirty = false;
                }
                if (!canDraw) continue;

                s.Mpb.SetFloat(FadeId, fade);
                s.Mpb.SetFloat(OpacityId, 0.94f);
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
            int rowCount = count + 2; // 0 = entry skirt, 1..count = excavated crater bed, count+1 = front rounded toe
            int activeVerts = rowCount * ProfileColumns;

            Vector3 boundsMin = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
            Vector3 boundsMax = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);

            float maxHalfW = 0f;
            float seedFrac = Mathf.Repeat(s.Seed * 0.013f, 1f);
            float scaleRef = Mathf.Max(0.6f, s.BodyScale);

            GougePoint firstPt = s.Points[0];
            Vector3 firstFwd = ResolveSegmentForward(s, 0);
            Vector3 firstSide = ComputeSideAxis(firstPt.Normal, firstFwd);

            // Row 0: rear entry rounded crater taper
            WriteFurrowRow(
                s,
                rowIndex: 0,
                center: firstPt.Position - firstFwd * (0.42f * firstPt.HalfWidth),
                normal: firstPt.Normal,
                fwd: firstFwd,
                side: firstSide,
                distance: Mathf.Max(0f, firstPt.Distance - 0.42f * firstPt.HalfWidth),
                halfWidth: firstPt.HalfWidth * 0.62f,
                pressure: firstPt.Pressure * 0.55f,
                endFade: 0f,
                seedFrac: seedFrac,
                arcAdvance: -0.14f * firstPt.HalfWidth,
                ref boundsMin,
                ref boundsMax);

            // Rows 1..count: continuous wide excavated crater/furrow bed hugging the terrain
            for (int i = 0; i < count; i++)
            {
                GougePoint p = s.Points[i];
                Vector3 fwd = ResolveSegmentForward(s, i);
                Vector3 side = ComputeSideAxis(p.Normal, fwd);

                float entryWidthT = Smoothstep(0f, 0.45f * scaleRef, p.Distance);
                float rowHalfW = p.HalfWidth * Mathf.Lerp(0.84f, 1.00f, entryWidthT);
                maxHalfW = Mathf.Max(maxHalfW, rowHalfW);

                WriteFurrowRow(
                    s,
                    rowIndex: i + 1,
                    center: p.Position,
                    normal: p.Normal,
                    fwd: fwd,
                    side: side,
                    distance: p.Distance,
                    halfWidth: rowHalfW,
                    pressure: p.Pressure,
                    endFade: 1f,
                    seedFrac: seedFrac,
                    arcAdvance: 0f,
                    ref boundsMin,
                    ref boundsMax);
            }

            // Row count+1: rounded front plowed toe ahead of the Boss's sliding mass
            GougePoint lastPt = s.Points[count - 1];
            Vector3 lastFwd = ResolveSegmentForward(s, count - 1);
            Vector3 lastSide = ComputeSideAxis(lastPt.Normal, lastFwd);

            WriteFurrowRow(
                s,
                rowIndex: count + 1,
                center: lastPt.Position + lastFwd * (0.45f * lastPt.HalfWidth),
                normal: lastPt.Normal,
                fwd: lastFwd,
                side: lastSide,
                distance: lastPt.Distance + 0.45f * lastPt.HalfWidth,
                halfWidth: lastPt.HalfWidth * 0.60f,
                pressure: lastPt.Pressure * 0.55f,
                endFade: 0f,
                seedFrac: seedFrac,
                arcAdvance: 0.16f * lastPt.HalfWidth,
                ref boundsMin,
                ref boundsMax);

            s.MaxBuiltHalfWidth = maxHalfW;

            Vector3 tailPos = s.Verts[(rowCount - 1) * ProfileColumns + 2];
            for (int v = activeVerts; v < MaxVertsPerStrip; v++)
            {
                s.Verts[v] = tailPos;
                s.Normals[v] = Vector3.up;
                s.Uvs[v] = Vector2.zero;
                s.Uv2s[v] = Vector2.zero;
                s.Colors[v] = Color.clear;
            }

            int t = 0;
            for (int r = 0; r < rowCount - 1; r++)
            {
                int rowA = r * ProfileColumns;
                int rowB = (r + 1) * ProfileColumns;
                for (int c = 0; c < ProfileColumns - 1; c++)
                {
                    int bl = rowA + c;
                    int br = bl + 1;
                    int fl = rowB + c;
                    int fr = fl + 1;

                    s.Tris[t++] = bl;
                    s.Tris[t++] = fl;
                    s.Tris[t++] = br;
                    s.Tris[t++] = br;
                    s.Tris[t++] = fl;
                    s.Tris[t++] = fr;
                }
            }
            for (int i = t; i < MaxIndicesPerStrip; i++)
            {
                s.Tris[i] = 0;
            }

            s.Mesh.vertices = s.Verts;
            s.Mesh.normals = s.Normals;
            s.Mesh.uv = s.Uvs;
            s.Mesh.uv2 = s.Uv2s;
            s.Mesh.colors = s.Colors;
            s.Mesh.triangles = s.Tris;

            Vector3 center = (boundsMin + boundsMax) * 0.5f;
            Vector3 size = (boundsMax - boundsMin) + Vector3.one * 2f;
            s.Mesh.bounds = new Bounds(center, size);
        }

        private static void WriteFurrowRow(
            GougeStrip s,
            int rowIndex,
            Vector3 center,
            Vector3 normal,
            Vector3 fwd,
            Vector3 side,
            float distance,
            float halfWidth,
            float pressure,
            float endFade,
            float seedFrac,
            float arcAdvance,
            ref Vector3 boundsMin,
            ref Vector3 boundsMax)
        {
            int rowBase = rowIndex * ProfileColumns;
            float leftJitter = (ValueNoise1D(distance * 1.15f + s.Seed * 7.31f) - 0.5f) * 0.14f;
            float rightJitter = (ValueNoise1D(distance * 1.15f - s.Seed * 4.91f + 31.3f) - 0.5f) * 0.14f;

            for (int c = 0; c < ProfileColumns; c++)
            {
                float latUnit = ProfileLateralOffset[c];
                float latJit = c < 2 ? leftJitter : (c > 2 ? rightJitter : 0f);
                float centerCos = Mathf.Cos(Mathf.Clamp(latUnit, -1f, 1f) * (Mathf.PI * 0.5f));
                Vector3 pos = center + side * ((latUnit + latJit) * halfWidth) + fwd * (arcAdvance * centerCos) + normal * 0.016f;

                int idx = rowBase + c;
                s.Verts[idx] = pos;
                s.Normals[idx] = normal;
                s.Uvs[idx] = new Vector2(distance, ProfileUvAcross[c]);
                s.Uv2s[idx] = new Vector2(0f, ProfileCavityMask[c]);
                s.Colors[idx] = new Color(pressure, 0f, seedFrac, endFade);

                boundsMin = Vector3.Min(boundsMin, pos);
                boundsMax = Vector3.Max(boundsMax, pos);
            }
        }

        /// <summary>
        /// Erupts an initial arc of tilted lifted-ground cubes framing the rear &amp; shoulders when a crater spawns.
        /// </summary>
        private void SpawnCraterOriginCubes(
            GougeStrip strip,
            Vector3 originPos,
            Vector3 groundNormal,
            Vector3 slideDir,
            float halfWidth,
            float cubeHeight,
            float scaleFactor,
            float sizeScale)
        {
            if (strip == null) return;
            Vector3 side = ComputeSideAxis(groundNormal, slideDir);

            // Rear-left, rear-center, and rear-right tilted ground slabs framing the impact crater entry
            for (int i = -1; i <= 1; i++)
            {
                float angleDeg = i * 48f + Mathf.Lerp(-8f, 8f, NextFloat());
                float rad = angleDeg * Mathf.Deg2Rad;
                Vector3 outward = (-slideDir * Mathf.Cos(rad) + side * Mathf.Sin(rad)).normalized;
                float radius = halfWidth * Mathf.Lerp(0.76f, 0.94f, NextFloat());
                Vector3 spawnPos = originPos + outward * radius;

                SpawnLiftedGroundCube(
                    strip,
                    spawnPos,
                    groundNormal,
                    outward,
                    slideDir,
                    sideSign: i,
                    cubeHeight * Mathf.Lerp(0.78f, 1.04f, NextFloat()),
                    scaleFactor,
                    sizeScale,
                    isSecondaryOuter: false,
                    tiltMinDeg: 26f,
                    tiltMaxDeg: 44f);
            }
        }

        /// <summary>
        /// Spawns chunky tilted lifted-ground cube slabs along BOTH the left and right sides of the furrow.
        /// </summary>
        private void SpawnFurrowSideCubePair(
            GougeStrip strip,
            Vector3 centerGroundPos,
            Vector3 groundNormal,
            Vector3 fwdDir,
            float halfWidth,
            float cubeHeight,
            float scaleFactor,
            float sizeScale,
            float speed01)
        {
            if (strip == null) return;
            Vector3 side = ComputeSideAxis(groundNormal, fwdDir);
            furrow.StaggerParity++;

            // Primary lifted ground slab on BOTH left (-1) and right (+1) crater banks
            for (int sideIdx = 0; sideIdx < 2; sideIdx++)
            {
                int sideSign = sideIdx == 0 ? -1 : 1;
                Vector3 outward = side * sideSign;

                // Stagger slightly lengthwise between left & right sides so the blocks never look artificially mirrored
                float staggerSign = ((furrow.StaggerParity + sideIdx) % 2 == 0) ? 1f : -1f;
                float fwdJitter = (staggerSign * 0.14f + Mathf.Lerp(-0.08f, 0.08f, NextFloat())) * scaleFactor;
                float latDist = halfWidth * Mathf.Lerp(0.80f, 0.98f, NextFloat());
                Vector3 primaryPos = centerGroundPos + outward * latDist + fwdDir * fwdJitter;

                // Slight forward plow component blended into outward tilt so slabs lean away & slightly forward
                Vector3 tiltOut = (outward * 0.90f + fwdDir * Mathf.Lerp(0.08f, 0.28f, NextFloat())).normalized;

                SpawnLiftedGroundCube(
                    strip,
                    primaryPos,
                    groundNormal,
                    tiltOut,
                    fwdDir,
                    sideSign,
                    cubeHeight * Mathf.Lerp(0.86f, 1.24f, NextFloat()) * Mathf.Lerp(0.90f, 1.10f, speed01),
                    scaleFactor,
                    sizeScale,
                    isSecondaryOuter: false,
                    tiltMinDeg: 25f,
                    tiltMaxDeg: 46f);

                // Occasional smaller secondary outer fractured cube tucked behind the primary slab for natural stepped edge
                if (NextFloat() < 0.42f)
                {
                    float outerLat = halfWidth * Mathf.Lerp(1.04f, 1.24f, NextFloat());
                    Vector3 outerPos = centerGroundPos + outward * outerLat + fwdDir * (fwdJitter + Mathf.Lerp(-0.18f, 0.18f, NextFloat()) * scaleFactor);
                    SpawnLiftedGroundCube(
                        strip,
                        outerPos,
                        groundNormal,
                        outward,
                        fwdDir,
                        sideSign,
                        cubeHeight * Mathf.Lerp(0.52f, 0.78f, NextFloat()),
                        scaleFactor,
                        sizeScale,
                        isSecondaryOuter: true,
                        tiltMinDeg: 10f,
                        tiltMaxDeg: 26f);
                }
            }
        }

        /// <summary>
        /// Spawns a curved front arc of lifted ground cubes piled ahead of the Boss's braking mass.
        /// </summary>
        private void SpawnFrontBrakingRimCubes(in HeavyGroundSkidSettings settings)
        {
            GougeStrip strip = furrow.ActiveStrip;
            if (strip == null || strip.PointCount < 2) return;
            GougePoint tip = strip.Points[strip.PointCount - 1];
            Vector3 fwd = ResolveSegmentForward(strip, strip.PointCount - 1);
            Vector3 side = ComputeSideAxis(tip.Normal, fwd);

            for (int i = -1; i <= 1; i++)
            {
                float angleDeg = i * 44f + Mathf.Lerp(-7f, 7f, NextFloat());
                float rad = angleDeg * Mathf.Deg2Rad;
                Vector3 outward = (fwd * Mathf.Cos(rad) + side * Mathf.Sin(rad)).normalized;
                Vector3 spawnPos = tip.Position + outward * (tip.HalfWidth * Mathf.Lerp(0.76f, 0.96f, NextFloat()));

                SpawnLiftedGroundCube(
                    strip,
                    spawnPos,
                    tip.Normal,
                    outward,
                    fwd,
                    sideSign: i,
                    furrow.LastCubeHeight * Mathf.Lerp(0.88f, 1.18f, NextFloat()),
                    furrow.LastScaleFactor,
                    settings.RockSizeScale,
                    isSecondaryOuter: false,
                    tiltMinDeg: 28f,
                    tiltMaxDeg: 48f);
            }
        }

        private void SpawnLiftedGroundCube(
            GougeStrip strip,
            Vector3 groundPos,
            Vector3 groundNormal,
            Vector3 outwardDir,
            Vector3 furrowFwd,
            int sideSign,
            float targetCubeHeight,
            float scaleFactor,
            float sizeScale,
            bool isSecondaryOuter,
            float tiltMinDeg,
            float tiltMaxDeg)
        {
            int idx = -1;
            int oldestFallback = 0;
            for (int i = 0; i < liftedCubes.Length; i++)
            {
                if (!liftedCubes[i].Alive)
                {
                    idx = i;
                    break;
                }
                GougeStrip owner = strips[liftedCubes[i].StripIndex];
                if (owner == null || !owner.Alive || owner.Generation != liftedCubes[i].StripGeneration)
                {
                    idx = i;
                    break;
                }
                if (owner.CurrentFade < strips[liftedCubes[oldestFallback].StripIndex].CurrentFade)
                {
                    oldestFallback = i;
                }
            }
            if (idx < 0) idx = oldestFallback;

            float clampSize = Mathf.Clamp(sizeScale, 0.6f, 1.5f);
            float slabThicknessY = Mathf.Max(0.16f, targetCubeHeight * Mathf.Lerp(0.86f, 1.16f, NextFloat())) * clampSize;
            float slabWidthX = (isSecondaryOuter ? Mathf.Lerp(0.24f, 0.42f, NextFloat()) : Mathf.Lerp(0.36f, 0.60f, NextFloat())) * scaleFactor * clampSize;
            float slabLengthZ = (isSecondaryOuter ? Mathf.Lerp(0.26f, 0.46f, NextFloat()) : Mathf.Lerp(0.40f, 0.68f, NextFloat())) * scaleFactor * clampSize;

            // Construct a guaranteed outward-tilting cube rotation using vectors (immune to handedness inversions):
            // the cube's +Y top surface leans away from the crater center by [tiltMinDeg..tiltMaxDeg] so the inner
            // crater edge rises cleanly upward while the outer base stays firmly rooted in the ground!
            Vector3 flatOut = Vector3.ProjectOnPlane(outwardDir, groundNormal);
            if (flatOut.sqrMagnitude < 1e-4f) flatOut = Vector3.right;
            flatOut.Normalize();

            float tiltRad = Mathf.Lerp(tiltMinDeg, tiltMaxDeg, NextFloat()) * Mathf.Deg2Rad;
            Vector3 tiltedUp = (groundNormal * Mathf.Cos(tiltRad) + flatOut * Mathf.Sin(tiltRad)).normalized;

            float yawJitterRad = Mathf.Lerp(-20f, 20f, NextFloat()) * Mathf.Deg2Rad;
            Vector3 baseAlong = Vector3.Cross(groundNormal, flatOut);
            if (baseAlong.sqrMagnitude < 1e-4f) baseAlong = furrowFwd;
            Vector3 jitteredAlong = (baseAlong * Mathf.Cos(yawJitterRad) + flatOut * Mathf.Sin(yawJitterRad)).normalized;

            Vector3 flatFwd = Vector3.ProjectOnPlane(jitteredAlong, groundNormal);
            if (flatFwd.sqrMagnitude < 1e-4f) flatFwd = Vector3.forward;
            Quaternion flatRot = Quaternion.LookRotation(flatFwd.normalized, groundNormal);

            Vector3 targetFwd = Vector3.ProjectOnPlane(jitteredAlong, tiltedUp);
            if (targetFwd.sqrMagnitude < 1e-4f) targetFwd = Vector3.Cross(flatOut, tiltedUp);
            Quaternion targetRot = Quaternion.LookRotation(targetFwd.normalized, tiltedUp);

            // Root the tilted cube firmly into the ground so its outer base never floats above the terrain,
            // while its lifted top edge rises crisply to the desired height above floor level.
            float centerLift = slabThicknessY * (isSecondaryOuter ? 0.16f : 0.24f) + Mathf.Sin(tiltRad) * slabWidthX * 0.20f;
            Vector3 targetPos = groundPos + groundNormal * centerLift;
            float topElevation = centerLift + Mathf.Cos(tiltRad) * (slabThicknessY * 0.5f) + Mathf.Sin(tiltRad) * (slabWidthX * 0.5f);

            // Subtle per-cube brightness variation around the sampled ground surface color
            float toneVar = Mathf.Lerp(0.88f, 1.08f, NextFloat());
            Color baseTint = strip.GroundTint;
            Color cubeTint = new Color(
                Mathf.Clamp01(baseTint.r * toneVar),
                Mathf.Clamp01(baseTint.g * toneVar),
                Mathf.Clamp01(baseTint.b * toneVar),
                1f);

            liftedCubes[idx] = new LiftedGroundCube
            {
                Alive = true,
                StripIndex = strip.Index,
                StripGeneration = strip.Generation,
                Variant = (totalLiftedCubesSpawned + idx) % CubeMeshVariants,
                SideSign = sideSign,
                Age = 0f,
                RiseDuration = Mathf.Lerp(0.085f, 0.135f, NextFloat()),
                TopElevation = topElevation,
                GroundOrigin = groundPos,
                GroundNormal = groundNormal,
                TargetPosition = targetPos,
                FlatRotation = flatRot,
                TargetRotation = targetRot,
                TargetScale = new Vector3(slabWidthX, slabThicknessY, slabLengthZ),
                Tint = cubeTint
            };
            totalLiftedCubesSpawned++;
        }

        private void StepAndRenderLiftedCubes(float dt, Camera activeCamera, int renderLayer)
        {
            bool canDraw = activeCamera != null && liftedCubeMaterial != null;
            for (int i = 0; i < liftedCubes.Length; i++)
            {
                if (!liftedCubes[i].Alive) continue;

                LiftedGroundCube c = liftedCubes[i];
                GougeStrip owner = strips[c.StripIndex];
                if (owner == null || !owner.Alive || owner.Generation != c.StripGeneration || owner.CurrentFade <= 0.01f)
                {
                    liftedCubes[i].Alive = false;
                    continue;
                }

                c.Age += dt;
                liftedCubes[i] = c;

                if (!canDraw) continue;

                // Snappy pop-up eruption as the crater tears past, with a brief tactile overshoot
                float riseU = Mathf.Clamp01(c.Age / Mathf.Max(0.03f, c.RiseDuration));
                float riseEase = EaseOutBack(riseU, 1.15f);

                // Smooth solid sink-back into the ground during final erosion (stays crisp opaque, never ghost-fades!)
                float settle = Smoothstep(0.0f, 0.80f, owner.CurrentFade);
                if (settle <= 0.02f) continue;

                float buryDepth = c.TargetScale.y * 0.92f + c.TargetScale.x * 0.35f;
                Vector3 buriedPos = c.GroundOrigin - c.GroundNormal * buryDepth;
                Vector3 liftedPos = Vector3.LerpUnclamped(buriedPos, c.TargetPosition, riseEase);
                Vector3 drawPos = Vector3.Lerp(buriedPos, liftedPos, settle);

                Quaternion eruptedRot = Quaternion.SlerpUnclamped(c.FlatRotation, c.TargetRotation, Mathf.Clamp(riseEase, 0f, 1.08f));
                Quaternion drawRot = Quaternion.Slerp(c.FlatRotation, eruptedRot, Mathf.Lerp(0.35f, 1.0f, settle));
                Vector3 drawScale = c.TargetScale * Mathf.Lerp(0.72f, 1.0f, settle);

                cubeMpb.SetColor(BaseColorId, c.Tint);

                Graphics.DrawMesh(
                    cubeMeshes[c.Variant],
                    Matrix4x4.TRS(drawPos, drawRot, drawScale),
                    liftedCubeMaterial,
                    renderLayer,
                    activeCamera,
                    0,
                    cubeMpb,
                    ShadowCastingMode.On,
                    receiveShadows: true,
                    probeAnchor: null,
                    lightProbeUsage: LightProbeUsage.Off);
            }
        }

        private Color SampleGroundSurfaceTint(Vector3 groundPos, Transform actorTransform, float bodyScale)
        {
            // Default neutral weathered concrete/stone tone (harmonizes directly with MovementGym floor)
            Color fallback = new Color(0.66f, 0.65f, 0.63f, 1f);
            float rayUp = 1.2f * Mathf.Max(1f, bodyScale);
            int hits = Physics.RaycastNonAlloc(
                groundPos + Vector3.up * rayUp,
                Vector3.down,
                tintProbeHits,
                rayUp + 2.0f,
                ~0,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hits; i++)
            {
                Collider col = tintProbeHits[i].collider;
                if (col == null || col.isTrigger) continue;
                Transform t = col.transform;
                if (actorTransform != null && (t == actorTransform || t.IsChildOf(actorTransform))) continue;

                Renderer rend = col.GetComponent<Renderer>();
                if (rend == null || rend.sharedMaterial == null) continue;
                Material mat = rend.sharedMaterial;

                // Adapt smoothly to grass/biome floors (e.g. Island's PixelPass_GrassFloor) while avoiding pure-white textured mats
                if (mat.HasProperty(Albedo1Id))
                {
                    Color c = mat.GetColor(Albedo1Id);
                    return Color.Lerp(fallback, new Color(c.r * 0.92f, c.g * 0.90f, c.b * 0.85f, 1f), 0.72f);
                }
                if (mat.HasProperty(BaseColorId))
                {
                    Color c = mat.GetColor(BaseColorId);
                    bool nearWhite = c.r > 0.92f && c.g > 0.92f && c.b > 0.92f;
                    if (!nearWhite)
                    {
                        return Color.Lerp(fallback, c, 0.65f);
                    }
                }
                else if (mat.HasProperty(ColorId))
                {
                    Color c = mat.GetColor(ColorId);
                    bool nearWhite = c.r > 0.92f && c.g > 0.92f && c.b > 0.92f;
                    if (!nearWhite)
                    {
                        return Color.Lerp(fallback, c, 0.65f);
                    }
                }
                break;
            }
            return fallback;
        }

        private static Vector3 ResolveSegmentForward(GougeStrip s, int i)
        {
            int count = s.PointCount;
            Vector3 fwd = s.Points[i].Forward;
            if (i > 0 && i < count - 1)
            {
                Vector3 avg = s.Points[i + 1].Position - s.Points[i - 1].Position;
                avg.y = 0f;
                if (avg.sqrMagnitude > 1e-5f) fwd = avg.normalized;
            }
            else if (i == 0 && count >= 2)
            {
                Vector3 seg = s.Points[1].Position - s.Points[0].Position;
                seg.y = 0f;
                if (seg.sqrMagnitude > 1e-5f) fwd = seg.normalized;
            }
            else if (i == count - 1 && count >= 2)
            {
                Vector3 seg = s.Points[count - 1].Position - s.Points[count - 2].Position;
                seg.y = 0f;
                if (seg.sqrMagnitude > 1e-5f) fwd = seg.normalized;
            }
            return fwd.sqrMagnitude > 1e-4f ? fwd : Vector3.forward;
        }

        private static Vector3 ComputeSideAxis(Vector3 normal, Vector3 fwd)
        {
            Vector3 side = Vector3.Cross(normal, fwd);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
            return side.normalized;
        }

        private void SpawnRock(
            Vector3 groundPos,
            Vector3 groundNormal,
            Vector3 slideDir,
            float slideSpeed,
            float bodyScale,
            in HeavyGroundSkidSettings settings,
            bool isBurstChunk,
            float lateralEdgeBias)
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
            float scaleFactor = ComputeScaleFactor(bodyScale);
            float sizeMul = settings.RockSizeScale * Mathf.Lerp(0.80f, 1.25f, Mathf.InverseLerp(0.8f, 2.0f, bodyScale));
            float launchMul = settings.RockLaunchSpeed;

            Vector3 side = ComputeSideAxis(Vector3.up, slideDir);
            float sideSign = Mathf.Abs(lateralEdgeBias) > 0.01f ? Mathf.Sign(lateralEdgeBias) : (NextFloat() < 0.5f ? -1f : 1f);
            float latOffset = lateralEdgeBias + sideSign * Mathf.Lerp(-0.12f, 0.22f, NextFloat()) * scaleFactor;
            float fwdOffset = Mathf.Lerp(-0.18f, 0.42f, NextFloat()) * scaleFactor;

            float baseScale = (isBurstChunk ? Mathf.Lerp(0.16f, 0.30f, NextFloat()) : Mathf.Lerp(0.08f, 0.21f, NextFloat())) *
                              sizeMul * Mathf.Lerp(0.75f, 1.15f, speed01);

            float forwardVel = slideSpeed * Mathf.Lerp(0.32f, 0.82f, NextFloat()) + launchMul * Mathf.Lerp(0.12f, 0.48f, NextFloat());
            float lateralVel = sideSign * launchMul * Mathf.Lerp(0.32f, 0.86f, NextFloat()) * Mathf.Lerp(0.68f, 1.25f, speed01);
            float upVel = launchMul * Mathf.Lerp(0.45f, 1.12f, NextFloat()) * Mathf.Lerp(0.62f, 1.22f, speed01) * (isBurstChunk ? 1.12f : 1f);

            float shade = Mathf.Lerp(0.42f, 0.64f, NextFloat());
            Color rockTint = new Color(shade * 1.02f, shade * 1.00f, shade * 0.96f, 1f);

            rocks[idx] = new RockFragment
            {
                Alive = true,
                Variant = (totalRocksSpawned + idx) % RockMeshVariants,
                Age = 0f,
                MaxLife = Mathf.Lerp(1.55f, 2.45f, NextFloat()),
                RestTimer = 0f,
                FloorY = groundPos.y,
                BaseScale = baseScale,
                ScaleAspect = new Vector3(
                    Mathf.Lerp(0.75f, 1.35f, NextFloat()),
                    Mathf.Lerp(0.55f, 1.05f, NextFloat()),
                    Mathf.Lerp(0.75f, 1.35f, NextFloat())),
                Position = groundPos + side * latOffset + slideDir * fwdOffset + groundNormal * (baseScale * 0.48f),
                Velocity = slideDir * forwardVel + side * lateralVel + Vector3.up * upVel,
                Rotation = Quaternion.Euler(NextFloat() * 360f, NextFloat() * 360f, NextFloat() * 360f),
                AngularVelDeg = new Vector3(
                    Mathf.Lerp(-520f, 520f, NextFloat()),
                    Mathf.Lerp(-520f, 520f, NextFloat()),
                    Mathf.Lerp(-520f, 520f, NextFloat())),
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

        private void SpawnDust(Vector3 groundPos, Vector3 slideDir, float slideSpeed, float bodyScale, float lateralEdgeBias)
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

            Vector3 side = ComputeSideAxis(Vector3.up, slideDir);
            float sgn = Mathf.Abs(lateralEdgeBias) > 0.01f ? Mathf.Sign(lateralEdgeBias) : (NextFloat() < 0.5f ? -1f : 1f);
            float scaleFactor = ComputeScaleFactor(bodyScale);

            dust[idx] = new SkidDustWisp
            {
                Alive = true,
                Age = 0f,
                Life = Mathf.Lerp(0.30f, 0.46f, NextFloat()),
                Size0 = 0.38f * scaleFactor,
                Size1 = Mathf.Lerp(1.05f, 1.50f, NextFloat()) * scaleFactor,
                Seed = 1f + NextFloat() * 75f,
                BaseAlpha = Mathf.Lerp(0.24f, 0.38f, Mathf.Clamp01(slideSpeed / 14f)),
                Position = groundPos + side * lateralEdgeBias + Vector3.up * (0.16f * scaleFactor),
                Velocity = slideDir * (slideSpeed * 0.20f) + side * (sgn * 1.65f) + Vector3.up * Mathf.Lerp(0.55f, 1.20f, NextFloat())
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

                dustMpb.SetColor(HiColorId, new Color(0.80f, 0.78f, 0.74f, 1f));
                dustMpb.SetColor(LoColorId, new Color(0.46f, 0.44f, 0.41f, 1f));
                dustMpb.SetColor(RimColorId, new Color(0.90f, 0.88f, 0.84f, 1f));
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

        private static float ComputeScaleFactor(float bodyScale)
        {
            return Mathf.Lerp(0.65f, 1.85f, Mathf.InverseLerp(0.50f, 2.20f, Mathf.Clamp(bodyScale, 0.50f, 2.60f)));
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
                Shader sh = Shader.Find("Stylized/Ground Gouge");
                if (sh != null)
                {
                    gougeMaterial = new Material(sh) { name = "Runtime_HeavyGroundCrater" };
                }
            }
            if (liftedCubeMaterial == null)
            {
                Shader sh = Shader.Find("Stylized/World Toon Lit")
                    ?? Shader.Find("PixelPass/Stylized Toon Lit")
                    ?? Shader.Find("Universal Render Pipeline/Lit");
                if (sh != null)
                {
                    liftedCubeMaterial = new Material(sh) { name = "Runtime_LiftedGroundCube" };
                    liftedCubeMaterial.SetColor(BaseColorId, new Color(0.66f, 0.65f, 0.63f, 1f));
                    if (liftedCubeMaterial.HasProperty(UseVertexColorId))
                    {
                        liftedCubeMaterial.SetFloat(UseVertexColorId, 1f);
                    }
                }
            }
            if (rockMaterial == null)
            {
                Shader sh = Shader.Find("Stylized/World Toon Lit") ?? Shader.Find("Universal Render Pipeline/Lit");
                if (sh != null)
                {
                    rockMaterial = new Material(sh) { name = "Runtime_GroundSkidRockDebris" };
                    rockMaterial.SetColor(BaseColorId, new Color(0.54f, 0.52f, 0.49f, 1f));
                }
            }
            if (dustMaterial == null)
            {
                Shader sh = Shader.Find("Stylized/Impact Smoke Burst");
                if (sh != null)
                {
                    dustMaterial = new Material(sh) { name = "Runtime_GroundSkidDust" };
                }
            }
        }

        private static GougeStrip CreateStrip(int index)
        {
            Mesh m = new Mesh { name = $"HeavyGroundCraterStrip_{index}" };
            m.MarkDynamic();
            var verts = new Vector3[MaxVertsPerStrip];
            var norms = new Vector3[MaxVertsPerStrip];
            var uvs = new Vector2[MaxVertsPerStrip];
            var uv2s = new Vector2[MaxVertsPerStrip];
            var cols = new Color[MaxVertsPerStrip];
            var tris = new int[MaxIndicesPerStrip];

            for (int i = 0; i < MaxVertsPerStrip; i++)
            {
                norms[i] = Vector3.up;
            }

            m.vertices = verts;
            m.normals = norms;
            m.uv = uvs;
            m.uv2 = uv2s;
            m.colors = cols;
            m.triangles = tris;
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 40f);

            return new GougeStrip
            {
                Index = index,
                Generation = 0,
                GroundTint = new Color(0.66f, 0.65f, 0.63f, 1f),
                Mesh = m,
                Verts = verts,
                Normals = norms,
                Uvs = uvs,
                Uv2s = uv2s,
                Colors = cols,
                Tris = tris,
                Mpb = new MaterialPropertyBlock()
            };
        }

        /// <summary>
        /// Builds a crisp 24-vertex flat-shaded 3D ground cube/slab mesh with per-face normals
        /// (for PixelPass outlines &amp; 3-band toon contrast) and stratified surface/torn-side vertex colors.
        /// </summary>
        private static Mesh BuildLiftedGroundCubeMesh(int variant)
        {
            // 8 cube corners: 0..3 = bottom (-Y), 4..7 = top (+Y)
            Vector3[] c =
            {
                new(-0.5f, -0.5f, -0.5f),
                new( 0.5f, -0.5f, -0.5f),
                new( 0.5f, -0.5f,  0.5f),
                new(-0.5f, -0.5f,  0.5f),
                new(-0.5f,  0.5f, -0.5f),
                new( 0.5f,  0.5f, -0.5f),
                new( 0.5f,  0.5f,  0.5f),
                new(-0.5f,  0.5f,  0.5f),
            };

            // Subtle architectural slab variation across the 3 cube variants while keeping every face 100% planar
            if (variant == 1)
            {
                // Clean planar wedged slab top (both +X top corners sloped down together)
                c[5].y -= 0.08f;
                c[6].y -= 0.08f;
            }
            else if (variant == 2)
            {
                // Gently tapered planar root frustum where the cube tore out of the ground, crisp flat top surface
                for (int i = 0; i < 4; i++)
                {
                    c[i].x *= 0.86f;
                    c[i].z *= 0.86f;
                }
            }

            // 6 outward CW faces in Unity left-handed coords
            int[][] faceCorners =
            {
                new[] { 4, 7, 6, 5 }, // Top (+Y)    - original ground surface
                new[] { 0, 1, 2, 3 }, // Bottom (-Y) - deep subsoil underside
                new[] { 3, 2, 6, 7 }, // Front (+Z)  - torn cross-section side
                new[] { 1, 0, 4, 5 }, // Back (-Z)   - torn cross-section side
                new[] { 0, 3, 7, 4 }, // Left (-X)   - torn cross-section side
                new[] { 2, 1, 5, 6 }, // Right (+X)  - torn cross-section side
            };

            Color topColor = new Color(1.04f, 1.04f, 1.04f, 1f);
            Color sideColor = new Color(0.64f, 0.61f, 0.58f, 1f);
            Color bottomColor = new Color(0.42f, 0.40f, 0.38f, 1f);

            var verts = new Vector3[24];
            var norms = new Vector3[24];
            var uvs = new Vector2[24];
            var cols = new Color[24];
            var tris = new int[36];

            for (int f = 0; f < 6; f++)
            {
                int[] fc = faceCorners[f];
                Vector3 v0 = c[fc[0]];
                Vector3 v1 = c[fc[1]];
                Vector3 v2 = c[fc[2]];
                Vector3 v3 = c[fc[3]];
                Vector3 n = Vector3.Cross(v1 - v0, v2 - v0).normalized;

                Color faceCol = f == 0 ? topColor : (f == 1 ? bottomColor : sideColor);
                int vb = f * 4;
                verts[vb] = v0; verts[vb + 1] = v1; verts[vb + 2] = v2; verts[vb + 3] = v3;
                norms[vb] = n; norms[vb + 1] = n; norms[vb + 2] = n; norms[vb + 3] = n;
                uvs[vb] = new Vector2(0f, 0f);
                uvs[vb + 1] = new Vector2(1f, 0f);
                uvs[vb + 2] = new Vector2(1f, 1f);
                uvs[vb + 3] = new Vector2(0f, 1f);
                cols[vb] = faceCol; cols[vb + 1] = faceCol; cols[vb + 2] = faceCol; cols[vb + 3] = faceCol;

                int tb = f * 6;
                tris[tb] = vb;
                tris[tb + 1] = vb + 1;
                tris[tb + 2] = vb + 2;
                tris[tb + 3] = vb;
                tris[tb + 4] = vb + 2;
                tris[tb + 5] = vb + 3;
            }

            Mesh m = new Mesh { name = $"LiftedGroundCube_{variant}" };
            m.vertices = verts;
            m.normals = norms;
            m.uv = uvs;
            m.colors = cols;
            m.triangles = tris;
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// Generates a crisp flat-shaded faceted angular rock chunk for ballistic debris flying out of the crater.
        /// </summary>
        private static Mesh BuildChiseledRockMesh(int variant)
        {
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

            Mesh m = new Mesh { name = $"ChiseledSkidRock_{variant}" };
            m.vertices = verts;
            m.normals = norms;
            m.colors = cols;
            m.triangles = tris;
            m.RecalculateBounds();
            return m;
        }

        private static Mesh BuildUnitQuad()
        {
            Mesh m = new Mesh { name = "GroundSkidDustQuad" };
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

        private static float ValueNoise1D(float x)
        {
            float i = Mathf.Floor(x);
            float f = x - i;
            float u = f * f * (3f - 2f * f);
            float a = Hash11(i);
            float b = Hash11(i + 1f);
            return Mathf.Lerp(a, b, u);
        }

        private static float Hash11(float n)
        {
            float h = Mathf.Sin(n * 127.1f + 311.7f) * 43758.5453123f;
            return h - Mathf.Floor(h);
        }

        private static float EaseOutBack(float t, float overshoot)
        {
            float inv = t - 1f;
            float c3 = overshoot + 1f;
            return 1f + c3 * inv * inv * inv + overshoot * inv * inv;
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
