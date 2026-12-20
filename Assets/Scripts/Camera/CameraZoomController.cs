using System;
using System.Collections.Generic;
using PixelPass;
using UnityEngine;

namespace EtherealStar.CameraRig
{
    /// <summary>
    /// Gameplay zoom owner for PixelPass migrated from RigelFrix.github.io (world-camera.js / world-input.js).
    /// Writes <see cref="PixelPerfectGrid.SetRuntimeZoomMultiplier"/> so framing and art-grid snap stay
    /// locked together — never writes <see cref="Camera.orthographicSize"/> directly while
    /// <see cref="PixelPerfectGrid"/> owns framing.
    ///
    /// Matches RigelFrix: mouse wheel eases smoothly at 14/s within 0.7..1.7 magnification (1.429..0.588
    /// coverage multiplier), two-finger touch pinch zooms immediately, lock-on does not auto-zoom, and
    /// debug zoom unlocks the wider grid range until cleared.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-510)]
    [AddComponentMenu("Ethereal Star/Camera/Camera Zoom Controller")]
    public sealed class CameraZoomController : MonoBehaviour
    {
        [Serializable]
        private struct ZoomRequest
        {
            public string key;
            public float multiplier;
            public int priority;
        }

        [Header("References")]
        [Tooltip("PixelPerfectGrid on the gameplay camera. Used automatically whenever active and driving orthographic size.")]
        [SerializeField] private PixelPerfectGrid pixelPerfectGrid;

        [Tooltip("Target camera used when PixelPerfectGrid is disabled or absent (normal non-pixelated mode). Auto-resolved when empty.")]
        [SerializeField] private Camera targetCamera;

        [Tooltip("Optional CameraInputHandler for wheel and touch pinch zoom. Auto-resolved when empty.")]
        [SerializeField] private CameraInputHandler inputHandler;

        [Min(0.1f)]
        [Tooltip("Base orthographic half-height used when PixelPerfectGrid is disabled and no GameCameraController settings asset is active (RigelFrix: 7.75).")]
        [SerializeField] private float fallbackBaseOrthographicSize = 7.75f;

        [Header("User Wheel & Pinch Zoom (RigelFrix Defaults)")]
        [Tooltip("Allows mouse wheel and two-finger pinch to zoom framing smoothly within the user zoom bounds.")]
        [SerializeField] private bool enableUserZoom = true;

        [Range(0.25f, 3f)]
        [Tooltip("Starting runtime zoom multiplier (1 = authored framing; below 1 zooms in, above 1 zooms out).")]
        [SerializeField] private float defaultRuntimeZoom = 1f;

        [Range(0.25f, 3f)]
        [Tooltip("Closest user zoom multiplier (RigelFrix ZOOM_MAX 1.7 -> 1 / 1.7 = 0.588).")]
        [SerializeField] private float minUserZoomMultiplier = 0.588f;

        [Range(0.25f, 3f)]
        [Tooltip("Furthest user zoom multiplier (RigelFrix ZOOM_MIN 0.7 -> 1 / 0.7 = 1.429).")]
        [SerializeField] private float maxUserZoomMultiplier = 1.429f;

        [Min(0.0001f)]
        [Tooltip("Exponential wheel zoom sensitivity per clamped scroll unit (RigelFrix: 0.0015).")]
        [SerializeField] private float wheelZoomSensitivity = 0.0015f;

        [Min(0.01f)]
        [Tooltip("How quickly wheel zoom eases toward the target goal (RigelFrix: 14/s).")]
        [SerializeField] private float wheelZoomResponsiveness = 14f;

        [Min(0.01f)]
        [Tooltip("How quickly zoom blends when an explicit scripted PushZoom request is active.")]
        [SerializeField] private float zoomResponsiveness = 8f;

        private const float WheelDeltaClamp = 240f;

        private readonly Dictionary<string, ZoomRequest> requests = new Dictionary<string, ZoomRequest>();
        private float userZoomGoal = 1f;
        private float contextZoomGoal = 1f;
        private float currentContextZoom = 1f;
        private float contextZoomRate = 3.2f;
        private float currentRuntimeZoom = 1f;
        private float lastAppliedRuntimeZoom = float.NaN;
        private bool debugZoomHold;

        public static CameraZoomController Active { get; private set; }

        public float CurrentRuntimeZoom => currentRuntimeZoom;
        public float CurrentContextZoom => currentContextZoom;
        public float UserZoomGoal => userZoomGoal;
        public bool IsDebugZoomActive => debugZoomHold;

        private void Awake()
        {
            ResolveReferences(force: true);
            userZoomGoal = ClampUserZoom(defaultRuntimeZoom);
            currentRuntimeZoom = userZoomGoal;
        }

        private void OnEnable()
        {
            if (Active != null && Active != this && Active.isActiveAndEnabled)
            {
                Debug.LogWarning(
                    $"Multiple CameraZoomControllers are active ('{Active.name}' and '{name}'). " +
                    "Only one should drive PixelPerfectGrid zoom — disabling this instance.",
                    this);
                enabled = false;
                return;
            }

            Active = this;
            ResolveReferences(force: true);
            userZoomGoal = ClampUserZoom(defaultRuntimeZoom);
            ApplyZoomInstant();
        }

        private void OnDisable()
        {
            if (Active == this)
            {
                Active = null;
            }

            if (IsGridDrivingZoom())
            {
                pixelPerfectGrid.ResetRuntimeZoomMultiplier();
                pixelPerfectGrid.Refresh();
                lastAppliedRuntimeZoom = float.NaN;
            }
            else if (targetCamera != null && targetCamera.orthographic)
            {
                targetCamera.orthographicSize = ResolveBaseOrthographicSize();
                lastAppliedRuntimeZoom = float.NaN;
            }
        }

        private void OnValidate()
        {
            minUserZoomMultiplier = Mathf.Clamp(minUserZoomMultiplier, 0.25f, 3f);
            maxUserZoomMultiplier = Mathf.Clamp(maxUserZoomMultiplier, minUserZoomMultiplier, 3f);
            defaultRuntimeZoom = Mathf.Clamp(defaultRuntimeZoom, minUserZoomMultiplier, maxUserZoomMultiplier);
            wheelZoomSensitivity = Mathf.Max(0.0001f, wheelZoomSensitivity);
            wheelZoomResponsiveness = Mathf.Max(0.01f, wheelZoomResponsiveness);
            zoomResponsiveness = Mathf.Max(0.01f, zoomResponsiveness);

            if (!isActiveAndEnabled)
            {
                return;
            }

            ResolveReferences(force: true);
            userZoomGoal = ClampUserZoom(defaultRuntimeZoom);
            ApplyZoomInstant();
        }

        private void LateUpdate()
        {
            // -510: write runtime zoom before PixelPerfectGrid (-500) refreshes framing/snap.
            ResolveReferences(force: false);
            ConsumeUserZoomInput();

            float targetZoom = ResolveTargetRuntimeZoom(out bool usingExplicitOverride);
            if (Application.isPlaying)
            {
                float deltaTime = Mathf.Max(0.0001f, Time.deltaTime);
                currentContextZoom = CameraOrbitMath.Damp(currentContextZoom, contextZoomGoal, contextZoomRate, deltaTime);
                if (Mathf.Abs(currentContextZoom - contextZoomGoal) < 0.0005f)
                {
                    currentContextZoom = contextZoomGoal;
                }

                targetZoom = ResolveTargetRuntimeZoom(out usingExplicitOverride);
                float responsiveness = usingExplicitOverride ? zoomResponsiveness : wheelZoomResponsiveness;
                currentRuntimeZoom = CameraOrbitMath.Damp(currentRuntimeZoom, targetZoom, responsiveness, deltaTime);
                if (Mathf.Abs(currentRuntimeZoom - targetZoom) < 0.0005f)
                {
                    currentRuntimeZoom = targetZoom;
                }
            }
            else
            {
                currentContextZoom = contextZoomGoal;
                currentRuntimeZoom = targetZoom;
            }

            ApplyCurrentZoomToGrid(forceRefresh: false);
        }

        /// <summary>
        /// Multiplies the user's framing zoom goal by <paramref name="coverageFactor"/>
        /// (&lt; 1 zooms in, &gt; 1 zooms out). Mirrors RigelFrix cameraApi.zoomBy.
        /// </summary>
        public void ZoomByCoverageFactor(float coverageFactor, bool immediate = false)
        {
            if (coverageFactor <= 0.0001f)
            {
                return;
            }

            userZoomGoal = ClampUserZoom(userZoomGoal * coverageFactor);
            if (immediate && requests.Count == 0)
            {
                currentRuntimeZoom = userZoomGoal;
                ApplyCurrentZoomToGrid(forceRefresh: true);
            }
        }

        /// <summary>Resets user wheel/pinch zoom back to Default Runtime Zoom.</summary>
        public void ResetUserZoom(bool immediate = false)
        {
            debugZoomHold = false;
            userZoomGoal = ClampUserZoom(defaultRuntimeZoom);
            if (immediate && requests.Count == 0)
            {
                currentRuntimeZoom = userZoomGoal;
                ApplyCurrentZoomToGrid(forceRefresh: true);
            }
        }

        /// <summary>
        /// Applies a wide-range debug zoom multiplier (clamped to PixelPerfectGrid min/max).
        /// Wheel zoom retains the wider range until <see cref="ClearDebugZoom"/> is called.
        /// </summary>
        public void SetDebugZoom(float runtimeMultiplier)
        {
            float clamped = ClampToGridZoomRange(runtimeMultiplier);
            debugZoomHold = clamped < minUserZoomMultiplier || clamped > maxUserZoomMultiplier;
            userZoomGoal = clamped;
            currentRuntimeZoom = clamped;
            ApplyCurrentZoomToGrid(forceRefresh: true);
        }

        /// <summary>Releases wide debug zoom bounds and eases back inside normal user zoom limits.</summary>
        public void ClearDebugZoom()
        {
            debugZoomHold = false;
            userZoomGoal = ClampUserZoom(currentRuntimeZoom);
        }

        public void PushZoom(string key, float multiplier, int priority = 0)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return;
            }

            requests[key] = new ZoomRequest
            {
                key = key,
                multiplier = ClampToGridZoomRange(multiplier),
                priority = priority
            };
        }

        public void PushZoom(UnityEngine.Object source, float multiplier, int priority = 0)
        {
            if (source == null)
            {
                return;
            }

            PushZoom(GetObjectKey(source), multiplier, priority);
        }

        public void ClearZoom(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return;
            }

            requests.Remove(key);
        }

        public void ClearZoom(UnityEngine.Object source)
        {
            if (source == null)
            {
                return;
            }

            requests.Remove(GetObjectKey(source));
        }

        /// <summary>
        /// Applies a smooth multiplicative contextual framing zoom factor (driven by <see cref="CameraContextDirector"/>)
        /// that stacks cleanly on top of the player's wheel/pinch zoom without overriding scroll input.
        /// Always routes through <see cref="PixelPerfectGrid.SetRuntimeZoomMultiplier"/> when the pixel grid is active.
        /// </summary>
        public void SetContextZoomMultiplier(float multiplier, float responsiveness = 3.2f)
        {
            contextZoomGoal = Mathf.Clamp(multiplier, 0.70f, 1.50f);
            contextZoomRate = Mathf.Max(0.1f, responsiveness);
        }

        /// <summary>Resets contextual framing zoom smoothly back to 1.0x.</summary>
        public void ClearContextZoomMultiplier()
        {
            contextZoomGoal = 1f;
        }

        public void ClearAllZoomRequests()
        {
            requests.Clear();
            contextZoomGoal = 1f;
        }

        /// <summary>
        /// Pure helper mapping a Unity mouse scroll delta (+ = zoom in, - = zoom out)
        /// to a multiplicative orthographic coverage factor matching RigelFrix's wheel formula.
        /// </summary>
        public static float ComputeWheelCoverageFactor(float scrollDeltaY, float sensitivity)
        {
            float clamped = Mathf.Clamp(scrollDeltaY, -WheelDeltaClamp, WheelDeltaClamp);
            return Mathf.Exp(-clamped * Mathf.Max(0.0001f, sensitivity));
        }

        private void ConsumeUserZoomInput()
        {
            if (!enableUserZoom || !Application.isPlaying || inputHandler == null)
            {
                return;
            }

            if (inputHandler.HasPinchZoomThisFrame && Mathf.Abs(inputHandler.PinchZoomRatio - 1f) > 0.0001f)
            {
                ZoomByCoverageFactor(1f / inputHandler.PinchZoomRatio, immediate: true);
            }

            if (Mathf.Abs(inputHandler.WheelScrollDeltaY) > 0.001f)
            {
                float factor = ComputeWheelCoverageFactor(inputHandler.WheelScrollDeltaY, wheelZoomSensitivity);
                ZoomByCoverageFactor(factor, immediate: false);
            }
        }

        private void ResolveReferences(bool force)
        {
            PixelPerfectGrid activeGrid = PixelPerfectGrid.Active;
            if (activeGrid != null && activeGrid.isActiveAndEnabled)
            {
                pixelPerfectGrid = activeGrid;
            }
            else if (force || pixelPerfectGrid == null)
            {
                pixelPerfectGrid = GetComponent<PixelPerfectGrid>();
                if (pixelPerfectGrid == null && Camera.main != null)
                {
                    pixelPerfectGrid = Camera.main.GetComponent<PixelPerfectGrid>();
                }

                if (pixelPerfectGrid == null)
                {
                    pixelPerfectGrid = FindAnyObjectByType<PixelPerfectGrid>();
                }
            }

            if (force || targetCamera == null)
            {
                if (pixelPerfectGrid != null && pixelPerfectGrid.TargetCamera != null)
                {
                    targetCamera = pixelPerfectGrid.TargetCamera;
                }
                else if (GameCameraController.Active != null && GameCameraController.Active.DrivenCamera != null)
                {
                    targetCamera = GameCameraController.Active.DrivenCamera;
                }
                else
                {
                    targetCamera = GetComponent<Camera>() ?? Camera.main;
                }
            }

            if (force || inputHandler == null)
            {
                inputHandler = GetComponent<CameraInputHandler>() ?? FindAnyObjectByType<CameraInputHandler>();
            }
        }

        private float ResolveTargetRuntimeZoom(out bool usingExplicitOverride)
        {
            usingExplicitOverride = false;
            float winner = ClampToGridZoomRange(ClampUserZoom(userZoomGoal) * currentContextZoom);
            int bestPriority = int.MinValue;

            foreach (ZoomRequest request in requests.Values)
            {
                usingExplicitOverride = true;
                if (request.priority > bestPriority)
                {
                    bestPriority = request.priority;
                    winner = request.multiplier;
                    continue;
                }

                if (request.priority == bestPriority)
                {
                    winner = Mathf.Max(winner, request.multiplier);
                }
            }

            return ClampToGridZoomRange(winner);
        }

        private void ApplyZoomInstant()
        {
            currentRuntimeZoom = ResolveTargetRuntimeZoom(out _);
            ApplyCurrentZoomToGrid(forceRefresh: true);
        }

        private void ApplyCurrentZoomToGrid(bool forceRefresh)
        {
            bool changed = float.IsNaN(lastAppliedRuntimeZoom) ||
                           Mathf.Abs(lastAppliedRuntimeZoom - currentRuntimeZoom) > 0.0001f;

            if (IsGridDrivingZoom())
            {
                pixelPerfectGrid.SetRuntimeZoomMultiplier(currentRuntimeZoom);
                if (forceRefresh || changed)
                {
                    pixelPerfectGrid.Refresh();
                    lastAppliedRuntimeZoom = currentRuntimeZoom;
                }
                return;
            }

            if (targetCamera != null && targetCamera.orthographic)
            {
                float desiredSize = Mathf.Max(0.1f, ResolveBaseOrthographicSize() * currentRuntimeZoom);
                if (forceRefresh || changed || Mathf.Abs(targetCamera.orthographicSize - desiredSize) > 0.0005f)
                {
                    targetCamera.orthographicSize = desiredSize;
                    lastAppliedRuntimeZoom = currentRuntimeZoom;
                }
            }
        }

        private bool IsGridDrivingZoom()
        {
            return pixelPerfectGrid != null &&
                   pixelPerfectGrid.isActiveAndEnabled &&
                   pixelPerfectGrid.DrivesOrthographicSize;
        }

        private float ResolveBaseOrthographicSize()
        {
            if (GameCameraController.Active != null && GameCameraController.Active.Settings != null)
            {
                return Mathf.Max(0.1f, GameCameraController.Active.Settings.fallbackOrthographicSize);
            }

            return Mathf.Max(0.1f, fallbackBaseOrthographicSize);
        }

        private static string GetObjectKey(UnityEngine.Object source)
        {
            return $"obj:{source.GetInstanceID()}";
        }

        private float ClampUserZoom(float value)
        {
            if (debugZoomHold)
            {
                return ClampToGridZoomRange(value);
            }

            float min = Mathf.Min(minUserZoomMultiplier, maxUserZoomMultiplier);
            float max = Mathf.Max(minUserZoomMultiplier, maxUserZoomMultiplier);
            return ClampToGridZoomRange(Mathf.Clamp(value, min, max));
        }

        private float ClampToGridZoomRange(float value)
        {
            float clamped = Mathf.Clamp(value, 0.25f, 3f);
            if (!IsGridDrivingZoom())
            {
                return clamped;
            }

            return Mathf.Clamp(clamped, pixelPerfectGrid.MinZoomMultiplier, pixelPerfectGrid.MaxZoomMultiplier);
        }
    }
}
