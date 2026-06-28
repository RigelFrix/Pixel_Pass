using UnityEditor;
using UnityEditor.Rendering;

namespace PixelPass.Editor
{
    [CustomEditor(typeof(OutlinedPixelateVolume))]
    sealed class OutlinedPixelateVolumeEditor : VolumeComponentEditor
    {
        SerializedDataParameter m_PixelSize;
        SerializedDataParameter m_NormalEdgeStrength;
        SerializedDataParameter m_DepthEdgeStrength;
        SerializedDataParameter m_FixedPixelGrid;
        SerializedDataParameter m_ReferenceVerticalResolution;
        SerializedDataParameter m_AffectedLayers;
        SerializedDataParameter m_OutlineOnlyLayers;

        public override void OnEnable()
        {
            var properties = new PropertyFetcher<OutlinedPixelateVolume>(serializedObject);

            m_PixelSize = Unpack(properties.Find(x => x.pixelSize));
            m_NormalEdgeStrength = Unpack(properties.Find(x => x.normalEdgeStrength));
            m_DepthEdgeStrength = Unpack(properties.Find(x => x.depthEdgeStrength));
            m_FixedPixelGrid = Unpack(properties.Find(x => x.fixedPixelGrid));
            m_ReferenceVerticalResolution = Unpack(properties.Find(x => x.referenceVerticalResolution));
            m_AffectedLayers = Unpack(properties.Find(x => x.affectedLayers));
            m_OutlineOnlyLayers = Unpack(properties.Find(x => x.outlineOnlyLayers));
        }

        public override void OnInspectorGUI()
        {
            PropertyField(m_PixelSize);
            PropertyField(m_NormalEdgeStrength);
            PropertyField(m_DepthEdgeStrength);
            PropertyField(m_FixedPixelGrid);
            PropertyField(m_ReferenceVerticalResolution);

            EditorGUILayout.Space();
            PropertyField(m_AffectedLayers);
            PropertyField(m_OutlineOnlyLayers);
        }
    }
}
