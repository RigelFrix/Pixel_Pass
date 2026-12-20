using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
#if UNITY_EDITOR
using UnityEditor;
#endif
using EtherealStar.Diagnostics;
using EtherealStar.Vfx;

namespace EtherealStar.ScreenImpact
{
    /// <summary>
    /// Pasteable console dump for Screen Impact debugging. Press H in Play Mode, or fire
    /// with auto-diagnostics on. Also mirrored into the Dev Log so another machine can read it.
    /// </summary>
    public static class ScreenImpactDiagnostics
    {
        public const string BeginMarker = "===== SCREEN IMPACT DIAG BEGIN =====";
        public const string EndMarker = "===== SCREEN IMPACT DIAG END =====";

        private static int s_FireCount;
        private static float s_LastFireTime = -999f;

        public static string BuildReport(string reason)
        {
            var sb = new StringBuilder(2048);
            sb.AppendLine(BeginMarker);
            sb.AppendLine($"reason: {reason}");
            sb.AppendLine($"unity: {Application.unityVersion}  platform: {Application.platform}");
            sb.AppendLine($"time: {Time.time:F3}  frame: {Time.frameCount}  unscaled: {Time.unscaledTime:F3}");
            sb.AppendLine($"delta: {Time.deltaTime:F4}  timescale: {Time.timeScale:F2}");
            sb.AppendLine($"fireCount: {s_FireCount}  sinceLastFire: {(Time.time - s_LastFireTime):F3}s");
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

        public static void LogReport(string reason, bool copyToClipboard = true)
        {
            string report = BuildReport(reason);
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

        private static void AppendScreenImpactState(StringBuilder sb)
        {
            sb.AppendLine("--- Screen Impact ---");
            sb.AppendLine(
                $"state.active={ScreenImpactFrameState.IsActive}  " +
                $"flash={ScreenImpactFrameState.FlashAmount:F3}  " +
                $"tint={ScreenImpactFrameState.Tint}  " +
                $"grade={ScreenImpactFrameState.ScreenGrade}  " +
                $"warp={ScreenImpactFrameState.ScreenWarp}  " +
                $"lut={ScreenImpactFrameState.LutCore}  " +
                $"centerUV={ScreenImpactFrameState.ImpactCenterUV}  " +
                $"effectT={ScreenImpactFrameState.EffectTime:F3}");

            // Curve-driven channels: these should move over the step, not sit flat.
            sb.AppendLine(
                $"grade I={ScreenImpactFrameState.DistortIntensity:F3}  " +
                $"Size={ScreenImpactFrameState.DistortSize:F3}  " +
                $"Boost={ScreenImpactFrameState.DistortBoost:F3}  " +
                $"Contrast={ScreenImpactFrameState.DistortContrast:F3}  " +
                $"Desat={ScreenImpactFrameState.DistortDesaturate:F3}");

            sb.AppendLine(
                $"floor={ScreenImpactFrameState.SilhouetteFloor}  " +
                $"mode={ScreenImpactFrameState.SilhouetteMode}  " +
                $"threshold={ScreenImpactFrameState.SilhouetteThreshold:F3}  " +
                $"rimPx={ScreenImpactFrameState.SilhouetteEdge:F2}  " +
                $"animeStage={ScreenImpactFrameState.AnimeStage}  " +
                $"style={ScreenImpactFrameState.ProceduralStyleIndex}  " +
                $"intensity={ScreenImpactFrameState.ProceduralIntensity:F2}  " +
                $"animeDir={ScreenImpactFrameState.AnimeScreenDirection}  " +
                $"targetUV={ScreenImpactFrameState.TargetUV}  " +
                $"actors=atk:{ScreenImpactFrameState.SubjectRenderers?.Length ?? 0}/tgt:{ScreenImpactFrameState.TargetRenderers?.Length ?? 0}");

            ScreenImpactDirector dir = ScreenImpactDirector.Active;
            sb.AppendLine($"Director.Active={(dir != null ? dir.name : "null")} playing={(dir != null && dir.IsPlaying)}");
            EtherealStar.Vfx.MeleeImpactVfxDriver punchVfx = Object.FindAnyObjectByType<EtherealStar.Vfx.MeleeImpactVfxDriver>();
            if (punchVfx != null)
            {
                sb.AppendLine(
                    $"punchVfx target={(punchVfx.LastHitTarget != null ? punchVfx.LastHitTarget.name : "none")} " +
                    $"hits={punchVfx.TotalImpactsTriggered} misses={punchVfx.TotalMissedPunches} " +
                    $"smoke={punchVfx.ActiveSmokeCount} wind={punchVfx.ActiveTargetWindCount} " +
                    $"recoilAccepted={punchVfx.LastReactionReport.Accepted} pushSpd={punchVfx.LastReactionReport.AppliedPushbackSpeed:F2}");
            }
        }

        private static void AppendSceneInventory(StringBuilder sb)
        {
            sb.AppendLine("--- Scene inventory ---");
            var directors = Object.FindObjectsByType<ScreenImpactDirector>(FindObjectsSortMode.None);
            var triggers = Object.FindObjectsByType<ScreenImpactTestTrigger>(FindObjectsSortMode.None);
            sb.AppendLine($"Directors={directors.Length} Triggers={triggers.Length}");
            for (int i = 0; i < directors.Length; i++)
                sb.AppendLine($"  director[{i}] {directors[i].name} path={GetPath(directors[i].transform)}");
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
            Material siMat = Resources.Load<Material>("ScreenImpact/ScreenImpactFilter");
            Material silMat = Resources.Load<Material>("ScreenImpact/ScreenImpactSilhouette");
            Texture2D noise = Resources.Load<Texture2D>("ScreenImpact/ImpactNoise");
            Texture2D lut = Resources.Load<Texture2D>("ScreenImpact/ImpactLutCoreMask");
            sb.AppendLine($"siMat={(siMat != null ? siMat.name : "NULL")} shader={(siMat != null && siMat.shader != null ? siMat.shader.name : "NULL")}");
            sb.AppendLine($"silhouetteMat={(silMat != null ? silMat.name : "NULL")} shader={(silMat != null && silMat.shader != null ? silMat.shader.name : "NULL")}");
            sb.AppendLine($"noise={(noise != null ? $"{noise.name} {noise.width}x{noise.height}" : "NULL")}");
            sb.AppendLine($"lutMask={(lut != null ? $"{lut.name} {lut.width}x{lut.height} wrap={lut.wrapMode} wrapU={lut.wrapModeU} filter={lut.filterMode}" : "NULL")}");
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
                    for (int i = 0; i < features.Count; i++)
                    {
                        var f = features[i];
                        if (f == null)
                        {
                            sb.AppendLine($"  [{i}] NULL");
                            continue;
                        }

                        sb.AppendLine($"  [{i}] {f.GetType().Name} name={f.name} active={f.isActive}");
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
}
