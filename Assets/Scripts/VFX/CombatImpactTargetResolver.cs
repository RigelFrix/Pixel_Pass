using System.Collections.Generic;
using EtherealStar.Combat;
using EtherealStar.Locomotion;
using UnityEngine;
using EtherealStar.CameraRig;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Resolved physical collision snapshot for a connected combat strike against a real scene target
    /// (<see cref="ICameraCombatActor"/>, <see cref="IDodgeableThreat"/>, or <see cref="CameraTargetable"/>).
    /// </summary>
    public struct ResolvedCombatImpactTarget
    {
        public bool Valid;
        public Transform TargetRoot;
        public Collider HitCollider;
        public ICombatImpactReceiver ImpactReceiver;
        public Vector3 ContactWorldPos;
        public Vector3 SurfaceNormal;
        public Vector3 TargetCenterWorld;
        public Vector3 TargetForward;
        public float TargetWorldRadius;
        public bool IsBoss;
        public bool TargetWasAttacking;
        public float Alignment01;
        public float Intensity;
        public Renderer[] TargetRenderers;
    }

    /// <summary>
    /// Reusable, zero-GC physics hit resolver and actor renderer extractor for target-coupled
    /// procedural impact frames. Detects only genuine contact with valid combat targets and
    /// never falls back to fake/assumed target positions on a missed swing.
    /// </summary>
    public static class CombatImpactTargetResolver
    {
        private static readonly Collider[] OverlapBuffer = new Collider[32];

        /// <summary>
        /// Performs a swept capsule contact query along the active strike trajectory and extracts the
        /// struck target's exact surface contact point, visual center, bounds radius, intensity, and
        /// live renderers. Returns false on a miss so missed swings never trigger hit-impact frames.
        /// </summary>
        public static bool TryResolveStrikeTarget(
            Transform attackerRoot,
            Vector3 strikeOriginWorld,
            Vector3 attackDir,
            Vector3? liveLimbWorldPos,
            float attackerSpeed,
            float strikeRadius,
            float forwardReach,
            float downwardSweep,
            LayerMask targetLayers,
            List<Renderer> rendererScratch,
            out ResolvedCombatImpactTarget result)
        {
            result = default;

            Vector3 dir = attackDir.sqrMagnitude > 1e-4f ? attackDir.normalized : Vector3.forward;
            Vector3 fistAnchor = liveLimbWorldPos.HasValue
                ? Vector3.Lerp(strikeOriginWorld, liveLimbWorldPos.Value, 0.55f)
                : strikeOriginWorld;

            // Tight physically honest fist sweep: starts just behind the knuckles and sweeps forward/downward
            // along the diagonal punch path so side-whiffs and open-air misses never false-positive.
            Vector3 p0 = fistAnchor - dir * 0.24f + Vector3.up * 0.08f;
            Vector3 p1 = fistAnchor + dir * Mathf.Max(0.15f, forwardReach) + Vector3.down * Mathf.Max(0f, downwardSweep);
            float radius = Mathf.Clamp(strikeRadius, 0.25f, 1.35f);

            // Ensure colliders moved by transform (boss, gunner, drone, dummy) are fresh before NonAlloc query
            Physics.SyncTransforms();

            int hitCount = Physics.OverlapCapsuleNonAlloc(
                p0,
                p1,
                radius,
                OverlapBuffer,
                targetLayers,
                QueryTriggerInteraction.Ignore);

            if (hitCount <= 0)
                return false;

            float bestScore = float.PositiveInfinity;
            Transform bestRoot = null;
            Collider bestCol = null;
            Vector3 bestContact = fistAnchor;
            ICameraCombatActor bestCombatActor = null;
            CameraTargetable bestTargetable = null;
            float bestAlign01 = 0.5f;
            Vector3 attackerOrigin = attackerRoot != null
                ? attackerRoot.position + Vector3.up * 1.15f
                : (fistAnchor - dir * 0.85f);

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = OverlapBuffer[i];
                OverlapBuffer[i] = null;
                if (col == null || !col.enabled || col.isTrigger)
                    continue;

                if (attackerRoot != null && (col.transform == attackerRoot || col.transform.IsChildOf(attackerRoot)))
                    continue;

                if (!TryResolveTargetRoot(col.transform, out Transform targetRoot, out ICameraCombatActor combatActor, out CameraTargetable targetable))
                    continue;

                if (attackerRoot != null && (targetRoot == attackerRoot || targetRoot.IsChildOf(attackerRoot)))
                    continue;

                Vector3 surfacePoint = SafeClosestPoint(col, fistAnchor);
                Vector3 segPoint = ClosestPointOnSegment(p0, p1, surfacePoint);
                float segDistSq = (surfacePoint - segPoint).sqrMagnitude;
                float surfDistSq = (surfacePoint - fistAnchor).sqrMagnitude;

                // Enforce genuine physical contact with the swept fist volume (reject grazing bounds-only overlap)
                float maxAllowedSegDist = radius + 0.14f;
                if (segDistSq > maxAllowedSegDist * maxAllowedSegDist)
                    continue;

                // Reject targets strictly behind or far beside Niko unless the fist is physically buried in the collider.
                Vector3 toSurface = surfacePoint - attackerOrigin;
                float flatDot = 0f;
                Vector3 toFlat = new Vector3(toSurface.x, 0f, toSurface.z);
                Vector3 dirFlat = new Vector3(dir.x, 0f, dir.z);
                if (toFlat.sqrMagnitude > 1e-4f && dirFlat.sqrMagnitude > 1e-4f)
                {
                    flatDot = Vector3.Dot(toFlat.normalized, dirFlat.normalized);
                    if (flatDot < 0.12f && surfDistSq > 0.16f)
                        continue;
                }

                float align01 = Mathf.Clamp01((flatDot + 0.10f) / 1.10f);
                float score = Mathf.Sqrt(segDistSq) * 0.65f + Mathf.Sqrt(surfDistSq) * 0.35f - align01 * 0.28f;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestRoot = targetRoot;
                    bestCol = col;
                    bestContact = surfacePoint;
                    bestCombatActor = combatActor;
                    bestTargetable = targetable;
                    bestAlign01 = align01;
                }
            }

            if (bestRoot == null)
                return false;

            Renderer[] targetRenderers = CollectActorRenderers(bestRoot, rendererScratch);

            bool isBoss = false;
            bool targetWasAttacking = false;
            Vector3 targetCenter = bestCol.bounds.center;
            float targetRadius = EstimateBoundsRadius(bestCol.bounds);

            if (bestCombatActor != null)
            {
                Vector3 probePos = attackerRoot != null ? attackerRoot.position : fistAnchor;
                if (bestCombatActor.TryGetCameraCombatSnapshot(probePos, out CameraCombatActorSnapshot snap))
                {
                    isBoss = snap.IsBoss;
                    targetWasAttacking = snap.Awareness == CameraEnemyAwareness.Attacking;
                    if (snap.FocusPoint.sqrMagnitude > 1e-4f)
                        targetCenter = snap.FocusPoint;
                    if (snap.BodyRadius > 0.1f)
                        targetRadius = Mathf.Max(targetRadius, snap.BodyRadius);
                }
            }
            else if (bestTargetable != null)
            {
                targetCenter = bestTargetable.FocusPoint;
            }

            if (TryComputeRendererBounds(targetRenderers, out Bounds visualBounds))
            {
                float visR = EstimateBoundsRadius(visualBounds);
                targetRadius = Mathf.Max(targetRadius, visR);
                if (bestTargetable == null && bestCombatActor == null)
                    targetCenter = visualBounds.center;
            }

            float speedFactor = Mathf.InverseLerp(4.0f, 11.5f, Mathf.Max(0f, attackerSpeed));
            float massFactor = isBoss ? 0.24f : Mathf.InverseLerp(0.55f, 1.80f, targetRadius) * 0.14f;
            float counterFactor = targetWasAttacking ? 0.18f : 0f;
            float intensity = Mathf.Clamp(
                0.76f + bestAlign01 * 0.24f + speedFactor * 0.16f + massFactor + counterFactor,
                0.65f,
                1.48f);

            Vector3 surfaceNormal;
            Vector3 fromContactToFist = fistAnchor - bestContact;
            Vector3 fromCenterToContact = bestContact - targetCenter;
            if (fromContactToFist.sqrMagnitude > 1e-4f)
            {
                surfaceNormal = fromContactToFist.normalized;
            }
            else if (fromCenterToContact.sqrMagnitude > 1e-4f)
            {
                surfaceNormal = fromCenterToContact.normalized;
            }
            else
            {
                surfaceNormal = -dir;
            }

            ICombatImpactReceiver impactReceiver = bestRoot.GetComponentInParent<ICombatImpactReceiver>();
            if (impactReceiver == null && bestCol != null)
            {
                impactReceiver = bestCol.GetComponentInParent<ICombatImpactReceiver>();
            }

            result = new ResolvedCombatImpactTarget
            {
                Valid = true,
                TargetRoot = bestRoot,
                HitCollider = bestCol,
                ImpactReceiver = impactReceiver,
                ContactWorldPos = bestContact,
                SurfaceNormal = surfaceNormal,
                TargetCenterWorld = targetCenter,
                TargetForward = bestRoot.forward.sqrMagnitude > 1e-4f ? bestRoot.forward.normalized : -dir,
                TargetWorldRadius = Mathf.Clamp(targetRadius, 0.35f, 4.5f),
                IsBoss = isBoss,
                TargetWasAttacking = targetWasAttacking,
                Alignment01 = bestAlign01,
                Intensity = intensity,
                TargetRenderers = targetRenderers
            };
            return true;
        }

        /// <summary>
        /// Resolves whether a transform belongs to a valid combat target (enemy, boss, robot, drone,
        /// or targetable training dummy) via existing scene contracts.
        /// </summary>
        public static bool TryResolveTargetRoot(
            Transform candidate,
            out Transform targetRoot,
            out ICameraCombatActor combatActor,
            out CameraTargetable targetable)
        {
            targetRoot = null;
            combatActor = null;
            targetable = null;
            if (candidate == null)
                return false;

            combatActor = candidate.GetComponentInParent<ICameraCombatActor>();
            if (combatActor is Component combatComp && combatComp != null && combatComp.gameObject.activeInHierarchy)
            {
                targetRoot = combatComp.transform;
                targetable = targetRoot.GetComponent<CameraTargetable>() ?? candidate.GetComponentInParent<CameraTargetable>();
                return true;
            }

            IDodgeableThreat threat = candidate.GetComponentInParent<IDodgeableThreat>();
            if (threat is Component threatComp && threatComp != null && threatComp.gameObject.activeInHierarchy)
            {
                targetRoot = threatComp.transform;
                targetable = targetRoot.GetComponent<CameraTargetable>() ?? candidate.GetComponentInParent<CameraTargetable>();
                return true;
            }

            targetable = candidate.GetComponentInParent<CameraTargetable>();
            if (targetable != null && targetable.isActiveAndEnabled && targetable.gameObject.activeInHierarchy)
            {
                targetRoot = targetable.transform;
                return true;
            }

            ICombatImpactReceiver receiver = candidate.GetComponentInParent<ICombatImpactReceiver>();
            if (receiver is Component receiverComp && receiverComp != null && receiverComp.gameObject.activeInHierarchy)
            {
                targetRoot = receiverComp.transform;
                return true;
            }

            ICombatTarget combatTarget = candidate.GetComponentInParent<ICombatTarget>();
            if (combatTarget is Component targetComp && targetComp != null && targetComp.gameObject.activeInHierarchy)
            {
                targetRoot = combatTarget.TargetRoot != null ? combatTarget.TargetRoot : targetComp.transform;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Collects all visible solid character/enemy mesh renderers under <paramref name="actorRoot"/>,
        /// filtering out contact shadows, target rings, lasers, hitboxes, muzzle flashes, and VFX helpers.
        /// </summary>
        public static Renderer[] CollectActorRenderers(Transform actorRoot, List<Renderer> scratch = null)
        {
            if (actorRoot == null)
                return System.Array.Empty<Renderer>();

            List<Renderer> list = scratch ?? new List<Renderer>(16);
            list.Clear();
            Renderer[] candidates = actorRoot.GetComponentsInChildren<Renderer>(includeInactive: false);
            for (int i = 0; i < candidates.Length; i++)
            {
                if (ShouldIncludeActorRenderer(candidates[i]))
                {
                    list.Add(candidates[i]);
                }
            }
            return list.Count > 0 ? list.ToArray() : System.Array.Empty<Renderer>();
        }

        /// <summary>
        /// Filters renderers for the dual-actor silhouette pass: preserves body, armor, hair, clothes,
        /// cloak, chassis, and weapons while rejecting shadows, rings, lasers, hitboxes, and VFX helpers.
        /// </summary>
        public static bool ShouldIncludeActorRenderer(Renderer r)
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy)
                return false;

            if (r is not SkinnedMeshRenderer && r is not MeshRenderer)
                return false;

            string objName = r.gameObject.name;
            if (!string.IsNullOrEmpty(objName))
            {
                string lower = objName.ToLowerInvariant();
                if (lower.Contains("shadow") ||
                    lower.Contains("hitbox") ||
                    lower.Contains("debug") ||
                    lower.Contains("wireframe") ||
                    lower.Contains("vfx") ||
                    lower.Contains("trail") ||
                    lower.Contains("targetring") ||
                    lower.Contains("impactring") ||
                    lower.Contains("muzzleflash") ||
                    lower.Contains("telegraph") ||
                    lower.Contains("laser") ||
                    lower.Contains("chargecluster") ||
                    lower.Contains("rift") ||
                    lower.Contains("dust") ||
                    lower.Contains("smear"))
                {
                    return false;
                }
            }

            Material mat = r.sharedMaterial;
            if (mat != null && mat.shader != null)
            {
                string shaderName = mat.shader.name;
                if (!string.IsNullOrEmpty(shaderName))
                {
                    string lowerShader = shaderName.ToLowerInvariant();
                    if (lowerShader.Contains("shadow") ||
                        lowerShader.Contains("wireframe") ||
                        lowerShader.Contains("debug") ||
                        lowerShader.Contains("particle") ||
                        lowerShader.Contains("dust") ||
                        lowerShader.Contains("afterimage"))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        public static Vector3 SafeClosestPoint(Collider col, Vector3 point)
        {
            if (col == null) return point;
            if (col is BoxCollider || col is SphereCollider || col is CapsuleCollider ||
                (col is MeshCollider mc && mc.convex))
            {
                return col.ClosestPoint(point);
            }
            return col.bounds.ClosestPoint(point);
        }

        private static bool TryComputeRendererBounds(Renderer[] renderers, out Bounds combined)
        {
            combined = default;
            if (renderers == null || renderers.Length == 0)
                return false;

            bool initialized = false;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                if (!initialized)
                {
                    combined = r.bounds;
                    initialized = true;
                }
                else
                {
                    combined.Encapsulate(r.bounds);
                }
            }
            return initialized;
        }

        private static Vector3 ClosestPointOnSegment(Vector3 a, Vector3 b, Vector3 p)
        {
            Vector3 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq <= 1e-6f) return a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / lenSq);
            return a + ab * t;
        }

        private static float EstimateBoundsRadius(in Bounds b)
        {
            Vector3 e = b.extents;
            float horiz = Mathf.Max(e.x, e.z);
            return Mathf.Max(horiz, e.y * 0.65f);
        }
    }
}
