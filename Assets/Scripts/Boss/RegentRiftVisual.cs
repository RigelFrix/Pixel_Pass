using System.Collections.Generic;
using EtherealStar.Vfx;
using UnityEngine;
using UnityEngine.Rendering;

namespace EtherealStar.Boss
{
    /// <summary>
    /// Thin Boss-side presentation adapter for <see cref="RegentAttack.RiftStomp"/>.
    /// Delegates by default to the reusable, entity-agnostic <see cref="SeismicWaveVfx"/> system
    /// (a low, ground-hugging widening triangular wedge of broken matte stone chunks, warm tan dust,
    /// and popping pebbles with zero emissive glow or tall spires), with fallback support for legacy
    /// <see cref="GeoEarthAscendVfx"/> or basic basalt meshes when explicitly configured.
    /// </summary>
    internal sealed class RegentRiftVisual
    {
        private readonly SeismicWaveVfx seismicWave = new();
        private readonly GeoEarthAscendVfx earthAscend = new();
        private readonly MaterialPropertyBlock glow;
        private Mesh legacyCrown;
        private Mesh legacyWarning;
        private Vector3 origin, centre;
        private Quaternion slope;
        private bool disposed;

        public SeismicWaveVfx SeismicWaveVfx => seismicWave;
        public GeoEarthAscendVfx EarthAscendVfx => earthAscend;
        public bool HasActiveEffects => !disposed && (seismicWave.HasActiveEffects || earthAscend.HasActiveEffects);

        public RegentRiftVisual(MaterialPropertyBlock glowBlock) => glow = glowBlock;

        public void Place(
            Vector3 foot,
            Vector3 target,
            Vector3 normal,
            Vector3 casterForward,
            in RegentStrike strike,
            ColossusBossConfig cfg,
            GeoEarthAscendVfx.GeoGroundSampleFunc groundSampler)
        {
            origin = foot;
            centre = target;
            slope = Quaternion.FromToRotation(Vector3.up, normal);

            SeismicWaveSettings seismicSettings = cfg != null
                ? cfg.ResolveSeismicWaveSettings()
                : SeismicWaveSettings.Default;

            if (seismicSettings.Enabled)
            {
                SeismicWaveVfx.GroundSampleFunc sampler = groundSampler != null
                    ? (Vector3 pos, float probeScale, out Vector3 pt, out Vector3 n) => groundSampler(pos, probeScale, out pt, out n)
                    : null;
                seismicWave.TriggerSeismicWave(
                    foot,
                    target,
                    casterForward,
                    strike.Radius,
                    sampler,
                    in seismicSettings);
                return;
            }

            GeoEarthAscendSettings earthSettings = cfg != null
                ? cfg.ResolveEarthAscendSettings()
                : GeoEarthAscendSettings.Default;

            if (earthSettings.Enabled)
            {
                earthAscend.TriggerEarthAscend(
                    foot,
                    target,
                    normal,
                    strike.Radius,
                    strike.Height,
                    strike.EruptionDelay,
                    groundSampler,
                    in earthSettings);
            }
        }

        public void ReleaseToAutonomousFade()
        {
            earthAscend.ReleasePrimaryToAutonomousFade();
        }

        public void StepAndDraw(
            float dt,
            ColossusBossConfig cfg,
            in RegentStrike strike,
            float t,
            bool activeStomp,
            Camera activeCam,
            int layer)
        {
            if (disposed) return;

            SeismicWaveSettings seismicSettings = cfg != null
                ? cfg.ResolveSeismicWaveSettings()
                : SeismicWaveSettings.Default;

            if (seismicSettings.Enabled || seismicWave.HasActiveEffects)
            {
                seismicWave.StepAndRender(dt, in seismicSettings, activeCam, layer);
                if (!earthAscend.HasActiveEffects) return;
            }

            GeoEarthAscendSettings earthSettings = cfg != null
                ? cfg.ResolveEarthAscendSettings()
                : GeoEarthAscendSettings.Default;

            if (earthSettings.Enabled || earthAscend.HasActiveEffects)
            {
                if (activeStomp && earthSettings.Enabled)
                {
                    float elapsed = Mathf.Max(0f, t - strike.ReleaseEnd);
                    float age = t - strike.Impact;
                    float sink = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.26f, 0.68f, age));
                    earthAscend.SyncPrimaryCombatClock(elapsed, strike.SpikeRise(t), sink);
                }
                else
                {
                    earthAscend.ReleasePrimaryToAutonomousFade();
                }

                earthAscend.StepAndRender(dt, in earthSettings, activeCam, layer);
                return;
            }

            if (activeStomp && cfg != null && Application.isPlaying)
            {
                DrawLegacy(cfg, in strike, t);
            }
        }

        private void DrawLegacy(ColossusBossConfig cfg, in RegentStrike strike, float t)
        {
            if (legacyCrown == null) legacyCrown = BuildLegacyMesh(true);
            if (legacyWarning == null) legacyWarning = BuildLegacyMesh(false);

            float travel = Mathf.InverseLerp(strike.ReleaseEnd, strike.Impact, t);
            float age = t - strike.Impact;
            float sink = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.26f, 0.68f, age));
            if (sink <= 0f) return;

            if (cfg.fissureGlow != null && age < 0.18f)
            {
                var light = new RenderParams(cfg.fissureGlow)
                {
                    matProps = glow, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false
                };
                Vector3 lifted = centre + Vector3.up * 0.055f;
                Graphics.RenderMesh(light, legacyWarning, 0, Matrix4x4.TRS(lifted, slope, Vector3.one * strike.Radius));
                if (travel < 1f)
                    Graphics.RenderMesh(light, legacyWarning, 0, Matrix4x4.TRS(lifted + Vector3.up * 0.008f,
                        slope, Vector3.one * (strike.Radius * Mathf.Lerp(0.96f, 0.08f, travel))));
            }
            if (cfg.spikeStone == null) return;
            var rock = new RenderParams(cfg.spikeStone) { shadowCastingMode = ShadowCastingMode.On, receiveShadows = true };
            for (int i = 0; i < 4; i++)
            {
                float along = (i + 0.5f) * 0.2f;
                float lift = Mathf.SmoothStep(0f, 1f, (travel - along) * 5f);
                if (lift <= 0f) continue;
                Vector3 pos = Vector3.Lerp(origin, centre, along);
                Vector3 size = new(0.36f, (0.18f + along * 0.39f) * lift * sink, 0.36f);
                Graphics.RenderMesh(rock, legacyCrown, 0, Matrix4x4.TRS(pos, Quaternion.Euler(0f, i * 83f, 0f), size));
            }
            float height = Mathf.Lerp(0.12f * travel, strike.Height, strike.SpikeRise(t)) * sink;
            if (height > 0f)
                Graphics.RenderMesh(rock, legacyCrown, 0, Matrix4x4.TRS(centre, Quaternion.identity,
                    new Vector3(strike.Radius, height, strike.Radius)));
        }

        private static Mesh BuildLegacyMesh(bool stone)
        {
            var vertices = new List<Vector3>();
            var colours = new List<Color>();
            void Triangle(Vector3 a, Vector3 b, Vector3 c, float value)
            {
                vertices.Add(a);
                vertices.Add(b);
                vertices.Add(c);
                Color tint = new(value, value, value, 1f);
                colours.Add(tint);
                colours.Add(tint);
                colours.Add(tint);
            }

            static Vector3 Radial(float angle) => new(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
            if (stone)
            {
                for (int i = 0; i <= 8; i++)
                {
                    Vector3 axis = Radial(i * Mathf.PI / 4f);
                    Vector3 root = i == 0 ? Vector3.zero : axis * 0.57f;
                    float width = i == 0 ? 0.49f : 0.31f + 0.05f * Mathf.Cos(i * 4f);
                    float h = i == 0 ? 1f : 0.56f + 0.19f * Mathf.Sin(i * 2.4f);
                    Vector3 lean = axis * (i == 0 ? 0.11f : 0.33f);
                    Vector3 tip = root + lean + Vector3.up * h;
                    for (int j = 0; j < 5; j++)
                    {
                        Vector3 a = Radial(i + j * 2f * Mathf.PI / 5f) * width;
                        Vector3 b = Radial(i + (j + 1) * 2f * Mathf.PI / 5f) * width;
                        Vector3 baseA = root + a - Vector3.up * 0.16f;
                        Vector3 baseB = root + b - Vector3.up * 0.16f;
                        Vector3 ledge = root + lean * 0.42f + Vector3.up * h * 0.53f;
                        Vector3 topA = ledge + a * 0.66f;
                        Vector3 topB = ledge + b * 0.66f;
                        Triangle(baseA, baseB, topA, 0.66f);
                        Triangle(topA, baseB, topB, 0.81f);
                        Triangle(topA, topB, tip, 1.18f);
                    }
                }
            }
            else
            {
                for (int i = 0; i < 48; i++)
                {
                    Vector3 a = Radial(i * Mathf.PI / 24f);
                    Vector3 b = Radial((i + 1) * Mathf.PI / 24f);
                    Triangle(a, b, a * 0.92f, 1f);
                    Triangle(a * 0.92f, b, b * 0.92f, 1f);
                    if (i % 6 == 0) Triangle(a * 0.92f, b * 0.92f, a * 0.42f, 1f);
                }
            }
            var mesh = new Mesh { name = stone ? "Regent basalt crown" : "Regent rift warning" };
            var indices = new int[vertices.Count];
            for (int i = 0; i < indices.Length; i++) indices[i] = i;
            mesh.SetVertices(vertices);
            mesh.SetColors(colours);
            mesh.triangles = indices;
            mesh.RecalculateNormals();
            mesh.UploadMeshData(true);
            return mesh;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            seismicWave.Dispose();
            earthAscend.Dispose();
            if (legacyCrown != null)
            {
                if (Application.isPlaying) Object.Destroy(legacyCrown);
                else Object.DestroyImmediate(legacyCrown);
                legacyCrown = null;
            }
            if (legacyWarning != null)
            {
                if (Application.isPlaying) Object.Destroy(legacyWarning);
                else Object.DestroyImmediate(legacyWarning);
                legacyWarning = null;
            }
        }
    }
}
