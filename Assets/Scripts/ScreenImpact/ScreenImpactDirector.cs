using PixelPass;
using UnityEngine;

/// <summary>
/// Plays sequential impact steps from a preset (tint and/or Vefects fullscreen grade + distort).
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(200)]
[AddComponentMenu("Camera/Screen Impact Director")]
public sealed class ScreenImpactDirector : MonoBehaviour
{
    public static ScreenImpactDirector Active { get; private set; }

    [Tooltip("Used only as fallback when PixelPerfectGrid has no Target Camera.")]
    [SerializeField] private Camera impactCamera;

    private ScreenImpactRequest activeRequest;
    private float elapsed;
    private bool playing;
    private int activePriority = int.MinValue;

    private void OnEnable()
    {
        Active = this;
        if (impactCamera == null)
            impactCamera = Camera.main;
    }

    private void OnDisable()
    {
        if (Active == this)
            Active = null;

        playing = false;
        ScreenImpactFrameState.Clear();
    }

    private void LateUpdate()
    {
        if (!playing)
        {
            ScreenImpactFrameState.Clear();
            return;
        }

        elapsed += Time.deltaTime;
        float totalDuration = activeRequest.TotalDuration;
        if (elapsed >= totalDuration)
        {
            playing = false;
            activePriority = int.MinValue;
            ScreenImpactFrameState.Clear();
            return;
        }

        if (!TryEvaluateFlash(elapsed, out ScreenImpactTintFlash flash, out float normalizedTime, out float envelope))
        {
            ScreenImpactFrameState.Clear();
            return;
        }

        bool distort = flash.screenDistort && envelope > 0.001f;
        float intensity = flash.distortIntensity > 0f ? flash.distortIntensity : 4f;
        float size = flash.distortSize > 0f ? flash.distortSize : 0.15f;
        float radius = flash.distortRadius > 0f ? flash.distortRadius : 4f;
        float amount = flash.distortAmount > 0f ? flash.distortAmount : 0.01f;
        float boost = flash.distortBoost > 0f ? flash.distortBoost : 2f;
        float contrast = flash.distortContrast > 0f ? flash.distortContrast : 10f;

        ScreenImpactFrameState.Publish(
            flash.tint,
            flash.EvaluateTintStrength(normalizedTime),
            ResolveImpactCenterUV(),
            distort,
            intensity * envelope,
            size,
            radius,
            amount * envelope,
            boost * envelope,
            contrast * envelope,
            flash.distortDesaturate * envelope);
    }

    public void Play(ScreenImpactPreset preset, Transform impactCenter = null)
    {
        Play(preset, impactCenter, Vector3.zero);
    }

    public void Play(
        ScreenImpactPreset preset,
        Transform impactCenter,
        Vector3 impactCenterLocalOffset)
    {
        if (preset == null)
            return;

        Play(preset.CreateRequest(impactCenter, impactCenterLocalOffset));
    }

    public void Play(in ScreenImpactRequest request)
    {
        if (playing && request.Priority < activePriority)
            return;

        if (request.Flashes == null || request.Flashes.Length == 0)
            return;

        activeRequest = request;
        activePriority = activeRequest.Priority;
        elapsed = 0f;
        playing = true;
    }

    public void Stop()
    {
        playing = false;
        activePriority = int.MinValue;
        ScreenImpactFrameState.Clear();
    }

    private Vector2 ResolveImpactCenterUV()
    {
        Camera cam = ResolveImpactCamera();
        if (cam == null)
            return new Vector2(0.5f, 0.5f);

        Vector3 worldCenter;
        if (activeRequest.ImpactCenter != null)
        {
            Transform center = activeRequest.ImpactCenter;
            worldCenter = center.TransformPoint(activeRequest.ImpactCenterLocalOffset);
        }
        else
        {
            return new Vector2(0.5f, 0.5f);
        }

        Vector3 viewport = cam.WorldToViewportPoint(worldCenter);
        if (viewport.z < 0f)
            return new Vector2(0.5f, 0.5f);

        Vector2 uv = new Vector2(viewport.x, viewport.y);
        PixelPerfectGrid grid = PixelPerfectGrid.Active;
        if (grid != null && grid.isActiveAndEnabled && grid.GridWidth > 0 && grid.GridHeight > 0)
        {
            Vector2 subPx = grid.SubPixelOffset;
            uv.x -= subPx.x / grid.GridWidth;
            uv.y -= subPx.y / grid.GridHeight;
        }

        return new Vector2(Mathf.Clamp01(uv.x), Mathf.Clamp01(uv.y));
    }

    private Camera ResolveImpactCamera()
    {
        PixelPerfectGrid grid = PixelPerfectGrid.Active;
        if (grid != null && grid.TargetCamera != null)
            return grid.TargetCamera;

        if (impactCamera != null && impactCamera.isActiveAndEnabled)
            return impactCamera;

        return Camera.main;
    }

    private bool TryEvaluateFlash(
        float time,
        out ScreenImpactTintFlash flash,
        out float normalizedTime,
        out float envelope)
    {
        ScreenImpactTintFlash[] flashes = activeRequest.Flashes;
        float cursor = 0f;

        for (int i = 0; i < flashes.Length; i++)
        {
            float stepDuration = Mathf.Max(0.01f, flashes[i].duration);
            float stepEnd = cursor + stepDuration;
            if (time < stepEnd || i == flashes.Length - 1)
            {
                flash = flashes[i];
                float localTime = Mathf.Clamp(time - cursor, 0f, stepDuration);
                normalizedTime = localTime / stepDuration;
                envelope = flash.EvaluateEnvelope(normalizedTime);
                return true;
            }

            cursor = stepEnd;
        }

        flash = default;
        normalizedTime = 0f;
        envelope = 0f;
        return false;
    }
}
