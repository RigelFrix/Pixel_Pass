using System;
using System.Collections.Generic;
using PixelPass;
using UnityEngine;

/// <summary>
/// Gameplay zoom owner for PixelPass. Writes <see cref="PixelPerfectGrid.SetRuntimeZoomMultiplier"/>
/// so framing and art-grid snap stay locked together. Can live on the player or the camera.
/// Do not write Camera.orthographicSize for zoom while the grid drives size.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-510)]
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
    [Tooltip("PixelPerfectGrid on the gameplay camera. Leave empty to auto-find Active / Main Camera.")]
    [SerializeField] private PixelPerfectGrid pixelPerfectGrid;
    [Tooltip("Optional. Leave empty to use the first CameraTargeting found in the scene.")]
    [SerializeField] private CameraTargeting targetSource;

    [Header("Defaults")]
    [Range(0.25f, 3f)]
    [Tooltip("Free-roam runtime zoom. Below 1 zooms in, above 1 zooms out. Clamped to PixelPerfectGrid min/max. " +
             "Pixel block size on screen stays fixed — only framing changes.")]
    [SerializeField] private float defaultRuntimeZoom = 1f;
    [Min(0.01f)]
    [Tooltip("How quickly zoom blends when switching between default and lock-on.")]
    [SerializeField] private float zoomResponsiveness = 8f;

    [Header("Built-In Mechanic Zoom")]
    [Tooltip("While lock-on has a target, replaces Default Runtime Zoom with Lock On Zoom Multiplier.")]
    [SerializeField] private bool zoomOutOnLockOn = true;
    [Range(0.25f, 3f)]
    [Tooltip("Absolute runtime zoom while lock-on is active (not multiplied by Default Runtime Zoom).")]
    [SerializeField] private float lockOnZoomMultiplier = 1.2f;
    [SerializeField] private int lockOnPriority = 10;

    private const string LockOnRequestKey = "__lockOn";

    private readonly Dictionary<string, ZoomRequest> requests = new Dictionary<string, ZoomRequest>();
    private float currentRuntimeZoom = 1f;
    private float lastAppliedRuntimeZoom = float.NaN;

    public static CameraZoomController Active { get; private set; }

    public float CurrentRuntimeZoom => currentRuntimeZoom;

    private void Awake()
    {
        ResolveReferences(force: true);
        currentRuntimeZoom = ClampToGridZoomRange(defaultRuntimeZoom);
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
        ApplyZoomInstant();
    }

    private void OnDisable()
    {
        if (Active == this)
            Active = null;

        if (pixelPerfectGrid != null)
        {
            pixelPerfectGrid.ResetRuntimeZoomMultiplier();
            pixelPerfectGrid.Refresh();
            lastAppliedRuntimeZoom = float.NaN;
        }
    }

    private void OnValidate()
    {
        defaultRuntimeZoom = Mathf.Max(0.01f, defaultRuntimeZoom);
        zoomResponsiveness = Mathf.Max(0.01f, zoomResponsiveness);

        if (!isActiveAndEnabled)
            return;

        ResolveReferences(force: true);
        defaultRuntimeZoom = ClampToGridZoomRange(defaultRuntimeZoom);
        lockOnZoomMultiplier = ClampToGridZoomRange(lockOnZoomMultiplier);
        ApplyZoomInstant();
    }

    private void LateUpdate()
    {
        // -510: write runtime zoom before PixelPerfectGrid (-500) refreshes framing/snap.
        ResolveReferences(force: false);
        SyncBuiltInMechanics();

        float targetZoom = ResolveTargetRuntimeZoom();
        if (Application.isPlaying)
        {
            float deltaTime = Mathf.Max(0.0001f, Time.deltaTime);
            currentRuntimeZoom = Damp(currentRuntimeZoom, targetZoom, zoomResponsiveness, deltaTime);
        }
        else
        {
            currentRuntimeZoom = targetZoom;
        }

        ApplyCurrentZoomToGrid(forceRefresh: false);
    }

    public void PushZoom(string key, float multiplier, int priority = 0)
    {
        if (string.IsNullOrWhiteSpace(key))
            return;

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
            return;

        PushZoom(GetObjectKey(source), multiplier, priority);
    }

    public void ClearZoom(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return;

        requests.Remove(key);
    }

    public void ClearZoom(UnityEngine.Object source)
    {
        if (source == null)
            return;

        requests.Remove(GetObjectKey(source));
    }

    public void ClearAllZoomRequests()
    {
        requests.Clear();
    }

    private void ResolveReferences(bool force)
    {
        // Prefer the live grid that owns framing (works when this component lives on the player).
        PixelPerfectGrid activeGrid = PixelPerfectGrid.Active;
        if (activeGrid != null && activeGrid.isActiveAndEnabled)
        {
            pixelPerfectGrid = activeGrid;
        }
        else if (force || pixelPerfectGrid == null)
        {
            pixelPerfectGrid = GetComponent<PixelPerfectGrid>();
            if (pixelPerfectGrid == null && Camera.main != null)
                pixelPerfectGrid = Camera.main.GetComponent<PixelPerfectGrid>();
            if (pixelPerfectGrid == null)
                pixelPerfectGrid = FindAnyObjectByType<PixelPerfectGrid>();
        }

        if (force || targetSource == null)
            targetSource = FindAnyObjectByType<CameraTargeting>();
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
            // Absolute override — not scaled by Default Runtime Zoom.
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
                winner = Mathf.Max(winner, request.multiplier);
        }

        return ClampToGridZoomRange(winner);
    }

    private void ApplyZoomInstant()
    {
        currentRuntimeZoom = ResolveTargetRuntimeZoom();
        ApplyCurrentZoomToGrid(forceRefresh: true);
    }

    private void ApplyCurrentZoomToGrid(bool forceRefresh)
    {
        if (pixelPerfectGrid == null)
            return;

        pixelPerfectGrid.SetRuntimeZoomMultiplier(currentRuntimeZoom);

        bool changed = float.IsNaN(lastAppliedRuntimeZoom)
                       || Mathf.Abs(lastAppliedRuntimeZoom - currentRuntimeZoom) > 0.0001f;
        if (forceRefresh || changed)
        {
            pixelPerfectGrid.Refresh();
            lastAppliedRuntimeZoom = currentRuntimeZoom;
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
            return clamped;

        return Mathf.Clamp(clamped, pixelPerfectGrid.MinZoomMultiplier, pixelPerfectGrid.MaxZoomMultiplier);
    }
}
