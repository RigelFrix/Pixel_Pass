using PixelPass;
using UnityEngine;

/// <summary>
/// Drives the Vefects Advanced Impact Frame URP port with the same Custom Data
/// curves as VFX_Impact_Frame_01 (1s lifetime). Does not touch ScreenImpactDirector.
/// Epicenter UV is frozen at Play so character motion mid-flash does not drift warp.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(210)]
[AddComponentMenu("Camera/Vefects Impact Frame Port Driver")]
public sealed class VefectsImpactFramePortDriver : MonoBehaviour
{
    public static VefectsImpactFramePortDriver Active { get; private set; }

    [SerializeField] private Camera impactCamera;
    [SerializeField] private float duration = 1f;

    private float elapsed;
    private bool playing;
    private int playGeneration;
    private Transform impactCenter;
    private Vector3 impactCenterLocalOffset;
    private Vector2 frozenCenterUV;
    private bool hasFrozenCenter;

    private AnimationCurve intensityCurve;
    private AnimationCurve desaturateCurve;
    private AnimationCurve contrastCurve;
    private AnimationCurve invertCurve;
    private AnimationCurve boostCurve;
    private AnimationCurve sizeCurve;
    private AnimationCurve lutCorePanCurve;

    public bool IsPlaying => playing;
    public float Elapsed => elapsed;
    public float Duration => duration;
    public int PlayGeneration => playGeneration;

    private void OnEnable()
    {
        Active = this;
        if (impactCamera == null)
            impactCamera = Camera.main;
        EnsureCurves();
    }

    private void OnDisable()
    {
        if (Active == this)
            Active = null;
        playing = false;
        hasFrozenCenter = false;
        if (Active == null)
            VefectsImpactFramePortState.Clear();
    }

    private void LateUpdate()
    {
        if (Active != this)
            return;

        if (!playing)
        {
            VefectsImpactFramePortState.Clear();
            return;
        }

        elapsed += Time.deltaTime;
        if (elapsed >= duration)
        {
            playing = false;
            hasFrozenCenter = false;
            VefectsImpactFramePortState.Clear();
            return;
        }

        float t = duration > 0.01f ? Mathf.Clamp01(elapsed / duration) : 1f;
        PublishAt(t);
    }

    public void Play(Transform center = null, Vector3 localOffset = default)
    {
        impactCenter = center;
        impactCenterLocalOffset = localOffset;
        elapsed = 0f;
        playing = true;
        playGeneration++;
        Active = this;
        RebuildCurves();
        frozenCenterUV = ResolveCenterUV();
        hasFrozenCenter = true;
        PublishAt(0f);
        DevLog.Event(
            "VefectsPort",
            "Driver.Play",
            $"gen={playGeneration} center={(impactCenter != null ? impactCenter.name : "null")} " +
            $"uv=({frozenCenterUV.x:F3},{frozenCenterUV.y:F3})");
    }

    public void Stop()
    {
        if (playing)
            DevLog.Event("VefectsPort", "Driver.Stop", $"gen={playGeneration} elapsed={elapsed:F3}");
        playing = false;
        hasFrozenCenter = false;
        if (Active == this || Active == null)
            VefectsImpactFramePortState.Clear();
    }

    private void PublishAt(float t)
    {
        float intensity = intensityCurve.Evaluate(t) * 4f;
        float desaturate = desaturateCurve.Evaluate(t) * 1f;
        float contrast = contrastCurve.Evaluate(t) * 10f;
        float invert = invertCurve.Evaluate(t) * 1f;
        float boost = boostCurve.Evaluate(t) * 2f;
        float size = sizeCurve.Evaluate(t) * 1f;
        float pan = lutCorePanCurve.Evaluate(t);
        Vector2 center = hasFrozenCenter ? frozenCenterUV : ResolveCenterUV();

        // EffectTime = elapsed (not Time.time) so every retrigger matches at the same t.
        VefectsImpactFramePortState.Publish(
            center,
            elapsed,
            intensity,
            desaturate,
            contrast,
            invert,
            boost,
            size,
            pan);
    }

    private Vector2 ResolveCenterUV()
    {
        Camera cam = ResolveCamera();
        if (cam == null || impactCenter == null)
            return new Vector2(0.5f, 0.5f);

        Vector3 world = impactCenter.TransformPoint(impactCenterLocalOffset);
        Vector3 vp = cam.WorldToViewportPoint(world);
        if (vp.z < 0f)
            return new Vector2(0.5f, 0.5f);

        Vector2 uv = new Vector2(vp.x, vp.y);
        PixelPerfectGrid grid = PixelPerfectGrid.Active;
        if (grid != null && grid.isActiveAndEnabled && grid.GridWidth > 0 && grid.GridHeight > 0)
        {
            Vector2 subPx = grid.SubPixelOffset;
            uv.x -= subPx.x / grid.GridWidth;
            uv.y -= subPx.y / grid.GridHeight;
        }

        return new Vector2(Mathf.Clamp01(uv.x), Mathf.Clamp01(uv.y));
    }

    private Camera ResolveCamera()
    {
        PixelPerfectGrid grid = PixelPerfectGrid.Active;
        if (grid != null && grid.TargetCamera != null)
            return grid.TargetCamera;
        if (impactCamera != null && impactCamera.isActiveAndEnabled)
            return impactCamera;
        return Camera.main;
    }

    private void EnsureCurves()
    {
        if (intensityCurve != null && intensityCurve.length > 0)
            return;
        RebuildCurves();
    }

    private void RebuildCurves()
    {
        intensityCurve = new AnimationCurve(
            new Keyframe(0f, 0.25f),
            new Keyframe(0.2f, 1f),
            new Keyframe(0.6f, 0.5f),
            new Keyframe(1f, 0.5f));

        desaturateCurve = new AnimationCurve(
            new Keyframe(0f, 1f),
            new Keyframe(0.7f, 1f),
            new Keyframe(1f, 0f));

        contrastCurve = new AnimationCurve(
            new Keyframe(0f, 0.5f),
            new Keyframe(0.2f, 1f),
            new Keyframe(0.6f, 0.5f),
            new Keyframe(1f, 0.5f));

        invertCurve = new AnimationCurve(
            new Keyframe(0f, 0f),
            new Keyframe(0.2f, 1f),
            new Keyframe(0.6f, 0f),
            new Keyframe(1f, 0f));

        boostCurve = new AnimationCurve(
            new Keyframe(0f, 0.5f),
            new Keyframe(0.2f, 1f),
            new Keyframe(0.6f, 0.5f),
            new Keyframe(1f, 0.5f));

        sizeCurve = new AnimationCurve(
            new Keyframe(0f, 1f),
            new Keyframe(0.2f, 0.3f),
            new Keyframe(0.6f, 1f),
            new Keyframe(1f, 1f));

        var pan0 = new Keyframe(0f, 0f, 0f, 0f);
        var pan1 = new Keyframe(1f, 1f, 4.722329f, 4.722329f)
        {
            weightedMode = WeightedMode.In,
            inWeight = 0.20833337f,
            outWeight = 0f
        };
        lutCorePanCurve = new AnimationCurve(pan0, pan1);
    }
}
