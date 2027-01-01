using UnityEngine;

namespace EtherealStar.Lighting
{
    /// <summary>
    /// Generates and caches a single seamless, tileable 256x256 linear wind-wave field texture
    /// shared globally via _StylizedWindMap across grass, tree canopies, bushes, and leaf cards.
    ///
    /// Replaces expensive per-vertex procedural hash noise with 2 hardware bilinear texture taps:
    /// - R: Broad sweeping gust waves (elongated directional meadow swells)
    /// - G: Medium diagonal cross-swell breakup (organic cresting &amp; curling)
    /// - B: Soft fine-scale shimmer for leaf/blade breathing
    /// - A: Pre-shaped wave crest mask for sunlit meadow wind sheen
    /// </summary>
    public static class StylizedWindMapGenerator
    {
        public const int Resolution = 256;
        private static readonly int WindMapId = Shader.PropertyToID("_StylizedWindMap");

        private static Texture2D cachedMap;

        public static Texture2D GetOrCreateWindMap()
        {
            if (cachedMap != null) return cachedMap;

            cachedMap = new Texture2D(Resolution, Resolution, TextureFormat.RGBA32, mipChain: false, linear: true)
            {
                name = "Stylized_SharedWindMap",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 0,
                hideFlags = HideFlags.HideAndDontSave,
            };

            Color32[] pixels = new Color32[Resolution * Resolution];
            float inv = 1f / Resolution;

            for (int y = 0; y < Resolution; y++)
            {
                float v = y * inv;
                int row = y * Resolution;
                for (int x = 0; x < Resolution; x++)
                {
                    float u = x * inv;

                    // Domain-warped seamless elongated gust wave (R)
                    float warpU = (PeriodicNoise(u, v, 2, 2, 11) - 0.5f) * 0.28f;
                    float warpV = (PeriodicNoise(u, v, 2, 2, 29) - 0.5f) * 0.28f;
                    float r1 = PeriodicNoise(u + warpU, v + warpV, 4, 2, 47);
                    float r2 = PeriodicNoise(u + warpU * 0.5f, v + warpV * 0.5f, 8, 4, 73);
                    float waveR = Mathf.Clamp01(r1 * 0.68f + r2 * 0.32f);

                    // Medium cross-swell breakup (G)
                    float g1 = PeriodicNoise(u, v, 5, 5, 101);
                    float g2 = PeriodicNoise(u, v, 10, 10, 137);
                    float swellG = Mathf.Clamp01(g1 * 0.65f + g2 * 0.35f);

                    // Fine organic shimmer / blade breathing (B)
                    float shimmerB = PeriodicNoise(u, v, 14, 14, 193);

                    // Sunlit wave-crest mask (A)
                    float rawCrest = waveR * 0.72f + swellG * 0.38f;
                    float crestA = SmoothStep01(0.36f, 0.84f, rawCrest);

                    pixels[row + x] = new Color32(
                        (byte)Mathf.RoundToInt(waveR * 255f),
                        (byte)Mathf.RoundToInt(swellG * 255f),
                        (byte)Mathf.RoundToInt(shimmerB * 255f),
                        (byte)Mathf.RoundToInt(crestA * 255f));
                }
            }

            cachedMap.SetPixels32(pixels);
            cachedMap.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return cachedMap;
        }

        public static void BindGlobal()
        {
            Shader.SetGlobalTexture(WindMapId, GetOrCreateWindMap());
        }

        private static float SmoothStep01(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(1e-5f, edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static float PeriodicNoise(float u, float v, int periodX, int periodY, int seed)
        {
            float x = u * periodX;
            float y = v * periodY;

            int x0 = Mathf.FloorToInt(x);
            int y0 = Mathf.FloorToInt(y);
            float fx = x - x0;
            float fy = y - y0;

            // Quintic C2 interpolation for silky wave derivatives with zero grid kinks
            float sx = fx * fx * fx * (fx * (fx * 6f - 15f) + 10f);
            float sy = fy * fy * fy * (fy * (fy * 6f - 15f) + 10f);

            int ix0 = Mod(x0, periodX);
            int ix1 = Mod(x0 + 1, periodX);
            int iy0 = Mod(y0, periodY);
            int iy1 = Mod(y0 + 1, periodY);

            float n00 = HashInt(ix0, iy0, seed);
            float n10 = HashInt(ix1, iy0, seed);
            float n01 = HashInt(ix0, iy1, seed);
            float n11 = HashInt(ix1, iy1, seed);

            float nx0 = Mathf.Lerp(n00, n10, sx);
            float nx1 = Mathf.Lerp(n01, n11, sx);
            return Mathf.Lerp(nx0, nx1, sy);
        }

        private static int Mod(int a, int period)
        {
            int m = a % period;
            return m < 0 ? m + period : m;
        }

        private static float HashInt(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0x00FFFFFFu) / 16777215f;
            }
        }
    }
}
