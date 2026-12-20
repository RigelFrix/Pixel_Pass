using UnityEngine;
using EtherealStar.CameraRig;

namespace EtherealStar.Lighting
{
    public enum StylizedWeatherKind
    {
        Fair = 0,
        Cloudy = 1,
        Overcast = 2,
        Rain = 3,
        Storm = 4,
        Windy = 5,
        Gale = 6,
        Warm = 7,
        Heatwave = 8,
    }

    public struct StylizedWeatherChannels
    {
        public string Name;
        public float Wind;
        public float Gust;
        public float Rain;
        public float Cloud;
        public float Fog;
        public float Heat;
        public float Sun;
        public float Hemi;
        public float Fill;
        public float Rim;
        public Vector3 Sky;
        public Vector3 Grade;
        public float Water;
        public float Bolt;
        public float Clouds;
        public float Rays;
    }

    public struct StylizedLightingSample
    {
        public float Hour;
        public float Day;
        public float Night;
        public float Golden;
        public float Storm;
        public float Heat;
        public float Dark;
        public bool IsMoon;
        public string StageName;

        public Vector3 SunDirectionToSky;
        public Vector3 FillDirectionToSky;
        public Vector3 RimDirectionToSky;

        public Color SunColor;
        public float SunIntensity;

        public Color FillColor;
        public float FillIntensity;

        public Color RimColor;
        public float RimIntensity;

        public Color AmbientSkyColor;
        public Color AmbientEquatorColor;
        public Color AmbientGroundColor;
        public float AmbientIntensity;

        public Color SkyBackdropColor;
        public Color WeatherFogColor;
        public Color GradeColor;
        public float WeatherFog;
        public float WeatherWet;
        public float Rain;
        public float Wind;
        public float Gust;
        public float WindPhase;
        public float CloudPhase;
        public float Rays;
        public float Lightning;
        public float WaterScale;
        public float LampGain;

        public float CloudAmount;
        public float CloudCover;
        public float CloudShade;

        public Color CharAmbient;
        public Color CharKey;
        public float CharFaceLift;
        public float CharEyeMult;
    }

    /// <summary>
    /// Native ScriptableObject preset mirroring RigelFrix.github.io's lighting and climate
    /// rig (world-post.js, world-climate.js, world.js) so developers can inspect and tune
    /// daylight, weather, and character light floors directly in the Unity Inspector.
    /// </summary>
    [CreateAssetMenu(fileName = "DefaultDaylightPreset", menuName = "Ethereal Star/Lighting/Lighting Preset")]
    public sealed class StylizedLightingPreset : ScriptableObject
    {
        private const float InvSqrt2 = 0.70710678f;
        private const float RayThreshold = 0.15f;

        // Unity screen axes matching GameCameraController's default 225 deg look yaw (-1, 0, -1):
        // Screen Right = (-0.7071, 0, +0.7071), Screen Away = (-0.7071, 0, -0.7071).
        private static readonly Vector3 ScreenRight = new(-InvSqrt2, 0f, InvSqrt2);
        private static readonly Vector3 ScreenAway = new(-InvSqrt2, 0f, -InvSqrt2);

        public static readonly StylizedWeatherKind[] WheelOrder =
        {
            StylizedWeatherKind.Storm,
            StylizedWeatherKind.Rain,
            StylizedWeatherKind.Fair,
            StylizedWeatherKind.Warm,
            StylizedWeatherKind.Heatwave,
        };

        [Header("Default Time & Weather (RigelFrix Defaults: 9.5h Fair)")]
        [Range(0f, 24f)]
        public float defaultHour = 9.5f;
        public StylizedWeatherKind defaultWeather = StylizedWeatherKind.Fair;
        public bool autoAdvanceDay = false;
        public bool autoAdvanceWeather = false;
        [Min(30f)]
        public float dayDurationSeconds = 600f;

        [Header("Celestial Arc (world-climate.js)")]
        [Range(0f, 12f)] public float sunriseHour = 5.5f;
        [Range(12f, 24f)] public float sunsetHour = 19.5f;

        [Header("Base Light Intensities (Exact RigelFrix Three.js 1/PI BRDF Parity)")]
        [Tooltip("Matches world-post.js sun=2.95 divided by PI (0.939) in Three.js MeshToonMaterial.")]
        [Min(0f)] public float sunBaseIntensity = 0.96f;
        [Tooltip("Cool bounce directional fill matching world-post.js fill=0.26 / PI (0.083).")]
        [Min(0f)] public float fillBaseIntensity = 0.09f;
        [Tooltip("Warm back-rim directional light matching world-post.js rim=0.22 / PI (0.070).")]
        [Min(0f)] public float rimBaseIntensity = 0.075f;
        [Tooltip("Exact world-post.js HemisphereLight intensity (0.62), applied to Trilight ambient in linear space.")]
        [Min(0f)] public float ambientBaseIntensity = 0.62f;

        [Header("Color Volume Baseline (world-post.js 1.04 Gain = +0.056 EV)")]
        [Tooltip("Base post-exposure EV applied to ColorAdjustments (+0.06 matches world-post.js lin *= 1.04).")]
        public float basePostExposure = 0.06f;

        [Header("Fixed Fill & Rim Directions (Unity Screen-Matched to world-post.js)")]
        [Tooltip("Vector from origin toward Fill light (Three.js (14,6,-4) reflected x<->z for Unity LH).")]
        public Vector3 fillPositionDirection = new(-4f, 6f, 14f);
        [Tooltip("Vector from origin toward Rim light (Three.js (-6,8,-14) reflected x<->z for Unity LH).")]
        public Vector3 rimPositionDirection = new(-14f, 8f, -6f);

        [Header("Day / Night Light Palette (sRGB from world-climate.js TINT)")]
        public Color hemiSkyDay = new(0.61f, 0.75f, 0.96f, 1f);
        public Color hemiSkyNight = new(0.32f, 0.42f, 0.78f, 1f);
        public Color hemiGroundDay = new(0.33f, 0.30f, 0.40f, 1f);
        public Color hemiGroundNight = new(0.13f, 0.14f, 0.24f, 1f);
        public Color fillColorDay = new(0.43f, 0.56f, 0.83f, 1f);
        public Color fillColorNight = new(0.38f, 0.48f, 0.92f, 1f);
        public Color rimColorDay = new(1.00f, 0.82f, 0.61f, 1f);
        public Color rimColorNight = new(0.62f, 0.72f, 1.00f, 1f);
        public Color moonColor = new(0.60f, 0.70f, 1.00f, 1f);

        [Header("Sun Shadow Settings")]
        [Range(0f, 1f)] public float sunShadowStrength = 0.98f;

        [Header("Character Cel Light Floor (world.js charLight)")]
        public Color charAmbientDay = new(0.19f, 0.21f, 0.31f, 1f);
        public Color charAmbientNight = new(0.28f, 0.33f, 0.50f, 1f);
        public Color charAmbientStorm = new(0.17f, 0.21f, 0.34f, 1f);

        public Color charKeyDay = new(0.24f, 0.22f, 0.19f, 1f);
        public Color charKeyNight = new(0.26f, 0.28f, 0.36f, 1f);
        public Color charKeyStorm = new(0.20f, 0.23f, 0.28f, 1f);

        [Range(0f, 0.5f)] public float charFaceDay = 0.14f;
        [Range(0f, 0.5f)] public float charFaceNight = 0.20f;
        [Range(0f, 0.5f)] public float charFaceStorm = 0.13f;

        [Range(0.5f, 1.2f)] public float charEyeDay = 1.00f;
        [Range(0.5f, 1.2f)] public float charEyeNight = 0.88f;
        [Range(0.5f, 1.2f)] public float charEyeStorm = 0.90f;

        public static StylizedWeatherChannels GetWeatherPreset(StylizedWeatherKind kind)
        {
            switch (kind)
            {
                case StylizedWeatherKind.Storm:
                    return new StylizedWeatherChannels
                    {
                        Name = "Storm", Wind = 2.6f, Gust = 0.9f, Rain = 1f, Cloud = 1f, Fog = 0.7f, Heat = 0f,
                        Sun = 0.18f, Hemi = 0.58f, Fill = 0.52f, Rim = 0.36f,
                        Sky = new Vector3(0.22f, 0.28f, 0.38f), Grade = new Vector3(0.80f, 0.87f, 0.98f),
                        Water = 1.35f, Bolt = 1f, Clouds = 0.9f, Rays = 0f,
                    };
                case StylizedWeatherKind.Rain:
                    return new StylizedWeatherChannels
                    {
                        Name = "Rain", Wind = 1.25f, Gust = 0.4f, Rain = 0.62f, Cloud = 0.86f, Fog = 0.42f, Heat = 0f,
                        Sun = 0.48f, Hemi = 0.72f, Fill = 0.62f, Rim = 0.48f,
                        Sky = new Vector3(0.40f, 0.47f, 0.57f), Grade = new Vector3(0.89f, 0.92f, 0.99f),
                        Water = 1.12f, Bolt = 0f, Clouds = 0.85f, Rays = 0f,
                    };
                case StylizedWeatherKind.Overcast:
                    return new StylizedWeatherChannels
                    {
                        Name = "Overcast", Wind = 1.05f, Gust = 0.35f, Rain = 0f, Cloud = 0.7f, Fog = 0.22f, Heat = 0f,
                        Sun = 0.58f, Hemi = 0.8f, Fill = 0.66f, Rim = 0.48f,
                        Sky = new Vector3(0.52f, 0.60f, 0.70f), Grade = new Vector3(0.92f, 0.94f, 0.98f),
                        Water = 1.06f, Bolt = 0f, Clouds = 0.8f, Rays = 0.2f,
                    };
                case StylizedWeatherKind.Cloudy:
                    return new StylizedWeatherChannels
                    {
                        Name = "Cloudy", Wind = 1.2f, Gust = 0.45f, Rain = 0f, Cloud = 0.5f, Fog = 0.08f, Heat = 0f,
                        Sun = 1.08f, Hemi = 0.9f, Fill = 0.85f, Rim = 1.05f,
                        Sky = new Vector3(0.50f, 0.68f, 0.88f), Grade = new Vector3(1.02f, 1.00f, 0.97f),
                        Water = 1.05f, Bolt = 0f, Clouds = 0.6f, Rays = 0.85f,
                    };
                case StylizedWeatherKind.Windy:
                    return new StylizedWeatherChannels
                    {
                        Name = "Windy", Wind = 1.8f, Gust = 0.65f, Rain = 0f, Cloud = 0.4f, Fog = 0.04f, Heat = 0f,
                        Sun = 1.0f, Hemi = 1.0f, Fill = 0.96f, Rim = 1.05f,
                        Sky = new Vector3(0.46f, 0.72f, 0.93f), Grade = new Vector3(0.98f, 1.00f, 1.02f),
                        Water = 1.16f, Bolt = 0f, Clouds = 0.35f, Rays = 0.1f,
                    };
                case StylizedWeatherKind.Gale:
                    return new StylizedWeatherChannels
                    {
                        Name = "Strong wind", Wind = 2.7f, Gust = 1.0f, Rain = 0f, Cloud = 0.62f, Fog = 0.12f, Heat = 0f,
                        Sun = 0.72f, Hemi = 0.86f, Fill = 0.76f, Rim = 0.65f,
                        Sky = new Vector3(0.48f, 0.58f, 0.70f), Grade = new Vector3(0.92f, 0.95f, 1.00f),
                        Water = 1.30f, Bolt = 0f, Clouds = 0.55f, Rays = 0.1f,
                    };
                case StylizedWeatherKind.Warm:
                    return new StylizedWeatherChannels
                    {
                        Name = "Warm", Wind = 0.6f, Gust = 0.25f, Rain = 0f, Cloud = 0.18f, Fog = 0.08f, Heat = 0.45f,
                        Sun = 1.15f, Hemi = 0.95f, Fill = 0.90f, Rim = 1.10f,
                        Sky = new Vector3(0.55f, 0.72f, 0.88f), Grade = new Vector3(1.08f, 1.02f, 0.92f),
                        Water = 0.95f, Bolt = 0f, Clouds = 0.15f, Rays = 0.15f,
                    };
                case StylizedWeatherKind.Heatwave:
                    return new StylizedWeatherChannels
                    {
                        Name = "Heatwave", Wind = 0.3f, Gust = 0.12f, Rain = 0f, Cloud = 0.04f, Fog = 0.15f, Heat = 1.0f,
                        Sun = 1.35f, Hemi = 0.85f, Fill = 0.70f, Rim = 1.25f,
                        Sky = new Vector3(0.72f, 0.82f, 0.92f), Grade = new Vector3(1.14f, 1.06f, 0.88f),
                        Water = 0.85f, Bolt = 0f, Clouds = 0.05f, Rays = 0f,
                    };
                case StylizedWeatherKind.Fair:
                default:
                    return new StylizedWeatherChannels
                    {
                        Name = "Fair", Wind = 1.0f, Gust = 0.35f, Rain = 0f, Cloud = 0.32f, Fog = 0.05f, Heat = 0f,
                        Sun = 1.0f, Hemi = 1.0f, Fill = 1.0f, Rim = 1.0f,
                        Sky = new Vector3(0.44f, 0.71f, 0.92f), Grade = new Vector3(1.00f, 1.00f, 1.00f),
                        Water = 1.00f, Bolt = 0f, Clouds = 0.25f, Rays = 0f,
                    };
            }
        }

        /// <summary>
        /// Blends between the two nearest wheel presets (1=Storm, 2=Rain, 3=Fair, 4=Warm, 5=Heatwave).
        /// </summary>
        public static StylizedWeatherChannels EvaluateWheelGoal(float wheel)
        {
            float x = Mathf.Clamp(wheel, 1f, 5f);
            int lo = Mathf.FloorToInt(x);
            int hi = Mathf.Min(5, lo + 1);
            float t = Smooth(x - lo);
            StylizedWeatherChannels a = GetWeatherPreset(WheelOrder[lo - 1]);
            StylizedWeatherChannels b = GetWeatherPreset(WheelOrder[hi - 1]);

            return new StylizedWeatherChannels
            {
                Name = t < 0.5f ? a.Name : b.Name,
                Wind = Mathf.Lerp(a.Wind, b.Wind, t),
                Gust = Mathf.Lerp(a.Gust, b.Gust, t),
                Rain = Mathf.Lerp(a.Rain, b.Rain, t),
                Cloud = Mathf.Lerp(a.Cloud, b.Cloud, t),
                Fog = Mathf.Lerp(a.Fog, b.Fog, t),
                Heat = Mathf.Lerp(a.Heat, b.Heat, t),
                Sun = Mathf.Lerp(a.Sun, b.Sun, t),
                Hemi = Mathf.Lerp(a.Hemi, b.Hemi, t),
                Fill = Mathf.Lerp(a.Fill, b.Fill, t),
                Rim = Mathf.Lerp(a.Rim, b.Rim, t),
                Sky = Vector3.Lerp(a.Sky, b.Sky, t),
                Grade = Vector3.Lerp(a.Grade, b.Grade, t),
                Water = Mathf.Lerp(a.Water, b.Water, t),
                Bolt = Mathf.Lerp(a.Bolt, b.Bolt, t),
                Clouds = Mathf.Lerp(a.Clouds, b.Clouds, t),
                Rays = Mathf.Lerp(a.Rays, b.Rays, t),
            };
        }

        public static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        public static float EvaluateDayFactor(float hour)
        {
            float h = ((hour % 24f) + 24f) % 24f;
            if (h < 5f) return 0.02f;
            if (h < 7f) return Smooth((h - 5f) / 2f) * 0.7f;
            if (h < 9f) return 0.7f + Smooth((h - 7f) / 2f) * 0.3f;
            if (h < 16f) return 1f;
            if (h < 18f) return 1f - Smooth((h - 16f) / 2f) * 0.22f;
            if (h < 20f) return 0.78f - Smooth((h - 18f) / 2f) * 0.73f;
            return 0.05f;
        }

        public static float EvaluateGoldenFactor(float hour)
        {
            float h = ((hour % 24f) + 24f) % 24f;
            if (h >= 16f && h < 18.5f) return Smooth(1f - Mathf.Abs(h - 17.2f) / 1.3f);
            if (h >= 5.5f && h < 7f) return Smooth(1f - Mathf.Abs(h - 6.2f) / 0.8f) * 0.55f;
            return 0f;
        }

        public void Evaluate(float hour, StylizedWeatherKind weather, out StylizedLightingSample sample)
        {
            StylizedWeatherChannels wx = GetWeatherPreset(weather);
            EvaluateChannels(hour, wx, wet: wx.Rain, gust: 0f, windPhase: 0f, cloudPhase: 0f, lightning: 0f, out sample);
        }

        public void EvaluateChannels(
            float hour,
            in StylizedWeatherChannels wx,
            float wet,
            float gust,
            float windPhase,
            float cloudPhase,
            float lightning,
            out StylizedLightingSample sample)
        {
            float h = ((hour % 24f) + 24f) % 24f;

            float day = EvaluateDayFactor(h);
            float gold = EvaluateGoldenFactor(h);
            float night = 1f - day;
            float storm = Mathf.Clamp01((wx.Cloud - 0.32f) / 0.68f);
            float heat = wx.Heat;
            float dark = Mathf.Clamp01(Mathf.Max(night, storm * 0.7f));
            float wind = wx.Wind * (1f + gust * 0.55f);

            // Celestial arc (world-climate.js): rises screen-left, sets screen-right, stays slightly behind island.
            bool isSun = h >= sunriseHour && h < sunsetHour;
            float arcT = isSun
                ? (h - sunriseHour) / Mathf.Max(0.1f, sunsetHour - sunriseHour)
                : ((h >= sunsetHour ? h - sunsetHour : h + 24f - sunsetHour) / Mathf.Max(0.1f, 24f - sunsetHour + sunriseHour));
            float a = arcT * Mathf.PI;
            float side = -Mathf.Cos(a) * 1.2f;
            float up = Mathf.Max(0.3f, 0.1f + Mathf.Sin(a) * 0.78f);
            Vector3 sunToSky = (ScreenRight * side + ScreenAway * 0.3f + Vector3.up * up).normalized;
            float skyFade = Smooth(Mathf.Clamp01(Mathf.Sin(arcT * Mathf.PI) / 0.22f));

            float sunMul = !isSun
                ? 0.24f * skyFade * night * (1f - storm * 0.75f)
                : wx.Sun * day * skyFade * (1f - storm * 0.48f);
            float hemiMul = Mathf.Lerp(0.62f, wx.Hemi, day) * Mathf.Lerp(1f, 0.75f, heat);
            float fillMul = Mathf.Lerp(0.5f, wx.Fill, day);
            float rimMul = Mathf.Lerp(0.45f, wx.Rim, day) * Mathf.Lerp(1f, 1.15f, gold);

            Vector3 grade = Vector3.Lerp(wx.Grade, new Vector3(1.12f, 0.95f, 0.78f), gold * day);

            Color sunColor;
            if (!isSun)
            {
                sunColor = moonColor;
            }
            else
            {
                float warm = gold * 0.35f + heat * 0.2f;
                // world-climate.js lines 378-382: Three.js setRGB(r,g,b) without "srgb" writes LINEAR RGB
                // (1.0, 0.96, 0.88 at Fair). Convert linear -> sRGB (.gamma) so Unity's Light.color sends exact
                // linear (1.0, 0.96, 0.88) to shaders instead of double-gamma yellowing it to (1.0, 0.913, 0.745)!
                float lr = Mathf.Clamp(Mathf.Lerp(1.0f, grade.x, 0.5f) + warm * 0.08f, 0.5f, 1.4f);
                float lg = Mathf.Clamp(Mathf.Lerp(0.96f, grade.y, 0.5f) - storm * 0.05f, 0.5f, 1.3f);
                float lb = Mathf.Clamp(Mathf.Lerp(0.88f, grade.z, 0.5f) - warm * 0.12f - storm * 0.08f, 0.4f, 1.2f);
                sunColor = new Color(lr, lg, lb, 1f).gamma;
            }

            Color skyAmb = Color.Lerp(hemiSkyDay, hemiSkyNight, night);
            Color groundAmb = Color.Lerp(hemiGroundDay, hemiGroundNight, night);
            Color equatorAmb = Color.Lerp(groundAmb, skyAmb, 0.52f);

            float dim = 0.22f + day * 0.78f;
            Color skyBackdrop = new Color(
                Mathf.Clamp01(wx.Sky.x * dim + lightning * 0.35f),
                Mathf.Clamp01(wx.Sky.y * dim + lightning * 0.40f),
                Mathf.Clamp01(wx.Sky.z * dim + lightning * 0.52f),
                1f);
            Color fogColor = new Color(
                Mathf.Clamp01(wx.Sky.x * dim + 0.12f * day + lightning * 0.25f),
                Mathf.Clamp01(wx.Sky.y * dim + 0.10f * day + lightning * 0.28f),
                Mathf.Clamp01(wx.Sky.z * dim + 0.08f * day + lightning * 0.35f),
                1f);

            // Volume ColorAdjustments filter tint (subtle weather + golden hour color volume)
            Color gradeColor = new Color(
                Mathf.Clamp(grade.x, 0.65f, 1.25f),
                Mathf.Clamp(grade.y, 0.65f, 1.25f),
                Mathf.Clamp(grade.z, 0.65f, 1.25f),
                1f);

            float rays = Smooth(Mathf.Clamp01((wx.Rays - RayThreshold) / (1f - RayThreshold))) *
                         (!isSun ? 0f : skyFade * day) *
                         (1f - storm * 0.55f) *
                         (1f - Mathf.Clamp01(wx.Rain) * 0.6f);

            float st = storm * (1f - night);
            Color charAmb = Color.Lerp(Color.Lerp(charAmbientDay, charAmbientNight, night), charAmbientStorm, st);
            Color charKey = Color.Lerp(Color.Lerp(charKeyDay, charKeyNight, night), charKeyStorm, st);
            float charFace = Mathf.Lerp(Mathf.Lerp(charFaceDay, charFaceNight, night), charFaceStorm, st);
            float charEye = Mathf.Lerp(Mathf.Lerp(charEyeDay, charEyeNight, night), charEyeStorm, st);

            sample = new StylizedLightingSample
            {
                Hour = h,
                Day = day,
                Night = night,
                Golden = gold,
                Storm = storm,
                Heat = heat,
                Dark = dark,
                IsMoon = !isSun,
                StageName = string.IsNullOrEmpty(wx.Name) ? "Fair" : wx.Name,

                SunDirectionToSky = sunToSky,
                FillDirectionToSky = fillPositionDirection.sqrMagnitude > 0.0001f ? fillPositionDirection.normalized : new Vector3(-4f, 6f, 14f).normalized,
                RimDirectionToSky = rimPositionDirection.sqrMagnitude > 0.0001f ? rimPositionDirection.normalized : new Vector3(-14f, 8f, -6f).normalized,

                SunColor = sunColor,
                SunIntensity = sunBaseIntensity * sunMul * (1f + lightning * 2.5f) + lightning * sunBaseIntensity * 1.85f,

                FillColor = Color.Lerp(fillColorDay, fillColorNight, night),
                FillIntensity = fillBaseIntensity * fillMul,

                RimColor = Color.Lerp(rimColorDay, rimColorNight, night),
                RimIntensity = rimBaseIntensity * rimMul,

                AmbientSkyColor = skyAmb,
                AmbientEquatorColor = equatorAmb,
                AmbientGroundColor = groundAmb,
                AmbientIntensity = ambientBaseIntensity * hemiMul * (1f + lightning * 1.2f),

                SkyBackdropColor = skyBackdrop,
                WeatherFogColor = fogColor,
                GradeColor = gradeColor,
                WeatherFog = Mathf.Max(wx.Fog, wx.Rain * 0.6f),
                WeatherWet = Mathf.Clamp01(wet),
                Rain = Mathf.Clamp01(wx.Rain),
                Wind = wind,
                Gust = gust,
                WindPhase = windPhase,
                CloudPhase = cloudPhase,
                Rays = rays,
                Lightning = lightning,
                WaterScale = wx.Water,
                LampGain = 1.25f + night * 1.4f + storm * 0.4f,

                CloudAmount = wx.Clouds,
                CloudCover = Mathf.Lerp(0.8f, 0.34f, Mathf.Clamp01(wx.Clouds)),
                CloudShade = 0.8f * Smooth(Mathf.Clamp01(wx.Clouds / 0.12f)),

                CharAmbient = charAmb,
                CharKey = charKey,
                CharFaceLift = charFace,
                CharEyeMult = charEye,
            };
        }
    }
}
