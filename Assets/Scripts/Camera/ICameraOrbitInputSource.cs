namespace EtherealStar.CameraRig
{
    /// <summary>
    /// Snapshot of routed camera orbit intent produced by a centralized player input router.
    /// Prevents CameraInputHandler from directly polling raw RMB when combat stance arbitration owns it.
    /// </summary>
    public readonly struct CameraOrbitRouteState
    {
        public readonly bool CanOrbitThisFrame;
        public readonly bool StartedThisFrame;
        public readonly bool IsOrbitActive;
        public readonly float MouseDeltaX;
        public readonly bool ConsumedPointerDown;

        public CameraOrbitRouteState(
            bool canOrbitThisFrame,
            bool startedThisFrame,
            bool isOrbitActive,
            float mouseDeltaX,
            bool consumedPointerDown)
        {
            CanOrbitThisFrame = canOrbitThisFrame;
            StartedThisFrame = startedThisFrame;
            IsOrbitActive = isOrbitActive;
            MouseDeltaX = mouseDeltaX;
            ConsumedPointerDown = consumedPointerDown;
        }
    }

    /// <summary>
    /// Interface decoupling CameraRig from Combat's PlayerInputRouter (avoids circular assembly/namespace coupling).
    /// </summary>
    public interface ICameraOrbitInputSource
    {
        bool IsActive { get; }
        CameraOrbitRouteState EvaluateCameraOrbit();
    }

    /// <summary>
    /// Lightweight static slot allowing a single active PlayerInputRouter to supply orbit state
    /// to CameraInputHandler without scene-wide FindObjectOfType scans.
    /// </summary>
    public static class CameraOrbitInputRegistry
    {
        public static ICameraOrbitInputSource Active { get; private set; }

        public static void Register(ICameraOrbitInputSource source)
        {
            if (source == null) return;
            Active = source;
        }

        public static void Unregister(ICameraOrbitInputSource source)
        {
            if (ReferenceEquals(Active, source))
            {
                Active = null;
            }
        }

        public static void Clear()
        {
            Active = null;
        }
    }
}
