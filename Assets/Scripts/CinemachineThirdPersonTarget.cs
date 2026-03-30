using UnityEngine;
using UnityEngine.InputSystem;

public class CinemachineThirdPersonTarget : MonoBehaviour
{
    [Header("Target")]
    [SerializeField] private Transform playerRoot;
    [SerializeField] private Vector3 targetOffset = new Vector3(0f, 1.6f, 0f);

    [Header("Look")]
    [SerializeField] private float mouseSensitivity = 0.12f;
    [SerializeField] private float gamepadSensitivity = 120f;
    [SerializeField] private float rotationSmoothTime = 0.05f;
    [SerializeField] private float minPitch = -35f;
    [SerializeField] private float maxPitch = 70f;
    [SerializeField] private bool lockCursor = true;

    private InputSystem_Actions inputActions;
    private float targetYaw;
    private float targetPitch;
    private float currentYaw;
    private float currentPitch;
    private float yawVelocity;
    private float pitchVelocity;

    private void Reset()
    {
        if (transform.parent != null)
        {
            playerRoot = transform.parent;
        }
    }

    private void Awake()
    {
        inputActions = new InputSystem_Actions();

        if (playerRoot == null && transform.parent != null)
        {
            playerRoot = transform.parent;
        }

        Vector3 eulerAngles = transform.rotation.eulerAngles;
        currentYaw = targetYaw = eulerAngles.y;
        currentPitch = targetPitch = NormalizeAngle(eulerAngles.x);
    }

    private void OnEnable()
    {
        inputActions?.Player.Enable();
        SetCursorState(lockCursor);
    }

    private void OnDisable()
    {
        inputActions?.Player.Disable();
        SetCursorState(false);
    }

    private void LateUpdate()
    {
        if (playerRoot == null)
        {
            return;
        }

        Vector2 lookInput = inputActions.Player.Look.ReadValue<Vector2>();
        float lookMultiplier = GetLookMultiplier();

        targetYaw += lookInput.x * lookMultiplier;
        targetPitch = Mathf.Clamp(targetPitch - lookInput.y * lookMultiplier, minPitch, maxPitch);

        currentYaw = Mathf.SmoothDampAngle(currentYaw, targetYaw, ref yawVelocity, rotationSmoothTime);
        currentPitch = Mathf.SmoothDampAngle(currentPitch, targetPitch, ref pitchVelocity, rotationSmoothTime);

        transform.SetPositionAndRotation(
            playerRoot.position + targetOffset,
            Quaternion.Euler(currentPitch, currentYaw, 0f));
    }

    private float GetLookMultiplier()
    {
        InputDevice activeDevice = inputActions.Player.Look.activeControl?.device;
        bool usePointerDelta = activeDevice is Pointer;
        return usePointerDelta ? mouseSensitivity : gamepadSensitivity * Time.deltaTime;
    }

    private static float NormalizeAngle(float angle)
    {
        while (angle > 180f)
        {
            angle -= 360f;
        }

        while (angle < -180f)
        {
            angle += 360f;
        }

        return angle;
    }

    private static void SetCursorState(bool shouldLock)
    {
        Cursor.lockState = shouldLock ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !shouldLock;
    }
}
