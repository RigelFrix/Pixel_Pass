using UnityEngine;

namespace PixelPass
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("Pixel Pass/Custom Light Source")]
    public sealed class PixelPassCustomLight : MonoBehaviour
    {
        public enum GeneratedLightType
        {
            Directional = 0,
            Point = 1,
            Spot = 2
        }

        [SerializeField]
        private bool m_LightEnabled = true;

        [SerializeField]
        private GeneratedLightType m_LightType = GeneratedLightType.Spot;

        [SerializeField]
        private Color m_Color = Color.white;

        [SerializeField]
        [Min(0.0f)]
        private float m_Intensity = 1.0f;

        [SerializeField]
        [Min(0.01f)]
        private float m_Range = 10.0f;

        [SerializeField]
        [Range(1.0f, 179.0f)]
        private float m_SpotAngle = 45.0f;

        [SerializeField]
        [Range(0.0f, 179.0f)]
        private float m_InnerSpotAngle = 30.0f;

        [SerializeField]
        [Range(2, 8)]
        private int m_ShadeSteps = 4;

        [SerializeField]
        [Range(0.0f, 1.0f)]
        private float m_BandSoftness = 0.08f;

        [SerializeField]
        private bool m_DisableAttachedUnityLight = true;

        public bool LightEnabled
        {
            get => m_LightEnabled;
            set => m_LightEnabled = value;
        }

        public GeneratedLightType LightType
        {
            get => m_LightType;
            set => m_LightType = value;
        }

        public Color LightColor
        {
            get => m_Color;
            set => m_Color = value;
        }

        public float Intensity
        {
            get => m_Intensity;
            set => m_Intensity = Mathf.Max(0.0f, value);
        }

        public float Range
        {
            get => m_Range;
            set => m_Range = Mathf.Max(0.01f, value);
        }

        public float SpotAngle
        {
            get => m_SpotAngle;
            set => m_SpotAngle = Mathf.Clamp(value, 1.0f, 179.0f);
        }

        public float InnerSpotAngle
        {
            get => m_InnerSpotAngle;
            set => m_InnerSpotAngle = Mathf.Clamp(value, 0.0f, m_SpotAngle);
        }

        public int ShadeSteps
        {
            get => m_ShadeSteps;
            set => m_ShadeSteps = Mathf.Clamp(value, 2, 8);
        }

        public float BandSoftness
        {
            get => m_BandSoftness;
            set => m_BandSoftness = Mathf.Clamp01(value);
        }

        public bool DisableAttachedUnityLight
        {
            get => m_DisableAttachedUnityLight;
            set
            {
                m_DisableAttachedUnityLight = value;
                ApplyComponentState();
            }
        }

        internal Vector3 Position => transform.position;
        internal Vector3 Forward => transform.forward;
        internal Vector3 LinearColor => new Vector3(m_Color.linear.r, m_Color.linear.g, m_Color.linear.b);
        internal float ClampedIntensity => Mathf.Max(0.0f, m_Intensity);
        internal float ClampedRange => Mathf.Max(0.01f, m_Range);
        internal float OuterCosAngle => Mathf.Cos(Mathf.Deg2Rad * Mathf.Clamp(m_SpotAngle, 1.0f, 179.0f) * 0.5f);
        internal float InnerCosAngle => Mathf.Cos(Mathf.Deg2Rad * Mathf.Clamp(m_InnerSpotAngle, 0.0f, m_SpotAngle) * 0.5f);
        internal int ClampedShadeSteps => Mathf.Clamp(m_ShadeSteps, 2, 8);
        internal float ClampedBandSoftness => Mathf.Clamp01(m_BandSoftness);

        private void Reset()
        {
            ApplyComponentState();
        }

        private void OnEnable()
        {
            ApplyComponentState();
            PixelPassCustomLightSystem.Register(this);
        }

        private void OnDisable()
        {
            PixelPassCustomLightSystem.Unregister(this);
        }

        private void OnValidate()
        {
            m_Intensity = Mathf.Max(0.0f, m_Intensity);
            m_Range = Mathf.Max(0.01f, m_Range);
            m_SpotAngle = Mathf.Clamp(m_SpotAngle, 1.0f, 179.0f);
            m_InnerSpotAngle = Mathf.Clamp(m_InnerSpotAngle, 0.0f, m_SpotAngle);
            m_ShadeSteps = Mathf.Clamp(m_ShadeSteps, 2, 8);
            m_BandSoftness = Mathf.Clamp01(m_BandSoftness);

            ApplyComponentState();
        }

        private void ApplyComponentState()
        {
            if (!m_DisableAttachedUnityLight)
                return;

            Light unityLight = GetComponent<Light>();
            if (unityLight != null)
                unityLight.enabled = false;
        }

        private void OnDrawGizmosSelected()
        {
            if (!m_LightEnabled)
                return;

            Color gizmoColor = new Color(m_Color.r, m_Color.g, m_Color.b, 0.85f);
            Gizmos.color = gizmoColor;

            switch (m_LightType)
            {
                case GeneratedLightType.Directional:
                    DrawDirectionalGizmo();
                    break;
                case GeneratedLightType.Point:
                    Gizmos.DrawWireSphere(transform.position, ClampedRange);
                    break;
                case GeneratedLightType.Spot:
                    DrawSpotGizmo();
                    break;
            }
        }

        private void DrawDirectionalGizmo()
        {
            Vector3 origin = transform.position;
            Vector3 direction = transform.forward.normalized;

            Gizmos.DrawRay(origin, direction * 1.5f);
            Gizmos.DrawRay(origin + direction * 1.5f, Quaternion.Euler(0f, 150f, 0f) * (-direction) * 0.3f);
            Gizmos.DrawRay(origin + direction * 1.5f, Quaternion.Euler(0f, -150f, 0f) * (-direction) * 0.3f);
        }

        private void DrawSpotGizmo()
        {
            Matrix4x4 previousMatrix = Gizmos.matrix;
            Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);

            float range = ClampedRange;
            float radius = Mathf.Tan(Mathf.Deg2Rad * Mathf.Clamp(m_SpotAngle, 1.0f, 179.0f) * 0.5f) * range;
            Vector3 center = Vector3.forward * range;
            const int segments = 16;

            Gizmos.DrawLine(Vector3.zero, center);

            Vector3 previousPoint = center + new Vector3(radius, 0f, 0f);
            for (int index = 1; index <= segments; ++index)
            {
                float angle = index * Mathf.PI * 2.0f / segments;
                Vector3 point = center + new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0f);
                Gizmos.DrawLine(previousPoint, point);
                Gizmos.DrawLine(Vector3.zero, point);
                previousPoint = point;
            }

            Gizmos.matrix = previousMatrix;
        }
    }
}
