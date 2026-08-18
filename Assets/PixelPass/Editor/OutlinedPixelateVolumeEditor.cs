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
        SerializedDataParameter m_DepthEdgeThreshold;
        SerializedDataParameter m_DepthEdgeSoftness;
        SerializedDataParameter m_NormalEdgeThreshold;
        SerializedDataParameter m_NormalEdgeDepthTolerance;
        SerializedDataParameter m_NormalEdgeBias;
        SerializedDataParameter m_AffectedLayers;
        SerializedDataParameter m_OutlineOnlyLayers;

        bool m_OutlineTuningExpanded;

        public override void OnEnable()
        {
            var properties = new PropertyFetcher<OutlinedPixelateVolume>(serializedObject);

            m_Pixelation = Unpack(properties.Find(x => x.pixelation));
            m_PixelSizeMultiplier = Unpack(properties.Find(x => x.pixelSizeMultiplier));
            m_NormalEdgeStrength = Unpack(properties.Find(x => x.normalEdgeStrength));
            m_DepthEdgeStrength = Unpack(properties.Find(x => x.depthEdgeStrength));
            m_DepthEdgeThreshold = Unpack(properties.Find(x => x.depthEdgeThreshold));
            m_DepthEdgeSoftness = Unpack(properties.Find(x => x.depthEdgeSoftness));
            m_NormalEdgeThreshold = Unpack(properties.Find(x => x.normalEdgeThreshold));
            m_NormalEdgeDepthTolerance = Unpack(properties.Find(x => x.normalEdgeDepthTolerance));
            m_NormalEdgeBias = Unpack(properties.Find(x => x.normalEdgeBias));
            m_AffectedLayers = Unpack(properties.Find(x => x.affectedLayers));
            m_OutlineOnlyLayers = Unpack(properties.Find(x => x.outlineOnlyLayers));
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
        }
    }
}
