using Stylized.Lighting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stylized.Vfx
{
    /// <summary>
    /// Zero-GC pooled directional anime speed-line module implementing <see cref="IPerfectDodgeVfxModule"/>.
    /// Emits varied razor-tapered speed needles only on directional Perfect Dodges, dynamically tracking
    /// Niko's real world displacement from the dodge origin so lines accurately connect the fading
    /// afterimage toward Niko's destination without assuming a fixed distance or misleading on stationary dodges.
    /// </summary>
    public sealed class PerfectDodgeSpeedLineModule : IPerfectDodgeVfxModule
    {
        private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
        private static readonly int EdgeColorId = Shader.PropertyToID("_EdgeColor");
        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
        private static readonly int HeadId = Shader.PropertyToID("_Head");
        private static readonly int TailId = Shader.PropertyToID("_Tail");
        private static readonly int ClipId = Shader.PropertyToID("_Clip");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");

        private const int MaxLinesPerBurst = 18;

        private sealed class SpeedLineSlot
        {
            public float HeightOffset;
            public float LateralOffset;
            public float StartFrac;
            public float LengthFrac;
            public float Thickness;
            public float Lifetime;
            public float Delay;
            public float Seed;
            public MaterialPropertyBlock Mpb;
        }

        private sealed class SpeedLineBurst
        {
            public bool Alive;
            public float Age;
            public float MaxLifetime;
            public float TrackDuration;
            public Vector3 OriginPosition;
            public Vector3 CurrentEndPosition;
            public Vector3 IntendedDirection;
            public float PeakDisplacement;
            public Transform TrackedRoot;
            public int LineCount;
            public readonly SpeedLineSlot[] Lines = new SpeedLineSlot[MaxLinesPerBurst];
        }

        private readonly PerfectDodgeVfxConfig.SpeedLineSettings settings;
        private readonly SpeedLineBurst[] bursts;
        private Mesh unitQuad;
        private Material material;
        private Material runtimeMaterial;
        private int totalBurstsSpawned;
        private bool disposed;

        public int ActiveCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < bursts.Length; i++)
                {
                    if (bursts[i].Alive) count++;
                }
                return count;
            }
        }

        public int TotalBurstsSpawned => totalBurstsSpawned;

        public PerfectDodgeSpeedLineModule(PerfectDodgeVfxConfig.SpeedLineSettings speedLineSettings)
        {
            settings = speedLineSettings ?? new PerfectDodgeVfxConfig.SpeedLineSettings();
            int poolCount = Mathf.Clamp(settings.burstPoolSize, 2, 8);
            bursts = new SpeedLineBurst[poolCount];
            for (int b = 0; b < poolCount; b++)
            {
                SpeedLineBurst burst = new();
                for (int l = 0; l < MaxLinesPerBurst; l++)
                {
                    burst.Lines[l] = new SpeedLineSlot
                    {
                        Mpb = new MaterialPropertyBlock(),
                    };
                }
                bursts[b] = burst;
            }

            unitQuad = BuildUnitQuad();
            EnsureMaterial();
        }

        /// <summary>
        /// Resolves the live world-space travel direction and distance between origin and destination,
        /// returning false whenever actual displacement is below <paramref name="minDisplacement"/>
        /// (prevents misleading lines on stationary or wall-blocked dodges).
        /// </summary>
        public static bool TryResolveLiveSpan(
            Vector3 origin,
            Vector3 currentEnd,
            float minDisplacement,
            out Vector3 direction,
            out float distance)
        {
            Vector3 delta = currentEnd - origin;
            distance = delta.magnitude;
            if (distance < Mathf.Max(0.05f, minDisplacement))
            {
                direction = Vector3.zero;
                return false;
            }

            direction = delta / distance;
            return true;
        }

        /// <summary>
        /// Builds an exact camera-facing ribbon matrix connecting <paramref name="startWorld"/> to
        /// <paramref name="endWorld"/> with local +X along the 3D travel axis and local +Y perpendicular
        /// to both the travel axis and the orthographic camera view ray so lines stay crisp from every angle.
        /// </summary>
        public static Matrix4x4 ComputeLineBillboardMatrix(
            Vector3 startWorld,
            Vector3 endWorld,
            float thickness,
            Vector3 cameraForward,
            Vector3 cameraRight)
        {
            Vector3 span = endWorld - startWorld;
            float len = span.magnitude;
            if (len <= 1e-4f)
            {
                return Matrix4x4.identity;
            }

            Vector3 axis = span / len;
            Vector3 side = Vector3.Cross(cameraForward, axis);
            if (side.sqrMagnitude <= 1e-5f)
            {
                side = Vector3.Cross(cameraRight, axis);
                if (side.sqrMagnitude <= 1e-5f)
                {
                    side = Vector3.up;
                }
            }
            side.Normalize();
            Vector3 normal = Vector3.Cross(axis, side).normalized;
            Vector3 center = (startWorld + endWorld) * 0.5f;

            Matrix4x4 m = Matrix4x4.identity;
            m.SetColumn(0, new Vector4(axis.x * len, axis.y * len, axis.z * len, 0f));
            m.SetColumn(1, new Vector4(side.x * thickness, side.y * thickness, side.z * thickness, 0f));
            m.SetColumn(2, new Vector4(normal.x, normal.y, normal.z, 0f));
            m.SetColumn(3, new Vector4(center.x, center.y, center.z, 1f));
            return m;
        }

        public void Trigger(in PerfectDodgeEvent evt)
        {
            // Non-directional perfect dodges (e.g. stationary duck / limbo / in-place jump) must NOT spawn misleading speed lines.
            if (disposed || !settings.enabled || !evt.IsDirectional)
            {
                return;
            }

            EnsureMaterial();
            SpeedLineBurst burst = AcquireBurst();
            burst.Alive = true;
            burst.Age = 0f;
            burst.TrackDuration = Mathf.Clamp(settings.trackDurationSec, 0.05f, evt.ExpectedDuration);
            burst.OriginPosition = evt.OriginPosition;
            burst.CurrentEndPosition = evt.OriginPosition;
            burst.IntendedDirection = evt.DodgeDirection;
            burst.PeakDisplacement = 0f;
            burst.TrackedRoot = evt.CharacterRoot;

            int count = Mathf.Clamp(settings.lineCount, 3, MaxLinesPerBurst);
            burst.LineCount = count;
            totalBurstsSpawned++;

            float maxLife = 0f;
            int seedBase = totalBurstsSpawned * 73 + Mathf.Abs(evt.AttackId) * 19;

            for (int i = 0; i < count; i++)
            {
                SpeedLineSlot line = burst.Lines[i];
                float h0 = Hash01(seedBase + i * 11 + 1);
                float h1 = Hash01(seedBase + i * 11 + 2);
                float h2 = Hash01(seedBase + i * 11 + 3);
                float h3 = Hash01(seedBase + i * 11 + 4);
                float h4 = Hash01(seedBase + i * 11 + 5);

                // Stratified vertical distribution across Niko's silhouette with organic jitter so lines never clump
                float strataT = (i + 0.25f + h0 * 0.50f) / count;
                line.HeightOffset = Mathf.Lerp(settings.minHeight, settings.maxHeight, strataT);

                // Frame Niko's left/right perimeter rather than stacking down the centerline
                float sideSign = (i % 2 == 0) ? 1f : -1f;
                float radialFrac = Mathf.Lerp(0.32f, 1.0f, h1);
                line.LateralOffset = sideSign * settings.lateralSpread * radialFrac;

                line.StartFrac = Mathf.Lerp(0.00f, 0.22f, h2);
                line.LengthFrac = Mathf.Lerp(settings.minLineLengthFraction, settings.maxLineLengthFraction, h3);
                line.Thickness = Mathf.Lerp(settings.minThickness, settings.maxThickness, h4);
                line.Lifetime = Mathf.Lerp(settings.minLifetime, settings.maxLifetime, Hash01(seedBase + i * 11 + 6));
                line.Delay = (i % 3) * 0.010f + h2 * 0.012f;
                line.Seed = 1.0f + Hash01(seedBase + i * 11 + 7) * 80f;

                maxLife = Mathf.Max(maxLife, line.Delay + line.Lifetime);
            }

            burst.MaxLifetime = maxLife;
        }

        public void TickAndRender(float dt, Camera activeCamera, int renderLayer)
        {
            if (disposed || !settings.enabled || unitQuad == null) return;

            float safeDt = Mathf.Max(0f, dt);
            bool canDraw = material != null && activeCamera != null;
            Vector3 camFwd = canDraw ? activeCamera.transform.forward : Vector3.forward;
            Vector3 camRight = canDraw ? activeCamera.transform.right : Vector3.right;

            float envGain = 1f;
            if (StylizedSceneLighting.Active != null)
            {
                StylizedLightingSample sample = StylizedSceneLighting.Active.CurrentSample;
                envGain = Mathf.Lerp(0.86f, 1.04f, Mathf.Clamp01(sample.Day));
            }

            Color coreCol = settings.coreColor * envGain;
            Color edgeCol = settings.edgeColor * envGain;
            coreCol.a = 1f;
            edgeCol.a = 1f;

            for (int b = 0; b < bursts.Length; b++)
            {
                SpeedLineBurst burst = bursts[b];
                if (!burst.Alive) continue;

                burst.Age += safeDt;
                if (burst.Age >= burst.MaxLifetime)
                {
                    burst.Alive = false;
                    burst.TrackedRoot = null;
                    continue;
                }

                // Follow Niko's actual movement during the active dodge window (never hardcode a fixed distance)
                if (burst.TrackedRoot != null && burst.Age <= burst.TrackDuration)
                {
                    Vector3 livePos = burst.TrackedRoot.position;
                    float liveDist = Vector3.Distance(burst.OriginPosition, livePos);
                    if (liveDist >= burst.PeakDisplacement)
                    {
                        burst.CurrentEndPosition = livePos;
                        burst.PeakDisplacement = liveDist;
                    }
                }

                if (!TryResolveLiveSpan(
                        burst.OriginPosition,
                        burst.CurrentEndPosition,
                        settings.minDisplacementToShow,
                        out Vector3 spanDir,
                        out float spanDist))
                {
                    continue;
                }

                if (!canDraw) continue;

                Vector3 refUp = Mathf.Abs(spanDir.y) > 0.90f ? Vector3.right : Vector3.up;
                Vector3 spanSide = Vector3.Cross(refUp, spanDir).normalized;
                Vector3 spanUp = Vector3.Cross(spanDir, spanSide).normalized;

                for (int i = 0; i < burst.LineCount; i++)
                {
                    SpeedLineSlot line = burst.Lines[i];
                    float lineAge = burst.Age - line.Delay;
                    if (lineAge < 0f || lineAge >= line.Lifetime) continue;

                    float t = Mathf.Clamp01(lineAge / Mathf.Max(0.01f, line.Lifetime));
                    float head = SmoothStep(0.00f, 0.30f, t);
                    float tail = SmoothStep(0.16f, 0.94f, t) * 0.96f;
                    if (head - tail <= 0.02f) continue;

                    float breakupClip = SmoothStep(0.45f, 1.00f, t) * 0.85f;
                    float fadeIn = SmoothStep(0.00f, 0.10f, t);
                    float fadeOut = 1f - SmoothStep(0.58f, 1.00f, t);
                    float alpha = settings.peakOpacity * fadeIn * fadeOut;
                    if (alpha <= 0.01f) continue;

                    float startDist = spanDist * line.StartFrac;
                    float endDist = spanDist * Mathf.Min(settings.headLeadFraction, line.StartFrac + line.LengthFrac);
                    if (endDist - startDist < 0.20f)
                    {
                        endDist = Mathf.Min(spanDist * settings.headLeadFraction, startDist + 0.20f);
                    }
                    if (endDist - startDist < 0.08f) continue;

                    Vector3 lateral = spanSide * line.LateralOffset + spanUp * line.HeightOffset;
                    Vector3 pStart = burst.OriginPosition + lateral + spanDir * startDist;
                    Vector3 pEnd = burst.OriginPosition + lateral + spanDir * endDist;

                    Matrix4x4 trs = ComputeLineBillboardMatrix(pStart, pEnd, line.Thickness, camFwd, camRight);

                    line.Mpb.SetColor(CoreColorId, coreCol);
                    line.Mpb.SetColor(EdgeColorId, edgeCol);
                    line.Mpb.SetFloat(AlphaId, alpha);
                    line.Mpb.SetFloat(HeadId, head);
                    line.Mpb.SetFloat(TailId, tail);
                    line.Mpb.SetFloat(ClipId, breakupClip);
                    line.Mpb.SetFloat(SeedId, line.Seed);

                    Graphics.DrawMesh(
                        unitQuad,
                        trs,
                        material,
                        renderLayer,
                        null,
                        0,
                        line.Mpb,
                        ShadowCastingMode.Off,
                        receiveShadows: false,
                        probeAnchor: null,
                        lightProbeUsage: LightProbeUsage.Off);
                }
            }
        }

        public void ClearAll()
        {
            for (int i = 0; i < bursts.Length; i++)
            {
                bursts[i].Alive = false;
                bursts[i].Age = 0f;
                bursts[i].PeakDisplacement = 0f;
                bursts[i].TrackedRoot = null;
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ClearAll();

            if (unitQuad != null)
            {
                DestroyUnityObject(unitQuad);
                unitQuad = null;
            }
            if (runtimeMaterial != null)
            {
                DestroyUnityObject(runtimeMaterial);
                runtimeMaterial = null;
            }
            material = null;
        }

        private SpeedLineBurst AcquireBurst()
        {
            SpeedLineBurst oldest = bursts[0];
            for (int i = 0; i < bursts.Length; i++)
            {
                if (!bursts[i].Alive) return bursts[i];
                if (bursts[i].Age > oldest.Age) oldest = bursts[i];
            }
            return oldest;
        }

        private void EnsureMaterial()
        {
            if (settings.materialOverride != null)
            {
                material = settings.materialOverride;
                return;
            }
            if (material != null) return;

            Shader sh = Shader.Find("Stylized/Dodge Speed Line");
            if (sh == null)
            {
                sh = Shader.Find("Universal Render Pipeline/Unlit");
            }
            if (sh != null)
            {
                runtimeMaterial = new Material(sh) { name = "Runtime_StylizedDodgeSpeedLine" };
                material = runtimeMaterial;
            }
        }

        private static Mesh BuildUnitQuad()
        {
            Mesh m = new() { name = "PerfectDodgeSpeedLineQuad" };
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

        private static float Hash01(int seed)
        {
            uint x = (uint)seed;
            x ^= x >> 16;
            x *= 0x7feb352du;
            x ^= x >> 15;
            x *= 0x846ca68bu;
            x ^= x >> 16;
            return (x & 0x00ffffffu) / 16777215f;
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(1e-5f, edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static void DestroyUnityObject(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }
    }
}
