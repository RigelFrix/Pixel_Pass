using System.Collections.Generic;
using EtherealStar.Combat;
using EtherealStar.Diagnostics;
using UnityEngine;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Reusable, pooled World-Space orchestrator for <c>VFX_AnimeRadialWindWave.prefab</c>
    /// (2D-Strip-to-3D flared anime wind-tear &amp; air-dust shock collar).
    ///
    /// Supports both full-scale explosive takeoff bursts (<c>xzScale = 1.0, yScale = 1.0</c>)
    /// and compact flatter landing brake collars (<c>xzScale = 0.72, yScale = 0.60</c>),
    /// automatically raycasting onto the walkable floor beneath the actor while ignoring dynamic
    /// character colliders.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/VFX/Radial Wind Wave Runner")]
    public sealed class RadialWindWaveRunner : MonoBehaviour
    {
        public const string InnerFastChildName = "PS_SmokeRing_InnerFast";
        public const string OuterHeavyChildName = "PS_SmokeRing_OuterHeavy";

        [Header("Authored Prefab")]
        [SerializeField] private GameObject radialWindWavePrefab;

        [Header("Pooling & Vertical Blitz/Punch Alignment")]
        [SerializeField, Range(1, 10)] private int maxPoolSize = 6;
        [SerializeField] private LayerMask groundLayers = (1 << 0) | (1 << 3);
        [SerializeField, Min(0f)] private float torsoHeightOffset = 1.12f;
        [SerializeField, Range(-0.5f, 1.5f)] private float forwardOriginOffset = 0.25f;
        [SerializeField, Min(0.3f)] private float fallbackRecycleSec = 0.85f;

        private sealed class WaveSlot
        {
            public GameObject Root;
            public ParticleSystem[] ParticleSystems;
            public bool InUse;
            public float Age;
        }

        private readonly List<WaveSlot> pool = new(6);
        private readonly RaycastHit[] floorHits = new RaycastHit[12];
        private Transform poolContainer;
        private Mesh runtimeVerticalFallbackMesh;
        private int totalTriggeredCount;

        public GameObject RadialWindWavePrefab
        {
            get => radialWindWavePrefab;
            set => radialWindWavePrefab = value;
        }

        public int PooledInstanceCount => pool.Count;
        public int ActiveInstanceCount => CountActive();
        public int TotalTriggeredCount => totalTriggeredCount;
        public float FallbackRecycleSec => fallbackRecycleSec;
        public Vector3 LastSpawnPosition { get; private set; }
        public Quaternion LastSpawnRotation { get; private set; }
        public Vector3 LastSpawnScale { get; private set; }

        public void Configure(GameObject prefab, LayerMask? floorMask = null)
        {
            if (prefab != null) radialWindWavePrefab = prefab;
            if (floorMask.HasValue) groundLayers = floorMask.Value;
        }

        private void OnDisable() => RecycleAll();

        private void OnDestroy()
        {
            if (poolContainer != null)
            {
                if (Application.isPlaying) Destroy(poolContainer.gameObject);
                else DestroyImmediate(poolContainer.gameObject);
                poolContainer = null;
            }
            if (runtimeVerticalFallbackMesh != null)
            {
                if (Application.isPlaying) Destroy(runtimeVerticalFallbackMesh);
                else DestroyImmediate(runtimeVerticalFallbackMesh);
                runtimeVerticalFallbackMesh = null;
            }
            pool.Clear();
        }

        private void Update() => Step(Time.deltaTime);

        /// <summary>
        /// Triggers a VERTICAL 3D anime radial wind wave centered at actor torso height above the
        /// sampled floor, oriented perpendicular to <paramref name="facingForward"/>.
        /// Set <paramref name="flareBackward"/> = <c>true</c> for explosive speed-blitz takeoff
        /// (narrow leading pressure lip at launch front, wide jagged wind-tear skirt flaring BACKWARD
        /// away from the travel direction like a supersonic Mach cone), or <c>false</c> for landing
        /// brake discharge and forward punch shockwaves (flaring FORWARD along the strike axis).
        /// </summary>
        public bool TriggerWave(
            Vector3 worldFeetOrigin,
            Vector3 facingForward,
            float ringRadiusScale = 1f,
            float axialDepthScale = 1f,
            Transform ignoreColliderRoot = null,
            bool flareBackward = false,
            float? forwardOffsetOverride = null)
        {
            Vector3 flatFwd = new Vector3(facingForward.x, 0f, facingForward.z);
            if (flatFwd.sqrMagnitude < 1e-5f) flatFwd = Vector3.forward;
            flatFwd.Normalize();

            Vector3 floorPos = worldFeetOrigin;
            if (TrySampleFloor(worldFeetOrigin, ignoreColliderRoot, out Vector3 sampledPos, out _))
            {
                floorPos = sampledPos;
            }

            float fwdOffset = forwardOffsetOverride ?? forwardOriginOffset;
            Vector3 centerPos = floorPos + Vector3.up * torsoHeightOffset + flatFwd * fwdOffset;
            return TriggerVerticalWaveAtPoint(centerPos, flatFwd, ringRadiusScale, axialDepthScale, flareBackward);
        }

        /// <summary>
        /// Triggers a VERTICAL 3D anime radial wind wave centered directly at an exact world-space
        /// impact/contact point, oriented strictly perpendicular to <paramref name="travelAxis"/>.
        /// When <paramref name="flareBackward"/> is <c>true</c>, local <c>+Z</c> (the wide flared
        /// wind-tear skirt) points along <c>-travelAxis</c>; otherwise it flares along <c>+travelAxis</c>.
        /// </summary>
        public bool TriggerVerticalWaveAtPoint(
            Vector3 worldCenterPos,
            Vector3 travelAxis,
            float ringRadiusScale = 1f,
            float axialDepthScale = 1f,
            bool flareBackward = false)
        {
            if (radialWindWavePrefab == null)
            {
                Debug.LogWarning("[RadialWindWaveRunner] Prefab is missing. Run Tools -> Ethereal Star -> VFX -> Setup Radial Wind Wave VFX.", this);
                return false;
            }

            Vector3 axis = travelAxis.sqrMagnitude > 1e-5f ? travelAxis.normalized : Vector3.forward;
            Vector3 coneAxis = flareBackward ? -axis : axis;
            Vector3 refUp = Mathf.Abs(Vector3.Dot(coneAxis, Vector3.up)) > 0.92f ? Vector3.forward : Vector3.up;

            WaveSlot slot = AcquireSlot();
            if (slot == null) return false;

            float sRad = Mathf.Clamp(ringRadiusScale, 0.25f, 3.5f);
            float sAxial = Mathf.Clamp(axialDepthScale, 0.20f, 3.0f);
            Quaternion spawnRot = Quaternion.LookRotation(coneAxis, refUp);
            Vector3 spawnScale = new Vector3(sRad, sRad, sAxial);

            slot.Root.transform.SetPositionAndRotation(worldCenterPos, spawnRot);
            slot.Root.transform.localScale = spawnScale;
            slot.Root.SetActive(true);
            slot.InUse = true;
            slot.Age = 0f;

            for (int i = 0; i < slot.ParticleSystems.Length; i++)
            {
                ParticleSystem ps = slot.ParticleSystems[i];
                if (ps == null) continue;
                ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                ps.Clear(false);
                ps.Play(false);
            }

            totalTriggeredCount++;
            LastSpawnPosition = worldCenterPos;
            LastSpawnRotation = spawnRot;
            LastSpawnScale = spawnScale;

            DevLog.Event(
                "VFX",
                "RadialWindWave",
                $"pos={worldCenterPos:F2} travel={axis:F2} cone={coneAxis:F2} flareBack={flareBackward} scale=({sRad:F2},{sRad:F2},{sAxial:F2}) active={ActiveInstanceCount}/{PooledInstanceCount}");

            return true;
        }

        public void Step(float deltaTime)
        {
            if (deltaTime < 0f) return;

            for (int i = 0; i < pool.Count; i++)
            {
                WaveSlot slot = pool[i];
                if (!slot.InUse) continue;

                slot.Age += deltaTime;
                bool anyAlive = false;
                for (int p = 0; p < slot.ParticleSystems.Length; p++)
                {
                    if (slot.ParticleSystems[p] != null && slot.ParticleSystems[p].IsAlive(false))
                    {
                        anyAlive = true;
                        break;
                    }
                }

                if ((!anyAlive && slot.Age > 0.12f) || slot.Age >= fallbackRecycleSec)
                {
                    RecycleSlot(slot);
                }
            }
        }

        public void RecycleAll()
        {
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i].InUse) RecycleSlot(pool[i]);
            }
        }

        private bool TrySampleFloor(Vector3 probe, Transform ignoreRoot, out Vector3 hitPos, out Vector3 hitNormal)
        {
            int count = Physics.RaycastNonAlloc(probe + Vector3.up * 1.4f, Vector3.down, floorHits, 4.5f, groundLayers, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            int bestIdx = -1;

            for (int i = 0; i < count; i++)
            {
                Collider col = floorHits[i].collider;
                if (col == null) continue;
                if (ignoreRoot != null && (col.transform == ignoreRoot || col.transform.IsChildOf(ignoreRoot))) continue;
                if (col is CharacterController ||
                    col.GetComponentInParent<ICombatTarget>() != null ||
                    col.GetComponentInParent<ICombatImpactReceiver>() != null)
                {
                    continue;
                }
                if (floorHits[i].normal.y < 0.45f) continue;
                if (floorHits[i].distance < bestDist)
                {
                    bestDist = floorHits[i].distance;
                    bestIdx = i;
                }
            }

            if (bestIdx >= 0)
            {
                hitPos = floorHits[bestIdx].point;
                hitNormal = floorHits[bestIdx].normal.sqrMagnitude > 1e-5f ? floorHits[bestIdx].normal.normalized : Vector3.up;
                return true;
            }

            hitPos = probe;
            hitNormal = Vector3.up;
            return false;
        }

        private WaveSlot AcquireSlot()
        {
            for (int i = 0; i < pool.Count; i++)
            {
                if (!pool[i].InUse) return pool[i];
            }

            if (pool.Count < Mathf.Max(1, maxPoolSize))
            {
                EnsurePoolContainer();
                GameObject inst = Instantiate(radialWindWavePrefab, poolContainer);
                inst.name = $"{radialWindWavePrefab.name}_Pooled_{pool.Count:D2}";
                inst.SetActive(false);

                ParticleSystem[] systems = inst.GetComponentsInChildren<ParticleSystem>(true);
                EnsureVerticalRuntimeSafety(systems);

                WaveSlot created = new()
                {
                    Root = inst,
                    ParticleSystems = systems,
                };
                pool.Add(created);
                return created;
            }

            WaveSlot oldest = pool[0];
            for (int i = 1; i < pool.Count; i++)
            {
                if (pool[i].Age > oldest.Age) oldest = pool[i];
            }
            RecycleSlot(oldest);
            return oldest;
        }

        private static void RecycleSlot(WaveSlot slot)
        {
            slot.InUse = false;
            slot.Age = 0f;
            for (int i = 0; i < slot.ParticleSystems.Length; i++)
            {
                ParticleSystem ps = slot.ParticleSystems[i];
                if (ps != null)
                {
                    ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                    ps.Clear(false);
                }
            }
            if (slot.Root != null) slot.Root.SetActive(false);
        }

        private int CountActive()
        {
            int c = 0;
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i].InUse) c++;
            }
            return c;
        }

        private void EnsureVerticalRuntimeSafety(ParticleSystem[] systems)
        {
            if (systems == null) return;
            for (int i = 0; i < systems.Length; i++)
            {
                ParticleSystem ps = systems[i];
                if (ps == null) continue;

                ParticleSystem.MainModule main = ps.main;
                if (main.simulationSpace != ParticleSystemSimulationSpace.Local)
                {
                    main.simulationSpace = ParticleSystemSimulationSpace.Local;
                }

                ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
                if (psr != null && psr.renderMode == ParticleSystemRenderMode.Mesh)
                {
                    psr.alignment = ParticleSystemRenderSpace.Local;
                    psr.enableGPUInstancing = false;
                    // Guard against any stale horizontal mesh, Float32 mesh.colors (Shuriken cobalt-blue bug),
                    // or legacy inverted-Z vertical mesh (v5 opened forward instead of trailing backward).
                    bool hasCorruptFloatColors = psr.mesh != null && psr.mesh.colors != null && psr.mesh.colors.Length > 0;
                    bool isHorizontal = psr.mesh == null || IsHorizontalRingMesh(psr.mesh);
                    bool isInvertedZ = !isHorizontal && IsInvertedVerticalConeMesh(psr.mesh);
                    if (isHorizontal || hasCorruptFloatColors || isInvertedZ)
                    {
                        if (runtimeVerticalFallbackMesh == null)
                        {
                            runtimeVerticalFallbackMesh = RadialStripRingMeshBuilder.BuildVerticalFlaredRingMesh(
                                meshName: "SM_RadialWindWaveRing_Vertical_RuntimeFallback");
                        }
                        psr.mesh = runtimeVerticalFallbackMesh;
                        if (isHorizontal)
                        {
                            main.startRotationX = 0f;
                            main.startRotationY = 0f;
                            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                            ParticleSystem.MinMaxCurve oldY = main.startSizeY;
                            main.startSizeY = main.startSizeX;
                            main.startSizeZ = oldY;
                        }
                    }
                }
            }
        }

        private static bool IsInvertedVerticalConeMesh(Mesh mesh)
        {
            if (mesh == null || !mesh.isReadable) return false;
            Vector3[] verts = mesh.vertices;
            // Aerodynamic Mach-cone contract: V=0 (narrow cutting lip, index 0) must sit strictly ahead (+Z) of V=1 (wide trailing tail, last vertex)
            return verts != null && verts.Length >= 2 && verts[0].z <= verts[verts.Length - 1].z;
        }

        private static bool IsHorizontalRingMesh(Mesh mesh)
        {
            if (mesh == null) return true;
            if (!string.IsNullOrEmpty(mesh.name) && mesh.name.IndexOf("Vertical", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return false;
            }
            // Horizontal mesh has bounds center (0, 0.52, 0) & size (4.0, 2.2, 4.0); vertical mesh has center (0, 0, 0.52) & size (4.0, 4.0, 2.2)
            return mesh.bounds.size.y < mesh.bounds.size.z * 0.85f;
        }

        private void EnsurePoolContainer()
        {
            if (poolContainer != null) return;
            GameObject go = new("RadialWindWave_WorldSpacePool");
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            go.transform.localScale = Vector3.one;
            poolContainer = go.transform;
        }
    }
}
