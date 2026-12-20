using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using EtherealStar.Diagnostics;

namespace EtherealStar.CameraRig
{
    /// <summary>
    /// Manages combat lock-on target acquisition and empty middle-click aim handoff.
    /// Middle-clicking a <see cref="CameraTargetable"/> locks onto it; middle-clicking empty ground
    /// clears lock-on and raises <see cref="EmptyMiddleClickRequested"/> so the character and camera aim
    /// toward that direction without walking (matching RigelFrix.github.io).
    /// Pressing the lock-on key (default T via <see cref="CameraInputHandler"/>) toggles lock-on
    /// at the cursor or screen center without triggering ground aim.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Camera/Camera Targeting")]
    public class CameraTargeting : MonoBehaviour
    {
        [Header("Targeting")]
        [Tooltip("Current lock-on target transform. Only objects with CameraTargetable should be assigned.")]
        [SerializeField] private Transform currentTarget;

        [Tooltip("Optional. Leave empty to cast from the active Main Camera.")]
        [SerializeField] private Camera targetingCamera;

        [Tooltip("Only colliders on these layers can be acquired through pointer or key lock-on.")]
        [SerializeField] private LayerMask targetableLayers = ~0;

        [Header("Input")]
        [Tooltip("Optional CameraInputHandler. Auto-resolved in the scene when empty; falls back to direct MMB/T polling if absent.")]
        [SerializeField] private CameraInputHandler inputHandler;

        [Tooltip("Fallback lock-on key used only when no CameraInputHandler is present in the scene.")]
        [SerializeField] private Key fallbackLockOnKey = Key.T;

        public Transform CurrentTarget => IsValidTarget(currentTarget) ? currentTarget : null;
        public bool HasTarget => CurrentTarget != null;
        public LayerMask TargetableLayers => targetableLayers;

        /// <summary>
        /// Raised when middle-click misses all <see cref="CameraTargetable"/> colliders (after clearing any active lock-on).
        /// Passes the click screen coordinates for ground-plane aiming.
        /// </summary>
        public event Action<Vector2> EmptyMiddleClickRequested;

        private void OnEnable()
        {
            ResolveInputHandler();
            SubscribeInput();
        }

        private void OnDisable()
        {
            UnsubscribeInput();
        }

        private void OnValidate()
        {
            currentTarget = SanitizeTarget(currentTarget);
        }

        private void Update()
        {
            // When CameraInputHandler is present it dispatches UI-gated MMB and lock-on key events cleanly.
            if (inputHandler != null && inputHandler.isActiveAndEnabled)
            {
                return;
            }

            if (ResolveTargetingCamera() == null)
            {
                return;
            }

            bool pointerOverUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            if (Mouse.current != null && Mouse.current.middleButton.wasPressedThisFrame && !pointerOverUI)
            {
                HandleMiddleClick(Mouse.current.position.ReadValue());
            }

            if (Keyboard.current != null && fallbackLockOnKey != Key.None && Keyboard.current[fallbackLockOnKey].wasPressedThisFrame)
            {
                HandleLockOnKey(GetFallbackLockOnScreenPoint());
            }
        }

        public bool TrySetTarget(CameraTargetable target)
        {
            return TrySetTarget(target != null ? target.transform : null);
        }

        public bool TrySetTarget(Transform candidate)
        {
            if (candidate == null)
            {
                ClearTarget();
                return false;
            }

            Transform sanitizedTarget = SanitizeTarget(candidate);
            if (sanitizedTarget == null)
            {
                return false;
            }

            if (currentTarget != sanitizedTarget)
            {
                DevLog.Action("CameraTargeting", "AcquireTarget", $"target={sanitizedTarget.name}");
            }

            currentTarget = sanitizedTarget;
            return true;
        }

        public void ClearTarget()
        {
            if (currentTarget != null)
            {
                DevLog.Action("CameraTargeting", "ClearTarget", $"previous={currentTarget.name}");
            }

            currentTarget = null;
        }

        public bool TrySetTargetFromScreenPoint(Vector2 screenPoint, Camera sourceCamera = null)
        {
            Camera rayCamera = ResolveTargetingCamera(sourceCamera);
            if (rayCamera == null)
            {
                return false;
            }

            Ray ray = rayCamera.ScreenPointToRay(screenPoint);
            if (!Physics.Raycast(ray, out RaycastHit hit, Mathf.Infinity, targetableLayers, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            return TrySetTarget(hit.transform);
        }

        public bool TryToggleTargetFromScreenPoint(Vector2 screenPoint, Camera sourceCamera = null)
        {
            if (TrySetTargetFromScreenPoint(screenPoint, sourceCamera))
            {
                return true;
            }

            ClearTarget();
            return false;
        }

        private void HandleMiddleClick(Vector2 screenPoint)
        {
            if (TrySetTargetFromScreenPoint(screenPoint, targetingCamera))
            {
                return;
            }

            ClearTarget();
            EmptyMiddleClickRequested?.Invoke(screenPoint);
        }

        private void HandleLockOnKey(Vector2 screenPoint)
        {
            TryToggleTargetFromScreenPoint(screenPoint, targetingCamera);
        }

        private void ResolveInputHandler()
        {
            if (inputHandler == null)
            {
                inputHandler = FindAnyObjectByType<CameraInputHandler>();
            }
        }

        private void SubscribeInput()
        {
            if (inputHandler == null)
            {
                return;
            }

            inputHandler.MiddleClickPressed -= HandleMiddleClick;
            inputHandler.MiddleClickPressed += HandleMiddleClick;
            inputHandler.LockOnKeyPressed -= HandleLockOnKey;
            inputHandler.LockOnKeyPressed += HandleLockOnKey;
        }

        private void UnsubscribeInput()
        {
            if (inputHandler == null)
            {
                return;
            }

            inputHandler.MiddleClickPressed -= HandleMiddleClick;
            inputHandler.LockOnKeyPressed -= HandleLockOnKey;
        }

        private Transform SanitizeTarget(Transform candidate)
        {
            CameraTargetable targetable = ResolveTargetable(candidate);
            if (!IsValidTarget(targetable))
            {
                return null;
            }

            return targetable.transform;
        }

        private bool IsValidTarget(Transform candidate)
        {
            return SanitizeTarget(candidate) != null;
        }

        private bool IsValidTarget(CameraTargetable target)
        {
            return target != null &&
                   target.isActiveAndEnabled &&
                   target.transform != transform &&
                   !target.transform.IsChildOf(transform);
        }

        private static CameraTargetable ResolveTargetable(Transform candidate)
        {
            if (candidate == null)
            {
                return null;
            }

            return candidate.GetComponent<CameraTargetable>() ??
                   candidate.GetComponentInParent<CameraTargetable>();
        }

        private static Vector2 GetFallbackLockOnScreenPoint()
        {
            if (Mouse.current != null)
            {
                return Mouse.current.position.ReadValue();
            }

            return new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        }

        private Camera ResolveTargetingCamera(Camera overrideCamera = null)
        {
            if (overrideCamera != null)
            {
                return overrideCamera;
            }

            if (targetingCamera != null)
            {
                return targetingCamera;
            }

            return Camera.main;
        }
    }
}
