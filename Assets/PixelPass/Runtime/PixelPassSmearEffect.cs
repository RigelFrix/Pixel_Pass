using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace PixelPass
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("Pixel Pass/Smear Effect")]
    public sealed class PixelPassSmearEffect : MonoBehaviour
    {
        [SerializeField]
        private bool m_EffectEnabled = true;

        [SerializeField]
        [Min(0)]
        private int m_FrameLag = 0;

        [SerializeField]
        [Min(0.0f)]
        private float m_SmearStrength = 1.0f;

        [SerializeField]
        [Min(0.01f)]
        private float m_MaxSmearDistance = 1.3f;

        [SerializeField]
        [Min(0.0f)]
        private float m_NoiseScale = 15.0f;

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
        private bool m_UsePivotPosition = true;

        private readonly Queue<Vector3> m_RecentPositions = new();

        private MeshFilter m_MeshFilter;
        private Mesh m_SourceMesh;
        private Mesh m_RuntimeMesh;
        private Vector3[] m_SourceVertices;
        private Vector3[] m_DeformedVertices;
        private Bounds m_SourceBounds;
        private bool m_IsInitialized;
        private Vector3 m_CurrentSmearOffset;
        private double m_LastTickTime = -1.0;
#if UNITY_EDITOR
        private bool m_EditorUpdateRegistered;
#endif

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

        private void OnEnable()
        {
            Initialize();
            ResetHistory();
            m_CurrentSmearOffset = Vector3.zero;
            m_LastTickTime = -1.0;
            ApplyDeformation(GetTrackedPosition(), Vector3.zero);
#if UNITY_EDITOR
            RegisterEditorUpdate();
#endif
        }

        private void OnDisable()
        {
#if UNITY_EDITOR
            UnregisterEditorUpdate();
#endif
            RestoreOriginalMesh();
            DestroyRuntimeMesh();
            m_IsInitialized = false;
            m_CurrentSmearOffset = Vector3.zero;
            m_LastTickTime = -1.0;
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

            if (!isActiveAndEnabled)
                return;

            Initialize();
            ResetHistory();
            m_CurrentSmearOffset = Vector3.zero;
            m_LastTickTime = -1.0;
            ApplyDeformation(GetTrackedPosition(), Vector3.zero);
        }

        private void LateUpdate()
        {
            if (Application.isPlaying)
                Tick(Time.realtimeSinceStartupAsDouble);
        }

        private bool Initialize()
        {
            if (m_IsInitialized && m_MeshFilter != null && m_SourceMesh != null && m_RuntimeMesh != null)
                return true;

            m_MeshFilter = GetComponent<MeshFilter>();
            MeshRenderer meshRenderer = GetComponent<MeshRenderer>();
            if (m_MeshFilter == null || meshRenderer == null)
            {
                if (enabled)
                    Debug.LogWarning("PixelPassSmearEffect requires a MeshFilter and MeshRenderer on the same GameObject.", this);

                return false;
            }

            m_SourceMesh = m_MeshFilter.sharedMesh;
            if (m_SourceMesh == null)
                return false;

            if (m_RuntimeMesh == null)
            {
                m_RuntimeMesh = Instantiate(m_SourceMesh);
                m_RuntimeMesh.name = $"{m_SourceMesh.name} (PixelPass Smear Runtime)";
                m_RuntimeMesh.MarkDynamic();
            }

            m_SourceVertices = m_SourceMesh.vertices;
            m_DeformedVertices = new Vector3[m_SourceVertices.Length];
            m_SourceBounds = m_SourceMesh.bounds;

            if (m_MeshFilter.sharedMesh != m_RuntimeMesh)
                m_MeshFilter.sharedMesh = m_RuntimeMesh;

            m_IsInitialized = true;
            return true;
        }

        private void ResetHistory()
        {
            ResetHistory(GetTrackedPosition());
        }

        private void ResetHistory(Vector3 position)
        {
            m_RecentPositions.Clear();
            for (int index = 0; index <= m_FrameLag; ++index)
                m_RecentPositions.Enqueue(position);
        }

        private Vector3 GetTrackedPosition()
        {
            if (!m_UsePivotPosition && m_SourceBounds.size != Vector3.zero)
                return transform.TransformPoint(m_SourceBounds.center);

            return transform.position;
        }

        private void ApplyDeformation(Vector3 currentPosition, Vector3 worldOffset)
        {
            if (!m_IsInitialized || m_RuntimeMesh == null || m_SourceVertices == null)
                return;

            Matrix4x4 localToWorld = transform.localToWorldMatrix;
            Matrix4x4 worldToLocal = transform.worldToLocalMatrix;
            float worldOffsetMagnitude = worldOffset.magnitude;
            bool hasMotion = worldOffsetMagnitude > 0.0001f;

            if (!hasMotion)
            {
                System.Array.Copy(m_SourceVertices, m_DeformedVertices, m_SourceVertices.Length);
            }
            else
            {
                Vector3 clampedWorldOffset = new Vector3(
                    Mathf.Clamp(worldOffset.x, -m_MaxSmearDistance, m_MaxSmearDistance),
                    Mathf.Clamp(worldOffset.y, -m_MaxSmearDistance, m_MaxSmearDistance),
                    Mathf.Clamp(worldOffset.z, -m_MaxSmearDistance, m_MaxSmearDistance));

                Vector3 motionDirection = worldOffset / worldOffsetMagnitude;

                for (int vertexIndex = 0; vertexIndex < m_SourceVertices.Length; ++vertexIndex)
                {
                    Vector3 sourceVertex = m_SourceVertices[vertexIndex];
                    Vector3 worldPosition = localToWorld.MultiplyPoint3x4(sourceVertex);
                    Vector3 localOffset = worldPosition - currentPosition;

                    float trailingFactor = 0.0f;
                    if (localOffset.sqrMagnitude > 0.000001f)
                    {
                        float dirDot = Vector3.Dot(motionDirection, localOffset.normalized);
                        trailingFactor = Mathf.Clamp(-dirDot, 0.0f, 1.0f);
                    }

                    float noiseMultiplier = 1.0f;
                    if (m_NoiseScale > 0.0001f)
                        noiseMultiplier = Noise(worldPosition * m_NoiseScale);

                    Vector3 smearOffset = -clampedWorldOffset * trailingFactor * noiseMultiplier * m_SmearStrength;
                    Vector3 smearedWorldPosition = worldPosition + smearOffset;
                    m_DeformedVertices[vertexIndex] = worldToLocal.MultiplyPoint3x4(smearedWorldPosition);
                }
            }

            m_RuntimeMesh.vertices = m_DeformedVertices;
            m_RuntimeMesh.bounds = GetExpandedBounds();
            m_RuntimeMesh.UploadMeshData(false);
        }

        private void Tick(double currentTime)
        {
            if (!Initialize())
                return;

            float deltaTime = GetDeltaTime(currentTime);
            Vector3 currentPosition = GetTrackedPosition();

            if (m_RecentPositions.Count == 0)
                ResetHistory(currentPosition);

            m_RecentPositions.Enqueue(currentPosition);
            while (m_RecentPositions.Count > m_FrameLag + 1)
                m_RecentPositions.Dequeue();

            Vector3 delayedPosition = m_RecentPositions.Peek();
            Vector3 targetSmearOffset = Vector3.ClampMagnitude(currentPosition - delayedPosition, m_MaxSmearDistance);

            if (!m_EffectEnabled || m_SmearStrength <= 0.0f)
            {
                targetSmearOffset = Vector3.zero;
                ResetHistory(currentPosition);
            }

            float sharpness = targetSmearOffset.sqrMagnitude > m_CurrentSmearOffset.sqrMagnitude
                ? m_FollowSharpness
                : m_ReleaseSharpness;

            float blend = 1.0f - Mathf.Exp(-sharpness * deltaTime);
            m_CurrentSmearOffset = Vector3.Lerp(m_CurrentSmearOffset, targetSmearOffset, blend);

            if (targetSmearOffset.sqrMagnitude <= m_StationaryThreshold * m_StationaryThreshold &&
                m_CurrentSmearOffset.sqrMagnitude <= m_StationaryThreshold * m_StationaryThreshold)
            {
                m_CurrentSmearOffset = Vector3.zero;
            }

            ApplyDeformation(currentPosition, m_CurrentSmearOffset);
        }

        private float GetDeltaTime(double currentTime)
        {
            if (m_LastTickTime < 0.0)
            {
                m_LastTickTime = currentTime;
                return 1.0f / 60.0f;
            }

            float deltaTime = Mathf.Max(0.0001f, (float)(currentTime - m_LastTickTime));
            m_LastTickTime = currentTime;
            return deltaTime;
        }

        private Bounds GetExpandedBounds()
        {
            Bounds bounds = m_SourceBounds;
            Vector3 lossyScale = transform.lossyScale;
            float maxScale = Mathf.Max(Mathf.Abs(lossyScale.x), Mathf.Abs(lossyScale.y), Mathf.Abs(lossyScale.z));
            if (maxScale < 0.0001f)
                maxScale = 1.0f;

            float localExpansion = (m_MaxSmearDistance * Mathf.Max(1.0f, m_SmearStrength)) / maxScale;
            bounds.Expand(localExpansion * 2.0f);
            return bounds;
        }

        private void RestoreOriginalMesh()
        {
            if (m_MeshFilter != null && m_SourceMesh != null && m_MeshFilter.sharedMesh == m_RuntimeMesh)
                m_MeshFilter.sharedMesh = m_SourceMesh;
        }

        private void DestroyRuntimeMesh()
        {
            if (m_RuntimeMesh == null)
                return;

            if (Application.isPlaying)
                Destroy(m_RuntimeMesh);
            else
                DestroyImmediate(m_RuntimeMesh);

            m_RuntimeMesh = null;
        }

        private static float Hash(float value)
        {
            return Frac(Mathf.Sin(value) * 43758.5453f);
        }

        private static float Frac(float value)
        {
            return value - Mathf.Floor(value);
        }

        private static Vector3 Frac(Vector3 value)
        {
            return new Vector3(Frac(value.x), Frac(value.y), Frac(value.z));
        }

        private static float Noise(Vector3 value)
        {
            Vector3 p = new Vector3(Mathf.Floor(value.x), Mathf.Floor(value.y), Mathf.Floor(value.z));
            Vector3 f = Frac(value);
            Vector3 fracValue = Frac(value);
            f = Vector3.Scale(f, f);
            f = new Vector3(
                f.x * (3.0f - 2.0f * fracValue.x),
                f.y * (3.0f - 2.0f * fracValue.y),
                f.z * (3.0f - 2.0f * fracValue.z));

            float n = p.x + p.y * 57.0f + 113.0f * p.z;

            float x00 = Mathf.Lerp(Hash(n + 0.0f), Hash(n + 1.0f), f.x);
            float x10 = Mathf.Lerp(Hash(n + 57.0f), Hash(n + 58.0f), f.x);
            float x01 = Mathf.Lerp(Hash(n + 113.0f), Hash(n + 114.0f), f.x);
            float x11 = Mathf.Lerp(Hash(n + 170.0f), Hash(n + 171.0f), f.x);

            float y0 = Mathf.Lerp(x00, x10, f.y);
            float y1 = Mathf.Lerp(x01, x11, f.y);
            return Mathf.Lerp(y0, y1, f.z);
        }

#if UNITY_EDITOR
        private void RegisterEditorUpdate()
        {
            if (Application.isPlaying || m_EditorUpdateRegistered)
                return;

            EditorApplication.update += EditorUpdate;
            m_EditorUpdateRegistered = true;
        }

        private void UnregisterEditorUpdate()
        {
            if (!m_EditorUpdateRegistered)
                return;

            EditorApplication.update -= EditorUpdate;
            m_EditorUpdateRegistered = false;
        }

        private void EditorUpdate()
        {
            if (Application.isPlaying)
                return;

            if (this == null || !isActiveAndEnabled)
                return;

            Tick(EditorApplication.timeSinceStartup);
            EditorApplication.QueuePlayerLoopUpdate();
        }
#endif
    }
}
