using UnityEngine;
using UnityEngine.Rendering;

namespace EtherealStar.World.Island
{
    /// <summary>
    /// Lightweight camera-attached fullscreen atmosphere sheen quad recreating RigelFrix.github.io's
    /// .world-vignette sun-glow shafts, cool bottom haze, and soft edge framing on orthographic cameras.
    /// Automatically resizes to match camera orthographicSize &amp; aspect with zero per-frame allocations.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("Ethereal Star/Island/Island Atmosphere Overlay")]
    public sealed class IslandAtmosphereOverlay : MonoBehaviour
    {
        [SerializeField] private Camera targetCamera;
        [SerializeField] private Material gradeMaterial;
        [SerializeField] private float nearOffset = 1.0f;

        private Mesh quadMesh;
        private MeshFilter meshFilter;
        private MeshRenderer meshRenderer;

        public void Configure(Camera cam, Material mat)
        {
            targetCamera = cam;
            gradeMaterial = mat;
            EnsureSetup();
            SyncTransform();
        }

        private void OnEnable()
        {
            EnsureSetup();
            SyncTransform();
        }

        private void OnDestroy()
        {
            if (quadMesh != null)
            {
                if (Application.isPlaying) Destroy(quadMesh);
                else DestroyImmediate(quadMesh);
                quadMesh = null;
            }
        }

        private void LateUpdate()
        {
            SyncTransform();
        }

        private void EnsureSetup()
        {
            if (targetCamera == null)
            {
                targetCamera = GetComponentInParent<Camera>();
                if (targetCamera == null) targetCamera = Camera.main;
            }

            if (meshFilter == null) meshFilter = GetComponent<MeshFilter>();
            if (meshRenderer == null) meshRenderer = GetComponent<MeshRenderer>();

            if (quadMesh == null)
            {
                quadMesh = BuildUnitQuad();
            }

            if (meshFilter != null && meshFilter.sharedMesh != quadMesh)
            {
                meshFilter.sharedMesh = quadMesh;
            }

            if (meshRenderer != null)
            {
                if (gradeMaterial != null && meshRenderer.sharedMaterial != gradeMaterial)
                {
                    meshRenderer.sharedMaterial = gradeMaterial;
                }
                meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
                meshRenderer.receiveShadows = false;
                meshRenderer.lightProbeUsage = LightProbeUsage.Off;
                meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
        }

        private void SyncTransform()
        {
            if (targetCamera == null) return;

            float z = targetCamera.nearClipPlane + Mathf.Max(0.25f, nearOffset);
            float h;
            float w;
            if (targetCamera.orthographic)
            {
                h = targetCamera.orthographicSize * 2.05f;
                w = h * Mathf.Max(0.25f, targetCamera.aspect);
            }
            else
            {
                float dist = Mathf.Max(0.25f, z);
                h = 2f * dist * Mathf.Tan(targetCamera.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.05f;
                w = h * Mathf.Max(0.25f, targetCamera.aspect);
            }

            if (transform.parent == targetCamera.transform)
            {
                transform.localPosition = new Vector3(0f, 0f, z);
                transform.localRotation = Quaternion.identity;
                transform.localScale = new Vector3(w, h, 1f);
            }
            else
            {
                transform.SetPositionAndRotation(
                    targetCamera.transform.position + targetCamera.transform.forward * z,
                    targetCamera.transform.rotation);
                transform.localScale = new Vector3(w, h, 1f);
            }
        }

        private static Mesh BuildUnitQuad()
        {
            Mesh m = new() { name = "AtmosphereGradeQuad" };
            m.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3( 0.5f, -0.5f, 0f),
                new Vector3( 0.5f,  0.5f, 0f),
                new Vector3(-0.5f,  0.5f, 0f),
            };
            m.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f),
            };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 200f);
            return m;
        }
    }
}
