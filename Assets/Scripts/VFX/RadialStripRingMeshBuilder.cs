using UnityEngine;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Builds the procedural 3D flared wave-collar ring mesh for the 2D-Strip-to-3D Anime Radial Wind Wave.
    ///
    /// Topology contract:
    ///   - 56 radial segments (57 vertex columns so U = 0.0 and U = 1.0 share exact 3D positions
    ///     without welding, preventing UV wrap-around smearing and 1px mipmap seam artifacts)
    ///   - 6 vertical rings from V = 0.0 (grounded base) to V = 1.0 (flared wind-swept upper crest)
    ///   - Curved vertical cross-section passing cleanly through:
    ///       V = 0.0 -> r = 0.75, y = 0.00
    ///       V = 0.5 -> r = 1.10, y = 0.55
    ///       V = 1.0 -> r = 1.25, y = 0.95
    ///   - Vertex normals store the exact normalized outward radial vector (cos(theta), 0, sin(theta))
    ///     for clean vertex-shader radial wobble and outward crest curl deformation.
    /// </summary>
    public static class RadialStripRingMeshBuilder
    {
        public const int DefaultRadialSegments = 56;
        public const int DefaultVerticalRings = 6;
        public const float BaseRadius = 0.75f;
        public const float MidRadius = 1.10f;
        public const float CrestRadius = 1.25f;
        public const float BaseHeight = 0.00f;
        public const float MidHeight = 0.55f;
        public const float CrestHeight = 0.95f;

        public const float VerticalLipFrontZ = 0.25f;
        public const float VerticalTailBackZ = VerticalLipFrontZ - CrestHeight; // -0.70f

        /// <summary>Evaluates the smooth flared wave-collar radius at normalized height V in [0..1].</summary>
        public static float EvaluateRadius(float v)
        {
            float t = Mathf.Clamp01(v);
            // Exact quadratic passing through (0, 0.75), (0.5, 1.10), (1.0, 1.25)
            return -0.40f * t * t + 0.90f * t + 0.75f;
        }

        /// <summary>Evaluates the smooth flared wave-collar height Y at normalized height V in [0..1].</summary>
        public static float EvaluateHeight(float v)
        {
            float t = Mathf.Clamp01(v);
            // Exact quadratic passing through (0, 0.00), (0.5, 0.55), (1.0, 0.95)
            return -0.30f * t * t + 1.25f * t;
        }

        public static Mesh BuildFlaredRingMesh(
            int radialSegments = DefaultRadialSegments,
            int verticalRings = DefaultVerticalRings,
            string meshName = "SM_RadialWindWaveRing")
        {
            int segs = Mathf.Max(8, radialSegments);
            int rings = Mathf.Max(2, verticalRings);
            int cols = segs + 1; // Unwelded seam column: col 0 (U=0) and col segs (U=1) share exact XYZ

            int vertCount = cols * rings;
            int quadCount = segs * (rings - 1);
            int indexCount = quadCount * 6;

            Vector3[] vertices = new Vector3[vertCount];
            Vector3[] normals = new Vector3[vertCount];
            Vector2[] uvs = new Vector2[vertCount];
            Vector2[] uv2s = new Vector2[vertCount];
            int[] triangles = new int[indexCount];

            for (int r = 0; r < rings; r++)
            {
                float v = r / (float)(rings - 1);
                float radius = EvaluateRadius(v);
                float y = EvaluateHeight(v);

                for (int c = 0; c < cols; c++)
                {
                    float u = c / (float)segs;
                    // Force col == segs to use exact angle 0.0 so col 0 and col segs share bit-identical XYZ!
                    float theta = (c == segs) ? 0f : (u * Mathf.PI * 2f);
                    float cosT = Mathf.Cos(theta);
                    float sinT = Mathf.Sin(theta);

                    int idx = r * cols + c;
                    vertices[idx] = new Vector3(cosT * radius, y, sinT * radius);
                    normals[idx] = new Vector3(cosT, 0f, sinT);
                    uvs[idx] = new Vector2(u, v);
                    uv2s[idx] = Vector2.zero;
                }
            }

            int tri = 0;
            for (int r = 0; r < rings - 1; r++)
            {
                int row0 = r * cols;
                int row1 = (r + 1) * cols;
                for (int c = 0; c < segs; c++)
                {
                    int v00 = row0 + c;
                    int v10 = row0 + c + 1;
                    int v01 = row1 + c;
                    int v11 = row1 + c + 1;

                    // Outward-facing CW winding (with Cull Off, front face = outside of ring, back face = inside bowl)
                    triangles[tri++] = v00;
                    triangles[tri++] = v01;
                    triangles[tri++] = v10;

                    triangles[tri++] = v10;
                    triangles[tri++] = v01;
                    triangles[tri++] = v11;
                }
            }

            Mesh mesh = new Mesh { name = meshName };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            // Standard 2D UV2 keeps Shuriken UV2 stream cleanly packed; NEVER assign Float32 mesh.colors
            // because Unity Shuriken Mesh renderer reads mesh vertex color bytes as Color32 (1.0f = 0x00,0x00,0x80,0x3F = cobalt blue + 25% alpha!).
            mesh.uv2 = uv2s;
            mesh.triangles = triangles;
            // Generous bounds cover outward radial wobble + crest curl so orthographic frustum culling never clips
            mesh.bounds = new Bounds(new Vector3(0f, CrestHeight * 0.55f, 0f), new Vector3(4.2f, 2.4f, 4.2f));
            return mesh;
        }

        /// <summary>
        /// Builds the exact same 56x6 unwelded-seam flared wave-collar ring oriented VERTICALLY
        /// along local <c>+Z</c> with true supersonic Mach-cone aerodynamics:
        ///   - <c>V = 0.0</c> (narrow cutting shock-front lip, <c>r = 0.75</c>) leads FORWARD at <c>z = +0.25</c>
        ///   - <c>V = 0.5</c> (mid expansion, <c>r = 1.10</c>) sweeps backward at <c>z = -0.30</c>
        ///   - <c>V = 1.0</c> (wide flared ragged wind-tear skirt, <c>r = 1.25</c>) trails BACKWARD at <c>z = -0.70</c>
        /// Aligning transform <c>+Z</c> via <c>Quaternion.LookRotation(+blitzDir, Vector3.up)</c> places the
        /// tight cutting lip at the front of the strike and sweeps the flared ragged air tail behind it.
        /// </summary>
        public static Mesh BuildVerticalFlaredRingMesh(
            int radialSegments = DefaultRadialSegments,
            int verticalRings = DefaultVerticalRings,
            string meshName = "SM_RadialWindWaveRing_Vertical")
        {
            int segs = Mathf.Max(8, radialSegments);
            int rings = Mathf.Max(2, verticalRings);
            int cols = segs + 1;

            int vertCount = cols * rings;
            int quadCount = segs * (rings - 1);
            int indexCount = quadCount * 6;

            Vector3[] vertices = new Vector3[vertCount];
            Vector3[] normals = new Vector3[vertCount];
            Vector2[] uvs = new Vector2[vertCount];
            Vector2[] uv2s = new Vector2[vertCount];
            int[] triangles = new int[indexCount];

            for (int r = 0; r < rings; r++)
            {
                float v = r / (float)(rings - 1);
                float radius = EvaluateRadius(v);
                // Narrow cutting lip (V=0, r=0.75) leads at +Z (+0.25); wide flared wind-tear tail (V=1, r=1.25) trails toward -Z (-0.70)
                float z = VerticalLipFrontZ - EvaluateHeight(v);

                for (int c = 0; c < cols; c++)
                {
                    float u = c / (float)segs;
                    float theta = (c == segs) ? 0f : (u * Mathf.PI * 2f);
                    float cosT = Mathf.Cos(theta);
                    float sinT = Mathf.Sin(theta);

                    int idx = r * cols + c;
                    vertices[idx] = new Vector3(cosT * radius, sinT * radius, z);
                    normals[idx] = new Vector3(cosT, sinT, 0f);
                    uvs[idx] = new Vector2(u, v);
                    uv2s[idx] = Vector2.zero;
                }
            }

            int tri = 0;
            for (int r = 0; r < rings - 1; r++)
            {
                int row0 = r * cols;
                int row1 = (r + 1) * cols;
                for (int c = 0; c < segs; c++)
                {
                    int v00 = row0 + c;
                    int v10 = row0 + c + 1;
                    int v01 = row1 + c;
                    int v11 = row1 + c + 1;

                    // Outward-facing CW winding for dz/dv < 0: Cross(v01-v00, v10-v00) points strictly outward (+radial, +Z)
                    triangles[tri++] = v00;
                    triangles[tri++] = v01;
                    triangles[tri++] = v10;

                    triangles[tri++] = v10;
                    triangles[tri++] = v01;
                    triangles[tri++] = v11;
                }
            }

            Mesh mesh = new Mesh { name = meshName };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            // Standard 2D UV2 with NO Float32 mesh.colors so Shuriken particle Color32 stream stays 100% pure white!
            mesh.uv2 = uv2s;
            mesh.triangles = triangles;
            // Generous bounds cover explosive ~1.7x-1.9x v7 radial spread + outward curl so orthographic view never frustum-culls early
            mesh.bounds = new Bounds(new Vector3(0f, 0f, (VerticalLipFrontZ + VerticalTailBackZ) * 0.5f), new Vector3(7.6f, 7.6f, 3.6f));
            return mesh;
        }
    }
}
