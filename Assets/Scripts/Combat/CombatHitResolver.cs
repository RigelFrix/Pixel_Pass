using System.Collections.Generic;
using UnityEngine;

namespace EtherealStar.Combat
{
    /// <summary>
    /// Single combat validation &amp; damage resolution authority separating combat truth from VFX presentation.
    /// Resolves child colliders to their canonical root entity, enforces alive/faction/friendly-fire/
    /// invulnerability/dodge/per-swing deduplication rules, snapshots target aim/bounds BEFORE damage/death
    /// (preserving killing blows), applies damage and recoil, and returns a snapshotted <see cref="CombatHitResult"/>.
    /// </summary>
    public static class CombatHitResolver
    {
        public static bool TryResolveColliderHit(
            Collider candidateCollider,
            Transform attackerRoot,
            CombatFaction attackerFaction,
            int swingId,
            Vector3 hitPoint,
            Vector3 hitNormal,
            Vector3 attackDirection,
            float rawDamage,
            float impulseStrength,
            float hitstopSec,
            bool isCrit,
            bool forceHeavyStagger,
            bool allowFriendlyFire,
            HashSet<int> hitTargetIdsThisSwing,
            out CombatHitResult result)
        {
            result = default;
            if (candidateCollider == null)
            {
                result.Outcome = CombatHitOutcome.Miss;
                return false;
            }

            if (attackerRoot != null &&
                (candidateCollider.transform == attackerRoot || candidateCollider.transform.IsChildOf(attackerRoot)))
            {
                result.Outcome = CombatHitOutcome.FriendlyRejected;
                return false;
            }

            // 1. Resolve child collider up to its single canonical damageable root entity
            ICombatTarget combatTarget = candidateCollider.GetComponentInParent<ICombatTarget>();
            ICombatImpactReceiver impactReceiver = null;
            Transform targetRoot = null;

            if (combatTarget != null)
            {
                targetRoot = combatTarget.TargetRoot;
                impactReceiver = targetRoot != null ? targetRoot.GetComponent<ICombatImpactReceiver>() : null;
            }
            else
            {
                impactReceiver = candidateCollider.GetComponentInParent<ICombatImpactReceiver>();
                if (impactReceiver is Component recComp)
                {
                    targetRoot = recComp.transform;
                }
            }

            // Non-damageable environment, walls, static props, or trigger volumes -> reject!
            if (targetRoot == null || (combatTarget == null && impactReceiver == null))
            {
                result.Outcome = CombatHitOutcome.NonDamageableRejected;
                return false;
            }

            if (attackerRoot != null && (targetRoot == attackerRoot || targetRoot.IsChildOf(attackerRoot)))
            {
                result.Outcome = CombatHitOutcome.FriendlyRejected;
                return false;
            }

            return TryResolveTargetHit(
                targetRoot: targetRoot,
                combatTarget: combatTarget,
                impactReceiver: impactReceiver,
                hitCollider: candidateCollider,
                attackerRoot: attackerRoot,
                attackerFaction: attackerFaction,
                swingId: swingId,
                hitPoint: hitPoint,
                hitNormal: hitNormal,
                attackDirection: attackDirection,
                rawDamage: rawDamage,
                impulseStrength: impulseStrength,
                hitstopSec: hitstopSec,
                isCrit: isCrit,
                forceHeavyStagger: forceHeavyStagger,
                allowFriendlyFire: allowFriendlyFire,
                hitTargetIdsThisSwing: hitTargetIdsThisSwing,
                out result);
        }

        /// <summary>
        /// Canonical target validation &amp; damage resolution shared by both collider-based player combat
        /// and hurtbox/collider-based NPC combat so both paths enforce identical alive, faction, dodge,
        /// invulnerability, per-swing deduplication, pre-death snapshotting, and contact-geometry preservation.
        /// </summary>
        public static bool TryResolveTargetHit(
            Transform targetRoot,
            ICombatTarget combatTarget,
            ICombatImpactReceiver impactReceiver,
            Collider hitCollider,
            Transform attackerRoot,
            CombatFaction attackerFaction,
            int swingId,
            Vector3 hitPoint,
            Vector3 hitNormal,
            Vector3 attackDirection,
            float rawDamage,
            float impulseStrength,
            float hitstopSec,
            bool isCrit,
            bool forceHeavyStagger,
            bool allowFriendlyFire,
            HashSet<int> hitTargetIdsThisSwing,
            out CombatHitResult result,
            bool allowLegacyTargetWithoutContracts = false)
        {
            result = default;
            if (targetRoot == null)
            {
                result.Outcome = CombatHitOutcome.Miss;
                return false;
            }

            if (attackerRoot != null && (targetRoot == attackerRoot || targetRoot.IsChildOf(attackerRoot)))
            {
                result.Outcome = CombatHitOutcome.FriendlyRejected;
                return false;
            }

            if (!allowLegacyTargetWithoutContracts && combatTarget == null && impactReceiver == null)
            {
                result.Outcome = CombatHitOutcome.NonDamageableRejected;
                return false;
            }

            int targetId = combatTarget != null ? combatTarget.TargetId : targetRoot.gameObject.GetInstanceID();

            // 2. Per-swing target deduplication (one slash per root target per swingId, even with many child colliders)
            if (hitTargetIdsThisSwing != null && hitTargetIdsThisSwing.Contains(targetId))
            {
                result.TargetId = targetId;
                result.TargetRoot = targetRoot;
                result.Outcome = CombatHitOutcome.DuplicateRejected;
                return false;
            }

            // 3. Target validity rules: alive, faction/friendly-fire, invulnerable, dodging
            if (combatTarget != null)
            {
                if (!combatTarget.IsAlive)
                {
                    result.TargetId = targetId;
                    result.TargetRoot = targetRoot;
                    result.Outcome = CombatHitOutcome.DeadRejected;
                    return false;
                }

                if (!allowFriendlyFire &&
                    attackerFaction != CombatFaction.Neutral &&
                    combatTarget.Faction == attackerFaction)
                {
                    result.TargetId = targetId;
                    result.TargetRoot = targetRoot;
                    result.Outcome = CombatHitOutcome.FriendlyRejected;
                    return false;
                }

                if (combatTarget.IsDodging)
                {
                    result.TargetId = targetId;
                    result.TargetRoot = targetRoot;
                    result.Outcome = CombatHitOutcome.Dodged;
                    return false;
                }

                if (combatTarget.IsInvulnerable)
                {
                    result.TargetId = targetId;
                    result.TargetRoot = targetRoot;
                    result.Outcome = CombatHitOutcome.Invulnerable;
                    return false;
                }
            }

            // 4. Snapshot target aim point, radius, and sorting BEFORE damage/death (survives killing blow!)
            Vector3 snapAimPoint = ResolveTargetAimPoint(combatTarget, targetRoot, hitCollider);
            float snapRadius = ResolveTargetRadius(combatTarget, targetRoot, hitCollider);
            SnapshotSorting(targetRoot, out int sortingLayerId, out int sortingOrder);

            Vector3 resolvedAttackDir = attackDirection.sqrMagnitude > 1e-5f
                ? attackDirection.normalized
                : (snapAimPoint - (attackerRoot != null ? attackerRoot.position : hitPoint)).normalized;
            if (resolvedAttackDir.sqrMagnitude < 1e-5f) resolvedAttackDir = Vector3.forward;

            Vector3 snapNormal = hitNormal.sqrMagnitude > 1e-5f ? hitNormal.normalized : -resolvedAttackDir;

            // 5. Apply damage through target contract (or fallback to impact receiver for legacy boss/NPC/dummy without CombatTargetEntity)
            float damageDealt = 0f;
            float shieldDamageDealt = 0f;
            bool wasBlocked = false;
            bool wasKillingBlow = false;
            bool damageAccepted = true;

            if (combatTarget != null)
            {
                damageAccepted = combatTarget.TryApplyDamage(
                    rawDamage,
                    isCrit,
                    out damageDealt,
                    out shieldDamageDealt,
                    out wasBlocked,
                    out wasKillingBlow);
            }
            else
            {
                damageDealt = Mathf.Max(0f, rawDamage);
            }

            if (wasBlocked)
            {
                hitTargetIdsThisSwing?.Add(targetId);
                result = new CombatHitResult
                {
                    SwingId = swingId,
                    AttackerId = attackerRoot != null ? attackerRoot.gameObject.GetInstanceID() : 0,
                    TargetId = targetId,
                    AttackerRoot = attackerRoot,
                    TargetRoot = targetRoot,
                    Outcome = CombatHitOutcome.Blocked,
                    Accepted = false,
                    HitPoint = hitPoint,
                    TargetAimPoint = snapAimPoint,
                    HitNormal = snapNormal,
                    AttackDirection = resolvedAttackDir,
                    IsCrit = isCrit,
                    DamageDealt = 0f,
                    ShieldDamageDealt = 0f,
                    WasBlocked = true,
                    WasKillingBlow = false,
                    TargetRadius = snapRadius,
                    SortingLayerId = sortingLayerId,
                    SortingOrder = sortingOrder
                };
                return false;
            }

            if (!damageAccepted)
            {
                result.TargetId = targetId;
                result.TargetRoot = targetRoot;
                result.Outcome = CombatHitOutcome.Invulnerable;
                return false;
            }

            // 6. Dispatch physical recoil/stagger reaction to receiver if still active
            CombatImpactReactionReport reactionReport = default;
            bool receiverAccepted = true;
            if (impactReceiver != null)
            {
                var impactHit = new CombatImpactHit
                {
                    ContactWorldPos = hitPoint,
                    SurfaceNormal = snapNormal,
                    ImpactDirection = resolvedAttackDir,
                    AttackerWorldPos = attackerRoot != null ? attackerRoot.position : hitPoint - resolvedAttackDir,
                    ImpulseStrength = impulseStrength,
                    HitstopSec = hitstopSec,
                    AttackerRoot = attackerRoot,
                    ForceHeavyStaggerOverride = forceHeavyStagger,
                    SwingId = swingId,
                    Damage = rawDamage,
                    IsCrit = isCrit,
                    AttackerFaction = attackerFaction,
                    AllowFriendlyFire = allowFriendlyFire
                };
                reactionReport = impactReceiver.ReceiveCombatImpact(in impactHit);
                receiverAccepted = reactionReport.Accepted;
                if (reactionReport.WasBlocked) wasBlocked = true;
                if (reactionReport.DamageDealt > 0f && combatTarget == null) damageDealt = reactionReport.DamageDealt;
                if (reactionReport.ShieldDamageDealt > 0f && combatTarget == null) shieldDamageDealt = reactionReport.ShieldDamageDealt;
                if (reactionReport.WasKillingBlow) wasKillingBlow = true;
            }

            if (!receiverAccepted || wasBlocked)
            {
                hitTargetIdsThisSwing?.Add(targetId);
                result = new CombatHitResult
                {
                    SwingId = swingId,
                    AttackerId = attackerRoot != null ? attackerRoot.gameObject.GetInstanceID() : 0,
                    TargetId = targetId,
                    AttackerRoot = attackerRoot,
                    TargetRoot = targetRoot,
                    Outcome = wasBlocked ? CombatHitOutcome.Blocked : CombatHitOutcome.Invulnerable,
                    Accepted = false,
                    HitPoint = hitPoint,
                    TargetAimPoint = snapAimPoint,
                    HitNormal = snapNormal,
                    AttackDirection = resolvedAttackDir,
                    IsCrit = isCrit,
                    DamageDealt = 0f,
                    ShieldDamageDealt = 0f,
                    WasBlocked = wasBlocked,
                    WasKillingBlow = false,
                    TargetRadius = snapRadius,
                    SortingLayerId = sortingLayerId,
                    SortingOrder = sortingOrder,
                    ReactionReport = reactionReport
                };
                return false;
            }

            hitTargetIdsThisSwing?.Add(targetId);

            result = new CombatHitResult
            {
                SwingId = swingId,
                AttackerId = attackerRoot != null ? attackerRoot.gameObject.GetInstanceID() : 0,
                TargetId = targetId,
                AttackerRoot = attackerRoot,
                TargetRoot = targetRoot,
                Outcome = CombatHitOutcome.Hit,
                Accepted = true,
                HitPoint = hitPoint,
                TargetAimPoint = snapAimPoint,
                HitNormal = snapNormal,
                AttackDirection = resolvedAttackDir,
                IsCrit = isCrit,
                DamageDealt = damageDealt,
                ShieldDamageDealt = shieldDamageDealt,
                WasBlocked = false,
                WasKillingBlow = wasKillingBlow,
                TargetRadius = snapRadius,
                SortingLayerId = sortingLayerId,
                SortingOrder = sortingOrder,
                ReactionReport = reactionReport
            };
            return true;
        }

        private static Vector3 ResolveTargetAimPoint(ICombatTarget combatTarget, Transform targetRoot, Collider hitCol)
        {
            if (combatTarget != null) return combatTarget.AimPointWorld;
            if (targetRoot != null)
            {
                Transform lockFocus = targetRoot.Find("LockOnFocus");
                if (lockFocus != null) return lockFocus.position;
                CapsuleCollider cc = targetRoot.GetComponent<CapsuleCollider>();
                if (cc != null) return targetRoot.TransformPoint(cc.center + Vector3.up * (cc.height * 0.10f));
            }
            return hitCol != null ? hitCol.bounds.center : (targetRoot != null ? targetRoot.position + Vector3.up * 1.1f : Vector3.zero);
        }

        private static float ResolveTargetRadius(ICombatTarget combatTarget, Transform targetRoot, Collider hitCol)
        {
            if (combatTarget != null) return combatTarget.TargetRadius;
            if (targetRoot != null)
            {
                CapsuleCollider cc = targetRoot.GetComponent<CapsuleCollider>();
                if (cc != null) return Mathf.Max(cc.radius * targetRoot.lossyScale.x, cc.height * 0.35f * targetRoot.lossyScale.y);
            }
            if (hitCol != null)
            {
                Vector3 ext = hitCol.bounds.extents;
                return Mathf.Max(0.35f, Mathf.Max(ext.x, Mathf.Max(ext.y * 0.65f, ext.z)));
            }
            return 0.55f;
        }

        private static void SnapshotSorting(Transform targetRoot, out int sortingLayerId, out int sortingOrder)
        {
            sortingLayerId = 0;
            sortingOrder = 0;
            if (targetRoot == null) return;
            Renderer r = targetRoot.GetComponentInChildren<Renderer>();
            if (r != null)
            {
                sortingLayerId = r.sortingLayerID;
                sortingOrder = r.sortingOrder;
            }
        }
    }
}
