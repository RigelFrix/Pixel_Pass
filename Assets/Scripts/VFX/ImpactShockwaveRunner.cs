using System.Collections.Generic;
using EtherealStar.CameraRig;
using EtherealStar.Diagnostics;
using EtherealStar.ScreenImpact;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Reusable, zero-GC pooled orchestrator for Pixel_Pass's 9-layer Anime Impact Shockwave VFX
    /// (<c>VFX_ImpactShockwave.prefab</c>) plus its transient URP Chromatic Aberration impulse
    /// and optional 1-2 frame B&amp;W snap via the existing <see cref="ScreenImpactDirector"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(260)]
    [AddComponentMenu("Ethereal Star/VFX/Impact Shockwave Runner")]
    public sealed class ImpactShockwaveRunner : MonoBehaviour
    {
        public const string FlashChildName = "PS_01_Flash";
        public const string HitCoreChildName = "PS_02_HitCore";
        public const string InkEdgeChildName = "PS_03_InkEdge";
        public const string WhiteRingChildName = "PS_04_WhiteRing";
        public const string LeadingEdgeChildName = "PS_05_LeadingEdge";
        public const string ImpactLinesChildName = "PS_06_ImpactLines";
        public const string InkLinesChildName = "PS_07_InkLines";
        public const string WhiteChipsChildName = "PS_08_WhiteChips";
        public const string TwinklesChildName = "PS_09_Twinkles";

        private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
        private static readonly int MidColorId = Shader.PropertyToID("_MidColor");
        private static readonly int OuterTintId = Shader.PropertyToID("_OuterTint");
        private static readonly int InnerTintId = Shader.PropertyToID("_InnerTint");
        private static readonly int ChromaticSplitId = Shader.PropertyToID("_ChromaticSplit");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int ZTestId = Shader.PropertyToID("_ZTest");
        private static readonly int DepthFadeId = Shader.PropertyToID("_DepthFade");

        [Header("Authored Prefab and Default Preset")]
        [SerializeField] private GameObject shockwavePrefab;
        [SerializeField] private ImpactShockwavePreset defaultPreset;

        [Header("Pooling and Post Process Hooks")]
        [SerializeField, Range(1, 16)] private int maxPoolSize = 6;
        [SerializeField] private bool enableChromaticAberrationPulse = true;
        [SerializeField] private bool enableScreenImpactFrame = true;
        [SerializeField] private float chromaticVolumePriority = 95f;
        [SerializeField] private ScreenImpactDirector screenImpactDirector = null;

        private sealed class ShockwaveSlot
        {
            public GameObject Root;
            public ParticleSystem[] Systems;
            public ParticleSystemRenderer[] Renderers;
            public int[] SystemKinds; // 0=WhiteSprite, 1=InkSprite, 2=InkRing, 3=WhiteRing, 4=LeadingRing
            public MaterialPropertyBlock[] Blocks;
            public bool InUse;
            public float Age;
            public float MaxLifetime;
            public bool TrackScreenPlane;
            public Transform TargetAnchor;
            public Vector3 AnchorLocalPos;
            public Vector3 AnchorWorldPos;
            public float SurfaceOffset;
        }

        private struct PendingScreenImpact
        {
            public bool Pending;
            public float Countdown;
            public ScreenImpactPreset Preset;
            public Vector3 WorldPos;
            public Vector3 ImpactDir;
        }

        private readonly List<ShockwaveSlot> pool = new List<ShockwaveSlot>(6);
        private Transform poolContainer;
        private ImpactShockwavePreset runtimeFallbackPreset;

        private Volume chromaticVolume;
        private VolumeProfile chromaticProfile;
        private ChromaticAberration chromaticOverride;
        private bool caPulseActive;
        private float caElapsed;
        private float caPeakIntensity;
        private float caPeakTime;
        private float caEndTime;

        private PendingScreenImpact pendingImpactFrame;

        public GameObject ShockwavePrefab
        {
            get => shockwavePrefab;
            set => shockwavePrefab = value;
        }

        public ImpactShockwavePreset DefaultPreset
        {
            get => defaultPreset;
            set => defaultPreset = value;
        }

        public int PooledInstanceCount => pool.Count;
        public int ActiveInstanceCount => CountActiveSlots();
        public int TotalPlayedCount { get; private set; }
        public Vector3 LastPlayedPosition { get; private set; }
        public float LastPlayedScale { get; private set; }
        public float CurrentChromaticIntensity => caPulseActive && chromaticOverride != null ? chromaticOverride.intensity.value : 0f;

        private void OnDisable()
        {
            RecycleAll();
        }

        private void OnDestroy()
        {
            RecycleAll();

            if (poolContainer != null)
            {
                if (Application.isPlaying) Destroy(poolContainer.gameObject);
                else DestroyImmediate(poolContainer.gameObject);
                poolContainer = null;
            }

            if (chromaticVolume != null)
            {
                if (Application.isPlaying) Destroy(chromaticVolume.gameObject);
                else DestroyImmediate(chromaticVolume.gameObject);
                chromaticVolume = null;
            }

            if (chromaticProfile != null)
            {
                if (Application.isPlaying) Destroy(chromaticProfile);
                else DestroyImmediate(chromaticProfile);
                chromaticProfile = null;
            }

            if (runtimeFallbackPreset != null)
            {
                if (Application.isPlaying) Destroy(runtimeFallbackPreset);
                else DestroyImmediate(runtimeFallbackPreset);
                runtimeFallbackPreset = null;
            }

            pool.Clear();
        }

        private void LateUpdate()
        {
            Step(Time.deltaTime);
        }

        /// <summary>
        /// Spawns one pooled 9-layer Impact Shockwave at <paramref name="worldPosition"/> oriented
        /// cleanly according to <paramref name="preset"/> (default: flat on screen at the struck target area).
        /// </summary>
        public bool Play(
            Vector3 worldPosition,
            Vector3 surfaceNormal,
            Vector3 impactDirection,
            ImpactShockwavePreset preset = null,
            float scaleMultiplier = 1f,
            Transform targetAnchor = null)
        {
            if (shockwavePrefab == null)
            {
                Debug.LogWarning("[ImpactShockwaveRunner] Shockwave prefab is unassigned. Run Tools -> Ethereal Star -> VFX -> Setup Impact Shockwave VFX.", this);
                return false;
            }

            ImpactShockwavePreset activePreset = preset != null ? preset : ResolveDefaultPreset();
            float finalScale = Mathf.Clamp(activePreset.WorldScale * Mathf.Max(0.25f, scaleMultiplier), 0.25f, 4.0f);

            Vector3 dir = impactDirection.sqrMagnitude > 1e-4f ? impactDirection.normalized : Vector3.forward;
            Vector3 normal = surfaceNormal.sqrMagnitude > 1e-4f ? surfaceNormal.normalized : -dir;
            Camera activeCam = ResolveActiveCamera();
            bool screenBillboard = activePreset.OrientationMode == ImpactShockwaveOrientationMode.CameraBillboard;

            Vector3 resolvedAxis = ResolveOrientationAxis(worldPosition, normal, activePreset, activeCam);
            float offsetMeters = activePreset.RenderOnTopOfTarget ? 0f : (activePreset.ContactSurfaceOffset * Mathf.Min(finalScale, 1.5f));
            Vector3 spawnPos = worldPosition + resolvedAxis * offsetMeters;
            Quaternion spawnRot = screenBillboard && activeCam != null
                ? ComputeScreenPlaneRotation(activeCam)
                : ComputePlaneRotation(resolvedAxis);

            ShockwaveSlot slot = AcquireSlot();
            if (slot == null)
                return false;

            slot.InUse = true;
            slot.Age = 0f;
            slot.TrackScreenPlane = screenBillboard;
            slot.SurfaceOffset = offsetMeters;
            slot.AnchorWorldPos = worldPosition;
            if (activePreset.AnchorToTargetHitArea && targetAnchor != null && targetAnchor.gameObject.activeInHierarchy)
            {
                slot.TargetAnchor = targetAnchor;
                slot.AnchorLocalPos = targetAnchor.InverseTransformPoint(worldPosition);
            }
            else
            {
                slot.TargetAnchor = null;
                slot.AnchorLocalPos = Vector3.zero;
            }

            slot.Root.transform.SetPositionAndRotation(spawnPos, spawnRot);
            slot.Root.transform.localScale = Vector3.one * finalScale;
            slot.Root.SetActive(true);

            ApplyPresetVisuals(slot, activePreset);

            for (int i = 0; i < slot.Systems.Length; i++)
            {
                ParticleSystem ps = slot.Systems[i];
                if (ps == null) continue;
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                ps.Clear(true);
                ps.Play(true);
            }

            // Trigger radial Chromatic Aberration envelope matching ParticleFX Studio (0 -> peak @0.05s -> 0 @0.33s)
            if (enableChromaticAberrationPulse && activePreset.ChromaticPulseIntensity > 0.005f)
            {
                TriggerChromaticPulse(
                    activePreset.ChromaticPulseIntensity,
                    activePreset.ChromaticPulsePeakTimeSec,
                    activePreset.ChromaticPulseEndTimeSec);
            }

            // Optional 1-2 frame B&W inverted snap through existing ScreenImpactDirector
            if (enableScreenImpactFrame && activePreset.UseScreenImpactFrame && activePreset.ScreenImpactPreset != null)
            {
                float delay = Mathf.Max(0f, activePreset.ScreenImpactDelaySec);
                if (delay <= 0.001f)
                {
                    FireScreenImpactSnap(activePreset.ScreenImpactPreset, spawnPos, dir);
                }
                else
                {
                    pendingImpactFrame = new PendingScreenImpact
                    {
                        Pending = true,
                        Countdown = delay,
                        Preset = activePreset.ScreenImpactPreset,
                        WorldPos = spawnPos,
                        ImpactDir = dir
                    };
                }
            }

            // Subtle camera shake accent
            CameraImpulseFeedback impulse = CameraImpulseFeedback.Active;
            if (impulse != null)
            {
                if (activePreset.CameraShakeStrength > 0.001f)
                    impulse.AddShake(activePreset.CameraShakeStrength);
                if (activePreset.CameraVerticalImpulse > 0.001f)
                    impulse.AddVerticalImpact(activePreset.CameraVerticalImpulse);
            }

            TotalPlayedCount++;
            LastPlayedPosition = spawnPos;
            LastPlayedScale = finalScale;

            DevLog.Event("ImpactShockwave", "Play",
                $"preset={activePreset.name} pos=({spawnPos.x:F2},{spawnPos.y:F2},{spawnPos.z:F2}) scale={finalScale:F2} ca={activePreset.ChromaticPulseIntensity:F2} snap={activePreset.UseScreenImpactFrame}");
            return true;
        }

        /// <summary>Deterministic simulation step (also callable directly from EditMode unit tests).</summary>
        public void Step(float dt)
        {
            if (dt < 0f) return;

            // 1. Delayed 1-2 frame B&W ScreenImpact snap
            if (pendingImpactFrame.Pending)
            {
                pendingImpactFrame.Countdown -= dt;
                if (pendingImpactFrame.Countdown <= 0f)
                {
                    pendingImpactFrame.Pending = false;
                    if (pendingImpactFrame.Preset != null)
                    {
                        FireScreenImpactSnap(pendingImpactFrame.Preset, pendingImpactFrame.WorldPos, pendingImpactFrame.ImpactDir);
                    }
                }
            }

            // 2. Transient URP Chromatic Aberration pulse envelope
            if (caPulseActive)
            {
                caElapsed += dt;
                float val = EvaluateChromaticEnvelope(caElapsed, caPeakIntensity, caPeakTime, caEndTime);
                if (caElapsed >= caEndTime || val <= 0.0005f && caElapsed > caPeakTime)
                {
                    caPulseActive = false;
                    SetChromaticVolumeValues(0f, 0f);
                }
                else
                {
                    SetChromaticVolumeValues(1f, val);
                }
            }

            // 3. Keep active screen-aligned hit-contact slots pinned to the struck target area & camera plane, then recycle when done
            Camera activeCam = ResolveActiveCamera();
            for (int i = 0; i < pool.Count; i++)
            {
                ShockwaveSlot slot = pool[i];
                if (!slot.InUse) continue;

                slot.Age += dt;

                if (slot.TargetAnchor != null)
                {
                    if (slot.TargetAnchor.gameObject.activeInHierarchy)
                    {
                        slot.AnchorWorldPos = slot.TargetAnchor.TransformPoint(slot.AnchorLocalPos);
                    }
                    else
                    {
                        slot.TargetAnchor = null;
                    }
                }

                if (slot.Root != null)
                {
                    if (slot.TrackScreenPlane && activeCam != null)
                    {
                        Quaternion screenRot = ComputeScreenPlaneRotation(activeCam);
                        Vector3 pos = slot.AnchorWorldPos + (screenRot * Vector3.forward) * slot.SurfaceOffset;
                        slot.Root.transform.SetPositionAndRotation(pos, screenRot);
                    }
                    else if (slot.TargetAnchor != null)
                    {
                        slot.Root.transform.position = slot.AnchorWorldPos + slot.Root.transform.forward * slot.SurfaceOffset;
                    }
                }

                bool anyAlive = false;
                if (slot.Age < slot.MaxLifetime)
                {
                    for (int p = 0; p < slot.Systems.Length; p++)
                    {
                        ParticleSystem ps = slot.Systems[p];
                        if (ps != null && ps.IsAlive(true))
                        {
                            anyAlive = true;
                            break;
                        }
                    }
                }

                if (!anyAlive && slot.Age >= 0.12f)
                {
                    RecycleSlot(slot);
                }
            }
        }

        public void RecycleAll()
        {
            pendingImpactFrame.Pending = false;
            caPulseActive = false;
            SetChromaticVolumeValues(0f, 0f);
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i].InUse)
                    RecycleSlot(pool[i]);
            }
        }

        public static float EvaluateChromaticEnvelope(float elapsed, float peakIntensity, float peakTime, float endTime)
        {
            const float startHold = 0.01f;
            if (elapsed <= startHold || peakIntensity <= 0f)
                return 0f;

            float safePeak = Mathf.Max(startHold + 0.01f, peakTime);
            float safeEnd = Mathf.Max(safePeak + 0.02f, endTime);

            if (elapsed <= safePeak)
            {
                float u = Mathf.Clamp01((elapsed - startHold) / (safePeak - startHold));
                return peakIntensity * u;
            }

            if (elapsed < safeEnd)
            {
                float u = Mathf.Clamp01((elapsed - safePeak) / (safeEnd - safePeak));
                return peakIntensity * (1f - u);
            }

            return 0f;
        }

        private void TriggerChromaticPulse(float peak, float peakSec, float endSec)
        {
            EnsureChromaticVolume();
            caPeakIntensity = Mathf.Max(caPulseActive ? CurrentChromaticIntensity : 0f, Mathf.Clamp01(peak));
            caPeakTime = Mathf.Max(0.02f, peakSec);
            caEndTime = Mathf.Max(caPeakTime + 0.05f, endSec);
            caElapsed = 0.012f; // jump straight into rising edge on hit frame
            caPulseActive = true;
            SetChromaticVolumeValues(1f, EvaluateChromaticEnvelope(caElapsed, caPeakIntensity, caPeakTime, caEndTime));
        }

        private void EnsureChromaticVolume()
        {
            if (chromaticVolume != null && chromaticOverride != null)
                return;

            GameObject volGo = new GameObject("ImpactShockwave_ChromaticVolume");
            volGo.hideFlags = HideFlags.DontSave;
            volGo.transform.SetParent(transform, false);

            chromaticVolume = volGo.AddComponent<Volume>();
            chromaticVolume.isGlobal = true;
            chromaticVolume.priority = chromaticVolumePriority;
            chromaticVolume.weight = 0f;

            chromaticProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            chromaticProfile.name = "Runtime_ImpactShockwave_CA";
            chromaticOverride = chromaticProfile.Add<ChromaticAberration>(overrides: true);
            chromaticOverride.intensity.overrideState = true;
            chromaticOverride.intensity.value = 0f;
            chromaticVolume.sharedProfile = chromaticProfile;
        }

        private void SetChromaticVolumeValues(float weight, float intensity)
        {
            if (chromaticVolume != null)
                chromaticVolume.weight = weight;
            if (chromaticOverride != null)
                chromaticOverride.intensity.value = intensity;
        }

        private void FireScreenImpactSnap(ScreenImpactPreset preset, Vector3 worldPos, Vector3 impactDir)
        {
            ScreenImpactDirector director = screenImpactDirector != null ? screenImpactDirector : ScreenImpactDirector.Active;
            if (director == null)
                director = FindAnyObjectByType<ScreenImpactDirector>();
            if (director == null || preset == null)
                return;

            ScreenImpactRequest req = preset.CreateDirectionalRequest(worldPos, impactDir);
            director.Play(req);
        }

        private ImpactShockwavePreset ResolveDefaultPreset()
        {
            if (defaultPreset != null) return defaultPreset;
            if (runtimeFallbackPreset == null)
                runtimeFallbackPreset = ImpactShockwavePreset.CreateRuntimeMediumHit();
            return runtimeFallbackPreset;
        }

        private Vector3 ResolveOrientationAxis(Vector3 worldPos, Vector3 surfaceNormal, ImpactShockwavePreset preset, Camera activeCam)
        {
            Vector3 toCam = activeCam != null
                ? (activeCam.transform.position - worldPos)
                : Vector3.up;
            if (activeCam != null && activeCam.orthographic)
            {
                // For orthographic cameras, view direction is constant (-cam.forward) across the viewport
                toCam = -activeCam.transform.forward;
            }
            if (toCam.sqrMagnitude < 1e-4f) toCam = Vector3.up;
            else toCam.Normalize();

            if (preset.OrientationMode == ImpactShockwaveOrientationMode.CameraBillboard)
                return toCam;

            if (preset.OrientationMode == ImpactShockwaveOrientationMode.GroundAligned)
                return surfaceNormal.sqrMagnitude > 1e-4f ? surfaceNormal.normalized : Vector3.up;

            // ContactPlane: preserve 3D hit orientation while slerping toward camera so the ring never goes thin edge-on
            Vector3 n = surfaceNormal.sqrMagnitude > 1e-4f ? surfaceNormal.normalized : toCam;
            if (Vector3.Dot(n, toCam) < 0f) n = -n;
            Vector3 biased = Vector3.Slerp(n, toCam, Mathf.Clamp01(preset.CameraAngleBias));
            return biased.sqrMagnitude > 1e-4f ? biased.normalized : toCam;
        }

        private static Quaternion ComputeScreenPlaneRotation(Camera activeCam)
        {
            Vector3 fwd = -activeCam.transform.forward;
            Vector3 up = activeCam.transform.up;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.back;
            if (up.sqrMagnitude < 1e-4f) up = Vector3.up;
            return Quaternion.LookRotation(fwd.normalized, up.normalized);
        }

        private static Quaternion ComputePlaneRotation(Vector3 planeNormal)
        {
            Vector3 fwd = planeNormal.sqrMagnitude > 1e-4f ? planeNormal.normalized : Vector3.forward;
            Vector3 upRef = Mathf.Abs(Vector3.Dot(fwd, Vector3.up)) > 0.94f ? Vector3.right : Vector3.up;
            return Quaternion.LookRotation(fwd, upRef);
        }

        private static Camera ResolveActiveCamera()
        {
            if (GameCameraController.Active != null && GameCameraController.Active.DrivenCamera != null)
                return GameCameraController.Active.DrivenCamera;
            if (Camera.main != null)
                return Camera.main;
            return Camera.allCamerasCount > 0 ? Camera.allCameras[0] : null;
        }

        private void ApplyPresetVisuals(ShockwaveSlot slot, ImpactShockwavePreset preset)
        {
            float zTestVal = preset.RenderOnTopOfTarget ? (float)CompareFunction.Always : (float)CompareFunction.LessEqual;
            for (int i = 0; i < slot.Renderers.Length; i++)
            {
                ParticleSystemRenderer psr = slot.Renderers[i];
                if (psr == null) continue;
                MaterialPropertyBlock mpb = slot.Blocks[i];
                mpb.Clear();
                mpb.SetFloat(ZTestId, zTestVal);
                if (preset.RenderOnTopOfTarget)
                {
                    mpb.SetFloat(DepthFadeId, 0f);
                }

                switch (slot.SystemKinds[i])
                {
                    case 0: // WhiteSprite (Flash, HitCore, ImpactLines, WhiteChips, Twinkles)
                        mpb.SetColor(ColorId, preset.CoreColor);
                        break;
                    case 1: // InkSprite (InkLines)
                        mpb.SetColor(ColorId, preset.InkColor);
                        break;
                    case 2: // InkRing (PS_03_InkEdge)
                        mpb.SetColor(CoreColorId, preset.InkColor);
                        break;
                    case 3: // WhiteRing (PS_04_WhiteRing)
                        mpb.SetColor(CoreColorId, preset.CoreColor);
                        mpb.SetColor(MidColorId, preset.RingBodyColor);
                        break;
                    case 4: // LeadingRing (PS_05_LeadingEdge)
                        mpb.SetColor(CoreColorId, preset.CoreColor);
                        mpb.SetColor(OuterTintId, preset.OuterSpectralTint);
                        mpb.SetColor(InnerTintId, preset.InnerSpectralTint);
                        mpb.SetFloat(ChromaticSplitId, preset.ChromaticRimStrength);
                        break;
                }

                psr.SetPropertyBlock(mpb);
            }
        }

        private ShockwaveSlot AcquireSlot()
        {
            for (int i = 0; i < pool.Count; i++)
            {
                if (!pool[i].InUse) return pool[i];
            }

            if (pool.Count < Mathf.Max(1, maxPoolSize))
            {
                ShockwaveSlot created = CreateSlot();
                pool.Add(created);
                return created;
            }

            // Steal oldest slot when saturated
            ShockwaveSlot oldest = pool[0];
            for (int i = 1; i < pool.Count; i++)
            {
                if (pool[i].Age > oldest.Age) oldest = pool[i];
            }
            RecycleSlot(oldest);
            return oldest;
        }

        private ShockwaveSlot CreateSlot()
        {
            EnsurePoolContainer();
            GameObject instance = Instantiate(shockwavePrefab, poolContainer);
            instance.name = $"ImpactShockwave_Pool_{pool.Count + 1:D2}";
            instance.SetActive(false);

            ParticleSystem[] systems = instance.GetComponentsInChildren<ParticleSystem>(true);
            ParticleSystemRenderer[] renderers = new ParticleSystemRenderer[systems.Length];
            int[] kinds = new int[systems.Length];
            MaterialPropertyBlock[] blocks = new MaterialPropertyBlock[systems.Length];

            float maxLife = 0.65f;
            for (int i = 0; i < systems.Length; i++)
            {
                ParticleSystem ps = systems[i];
                renderers[i] = ps.GetComponent<ParticleSystemRenderer>();
                blocks[i] = new MaterialPropertyBlock();

                string n = ps.gameObject.name;
                if (n == InkLinesChildName) kinds[i] = 1;
                else if (n == InkEdgeChildName) kinds[i] = 2;
                else if (n == WhiteRingChildName) kinds[i] = 3;
                else if (n == LeadingEdgeChildName) kinds[i] = 4;
                else kinds[i] = 0;

                ParticleSystem.MainModule main = ps.main;
                float est = main.startDelay.constantMax + main.startLifetime.constantMax + 0.15f;
                if (est > maxLife) maxLife = est;
            }

            return new ShockwaveSlot
            {
                Root = instance,
                Systems = systems,
                Renderers = renderers,
                SystemKinds = kinds,
                Blocks = blocks,
                InUse = false,
                Age = 0f,
                MaxLifetime = maxLife
            };
        }

        private void RecycleSlot(ShockwaveSlot slot)
        {
            slot.InUse = false;
            slot.Age = 0f;
            slot.TargetAnchor = null;
            slot.TrackScreenPlane = false;
            for (int i = 0; i < slot.Systems.Length; i++)
            {
                if (slot.Systems[i] != null)
                    slot.Systems[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            if (slot.Root != null)
                slot.Root.SetActive(false);
        }

        private void EnsurePoolContainer()
        {
            if (poolContainer != null) return;
            GameObject go = new GameObject("ImpactShockwave_Pool");
            go.hideFlags = HideFlags.DontSave;
            poolContainer = go.transform;
        }

        private int CountActiveSlots()
        {
            int count = 0;
            for (int i = 0; i < pool.Count; i++)
                if (pool[i].InUse) count++;
            return count;
        }
    }
}
