using System.Collections.Generic;
using UnityEngine;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Reusable procedural low-poly beveled Voronoi rock mesh kit designed for <c>Stylized/Geo Rock Lit</c>.
    /// Every polygon ridge (top perimeter and vertical side corners) is built with explicit narrow 3D chamfer
    /// bevel strips carrying <c>color.r = 1</c> while flat polygon interiors carry <c>color.r = 0</c>, producing
    /// razor-sharp Geo-Petra-style edge catch-lines under MSAA with zero triangulation diagonal artifacts.
    ///
    /// Vertex color layout:
    ///   - R: 3D chamfered bevel ridge mask (1 = ridge highlight, 0 = flat stone facet)
    ///   - G: local base-to-crest height (0 = buried root, 1 = upper crest)
    ///   - B: per-facet tone variation (0..1)
    ///   - A: basal &amp; mid-height fracture ember seam mask (0..1)
    /// </summary>
    public sealed class GeoRockMeshKit
    {
        public const int SlabVariantCount = 4;
        public const int RubbleVariantCount = 3;
        public const int SpireVariantCount = 3;
        public const int PebbleVariantCount = 3;

        public readonly Mesh[] SlabMeshes = new Mesh[SlabVariantCount];
        public readonly Mesh[] RubbleMeshes = new Mesh[RubbleVariantCount];
        public readonly Mesh[] SpireMeshes = new Mesh[SpireVariantCount];
        public readonly Mesh[] PebbleMeshes = new Mesh[PebbleVariantCount];
        public readonly Mesh GroundQuadMesh;
        public readonly Mesh BillboardQuadMesh;

        private bool disposed;

        public GeoRockMeshKit()
        {
            SlabMeshes[0] = BuildBeveledVoronoiSlab(sides: 5, seed: 11, topSlopeX: 0.08f, topSlopeZ: -0.05f, aspectX: 1.08f, aspectZ: 0.92f, name: "GeoSlab_Voronoi5");
            SlabMeshes[1] = BuildBeveledVoronoiSlab(sides: 6, seed: 29, topSlopeX: -0.06f, topSlopeZ: 0.09f, aspectX: 0.96f, aspectZ: 1.12f, name: "GeoSlab_Voronoi6A");
            SlabMeshes[2] = BuildBeveledVoronoiSlab(sides: 6, seed: 53, topSlopeX: 0.05f, topSlopeZ: 0.07f, aspectX: 1.16f, aspectZ: 0.88f, name: "GeoSlab_Voronoi6B");
            SlabMeshes[3] = BuildBeveledVoronoiSlab(sides: 7, seed: 79, topSlopeX: -0.07f, topSlopeZ: -0.06f, aspectX: 1.02f, aspectZ: 1.04f, name: "GeoSlab_Voronoi7");

            RubbleMeshes[0] = BuildFacetedRubbleChunk(sides: 5, seed: 503, crestBiasX: 0.16f, crestBiasZ: 0.12f, aspectX: 1.18f, aspectZ: 0.86f, name: "GeoRubble_WedgeChunkA");
            RubbleMeshes[1] = BuildFacetedRubbleChunk(sides: 6, seed: 569, crestBiasX: -0.14f, crestBiasZ: 0.18f, aspectX: 0.90f, aspectZ: 1.16f, name: "GeoRubble_FractureBlockB");
            RubbleMeshes[2] = BuildFacetedRubbleChunk(sides: 5, seed: 631, crestBiasX: 0.10f, crestBiasZ: -0.16f, aspectX: 1.06f, aspectZ: 0.94f, name: "GeoRubble_BrokenSlabC");

            SpireMeshes[0] = BuildBeveledEarthSpire(sides: 5, seed: 101, leanX: 0.14f, leanZ: 0.22f, shoulderHeight: 0.54f, shoulderScale: 0.64f, name: "GeoSpire_MainFang");
            SpireMeshes[1] = BuildBeveledEarthSpire(sides: 6, seed: 149, leanX: -0.18f, leanZ: 0.28f, shoulderHeight: 0.48f, shoulderScale: 0.72f, name: "GeoSpire_Monolith");
            SpireMeshes[2] = BuildBeveledEarthSpire(sides: 5, seed: 211, leanX: 0.08f, leanZ: 0.34f, shoulderHeight: 0.58f, shoulderScale: 0.58f, name: "GeoSpire_JaggedTusk");

            PebbleMeshes[0] = BuildBeveledPebble(sides: 5, seed: 307, name: "GeoPebble_ChunkA");
            PebbleMeshes[1] = BuildBeveledPebble(sides: 6, seed: 353, name: "GeoPebble_ChunkB");
            PebbleMeshes[2] = BuildBeveledPebble(sides: 5, seed: 409, name: "GeoPebble_ChunkC");

            GroundQuadMesh = BuildGroundQuadMesh();
            BillboardQuadMesh = BuildBillboardQuadMesh();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            DisposeArray(SlabMeshes);
            DisposeArray(RubbleMeshes);
            DisposeArray(SpireMeshes);
            DisposeArray(PebbleMeshes);
            SafeDestroy(GroundQuadMesh);
            SafeDestroy(BillboardQuadMesh);
        }

        private static void DisposeArray(Mesh[] meshes)
        {
            if (meshes == null) return;
            for (int i = 0; i < meshes.Length; i++)
            {
                SafeDestroy(meshes[i]);
                meshes[i] = null;
            }
        }

        private static void SafeDestroy(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }

        private static float Hash(int seed, int idx)
        {
            uint x = (uint)(seed * 73856093 ^ idx * 19349663 ^ 0x27D4EB2D);
            x ^= x >> 15;
            x *= 0x85EBCA6Bu;
            x ^= x >> 13;
            x *= 0xC2B2AE35u;
            x ^= x >> 16;
            return (x & 0x00FFFFFFu) / 16777215f;
        }

        private static Vector2[] BuildVoronoiPolygon2D(int sides, int seed, float aspectX, float aspectZ)
        {
            var pts = new Vector2[sides];
            float angleStep = Mathf.PI * 2f / sides;
            float baseRot = Hash(seed, 0) * Mathf.PI * 2f;

            for (int i = 0; i < sides; i++)
            {
                float jitterA = (Hash(seed, i * 3 + 1) - 0.5f) * angleStep * 0.30f;
                float a = baseRot + i * angleStep + jitterA;
                float r = Mathf.Lerp(0.41f, 0.56f, Hash(seed, i * 3 + 2));
                pts[i] = new Vector2(Mathf.Cos(a) * r * aspectX, Mathf.Sin(a) * r * aspectZ);
            }
            return pts;
        }

        /// <summary>
        /// Builds a thick irregular Voronoi stone slab anchored below y=0 (-0.28..1.0) with true 3D chamfered
        /// top and vertical corner bevels so every polygonal edge catches crisp ivory highlights.
        /// </summary>
        private static Mesh BuildBeveledVoronoiSlab(
            int sides, int seed, float topSlopeX, float topSlopeZ, float aspectX, float aspectZ, string name)
        {
            var verts = new List<Vector3>(sides * 24);
            var norms = new List<Vector3>(sides * 24);
            var cols = new List<Color>(sides * 24);
            var tris = new List<int>(sides * 36);

            Vector2[] poly = BuildVoronoiPolygon2D(sides, seed, aspectX, aspectZ);
            const float baseDepth = -0.32f;
            const float height = 1.00f;
            const float bevelH = 0.085f;
            const float bevelInset = 0.855f;
            const float cornerSplit = 0.085f;

            Vector3 TopPt(Vector2 p2, float yBase)
            {
                float y = yBase + p2.x * topSlopeX + p2.y * topSlopeZ;
                return new Vector3(p2.x, y, p2.y);
            }

            // Compute top plateau centroid
            Vector3 topCenter = Vector3.zero;
            for (int i = 0; i < sides; i++)
            {
                topCenter += TopPt(poly[i] * bevelInset, height + 0.03f);
            }
            topCenter /= sides;

            // Precompute split corner positions (L/R along each edge) for crisp vertical corner bevels
            var baseL = new Vector3[sides];
            var baseR = new Vector3[sides];
            var wallL = new Vector3[sides];
            var wallR = new Vector3[sides];
            var topInner = new Vector3[sides];

            for (int i = 0; i < sides; i++)
            {
                int prev = (i - 1 + sides) % sides;
                int next = (i + 1) % sides;
                Vector2 p = poly[i];
                Vector2 pPrev = poly[prev];
                Vector2 pNext = poly[next];

                Vector2 cPrev = Vector2.Lerp(p, pPrev, cornerSplit);
                Vector2 cNext = Vector2.Lerp(p, pNext, cornerSplit);

                // Slightly flared buried base so rising slabs never expose a thin floating bottom edge
                baseL[i] = new Vector3(cPrev.x * 1.12f, baseDepth, cPrev.y * 1.12f);
                baseR[i] = new Vector3(cNext.x * 1.12f, baseDepth, cNext.y * 1.12f);

                wallL[i] = TopPt(cPrev, height - bevelH);
                wallR[i] = TopPt(cNext, height - bevelH);
                topInner[i] = TopPt(p * bevelInset, height);
            }

            // 1. Flat polygonal top plateau (color.r = 0 -> clean lit stone face, ZERO diagonal edge lines!)
            float topTone = Mathf.Lerp(0.68f, 0.92f, Hash(seed, 90));
            Color colTop = new(0f, 1.0f, topTone, 0.0f);
            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                AddFlatTri(verts, norms, cols, tris, topCenter, topInner[next], topInner[i], Vector3.up, colTop, colTop, colTop);
            }

            // 2. For each side edge: flat side wall + 45-deg top perimeter bevel strip + corner bevel strip + corner gusset
            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                Vector2 mid2 = (poly[i] + poly[next]) * 0.5f;
                Vector3 sideOut = new Vector3(mid2.x, 0.08f, mid2.y).normalized;
                Vector3 bevelOut = (sideOut + Vector3.up * 0.85f).normalized;

                float wallTone = Mathf.Lerp(0.24f, 0.72f, Hash(seed, 100 + i));
                Color cWallBot = new(0f, 0.05f, wallTone * 0.85f, 0.92f); // hot ember seam near buried tear root
                Color cWallTop = new(0f, 0.84f, wallTone, 0.04f);

                // Flat polygonal side wall
                AddFlatQuad(verts, norms, cols, tris, baseR[i], baseL[next], wallL[next], wallR[i], sideOut, cWallBot, cWallBot, cWallTop, cWallTop);

                // Top perimeter 3D chamfer bevel strip (color.r = 1 -> razor-crisp Geo Petra ivory highlight!)
                Color cBevelBot = new(1.0f, 0.90f, 0.88f, 0.08f);
                Color cBevelTop = new(1.0f, 0.98f, 0.95f, 0.00f);
                AddFlatQuad(verts, norms, cols, tris, wallR[i], wallL[next], topInner[next], topInner[i], bevelOut, cBevelBot, cBevelBot, cBevelTop, cBevelTop);

                // Vertical corner bevel strip at vertex i
                Vector3 cornerOut = new Vector3(poly[i].x, 0.08f, poly[i].y).normalized;
                Color cCornerBot = new(0.92f, 0.08f, 0.76f, 0.88f);
                Color cCornerTop = new(1.0f, 0.92f, 0.92f, 0.14f);
                AddFlatQuad(verts, norms, cols, tris, baseL[i], baseR[i], wallR[i], wallL[i], cornerOut, cCornerBot, cCornerBot, cCornerTop, cCornerTop);

                // Top corner triangular bevel gusset joining vertical corner bevel cleanly into top rim
                Vector3 gussetOut = (cornerOut + Vector3.up * 0.9f).normalized;
                AddFlatTri(verts, norms, cols, tris, wallL[i], wallR[i], topInner[i], gussetOut, cCornerTop, cCornerTop, cBevelTop);
            }

            return FinalizeMesh(name, verts, norms, cols, tris);
        }

        /// <summary>
        /// Builds a low, chunky, fractured angular stone piece anchored below y=0 (-0.28..1.0) with an
        /// off-center broken ridge and faceted flat faces (no tall spike silhouette, no cube/sphere uniformity,
        /// zero ember seam weight). Designed for broken-pavement seismic waves and rubble patches.
        /// </summary>
        private static Mesh BuildFacetedRubbleChunk(
            int sides, int seed, float crestBiasX, float crestBiasZ, float aspectX, float aspectZ, string name)
        {
            var verts = new List<Vector3>(sides * 24);
            var norms = new List<Vector3>(sides * 24);
            var cols = new List<Color>(sides * 24);
            var tris = new List<int>(sides * 32);

            Vector2[] poly = BuildVoronoiPolygon2D(sides, seed, aspectX, aspectZ);
            const float baseDepth = -0.28f;
            const float shoulderBase = 0.56f;
            const float crestHeight = 0.96f;
            const float cornerSplit = 0.08f;

            var baseL = new Vector3[sides];
            var baseR = new Vector3[sides];
            var midL = new Vector3[sides];
            var midR = new Vector3[sides];
            var crown = new Vector3[sides];

            Vector3 crestCenter = new(crestBiasX * 0.42f, crestHeight, crestBiasZ * 0.42f);

            for (int i = 0; i < sides; i++)
            {
                int prev = (i - 1 + sides) % sides;
                int next = (i + 1) % sides;
                Vector2 p = poly[i];
                Vector2 cPrev = Vector2.Lerp(p, poly[prev], cornerSplit);
                Vector2 cNext = Vector2.Lerp(p, poly[next], cornerSplit);

                float slopeBias = p.x * crestBiasX * 0.45f + p.y * crestBiasZ * 0.45f;
                float shoulderY = Mathf.Clamp(shoulderBase + slopeBias + (Hash(seed, 20 + i) - 0.5f) * 0.22f, 0.34f, 0.80f);
                float crownY = Mathf.Clamp(shoulderY + Mathf.Lerp(0.14f, 0.26f, Hash(seed, 40 + i)), 0.56f, 0.98f);
                float crownInset = Mathf.Lerp(0.56f, 0.74f, Hash(seed, 60 + i));

                baseL[i] = new Vector3(cPrev.x * 1.14f, baseDepth, cPrev.y * 1.14f);
                baseR[i] = new Vector3(cNext.x * 1.14f, baseDepth, cNext.y * 1.14f);

                midL[i] = new Vector3(cPrev.x * 0.96f, shoulderY, cPrev.y * 0.96f);
                midR[i] = new Vector3(cNext.x * 0.96f, shoulderY, cNext.y * 0.96f);

                crown[i] = new Vector3(
                    p.x * crownInset + crestBiasX * 0.22f,
                    crownY,
                    p.y * crownInset + crestBiasZ * 0.22f);
            }

            Color cCrest = new(0.12f, 1.0f, Mathf.Lerp(0.76f, 0.94f, Hash(seed, 95)), 0f);

            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                Vector2 mid2 = (poly[i] + poly[next]) * 0.5f;
                Vector3 sideOut = new Vector3(mid2.x, 0.08f, mid2.y).normalized;
                Vector3 bevelOut = (sideOut + Vector3.up * 0.95f).normalized;
                Vector3 cornerOut = new Vector3(poly[i].x, 0.08f, poly[i].y).normalized;

                float wallTone = Mathf.Lerp(0.28f, 0.72f, Hash(seed, 110 + i));
                float capTone = Mathf.Lerp(0.62f, 0.92f, Hash(seed, 130 + i));

                Color cWallBot = new(0f, 0.04f, wallTone * 0.84f, 0f);
                Color cWallTop = new(0f, 0.68f, wallTone, 0f);
                Color cCap = new(0f, 0.92f, capTone, 0f);
                Color cBevelBot = new(0.85f, 0.74f, 0.86f, 0f);
                Color cBevelTop = new(0.95f, 0.94f, 0.92f, 0f);

                // Lower broken wall
                AddFlatQuad(verts, norms, cols, tris, baseR[i], baseL[next], midL[next], midR[i], sideOut, cWallBot, cWallBot, cWallTop, cWallTop);
                // Angled fractured upper shoulder bevel
                AddFlatQuad(verts, norms, cols, tris, midR[i], midL[next], crown[next], crown[i], bevelOut, cBevelBot, cBevelBot, cBevelTop, cBevelTop);
                // Faceted asymmetric top cap
                AddFlatTri(verts, norms, cols, tris, crestCenter, crown[next], crown[i], Vector3.up, cCrest, cCap, cCap);
                // Vertical corner chamfer + top gusset
                AddFlatQuad(verts, norms, cols, tris, baseL[i], baseR[i], midR[i], midL[i], cornerOut, cWallBot, cWallBot, cBevelBot, cBevelBot);
                AddFlatTri(verts, norms, cols, tris, midL[i], midR[i], crown[i], (cornerOut + Vector3.up * 0.85f).normalized, cBevelBot, cBevelBot, cBevelTop);
            }

            return FinalizeMesh(name, verts, norms, cols, tris);
        }

        /// <summary>
        /// Builds a jagged two-tier faceted earth-ascend monolith/fang (y = -0.24..1.0) with crisp vertical
        /// corner bevels and a mid-height fractured ledge carrying ember seam weights.
        /// </summary>
        private static Mesh BuildBeveledEarthSpire(
            int sides, int seed, float leanX, float leanZ, float shoulderHeight, float shoulderScale, string name)
        {
            var verts = new List<Vector3>(sides * 32);
            var norms = new List<Vector3>(sides * 32);
            var cols = new List<Color>(sides * 32);
            var tris = new List<int>(sides * 48);

            Vector2[] poly = BuildVoronoiPolygon2D(sides, seed, 0.95f, 1.05f);
            const float baseDepth = -0.24f;
            const float cornerSplit = 0.09f;

            var baseL = new Vector3[sides];
            var baseR = new Vector3[sides];
            var midBotL = new Vector3[sides];
            var midBotR = new Vector3[sides];
            var midTopL = new Vector3[sides];
            var midTopR = new Vector3[sides];

            Vector3 leanVec = new(leanX, 0f, leanZ);
            Vector3 apex = leanVec + Vector3.up;

            for (int i = 0; i < sides; i++)
            {
                int prev = (i - 1 + sides) % sides;
                int next = (i + 1) % sides;
                Vector2 p = poly[i];
                Vector2 cPrev = Vector2.Lerp(p, poly[prev], cornerSplit);
                Vector2 cNext = Vector2.Lerp(p, poly[next], cornerSplit);

                float ledgeJitter = (Hash(seed, 30 + i) - 0.5f) * 0.08f;
                float shY = shoulderHeight + ledgeJitter;
                Vector3 shLean = leanVec * (shY * 0.58f);

                baseL[i] = new Vector3(cPrev.x * 1.10f, baseDepth, cPrev.y * 1.10f);
                baseR[i] = new Vector3(cNext.x * 1.10f, baseDepth, cNext.y * 1.10f);

                // Mid-height beveled fracture shoulder (two close rings forming a sharp glowing crack bevel!)
                midBotL[i] = shLean + new Vector3(cPrev.x * shoulderScale, shY - 0.032f, cPrev.y * shoulderScale);
                midBotR[i] = shLean + new Vector3(cNext.x * shoulderScale, shY - 0.032f, cNext.y * shoulderScale);
                midTopL[i] = shLean + new Vector3(cPrev.x * (shoulderScale * 0.88f), shY + 0.025f, cPrev.y * (shoulderScale * 0.88f));
                midTopR[i] = shLean + new Vector3(cNext.x * (shoulderScale * 0.88f), shY + 0.025f, cNext.y * (shoulderScale * 0.88f));
            }

            Color cApex = new(0.85f, 1.0f, 0.96f, 0.0f);

            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                Vector2 mid2 = (poly[i] + poly[next]) * 0.5f;
                Vector3 sideOut = new Vector3(mid2.x, 0.16f, mid2.y).normalized;
                Vector3 cornerOut = new Vector3(poly[i].x, 0.14f, poly[i].y).normalized;

                float lowerTone = Mathf.Lerp(0.26f, 0.68f, Hash(seed, 60 + i));
                float upperTone = Mathf.Lerp(0.54f, 0.92f, Hash(seed, 80 + i));

                // Lower flat stone wall (base -> fractured shoulder)
                Color cLowBot = new(0f, 0.04f, lowerTone * 0.82f, 0.96f);
                Color cLowTop = new(0f, shoulderHeight, lowerTone, 0.25f);
                AddFlatQuad(verts, norms, cols, tris, baseR[i], baseL[next], midBotL[next], midBotR[i], sideOut, cLowBot, cLowBot, cLowTop, cLowTop);

                // Mid-height Voronoi fracture bevel ledge (crisp ivory highlight + hot ember fracture vein!)
                Color cLedgeBot = new(1.0f, shoulderHeight, 0.90f, 0.85f);
                Color cLedgeTop = new(1.0f, shoulderHeight + 0.04f, 0.94f, 0.45f);
                AddFlatQuad(verts, norms, cols, tris, midBotR[i], midBotL[next], midTopL[next], midTopR[i], (sideOut + Vector3.up * 0.6f).normalized, cLedgeBot, cLedgeBot, cLedgeTop, cLedgeTop);

                // Upper tapered facet -> apex
                Color cUpBase = new(0f, shoulderHeight + 0.06f, upperTone, 0.08f);
                Color cUpApex = new(0.28f, 1.0f, Mathf.Min(1f, upperTone + 0.14f), 0.0f);
                AddFlatTri(verts, norms, cols, tris, midTopR[i], midTopL[next], apex, sideOut, cUpBase, cUpBase, cUpApex);

                // Lower & upper vertical corner ridge bevel strips (crisp Geo Petra ridge lines all the way to the tip!)
                Color cRibBot = new(0.95f, 0.08f, 0.82f, 0.92f);
                Color cRibMid = new(1.0f, shoulderHeight, 0.94f, 0.72f);
                Color cRibUp = new(1.0f, shoulderHeight + 0.04f, 0.96f, 0.28f);
                AddFlatQuad(verts, norms, cols, tris, baseL[i], baseR[i], midBotR[i], midBotL[i], cornerOut, cRibBot, cRibBot, cRibMid, cRibMid);
                AddFlatQuad(verts, norms, cols, tris, midBotL[i], midBotR[i], midTopR[i], midTopL[i], cornerOut, cRibMid, cRibMid, cRibUp, cRibUp);
                AddFlatTri(verts, norms, cols, tris, midTopL[i], midTopR[i], apex, cornerOut, cRibUp, cRibUp, cApex);
            }

            return FinalizeMesh(name, verts, norms, cols, tris);
        }

        /// <summary>
        /// Builds a crisp faceted angular pebble/rock chunk (~60 tris) with bright beveled equatorial &amp; crown ridges.
        /// </summary>
        private static Mesh BuildBeveledPebble(int sides, int seed, string name)
        {
            var verts = new List<Vector3>(sides * 18);
            var norms = new List<Vector3>(sides * 18);
            var cols = new List<Color>(sides * 18);
            var tris = new List<int>(sides * 24);

            Vector2[] poly = BuildVoronoiPolygon2D(sides, seed, 1.0f, 0.92f);
            const float halfH = 0.36f;
            const float bevY = 0.24f;

            var topRing = new Vector3[sides];
            var midUpRing = new Vector3[sides];
            var midDnRing = new Vector3[sides];
            var botRing = new Vector3[sides];

            Vector3 topCenter = new(0f, halfH + 0.06f, 0f);
            Vector3 botCenter = new(0f, -halfH - 0.04f, 0f);

            for (int i = 0; i < sides; i++)
            {
                float yOff = (Hash(seed, 20 + i) - 0.5f) * 0.09f;
                Vector2 p = poly[i];
                topRing[i] = new Vector3(p.x * 0.62f, halfH + yOff * 0.5f, p.y * 0.62f);
                midUpRing[i] = new Vector3(p.x * 0.96f, bevY + yOff, p.y * 0.96f);
                midDnRing[i] = new Vector3(p.x * 0.92f, -bevY + yOff * 0.6f, p.y * 0.92f);
                botRing[i] = new Vector3(p.x * 0.56f, -halfH + yOff * 0.4f, p.y * 0.56f);
            }

            Color cTop = new(0f, 0.96f, 0.85f, 0f);
            Color cBot = new(0f, 0.18f, 0.42f, 0.25f);
            Color cBev = new(1.0f, 0.82f, 0.94f, 0.10f);

            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                Vector2 mid2 = (poly[i] + poly[next]) * 0.5f;
                Vector3 sideOut = new Vector3(mid2.x, 0f, mid2.y).normalized;
                float tone = Mathf.Lerp(0.35f, 0.82f, Hash(seed, 50 + i));
                Color cWall = new(0f, 0.55f, tone, 0.12f);

                // Top flat facet
                AddFlatTri(verts, norms, cols, tris, topCenter, topRing[next], topRing[i], Vector3.up, cTop, cTop, cTop);
                // Top bevel chamfer ridge
                AddFlatQuad(verts, norms, cols, tris, midUpRing[i], midUpRing[next], topRing[next], topRing[i], (sideOut + Vector3.up).normalized, cBev, cBev, cBev, cBev);
                // Flat side facet
                AddFlatQuad(verts, norms, cols, tris, midDnRing[i], midDnRing[next], midUpRing[next], midUpRing[i], sideOut, cWall, cWall, cWall, cWall);
                // Bottom bevel & cap
                AddFlatQuad(verts, norms, cols, tris, botRing[i], botRing[next], midDnRing[next], midDnRing[i], (sideOut + Vector3.down).normalized, cBev, cBev, cBev, cBev);
                AddFlatTri(verts, norms, cols, tris, botCenter, botRing[i], botRing[next], Vector3.down, cBot, cBot, cBot);
            }

            return FinalizeMesh(name, verts, norms, cols, tris);
        }

        private static void AddFlatTri(
            List<Vector3> verts, List<Vector3> norms, List<Color> cols, List<int> tris,
            Vector3 a, Vector3 b, Vector3 c, Vector3 outwardHint,
            Color ca, Color cb, Color cc)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-10f) return;
            if (Vector3.Dot(n, outwardHint) < 0f)
            {
                (b, c) = (c, b);
                (cb, cc) = (cc, cb);
                n = -n;
            }
            n.Normalize();

            int start = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c);
            norms.Add(n); norms.Add(n); norms.Add(n);
            cols.Add(ca); cols.Add(cb); cols.Add(cc);
            tris.Add(start); tris.Add(start + 1); tris.Add(start + 2);
        }

        private static void AddFlatQuad(
            List<Vector3> verts, List<Vector3> norms, List<Color> cols, List<int> tris,
            Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outwardHint,
            Color ca, Color cb, Color cc, Color cd)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-10f) n = Vector3.Cross(c - a, d - a);
            if (n.sqrMagnitude < 1e-10f) return;
            if (Vector3.Dot(n, outwardHint) < 0f)
            {
                (a, d) = (d, a);
                (b, c) = (c, b);
                (ca, cd) = (cd, ca);
                (cb, cc) = (cc, cb);
                n = -n;
            }
            n.Normalize();

            int start = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            norms.Add(n); norms.Add(n); norms.Add(n); norms.Add(n);
            cols.Add(ca); cols.Add(cb); cols.Add(cc); cols.Add(cd);
            tris.Add(start); tris.Add(start + 1); tris.Add(start + 2);
            tris.Add(start); tris.Add(start + 2); tris.Add(start + 3);
        }

        private static Mesh FinalizeMesh(
            string name, List<Vector3> verts, List<Vector3> norms, List<Color> cols, List<int> tris)
        {
            Mesh mesh = new() { name = name };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0, calculateBounds: true);
            mesh.UploadMeshData(false);
            return mesh;
        }

        private static Mesh BuildGroundQuadMesh()
        {
            Mesh m = new() { name = "GeoEarthCrack_GroundQuad" };
            m.SetVertices(new[]
            {
                new Vector3(-1f, 0f, -1f),
                new Vector3(-1f, 0f,  1f),
                new Vector3( 1f, 0f,  1f),
                new Vector3( 1f, 0f, -1f),
            });
            m.SetNormals(new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
            m.SetUVs(0, new[]
            {
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(1f, 0f),
            });
            m.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0, true);
            m.UploadMeshData(false);
            return m;
        }

        private static Mesh BuildBillboardQuadMesh()
        {
            Mesh m = new() { name = "GeoEarthAscend_DustQuad" };
            m.SetVertices(new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(-0.5f,  0.5f, 0f),
                new Vector3( 0.5f,  0.5f, 0f),
                new Vector3( 0.5f, -0.5f, 0f),
            });
            m.SetNormals(new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back });
            m.SetUVs(0, new[]
            {
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(1f, 0f),
            });
            m.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0, true);
            m.UploadMeshData(false);
            return m;
        }
    }
}
