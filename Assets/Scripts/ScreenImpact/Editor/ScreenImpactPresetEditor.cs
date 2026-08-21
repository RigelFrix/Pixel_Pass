using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(ScreenImpactPreset))]
public sealed class ScreenImpactPresetEditor : Editor
{
    private SerializedProperty priority;
    private SerializedProperty flashes;
    private readonly Dictionary<int, bool> stepFoldouts = new Dictionary<int, bool>();

    private void OnEnable()
    {
        priority = serializedObject.FindProperty("priority");
        flashes = serializedObject.FindProperty("flashes");
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        EditorGUILayout.PropertyField(priority);

        ScreenImpactPreset preset = (ScreenImpactPreset)target;
        EditorGUILayout.HelpBox(
            $"Total: {preset.TotalDuration:0.###}s  ·  {flashes.arraySize} step(s)\n" +
            "With Distort: Screen Color is solid ink/paper (no original chroma mix). Size lowers warp strength.",
            MessageType.Info);

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Impact Steps", EditorStyles.boldLabel);

        for (int i = 0; i < flashes.arraySize; i++)
            DrawStep(i);

        EditorGUILayout.Space(6f);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Add Black"))
                AppendStep(ScreenImpactTintFlash.DefaultBlack);
            if (GUILayout.Button("Add White"))
                AppendStep(ScreenImpactTintFlash.DefaultWhite);
            if (GUILayout.Button("Add Vefects Peak"))
                AppendStep(ScreenImpactTintFlash.DefaultVefectsPeak);
        }

        serializedObject.ApplyModifiedProperties();
    }

    private void DrawStep(int index)
    {
        SerializedProperty element = flashes.GetArrayElementAtIndex(index);
        SerializedProperty tint = element.FindPropertyRelative("tint");
        SerializedProperty duration = element.FindPropertyRelative("duration");
        SerializedProperty strength = element.FindPropertyRelative("strength");
        SerializedProperty screenDistort = element.FindPropertyRelative("screenDistort");

        if (!stepFoldouts.ContainsKey(index))
            stepFoldouts[index] = flashes.arraySize == 1 || index == 0;

        string title = BuildStepLabel(index, strength.floatValue > 0.001f, screenDistort.boolValue);

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                stepFoldouts[index] = EditorGUILayout.Foldout(stepFoldouts[index], title, true, EditorStyles.foldoutHeader);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("▲", GUILayout.Width(24f)) && index > 0)
                {
                    flashes.MoveArrayElement(index, index - 1);
                    SwapFoldout(index, index - 1);
                    return;
                }

                if (GUILayout.Button("▼", GUILayout.Width(24f)) && index < flashes.arraySize - 1)
                {
                    flashes.MoveArrayElement(index, index + 1);
                    SwapFoldout(index, index + 1);
                    return;
                }

                if (GUILayout.Button("✕", GUILayout.Width(24f)))
                {
                    flashes.DeleteArrayElementAtIndex(index);
                    stepFoldouts.Remove(index);
                    return;
                }
            }

            if (!stepFoldouts[index])
                return;

            EditorGUI.indentLevel++;
            EditorGUILayout.PropertyField(duration);
            EditorGUILayout.PropertyField(
                tint,
                new GUIContent(
                    "Screen Color",
                    screenDistort.boolValue
                        ? "Paper color of the smart grade. White = black objects on white; black = white objects on black."
                        : "Solid fullscreen flash. Strength 1 = solid fill."));
            EditorGUILayout.PropertyField(
                strength,
                new GUIContent(
                    "Strength",
                    screenDistort.boolValue
                        ? "How strongly the ink/paper remap applies (1 = full smart recolor)."
                        : "1 = solid Screen Color fill."));

            EditorGUILayout.Space(2f);
            EditorGUILayout.LabelField("Fade", EditorStyles.miniBoldLabel);
            SerializedProperty fadeIn = element.FindPropertyRelative("fadeIn");
            SerializedProperty fadeOut = element.FindPropertyRelative("fadeOut");
            EditorGUILayout.PropertyField(fadeIn, new GUIContent("Fade In"));
            if (fadeIn.boolValue)
            {
                EnsureFadeCurve(element.FindPropertyRelative("fadeInCurve"), true);
                EditorGUILayout.PropertyField(
                    element.FindPropertyRelative("fadeInCurve"),
                    new GUIContent("Fade In Curve", "X = normalized step time (0→1), Y = envelope weight."));
            }

            EditorGUILayout.PropertyField(fadeOut, new GUIContent("Fade Out"));
            if (fadeOut.boolValue)
            {
                EnsureFadeCurve(element.FindPropertyRelative("fadeOutCurve"), false);
                EditorGUILayout.PropertyField(
                    element.FindPropertyRelative("fadeOutCurve"),
                    new GUIContent("Fade Out Curve", "X = normalized step time (0→1), Y = envelope weight."));
            }

            EditorGUILayout.PropertyField(
                screenDistort,
                new GUIContent("Screen Distort", "Vefects warp + Boost/Contrast/Desaturate; Screen Color sets ink/paper."));

            if (screenDistort.boolValue)
            {
                EditorGUILayout.Space(2f);
                EditorGUILayout.LabelField("Vefects Custom Data", EditorStyles.miniBoldLabel);
                EditorGUILayout.PropertyField(element.FindPropertyRelative("distortIntensity"), new GUIContent("Intensity"));
                EditorGUILayout.PropertyField(
                    element.FindPropertyRelative("distortSize"),
                    new GUIContent("Size", "Noise scale + warp strength. Lower softens distortion (try 0.1–0.3)."));
                EditorGUILayout.PropertyField(
                    element.FindPropertyRelative("distortRadius"),
                    new GUIContent("Radius", "Warp reach from epicenter. ~1 = center; ~4+ = whole screen."));
                EditorGUILayout.PropertyField(element.FindPropertyRelative("distortAmount"), new GUIContent("Amount"));
                EditorGUILayout.PropertyField(element.FindPropertyRelative("distortBoost"), new GUIContent("Boost"));
                EditorGUILayout.PropertyField(
                    element.FindPropertyRelative("distortContrast"),
                    new GUIContent("Contrast", "Grade contrast + crushes texture midtones for solid smart recolor."));
                EditorGUILayout.PropertyField(element.FindPropertyRelative("distortDesaturate"), new GUIContent("Desaturate"));
            }

            EditorGUI.indentLevel--;
        }
    }

    private static void EnsureFadeCurve(SerializedProperty curveProperty, bool fadeIn)
    {
        if (curveProperty == null)
            return;

        AnimationCurve curve = curveProperty.animationCurveValue;
        if (curve != null && curve.length > 0)
            return;

        curveProperty.animationCurveValue = fadeIn
            ? ScreenImpactTintFlash.DefaultFadeInCurve
            : ScreenImpactTintFlash.DefaultFadeOutCurve;
    }

    private void SwapFoldout(int a, int b)
    {
        stepFoldouts.TryGetValue(a, out bool fa);
        stepFoldouts.TryGetValue(b, out bool fb);
        stepFoldouts[a] = fb;
        stepFoldouts[b] = fa;
    }

    private static string BuildStepLabel(int index, bool hasScreenColor, bool distort)
    {
        var parts = new List<string>(2);
        if (hasScreenColor)
            parts.Add("Color");
        if (distort)
            parts.Add("Distort");
        if (parts.Count == 0)
            return $"Step {index + 1}";
        return $"Step {index + 1} — {string.Join(" + ", parts)}";
    }

    private void AppendStep(ScreenImpactTintFlash flash)
    {
        flashes.arraySize++;
        int index = flashes.arraySize - 1;
        SerializedProperty element = flashes.GetArrayElementAtIndex(index);
        element.FindPropertyRelative("tint").colorValue = flash.tint;
        element.FindPropertyRelative("duration").floatValue = flash.duration;
        element.FindPropertyRelative("strength").floatValue = flash.strength;
        element.FindPropertyRelative("fadeIn").boolValue = flash.fadeIn;
        element.FindPropertyRelative("fadeOut").boolValue = flash.fadeOut;
        element.FindPropertyRelative("fadeInCurve").animationCurveValue =
            flash.fadeInCurve ?? ScreenImpactTintFlash.DefaultFadeInCurve;
        element.FindPropertyRelative("fadeOutCurve").animationCurveValue =
            flash.fadeOutCurve ?? ScreenImpactTintFlash.DefaultFadeOutCurve;
        element.FindPropertyRelative("screenDistort").boolValue = flash.screenDistort;
        element.FindPropertyRelative("distortIntensity").floatValue = flash.distortIntensity;
        element.FindPropertyRelative("distortSize").floatValue = flash.distortSize;
        element.FindPropertyRelative("distortRadius").floatValue = flash.distortRadius;
        element.FindPropertyRelative("distortAmount").floatValue = flash.distortAmount;
        element.FindPropertyRelative("distortBoost").floatValue = flash.distortBoost;
        element.FindPropertyRelative("distortContrast").floatValue = flash.distortContrast;
        element.FindPropertyRelative("distortDesaturate").floatValue = flash.distortDesaturate;
        stepFoldouts[index] = true;
    }
}
