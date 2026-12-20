using System.Collections.Generic;
using UnityEngine;

namespace EtherealStar.Character
{
    /// <summary>
    /// Drives Niko's automatic blink cadence, eye gaze, and facial BlendShapes:
    /// - Primary mode: drives 3D BlendShapes on Niko_Head (eye_close, look_left/right/up/down,
    ///   plus expression & character customization sliders via SetBlendShapeWeight).
    /// - Legacy fallback: drives MaterialPropertyBlock _EyeShut/_EyeGaze on Niko_Eye_L/R decals.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Character/Eye Controller")]
    public sealed class CharacterEyeController : MonoBehaviour
    {
        private static readonly int EyeShutId = Shader.PropertyToID("_EyeShut");
        private static readonly int EyeGazeId = Shader.PropertyToID("_EyeGaze");

        [Header("3D Head BlendShape Renderer")]
        [SerializeField] private SkinnedMeshRenderer headRenderer;

        [Header("Legacy Eye Decal Renderers (Fallback)")]
        [SerializeField] private Renderer leftEyeRenderer;
        [SerializeField] private Renderer rightEyeRenderer;

        [Header("Blink Cadence")]
        [SerializeField] private bool autoBlink = true;
        [Min(0.2f)] [SerializeField] private float minBlinkInterval = 2.4f;
        [Min(0.2f)] [SerializeField] private float maxBlinkInterval = 5.0f;
        [Min(0.02f)] [SerializeField] private float blinkDuration = 0.15f;

        [Header("Manual Overrides")]
        [Range(0f, 1f)] [SerializeField] private float manualBlinkWeight = 0f;
        [SerializeField] private Vector2 gazeOffset = Vector2.zero;
        [Min(0.01f)] [SerializeField] private float maxGazeOffset = 0.08f;

        private MaterialPropertyBlock propertyBlock;
        private readonly Dictionary<string, int> blendShapeIndexCache = new();
        private int idxEyeClose = -1;
        private int idxLookLeft = -1;
        private int idxLookRight = -1;
        private int idxLookUp = -1;
        private int idxLookDown = -1;

        private float nextBlinkTime;
        private float blinkTimer = -1f;

        public SkinnedMeshRenderer HeadRenderer => headRenderer;

        public Vector2 GazeOffset
        {
            get => gazeOffset;
            set => gazeOffset = Vector2.ClampMagnitude(value, maxGazeOffset);
        }

        public float ManualBlinkWeight
        {
            get => manualBlinkWeight;
            set => manualBlinkWeight = Mathf.Clamp01(value);
        }

        public void SetHeadRenderer(SkinnedMeshRenderer head)
        {
            headRenderer = head;
            RebuildBlendShapeCache();
        }

        public void SetEyeRenderers(Renderer left, Renderer right)
        {
            leftEyeRenderer = left;
            rightEyeRenderer = right;
        }

        /// <summary>
        /// Sets any named expression or customization BlendShape on Niko_Head (weight01 in [0..1]).
        /// </summary>
        public bool SetBlendShapeWeight(string blendShapeName, float weight01)
        {
            if (headRenderer == null || string.IsNullOrEmpty(blendShapeName))
            {
                return false;
            }

            if (blendShapeIndexCache.Count == 0)
            {
                RebuildBlendShapeCache();
            }

            if (!blendShapeIndexCache.TryGetValue(blendShapeName, out int index))
            {
                return false;
            }

            headRenderer.SetBlendShapeWeight(index, Mathf.Clamp01(weight01) * 100f);
            return true;
        }

        private void Awake()
        {
            propertyBlock = new MaterialPropertyBlock();
            AutoFindRenderers();
            RebuildBlendShapeCache();
            ScheduleNextBlink(Time.time);
        }

        private void LateUpdate()
        {
            float shut = manualBlinkWeight;
            if (autoBlink)
            {
                float now = Time.time;
                if (blinkTimer < 0f && now >= nextBlinkTime)
                {
                    blinkTimer = 0f;
                }

                if (blinkTimer >= 0f)
                {
                    blinkTimer += Time.deltaTime;
                    if (blinkTimer < blinkDuration)
                    {
                        // Smooth ease-in-out triangle pulse for natural 3D eyelid blink
                        float phase = Mathf.Clamp01(blinkTimer / blinkDuration);
                        float tri = phase < 0.45f
                            ? (phase / 0.45f)
                            : (1f - (phase - 0.45f) / 0.55f);
                        shut = Mathf.Max(shut, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(tri)));
                    }
                    else
                    {
                        blinkTimer = -1f;
                        ScheduleNextBlink(now);
                    }
                }
            }

            Vector2 clampedGaze = Vector2.ClampMagnitude(gazeOffset, maxGazeOffset);
            ApplyProperties(shut, clampedGaze);
        }

        private void ApplyProperties(float shut, Vector2 gaze)
        {
            if (headRenderer != null && idxEyeClose >= 0)
            {
                headRenderer.SetBlendShapeWeight(idxEyeClose, Mathf.Clamp01(shut) * 100f);

                float invMax = maxGazeOffset > 1e-4f ? (1f / maxGazeOffset) : 1f;
                float gx = Mathf.Clamp(gaze.x * invMax, -1f, 1f);
                float gy = Mathf.Clamp(gaze.y * invMax, -1f, 1f);
                if (idxLookRight >= 0) headRenderer.SetBlendShapeWeight(idxLookRight, Mathf.Max(0f, gx) * 100f);
                if (idxLookLeft >= 0) headRenderer.SetBlendShapeWeight(idxLookLeft, Mathf.Max(0f, -gx) * 100f);
                if (idxLookUp >= 0) headRenderer.SetBlendShapeWeight(idxLookUp, Mathf.Max(0f, gy) * 100f);
                if (idxLookDown >= 0) headRenderer.SetBlendShapeWeight(idxLookDown, Mathf.Max(0f, -gy) * 100f);
            }

            if (propertyBlock != null)
            {
                ApplyToLegacyRenderer(leftEyeRenderer, shut, gaze);
                ApplyToLegacyRenderer(rightEyeRenderer, shut, gaze);
            }
        }

        private void ApplyToLegacyRenderer(Renderer target, float shut, Vector2 gaze)
        {
            if (target == null)
            {
                return;
            }

            target.GetPropertyBlock(propertyBlock);
            propertyBlock.SetFloat(EyeShutId, shut);
            propertyBlock.SetVector(EyeGazeId, new Vector4(gaze.x, gaze.y, 0f, 0f));
            target.SetPropertyBlock(propertyBlock);
        }

        private void ScheduleNextBlink(float now)
        {
            float lo = Mathf.Min(minBlinkInterval, maxBlinkInterval);
            float hi = Mathf.Max(minBlinkInterval, maxBlinkInterval);
            nextBlinkTime = now + Random.Range(lo, hi);
        }

        private void AutoFindRenderers()
        {
            if (headRenderer == null)
            {
                SkinnedMeshRenderer[] skinned = GetComponentsInChildren<SkinnedMeshRenderer>(true);
                SkinnedMeshRenderer bodyFallback = null;
                for (int i = 0; i < skinned.Length; i++)
                {
                    if (skinned[i] == null) continue;
                    if (skinned[i].name.Equals("Head", System.StringComparison.OrdinalIgnoreCase) ||
                        skinned[i].name.EndsWith("_Head", System.StringComparison.OrdinalIgnoreCase))
                    {
                        headRenderer = skinned[i];
                        break;
                    }
                    if (bodyFallback == null &&
                        skinned[i].sharedMesh != null &&
                        skinned[i].sharedMesh.blendShapeCount > 0 &&
                        (skinned[i].name.Equals("Body", System.StringComparison.OrdinalIgnoreCase) ||
                         skinned[i].name.EndsWith("_Body", System.StringComparison.OrdinalIgnoreCase) ||
                         HasEyeCloseBlendShape(skinned[i].sharedMesh)))
                    {
                        bodyFallback = skinned[i];
                    }
                }
                if (headRenderer == null && bodyFallback != null)
                {
                    headRenderer = bodyFallback;
                }
            }

            if (leftEyeRenderer != null && rightEyeRenderer != null)
            {
                return;
            }

            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                string rn = renderers[i].name;
                if (leftEyeRenderer == null &&
                    (rn.Equals("Eye_L", System.StringComparison.OrdinalIgnoreCase) ||
                     rn.EndsWith("_Eye_L", System.StringComparison.OrdinalIgnoreCase)))
                {
                    leftEyeRenderer = renderers[i];
                }
                else if (rightEyeRenderer == null &&
                         (rn.Equals("Eye_R", System.StringComparison.OrdinalIgnoreCase) ||
                          rn.EndsWith("_Eye_R", System.StringComparison.OrdinalIgnoreCase)))
                {
                    rightEyeRenderer = renderers[i];
                }
            }
        }

        private static bool HasEyeCloseBlendShape(Mesh mesh)
        {
            if (mesh == null) return false;
            int count = mesh.blendShapeCount;
            for (int i = 0; i < count; i++)
            {
                if (mesh.GetBlendShapeName(i) == "eye_close") return true;
            }
            return false;
        }

        private void RebuildBlendShapeCache()
        {
            blendShapeIndexCache.Clear();
            idxEyeClose = idxLookLeft = idxLookRight = idxLookUp = idxLookDown = -1;

            Mesh mesh = headRenderer != null ? headRenderer.sharedMesh : null;
            if (mesh == null)
            {
                return;
            }

            int count = mesh.blendShapeCount;
            for (int i = 0; i < count; i++)
            {
                string shapeName = mesh.GetBlendShapeName(i);
                blendShapeIndexCache[shapeName] = i;
            }

            blendShapeIndexCache.TryGetValue("eye_close", out idxEyeClose);
            blendShapeIndexCache.TryGetValue("look_left", out idxLookLeft);
            blendShapeIndexCache.TryGetValue("look_right", out idxLookRight);
            blendShapeIndexCache.TryGetValue("look_up", out idxLookUp);
            blendShapeIndexCache.TryGetValue("look_down", out idxLookDown);
        }
    }
}
