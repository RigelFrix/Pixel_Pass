using UnityEditor;
using UnityEngine;

namespace PixelPass.World.Editor
{
    [CustomEditor(typeof(PixelPassWorldLighting))]
    public class PixelPassWorldLightingEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var lighting = (PixelPassWorldLighting)target;
            EditorGUILayout.Space(8f);
            EditorGUILayout.HelpBox(
                "Cloud shade uses any repeating grayscale noise. The Vefects equalized Perlin is a good " +
                "default — denser/sparser clouds = Density + Threshold; patch shape = Formation sliders.",
                MessageType.Info);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Use Vefects Perlin Noise"))
            {
                Texture2D perlin = AssetDatabase.LoadAssetAtPath<Texture2D>(
                    PixelPassWorldLighting.DefaultVefectsPerlinPath);
                if (perlin == null)
                {
                    EditorUtility.DisplayDialog(
                        "Missing texture",
                        "Could not find:\n" + PixelPassWorldLighting.DefaultVefectsPerlinPath,
                        "OK");
                }
                else
                {
                    Undo.RecordObject(lighting, "Assign Vefects Perlin");
                    lighting.CloudNoise = perlin;
                    lighting.Publish();
                    EditorUtility.SetDirty(lighting);
                }
            }

            if (GUILayout.Button("Dylearn Cloud Defaults"))
            {
                Undo.RecordObject(lighting, "Dylearn Cloud Defaults");
                lighting.ApplyDylearnCloudDefaults();
                lighting.Publish();
                EditorUtility.SetDirty(lighting);
            }
            EditorGUILayout.EndHorizontal();

            if (GUILayout.Button("Apply Dylearn Daylight Sun"))
            {
                Undo.RecordObject(lighting, "Apply Dylearn Daylight");
                if (lighting.DirectionalLight != null)
                    Undo.RecordObject(lighting.DirectionalLight, "Apply Dylearn Daylight");
                lighting.ApplyDaylightSun();
                lighting.Publish();
                EditorUtility.SetDirty(lighting);
                if (lighting.DirectionalLight != null)
                    EditorUtility.SetDirty(lighting.DirectionalLight);
            }
        }
    }
}
