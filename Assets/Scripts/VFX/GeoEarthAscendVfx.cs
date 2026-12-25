using UnityEngine;
using UnityEngine.Rendering;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Reusable, entity-agnostic Geo-Petra-inspired Earth-Crack &amp; Earth-Ascend Seismic Wave VFX system
    /// infused with Ethereal Star's stylized lighting and molten ember fissure identity.
    ///
    /// Renders four synchronized layers with zero per-frame heap allocations:
    ///   1. Terrain-hugging Voronoi earth-crack fissures (<c>Stylized/Geo Earth Crack</c>): a progressive
    ///      traveling fissure corridor unzipping from stomp origin to target + a circular fractured crater
    ///      &amp; converging seismic telegraph ring anchored to exact <c>eruptionRadius</c>.
    ///   2. GPU-instanced 3D beveled Voronoi stone slabs (<c>Stylized/Geo Rock Lit</c>):
    ///      - Immediate origin ring erupting around the stomp foot on impact,
    ///      - Staggered arched seismic wave rows where the ground cracks and rises upward sequentially
    ///        with snappy overshoot, ridge flashes, and natural wave roll-back,
    ///      - Outward-tilting circular crater collar slabs framing the target eruption.
    ///   3. GPU-instanced jagged beveled monolith spires rising cleanly to exact <c>eruptionHeight</c>
    ///      synchronized with caller <c>spikeRise01</c>.
    ///   4. Ballistic beveled angular pebbles (perimeter telegraph pebbles + wave-crest kicks + gravity/bounce
    ///      eruption shards) and restrained warm terracotta dust puffs (<c>Stylized/Locomotion Dust</c>).
    /// </summary>
    public sealed class GeoEarthAscendVfx
    {
        public delegate bool GeoGroundSampleFunc(Vector3 worldPos, float probeScale, out Vector3 groundPoint, out Vector3 groundNormal);

        private const int MaxSlots = 2;
        private const int CorridorSegments = 14;
        private const int CorridorVertCount = (CorridorSegments + 1) * 2;
        private const int CorridorIndexCount = CorridorSegments * 6;
        private const int MaxFootSlabs = 12;
        private const int MaxWaveSlabs = 64;
        private const int MaxCraterSlabs = 16;
        private const int MaxInnerSpires = 11;
        private const int MaxTelegraphPebbles = 20;
        private const int MaxBallisticPebbles = 72;
        private const int MaxDustPuffs = 36;
        private const int MaxInstanceBatch = 128;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ShadowTintId = Shader.PropertyToID("_ShadowTint");
        private static readonly int EdgeHighlightColorId = Shader.PropertyToID("_EdgeHighlightColor");
        private static readonly int EdgeHighlightStrengthId = Shader.PropertyToID("_EdgeHighlightStrength");
        private static readonly int BaseDustColorId = Shader.PropertyToID("_BaseDustColor");
        private static readonly int EmberColorId = Shader.PropertyToID("_EmberColor");
        private static readonly int AscendFlashColorId = Shader.PropertyToID("_AscendFlashColor");
        private static readonly int AscendFlashId = Shader.PropertyToID("_AscendFlash");
        private static readonly int CrackGlowId = Shader.PropertyToID("_CrackGlow");
        private static readonly int ToneShiftId = Shader.PropertyToID("_ToneShift");

        private static readonly int CrackModeId = Shader.PropertyToID("_CrackMode");
        private static readonly int RingColorId = Shader.PropertyToID("_RingColor");
        private static readonly int RevealProgressId = Shader.PropertyToID("_RevealProgress");
        private static readonly int EmberHeatId = Shader.PropertyToID("_EmberHeat");
        private static readonly int TelegraphWeightId = Shader.PropertyToID("_TelegraphWeight");
        private static readonly int FadeId = Shader.PropertyToID("_Fade");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");

        private static readonly int DustHiColorId = Shader.PropertyToID("_HiColor");
        private static readonly int DustLoColorId = Shader.PropertyToID("_LoColor");
        private static readonly int DustAlphaId = Shader.PropertyToID("_Alpha");
        private static readonly int DustClipId = Shader.PropertyToID("_Clip");
        private static readonly int DustEffectTimeId = Shader.PropertyToID("_EffectTime");
        private static readonly int DustStyleId = Shader.PropertyToID("_Style");

        private struct SlabSeed
        {
            public Vector3 GroundPos;
            public Quaternion GroundAlign;
            public Vector3 ForwardDir;
            public Vector3 OutwardDir;
            public float YawDeg;
            public float BaseTiltDeg;
            public float PeakTiltDeg;
            public float WidthScale;
            public float DepthScale;
            public float PeakHeight;
            public float TriggerNorm01;
            public float ToneShift;
            public int MeshVariant;
            public int RowIndex;
            public bool BurstFired;
        }

        private struct SpireSeed
        {
            public Vector3 GroundPos;
            public Quaternion BaseRot;
            public float RadiusScale;
            public float HeightFrac;
            public float OutwardLeanDeg;
            public float StaggerDelay;
            public float ToneShift;
            public int MeshVariant;
        }

        private struct TelegraphPebbleSeed
        {
            public Vector3 GroundPos;
            public float BaseScale;
            public float RevealNorm01;
            public float HoverHeight;
            public float SpinPhase;
            public float ToneShift;
            public int MeshVariant;
        }

        private struct BallisticPebble
        {
            public bool Active;
            public Vector3 Pos;
            public Vector3 Vel;
            public Quaternion Rot;
            public Vector3 AngularVelDeg;
            public float Scale;
            public float Age;
            public float Life;
            public float GroundY;
            public float ToneShift;
            public int MeshVariant;
        }

        private struct DustPuff
        {
            public bool Active;
            public Vector3 Pos;
            public Vector3 Vel;
            public float Age;
            public float Life;
            public float StartScale;
            public float EndScale;
            public float MaxAlpha;
            public float Seed;
            public float SpinDeg;
        }

        private sealed class AscendSlot
        {
            public bool Active;
            public float ElapsedSec;
            public float TravelDuration;
            public float EruptionRadius;
            public float EruptionHeight;
            public float ExternalSpikeRise01;
            public float ExternalSink01;
            public bool ExternalClockDriven;
            public bool EruptionFired;
            public float PostImpactAge;
            public float SeedValue;

            public Vector3 OriginPos;
            public Vector3 TargetPos;
            public Vector3 TargetNormal;
            public Vector3 TravelDir;
            public float CorridorLength;
            public GeoGroundSampleFunc GroundSampler;

            public readonly Mesh CorridorMesh;
            public readonly Vector3[] CorridorVerts = new Vector3[CorridorVertCount];
            public readonly Vector2[] CorridorUvs = new Vector2[CorridorVertCount];

            public int FootSlabCount;
            public readonly SlabSeed[] FootSlabs = new SlabSeed[MaxFootSlabs];

            public int WaveRowCount;
            public int WaveSlabCount;
            public readonly SlabSeed[] WaveSlabs = new SlabSeed[MaxWaveSlabs];

            public int CraterSlabCount;
            public readonly SlabSeed[] CraterSlabs = new SlabSeed[MaxCraterSlabs];

            public int InnerSpireCount;
            public readonly SpireSeed[] InnerSpires = new SpireSeed[MaxInnerSpires];

            public int TelegraphPebbleCount;
            public readonly TelegraphPebbleSeed[] TelegraphPebbles = new TelegraphPebbleSeed[MaxTelegraphPebbles];

            public readonly BallisticPebble[] BallisticPebbles = new BallisticPebble[MaxBallisticPebbles];
            public readonly DustPuff[] DustPuffs = new DustPuff[MaxDustPuffs];
            public int NextPebbleCursor;
            public int NextDustCursor;

            public AscendSlot(int slotIndex)
            {
                CorridorMesh = new Mesh { name = $"GeoEarthCrack_Corridor_{slotIndex}" };
                CorridorMesh.MarkDynamic();
                int[] tris = new int[CorridorIndexCount];
                for (int i = 0; i < CorridorSegments; i++)
                {
                    int v = i * 2;
                    int t = i * 6;
                    tris[t + 0] = v + 0;
                    tris[t + 1] = v + 2;
                    tris[t + 2] = v + 1;
                    tris[t + 3] = v + 1;
                    tris[t + 4] = v + 2;
                    tris[t + 5] = v + 3;
                }
                CorridorMesh.vertices = CorridorVerts;
                CorridorMesh.uv = CorridorUvs;
                CorridorMesh.triangles = tris;
            }

            public void Clear()
            {
                Active = false;
                ExternalClockDriven = false;
                EruptionFired = false;
                FootSlabCount = 0;
                WaveRowCount = 0;
                WaveSlabCount = 0;
                CraterSlabCount = 0;
                InnerSpireCount = 0;
                TelegraphPebbleCount = 0;
                for (int i = 0; i < BallisticPebbles.Length; i++) BallisticPebbles[i].Active = false;
                for (int i = 0; i < DustPuffs.Length; i++) DustPuffs[i].Active = false;
            }
        }

        private readonly GeoRockMeshKit meshKit;
        private readonly AscendSlot[] slots = new AscendSlot[MaxSlots];
        private int activeWriteSlot;
        private int currentPrimarySlot = -1;
        private uint rngState = 0x91E10DA5u;
        private bool disposed;

        private Material rockMaterial;
        private Material crackMaterial;
        private Material dustMaterial;

        private readonly MaterialPropertyBlock crackCorridorBlock = new();
        private readonly MaterialPropertyBlock crackCraterBlock = new();
        private readonly MaterialPropertyBlock dustBlock = new();

        // Pre-allocated GPU instancing buffers per mesh variant (zero GC!)
        private readonly Matrix4x4[][] slabMatrices = new Matrix4x4[GeoRockMeshKit.SlabVariantCount][];
        private readonly float[][] slabFlashes = new float[GeoRockMeshKit.SlabVariantCount][];
        private readonly float[][] slabCracks = new float[GeoRockMeshKit.SlabVariantCount][];
        private readonly float[][] slabTones = new float[GeoRockMeshKit.SlabVariantCount][];
        private readonly int[] slabCounts = new int[GeoRockMeshKit.SlabVariantCount];
        private readonly MaterialPropertyBlock[] slabBlocks = new MaterialPropertyBlock[GeoRockMeshKit.SlabVariantCount];

        private readonly Matrix4x4[][] spireMatrices = new Matrix4x4[GeoRockMeshKit.SpireVariantCount][];
        private readonly float[][] spireFlashes = new float[GeoRockMeshKit.SpireVariantCount][];
        private readonly float[][] spireCracks = new float[GeoRockMeshKit.SpireVariantCount][];
        private readonly float[][] spireTones = new float[GeoRockMeshKit.SpireVariantCount][];
        private readonly int[] spireCounts = new int[GeoRockMeshKit.SpireVariantCount];
        private readonly MaterialPropertyBlock[] spireBlocks = new MaterialPropertyBlock[GeoRockMeshKit.SpireVariantCount];

        private readonly Matrix4x4[][] pebbleMatrices = new Matrix4x4[GeoRockMeshKit.PebbleVariantCount][];
        private readonly float[][] pebbleFlashes = new float[GeoRockMeshKit.PebbleVariantCount][];
        private readonly float[][] pebbleCracks = new float[GeoRockMeshKit.PebbleVariantCount][];
        private readonly float[][] pebbleTones = new float[GeoRockMeshKit.PebbleVariantCount][];
        private readonly int[] pebbleCounts = new int[GeoRockMeshKit.PebbleVariantCount];
        private readonly MaterialPropertyBlock[] pebbleBlocks = new MaterialPropertyBlock[GeoRockMeshKit.PebbleVariantCount];

        // Deterministic telemetry for diagnostics & EditMode verification
        public bool HasActiveEffects => slots[0].Active || slots[1].Active;
        public int TotalTriggers { get; private set; }
        public int ActiveWaveSlabCount { get; private set; }
        public int ActiveFootSlabCount { get; private set; }
        public int ActiveCraterSlabCount { get; private set; }
        public int ActiveAscendSpireCount { get; private set; }
        public int ActivePebbleCount { get; private set; }
        public int ActiveDustCount { get; private set; }
        public float MaxWaveSlabElevation { get; private set; }
        public float MaxSpireElevation { get; private set; }
        public bool HasActiveGroundCracks { get; private set; }
        public GeoRockMeshKit MeshKit => meshKit;

        public GeoEarthAscendVfx()
        {
            meshKit = new GeoRockMeshKit();
            for (int i = 0; i < MaxSlots; i++) slots[i] = new AscendSlot(i);
            InitInstancingPool(slabMatrices, slabFlashes, slabCracks, slabTones, slabBlocks);
            InitInstancingPool(spireMatrices, spireFlashes, spireCracks, spireTones, spireBlocks);
            InitInstancingPool(pebbleMatrices, pebbleFlashes, pebbleCracks, pebbleTones, pebbleBlocks);
        }

        private static void InitInstancingPool(
            Matrix4x4[][] mats, float[][] flashes, float[][] cracks, float[][] tones, MaterialPropertyBlock[] blocks)
        {
            for (int i = 0; i < mats.Length; i++)
            {
                mats[i] = new Matrix4x4[MaxInstanceBatch];
                flashes[i] = new float[MaxInstanceBatch];
                cracks[i] = new float[MaxInstanceBatch];
                tones[i] = new float[MaxInstanceBatch];
                blocks[i] = new MaterialPropertyBlock();
            }
        }

        /// <summary>
        /// Triggers a new terrain-conforming Earth-Crack &amp; Earth-Ascend seismic wave from <paramref name="originPos"/>
        /// to <paramref name="targetCentre"/>. Previously active slots continue fading cleanly without hard pop-out.
        /// </summary>
        public void TriggerEarthAscend(
            Vector3 originPos,
            Vector3 targetCentre,
            Vector3 targetNormal,
            float eruptionRadius,
            float eruptionHeight,
            float travelDuration,
            GeoGroundSampleFunc groundSampler,
            in GeoEarthAscendSettings settings)
        {
            if (disposed || !settings.Enabled) return;

            // Detach any previously externally-driven slot so it finishes fading on its own clock
            if (currentPrimarySlot >= 0 && currentPrimarySlot < MaxSlots && slots[currentPrimarySlot].Active)
            {
                slots[currentPrimarySlot].ExternalClockDriven = false;
            }

            int idx = activeWriteSlot;
            activeWriteSlot = (activeWriteSlot + 1) % MaxSlots;
            currentPrimarySlot = idx;

            AscendSlot s = slots[idx];
            s.Clear();
            s.Active = true;
            s.ElapsedSec = 0f;
            s.TravelDuration = Mathf.Max(0.18f, travelDuration);
            s.EruptionRadius = Mathf.Max(0.55f, eruptionRadius);
            s.EruptionHeight = Mathf.Max(0.75f, eruptionHeight);
            s.ExternalSpikeRise01 = 0f;
            s.ExternalSink01 = 1f;
            s.ExternalClockDriven = true;
            s.EruptionFired = false;
            s.PostImpactAge = 0f;
            s.SeedValue = 1.7f + NextFloat01() * 37.0f;
            s.GroundSampler = groundSampler;

            s.OriginPos = SamplePoint(originPos, groundSampler, out Vector3 originNormal);
            s.TargetPos = SamplePoint(targetCentre, groundSampler, out Vector3 sampledTargetNormal);
            s.TargetNormal = targetNormal.sqrMagnitude > 0.1f ? targetNormal.normalized : sampledTargetNormal;

            Vector3 flatDelta = s.TargetPos - s.OriginPos;
            flatDelta.y = 0f;
            s.CorridorLength = flatDelta.magnitude;
            s.TravelDir = s.CorridorLength > 0.05f ? flatDelta / s.CorridorLength : Vector3.forward;

            TotalTriggers++;

            BuildCorridorMesh(s, in settings);
            PopulateFootRingSlabs(s, originNormal, in settings);
            PopulateSeismicWaveSlabs(s, in settings);
            PopulateCraterCollarSlabs(s, in settings);
            PopulateInnerAscendSpires(s, in settings);
            PopulateTelegraphPebbles(s, in settings);

            // Immediate stomp foot-impact pebble pop & warm ground dust ring
            SpawnBurstPebbles(s, s.OriginPos, s.TravelDir, count: 9, radius: 0.45f, upMin: 2.2f, upMax: 4.8f, outMin: 1.4f, outMax: 3.6f, scaleMin: 0.10f, scaleMax: 0.22f);
            SpawnDustRing(s, s.OriginPos, count: 4, radius: 0.55f, startScale: 0.75f, endScale: 1.95f, life: 0.52f, alpha: settings.DustOpacity * 0.85f);
        }

        /// <summary>
        /// Feeds the authoritative combat clock (<paramref name="elapsedSinceStomp"/>, <paramref name="spikeRise01"/>,
        /// <paramref name="sink01"/>) into the currently active stomp slot so the visual eruption matches the combat hitbox 1:1.
        /// </summary>
        public void SyncPrimaryCombatClock(float elapsedSinceStomp, float spikeRise01, float sink01)
        {
            if (currentPrimarySlot < 0 || currentPrimarySlot >= MaxSlots) return;
            AscendSlot s = slots[currentPrimarySlot];
            if (!s.Active || !s.ExternalClockDriven) return;

            s.ElapsedSec = Mathf.Max(0f, elapsedSinceStomp);
            s.ExternalSpikeRise01 = Mathf.Clamp01(spikeRise01);
            s.ExternalSink01 = Mathf.Clamp01(sink01);
            s.PostImpactAge = Mathf.Max(0f, s.ElapsedSec - s.TravelDuration);
        }

        /// <summary>Releases external clock lock so the active slot finishes fading smoothly on its own timer.</summary>
        public void ReleasePrimaryToAutonomousFade()
        {
            if (currentPrimarySlot < 0 || currentPrimarySlot >= MaxSlots) return;
            slots[currentPrimarySlot].ExternalClockDriven = false;
        }

        /// <summary>
        /// Steps all active wave slots, ballistic pebbles, and dust puffs, and renders via GPU instancing.
        /// Safe to call in both Play Mode and headless EditMode unit tests.
        /// </summary>
        public void StepAndRender(
            float dt,
            in GeoEarthAscendSettings settings,
            Camera activeCam,
            int layer = 0)
        {
            if (disposed) return;

            ResetFrameCounters();
            if (!HasActiveEffects) return;

            EnsureMaterials(in settings);
            UpdateSharedRockMaterialProps(in settings);

            for (int i = 0; i < MaxSlots; i++)
            {
                AscendSlot s = slots[i];
                if (!s.Active) continue;
                StepSlot(s, dt, in settings);
            }

            if (activeCam == null && !Application.isPlaying) return;

            RenderInstancedRocks(layer);
            RenderGroundCracks(in settings, layer);
            RenderDustPuffs(in settings, activeCam, layer);
        }

        public void ClearAll()
        {
            for (int i = 0; i < MaxSlots; i++) slots[i].Clear();
            currentPrimarySlot = -1;
            ResetFrameCounters();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ClearAll();
            for (int i = 0; i < MaxSlots; i++)
            {
                if (slots[i]?.CorridorMesh != null)
                {
                    if (Application.isPlaying) Object.Destroy(slots[i].CorridorMesh);
                    else Object.DestroyImmediate(slots[i].CorridorMesh);
                }
            }
            meshKit.Dispose();
            SafeDestroyMat(ref rockMaterial);
            SafeDestroyMat(ref crackMaterial);
            SafeDestroyMat(ref dustMaterial);
        }

        private static void SafeDestroyMat(ref Material mat)
        {
            if (mat == null) return;
            if (Application.isPlaying) Object.Destroy(mat);
            else Object.DestroyImmediate(mat);
            mat = null;
        }

        private void ResetFrameCounters()
        {
            ActiveWaveSlabCount = 0;
            ActiveFootSlabCount = 0;
            ActiveCraterSlabCount = 0;
            ActiveAscendSpireCount = 0;
            ActivePebbleCount = 0;
            ActiveDustCount = 0;
            MaxWaveSlabElevation = 0f;
            MaxSpireElevation = 0f;
            HasActiveGroundCracks = false;

            for (int i = 0; i < slabCounts.Length; i++) slabCounts[i] = 0;
            for (int i = 0; i < spireCounts.Length; i++) spireCounts[i] = 0;
            for (int i = 0; i < pebbleCounts.Length; i++) pebbleCounts[i] = 0;
        }

        private void StepSlot(AscendSlot s, float dt, in GeoEarthAscendSettings settings)
        {
            if (!s.ExternalClockDriven)
            {
                s.ElapsedSec += dt;
                s.PostImpactAge = Mathf.Max(0f, s.ElapsedSec - s.TravelDuration);
                float autoRiseRem = 1f - Mathf.InverseLerp(s.TravelDuration, s.TravelDuration + 0.09f, s.ElapsedSec);
                s.ExternalSpikeRise01 = s.ElapsedSec >= s.TravelDuration ? (1f - autoRiseRem * autoRiseRem * autoRiseRem) : 0f;
                s.ExternalSink01 = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.26f, 0.68f, s.PostImpactAge));
            }

            float travel = Mathf.Clamp01(s.ElapsedSec / Mathf.Max(0.05f, s.TravelDuration));
            float age = s.PostImpactAge;
            float sink = s.ExternalSink01;
            float crackFade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(settings.CrackLingerSec, settings.CrackLingerSec + settings.CrackFadeSec, age));

            // Fire target eruption pebble burst & restrained terracotta dust collar once at exact Impact!
            if (!s.EruptionFired && s.ElapsedSec >= s.TravelDuration)
            {
                s.EruptionFired = true;
                SpawnBurstPebbles(
                    s,
                    s.TargetPos,
                    s.TravelDir,
                    count: settings.EruptionPebbleBurstCount,
                    radius: s.EruptionRadius * 0.78f,
                    upMin: 3.4f,
                    upMax: 8.6f,
                    outMin: 1.8f,
                    outMax: 5.8f,
                    scaleMin: 0.11f,
                    scaleMax: 0.30f);

                SpawnDustRing(
                    s,
                    s.TargetPos,
                    count: 8,
                    radius: s.EruptionRadius * 0.82f,
                    startScale: s.EruptionRadius * 0.65f,
                    endScale: s.EruptionRadius * 1.65f,
                    life: 0.68f,
                    alpha: settings.DustOpacity);
            }

            if (crackFade > 0.01f) HasActiveGroundCracks = true;

            // 1. Stomp foot origin Voronoi slabs (erupt immediately on foot plant, settle cleanly with crackFade)
            float footRise = OvershootEaseOut(Mathf.Clamp01(s.ElapsedSec / 0.10f), 1.15f);
            float footSink = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.18f, 0.68f, age));
            float footFlash = Mathf.Clamp01(1f - s.ElapsedSec / settings.EmberFlashDuration);
            float footCrackHeat = Mathf.Clamp01(1.35f - s.ElapsedSec / (settings.EmberFlashDuration * 2.2f));
            for (int i = 0; i < s.FootSlabCount; i++)
            {
                ref SlabSeed slab = ref s.FootSlabs[i];
                float h = slab.PeakHeight * footRise * footSink;
                if (h <= 0.015f) continue;

                float tilt = Mathf.Lerp(slab.BaseTiltDeg, slab.PeakTiltDeg, Mathf.Clamp01(footRise));
                Vector3 pos = slab.GroundPos + Vector3.up * (-0.06f * (1f - footSink));
                Quaternion rot = BuildTiltedSlabRotation(slab.GroundAlign, slab.OutwardDir, tilt, slab.YawDeg);
                PushInstance(
                    slabMatrices, slabFlashes, slabCracks, slabTones, slabCounts,
                    slab.MeshVariant,
                    Matrix4x4.TRS(pos, rot, new Vector3(slab.WidthScale, h, slab.DepthScale)),
                    footFlash, footCrackHeat, slab.ToneShift);
                ActiveFootSlabCount++;
            }

            // 2. Traveling Seismic Earth-Ascend Wave rows ("the ground goes up for every earth ascend"!)
            for (int i = 0; i < s.WaveSlabCount; i++)
            {
                ref SlabSeed slab = ref s.WaveSlabs[i];
                float rowStart = slab.TriggerNorm01 * s.TravelDuration;
                float sinceRow = s.ElapsedSec - rowStart;
                if (sinceRow <= 0f) continue;

                // Snappy upward crack & rise with Geo Petra crest overshoot, then partial roll-down behind the wave
                float riseT = Mathf.Clamp01(sinceRow / 0.11f);
                float riseCurve = OvershootEaseOut(riseT, settings.WaveOvershoot);

                // Kick crest pebbles & warm low dust right as each ascending row surges past peak
                if (!slab.BurstFired && riseT >= 0.45f)
                {
                    slab.BurstFired = true;
                    if ((i % 2) == 0)
                    {
                        SpawnBurstPebbles(s, slab.GroundPos + Vector3.up * (slab.PeakHeight * 0.55f), s.TravelDir,
                            count: 2, radius: 0.24f, upMin: 2.0f, upMax: 4.4f, outMin: 0.8f, outMax: 2.6f, scaleMin: 0.08f, scaleMax: 0.18f);
                    }
                    if ((i % 3) == 1)
                    {
                        SpawnSingleDust(s, slab.GroundPos + Vector3.up * 0.16f, s.TravelDir * 0.8f + Vector3.up * 0.45f,
                            startScale: 0.55f, endScale: 1.45f, life: 0.48f, alpha: settings.DustOpacity * 0.72f);
                    }
                }

                float rollBack = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.14f, 0.36f, sinceRow));
                float waveProfile = Mathf.Lerp(riseCurve, settings.WaveSubsideFloor, rollBack * 0.85f);
                float rowSink = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.16f + slab.TriggerNorm01 * 0.14f, 0.62f + slab.TriggerNorm01 * 0.12f, age));
                float h = slab.PeakHeight * waveProfile * rowSink;
                if (h <= 0.015f) continue;

                float tilt = Mathf.Lerp(slab.BaseTiltDeg, slab.PeakTiltDeg, Mathf.Clamp01(riseT)) * Mathf.Lerp(1f, 0.72f, rollBack);
                // Subtle seismic rumble while sinking back into cracked earth
                float sinkRumble = (rowSink < 0.95f && rowSink > 0.05f) ? Mathf.Sin(s.ElapsedSec * 48f + i * 2.1f) * 0.018f : 0f;
                Vector3 pos = slab.GroundPos + new Vector3(sinkRumble, -0.05f * (1f - rowSink), -sinkRumble);
                Quaternion rot = BuildTiltedSlabRotation(slab.GroundAlign, slab.OutwardDir, tilt, slab.YawDeg);

                float flash = Mathf.Clamp01(1f - sinceRow / settings.EmberFlashDuration);
                float crackHeat = Mathf.Clamp01(1.30f - sinceRow / (settings.EmberFlashDuration * 2.4f)) * rowSink;

                PushInstance(
                    slabMatrices, slabFlashes, slabCracks, slabTones, slabCounts,
                    slab.MeshVariant,
                    Matrix4x4.TRS(pos, rot, new Vector3(slab.WidthScale, h, slab.DepthScale)),
                    flash, crackHeat, slab.ToneShift);

                ActiveWaveSlabCount++;
                if (h > MaxWaveSlabElevation) MaxWaveSlabElevation = h;
            }

            // 3. Target Crater Collar Voronoi Slabs (slight fracture pre-heave during telegraph -> violent outward tilt on Impact!)
            float impactFlash = s.EruptionFired ? Mathf.Clamp01(1f - age / settings.EmberFlashDuration) : 0f;
            float impactEmberHeat = s.EruptionFired
                ? Mathf.Clamp01(1.45f - age / (settings.EmberFlashDuration * 2.6f)) * sink
                : Mathf.SmoothStep(0.35f, 1.0f, travel) * 0.85f;
            float collarPreHeave = Mathf.SmoothStep(0.45f, 1.0f, travel) * 0.22f;
            float collarBurst = s.EruptionFired ? OvershootEaseOut(s.ExternalSpikeRise01, 1.18f) : 0f;
            float collarLift = Mathf.Max(collarPreHeave, collarBurst) * sink;

            if (collarLift > 0.015f)
            {
                for (int i = 0; i < s.CraterSlabCount; i++)
                {
                    ref SlabSeed slab = ref s.CraterSlabs[i];
                    float h = slab.PeakHeight * collarLift;
                    float tilt = Mathf.Lerp(slab.BaseTiltDeg, slab.PeakTiltDeg, Mathf.Clamp01(collarBurst));
                    float rumble = (sink < 0.95f && sink > 0.05f) ? Mathf.Sin(s.ElapsedSec * 52f + i * 1.7f) * 0.022f : 0f;
                    Vector3 pos = slab.GroundPos + new Vector3(rumble, -0.08f * (1f - sink), rumble);
                    Quaternion rot = BuildTiltedSlabRotation(slab.GroundAlign, slab.OutwardDir, tilt, slab.YawDeg);

                    PushInstance(
                        slabMatrices, slabFlashes, slabCracks, slabTones, slabCounts,
                        slab.MeshVariant,
                        Matrix4x4.TRS(pos, rot, new Vector3(slab.WidthScale, h, slab.DepthScale)),
                        impactFlash, impactEmberHeat, slab.ToneShift);
                    ActiveCraterSlabCount++;
                }
            }

            // 4. Inner Ascending Faceted Earth Monoliths / Spires (synchronized 1:1 with strike.SpikeRise & strike.Height!)
            float spireBaseLift = s.EruptionFired
                ? Mathf.Lerp(0.14f, 1.0f, s.ExternalSpikeRise01) * sink
                : Mathf.SmoothStep(0.55f, 1.0f, travel) * 0.14f;

            if (spireBaseLift > 0.015f)
            {
                for (int i = 0; i < s.InnerSpireCount; i++)
                {
                    ref SpireSeed sp = ref s.InnerSpires[i];
                    float staggeredRise = s.EruptionFired
                        ? Mathf.Clamp01((s.ExternalSpikeRise01 - sp.StaggerDelay) / Mathf.Max(0.25f, 1f - sp.StaggerDelay))
                        : 0f;
                    float lift = s.EruptionFired
                        ? Mathf.Lerp(0.14f, 1.0f, OvershootEaseOut(staggeredRise, 1.08f)) * sink
                        : spireBaseLift;
                    float h = s.EruptionHeight * sp.HeightFrac * lift;
                    if (h <= 0.02f) continue;

                    float rumble = (sink < 0.94f && sink > 0.05f) ? Mathf.Sin(s.ElapsedSec * 46f + i * 3.1f) * 0.024f : 0f;
                    Vector3 pos = sp.GroundPos + new Vector3(rumble, -0.10f * (1f - sink), -rumble);
                    float widthSc = s.EruptionRadius * sp.RadiusScale;

                    PushInstance(
                        spireMatrices, spireFlashes, spireCracks, spireTones, spireCounts,
                        sp.MeshVariant,
                        Matrix4x4.TRS(pos, sp.BaseRot, new Vector3(widthSc, h, widthSc)),
                        impactFlash * 1.15f, impactEmberHeat * 1.10f, sp.ToneShift);

                    ActiveAscendSpireCount++;
                    if (h > MaxSpireElevation) MaxSpireElevation = h;
                }
            }

            // 5. Perimeter Telegraph Pebbles (Predator's Maw / Cataclysm rising rumble pebbles around target circle)
            if (!s.EruptionFired || age < 0.18f)
            {
                float fadeOutTelegraph = s.EruptionFired ? Mathf.Clamp01(1f - age / 0.18f) : 1f;
                for (int i = 0; i < s.TelegraphPebbleCount; i++)
                {
                    ref TelegraphPebbleSeed tp = ref s.TelegraphPebbles[i];
                    float pProg = Mathf.Clamp01((travel - tp.RevealNorm01) / 0.25f);
                    if (pProg <= 0.01f) continue;

                    float tremble = Mathf.Sin(s.ElapsedSec * 28f + tp.SpinPhase) * 0.028f;
                    float hoverY = tp.HoverHeight * Mathf.SmoothStep(0f, 1f, pProg) + tremble;
                    float sc = tp.BaseScale * Mathf.SmoothStep(0f, 1f, pProg * 1.6f) * fadeOutTelegraph;
                    if (sc <= 0.01f) continue;

                    Quaternion rot = Quaternion.Euler(
                        s.ElapsedSec * 65f + tp.SpinPhase * 40f,
                        tp.SpinPhase * 90f,
                        s.ElapsedSec * 45f);

                    PushInstance(
                        pebbleMatrices, pebbleFlashes, pebbleCracks, pebbleTones, pebbleCounts,
                        tp.MeshVariant,
                        Matrix4x4.TRS(tp.GroundPos + Vector3.up * hoverY, rot, Vector3.one * sc),
                        0.30f * pProg, 0.55f * pProg, tp.ToneShift);
                    ActivePebbleCount++;
                }
            }

            // 6. Ballistic Spinning Beveled Pebbles (gravity + real terrain bounce + clean shrink)
            bool anyBallisticAlive = false;
            for (int i = 0; i < s.BallisticPebbles.Length; i++)
            {
                ref BallisticPebble pb = ref s.BallisticPebbles[i];
                if (!pb.Active) continue;

                pb.Age += dt;
                if (pb.Age >= pb.Life)
                {
                    pb.Active = false;
                    continue;
                }

                anyBallisticAlive = true;
                pb.Vel.y -= 17.5f * dt;
                pb.Pos += pb.Vel * dt;

                if (pb.Pos.y < pb.GroundY + pb.Scale * 0.28f)
                {
                    pb.Pos.y = pb.GroundY + pb.Scale * 0.28f;
                    if (pb.Vel.y < -0.9f)
                    {
                        pb.Vel.y = -pb.Vel.y * 0.32f;
                        pb.Vel.x *= 0.62f;
                        pb.Vel.z *= 0.62f;
                        pb.AngularVelDeg *= 0.55f;
                    }
                    else
                    {
                        pb.Vel.y = 0f;
                        pb.Vel.x *= Mathf.Exp(-7f * dt);
                        pb.Vel.z *= Mathf.Exp(-7f * dt);
                        pb.AngularVelDeg *= Mathf.Exp(-6f * dt);
                    }
                }

                pb.Rot = Quaternion.Euler(pb.AngularVelDeg * dt) * pb.Rot;
                float t = pb.Age / pb.Life;
                float sc = pb.Scale * (1f - Mathf.SmoothStep(0.68f, 1.0f, t));
                if (sc <= 0.008f) continue;

                float flash = Mathf.Clamp01(1f - pb.Age / 0.14f) * 0.65f;
                PushInstance(
                    pebbleMatrices, pebbleFlashes, pebbleCracks, pebbleTones, pebbleCounts,
                    pb.MeshVariant,
                    Matrix4x4.TRS(pb.Pos, pb.Rot, Vector3.one * sc),
                    flash, flash * 0.5f, pb.ToneShift);
                ActivePebbleCount++;
            }

            // 7. Restrained Warm Terracotta Dust Puffs
            bool anyDustAlive = false;
            for (int i = 0; i < s.DustPuffs.Length; i++)
            {
                ref DustPuff dp = ref s.DustPuffs[i];
                if (!dp.Active) continue;
                dp.Age += dt;
                if (dp.Age >= dp.Life)
                {
                    dp.Active = false;
                    continue;
                }
                anyDustAlive = true;
                dp.Pos += dp.Vel * dt;
                dp.Vel *= Mathf.Exp(-3.2f * dt);
                ActiveDustCount++;
            }

            // Deactivate slot cleanly once ground cracks, rocks, pebbles, and dust have all settled
            if (!s.ExternalClockDriven && sink <= 0.001f && crackFade <= 0.001f && !anyBallisticAlive && !anyDustAlive)
            {
                s.Clear();
            }
        }

        private void BuildCorridorMesh(AscendSlot s, in GeoEarthAscendSettings settings)
        {
            Vector3 right = Vector3.Cross(Vector3.up, s.TravelDir);
            if (right.sqrMagnitude < 1e-4f) right = Vector3.right;
            right.Normalize();

            Vector3 startPos = s.OriginPos - s.TravelDir * 0.35f;
            Vector3 endPos = s.TargetPos + s.TravelDir * (s.EruptionRadius * 0.25f);

            for (int i = 0; i <= CorridorSegments; i++)
            {
                float u = i / (float)CorridorSegments;
                Vector3 spine = Vector3.Lerp(startPos, endPos, u);
                float halfW = Mathf.Lerp(settings.WaveWidthStart, settings.WaveWidthEnd, Mathf.Pow(u, 0.78f)) * 0.66f;

                Vector3 leftPt = SamplePoint(spine - right * halfW, s.GroundSampler, out Vector3 leftN) + leftN * 0.032f;
                Vector3 rightPt = SamplePoint(spine + right * halfW, s.GroundSampler, out Vector3 rightN) + rightN * 0.032f;

                // Keep corridor smoothly lifted off flat terrain without snapping sharply on tiny steps
                s.CorridorVerts[i * 2 + 0] = leftPt;
                s.CorridorVerts[i * 2 + 1] = rightPt;
                s.CorridorUvs[i * 2 + 0] = new Vector2(u, 0f);
                s.CorridorUvs[i * 2 + 1] = new Vector2(u, 1f);
            }

            s.CorridorMesh.vertices = s.CorridorVerts;
            s.CorridorMesh.uv = s.CorridorUvs;
            s.CorridorMesh.RecalculateNormals();
            s.CorridorMesh.RecalculateBounds();
        }

        private void PopulateFootRingSlabs(AscendSlot s, Vector3 originNormal, in GeoEarthAscendSettings settings)
        {
            int count = Mathf.Min(settings.FootRingSlabCount, MaxFootSlabs);
            s.FootSlabCount = count;
            float baseRadius = 0.62f;

            for (int i = 0; i < count; i++)
            {
                float angle = (i / (float)count) * Mathf.PI * 2f + (NextFloat01() - 0.5f) * 0.26f;
                Vector3 radial = new(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                float r = baseRadius * Mathf.Lerp(0.82f, 1.24f, NextFloat01());
                Vector3 groundPos = SamplePoint(s.OriginPos + radial * r, s.GroundSampler, out Vector3 n);

                s.FootSlabs[i] = new SlabSeed
                {
                    GroundPos = groundPos,
                    GroundAlign = Quaternion.FromToRotation(Vector3.up, n.sqrMagnitude > 0.1f ? n : originNormal),
                    ForwardDir = radial,
                    OutwardDir = radial,
                    YawDeg = NextFloat01() * 360f,
                    BaseTiltDeg = 14f,
                    PeakTiltDeg = Mathf.Lerp(32f, 52f, NextFloat01()),
                    WidthScale = Mathf.Lerp(0.36f, 0.58f, NextFloat01()) * settings.WaveSlabScale,
                    DepthScale = Mathf.Lerp(0.32f, 0.52f, NextFloat01()) * settings.WaveSlabScale,
                    PeakHeight = Mathf.Lerp(0.34f, 0.60f, NextFloat01()),
                    TriggerNorm01 = 0f,
                    ToneShift = (NextFloat01() - 0.5f) * 0.14f,
                    MeshVariant = (int)(NextFloat01() * GeoRockMeshKit.SlabVariantCount) % GeoRockMeshKit.SlabVariantCount,
                    RowIndex = 0,
                    BurstFired = true
                };
            }
        }

        private void PopulateSeismicWaveSlabs(AscendSlot s, in GeoEarthAscendSettings settings)
        {
            Vector3 right = Vector3.Cross(Vector3.up, s.TravelDir);
            if (right.sqrMagnitude < 1e-4f) right = Vector3.right;
            right.Normalize();

            int rows = settings.WaveRowCount;
            s.WaveRowCount = rows;
            int write = 0;

            float startAlong = Mathf.Min(0.45f, s.CorridorLength * 0.16f);
            float endAlong = Mathf.Max(startAlong + 0.35f, s.CorridorLength - s.EruptionRadius * 0.28f);
            float pathSpan = Mathf.Max(0.35f, endAlong - startAlong);
            float maxAlong = s.CorridorLength + s.EruptionRadius * 0.12f;

            for (int r = 0; r < rows && write < MaxWaveSlabs; r++)
            {
                float rowFrac = rows > 1 ? (r + 0.55f) / (rows + 0.35f) : 0.5f;
                float rowWidth = Mathf.Lerp(settings.WaveWidthStart, settings.WaveWidthEnd, Mathf.Pow(rowFrac, 0.80f));
                int slabsInRow = Mathf.Clamp(
                    Mathf.RoundToInt(Mathf.Lerp(Mathf.Max(3, settings.SlabsPerWaveRow - 2), settings.SlabsPerWaveRow + 1, rowFrac)),
                    3, 8);

                for (int c = 0; c < slabsInRow && write < MaxWaveSlabs; c++)
                {
                    float lateralNorm = slabsInRow > 1 ? (c / (float)(slabsInRow - 1)) * 2f - 1f : 0f; // -1 .. +1
                    float absLat = Mathf.Abs(lateralNorm);

                    // Curved crescent arch bulging forward in the center (fixes straight rectangular rear edge!)
                    float bowForwardOffset = (1f - absLat * absLat) * (0.24f + rowFrac * 0.22f);
                    float alongDist = Mathf.Min(maxAlong, startAlong + rowFrac * pathSpan + bowForwardOffset + (NextFloat01() - 0.5f) * 0.16f);
                    float lateralDist = lateralNorm * (rowWidth * 0.5f) + (NextFloat01() - 0.5f) * 0.16f;

                    Vector3 candidate = s.OriginPos + s.TravelDir * alongDist + right * lateralDist;
                    Vector3 groundPos = SamplePoint(candidate, s.GroundSampler, out Vector3 n);

                    // Taller in the center crest, naturally tapering down along left/right flanks
                    float flankTaper = Mathf.Lerp(1.0f, 0.56f, absLat * absLat);
                    float peakH = Mathf.Lerp(settings.WaveAscendHeightMin, settings.WaveAscendHeightMax, rowFrac) *
                                  flankTaper * Mathf.Lerp(0.82f, 1.18f, NextFloat01());

                    Vector3 tiltDir = (s.TravelDir * 0.72f + right * (lateralNorm * 0.58f)).normalized;
                    float triggerNorm = Mathf.Clamp(rowFrac * 0.86f + absLat * 0.05f + (NextFloat01() - 0.5f) * 0.03f, 0.02f, 0.92f);

                    s.WaveSlabs[write++] = new SlabSeed
                    {
                        GroundPos = groundPos,
                        GroundAlign = Quaternion.FromToRotation(Vector3.up, n),
                        ForwardDir = s.TravelDir,
                        OutwardDir = tiltDir,
                        YawDeg = NextFloat01() * 360f,
                        BaseTiltDeg = 10f,
                        PeakTiltDeg = Mathf.Lerp(20f, 44f, 0.35f + absLat * 0.45f + NextFloat01() * 0.20f),
                        WidthScale = Mathf.Lerp(0.42f, 0.74f, NextFloat01()) * Mathf.Lerp(0.88f, 1.12f, rowFrac) * settings.WaveSlabScale,
                        DepthScale = Mathf.Lerp(0.38f, 0.68f, NextFloat01()) * Mathf.Lerp(0.88f, 1.12f, rowFrac) * settings.WaveSlabScale,
                        PeakHeight = peakH,
                        TriggerNorm01 = triggerNorm,
                        ToneShift = (NextFloat01() - 0.5f) * 0.16f,
                        MeshVariant = (int)(NextFloat01() * GeoRockMeshKit.SlabVariantCount) % GeoRockMeshKit.SlabVariantCount,
                        RowIndex = r,
                        BurstFired = false
                    };
                }
            }
            s.WaveSlabCount = write;
        }

        private void PopulateCraterCollarSlabs(AscendSlot s, in GeoEarthAscendSettings settings)
        {
            int count = Mathf.Min(settings.CraterCollarSlabCount, MaxCraterSlabs);
            s.CraterSlabCount = count;

            for (int i = 0; i < count; i++)
            {
                float angle = (i / (float)count) * Mathf.PI * 2f + (NextFloat01() - 0.5f) * 0.18f;
                Vector3 radial = new(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                float r = s.EruptionRadius * Mathf.Lerp(0.84f, 1.04f, NextFloat01());
                Vector3 groundPos = SamplePoint(s.TargetPos + radial * r, s.GroundSampler, out Vector3 n);

                s.CraterSlabs[i] = new SlabSeed
                {
                    GroundPos = groundPos,
                    GroundAlign = Quaternion.FromToRotation(Vector3.up, n),
                    ForwardDir = radial,
                    OutwardDir = radial,
                    YawDeg = NextFloat01() * 360f,
                    BaseTiltDeg = 16f,
                    PeakTiltDeg = Mathf.Lerp(36f, 58f, NextFloat01()),
                    WidthScale = s.EruptionRadius * Mathf.Lerp(0.36f, 0.56f, NextFloat01()) * settings.WaveSlabScale,
                    DepthScale = s.EruptionRadius * Mathf.Lerp(0.30f, 0.48f, NextFloat01()) * settings.WaveSlabScale,
                    PeakHeight = Mathf.Lerp(0.58f, 1.08f, NextFloat01()) * Mathf.Clamp(s.EruptionHeight * 0.48f, 0.65f, 1.45f),
                    TriggerNorm01 = 1f,
                    ToneShift = (NextFloat01() - 0.5f) * 0.16f,
                    MeshVariant = (int)(NextFloat01() * GeoRockMeshKit.SlabVariantCount) % GeoRockMeshKit.SlabVariantCount,
                    RowIndex = -1,
                    BurstFired = true
                };
            }
        }

        private void PopulateInnerAscendSpires(AscendSlot s, in GeoEarthAscendSettings settings)
        {
            int count = Mathf.Min(settings.InnerSpireCount, MaxInnerSpires);
            s.InnerSpireCount = count;

            // Index 0: dominant tall fractured central monolith reaching exact strike.Height
            Vector3 centerPos = SamplePoint(s.TargetPos, s.GroundSampler, out Vector3 centerN);
            Quaternion centerBase = Quaternion.FromToRotation(Vector3.up, centerN) *
                                    Quaternion.Euler(0f, NextFloat01() * 360f, 0f);
            s.InnerSpires[0] = new SpireSeed
            {
                GroundPos = centerPos,
                BaseRot = centerBase,
                RadiusScale = 0.58f,
                HeightFrac = 1.00f,
                OutwardLeanDeg = 6f,
                StaggerDelay = 0f,
                ToneShift = 0.04f,
                MeshVariant = 0
            };

            // Outer ring of asymmetric leaning faceted earth fangs/monoliths (fixing symmetric umbrella pinch!)
            int ringCount = count - 1;
            for (int i = 0; i < ringCount; i++)
            {
                float angle = (i / (float)ringCount) * Mathf.PI * 2f + (NextFloat01() - 0.5f) * 0.28f;
                Vector3 radial = new(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                float r = s.EruptionRadius * Mathf.Lerp(0.34f, 0.68f, NextFloat01());
                Vector3 pos = SamplePoint(s.TargetPos + radial * r, s.GroundSampler, out Vector3 n);

                float leanDeg = Mathf.Lerp(14f, 34f, NextFloat01());
                Quaternion align = Quaternion.FromToRotation(Vector3.up, n);
                Vector3 tiltAxis = Vector3.Cross(Vector3.up, radial).normalized;
                Quaternion rot = Quaternion.AngleAxis(leanDeg, tiltAxis) * align * Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f);

                s.InnerSpires[i + 1] = new SpireSeed
                {
                    GroundPos = pos,
                    BaseRot = rot,
                    RadiusScale = Mathf.Lerp(0.34f, 0.48f, NextFloat01()),
                    HeightFrac = Mathf.Lerp(0.56f, 0.86f, NextFloat01()),
                    OutwardLeanDeg = leanDeg,
                    StaggerDelay = Mathf.Lerp(0.02f, 0.16f, NextFloat01()),
                    ToneShift = (NextFloat01() - 0.5f) * 0.16f,
                    MeshVariant = (i + 1) % GeoRockMeshKit.SpireVariantCount
                };
            }
        }

        private void PopulateTelegraphPebbles(AscendSlot s, in GeoEarthAscendSettings settings)
        {
            int count = Mathf.Min(settings.TelegraphPebbleCount, MaxTelegraphPebbles);
            s.TelegraphPebbleCount = count;

            for (int i = 0; i < count; i++)
            {
                float angle = (i / (float)count) * Mathf.PI * 2f + (NextFloat01() - 0.5f) * 0.22f;
                Vector3 radial = new(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                float r = s.EruptionRadius * Mathf.Lerp(0.76f, 1.06f, NextFloat01());
                Vector3 pos = SamplePoint(s.TargetPos + radial * r, s.GroundSampler, out _);

                s.TelegraphPebbles[i] = new TelegraphPebbleSeed
                {
                    GroundPos = pos,
                    BaseScale = Mathf.Lerp(0.11f, 0.24f, NextFloat01()),
                    RevealNorm01 = (i / (float)count) * 0.48f,
                    HoverHeight = Mathf.Lerp(0.08f, 0.30f, NextFloat01()),
                    SpinPhase = NextFloat01() * 6.28f,
                    ToneShift = (NextFloat01() - 0.5f) * 0.14f,
                    MeshVariant = i % GeoRockMeshKit.PebbleVariantCount
                };
            }
        }

        private void SpawnBurstPebbles(
            AscendSlot s, Vector3 center, Vector3 biasDir, int count, float radius,
            float upMin, float upMax, float outMin, float outMax, float scaleMin, float scaleMax)
        {
            for (int i = 0; i < count; i++)
            {
                ref BallisticPebble pb = ref s.BallisticPebbles[s.NextPebbleCursor];
                s.NextPebbleCursor = (s.NextPebbleCursor + 1) % s.BallisticPebbles.Length;

                float angle = NextFloat01() * Mathf.PI * 2f;
                Vector3 radial = new(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                Vector3 spawnPos = center + radial * (NextFloat01() * radius) + Vector3.up * Mathf.Lerp(0.10f, 0.38f, NextFloat01());
                Vector3 groundPt = SamplePoint(spawnPos, s.GroundSampler, out _);

                Vector3 outDir = (radial * 0.78f + biasDir * 0.22f).normalized;
                float outSpd = Mathf.Lerp(outMin, outMax, NextFloat01());
                float upSpd = Mathf.Lerp(upMin, upMax, NextFloat01());

                pb.Active = true;
                pb.Pos = spawnPos;
                pb.Vel = outDir * outSpd + Vector3.up * upSpd;
                pb.Rot = Quaternion.Euler(NextFloat01() * 360f, NextFloat01() * 360f, NextFloat01() * 360f);
                pb.AngularVelDeg = new Vector3(
                    (NextFloat01() - 0.5f) * 520f,
                    (NextFloat01() - 0.5f) * 520f,
                    (NextFloat01() - 0.5f) * 520f);
                pb.Scale = Mathf.Lerp(scaleMin, scaleMax, NextFloat01());
                pb.Age = 0f;
                pb.Life = Mathf.Lerp(0.62f, 1.18f, NextFloat01());
                pb.GroundY = groundPt.y;
                pb.ToneShift = (NextFloat01() - 0.5f) * 0.16f;
                pb.MeshVariant = (int)(NextFloat01() * GeoRockMeshKit.PebbleVariantCount) % GeoRockMeshKit.PebbleVariantCount;
            }
        }

        private void SpawnDustRing(
            AscendSlot s, Vector3 center, int count, float radius, float startScale, float endScale, float life, float alpha)
        {
            for (int i = 0; i < count; i++)
            {
                float angle = (i / (float)count) * Mathf.PI * 2f + (NextFloat01() - 0.5f) * 0.35f;
                Vector3 radial = new(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                Vector3 pos = center + radial * (radius * Mathf.Lerp(0.70f, 1.12f, NextFloat01())) + Vector3.up * 0.20f;
                Vector3 vel = radial * Mathf.Lerp(0.9f, 2.2f, NextFloat01()) + Vector3.up * Mathf.Lerp(0.30f, 0.75f, NextFloat01());
                SpawnSingleDust(s, pos, vel, startScale, endScale, life * Mathf.Lerp(0.85f, 1.20f, NextFloat01()), alpha);
            }
        }

        private void SpawnSingleDust(
            AscendSlot s, Vector3 pos, Vector3 vel, float startScale, float endScale, float life, float alpha)
        {
            ref DustPuff dp = ref s.DustPuffs[s.NextDustCursor];
            s.NextDustCursor = (s.NextDustCursor + 1) % s.DustPuffs.Length;
            dp.Active = true;
            dp.Pos = pos;
            dp.Vel = vel;
            dp.Age = 0f;
            dp.Life = Mathf.Max(0.18f, life);
            dp.StartScale = startScale;
            dp.EndScale = endScale;
            dp.MaxAlpha = alpha;
            dp.Seed = 1f + NextFloat01() * 31f;
            dp.SpinDeg = (NextFloat01() - 0.5f) * 90f;
        }

        private static void PushInstance(
            Matrix4x4[][] mats, float[][] flashes, float[][] cracks, float[][] tones, int[] counts,
            int variant, Matrix4x4 matrix, float flash, float crack, float tone)
        {
            int v = Mathf.Clamp(variant, 0, counts.Length - 1);
            int idx = counts[v];
            if (idx >= MaxInstanceBatch) return;
            mats[v][idx] = matrix;
            flashes[v][idx] = flash;
            cracks[v][idx] = crack;
            tones[v][idx] = tone;
            counts[v] = idx + 1;
        }

        private void RenderInstancedRocks(int layer)
        {
            if (rockMaterial == null) return;
            DrawInstancedGroup(meshKit.SlabMeshes, slabMatrices, slabFlashes, slabCracks, slabTones, slabCounts, slabBlocks, layer, castShadows: true);
            DrawInstancedGroup(meshKit.SpireMeshes, spireMatrices, spireFlashes, spireCracks, spireTones, spireCounts, spireBlocks, layer, castShadows: true);
            DrawInstancedGroup(meshKit.PebbleMeshes, pebbleMatrices, pebbleFlashes, pebbleCracks, pebbleTones, pebbleCounts, pebbleBlocks, layer, castShadows: false);
        }

        private void DrawInstancedGroup(
            Mesh[] meshes, Matrix4x4[][] mats, float[][] flashes, float[][] cracks, float[][] tones,
            int[] counts, MaterialPropertyBlock[] blocks, int layer, bool castShadows)
        {
            for (int v = 0; v < meshes.Length; v++)
            {
                int count = counts[v];
                if (count <= 0 || meshes[v] == null) continue;

                MaterialPropertyBlock block = blocks[v];
                block.SetFloatArray(AscendFlashId, flashes[v]);
                block.SetFloatArray(CrackGlowId, cracks[v]);
                block.SetFloatArray(ToneShiftId, tones[v]);

                var rp = new RenderParams(rockMaterial)
                {
                    matProps = block,
                    layer = layer,
                    shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
                    receiveShadows = true
                };
                Graphics.RenderMeshInstanced(rp, meshes[v], 0, mats[v], count);
            }
        }

        private void RenderGroundCracks(in GeoEarthAscendSettings settings, int layer)
        {
            if (crackMaterial == null) return;

            for (int i = 0; i < MaxSlots; i++)
            {
                AscendSlot s = slots[i];
                if (!s.Active) continue;

                float travel = Mathf.Clamp01(s.ElapsedSec / Mathf.Max(0.05f, s.TravelDuration));
                float age = s.PostImpactAge;
                float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(settings.CrackLingerSec, settings.CrackLingerSec + settings.CrackFadeSec, age));
                if (fade <= 0.01f) continue;

                // Mode 0: Traveling Earth-Crack Fissure Corridor (foot -> target)
                float corridorHeat = s.EruptionFired
                    ? Mathf.Clamp01(1.10f - age / (settings.EmberFlashDuration * 2.4f))
                    : 1.25f;
                crackCorridorBlock.SetFloat(CrackModeId, 0f);
                crackCorridorBlock.SetColor(EmberColorId, settings.EmberGlowColor);
                crackCorridorBlock.SetColor(RingColorId, settings.TelegraphRingColor);
                crackCorridorBlock.SetFloat(RevealProgressId, Mathf.Clamp01(travel * 1.12f));
                crackCorridorBlock.SetFloat(EmberHeatId, corridorHeat);
                crackCorridorBlock.SetFloat(TelegraphWeightId, 0f);
                crackCorridorBlock.SetFloat(FadeId, fade);
                crackCorridorBlock.SetFloat(SeedId, s.SeedValue);

                var corridorRp = new RenderParams(crackMaterial)
                {
                    matProps = crackCorridorBlock,
                    layer = layer,
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = false
                };
                Graphics.RenderMesh(corridorRp, s.CorridorMesh, 0, Matrix4x4.identity);

                // Mode 1: Circular Crater Fissure & Exact-Radius Seismic Telegraph Ring
                float telegraphWeight = s.EruptionFired ? Mathf.Clamp01(1f - age / 0.14f) : 1f;
                float craterHeat = s.EruptionFired
                    ? Mathf.Clamp01(1.65f - age / (settings.EmberFlashDuration * 2.5f))
                    : Mathf.Lerp(0.55f, 1.30f, travel);

                crackCraterBlock.SetFloat(CrackModeId, 1f);
                crackCraterBlock.SetColor(EmberColorId, settings.EmberGlowColor);
                crackCraterBlock.SetColor(RingColorId, settings.TelegraphRingColor);
                crackCraterBlock.SetFloat(RevealProgressId, travel);
                crackCraterBlock.SetFloat(EmberHeatId, craterHeat);
                crackCraterBlock.SetFloat(TelegraphWeightId, telegraphWeight);
                crackCraterBlock.SetFloat(FadeId, fade);
                crackCraterBlock.SetFloat(SeedId, s.SeedValue + 7.3f);

                var craterRp = new RenderParams(crackMaterial)
                {
                    matProps = crackCraterBlock,
                    layer = layer,
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = false
                };

                // Outer fault ring sits at shader r = 0.935 -> scale quad by eruptionRadius / 0.935 for exact hitbox parity!
                float quadScale = s.EruptionRadius / 0.935f;
                Quaternion craterRot = Quaternion.FromToRotation(Vector3.up, s.TargetNormal);
                Vector3 craterPos = s.TargetPos + s.TargetNormal * 0.042f;
                Graphics.RenderMesh(craterRp, meshKit.GroundQuadMesh, 0, Matrix4x4.TRS(craterPos, craterRot, new Vector3(quadScale, 1f, quadScale)));
            }
        }

        private void RenderDustPuffs(in GeoEarthAscendSettings settings, Camera activeCam, int layer)
        {
            if (dustMaterial == null || activeCam == null) return;
            Quaternion camRot = activeCam.transform.rotation;

            var dustRp = new RenderParams(dustMaterial)
            {
                matProps = dustBlock,
                layer = layer,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false
            };

            for (int sIdx = 0; sIdx < MaxSlots; sIdx++)
            {
                AscendSlot s = slots[sIdx];
                if (!s.Active) continue;

                for (int i = 0; i < s.DustPuffs.Length; i++)
                {
                    ref DustPuff dp = ref s.DustPuffs[i];
                    if (!dp.Active) continue;

                    float t = Mathf.Clamp01(dp.Age / dp.Life);
                    float easeOut = 1f - (1f - t) * (1f - t);
                    float scale = Mathf.Lerp(dp.StartScale, dp.EndScale, easeOut);
                    float alpha = dp.MaxAlpha * Mathf.SmoothStep(0f, 1f, t / 0.14f) * (1f - Mathf.SmoothStep(0.32f, 1.0f, t));
                    if (alpha <= 0.01f) continue;

                    dustBlock.SetColor(DustHiColorId, settings.DustHiColor);
                    dustBlock.SetColor(DustLoColorId, settings.DustLoColor);
                    dustBlock.SetFloat(DustAlphaId, alpha);
                    dustBlock.SetFloat(DustClipId, Mathf.SmoothStep(0.25f, 1.0f, t) * 0.78f);
                    dustBlock.SetFloat(SeedId, dp.Seed);
                    dustBlock.SetFloat(DustEffectTimeId, dp.Age * 1.4f);
                    dustBlock.SetFloat(DustStyleId, 0f);

                    Quaternion rot = camRot * Quaternion.Euler(0f, 0f, dp.SpinDeg * t);
                    Graphics.RenderMesh(dustRp, meshKit.BillboardQuadMesh, 0, Matrix4x4.TRS(dp.Pos, rot, Vector3.one * scale));
                }
            }
        }

        private void EnsureMaterials(in GeoEarthAscendSettings settings)
        {
            if (rockMaterial == null)
            {
                Shader sh = Shader.Find("Stylized/Geo Rock Lit") ?? Shader.Find("Stylized/World Toon Lit");
                if (sh != null)
                {
                    rockMaterial = new Material(sh)
                    {
                        name = "Runtime_GeoEarthAscend_Rock",
                        enableInstancing = true
                    };
                }
            }

            if (crackMaterial == null)
            {
                Shader sh = Shader.Find("Stylized/Geo Earth Crack");
                if (sh != null)
                {
                    crackMaterial = new Material(sh) { name = "Runtime_GeoEarthAscend_Crack" };
                }
            }

            if (dustMaterial == null)
            {
                Shader sh = Shader.Find("Stylized/Locomotion Dust");
                if (sh != null)
                {
                    dustMaterial = new Material(sh) { name = "Runtime_GeoEarthAscend_Dust" };
                }
            }

            UpdateSharedRockMaterialProps(in settings);
        }

        private void UpdateSharedRockMaterialProps(in GeoEarthAscendSettings settings)
        {
            if (rockMaterial == null) return;
            rockMaterial.SetColor(BaseColorId, settings.StoneLitColor);
            rockMaterial.SetColor(ShadowTintId, settings.StoneShadowTint);
            rockMaterial.SetColor(EdgeHighlightColorId, settings.BevelEdgeColor);
            rockMaterial.SetFloat(EdgeHighlightStrengthId, settings.BevelEdgeStrength);
            rockMaterial.SetColor(BaseDustColorId, settings.BaseDustColor);
            rockMaterial.SetColor(EmberColorId, settings.EmberGlowColor);
            rockMaterial.SetColor(AscendFlashColorId, settings.AscendFlashColor);
        }

        private static Quaternion BuildTiltedSlabRotation(Quaternion groundAlign, Vector3 tiltDir, float tiltDeg, float yawDeg)
        {
            Vector3 flatTilt = tiltDir;
            flatTilt.y = 0f;
            Vector3 axis = flatTilt.sqrMagnitude > 1e-4f
                ? Vector3.Cross(Vector3.up, flatTilt.normalized).normalized
                : Vector3.right;
            return Quaternion.AngleAxis(tiltDeg, axis) * groundAlign * Quaternion.Euler(0f, yawDeg, 0f);
        }

        private static float OvershootEaseOut(float t, float overshootPeak)
        {
            t = Mathf.Clamp01(t);
            if (t < 0.65f)
            {
                float u = t / 0.65f;
                float inv = 1f - u;
                return (1f - inv * inv * inv) * overshootPeak;
            }
            float s = (t - 0.65f) / 0.35f;
            return Mathf.Lerp(overshootPeak, 1.0f, s * s * (3f - 2f * s));
        }

        private static Vector3 SamplePoint(Vector3 pos, GeoGroundSampleFunc sampler, out Vector3 normal)
        {
            if (sampler != null && sampler(pos, 1f, out Vector3 pt, out Vector3 n))
            {
                normal = n.sqrMagnitude > 0.1f ? n.normalized : Vector3.up;
                return pt;
            }
            normal = Vector3.up;
            return pos;
        }

        private float NextFloat01()
        {
            uint x = rngState;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            rngState = x == 0u ? 0x91E10DA5u : x;
            return (rngState & 0x00FFFFFFu) / 16777215f;
        }
    }
}
