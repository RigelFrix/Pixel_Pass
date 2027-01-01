using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace EtherealStar.CameraRig
{
    /// <summary>
    /// Central input reader for the migrated RigelFrix camera system (RMB orbit drag, gamepad orbit,
    /// mouse wheel zoom, two-finger touch pinch zoom, UI/focus/orbit-gated cursor peek, and MMB / T
    /// targeting triggers). Matches world-input.js: cursor peek starts inactive until the mouse
    /// actually moves inside the game viewport so Play Mode startup never starts off-center.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-520)]
    [AddComponentMenu("Ethereal Star/Camera/Camera Input Handler")]
    public sealed class CameraInputHandler : MonoBehaviour
    {
        [Header("Targeting Shortcuts")]
        [Tooltip("Keyboard shortcut to lock onto the target under the cursor (or screen center when cursor is inactive). RigelFrix default: T.")]
        [SerializeField] private Key lockOnKey = Key.T;

        [Tooltip("Ignore pointer clicks and wheel zoom while the pointer is hovering a UI element.")]
        [SerializeField] private bool blockPointerActionsOverUI = true;

        private InputSystem_Actions inputActions;
        private ICameraOrbitInputSource orbitInputSource;
        private bool isOrbitDragging;
        private bool isPinching;
        private float previousPinchDistance;
        private bool lastPointerWasTouch;
        private bool hasMouseMovedInGameView;

        public Key LockOnKey => lockOnKey;

        /// <summary>True while holding the right mouse button to orbit.</summary>
        public bool IsOrbitDragging => isOrbitDragging;

        /// <summary>Horizontal mouse drag delta in pixels for this frame while RMB is held.</summary>
        public float MouseOrbitDeltaX { get; private set; }

        /// <summary>Horizontal gamepad look stick input [-1..1] for this frame.</summary>
        public float GamepadOrbitInputX { get; private set; }

        /// <summary>Vertical mouse wheel scroll delta for this frame (positive = zoom in, negative = zoom out).</summary>
        public float WheelScrollDeltaY { get; private set; }

        /// <summary>True when a two-finger touch pinch updated zoom this frame.</summary>
        public bool HasPinchZoomThisFrame { get; private set; }

        /// <summary>Multiplicative pinch distance ratio (&gt; 1 = fingers spreading / zoom in, &lt; 1 = pinching / zoom out).</summary>
        public float PinchZoomRatio { get; private set; } = 1f;

        /// <summary>True when a desktop mouse pointer has moved inside the game viewport and is not blocked by touch or focus loss.</summary>
        public bool IsPointerOverGameView { get; private set; }

        /// <summary>True when the pointer is currently hovering a Unity UI element.</summary>
        public bool IsPointerOverUI { get; private set; }

        /// <summary>Mouse position in screen pixels.</summary>
        public Vector2 PointerScreenPosition { get; private set; }

        /// <summary>Normalized mouse position [0..1] across the viewport.</summary>
        public Vector2 NormalizedCursorPosition { get; private set; } = new Vector2(0.5f, 0.5f);

        /// <summary>Signed cursor bias [-1..1] around viewport center (X = right, Y = up).</summary>
        public Vector2 CursorViewportBias { get; private set; }

        /// <summary>Fired when the middle mouse button is pressed over the gameplay viewport (not UI).</summary>
        public event Action<Vector2> MiddleClickPressed;

        /// <summary>Fired when the keyboard lock-on shortcut is pressed.</summary>
        public event Action<Vector2> LockOnKeyPressed;

        private void Awake()
        {
            inputActions = new InputSystem_Actions();
        }

        private void OnEnable()
        {
            inputActions?.Player.Enable();
        }

        private void OnDisable()
        {
            inputActions?.Player.Disable();
            ClearTransientInput();
        }

        private void OnDestroy()
        {
            inputActions?.Dispose();
            inputActions = null;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
            {
                ClearTransientInput();
            }
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus)
            {
                ClearTransientInput();
            }
        }

        private void Update()
        {
            MouseOrbitDeltaX = 0f;
            GamepadOrbitInputX = 0f;
            WheelScrollDeltaY = 0f;
            HasPinchZoomThisFrame = false;
            PinchZoomRatio = 1f;

            if (!Application.isFocused || Screen.width <= 0 || Screen.height <= 0)
            {
                ClearTransientInput();
                return;
            }

            UpdateTouchPinch();
            UpdatePointerAndOrbit();
            UpdateGamepadOrbit();
            UpdateTargetingActions();
        }

        /// <summary>
        /// Explicitly binds an <see cref="ICameraOrbitInputSource"/> (typically PlayerInputRouter).
        /// Pass null to fall back to <see cref="CameraOrbitInputRegistry.Active"/> or raw RMB polling.
        /// </summary>
        public void SetOrbitInputSource(ICameraOrbitInputSource source)
        {
            orbitInputSource = source;
        }

        /// <summary>
        /// Applies a pre-routed orbit state snapshot directly (used by EditMode unit tests).
        /// </summary>
        public void ApplyRoutedOrbitForTest(in CameraOrbitRouteState routed)
        {
            isOrbitDragging = routed.IsOrbitActive;
            if (routed.StartedThisFrame || routed.ConsumedPointerDown)
            {
                hasMouseMovedInGameView = false;
            }
            MouseOrbitDeltaX = routed.IsOrbitActive ? routed.MouseDeltaX : 0f;
        }

        /// <summary>
        /// Evaluates whether subtle mouse cursor peek should be active this frame, matching
        /// RigelFrix's gating rules (mouse moved inside viewport, not touch, not over UI, not orbiting).
        /// </summary>
        public bool CanUseCursorPeek(bool recenterOverUI, bool recenterWhileOrbiting)
        {
            if (lastPointerWasTouch || !hasMouseMovedInGameView || !IsPointerOverGameView)
            {
                return false;
            }

            if (recenterOverUI && IsPointerOverUI)
            {
                return false;
            }

            if (recenterWhileOrbiting && isOrbitDragging)
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// Returns the screen point used for keyboard lock-on (current mouse position if active inside
        /// the game viewport, otherwise viewport center — mirroring RigelFrix getCursorLockPoint).
        /// </summary>
        public Vector2 GetCursorOrCenterScreenPoint()
        {
            if (!lastPointerWasTouch && hasMouseMovedInGameView && IsPointerOverGameView && !IsPointerOverUI)
            {
                return PointerScreenPosition;
            }

            return new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        }

        private void UpdateTouchPinch()
        {
            Touchscreen touchscreen = Touchscreen.current;
            if (touchscreen == null)
            {
                isPinching = false;
                return;
            }

            int activeCount = 0;
            Vector2 firstPos = Vector2.zero;
            Vector2 secondPos = Vector2.zero;

            var touches = touchscreen.touches;
            for (int i = 0; i < touches.Count; i++)
            {
                TouchControl touch = touches[i];
                if (!touch.press.isPressed)
                {
                    continue;
                }

                lastPointerWasTouch = true;
                hasMouseMovedInGameView = false;
                if (activeCount == 0)
                {
                    firstPos = touch.position.ReadValue();
                }
                else if (activeCount == 1)
                {
                    secondPos = touch.position.ReadValue();
                }

                activeCount++;
                if (activeCount >= 2)
                {
                    break;
                }
            }

            if (activeCount >= 2)
            {
                float distance = Mathf.Max(1f, Vector2.Distance(firstPos, secondPos));
                if (isPinching && previousPinchDistance > 0.5f)
                {
                    float ratio = distance / previousPinchDistance;
                    if (Mathf.Abs(ratio - 1f) > 0.0005f)
                    {
                        HasPinchZoomThisFrame = true;
                        PinchZoomRatio = ratio;
                    }
                }

                previousPinchDistance = distance;
                isPinching = true;
            }
            else
            {
                isPinching = false;
                previousPinchDistance = 0f;
            }
        }

        private void UpdatePointerAndOrbit()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null)
            {
                isOrbitDragging = false;
                hasMouseMovedInGameView = false;
                IsPointerOverGameView = false;
                IsPointerOverUI = false;
                CursorViewportBias = Vector2.zero;
                return;
            }

            Vector2 mouseDelta = mouse.delta.ReadValue();
            bool mouseMoved = mouseDelta.sqrMagnitude > 0.0001f;
            bool mouseUsedThisFrame =
                mouseMoved ||
                mouse.leftButton.wasPressedThisFrame ||
                mouse.rightButton.wasPressedThisFrame ||
                mouse.middleButton.wasPressedThisFrame ||
                Mathf.Abs(mouse.scroll.ReadValue().y) > 0.0001f;

            if (mouseUsedThisFrame)
            {
                lastPointerWasTouch = false;
            }

            PointerScreenPosition = mouse.position.ReadValue();
            bool insideScreen =
                PointerScreenPosition.x >= 0f && PointerScreenPosition.x <= Screen.width &&
                PointerScreenPosition.y >= 0f && PointerScreenPosition.y <= Screen.height;

            IsPointerOverUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

            if (!insideScreen)
            {
                hasMouseMovedInGameView = false;
            }

            ICameraOrbitInputSource activeOrbitSource = orbitInputSource ?? CameraOrbitInputRegistry.Active;
            if (activeOrbitSource != null && activeOrbitSource.IsActive)
            {
                CameraOrbitRouteState routed = activeOrbitSource.EvaluateCameraOrbit();
                isOrbitDragging = routed.IsOrbitActive;
                if (routed.StartedThisFrame || routed.ConsumedPointerDown)
                {
                    hasMouseMovedInGameView = false;
                }
            }
            else if (mouse.rightButton.wasPressedThisFrame)
            {
                bool canStartOrbit = insideScreen && (!blockPointerActionsOverUI || !IsPointerOverUI);
                isOrbitDragging = canStartOrbit;
                // Matches world-input.js: pointerdown button === 2 clears cursor.on immediately.
                hasMouseMovedInGameView = false;
            }
            else if (!mouse.rightButton.isPressed)
            {
                isOrbitDragging = false;
            }

            if (mouseMoved && insideScreen && !isOrbitDragging && !lastPointerWasTouch)
            {
                hasMouseMovedInGameView = true;
            }

            IsPointerOverGameView = insideScreen && !lastPointerWasTouch;

            if (IsPointerOverGameView && hasMouseMovedInGameView)
            {
                float nx = Mathf.Clamp01(PointerScreenPosition.x / Screen.width);
                float ny = Mathf.Clamp01(PointerScreenPosition.y / Screen.height);
                NormalizedCursorPosition = new Vector2(nx, ny);
                CursorViewportBias = new Vector2((nx - 0.5f) * 2f, (ny - 0.5f) * 2f);
            }
            else
            {
                NormalizedCursorPosition = new Vector2(0.5f, 0.5f);
                CursorViewportBias = Vector2.zero;
            }

            if (isOrbitDragging)
            {
                ICameraOrbitInputSource activeSource = orbitInputSource ?? CameraOrbitInputRegistry.Active;
                MouseOrbitDeltaX = (activeSource != null && activeSource.IsActive)
                    ? activeSource.EvaluateCameraOrbit().MouseDeltaX
                    : mouseDelta.x;
            }

            float scrollY = NormalizeScrollWheelToPixelUnits(mouse.scroll.ReadValue().y);
            if (Mathf.Abs(scrollY) > 0.0001f && insideScreen && (!blockPointerActionsOverUI || !IsPointerOverUI))
            {
                WheelScrollDeltaY = scrollY;
            }
        }

        /// <summary>
        /// Normalizes Unity 6 InputSystem mouse scroll values (~1.0 per wheel notch on Windows)
        /// into browser-equivalent WheelEvent pixel units (~120 per notch) so CameraZoomController
        /// matches RigelFrix's exact zoom step per notch without breaking raw-pixel callers.
        /// </summary>
        public static float NormalizeScrollWheelToPixelUnits(float rawScrollY)
        {
            if (Mathf.Abs(rawScrollY) < 0.0001f)
            {
                return 0f;
            }

            return Mathf.Abs(rawScrollY) <= 15f ? rawScrollY * 120f : rawScrollY;
        }

        private void UpdateGamepadOrbit()
        {
            if (inputActions == null)
            {
                return;
            }

            InputDevice activeDevice = inputActions.Player.Look.activeControl?.device;
            if (activeDevice == null || activeDevice is Pointer)
            {
                return;
            }

            Vector2 lookValue = inputActions.Player.Look.ReadValue<Vector2>();
            GamepadOrbitInputX = lookValue.x;
        }

        private void UpdateTargetingActions()
        {
            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.middleButton.wasPressedThisFrame)
            {
                if (IsPointerOverGameView && (!blockPointerActionsOverUI || !IsPointerOverUI))
                {
                    MiddleClickPressed?.Invoke(PointerScreenPosition);
                }
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && lockOnKey != Key.None && keyboard[lockOnKey].wasPressedThisFrame)
            {
                LockOnKeyPressed?.Invoke(GetCursorOrCenterScreenPoint());
            }
        }

        private void ClearTransientInput()
        {
            isOrbitDragging = false;
            isPinching = false;
            previousPinchDistance = 0f;
            hasMouseMovedInGameView = false;
            MouseOrbitDeltaX = 0f;
            GamepadOrbitInputX = 0f;
            WheelScrollDeltaY = 0f;
            HasPinchZoomThisFrame = false;
            PinchZoomRatio = 1f;
            IsPointerOverGameView = false;
            IsPointerOverUI = false;
            CursorViewportBias = Vector2.zero;
        }
    }
}
