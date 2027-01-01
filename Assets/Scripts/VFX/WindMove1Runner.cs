using System.Collections.Generic;
using EtherealStar.Combat;
using EtherealStar.Diagnostics;
using UnityEngine;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Unified 4-Beat Volumetric White / Grey-White Wind Attack Orchestrator for Move 1 (v8):
    ///   - Beat 1 (0.00s-0.11s): Ground-anchored Surface Gust ring at feet + wispy horizontal torso ribbon + 5 curving spiral intake threads
    ///   - Beat 2A (0.092s-0.36s): Asymmetric directional air-compression crescents (StrikeCompression2D + OriginArch2D, zero plasma orb)
    ///   - Beat 2B (0.092s-0.48s): Coherent 3-Track Volumetric Path Strokes (BroadGust + Whitecap + phase-offset Slipstream riding the exact
    ///       same 3 asymmetric 3D forward splines with live URP sun scattering &amp; 2Hz wobble) + billowing Pressure Gust Cone + AirSlug
    ///   - Beat 2C (0.11s-0.34s): 2 Staggered Traveling Airy 2D Vortex Rings riding 1.6m->8.0m downrange
    ///   - Beat 2D (0.095s-0.58s): 18 Curving World-Space Racing Air / Trace Ribbons (ParticleSystem.trails, zero spark needles)
    ///       + Volumetric Condensation Mist Wisps + Asymmetric Scrolling Wake Ribbons + Turbulent Wake Wisps
    ///   - Beat 3 &amp; Beat 4 (0.14s-2.60s — Preserved): Flush Voronoi corridor decal + 8 flush floor plates + sheared ground dust
    ///       + gravel chips + 8x8 sunlit rising mist + 34 buoyant floating white motes.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/VFX/Wind Move 1 Runner")]
    public sealed class WindMove1Runner : MonoBehaviour
    {
        public const string SurfaceGustChildName = "PS_Beat1_SurfaceGust";
        public const string StrikeCompression2DChildName = "PS_Beat2_StrikeCompression2D";
        public const string OriginArch2DChildName = "PS_Beat2_OriginArch2D";
        public const string PathBroadGustChildName = "PS_Beat2_PathBroadGust";
        public const string PathWhitecapChildName = "PS_Beat2_PathWhitecap";
        public const string PathSlipstreamChildName = "PS_Beat2_PathSlipstream";
        public const string PressureGustConeChildName = "PS_Beat2_PressureGustCone";
        public const string AirSlugChildName = "PS_Beat2_AirSlug";
        public const string CurvingRibbonsChildName = "PS_Beat2_CurvingWindRibbons";
        public const string CondensationMistChildName = "PS_Beat2_CondensationMist";
        public const string WakeWispsChildName = "PS_Beat2_TurbulentWakeWisps";
        public const string TrailAChildName = "Trail_WindCurrent_A";
        public const string TrailBChildName = "Trail_WindCurrent_B";

        [Header("Authored Prefabs")]
        [SerializeField] private GameObject move1Prefab;
        [SerializeField] private GameObject shockCollarPrefab;
        [SerializeField] private GameObject groundFracturePrefab;

        [Header("Pooling & Multi-Cast Hygiene")]
        [SerializeField, Range(1, 8)] private int maxWavefrontPool = 4;
        [SerializeField, Range(4, 24)] private int maxShockCollarPool = 12;
        [SerializeField, Range(1, 4)] private int maxActiveFractures = 2;
        [SerializeField, Min(0.08f)] private float multiCastCrossFadeSec = 0.22f;

        [Header("Decoupled 8m-10m World-Space Wavefront Kinematics")]
        [SerializeField] private LayerMask groundLayers = (1 << 0) | (1 << 3);
        [SerializeField, Min(0f)] private float torsoHeightOffset = 1.02f;
        [SerializeField] private float thrustOriginForwardOffset = 0.25f;
        [SerializeField, Min(0f)] private float windupDelaySec = 0.092f;
        [SerializeField, Min(2f)] private float wavefrontRangeMeters = 9.6f;
        [SerializeField, Min(0.05f)] private float wavefrontDurationSec = 0.17f;
        [SerializeField] private float[] shockRingSpawnDistances = { 2.55f, 5.45f };
        [SerializeField] private float[] shockRingScales = { 0.85f, 1.02f };

        private sealed class WavefrontSlot
        {
            public GameObject Root;
            public ParticleSystem[] ParticleSystems;
            public ParticleSystem PathBroadGustSystem;
            public ParticleSystem PathWhitecapSystem;
            public ParticleSystem PathSlipstreamSystem;
            public ParticleSystem AirSlugSystem;
            public ParticleSystem PressureConeSystem;
            public ParticleSystem CurvingRibbonsSystem;
            public ParticleSystem CondensationMistSystem;
            public ParticleSystem WakeWispsSystem;
            public float AuthoredPathBroadZ;
            public float AuthoredPathWhitecapZ;
            public float AuthoredPathSlipstreamZ;
            public float AuthoredAirSlugSpeed;
            public float AuthoredAirSlugSizeZ;
            public float AuthoredConeSizeZ;
            public float AuthoredRibbonSpeedMin;
            public float AuthoredRibbonSpeedMax;
            public Vector3 AuthoredCondBoxScale;
            public Vector3 AuthoredWakeBoxScale;
            public TrailRenderer TrailA;
            public TrailRenderer TrailB;

            public bool InUse;
            public float Age;
            public float MaxFallbackDuration;
            public Vector3 FeetOrigin;
            public Vector3 TorsoOrigin;
            public Vector3 Forward;
            public Vector3 Right;
            public float Scale;
            public float EffectiveRange;
            public Transform IgnoreRoot;
            public int CastSeed;
            public bool WavefrontStarted;
            public bool TrailBStarted;
            public bool GroundFractureSpawned;
            public bool WavefrontFinished;
            public int NextRingIndex;
        }

        private sealed class CollarSlot
        {
            public GameObject Root;
            public ParticleSystem[] ParticleSystems;
            public float[] AuthoredSpeeds;
            public bool InUse;
            public float Age;
            public float MaxFallbackDuration;
        }

        private sealed class FractureSlot
        {
            public GameObject Root;
            public WindMove1VoronoiFracture Fracture;
            public bool InUse;
            public bool Retracting;
            public float Age;
        }

        private readonly List<WavefrontSlot> wavefrontPool = new List<WavefrontSlot>(4);
        private readonly List<CollarSlot> collarPool = new List<CollarSlot>(12);
        private readonly List<FractureSlot> fracturePool = new List<FractureSlot>(4);
        private readonly RaycastHit[] raycastHits = new RaycastHit[16];
        private Transform poolContainer;
        private int castCounter;

        public GameObject Move1Prefab { get => move1Prefab; set => move1Prefab = value; }
        public GameObject ShockCollarPrefab { get => shockCollarPrefab; set => shockCollarPrefab = value; }
        public GameObject GroundFracturePrefab { get => groundFracturePrefab; set => groundFracturePrefab = value; }

        public int PooledInstanceCount => wavefrontPool.Count;
        public int ActiveInstanceCount => CountActiveWavefronts();
        public int ActiveShockCollarCount => CountActiveCollars();
        public int ActiveGroundFractureCount => CountActiveFractures();
        public int TotalTriggeredCount => castCounter;
        public float LastWavefrontTravelDistance { get; private set; }
        public int LastGroundPlatesSpawned { get; private set; }
        public int LastShockRingsSpawned { get; private set; }

        private void OnDisable() => RecycleAll();

        private void OnDestroy()
        {
            if (poolContainer != null)
            {
                if (Application.isPlaying) Destroy(poolContainer.gameObject);
                else DestroyImmediate(poolContainer.gameObject);
                poolContainer = null;
            }
            wavefrontPool.Clear();
            collarPool.Clear();
            fracturePool.Clear();
        }

        private void Update() => Step(Time.deltaTime);

        public bool TriggerMove1(
            Vector3 actorFeetPosition,
            Vector3 facingForward,
            Transform ignoreColliderRoot = null,
            float scale = 1f)
        {
            if (move1Prefab == null)
            {
                Debug.LogWarning("[WindMove1Runner] Move 1 prefab is missing. Run Tools -> Ethereal Star -> VFX -> Setup Wind Move 1 (Piercing Thrust).", this);
                return false;
            }

            Vector3 flatForward = new Vector3(facingForward.x, 0f, facingForward.z);
            if (flatForward.sqrMagnitude < 1e-5f) flatForward = Vector3.forward;
            flatForward.Normalize();

            float s = Mathf.Max(0.25f, scale);
            Vector3 torsoOrigin = actorFeetPosition
                + Vector3.up * torsoHeightOffset
                + flatForward * (thrustOriginForwardOffset * s);

            float maxRange = wavefrontRangeMeters * s;
            float effectiveRange = maxRange;
            bool hitWall = TryRaycastObstacle(torsoOrigin, flatForward, maxRange, ignoreColliderRoot, out float wallDist);
            if (hitWall)
            {
                effectiveRange = Mathf.Clamp(wallDist - 0.18f, 1.4f * s, maxRange);
            }

            WavefrontSlot slot = AcquireWavefrontSlot();
            if (slot == null) return false;

            Quaternion thrustRot = Quaternion.LookRotation(flatForward, Vector3.up);
            slot.Root.transform.SetPositionAndRotation(torsoOrigin, thrustRot);
            slot.Root.transform.localScale = Vector3.one * s;

            // Proportionally clamp 8-10m downrange travel speeds/lengths when firing into a nearby wall
            float rangeRatio = Mathf.Clamp(effectiveRange / Mathf.Max(0.1f, maxRange), 0.22f, 1.0f);
            ScaleStartSizeZ(slot.PathBroadGustSystem, slot.AuthoredPathBroadZ * rangeRatio);
            ScaleStartSizeZ(slot.PathWhitecapSystem, slot.AuthoredPathWhitecapZ * rangeRatio);
            ScaleStartSizeZ(slot.PathSlipstreamSystem, slot.AuthoredPathSlipstreamZ * rangeRatio);
            ScaleStartSizeZ(slot.PressureConeSystem, slot.AuthoredConeSizeZ * rangeRatio);

            if (slot.AirSlugSystem != null)
            {
                ParticleSystem.MainModule am = slot.AirSlugSystem.main;
                am.startSpeed = slot.AuthoredAirSlugSpeed * rangeRatio;
                am.startSizeZ = slot.AuthoredAirSlugSizeZ * Mathf.Lerp(0.45f, 1.0f, rangeRatio);
            }
            if (slot.CurvingRibbonsSystem != null)
            {
                ParticleSystem.MainModule rm = slot.CurvingRibbonsSystem.main;
                rm.startSpeed = new ParticleSystem.MinMaxCurve(
                    slot.AuthoredRibbonSpeedMin * rangeRatio,
                    slot.AuthoredRibbonSpeedMax * rangeRatio);
            }
            ScaleBoxZ(slot.CondensationMistSystem, slot.AuthoredCondBoxScale, rangeRatio);
            ScaleBoxZ(slot.WakeWispsSystem, slot.AuthoredWakeBoxScale, rangeRatio);

            castCounter++;
            slot.InUse = true;
            slot.Age = 0f;
            slot.FeetOrigin = actorFeetPosition;
            slot.TorsoOrigin = torsoOrigin;
            slot.Forward = flatForward;
            slot.Right = Vector3.Cross(Vector3.up, flatForward).normalized;
            slot.Scale = s;
            slot.EffectiveRange = effectiveRange;
            slot.IgnoreRoot = ignoreColliderRoot;
            slot.CastSeed = castCounter;
            slot.WavefrontStarted = false;
            slot.TrailBStarted = false;
            slot.GroundFractureSpawned = false;
            slot.WavefrontFinished = false;
            slot.NextRingIndex = 0;
            LastShockRingsSpawned = 0;

            ResetTrail(slot.TrailA, torsoOrigin);
            ResetTrail(slot.TrailB, torsoOrigin);

            slot.Root.SetActive(true);
            for (int i = 0; i < slot.ParticleSystems.Length; i++)
            {
                ParticleSystem ps = slot.ParticleSystems[i];
                if (ps == null) continue;
                ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                ps.Clear(false);
                ps.Play(false);
            }

            LastWavefrontTravelDistance = effectiveRange;

            DevLog.Event(
                "VFX",
                "WindMove1_Pierce",
                $"origin={torsoOrigin:F2} range={effectiveRange:F2}m wallHit={hitWall} fractures={ActiveGroundFractureCount}");

            return true;
        }

        public void Step(float deltaTime)
        {
            if (deltaTime < 0f) return;

            for (int i = 0; i < wavefrontPool.Count; i++)
            {
                WavefrontSlot slot = wavefrontPool[i];
                if (!slot.InUse) continue;

                slot.Age += deltaTime;
                UpdateWavefront(slot);

                bool psAlive = false;
                for (int p = 0; p < slot.ParticleSystems.Length; p++)
                {
                    if (slot.ParticleSystems[p] != null && slot.ParticleSystems[p].IsAlive(false))
                    {
                        psAlive = true;
                        break;
                    }
                }

                bool trailsAlive =
                    (slot.TrailA != null && (slot.TrailA.emitting || slot.TrailA.positionCount > 1)) ||
                    (slot.TrailB != null && (slot.TrailB.emitting || slot.TrailB.positionCount > 1));

                if ((slot.WavefrontFinished && !psAlive && !trailsAlive) || slot.Age >= slot.MaxFallbackDuration)
                {
                    RecycleWavefront(slot);
                }
            }

            for (int i = 0; i < collarPool.Count; i++)
            {
                CollarSlot c = collarPool[i];
                if (!c.InUse) continue;
                c.Age += deltaTime;
                bool alive = false;
                for (int p = 0; p < c.ParticleSystems.Length; p++)
                {
                    if (c.ParticleSystems[p] != null && c.ParticleSystems[p].IsAlive(false))
                    {
                        alive = true;
                        break;
                    }
                }
                if (!alive || c.Age >= c.MaxFallbackDuration) RecycleCollar(c);
            }

            for (int i = 0; i < fracturePool.Count; i++)
            {
                FractureSlot f = fracturePool[i];
                if (!f.InUse) continue;
                f.Age += deltaTime;
                f.Fracture?.Tick(deltaTime);
                if (f.Fracture == null || !f.Fracture.IsActive || f.Age >= 4.2f)
                {
                    RecycleFracture(f);
                }
            }
        }

        public void RecycleAll()
        {
            for (int i = 0; i < wavefrontPool.Count; i++)
                if (wavefrontPool[i].InUse) RecycleWavefront(wavefrontPool[i]);
            for (int i = 0; i < collarPool.Count; i++)
                if (collarPool[i].InUse) RecycleCollar(collarPool[i]);
            for (int i = 0; i < fracturePool.Count; i++)
                if (fracturePool[i].InUse) RecycleFracture(fracturePool[i]);
        }

        /// <summary>
        /// Cancels any wind-up slot whose Beat 2 wavefront has not launched yet (e.g. actor staggered
        /// during Beat 1 intake) while leaving already-launched wavefronts and floor fractures to finish naturally.
        /// </summary>
        public void CancelUnlaunchedWavefronts()
        {
            for (int i = 0; i < wavefrontPool.Count; i++)
            {
                WavefrontSlot slot = wavefrontPool[i];
                if (slot.InUse && !slot.WavefrontStarted)
                {
                    RecycleWavefront(slot);
                }
            }
        }

        private void UpdateWavefront(WavefrontSlot slot)
        {
            if (slot.Age < windupDelaySec) return;

            float travelElapsed = slot.Age - windupDelaySec;
            float u = Mathf.Clamp01(travelElapsed / Mathf.Max(0.04f, wavefrontDurationSec));
            float ease = u >= 1f ? 1f : 1f - Mathf.Pow(2f, -7.2f * u);
            float currDist = ease * slot.EffectiveRange;

            if (!slot.WavefrontStarted)
            {
                slot.WavefrontStarted = true;
                StartTrail(slot.TrailA, slot.TorsoOrigin - slot.Right * (0.42f * slot.Scale) + Vector3.up * (0.18f * slot.Scale));
            }

            if (!slot.TrailBStarted && u >= 0.14f)
            {
                slot.TrailBStarted = true;
                StartTrail(slot.TrailB, slot.TorsoOrigin + slot.Forward * (0.45f * slot.Scale) + slot.Right * (0.30f * slot.Scale) - Vector3.up * (0.20f * slot.Scale));
            }

            // Spawn the single continuous Voronoi ground fracture cluster at Beat 3 onset (~0.135s) — PRESERVED!
            if (!slot.GroundFractureSpawned && travelElapsed >= 0.035f)
            {
                slot.GroundFractureSpawned = true;
                SpawnVoronoiFracture(slot);
            }

            // Drive 2 lingering asymmetric outer wake ribbons across the 8-10m corridor
            if (!slot.WavefrontFinished)
            {
                float s = slot.Scale;
                float seedBias = ((slot.CastSeed & 1) == 0) ? 1f : -1f;

                if (slot.TrailA != null)
                {
                    float rA = Mathf.Lerp(0.38f, 1.58f, Mathf.Pow(u, 0.72f)) * s;
                    float angA = u * 5.8f * seedBias + 2.35f;
                    Vector3 offA = slot.Right * (Mathf.Cos(angA) * rA)
                                 + Vector3.up * (Mathf.Sin(angA) * rA * 0.62f + 0.28f * s);
                    slot.TrailA.transform.position = slot.TorsoOrigin + slot.Forward * currDist + offA;
                }

                if (slot.TrailB != null && slot.TrailBStarted)
                {
                    float uB = Mathf.Clamp01((u - 0.14f) / 0.86f);
                    float distB = Mathf.Lerp(0.45f * s, slot.EffectiveRange * 0.90f, uB);
                    float rB = Mathf.Lerp(0.28f, 1.15f, Mathf.Pow(uB, 0.82f)) * s;
                    float angB = -uB * 8.4f * seedBias - 0.55f;
                    Vector3 offB = slot.Right * (Mathf.Cos(angB) * rB)
                                 + Vector3.up * (Mathf.Sin(angB) * rB * 0.52f - 0.12f * s);
                    slot.TrailB.transform.position = slot.TorsoOrigin + slot.Forward * distB + offB;
                }
            }

            // Beat 2C: Spawn 2 staggered airy 2D Flipbook Vortex Rings riding downrange
            if (shockRingSpawnDistances != null)
            {
                while (slot.NextRingIndex < shockRingSpawnDistances.Length)
                {
                    float dist = shockRingSpawnDistances[slot.NextRingIndex] * slot.Scale;
                    if (dist > slot.EffectiveRange - 0.65f * slot.Scale)
                    {
                        slot.NextRingIndex = shockRingSpawnDistances.Length;
                        break;
                    }
                    if (currDist < dist) break;

                    float ringScale = (shockRingScales != null && slot.NextRingIndex < shockRingScales.Length)
                        ? shockRingScales[slot.NextRingIndex]
                        : 1.0f;

                    float remainingDist = Mathf.Max(1.0f, slot.EffectiveRange - dist);
                    float speedRatio = Mathf.Clamp(remainingDist / 4.2f, 0.35f, 1.15f);

                    SpawnShockCollar(
                        slot.TorsoOrigin + slot.Forward * dist,
                        Quaternion.LookRotation(slot.Forward, Vector3.up),
                        slot.Scale * ringScale,
                        speedRatio);
                    slot.NextRingIndex++;
                    LastShockRingsSpawned++;
                }
            }

            if (u >= 1f && !slot.WavefrontFinished)
            {
                slot.WavefrontFinished = true;
                if (slot.TrailA != null) slot.TrailA.emitting = false;
                if (slot.TrailB != null) slot.TrailB.emitting = false;
            }
        }

        private void SpawnShockCollar(Vector3 position, Quaternion rotation, float scale, float speedRatio)
        {
            if (shockCollarPrefab == null) return;
            CollarSlot c = AcquireCollarSlot();
            if (c == null) return;

            c.Root.transform.SetPositionAndRotation(position, rotation);
            c.Root.transform.localScale = Vector3.one * scale;
            c.Root.SetActive(true);
            c.InUse = true;
            c.Age = 0f;

            for (int i = 0; i < c.ParticleSystems.Length; i++)
            {
                ParticleSystem ps = c.ParticleSystems[i];
                if (ps == null) continue;
                ParticleSystem.MainModule pm = ps.main;
                pm.startSpeed = c.AuthoredSpeeds[i] * speedRatio;
                ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                ps.Clear(false);
                ps.Play(false);
            }
        }

        private void SpawnVoronoiFracture(WavefrontSlot slot)
        {
            if (groundFracturePrefab == null) return;

            int nonRetractingCount = 0;
            FractureSlot oldestNonRetracting = null;
            for (int i = 0; i < fracturePool.Count; i++)
            {
                FractureSlot existing = fracturePool[i];
                if (existing.InUse && !existing.Retracting)
                {
                    nonRetractingCount++;
                    if (oldestNonRetracting == null || existing.Age > oldestNonRetracting.Age)
                    {
                        oldestNonRetracting = existing;
                    }
                }
            }
            if (nonRetractingCount >= Mathf.Max(1, maxActiveFractures) && oldestNonRetracting != null)
            {
                oldestNonRetracting.Retracting = true;
                oldestNonRetracting.Fracture?.BeginEarlyRetract(multiCastCrossFadeSec);
            }

            FractureSlot f = AcquireFractureSlot();
            if (f == null || f.Fracture == null) return;

            f.Root.SetActive(true);
            f.InUse = true;
            f.Retracting = false;
            f.Age = 0f;
            f.Fracture.Play(
                slot.FeetOrigin,
                slot.Forward,
                Mathf.Min(slot.EffectiveRange, 8.2f * slot.Scale),
                slot.Scale,
                groundLayers,
                slot.IgnoreRoot,
                slot.CastSeed);
            LastGroundPlatesSpawned = f.Fracture.ActivePlateCount;
        }

        private bool TryRaycastObstacle(Vector3 origin, Vector3 direction, float maxDistance, Transform ignoreRoot, out float hitDistance)
        {
            int count = Physics.RaycastNonAlloc(origin, direction, raycastHits, maxDistance, groundLayers, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                Collider col = raycastHits[i].collider;
                if (col == null) continue;
                if (ignoreRoot != null && col.transform.IsChildOf(ignoreRoot)) continue;
                if (IsDynamicActorCollider(col)) continue;
                if (raycastHits[i].distance < best) best = raycastHits[i].distance;
            }
            if (best < float.MaxValue)
            {
                hitDistance = best;
                return true;
            }
            hitDistance = maxDistance;
            return false;
        }

        private static bool IsDynamicActorCollider(Collider col)
        {
            return col is CharacterController ||
                   col.GetComponentInParent<ICombatTarget>() != null ||
                   col.GetComponentInParent<ICombatImpactReceiver>() != null;
        }

        private WavefrontSlot AcquireWavefrontSlot()
        {
            for (int i = 0; i < wavefrontPool.Count; i++)
                if (!wavefrontPool[i].InUse) return wavefrontPool[i];

            if (wavefrontPool.Count < Mathf.Max(1, maxWavefrontPool))
            {
                EnsurePoolContainer();
                GameObject inst = Instantiate(move1Prefab, poolContainer);
                inst.name = $"{move1Prefab.name}_Pooled_{wavefrontPool.Count:D2}";
                inst.SetActive(false);

                ParticleSystem[] systems = inst.GetComponentsInChildren<ParticleSystem>(true);
                ParticleSystem broadPs = FindChildPs(inst.transform, PathBroadGustChildName);
                ParticleSystem whitecapPs = FindChildPs(inst.transform, PathWhitecapChildName);
                ParticleSystem slipPs = FindChildPs(inst.transform, PathSlipstreamChildName);
                ParticleSystem slugPs = FindChildPs(inst.transform, AirSlugChildName);
                ParticleSystem conePs = FindChildPs(inst.transform, PressureGustConeChildName);
                ParticleSystem ribbonsPs = FindChildPs(inst.transform, CurvingRibbonsChildName);
                ParticleSystem condPs = FindChildPs(inst.transform, CondensationMistChildName);
                ParticleSystem wakePs = FindChildPs(inst.transform, WakeWispsChildName);

                var created = new WavefrontSlot
                {
                    Root = inst,
                    ParticleSystems = systems,
                    PathBroadGustSystem = broadPs,
                    PathWhitecapSystem = whitecapPs,
                    PathSlipstreamSystem = slipPs,
                    AirSlugSystem = slugPs,
                    PressureConeSystem = conePs,
                    CurvingRibbonsSystem = ribbonsPs,
                    CondensationMistSystem = condPs,
                    WakeWispsSystem = wakePs,
                    AuthoredPathBroadZ = broadPs != null ? broadPs.main.startSizeZ.constant : 1.0f,
                    AuthoredPathWhitecapZ = whitecapPs != null ? whitecapPs.main.startSizeZ.constant : 1.0f,
                    AuthoredPathSlipstreamZ = slipPs != null ? slipPs.main.startSizeZ.constant : 1.0f,
                    AuthoredAirSlugSpeed = slugPs != null ? slugPs.main.startSpeed.constant : 30f,
                    AuthoredAirSlugSizeZ = slugPs != null ? slugPs.main.startSizeZ.constant : 1.0f,
                    AuthoredConeSizeZ = conePs != null ? conePs.main.startSizeZ.constant : 1.25f,
                    AuthoredRibbonSpeedMin = ribbonsPs != null ? ribbonsPs.main.startSpeed.constantMin : 24f,
                    AuthoredRibbonSpeedMax = ribbonsPs != null ? ribbonsPs.main.startSpeed.constantMax : 38f,
                    AuthoredCondBoxScale = condPs != null ? condPs.shape.scale : new Vector3(2.4f, 1.3f, 8.2f),
                    AuthoredWakeBoxScale = wakePs != null ? wakePs.shape.scale : new Vector3(2.4f, 1.2f, 7.6f),
                    TrailA = FindChildTrail(inst.transform, TrailAChildName),
                    TrailB = FindChildTrail(inst.transform, TrailBChildName),
                    MaxFallbackDuration = 1.65f
                };
                wavefrontPool.Add(created);
                return created;
            }

            WavefrontSlot oldest = wavefrontPool[0];
            for (int i = 1; i < wavefrontPool.Count; i++)
                if (wavefrontPool[i].Age > oldest.Age) oldest = wavefrontPool[i];
            RecycleWavefront(oldest);
            return oldest;
        }

        private CollarSlot AcquireCollarSlot()
        {
            for (int i = 0; i < collarPool.Count; i++)
                if (!collarPool[i].InUse) return collarPool[i];

            if (collarPool.Count < Mathf.Max(1, maxShockCollarPool))
            {
                EnsurePoolContainer();
                GameObject inst = Instantiate(shockCollarPrefab, poolContainer);
                inst.name = $"{shockCollarPrefab.name}_Pooled_{collarPool.Count:D2}";
                inst.SetActive(false);
                ParticleSystem[] psArr = inst.GetComponentsInChildren<ParticleSystem>(true);
                float[] speeds = new float[psArr.Length];
                for (int i = 0; i < psArr.Length; i++)
                    speeds[i] = psArr[i] != null ? psArr[i].main.startSpeed.constant : 0f;

                var created = new CollarSlot
                {
                    Root = inst,
                    ParticleSystems = psArr,
                    AuthoredSpeeds = speeds,
                    MaxFallbackDuration = 0.72f
                };
                collarPool.Add(created);
                return created;
            }

            CollarSlot oldest = collarPool[0];
            for (int i = 1; i < collarPool.Count; i++)
                if (collarPool[i].Age > oldest.Age) oldest = collarPool[i];
            RecycleCollar(oldest);
            return oldest;
        }

        private FractureSlot AcquireFractureSlot()
        {
            for (int i = 0; i < fracturePool.Count; i++)
                if (!fracturePool[i].InUse) return fracturePool[i];

            int poolLimit = Mathf.Max(2, maxActiveFractures + 1);
            if (fracturePool.Count < poolLimit)
            {
                EnsurePoolContainer();
                GameObject inst = Instantiate(groundFracturePrefab, poolContainer);
                inst.name = $"{groundFracturePrefab.name}_Pooled_{fracturePool.Count:D2}";
                inst.SetActive(false);
                var created = new FractureSlot
                {
                    Root = inst,
                    Fracture = inst.GetComponent<WindMove1VoronoiFracture>()
                };
                fracturePool.Add(created);
                return created;
            }

            FractureSlot oldest = fracturePool[0];
            for (int i = 1; i < fracturePool.Count; i++)
                if (fracturePool[i].Age > oldest.Age) oldest = fracturePool[i];
            RecycleFracture(oldest);
            return oldest;
        }

        private static void ScaleStartSizeZ(ParticleSystem ps, float z)
        {
            if (ps == null) return;
            ParticleSystem.MainModule m = ps.main;
            m.startSizeZ = z;
        }

        private static void ScaleBoxZ(ParticleSystem ps, Vector3 authoredScale, float ratio)
        {
            if (ps == null) return;
            ParticleSystem.ShapeModule s = ps.shape;
            Vector3 scaled = authoredScale;
            scaled.z = Mathf.Max(1.4f, authoredScale.z * ratio);
            s.scale = scaled;
        }

        private static ParticleSystem FindChildPs(Transform root, string name)
        {
            Transform tr = root.Find(name);
            return tr != null ? tr.GetComponent<ParticleSystem>() : null;
        }

        private static TrailRenderer FindChildTrail(Transform root, string name)
        {
            Transform tr = root.Find(name);
            return tr != null ? tr.GetComponent<TrailRenderer>() : null;
        }

        private static void ResetTrail(TrailRenderer tr, Vector3 pos)
        {
            if (tr == null) return;
            tr.emitting = false;
            tr.transform.position = pos;
            tr.Clear();
        }

        private static void StartTrail(TrailRenderer tr, Vector3 pos)
        {
            if (tr == null) return;
            tr.transform.position = pos;
            tr.Clear();
            tr.emitting = true;
        }

        private static void RecycleWavefront(WavefrontSlot slot)
        {
            slot.InUse = false;
            slot.Age = 0f;
            if (slot.TrailA != null) { slot.TrailA.emitting = false; slot.TrailA.Clear(); }
            if (slot.TrailB != null) { slot.TrailB.emitting = false; slot.TrailB.Clear(); }
            for (int i = 0; i < slot.ParticleSystems.Length; i++)
            {
                ParticleSystem ps = slot.ParticleSystems[i];
                if (ps != null) { ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear); ps.Clear(false); }
            }
            if (slot.Root != null) slot.Root.SetActive(false);
        }

        private static void RecycleCollar(CollarSlot c)
        {
            c.InUse = false;
            c.Age = 0f;
            for (int i = 0; i < c.ParticleSystems.Length; i++)
            {
                ParticleSystem ps = c.ParticleSystems[i];
                if (ps != null) { ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear); ps.Clear(false); }
            }
            if (c.Root != null) c.Root.SetActive(false);
        }

        private static void RecycleFracture(FractureSlot f)
        {
            f.InUse = false;
            f.Retracting = false;
            f.Age = 0f;
            f.Fracture?.StopAndReset();
            if (f.Root != null) f.Root.SetActive(false);
        }

        private int CountActiveWavefronts()
        {
            int c = 0;
            for (int i = 0; i < wavefrontPool.Count; i++) if (wavefrontPool[i].InUse) c++;
            return c;
        }

        private int CountActiveCollars()
        {
            int c = 0;
            for (int i = 0; i < collarPool.Count; i++) if (collarPool[i].InUse) c++;
            return c;
        }

        private int CountActiveFractures()
        {
            int c = 0;
            for (int i = 0; i < fracturePool.Count; i++) if (fracturePool[i].InUse) c++;
            return c;
        }

        private void EnsurePoolContainer()
        {
            if (poolContainer != null) return;
            GameObject go = new GameObject("WindMove1_WorldSpacePool");
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            go.transform.localScale = Vector3.one;
            poolContainer = go.transform;
        }
    }
}
