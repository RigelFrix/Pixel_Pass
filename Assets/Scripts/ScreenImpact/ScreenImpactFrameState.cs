using UnityEngine;

namespace EtherealStar.ScreenImpact
{
    /// <summary>
    /// Per-frame values for the impact filter (sibling to PixelPass).
    /// Grade and warp are independent: warp Intensity 0 kills Effect 1 circle without killing grade.
    /// ImpactCenterUV + EffectTime are frozen/driven from Play elapsed for stable retriggers.
    /// </summary>
    public static class ScreenImpactFrameState
    {
        public static bool IsActive { get; private set; }
        public static Color Tint { get; private set; } = Color.white;
        public static float FlashAmount { get; private set; }
        public static Vector2 ImpactCenterUV { get; private set; } = new Vector2(0.5f, 0.5f);
        public static float EffectTime { get; private set; }

        public static bool ScreenGrade { get; private set; }
        public static bool ScreenWarp { get; private set; }
        public static float DistortIntensity { get; private set; }
        public static float DistortSize { get; private set; } = 0.15f;
        public static float DistortRadius { get; private set; } = 4f;
        public static float DistortAmount { get; private set; } = 0.01f;
        public static float DistortBoost { get; private set; } = 2f;
        public static float DistortContrast { get; private set; } = 10f;
        public static float DistortDesaturate { get; private set; } = 1f;

        public static bool SilhouetteFloor { get; private set; }
        public static ScreenImpactFloorMode SilhouetteMode { get; private set; } = ScreenImpactFloorMode.Silhouette;
        public static float SilhouetteThreshold { get; private set; } = 0.5f;
        public static float SilhouetteEdge { get; private set; } = 2f;

        public static bool LutCore { get; private set; }
        public static ScreenImpactLutCoreMode LutCoreMode { get; private set; } = ScreenImpactLutCoreMode.VefectsRadius;
        public static float LutCoreAmount { get; private set; } = 1f;
        public static float LutCoreAmplitude { get; private set; } = 5f;
        public static float LutCoreDistortAmount { get; private set; } = 0.05f;
        public static float LutCorePan { get; private set; }
        public static float LutCoreSize { get; private set; } = 1f;

        public static ScreenImpactAnimeStage AnimeStage { get; private set; } = ScreenImpactAnimeStage.Off;
        public static float AnimeStepNormalizedTime { get; private set; }
        public static Vector2 AnimeScreenDirection { get; private set; } = Vector2.left;
        public static Color AnimeInkColor { get; private set; } = Color.black;
        public static Color AnimePaperColor { get; private set; } = Color.white;
        public static Color AnimeAccentColor { get; private set; } = ScreenImpactTintFlash.DefaultAnimeAcidYellow;
        public static Color AnimeRimColorA { get; private set; } = ScreenImpactTintFlash.DefaultAnimePinkMagenta;
        public static Color AnimeRimColorB { get; private set; } = ScreenImpactTintFlash.DefaultAnimeCrimson;
        public static float AnimeSphereRadius { get; private set; } = 0.25f;
        public static float AnimeSpikeIntensity { get; private set; } = 0.65f;
        public static float AnimeBlurStrength { get; private set; }
        public static bool SubjectSilhouetteOnly { get; private set; }
        public static Renderer[] SubjectRenderers { get; private set; }
        public static Renderer[] TargetRenderers { get; private set; }
        public static Vector2 TargetUV { get; private set; } = new Vector2(0.5f, 0.5f);
        public static Vector2 AttackerUV { get; private set; } = new Vector2(0.5f, 0.5f);
        public static float ProceduralSeed { get; private set; }
        public static float ProceduralIntensity { get; private set; } = 1f;
        public static float TargetScreenRadius { get; private set; } = 0.14f;
        public static int ProceduralStyleIndex { get; private set; }
        public static float ProceduralTargetEmphasis { get; private set; } = 1f;
        public static float ProceduralDistortionStrength { get; private set; } = 0.018f;
        public static float ProceduralVariationAmount { get; private set; } = 0.75f;
        public static float ContactToTargetDist { get; private set; } = 0.10f;
        // x = orthographic depthOrder (-1 target closer, +1 target deeper), y = fwdVsRearBalance,
        // z = lateralSpaceBias, w = actorSeparationNorm
        public static Vector4 ProceduralSpatialMetrics { get; private set; } = new Vector4(0f, 0f, 0f, 0.5f);
        // xy = normalized openSpaceDir (pointing into largest available screen space), z = fwdRoom, w = rearRoom
        public static Vector4 ProceduralSpatialOpenSpace { get; private set; } = new Vector4(0f, 0f, 0.5f, 0.5f);

        // Vefects Overview Impact (Stage 7) compact uniforms
        // VefectsParamsA: x = warpStrength, y = ringAmplitude, z = ringSpikes, w = zapIntensity
        public static Vector4 VefectsParamsA { get; private set; } = new Vector4(
            ScreenImpactTintFlash.DefaultVefectsWarpStrength,
            ScreenImpactTintFlash.DefaultVefectsRingAmplitude,
            ScreenImpactTintFlash.DefaultVefectsRingSpikes,
            ScreenImpactTintFlash.DefaultVefectsZapIntensity);
        // VefectsParamsB: x = chromaSplit, y = domeGlowIntensity, z = worldContrast, w = reserved
        public static Vector4 VefectsParamsB { get; private set; } = new Vector4(
            ScreenImpactTintFlash.DefaultVefectsChromaSplit,
            ScreenImpactTintFlash.DefaultVefectsDomeGlowIntensity,
            ScreenImpactTintFlash.DefaultVefectsWorldContrast,
            0f);
        public static Color VefectsZapColor { get; private set; } = ScreenImpactTintFlash.DefaultVefectsZapCrimson;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Clear();
        }

        public static void Publish(
            Color tint,
            float flashAmount,
            Vector2 impactCenterUV,
            float effectTime,
            bool screenGrade,
            bool screenWarp,
            float distortIntensity,
            float distortSize,
            float distortRadius,
            float distortAmount,
            float distortBoost,
            float distortContrast,
            float distortDesaturate,
            bool silhouetteFloor,
            ScreenImpactFloorMode silhouetteMode,
            float silhouetteThreshold,
            float silhouetteEdge,
            bool lutCore,
            ScreenImpactLutCoreMode lutCoreMode,
            float lutCoreAmount,
            float lutCoreAmplitude,
            float lutCoreDistortAmount,
            float lutCorePan,
            float lutCoreSize,
            ScreenImpactAnimeStage animeStage = ScreenImpactAnimeStage.Off,
            float animeStepNormalizedTime = 0f,
            Vector2 animeScreenDirection = default,
            Color animeInkColor = default,
            Color animePaperColor = default,
            Color animeAccentColor = default,
            Color animeRimColorA = default,
            Color animeRimColorB = default,
            float animeSphereRadius = 0.25f,
            float animeSpikeIntensity = 0.65f,
            float animeBlurStrength = 0f,
            bool subjectSilhouetteOnly = false,
            Renderer[] subjectRenderers = null,
            Renderer[] targetRenderers = null,
            Vector2 targetUV = default,
            Vector2 attackerUV = default,
            float proceduralSeed = 0f,
            float proceduralIntensity = 1f,
            float targetScreenRadius = 0.14f,
            int proceduralStyleIndex = 0,
            float proceduralTargetEmphasis = 1f,
            float proceduralDistortionStrength = 0.018f,
            float proceduralVariationAmount = 0.75f,
            float contactToTargetDist = 0.10f,
            Vector4 proceduralSpatialMetrics = default,
            Vector4 proceduralSpatialOpenSpace = default,
            Vector4 vefectsParamsA = default,
            Vector4 vefectsParamsB = default,
            Color vefectsZapColor = default)
        {
            FlashAmount = Mathf.Clamp01(flashAmount);
            Tint = tint;
            ImpactCenterUV = new Vector2(
                Mathf.Clamp01(impactCenterUV.x),
                Mathf.Clamp01(impactCenterUV.y));
            EffectTime = Mathf.Max(0f, effectTime);

            ScreenGrade = screenGrade;
            ScreenWarp = screenWarp;
            DistortIntensity = Mathf.Clamp(distortIntensity, 0f, 8f);
            DistortSize = Mathf.Clamp(distortSize, 0f, 4f);
            DistortRadius = Mathf.Clamp(distortRadius, 0.25f, 8f);
            DistortAmount = Mathf.Clamp(distortAmount, 0f, 0.2f);
            DistortBoost = Mathf.Clamp(distortBoost, 0f, 4f);
            DistortContrast = Mathf.Clamp(distortContrast, 0f, 20f);
            DistortDesaturate = Mathf.Clamp01(distortDesaturate);

            SilhouetteFloor = silhouetteFloor;
            SilhouetteMode = silhouetteMode;
            SilhouetteThreshold = Mathf.Clamp(silhouetteThreshold, 0.01f, 0.99f);
            SilhouetteEdge = Mathf.Clamp(silhouetteEdge, 0f, 8f);

            LutCore = lutCore;
            LutCoreMode = lutCoreMode;
            LutCoreAmount = Mathf.Clamp01(lutCoreAmount);
            LutCoreAmplitude = Mathf.Clamp(lutCoreAmplitude, 0.5f, 30f);
            LutCoreDistortAmount = Mathf.Clamp(lutCoreDistortAmount, 0f, 0.5f);
            LutCorePan = lutCorePan;
            LutCoreSize = Mathf.Clamp(lutCoreSize, 0.05f, 4f);

            AnimeStage = animeStage;
            AnimeStepNormalizedTime = Mathf.Clamp01(animeStepNormalizedTime);
            AnimeScreenDirection = animeScreenDirection.sqrMagnitude > 1e-6f ? animeScreenDirection.normalized : Vector2.left;
            AnimeInkColor = animeInkColor;
            AnimePaperColor = animePaperColor;
            AnimeAccentColor = animeAccentColor;
            AnimeRimColorA = animeRimColorA;
            AnimeRimColorB = animeRimColorB;
            AnimeSphereRadius = Mathf.Clamp(animeSphereRadius, 0.05f, 1.25f);
            AnimeSpikeIntensity = Mathf.Clamp(animeSpikeIntensity, 0f, 2.0f);
            AnimeBlurStrength = Mathf.Clamp(animeBlurStrength, 0f, 0.08f);
            SubjectSilhouetteOnly = subjectSilhouetteOnly && animeStage != ScreenImpactAnimeStage.Off;
            SubjectRenderers = SubjectSilhouetteOnly ? subjectRenderers : null;
            TargetRenderers = SubjectSilhouetteOnly ? targetRenderers : null;
            TargetUV = new Vector2(Mathf.Clamp01(targetUV.x), Mathf.Clamp01(targetUV.y));
            AttackerUV = new Vector2(Mathf.Clamp01(attackerUV.x), Mathf.Clamp01(attackerUV.y));
            ProceduralSeed = proceduralSeed;
            ProceduralIntensity = Mathf.Clamp(proceduralIntensity, 0.55f, 1.55f);
            TargetScreenRadius = Mathf.Clamp(targetScreenRadius, 0.055f, 0.44f);
            ProceduralStyleIndex = Mathf.Clamp(proceduralStyleIndex, 0, 3);
            ProceduralTargetEmphasis = Mathf.Clamp(proceduralTargetEmphasis, 0f, 1.6f);
            ProceduralDistortionStrength = Mathf.Clamp(proceduralDistortionStrength, 0f, 0.06f);
            ProceduralVariationAmount = Mathf.Clamp01(proceduralVariationAmount);
            ContactToTargetDist = Mathf.Max(0f, contactToTargetDist);
            ProceduralSpatialMetrics = proceduralSpatialMetrics;
            ProceduralSpatialOpenSpace = proceduralSpatialOpenSpace;
            VefectsParamsA = vefectsParamsA.y > 0.05f
                ? vefectsParamsA
                : new Vector4(
                    ScreenImpactTintFlash.DefaultVefectsWarpStrength,
                    ScreenImpactTintFlash.DefaultVefectsRingAmplitude,
                    ScreenImpactTintFlash.DefaultVefectsRingSpikes,
                    ScreenImpactTintFlash.DefaultVefectsZapIntensity);
            VefectsParamsB = (vefectsParamsB.w > 0.5f || vefectsParamsB.z > 0.05f)
                ? vefectsParamsB
                : new Vector4(
                    ScreenImpactTintFlash.DefaultVefectsChromaSplit,
                    ScreenImpactTintFlash.DefaultVefectsDomeGlowIntensity,
                    ScreenImpactTintFlash.DefaultVefectsWorldContrast,
                    0f);
            VefectsZapColor = vefectsZapColor.a > 0.001f ? vefectsZapColor : ScreenImpactTintFlash.DefaultVefectsZapCrimson;

            IsActive = FlashAmount > 0.001f || ScreenGrade || ScreenWarp || LutCore || AnimeStage != ScreenImpactAnimeStage.Off;
        }

        public static void Clear()
        {
            IsActive = false;
            Tint = Color.white;
            FlashAmount = 0f;
            ImpactCenterUV = new Vector2(0.5f, 0.5f);
            EffectTime = 0f;
            ScreenGrade = false;
            ScreenWarp = false;
            DistortIntensity = 0f;
            DistortSize = 0.15f;
            DistortRadius = 4f;
            DistortAmount = 0.01f;
            DistortBoost = 2f;
            DistortContrast = 10f;
            DistortDesaturate = 1f;
            SilhouetteFloor = false;
            SilhouetteMode = ScreenImpactFloorMode.Silhouette;
            SilhouetteThreshold = 0.5f;
            SilhouetteEdge = 2f;
            LutCore = false;
            LutCoreMode = ScreenImpactLutCoreMode.VefectsRadius;
            LutCoreAmount = 1f;
            LutCoreAmplitude = 5f;
            LutCoreDistortAmount = 0.05f;
            LutCorePan = 0f;
            LutCoreSize = 1f;
            AnimeStage = ScreenImpactAnimeStage.Off;
            AnimeStepNormalizedTime = 0f;
            AnimeScreenDirection = Vector2.left;
            AnimeInkColor = Color.black;
            AnimePaperColor = Color.white;
            AnimeAccentColor = ScreenImpactTintFlash.DefaultAnimeAcidYellow;
            AnimeRimColorA = ScreenImpactTintFlash.DefaultAnimePinkMagenta;
            AnimeRimColorB = ScreenImpactTintFlash.DefaultAnimeCrimson;
            AnimeSphereRadius = 0.25f;
            AnimeSpikeIntensity = 0.65f;
            AnimeBlurStrength = 0f;
            SubjectSilhouetteOnly = false;
            SubjectRenderers = null;
            TargetRenderers = null;
            TargetUV = new Vector2(0.5f, 0.5f);
            AttackerUV = new Vector2(0.5f, 0.5f);
            ProceduralSeed = 0f;
            ProceduralIntensity = 1f;
            TargetScreenRadius = 0.14f;
            ProceduralStyleIndex = 0;
            ProceduralTargetEmphasis = 1f;
            ProceduralDistortionStrength = 0.018f;
            ProceduralVariationAmount = 0.75f;
            ContactToTargetDist = 0.10f;
            ProceduralSpatialMetrics = new Vector4(0f, 0f, 0f, 0.5f);
            ProceduralSpatialOpenSpace = new Vector4(0f, 0f, 0.5f, 0.5f);
            VefectsParamsA = new Vector4(
                ScreenImpactTintFlash.DefaultVefectsWarpStrength,
                ScreenImpactTintFlash.DefaultVefectsRingAmplitude,
                ScreenImpactTintFlash.DefaultVefectsRingSpikes,
                ScreenImpactTintFlash.DefaultVefectsZapIntensity);
            VefectsParamsB = new Vector4(
                ScreenImpactTintFlash.DefaultVefectsChromaSplit,
                ScreenImpactTintFlash.DefaultVefectsDomeGlowIntensity,
                ScreenImpactTintFlash.DefaultVefectsWorldContrast,
                0f);
            VefectsZapColor = ScreenImpactTintFlash.DefaultVefectsZapCrimson;
        }
    }
}
