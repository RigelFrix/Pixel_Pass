using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace EtherealStar.Boss
{
    // Two reusable meshes. A low ridge races from the foot to the marked point.
    // Only the final crown is dangerous. No debris colliders or spawned GameObjects.
    internal sealed class RegentRiftVisual
    {
        private readonly Mesh crown = BuildMesh(true);
        private readonly Mesh warning = BuildMesh(false);
        private Vector3 origin, centre;
        private Quaternion slope;
        private readonly MaterialPropertyBlock glow;

        public RegentRiftVisual(MaterialPropertyBlock glowBlock) => glow = glowBlock;

        public void Place(Vector3 foot, Vector3 target, Vector3 normal)
        {
            origin = foot;
            centre = target;
            slope = Quaternion.FromToRotation(Vector3.up, normal);
        }

        public void Draw(ColossusBossConfig cfg, in RegentStrike strike, float t)
        {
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
                Graphics.RenderMesh(light, warning, 0, Matrix4x4.TRS(lifted, slope, Vector3.one * strike.Radius));
                if (travel < 1f)
                    Graphics.RenderMesh(light, warning, 0, Matrix4x4.TRS(lifted + Vector3.up * 0.008f,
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
                Graphics.RenderMesh(rock, crown, 0, Matrix4x4.TRS(pos, Quaternion.Euler(0f, i * 83f, 0f), size));
            }
            // A low bed of fractured stone swells under the warning before the tips shoot up.
            float height = Mathf.Lerp(0.12f * travel, strike.Height, strike.SpikeRise(t)) * sink;
            if (height > 0f)
                Graphics.RenderMesh(rock, crown, 0, Matrix4x4.TRS(centre, Quaternion.identity,
                    new Vector3(strike.Radius, height, strike.Radius)));
        }

        private static Mesh BuildMesh(bool stone)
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
                // Flat facets, broken shoulders and outward-leaning, uneven basalt teeth.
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
            Object.Destroy(crown);
            Object.Destroy(warning);
        }
    }
}
