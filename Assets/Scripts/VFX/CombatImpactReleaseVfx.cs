using UnityEngine;
using UnityEngine.Rendering;
using EtherealStar.ScreenImpact;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Decoupled zero-GC pooled world-space impact burst VFX:
    ///   1. Compact Contact-Centered Radial Smoke (<c>Stylized/Impact Smoke Burst</c>, Queue Transparent+11):
    ///      2 compact open-center contact collars + 6 delicate directional smoke wisps right at contact.
    ///   2. Compact 3D Calligraphic Radial Smoke Wave + Directional Impact Connecting Line
    ///      (<c>Stylized/Impact Ring</c>, Queue Transparent+10):
    ///      - 2 restrained 3D curved shockwave shells (<c>Mode 2</c>) oriented strictly to the world-space
    ///        impact contact plane (compact outer brush-swirl wave + tighter inner contact smoke collar),
    ///      - 1 sleek luminous directional connecting line (<c>Mode 3</c>) visually linking the confirmed
    ///        hit contact point straight to the knocked-back target's live travel trajectory.
    ///   3. Sweep-Return Contact / Exit Shock Ring &amp; optional fallback pressure ribbons.
    /// </summary>
    public sealed class CombatImpactReleaseVfx
    {
        private const int RibbonSegments = 36;
        private const int RibbonVertCount = (RibbonSegments + 1) * 2;
        private const int RibbonPoolCount = 4;
        private const int RingPoolCount = 2;
        private const int SmokeCollarPoolCount = 2;
        private const int SmokeWispPoolCount = 6;
        private const int SmokePoolCount = SmokeCollarPoolCount + SmokeWispPoolCount;
        private const int RadialWavePoolCount = 2;

        private static readonly int TintColorId = Shader.PropertyToID("_TintColor");
        private static readonly int HeadId = Shader.PropertyToID("_Head");
        private static readonly int TailId = Shader.PropertyToID("_Tail");
        private static readonly int WidthId = Shader.PropertyToID("_Width");
        private static readonly int DriftId = Shader.PropertyToID("_Drift");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");

        private static readonly int HiColorId = Shader.PropertyToID("_HiColor");
        private static readonly int LoColorId = Shader.PropertyToID("_LoColor");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
        private static readonly int ProgressId = Shader.PropertyToID("_Progress");
        private static readonly int ThicknessId = Shader.PropertyToID("_Thickness");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");
        private static readonly int ModeId = Shader.PropertyToID("_Mode");
        private static readonly int AspectStretchId = Shader.PropertyToID("_AspectStretch");

        // 2D-Strip-to-3D Stylized/Radial Smoke Ring MPB property IDs (replaces legacy Mode 2 procedural shell)
        private static readonly int UseMpbOverrideId = Shader.PropertyToID("_UseMpbOverride");
        private static readonly int PreviewErosionId = Shader.PropertyToID("_PreviewErosion");
        private static readonly int PreviewCurlId = Shader.PropertyToID("_PreviewCurl");
        private static readonly int PreviewWobbleId = Shader.PropertyToID("_PreviewWobble");
        private static readonly int PreviewPhaseId = Shader.PropertyToID("_PreviewPhase");
        private static readonly int AlphaMulId = Shader.PropertyToID("_AlphaMul");

        public struct RadialWaveSettings
        {
            public float Duration;
            public float StartRadius;
            public float EndRadius;
            public float Thickness;
            public float Opacity;
            public float DelaySec;
            public bool EnableConnectingLine;
            public float ConnectingLineWidth;
            public float ConnectingLineOpacity;

            public static RadialWaveSettings Default => new()
            {
                Duration = 0.58f,
                StartRadius = 0.42f,
                EndRadius = 2.45f,
                Thickness = 0.115f,
                Opacity = 0.96f,
                DelaySec = 0.085f,
                EnableConnectingLine = true,
                ConnectingLineWidth = 0.34f,
                ConnectingLineOpacity = 0.94f,
            };
        }

        private sealed class CircularRadialWave
        {
            public bool Alive;
            public bool IsHarmonicEcho;
            public float Age;
            public float Delay;
            public float Life;
            public float StartDiameter;
            public float EndDiameter;
            public float StartAxialDepth;
            public float EndAxialDepth;
            public float ForwardOffset0;
            public float ForwardOffset1;
            public float SpinSpeedDeg;
            public float Thickness;
            public float BaseAlpha;
            public float Seed;
            public float RollDeg;
            public Vector3 Origin;
            public Vector3 PunchDir;
            public Vector3 WorldNormal;
            public Quaternion BaseRotation;
            public Quaternion LastWorldRotation;
            public Color HiColor;
            public Color LoColor;
            public Color RimColor;
            public float LastProgress;
            public float LastDiameter;
            public MaterialPropertyBlock Mpb;
        }

        private sealed class ImpactConnectingLine
        {
            public bool Alive;
            public float Age;
            public float Delay;
            public float Life;
            public float Width;
            public float BaseAlpha;
            public float Seed;
            public float FallbackLength;
            public Vector3 StartPos;
            public Vector3 PunchDir;
            public Transform TrackedTarget;
            public Vector3 TrackedTargetCenterOffset;
            public Vector3 LastEndPos;
            public float LastLength;
            public Color CoreColor;
            public Color AuraColor;
            public Mesh Mesh;
            public Vector3[] Verts;
            public Vector3[] Norms;
            public MaterialPropertyBlock Mpb;
        }

        private sealed class PressureRibbon
        {
            public bool Alive;
            public float Age;
            public float Life;
            public float Delay;
            public float WidthPx;
            public float BaseOpacity;
            public Color Tint;
            public Vector3 DriftVel;
            public Mesh Mesh;
            public Vector3[] Verts;
            public Vector3[] Nexts;
            public MaterialPropertyBlock Mpb;
        }

        private sealed class PressureRing
        {
            public bool Alive;
            public float Age;
            public float Life;
            public float Delay;
            public float Size0;
            public float Size1;
            public float BaseAlpha;
            public float Seed;
            public Color HiColor;
            public Color LoColor;
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 ForwardDrift;
            public MaterialPropertyBlock Mpb;
        }

        private sealed class SmokeBurstSlot
        {
            public bool Alive;
            public bool IsCollar;
            public float Age;
            public float Life;
            public float Delay;
            public float Size0;
            public float Size1;
            public float BaseAlpha;
            public float Seed;
            public float AspectStretch;
            public float RollDeg;
            public Vector3 Origin;
            public Vector3 Direction;
            public float TravelDistance;
            public Quaternion BaseRotation;
            public Color HiColor;
            public Color LoColor;
            public Color RimColor;
            public MaterialPropertyBlock Mpb;
        }

        private readonly PressureRibbon[] ribbons = new PressureRibbon[RibbonPoolCount];
        private readonly PressureRing[] rings = new PressureRing[RingPoolCount];
        private readonly CircularRadialWave[] radialWaves = new CircularRadialWave[RadialWavePoolCount];
        private readonly SmokeBurstSlot[] smokeSlots = new SmokeBurstSlot[SmokePoolCount];
        private readonly ImpactConnectingLine connectingLine;
        private Mesh unitQuad;
        private Mesh radialWaveMesh3D;
        private Material ribbonMaterial;
        private Material ringMaterial;
        private Material smokeMaterial;
        private Material radialWaveInnerMaterial;
        private Material radialWaveOuterMaterial;
        private Material ownedRadialWaveFallbackMaterial;
        private bool disposed;
        private int triggerSeed;
        private int smokeTriggerSeed;
        private int radialWaveSeed;
        private Vector3 lastRadialWaveOrigin;

        public int ActiveRadialWaveCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < radialWaves.Length; i++)
                {
                    if (radialWaves[i] != null && radialWaves[i].Alive) count++;
                }
                return count;
            }
        }

        public bool HasActiveRadialWave => ActiveRadialWaveCount > 0;
        public bool IsRadialWaveExpanding =>
            radialWaves[0] != null && radialWaves[0].Alive && radialWaves[0].Age >= radialWaves[0].Delay;
        public bool HasActiveConnectingLine => connectingLine != null && connectingLine.Alive;
        public Vector3 ConnectingLineStart => connectingLine != null ? connectingLine.StartPos : Vector3.zero;
        public Vector3 ConnectingLineEnd => connectingLine != null ? connectingLine.LastEndPos : Vector3.zero;
        public float ConnectingLineLength => connectingLine != null && connectingLine.Alive ? connectingLine.LastLength : 0f;
        public Vector3 LastRadialWaveOrigin => lastRadialWaveOrigin;
        public Vector3 PrimaryRadialWaveWorldNormal => radialWaves[0] != null ? radialWaves[0].WorldNormal : Vector3.forward;
        public Quaternion PrimaryRadialWaveWorldRotation => radialWaves[0] != null ? radialWaves[0].LastWorldRotation : Quaternion.identity;
        public bool Has3DRadialWaveMesh => radialWaveMesh3D != null && radialWaveMesh3D.bounds.size.z > 0.5f;
        public float RadialWaveMeshLocalDepth => radialWaveMesh3D != null ? radialWaveMesh3D.bounds.size.z : 0f;
        public bool UsesStylizedRadialWindWaveShader
        {
            get
            {
                Material m = radialWaveOuterMaterial != null ? radialWaveOuterMaterial
                    : (radialWaveInnerMaterial != null ? radialWaveInnerMaterial : ownedRadialWaveFallbackMaterial);
                return m != null && m.shader != null && m.shader.name == "Stylized/Radial Smoke Ring";
            }
        }
        public float PrimaryRadialWaveProgress => radialWaves[0] != null && radialWaves[0].Alive ? radialWaves[0].LastProgress : 0f;
        public float PrimaryRadialWaveRadius => radialWaves[0] != null && radialWaves[0].Alive ? radialWaves[0].LastDiameter * 0.5f : 0f;
        public float PrimaryRadialWaveDuration => radialWaves[0] != null ? radialWaves[0].Life : 0f;

        public int ActiveRibbonCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < ribbons.Length; i++)
                {
                    if (ribbons[i] != null && ribbons[i].Alive) count++;
                }
                return count;
            }
        }

        public int ActiveRingCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < rings.Length; i++)
                {
                    if (rings[i] != null && rings[i].Alive) count++;
                }
                return count;
            }
        }

        public int ActiveSmokeCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < smokeSlots.Length; i++)
                {
                    if (smokeSlots[i] != null && smokeSlots[i].Alive) count++;
                }
                return count;
            }
        }

        public int EstimatedDrawCalls =>
            ActiveSmokeCount + ActiveRingCount + ActiveRadialWaveCount + (HasActiveConnectingLine ? 1 : 0) + ActiveRibbonCount;

        public bool HasActiveSmoke => ActiveSmokeCount > 0;
        public bool HasActiveReleaseWave => ActiveRibbonCount > 0 || ActiveRingCount > 0;
        public bool HasActiveEffects => HasActiveReleaseWave || HasActiveSmoke || HasActiveRadialWave || HasActiveConnectingLine;

        public CombatImpactReleaseVfx()
        {
            for (int i = 0; i < RibbonPoolCount; i++)
            {
                ribbons[i] = CreateRibbonSlot(i);
            }
            for (int i = 0; i < RingPoolCount; i++)
            {
                rings[i] = new PressureRing { Mpb = new MaterialPropertyBlock() };
            }
            for (int i = 0; i < RadialWavePoolCount; i++)
            {
                radialWaves[i] = new CircularRadialWave { Mpb = new MaterialPropertyBlock() };
            }
            for (int i = 0; i < SmokePoolCount; i++)
            {
                smokeSlots[i] = new SmokeBurstSlot { Mpb = new MaterialPropertyBlock() };
            }
            connectingLine = CreateConnectingLineSlot();
            unitQuad = BuildUnitQuad();
            radialWaveMesh3D = RadialStripRingMeshBuilder.BuildVerticalFlaredRingMesh(meshName: "CombatImpactRadialWindWave3D");
            EnsureMaterials();
        }

        /// <summary>
        /// Binds the authored bright-white 2D-Strip-to-3D Anime Radial Wind Wave materials
        /// (<c>M_RadialWindWave_InnerFast.mat</c> &amp; <c>M_RadialWindWave_OuterHeavy.mat</c>) used for
        /// confirmed punch radial shockwaves.
        /// </summary>
        public void ConfigureRadialWaveMaterials(Material innerFastMat, Material outerHeavyMat)
        {
            if (innerFastMat != null) radialWaveInnerMaterial = innerFastMat;
            if (outerHeavyMat != null) radialWaveOuterMaterial = outerHeavyMat;
        }

        /// <summary>
        /// Computes the fixed world-space plane normal for the impact radial wave strictly from the
        /// confirmed punch direction and contact surface normal (completely camera-independent).
        /// </summary>
        public static Vector3 ComputeImpactWavePlaneNormal(Vector3 punchDir, Vector3 surfaceNormal)
        {
            Vector3 fwd = punchDir.sqrMagnitude > 1e-4f ? punchDir.normalized : Vector3.forward;
            if (surfaceNormal.sqrMagnitude > 1e-4f)
            {
                Vector3 n = surfaceNormal.normalized;
                if (Vector3.Dot(n, fwd) < 0f)
                {
                    n = -n;
                }
                if (Vector3.Dot(n, fwd) > 0.35f)
                {
                    Vector3 blended = Vector3.Slerp(fwd, n, 0.55f);
                    if (blended.sqrMagnitude > 1e-4f)
                    {
                        return blended.normalized;
                    }
                }
            }
            return fwd;
        }

        /// <summary>
        /// Spawns the compact, restrained 3D calligraphic radial smoke wave (outer sweeping smoke arc +
        /// compact counter-swirling inner contact collar) strictly oriented to the world-space impact
        /// contact plane, paired with a sleek luminous connecting line linking the confirmed hit contact
        /// straight to the target's live knockback travel trajectory.
        /// </summary>
        public void TriggerCircularRadialWave(
            Vector3 contactWorldPos,
            Vector3 punchDir,
            float targetWorldRadius,
            float intensity,
            float seed,
            Color paperColor,
            Color rimColor,
            in RadialWaveSettings settings,
            Vector3 surfaceNormal = default,
            Transform trackedTarget = null,
            Vector3 targetCenterWorld = default)
        {
            if (disposed) return;
            EnsureMaterials();
            radialWaveSeed++;

            Vector3 fwd = punchDir.sqrMagnitude > 1e-4f ? punchDir.normalized : Vector3.forward;
            Vector3 impactPlaneNormal = ComputeImpactWavePlaneNormal(fwd, surfaceNormal);
            Vector3 refUp = Mathf.Abs(Vector3.Dot(impactPlaneNormal, Vector3.up)) > 0.92f
                ? Vector3.forward
                : Vector3.up;
            Quaternion impactPlaneRot = Quaternion.LookRotation(impactPlaneNormal, refUp);

            float clampedInt = Mathf.Clamp(intensity, 0.70f, 1.55f);
            float tgtScale = Mathf.Lerp(0.88f, 1.18f, Mathf.InverseLerp(0.55f, 2.20f, Mathf.Clamp(targetWorldRadius, 0.45f, 3.60f)));
            float sizeScale = tgtScale * Mathf.Lerp(0.94f, 1.12f, Mathf.InverseLerp(0.70f, 1.45f, clampedInt));

            float duration = Mathf.Clamp(settings.Duration > 0.05f ? settings.Duration : 0.58f, 0.30f, 1.40f);
            float startDiam = Mathf.Clamp(settings.StartRadius > 0.05f ? settings.StartRadius * 2f : 0.84f, 0.25f, 2.20f);
            float endDiam = Mathf.Clamp((settings.EndRadius > 0.5f ? settings.EndRadius * 2f : 4.90f) * sizeScale, startDiam + 1.2f, 12.0f);
            float thickness = Mathf.Clamp(settings.Thickness > 0.02f ? settings.Thickness : 0.115f, 0.04f, 0.28f);
            float opacity = Mathf.Clamp(settings.Opacity > 0.05f ? settings.Opacity : 0.86f, 0.15f, 1.0f);
            float delay = Mathf.Clamp(settings.DelaySec, 0f, 0.35f);

            lastRadialWaveOrigin = contactWorldPos;
            // Clean airy painterly white smoke palette matching reference (pure white brush + subtle pale silver-ice edge)
            Color crestWhite = Color.Lerp(Color.white, paperColor, 0.15f);
            Color softSilver = new Color(0.80f, 0.87f, 0.95f, 1f);
            Color iceAura = Color.Lerp(new Color(0.60f, 0.84f, 1.0f, 1f), rimColor, 0.25f);

            // Wave 0: Compact Outer Sweeping Calligraphic Smoke Wave positioned slightly forward along the impact trajectory
            CircularRadialWave primary = radialWaves[0];
            primary.Alive = true;
            primary.IsHarmonicEcho = false;
            primary.Age = 0f;
            primary.Delay = delay;
            primary.Life = duration;
            primary.StartDiameter = startDiam;
            primary.EndDiameter = endDiam;
            primary.StartAxialDepth = Mathf.Clamp(startDiam * 0.34f, 0.26f, 0.52f);
            primary.EndAxialDepth = Mathf.Clamp(endDiam * 0.16f, 0.55f, 0.95f);
            primary.ForwardOffset0 = 0.16f * tgtScale;
            primary.ForwardOffset1 = 0.52f * tgtScale;
            primary.SpinSpeedDeg = 32f;
            primary.Thickness = thickness;
            primary.BaseAlpha = opacity;
            primary.Seed = seed * 3.1f + radialWaveSeed * 7.7f;
            primary.RollDeg = Mathf.Repeat(Mathf.Abs(seed) * 137.5f, 360f);
            primary.Origin = contactWorldPos;
            primary.PunchDir = fwd;
            primary.WorldNormal = impactPlaneNormal;
            primary.BaseRotation = impactPlaneRot * Quaternion.AngleAxis(primary.RollDeg, Vector3.forward);
            primary.LastWorldRotation = primary.BaseRotation;
            primary.HiColor = crestWhite;
            primary.LoColor = softSilver;
            primary.RimColor = iceAura;
            primary.LastProgress = 0f;
            primary.LastDiameter = startDiam;

            // Wave 1: Tighter Counter-Swirling Inner Contact Smoke Collar hugging the fist contact zone
            CircularRadialWave innerCollar = radialWaves[1];
            innerCollar.Alive = true;
            innerCollar.IsHarmonicEcho = true;
            innerCollar.Age = 0f;
            innerCollar.Delay = delay + 0.032f;
            innerCollar.Life = duration * 0.78f;
            innerCollar.StartDiameter = startDiam * 0.78f;
            innerCollar.EndDiameter = endDiam * 0.56f;
            innerCollar.StartAxialDepth = primary.StartAxialDepth * 0.85f;
            innerCollar.EndAxialDepth = primary.EndAxialDepth * 0.92f;
            innerCollar.ForwardOffset0 = 0.0f;
            innerCollar.ForwardOffset1 = 0.14f * tgtScale;
            innerCollar.SpinSpeedDeg = -46f;
            innerCollar.Thickness = thickness * 0.94f;
            innerCollar.BaseAlpha = Mathf.Clamp01(opacity * 0.94f);
            innerCollar.Seed = seed * 5.3f + radialWaveSeed * 11.3f + 19f;
            innerCollar.RollDeg = primary.RollDeg + 115f;
            innerCollar.Origin = contactWorldPos;
            innerCollar.PunchDir = fwd;
            innerCollar.WorldNormal = impactPlaneNormal;
            innerCollar.BaseRotation = impactPlaneRot * Quaternion.AngleAxis(innerCollar.RollDeg, Vector3.forward);
            innerCollar.LastWorldRotation = innerCollar.BaseRotation;
            innerCollar.HiColor = crestWhite;
            innerCollar.LoColor = softSilver;
            innerCollar.RimColor = iceAura;
            innerCollar.LastProgress = 0f;
            innerCollar.LastDiameter = innerCollar.StartDiameter;

            // Directional Impact Connecting Line linking hit contact point straight to the target's knockback travel
            bool spawnLine = settings.EnableConnectingLine || settings.ConnectingLineOpacity > 0.01f;
            if (connectingLine != null)
            {
                if (spawnLine)
                {
                    Vector3 resolvedTargetCenter = targetCenterWorld.sqrMagnitude > 1e-4f
                        ? targetCenterWorld
                        : (trackedTarget != null ? trackedTarget.position + Vector3.up * Mathf.Max(0.9f, targetWorldRadius * 0.85f) : contactWorldPos + fwd * 2.4f);

                    connectingLine.Alive = true;
                    connectingLine.Age = 0f;
                    connectingLine.Delay = delay * 0.75f;
                    connectingLine.Life = duration * 0.86f;
                    connectingLine.Width = Mathf.Clamp(settings.ConnectingLineWidth > 0.04f ? settings.ConnectingLineWidth : 0.34f, 0.14f, 0.75f) * Mathf.Lerp(0.92f, 1.15f, tgtScale - 0.85f);
                    connectingLine.BaseAlpha = Mathf.Clamp(settings.ConnectingLineOpacity > 0.05f ? settings.ConnectingLineOpacity : 0.94f, 0.20f, 1.0f);
                    connectingLine.Seed = seed * 7.1f + radialWaveSeed * 13.9f;
                    connectingLine.FallbackLength = Mathf.Clamp(endDiam * 0.92f, 2.6f, 6.2f);
                    connectingLine.StartPos = contactWorldPos;
                    connectingLine.PunchDir = fwd;
                    connectingLine.TrackedTarget = trackedTarget;
                    connectingLine.TrackedTargetCenterOffset = trackedTarget != null
                        ? (resolvedTargetCenter - trackedTarget.position)
                        : Vector3.zero;
                    connectingLine.LastEndPos = resolvedTargetCenter;
                    connectingLine.LastLength = Mathf.Max(0.45f, Vector3.Distance(contactWorldPos, resolvedTargetCenter));
                    connectingLine.CoreColor = Color.white;
                    connectingLine.AuraColor = new Color(0.58f, 0.84f, 1.0f, 1f);
                }
                else
                {
                    connectingLine.Alive = false;
                }
            }
        }

        /// <summary>
        /// Immediately erupts a restrained, compact contact-centered smoke puff right at <paramref name="contactWorldPos"/>
        /// (offset slightly along <paramref name="surfaceNormal"/>). Kept compact and light so it accentuates
        /// the impact contact without overpowering the radial wave or connecting line.
        /// </summary>
        public void TriggerContactSmoke(
            Vector3 contactWorldPos,
            Vector3 surfaceNormal,
            Vector3 punchDir,
            float targetWorldRadius,
            float intensity,
            float seed,
            Color paperColor,
            Color accentColor)
        {
            if (disposed) return;
            EnsureMaterials();
            smokeTriggerSeed++;

            Vector3 fwd = punchDir.sqrMagnitude > 1e-4f ? punchDir.normalized : Vector3.forward;
            Vector3 normal = surfaceNormal.sqrMagnitude > 1e-4f ? surfaceNormal.normalized : -fwd;
            Vector3 refUp = Mathf.Abs(fwd.y) > 0.90f ? Vector3.right : Vector3.up;
            Vector3 right = Vector3.Cross(refUp, fwd).normalized;
            Vector3 up = Vector3.Cross(fwd, right).normalized;

            float clampedInt = Mathf.Clamp(intensity, 0.65f, 1.50f);
            float tgtScale = Mathf.Clamp(Mathf.Lerp(0.82f, 1.18f, (targetWorldRadius - 0.45f) / 1.85f), 0.78f, 1.22f);
            float burstScale = Mathf.Lerp(0.86f, 1.16f, Mathf.InverseLerp(0.65f, 1.45f, clampedInt)) * tgtScale;
            float seedFrac = Mathf.Repeat(Mathf.Abs(seed) * 0.6180339f + smokeTriggerSeed * 0.371f, 1f);

            Vector3 baseOrigin = contactWorldPos + normal * 0.12f + fwd * 0.05f;
            Color coolShadow = Color.Lerp(new Color(0.66f, 0.73f, 0.82f, 1f), paperColor, 0.35f);
            Color hotRim = Color.Lerp(accentColor, paperColor, 0.55f);

            // 1. Two compact open-center Contact Smoke Collars (Mode 0) oriented to the impact contact plane
            Vector3 impactPlaneNormal = ComputeImpactWavePlaneNormal(fwd, normal);
            Vector3 collarUp = Mathf.Abs(Vector3.Dot(impactPlaneNormal, Vector3.up)) > 0.92f ? Vector3.forward : Vector3.up;
            Quaternion primaryRot = Quaternion.LookRotation(impactPlaneNormal, collarUp);
            Quaternion secondaryRot = Quaternion.LookRotation(fwd, up);
            for (int i = 0; i < SmokeCollarPoolCount; i++)
            {
                SmokeBurstSlot s = smokeSlots[i];
                bool secondary = i == 1;
                s.Alive = true;
                s.IsCollar = true;
                s.Age = 0f;
                s.Delay = secondary ? 0.024f : 0f;
                s.Life = (secondary ? 0.24f : 0.22f) * Mathf.Lerp(0.92f, 1.08f, clampedInt - 0.5f);
                s.Size0 = (secondary ? 0.32f : 0.40f) * burstScale;
                s.Size1 = (secondary ? 1.65f : 2.15f) * burstScale;
                s.BaseAlpha = secondary ? 0.42f : 0.56f;
                s.Seed = seed * 4.3f + smokeTriggerSeed * 11.7f + i * 23.1f;
                s.AspectStretch = 1.0f;
                s.RollDeg = seedFrac * 360f + i * 67f;
                s.Origin = baseOrigin + fwd * (secondary ? -0.05f : 0.08f);
                s.Direction = fwd;
                s.TravelDistance = (secondary ? 0.20f : 0.38f) * burstScale;
                s.BaseRotation = (secondary ? secondaryRot : primaryRot) * Quaternion.AngleAxis(s.RollDeg, Vector3.forward);
                s.HiColor = paperColor;
                s.LoColor = coolShadow;
                s.RimColor = hotRim;
            }

            // 2. Six compact, airy Radial Smoke Wisps hugging the contact zone (Mode 1)
            for (int i = 0; i < SmokeWispPoolCount; i++)
            {
                SmokeBurstSlot s = smokeSlots[SmokeCollarPoolCount + i];
                float ang = ((i / (float)SmokeWispPoolCount) * 360f + (seedFrac - 0.5f) * 34f + (i % 2) * 14f) * Mathf.Deg2Rad;
                Vector3 radialOut = right * Mathf.Cos(ang) + up * Mathf.Sin(ang);
                float fwdBias = (i % 2 == 0) ? 0.34f : -0.10f;
                Vector3 dir = (radialOut + fwd * fwdBias).normalized;

                s.Alive = true;
                s.IsCollar = false;
                s.Age = 0f;
                s.Delay = (i % 3) * 0.010f;
                s.Life = (0.21f + (i % 3) * 0.030f) * Mathf.Lerp(0.92f, 1.08f, clampedInt - 0.5f);
                s.Size0 = (0.34f + (i % 2) * 0.08f) * burstScale;
                s.Size1 = (0.78f + (i % 3) * 0.14f) * burstScale;
                s.BaseAlpha = (i % 2 == 0) ? 0.46f : 0.34f;
                s.Seed = seed * 6.9f + smokeTriggerSeed * 17.3f + i * 9.7f;
                s.AspectStretch = 1.32f + (i % 2) * 0.24f;
                s.RollDeg = ang * Mathf.Rad2Deg;
                s.Origin = baseOrigin + radialOut * (0.20f * tgtScale);
                s.Direction = dir;
                s.TravelDistance = (0.82f + (i % 3) * 0.24f) * burstScale;
                s.BaseRotation = Quaternion.identity;
                s.HiColor = paperColor;
                s.LoColor = coolShadow;
                s.RimColor = hotRim;
            }
        }

        /// <summary>
        /// Spawns a clean directional pressure release burst centered at <paramref name="worldOrigin"/>
        /// along <paramref name="punchDir"/> (delegates to target-adaptive <see cref="TriggerCollision"/>).
        /// </summary>
        public void Trigger(Vector3 worldOrigin, Vector3 punchDir, Color? paperColorOverride = null)
        {
            Color paper = paperColorOverride ?? Color.white;
            TriggerCollision(
                worldOrigin,
                punchDir,
                worldOrigin + (punchDir.sqrMagnitude > 1e-4f ? punchDir.normalized : Vector3.forward) * 0.65f,
                targetWorldRadius: 0.75f,
                intensity: 1f,
                seed: triggerSeed + 1f,
                paperColor: paper,
                accentColor: ScreenImpactTintFlash.DefaultSignatureEmber,
                rimColor: ScreenImpactTintFlash.DefaultSignatureCyan);
        }

        /// <summary>
        /// Spawns target-coupled world-space release VFX: compact contact-surface &amp; target exit
        /// shock rings scaled to <paramref name="targetWorldRadius"/>, and optional fallback ribbons.
        /// </summary>
        public void TriggerCollision(
            Vector3 contactWorldPos,
            Vector3 punchDir,
            Vector3 targetWorldPos,
            float targetWorldRadius,
            float intensity,
            float seed,
            Color paperColor,
            Color accentColor,
            Color rimColor,
            bool includeRibbons = true)
        {
            if (disposed) return;
            EnsureMaterials();
            triggerSeed++;

            Vector3 fwd = punchDir.sqrMagnitude > 1e-4f ? punchDir.normalized : Vector3.forward;
            Vector3 refUp = Mathf.Abs(fwd.y) > 0.90f ? Vector3.right : Vector3.up;
            Vector3 right = Vector3.Cross(refUp, fwd).normalized;
            Vector3 up = Vector3.Cross(fwd, right).normalized;

            float clampedInt = Mathf.Clamp(intensity, 0.65f, 1.50f);
            float tgtR = Mathf.Clamp(targetWorldRadius, 0.40f, 3.60f);
            float sizeMul = Mathf.Lerp(0.86f, 1.24f, Mathf.InverseLerp(0.65f, 1.45f, clampedInt));
            float targetExitMul = Mathf.Clamp(tgtR * 0.85f, 0.70f, 1.85f);
            float seedFrac = Mathf.Repeat(Mathf.Abs(seed) * 0.6180339f + triggerSeed * 0.2718f, 1f);

            // 1. Ring 0: Contact-surface shock ring; Ring 1: Staggered target exit blowout ring (restrained scale)
            Quaternion ringRot = Quaternion.LookRotation(fwd, up);
            Vector3 exitOrigin = targetWorldPos + fwd * (tgtR * 0.68f);
            for (int i = 0; i < RingPoolCount; i++)
            {
                PressureRing r = rings[i];
                bool isExitRing = i == 1;
                r.Alive = true;
                r.Age = 0f;
                r.Delay = isExitRing ? 0.028f : 0f;
                r.Life = (isExitRing ? 0.22f : 0.19f) * Mathf.Lerp(0.92f, 1.10f, clampedInt - 0.5f);
                r.Size0 = isExitRing ? 0.44f * targetExitMul : 0.40f * sizeMul;
                r.Size1 = isExitRing ? 2.45f * targetExitMul * sizeMul : 2.15f * sizeMul;
                r.BaseAlpha = isExitRing ? 0.72f : 0.76f;
                r.Seed = seed * 5.7f + triggerSeed * 7.3f + i * 19.1f;
                r.HiColor = isExitRing ? Color.Lerp(paperColor, accentColor, 0.22f) : paperColor;
                r.LoColor = isExitRing ? Color.Lerp(rimColor, paperColor, 0.45f) : Color.Lerp(paperColor, rimColor, 0.25f);
                r.Position = isExitRing ? exitOrigin : (contactWorldPos + fwd * 0.08f);
                r.Rotation = ringRot * Quaternion.AngleAxis(i * 46f + seedFrac * 180f, Vector3.forward);
                r.ForwardDrift = fwd * (isExitRing ? 3.8f * clampedInt : 2.2f * clampedInt);
            }

            // 2. Optional sweeping air-pressure ribbons (omitted when dedicated target-reactive wind lines own the silhouette)
            if (!includeRibbons)
            {
                for (int i = 0; i < RibbonPoolCount; i++)
                {
                    if (ribbons[i] != null) ribbons[i].Alive = false;
                }
                return;
            }

            float angleJitter = (seedFrac - 0.5f) * 24f;
            float[] azimuthDeg = { -46f + angleJitter, 48f - angleJitter * 0.8f, -104f - angleJitter * 0.6f, 108f + angleJitter * 0.7f };
            float[] liftBias = { 0.38f, 0.22f, -0.14f, 0.52f };
            float[] arcLengths = { 3.8f, 3.6f, 3.2f, 4.1f };
            float[] curlSigns = { 1f, -1f, -1f, 1f };

            for (int i = 0; i < RibbonPoolCount; i++)
            {
                PressureRibbon rb = ribbons[i];
                float rad = azimuthDeg[i] * Mathf.Deg2Rad;
                Vector3 rayDir = (fwd * Mathf.Cos(rad) + right * Mathf.Sin(rad) + up * liftBias[i]).normalized;
                Vector3 curlAxis = Vector3.Cross(rayDir, up);
                if (curlAxis.sqrMagnitude < 1e-4f) curlAxis = right;
                curlAxis.Normalize();

                bool fromExitSide = i >= 2;
                Vector3 ribbonOrigin = fromExitSide ? Vector3.Lerp(contactWorldPos, exitOrigin, 0.65f) : contactWorldPos;
                float len = arcLengths[i] * sizeMul * (fromExitSide ? Mathf.Lerp(0.95f, 1.35f, (tgtR - 0.4f) / 2.2f) : 1f);
                float curlAmp = (0.58f + (seedFrac - 0.5f) * 0.24f) * curlSigns[i];
                float liftArc = (0.44f + (i % 2) * 0.28f) * Mathf.Lerp(0.85f, 1.25f, clampedInt - 0.5f);

                for (int s = 0; s <= RibbonSegments; s++)
                {
                    float u = s / (float)RibbonSegments;
                    float curveBend = Mathf.Sin(u * Mathf.PI * 0.85f) * curlAmp * u;
                    float arch = Mathf.Sin(u * Mathf.PI) * liftArc;
                    Vector3 pt = ribbonOrigin
                        + fwd * 0.08f
                        + rayDir * (0.24f + u * len)
                        + curlAxis * curveBend
                        + up * arch;

                    rb.Verts[s * 2] = pt;
                    rb.Verts[s * 2 + 1] = pt;
                }

                for (int s = 0; s <= RibbonSegments; s++)
                {
                    Vector3 cur = rb.Verts[s * 2];
                    Vector3 nxt = s < RibbonSegments
                        ? rb.Verts[(s + 1) * 2]
                        : (cur * 2f - rb.Verts[(s - 1) * 2]);
                    rb.Nexts[s * 2] = nxt;
                    rb.Nexts[s * 2 + 1] = nxt;
                }

                rb.Mesh.vertices = rb.Verts;
                rb.Mesh.SetUVs(1, rb.Nexts);
                rb.Mesh.bounds = new Bounds(ribbonOrigin, Vector3.one * 24f);

                rb.Alive = true;
                rb.Age = 0f;
                rb.Delay = fromExitSide ? 0.024f : 0f;
                rb.Life = (0.24f + (i % 2) * 0.045f) * Mathf.Lerp(0.92f, 1.12f, clampedInt - 0.5f);
                rb.WidthPx = (i < 2 ? 5.2f : 4.0f) * Mathf.Lerp(0.85f, 1.22f, clampedInt - 0.5f);
                rb.BaseOpacity = 0.94f;
                rb.Tint = i == 0 ? paperColor
                    : (i == 1 ? Color.Lerp(paperColor, rimColor, 0.28f)
                    : (i == 2 ? Color.Lerp(paperColor, accentColor, 0.24f) : paperColor));
                rb.DriftVel = rayDir * (2.5f * clampedInt) + fwd * (1.8f * clampedInt);
            }
        }

        public void TickAndRender(float dt, Camera activeCamera, int renderLayer)
        {
            if (disposed || dt < 0f) return;

            float dpiScale = Screen.dpi > 96f ? Mathf.Clamp(Screen.dpi / 96f, 1f, 2f) : 1f;
            bool canDrawRings = activeCamera != null && ringMaterial != null && unitQuad != null;
            bool canDrawRibbons = activeCamera != null && ribbonMaterial != null;
            bool canDrawSmoke = activeCamera != null && smokeMaterial != null && unitQuad != null;

            for (int i = 0; i < SmokePoolCount; i++)
            {
                SmokeBurstSlot s = smokeSlots[i];
                if (s == null || !s.Alive) continue;

                s.Age += dt;
                float localAge = s.Age - s.Delay;
                if (localAge < 0f) continue;

                float u = localAge / Mathf.Max(0.05f, s.Life);
                if (u >= 1f)
                {
                    s.Alive = false;
                    continue;
                }

                if (!canDrawSmoke) continue;

                float ease = s.IsCollar ? EaseOutQuart(u) : EaseOutCubic(u);
                float size = Mathf.Lerp(s.Size0, s.Size1, ease);
                Vector3 pos = s.Origin + s.Direction * (s.TravelDistance * ease);

                Quaternion rot;
                if (s.IsCollar)
                {
                    rot = s.BaseRotation;
                }
                else
                {
                    Vector3 camFwd = activeCamera.transform.forward;
                    Vector3 projDir = Vector3.ProjectOnPlane(s.Direction, camFwd);
                    if (projDir.sqrMagnitude < 1e-4f) projDir = activeCamera.transform.right;
                    else projDir.Normalize();
                    Vector3 upVec = Vector3.Cross(camFwd, projDir).normalized;
                    rot = Quaternion.LookRotation(camFwd, upVec);
                }

                Matrix4x4 mtx = Matrix4x4.TRS(pos, rot, new Vector3(size * (s.IsCollar ? 1f : s.AspectStretch), size, 1f));
                s.Mpb.SetColor(HiColorId, s.HiColor);
                s.Mpb.SetColor(LoColorId, s.LoColor);
                s.Mpb.SetColor(RimColorId, s.RimColor);
                s.Mpb.SetFloat(AlphaId, s.BaseAlpha);
                s.Mpb.SetFloat(ProgressId, u);
                s.Mpb.SetFloat(SeedId, s.Seed);
                s.Mpb.SetFloat(ModeId, s.IsCollar ? 0f : 1f);
                s.Mpb.SetFloat(AspectStretchId, s.AspectStretch);

                Graphics.DrawMesh(
                    unitQuad,
                    mtx,
                    smokeMaterial,
                    renderLayer,
                    activeCamera,
                    0,
                    s.Mpb,
                    ShadowCastingMode.Off,
                    receiveShadows: false,
                    probeAnchor: null,
                    lightProbeUsage: LightProbeUsage.Off);
            }

            for (int i = 0; i < RingPoolCount; i++)
            {
                PressureRing r = rings[i];
                if (!r.Alive) continue;

                r.Age += dt;
                float localAge = r.Age - r.Delay;
                if (localAge < 0f) continue;

                float u = localAge / Mathf.Max(0.05f, r.Life);
                if (u >= 1f)
                {
                    r.Alive = false;
                    continue;
                }

                r.Position += r.ForwardDrift * (dt * (1f - u));
                if (!canDrawRings) continue;

                float eased = 1f - (1f - u) * (1f - u) * (1f - u);
                float size = Mathf.Lerp(r.Size0, r.Size1, eased);
                float alpha = r.BaseAlpha * (1f - Smoothstep(0.45f, 1f, u));
                if (alpha <= 0.01f) continue;

                Matrix4x4 mtx = Matrix4x4.TRS(r.Position, r.Rotation, new Vector3(size, size, size));
                r.Mpb.SetColor(HiColorId, r.HiColor.a > 0.01f ? r.HiColor : Color.white);
                r.Mpb.SetColor(LoColorId, r.LoColor.a > 0.01f ? r.LoColor : new Color(0.90f, 0.94f, 1.0f, 1f));
                r.Mpb.SetFloat(AlphaId, alpha);
                r.Mpb.SetFloat(ProgressId, eased);
                r.Mpb.SetFloat(SeedId, r.Seed);
                r.Mpb.SetFloat(ModeId, 0f);

                Graphics.DrawMesh(
                    unitQuad,
                    mtx,
                    ringMaterial,
                    renderLayer,
                    activeCamera,
                    0,
                    r.Mpb,
                    ShadowCastingMode.Off,
                    receiveShadows: false,
                    probeAnchor: null,
                    lightProbeUsage: LightProbeUsage.Off);
            }

            // Step & Render Vertical 2D-Strip-to-3D Anime Radial Wind Waves
            // Locked strictly to the world-space impact contact plane (never camera-billboarded)
            Mesh waveMesh = radialWaveMesh3D != null ? radialWaveMesh3D : unitQuad;
            float meshCrestDiam = Mathf.Max(0.1f, RadialStripRingMeshBuilder.CrestRadius * 2f);
            float meshCrestDepth = Mathf.Max(0.1f, RadialStripRingMeshBuilder.CrestHeight);
            for (int i = 0; i < RadialWavePoolCount; i++)
            {
                CircularRadialWave w = radialWaves[i];
                if (w == null || !w.Alive) continue;

                w.Age += dt;
                float localAge = w.Age - w.Delay;
                if (localAge < 0f) continue;

                float u = localAge / Mathf.Max(0.10f, w.Life);
                if (u >= 1f)
                {
                    w.Alive = false;
                    continue;
                }

                // Snappy EaseOutExpo radial burst + axial punch-and-flatten squash
                float expand = u >= 1f ? 1f : (1f - Mathf.Pow(2f, -6.5f * u));
                float diam = Mathf.Lerp(w.StartDiameter, w.EndDiameter, expand);
                float axialPunch = u < 0.16f
                    ? Mathf.Lerp(0.45f, 1.15f, u / 0.16f)
                    : Mathf.Lerp(1.15f, 0.55f, (u - 0.16f) / 0.84f);
                float axialDepth = Mathf.Lerp(w.StartAxialDepth, w.EndAxialDepth, expand) * axialPunch;
                Quaternion rot = w.BaseRotation * Quaternion.AngleAxis(u * w.SpinSpeedDeg, Vector3.forward);
                Vector3 wavePos = w.Origin + w.PunchDir * Mathf.Lerp(w.ForwardOffset0, w.ForwardOffset1, expand);

                w.LastProgress = u;
                w.LastDiameter = diam;
                w.LastWorldRotation = rot;

                Material waveMat = w.IsHarmonicEcho
                    ? (radialWaveInnerMaterial != null ? radialWaveInnerMaterial : ownedRadialWaveFallbackMaterial)
                    : (radialWaveOuterMaterial != null ? radialWaveOuterMaterial : ownedRadialWaveFallbackMaterial);
                if (activeCamera == null || waveMesh == null || waveMat == null) continue;

                float fadeIn = Smoothstep(0f, 0.05f, u);
                float fadeOut = 1f - Smoothstep(0.20f, 0.94f, u);
                float alpha = Mathf.Clamp01(w.BaseAlpha * fadeIn * fadeOut);
                if (alpha <= 0.001f) continue;

                float xyScale = diam / meshCrestDiam;
                float zScale = Mathf.Max(0.15f, axialDepth / meshCrestDepth);
                Matrix4x4 mtx = Matrix4x4.TRS(wavePos, rot, new Vector3(xyScale, xyScale, zScale));

                float erosion = Mathf.Lerp(0.08f, 1.08f, Mathf.Pow(u, 1.15f));
                float wobbleAmp = w.IsHarmonicEcho ? Mathf.Lerp(0.09f, 0.16f, u) : Mathf.Lerp(0.14f, 0.26f, u);

                w.Mpb.SetFloat(UseMpbOverrideId, 1f);
                w.Mpb.SetFloat(PreviewErosionId, erosion);
                w.Mpb.SetFloat(PreviewCurlId, u);
                w.Mpb.SetFloat(PreviewWobbleId, wobbleAmp);
                w.Mpb.SetFloat(PreviewPhaseId, w.Seed);
                w.Mpb.SetFloat(AlphaMulId, alpha);

                Graphics.DrawMesh(
                    waveMesh,
                    mtx,
                    waveMat,
                    renderLayer,
                    activeCamera,
                    0,
                    w.Mpb,
                    ShadowCastingMode.Off,
                    receiveShadows: false,
                    probeAnchor: null,
                    lightProbeUsage: LightProbeUsage.Off);
            }

            // Step & Render Directional Impact Connecting Line (Mode 3) linking hit contact -> live target travel
            if (connectingLine != null && connectingLine.Alive)
            {
                connectingLine.Age += dt;
                float localAge = connectingLine.Age - connectingLine.Delay;
                if (localAge >= 0f)
                {
                    float u = localAge / Mathf.Max(0.08f, connectingLine.Life);
                    if (u >= 1f)
                    {
                        connectingLine.Alive = false;
                    }
                    else
                    {
                        Vector3 startPos = connectingLine.StartPos;
                        Vector3 endPos;
                        if (connectingLine.TrackedTarget != null)
                        {
                            Vector3 liveCenter = connectingLine.TrackedTarget.position + connectingLine.TrackedTargetCenterOffset;
                            Vector3 toLive = liveCenter - startPos;
                            float alongPunch = Vector3.Dot(toLive, connectingLine.PunchDir);
                            // Ensure the connecting line always projects cleanly forward along the knockback travel
                            if (alongPunch >= 0.45f)
                            {
                                endPos = liveCenter;
                            }
                            else
                            {
                                endPos = startPos + connectingLine.PunchDir * Mathf.Lerp(0.85f, connectingLine.FallbackLength, EaseOutCubic(u));
                            }
                        }
                        else
                        {
                            endPos = startPos + connectingLine.PunchDir * Mathf.Lerp(0.85f, connectingLine.FallbackLength, EaseOutCubic(u));
                        }

                        Vector3 seg = endPos - startPos;
                        float len = seg.magnitude;
                        if (len > 11.5f)
                        {
                            endPos = startPos + (seg / len) * 11.5f;
                            len = 11.5f;
                        }

                        connectingLine.LastEndPos = endPos;
                        connectingLine.LastLength = len;

                        if (canDrawRings && connectingLine.Mesh != null && len > 0.08f)
                        {
                            Vector3 lineDir = (endPos - startPos) / len;
                            Vector3 camFwd = activeCamera.transform.forward;
                            Vector3 sideAxis = Vector3.Cross(lineDir, camFwd);
                            if (sideAxis.sqrMagnitude < 1e-4f)
                            {
                                sideAxis = Vector3.Cross(lineDir, activeCamera.transform.up);
                            }
                            if (sideAxis.sqrMagnitude < 1e-4f)
                            {
                                sideAxis = Vector3.up;
                            }
                            sideAxis.Normalize();

                            float halfW = connectingLine.Width * 0.5f;
                            connectingLine.Verts[0] = startPos - sideAxis * halfW;
                            connectingLine.Verts[1] = startPos + sideAxis * halfW;
                            connectingLine.Verts[2] = endPos + sideAxis * halfW;
                            connectingLine.Verts[3] = endPos - sideAxis * halfW;
                            Vector3 faceNorm = -camFwd;
                            connectingLine.Norms[0] = faceNorm;
                            connectingLine.Norms[1] = faceNorm;
                            connectingLine.Norms[2] = faceNorm;
                            connectingLine.Norms[3] = faceNorm;

                            connectingLine.Mesh.vertices = connectingLine.Verts;
                            connectingLine.Mesh.normals = connectingLine.Norms;
                            connectingLine.Mesh.bounds = new Bounds((startPos + endPos) * 0.5f, Vector3.one * (len + 2f));

                            connectingLine.Mpb.SetColor(HiColorId, connectingLine.CoreColor);
                            connectingLine.Mpb.SetColor(LoColorId, connectingLine.AuraColor);
                            connectingLine.Mpb.SetColor(RimColorId, connectingLine.AuraColor);
                            connectingLine.Mpb.SetFloat(AlphaId, connectingLine.BaseAlpha);
                            connectingLine.Mpb.SetFloat(ProgressId, u);
                            connectingLine.Mpb.SetFloat(ThicknessId, 0.12f);
                            connectingLine.Mpb.SetFloat(SeedId, connectingLine.Seed);
                            connectingLine.Mpb.SetFloat(ModeId, 3f);

                            Graphics.DrawMesh(
                                connectingLine.Mesh,
                                Matrix4x4.identity,
                                ringMaterial,
                                renderLayer,
                                activeCamera,
                                0,
                                connectingLine.Mpb,
                                ShadowCastingMode.Off,
                                receiveShadows: false,
                                probeAnchor: null,
                                lightProbeUsage: LightProbeUsage.Off);
                        }
                    }
                }
            }

            for (int i = 0; i < RibbonPoolCount; i++)
            {
                PressureRibbon rb = ribbons[i];
                if (!rb.Alive) continue;

                rb.Age += dt;
                float localAge = rb.Age - rb.Delay;
                if (localAge < 0f) continue;

                float u = localAge / Mathf.Max(0.05f, rb.Life);
                if (u >= 1f)
                {
                    rb.Alive = false;
                    continue;
                }

                if (!canDrawRibbons) continue;

                float head = EaseOutCubic(Mathf.Min(1f, u / 0.42f));
                float tail = EaseInCubic(Mathf.Clamp01((u - 0.16f) / 0.84f));
                float alpha = rb.BaseOpacity * (1f - Smoothstep(0.55f, 1f, u));
                Vector3 drift = rb.DriftVel * localAge;

                rb.Mpb.SetColor(TintColorId, rb.Tint.a > 0.01f ? rb.Tint : new Color(0.98f, 0.99f, 1.0f, 1f));
                rb.Mpb.SetFloat(HeadId, head);
                rb.Mpb.SetFloat(TailId, tail);
                rb.Mpb.SetFloat(WidthId, rb.WidthPx * dpiScale * Mathf.Lerp(1.15f, 0.45f, u));
                rb.Mpb.SetVector(DriftId, new Vector4(drift.x, drift.y, drift.z, 0f));
                rb.Mpb.SetFloat(OpacityId, alpha);

                Graphics.DrawMesh(
                    rb.Mesh,
                    Matrix4x4.identity,
                    ribbonMaterial,
                    renderLayer,
                    activeCamera,
                    0,
                    rb.Mpb,
                    ShadowCastingMode.Off,
                    receiveShadows: false,
                    probeAnchor: null,
                    lightProbeUsage: LightProbeUsage.Off);
            }
        }

        public void ClearAll()
        {
            for (int i = 0; i < ribbons.Length; i++)
            {
                if (ribbons[i] != null) ribbons[i].Alive = false;
            }
            for (int i = 0; i < rings.Length; i++)
            {
                if (rings[i] != null) rings[i].Alive = false;
            }
            for (int i = 0; i < radialWaves.Length; i++)
            {
                if (radialWaves[i] != null) radialWaves[i].Alive = false;
            }
            for (int i = 0; i < smokeSlots.Length; i++)
            {
                if (smokeSlots[i] != null) smokeSlots[i].Alive = false;
            }
            if (connectingLine != null) connectingLine.Alive = false;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ClearAll();
            for (int i = 0; i < ribbons.Length; i++)
            {
                if (ribbons[i]?.Mesh != null) SafeDestroy(ribbons[i].Mesh);
            }
            if (connectingLine?.Mesh != null) SafeDestroy(connectingLine.Mesh);
            if (unitQuad != null) SafeDestroy(unitQuad);
            if (radialWaveMesh3D != null) SafeDestroy(radialWaveMesh3D);
            if (ribbonMaterial != null) SafeDestroy(ribbonMaterial);
            if (ringMaterial != null) SafeDestroy(ringMaterial);
            if (smokeMaterial != null) SafeDestroy(smokeMaterial);
            if (ownedRadialWaveFallbackMaterial != null) SafeDestroy(ownedRadialWaveFallbackMaterial);
            unitQuad = null;
            radialWaveMesh3D = null;
            ribbonMaterial = null;
            ringMaterial = null;
            smokeMaterial = null;
            radialWaveInnerMaterial = null;
            radialWaveOuterMaterial = null;
            ownedRadialWaveFallbackMaterial = null;
        }

        private void EnsureMaterials()
        {
            if (ribbonMaterial == null)
            {
                Shader sh = Shader.Find("Stylized/Wind Ribbon");
                if (sh != null)
                {
                    ribbonMaterial = new Material(sh) { name = "Runtime_PunchReleaseRibbon", renderQueue = 3012 };
                }
            }
            if (ringMaterial == null)
            {
                Shader sh = Shader.Find("Stylized/Impact Ring");
                if (sh != null)
                {
                    ringMaterial = new Material(sh) { name = "Runtime_PunchReleaseRing", renderQueue = 3010 };
                }
            }
            if (smokeMaterial == null)
            {
                Shader sh = Shader.Find("Stylized/Impact Smoke Burst");
                if (sh != null)
                {
                    smokeMaterial = new Material(sh) { name = "Runtime_PunchContactSmoke", renderQueue = 3011 };
                }
            }
            if (ownedRadialWaveFallbackMaterial == null)
            {
                Shader sh = Shader.Find("Stylized/Radial Smoke Ring");
                if (sh != null)
                {
                    ownedRadialWaveFallbackMaterial = new Material(sh) { name = "Runtime_PunchRadialWindWaveFallback", renderQueue = 3025 };
                    ownedRadialWaveFallbackMaterial.SetColor("_HighlightColor", new Color(1.00f, 1.00f, 0.99f, 1f));
                    ownedRadialWaveFallbackMaterial.SetColor("_ShadowColor", new Color(0.91f, 0.91f, 0.90f, 1f));
                    ownedRadialWaveFallbackMaterial.SetColor("_OutlineColor", new Color(0.50f, 0.50f, 0.50f, 1f));
                    ownedRadialWaveFallbackMaterial.SetFloat("_OutlineWidth", 0.024f);
                    ownedRadialWaveFallbackMaterial.SetFloat("_OutlineStrength", 0.34f);
                    ownedRadialWaveFallbackMaterial.SetFloat("_WhiteBoost", 1.21f);
                    ownedRadialWaveFallbackMaterial.SetFloat("_Opacity", 1.0f);
                    ownedRadialWaveFallbackMaterial.SetFloat("_DepthFadeDistance", 0.06f);
                }
            }
        }

        private static ImpactConnectingLine CreateConnectingLineSlot()
        {
            Vector3[] verts = new Vector3[4];
            Vector3[] norms = { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            Vector2[] uvs =
            {
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(1f, 0f),
            };
            int[] tris = { 0, 2, 1, 0, 3, 2 };

            Mesh m = new() { name = "CombatImpactConnectingLine" };
            m.MarkDynamic();
            m.vertices = verts;
            m.normals = norms;
            m.uv = uvs;
            m.triangles = tris;
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 12f);

            return new ImpactConnectingLine
            {
                Mesh = m,
                Verts = verts,
                Norms = norms,
                Mpb = new MaterialPropertyBlock(),
            };
        }

        private static PressureRibbon CreateRibbonSlot(int index)
        {
            Vector3[] verts = new Vector3[RibbonVertCount];
            Vector3[] nexts = new Vector3[RibbonVertCount];
            Vector2[] uvs = new Vector2[RibbonVertCount];
            int[] tris = new int[RibbonSegments * 6];

            for (int i = 0; i <= RibbonSegments; i++)
            {
                float s = i / (float)RibbonSegments;
                uvs[i * 2] = new Vector2(s, -1f);
                uvs[i * 2 + 1] = new Vector2(s, 1f);
                if (i < RibbonSegments)
                {
                    int t = i * 6;
                    int v = i * 2;
                    tris[t] = v;
                    tris[t + 1] = v + 1;
                    tris[t + 2] = v + 2;
                    tris[t + 3] = v + 1;
                    tris[t + 4] = v + 3;
                    tris[t + 5] = v + 2;
                }
            }

            Mesh mesh = new() { name = $"PunchImpactReleaseRibbon_{index}" };
            mesh.MarkDynamic();
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.SetUVs(1, nexts);
            mesh.triangles = tris;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 20f);

            return new PressureRibbon
            {
                Mesh = mesh,
                Verts = verts,
                Nexts = nexts,
                Mpb = new MaterialPropertyBlock(),
            };
        }

        private static Mesh BuildUnitQuad()
        {
            Mesh m = new() { name = "PunchImpactReleaseRingQuad" };
            m.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f),
            };
            m.normals = new[]
            {
                Vector3.back,
                Vector3.back,
                Vector3.back,
                Vector3.back,
            };
            m.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f),
            };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
            return m;
        }

        private static float Smoothstep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / Mathf.Max(1e-5f, b - a));
            return t * t * (3f - 2f * t);
        }

        private static float EaseOutQuart(float t)
        {
            float inv = 1f - Mathf.Clamp01(t);
            float inv2 = inv * inv;
            return 1f - inv2 * inv2;
        }

        private static float EaseOutCubic(float t)
        {
            float inv = 1f - Mathf.Clamp01(t);
            return 1f - inv * inv * inv;
        }

        private static float EaseInCubic(float t)
        {
            float c = Mathf.Clamp01(t);
            return c * c * c;
        }

        private static void SafeDestroy(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }
    }
}
