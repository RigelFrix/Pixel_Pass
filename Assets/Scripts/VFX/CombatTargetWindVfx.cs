using EtherealStar.Combat;
using UnityEngine;
using UnityEngine.Rendering;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Zero-GC pooled target-reactive wind lines that visualize the violent displacement of air
    /// around a struck enemy or boss with a clean staggered visual hierarchy:
    ///   - Holds back during initial contact / Screen Impact peak (<c>initialRevealDelaySec</c>) so
    ///     Screen Impact and contact smoke own the collision cleanly without visual clutter.
    ///   - Archetype A (4 Silhouette-Wrapping Clearance Arcs): reveal progressively as Screen Impact
    ///     clears and the target begins recoiling backward, wrapping around the target's live outer
    ///     silhouette before breaking away into world space.
    ///   - Archetype B (5 Peeling Recoil Streams): ignite staggered across the target's pushback skid,
    ///     originating on the live displaced flanks and stretching/curving dynamically with
    ///     <see cref="ICombatImpactReceiver"/> recoil velocity before detaching and fading.
    ///
    /// Renders with <c>Stylized/Wind Ribbon</c> at runtime <c>renderQueue = 3013</c> (strictly above
    /// contact smoke at 3011 and release rings at 3010) without mutating ambient wind materials.
    /// </summary>
    public sealed class CombatTargetWindVfx
    {
        private const int PoolSize = 12;
        private const int WrapArcCount = 4;
        private const int RecoilStreamCount = 5;
        private const int TotalSegments = 44;
        private const int VertexCount = (TotalSegments + 1) * 2;
        private const int MaxDrawPoints = 32;
        private const int TargetWindRenderQueue = 3013;

        private static readonly int TintColorId = Shader.PropertyToID("_TintColor");
        private static readonly int HeadId = Shader.PropertyToID("_Head");
        private static readonly int TailId = Shader.PropertyToID("_Tail");
        private static readonly int WidthId = Shader.PropertyToID("_Width");
        private static readonly int DriftId = Shader.PropertyToID("_Drift");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");

        private sealed class ActiveWindEvent
        {
            public bool Active;
            public Transform TargetRoot;
            public ICombatImpactReceiver Receiver;
            public Vector3 ContactWorldPos;
            public Vector3 ContactLocalOffset;
            public Vector3 SurfaceNormal;
            public Vector3 PunchDir;
            public Vector3 TargetCenterOffset;
            public Vector3 LastTargetPos;
            public Vector3 LastSampledVel;
            public float TargetRadius;
            public float TargetHeight;
            public float Intensity;
            public float Seed;
            public float RevealDelaySec;
            public float Age;
            public float MaxAge;
            public Color PaperColor;
            public Color AccentColor;
            public Color RimColor;
        }

        private sealed class WindSlot
        {
            public bool Alive;
            public bool IsWrapArc;
            public bool IsDrawing;
            public float Age;
            public float SpawnDelay;
            public float DrawDuration;
            public float FadeLife;
            public float DetachedAge;
            public float WidthPx;
            public float BaseOpacity;
            public float SideSign;
            public float AngleRad;
            public float WrapSpeed;
            public float PeelSpeed;
            public float OutwardBias;
            public float VerticalBias;
            public float Seed;
            public Color Tint;
            public Vector3 TipPos;
            public Vector3 TipVel;
            public Vector3 DriftVel;
            public int DrawCount;
            public float TotalArcLen;
            public Vector3[] DrawPoints;
            public float[] CumulArc;
            public Mesh Mesh;
            public Vector3[] Verts;
            public Vector3[] Nexts;
            public MaterialPropertyBlock Mpb;
        }

        private readonly WindSlot[] slots = new WindSlot[PoolSize];
        private readonly ActiveWindEvent activeEvent = new();
        private Material windMaterial;
        private bool disposed;
        private int triggerCounter;
        private float lastSampledRecoilSpeed;

        public int ActiveRibbonCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] != null && slots[i].Alive) count++;
                }
                return count;
            }
        }

        public int DrawingRibbonCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] != null && slots[i].Alive && slots[i].IsDrawing) count++;
                }
                return count;
            }
        }

        public int VisibleRibbonCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] != null && slots[i].Alive && slots[i].Age >= slots[i].SpawnDelay && slots[i].DrawCount >= 2)
                        count++;
                }
                return count;
            }
        }

        public int DetachedRibbonCount => ActiveRibbonCount - DrawingRibbonCount;
        public bool HasActiveEffects => ActiveRibbonCount > 0;
        public float InitialRevealDelaySec => activeEvent.RevealDelaySec;
        public float LastSampledTargetRecoilSpeed => lastSampledRecoilSpeed;

        public CombatTargetWindVfx()
        {
            for (int i = 0; i < PoolSize; i++)
            {
                slots[i] = CreateSlot(i);
            }
            EnsureMaterial();
        }

        /// <summary>Returns the maximum world-space arc length drawn among active/recent ribbons (useful for tests).</summary>
        public float GetMaxDrawnArcLength()
        {
            float maxLen = 0f;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != null && slots[i].Alive && slots[i].TotalArcLen > maxLen)
                {
                    maxLen = slots[i].TotalArcLen;
                }
            }
            return maxLen;
        }

        /// <summary>
        /// Initiates a staggered target-reactive silhouette &amp; recoil wind sequence anchored to the
        /// real struck entity so wrapping clearance arcs and peeling recoil streams reveal cleanly
        /// after Screen Impact establishes the collision, then react continuously to live pushback.
        /// </summary>
        public void TriggerTargetWind(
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
            float initialRevealDelaySec = 0f)
        {
            if (disposed) return;
            EnsureMaterial();
            triggerCounter++;
            lastSampledRecoilSpeed = 0f;

            Vector3 fwd = punchDir.sqrMagnitude > 1e-4f ? punchDir.normalized : Vector3.forward;
            Vector3 normal = surfaceNormal.sqrMagnitude > 1e-4f ? surfaceNormal.normalized : -fwd;
            float clampedInt = Mathf.Clamp(intensity, 0.65f, 1.55f);
            float radius = Mathf.Clamp(targetWorldRadius, 0.42f, 3.80f);
            float revealDelay = Mathf.Clamp(initialRevealDelaySec, 0f, 0.35f);
            Vector3 initTargetPos = targetRoot != null ? targetRoot.position : (targetCenterWorld - Vector3.up * radius);

            activeEvent.Active = true;
            activeEvent.TargetRoot = targetRoot;
            activeEvent.Receiver = targetReceiver;
            activeEvent.ContactWorldPos = contactWorldPos;
            activeEvent.ContactLocalOffset = contactWorldPos - initTargetPos;
            activeEvent.SurfaceNormal = normal;
            activeEvent.PunchDir = fwd;
            activeEvent.TargetCenterOffset = targetCenterWorld - initTargetPos;
            activeEvent.LastTargetPos = initTargetPos;
            activeEvent.LastSampledVel = targetReceiver != null ? targetReceiver.CurrentImpactVelocity : Vector3.zero;
            activeEvent.TargetRadius = radius;
            activeEvent.TargetHeight = Mathf.Clamp(radius * 2.1f, 1.4f, 4.8f);
            activeEvent.Intensity = clampedInt;
            activeEvent.Seed = seed;
            activeEvent.RevealDelaySec = revealDelay;
            activeEvent.Age = 0f;
            activeEvent.MaxAge = revealDelay + 0.56f;
            activeEvent.PaperColor = paperColor;
            activeEvent.AccentColor = accentColor;
            activeEvent.RimColor = rimColor;

            // Reset existing slots cleanly so consecutive hits never exceed the 9-ribbon active budget
            ClearAllSlots();

            float seedFrac = Mathf.Repeat(Mathf.Abs(seed) * 0.6180339f + triggerCounter * 0.317f, 1f);

            // Archetype A: 4 Silhouette-Wrapping Clearance Arcs (progressive reveal as Screen Impact sweeps out)
            float[] wrapAnglesDeg = { -96f, 96f, -34f, 152f };
            float[] wrapDelays = { 0.000f, 0.026f, 0.056f, 0.088f };
            float[] wrapVert = { 0.24f, -0.14f, 0.48f, 0.34f };

            for (int i = 0; i < WrapArcCount; i++)
            {
                WindSlot s = slots[i];
                s.Alive = true;
                s.IsWrapArc = true;
                s.IsDrawing = false;
                s.Age = 0f;
                s.SpawnDelay = revealDelay + wrapDelays[i];
                s.DrawDuration = Mathf.Lerp(0.165f, 0.215f, clampedInt - 0.55f);
                s.FadeLife = 0.30f + (i % 2) * 0.055f;
                s.DetachedAge = 0f;
                s.WidthPx = (i < 2 ? 4.6f : 3.5f) * Mathf.Lerp(0.90f, 1.20f, clampedInt - 0.55f);
                s.BaseOpacity = i < 2 ? 0.92f : 0.80f;
                s.SideSign = (i % 2 == 0) ? 1f : -1f;
                s.AngleRad = (wrapAnglesDeg[i] + (seedFrac - 0.5f) * 22f) * Mathf.Deg2Rad;
                s.WrapSpeed = (4.4f + (i % 2) * 0.9f) * Mathf.Lerp(0.92f, 1.15f, clampedInt - 0.55f);
                s.PeelSpeed = (4.8f + (i % 2) * 0.95f) * clampedInt;
                s.OutwardBias = 1.08f + (i % 2) * 0.20f;
                s.VerticalBias = wrapVert[i];
                s.Seed = seed * 3.1f + i * 7.9f;
                s.Tint = i == 0 ? paperColor
                    : (i == 1 ? Color.Lerp(paperColor, rimColor, 0.24f)
                    : (i == 3 ? Color.Lerp(paperColor, accentColor, 0.18f) : paperColor));
                s.DrawCount = 0;
                s.TotalArcLen = 0f;
            }

            // Archetype B: 5 Peeling Recoil Streams (staggered behind wrap arcs; stretch with boss recoil skid)
            float[] streamAzDeg = { -66f, 66f, -38f, 38f, 14f };
            float[] streamDelays = { 0.072f, 0.108f, 0.148f, 0.192f, 0.238f };
            float[] streamVert = { 0.30f, 0.14f, -0.10f, 0.44f, 0.52f };
            float[] streamWidths = { 4.8f, 4.2f, 3.6f, 3.2f, 2.8f };

            for (int i = 0; i < RecoilStreamCount; i++)
            {
                WindSlot s = slots[WrapArcCount + i];
                s.Alive = true;
                s.IsWrapArc = false;
                s.IsDrawing = false;
                s.Age = 0f;
                s.SpawnDelay = revealDelay + streamDelays[i];
                s.DrawDuration = Mathf.Lerp(0.185f, 0.245f, clampedInt - 0.55f);
                s.FadeLife = 0.34f + (i % 3) * 0.045f;
                s.DetachedAge = 0f;
                s.WidthPx = streamWidths[i] * Mathf.Lerp(0.90f, 1.22f, clampedInt - 0.55f);
                s.BaseOpacity = i < 2 ? 0.90f : 0.78f;
                s.SideSign = (i % 2 == 0) ? -1f : 1f;
                s.AngleRad = (streamAzDeg[i] + (seedFrac - 0.5f) * 18f) * Mathf.Deg2Rad;
                s.WrapSpeed = 0f;
                s.PeelSpeed = (5.2f + (i % 3) * 1.05f) * clampedInt;
                s.OutwardBias = 0.62f + (i % 3) * 0.16f;
                s.VerticalBias = streamVert[i];
                s.Seed = seed * 5.7f + i * 11.3f + 40f;
                s.Tint = (i == 0 || i == 4) ? Color.Lerp(paperColor, rimColor, 0.26f)
                    : (i == 2 ? Color.Lerp(paperColor, accentColor, 0.20f) : paperColor);
                s.DrawCount = 0;
                s.TotalArcLen = 0f;
            }
        }

        public void TickAndRender(float dt, Camera activeCamera, int renderLayer)
        {
            if (disposed || dt < 0f) return;

            bool anyLive = false;
            Vector3 targetPos = activeEvent.LastTargetPos;
            Vector3 deltaTargetPos = Vector3.zero;
            Vector3 liveTargetVel = Vector3.zero;
            float liveRecoil01 = 0f;

            if (activeEvent.Active)
            {
                activeEvent.Age += dt;
                if (activeEvent.TargetRoot != null)
                {
                    targetPos = activeEvent.TargetRoot.position;
                    deltaTargetPos = targetPos - activeEvent.LastTargetPos;
                    activeEvent.LastTargetPos = targetPos;
                }

                if (activeEvent.Receiver != null)
                {
                    liveTargetVel = activeEvent.Receiver.CurrentImpactVelocity;
                    liveRecoil01 = activeEvent.Receiver.CurrentRecoilIntensity01;
                }
                else if (dt > 1e-4f)
                {
                    liveTargetVel = Vector3.ClampMagnitude(deltaTargetPos / dt, 18f);
                    liveRecoil01 = Mathf.Clamp01(1f - activeEvent.Age / Mathf.Max(0.1f, activeEvent.MaxAge));
                }

                activeEvent.LastSampledVel = Vector3.Lerp(activeEvent.LastSampledVel, liveTargetVel, 1f - Mathf.Exp(-18f * Mathf.Max(0f, dt)));
                lastSampledRecoilSpeed = Mathf.Max(lastSampledRecoilSpeed, liveTargetVel.magnitude);

                if (activeEvent.Age >= activeEvent.MaxAge + 0.40f)
                {
                    activeEvent.Active = false;
                }
            }

            Vector3 fwd = activeEvent.PunchDir.sqrMagnitude > 1e-4f ? activeEvent.PunchDir : Vector3.forward;
            Vector3 refUp = activeCamera != null ? activeCamera.transform.up : Vector3.up;
            Vector3 right = activeCamera != null
                ? Vector3.ProjectOnPlane(activeCamera.transform.right, Vector3.up).normalized
                : Vector3.Cross(Vector3.up, fwd).normalized;
            if (right.sqrMagnitude < 1e-4f)
            {
                Vector3 upFallback = Mathf.Abs(fwd.y) > 0.90f ? Vector3.right : Vector3.up;
                right = Vector3.Cross(upFallback, fwd).normalized;
            }
            Vector3 orthoSide = Vector3.Cross(Vector3.up, fwd);
            if (orthoSide.sqrMagnitude < 1e-4f) orthoSide = right;
            orthoSide.Normalize();
            Vector3 orthoUp = Vector3.Cross(fwd, orthoSide).normalized;
            if (Vector3.Dot(orthoUp, refUp) < 0f) orthoUp = -orthoUp;

            Vector3 targetCenter = targetPos + activeEvent.TargetCenterOffset;
            float dpiScale = Screen.dpi > 96f ? Mathf.Clamp(Screen.dpi / 96f, 1f, 2f) : 1f;
            bool canDraw = activeCamera != null && windMaterial != null;

            for (int i = 0; i < slots.Length; i++)
            {
                WindSlot s = slots[i];
                if (s == null || !s.Alive) continue;

                s.Age += dt;
                if (s.Age < s.SpawnDelay)
                {
                    anyLive = true;
                    continue;
                }

                float localAge = s.Age - s.SpawnDelay;

                // Begin forming right at the target's live outer silhouette edge (never pre-baked static lines!)
                if (!s.IsDrawing && s.DrawCount == 0)
                {
                    InitializeSlotTip(s, targetPos, targetCenter, fwd, orthoSide, orthoUp, liveTargetVel);
                    s.IsDrawing = true;
                }

                if (s.IsDrawing)
                {
                    StepDrawingTip(s, dt, localAge, targetCenter, deltaTargetPos, fwd, orthoSide, orthoUp, liveTargetVel, liveRecoil01);
                    if (localAge >= s.DrawDuration || s.DrawCount >= MaxDrawPoints)
                    {
                        s.IsDrawing = false;
                        s.DetachedAge = 0f;
                    }
                    RebuildRibbonMesh(s, targetCenter);
                }
                else
                {
                    s.DetachedAge += dt;
                }

                float totalLife = s.DrawDuration + s.FadeLife;
                float u = localAge / Mathf.Max(0.08f, totalLife);
                if (u >= 1f)
                {
                    s.Alive = false;
                    s.IsDrawing = false;
                    continue;
                }

                anyLive = true;
                if (!canDraw || s.DrawCount < 2) continue;

                float drawFrac = Mathf.Clamp01(localAge / Mathf.Max(0.04f, s.DrawDuration));
                float fadeFrac = s.IsDrawing ? 0f : Mathf.Clamp01(s.DetachedAge / Mathf.Max(0.06f, s.FadeLife));
                float head = EaseOutCubic(drawFrac);
                float tail = s.IsDrawing ? Mathf.Lerp(0f, 0.22f, drawFrac) : Mathf.Lerp(0.22f, 1.0f, EaseInCubic(fadeFrac));
                float opacity = s.BaseOpacity * (1f - Smoothstep(0.42f, 1f, fadeFrac)) * Mathf.Clamp01(head * 4f);
                if (opacity <= 0.01f || head - tail <= 0.01f) continue;

                float widthPx = s.WidthPx * dpiScale * Mathf.Lerp(1.18f, 0.40f, u);
                Vector3 drift = s.DriftVel * (s.IsDrawing ? (localAge * 0.25f) : (s.DrawDuration * 0.25f + s.DetachedAge * 0.85f));

                s.Mpb.SetColor(TintColorId, s.Tint);
                s.Mpb.SetFloat(HeadId, head);
                s.Mpb.SetFloat(TailId, tail);
                s.Mpb.SetFloat(WidthId, widthPx);
                s.Mpb.SetVector(DriftId, new Vector4(drift.x, drift.y, drift.z, 0f));
                s.Mpb.SetFloat(OpacityId, opacity);

                Graphics.DrawMesh(
                    s.Mesh,
                    Matrix4x4.identity,
                    windMaterial,
                    renderLayer,
                    activeCamera,
                    0,
                    s.Mpb,
                    ShadowCastingMode.Off,
                    receiveShadows: false,
                    probeAnchor: null,
                    lightProbeUsage: LightProbeUsage.Off);
            }

            if (!anyLive && activeEvent.Active && activeEvent.Age > activeEvent.RevealDelaySec + 0.22f)
            {
                activeEvent.Active = false;
            }
        }

        public void ClearAll()
        {
            activeEvent.Active = false;
            activeEvent.TargetRoot = null;
            activeEvent.Receiver = null;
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
            if (windMaterial != null) SafeDestroy(windMaterial);
            windMaterial = null;
        }

        private void InitializeSlotTip(
            WindSlot s,
            Vector3 liveTargetPos,
            Vector3 targetCenter,
            Vector3 fwd,
            Vector3 side,
            Vector3 up,
            Vector3 liveTargetVel)
        {
            float tgtR = activeEvent.TargetRadius;
            float ringR = s.IsWrapArc ? (tgtR * 1.16f + 0.18f) : (tgtR * 1.08f + 0.10f);
            Vector3 ringOffset = (side * Mathf.Cos(s.AngleRad) + up * Mathf.Sin(s.AngleRad)) * ringR;
            // Anchor peeling streams to the target's LIVE displaced surface so delayed lines peel cleanly off the recoiling boss
            Vector3 liveContactSurface = liveTargetPos + activeEvent.ContactLocalOffset;
            Vector3 contactAnchor = s.IsWrapArc
                ? (targetCenter + ringOffset + fwd * (-tgtR * 0.22f))
                : Vector3.Lerp(liveContactSurface, targetCenter + ringOffset + fwd * (tgtR * 0.32f), 0.78f);

            s.TipPos = contactAnchor;
            s.TipVel = fwd * (s.PeelSpeed * 0.62f) + liveTargetVel * 0.55f;
            s.DriftVel = (ringOffset.normalized * 1.15f + fwd * (s.IsWrapArc ? 1.1f : 2.15f)) * activeEvent.Intensity;

            s.DrawPoints[0] = contactAnchor;
            s.CumulArc[0] = 0f;
            s.DrawCount = 1;
            s.TotalArcLen = 0f;
        }

        private void StepDrawingTip(
            WindSlot s,
            float dt,
            float localAge,
            Vector3 targetCenter,
            Vector3 deltaTargetPos,
            Vector3 fwd,
            Vector3 side,
            Vector3 up,
            Vector3 liveTargetVel,
            float liveRecoil01)
        {
            float norm = Mathf.Clamp01(localAge / Mathf.Max(0.05f, s.DrawDuration));
            float tgtR = activeEvent.TargetRadius;
            Vector3 radialDir = (side * Mathf.Cos(s.AngleRad) + up * Mathf.Sin(s.AngleRad)).normalized;

            Vector3 desiredVel;
            if (s.IsWrapArc)
            {
                // First half wraps snugly around target outer silhouette (carving negative space!),
                // second half breaks away violently along punchDir + live recoil displacement!
                float wrapWeight = 1f - Smoothstep(0.32f, 0.76f, norm);
                float curAngle = s.AngleRad + s.SideSign * s.WrapSpeed * localAge;
                Vector3 tangent = (-side * Mathf.Sin(curAngle) + up * Mathf.Cos(curAngle)) * s.SideSign;
                Vector3 outward = (side * Mathf.Cos(curAngle) + up * Mathf.Sin(curAngle)).normalized;
                Vector3 wrapVel = tangent * (tgtR * s.WrapSpeed * 1.35f) + outward * (1.8f + liveRecoil01 * 2.2f);
                Vector3 breakVel = fwd * s.PeelSpeed + outward * (s.PeelSpeed * 0.62f * s.OutwardBias) + up * (s.VerticalBias * 2.4f);

                desiredVel = Vector3.Lerp(breakVel, wrapVel, wrapWeight) + liveTargetVel * (0.80f * (0.45f + 0.55f * wrapWeight));
                // Follow target displacement directly while hugging silhouette so arcs react immediately to recoil
                s.TipPos += deltaTargetPos * (0.72f * wrapWeight);
            }
            else
            {
                // Peeling Recoil Stream: curls outward from live recoiling flank and stretches dynamically with pushback velocity
                float curl = Mathf.Sin(norm * Mathf.PI * 1.25f + s.Seed) * (0.68f + liveRecoil01 * 0.58f);
                Vector3 peelOut = (radialDir * s.OutwardBias + up * s.VerticalBias).normalized;
                Vector3 baseStream = fwd * (s.PeelSpeed * Mathf.Lerp(1.22f, 0.70f, norm))
                                   + peelOut * (s.PeelSpeed * Mathf.Lerp(0.45f, 0.94f, norm) * (1f + liveRecoil01 * 0.55f))
                                   + (side * curl * 2.1f);
                desiredVel = baseStream + liveTargetVel * 0.98f;
            }

            float damp = 1f - Mathf.Exp(-14f * Mathf.Max(0f, dt));
            s.TipVel = Vector3.Lerp(s.TipVel, desiredVel, damp);
            s.TipPos += s.TipVel * dt;

            // Keep previously committed world points strictly stationary; append new point once spacing threshold is crossed
            Vector3 prev = s.DrawPoints[s.DrawCount - 1];
            float stepDist = Vector3.Distance(prev, s.TipPos);
            if (stepDist >= 0.08f && s.DrawCount < MaxDrawPoints)
            {
                s.TotalArcLen += stepDist;
                s.DrawPoints[s.DrawCount] = s.TipPos;
                s.CumulArc[s.DrawCount] = s.TotalArcLen;
                s.DrawCount++;
            }
            else if (s.DrawCount >= 2)
            {
                float tailDist = Vector3.Distance(s.DrawPoints[s.DrawCount - 2], s.TipPos);
                s.TotalArcLen = s.CumulArc[s.DrawCount - 2] + tailDist;
                s.DrawPoints[s.DrawCount - 1] = s.TipPos;
                s.CumulArc[s.DrawCount - 1] = s.TotalArcLen;
            }
        }

        private static void RebuildRibbonMesh(WindSlot s, Vector3 boundsCenter)
        {
            int count = s.DrawCount;
            if (count < 2) return;
            float totalLen = Mathf.Max(0.001f, s.TotalArcLen);

            int cursor = 0;
            for (int i = 0; i <= TotalSegments; i++)
            {
                float targetDist = (i / (float)TotalSegments) * totalLen;
                while (cursor < count - 2 && s.CumulArc[cursor + 1] < targetDist)
                {
                    cursor++;
                }

                float d0 = s.CumulArc[cursor];
                float d1 = s.CumulArc[cursor + 1];
                float t = d1 > d0 + 1e-5f ? Mathf.Clamp01((targetDist - d0) / (d1 - d0)) : 0f;
                Vector3 pt = Vector3.Lerp(s.DrawPoints[cursor], s.DrawPoints[cursor + 1], t);

                s.Verts[i * 2] = pt;
                s.Verts[i * 2 + 1] = pt;
            }

            for (int i = 0; i <= TotalSegments; i++)
            {
                Vector3 cur = s.Verts[i * 2];
                Vector3 nxt = i < TotalSegments
                    ? s.Verts[(i + 1) * 2]
                    : (cur * 2f - s.Verts[(i - 1) * 2]);
                s.Nexts[i * 2] = nxt;
                s.Nexts[i * 2 + 1] = nxt;
            }

            s.Mesh.vertices = s.Verts;
            s.Mesh.SetUVs(1, s.Nexts);
            s.Mesh.bounds = new Bounds(boundsCenter, Vector3.one * 28f);
        }

        private void ClearAllSlots()
        {
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != null)
                {
                    slots[i].Alive = false;
                    slots[i].IsDrawing = false;
                    slots[i].DrawCount = 0;
                    slots[i].TotalArcLen = 0f;
                }
            }
        }

        private void EnsureMaterial()
        {
            if (windMaterial != null) return;
            Shader sh = Shader.Find("Stylized/Wind Ribbon");
            if (sh != null)
            {
                windMaterial = new Material(sh)
                {
                    name = "Runtime_CombatTargetWindRibbon",
                    renderQueue = TargetWindRenderQueue
                };
            }
        }

        private static WindSlot CreateSlot(int index)
        {
            Vector3[] verts = new Vector3[VertexCount];
            Vector3[] nexts = new Vector3[VertexCount];
            Vector2[] uvs = new Vector2[VertexCount];
            int[] tris = new int[TotalSegments * 6];

            for (int i = 0; i <= TotalSegments; i++)
            {
                float s = i / (float)TotalSegments;
                uvs[i * 2] = new Vector2(s, -1f);
                uvs[i * 2 + 1] = new Vector2(s, 1f);
                if (i < TotalSegments)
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

            Mesh mesh = new() { name = $"CombatTargetWind_{index}" };
            mesh.MarkDynamic();
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.SetUVs(1, nexts);
            mesh.triangles = tris;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 28f);

            return new WindSlot
            {
                Mesh = mesh,
                Verts = verts,
                Nexts = nexts,
                DrawPoints = new Vector3[MaxDrawPoints],
                CumulArc = new float[MaxDrawPoints],
                Mpb = new MaterialPropertyBlock(),
            };
        }

        private static float Smoothstep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / Mathf.Max(1e-5f, b - a));
            return t * t * (3f - 2f * t);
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
