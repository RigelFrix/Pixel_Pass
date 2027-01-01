using System;
using EtherealStar.CameraRig;
using EtherealStar.Diagnostics;
using EtherealStar.Locomotion;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace EtherealStar.Combat
{
    public enum ParryPhase
    {
        Ready = 0,
        PerfectWindow = 1,
        LateGuardWindow = 2,
        DeflectedSuccess = 3,
        LateGuardRecoil = 4,
        WhiffRecovery = 5
    }

    /// <summary>
    /// Sekiro-inspired precision parry and deflection controller implementing <see cref="ICombatDeflectableReceiver"/>.
    /// Deflection is strictly edge-triggered (no continuous hold-to-block immunity), applies anti-spam
    /// window decay on repeated whiffs, resolves synchronously during real incoming enemy contact,
    /// triggers blade-to-blade sparks/audio/hitstop, notifies the attacker via <see cref="ICombatDeflectableAttacker"/>,
    /// and preserves fluid player control for multi-hit re-parries or immediate counter-slashes.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(128)]
    [AddComponentMenu("Ethereal Star/Combat/Character Parry Controller")]
    public sealed class CharacterParryController : MonoBehaviour, ICombatDeflectableReceiver
    {
        [Header("Configuration & References")]
        [SerializeField] private ParryConfig config;
        [SerializeField] private CharacterEquipmentController equipment;
        [SerializeField] private CharacterCombatStanceController stanceController;
        [SerializeField] private PlayerInputRouter inputRouter;
        [SerializeField] private ParryDeflectionFeedbackVfx feedbackVfx;
        private CharacterLocomotionController locomotion;

        [Header("Parry Inputs (Tap Timing — Not Hold-to-Block)")]
        [Tooltip("Primary Sekiro parry button: Right Mouse Button (edge-triggered tap).")]
        [SerializeField] private bool useRightMouseButton = true;
        [Tooltip("Optional keyboard secondary parry key.")]
        [SerializeField] private Key secondaryParryKey = Key.C;

        private ParryPhase phase = ParryPhase.Ready;
        private float phaseTimer;
        private float activePerfectWindowSec = 0.22f;
        private int consecutiveWhiffCount;
        private float timeSinceLastParryPress = 99f;
        private bool lastDeflectWasHeavy;
        private Vector3 lastDeflectDir = Vector3.forward;
        private Vector3 defenderSlideVel;
        private float hitstopRemainingSec;
        private float savedTimeScale = 1f;
        private bool hitstopActive;
        private int totalPerfectDeflects;
        private int totalLateGuards;
        private string lastFeedbackBanner = string.Empty;
        private float feedbackBannerTimer;
        private GUIStyle bannerStyle;
        private bool initialized;
        private bool equipmentSubscribed;

        public event Action<ParryResolutionResult, IncomingAttackParryQuery> OnParryResolved;

        public ParryPhase Phase => phase;
        public ParryConfig Config => config;
        public bool IsInPerfectDeflectWindow => phase == ParryPhase.PerfectWindow;
        public bool IsInLateGuardWindow => phase == ParryPhase.LateGuardWindow;
        public bool IsParryPoseActive =>
            phase == ParryPhase.PerfectWindow ||
            phase == ParryPhase.LateGuardWindow ||
            phase == ParryPhase.DeflectedSuccess ||
            phase == ParryPhase.LateGuardRecoil;
        public bool LastDeflectWasHeavy => lastDeflectWasHeavy;
        public float PhaseProgress01 => ComputePhaseProgress01();
        public bool CanCancelIntoCounterAttack =>
            (stanceController == null || stanceController.ActiveCapabilities.canDeflectCounter) &&
            phase == ParryPhase.DeflectedSuccess &&
            phaseTimer >= (config != null ? config.deflectCancelableAfterSec : 0.12f);
        public bool CanCancelIntoReParry =>
            phase == ParryPhase.Ready ||
            (phase == ParryPhase.DeflectedSuccess && phaseTimer >= (config != null ? config.deflectCancelableAfterSec * 0.75f : 0.09f));
        public float ActivePerfectWindowSec => activePerfectWindowSec;
        public int TotalPerfectDeflects => totalPerfectDeflects;
        public int TotalLateGuards => totalLateGuards;
        public bool IsHitstopActive => hitstopActive;

        public void Configure(
            ParryConfig parryConfig,
            CharacterEquipmentController equip,
            ParryDeflectionFeedbackVfx vfx = null,
            PlayerInputRouter router = null,
            CharacterCombatStanceController stance = null)
        {
            if (parryConfig != null) config = parryConfig;
            if (equip != null && equip != equipment)
            {
                UnsubscribeEquipment();
                equipment = equip;
            }
            if (vfx != null) feedbackVfx = vfx;
            if (router != null) inputRouter = router;
            if (stance != null) stanceController = stance;
            EnsureInitialized();
            SubscribeEquipment();
        }

        /// <summary>
        /// Deterministically clears any active parry/late-guard/recoil/hitstop state back to Ready.
        /// Invoked automatically on weapon unequip or stance departure so stale windows never linger.
        /// </summary>
        public void ForceResetToReady()
        {
            ClearHitstopIfActive();
            phase = ParryPhase.Ready;
            phaseTimer = 0f;
            defenderSlideVel = Vector3.zero;
            consecutiveWhiffCount = 0;
            activePerfectWindowSec = config != null ? config.perfectDeflectWindowSec : 0.22f;
            lastDeflectWasHeavy = false;
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            EnsureInitialized();
            SubscribeEquipment();
        }

        private void OnDisable()
        {
            UnsubscribeEquipment();
            ClearHitstopIfActive();
        }

        private void OnDestroy()
        {
            UnsubscribeEquipment();
            ClearHitstopIfActive();
        }

        public void EnsureInitialized()
        {
            if (initialized)
            {
                if (equipment == null) equipment = GetComponent<CharacterEquipmentController>();
                if (stanceController == null) stanceController = GetComponent<CharacterCombatStanceController>();
                if (inputRouter == null) inputRouter = GetComponent<PlayerInputRouter>();
                if (locomotion == null) locomotion = GetComponent<CharacterLocomotionController>();
                return;
            }
            if (config == null) config = ParryConfig.CreateRuntimeDefault();
            if (equipment == null) equipment = GetComponent<CharacterEquipmentController>();
            if (stanceController == null) stanceController = GetComponent<CharacterCombatStanceController>();
            if (inputRouter == null) inputRouter = GetComponent<PlayerInputRouter>();
            if (locomotion == null) locomotion = GetComponent<CharacterLocomotionController>();
            if (feedbackVfx == null)
            {
                feedbackVfx = GetComponent<ParryDeflectionFeedbackVfx>() ?? GetComponentInChildren<ParryDeflectionFeedbackVfx>(true);
                if (feedbackVfx == null)
                {
                    Transform rigChild = transform.Find("CombatVfxRig");
                    GameObject vfxHost = rigChild != null ? rigChild.gameObject : gameObject;
                    feedbackVfx = vfxHost.AddComponent<ParryDeflectionFeedbackVfx>();
                }
            }
            activePerfectWindowSec = config.perfectDeflectWindowSec;
            SubscribeEquipment();
            initialized = true;
        }

        private void SubscribeEquipment()
        {
            if (equipmentSubscribed || equipment == null) return;
            equipment.OnWeaponUnequipped += HandleWeaponUnequipped;
            equipmentSubscribed = true;
        }

        private void UnsubscribeEquipment()
        {
            if (!equipmentSubscribed || equipment == null)
            {
                equipmentSubscribed = false;
                return;
            }
            equipment.OnWeaponUnequipped -= HandleWeaponUnequipped;
            equipmentSubscribed = false;
        }

        private void HandleWeaponUnequipped(WeaponDefinition _)
        {
            ForceResetToReady();
        }

        private void Update()
        {
            EnsureInitialized();
            UpdateHitstop(Time.unscaledDeltaTime);

            bool shouldTriggerParry;
            if (inputRouter != null && inputRouter.isActiveAndEnabled)
            {
                shouldTriggerParry = inputRouter.ConsumeParryPressed();
            }
            else
            {
                bool armedAllowed = stanceController == null || stanceController.IsArmed;
                bool pointerOverUi = EventSystem.current?.IsPointerOverGameObject() ?? false;
                bool rmbPressed = armedAllowed && useRightMouseButton && !pointerOverUi &&
                                  Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame;
                bool keyPressed = armedAllowed && secondaryParryKey != Key.None &&
                                  Keyboard.current != null && Keyboard.current[secondaryParryKey].wasPressedThisFrame;
                shouldTriggerParry = rmbPressed || keyPressed;
            }

            if (shouldTriggerParry)
            {
                TryTriggerParry();
            }

            StepParry(Time.deltaTime);
        }

        /// <summary>
        /// Edge-triggered parry press. Enforces equipment requirement, recovery cooldown, and
        /// Sekiro-style anti-spam perfect window decay on rapid whiffed presses.
        /// </summary>
        public bool TryTriggerParry()
        {
            EnsureInitialized();

            if (stanceController != null && (!stanceController.IsArmed || !stanceController.ActiveCapabilities.canParry))
            {
                return false;
            }

            if (config.requireEquippedWeapon && (equipment == null || !equipment.HasEquippedWeapon))
            {
                return false;
            }

            if (!CanCancelIntoReParry)
            {
                return false;
            }

            if (locomotion != null && !locomotion.CanCancelLocomotionForParry())
            {
                return false;
            }

            // Anti-spam decay: pressing repeatedly after whiffs shrinks the perfect window
            if (phase == ParryPhase.DeflectedSuccess)
            {
                // Landing a real deflection immediately restores full precision window for multi-hit combos!
                consecutiveWhiffCount = 0;
            }
            else if (timeSinceLastParryPress < config.spamResetSec)
            {
                consecutiveWhiffCount = Mathf.Min(consecutiveWhiffCount + 1, 4);
            }
            else
            {
                consecutiveWhiffCount = 0;
            }

            float decayT = consecutiveWhiffCount / 3f;
            activePerfectWindowSec = Mathf.Lerp(config.perfectDeflectWindowSec, config.spamMinDeflectWindowSec, Mathf.Clamp01(decayT));

            phase = ParryPhase.PerfectWindow;
            phaseTimer = 0f;
            timeSinceLastParryPress = 0f;
            locomotion?.NotifyParryRaised();

            DevLog.Action("Parry", "Raise", $"actor={name} win={activePerfectWindowSec:F3}s whiffs={consecutiveWhiffCount}");
            return true;
        }

        /// <summary>
        /// Called synchronously by an enemy attack's actual hit resolution (<see cref="ICombatDeflectableReceiver"/>).
        /// </summary>
        public ParryResolutionResult EvaluateIncomingAttack(in IncomingAttackParryQuery query)
        {
            EnsureInitialized();

            ParryResolutionResult result = new()
            {
                Outcome = ParryOutcome.NotParrying,
                BladeContactWorldPos = query.ContactWorldPos,
                HitstopSec = 0f,
                AttackerInterrupted = false
            };

            // Must be actively inside a raised parry window (never grants passive hold immunity)
            if (phase != ParryPhase.PerfectWindow && phase != ParryPhase.LateGuardWindow)
            {
                return result;
            }

            // Compute exact visual blade-to-blade intersection midpoint
            Vector3 bladeContact = query.ContactWorldPos;
            if (equipment != null && equipment.TryGetActiveBladeSegment(out Vector3 b0, out Vector3 b1))
            {
                Vector3 defenderBladeMid = Vector3.Lerp(b0, b1, 0.55f);
                bladeContact = Vector3.Lerp(defenderBladeMid, query.ContactWorldPos, 0.45f);
            }
            result.BladeContactWorldPos = bladeContact;

            // Face attacker cleanly on contact so deflection silhouette aligns with incoming blade
            if (query.AttackerRoot != null)
            {
                Vector3 toAttacker = query.AttackerRoot.position - transform.position;
                toAttacker.y = 0f;
                if (toAttacker.sqrMagnitude > 1e-4f)
                {
                    lastDeflectDir = toAttacker.normalized;
                    transform.rotation = Quaternion.LookRotation(lastDeflectDir, Vector3.up);
                }
            }

            // 1. Perilous / Undeflectable attacks pierce parry cleanly!
            if (query.Deflectability == IncomingAttackDeflectability.PerilousUndeflectable)
            {
                phase = ParryPhase.WhiffRecovery;
                phaseTimer = 0f;
                result.Outcome = ParryOutcome.GuardBrokenPerilous;
                ShowBanner("UNDEFLECTABLE!", 0.55f);
                DevLog.Action("Parry", "GuardBrokenPerilous", $"attackId={query.AttackInstanceId}");
                OnParryResolved?.Invoke(result, query);
                return result;
            }

            // 2. PERFECT DEFLECT (Sekiro timing match!)
            if (phase == ParryPhase.PerfectWindow)
            {
                bool isHeavy = query.Deflectability == IncomingAttackDeflectability.HeavyDeflectable || query.ImpactStrength >= 1.25f;
                float hitstop = isHeavy ? config.heavyDeflectHitstopSec : config.normalDeflectHitstopSec;
                float weaponMul = equipment != null && equipment.EquippedWeapon != null
                    ? equipment.EquippedWeapon.parryPostureDamageMultiplier
                    : 1f;
                float postureDmg = (isHeavy ? config.heavyPostureDamage : config.normalPostureDamage) * weaponMul;
                float attackerPush = isHeavy ? config.attackerHeavyDeflectPushSpeed : config.attackerNormalDeflectPushSpeed;

                phase = ParryPhase.DeflectedSuccess;
                phaseTimer = 0f;
                consecutiveWhiffCount = 0;
                lastDeflectWasHeavy = isHeavy;
                totalPerfectDeflects++;

                if (isHeavy)
                {
                    defenderSlideVel = -lastDeflectDir * config.defenderHeavySlideBackSpeed;
                }

                // Trigger crisp Sekiro steel-clash visual, metallic audio, camera punch, and hitstop!
                if (Application.isPlaying)
                {
                    feedbackVfx?.PlayPerfectDeflect(bladeContact, query.AttackDirection, isHeavy);
                    CameraImpulseFeedback.Active?.AddVerticalImpact(isHeavy ? 0.085f : 0.052f);
                    TriggerHitstop(hitstop);
                }

                // Notify attacker immediately so its swing bounces/staggers instead of continuing through!
                if (query.Attacker != null)
                {
                    Vector3 pushDir = query.AttackerRoot != null
                        ? (query.AttackerRoot.position - transform.position)
                        : -query.AttackDirection;
                    pushDir.y = 0f;
                    if (pushDir.sqrMagnitude < 1e-4f) pushDir = transform.forward;
                    pushDir.Normalize();

                    var reaction = new DeflectionReactionPayload
                    {
                        DefenderRoot = transform,
                        ContactWorldPos = bladeContact,
                        DeflectPushDirection = pushDir,
                        IsHeavyDeflect = isHeavy,
                        PostureDamage = postureDmg,
                        HitstopSec = hitstop,
                        PushbackSpeed = attackerPush
                    };
                    query.Attacker.OnAttackDeflected(in reaction);
                    result.AttackerInterrupted = true;
                }

                result.Outcome = ParryOutcome.PerfectDeflect;
                result.HitstopSec = hitstop;
                ShowBanner(isHeavy ? "HEAVY DEFLECT!" : "DEFLECT!", 0.45f);
                DevLog.Action("Parry", "PerfectDeflect", $"attackId={query.AttackInstanceId} heavy={isHeavy} postureDmg={postureDmg:F2}");
                OnParryResolved?.Invoke(result, query);
                return result;
            }

            // 3. LATE / IMPERFECT GUARD (pressed too early — inside trailing guard grace, NO attacker stagger!)
            phase = ParryPhase.LateGuardRecoil;
            phaseTimer = 0f;
            totalLateGuards++;
            defenderSlideVel = -lastDeflectDir * config.defenderLateGuardPushSpeed;

            if (Application.isPlaying)
            {
                feedbackVfx?.PlayLateImperfectGuard(bladeContact, query.AttackDirection);
                CameraImpulseFeedback.Active?.AddVerticalImpact(0.032f);
            }

            result.Outcome = ParryOutcome.LateImperfectGuard;
            ShowBanner("LATE GUARD", 0.38f);
            DevLog.Action("Parry", "LateGuard", $"attackId={query.AttackInstanceId}");
            OnParryResolved?.Invoke(result, query);
            return result;
        }

        public void NotifyCounterAttackStarted()
        {
            if (phase == ParryPhase.DeflectedSuccess || phase == ParryPhase.PerfectWindow || phase == ParryPhase.LateGuardWindow)
            {
                phase = ParryPhase.Ready;
                phaseTimer = 0f;
            }
        }

        /// <summary>Deterministic simulation step (used by Update and EditMode unit tests).</summary>
        public void StepParry(float dt)
        {
            if (dt <= 0f) return;
            EnsureInitialized();

            timeSinceLastParryPress += dt;
            if (feedbackBannerTimer > 0f) feedbackBannerTimer = Mathf.Max(0f, feedbackBannerTimer - dt);

            // Grounded recoil slide on heavy deflection / late guard
            if (defenderSlideVel.sqrMagnitude > 1e-4f)
            {
                transform.position += defenderSlideVel * dt;
                defenderSlideVel *= Mathf.Exp(-9.5f * dt);
                if (defenderSlideVel.sqrMagnitude < 0.004f) defenderSlideVel = Vector3.zero;
            }

            if (phase == ParryPhase.Ready) return;

            phaseTimer += dt;

            switch (phase)
            {
                case ParryPhase.PerfectWindow:
                    if (phaseTimer >= activePerfectWindowSec)
                    {
                        phaseTimer -= activePerfectWindowSec;
                        phase = config.lateGuardWindowSec > 0.01f ? ParryPhase.LateGuardWindow : ParryPhase.WhiffRecovery;
                    }
                    break;

                case ParryPhase.LateGuardWindow:
                    if (phaseTimer >= config.lateGuardWindowSec)
                    {
                        phaseTimer = 0f;
                        phase = ParryPhase.WhiffRecovery;
                    }
                    break;

                case ParryPhase.DeflectedSuccess:
                    if (phaseTimer >= config.deflectPoseDurationSec)
                    {
                        phase = ParryPhase.Ready;
                        phaseTimer = 0f;
                    }
                    break;

                case ParryPhase.LateGuardRecoil:
                    if (phaseTimer >= 0.28f)
                    {
                        phase = ParryPhase.Ready;
                        phaseTimer = 0f;
                    }
                    break;

                case ParryPhase.WhiffRecovery:
                    if (phaseTimer >= config.whiffRecoverySec)
                    {
                        phase = ParryPhase.Ready;
                        phaseTimer = 0f;
                    }
                    break;
            }
        }

        private void TriggerHitstop(float durationSec)
        {
            if (durationSec <= 0.005f || !Application.isPlaying) return;
            if (!hitstopActive)
            {
                savedTimeScale = Time.timeScale > 0.05f ? Time.timeScale : 1f;
                Time.timeScale = 0.05f;
                hitstopActive = true;
            }
            hitstopRemainingSec = Mathf.Max(hitstopRemainingSec, durationSec);
        }

        private void UpdateHitstop(float unscaledDt)
        {
            if (!hitstopActive) return;
            hitstopRemainingSec -= unscaledDt;
            if (hitstopRemainingSec <= 0f)
            {
                ClearHitstopIfActive();
            }
        }

        private void ClearHitstopIfActive()
        {
            if (!hitstopActive) return;
            Time.timeScale = savedTimeScale > 0.05f ? savedTimeScale : 1f;
            hitstopActive = false;
            hitstopRemainingSec = 0f;
        }

        private float ComputePhaseProgress01()
        {
            if (config == null) return 0f;
            return phase switch
            {
                ParryPhase.PerfectWindow => Mathf.Clamp01(phaseTimer / Mathf.Max(0.05f, activePerfectWindowSec)),
                ParryPhase.LateGuardWindow => Mathf.Clamp01(phaseTimer / Mathf.Max(0.04f, config.lateGuardWindowSec)),
                ParryPhase.DeflectedSuccess => Mathf.Clamp01(phaseTimer / Mathf.Max(0.10f, config.deflectPoseDurationSec)),
                ParryPhase.LateGuardRecoil => Mathf.Clamp01(phaseTimer / 0.28f),
                ParryPhase.WhiffRecovery => Mathf.Clamp01(phaseTimer / Mathf.Max(0.05f, config.whiffRecoverySec)),
                _ => 0f
            };
        }

        private void ShowBanner(string label, float sec)
        {
            lastFeedbackBanner = label;
            feedbackBannerTimer = sec;
        }

        private void OnGUI()
        {
            if (!Application.isPlaying || feedbackBannerTimer <= 0f || string.IsNullOrEmpty(lastFeedbackBanner)) return;

            if (bannerStyle == null)
            {
                bannerStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 20,
                    fontStyle = FontStyle.Bold
                };
            }

            Color col = lastFeedbackBanner.Contains("DEFLECT") && !lastFeedbackBanner.Contains("UNDEFLECT")
                ? new Color(1.0f, 0.88f, 0.34f, Mathf.Clamp01(feedbackBannerTimer * 3f))
                : lastFeedbackBanner.Contains("UNDEFLECT")
                    ? new Color(1.0f, 0.34f, 0.28f, Mathf.Clamp01(feedbackBannerTimer * 3f))
                    : new Color(0.80f, 0.86f, 0.96f, Mathf.Clamp01(feedbackBannerTimer * 3f));

            bannerStyle.normal.textColor = col;
            Rect r = new(Screen.width * 0.5f - 140f, Screen.height * 0.24f, 280f, 36f);
            GUI.Label(r, lastFeedbackBanner, bannerStyle);
        }
    }
}
