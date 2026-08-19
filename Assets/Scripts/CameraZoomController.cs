using System;
using System.Collections.Generic;
using PixelPass;
using UnityEngine;

[DisallowMultipleComponent]
[AddComponentMenu("Camera/PixelPass Camera Zoom Controller")]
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
    [Tooltip("Optional. Leave empty to use the PixelPerfectGrid on the same camera.")]
    [SerializeField] private PixelPerfectGrid pixelPerfectGrid;
    [Tooltip("Optional. Leave empty to use the first CameraTargeting found in the scene.")]
    [SerializeField] private CameraTargeting targetSource;

    [Header("Defaults")]
    [Range(0.25f, 3f)]
    [Tooltip("Baseline runtime zoom multiplier before mechanic requests are applied.")]
    [SerializeField] private float defaultRuntimeZoom = 1f;
    [Min(0.01f)]
    [Tooltip("How quickly the runtime zoom blends toward the active request.")]
    [SerializeField] private float zoomResponsiveness = 8f;

    [Header("Built-In Mechanic Zoom")]
    [Tooltip("Applies a wider camera when lock-on is active.")]
    [SerializeField] private bool zoomOutOnLockOn = true;
    [Range(0.25f, 3f)]
    [SerializeField] private float lockOnZoomMultiplier = 1.2f;
    [SerializeField] private int lockOnPriority = 10;

    private const string LockOnRequestKey = "__lockOn";

    private readonly Dictionary<string, ZoomRequest> requests = new Dictionary<string, ZoomRequest>();
    private float currentRuntimeZoom = 1f;

    public float CurrentRuntimeZoom => currentRuntimeZoom;

    private void Awake()
    {
        ResolveReferences();
        currentRuntimeZoom = ClampToGridZoomRange(defaultRuntimeZoom);
    }

    private void OnEnable()
    {
        ResolveReferences();
        ApplyZoomInstant();
    }

    private void OnDisable()
    {
        if (pixelPerfectGrid != null)
        {
            pixelPerfectGrid.ResetRuntimeZoomMultiplier();
        }
    }

    private void OnValidate()
    {
        ResolveReferences();
        defaultRuntimeZoom = Mathf.Max(0.01f, defaultRuntimeZoom);
        zoomResponsiveness = Mathf.Max(0.01f, zoomResponsiveness);
        defaultRuntimeZoom = ClampToGridZoomRange(defaultRuntimeZoom);
        lockOnZoomMultiplier = ClampToGridZoomRange(lockOnZoomMultiplier);
    }

    private void Update()
    {
        ResolveReferences();
        SyncBuiltInMechanics();

        float targetZoom = ResolveTargetRuntimeZoom();
        float deltaTime = Application.isPlaying ? Time.deltaTime : 0f;
        currentRuntimeZoom = Application.isPlaying
            ? Damp(currentRuntimeZoom, targetZoom, zoomResponsiveness, Mathf.Max(0.0001f, deltaTime))
            : targetZoom;

        if (pixelPerfectGrid != null)
        {
            pixelPerfectGrid.SetRuntimeZoomMultiplier(currentRuntimeZoom);
        }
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

    public void ClearAllZoomRequests()
    {
        requests.Clear();
    }

    private void ResolveReferences()
    {
        if (pixelPerfectGrid == null)
        {
            pixelPerfectGrid = GetComponent<PixelPerfectGrid>();
            if (pixelPerfectGrid == null && Camera.main != null)
            {
                pixelPerfectGrid = Camera.main.GetComponent<PixelPerfectGrid>();
            }
        }

        if (targetSource == null)
        {
            targetSource = FindAnyObjectByType<CameraTargeting>();
        }
    }

    private void SyncBuiltInMechanics()
    {
        if (!zoomOutOnLockOn)
        {
            requests.Remove(LockOnRequestKey);
            return;
        }

        if (targetSource != null && targetSource.HasTarget)
        {
            PushZoom(LockOnRequestKey, lockOnZoomMultiplier, lockOnPriority);
        }
        else
        {
            requests.Remove(LockOnRequestKey);
        }
    }

    private float ResolveTargetRuntimeZoom()
    {
        float winner = ClampToGridZoomRange(defaultRuntimeZoom);
        int bestPriority = int.MinValue;

        foreach (ZoomRequest request in requests.Values)
        {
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
        currentRuntimeZoom = ResolveTargetRuntimeZoom();
        if (pixelPerfectGrid != null)
        {
            pixelPerfectGrid.SetRuntimeZoomMultiplier(currentRuntimeZoom);
        }
    }

    private static float Damp(float current, float target, float responsiveness, float deltaTime)
    {
        float t = 1f - Mathf.Exp(-Mathf.Max(0.01f, responsiveness) * deltaTime);
        return Mathf.Lerp(current, target, t);
    }

    private static string GetObjectKey(UnityEngine.Object source)
    {
        return $"obj:{source.GetInstanceID()}";
    }

    private float ClampToGridZoomRange(float value)
    {
        float clamped = Mathf.Clamp(value, 0.25f, 3f);
        if (pixelPerfectGrid == null)
        {
            return clamped;
        }

        return Mathf.Clamp(clamped, pixelPerfectGrid.MinZoomMultiplier, pixelPerfectGrid.MaxZoomMultiplier);
    }
}
