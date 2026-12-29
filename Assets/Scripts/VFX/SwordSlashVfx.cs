using System.Collections.Generic;
using EtherealStar.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Parameter payload passed to <see cref="SwordSlashVfx.PlaySlash"/> by any humanoid NPC,
    /// boss, or player sword combat controller for the character-local Main Swing Slash.
    /// Orientation and shape are driven strictly by character-local attack space (never camera direction).
    /// </summary>
    public struct SwordSlashRequest
    {
        public Transform AnchorTransform;
        public Vector3 WorldOriginFallback;
        public Quaternion WorldRotationFallback;
        public Vector3 LocalOriginOffset;
        public Vector3 LocalPlaneEuler;
        public Vector3 LocalScaleOverride;
        public SwordSlashDirectionProfile DirectionProfile;
        public bool MirrorDirection;
        public int SwingId;
        public float Radius;
        public float DurationSec;
        public bool Clockwise;
        public SwordSlashSettings Settings;
    }

    /// <summary>
    /// Shares one character-local arc pool across attack presets and rendering variants.
    /// Classic uses wind, brush and edge layers. Custom strokes use the main renderer alone.
    /// Brush flecks and Classic sparks have separate batches. Contacts belong to HitConfirmedSlashVfx.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(165)]
    [AddComponentMenu("Ethereal Star/VFX/Sword Slash VFX")]
    public sealed class SwordSlashVfx : MonoBehaviour
    {
        public const string ShaderMainName = "Stylized/Slash Main";
        public const string ShaderEdgeName = "Stylized/Slash Edge";
        public const string ShaderWindName = "Stylized/Slash Wind";
        public const string ShaderSparkName = "Stylized/Slash Spark";
        public const string ShaderImpactName = "Stylized/Slash Impact";

        private const int MaxActiveSlashes = 6;
        private const int MaxSparksPerSlash = 36;
        private const int MaxActiveSparks = 144;

        // Layer offsets along arc plane normal (+Y in local XZ swing plane) matching spec z = -0.01 / 0 / +0.01 / +0.02 / +0.03
        private const float WindPlaneOffset = -0.01f;
        private const float MainPlaneOffset = 0.00f;
        private const float EdgePlaneOffset = 0.01f;
        private const float SparkPlaneOffset = 0.02f;
        private const float ImpactPlaneOffset = 0.03f;

        private static readonly int PropAge = Shader.PropertyToID("_Age");
        private static readonly int PropSweep = Shader.PropertyToID("_Sweep");
        private static readonly int PropPhase = Shader.PropertyToID("_Phase");
        private static readonly int PropMainTex = Shader.PropertyToID("_MainTex");
        private static readonly int PropEdgeTex = Shader.PropertyToID("_EdgeTex");
        private static readonly int PropNoiseTex = Shader.PropertyToID("_NoiseTex");
        private static readonly int PropColor = Shader.PropertyToID("_Color");
        private static readonly int PropOffset = Shader.PropertyToID("_Offset");
        private static readonly int PropErosion = Shader.PropertyToID("_Erosion");
        private static readonly int PropHdrIntensity = Shader.PropertyToID("_HDRIntensity");
        private static readonly int PropEdgeFade = Shader.PropertyToID("_EdgeFade");
        private static readonly int PropWindColor = Shader.PropertyToID("_WindColor");
        private static readonly int PropOffsetWind = Shader.PropertyToID("_OffsetWind");
        private static readonly int PropErosionWind = Shader.PropertyToID("_ErosionWind");
        private static readonly int PropWindAlpha = Shader.PropertyToID("_WindAlpha");
        private static readonly int PropSparkIntensity = Shader.PropertyToID("_SparkIntensity");
        private static readonly int PropImpactAlpha = Shader.PropertyToID("_ImpactAlpha");
        private static readonly int PropSeed = Shader.PropertyToID("_Seed");
        private static readonly int PropTipTaperLength = Shader.PropertyToID("_TipTaperLength");
        private static readonly int PropTipBreakupStrength = Shader.PropertyToID("_TipBreakupStrength");
        private static readonly int PropTipSoftness = Shader.PropertyToID("_TipSoftness");

        private struct ScheduledSpark
        {
            public bool Spawned;
            public float SpawnAgeNorm;
            public float ArcT;
            public float RadialJitter;
            public float Speed;
            public float RadialSplay;
            public float Length;
            public float Width;
            public float LifeSec;
        }

        private struct ActiveSlash
        {
            public bool Alive;
            public Transform Anchor;
            public int SwingId;
            public SwordSlashDirectionProfile DirectionProfile;
            public Vector3 LocalOffset;
            public Quaternion LocalPlaneRot;
            public Vector3 LocalShapeScale;
            public Vector3 WorldPos;
            public Quaternion WorldRot;
            public float Radius;
            public bool Clockwise;
            public float Elapsed;
            public float TotalLifetime;
            public bool HitYielded;
            public float YieldOpacity;
            public float Seed;
            public SwordSlashSettings Settings;
            public float SweepFraction; // zero selects the Classic layers
            public bool UsesStroke => SweepFraction > 0f;
            public SwordSlashFlecks.Emission Flecks;
            public int ScheduledSparkCount;
            public ScheduledSpark[] Schedule;

            public Transform WindTransform;
            public MeshFilter WindFilter;
            public MeshRenderer WindRenderer;
            public Material WindMat;

            public Transform MainTransform;
            public MeshFilter MainFilter;
            public MeshRenderer MainRenderer;
            public Material MainMat;

            public Transform EdgeTransform;
            public MeshFilter EdgeFilter;
            public MeshRenderer EdgeRenderer;
            public Material EdgeMat;

            public bool ImpactShownThisPlay;
            public SwordSlashImpactSample LastImpactSample;
            public Transform ImpactTransform;
            public MeshFilter ImpactFilter;
            public MeshRenderer ImpactRenderer;
            public Material ImpactMat;
        }

        private struct ActiveSpark
        {
            public bool Alive;
            public Vector3 WorldPos;
            public Vector3 VelocityWS;
            public Vector3 PlaneNormalWS;
            public float Length;
            public float Width;
            public float Elapsed;
            public float Duration;
            public Color Color;
            public float Intensity;
        }

        [Tooltip("Overrides every attack preset on this actor, starting on the next swing. Clear to use each preset's variant.")]
        [SerializeField] private SwordSlashVariant variantOverride;
        public SwordSlashVariant VariantOverride { get => variantOverride; set => variantOverride = value; }

        [Header("Preset & Material Templates")]
        [SerializeField] private SwordSlashVfxPreset defaultPreset;
        [SerializeField] private Material mainMaterialTemplate;
        [SerializeField] private Material edgeMaterialTemplate;
        [SerializeField] private Material windMaterialTemplate;
        [SerializeField] private Material sparkMaterialTemplate;
        [SerializeField] private Material impactMaterialTemplate;

        [Header("Character-Local Motion Controls")]
        [Tooltip("When true, Main Swing Slash stays anchored in character-local space throughout its swing lifetime (respecting character facing, never camera space).")]
        [SerializeField] private bool trackCharacterLocalSpace = true;
        [Tooltip("Keep false so Main Swing Slash renders Steps 1-6 only (arc + HDR edge + wind + sparks). The Step 7 impact line belongs exclusively to HitConfirmedSlashVfx on confirmed hits.")]
        [SerializeField] private bool allowImpactLineOnSwing = false;
        [Tooltip("Optional opacity multiplier for the main swing brush stroke (default 1.0 preserves approved slash look).")]
        [Range(0.15f, 1.0f)] [SerializeField] private float swingOpacityMultiplier = 1.0f;
        [Tooltip("Optional HDR edge multiplier for the swing leading edge (default 1.0 preserves approved slash look).")]
        [Range(0.20f, 1.5f)] [SerializeField] private float swingEdgeIntensityMultiplier = 1.0f;
        [Tooltip("Applies a clean smooth opacity fade-in and fade-out envelope across the Main Slash lifetime so it appears and disappears cleanly without harsh cutoffs.")]
        [SerializeField] private bool smoothAppearDisappearFade = true;

        [Header("Optional Hit-Confirmation Visual Yield")]
        [Tooltip("Optional: when enabled, subtly ducks Main Swing opacity on confirmed hit so Hit-Confirmed Slash dominates. Off by default to preserve approved Main Swing Slash visuals.")]
        [SerializeField] private bool yieldVisibilityOnConfirmedHit = false;
        [Range(0.10f, 1.0f)] [SerializeField] private float hitYieldOpacityFactor = 0.45f;
        [Range(1.0f, 3.0f)] [SerializeField] private float hitYieldFadeSpeedMultiplier = 1.65f;

        private readonly ActiveSlash[] slashes = new ActiveSlash[MaxActiveSlashes];
        private readonly ActiveSpark[] sparks = new ActiveSpark[MaxActiveSparks];
        private readonly List<SwordSlashFlecks> fleckBatches = new();

        private readonly Vector3[] sparkVerts = new Vector3[MaxActiveSparks * 4];
        private readonly Vector2[] sparkUvs = new Vector2[MaxActiveSparks * 4];
        private readonly Color[] sparkColors = new Color[MaxActiveSparks * 4];
        private readonly int[] sparkTris = new int[MaxActiveSparks * 6];

        private MaterialPropertyBlock strokeProperties;
        private GameObject poolRoot;
        private Mesh sparkBatchMesh;
        private MeshRenderer sparkBatchRenderer;
        private Material sparkBatchMat;
        private bool initialized;
        private uint rngState = 0x3C79AC4Bu;
        private int totalSlashesPlayed;
        private int totalSparksSpawned;
        private int totalImpactsPopped;
        private float lastNormalizedAge;
        private SwordSlashTimelineSample lastTimelineSample;
        private SwordSlashImpactSample lastImpactSample;
        private bool hasLastSwingOrientation;
        private int lastSwingOrientationId;
        private Quaternion lastSwingWorldRot = Quaternion.identity;
        private bool lastSwingClockwise = true;
        private SwordSlashDirectionProfile lastSwingProfile = SwordSlashDirectionProfile.Custom;

        public int ActiveSlashCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < slashes.Length; i++) if (slashes[i].Alive) count++;
                return count;
            }
        }

        public int ActiveSparkCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < sparks.Length; i++) if (sparks[i].Alive) count++;
                return count;
            }
        }

        public int ActiveFleckCount
        {
            get
            {
                int count = 0;
                foreach (var batch in fleckBatches) count += batch.Count;
                return count;
            }
        }

        public int ActiveImpactCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < slashes.Length; i++)
                {
                    if (slashes[i].Alive && slashes[i].LastImpactSample.Visible) count++;
                }
                return count;
            }
        }

        public int TotalSlashesPlayed => totalSlashesPlayed;
        public int TotalSparksSpawned => totalSparksSpawned;
        public int TotalImpactsPopped => totalImpactsPopped;
        public float LastNormalizedAge => lastNormalizedAge;
        public SwordSlashTimelineSample LastTimelineSample => lastTimelineSample;
        public SwordSlashImpactSample LastImpactSample => lastImpactSample;
        public bool TrackCharacterLocalSpace { get => trackCharacterLocalSpace; set => trackCharacterLocalSpace = value; }
        public bool AllowImpactLineOnSwing { get => allowImpactLineOnSwing; set => allowImpactLineOnSwing = value; }
        public float SwingOpacityMultiplier { get => swingOpacityMultiplier; set => swingOpacityMultiplier = Mathf.Clamp(value, 0.15f, 1.0f); }
        public float SwingEdgeIntensityMultiplier { get => swingEdgeIntensityMultiplier; set => swingEdgeIntensityMultiplier = Mathf.Clamp(value, 0.20f, 1.5f); }
        public bool SmoothAppearDisappearFade { get => smoothAppearDisappearFade; set => smoothAppearDisappearFade = value; }
        public bool YieldVisibilityOnConfirmedHit { get => yieldVisibilityOnConfirmedHit; set => yieldVisibilityOnConfirmedHit = value; }
        public float HitYieldOpacityFactor { get => hitYieldOpacityFactor; set => hitYieldOpacityFactor = Mathf.Clamp(value, 0.10f, 1.0f); }
        public float HitYieldFadeSpeedMultiplier { get => hitYieldFadeSpeedMultiplier; set => hitYieldFadeSpeedMultiplier = Mathf.Clamp(value, 1.0f, 3.0f); }

        public void ConfigureTemplates(
            SwordSlashVfxPreset preset,
            Material mainMat = null,
            Material edgeMat = null,
            Material windMat = null,
            Material sparkMat = null,
            Material impactMat = null)
        {
            if (preset != null) defaultPreset = preset;
            if (mainMat != null) mainMaterialTemplate = mainMat;
            if (edgeMat != null) edgeMaterialTemplate = edgeMat;
            if (windMat != null) windMaterialTemplate = windMat;
            if (sparkMat != null) sparkMaterialTemplate = sparkMat;
            if (impactMat != null) impactMaterialTemplate = impactMat;
        }

        public SwordSlashSettings ResolveSettings(SwordSlashVfxPreset overridePreset, SwordSlashStyleKind fallbackStyle = SwordSlashStyleKind.EnemySteel)
        {
            if (overridePreset != null) return overridePreset.ToSettings();
            if (defaultPreset != null) return defaultPreset.ToSettings();
            return SwordSlashSettings.CreateForStyle(fallbackStyle);
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnDisable()
        {
            ClearAll();
        }

        private void OnDestroy()
        {
            for (int i = 0; i < slashes.Length; i++)
            {
                DestroyRuntimeObject(slashes[i].WindMat);
                DestroyRuntimeObject(slashes[i].MainMat);
                DestroyRuntimeObject(slashes[i].EdgeMat);
                DestroyRuntimeObject(slashes[i].ImpactMat);
            }
            DestroyRuntimeObject(sparkBatchMat);
            DestroyRuntimeObject(sparkBatchMesh);
            foreach (var batch in fleckBatches) DestroyRuntimeObject(batch.Mesh);
            DestroyRuntimeObject(poolRoot);
        }

        public void EnsureInitialized()
        {
            if (initialized) return;
            strokeProperties = new MaterialPropertyBlock();

            for (int i = 0; i < slashes.Length; i++)
            {
                slashes[i].Schedule = new ScheduledSpark[MaxSparksPerSlash];
            }

            rngState ^= (uint)(GetInstanceID() * 747796405u + 2891336453u);
            if (rngState == 0u) rngState = 0x3C79AC4Bu;

            if (Application.isPlaying)
            {
                BuildWorldSpaceRendererPool();
            }

            initialized = true;
        }

        public bool PlayNormal(in SwordSlashRequest request)
        {
            SwordSlashRequest normalReq = request;
            SwordSlashSettings baseSettings = request.Settings.Enabled ? request.Settings : ResolveSettings(null, SwordSlashStyleKind.EnemySteel);
            normalReq.Settings = baseSettings.WithArcColor(Color.white);
            return PlaySlash(in normalReq);
        }

        public bool PlayCrit(in SwordSlashRequest request)
        {
            SwordSlashRequest critReq = request;
            SwordSlashSettings baseSettings = request.Settings.Enabled ? request.Settings : ResolveSettings(null, SwordSlashStyleKind.HeavyGold);
            critReq.Settings = baseSettings.WithArcColor(new Color(1.00f, 0.80f, 0.24f, 1f));
            return PlaySlash(in critReq);
        }

        /// <summary>
        /// Snapshots the selected look per swing so overlapping attacks can use different variants.
        /// </summary>
        public bool PlaySlash(in SwordSlashRequest request)
        {
            EnsureInitialized();
            if (Application.isPlaying && poolRoot == null)
            {
                BuildWorldSpaceRendererPool();
            }

            SwordSlashSettings settings = request.Settings.Enabled ? request.Settings : ResolveSettings(null);
            if (!settings.Enabled) return false;
            if (!allowImpactLineOnSwing && settings.ImpactEnabled)
            {
                settings = settings.WithImpactEnabled(false);
            }

            SwordSlashVariant variant = variantOverride != null ? variantOverride : settings.Variant;
            bool useStroke = variant != null && variant.strokeMaterial != null;
            if (useStroke)
            {
                Color tint = Color.Lerp(Color.white, settings.Color, variant.attackTintWeight);
                tint.a = settings.Color.a;
                settings = settings.WithArcColor(tint * variant.tint);
            }

            int slot = FindFreeSlashSlot();
            float lifetime = request.DurationSec > 0.05f ? request.DurationSec : settings.TotalLifetimeSec;
            if (useStroke && variant.lifetimeOverrideSec > 0f) lifetime = variant.lifetimeOverrideSec;
            lifetime = Mathf.Clamp(lifetime, 0.12f, 2.00f);

            Transform anchor = request.AnchorTransform;
            SwordSlashLocalOrientation.Resolve(
                request.DirectionProfile,
                request.MirrorDirection,
                request.LocalPlaneEuler,
                request.LocalScaleOverride,
                request.Clockwise,
                out Vector3 resolvedLocalEuler,
                out Vector3 resolvedLocalScale,
                out bool resolvedClockwise);

            Quaternion localPlane = Quaternion.Euler(resolvedLocalEuler);
            float anchorScale = anchor != null ? Mathf.Clamp(anchor.lossyScale.y, 0.5f, 3.0f) : 1.0f;

            Vector3 worldPos;
            Quaternion worldRot;
            if (anchor != null)
            {
                worldPos = anchor.TransformPoint(request.LocalOriginOffset);
                worldRot = anchor.rotation * localPlane;
            }
            else
            {
                worldRot = request.WorldRotationFallback * localPlane;
                worldPos = request.WorldOriginFallback + request.WorldRotationFallback * request.LocalOriginOffset;
            }

            float baseRadius = request.Radius > 0.1f ? request.Radius : 1.25f;
            if (useStroke)
            {
                baseRadius *= variant.radiusScale;
                // Only the steep cuts need the full arch to remain visible edge-on.
                resolvedLocalScale.y *= Mathf.Lerp(0.08f, 0.65f,
                    Mathf.Abs((localPlane * Vector3.up).x));
            }
            float worldRadius = Mathf.Clamp(baseRadius * anchorScale, 0.45f, 7.0f);

            ref ActiveSlash s = ref slashes[slot];
            s.Alive = true;
            s.Anchor = anchor;
            s.SwingId = request.SwingId;
            s.DirectionProfile = request.DirectionProfile;
            s.LocalOffset = request.LocalOriginOffset;
            s.LocalPlaneRot = localPlane;
            s.LocalShapeScale = resolvedLocalScale;
            s.WorldPos = worldPos;
            s.WorldRot = worldRot;
            s.Radius = worldRadius;
            s.Clockwise = resolvedClockwise;
            s.Elapsed = 0f;
            s.TotalLifetime = lifetime;
            s.HitYielded = false;
            s.YieldOpacity = 1.0f;
            s.Seed = NextFloat01() * 11.7f;
            s.Settings = settings;
            s.SweepFraction = useStroke ? Mathf.Clamp(variant.sweepFraction, 0.25f, 0.85f) : 0f;
            s.ImpactShownThisPlay = false;
            s.LastImpactSample = default;

            s.Flecks = default;
            if (useStroke && variant.fleckMaterial != null)
            {
                s.Flecks = new SwordSlashFlecks.Emission
                {
                    Batch = GetFleckBatch(variant.fleckMaterial),
                    TipCount = variant.tipFlecks,
                    BreakCount = variant.breakFlecks,
                    Linger = variant.fleckLingerSec
                };
            }

            int count = useStroke ? 0 : Mathf.Clamp(settings.SparkCount, 0, MaxSparksPerSlash);
            s.ScheduledSparkCount = count;
            for (int k = 0; k < count; k++)
            {
                float t = Mathf.Lerp(0.05f, 0.95f, (k + 0.5f) / count);
                float aSpawn = Mathf.Clamp(0.50f * t + (NextFloat01() - 0.5f) * 0.06f, 0.03f, 0.48f);
                float maxAllowedLife = Mathf.Max(0.06f, (1.10f - aSpawn) * lifetime);
                float rawLife = Mathf.Lerp(settings.SparkLifeMinSec, settings.SparkLifeMaxSec, NextFloat01());

                s.Schedule[k] = new ScheduledSpark
                {
                    Spawned = false,
                    SpawnAgeNorm = aSpawn,
                    ArcT = t,
                    RadialJitter = (NextFloat01() - 0.5f) * 0.16f,
                    Speed = Mathf.Lerp(settings.SparkSpeedMin, settings.SparkSpeedMax, NextFloat01()),
                    RadialSplay = NextFloat01() * 0.16f,
                    Length = Mathf.Lerp(settings.SparkLengthMin, settings.SparkLengthMax, NextFloat01()),
                    Width = Mathf.Lerp(settings.SparkWidthMin, settings.SparkWidthMax, NextFloat01()),
                    LifeSec = Mathf.Min(rawLife, maxAllowedLife)
                };
            }

            if (s.MainRenderer != null)
            {
                Mesh mainMesh = useStroke
                    ? SwordSlashMeshKit.GetOrCreateStrokeArcMesh(resolvedClockwise)
                    : SwordSlashMeshKit.GetOrCreateMainArcMesh(resolvedClockwise);
                s.MainFilter.sharedMesh = mainMesh;
                s.MainRenderer.SetPropertyBlock(null);
                s.MainRenderer.sharedMaterial = useStroke ? variant.strokeMaterial : s.MainMat;
                s.WindRenderer.enabled = false;
                s.EdgeRenderer.enabled = false;
                if (!useStroke) ConfigureClassicLayers(ref s, mainMesh);
            }
            if (s.ImpactRenderer != null) s.ImpactRenderer.enabled = false;

            if (s.ImpactMat != null)
            {
                s.ImpactMat.SetColor(PropColor, settings.ImpactColor);
                s.ImpactMat.SetFloat(PropHdrIntensity, settings.ImpactHDRIntensity);
                s.ImpactMat.SetFloat(PropImpactAlpha, 0f);
            }

            totalSlashesPlayed++;
            lastNormalizedAge = 0f;
            lastTimelineSample = SwordSlashTimelineSample.Evaluate(0f, settings.WindAlpha);
            lastImpactSample = default;
            hasLastSwingOrientation = true;
            lastSwingOrientationId = request.SwingId;
            lastSwingWorldRot = worldRot;
            lastSwingClockwise = resolvedClockwise;
            lastSwingProfile = request.DirectionProfile;

            DevLog.Action("SwordSlash", "PlayMainSwing",
                $"host={name} swing={request.SwingId} variant={(variant != null ? variant.name : "Classic")} profile={request.DirectionProfile} mirror={request.MirrorDirection} pos=({worldPos.x:F2},{worldPos.y:F2},{worldPos.z:F2}) r={worldRadius:F2} scale={anchorScale:F2} cw={resolvedClockwise} life={lifetime:F2}s");
            return true;
        }

        /// <summary>
        /// Called when a confirmed combat hit lands during an active swing so the character-local Main Swing Slash
        /// subtly ducks opacity and finishes eroding faster, letting the world-anchored Hit-Confirmed Slash dominate.
        /// Never suppresses or delays the swing on misses.
        /// </summary>
        public void NotifyHitConfirmedYield(int swingId = 0)
        {
            if (!yieldVisibilityOnConfirmedHit) return;
            for (int i = 0; i < slashes.Length; i++)
            {
                if (!slashes[i].Alive) continue;
                if (swingId > 0 && slashes[i].SwingId > 0 && slashes[i].SwingId != swingId) continue;
                slashes[i].HitYielded = true;
            }
        }

        public bool TryGetActiveMainSlashVisualState(
            int slotIndex,
            out Vector3 worldPos,
            out Quaternion worldRot,
            out Vector3 worldScale,
            out float effectiveOpacity,
            out bool hitYielded,
            out SwordSlashDirectionProfile profile)
        {
            worldPos = Vector3.zero;
            worldRot = Quaternion.identity;
            worldScale = Vector3.zero;
            effectiveOpacity = 0f;
            hitYielded = false;
            profile = SwordSlashDirectionProfile.Custom;

            if (slotIndex < 0 || slotIndex >= slashes.Length || !slashes[slotIndex].Alive) return false;
            ref readonly ActiveSlash s = ref slashes[slotIndex];
            worldPos = s.WorldPos;
            worldRot = s.WorldRot;
            worldScale = s.LocalShapeScale * s.Radius;
            effectiveOpacity = s.Settings.Color.a * swingOpacityMultiplier * s.YieldOpacity;
            hitYielded = s.HitYielded;
            profile = s.DirectionProfile;
            return true;
        }

        private SwordSlashFlecks GetFleckBatch(Material material)
        {
            foreach (var batch in fleckBatches)
                if (batch.Material == material) return batch;
            var created = new SwordSlashFlecks(material, poolRoot, gameObject.layer, rngState);
            fleckBatches.Add(created);
            return created;
        }

        public void ClearAll()
        {
            for (int i = 0; i < slashes.Length; i++)
            {
                slashes[i].Alive = false;
                slashes[i].ImpactShownThisPlay = false;
                slashes[i].LastImpactSample = default;
            }
            for (int i = 0; i < sparks.Length; i++) sparks[i].Alive = false;
            foreach (var batch in fleckBatches) batch.Clear();
            lastImpactSample = default;
            HideAllRenderers();
        }

        /// <summary>
        /// Returns the exact final rendered world orientation, clockwise handedness, and directional profile
        /// of the matching active Main Swing Slash (or most recently played swing if already finishing),
        /// allowing <see cref="HitConfirmedSlashVfx"/> to reuse the exact Main Swing direction directly.
        /// </summary>
        public bool TryGetSwingOrientation(
            int swingId,
            out Quaternion worldRot,
            out bool clockwise,
            out SwordSlashDirectionProfile profile)
        {
            worldRot = Quaternion.identity;
            clockwise = true;
            profile = SwordSlashDirectionProfile.Custom;

            // Prefer exact matching alive swing slot (with live tracked character-local world rotation)
            int fallbackAliveIdx = -1;
            float newestElapsed = float.MaxValue;
            for (int i = 0; i < slashes.Length; i++)
            {
                if (!slashes[i].Alive) continue;
                if (swingId > 0 && slashes[i].SwingId == swingId)
                {
                    worldRot = slashes[i].WorldRot;
                    clockwise = slashes[i].Clockwise;
                    profile = slashes[i].DirectionProfile;
                    return true;
                }
                if (slashes[i].Elapsed < newestElapsed)
                {
                    newestElapsed = slashes[i].Elapsed;
                    fallbackAliveIdx = i;
                }
            }

            if (fallbackAliveIdx >= 0)
            {
                worldRot = slashes[fallbackAliveIdx].WorldRot;
                clockwise = slashes[fallbackAliveIdx].Clockwise;
                profile = slashes[fallbackAliveIdx].DirectionProfile;
                return true;
            }

            if (hasLastSwingOrientation && (swingId <= 0 || lastSwingOrientationId <= 0 || lastSwingOrientationId == swingId))
            {
                worldRot = lastSwingWorldRot;
                clockwise = lastSwingClockwise;
                profile = lastSwingProfile;
                return true;
            }

            return false;
        }

        public bool TryGetActiveMainSlashPose(
            int slotIndex,
            out Vector3 worldPos,
            out Quaternion worldRot,
            out float radius,
            out bool clockwise,
            out float totalLifetime)
        {
            worldPos = Vector3.zero;
            worldRot = Quaternion.identity;
            radius = 0f;
            clockwise = true;
            totalLifetime = 0f;

            if (slotIndex < 0 || slotIndex >= slashes.Length || !slashes[slotIndex].Alive) return false;
            ref readonly ActiveSlash s = ref slashes[slotIndex];
            worldPos = s.WorldPos;
            worldRot = s.WorldRot;
            radius = s.Radius;
            clockwise = s.Clockwise;
            totalLifetime = s.TotalLifetime;
            return true;
        }

        public bool TryGetActiveImpactState(
            int slotIndex,
            out Vector3 anchorWorldPos,
            out Quaternion quadWorldRot,
            out Vector3 quadWorldScale,
            out Vector3 leftEndWorldPos,
            out Vector3 rightEndWorldPos,
            out float alpha,
            out Color impactColor)
        {
            anchorWorldPos = Vector3.zero;
            quadWorldRot = Quaternion.identity;
            quadWorldScale = Vector3.zero;
            leftEndWorldPos = Vector3.zero;
            rightEndWorldPos = Vector3.zero;
            alpha = 0f;
            impactColor = Color.white;

            if (slotIndex < 0 || slotIndex >= slashes.Length) return false;
            ref readonly ActiveSlash s = ref slashes[slotIndex];
            if (!s.Alive || !s.LastImpactSample.Visible) return false;

            ComputeImpactQuadPose(in s, in s.LastImpactSample, out anchorWorldPos, out quadWorldRot, out quadWorldScale);
            leftEndWorldPos = anchorWorldPos + quadWorldRot * new Vector3(-SwordSlashMeshKit.ImpactPivotLeftFraction * quadWorldScale.x, 0f, 0f);
            rightEndWorldPos = anchorWorldPos + quadWorldRot * new Vector3(SwordSlashMeshKit.ImpactPivotRightFraction * quadWorldScale.x, 0f, 0f);
            alpha = s.LastImpactSample.Alpha;
            impactColor = s.Settings.ImpactColor;
            return true;
        }

        private static void ComputeImpactQuadPose(
            in ActiveSlash s,
            in SwordSlashImpactSample imp,
            out Vector3 worldPos,
            out Quaternion worldRot,
            out Vector3 worldScale)
        {
            float flipSign = s.Clockwise ? 1f : -1f;
            Vector3 planeUpWS = s.WorldRot * Vector3.up;
            Vector3 anchorLocal = new Vector3(flipSign * s.Settings.ImpactAnchorOffset.x, 0f, s.Settings.ImpactAnchorOffset.y) * s.Radius;
            worldPos = s.WorldPos + s.WorldRot * anchorLocal + planeUpWS * ImpactPlaneOffset;
            worldRot = s.Clockwise ? s.WorldRot : s.WorldRot * Quaternion.Euler(0f, 180f, 0f);
            worldScale = new Vector3(
                s.Settings.ImpactLength * imp.ScaleX * s.Radius,
                s.Radius,
                s.Settings.ImpactThickness * imp.ScaleY * s.Radius);
        }

        private void LateUpdate()
        {
            StepVfx(Time.deltaTime);
            UpdatePooledRenderers();
        }

        public void StepVfx(float dt)
        {
            if (dt <= 0f) return;
            EnsureInitialized();
            foreach (var batch in fleckBatches) batch.Step(dt);

            for (int i = 0; i < slashes.Length; i++)
            {
                if (!slashes[i].Alive) continue;

                ref ActiveSlash s = ref slashes[i];
                float timeMul = s.HitYielded ? hitYieldFadeSpeedMultiplier : 1.0f;
                s.Elapsed += dt * timeMul;
                if (s.HitYielded)
                {
                    s.YieldOpacity = Mathf.MoveTowards(s.YieldOpacity, hitYieldOpacityFactor, dt * 18f);
                }

                float a = Mathf.Clamp01(s.Elapsed / Mathf.Max(0.05f, s.TotalLifetime));
                lastNormalizedAge = a;
                lastTimelineSample = SwordSlashTimelineSample.Evaluate(a, s.Settings.WindAlpha);

                // Character-local tracking: keeps Main Swing Slash anchored to character facing/movement (never camera-space!)
                // The broken shell stays where the cut ended while the attacker recovers.
                if (s.Anchor != null && (!s.UsesStroke || a <= s.SweepFraction) &&
                    (trackCharacterLocalSpace || a <= s.Settings.AnchorFollowFraction))
                {
                    s.WorldPos = s.Anchor.TransformPoint(s.LocalOffset);
                    s.WorldRot = s.Anchor.rotation * s.LocalPlaneRot;
                }

                SwordSlashImpactSample imp = SwordSlashImpactSample.Evaluate(
                    a,
                    s.Settings.ImpactEnabled,
                    s.Settings.ImpactStartAge,
                    s.Settings.ImpactPeakAge,
                    s.Settings.ImpactEndAge);
                s.LastImpactSample = imp;
                lastImpactSample = imp;
                if (imp.Visible && !s.ImpactShownThisPlay)
                {
                    s.ImpactShownThisPlay = true;
                    totalImpactsPopped++;
                }

                if (s.Flecks.Batch != null)
                {
                    Color tint = s.Settings.Color;
                    tint.a *= swingEdgeIntensityMultiplier * s.YieldOpacity;
                    s.Flecks.Release(s.Elapsed, timeMul, s.SweepFraction * s.TotalLifetime, s.TotalLifetime,
                        s.WorldPos, s.WorldRot, s.LocalShapeScale, s.Radius, s.Clockwise, tint);
                }

                for (int k = 0; k < s.ScheduledSparkCount; k++)
                {
                    if (s.Schedule[k].Spawned) continue;
                    if (a >= s.Schedule[k].SpawnAgeNorm)
                    {
                        s.Schedule[k].Spawned = true;
                        SpawnTangentSpark(in s, in s.Schedule[k]);
                    }
                }

                // Accumulated frame deltas can land a few ulps short of the final frame.
                if (s.Elapsed >= s.TotalLifetime || Mathf.Approximately(s.Elapsed, s.TotalLifetime))
                {
                    s.Alive = false;
                    s.LastImpactSample = default;
                    lastImpactSample = default;
                }
            }

            float dragFactor = Mathf.Exp(-3.0f * dt);
            for (int i = 0; i < sparks.Length; i++)
            {
                if (!sparks[i].Alive) continue;
                ref ActiveSpark sp = ref sparks[i];
                sp.Elapsed += dt;
                if (sp.Elapsed >= sp.Duration)
                {
                    sp.Alive = false;
                    continue;
                }

                sp.WorldPos += sp.VelocityWS * dt;
                sp.VelocityWS *= dragFactor;
            }
        }

        private void SpawnTangentSpark(in ActiveSlash slash, in ScheduledSpark spec)
        {
            int slot = FindFreeSparkSlot();
            float rLocal = (SwordSlashMeshKit.MainMidRadius + spec.RadialJitter) * slash.Radius;
            SwordSlashMeshKit.SampleRingPointAndTangent(slash.Clockwise, spec.ArcT, rLocal, out Vector3 localPos, out Vector3 localTan);
            localPos = Vector3.Scale(localPos, slash.LocalShapeScale);
            localTan = Vector3.Scale(localTan, slash.LocalShapeScale);
            if (localTan.sqrMagnitude > 1e-4f) localTan.Normalize();

            Vector3 localRadial = localPos.sqrMagnitude > 1e-4f ? localPos.normalized : Vector3.forward;
            Vector3 launchLocalDir = (localTan + localRadial * spec.RadialSplay).normalized;

            Vector3 planeUpWS = slash.WorldRot * Vector3.up;
            Vector3 worldPos = slash.WorldPos + slash.WorldRot * localPos + planeUpWS * SparkPlaneOffset;
            Vector3 worldVel = (slash.WorldRot * launchLocalDir) * (spec.Speed * slash.Radius);

            sparks[slot] = new ActiveSpark
            {
                Alive = true,
                WorldPos = worldPos,
                VelocityWS = worldVel,
                PlaneNormalWS = planeUpWS,
                Length = spec.Length * slash.Radius,
                Width = spec.Width * slash.Radius,
                Elapsed = 0f,
                Duration = spec.LifeSec,
                Color = slash.Settings.Color,
                Intensity = slash.Settings.SparkIntensity * swingEdgeIntensityMultiplier
            };
            totalSparksSpawned++;
        }

        /// <summary>
        /// Evaluates the smooth appear-and-disappear alpha envelope for the Main Swing Slash
        /// (crisp fade-in over [0.00..0.08], full body across [0.08..0.68], smooth fade-out over [0.68..1.00]).
        /// </summary>
        public static float EvaluateAppearDisappearFade(float normalizedAge)
        {
            float a = Mathf.Clamp01(normalizedAge);
            float fadeIn = SwordSlashTimelineSample.Smoothstep(0.00f, 0.08f, a);
            float fadeOut = 1.0f - SwordSlashTimelineSample.Smoothstep(0.68f, 1.00f, a);
            return fadeIn * fadeOut;
        }

        private void UpdatePooledRenderers()
        {
            if (poolRoot == null) return;
            foreach (var batch in fleckBatches) batch.Render();

            Camera cam = Camera.main;
            Vector3 camPos = cam != null ? cam.transform.position : transform.position + new Vector3(0f, 10f, -10f);
            bool camOrtho = cam != null && cam.orthographic;
            Vector3 camForward = cam != null ? cam.transform.forward : Vector3.down;

            for (int i = 0; i < slashes.Length; i++)
            {
                ref ActiveSlash s = ref slashes[i];
                if (!s.Alive)
                {
                    if (s.WindRenderer != null) s.WindRenderer.enabled = false;
                    if (s.MainRenderer != null) s.MainRenderer.enabled = false;
                    if (s.EdgeRenderer != null) s.EdgeRenderer.enabled = false;
                    if (s.ImpactRenderer != null) s.ImpactRenderer.enabled = false;
                    continue;
                }

                float a = Mathf.Clamp01(s.Elapsed / Mathf.Max(0.05f, s.TotalLifetime));
                if (s.UsesStroke) RenderStroke(ref s, a);
                else RenderClassicLayers(ref s, a);

                if (s.ImpactRenderer != null && s.ImpactMat != null)
                {
                    SwordSlashImpactSample imp = s.LastImpactSample;
                    bool showImpact = s.Settings.ImpactEnabled && imp.Visible && imp.Alpha > 0.002f;
                    s.ImpactRenderer.enabled = showImpact;
                    if (showImpact)
                    {
                        ComputeImpactQuadPose(in s, in imp, out Vector3 impPos, out Quaternion impRot, out Vector3 impScale);
                        s.ImpactTransform.SetPositionAndRotation(impPos, impRot);
                        s.ImpactTransform.localScale = impScale;
                        s.ImpactMat.SetFloat(PropImpactAlpha, imp.Alpha);
                    }
                }
            }

            if (sparkBatchRenderer != null && sparkBatchMesh != null)
            {
                int activeCount = 0;
                Vector3 boundsMin = new(float.MaxValue, float.MaxValue, float.MaxValue);
                Vector3 boundsMax = new(float.MinValue, float.MinValue, float.MinValue);

                for (int i = 0; i < sparks.Length; i++)
                {
                    if (!sparks[i].Alive) continue;
                    ref readonly ActiveSpark sp = ref sparks[i];
                    float u = Mathf.Clamp01(sp.Elapsed / Mathf.Max(0.02f, sp.Duration));
                    Vector3 dir = sp.VelocityWS.sqrMagnitude > 1e-4f ? sp.VelocityWS.normalized : Vector3.forward;
                    Vector3 toCam = camOrtho ? -camForward : (camPos - sp.WorldPos);

                    Vector3 xAxis = dir;
                    Vector3 view = toCam.sqrMagnitude > 1e-5f ? toCam.normalized : sp.PlaneNormalWS;
                    Vector3 zAxis = Vector3.Cross(xAxis, view);
                    if (zAxis.sqrMagnitude < 1e-4f) zAxis = Vector3.Cross(xAxis, Vector3.up);
                    if (zAxis.sqrMagnitude < 1e-4f) zAxis = Vector3.forward;
                    zAxis.Normalize();

                    float shrink = Mathf.Lerp(1.0f, 0.30f, u);
                    Vector3 dx = xAxis * (sp.Length * shrink * 0.5f);
                    Vector3 dz = zAxis * (sp.Width * shrink * 0.5f);

                    int vBase = activeCount * 4;
                    Vector3 p0 = sp.WorldPos - dx - dz;
                    Vector3 p1 = sp.WorldPos + dx - dz;
                    Vector3 p2 = sp.WorldPos - dx + dz;
                    Vector3 p3 = sp.WorldPos + dx + dz;

                    sparkVerts[vBase + 0] = p0;
                    sparkVerts[vBase + 1] = p1;
                    sparkVerts[vBase + 2] = p2;
                    sparkVerts[vBase + 3] = p3;

                    sparkUvs[vBase + 0] = new Vector2(0f, 0f);
                    sparkUvs[vBase + 1] = new Vector2(1f, 0f);
                    sparkUvs[vBase + 2] = new Vector2(0f, 1f);
                    sparkUvs[vBase + 3] = new Vector2(1f, 1f);

                    // A shared batch can contain sparks from several different attacks.
                    Color vc = sp.Color * sp.Intensity;
                    vc.a = 1.0f - u;
                    sparkColors[vBase + 0] = vc;
                    sparkColors[vBase + 1] = vc;
                    sparkColors[vBase + 2] = vc;
                    sparkColors[vBase + 3] = vc;

                    int tBase = activeCount * 6;
                    sparkTris[tBase + 0] = vBase + 0;
                    sparkTris[tBase + 1] = vBase + 2;
                    sparkTris[tBase + 2] = vBase + 1;
                    sparkTris[tBase + 3] = vBase + 1;
                    sparkTris[tBase + 4] = vBase + 2;
                    sparkTris[tBase + 5] = vBase + 3;

                    boundsMin = Vector3.Min(boundsMin, Vector3.Min(Vector3.Min(p0, p1), Vector3.Min(p2, p3)));
                    boundsMax = Vector3.Max(boundsMax, Vector3.Max(Vector3.Max(p0, p1), Vector3.Max(p2, p3)));
                    activeCount++;
                }

                if (activeCount > 0)
                {
                    for (int i = activeCount; i < MaxActiveSparks; i++)
                    {
                        int tBase = i * 6;
                        sparkTris[tBase + 0] = 0;
                        sparkTris[tBase + 1] = 0;
                        sparkTris[tBase + 2] = 0;
                        sparkTris[tBase + 3] = 0;
                        sparkTris[tBase + 4] = 0;
                        sparkTris[tBase + 5] = 0;
                    }

                    sparkBatchMesh.vertices = sparkVerts;
                    sparkBatchMesh.uv = sparkUvs;
                    sparkBatchMesh.colors = sparkColors;
                    sparkBatchMesh.triangles = sparkTris;
                    sparkBatchMesh.bounds = new Bounds((boundsMin + boundsMax) * 0.5f, (boundsMax - boundsMin) + Vector3.one * 0.5f);

                    if (sparkBatchMat != null)
                    {
                        sparkBatchMat.SetColor(PropColor, Color.white);
                        sparkBatchMat.SetFloat(PropSparkIntensity, 1f);
                    }
                    sparkBatchRenderer.enabled = true;
                }
                else
                {
                    sparkBatchRenderer.enabled = false;
                }
            }
        }

        private void RenderStroke(ref ActiveSlash s, float age)
        {
            float fade = smoothAppearDisappearFade ? EvaluateAppearDisappearFade(age) : 1f;
            Color tint = s.Settings.Color;
            tint.a *= swingOpacityMultiplier * s.YieldOpacity * fade;
            s.MainRenderer.enabled = tint.a > 0.003f;
            if (!s.MainRenderer.enabled) return;

            s.MainTransform.SetPositionAndRotation(s.WorldPos, s.WorldRot);
            s.MainTransform.localScale = s.LocalShapeScale * s.Radius;
            // Unity copies the block per renderer. Shared variant assets stay immutable.
            strokeProperties.SetFloat(PropAge, age);
            float phase = age / s.SweepFraction;
            strokeProperties.SetFloat(PropPhase, phase);
            strokeProperties.SetFloat(PropSweep, SwordSlashVariant.TipPosition(phase));
            strokeProperties.SetFloat(PropSeed, s.Seed);
            strokeProperties.SetColor(PropColor, tint);
            strokeProperties.SetFloat(PropHdrIntensity, s.Settings.HdrIntensity * swingEdgeIntensityMultiplier);
            s.MainRenderer.SetPropertyBlock(strokeProperties);
        }

        private void RenderClassicLayers(ref ActiveSlash s, float a)
        {
            SwordSlashTimelineSample tl = SwordSlashTimelineSample.Evaluate(a, s.Settings.WindAlpha);
            Vector3 planeUpWS = s.WorldRot * Vector3.up;
            Vector3 scaleVec = s.LocalShapeScale * s.Radius;
            float yieldOp = s.YieldOpacity;

            if (s.WindRenderer != null && s.WindMat != null)
            {
                float windAlpha = tl.WindAlpha * yieldOp;
                bool showWind = windAlpha > 0.003f;
                s.WindRenderer.enabled = showWind;
                if (showWind)
                {
                    s.WindTransform.SetPositionAndRotation(s.WorldPos + planeUpWS * WindPlaneOffset, s.WorldRot);
                    s.WindTransform.localScale = scaleVec;
                    s.WindMat.SetFloat(PropOffsetWind, tl.OffsetWind);
                    s.WindMat.SetFloat(PropErosionWind, tl.ErosionWind);
                    s.WindMat.SetFloat(PropWindAlpha, windAlpha);
                }
            }

            if (s.MainRenderer != null && s.MainMat != null)
            {
                float appearDisappearFade = smoothAppearDisappearFade ? EvaluateAppearDisappearFade(a) : 1.0f;
                bool showMain = a > 0.001f && tl.Erosion < 0.999f && appearDisappearFade > 0.003f;
                s.MainRenderer.enabled = showMain;
                if (showMain)
                {
                    s.MainTransform.SetPositionAndRotation(s.WorldPos + planeUpWS * MainPlaneOffset, s.WorldRot);
                    s.MainTransform.localScale = scaleVec;
                    Color col = s.Settings.Color;
                    col.a *= swingOpacityMultiplier * yieldOp * appearDisappearFade;
                    s.MainMat.SetColor(PropColor, col);
                    s.MainMat.SetFloat(PropOffset, tl.Offset);
                    s.MainMat.SetFloat(PropErosion, tl.Erosion);
                }
            }

            if (s.EdgeRenderer != null && s.EdgeMat != null)
            {
                float edgeFade = tl.EdgeFade * yieldOp;
                bool showEdge = edgeFade > 0.004f;
                s.EdgeRenderer.enabled = showEdge;
                if (showEdge)
                {
                    s.EdgeTransform.SetPositionAndRotation(s.WorldPos + planeUpWS * EdgePlaneOffset, s.WorldRot);
                    s.EdgeTransform.localScale = scaleVec;
                    s.EdgeMat.SetFloat(PropOffset, tl.Offset);
                    s.EdgeMat.SetFloat(PropErosion, tl.Erosion);
                    s.EdgeMat.SetFloat(PropEdgeFade, edgeFade);
                }
            }
        }

        private void BuildWorldSpaceRendererPool()
        {
            if (poolRoot != null) return;

            Shader shWind = windMaterialTemplate != null ? windMaterialTemplate.shader : Shader.Find(ShaderWindName);
            Shader shMain = mainMaterialTemplate != null ? mainMaterialTemplate.shader : Shader.Find(ShaderMainName);
            Shader shEdge = edgeMaterialTemplate != null ? edgeMaterialTemplate.shader : Shader.Find(ShaderEdgeName);
            Shader shSpark = sparkMaterialTemplate != null ? sparkMaterialTemplate.shader : Shader.Find(ShaderSparkName);
            Shader shImpact = impactMaterialTemplate != null ? impactMaterialTemplate.shader : Shader.Find(ShaderImpactName);

            if (shMain == null) return;

            poolRoot = new GameObject($"SwordSlashVfxPool_{name}")
            {
                hideFlags = HideFlags.DontSave
            };

            int renderLayer = gameObject.layer;

            for (int i = 0; i < MaxActiveSlashes; i++)
            {
                CreatePooledRenderer($"Wind_{i}", renderLayer, null, windMaterialTemplate, shWind, 3000,
                    out slashes[i].WindTransform, out slashes[i].WindFilter, out slashes[i].WindRenderer, out slashes[i].WindMat);

                CreatePooledRenderer($"Main_{i}", renderLayer, null, mainMaterialTemplate, shMain, 3010,
                    out slashes[i].MainTransform, out slashes[i].MainFilter, out slashes[i].MainRenderer, out slashes[i].MainMat);

                CreatePooledRenderer($"Edge_{i}", renderLayer, null, edgeMaterialTemplate, shEdge, 3020,
                    out slashes[i].EdgeTransform, out slashes[i].EdgeFilter, out slashes[i].EdgeRenderer, out slashes[i].EdgeMat);

                CreatePooledRenderer($"Impact_{i}", renderLayer, SwordSlashMeshKit.GetOrCreateImpactLineQuadMesh(), impactMaterialTemplate, shImpact, 3040,
                    out slashes[i].ImpactTransform, out slashes[i].ImpactFilter, out slashes[i].ImpactRenderer, out slashes[i].ImpactMat);
            }

            sparkBatchMesh = new Mesh
            {
                name = $"SwordSlashSparks_{name}",
                hideFlags = HideFlags.HideAndDontSave
            };
            sparkBatchMesh.MarkDynamic();
            sparkBatchMesh.vertices = sparkVerts;
            sparkBatchMesh.uv = sparkUvs;
            sparkBatchMesh.colors = sparkColors;
            sparkBatchMesh.triangles = sparkTris;

            CreatePooledRenderer("SparksBatch", renderLayer, sparkBatchMesh, sparkMaterialTemplate, shSpark, 3030,
                out _, out _, out sparkBatchRenderer, out sparkBatchMat);
        }

        private void CreatePooledRenderer(
            string childName,
            int layer,
            Mesh initialMesh,
            Material templateMat,
            Shader fallbackShader,
            int renderQueue,
            out Transform tr,
            out MeshFilter mf,
            out MeshRenderer mr,
            out Material mat)
        {
            GameObject go = new(childName)
            {
                layer = layer,
                hideFlags = HideFlags.DontSave
            };
            go.transform.SetParent(poolRoot.transform, false);

            mf = go.AddComponent<MeshFilter>();
            if (initialMesh != null) mf.sharedMesh = initialMesh;

            mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            mr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            mr.enabled = false;

            mat = templateMat != null
                ? new Material(templateMat)
                : (fallbackShader != null ? new Material(fallbackShader) : null);
            if (mat != null)
            {
                mat.name = $"RuntimeSlashMat_{childName}";
                mat.hideFlags = HideFlags.HideAndDontSave;
                mat.renderQueue = renderQueue;
                mr.sharedMaterial = mat;
            }
            tr = go.transform;
        }

        private void ConfigureClassicLayers(ref ActiveSlash s, Mesh mainMesh)
        {
            s.WindFilter.sharedMesh = SwordSlashMeshKit.GetOrCreateWindArcMesh(s.Clockwise);
            s.EdgeFilter.sharedMesh = mainMesh;
            ref readonly SwordSlashSettings settings = ref s.Settings;
            Texture texMain = ResolveTexMain(in settings);
            Texture texEdge = ResolveTexEdge(in settings);
            Texture texNoise = ResolveTexNoise(in settings);

            if (s.WindMat != null)
            {
                if (texNoise != null) s.WindMat.SetTexture(PropNoiseTex, texNoise);
                s.WindMat.SetColor(PropWindColor, settings.WindColor);
                s.WindMat.SetFloat(PropSeed, s.Seed);
                s.WindMat.SetFloat(PropTipTaperLength, settings.TipTaperLength);
                s.WindMat.SetFloat(PropTipBreakupStrength, settings.TipBreakupStrength);
                s.WindMat.SetFloat(PropTipSoftness, settings.TipSoftness);
            }
            if (s.MainMat != null)
            {
                if (texMain != null) s.MainMat.SetTexture(PropMainTex, texMain);
                if (texNoise != null) s.MainMat.SetTexture(PropNoiseTex, texNoise);
                Color motionCol = settings.Color;
                motionCol.a *= swingOpacityMultiplier;
                s.MainMat.SetColor(PropColor, motionCol);
                s.MainMat.SetFloat(PropSeed, s.Seed);
                s.MainMat.SetFloat(PropTipTaperLength, settings.TipTaperLength);
                s.MainMat.SetFloat(PropTipBreakupStrength, settings.TipBreakupStrength);
                s.MainMat.SetFloat(PropTipSoftness, settings.TipSoftness);
            }
            if (s.EdgeMat != null)
            {
                if (texEdge != null) s.EdgeMat.SetTexture(PropEdgeTex, texEdge);
                if (texNoise != null) s.EdgeMat.SetTexture(PropNoiseTex, texNoise);
                s.EdgeMat.SetColor(PropColor, settings.Color);
                s.EdgeMat.SetFloat(PropHdrIntensity, settings.HdrIntensity * swingEdgeIntensityMultiplier);
                s.EdgeMat.SetFloat(PropSeed, s.Seed);
                s.EdgeMat.SetFloat(PropTipTaperLength, settings.TipTaperLength);
                s.EdgeMat.SetFloat(PropTipBreakupStrength, settings.TipBreakupStrength);
                s.EdgeMat.SetFloat(PropTipSoftness, settings.TipSoftness);
            }
        }

        private Texture ResolveTexMain(in SwordSlashSettings s)
        {
            if (s.TexMain != null) return s.TexMain;
            if (defaultPreset != null && defaultPreset.texMain != null) return defaultPreset.texMain;
            if (mainMaterialTemplate != null && mainMaterialTemplate.HasProperty(PropMainTex))
            {
                return mainMaterialTemplate.GetTexture(PropMainTex);
            }
            return null;
        }

        private Texture ResolveTexEdge(in SwordSlashSettings s)
        {
            if (s.TexEdge != null) return s.TexEdge;
            if (defaultPreset != null && defaultPreset.texEdge != null) return defaultPreset.texEdge;
            if (edgeMaterialTemplate != null && edgeMaterialTemplate.HasProperty(PropEdgeTex))
            {
                return edgeMaterialTemplate.GetTexture(PropEdgeTex);
            }
            return null;
        }

        private Texture ResolveTexNoise(in SwordSlashSettings s)
        {
            if (s.TexNoise != null) return s.TexNoise;
            if (defaultPreset != null && defaultPreset.texNoise != null) return defaultPreset.texNoise;
            if (mainMaterialTemplate != null && mainMaterialTemplate.HasProperty(PropNoiseTex))
            {
                return mainMaterialTemplate.GetTexture(PropNoiseTex);
            }
            return null;
        }

        private void HideAllRenderers()
        {
            for (int i = 0; i < slashes.Length; i++)
            {
                if (slashes[i].WindRenderer != null) slashes[i].WindRenderer.enabled = false;
                if (slashes[i].MainRenderer != null) slashes[i].MainRenderer.enabled = false;
                if (slashes[i].EdgeRenderer != null) slashes[i].EdgeRenderer.enabled = false;
                if (slashes[i].ImpactRenderer != null) slashes[i].ImpactRenderer.enabled = false;
            }
            if (sparkBatchRenderer != null) sparkBatchRenderer.enabled = false;
        }

        private static void DestroyRuntimeObject(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        private int FindFreeSlashSlot()
        {
            int oldestIdx = 0;
            float oldestElapsed = -1f;
            for (int i = 0; i < slashes.Length; i++)
            {
                if (!slashes[i].Alive) return i;
                if (slashes[i].Elapsed > oldestElapsed)
                {
                    oldestElapsed = slashes[i].Elapsed;
                    oldestIdx = i;
                }
            }
            return oldestIdx;
        }

        private int FindFreeSparkSlot()
        {
            int oldestIdx = 0;
            float oldestElapsed = -1f;
            for (int i = 0; i < sparks.Length; i++)
            {
                if (!sparks[i].Alive) return i;
                if (sparks[i].Elapsed > oldestElapsed)
                {
                    oldestElapsed = sparks[i].Elapsed;
                    oldestIdx = i;
                }
            }
            return oldestIdx;
        }

        private float NextFloat01()
        {
            uint x = rngState;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            rngState = x == 0u ? 0x3C79AC4Bu : x;
            return (rngState & 0x00FFFFFFu) / 16777215f;
        }
    }
}
