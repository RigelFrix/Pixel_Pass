using EtherealStar.CameraRig;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace EtherealStar.Combat
{
    public struct RawPlayerInputSnapshot
    {
        public bool PointerInsideScreen;
        public bool PointerOverUi;
        public bool RmbPressedThisFrame;
        public bool RmbHeld;
        public bool AltHeld;
        public bool LmbPressedThisFrame;
        public bool SecondaryParryPressedThisFrame;
        public bool WeaponTogglePressedThisFrame;
        public float MouseDeltaX;
    }

    public struct RoutedPlayerInputResult
    {
        public bool TriggerParry;
        public bool TriggerPrimaryAttack;
        public bool TriggerRmbDodge;
        public bool TriggerWeaponToggle;
        public bool OrbitStartedThisFrame;
        public bool OrbitActive;
        public float OrbitMouseDeltaX;
        public bool PointerDownConsumedByOrbit;
    }

    /// <summary>
    /// Centralized player input arbitrator eliminating competing RMB polling across camera orbit,
    /// weapon parry, and optional RMB dodge.
    ///
    /// Rules:
    /// - UNARMED: RMB = Camera Orbit (or optional RMB dodge if explicitly enabled); NO weapon parry.
    /// - ARMED:   RMB = immediate edge-triggered Precision Parry (zero click-release/drag delay);
    ///            Alt + RMB = Camera Orbit (never both); C = secondary parry; Alt released mid-drag
    ///            keeps the active orbit session alive until RMB release.
    /// - UI:      Pointer hovering UI blocks both RMB parry and RMB camera orbit (and LMB attack).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-540)]
    [AddComponentMenu("Ethereal Star/Combat/Player Input Router")]
    public sealed class PlayerInputRouter : MonoBehaviour, ICameraOrbitInputSource
    {
        [Header("References")]
        [SerializeField] private CharacterCombatStanceController stanceController;

        [Header("Arbitration Settings")]
        [Tooltip("Block pointer-driven parry, primary attack, and camera orbit while hovering Unity UI.")]
        [SerializeField] private bool blockPointerActionsOverUI = true;
        [Tooltip("Route Armed RMB press to edge-triggered precision weapon parry.")]
        [SerializeField] private bool enableRmbParry = true;
        [Tooltip("Optional keyboard secondary parry key (Armed only).")]
        [SerializeField] private Key secondaryParryKey = Key.C;
        [Tooltip("Enable keyboard weapon/discipline toggle (default Tab).")]
        [SerializeField] private bool enableWeaponToggle = true;
        [Tooltip("Keyboard key that equips/unequips the configured toggle weapon to switch between Unarmed Mobility and Armed Defense.")]
        [SerializeField] private Key weaponToggleKey = Key.Tab;
        [Tooltip("Optional legacy setting allowing RMB to trigger dodge while Unarmed. Disabled by default so Unarmed RMB cleanly orbits the camera.")]
        [SerializeField] private bool allowUnarmedRmbDodge = false;

        private bool orbitSessionActive;
        private bool hasLastStance;
        private CharacterCombatStance lastStance = CharacterCombatStance.Unarmed;
        private CameraOrbitRouteState currentOrbitState;
        private bool pendingParryPressed;
        private bool pendingPrimaryAttackPressed;
        private bool pendingRmbDodgePressed;
        private bool pendingWeaponTogglePressed;

        public bool IsActive => isActiveAndEnabled;
        public bool BlockPointerActionsOverUI { get => blockPointerActionsOverUI; set => blockPointerActionsOverUI = value; }
        public bool EnableRmbParry { get => enableRmbParry; set => enableRmbParry = value; }
        public Key SecondaryParryKey { get => secondaryParryKey; set => secondaryParryKey = value; }
        public bool EnableWeaponToggle { get => enableWeaponToggle; set => enableWeaponToggle = value; }
        public Key WeaponToggleKey { get => weaponToggleKey; set => weaponToggleKey = value; }
        public bool AllowUnarmedRmbDodge { get => allowUnarmedRmbDodge; set => allowUnarmedRmbDodge = value; }
        public bool IsOrbitSessionActive => orbitSessionActive;
        public CameraOrbitRouteState CurrentOrbitState => currentOrbitState;
        public CharacterCombatStanceController StanceController => stanceController;

        public void Configure(
            CharacterCombatStanceController stance,
            bool blockOverUI = true,
            bool useRmbParry = true,
            Key altParryKey = Key.C,
            bool unarmedRmbDodge = false,
            bool useWeaponToggle = true,
            Key toggleKey = Key.Tab)
        {
            if (stanceController != null)
            {
                stanceController.OnStanceChanged -= HandleStanceChanged;
            }

            stanceController = stance;
            blockPointerActionsOverUI = blockOverUI;
            enableRmbParry = useRmbParry;
            secondaryParryKey = altParryKey;
            allowUnarmedRmbDodge = unarmedRmbDodge;
            enableWeaponToggle = useWeaponToggle;
            weaponToggleKey = toggleKey;

            if (stanceController != null && isActiveAndEnabled)
            {
                stanceController.OnStanceChanged -= HandleStanceChanged;
                stanceController.OnStanceChanged += HandleStanceChanged;
            }
        }

        private void Awake()
        {
            ResolveReferences();
        }

        private void OnEnable()
        {
            ResolveReferences();
            if (stanceController != null)
            {
                stanceController.OnStanceChanged -= HandleStanceChanged;
                stanceController.OnStanceChanged += HandleStanceChanged;
            }
            CameraOrbitInputRegistry.Register(this);
        }

        private void OnDisable()
        {
            if (stanceController != null)
            {
                stanceController.OnStanceChanged -= HandleStanceChanged;
            }
            CameraOrbitInputRegistry.Unregister(this);
            ResetTransientState();
        }

        private void OnDestroy()
        {
            if (stanceController != null)
            {
                stanceController.OnStanceChanged -= HandleStanceChanged;
            }
            CameraOrbitInputRegistry.Unregister(this);
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
            {
                ResetTransientState();
            }
        }

        private void Update()
        {
            if (!Application.isFocused || Screen.width <= 0 || Screen.height <= 0)
            {
                ResetTransientState();
                return;
            }

            ResolveReferences();
            RawPlayerInputSnapshot snapshot = CaptureLiveInputSnapshot();
            StepRoutingWithLiveStance(in snapshot);
        }

        /// <summary>
        /// Executes the full live routing sequence: applies a keyboard weapon toggle (default Tab)
        /// through <see cref="CharacterCombatStanceController.TryToggleWeapon"/> BEFORE arbitrating
        /// same-frame RMB/LMB/orbit inputs so stance changes take effect with zero 1-frame lag.
        /// Unsafe transitions are rejected explicitly by the stance controller without queuing.
        /// </summary>
        public RoutedPlayerInputResult StepRoutingWithLiveStance(in RawPlayerInputSnapshot raw)
        {
            ResolveReferences();
            if (enableWeaponToggle && raw.WeaponTogglePressedThisFrame && stanceController != null)
            {
                stanceController.TryToggleWeapon();
            }

            CharacterCombatStance stance = stanceController != null
                ? stanceController.CurrentStance
                : CharacterCombatStance.Unarmed;
            return StepRouting(in raw, stance);
        }

        public CameraOrbitRouteState EvaluateCameraOrbit()
        {
            return currentOrbitState;
        }

        public bool ConsumeParryPressed()
        {
            if (!pendingParryPressed) return false;
            pendingParryPressed = false;
            return true;
        }

        public bool ConsumePrimaryAttackPressed()
        {
            if (!pendingPrimaryAttackPressed) return false;
            pendingPrimaryAttackPressed = false;
            return true;
        }

        public bool ConsumeRmbDodgePressed()
        {
            if (!pendingRmbDodgePressed) return false;
            pendingRmbDodgePressed = false;
            return true;
        }

        public bool ConsumeWeaponTogglePressed()
        {
            if (!pendingWeaponTogglePressed) return false;
            pendingWeaponTogglePressed = false;
            return true;
        }

        /// <summary>
        /// Deterministic per-frame arbitration entry point used by both Update and EditMode tests.
        /// </summary>
        public RoutedPlayerInputResult StepRouting(in RawPlayerInputSnapshot raw, CharacterCombatStance stance)
        {
            if (hasLastStance && lastStance == CharacterCombatStance.Unarmed && stance == CharacterCombatStance.Armed)
            {
                // Never carry an Unarmed RMB orbit drag across into Armed stance.
                orbitSessionActive = false;
            }
            lastStance = stance;
            hasLastStance = true;

            RoutedPlayerInputResult result = Arbitrate(
                in raw,
                stance,
                ref orbitSessionActive,
                blockPointerActionsOverUI,
                enableRmbParry,
                allowUnarmedRmbDodge);

            pendingParryPressed = result.TriggerParry;
            pendingPrimaryAttackPressed = result.TriggerPrimaryAttack;
            pendingRmbDodgePressed = result.TriggerRmbDodge;
            pendingWeaponTogglePressed = enableWeaponToggle && result.TriggerWeaponToggle;

            bool blockedByUi = blockPointerActionsOverUI && raw.PointerOverUi;
            currentOrbitState = new CameraOrbitRouteState(
                canOrbitThisFrame: raw.PointerInsideScreen && !blockedByUi,
                startedThisFrame: result.OrbitStartedThisFrame,
                isOrbitActive: result.OrbitActive,
                mouseDeltaX: result.OrbitMouseDeltaX,
                consumedPointerDown: result.PointerDownConsumedByOrbit);

            return result;
        }

        /// <summary>
        /// Pure static arbitration logic with zero scene or InputSystem dependencies.
        /// </summary>
        public static RoutedPlayerInputResult Arbitrate(
            in RawPlayerInputSnapshot raw,
            CharacterCombatStance stance,
            ref bool orbitSessionActive,
            bool blockOverUI = true,
            bool enableRmbParry = true,
            bool allowUnarmedRmbDodge = false)
        {
            RoutedPlayerInputResult result = default;
            bool blockedByUi = blockOverUI && raw.PointerOverUi;

            if (!raw.RmbHeld && !raw.RmbPressedThisFrame)
            {
                orbitSessionActive = false;
            }

            result.TriggerPrimaryAttack = raw.LmbPressedThisFrame && !blockedByUi;
            result.TriggerWeaponToggle = raw.WeaponTogglePressedThisFrame;

            if (stance == CharacterCombatStance.Armed)
            {
                // Keyboard secondary parry (C) works strictly in Armed stance.
                if (raw.SecondaryParryPressedThisFrame)
                {
                    result.TriggerParry = true;
                }

                if (raw.RmbPressedThisFrame)
                {
                    if (!blockedByUi && raw.PointerInsideScreen)
                    {
                        if (raw.AltHeld)
                        {
                            orbitSessionActive = true;
                            result.OrbitStartedThisFrame = true;
                            result.PointerDownConsumedByOrbit = true;
                        }
                        else if (enableRmbParry)
                        {
                            result.TriggerParry = true;
                            orbitSessionActive = false;
                        }
                        else
                        {
                            orbitSessionActive = true;
                            result.OrbitStartedThisFrame = true;
                            result.PointerDownConsumedByOrbit = true;
                        }
                    }
                    else
                    {
                        orbitSessionActive = false;
                    }
                }
            }
            else
            {
                // Unarmed: weapon parry is strictly disabled (both RMB and secondary key).
                if (raw.RmbPressedThisFrame)
                {
                    if (!blockedByUi && raw.PointerInsideScreen)
                    {
                        if (allowUnarmedRmbDodge)
                        {
                            result.TriggerRmbDodge = true;
                            orbitSessionActive = false;
                        }
                        else
                        {
                            orbitSessionActive = true;
                            result.OrbitStartedThisFrame = true;
                            result.PointerDownConsumedByOrbit = true;
                        }
                    }
                    else
                    {
                        orbitSessionActive = false;
                    }
                }
            }

            // Once an orbit session has started cleanly, keep it alive until RMB release
            // (so releasing Alt mid-drag during Armed orbit never snaps or drops the camera).
            if (orbitSessionActive && raw.RmbHeld)
            {
                result.OrbitActive = true;
                result.OrbitMouseDeltaX = raw.MouseDeltaX;
            }

            return result;
        }

        public void ResetTransientState()
        {
            orbitSessionActive = false;
            pendingParryPressed = false;
            pendingPrimaryAttackPressed = false;
            pendingRmbDodgePressed = false;
            pendingWeaponTogglePressed = false;
            currentOrbitState = default;
        }

        private void HandleStanceChanged(CharacterCombatStance prev, CharacterCombatStance next)
        {
            if (prev == CharacterCombatStance.Unarmed && next == CharacterCombatStance.Armed)
            {
                orbitSessionActive = false;
                currentOrbitState = default;
            }
            pendingParryPressed = false;
            pendingRmbDodgePressed = false;
            lastStance = next;
            hasLastStance = true;
        }

        private void ResolveReferences()
        {
            if (stanceController == null)
            {
                stanceController = GetComponent<CharacterCombatStanceController>();
            }
        }

        private RawPlayerInputSnapshot CaptureLiveInputSnapshot()
        {
            Mouse mouse = Mouse.current;
            Keyboard kb = Keyboard.current;

            bool pointerOverUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            bool altHeld = kb != null && (kb.leftAltKey.isPressed || kb.rightAltKey.isPressed);
            bool secondaryParryPressed = secondaryParryKey != Key.None && kb != null && kb[secondaryParryKey].wasPressedThisFrame;
            bool weaponTogglePressed = enableWeaponToggle && weaponToggleKey != Key.None && kb != null && kb[weaponToggleKey].wasPressedThisFrame;

            if (mouse == null)
            {
                return new RawPlayerInputSnapshot
                {
                    PointerOverUi = pointerOverUi,
                    AltHeld = altHeld,
                    SecondaryParryPressedThisFrame = secondaryParryPressed,
                    WeaponTogglePressedThisFrame = weaponTogglePressed
                };
            }

            Vector2 pos = mouse.position.ReadValue();
            bool insideScreen =
                pos.x >= 0f && pos.x <= Screen.width &&
                pos.y >= 0f && pos.y <= Screen.height;

            return new RawPlayerInputSnapshot
            {
                PointerInsideScreen = insideScreen,
                PointerOverUi = pointerOverUi,
                RmbPressedThisFrame = mouse.rightButton.wasPressedThisFrame,
                RmbHeld = mouse.rightButton.isPressed,
                AltHeld = altHeld,
                LmbPressedThisFrame = mouse.leftButton.wasPressedThisFrame,
                SecondaryParryPressedThisFrame = secondaryParryPressed,
                WeaponTogglePressedThisFrame = weaponTogglePressed,
                MouseDeltaX = mouse.delta.ReadValue().x
            };
        }
    }
}
