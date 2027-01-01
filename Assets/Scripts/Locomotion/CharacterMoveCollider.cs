using UnityEngine;

namespace EtherealStar.Locomotion
{
    /// <summary>
    /// Flat-bottom horizontal cylinder movement collider migrated 1:1 from RigelFrix.github.io
    /// (world-loco.js resolveCollisions).
    ///
    /// Replaces Unity's hemispherical-bottom CharacterController for locomotion:
    /// - Walls/platforms only push Niko horizontally when their top exceeds pos.y + stepUp
    ///   (0.45 m grounded, 0.26 m airborne), so stepping off a cliff NEVER hooks on a rounded
    ///   capsule lip or causes infinite cliff-edge falling.
    /// - Exact world-meter 2D OBB-vs-circle depenetration for upright BoxColliders (any scale/yaw),
    ///   exact 2D circle-vs-circle for Capsule/Sphere colliders, and slope-aware ComputePenetration
    ///   for ramps, waves, stairs, cones, and arbitrary MeshColliders/Terrains.
    /// - 2-pass solver resolves inner corners cleanly with zero per-frame GC allocations.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Locomotion/Move Collider (Flat Cylinder)")]
    public sealed class CharacterMoveCollider : MonoBehaviour
    {
        private const int MaxOverlaps = 32;
        private const int MaxCeilingHits = 8;
        private const float MaxHorizontalSubstep = 0.14f;
        private const float MaxVerticalSubstep = 0.24f;
        private const float WalkableSlopeNormalY = 0.64f;

        [Header("Cylinder Dimensions (world-loco.js)")]
        [SerializeField] private float bodyRadius = 0.36f;
        [SerializeField] private float bodyHeight = 2.15f;
        [SerializeField] private float groundStepUp = 0.45f;
        [SerializeField] private float airStepUp = 0.26f;
        [SerializeField] private LayerMask collisionLayers = ~0;

        private readonly Collider[] overlapBuffer = new Collider[MaxOverlaps];
        private readonly RaycastHit[] ceilingHits = new RaycastHit[MaxCeilingHits];
        private readonly RaycastHit[] floorSweepHits = new RaycastHit[MaxCeilingHits];

        // Trigger-only probe capsule used strictly for Physics.ComputePenetration on ramps / MeshColliders
        private GameObject probeGo;
        private CapsuleCollider probeCapsule;

        public float BodyRadius
        {
            get => bodyRadius;
            set => bodyRadius = Mathf.Max(0.10f, value);
        }

        public float BodyHeight
        {
            get => bodyHeight;
            set => bodyHeight = Mathf.Max(0.50f, value);
        }

        public float GroundStepUp
        {
            get => groundStepUp;
            set => groundStepUp = Mathf.Clamp(value, 0.05f, 1.0f);
        }

        public float AirStepUp
        {
            get => airStepUp;
            set => airStepUp = Mathf.Clamp(value, 0.05f, 0.8f);
        }

        public LayerMask CollisionLayers
        {
            get => collisionLayers;
            set => collisionLayers = value;
        }

        private void OnDestroy()
        {
            if (probeGo != null)
            {
                if (Application.isPlaying) Destroy(probeGo);
                else DestroyImmediate(probeGo);
                probeGo = null;
                probeCapsule = null;
            }
        }

        public void SyncFromConfig(CharacterLocomotionConfig cfg, float maxStepUp, LayerMask layers)
        {
            if (cfg != null)
            {
                airStepUp = cfg.climbAirStepUp;
            }
            groundStepUp = maxStepUp;
            collisionLayers = layers;
        }

        /// <summary>
        /// Moves the transform by <paramref name="delta"/> using RigelFrix's flat-bottom cylinder
        /// solver. Vertical descent is never blocked by ledge lips; horizontal motion is sub-stepped
        /// and depenetrated in 2 passes against all solid scene colliders.
        /// </summary>
        public CollisionFlags Move(Vector3 delta, bool airborne, float velY)
        {
            Vector3 pos = transform.position;
            CollisionFlags flags = CollisionFlags.None;

            float dy = delta.y;
            Vector2 horiz = new Vector2(delta.x, delta.z);
            float dist = horiz.magnitude;
            float stepUp = (airborne && velY <= 2.0f) ? airStepUp : groundStepUp;

            // Coupled diagonal substepping: resolve walls at each horizontal step BEFORE dropping
            // vertically, and guard downward steps with a center-ray floor sweep so fast falls
            // never tunnel beneath terrains, ramps, or platforms (while never snagging cliff edges).
            int horizSteps = dist > 1e-5f ? Mathf.CeilToInt(dist / MaxHorizontalSubstep) : 0;
            int vertSteps = Mathf.Abs(dy) > 1e-5f ? Mathf.CeilToInt(Mathf.Abs(dy) / MaxVerticalSubstep) : 0;
            int steps = Mathf.Clamp(Mathf.Max(horizSteps, vertSteps), 1, 8);

            Vector2 subHoriz = horiz / steps;
            float subY = dy / steps;
            bool landedOnFloor = false;

            for (int s = 0; s < steps; s++)
            {
                if (dist > 1e-5f)
                {
                    pos.x += subHoriz.x;
                    pos.z += subHoriz.y;
                    if (ResolveHorizontal(ref pos, stepUp))
                    {
                        flags |= CollisionFlags.Sides;
                    }
                }

                if (!landedOnFloor && Mathf.Abs(subY) > 1e-5f)
                {
                    if (subY > 0f)
                    {
                        if (CheckCeiling(pos, subY, out float clampedDy))
                        {
                            pos.y += clampedDy;
                            flags |= CollisionFlags.Above;
                            subY = 0f;
                        }
                        else
                        {
                            pos.y += subY;
                        }
                    }
                    else
                    {
                        float nextY = pos.y + subY;
                        if (CheckFloorSweep(pos, nextY, out float floorY))
                        {
                            pos.y = floorY;
                            flags |= CollisionFlags.Below;
                            landedOnFloor = true;
                        }
                        else
                        {
                            pos.y = nextY;
                        }

                        // Ensure descending past a wall/cliff face pushes body cleanly clear of vertical faces
                        if (ResolveHorizontal(ref pos, stepUp))
                        {
                            flags |= CollisionFlags.Sides;
                        }
                    }
                }
            }

            transform.position = pos;
            return flags;
        }

        /// <summary>
        /// Runs 2-pass horizontal depenetration at <paramref name="pos"/> for a flat-bottom cylinder
        /// spanning [pos.y + stepUp, pos.y + bodyHeight]. Returns true if pushed out.
        /// </summary>
        public bool ResolveHorizontal(ref Vector3 pos, float stepUp)
        {
            float yMin = pos.y + stepUp;
            float yMax = pos.y + bodyHeight - 0.04f;
            if (yMax <= yMin + 0.05f) return false;

            float bandHalfH = (yMax - yMin) * 0.5f;
            Vector3 halfExtents = new Vector3(bodyRadius + 0.03f, bandHalfH, bodyRadius + 0.03f);
            bool pushedAny = false;

            for (int pass = 0; pass < 2; pass++)
            {
                Vector3 queryCenter = new Vector3(pos.x, yMin + bandHalfH, pos.z);
                int count = Physics.OverlapBoxNonAlloc(
                    queryCenter,
                    halfExtents,
                    overlapBuffer,
                    Quaternion.identity,
                    collisionLayers,
                    QueryTriggerInteraction.Ignore);

                bool pushedThisPass = false;
                for (int i = 0; i < count; i++)
                {
                    Collider col = overlapBuffer[i];
                    if (col == null || col.isTrigger) continue;
                    Transform ct = col.transform;
                    if (ct == transform || ct.IsChildOf(transform)) continue;

                    Bounds b = col.bounds;
                    if (b.max.y <= yMin + 0.005f || b.min.y >= yMax) continue;

                    if (PushOutOfCollider(ref pos, col, yMin, yMax))
                    {
                        pushedThisPass = true;
                        pushedAny = true;
                    }
                }

                if (!pushedThisPass) break;
            }

            return pushedAny;
        }

        private bool PushOutOfCollider(ref Vector3 pos, Collider col, float yMin, float yMax)
        {
            // Fast path 1: Upright BoxCollider (exact world-meter 2D OBB vs circle — matches world-loco.js 1:1)
            if (col is BoxCollider box && Mathf.Abs(box.transform.up.y) > 0.985f)
            {
                return PushOutOfUprightBox(ref pos, box, yMin, yMax);
            }

            // Fast path 2: Upright CapsuleCollider / SphereCollider (exact 2D circle vs circle)
            if (col is CapsuleCollider cap && cap.direction == 1 && Mathf.Abs(cap.transform.up.y) > 0.985f)
            {
                Vector3 wc = cap.transform.TransformPoint(cap.center);
                Vector3 s = cap.transform.lossyScale;
                float r = cap.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z));
                return PushOutOfCircle(ref pos, wc.x, wc.z, r);
            }

            if (col is SphereCollider sph)
            {
                Vector3 wc = sph.transform.TransformPoint(sph.center);
                Vector3 s = sph.transform.lossyScale;
                float r = sph.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Max(Mathf.Abs(s.y), Mathf.Abs(s.z)));
                return PushOutOfCircle(ref pos, wc.x, wc.z, r);
            }

            // General path: MeshCollider, tilted ramp BoxCollider, TerrainCollider, cones, spiral pillars
            return PushOutWithProbe(ref pos, col, yMin, yMax);
        }

        private bool PushOutOfUprightBox(ref Vector3 pos, BoxCollider box, float yMin, float yMax)
        {
            Transform bt = box.transform;
            Vector3 lossy = bt.lossyScale;
            float sx = Mathf.Abs(lossy.x);
            float sy = Mathf.Abs(lossy.y);
            float sz = Mathf.Abs(lossy.z);

            Vector3 wc = bt.TransformPoint(box.center);
            float halfH = box.size.y * 0.5f * sy;
            if (wc.y + halfH <= yMin + 0.005f || wc.y - halfH >= yMax)
            {
                return false;
            }

            float halfW = box.size.x * 0.5f * sx;
            float halfD = box.size.z * 0.5f * sz;

            Vector3 rAxis = bt.right;
            rAxis.y = 0f;
            float rLen = rAxis.magnitude;
            rAxis = rLen > 1e-4f ? rAxis / rLen : Vector3.right;

            Vector3 fAxis = bt.forward;
            fAxis.y = 0f;
            float fLen = fAxis.magnitude;
            fAxis = fLen > 1e-4f ? fAxis / fLen : Vector3.forward;

            float dxW = pos.x - wc.x;
            float dzW = pos.z - wc.z;
            float lx = dxW * rAxis.x + dzW * rAxis.z;
            float lz = dxW * fAxis.x + dzW * fAxis.z;

            float newLx = lx;
            float newLz = lz;

            if (lx > -halfW && lx < halfW && lz > -halfD && lz < halfD)
            {
                // Center strictly inside footprint -> push out shortest face
                float dL = lx + halfW;
                float dR = halfW - lx;
                float dB = lz + halfD;
                float dF = halfD - lz;
                float m = Mathf.Min(Mathf.Min(dL, dR), Mathf.Min(dB, dF));
                if (m == dL) newLx = -halfW - bodyRadius;
                else if (m == dR) newLx = halfW + bodyRadius;
                else if (m == dB) newLz = -halfD - bodyRadius;
                else newLz = halfD + bodyRadius;
            }
            else
            {
                float cx = Mathf.Clamp(lx, -halfW, halfW);
                float cz = Mathf.Clamp(lz, -halfD, halfD);
                float ex = lx - cx;
                float ez = lz - cz;
                float d2 = ex * ex + ez * ez;
                if (d2 >= bodyRadius * bodyRadius)
                {
                    return false;
                }

                float d = Mathf.Sqrt(d2);
                if (d > 1e-5f)
                {
                    float inv = bodyRadius / d;
                    newLx = cx + ex * inv;
                    newLz = cz + ez * inv;
                }
                else
                {
                    float dL = Mathf.Abs(lx + halfW);
                    float dR = Mathf.Abs(halfW - lx);
                    float dB = Mathf.Abs(lz + halfD);
                    float dF = Mathf.Abs(halfD - lz);
                    float m = Mathf.Min(Mathf.Min(dL, dR), Mathf.Min(dB, dF));
                    if (m == dL) newLx = -halfW - bodyRadius;
                    else if (m == dR) newLx = halfW + bodyRadius;
                    else if (m == dB) newLz = -halfD - bodyRadius;
                    else newLz = halfD + bodyRadius;
                }
            }

            float pushX = newLx - lx;
            float pushZ = newLz - lz;
            pos.x += rAxis.x * pushX + fAxis.x * pushZ;
            pos.z += rAxis.z * pushX + fAxis.z * pushZ;
            return true;
        }

        private bool PushOutOfCircle(ref Vector3 pos, float cx, float cz, float colRadius)
        {
            float minDist = colRadius + bodyRadius;
            float dx = pos.x - cx;
            float dz = pos.z - cz;
            float d2 = dx * dx + dz * dz;
            if (d2 >= minDist * minDist) return false;

            float d = Mathf.Sqrt(d2);
            if (d > 1e-5f)
            {
                float scale = minDist / d;
                pos.x = cx + dx * scale;
                pos.z = cz + dz * scale;
            }
            else
            {
                pos.x = cx + minDist;
            }
            return true;
        }

        private bool PushOutWithProbe(ref Vector3 pos, Collider col, float yMin, float yMax)
        {
            EnsureProbeCapsule();
            if (probeCapsule == null) return false;

            float bandH = Mathf.Max(bodyRadius * 2f + 0.02f, yMax - yMin);
            probeCapsule.radius = bodyRadius;
            probeCapsule.height = bandH;
            probeCapsule.center = Vector3.zero;
            Vector3 probePos = new Vector3(pos.x, yMin + bandH * 0.5f, pos.z);

            if (!Physics.ComputePenetration(
                probeCapsule,
                probePos,
                Quaternion.identity,
                col,
                col.transform.position,
                col.transform.rotation,
                out Vector3 dir,
                out float dist))
            {
                return false;
            }

            // Walkable slope / ramp -> never push horizontally back down the ramp
            if (dir.y > WalkableSlopeNormalY)
            {
                return false;
            }

            Vector2 hDir = new Vector2(dir.x, dir.z);
            float hLen = hDir.magnitude;
            if (hLen < 1e-4f || dist < 1e-5f) return false;

            pos.x += (hDir.x / hLen) * dist;
            pos.z += (hDir.y / hLen) * dist;
            return true;
        }

        private bool CheckCeiling(Vector3 pos, float dy, out float clampedDy)
        {
            clampedDy = dy;
            float headR = Mathf.Max(0.12f, bodyRadius * 0.78f);
            Vector3 origin = new Vector3(pos.x, pos.y + bodyHeight - headR, pos.z);
            int hits = Physics.SphereCastNonAlloc(
                origin,
                headR,
                Vector3.up,
                ceilingHits,
                dy + 0.02f,
                collisionLayers,
                QueryTriggerInteraction.Ignore);

            bool hitCeiling = false;
            float bestDist = dy;
            for (int i = 0; i < hits; i++)
            {
                RaycastHit h = ceilingHits[i];
                if (h.collider == null || h.collider.isTrigger) continue;
                Transform ht = h.collider.transform;
                if (ht == transform || ht.IsChildOf(transform)) continue;
                if (h.normal.y > -0.35f) continue;

                float allowed = Mathf.Max(0f, h.distance - 0.02f);
                if (allowed < bestDist)
                {
                    bestDist = allowed;
                    hitCeiling = true;
                }
            }

            clampedDy = bestDist;
            return hitCeiling;
        }

        private bool CheckFloorSweep(Vector3 prevPos, float nextY, out float floorY)
        {
            floorY = nextY;
            float drop = prevPos.y - nextY;
            if (drop <= 1e-4f) return false;

            const float headStart = 0.08f;
            Vector3 origin = new Vector3(prevPos.x, prevPos.y + headStart, prevPos.z);
            float rayDist = headStart + drop + 0.02f;
            int hits = Physics.RaycastNonAlloc(
                origin,
                Vector3.down,
                floorSweepHits,
                rayDist,
                collisionLayers,
                QueryTriggerInteraction.Ignore);

            bool hitFloor = false;
            float bestY = float.NegativeInfinity;
            for (int i = 0; i < hits; i++)
            {
                RaycastHit h = floorSweepHits[i];
                if (h.collider == null || h.collider.isTrigger) continue;
                Transform ht = h.collider.transform;
                if (ht == transform || ht.IsChildOf(transform)) continue;
                if (h.normal.y < 0.55f) continue;
                if (h.point.y > prevPos.y + 0.06f) continue;
                if (h.point.y < nextY - 0.005f) continue;
                if (h.point.y > bestY)
                {
                    bestY = h.point.y;
                    hitFloor = true;
                }
            }

            if (hitFloor)
            {
                floorY = bestY;
            }
            return hitFloor;
        }

        private void EnsureProbeCapsule()
        {
            if (probeCapsule != null) return;

            probeGo = new GameObject("_CharacterMoveProbe")
            {
                hideFlags = HideFlags.HideAndDontSave,
                layer = 2, // Ignore Raycast
            };
            probeGo.transform.SetParent(transform, false);
            probeCapsule = probeGo.AddComponent<CapsuleCollider>();
            probeCapsule.isTrigger = true;
            probeCapsule.direction = 1;
            probeCapsule.radius = bodyRadius;
            probeCapsule.height = bodyHeight;
        }
    }
}
