using UnityEngine;

namespace PixelPass
{
    public static class HitImpactService
    {
        private static IHitImpactPlayback s_ActivePlayback;
        private static HitImpactShaderParams s_CurrentParams;

        public static bool IsActive => s_ActivePlayback != null && s_CurrentParams.IsVisible;

        public static HitImpactShaderParams CurrentParams => s_CurrentParams;

        public static void Play(HitImpactPreset preset, HitImpactContext context)
        {
            if (preset == null || preset.StepCount == 0)
            {
                return;
            }

            HitImpactResolvedPlayback playback = preset.BuildPlayback(context);
            if (playback.StepCount == 0)
            {
                return;
            }

            s_ActivePlayback = new PresetPlayback(playback);
            RefreshParams();
        }

        public static void Play(HitImpactStep step, HitImpactContext context)
        {
            if (step == null)
            {
                return;
            }

            HitImpactResolvedStep resolved = new HitImpactResolvedStep(
                step,
                step.duration,
                1f,
                step.luminanceThreshold,
                context.targetLayers.value != 0 ? context.targetLayers.value : step.targetLayers.value);

            HitImpactResolvedPlayback playback = new HitImpactResolvedPlayback(
                new[] { resolved },
                context.camera != null ? context.camera : Camera.main,
                context.GetWorldFocus(),
                context.target);

            s_ActivePlayback = new PresetPlayback(playback);
            RefreshParams();
        }

        public static void Stop()
        {
            s_ActivePlayback = null;
            s_CurrentParams = default;
        }

        public static void Tick()
        {
            if (s_ActivePlayback == null)
            {
                s_CurrentParams = default;
                return;
            }

            s_ActivePlayback.Advance(Time.unscaledDeltaTime);
            if (s_ActivePlayback.IsFinished)
            {
                s_ActivePlayback = null;
                s_CurrentParams = default;
                return;
            }

            RefreshParams();
        }

        private static void RefreshParams()
        {
            if (s_ActivePlayback == null)
            {
                s_CurrentParams = default;
                return;
            }

            s_CurrentParams = s_ActivePlayback.BuildShaderParams();
        }

        private static Vector2 ResolveFocusScreenUv(HitImpactStep step, Camera camera, Vector3? worldFocus)
        {
            if (step.focusMode == ImpactFrameFocusMode.FullScreen)
            {
                return step.GetDefaultFocusScreenUv();
            }

            if (step.focusMode == ImpactFrameFocusMode.CustomScreenPoint)
            {
                return step.customScreenPoint;
            }

            if (step.focusMode == ImpactFrameFocusMode.WorldPosition && worldFocus.HasValue && camera != null)
            {
                Vector3 viewport = camera.WorldToViewportPoint(worldFocus.Value);
                if (viewport.z > 0f)
                {
                    return new Vector2(viewport.x, viewport.y);
                }
            }

            return step.GetDefaultFocusScreenUv();
        }

        private interface IHitImpactPlayback
        {
            bool IsFinished { get; }

            void Advance(float deltaTime);

            HitImpactShaderParams BuildShaderParams();
        }

        private sealed class PresetPlayback : IHitImpactPlayback
        {
            private readonly HitImpactResolvedPlayback m_Playback;
            private int m_StepIndex;
            private float m_StepElapsed;

            public PresetPlayback(HitImpactResolvedPlayback playback)
            {
                m_Playback = playback;
                m_StepIndex = 0;
                m_StepElapsed = 0f;
                SkipEmptySteps();
            }

            public bool IsFinished => m_StepIndex >= m_Playback.StepCount;

            public void Advance(float deltaTime)
            {
                m_StepElapsed += deltaTime;

                while (!IsFinished)
                {
                    HitImpactResolvedStep step = GetCurrentStep();
                    if (step.step == null)
                    {
                        m_StepIndex++;
                        m_StepElapsed = 0f;
                        SkipEmptySteps();
                        continue;
                    }

                    if (m_StepElapsed < step.duration)
                    {
                        break;
                    }

                    m_StepElapsed -= step.duration;
                    m_StepIndex++;
                    SkipEmptySteps();
                }
            }

            public HitImpactShaderParams BuildShaderParams()
            {
                HitImpactResolvedStep resolved = GetCurrentStep();
                if (resolved.step == null)
                {
                    return default;
                }

                float normalizedTime = Mathf.Clamp01(m_StepElapsed / Mathf.Max(resolved.duration, 0.0001f));
                float envelope = resolved.step.EvaluateIntensity(normalizedTime) * resolved.intensityScale;
                Vector2 focusUv = ResolveFocusScreenUv(
                    resolved.step,
                    m_Playback.camera,
                    m_Playback.worldFocus);

                return new HitImpactShaderParams(envelope, focusUv, resolved.step, resolved, m_Playback.maskTarget);
            }

            private HitImpactResolvedStep GetCurrentStep()
            {
                if (m_Playback.steps == null || m_StepIndex < 0 || m_StepIndex >= m_Playback.steps.Length)
                {
                    return default;
                }

                return m_Playback.steps[m_StepIndex];
            }

            private void SkipEmptySteps()
            {
                while (!IsFinished && GetCurrentStep().step == null)
                {
                    m_StepIndex++;
                }
            }
        }
    }
}
