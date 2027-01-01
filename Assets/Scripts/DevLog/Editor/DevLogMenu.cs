#if UNITY_EDITOR
using EtherealStar.Diagnostics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Editor entry points + Play Mode / scene breadcrumbs for DevLog.
/// </summary>
[InitializeOnLoad]
public static class DevLogMenu
{
    private const string EnablePath = "Tools/Dev Log/Enabled";
    private const string MirrorPath = "Tools/Dev Log/Mirror Unity Console";

    static DevLogMenu()
    {
        EditorApplication.playModeStateChanged += OnPlayMode;
        EditorSceneManager.sceneOpened += OnSceneOpened;
        EditorApplication.quitting += () =>
        {
            if (DevLog.Enabled)
                DevLog.Section("EDITOR QUITTING");
        };
    }

    [MenuItem(EnablePath)]
    private static void ToggleEnabled()
    {
        DevLog.Enabled = !DevLog.Enabled;
        Menu.SetChecked(EnablePath, DevLog.Enabled);
        EditorUtility.DisplayDialog(
            "Dev Log",
            DevLog.Enabled
                ? $"ON — writing to:\n{DevLog.LogPath}\n\nTell the agent: \"read Logs/dev-session.log\""
                : "OFF",
            "OK");
    }

    [MenuItem(EnablePath, true)]
    private static bool ToggleEnabledValidate()
    {
        Menu.SetChecked(EnablePath, DevLog.Enabled);
        return true;
    }

    [MenuItem(MirrorPath)]
    private static void ToggleMirror()
    {
        DevLog.MirrorUnityLogs = !DevLog.MirrorUnityLogs;
        Menu.SetChecked(MirrorPath, DevLog.MirrorUnityLogs);
    }

    [MenuItem(MirrorPath, true)]
    private static bool ToggleMirrorValidate()
    {
        Menu.SetChecked(MirrorPath, DevLog.MirrorUnityLogs);
        return true;
    }

    [MenuItem("Tools/Dev Log/Open Log File")]
    private static void OpenLog()
    {
        string path = DevLog.LogPath;
        if (!System.IO.File.Exists(path))
        {
            DevLog.ClearFile();
            if (DevLog.Enabled)
                DevLog.Info("DevLog", "Created empty log file");
        }

        EditorUtility.OpenWithDefaultApp(path);
    }

    [MenuItem("Tools/Dev Log/Reveal Log Folder")]
    private static void RevealFolder()
    {
        string path = DevLog.LogPath;
        string dir = System.IO.Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            System.IO.Directory.CreateDirectory(dir);
            EditorUtility.RevealInFinder(dir);
        }
    }

    [MenuItem("Tools/Dev Log/Clear Log File")]
    private static void ClearLog()
    {
        DevLog.ClearFile();
        Debug.Log($"{DevLog.ConsolePrefix} Cleared {DevLog.LogPath}");
    }

    [MenuItem("Tools/Dev Log/Write Marker Now")]
    private static void Marker()
    {
        bool was = DevLog.Enabled;
        if (!was)
            DevLog.Enabled = true;
        DevLog.Section($"MANUAL MARKER selection={Selection.activeObject}");
        DevLog.Action("Editor", "ManualMarker", $"scene={SceneManager.GetActiveScene().path}");
        if (!was)
        {
            // leave enabled — user asked for a marker; they can toggle off
        }
    }

    private static void OnPlayMode(PlayModeStateChange state)
    {
        if (!DevLog.Enabled)
            return;

        switch (state)
        {
            case PlayModeStateChange.ExitingEditMode:
                DevLog.Section("ENTER PLAY MODE");
                DevLog.Event("Editor", "ExitingEditMode", SceneManager.GetActiveScene().path);
                break;
            case PlayModeStateChange.EnteredPlayMode:
                DevLog.Event("Editor", "EnteredPlayMode", SceneManager.GetActiveScene().path);
                break;
            case PlayModeStateChange.ExitingPlayMode:
                DevLog.Section("EXIT PLAY MODE");
                DevLog.Event("Editor", "ExitingPlayMode");
                break;
            case PlayModeStateChange.EnteredEditMode:
                DevLog.Event("Editor", "EnteredEditMode");
                break;
        }
    }

    private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
    {
        if (!DevLog.Enabled)
            return;
        DevLog.Event("Editor", "SceneOpened", $"{scene.path} mode={mode}");
    }
}
#endif

namespace EtherealStar.Diagnostics.Editor
{
}
