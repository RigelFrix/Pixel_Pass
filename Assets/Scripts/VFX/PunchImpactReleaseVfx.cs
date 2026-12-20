using UnityEngine;
using UnityEngine.Rendering;

namespace Stylized.Vfx
{
    /// <summary>
    /// Decoupled zero-GC pooled world-space impact burst VFX:
    ///   1. Immediate Contact-Centered Radial Smoke Burst (<c>Stylized/Impact Smoke Burst</c>, Queue Transparent+11):
    ///      2 open-center jagged radial pressure collars + 6 irregular directional smoke wisps erupting
    ///      outward from the confirmed contact surface (keeps both Niko and target clearly visible).
    ///   2. Sweep-Return Directional Release (<c>Stylized/Impact Ring</c> Transparent+10 &amp; <c>Stylized/Wind Ribbon</c>):
    ///      expanding contact + exit shock rings and 4 curved trailing air-pressure ribbons.
    /// </summary>
    public sealed class PunchImpactReleaseVfx
    {
        private const int RibbonSegments = 36;
        private const int RibbonVertCount = (RibbonSegments + 1) * 2;
        private const int RibbonPoolCount = 4;
        private const int RingPoolCount = 2;
        private const int SmokeCollarPoolCount = 2;
        private const int SmokeWispPoolCount = 6;
        private const int SmokePoolCount = SmokeCollarPoolCount + SmokeWispPoolCount;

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

        private const int RadialWavePoolCount = 2;

        public struct RadialWaveSettings
        {
            public float Duration;
            public float StartRadius;
            public float EndRadius;
            public float Thickness;
            public float Opacity;
            public float DelaySec;

            public static RadialWaveSettings Default => new()
            {
                Duration = 0.68f,
                StartRadius = 0.55f,
                EndRadius = 6.20f,
                Thickness = 0.125f,
                Opacity = 0.90f,
                DelaySec = 0.085f,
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
            public float Thickness;
            public float BaseAlpha;
            public float Seed;
            public float RollDeg;
            public Vector3 Origin;
            public Vector3 PunchDir;
            public Color HiColor;
            public Color LoColor;
            public Color RimColor;
            public float LastProgress;
            public float LastDiameter;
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
        private Mesh unitQuad;
        private Material ribbonMaterial;
        private Material ringMaterial;
        private Material smokeMaterial;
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
        public Vector3 LastRadialWaveOrigin => lastRadialWaveOrigin;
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

        public int EstimatedDrawCalls => ActiveSmokeCount + ActiveRingCount + ActiveRadialWaveCount + ActiveRibbonCount;

        public bool HasActiveSmoke => ActiveSmokeCount > 0;
        public bool HasActiveReleaseWave => ActiveRibbonCount > 0 || ActiveRingCount > 0;
        public bool HasActiveEffects => HasActiveReleaseWave || HasActiveSmoke || HasActiveRadialWave;

        public PunchImpactReleaseVfx()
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
            unitQuad = BuildUnitQuad();
            EnsureMaterials();
        }

        /// <summary>
        /// Spawns a slow, deliberate, clearly visible circular radial pressure wave anchored directly
        /// at the confirmed world-space contact position (plus a subtle staggered harmonic echo ring).
        /// Stays aligned with the actual collision point and expands gradually so the player clearly
        /// watches the circular pressure front propagate outward without obscuring Niko or the target.
        /// </summary>
        public void TriggerCircularRadialWave(
            Vector3 contactWorldPos,
            Vector3 punchDir,
            float targetWorldRadius,
            float intensity,
            float seed,
            Color paperColor,
            Color rimColor,
            in RadialWaveSettings settings)
        {
            if (disposed) return;
            EnsureMaterials();
            radialWaveSeed++;

            Vector3 fwd = punchDir.sqrMagnitude > 1e-4f ? punchDir.normalized : Vector3.forward;
            float clampedInt = Mathf.Clamp(intensity, 0.70f, 1.55f);
            float tgtScale = Mathf.Lerp(0.84f, 1.24f, Mathf.InverseLerp(0.55f, 2.20f, Mathf.Clamp(targetWorldRadius, 0.45f, 3.60f)));
            float sizeScale = tgtScale * Mathf.Lerp(0.92f, 1.18f, Mathf.InverseLerp(0.70f, 1.45f, clampedInt));

            float duration = Mathf.Clamp(settings.Duration > 0.05f ? settings.Duration : 0.68f, 0.35f, 1.50f);
            float startDiam = Mathf.Clamp(settings.StartRadius > 0.05f ? settings.StartRadius * 2f : 1.10f, 0.30f, 3.0f);
            float endDiam = Mathf.Clamp((settings.EndRadius > 0.5f ? settings.EndRadius * 2f : 12.4f) * sizeScale, startDiam + 1.5f, 24.0f);
            float thickness = Mathf.Clamp(settings.Thickness > 0.02f ? settings.Thickness : 0.125f, 0.04f, 0.28f);
            float opacity = Mathf.Clamp(settings.Opacity > 0.05f ? settings.Opacity : 0.90f, 0.15f, 1.0f);
            float delay = Mathf.Clamp(settings.DelaySec, 0f, 0.35f);

            lastRadialWaveOrigin = contactWorldPos;
            Color crestWhite = Color.Lerp(Color.white, paperColor, 0.20f);
            Color coolAir = new Color(0.72f, 0.88f, 1.0f, 1f);
            Color pressureLip = Color.Lerp(rimColor, new Color(0.68f, 0.94f, 1.0f, 1f), 0.55f);

            // Wave 0: Primary slow circular pressure wave anchored directly at contactWorldPos
            CircularRadialWave primary = radialWaves[0];
            primary.Alive = true;
            primary.IsHarmonicEcho = false;
            primary.Age = 0f;
            primary.Delay = delay;
            primary.Life = duration;
            primary.StartDiameter = startDiam;
            primary.EndDiameter = endDiam;
            primary.Thickness = thickness;
            primary.BaseAlpha = opacity;
            primary.Seed = seed * 3.1f + radialWaveSeed * 7.7f;
            primary.RollDeg = Mathf.Repeat(Mathf.Abs(seed) * 137.5f, 360f);
            primary.Origin = contactWorldPos;
            primary.PunchDir = fwd;
            primary.HiColor = crestWhite;
            primary.LoColor = coolAir;
            primary.RimColor = pressureLip;
            primary.LastProgress = 0f;
            primary.LastDiameter = startDiam;

            // Wave 1: Subtle inner harmonic echo ring staggered slightly behind for unmistakable wave depth
            CircularRadialWave echo = radialWaves[1];
            echo.Alive = true;
            echo.IsHarmonicEcho = true;
            echo.Age = 0f;
            echo.Delay = delay + 0.085f;
            echo.Life = duration * 0.80f;
            echo.StartDiameter = startDiam * 0.85f;
            echo.EndDiameter = endDiam * 0.74f;
            echo.Thickness = thickness * 0.78f;
            echo.BaseAlpha = opacity * 0.52f;
            echo.Seed = seed * 5.3f + radialWaveSeed * 11.3f + 19f;
            echo.RollDeg = primary.RollDeg + 52f;
            echo.Origin = contactWorldPos;
            echo.PunchDir = fwd;
            echo.HiColor = Color.Lerp(crestWhite, pressureLip, 0.32f);
            echo.LoColor = coolAir;
            echo.RimColor = pressureLip;
            echo.LastProgress = 0f;
            echo.LastDiameter = startDiam * 0.85f;
        }

        /// <summary>
        /// Immediately erupts a contact-centered radial smoke burst at <paramref name="contactWorldPos"/>
        /// (offset slightly along <paramref name="surfaceNormal"/> to avoid flat geometry intersection).
        /// Uses 2 open-center jagged radial pressure collars + 6 irregular directional wisps so the struck
        /// target and Niko remain clearly readable throughout the burst.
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
            float tgtScale = Mathf.Clamp(Mathf.Lerp(0.85f, 1.38f, (targetWorldRadius - 0.45f) / 1.85f), 0.80f, 1.48f);
            float burstScale = Mathf.Lerp(0.86f, 1.28f, Mathf.InverseLerp(0.65f, 1.45f, clampedInt)) * tgtScale;
            float seedFrac = Mathf.Repeat(Mathf.Abs(seed) * 0.6180339f + smokeTriggerSeed * 0.371f, 1f);

            // Offset slightly outward from struck surface (prevents hard straight clip into target capsule)
            Vector3 baseOrigin = contactWorldPos + normal * 0.14f + fwd * 0.06f;
            Color coolShadow = Color.Lerp(new Color(0.50f, 0.56f, 0.68f, 1f), paperColor, 0.25f);
            Color hotRim = Color.Lerp(accentColor, paperColor, 0.35f);

            // 1. Two staggered open-center Radial Pressure Collars (Mode 0)
            Quaternion primaryRot = Quaternion.LookRotation(fwd, up);
            Quaternion secondaryRot = Quaternion.LookRotation(Vector3.Lerp(fwd, normal, 0.32f).normalized, up);
            for (int i = 0; i < SmokeCollarPoolCount; i++)
            {
                SmokeBurstSlot s = smokeSlots[i];
                bool secondary = i == 1;
                s.Alive = true;
                s.IsCollar = true;
                s.Age = 0f;
                s.Delay = secondary ? 0.028f : 0f;
                s.Life = (secondary ? 0.28f : 0.25f) * Mathf.Lerp(0.92f, 1.10f, clampedInt - 0.5f);
                s.Size0 = (secondary ? 0.40f : 0.52f) * burstScale;
                s.Size1 = (secondary ? 2.75f : 3.55f) * burstScale;
                s.BaseAlpha = secondary ? 0.56f : 0.72f;
                s.Seed = seed * 4.3f + smokeTriggerSeed * 11.7f + i * 23.1f;
                s.AspectStretch = 1.0f;
                s.RollDeg = seedFrac * 360f + i * 67f;
                s.Origin = baseOrigin + fwd * (secondary ? -0.06f : 0.10f);
                s.Direction = fwd;
                s.TravelDistance = (secondary ? 0.28f : 0.58f) * burstScale;
                s.BaseRotation = (secondary ? secondaryRot : primaryRot) * Quaternion.AngleAxis(s.RollDeg, Vector3.forward);
                s.HiColor = paperColor;
                s.LoColor = coolShadow;
                s.RimColor = hotRim;
            }

            // 2. Six Irregular Radial Smoke Wisps fanning around the impact plane with punch-axis bias (Mode 1)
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
                s.Delay = (i % 3) * 0.012f;
                s.Life = (0.24f + (i % 3) * 0.036f) * Mathf.Lerp(0.92f, 1.10f, clampedInt - 0.5f);
                s.Size0 = (0.48f + (i % 2) * 0.12f) * burstScale;
                s.Size1 = (1.18f + (i % 3) * 0.20f) * burstScale;
                s.BaseAlpha = (i % 2 == 0) ? 0.62f : 0.48f;
                s.Seed = seed * 6.9f + smokeTriggerSeed * 17.3f + i * 9.7f;
                s.AspectStretch = 1.35f + (i % 2) * 0.28f;
                s.RollDeg = ang * Mathf.Rad2Deg;
                s.Origin = baseOrigin + radialOut * (0.26f * tgtScale);
                s.Direction = dir;
                s.TravelDistance = (1.25f + (i % 3) * 0.36f) * burstScale;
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
        /// Spawns target-coupled world-space release VFX: an impact-surface shock ring at
        /// <paramref name="contactWorldPos"/>, a staggered exit shockwave erupting out the far side of
        /// <paramref name="targetWorldPos"/> scaled to <paramref name="targetWorldRadius"/>, and 4
        /// procedurally varied curved pressure ribbons streaming along <paramref name="punchDir"/>.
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
            float sizeMul = Mathf.Lerp(0.88f, 1.38f, Mathf.InverseLerp(0.65f, 1.45f, clampedInt));
            float targetExitMul = Mathf.Clamp(tgtR * 0.95f, 0.75f, 2.35f);
            float seedFrac = Mathf.Repeat(Mathf.Abs(seed) * 0.6180339f + triggerSeed * 0.2718f, 1f);

            // 1. Ring 0: Contact-surface shock ring; Ring 1: Staggered target exit blowout ring!
            Quaternion ringRot = Quaternion.LookRotation(fwd, up);
            Vector3 exitOrigin = targetWorldPos + fwd * (tgtR * 0.72f);
            for (int i = 0; i < RingPoolCount; i++)
            {
                PressureRing r = rings[i];
                bool isExitRing = i == 1;
                r.Alive = true;
                r.Age = 0f;
                r.Delay = isExitRing ? 0.028f : 0f;
                r.Life = (isExitRing ? 0.24f : 0.21f) * Mathf.Lerp(0.92f, 1.12f, clampedInt - 0.5f);
                r.Size0 = isExitRing ? 0.52f * targetExitMul : 0.48f * sizeMul;
                r.Size1 = isExitRing ? 3.25f * targetExitMul * sizeMul : 3.10f * sizeMul;
                r.BaseAlpha = isExitRing ? 0.88f : 0.94f;
                r.Seed = seed * 5.7f + triggerSeed * 7.3f + i * 19.1f;
                r.HiColor = isExitRing ? Color.Lerp(paperColor, accentColor, 0.32f) : paperColor;
                r.LoColor = isExitRing ? Color.Lerp(rimColor, paperColor, 0.35f) : Color.Lerp(paperColor, rimColor, 0.25f);
                r.Position = isExitRing ? exitOrigin : (contactWorldPos + fwd * 0.08f);
                r.Rotation = ringRot * Quaternion.AngleAxis(i * 46f + seedFrac * 180f, Vector3.forward);
                r.ForwardDrift = fwd * (isExitRing ? 4.4f * clampedInt : 2.8f * clampedInt);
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
                    // Billboard irregular wisp facing camera while stretching strictly along screen-projected radial burst vector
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

            // Step & Render Slow, Deliberate Contact-Centered Circular Radial Pressure Waves (Mode 1)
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

                // Smooth, deliberate gradual expansion curve (Pow(u, 0.68)) so circular growth is visibly tracked
                float expand = Mathf.Pow(u, 0.68f);
                float diam = Mathf.Lerp(w.StartDiameter, w.EndDiameter, expand);
                w.LastProgress = u;
                w.LastDiameter = diam;

                if (!canDrawRings) continue;

                // Stay bright & legible through 62% of expansion, then dissipate gracefully
                float fadeIn = Smoothstep(0f, 0.06f, u);
                float fadeOut = 1f - Smoothstep(0.60f, 1f, u);
                float alpha = w.BaseAlpha * fadeIn * fadeOut;
                if (alpha <= 0.008f) continue;

                // Face strongly toward the orthographic camera (78%) blended with punch plane so the circular
                // silhouette reads cleanly from every attack direction while preserving 3D spatial grounding.
                Vector3 camFwd = activeCamera.transform.forward;
                Vector3 faceNormal = Vector3.Slerp(w.PunchDir, -camFwd, w.IsHarmonicEcho ? 0.56f : 0.78f);
                if (faceNormal.sqrMagnitude < 1e-4f) faceNormal = -camFwd;
                faceNormal.Normalize();
                Vector3 refUp = Mathf.Abs(Vector3.Dot(faceNormal, Vector3.up)) > 0.92f
                    ? activeCamera.transform.up
                    : Vector3.up;
                Quaternion rot = Quaternion.LookRotation(faceNormal, refUp) *
                                 Quaternion.AngleAxis(w.RollDeg + u * 22f, Vector3.forward);

                Matrix4x4 mtx = Matrix4x4.TRS(w.Origin, rot, new Vector3(diam, diam, 1f));
                w.Mpb.SetColor(HiColorId, w.HiColor);
                w.Mpb.SetColor(LoColorId, w.LoColor);
                w.Mpb.SetColor(RimColorId, w.RimColor);
                w.Mpb.SetFloat(AlphaId, alpha);
                w.Mpb.SetFloat(ProgressId, expand);
                w.Mpb.SetFloat(ThicknessId, w.Thickness);
                w.Mpb.SetFloat(SeedId, w.Seed);
                w.Mpb.SetFloat(ModeId, 1f);

                Graphics.DrawMesh(
                    unitQuad,
                    mtx,
                    ringMaterial,
                    renderLayer,
                    activeCamera,
                    0,
                    w.Mpb,
                    ShadowCastingMode.Off,
                    receiveShadows: false,
                    probeAnchor: null,
                    lightProbeUsage: LightProbeUsage.Off);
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
            if (unitQuad != null) SafeDestroy(unitQuad);
            if (ribbonMaterial != null) SafeDestroy(ribbonMaterial);
            if (ringMaterial != null) SafeDestroy(ringMaterial);
            if (smokeMaterial != null) SafeDestroy(smokeMaterial);
            unitQuad = null;
            ribbonMaterial = null;
            ringMaterial = null;
            smokeMaterial = null;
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
