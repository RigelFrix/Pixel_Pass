using EtherealStar.Character;
using EtherealStar.Locomotion;
using EtherealStar.Lighting;
using UnityEngine;
using UnityEngine.Rendering;
using EtherealStar.CameraRig;
using EtherealStar.Diagnostics;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Shared snapshot of environmental wind and decaying aerial dodge air displacement used by
    /// <see cref="StylizedWindRibbons"/>.
    /// </summary>
    public struct EnvironmentalAirflowState
    {
        public Vector3 AmbientWindDir;
        public float AmbientDriftSpeed;

        public bool HasDodgeImpulse;
        public Vector3 ImpulseOrigin;
        public Vector3 ImpulseDirection;
        public bool ImpulseIsDirectional;
        public float ImpulseAge;
        public float ImpulseDuration;
        public float ImpulseStrength;
    }

    /// <summary>
    /// Intensity tier for silhouette-originated progressive world-space wind formations.
    /// </summary>
    public enum WindFormationTier
    {
        None = 0,
        SubtleAerial = 1,
        HighSpeed = 2,
        PerfectDash = 3,
    }

    /// <summary>
    /// Outer silhouette anchor points around Niko's body from which progressive world-space wind lines originate.
    /// </summary>
    public enum WindSilhouetteAnchor
    {
        LeftShoulder = 0,
        RightShoulder = 1,
        LeftArmOuter = 2,
        RightArmOuter = 3,
        TorsoLeft = 4,
        TorsoRight = 5,
        LeftLegOuter = 6,
        RightLegOuter = 7,
    }

    /// <summary>
    /// Environmental solid-white curling wind lines (migrated from RigelFrix world-wind.js)
    /// upgraded with aerial-dodge progressive world-space silhouette drawing:
    /// - Ambient ribbons drift calmly across the environment on the global wind and NEVER track Niko.
    /// - Character-drawn wind lines are restricted strictly to aerial dodges (never grounded Perfect Dodges
    ///   or ordinary locomotion). They originate subtly around Niko's outer silhouette edges (shoulders, arms,
    ///   torso, legs); as Niko moves through the air, ONLY the actively forming leading tip traces new
    ///   sections while every previously committed world-space section remains strictly stationary in world
    ///   space, preserving his curved aerial path and momentum changes before gradually fading.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(225)]
    [AddComponentMenu("Ethereal Star/VFX/Ambient Wind Ribbons")]
    public sealed class StylizedWindRibbons : MonoBehaviour
    {
        private const int Points = 80;
        private const int VertexCount = (Points + 1) * 2;
        private const int MaxJetWakeSlots = 12;
        private const int MaxDrawPoints = 56;
        private const int AnchorCount = 8;

        private static readonly int HeadId = Shader.PropertyToID("_Head");
        private static readonly int TailId = Shader.PropertyToID("_Tail");
        private static readonly int WidthId = Shader.PropertyToID("_Width");
        private static readonly int DriftId = Shader.PropertyToID("_Drift");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        private static readonly int TintColorId = Shader.PropertyToID("_TintColor");

        private sealed class RibbonSlot
        {
            public Mesh Mesh;
            public Vector3[] CurvePoints;
            public Vector3[] Vertices;
            public Vector3[] NextVertices;
            public MaterialPropertyBlock Mpb;

            // Progressive world-space drawing storage (used only when IsJetWake == true)
            public Vector3[] DrawPoints;
            public int DrawCount;
            public float DrawnArcLength;
            public float DrawTime;
            public float MaxDrawDuration;
            public float MaxArcLength;
            public float DetachedAge;
            public float FadeLife;
            public float FloorClampY;
            public float WidthScale = 1f;
            public float OpacityScale = 1f;
            public float WaveAmp;
            public float WaveFreq;
            public float WavePhase;
            public float SideSign = 1f;
            public Vector3 SmoothedTipPos;
            public WindSilhouetteAnchor Anchor;
            public WindFormationTier Tier;
            public bool IsDrawing;

            // Ambient ribbon timing (used when IsJetWake == false)
            public float Age;
            public float Life = 2.8f;

            public bool IsJetWake;
            public bool Live;
        }

        public static StylizedWindRibbons Active { get; private set; }

        [Header("Ambient Wind Pool & Appearance")]
        [SerializeField] private bool enableRibbons = true;
        [Range(1, 12)] [SerializeField] private int ribbonCount = 6;
        [SerializeField] private Material ribbonMaterial;
        [SerializeField] private Color ribbonTint = new(0.93f, 0.96f, 1.0f, 1.0f);
        [Range(0.5f, 4f)] [SerializeField] private float widthPixels = 1.7f;
        [Range(0.1f, 1f)] [SerializeField] private float maxOpacity = 0.85f;

        [Header("Ambient Wind Field & Grounding")]
        // RigelFrix Three.js WIND (0.8211, 0, -0.5708) mapped to Unity LH (z, y, x) = (-0.5708, 0, 0.8211)
        [SerializeField] private Vector3 windDirection = new(-0.5708f, 0f, 0.8211f);
        [Range(0f, 3f)] [SerializeField] private float windRate = 1.0f;
        [Range(0f, 1f)] [SerializeField] private float loopProbability = 0.55f;
        [SerializeField] private float driftSpeed = 0.9f;
        [SerializeField] private LayerMask groundLayers = ~0;
        [SerializeField] private Transform focusTarget = null;

        [Header("Progressive Silhouette Wind Drawing")]
        [SerializeField] private bool enableJetWake = true;
        [Range(1.0f, 4.5f)] [Tooltip("Minimum world speed (m/s) for subtle normal aerial silhouette wind lines.")]
        [SerializeField] private float subtleAerialMinSpeed = 1.6f;
        [Range(5.0f, 12.0f)] [Tooltip("Minimum world speed (m/s) for pronounced high-speed wind formations.")]
        [SerializeField] private float highSpeedThreshold = 7.4f;
        [Range(1.5f, 6.0f)] [Tooltip("Minimum world speed (m/s) during a Perfect Dash to draw wind lines.")]
        [SerializeField] private float minWakeSpeed = 2.2f;
        [Range(0.08f, 0.35f)] [Tooltip("World-space distance (m) between permanently committed curve points along a forming line.")]
        [SerializeField] private float drawSampleSpacing = 0.14f;
        [Range(0.6f, 3.0f)] [Tooltip("Base travel distance (m) between launching staggered silhouette-edge wind strokes.")]
        [SerializeField] private float wakeEmitSpacing = 1.15f;
        [Range(0.5f, 2.2f)] [Tooltip("Base suspension & fade duration (seconds) after a completed wind line detaches in world space.")]
        [SerializeField] private float wakeLifetime = 1.15f;
        [Range(0.04f, 0.30f)] [Tooltip("Subtle fluid curve wave amplitude (m) applied only to newly emerging air sections.")]
        [SerializeField] private float wakeDispersionCurl = 0.14f;
        [Range(0.25f, 1.20f)] [Tooltip("Duration (seconds) of the directional airflow impulse shared with Perfect Dodge smoke dispersion.")]
        [SerializeField] private float dodgeImpulseDuration = 0.68f;
        [Range(2.0f, 14.0f)] [Tooltip("Peak directional gust speed (m/s) shared with Perfect Dodge smoke dispersion.")]
        [SerializeField] private float dodgeImpulseStrength = 7.2f;

        private RibbonSlot[] ribbons;
        private Vector3[] spawnCurvePoints;
        private float[] spawnCurveLift;
        private float[] arcCumulScratch;
        private readonly RaycastHit[] groundHits = new RaycastHit[8];

        private float distSinceLastStart;
        private float timeSinceLastStart;
        private float perfectDashBoostRemainT;
        private int wakeSpawnCounter;
        private int totalJetWakesSpawned;

        private Material runtimeMaterial;
        private Camera cachedMainCamera;
        private CharacterLocomotionController cachedLocomotion;
        private CharacterRigController cachedRig;
        private float spawnWait = 0.6f;

        private Vector3 prevActorPos;
        private Vector3 smoothedActorVel;
        private Vector3 prevHipsPos;
        private Vector3 smoothedHipsVel;
        private bool hasPrevHipsPos;
        private Vector3 prevSmoothedVel;
        private Vector3 smoothedLatAccel;
        private bool hasPrevActorPos;
        private float clock;

        private EnvironmentalAirflowState airflowState;

        public bool EnableRibbons
        {
            get => enableRibbons;
            set => enableRibbons = value;
        }

        public EnvironmentalAirflowState CurrentAirflowState => airflowState;
        public int TotalJetWakesSpawned => totalJetWakesSpawned;
        public bool HasResolvedLocomotion => cachedLocomotion != null;

        public void SetFocusTarget(Transform target)
        {
            focusTarget = target;
            cachedLocomotion = null;
            cachedRig = null;
            ResolveActorTransform();
        }

        public int ActiveRibbonCount
        {
            get
            {
                if (ribbons == null) return 0;
                int count = 0;
                for (int i = 0; i < ribbons.Length; i++)
                {
                    if (ribbons[i].Live) count++;
                }
                return count;
            }
        }

        public int ActiveJetWakeCount
        {
            get
            {
                if (ribbons == null) return 0;
                int count = 0;
                for (int i = 0; i < ribbons.Length; i++)
                {
                    if (ribbons[i].Live && ribbons[i].IsJetWake) count++;
                }
                return count;
            }
        }

        public int ActiveDrawingCount
        {
            get
            {
                if (ribbons == null) return 0;
                int count = 0;
                for (int i = 0; i < ribbons.Length; i++)
                {
                    if (ribbons[i].Live && ribbons[i].IsJetWake && ribbons[i].IsDrawing) count++;
                }
                return count;
            }
        }

        public int ActiveSuspendedCount
        {
            get
            {
                if (ribbons == null) return 0;
                int count = 0;
                for (int i = 0; i < ribbons.Length; i++)
                {
                    if (ribbons[i].Live && ribbons[i].IsJetWake && !ribbons[i].IsDrawing) count++;
                }
                return count;
            }
        }

        public int ActiveAmbientCount
        {
            get
            {
                if (ribbons == null) return 0;
                int count = 0;
                for (int i = 0; i < ribbons.Length; i++)
                {
                    if (ribbons[i].Live && !ribbons[i].IsJetWake) count++;
                }
                return count;
            }
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            Active = this;
        }

        private void OnDisable()
        {
            if (Active == this) Active = null;
        }

        private void OnDestroy()
        {
            if (Active == this) Active = null;
            if (ribbons != null)
            {
                for (int i = 0; i < ribbons.Length; i++)
                {
                    if (ribbons[i]?.Mesh != null) SafeDestroy(ribbons[i].Mesh);
                }
            }
            if (runtimeMaterial != null) SafeDestroy(runtimeMaterial);
        }

        public void EnsureInitialized()
        {
            if (ribbons != null) return;
            EnsureMaterial();
            spawnCurvePoints = new Vector3[Points + 1];
            spawnCurveLift = new float[Points + 1];
            arcCumulScratch = new float[MaxDrawPoints];

            int ambientCount = Mathf.Clamp(ribbonCount, 1, 12);
            int totalSlots = ambientCount + MaxJetWakeSlots;
            ribbons = new RibbonSlot[totalSlots];
            for (int i = 0; i < totalSlots; i++)
            {
                ribbons[i] = CreateRibbonSlot(i, isJetWake: i >= ambientCount);
            }

            airflowState.AmbientWindDir = ResolveFallbackWindDir();
            airflowState.AmbientDriftSpeed = driftSpeed;
        }

        /// <summary>
        /// Notifies the wind system of a confirmed Perfect Dodge.
        /// Silhouette wind lines are strictly restricted to aerial dodges (<paramref name="isAerial"/> == true);
        /// grounded Perfect Dodges do NOT generate wind lines.
        /// </summary>
        public void NotifyPerfectDodge(Vector3 origin, Vector3 dodgeDir, bool isDirectional, float strengthScale = 1.0f, bool isAerial = false)
        {
            EnsureInitialized();
            if (!isAerial) return;

            Vector3 dir = isDirectional && dodgeDir.sqrMagnitude > 1e-4f
                ? dodgeDir.normalized
                : Vector3.up;

            airflowState.HasDodgeImpulse = true;
            airflowState.ImpulseOrigin = origin;
            airflowState.ImpulseDirection = dir;
            airflowState.ImpulseIsDirectional = isDirectional && dodgeDir.sqrMagnitude > 1e-4f;
            airflowState.ImpulseAge = 0f;
            airflowState.ImpulseDuration = Mathf.Max(0.25f, dodgeImpulseDuration);
            airflowState.ImpulseStrength = dodgeImpulseStrength * Mathf.Clamp(strengthScale, 0.5f, 1.8f);

            if (!enableRibbons || !enableJetWake) return;

            // Leave any previously forming strokes frozen where they are in world space
            DetachAllDrawingRibbons();

            perfectDashBoostRemainT = Mathf.Max(perfectDashBoostRemainT, 0.55f);
            distSinceLastStart = 0f;
            timeSinceLastStart = 0f;

            ResolveActorTransform();
            float floorY = Mathf.Min(origin.y, SampleGroundHeight(origin.x, origin.z, origin.y));
            float initSpeed = isDirectional && dodgeDir.sqrMagnitude > 1e-4f
                ? Mathf.Lerp(7.2f, 11.8f, Mathf.Clamp01((strengthScale - 0.8f) * 1.5f))
                : 6.2f;
            Vector3 initialVel = dir * initSpeed;
            WindFormationTier startTier = initSpeed >= highSpeedThreshold
                ? WindFormationTier.PerfectDash
                : WindFormationTier.SubtleAerial;

            // Immediately start two opposing silhouette-edge lines so every aerial dodge (directional or upward jump)
            // begins tracing fluidly right off Niko's body edges.
            WindSilhouetteAnchor primaryAnchor = PickNextAnchor(avoidActive: true);
            BeginSilhouetteRibbon(primaryAnchor, origin, initialVel, floorY, startTier, airborne: true, cachedRig);

            WindSilhouetteAnchor opposingAnchor = GetOpposingAnchor(primaryAnchor);
            BeginSilhouetteRibbon(opposingAnchor, origin, initialVel, floorY, startTier, airborne: true, cachedRig);

            DevLog.Action("WindRibbons", "AerialDodgeStart",
                $"dir=({dir.x:F2},{dir.y:F2},{dir.z:F2}) directional={isDirectional} tier={startTier} loco={(cachedLocomotion != null)} rig={(cachedRig != null)}");
        }

        /// <summary>
        /// Evaluates the shared environmental airflow velocity at <paramref name="worldPos"/>
        /// (ambient wind + decaying aerial dodge gust wave + subtle atmospheric swirl).
        /// </summary>
        public Vector3 SampleAirflowVelocity(Vector3 worldPos)
        {
            return EvaluateAirflowVelocity(worldPos, in airflowState, clock);
        }

        /// <summary>
        /// Pure evaluator of the environmental airflow velocity field at any world point.
        /// </summary>
        public static Vector3 EvaluateAirflowVelocity(
            Vector3 worldPos,
            in EnvironmentalAirflowState state,
            float timeSec)
        {
            Vector3 ambientDir = state.AmbientWindDir.sqrMagnitude > 1e-4f
                ? state.AmbientWindDir.normalized
                : new Vector3(-0.5708f, 0f, 0.8211f);
            Vector3 total = ambientDir * Mathf.Max(0f, state.AmbientDriftSpeed);

            if (state.HasDodgeImpulse && state.ImpulseDuration > 1e-4f && state.ImpulseAge < state.ImpulseDuration)
            {
                float u = Mathf.Clamp01(state.ImpulseAge / state.ImpulseDuration);
                float env = (1f - u) * (1f - u);
                Vector3 offset = worldPos - state.ImpulseOrigin;
                float dist = offset.magnitude;

                float waveRadius = 0.75f + state.ImpulseAge * 10.5f;
                float shellDelta = dist - waveRadius;
                float shellWeight = Mathf.Exp(-(shellDelta * shellDelta) / (2f * 3.0f * 3.0f));
                float nearWeight = Mathf.Exp(-(dist * dist) / (2f * 4.8f * 4.8f));
                float spatialWeight = Mathf.Max(shellWeight * 0.90f, nearWeight);

                if (spatialWeight > 1e-3f)
                {
                    Vector3 radial = dist > 1e-3f ? (offset / dist) : Vector3.right;
                    Vector3 flatRadial = new(radial.x, radial.y * 0.35f, radial.z);
                    if (flatRadial.sqrMagnitude > 1e-4f) flatRadial.Normalize();

                    Vector3 gustDir = state.ImpulseDirection.sqrMagnitude > 1e-4f
                        ? state.ImpulseDirection.normalized
                        : ambientDir;

                    Vector3 eddy = Vector3.Cross(Vector3.up, flatRadial);
                    if (eddy.sqrMagnitude > 1e-4f) eddy.Normalize();

                    float dirWeight = state.ImpulseIsDirectional ? 0.78f : 0.18f;
                    float radWeight = state.ImpulseIsDirectional ? 0.42f : 0.78f;
                    total += (gustDir * dirWeight + flatRadial * radWeight + eddy * 0.24f) * (state.ImpulseStrength * env * spatialWeight);
                }
            }

            float sx = Mathf.Sin(worldPos.z * 0.42f + timeSec * 0.75f);
            float sz = Mathf.Cos(worldPos.x * 0.42f - timeSec * 0.68f);
            total.x += sx * 0.20f;
            total.z += sz * 0.20f;
            return total;
        }

        /// <summary>
        /// Determines whether Niko is currently executing an aerial dodge whose airborne trajectory
        /// should progressively draw silhouette-anchored world-space wind formations.
        /// Strictly rejects grounded Perfect Dodges, ordinary movement, and non-dodge jumps/falls.
        /// </summary>
        public static bool IsPerfectDashState(CharacterLocomotionState state, out bool isAirborne)
        {
            isAirborne = false;
            if (state == null) return false;

            if (state.CounterAttacking)
            {
                isAirborne = true;
                return true;
            }

            if (state.Rolling)
            {
                bool activeAirCorkscrew = state.RollAirCorkscrew && state.RollAirCorkscrewStage != AirCorkscrewStage.Land;
                bool activeAirFlip = state.RollBranchedFlip && !state.RollFlipLandFxFired;
                bool activeAirPerfectJump = state.RollPerfectJump && !state.RollFlipLandFxFired;
                bool activeAirFollowUp = state.RollIsPerfectFollowUp && state.Airborne;
                if (state.RollAirEvade || activeAirCorkscrew || activeAirFlip || activeAirPerfectJump || activeAirFollowUp)
                {
                    isAirborne = true;
                    return true;
                }
            }

            if (state.Dodging && state.DodgeIsPerfect && state.DodgeMode != DodgeMode.CenterBlock && state.Airborne)
            {
                isAirborne = true;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Classifies Niko's live locomotion state &amp; speed for character-drawn silhouette wind lines.
        /// Restricted strictly to aerial dodges: non-aerial-dodge states (including grounded Perfect Dodges,
        /// ordinary jumps/falls, and sprinting) return <see cref="WindFormationTier.None"/>.
        /// Within aerial dodges, slower movement uses <see cref="WindFormationTier.SubtleAerial"/> and
        /// faster aerial dodges scale up into <see cref="WindFormationTier.PerfectDash"/>.
        /// </summary>
        public static WindFormationTier ClassifyFormationTier(
            CharacterLocomotionState state,
            float speed,
            float subtleAirMinSpeed,
            float highSpeedMin,
            out bool isAirborne)
        {
            if (!IsPerfectDashState(state, out isAirborne))
            {
                isAirborne = state != null && IsAirborneState(state);
                return WindFormationTier.None;
            }

            if (speed >= highSpeedMin)
            {
                return WindFormationTier.PerfectDash;
            }

            if (speed >= subtleAirMinSpeed)
            {
                return WindFormationTier.SubtleAerial;
            }

            return WindFormationTier.None;
        }

        /// <summary>
        /// Resolves a world-space point right on the outer edge of Niko's silhouette for the given anchor
        /// (shoulders, arms, torso flanks, or legs). Uses live post-pose bones from <paramref name="rig"/>
        /// when available and falls back cleanly to anatomical silhouette offsets around <paramref name="actorPos"/>.
        /// </summary>
        public static Vector3 ResolveSilhouetteAnchorWorldPos(
            WindSilhouetteAnchor anchor,
            Vector3 actorPos,
            Vector3 moveDir,
            CharacterRigController rig = null)
        {
            Vector3 fwd = moveDir.sqrMagnitude > 1e-4f ? moveDir.normalized : Vector3.forward;
            Vector3 refUp = Mathf.Abs(fwd.y) > 0.90f ? Vector3.right : Vector3.up;
            Vector3 lateral = Vector3.Cross(refUp, fwd).normalized;
            Vector3 orthoUp = Vector3.Cross(fwd, lateral).normalized;

            float sideSign = ((int)anchor % 2 == 0) ? -1f : 1f; // Even = Left (-lateral), Odd = Right (+lateral)

            if (rig != null)
            {
                Transform bone = null;
                float edgeMargin = 0.14f;
                switch (anchor)
                {
                    case WindSilhouetteAnchor.LeftShoulder:
                        if (!rig.TryGetBone("LeftArm", out bone)) rig.TryGetBone("LeftShoulder", out bone);
                        edgeMargin = 0.15f;
                        break;
                    case WindSilhouetteAnchor.RightShoulder:
                        if (!rig.TryGetBone("RightArm", out bone)) rig.TryGetBone("RightShoulder", out bone);
                        edgeMargin = 0.15f;
                        break;
                    case WindSilhouetteAnchor.LeftArmOuter:
                        if (!rig.TryGetBone("LeftForeArm", out bone)) rig.TryGetBone("LeftHand", out bone);
                        edgeMargin = 0.13f;
                        break;
                    case WindSilhouetteAnchor.RightArmOuter:
                        if (!rig.TryGetBone("RightForeArm", out bone)) rig.TryGetBone("RightHand", out bone);
                        edgeMargin = 0.13f;
                        break;
                    case WindSilhouetteAnchor.TorsoLeft:
                    case WindSilhouetteAnchor.TorsoRight:
                        if (!rig.TryGetBone("Spine2", out bone)) rig.TryGetBone("Spine1", out bone);
                        edgeMargin = 0.22f;
                        break;
                    case WindSilhouetteAnchor.LeftLegOuter:
                        if (!rig.TryGetBone("LeftLeg", out bone)) rig.TryGetBone("LeftFoot", out bone);
                        edgeMargin = 0.14f;
                        break;
                    case WindSilhouetteAnchor.RightLegOuter:
                        if (!rig.TryGetBone("RightLeg", out bone)) rig.TryGetBone("RightFoot", out bone);
                        edgeMargin = 0.14f;
                        break;
                }

                if (bone != null)
                {
                    Vector3 bodyCenter = rig.TryGetBone("Spine1", out Transform spine) && spine != null
                        ? spine.position
                        : (actorPos + Vector3.up * 1.05f);

                    Vector3 radial = bone.position - bodyCenter;
                    // Remove forward component so outward silhouette push hugs the perpendicular airflow boundary
                    Vector3 perpRadial = radial - fwd * Vector3.Dot(radial, fwd);
                    Vector3 edgeDir = perpRadial.sqrMagnitude > 0.0025f
                        ? perpRadial.normalized
                        : (lateral * sideSign + orthoUp * 0.15f).normalized;

                    // For torso anchors, explicitly bias outward toward the chosen left/right chest flank
                    if (anchor == WindSilhouetteAnchor.TorsoLeft || anchor == WindSilhouetteAnchor.TorsoRight)
                    {
                        edgeDir = (lateral * sideSign + orthoUp * 0.12f).normalized;
                    }

                    return bone.position + edgeDir * edgeMargin - fwd * 0.05f;
                }
            }

            // Anatomical silhouette fallback (deterministic for headless/EditMode tests or unrigged actors)
            return anchor switch
            {
                WindSilhouetteAnchor.LeftShoulder => actorPos + orthoUp * 1.44f + lateral * -0.34f - fwd * 0.05f,
                WindSilhouetteAnchor.RightShoulder => actorPos + orthoUp * 1.44f + lateral * 0.34f - fwd * 0.05f,
                WindSilhouetteAnchor.LeftArmOuter => actorPos + orthoUp * 1.16f + lateral * -0.46f - fwd * 0.06f,
                WindSilhouetteAnchor.RightArmOuter => actorPos + orthoUp * 1.16f + lateral * 0.46f - fwd * 0.06f,
                WindSilhouetteAnchor.TorsoLeft => actorPos + orthoUp * 1.08f + lateral * -0.28f - fwd * 0.05f,
                WindSilhouetteAnchor.TorsoRight => actorPos + orthoUp * 1.08f + lateral * 0.28f - fwd * 0.05f,
                WindSilhouetteAnchor.LeftLegOuter => actorPos + orthoUp * 0.50f + lateral * -0.26f - fwd * 0.06f,
                _ => actorPos + orthoUp * 0.50f + lateral * 0.26f - fwd * 0.06f,
            };
        }

        private static bool IsAirborneState(CharacterLocomotionState s)
        {
            return s.Airborne ||
                   s.Falling ||
                   s.JumpAirborne ||
                   s.CounterAttacking ||
                   (s.Rolling && (s.RollAirCorkscrew || s.RollAirEvade || s.RollBranchedFlip || s.RollPerfectJump));
        }

        private void LateUpdate()
        {
            if (ribbons == null || ribbonMaterial == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 1e-6f) return;

            Camera activeCam = GameCameraController.Active != null && GameCameraController.Active.DrivenCamera != null
                ? GameCameraController.Active.DrivenCamera
                : cachedMainCamera;
            if (activeCam == null || !activeCam.isActiveAndEnabled)
            {
                cachedMainCamera = Camera.main != null ? Camera.main : (Camera.allCamerasCount > 0 ? Camera.allCameras[0] : null);
                activeCam = cachedMainCamera;
            }

            StepAndRender(dt, activeCam);
        }

        /// <summary>
        /// Steps ambient ribbons, advances progressive world-space silhouette drawing from Niko's body edges,
        /// keeps completed lines stationary in world space while fading, and renders all active ribbons.
        /// </summary>
        public void StepAndRender(float dt, Camera cam)
        {
            EnsureInitialized();
            if (dt <= 1e-6f) return;
            clock += dt;

            StylizedSceneLighting lighting = StylizedSceneLighting.Active;
            float light = 1f;
            float effectiveRate = windRate;
            bool allowAmbientSpawn = enableRibbons;
            Vector3 wind;
            if (lighting != null)
            {
                StylizedLightingSample sample = lighting.CurrentSample;
                wind = lighting.WindDirection;
                light = Mathf.Clamp01(sample.Day * (1f - sample.Storm * 0.30f));
                effectiveRate = windRate * sample.Wind * (1f + sample.Gust);
                if (sample.Rain >= 0.05f || sample.Wind <= 0.55f)
                {
                    allowAmbientSpawn = false;
                }
            }
            else
            {
                wind = ResolveFallbackWindDir();
            }

            airflowState.AmbientWindDir = wind;
            airflowState.AmbientDriftSpeed = driftSpeed;
            if (airflowState.HasDodgeImpulse)
            {
                airflowState.ImpulseAge += dt;
                if (airflowState.ImpulseAge >= airflowState.ImpulseDuration)
                {
                    airflowState.HasDodgeImpulse = false;
                }
            }

            // 1. Sample Niko's live silhouette & movement -> progressively draw world-space wind lines
            if (enableRibbons && enableJetWake)
            {
                UpdateSilhouetteWindFromLiveActor(dt);
            }

            // 2. Calm ambient environmental spawns (completely independent of Niko)
            float level = ResolveActorReferenceLevel();
            float spawnRate = Mathf.Max(0.12f, effectiveRate);
            spawnWait = Mathf.Min(spawnWait - dt * spawnRate, 1.5f);
            if (allowAmbientSpawn && cam != null && spawnWait <= 0f && effectiveRate > 0.25f)
            {
                RibbonSlot freeAmbient = FindFreeAmbientSlot();
                if (freeAmbient != null)
                {
                    SpawnAmbientViewportRibbon(freeAmbient, cam, level, wind);
                }
                spawnWait = (0.55f + Random.value * 0.85f) / Mathf.Max(0.35f, spawnRate * 0.85f);
            }

            // 3. Advance & render all live ribbons
            float opacity = maxOpacity * (0.25f + light * 0.75f);
            float dpiScale = Screen.dpi > 96f ? Mathf.Clamp(Screen.dpi / 96f, 1f, 2f) : 1f;
            float effectiveWidth = widthPixels * dpiScale;
            Vector3 ambientDrift = wind * driftSpeed;

            for (int i = 0; i < ribbons.Length; i++)
            {
                RibbonSlot slot = ribbons[i];
                if (!slot.Live) continue;

                if (slot.IsJetWake)
                {
                    float head = 1f;
                    float tail = 0f;
                    float fadeMul;

                    if (slot.IsDrawing)
                    {
                        // Actively forming line: previously committed world points stay stationary;
                        // fade in smoothly as soon as the stroke emerges off Niko's silhouette.
                        if (slot.DrawnArcLength < 0.06f) continue;
                        fadeMul = Smoothstep(0.06f, 0.28f, slot.DrawnArcLength);
                    }
                    else
                    {
                        // Completed line: remains 100% stationary in world space, preserving its drawn curve
                        // while wiping gently tail-to-head and fading out cleanly.
                        slot.DetachedAge += dt;
                        float u = slot.DetachedAge / Mathf.Max(0.15f, slot.FadeLife);
                        if (u >= 1f)
                        {
                            slot.Live = false;
                            continue;
                        }
                        if (slot.DrawnArcLength < 0.12f)
                        {
                            slot.Live = false;
                            continue;
                        }

                        tail = EaseInCubic(Mathf.Clamp01((u - 0.24f) / 0.76f));
                        fadeMul = (1f - Smoothstep(0.58f, 1.0f, u)) * Smoothstep(0.06f, 0.28f, slot.DrawnArcLength);
                    }

                    if (cam == null || ribbonMaterial == null) continue;

                    slot.Mpb.SetColor(TintColorId, ribbonTint);
                    slot.Mpb.SetFloat(HeadId, head);
                    slot.Mpb.SetFloat(TailId, tail);
                    slot.Mpb.SetFloat(WidthId, effectiveWidth * slot.WidthScale);
                    slot.Mpb.SetVector(DriftId, Vector4.zero);
                    slot.Mpb.SetFloat(OpacityId, Mathf.Clamp01(opacity * slot.OpacityScale * fadeMul));
                }
                else
                {
                    slot.Age += dt;
                    float t = slot.Age / Mathf.Max(0.1f, slot.Life);
                    if (t >= 1f)
                    {
                        slot.Live = false;
                        continue;
                    }

                    if (cam == null || ribbonMaterial == null) continue;

                    float head = EaseOutCubic(Mathf.Min(1f, t / 0.62f));
                    float tail = EaseInCubic(Mathf.Clamp01((t - 0.38f) / 0.62f));

                    // Pure ambient environmental wind line: glides steadily along ambient wind, zero character coupling
                    Vector3 drift = ambientDrift * slot.Age;
                    slot.Mpb.SetColor(TintColorId, ribbonTint);
                    slot.Mpb.SetFloat(HeadId, head);
                    slot.Mpb.SetFloat(TailId, tail);
                    slot.Mpb.SetFloat(WidthId, effectiveWidth * slot.WidthScale);
                    slot.Mpb.SetVector(DriftId, new Vector4(drift.x, drift.y, drift.z, 0f));
                    slot.Mpb.SetFloat(OpacityId, opacity * slot.OpacityScale);
                }

                Graphics.DrawMesh(
                    slot.Mesh,
                    Matrix4x4.identity,
                    ribbonMaterial,
                    gameObject.layer,
                    null,
                    0,
                    slot.Mpb,
                    ShadowCastingMode.Off,
                    receiveShadows: false,
                    probeAnchor: null,
                    lightProbeUsage: LightProbeUsage.Off);
            }
        }

        /// <summary>
        /// Feeds a Perfect Dodge motion sample into progressive world-space silhouette drawing.
        /// Strictly restricted to aerial dodges (<paramref name="airborne"/> &amp;&amp; <paramref name="isPerfectDash"/>).
        /// </summary>
        public void RecordPerfectDashSample(Vector3 position, Vector3 velocity, float floorY, bool airborne, bool isPerfectDash, float dt)
        {
            float spd = velocity.magnitude;
            WindFormationTier tier = (airborne && isPerfectDash)
                ? (spd >= highSpeedThreshold
                    ? WindFormationTier.PerfectDash
                    : (spd >= subtleAerialMinSpeed ? WindFormationTier.SubtleAerial : WindFormationTier.None))
                : WindFormationTier.None;
            RecordActorMotionSample(position, velocity, floorY, tier, airborne && isPerfectDash, dt, null);
        }

        /// <summary>
        /// Feeds an aerial dodge motion sample to progressively draw world-space wind lines from Niko's silhouette edges.
        /// Grounded samples (<paramref name="airborne"/> == false) never generate wind lines and cleanly detach any
        /// previously forming aerial strokes so they remain suspended in world space.
        /// </summary>
        public void RecordActorMotionSample(
            Vector3 position,
            Vector3 velocity,
            float floorY,
            WindFormationTier tier,
            bool airborne,
            float dt,
            CharacterRigController rig = null)
        {
            EnsureInitialized();
            if (!enableRibbons || !enableJetWake || dt <= 1e-6f) return;

            float speed = velocity.magnitude;
            if (!airborne)
            {
                perfectDashBoostRemainT = 0f;
                tier = WindFormationTier.None;
            }
            else if (perfectDashBoostRemainT > 0f)
            {
                perfectDashBoostRemainT = Mathf.Max(0f, perfectDashBoostRemainT - dt);
                if (tier == WindFormationTier.None)
                {
                    tier = speed >= highSpeedThreshold ? WindFormationTier.PerfectDash : WindFormationTier.SubtleAerial;
                }
            }

            // Compute smoothed lateral acceleration (turning / momentum change) to bend newly forming curves naturally
            Vector3 rawAccel = (velocity - prevSmoothedVel) / dt;
            if (rawAccel.magnitude > 90f) rawAccel = Vector3.zero;
            prevSmoothedVel = velocity;

            Vector3 moveDir = speed > 0.1f
                ? (velocity / speed)
                : (airflowState.HasDodgeImpulse && airflowState.ImpulseDirection.sqrMagnitude > 1e-4f
                    ? airflowState.ImpulseDirection
                    : Vector3.forward);
            Vector3 rawLatAccel = rawAccel - moveDir * Vector3.Dot(rawAccel, moveDir);
            smoothedLatAccel = Vector3.Lerp(smoothedLatAccel, rawLatAccel, 1f - Mathf.Exp(-14f * dt));

            // 1. Advance all currently drawing silhouette ribbons (freezing previously committed points in world space)
            // Keep drawing continuously through active aerial dodges (even across brief launch ramp or parabola apex)
            float continueMinSpeed = airborne ? Mathf.Min(0.85f, subtleAerialMinSpeed) : GetTierMinSpeed(tier);
            bool canContinueDrawing = airborne && tier != WindFormationTier.None && (speed >= continueMinSpeed || perfectDashBoostRemainT > 0f);
            int activeDrawing = 0;

            for (int i = 0; i < ribbons.Length; i++)
            {
                RibbonSlot slot = ribbons[i];
                if (!slot.Live || !slot.IsJetWake || !slot.IsDrawing) continue;

                // Give newly spawned aerial dodge ribbons a brief launch grace (80ms) while airborne velocity ramps up
                if (!canContinueDrawing && !(airborne && slot.DrawTime < 0.08f))
                {
                    DetachRibbonSlot(slot);
                    continue;
                }

                if (AdvanceDrawingRibbon(slot, position, velocity, moveDir, speed, floorY, airborne, dt, rig))
                {
                    activeDrawing++;
                }
            }

            bool canStartNew = airborne && tier != WindFormationTier.None && speed >= GetTierMinSpeed(tier);
            if (!canStartNew)
            {
                distSinceLastStart = 0f;
                timeSinceLastStart = 0f;
                return;
            }

            // 2. Start new staggered silhouette-edge wind strokes according to movement tier, speed, and momentum turns
            distSinceLastStart += speed * dt;
            timeSinceLastStart += dt;

            int maxConcurrent = GetTierMaxConcurrentDrawing(tier, airborne, speed);
            float distSpacing = GetTierStartSpacing(tier, speed, smoothedLatAccel.magnitude);
            float timeSpacing = GetTierStartInterval(tier);

            bool shouldStart = activeDrawing < maxConcurrent &&
                               (activeDrawing == 0 ||
                                (distSinceLastStart >= distSpacing && timeSinceLastStart >= timeSpacing));

            if (shouldStart)
            {
                WindSilhouetteAnchor anchor = PickNextAnchor(avoidActive: true);
                BeginSilhouetteRibbon(anchor, position, velocity, floorY, tier, airborne, rig);
                activeDrawing++;

                // High-speed aerial or Perfect Dash can pair an opposing silhouette edge immediately
                if (tier == WindFormationTier.PerfectDash && activeDrawing < maxConcurrent && (airborne || speed >= 8.0f))
                {
                    WindSilhouetteAnchor opp = GetOpposingAnchor(anchor);
                    BeginSilhouetteRibbon(opp, position, velocity, floorY, tier, airborne, rig);
                }

                distSinceLastStart = 0f;
                timeSinceLastStart = 0f;
            }
        }

        /// <summary>
        /// Returns the current world midpoint of the first live character-drawn ribbon (used by unit tests).
        /// </summary>
        public bool TryGetFirstJetWakeMidpoint(out Vector3 midpoint)
        {
            midpoint = Vector3.zero;
            if (ribbons == null) return false;
            for (int i = 0; i < ribbons.Length; i++)
            {
                if (ribbons[i].Live && ribbons[i].IsJetWake && ribbons[i].DrawCount >= 2)
                {
                    midpoint = ribbons[i].CurvePoints[Points / 2];
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Inspects the first live character-drawn ribbon's frozen world origin, leading tip, drawing state,
        /// committed point count, and style scales (used by deterministic EditMode verification tests).
        /// </summary>
        public bool TryGetFirstJetWakeEndpoints(
            out Vector3 originWorld,
            out Vector3 tipWorld,
            out bool isDrawing,
            out int drawCount,
            out float widthScale,
            out float opacityScale)
        {
            originWorld = Vector3.zero;
            tipWorld = Vector3.zero;
            isDrawing = false;
            drawCount = 0;
            widthScale = 0f;
            opacityScale = 0f;
            if (ribbons == null) return false;

            for (int i = 0; i < ribbons.Length; i++)
            {
                RibbonSlot slot = ribbons[i];
                if (slot.Live && slot.IsJetWake && slot.DrawCount >= 2)
                {
                    originWorld = slot.DrawPoints[0];
                    tipWorld = slot.DrawPoints[slot.DrawCount - 1];
                    isDrawing = slot.IsDrawing;
                    drawCount = slot.DrawCount;
                    widthScale = slot.WidthScale;
                    opacityScale = slot.OpacityScale;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Copies the committed world-space control points of the first live character-drawn ribbon
        /// into <paramref name="buffer"/> and returns the count (for curve/momentum-change verification).
        /// </summary>
        public int CopyFirstJetWakeDrawPoints(Vector3[] buffer)
        {
            if (ribbons == null || buffer == null || buffer.Length == 0) return 0;
            for (int i = 0; i < ribbons.Length; i++)
            {
                RibbonSlot slot = ribbons[i];
                if (slot.Live && slot.IsJetWake && slot.DrawCount >= 2)
                {
                    int n = Mathf.Min(slot.DrawCount, buffer.Length);
                    for (int k = 0; k < n; k++)
                    {
                        buffer[k] = slot.DrawPoints[k];
                    }
                    return n;
                }
            }
            return 0;
        }

        private void UpdateSilhouetteWindFromLiveActor(float dt)
        {
            Transform actorTransform = ResolveActorTransform();
            if (actorTransform == null) return;

            Vector3 pos = actorTransform.position;
            Vector3 rawVel = Vector3.zero;
            if (hasPrevActorPos)
            {
                Vector3 frameDelta = pos - prevActorPos;
                if (frameDelta.magnitude > 3.5f)
                {
                    // True teleport / arena warp guard (never triggers on 0.6-1.0m Corkscrew vertical Hips transfer)
                    rawVel = Vector3.zero;
                    smoothedActorVel = Vector3.zero;
                    prevSmoothedVel = Vector3.zero;
                    smoothedLatAccel = Vector3.zero;
                    DetachAllDrawingRibbons();
                }
                else
                {
                    rawVel = frameDelta / dt;
                }
            }
            prevActorPos = pos;
            hasPrevActorPos = true;

            smoothedActorVel = Vector3.Lerp(smoothedActorVel, rawVel, 1f - Mathf.Exp(-18f * dt));

            // Also track live Hips bone velocity separately so root-baked aerial flips/backflips
            // (e.g. RollPerfectJump / Twist Flip vertical arc) trace their true 3D aerial motion cleanly.
            if (cachedRig != null && cachedRig.TryGetBone("Hips", out Transform hipsBone) && hipsBone != null)
            {
                Vector3 hipsPos = hipsBone.position;
                Vector3 rawHipsVel = Vector3.zero;
                if (hasPrevHipsPos)
                {
                    Vector3 hipsDelta = hipsPos - prevHipsPos;
                    if (hipsDelta.magnitude > 3.5f)
                    {
                        rawHipsVel = Vector3.zero;
                        smoothedHipsVel = Vector3.zero;
                    }
                    else
                    {
                        rawHipsVel = hipsDelta / dt;
                    }
                }
                prevHipsPos = hipsPos;
                hasPrevHipsPos = true;
                smoothedHipsVel = Vector3.Lerp(smoothedHipsVel, rawHipsVel, 1f - Mathf.Exp(-18f * dt));
            }
            else
            {
                hasPrevHipsPos = false;
                smoothedHipsVel = Vector3.zero;
            }

            CharacterLocomotionState state = cachedLocomotion != null ? cachedLocomotion.State : null;
            bool isAerialDodge = IsPerfectDashState(state, out bool isAirborne);
            Vector3 effectiveVel = (isAerialDodge && smoothedHipsVel.sqrMagnitude > smoothedActorVel.sqrMagnitude)
                ? smoothedHipsVel
                : smoothedActorVel;
            float speed = effectiveVel.magnitude;
            WindFormationTier tier = ClassifyFormationTier(state, speed, subtleAerialMinSpeed, highSpeedThreshold, out isAirborne);
            float floorY = isAerialDodge ? Mathf.Min(pos.y, SampleGroundHeight(pos.x, pos.z, pos.y)) : pos.y;

            // Keep aerial boost alive only while still in an aerial dodge state (or while state hasn't cleared yet)
            bool activeAirDodge = isAerialDodge && isAirborne;
            RecordActorMotionSample(pos, effectiveVel, floorY, tier, activeAirDodge, dt, cachedRig);
        }

        private void BeginSilhouetteRibbon(
            WindSilhouetteAnchor anchor,
            Vector3 actorPos,
            Vector3 velocity,
            float floorY,
            WindFormationTier tier,
            bool airborne,
            CharacterRigController rig)
        {
            RibbonSlot slot = AcquireJetWakeSlot();
            if (slot == null) return;

            wakeSpawnCounter++;
            totalJetWakesSpawned++;

            float h0 = Hash01(wakeSpawnCounter * 41 + 3);
            float h1 = Hash01(wakeSpawnCounter * 41 + 11);
            float h2 = Hash01(wakeSpawnCounter * 41 + 19);

            float speed = velocity.magnitude;
            Vector3 moveDir = speed > 0.1f ? (velocity / speed) : Vector3.forward;
            Vector3 startPos = ResolveSilhouetteAnchorWorldPos(anchor, actorPos, moveDir, rig);
            float clampY = floorY + 0.16f;
            if (startPos.y < clampY) startPos.y = clampY;

            slot.DrawPoints[0] = startPos;
            slot.DrawPoints[1] = startPos;
            slot.DrawCount = 2;
            slot.DrawnArcLength = 0f;
            slot.DrawTime = 0f;
            slot.DetachedAge = 0f;
            slot.SmoothedTipPos = startPos;
            slot.Anchor = anchor;
            slot.Tier = tier;
            slot.FloorClampY = clampY;
            slot.SideSign = ((int)anchor % 2 == 0) ? -1f : 1f;
            slot.WavePhase = h0 * Mathf.PI * 2f;
            slot.WaveFreq = Mathf.Lerp(1.15f, 1.85f, h1);

            float speed01 = Mathf.Clamp01((speed - subtleAerialMinSpeed) / 11.5f);

            switch (tier)
            {
                case WindFormationTier.SubtleAerial:
                    slot.MaxDrawDuration = Mathf.Lerp(0.30f, 0.42f, h2);
                    slot.MaxArcLength = Mathf.Lerp(3.0f, 4.6f, h1);
                    slot.FadeLife = wakeLifetime * Mathf.Lerp(0.76f, 0.96f, h0);
                    slot.WidthScale = Mathf.Lerp(0.86f, 1.06f, h2);
                    slot.OpacityScale = Mathf.Lerp(0.60f, 0.76f, h1);
                    slot.WaveAmp = wakeDispersionCurl * 0.85f;
                    break;

                case WindFormationTier.HighSpeed:
                    slot.MaxDrawDuration = Mathf.Lerp(0.34f, 0.46f, h2);
                    slot.MaxArcLength = Mathf.Lerp(4.0f, 5.8f, speed01) * Mathf.Lerp(0.88f, 1.12f, h1);
                    slot.FadeLife = wakeLifetime * Mathf.Lerp(0.85f, 1.05f, h0);
                    slot.WidthScale = Mathf.Lerp(0.96f, 1.16f, speed01);
                    slot.OpacityScale = Mathf.Lerp(0.70f, 0.86f, speed01);
                    slot.WaveAmp = wakeDispersionCurl * Mathf.Lerp(0.95f, 1.20f, speed01);
                    break;

                default: // WindFormationTier.PerfectDash (fast aerial dodge)
                    slot.MaxDrawDuration = Mathf.Lerp(0.38f, 0.52f, h2);
                    slot.MaxArcLength = Mathf.Lerp(4.5f, 7.2f, speed01) * Mathf.Lerp(0.88f, 1.14f, h1);
                    slot.FadeLife = wakeLifetime * Mathf.Lerp(0.94f, 1.24f, h0);
                    slot.WidthScale = Mathf.Lerp(1.04f, 1.34f, speed01);
                    slot.OpacityScale = Mathf.Lerp(0.76f, 0.98f, speed01);
                    slot.WaveAmp = wakeDispersionCurl * Mathf.Lerp(1.05f, 1.42f, speed01);
                    break;
            }

            slot.IsDrawing = true;
            slot.IsJetWake = true;
            slot.Live = true;

            RebuildSlotMeshFromDrawPoints(slot);
        }

        private bool AdvanceDrawingRibbon(
            RibbonSlot slot,
            Vector3 actorPos,
            Vector3 velocity,
            Vector3 moveDir,
            float speed,
            float floorY,
            bool airborne,
            float dt,
            CharacterRigController rig)
        {
            slot.DrawTime += dt;
            slot.FloorClampY = Mathf.Min(slot.FloorClampY, floorY + 0.16f);

            // Live world position of this ribbon's assigned silhouette edge on Niko's body
            Vector3 rawAnchor = ResolveSilhouetteAnchorWorldPos(slot.Anchor, actorPos, moveDir, rig);

            // Guard against large discontinuities (e.g. instant teleport / warp)
            Vector3 prevCommitted = slot.DrawPoints[slot.DrawCount - 2];
            if (Vector3.Distance(prevCommitted, rawAnchor) > 3.5f)
            {
                DetachRibbonSlot(slot);
                return false;
            }

            Vector3 refUp = Mathf.Abs(moveDir.y) > 0.90f ? Vector3.right : Vector3.up;
            Vector3 lateral = Vector3.Cross(refUp, moveDir).normalized;
            Vector3 orthoUp = Vector3.Cross(moveDir, lateral).normalized;

            // Gentle fluid-air curve & momentum-change deflection applied ONLY to the newly forming tip
            float emerge01 = Smoothstep(0.0f, 0.48f, slot.DrawnArcLength);
            float waveArg = slot.DrawnArcLength * slot.WaveFreq + slot.WavePhase;
            Vector3 fluidOffset =
                lateral * (Mathf.Sin(waveArg) * slot.WaveAmp * slot.SideSign * emerge01) +
                orthoUp * (Mathf.Cos(waveArg * 0.82f + 0.5f) * (slot.WaveAmp * 0.45f) * emerge01);

            // Momentum-change curvature: banking/turning or aerial whip subtly deflects the forming airflow outward
            Vector3 momentumOffset = Vector3.ClampMagnitude(-smoothedLatAccel * 0.011f, 0.22f) * emerge01;

            Vector3 targetTip = rawAnchor + fluidOffset + momentumOffset;
            float clampY = floorY + (airborne ? 0.14f : 0.18f);
            if (targetTip.y < clampY) targetTip.y = clampY;

            // Smooth tip tracking prevents high-frequency animation bone jitter while staying tightly coupled to silhouette
            slot.SmoothedTipPos = Vector3.Lerp(slot.SmoothedTipPos, targetTip, 1f - Mathf.Exp(-30f * dt));
            Vector3 liveTip = slot.SmoothedTipPos;

            float spacing = Mathf.Clamp(drawSampleSpacing, 0.08f, 0.35f);
            float segDist = Vector3.Distance(prevCommitted, liveTip);

            // Commit permanently into world space whenever Niko's silhouette advances past sample spacing.
            // Previously committed points [0 .. DrawCount - 2] are NEVER altered afterward!
            if (segDist >= spacing)
            {
                slot.DrawPoints[slot.DrawCount - 1] = liveTip;
                slot.DrawnArcLength += segDist;

                if (slot.DrawCount < MaxDrawPoints)
                {
                    slot.DrawPoints[slot.DrawCount] = liveTip;
                    slot.DrawCount++;
                }
                else
                {
                    RebuildSlotMeshFromDrawPoints(slot);
                    DetachRibbonSlot(slot);
                    return false;
                }
            }
            else
            {
                // Update ONLY the actively forming leading tip
                slot.DrawPoints[slot.DrawCount - 1] = liveTip;
            }

            RebuildSlotMeshFromDrawPoints(slot);

            float currentTotalLen = slot.DrawnArcLength + Vector3.Distance(slot.DrawPoints[slot.DrawCount - 2], liveTip);
            if (slot.DrawTime >= slot.MaxDrawDuration || currentTotalLen >= slot.MaxArcLength)
            {
                slot.DrawnArcLength = currentTotalLen;
                DetachRibbonSlot(slot);
                return false;
            }

            return true;
        }

        private void DetachRibbonSlot(RibbonSlot slot)
        {
            if (slot == null || !slot.IsDrawing) return;
            slot.IsDrawing = false;
            slot.DetachedAge = 0f;
            if (slot.DrawCount >= 2)
            {
                float tailSeg = Vector3.Distance(slot.DrawPoints[slot.DrawCount - 2], slot.DrawPoints[slot.DrawCount - 1]);
                slot.DrawnArcLength = Mathf.Max(slot.DrawnArcLength, tailSeg);
            }
            if (slot.DrawnArcLength < 0.12f)
            {
                slot.Live = false;
            }
        }

        private void DetachAllDrawingRibbons()
        {
            if (ribbons == null) return;
            for (int i = 0; i < ribbons.Length; i++)
            {
                if (ribbons[i].Live && ribbons[i].IsJetWake && ribbons[i].IsDrawing)
                {
                    DetachRibbonSlot(ribbons[i]);
                }
            }
        }

        /// <summary>
        /// Arc-length-parameterized Catmull-Rom resampling of <c>slot.DrawPoints[0..DrawCount-1]</c>
        /// onto the pre-allocated <c>Points + 1</c> world-space mesh vertices.
        /// Guarantees smooth curves through all stationary committed world points with zero allocations.
        /// </summary>
        private void RebuildSlotMeshFromDrawPoints(RibbonSlot slot)
        {
            int count = slot.DrawCount;
            if (count < 2) return;

            Vector3[] dp = slot.DrawPoints;
            arcCumulScratch[0] = 0f;
            for (int i = 1; i < count; i++)
            {
                arcCumulScratch[i] = arcCumulScratch[i - 1] + Vector3.Distance(dp[i - 1], dp[i]);
            }

            float totalLen = arcCumulScratch[count - 1];
            if (totalLen < 1e-4f) return;

            Vector3[] curvePts = slot.CurvePoints;
            int seg = 0;
            for (int p = 0; p <= Points; p++)
            {
                float targetArc = (p / (float)Points) * totalLen;
                while (seg < count - 2 && arcCumulScratch[seg + 1] < targetArc)
                {
                    seg++;
                }

                float segLen = Mathf.Max(1e-5f, arcCumulScratch[seg + 1] - arcCumulScratch[seg]);
                float u = Mathf.Clamp01((targetArc - arcCumulScratch[seg]) / segLen);

                Vector3 p1 = dp[seg];
                Vector3 p2 = dp[seg + 1];
                Vector3 p0 = seg > 0 ? dp[seg - 1] : (p1 * 2f - p2);
                Vector3 p3 = seg + 2 < count ? dp[seg + 2] : (p2 * 2f - p1);

                curvePts[p] = EvalCatmullRom(p0, p1, p2, p3, u);
            }

            // Ensure exact world-space origin & tip endpoints
            curvePts[0] = dp[0];
            curvePts[Points] = dp[count - 1];

            Vector3[] verts = slot.Vertices;
            Vector3[] nexts = slot.NextVertices;
            for (int p = 0; p <= Points; p++)
            {
                Vector3 cur = curvePts[p];
                Vector3 nxt = p < Points ? curvePts[p + 1] : (cur * 2f - curvePts[p - 1]);
                verts[p * 2] = cur;
                verts[p * 2 + 1] = cur;
                nexts[p * 2] = nxt;
                nexts[p * 2 + 1] = nxt;
            }

            slot.Mesh.vertices = verts;
            slot.Mesh.SetUVs(1, nexts);
        }

        private static Vector3 EvalCatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * (
                (2f * p1) +
                (-p0 + p2) * t +
                (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        private float GetTierMinSpeed(WindFormationTier tier)
        {
            return tier switch
            {
                WindFormationTier.SubtleAerial => subtleAerialMinSpeed,
                WindFormationTier.HighSpeed => Mathf.Min(5.0f, highSpeedThreshold * 0.72f),
                WindFormationTier.PerfectDash => minWakeSpeed,
                _ => float.MaxValue,
            };
        }

        private static int GetTierMaxConcurrentDrawing(WindFormationTier tier, bool airborne, float speed)
        {
            if (!airborne) return 0;
            return tier switch
            {
                WindFormationTier.SubtleAerial => 2,
                WindFormationTier.HighSpeed => 2,
                WindFormationTier.PerfectDash => speed >= 9.5f ? 3 : 2,
                _ => 0,
            };
        }

        private float GetTierStartSpacing(WindFormationTier tier, float speed, float latAccelMag)
        {
            float turnTighten = latAccelMag > 12f ? 0.80f : 1.0f;
            float speed01 = Mathf.Clamp01((speed - minWakeSpeed) / 10.0f);
            return tier switch
            {
                WindFormationTier.SubtleAerial => wakeEmitSpacing * 1.55f,
                WindFormationTier.HighSpeed => wakeEmitSpacing * Mathf.Lerp(1.10f, 0.82f, speed01) * turnTighten,
                WindFormationTier.PerfectDash => wakeEmitSpacing * Mathf.Lerp(0.88f, 0.62f, speed01) * turnTighten,
                _ => wakeEmitSpacing * 2f,
            };
        }

        private static float GetTierStartInterval(WindFormationTier tier)
        {
            return tier switch
            {
                WindFormationTier.SubtleAerial => 0.28f,
                WindFormationTier.HighSpeed => 0.14f,
                WindFormationTier.PerfectDash => 0.10f,
                _ => 0.50f,
            };
        }

        private WindSilhouetteAnchor PickNextAnchor(bool avoidActive)
        {
            // Cycle across shoulders, arms, torso flanks, and legs so wind lines emerge organically around the full silhouette
            int baseIdx = (wakeSpawnCounter * 3 + 1) % AnchorCount;
            if (!avoidActive || ribbons == null)
            {
                return (WindSilhouetteAnchor)baseIdx;
            }

            for (int step = 0; step < AnchorCount; step++)
            {
                WindSilhouetteAnchor candidate = (WindSilhouetteAnchor)((baseIdx + step) % AnchorCount);
                bool inUse = false;
                for (int i = 0; i < ribbons.Length; i++)
                {
                    if (ribbons[i].Live && ribbons[i].IsJetWake && ribbons[i].IsDrawing && ribbons[i].Anchor == candidate)
                    {
                        inUse = true;
                        break;
                    }
                }
                if (!inUse) return candidate;
            }

            return (WindSilhouetteAnchor)baseIdx;
        }

        private static WindSilhouetteAnchor GetOpposingAnchor(WindSilhouetteAnchor anchor)
        {
            return anchor switch
            {
                WindSilhouetteAnchor.LeftShoulder => WindSilhouetteAnchor.RightArmOuter,
                WindSilhouetteAnchor.RightShoulder => WindSilhouetteAnchor.LeftArmOuter,
                WindSilhouetteAnchor.LeftArmOuter => WindSilhouetteAnchor.RightLegOuter,
                WindSilhouetteAnchor.RightArmOuter => WindSilhouetteAnchor.LeftLegOuter,
                WindSilhouetteAnchor.TorsoLeft => WindSilhouetteAnchor.RightShoulder,
                WindSilhouetteAnchor.TorsoRight => WindSilhouetteAnchor.LeftShoulder,
                WindSilhouetteAnchor.LeftLegOuter => WindSilhouetteAnchor.RightShoulder,
                _ => WindSilhouetteAnchor.LeftShoulder,
            };
        }

        private void SpawnAmbientViewportRibbon(RibbonSlot slot, Camera cam, float level, Vector3 wind)
        {
            Vector3 across = new(wind.z, 0f, -wind.x);
            float len = 6f + Random.value * 5f;
            bool doLoop = Random.value < loopProbability;
            float r = 0.32f + Random.value * 0.22f;
            float loopAt = len * (0.30f + Random.value * 0.35f);
            float loopCircum = Mathf.PI * 2f * r;
            float total = len + (doLoop ? loopCircum : 0f);
            float amp = 0.20f + Random.value * 0.35f;
            float freq = 0.55f + Random.value * 0.50f;
            float phase = Random.value * Mathf.PI * 2f;
            float height = 1.5f + Random.value * 1.3f;

            float vx = 0.5f + (Random.value - 0.5f) * 0.75f;
            float vy = 0.55f + (Random.value - 0.5f) * 0.60f;
            Ray viewRay = cam.ViewportPointToRay(new Vector3(vx, vy, 0f));
            Vector3 centerOnPlane;
            if (Mathf.Abs(viewRay.direction.y) > 1e-4f)
            {
                float dist = (level - viewRay.origin.y) / viewRay.direction.y;
                centerOnPlane = viewRay.origin + viewRay.direction * dist;
            }
            else
            {
                centerOnPlane = cam.transform.position + cam.transform.forward * 18f;
            }

            Vector3 origin = new Vector3(centerOnPlane.x, 0f, centerOnPlane.z) - wind * (len * 0.5f);

            float prevGroundY = level;
            float nextGroundY = level;
            for (int i = 0; i <= Points; i++)
            {
                float q = (i / (float)Points) * total;
                float d = q;
                float up = 0f;

                if (doLoop && q > loopAt)
                {
                    if (q > loopAt + loopCircum)
                    {
                        d = q - loopCircum;
                    }
                    else
                    {
                        float a = (q - loopAt) / r;
                        d = loopAt + r * Mathf.Sin(a);
                        up = r * (1f - Mathf.Cos(a));
                    }
                }

                Vector3 p = origin + wind * d + across * (amp * Mathf.Sin(d * freq + phase) + up * 0.3f);
                int sub = i & 7;
                if (sub == 0)
                {
                    prevGroundY = i == 0 ? Mathf.Max(0f, SampleGroundHeight(p.x, p.z, level)) : nextGroundY;
                    int aheadIdx = Mathf.Min(Points, i + 8);
                    float aheadQ = (aheadIdx / (float)Points) * total;
                    Vector3 aheadP = origin + wind * aheadQ;
                    nextGroundY = (aheadIdx == i) ? prevGroundY : Mathf.Max(0f, SampleGroundHeight(aheadP.x, aheadP.z, level));
                    p.y = prevGroundY + height;
                }
                else
                {
                    p.y = Mathf.Lerp(prevGroundY, nextGroundY, sub * 0.125f) + height;
                }
                spawnCurvePoints[i] = p;
                spawnCurveLift[i] = up + Mathf.Sin(d * 0.9f + phase) * 0.12f;
            }

            float stepLen = total / Points;
            for (int i = 1; i <= Points; i++)
            {
                spawnCurvePoints[i].y = Mathf.Max(spawnCurvePoints[i].y, spawnCurvePoints[i - 1].y - stepLen * 0.4f);
            }
            for (int i = Points - 1; i >= 0; i--)
            {
                spawnCurvePoints[i].y = Mathf.Max(spawnCurvePoints[i].y, spawnCurvePoints[i + 1].y - stepLen * 0.4f);
            }
            for (int i = 0; i <= Points; i++)
            {
                spawnCurvePoints[i].y += spawnCurveLift[i];
            }

            for (int i = 0; i <= Points; i++)
            {
                Vector3 p = spawnCurvePoints[i];
                Vector3 n = i < Points ? spawnCurvePoints[i + 1] : (p * 2f - spawnCurvePoints[i - 1]);
                slot.CurvePoints[i] = p;
                slot.Vertices[i * 2] = p;
                slot.Vertices[i * 2 + 1] = p;
                slot.NextVertices[i * 2] = n;
                slot.NextVertices[i * 2 + 1] = n;
            }

            slot.Mesh.vertices = slot.Vertices;
            slot.Mesh.SetUVs(1, slot.NextVertices);
            slot.Age = 0f;
            slot.Life = 2.4f + Random.value * 1.3f;
            slot.WidthScale = 1f;
            slot.OpacityScale = 1f;
            slot.IsDrawing = false;
            slot.IsJetWake = false;
            slot.Live = true;
        }

        private Transform ResolveActorTransform()
        {
            if (focusTarget != null)
            {
                if (cachedLocomotion == null)
                {
                    cachedLocomotion = focusTarget.GetComponent<CharacterLocomotionController>()
                        ?? focusTarget.GetComponentInParent<CharacterLocomotionController>()
                        ?? focusTarget.GetComponentInChildren<CharacterLocomotionController>(true);
                }
                if (cachedRig == null)
                {
                    Transform rigRoot = cachedLocomotion != null ? cachedLocomotion.transform : focusTarget;
                    cachedRig = rigRoot.GetComponent<CharacterRigController>() ?? rigRoot.GetComponentInChildren<CharacterRigController>(true);
                }
                return cachedLocomotion != null ? cachedLocomotion.transform : focusTarget;
            }
            if (cachedLocomotion != null)
            {
                if (cachedRig == null)
                {
                    cachedRig = cachedLocomotion.GetComponent<CharacterRigController>()
                        ?? cachedLocomotion.GetComponentInChildren<CharacterRigController>(true);
                }
                return cachedLocomotion.transform;
            }
            if (GameCameraController.Active != null && GameCameraController.Active.FollowTarget != null)
            {
                // FollowTarget often points to a child model pivot (e.g. Player/PlayerModel) while
                // CharacterLocomotionController lives on the parent Player root — walk parent/children so
                // aerial dodge state is always resolved cleanly.
                Transform t = GameCameraController.Active.FollowTarget;
                cachedLocomotion = t.GetComponent<CharacterLocomotionController>()
                    ?? t.GetComponentInParent<CharacterLocomotionController>()
                    ?? t.GetComponentInChildren<CharacterLocomotionController>(true);
                if (cachedLocomotion == null)
                {
                    cachedLocomotion = FindAnyObjectByType<CharacterLocomotionController>();
                }
                Transform rigRoot = cachedLocomotion != null ? cachedLocomotion.transform : t;
                cachedRig = rigRoot.GetComponent<CharacterRigController>()
                    ?? rigRoot.GetComponentInChildren<CharacterRigController>(true);
                return cachedLocomotion != null ? cachedLocomotion.transform : t;
            }
            cachedLocomotion = FindAnyObjectByType<CharacterLocomotionController>();
            if (cachedLocomotion != null)
            {
                cachedRig = cachedLocomotion.GetComponent<CharacterRigController>()
                    ?? cachedLocomotion.GetComponentInChildren<CharacterRigController>(true);
                return cachedLocomotion.transform;
            }
            return null;
        }

        private float ResolveActorReferenceLevel()
        {
            Transform t = ResolveActorTransform();
            return t != null ? t.position.y : 0f;
        }

        private Vector3 ResolveFallbackWindDir()
        {
            Vector3 w = new(windDirection.x, 0f, windDirection.z);
            if (w.sqrMagnitude < 1e-4f) w = new Vector3(-0.5708f, 0f, 0.8211f);
            return w.normalized;
        }

        private void EnsureMaterial()
        {
            if (ribbonMaterial != null) return;
            Shader sh = Shader.Find("Stylized/Wind Ribbon");
            if (sh != null)
            {
                runtimeMaterial = new Material(sh) { name = "Runtime_StylizedWindRibbon" };
                ribbonMaterial = runtimeMaterial;
            }
        }

        private static RibbonSlot CreateRibbonSlot(int index, bool isJetWake)
        {
            Vector3[] curvePts = new Vector3[Points + 1];
            Vector3[] verts = new Vector3[VertexCount];
            Vector3[] nexts = new Vector3[VertexCount];
            Vector2[] uvs = new Vector2[VertexCount];
            int[] tris = new int[Points * 6];

            for (int i = 0; i <= Points; i++)
            {
                float s = i / (float)Points;
                uvs[i * 2] = new Vector2(s, -1f);
                uvs[i * 2 + 1] = new Vector2(s, 1f);

                if (i < Points)
                {
                    int t = i * 6;
                    int v = i * 2;
                    tris[t] = v;
                    tris[t + 1] = v + 1;
                    tris[t + 2] = v + 2;
                    tris[t + 3] = v + 1;
                    tris[t + 4] = v + 3;
                    tris[t + 5] = v + 2;
                }
            }

            Mesh mesh = new() { name = $"StylizedWindRibbon_{index}" };
            mesh.MarkDynamic();
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.SetUVs(1, nexts);
            mesh.triangles = tris;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 5000f);

            return new RibbonSlot
            {
                Mesh = mesh,
                CurvePoints = curvePts,
                Vertices = verts,
                NextVertices = nexts,
                DrawPoints = isJetWake ? new Vector3[MaxDrawPoints] : null,
                Mpb = new MaterialPropertyBlock(),
                IsJetWake = isJetWake,
            };
        }

        private float SampleGroundHeight(float x, float z, float refY)
        {
            Vector3 origin = new Vector3(x, Mathf.Max(refY + 12f, 16f), z);
            int hits = Physics.RaycastNonAlloc(origin, Vector3.down, groundHits, 32f, groundLayers, QueryTriggerInteraction.Ignore);
            float bestY = float.NegativeInfinity;
            for (int i = 0; i < hits; i++)
            {
                RaycastHit h = groundHits[i];
                if (h.collider == null || h.normal.y < 0.55f) continue;
                if (h.point.y > bestY) bestY = h.point.y;
            }
            return bestY > float.NegativeInfinity ? bestY : refY;
        }

        private RibbonSlot FindFreeAmbientSlot()
        {
            int ambientLimit = Mathf.Min(ribbons.Length, Mathf.Clamp(ribbonCount, 1, 12));
            for (int i = 0; i < ambientLimit; i++)
            {
                if (!ribbons[i].Live) return ribbons[i];
            }
            return null;
        }

        private RibbonSlot AcquireJetWakeSlot()
        {
            int start = Mathf.Min(ribbons.Length, Mathf.Clamp(ribbonCount, 1, 12));
            if (start >= ribbons.Length) return null;

            // Prefer completely inactive slots first
            for (int i = start; i < ribbons.Length; i++)
            {
                if (!ribbons[i].Live) return ribbons[i];
            }

            // Next recycle the oldest detached (already fading) slot so actively drawing strokes are never stolen
            RibbonSlot oldestDetached = null;
            for (int i = start; i < ribbons.Length; i++)
            {
                if (!ribbons[i].IsDrawing && (oldestDetached == null || ribbons[i].DetachedAge > oldestDetached.DetachedAge))
                {
                    oldestDetached = ribbons[i];
                }
            }
            if (oldestDetached != null) return oldestDetached;

            // Final fallback: recycle the longest-drawing slot
            RibbonSlot oldest = ribbons[start];
            for (int i = start + 1; i < ribbons.Length; i++)
            {
                if (ribbons[i].DrawTime > oldest.DrawTime) oldest = ribbons[i];
            }
            return oldest;
        }

        private static void SafeDestroy(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        private static float Smoothstep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / Mathf.Max(1e-5f, b - a));
            return t * t * (3f - 2f * t);
        }

        private static float Hash01(int seed)
        {
            uint x = (uint)(seed * 747796405 + 2891336453);
            x = ((x >> ((int)((x >> 28) + 4))) ^ x) * 277803737u;
            x = (x >> 22) ^ x;
            return (x & 0x00FFFFFFu) / 16777215f;
        }

        public static float EaseOutCubic(float t)
        {
            float inv = 1f - Mathf.Clamp01(t);
            return 1f - inv * inv * inv;
        }

        public static float EaseInCubic(float t)
        {
            float c = Mathf.Clamp01(t);
            return c * c * c;
        }
    }
}
