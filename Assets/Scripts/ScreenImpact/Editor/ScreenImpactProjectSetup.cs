using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

[InitializeOnLoad]
public static class ScreenImpactProjectSetup
{
    private const string RootFolder = "Assets/Scripts/ScreenImpact";
    private const string ResourcesFolder = "Assets/Scripts/ScreenImpact/Resources";
    private const string ShaderPath = "Assets/Scripts/ScreenImpact/Shaders/ScreenImpactFilter.shader";
    private const string MaterialPath = "Assets/Scripts/ScreenImpact/Resources/ScreenImpact/ScreenImpactFilter.mat";
    private const string SilhouetteShaderPath = "Assets/Scripts/ScreenImpact/Shaders/ScreenImpactSilhouette.shader";
    private const string SilhouetteMaterialPath =
        "Assets/Scripts/ScreenImpact/Resources/ScreenImpact/ScreenImpactSilhouette.mat";
    private const string HitPresetPath = "Assets/Scripts/ScreenImpact/Presets/HitImpact_BWFlash.asset";
    private const string VefectsPresetPath = "Assets/Scripts/ScreenImpact/Presets/HitImpact_VefectsFrame.asset";
    private const string PcRendererPath = "Assets/Settings/PC_Renderer.asset";
    private const string MobileRendererPath = "Assets/Settings/Mobile_Renderer.asset";

    static ScreenImpactProjectSetup()
    {
        EditorApplication.delayCall += EnsureWired;
    }

    private static void EnsureWired()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
        if (shader == null)
            return;

        Material material = EnsureMaterial(shader);
        Material silhouette = EnsureSilhouetteMaterial();
        EnsureRendererFeature(PcRendererPath, material, silhouette);
        EnsureRendererFeature(MobileRendererPath, material, silhouette);

        if (AssetDatabase.LoadAssetAtPath<ScreenImpactPreset>(HitPresetPath) == null)
            EnsureHitPreset(forceDefaults: true);
    }

    [MenuItem("Tools/Screen Impact/Apply Setup")]
    public static void ApplySetup()
    {
        EnsureFolders();

        Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
        if (shader == null)
            throw new FileNotFoundException($"Could not find screen impact shader at {ShaderPath}.");

        Material material = EnsureMaterial(shader);
        Material silhouette = EnsureSilhouetteMaterial();
        EnsureRendererFeature(PcRendererPath, material, silhouette);
        EnsureRendererFeature(MobileRendererPath, material, silhouette);
        EnsureHitPreset(forceDefaults: true);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("Screen Impact: setup applied (renderer features + HitImpact_BWFlash preset).");
    }

    [MenuItem("Tools/Screen Impact/Create HitImpact_BWFlash Preset")]
    public static void CreateHitPresetMenu()
    {
        EnsureFolders();
        ScreenImpactPreset preset = EnsureHitPreset(forceDefaults: true);
        Selection.activeObject = preset;
        EditorGUIUtility.PingObject(preset);
    }

    /// <summary>
    /// One step that reproduces VFX_Impact_Frame_01 through the Director instead of the
    /// separate Port driver: same 1s lifetime, same Custom Data curves, same scales.
    /// Kept as its own asset so hand-tuned values in HitImpact_BWFlash survive.
    /// </summary>
    [MenuItem("Tools/Screen Impact/Create Vefects Frame Preset")]
    public static ScreenImpactPreset CreateVefectsFramePreset()
    {
        EnsureFolders();

        ScreenImpactPreset preset = AssetDatabase.LoadAssetAtPath<ScreenImpactPreset>(VefectsPresetPath);
        if (preset == null)
        {
            preset = ScriptableObject.CreateInstance<ScreenImpactPreset>();
            preset.name = "HitImpact_VefectsFrame";
            AssetDatabase.CreateAsset(preset, VefectsPresetPath);
        }

        SerializedObject so = new SerializedObject(preset);
        so.FindProperty("priority").intValue = 10;
        SerializedProperty flashes = so.FindProperty("flashes");
        flashes.arraySize = 1;

        SerializedProperty step = flashes.GetArrayElementAtIndex(0);
        SetFlash(step, Color.white, 1f, 1f, screenDistort: true);
        step.FindPropertyRelative("distortIntensity").floatValue = 4f;
        step.FindPropertyRelative("distortSize").floatValue = 1f;
        step.FindPropertyRelative("distortBoost").floatValue = 2f;
        step.FindPropertyRelative("distortContrast").floatValue = 10f;
        step.FindPropertyRelative("distortDesaturate").floatValue = 1f;
        step.FindPropertyRelative("polarityCurve").animationCurveValue =
            ScreenImpactTintFlash.DefaultPolarityCurve;

        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(preset);
        AssetDatabase.SaveAssets();

        Selection.activeObject = preset;
        EditorGUIUtility.PingObject(preset);
        Debug.Log(
            "Screen Impact: HitImpact_VefectsFrame created. Assign it to the Screen Impact Test Trigger " +
            "on the Player, then press F.");
        return preset;
    }

    [MenuItem("Tools/Screen Impact/Add Director + Test Trigger To Selection")]
    public static void AddTestRigToSelection()
    {
        GameObject selected = Selection.activeGameObject;
        if (selected == null)
        {
            Debug.LogWarning("Screen Impact: select a GameObject (e.g. the player) first.");
            return;
        }

        ScreenImpactDirector director = Object.FindAnyObjectByType<ScreenImpactDirector>();
        if (director == null)
        {
            GameObject host = new GameObject("ScreenImpactDirector");
            director = host.AddComponent<ScreenImpactDirector>();
            Undo.RegisterCreatedObjectUndo(host, "Create Screen Impact Director");
        }

        ScreenImpactTestTrigger trigger = selected.GetComponent<ScreenImpactTestTrigger>();
        if (trigger == null)
            trigger = Undo.AddComponent<ScreenImpactTestTrigger>(selected);

        SerializedObject so = new SerializedObject(trigger);
        so.FindProperty("preset").objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<ScreenImpactPreset>(HitPresetPath);
        so.FindProperty("director").objectReferenceValue = director;
        so.FindProperty("impactCenter").objectReferenceValue = selected.transform;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(trigger);

        Selection.activeObject = trigger;
        Debug.Log("Screen Impact: director + test trigger ready. Press F in Play Mode to fire HitImpact_BWFlash.");
    }

    private static void EnsureFolders()
    {
        EnsureFolder("Assets/Scripts", "ScreenImpact");
        EnsureFolder(RootFolder, "Resources");
        EnsureFolder(ResourcesFolder, "ScreenImpact");
        EnsureFolder(RootFolder, "Presets");
        EnsureFolder(RootFolder, "Shaders");
        EnsureFolder(RootFolder, "Editor");
    }

    private static void EnsureFolder(string parent, string folderName)
    {
        string fullPath = Path.Combine(parent, folderName).Replace("\\", "/");
        if (!AssetDatabase.IsValidFolder(fullPath))
            AssetDatabase.CreateFolder(parent, folderName);
    }

    private static Material EnsureMaterial(Shader shader)
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material == null)
        {
            material = new Material(shader)
            {
                name = "ScreenImpactFilter"
            };
            AssetDatabase.CreateAsset(material, MaterialPath);
            return material;
        }

        if (material.shader != shader)
        {
            material.shader = shader;
            EditorUtility.SetDirty(material);
        }

        return material;
    }

    /// <summary>
    /// The silhouette shader is Hidden and only ever used as an override shader, so nothing
    /// references it. This material is what keeps it out of the build stripper.
    /// </summary>
    private static Material EnsureSilhouetteMaterial()
    {
        Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(SilhouetteShaderPath);
        if (shader == null)
            return null;

        Material material = AssetDatabase.LoadAssetAtPath<Material>(SilhouetteMaterialPath);
        if (material == null)
        {
            material = new Material(shader)
            {
                name = "ScreenImpactSilhouette"
            };
            AssetDatabase.CreateAsset(material, SilhouetteMaterialPath);
            return material;
        }

        if (material.shader != shader)
        {
            material.shader = shader;
            EditorUtility.SetDirty(material);
        }

        return material;
    }

    private static ScreenImpactPreset EnsureHitPreset(bool forceDefaults)
    {
        ScreenImpactPreset preset = AssetDatabase.LoadAssetAtPath<ScreenImpactPreset>(HitPresetPath);
        bool created = false;
        if (preset == null)
        {
            preset = ScriptableObject.CreateInstance<ScreenImpactPreset>();
            preset.name = "HitImpact_BWFlash";
            AssetDatabase.CreateAsset(preset, HitPresetPath);
            created = true;
        }

        if (created || forceDefaults)
        {
            SerializedObject so = new SerializedObject(preset);
            so.FindProperty("priority").intValue = 10;
            SerializedProperty flashes = so.FindProperty("flashes");
            flashes.arraySize = 3;
            SetFlash(flashes.GetArrayElementAtIndex(0), Color.black, 0.04f, 1f, false);
            SetFlash(flashes.GetArrayElementAtIndex(1), Color.white, 0.08f, 1f, true);
            SetFlash(flashes.GetArrayElementAtIndex(2), Color.black, 0.04f, 1f, false);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(preset);
        }

        return preset;
    }

    private static void SetFlash(
        SerializedProperty element,
        Color tint,
        float duration,
        float strength,
        bool screenDistort)
    {
        element.FindPropertyRelative("tint").colorValue = tint;
        element.FindPropertyRelative("duration").floatValue = duration;
        element.FindPropertyRelative("strength").floatValue = strength;
        element.FindPropertyRelative("fadeIn").boolValue = false;
        element.FindPropertyRelative("fadeOut").boolValue = false;
        element.FindPropertyRelative("fadeInCurve").animationCurveValue = ScreenImpactTintFlash.DefaultFadeInCurve;
        element.FindPropertyRelative("fadeOutCurve").animationCurveValue = ScreenImpactTintFlash.DefaultFadeOutCurve;
        element.FindPropertyRelative("screenDistort").boolValue = screenDistort;
        element.FindPropertyRelative("distortIntensity").floatValue = 4f;
        element.FindPropertyRelative("distortSize").floatValue = 0.15f;
        element.FindPropertyRelative("distortRadius").floatValue = 4f;
        element.FindPropertyRelative("distortAmount").floatValue = 0.01f;
        element.FindPropertyRelative("distortBoost").floatValue = 2f;
        element.FindPropertyRelative("distortContrast").floatValue = 10f;
        element.FindPropertyRelative("distortDesaturate").floatValue = 1f;
        element.FindPropertyRelative("distortIntensityCurve").animationCurveValue =
            screenDistort ? ScreenImpactTintFlash.DefaultDistortIntensityCurve : ScreenImpactTintFlash.DefaultFlatCurve;
        element.FindPropertyRelative("distortContrastCurve").animationCurveValue =
            screenDistort ? ScreenImpactTintFlash.DefaultDistortContrastCurve : ScreenImpactTintFlash.DefaultFlatCurve;
        element.FindPropertyRelative("distortBoostCurve").animationCurveValue =
            screenDistort ? ScreenImpactTintFlash.DefaultDistortBoostCurve : ScreenImpactTintFlash.DefaultFlatCurve;
        element.FindPropertyRelative("distortDesaturateCurve").animationCurveValue =
            screenDistort ? ScreenImpactTintFlash.DefaultDistortDesaturateCurve : ScreenImpactTintFlash.DefaultFlatCurve;
        element.FindPropertyRelative("distortSizeCurve").animationCurveValue =
            screenDistort ? ScreenImpactTintFlash.DefaultDistortSizeCurve : ScreenImpactTintFlash.DefaultFlatCurve;
        element.FindPropertyRelative("polarityCurve").animationCurveValue = new AnimationCurve();
        element.FindPropertyRelative("silhouetteFloor").boolValue = screenDistort;
        element.FindPropertyRelative("silhouetteMode").enumValueIndex = (int)ScreenImpactFloorMode.Silhouette;
        element.FindPropertyRelative("silhouetteThreshold").floatValue = 0.5f;
        element.FindPropertyRelative("silhouetteEdge").floatValue = 2f;
        element.FindPropertyRelative("lutCore").boolValue = false;
        element.FindPropertyRelative("lutCoreMode").enumValueIndex = (int)ScreenImpactLutCoreMode.VefectsRadius;
        element.FindPropertyRelative("lutCoreAmount").floatValue = 1f;
        element.FindPropertyRelative("lutCoreAmplitude").floatValue = 5f;
        element.FindPropertyRelative("lutCoreDistortAmount").floatValue = 0.05f;
        element.FindPropertyRelative("lutCoreSize").floatValue = 1f;
        element.FindPropertyRelative("lutCorePanCurve").animationCurveValue =
            ScreenImpactTintFlash.DefaultLutCorePanCurve;
        element.FindPropertyRelative("lutCoreSizeCurve").animationCurveValue =
            ScreenImpactTintFlash.DefaultLutCoreSizeCurve;
    }

    private static void EnsureRendererFeature(string rendererPath, Material material, Material silhouetteMaterial)
    {
        UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
        if (rendererData == null)
            throw new FileNotFoundException($"Could not find renderer asset at {rendererPath}.");

        for (int i = rendererData.rendererFeatures.Count - 1; i >= 0; i--)
        {
            if (rendererData.rendererFeatures[i] == null)
                rendererData.rendererFeatures.RemoveAt(i);
        }

        ScreenImpactRendererFeature impactFeature = null;
        for (int i = rendererData.rendererFeatures.Count - 1; i >= 0; i--)
        {
            if (rendererData.rendererFeatures[i] is not ScreenImpactRendererFeature found)
                continue;

            if (impactFeature == null)
            {
                impactFeature = found;
                continue;
            }

            rendererData.rendererFeatures.RemoveAt(i);
            Object.DestroyImmediate(found, true);
        }

        if (impactFeature == null)
        {
            impactFeature = ScriptableObject.CreateInstance<ScreenImpactRendererFeature>();
            impactFeature.name = "Screen Impact Filter";
            AssetDatabase.AddObjectToAsset(impactFeature, rendererData);
            rendererData.rendererFeatures.Add(impactFeature);
        }

        impactFeature.SetMaterial(material);
        impactFeature.SetSilhouetteMaterial(silhouetteMaterial);

        int impactIndex = rendererData.rendererFeatures.IndexOf(impactFeature);
        if (impactIndex >= 0 && impactIndex < rendererData.rendererFeatures.Count - 1)
        {
            rendererData.rendererFeatures.RemoveAt(impactIndex);
            rendererData.rendererFeatures.Add(impactFeature);
        }

        impactFeature.Create();
        EditorUtility.SetDirty(impactFeature);
        EditorUtility.SetDirty(rendererData);
    }
}
