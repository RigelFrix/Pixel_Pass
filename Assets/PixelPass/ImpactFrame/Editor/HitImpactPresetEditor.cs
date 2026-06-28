#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace PixelPass.Editor
{
    [CustomEditor(typeof(HitImpactPreset))]
    public sealed class HitImpactPresetEditor : UnityEditor.Editor
    {
        private ReorderableList m_StepList;
        private int m_SelectedStepIndex = -1;
        private UnityEditor.Editor m_StepEditor;

        private void OnEnable()
        {
            SerializedProperty stepsProperty = serializedObject.FindProperty("steps");
            m_StepList = new ReorderableList(serializedObject, stepsProperty, true, true, true, true)
            {
                drawHeaderCallback = rect => EditorGUI.LabelField(rect, "Steps"),
                elementHeight = EditorGUIUtility.singleLineHeight * 2f + 6f,
                drawElementCallback = DrawStepElement,
                onSelectCallback = list => m_SelectedStepIndex = list.index,
                onAddCallback = list =>
                {
                    int index = list.serializedProperty.arraySize;
                    list.serializedProperty.arraySize++;
                    SerializedProperty element = list.serializedProperty.GetArrayElementAtIndex(index);
                    element.FindPropertyRelative("label").stringValue = $"Step {index + 1}";
                    element.FindPropertyRelative("step").objectReferenceValue = null;
                    m_SelectedStepIndex = index;
                },
                onRemoveCallback = list =>
                {
                    ReorderableList.defaultBehaviours.DoRemoveButton(list);
                    m_SelectedStepIndex = Mathf.Clamp(m_SelectedStepIndex, 0, list.serializedProperty.arraySize - 1);
                    if (list.serializedProperty.arraySize == 0)
                    {
                        m_SelectedStepIndex = -1;
                    }
                }
            };
        }

        private void OnDisable()
        {
            DestroyStepEditor();
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            HitImpactPreset preset = (HitImpactPreset)target;

            EditorGUILayout.LabelField("Hit Impact Preset", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Preset = timing chain + combat scaling.\n" +
                "Each step's look (B/W crush, threshold, mask) lives on the Step asset below — edit it inline or duplicate it so this preset has its own copy.",
                MessageType.Info);

            DrawStepActions(preset);
            DrawPreviewButton(preset);
            DrawTimelineSummary(preset);

            EditorGUILayout.Space(6f);
            m_StepList.DoLayoutList();
            DrawSelectedStepInspector(preset);

            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("Combat Scaling", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("scaling"), true);

            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("Target Mask", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("useTargetLayerFromContext"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("fallbackTargetLayers"));

            if (serializedObject.ApplyModifiedProperties())
            {
                EditorUtility.SetDirty(preset);
            }
        }

        private void DrawStepElement(Rect rect, int index, bool isActive, bool isFocused)
        {
            SerializedProperty stepsProperty = serializedObject.FindProperty("steps");
            SerializedProperty element = stepsProperty.GetArrayElementAtIndex(index);
            float line = EditorGUIUtility.singleLineHeight;
            EditorGUI.PropertyField(new Rect(rect.x, rect.y + 2f, rect.width, line), element.FindPropertyRelative("label"));
            EditorGUI.PropertyField(new Rect(rect.x, rect.y + line + 4f, rect.width, line), element.FindPropertyRelative("step"));
        }

        private void DrawStepActions(HitImpactPreset preset)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Assign Default Step"))
                {
                    AssignDefaultStep(preset);
                }

                using (new EditorGUI.DisabledScope(GetSelectedStep(preset) == null))
                {
                    if (GUILayout.Button("Duplicate Step For Preset"))
                    {
                        DuplicateSelectedStepForPreset(preset);
                    }
                }
            }
        }

        private void DrawSelectedStepInspector(HitImpactPreset preset)
        {
            HitImpactStep step = GetSelectedStep(preset);
            if (step == null)
            {
                if (preset.StepCount == 0)
                {
                    EditorGUILayout.HelpBox("No steps yet. Click + on the list or Assign Default Step.", MessageType.Warning);
                }
                else if (m_SelectedStepIndex < 0)
                {
                    EditorGUILayout.HelpBox("Select a step in the list above to edit its visual settings here.", MessageType.None);
                }
                else
                {
                    EditorGUILayout.HelpBox("Selected step slot is empty. Drag a HitImpactStep asset into the Step field, or use Assign Default Step.", MessageType.Warning);
                }

                return;
            }

            EditorGUILayout.Space(8f);
            EditorGUILayout.LabelField("Step Visuals", EditorStyles.boldLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.ObjectField("Editing", step, typeof(HitImpactStep), false);
                if (GUILayout.Button("Ping", GUILayout.Width(48f)))
                {
                    EditorGUIUtility.PingObject(step);
                }
            }

            DestroyStepEditor();
            m_StepEditor = CreateEditor(step);
            m_StepEditor.OnInspectorGUI();
        }

        private HitImpactStep GetSelectedStep(HitImpactPreset preset)
        {
            if (m_SelectedStepIndex < 0 || preset.Steps == null || m_SelectedStepIndex >= preset.Steps.Length)
            {
                return null;
            }

            return preset.Steps[m_SelectedStepIndex]?.step;
        }

        private void AssignDefaultStep(HitImpactPreset preset)
        {
            const string defaultStepPath = "Assets/PixelPass/ImpactFrame/Profiles/HitImpact_Step_BlackWhite.asset";
            HitImpactStep defaultStep = AssetDatabase.LoadAssetAtPath<HitImpactStep>(defaultStepPath);
            if (defaultStep == null)
            {
                EditorUtility.DisplayDialog(
                    "Hit Impact",
                    $"Default step not found at:\n{defaultStepPath}\n\nRun Tools/Pixel Pass/Hit Impact/Apply Project Setup first.",
                    "OK");
                return;
            }

            Undo.RecordObject(preset, "Assign Default Step");
            SerializedProperty stepsProperty = serializedObject.FindProperty("steps");
            if (stepsProperty.arraySize == 0)
            {
                stepsProperty.arraySize = 1;
                m_SelectedStepIndex = 0;
            }

            int index = m_SelectedStepIndex >= 0 ? m_SelectedStepIndex : 0;
            SerializedProperty element = stepsProperty.GetArrayElementAtIndex(index);
            if (string.IsNullOrEmpty(element.FindPropertyRelative("label").stringValue))
            {
                element.FindPropertyRelative("label").stringValue = "Impact";
            }

            element.FindPropertyRelative("step").objectReferenceValue = defaultStep;
            serializedObject.ApplyModifiedProperties();
            EditorUtility.SetDirty(preset);
            AssetDatabase.SaveAssets();
        }

        private void DuplicateSelectedStepForPreset(HitImpactPreset preset)
        {
            HitImpactStep source = GetSelectedStep(preset);
            if (source == null)
            {
                return;
            }

            string folder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(preset));
            string assetPath = AssetDatabase.GenerateUniqueAssetPath(Path.Combine(folder, $"{preset.name}_Step.asset"));

            HitImpactStep copy = Instantiate(source);
            copy.name = Path.GetFileNameWithoutExtension(assetPath);
            AssetDatabase.CreateAsset(copy, assetPath);
            AssetDatabase.SaveAssets();

            SerializedProperty stepsProperty = serializedObject.FindProperty("steps");
            SerializedProperty element = stepsProperty.GetArrayElementAtIndex(Mathf.Max(m_SelectedStepIndex, 0));
            element.FindPropertyRelative("step").objectReferenceValue = copy;
            serializedObject.ApplyModifiedProperties();
            EditorUtility.SetDirty(preset);
            EditorGUIUtility.PingObject(copy);
        }

        private void DestroyStepEditor()
        {
            if (m_StepEditor != null)
            {
                DestroyImmediate(m_StepEditor);
                m_StepEditor = null;
            }
        }

        private void DrawTimelineSummary(HitImpactPreset preset)
        {
            if (preset.StepCount == 0)
            {
                return;
            }

            float time = 0f;
            for (int i = 0; i < preset.StepCount; i++)
            {
                HitImpactStep step = preset.Steps[i]?.step;
                if (step == null)
                {
                    continue;
                }

                float end = time + step.duration;
                EditorGUILayout.LabelField($"{i + 1}. {preset.Steps[i].label}", $"{time:0.00}s → {end:0.00}s");
                time = end;
            }
        }

        private void DrawPreviewButton(HitImpactPreset preset)
        {
            using (new EditorGUI.DisabledScope(!Application.isPlaying || preset.StepCount == 0))
            {
                if (GUILayout.Button("Preview Preset (Play Mode)"))
                {
                    HitImpactService.Play(preset, HitImpactEditorPreview.CreatePreviewContext());
                }
            }

            if (!Application.isPlaying)
            {
                EditorGUILayout.HelpBox(
                    "Enter Play Mode. Assign HitImpactPlayer → Target Object to your character, then preview.",
                    MessageType.None);
            }
        }
    }
}
#endif
