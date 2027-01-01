using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace EtherealStar.ScreenImpact.Editor
{
    [CustomEditor(typeof(ScreenImpactPreset))]
    public sealed class ScreenImpactPresetEditor : UnityEditor.Editor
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
                "Warp = your distortion. LUT Core off by default. Mode VefectsRadius = Advanced ring; RadialLines = experimental star (wrong vs ref).",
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
                if (GUILayout.Button("Add Procedural Collision"))
                    AppendStep(ScreenImpactTintFlash.CreateProceduralCollisionStep());
                if (GUILayout.Button("Add Hybrid (Anime + Streaks)"))
                    AppendStep(ScreenImpactTintFlash.CreateAnimeVefectsHybridStep());
                if (GUILayout.Button("Add Vefects Overview"))
                    AppendStep(ScreenImpactTintFlash.CreateVefectsOverviewStep());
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

            SerializedProperty lutCoreForLabel = element.FindPropertyRelative("lutCore");
            SerializedProperty animeStageProp = element.FindPropertyRelative("animeStage");
            ScreenImpactAnimeStage animeStage = animeStageProp != null
                ? (ScreenImpactAnimeStage)animeStageProp.enumValueIndex
                : ScreenImpactAnimeStage.Off;
            string title = BuildStepLabel(
                index,
                strength.floatValue > 0.001f,
                screenDistort.boolValue,
                lutCoreForLabel != null && lutCoreForLabel.boolValue,
                animeStage);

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

                if (animeStageProp != null)
                {
                    EditorGUILayout.PropertyField(
                        animeStageProp,
                        new GUIContent(
                            "Anime Impact Stage",
                            "Off = legacy Screen Impact. Non-Off activates a directional sakuga beat with editable palette & subject-only silhouette."));
                    animeStage = (ScreenImpactAnimeStage)animeStageProp.enumValueIndex;
                }

                if (animeStage != ScreenImpactAnimeStage.Off)
                {
                    bool isProcedural = animeStage == ScreenImpactAnimeStage.ProceduralCollision;
                    bool isVefectsOverview = animeStage == ScreenImpactAnimeStage.VefectsOverview;
                    EditorGUILayout.Space(2f);
                    EditorGUILayout.LabelField(
                        isVefectsOverview ? "Vefects Overview Palette"
                            : (isProcedural ? "Procedural Collision Palette" : "Anime Palette & Geometry"),
                        EditorStyles.miniBoldLabel);
                    EditorGUILayout.PropertyField(
                        element.FindPropertyRelative("animeInkColor"),
                        new GUIContent(isVefectsOverview ? "Pitch Black Pole" : (isProcedural ? "Sumi Ink (Dark Pole / Silhouettes)" : "Ink (Black / Silhouette)")));
                    EditorGUILayout.PropertyField(
                        element.FindPropertyRelative("animePaperColor"),
                        new GUIContent(isVefectsOverview ? "Stark White Pole" : (isProcedural ? "Paper White (Light Pole / Core)" : "Paper (White Void / Shutter)")));

                    if (isVefectsOverview)
                    {
                        EditorGUILayout.PropertyField(
                            element.FindPropertyRelative("vefectsZapColor"),
                            new GUIContent("Zap Lightning Accent (Crimson)"));

                        EditorGUILayout.Space(2f);
                        EditorGUILayout.LabelField("Vefects Overview Impact (Demo Reference)", EditorStyles.miniBoldLabel);
                        EditorGUILayout.PropertyField(
                            element.FindPropertyRelative("vefectsWarpStrength"),
                            new GUIContent("Polar Radial Warp Strength"));
                        EditorGUILayout.PropertyField(
                            element.FindPropertyRelative("vefectsRingAmplitude"),
                            new GUIContent("Spiky Ring Scale (LUT Amplitude)"));
                        EditorGUILayout.PropertyField(
                            element.FindPropertyRelative("vefectsRingSpikes"),
                            new GUIContent("Spiky Ring Noise Teeth"));
                        EditorGUILayout.PropertyField(
                            element.FindPropertyRelative("vefectsZapIntensity"),
                            new GUIContent("Crimson Zap & Crack Tendrils"));
                        EditorGUILayout.PropertyField(
                            element.FindPropertyRelative("vefectsChromaSplit"),
                            new GUIContent("Radial Streak Chroma Glint"));
                        EditorGUILayout.PropertyField(
                            element.FindPropertyRelative("vefectsDomeGlowIntensity"),
                            new GUIContent("Center Shockwave Dome Glow"));
                        EditorGUILayout.PropertyField(
                            element.FindPropertyRelative("vefectsWorldContrast"),
                            new GUIContent("World Monochrome Contrast"));
                        EditorGUILayout.PropertyField(
                            element.FindPropertyRelative("animeBlurStrength"),
                            new GUIContent("Directional Motion Blur Strength"));
                        EditorGUILayout.PropertyField(
                            element.FindPropertyRelative("animeDirectionalBlurCohesion"),
                            new GUIContent("Sequence Directional Blur Cohesion"));
                        EditorGUILayout.PropertyField(
                            element.FindPropertyRelative("animeTargetEmphasis"),
                            new GUIContent("Target Recoil Emphasis"));
                        EditorGUILayout.PropertyField(
                            element.FindPropertyRelative("animeSubjectSilhouetteOnly"),
                            new GUIContent("Dual Actor Silhouette (Attacker + Target)"));
                        EditorGUI.indentLevel--;
                        return;
                    }

                    EditorGUILayout.PropertyField(
                        element.FindPropertyRelative("animeAccentColor"),
                        new GUIContent(isProcedural ? "Primary Force Accent (Ember)" : "Rear Accent (Acid Yellow)"));
                    EditorGUILayout.PropertyField(
                        element.FindPropertyRelative("animeRimColorA"),
                        new GUIContent(isProcedural ? "Secondary Kinetic Accent (Cyan)" : "Rim Accent A (Pink/Magenta)"));
                    EditorGUILayout.PropertyField(
                        element.FindPropertyRelative("animeRimColorB"),
                        new GUIContent(isProcedural ? "Contact Ignition Spark (Gold)" : "Rim Accent B (Crimson-Orange)"));

                    EditorGUILayout.Space(2f);
                    EditorGUILayout.LabelField(
                        isProcedural ? "Procedural Composition & Fluidity" : "Geometry",
                        EditorStyles.miniBoldLabel);
                    if (isProcedural)
                    {
                        EditorGUILayout.PropertyField(
                            element.FindPropertyRelative("animeProceduralStyle"),
                            new GUIContent("Composition Style", "Auto adapts style per collision; select one to lock for tuning."));
                    }
                    EditorGUILayout.PropertyField(
                        element.FindPropertyRelative("animeSphereRadius"),
                        new GUIContent(isProcedural ? "Base Cavity Scale" : "Blast Sphere Radius"));
                    EditorGUILayout.PropertyField(
                        element.FindPropertyRelative("animeSpikeIntensity"),
                        new GUIContent(isProcedural ? "Ink Spike & Shard Aggression" : "Ink Spike Intensity"));
                    if (isProcedural || animeStage == ScreenImpactAnimeStage.ReleaseBlur)
                    {
                        EditorGUILayout.PropertyField(
                            element.FindPropertyRelative("animeBlurStrength"),
                            new GUIContent("Directional Motion Blur Strength"));
                    }
                    if (isProcedural)
                    {
                        EditorGUILayout.PropertyField(
                            element.FindPropertyRelative("animeDirectionalBlurCohesion"),
                            new GUIContent("Sequence Directional Blur Cohesion"));
                        EditorGUILayout.PropertyField(
                            element.FindPropertyRelative("animeTargetEmphasis"),
                            new GUIContent("Target Emphasis (Flash / Shudder / Exit)"));
                        EditorGUILayout.PropertyField(
                            element.FindPropertyRelative("animeDistortionStrength"),
                            new GUIContent("Pinch & Shock Distortion"));
                        EditorGUILayout.PropertyField(
                            element.FindPropertyRelative("animeVariationAmount"),
                            new GUIContent("Per-Hit Procedural Variation"));

                        EditorGUILayout.Space(4f);
                        EditorGUILayout.LabelField("Vefects Character Streaks (Hybrid — 0 = Pure Original)", EditorStyles.miniBoldLabel);
                        EditorGUILayout.PropertyField(
                            element.FindPropertyRelative("animeCharStreakWarp"),
                            new GUIContent("Character Radial Streak Warp"));
                        EditorGUILayout.PropertyField(
                            element.FindPropertyRelative("animeCharStreakChroma"),
                            new GUIContent("Streak Tip Chroma Glint"));
                        EditorGUILayout.PropertyField(
                            element.FindPropertyRelative("animeCharStreakAfterglow"),
                            new GUIContent("Post-Wipe Edge Scratches"));
                        EditorGUILayout.PropertyField(
                            element.FindPropertyRelative("animeHybridSceneReadability"),
                            new GUIContent("Scene & Character Readability (Vefects Invert)"));
                    }
                    EditorGUILayout.PropertyField(
                        element.FindPropertyRelative("animeSubjectSilhouetteOnly"),
                        new GUIContent(isProcedural ? "Dual Actor Silhouette (Attacker + Target)" : "Subject-Only Silhouette"));
                    EditorGUI.indentLevel--;
                    return;
                }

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
                    new GUIContent(
                        "Screen Grade",
                        "Vefects Boost/Contrast/Desaturate + Screen Color polarity. Warp is only when Intensity > 0."));

                if (screenDistort.boolValue)
                {
                    EditorGUILayout.Space(2f);
                    EditorGUILayout.LabelField("Grade + optional warp", EditorStyles.miniBoldLabel);
                    EditorGUILayout.PropertyField(
                        element.FindPropertyRelative("distortIntensity"),
                        new GUIContent("Intensity (warp)", "Your radial noise distortion strength. Independent of LUT Core lines."));
                    EditorGUILayout.PropertyField(
                        element.FindPropertyRelative("distortSize"),
                        new GUIContent("Warp Size", "Warp noise only."));
                    EditorGUILayout.PropertyField(
                        element.FindPropertyRelative("distortRadius"),
                        new GUIContent("Warp Radius", "Warp reach. ~1 = center; ~4+ = whole screen."));
                    EditorGUILayout.PropertyField(element.FindPropertyRelative("distortAmount"), new GUIContent("Warp Amount"));
                    EditorGUILayout.PropertyField(element.FindPropertyRelative("distortBoost"), new GUIContent("Boost"));
                    EditorGUILayout.PropertyField(
                        element.FindPropertyRelative("distortContrast"),
                        new GUIContent("Contrast", "Grade contrast + crushes texture midtones for solid smart recolor."));
                    EditorGUILayout.PropertyField(element.FindPropertyRelative("distortDesaturate"), new GUIContent("Desaturate"));

                    EditorGUILayout.Space(2f);
                    EditorGUILayout.LabelField("Custom Data curves (Vefects)", EditorStyles.miniBoldLabel);
                    EditorGUILayout.HelpBox(
                        "X = normalized step time, Y = multiplier on the value above. Empty = hold at full.",
                        MessageType.None);
                    EditorGUILayout.PropertyField(
                        element.FindPropertyRelative("distortIntensityCurve"), new GUIContent("Intensity Curve"));
                    EditorGUILayout.PropertyField(
                        element.FindPropertyRelative("distortContrastCurve"), new GUIContent("Contrast Curve"));
                    EditorGUILayout.PropertyField(
                        element.FindPropertyRelative("distortBoostCurve"), new GUIContent("Boost Curve"));
                    EditorGUILayout.PropertyField(
                        element.FindPropertyRelative("distortDesaturateCurve"), new GUIContent("Desaturate Curve"));
                    EditorGUILayout.PropertyField(
                        element.FindPropertyRelative("distortSizeCurve"), new GUIContent("Warp Size Curve"));
                    EditorGUILayout.PropertyField(
                        element.FindPropertyRelative("polarityCurve"),
                        new GUIContent(
                            "Polarity Curve",
                            "Vefects Invert. Y ≥ 0.5 swaps ink and paper for that slice. Empty = never flip."));

                    EditorGUILayout.Space(2f);
                    EditorGUILayout.LabelField("Object floor", EditorStyles.miniBoldLabel);
                    SerializedProperty silhouetteFloor = element.FindPropertyRelative("silhouetteFloor");
                    EditorGUILayout.PropertyField(
                        silhouetteFloor,
                        new GUIContent(
                            "Floor Objects",
                            "Each object reads as one flat tone from its albedo, so textures and detailed meshes " +
                            "stop blending. Off = classify every pixel from the graded frame."));

                    if (silhouetteFloor.boolValue)
                    {
                        SerializedProperty mode = element.FindPropertyRelative("silhouetteMode");
                        EditorGUILayout.PropertyField(
                            mode,
                            new GUIContent(
                                "Mode",
                                "Silhouette: every object floods with ink against a paper background. " +
                                "Tone: each object picks its pole from its own albedo."));

                        if (mode.enumValueIndex == (int)ScreenImpactFloorMode.Tone)
                        {
                            SerializedProperty threshold = element.FindPropertyRelative("silhouetteThreshold");
                            if (threshold.floatValue <= 0f)
                                threshold.floatValue = 0.5f;
                            EditorGUILayout.PropertyField(
                                threshold,
                                new GUIContent("Tone Threshold", "Below = ink, above = paper (Screen Color)."));
                        }

                        EditorGUILayout.PropertyField(
                            element.FindPropertyRelative("silhouetteEdge"),
                            new GUIContent(
                                "Rim (px)",
                                "Cuts object boundaries in the opposite pole, so touching forms that floored " +
                                "to the same tone stay separate."));
                    }
                }

                EditorGUILayout.Space(2f);
                SerializedProperty lutCore = element.FindPropertyRelative("lutCore");
                EditorGUILayout.PropertyField(
                    lutCore,
                    new GUIContent("LUT Core", "Optional overlay in the same blit as warp/grade — not a separate pass."));

                if (lutCore.boolValue)
                {
                    EditorGUILayout.Space(2f);
                    EditorGUILayout.LabelField("LUT Core", EditorStyles.miniBoldLabel);
                    EditorGUILayout.PropertyField(
                        element.FindPropertyRelative("lutCoreMode"),
                        new GUIContent(
                            "Mode",
                            "VefectsRadius = Advanced exact (expanding ring). RadialLines = frac(angle×Amp) star — NOT the reference (Amp 5 → 5 spokes)."));
                    EditorGUILayout.PropertyField(
                        element.FindPropertyRelative("lutCoreAmount"),
                        new GUIContent("Amount", "Composite strength."));
                    EditorGUILayout.PropertyField(
                        element.FindPropertyRelative("lutCoreAmplitude"),
                        new GUIContent("Amplitude", "Radius: U scale (5). Lines: spoke count wraps."));
                    EditorGUILayout.PropertyField(
                        element.FindPropertyRelative("lutCoreDistortAmount"),
                        new GUIContent("Distort Amount", "Noise wobble (0.05)."));
                    EditorGUILayout.PropertyField(
                        element.FindPropertyRelative("lutCoreSize"),
                        new GUIContent("Size", "LUT Core noise X (peak = 1)."));
                    EnsureLutCorePanCurve(element.FindPropertyRelative("lutCorePanCurve"));
                    EditorGUILayout.PropertyField(
                        element.FindPropertyRelative("lutCorePanCurve"),
                        new GUIContent("Pan Curve", "Radius: expands ring. Lines: opens spoke reach."));
                    EnsureLutCoreSizeCurve(element.FindPropertyRelative("lutCoreSizeCurve"));
                    EditorGUILayout.PropertyField(
                        element.FindPropertyRelative("lutCoreSizeCurve"),
                        new GUIContent("Size Curve", "Vefects Custom2 Size 1→0.3→1."));
                }

                EditorGUI.indentLevel--;
            }
        }

        private static void EnsureLutCorePanCurve(SerializedProperty curveProperty)
        {
            if (curveProperty == null)
                return;

            AnimationCurve curve = curveProperty.animationCurveValue;
            if (curve != null && curve.length > 0)
                return;

            curveProperty.animationCurveValue = ScreenImpactTintFlash.DefaultLutCorePanCurve;
        }

        private static void EnsureLutCoreSizeCurve(SerializedProperty curveProperty)
        {
            if (curveProperty == null)
                return;

            AnimationCurve curve = curveProperty.animationCurveValue;
            if (curve != null && curve.length > 0)
                return;

            curveProperty.animationCurveValue = ScreenImpactTintFlash.DefaultLutCoreSizeCurve;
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

        private static string BuildStepLabel(int index, bool hasScreenColor, bool distort, bool lutCore, ScreenImpactAnimeStage animeStage)
        {
            if (animeStage == ScreenImpactAnimeStage.VefectsOverview)
                return $"Step {index + 1} — Vefects Overview Impact";
            if (animeStage == ScreenImpactAnimeStage.ProceduralCollision)
                return $"Step {index + 1} — Procedural Kinetic Impact (Original Anime)";
            if (animeStage != ScreenImpactAnimeStage.Off)
                return $"Step {index + 1} — Anime: {animeStage}";

            var parts = new List<string>(3);
            if (hasScreenColor)
                parts.Add("Color");
            if (distort)
                parts.Add("Distort");
            if (lutCore)
                parts.Add("LUT Core");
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
            element.FindPropertyRelative("distortIntensityCurve").animationCurveValue = flash.distortIntensityCurve;
            element.FindPropertyRelative("distortContrastCurve").animationCurveValue = flash.distortContrastCurve;
            element.FindPropertyRelative("distortBoostCurve").animationCurveValue = flash.distortBoostCurve;
            element.FindPropertyRelative("distortDesaturateCurve").animationCurveValue = flash.distortDesaturateCurve;
            element.FindPropertyRelative("distortSizeCurve").animationCurveValue = flash.distortSizeCurve;
            element.FindPropertyRelative("polarityCurve").animationCurveValue = flash.polarityCurve;
            element.FindPropertyRelative("silhouetteFloor").boolValue = flash.silhouetteFloor;
            element.FindPropertyRelative("silhouetteMode").enumValueIndex = (int)flash.silhouetteMode;
            element.FindPropertyRelative("silhouetteThreshold").floatValue = flash.silhouetteThreshold;
            element.FindPropertyRelative("silhouetteEdge").floatValue = flash.silhouetteEdge;
            element.FindPropertyRelative("lutCore").boolValue = flash.lutCore;
            element.FindPropertyRelative("lutCoreMode").enumValueIndex = (int)flash.lutCoreMode;
            element.FindPropertyRelative("lutCoreAmount").floatValue = flash.lutCoreAmount;
            element.FindPropertyRelative("lutCoreAmplitude").floatValue = flash.lutCoreAmplitude;
            element.FindPropertyRelative("lutCoreDistortAmount").floatValue = flash.lutCoreDistortAmount;
            element.FindPropertyRelative("lutCoreSize").floatValue = flash.lutCoreSize;
            element.FindPropertyRelative("lutCorePanCurve").animationCurveValue =
                flash.lutCorePanCurve ?? ScreenImpactTintFlash.DefaultLutCorePanCurve;
            element.FindPropertyRelative("lutCoreSizeCurve").animationCurveValue =
                flash.lutCoreSizeCurve ?? ScreenImpactTintFlash.DefaultLutCoreSizeCurve;
            element.FindPropertyRelative("animeStage").enumValueIndex = (int)flash.animeStage;
            element.FindPropertyRelative("animeInkColor").colorValue = flash.animeInkColor;
            element.FindPropertyRelative("animePaperColor").colorValue = flash.animePaperColor;
            element.FindPropertyRelative("animeAccentColor").colorValue = flash.animeAccentColor;
            element.FindPropertyRelative("animeRimColorA").colorValue = flash.animeRimColorA;
            element.FindPropertyRelative("animeRimColorB").colorValue = flash.animeRimColorB;
            element.FindPropertyRelative("animeSphereRadius").floatValue = flash.animeSphereRadius;
            element.FindPropertyRelative("animeSpikeIntensity").floatValue = flash.animeSpikeIntensity;
            element.FindPropertyRelative("animeBlurStrength").floatValue = flash.animeBlurStrength;
            element.FindPropertyRelative("animeSubjectSilhouetteOnly").boolValue = flash.animeSubjectSilhouetteOnly;
            element.FindPropertyRelative("animeProceduralStyle").intValue = (int)flash.animeProceduralStyle;
            element.FindPropertyRelative("animeTargetEmphasis").floatValue = flash.animeTargetEmphasis;
            element.FindPropertyRelative("animeDistortionStrength").floatValue = flash.animeDistortionStrength;
            element.FindPropertyRelative("animeVariationAmount").floatValue = flash.animeVariationAmount;
            element.FindPropertyRelative("animeCharStreakWarp").floatValue = flash.animeCharStreakWarp;
            element.FindPropertyRelative("animeCharStreakChroma").floatValue = flash.animeCharStreakChroma;
            element.FindPropertyRelative("animeCharStreakAfterglow").floatValue = flash.animeCharStreakAfterglow;
            element.FindPropertyRelative("animeHybridSceneReadability").floatValue = flash.animeHybridSceneReadability;
            element.FindPropertyRelative("vefectsWarpStrength").floatValue = flash.vefectsWarpStrength;
            element.FindPropertyRelative("vefectsRingAmplitude").floatValue = flash.vefectsRingAmplitude;
            element.FindPropertyRelative("vefectsRingSpikes").floatValue = flash.vefectsRingSpikes;
            element.FindPropertyRelative("vefectsZapIntensity").floatValue = flash.vefectsZapIntensity;
            element.FindPropertyRelative("vefectsZapColor").colorValue = flash.vefectsZapColor;
            element.FindPropertyRelative("vefectsChromaSplit").floatValue = flash.vefectsChromaSplit;
            element.FindPropertyRelative("vefectsDomeGlowIntensity").floatValue = flash.vefectsDomeGlowIntensity;
            element.FindPropertyRelative("vefectsWorldContrast").floatValue = flash.vefectsWorldContrast;
            stepFoldouts[index] = true;
        }
    }
}
