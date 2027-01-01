using EtherealStar.Combat;
using UnityEngine;
using UnityEngine.Rendering;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Dedicated procedural 3D radial pressure-wind VFX for Niko's Nuke Punch.
    /// Completely independent from <see cref="StylizedWindRibbons"/> (ambient/aerial thin wind lines):
    /// builds broad, sculpted, twisting 3D white calligraphic wind bands inspired by anime impact
    /// shock-vortices that erupt from the confirmed fist contact point and couple dynamically to the
    /// struck boss/enemy's actual knockback displacement.
    ///
    /// Three coordinated layers (10 3D ribbon blades + 1 epicenter pressure vortex ring, zero GC):
    ///   - Layer 0 (1 Epicenter Vortex Ring): bright open-center white compression ring right at contact.
    ///   - Layer 1 (3 Hero Spiraling Pressure Swooshes): massive broad calligraphic white blades that
    ///     pinch narrow at contact and billow wide as they spiral radially outward around the target,
    ///     shearing along the boss's live knockback vector.
    ///   - Layer 2 (3 Compressed-Air Barrier Arcs): staggered overlapping medium-broad arcs wrapping
    ///     around the recoiling target's silhouette as Screen Impact clears, then breaking away.
    ///   - Layer 3 (3 Trailing Knockback Peel Ribbons): progressive world-space broad ribbons anchored
    ///     to the boss's live sliding flanks that leave stationary curled trails as the boss skids back.
    /// </summary>
    public sealed class CombatRadialWindVfx
    {
        private const int HeroSwooshCount = 3;
        private const int BarrierArcCount = 3;
        private const int PeelRibbonCount = 2;
        private const int RearBackblastCount = 4;
        private const int TotalRibbonSlots = HeroSwooshCount + BarrierArcCount + PeelRibbonCount + RearBackblastCount;
        private const int RibbonSegments = 36;
        private const int RibbonVertCount = (RibbonSegments + 1) * 2;
        private const int MaxPeelSamples = 28;
        private const int RenderQueue = 3013;

        private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
        private static readonly int EdgeShadowColorId = Shader.PropertyToID("_EdgeShadowColor");
        private static readonly int GlowColorId = Shader.PropertyToID("_GlowColor");
        private static readonly int HeadId = Shader.PropertyToID("_Head");
        private static readonly int TailId = Shader.PropertyToID("_Tail");
        private static readonly int ProgressId = Shader.PropertyToID("_Progress");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");
        private static readonly int CoreGlowId = Shader.PropertyToID("_CoreGlow");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");
        private static readonly int ModeId = Shader.PropertyToID("_Mode");

        private enum RibbonKind
        {
            HeroSpiral,
            BarrierWrap,
            KnockbackPeel,
            RearBackblast,
        }

        private sealed class ActiveBurst
        {
            public bool Active;
            public Transform TargetRoot;
            public ICombatImpactReceiver Receiver;
            public Vector3 ContactWorldPos;
            public Vector3 AttackerWorldPos;
            public Vector3 ContactLocalOffset;
            public Vector3 PunchDir;
            public Vector3 SurfaceNormal;
            public Vector3 TargetCenterOffset;
            public Vector3 InitTargetPos;
            public Vector3 LastTargetPos;
            public Vector3 CumulativeKnockback;
            public Vector3 LiveTargetVel;
            public float TargetRadius;
            public float Intensity;
            public float RearWindScale;
            public float Seed;
            public float BarrierRevealDelay;
            public float Age;
            public float MaxAge;
            public Color CoreColor;
            public Color ShadowColor;
            public Color GlowColor;
        }

        private sealed class EpicenterRing
        {
            public bool Alive;
            public float Age;
            public float Life;
            public float Size0;
            public float Size1;
            public float Seed;
            public float BaseOpacity;
            public Vector3 Origin;
            public Vector3 Forward;
            public float RollDeg;
            public MaterialPropertyBlock Mpb;
        }

        private sealed class PressureBladeSlot
        {
            public bool Alive;
            public RibbonKind Kind;
            public bool IsDrawing;
            public float Age;
            public float Delay;
            public float DrawDuration;
            public float Life;
            public float BaseAngleRad;
            public float SpiralSweepRad;
            public float StartRadius;
            public float EndRadius;
            public float ForwardReach;
            public float WidthMin;
            public float WidthPeak;
            public float WidthTip;
            public float TwistTurns;
            public float SpinDir;
            public float VerticalTilt;
            public float BaseOpacity;
            public float Seed;
            public float CoreGlow;
            public Color CoreColor;
            public Color ShadowColor;
            public Color GlowColor;

            // Progressive world-space trail state for KnockbackPeel ribbons
            public Vector3 TipPos;
            public Vector3 TipVel;
            public Vector3 DriftVel;
            public int SampleCount;
            public float TotalArcLen;
            public Vector3[] SamplePts;
            public float[] SampleCumul;

            public Mesh Mesh;
            public Vector3[] Verts;
            public Color[] Colors;
            public MaterialPropertyBlock Mpb;
        }

        private readonly PressureBladeSlot[] slots = new PressureBladeSlot[TotalRibbonSlots];
        private readonly EpicenterRing ring = new() { Mpb = new MaterialPropertyBlock() };
        private readonly ActiveBurst burst = new();
        private Mesh unitQuad;
        private Material ribbonMaterial;
        private bool disposed;
        private int triggerCount;
        private float peakSampledBladeWidth;
        private float lastSampledTargetSpeed;
        private float maxForwardExtentAlongPunch;
        private float maxRearExtentBehindAttacker;

        public int ActiveRibbonCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] != null && slots[i].Alive) c++;
                }
                return c;
            }
        }

        public int ActiveForwardWindCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < slots.Length; i++)
                {
                    PressureBladeSlot s = slots[i];
                    if (s != null && s.Alive && s.Kind != RibbonKind.RearBackblast) c++;
                }
                return c;
            }
        }

        public int ActiveRearWindCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < slots.Length; i++)
                {
                    PressureBladeSlot s = slots[i];
                    if (s != null && s.Alive && s.Kind == RibbonKind.RearBackblast) c++;
                }
                return c;
            }
        }

        public int VisibleRibbonCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < slots.Length; i++)
                {
                    PressureBladeSlot s = slots[i];
                    if (s == null || !s.Alive || s.Age < s.Delay) continue;
                    if (s.Kind == RibbonKind.KnockbackPeel && s.SampleCount < 2) continue;
                    c++;
                }
                return c;
            }
        }

        public int DrawingBarrierOrPeelCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < slots.Length; i++)
                {
                    PressureBladeSlot s = slots[i];
                    if (s == null || !s.Alive || s.Kind == RibbonKind.HeroSpiral) continue;
                    if (s.Age >= s.Delay && s.IsDrawing) c++;
                }
                return c;
            }
        }

        public bool HasActiveRing => ring.Alive;
        public bool HasActiveEffects => ring.Alive || ActiveRibbonCount > 0;
        public int EstimatedDrawCalls => (ring.Alive ? 1 : 0) + VisibleRibbonCount;
        public float PeakSampledBladeWidth => peakSampledBladeWidth;
        public float LastSampledTargetSpeed => lastSampledTargetSpeed;
        public float MaxForwardExtentAlongPunch => maxForwardExtentAlongPunch;
        public float MaxRearExtentBehindAttacker => maxRearExtentBehindAttacker;

        public CombatRadialWindVfx()
        {
            for (int i = 0; i < TotalRibbonSlots; i++)
            {
                slots[i] = CreateBladeSlot(i);
            }
            unitQuad = BuildUnitQuad();
            EnsureMaterial();
        }

        public float GetMaxPeelArcLength()
        {
            float maxLen = 0f;
            for (int i = 0; i < slots.Length; i++)
            {
                PressureBladeSlot s = slots[i];
                if (s != null && s.Alive && s.Kind == RibbonKind.KnockbackPeel && s.TotalArcLen > maxLen)
                {
                    maxLen = s.TotalArcLen;
                }
            }
            return maxLen;
        }

        /// <summary>
        /// Fires a coherent bilateral 3D pressure-wind eruption anchored at the confirmed punch contact
        /// point: broad sweeping ribbons around contact, forward barrier &amp; knockback peel ribbons
        /// extending past the boss (+punchDir), AND sweeping rear backblast ribbons rushing backward
        /// behind Niko (-punchDir) so both sides of the collision visibly displace the surrounding air.
        /// </summary>
        public void TriggerRadialBurst(
            Transform targetRoot,
            ICombatImpactReceiver targetReceiver,
            Vector3 contactWorldPos,
            Vector3 surfaceNormal,
            Vector3 punchDir,
            Vector3 targetCenterWorld,
            float targetWorldRadius,
            float intensity,
            float seed,
            Color paperColor,
            Color accentColor,
            Color rimColor,
            float barrierRevealDelaySec = 0.11f,
            Vector3? attackerWorldPos = null,
            bool includeRearBackblast = true,
            float rearWindScale = 1f,
            bool includeFastEpicenterRing = false)
        {
            if (disposed) return;
            EnsureMaterial();
            triggerCount++;
            peakSampledBladeWidth = 0f;
            lastSampledTargetSpeed = 0f;
            maxForwardExtentAlongPunch = 0f;
            maxRearExtentBehindAttacker = 0f;

            Vector3 fwd = punchDir.sqrMagnitude > 1e-4f ? punchDir.normalized : Vector3.forward;
            Vector3 normal = surfaceNormal.sqrMagnitude > 1e-4f ? surfaceNormal.normalized : -fwd;
            Vector3 resolvedAttackerPos = attackerWorldPos.HasValue
                ? attackerWorldPos.Value
                : (contactWorldPos - fwd * 1.15f);
            float clampedInt = Mathf.Clamp(intensity, 0.70f, 1.60f);
            float radius = Mathf.Clamp(targetWorldRadius, 0.45f, 3.80f);
            float sizeScale = Mathf.Lerp(0.78f, 1.42f, Mathf.InverseLerp(0.55f, 2.20f, radius)) *
                              Mathf.Lerp(0.90f, 1.24f, Mathf.InverseLerp(0.70f, 1.50f, clampedInt));
            float clampedRearScale = Mathf.Clamp(rearWindScale, 0.35f, 1.65f);
            float revealDelay = Mathf.Clamp(barrierRevealDelaySec, 0.04f, 0.30f);
            Vector3 initTargetPos = targetRoot != null ? targetRoot.position : (targetCenterWorld - Vector3.up * radius);

            Color pureWindWhite = Color.Lerp(Color.white, paperColor, 0.25f);
            Color coolAirShadow = new Color(0.79f, 0.88f, 0.98f, 1f);
            Color ignitionGlow = Color.Lerp(new Color(0.95f, 1.0f, 0.74f, 1f), rimColor, 0.22f);

            burst.Active = true;
            burst.TargetRoot = targetRoot;
            burst.Receiver = targetReceiver;
            burst.ContactWorldPos = contactWorldPos;
            burst.AttackerWorldPos = resolvedAttackerPos;
            burst.ContactLocalOffset = contactWorldPos - initTargetPos;
            burst.PunchDir = fwd;
            burst.SurfaceNormal = normal;
            burst.TargetCenterOffset = targetCenterWorld - initTargetPos;
            burst.InitTargetPos = initTargetPos;
            burst.LastTargetPos = initTargetPos;
            burst.CumulativeKnockback = Vector3.zero;
            burst.LiveTargetVel = targetReceiver != null ? targetReceiver.CurrentImpactVelocity : Vector3.zero;
            burst.TargetRadius = radius;
            burst.Intensity = clampedInt;
            burst.RearWindScale = clampedRearScale;
            burst.Seed = seed;
            burst.BarrierRevealDelay = revealDelay;
            burst.Age = 0f;
            burst.MaxAge = revealDelay + 0.78f;
            burst.CoreColor = pureWindWhite;
            burst.ShadowColor = coolAirShadow;
            burst.GlowColor = ignitionGlow;

            ClearAllSlots();

            float seedFrac = Mathf.Repeat(Mathf.Abs(seed) * 0.6180339f + triggerCount * 0.371f, 1f);
            float spinParity = (triggerCount % 2 == 0) ? 1f : -1f;

            // Layer 0 (Optional legacy fast epicenter ring — disabled by default when the dedicated slow circular
            // radial pressure wave owns the impact shock ring cleanly)
            ring.Alive = includeFastEpicenterRing;
            if (includeFastEpicenterRing)
            {
                ring.Age = 0f;
                ring.Life = 0.21f;
                ring.Size0 = 0.42f * sizeScale;
                ring.Size1 = 2.65f * sizeScale;
                ring.Seed = seed * 3.7f + triggerCount * 5.1f;
                ring.BaseOpacity = 0.94f;
                ring.Origin = contactWorldPos + normal * 0.12f;
                ring.Forward = fwd;
                ring.RollDeg = seedFrac * 360f;
            }

            // Layer 1: 3 Contact Epicenter Spiraling Pressure Swooshes (broad calligraphic blades radiating around contact)
            float[] heroAnglesDeg = { -22f, 108f, 232f };
            float[] heroDelays = { 0.025f, 0.042f, 0.062f };
            float[] heroWidths = { 1.38f, 1.12f, 0.90f };
            float[] heroSweepsDeg = { 155f, 138f, 175f };
            float[] heroOpacities = { 0.92f, 0.84f, 0.74f };

            for (int i = 0; i < HeroSwooshCount; i++)
            {
                PressureBladeSlot s = slots[i];
                s.Alive = true;
                s.Kind = RibbonKind.HeroSpiral;
                s.IsDrawing = true;
                s.Age = 0f;
                s.Delay = heroDelays[i];
                s.DrawDuration = 0.19f + i * 0.025f;
                s.Life = 0.46f + i * 0.045f;
                s.BaseAngleRad = (heroAnglesDeg[i] + (seedFrac - 0.5f) * 34f) * Mathf.Deg2Rad;
                s.SpiralSweepRad = heroSweepsDeg[i] * Mathf.Deg2Rad * spinParity;
                s.StartRadius = 0.16f * sizeScale;
                s.EndRadius = (2.85f + i * 0.48f) * sizeScale;
                s.ForwardReach = (1.65f + i * 0.35f) * sizeScale;
                s.WidthMin = 0.07f * sizeScale;
                s.WidthPeak = heroWidths[i] * sizeScale;
                s.WidthTip = 0.16f * sizeScale;
                s.TwistTurns = (0.36f + i * 0.10f) * spinParity;
                s.SpinDir = spinParity;
                s.VerticalTilt = (i == 0 ? 0.18f : (i == 1 ? -0.14f : 0.32f));
                s.BaseOpacity = heroOpacities[i];
                s.Seed = seed * 4.3f + i * 13.7f;
                s.CoreGlow = i == 0 ? 1.00f : 0.68f;
                s.CoreColor = pureWindWhite;
                s.ShadowColor = coolAirShadow;
                s.GlowColor = ignitionGlow;
                s.SampleCount = 0;
                s.TotalArcLen = 0f;
            }

            // Layer 2: 3 Forward Boss-Side Compressed-Air Barrier Arcs (wrapping recoiling target silhouette)
            float[] barrierAnglesDeg = { -78f, 64f, 198f };
            float[] barrierDelays = { 0.000f, 0.032f, 0.068f };
            float[] barrierWidths = { 0.84f, 0.70f, 0.56f };
            float[] barrierOpacities = { 0.82f, 0.74f, 0.64f };

            for (int i = 0; i < BarrierArcCount; i++)
            {
                PressureBladeSlot s = slots[HeroSwooshCount + i];
                s.Alive = true;
                s.Kind = RibbonKind.BarrierWrap;
                s.IsDrawing = false;
                s.Age = 0f;
                s.Delay = revealDelay + barrierDelays[i];
                s.DrawDuration = 0.20f + i * 0.028f;
                s.Life = 0.48f + i * 0.050f;
                s.BaseAngleRad = (barrierAnglesDeg[i] + (seedFrac - 0.5f) * 28f) * Mathf.Deg2Rad;
                s.SpiralSweepRad = (195f + i * 25f) * Mathf.Deg2Rad * -spinParity;
                s.StartRadius = radius * 1.06f + 0.16f;
                s.EndRadius = radius * (1.72f + i * 0.22f) + 0.55f * sizeScale;
                s.ForwardReach = (2.25f + i * 0.45f) * sizeScale;
                s.WidthMin = 0.10f * sizeScale;
                s.WidthPeak = barrierWidths[i] * sizeScale;
                s.WidthTip = 0.09f * sizeScale;
                s.TwistTurns = (0.45f + i * 0.12f) * -spinParity;
                s.SpinDir = -spinParity;
                s.VerticalTilt = i == 0 ? 0.22f : (i == 1 ? -0.18f : 0.36f);
                s.BaseOpacity = barrierOpacities[i];
                s.Seed = seed * 6.1f + i * 19.3f + 30f;
                s.CoreGlow = 0.35f;
                s.CoreColor = pureWindWhite;
                s.ShadowColor = Color.Lerp(coolAirShadow, rimColor, 0.14f);
                s.GlowColor = Color.Lerp(ignitionGlow, accentColor, 0.16f);
                s.SampleCount = 0;
                s.TotalArcLen = 0f;
            }

            // Layer 3: 2 Progressive Boss-Side Knockback Peel Ribbons (anchored to live skidding boss flanks)
            float[] peelAnglesDeg = { -68f, 68f };
            float[] peelDelays = { 0.060f, 0.115f };
            float[] peelWidths = { 0.62f, 0.52f };

            for (int i = 0; i < PeelRibbonCount; i++)
            {
                PressureBladeSlot s = slots[HeroSwooshCount + BarrierArcCount + i];
                s.Alive = true;
                s.Kind = RibbonKind.KnockbackPeel;
                s.IsDrawing = false;
                s.Age = 0f;
                s.Delay = revealDelay + peelDelays[i];
                s.DrawDuration = 0.26f + i * 0.035f;
                s.Life = 0.58f + i * 0.055f;
                s.BaseAngleRad = (peelAnglesDeg[i] + (seedFrac - 0.5f) * 20f) * Mathf.Deg2Rad;
                s.SpiralSweepRad = 0f;
                s.StartRadius = radius * 1.08f + 0.12f;
                s.EndRadius = radius * 1.45f + 0.40f;
                s.ForwardReach = 5.6f * clampedInt;
                s.WidthMin = 0.06f * sizeScale;
                s.WidthPeak = peelWidths[i] * sizeScale;
                s.WidthTip = 0.08f * sizeScale;
                s.TwistTurns = 0.25f * ((i % 2 == 0) ? 1f : -1f);
                s.SpinDir = (i % 2 == 0) ? 1f : -1f;
                s.VerticalTilt = i == 0 ? 0.24f : 0.08f;
                s.BaseOpacity = i == 0 ? 0.84f : 0.74f;
                s.Seed = seed * 7.9f + i * 23.1f + 70f;
                s.CoreGlow = 0.22f;
                s.CoreColor = pureWindWhite;
                s.ShadowColor = coolAirShadow;
                s.GlowColor = ignitionGlow;
                s.SampleCount = 0;
                s.TotalArcLen = 0f;
            }

            // Layer 4: 4 Bilateral Rear Backblast Wind Ribbons (bursting from the same impact corridor BACKWARD
            // along -punchDir, parting cleanly around Niko's flanks/shoulders and flaring out behind him!)
            if (includeRearBackblast)
            {
                float[] rearAnglesDeg = { 162f, 18f, 88f, -112f };
                float[] rearDelays = { 0.000f, 0.022f, 0.048f, 0.072f };
                float[] rearWidths = { 0.96f, 0.84f, 0.72f, 0.60f };
                float[] rearReaches = { 6.2f, 5.8f, 5.4f, 4.8f };
                float[] rearSpreads = { 2.55f, 2.35f, 2.05f, 1.90f };
                float[] rearOpacities = { 0.88f, 0.82f, 0.76f, 0.68f };
                float rearBaseDelay = revealDelay * 0.68f;

                for (int i = 0; i < RearBackblastCount; i++)
                {
                    PressureBladeSlot s = slots[HeroSwooshCount + BarrierArcCount + PeelRibbonCount + i];
                    float sign = (i % 2 == 0) ? 1f : -1f;
                    s.Alive = true;
                    s.Kind = RibbonKind.RearBackblast;
                    s.IsDrawing = false;
                    s.Age = 0f;
                    s.Delay = rearBaseDelay + rearDelays[i];
                    s.DrawDuration = 0.22f + i * 0.024f;
                    s.Life = 0.54f + i * 0.042f;
                    s.BaseAngleRad = (rearAnglesDeg[i] + (seedFrac - 0.5f) * 24f) * Mathf.Deg2Rad;
                    s.SpiralSweepRad = (48f + i * 14f) * Mathf.Deg2Rad * sign * spinParity;
                    s.StartRadius = 0.34f * sizeScale;
                    s.EndRadius = rearSpreads[i] * sizeScale * clampedRearScale;
                    s.ForwardReach = rearReaches[i] * Mathf.Lerp(0.88f, 1.25f, clampedInt - 0.5f) * clampedRearScale;
                    s.WidthMin = 0.08f * sizeScale * clampedRearScale;
                    s.WidthPeak = rearWidths[i] * sizeScale * clampedRearScale;
                    s.WidthTip = 0.10f * sizeScale * clampedRearScale;
                    s.TwistTurns = (0.34f + i * 0.08f) * sign;
                    s.SpinDir = sign * spinParity;
                    s.VerticalTilt = i == 2 ? 0.55f : (i == 3 ? -0.14f : (0.16f * sign));
                    s.BaseOpacity = rearOpacities[i];
                    s.Seed = seed * 9.3f + i * 29.7f + 120f;
                    s.CoreGlow = i < 2 ? 0.52f : 0.30f;
                    s.CoreColor = pureWindWhite;
                    s.ShadowColor = Color.Lerp(coolAirShadow, rimColor, 0.12f);
                    s.GlowColor = ignitionGlow;
                    s.SampleCount = 0;
                    s.TotalArcLen = 0f;
                }
            }
        }

        public void TickAndRender(float dt, Camera activeCamera, int renderLayer)
        {
            if (disposed || dt < 0f) return;

            Vector3 targetPos = burst.LastTargetPos;
            Vector3 deltaTargetPos = Vector3.zero;
            Vector3 liveVel = Vector3.zero;
            float liveRecoil01 = 0f;

            if (burst.Active)
            {
                burst.Age += dt;
                if (burst.TargetRoot != null)
                {
                    targetPos = burst.TargetRoot.position;
                    deltaTargetPos = targetPos - burst.LastTargetPos;
                    burst.LastTargetPos = targetPos;
                    burst.CumulativeKnockback = targetPos - burst.InitTargetPos;
                }

                if (burst.Receiver != null)
                {
                    liveVel = burst.Receiver.CurrentImpactVelocity;
                    liveRecoil01 = burst.Receiver.CurrentRecoilIntensity01;
                }
                else if (dt > 1e-4f)
                {
                    liveVel = Vector3.ClampMagnitude(deltaTargetPos / dt, 26f);
                    liveRecoil01 = Mathf.Clamp01(1f - burst.Age / Mathf.Max(0.15f, burst.MaxAge));
                }

                burst.LiveTargetVel = Vector3.Lerp(burst.LiveTargetVel, liveVel, 1f - Mathf.Exp(-18f * Mathf.Max(0f, dt)));
                lastSampledTargetSpeed = Mathf.Max(lastSampledTargetSpeed, liveVel.magnitude);

                if (burst.Age >= burst.MaxAge + 0.45f)
                {
                    burst.Active = false;
                }
            }

            Vector3 fwd = burst.PunchDir.sqrMagnitude > 1e-4f ? burst.PunchDir : Vector3.forward;
            Vector3 camFwd = activeCamera != null ? activeCamera.transform.forward : new Vector3(0f, -0.7f, 0.7f).normalized;
            Vector3 orthoSide = Vector3.Cross(Vector3.up, fwd);
            if (orthoSide.sqrMagnitude < 1e-4f) orthoSide = Vector3.right;
            orthoSide.Normalize();
            Vector3 orthoUp = Vector3.Cross(fwd, orthoSide).normalized;
            if (orthoUp.y < 0f) orthoUp = -orthoUp;

            Vector3 liveTargetCenter = targetPos + burst.TargetCenterOffset;
            bool canDraw = activeCamera != null && ribbonMaterial != null;

            // 1. Step & Render Epicenter Pressure Vortex Ring
            if (ring.Alive)
            {
                ring.Age += dt;
                float u = ring.Age / Mathf.Max(0.05f, ring.Life);
                if (u >= 1f)
                {
                    ring.Alive = false;
                }
                else if (canDraw && unitQuad != null)
                {
                    float ease = EaseOutQuart(u);
                    float size = Mathf.Lerp(ring.Size0, ring.Size1, ease);
                    // Tilt slightly toward the orthographic camera so the white compression torus reads clearly from 45 deg
                    Vector3 faceDir = Vector3.Lerp(ring.Forward, -camFwd, 0.34f).normalized;
                    Vector3 ringUp = Vector3.Cross(faceDir, orthoSide);
                    if (ringUp.sqrMagnitude < 1e-4f) ringUp = Vector3.up;
                    Quaternion rot = Quaternion.LookRotation(faceDir, ringUp.normalized) *
                                     Quaternion.AngleAxis(ring.RollDeg + u * 85f, Vector3.forward);
                    Vector3 pos = ring.Origin + ring.Forward * (0.28f * ease) + burst.CumulativeKnockback * 0.12f;

                    ring.Mpb.SetColor(CoreColorId, burst.CoreColor);
                    ring.Mpb.SetColor(EdgeShadowColorId, burst.ShadowColor);
                    ring.Mpb.SetColor(GlowColorId, burst.GlowColor);
                    ring.Mpb.SetFloat(ProgressId, u);
                    ring.Mpb.SetFloat(OpacityId, ring.BaseOpacity * (1f - Smoothstep(0.55f, 1f, u)));
                    ring.Mpb.SetFloat(DissolveId, Smoothstep(0.45f, 1f, u));
                    ring.Mpb.SetFloat(CoreGlowId, 1.15f * (1f - u));
                    ring.Mpb.SetFloat(SeedId, ring.Seed);
                    ring.Mpb.SetFloat(ModeId, 1f);

                    Graphics.DrawMesh(
                        unitQuad,
                        Matrix4x4.TRS(pos, rot, new Vector3(size, size, 1f)),
                        ribbonMaterial,
                        renderLayer,
                        activeCamera,
                        0,
                        ring.Mpb,
                        ShadowCastingMode.Off,
                        receiveShadows: false,
                        probeAnchor: null,
                        lightProbeUsage: LightProbeUsage.Off);
                }
            }

            // 2. Step & Render all 3D Sculpted Radial Pressure Blades
            bool anyLive = ring.Alive;
            for (int i = 0; i < slots.Length; i++)
            {
                PressureBladeSlot s = slots[i];
                if (s == null || !s.Alive) continue;

                s.Age += dt;
                if (s.Age < s.Delay)
                {
                    anyLive = true;
                    continue;
                }

                float localAge = s.Age - s.Delay;
                float u = localAge / Mathf.Max(0.08f, s.Life);
                if (u >= 1f)
                {
                    s.Alive = false;
                    s.IsDrawing = false;
                    continue;
                }

                anyLive = true;
                float drawFrac = Mathf.Clamp01(localAge / Mathf.Max(0.05f, s.DrawDuration));

                if (s.Kind == RibbonKind.KnockbackPeel)
                {
                    if (!s.IsDrawing && s.SampleCount == 0)
                    {
                        InitializePeelSlot(s, targetPos, liveTargetCenter, fwd, orthoSide, orthoUp, liveVel);
                        s.IsDrawing = true;
                    }
                    if (s.IsDrawing)
                    {
                        StepPeelSlot(s, dt, drawFrac, deltaTargetPos, fwd, orthoSide, orthoUp, liveVel, liveRecoil01);
                        if (localAge >= s.DrawDuration || s.SampleCount >= MaxPeelSamples)
                        {
                            s.IsDrawing = false;
                        }
                    }
                    if (s.SampleCount < 2) continue;
                    RebuildPeelBladeMesh(s, liveTargetCenter, camFwd, u);
                }
                else if (s.Kind == RibbonKind.RearBackblast)
                {
                    s.IsDrawing = localAge < s.DrawDuration;
                    RebuildRearBackblastMesh(s, u, fwd, orthoSide, orthoUp, camFwd);
                }
                else
                {
                    s.IsDrawing = localAge < s.DrawDuration;
                    RebuildSpiralBladeMesh(s, u, liveTargetCenter, fwd, orthoSide, orthoUp, camFwd);
                }

                if (!canDraw) continue;

                float head = EaseOutCubic(Mathf.Clamp01(drawFrac * 1.18f));
                float tail = s.Kind == RibbonKind.HeroSpiral
                    ? Smoothstep(0.28f, 0.96f, u)
                    : Smoothstep(0.36f, 0.98f, u);
                if (head - tail <= 0.015f) continue;

                float dissolve = Smoothstep(0.46f, 1.0f, u);
                float opacity = s.BaseOpacity * (1f - Smoothstep(0.68f, 1.0f, u));

                s.Mpb.SetColor(CoreColorId, s.CoreColor);
                s.Mpb.SetColor(EdgeShadowColorId, s.ShadowColor);
                s.Mpb.SetColor(GlowColorId, s.GlowColor);
                s.Mpb.SetFloat(HeadId, head);
                s.Mpb.SetFloat(TailId, tail);
                s.Mpb.SetFloat(ProgressId, u);
                s.Mpb.SetFloat(OpacityId, opacity);
                s.Mpb.SetFloat(DissolveId, dissolve);
                s.Mpb.SetFloat(CoreGlowId, s.CoreGlow * (1f - Smoothstep(0f, 0.55f, u)));
                s.Mpb.SetFloat(SeedId, s.Seed);
                s.Mpb.SetFloat(ModeId, 0f);

                Graphics.DrawMesh(
                    s.Mesh,
                    Matrix4x4.identity,
                    ribbonMaterial,
                    renderLayer,
                    activeCamera,
                    0,
                    s.Mpb,
                    ShadowCastingMode.Off,
                    receiveShadows: false,
                    probeAnchor: null,
                    lightProbeUsage: LightProbeUsage.Off);
            }

            if (!anyLive && burst.Active && burst.Age > burst.BarrierRevealDelay + 0.25f)
            {
                burst.Active = false;
            }
        }

        public void ClearAll()
        {
            burst.Active = false;
            burst.TargetRoot = null;
            burst.Receiver = null;
            ring.Alive = false;
            ClearAllSlots();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ClearAll();
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i]?.Mesh != null) SafeDestroy(slots[i].Mesh);
            }
            if (unitQuad != null) SafeDestroy(unitQuad);
            unitQuad = null;
            if (ribbonMaterial != null) SafeDestroy(ribbonMaterial);
            ribbonMaterial = null;
        }

        private void RebuildSpiralBladeMesh(
            PressureBladeSlot s,
            float u,
            Vector3 liveTargetCenter,
            Vector3 fwd,
            Vector3 side,
            Vector3 up,
            Vector3 camFwd)
        {
            bool isHero = s.Kind == RibbonKind.HeroSpiral;
            float expand = EaseOutQuart(u);
            float knockMag = burst.CumulativeKnockback.magnitude;
            Vector3 knockDir = knockMag > 0.05f ? (burst.CumulativeKnockback / knockMag) : fwd;
            float velStretch = Mathf.Clamp(burst.LiveTargetVel.magnitude * 0.14f, 0f, 2.4f);

            // Hero swooshes anchor right at the punch contact epicenter; Barrier wraps track the recoiling target!
            Vector3 baseOrigin = isHero
                ? (burst.ContactWorldPos + burst.SurfaceNormal * 0.10f + burst.CumulativeKnockback * (0.14f * expand))
                : (liveTargetCenter - fwd * (burst.TargetRadius * 0.25f));

            // Tilt spiral plane gently toward the orthographic camera so thick calligraphic blades NEVER edge-collapse
            Vector3 planeNormal = Vector3.Lerp(fwd, -camFwd, isHero ? 0.30f : 0.20f).normalized;
            Vector3 pSide = Vector3.Cross(Vector3.up, planeNormal);
            if (pSide.sqrMagnitude < 1e-4f) pSide = side;
            pSide.Normalize();
            Vector3 pUp = Vector3.Cross(planeNormal, pSide).normalized;
            if (pUp.y < 0f) pUp = -pUp;

            float rotSpin = s.SpinDir * expand * (isHero ? 1.15f : 1.55f);

            for (int i = 0; i <= RibbonSegments; i++)
            {
                float t = i / (float)RibbonSegments;
                float angle = s.BaseAngleRad + rotSpin + s.SpiralSweepRad * Mathf.Pow(t, isHero ? 0.88f : 1.0f);
                Vector3 radial = pSide * Mathf.Cos(angle) + pUp * Mathf.Sin(angle);
                Vector3 tangent = (-pSide * Mathf.Sin(angle) + pUp * Mathf.Cos(angle)) * s.SpinDir;

                // Logarithmic radial expansion: pinched tightly near contact, sweeping huge outward as u advances
                float rStart = s.StartRadius * Mathf.Lerp(0.8f, 1.8f, expand);
                float rEnd = s.EndRadius * Mathf.Lerp(0.62f, 1.32f, expand);
                float r = Mathf.Lerp(rStart, rEnd, Mathf.Pow(t, isHero ? 1.12f : 0.92f));

                // Conical forward surge coupled directly to boss knockback displacement + velocity!
                float fwdCurve = isHero
                    ? Mathf.Lerp(-0.12f, s.ForwardReach, t * t) + (knockMag * 0.24f + velStretch * 0.55f) * t * t
                    : Mathf.Lerp(-burst.TargetRadius * 0.4f, s.ForwardReach + velStretch * 0.65f, Mathf.Pow(t, 1.18f));
                float vertLift = Mathf.Sin(t * Mathf.PI) * s.VerticalTilt * r * 0.45f;

                Vector3 center = baseOrigin
                               + radial * r
                               + fwd * fwdCurve
                               + knockDir * (knockMag * (isHero ? 0.16f : 0.08f) * t)
                               + Vector3.up * vertLift;

                float alongPunch = Vector3.Dot(center - burst.ContactWorldPos, fwd);
                if (alongPunch > maxForwardExtentAlongPunch) maxForwardExtentAlongPunch = alongPunch;
                if (-alongPunch > maxRearExtentBehindAttacker) maxRearExtentBehindAttacker = -alongPunch;

                // True 3D sculpted variable ribbon width (pinched at contact -> billowing calligraphic middle -> tapered tip!)
                float widthProfile = Mathf.Sin(Mathf.Pow(t, 0.72f) * Mathf.PI);
                float bladeW = Mathf.Lerp(s.WidthMin, s.WidthPeak, Mathf.Clamp01(widthProfile * 1.12f)) *
                               Mathf.Lerp(0.88f, 1.16f, expand);
                if (t > 0.75f)
                {
                    bladeW = Mathf.Lerp(bladeW, s.WidthTip, Smoothstep(0.75f, 1.0f, t));
                }
                peakSampledBladeWidth = Mathf.Max(peakSampledBladeWidth, bladeW);

                // Sculpted 3D ribbon cross-axis: blend radial/view-facing with organic twist so every arc catches anime foreshortening
                Vector3 viewCross = Vector3.Cross(tangent + fwd * 0.35f, camFwd);
                if (viewCross.sqrMagnitude < 1e-4f) viewCross = radial;
                viewCross.Normalize();

                float twistAngle = t * s.TwistTurns * Mathf.PI * 2f + u * 1.4f * s.SpinDir;
                Vector3 twistedNormal = (radial * Mathf.Cos(twistAngle) + planeNormal * Mathf.Sin(twistAngle)).normalized;
                Vector3 ribbonAxis = Vector3.Lerp(twistedNormal, viewCross, 0.56f).normalized;

                float halfW = bladeW * 0.5f;
                s.Verts[i * 2] = center - ribbonAxis * halfW;
                s.Verts[i * 2 + 1] = center + ribbonAxis * halfW;

                float edgeAlpha = Mathf.Clamp01(0.45f + widthProfile * 0.55f);
                s.Colors[i * 2] = new Color(1f, 1f, 1f, edgeAlpha);
                s.Colors[i * 2 + 1] = new Color(1f, 1f, 1f, 1f);
            }

            s.Mesh.vertices = s.Verts;
            s.Mesh.colors = s.Colors;
            s.Mesh.bounds = new Bounds(baseOrigin, Vector3.one * 34f);
        }

        private void RebuildRearBackblastMesh(
            PressureBladeSlot s,
            float u,
            Vector3 fwd,
            Vector3 side,
            Vector3 up,
            Vector3 camFwd)
        {
            float expand = EaseOutCubic(u);
            Vector3 backDir = -fwd;
            // Originate right at the collision corridor and part cleanly around Niko's flanks/shoulders
            Vector3 baseOrigin = Vector3.Lerp(burst.ContactWorldPos, burst.AttackerWorldPos, 0.20f);
            float floorMinY = Mathf.Min(burst.ContactWorldPos.y, burst.AttackerWorldPos.y) - 0.70f;

            for (int i = 0; i <= RibbonSegments; i++)
            {
                float t = i / (float)RibbonSegments;
                float angle = s.BaseAngleRad + s.SpiralSweepRad * Mathf.Pow(t, 0.90f) + s.SpinDir * expand * 0.45f;
                Vector3 radialOut = side * Mathf.Cos(angle) + up * Mathf.Sin(angle);
                Vector3 tangentDir = (-side * Mathf.Sin(angle) + up * Mathf.Cos(angle)) * s.SpinDir;

                // Clear Niko's body cleanly in the first third (0.55m+ flank bend), then flare wide behind him!
                float flankClear = Mathf.Sin(Mathf.Clamp01(t * 1.45f) * Mathf.PI) * 0.58f;
                float radialR = Mathf.Lerp(s.StartRadius, s.EndRadius * Mathf.Lerp(0.72f, 1.24f, expand), Mathf.Pow(t, 0.85f)) + flankClear;
                float backDist = Mathf.Lerp(0.05f, s.ForwardReach * Mathf.Lerp(0.60f, 1.18f, expand), Mathf.Pow(t, 1.04f));
                float curlLat = Mathf.Sin(t * Mathf.PI * 1.15f + s.Seed) * 0.48f * s.SpinDir * t;
                float vertArch = Mathf.Sin(t * Mathf.PI * 0.90f) * s.VerticalTilt * (0.65f + backDist * 0.16f);

                Vector3 center = baseOrigin
                               + backDir * backDist
                               + radialOut * radialR
                               + side * curlLat
                               + Vector3.up * vertArch;
                if (center.y < floorMinY) center.y = floorMinY;

                float rearExtent = Vector3.Dot(center - burst.ContactWorldPos, backDir);
                if (rearExtent > maxRearExtentBehindAttacker) maxRearExtentBehindAttacker = rearExtent;

                float widthProfile = Mathf.Sin(Mathf.Pow(t, 0.70f) * Mathf.PI);
                float bladeW = Mathf.Lerp(s.WidthMin, s.WidthPeak, Mathf.Clamp01(widthProfile * 1.10f)) *
                               Mathf.Lerp(0.90f, 1.14f, expand);
                if (t > 0.76f)
                {
                    bladeW = Mathf.Lerp(bladeW, s.WidthTip, Smoothstep(0.76f, 1.0f, t));
                }
                peakSampledBladeWidth = Mathf.Max(peakSampledBladeWidth, bladeW);

                Vector3 streamTan = (backDir * 0.82f + radialOut * 0.36f + tangentDir * 0.22f).normalized;
                Vector3 viewCross = Vector3.Cross(streamTan, camFwd);
                if (viewCross.sqrMagnitude < 1e-4f) viewCross = radialOut;
                viewCross.Normalize();

                float twistAngle = t * s.TwistTurns * Mathf.PI * 2f + u * 1.2f * s.SpinDir;
                Vector3 twistedNormal = (radialOut * Mathf.Cos(twistAngle) + backDir * Mathf.Sin(twistAngle)).normalized;
                Vector3 ribbonAxis = Vector3.Lerp(twistedNormal, viewCross, 0.62f).normalized;

                float halfW = bladeW * 0.5f;
                s.Verts[i * 2] = center - ribbonAxis * halfW;
                s.Verts[i * 2 + 1] = center + ribbonAxis * halfW;

                float edgeAlpha = Mathf.Clamp01(0.42f + widthProfile * 0.58f);
                s.Colors[i * 2] = new Color(1f, 1f, 1f, edgeAlpha);
                s.Colors[i * 2 + 1] = new Color(1f, 1f, 1f, 1f);
            }

            s.Mesh.vertices = s.Verts;
            s.Mesh.colors = s.Colors;
            s.Mesh.bounds = new Bounds(baseOrigin + backDir * 3.0f, Vector3.one * 38f);
        }

        private void InitializePeelSlot(
            PressureBladeSlot s,
            Vector3 liveTargetPos,
            Vector3 liveTargetCenter,
            Vector3 fwd,
            Vector3 side,
            Vector3 up,
            Vector3 liveVel)
        {
            Vector3 ringOffset = (side * Mathf.Cos(s.BaseAngleRad) + up * Mathf.Sin(s.BaseAngleRad)) * s.StartRadius;
            Vector3 liveContact = liveTargetPos + burst.ContactLocalOffset;
            Vector3 anchor = Vector3.Lerp(liveContact, liveTargetCenter + ringOffset + fwd * (burst.TargetRadius * 0.20f), 0.78f);

            s.TipPos = anchor;
            s.TipVel = fwd * (s.ForwardReach * 0.85f) + liveVel * 0.65f;
            s.DriftVel = (ringOffset.normalized * 1.45f + fwd * 2.2f) * burst.Intensity;
            s.SamplePts[0] = anchor;
            s.SampleCumul[0] = 0f;
            s.SampleCount = 1;
            s.TotalArcLen = 0f;
        }

        private void StepPeelSlot(
            PressureBladeSlot s,
            float dt,
            float drawFrac,
            Vector3 deltaTargetPos,
            Vector3 fwd,
            Vector3 side,
            Vector3 up,
            Vector3 liveVel,
            float liveRecoil01)
        {
            Vector3 radialDir = (side * Mathf.Cos(s.BaseAngleRad) + up * Mathf.Sin(s.BaseAngleRad)).normalized;
            float curl = Mathf.Sin(drawFrac * Mathf.PI * 1.2f + s.Seed) * (0.75f + liveRecoil01 * 0.55f);
            Vector3 peelOut = (radialDir * 0.72f + up * s.VerticalTilt).normalized;

            Vector3 desiredVel = fwd * (s.ForwardReach * Mathf.Lerp(1.15f, 0.58f, drawFrac))
                               + peelOut * (s.ForwardReach * Mathf.Lerp(0.32f, 0.78f, drawFrac))
                               + side * (curl * 2.4f)
                               + liveVel * 0.96f;

            float damp = 1f - Mathf.Exp(-14f * Mathf.Max(0f, dt));
            s.TipVel = Vector3.Lerp(s.TipVel, desiredVel, damp);
            s.TipPos += s.TipVel * dt + deltaTargetPos * (0.28f * (1f - drawFrac));

            Vector3 prev = s.SamplePts[s.SampleCount - 1];
            float stepDist = Vector3.Distance(prev, s.TipPos);
            if (stepDist >= 0.14f && s.SampleCount < MaxPeelSamples)
            {
                s.TotalArcLen += stepDist;
                s.SamplePts[s.SampleCount] = s.TipPos;
                s.SampleCumul[s.SampleCount] = s.TotalArcLen;
                s.SampleCount++;
            }
            else if (s.SampleCount >= 2)
            {
                float tailDist = Vector3.Distance(s.SamplePts[s.SampleCount - 2], s.TipPos);
                s.TotalArcLen = s.SampleCumul[s.SampleCount - 2] + tailDist;
                s.SamplePts[s.SampleCount - 1] = s.TipPos;
                s.SampleCumul[s.SampleCount - 1] = s.TotalArcLen;
            }
        }

        private void RebuildPeelBladeMesh(PressureBladeSlot s, Vector3 boundsCenter, Vector3 camFwd, float u)
        {
            int count = s.SampleCount;
            if (count < 2) return;
            float totalLen = Mathf.Max(0.001f, s.TotalArcLen);
            Vector3 drift = s.DriftVel * (u * s.Life * 0.42f);

            int cursor = 0;
            for (int i = 0; i <= RibbonSegments; i++)
            {
                float t = i / (float)RibbonSegments;
                float targetDist = t * totalLen;
                while (cursor < count - 2 && s.SampleCumul[cursor + 1] < targetDist)
                {
                    cursor++;
                }

                float d0 = s.SampleCumul[cursor];
                float d1 = s.SampleCumul[cursor + 1];
                float segT = d1 > d0 + 1e-5f ? Mathf.Clamp01((targetDist - d0) / (d1 - d0)) : 0f;
                Vector3 p = Vector3.Lerp(s.SamplePts[cursor], s.SamplePts[cursor + 1], segT) + drift * t;

                float alongPunch = Vector3.Dot(p - burst.ContactWorldPos, burst.PunchDir);
                if (alongPunch > maxForwardExtentAlongPunch) maxForwardExtentAlongPunch = alongPunch;

                Vector3 tan = s.SamplePts[cursor + 1] - s.SamplePts[cursor];
                if (tan.sqrMagnitude < 1e-5f) tan = burst.PunchDir;
                tan.Normalize();

                Vector3 cross = Vector3.Cross(tan, camFwd);
                if (cross.sqrMagnitude < 1e-4f) cross = Vector3.Cross(tan, Vector3.up);
                if (cross.sqrMagnitude < 1e-4f) cross = Vector3.right;
                cross.Normalize();

                float prof = Mathf.Sin(t * Mathf.PI);
                float bladeW = Mathf.Lerp(s.WidthMin, s.WidthPeak, Mathf.Pow(Mathf.Max(0f, prof), 0.70f));
                peakSampledBladeWidth = Mathf.Max(peakSampledBladeWidth, bladeW);

                float halfW = bladeW * 0.5f;
                s.Verts[i * 2] = p - cross * halfW;
                s.Verts[i * 2 + 1] = p + cross * halfW;

                s.Colors[i * 2] = new Color(1f, 1f, 1f, 0.75f);
                s.Colors[i * 2 + 1] = new Color(1f, 1f, 1f, 1f);
            }

            s.Mesh.vertices = s.Verts;
            s.Mesh.colors = s.Colors;
            s.Mesh.bounds = new Bounds(boundsCenter, Vector3.one * 38f);
        }

        private void ClearAllSlots()
        {
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != null)
                {
                    slots[i].Alive = false;
                    slots[i].IsDrawing = false;
                    slots[i].SampleCount = 0;
                    slots[i].TotalArcLen = 0f;
                }
            }
        }

        private void EnsureMaterial()
        {
            if (ribbonMaterial != null) return;
            Shader sh = Shader.Find("Stylized/Radial Pressure Ribbon");
            if (sh != null)
            {
                ribbonMaterial = new Material(sh)
                {
                    name = "Runtime_CombatRadialPressureRibbon",
                    renderQueue = RenderQueue
                };
            }
        }

        private static PressureBladeSlot CreateBladeSlot(int index)
        {
            Vector3[] verts = new Vector3[RibbonVertCount];
            Color[] colors = new Color[RibbonVertCount];
            Vector2[] uvs = new Vector2[RibbonVertCount];
            int[] tris = new int[RibbonSegments * 6];

            for (int i = 0; i <= RibbonSegments; i++)
            {
                float s = i / (float)RibbonSegments;
                uvs[i * 2] = new Vector2(s, 0f);
                uvs[i * 2 + 1] = new Vector2(s, 1f);
                colors[i * 2] = Color.white;
                colors[i * 2 + 1] = Color.white;
            }
            for (int i = 0; i < RibbonSegments; i++)
            {
                int b = i * 2;
                int t = i * 6;
                tris[t] = b;
                tris[t + 1] = b + 2;
                tris[t + 2] = b + 1;
                tris[t + 3] = b + 1;
                tris[t + 4] = b + 2;
                tris[t + 5] = b + 3;
            }

            Mesh m = new Mesh { name = $"CombatRadialPressureBlade_{index}" };
            m.MarkDynamic();
            m.vertices = verts;
            m.uv = uvs;
            m.colors = colors;
            m.triangles = tris;
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 34f);

            return new PressureBladeSlot
            {
                Mesh = m,
                Verts = verts,
                Colors = colors,
                SamplePts = new Vector3[MaxPeelSamples],
                SampleCumul = new float[MaxPeelSamples],
                Mpb = new MaterialPropertyBlock()
            };
        }

        private static Mesh BuildUnitQuad()
        {
            Mesh m = new Mesh { name = "CombatRadialEpicenterQuad" };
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
            m.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
            return m;
        }

        private static float EaseOutCubic(float t)
        {
            float c = 1f - Mathf.Clamp01(t);
            return 1f - c * c * c;
        }

        private static float EaseOutQuart(float t)
        {
            float c = 1f - Mathf.Clamp01(t);
            float c2 = c * c;
            return 1f - c2 * c2;
        }

        private static float Smoothstep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(1e-5f, edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static void SafeDestroy(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }
    }
}
