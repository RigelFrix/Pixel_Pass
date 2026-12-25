using System;
using System.Collections.Generic;
using EtherealStar.Combat;
using EtherealStar.Diagnostics;
using EtherealStar.Vfx;
using UnityEngine;
using UnityEngine.InputSystem;

namespace EtherealStar.DevGym
{
    /// <summary>
    /// Dev Gym test range for verifying world-space, hit-confirmed <see cref="SwordSlashVfx.PlayAtHit"/>
    /// across all target validity categories (valid enemy, friendly ally, invulnerable target,
    /// dead corpse, non-damageable environment wall, killing blow, 3-target multi-hit, whiff, and rapid pool hits).
    /// Every trigger routes strictly through <see cref="CombatHitResolver"/> -> <see cref="OnHitConfirmed"/> ->
    /// <see cref="SwordSlashVfx.PlayAtHit"/> (never bypassing combat validation).
    ///
    /// Play Mode shortcuts (hold Left Alt + number key):
    ///   Alt+1: Whiff (empty space)
    ///   Alt+2: Valid Hit
    ///   Alt+3: Crit Hit (gold arc, pale-white impact line)
    ///   Alt+4: Friendly Hit Attempt (rejected)
    ///   Alt+5: Invulnerable Hit Attempt (rejected)
    ///   Alt+6: Killing Blow (disables target; slash survives at snapshotted hit pos)
    ///   Alt+7: Multi-Target Hit (1 swing -> 3 valid enemies -> 3 slashes)
    ///   Alt+8: Rapid Hits (8 staggered alternating normal/crit + left/right hits)
    ///   Alt+9: Reset all test targets
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Dev Gym/Slash VFX Hit-Confirmed Test Range")]
    public sealed class SlashVfxTestRangeController : MonoBehaviour
    {
        [Header("VFX Presenter (Isolated Hit Slash)")]
        [SerializeField] private HitConfirmedSlashVfx hitSlashVfx;

        [Header("Test Targets (Auto-Wired by Setup Tool)")]
        [SerializeField] private Collider validEnemyCollider;
        [SerializeField] private Collider friendlyTargetCollider;
        [SerializeField] private Collider invulnerableTargetCollider;
        [SerializeField] private Collider deadTargetCollider;
        [SerializeField] private Collider environmentBlockCollider;
        [SerializeField] private Collider killingBlowEnemyCollider;
        [SerializeField] private Collider[] multiTargetEnemyColliders = Array.Empty<Collider>();
        [SerializeField] private Transform emptyWhiffPoint;

        private readonly HashSet<int> swingHitSet = new();
        private int nextTestSwingId = 1000;
        private int rapidRemaining;
        private float rapidCooldown;
        private bool rapidToggleSide;

        public event Action<CombatHitResult> OnHitConfirmed;

        public HitConfirmedSlashVfx HitSlashVfx => hitSlashVfx;

        public void Configure(
            HitConfirmedSlashVfx vfx,
            Collider validEnemy,
            Collider friendlyTarget,
            Collider invulnerableTarget,
            Collider deadTarget,
            Collider envBlock,
            Collider killingBlowEnemy,
            Collider[] multiEnemies,
            Transform whiffPt)
        {
            hitSlashVfx = vfx;
            validEnemyCollider = validEnemy;
            friendlyTargetCollider = friendlyTarget;
            invulnerableTargetCollider = invulnerableTarget;
            deadTargetCollider = deadTarget;
            environmentBlockCollider = envBlock;
            killingBlowEnemyCollider = killingBlowEnemy;
            multiTargetEnemyColliders = multiEnemies ?? Array.Empty<Collider>();
            emptyWhiffPoint = whiffPt;
        }

        private void Awake()
        {
            if (hitSlashVfx == null) hitSlashVfx = GetComponent<HitConfirmedSlashVfx>();
        }

        private void Update()
        {
            if (rapidRemaining > 0)
            {
                rapidCooldown -= Time.deltaTime;
                if (rapidCooldown <= 0f)
                {
                    rapidCooldown = 0.08f;
                    rapidRemaining--;
                    rapidToggleSide = !rapidToggleSide;
                    ResolveSingleAttempt(
                        validEnemyCollider,
                        rawDamage: 10f,
                        isCrit: (rapidRemaining % 2) == 0,
                        fromRightSide: rapidToggleSide,
                        label: "RapidHit");
                    if (validEnemyCollider != null)
                    {
                        CombatTargetEntity e = validEnemyCollider.GetComponentInParent<CombatTargetEntity>();
                        if (e != null && e.CurrentHealth < 30f) e.ResetState();
                    }
                }
            }

            Keyboard kb = Keyboard.current;
            if (kb == null || !kb.leftAltKey.isPressed) return;

            if (kb.digit1Key.wasPressedThisFrame) TriggerWhiff();
            else if (kb.digit2Key.wasPressedThisFrame) TriggerValidHit();
            else if (kb.digit3Key.wasPressedThisFrame) TriggerCritHit();
            else if (kb.digit4Key.wasPressedThisFrame) TriggerFriendlyHitAttempt();
            else if (kb.digit5Key.wasPressedThisFrame) TriggerInvulnerableHitAttempt();
            else if (kb.digit6Key.wasPressedThisFrame) TriggerKillingBlow();
            else if (kb.digit7Key.wasPressedThisFrame) TriggerMultiTargetHit();
            else if (kb.digit8Key.wasPressedThisFrame) TriggerRapidHits();
            else if (kb.digit9Key.wasPressedThisFrame) ResetAllTargets();
        }

        [ContextMenu("Test 1: Whiff (Empty Space)")]
        public bool TriggerWhiff()
        {
            swingHitSet.Clear();
            int swingId = ++nextTestSwingId;
            Vector3 pt = emptyWhiffPoint != null ? emptyWhiffPoint.position : transform.position + Vector3.forward * 2f;
            bool hit = CombatHitResolver.TryResolveColliderHit(
                null, transform, CombatFaction.Player, swingId, pt, Vector3.back, Vector3.right,
                25f, 1.0f, 0.04f, false, false, false, swingHitSet, out _);
            DevLog.Action("SlashTestRange", "Whiff", $"swing={swingId} accepted={hit}");
            return hit;
        }

        [ContextMenu("Test 2: Valid Enemy Hit")]
        public bool TriggerValidHit() => ResolveSingleAttempt(validEnemyCollider, 25f, isCrit: false, fromRightSide: false, "ValidHit");

        [ContextMenu("Test 3: Crit Valid Hit")]
        public bool TriggerCritHit() => ResolveSingleAttempt(validEnemyCollider, 45f, isCrit: true, fromRightSide: false, "CritHit");

        [ContextMenu("Test 4: Friendly Target Attempt")]
        public bool TriggerFriendlyHitAttempt() => ResolveSingleAttempt(friendlyTargetCollider, 25f, isCrit: false, fromRightSide: false, "FriendlyAttempt");

        [ContextMenu("Test 5: Invulnerable Target Attempt")]
        public bool TriggerInvulnerableHitAttempt() => ResolveSingleAttempt(invulnerableTargetCollider, 25f, isCrit: false, fromRightSide: false, "InvulnAttempt");

        [ContextMenu("Test 6: Dead Target Attempt")]
        public bool TriggerDeadHitAttempt() => ResolveSingleAttempt(deadTargetCollider, 25f, isCrit: false, fromRightSide: false, "DeadAttempt");

        [ContextMenu("Test 7: Environment Wall Attempt")]
        public bool TriggerEnvironmentHitAttempt() => ResolveSingleAttempt(environmentBlockCollider, 25f, isCrit: false, fromRightSide: false, "EnvWallAttempt");

        [ContextMenu("Test 8: Killing Blow")]
        public bool TriggerKillingBlow()
        {
            if (killingBlowEnemyCollider != null)
            {
                CombatTargetEntity e = killingBlowEnemyCollider.GetComponentInParent<CombatTargetEntity>();
                if (e != null && !e.IsAlive) e.ResetState();
            }
            return ResolveSingleAttempt(killingBlowEnemyCollider, 999f, isCrit: true, fromRightSide: false, "KillingBlow");
        }

        [ContextMenu("Test 9: Multi-Target Hit (1 Swing -> 3 Targets)")]
        public int TriggerMultiTargetHit()
        {
            swingHitSet.Clear();
            int swingId = ++nextTestSwingId;
            int spawned = 0;
            if (multiTargetEnemyColliders == null) return 0;

            for (int i = 0; i < multiTargetEnemyColliders.Length; i++)
            {
                Collider col = multiTargetEnemyColliders[i];
                if (col == null) continue;
                CombatTargetEntity e = col.GetComponentInParent<CombatTargetEntity>();
                if (e != null && !e.IsAlive) e.ResetState();

                Vector3 hitPt = col.bounds.center - Vector3.right * 0.25f;
                if (CombatHitResolver.TryResolveColliderHit(
                    col, transform, CombatFaction.Player, swingId,
                    hitPt, Vector3.left, Vector3.right,
                    25f, 1.0f, 0.04f, false, false, false, swingHitSet, out CombatHitResult res))
                {
                    DispatchHitConfirmed(in res);
                    spawned++;
                }
            }

            DevLog.Action("SlashTestRange", "MultiTargetHit", $"swing={swingId} targetsHit={spawned}");
            return spawned;
        }

        [ContextMenu("Test 10: Rapid Hits (8 Staggered)")]
        public void TriggerRapidHits()
        {
            rapidRemaining = 8;
            rapidCooldown = 0f;
        }

        [ContextMenu("Reset All Test Targets")]
        public void ResetAllTargets()
        {
            CombatTargetEntity[] all = GetComponentsInChildren<CombatTargetEntity>(true);
            for (int i = 0; i < all.Length; i++) all[i].ResetState();
            DevLog.Action("SlashTestRange", "ResetAll", $"count={all.Length}");
        }

        private bool ResolveSingleAttempt(Collider targetCol, float rawDamage, bool isCrit, bool fromRightSide, string label)
        {
            swingHitSet.Clear();
            int swingId = ++nextTestSwingId;
            Vector3 atkDir = fromRightSide ? -Vector3.right : Vector3.right;
            Camera cam = Camera.main;
            if (cam != null)
            {
                atkDir = fromRightSide ? -cam.transform.right : cam.transform.right;
            }
            Vector3 hitPt = targetCol != null ? targetCol.bounds.center - atkDir * 0.25f : transform.position;

            bool accepted = CombatHitResolver.TryResolveColliderHit(
                targetCol, transform, CombatFaction.Player, swingId,
                hitPt, -atkDir, atkDir,
                rawDamage, 1.0f, 0.04f, isCrit, false, false, swingHitSet, out CombatHitResult res);

            if (accepted)
            {
                DispatchHitConfirmed(in res);
            }

            DevLog.Action("SlashTestRange", label, $"swing={swingId} outcome={res.Outcome} accepted={accepted} kill={res.WasKillingBlow}");
            return accepted;
        }

        private void DispatchHitConfirmed(in CombatHitResult res)
        {
            OnHitConfirmed?.Invoke(res);
            if (hitSlashVfx == null) hitSlashVfx = GetComponent<HitConfirmedSlashVfx>();
            if (hitSlashVfx == null) return;

            var ctx = new SwordSlashHitContext
            {
                SwingId = res.SwingId,
                AttackerId = res.AttackerId,
                TargetId = res.TargetId,
                HitPoint = res.HitPoint,
                TargetAimPoint = res.TargetAimPoint,
                HitNormal = res.HitNormal,
                AttackDirection = res.AttackDirection,
                IsCrit = res.IsCrit,
                DamageDealt = res.DamageDealt,
                ShieldDamageDealt = res.ShieldDamageDealt,
                Accepted = res.Accepted,
                WasBlocked = res.WasBlocked,
                TargetRadius = res.TargetRadius,
                SortingLayerId = res.SortingLayerId,
                SortingOrder = res.SortingOrder
            };
            hitSlashVfx.PlayAtHit(in ctx);
        }
    }
}
