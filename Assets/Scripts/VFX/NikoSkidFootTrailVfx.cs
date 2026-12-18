using Niko.Character;
using Niko.Locomotion;
using Stylized.Lighting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stylized.Vfx
{
    /// <summary>
    /// Grounded Perfect Dash skid mark renderer: paints dark, thick, ground-conforming friction
    /// streaks directly onto the surface wherever Niko's contacting foot(s) slide during a grounded
    /// Perfect Dash skid.
    ///
    /// - NOT a smoke or dust particle emitter: builds continuous world-space ribbon meshes hugging
    ///   the ground surface along each sliding foot's true trajectory.
    /// - Width and dark scrape intensity scale with slide speed and sustained skid force.
    /// - Marks remain on the ground after Niko moves away, then gradually dissolve/fade cleanly.
    /// - Strictly gated to grounded Perfect Skids with actual foot-to-ground contact and sliding speed;
    ///   never activates during ordinary locomotion or aerial dodges.
    /// - Zero per-frame heap allocations; all strip meshes and vertex buffers are pre-allocated.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(218)]
    [AddComponentMenu("Niko/Ground Skid Mark VFX")]
    public sealed class NikoSkidFootTrailVfx : MonoBehaviour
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
        [Range(0.06f, 0.24f)]
        [Tooltip("Minimum dark streak width (meters) for light/entry contact.")]
        [SerializeField] private float minMarkWidth = 0.13f;

        [Range(0.14f, 0.42f)]
        [Tooltip("Maximum dark streak width (meters) under peak skid speed and force.")]
        [SerializeField] private float maxMarkWidth = 0.27f;

        [Range(0.04f, 0.22f)]
        [Tooltip("Minimum world distance (meters) between committed trajectory vertices along the sliding foot path.")]
        [SerializeField] private float minVertexSpacing = 0.08f;

        [Tooltip("Deep dark charcoal/ink core color of the ground friction scrape.")]
        [SerializeField] private Color coreColor = new(0.055f, 0.062f, 0.085f, 0.92f);

        [Tooltip("Slightly softer dark slate edge color framing the thick friction streak.")]
        [SerializeField] private Color edgeColor = new(0.155f, 0.168f, 0.205f, 0.72f);

        [Range(0.20f, 1.0f)]
        [SerializeField] private float peakOpacity = 0.90f;

        [Range(0.30f, 4.0f)]
        [Tooltip("Seconds a finished skid mark stays solidly visible on the ground after Niko moves away.")]
        [SerializeField] private float holdDuration = 1.65f;

        [Range(0.30f, 3.5f)]
        [Tooltip("Seconds over which a skid mark gradually fades out after its hold period.")]
        [SerializeField] private float fadeDuration = 1.15f;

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
        public static bool IsGroundedPerfectSkidState(NikoLocoState state)
        {
            if (state == null) return false;
            if (state.Airborne || state.Falling || state.JumpAirborne) return false;
            return state.Dodging &&
                   state.DodgeIsPerfect &&
                   state.DodgeMode == NikoDodgeMode.PerfectSkid;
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
            float lowestY = hasToe ? Mathf.Min(footPos.y, toePos.y) : footPos.y;
            float cx = hasToe ? (footPos.x + toePos.x) * 0.5f : footPos.x;
            float cz = hasToe ? (footPos.z + toePos.z) * 0.5f : footPos.z;
            contactGroundPos = new Vector3(cx, groundY, cz);
            slideDir = Vector3.zero;
            slideSpeed = 0f;

            bool touchingGround = (lowestY - groundY) <= Mathf.Max(0.05f, maxContactHeight);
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
            return true;
        }

        /// <summary>
        /// Samples both feet post-IK during LateUpdate, extends ground-conforming skid ribbons along
        /// each actively sliding foot's true floor trajectory, and renders all active/fading skid marks.
        /// </summary>
        public void StepAndRender(
            NikoLocoState state,
            NikoRigController rig,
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
                out Vector3 leftContact, out Vector3 leftSlideDir, out float leftSlideSpd);

            bool rightSliding = EvaluateFootSkidContact(
                rightFootPos, hasRightToe, rightToePos, groundY, footContactMaxHeight,
                rightTracker.PrevContactPos, rightTracker.Primed, minSlideSpeed, dt,
                out Vector3 rightContact, out Vector3 rightSlideDir, out float rightSlideSpd);

            ProcessSingleFoot(ref leftTracker, leftSliding, leftContact, leftSlideDir, leftSlideSpd, groundY, rootTransform, isLeft: true, dt);
            ProcessSingleFoot(ref rightTracker, rightSliding, rightContact, rightSlideDir, rightSlideSpd, groundY, rootTransform, isLeft: false, dt);
        }

        private void ProcessSingleFoot(
            ref FootSlideTracker tracker,
            bool sliding,
            Vector3 contactXZ,
            Vector3 slideDir,
            float slideSpeed,
            float fallbackGroundY,
            Transform rootTransform,
            bool isLeft,
            float dt)
        {
            if (sliding)
            {
                tracker.ActiveSlideDuration += dt;

                // Force factor combines instantaneous slide speed + brief contact pressure ramp
                float speed01 = Mathf.Clamp01((slideSpeed - minSlideSpeed) / 8.5f);
                float dur01 = Mathf.Clamp01(tracker.ActiveSlideDuration / 0.12f);
                float force01 = Mathf.Clamp01(speed01 * 0.78f + dur01 * 0.34f);

                float width = Mathf.Lerp(minMarkWidth, maxMarkWidth, force01);
                float halfWidth = width * 0.5f;
                float pressure = Mathf.Lerp(0.55f, 1.0f, force01);

                SampleGroundSurface(contactXZ.x, contactXZ.z, fallbackGroundY, rootTransform, out Vector3 surfPos, out Vector3 surfNormal, out float rawFloorY);
                Vector3 fwdOnSurface = Vector3.ProjectOnPlane(slideDir, surfNormal);
                if (fwdOnSurface.sqrMagnitude < 1e-5f) fwdOnSurface = slideDir;
                fwdOnSurface.Normalize();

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
                    strip.MaxWidth = width;
                    strip.MaxElevationAboveFloor = Mathf.Max(0f, surfPos.y - rawFloorY);
                    strip.PointCount = 0;

                    // Point 0: clean tapered touchdown entry at previous contact position
                    SampleGroundSurface(tracker.PrevContactPos.x, tracker.PrevContactPos.z, fallbackGroundY, rootTransform, out Vector3 startSurfPos, out Vector3 startNormal, out float startFloorY);
                    strip.Points[0] = new TrackPoint
                    {
                        Position = startSurfPos,
                        Normal = startNormal,
                        Forward = fwdOnSurface,
                        Distance = 0f,
                        HalfWidth = halfWidth * 0.42f,
                        Pressure = 0.0f,
                    };
                    strip.MaxElevationAboveFloor = Mathf.Max(strip.MaxElevationAboveFloor, Mathf.Max(0f, startSurfPos.y - startFloorY));

                    // Point 1: live sliding contact head
                    float firstDist = Vector3.Distance(startSurfPos, surfPos);
                    strip.Points[1] = new TrackPoint
                    {
                        Position = surfPos,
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

                    if (distFromAnchor >= minVertexSpacing && strip.PointCount < MaxPointsPerStrip - 1)
                    {
                        // Lock previous head vertex and advance a fresh leading contact vertex
                        strip.Points[lastIdx].Pressure = Mathf.Max(strip.Points[lastIdx].Pressure, pressure * 0.92f);
                        float newDist = strip.Points[lastIdx].Distance + Vector3.Distance(strip.Points[lastIdx].Position, surfPos);
                        strip.Points[strip.PointCount] = new TrackPoint
                        {
                            Position = surfPos,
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
                        float updatedDist = strip.Points[prevIdx].Distance + distFromAnchor;
                        strip.Points[lastIdx] = new TrackPoint
                        {
                            Position = surfPos,
                            Normal = surfNormal,
                            Forward = fwdOnSurface,
                            Distance = updatedDist,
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

            // Append a clean tapered release tail so the skid mark ends like a lifting sole rather than a hard cutoff
            TrackPoint tail = strip.Points[strip.PointCount - 1];
            Vector3 capPos = tail.Position + tail.Forward * 0.08f;
            if (strip.PointCount < MaxPointsPerStrip)
            {
                strip.Points[strip.PointCount] = new TrackPoint
                {
                    Position = capPos,
                    Normal = tail.Normal,
                    Forward = tail.Forward,
                    Distance = tail.Distance + 0.08f,
                    HalfWidth = tail.HalfWidth * 0.45f,
                    Pressure = 0.0f,
                };
                strip.PointCount++;
            }
            else
            {
                strip.Points[strip.PointCount - 1].Pressure = 0.0f;
                strip.Points[strip.PointCount - 1].HalfWidth *= 0.45f;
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

            Mesh mesh = new() { name = $"NikoGroundSkidMark_{index}" };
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
