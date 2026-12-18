using Niko.Locomotion;
using Stylized.Lighting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stylized.Vfx
{
    /// <summary>
    /// Shared snapshot of environmental wind and decaying Perfect Dodge air displacement used by
    /// <see cref="StylizedWindRibbons"/> and <see cref="PerfectDodgeSmokeBurstModule"/> so wind
    /// formations and explosive smoke disperse coherently from the same physical event.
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
    /// Environmental solid-white curling wind lines (migrated from RigelFrix world-wind.js)
    /// upgraded with a detached jet-wake generator:
    /// - Ambient ribbons drift calmly across the environment on the global wind and NEVER track Niko.
    /// - During fast grounded and aerial Perfect Dashes, new independent environmental wind formations
    ///   emerge along the trajectory Niko just traveled through (like a jet leaving wingtip vortices behind
    ///   its flight path), scale with his speed, curl naturally as they disperse, remain suspended in
    ///   world space after he leaves, and wipe smoothly tail-to-head.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Stylized/Ambient Wind Ribbons")]
    public sealed class StylizedWindRibbons : MonoBehaviour
    {
        private const int Points = 80;
        private const int VertexCount = (Points + 1) * 2;
        private const int MaxJetWakeSlots = 8;
        private const int WakePathCapacity = 32;

        private static readonly int HeadId = Shader.PropertyToID("_Head");
        private static readonly int TailId = Shader.PropertyToID("_Tail");
        private static readonly int WidthId = Shader.PropertyToID("_Width");
        private static readonly int DriftId = Shader.PropertyToID("_Drift");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        private static readonly int TintColorId = Shader.PropertyToID("_TintColor");

        private struct WakePathSample
        {
            public Vector3 Position;
            public Vector3 Velocity;
            public float Speed;
            public float FloorY;
            public bool Airborne;
        }

        private sealed class RibbonSlot
        {
            public Mesh Mesh;
            public Vector3[] CurvePoints;
            public Vector3[] Vertices;
            public Vector3[] NextVertices;
            public MaterialPropertyBlock Mpb;
            public float Age;
            public float Life = 2.8f;
            public float FloorClampY;
            public float WidthScale = 1f;
            public float OpacityScale = 1f;
            public float DispersionCurl;
            public float CurlPhase;
            public float CurlSign = 1f;
            public Vector3 ResidualDriftVel;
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

        [Header("Perfect Dash Jet-Wake Formations")]
        [SerializeField] private bool enableJetWake = true;
        [Range(1.5f, 6.0f)] [Tooltip("Minimum world travel speed (m/s) during a Perfect Dash to carve environmental wake wind lines.")]
        [SerializeField] private float minWakeSpeed = 2.4f;
        [Range(0.6f, 3.0f)] [Tooltip("Distance traveled (meters) along a Perfect Dash path between new environmental wake wind formations.")]
        [SerializeField] private float wakeEmitSpacing = 1.35f;
        [Range(0.6f, 2.4f)] [Tooltip("Base duration (seconds) a jet-wake wind line stays suspended in the environment before wiping out.")]
        [SerializeField] private float wakeLifetime = 1.35f;
        [Range(0.0f, 1.5f)] [Tooltip("Gentle dispersion curl speed (m/s) bending wake lines naturally as the disturbed air settles.")]
        [SerializeField] private float wakeDispersionCurl = 0.55f;
        [Range(0.25f, 1.20f)] [Tooltip("Duration (seconds) of the directional airflow impulse shared with Perfect Dodge smoke dispersion.")]
        [SerializeField] private float dodgeImpulseDuration = 0.68f;
        [Range(2.0f, 14.0f)] [Tooltip("Peak directional gust speed (m/s) shared with Perfect Dodge smoke dispersion.")]
        [SerializeField] private float dodgeImpulseStrength = 7.2f;

        private RibbonSlot[] ribbons;
        private Vector3[] spawnCurvePoints;
        private float[] spawnCurveLift;
        private readonly RaycastHit[] groundHits = new RaycastHit[8];

        private WakePathSample[] wakePath;
        private int wakePathCount;
        private float wakeDistSinceSpawn;
        private float wakeSessionRemainT;
        private bool wakeSessionActive;
        private int wakeSpawnCounter;
        private int totalJetWakesSpawned;

        private Material runtimeMaterial;
        private Camera cachedMainCamera;
        private NikoLocomotionController cachedLocomotion;
        private float spawnWait = 0.6f;

        private Vector3 prevActorPos;
        private Vector3 smoothedActorVel;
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
            wakePath = new WakePathSample[WakePathCapacity];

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
        /// Begins a jet-wake flight-path recording window when Niko triggers a Perfect Dodge / Perfect Dash,
        /// and publishes the directional airflow impulse shared with Perfect Dodge smoke dispersion.
        /// </summary>
        public void NotifyPerfectDodge(Vector3 origin, Vector3 dodgeDir, bool isDirectional, float strengthScale = 1.0f)
        {
            EnsureInitialized();
            Vector3 dir = isDirectional && dodgeDir.sqrMagnitude > 1e-4f
                ? dodgeDir.normalized
                : airflowState.AmbientWindDir;

            airflowState.HasDodgeImpulse = true;
            airflowState.ImpulseOrigin = origin;
            airflowState.ImpulseDirection = dir;
            airflowState.ImpulseIsDirectional = isDirectional && dodgeDir.sqrMagnitude > 1e-4f;
            airflowState.ImpulseAge = 0f;
            airflowState.ImpulseDuration = Mathf.Max(0.25f, dodgeImpulseDuration);
            airflowState.ImpulseStrength = dodgeImpulseStrength * Mathf.Clamp(strengthScale, 0.5f, 1.8f);

            if (!enableRibbons || !enableJetWake) return;

            // Flush any carved tail from a chained dash before beginning the new dash trajectory
            if (wakeSessionActive && wakePathCount >= 2 && wakeDistSinceSpawn >= 0.65f)
            {
                EmitJetWakeFromRecordedPath();
            }

            // Start fresh trajectory recording from the exact launch point so wake wind forms strictly along his path
            wakePathCount = 0;
            wakeDistSinceSpawn = 0f;
            wakeSessionActive = true;
            wakeSessionRemainT = Mathf.Max(wakeSessionRemainT, 0.72f);

            float floorY = origin.y;
            bool airborne = cachedLocomotion != null && cachedLocomotion.State != null && IsAirborneState(cachedLocomotion.State);
            PushWakePathSample(origin, dir * (isDirectional ? 6.5f : 2.5f), isDirectional ? 6.5f : 2.5f, floorY, airborne);
        }

        /// <summary>
        /// Evaluates the shared environmental airflow velocity at <paramref name="worldPos"/>
        /// (ambient wind + decaying Perfect Dodge gust wave + subtle atmospheric swirl).
        /// Used by <see cref="PerfectDodgeSmokeBurstModule"/> so smoke disperses coherently with the wind.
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
        /// Determines whether Niko is currently executing a grounded or aerial Perfect Dash whose
        /// flight path should leave detached jet-wake environmental wind formations behind it.
        /// </summary>
        public static bool IsPerfectDashState(NikoLocoState state, out bool isAirborne)
        {
            isAirborne = false;
            if (state == null) return false;

            isAirborne = IsAirborneState(state);

            if (state.CounterAttacking)
            {
                isAirborne = true;
                return true;
            }

            if (state.Rolling &&
                (state.RollAirCorkscrew || state.RollAirEvade || state.RollBranchedFlip || state.RollPerfectJump || state.RollIsPerfectFollowUp))
            {
                isAirborne = isAirborne || state.RollAirCorkscrew || state.RollAirEvade || state.RollBranchedFlip || state.RollPerfectJump;
                return true;
            }

            if (state.Dodging && state.DodgeIsPerfect && state.DodgeMode != NikoDodgeMode.CenterBlock)
            {
                return true;
            }

            return false;
        }

        private static bool IsAirborneState(NikoLocoState s)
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

            if (cachedMainCamera == null || !cachedMainCamera.isActiveAndEnabled)
            {
                cachedMainCamera = Camera.main;
            }

            StepAndRender(dt, cachedMainCamera);
        }

        /// <summary>
        /// Steps ambient ribbons, records Perfect Dash paths to emit detached jet-wake wind lines,
        /// advances all suspended ribbons cleanly, and renders them.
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

            // 1. Sample Niko's real trajectory during active Perfect Dashes -> carve jet-wake wind behind him
            if (enableRibbons && enableJetWake)
            {
                UpdateJetWakeFromLiveActor(dt);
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

            // 3. Advance & render all live ribbons (each ribbon is 100% independent of Niko once spawned!)
            float opacity = maxOpacity * (0.25f + light * 0.75f);
            float dpiScale = Screen.dpi > 96f ? Mathf.Clamp(Screen.dpi / 96f, 1f, 2f) : 1f;
            float effectiveWidth = widthPixels * dpiScale;
            Vector3 ambientDrift = wind * driftSpeed;

            for (int i = 0; i < ribbons.Length; i++)
            {
                RibbonSlot slot = ribbons[i];
                if (!slot.Live) continue;

                slot.Age += dt;
                float t = slot.Age / Mathf.Max(0.1f, slot.Life);
                if (t >= 1f)
                {
                    slot.Live = false;
                    continue;
                }

                float head = slot.IsJetWake
                    ? EaseOutCubic(Mathf.Min(1f, t / 0.42f))
                    : EaseOutCubic(Mathf.Min(1f, t / 0.62f));
                float tail = slot.IsJetWake
                    ? EaseInCubic(Mathf.Clamp01((t - 0.28f) / 0.72f))
                    : EaseInCubic(Mathf.Clamp01((t - 0.38f) / 0.62f));

                if (slot.IsJetWake)
                {
                    // Detached jet-wake ribbon: stays in the environment where Niko passed,
                    // drifts gently into the ambient wind, and bends/curls naturally as it disperses
                    slot.ResidualDriftVel *= Mathf.Exp(-2.3f * dt);
                    Vector3 baseVel = ambientDrift + slot.ResidualDriftVel;
                    float curlAmp = slot.DispersionCurl * Mathf.Lerp(0.45f, 1.25f, t);

                    Vector3[] pts = slot.CurvePoints;
                    Vector3[] verts = slot.Vertices;
                    Vector3[] nexts = slot.NextVertices;

                    for (int p = 0; p <= Points; p++)
                    {
                        float s = p / (float)Points;
                        // Smooth spatially coherent dispersion bend along the curve (zero kinks, never tracks Niko)
                        float waveArg = s * 4.2f + slot.CurlPhase + slot.Age * 1.65f;
                        float cx = Mathf.Sin(waveArg) * curlAmp * slot.CurlSign;
                        float cz = Mathf.Cos(waveArg * 0.85f) * curlAmp * slot.CurlSign;
                        float cy = Mathf.Sin(waveArg * 0.65f + 0.8f) * (curlAmp * 0.32f);

                        // Subtle downstream stretch so the leading wake elongates naturally as it fades
                        Vector3 stepVel = baseVel * Mathf.Lerp(0.82f, 1.18f, s) + new Vector3(cx, cy, cz);
                        pts[p] += stepVel * dt;
                        if (pts[p].y < slot.FloorClampY)
                        {
                            pts[p].y = slot.FloorClampY;
                        }
                    }

                    for (int p = 0; p <= Points; p++)
                    {
                        Vector3 cur = pts[p];
                        Vector3 nxt = p < Points ? pts[p + 1] : (cur * 2f - pts[p - 1]);
                        verts[p * 2] = cur;
                        verts[p * 2 + 1] = cur;
                        nexts[p * 2] = nxt;
                        nexts[p * 2 + 1] = nxt;
                    }

                    slot.Mesh.vertices = verts;
                    slot.Mesh.SetUVs(1, nexts);

                    if (cam == null || ribbonMaterial == null) continue;

                    float fadeOut = 1f - Smoothstep(0.70f, 1.0f, t);
                    slot.Mpb.SetColor(TintColorId, ribbonTint);
                    slot.Mpb.SetFloat(HeadId, head);
                    slot.Mpb.SetFloat(TailId, tail);
                    slot.Mpb.SetFloat(WidthId, effectiveWidth * slot.WidthScale);
                    slot.Mpb.SetVector(DriftId, Vector4.zero);
                    slot.Mpb.SetFloat(OpacityId, Mathf.Clamp01(opacity * slot.OpacityScale * fadeOut));
                }
                else
                {
                    if (cam == null || ribbonMaterial == null) continue;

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
        /// Directly feeds a Perfect Dash trajectory sample (also used by deterministic EditMode unit tests).
        /// Emits detached jet-wake wind formations strictly along the space just traveled through.
        /// </summary>
        public void RecordPerfectDashSample(Vector3 position, Vector3 velocity, float floorY, bool airborne, bool isPerfectDash, float dt)
        {
            EnsureInitialized();
            if (!enableRibbons || !enableJetWake) return;

            if (wakeSessionRemainT > 0f)
            {
                wakeSessionRemainT = Mathf.Max(0f, wakeSessionRemainT - dt);
            }

            bool recording = isPerfectDash || wakeSessionRemainT > 0f;
            float speed = velocity.magnitude;

            if (!recording)
            {
                // Flush a final wake ribbon if the dash just finished after carving meaningful distance
                if (wakeSessionActive && wakePathCount >= 2 && wakeDistSinceSpawn >= 0.65f)
                {
                    EmitJetWakeFromRecordedPath();
                }
                wakeSessionActive = false;
                wakePathCount = 0;
                wakeDistSinceSpawn = 0f;
                return;
            }

            wakeSessionActive = true;
            if (speed < minWakeSpeed) return;

            float stepDist = 0f;
            if (wakePathCount == 0)
            {
                PushWakePathSample(position, velocity, speed, floorY, airborne);
                return;
            }

            Vector3 prevPt = wakePath[wakePathCount - 1].Position;
            stepDist = Vector3.Distance(prevPt, position);
            if (stepDist > 4.5f)
            {
                // Teleport guard
                wakePathCount = 0;
                wakeDistSinceSpawn = 0f;
                return;
            }

            if (stepDist >= 0.14f)
            {
                PushWakePathSample(position, velocity, speed, floorY, airborne);
                wakeDistSinceSpawn += stepDist;
            }

            // Faster movement produces tighter spacing & stronger, longer wind formations along the carved flight path
            float speed01 = Mathf.Clamp01((speed - minWakeSpeed) / 10.5f);
            float effectiveSpacing = Mathf.Lerp(wakeEmitSpacing * 1.15f, wakeEmitSpacing * 0.72f, speed01);

            if (wakeDistSinceSpawn >= effectiveSpacing && wakePathCount >= 2)
            {
                EmitJetWakeFromRecordedPath();
                wakeDistSinceSpawn = 0f;
            }
        }

        /// <summary>
        /// Returns the current world midpoint of a live jet-wake ribbon (used for unit-test independence verification).
        /// </summary>
        public bool TryGetFirstJetWakeMidpoint(out Vector3 midpoint)
        {
            midpoint = Vector3.zero;
            if (ribbons == null) return false;
            for (int i = 0; i < ribbons.Length; i++)
            {
                if (ribbons[i].Live && ribbons[i].IsJetWake)
                {
                    midpoint = ribbons[i].CurvePoints[Points / 2];
                    return true;
                }
            }
            return false;
        }

        private void UpdateJetWakeFromLiveActor(float dt)
        {
            Transform actorTransform = ResolveActorTransform();
            if (actorTransform == null) return;

            Vector3 pos = actorTransform.position;
            Vector3 rawVel = Vector3.zero;
            if (hasPrevActorPos)
            {
                rawVel = (pos - prevActorPos) / dt;
                if (rawVel.magnitude > 48f)
                {
                    rawVel = Vector3.zero;
                    smoothedActorVel = Vector3.zero;
                    wakePathCount = 0;
                    wakeDistSinceSpawn = 0f;
                    wakeSessionActive = false;
                }
            }
            prevActorPos = pos;
            hasPrevActorPos = true;

            smoothedActorVel = Vector3.Lerp(smoothedActorVel, rawVel, 1f - Mathf.Exp(-18f * dt));

            NikoLocoState state = cachedLocomotion != null ? cachedLocomotion.State : null;
            bool isPerfectDash = IsPerfectDashState(state, out bool isAirborne);
            float floorY = isAirborne ? Mathf.Min(pos.y, SampleGroundHeight(pos.x, pos.z, pos.y)) : pos.y;

            RecordPerfectDashSample(pos, smoothedActorVel, floorY, isAirborne, isPerfectDash, dt);
        }

        private void PushWakePathSample(Vector3 pos, Vector3 vel, float speed, float floorY, bool airborne)
        {
            if (wakePathCount >= WakePathCapacity)
            {
                for (int i = 1; i < WakePathCapacity; i++)
                {
                    wakePath[i - 1] = wakePath[i];
                }
                wakePathCount = WakePathCapacity - 1;
            }

            wakePath[wakePathCount++] = new WakePathSample
            {
                Position = pos,
                Velocity = vel,
                Speed = speed,
                FloorY = floorY,
                Airborne = airborne,
            };
        }

        private void EmitJetWakeFromRecordedPath()
        {
            if (wakePathCount < 2) return;

            // Walk backward along Niko's actual recorded 3D flight path (covering curved aerial arcs cleanly)
            int endIdx = wakePathCount - 1;
            int startIdx = endIdx - 1;
            float recordedArcLen = Vector3.Distance(wakePath[endIdx].Position, wakePath[startIdx].Position);
            int maxWalkBack = Mathf.Max(0, endIdx - 18);
            while (startIdx > maxWalkBack && recordedArcLen < 4.8f)
            {
                recordedArcLen += Vector3.Distance(wakePath[startIdx].Position, wakePath[startIdx - 1].Position);
                startIdx--;
            }

            Vector3 pStart = wakePath[startIdx].Position;
            Vector3 pEnd = wakePath[endIdx].Position;
            Vector3 chord = pEnd - pStart;
            float chordLen = chord.magnitude;
            if (chordLen < 0.25f) return;

            float peakSpeed = 0f;
            bool anyAirborne = false;
            float minFloorY = wakePath[startIdx].FloorY;
            for (int i = startIdx; i <= endIdx; i++)
            {
                if (wakePath[i].Speed > peakSpeed) peakSpeed = wakePath[i].Speed;
                if (wakePath[i].Airborne) anyAirborne = true;
                if (wakePath[i].FloorY < minFloorY) minFloorY = wakePath[i].FloorY;
            }

            Vector3 pathDir = chord / chordLen;
            float speed01 = Mathf.Clamp01((peakSpeed - minWakeSpeed) / 11.0f);

            // Fast aerial / high-speed Perfect Dashes spawn twin flanking wingtip streams; moderate dashes spawn 1 crisp stream
            int streamsToSpawn = (anyAirborne || speed01 >= 0.45f) ? 2 : 1;

            for (int k = 0; k < streamsToSpawn; k++)
            {
                RibbonSlot slot = AcquireJetWakeSlot();
                if (slot == null) break;

                wakeSpawnCounter++;
                totalJetWakesSpawned++;
                float sideSign = ((wakeSpawnCounter + k) % 2 == 0) ? 1f : -1f;

                BuildJetWakeRibbon(
                    slot,
                    startIdx,
                    endIdx,
                    pathDir,
                    Mathf.Max(chordLen, recordedArcLen),
                    speed01,
                    anyAirborne,
                    minFloorY,
                    sideSign);
            }
        }

        private void BuildJetWakeRibbon(
            RibbonSlot slot,
            int startIdx,
            int endIdx,
            Vector3 pathDir,
            float recordedLen,
            float speed01,
            bool isAirborne,
            float floorY,
            float sideSign)
        {
            float h0 = Hash01(wakeSpawnCounter * 37 + 1);
            float h1 = Hash01(wakeSpawnCounter * 37 + 5);
            float h2 = Hash01(wakeSpawnCounter * 37 + 11);
            float h3 = Hash01(wakeSpawnCounter * 37 + 17);

            Vector3 refUp = Mathf.Abs(pathDir.y) > 0.90f ? Vector3.right : Vector3.up;
            Vector3 lateral = Vector3.Cross(refUp, pathDir).normalized;
            Vector3 orthoUp = Vector3.Cross(pathDir, lateral).normalized;

            // Wingtip offset framing the corridor Niko just passed through (never glued on top of his torso!)
            float latOffset = sideSign * Mathf.Lerp(0.75f, 1.95f, h0) * (isAirborne ? 1.15f : 1.0f);
            float vertOffset = isAirborne
                ? Mathf.Lerp(0.25f, 1.55f, h1) + (sideSign > 0f ? 0.25f : -0.15f)
                : Mathf.Lerp(0.50f, 1.75f, h1);

            // Total arc length stretches noticeably longer with Niko's actual dash velocity,
            // anchored strictly BEHIND and ALONG his traveled path (never shooting meters ahead of him)
            float targetLen = Mathf.Max(recordedLen * 1.15f, Mathf.Lerp(4.2f, 8.8f, speed01) * Mathf.Lerp(0.86f, 1.16f, h2));
            float postCap = Mathf.Min(0.45f, Mathf.Max(0.12f, (targetLen - recordedLen) * 0.12f));
            float preLead = Mathf.Max(0.35f, targetLen - recordedLen - postCap);
            targetLen = preLead + recordedLen + postCap;

            bool doLoop = h3 < Mathf.Lerp(0.48f, 0.72f, speed01);
            float loopRadius = Mathf.Lerp(0.32f, 0.62f, h0);
            float loopAt = targetLen * Mathf.Lerp(0.42f, 0.68f, h2);
            float loopCircum = Mathf.PI * 2f * loopRadius;
            float totalArc = targetLen + (doLoop ? loopCircum : 0f);

            float waveAmp = Mathf.Lerp(0.18f, 0.42f, h1);
            float waveFreq = Mathf.Lerp(0.55f, 0.95f, h2);
            float wavePhase = h0 * Mathf.PI * 2f;

            Vector3 pFirst = wakePath[startIdx].Position;
            Vector3 pLast = wakePath[endIdx].Position;
            Vector3 startTangent = wakePath[startIdx].Velocity.sqrMagnitude > 1e-4f
                ? wakePath[startIdx].Velocity.normalized
                : pathDir;
            Vector3 endTangent = wakePath[endIdx].Velocity.sqrMagnitude > 1e-4f
                ? wakePath[endIdx].Velocity.normalized
                : pathDir;

            for (int i = 0; i <= Points; i++)
            {
                float q = (i / (float)Points) * totalArc;
                float d = q;
                float loopLift = 0f;
                float loopOut = 0f;

                if (doLoop && q > loopAt)
                {
                    if (q > loopAt + loopCircum)
                    {
                        d = q - loopCircum;
                    }
                    else
                    {
                        float a = (q - loopAt) / loopRadius;
                        d = loopAt + loopRadius * Mathf.Sin(a);
                        float c = 1f - Mathf.Cos(a);
                        loopLift = loopRadius * c * 0.78f;
                        loopOut = loopRadius * c * 0.52f * sideSign;
                    }
                }

                // Map d along the traveled flight corridor: [0..preLead] behind launch -> recorded curved path -> tiny cap at pLast
                Vector3 spinePos;
                if (d < preLead)
                {
                    spinePos = pFirst - startTangent * (preLead - d);
                }
                else if (d <= preLead + recordedLen && endIdx > startIdx)
                {
                    float uPath = (d - preLead) / Mathf.Max(0.05f, recordedLen);
                    float fIdx = Mathf.Lerp(startIdx, endIdx, uPath);
                    int i0 = Mathf.FloorToInt(fIdx);
                    int i1 = Mathf.Min(endIdx, i0 + 1);
                    spinePos = Vector3.Lerp(wakePath[i0].Position, wakePath[i1].Position, fIdx - i0);
                }
                else
                {
                    spinePos = pLast + endTangent * (d - (preLead + recordedLen));
                }

                // Gentle outward flaring as the jet wake trails further back into the environment
                float flare = Mathf.Lerp(0.85f, 1.35f, d / Mathf.Max(0.1f, targetLen));
                float sway = Mathf.Sin(d * waveFreq + wavePhase) * waveAmp;

                Vector3 p = spinePos
                    + lateral * (latOffset * flare + sway + loopOut)
                    + orthoUp * (vertOffset + loopLift + Mathf.Cos(d * 0.7f + wavePhase) * 0.14f);

                if (!isAirborne)
                {
                    p.y = Mathf.Max(floorY + 0.35f, p.y);
                }
                else
                {
                    p.y = Mathf.Max(floorY + 0.25f, p.y);
                }

                slot.CurvePoints[i] = p;
            }

            for (int i = 0; i <= Points; i++)
            {
                Vector3 cur = slot.CurvePoints[i];
                Vector3 nxt = i < Points ? slot.CurvePoints[i + 1] : (cur * 2f - slot.CurvePoints[i - 1]);
                slot.Vertices[i * 2] = cur;
                slot.Vertices[i * 2 + 1] = cur;
                slot.NextVertices[i * 2] = nxt;
                slot.NextVertices[i * 2 + 1] = nxt;
            }

            slot.Mesh.vertices = slot.Vertices;
            slot.Mesh.SetUVs(1, slot.NextVertices);
            slot.Age = 0f;
            slot.Life = wakeLifetime * Mathf.Lerp(0.85f, 1.20f, speed01);
            slot.FloorClampY = floorY + 0.22f;
            slot.WidthScale = Mathf.Lerp(0.95f, 1.35f, speed01);
            slot.OpacityScale = Mathf.Lerp(0.86f, 1.05f, speed01);
            slot.DispersionCurl = wakeDispersionCurl * Mathf.Lerp(0.75f, 1.25f, speed01);
            slot.CurlPhase = h1 * Mathf.PI * 2f;
            slot.CurlSign = sideSign;
            // Mild initial forward-and-outward air drift that quickly settles into ambient wind
            slot.ResidualDriftVel = pathDir * Mathf.Lerp(1.2f, 3.0f, speed01) + lateral * (sideSign * Mathf.Lerp(0.4f, 1.1f, speed01));
            slot.IsJetWake = true;
            slot.Live = true;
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
            slot.IsJetWake = false;
            slot.Live = true;
        }

        private Transform ResolveActorTransform()
        {
            if (focusTarget != null)
            {
                if (cachedLocomotion == null) cachedLocomotion = focusTarget.GetComponent<NikoLocomotionController>();
                return focusTarget;
            }
            if (cachedLocomotion != null) return cachedLocomotion.transform;
            if (GameCameraController.Active != null && GameCameraController.Active.FollowTarget != null)
            {
                Transform t = GameCameraController.Active.FollowTarget;
                cachedLocomotion = t.GetComponent<NikoLocomotionController>();
                return t;
            }
            cachedLocomotion = FindAnyObjectByType<NikoLocomotionController>();
            return cachedLocomotion != null ? cachedLocomotion.transform : null;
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

            RibbonSlot oldest = ribbons[start];
            for (int i = start; i < ribbons.Length; i++)
            {
                if (!ribbons[i].Live) return ribbons[i];
                if (ribbons[i].Age > oldest.Age) oldest = ribbons[i];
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
