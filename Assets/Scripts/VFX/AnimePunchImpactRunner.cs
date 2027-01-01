using System.Collections.Generic;
using EtherealStar.CameraRig;
using EtherealStar.Diagnostics;
using EtherealStar.ScreenImpact;
using UnityEngine;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Pooled, world-space runtime orchestrator for <c>VFX_AnimePunch_Impact.prefab</c>,
    /// reproducing the synchronized transparent-wind refraction &amp; cel-outlined radial punch shockwave
    /// layers from the Anime Punch VFX spec (Plates 1-3):
    ///   1. Type A Radial Screen-Space Refraction Shockwave (_CameraOpaqueTexture warp)
    ///   2. Type A Rising Thermal Air Haze (scrolling noise refraction + subtle mist)
    ///   3. Type B Translucent 360-deg Sweeping Air Swirl (curved ribbon mesh + painted brush streaks)
    ///   4. Staggered Ink-Outlined Asymmetric Radial Wind Rings (perpendicular to punch +Z, isometric cant)
    ///   5. Velocity-Aligned Punch Pierce Needles &amp; Translucent Radial Air-Pressure Streaks
    ///   6. Heavy Finisher Black-Ink &amp; HDR Orange-White 360-deg Spikes (Heavy mode only)
    ///   7. Ground-Aligned Cel-Shaded Dash Wake (raycasted to floorY + 0.03m along travel path)
    ///   8. Optional Screen Impact 2-frame flash via existing <see cref="ScreenImpactDirector"/>
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/VFX/Anime Punch Impact Runner")]
    public sealed class AnimePunchImpactRunner : MonoBehaviour
    {
        public const string NodeShockwaveRefraction = "PS_TransparentWind_Shockwave";
        public const string NodeThermalHaze = "PS_TransparentWind_ThermalHaze";
        public const string NodeAirSwirl = "PS_TranslucentAir_Swirl";
        public const string NodeRadialRings = "PS_RadialWind_Rings";
        public const string NodePierceNeedles = "PS_RadialWind_Streaks";
        public const string NodeAirPressureLines = "PS_RadialWind_AirLines";
        public const string NodeHeavySpikes = "PS_HeavyFinisher_Spikes";
        public const string NodeGroundCelWake = "PS_GroundDash_CelWake";

        private sealed class PooledInstance
        {
            public GameObject Root;
            public Transform Transform;
            public ParticleSystem ShockwaveRefraction;
            public ParticleSystem ThermalHaze;
            public ParticleSystem AirSwirl;
            public ParticleSystem RadialRings;
            public ParticleSystem PierceNeedles;
            public ParticleSystem AirPressureLines;
            public ParticleSystem HeavySpikes;
            public ParticleSystem GroundCelWake;
            public float ReturnAtTime;
            public bool InUse;
        }

        [Header("Prefab & Optional Screen Impact")]
        [SerializeField] private GameObject punchImpactPrefab;
        [SerializeField] private ScreenImpactPreset optionalImpactFramePreset;

        [Header("Placement & Isometric Readability")]
        [SerializeField, Min(0.2f)] private float impactChestHeight = 1.18f;
        [SerializeField, Range(0.0f, 1.8f)] private float forwardContactOffset = 0.85f;
        [SerializeField, Range(0f, 35f)] private float isometricRingCantDeg = 14f;
        [SerializeField, Range(0.01f, 0.08f)] private float groundWakeYOffset = 0.03f;
        [SerializeField] private LayerMask groundLayers = ~0;

        [Header("Independent Layer Switches (Live A/B Inspection)")]
        [SerializeField] private bool enableRefractionShockwave = true;
        [SerializeField] private bool enableThermalHaze = true;
        [SerializeField] private bool enableAirSwirl = true;
        [SerializeField] private bool enableRadialRings = true;
        [SerializeField] private bool enablePierceNeedles = true;
        [SerializeField] private bool enableAirPressureLines = true;
        [SerializeField] private bool enableGroundCelWake = true;
        [SerializeField] private bool enableHeavySpikes = true;
        [SerializeField] private bool enableCameraImpulse = true;

        [Header("Pool Settings")]
        [SerializeField, Range(2, 12)] private int prewarmCount = 4;
        [SerializeField, Min(0.35f)] private float recycleDurationSec = 0.95f;

        private readonly List<PooledInstance> pool = new(8);
        private readonly RaycastHit[] floorHits = new RaycastHit[12];
        private Transform poolContainer;
        private int totalPlayed;

        public GameObject PunchImpactPrefab => punchImpactPrefab;
        public ScreenImpactPreset OptionalImpactFramePreset => optionalImpactFramePreset;
        public int PooledCount => pool.Count;
        public int ActiveCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < pool.Count; i++)
                {
                    if (pool[i].InUse) count++;
                }
                return count;
            }
        }
        public int TotalPlayed => totalPlayed;

        public bool EnableRefractionShockwave { get => enableRefractionShockwave; set => enableRefractionShockwave = value; }
        public bool EnableThermalHaze { get => enableThermalHaze; set => enableThermalHaze = value; }
        public bool EnableAirSwirl { get => enableAirSwirl; set => enableAirSwirl = value; }
        public bool EnableRadialRings { get => enableRadialRings; set => enableRadialRings = value; }
        public bool EnablePierceNeedles { get => enablePierceNeedles; set => enablePierceNeedles = value; }
        public bool EnableAirPressureLines { get => enableAirPressureLines; set => enableAirPressureLines = value; }
        public bool EnableGroundCelWake { get => enableGroundCelWake; set => enableGroundCelWake = value; }
        public bool EnableHeavySpikes { get => enableHeavySpikes; set => enableHeavySpikes = value; }

        public void Configure(GameObject prefab, ScreenImpactPreset impactPreset = null)
        {
            if (prefab != null) punchImpactPrefab = prefab;
            if (impactPreset != null) optionalImpactFramePreset = impactPreset;
        }

        private void Awake()
        {
            EnsurePoolContainer();
            if (Application.isPlaying && punchImpactPrefab != null && pool.Count == 0)
            {
                Prewarm(prewarmCount);
            }
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            for (int i = 0; i < pool.Count; i++)
            {
                PooledInstance inst = pool[i];
                if (!inst.InUse) continue;
                if (now >= inst.ReturnAtTime)
                {
                    RecycleInstance(inst);
                }
            }
        }

        private void OnDestroy()
        {
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i].Root != null)
                {
                    if (Application.isPlaying) Destroy(pool[i].Root);
                    else DestroyImmediate(pool[i].Root);
                }
            }
            pool.Clear();
            if (poolContainer != null)
            {
                if (Application.isPlaying) Destroy(poolContainer.gameObject);
                else DestroyImmediate(poolContainer.gameObject);
                poolContainer = null;
            }
        }

        public void Prewarm(int count)
        {
            if (punchImpactPrefab == null) return;
            EnsurePoolContainer();
            int target = Mathf.Clamp(count, 1, 16);
            while (pool.Count < target)
            {
                pool.Add(CreateInstance());
            }
        }

        /// <summary>
        /// Triggers the complete world-space Anime Punch Impact VFX sequence from a character's
        /// feet origin and punch direction. All particle systems emit in World Space so the
        /// sequence stays cleanly detached once spawned.
        /// </summary>
        public bool PlayFromFeet(
            Vector3 feetWorldPos,
            Vector3 punchDirection,
            Transform ignoreRoot = null,
            bool heavyFinisher = false,
            bool triggerImpactFrame = false,
            float scaleMultiplier = 1f)
        {
            if (punchImpactPrefab == null)
            {
                DevLog.Warn("AnimePunchVfx", "Cannot play: punchImpactPrefab is unassigned.");
                return false;
            }

            Vector3 flatDir = new(punchDirection.x, 0f, punchDirection.z);
            if (flatDir.sqrMagnitude < 1e-4f) flatDir = Vector3.forward;
            flatDir.Normalize();

            float floorY = SampleFloorHeight(feetWorldPos, ignoreRoot);
            Vector3 groundOrigin = new(feetWorldPos.x, floorY + groundWakeYOffset, feetWorldPos.z);
            Vector3 contactWorldPos = new Vector3(feetWorldPos.x, floorY + impactChestHeight, feetWorldPos.z) + flatDir * forwardContactOffset;

            return PlayInternal(groundOrigin, contactWorldPos, flatDir, heavyFinisher, triggerImpactFrame, scaleMultiplier);
        }

        /// <summary>
        /// Triggers the Anime Punch Impact VFX directly at an explicit world-space fist contact point.
        /// </summary>
        public bool PlayAtContact(
            Vector3 contactWorldPos,
            Vector3 punchDirection,
            Transform ignoreRoot = null,
            bool heavyFinisher = false,
            bool triggerImpactFrame = false,
            float scaleMultiplier = 1f)
        {
            if (punchImpactPrefab == null) return false;

            Vector3 flatDir = new(punchDirection.x, 0f, punchDirection.z);
            if (flatDir.sqrMagnitude < 1e-4f) flatDir = Vector3.forward;
            flatDir.Normalize();

            float floorY = SampleFloorHeight(contactWorldPos - flatDir * forwardContactOffset, ignoreRoot);
            Vector3 groundOrigin = new(
                contactWorldPos.x - flatDir.x * forwardContactOffset,
                floorY + groundWakeYOffset,
                contactWorldPos.z - flatDir.z * forwardContactOffset);

            return PlayInternal(groundOrigin, contactWorldPos, flatDir, heavyFinisher, triggerImpactFrame, scaleMultiplier);
        }

        private bool PlayInternal(
            Vector3 groundOrigin,
            Vector3 contactWorldPos,
            Vector3 flatDir,
            bool heavyFinisher,
            bool triggerImpactFrame,
            float scaleMultiplier)
        {
            PooledInstance inst = AcquireInstance();
            if (inst == null) return false;

            float effScale = Mathf.Clamp(scaleMultiplier * (heavyFinisher ? 1.24f : 1.0f), 0.35f, 3.0f);
            Quaternion flatRot = Quaternion.LookRotation(flatDir, Vector3.up);
            // Subtle upward cant so perpendicular radial punch rings read cleanly from angled orthographic cameras
            Quaternion cantedRingRot = flatRot * Quaternion.Euler(-isometricRingCantDeg, 0f, 0f);

            inst.Root.SetActive(true);
            inst.Transform.SetPositionAndRotation(contactWorldPos, flatRot);
            inst.Transform.localScale = Vector3.one * effScale;

            PlayChildSystem(inst.ShockwaveRefraction, enableRefractionShockwave, contactWorldPos, flatRot);
            PlayChildSystem(inst.ThermalHaze, enableThermalHaze, contactWorldPos + flatDir * 0.25f + Vector3.up * 0.15f, Quaternion.identity);
            PlayChildSystem(inst.AirSwirl, enableAirSwirl, groundOrigin + Vector3.up * 0.55f, flatRot);
            PlayChildSystem(inst.RadialRings, enableRadialRings, contactWorldPos, cantedRingRot);
            PlayChildSystem(inst.PierceNeedles, enablePierceNeedles, contactWorldPos - flatDir * 0.20f, flatRot);
            PlayChildSystem(inst.AirPressureLines, enableAirPressureLines, contactWorldPos, flatRot);
            PlayChildSystem(inst.HeavySpikes, heavyFinisher && enableHeavySpikes, contactWorldPos, flatRot);
            PlayChildSystem(inst.GroundCelWake, enableGroundCelWake, groundOrigin, flatRot);

            inst.InUse = true;
            inst.ReturnAtTime = Time.unscaledTime + recycleDurationSec;
            totalPlayed++;

            if (enableCameraImpulse && CameraImpulseFeedback.Active != null)
            {
                CameraImpulseFeedback.Active.AddVerticalImpact(heavyFinisher ? 0.085f : 0.038f);
            }

            if (triggerImpactFrame && optionalImpactFramePreset != null && ScreenImpactDirector.Active != null)
            {
                ScreenImpactDirector.Active.Play(optionalImpactFramePreset, inst.Transform, Vector3.zero);
            }

            DevLog.Event("AnimePunchVfx", heavyFinisher ? "PlayHeavyFinisher" : "PlayStandardPunch",
                $"contact=({contactWorldPos.x:F2},{contactWorldPos.y:F2},{contactWorldPos.z:F2}) dir=({flatDir.x:F2},{flatDir.z:F2}) scale={effScale:F2} impactFrame={triggerImpactFrame}");
            return true;
        }

        private static void PlayChildSystem(ParticleSystem ps, bool enabled, Vector3 worldPos, Quaternion worldRot)
        {
            if (ps == null) return;
            ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (!enabled) return;

            ps.transform.SetPositionAndRotation(worldPos, worldRot);
            ps.Play(false);
        }

        private float SampleFloorHeight(Vector3 refPos, Transform ignoreRoot)
        {
            Vector3 origin = new(refPos.x, refPos.y + 1.6f, refPos.z);
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, floorHits, 6.0f, groundLayers, QueryTriggerInteraction.Ignore);
            float bestY = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = floorHits[i];
                if (hit.collider == null) continue;
                Transform ht = hit.collider.transform;
                if (ignoreRoot != null && (ht == ignoreRoot || ht.IsChildOf(ignoreRoot))) continue;
                if (hit.normal.y < 0.55f) continue;
                if (hit.point.y > bestY) bestY = hit.point.y;
            }
            return bestY > float.NegativeInfinity ? bestY : refPos.y;
        }

        private void EnsurePoolContainer()
        {
            if (poolContainer != null) return;
            GameObject go = new("AnimePunchImpact_Pool");
            poolContainer = go.transform;
            poolContainer.SetParent(transform, false);
        }

        private PooledInstance AcquireInstance()
        {
            EnsurePoolContainer();
            for (int i = 0; i < pool.Count; i++)
            {
                if (!pool[i].InUse) return pool[i];
            }

            if (pool.Count < 16)
            {
                PooledInstance created = CreateInstance();
                pool.Add(created);
                return created;
            }

            // Steal oldest active instance if pool cap is reached
            PooledInstance oldest = pool[0];
            for (int i = 1; i < pool.Count; i++)
            {
                if (pool[i].ReturnAtTime < oldest.ReturnAtTime) oldest = pool[i];
            }
            RecycleInstance(oldest);
            return oldest;
        }

        private PooledInstance CreateInstance()
        {
            GameObject go = Instantiate(punchImpactPrefab, poolContainer);
            go.name = $"{punchImpactPrefab.name}_Pooled_{pool.Count}";
            go.SetActive(false);

            var inst = new PooledInstance
            {
                Root = go,
                Transform = go.transform,
                ShockwaveRefraction = FindChildPs(go.transform, NodeShockwaveRefraction),
                ThermalHaze = FindChildPs(go.transform, NodeThermalHaze),
                AirSwirl = FindChildPs(go.transform, NodeAirSwirl),
                RadialRings = FindChildPs(go.transform, NodeRadialRings),
                PierceNeedles = FindChildPs(go.transform, NodePierceNeedles),
                AirPressureLines = FindChildPs(go.transform, NodeAirPressureLines),
                HeavySpikes = FindChildPs(go.transform, NodeHeavySpikes),
                GroundCelWake = FindChildPs(go.transform, NodeGroundCelWake),
                InUse = false
            };
            return inst;
        }

        private static ParticleSystem FindChildPs(Transform root, string childName)
        {
            Transform t = root.Find(childName);
            return t != null ? t.GetComponent<ParticleSystem>() : null;
        }

        private static void RecycleInstance(PooledInstance inst)
        {
            if (inst == null) return;
            StopAndClear(inst.ShockwaveRefraction);
            StopAndClear(inst.ThermalHaze);
            StopAndClear(inst.AirSwirl);
            StopAndClear(inst.RadialRings);
            StopAndClear(inst.PierceNeedles);
            StopAndClear(inst.AirPressureLines);
            StopAndClear(inst.HeavySpikes);
            StopAndClear(inst.GroundCelWake);
            if (inst.Root != null) inst.Root.SetActive(false);
            inst.InUse = false;
        }

        private static void StopAndClear(ParticleSystem ps)
        {
            if (ps != null) ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }
}
