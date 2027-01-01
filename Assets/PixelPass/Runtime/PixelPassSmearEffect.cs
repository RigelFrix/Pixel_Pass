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
        private struct SmearSample
        {
            public Vector3 position;
            public float time;

            public SmearSample(Vector3 position, float time)
            {
                this.position = position;
                this.time = time;
            }
        }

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
        [Tooltip("Optional renderer root. Assign the visible model root here (for example Y Bot or PlayerVisualRoot) when this component lives on a separate mover object.")]
        private Transform m_TargetRoot;

        [SerializeField]
        [Min(0)]
        [Tooltip("How many recorded samples behind the trailing edge reads from. This shapes the streak direction but no longer adds a slow-motion feel by itself.")]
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
        [Tooltip("Minimum travel speed before any smear appears.")]
        private float m_MinSpeedForSmear = 1.0f;

        [SerializeField]
        [Min(0.01f)]
        [Tooltip("Travel speed that produces the full configured smear distance.")]
        private float m_SpeedForMaxSmear = 12.0f;

        [SerializeField]
        [Min(0.01f)]
        [Tooltip("Travel speed that forces the smear to catch up instantly instead of easing in. Useful for fast dash/teleport style movement.")]
        private float m_InstantResponseSpeed = 20.0f;

        [SerializeField]
        [Min(0.0f)]
        private float m_StationaryThreshold = 0.0001f;

        [SerializeField]
        [Tooltip("Track the transform pivot. Turn off to track the combined centre of the target renderers instead.")]
        private bool m_UsePivotPosition = true;

        private readonly Queue<SmearSample> m_RecentPositions = new();
        private readonly List<Renderer> m_TargetRenderers = new();

        private MaterialPropertyBlock m_PropertyBlock;
        private Vector3 m_CurrentSmearOffset;
        private float m_CurrentSpeedFactor;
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

        public float MinSpeedForSmear
        {
            get => m_MinSpeedForSmear;
            set => m_MinSpeedForSmear = Mathf.Max(0.0f, value);
        }

        public float SpeedForMaxSmear
        {
            get => m_SpeedForMaxSmear;
            set => m_SpeedForMaxSmear = Mathf.Max(0.01f, value);
        }

        public float InstantResponseSpeed
        {
            get => m_InstantResponseSpeed;
            set => m_InstantResponseSpeed = Mathf.Max(0.01f, value);
        }

        public Transform TargetRoot
        {
            get => m_TargetRoot;
            set
            {
                m_TargetRoot = value;
                RefreshTargets();
            }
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
            m_CurrentSpeedFactor = 0f;
            PublishSmear(Vector3.zero);
        }

        private void OnDisable()
        {
            m_CurrentSmearOffset = Vector3.zero;
            m_CurrentSpeedFactor = 0f;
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
            m_MinSpeedForSmear = Mathf.Max(0.0f, m_MinSpeedForSmear);
            m_SpeedForMaxSmear = Mathf.Max(0.01f, m_SpeedForMaxSmear);
            m_InstantResponseSpeed = Mathf.Max(0.01f, m_InstantResponseSpeed);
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

            float sampleTime = Application.isPlaying ? Time.time : Time.unscaledTime;
            m_RecentPositions.Enqueue(new SmearSample(currentPosition, sampleTime));
            while (m_RecentPositions.Count > m_FrameLag + 1)
                m_RecentPositions.Dequeue();

            SmearSample oldestSample = m_RecentPositions.Peek();
            Vector3 rawTravel = currentPosition - oldestSample.position;
            float sampleDuration = Mathf.Max(sampleTime - oldestSample.time, 0.0001f);
            float travelSpeed = rawTravel.magnitude / sampleDuration;
            float speedFactor = Mathf.InverseLerp(m_MinSpeedForSmear, Mathf.Max(m_MinSpeedForSmear + 0.0001f, m_SpeedForMaxSmear), travelSpeed);
            Vector3 targetOffset = Vector3.ClampMagnitude(rawTravel * speedFactor, m_MaxSmearDistance);

            if (!m_EffectEnabled || m_SmearStrength <= 0.0f)
            {
                targetOffset = Vector3.zero;
                speedFactor = 0f;
                ResetHistory(currentPosition);
            }

            bool shouldSnapToTarget = travelSpeed >= m_InstantResponseSpeed;
            if (shouldSnapToTarget)
            {
                m_CurrentSmearOffset = targetOffset;
            }
            else
            {
                // Growing into a smear is snappier than releasing out of one, which reads better than
                // a symmetric blend when the character stops abruptly.
                float sharpness = targetOffset.sqrMagnitude > m_CurrentSmearOffset.sqrMagnitude
                    ? m_FollowSharpness
                    : m_ReleaseSharpness;

                float blend = 1.0f - Mathf.Exp(-sharpness * Mathf.Max(deltaTime, 0.0001f));
                m_CurrentSmearOffset = Vector3.Lerp(m_CurrentSmearOffset, targetOffset, blend);
            }

            float threshold = m_StationaryThreshold * m_StationaryThreshold;
            if (targetOffset.sqrMagnitude <= threshold && m_CurrentSmearOffset.sqrMagnitude <= threshold)
            {
                m_CurrentSmearOffset = Vector3.zero;
                speedFactor = 0f;
            }

            m_CurrentSpeedFactor = speedFactor;

            PublishSmear(m_CurrentSmearOffset);
        }

        private void PublishSmear(Vector3 smearOffset)
        {
            if (m_TargetRenderers.Count == 0)
                return;

            Vector3 currentPosition = GetTrackedPosition();
            Vector3 previousPosition = currentPosition - smearOffset;
            float strength = m_EffectEnabled ? m_SmearStrength * m_CurrentSpeedFactor : 0.0f;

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

            Transform searchRoot = m_TargetRoot != null ? m_TargetRoot : transform;

            Renderer[] candidates = m_IncludeChildren
                ? searchRoot.GetComponentsInChildren<Renderer>(true)
                : searchRoot.GetComponents<Renderer>();

            int disabledRendererCount = 0;
            int unsupportedMaterialCount = 0;

            foreach (Renderer candidate in candidates)
            {
                if (candidate == null)
                    continue;

                // Ignore non-rendering entries so a disabled debug mesh on the mover root
                // does not silently become the only smear target.
                if (!candidate.enabled || !candidate.gameObject.activeInHierarchy)
                {
                    disabledRendererCount++;
                    continue;
                }

                if (HasSmearProperties(candidate))
                {
                    m_TargetRenderers.Add(candidate);
                }
                else
                {
                    unsupportedMaterialCount++;
                }
            }

            if (m_TargetRenderers.Count == 0)
            {
                m_SetupIsInvalid = true;
                Debug.LogWarning(
                    "PixelPassSmearEffect found no renderer using a PixelPass lit shader. Put this on the object that moves, " +
                    "assign Target Root to the visible model if needed, turn on Include Children, and give the visible mesh a material using " +
                    "PixelPass/Cel Character Lit or PixelPass/Stylized Toon Lit. " +
                    $"Scanned: {candidates.Length}, disabled: {disabledRendererCount}, unsupported material: {unsupportedMaterialCount}.",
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
            float sampleTime = Application.isPlaying ? Time.time : Time.unscaledTime;
            for (int index = 0; index <= m_FrameLag; ++index)
                m_RecentPositions.Enqueue(new SmearSample(position, sampleTime));
        }

        private Vector3 GetTrackedPosition()
        {
            Transform trackedTransform = m_TargetRoot != null ? m_TargetRoot : transform;

            if (m_UsePivotPosition || m_TargetRenderers.Count == 0)
                return trackedTransform.position;

            Bounds bounds = m_TargetRenderers[0].bounds;
            for (int index = 1; index < m_TargetRenderers.Count; ++index)
                bounds.Encapsulate(m_TargetRenderers[index].bounds);

            return bounds.center;
        }
    }
}
