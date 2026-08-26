using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Wires the ground-up Vefects Advanced Impact Frame URP port onto PC/Mobile renderers.
/// </summary>
public static class VefectsImpactFramePortSetup
{
    private const string ShaderPath =
        "Assets/Scripts/ScreenImpact/VefectsPort/Shaders/VefectsImpactFramePort.shader";
    private const string MaterialPath =
        "Assets/Scripts/ScreenImpact/Resources/ScreenImpact/VefectsImpactFramePort.mat";
    private const string PcRendererPath = "Assets/Settings/PC_Renderer.asset";
    private const string MobileRendererPath = "Assets/Settings/Mobile_Renderer.asset";

    [MenuItem("Tools/Screen Impact/Vefects Port/Apply Setup")]
    public static void ApplySetup()
    {
        Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
        if (shader == null)
        {
            Debug.LogError($"Vefects Port: missing shader at {ShaderPath}");
            return;
        }

        Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material == null)
        {
            material = new Material(shader) { name = "VefectsImpactFramePort" };
            Directory.CreateDirectory(Path.GetDirectoryName(MaterialPath) ?? "Assets");
            AssetDatabase.CreateAsset(material, MaterialPath);
        }
        else if (material.shader != shader)
        {
            material.shader = shader;
            EditorUtility.SetDirty(material);
        }

        EnsureFeature(PcRendererPath, material);
        EnsureFeature(MobileRendererPath, material);
        AssetDatabase.SaveAssets();
        Debug.Log(
            "Vefects Port: wired. Event=BeforeRenderingPostProcessing (before PixelPass). " +
            "No LUT Core wave. Press G in Play Mode.");
    }

    [MenuItem("Tools/Screen Impact/Vefects Port/Add Driver+Trigger To Selection")]
    public static void AddComponentsToSelection()
    {
        GameObject go = Selection.activeGameObject;
        if (go == null)
        {
            Debug.LogWarning("Select a GameObject first (e.g. Player).");
            return;
        }

        if (go.GetComponent<VefectsImpactFramePortDriver>() == null)
            Undo.AddComponent<VefectsImpactFramePortDriver>(go);
        if (go.GetComponent<VefectsImpactFramePortTrigger>() == null)
            Undo.AddComponent<VefectsImpactFramePortTrigger>(go);

        EditorUtility.SetDirty(go);
    }

    private static void EnsureFeature(string rendererPath, Material material)
    {
        UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
        if (rendererData == null)
        {
            Debug.LogWarning($"Vefects Port: renderer not found at {rendererPath}");
            return;
        }

        for (int i = rendererData.rendererFeatures.Count - 1; i >= 0; i--)
        {
            if (rendererData.rendererFeatures[i] == null)
                rendererData.rendererFeatures.RemoveAt(i);
        }

        VefectsImpactFramePortFeature feature = null;
        for (int i = 0; i < rendererData.rendererFeatures.Count; i++)
        {
            if (rendererData.rendererFeatures[i] is VefectsImpactFramePortFeature found)
            {
                feature = found;
                break;
            }
        }

        if (feature == null)
        {
            feature = ScriptableObject.CreateInstance<VefectsImpactFramePortFeature>();
            feature.name = "VefectsImpactFramePort";
            AssetDatabase.AddObjectToAsset(feature, rendererData);
            rendererData.rendererFeatures.Add(feature);
        }

        // Force order: Port before Pixelate when possible (Port event is BeforeRenderingPostProcessing).
        int portIndex = rendererData.rendererFeatures.IndexOf(feature);
        int pixelIndex = IndexOfType<PixelPass.OutlinedPixelateRendererFeature>(rendererData);

        if (portIndex >= 0)
            rendererData.rendererFeatures.RemoveAt(portIndex);

        int insertAt = 0;
        if (pixelIndex >= 0)
        {
            pixelIndex = IndexOfType<PixelPass.OutlinedPixelateRendererFeature>(rendererData);
            insertAt = Mathf.Max(0, pixelIndex);
        }

        insertAt = Mathf.Clamp(insertAt, 0, rendererData.rendererFeatures.Count);
        rendererData.rendererFeatures.Insert(insertAt, feature);

        SerializedObject so = new SerializedObject(feature);
        so.FindProperty("m_Material").objectReferenceValue = material;
        so.ApplyModifiedPropertiesWithoutUndo();

        // Clear feature map so Unity rebuilds from list order (stale hash kept Port before SI).
        SerializedObject rendererSo = new SerializedObject(rendererData);
        SerializedProperty mapProp = rendererSo.FindProperty("m_RendererFeatureMap");
        if (mapProp != null)
            mapProp.stringValue = string.Empty;
        rendererSo.ApplyModifiedPropertiesWithoutUndo();

        EditorUtility.SetDirty(feature);
        EditorUtility.SetDirty(rendererData);
    }

    private static int IndexOfType<T>(ScriptableRendererData data) where T : ScriptableRendererFeature
    {
        for (int i = 0; i < data.rendererFeatures.Count; i++)
        {
            if (data.rendererFeatures[i] is T)
                return i;
        }

        return -1;
    }
}
