using System.Collections.Generic;
using EtherealStar.CameraRig;
using UnityEngine;
using UnityEngine.Rendering;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Reusable, zero-GC pooled directional motion blur &amp; spiky anime mesh smear driver for
    /// supersonic speed-blitz dashes (e.g., <c>CombatDummy</c>'s <c>ChargedPierce</c> <c>[P]</c>).
    ///
    /// Renders three synchronized localized world-space layers with zero permanent material mutation:
    ///   - Layer A: Spiky velocity-extruded mesh smear (<c>3</c> pooled <c>BakeMesh</c> snapshots per
    ///     <see cref="SkinnedMeshRenderer"/>) whose trailing side rips into jagged anime needles along <c>-blitzDir</c>.
    ///   - Layer B: Brief shutter-angle directional motion-blur echoes (<c>4</c> tightly-spaced pooled ghosts
    ///     at <c>0.18 m, 0.42 m, 0.75 m, 1.15 m</c> along <c>-blitzDir</c>, axially stretched <c>1.25x -> 1.85x</c>,
    ///     laterally compressed <c>0.92x</c>, exponential alpha falloff <c>0.55 -> 0.32 -> 0.16 -> 0.0</c>).
    ///   - Layer C: 4 short tapered world-space spiky speed-streak ribbons peeling off shoulders/hips/hilt.
    ///
    /// Snaps cleanly back to 100% crisp normal rendering on arrival, attack cancel, or <c>OnDisable</c>.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/VFX/Speed Blitz Smear Driver")]
    public sealed class SpeedBlitzSmearDriver : MonoBehaviour
    {
        public const string ShaderName = "Stylized/Speed Blitz Smear";
        public const int SpikySmearPoolSize = 3;
        public const int BlurGhostPoolSize = 4;
        public const int StreakRibbonPoolSize = 4;

        private static readonly float[] GhostTrailSpacings = { 0.18f, 0.42f, 0.75f, 1.15f };
        private static readonly float[] GhostAxialStretches = { 1.25f, 1.45f, 1.65f, 1.85f };
        private static readonly float[] GhostPeakAlphas = { 0.55f, 0.32f, 0.16f, 0.09f };
        private static readonly float[] GhostLifetimes = { 0.068f, 0.084f, 0.100f, 0.116f };

        private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
        private static readonly int TailColorId = Shader.PropertyToID("_TailColor");
        private static readonly int SilhouetteColorId = Shader.PropertyToID("_SilhouetteColor");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int SmearDirId = Shader.PropertyToID("_SmearDir");
        private static readonly int SmearOriginId = Shader.PropertyToID("_SmearOrigin");
        private static readonly int SmearLengthId = Shader.PropertyToID("_SmearLength");
        private static readonly int SmearFadeId = Shader.PropertyToID("_SmearFade");
        private static readonly int SpikeSharpnessId = Shader.PropertyToID("_SpikeSharpness");
        private static readonly int SpikeDensityId = Shader.PropertyToID("_SpikeDensity");
        private static readonly int BlurStretchId = Shader.PropertyToID("_BlurStretch");
        private static readonly int LateralSquashId = Shader.PropertyToID("_LateralSquash");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");
        private static readonly int LayerModeId = Shader.PropertyToID("_LayerMode");

        private sealed class BakedMeshPoolEntry
        {
            public SkinnedMeshRenderer Source;
            public Mesh[] SmearMeshes;
            public Mesh[] GhostMeshes;
        }

        private sealed class SpikySmearSlot
        {
            public bool Alive;
            public float Age;
            public float Life;
            public float PeakAlpha;
            public float SmearLength;
            public float Seed;
            public Vector3 SmearDir;
            public Vector3 AnchorOriginWS;
            public Vector3[] Positions;
            public Quaternion[] Rotations;
            public MaterialPropertyBlock Mpb;
        }

        private sealed class BlurGhostSlot
        {
            public bool Alive;
            public float Age;
            public float Life;
            public float PeakAlpha;
            public float AxialStretch;
            public float LateralSquash;
            public float Seed;
            public Vector3 SmearDir;
            public Vector3 AnchorOriginWS;
            public Vector3[] Positions;
            public Quaternion[] Rotations;
            public MaterialPropertyBlock Mpb;
        }

        private sealed class StreakRibbonSlot
        {
            public bool Alive;
            public float Age;
            public float Life;
            public float PeakAlpha;
            public float HalfWidth;
            public float Length;
            public Vector3 HeadPos;
            public Vector3 TrailDir;
            public Mesh Mesh;
            public Vector3[] Verts;
            public Vector3[] Norms;
            public MaterialPropertyBlock Mpb;
        }

        [Header("Shader & Material")]
        [SerializeField] private Material smearMaterial;

        [Header("Layer A — Spiky Velocity-Extruded Smear")]
        [SerializeField, Range(0.6f, 3.2f)] private float defaultSmearLength = 2.05f;
        [SerializeField, Range(1.5f, 4.5f)] private float spikeSharpness = 3.0f;
        [SerializeField, Range(4.0f, 24.0f)] private float spikeDensity = 12.5f;
        [SerializeField, Range(0.015f, 0.08f)] private float smearSnapshotIntervalSec = 0.032f;
        [SerializeField, Range(0.05f, 0.22f)] private float smearSnapshotLifeSec = 0.095f;
        [SerializeField, Range(0.25f, 1.0f)] private float smearPeakAlpha = 0.78f;

        [Header("Layer B — Directional Blur Ghosts")]
        [SerializeField, Range(0.06f, 0.22f)] private float ghostBurstWindowSec = 0.14f;
        [SerializeField, Range(0.75f, 1.0f)] private float ghostLateralSquash = 0.92f;
        [SerializeField, Range(0.01f, 0.06f)] private float ghostSpawnIntervalSec = 0.024f;

        [Header("Layer C — Spiky Shoulder/Hilt Speed-Streak Ribbons")]
        [SerializeField] private bool enableShoulderStreaks = true;
        [SerializeField, Range(0.6f, 2.8f)] private float streakLength = 1.65f;
        [SerializeField, Range(0.03f, 0.16f)] private float streakWidth = 0.085f;
        [SerializeField, Range(0.06f, 0.18f)] private float streakLifeSec = 0.11f;

        [Header("Palette")]
        [SerializeField] private Color coreColor = new(0.96f, 0.98f, 1.00f, 1f);
        [SerializeField] private Color tailColor = new(0.64f, 0.70f, 0.79f, 1f);
        [SerializeField] private Color silhouetteColor = new(0.28f, 0.33f, 0.42f, 1f);
        [SerializeField] private Color rimColor = new(1.00f, 1.00f, 1.00f, 1f);

        private readonly List<BakedMeshPoolEntry> meshPools = new(4);
        private SpikySmearSlot[] smearSlots;
        private BlurGhostSlot[] ghostSlots;
        private StreakRibbonSlot[] streakSlots;
        private Material ownedFallbackMaterial;

        private bool initialized;
        private bool blitzActive;
        private bool previewActive;
        private float previewElapsedSec;
        private float previewDurationSec;
        private Vector3 previewForward = Vector3.forward;

        private Vector3 activeBlitzDir = Vector3.forward;
        private Vector3 currentSmearDir = Vector3.back;
        private float activeSmearLength = 2.05f;
        private float activeIntensity = 1f;
        private float currentSmearLength;
        private float currentSmearFade;
        private float blitzElapsedSec;
        private float smearSpawnTimer;
        private float ghostSpawnTimer;
        private int smearCursor;
        private int ghostCursor;
        private int ghostsSpawnedThisBlitz;
        private int streaksSpawnedThisBlitz;
        private int totalBlitzTriggers;
        private int totalBakeCalls;
        private int totalPooledMeshCount;
        private float seedCounter = 0.37f;

        public Material SmearMaterial
        {
            get => smearMaterial;
            set => smearMaterial = value;
        }

        public bool IsBlitzActive => blitzActive || previewActive;
        public int BoundSkinnedMeshCount => meshPools.Count;
        public int PooledMeshCount => totalPooledMeshCount;
        public int TotalBakeCalls => totalBakeCalls;
        public int TotalBlitzTriggers => totalBlitzTriggers;
        public Vector3 CurrentSmearDir => currentSmearDir;
        public float CurrentSmearLength => currentSmearLength;
        public float CurrentSmearFade => currentSmearFade;
        public int ActiveSmearSlotCount => CountAliveSmears();
        public int ActiveBlurGhostCount => CountAliveGhosts();
        public int ActiveStreakCount => CountAliveStreaks();

        public void Configure(Material sharedSmearMaterial = null)
        {
            if (sharedSmearMaterial != null) smearMaterial = sharedSmearMaterial;
            EnsureInitialized();
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnDisable()
        {
            ResetImmediate();
        }

        private void OnDestroy()
        {
            ResetImmediate();
            ReleasePooledMeshes();
            if (ownedFallbackMaterial != null)
            {
                SafeDestroy(ownedFallbackMaterial);
                ownedFallbackMaterial = null;
            }
        }

        private void LateUpdate()
        {
            if (previewActive)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                previewElapsedSec += dt;
                float norm = Mathf.Clamp01(previewElapsedSec / Mathf.Max(0.06f, previewDurationSec));
                if (previewElapsedSec >= previewDurationSec)
                {
                    previewActive = false;
                    EndBlitz(immediateClear: false);
                }
                else
                {
                    StepBlitz(dt, norm, previewForward, null);
                }
                return;
            }

            // When not actively stepped by HumanoidNpcCombatExecutor, continue fading any live ghost tails smoothly
            if (!blitzActive && (ActiveSmearSlotCount > 0 || ActiveBlurGhostCount > 0 || ActiveStreakCount > 0))
            {
                StepAndRender(Mathf.Min(Time.deltaTime, 0.05f), null);
            }
        }

        /// <summary>
        /// Starts a localized directional blur + spiky anime smear burst along <paramref name="blitzForward"/>.
        /// Immediately captures the takeoff spiky smear &amp; first directional blur echoes on Frame 1.
        /// </summary>
        public void BeginBlitz(Vector3 blitzForward, float smearLengthOverride = -1f, float intensity = 1f)
        {
            EnsureInitialized();

            Vector3 fwd = new Vector3(blitzForward.x, 0f, blitzForward.z);
            if (fwd.sqrMagnitude < 1e-5f) fwd = transform.forward;
            fwd.Normalize();

            activeBlitzDir = fwd;
            currentSmearDir = -fwd;
            activeSmearLength = smearLengthOverride > 0.1f ? smearLengthOverride : defaultSmearLength;
            activeIntensity = Mathf.Clamp(intensity, 0.35f, 1.6f);
            blitzActive = true;
            blitzElapsedSec = 0f;
            smearSpawnTimer = 0f;
            ghostSpawnTimer = 0f;
            ghostsSpawnedThisBlitz = 0;
            streaksSpawnedThisBlitz = 0;
            currentSmearLength = activeSmearLength;
            currentSmearFade = Mathf.Clamp01(smearPeakAlpha * activeIntensity);
            totalBlitzTriggers++;

            // Immediate Frame-1 takeoff capture: full spiky smear + first tight shutter-blur ghost + shoulder streaks
            CaptureSpikySmearSnapshot(currentSmearLength, currentSmearFade);
            CaptureBlurGhostSnapshot(0);
            ghostsSpawnedThisBlitz = 1;
            if (enableShoulderStreaks)
            {
                SpawnShoulderStreakBurst();
            }
        }

        /// <summary>
        /// Steps active speed-blitz smear &amp; directional blur echoes across the high-speed travel frames
        /// (<c>f35.5 -> f48.5</c>), tapering extrusion down smoothly before the <c>f49.5</c> arrival pose.
        /// </summary>
        public void StepBlitz(float dt, float normalizedBlitzProgress01, Vector3 blitzForward, Camera activeCamera = null)
        {
            EnsureInitialized();
            if (dt < 0f) return;

            if (blitzActive)
            {
                Vector3 fwd = new Vector3(blitzForward.x, 0f, blitzForward.z);
                if (fwd.sqrMagnitude > 1e-5f)
                {
                    activeBlitzDir = fwd.normalized;
                    currentSmearDir = -activeBlitzDir;
                }

                blitzElapsedSec += dt;
                float p = Mathf.Clamp01(normalizedBlitzProgress01);

                // Peak extrusion right after launch (p = 0.0..0.30), then taper sharply to 0 before f49 arrival
                float lengthEnvelope = p < 0.22f
                    ? Mathf.Lerp(0.88f, 1.05f, p / 0.22f)
                    : Mathf.Pow(1f - Mathf.Clamp01((p - 0.22f) / 0.78f), 1.35f);
                float fadeEnvelope = 1f - Smoothstep(0.62f, 0.98f, p);

                currentSmearLength = activeSmearLength * Mathf.Clamp01(lengthEnvelope);
                currentSmearFade = Mathf.Clamp01(smearPeakAlpha * activeIntensity * fadeEnvelope);

                // Refresh Layer A spiky smear snapshots while moving at peak speed
                smearSpawnTimer += dt;
                if (smearSpawnTimer >= smearSnapshotIntervalSec && currentSmearFade > 0.08f && p < 0.88f)
                {
                    smearSpawnTimer = 0f;
                    CaptureSpikySmearSnapshot(currentSmearLength, currentSmearFade);
                }

                // Stagger Layer B directional blur echoes (3-4 tightly-spaced ghosts during peak 0.08-0.16s window)
                ghostSpawnTimer += dt;
                if (ghostsSpawnedThisBlitz < BlurGhostPoolSize &&
                    blitzElapsedSec <= ghostBurstWindowSec &&
                    ghostSpawnTimer >= ghostSpawnIntervalSec)
                {
                    ghostSpawnTimer = 0f;
                    CaptureBlurGhostSnapshot(ghostsSpawnedThisBlitz);
                    ghostsSpawnedThisBlitz++;
                }

                if (enableShoulderStreaks && streaksSpawnedThisBlitz == 0 && p >= 0.12f)
                {
                    SpawnShoulderStreakBurst();
                }
            }

            StepAndRender(dt, activeCamera);
        }

        /// <summary>
        /// Stops spawning new blitz snapshots. When <paramref name="immediateClear"/> is true
        /// (interrupt/stagger/cancel), clears every live smear and ghost on the spot.
        /// </summary>
        public void EndBlitz(bool immediateClear = false)
        {
            blitzActive = false;
            previewActive = false;
            currentSmearLength = 0f;
            currentSmearFade = 0f;
            if (immediateClear)
            {
                ClearAllSlots();
            }
        }

        /// <summary>
        /// Hard-resets all smear &amp; blur state immediately with zero leftover visual artifacts
        /// (called automatically on <c>OnDisable</c>, attack interrupt, or arena warp).
        /// </summary>
        public void ResetImmediate()
        {
            blitzActive = false;
            previewActive = false;
            previewElapsedSec = 0f;
            blitzElapsedSec = 0f;
            currentSmearLength = 0f;
            currentSmearFade = 0f;
            ClearAllSlots();
        }

        /// <summary>
        /// Fires a brief standalone directional blur + spiky smear preview burst (used by DevGym preview button/hotkey).
        /// </summary>
        public void TriggerStandalonePreviewBurst(Vector3 forward, float durationSec = 0.16f)
        {
            previewForward = new Vector3(forward.x, 0f, forward.z);
            if (previewForward.sqrMagnitude < 1e-5f) previewForward = transform.forward;
            previewForward.Normalize();
            previewDurationSec = Mathf.Clamp(durationSec, 0.08f, 0.30f);
            previewElapsedSec = 0f;
            previewActive = true;
            BeginBlitz(previewForward, defaultSmearLength, 1.0f);
        }

        /// <summary>Advances active slot lifetimes and draws them via zero-GC Graphics.DrawMesh.</summary>
        public void StepAndRender(float dt, Camera activeCamera = null)
        {
            EnsureInitialized();
            if (dt < 0f) return;

            Camera cam = ResolveCamera(activeCamera);
            Material mat = ResolveMaterial();
            bool canDraw = cam != null && mat != null;
            int layer = gameObject.layer;

            // Layer B: Directional Blur Echoes (drawn first behind Layer A spiky smear)
            if (ghostSlots != null)
            {
                for (int i = 0; i < ghostSlots.Length; i++)
                {
                    BlurGhostSlot slot = ghostSlots[i];
                    if (!slot.Alive) continue;

                    slot.Age += dt;
                    float u = slot.Age / Mathf.Max(0.02f, slot.Life);
                    if (u >= 1f)
                    {
                        slot.Alive = false;
                        continue;
                    }

                    // Rapid smooth exponential falloff reaching 0 strictly before slot death (zero pop!)
                    float expDecay = Mathf.Exp(-3.4f * u) * (1f - Smoothstep(0.76f, 0.96f, u));
                    float alpha = Mathf.Clamp01(slot.PeakAlpha * expDecay);
                    if (!canDraw || alpha <= 0.002f) continue;

                    slot.Mpb.SetColor(CoreColorId, coreColor);
                    slot.Mpb.SetColor(TailColorId, tailColor);
                    slot.Mpb.SetColor(SilhouetteColorId, silhouetteColor);
                    slot.Mpb.SetColor(RimColorId, rimColor);
                    slot.Mpb.SetVector(SmearDirId, new Vector4(slot.SmearDir.x, slot.SmearDir.y, slot.SmearDir.z, 0f));
                    slot.Mpb.SetVector(SmearOriginId, new Vector4(slot.AnchorOriginWS.x, slot.AnchorOriginWS.y, slot.AnchorOriginWS.z, 0f));
                    slot.Mpb.SetFloat(SmearLengthId, 0.65f);
                    slot.Mpb.SetFloat(SmearFadeId, alpha);
                    slot.Mpb.SetFloat(BlurStretchId, slot.AxialStretch);
                    slot.Mpb.SetFloat(LateralSquashId, slot.LateralSquash);
                    slot.Mpb.SetFloat(SeedId, slot.Seed);
                    slot.Mpb.SetFloat(LayerModeId, 1f);

                    for (int m = 0; m < meshPools.Count; m++)
                    {
                        Mesh baked = meshPools[m].GhostMeshes[i];
                        if (baked == null || baked.vertexCount == 0) continue;
                        Matrix4x4 mtx = Matrix4x4.TRS(slot.Positions[m], slot.Rotations[m], Vector3.one);
                        Graphics.DrawMesh(
                            baked,
                            mtx,
                            mat,
                            layer,
                            cam,
                            0,
                            slot.Mpb,
                            ShadowCastingMode.Off,
                            receiveShadows: false,
                            probeAnchor: null,
                            lightProbeUsage: LightProbeUsage.Off);
                    }
                }
            }

            // Layer A: Spiky Velocity-Extruded Mesh Smear
            if (smearSlots != null)
            {
                for (int i = 0; i < smearSlots.Length; i++)
                {
                    SpikySmearSlot slot = smearSlots[i];
                    if (!slot.Alive) continue;

                    slot.Age += dt;
                    float u = slot.Age / Mathf.Max(0.02f, slot.Life);
                    if (u >= 1f)
                    {
                        slot.Alive = false;
                        continue;
                    }

                    float fade = Mathf.Clamp01(slot.PeakAlpha * (1f - Smoothstep(0.18f, 0.94f, u)));
                    float dynLen = slot.SmearLength * Mathf.Lerp(1.00f, 0.68f, u);
                    if (!canDraw || fade <= 0.002f) continue;

                    slot.Mpb.SetColor(CoreColorId, coreColor);
                    slot.Mpb.SetColor(TailColorId, tailColor);
                    slot.Mpb.SetColor(SilhouetteColorId, silhouetteColor);
                    slot.Mpb.SetColor(RimColorId, rimColor);
                    slot.Mpb.SetVector(SmearDirId, new Vector4(slot.SmearDir.x, slot.SmearDir.y, slot.SmearDir.z, 0f));
                    slot.Mpb.SetVector(SmearOriginId, new Vector4(slot.AnchorOriginWS.x, slot.AnchorOriginWS.y, slot.AnchorOriginWS.z, 0f));
                    slot.Mpb.SetFloat(SmearLengthId, dynLen);
                    slot.Mpb.SetFloat(SmearFadeId, fade);
                    slot.Mpb.SetFloat(SpikeSharpnessId, spikeSharpness);
                    slot.Mpb.SetFloat(SpikeDensityId, spikeDensity);
                    slot.Mpb.SetFloat(BlurStretchId, 1f);
                    slot.Mpb.SetFloat(LateralSquashId, 1f);
                    slot.Mpb.SetFloat(SeedId, slot.Seed);
                    slot.Mpb.SetFloat(LayerModeId, 0f);

                    for (int m = 0; m < meshPools.Count; m++)
                    {
                        Mesh baked = meshPools[m].SmearMeshes[i];
                        if (baked == null || baked.vertexCount == 0) continue;
                        Matrix4x4 mtx = Matrix4x4.TRS(slot.Positions[m], slot.Rotations[m], Vector3.one);
                        Graphics.DrawMesh(
                            baked,
                            mtx,
                            mat,
                            layer,
                            cam,
                            0,
                            slot.Mpb,
                            ShadowCastingMode.Off,
                            receiveShadows: false,
                            probeAnchor: null,
                            lightProbeUsage: LightProbeUsage.Off);
                    }
                }
            }

            // Layer C: Short World-Space Spiky Anime Speed-Streak Ribbons peeling off shoulders/hilt
            if (streakSlots != null)
            {
                for (int i = 0; i < streakSlots.Length; i++)
                {
                    StreakRibbonSlot s = streakSlots[i];
                    if (!s.Alive) continue;

                    s.Age += dt;
                    float u = s.Age / Mathf.Max(0.02f, s.Life);
                    if (u >= 1f)
                    {
                        s.Alive = false;
                        continue;
                    }

                    float fade = Mathf.Clamp01(s.PeakAlpha * (1f - Smoothstep(0.15f, 0.94f, u)));
                    if (!canDraw || fade <= 0.002f || s.Mesh == null) continue;

                    float curLen = s.Length * Mathf.Lerp(0.55f, 1.18f, EaseOutCubic(u));
                    Vector3 head = s.HeadPos + s.TrailDir * (u * 0.25f);
                    Vector3 tail = head + s.TrailDir * curLen;

                    Vector3 camFwd = cam.transform.forward;
                    Vector3 side = Vector3.Cross(s.TrailDir, camFwd);
                    if (side.sqrMagnitude < 1e-4f) side = Vector3.Cross(s.TrailDir, Vector3.up);
                    if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
                    side.Normalize();

                    float hw = s.HalfWidth * Mathf.Lerp(1.0f, 0.55f, u);
                    s.Verts[0] = head - side * hw;
                    s.Verts[1] = head + side * hw;
                    s.Verts[2] = tail + side * (hw * 0.25f);
                    s.Verts[3] = tail - side * (hw * 0.25f);
                    Vector3 fn = -camFwd;
                    s.Norms[0] = fn;
                    s.Norms[1] = fn;
                    s.Norms[2] = fn;
                    s.Norms[3] = fn;

                    s.Mesh.vertices = s.Verts;
                    s.Mesh.normals = s.Norms;
                    s.Mesh.bounds = new Bounds((head + tail) * 0.5f, Vector3.one * (curLen + 1.5f));

                    s.Mpb.SetColor(CoreColorId, coreColor);
                    s.Mpb.SetColor(TailColorId, tailColor);
                    s.Mpb.SetFloat(SmearFadeId, fade);
                    s.Mpb.SetFloat(LayerModeId, 2f);

                    Graphics.DrawMesh(
                        s.Mesh,
                        Matrix4x4.identity,
                        mat,
                        layer,
                        cam,
                        0,
                        s.Mpb,
                        ShadowCastingMode.Off,
                        receiveShadows: false,
                        probeAnchor: null,
                        lightProbeUsage: LightProbeUsage.Off);
                }
            }
        }

        private void EnsureInitialized()
        {
            if (initialized && meshPools.Count > 0) return;

            RebuildSkinnedMeshPools();

            if (smearSlots == null)
            {
                smearSlots = new SpikySmearSlot[SpikySmearPoolSize];
                for (int i = 0; i < SpikySmearPoolSize; i++)
                {
                    smearSlots[i] = new SpikySmearSlot { Mpb = new MaterialPropertyBlock() };
                }
            }

            if (ghostSlots == null)
            {
                ghostSlots = new BlurGhostSlot[BlurGhostPoolSize];
                for (int i = 0; i < BlurGhostPoolSize; i++)
                {
                    ghostSlots[i] = new BlurGhostSlot { Mpb = new MaterialPropertyBlock() };
                }
            }

            if (streakSlots == null)
            {
                streakSlots = new StreakRibbonSlot[StreakRibbonPoolSize];
                for (int i = 0; i < StreakRibbonPoolSize; i++)
                {
                    streakSlots[i] = CreateStreakRibbonSlot(i);
                }
            }

            EnsureSlotTransformArrays();
            initialized = true;
        }

        private void RebuildSkinnedMeshPools()
        {
            ReleasePooledMeshes();
            SkinnedMeshRenderer[] smrs = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < smrs.Length; i++)
            {
                SkinnedMeshRenderer smr = smrs[i];
                if (smr == null || smr.sharedMesh == null) continue;
                string lower = smr.name.ToLowerInvariant();
                if (lower.Contains("shadow") || lower.Contains("decal")) continue;

                Mesh[] smears = new Mesh[SpikySmearPoolSize];
                for (int s = 0; s < SpikySmearPoolSize; s++)
                {
                    Mesh m = new() { name = $"SpeedBlitzSmear_{smr.name}_{s}" };
                    m.MarkDynamic();
                    smears[s] = m;
                    totalPooledMeshCount++;
                }

                Mesh[] ghosts = new Mesh[BlurGhostPoolSize];
                for (int g = 0; g < BlurGhostPoolSize; g++)
                {
                    Mesh m = new() { name = $"SpeedBlitzGhost_{smr.name}_{g}" };
                    m.MarkDynamic();
                    ghosts[g] = m;
                    totalPooledMeshCount++;
                }

                meshPools.Add(new BakedMeshPoolEntry
                {
                    Source = smr,
                    SmearMeshes = smears,
                    GhostMeshes = ghosts,
                });
            }
        }

        private void EnsureSlotTransformArrays()
        {
            int count = Mathf.Max(1, meshPools.Count);
            if (smearSlots != null)
            {
                for (int i = 0; i < smearSlots.Length; i++)
                {
                    if (smearSlots[i].Positions == null || smearSlots[i].Positions.Length != count)
                    {
                        smearSlots[i].Positions = new Vector3[count];
                        smearSlots[i].Rotations = new Quaternion[count];
                    }
                }
            }
            if (ghostSlots != null)
            {
                for (int i = 0; i < ghostSlots.Length; i++)
                {
                    if (ghostSlots[i].Positions == null || ghostSlots[i].Positions.Length != count)
                    {
                        ghostSlots[i].Positions = new Vector3[count];
                        ghostSlots[i].Rotations = new Quaternion[count];
                    }
                }
            }
        }

        private void CaptureSpikySmearSnapshot(float length, float peakAlpha)
        {
            if (smearSlots == null || meshPools.Count == 0) return;

            int idx = smearCursor % SpikySmearPoolSize;
            smearCursor++;

            SpikySmearSlot slot = smearSlots[idx];
            slot.Alive = true;
            slot.Age = 0f;
            slot.Life = smearSnapshotLifeSec;
            slot.PeakAlpha = peakAlpha;
            slot.SmearLength = length;
            slot.SmearDir = currentSmearDir;
            slot.AnchorOriginWS = transform.position + Vector3.up * 1.08f;
            seedCounter = Mathf.Repeat(seedCounter + 0.6180339f, 100f);
            slot.Seed = seedCounter;

            // Slight trailing offset (-0.06m) guarantees the smear sits cleanly behind the leading crisp mesh
            Vector3 trailOffset = currentSmearDir * 0.06f;
            for (int m = 0; m < meshPools.Count; m++)
            {
                BakedMeshPoolEntry entry = meshPools[m];
                if (entry.Source == null || !entry.Source.gameObject.activeInHierarchy) continue;

                Mesh targetMesh = entry.SmearMeshes[idx];
                entry.Source.BakeMesh(targetMesh, useScale: true);
                totalBakeCalls++;
                // Generous bounds cover backward vertex extrusion along -blitzDir
                Bounds b = targetMesh.bounds;
                b.Expand(Mathf.Max(3.5f, length * 2.2f));
                targetMesh.bounds = b;

                slot.Positions[m] = entry.Source.transform.position + trailOffset;
                slot.Rotations[m] = entry.Source.transform.rotation;
            }
        }

        private void CaptureBlurGhostSnapshot(int echoIndex)
        {
            if (ghostSlots == null || meshPools.Count == 0) return;

            int clampedEcho = Mathf.Clamp(echoIndex, 0, BlurGhostPoolSize - 1);
            int idx = ghostCursor % BlurGhostPoolSize;
            ghostCursor++;

            float trailSpacing = GhostTrailSpacings[clampedEcho];
            float axialStretch = GhostAxialStretches[clampedEcho];
            float peakAlpha = Mathf.Clamp01(GhostPeakAlphas[clampedEcho] * activeIntensity);
            float life = GhostLifetimes[clampedEcho];

            Vector3 trailOffset = currentSmearDir * trailSpacing;
            BlurGhostSlot slot = ghostSlots[idx];
            slot.Alive = true;
            slot.Age = 0f;
            slot.Life = life;
            slot.PeakAlpha = peakAlpha;
            slot.AxialStretch = axialStretch;
            slot.LateralSquash = ghostLateralSquash;
            slot.SmearDir = currentSmearDir;
            slot.AnchorOriginWS = transform.position + Vector3.up * 1.05f + trailOffset;
            seedCounter = Mathf.Repeat(seedCounter + 0.3719f, 100f);
            slot.Seed = seedCounter;

            for (int m = 0; m < meshPools.Count; m++)
            {
                BakedMeshPoolEntry entry = meshPools[m];
                if (entry.Source == null || !entry.Source.gameObject.activeInHierarchy) continue;

                Mesh targetMesh = entry.GhostMeshes[idx];
                entry.Source.BakeMesh(targetMesh, useScale: true);
                totalBakeCalls++;
                Bounds b = targetMesh.bounds;
                b.Expand(3.5f);
                targetMesh.bounds = b;

                slot.Positions[m] = entry.Source.transform.position + trailOffset;
                slot.Rotations[m] = entry.Source.transform.rotation;
            }
        }

        private void SpawnShoulderStreakBurst()
        {
            if (streakSlots == null) return;

            Vector3 right = Vector3.Cross(Vector3.up, activeBlitzDir);
            if (right.sqrMagnitude < 1e-4f) right = Vector3.right;
            right.Normalize();

            // 4 staggered anchor offsets: left shoulder, right shoulder, upper hilt/torso, trailing hip
            Vector3[] localOffsets =
            {
                Vector3.up * 1.48f - right * 0.28f + currentSmearDir * 0.10f,
                Vector3.up * 1.42f + right * 0.30f + currentSmearDir * 0.14f,
                Vector3.up * 1.08f + right * 0.18f + currentSmearDir * 0.04f,
                Vector3.up * 0.86f - right * 0.22f + currentSmearDir * 0.18f,
            };

            for (int i = 0; i < StreakRibbonPoolSize; i++)
            {
                StreakRibbonSlot s = streakSlots[i];
                s.Alive = true;
                s.Age = 0f;
                s.Life = streakLifeSec * (0.88f + i * 0.08f);
                s.PeakAlpha = (i < 2 ? 0.72f : 0.56f) * Mathf.Clamp01(activeIntensity);
                s.HalfWidth = streakWidth * (i < 2 ? 0.55f : 0.42f);
                s.Length = streakLength * (0.85f + (i % 2) * 0.28f);
                s.HeadPos = transform.position + localOffsets[i];
                s.TrailDir = currentSmearDir;
            }
            streaksSpawnedThisBlitz++;
        }

        private static StreakRibbonSlot CreateStreakRibbonSlot(int idx)
        {
            Vector3[] verts = new Vector3[4];
            Vector3[] norms = { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            Vector2[] uvs =
            {
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(1f, 0f),
            };
            int[] tris = { 0, 2, 1, 0, 3, 2 };

            Mesh m = new() { name = $"SpeedBlitzStreak_{idx}" };
            m.MarkDynamic();
            m.vertices = verts;
            m.normals = norms;
            m.uv = uvs;
            m.triangles = tris;
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 6f);

            return new StreakRibbonSlot
            {
                Mesh = m,
                Verts = verts,
                Norms = norms,
                Mpb = new MaterialPropertyBlock(),
            };
        }

        private void ClearAllSlots()
        {
            if (smearSlots != null)
            {
                for (int i = 0; i < smearSlots.Length; i++) smearSlots[i].Alive = false;
            }
            if (ghostSlots != null)
            {
                for (int i = 0; i < ghostSlots.Length; i++) ghostSlots[i].Alive = false;
            }
            if (streakSlots != null)
            {
                for (int i = 0; i < streakSlots.Length; i++) streakSlots[i].Alive = false;
            }
        }

        private void ReleasePooledMeshes()
        {
            for (int i = 0; i < meshPools.Count; i++)
            {
                BakedMeshPoolEntry e = meshPools[i];
                if (e.SmearMeshes != null)
                {
                    for (int s = 0; s < e.SmearMeshes.Length; s++) SafeDestroy(e.SmearMeshes[s]);
                }
                if (e.GhostMeshes != null)
                {
                    for (int g = 0; g < e.GhostMeshes.Length; g++) SafeDestroy(e.GhostMeshes[g]);
                }
            }
            meshPools.Clear();
            totalPooledMeshCount = 0;

            if (streakSlots != null)
            {
                for (int i = 0; i < streakSlots.Length; i++)
                {
                    if (streakSlots[i]?.Mesh != null) SafeDestroy(streakSlots[i].Mesh);
                }
                streakSlots = null;
            }
        }

        private Material ResolveMaterial()
        {
            if (smearMaterial != null) return smearMaterial;
            if (ownedFallbackMaterial == null)
            {
                Shader sh = Shader.Find(ShaderName);
                if (sh != null)
                {
                    ownedFallbackMaterial = new Material(sh) { name = "Runtime_SpeedBlitzSmearFallback" };
                }
            }
            return ownedFallbackMaterial;
        }

        private static Camera ResolveCamera(Camera explicitCam)
        {
            if (explicitCam != null) return explicitCam;
            if (GameCameraController.Active != null && GameCameraController.Active.DrivenCamera != null)
            {
                return GameCameraController.Active.DrivenCamera;
            }
            return Camera.main != null ? Camera.main : (Camera.allCamerasCount > 0 ? Camera.allCameras[0] : null);
        }

        private int CountAliveSmears()
        {
            if (smearSlots == null) return 0;
            int c = 0;
            for (int i = 0; i < smearSlots.Length; i++) if (smearSlots[i].Alive) c++;
            return c;
        }

        private int CountAliveGhosts()
        {
            if (ghostSlots == null) return 0;
            int c = 0;
            for (int i = 0; i < ghostSlots.Length; i++) if (ghostSlots[i].Alive) c++;
            return c;
        }

        private int CountAliveStreaks()
        {
            if (streakSlots == null) return 0;
            int c = 0;
            for (int i = 0; i < streakSlots.Length; i++) if (streakSlots[i].Alive) c++;
            return c;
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

        private static void SafeDestroy(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }
    }
}
