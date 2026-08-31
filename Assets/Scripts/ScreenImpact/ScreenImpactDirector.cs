using PixelPass;
using UnityEngine;

/// <summary>
/// Plays sequential impact steps from a preset (tint and/or Vefects grade + distort + LUT Core).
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
    private Vector2 frozenCenterUV;
    private bool hasFrozenCenter;

    public bool IsPlaying => playing;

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
        hasFrozenCenter = false;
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
            hasFrozenCenter = false;
            ScreenImpactFrameState.Clear();
            return;
        }

        if (!TryEvaluateFlash(elapsed, out ScreenImpactTintFlash flash, out float normalizedTime, out float envelope))
        {
            ScreenImpactFrameState.Clear();
            return;
        }

        bool grade = flash.screenDistort && envelope > 0.001f;

        // Vefects drives every grade channel from its own Custom Data curve. The fade
        // envelope stays on Screen Color strength only — folding it into the grade as well
        // was what flattened the reference shape into a linear ramp.
        float intensity = flash.EvaluateDistortIntensity(normalizedTime);
        float size = flash.EvaluateDistortSize(normalizedTime);
        float radius = flash.distortRadius > 0f ? flash.distortRadius : 4f;
        float amount = Mathf.Max(0f, flash.distortAmount);
        float boost = flash.EvaluateDistortBoost(normalizedTime);
        float contrast = flash.EvaluateDistortContrast(normalizedTime);
        float desaturate = flash.EvaluateDistortDesaturate(normalizedTime);
        bool warp = grade && intensity > 0.001f && amount > 0.001f;

        // Vefects Invert, expressed the way this system already models polarity: swap which
        // end of the palette is paper. Doing it here keeps the shader free of an Invert path.
        Color tint = flash.EvaluatePolarityFlip(normalizedTime)
            ? new Color(1f - flash.tint.r, 1f - flash.tint.g, 1f - flash.tint.b, flash.tint.a)
            : flash.tint;

        // Presets authored before the silhouette floor existed deserialize these to 0.
        float silhouetteThreshold = flash.silhouetteThreshold > 0f ? flash.silhouetteThreshold : 0.5f;
        float silhouetteEdge = flash.silhouetteEdge > 0f ? flash.silhouetteEdge : 2f;

        bool lutCore = flash.lutCore && envelope > 0.001f;
        float lutAmount = Mathf.Clamp01(flash.lutCoreAmount);
        float lutAmplitude = flash.lutCoreAmplitude > 0f ? flash.lutCoreAmplitude : 5f;
        float lutDistort = Mathf.Max(0f, flash.lutCoreDistortAmount);

        Vector2 center = hasFrozenCenter ? frozenCenterUV : ResolveImpactCenterUV();

        ScreenImpactFrameState.Publish(
            tint,
            flash.EvaluateTintStrength(normalizedTime),
            center,
            elapsed,
            grade,
            warp,
            intensity,
            size,
            radius,
            amount,
            boost,
            contrast,
            desaturate,
            grade && flash.silhouetteFloor,
            flash.silhouetteMode,
            silhouetteThreshold,
            silhouetteEdge,
            lutCore,
            flash.lutCoreMode,
            lutAmount * envelope,
            lutAmplitude,
            lutDistort,
            flash.EvaluateLutCorePan(normalizedTime),
            flash.EvaluateLutCoreSize(normalizedTime));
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
        frozenCenterUV = ResolveImpactCenterUV();
        hasFrozenCenter = true;
        DevLog.Event(
            "ScreenImpact",
            "Director.Play",
            $"flashes={request.Flashes?.Length ?? 0} priority={activePriority} " +
            $"uv=({frozenCenterUV.x:F3},{frozenCenterUV.y:F3})");
    }

    public void Stop()
    {
        if (playing)
            DevLog.Event("ScreenImpact", "Director.Stop");
        playing = false;
        activePriority = int.MinValue;
        hasFrozenCenter = false;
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
