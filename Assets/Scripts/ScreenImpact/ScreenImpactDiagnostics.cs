using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Pasteable console dump for Screen Impact / Vefects Port A/B debugging.
/// Triggered automatically on G-fire, or press H anytime in Play Mode.
/// </summary>
public static class ScreenImpactDiagnostics
{
    public const string BeginMarker = "===== SCREEN IMPACT DIAG BEGIN =====";
    public const string EndMarker = "===== SCREEN IMPACT DIAG END =====";

    private static int s_FireCount;
    private static float s_LastFireTime = -999f;

    public static string BuildReport(string reason, VefectsImpactFramePortDriver portDriver = null)
    {
        var sb = new StringBuilder(2048);
        sb.AppendLine(BeginMarker);
        sb.AppendLine($"reason: {reason}");
        sb.AppendLine($"unity: {Application.unityVersion}  platform: {Application.platform}");
        sb.AppendLine($"time: {Time.time:F3}  frame: {Time.frameCount}  unscaled: {Time.unscaledTime:F3}");
        sb.AppendLine($"delta: {Time.deltaTime:F4}  timescale: {Time.timeScale:F2}");
        sb.AppendLine($"fireCount: {s_FireCount}  sinceLastFire: {(Time.time - s_LastFireTime):F3}s");
        sb.AppendLine();

        AppendPortState(sb, portDriver);
        sb.AppendLine();
        AppendScreenImpactState(sb);
        sb.AppendLine();
        AppendSceneInventory(sb);
        sb.AppendLine();
        AppendResources(sb);
        sb.AppendLine();
        AppendRendererFeatures(sb);
        sb.AppendLine(EndMarker);
        return sb.ToString();
    }

    public static void LogReport(string reason, VefectsImpactFramePortDriver portDriver = null, bool copyToClipboard = true)
    {
        string report = BuildReport(reason, portDriver);
        Debug.Log(report);
        DevLog.Block("ScreenImpact", $"Diag {reason}", report);
        if (copyToClipboard)
        {
            GUIUtility.systemCopyBuffer = report;
            Debug.Log("ScreenImpactDiagnostics: report also copied to clipboard — paste into chat.");
            DevLog.Info("ScreenImpact", "Diag copied to clipboard");
        }
    }

    public static void NoteFire()
    {
        s_FireCount++;
        s_LastFireTime = Time.time;
    }

    private static void AppendPortState(StringBuilder sb, VefectsImpactFramePortDriver portDriver)
    {
        sb.AppendLine("--- Vefects Port ---");
        sb.AppendLine(
            $"state.active={VefectsImpactFramePortState.IsActive}  " +
            $"centerUV={VefectsImpactFramePortState.CenterUV}  " +
            $"effectT={VefectsImpactFramePortState.EffectTime:F3}  " +
            $"I={VefectsImpactFramePortState.Intensity:F3}  " +
            $"Desat={VefectsImpactFramePortState.Desaturate:F3}  " +
            $"Contrast={VefectsImpactFramePortState.Contrast:F3}  " +
            $"Invert={VefectsImpactFramePortState.Invert:F3}  " +
            $"Boost={VefectsImpactFramePortState.Boost:F3}  " +
            $"Size={VefectsImpactFramePortState.Size:F3}  " +
            $"Pan={VefectsImpactFramePortState.LutCorePan:F3}");

        VefectsImpactFramePortDriver active = VefectsImpactFramePortDriver.Active;
        sb.AppendLine($"Driver.Active={(active != null ? active.name : "null")}");
        if (portDriver != null)
            sb.AppendLine($"driverArg={DescribeDriver(portDriver)}");
        if (active != null && active != portDriver)
            sb.AppendLine($"activeDriver={DescribeDriver(active)}");
    }

    private static string DescribeDriver(VefectsImpactFramePortDriver d)
    {
        return $"{d.name} enabled={d.isActiveAndEnabled} playing={d.IsPlaying} " +
               $"elapsed={d.Elapsed:F3}/{d.Duration:F3} gen={d.PlayGeneration}";
    }

    private static void AppendScreenImpactState(StringBuilder sb)
    {
        sb.AppendLine("--- Screen Impact ---");
        sb.AppendLine(
            $"state.active={ScreenImpactFrameState.IsActive}  " +
            $"flash={ScreenImpactFrameState.FlashAmount:F3}  " +
            $"grade={ScreenImpactFrameState.ScreenGrade}  " +
            $"warp={ScreenImpactFrameState.ScreenWarp}  " +
            $"lut={ScreenImpactFrameState.LutCore}  " +
            $"distortI={ScreenImpactFrameState.DistortIntensity:F3}  " +
            $"centerUV={ScreenImpactFrameState.ImpactCenterUV}");

        ScreenImpactDirector dir = ScreenImpactDirector.Active;
        sb.AppendLine($"Director.Active={(dir != null ? dir.name : "null")} playing={(dir != null && dir.IsPlaying)}");
    }

    private static void AppendSceneInventory(StringBuilder sb)
    {
        sb.AppendLine("--- Scene inventory ---");
        var drivers = Object.FindObjectsByType<VefectsImpactFramePortDriver>(FindObjectsSortMode.None);
        var triggers = Object.FindObjectsByType<VefectsImpactFramePortTrigger>(FindObjectsSortMode.None);
        var directors = Object.FindObjectsByType<ScreenImpactDirector>(FindObjectsSortMode.None);
        var siTriggers = Object.FindObjectsByType<ScreenImpactTestTrigger>(FindObjectsSortMode.None);
        sb.AppendLine($"PortDrivers={drivers.Length} PortTriggers={triggers.Length} " +
                      $"SIDirectors={directors.Length} SITriggers={siTriggers.Length}");
        for (int i = 0; i < drivers.Length; i++)
            sb.AppendLine($"  driver[{i}] {DescribeDriver(drivers[i])} path={GetPath(drivers[i].transform)}");
        for (int i = 0; i < triggers.Length; i++)
            sb.AppendLine($"  trigger[{i}] {triggers[i].name} path={GetPath(triggers[i].transform)}");

        Camera cam = Camera.main;
        PixelPass.PixelPerfectGrid grid = PixelPass.PixelPerfectGrid.Active;
        sb.AppendLine($"Camera.main={(cam != null ? cam.name : "null")} " +
                      $"grid={(grid != null ? grid.name : "null")} " +
                      $"gridCam={(grid != null && grid.TargetCamera != null ? grid.TargetCamera.name : "null")}");
    }

    private static void AppendResources(StringBuilder sb)
    {
        sb.AppendLine("--- Resources ---");
        Material portMat = Resources.Load<Material>("ScreenImpact/VefectsImpactFramePort");
        Material siMat = Resources.Load<Material>("ScreenImpact/ScreenImpactFilter");
        Texture2D noise = Resources.Load<Texture2D>("ScreenImpact/ImpactNoise");
        Texture2D lut = Resources.Load<Texture2D>("ScreenImpact/ImpactLutCoreMask");
        sb.AppendLine($"portMat={(portMat != null ? portMat.name : "NULL")} shader={(portMat != null && portMat.shader != null ? portMat.shader.name : "NULL")}");
        sb.AppendLine($"siMat={(siMat != null ? siMat.name : "NULL")} shader={(siMat != null && siMat.shader != null ? siMat.shader.name : "NULL")}");
        sb.AppendLine($"noise={(noise != null ? $"{noise.name} {noise.width}x{noise.height}" : "NULL")}");
        sb.AppendLine($"lutMask={(lut != null ? $"{lut.name} {lut.width}x{lut.height} wrap={lut.wrapMode} wrapU={lut.wrapModeU} filter={lut.filterMode}" : "NULL")}");
        sb.AppendLine(
            $"portGPU enqueue={VefectsImpactFramePortFeature.EnqueueCount} record={VefectsImpactFramePortFeature.RecordCount} " +
            $"lastEnqueueF={VefectsImpactFramePortFeature.LastEnqueueFrame} lastRecordF={VefectsImpactFramePortFeature.LastRecordFrame} " +
            $"lastI={VefectsImpactFramePortFeature.LastRecordedIntensity:F3} " +
            $"noise={VefectsImpactFramePortFeature.LastHadNoise} lut={VefectsImpactFramePortFeature.LastHadLut}");
    }

    private static void AppendRendererFeatures(StringBuilder sb)
    {
        sb.AppendLine("--- URP renderer features (active pipeline) ---");
        UniversalRenderPipelineAsset asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (asset == null)
        {
            sb.AppendLine("no URP asset");
            return;
        }

#if UNITY_EDITOR
        // Default renderer index; list features from serialized renderers when possible.
        var so = new SerializedObject(asset);
        var list = so.FindProperty("m_RendererDataList");
        if (list != null && list.isArray)
        {
            for (int r = 0; r < list.arraySize; r++)
            {
                var data = list.GetArrayElementAtIndex(r).objectReferenceValue as ScriptableRendererData;
                if (data == null)
                    continue;
                sb.AppendLine($"renderer[{r}] {data.name}");
                var features = data.rendererFeatures;
                int portIndex = -1;
                int siIndex = -1;
                for (int i = 0; i < features.Count; i++)
                {
                    var f = features[i];
                    if (f == null)
                    {
                        sb.AppendLine($"  [{i}] NULL");
                        continue;
                    }

                    sb.AppendLine($"  [{i}] {f.GetType().Name} name={f.name} active={f.isActive}");
                    if (f is VefectsImpactFramePortFeature)
                        portIndex = i;
                    if (f is ScreenImpactRendererFeature)
                        siIndex = i;
                }

                if (portIndex >= 0 && siIndex >= 0)
                {
                    sb.AppendLine(
                        $"note: Port idx={portIndex} SI idx={siIndex}. " +
                        "PixelPass skips while Port/SI active; both at AfterRenderingPostProcessing+1.");
                }
            }

            return;
        }
#endif
        sb.AppendLine($"(runtime) asset={asset.name} — open Editor for full feature list");
    }

    private static string GetPath(Transform t)
    {
        if (t == null)
            return "null";
        string path = t.name;
        while (t.parent != null)
        {
            t = t.parent;
            path = t.name + "/" + path;
        }

        return path;
    }
}
