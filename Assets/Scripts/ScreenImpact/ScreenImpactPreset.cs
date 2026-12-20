using System.Collections.Generic;
using UnityEngine;

namespace EtherealStar.ScreenImpact
{
    [CreateAssetMenu(fileName = "ScreenImpactPreset", menuName = "Ethereal Star/Screen Impact/Impact Preset", order = 0)]
    public sealed class ScreenImpactPreset : ScriptableObject
    {
        [Min(0)]
        [SerializeField] private int priority = 10;

        [Tooltip("Sequential impact steps. Middle step mirrors Vefects Impact Frame at t≈0.06s.")]
        [SerializeField] private List<ScreenImpactTintFlash> flashes = new List<ScreenImpactTintFlash>
        {
            ScreenImpactTintFlash.DefaultBlack,
            ScreenImpactTintFlash.DefaultVefectsPeak,
            ScreenImpactTintFlash.DefaultBlack
        };

        public int Priority => priority;
        public IReadOnlyList<ScreenImpactTintFlash> Flashes => flashes;

        public float TotalDuration
        {
            get
            {
                if (flashes == null || flashes.Count == 0)
                    return 0.01f;

                float sum = 0f;
                for (int i = 0; i < flashes.Count; i++)
                    sum += Mathf.Max(0.01f, flashes[i].duration);

                return Mathf.Max(0.01f, sum);
            }
        }

        public ScreenImpactRequest CreateRequest(
            Transform impactCenter = null,
            Vector3 impactCenterLocalOffset = default)
        {
            ScreenImpactTintFlash[] copy = flashes != null && flashes.Count > 0
                ? flashes.ToArray()
                : new[] { ScreenImpactTintFlash.DefaultVefectsPeak };

            return new ScreenImpactRequest
            {
                Priority = priority,
                Flashes = copy,
                ImpactCenter = impactCenter,
                ImpactCenterLocalOffset = impactCenterLocalOffset
            };
        }

        public ScreenImpactRequest CreateDirectionalRequest(
            Vector3 worldImpactPoint,
            Vector3 worldImpactDirection,
            Renderer[] subjectRenderers = null)
        {
            ScreenImpactTintFlash[] copy = flashes != null && flashes.Count > 0
                ? flashes.ToArray()
                : ScreenImpactTintFlash.CreateDefaultProceduralImpactSequence();

            return new ScreenImpactRequest
            {
                Priority = priority,
                Flashes = copy,
                UseWorldImpactPoint = true,
                WorldImpactPoint = worldImpactPoint,
                WorldImpactDirection = worldImpactDirection.sqrMagnitude > 1e-4f ? worldImpactDirection.normalized : Vector3.forward,
                SubjectRenderers = subjectRenderers,
                ProceduralStyleOverride = -1,
                ImpactIntensity = 1f
            };
        }

        public ScreenImpactRequest CreateCollisionRequest(in ScreenImpactCollisionContext context)
        {
            ScreenImpactTintFlash[] copy = flashes != null && flashes.Count > 0
                ? flashes.ToArray()
                : ScreenImpactTintFlash.CreateDefaultProceduralImpactSequence();

            Vector3 dir = context.ImpactDirection.sqrMagnitude > 1e-4f ? context.ImpactDirection.normalized : Vector3.forward;
            return new ScreenImpactRequest
            {
                Priority = priority,
                Flashes = copy,
                UseWorldImpactPoint = true,
                WorldImpactPoint = context.ContactWorldPos,
                WorldImpactDirection = dir,
                SubjectRenderers = context.AttackerRenderers,
                HasCollisionContext = true,
                AttackerWorldPos = context.AttackerWorldPos,
                TargetWorldPos = context.TargetWorldPos,
                TargetForward = context.TargetForward.sqrMagnitude > 1e-4f ? context.TargetForward.normalized : -dir,
                TargetWorldRadius = Mathf.Max(0.25f, context.TargetWorldRadius),
                ImpactIntensity = Mathf.Clamp(context.Intensity > 0.01f ? context.Intensity : 1f, 0.55f, 1.55f),
                ProceduralSeed = context.ProceduralSeed,
                ProceduralStyleOverride = context.StyleOverride,
                TargetRenderers = context.TargetRenderers
            };
        }

        public static ScreenImpactPreset CreateRuntimeAnimePunchDefault()
        {
            ScreenImpactPreset preset = CreateInstance<ScreenImpactPreset>();
            preset.name = "Runtime_HitImpact_ProceduralCollision";
            preset.priority = 20;
            preset.flashes = new List<ScreenImpactTintFlash>(ScreenImpactTintFlash.CreateDefaultProceduralImpactSequence());
            return preset;
        }

        public static ScreenImpactPreset CreateRuntimeVefectsOverviewDefault()
        {
            ScreenImpactPreset preset = CreateInstance<ScreenImpactPreset>();
            preset.name = "Runtime_HitImpact_VefectsOverview";
            preset.priority = 20;
            preset.flashes = new List<ScreenImpactTintFlash>(ScreenImpactTintFlash.CreateDefaultVefectsOverviewSequence());
            return preset;
        }

        public static ScreenImpactPreset CreateRuntimeAnimeVefectsHybridDefault()
        {
            ScreenImpactPreset preset = CreateInstance<ScreenImpactPreset>();
            preset.name = "Runtime_HitImpact_AnimeVefectsHybrid";
            preset.priority = 20;
            preset.flashes = new List<ScreenImpactTintFlash>(ScreenImpactTintFlash.CreateDefaultAnimeVefectsHybridSequence());
            return preset;
        }

#if UNITY_EDITOR
        private static bool IsEmpty(AnimationCurve curve) => curve == null || curve.length == 0;

        private void OnValidate()
        {
            if (flashes == null)
                flashes = new List<ScreenImpactTintFlash>();

            for (int i = 0; i < flashes.Count; i++)
            {
                ScreenImpactTintFlash flash = flashes[i];
                flash.duration = Mathf.Max(0.01f, flash.duration);
                flash.strength = Mathf.Clamp01(flash.strength);
                if (flash.fadeInCurve == null || flash.fadeInCurve.length == 0)
                    flash.fadeInCurve = ScreenImpactTintFlash.DefaultFadeInCurve;
                if (flash.fadeOutCurve == null || flash.fadeOutCurve.length == 0)
                    flash.fadeOutCurve = ScreenImpactTintFlash.DefaultFadeOutCurve;
                flash.distortIntensity = Mathf.Clamp(flash.distortIntensity, 0f, 8f);
                flash.distortSize = Mathf.Clamp(flash.distortSize, 0f, 4f);
                if (flash.distortRadius <= 0f)
                    flash.distortRadius = 4f;
                flash.distortRadius = Mathf.Clamp(flash.distortRadius, 0.25f, 8f);
                flash.distortAmount = Mathf.Clamp(flash.distortAmount, 0f, 0.2f);
                flash.distortBoost = Mathf.Clamp(flash.distortBoost, 0f, 4f);
                flash.distortContrast = Mathf.Clamp(flash.distortContrast, 0f, 20f);
                flash.distortDesaturate = Mathf.Clamp01(flash.distortDesaturate);

                // Steps authored before the Vefects curves existed come back with empty curves.
                // Fill graded steps with the reference shape so they animate like the Port.
                if (flash.screenDistort)
                {
                    if (IsEmpty(flash.distortIntensityCurve))
                        flash.distortIntensityCurve = ScreenImpactTintFlash.DefaultDistortIntensityCurve;
                    if (IsEmpty(flash.distortContrastCurve))
                        flash.distortContrastCurve = ScreenImpactTintFlash.DefaultDistortContrastCurve;
                    if (IsEmpty(flash.distortBoostCurve))
                        flash.distortBoostCurve = ScreenImpactTintFlash.DefaultDistortBoostCurve;
                    if (IsEmpty(flash.distortDesaturateCurve))
                        flash.distortDesaturateCurve = ScreenImpactTintFlash.DefaultDistortDesaturateCurve;
                    if (IsEmpty(flash.distortSizeCurve))
                        flash.distortSizeCurve = ScreenImpactTintFlash.DefaultDistortSizeCurve;

                    // polarityCurve is left alone on purpose: empty = never flip, which is the
                    // no-Invert behaviour. Opt in per step, or use the Vefects Frame preset.
                }

                if (flash.silhouetteThreshold <= 0f)
                    flash.silhouetteThreshold = 0.5f;
                flash.silhouetteThreshold = Mathf.Clamp(flash.silhouetteThreshold, 0.01f, 0.99f);
                flash.silhouetteEdge = Mathf.Clamp(flash.silhouetteEdge, 0f, 8f);
                if (flash.animeStage != ScreenImpactAnimeStage.Off)
                {
                    if (flash.animeSphereRadius <= 0f)
                        flash.animeSphereRadius = flash.animeStage == ScreenImpactAnimeStage.ProceduralCollision ? 0.42f : 0.25f;
                    flash.animeSphereRadius = Mathf.Clamp(flash.animeSphereRadius, 0.05f, 1.25f);
                    flash.animeSpikeIntensity = Mathf.Clamp(flash.animeSpikeIntensity, 0f, 2.0f);
                    flash.animeBlurStrength = Mathf.Clamp(flash.animeBlurStrength, 0f, 0.08f);
                    flash.animeDirectionalBlurCohesion = Mathf.Clamp(flash.animeDirectionalBlurCohesion, 0f, 1.5f);
                    if (flash.animeStage == ScreenImpactAnimeStage.ProceduralCollision)
                    {
                        if (flash.animeTargetEmphasis <= 0f)
                            flash.animeTargetEmphasis = 1.0f;
                        flash.animeTargetEmphasis = Mathf.Clamp(flash.animeTargetEmphasis, 0f, 1.6f);
                        flash.animeDistortionStrength = Mathf.Clamp(flash.animeDistortionStrength, 0f, 0.06f);
                        flash.animeVariationAmount = Mathf.Clamp01(flash.animeVariationAmount);
                        flash.animeCharStreakWarp = Mathf.Clamp(flash.animeCharStreakWarp, 0f, 0.12f);
                        flash.animeCharStreakChroma = Mathf.Clamp(flash.animeCharStreakChroma, 0f, 1.2f);
                        flash.animeCharStreakAfterglow = Mathf.Clamp(flash.animeCharStreakAfterglow, 0f, 1.5f);
                        flash.animeHybridSceneReadability = Mathf.Clamp01(flash.animeHybridSceneReadability);
                    }
                    else if (flash.animeStage == ScreenImpactAnimeStage.VefectsOverview)
                    {
                        if (flash.animeTargetEmphasis <= 0f)
                            flash.animeTargetEmphasis = 1.15f;
                        flash.animeTargetEmphasis = Mathf.Clamp(flash.animeTargetEmphasis, 0f, 1.6f);
                        ScreenImpactTintFlash.SanitizeVefectsOverviewSettings(ref flash);
                    }
                }
                flashes[i] = flash;
            }
        }
#endif
    }
}
