using PixelPass;
using UnityEngine;
using EtherealStar.CameraRig;
using EtherealStar.Diagnostics;

namespace EtherealStar.ScreenImpact
{
    /// <summary>
    /// Spatial composition metrics computed from actual 3D orthographic depth, character placement,
    /// punch direction, and available viewport space around the collision.
    /// </summary>
    public struct ScreenImpactSpatialComposition
    {
        /// <summary>Orthographic camera-axis depth order: +1 = target deeper than attacker, -1 = target closer, 0 = lateral.</summary>
        public float DepthOrder;
        /// <summary>+1 = ample screen room downrange past target, -1 = target cramped near screen edge (more room behind attacker).</summary>
        public float FwdVsRearBalance;
        /// <summary>+1 = more open viewport space on +perp flank, -1 = more open viewport space on -perp flank.</summary>
        public float LateralSpaceBias;
        /// <summary>Normalized screen separation between attacker and target (0 = overlapping, 1 = clearly separated).</summary>
        public float ActorSeparationNorm;
        /// <summary>Aspect-corrected direction pointing into the largest open expanse of the viewport.</summary>
        public Vector2 OpenSpaceDir;
        /// <summary>Normalized viewport distance available along +screenDir from contactUV to screen edge.</summary>
        public float FwdRoom;
        /// <summary>Normalized viewport distance available along -screenDir from contactUV to screen edge.</summary>
        public float RearRoom;
    }

    /// <summary>
    /// Plays sequential impact steps from a preset (tint and/or Vefects grade + distort + LUT Core).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(200)]
    [AddComponentMenu("Ethereal Star/Screen Impact/Director")]
    public sealed class ScreenImpactDirector : MonoBehaviour
    {
        public static ScreenImpactDirector Active { get; private set; }

        [Tooltip("Used only as fallback when PixelPerfectGrid has no Target Camera.")]
        [SerializeField] private Camera impactCamera;

        private ScreenImpactRequest activeRequest;
        private float elapsed;
        private bool playing;
        private bool justStarted;
        private int activePriority = int.MinValue;
        private Vector2 frozenCenterUV;
        private Vector2 frozenScreenDir = Vector2.left;
        private Vector2 frozenTargetUV = new Vector2(0.5f, 0.5f);
        private Vector2 frozenAttackerUV = new Vector2(0.5f, 0.5f);
        private float frozenTargetScreenRadius = 0.14f;
        private float frozenContactToTargetDist = 0.10f;
        private ScreenImpactSpatialComposition frozenSpatial;
        private int resolvedProceduralStyle;
        private float activeDurationScale = 1f;
        private bool hasFrozenCenter;

        public bool IsPlaying => playing;
        public Vector2 FrozenCenterUV => frozenCenterUV;
        public Vector2 FrozenScreenDir => frozenScreenDir;
        public Vector2 FrozenTargetUV => frozenTargetUV;
        public Vector2 FrozenAttackerUV => frozenAttackerUV;
        public float FrozenTargetScreenRadius => frozenTargetScreenRadius;
        public ScreenImpactSpatialComposition FrozenSpatialComposition => frozenSpatial;
        public int ResolvedProceduralStyle => resolvedProceduralStyle;
        public float ActiveDurationScale => activeDurationScale;
        public float EffectiveTotalDuration => activeRequest.TotalDuration * activeDurationScale;

        private void OnEnable()
        {
            Active = this;
            if (impactCamera == null)
                impactCamera = Camera.main;
        }

        private void OnDisable()
        {
            if (Active == this)
                Active = null;

            playing = false;
            justStarted = false;
            hasFrozenCenter = false;
            ScreenImpactFrameState.Clear();
        }

        private void LateUpdate()
        {
            float dt = justStarted ? 0f : Mathf.Min(Time.deltaTime, 0.05f);
            justStarted = false;
            Step(dt);
        }

        /// <summary>
        /// Advances the active impact sequence by <paramref name="dt"/> seconds and publishes the
        /// resulting frame state. Callable directly from deterministic EditMode tests.
        /// </summary>
        public void Step(float dt)
        {
            if (!playing)
            {
                ScreenImpactFrameState.Clear();
                return;
            }

            elapsed += Mathf.Max(0f, dt);
            float totalDuration = activeRequest.TotalDuration * Mathf.Max(0.25f, activeDurationScale);
            if (elapsed >= totalDuration)
            {
                playing = false;
                justStarted = false;
                activePriority = int.MinValue;
                hasFrozenCenter = false;
                activeDurationScale = 1f;
                ScreenImpactFrameState.Clear();
                return;
            }

            float scaledElapsed = elapsed / Mathf.Max(0.25f, activeDurationScale);
            if (!TryEvaluateFlash(scaledElapsed, out ScreenImpactTintFlash flash, out float normalizedTime, out float envelope))
            {
                ScreenImpactFrameState.Clear();
                return;
            }

            bool isAnime = flash.animeStage != ScreenImpactAnimeStage.Off;
            bool grade = !isAnime && flash.screenDistort && envelope > 0.001f;

            // Vefects drives every grade channel from its own Custom Data curve. The fade
            // envelope stays on Screen Color strength only — folding it into the grade as well
            // was what flattened the reference shape into a linear ramp.
            float intensity = flash.EvaluateDistortIntensity(normalizedTime);
            float size = flash.EvaluateDistortSize(normalizedTime);
            float radius = flash.distortRadius > 0f ? flash.distortRadius : 4f;
            float amount = Mathf.Max(0f, flash.distortAmount);
            float boost = flash.EvaluateDistortBoost(normalizedTime);
            float contrast = flash.EvaluateDistortContrast(normalizedTime);
            float desaturate = flash.EvaluateDistortDesaturate(normalizedTime);
            bool warp = grade && intensity > 0.001f && amount > 0.001f;

            // Vefects Invert, expressed the way this system already models polarity: swap which
            // end of the palette is paper. Doing it here keeps the shader free of an Invert path.
            Color tint = flash.EvaluatePolarityFlip(normalizedTime)
                ? new Color(1f - flash.tint.r, 1f - flash.tint.g, 1f - flash.tint.b, flash.tint.a)
                : flash.tint;

            // Presets authored before the silhouette floor existed deserialize these to 0.
            float silhouetteThreshold = flash.silhouetteThreshold > 0f ? flash.silhouetteThreshold : 0.5f;
            float silhouetteEdge = flash.silhouetteEdge > 0f ? flash.silhouetteEdge : 2f;

            bool lutCore = !isAnime && flash.lutCore && envelope > 0.001f;
            float lutAmount = Mathf.Clamp01(flash.lutCoreAmount);
            float lutAmplitude = flash.lutCoreAmplitude > 0f ? flash.lutCoreAmplitude : 5f;
            float lutDistort = Mathf.Max(0f, flash.lutCoreDistortAmount);

            Vector2 center = hasFrozenCenter ? frozenCenterUV : ResolveImpactCenterUV();
            Vector2 animeDir = hasFrozenCenter ? frozenScreenDir : Vector2.left;

            bool isProcedural = flash.animeStage == ScreenImpactAnimeStage.ProceduralCollision;
            bool isVefectsOverview = flash.animeStage == ScreenImpactAnimeStage.VefectsOverview;
            Color animeInk = flash.animeInkColor.a > 0.001f
                ? flash.animeInkColor
                : (isVefectsOverview ? ScreenImpactTintFlash.DefaultVefectsInk
                    : (isProcedural ? ScreenImpactTintFlash.DefaultSignatureInk : ScreenImpactTintFlash.DefaultAnimeInk));
            Color animePaper = flash.animePaperColor.a > 0.001f
                ? flash.animePaperColor
                : (isVefectsOverview ? ScreenImpactTintFlash.DefaultVefectsPaper
                    : (isProcedural ? ScreenImpactTintFlash.DefaultSignaturePaper : ScreenImpactTintFlash.DefaultAnimePaper));
            Color animeAccent = flash.animeAccentColor.a > 0.001f
                ? flash.animeAccentColor
                : (isVefectsOverview ? ScreenImpactTintFlash.DefaultVefectsZapCrimson
                    : (isProcedural ? ScreenImpactTintFlash.DefaultSignatureEmber : ScreenImpactTintFlash.DefaultAnimeAcidYellow));
            Color animeRimA = flash.animeRimColorA.a > 0.001f
                ? flash.animeRimColorA
                : (isProcedural || isVefectsOverview ? ScreenImpactTintFlash.DefaultSignatureCyan : ScreenImpactTintFlash.DefaultAnimePinkMagenta);
            Color animeRimB = flash.animeRimColorB.a > 0.001f
                ? flash.animeRimColorB
                : (isProcedural || isVefectsOverview ? ScreenImpactTintFlash.DefaultSignatureGold : ScreenImpactTintFlash.DefaultAnimeCrimson);
            float animeSphereR = flash.animeSphereRadius > 0.01f
                ? flash.animeSphereRadius
                : (isProcedural || isVefectsOverview ? 0.42f : 0.25f);
            float targetEmphasis = flash.animeTargetEmphasis > 0.001f ? flash.animeTargetEmphasis : (isVefectsOverview ? 1.15f : 1f);
            float distortStrength = Mathf.Clamp(flash.animeDistortionStrength, 0f, 0.06f);
            float variationAmount = Mathf.Clamp01(flash.animeVariationAmount);
            int stepStyle = isProcedural && flash.animeProceduralStyle != ScreenImpactProceduralStyle.Auto
                ? (int)flash.animeProceduralStyle
                : resolvedProceduralStyle;
            float procIntensity = activeRequest.ImpactIntensity > 0.01f ? activeRequest.ImpactIntensity : 1f;
            if (isVefectsOverview)
                ScreenImpactTintFlash.SanitizeVefectsOverviewSettings(ref flash);

            float dirBlurCohesion = Mathf.Clamp(flash.animeDirectionalBlurCohesion, 0f, 1.5f);
            Vector4 vefectsA = isProcedural
                ? new Vector4(
                    Mathf.Clamp(flash.animeCharStreakWarp, 0f, 0.12f),
                    1.05f,
                    0.30f,
                    Mathf.Clamp(flash.animeCharStreakChroma, 0f, 1.2f))
                : new Vector4(
                    flash.vefectsWarpStrength,
                    flash.vefectsRingAmplitude,
                    flash.vefectsRingSpikes,
                    flash.vefectsZapIntensity);
            Vector4 vefectsB = isProcedural
                ? new Vector4(
                    Mathf.Clamp(flash.animeCharStreakAfterglow, 0f, 1.5f),
                    Mathf.Clamp01(flash.animeHybridSceneReadability),
                    dirBlurCohesion,
                    1f)
                : new Vector4(
                    flash.vefectsChromaSplit,
                    flash.vefectsDomeGlowIntensity,
                    flash.vefectsWorldContrast,
                    dirBlurCohesion);

            ScreenImpactFrameState.Publish(
                tint,
                flash.EvaluateTintStrength(normalizedTime),
                center,
                elapsed,
                grade,
                warp,
                intensity,
                size,
                radius,
                amount,
                boost,
                contrast,
                desaturate,
                grade && flash.silhouetteFloor,
                flash.silhouetteMode,
                silhouetteThreshold,
                silhouetteEdge,
                lutCore,
                flash.lutCoreMode,
                lutAmount * envelope,
                lutAmplitude,
                lutDistort,
                flash.EvaluateLutCorePan(normalizedTime),
                flash.EvaluateLutCoreSize(normalizedTime),
                flash.animeStage,
                normalizedTime,
                animeDir,
                animeInk,
                animePaper,
                animeAccent,
                animeRimA,
                animeRimB,
                animeSphereR,
                flash.animeSpikeIntensity,
                flash.animeBlurStrength,
                isAnime && flash.animeSubjectSilhouetteOnly,
                activeRequest.SubjectRenderers,
                activeRequest.TargetRenderers,
                frozenTargetUV,
                frozenAttackerUV,
                activeRequest.ProceduralSeed,
                procIntensity,
                frozenTargetScreenRadius,
                stepStyle,
                targetEmphasis,
                distortStrength,
                variationAmount,
                frozenContactToTargetDist,
                new Vector4(
                    frozenSpatial.DepthOrder,
                    frozenSpatial.FwdVsRearBalance,
                    frozenSpatial.LateralSpaceBias,
                    frozenSpatial.ActorSeparationNorm),
                new Vector4(
                    frozenSpatial.OpenSpaceDir.x,
                    frozenSpatial.OpenSpaceDir.y,
                    frozenSpatial.FwdRoom,
                    frozenSpatial.RearRoom),
                vefectsA,
                vefectsB,
                flash.vefectsZapColor);
        }

        public void Play(ScreenImpactPreset preset, Transform impactCenter = null)
        {
            Play(preset, impactCenter, Vector3.zero);
        }

        public void Play(
            ScreenImpactPreset preset,
            Transform impactCenter,
            Vector3 impactCenterLocalOffset)
        {
            if (preset == null)
                return;

            Play(preset.CreateRequest(impactCenter, impactCenterLocalOffset));
        }

        /// <summary>
        /// Fires a directional anime impact preset anchored at the exact world-space strike point,
        /// oriented along <paramref name="worldImpactDirection"/> in screen space, with an explicit
        /// subject-only renderer list for crisp black silhouette compositing.
        /// </summary>
        public void PlayDirectional(
            ScreenImpactPreset preset,
            Vector3 worldImpactPoint,
            Vector3 worldImpactDirection,
            Renderer[] subjectRenderers = null)
        {
            if (preset == null)
                return;

            Play(preset.CreateDirectionalRequest(worldImpactPoint, worldImpactDirection, subjectRenderers));
        }

        /// <summary>
        /// Fires a target-coupled procedural impact presentation driven by live collision geometry,
        /// impact direction, intensity, attacker silhouette, and impacted target silhouette.
        /// </summary>
        public void PlayCollision(
            ScreenImpactPreset preset,
            in ScreenImpactCollisionContext context)
        {
            if (preset == null)
                return;

            Play(preset.CreateCollisionRequest(in context));
        }

        public void Play(in ScreenImpactRequest request)
        {
            if (playing && request.Priority < activePriority)
                return;

            if (request.Flashes == null || request.Flashes.Length == 0)
                return;

            activeRequest = request;
            activePriority = activeRequest.Priority;
            elapsed = 0f;
            playing = true;
            justStarted = true;
            ResolveFrozenImpactProjection(
                out frozenCenterUV,
                out frozenScreenDir,
                out frozenTargetUV,
                out frozenAttackerUV,
                out frozenTargetScreenRadius,
                out frozenContactToTargetDist,
                out frozenSpatial);
            resolvedProceduralStyle = ResolveProceduralStyleIndex(in activeRequest, frozenScreenDir, in frozenSpatial);
            activeDurationScale = ComputeCollisionDurationScale(in activeRequest);
            hasFrozenCenter = true;
            ScreenImpactAnimeStage primaryStage = activeRequest.Flashes != null && activeRequest.Flashes.Length > 0
                ? activeRequest.Flashes[0].animeStage
                : ScreenImpactAnimeStage.Off;
            DevLog.Event(
                "ScreenImpact",
                "Director.Play",
                $"flashes={request.Flashes?.Length ?? 0} priority={activePriority} stage={primaryStage} style={resolvedProceduralStyle} " +
                $"intensity={request.ImpactIntensity:F2} durScale={activeDurationScale:F2} " +
                $"contactUV=({frozenCenterUV.x:F3},{frozenCenterUV.y:F3}) targetUV=({frozenTargetUV.x:F3},{frozenTargetUV.y:F3}) " +
                $"dir=({frozenScreenDir.x:F2},{frozenScreenDir.y:F2}) tgtR={frozenTargetScreenRadius:F3} " +
                $"depth={frozenSpatial.DepthOrder:F2} fwdBal={frozenSpatial.FwdVsRearBalance:F2} lat={frozenSpatial.LateralSpaceBias:F2} " +
                $"atk={request.SubjectRenderers?.Length ?? 0} tgt={request.TargetRenderers?.Length ?? 0}");
        }

        public void Stop()
        {
            if (playing)
                DevLog.Event("ScreenImpact", "Director.Stop");
            playing = false;
            justStarted = false;
            activePriority = int.MinValue;
            hasFrozenCenter = false;
            ScreenImpactFrameState.Clear();
        }

        /// <summary>
        /// Projects a world-space contact point and strike direction onto viewport UV and aspect-corrected
        /// normalized 2D screen direction for directional anime impact framing.
        /// </summary>
        public static bool ProjectWorldImpactToScreen(
            Camera cam,
            Vector3 worldPos,
            Vector3 worldDir,
            out Vector2 centerUV,
            out Vector2 screenDir)
        {
            centerUV = new Vector2(0.5f, 0.5f);
            screenDir = Vector2.left;
            if (cam == null)
                return false;

            Vector3 vp0 = cam.WorldToViewportPoint(worldPos);
            if (vp0.z < 0f)
                return false;

            centerUV = new Vector2(Mathf.Clamp01(vp0.x), Mathf.Clamp01(vp0.y));
            float aspect = cam.pixelHeight > 0 ? (float)cam.pixelWidth / cam.pixelHeight : Mathf.Max(0.1f, cam.aspect);

            Vector3 dirN = worldDir.sqrMagnitude > 1e-4f ? worldDir.normalized : Vector3.forward;
            Vector3 vp1 = cam.WorldToViewportPoint(worldPos + dirN);
            Vector2 delta = new Vector2((vp1.x - vp0.x) * aspect, vp1.y - vp0.y);
            if (delta.sqrMagnitude > 1e-6f)
            {
                screenDir = delta.normalized;
            }
            return true;
        }

        /// <summary>
        /// Selects a deterministic procedural composition signature (0..3) from collision seed,
        /// intensity, target scale, and screen-space strike angle when style is set to Auto.
        /// </summary>
        public static int SelectProceduralStyle(
            float seed,
            float intensity,
            float targetWorldRadius,
            Vector2 screenDir,
            int styleOverride = -1)
        {
            if (styleOverride >= 0 && styleOverride <= 3)
                return styleOverride;

            float angleHash = Mathf.Repeat(Mathf.Atan2(screenDir.y, screenDir.x) * 0.47746f + 4f, 1f);
            float mix = Mathf.Repeat(Mathf.Abs(seed) * 0.75487766f + angleHash * 0.56984029f, 1f);

            // Heavy / boss impacts weight strongly toward OverdriveShatter (3) and ShearRift (0) while still varying!
            if (intensity >= 1.18f || targetWorldRadius >= 1.75f)
            {
                if (mix < 0.44f) return (int)ScreenImpactProceduralStyle.OverdriveShatter;
                if (mix < 0.72f) return (int)ScreenImpactProceduralStyle.ShearRift;
                if (mix < 0.88f) return (int)ScreenImpactProceduralStyle.CrossSlam;
                return (int)ScreenImpactProceduralStyle.ConcussionEclipse;
            }

            if (mix < 0.28f) return (int)ScreenImpactProceduralStyle.ShearRift;
            if (mix < 0.55f) return (int)ScreenImpactProceduralStyle.ConcussionEclipse;
            if (mix < 0.80f) return (int)ScreenImpactProceduralStyle.CrossSlam;
            return (int)ScreenImpactProceduralStyle.OverdriveShatter;
        }

        /// <summary>
        /// Projects full 3D collision geometry (contact surface, target center, attacker center,
        /// target screen radius, and aspect-corrected collision direction) onto viewport space.
        /// </summary>
        public static bool ProjectCollisionToScreen(
            Camera cam,
            Vector3 contactWorld,
            Vector3 worldDir,
            Vector3 attackerWorld,
            Vector3 targetWorld,
            float targetWorldRadius,
            out Vector2 contactUV,
            out Vector2 screenDir,
            out Vector2 targetUV,
            out Vector2 attackerUV,
            out float targetScreenRadius,
            out float contactToTargetDist)
        {
            contactUV = new Vector2(0.5f, 0.5f);
            screenDir = Vector2.right;
            targetUV = new Vector2(0.56f, 0.5f);
            attackerUV = new Vector2(0.44f, 0.5f);
            targetScreenRadius = 0.14f;
            contactToTargetDist = 0.10f;

            if (cam == null)
                return false;

            Vector3 vpContact = cam.WorldToViewportPoint(contactWorld);
            if (vpContact.z < 0f)
                return false;

            float aspect = cam.pixelHeight > 0 ? (float)cam.pixelWidth / cam.pixelHeight : Mathf.Max(0.1f, cam.aspect);
            contactUV = new Vector2(Mathf.Clamp01(vpContact.x), Mathf.Clamp01(vpContact.y));

            Vector3 vpTarget = cam.WorldToViewportPoint(targetWorld);
            targetUV = vpTarget.z >= 0f
                ? new Vector2(Mathf.Clamp01(vpTarget.x), Mathf.Clamp01(vpTarget.y))
                : contactUV;

            Vector3 vpAttacker = cam.WorldToViewportPoint(attackerWorld);
            attackerUV = vpAttacker.z >= 0f
                ? new Vector2(Mathf.Clamp01(vpAttacker.x), Mathf.Clamp01(vpAttacker.y))
                : contactUV;

            Vector2 cToT = new Vector2((targetUV.x - contactUV.x) * aspect, targetUV.y - contactUV.y);
            contactToTargetDist = cToT.magnitude;

            Vector3 dirN = worldDir.sqrMagnitude > 1e-4f ? worldDir.normalized : Vector3.forward;
            Vector3 vpDir = cam.WorldToViewportPoint(contactWorld + dirN);
            Vector2 deltaDir = new Vector2((vpDir.x - vpContact.x) * aspect, vpDir.y - vpContact.y);
            if (deltaDir.sqrMagnitude > 1e-4f)
            {
                screenDir = deltaDir.normalized;
            }
            else if (cToT.sqrMagnitude > 1e-5f)
            {
                screenDir = cToT.normalized;
            }
            else
            {
                Vector2 aToT = new Vector2((targetUV.x - attackerUV.x) * aspect, targetUV.y - attackerUV.y);
                screenDir = aToT.sqrMagnitude > 1e-5f ? aToT.normalized : Vector2.right;
            }

            float worldR = Mathf.Max(0.25f, targetWorldRadius);
            Vector3 vpEdge = cam.WorldToViewportPoint(targetWorld + cam.transform.right * worldR);
            Vector2 radDelta = new Vector2((vpEdge.x - vpTarget.x) * aspect, vpEdge.y - vpTarget.y);
            targetScreenRadius = Mathf.Clamp(radDelta.magnitude, 0.055f, 0.44f);
            return true;
        }

        /// <summary>
        /// Computes spatially adaptive composition parameters from true 3D orthographic view-axis depth,
        /// character placement, punch screen direction, and available viewport clearance around the collision.
        /// Never treats 2D screen-space Y as physical depth.
        /// </summary>
        public static ScreenImpactSpatialComposition ComputeSpatialComposition(
            Camera cam,
            Vector3 contactWorld,
            Vector3 attackerWorld,
            Vector3 targetWorld,
            float targetWorldRadius,
            Vector2 contactUV,
            Vector2 attackerUV,
            Vector2 targetUV,
            Vector2 screenDir)
        {
            Vector2 dir = screenDir.sqrMagnitude > 1e-4f ? screenDir.normalized : Vector2.right;
            Vector2 perp = new Vector2(-dir.y, dir.x);
            float aspect = cam != null
                ? (cam.pixelHeight > 0 ? (float)cam.pixelWidth / cam.pixelHeight : Mathf.Max(0.1f, cam.aspect))
                : (16f / 9f);

            // True physical depth along the camera view axis (works accurately for orthographic cameras!)
            float depthOrder = 0f;
            if (cam != null)
            {
                Vector3 camPos = cam.transform.position;
                Vector3 camFwd = cam.transform.forward;
                float atkDepth = Vector3.Dot(attackerWorld - camPos, camFwd);
                float tgtDepth = Vector3.Dot(targetWorld - camPos, camFwd);
                float normScale = Mathf.Max(0.85f, Mathf.Max(0.25f, targetWorldRadius) + 1.35f);
                depthOrder = Mathf.Clamp((tgtDepth - atkDepth) / normScale, -1f, 1f);
            }

            // Measure available viewport room from contactUV to screen edges [0.04..0.96] in aspect-corrected space
            float fwdRoom = ComputeRayDistanceToViewportBorder(contactUV, dir, aspect);
            float rearRoom = ComputeRayDistanceToViewportBorder(contactUV, -dir, aspect);
            float sidePosRoom = ComputeRayDistanceToViewportBorder(contactUV, perp, aspect);
            float sideNegRoom = ComputeRayDistanceToViewportBorder(contactUV, -perp, aspect);

            float fwdVsRearBalance = Mathf.Clamp((fwdRoom - rearRoom) / Mathf.Max(0.15f, fwdRoom + rearRoom), -1f, 1f);
            float lateralSpaceBias = Mathf.Clamp((sidePosRoom - sideNegRoom) / Mathf.Max(0.15f, sidePosRoom + sideNegRoom), -1f, 1f);

            // Direction pointing into the largest open expanse of the viewport away from cramped edges
            Vector2 pairCenterUV = (attackerUV + targetUV) * 0.5f;
            Vector2 toCenter = new Vector2((0.5f - pairCenterUV.x) * aspect, 0.5f - pairCenterUV.y);
            Vector2 spaceHint = dir * (fwdVsRearBalance * 0.65f) + perp * (lateralSpaceBias * 0.65f) + toCenter * 1.15f;
            Vector2 openSpaceDir = spaceHint.sqrMagnitude > 1e-4f ? spaceHint.normalized : dir;

            Vector2 aToT = new Vector2((targetUV.x - attackerUV.x) * aspect, targetUV.y - attackerUV.y);
            float actorSepNorm = Mathf.Clamp01(aToT.magnitude / 0.36f);

            return new ScreenImpactSpatialComposition
            {
                DepthOrder = depthOrder,
                FwdVsRearBalance = fwdVsRearBalance,
                LateralSpaceBias = lateralSpaceBias,
                ActorSeparationNorm = actorSepNorm,
                OpenSpaceDir = openSpaceDir,
                FwdRoom = fwdRoom,
                RearRoom = rearRoom,
            };
        }

        private static float ComputeRayDistanceToViewportBorder(Vector2 originUV, Vector2 aspectDir, float aspect)
        {
            float safeAspect = Mathf.Max(0.1f, aspect);
            Vector2 uvStep = new Vector2(aspectDir.x / safeAspect, aspectDir.y);
            float bestT = 2.0f;

            if (Mathf.Abs(uvStep.x) > 1e-5f)
            {
                float borderX = uvStep.x > 0f ? 0.96f : 0.04f;
                float tx = (borderX - originUV.x) / uvStep.x;
                if (tx >= 0f) bestT = Mathf.Min(bestT, tx);
            }
            if (Mathf.Abs(uvStep.y) > 1e-5f)
            {
                float borderY = uvStep.y > 0f ? 0.96f : 0.04f;
                float ty = (borderY - originUV.y) / uvStep.y;
                if (ty >= 0f) bestT = Mathf.Min(bestT, ty);
            }

            return Mathf.Clamp(bestT, 0.05f, 1.85f);
        }

        private static int ResolveProceduralStyleIndex(
            in ScreenImpactRequest req,
            Vector2 screenDir,
            in ScreenImpactSpatialComposition spatial)
        {
            if (req.ProceduralStyleOverride >= 0 && req.ProceduralStyleOverride <= 3)
                return req.ProceduralStyleOverride;

            if (req.Flashes != null && req.Flashes.Length > 0 &&
                req.Flashes[0].animeStage == ScreenImpactAnimeStage.ProceduralCollision &&
                req.Flashes[0].animeProceduralStyle != ScreenImpactProceduralStyle.Auto)
            {
                return (int)req.Flashes[0].animeProceduralStyle;
            }

            // Factor spatial screen placement and true depth orientation into deterministic seed variation
            float spatialSalt = spatial.FwdVsRearBalance * 1.73f + spatial.LateralSpaceBias * 1.19f + spatial.DepthOrder * 0.89f;
            return SelectProceduralStyle(
                req.ProceduralSeed + spatialSalt,
                req.ImpactIntensity > 0.01f ? req.ImpactIntensity : 1f,
                req.TargetWorldRadius > 0.01f ? req.TargetWorldRadius : 0.85f,
                screenDir);
        }

        private static float ComputeCollisionDurationScale(in ScreenImpactRequest req)
        {
            if (!req.HasCollisionContext || req.Flashes == null || req.Flashes.Length == 0)
                return 1f;

            ScreenImpactAnimeStage stage = req.Flashes[0].animeStage;
            if (stage == ScreenImpactAnimeStage.VefectsOverview)
            {
                float vIntensity = Mathf.Clamp(req.ImpactIntensity > 0.01f ? req.ImpactIntensity : 1f, 0.55f, 1.55f);
                return Mathf.Clamp(Mathf.Lerp(0.94f, 1.08f, Mathf.InverseLerp(0.65f, 1.40f, vIntensity)), 0.90f, 1.12f);
            }

            if (stage != ScreenImpactAnimeStage.ProceduralCollision)
                return 1f;

            float intensity = Mathf.Clamp(req.ImpactIntensity > 0.01f ? req.ImpactIntensity : 1f, 0.55f, 1.55f);
            float variation = Mathf.Clamp01(req.Flashes[0].animeVariationAmount);
            float jitter = (Mathf.Repeat(Mathf.Abs(req.ProceduralSeed) * 1.6180339f, 1f) - 0.5f) * 0.09f * variation;
            float intensityScale = Mathf.Lerp(0.91f, 1.13f, Mathf.InverseLerp(0.65f, 1.40f, intensity));
            return Mathf.Clamp(intensityScale + jitter, 0.85f, 1.20f);
        }

        private void ResolveFrozenImpactProjection(
            out Vector2 centerUV,
            out Vector2 screenDir,
            out Vector2 targetUV,
            out Vector2 attackerUV,
            out float targetScreenRadius,
            out float contactToTargetDist,
            out ScreenImpactSpatialComposition spatial)
        {
            Camera cam = ResolveImpactCamera();
            centerUV = new Vector2(0.5f, 0.5f);
            screenDir = Vector2.left;
            targetUV = centerUV;
            attackerUV = centerUV;
            targetScreenRadius = 0.14f;
            contactToTargetDist = 0.10f;
            spatial = new ScreenImpactSpatialComposition
            {
                ActorSeparationNorm = 0.5f,
                OpenSpaceDir = Vector2.left,
                FwdRoom = 0.55f,
                RearRoom = 0.55f,
            };

            if (activeRequest.HasCollisionContext)
            {
                if (ProjectCollisionToScreen(
                    cam,
                    activeRequest.WorldImpactPoint,
                    activeRequest.WorldImpactDirection,
                    activeRequest.AttackerWorldPos,
                    activeRequest.TargetWorldPos,
                    activeRequest.TargetWorldRadius,
                    out centerUV,
                    out screenDir,
                    out targetUV,
                    out attackerUV,
                    out targetScreenRadius,
                    out contactToTargetDist))
                {
                    centerUV = ApplyGridSubPixelOffset(centerUV);
                    targetUV = ApplyGridSubPixelOffset(targetUV);
                    attackerUV = ApplyGridSubPixelOffset(attackerUV);
                    spatial = ComputeSpatialComposition(
                        cam,
                        activeRequest.WorldImpactPoint,
                        activeRequest.AttackerWorldPos,
                        activeRequest.TargetWorldPos,
                        activeRequest.TargetWorldRadius,
                        centerUV,
                        attackerUV,
                        targetUV,
                        screenDir);
                }
                return;
            }

            if (activeRequest.UseWorldImpactPoint)
            {
                if (ProjectWorldImpactToScreen(cam, activeRequest.WorldImpactPoint, activeRequest.WorldImpactDirection, out centerUV, out screenDir))
                {
                    centerUV = ApplyGridSubPixelOffset(centerUV);
                    targetUV = centerUV;
                    attackerUV = centerUV;
                }
                return;
            }

            centerUV = ResolveImpactCenterUV();
            targetUV = centerUV;
            attackerUV = centerUV;
            if (cam != null && activeRequest.ImpactCenter != null && activeRequest.WorldImpactDirection.sqrMagnitude > 1e-4f)
            {
                Vector3 worldOrigin = activeRequest.ImpactCenter.TransformPoint(activeRequest.ImpactCenterLocalOffset);
                ProjectWorldImpactToScreen(cam, worldOrigin, activeRequest.WorldImpactDirection, out _, out screenDir);
            }
        }

        private Vector2 ResolveImpactCenterUV()
        {
            Camera cam = ResolveImpactCamera();
            if (cam == null)
                return new Vector2(0.5f, 0.5f);

            Vector3 worldCenter;
            if (activeRequest.UseWorldImpactPoint)
            {
                worldCenter = activeRequest.WorldImpactPoint;
            }
            else if (activeRequest.ImpactCenter != null)
            {
                Transform center = activeRequest.ImpactCenter;
                worldCenter = center.TransformPoint(activeRequest.ImpactCenterLocalOffset);
            }
            else
            {
                return new Vector2(0.5f, 0.5f);
            }

            Vector3 viewport = cam.WorldToViewportPoint(worldCenter);
            if (viewport.z < 0f)
                return new Vector2(0.5f, 0.5f);

            return ApplyGridSubPixelOffset(new Vector2(viewport.x, viewport.y));
        }

        private static Vector2 ApplyGridSubPixelOffset(Vector2 uv)
        {
            PixelPerfectGrid grid = PixelPerfectGrid.Active;
            if (grid != null && grid.isActiveAndEnabled && grid.GridWidth > 0 && grid.GridHeight > 0)
            {
                Vector2 subPx = grid.SubPixelOffset;
                uv.x -= subPx.x / grid.GridWidth;
                uv.y -= subPx.y / grid.GridHeight;
            }

            return new Vector2(Mathf.Clamp01(uv.x), Mathf.Clamp01(uv.y));
        }

        private Camera ResolveImpactCamera()
        {
            PixelPerfectGrid grid = PixelPerfectGrid.Active;
            if (grid != null && grid.isActiveAndEnabled && grid.TargetCamera != null)
                return grid.TargetCamera;

            if (GameCameraController.Active != null && GameCameraController.Active.DrivenCamera != null)
                return GameCameraController.Active.DrivenCamera;

            if (impactCamera != null && impactCamera.isActiveAndEnabled)
                return impactCamera;

            return Camera.main;
        }

        private bool TryEvaluateFlash(
            float time,
            out ScreenImpactTintFlash flash,
            out float normalizedTime,
            out float envelope)
        {
            ScreenImpactTintFlash[] flashes = activeRequest.Flashes;
            float cursor = 0f;

            for (int i = 0; i < flashes.Length; i++)
            {
                float stepDuration = Mathf.Max(0.01f, flashes[i].duration);
                float stepEnd = cursor + stepDuration;
                if (time < stepEnd || i == flashes.Length - 1)
                {
                    flash = flashes[i];
                    float localTime = Mathf.Clamp(time - cursor, 0f, stepDuration);
                    normalizedTime = localTime / stepDuration;
                    envelope = flash.EvaluateEnvelope(normalizedTime);
                    return true;
                }

                cursor = stepEnd;
            }

            flash = default;
            normalizedTime = 0f;
            envelope = 0f;
            return false;
        }
    }
}
