using UnityEngine;
using UnityEngine.Rendering;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Reusable, entity-agnostic, zero-GC world-space Seismic Wave VFX system.
    ///
    /// Renders a low, ground-hugging, widening triangular wedge of fractured pale matte stone chunks
    /// rolling forward along the terrain like buckling pavement, accompanied by soft warm-tan emergence
    /// dust puffs, tiny low-hopping pebbles, and faint lingering pale dust motes.
    ///
    /// Reuses existing project infrastructure:
    ///   - <see cref="GeoRockMeshKit"/> (<c>SlabMeshes</c>, <c>RubbleMeshes</c>, <c>PebbleMeshes</c>, <c>BillboardQuadMesh</c>;
    ///     never uses tall <c>SpireMeshes</c> or glowing crack quads).
    ///   - <c>Stylized/Geo Rock Lit</c> configured strictly matte and zero-emissive (<c>_CrackGlow = 0</c>,
    ///     <c>_AscendFlash = 0</c>, black ember/flash colors).
    ///   - <c>Stylized/Locomotion Dust</c> (Style 0 soft translucent puffs and tiny pale motes).
    ///
    /// Relative motion timeline (0%..100% of <see cref="SeismicWaveSettings.TotalDuration"/>):
    ///   - 0%..10%:  Origin burst (compact cluster pops at origin + base dust + tiny jumping pebbles)
    ///   - 10%..35%: Wedge eruption and forward propagation (staggered buckling chunks widen into a wedge)
    ///   - 35%..60%: Leading crest and trailing rubble mass separated by a brief dark trough/gap; rear settles earlier
    ///   - 60%..80%: Spread and settle (leading mass widens slightly and flattens into a low scattered rubble patch)
    ///   - 80%..100%: Dissipate (large chunks sink/shrink away; only tiny pebbles and faint pale motes linger briefly;
    ///                zero permanent rubble pile remains at 100%)
    /// </summary>
    public sealed class SeismicWaveVfx
    {
        public delegate bool GroundSampleFunc(Vector3 worldPos, float probeScale, out Vector3 groundPoint, out Vector3 groundNormal);

        private const int MaxSlots = 2;
        private const int MaxMainChunks = 104;
        private const int MaxPopPebbles = 72;
        private const int MaxDustPuffs = 56;
        private const int MaxDustMotes = 32;
        private const int MaxInstanceBatch = 160;
        private const int TotalRockVariants = GeoRockMeshKit.SlabVariantCount + GeoRockMeshKit.RubbleVariantCount + GeoRockMeshKit.PebbleVariantCount;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ShadowTintId = Shader.PropertyToID("_ShadowTint");
        private static readonly int BandSoftnessId = Shader.PropertyToID("_BandSoftness");
        private static readonly int EdgeHighlightColorId = Shader.PropertyToID("_EdgeHighlightColor");
        private static readonly int EdgeHighlightStrengthId = Shader.PropertyToID("_EdgeHighlightStrength");
        private static readonly int RimStrengthId = Shader.PropertyToID("_RimStrength");
        private static readonly int BaseDustColorId = Shader.PropertyToID("_BaseDustColor");
        private static readonly int BaseDustStrengthId = Shader.PropertyToID("_BaseDustStrength");
        private static readonly int BaseAoStrengthId = Shader.PropertyToID("_BaseAoStrength");
        private static readonly int EmberColorId = Shader.PropertyToID("_EmberColor");
        private static readonly int AscendFlashColorId = Shader.PropertyToID("_AscendFlashColor");
        private static readonly int AscendFlashId = Shader.PropertyToID("_AscendFlash");
        private static readonly int CrackGlowId = Shader.PropertyToID("_CrackGlow");
        private static readonly int ToneShiftId = Shader.PropertyToID("_ToneShift");

        private static readonly int DustHiColorId = Shader.PropertyToID("_HiColor");
        private static readonly int DustLoColorId = Shader.PropertyToID("_LoColor");
        private static readonly int DustAlphaId = Shader.PropertyToID("_Alpha");
        private static readonly int DustClipId = Shader.PropertyToID("_Clip");
        private static readonly int DustSeedId = Shader.PropertyToID("_Seed");
        private static readonly int DustEffectTimeId = Shader.PropertyToID("_EffectTime");
        private static readonly int DustStyleId = Shader.PropertyToID("_Style");

        private enum ChunkZone : byte
        {
            Origin = 0,
            CenterCrest = 1,
            Perimeter = 2
        }

        private struct RockChunkSeed
        {
            public Vector3 GroundPos;
            public Quaternion GroundAlign;
            public Vector3 OutwardDir;
            public Vector3 TiltAxis;
            public float ForwardNormS;
            public float LateralNorm;
            public float TriggerS;
            public float TriggerAge01;
            public float YawDeg;
            public float PeakTiltDeg;
            public float TumbleSpinDeg;
            public float WidthScale;
            public float DepthScale;
            public float PeakHeight;
            public float FootRadius;
            public float SeparateDist;
            public float SpreadDist;
            public float ToneShift;
            public float SettleOrderBias;
            public int MeshSlotIndex; // 0..3 Slab, 4..6 Rubble, 7..9 Pebble
            public ChunkZone Zone;
            public bool IsLargeSlab;
            public bool EmergeBurstFired;
            public bool MoteBurstFired;
        }

        private struct PopPebble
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
            public int PebbleVariant;
        }

        private struct DustParticle
        {
            public bool Active;
            public bool IsMote;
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

        private sealed class WaveSlot
        {
            public bool Active;
            public float ElapsedSec;
            public float TotalDuration;
            public float WedgeLength;
            public float PeakFrontHalfWidth;
            public float OriginHalfWidth;
            public float PeakCrestHeight;
            public float SeedPhase;

            public Vector3 OriginPos;
            public Vector3 TravelDir;
            public Vector3 RightDir;
            public GroundSampleFunc GroundSampler;

            public readonly RockChunkSeed[] Chunks = new RockChunkSeed[MaxMainChunks];
            public int ChunkCount;

            public readonly PopPebble[] Pebbles = new PopPebble[MaxPopPebbles];
            public int PebbleCursor;

            public readonly DustParticle[] DustPuffs = new DustParticle[MaxDustPuffs];
            public int DustCursor;

            public readonly DustParticle[] DustMotes = new DustParticle[MaxDustMotes];
            public int MoteCursor;

            public bool OriginBurstFired;
            public bool SettleMotesFired;
            public float NextTrailDustAge;
        }

        private readonly WaveSlot[] slots = new WaveSlot[MaxSlots];
        private int primarySlotIndex = -1;
        private int nextSlotCursor;

        private GeoRockMeshKit meshKit;
        private Mesh[] rockMeshes;
        private Material rockMaterial;
        private Material dustMaterial;

        private readonly Matrix4x4[][] rockMatrices = new Matrix4x4[TotalRockVariants][];
        private readonly float[][] rockZeroFlashes = new float[TotalRockVariants][];
        private readonly float[][] rockZeroCracks = new float[TotalRockVariants][];
        private readonly float[][] rockTones = new float[TotalRockVariants][];
        private readonly int[] rockCounts = new int[TotalRockVariants];
        private readonly MaterialPropertyBlock[] rockBlocks = new MaterialPropertyBlock[TotalRockVariants];
        private MaterialPropertyBlock dustBlock;

        private uint rngState = 0x5E15A1C3u;
        private bool disposed;

        // Read-only telemetry for Play Mode diagnostics and EditMode acceptance tests
        public bool HasActiveEffects { get; private set; }
        public int TotalTriggers { get; private set; }
        public float PrimaryNormalizedAge01 { get; private set; }
        public int ActiveMainChunkCount { get; private set; }
        public int ActiveLargeSlabCount { get; private set; }
        public int ActiveSmallChunkCount { get; private set; }
        public int ActivePebbleCount { get; private set; }
        public int ActiveDustPuffCount { get; private set; }
        public int ActiveDustMoteCount { get; private set; }
        public float CurrentWedgeLength { get; private set; }
        public float CurrentWedgePeakFrontWidth { get; private set; }
        public float CurrentWedgeOriginWidth { get; private set; }
        public float CurrentVisibleFootprintLength { get; private set; }
        public float CurrentVisibleFrontWidth { get; private set; }
        public float CurrentVisibleOriginWidth { get; private set; }
        public float MaxActiveChunkElevation { get; private set; }
        public float LeadingCrestMeanElevation { get; private set; }
        public float MidGapMeanElevation { get; private set; }
        public float TrailingMassMeanElevation { get; private set; }
        public float MaxEmissiveIntensityObserved => 0f;
        public bool UsesSpireMeshes => false;
        public Vector3 PrimaryOriginPos { get; private set; }
        public Vector3 PrimaryTravelDirection { get; private set; }

        public SeismicWaveVfx()
        {
            for (int i = 0; i < MaxSlots; i++)
            {
                slots[i] = new WaveSlot();
            }

            for (int v = 0; v < TotalRockVariants; v++)
            {
                rockMatrices[v] = new Matrix4x4[MaxInstanceBatch];
                rockZeroFlashes[v] = new float[MaxInstanceBatch];
                rockZeroCracks[v] = new float[MaxInstanceBatch];
                rockTones[v] = new float[MaxInstanceBatch];
            }
        }

        /// <summary>
        /// Launches a world-space Seismic Wave from <paramref name="originPos"/> along the cast-time
        /// horizontal direction toward <paramref name="targetPos"/>. Unparented from the caster immediately.
        /// </summary>
        public void TriggerSeismicWave(
            Vector3 originPos,
            Vector3 targetPos,
            Vector3 fallbackForward,
            float referenceRadius,
            GroundSampleFunc groundSampler,
            in SeismicWaveSettings settings)
        {
            if (disposed || !settings.Enabled) return;

            EnsureResources(in settings);

            int slotIdx = SelectSlot();
            primarySlotIndex = slotIdx;
            TotalTriggers++;

            WaveSlot s = slots[slotIdx];
            ResetSlot(s);
            s.Active = true;
            s.ElapsedSec = 0f;
            s.TotalDuration = Mathf.Max(0.45f, settings.TotalDuration);
            s.GroundSampler = groundSampler;
            s.SeedPhase = NextFloat01() * 100f;

            Vector3 flatDelta = targetPos - originPos;
            flatDelta.y = 0f;
            float targetDist = flatDelta.magnitude;

            Vector3 travelDir;
            if (targetDist > 0.12f)
            {
                travelDir = flatDelta / targetDist;
            }
            else
            {
                Vector3 fb = fallbackForward;
                fb.y = 0f;
                travelDir = fb.sqrMagnitude > 1e-4f ? fb.normalized : Vector3.forward;
            }

            s.TravelDir = travelDir;
            s.RightDir = Vector3.Cross(Vector3.up, travelDir).normalized;

            // Anchor origin cleanly on the ground slightly ahead of the stomp ankle so the burst reads clearly
            Vector3 startProbe = originPos + travelDir * 0.22f;
            s.OriginPos = SampleGround(startProbe, groundSampler, out _);

            // Elongated triangular wedge with length strictly 1.5x..2.0x peak front width
            float desiredLength = targetDist + Mathf.Max(0.8f, referenceRadius) * 2.15f;
            s.WedgeLength = Mathf.Clamp(desiredLength, settings.MinLength, settings.MaxLength);
            float peakFrontWidth = s.WedgeLength / Mathf.Clamp(settings.LengthToWidthRatio, 1.50f, 2.00f);
            s.PeakFrontHalfWidth = peakFrontWidth * 0.5f;
            s.OriginHalfWidth = s.PeakFrontHalfWidth * Mathf.Clamp(settings.OriginWidthFraction, 0.15f, 0.36f);
            s.PeakCrestHeight = settings.PeakCrestHeight;

            PopulateWedgeChunks(s, in settings);

            // Snapshot cast-time world metadata immediately
            PrimaryOriginPos = s.OriginPos;
            PrimaryTravelDirection = s.TravelDir;
            CurrentWedgeLength = s.WedgeLength;
            CurrentWedgePeakFrontWidth = s.PeakFrontHalfWidth * 2f;
            CurrentWedgeOriginWidth = s.OriginHalfWidth * 2f;
            PrimaryNormalizedAge01 = 0f;
            HasActiveEffects = true;
        }

        /// <summary>
        /// Advances all active autonomous world-space Seismic Waves and renders rock chunks,
        /// pebbles, soft warm-tan dust puffs, and lingering pale dust motes.
        /// </summary>
        public void StepAndRender(float dt, in SeismicWaveSettings settings, Camera activeCam, int layer = 0)
        {
            if (disposed) return;

            float safeDt = Mathf.Clamp(dt, 0f, 0.05f);
            EnsureResources(in settings);
            ClearInstanceCounters();

            bool anyActive = false;
            int totalMain = 0;
            int totalLarge = 0;
            int totalSmall = 0;
            int totalPebbles = 0;
            int totalDust = 0;
            int totalMotes = 0;
            float maxElev = 0f;

            float primaryAge01 = 0f;
            float visMinS = 1f, visMaxS = 0f;
            float visFrontMaxLat = 0f, visOriginMaxLat = 0f;
            float crestSum = 0f; int crestCnt = 0;
            float gapSum = 0f; int gapCnt = 0;
            float trailSum = 0f; int trailCnt = 0;

            for (int i = 0; i < MaxSlots; i++)
            {
                WaveSlot s = slots[i];
                if (!s.Active) continue;

                s.ElapsedSec += safeDt;
                float u = s.ElapsedSec / Mathf.Max(0.05f, s.TotalDuration);
                if (u >= 1.0f)
                {
                    s.Active = false;
                    continue;
                }

                anyActive = true;
                bool isPrimary = i == primarySlotIndex;
                if (isPrimary)
                {
                    primaryAge01 = u;
                    CurrentWedgeLength = s.WedgeLength;
                    CurrentWedgePeakFrontWidth = s.PeakFrontHalfWidth * 2f;
                    CurrentWedgeOriginWidth = s.OriginHalfWidth * 2f;
                    PrimaryOriginPos = s.OriginPos;
                    PrimaryTravelDirection = s.TravelDir;
                }

                StepWaveEvents(s, u, in settings);
                StepChunksAndQueueInstances(
                    s,
                    u,
                    in settings,
                    isPrimary,
                    ref totalMain,
                    ref totalLarge,
                    ref totalSmall,
                    ref maxElev,
                    ref visMinS,
                    ref visMaxS,
                    ref visFrontMaxLat,
                    ref visOriginMaxLat,
                    ref crestSum, ref crestCnt,
                    ref gapSum, ref gapCnt,
                    ref trailSum, ref trailCnt);

                StepPebblesAndQueueInstances(s, safeDt, u, ref totalPebbles);
                StepDustArray(s.DustPuffs, safeDt, u, isMote: false, ref totalDust);
                StepDustArray(s.DustMotes, safeDt, u, isMote: true, ref totalMotes);
            }

            HasActiveEffects = anyActive;
            PrimaryNormalizedAge01 = anyActive ? primaryAge01 : 0f;
            ActiveMainChunkCount = totalMain;
            ActiveLargeSlabCount = totalLarge;
            ActiveSmallChunkCount = totalSmall;
            ActivePebbleCount = totalPebbles;
            ActiveDustPuffCount = totalDust;
            ActiveDustMoteCount = totalMotes;
            MaxActiveChunkElevation = maxElev;

            if (anyActive && primarySlotIndex >= 0 && slots[primarySlotIndex].Active && visMaxS >= visMinS)
            {
                WaveSlot ps = slots[primarySlotIndex];
                CurrentVisibleFootprintLength = (visMaxS - visMinS) * ps.WedgeLength;
                CurrentVisibleFrontWidth = visFrontMaxLat * 2f;
                CurrentVisibleOriginWidth = visOriginMaxLat * 2f;
            }
            else
            {
                CurrentVisibleFootprintLength = 0f;
                CurrentVisibleFrontWidth = 0f;
                CurrentVisibleOriginWidth = 0f;
            }

            LeadingCrestMeanElevation = crestCnt > 0 ? crestSum / crestCnt : 0f;
            MidGapMeanElevation = gapCnt > 0 ? gapSum / gapCnt : 0f;
            TrailingMassMeanElevation = trailCnt > 0 ? trailSum / trailCnt : 0f;

            if (!anyActive) return;

            RenderRockInstances(layer);
            RenderDustAndMotes(in settings, activeCam, layer);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            HasActiveEffects = false;

            if (meshKit != null)
            {
                meshKit.Dispose();
                meshKit = null;
            }
            rockMeshes = null;
            SafeDestroy(rockMaterial);
            SafeDestroy(dustMaterial);
            rockMaterial = null;
            dustMaterial = null;
        }

        // -----------------------------------------------------------------------------------------
        // Relative Timeline & Wave Envelope Math (0%..100%)
        // -----------------------------------------------------------------------------------------

        /// <summary>
        /// Computes normalized forward wave front position <c>frontS</c> in [0..1] from normalized wave age <paramref name="u"/>:
        ///   - 0%..10%  Origin burst: compact front 0.00 -> 0.16
        ///   - 10%..35% Wedge eruption &amp; propagation: rapid advance 0.16 -> 0.68
        ///   - 35%..60% Leading crest pushes to full peak wedge length 0.68 -> 1.00
        ///   - 60%..100% Held at 1.00 while chunks spread, settle, and dissipate
        /// </summary>
        public static float EvaluateWaveFrontS(float u)
        {
            u = Mathf.Clamp01(u);
            if (u <= 0.10f)
            {
                float t = u / 0.10f;
                return Mathf.Lerp(0.02f, 0.16f, 1f - (1f - t) * (1f - t));
            }
            if (u <= 0.35f)
            {
                float t = (u - 0.10f) / 0.25f;
                float ease = t * t * (3f - 2f * t);
                return Mathf.Lerp(0.16f, 0.68f, ease);
            }
            if (u <= 0.60f)
            {
                float t = (u - 0.35f) / 0.25f;
                float easeOut = 1f - (1f - t) * (1f - t);
                return Mathf.Lerp(0.68f, 1.00f, easeOut);
            }
            return 1.00f;
        }

        /// <summary>
        /// Inverse of <see cref="EvaluateWaveFrontS"/> so each chunk knows its exact eruption age <c>uTrigger</c>.
        /// </summary>
        private static float SolveTriggerAge01(float targetS)
        {
            targetS = Mathf.Clamp01(targetS);
            if (targetS <= 0.02f) return 0f;
            if (targetS <= 0.16f)
            {
                float f = Mathf.Clamp01((targetS - 0.02f) / 0.14f);
                return (1f - Mathf.Sqrt(1f - f)) * 0.10f;
            }
            if (targetS <= 0.68f)
            {
                // Binary search smoothstep on [0.10..0.35] (5 iterations -> < 0.001 error)
                float lo = 0.10f, hi = 0.35f;
                for (int i = 0; i < 6; i++)
                {
                    float mid = (lo + hi) * 0.5f;
                    if (EvaluateWaveFrontS(mid) < targetS) lo = mid;
                    else hi = mid;
                }
                return (lo + hi) * 0.5f;
            }
            float f2 = Mathf.Clamp01((targetS - 0.68f) / 0.32f);
            return 0.35f + (1f - Mathf.Sqrt(1f - f2)) * 0.25f;
        }

        /// <summary>
        /// Evaluates the wedge half-width at normalized forward coordinate <paramref name="s"/>.
        /// Narrow at origin, widening steadily toward the broad traveling front.
        /// </summary>
        private static float EvaluateWedgeHalfWidth(WaveSlot s, float forwardS)
        {
            float widen = Mathf.Pow(Mathf.Clamp01(forwardS), 0.86f);
            return Mathf.Lerp(s.OriginHalfWidth, s.PeakFrontHalfWidth, widen);
        }

        /// <summary>
        /// Irregular jagged front extent along lateral coordinate <paramref name="latNorm"/> in [-1..1],
        /// producing broken rock lobes and teeth instead of a smooth circular arc or flat edge.
        /// </summary>
        private static float EvaluateJaggedFrontExtent(float latNorm, float seedPhase)
        {
            float absLat = Mathf.Abs(latNorm);
            float crownTaper = 1.0f - 0.14f * absLat * absLat;
            float toothA = Mathf.Sin(latNorm * 7.8f + seedPhase) * 0.055f;
            float toothB = Mathf.Cos(latNorm * 14.3f - seedPhase * 1.7f) * 0.038f;
            return Mathf.Clamp(crownTaper + toothA + toothB, 0.78f, 1.04f);
        }

        // -----------------------------------------------------------------------------------------
        // Procedural Wedge Population (Dart-Throwing, Irregular, Ground-Sampled)
        // -----------------------------------------------------------------------------------------

        private void PopulateWedgeChunks(WaveSlot s, in SeismicWaveSettings settings)
        {
            int targetCount = Mathf.Clamp(settings.MainChunkCount, 40, MaxMainChunks);
            int originTarget = Mathf.Clamp(Mathf.RoundToInt(targetCount * 0.14f), 8, 14);
            int perimeterTarget = Mathf.Clamp(Mathf.RoundToInt(targetCount * 0.30f), 14, 34);
            int interiorTarget = Mathf.Max(16, targetCount - originTarget - perimeterTarget);

            s.ChunkCount = 0;

            // 1. Compact Origin Burst cluster (0%..10%): pale angular chunks clustered tightly near foot origin
            for (int i = 0; i < originTarget && s.ChunkCount < MaxMainChunks; i++)
            {
                TryPlaceChunk(s, ChunkZone.Origin, in settings);
            }

            // 2. Center & Leading Crest slabs + chunky rubble (larger flat slabs + angular fractured blocks)
            for (int i = 0; i < interiorTarget && s.ChunkCount < MaxMainChunks; i++)
            {
                TryPlaceChunk(s, ChunkZone.CenterCrest, in settings);
            }

            // 3. Perimeter, jagged front teeth & outer flanks (smaller irregular angular rocks)
            for (int i = 0; i < perimeterTarget && s.ChunkCount < MaxMainChunks; i++)
            {
                TryPlaceChunk(s, ChunkZone.Perimeter, in settings);
            }
        }

        private void TryPlaceChunk(WaveSlot s, ChunkZone zone, in SeismicWaveSettings settings)
        {
            float sizeScale = settings.ChunkSizeScale;
            float widthScale, depthScale, peakHeight;
            int meshSlot;
            bool isLargeSlab;

            if (zone == ChunkZone.Origin)
            {
                bool useSlab = NextFloat01() < 0.55f;
                isLargeSlab = useSlab;
                meshSlot = useSlab
                    ? NextInt(0, GeoRockMeshKit.SlabVariantCount)
                    : GeoRockMeshKit.SlabVariantCount + NextInt(0, GeoRockMeshKit.RubbleVariantCount);
                widthScale = Mathf.Lerp(0.32f, 0.54f, NextFloat01()) * sizeScale;
                depthScale = Mathf.Lerp(0.28f, 0.50f, NextFloat01()) * sizeScale;
                peakHeight = s.PeakCrestHeight * Mathf.Lerp(0.34f, 0.56f, NextFloat01());
            }
            else if (zone == ChunkZone.CenterCrest)
            {
                // Mix of larger flat slabs (predominant in center & crest) and chunky angular rubble blocks
                float roll = NextFloat01();
                if (roll < 0.62f)
                {
                    isLargeSlab = true;
                    meshSlot = NextInt(0, GeoRockMeshKit.SlabVariantCount);
                    widthScale = Mathf.Lerp(0.50f, 0.88f, NextFloat01()) * sizeScale;
                    depthScale = Mathf.Lerp(0.44f, 0.80f, NextFloat01()) * sizeScale;
                    peakHeight = s.PeakCrestHeight * Mathf.Lerp(0.54f, 0.94f, NextFloat01());
                }
                else
                {
                    isLargeSlab = false;
                    meshSlot = GeoRockMeshKit.SlabVariantCount + NextInt(0, GeoRockMeshKit.RubbleVariantCount);
                    widthScale = Mathf.Lerp(0.40f, 0.72f, NextFloat01()) * sizeScale;
                    depthScale = Mathf.Lerp(0.36f, 0.68f, NextFloat01()) * sizeScale;
                    peakHeight = s.PeakCrestHeight * Mathf.Lerp(0.62f, 1.00f, NextFloat01());
                }
            }
            else
            {
                // Smaller irregular rocks & pebbles framing the jagged front edge and side flanks
                isLargeSlab = false;
                bool usePebble = NextFloat01() < 0.52f;
                meshSlot = usePebble
                    ? GeoRockMeshKit.SlabVariantCount + GeoRockMeshKit.RubbleVariantCount + NextInt(0, GeoRockMeshKit.PebbleVariantCount)
                    : GeoRockMeshKit.SlabVariantCount + NextInt(0, GeoRockMeshKit.RubbleVariantCount);
                widthScale = Mathf.Lerp(0.20f, 0.44f, NextFloat01()) * sizeScale;
                depthScale = Mathf.Lerp(0.18f, 0.40f, NextFloat01()) * sizeScale;
                peakHeight = s.PeakCrestHeight * Mathf.Lerp(0.24f, 0.52f, NextFloat01());
            }

            float footRadius = Mathf.Max(widthScale, depthScale) * 0.48f;

            // Dart-throwing rejection against existing chunks guarantees dense coverage WITH visible dark gaps
            // and ZERO uniform grid rows!
            float bestS = 0.5f;
            float bestLatNorm = 0f;
            Vector3 bestWorldXZ = s.OriginPos;
            float bestClearance = -999f;

            const int maxAttempts = 14;
            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                float candS, candLatNorm;
                if (zone == ChunkZone.Origin)
                {
                    candS = Mathf.Lerp(0.01f, 0.15f, NextFloat01());
                    candLatNorm = (NextFloat01() * 2f - 1f) * 0.92f;
                }
                else if (zone == ChunkZone.CenterCrest)
                {
                    // Area-weighted forward distribution puts proportionally more chunks where the wedge widens
                    float areaSample = Mathf.Sqrt(Mathf.Lerp(0.03f, 1.0f, NextFloat01()));
                    candS = Mathf.Lerp(0.13f, 0.96f, areaSample);
                    candLatNorm = (NextFloat01() * 2f - 1f) * 0.74f;
                    float frontCap = EvaluateJaggedFrontExtent(candLatNorm, s.SeedPhase) * 0.96f;
                    if (candS > frontCap) candS = frontCap - NextFloat01() * 0.08f;
                }
                else
                {
                    bool frontFringe = NextFloat01() < 0.36f;
                    if (frontFringe)
                    {
                        candLatNorm = (NextFloat01() * 2f - 1f) * 0.98f;
                        float frontCap = EvaluateJaggedFrontExtent(candLatNorm, s.SeedPhase);
                        candS = Mathf.Clamp(frontCap - NextFloat01() * 0.14f, 0.68f, 1.02f);
                    }
                    else
                    {
                        float areaSample = Mathf.Sqrt(Mathf.Lerp(0.04f, 1.0f, NextFloat01()));
                        candS = Mathf.Lerp(0.10f, 0.94f, areaSample);
                        float sideSign = NextFloat01() < 0.5f ? -1f : 1f;
                        candLatNorm = sideSign * Mathf.Lerp(0.68f, 1.04f, NextFloat01());
                        float frontCap = EvaluateJaggedFrontExtent(candLatNorm, s.SeedPhase);
                        if (candS > frontCap) candS = frontCap;
                    }
                }

                float halfW = EvaluateWedgeHalfWidth(s, candS);
                // Slight organic flank irregularity so side edges never read like ruler-straight lines
                float flankNoise = Mathf.Sin(candS * 11.5f + s.SeedPhase * 0.8f) * 0.08f;
                float latMeters = candLatNorm * halfW * (1f + flankNoise);
                float fwdMeters = candS * s.WedgeLength;
                Vector3 candWorld = s.OriginPos + s.TravelDir * fwdMeters + s.RightDir * latMeters;

                float minGap = float.MaxValue;
                bool clean = true;
                for (int j = 0; j < s.ChunkCount; j++)
                {
                    ref readonly RockChunkSeed other = ref s.Chunks[j];
                    float dx = candWorld.x - other.GroundPos.x;
                    float dz = candWorld.z - other.GroundPos.z;
                    float dist = Mathf.Sqrt(dx * dx + dz * dz);
                    // Preserve deliberate dark crevice gaps between rock pieces
                    float required = (footRadius + other.FootRadius) * 0.80f;
                    float gap = dist - required;
                    if (gap < minGap) minGap = gap;
                    if (gap < 0f)
                    {
                        clean = false;
                        break;
                    }
                }

                if (clean)
                {
                    bestS = candS;
                    bestLatNorm = candLatNorm;
                    bestWorldXZ = candWorld;
                    bestClearance = minGap;
                    break;
                }

                if (minGap > bestClearance)
                {
                    bestClearance = minGap;
                    bestS = candS;
                    bestLatNorm = candLatNorm;
                    bestWorldXZ = candWorld;
                }
            }

            Vector3 groundPos = SampleGround(bestWorldXZ, s.GroundSampler, out Vector3 groundNormal);

            // Height profile rises gently from compact origin toward the broad crest, tapering cleanly at outer flanks
            float axialEnvelope = Mathf.Lerp(0.56f, 1.05f, Mathf.SmoothStep(0.02f, 0.72f, bestS));
            float flankEnvelope = Mathf.Lerp(1.04f, 0.56f, Mathf.Clamp01(Mathf.Abs(bestLatNorm)));
            float finalPeakHeight = Mathf.Min(s.PeakCrestHeight, peakHeight * axialEnvelope * flankEnvelope);

            // Outward fracture push direction: combines lateral burst + forward wave drive + organic yaw jitter
            Vector3 lateralOut = s.RightDir * (Mathf.Abs(bestLatNorm) > 0.08f ? Mathf.Sign(bestLatNorm) * Mathf.Clamp01(Mathf.Abs(bestLatNorm) + 0.25f) : (NextFloat01() * 2f - 1f) * 0.45f);
            Vector3 outwardDir = (s.TravelDir * Mathf.Lerp(0.55f, 1.0f, bestS) + lateralOut * 0.75f).normalized;
            if (outwardDir.sqrMagnitude < 1e-4f) outwardDir = s.TravelDir;

            Vector3 tiltAxis = Vector3.Cross(Vector3.up, outwardDir).normalized;
            if (tiltAxis.sqrMagnitude < 1e-4f) tiltAxis = s.RightDir;

            float triggerJitter = (NextFloat01() - 0.5f) * 0.055f;
            float triggerS = Mathf.Clamp(bestS + triggerJitter, 0.005f, 0.995f);

            ref RockChunkSeed chunk = ref s.Chunks[s.ChunkCount++];
            chunk.GroundPos = groundPos;
            chunk.GroundAlign = Quaternion.FromToRotation(Vector3.up, groundNormal);
            chunk.OutwardDir = outwardDir;
            chunk.TiltAxis = tiltAxis;
            chunk.ForwardNormS = Mathf.Clamp01(bestS);
            chunk.LateralNorm = bestLatNorm;
            chunk.TriggerS = triggerS;
            chunk.TriggerAge01 = SolveTriggerAge01(triggerS);
            chunk.YawDeg = NextFloat01() * 360f;
            chunk.PeakTiltDeg = zone == ChunkZone.Perimeter
                ? Mathf.Lerp(22f, 48f, NextFloat01())
                : isLargeSlab
                    ? Mathf.Lerp(14f, 30f, NextFloat01())
                    : Mathf.Lerp(18f, 40f, NextFloat01());
            chunk.TumbleSpinDeg = (NextFloat01() * 2f - 1f) * (zone == ChunkZone.Perimeter ? 32f : 14f);
            chunk.WidthScale = widthScale;
            chunk.DepthScale = depthScale;
            chunk.PeakHeight = finalPeakHeight;
            chunk.FootRadius = footRadius;
            chunk.SeparateDist = Mathf.Lerp(0.06f, 0.16f, NextFloat01());
            chunk.SpreadDist = s.PeakFrontHalfWidth * settings.SettleSpreadFraction * Mathf.Lerp(0.45f, 1.15f, NextFloat01());
            chunk.ToneShift = Mathf.Lerp(-0.14f, 0.12f, NextFloat01());
            chunk.SettleOrderBias = (NextFloat01() - 0.5f) * 0.06f;
            chunk.MeshSlotIndex = meshSlot;
            chunk.Zone = zone;
            chunk.IsLargeSlab = isLargeSlab;
            chunk.EmergeBurstFired = false;
            chunk.MoteBurstFired = false;
        }

        // -----------------------------------------------------------------------------------------
        // Wave Beat Events (Origin Burst, Trail Dust, Settle Motes)
        // -----------------------------------------------------------------------------------------

        private void StepWaveEvents(WaveSlot s, float u, in SeismicWaveSettings settings)
        {
            // 0%..10% Origin Burst: soft tan base dust puffs + tiny low-hopping pebbles
            if (!s.OriginBurstFired)
            {
                s.OriginBurstFired = true;
                for (int i = 0; i < 5; i++)
                {
                    float ang = (i / 5f) * Mathf.PI * 2f + NextFloat01() * 0.5f;
                    Vector3 offset = s.RightDir * (Mathf.Cos(ang) * s.OriginHalfWidth * 0.85f)
                                   + s.TravelDir * (Mathf.Sin(ang) * 0.30f + 0.18f);
                    Vector3 pos = SampleGround(s.OriginPos + offset, s.GroundSampler, out _) + Vector3.up * 0.16f;
                    Vector3 outVel = (offset.normalized * 0.75f + Vector3.up * 0.24f);
                    SpawnDustPuff(
                        s,
                        pos,
                        outVel,
                        startScale: 0.42f * settings.DustScale,
                        endScale: 1.05f * settings.DustScale,
                        life: s.TotalDuration * Mathf.Lerp(0.32f, 0.46f, NextFloat01()),
                        maxAlpha: settings.DustOpacity * 0.92f);
                }

                int originPebbles = Mathf.Min(8, settings.MaxPopPebbles / 5);
                for (int i = 0; i < originPebbles; i++)
                {
                    float ang = NextFloat01() * Mathf.PI * 2f;
                    Vector3 dir = (s.RightDir * Mathf.Cos(ang) + s.TravelDir * (Mathf.Sin(ang) + 0.35f)).normalized;
                    Vector3 pos = SampleGround(s.OriginPos + dir * (0.25f + NextFloat01() * 0.35f), s.GroundSampler, out _);
                    SpawnPopPebble(
                        s,
                        pos + Vector3.up * 0.08f,
                        dir * Mathf.Lerp(0.9f, 2.2f, NextFloat01()) + Vector3.up * (settings.PebbleHopSpeed * Mathf.Lerp(0.75f, 1.15f, NextFloat01())),
                        scale: Mathf.Lerp(0.06f, 0.12f, NextFloat01()) * settings.ChunkSizeScale,
                        life: s.TotalDuration * Mathf.Lerp(0.32f, 0.52f, NextFloat01()),
                        groundY: pos.y);
                }
                s.NextTrailDustAge = 0.09f;
            }

            // 10%..65%: Soft low tan dust along the chewing front, side flanks, and trailing edge
            if (u >= s.NextTrailDustAge && u <= 0.68f)
            {
                s.NextTrailDustAge = u + 0.055f;
                float frontS = EvaluateWaveFrontS(u);
                float frontHalfW = EvaluateWedgeHalfWidth(s, frontS);

                // Two emergence puffs along left/right front flanks + one trailing-edge low puff
                for (int side = -1; side <= 1; side += 2)
                {
                    float lat = side * frontHalfW * Mathf.Lerp(0.65f, 1.02f, NextFloat01());
                    float fwd = frontS * s.WedgeLength * Mathf.Lerp(0.86f, 1.02f, NextFloat01());
                    Vector3 worldPos = SampleGround(s.OriginPos + s.TravelDir * fwd + s.RightDir * lat, s.GroundSampler, out _);
                    Vector3 driftVel = (s.RightDir * side * 0.65f + s.TravelDir * 0.45f + Vector3.up * 0.22f);
                    // Dust becomes wider and softer as the wave matures toward 60%..80%
                    float settleSoft = Mathf.SmoothStep(0.35f, 0.68f, u);
                    SpawnDustPuff(
                        s,
                        worldPos + Vector3.up * Mathf.Lerp(0.16f, 0.26f, NextFloat01()),
                        driftVel,
                        startScale: Mathf.Lerp(0.48f, 0.72f, settleSoft) * settings.DustScale,
                        endScale: Mathf.Lerp(1.18f, 1.72f, settleSoft) * settings.DustScale,
                        life: s.TotalDuration * Mathf.Lerp(0.28f, 0.42f, NextFloat01()),
                        maxAlpha: settings.DustOpacity * Mathf.Lerp(1.0f, 0.72f, settleSoft));
                }

                // Trailing edge soft dust puff
                float trailS = Mathf.Clamp01(frontS - Mathf.Lerp(0.28f, 0.46f, NextFloat01()));
                float trailHalfW = EvaluateWedgeHalfWidth(s, trailS);
                float trailLat = (NextFloat01() * 2f - 1f) * trailHalfW * 0.85f;
                Vector3 trailPos = SampleGround(s.OriginPos + s.TravelDir * (trailS * s.WedgeLength) + s.RightDir * trailLat, s.GroundSampler, out _);
                SpawnDustPuff(
                    s,
                    trailPos + Vector3.up * 0.14f,
                    s.RightDir * (Mathf.Sign(trailLat) * 0.35f) + Vector3.up * 0.18f,
                    startScale: 0.56f * settings.DustScale,
                    endScale: 1.48f * settings.DustScale,
                    life: s.TotalDuration * Mathf.Lerp(0.26f, 0.38f, NextFloat01()),
                    maxAlpha: settings.DustOpacity * 0.68f);
            }

            // 62%..82%: Release faint pale dust motes that linger briefly during 80%..100% dissipation
            if (!s.SettleMotesFired && u >= 0.64f)
            {
                s.SettleMotesFired = true;
                int moteCount = 16;
                for (int i = 0; i < moteCount; i++)
                {
                    float ms = Mathf.Lerp(0.28f, 0.98f, NextFloat01());
                    float halfW = EvaluateWedgeHalfWidth(s, ms);
                    float lat = (NextFloat01() * 2f - 1f) * halfW * 1.05f;
                    Vector3 worldPos = SampleGround(s.OriginPos + s.TravelDir * (ms * s.WedgeLength) + s.RightDir * lat, s.GroundSampler, out _);
                    SpawnDustMote(
                        s,
                        worldPos + Vector3.up * Mathf.Lerp(0.08f, 0.34f, NextFloat01()),
                        new Vector3((NextFloat01() - 0.5f) * 0.32f, Mathf.Lerp(0.18f, 0.44f, NextFloat01()), (NextFloat01() - 0.5f) * 0.32f),
                        startScale: Mathf.Lerp(0.08f, 0.15f, NextFloat01()) * settings.DustScale,
                        endScale: Mathf.Lerp(0.12f, 0.22f, NextFloat01()) * settings.DustScale,
                        life: s.TotalDuration * Mathf.Lerp(0.26f, 0.35f, NextFloat01()),
                        maxAlpha: settings.MoteOpacity * Mathf.Lerp(0.70f, 1.0f, NextFloat01()));
                }
            }
        }

        // -----------------------------------------------------------------------------------------
        // Main Rock Chunk Stepping (5-Stage Timeline + Two-Mass Leading Crest / Gap / Trailing Mass)
        // -----------------------------------------------------------------------------------------

        private void StepChunksAndQueueInstances(
            WaveSlot s,
            float u,
            in SeismicWaveSettings settings,
            bool isPrimary,
            ref int totalMain,
            ref int totalLarge,
            ref int totalSmall,
            ref float maxElev,
            ref float visMinS,
            ref float visMaxS,
            ref float visFrontMaxLat,
            ref float visOriginMaxLat,
            ref float crestSum, ref int crestCnt,
            ref float gapSum, ref int gapCnt,
            ref float trailSum, ref int trailCnt)
        {
            float frontS = EvaluateWaveFrontS(u);

            // Two-mass traveling wave envelope active cleanly through 35%..60%:
            //   - Leading crest sits directly behind the advancing front
            //   - Brief dark gap/trough sits behind the leading crest
            //   - Trailing rubble mass sits behind the gap and settles earlier than the front
            float gapEnvelope = Mathf.SmoothStep(0.30f, 0.40f, u) * (1f - Mathf.SmoothStep(0.56f, 0.65f, u));
            float crestCenterS = frontS - 0.13f;
            float gapCenterS = frontS - 0.34f;
            float trailCenterS = frontS - 0.54f;

            // Global 60%..80% spread-and-flatten envelope
            float spread01 = Mathf.SmoothStep(0.58f, 0.80f, u);

            for (int i = 0; i < s.ChunkCount; i++)
            {
                ref RockChunkSeed c = ref s.Chunks[i];
                if (u < c.TriggerAge01) continue;

                // Fire emergence dust & perimeter popping pebbles right as this rock breaks out of the floor
                if (!c.EmergeBurstFired)
                {
                    c.EmergeBurstFired = true;
                    bool shouldPopPebble = (c.Zone == ChunkZone.Perimeter && NextFloat01() < 0.72f)
                                        || (c.Zone == ChunkZone.CenterCrest && NextFloat01() < 0.24f);
                    if (shouldPopPebble && u < 0.65f)
                    {
                        Vector3 popVel = c.OutwardDir * Mathf.Lerp(0.85f, 2.35f, NextFloat01())
                                       + Vector3.up * (settings.PebbleHopSpeed * Mathf.Lerp(0.68f, 1.15f, NextFloat01()));
                        // Keep tiny scattered pebbles alive briefly into 80%..97% dissipation
                        float remainLife = Mathf.Max(0.18f, (0.96f - u) * s.TotalDuration * Mathf.Lerp(0.55f, 0.98f, NextFloat01()));
                        SpawnPopPebble(
                            s,
                            c.GroundPos + Vector3.up * 0.10f,
                            popVel,
                            scale: Mathf.Lerp(0.055f, 0.125f, NextFloat01()) * settings.ChunkSizeScale,
                            life: remainLife,
                            groundY: c.GroundPos.y);
                    }

                    if (c.Zone == ChunkZone.CenterCrest && NextFloat01() < 0.20f && u <= 0.62f)
                    {
                        SpawnDustPuff(
                            s,
                            c.GroundPos + Vector3.up * 0.15f,
                            c.OutwardDir * 0.45f + Vector3.up * 0.20f,
                            startScale: 0.40f * settings.DustScale,
                            endScale: 1.05f * settings.DustScale,
                            life: s.TotalDuration * Mathf.Lerp(0.24f, 0.36f, NextFloat01()),
                            maxAlpha: settings.DustOpacity * 0.78f);
                    }
                }

                // Rear-to-front progressive settle & dissipate:
                //   - Rear chunks (s ~ 0.0) begin settling around 34% and vanish by ~68%
                //   - Mid chunks (s ~ 0.5) begin settling around 54% and vanish by ~84%
                //   - Front chunks (s ~ 1.0) spread & settle through 60%..80% and vanish cleanly by ~89% (large) / ~93% (small)
                float settleStart = Mathf.Lerp(0.32f, 0.61f, c.ForwardNormS) + c.SettleOrderBias;
                float disappearEnd = c.IsLargeSlab
                    ? Mathf.Lerp(0.66f, 0.89f, c.ForwardNormS) + c.SettleOrderBias * 0.5f
                    : Mathf.Lerp(0.70f, 0.93f, c.ForwardNormS) + c.SettleOrderBias * 0.5f;
                disappearEnd = Mathf.Clamp(disappearEnd, settleStart + 0.14f, 0.95f);

                if (u >= disappearEnd) continue;

                // Release faint pale dust mote as chunk finishes settling
                if (!c.MoteBurstFired && u >= settleStart + 0.10f && NextFloat01() < 0.18f)
                {
                    c.MoteBurstFired = true;
                    SpawnDustMote(
                        s,
                        c.GroundPos + Vector3.up * 0.14f,
                        new Vector3((NextFloat01() - 0.5f) * 0.25f, Mathf.Lerp(0.16f, 0.38f, NextFloat01()), (NextFloat01() - 0.5f) * 0.25f),
                        startScale: Mathf.Lerp(0.07f, 0.13f, NextFloat01()) * settings.DustScale,
                        endScale: Mathf.Lerp(0.12f, 0.20f, NextFloat01()) * settings.DustScale,
                        life: Mathf.Max(0.12f, (0.99f - u) * s.TotalDuration),
                        maxAlpha: settings.MoteOpacity * 0.85f);
                }

                // 1. Crisp low emergence pop (0..0.09 normalized age after trigger)
                float emerge01 = Mathf.Clamp01((u - c.TriggerAge01) / 0.085f);
                float popCurve = OvershootEaseOut(emerge01, 1.12f);

                // 2. Two-mass leading crest + brief dark gap + trailing rubble mass modulation
                float distGap = (c.ForwardNormS - gapCenterS) / 0.095f;
                float gapBell = Mathf.Exp(-distGap * distGap);
                float gapDip = gapBell * gapEnvelope * settings.CrestGapStrength;

                float distCrest = (c.ForwardNormS - crestCenterS) / 0.22f;
                float crestBoost = Mathf.Exp(-distCrest * distCrest) * Mathf.SmoothStep(0.16f, 0.36f, u) * (1f - spread01 * 0.65f);

                float distTrail = (c.ForwardNormS - trailCenterS) / 0.20f;
                float trailHold = Mathf.Exp(-distTrail * distTrail) * gapEnvelope * 0.28f;

                // 3. Two-phase settle & sink curve:
                //    First lowers into a low scattered rubble patch (60%..80%), then sinks cleanly to zero (80%..100%)
                float settleNorm = Mathf.InverseLerp(settleStart, disappearEnd, u);
                float flattenHeight = Mathf.Lerp(1.0f, 0.34f, Mathf.SmoothStep(0.0f, 0.58f, settleNorm));
                float sinkScale = 1.0f - Mathf.SmoothStep(0.56f, 1.0f, settleNorm);
                if (sinkScale <= 0.015f) continue;

                // Combine height: low ground-hugging rubble wave, boosted along leading crest, dipped cleanly in brief dark gap
                float massHeightMul = (0.76f + 0.32f * crestBoost + trailHold) * (1f - 0.80f * gapDip);
                float curHeight = c.PeakHeight * popCurve * massHeightMul * flattenHeight * sinkScale;
                if (curHeight <= 0.015f) continue;

                // Horizontal footprint scale contracts briefly inside the dark gap so dark floor shows between masses
                float gapShrinkXZ = 1f - 0.44f * gapDip;
                float emergeXZ = Mathf.Lerp(0.58f, 1.0f, Mathf.SmoothStep(0f, 0.55f, emerge01));
                float dissipateXZ = Mathf.Lerp(1.0f, 0.22f, Mathf.SmoothStep(0.62f, 1.0f, settleNorm));
                float sx = c.WidthScale * emergeXZ * gapShrinkXZ * dissipateXZ;
                float sz = c.DepthScale * emergeXZ * gapShrinkXZ * dissipateXZ;

                // Separation under pressure + brief fore/aft parting around the dark gap + 60%..80% outward settle spread
                float gapPartSign = c.ForwardNormS >= gapCenterS ? 1f : -1f;
                float gapPartPush = gapPartSign * gapDip * 0.16f;
                float frontSpreadWeight = Mathf.SmoothStep(0.45f, 0.88f, c.ForwardNormS);
                float spreadOffset = spread01 * frontSpreadWeight * c.SpreadDist;
                Vector3 horizOffset = c.OutwardDir * (c.SeparateDist * popCurve + spreadOffset)
                                    + s.TravelDir * gapPartPush;

                // Sink slightly into floor during late dissipation and inside the brief gap trough
                float sinkDipY = Mathf.Lerp(0f, -0.14f, Mathf.SmoothStep(0.58f, 1.0f, settleNorm)) - gapDip * 0.10f;
                Vector3 worldPos = c.GroundPos + horizOffset + Vector3.up * sinkDipY;

                // Tilt & slight tumble: tilts outward as ground buckles, then relaxes flatter as rubble settles
                float tiltFactor = popCurve * Mathf.Lerp(1.0f, 0.42f, Mathf.SmoothStep(0.05f, 0.72f, settleNorm)) * (1f - 0.35f * gapDip);
                float curTiltDeg = c.PeakTiltDeg * tiltFactor;
                float curYawDeg = c.YawDeg + c.TumbleSpinDeg * Mathf.SmoothStep(0f, 0.75f, u - c.TriggerAge01);

                Quaternion rot = Quaternion.AngleAxis(curTiltDeg, c.TiltAxis) * c.GroundAlign * Quaternion.Euler(0f, curYawDeg, 0f);
                Vector3 scale = new(sx, curHeight, sz);

                // Note: Pebble meshes are centered vertically [-0.36..+0.36]; lift their pivot so they sit grounded, not sunken
                if (c.MeshSlotIndex >= GeoRockMeshKit.SlabVariantCount + GeoRockMeshKit.RubbleVariantCount)
                {
                    worldPos += Vector3.up * (curHeight * 0.34f);
                }

                QueueRockInstance(c.MeshSlotIndex, Matrix4x4.TRS(worldPos, rot, scale), c.ToneShift);

                totalMain++;
                if (c.IsLargeSlab) totalLarge++;
                else totalSmall++;
                if (curHeight > maxElev) maxElev = curHeight;

                if (isPrimary)
                {
                    if (c.ForwardNormS < visMinS) visMinS = c.ForwardNormS;
                    if (c.ForwardNormS > visMaxS) visMaxS = c.ForwardNormS;

                    Vector3 rel = worldPos - s.OriginPos;
                    float absLat = Mathf.Abs(Vector3.Dot(rel, s.RightDir)) + Mathf.Max(sx, sz) * 0.45f;
                    if (c.ForwardNormS <= 0.20f && absLat > visOriginMaxLat) visOriginMaxLat = absLat;
                    if (c.ForwardNormS >= Mathf.Max(0.22f, frontS - 0.32f) && absLat > visFrontMaxLat) visFrontMaxLat = absLat;

                    // Measure leading crest vs mid gap vs trailing mass elevations for live verification
                    if (Mathf.Abs(c.ForwardNormS - crestCenterS) <= 0.14f)
                    {
                        crestSum += curHeight;
                        crestCnt++;
                    }
                    else if (Mathf.Abs(c.ForwardNormS - gapCenterS) <= 0.08f)
                    {
                        gapSum += curHeight;
                        gapCnt++;
                    }
                    else if (c.ForwardNormS < gapCenterS - 0.08f && c.ForwardNormS >= 0.10f)
                    {
                        trailSum += curHeight;
                        trailCnt++;
                    }
                }
            }
        }

        // -----------------------------------------------------------------------------------------
        // Tiny Low-Hopping Pebbles & Soft Tan Dust / Lingering Pale Motes
        // -----------------------------------------------------------------------------------------

        private void StepPebblesAndQueueInstances(WaveSlot s, float dt, float waveAge01, ref int activeCount)
        {
            const float gravity = 15.5f;
            float endFade = 1f - Mathf.SmoothStep(0.88f, 0.99f, waveAge01);

            for (int i = 0; i < s.Pebbles.Length; i++)
            {
                ref PopPebble p = ref s.Pebbles[i];
                if (!p.Active) continue;

                p.Age += dt;
                if (p.Age >= p.Life || endFade <= 0.01f)
                {
                    p.Active = false;
                    continue;
                }

                p.Vel.y -= gravity * dt;
                p.Pos += p.Vel * dt;

                float floorY = p.GroundY + p.Scale * 0.35f;
                if (p.Pos.y <= floorY)
                {
                    p.Pos.y = floorY;
                    if (p.Vel.y < -0.55f)
                    {
                        p.Vel.y = -p.Vel.y * 0.24f;
                        p.Vel.x *= 0.52f;
                        p.Vel.z *= 0.52f;
                    }
                    else
                    {
                        p.Vel.y = 0f;
                        p.Vel.x *= Mathf.Exp(-9f * dt);
                        p.Vel.z *= Mathf.Exp(-9f * dt);
                    }
                }

                float speedSq = p.Vel.sqrMagnitude;
                if (speedSq > 0.02f)
                {
                    p.Rot = Quaternion.Euler(p.AngularVelDeg * dt) * p.Rot;
                }

                float life01 = Mathf.Clamp01(p.Age / p.Life);
                float shrink = (1f - Mathf.SmoothStep(0.68f, 1.0f, life01)) * endFade;
                float sc = p.Scale * shrink;
                if (sc <= 0.008f) continue;

                int variantSlot = GeoRockMeshKit.SlabVariantCount + GeoRockMeshKit.RubbleVariantCount + p.PebbleVariant;
                QueueRockInstance(variantSlot, Matrix4x4.TRS(p.Pos, p.Rot, Vector3.one * sc), p.ToneShift);
                activeCount++;
            }
        }

        private static void StepDustArray(DustParticle[] arr, float dt, float waveAge01, bool isMote, ref int activeCount)
        {
            float tailFade = isMote
                ? 1f - Mathf.SmoothStep(0.92f, 1.00f, waveAge01)
                : 1f - Mathf.SmoothStep(0.76f, 0.94f, waveAge01);

            for (int i = 0; i < arr.Length; i++)
            {
                ref DustParticle d = ref arr[i];
                if (!d.Active) continue;

                d.Age += dt;
                if (d.Age >= d.Life || tailFade <= 0.01f)
                {
                    d.Active = false;
                    continue;
                }

                d.Pos += d.Vel * dt;
                float drag = isMote ? 1.8f : 3.2f;
                d.Vel *= Mathf.Exp(-drag * dt);
                activeCount++;
            }
        }

        private void SpawnPopPebble(WaveSlot s, Vector3 pos, Vector3 vel, float scale, float life, float groundY)
        {
            int idx = s.PebbleCursor++ % s.Pebbles.Length;
            ref PopPebble p = ref s.Pebbles[idx];
            p.Active = true;
            p.Pos = pos;
            p.Vel = vel;
            p.Rot = Quaternion.Euler(NextFloat01() * 360f, NextFloat01() * 360f, NextFloat01() * 360f);
            p.AngularVelDeg = new Vector3(
                (NextFloat01() - 0.5f) * 320f,
                (NextFloat01() - 0.5f) * 320f,
                (NextFloat01() - 0.5f) * 320f);
            p.Scale = scale;
            p.Age = 0f;
            p.Life = Mathf.Max(0.16f, life);
            p.GroundY = groundY;
            p.ToneShift = Mathf.Lerp(-0.12f, 0.14f, NextFloat01());
            p.PebbleVariant = NextInt(0, GeoRockMeshKit.PebbleVariantCount);
        }

        private void SpawnDustPuff(WaveSlot s, Vector3 pos, Vector3 vel, float startScale, float endScale, float life, float maxAlpha)
        {
            int idx = s.DustCursor++ % s.DustPuffs.Length;
            ref DustParticle d = ref s.DustPuffs[idx];
            d.Active = true;
            d.IsMote = false;
            d.Pos = pos;
            d.Vel = vel;
            d.Age = 0f;
            d.Life = Mathf.Max(0.18f, life);
            d.StartScale = startScale;
            d.EndScale = endScale;
            d.MaxAlpha = maxAlpha;
            d.Seed = NextFloat01() * 31.7f;
            d.SpinDeg = (NextFloat01() - 0.5f) * 58f;
        }

        private void SpawnDustMote(WaveSlot s, Vector3 pos, Vector3 vel, float startScale, float endScale, float life, float maxAlpha)
        {
            int idx = s.MoteCursor++ % s.DustMotes.Length;
            ref DustParticle d = ref s.DustMotes[idx];
            d.Active = true;
            d.IsMote = true;
            d.Pos = pos;
            d.Vel = vel;
            d.Age = 0f;
            d.Life = Mathf.Max(0.15f, life);
            d.StartScale = startScale;
            d.EndScale = endScale;
            d.MaxAlpha = maxAlpha;
            d.Seed = NextFloat01() * 53.1f;
            d.SpinDeg = (NextFloat01() - 0.5f) * 40f;
        }

        // -----------------------------------------------------------------------------------------
        // Rendering (GPU-Instanced Matte Stone + Soft Tan Dust / Pale Motes)
        // -----------------------------------------------------------------------------------------

        private void ClearInstanceCounters()
        {
            for (int v = 0; v < TotalRockVariants; v++)
            {
                rockCounts[v] = 0;
            }
        }

        private void QueueRockInstance(int variantSlot, Matrix4x4 matrix, float toneShift)
        {
            if (variantSlot < 0 || variantSlot >= TotalRockVariants) return;
            int idx = rockCounts[variantSlot];
            if (idx >= MaxInstanceBatch) return;

            rockMatrices[variantSlot][idx] = matrix;
            rockZeroFlashes[variantSlot][idx] = 0f;
            rockZeroCracks[variantSlot][idx] = 0f;
            rockTones[variantSlot][idx] = toneShift;
            rockCounts[variantSlot] = idx + 1;
        }

        private void RenderRockInstances(int layer)
        {
            if (rockMaterial == null || rockMeshes == null) return;

            int pebbleStart = GeoRockMeshKit.SlabVariantCount + GeoRockMeshKit.RubbleVariantCount;
            for (int v = 0; v < TotalRockVariants; v++)
            {
                int count = rockCounts[v];
                Mesh mesh = rockMeshes[v];
                if (count <= 0 || mesh == null) continue;

                MaterialPropertyBlock block = rockBlocks[v];
                block.SetFloatArray(AscendFlashId, rockZeroFlashes[v]);
                block.SetFloatArray(CrackGlowId, rockZeroCracks[v]);
                block.SetFloatArray(ToneShiftId, rockTones[v]);

                var rp = new RenderParams(rockMaterial)
                {
                    matProps = block,
                    layer = layer,
                    shadowCastingMode = v < pebbleStart ? ShadowCastingMode.On : ShadowCastingMode.Off,
                    receiveShadows = true
                };
                Graphics.RenderMeshInstanced(rp, mesh, 0, rockMatrices[v], count);
            }
        }

        private void RenderDustAndMotes(in SeismicWaveSettings settings, Camera activeCam, int layer)
        {
            if (dustMaterial == null || activeCam == null || meshKit == null || meshKit.BillboardQuadMesh == null) return;

            Quaternion camRot = activeCam.transform.rotation;
            var rp = new RenderParams(dustMaterial)
            {
                matProps = dustBlock,
                layer = layer,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false
            };

            for (int sIdx = 0; sIdx < MaxSlots; sIdx++)
            {
                WaveSlot s = slots[sIdx];
                if (!s.Active) continue;

                float waveAge01 = Mathf.Clamp01(s.ElapsedSec / Mathf.Max(0.05f, s.TotalDuration));

                // 1. Low translucent warm-tan dust puffs (softer & wider in 60%..80% settle phase)
                float puffTailFade = 1f - Mathf.SmoothStep(0.76f, 0.94f, waveAge01);
                for (int i = 0; i < s.DustPuffs.Length; i++)
                {
                    ref DustParticle dp = ref s.DustPuffs[i];
                    if (!dp.Active) continue;

                    float t = Mathf.Clamp01(dp.Age / dp.Life);
                    float easeOut = 1f - (1f - t) * (1f - t);
                    float scale = Mathf.Lerp(dp.StartScale, dp.EndScale, easeOut);
                    float alpha = dp.MaxAlpha * Mathf.SmoothStep(0f, 0.16f, t) * (1f - Mathf.SmoothStep(0.30f, 1.0f, t)) * puffTailFade;
                    if (alpha <= 0.008f) continue;

                    dustBlock.SetColor(DustHiColorId, settings.DustHiColor);
                    dustBlock.SetColor(DustLoColorId, settings.DustLoColor);
                    dustBlock.SetFloat(DustAlphaId, alpha);
                    dustBlock.SetFloat(DustClipId, Mathf.SmoothStep(0.20f, 1.0f, t) * 0.78f);
                    dustBlock.SetFloat(DustSeedId, dp.Seed);
                    dustBlock.SetFloat(DustEffectTimeId, dp.Age * 1.15f);
                    dustBlock.SetFloat(DustStyleId, 0f);

                    Quaternion rot = camRot * Quaternion.Euler(0f, 0f, dp.SpinDeg * t);
                    Graphics.RenderMesh(rp, meshKit.BillboardQuadMesh, 0, Matrix4x4.TRS(dp.Pos, rot, Vector3.one * scale));
                }

                // 2. Faint lingering pale dust motes (visible briefly during 70%..100% dissipation)
                float moteTailFade = 1f - Mathf.SmoothStep(0.90f, 1.00f, waveAge01);
                for (int i = 0; i < s.DustMotes.Length; i++)
                {
                    ref DustParticle dm = ref s.DustMotes[i];
                    if (!dm.Active) continue;

                    float t = Mathf.Clamp01(dm.Age / dm.Life);
                    float scale = Mathf.Lerp(dm.StartScale, dm.EndScale, t);
                    float alpha = dm.MaxAlpha * Mathf.SmoothStep(0f, 0.20f, t) * (1f - Mathf.SmoothStep(0.45f, 1.0f, t)) * moteTailFade;
                    if (alpha <= 0.008f) continue;

                    dustBlock.SetColor(DustHiColorId, settings.MoteColor);
                    dustBlock.SetColor(DustLoColorId, settings.DustHiColor);
                    dustBlock.SetFloat(DustAlphaId, alpha);
                    dustBlock.SetFloat(DustClipId, Mathf.Lerp(0.18f, 0.82f, t));
                    dustBlock.SetFloat(DustSeedId, dm.Seed);
                    dustBlock.SetFloat(DustEffectTimeId, dm.Age * 0.85f);
                    dustBlock.SetFloat(DustStyleId, 0f);

                    Quaternion rot = camRot * Quaternion.Euler(0f, 0f, dm.SpinDeg * t);
                    Graphics.RenderMesh(rp, meshKit.BillboardQuadMesh, 0, Matrix4x4.TRS(dm.Pos, rot, Vector3.one * scale));
                }
            }
        }

        // -----------------------------------------------------------------------------------------
        // Resource Management & Utilities
        // -----------------------------------------------------------------------------------------

        private void EnsureResources(in SeismicWaveSettings settings)
        {
            if (dustBlock == null)
            {
                dustBlock = new MaterialPropertyBlock();
            }
            for (int v = 0; v < TotalRockVariants; v++)
            {
                if (rockBlocks[v] == null) rockBlocks[v] = new MaterialPropertyBlock();
            }

            if (meshKit == null)
            {
                meshKit = new GeoRockMeshKit();
                rockMeshes = new Mesh[TotalRockVariants];
                int dst = 0;
                for (int i = 0; i < GeoRockMeshKit.SlabVariantCount; i++) rockMeshes[dst++] = meshKit.SlabMeshes[i];
                for (int i = 0; i < GeoRockMeshKit.RubbleVariantCount; i++) rockMeshes[dst++] = meshKit.RubbleMeshes[i];
                for (int i = 0; i < GeoRockMeshKit.PebbleVariantCount; i++) rockMeshes[dst++] = meshKit.PebbleMeshes[i];
            }

            if (rockMaterial == null)
            {
                Shader sh = Shader.Find("Stylized/Geo Rock Lit") ?? Shader.Find("Stylized/World Toon Lit");
                if (sh != null)
                {
                    rockMaterial = new Material(sh)
                    {
                        name = "Runtime_SeismicWave_MatteStone",
                        enableInstancing = true
                    };
                }
            }

            if (dustMaterial == null)
            {
                Shader sh = Shader.Find("Stylized/Locomotion Dust");
                if (sh != null)
                {
                    dustMaterial = new Material(sh)
                    {
                        name = "Runtime_SeismicWave_WarmTanDust"
                    };
                }
            }

            if (rockMaterial != null)
            {
                rockMaterial.SetColor(BaseColorId, settings.StoneLitColor);
                rockMaterial.SetColor(ShadowTintId, settings.StoneShadowTint);
                rockMaterial.SetFloat(BandSoftnessId, 0.085f);
                rockMaterial.SetColor(EdgeHighlightColorId, settings.BevelEdgeColor);
                rockMaterial.SetFloat(EdgeHighlightStrengthId, settings.BevelEdgeStrength);
                rockMaterial.SetFloat(RimStrengthId, 0.04f);
                rockMaterial.SetColor(BaseDustColorId, settings.BaseDustColor);
                rockMaterial.SetFloat(BaseDustStrengthId, 0.42f);
                rockMaterial.SetFloat(BaseAoStrengthId, settings.BaseAoStrength);
                // Hard-locked zero emissive: no lava, no glowing cracks, no incandescent flashes
                rockMaterial.SetColor(EmberColorId, Color.black);
                rockMaterial.SetColor(AscendFlashColorId, Color.black);
            }
        }

        private int SelectSlot()
        {
            for (int i = 0; i < MaxSlots; i++)
            {
                if (!slots[i].Active) return i;
            }
            return nextSlotCursor++ % MaxSlots;
        }

        private static void ResetSlot(WaveSlot s)
        {
            s.Active = false;
            s.ElapsedSec = 0f;
            s.ChunkCount = 0;
            s.PebbleCursor = 0;
            s.DustCursor = 0;
            s.MoteCursor = 0;
            s.OriginBurstFired = false;
            s.SettleMotesFired = false;
            s.NextTrailDustAge = 0f;
            for (int i = 0; i < s.Pebbles.Length; i++) s.Pebbles[i].Active = false;
            for (int i = 0; i < s.DustPuffs.Length; i++) s.DustPuffs[i].Active = false;
            for (int i = 0; i < s.DustMotes.Length; i++) s.DustMotes[i].Active = false;
        }

        private static Vector3 SampleGround(Vector3 pos, GroundSampleFunc sampler, out Vector3 normal)
        {
            if (sampler != null && sampler(pos, 1f, out Vector3 pt, out Vector3 n))
            {
                normal = n.sqrMagnitude > 0.1f ? n.normalized : Vector3.up;
                return pt;
            }
            normal = Vector3.up;
            return pos;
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

        private float NextFloat01()
        {
            uint x = rngState;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            rngState = x == 0u ? 0x5E15A1C3u : x;
            return (rngState & 0x00FFFFFFu) / 16777215f;
        }

        private int NextInt(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive) return minInclusive;
            return minInclusive + Mathf.Min(maxExclusive - minInclusive - 1, (int)(NextFloat01() * (maxExclusive - minInclusive)));
        }

        private static void SafeDestroy(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }
    }
}
