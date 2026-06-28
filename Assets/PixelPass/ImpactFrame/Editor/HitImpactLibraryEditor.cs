#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace PixelPass.Editor
{
    [CustomEditor(typeof(HitImpactLibrary))]
    public sealed class HitImpactLibraryEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            EditorGUILayout.LabelField("Hit Impact Library", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Resolves combat context into a preset at runtime.", MessageType.None);

            EditorGUILayout.PropertyField(serializedObject.FindProperty("defaultPreset"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("lightHit"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("mediumHit"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("heavyHit"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("critHit"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("finisherHit"));

            EditorGUILayout.Space(4f);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("mediumDamageThreshold"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("heavyDamageThreshold"));

            serializedObject.ApplyModifiedProperties();
        }
    }
}
#endif
