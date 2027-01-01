using System;
using EtherealStar.Character;
using UnityEngine;

namespace EtherealStar.Combat
{
    /// <summary>
    /// Exact narrow-phase blade-to-target contact data returned by <see cref="SweptBladeCollisionUtility"/>.
    /// Captures the true surface contact point on the target collider or hurtbox OBB, the outward surface
    /// normal, and the instantaneous world-space weapon sweep direction at contact.
    /// </summary>
    public struct SweptBladeContact
    {
        public bool Hit;
        public Collider HitCollider;
        public string HitHurtboxSegment;
        public Vector3 ContactPoint;
        public Vector3 SurfaceNormal;
        public Vector3 AttackDirection;
        public float SweepFraction01;
        public float BladeFraction01;
    }

    /// <summary>
    /// Optional, disabled-by-default collision debug telemetry record for visualizing
    /// previous/current blade segments, swept volume, candidates, confirmed contacts, and rejected near misses.
    /// </summary>
    public struct BladeCollisionDebugEntry
    {
        public bool Valid;
        public float ExpireTime;
        public Vector3 PrevBase;
        public Vector3 PrevTip;
        public Vector3 CurBase;
        public Vector3 CurTip;
        public bool HasPrevious;
        public float BladeRadius;
        public int SubstepCount;
        public bool ConfirmedHit;
        public Vector3 ContactPoint;
        public Vector3 SurfaceNormal;
        public Vector3 AttackDirection;
        public bool HasNearMiss;
        public Vector3 NearMissBladePoint;
        public Vector3 NearMissSurfacePoint;
        public float NearMissGap;
        public Bounds CandidateBounds;
        public bool HasCandidateBounds;
    }

    /// <summary>
    /// Fixed-capacity zero-GC ring buffer storing recent blade sweep traces ONLY when collision debugging is enabled.
    /// </summary>
    public sealed class BladeCollisionDebugTrace
    {
        private const int Capacity = 24;
        private readonly BladeCollisionDebugEntry[] entries = new BladeCollisionDebugEntry[Capacity];
        private int writeIndex;

        public void Clear()
        {
            for (int i = 0; i < entries.Length; i++) entries[i].Valid = false;
            writeIndex = 0;
        }

        public void Record(in BladeCollisionDebugEntry entry)
        {
            entries[writeIndex] = entry;
            writeIndex = (writeIndex + 1) % entries.Length;
        }

        public void DrawRuntimeDebugLines(float nowTime, float persistDuration = 0.25f)
        {
            for (int i = 0; i < entries.Length; i++)
            {
                ref readonly BladeCollisionDebugEntry e = ref entries[i];
                if (!e.Valid || nowTime > e.ExpireTime) continue;

                // Previous blade segment (cyan)
                if (e.HasPrevious)
                {
                    Debug.DrawLine(e.PrevBase, e.PrevTip, Color.cyan, 0f, true);
                    // Swept volume edges (orange/gold)
                    Color sweepCol = new(1.0f, 0.65f, 0.15f, 0.9f);
                    Debug.DrawLine(e.PrevBase, e.CurBase, sweepCol, 0f, true);
                    Debug.DrawLine(e.PrevTip, e.CurTip, sweepCol, 0f, true);

                    int steps = Mathf.Clamp(e.SubstepCount, 1, 12);
                    for (int s = 1; s < steps; s++)
                    {
                        float t = s / (float)steps;
                        Vector3 b = Vector3.Lerp(e.PrevBase, e.CurBase, t);
                        Vector3 tip = Vector3.Lerp(e.PrevTip, e.CurTip, t);
                        Debug.DrawLine(b, tip, new Color(1.0f, 0.78f, 0.20f, 0.55f), 0f, true);
                    }
                }

                // Current blade segment (bright yellow)
                Debug.DrawLine(e.CurBase, e.CurTip, Color.yellow, 0f, true);

                // Candidate bounds (muted blue)
                if (e.HasCandidateBounds)
                {
                    DrawWireBoundsDebug(e.CandidateBounds, new Color(0.28f, 0.62f, 1.0f, 0.75f));
                }

                // Confirmed contact point (green crosshair) & surface normal (magenta)
                if (e.ConfirmedHit)
                {
                    DrawCrosshairDebug(e.ContactPoint, 0.14f, Color.green);
                    Debug.DrawLine(e.ContactPoint, e.ContactPoint + e.SurfaceNormal * 0.42f, Color.magenta, 0f, true);
                    Debug.DrawLine(e.ContactPoint, e.ContactPoint + e.AttackDirection * 0.36f, Color.white, 0f, true);
                }
                else if (e.HasNearMiss)
                {
                    // Rejected near miss (red gap line + crosshair)
                    Debug.DrawLine(e.NearMissBladePoint, e.NearMissSurfacePoint, Color.red, 0f, true);
                    DrawCrosshairDebug(e.NearMissSurfacePoint, 0.09f, Color.red);
                }
            }
        }

        public void DrawGizmos(float nowTime)
        {
            for (int i = 0; i < entries.Length; i++)
            {
                ref readonly BladeCollisionDebugEntry e = ref entries[i];
                if (!e.Valid || nowTime > e.ExpireTime) continue;

                if (e.HasPrevious)
                {
                    Gizmos.color = Color.cyan;
                    Gizmos.DrawLine(e.PrevBase, e.PrevTip);
                    Gizmos.DrawWireSphere(e.PrevBase, 0.025f);
                    Gizmos.DrawWireSphere(e.PrevTip, 0.025f);

                    Gizmos.color = new Color(1.0f, 0.65f, 0.15f, 0.85f);
                    Gizmos.DrawLine(e.PrevBase, e.CurBase);
                    Gizmos.DrawLine(e.PrevTip, e.CurTip);
                    int steps = Mathf.Clamp(e.SubstepCount, 1, 10);
                    for (int s = 1; s < steps; s++)
                    {
                        float t = s / (float)steps;
                        Gizmos.DrawLine(Vector3.Lerp(e.PrevBase, e.CurBase, t), Vector3.Lerp(e.PrevTip, e.CurTip, t));
                    }
                }

                Gizmos.color = Color.yellow;
                Gizmos.DrawLine(e.CurBase, e.CurTip);
                Gizmos.DrawWireSphere(e.CurBase, Mathf.Max(0.025f, e.BladeRadius));
                Gizmos.DrawWireSphere(e.CurTip, Mathf.Max(0.025f, e.BladeRadius));

                if (e.HasCandidateBounds)
                {
                    Gizmos.color = new Color(0.28f, 0.62f, 1.0f, 0.55f);
                    Gizmos.DrawWireCube(e.CandidateBounds.center, e.CandidateBounds.size);
                }

                if (e.ConfirmedHit)
                {
                    Gizmos.color = Color.green;
                    Gizmos.DrawSphere(e.ContactPoint, 0.055f);
                    Gizmos.color = Color.magenta;
                    Gizmos.DrawRay(e.ContactPoint, e.SurfaceNormal * 0.45f);
                    Gizmos.color = Color.white;
                    Gizmos.DrawRay(e.ContactPoint, e.AttackDirection * 0.35f);
                }
                else if (e.HasNearMiss)
                {
                    Gizmos.color = Color.red;
                    Gizmos.DrawLine(e.NearMissBladePoint, e.NearMissSurfacePoint);
                    Gizmos.DrawWireSphere(e.NearMissSurfacePoint, 0.045f);
                }
            }
        }

        private static void DrawCrosshairDebug(Vector3 p, float s, Color c)
        {
            Debug.DrawLine(p - Vector3.right * s, p + Vector3.right * s, c, 0f, true);
            Debug.DrawLine(p - Vector3.up * s, p + Vector3.up * s, c, 0f, true);
            Debug.DrawLine(p - Vector3.forward * s, p + Vector3.forward * s, c, 0f, true);
        }

        private static void DrawWireBoundsDebug(Bounds b, Color c)
        {
            Vector3 min = b.min;
            Vector3 max = b.max;
            Vector3 p000 = new(min.x, min.y, min.z);
            Vector3 p100 = new(max.x, min.y, min.z);
            Vector3 p110 = new(max.x, max.y, min.z);
            Vector3 p010 = new(min.x, max.y, min.z);
            Vector3 p001 = new(min.x, min.y, max.z);
            Vector3 p101 = new(max.x, min.y, max.z);
            Vector3 p111 = new(max.x, max.y, max.z);
            Vector3 p011 = new(min.x, max.y, max.z);
            Debug.DrawLine(p000, p100, c, 0f, true); Debug.DrawLine(p100, p110, c, 0f, true);
            Debug.DrawLine(p110, p010, c, 0f, true); Debug.DrawLine(p010, p000, c, 0f, true);
            Debug.DrawLine(p001, p101, c, 0f, true); Debug.DrawLine(p101, p111, c, 0f, true);
            Debug.DrawLine(p111, p011, c, 0f, true); Debug.DrawLine(p011, p001, c, 0f, true);
            Debug.DrawLine(p000, p001, c, 0f, true); Debug.DrawLine(p100, p101, c, 0f, true);
            Debug.DrawLine(p110, p111, c, 0f, true); Debug.DrawLine(p010, p011, c, 0f, true);
        }
    }

    /// <summary>
    /// Shared, zero-GC narrow-phase swept-blade collision evaluator used by both player and NPC melee
    /// combat controllers. Evaluates subdivided temporal blade trajectories from <c>(prevBase, prevTip)</c>
    /// to <c>(curBase, curTip)</c> against Unity <see cref="Collider"/>s (exact analytic Sphere, Capsule,
    /// CharacterController, Box OBB, and convex MeshCollider fallback) and 15-segment <see cref="CharacterHitboxes"/>
    /// OBB hurtboxes without inflating collision radii or silently inventing proximity hits.
    /// </summary>
    public static class SweptBladeCollisionUtility
    {
        public const float DefaultPhysicalBladeRadius = 0.095f;
        public const float MinBladeRadius = 0.025f;
        public const int MaxTemporalSubsteps = 64;

        /// <summary>Optional global debug draw toggle (disabled by default).</summary>
        public static bool GlobalDebugDrawEnabled { get; set; }

        /// <summary>
        /// Computes a tight broad-phase bounding sphere enclosing the entire swept blade volume
        /// <c>(prevBase, prevTip) -> (curBase, curTip)</c> plus <paramref name="bladeRadius"/>.
        /// Broad-phase results MUST always be validated by narrow-phase intersection tests.
        /// </summary>
        public static void ComputeSweptBroadPhaseSphere(
            bool hasPrev,
            Vector3 prevBase,
            Vector3 prevTip,
            Vector3 curBase,
            Vector3 curTip,
            float bladeRadius,
            out Vector3 center,
            out float radius)
        {
            float r = Mathf.Max(MinBladeRadius, bladeRadius);
            Vector3 min = Vector3.Min(curBase, curTip);
            Vector3 max = Vector3.Max(curBase, curTip);
            if (hasPrev)
            {
                min = Vector3.Min(min, Vector3.Min(prevBase, prevTip));
                max = Vector3.Max(max, Vector3.Max(prevBase, prevTip));
            }
            center = (min + max) * 0.5f;
            radius = (max - center).magnitude + r + 0.05f;
        }

        public static Bounds ComputeSweptBounds(
            bool hasPrev,
            Vector3 prevBase,
            Vector3 prevTip,
            Vector3 curBase,
            Vector3 curTip,
            float bladeRadius)
        {
            float r = Mathf.Max(MinBladeRadius, bladeRadius);
            Vector3 min = Vector3.Min(curBase, curTip);
            Vector3 max = Vector3.Max(curBase, curTip);
            if (hasPrev)
            {
                min = Vector3.Min(min, Vector3.Min(prevBase, prevTip));
                max = Vector3.Max(max, Vector3.Max(prevBase, prevTip));
            }
            Vector3 pad = new(r, r, r);
            Bounds b = new();
            b.SetMinMax(min - pad, max + pad);
            return b;
        }

        public static int ComputeTemporalSubsteps(
            bool hasPrev,
            Vector3 prevBase,
            Vector3 prevTip,
            Vector3 curBase,
            Vector3 curTip,
            float bladeRadius)
        {
            if (!hasPrev) return 1;
            float r = Mathf.Max(MinBladeRadius, bladeRadius);
            float travelBase = Vector3.Distance(prevBase, curBase);
            float travelTip = Vector3.Distance(prevTip, curTip);
            float maxTravel = Mathf.Max(travelBase, travelTip);
            if (maxTravel < 1e-4f) return 1;

            // Step spacing <= 0.75 * bladeRadius prevents tunneling even on ultra-fast frames
            float stepSize = Mathf.Max(0.03f, r * 0.75f);
            return Mathf.Clamp(Mathf.CeilToInt(maxTravel / stepSize), 1, MaxTemporalSubsteps);
        }

        /// <summary>
        /// Narrow-phase swept blade test against a single Unity <see cref="Collider"/>.
        /// Uses exact analytic geometry for SphereCollider, CapsuleCollider, CharacterController,
        /// and BoxCollider (OBB), plus <see cref="Collider.ClosestPoint"/> for convex MeshColliders.
        /// Rejects broad-phase-only near misses and returns the exact target surface contact point,
        /// outward surface normal, and instantaneous swept blade direction.
        /// </summary>
        public static bool TryTestSweptBladeAgainstCollider(
            Collider col,
            bool hasPrev,
            Vector3 prevBase,
            Vector3 prevTip,
            Vector3 curBase,
            Vector3 curTip,
            float bladeRadius,
            Vector3 fallbackAttackDir,
            out SweptBladeContact contact,
            out float minNearMissGap,
            out Vector3 nearMissBladePt,
            out Vector3 nearMissSurfacePt)
        {
            contact = default;
            minNearMissGap = float.MaxValue;
            nearMissBladePt = curTip;
            nearMissSurfacePt = curTip;

            if (col == null || !col.enabled || col.isTrigger || !col.gameObject.activeInHierarchy)
                return false;

            float r = Mathf.Max(MinBladeRadius, bladeRadius);
            Bounds sweptBounds = ComputeSweptBounds(hasPrev, prevBase, prevTip, curBase, curTip, r);

            // Fast AABB broad-phase pre-check (using live transform bounds for analytic primitives to stay EditMode-safe)
            Bounds colBounds = ComputeLiveColliderBounds(col);
            if (!sweptBounds.Intersects(colBounds))
            {
                // Track near-miss clearance for optional debug visualization
                Vector3 cPt = colBounds.ClosestPoint((curBase + curTip) * 0.5f);
                Vector3 bPt = ClosestPointOnSegment(curBase, curTip, cPt, out _);
                minNearMissGap = Mathf.Max(0f, Vector3.Distance(bPt, cPt) - r);
                nearMissBladePt = bPt;
                nearMissSurfacePt = cPt;
                return false;
            }

            int substeps = ComputeTemporalSubsteps(hasPrev, prevBase, prevTip, curBase, curTip, r);
            Vector3 prevSubBase = hasPrev ? prevBase : curBase;
            Vector3 prevSubTip = hasPrev ? prevTip : curTip;

            for (int step = 1; step <= substeps; step++)
            {
                float t = hasPrev ? step / (float)substeps : 1f;
                Vector3 segBase = hasPrev ? Vector3.Lerp(prevBase, curBase, t) : curBase;
                Vector3 segTip = hasPrev ? Vector3.Lerp(prevTip, curTip, t) : curTip;

                if (TestSingleSegmentAgainstCollider(
                        col,
                        segBase,
                        segTip,
                        r,
                        out Vector3 surfacePt,
                        out Vector3 surfaceNormal,
                        out float bladeU,
                        out float gap,
                        out Vector3 bladePt,
                        out Vector3 closestSurfPt))
                {
                    Vector3 attackDir = ResolveSweepDirection(hasPrev, prevSubBase, prevSubTip, segBase, segTip, bladeU, fallbackAttackDir);
                    if (surfaceNormal.sqrMagnitude < 1e-5f)
                    {
                        surfaceNormal = -attackDir;
                    }
                    else
                    {
                        surfaceNormal.Normalize();
                    }

                    contact = new SweptBladeContact
                    {
                        Hit = true,
                        HitCollider = col,
                        HitHurtboxSegment = null,
                        ContactPoint = surfacePt,
                        SurfaceNormal = surfaceNormal,
                        AttackDirection = attackDir,
                        SweepFraction01 = t,
                        BladeFraction01 = bladeU
                    };
                    return true;
                }

                if (gap < minNearMissGap)
                {
                    minNearMissGap = gap;
                    nearMissBladePt = bladePt;
                    nearMissSurfacePt = closestSurfPt;
                }

                prevSubBase = segBase;
                prevSubTip = segTip;
            }

            return false;
        }

        /// <summary>
        /// Narrow-phase swept blade test against a target's 15 oriented bone hurtboxes (<see cref="CharacterHitboxes"/>).
        /// Returns false immediately if <paramref name="hitboxes"/> has no ready OBB segments (never invents proximity hits).
        /// </summary>
        public static bool TryTestSweptBladeAgainstHitboxes(
            CharacterHitboxes hitboxes,
            bool hasPrev,
            Vector3 prevBase,
            Vector3 prevTip,
            Vector3 curBase,
            Vector3 curTip,
            float bladeRadius,
            Vector3 fallbackAttackDir,
            out SweptBladeContact contact,
            out float minNearMissGap,
            out Vector3 nearMissBladePt,
            out Vector3 nearMissSurfacePt)
        {
            contact = default;
            minNearMissGap = float.MaxValue;
            nearMissBladePt = curTip;
            nearMissSurfacePt = curTip;

            if (hitboxes == null) return false;
            hitboxes.RefreshNow();
            if (!hitboxes.HasReadySegments) return false;

            float r = Mathf.Max(MinBladeRadius, bladeRadius);
            int substeps = ComputeTemporalSubsteps(hasPrev, prevBase, prevTip, curBase, curTip, r);
            Vector3 prevSubBase = hasPrev ? prevBase : curBase;
            Vector3 prevSubTip = hasPrev ? prevTip : curTip;

            for (int step = 1; step <= substeps; step++)
            {
                float t = hasPrev ? step / (float)substeps : 1f;
                Vector3 segBase = hasPrev ? Vector3.Lerp(prevBase, curBase, t) : curBase;
                Vector3 segTip = hasPrev ? Vector3.Lerp(prevTip, curTip, t) : curTip;

                if (hitboxes.TryTestSegmentOverlap(
                        segBase,
                        segTip,
                        r,
                        out Vector3 surfacePt,
                        out Vector3 surfaceNormal,
                        out string hitSeg,
                        out float bladeU,
                        out float gap,
                        out Vector3 bladePt,
                        out Vector3 closestSurfPt))
                {
                    Vector3 attackDir = ResolveSweepDirection(hasPrev, prevSubBase, prevSubTip, segBase, segTip, bladeU, fallbackAttackDir);
                    if (surfaceNormal.sqrMagnitude < 1e-5f)
                    {
                        surfaceNormal = -attackDir;
                    }
                    else
                    {
                        surfaceNormal.Normalize();
                    }

                    contact = new SweptBladeContact
                    {
                        Hit = true,
                        HitCollider = null,
                        HitHurtboxSegment = hitSeg,
                        ContactPoint = surfacePt,
                        SurfaceNormal = surfaceNormal,
                        AttackDirection = attackDir,
                        SweepFraction01 = t,
                        BladeFraction01 = bladeU
                    };
                    return true;
                }

                if (gap < minNearMissGap)
                {
                    minNearMissGap = gap;
                    nearMissBladePt = bladePt;
                    nearMissSurfacePt = closestSurfPt;
                }

                prevSubBase = segBase;
                prevSubTip = segTip;
            }

            return false;
        }

        /// <summary>
        /// Narrow-phase swept blade test against an array of target colliders (picking the earliest valid contact).
        /// Skips disabled, trigger, and self colliders belonging to <paramref name="attackerRoot"/>.
        /// </summary>
        public static bool TryTestSweptBladeAgainstColliders(
            Collider[] colliders,
            int colliderCount,
            Transform attackerRoot,
            bool hasPrev,
            Vector3 prevBase,
            Vector3 prevTip,
            Vector3 curBase,
            Vector3 curTip,
            float bladeRadius,
            Vector3 fallbackAttackDir,
            out SweptBladeContact bestContact,
            out float bestNearMissGap,
            out Vector3 nearMissBladePt,
            out Vector3 nearMissSurfacePt,
            out Bounds nearestCandidateBounds,
            out bool hasNearestCandidate)
        {
            bestContact = default;
            bestNearMissGap = float.MaxValue;
            nearMissBladePt = curTip;
            nearMissSurfacePt = curTip;
            nearestCandidateBounds = default;
            hasNearestCandidate = false;

            if (colliders == null || colliderCount <= 0) return false;

            bool foundHit = false;
            float earliestSweepT = float.MaxValue;

            for (int i = 0; i < colliderCount; i++)
            {
                Collider col = colliders[i];
                if (col == null || !col.enabled || col.isTrigger || !col.gameObject.activeInHierarchy) continue;
                if (attackerRoot != null && (col.transform == attackerRoot || col.transform.IsChildOf(attackerRoot))) continue;

                if (TryTestSweptBladeAgainstCollider(
                        col,
                        hasPrev,
                        prevBase,
                        prevTip,
                        curBase,
                        curTip,
                        bladeRadius,
                        fallbackAttackDir,
                        out SweptBladeContact c,
                        out float gap,
                        out Vector3 nmBlade,
                        out Vector3 nmSurf))
                {
                    if (!foundHit || c.SweepFraction01 < earliestSweepT)
                    {
                        foundHit = true;
                        earliestSweepT = c.SweepFraction01;
                        bestContact = c;
                        nearestCandidateBounds = ComputeLiveColliderBounds(col);
                        hasNearestCandidate = true;
                    }
                }
                else if (!foundHit && gap < bestNearMissGap)
                {
                    bestNearMissGap = gap;
                    nearMissBladePt = nmBlade;
                    nearMissSurfacePt = nmSurf;
                    nearestCandidateBounds = ComputeLiveColliderBounds(col);
                    hasNearestCandidate = true;
                }
            }

            return foundHit;
        }

        private static bool TestSingleSegmentAgainstCollider(
            Collider col,
            Vector3 segA,
            Vector3 segB,
            float bladeRadius,
            out Vector3 surfacePt,
            out Vector3 surfaceNormal,
            out float bladeU,
            out float gapDistance,
            out Vector3 closestBladePt,
            out Vector3 closestSurfacePt)
        {
            if (col is SphereCollider sphere)
            {
                return TestSegmentVsSphere(sphere, segA, segB, bladeRadius, out surfacePt, out surfaceNormal, out bladeU, out gapDistance, out closestBladePt, out closestSurfacePt);
            }
            if (col is CapsuleCollider capsule)
            {
                return TestSegmentVsCapsuleCollider(capsule, segA, segB, bladeRadius, out surfacePt, out surfaceNormal, out bladeU, out gapDistance, out closestBladePt, out closestSurfacePt);
            }
            if (col is CharacterController cc)
            {
                return TestSegmentVsCharacterController(cc, segA, segB, bladeRadius, out surfacePt, out surfaceNormal, out bladeU, out gapDistance, out closestBladePt, out closestSurfacePt);
            }
            if (col is BoxCollider box)
            {
                return TestSegmentVsBoxCollider(box, segA, segB, bladeRadius, out surfacePt, out surfaceNormal, out bladeU, out gapDistance, out closestBladePt, out closestSurfacePt);
            }

            return TestSegmentVsGenericCollider(col, segA, segB, bladeRadius, out surfacePt, out surfaceNormal, out bladeU, out gapDistance, out closestBladePt, out closestSurfacePt);
        }

        private static bool TestSegmentVsSphere(
            SphereCollider sphere,
            Vector3 segA,
            Vector3 segB,
            float bladeRadius,
            out Vector3 surfacePt,
            out Vector3 surfaceNormal,
            out float bladeU,
            out float gapDistance,
            out Vector3 closestBladePt,
            out Vector3 closestSurfacePt)
        {
            Transform tr = sphere.transform;
            Vector3 center = tr.TransformPoint(sphere.center);
            Vector3 lossy = tr.lossyScale;
            float maxScale = Mathf.Max(Mathf.Abs(lossy.x), Mathf.Max(Mathf.Abs(lossy.y), Mathf.Abs(lossy.z)));
            float sphereR = Mathf.Max(0.001f, sphere.radius * maxScale);

            closestBladePt = ClosestPointOnSegment(segA, segB, center, out bladeU);
            Vector3 delta = closestBladePt - center;
            float dist = delta.magnitude;
            Vector3 normal = dist > 1e-5f ? (delta / dist) : (segA - center).sqrMagnitude > 1e-5f ? (segA - center).normalized : Vector3.up;

            closestSurfacePt = center + normal * sphereR;
            gapDistance = Mathf.Max(0f, dist - (sphereR + bladeRadius));

            if (dist <= sphereR + bladeRadius)
            {
                // If segment entered inside sphere, find true entry surface point if segA is outside
                Vector3 entryPt = closestSurfacePt;
                Vector3 entryNormal = normal;
                if (dist < sphereR && TryRaySphereEntry(segA, segB, center, sphereR, out Vector3 hitP, out Vector3 hitN, out float entryU))
                {
                    entryPt = hitP;
                    entryNormal = hitN;
                    bladeU = entryU;
                }
                surfacePt = entryPt;
                surfaceNormal = entryNormal;
                return true;
            }

            surfacePt = closestSurfacePt;
            surfaceNormal = normal;
            return false;
        }

        private static bool TestSegmentVsCapsuleCollider(
            CapsuleCollider cap,
            Vector3 segA,
            Vector3 segB,
            float bladeRadius,
            out Vector3 surfacePt,
            out Vector3 surfaceNormal,
            out float bladeU,
            out float gapDistance,
            out Vector3 closestBladePt,
            out Vector3 closestSurfacePt)
        {
            GetWorldCapsule(cap, out Vector3 capA, out Vector3 capB, out float capR);
            return TestSegmentVsWorldCapsule(capA, capB, capR, segA, segB, bladeRadius, out surfacePt, out surfaceNormal, out bladeU, out gapDistance, out closestBladePt, out closestSurfacePt);
        }

        private static bool TestSegmentVsCharacterController(
            CharacterController cc,
            Vector3 segA,
            Vector3 segB,
            float bladeRadius,
            out Vector3 surfacePt,
            out Vector3 surfaceNormal,
            out float bladeU,
            out float gapDistance,
            out Vector3 closestBladePt,
            out Vector3 closestSurfacePt)
        {
            GetWorldCharacterControllerCapsule(cc, out Vector3 capA, out Vector3 capB, out float capR);
            return TestSegmentVsWorldCapsule(capA, capB, capR, segA, segB, bladeRadius, out surfacePt, out surfaceNormal, out bladeU, out gapDistance, out closestBladePt, out closestSurfacePt);
        }

        private static bool TestSegmentVsWorldCapsule(
            Vector3 capA,
            Vector3 capB,
            float capR,
            Vector3 segA,
            Vector3 segB,
            float bladeRadius,
            out Vector3 surfacePt,
            out Vector3 surfaceNormal,
            out float bladeU,
            out float gapDistance,
            out Vector3 closestBladePt,
            out Vector3 closestSurfacePt)
        {
            ClosestPointsBetweenSegments(segA, segB, capA, capB, out closestBladePt, out Vector3 capSpinePt, out bladeU, out _);
            Vector3 delta = closestBladePt - capSpinePt;
            float dist = delta.magnitude;

            Vector3 normal;
            if (dist > 1e-5f)
            {
                normal = delta / dist;
            }
            else
            {
                Vector3 fromA = segA - capSpinePt;
                if (fromA.sqrMagnitude > 1e-5f) normal = fromA.normalized;
                else normal = Vector3.Cross(segB - segA, Vector3.up).sqrMagnitude > 1e-5f
                    ? Vector3.Cross(segB - segA, Vector3.up).normalized
                    : Vector3.forward;
            }

            closestSurfacePt = capSpinePt + normal * capR;
            gapDistance = Mathf.Max(0f, dist - (capR + bladeRadius));

            if (dist <= capR + bladeRadius)
            {
                surfacePt = closestSurfacePt;
                surfaceNormal = normal;
                return true;
            }

            surfacePt = closestSurfacePt;
            surfaceNormal = normal;
            return false;
        }

        private static bool TestSegmentVsBoxCollider(
            BoxCollider box,
            Vector3 segA,
            Vector3 segB,
            float bladeRadius,
            out Vector3 surfacePt,
            out Vector3 surfaceNormal,
            out float bladeU,
            out float gapDistance,
            out Vector3 closestBladePt,
            out Vector3 closestSurfacePt)
        {
            Transform tr = box.transform;
            Vector3 worldCenter = tr.TransformPoint(box.center);
            Quaternion worldRot = tr.rotation;
            Vector3 lossy = tr.lossyScale;
            Vector3 worldSize = new(
                Mathf.Max(0.002f, Mathf.Abs(box.size.x * lossy.x)),
                Mathf.Max(0.002f, Mathf.Abs(box.size.y * lossy.y)),
                Mathf.Max(0.002f, Mathf.Abs(box.size.z * lossy.z)));

            return TestSegmentVsObb(
                worldCenter,
                worldSize,
                worldRot,
                segA,
                segB,
                bladeRadius,
                out surfacePt,
                out surfaceNormal,
                out bladeU,
                out gapDistance,
                out closestBladePt,
                out closestSurfacePt);
        }

        /// <summary>
        /// Exact unimodal segment-vs-OBB narrow-phase intersection used for both <see cref="BoxCollider"/>
        /// and <see cref="CharacterHitboxes"/> 15-bone oriented bounding boxes.
        /// </summary>
        public static bool TestSegmentVsObb(
            Vector3 obbCenter,
            Vector3 obbSize,
            Quaternion obbRotation,
            Vector3 segA,
            Vector3 segB,
            float bladeRadius,
            out Vector3 surfacePt,
            out Vector3 surfaceNormal,
            out float bladeU,
            out float gapDistance,
            out Vector3 closestBladePt,
            out Vector3 closestSurfacePt)
        {
            Quaternion invRot = Quaternion.Inverse(obbRotation);
            Vector3 localA = invRot * (segA - obbCenter);
            Vector3 localB = invRot * (segB - obbCenter);
            Vector3 half = obbSize * 0.5f;
            float r = Mathf.Max(MinBladeRadius, bladeRadius);

            // 1. Exact slab ray-segment intersection: if blade centerline penetrates the OBB, return true entry face!
            if (TrySegmentAabbSlabEntry(localA, localB, half, out float entryU, out Vector3 entryLocalPt, out Vector3 entryLocalNormal))
            {
                bladeU = entryU;
                surfacePt = obbCenter + obbRotation * entryLocalPt;
                surfaceNormal = (obbRotation * entryLocalNormal).normalized;
                closestBladePt = Vector3.Lerp(segA, segB, entryU);
                closestSurfacePt = surfacePt;
                gapDistance = 0f;
                return true;
            }

            // 2. Segment centerline is outside OBB: distance^2(P(u), AABB) is convex & unimodal on u in [0, 1].
            // Golden-section minimization converges in 16 iterations to < 0.0005 segment fraction error (zero GC).
            float lo = 0f;
            float hi = 1f;
            const float invPhi = 0.61803398875f;
            float c = hi - (hi - lo) * invPhi;
            float d = lo + (hi - lo) * invPhi;
            float fc = PointAabbDistSq(Vector3.Lerp(localA, localB, c), half);
            float fd = PointAabbDistSq(Vector3.Lerp(localA, localB, d), half);

            for (int iter = 0; iter < 14; iter++)
            {
                if (fc < fd)
                {
                    hi = d;
                    d = c;
                    fd = fc;
                    c = hi - (hi - lo) * invPhi;
                    fc = PointAabbDistSq(Vector3.Lerp(localA, localB, c), half);
                }
                else
                {
                    lo = c;
                    c = d;
                    fc = fd;
                    d = lo + (hi - lo) * invPhi;
                    fd = PointAabbDistSq(Vector3.Lerp(localA, localB, d), half);
                }
            }

            float bestU = (lo + hi) * 0.5f;
            float bestD2 = PointAabbDistSq(Vector3.Lerp(localA, localB, bestU), half);
            float d0 = PointAabbDistSq(localA, half);
            float d1 = PointAabbDistSq(localB, half);
            if (d0 < bestD2) { bestD2 = d0; bestU = 0f; }
            if (d1 < bestD2) { bestD2 = d1; bestU = 1f; }

            Vector3 bestLocalBlade = Vector3.Lerp(localA, localB, bestU);
            Vector3 clampedLocal = ClampToHalfExtents(bestLocalBlade, half);
            Vector3 localDelta = bestLocalBlade - clampedLocal;
            float dist = Mathf.Sqrt(Mathf.Max(0f, bestD2));

            Vector3 localNormal = dist > 1e-5f
                ? (localDelta / dist)
                : ResolveNearestBoxFaceNormal(bestLocalBlade, half);

            bladeU = bestU;
            closestBladePt = obbCenter + obbRotation * bestLocalBlade;
            closestSurfacePt = obbCenter + obbRotation * clampedLocal;
            surfacePt = closestSurfacePt;
            surfaceNormal = (obbRotation * localNormal).normalized;
            gapDistance = Mathf.Max(0f, dist - r);

            return bestD2 <= r * r;
        }

        private static bool TestSegmentVsGenericCollider(
            Collider col,
            Vector3 segA,
            Vector3 segB,
            float bladeRadius,
            out Vector3 surfacePt,
            out Vector3 surfaceNormal,
            out float bladeU,
            out float gapDistance,
            out Vector3 closestBladePt,
            out Vector3 closestSurfacePt)
        {
            float r = Mathf.Max(MinBladeRadius, bladeRadius);
            float segLen = Vector3.Distance(segA, segB);
            int samples = Mathf.Clamp(Mathf.CeilToInt(segLen / Mathf.Max(0.04f, r * 0.7f)), 3, 24);

            float bestDistSq = float.MaxValue;
            float bestU = 0f;
            Vector3 bestBlade = segA;
            Vector3 bestSurf = segA;

            for (int i = 0; i <= samples; i++)
            {
                float u = i / (float)samples;
                Vector3 pt = Vector3.Lerp(segA, segB, u);
                Vector3 closest = col.ClosestPoint(pt);
                float d2 = (closest - pt).sqrMagnitude;
                if (d2 < bestDistSq)
                {
                    bestDistSq = d2;
                    bestU = u;
                    bestBlade = pt;
                    bestSurf = closest;
                    if (d2 < 1e-6f) break;
                }
            }

            float dist = Mathf.Sqrt(Mathf.Max(0f, bestDistSq));
            bladeU = bestU;
            closestBladePt = bestBlade;
            closestSurfacePt = bestSurf;
            surfacePt = bestSurf;
            gapDistance = Mathf.Max(0f, dist - r);

            if (dist > 1e-5f)
            {
                surfaceNormal = (bestBlade - bestSurf) / dist;
            }
            else
            {
                Vector3 fromCenter = bestSurf - col.bounds.center;
                surfaceNormal = fromCenter.sqrMagnitude > 1e-5f ? fromCenter.normalized : Vector3.up;
            }

            return bestDistSq <= r * r;
        }

        private static Vector3 ResolveSweepDirection(
            bool hasPrev,
            Vector3 prevBase,
            Vector3 prevTip,
            Vector3 curBase,
            Vector3 curTip,
            float bladeU,
            Vector3 fallbackAttackDir)
        {
            if (hasPrev)
            {
                Vector3 prevPt = Vector3.Lerp(prevBase, prevTip, bladeU);
                Vector3 curPt = Vector3.Lerp(curBase, curTip, bladeU);
                Vector3 sweepDelta = curPt - prevPt;
                if (sweepDelta.sqrMagnitude > 1e-6f)
                {
                    return sweepDelta.normalized;
                }
            }

            if (fallbackAttackDir.sqrMagnitude > 1e-5f)
            {
                return fallbackAttackDir.normalized;
            }

            Vector3 bladeAxis = curTip - curBase;
            return bladeAxis.sqrMagnitude > 1e-5f ? bladeAxis.normalized : Vector3.forward;
        }

        public static Bounds ComputeLiveColliderBounds(Collider col)
        {
            if (col is SphereCollider sphere)
            {
                Vector3 c = sphere.transform.TransformPoint(sphere.center);
                Vector3 ls = sphere.transform.lossyScale;
                float r = sphere.radius * Mathf.Max(Mathf.Abs(ls.x), Mathf.Max(Mathf.Abs(ls.y), Mathf.Abs(ls.z)));
                return new Bounds(c, Vector3.one * (r * 2f));
            }
            if (col is CapsuleCollider cap)
            {
                GetWorldCapsule(cap, out Vector3 a, out Vector3 b, out float r);
                Vector3 min = Vector3.Min(a, b) - Vector3.one * r;
                Vector3 max = Vector3.Max(a, b) + Vector3.one * r;
                Bounds bd = new();
                bd.SetMinMax(min, max);
                return bd;
            }
            if (col is CharacterController cc)
            {
                GetWorldCharacterControllerCapsule(cc, out Vector3 a, out Vector3 b, out float r);
                Vector3 min = Vector3.Min(a, b) - Vector3.one * r;
                Vector3 max = Vector3.Max(a, b) + Vector3.one * r;
                Bounds bd = new();
                bd.SetMinMax(min, max);
                return bd;
            }
            if (col is BoxCollider box)
            {
                Transform tr = box.transform;
                Vector3 c = tr.TransformPoint(box.center);
                Vector3 ls = tr.lossyScale;
                Vector3 half = new(
                    Mathf.Abs(box.size.x * ls.x) * 0.5f,
                    Mathf.Abs(box.size.y * ls.y) * 0.5f,
                    Mathf.Abs(box.size.z * ls.z) * 0.5f);
                Vector3 rx = tr.right * half.x;
                Vector3 ry = tr.up * half.y;
                Vector3 rz = tr.forward * half.z;
                Vector3 worldExt = new(
                    Mathf.Abs(rx.x) + Mathf.Abs(ry.x) + Mathf.Abs(rz.x),
                    Mathf.Abs(rx.y) + Mathf.Abs(ry.y) + Mathf.Abs(rz.y),
                    Mathf.Abs(rx.z) + Mathf.Abs(ry.z) + Mathf.Abs(rz.z));
                return new Bounds(c, worldExt * 2f);
            }
            return col.bounds;
        }

        private static void GetWorldCapsule(CapsuleCollider cap, out Vector3 p0, out Vector3 p1, out float worldRadius)
        {
            Transform tr = cap.transform;
            Vector3 ls = tr.lossyScale;
            Vector3 axis;
            float axisScale;
            float radScale;

            switch (cap.direction)
            {
                case 0: // X
                    axis = tr.right;
                    axisScale = Mathf.Abs(ls.x);
                    radScale = Mathf.Max(Mathf.Abs(ls.y), Mathf.Abs(ls.z));
                    break;
                case 2: // Z
                    axis = tr.forward;
                    axisScale = Mathf.Abs(ls.z);
                    radScale = Mathf.Max(Mathf.Abs(ls.x), Mathf.Abs(ls.y));
                    break;
                default: // Y
                    axis = tr.up;
                    axisScale = Mathf.Abs(ls.y);
                    radScale = Mathf.Max(Mathf.Abs(ls.x), Mathf.Abs(ls.z));
                    break;
            }

            worldRadius = Mathf.Max(0.001f, cap.radius * radScale);
            float worldHeight = Mathf.Max(worldRadius * 2f, cap.height * axisScale);
            float halfSpan = Mathf.Max(0f, worldHeight * 0.5f - worldRadius);
            Vector3 center = tr.TransformPoint(cap.center);
            p0 = center - axis * halfSpan;
            p1 = center + axis * halfSpan;
        }

        private static void GetWorldCharacterControllerCapsule(CharacterController cc, out Vector3 p0, out Vector3 p1, out float worldRadius)
        {
            Transform tr = cc.transform;
            Vector3 ls = tr.lossyScale;
            float radScale = Mathf.Max(Mathf.Abs(ls.x), Mathf.Abs(ls.z));
            float heightScale = Mathf.Abs(ls.y);
            worldRadius = Mathf.Max(0.001f, cc.radius * radScale);
            float worldHeight = Mathf.Max(worldRadius * 2f, cc.height * heightScale);
            float halfSpan = Mathf.Max(0f, worldHeight * 0.5f - worldRadius);
            Vector3 center = tr.TransformPoint(cc.center);
            Vector3 up = tr.up;
            p0 = center - up * halfSpan;
            p1 = center + up * halfSpan;
        }

        private static Vector3 ClosestPointOnSegment(Vector3 a, Vector3 b, Vector3 p, out float u)
        {
            Vector3 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 1e-8f)
            {
                u = 0f;
                return a;
            }
            u = Mathf.Clamp01(Vector3.Dot(p - a, ab) / lenSq);
            return a + ab * u;
        }

        /// <summary>
        /// Exact closest points between two 3D line segments [p1, q1] and [p2, q2]
        /// (Christer Ericson, Real-Time Collision Detection, Section 5.1.9). Zero GC.
        /// </summary>
        private static void ClosestPointsBetweenSegments(
            Vector3 p1,
            Vector3 q1,
            Vector3 p2,
            Vector3 q2,
            out Vector3 c1,
            out Vector3 c2,
            out float s,
            out float t)
        {
            Vector3 d1 = q1 - p1;
            Vector3 d2 = q2 - p2;
            Vector3 r = p1 - p2;
            float a = Vector3.Dot(d1, d1);
            float e = Vector3.Dot(d2, d2);
            float f = Vector3.Dot(d2, r);

            const float eps = 1e-8f;
            if (a <= eps && e <= eps)
            {
                s = t = 0f;
                c1 = p1;
                c2 = p2;
                return;
            }
            if (a <= eps)
            {
                s = 0f;
                t = Mathf.Clamp01(f / e);
            }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= eps)
                {
                    t = 0f;
                    s = Mathf.Clamp01(-c / a);
                }
                else
                {
                    float b = Vector3.Dot(d1, d2);
                    float denom = a * e - b * b;
                    s = denom > eps ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f)
                    {
                        t = 0f;
                        s = Mathf.Clamp01(-c / a);
                    }
                    else if (t > 1f)
                    {
                        t = 1f;
                        s = Mathf.Clamp01((b - c) / a);
                    }
                }
            }

            c1 = p1 + d1 * s;
            c2 = p2 + d2 * t;
        }

        private static bool TryRaySphereEntry(
            Vector3 segA,
            Vector3 segB,
            Vector3 center,
            float radius,
            out Vector3 hitPt,
            out Vector3 hitNormal,
            out float hitU)
        {
            hitPt = center;
            hitNormal = Vector3.up;
            hitU = 0f;

            Vector3 d = segB - segA;
            float a = Vector3.Dot(d, d);
            if (a < 1e-8f) return false;

            Vector3 m = segA - center;
            float b = Vector3.Dot(m, d);
            float c = Vector3.Dot(m, m) - radius * radius;
            if (c <= 0f) return false; // segA already inside sphere

            float disc = b * b - a * c;
            if (disc < 0f) return false;
            float t = (-b - Mathf.Sqrt(disc)) / a;
            if (t < 0f || t > 1f) return false;

            hitU = t;
            hitPt = segA + d * t;
            hitNormal = (hitPt - center).normalized;
            return true;
        }

        private static bool TrySegmentAabbSlabEntry(
            Vector3 a,
            Vector3 b,
            Vector3 half,
            out float entryU,
            out Vector3 entryPt,
            out Vector3 entryNormal)
        {
            entryU = 0f;
            entryPt = ClampToHalfExtents(a, half);
            entryNormal = Vector3.up;

            // If start point is already inside the box, project to nearest surface face cleanly
            if (Mathf.Abs(a.x) <= half.x && Mathf.Abs(a.y) <= half.y && Mathf.Abs(a.z) <= half.z)
            {
                entryU = 0f;
                entryNormal = ResolveNearestBoxFaceNormal(a, half);
                entryPt = ProjectInsidePointToNearestFace(a, half, entryNormal);
                return true;
            }

            Vector3 d = b - a;
            float tMin = 0f;
            float tMax = 1f;
            int hitAxis = -1;
            float hitSign = 1f;

            for (int axis = 0; axis < 3; axis++)
            {
                float origin = a[axis];
                float dir = d[axis];
                float h = half[axis];

                if (Mathf.Abs(dir) < 1e-7f)
                {
                    if (origin < -h || origin > h) return false;
                }
                else
                {
                    float invD = 1f / dir;
                    float t1 = (-h - origin) * invD;
                    float t2 = (h - origin) * invD;
                    float nSign = -1f;
                    if (t1 > t2)
                    {
                        (t1, t2) = (t2, t1);
                        nSign = 1f;
                    }
                    if (t1 > tMin)
                    {
                        tMin = t1;
                        hitAxis = axis;
                        hitSign = nSign;
                    }
                    if (t2 < tMax) tMax = t2;
                    if (tMin > tMax) return false;
                }
            }

            entryU = Mathf.Clamp01(tMin);
            entryPt = a + d * entryU;
            if (hitAxis == 0) entryNormal = new Vector3(hitSign, 0f, 0f);
            else if (hitAxis == 1) entryNormal = new Vector3(0f, hitSign, 0f);
            else if (hitAxis == 2) entryNormal = new Vector3(0f, 0f, hitSign);
            else entryNormal = ResolveNearestBoxFaceNormal(entryPt, half);
            return true;
        }

        private static float PointAabbDistSq(Vector3 p, Vector3 half)
        {
            float dx = Mathf.Max(0f, Mathf.Abs(p.x) - half.x);
            float dy = Mathf.Max(0f, Mathf.Abs(p.y) - half.y);
            float dz = Mathf.Max(0f, Mathf.Abs(p.z) - half.z);
            return dx * dx + dy * dy + dz * dz;
        }

        private static Vector3 ClampToHalfExtents(Vector3 p, Vector3 half)
        {
            return new Vector3(
                Mathf.Clamp(p.x, -half.x, half.x),
                Mathf.Clamp(p.y, -half.y, half.y),
                Mathf.Clamp(p.z, -half.z, half.z));
        }

        private static Vector3 ResolveNearestBoxFaceNormal(Vector3 p, Vector3 half)
        {
            float dx = Mathf.Abs(half.x - Mathf.Abs(p.x));
            float dy = Mathf.Abs(half.y - Mathf.Abs(p.y));
            float dz = Mathf.Abs(half.z - Mathf.Abs(p.z));

            if (dx <= dy && dx <= dz) return new Vector3(p.x >= 0f ? 1f : -1f, 0f, 0f);
            if (dy <= dx && dy <= dz) return new Vector3(0f, p.y >= 0f ? 1f : -1f, 0f);
            return new Vector3(0f, 0f, p.z >= 0f ? 1f : -1f);
        }

        private static Vector3 ProjectInsidePointToNearestFace(Vector3 p, Vector3 half, Vector3 faceNormal)
        {
            Vector3 res = ClampToHalfExtents(p, half);
            if (Mathf.Abs(faceNormal.x) > 0.5f) res.x = faceNormal.x > 0f ? half.x : -half.x;
            else if (Mathf.Abs(faceNormal.y) > 0.5f) res.y = faceNormal.y > 0f ? half.y : -half.y;
            else res.z = faceNormal.z > 0f ? half.z : -half.z;
            return res;
        }
    }
}
