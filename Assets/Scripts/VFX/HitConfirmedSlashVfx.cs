using EtherealStar.CameraRig;
using EtherealStar.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Dedicated, isolated Hit-Confirmed VFX presenter — strictly separated from Main Swing Slash
    /// (<see cref="SwordSlashVfx"/>, which renders the curved Steps 1-6 weapon-motion arc on swings/whiffs).
    ///
    /// Visual &amp; spatial behavior:
    ///   - Renders ONLY the original **straight, sharp piercing impact line** (<c>HitSlashImpactLineQuad</c> +
    ///     <c>Stylized/Slash Impact</c>, queue 3265) directly at the authoritative collision point on the
    ///     struck target — NOT a second curved crescent slash or ring-spark trail.
    ///   - Renders **layered on top of the struck character** (<c>_ZTest = Always</c>, <c>ZWrite Off</c>,
    ///     queue 3265, premultiplied-alpha contrast framing) so torso, arms, legs, hair, and bright cel-lit
    ///     surfaces never clip or wash out the hit confirmation line.
    ///   - Anchors position in the struck target's local/object space (<c>TargetAnchor.TransformPoint(LocalPosOS)</c>)
    ///     so the straight impact line rides cleanly with target recoil/knockback while freezing at its last
    ///     world pose on killing blows or target disable/destroy.
    ///   - Aligns direction cleanly across 360 deg from incoming <c>AttackDirection</c> projected onto the
    ///     camera visualizer plane (with anti-repeat angle variation) and stays locked even if target or camera rotates.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(166)]
    [AddComponentMenu("Ethereal Star/VFX/Hit Confirmed Slash VFX")]
    public sealed class HitConfirmedSlashVfx : MonoBehaviour
    {
        private const int MaxActiveSlashes = 16;
        private const int MaxSparksPerSlash = 36;
        private const int MaxActiveSparks = 256;
        private const int DedupRingCapacity = 64;
        private const float DedupExpirySec = 3.0f;

        // Elevated transparent overlay queues strictly above characters (2000), eyes (3000),
        // Main Swing Slash (3000..3040), Atmosphere (3050), and Parry/Hit Flashes (3200).
        private const int OverlayQueueWind = 3250;
        private const int OverlayQueueMain = 3254;
        private const int OverlayQueueEdge = 3258;
        private const int OverlayQueueSpark = 3262;
        private const int OverlayQueueImpact = 3265;

        private const int WorldQueueWind = 3000;
        private const int WorldQueueMain = 3010;
        private const int WorldQueueEdge = 3020;
        private const int WorldQueueSpark = 3030;
        private const int WorldQueueImpact = 3040;

        private const float WindPlaneOffset = -0.01f;
        private const float MainPlaneOffset = 0.00f;
        private const float EdgePlaneOffset = 0.01f;
        private const float SparkPlaneOffset = 0.02f;
        private const float ImpactPlaneOffset = 0.03f;

        private struct SwingTargetDedupKey
        {
            public bool Valid;
            public int AttackerId;
            public int SwingId;
            public int TargetId;
            public float RecordedClockSec;
        }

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
        private static readonly int PropZTest = Shader.PropertyToID("_ZTest");
        private static readonly int PropOverlayContrast = Shader.PropertyToID("_OverlayContrast");
        private static readonly int PropOverlayCoreBoost = Shader.PropertyToID("_OverlayCoreBoost");
        private static readonly int PropCenteredProfile = Shader.PropertyToID("_CenteredProfile");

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

        private struct ActiveHitSlash
        {
            public bool Alive;
            public Transform TargetAnchor;
            public bool AnchoredToTargetObjectSpace;
            public bool TrackTargetRotation;
            public Vector3 LocalPosOS;
            public Quaternion LocalRotOS;
            public Vector3 WorldPos;
            public Quaternion WorldRot;
            public float Radius;
            public bool Clockwise;
            public bool IsCrit;
            public int AttackerId;
            public int SwingId;
            public int TargetId;
            public Vector3 SurfaceNormalWS;
            public Vector3 AttackDirectionWS;
            public float AppliedDirectionAngleDeg;
            public float AppliedRandomAngleDeg;
            public int SortingLayerId;
            public int SortingOrder;
            public float Elapsed;
            public float TotalLifetime;
            public float Seed;
            public SwordSlashSettings Settings;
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

        [Header("Isolated Hit-Confirmed Slash Presets & Materials")]
        [SerializeField] private SwordSlashVfxPreset defaultHitPreset;
        [SerializeField] private SwordSlashVfxPreset critHitPreset;
        [SerializeField] private Material hitMainMaterialTemplate;
        [SerializeField] private Material hitEdgeMaterialTemplate;
        [SerializeField] private Material hitWindMaterialTemplate;
        [SerializeField] private Material hitSparkMaterialTemplate;
        [SerializeField] private Material hitImpactMaterialTemplate;

        [Header("Character Overlay Visualizer & Target Space")]
        [Tooltip("When true (default), renders ONLY the original straight piercing impact line centered on the hit contact point (never draws curved crescent Wind/Main/Edge arcs or circular ring sparks).")]
        [SerializeField] private bool straightImpactLineOnly = true;
        [Tooltip("When true, Hit-Confirmed VFX renders cleanly ON TOP of the struck character (ZTest Always, queue 3265) so body meshes never clip or hide the impact line.")]
        [SerializeField] private bool overlayOnTopOfCharacter = true;
        [Tooltip("Target-overlay contrast & crisp edge separation strength [0..1] when drawn over bright character surfaces (0 = raw baseline compositing; preserves exact shape, color, and direction).")]
        [Range(0f, 1f)] [SerializeField] private float overlayHighlightStrength = 0.85f;
        [Tooltip("When true, anchors position in the struck target's local/object space around the hit contact point so the VFX rides with the target during recoil/movement (freezes safely on killing blow).")]
        [SerializeField] private bool anchorToTargetObjectSpace = true;
        [Tooltip("0 = authoritative collider/hurtbox HitPoint (default), 1 = TargetAimPoint.")]
        [Range(0f, 1f)] [SerializeField] private float hitPointBlend = 0.0f;
        [Tooltip("Small outward standoff along HitNormal (0.0 by default so straight overlay line spawns at the exact collision HitPoint).")]
        [Range(0f, 0.25f)] [SerializeField] private float surfaceNormalOffset = 0.0f;
        [Tooltip("Additional world-space vertical offset added to the hit contact point (0.0 by default).")]
        [SerializeField] private float verticalOffset = 0.0f;

        [Header("Attack-Direction Alignment (Matches Main Swing Slash)")]
        [Tooltip("Default CameraOverlayDirectional faces the camera visualizer plane and reuses the exact Main Swing Slash direction and CW/CCW handedness.")]
        [SerializeField] private SwordSlashOrientationMode orientationMode = SwordSlashOrientationMode.CameraOverlayDirectional;
        [Tooltip("Optional randomized angular spread (+/- deg); default 0.0 so Hit-Confirmed VFX matches Main Swing Slash direction exactly without random jitter.")]
        [Range(0f, 45f)] [SerializeField] private float randomAngleJitterDegrees = 0.0f;
        [Tooltip("Optional static angular offset (deg) added around the slash plane normal.")]
        [Range(-90f, 90f)] [SerializeField] private float impactAngleOffsetDegrees = 0.0f;
        [Tooltip("Optional static pitch tilt (deg) used only in ImpactPlaneWorldSpace mode.")]
        [Range(-45f, 45f)] [SerializeField] private float impactCrossPitchDegrees = 0.0f;
        [Tooltip("Optional gentle readability tilt (deg) used only in ImpactPlaneWorldSpace mode.")]
        [Range(0f, 30f)] [SerializeField] private float maxEdgeOnReadabilityTiltDeg = 10.0f;
        [Range(-180f, 180f)] [SerializeField] private float rollOffsetDegrees = 0.0f;
        [Tooltip("Legacy FaceCameraUpright mode option: tilt crescent slightly with screen-space attack angle.")]
        [SerializeField] private bool alignRollToAttack = true;
        [Range(0f, 90f)] [SerializeField] private float maxAttackRollDegrees = 90.0f;

        [Header("Hit Slash Scale & Sorting")]
        [SerializeField] private SwordSlashScaleMode scaleMode = SwordSlashScaleMode.Fixed;
        [Min(0.4f)] [SerializeField] private float fixedWorldWidth = 1.65f;
        [Min(0.4f)] [SerializeField] private float minWidth = 1.05f;
        [Min(0.6f)] [SerializeField] private float maxWidth = 2.60f;
        [SerializeField] private Vector3 impactShapeScale = Vector3.one;
        [SerializeField] private int sortingOrderOffset = 6;
        [SerializeField] private bool useUnscaledTime = false;

        [Header("Hit Confirmation Gates")]
        [SerializeField] private bool spawnOnBlockedHit = false;
        [SerializeField] private bool spawnOnZeroDamageHit = false;

        private readonly ActiveHitSlash[] slashes = new ActiveHitSlash[MaxActiveSlashes];
        private readonly ActiveSpark[] sparks = new ActiveSpark[MaxActiveSparks];
        private readonly SwingTargetDedupKey[] dedupSwingTargetKeys = new SwingTargetDedupKey[DedupRingCapacity];
        private int dedupWriteIndex;
        private float vfxClockSec;
        private float lastRandomAngleDeg;
        private bool hasLastRandomAngle;

        private readonly Vector3[] sparkVerts = new Vector3[MaxActiveSparks * 4];
        private readonly Vector2[] sparkUvs = new Vector2[MaxActiveSparks * 4];
        private readonly Color[] sparkColors = new Color[MaxActiveSparks * 4];
        private readonly int[] sparkTris = new int[MaxActiveSparks * 6];

        private GameObject poolRoot;
        private Mesh sparkBatchMesh;
        private MeshRenderer sparkBatchRenderer;
        private Material sparkBatchMat;
        private bool initialized;
        private bool appliedOverlayState;
        private float appliedHighlightStrength = -1f;
        private uint rngState = 0x9E3779B9u;
        private int totalHitSlashesPlayed;
        private int totalSparksSpawned;
        private int totalImpactsPopped;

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

        public int TotalHitSlashesPlayed => totalHitSlashesPlayed;
        public int TotalSparksSpawned => totalSparksSpawned;
        public int TotalImpactsPopped => totalImpactsPopped;
        public Transform PoolRootTransform => poolRoot != null ? poolRoot.transform : null;

        public bool StraightImpactLineOnly
        {
            get => straightImpactLineOnly;
            set
            {
                if (straightImpactLineOnly == value) return;
                straightImpactLineOnly = value;
                if (straightImpactLineOnly)
                {
                    DisableCurvedArcRenderers();
                }
            }
        }
        public bool OverlayOnTopOfCharacter
        {
            get => overlayOnTopOfCharacter;
            set
            {
                if (overlayOnTopOfCharacter == value) return;
                overlayOnTopOfCharacter = value;
                SyncAllPooledOverlayStates();
            }
        }
        public float OverlayHighlightStrength
        {
            get => overlayHighlightStrength;
            set
            {
                float clamped = Mathf.Clamp01(value);
                if (Mathf.Approximately(overlayHighlightStrength, clamped)) return;
                overlayHighlightStrength = clamped;
                SyncAllPooledOverlayStates();
            }
        }
        public bool AnchorToTargetObjectSpace { get => anchorToTargetObjectSpace; set => anchorToTargetObjectSpace = value; }
        public float HitPointBlend { get => hitPointBlend; set => hitPointBlend = Mathf.Clamp01(value); }
        public float SurfaceNormalOffset { get => surfaceNormalOffset; set => surfaceNormalOffset = Mathf.Clamp(value, 0f, 0.25f); }
        public float VerticalOffset { get => verticalOffset; set => verticalOffset = value; }
        public SwordSlashOrientationMode OrientationMode { get => orientationMode; set => orientationMode = value; }
        public float RandomAngleJitterDegrees { get => randomAngleJitterDegrees; set => randomAngleJitterDegrees = Mathf.Clamp(value, 0f, 45f); }
        public float ImpactAngleOffsetDegrees { get => impactAngleOffsetDegrees; set => impactAngleOffsetDegrees = Mathf.Clamp(value, -90f, 90f); }
        public float ImpactCrossPitchDegrees { get => impactCrossPitchDegrees; set => impactCrossPitchDegrees = Mathf.Clamp(value, -45f, 45f); }
        public float MaxEdgeOnReadabilityTiltDeg { get => maxEdgeOnReadabilityTiltDeg; set => maxEdgeOnReadabilityTiltDeg = Mathf.Clamp(value, 0f, 30f); }
        public float RollOffsetDegrees { get => rollOffsetDegrees; set => rollOffsetDegrees = value; }
        public Vector3 ImpactShapeScale { get => impactShapeScale; set => impactShapeScale = value; }
        public bool AlignRollToAttack { get => alignRollToAttack; set => alignRollToAttack = value; }
        public float MaxAttackRollDegrees { get => maxAttackRollDegrees; set => maxAttackRollDegrees = Mathf.Clamp(value, 0f, 90f); }
        public SwordSlashScaleMode ScaleMode { get => scaleMode; set => scaleMode = value; }
        public float FixedWorldWidth { get => fixedWorldWidth; set => fixedWorldWidth = Mathf.Max(0.4f, value); }
        public float MinWidth { get => minWidth; set => minWidth = Mathf.Max(0.4f, value); }
        public float MaxWidth { get => maxWidth; set => maxWidth = Mathf.Max(minWidth, value); }
        public int SortingOrderOffset { get => sortingOrderOffset; set => sortingOrderOffset = value; }
        public bool UseUnscaledTime { get => useUnscaledTime; set => useUnscaledTime = value; }
        public bool SpawnOnBlockedHit { get => spawnOnBlockedHit; set => spawnOnBlockedHit = value; }
        public bool SpawnOnZeroDamageHit { get => spawnOnZeroDamageHit; set => spawnOnZeroDamageHit = value; }

        public void ConfigureTemplates(
            SwordSlashVfxPreset hitDefaultPreset,
            SwordSlashVfxPreset hitCritPreset,
            Material mainMat = null,
            Material edgeMat = null,
            Material windMat = null,
            Material sparkMat = null,
            Material impactMat = null)
        {
            if (hitDefaultPreset != null) defaultHitPreset = hitDefaultPreset;
            if (hitCritPreset != null) critHitPreset = hitCritPreset;
            if (mainMat != null) hitMainMaterialTemplate = mainMat;
            if (edgeMat != null) hitEdgeMaterialTemplate = edgeMat;
            if (windMat != null) hitWindMaterialTemplate = windMat;
            if (sparkMat != null) hitSparkMaterialTemplate = sparkMat;
            if (impactMat != null) hitImpactMaterialTemplate = impactMat;
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnDisable()
        {
            HideAllRenderers();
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
            DestroyRuntimeObject(poolRoot);
        }

        public void EnsureInitialized()
        {
            if (initialized) return;

            for (int i = 0; i < slashes.Length; i++)
            {
                slashes[i].Schedule = new ScheduledSpark[MaxSparksPerSlash];
            }

            rngState ^= (uint)(GetInstanceID() * 747796405u + 2891336453u);
            if (rngState == 0u) rngState = 0x9E3779B9u;

            if (Application.isPlaying)
            {
                BuildRendererPool();
            }

            initialized = true;
        }

        /// <summary>
        /// Spawns one Hit-Confirmed Slash layered cleanly on top of the struck target in target object
        /// space, aligned across 360 deg to the incoming attack direction (with controlled angle jitter).
        /// Never fires on whiff, miss, or invalid target.
        /// </summary>
        public bool PlayAtHit(in SwordSlashHitContext context)
        {
            if (context.WasBlocked && !spawnOnBlockedHit)
                return false;

            if (!context.Accepted && !(context.WasBlocked && spawnOnBlockedHit))
                return false;

            float totalDamage = context.DamageDealt + context.ShieldDamageDealt;
            if (totalDamage <= 0f && !spawnOnZeroDamageHit && !(context.WasBlocked && spawnOnBlockedHit))
                return false;

            if (context.SwingId > 0 && context.TargetId != 0 && HasAlreadySpawnedForSwingTarget(context.AttackerId, context.SwingId, context.TargetId))
                return false;

            EnsureInitialized();
            if (Application.isPlaying && poolRoot == null)
            {
                BuildRendererPool();
            }

            Vector3 resolvedNormal = context.HitNormal.sqrMagnitude > 1e-5f
                ? context.HitNormal.normalized
                : (context.AttackDirection.sqrMagnitude > 1e-5f ? -context.AttackDirection.normalized : Vector3.up);
            Vector3 resolvedAttackDir = context.AttackDirection.sqrMagnitude > 1e-5f
                ? context.AttackDirection.normalized
                : Vector3.right;

            Vector3 aimPt = context.TargetAimPoint.sqrMagnitude > 1e-6f ? context.TargetAimPoint : context.HitPoint;
            float blend = Mathf.Clamp01(hitPointBlend);
            Vector3 basePos = blend > 1e-5f ? Vector3.Lerp(context.HitPoint, aimPt, blend) : context.HitPoint;
            Vector3 spawnWorldPos = basePos + resolvedNormal * surfaceNormalOffset + Vector3.up * verticalOffset;

            ComputeHitSpawnOrientationAndDirection(
                in context,
                resolvedNormal,
                resolvedAttackDir,
                out Quaternion spawnWorldRot,
                out bool clockwise,
                out float appliedDirAngleDeg,
                out float appliedRandomAngleDeg);

            float worldWidth = scaleMode == SwordSlashScaleMode.FitTarget && context.TargetRadius > 0.05f
                ? Mathf.Clamp(context.TargetRadius * 2.2f, minWidth, Mathf.Max(minWidth, maxWidth))
                : Mathf.Max(0.4f, fixedWorldWidth);
            float worldRadius = Mathf.Clamp(worldWidth * 0.5f, 0.25f, 8.0f);

            SwordSlashSettings settings;
            if (context.IsCrit)
            {
                SwordSlashVfxPreset chosenCrit = critHitPreset != null ? critHitPreset : (context.PresetOverride != null ? context.PresetOverride : defaultHitPreset);
                settings = chosenCrit != null
                    ? chosenCrit.ToSettings().WithArcColor(new Color(1.00f, 0.80f, 0.24f, 1f))
                    : CreateCompactHitImpactDefaults(isCrit: true);
            }
            else
            {
                SwordSlashVfxPreset chosen = context.PresetOverride != null ? context.PresetOverride : defaultHitPreset;
                settings = chosen != null
                    ? chosen.ToSettings()
                    : CreateCompactHitImpactDefaults(isCrit: false);
            }

            if (!settings.Enabled) return false;

            if (context.SwingId > 0 && context.TargetId != 0)
            {
                RecordSwingTargetSpawn(context.AttackerId, context.SwingId, context.TargetId);
            }

            // Anchor position in target's object space; only rotate with target in 3D surface-decal mode so
            // CameraOverlayDirectional stays 100% readable on top of the character even if the target spins!
            Transform targetAnchor = anchorToTargetObjectSpace ? context.TargetTransform : null;
            bool attachedToTargetOS = targetAnchor != null;
            bool trackTargetRot = attachedToTargetOS && orientationMode == SwordSlashOrientationMode.ImpactPlaneWorldSpace;
            Vector3 localPosOS = attachedToTargetOS ? targetAnchor.InverseTransformPoint(spawnWorldPos) : Vector3.zero;
            Quaternion localRotOS = trackTargetRot ? Quaternion.Inverse(targetAnchor.rotation) * spawnWorldRot : Quaternion.identity;

            int slot = FindFreeSlashSlot();
            float lifetime = Mathf.Clamp(settings.TotalLifetimeSec, 0.12f, 2.00f);
            int sortingOrder = context.SortingOrder + sortingOrderOffset;

            Mesh mainMesh = SwordSlashMeshKit.GetOrCreateHitMainArcMesh(clockwise);
            Mesh windMesh = SwordSlashMeshKit.GetOrCreateHitWindArcMesh(clockwise);
            Mesh impactMesh = SwordSlashMeshKit.GetOrCreateHitImpactLineQuadMesh();

            ref ActiveHitSlash s = ref slashes[slot];
            s.Alive = true;
            s.TargetAnchor = targetAnchor;
            s.AnchoredToTargetObjectSpace = attachedToTargetOS;
            s.TrackTargetRotation = trackTargetRot;
            s.LocalPosOS = localPosOS;
            s.LocalRotOS = localRotOS;
            s.WorldPos = spawnWorldPos;
            s.WorldRot = spawnWorldRot;
            s.Radius = worldRadius;
            s.Clockwise = clockwise;
            s.IsCrit = context.IsCrit;
            s.AttackerId = context.AttackerId;
            s.SwingId = context.SwingId;
            s.TargetId = context.TargetId;
            s.SurfaceNormalWS = resolvedNormal;
            s.AttackDirectionWS = resolvedAttackDir;
            s.AppliedDirectionAngleDeg = appliedDirAngleDeg;
            s.AppliedRandomAngleDeg = appliedRandomAngleDeg;
            s.SortingLayerId = context.SortingLayerId;
            s.SortingOrder = sortingOrder;
            s.Elapsed = 0f;
            s.TotalLifetime = lifetime;
            s.Seed = NextFloat01() * 11.7f;
            s.Settings = settings;
            s.ImpactShownThisPlay = false;
            s.LastImpactSample = default;

            int count = straightImpactLineOnly ? 0 : Mathf.Clamp(settings.SparkCount, 0, MaxSparksPerSlash);
            s.ScheduledSparkCount = count;
            for (int k = 0; k < count; k++)
            {
                float t = count > 1
                    ? Mathf.Lerp(0.05f, 0.95f, (k + 0.5f) / count)
                    : 0.50f;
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

            if (s.WindFilter != null) s.WindFilter.sharedMesh = windMesh;
            if (s.MainFilter != null) s.MainFilter.sharedMesh = mainMesh;
            if (s.EdgeFilter != null) s.EdgeFilter.sharedMesh = mainMesh;
            if (s.ImpactFilter != null) s.ImpactFilter.sharedMesh = impactMesh;

            ApplySortingAndHide(s.WindRenderer, context.SortingLayerId, sortingOrder);
            ApplySortingAndHide(s.MainRenderer, context.SortingLayerId, sortingOrder + 1);
            ApplySortingAndHide(s.EdgeRenderer, context.SortingLayerId, sortingOrder + 2);
            ApplySortingAndHide(s.ImpactRenderer, context.SortingLayerId, sortingOrder + 4);
            if (sparkBatchRenderer != null)
            {
                sparkBatchRenderer.sortingLayerID = context.SortingLayerId;
                sparkBatchRenderer.sortingOrder = sortingOrder + 3;
            }

            Texture texMain = ResolveTexMain(in settings);
            Texture texEdge = ResolveTexEdge(in settings);
            Texture texNoise = ResolveTexNoise(in settings);
            float zTestVal = overlayOnTopOfCharacter ? (float)CompareFunction.Always : (float)CompareFunction.LessEqual;
            float hi = overlayOnTopOfCharacter ? Mathf.Clamp01(overlayHighlightStrength) : 0f;

            if (s.WindMat != null)
            {
                if (texNoise != null) s.WindMat.SetTexture(PropNoiseTex, texNoise);
                s.WindMat.SetColor(PropWindColor, settings.WindColor);
                s.WindMat.SetFloat(PropSeed, s.Seed);
                ApplyOverlayRenderState(s.WindMat, zTestVal, overlayOnTopOfCharacter ? OverlayQueueWind : WorldQueueWind, hi * 0.35f, 1.0f);
            }
            if (s.MainMat != null)
            {
                if (texMain != null) s.MainMat.SetTexture(PropMainTex, texMain);
                if (texNoise != null) s.MainMat.SetTexture(PropNoiseTex, texNoise);
                s.MainMat.SetColor(PropColor, settings.Color);
                s.MainMat.SetFloat(PropSeed, s.Seed);
                ApplyOverlayRenderState(s.MainMat, zTestVal, overlayOnTopOfCharacter ? OverlayQueueMain : WorldQueueMain, hi, Mathf.Lerp(1.0f, 1.32f, hi));
            }
            if (s.EdgeMat != null)
            {
                if (texEdge != null) s.EdgeMat.SetTexture(PropEdgeTex, texEdge);
                if (texNoise != null) s.EdgeMat.SetTexture(PropNoiseTex, texNoise);
                s.EdgeMat.SetColor(PropColor, settings.Color);
                s.EdgeMat.SetFloat(PropHdrIntensity, settings.HdrIntensity);
                s.EdgeMat.SetFloat(PropSeed, s.Seed);
                ApplyOverlayRenderState(s.EdgeMat, zTestVal, overlayOnTopOfCharacter ? OverlayQueueEdge : WorldQueueEdge, hi * 0.90f, 1.0f);
            }
            if (s.ImpactMat != null)
            {
                s.ImpactMat.SetColor(PropColor, settings.ImpactColor);
                s.ImpactMat.SetFloat(PropHdrIntensity, settings.ImpactHDRIntensity);
                s.ImpactMat.SetFloat(PropImpactAlpha, 0f);
                if (s.ImpactMat.HasProperty(PropCenteredProfile))
                {
                    s.ImpactMat.SetFloat(PropCenteredProfile, straightImpactLineOnly ? 1.0f : 0.0f);
                }
                ApplyOverlayRenderState(s.ImpactMat, zTestVal, overlayOnTopOfCharacter ? OverlayQueueImpact : WorldQueueImpact, hi, 1.0f);
            }
            if (sparkBatchMat != null)
            {
                ApplyOverlayRenderState(sparkBatchMat, zTestVal, overlayOnTopOfCharacter ? OverlayQueueSpark : WorldQueueSpark, hi * 0.78f, 1.0f);
            }
            appliedOverlayState = overlayOnTopOfCharacter;
            appliedHighlightStrength = overlayHighlightStrength;

            totalHitSlashesPlayed++;
            DevLog.Action("HitSlash", "PlayAtHit",
                $"host={name} swing={context.SwingId} target={context.TargetId} straightLine={straightImpactLineOnly} overlay={overlayOnTopOfCharacter} targetOS={attachedToTargetOS} mode={orientationMode} cw={clockwise} dirDeg={appliedDirAngleDeg:+0.0;-0.0} randDeg={appliedRandomAngleDeg:+0.0;-0.0} pos=({spawnWorldPos.x:F2},{spawnWorldPos.y:F2},{spawnWorldPos.z:F2}) r={worldRadius:F2}");
            return true;
        }

        public void ClearAll()
        {
            for (int i = 0; i < slashes.Length; i++)
            {
                slashes[i].Alive = false;
                slashes[i].TargetAnchor = null;
                slashes[i].AnchoredToTargetObjectSpace = false;
                slashes[i].TrackTargetRotation = false;
                slashes[i].IsCrit = false;
                slashes[i].AttackerId = 0;
                slashes[i].SwingId = 0;
                slashes[i].TargetId = 0;
                slashes[i].SortingLayerId = 0;
                slashes[i].SortingOrder = 0;
                slashes[i].ImpactShownThisPlay = false;
                slashes[i].LastImpactSample = default;
            }
            for (int i = 0; i < sparks.Length; i++) sparks[i].Alive = false;
            ClearSwingDeduplicationHistory();
            HideAllRenderers();
        }

        public void ClearSwingDeduplicationHistory()
        {
            for (int i = 0; i < dedupSwingTargetKeys.Length; i++) dedupSwingTargetKeys[i] = default;
            dedupWriteIndex = 0;
        }

        public void NotifySwingEnded(int attackerId, int swingId)
        {
            if (swingId <= 0) return;
            for (int i = 0; i < dedupSwingTargetKeys.Length; i++)
            {
                if (dedupSwingTargetKeys[i].Valid &&
                    dedupSwingTargetKeys[i].AttackerId == attackerId &&
                    dedupSwingTargetKeys[i].SwingId == swingId)
                {
                    dedupSwingTargetKeys[i].Valid = false;
                }
            }
        }

        public bool TryGetActiveSlashState(
            int slotIndex,
            out Vector3 worldPos,
            out Quaternion worldRot,
            out float radius,
            out bool clockwise,
            out bool isCrit,
            out Color arcColor,
            out Color impactColor,
            out int swingId,
            out int targetId,
            out int sortingOrder)
        {
            worldPos = Vector3.zero;
            worldRot = Quaternion.identity;
            radius = 0f;
            clockwise = true;
            isCrit = false;
            arcColor = Color.white;
            impactColor = Color.white;
            swingId = 0;
            targetId = 0;
            sortingOrder = 0;

            if (slotIndex < 0 || slotIndex >= slashes.Length || !slashes[slotIndex].Alive) return false;
            ref readonly ActiveHitSlash s = ref slashes[slotIndex];
            worldPos = s.WorldPos;
            worldRot = s.WorldRot;
            radius = s.Radius;
            clockwise = s.Clockwise;
            isCrit = s.IsCrit;
            arcColor = s.Settings.Color;
            impactColor = s.Settings.ImpactColor;
            swingId = s.SwingId;
            targetId = s.TargetId;
            sortingOrder = s.SortingOrder;
            return true;
        }

        public bool TryGetActiveHitTargetSpaceState(
            int slotIndex,
            out bool anchoredToTargetOS,
            out Transform targetAnchor,
            out Vector3 localPosOS,
            out Quaternion localRotOS,
            out float appliedDirectionAngleDeg,
            out float appliedRandomAngleDeg)
        {
            anchoredToTargetOS = false;
            targetAnchor = null;
            localPosOS = Vector3.zero;
            localRotOS = Quaternion.identity;
            appliedDirectionAngleDeg = 0f;
            appliedRandomAngleDeg = 0f;

            if (slotIndex < 0 || slotIndex >= slashes.Length || !slashes[slotIndex].Alive) return false;
            ref readonly ActiveHitSlash s = ref slashes[slotIndex];
            anchoredToTargetOS = s.AnchoredToTargetObjectSpace;
            targetAnchor = s.TargetAnchor;
            localPosOS = s.LocalPosOS;
            localRotOS = s.LocalRotOS;
            appliedDirectionAngleDeg = s.AppliedDirectionAngleDeg;
            appliedRandomAngleDeg = s.AppliedRandomAngleDeg;
            return true;
        }

        public bool TryGetActiveHitVisualMetrics(
            int slotIndex,
            out Vector3 worldPos,
            out Quaternion worldRot,
            out Vector3 worldScale,
            out float effectiveOpacity,
            out float effectiveCoreIntensity,
            out float effectiveHdrIntensity,
            out float totalLifetime)
        {
            worldPos = Vector3.zero;
            worldRot = Quaternion.identity;
            worldScale = Vector3.zero;
            effectiveOpacity = 0f;
            effectiveCoreIntensity = 0f;
            effectiveHdrIntensity = 0f;
            totalLifetime = 0f;

            if (slotIndex < 0 || slotIndex >= slashes.Length || !slashes[slotIndex].Alive) return false;
            ref readonly ActiveHitSlash s = ref slashes[slotIndex];
            Vector3 safeShape = new(
                Mathf.Max(0.25f, impactShapeScale.x),
                Mathf.Max(0.25f, impactShapeScale.y),
                Mathf.Max(0.25f, impactShapeScale.z));
            worldPos = s.WorldPos;
            worldRot = s.WorldRot;
            worldScale = safeShape * s.Radius;
            effectiveOpacity = s.Settings.Color.a;
            effectiveCoreIntensity = 1.0f;
            effectiveHdrIntensity = s.Settings.HdrIntensity;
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

            if (slotIndex < 0 || slotIndex >= slashes.Length || !slashes[slotIndex].Alive) return false;
            ref readonly ActiveHitSlash s = ref slashes[slotIndex];
            if (!s.Settings.ImpactEnabled || !s.LastImpactSample.Visible) return false;

            ComputeImpactQuadPose(in s, in s.LastImpactSample, out anchorWorldPos, out quadWorldRot, out quadWorldScale);
            float leftFrac = straightImpactLineOnly ? SwordSlashMeshKit.HitImpactPivotHalfFraction : SwordSlashMeshKit.ImpactPivotLeftFraction;
            float rightFrac = straightImpactLineOnly ? SwordSlashMeshKit.HitImpactPivotHalfFraction : SwordSlashMeshKit.ImpactPivotRightFraction;
            leftEndWorldPos = anchorWorldPos + quadWorldRot * new Vector3(-leftFrac * quadWorldScale.x, 0f, 0f);
            rightEndWorldPos = anchorWorldPos + quadWorldRot * new Vector3(rightFrac * quadWorldScale.x, 0f, 0f);
            alpha = s.LastImpactSample.Alpha;
            impactColor = s.Settings.ImpactColor;
            return true;
        }

        private void LateUpdate()
        {
            float dt = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            StepVfx(dt);
        }

        public void StepVfx(float dt)
        {
            if (!initialized) return;
            dt = Mathf.Max(0f, dt);
            vfxClockSec += dt;

            for (int i = 0; i < slashes.Length; i++)
            {
                ref ActiveHitSlash s = ref slashes[i];
                if (!s.Alive) continue;

                // Keep hit position attached to struck target's local/object space while active;
                // freeze cleanly at last world pose on killing blow or target disable/destroy.
                if (s.AnchoredToTargetObjectSpace)
                {
                    if (s.TargetAnchor != null && s.TargetAnchor.gameObject.activeInHierarchy)
                    {
                        s.WorldPos = s.TargetAnchor.TransformPoint(s.LocalPosOS);
                        if (s.TrackTargetRotation)
                        {
                            s.WorldRot = s.TargetAnchor.rotation * s.LocalRotOS;
                        }
                    }
                    else
                    {
                        s.AnchoredToTargetObjectSpace = false;
                        s.TargetAnchor = null;
                    }
                }

                s.Elapsed += dt;
                float a = Mathf.Clamp01(s.Elapsed / Mathf.Max(0.05f, s.TotalLifetime));

                if (s.Settings.ImpactEnabled)
                {
                    SwordSlashImpactSample imp = SwordSlashImpactSample.Evaluate(
                        a,
                        s.Settings.ImpactEnabled,
                        s.Settings.ImpactStartAge,
                        s.Settings.ImpactPeakAge,
                        s.Settings.ImpactEndAge);
                    if (imp.Visible && !s.ImpactShownThisPlay)
                    {
                        s.ImpactShownThisPlay = true;
                        totalImpactsPopped++;
                    }
                    s.LastImpactSample = imp;
                }
                else
                {
                    s.LastImpactSample = default;
                }

                for (int k = 0; k < s.ScheduledSparkCount; k++)
                {
                    ref ScheduledSpark sp = ref s.Schedule[k];
                    if (!sp.Spawned && a >= sp.SpawnAgeNorm)
                    {
                        sp.Spawned = true;
                        SpawnTangentSpark(in s, in sp);
                    }
                }

                if (s.Elapsed >= s.TotalLifetime)
                {
                    s.Alive = false;
                    s.TargetAnchor = null;
                    s.AnchoredToTargetObjectSpace = false;
                    s.LastImpactSample = default;
                }
            }

            for (int i = 0; i < sparks.Length; i++)
            {
                ref ActiveSpark sp = ref sparks[i];
                if (!sp.Alive) continue;

                sp.Elapsed += dt;
                if (sp.Elapsed >= sp.Duration)
                {
                    sp.Alive = false;
                    continue;
                }

                sp.WorldPos += sp.VelocityWS * dt;
                sp.VelocityWS *= Mathf.Exp(-3.0f * dt);
            }

            UpdatePooledRenderers();
        }

        private void ComputeHitSpawnOrientationAndDirection(
            in SwordSlashHitContext context,
            Vector3 resolvedNormal,
            Vector3 resolvedAttackDir,
            out Quaternion worldRot,
            out bool clockwise,
            out float appliedDirectionAngleDeg,
            out float appliedRandomAngleDeg)
        {
            appliedDirectionAngleDeg = 0f;
            appliedRandomAngleDeg = 0f;

            Camera cam = ResolveActiveViewCamera(context.ViewCamera);
            Vector3 camForward = cam != null ? cam.transform.forward : Vector3.forward;
            Vector3 camUp = cam != null ? cam.transform.up : Vector3.up;
            Vector3 camRight = cam != null ? cam.transform.right : Vector3.right;

            if (orientationMode == SwordSlashOrientationMode.CameraOverlayDirectional)
            {
                // Layered VFX visualizer plane facing the camera view:
                //   local +X = +camRight, local +Y = -camForward (normal toward camera), local +Z = +camUp
                Quaternion baseRot = Quaternion.LookRotation(camUp, -camForward);

                if (context.HasMainSwingOrientation)
                {
                    // Reuse the exact rendered Main Swing Slash sweep direction & CW/CCW handedness directly
                    // instead of approximating from HitNormal or applying random jitter.
                    Vector3 mainDirWS = context.MainSwingDirectionProfile == SwordSlashDirectionProfile.ForwardThrust
                        ? (context.MainSwingWorldRot * Vector3.forward)
                        : (context.MainSwingClockwise
                            ? (context.MainSwingWorldRot * Vector3.right)
                            : (context.MainSwingWorldRot * Vector3.left));

                    float screenX = Vector3.Dot(mainDirWS, camRight);
                    float screenY = Vector3.Dot(mainDirWS, camUp);

                    if (screenX * screenX + screenY * screenY < 0.01f)
                    {
                        Vector3 fallbackAxis = context.MainSwingClockwise
                            ? (context.MainSwingWorldRot * Vector3.right)
                            : (context.MainSwingWorldRot * Vector3.left);
                        screenX = Vector3.Dot(fallbackAxis, camRight);
                        screenY = Vector3.Dot(fallbackAxis, camUp);
                        if (screenX * screenX + screenY * screenY < 0.01f)
                        {
                            screenX = context.MainSwingClockwise ? 1f : -1f;
                            screenY = 0f;
                        }
                    }

                    clockwise = context.MainSwingClockwise;
                    // Unity left-handed AngleAxis(roll, +Y):
                    //   +X points at screen angle (-roll); -X points at screen angle (180 - roll).
                    // Match exact 360 deg Main Swing screen angle phi = atan2(screenY, screenX):
                    //   CW (+X travel): roll = -phi
                    //   CCW (-X travel, flipped 180 in ComputeImpactQuadPose): roll = 180 - phi
                    float phiDeg = Mathf.Atan2(screenY, screenX) * Mathf.Rad2Deg;
                    appliedDirectionAngleDeg = Mathf.DeltaAngle(0f, clockwise ? -phiDeg : (180f - phiDeg));
                }
                else
                {
                    Vector3 atkDir = resolvedAttackDir;
                    float screenX = Vector3.Dot(atkDir, camRight);
                    float screenY = Vector3.Dot(atkDir, camUp);

                    if (screenX * screenX + screenY * screenY < 0.04f)
                    {
                        Vector3 fallback = Vector3.Cross(resolvedNormal, camUp);
                        if (fallback.sqrMagnitude < 1e-4f) fallback = camRight;
                        fallback.Normalize();
                        screenX = Vector3.Dot(fallback, camRight);
                        screenY = Vector3.Dot(fallback, camUp);
                        if (screenX * screenX + screenY * screenY < 0.01f)
                        {
                            screenX = 1f;
                            screenY = 0f;
                        }
                    }

                    clockwise = screenX >= -1e-4f;
                    float angleDeg = Mathf.Atan2(screenY, Mathf.Abs(screenX)) * Mathf.Rad2Deg;
                    appliedDirectionAngleDeg = clockwise ? -angleDeg : +angleDeg;
                }

                appliedRandomAngleDeg = RollAntiRepeatRandomAngle();

                float totalRoll = appliedDirectionAngleDeg + appliedRandomAngleDeg + impactAngleOffsetDegrees + rollOffsetDegrees;
                worldRot = Mathf.Abs(totalRoll) > 0.01f
                    ? baseRot * Quaternion.AngleAxis(totalRoll, Vector3.up)
                    : baseRot;
                return;
            }

            if (orientationMode == SwordSlashOrientationMode.ImpactPlaneWorldSpace)
            {
                Vector3 planeNormal = resolvedNormal.sqrMagnitude > 1e-5f
                    ? resolvedNormal.normalized
                    : -resolvedAttackDir;

                Vector3 sweepTangent = Vector3.ProjectOnPlane(resolvedAttackDir, planeNormal);
                if (sweepTangent.sqrMagnitude < 1e-4f)
                {
                    sweepTangent = Vector3.Cross(Vector3.up, planeNormal);
                    if (sweepTangent.sqrMagnitude < 1e-4f)
                        sweepTangent = Vector3.Cross(Vector3.right, planeNormal);
                }
                sweepTangent.Normalize();

                if (cam != null && maxEdgeOnReadabilityTiltDeg > 0.01f)
                {
                    Vector3 toCam = cam.orthographic ? -camForward : (cam.transform.position - context.HitPoint);
                    float viewDot = Vector3.Dot(planeNormal, toCam.normalized);
                    float absDot = Mathf.Abs(viewDot);
                    const float edgeOnThreshold = 0.22f;
                    if (absDot < edgeOnThreshold)
                    {
                        float edgeFactor = 1f - (absDot / edgeOnThreshold);
                        Vector3 desiredNormal = Vector3.ProjectOnPlane(viewDot >= 0f ? toCam : -toCam, sweepTangent);
                        if (desiredNormal.sqrMagnitude > 1e-5f)
                        {
                            desiredNormal.Normalize();
                            float signedAngle = Vector3.SignedAngle(planeNormal, desiredNormal, sweepTangent);
                            float tiltDeg = Mathf.Clamp(signedAngle, -maxEdgeOnReadabilityTiltDeg, maxEdgeOnReadabilityTiltDeg) * edgeFactor;
                            planeNormal = (Quaternion.AngleAxis(tiltDeg, sweepTangent) * planeNormal).normalized;
                        }
                    }
                }

                Vector3 arcApex = Vector3.Cross(sweepTangent, planeNormal);
                if (arcApex.sqrMagnitude < 1e-5f)
                {
                    arcApex = Vector3.Cross(Vector3.right, planeNormal);
                    if (arcApex.sqrMagnitude < 1e-5f) arcApex = Vector3.forward;
                }
                arcApex.Normalize();

                Quaternion geomRot = Quaternion.LookRotation(arcApex, planeNormal);
                clockwise = true;
                appliedRandomAngleDeg = RollAntiRepeatRandomAngle();

                Quaternion offsetRot = Quaternion.identity;
                float totalYawRoll = appliedRandomAngleDeg + impactAngleOffsetDegrees + rollOffsetDegrees;
                if (Mathf.Abs(totalYawRoll) > 0.01f) offsetRot *= Quaternion.AngleAxis(totalYawRoll, Vector3.up);
                if (Mathf.Abs(impactCrossPitchDegrees) > 0.01f) offsetRot *= Quaternion.AngleAxis(impactCrossPitchDegrees, Vector3.right);
                worldRot = geomRot * offsetRot;
                return;
            }

            Vector3 legacyAtkDir = resolvedAttackDir;
            float legacyScreenX = Vector3.Dot(legacyAtkDir, camRight);
            float legacyScreenY = Vector3.Dot(legacyAtkDir, camUp);
            clockwise = legacyScreenX >= -1e-4f;

            Quaternion legacyBaseRot;
            switch (orientationMode)
            {
                case SwordSlashOrientationMode.AlignToAttackDirection:
                {
                    Vector3 flatDir = new(legacyAtkDir.x, 0f, legacyAtkDir.z);
                    if (flatDir.sqrMagnitude < 1e-4f) flatDir = Vector3.forward;
                    legacyBaseRot = Quaternion.LookRotation(flatDir.normalized, Vector3.up);
                    break;
                }
                case SwordSlashOrientationMode.AlignToHitNormal:
                {
                    Vector3 normal = resolvedNormal.sqrMagnitude > 1e-4f ? resolvedNormal.normalized : -camForward;
                    Vector3 up = Vector3.ProjectOnPlane(camUp, normal);
                    if (up.sqrMagnitude < 1e-4f) up = Vector3.ProjectOnPlane(Vector3.up, normal);
                    if (up.sqrMagnitude < 1e-4f) up = Vector3.forward;
                    legacyBaseRot = Quaternion.LookRotation(up.normalized, normal);
                    break;
                }
                default: // FaceCameraUpright
                    legacyBaseRot = Quaternion.LookRotation(camUp, -camForward);
                    break;
            }

            if (alignRollToAttack && maxAttackRollDegrees > 0.01f)
            {
                float rawDeg = Mathf.Atan2(legacyScreenY, Mathf.Max(0.10f, Mathf.Abs(legacyScreenX))) * Mathf.Rad2Deg;
                float clampedDeg = Mathf.Clamp(rawDeg, -maxAttackRollDegrees, maxAttackRollDegrees);
                appliedDirectionAngleDeg = clockwise ? -clampedDeg : +clampedDeg;
            }

            appliedRandomAngleDeg = RollAntiRepeatRandomAngle();
            float legacyTotalRoll = rollOffsetDegrees + appliedDirectionAngleDeg + appliedRandomAngleDeg;
            worldRot = Mathf.Abs(legacyTotalRoll) > 0.01f
                ? legacyBaseRot * Quaternion.AngleAxis(legacyTotalRoll, Vector3.up)
                : legacyBaseRot;
        }

        private float RollAntiRepeatRandomAngle()
        {
            if (randomAngleJitterDegrees <= 0.01f) return 0f;

            float raw = (NextFloat01() * 2f - 1f) * randomAngleJitterDegrees;
            if (hasLastRandomAngle && randomAngleJitterDegrees >= 6f &&
                Mathf.Abs(raw - lastRandomAngleDeg) < randomAngleJitterDegrees * 0.45f)
            {
                float shifted = lastRandomAngleDeg >= 0f
                    ? raw - randomAngleJitterDegrees * 0.85f
                    : raw + randomAngleJitterDegrees * 0.85f;
                raw = Mathf.Clamp(shifted, -randomAngleJitterDegrees, randomAngleJitterDegrees);
            }
            lastRandomAngleDeg = raw;
            hasLastRandomAngle = true;
            return raw;
        }

        public static SwordSlashSettings CreateCompactHitImpactDefaults(bool isCrit)
        {
            Color mainColor = isCrit ? new Color(1.00f, 0.80f, 0.24f, 1f) : Color.white;
            return new SwordSlashSettings(
                enabled: true,
                texMain: null,
                texEdge: null,
                texNoise: null,
                color: mainColor,
                hdrIntensity: isCrit ? 4.0f : 3.4f,
                windColor: new Color(0.85f, 0.82f, 0.78f, 1f),
                windAlpha: 0.0f,
                totalLifetimeSec: isCrit ? 0.58f : 0.52f,
                anchorFollowFraction: 1.0f,
                sparkCount: 0,
                sparkIntensity: isCrit ? 2.6f : 2.2f,
                sparkSpeedMin: 1.6f,
                sparkSpeedMax: 3.2f,
                sparkLengthMin: 0.08f,
                sparkLengthMax: 0.18f,
                sparkWidthMin: 0.012f,
                sparkWidthMax: 0.020f,
                sparkLifeMinSec: 0.10f,
                sparkLifeMaxSec: 0.22f,
                impactEnabled: true,
                impactColor: Color.white,
                impactHDRIntensity: isCrit ? 2.6f : 2.2f,
                impactLength: SwordSlashSettings.DefaultImpactLength,
                impactThickness: 0.038f,
                impactAnchorOffset: Vector2.zero,
                impactStartAge: 0.00f,
                impactPeakAge: 0.28f,
                impactEndAge: 1.00f,
                impactScale: isCrit ? 2.95f : 2.65f);
        }

        private void ComputeImpactQuadPose(
            in ActiveHitSlash s,
            in SwordSlashImpactSample imp,
            out Vector3 worldPos,
            out Quaternion worldRot,
            out Vector3 worldScale)
        {
            float flipSign = s.Clockwise ? 1f : -1f;
            Vector3 planeUpWS = s.WorldRot * Vector3.up;
            Vector3 anchorLocal = straightImpactLineOnly
                ? Vector3.zero
                : new Vector3(flipSign * s.Settings.ImpactAnchorOffset.x, 0f, s.Settings.ImpactAnchorOffset.y) * s.Radius;
            float planeOffset = (straightImpactLineOnly && overlayOnTopOfCharacter) ? 0f : ImpactPlaneOffset;
            worldPos = s.WorldPos + s.WorldRot * anchorLocal + planeUpWS * planeOffset;
            worldRot = s.Clockwise ? s.WorldRot : s.WorldRot * Quaternion.Euler(0f, 180f, 0f);
            float uniformScale = Mathf.Max(0.25f, s.Settings.ImpactScale) * s.Radius;
            worldScale = new Vector3(
                s.Settings.ImpactLength * imp.ScaleX * uniformScale,
                uniformScale,
                s.Settings.ImpactThickness * imp.ScaleY * uniformScale);
        }

        private void SpawnTangentSpark(in ActiveHitSlash slash, in ScheduledSpark spec)
        {
            int slot = FindFreeSparkSlot();
            float rLocal = (SwordSlashMeshKit.MainMidRadius + spec.RadialJitter) * slash.Radius;
            SwordSlashMeshKit.SampleRingPointAndTangent(slash.Clockwise, spec.ArcT, rLocal, out Vector3 localPos, out Vector3 localTan);

            Vector3 safeShape = new(
                Mathf.Max(0.25f, impactShapeScale.x),
                Mathf.Max(0.25f, impactShapeScale.y),
                Mathf.Max(0.25f, impactShapeScale.z));
            localPos = Vector3.Scale(localPos, safeShape);
            localTan = Vector3.Scale(localTan, safeShape);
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
                Intensity = slash.Settings.SparkIntensity
            };
            totalSparksSpawned++;
        }

        private void UpdatePooledRenderers()
        {
            if (poolRoot == null) return;

            if (appliedOverlayState != overlayOnTopOfCharacter ||
                !Mathf.Approximately(appliedHighlightStrength, overlayHighlightStrength))
            {
                SyncAllPooledOverlayStates();
            }

            Camera cam = ResolveActiveViewCamera(null);
            Vector3 camPos = cam != null ? cam.transform.position : transform.position + new Vector3(0f, 10f, -10f);
            bool camOrtho = cam != null && cam.orthographic;
            Vector3 camForward = cam != null ? cam.transform.forward : Vector3.down;

            for (int i = 0; i < slashes.Length; i++)
            {
                ref ActiveHitSlash s = ref slashes[i];
                if (!s.Alive)
                {
                    if (s.WindRenderer != null) s.WindRenderer.enabled = false;
                    if (s.MainRenderer != null) s.MainRenderer.enabled = false;
                    if (s.EdgeRenderer != null) s.EdgeRenderer.enabled = false;
                    if (s.ImpactRenderer != null) s.ImpactRenderer.enabled = false;
                    continue;
                }

                float a = Mathf.Clamp01(s.Elapsed / Mathf.Max(0.05f, s.TotalLifetime));
                SwordSlashTimelineSample tl = SwordSlashTimelineSample.Evaluate(a, s.Settings.WindAlpha);
                Vector3 planeUpWS = s.WorldRot * Vector3.up;
                Vector3 safeShape = new(
                    Mathf.Max(0.25f, impactShapeScale.x),
                    Mathf.Max(0.25f, impactShapeScale.y),
                    Mathf.Max(0.25f, impactShapeScale.z));
                Vector3 scaleVec = safeShape * s.Radius;

                if (straightImpactLineOnly)
                {
                    // Original straight-line Hit-Confirmed VFX: keep curved crescent arcs strictly hidden
                    if (s.WindRenderer != null) s.WindRenderer.enabled = false;
                    if (s.MainRenderer != null) s.MainRenderer.enabled = false;
                    if (s.EdgeRenderer != null) s.EdgeRenderer.enabled = false;
                }
                else
                {
                    if (s.WindRenderer != null && s.WindMat != null)
                    {
                        bool showWind = tl.WindAlpha > 0.003f;
                        s.WindRenderer.enabled = showWind;
                        if (showWind)
                        {
                            s.WindTransform.SetPositionAndRotation(s.WorldPos + planeUpWS * WindPlaneOffset, s.WorldRot);
                            s.WindTransform.localScale = scaleVec;
                            s.WindMat.SetFloat(PropOffsetWind, tl.OffsetWind);
                            s.WindMat.SetFloat(PropErosionWind, tl.ErosionWind);
                            s.WindMat.SetFloat(PropWindAlpha, tl.WindAlpha);
                        }
                    }

                    if (s.MainRenderer != null && s.MainMat != null)
                    {
                        bool showMain = a > 0.001f && tl.Erosion < 0.999f;
                        s.MainRenderer.enabled = showMain;
                        if (showMain)
                        {
                            s.MainTransform.SetPositionAndRotation(s.WorldPos + planeUpWS * MainPlaneOffset, s.WorldRot);
                            s.MainTransform.localScale = scaleVec;
                            s.MainMat.SetFloat(PropOffset, tl.Offset);
                            s.MainMat.SetFloat(PropErosion, tl.Erosion);
                        }
                    }

                    if (s.EdgeRenderer != null && s.EdgeMat != null)
                    {
                        bool showEdge = tl.EdgeFade > 0.004f;
                        s.EdgeRenderer.enabled = showEdge;
                        if (showEdge)
                        {
                            s.EdgeTransform.SetPositionAndRotation(s.WorldPos + planeUpWS * EdgePlaneOffset, s.WorldRot);
                            s.EdgeTransform.localScale = scaleVec;
                            s.EdgeMat.SetFloat(PropOffset, tl.Offset);
                            s.EdgeMat.SetFloat(PropErosion, tl.Erosion);
                            s.EdgeMat.SetFloat(PropEdgeFade, tl.EdgeFade);
                        }
                    }
                }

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
                float lastIntensity = 2.2f;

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

                    Color vc = new(sp.Color.r, sp.Color.g, sp.Color.b, 1.0f - u);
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
                    lastIntensity = sp.Intensity;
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
                        sparkBatchMat.SetFloat(PropSparkIntensity, lastIntensity);
                    }
                    sparkBatchRenderer.enabled = true;
                }
                else
                {
                    sparkBatchRenderer.enabled = false;
                }
            }
        }

        /// <summary>
        /// Reports which pooled MeshRenderers are currently enabled for a slot so tests can verify
        /// straight-line-only rendering (Impact enabled; curved Wind/Main/Edge &amp; ring Sparks disabled).
        /// </summary>
        public bool TryGetSlotRendererVisibility(
            int slotIndex,
            out bool windEnabled,
            out bool mainEnabled,
            out bool edgeEnabled,
            out bool sparkBatchEnabled,
            out bool impactEnabled)
        {
            windEnabled = mainEnabled = edgeEnabled = sparkBatchEnabled = impactEnabled = false;
            if (poolRoot == null || slotIndex < 0 || slotIndex >= slashes.Length) return false;
            ref readonly ActiveHitSlash s = ref slashes[slotIndex];
            windEnabled = s.WindRenderer != null && s.WindRenderer.enabled;
            mainEnabled = s.MainRenderer != null && s.MainRenderer.enabled;
            edgeEnabled = s.EdgeRenderer != null && s.EdgeRenderer.enabled;
            sparkBatchEnabled = sparkBatchRenderer != null && sparkBatchRenderer.enabled;
            impactEnabled = s.ImpactRenderer != null && s.ImpactRenderer.enabled;
            return true;
        }

        private void DisableCurvedArcRenderers()
        {
            for (int i = 0; i < slashes.Length; i++)
            {
                if (slashes[i].WindRenderer != null) slashes[i].WindRenderer.enabled = false;
                if (slashes[i].MainRenderer != null) slashes[i].MainRenderer.enabled = false;
                if (slashes[i].EdgeRenderer != null) slashes[i].EdgeRenderer.enabled = false;
            }
            for (int i = 0; i < sparks.Length; i++) sparks[i].Alive = false;
            if (sparkBatchRenderer != null) sparkBatchRenderer.enabled = false;
        }

        /// <summary>
        /// Builds the pooled runtime renderers/materials immediately (also callable in EditMode verification tests).
        /// </summary>
        public void EnsurePoolBuilt()
        {
            EnsureInitialized();
            if (poolRoot == null)
            {
                BuildRendererPool();
            }
            SyncAllPooledOverlayStates();
        }

        /// <summary>
        /// Reports the live GPU depth-test, render-queue, and overlay-contrast state on every runtime-created
        /// material instance (Wind, Main, Edge, Spark, Impact) for diagnostics and EditMode regression tests.
        /// </summary>
        public bool TryGetPooledMaterialOverlayState(
            int slotIndex,
            out CompareFunction windZTest, out int windQueue, out float windContrast,
            out CompareFunction mainZTest, out int mainQueue, out float mainContrast,
            out CompareFunction edgeZTest, out int edgeQueue, out float edgeContrast,
            out CompareFunction sparkZTest, out int sparkQueue, out float sparkContrast,
            out CompareFunction impactZTest, out int impactQueue, out float impactContrast)
        {
            windZTest = mainZTest = edgeZTest = sparkZTest = impactZTest = CompareFunction.Disabled;
            windQueue = mainQueue = edgeQueue = sparkQueue = impactQueue = -1;
            windContrast = mainContrast = edgeContrast = sparkContrast = impactContrast = 0f;

            if (poolRoot == null || slotIndex < 0 || slotIndex >= slashes.Length) return false;
            ref readonly ActiveHitSlash s = ref slashes[slotIndex];
            if (s.MainMat == null || s.EdgeMat == null || s.WindMat == null || s.ImpactMat == null || sparkBatchMat == null)
                return false;

            ReadOverlayState(s.WindMat, out windZTest, out windQueue, out windContrast);
            ReadOverlayState(s.MainMat, out mainZTest, out mainQueue, out mainContrast);
            ReadOverlayState(s.EdgeMat, out edgeZTest, out edgeQueue, out edgeContrast);
            ReadOverlayState(sparkBatchMat, out sparkZTest, out sparkQueue, out sparkContrast);
            ReadOverlayState(s.ImpactMat, out impactZTest, out impactQueue, out impactContrast);
            return true;
        }

        private static void ReadOverlayState(Material mat, out CompareFunction zTest, out int queue, out float contrast)
        {
            zTest = mat != null && mat.HasProperty(PropZTest)
                ? (CompareFunction)Mathf.RoundToInt(mat.GetFloat(PropZTest))
                : CompareFunction.Disabled;
            queue = mat != null ? mat.renderQueue : -1;
            contrast = mat != null && mat.HasProperty(PropOverlayContrast) ? mat.GetFloat(PropOverlayContrast) : 0f;
        }

        private static Camera ResolveActiveViewCamera(Camera preferred)
        {
            if (preferred != null) return preferred;
            if (GameCameraController.Active != null && GameCameraController.Active.DrivenCamera != null)
            {
                return GameCameraController.Active.DrivenCamera;
            }
            return Camera.main;
        }

        private void SyncAllPooledOverlayStates()
        {
            appliedOverlayState = overlayOnTopOfCharacter;
            appliedHighlightStrength = overlayHighlightStrength;
            if (poolRoot == null) return;

            float zTestVal = overlayOnTopOfCharacter ? (float)CompareFunction.Always : (float)CompareFunction.LessEqual;
            float hi = overlayOnTopOfCharacter ? Mathf.Clamp01(overlayHighlightStrength) : 0f;
            float mainCoreBoost = Mathf.Lerp(1.0f, 1.32f, hi);

            for (int i = 0; i < slashes.Length; i++)
            {
                ApplyOverlayRenderState(slashes[i].WindMat, zTestVal, overlayOnTopOfCharacter ? OverlayQueueWind : WorldQueueWind, hi * 0.35f, 1.0f);
                ApplyOverlayRenderState(slashes[i].MainMat, zTestVal, overlayOnTopOfCharacter ? OverlayQueueMain : WorldQueueMain, hi, mainCoreBoost);
                ApplyOverlayRenderState(slashes[i].EdgeMat, zTestVal, overlayOnTopOfCharacter ? OverlayQueueEdge : WorldQueueEdge, hi * 0.90f, 1.0f);
                ApplyOverlayRenderState(slashes[i].ImpactMat, zTestVal, overlayOnTopOfCharacter ? OverlayQueueImpact : WorldQueueImpact, hi, 1.0f);
                if (slashes[i].ImpactMat != null && slashes[i].ImpactMat.HasProperty(PropCenteredProfile))
                {
                    slashes[i].ImpactMat.SetFloat(PropCenteredProfile, straightImpactLineOnly ? 1.0f : 0.0f);
                }
            }
            ApplyOverlayRenderState(sparkBatchMat, zTestVal, overlayOnTopOfCharacter ? OverlayQueueSpark : WorldQueueSpark, hi * 0.78f, 1.0f);
        }

        private static void ApplyOverlayRenderState(Material mat, float zTestValue, int renderQueue, float overlayContrast, float coreBoost)
        {
            if (mat == null) return;
            if (mat.HasProperty(PropZTest)) mat.SetFloat(PropZTest, zTestValue);
            if (mat.HasProperty(PropOverlayContrast)) mat.SetFloat(PropOverlayContrast, overlayContrast);
            if (mat.HasProperty(PropOverlayCoreBoost)) mat.SetFloat(PropOverlayCoreBoost, coreBoost);
            mat.renderQueue = renderQueue;
        }

        private void BuildRendererPool()
        {
            if (poolRoot != null) return;

            Shader shWind = hitWindMaterialTemplate != null ? hitWindMaterialTemplate.shader : Shader.Find(SwordSlashVfx.ShaderWindName);
            Shader shMain = hitMainMaterialTemplate != null ? hitMainMaterialTemplate.shader : Shader.Find(SwordSlashVfx.ShaderMainName);
            Shader shEdge = hitEdgeMaterialTemplate != null ? hitEdgeMaterialTemplate.shader : Shader.Find(SwordSlashVfx.ShaderEdgeName);
            Shader shSpark = hitSparkMaterialTemplate != null ? hitSparkMaterialTemplate.shader : Shader.Find(SwordSlashVfx.ShaderSparkName);
            Shader shImpact = hitImpactMaterialTemplate != null ? hitImpactMaterialTemplate.shader : Shader.Find(SwordSlashVfx.ShaderImpactName);

            if (shMain == null) return;

            poolRoot = new GameObject($"HitConfirmedSlashPool_{name}")
            {
                hideFlags = HideFlags.DontSave
            };
            poolRoot.transform.SetParent(null, false);
            poolRoot.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            poolRoot.transform.localScale = Vector3.one;

            int renderLayer = gameObject.layer;
            float zTestVal = overlayOnTopOfCharacter ? (float)CompareFunction.Always : (float)CompareFunction.LessEqual;
            float hi = overlayOnTopOfCharacter ? Mathf.Clamp01(overlayHighlightStrength) : 0f;

            for (int i = 0; i < MaxActiveSlashes; i++)
            {
                CreatePooledRenderer($"HitWind_{i}", renderLayer, null, hitWindMaterialTemplate, shWind,
                    overlayOnTopOfCharacter ? OverlayQueueWind : WorldQueueWind, zTestVal, hi * 0.35f, 1.0f,
                    out slashes[i].WindTransform, out slashes[i].WindFilter, out slashes[i].WindRenderer, out slashes[i].WindMat);

                CreatePooledRenderer($"HitMain_{i}", renderLayer, null, hitMainMaterialTemplate, shMain,
                    overlayOnTopOfCharacter ? OverlayQueueMain : WorldQueueMain, zTestVal, hi, Mathf.Lerp(1.0f, 1.32f, hi),
                    out slashes[i].MainTransform, out slashes[i].MainFilter, out slashes[i].MainRenderer, out slashes[i].MainMat);

                CreatePooledRenderer($"HitEdge_{i}", renderLayer, null, hitEdgeMaterialTemplate, shEdge,
                    overlayOnTopOfCharacter ? OverlayQueueEdge : WorldQueueEdge, zTestVal, hi * 0.90f, 1.0f,
                    out slashes[i].EdgeTransform, out slashes[i].EdgeFilter, out slashes[i].EdgeRenderer, out slashes[i].EdgeMat);

                CreatePooledRenderer($"HitImpact_{i}", renderLayer, SwordSlashMeshKit.GetOrCreateHitImpactLineQuadMesh(), hitImpactMaterialTemplate, shImpact,
                    overlayOnTopOfCharacter ? OverlayQueueImpact : WorldQueueImpact, zTestVal, hi, 1.0f,
                    out slashes[i].ImpactTransform, out slashes[i].ImpactFilter, out slashes[i].ImpactRenderer, out slashes[i].ImpactMat);
            }

            sparkBatchMesh = new Mesh
            {
                name = $"HitSlashSparks_{name}",
                hideFlags = HideFlags.HideAndDontSave
            };
            sparkBatchMesh.MarkDynamic();
            sparkBatchMesh.vertices = sparkVerts;
            sparkBatchMesh.uv = sparkUvs;
            sparkBatchMesh.colors = sparkColors;
            sparkBatchMesh.triangles = sparkTris;

            CreatePooledRenderer("HitSparksBatch", renderLayer, sparkBatchMesh, hitSparkMaterialTemplate, shSpark,
                overlayOnTopOfCharacter ? OverlayQueueSpark : WorldQueueSpark, zTestVal, hi * 0.78f, 1.0f,
                out _, out _, out sparkBatchRenderer, out sparkBatchMat);

            appliedOverlayState = overlayOnTopOfCharacter;
            appliedHighlightStrength = overlayHighlightStrength;
        }

        private void CreatePooledRenderer(
            string childName,
            int layer,
            Mesh initialMesh,
            Material templateMat,
            Shader fallbackShader,
            int renderQueue,
            float zTestVal,
            float overlayContrast,
            float coreBoost,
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
                mat.name = $"RuntimeHitSlashMat_{childName}";
                mat.hideFlags = HideFlags.HideAndDontSave;
                ApplyOverlayRenderState(mat, zTestVal, renderQueue, overlayContrast, coreBoost);
                mr.sharedMaterial = mat;
            }
            tr = go.transform;
        }

        private static void ApplySortingAndHide(MeshRenderer mr, int sortingLayerId, int sortingOrder)
        {
            if (mr == null) return;
            mr.enabled = false;
            mr.sortingLayerID = sortingLayerId;
            mr.sortingOrder = sortingOrder;
        }

        private bool HasAlreadySpawnedForSwingTarget(int attackerId, int swingId, int targetId)
        {
            for (int i = 0; i < dedupSwingTargetKeys.Length; i++)
            {
                ref SwingTargetDedupKey k = ref dedupSwingTargetKeys[i];
                if (!k.Valid) continue;
                if (vfxClockSec - k.RecordedClockSec > DedupExpirySec)
                {
                    k.Valid = false;
                    continue;
                }
                if (k.AttackerId == attackerId && k.SwingId == swingId && k.TargetId == targetId)
                    return true;
            }
            return false;
        }

        private void RecordSwingTargetSpawn(int attackerId, int swingId, int targetId)
        {
            dedupSwingTargetKeys[dedupWriteIndex] = new SwingTargetDedupKey
            {
                Valid = true,
                AttackerId = attackerId,
                SwingId = swingId,
                TargetId = targetId,
                RecordedClockSec = vfxClockSec
            };
            dedupWriteIndex = (dedupWriteIndex + 1) % dedupSwingTargetKeys.Length;
        }

        private Texture ResolveTexMain(in SwordSlashSettings s)
        {
            if (s.TexMain != null) return s.TexMain;
            if (defaultHitPreset != null && defaultHitPreset.texMain != null) return defaultHitPreset.texMain;
            if (hitMainMaterialTemplate != null && hitMainMaterialTemplate.HasProperty(PropMainTex))
            {
                return hitMainMaterialTemplate.GetTexture(PropMainTex);
            }
            return null;
        }

        private Texture ResolveTexEdge(in SwordSlashSettings s)
        {
            if (s.TexEdge != null) return s.TexEdge;
            if (defaultHitPreset != null && defaultHitPreset.texEdge != null) return defaultHitPreset.texEdge;
            if (hitEdgeMaterialTemplate != null && hitEdgeMaterialTemplate.HasProperty(PropEdgeTex))
            {
                return hitEdgeMaterialTemplate.GetTexture(PropEdgeTex);
            }
            return null;
        }

        private Texture ResolveTexNoise(in SwordSlashSettings s)
        {
            if (s.TexNoise != null) return s.TexNoise;
            if (defaultHitPreset != null && defaultHitPreset.texNoise != null) return defaultHitPreset.texNoise;
            if (hitMainMaterialTemplate != null && hitMainMaterialTemplate.HasProperty(PropNoiseTex))
            {
                return hitMainMaterialTemplate.GetTexture(PropNoiseTex);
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
            rngState = x == 0u ? 0x9E3779B9u : x;
            return (rngState & 0x00FFFFFFu) / 16777215f;
        }
    }
}
