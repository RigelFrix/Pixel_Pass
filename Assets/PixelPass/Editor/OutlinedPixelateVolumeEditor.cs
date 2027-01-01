using UnityEditor;
using UnityEditor.Rendering;

namespace PixelPass.Editor
{
    [CustomEditor(typeof(OutlinedPixelateVolume))]
    sealed class OutlinedPixelateVolumeEditor : VolumeComponentEditor
    {
        SerializedDataParameter m_Pixelation;
        SerializedDataParameter m_PixelSizeMultiplier;
        SerializedDataParameter m_NormalEdgeStrength;
        SerializedDataParameter m_DepthEdgeStrength;
        SerializedDataParameter m_OutlineAdaptive;
        SerializedDataParameter m_OutlineAdaptiveThreshold;
        SerializedDataParameter m_OutlineAdaptiveSmoothing;
        SerializedDataParameter m_OutlineAdaptiveSoftness;
        SerializedDataParameter m_OutlineAdaptiveLift;
        SerializedDataParameter m_DepthEdgeThreshold;
        SerializedDataParameter m_DepthEdgeSoftness;
        SerializedDataParameter m_NormalEdgeThreshold;
        SerializedDataParameter m_NormalEdgeDepthTolerance;
        SerializedDataParameter m_NormalEdgeBias;
        SerializedDataParameter m_AffectedLayers;
        SerializedDataParameter m_OutlineOnlyLayers;
        SerializedDataParameter m_OutlineExcludedLayers;

        bool m_OutlineTuningExpanded;

        public override void OnEnable()
        {
            var properties = new PropertyFetcher<OutlinedPixelateVolume>(serializedObject);

            m_Pixelation = Unpack(properties.Find(x => x.pixelation));
            m_PixelSizeMultiplier = Unpack(properties.Find(x => x.pixelSizeMultiplier));
            m_NormalEdgeStrength = Unpack(properties.Find(x => x.normalEdgeStrength));
            m_DepthEdgeStrength = Unpack(properties.Find(x => x.depthEdgeStrength));
            m_OutlineAdaptive = Unpack(properties.Find(x => x.outlineAdaptive));
            m_OutlineAdaptiveThreshold = Unpack(properties.Find(x => x.outlineAdaptiveThreshold));
            m_OutlineAdaptiveSmoothing = Unpack(properties.Find(x => x.outlineAdaptiveSmoothing));
            m_OutlineAdaptiveSoftness = Unpack(properties.Find(x => x.outlineAdaptiveSoftness));
            m_OutlineAdaptiveLift = Unpack(properties.Find(x => x.outlineAdaptiveLift));
            m_DepthEdgeThreshold = Unpack(properties.Find(x => x.depthEdgeThreshold));
            m_DepthEdgeSoftness = Unpack(properties.Find(x => x.depthEdgeSoftness));
            m_NormalEdgeThreshold = Unpack(properties.Find(x => x.normalEdgeThreshold));
            m_NormalEdgeDepthTolerance = Unpack(properties.Find(x => x.normalEdgeDepthTolerance));
            m_NormalEdgeBias = Unpack(properties.Find(x => x.normalEdgeBias));
            m_AffectedLayers = Unpack(properties.Find(x => x.affectedLayers));
            m_OutlineOnlyLayers = Unpack(properties.Find(x => x.outlineOnlyLayers));
            m_OutlineExcludedLayers = Unpack(properties.Find(x => x.outlineExcludedLayers));
        }

        public override void OnInspectorGUI()
        {
            PropertyField(m_Pixelation);

            using (new EditorGUI.DisabledScope(!m_Pixelation.value.boolValue))
            {
                PropertyField(m_PixelSizeMultiplier);
            }

            EditorGUILayout.HelpBox(
                "Grid resolution and art scale live on the camera's Pixel Perfect Grid component. " +
                "This multiplier scales that grid by whole steps, so pixels stay square and evenly " +
                "sized on every display.",
                MessageType.None);

            EditorGUILayout.Space();
            PropertyField(m_NormalEdgeStrength);
            PropertyField(m_DepthEdgeStrength);

            EditorGUILayout.Space();
            PropertyField(m_OutlineAdaptive);

            using (new EditorGUI.DisabledScope(!m_OutlineAdaptive.value.boolValue))
            {
                using (new EditorGUI.IndentLevelScope())
                {
                    PropertyField(m_OutlineAdaptiveThreshold);
                    PropertyField(m_OutlineAdaptiveSmoothing);
                    PropertyField(m_OutlineAdaptiveSoftness);
                    PropertyField(m_OutlineAdaptiveLift);
                }
            }

            EditorGUILayout.HelpBox(
                "Depth Edge Strength only multiplies the pixel's own colour, so a silhouette fades out on dark " +
                "objects and vanishes in an unlit scene. Adaptive lets those edges lift toward white instead. " +
                "Dark surfaces always lift; bright surfaces darken; mid-tones contrast with the backdrop sampled " +
                "behind each edge. Surface brightness is averaged inward so cel bands do not flip the rim.",
                MessageType.None);

            // Strength is the everyday control; the response shape is folded away so the common
            // case stays a two slider panel.
            EditorGUILayout.Space();
            m_OutlineTuningExpanded = EditorGUILayout.Foldout(m_OutlineTuningExpanded, "Outline Tuning", true);
            if (m_OutlineTuningExpanded)
            {
                using (new EditorGUI.IndentLevelScope())
                {
                    PropertyField(m_DepthEdgeThreshold);
                    PropertyField(m_DepthEdgeSoftness);
                    PropertyField(m_NormalEdgeThreshold);
                    PropertyField(m_NormalEdgeDepthTolerance);
                    PropertyField(m_NormalEdgeBias);
                }
            }

            EditorGUILayout.Space();
            PropertyField(m_AffectedLayers);
            PropertyField(m_OutlineOnlyLayers);
            PropertyField(m_OutlineExcludedLayers);
        }
    }
}
