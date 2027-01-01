using NUnit.Framework;
using EtherealStar.Lighting;
using UnityEngine;
using EtherealStar.CameraRig;

namespace EtherealStar.Lighting.Tests
{
    public sealed class LightingSystemTests
    {
        [Test]
        public void DefaultDaylight_9_5h_Fair_SunIsScreenLeftAndBehindIsland()
        {
            StylizedLightingPreset preset = ScriptableObject.CreateInstance<StylizedLightingPreset>();
            try
            {
                preset.Evaluate(9.5f, StylizedWeatherKind.Fair, out StylizedLightingSample s);

                // Camera default yaw 225 deg: screenRight = (-0.707, 0, +0.707), screenAway = (-0.707, 0, -0.707)
                CameraOrbitMath.ComputeGroundAxes(225f, out Vector3 screenAway, out Vector3 screenRight);

                float dotRight = Vector3.Dot(s.SunDirectionToSky, screenRight);
                float dotAway = Vector3.Dot(s.SunDirectionToSky, screenAway);

                Assert.IsFalse(s.IsMoon, "9.5h must be daytime sun.");
                Assert.Less(dotRight, -0.5f, "Morning sun must sit on screen-left so shadows cast right.");
                Assert.Greater(dotAway, 0.15f, "Sun must sit slightly behind island so shadows cast toward viewer.");
                Assert.Greater(s.SunDirectionToSky.y, 0.5f, "Morning sun elevation should be well above horizon.");
                Assert.AreEqual(1f, s.Day, 1e-4f);
                Assert.AreEqual(0f, s.Night, 1e-4f);
                Assert.AreEqual(preset.sunBaseIntensity, s.SunIntensity, 1e-3f);
            }
            finally
            {
                Object.DestroyImmediate(preset);
            }
        }

        [Test]
        public void FillAndRimDirections_MatchRigelFrixScreenSpaceAxes()
        {
            StylizedLightingPreset preset = ScriptableObject.CreateInstance<StylizedLightingPreset>();
            try
            {
                preset.Evaluate(9.5f, StylizedWeatherKind.Fair, out StylizedLightingSample s);
                CameraOrbitMath.ComputeGroundAxes(225f, out Vector3 screenAway, out Vector3 screenRight);

                // Fill is cool bounce from screen-right (away from sun)
                Assert.Greater(Vector3.Dot(s.FillDirectionToSky, screenRight), 0.5f);
                // Rim is warm kiss from behind the island
                Assert.Greater(Vector3.Dot(s.RimDirectionToSky, screenAway), 0.7f);
            }
            finally
            {
                Object.DestroyImmediate(preset);
            }
        }

        [Test]
        public void Midnight_SwitchesToMoonAndNightCharLightFloor()
        {
            StylizedLightingPreset preset = ScriptableObject.CreateInstance<StylizedLightingPreset>();
            try
            {
                preset.Evaluate(0f, StylizedWeatherKind.Fair, out StylizedLightingSample s);

                Assert.IsTrue(s.IsMoon);
                Assert.Greater(s.Night, 0.95f);
                Assert.Greater(s.CharAmbient.b, preset.charAmbientDay.b, "Night character ambient should lift cool blue shadow floor.");
                Assert.Less(s.CharEyeMult, 0.95f, "Night eye brightness multiplier should dim slightly.");
            }
            finally
            {
                Object.DestroyImmediate(preset);
            }
        }

        [Test]
        public void StormWeather_DropsSunAndRaisesWetAndFog()
        {
            StylizedLightingPreset preset = ScriptableObject.CreateInstance<StylizedLightingPreset>();
            try
            {
                preset.Evaluate(12f, StylizedWeatherKind.Fair, out StylizedLightingSample fair);
                preset.Evaluate(12f, StylizedWeatherKind.Storm, out StylizedLightingSample storm);

                Assert.Less(storm.SunIntensity, fair.SunIntensity * 0.25f);
                Assert.Greater(storm.WeatherWet, 0.9f);
                Assert.Greater(storm.WeatherFog, 0.6f);
                Assert.Greater(storm.Rain, 0.9f);
                Assert.AreEqual(0f, storm.Rays, 1e-4f);
                Assert.Greater(storm.GradeColor.b, storm.GradeColor.r, "Storm color grade should shift cool slate-blue.");
            }
            finally
            {
                Object.DestroyImmediate(preset);
            }
        }

        [Test]
        public void WeatherWheel_InterpolatesSmoothlyAcrossFiveStages()
        {
            StylizedWeatherChannels heat = StylizedLightingPreset.EvaluateWheelGoal(1.0f);
            StylizedWeatherChannels fair = StylizedLightingPreset.EvaluateWheelGoal(2.0f);
            StylizedWeatherChannels midCloudRain = StylizedLightingPreset.EvaluateWheelGoal(3.5f);
            StylizedWeatherChannels storm = StylizedLightingPreset.EvaluateWheelGoal(5.0f);

            Assert.AreEqual("Heatwave", heat.Name);
            Assert.AreEqual("Fair", fair.Name);
            Assert.AreEqual("Storm", storm.Name);

            StylizedWeatherChannels cloudy = StylizedLightingPreset.GetWeatherPreset(StylizedWeatherKind.Cloudy);
            StylizedWeatherChannels rain = StylizedLightingPreset.GetWeatherPreset(StylizedWeatherKind.Rain);
            Assert.AreEqual(Mathf.Lerp(cloudy.Rain, rain.Rain, 0.5f), midCloudRain.Rain, 1e-4f);
            Assert.AreEqual(Mathf.Lerp(cloudy.Rays, rain.Rays, 0.5f), midCloudRain.Rays, 1e-4f);
        }

        [Test]
        public void CloudyAndHeatwave_MatchRigelFrixSunRaysAndColorGrading()
        {
            StylizedLightingPreset preset = ScriptableObject.CreateInstance<StylizedLightingPreset>();
            try
            {
                preset.Evaluate(12f, StylizedWeatherKind.Fair, out StylizedLightingSample fair);
                preset.Evaluate(12f, StylizedWeatherKind.Cloudy, out StylizedLightingSample cloudy);
                preset.Evaluate(12f, StylizedWeatherKind.Heatwave, out StylizedLightingSample heat);

                Assert.Greater(cloudy.Rays, 0.8f, "Cloudy weather should emit dramatic volumetric sun rays.");
                Assert.Greater(heat.SunIntensity, fair.SunIntensity * 1.2f, "Heatwave should brighten direct sun.");
                Assert.Greater(heat.GradeColor.r, heat.GradeColor.b, "Heatwave grade should shift warm golden.");
                Assert.Less(heat.Wind, fair.Wind, "Heatwave air should be calmer than Fair.");
            }
            finally
            {
                Object.DestroyImmediate(preset);
            }
        }

        [Test]
        public void LightningFlash_SpikesSunIntensityAndWhitewashGrade()
        {
            StylizedLightingPreset preset = ScriptableObject.CreateInstance<StylizedLightingPreset>();
            try
            {
                StylizedWeatherChannels storm = StylizedLightingPreset.GetWeatherPreset(StylizedWeatherKind.Storm);
                preset.EvaluateChannels(14f, storm, wet: 1f, gust: 0.5f, windPhase: 0f, cloudPhase: 0f, lightning: 0f, out StylizedLightingSample baseStorm);
                preset.EvaluateChannels(14f, storm, wet: 1f, gust: 0.5f, windPhase: 0f, cloudPhase: 0f, lightning: 1f, out StylizedLightingSample flashStorm);

                Assert.Greater(flashStorm.SunIntensity, baseStorm.SunIntensity + 1.5f, "Lightning bolt must dramatically spike scene illumination.");
                Assert.AreEqual(1f, flashStorm.Lightning, 1e-4f);
            }
            finally
            {
                Object.DestroyImmediate(preset);
            }
        }

        [Test]
        public void WindMapGenerator_CreatesCachedSeamlessTileableTexture()
        {
            Texture2D first = StylizedWindMapGenerator.GetOrCreateWindMap();
            Texture2D second = StylizedWindMapGenerator.GetOrCreateWindMap();

            Assert.IsNotNull(first);
            Assert.AreSame(first, second, "Shared wind map must be cached without reallocating.");
            Assert.AreEqual(StylizedWindMapGenerator.Resolution, first.width);
            Assert.AreEqual(StylizedWindMapGenerator.Resolution, first.height);
            Assert.AreEqual(TextureWrapMode.Repeat, first.wrapMode);
            Assert.AreEqual(FilterMode.Bilinear, first.filterMode);
        }

        [Test]
        public void SceneLighting_SteadyStateSettleClimate_EntersZeroMutationFastPath()
        {
            GameObject go = new("TestWeatherHub");
            StylizedLightingPreset preset = ScriptableObject.CreateInstance<StylizedLightingPreset>();
            try
            {
                StylizedSceneLighting hub = go.AddComponent<StylizedSceneLighting>();
                hub.Preset = preset;
                hub.SetWeather(StylizedWeatherKind.Fair, instant: true);

                // Already snapped to Fair goal => SettleClimate must return false so Update skips light/Volume/fog writes
                bool changed = hub.SettleClimate(0.016f);
                Assert.IsFalse(changed, "Settled Fair climate must return false so steady frames skip redundant engine mutations.");

                // Switching weather non-instantly must return true while channels are easing
                hub.SetWeather(StylizedWeatherKind.Storm, instant: false);
                bool transitioning = hub.SettleClimate(0.05f);
                Assert.IsTrue(transitioning, "Active weather transition must return true so lights & fog update smoothly.");
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(preset);
            }
        }

        [Test]
        public void FairDaylight_SunColorAndShadowIntensity_MatchRigelFrixLinearParity()
        {
            StylizedLightingPreset preset = ScriptableObject.CreateInstance<StylizedLightingPreset>();
            try
            {
                preset.Evaluate(9.5f, StylizedWeatherKind.Fair, out StylizedLightingSample s);

                // world-climate.js sets sun linear RGB = (1.0, 0.96, 0.88) at Fair; Unity Light.color is sRGB
                // so s.SunColor.linear must match (1.0, 0.96, 0.88) without double-gamma yellowing.
                Color linSun = s.SunColor.linear;
                Assert.AreEqual(1.00f, linSun.r, 0.015f, "Fair sun linear R must match Three.js 1.00.");
                Assert.AreEqual(0.96f, linSun.g, 0.015f, "Fair sun linear G must match Three.js 0.96.");
                Assert.AreEqual(0.88f, linSun.b, 0.015f, "Fair sun linear B must match Three.js 0.88 (not yellowed).");

                // Three.js MeshToonMaterial divides direct lights by PI (sun=2.95/PI=0.939, hemi=0.62, crisp cool-sky cast shadows=0.98).
                Assert.AreEqual(0.96f, preset.sunBaseIntensity, 0.02f);
                Assert.AreEqual(0.62f, preset.ambientBaseIntensity, 0.01f);
                Assert.AreEqual(0.98f, preset.sunShadowStrength, 0.01f);
                Assert.AreEqual(0.06f, preset.basePostExposure, 0.01f);
            }
            finally
            {
                Object.DestroyImmediate(preset);
            }
        }

        [Test]
        public void RainWeather_PreservesReadableOvercastLightingAndRichCharacterPalette()
        {
            StylizedLightingPreset preset = ScriptableObject.CreateInstance<StylizedLightingPreset>();
            try
            {
                preset.Evaluate(9.5f, StylizedWeatherKind.Fair, out StylizedLightingSample fair);
                preset.Evaluate(9.5f, StylizedWeatherKind.Rain, out StylizedLightingSample rain);

                Assert.Greater(rain.SunIntensity, fair.SunIntensity * 0.25f, "Rain should retain soft overcast directional modeling.");
                Assert.Less(rain.SunIntensity, fair.SunIntensity * 0.55f, "Rain sun must stay noticeably dimmer than Fair.");
                Assert.Greater(rain.GradeColor.b, rain.GradeColor.r, "Rain grade should stay cool-toned.");
                Assert.Greater(rain.CharAmbient.b, rain.CharAmbient.r + 0.10f, "Rain character shadow floor should stay rich indigo-blue, not flat grey.");
                Assert.GreaterOrEqual(rain.CharEyeMult, 0.88f, "Character eyes must stay vivid and readable in rain.");
            }
            finally
            {
                Object.DestroyImmediate(preset);
            }
        }
    }
}
