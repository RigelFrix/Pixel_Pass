using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace EtherealStar.World.Island.Editor
{
    /// <summary>
    /// High-craft procedural mesh & baked texture factory matching RigelFrix.github.io's
    /// world-island.js 1:1:
    /// - Exact linear-space ground paint (640x640) with grass patches, paths, shoreline sand,
    ///   wet tide line, riverbed, sunlit lips, and two-step cliff AO.
    /// - Exact 384x128 3-tile botanical foliage atlas (Bush sprig, Pine needle spray, Tree 3-twig)
    ///   with 4x supersampled antialiased cutout alpha and midrib/rim shading.
    /// - Core + botanical leaf-card shells (cardShell + leafBall + coreBall + limb) for Round Trees,
    ///   Pine Trees, and Bushes with core-transferred smooth spherical normals and UV2 flutter data.
    /// - Smoothly beveled chiseled rocks (chisel, detail=3, softMin cut planes), beveled basalt
    ///   cliffs, RoundedBox architecture/props, and world-space painterly weathering (mossy tops,
    ///   sunlit/slate shading, warm/cool tone drift, vertical cliff streaks, bottom-to-top AO).
    /// - Proper Color32 vertex colors (sRGB-encoded so Unity Linear URP hardware-decodes them
    ///   faithfully with zero washed-out gamma error).
    /// </summary>
    public static class IslandMeshFactory
    {
        // Exact ISLE concept-board palette from world-island.js lines 13-56 (sRGB values)
        public static readonly Color ColGrass = Hex("#7cb236");
        public static readonly Color ColGrassDeep = Hex("#5a952e");
        public static readonly Color ColGrassTop = Hex("#93c33f");
        public static readonly Color ColGrassSun = Hex("#a9cc3e");
        public static readonly Color ColGrassShade = Hex("#3f7d38");
        public static readonly Color ColMoss = Hex("#5a8a3a");
        public static readonly Color ColMossTop = Hex("#6f9240");
        public static readonly Color ColAlgae = Hex("#4b6a57");
        public static readonly Color ColSand = Hex("#e2c68e");
        public static readonly Color ColSandLight = Hex("#edd6a4");
        public static readonly Color ColSandDark = Hex("#caa874");
        public static readonly Color ColSandWet = Hex("#c7a16a");
        public static readonly Color ColSeabed = Hex("#4d9db8");
        public static readonly Color ColDirt = Hex("#c8a26c");
        public static readonly Color ColRock = Hex("#8f8e97");
        public static readonly Color ColRockDeep = Hex("#6c6d80");
        public static readonly Color ColRockLight = Hex("#aba7a4");
        public static readonly Color ColRockWarm = Hex("#b8a894");
        public static readonly Color ColRockCool = Hex("#7b809c");
        public static readonly Color ColRuin = Hex("#cabda4");
        public static readonly Color ColRuinDeep = Hex("#9f9584");
        public static readonly Color ColWood = Hex("#9a6842");
        public static readonly Color ColWoodDeep = Hex("#6b472c");
        public static readonly Color ColPlank = Hex("#bb8a5a");
        public static readonly Color ColIron = Hex("#3b3d4a");
        public static readonly Color ColCloth = Hex("#f3e7c8");
        public static readonly Color ColClothRed = Hex("#e2574a");
        public static readonly Color ColStar = Hex("#ffd36a");

        // Exact world-island.js lines 795-800 botanical foliage ramps (converted to Linear for blending)
        private static readonly Color[] BarkRampLin = ToLinearArray("#5a3b2a", "#7d5236", "#a07250");
        private static readonly Color[] LeafRampLin = ToLinearArray("#2b5a30", "#3f7b38", "#5f9f40", "#86c34b", "#b4df68");
        private static readonly Color[] LeafCoreLin = ToLinearArray("#163a22", "#1f4a2a", "#2b5c31");
        private static readonly Color[] NeedleRampLin = ToLinearArray("#285c3c", "#367849", "#4f9551", "#76b65e", "#a2d277");
        private static readonly Color[] NeedleCoreLin = ToLinearArray("#1a4430", "#225236", "#2d6340");
        private static readonly Color[] BushRampLin = ToLinearArray("#2b5c2f", "#40803a", "#66a843", "#90cc4e", "#b9e36c");

        // Sun direction in Unity space matching Three.js SUN_DIR = (-25, 30, 11) -> Unity (11, 30, -25)
        private static readonly Vector3 WeatherSunDir = new Vector3(11f, 30f, -25f).normalized;

        private const int LeafTile = 0;
        private const int NeedleTile = 1;
        private const int TwigTile = 2;
        private const int TileCount = 3;

        public enum WeatherKind
        {
            None,
            Stone,
            Ruin,
            Wood
        }

        public static Color Hex(string hex)
        {
            return ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.magenta;
        }

        public static Color HexLinear(string hex) => Hex(hex).linear;

        private static Color[] ToLinearArray(params string[] hexes)
        {
            Color[] arr = new Color[hexes.Length];
            for (int i = 0; i < hexes.Length; i++) arr[i] = Hex(hexes[i]).linear;
            return arr;
        }

        /// <summary>
        /// Converts a Linear RGB Color into sRGB Color32 (exact match to Three.js convertLinearToSRGB()).
        /// </summary>
        public static Color32 LinearToSrgb32(Color linearCol, byte alpha = 255)
        {
            Color g = linearCol.gamma;
            return new Color32(
                (byte)Mathf.Clamp(Mathf.RoundToInt(g.r * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(g.g * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(g.b * 255f), 0, 255),
                alpha);
        }

        private static float Smooth(float value, float edge0, float edge1)
        {
            float t = Mathf.Clamp01((value - edge0) / Mathf.Max(1e-5f, edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static float Cut(float value, float edge) => Smooth(value, edge - 0.01f, edge + 0.01f);

        private static float Hash3(float x, float y, float z)
        {
            float v = Mathf.Sin(x * 127.1f + y * 311.7f + z * 74.7f) * 43758.5453f;
            return v - Mathf.Floor(v);
        }

        private static Color PickRampLinear(Color[] linearStops, float t)
        {
            t = Mathf.Clamp(t, 0f, 0.9999f);
            float f = t * (linearStops.Length - 1);
            int i = Mathf.FloorToInt(f);
            float frac = f - i;
            float s = frac * frac * (3f - 2f * frac);
            return Color.Lerp(linearStops[i], linearStops[i + 1], s);
        }

        // ------------------------------------------------------------------
        // 1. Botanical 3-Tile Foliage Atlas (exact world-island.js lines 627-704)
        // ------------------------------------------------------------------

        private struct LeafDef
        {
            public float bx, by, angle, len, half;
        }

        private struct StemDef
        {
            public float bx, by, angle, len;
        }

        private struct NeedleDef
        {
            public float s, side, len;
        }

        public static Texture2D BuildFoliageAtlasTexture(string atlasPath)
        {
            const int W = 128;
            const int width = W * TileCount;
            const int height = W;

            List<LeafDef> bushLeaves = new();
            List<StemDef> bushStems = new();
            BuildSprig(0.5f, 0.04f, 0f, 0.62f, 13, 0.34f, 0.09f, 1, bushLeaves, bushStems);

            List<LeafDef> twigLeaves = new();
            List<StemDef> twigStems = new();
            float[][] twigSpecs = { new[] { -0.55f, 0.60f }, new[] { 0.55f, 0.60f }, new[] { 0f, 0.82f } };
            for (int j = 0; j < twigSpecs.Length; j++)
            {
                BuildSprig(0.5f, 0.04f, twigSpecs[j][0], twigSpecs[j][1], 9, 0.17f, 0.052f, j + 3, twigLeaves, twigStems);
            }

            List<NeedleDef> needles = new();
            for (int k = 0; k < 22; k++)
            {
                float s = 0.06f + (k / 21f) * 0.84f;
                needles.Add(new NeedleDef { s = s, side = (k % 2 == 1) ? 1f : -1f, len = 0.42f * (1f - s * 0.6f) });
            }

            float EvalTile(int tile, float fx, float fy)
            {
                if (tile == NeedleTile)
                {
                    float dx = fx - 0.5f;
                    if (Mathf.Abs(dx) < 0.03f && fy < 0.95f) return 0.72f;
                    for (int i = 0; i < needles.Count; i++)
                    {
                        NeedleDef nd = needles[i];
                        float t = (dx * nd.side) / nd.len;
                        if (t <= -0.02f || t >= 1f) continue;
                        float along = fy - (nd.s + t * nd.len * 0.6f);
                        if (Mathf.Abs(along) < 0.05f * (1f - t * 0.55f)) return 0.80f + t * 0.20f;
                    }
                    return -1f;
                }

                List<LeafDef> leaves = (tile == LeafTile) ? bushLeaves : twigLeaves;
                List<StemDef> stems = (tile == LeafTile) ? bushStems : twigStems;
                for (int i = leaves.Count - 1; i >= 0; i--)
                {
                    LeafDef lf = leaves[i];
                    float dx = fx - lf.bx;
                    float dy = fy - lf.by;
                    float sinA = Mathf.Sin(lf.angle);
                    float cosA = Mathf.Cos(lf.angle);
                    float s = (dx * sinA + dy * cosA) / lf.len;
                    float w = (dx * cosA - dy * sinA) / lf.half;
                    if (s <= 0f || s >= 1f) continue;
                    float edge = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * Mathf.Pow(s, 0.85f))), 0.55f);
                    if (Mathf.Abs(w) >= edge) continue;
                    float rim = (Mathf.Abs(w) / Mathf.Max(edge, 1e-4f) > 0.82f) ? 0.84f : 1f;
                    float rib = (Mathf.Abs(w) < 0.08f && s < 0.8f) ? 0.90f : 1f;
                    return (0.74f + s * 0.26f + (i % 3) * 0.03f) * rim * rib;
                }

                for (int i = 0; i < stems.Count; i++)
                {
                    StemDef st = stems[i];
                    float dx = fx - st.bx;
                    float dy = fy - st.by;
                    float sinA = Mathf.Sin(st.angle);
                    float cosA = Mathf.Cos(st.angle);
                    float s = dx * sinA + dy * cosA;
                    if (s > 0f && s < st.len && Mathf.Abs(dx * cosA - dy * sinA) < 0.012f) return 0.60f;
                }

                return -1f;
            }

            Color32[] pixels = new Color32[width * height];
            for (int py = 0; py < height; py++)
            {
                for (int px = 0; px < width; px++)
                {
                    int tile = px / W;
                    int lx = px % W;
                    float cover = 0f;
                    float shadeSum = 0f;
                    int shadeCount = 0;
                    for (int s = 0; s < 4; s++)
                    {
                        float fx = (lx + (s % 2) * 0.5f + 0.25f) / W;
                        float fy = (py + (s >> 1) * 0.5f + 0.25f) / W;
                        float sh = EvalTile(tile, fx, fy);
                        if (sh >= 0f)
                        {
                            cover += 0.25f;
                            shadeSum += sh;
                            shadeCount++;
                        }
                    }

                    float centerShade = EvalTile(tile, (lx + 0.5f) / W, (py + 0.5f) / W);
                    float shade = (centerShade >= 0f)
                        ? centerShade
                        : (shadeCount > 0 ? shadeSum / shadeCount : 0.84f);

                    byte rgb = (byte)Mathf.Clamp(Mathf.RoundToInt(shade * 255f), 0, 255);
                    byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(cover * 255f), 0, 255);
                    pixels[py * width + px] = new Color32(rgb, rgb, rgb, a);
                }
            }

            return SaveTexturePng(atlasPath, width, height, pixels, isSrgb: true, clampWrap: true, alphaIsTransparency: true);
        }

        private static void BuildSprig(
            float bx, float by, float angle, float stem, int count, float len, float half, int seed,
            List<LeafDef> leaves, List<StemDef> stems)
        {
            stems.Add(new StemDef { bx = bx, by = by, angle = angle, len = stem });
            for (int k = 0; k < count; k++)
            {
                float t = (k + 0.5f) / count;
                float side = (k % 2 == 1) ? 1f : -1f;
                float x = bx + Mathf.Sin(angle) * stem * t * 0.92f;
                float y = by + Mathf.Cos(angle) * stem * t * 0.92f;
                leaves.Add(new LeafDef
                {
                    bx = x,
                    by = y,
                    angle = angle + side * (1.15f - t * 0.95f) + (Hash3(k, seed, 2) - 0.5f) * 0.25f,
                    len = len * (1f - t * 0.18f),
                    half = half
                });
            }
        }

        /// <summary>
        /// Generates the 64x64 curving grass-tuft and accent-tuft cutout masks (exact world-island.js lines 2317-2357).
        /// </summary>
        public static void BuildGrassBladeTextures(string leafPath, string accentPath, out Texture2D leafTex, out Texture2D accentTex)
        {
            float[][] leafBlades =
            {
                new[] { 0.50f, 0.56f, 0.98f, 0.09f },
                new[] { 0.42f, 0.14f, 0.74f, 0.08f },
                new[] { 0.58f, 0.88f, 0.80f, 0.08f },
                new[] { 0.36f, 0.30f, 0.46f, 0.07f },
                new[] { 0.64f, 0.72f, 0.52f, 0.07f },
            };
            float[][] accentBlades =
            {
                new[] { 0.50f, 0.46f, 1.00f, 0.070f },
                new[] { 0.44f, 0.16f, 0.86f, 0.065f },
                new[] { 0.56f, 0.84f, 0.90f, 0.065f },
                new[] { 0.40f, 0.30f, 0.62f, 0.060f },
                new[] { 0.60f, 0.66f, 0.70f, 0.060f },
            };

            leafTex = BuildGrassMaskPng(leafPath, leafBlades);
            accentTex = BuildGrassMaskPng(accentPath, accentBlades);
        }

        private static Texture2D BuildGrassMaskPng(string path, float[][] blades)
        {
            const int W = 64;
            Color32[] pixels = new Color32[W * W];
            for (int py = 0; py < W; py++)
            {
                for (int px = 0; px < W; px++)
                {
                    float cover = 0f;
                    for (int s = 0; s < 4; s++)
                    {
                        float fx = (px + (s % 2) * 0.5f + 0.25f) / W;
                        float fy = (py + (s >> 1) * 0.5f + 0.25f) / W;
                        bool hit = false;
                        for (int b = 0; b < blades.Length; b++)
                        {
                            float x0 = blades[b][0];
                            float x1 = blades[b][1];
                            float top = blades[b][2];
                            float w = blades[b][3];
                            float t = fy / top;
                            if (t > 1f) continue;
                            float cx = x0 + (x1 - x0) * Mathf.Pow(t, 1.7f);
                            float halfW = w * Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow(t, 4f))) * (1f - t * 0.3f);
                            if (Mathf.Abs(fx - cx) < halfW)
                            {
                                hit = true;
                                break;
                            }
                        }
                        if (hit) cover += 0.25f;
                    }
                    byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(cover * 255f), 0, 255);
                    pixels[py * W + px] = new Color32(255, 255, 255, a);
                }
            }
            return SaveTexturePng(path, W, W, pixels, isSrgb: true, clampWrap: true, alphaIsTransparency: true);
        }

        // ------------------------------------------------------------------
        // 2. Terrain Mesh & Linear-Space Baked GroundPaint / GrassMask
        // ------------------------------------------------------------------

        public static void BuildTerrainMeshAndTextures(
            string meshPath,
            string groundTexPath,
            string grassMaskPath,
            out Mesh terrainMesh,
            out Texture2D groundTex,
            out float[] hgrid,
            out bool[] sgrid,
            out Color[] groundLinearGrid,
            out float[] grassMaskGrid,
            out int groundTexSize)
        {
            const int size = IslandMapMath.GridSize;
            const float min = IslandMapMath.GridMin;
            const float cell = IslandMapMath.GridCell;
            const float span = IslandMapMath.GridSpan;

            hgrid = new float[size * size];
            sgrid = new bool[size * size];

            for (int j = 0; j < size; j++)
            {
                for (int i = 0; i < size; i++)
                {
                    float xT = min + (i + 0.5f) * cell;
                    float zT = min + (j + 0.5f) * cell;
                    Vector2 uv = IslandMapMath.ThreeXZToUV(xT, zT);
                    IslandMapMath.TerrainSample sample = IslandMapMath.TerrainAtUV(uv.x, uv.y);
                    hgrid[j * size + i] = sample.Height;
                    sgrid[j * size + i] = sample.Stair != null;
                }
            }

            float[] hLocal = hgrid;
            float HAt(int i, int j)
            {
                if (i < 0 || j < 0 || i >= size || j >= size) return -3f;
                return hLocal[j * size + i];
            }

            float HBil(float xT, float zT)
            {
                float fx = (xT - min) / cell - 0.5f;
                float fz = (zT - min) / cell - 0.5f;
                int i = Mathf.FloorToInt(fx);
                int j = Mathf.FloorToInt(fz);
                float a = fx - i;
                float b = fz - j;
                return (HAt(i, j) * (1f - a) + HAt(i + 1, j) * a) * (1f - b)
                     + (HAt(i, j + 1) * (1f - a) + HAt(i + 1, j + 1) * a) * b;
            }

            void Relief(float xT, float zT, float y, out float up, out float down)
            {
                int ci = Mathf.FloorToInt((xT - min) / cell);
                int cj = Mathf.FloorToInt((zT - min) / cell);
                up = 0f;
                down = 0f;
                for (int q = -3; q <= 3; q++)
                {
                    for (int p = -3; p <= 3; p++)
                    {
                        if (p == 0 && q == 0) continue;
                        float h = HAt(ci + p, cj + q);
                        float fall = 1f / (1f + Mathf.Sqrt(p * p + q * q) * 0.35f);
                        up = Mathf.Max(up, (h - y) * fall);
                        down = Mathf.Max(down, (y - h) * fall);
                    }
                }
            }

            // Pre-convert palette colors to Linear (exact match to Three.js THREE.Color linear blending)
            Color linGrass = ColGrass.linear;
            Color linGrassDeep = ColGrassDeep.linear;
            Color linGrassTop = ColGrassTop.linear;
            Color linGrassSun = ColGrassSun.linear;
            Color linGrassShade = ColGrassShade.linear;
            Color linMoss = ColMoss.linear;
            Color linSand = ColSand.linear;
            Color linSandLight = ColSandLight.linear;
            Color linSandDark = ColSandDark.linear;
            Color linSandWet = ColSandWet.linear;
            Color linSeabed = ColSeabed.linear;
            Color linDirt = ColDirt.linear;
            Color linRock = ColRock.linear;
            Color linRockDeep = ColRockDeep.linear;
            Color linRockWarm = ColRockWarm.linear;
            Color linRockCool = ColRockCool.linear;
            Color linRuin = ColRuin.linear;
            Color linRuinDeep = ColRuinDeep.linear;

            const int texSize = 640;
            groundTexSize = texSize;
            float texel = span / texSize;
            Color32[] groundPixels = new Color32[texSize * texSize];
            Color32[] grassPixels = new Color32[texSize * texSize];
            groundLinearGrid = new Color[texSize * texSize];
            grassMaskGrid = new float[texSize * texSize];

            Vector2 shrineAt = IslandMapMath.SpotShrineUV;
            Vector2 plazaAt = IslandMapMath.SpotPlazaUV;
            Vector2 campAt = IslandMapMath.SpotCampUV;
            Vector2 landingAt = IslandMapMath.SpotLandingUV;

            for (int j = 0; j < texSize; j++)
            {
                for (int i = 0; i < texSize; i++)
                {
                    float xT = min + (i + 0.5f) * texel;
                    float zT = min + (j + 0.5f) * texel;
                    float y = HBil(xT, zT);
                    Color c = linSeabed;
                    float grassHere = 0f;

                    if (y > -2.6f)
                    {
                        float gx = (HBil(xT + 0.25f, zT) - HBil(xT - 0.25f, zT)) / 0.5f;
                        float gz = (HBil(xT, zT + 0.25f) - HBil(xT, zT - 0.25f)) / 0.5f;
                        float ny = 1f / Mathf.Sqrt(1f + gx * gx + gz * gz);

                        Vector2 uv = IslandMapMath.ThreeXZToUV(xT, zT);
                        float u = uv.x;
                        float v = uv.y;
                        IslandMapMath.TerrainSample t = IslandMapMath.TerrainAtUV(u, v);
                        float grain = IslandMapMath.Fbm(u * 0.35f + 11f, v * 0.35f - 4f);
                        Relief(xT, zT, y, out float up, out float down);

                        if (ny < 0.62f)
                        {
                            c = Color.Lerp(linRock, linRockDeep, Mathf.Clamp01(grain * 1.2f - 0.1f + (y < 1f ? 0.35f : 0f)));
                            float tone = IslandMapMath.Fbm(u * 0.16f, v * 0.16f + y * 0.08f);
                            c = Color.Lerp(c, tone > 0.5f ? linRockWarm : linRockCool, Mathf.Abs(tone - 0.5f) * 1.1f);
                        }
                        else if (t.Stair != null)
                        {
                            c = Color.Lerp(linRuin, linRuinDeep, grain);
                        }
                        else if (t.Region == null && y < 1.1f)
                        {
                            // Shoreline sand / wet tide line / seabed (exact world-island.js lines 1403-1417)
                            if (y < -0.08f)
                            {
                                c = Color.Lerp(linSandWet, linSeabed, Mathf.Clamp01(-y / 2.2f));
                            }
                            else
                            {
                                c = linSand;
                                float drift = IslandMapMath.Fbm(u * 0.22f - 17f, v * 0.22f + 5f);
                                c = Color.Lerp(c, linSandLight, Cut(drift, 0.56f) * 0.7f);
                                c = Color.Lerp(c, linSandDark, (1f - Cut(drift, 0.40f)) * 0.6f);
                                float ripple = Mathf.Sin((u * 0.8f + v * 1.9f) * 2.2f + IslandMapMath.Fbm(u * 0.5f, v * 0.5f) * 6f);
                                if (y > 0.2f) c = Color.Lerp(c, linSandDark, Cut(ripple, 0.90f) * 0.35f);
                                float tide = 0.2f + (IslandMapMath.Fbm(u * 0.6f, v * 0.6f) - 0.5f) * 0.12f;
                                c = Color.Lerp(c, linSandWet, (1f - Cut(y, tide)) * 0.8f);
                                float trodden = IslandMapMath.PathDist(u, v) - (grain - 0.5f) * 0.6f;
                                c = Color.Lerp(c, linSandDark, (1f - Cut(trodden, 0.7f)) * 0.5f);
                            }
                        }
                        else
                        {
                            bool top = t.Region != null && t.Region.Height >= IslandMapMath.LevelTop;
                            c = linGrass;
                            if (top) c = Color.Lerp(c, linGrassTop, 0.35f);
                            float p2 = IslandMapMath.Fbm(u * 0.11f + 40f, v * 0.11f - 13f);
                            float p3 = IslandMapMath.Fbm(u * 0.10f - 23f, v * 0.10f + 31f);
                            c = Color.Lerp(c, linGrassSun, Cut(p2, 0.56f) * 0.75f);
                            c = Color.Lerp(c, linGrassShade, Cut(p3, 0.60f) * 0.60f);
                            c = Color.Lerp(c, linGrassDeep, Cut(grain, 0.64f) * 0.45f);
                            grassHere = 1f;

                            if (ny < 0.85f)
                            {
                                c = Color.Lerp(c, linMoss, 0.60f);
                                grassHere = 0f;
                            }

                            float path = IslandMapMath.PathDist(u, v) - (grain - 0.5f) * 0.5f;
                            float dirt = 1f - Cut(path, 0.55f);
                            c = Color.Lerp(c, linDirt, dirt * 0.90f + (1f - Cut(path, 0.68f)) * (1f - dirt) * 0.40f);
                            grassHere *= Cut(path, 0.75f);

                            if (top && Vector2.Distance(uv, shrineAt) < 5.2f * IslandMapMath.K)
                            {
                                c = Color.Lerp(c, linRuin, 0.60f);
                                grassHere *= 0.25f;
                            }

                            float plaza = Vector2.Distance(uv, plazaAt) / IslandMapMath.K - (grain - 0.5f) * 0.8f;
                            if (plaza < 3.1f)
                            {
                                c = Color.Lerp(c, linDirt, 0.85f * Cut(-plaza, -2.9f));
                                grassHere *= Cut(plaza, 2.9f);
                            }

                            float camp = Vector2.Distance(uv, campAt) / IslandMapMath.K - (grain - 0.5f) * 1.2f;
                            c = Color.Lerp(c, linDirt, (1f - Cut(camp, 1.8f)) * 0.75f + (1f - Cut(camp, 2.6f)) * Cut(camp, 1.8f) * 0.35f);
                            grassHere *= Cut(camp, 2.4f);

                            if (t.Region != null && t.Region.Name == "ground")
                            {
                                float court = Vector2.Distance(uv, landingAt) / IslandMapMath.K - (grain - 0.5f) * 0.35f;
                                c = Color.Lerp(c, linDirt, (1f - Cut(court, 3.6f)) * 0.70f);
                                grassHere *= Cut(court, 3.8f);
                            }

                            if (IslandMapMath.RiverDist(u, v) < IslandMapMath.RiverWidth + 0.2f)
                            {
                                c = linSeabed;
                                grassHere = 0f;
                            }

                            if (down > 0.9f)
                            {
                                c = Color.Lerp(c, linGrassTop, 0.35f);
                            }
                        }

                        float ao = Cut(up, 0.9f) * 0.5f + Cut(up, 2.0f) * 0.5f;
                        if (ao > 0f)
                        {
                            c.r *= (1f - ao * 0.36f);
                            c.g *= (1f - ao * 0.28f);
                            c.b *= (1f - ao * 0.12f);
                        }
                    }

                    int idx = j * texSize + i;
                    groundLinearGrid[idx] = c;
                    grassMaskGrid[idx] = grassHere;
                    groundPixels[idx] = LinearToSrgb32(c);
                    byte gm = (byte)Mathf.Clamp(Mathf.RoundToInt(grassHere * 255f), 0, 255);
                    grassPixels[idx] = new Color32(gm, gm, gm, 255);
                }
            }

            groundTex = SaveTexturePng(groundTexPath, texSize, texSize, groundPixels, isSrgb: true, clampWrap: true);
            SaveTexturePng(grassMaskPath, texSize, texSize, grassPixels, isSrgb: false, clampWrap: true);

            // Build Jittered Terrain Mesh mapped to Unity LH (x_u = z_t, y_u = y_t, z_u = x_t)
            int n = size + 1;
            Vector3[] verts = new Vector3[n * n];
            Vector2[] uvs = new Vector2[n * n];
            float[] py = new float[n * n];

            for (int j = 0; j < n; j++)
            {
                for (int i = 0; i < n; i++)
                {
                    int k = j * n + i;
                    bool edge = i == 0 || j == 0 || i == size || j == size;
                    float xT = min + i * cell + (edge ? 0f : (IslandMapMath.Rand(i * 1.7f, j * 3.1f) - 0.5f) * 0.22f);
                    float zT = min + j * cell + (edge ? 0f : (IslandMapMath.Rand(i * 2.9f + 7f, j * 1.3f) - 0.5f) * 0.22f);
                    float y = IslandMapMath.HeightAtThree(xT, zT);
                    py[k] = y;
                    verts[k] = IslandMapMath.ThreeToUnity(xT, y, zT);
                    uvs[k] = new Vector2((xT - min) / span, (zT - min) / span);
                }
            }

            List<int> tris = new List<int>(size * size * 6);
            for (int j = 0; j < size; j++)
            {
                for (int i = 0; i < size; i++)
                {
                    int k00 = j * n + i;
                    int k10 = k00 + 1;
                    int k01 = k00 + n;
                    int k11 = k01 + 1;
                    if (Mathf.Max(Mathf.Max(py[k00], py[k10]), Mathf.Max(py[k01], py[k11])) < -2.9f) continue;

                    if (Mathf.Abs(py[k00] - py[k11]) <= Mathf.Abs(py[k10] - py[k01]))
                    {
                        tris.Add(k00); tris.Add(k11); tris.Add(k01);
                        tris.Add(k00); tris.Add(k10); tris.Add(k11);
                    }
                    else
                    {
                        tris.Add(k00); tris.Add(k10); tris.Add(k01);
                        tris.Add(k10); tris.Add(k11); tris.Add(k01);
                    }
                }
            }

            Mesh mesh = new Mesh { name = "Island_Terrain", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            terrainMesh = SaveMeshAsset(mesh, meshPath);
        }

        // ------------------------------------------------------------------
        // 3. Flowing Stream & Waterfall Sheets (exact world-island.js lines 2536-2654)
        // ------------------------------------------------------------------

        public static Mesh BuildStreamMesh(string meshPath, out List<Vector3> splashPositionsUnity)
        {
            splashPositionsUnity = new List<Vector3>();
            Vector2[] pts = IslandMapMath.RiverPointsUV;
            List<(float xT, float zT, float h, float dxT, float dzT)> samples = new();

            for (int k = 1; k < pts.Length; k++)
            {
                Vector2 a = pts[k - 1];
                Vector2 b = pts[k];
                float len = Vector2.Distance(a, b);
                int steps = Mathf.CeilToInt(len / 0.2f);
                Vector2 dirUV = (b - a) / Mathf.Max(len, 1e-4f);
                float dxT = (dirUV.x + dirUV.y) * IslandMapMath.S;
                float dzT = (dirUV.y - dirUV.x) * IslandMapMath.S;

                for (int s = (k == 1 ? 0 : 1); s <= steps; s++)
                {
                    Vector2 uv = Vector2.Lerp(a, b, s / (float)steps);
                    Vector2 xzT = IslandMapMath.UVToThreeXZ(uv.x, uv.y);
                    samples.Add((xzT.x, xzT.y, IslandMapMath.HeightAtThree(xzT.x, xzT.y), dxT, dzT));
                }
            }

            List<Vector3> verts = new();
            List<Vector2> uvs = new();
            List<Color32> cols = new();
            List<int> tris = new();

            void QuadStrip(List<(Vector3 left, Vector3 right, float along)> rows, bool isFall)
            {
                int baseIdx = verts.Count;
                byte fallByte = isFall ? (byte)255 : (byte)0;
                Color32 fc = new(fallByte, 255, 255, 255);
                for (int r = 0; r < rows.Count; r++)
                {
                    verts.Add(rows[r].left);
                    verts.Add(rows[r].right);
                    uvs.Add(new Vector2(0f, rows[r].along));
                    uvs.Add(new Vector2(1f, rows[r].along));
                    cols.Add(fc);
                    cols.Add(fc);
                }

                for (int k = 0; k < rows.Count - 1; k++)
                {
                    int a = baseIdx + k * 2;
                    tris.Add(a); tris.Add(a + 1); tris.Add(a + 2);
                    tris.Add(a + 1); tris.Add(a + 3); tris.Add(a + 2);
                }
            }

            List<(float xT, float zT, float h, float dxT, float dzT)> run = new();
            float travelled = 0f;
            float w = IslandMapMath.RiverWidth;

            float FlushRun()
            {
                if (run.Count < 2) return float.NaN;
                float maxH = float.NegativeInfinity;
                for (int r = 0; r < run.Count; r++) maxH = Mathf.Max(maxH, run[r].h);
                float lvl = maxH + 0.06f;

                List<(Vector3 left, Vector3 right, float along)> rows = new(run.Count);
                for (int k = 0; k < run.Count; k++)
                {
                    var s = run[k];
                    float wide = w * (0.9f + IslandMapMath.Fbm(s.xT * 0.5f, s.zT * 0.5f) * 0.3f);
                    float px = -s.dzT;
                    float pz = s.dxT;
                    if (k > 0)
                    {
                        travelled += Mathf.Sqrt(
                            (s.xT - run[k - 1].xT) * (s.xT - run[k - 1].xT) +
                            (s.zT - run[k - 1].zT) * (s.zT - run[k - 1].zT));
                    }

                    Vector3 leftU = IslandMapMath.ThreeToUnity(s.xT + px * wide, lvl, s.zT + pz * wide);
                    Vector3 rightU = IslandMapMath.ThreeToUnity(s.xT - px * wide, lvl, s.zT - pz * wide);
                    rows.Add((leftU, rightU, travelled));
                }

                QuadStrip(rows, isFall: false);
                return lvl;
            }

            float level = samples[0].h;
            for (int k = 0; k < samples.Count; k++)
            {
                var s = samples[k];
                if (s.h > level - 0.5f)
                {
                    run.Add(s);
                    continue;
                }

                float flushed = FlushRun();
                float lastLevel = float.IsNaN(flushed) ? level + 0.06f : flushed;
                var top = run.Count > 0 ? run[run.Count - 1] : s;
                int e = k;
                while (e + 1 < samples.Count && samples[e + 1].h < samples[e].h - 0.12f) e++;
                var bottomSample = samples[Mathf.Min(e + 1, samples.Count - 1)];
                float floor = Mathf.Max(bottomSample.h, 0f) + 0.06f;
                float px = -top.dzT;
                float pz = top.dxT;
                float fx = bottomSample.xT;
                float fz = bottomSample.zT;

                List<(Vector3 left, Vector3 right, float along)> rows = new();
                const int steps = 8;
                float wide = w * 1.05f;
                rows.Add((
                    IslandMapMath.ThreeToUnity(top.xT + px * wide, lastLevel, top.zT + pz * wide),
                    IslandMapMath.ThreeToUnity(top.xT - px * wide, lastLevel, top.zT - pz * wide),
                    travelled));

                for (int r = 0; r <= steps; r++)
                {
                    float f = r / (float)steps;
                    float y = Mathf.Lerp(lastLevel - 0.05f, floor, f * f * 0.3f + f * 0.7f);
                    float outDist = Mathf.Sin(f * Mathf.PI) * 0.25f;
                    float ox = fx + top.dxT * outDist;
                    float oz = fz + top.dzT * outDist;
                    float spread = wide * (1f + f * 0.25f);
                    rows.Add((
                        IslandMapMath.ThreeToUnity(ox + px * spread, y, oz + pz * spread),
                        IslandMapMath.ThreeToUnity(ox - px * spread, y, oz - pz * spread),
                        travelled + 0.4f + (lastLevel - y)));
                }

                QuadStrip(rows, isFall: true);
                travelled += 0.4f + (lastLevel - floor);
                splashPositionsUnity.Add(IslandMapMath.ThreeToUnity(fx + top.dxT * 0.3f, floor, fz + top.dzT * 0.3f));
                run.Clear();
                k = e;
                level = bottomSample.h;
                if (bottomSample.h < 0.05f) break;
            }

            FlushRun();

            Mesh mesh = new Mesh { name = "Island_Stream" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return SaveMeshAsset(mesh, meshPath);
        }

        // ------------------------------------------------------------------
        // 4. Painterly Weathering & GradeY (exact world-island.js lines 201-286)
        // ------------------------------------------------------------------

        private static Color[] PaintWeatheredColors(
            Vector3[] verts,
            Vector3[] normals,
            Color baseSrgb,
            WeatherKind kind,
            int seed,
            float gradeLo = 0.78f,
            float gradeHi = 1.08f)
        {
            Color baseLin = baseSrgb.linear;
            Color warm = ColRockWarm.linear;
            Color cool = ColRockCool.linear;
            Color moss = ColMossTop.linear;
            Color grey = HexLinear("#a49c92");
            Color sunlit = HexLinear("#d4c3a6");
            Color slate = HexLinear("#586284");

            float minY = float.PositiveInfinity;
            float maxY = float.NegativeInfinity;
            for (int i = 0; i < verts.Length; i++)
            {
                if (verts[i].y < minY) minY = verts[i].y;
                if (verts[i].y > maxY) maxY = verts[i].y;
            }
            float spanY = Mathf.Max(maxY - minY, 1e-4f);

            // Store TRUE LINEAR floats in Mesh.colors because Unity URP vertex shaders read COLOR
            // directly as Linear floats without sRGB hardware decoding!
            Color[] cols = new Color[verts.Length];
            bool isStone = kind == WeatherKind.Stone || kind == WeatherKind.Ruin;
            float board = IslandMapMath.Rand(seed * 1.31f, 0.7f);

            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 v = verts[i];
                Vector3 n = (i < normals.Length && normals[i].sqrMagnitude > 1e-6f) ? normals[i].normalized : Vector3.up;
                Color col = baseLin;

                if (kind != WeatherKind.None)
                {
                    float faceKey = IslandMapMath.Rand(
                        seed * 1.31f + Mathf.Round(n.x * 6f) * 3.7f,
                        Mathf.Round(n.y * 6f) * 5.3f + Mathf.Round(n.z * 6f) * 2.9f);

                    if (isStone)
                    {
                        float tone = IslandMapMath.Fbm(v.x * 0.55f + seed * 1.7f, v.z * 0.55f + v.y * 0.35f);
                        col = Color.Lerp(col, tone > 0.5f ? warm : cool, Mathf.Abs(tone - 0.5f) * (kind == WeatherKind.Ruin ? 0.65f : 1.15f));
                        col *= (0.95f + faceKey * 0.10f);

                        float lit = Vector3.Dot(n, WeatherSunDir);
                        col = Color.Lerp(col, lit > 0f ? sunlit : slate, Mathf.Min(1f, Mathf.Abs(lit) * 1.35f) * (kind == WeatherKind.Ruin ? 0.24f : 0.38f));

                        if (n.y > 0.45f)
                        {
                            col *= (1f + (n.y - 0.45f) * 0.22f);
                            float patch = IslandMapMath.Fbm(v.x * 1.4f + 31f + seed * 2.3f, v.z * 1.4f - 7f);
                            float mossW = Smooth(n.y, 0.50f, 0.90f) * Smooth(patch, 0.42f, 0.62f) * (kind == WeatherKind.Ruin ? 0.55f : 0.70f);
                            col = Color.Lerp(col, moss, mossW);
                        }
                        else if (Mathf.Abs(n.y) < 0.45f)
                        {
                            float streak = IslandMapMath.Fbm((v.x + v.z) * 2.2f, v.y * 0.45f + seed * 1.1f);
                            col *= (1f - Smooth(streak, 0.55f, 0.75f) * 0.20f);
                        }
                        else
                        {
                            col *= 0.82f;
                        }
                    }
                    else if (kind == WeatherKind.Wood)
                    {
                        col *= (0.90f + board * 0.20f + (faceKey - 0.5f) * 0.05f);
                        if (board > 0.82f) col = Color.Lerp(col, grey, 0.32f);
                    }
                }

                // Baked bottom-to-top occlusion (gradeY: cooler tint in crevices)
                float ty = (v.y - minY) / spanY;
                float k = Mathf.Lerp(gradeLo, gradeHi, ty);
                cols[i] = new Color(col.r * k, col.g * k, col.b * (k + (1f - k) * 0.35f), 1f);
            }

            return cols;
        }

        // ------------------------------------------------------------------
        // 5. High-Detail Chiseled Rocks, Basalt Cliffs, Rounded Boxes & Cylinders
        // ------------------------------------------------------------------

        private static float SoftMin(float[] values, float bevel)
        {
            float low = values[0];
            for (int i = 1; i < values.Length; i++) if (values[i] < low) low = values[i];
            float sum = 0f;
            for (int i = 0; i < values.Length; i++) sum += Mathf.Exp(-(values[i] - low) / bevel);
            return low - bevel * Mathf.Log(Mathf.Max(sum, 1e-6f));
        }

        /// <summary>
        /// High-detail smoothly beveled chiseled stone (exact world-island.js chisel(), detail=3, 1280 tris).
        /// Reads as sculpted flat cut faces joined by soft painted bevels instead of jagged low-poly blobs.
        /// </summary>
        public static Mesh BuildFacetedRock(
            string name,
            string path,
            int seed,
            float squashY = 0.86f,
            float jitter = 0.05f,
            Color? baseColor = null,
            WeatherKind weatherKind = WeatherKind.Stone,
            int detail = 3)
        {
            BuildIndexedIcosahedron(detail, out Vector3[] verts, out int[] tris);

            const int faces = 9;
            Vector3[] planeNormals = new Vector3[faces + 1];
            float[] planeDists = new float[faces + 1];
            for (int k = 0; k < faces; k++)
            {
                float y = 1f - (2f * (k + 0.5f)) / faces;
                float r = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
                float a = k * 2.39996f + seed * 1.7f;
                planeNormals[k] = new Vector3(
                    Mathf.Cos(a) * r + (Hash3(k, seed, 1) - 0.5f) * 0.45f,
                    y * 1.1f + (Hash3(k, seed, 2) - 0.5f) * 0.35f,
                    Mathf.Sin(a) * r + (Hash3(k, seed, 3) - 0.5f) * 0.45f).normalized;
                planeDists[k] = 0.84f + Hash3(seed, k, 4) * 0.24f;
            }
            planeNormals[faces] = Vector3.down;
            planeDists[faces] = 0.62f;

            float bevel = Mathf.Clamp(jitter, 0.03f, 0.14f);
            float[] hits = new float[faces + 1];
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 d = verts[i].normalized;
                for (int k = 0; k <= faces; k++)
                {
                    float c = Vector3.Dot(d, planeNormals[k]);
                    hits[k] = c > 0.03f ? planeDists[k] / c : 40f;
                }
                float dist = Mathf.Min(1.45f, SoftMin(hits, bevel));
                verts[i] = new Vector3(d.x * dist, d.y * dist * squashY, d.z * dist);
            }

            Mesh mesh = new Mesh { name = name };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();

            if (weatherKind != WeatherKind.None)
            {
                mesh.colors = PaintWeatheredColors(verts, mesh.normals, baseColor ?? Color.white, weatherKind, seed, 0.72f, 1.06f);
            }

            mesh.RecalculateBounds();
            return SaveMeshAsset(mesh, path);
        }

        /// <summary>
        /// Basalt cliff column with chiseled top bevel, slight top tilt, and mossy/streaked weathering
        /// (exact world-island.js basalt(), lines 527-571).
        /// </summary>
        public static Mesh BuildCliffColumn(string name, string path, int seed, Color? baseColor = null)
        {
            int count = 6 + (seed % 2);
            float[] radii = new float[count];
            for (int k = 0; k < count; k++) radii[k] = 0.84f + Hash3(seed, k, 6) * 0.28f;
            float tiltX = (Hash3(seed, 1, 7) - 0.5f) * 0.22f;
            float tiltZ = (Hash3(seed, 2, 7) - 0.5f) * 0.22f;

            // 4 rings: bottom (-0.5), shoulder (+0.18), bevel (+0.40), top (+0.50)
            float[] ringY = { -0.50f, 0.18f, 0.40f, 0.50f };
            float[] ringScale = { 1.06f, 1.02f, 0.94f, 0.78f };

            List<Vector3> verts = new();
            List<int> tris = new();

            Vector3 RingPt(int rIdx, int k)
            {
                float ang = (k % count) / (float)count * Mathf.PI * 2f;
                float m = radii[k % count] * ringScale[rIdx];
                float x = Mathf.Cos(ang) * m * 0.5f;
                float z = Mathf.Sin(ang) * m * 0.5f;
                float y = ringY[rIdx];
                if (rIdx >= 2) y += (x * tiltX + z * tiltZ) * 0.55f;
                // Deterministic subtle facet wobble (world-island.js facet jitter)
                float jx = (Hash3(Mathf.Round(x * 100f), Mathf.Round(y * 100f), Mathf.Round(z * 100f) + seed) - 0.5f) * 0.032f;
                float jy = (Hash3(Mathf.Round(y * 100f) + seed, Mathf.Round(z * 100f), Mathf.Round(x * 100f)) - 0.5f) * 0.018f;
                float jz = (Hash3(Mathf.Round(z * 100f), Mathf.Round(x * 100f) + seed, Mathf.Round(y * 100f)) - 0.5f) * 0.032f;
                return new Vector3(x + jx, y + jy, z + jz);
            }

            void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i0 = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 1);
                tris.Add(i0); tris.Add(i0 + 3); tris.Add(i0 + 2);
            }

            // Faceted side quads (each face shares 1 flat normal, no diagonal split!)
            for (int r = 0; r < ringY.Length - 1; r++)
            {
                for (int k = 0; k < count; k++)
                {
                    Vector3 b0 = RingPt(r, k);
                    Vector3 b1 = RingPt(r, k + 1);
                    Vector3 t1 = RingPt(r + 1, k + 1);
                    Vector3 t0 = RingPt(r + 1, k);
                    AddQuad(b0, b1, t1, t0);
                }
            }

            // Top cap
            Vector3 topCenter = new Vector3(0f, 0.50f, 0f);
            for (int k = 0; k < count; k++)
            {
                int i0 = verts.Count;
                verts.Add(topCenter);
                verts.Add(RingPt(3, k + 1));
                verts.Add(RingPt(3, k));
                tris.Add(i0); tris.Add(i0 + 1); tris.Add(i0 + 2);
            }

            // Bottom cap
            Vector3 botCenter = new Vector3(0f, -0.50f, 0f);
            for (int k = 0; k < count; k++)
            {
                int i0 = verts.Count;
                verts.Add(botCenter);
                verts.Add(RingPt(0, k));
                verts.Add(RingPt(0, k + 1));
                tris.Add(i0); tris.Add(i0 + 1); tris.Add(i0 + 2);
            }

            Mesh mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.colors = PaintWeatheredColors(mesh.vertices, mesh.normals, baseColor ?? Color.white, WeatherKind.Stone, seed + 13, 0.58f, 1.10f);
            mesh.RecalculateBounds();
            return SaveMeshAsset(mesh, path);
        }

        /// <summary>
        /// Soft-beveled RoundedBox unit geometry (matches Three.js RoundedBoxGeometry in world-island.js)
        /// so stairs, ruins, flagstones, planks, crates, and standing stones read as soft painted forms.
        /// </summary>
        public static Mesh BuildStoneSlab(
            string name,
            string path,
            int seed,
            float bevel = 0.08f,
            WeatherKind weatherKind = WeatherKind.Ruin,
            Color? baseColor = null)
        {
            // Subdivided cube mapped onto a rounded box with smooth bevel normals
            const int seg = 4; // 4 segments per axis -> crisp flat face + smooth rounded edge bevel
            float[] axis = new float[seg + 1];
            float inner = 0.5f - bevel;
            axis[0] = -0.5f;
            axis[1] = -inner;
            axis[2] = 0f;
            axis[3] = inner;
            axis[4] = 0.5f;

            List<Vector3> verts = new();
            List<Vector3> normals = new();
            List<int> tris = new();

            void AddFace(Vector3 uDir, Vector3 vDir, Vector3 nDir)
            {
                int start = verts.Count;
                for (int iv = 0; iv <= seg; iv++)
                {
                    for (int iu = 0; iu <= seg; iu++)
                    {
                        Vector3 raw = uDir * axis[iu] + vDir * axis[iv] + nDir * 0.5f;
                        // Project corner/edge vertices smoothly onto rounded-box surface
                        Vector3 clamped = new Vector3(
                            Mathf.Clamp(raw.x, -inner, inner),
                            Mathf.Clamp(raw.y, -inner, inner),
                            Mathf.Clamp(raw.z, -inner, inner));
                        Vector3 delta = raw - clamped;
                        Vector3 nrm = delta.sqrMagnitude > 1e-6f ? delta.normalized : nDir;
                        Vector3 pos = clamped + nrm * bevel;

                        if (seed > 0 && weatherKind != WeatherKind.None)
                        {
                            float w = 0.018f;
                            pos.x += (Hash3(Mathf.Round(pos.y * 6f), seed, 1) - 0.5f) * w;
                            pos.z += (Hash3(Mathf.Round(pos.y * 6f), seed, 2) - 0.5f) * w;
                        }

                        verts.Add(pos);
                        normals.Add(nrm);
                    }
                }

                int row = seg + 1;
                for (int iv = 0; iv < seg; iv++)
                {
                    for (int iu = 0; iu < seg; iu++)
                    {
                        int a = start + iv * row + iu;
                        int b = a + 1;
                        int c = a + row + 1;
                        int d = a + row;
                        tris.Add(a); tris.Add(d); tris.Add(c);
                        tris.Add(a); tris.Add(c); tris.Add(b);
                    }
                }
            }

            AddFace(Vector3.right, Vector3.up, Vector3.back);
            AddFace(Vector3.left, Vector3.up, Vector3.forward);
            AddFace(Vector3.forward, Vector3.up, Vector3.right);
            AddFace(Vector3.back, Vector3.up, Vector3.left);
            AddFace(Vector3.right, Vector3.forward, Vector3.up);
            AddFace(Vector3.right, Vector3.back, Vector3.down);

            Mesh mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetTriangles(tris, 0);

            if (weatherKind != WeatherKind.None)
            {
                mesh.colors = PaintWeatheredColors(mesh.vertices, mesh.normals, baseColor ?? Color.white, weatherKind, seed + 5, 0.84f, 1.06f);
            }

            mesh.RecalculateBounds();
            return SaveMeshAsset(mesh, path);
        }

        /// <summary>
        /// Smooth-shaded or faceted cylinder (matches G.oct=14 sides, G.hex=9 sides, G.cone=7 sides, G.taper/peak/flare=4).
        /// </summary>
        public static Mesh BuildFacetedCylinder(
            string name,
            string path,
            int sides,
            float topR,
            float botR,
            float height,
            bool openEnded = false,
            bool smoothSides = true,
            WeatherKind weatherKind = WeatherKind.None,
            int seed = 1)
        {
            List<Vector3> verts = new();
            List<Vector3> normals = new();
            List<Vector2> uvs = new();
            List<int> tris = new();

            float halfH = height * 0.5f;
            float slope = (botR - topR) / Mathf.Max(height, 1e-4f);

            if (smoothSides)
            {
                int baseIdx = verts.Count;
                for (int i = 0; i <= sides; i++)
                {
                    float a = (i / (float)sides) * Mathf.PI * 2f;
                    float ca = Mathf.Cos(a);
                    float sa = Mathf.Sin(a);
                    Vector3 n = new Vector3(ca, slope, sa).normalized;
                    float u = i / (float)sides;

                    verts.Add(new Vector3(ca * botR, -halfH, sa * botR));
                    normals.Add(n);
                    uvs.Add(new Vector2(u, 0f));

                    verts.Add(new Vector3(ca * topR, halfH, sa * topR));
                    normals.Add(n);
                    uvs.Add(new Vector2(u, 1f));
                }

                for (int i = 0; i < sides; i++)
                {
                    int b0 = baseIdx + i * 2;
                    int t0 = b0 + 1;
                    int b1 = b0 + 2;
                    int t1 = b0 + 3;
                    tris.Add(b0); tris.Add(t0); tris.Add(b1);
                    tris.Add(b1); tris.Add(t0); tris.Add(t1);
                }
            }
            else
            {
                for (int i = 0; i < sides; i++)
                {
                    float a0 = (i / (float)sides) * Mathf.PI * 2f;
                    float a1 = ((i + 1) / (float)sides) * Mathf.PI * 2f;
                    Vector3 b0 = new(Mathf.Cos(a0) * botR, -halfH, Mathf.Sin(a0) * botR);
                    Vector3 b1 = new(Mathf.Cos(a1) * botR, -halfH, Mathf.Sin(a1) * botR);
                    Vector3 t0 = new(Mathf.Cos(a0) * topR, halfH, Mathf.Sin(a0) * topR);
                    Vector3 t1 = new(Mathf.Cos(a1) * topR, halfH, Mathf.Sin(a1) * topR);
                    Vector3 fn = Vector3.Cross(t0 - b0, b1 - b0).normalized;

                    int idx = verts.Count;
                    verts.Add(b0); verts.Add(b1); verts.Add(t1); verts.Add(t0);
                    normals.Add(fn); normals.Add(fn); normals.Add(fn); normals.Add(fn);
                    uvs.Add(new Vector2(i / (float)sides, 0f));
                    uvs.Add(new Vector2((i + 1) / (float)sides, 0f));
                    uvs.Add(new Vector2((i + 1) / (float)sides, 1f));
                    uvs.Add(new Vector2(i / (float)sides, 1f));

                    tris.Add(idx); tris.Add(idx + 3); tris.Add(idx + 2);
                    tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 1);
                }
            }

            if (!openEnded)
            {
                if (topR > 0.002f)
                {
                    int tc = verts.Count;
                    verts.Add(new Vector3(0f, halfH, 0f));
                    normals.Add(Vector3.up);
                    uvs.Add(new Vector2(0.5f, 0.5f));
                    for (int i = 0; i <= sides; i++)
                    {
                        float a = (i / (float)sides) * Mathf.PI * 2f;
                        verts.Add(new Vector3(Mathf.Cos(a) * topR, halfH, Mathf.Sin(a) * topR));
                        normals.Add(Vector3.up);
                        uvs.Add(new Vector2(0.5f + Mathf.Cos(a) * 0.5f, 0.5f + Mathf.Sin(a) * 0.5f));
                    }
                    for (int i = 0; i < sides; i++)
                    {
                        tris.Add(tc); tris.Add(tc + 1 + i + 1); tris.Add(tc + 1 + i);
                    }
                }

                if (botR > 0.002f)
                {
                    int bc = verts.Count;
                    verts.Add(new Vector3(0f, -halfH, 0f));
                    normals.Add(Vector3.down);
                    uvs.Add(new Vector2(0.5f, 0.5f));
                    for (int i = 0; i <= sides; i++)
                    {
                        float a = (i / (float)sides) * Mathf.PI * 2f;
                        verts.Add(new Vector3(Mathf.Cos(a) * botR, -halfH, Mathf.Sin(a) * botR));
                        normals.Add(Vector3.down);
                        uvs.Add(new Vector2(0.5f + Mathf.Cos(a) * 0.5f, 0.5f + Mathf.Sin(a) * 0.5f));
                    }
                    for (int i = 0; i < sides; i++)
                    {
                        tris.Add(bc); tris.Add(bc + 1 + i); tris.Add(bc + 1 + i + 1);
                    }
                }
            }

            Mesh mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            if (weatherKind != WeatherKind.None)
            {
                mesh.colors = PaintWeatheredColors(mesh.vertices, mesh.normals, Color.white, weatherKind, seed, 0.85f, 1.06f);
            }
            mesh.RecalculateBounds();
            return SaveMeshAsset(mesh, path);
        }

        // ------------------------------------------------------------------
        // 6. Botanical Leaf-Card Foliage (exact world-island.js lines 706-894 & 1033-1042)
        // ------------------------------------------------------------------

        private sealed class CardShellBuilder
        {
            public readonly List<Vector3> Verts = new();
            public readonly List<Vector3> Normals = new();
            // TRUE LINEAR RGB floats so URP vertex shader receives exact Three.js linear foliage greens!
            public readonly List<Color> Colors = new();
            public readonly List<Vector2> Uvs = new();
            public readonly List<Vector2> LeafData = new(); // (tipFlutterWeight, phase)
            public readonly List<int> Tris = new();

            public void AddCard(Vector3 centre, Vector3 normal, Vector3 tip, float size, Color linearCol, int tile)
            {
                Vector3 side = Vector3.Cross(tip, normal);
                if (side.sqrMagnitude < 1e-6f) side = Vector3.Cross(tip, Vector3.right);
                side = side.normalized * (size * 0.5f);

                Vector3 basePt = centre - tip * (size * 0.30f);
                Vector3 endPt = basePt + tip * size;

                Vector3 c0 = basePt - side;
                Vector3 c1 = basePt + side;
                Vector3 c2 = endPt + side;
                Vector3 c3 = endPt - side;

                float u0 = tile / (float)TileCount;
                float u1 = (tile + 1) / (float)TileCount;
                linearCol.a = 1f;
                float phase = Hash3(centre.x, centre.y, centre.z);

                int idx = Verts.Count;
                Verts.Add(c0); Verts.Add(c1); Verts.Add(c2); Verts.Add(c3);
                Normals.Add(normal); Normals.Add(normal); Normals.Add(normal); Normals.Add(normal);
                Colors.Add(linearCol); Colors.Add(linearCol); Colors.Add(linearCol); Colors.Add(linearCol);
                Uvs.Add(new Vector2(u0, 0f));
                Uvs.Add(new Vector2(u1, 0f));
                Uvs.Add(new Vector2(u1, 1f));
                Uvs.Add(new Vector2(u0, 1f));
                LeafData.Add(new Vector2(0f, phase));
                LeafData.Add(new Vector2(0f, phase));
                LeafData.Add(new Vector2(size, phase));
                LeafData.Add(new Vector2(size, phase));

                Tris.Add(idx); Tris.Add(idx + 1); Tris.Add(idx + 2);
                Tris.Add(idx); Tris.Add(idx + 2); Tris.Add(idx + 3);
            }

            public Mesh Build(string name, string path)
            {
                Mesh m = new Mesh { name = name };
                if (Verts.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                m.SetVertices(Verts);
                m.SetNormals(Normals);
                m.SetColors(Colors);
                m.SetUVs(0, Uvs);
                m.SetUVs(1, LeafData);
                m.SetTriangles(Tris, 0);
                m.RecalculateBounds();
                return SaveMeshAsset(m, path);
            }
        }

        private static Vector3 Shingle(Vector3 normal, float roll)
        {
            Vector3 down = Vector3.up - normal * normal.y;
            if (down.sqrMagnitude < 0.02f) down = new Vector3(Mathf.Cos(roll), 0f, Mathf.Sin(roll));
            down = -down.normalized;
            float angleDeg = (((roll % 1f) + 1f) % 1f - 0.5f) * Mathf.Rad2Deg;
            down = Quaternion.AngleAxis(angleDeg, normal) * down;
            return (down * 0.85f + normal * 0.35f).normalized;
        }

        private static void AddLeafBall(
            CardShellBuilder shell,
            Vector3 centre,
            Vector3 radii,
            float size,
            Color[] linearStops,
            int seed,
            int tile,
            float from = -0.55f)
        {
            float area = 4f * Mathf.PI * ((radii.x * radii.y + radii.y * radii.z + radii.x * radii.z) / 3f) * (1f - from) * 0.5f;
            int count = Mathf.Max(10, Mathf.RoundToInt((area * 1.1f) / (size * size * 0.5f)));

            for (int k = 0; k < count; k++)
            {
                float y = 1f - ((k + 0.5f) / count) * (1f - from);
                float ring = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
                float a = k * 2.39996f + seed * 1.7f;
                Vector3 d = new(Mathf.Cos(a) * ring, y, Mathf.Sin(a) * ring);
                Vector3 pos = new(centre.x + d.x * radii.x, centre.y + d.y * radii.y, centre.z + d.z * radii.z);
                Vector3 normal = new Vector3(d.x / radii.x, d.y / radii.y, d.z / radii.z).normalized;
                float jitter = Hash3(k, seed, 3);
                float lift = Mathf.Pow(Mathf.Clamp01((y - from) / (1f - from)), 0.9f);
                Color col = PickRampLinear(linearStops, 0.10f + lift * 0.82f + (jitter - 0.5f) * 0.16f);
                float cardSize = size * (0.85f + Hash3(seed, k, 5) * 0.30f);
                shell.AddCard(pos, normal, Shingle(normal, jitter * 6.283f + seed), cardSize, col, tile);
            }
        }

        private sealed class ColoredMeshBuilder
        {
            public readonly List<Vector3> Verts = new();
            public readonly List<Vector3> Normals = new();
            public readonly List<Color> LinearColors = new();
            public readonly List<int> Tris = new();

            public void AddCoreBall(Vector3 centre, Vector3 radii, Color[] linearStops, int seed)
            {
                BuildIndexedIcosahedron(1, out Vector3[] sv, out int[] st);
                int baseIdx = Verts.Count;
                for (int i = 0; i < sv.Length; i++)
                {
                    Vector3 v = sv[i];
                    float bump = 1f + (Hash3(v.x, v.y, v.z + seed) - 0.5f) * 0.12f;
                    Vector3 p = new(
                        centre.x + v.x * radii.x * 0.90f * bump,
                        centre.y + Mathf.Max(v.y, -0.60f) * radii.y * 0.90f * bump,
                        centre.z + v.z * radii.z * 0.90f * bump);
                    Vector3 n = new Vector3((p.x - centre.x) / radii.x, (p.y - centre.y) / radii.y, (p.z - centre.z) / radii.z).normalized;
                    float t = (p.y - centre.y + radii.y) / (radii.y * 2f);
                    Verts.Add(p);
                    Normals.Add(n);
                    LinearColors.Add(PickRampLinear(linearStops, t));
                }
                for (int i = 0; i < st.Length; i++) Tris.Add(baseIdx + st[i]);
            }

            public void AddLimb(Vector3 a, Vector3 b, float r0, float r1, float flare = 0f)
            {
                Vector3 dir = b - a;
                float len = dir.magnitude;
                if (len < 1e-4f) return;
                Quaternion rot = Quaternion.FromToRotation(Vector3.up, dir / len);
                const int radial = 7;
                const int rings = 5;
                int baseIdx = Verts.Count;

                for (int r = 0; r < rings; r++)
                {
                    float t = r / (float)(rings - 1);
                    float y = t * len;
                    float rad = Mathf.Lerp(r0, r1, t);
                    float root = flare * Mathf.Pow(Mathf.Max(0f, 1f - t * 4f), 2f);

                    for (int s = 0; s <= radial; s++)
                    {
                        float ang = (s / (float)radial) * Mathf.PI * 2f;
                        float fl = 1f + root * (1f + Mathf.Cos(ang * 5f) * 0.6f);
                        Vector3 local = new(Mathf.Cos(ang) * rad * fl, y, Mathf.Sin(ang) * rad * fl);
                        Vector3 world = a + rot * local;
                        Vector3 n = (rot * new Vector3(Mathf.Cos(ang), 0.15f, Mathf.Sin(ang))).normalized;
                        Verts.Add(world);
                        Normals.Add(n);
                        LinearColors.Add(PickRampLinear(BarkRampLin, 0.15f + world.y * 0.35f));
                    }
                }

                int stride = radial + 1;
                for (int r = 0; r < rings - 1; r++)
                {
                    for (int s = 0; s < radial; s++)
                    {
                        int i00 = baseIdx + r * stride + s;
                        int i10 = i00 + 1;
                        int i01 = i00 + stride;
                        int i11 = i01 + 1;
                        Tris.Add(i00); Tris.Add(i01); Tris.Add(i10);
                        Tris.Add(i10); Tris.Add(i01); Tris.Add(i11);
                    }
                }
            }

            public void AddCoreCone(float yCenter, float r, float h, Color[] linearStops)
            {
                const int radial = 10;
                const int rings = 3;
                int baseIdx = Verts.Count;

                for (int ri = 0; ri < rings; ri++)
                {
                    float t = ri / (float)(rings - 1);
                    float y = yCenter - h * 0.5f + t * h;
                    float rad = Mathf.Lerp(r * 0.92f, 0.03f, t);
                    for (int s = 0; s <= radial; s++)
                    {
                        float ang = (s / (float)radial) * Mathf.PI * 2f;
                        Vector3 p = new(Mathf.Cos(ang) * rad, y, Mathf.Sin(ang) * rad);
                        Vector3 n = new Vector3(Mathf.Cos(ang) * h, r, Mathf.Sin(ang) * h).normalized;
                        Verts.Add(p);
                        Normals.Add(n);
                        LinearColors.Add(PickRampLinear(linearStops, t));
                    }
                }

                int stride = radial + 1;
                for (int ri = 0; ri < rings - 1; ri++)
                {
                    for (int s = 0; s < radial; s++)
                    {
                        int i00 = baseIdx + ri * stride + s;
                        int i10 = i00 + 1;
                        int i01 = i00 + stride;
                        int i11 = i01 + 1;
                        Tris.Add(i00); Tris.Add(i01); Tris.Add(i10);
                        Tris.Add(i10); Tris.Add(i01); Tris.Add(i11);
                    }
                }
            }

            public Mesh BuildWithGradeY(string name, string path, float lo, float hi)
            {
                float minY = float.PositiveInfinity;
                float maxY = float.NegativeInfinity;
                for (int i = 0; i < Verts.Count; i++)
                {
                    if (Verts[i].y < minY) minY = Verts[i].y;
                    if (Verts[i].y > maxY) maxY = Verts[i].y;
                }
                float spanY = Mathf.Max(maxY - minY, 1e-4f);

                Color[] cols = new Color[Verts.Count];
                for (int i = 0; i < Verts.Count; i++)
                {
                    float t = (Verts[i].y - minY) / spanY;
                    float k = Mathf.Lerp(lo, hi, t);
                    Color c = LinearColors[i];
                    cols[i] = new Color(c.r * k, c.g * k, c.b * (k + (1f - k) * 0.35f), 1f);
                }

                Mesh m = new Mesh { name = name };
                m.SetVertices(Verts);
                m.SetNormals(Normals);
                m.SetColors(cols);
                m.SetTriangles(Tris, 0);
                m.RecalculateBounds();
                return SaveMeshAsset(m, path);
            }
        }

        /// <summary>
        /// Round tree (exact world-island.js roundTreeGeo, lines 818-845):
        /// Flared forked smooth trunk + dark inner core balls + hundreds of TWIG_TILE botanical leaf cards.
        /// </summary>
        public static void BuildRoundTreeMeshes(
            string corePath,
            string leavesPath,
            int seed,
            out Mesh coreMesh,
            out Mesh leavesMesh)
        {
            float a = seed * 2.4f;
            Vector3 fork = new(Mathf.Cos(a) * 0.08f, 1.15f, Mathf.Sin(a) * 0.08f);
            Vector3[] tips = new Vector3[3];
            for (int k = 0; k < 3; k++)
            {
                float b = a + k * 2.2f + 0.4f;
                tips[k] = new Vector3(Mathf.Cos(b) * (0.55f + k * 0.10f), 1.75f + k * 0.12f, Mathf.Sin(b) * (0.55f + k * 0.10f));
            }

            Vector4[] crown =
            {
                new(0f, 2.15f, 0f, 0.98f),
                new(tips[0].x * 1.15f, tips[0].y + 0.22f, tips[0].z * 1.15f, 0.66f),
                new(tips[1].x * 1.15f, tips[1].y + 0.22f, tips[1].z * 1.15f, 0.62f),
                new(tips[2].x * 1.15f, tips[2].y + 0.22f, tips[2].z * 1.15f, 0.58f),
                new(Mathf.Cos(a + 1.2f) * 0.30f, 2.75f, Mathf.Sin(a + 1.2f) * 0.30f, 0.60f),
                new(Mathf.Cos(a + 3.6f) * 0.75f, 1.72f, Mathf.Sin(a + 3.6f) * 0.75f, 0.50f),
            };

            ColoredMeshBuilder core = new();
            core.AddLimb(new Vector3(0f, -0.10f, 0f), fork, 0.20f, 0.13f, 0.90f);
            for (int k = 0; k < tips.Length; k++) core.AddLimb(fork, tips[k], 0.11f, 0.05f);

            CardShellBuilder shell = new();
            for (int k = 0; k < crown.Length; k++)
            {
                Vector3 c = new(crown[k].x, crown[k].y, crown[k].z);
                float r = crown[k].w;
                Vector3 radii = new(r, r * 0.86f, r);
                core.AddCoreBall(c, radii, LeafCoreLin, seed * 7 + k);
                AddLeafBall(shell, c, radii, 0.30f, LeafRampLin, seed * 7 + k, TwigTile);
            }

            coreMesh = core.BuildWithGradeY($"Tree_Round_{seed}_Core", corePath, 0.60f, 1.08f);
            leavesMesh = shell.Build($"Tree_Round_{seed}_Leaves", leavesPath);
        }

        /// <summary>
        /// Pine tree (exact world-island.js pineGeo, lines 848-894):
        /// Tapered bare trunk + 4 dark core cones + 4 drooping tiers of NEEDLE_TILE needle-spray cards.
        /// </summary>
        public static void BuildPineTreeMeshes(
            string corePath,
            string leavesPath,
            int seed,
            out Mesh coreMesh,
            out Mesh leavesMesh)
        {
            Vector3[] tiers =
            {
                new(0.95f, 1.05f, 1.00f),
                new(1.65f, 0.84f, 0.92f),
                new(2.25f, 0.62f, 0.82f),
                new(2.82f, 0.40f, 0.78f),
            };

            ColoredMeshBuilder core = new();
            core.AddLimb(new Vector3(0f, -0.10f, 0f), new Vector3(0f, 1.20f, 0f), 0.15f, 0.09f, 0.50f);

            CardShellBuilder shell = new();
            for (int k = 0; k < tiers.Length; k++)
            {
                float y = tiers[k].x;
                float r = tiers[k].y;
                float h = tiers[k].z;
                core.AddCoreCone(y, r, h, NeedleCoreLin);

                const int rows = 3;
                for (int row = 0; row < rows; row++)
                {
                    float t = 0.40f + (row / (float)(rows - 1)) * 0.62f;
                    int around = Mathf.Max(6, Mathf.RoundToInt(t * r * 17f));
                    for (int i = 0; i < around; i++)
                    {
                        float ang = ((i + row * 0.5f) / around) * Mathf.PI * 2f + seed + k;
                        float ca = Mathf.Cos(ang);
                        float sa = Mathf.Sin(ang);
                        Vector3 centre = new(ca * r * t, y + h * 0.5f - h * t, sa * r * t);
                        Vector3 normal = new Vector3(ca * h, r, sa * h).normalized;
                        Vector3 slope = new Vector3(ca * r, -h, sa * r).normalized;
                        Vector3 tip = (slope * 0.85f + normal * 0.30f).normalized;
                        Color col = PickRampLinear(NeedleRampLin, 0.12f + (1f - t) * 0.50f + k * 0.10f + (Hash3(i, k, seed) - 0.5f) * 0.14f);
                        float size = 0.60f * (0.85f + Hash3(seed, i, row) * 0.30f);
                        shell.AddCard(centre, normal, tip, size, col, NeedleTile);
                    }
                }
            }

            coreMesh = core.BuildWithGradeY($"Tree_Pine_{seed}_Core", corePath, 0.62f, 1.08f);
            leavesMesh = shell.Build($"Tree_Pine_{seed}_Leaves", leavesPath);
        }

        /// <summary>
        /// Bush (exact world-island.js bushParts, lines 1034-1042):
        /// Dark inner dome + LEAF_TILE botanical sprig cards.
        /// </summary>
        public static void BuildBushMeshes(
            string corePath,
            string leavesPath,
            int seed,
            out Mesh coreMesh,
            out Mesh leavesMesh)
        {
            Vector3 c = new(0f, 0.26f, 0f);
            Vector3 r = new(0.62f, 0.48f, 0.62f);

            ColoredMeshBuilder core = new();
            core.AddCoreBall(c, r, LeafCoreLin, seed);

            CardShellBuilder shell = new();
            AddLeafBall(shell, c, r, 0.26f, BushRampLin, seed * 5 + 1, LeafTile, from: -0.35f);

            coreMesh = core.BuildWithGradeY($"Island_Bush_{seed}_Core", corePath, 0.70f, 1.05f);
            leavesMesh = shell.Build($"Island_Bush_{seed}_Leaves", leavesPath);
        }

        // ------------------------------------------------------------------
        // 7. Shrine Ring & 4-Point Star Inlay
        // ------------------------------------------------------------------

        public static Mesh BuildShrineRingMesh(string path)
        {
            const int segs = 8;
            const float rIn = 2.25f;
            const float rOut = 2.45f;
            Vector3[] verts = new Vector3[(segs + 1) * 2];
            Vector3[] norms = new Vector3[verts.Length];
            int[] tris = new int[segs * 6];
            for (int i = 0; i <= segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                verts[i * 2] = new Vector3(Mathf.Cos(a) * rIn, 0f, Mathf.Sin(a) * rIn);
                verts[i * 2 + 1] = new Vector3(Mathf.Cos(a) * rOut, 0f, Mathf.Sin(a) * rOut);
                norms[i * 2] = Vector3.up;
                norms[i * 2 + 1] = Vector3.up;
            }
            for (int i = 0; i < segs; i++)
            {
                int a = i * 2;
                tris[i * 6 + 0] = a; tris[i * 6 + 1] = a + 2; tris[i * 6 + 2] = a + 1;
                tris[i * 6 + 3] = a + 1; tris[i * 6 + 4] = a + 2; tris[i * 6 + 5] = a + 3;
            }
            Mesh m = new Mesh { name = "Shrine_GoldRing", vertices = verts, normals = norms, triangles = tris };
            m.RecalculateBounds();
            return SaveMeshAsset(m, path);
        }

        public static Mesh BuildShrineStarMesh(string path)
        {
            const int pts = 8;
            Vector3[] verts = new Vector3[pts + 1];
            Vector3[] norms = new Vector3[pts + 1];
            int[] tris = new int[pts * 3];
            verts[0] = Vector3.zero;
            norms[0] = Vector3.up;
            for (int k = 0; k < pts; k++)
            {
                float a = (k / (float)pts) * Mathf.PI * 2f;
                float r = (k % 2 == 1) ? 0.42f : 1.35f;
                verts[k + 1] = new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r);
                norms[k + 1] = Vector3.up;
                int next = (k + 1) % pts;
                tris[k * 3 + 0] = 0;
                tris[k * 3 + 1] = k + 1;
                tris[k * 3 + 2] = next + 1;
            }
            Mesh m = new Mesh { name = "Shrine_StarInlay", vertices = verts, normals = norms, triangles = tris };
            m.RecalculateBounds();
            return SaveMeshAsset(m, path);
        }

        // ------------------------------------------------------------------
        // 8. Indexed Subdivided Icosahedron & Asset Savers
        // ------------------------------------------------------------------

        private static void BuildIndexedIcosahedron(int subdivisions, out Vector3[] outVerts, out int[] outTris)
        {
            float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
            List<Vector3> verts = new()
            {
                new Vector3(-1,  t,  0).normalized, new Vector3( 1,  t,  0).normalized,
                new Vector3(-1, -t,  0).normalized, new Vector3( 1, -t,  0).normalized,
                new Vector3( 0, -1,  t).normalized, new Vector3( 0,  1,  t).normalized,
                new Vector3( 0, -1, -t).normalized, new Vector3( 0,  1, -t).normalized,
                new Vector3( t,  0, -1).normalized, new Vector3( t,  0,  1).normalized,
                new Vector3(-t,  0, -1).normalized, new Vector3(-t,  0,  1).normalized
            };

            List<int> tris = new()
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11,
                1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9,
                4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
            };

            for (int s = 0; s < subdivisions; s++)
            {
                Dictionary<long, int> midCache = new();
                List<int> nextTris = new(tris.Count * 4);

                int Mid(int a, int b)
                {
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (midCache.TryGetValue(key, out int existing)) return existing;
                    int idx = verts.Count;
                    verts.Add(((verts[a] + verts[b]) * 0.5f).normalized);
                    midCache[key] = idx;
                    return idx;
                }

                for (int i = 0; i < tris.Count; i += 3)
                {
                    int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                    int ab = Mid(a, b);
                    int bc = Mid(b, c);
                    int ca = Mid(c, a);
                    nextTris.Add(a); nextTris.Add(ab); nextTris.Add(ca);
                    nextTris.Add(b); nextTris.Add(bc); nextTris.Add(ab);
                    nextTris.Add(c); nextTris.Add(ca); nextTris.Add(bc);
                    nextTris.Add(ab); nextTris.Add(bc); nextTris.Add(ca);
                }
                tris = nextTris;
            }

            // Flip triangle winding so outward normals face away from origin in Unity LH
            for (int i = 0; i < tris.Count; i += 3)
            {
                Vector3 a = verts[tris[i]];
                Vector3 b = verts[tris[i + 1]];
                Vector3 c = verts[tris[i + 2]];
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0f)
                {
                    int tmp = tris[i + 1];
                    tris[i + 1] = tris[i + 2];
                    tris[i + 2] = tmp;
                }
            }

            outVerts = verts.ToArray();
            outTris = tris.ToArray();
        }

        private static Texture2D SaveTexturePng(
            string assetPath,
            int width,
            int height,
            Color32[] pixels,
            bool isSrgb,
            bool clampWrap = true,
            bool alphaIsTransparency = false)
        {
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false, linear: !isSrgb);
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            byte[] png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);

            string fullPath = Path.GetFullPath(assetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            File.WriteAllBytes(fullPath, png);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);

            TextureImporter imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (imp != null)
            {
                imp.textureType = TextureImporterType.Default;
                imp.sRGBTexture = isSrgb;
                imp.alphaIsTransparency = alphaIsTransparency;
                imp.mipmapEnabled = true;
                imp.mipMapsPreserveCoverage = alphaIsTransparency;
                imp.alphaTestReferenceValue = 0.5f;
                imp.filterMode = FilterMode.Bilinear;
                imp.wrapMode = clampWrap ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                imp.anisoLevel = 4;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        public static Mesh SaveMeshAsset(Mesh mesh, string assetPath)
        {
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing != null)
            {
                EditorUtility.CopySerialized(mesh, existing);
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(mesh);
                return existing;
            }

            AssetDatabase.CreateAsset(mesh, assetPath);
            EditorUtility.SetDirty(mesh);
            return mesh;
        }
    }
}
