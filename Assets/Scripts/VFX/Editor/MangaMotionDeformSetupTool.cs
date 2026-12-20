using UnityEditor;
using UnityEngine;

namespace EtherealStar.Vfx.Editor
{
    /// <summary>
    /// Creates or loads the editable <see cref="MangaMotionDeformConfig"/> ScriptableObject asset
    /// at <c>Assets/Settings/VFX/DefaultMangaMotionDeformConfig.asset</c> so designers can tune
    /// action-specific deformation, outline smear, color, and echo settings in the Unity Inspector.
    /// </summary>
    public static class MangaMotionDeformSetupTool
    {
        public const string DefaultConfigAssetPath = "Assets/Settings/VFX/DefaultMangaMotionDeformConfig.asset";

        [MenuItem("Tools/Ethereal Star/VFX/Create or Select Manga Motion Deform Config")]
        public static void CreateOrSelectConfig()
        {
            MangaMotionDeformConfig existing = AssetDatabase.LoadAssetAtPath<MangaMotionDeformConfig>(DefaultConfigAssetPath);
            if (existing == null)
            {
                if (!AssetDatabase.IsValidFolder("Assets/Settings/VFX"))
                {
                    AssetDatabase.CreateFolder("Assets/Settings", "VFX");
                }
                existing = ScriptableObject.CreateInstance<MangaMotionDeformConfig>();
                AssetDatabase.CreateAsset(existing, DefaultConfigAssetPath);
                AssetDatabase.SaveAssets();
            }
            Selection.activeObject = existing;
            EditorGUIUtility.PingObject(existing);
        }
    }
}
