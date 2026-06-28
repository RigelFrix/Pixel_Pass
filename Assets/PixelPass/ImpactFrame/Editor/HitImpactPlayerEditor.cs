#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace PixelPass.Editor
{
    [CustomEditor(typeof(HitImpactPlayer))]
    public sealed class HitImpactPlayerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            EditorGUILayout.LabelField("Hit Impact Player", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Combat entry point. Call PlayHit(damage, target, isCrit) from your hit code. " +
                "Target Object is used when PlayHit is called without a target transform.",
                MessageType.None);

            EditorGUILayout.PropertyField(serializedObject.FindProperty("library"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("targetCamera"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("targetObject"), new GUIContent("Target Object"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("debugPreset"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("playOnEnable"));

            serializedObject.ApplyModifiedProperties();
        }
    }
}
#endif
