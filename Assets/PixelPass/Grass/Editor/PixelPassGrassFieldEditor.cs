using PixelPass.Grass;
using UnityEditor;
using UnityEngine;

namespace PixelPass.Grass.Editor
{
    [CustomEditor(typeof(PixelPassGrassField))]
    public class PixelPassGrassFieldEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var field = (PixelPassGrassField)target;

            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("Grass Field", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Run Tools/Pixel Pass/Grass/Apply Setup once, then tweak PixelPassGrassSettings. " +
                "Characters need Pixel Pass/Grass Displacement + a Grass Character Driver in the scene.",
                MessageType.Info);

            if (GUILayout.Button("Regenerate Instances"))
            {
                Undo.RecordObject(field, "Regenerate Grass Instances");
                field.RegenerateInstances();
                EditorUtility.SetDirty(field);
            }

            if (GUILayout.Button("Sync Floor Size To Field"))
            {
                Undo.RecordObject(field, "Sync Grass Floor Size");
                field.SyncFloorToFieldSize();
            }
        }
    }
}
