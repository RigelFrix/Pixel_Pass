using EtherealStar.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Dedicated, completely isolated Hit Slash presenter (separate from Main Swing Slash <see cref="SwordSlashVfx"/>).
    /// Spawns ONLY on combat-confirmed valid target hits via <see cref="PlayAtHit"/>, anchored in pure world space
    /// at the snapshotted target hit location (unparented identity pool, zero post-spawn drift when attacker,
    /// weapon, target, or camera moves, survives killing blows).
    ///
    /// Owns its own independent preset copies (<c>HitSlash_Default</c>, <c>HitSlash_CritGold</c>),
    /// independent material copies (<c>HitSlashMain/Edge/Wind/Spark/Impact.mat</c>), independent cached meshes,
    /// and independent pool (<c>HitConfirmedSlashPool_*</c>), so tuning Hit Slash has ZERO effect on the locked
    /// Main Swing Slash and vice versa.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(166)]
    [AddComponentMenu("Ethereal Star/VFX/Hit Confirmed Slash VFX")]
    public sealed class HitConfirmedSlashVfx : MonoBehaviour
    {
        private const int MaxActiveSlashes = 16;
        private const int MaxSparksPerSlash = 36;
        private const int MaxActiveSparks = 256;
        private const int DedupRingCapacity = 32;

        private const float WindPlaneOffset = -0.01f;
        private const float MainPlaneOffset = 0.00f;
        private const float EdgePlaneOffset = 0.01f;
        private const float SparkPlaneOffset = 0.02f;
        private const float ImpactPlaneOffset = 0.03f;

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
            public Vector3 WorldPos;
            public Quaternion WorldRot;
            public float Radius;
            public bool Clockwise;
            public bool IsCrit;
            public int SwingId;
            public int TargetId;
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

        [Header("Isolated Hit Slash Presets & Materials")]
        [SerializeField] private SwordSlashVfxPreset defaultHitPreset;
        [SerializeField] private SwordSlashVfxPreset critHitPreset;
        [SerializeField] private Material hitMainMaterialTemplate;
        [SerializeField] private Material hitEdgeMaterialTemplate;
        [SerializeField] private Material hitWindMaterialTemplate;
        [SerializeField] private Material hitSparkMaterialTemplate;
        [SerializeField] private Material hitImpactMaterialTemplate;

        [Header("World-Space Hit Spawn Transform")]
        [Tooltip("0 = raw collider hitPoint, 1 = targetAimPoint. Default 0.65 centers the hit slash on the target.")]
        [Range(0f, 1f)] [SerializeField] private float hitPointBlend = 0.65f;
        [Tooltip("Additional world-space vertical offset added to the hit slash spawn position.")]
        [SerializeField] private float verticalOffset = 0.0f;
        [Tooltip("How the hit slash plane is oriented once at spawn.")]
        [SerializeField] private SwordSlashOrientationMode orientationMode = SwordSlashOrientationMode.FaceCameraUpright;
        [Tooltip("Static roll offset in degrees around the hit slash normal (default 0 preserves approved look).")]
        [Range(-180f, 180f)] [SerializeField] private float rollOffsetDegrees = 0.0f;
        [Tooltip("Optional: tilt the crescent slightly with the screen-space attack angle (clamped by maxAttackRollDegrees).")]
        [SerializeField] private bool alignRollToAttack = false;
        [Range(0f, 45f)] [SerializeField] private float maxAttackRollDegrees = 20.0f;

        [Header("Hit Slash Scale, Sorting & Time")]
        [SerializeField] private SwordSlashScaleMode scaleMode = SwordSlashScaleMode.Fixed;
        [Min(0.4f)] [SerializeField] private float fixedWorldWidth = 2.00f;
        [Min(0.4f)] [SerializeField] private float minWidth = 1.40f;
        [Min(0.6f)] [SerializeField] private float maxWidth = 4.20f;
        [SerializeField] private int sortingOrderOffset = 2;
        [SerializeField] private bool useUnscaledTime = false;

        [Header("Hit Confirmation Gates")]
        [SerializeField] private bool spawnOnBlockedHit = false;
        [SerializeField] private bool spawnOnZeroDamageHit = false;

        private readonly ActiveHitSlash[] slashes = new ActiveHitSlash[MaxActiveSlashes];
        private readonly ActiveSpark[] sparks = new ActiveSpark[MaxActiveSparks];
        private readonly long[] dedupSwingTargetKeys = new long[DedupRingCapacity];
        private int dedupWriteIndex;

        private readonly Vector3[] sparkVerts = new Vector3[MaxActiveSparks * 4];
        private readonly Vector2[] sparkUvs = new Vector2[MaxActiveSparks * 4];
        private readonly Color[] sparkColors = new Color[MaxActiveSparks * 4];
        private readonly int[] sparkTris = new int[MaxActiveSparks * 6];

        private GameObject poolRoot;
        private Mesh sparkBatchMesh;
        private MeshRenderer sparkBatchRenderer;
        private Material sparkBatchMat;
        private bool initialized;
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

        public float HitPointBlend { get => hitPointBlend; set => hitPointBlend = Mathf.Clamp01(value); }
        public float VerticalOffset { get => verticalOffset; set => verticalOffset = value; }
        public SwordSlashOrientationMode OrientationMode { get => orientationMode; set => orientationMode = value; }
        public float RollOffsetDegrees { get => rollOffsetDegrees; set => rollOffsetDegrees = value; }
        public bool AlignRollToAttack { get => alignRollToAttack; set => alignRollToAttack = value; }
        public float MaxAttackRollDegrees { get => maxAttackRollDegrees; set => maxAttackRollDegrees = Mathf.Clamp(value, 0f, 45f); }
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
                BuildWorldSpaceRendererPool();
            }

            initialized = true;
        }

        /// <summary>
        /// Spawns one pure world-space Hit Slash anchored strictly at the snapshotted target hit location.
        /// Never parented to attacker, weapon, target, or camera; never fires on whiff/miss/invalid targets.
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

            if (context.SwingId > 0 && context.TargetId != 0 && HasAlreadySpawnedForSwingTarget(context.SwingId, context.TargetId))
                return false;

            EnsureInitialized();
            if (Application.isPlaying && poolRoot == null)
            {
                BuildWorldSpaceRendererPool();
            }

            Vector3 aimPt = context.TargetAimPoint.sqrMagnitude > 1e-6f ? context.TargetAimPoint : context.HitPoint;
            Vector3 hitPt = context.HitPoint.sqrMagnitude > 1e-6f ? context.HitPoint : aimPt;
            Vector3 spawnPos = Vector3.Lerp(hitPt, aimPt, Mathf.Clamp01(hitPointBlend)) + Vector3.up * verticalOffset;

            ComputeHitSpawnOrientationAndFlip(in context, out Quaternion spawnRot, out bool clockwise);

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
                    : SwordSlashSettings.CreateForStyle(SwordSlashStyleKind.HeavyGold);
            }
            else
            {
                SwordSlashVfxPreset chosen = context.PresetOverride != null ? context.PresetOverride : defaultHitPreset;
                settings = chosen != null ? chosen.ToSettings() : SwordSlashSettings.CreateForStyle(SwordSlashStyleKind.EnemySteel);
            }

            if (!settings.Enabled) return false;

            if (context.SwingId > 0 && context.TargetId != 0)
            {
                RecordSwingTargetSpawn(context.SwingId, context.TargetId);
            }

            int slot = FindFreeSlashSlot();
            float lifetime = Mathf.Clamp(settings.TotalLifetimeSec, 0.15f, 1.50f);
            int sortingOrder = context.SortingOrder + sortingOrderOffset;

            Mesh mainMesh = SwordSlashMeshKit.GetOrCreateHitMainArcMesh(clockwise);
            Mesh windMesh = SwordSlashMeshKit.GetOrCreateHitWindArcMesh(clockwise);
            Mesh impactMesh = SwordSlashMeshKit.GetOrCreateHitImpactLineQuadMesh();

            ref ActiveHitSlash s = ref slashes[slot];
            s.Alive = true;
            s.WorldPos = spawnPos;
            s.WorldRot = spawnRot;
            s.Radius = worldRadius;
            s.Clockwise = clockwise;
            s.IsCrit = context.IsCrit;
            s.SwingId = context.SwingId;
            s.TargetId = context.TargetId;
            s.SortingLayerId = context.SortingLayerId;
            s.SortingOrder = sortingOrder;
            s.Elapsed = 0f;
            s.TotalLifetime = lifetime;
            s.Seed = NextFloat01() * 11.7f;
            s.Settings = settings;
            s.ImpactShownThisPlay = false;
            s.LastImpactSample = default;

            int count = Mathf.Clamp(settings.SparkCount, 0, MaxSparksPerSlash);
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
            ApplySortingAndHide(s.MainRenderer, context.SortingLayerId, sortingOrder);
            ApplySortingAndHide(s.EdgeRenderer, context.SortingLayerId, sortingOrder);
            ApplySortingAndHide(s.ImpactRenderer, context.SortingLayerId, sortingOrder);
            if (sparkBatchRenderer != null)
            {
                sparkBatchRenderer.sortingLayerID = context.SortingLayerId;
                sparkBatchRenderer.sortingOrder = sortingOrder;
            }

            Texture texMain = ResolveTexMain(in settings);
            Texture texEdge = ResolveTexEdge(in settings);
            Texture texNoise = ResolveTexNoise(in settings);

            if (s.WindMat != null)
            {
                if (texNoise != null) s.WindMat.SetTexture(PropNoiseTex, texNoise);
                s.WindMat.SetColor(PropWindColor, settings.WindColor);
                s.WindMat.SetFloat(PropSeed, s.Seed);
            }
            if (s.MainMat != null)
            {
                if (texMain != null) s.MainMat.SetTexture(PropMainTex, texMain);
                if (texNoise != null) s.MainMat.SetTexture(PropNoiseTex, texNoise);
                s.MainMat.SetColor(PropColor, settings.Color);
                s.MainMat.SetFloat(PropSeed, s.Seed);
            }
            if (s.EdgeMat != null)
            {
                if (texEdge != null) s.EdgeMat.SetTexture(PropEdgeTex, texEdge);
                if (texNoise != null) s.EdgeMat.SetTexture(PropNoiseTex, texNoise);
                s.EdgeMat.SetColor(PropColor, settings.Color);
                s.EdgeMat.SetFloat(PropHdrIntensity, settings.HdrIntensity);
                s.EdgeMat.SetFloat(PropSeed, s.Seed);
            }
            if (s.ImpactMat != null)
            {
                s.ImpactMat.SetColor(PropColor, settings.ImpactColor);
                s.ImpactMat.SetFloat(PropHdrIntensity, settings.ImpactHDRIntensity);
                s.ImpactMat.SetFloat(PropImpactAlpha, 0f);
            }

            totalHitSlashesPlayed++;
            DevLog.Action("HitSlash", "PlayAtHit",
                $"host={name} swing={context.SwingId} target={context.TargetId} crit={context.IsCrit} pos=({spawnPos.x:F2},{spawnPos.y:F2},{spawnPos.z:F2}) r={worldRadius:F2} cw={clockwise}");
            return true;
        }

        public void ClearAll()
        {
            for (int i = 0; i < slashes.Length; i++)
            {
                slashes[i].Alive = false;
                slashes[i].IsCrit = false;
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
            for (int i = 0; i < dedupSwingTargetKeys.Length; i++) dedupSwingTargetKeys[i] = 0L;
            dedupWriteIndex = 0;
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
            ref readonly ActiveHitSlash s = ref slashes[slotIndex];
            if (!s.Alive || !s.LastImpactSample.Visible) return false;

            ComputeImpactQuadPose(in s, in s.LastImpactSample, out anchorWorldPos, out quadWorldRot, out quadWorldScale);
            leftEndWorldPos = anchorWorldPos + quadWorldRot * new Vector3(-SwordSlashMeshKit.ImpactPivotLeftFraction * quadWorldScale.x, 0f, 0f);
            rightEndWorldPos = anchorWorldPos + quadWorldRot * new Vector3(SwordSlashMeshKit.ImpactPivotRightFraction * quadWorldScale.x, 0f, 0f);
            alpha = s.LastImpactSample.Alpha;
            impactColor = s.Settings.ImpactColor;
            return true;
        }

        private void LateUpdate()
        {
            float dt = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            StepVfx(dt);
            UpdatePooledRenderers();
        }

        public void StepVfx(float dt)
        {
            if (dt <= 0f) return;
            EnsureInitialized();

            for (int i = 0; i < slashes.Length; i++)
            {
                if (!slashes[i].Alive) continue;

                ref ActiveHitSlash s = ref slashes[i];
                s.Elapsed += dt;

                float a = Mathf.Clamp01(s.Elapsed / Mathf.Max(0.05f, s.TotalLifetime));

                SwordSlashImpactSample imp = SwordSlashImpactSample.Evaluate(
                    a,
                    s.Settings.ImpactEnabled,
                    s.Settings.ImpactStartAge,
                    s.Settings.ImpactPeakAge,
                    s.Settings.ImpactEndAge);
                s.LastImpactSample = imp;
                if (imp.Visible && !s.ImpactShownThisPlay)
                {
                    s.ImpactShownThisPlay = true;
                    totalImpactsPopped++;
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

                if (s.Elapsed >= s.TotalLifetime)
                {
                    s.Alive = false;
                    s.IsCrit = false;
                    s.SwingId = 0;
                    s.TargetId = 0;
                    s.SortingLayerId = 0;
                    s.SortingOrder = 0;
                    s.LastImpactSample = default;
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

        private void ComputeHitSpawnOrientationAndFlip(in SwordSlashHitContext context, out Quaternion worldRot, out bool clockwise)
        {
            Camera cam = context.ViewCamera != null ? context.ViewCamera : Camera.main;
            Vector3 camRight = cam != null ? cam.transform.right : Vector3.right;
            Vector3 camUp = cam != null ? cam.transform.up : Vector3.up;
            Vector3 camForward = cam != null ? cam.transform.forward : Vector3.forward;

            Vector3 atkDir = context.AttackDirection.sqrMagnitude > 1e-4f
                ? context.AttackDirection.normalized
                : camRight;

            float screenX = Vector3.Dot(atkDir, camRight);
            float screenY = Vector3.Dot(atkDir, camUp);
            clockwise = screenX >= -1e-4f;

            Quaternion baseRot;
            switch (orientationMode)
            {
                case SwordSlashOrientationMode.AlignToAttackDirection:
                {
                    Vector3 flatDir = new(atkDir.x, 0f, atkDir.z);
                    if (flatDir.sqrMagnitude < 1e-4f) flatDir = Vector3.forward;
                    baseRot = Quaternion.LookRotation(flatDir.normalized, Vector3.up);
                    break;
                }
                case SwordSlashOrientationMode.AlignToHitNormal:
                {
                    Vector3 normal = context.HitNormal.sqrMagnitude > 1e-4f ? context.HitNormal.normalized : -camForward;
                    Vector3 up = Vector3.ProjectOnPlane(camUp, normal);
                    if (up.sqrMagnitude < 1e-4f) up = Vector3.ProjectOnPlane(Vector3.up, normal);
                    if (up.sqrMagnitude < 1e-4f) up = Vector3.forward;
                    baseRot = Quaternion.LookRotation(up.normalized, normal);
                    break;
                }
                default: // FaceCameraUpright
                    baseRot = Quaternion.LookRotation(camUp, -camForward);
                    break;
            }

            float attackRollDeg = 0f;
            if (alignRollToAttack && maxAttackRollDegrees > 0.01f)
            {
                float signedX = clockwise ? screenX : -screenX;
                float rawDeg = Mathf.Atan2(screenY, Mathf.Max(0.15f, Mathf.Abs(signedX))) * Mathf.Rad2Deg;
                attackRollDeg = Mathf.Clamp(clockwise ? rawDeg : -rawDeg, -maxAttackRollDegrees, maxAttackRollDegrees);
            }

            float totalRoll = rollOffsetDegrees + attackRollDeg;
            worldRot = Mathf.Abs(totalRoll) > 0.01f
                ? baseRot * Quaternion.AngleAxis(totalRoll, Vector3.up)
                : baseRot;
        }

        private static void ComputeImpactQuadPose(
            in ActiveHitSlash s,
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

        private void SpawnTangentSpark(in ActiveHitSlash slash, in ScheduledSpark spec)
        {
            int slot = FindFreeSparkSlot();
            float rLocal = (SwordSlashMeshKit.MainMidRadius + spec.RadialJitter) * slash.Radius;
            SwordSlashMeshKit.SampleRingPointAndTangent(slash.Clockwise, spec.ArcT, rLocal, out Vector3 localPos, out Vector3 localTan);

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

            Camera cam = Camera.main;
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
                Vector3 scaleVec = new(s.Radius, s.Radius, s.Radius);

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
                float lastIntensity = 2.0f;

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

        private void BuildWorldSpaceRendererPool()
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

            for (int i = 0; i < MaxActiveSlashes; i++)
            {
                CreatePooledRenderer($"HitWind_{i}", renderLayer, null, hitWindMaterialTemplate, shWind, 3000,
                    out slashes[i].WindTransform, out slashes[i].WindFilter, out slashes[i].WindRenderer, out slashes[i].WindMat);

                CreatePooledRenderer($"HitMain_{i}", renderLayer, null, hitMainMaterialTemplate, shMain, 3010,
                    out slashes[i].MainTransform, out slashes[i].MainFilter, out slashes[i].MainRenderer, out slashes[i].MainMat);

                CreatePooledRenderer($"HitEdge_{i}", renderLayer, null, hitEdgeMaterialTemplate, shEdge, 3020,
                    out slashes[i].EdgeTransform, out slashes[i].EdgeFilter, out slashes[i].EdgeRenderer, out slashes[i].EdgeMat);

                CreatePooledRenderer($"HitImpact_{i}", renderLayer, SwordSlashMeshKit.GetOrCreateHitImpactLineQuadMesh(), hitImpactMaterialTemplate, shImpact, 3040,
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

            CreatePooledRenderer("HitSparksBatch", renderLayer, sparkBatchMesh, hitSparkMaterialTemplate, shSpark, 3030,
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
                mat.name = $"RuntimeHitSlashMat_{childName}";
                mat.hideFlags = HideFlags.HideAndDontSave;
                mat.renderQueue = renderQueue;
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

        private bool HasAlreadySpawnedForSwingTarget(int swingId, int targetId)
        {
            long key = ((long)swingId << 32) ^ (uint)targetId;
            for (int i = 0; i < dedupSwingTargetKeys.Length; i++)
            {
                if (dedupSwingTargetKeys[i] == key) return true;
            }
            return false;
        }

        private void RecordSwingTargetSpawn(int swingId, int targetId)
        {
            long key = ((long)swingId << 32) ^ (uint)targetId;
            dedupSwingTargetKeys[dedupWriteIndex] = key;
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
