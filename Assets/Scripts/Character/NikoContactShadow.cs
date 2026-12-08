using Niko.Locomotion;
using UnityEngine;
using UnityEngine.Rendering;

namespace Niko.Character
{
    /// <summary>
    /// Soft radial ground contact shadow under Niko's feet (ported 1:1 from RigelFrix.github.io
    /// world-niko.js lines 2039-2044) so Niko reads clearly grounded even inside tree canopy
    /// shadows or shaded cliffs. Expands and fades cleanly with jump/fall lift.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(150)]
    [AddComponentMenu("Niko/Contact Shadow")]
    public sealed class NikoContactShadow : MonoBehaviour
    {
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        [SerializeField] private Material shadowMaterial;
        [SerializeField] private float baseDiameter = 1.28f;
        [SerializeField] private float groundOffset = 0.035f;
        [SerializeField] [Range(0f, 1f)] private float baseOpacity = 0.52f;
        [SerializeField] private Color shadowColor = new(0.06f, 0.11f, 0.20f, 1.0f);

        private NikoLocomotionController loco;
        private Transform discTransform;
        private MeshRenderer discRenderer;
        private Mesh discMesh;
        private Material runtimeMat;
        private MaterialPropertyBlock mpb;

        public void Configure(Material mat)
        {
            shadowMaterial = mat;
            if (Application.isPlaying)
            {
                EnsureDisc();
            }
        }

        private void Awake()
        {
            mpb = new MaterialPropertyBlock();
            loco = GetComponent<NikoLocomotionController>();
            EnsureDisc();
        }

        private void OnDestroy()
        {
            if (discMesh != null)
            {
                if (Application.isPlaying) Destroy(discMesh);
                else DestroyImmediate(discMesh);
                discMesh = null;
            }
            if (runtimeMat != null)
            {
                if (Application.isPlaying) Destroy(runtimeMat);
                else DestroyImmediate(runtimeMat);
                runtimeMat = null;
            }
        }

        private void EnsureDisc()
        {
            if (discTransform != null) return;

            Transform existing = transform.Find("ContactShadowDisc");
            GameObject go;
            if (existing != null)
            {
                go = existing.gameObject;
            }
            else
            {
                go = new GameObject("ContactShadowDisc");
                go.transform.SetParent(transform, false);
            }

            discTransform = go.transform;
            MeshFilter mf = go.GetComponent<MeshFilter>();
            if (mf == null) mf = go.AddComponent<MeshFilter>();
            discRenderer = go.GetComponent<MeshRenderer>();
            if (discRenderer == null) discRenderer = go.AddComponent<MeshRenderer>();

            if (discMesh == null)
            {
                discMesh = BuildUnitQuad();
            }
            mf.sharedMesh = discMesh;

            Material matToUse = shadowMaterial;
            if (matToUse == null)
            {
                Shader sh = Shader.Find("Stylized/Contact Shadow");
                if (sh != null)
                {
                    runtimeMat = new Material(sh) { name = "Runtime_NikoContactShadow" };
                    matToUse = runtimeMat;
                }
            }

            if (matToUse != null)
            {
                discRenderer.sharedMaterial = matToUse;
            }
            discRenderer.shadowCastingMode = ShadowCastingMode.Off;
            discRenderer.receiveShadows = false;
            discRenderer.lightProbeUsage = LightProbeUsage.Off;
            discRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        private void LateUpdate()
        {
            if (discTransform == null || discRenderer == null) return;

            bool inTraversal = loco != null && loco.State != null && loco.State.IsInTraversal;
            if (inTraversal)
            {
                if (discRenderer.enabled) discRenderer.enabled = false;
                return;
            }

            if (!discRenderer.enabled) discRenderer.enabled = true;

            float lift = 0f;
            if (loco != null && loco.State != null)
            {
                NikoLocoState s = loco.State;
                if (s.Jumping || s.Falling || s.Airborne)
                {
                    lift = Mathf.Max(0f, s.JumpLift);
                }
            }

            Vector3 rootPos = transform.position;
            discTransform.SetPositionAndRotation(
                new Vector3(rootPos.x, rootPos.y - lift + groundOffset, rootPos.z),
                Quaternion.Euler(90f, 0f, 0f));

            float diameter = baseDiameter * (1f + lift * 0.22f);
            discTransform.localScale = new Vector3(diameter, diameter, 1f);

            float opacity = Mathf.Max(0.12f, 1f - lift * 0.55f);
            Color col = shadowColor;
            col.a = baseOpacity;
            mpb.SetColor(ColorId, col);
            mpb.SetFloat(OpacityId, opacity);
            discRenderer.SetPropertyBlock(mpb);
        }

        private static Mesh BuildUnitQuad()
        {
            Mesh m = new() { name = "ContactShadowQuad" };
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
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
            return m;
        }
    }
}
