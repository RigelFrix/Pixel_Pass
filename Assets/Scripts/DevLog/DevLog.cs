using System;
using System.IO;
using System.Text;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace EtherealStar.Diagnostics
{
    /// <summary>
    /// Project-wide lightweight dev log. Off by default.
    /// When on: appends to Logs/dev-session.log (repo root) and mirrors to Console with [DEV].
    /// Agents: read that file instead of asking the user to paste Console dumps.
    /// </summary>
    public static class DevLog
    {
        public const string FileName = "dev-session.log";
        public const string ConsolePrefix = "[DEV]";
        private const string EditorPrefsKey = "PixelPass.DevLog.Enabled";
        private const string MirrorUnityKey = "PixelPass.DevLog.MirrorUnity";

        private static readonly object Gate = new object();
        private static bool s_Resolved;
        private static bool s_Enabled;
        private static bool s_MirrorUnity;
        private static string s_LogPath;
        private static bool s_MirrorHooked;
        private static bool s_SessionHeaderWritten;

        public static bool Enabled
        {
            get
            {
                EnsureResolved();
                return s_Enabled;
            }
            set
            {
                EnsureResolved();
                if (s_Enabled == value)
                    return;
                s_Enabled = value;
#if UNITY_EDITOR
                EditorPrefs.SetBool(EditorPrefsKey, value);
#endif
                if (value)
                {
                    WriteSessionHeader("ENABLED");
                    // Enabled already true for Event.
                    Write("EVENT", "DevLog", "Enabled", null);
                }
                else
                {
                    // Still write footer while flipping off.
                    s_Enabled = true;
                    Write("EVENT", "DevLog", "Disabled", null);
                    FlushSessionFooter();
                    s_Enabled = false;
                }

                SyncMirrorHook();
            }
        }

        public static bool MirrorUnityLogs
        {
            get
            {
                EnsureResolved();
                return s_MirrorUnity;
            }
            set
            {
                EnsureResolved();
                s_MirrorUnity = value;
#if UNITY_EDITOR
                EditorPrefs.SetBool(MirrorUnityKey, value);
#endif
                SyncMirrorHook();
                if (s_Enabled)
                    Event("DevLog", "MirrorUnity", value ? "on" : "off");
            }
        }

        public static string LogPath
        {
            get
            {
                EnsureResolved();
                return s_LogPath;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_Resolved = false;
            s_SessionHeaderWritten = false;
            s_MirrorHooked = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            EnsureResolved();
            if (!s_Enabled)
                return;
            WriteSessionHeader("PLAY_OR_DOMAIN");
            Event("Session", "AfterSceneLoad", $"scene={UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}");
            SyncMirrorHook();
        }

        public static void Event(string category, string action, string detail = null)
        {
            if (!Enabled)
                return;
            Write("EVENT", category, action, detail);
        }

        public static void Info(string category, string message)
        {
            if (!Enabled)
                return;
            Write("INFO", category, message, null);
        }

        public static void Warn(string category, string message)
        {
            if (!Enabled)
                return;
            Write("WARN", category, message, null, LogType.Warning);
        }

        public static void Action(string category, string what, string detail = null)
        {
            if (!Enabled)
                return;
            Write("ACTION", category, what, detail);
        }

        public static void Section(string title)
        {
            if (!Enabled)
                return;

            string line =
                $"{Timestamp()} | ===== {title} =====";
            AppendRaw(line, alsoConsole: true, LogType.Log);
        }

        public static void Block(string category, string title, string body)
        {
            if (!Enabled)
                return;

            var sb = new StringBuilder(body != null ? body.Length + 128 : 128);
            sb.Append(Timestamp()).Append(" | BLOCK | ").Append(category).Append(" | ").Append(title);
            AppendRaw(sb.ToString(), alsoConsole: true, LogType.Log);
            if (!string.IsNullOrEmpty(body))
            {
                using var reader = new StringReader(body);
                string line;
                while ((line = reader.ReadLine()) != null)
                    AppendRaw("  | " + line, alsoConsole: false, LogType.Log);
            }
        }

        public static void ClearFile()
        {
            EnsureResolved();
            lock (Gate)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(s_LogPath) ?? "Logs");
                    File.WriteAllText(s_LogPath, string.Empty, Encoding.UTF8);
                    s_SessionHeaderWritten = false;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"{ConsolePrefix} clear failed: {ex.Message}");
                }
            }

            if (s_Enabled)
                WriteSessionHeader("CLEARED");
        }

        private static void EnsureResolved()
        {
            if (s_Resolved)
                return;

            s_Resolved = true;
#if UNITY_EDITOR
            s_Enabled = EditorPrefs.GetBool(EditorPrefsKey, false);
            s_MirrorUnity = EditorPrefs.GetBool(MirrorUnityKey, true);
#else
            s_Enabled = false;
            s_MirrorUnity = false;
#if DEVELOPMENT_BUILD
            s_Enabled = PlayerPrefs.GetInt(EditorPrefsKey, 0) != 0;
            s_MirrorUnity = PlayerPrefs.GetInt(MirrorUnityKey, 1) != 0;
#endif
#endif
            string projectRoot = Directory.GetParent(Application.dataPath)?.FullName
                                 ?? Application.dataPath;
            s_LogPath = Path.Combine(projectRoot, "Logs", FileName);
        }

        private static void SyncMirrorHook()
        {
            bool want = s_Enabled && s_MirrorUnity;
            if (want && !s_MirrorHooked)
            {
                Application.logMessageReceivedThreaded += OnUnityLog;
                s_MirrorHooked = true;
            }
            else if (!want && s_MirrorHooked)
            {
                Application.logMessageReceivedThreaded -= OnUnityLog;
                s_MirrorHooked = false;
            }
        }

        private static void OnUnityLog(string condition, string stackTrace, LogType type)
        {
            if (!s_Enabled || !s_MirrorUnity)
                return;
            // Avoid feedback loops from our own console lines.
            if (condition != null && condition.StartsWith(ConsolePrefix, StringComparison.Ordinal))
                return;

            string detail = type == LogType.Exception || type == LogType.Error
                ? TrimStack(stackTrace)
                : null;
            Write("UNITY", type.ToString(), Truncate(condition, 500), detail, echoConsole: false);
        }

        private static void WriteSessionHeader(string reason)
        {
            EnsureResolved();
            Directory.CreateDirectory(Path.GetDirectoryName(s_LogPath) ?? "Logs");
            string header =
                $"{Timestamp()} | ===== DEV SESSION {reason} ===== unity={Application.unityVersion} " +
                $"platform={Application.platform} product={Application.productName}";
            AppendRaw(header, alsoConsole: true, LogType.Log);
            s_SessionHeaderWritten = true;
        }

        private static void FlushSessionFooter()
        {
            AppendRaw($"{Timestamp()} | ===== DEV SESSION END =====", alsoConsole: true, LogType.Log);
        }

        private static void Write(
            string kind,
            string category,
            string action,
            string detail,
            LogType consoleType = LogType.Log,
            bool echoConsole = true)
        {
            EnsureResolved();
            if (!s_SessionHeaderWritten)
                WriteSessionHeader("AUTO");

            var sb = new StringBuilder(192);
            sb.Append(Timestamp());
            sb.Append(" | F").Append(Time.frameCount);
            sb.Append(" | T").Append(Time.time.ToString("F3"));
            sb.Append(" | ").Append(kind);
            sb.Append(" | ").Append(category ?? "-");
            sb.Append(" | ").Append(action ?? "-");
            if (!string.IsNullOrEmpty(detail))
                sb.Append(" | ").Append(Truncate(detail, 800));

            AppendRaw(sb.ToString(), echoConsole, consoleType);
        }

        private static void AppendRaw(string line, bool alsoConsole, LogType consoleType)
        {
            lock (Gate)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(s_LogPath) ?? "Logs");
                    File.AppendAllText(s_LogPath, line + "\n", Encoding.UTF8);
                }
                catch
                {
                    // Never break gameplay for logging I/O.
                }
            }

            if (!alsoConsole)
                return;

            string msg = ConsolePrefix + " " + line;
            switch (consoleType)
            {
                case LogType.Warning:
                    Debug.LogWarning(msg);
                    break;
                case LogType.Error:
                case LogType.Exception:
                    Debug.LogError(msg);
                    break;
                default:
                    Debug.Log(msg);
                    break;
            }
        }

        private static string Timestamp() => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");

        private static string Truncate(string s, int max)
        {
            if (string.IsNullOrEmpty(s) || s.Length <= max)
                return s;
            return s.Substring(0, max) + "…";
        }

        private static string TrimStack(string stack)
        {
            if (string.IsNullOrEmpty(stack))
                return null;
            int nl = stack.IndexOf('\n');
            if (nl < 0)
                return Truncate(stack.Trim(), 300);
            return Truncate(stack.Substring(0, nl).Trim(), 300);
        }
    }
}
