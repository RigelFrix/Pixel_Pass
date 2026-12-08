using System;
using UnityEngine;

namespace Niko.Locomotion
{
    public struct ClimbLedgeHit
    {
        public float LipX;
        public float LipZ;
        public float TopX;
        public float TopZ;
        public float TopY;
        public float BaseY;
        public float Dy;
        public float Height;
        public Vector3 WallIn;
        public Vector3 WallOut;
        public float WallYaw;
        public float Dist;
    }

    /// <summary>
    /// Procedural climbable surface & ledge lip detector ported 1:1 from RigelFrix.github.io
    /// (loco/climb-surface.js). Uses pos.y-relative edge detection, 8-ray tanh radial normal
    /// gradient, lateral tangent refinement, flat landing check, and hanging body clearance.
    /// Zero runtime hand IK: provides exact lip geometry for authored climb/hang/vault clips.
    /// </summary>
    public sealed class ClimbSurfaceProbe
    {
        private readonly Func<float, float, float, float> sampleHeightAt;
        private readonly float topLandingInset;
        private readonly float wallStandOff;

        public ClimbSurfaceProbe(
            Func<float, float, float, float> sampleSurfaceHeightAt,
            float landingInset = 0.4527f,
            float standOff = 0.40f)
        {
            sampleHeightAt = sampleSurfaceHeightAt;
            topLandingInset = Mathf.Max(0.25f, landingInset);
            wallStandOff = Mathf.Max(0.20f, standOff);
        }

        private struct EdgeSample
        {
            public bool Found;
            public float LipX;
            public float LipZ;
            public float LowY;
            public float TopY;
        }

        private EdgeSample FindEdgePoint(
            float startX,
            float startZ,
            float refY,
            float dx,
            float dz,
            float minDy,
            float maxDist)
        {
            float foundD = -1f;
            for (float d = 0.16f; d <= maxDist + 1e-4f; d += 0.16f)
            {
                float px = startX + dx * d;
                float pz = startZ + dz * d;
                float h = sampleHeightAt(px, pz, refY);
                if (h - refY >= minDy && h < refY + 14f)
                {
                    foundD = d;
                    break;
                }
            }

            if (foundD < 0f) return default;

            float lo = Mathf.Max(0.01f, foundD - 0.18f);
            float hi = foundD;
            for (int i = 0; i < 6; i++)
            {
                float mid = (lo + hi) * 0.5f;
                float px = startX + dx * mid;
                float pz = startZ + dz * mid;
                float h = sampleHeightAt(px, pz, refY);
                if (h - refY >= minDy) hi = mid;
                else lo = mid;
            }

            float lipX = startX + dx * hi;
            float lipZ = startZ + dz * hi;
            float lowY = sampleHeightAt(lipX - dx * 0.28f, lipZ - dz * 0.28f, refY);
            float topY = sampleHeightAt(lipX + dx * 0.16f, lipZ + dz * 0.16f, refY);
            if (topY - lowY < 0.48f) return default;

            return new EdgeSample
            {
                Found = true,
                LipX = lipX,
                LipZ = lipZ,
                LowY = lowY,
                TopY = topY,
            };
        }

        /// <summary>
        /// Scans forward from <paramref name="pos"/> along <paramref name="probeDir"/> for a steep
        /// vertical ledge lip with valid flat landing top and hanging body clearance.
        /// Matches climb-surface.js probeLedge (comparing height relative to pos.y).
        /// </summary>
        public bool ProbeLedge(
            Vector3 pos,
            Vector3 probeDir,
            out ClimbLedgeHit hit,
            float maxDist = 1.45f,
            float minStepH = 0.42f,
            bool checkClearance = true)
        {
            hit = default;
            if (sampleHeightAt == null) return false;

            float plen = Mathf.Sqrt(probeDir.x * probeDir.x + probeDir.z * probeDir.z);
            if (plen < 1e-4f) return false;
            float dx = probeDir.x / plen;
            float dz = probeDir.z / plen;

            EdgeSample edge = FindEdgePoint(pos.x, pos.z, pos.y, dx, dz, minStepH, maxDist);
            if (!edge.Found) return false;

            float lipX = edge.LipX;
            float lipZ = edge.LipZ;
            float lowY = edge.LowY;
            float topY = edge.TopY;

            // 1. 8-ray radial height gradient (exact climb-surface.js tanh weighting)
            float midY = (lowY + topY) * 0.5f;
            float gx = 0f;
            float gz = 0f;
            const float rad = 0.28f;
            for (int i = 0; i < 8; i++)
            {
                float ang = (i / 8f) * Mathf.PI * 2f;
                float ca = Mathf.Cos(ang);
                float sa = Mathf.Sin(ang);
                float sh = sampleHeightAt(lipX + ca * rad, lipZ + sa * rad, pos.y);
                float w = (float)Math.Tanh((sh - midY) * 2.5);
                gx += ca * w;
                gz += sa * w;
            }

            Vector3 wallIn;
            float glen = Mathf.Sqrt(gx * gx + gz * gz);
            if (glen > 0.25f) wallIn = new Vector3(gx / glen, 0f, gz / glen);
            else wallIn = new Vector3(dx, 0f, dz);
            if (wallIn.x * dx + wallIn.z * dz < 0f) wallIn = -wallIn;

            // 2. Lateral lip-edge tangent refinement (Unity LH right = (wallIn.z, 0, -wallIn.x))
            float tx = wallIn.z;
            float tz = -wallIn.x;
            EdgeSample eL = FindEdgePoint(
                lipX - wallIn.x * 0.42f - tx * 0.22f,
                lipZ - wallIn.z * 0.42f - tz * 0.22f,
                lowY,
                wallIn.x,
                wallIn.z,
                0.45f,
                0.95f);
            EdgeSample eR = FindEdgePoint(
                lipX - wallIn.x * 0.42f + tx * 0.22f,
                lipZ - wallIn.z * 0.42f + tz * 0.22f,
                lowY,
                wallIn.x,
                wallIn.z,
                0.45f,
                0.95f);
            if (eL.Found && eR.Found &&
                Mathf.Abs(eL.TopY - topY) <= 0.30f &&
                Mathf.Abs(eR.TopY - topY) <= 0.30f)
            {
                float ex = eR.LipX - eL.LipX;
                float ez = eR.LipZ - eL.LipZ;
                float elen = Mathf.Sqrt(ex * ex + ez * ez);
                if (elen > 0.15f)
                {
                    wallIn = new Vector3(-ez / elen, 0f, ex / elen);
                    if (wallIn.x * dx + wallIn.z * dz < 0f) wallIn = -wallIn;
                }
            }

            // 3. Flat landing deck check at topLandingInset inside lip
            float topX = lipX + wallIn.x * topLandingInset;
            float topZ = lipZ + wallIn.z * topLandingInset;
            float topCheckY = sampleHeightAt(topX, topZ, Mathf.Max(pos.y, topY));
            if (Mathf.Abs(topCheckY - topY) > 0.35f)
            {
                return false;
            }

            Vector3 wallOut = -wallIn;

            // 4. 3-point hanging body clearance outside the wall lip
            if (checkClearance)
            {
                float hangX = lipX + wallOut.x * wallStandOff;
                float hangZ = lipZ + wallOut.z * wallStandOff;
                float rTanX = wallIn.z;
                float rTanZ = -wallIn.x;
                float clearCeil = Mathf.Max(lowY, pos.y) + 0.55f;

                float c0 = sampleHeightAt(hangX, hangZ, pos.y);
                float cL = sampleHeightAt(hangX - rTanX * 0.24f, hangZ - rTanZ * 0.24f, pos.y);
                float cR = sampleHeightAt(hangX + rTanX * 0.24f, hangZ + rTanZ * 0.24f, pos.y);
                if (c0 > clearCeil || cL > clearCeil || cR > clearCeil)
                {
                    return false;
                }
            }

            float dist = Mathf.Sqrt((lipX - pos.x) * (lipX - pos.x) + (lipZ - pos.z) * (lipZ - pos.z));
            hit = new ClimbLedgeHit
            {
                LipX = lipX,
                LipZ = lipZ,
                TopX = topX,
                TopZ = topZ,
                TopY = topCheckY,
                BaseY = lowY,
                Dy = topCheckY - pos.y,
                Height = topCheckY - lowY,
                WallIn = wallIn,
                WallOut = wallOut,
                WallYaw = Mathf.Atan2(wallIn.x, wallIn.z),
                Dist = dist,
            };
            return true;
        }

        /// <summary>
        /// Look-ahead ledge scan for pre-grab awareness & Head Aim before contact (climb-surface.js).
        /// </summary>
        public bool ScanApproachLedge(Vector3 pos, Vector3 moveDir, float maxDist, float minStepH, out ClimbLedgeHit hit)
        {
            hit = default;
            Vector3 scanDir = new Vector3(moveDir.x, 0f, moveDir.z);
            if (scanDir.sqrMagnitude < 1e-4f) return false;
            scanDir.Normalize();

            if (!ProbeLedge(pos, scanDir, out ClimbLedgeHit found, maxDist: maxDist, minStepH: minStepH, checkClearance: true))
            {
                return false;
            }

            if (found.Dy < minStepH || found.Dy > 6.5f) return false;
            if (Vector3.Dot(scanDir, found.WallIn) < 0.35f) return false;

            hit = found;
            return true;
        }

        /// <summary>
        /// Unity LH horizontal right vector perpendicular to <paramref name="wallIn"/>:
        /// Cross(Up, wallIn) = (wallIn.z, 0, -wallIn.x).
        /// </summary>
        public static Vector3 WallRight(Vector3 wallIn)
        {
            Vector3 r = new Vector3(wallIn.z, 0f, -wallIn.x);
            return r.sqrMagnitude > 1e-6f ? r.normalized : Vector3.right;
        }

        /// <summary>
        /// Ballistic apex-clearance guard: returns true when a rising jump will naturally clear
        /// <paramref name="topY"/> + 0.06m so mid-jump trajectories are never snatched prematurely.
        /// </summary>
        public static bool WouldJumpApexClearTop(float currentY, float velY, float fallGravity, float topY)
        {
            if (velY <= 0.25f) return false;
            float g = fallGravity > 1f ? fallGravity : 28f;
            float predictedApexY = currentY + (velY * velY) / (2f * g);
            return predictedApexY >= topY + 0.06f;
        }

        /// <summary>
        /// Physical airborne reach check along <see cref="ClimbLedgeHit.WallIn"/> so characters
        /// do not snap across wide midair gaps before reaching the surface.
        /// </summary>
        public static bool IsWithinAirborneReach(Vector3 pos, in ClimbLedgeHit hit, float maxReach)
        {
            float lipDist = (hit.LipX - pos.x) * hit.WallIn.x + (hit.LipZ - pos.z) * hit.WallIn.z;
            return lipDist <= maxReach;
        }
    }
}
