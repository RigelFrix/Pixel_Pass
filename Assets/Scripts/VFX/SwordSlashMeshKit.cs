using UnityEngine;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Procedural mesh generator implementing Steps 1 and 5 of the Sword Slash VFX Specification:
    ///   - <c>SlashArcMesh</c>: flat uniform crescent band, R_in = 0.58, R_out = 1.00, R_mid = 0.79,
    ///     start 205 deg -> end -25 deg (230 deg clockwise over forward apex), 64 x 4 segments, square UVs [0..1]^2.
    ///   - <c>SlashWindMesh</c>: scaled wider wind crescent, R_in = 0.50, R_out = 1.12,
    ///     start 210 deg -> end -30 deg (240 deg clockwise), 64 x 4 segments, square UVs [0..1]^2.
    ///
    /// Lies in the local XZ slash plane (+X right, +Z forward/top, +Y up/normal toward camera)
    /// so layer offsets (-0.01 wind, 0.00 main, +0.01 edge, +0.02 sparks) stack cleanly with zero flips.
    /// </summary>
    public static class SwordSlashMeshKit
    {
        public const float MainInnerRadius = 0.58f;
        public const float MainOuterRadius = 1.00f;
        public const float MainMidRadius = 0.79f;
        public const float MainStartAngleDeg = 205f;
        public const float MainEndAngleDeg = -25f;
        private const float StrokeInner = 0.40f;
        private const float StrokeOuter = 1.10f;

        internal static float StrokeHeight(float radius)
        {
            float v = Mathf.InverseLerp(StrokeInner, StrokeOuter, radius);
            return 1.4f * v * (1f - v) * (StrokeOuter - StrokeInner);
        }

        // Stylized crescent endpoint taper: narrows inner/outer arc edges smoothly toward the outer cutting
        // spine at both terminal tips (t -> 0 and t -> 1) while preserving full [0.58..1.00] width across center.
        public const float MainTipTaperTailFraction = 0.24f;
        public const float MainTipTaperHeadFraction = 0.28f;
        public const float MainTipMinWidthFraction = 0.14f;
        public const float MainTipSpineFraction = 0.76f;

        public const float WindInnerRadius = 0.50f;
        public const float WindOuterRadius = 1.12f;
        public const float WindStartAngleDeg = 210f;
        public const float WindEndAngleDeg = -30f;

        public const float WindTipTaperTailFraction = 0.26f;
        public const float WindTipTaperHeadFraction = 0.28f;
        public const float WindTipMinWidthFraction = 0.20f;
        public const float WindTipSpineFraction = 0.65f;

        public const int ArcSegments = 64;
        public const int RadialSegments = 4;

        // Step 7 Impact Line normalized unit-length quad pivot fractions (video-audited asymmetric growth):
        // x in [-0.14, +0.86] (length 1.0), z in [-0.5, +0.5] (thickness 1.0) around anchor pivot (0, 0, 0).
        // At default impactLength = 2.46 & impactAnchorOffset = (-0.32, 0.995):
        //   left end  = -0.32 - 0.14 * 2.46 = -0.664
        //   right end = -0.32 + 0.86 * 2.46 = +1.796 (extending +0.80 beyond outer radius R_out = 1.0)
        public const float ImpactPivotLeftFraction = 0.14f;
        public const float ImpactPivotRightFraction = 0.86f;

        // Standalone Hit-Confirmed Slash quad: strictly midpoint-centered (x in [-0.5, +0.5]) so local (0,0,0)
        // places the geometric midpoint of the straight impact line directly on the authoritative HitPoint.
        public const float HitImpactPivotHalfFraction = 0.50f;

        private static Mesh cachedMainCw;
        private static Mesh cachedMainCcw;
        private static Mesh cachedStrokeCw;
        private static Mesh cachedStrokeCcw;
        private static Mesh cachedWindCw;
        private static Mesh cachedWindCcw;
        private static Mesh cachedImpactQuad;

        // Completely separate cached Mesh instances for HitConfirmedSlashVfx (generous world-safe bounds)
        // so Hit Slash bounds/state can never affect Main Swing Slash meshes.
        private static Mesh cachedHitMainCw;
        private static Mesh cachedHitMainCcw;
        private static Mesh cachedHitWindCw;
        private static Mesh cachedHitWindCcw;
        private static Mesh cachedHitImpactQuad;

        public static Mesh GetOrCreateMainArcMesh(bool clockwise = true)
        {
            if (clockwise)
            {
                if (cachedMainCw == null)
                {
                    cachedMainCw = BuildArcMesh(
                        "SlashArcMesh_CW",
                        MainInnerRadius,
                        MainOuterRadius,
                        MainStartAngleDeg,
                        MainEndAngleDeg,
                        clockwise: true,
                        MainTipTaperTailFraction,
                        MainTipTaperHeadFraction,
                        MainTipMinWidthFraction,
                        MainTipSpineFraction);
                }
                return cachedMainCw;
            }

            if (cachedMainCcw == null)
            {
                cachedMainCcw = BuildArcMesh(
                    "SlashArcMesh_CCW",
                    MainInnerRadius,
                    MainOuterRadius,
                    MainStartAngleDeg,
                    MainEndAngleDeg,
                    clockwise: false,
                    MainTipTaperTailFraction,
                    MainTipTaperHeadFraction,
                    MainTipMinWidthFraction,
                    MainTipSpineFraction);
            }
            return cachedMainCcw;
        }

        /// <summary>
        /// The moving brush owns its taper. Give it a constant-width canvas with
        /// space for the glow outside the blade and the splintered inner wake.
        /// </summary>
        public static Mesh GetOrCreateStrokeArcMesh(bool clockwise)
        {
            ref Mesh cached = ref (clockwise ? ref cachedStrokeCw : ref cachedStrokeCcw);
            if (cached == null)
            {
                cached = BuildArcMesh(clockwise ? "SlashStroke_CW" : "SlashStroke_CCW",
                    StrokeInner, StrokeOuter, MainStartAngleDeg, MainEndAngleDeg, clockwise, curved: true);
            }
            return cached;
        }

        public static Mesh GetOrCreateWindArcMesh(bool clockwise = true)
        {
            if (clockwise)
            {
                if (cachedWindCw == null)
                {
                    cachedWindCw = BuildArcMesh(
                        "SlashWindMesh_CW",
                        WindInnerRadius,
                        WindOuterRadius,
                        WindStartAngleDeg,
                        WindEndAngleDeg,
                        clockwise: true,
                        WindTipTaperTailFraction,
                        WindTipTaperHeadFraction,
                        WindTipMinWidthFraction,
                        WindTipSpineFraction);
                }
                return cachedWindCw;
            }

            if (cachedWindCcw == null)
            {
                cachedWindCcw = BuildArcMesh(
                    "SlashWindMesh_CCW",
                    WindInnerRadius,
                    WindOuterRadius,
                    WindStartAngleDeg,
                    WindEndAngleDeg,
                    clockwise: false,
                    WindTipTaperTailFraction,
                    WindTipTaperHeadFraction,
                    WindTipMinWidthFraction,
                    WindTipSpineFraction);
            }
            return cachedWindCcw;
        }

        /// <summary>
        /// Step 7 Impact Line: single flat unit-length, unit-thickness quad in local XZ slash plane
        /// pivoted at the asymmetric scale anchor (x in [-0.14, +0.86], z in [-0.5, +0.5], normal +Y).
        /// UVs: uv.x = 0 at left end, 1 at right end; uv.y = 0 at bottom, 1 at top.
        /// Scaling X grows mostly to the right around the anchor point; flipping X mirrors cleanly.
        /// </summary>
        public static Mesh GetOrCreateImpactLineQuadMesh()
        {
            if (cachedImpactQuad != null) return cachedImpactQuad;

            float x0 = -ImpactPivotLeftFraction;
            float x1 = ImpactPivotRightFraction;
            const float z0 = -0.5f;
            const float z1 = 0.5f;

            cachedImpactQuad = new Mesh
            {
                name = "SlashImpactLineQuad",
                hideFlags = HideFlags.HideAndDontSave,
                vertices = new[]
                {
                    new Vector3(x0, 0f, z0),
                    new Vector3(x1, 0f, z0),
                    new Vector3(x0, 0f, z1),
                    new Vector3(x1, 0f, z1)
                },
                normals = new[]
                {
                    Vector3.up,
                    Vector3.up,
                    Vector3.up,
                    Vector3.up
                },
                uv = new[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(1f, 0f),
                    new Vector2(0f, 1f),
                    new Vector2(1f, 1f)
                },
                colors = new[]
                {
                    Color.white,
                    Color.white,
                    Color.white,
                    Color.white
                },
                triangles = new[] { 0, 2, 1, 1, 2, 3 }
            };
            cachedImpactQuad.RecalculateBounds();
            return cachedImpactQuad;
        }

        public static Mesh GetOrCreateHitMainArcMesh(bool clockwise = true)
        {
            if (clockwise)
            {
                if (cachedHitMainCw == null)
                {
                    cachedHitMainCw = BuildArcMesh(
                        "HitSlashArcMesh_CW",
                        MainInnerRadius, MainOuterRadius, MainStartAngleDeg, MainEndAngleDeg, clockwise: true,
                        MainTipTaperTailFraction, MainTipTaperHeadFraction, MainTipMinWidthFraction, MainTipSpineFraction);
                    cachedHitMainCw.bounds = new Bounds(Vector3.zero, new Vector3(6.0f, 2.0f, 6.0f));
                }
                return cachedHitMainCw;
            }

            if (cachedHitMainCcw == null)
            {
                cachedHitMainCcw = BuildArcMesh(
                    "HitSlashArcMesh_CCW",
                    MainInnerRadius, MainOuterRadius, MainStartAngleDeg, MainEndAngleDeg, clockwise: false,
                    MainTipTaperTailFraction, MainTipTaperHeadFraction, MainTipMinWidthFraction, MainTipSpineFraction);
                cachedHitMainCcw.bounds = new Bounds(Vector3.zero, new Vector3(6.0f, 2.0f, 6.0f));
            }
            return cachedHitMainCcw;
        }

        public static Mesh GetOrCreateHitWindArcMesh(bool clockwise = true)
        {
            if (clockwise)
            {
                if (cachedHitWindCw == null)
                {
                    cachedHitWindCw = BuildArcMesh(
                        "HitSlashWindMesh_CW",
                        WindInnerRadius, WindOuterRadius, WindStartAngleDeg, WindEndAngleDeg, clockwise: true,
                        WindTipTaperTailFraction, WindTipTaperHeadFraction, WindTipMinWidthFraction, WindTipSpineFraction);
                    cachedHitWindCw.bounds = new Bounds(Vector3.zero, new Vector3(6.0f, 2.0f, 6.0f));
                }
                return cachedHitWindCw;
            }

            if (cachedHitWindCcw == null)
            {
                cachedHitWindCcw = BuildArcMesh(
                    "HitSlashWindMesh_CCW",
                    WindInnerRadius, WindOuterRadius, WindStartAngleDeg, WindEndAngleDeg, clockwise: false,
                    WindTipTaperTailFraction, WindTipTaperHeadFraction, WindTipMinWidthFraction, WindTipSpineFraction);
                cachedHitWindCcw.bounds = new Bounds(Vector3.zero, new Vector3(6.0f, 2.0f, 6.0f));
            }
            return cachedHitWindCcw;
        }

        /// <summary>
        /// Dedicated midpoint-centered unit quad for <see cref="HitConfirmedSlashVfx"/>:
        /// spans x in [-0.5, +0.5], z in [-0.5, +0.5] so local (0, 0, 0) aligns the exact geometric
        /// midpoint of the straight impact line directly onto the authoritative collision HitPoint.
        /// </summary>
        public static Mesh GetOrCreateHitImpactLineQuadMesh()
        {
            if (cachedHitImpactQuad != null) return cachedHitImpactQuad;

            const float x0 = -HitImpactPivotHalfFraction;
            const float x1 = HitImpactPivotHalfFraction;
            const float z0 = -0.5f;
            const float z1 = 0.5f;

            cachedHitImpactQuad = new Mesh
            {
                name = "HitSlashImpactLineQuad",
                hideFlags = HideFlags.HideAndDontSave,
                vertices = new[]
                {
                    new Vector3(x0, 0f, z0),
                    new Vector3(x1, 0f, z0),
                    new Vector3(x0, 0f, z1),
                    new Vector3(x1, 0f, z1)
                },
                normals = new[]
                {
                    Vector3.up,
                    Vector3.up,
                    Vector3.up,
                    Vector3.up
                },
                uv = new[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(1f, 0f),
                    new Vector2(0f, 1f),
                    new Vector2(1f, 1f)
                },
                colors = new[]
                {
                    Color.white,
                    Color.white,
                    Color.white,
                    Color.white
                },
                triangles = new[] { 0, 2, 1, 1, 2, 3 }
            };
            cachedHitImpactQuad.bounds = new Bounds(Vector3.zero, new Vector3(12.0f, 4.0f, 12.0f));
            return cachedHitImpactQuad;
        }

        /// <summary>
        /// Evaluates the stylized crescent inner/outer radii at normalized arc parameter <paramref name="t"/> in [0..1].
        /// Preserves exact [innerRadius..outerRadius] across the central sweep while smoothly narrowing both
        /// terminal ends toward <paramref name="spineFraction"/> along the outer blade edge.
        /// </summary>
        public static void EvaluateArcRadialBounds(
            float t,
            float innerRadius,
            float outerRadius,
            float tailTaperFraction,
            float headTaperFraction,
            float minWidthFraction,
            float spineFraction,
            out float localInnerRadius,
            out float localOuterRadius)
        {
            float clampedT = Mathf.Clamp01(t);
            float tailFactor = tailTaperFraction > 1e-4f
                ? SwordSlashTimelineSample.Smoothstep(0.0f, tailTaperFraction, clampedT)
                : 1.0f;
            float headFactor = headTaperFraction > 1e-4f
                ? SwordSlashTimelineSample.Smoothstep(0.0f, headTaperFraction, 1.0f - clampedT)
                : 1.0f;
            float widthFactor = Mathf.Lerp(Mathf.Clamp(minWidthFraction, 0.05f, 1.0f), 1.0f, tailFactor * headFactor);
            float spineRadius = Mathf.Lerp(innerRadius, outerRadius, Mathf.Clamp01(spineFraction));

            localInnerRadius = Mathf.Lerp(spineRadius, innerRadius, widthFactor);
            localOuterRadius = Mathf.Lerp(spineRadius, outerRadius, widthFactor);
        }

        /// <summary>
        /// Evaluates a point and unit tangent along the Step 1 / Step 6 arc in local XZ space:
        ///   - CW: theta = lerp(205 deg, -25 deg, t), pos = (cos(theta), 0, sin(theta)) * r,
        ///         tangent = (sin(theta), 0, -cos(theta)).
        ///     Check: left (180 deg) -> tangent (0, 0, +1) forward/up;
        ///            top  ( 90 deg) -> tangent (+1, 0, 0) right;
        ///            right(  0 deg) -> tangent (0, 0, -1) back/down.
        ///   - CCW: mirrors sweep cleanly from -25 deg -> 205 deg with inverted tangent.
        /// </summary>
        public static void SampleRingPointAndTangent(
            bool clockwise,
            float normalizedT,
            float radius,
            out Vector3 localPos,
            out Vector3 localTangent)
        {
            float t = Mathf.Clamp01(normalizedT);
            float thetaDeg = clockwise
                ? Mathf.Lerp(MainStartAngleDeg, MainEndAngleDeg, t)
                : Mathf.Lerp(MainEndAngleDeg, MainStartAngleDeg, t);
            float rad = thetaDeg * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad);
            float s = Mathf.Sin(rad);

            localPos = new Vector3(c * radius, 0f, s * radius);
            float sign = clockwise ? 1f : -1f;
            localTangent = new Vector3(s * sign, 0f, -c * sign).normalized;
        }

        private static Mesh BuildArcMesh(
            string meshName,
            float innerRadius,
            float outerRadius,
            float startDegCw,
            float endDegCw,
            bool clockwise,
            float tailTaperFraction = 0f,
            float headTaperFraction = 0f,
            float minWidthFraction = 1f,
            float spineFraction = 0.76f,
            bool curved = false)
        {
            int cols = ArcSegments + 1;
            int radialSegments = curved ? 2 * RadialSegments : RadialSegments;
            int rows = radialSegments + 1;
            int vertCount = cols * rows;

            var verts = new Vector3[vertCount];
            var normals = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var colors = new Color[vertCount];
            var tris = new int[ArcSegments * radialSegments * 6];

            float startDeg = clockwise ? startDegCw : endDegCw;
            float endDeg = clockwise ? endDegCw : startDegCw;

            for (int i = 0; i < cols; i++)
            {
                float t = i / (float)ArcSegments;
                float rad = Mathf.Lerp(startDeg, endDeg, t) * Mathf.Deg2Rad;
                float cosT = Mathf.Cos(rad);
                float sinT = Mathf.Sin(rad);

                EvaluateArcRadialBounds(
                    t,
                    innerRadius,
                    outerRadius,
                    tailTaperFraction,
                    headTaperFraction,
                    minWidthFraction,
                    spineFraction,
                    out float localInnerR,
                    out float localOuterR);

                for (int j = 0; j < rows; j++)
                {
                    float v = j / (float)radialSegments;
                    float r = Mathf.Lerp(localInnerR, localOuterR, v);

                    int idx = i * rows + j;
                    // A parabolic arch returns to the original plane at both edges.
                    float height = curved ? StrokeHeight(r) : 0f;
                    float slope = curved ? 1.4f * (1f - 2f * v) : 0f;
                    verts[idx] = new Vector3(cosT * r, height, sinT * r);
                    normals[idx] = new Vector3(-cosT * slope, 1f, -sinT * slope).normalized;
                    uvs[idx] = new Vector2(t, v);
                    colors[idx] = Color.white;
                }
            }

            int triIdx = 0;
            for (int i = 0; i < ArcSegments; i++)
            {
                for (int j = 0; j < radialSegments; j++)
                {
                    int a = i * rows + j;
                    int b = (i + 1) * rows + j;
                    int c = i * rows + (j + 1);
                    int d = (i + 1) * rows + (j + 1);

                    tris[triIdx++] = a;
                    tris[triIdx++] = c;
                    tris[triIdx++] = b;
                    tris[triIdx++] = b;
                    tris[triIdx++] = c;
                    tris[triIdx++] = d;
                }
            }

            Mesh mesh = new()
            {
                name = meshName,
                hideFlags = HideFlags.HideAndDontSave,
                vertices = verts,
                normals = normals,
                uv = uvs,
                colors = colors,
                triangles = tris
            };
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
