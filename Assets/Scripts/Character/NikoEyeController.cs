using UnityEngine;

namespace Niko.Character
{
    /// <summary>
    /// Drives Niko's Genshin-style layered eye shader (automatic blink cadence and iris gaze)
    /// using a MaterialPropertyBlock created in Awake (no material instancing or GC churn).
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Niko/Eye Controller")]
    public sealed class NikoEyeController : MonoBehaviour
    {
        private static readonly int EyeShutId = Shader.PropertyToID("_EyeShut");
        private static readonly int EyeGazeId = Shader.PropertyToID("_EyeGaze");

        [Header("Eye Renderers")]
        [SerializeField] private Renderer leftEyeRenderer;
        [SerializeField] private Renderer rightEyeRenderer;

        [Header("Blink Cadence (world-niko.js)")]
        [SerializeField] private bool autoBlink = true;
        [Min(0.2f)] [SerializeField] private float minBlinkInterval = 2.4f;
        [Min(0.2f)] [SerializeField] private float maxBlinkInterval = 5.0f;
        [Min(0.02f)] [SerializeField] private float blinkDuration = 0.14f;

        [Header("Manual Overrides")]
        [Range(0f, 1f)] [SerializeField] private float manualBlinkWeight = 0f;
        [SerializeField] private Vector2 gazeOffset = Vector2.zero;
        [Min(0.01f)] [SerializeField] private float maxGazeOffset = 0.08f;

        private MaterialPropertyBlock propertyBlock;
        private float nextBlinkTime;
        private float blinkTimer = -1f;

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

        public void SetEyeRenderers(Renderer left, Renderer right)
        {
            leftEyeRenderer = left;
            rightEyeRenderer = right;
        }

        private void Awake()
        {
            propertyBlock = new MaterialPropertyBlock();
            AutoFindRenderers();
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
                        shut = 1f;
                    }
                    else
                    {
                        blinkTimer = -1f;
                        ScheduleNextBlink(now);
                    }
                }
            }

            ApplyProperties(shut, Vector2.ClampMagnitude(gazeOffset, maxGazeOffset));
        }

        private void ApplyProperties(float shut, Vector2 gaze)
        {
            if (propertyBlock == null)
            {
                return;
            }

            ApplyToRenderer(leftEyeRenderer, shut, gaze);
            ApplyToRenderer(rightEyeRenderer, shut, gaze);
        }

        private void ApplyToRenderer(Renderer target, float shut, Vector2 gaze)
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
            if (leftEyeRenderer != null && rightEyeRenderer != null)
            {
                return;
            }

            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (leftEyeRenderer == null && renderers[i].name == "Niko_Eye_L")
                {
                    leftEyeRenderer = renderers[i];
                }
                else if (rightEyeRenderer == null && renderers[i].name == "Niko_Eye_R")
                {
                    rightEyeRenderer = renderers[i];
                }
            }
        }
    }
}
