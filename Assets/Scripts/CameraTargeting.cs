using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
public class CameraTargeting : MonoBehaviour
{
    [Tooltip("Current lock-on target transform. Only objects with CameraTargetable should be assigned.")]
    [SerializeField] private Transform currentTarget;
    [Tooltip("Optional. Leave empty to cast from the active Main Camera.")]
    [SerializeField] private Camera targetingCamera;
    [Tooltip("Only colliders on these layers can be acquired through click targeting.")]
    [SerializeField] private LayerMask targetableLayers = ~0;

    public Transform CurrentTarget => IsValidTarget(currentTarget) ? currentTarget : null;
    public bool HasTarget => CurrentTarget != null;
    public LayerMask TargetableLayers => targetableLayers;

    private void OnValidate()
    {
        currentTarget = SanitizeTarget(currentTarget);
    }

    private void Update()
    {
        if (!ShouldProcessScreenClick())
        {
            return;
        }

        TryToggleTargetFromScreenPoint(GetLockOnScreenPoint(), targetingCamera);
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

        currentTarget = sanitizedTarget;
        return true;
    }

    public void ClearTarget()
    {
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

    private bool ShouldProcessScreenClick()
    {
        bool middleMousePressed = Mouse.current != null && Mouse.current.middleButton.wasPressedThisFrame;
        bool gPressed = Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame;
        if (!middleMousePressed && !gPressed)
        {
            return false;
        }

        if (middleMousePressed && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
        {
            return false;
        }

        return ResolveTargetingCamera() != null;
    }

    private static Vector2 GetLockOnScreenPoint()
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
