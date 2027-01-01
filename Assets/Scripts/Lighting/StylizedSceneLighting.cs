using PixelPass.World;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace EtherealStar.Lighting
{
    /// <summary>
    /// Native Unity scene lighting, color-volume, and dynamic climate/weather controller
    /// matching RigelFrix.github.io (world-post.js + world-climate.js + world.js).
    ///
    /// Single owner for:
    /// - 3-light + Trilight hemisphere rig (warm Sun/Moon, cool bounce Fill, warm back Rim)
    /// - Dynamic weather state machine: 9 presets, 1-5 fractional wheel, Markov auto-weather,
    ///   per-channel easing (clouds -> rain -> ground wetness -> fog), wind gusts, storm lightning
    /// - Live URP Volume color grading (ColorAdjustments filter + exposure flash) & atmospheric fog
    /// - Global shader uniforms for Character Lit, Eyes, World Toon, Rain, Rays, and Wind Ribbons.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Lighting/Scene Lighting & Weather")]
    [DefaultExecutionOrder(-350)]
    public sealed class StylizedSceneLighting : MonoBehaviour
    {
        private static readonly int CharLightActiveId = Shader.PropertyToID("_StylizedCharLightActive");
        private static readonly int CharAmbientGlobalId = Shader.PropertyToID("_StylizedCharAmbientGlobal");
        private static readonly int CharKeyGlobalId = Shader.PropertyToID("_StylizedCharKeyGlobal");
        private static readonly int CharFaceLiftGlobalId = Shader.PropertyToID("_StylizedCharFaceLiftGlobal");
        private static readonly int CharEyeMultId = Shader.PropertyToID("_StylizedCharEyeMult");
        private static readonly int WeatherWetId = Shader.PropertyToID("_StylizedWeatherWet");
        private static readonly int WeatherFogId = Shader.PropertyToID("_StylizedWeatherFog");
        private static readonly int WeatherFogColorId = Shader.PropertyToID("_StylizedWeatherFogColor");
        private static readonly int LampGainId = Shader.PropertyToID("_StylizedLampGain");
        private static readonly int WindMulId = Shader.PropertyToID("_StylizedWindMul");
        private static readonly int WindTimeId = Shader.PropertyToID("_StylizedWindTime");
        private static readonly int CloudCoverId = Shader.PropertyToID("_StylizedCloudCover");
        private static readonly int CloudShadeId = Shader.PropertyToID("_StylizedCloudShade");
        private static readonly int CloudTimeId = Shader.PropertyToID("_StylizedCloudTime");
        private static readonly int CloudSunId = Shader.PropertyToID("_StylizedCloudSun");
        private static readonly int LightningId = Shader.PropertyToID("_StylizedLightning");
        private static readonly int SkyParamsId = Shader.PropertyToID("_StylizedSkyParams");
        private static readonly int SkyExtraId = Shader.PropertyToID("_StylizedSkyExtra");
        private static readonly int WindDirId = Shader.PropertyToID("_StylizedWindDir");
        private static readonly int WindParamsId = Shader.PropertyToID("_StylizedWindParams");

        /// <summary>Active scene lighting &amp; weather singleton (avoids FindAnyObjectByType across VFX systems).</summary>
        public static StylizedSceneLighting Active { get; private set; }

        [Header("Preset & Time")]
        [SerializeField] private StylizedLightingPreset preset;
        [Range(0f, 24f)]
        [SerializeField] private float timeOfDay = 9.5f;
        [SerializeField] private StylizedWeatherKind weather = StylizedWeatherKind.Fair;
        [SerializeField] private bool autoAdvanceDay = false;
        [SerializeField] private bool autoAdvanceWeather = false;

        [Header("Weather Overrides (-1 = Follow Preset)")]
        [SerializeField] private bool useWeatherWheel = false;
        [Range(1f, 5f)] [SerializeField] private float weatherWheel = 3.0f;
        [Range(-1f, 3.5f)] [SerializeField] private float windOverride = -1f;
        [Range(-1f, 1f)] [SerializeField] private float rainOverride = -1f;
        [Range(-1f, 1f)] [SerializeField] private float cloudsOverride = -1f;
        [Range(-1f, 1f)] [SerializeField] private float raysOverride = -1f;

        [Header("Wind Field (Shared by Grass, Foliage, Rain, Ribbons & Pollen)")]
        [SerializeField] private Vector3 windDirection = new(-0.5708f, 0f, 0.8211f);

        [Header("Scene Lights (Sun + Cool Fill + Warm Rim)")]
        [SerializeField] private Light sunLight;
        [SerializeField] private Light fillLight;
        [SerializeField] private Light rimLight;

        [Header("Integration")]
        [Tooltip("Syncs RenderSettings Trilight ambient sky/equator/ground colors with the climate.")]
        [SerializeField] private bool driveRenderSettingsAmbient = true;
        [Tooltip("Syncs global URP Volume ColorAdjustments tint & lightning flash exposure at runtime.")]
        [SerializeField] private bool driveVolumeColorGrading = true;
        [Tooltip("Syncs Camera solid backdrop & subtle RenderSettings fog with weather fog/sky.")]
        [SerializeField] private bool driveAtmosphereAndFog = true;
        [Tooltip("Publishes global character cel floor & weather/wind/cloud shader uniforms.")]
        [SerializeField] private bool publishShaderGlobals = true;
        [Tooltip("Optional cloud-shade publisher. StylizedSceneLighting owns sun pose/color; PixelPassWorldLighting publishes clouds.")]
        [SerializeField] private PixelPassWorldLighting cloudLighting;

        private Volume sceneVolume;
        private ColorAdjustments runtimeColorAdj;
        private bool searchedSceneVolume;
        private bool searchedCloudLighting;
        private Camera cachedMainCamera;
        private StylizedLightingSample currentSample;

        // Dirty-check caches so steady-state frames avoid redundant Engine/Volume/Fog mutations
        private bool volumeStateApplied;
        private float lastAppliedExposure;
        private Color lastAppliedGrade;
        private bool lastFogEnabled;
        private float lastFogDensity = -1f;
        private Color lastFogColor;
        private Color lastCamBgColor;
        private bool camBgApplied;
        private bool lightingDirty = true;

        // Live climate state (world-climate.js)
        private StylizedWeatherChannels goalChannels;
        private StylizedWeatherChannels curChannels;
        private bool channelsInitialized;
        private float weatherHoldTimer = 90f;
        private float wetAmount;
        private float gustAmount;
        private float gustGoal;
        private float gustTimer = 2f;
        private float windPhase;
        private float cloudPhase;
        private float lightningFlash;

        public StylizedLightingPreset Preset
        {
            get => preset;
            set
            {
                preset = value;
                if (preset != null)
                {
                    timeOfDay = preset.defaultHour;
                    weather = preset.defaultWeather;
                    autoAdvanceDay = preset.autoAdvanceDay;
                    autoAdvanceWeather = preset.autoAdvanceWeather;
                }
                SnapChannelsToGoal();
                ApplyNow();
            }
        }

        public float TimeOfDay
        {
            get => timeOfDay;
            set
            {
                timeOfDay = ((value % 24f) + 24f) % 24f;
                ApplyNow();
            }
        }

        public StylizedWeatherKind Weather
        {
            get => weather;
            set => SetWeather(value, instant: !Application.isPlaying);
        }

        public bool AutoAdvanceDay
        {
            get => autoAdvanceDay;
            set => autoAdvanceDay = value;
        }

        public bool AutoAdvanceWeather
        {
            get => autoAdvanceWeather;
            set
            {
                autoAdvanceWeather = value;
                if (autoAdvanceWeather) weatherHoldTimer = Mathf.Min(weatherHoldTimer, 20f);
            }
        }

        public float WeatherWheel => useWeatherWheel ? weatherWheel : WheelPositionForPreset(weather);
        public float WindOverride => windOverride;
        public float RainOverride => rainOverride;
        public float CloudsOverride => cloudsOverride;
        public float RaysOverride => raysOverride;

        public StylizedLightingSample CurrentSample => currentSample;
        public Light SunLight => sunLight;
        public Light FillLight => fillLight;
        public Light RimLight => rimLight;

        public Vector3 WindDirection
        {
            get
            {
                Vector3 d = new Vector3(windDirection.x, 0f, windDirection.z);
                return d.sqrMagnitude > 1e-4f ? d.normalized : new Vector3(-0.5708f, 0f, 0.8211f);
            }
        }

        public void ConfigureLights(Light sun, Light fill, Light rim, PixelPassWorldLighting clouds = null)
        {
            sunLight = sun;
            fillLight = fill;
            rimLight = rim;
            if (clouds != null) cloudLighting = clouds;
            SnapChannelsToGoal();
            ApplyNow();
        }

        public void SetWeather(StylizedWeatherKind nextWeather, bool instant = false)
        {
            weather = nextWeather;
            useWeatherWheel = false;
            weatherWheel = WheelPositionForPreset(nextWeather);
            windOverride = -1f;
            rainOverride = -1f;
            autoAdvanceWeather = false;
            RefreshGoalChannels();
            if (instant || !Application.isPlaying)
            {
                SnapChannelsToGoal();
            }
            ApplyNow();
        }

        public void SetWeatherWheel(float wheel, bool instant = false)
        {
            useWeatherWheel = true;
            weatherWheel = Mathf.Clamp(wheel, 1f, 5f);
            int nearestIdx = Mathf.Clamp(Mathf.RoundToInt(weatherWheel) - 1, 0, StylizedLightingPreset.WheelOrder.Length - 1);
            weather = StylizedLightingPreset.WheelOrder[nearestIdx];
            windOverride = -1f;
            rainOverride = -1f;
            autoAdvanceWeather = false;
            RefreshGoalChannels();
            if (instant || !Application.isPlaying)
            {
                SnapChannelsToGoal();
            }
            ApplyNow();
        }

        public void SetHour(float hour)
        {
            timeOfDay = ((hour % 24f) + 24f) % 24f;
            autoAdvanceDay = false;
            ApplyNow();
        }

        public void SetWindOverride(float value, bool instant = false)
        {
            windOverride = value < 0f ? -1f : Mathf.Clamp(value, 0f, 3.5f);
            autoAdvanceWeather = false;
            if (instant) SnapChannelsToGoal();
            ApplyNow();
        }

        public void SetRainOverride(float value, bool instant = false)
        {
            rainOverride = value < 0f ? -1f : Mathf.Clamp01(value);
            autoAdvanceWeather = false;
            if (instant) SnapChannelsToGoal();
            ApplyNow();
        }

        public void SetCloudsOverride(float value, bool instant = false)
        {
            cloudsOverride = value < 0f ? -1f : Mathf.Clamp01(value);
            if (instant) SnapChannelsToGoal();
            ApplyNow();
        }

        public void SetRaysOverride(float value, bool instant = false)
        {
            raysOverride = value < 0f ? -1f : Mathf.Clamp01(value);
            if (instant) SnapChannelsToGoal();
            ApplyNow();
        }

        public void TriggerLightning()
        {
            lightningFlash = 1f;
            ApplyNow();
        }

        private void OnEnable()
        {
            Active = this;
            searchedCloudLighting = false;
            searchedSceneVolume = false;
            runtimeColorAdj = null;
            volumeStateApplied = false;
            camBgApplied = false;
            lastFogDensity = -1f;
            lightingDirty = true;
            StylizedWindMapGenerator.BindGlobal();
            AutoResolveReferences();
            if (!channelsInitialized)
            {
                SnapChannelsToGoal();
            }
            ApplyNow();
        }

        private void OnDisable()
        {
            if (Active == this) Active = null;
            Shader.SetGlobalFloat(CharLightActiveId, 0f);
        }

        private void Update()
        {
            if (!Application.isPlaying || preset == null) return;

            float step = Mathf.Clamp(Time.deltaTime, 0f, 0.05f);
            if (step <= 1e-6f) return;

            if (!channelsInitialized)
            {
                SnapChannelsToGoal();
                lightingDirty = true;
            }

            bool needsFullApply = lightingDirty;

            if (autoAdvanceDay && preset.dayDurationSeconds > 1f)
            {
                timeOfDay = (timeOfDay + (step * 24f) / preset.dayDurationSeconds) % 24f;
                needsFullApply = true;
            }

            if (autoAdvanceWeather)
            {
                weatherHoldTimer -= step;
                if (weatherHoldTimer <= 0f)
                {
                    weather = PickNextAutoWeather(weather);
                    useWeatherWheel = false;
                    weatherWheel = WheelPositionForPreset(weather);
                    windOverride = -1f;
                    rainOverride = -1f;
                    weatherHoldTimer = 70f + Random.value * 80f;
                    needsFullApply = true;
                }
            }

            if (SettleClimate(step))
            {
                needsFullApply = true;
            }

            if (needsFullApply)
            {
                ApplyNow();
                return;
            }

            // Fast path for steady weather: zero RenderSettings / DirectionalLight / Volume / Fog writes!
            // Advance only lightweight wind & cloud phases in-place and publish packed wind uniforms.
            currentSample.Gust = gustAmount;
            currentSample.Wind = curChannels.Wind;
            currentSample.WindPhase = windPhase;
            currentSample.CloudPhase = cloudPhase;
            if (publishShaderGlobals)
            {
                PublishWindAndPhaseGlobals(currentSample);
            }
            if (cloudLighting != null && cloudLighting.isActiveAndEnabled)
            {
                cloudLighting.Publish();
            }
        }

        private void RefreshGoalChannels()
        {
            goalChannels = useWeatherWheel
                ? StylizedLightingPreset.EvaluateWheelGoal(weatherWheel)
                : StylizedLightingPreset.GetWeatherPreset(weather);
        }

        private StylizedWeatherChannels BuildEffectiveGoal()
        {
            RefreshGoalChannels();
            StylizedWeatherChannels g = goalChannels;
            if (windOverride >= 0f) g.Wind = windOverride;
            if (rainOverride >= 0f)
            {
                g.Rain = rainOverride;
                g.Cloud = Mathf.Max(g.Cloud, 0.6f + g.Rain * 0.4f);
            }
            if (cloudsOverride >= 0f) g.Clouds = cloudsOverride;
            if (raysOverride >= 0f) g.Rays = raysOverride;
            return g;
        }

        private void SnapChannelsToGoal()
        {
            curChannels = BuildEffectiveGoal();
            curChannels.Fog = Mathf.Max(curChannels.Fog, curChannels.Rain * 0.6f);
            wetAmount = curChannels.Rain;
            channelsInitialized = true;
        }

        /// <summary>
        /// Exact world-climate.js settle(step): clouds lead, rain starts after clouds thicken and
        /// stops before they clear, wet ground dries slowly, wind gusts and lightning decay naturally.
        /// Returns true when any lighting/atmosphere channel actually changed (triggers full ApplyNow);
        /// returns false in steady state so Update takes the zero-allocation fast phase path.
        /// </summary>
        public bool SettleClimate(float step)
        {
            if (!channelsInitialized) SnapChannelsToGoal();

            StylizedWeatherChannels g = BuildEffectiveGoal();
            bool changed = false;

            curChannels.Name = g.Name;
            changed |= ChaseTracked(ref curChannels.Cloud, g.Cloud, 0.32f, step);
            changed |= ChaseTracked(ref curChannels.Wind, g.Wind, 0.26f, step);
            changed |= ChaseTracked(ref curChannels.Gust, g.Gust, 0.40f, step);
            changed |= ChaseTracked(ref curChannels.Heat, g.Heat, 0.18f, step);
            changed |= ChaseVec3Tracked(ref curChannels.Sky, g.Sky, 0.24f, step);
            changed |= ChaseVec3Tracked(ref curChannels.Grade, g.Grade, 0.24f, step);
            changed |= ChaseTracked(ref curChannels.Sun, g.Sun, 0.26f, step);
            changed |= ChaseTracked(ref curChannels.Hemi, g.Hemi, 0.26f, step);
            changed |= ChaseTracked(ref curChannels.Fill, g.Fill, 0.26f, step);
            changed |= ChaseTracked(ref curChannels.Rim, g.Rim, 0.26f, step);
            changed |= ChaseTracked(ref curChannels.Water, g.Water, 0.20f, step);
            changed |= ChaseTracked(ref curChannels.Bolt, g.Bolt, 0.50f, step);
            changed |= ChaseTracked(ref curChannels.Clouds, g.Clouds, 0.20f, step);
            changed |= ChaseTracked(ref curChannels.Rays, g.Rays, 0.25f, step);

            // Rain requires heavy clouds: builds after clouds roll in and stops before they clear
            float heavy = StylizedLightingPreset.Smooth((curChannels.Cloud - 0.55f) / 0.35f);
            float rainGoal = g.Rain * heavy;
            changed |= ChaseTracked(ref curChannels.Rain, rainGoal, curChannels.Rain < rainGoal ? 0.40f : 0.70f, step);
            changed |= ChaseTracked(ref curChannels.Fog, Mathf.Max(g.Fog, curChannels.Rain * 0.6f), 0.25f, step);

            if (curChannels.Rain > wetAmount)
            {
                changed |= ChaseTracked(ref wetAmount, curChannels.Rain, 0.60f, step);
            }
            else if (wetAmount > 0f)
            {
                float dryRate = 0.012f + curChannels.Heat * 0.05f + (1f - curChannels.Cloud) * 0.01f + curChannels.Wind * 0.004f;
                wetAmount = Mathf.Max(0f, wetAmount - step * dryRate);
                changed = true;
            }

            gustTimer -= step;
            if (gustTimer <= 0f)
            {
                gustGoal = Random.value < 0.55f ? Random.value * curChannels.Gust : 0f;
                gustTimer = 1.6f + Random.value * 3.4f;
            }
            gustAmount = Chase(gustAmount, gustGoal, 1.1f, step);

            float wind = curChannels.Wind * (1f + gustAmount * 0.55f);
            windPhase += step * (0.75f + wind * 0.45f);
            cloudPhase += step * (0.50f + curChannels.Wind * 0.50f);

            if (curChannels.Bolt > 0.05f && curChannels.Rain > 0.6f && Random.value < step * 0.14f * curChannels.Bolt)
            {
                lightningFlash = 1f;
                changed = true;
            }
            if (lightningFlash > 0f)
            {
                lightningFlash = Mathf.Max(0f, lightningFlash - step * 4.5f);
                changed = true;
            }

            return changed;
        }

        [ContextMenu("Apply Lighting Now")]
        public void ApplyNow()
        {
            AutoResolveReferences();
            if (preset == null) return;

            if (!channelsInitialized || !Application.isPlaying)
            {
                SnapChannelsToGoal();
            }

            preset.EvaluateChannels(
                timeOfDay,
                curChannels,
                wetAmount,
                gustAmount,
                windPhase,
                cloudPhase,
                lightningFlash,
                out currentSample);

            ApplyDirectionalLight(sunLight, currentSample.SunDirectionToSky, currentSample.SunColor, currentSample.SunIntensity, true, preset.sunShadowStrength);
            ApplyDirectionalLight(fillLight, currentSample.FillDirectionToSky, currentSample.FillColor, currentSample.FillIntensity, false, 0f);
            ApplyDirectionalLight(rimLight, currentSample.RimDirectionToSky, currentSample.RimColor, currentSample.RimIntensity, false, 0f);

            if (driveRenderSettingsAmbient)
            {
                // Unity ignores RenderSettings.ambientIntensity in AmbientMode.Trilight; scale the
                // Trilight colors in linear space so hemi intensity (0.62 * hemiMul) matches Three.js 1:1.
                float ambScale = Mathf.Max(0f, currentSample.AmbientIntensity);
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = ScaleSrgbColorInLinear(currentSample.AmbientSkyColor, ambScale);
                RenderSettings.ambientEquatorColor = ScaleSrgbColorInLinear(currentSample.AmbientEquatorColor, ambScale);
                RenderSettings.ambientGroundColor = ScaleSrgbColorInLinear(currentSample.AmbientGroundColor, ambScale);
                RenderSettings.ambientIntensity = 1f;
                if (sunLight != null) RenderSettings.sun = sunLight;
            }

            if (driveAtmosphereAndFog)
            {
                if (cachedMainCamera == null || !cachedMainCamera.isActiveAndEnabled)
                {
                    cachedMainCamera = Camera.main;
                }
                if (cachedMainCamera != null && cachedMainCamera.clearFlags == CameraClearFlags.SolidColor)
                {
                    if (!camBgApplied || ColorDiffSq(lastCamBgColor, currentSample.SkyBackdropColor) > 1e-6f)
                    {
                        cachedMainCamera.backgroundColor = currentSample.SkyBackdropColor;
                        lastCamBgColor = currentSample.SkyBackdropColor;
                        camBgApplied = true;
                    }
                }

                // Orthographic cameras use StylizedAtmosphereGrade + sky backdrop instead of RenderSettings.fog,
                // because URP ComputeFogFactor(positionCS.z) distorts orthographic depth across different near planes.
                bool isOrthoCam = cachedMainCamera != null && cachedMainCamera.orthographic;
                bool wantFog = !isOrthoCam && currentSample.WeatherFog > 0.08f;
                if (RenderSettings.fog != wantFog || lastFogEnabled != wantFog)
                {
                    RenderSettings.fog = wantFog;
                    lastFogEnabled = wantFog;
                }
                if (wantFog)
                {
                    if (RenderSettings.fogMode != FogMode.ExponentialSquared)
                    {
                        RenderSettings.fogMode = FogMode.ExponentialSquared;
                    }
                    float density = Mathf.Lerp(0.001f, 0.013f, Mathf.Clamp01(currentSample.WeatherFog));
                    if (Mathf.Abs(density - lastFogDensity) > 1e-5f)
                    {
                        RenderSettings.fogDensity = density;
                        lastFogDensity = density;
                    }
                    if (ColorDiffSq(lastFogColor, currentSample.WeatherFogColor) > 1e-6f)
                    {
                        RenderSettings.fogColor = currentSample.WeatherFogColor;
                        lastFogColor = currentSample.WeatherFogColor;
                    }
                }
            }

            if (driveVolumeColorGrading && Application.isPlaying)
            {
                ApplyRuntimeVolumeGrading(currentSample);
            }

            if (publishShaderGlobals)
            {
                PublishGlobals(currentSample);
            }
            lightingDirty = false;

            if (cloudLighting != null && cloudLighting.isActiveAndEnabled)
            {
                cloudLighting.Publish();
            }
        }

        private void ApplyRuntimeVolumeGrading(in StylizedLightingSample s)
        {
            if (runtimeColorAdj == null && !searchedSceneVolume)
            {
                searchedSceneVolume = true;
                sceneVolume = FindAnyObjectByType<Volume>();
                if (sceneVolume != null && sceneVolume.profile != null)
                {
                    sceneVolume.profile.TryGet(out runtimeColorAdj);
                }
            }
            if (runtimeColorAdj == null) return;

            float targetExposure = preset.basePostExposure + s.Lightning * 0.55f;
            if (!volumeStateApplied || Mathf.Abs(targetExposure - lastAppliedExposure) > 1e-4f)
            {
                runtimeColorAdj.postExposure.Override(targetExposure);
                lastAppliedExposure = targetExposure;
            }
            if (!volumeStateApplied || ColorDiffSq(lastAppliedGrade, s.GradeColor) > 1e-6f)
            {
                runtimeColorAdj.colorFilter.Override(s.GradeColor);
                lastAppliedGrade = s.GradeColor;
            }
            volumeStateApplied = true;
        }

        private static Color ScaleSrgbColorInLinear(Color srgb, float linearScale)
        {
            Color lin = srgb.linear;
            lin.r *= linearScale;
            lin.g *= linearScale;
            lin.b *= linearScale;
            lin.a = 1f;
            return lin.gamma;
        }

        private static float ColorDiffSq(Color a, Color b)
        {
            float dr = a.r - b.r;
            float dg = a.g - b.g;
            float db = a.b - b.b;
            return dr * dr + dg * dg + db * db;
        }

        private static void ApplyDirectionalLight(
            Light lightComp,
            Vector3 directionToSky,
            Color color,
            float intensity,
            bool castShadows,
            float shadowStrength)
        {
            if (lightComp == null) return;

            if (lightComp.type != LightType.Directional) lightComp.type = LightType.Directional;
            if (ColorDiffSq(lightComp.color, color) > 1e-6f) lightComp.color = color;
            float clampedIntensity = Mathf.Max(0f, intensity);
            if (Mathf.Abs(lightComp.intensity - clampedIntensity) > 1e-4f) lightComp.intensity = clampedIntensity;
            if (lightComp.useColorTemperature) lightComp.useColorTemperature = false;

            LightShadows targetShadows = castShadows ? LightShadows.Soft : LightShadows.None;
            if (lightComp.shadows != targetShadows) lightComp.shadows = targetShadows;
            if (castShadows)
            {
                float clampedStr = Mathf.Clamp01(shadowStrength);
                if (Mathf.Abs(lightComp.shadowStrength - clampedStr) > 1e-4f) lightComp.shadowStrength = clampedStr;
            }

            Vector3 shineDir = -directionToSky.normalized;
            if (shineDir.sqrMagnitude > 0.0001f)
            {
                Quaternion targetRot = Quaternion.LookRotation(shineDir, Vector3.up);
                if (Quaternion.Dot(lightComp.transform.rotation, targetRot) < 0.999999f)
                {
                    lightComp.transform.rotation = targetRot;
                }
            }
        }

        private void PublishWindAndPhaseGlobals(in StylizedLightingSample s)
        {
            Vector3 wd = WindDirection;
            float effectiveWind = s.Wind * (1f + s.Gust * 0.45f);
            Shader.SetGlobalVector(WindDirId, new Vector4(wd.x, wd.z, -wd.z, wd.x));
            Shader.SetGlobalVector(WindParamsId, new Vector4(s.WindPhase, effectiveWind, s.Gust, Mathf.Clamp01(s.Rain)));
            Shader.SetGlobalFloat(WindMulId, effectiveWind);
            Shader.SetGlobalFloat(WindTimeId, s.WindPhase);
            Shader.SetGlobalFloat(CloudTimeId, s.CloudPhase);
        }

        private void PublishGlobals(in StylizedLightingSample s)
        {
            Shader.SetGlobalFloat(CharLightActiveId, 1f);
            // world.js charLight.amb/key are LINEAR RGB constants (0.19,0.21,0.31 / 0.24,0.22,0.19).
            // Use SetGlobalVector so Unity does NOT apply sRGB->linear squaring (which crushed shadows 6x darker!).
            Shader.SetGlobalVector(CharAmbientGlobalId, new Vector4(s.CharAmbient.r, s.CharAmbient.g, s.CharAmbient.b, 1f));
            Shader.SetGlobalVector(CharKeyGlobalId, new Vector4(s.CharKey.r, s.CharKey.g, s.CharKey.b, 1f));
            Shader.SetGlobalFloat(CharFaceLiftGlobalId, s.CharFaceLift);
            Shader.SetGlobalFloat(CharEyeMultId, s.CharEyeMult);
            Shader.SetGlobalFloat(WeatherWetId, s.WeatherWet);
            Shader.SetGlobalFloat(WeatherFogId, s.WeatherFog);
            Shader.SetGlobalColor(WeatherFogColorId, s.WeatherFogColor);
            Shader.SetGlobalFloat(LampGainId, s.LampGain);
            Shader.SetGlobalFloat(CloudCoverId, s.CloudCover);
            Shader.SetGlobalFloat(CloudShadeId, s.CloudShade);
            Vector2 sunProj = new Vector2(s.SunDirectionToSky.x, s.SunDirectionToSky.z) / Mathf.Max(s.SunDirectionToSky.y, 0.35f);
            Shader.SetGlobalVector(CloudSunId, new Vector4(sunProj.x, sunProj.y, 0f, 0f));
            Shader.SetGlobalFloat(LightningId, s.Lightning);

            PublishWindAndPhaseGlobals(s);

            // Sky backdrop & screen atmosphere globals matching RigelFrix styles.css (--dawn, --storm, --heat, --gold, --sun-x, --rain)
            float dawn = Mathf.Clamp01(1f - s.Night);
            float sunX = Mathf.Clamp(Mathf.InverseLerp(6f, 18f, s.Hour), 0.06f, 0.94f);
            Shader.SetGlobalVector(SkyParamsId, new Vector4(dawn, Mathf.Clamp01(s.Storm), Mathf.Clamp01(s.Heat), Mathf.Clamp01(s.Golden)));
            Shader.SetGlobalVector(SkyExtraId, new Vector4(sunX, Mathf.Clamp01(s.Rain), Mathf.Clamp01(s.Day), Mathf.Clamp01(s.Lightning)));
        }

        private void AutoResolveReferences()
        {
            if (sunLight == null)
            {
                Transform childSun = transform.Find("Sun Light");
                if (childSun != null) sunLight = childSun.GetComponent<Light>();
            }
            if (sunLight == null && RenderSettings.sun != null)
            {
                sunLight = RenderSettings.sun;
            }
            if (fillLight == null)
            {
                Transform childFill = transform.Find("Cool Fill Light");
                if (childFill != null) fillLight = childFill.GetComponent<Light>();
            }
            if (rimLight == null)
            {
                Transform childRim = transform.Find("Warm Rim Light");
                if (childRim != null) rimLight = childRim.GetComponent<Light>();
            }
            if (cloudLighting == null && !searchedCloudLighting)
            {
                searchedCloudLighting = true;
                cloudLighting = FindFirstObjectByType<PixelPassWorldLighting>();
            }
        }

        public static StylizedWeatherKind PickNextAutoWeather(StylizedWeatherKind current)
        {
            float r = Random.value;
            switch (current)
            {
                case StylizedWeatherKind.Fair:
                    if (r < 0.24f) return StylizedWeatherKind.Fair;
                    if (r < 0.42f) return StylizedWeatherKind.Windy;
                    if (r < 0.66f) return StylizedWeatherKind.Cloudy;
                    if (r < 0.78f) return StylizedWeatherKind.Overcast;
                    return StylizedWeatherKind.Warm;
                case StylizedWeatherKind.Cloudy:
                    if (r < 0.40f) return StylizedWeatherKind.Fair;
                    if (r < 0.75f) return StylizedWeatherKind.Overcast;
                    return StylizedWeatherKind.Windy;
                case StylizedWeatherKind.Windy:
                    if (r < 0.40f) return StylizedWeatherKind.Fair;
                    if (r < 0.70f) return StylizedWeatherKind.Gale;
                    if (r < 0.85f) return StylizedWeatherKind.Cloudy;
                    return StylizedWeatherKind.Overcast;
                case StylizedWeatherKind.Gale:
                    if (r < 0.55f) return StylizedWeatherKind.Windy;
                    if (r < 0.80f) return StylizedWeatherKind.Storm;
                    return StylizedWeatherKind.Overcast;
                case StylizedWeatherKind.Overcast:
                    if (r < 0.40f) return StylizedWeatherKind.Rain;
                    if (r < 0.70f) return StylizedWeatherKind.Cloudy;
                    if (r < 0.85f) return StylizedWeatherKind.Fair;
                    return StylizedWeatherKind.Windy;
                case StylizedWeatherKind.Rain:
                    if (r < 0.50f) return StylizedWeatherKind.Overcast;
                    if (r < 0.80f) return StylizedWeatherKind.Storm;
                    return StylizedWeatherKind.Rain;
                case StylizedWeatherKind.Storm:
                    return r < 0.70f ? StylizedWeatherKind.Rain : StylizedWeatherKind.Gale;
                case StylizedWeatherKind.Warm:
                    if (r < 0.50f) return StylizedWeatherKind.Fair;
                    if (r < 0.80f) return StylizedWeatherKind.Heatwave;
                    return StylizedWeatherKind.Warm;
                case StylizedWeatherKind.Heatwave:
                    return r < 0.75f ? StylizedWeatherKind.Warm : StylizedWeatherKind.Fair;
                default:
                    return StylizedWeatherKind.Fair;
            }
        }

        private static float WheelPositionForPreset(StylizedWeatherKind kind)
        {
            for (int i = 0; i < StylizedLightingPreset.WheelOrder.Length; i++)
            {
                if (StylizedLightingPreset.WheelOrder[i] == kind) return i + 1f;
            }
            return 3f;
        }

        private static float Chase(float from, float to, float rate, float dt)
        {
            return from + (to - from) * (1f - Mathf.Exp(-rate * dt));
        }

        private static bool ChaseTracked(ref float value, float target, float rate, float dt)
        {
            if (Mathf.Abs(value - target) <= 1e-4f)
            {
                value = target;
                return false;
            }
            value = Chase(value, target, rate, dt);
            return true;
        }

        private static bool ChaseVec3Tracked(ref Vector3 value, Vector3 target, float rate, float dt)
        {
            if ((value - target).sqrMagnitude <= 1e-8f)
            {
                value = target;
                return false;
            }
            float k = 1f - Mathf.Exp(-rate * dt);
            value = new Vector3(
                value.x + (target.x - value.x) * k,
                value.y + (target.y - value.y) * k,
                value.z + (target.z - value.z) * k);
            return true;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            if (isActiveAndEnabled && !Application.isPlaying)
            {
                SnapChannelsToGoal();
                ApplyNow();
            }
        }
#endif
    }
}
