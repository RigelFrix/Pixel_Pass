using UnityEngine;

namespace EtherealStar.World.Island
{
    /// <summary>
    /// Exact 1:1 C# port of RigelFrix.github.io's world-map.js + world-ground.js terrain layout,
    /// terrace regions, stairs, bridge, shrine dais, river polyline, dirt footpaths, and named spots.
    ///
    /// Screen-parity coordinate mapping under RigelFrix Unity camera yaw = 225 deg:
    ///   Three.js (x_t, y_t, z_t) -> Unity (x_u, y_u, z_u) = (z_t, y_t, x_t)
    ///   (u, v) -> Three (x_t = (u+v)*S, z_t = (v-u)*S) -> Unity (x_u = (v-u)*S, z_u = (u+v)*S)
    ///   so +u runs exact screen-right and +v runs exact screen-down (toward camera).
    /// </summary>
    public static class IslandMapMath
    {
        public const float S = 0.7071067811865475f; // Math.SQRT1_2
        public const float K = 1.32f;

        public const float LevelBeach = 0.5f;
        public const float LevelLow = 3.0f;
        public const float LevelMid = 5.6f;
        public const float LevelTop = 8.2f;

        public const float GridMin = -44f;
        public const int GridSize = 176;
        public const float GridCell = 0.5f;
        public const float GridSpan = GridSize * GridCell; // 88.0 m

        public readonly struct Ellipse
        {
            public readonly float Cu, Cv, Ru, Rv;

            public Ellipse(float cu, float cv, float ru, float rv)
            {
                Cu = cu * K;
                Cv = cv * K;
                Ru = ru * K;
                Rv = rv * K;
            }

            public float Eval(float u, float v)
            {
                float du = (u - Cu) / Ru;
                float dv = (v - Cv) / Rv;
                return (Mathf.Sqrt(du * du + dv * dv) - 1f) * Mathf.Min(Ru, Rv);
            }
        }

        public sealed class RegionDef
        {
            public string Name;
            public float Height;
            public bool Flat;
            public float Wobble;
            public float Seed;
            public Ellipse[] Parts;
            public Ellipse[] Cut;
        }

        public sealed class StairDef
        {
            public Vector2 A;
            public Vector2 B;
            public float Width;
            public float FromH;
            public float ToH;
            public bool Arch;
            public float Len;
            public Vector2 Dir;

            public StairDef(Vector2 aRaw, Vector2 bRaw, float width, float fromH, float toH, bool arch = false)
            {
                A = aRaw * K;
                B = bRaw * K;
                Width = width;
                FromH = fromH;
                ToH = toH;
                Arch = arch;
                Vector2 d = B - A;
                Len = d.magnitude;
                Dir = Len > 1e-5f ? d / Len : Vector2.up;
            }
        }

        public sealed class PlatformDef
        {
            public string Name;
            public Vector2 A;
            public Vector2 B;
            public float Width;
            public float Height;
            public float Len;
            public Vector2 Dir;

            public PlatformDef(string name, Vector2 aRaw, Vector2 bRaw, float width, float height)
            {
                Name = name;
                A = aRaw * K;
                B = bRaw * K;
                Width = width;
                Height = height;
                Vector2 d = B - A;
                Len = d.magnitude;
                Dir = Len > 1e-5f ? d / Len : Vector2.right;
            }
        }

        public struct TerrainSample
        {
            public float Height;
            public RegionDef Region;
            public StairDef Stair;
        }

        public readonly struct GroundPlace
        {
            public readonly string Kind;
            public readonly float U, V;
            public readonly int Blocks;
            public readonly float Ry;
            public readonly float Scale;
            public readonly float FaceU, FaceV;

            public GroundPlace(string kind, float u, float v, int blocks = 3, float ry = 0f, float scale = 1f, float faceU = 0f, float faceV = 0f)
            {
                Kind = kind;
                U = u;
                V = v;
                Blocks = blocks;
                Ry = ry;
                Scale = scale;
                FaceU = faceU;
                FaceV = faceV;
            }
        }

        public static readonly RegionDef[] Regions =
        {
            new RegionDef
            {
                Name = "meadow",
                Height = LevelLow,
                Wobble = 2.2f,
                Seed = 1f,
                Parts = new[]
                {
                    new Ellipse(3f, 1.5f, 15f, 8.5f),
                    new Ellipse(-6.5f, -3f, 8f, 6.5f),
                    new Ellipse(11f, -4.5f, 7.5f, 7.5f),
                },
                Cut = new[] { new Ellipse(10.8f, 6.4f, 4f, 4.4f) },
            },
            new RegionDef
            {
                Name = "ground",
                Height = LevelBeach,
                Flat = true,
                Wobble = 1.6f,
                Seed = 2f,
                Parts = new[]
                {
                    new Ellipse(-10f, 10.6f, 10.8f, 7.2f),
                    new Ellipse(0.4f, 14.6f, 8.4f, 4f),
                    new Ellipse(-17.2f, 2.6f, 4.6f, 5.6f),
                    new Ellipse(-15.4f, 6.4f, 5.4f, 4.2f),
                    // world-ground.js parts
                    new Ellipse(-13f, 15f, 13f, 8f),
                    new Ellipse(-20f, 11.5f, 7f, 5.5f),
                },
            },
            new RegionDef
            {
                Name = "plateau",
                Height = LevelMid,
                Wobble = 2f,
                Seed = 3f,
                Parts = new[] { new Ellipse(-11.5f, -6f, 6.2f, 5.4f) },
            },
            new RegionDef
            {
                Name = "ruins",
                Height = LevelMid,
                Wobble = 1.6f,
                Seed = 4f,
                Parts = new[] { new Ellipse(0.5f, -7.6f, 7f, 3.4f) },
            },
            new RegionDef
            {
                Name = "cliffside",
                Height = LevelMid,
                Wobble = 1.6f,
                Seed = 5f,
                Parts = new[] { new Ellipse(11.6f, -7.4f, 7.4f, 6.4f) },
            },
            new RegionDef
            {
                Name = "shrine",
                Height = LevelTop,
                Wobble = 1.4f,
                Seed = 6f,
                Parts = new[] { new Ellipse(-1f, -14.6f, 7.2f, 4.6f) },
            },
        };

        public static readonly StairDef[] Stairs =
        {
            new(new Vector2(-7.8f, 11.8f), new Vector2(-6.6f, 6.4f), 1.35f, LevelBeach, LevelLow, false),
            new(new Vector2(-7.4f, 2.4f),  new Vector2(-8.6f, -2.6f), 1.35f, LevelLow, LevelMid, false),
            new(new Vector2(0.6f, 0.6f),   new Vector2(0.6f, -4.8f), 1.45f, LevelLow, LevelMid, true),
            new(new Vector2(-0.6f, -7.4f), new Vector2(-0.9f, -10.9f), 1.45f, LevelMid, LevelTop, true),
        };

        public static readonly PlatformDef Bridge = new("bridge", new Vector2(6.2f, -6.2f), new Vector2(9.4f, -6.6f), 1.05f, LevelMid + 0.32f);

        public static readonly Vector2 DaisCenterUV = new Vector2(-1f, -14.4f) * K;
        public const float DaisRadius = 3.9f;
        public const float DaisHeight = LevelTop + 0.32f;

        public const float RiverWidth = 0.75f;
        public static readonly Vector2[] RiverPointsUV =
        {
            new Vector2(5.6f, -11.6f) * K,
            new Vector2(6.6f, -9.2f) * K,
            new Vector2(7.7f, -6.4f) * K,
            new Vector2(8.4f, -3.6f) * K,
            new Vector2(9.2f, -0.6f) * K,
            new Vector2(9.9f, 2.6f) * K,
            new Vector2(10.3f, 5.2f) * K,
        };

        public static readonly Vector2[][] PathsUV =
        {
            LayAll(new Vector2(-13.4f, 13.2f), new Vector2(-10.6f, 12f), new Vector2(-7.8f, 11.8f)),
            LayAll(new Vector2(-10.6f, 12f), new Vector2(-6.4f, 13.6f), new Vector2(-2.4f, 16.8f)),
            LayAll(new Vector2(-10.6f, 12f), new Vector2(-14.6f, 7.4f), new Vector2(-17f, 3.4f)),
            LayAll(new Vector2(-6.6f, 6.4f), new Vector2(-7.2f, 4.2f), new Vector2(-7.4f, 2.4f)),
            LayAll(new Vector2(-6.6f, 6.4f), new Vector2(-3f, 4.6f), new Vector2(0.6f, 0.6f)),
            LayAll(new Vector2(-3f, 4.6f), new Vector2(1.8f, 6.6f), new Vector2(5.6f, 6.2f)),
            LayAll(new Vector2(-8.6f, -2.6f), new Vector2(-10.2f, -4.2f), new Vector2(-11.6f, -5.2f)),
            LayAll(new Vector2(-8.6f, -2.6f), new Vector2(-6.6f, -5.2f)),
            LayAll(new Vector2(0.6f, -4.8f), new Vector2(-0.4f, -6.2f), new Vector2(-0.6f, -7.4f)),
            LayAll(new Vector2(0.6f, -4.8f), new Vector2(3.4f, -5.8f), new Vector2(6.2f, -6.2f)),
            LayAll(new Vector2(9.4f, -6.6f), new Vector2(11.6f, -7.2f), new Vector2(13.2f, -8f)),
            LayAll(new Vector2(-0.9f, -10.9f), new Vector2(-1f, -14.4f)),
            LayAll(new Vector2(-10.6f, 12f), new Vector2(-13.4f, 14.4f), new Vector2(-16.2f, 16.4f)),
        };

        // world-ground.js hand-placed lower-island props
        public static readonly GroundPlace[] GroundPlaces =
        {
            new("pillar", -18.4f, 14.6f, blocks: 4, ry: 0.25f),
            new("pillar", -14.8f, 18.2f, blocks: 3, ry: 0.80f),
            new("pillar", -9.2f,  18.4f, blocks: 3, ry: 0.10f),
            new("ruin",   -7.2f,  15.2f, blocks: 3, ry: 0.50f),
            new("ruin",   -20.6f,  9.4f, blocks: 2, ry: -0.40f),
            new("stones", -12.2f, 17.2f, scale: 0.85f),
            new("stones", -17.2f, 12.2f, scale: 0.70f),
            new("stones", -21.8f, 13.8f, scale: 1.00f),
            new("lamp",   -15.4f, 15.2f, faceU: -16.2f, faceV: 16.4f),
        };

        // Exact 12 named spots from world-map.js lines 147-161 (spread by K)
        public static readonly Vector2 SpotLandingUV = new Vector2(-10.4f, 10.6f) * K;
        public static readonly Vector2 SpotShrineUV  = new Vector2(-1.0f, -14.4f) * K;
        public static readonly Vector2 SpotCampUV    = new Vector2(-9.8f,  -4.6f) * K;
        public static readonly Vector2 SpotHutUV     = new Vector2(-12.6f, -7.4f) * K;
        public static readonly Vector2 SpotSkillsUV  = new Vector2(-7.6f,  -6.6f) * K;
        public static readonly Vector2 SpotCareerUV  = new Vector2( 3.6f,  -8.0f) * K;
        public static readonly Vector2 SpotGamesUV   = new Vector2(13.2f,  -8.0f) * K;
        public static readonly Vector2 SpotResumeUV  = new Vector2(-4.6f, -13.6f) * K;
        public static readonly Vector2 SpotMailUV    = new Vector2(-18.3f, 19.5f) * K;
        public static readonly Vector2 SpotBoatUV    = new Vector2(-21.7f, 19.3f) * K;
        public static readonly Vector2 SpotShackUV   = new Vector2(-15.4f,  9.8f) * K;
        public static readonly Vector2 SpotCoveUV    = new Vector2(-17.4f,  2.6f) * K;

        // world-island.js line 1368: const plazaAt = MAP.spots.games;
        public static readonly Vector2 SpotPlazaUV   = SpotGamesUV;

        public static readonly Vector2[] AllSpotsUV =
        {
            SpotLandingUV, SpotShrineUV, SpotCampUV, SpotHutUV, SpotSkillsUV, SpotCareerUV,
            SpotGamesUV, SpotResumeUV, SpotMailUV, SpotBoatUV, SpotShackUV, SpotCoveUV,
        };

        /// <summary>
        /// Exact clear zones (Three.js x, z, radius) passed by world.js lines 292-298 from world-data.js
        /// WORLD_OBJECTS so trees, bushes, rocks, and grass match RigelFrix.github.io placement 1:1.
        /// </summary>
        public static Vector3[] BuildWorldStopClearZonesThree()
        {
            var stops = new (float u, float v, float faceU, float faceV)[]
            {
                // 6 Games plaza monoliths around plaza = [13.2, -8]
                RingStop(-165f), RingStop(-135f), RingStop(-105f),
                RingStop(-75f),  RingStop(-45f),  RingStop(-15f),
                // About hut, Skills, Career, Contact mailbox, Resume lectern
                (-12.8f, -7.4f, -9.8f, -4.6f),
                (-6.9f,  -7.0f, -9.4f, -3.8f),
                ( 3.8f,  -8.4f,  2.4f, -5.6f),
                (-16.2f, 16.4f, -10.4f, 10.6f),
                (-5.2f, -13.2f, -1.0f, -14.4f),
            };

            Vector3[] clear = new Vector3[stops.Length * 2];
            for (int i = 0; i < stops.Length; i++)
            {
                var s = stops[i];
                Vector2 p = UVToThreeXZ(s.u * K, s.v * K);
                Vector2 t = UVToThreeXZ(s.faceU * K, s.faceV * K);
                float facing = Mathf.Atan2(t.x - p.x, t.y - p.y);
                clear[i * 2]     = new Vector3(p.x, p.y, 2.6f);
                clear[i * 2 + 1] = new Vector3(p.x + Mathf.Sin(facing) * 2.2f, p.y + Mathf.Cos(facing) * 2.2f, 2.2f);
            }
            return clear;
        }

        private static (float u, float v, float faceU, float faceV) RingStop(float deg)
        {
            float a = deg * Mathf.Deg2Rad;
            return (13.2f + Mathf.Cos(a) * 4.3f, -8.0f + Mathf.Sin(a) * 3.0f, 13.2f, -8.0f);
        }

        public static Vector2 Lay(float u, float v) => new(u * K, v * K);

        private static Vector2[] LayAll(params Vector2[] pts)
        {
            Vector2[] res = new Vector2[pts.Length];
            for (int i = 0; i < pts.Length; i++) res[i] = pts[i] * K;
            return res;
        }

        // Exact Three.js world-map.js coordinates
        public static Vector2 ThreeXZToUV(float xThree, float zThree) => new((xThree - zThree) * S, (xThree + zThree) * S);
        public static Vector2 UVToThreeXZ(float u, float v) => new((u + v) * S, (v - u) * S);

        // Exact screen-parity Unity LH mapping under RigelFrix camera yaw = 225 deg: (x_u, y_u, z_u) = (z_t, y_t, x_t)
        public static Vector3 ThreeToUnity(float xThree, float yThree, float zThree) => new(zThree, yThree, xThree);
        public static Vector3 UVToUnityPos(float u, float v, float y = 0f) => new((v - u) * S, y, (u + v) * S);
        public static Vector2 UnityXZToUV(float xUnity, float zUnity) => ThreeXZToUV(zUnity, xUnity);

        public static Vector3 ThreeDirToUnity(float dxThree, float dzThree) => new(dzThree, 0f, dxThree);

        /// <summary>
        /// Exact IEEE-754 double-precision hash matching JavaScript world-map.js rand(x, y) bit-for-bit.
        /// </summary>
        public static double Rand(double x, double y)
        {
            double h = System.Math.Sin(x * 127.1 + y * 311.7) * 43758.5453;
            return h - System.Math.Floor(h);
        }

        public static float Rand(float x, float y) => (float)Rand((double)x, (double)y);

        private static double SmoothD(double t) => t * t * (3.0 - 2.0 * t);

        public static double Noise(double x, double y)
        {
            double xi = System.Math.Floor(x);
            double yi = System.Math.Floor(y);
            double xf = SmoothD(x - xi);
            double yf = SmoothD(y - yi);
            double a = Rand(xi, yi);
            double b = Rand(xi + 1.0, yi);
            double c = Rand(xi, yi + 1.0);
            double d = Rand(xi + 1.0, yi + 1.0);
            return a + (b - a) * xf + (c - a) * yf + (a - b - c + d) * xf * yf;
        }

        public static float Noise(float x, float y) => (float)Noise((double)x, (double)y);

        public static double Fbm(double x, double y)
        {
            return Noise(x, y) * 0.57
                 + Noise(x * 2.03 + 5.2, y * 2.03 + 1.3) * 0.29
                 + Noise(x * 4.1 + 9.7, y * 4.1 + 3.1) * 0.14;
        }

        public static float Fbm(float x, float y) => (float)Fbm((double)x, (double)y);

        public static float InStair(StairDef s, float u, float v)
        {
            float pu = u - s.A.x;
            float pv = v - s.A.y;
            float t = (pu * s.Dir.x + pv * s.Dir.y) / s.Len;
            float side = Mathf.Abs(pu * s.Dir.y - pv * s.Dir.x);
            return (t >= 0f && t <= 1f && side <= s.Width) ? t : -1f;
        }

        public static bool InPlatform(PlatformDef p, float u, float v)
        {
            float pu = u - p.A.x;
            float pv = v - p.A.y;
            float t = (pu * p.Dir.x + pv * p.Dir.y) / p.Len;
            float side = Mathf.Abs(pu * p.Dir.y - pv * p.Dir.x);
            return t >= 0f && t <= 1f && side <= p.Width;
        }

        public static bool HasPlatformAtUV(float u, float v, out float platformHeight)
        {
            if (InPlatform(Bridge, u, v))
            {
                platformHeight = Bridge.Height;
                return true;
            }
            if (Vector2.Distance(new Vector2(u, v), DaisCenterUV) <= DaisRadius)
            {
                platformHeight = DaisHeight;
                return true;
            }
            platformHeight = -8f;
            return false;
        }

        private static float SegDist(float u, float v, Vector2 a, Vector2 b)
        {
            float du = b.x - a.x;
            float dv = b.y - a.y;
            float denom = du * du + dv * dv;
            float t = denom > 1e-6f ? Mathf.Clamp01(((u - a.x) * du + (v - a.y) * dv) / denom) : 0f;
            float dx = u - a.x - du * t;
            float dy = v - a.y - dv * t;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        public static float LineDist(Vector2[] pts, float u, float v)
        {
            float best = float.PositiveInfinity;
            for (int i = 1; i < pts.Length; i++)
            {
                float d = SegDist(u, v, pts[i - 1], pts[i]);
                if (d < best) best = d;
            }
            return best;
        }

        public static float RiverDist(float u, float v) => LineDist(RiverPointsUV, u, v);

        public static float PathDist(float u, float v)
        {
            float best = float.PositiveInfinity;
            for (int i = 0; i < PathsUV.Length; i++)
            {
                float d = LineDist(PathsUV[i], u, v);
                if (d < best) best = d;
            }
            return best;
        }

        public static TerrainSample TerrainAtUV(float u, float v)
        {
            float h = float.NegativeInfinity;
            RegionDef region = null;

            for (int r = 0; r < Regions.Length; r++)
            {
                RegionDef reg = Regions[r];
                float d = float.PositiveInfinity;
                for (int p = 0; p < reg.Parts.Length; p++)
                {
                    d = Mathf.Min(d, reg.Parts[p].Eval(u, v));
                }
                if (reg.Cut != null)
                {
                    for (int c = 0; c < reg.Cut.Length; c++)
                    {
                        d = Mathf.Max(d, -reg.Cut[c].Eval(u, v));
                    }
                }
                d += (Fbm((u / K) * 0.21f + reg.Seed * 17.3f, (v / K) * 0.21f - reg.Seed * 9.1f) - 0.5f) * reg.Wobble * K;
                if (d >= 0f) continue;

                if (reg.Height > h)
                {
                    h = reg.Height;
                    region = reg;
                }
            }

            if (region != null && !region.Flat)
            {
                h += (Fbm(u * 0.5f + 40f, v * 0.5f) - 0.5f) * 0.14f;
            }
            if (region == null)
            {
                h = -8f;
            }

            for (int i = 0; i < Stairs.Length; i++)
            {
                float t = InStair(Stairs[i], u, v);
                if (t >= 0f)
                {
                    return new TerrainSample
                    {
                        Height = Stairs[i].FromH + (Stairs[i].ToH - Stairs[i].FromH) * t,
                        Region = region,
                        Stair = Stairs[i],
                    };
                }
            }

            return new TerrainSample { Height = h, Region = region, Stair = null };
        }

        public static float HeightAtThree(float xThree, float zThree)
        {
            Vector2 uv = ThreeXZToUV(xThree, zThree);
            return TerrainAtUV(uv.x, uv.y).Height;
        }

        public static float GroundAtThree(float xThree, float zThree)
        {
            Vector2 uv = ThreeXZToUV(xThree, zThree);
            float ground = TerrainAtUV(uv.x, uv.y).Height;
            return HasPlatformAtUV(uv.x, uv.y, out float platH) ? Mathf.Max(platH, ground) : ground;
        }

        public static float GroundAtUnity(float xUnity, float zUnity) => GroundAtThree(zUnity, xUnity);

        public static Vector3 SpotUnityPos(Vector2 spotUV)
        {
            Vector2 xzT = UVToThreeXZ(spotUV.x, spotUV.y);
            float y = GroundAtThree(xzT.x, xzT.y);
            return ThreeToUnity(xzT.x, y, xzT.y);
        }
    }
}
