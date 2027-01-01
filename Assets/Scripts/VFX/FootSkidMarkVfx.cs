using EtherealStar.Character;
using EtherealStar.Locomotion;
using EtherealStar.Lighting;
using UnityEngine;
using UnityEngine.Rendering;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Grounded Perfect Dash skid mark renderer: paints subtle, human-shoe-scale ground-conforming
    /// friction scuffs directly onto the surface wherever Niko's contacting foot(s) slide during a
    /// grounded Perfect Dash skid.
    ///
    /// - NOT a smoke emitter and NOT a dark vehicle tire track: builds thin, soft, organic ribbon
    ///   meshes along each sliding foot's true floor trajectory.
    /// - Width and scuff opacity modulate subtly with slide speed, foot contact weight, sole angle
    ///   (heel/toe edge vs flat sole), and natural slip-stick micro-variation.
    /// - Marks stay grounded on the surface after Niko moves away, then softly dust away over time.
    /// - Strictly gated to grounded Perfect Skids with actual foot-to-ground contact and sliding speed;
    ///   never activates during ordinary locomotion or aerial dodges.
    /// - Zero per-frame heap allocations; all strip meshes and vertex buffers are pre-allocated.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(218)]
    [AddComponentMenu("Ethereal Star/VFX/Foot Skid Mark VFX")]
    public sealed class FootSkidMarkVfx : MonoBehaviour
    {
        private const int MaxMarkStrips = 10;
        private const int MaxPointsPerStrip = 64;
        private const int MaxVertsPerStrip = MaxPointsPerStrip * 2;
        private const int MaxIndicesPerStrip = (MaxPointsPerStrip - 1) * 6;

        private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
        private static readonly int EdgeColorId = Shader.PropertyToID("_EdgeColor");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        private static readonly int FadeId = Shader.PropertyToID("_Fade");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");

        private struct TrackPoint
        {
            public Vector3 Position;
            public Vector3 Normal;
            public Vector3 Forward;
            public float Distance;
            public float HalfWidth;
            public float Pressure;
        }

        private sealed class MarkStrip
        {
            public bool Alive;
            public bool Recording;
            public bool IsLeftFoot;
            public float SealedAge;
            public float HoldDuration;
            public float FadeDuration;
            public float Seed;
            public float MaxWidth;
            public float MaxElevationAboveFloor;
            public int PointCount;
            public bool MeshDirty;
            public readonly TrackPoint[] Points = new TrackPoint[MaxPointsPerStrip];
            public Vector3[] Vertices;
            public Vector2[] Uvs;
            public Color[] Colors;
            public int[] Triangles;
            public Mesh Mesh;
            public MaterialPropertyBlock Mpb;
        }

        private struct FootSlideTracker
        {
            public bool Primed;
            public Vector3 PrevContactPos;
            public float ActiveSlideDuration;
            public MarkStrip ActiveStrip;
        }

        [Header("Master Switch & Material")]
        [SerializeField] private bool enableSkidMark = true;
        [SerializeField] private Material skidMaterialOverride = null;

        [Header("Ground Contact & Slide Thresholds")]
        [Range(0.10f, 0.40f)]
        [Tooltip("Maximum height (meters) of foot/toe above ground to qualify as active ground contact.")]
        [SerializeField] private float footContactMaxHeight = 0.24f;

        [Range(0.6f, 4.0f)]
        [Tooltip("Minimum horizontal foot sliding speed (m/s) required to carve a ground skid mark.")]
        [SerializeField] private float minSlideSpeed = 1.6f;

        [SerializeField] private LayerMask groundLayers = ~0;

        [Range(0.005f, 0.04f)]
        [Tooltip("Tiny offset along the ground normal preventing Z-fighting while keeping marks flush on the surface.")]
        [SerializeField] private float surfaceOffset = 0.014f;

        [Header("Mark Appearance & Persistence")]
        [Range(0.03f, 0.14f)]
        [Tooltip("Minimum shoe-edge scuff width (meters) for light/entry contact.")]
        [SerializeField] private float minMarkWidth = 0.058f;

        [Range(0.07f, 0.22f)]
        [Tooltip("Maximum shoe-sole scrape width (meters) under peak skid speed and firm foot contact.")]
        [SerializeField] private float maxMarkWidth = 0.122f;

        [Range(0.03f, 0.18f)]
        [Tooltip("Minimum world distance (meters) between committed trajectory vertices along the sliding foot path.")]
        [SerializeField] private float minVertexSpacing = 0.065f;

        [Tooltip("Weathered charcoal-umber inner scuff tone resembling a human shoe scraping across ground (readable without looking like black tire rubber).")]
        [SerializeField] private Color coreColor = new(0.165f, 0.160f, 0.158f, 0.76f);

        [Tooltip("Feathered dusty outer scuff rub color blending softly into the surface.")]
        [SerializeField] private Color edgeColor = new(0.32f, 0.31f, 0.30f, 0.46f);

        [Range(0.15f, 0.90f)]
        [Tooltip("Peak scuff opacity tuned for clear orthographic gameplay readability without heavy dark streaks.")]
        [SerializeField] private float peakOpacity = 0.72f;

        [Range(0.30f, 4.0f)]
        [Tooltip("Seconds a finished shoe scuff mark remains visible on the ground after Niko moves away.")]
        [SerializeField] private float holdDuration = 1.30f;

        [Range(0.30f, 3.5f)]
        [Tooltip("Seconds over which a scuff mark naturally fades out after its hold period.")]
        [SerializeField] private float fadeDuration = 1.10f;

        private readonly RaycastHit[] surfaceHits = new RaycastHit[8];
        private MarkStrip[] stripPool;
        private Material activeMat;
        private Material ownedMat;
        private StylizedSceneLighting sceneLighting;
        private FootSlideTracker leftTracker;
        private FootSlideTracker rightTracker;
        private int totalMarksCreated;
        private int leftMarksCreated;
        private int rightMarksCreated;
        private bool initialized;

        public bool EnableSkidMark
        {
            get => enableSkidMark;
            set => enableSkidMark = value;
        }

        public int ActiveMarkCount
        {
            get
            {
                if (stripPool == null) return 0;
                int c = 0;
                for (int i = 0; i < stripPool.Length; i++)
                {
                    if (stripPool[i].Alive && stripPool[i].PointCount >= 2) c++;
                }
                return c;
            }
        }

        public int TotalMarksCreated => totalMarksCreated;
        public int LeftFootMarkCount => leftMarksCreated;
        public int RightFootMarkCount => rightMarksCreated;
        public Color CoreColor => coreColor;
        public float PeakOpacity => peakOpacity;

        public int TotalActiveVertices
        {
            get
            {
                if (stripPool == null) return 0;
                int c = 0;
                for (int i = 0; i < stripPool.Length; i++)
                {
                    if (stripPool[i].Alive) c += stripPool[i].PointCount;
                }
                return c;
            }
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
            if (stripPool != null)
            {
                for (int i = 0; i < stripPool.Length; i++)
                {
                    if (stripPool[i]?.Mesh != null) SafeDestroy(stripPool[i].Mesh);
                }
                stripPool = null;
            }
            if (ownedMat != null) SafeDestroy(ownedMat);
            ownedMat = null;
            activeMat = null;
        }

        public void EnsureInitialized()
        {
            if (initialized) return;

            stripPool = new MarkStrip[MaxMarkStrips];
            for (int i = 0; i < MaxMarkStrips; i++)
            {
                stripPool[i] = CreateMarkStrip(i);
            }
            EnsureMaterial();
            sceneLighting = StylizedSceneLighting.Active ?? FindAnyObjectByType<StylizedSceneLighting>();
            initialized = true;
        }

        /// <summary>
        /// Pure classifier determining whether Niko's locomotion state is currently a grounded Perfect Dash skid.
        /// Rejects ordinary movement, non-perfect dodges, corkscrew spins, and all aerial states.
        /// </summary>
        public static bool IsGroundedPerfectSkidState(CharacterLocomotionState state)
        {
            if (state == null) return false;
            if (state.Airborne || state.Falling || state.JumpAirborne) return false;
            return state.Dodging &&
                   state.DodgeIsPerfect &&
                   state.DodgeMode == DodgeMode.PerfectSkid;
        }

        /// <summary>
        /// Evaluates whether a specific foot (heel/ankle + optional toe) is physically contacting the ground
        /// and actively sliding horizontally fast enough to leave a friction skid mark.
        /// </summary>
        public static bool EvaluateFootSkidContact(
            Vector3 footPos,
            bool hasToe,
            Vector3 toePos,
            float groundY,
            float maxContactHeight,
            Vector3 prevContactPos,
            bool hadPrev,
            float minSpeed,
            float dt,
            out Vector3 contactGroundPos,
            out Vector3 slideDir,
            out float slideSpeed)
        {
            return EvaluateFootSkidContact(
                footPos, hasToe, toePos, groundY, maxContactHeight,
                prevContactPos, hadPrev, minSpeed, dt,
                out contactGroundPos, out slideDir, out slideSpeed,
                out _, out _);
        }

        /// <summary>
        /// Evaluates physical foot-to-ground sliding contact, also reporting normalized contact firmness
        /// (<paramref name="contactWeight01"/>) and sole flatness (<paramref name="soleFlatness01"/>:
        /// 1 = flat planted sole, 0 = pitched heel-dig / toe-edge) so scuff width and opacity reflect
        /// authentic human foot contact.
        /// </summary>
        public static bool EvaluateFootSkidContact(
            Vector3 footPos,
            bool hasToe,
            Vector3 toePos,
            float groundY,
            float maxContactHeight,
            Vector3 prevContactPos,
            bool hadPrev,
            float minSpeed,
            float dt,
            out Vector3 contactGroundPos,
            out Vector3 slideDir,
            out float slideSpeed,
            out float contactWeight01,
            out float soleFlatness01)
        {
            float lowestY = hasToe ? Mathf.Min(footPos.y, toePos.y) : footPos.y;
            float cx = hasToe ? (footPos.x + toePos.x) * 0.5f : footPos.x;
            float cz = hasToe ? (footPos.z + toePos.z) * 0.5f : footPos.z;
            contactGroundPos = new Vector3(cx, groundY, cz);
            slideDir = Vector3.zero;
            slideSpeed = 0f;
            contactWeight01 = 0f;
            soleFlatness01 = 0.85f;

            float safeMaxH = Mathf.Max(0.05f, maxContactHeight);
            float contactHeight = Mathf.Max(0f, lowestY - groundY);
            bool touchingGround = contactHeight <= safeMaxH;
            if (!touchingGround || !hadPrev || dt <= 1e-5f)
            {
                return false;
            }

            Vector3 horizDelta = contactGroundPos - prevContactPos;
            horizDelta.y = 0f;
            float dist = horizDelta.magnitude;
            // Teleport guard
            if (dist > 3.0f) return false;

            slideSpeed = dist / dt;
            if (slideSpeed < minSpeed)
            {
                return false;
            }

            slideDir = horizDelta / dist;
            contactWeight01 = 1f - Smoothstep(0.025f, safeMaxH, contactHeight);
            soleFlatness01 = hasToe
                ? (1f - Smoothstep(0.02f, 0.14f, Mathf.Abs(footPos.y - toePos.y)))
                : 0.85f;
            return true;
        }

        /// <summary>
        /// Evaluates subtle deterministic human shoe slip-stick variation in width, pressure, and lateral
        /// sole shift along a skid trajectory so marks never look like uniform vehicle tire tracks.
        /// </summary>
        public static void EvaluateSoleModulation(
            float stripSeed,
            float distanceMeters,
            out float widthScale,
            out float pressureScale,
            out float lateralOffsetMeters)
        {
            float s = stripSeed * 1.73f;
            float wWave = Mathf.Sin(distanceMeters * 7.4f + s) * 0.55f
                        + Mathf.Cos(distanceMeters * 16.5f - s * 1.4f) * 0.45f;
            float pWave = Mathf.Sin(distanceMeters * 9.8f - s * 0.8f) * 0.52f
                        + Mathf.Sin(distanceMeters * 21.3f + s * 2.1f) * 0.48f;
            float latWave = Mathf.Sin(distanceMeters * 6.2f + s * 1.15f) * 0.65f
                          + Mathf.Cos(distanceMeters * 13.7f - s * 0.6f) * 0.35f;

            widthScale = Mathf.Lerp(0.80f, 1.14f, wWave * 0.5f + 0.5f);
            pressureScale = Mathf.Lerp(0.60f, 1.08f, pWave * 0.5f + 0.5f);
            lateralOffsetMeters = latWave * 0.007f;
        }

        /// <summary>
        /// Samples both feet post-IK during LateUpdate, extends ground-conforming skid ribbons along
        /// each actively sliding foot's true floor trajectory, and renders all active/fading skid marks.
        /// </summary>
        public void StepAndRender(
            CharacterLocomotionState state,
            CharacterRigController rig,
            Transform rootTransform,
            float groundY,
            float dt,
            Camera activeCamera = null)
        {
            EnsureInitialized();
            if (dt <= 1e-6f) return;

            bool skidEligible = enableSkidMark && IsGroundedPerfectSkidState(state);

            Transform leftFoot = null;
            Transform leftToe = null;
            Transform rightFoot = null;
            Transform rightToe = null;
            if (rig != null)
            {
                rig.TryGetBone("LeftFoot", out leftFoot);
                rig.TryGetBone("LeftToeBase", out leftToe);
                rig.TryGetBone("RightFoot", out rightFoot);
                rig.TryGetBone("RightToeBase", out rightToe);
            }

            if (skidEligible && leftFoot != null && rightFoot != null)
            {
                StepFeetTracking(
                    leftFoot.position, leftToe != null, leftToe != null ? leftToe.position : Vector3.zero,
                    rightFoot.position, rightToe != null, rightToe != null ? rightToe.position : Vector3.zero,
                    groundY,
                    rootTransform,
                    dt);
            }
            else
            {
                SealFootTracker(ref leftTracker, leftFoot, leftToe, groundY);
                SealFootTracker(ref rightTracker, rightFoot, rightToe, groundY);
            }

            StepAndDrawStrips(dt, activeCamera);
        }

        /// <summary>
        /// Direct foot-position entry point for deterministic EditMode unit testing without requiring a full rig hierarchy.
        /// </summary>
        public void StepDirectFootPositions(
            bool skidEligible,
            Vector3 leftFootPos,
            Vector3 rightFootPos,
            float groundY,
            float dt,
            Camera activeCamera = null)
        {
            EnsureInitialized();
            if (dt <= 1e-6f) return;

            if (enableSkidMark && skidEligible)
            {
                StepFeetTracking(
                    leftFootPos, false, Vector3.zero,
                    rightFootPos, false, Vector3.zero,
                    groundY,
                    rootTransform: null,
                    dt);
            }
            else
            {
                if (leftTracker.ActiveStrip != null)
                {
                    SealStrip(leftTracker.ActiveStrip);
                    leftTracker.ActiveStrip = null;
                }
                leftTracker.PrevContactPos = new Vector3(leftFootPos.x, groundY, leftFootPos.z);
                leftTracker.Primed = true;
                leftTracker.ActiveSlideDuration = 0f;

                if (rightTracker.ActiveStrip != null)
                {
                    SealStrip(rightTracker.ActiveStrip);
                    rightTracker.ActiveStrip = null;
                }
                rightTracker.PrevContactPos = new Vector3(rightFootPos.x, groundY, rightFootPos.z);
                rightTracker.Primed = true;
                rightTracker.ActiveSlideDuration = 0f;
            }

            StepAndDrawStrips(dt, activeCamera);
        }

        /// <summary>
        /// Inspects the most recently created live skid mark (used for unit-test verification of path,
        /// force-scaled width, and ground conformity).
        /// </summary>
        public bool TryGetLatestMarkInfo(
            out Vector3 startPos,
            out Vector3 endPos,
            out float maxWidth,
            out float maxElevationAboveFloor,
            out bool isRecording)
        {
            startPos = Vector3.zero;
            endPos = Vector3.zero;
            maxWidth = 0f;
            maxElevationAboveFloor = 0f;
            isRecording = false;
            if (stripPool == null) return false;

            MarkStrip newest = null;
            for (int i = 0; i < stripPool.Length; i++)
            {
                MarkStrip s = stripPool[i];
                if (!s.Alive || s.PointCount < 2) continue;
                if (newest == null || s.Seed > newest.Seed) newest = s;
            }

            if (newest == null) return false;
            startPos = newest.Points[0].Position;
            endPos = newest.Points[newest.PointCount - 1].Position;
            maxWidth = newest.MaxWidth;
            maxElevationAboveFloor = newest.MaxElevationAboveFloor;
            isRecording = newest.Recording;
            return true;
        }

        /// <summary>
        /// Inspects width and pressure variation across interior points of the latest live scuff strip
        /// (used by tests to verify non-uniform human-shoe width and opacity modulation).
        /// </summary>
        public bool TryGetLatestMarkProfile(
            out float minInteriorWidth,
            out float maxInteriorWidth,
            out float minInteriorPressure,
            out float maxInteriorPressure,
            out int pointCount)
        {
            minInteriorWidth = 0f;
            maxInteriorWidth = 0f;
            minInteriorPressure = 0f;
            maxInteriorPressure = 0f;
            pointCount = 0;
            if (stripPool == null) return false;

            MarkStrip newest = null;
            for (int i = 0; i < stripPool.Length; i++)
            {
                MarkStrip s = stripPool[i];
                if (!s.Alive || s.PointCount < 2) continue;
                if (newest == null || s.Seed > newest.Seed) newest = s;
            }

            if (newest == null) return false;
            pointCount = newest.PointCount;
            int startIdx = newest.PointCount > 2 ? 1 : 0;
            int endIdx = (!newest.Recording && newest.PointCount > 3) ? newest.PointCount - 2 : newest.PointCount - 1;
            minInteriorWidth = float.PositiveInfinity;
            maxInteriorWidth = 0f;
            minInteriorPressure = float.PositiveInfinity;
            maxInteriorPressure = 0f;
            for (int i = startIdx; i <= endIdx; i++)
            {
                float w = newest.Points[i].HalfWidth * 2f;
                float p = newest.Points[i].Pressure;
                if (w < minInteriorWidth) minInteriorWidth = w;
                if (w > maxInteriorWidth) maxInteriorWidth = w;
                if (p < minInteriorPressure) minInteriorPressure = p;
                if (p > maxInteriorPressure) maxInteriorPressure = p;
            }
            if (float.IsPositiveInfinity(minInteriorWidth)) minInteriorWidth = 0f;
            if (float.IsPositiveInfinity(minInteriorPressure)) minInteriorPressure = 0f;
            return true;
        }

        public void ClearAll()
        {
            if (stripPool != null)
            {
                for (int i = 0; i < stripPool.Length; i++)
                {
                    stripPool[i].Alive = false;
                    stripPool[i].Recording = false;
                    stripPool[i].PointCount = 0;
                    stripPool[i].MeshDirty = false;
                }
            }
            leftTracker = default;
            rightTracker = default;
        }

        private void StepFeetTracking(
            Vector3 leftFootPos, bool hasLeftToe, Vector3 leftToePos,
            Vector3 rightFootPos, bool hasRightToe, Vector3 rightToePos,
            float groundY,
            Transform rootTransform,
            float dt)
        {
            bool leftSliding = EvaluateFootSkidContact(
                leftFootPos, hasLeftToe, leftToePos, groundY, footContactMaxHeight,
                leftTracker.PrevContactPos, leftTracker.Primed, minSlideSpeed, dt,
                out Vector3 leftContact, out Vector3 leftSlideDir, out float leftSlideSpd,
                out float leftContactW, out float leftSoleFlat);

            bool rightSliding = EvaluateFootSkidContact(
                rightFootPos, hasRightToe, rightToePos, groundY, footContactMaxHeight,
                rightTracker.PrevContactPos, rightTracker.Primed, minSlideSpeed, dt,
                out Vector3 rightContact, out Vector3 rightSlideDir, out float rightSlideSpd,
                out float rightContactW, out float rightSoleFlat);

            ProcessSingleFoot(ref leftTracker, leftSliding, leftContact, leftSlideDir, leftSlideSpd, leftContactW, leftSoleFlat, groundY, rootTransform, isLeft: true, dt);
            ProcessSingleFoot(ref rightTracker, rightSliding, rightContact, rightSlideDir, rightSlideSpd, rightContactW, rightSoleFlat, groundY, rootTransform, isLeft: false, dt);
        }

        private void ProcessSingleFoot(
            ref FootSlideTracker tracker,
            bool sliding,
            Vector3 contactXZ,
            Vector3 slideDir,
            float slideSpeed,
            float contactWeight01,
            float soleFlatness01,
            float fallbackGroundY,
            Transform rootTransform,
            bool isLeft,
            float dt)
        {
            if (sliding)
            {
                tracker.ActiveSlideDuration += dt;

                // Human foot friction force combines slide speed, real ground contact depth, and brief brace ramp
                float speed01 = Mathf.Clamp01((slideSpeed - minSlideSpeed) / 8.5f);
                float dur01 = Mathf.Clamp01(tracker.ActiveSlideDuration / 0.14f);
                float force01 = Mathf.Clamp01(speed01 * 0.55f + dur01 * 0.20f + contactWeight01 * 0.32f);

                SampleGroundSurface(contactXZ.x, contactXZ.z, fallbackGroundY, rootTransform, out Vector3 surfPos, out Vector3 surfNormal, out float rawFloorY);
                Vector3 fwdOnSurface = Vector3.ProjectOnPlane(slideDir, surfNormal);
                if (fwdOnSurface.sqrMagnitude < 1e-5f) fwdOnSurface = slideDir;
                fwdOnSurface.Normalize();
                Vector3 sideOnSurface = Vector3.Cross(surfNormal, fwdOnSurface);
                if (sideOnSurface.sqrMagnitude < 1e-5f) sideOnSurface = Vector3.right;
                else sideOnSurface.Normalize();

                float soleShapeScale = Mathf.Lerp(0.74f, 1.0f, soleFlatness01);

                if (tracker.ActiveStrip == null)
                {
                    MarkStrip strip = AcquireStrip();
                    totalMarksCreated++;
                    if (isLeft) leftMarksCreated++;
                    else rightMarksCreated++;

                    strip.Alive = true;
                    strip.Recording = true;
                    strip.IsLeftFoot = isLeft;
                    strip.SealedAge = 0f;
                    strip.HoldDuration = holdDuration;
                    strip.FadeDuration = fadeDuration;
                    strip.Seed = totalMarksCreated;
                    strip.MaxWidth = 0f;
                    strip.MaxElevationAboveFloor = Mathf.Max(0f, surfPos.y - rawFloorY);
                    strip.PointCount = 0;

                    // Point 0: soft feathered touchdown entry at previous contact position
                    SampleGroundSurface(tracker.PrevContactPos.x, tracker.PrevContactPos.z, fallbackGroundY, rootTransform, out Vector3 startSurfPos, out Vector3 startNormal, out float startFloorY);
                    float firstDist = Vector3.Distance(startSurfPos, surfPos);
                    EvaluateSoleModulation(strip.Seed, firstDist, out float widthMod, out float pressureMod, out float latOff);
                    float width = Mathf.Clamp(Mathf.Lerp(minMarkWidth, maxMarkWidth, force01) * soleShapeScale * widthMod, minMarkWidth * 0.65f, maxMarkWidth * 1.12f);
                    float halfWidth = width * 0.5f;
                    float entryRamp = Smoothstep(0.0f, 0.16f, firstDist);
                    float pressure = Mathf.Clamp01(Mathf.Lerp(0.32f, 0.92f, force01) * pressureMod * Mathf.Lerp(0.45f, 1.0f, entryRamp));

                    strip.MaxWidth = width;
                    strip.Points[0] = new TrackPoint
                    {
                        Position = startSurfPos,
                        Normal = startNormal,
                        Forward = fwdOnSurface,
                        Distance = 0f,
                        HalfWidth = halfWidth * 0.38f,
                        Pressure = 0.0f,
                    };
                    strip.MaxElevationAboveFloor = Mathf.Max(strip.MaxElevationAboveFloor, Mathf.Max(0f, startSurfPos.y - startFloorY));

                    // Point 1: live sliding contact head with subtle organic sole offset
                    Vector3 headPos = surfPos + sideOnSurface * latOff;
                    strip.Points[1] = new TrackPoint
                    {
                        Position = headPos,
                        Normal = surfNormal,
                        Forward = fwdOnSurface,
                        Distance = firstDist,
                        HalfWidth = halfWidth,
                        Pressure = pressure,
                    };
                    strip.PointCount = 2;
                    strip.MeshDirty = true;
                    tracker.ActiveStrip = strip;
                }
                else
                {
                    MarkStrip strip = tracker.ActiveStrip;
                    int lastIdx = strip.PointCount - 1;
                    int prevIdx = Mathf.Max(0, lastIdx - 1);
                    float distFromAnchor = Vector3.Distance(strip.Points[prevIdx].Position, surfPos);
                    float sampleDist = strip.Points[prevIdx].Distance + distFromAnchor;

                    EvaluateSoleModulation(strip.Seed, sampleDist, out float widthMod, out float pressureMod, out float latOff);
                    float width = Mathf.Clamp(Mathf.Lerp(minMarkWidth, maxMarkWidth, force01) * soleShapeScale * widthMod, minMarkWidth * 0.65f, maxMarkWidth * 1.12f);
                    float halfWidth = width * 0.5f;
                    float entryRamp = Smoothstep(0.0f, 0.16f, sampleDist);
                    float pressure = Mathf.Clamp01(Mathf.Lerp(0.32f, 0.92f, force01) * pressureMod * Mathf.Lerp(0.45f, 1.0f, entryRamp));
                    Vector3 modulatedPos = surfPos + sideOnSurface * latOff;

                    if (distFromAnchor >= minVertexSpacing && strip.PointCount < MaxPointsPerStrip - 1)
                    {
                        // Commit previous head vertex permanently and advance a fresh leading contact vertex
                        float newDist = strip.Points[lastIdx].Distance + Vector3.Distance(strip.Points[lastIdx].Position, modulatedPos);
                        strip.Points[strip.PointCount] = new TrackPoint
                        {
                            Position = modulatedPos,
                            Normal = surfNormal,
                            Forward = fwdOnSurface,
                            Distance = newDist,
                            HalfWidth = halfWidth,
                            Pressure = pressure,
                        };
                        strip.PointCount++;
                    }
                    else
                    {
                        // Smoothly stretch the active leading vertex directly under the moving sole
                        strip.Points[lastIdx] = new TrackPoint
                        {
                            Position = modulatedPos,
                            Normal = surfNormal,
                            Forward = fwdOnSurface,
                            Distance = sampleDist,
                            HalfWidth = halfWidth,
                            Pressure = pressure,
                        };
                    }

                    if (width > strip.MaxWidth) strip.MaxWidth = width;
                    float elev = Mathf.Max(0f, surfPos.y - rawFloorY);
                    if (elev > strip.MaxElevationAboveFloor) strip.MaxElevationAboveFloor = elev;
                    strip.MeshDirty = true;
                }
            }
            else
            {
                if (tracker.ActiveStrip != null)
                {
                    SealStrip(tracker.ActiveStrip);
                    tracker.ActiveStrip = null;
                }
                tracker.ActiveSlideDuration = 0f;
            }

            tracker.PrevContactPos = contactXZ;
            tracker.Primed = true;
        }

        private void SealFootTracker(ref FootSlideTracker tracker, Transform foot, Transform toe, float groundY)
        {
            if (tracker.ActiveStrip != null)
            {
                SealStrip(tracker.ActiveStrip);
                tracker.ActiveStrip = null;
            }

            if (foot != null)
            {
                Vector3 fp = foot.position;
                Vector3 tp = toe != null ? toe.position : fp;
                tracker.PrevContactPos = new Vector3((fp.x + tp.x) * 0.5f, groundY, (fp.z + tp.z) * 0.5f);
                tracker.Primed = true;
            }
            else
            {
                tracker.Primed = false;
            }
            tracker.ActiveSlideDuration = 0f;
        }

        private static void SealStrip(MarkStrip strip)
        {
            if (strip == null || !strip.Recording) return;
            strip.Recording = false;
            strip.SealedAge = 0f;

            if (strip.PointCount < 2)
            {
                strip.Alive = false;
                return;
            }

            // Append a soft feathered release tail so the scuff lifts off like a human shoe rather than a blunt cutoff
            TrackPoint tail = strip.Points[strip.PointCount - 1];
            Vector3 capPos = tail.Position + tail.Forward * 0.11f;
            if (strip.PointCount < MaxPointsPerStrip)
            {
                strip.Points[strip.PointCount] = new TrackPoint
                {
                    Position = capPos,
                    Normal = tail.Normal,
                    Forward = tail.Forward,
                    Distance = tail.Distance + 0.11f,
                    HalfWidth = tail.HalfWidth * 0.36f,
                    Pressure = 0.0f,
                };
                strip.PointCount++;
            }
            else
            {
                strip.Points[strip.PointCount - 1].Pressure = 0.0f;
                strip.Points[strip.PointCount - 1].HalfWidth *= 0.36f;
            }
            strip.MeshDirty = true;
        }

        private void StepAndDrawStrips(float dt, Camera activeCamera)
        {
            if (stripPool == null) return;

            float envLight = 1f;
            if (sceneLighting == null) sceneLighting = StylizedSceneLighting.Active;
            if (sceneLighting != null)
            {
                StylizedLightingSample s = sceneLighting.CurrentSample;
                envLight = Mathf.Clamp01(0.45f + s.Day * 0.55f);
            }

            Color litCore = coreColor * envLight;
            litCore.a = coreColor.a;
            Color litEdge = edgeColor * envLight;
            litEdge.a = edgeColor.a;

            bool canDraw = activeMat != null && activeCamera != null;

            for (int i = 0; i < stripPool.Length; i++)
            {
                MarkStrip strip = stripPool[i];
                if (!strip.Alive || strip.PointCount < 2) continue;

                float fade = 1f;
                if (!strip.Recording)
                {
                    strip.SealedAge += dt;
                    float totalLife = Mathf.Max(0.05f, strip.HoldDuration) + Mathf.Max(0.05f, strip.FadeDuration);
                    if (strip.SealedAge >= totalLife)
                    {
                        strip.Alive = false;
                        continue;
                    }
                    if (strip.SealedAge > strip.HoldDuration)
                    {
                        float u = Mathf.Clamp01((strip.SealedAge - strip.HoldDuration) / Mathf.Max(0.05f, strip.FadeDuration));
                        fade = 1f - Smoothstep(0f, 1f, u);
                    }
                }

                if (strip.MeshDirty)
                {
                    RebuildStripMesh(strip);
                    strip.MeshDirty = false;
                }

                if (!canDraw) continue;

                strip.Mpb.SetColor(CoreColorId, litCore);
                strip.Mpb.SetColor(EdgeColorId, litEdge);
                strip.Mpb.SetFloat(OpacityId, peakOpacity);
                strip.Mpb.SetFloat(FadeId, fade);
                strip.Mpb.SetFloat(SeedId, strip.Seed);

                Graphics.DrawMesh(
                    strip.Mesh,
                    Matrix4x4.identity,
                    activeMat,
                    gameObject.layer,
                    activeCamera,
                    0,
                    strip.Mpb,
                    ShadowCastingMode.Off,
                    receiveShadows: false,
                    probeAnchor: null,
                    lightProbeUsage: LightProbeUsage.Off);
            }
        }

        private static void RebuildStripMesh(MarkStrip strip)
        {
            int count = strip.PointCount;
            Vector3[] verts = strip.Vertices;
            Vector2[] uvs = strip.Uvs;
            Color[] colors = strip.Colors;
            int[] tris = strip.Triangles;

            float seedNorm = (strip.Seed * 0.37f) % 1.0f;

            for (int i = 0; i < count; i++)
            {
                TrackPoint pt = strip.Points[i];
                Vector3 tangent;
                if (i == 0)
                {
                    tangent = strip.Points[1].Position - pt.Position;
                }
                else if (i == count - 1)
                {
                    tangent = pt.Position - strip.Points[i - 1].Position;
                }
                else
                {
                    tangent = strip.Points[i + 1].Position - strip.Points[i - 1].Position;
                }

                tangent = Vector3.ProjectOnPlane(tangent, pt.Normal);
                if (tangent.sqrMagnitude < 1e-6f) tangent = pt.Forward;
                tangent.Normalize();

                Vector3 side = Vector3.Cross(pt.Normal, tangent);
                if (side.sqrMagnitude < 1e-6f) side = Vector3.right;
                else side.Normalize();

                Vector3 offset = side * pt.HalfWidth;
                int vIdx = i * 2;
                verts[vIdx] = pt.Position - offset;
                verts[vIdx + 1] = pt.Position + offset;

                uvs[vIdx] = new Vector2(pt.Distance, 0f);
                uvs[vIdx + 1] = new Vector2(pt.Distance, 1f);

                Color c = new(pt.Pressure, 1f, seedNorm, 1f);
                colors[vIdx] = c;
                colors[vIdx + 1] = c;
            }

            // Collapse unused trailing vertices safely to the last valid vertex so triangle count can remain zero-GC
            Vector3 lastVert = verts[(count - 1) * 2];
            for (int i = count; i < MaxPointsPerStrip; i++)
            {
                int vIdx = i * 2;
                verts[vIdx] = lastVert;
                verts[vIdx + 1] = lastVert;
                colors[vIdx] = Color.clear;
                colors[vIdx + 1] = Color.clear;
            }

            int triCount = (count - 1) * 6;
            for (int i = 0; i < count - 1; i++)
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
            for (int t = triCount; t < MaxIndicesPerStrip; t++)
            {
                tris[t] = 0;
            }

            strip.Mesh.vertices = verts;
            strip.Mesh.uv = uvs;
            strip.Mesh.colors = colors;
            strip.Mesh.triangles = tris;
            strip.Mesh.bounds = new Bounds(strip.Points[count / 2].Position, Vector3.one * 30f);
        }

        private void SampleGroundSurface(
            float x,
            float z,
            float fallbackGroundY,
            Transform ignoreRoot,
            out Vector3 surfacePos,
            out Vector3 surfaceNormal,
            out float rawFloorY)
        {
            rawFloorY = fallbackGroundY;
            surfaceNormal = Vector3.up;

            Vector3 rayOrigin = new(x, fallbackGroundY + 0.65f, z);
            int hits = Physics.RaycastNonAlloc(rayOrigin, Vector3.down, surfaceHits, 1.85f, groundLayers, QueryTriggerInteraction.Ignore);
            float bestDist = float.PositiveInfinity;
            for (int i = 0; i < hits; i++)
            {
                RaycastHit h = surfaceHits[i];
                if (h.collider == null || h.normal.y < 0.55f) continue;
                if (ignoreRoot != null && (h.collider.transform == ignoreRoot || h.collider.transform.IsChildOf(ignoreRoot))) continue;
                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    rawFloorY = h.point.y;
                    surfaceNormal = h.normal.normalized;
                }
            }

            surfacePos = new Vector3(x, rawFloorY, z) + surfaceNormal * surfaceOffset;
        }

        private MarkStrip AcquireStrip()
        {
            MarkStrip oldest = stripPool[0];
            for (int i = 0; i < stripPool.Length; i++)
            {
                MarkStrip s = stripPool[i];
                if (!s.Alive) return s;
                if (!s.Recording && (oldest.Recording || s.SealedAge > oldest.SealedAge))
                {
                    oldest = s;
                }
            }
            if (oldest.Recording)
            {
                if (leftTracker.ActiveStrip == oldest) leftTracker.ActiveStrip = null;
                if (rightTracker.ActiveStrip == oldest) rightTracker.ActiveStrip = null;
            }
            return oldest;
        }

        private static MarkStrip CreateMarkStrip(int index)
        {
            Vector3[] verts = new Vector3[MaxVertsPerStrip];
            Vector2[] uvs = new Vector2[MaxVertsPerStrip];
            Color[] colors = new Color[MaxVertsPerStrip];
            int[] tris = new int[MaxIndicesPerStrip];

            Mesh mesh = new() { name = $"FootSkidMark_{index}" };
            mesh.MarkDynamic();
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.colors = colors;
            mesh.triangles = tris;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 30f);

            return new MarkStrip
            {
                Vertices = verts,
                Uvs = uvs,
                Colors = colors,
                Triangles = tris,
                Mesh = mesh,
                Mpb = new MaterialPropertyBlock(),
            };
        }

        private void EnsureMaterial()
        {
            if (skidMaterialOverride != null)
            {
                activeMat = skidMaterialOverride;
                return;
            }
            if (ownedMat != null)
            {
                activeMat = ownedMat;
                return;
            }

            Shader sh = Shader.Find("Stylized/Ground Skid Mark");
            if (sh != null)
            {
                ownedMat = new Material(sh) { name = "Runtime_StylizedGroundSkidMark" };
                activeMat = ownedMat;
            }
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
    }
}
