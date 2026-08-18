using System.Collections.Generic;
using UnityEngine;

namespace PixelPass
{
    /// <summary>
    /// Drives the motion smear in the PixelPass lit shaders.
    ///
    /// This only publishes where the object is now and where it was a few frames ago; the actual
    /// stretching happens in the vertex stage, which is what lets it work on skinned characters
    /// and stay in sync with shadows, depth, and the outline pass.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Pixel Pass/Smear Effect")]
    public sealed class PixelPassSmearEffect : MonoBehaviour
    {
        private static readonly int SmearCurrentPositionId = Shader.PropertyToID("_SmearCurrentPositionWS");
        private static readonly int SmearPreviousPositionId = Shader.PropertyToID("_SmearPreviousPositionWS");
        private static readonly int SmearStrengthId = Shader.PropertyToID("_SmearStrength");
        private static readonly int SmearMaxDistanceId = Shader.PropertyToID("_SmearMaxDistance");
        private static readonly int SmearNoiseScaleId = Shader.PropertyToID("_SmearNoiseScale");

        [SerializeField]
        private bool m_EffectEnabled = true;

        [SerializeField]
        [Tooltip("Search child objects for renderers. Needed when the visible model is a child of the object that moves.")]
        private bool m_IncludeChildren = true;

        [SerializeField]
        [Min(0)]
        [Tooltip("How many frames behind the trailing edge lags. Higher values give a longer streak.")]
        private int m_FrameLag = 4;

        [SerializeField]
        [Min(0.0f)]
        private float m_SmearStrength = 1.0f;

        [SerializeField]
        [Min(0.01f)]
        [Tooltip("Longest streak in world units, clamped per axis.")]
        private float m_MaxSmearDistance = 1.3f;

        [SerializeField]
        [Min(0.0f)]
        [Tooltip("Breaks the streak up with value noise. Zero gives a clean stretch.")]
        private float m_NoiseScale = 0.0f;

        [SerializeField]
        [Min(0.01f)]
        private float m_FollowSharpness = 22.0f;

        [SerializeField]
        [Min(0.01f)]
        private float m_ReleaseSharpness = 12.0f;

        [SerializeField]
        [Min(0.0f)]
        private float m_StationaryThreshold = 0.0001f;

        [SerializeField]
        [Tooltip("Track the transform pivot. Turn off to track the combined centre of the target renderers instead.")]
        private bool m_UsePivotPosition = true;

        private readonly Queue<Vector3> m_RecentPositions = new();
        private readonly List<Renderer> m_TargetRenderers = new();

        private MaterialPropertyBlock m_PropertyBlock;
        private Vector3 m_CurrentSmearOffset;
        private bool m_SetupIsInvalid;

        private void Awake()
        {
            // Unity forbids creating a MaterialPropertyBlock from a constructor or field
            // initializer. That is the CreateImpl exception the old version hit on load.
            m_PropertyBlock = new MaterialPropertyBlock();
        }

        public bool EffectEnabled
        {
            get => m_EffectEnabled;
            set => m_EffectEnabled = value;
        }

        public int FrameLag
        {
            get => m_FrameLag;
            set => m_FrameLag = Mathf.Max(0, value);
        }

        public float SmearStrength
        {
            get => m_SmearStrength;
            set => m_SmearStrength = Mathf.Max(0.0f, value);
        }

        public float MaxSmearDistance
        {
            get => m_MaxSmearDistance;
            set => m_MaxSmearDistance = Mathf.Max(0.01f, value);
        }

        public float NoiseScale
        {
            get => m_NoiseScale;
            set => m_NoiseScale = Mathf.Max(0.0f, value);
        }

        public float FollowSharpness
        {
            get => m_FollowSharpness;
            set => m_FollowSharpness = Mathf.Max(0.01f, value);
        }

        public float ReleaseSharpness
        {
            get => m_ReleaseSharpness;
            set => m_ReleaseSharpness = Mathf.Max(0.01f, value);
        }

        /// <summary>
        /// Call after swapping materials or spawning new child renderers at runtime.
        /// </summary>
        public void RefreshTargets()
        {
            m_SetupIsInvalid = false;
            CacheRenderers();
        }

        private void OnEnable()
        {
            RefreshTargets();
            ResetHistory(GetTrackedPosition());
            m_CurrentSmearOffset = Vector3.zero;
            PublishSmear(Vector3.zero);
        }

        private void OnDisable()
        {
            m_CurrentSmearOffset = Vector3.zero;
            PublishSmear(Vector3.zero);
            m_RecentPositions.Clear();
        }

        private void OnValidate()
        {
            m_FrameLag = Mathf.Max(0, m_FrameLag);
            m_SmearStrength = Mathf.Max(0.0f, m_SmearStrength);
            m_MaxSmearDistance = Mathf.Max(0.01f, m_MaxSmearDistance);
            m_NoiseScale = Mathf.Max(0.0f, m_NoiseScale);
            m_FollowSharpness = Mathf.Max(0.01f, m_FollowSharpness);
            m_ReleaseSharpness = Mathf.Max(0.01f, m_ReleaseSharpness);
            m_StationaryThreshold = Mathf.Max(0.0f, m_StationaryThreshold);
        }

        private void LateUpdate()
        {
            Tick(Time.deltaTime);
        }

        private void Tick(float deltaTime)
        {
            if (m_SetupIsInvalid || m_TargetRenderers.Count == 0)
                return;

            Vector3 currentPosition = GetTrackedPosition();

            if (m_RecentPositions.Count == 0)
                ResetHistory(currentPosition);

            m_RecentPositions.Enqueue(currentPosition);
            while (m_RecentPositions.Count > m_FrameLag + 1)
                m_RecentPositions.Dequeue();

            Vector3 targetOffset = Vector3.ClampMagnitude(currentPosition - m_RecentPositions.Peek(), m_MaxSmearDistance);

            if (!m_EffectEnabled || m_SmearStrength <= 0.0f)
            {
                targetOffset = Vector3.zero;
                ResetHistory(currentPosition);
            }

            // Growing into a smear is snappier than releasing out of one, which reads better than
            // a symmetric blend when the character stops abruptly.
            float sharpness = targetOffset.sqrMagnitude > m_CurrentSmearOffset.sqrMagnitude
                ? m_FollowSharpness
                : m_ReleaseSharpness;

            float blend = 1.0f - Mathf.Exp(-sharpness * Mathf.Max(deltaTime, 0.0001f));
            m_CurrentSmearOffset = Vector3.Lerp(m_CurrentSmearOffset, targetOffset, blend);

            float threshold = m_StationaryThreshold * m_StationaryThreshold;
            if (targetOffset.sqrMagnitude <= threshold && m_CurrentSmearOffset.sqrMagnitude <= threshold)
                m_CurrentSmearOffset = Vector3.zero;

            PublishSmear(m_CurrentSmearOffset);
        }

        private void PublishSmear(Vector3 smearOffset)
        {
            if (m_TargetRenderers.Count == 0)
                return;

            Vector3 currentPosition = GetTrackedPosition();
            Vector3 previousPosition = currentPosition - smearOffset;
            float strength = m_EffectEnabled ? m_SmearStrength : 0.0f;

            if (m_PropertyBlock == null)
                m_PropertyBlock = new MaterialPropertyBlock();

            MaterialPropertyBlock block = m_PropertyBlock;

            for (int index = 0; index < m_TargetRenderers.Count; ++index)
            {
                Renderer target = m_TargetRenderers[index];
                if (target == null)
                    continue;

                // Read back first so we do not wipe overrides another system put on this renderer.
                target.GetPropertyBlock(block);
                block.SetVector(SmearCurrentPositionId, currentPosition);
                block.SetVector(SmearPreviousPositionId, previousPosition);
                block.SetFloat(SmearStrengthId, strength);
                block.SetFloat(SmearMaxDistanceId, m_MaxSmearDistance);
                block.SetFloat(SmearNoiseScaleId, m_NoiseScale);
                target.SetPropertyBlock(block);
            }
        }

        private void CacheRenderers()
        {
            m_TargetRenderers.Clear();

            Renderer[] candidates = m_IncludeChildren
                ? GetComponentsInChildren<Renderer>(true)
                : GetComponents<Renderer>();

            foreach (Renderer candidate in candidates)
            {
                if (candidate != null && HasSmearProperties(candidate))
                    m_TargetRenderers.Add(candidate);
            }

            if (m_TargetRenderers.Count == 0)
            {
                m_SetupIsInvalid = true;
                Debug.LogWarning(
                    "PixelPassSmearEffect found no renderer using a PixelPass lit shader. Put this on the object that moves, " +
                    "turn on Include Children, and give the visible mesh a material using PixelPass/Cel Character Lit or PixelPass/Stylized Toon Lit.",
                    this);
            }
        }

        private static bool HasSmearProperties(Renderer target)
        {
            Material[] materials = target.sharedMaterials;

            foreach (Material material in materials)
            {
                if (material != null && material.HasProperty(SmearStrengthId))
                    return true;
            }

            return false;
        }

        private void ResetHistory(Vector3 position)
        {
            m_RecentPositions.Clear();
            for (int index = 0; index <= m_FrameLag; ++index)
                m_RecentPositions.Enqueue(position);
        }

        private Vector3 GetTrackedPosition()
        {
            if (m_UsePivotPosition || m_TargetRenderers.Count == 0)
                return transform.position;

            Bounds bounds = m_TargetRenderers[0].bounds;
            for (int index = 1; index < m_TargetRenderers.Count; ++index)
                bounds.Encapsulate(m_TargetRenderers[index].bounds);

            return bounds.center;
        }
    }
}
