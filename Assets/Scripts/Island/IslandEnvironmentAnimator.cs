using System.Collections.Generic;
using EtherealStar.Lighting;
using UnityEngine;

namespace EtherealStar.World.Island
{
    /// <summary>
    /// Lightweight runtime animator for the migrated RigelFrix Island scene:
    /// - Drifts the 5 floating rocks gently around the island
    /// - Flickers campfire flames, additive emissive halos, and warm lantern/campfire point lights
    /// - Publishes _StylizedLampLights / _StylizedLampCount / _StylizedLampPoolMin so World Toon,
    ///   Foliage, Grass, and Niko receive RigelFrix's warm daylight &amp; dusk lamp ground pools
    /// - Pulses the Star Shrine beacon beam, Rigel Star diffraction flare, and waterfall splash foam puffs
    /// - Publishes _StylizedWaterLight &amp; wind/rain globals for Stylized/Island Water &amp; foliage/grass.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Island/Island Environment Animator")]
    public sealed class IslandEnvironmentAnimator : MonoBehaviour
    {
        private const int MaxLampPools = 16;

        private static readonly int WaterLightId = Shader.PropertyToID("_StylizedWaterLight");
        private static readonly int BeamStrengthId = Shader.PropertyToID("_Strength");
        private static readonly int LampLightsId = Shader.PropertyToID("_StylizedLampLights");
        private static readonly int LampCountId = Shader.PropertyToID("_StylizedLampCount");
        private static readonly int LampPoolMinId = Shader.PropertyToID("_StylizedLampPoolMin");

        [System.Serializable]
        public struct FloaterEntry
        {
            public Transform Target;
            public float BaseY;
            public float Phase;
        }

        [System.Serializable]
        public struct FoamPuffEntry
        {
            public Transform Target;
            public float Phase;
            public float BaseSize;
        }

        [System.Serializable]
        public struct LampEntry
        {
            public Light PointLight;
            public float BaseIntensity;
            public float Phase;
            public float PoolRadius;
            public float PoolYOffset;
        }

        [SerializeField] private List<FloaterEntry> floaters = new();
        [SerializeField] private List<FoamPuffEntry> foamPuffs = new();
        [SerializeField] private List<LampEntry> lamps = new();
        [SerializeField] private List<Transform> campfireFlames = new();
        [SerializeField] private List<Transform> fireHalos = new();
        [SerializeField] private Renderer shrineBeamRenderer = null;
        [SerializeField] private Transform rigelStarFlare = null;
        [SerializeField] private float daylightLampPoolMin = 0.34f;

        private readonly Vector4[] lampPoolBuffer = new Vector4[MaxLampPools];
        private MaterialPropertyBlock beamMpb;
        private float rigelBaseY;
        private bool hasRigelBaseY;
        private Color lastWaterTint = Color.clear;

        public void Configure(
            List<FloaterEntry> floaterList,
            List<FoamPuffEntry> puffList,
            List<LampEntry> lampList,
            List<Transform> flameList,
            Renderer beamRenderer,
            List<Transform> fireHaloList = null,
            Transform rigelStar = null)
        {
            floaters = floaterList ?? new List<FloaterEntry>();
            foamPuffs = puffList ?? new List<FoamPuffEntry>();
            lamps = lampList ?? new List<LampEntry>();
            campfireFlames = flameList ?? new List<Transform>();
            fireHalos = fireHaloList ?? new List<Transform>();
            shrineBeamRenderer = beamRenderer;
            rigelStarFlare = rigelStar;
            hasRigelBaseY = rigelStarFlare != null;
            if (hasRigelBaseY) rigelBaseY = rigelStarFlare.localPosition.y;
            PublishLampPools(0f);
        }

        private void Awake()
        {
            beamMpb = new MaterialPropertyBlock();
            if (rigelStarFlare != null && !hasRigelBaseY)
            {
                rigelBaseY = rigelStarFlare.localPosition.y;
                hasRigelBaseY = true;
            }
            PublishLampPools(0f);
        }

        private void OnEnable()
        {
            PublishLampPools(0f);
        }

        private void OnDisable()
        {
            Shader.SetGlobalInt(LampCountId, 0);
        }

        private void Update()
        {
            if (!Application.isPlaying)
            {
                PublishLampPools(0f);
                return;
            }

            float t = Time.time;
            StylizedSceneLighting lighting = StylizedSceneLighting.Active;

            float lampGain = 0.34f;
            Color waterTint = Color.white;
            if (lighting != null)
            {
                StylizedLightingSample s = lighting.CurrentSample;
                lampGain = s.LampGain;
                float brightness = Mathf.Lerp(0.42f, 1.0f, s.Day) * (1f - s.Storm * 0.28f);
                waterTint = Color.Lerp(new Color(0.55f, 0.68f, 0.92f, 1f), Color.white, s.Day) * brightness;
                waterTint.a = 1f;
            }
            if (waterTint != lastWaterTint)
            {
                Shader.SetGlobalColor(WaterLightId, waterTint);
                lastWaterTint = waterTint;
            }

            // 1. Drifting floating rocks around the island
            for (int i = 0; i < floaters.Count; i++)
            {
                FloaterEntry f = floaters[i];
                if (f.Target == null) continue;
                Vector3 p = f.Target.position;
                p.y = f.BaseY + Mathf.Sin(t * 0.72f + f.Phase) * 0.38f;
                f.Target.position = p;
                f.Target.Rotate(0f, Time.deltaTime * 3.5f, 0f, Space.World);
            }

            // 2. Waterfall splash foam puffs
            for (int i = 0; i < foamPuffs.Count; i++)
            {
                FoamPuffEntry pf = foamPuffs[i];
                if (pf.Target == null) continue;
                float pulse = 0.78f + 0.32f * Mathf.Sin(t * 5.2f + pf.Phase);
                pf.Target.localScale = Vector3.one * (pf.BaseSize * pulse);
            }

            // 3. Campfire flames & warm campfire halos dance (world-island.js:2918)
            for (int i = 0; i < campfireFlames.Count; i++)
            {
                Transform fl = campfireFlames[i];
                if (fl == null) continue;
                float sy = 0.90f + 0.16f * Mathf.Sin(t * 11.3f + i * 1.7f);
                float sxz = 0.94f + 0.08f * Mathf.Cos(t * 9.1f + i * 2.1f);
                fl.localScale = new Vector3(sxz, sy, sxz);
            }

            for (int i = 0; i < fireHalos.Count; i++)
            {
                Transform fh = fireHalos[i];
                if (fh == null) continue;
                float s = 3.1f * (1f + Mathf.Sin(t * 11f + i) * 0.06f + Mathf.Sin(t * 6.3f) * 0.05f);
                fh.localScale = Vector3.one * s;
            }

            // 4. Warm flickering lantern & campfire point lights + shader ground pools
            for (int i = 0; i < lamps.Count; i++)
            {
                LampEntry lp = lamps[i];
                if (lp.PointLight == null) continue;
                float flicker = 0.90f + 0.10f * Mathf.Sin(t * 7.4f + lp.Phase) * Mathf.Cos(t * 13.1f + lp.Phase * 0.5f);
                float targetInt = lp.BaseIntensity * Mathf.Lerp(0.32f, 1.35f, lampGain) * flicker;
                if (Mathf.Abs(lp.PointLight.intensity - targetInt) > 0.02f)
                {
                    lp.PointLight.intensity = targetInt;
                }
            }
            PublishLampPools(t);

            // 5. Star Shrine beacon beam + floating Rigel Star diffraction flare
            if (shrineBeamRenderer != null)
            {
                float beamStr = Mathf.Lerp(0.35f, 0.85f, Mathf.Max(lampGain, 0.45f)) * (0.92f + 0.08f * Mathf.Sin(t * 2.1f));
                beamMpb.SetFloat(BeamStrengthId, beamStr);
                shrineBeamRenderer.SetPropertyBlock(beamMpb);
            }

            if (rigelStarFlare != null)
            {
                if (!hasRigelBaseY)
                {
                    rigelBaseY = rigelStarFlare.localPosition.y;
                    hasRigelBaseY = true;
                }
                Vector3 rp = rigelStarFlare.localPosition;
                rp.y = rigelBaseY + Mathf.Sin(t * 1.6f) * 0.18f;
                rigelStarFlare.localPosition = rp;
                float starScale = 2.4f * (0.94f + 0.08f * Mathf.Sin(t * 2.7f));
                rigelStarFlare.localScale = Vector3.one * starScale;
            }
        }

        private void PublishLampPools(float time)
        {
            int count = 0;
            for (int i = 0; i < lamps.Count && count < MaxLampPools; i++)
            {
                LampEntry lp = lamps[i];
                if (lp.PointLight == null || !lp.PointLight.gameObject.activeInHierarchy) continue;
                Vector3 wp = lp.PointLight.transform.position;
                float radius = lp.PoolRadius > 0.1f ? lp.PoolRadius : 3.5f;
                float yOff = lp.PoolYOffset;
                float flicker = time > 0f ? (0.96f + 0.04f * Mathf.Sin(time * 7.4f + lp.Phase)) : 1f;
                lampPoolBuffer[count++] = new Vector4(wp.x, wp.y + yOff, wp.z, radius * flicker);
            }

            Shader.SetGlobalInt(LampCountId, count);
            Shader.SetGlobalFloat(LampPoolMinId, daylightLampPoolMin);
            if (count > 0)
            {
                Shader.SetGlobalVectorArray(LampLightsId, lampPoolBuffer);
            }
        }
    }
}
