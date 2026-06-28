#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace PixelPass.Editor
{
    [CustomEditor(typeof(HitImpactStep))]
    public sealed class HitImpactStepEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            EditorGUILayout.LabelField("Hit Impact Step", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Target Object color fills the masked hit target. Assign the character transform on HitImpactPlayer → Target Object. " +
                "Target Layers is only a fallback when no transform is provided at playback.",
                MessageType.Info);

            if (GUILayout.Button("Reset To Sample Defaults"))
            {
                HitImpactStep step = (HitImpactStep)target;
                Undo.RecordObject(step, "Reset Hit Impact Step");
                HitImpactStepDefaults.ApplyBlackWhite(step);
                EditorUtility.SetDirty(step);
            }

            EditorGUILayout.Space(4f);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("duration"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("intensityCurve"));

            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("Impact Colors", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("targetObjectColor"), new GUIContent("Target Object"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("backgroundColor"), new GUIContent("Background Color"));

            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("Target Isolation", EditorStyles.boldLabel);
            SerializedProperty useTargetMask = serializedObject.FindProperty("useTargetMask");
            EditorGUILayout.PropertyField(useTargetMask);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("targetLayers"));

            if (!useTargetMask.boolValue)
            {
                EditorGUILayout.Space(6f);
                EditorGUILayout.LabelField("Fullscreen Crush", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox("These settings apply only when Use Target Mask is off.", MessageType.None);
                EditorGUILayout.PropertyField(serializedObject.FindProperty("luminanceThreshold"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("luminanceFeather"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("screenFlip"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("invertTargetMask"));
            }

            DrawPreviewButton((HitImpactStep)target);

            serializedObject.ApplyModifiedProperties();
        }

        private static void DrawPreviewButton(HitImpactStep step)
        {
            EditorGUILayout.Space(6f);
            using (new EditorGUI.DisabledScope(!Application.isPlaying))
            {
                if (GUILayout.Button("Preview Step (Play Mode)"))
                {
                    HitImpactService.Play(step, HitImpactEditorPreview.CreatePreviewContext());
                }
            }

            if (!Application.isPlaying)
            {
                EditorGUILayout.HelpBox("Enter Play Mode, assign HitImpactPlayer → Target Object to your character, then preview.", MessageType.None);
            }
        }
    }
}
#endif
