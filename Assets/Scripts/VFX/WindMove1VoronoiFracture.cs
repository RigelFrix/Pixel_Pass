using EtherealStar.Combat;
using UnityEngine;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Unified procedural Beat 3 &amp; Beat 4 ground-fracture + lingering-atmosphere cluster for Move 1.
    /// Replaces bulky parallel concrete curb rows and repeating circular spider stamps with:
    ///   1. ONE continuous elongated Voronoi fracture URP DecalProjector unzipping cleanly V = 0 -> 1
    ///   2. 7-8 flush, low-profile irregular Voronoi floor plates (matched to arena floor shader/color)
    ///      scattered organically inside the fracture corridor with subtle micro-buckling (4-14 deg, <=0.09m lift)
    ///   3. Continuous overlapping low-opacity ground-shear dust wave + tiny loose gravel chips
    ///   4. Beat 4 lingering airborne atmosphere: ultra-soft rising wind mist + 34 buoyant floating motes (2.0s+)
    /// Supports smooth multi-cast cross-fade retraction via <see cref="BeginEarlyRetract"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/VFX/Wind Move 1 Voronoi Fracture")]
    public sealed class WindMove1VoronoiFracture : MonoBehaviour
    {
        private static readonly int BaseMapStId = Shader.PropertyToID("_BaseMap_ST");
        private static readonly int SkidOpacityId = Shader.PropertyToID("_Opacity");
        private static readonly int SkidFadeId = Shader.PropertyToID("_Fade");
        private static readonly int SkidSeedId = Shader.PropertyToID("_Seed");

        private const int SkidTrackCount = 2;
        private const int SkidStationsPerTrack = 18;
        private const int SkidVertsPerTrack = SkidStationsPerTrack * 2;
        private const int SkidIndicesPerTrack = (SkidStationsPerTrack - 1) * 6;

        [Header("Child References")]
        [SerializeField] private WindMove1DecalDriver corridorDecal;
        [SerializeField] private Transform[] voronoiPlates;
        [SerializeField] private ParticleSystem[] particleSystems;
        [SerializeField] private MeshRenderer[] skidTrackRenderers;

        [Header("Flush Voronoi Micro-Relief Bounds")]
        [SerializeField, Min(0.02f)] private float platePopUpSec = 0.08f;
        [SerializeField, Min(0.2f)] private float plateHoldSec = 1.65f;
        [SerializeField, Min(0.08f)] private float plateSinkSec = 0.45f;
        [SerializeField, Range(0.02f, 0.10f)] private float maxVerticalLiftMeters = 0.085f;
        [SerializeField, Range(4f, 14f)] private float maxMicroTiltDegrees = 13.5f;

        [Header("Restrained Ground Skid / Scour Marks")]
        [Tooltip("Paints two narrow, feathered abrasion tracks along the corridor so speed blitzes feel grounded without overtaking the Voronoi cracks or dust.")]
        [SerializeField] private bool enableSubtleSkidMarks = true;
        [SerializeField, Range(0f, 0.85f)] private float skidMarkOpacity = 0.42f;
        [SerializeField, Range(0.08f, 0.45f)] private float skidMarkWidth = 0.23f;
        [SerializeField, Min(0.04f)] private float skidMarkRevealSec = 0.17f;
        [SerializeField, Min(0.2f)] private float skidMarkHoldSec = 1.35f;
        [SerializeField, Min(0.1f)] private float skidMarkFadeSec = 0.65f;
        [SerializeField, Range(0.005f, 0.04f)] private float skidSurfaceOffset = 0.015f;

        private struct PlateAnim
        {
            public Transform Root;
            public MeshRenderer Renderer;
            public bool Valid;
            public Vector3 GroundWorldPos;
            public Vector3 GroundNormal;
            public Quaternion BaseWorldRot;
            public Quaternion TiltedWorldRot;
            public Vector3 Scale;
            public float DelaySec;
            public float LiftMeters;
            public float HoldDuration;
        }

        private sealed class SkidTrackRuntime
        {
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public Mesh Mesh;
            public MaterialPropertyBlock Mpb;
            public Vector3[] Verts;
            public Vector2[] Uvs;
            public Color[] Colors;
            public int[] Tris;
            public float[] StationNormZ;
            public float[] BasePressures;
            public float Seed;
            public float ColorSeed01;
            public float HoldDuration;
            public bool Valid;
            public bool FullyRevealed;
        }

        private PlateAnim[] plateAnims;
        private SkidTrackRuntime[] skidTracks;
        private MaterialPropertyBlock mpb;
        private readonly RaycastHit[] rayHits = new RaycastHit[12];
        private bool initialized;
        private bool active;
        private float elapsed;
        private bool earlyRetracting;
        private float earlyRetractElapsed;
        private float earlyRetractDuration;

        public bool IsActive => active;
        public WindMove1DecalDriver CorridorDecal => corridorDecal;
        public int PlateSlotCount => voronoiPlates != null ? voronoiPlates.Length : 0;
        public int ActivePlateCount { get; private set; }
        public int SkidTrackSlotCount => skidTrackRenderers != null ? skidTrackRenderers.Length : 0;
        public int ActiveSkidTrackCount { get; private set; }
        public float ConfiguredSkidOpacity => skidMarkOpacity;
        public float MaxConfiguredLift => maxVerticalLiftMeters;
        public float MaxConfiguredTiltDeg => maxMicroTiltDegrees;

        public void ConfigureReferences(
            WindMove1DecalDriver decal,
            Transform[] plates,
            ParticleSystem[] systems,
            MeshRenderer[] skidRenderers = null)
        {
            corridorDecal = decal;
            voronoiPlates = plates;
            particleSystems = systems;
            skidTrackRenderers = skidRenderers;
        }

        private void OnDestroy()
        {
            if (skidTracks != null)
            {
                for (int i = 0; i < skidTracks.Length; i++)
                {
                    if (skidTracks[i]?.Mesh != null)
                    {
                        if (Application.isPlaying) Destroy(skidTracks[i].Mesh);
                        else DestroyImmediate(skidTracks[i].Mesh);
                        skidTracks[i].Mesh = null;
                    }
                }
            }
        }

        private void EnsureInitialized()
        {
            if (initialized) return;
            if (corridorDecal == null) corridorDecal = GetComponentInChildren<WindMove1DecalDriver>(true);
            if (particleSystems == null || particleSystems.Length == 0)
            {
                particleSystems = GetComponentsInChildren<ParticleSystem>(true);
            }
            int count = voronoiPlates != null ? voronoiPlates.Length : 0;
            plateAnims = new PlateAnim[count];
            for (int i = 0; i < count; i++)
            {
                Transform t = voronoiPlates[i];
                plateAnims[i].Root = t;
                plateAnims[i].Renderer = t != null ? t.GetComponentInChildren<MeshRenderer>(true) : null;
            }
            InitializeSkidTracks();
            mpb = new MaterialPropertyBlock();
            initialized = true;
        }

        private void InitializeSkidTracks()
        {
            int count = skidTrackRenderers != null ? Mathf.Min(SkidTrackCount, skidTrackRenderers.Length) : 0;
            skidTracks = new SkidTrackRuntime[count];
            for (int i = 0; i < count; i++)
            {
                MeshRenderer mr = skidTrackRenderers[i];
                if (mr == null) continue;
                MeshFilter mf = mr.GetComponent<MeshFilter>();
                if (mf == null) mf = mr.gameObject.AddComponent<MeshFilter>();

                Mesh m = new Mesh
                {
                    name = $"WindMove1_SkidTrack_{i}_Runtime",
                    hideFlags = HideFlags.DontSave
                };
                m.MarkDynamic();

                int[] tris = new int[SkidIndicesPerTrack];
                int tIdx = 0;
                for (int s = 0; s < SkidStationsPerTrack - 1; s++)
                {
                    int v0 = s * 2;
                    int v1 = v0 + 1;
                    int v2 = v0 + 2;
                    int v3 = v0 + 3;
                    tris[tIdx++] = v0;
                    tris[tIdx++] = v2;
                    tris[tIdx++] = v1;
                    tris[tIdx++] = v1;
                    tris[tIdx++] = v2;
                    tris[tIdx++] = v3;
                }

                Vector3[] verts = new Vector3[SkidVertsPerTrack];
                Vector2[] uvs = new Vector2[SkidVertsPerTrack];
                Color[] colors = new Color[SkidVertsPerTrack];
                m.vertices = verts;
                m.uv = uvs;
                m.colors = colors;
                m.triangles = tris;
                mf.sharedMesh = m;
                mr.enabled = false;

                skidTracks[i] = new SkidTrackRuntime
                {
                    Filter = mf,
                    Renderer = mr,
                    Mesh = m,
                    Mpb = new MaterialPropertyBlock(),
                    Verts = verts,
                    Uvs = uvs,
                    Colors = colors,
                    Tris = tris,
                    StationNormZ = new float[SkidStationsPerTrack],
                    BasePressures = new float[SkidStationsPerTrack],
                };
            }
        }

        /// <summary>
        /// Spawns the continuous Voronoi floor fracture + scattered flush plates + shear dust + Beat 4 atmosphere
        /// aligned cleanly along the raycasted floor corridor.
        /// </summary>
        public void Play(
            Vector3 feetOrigin,
            Vector3 flatForward,
            float effectiveRange,
            float scale,
            LayerMask groundLayers,
            Transform ignoreRoot,
            int castSeed)
        {
            EnsureInitialized();

            float s = Mathf.Max(0.30f, scale);
            float corridorLen = Mathf.Clamp(effectiveRange + 0.75f * s, 2.0f * s, 10.2f * s);
            float corridorWidth = 4.6f * s;

            Vector3 fwd = new Vector3(flatForward.x, 0f, flatForward.z);
            if (fwd.sqrMagnitude < 1e-5f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

            // Sample corridor center floor normal & height
            Vector3 centerProbe = feetOrigin + fwd * (corridorLen * 0.48f);
            bool hitCenter = TrySampleFloor(centerProbe, groundLayers, ignoreRoot, out Vector3 centerPos, out Vector3 centerNormal);
            if (!hitCenter)
            {
                centerPos = new Vector3(centerProbe.x, feetOrigin.y, centerProbe.z);
                centerNormal = Vector3.up;
            }

            Vector3 projFwd = Vector3.ProjectOnPlane(fwd, centerNormal);
            if (projFwd.sqrMagnitude < 1e-5f) projFwd = fwd;
            projFwd.Normalize();

            transform.SetPositionAndRotation(centerPos, Quaternion.LookRotation(projFwd, centerNormal));
            transform.localScale = Vector3.one * s;

            // 1. Single continuous Voronoi corridor URP DecalProjector (V = 0 at origin -> V = 1 at tip)
            if (corridorDecal != null)
            {
                corridorDecal.PlayCorridor(centerPos, centerNormal, projFwd, corridorWidth, corridorLen);
            }

            // 2. 7-8 organically scattered flush irregular Voronoi plates (NO symmetric curb rows!)
            ActivePlateCount = 0;
            Vector2[] placedXZ = new Vector2[plateAnims.Length];
            int placedCount = 0;

            for (int i = 0; i < plateAnims.Length; i++)
            {
                ref PlateAnim anim = ref plateAnims[i];
                anim.Valid = false;
                if (anim.Root == null) continue;

                float rA = Hash01(castSeed * 97 + i * 31 + 7);
                float rB = Hash01(castSeed * 131 + i * 53 + 19);
                float rC = Hash01(castSeed * 173 + i * 71 + 41);
                float rD = Hash01(castSeed * 211 + i * 89 + 67);

                // Distribute non-uniformly along corridor length (avoiding rigid spacing or parallel rails)
                float baseFrac = (i + 0.35f + (rA - 0.5f) * 0.55f) / Mathf.Max(1f, plateAnims.Length);
                float zDist = Mathf.Lerp(0.75f * s, Mathf.Max(1.4f * s, corridorLen - 0.70f * s), Mathf.Clamp01(baseFrac));
                float taper = Mathf.Sin(Mathf.PI * Mathf.Clamp01(baseFrac));
                float maxLat = (0.35f + 1.05f * Mathf.Pow(taper, 0.7f)) * s;
                float xOff = (rB * 2f - 1f) * maxLat;

                // Keep plates organically separated so tiles never clip awkwardly into each other
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    bool overlap = false;
                    for (int k = 0; k < placedCount; k++)
                    {
                        float dx = xOff - placedXZ[k].x;
                        float dz = zDist - placedXZ[k].y;
                        if (dx * dx + dz * dz < (0.88f * s) * (0.88f * s))
                        {
                            overlap = true;
                            break;
                        }
                    }
                    if (!overlap) break;
                    xOff = -xOff * 0.75f + (Hash01(castSeed * 41 + i * 17 + attempt * 23) - 0.5f) * maxLat;
                }

                Vector3 plateProbe = feetOrigin + fwd * zDist + right * xOff;
                if (!TrySampleFloor(plateProbe, groundLayers, ignoreRoot, out Vector3 plateGround, out Vector3 plateNorm))
                {
                    SetPlateVisible(in anim, false);
                    continue;
                }

                placedXZ[placedCount++] = new Vector2(xOff, zDist);

                float yawDeg = rC * 360f;
                Quaternion alignFloor = Quaternion.FromToRotation(Vector3.up, plateNorm);
                Quaternion baseRot = alignFloor * Quaternion.Euler(0f, yawDeg, 0f);

                // Strictly subtle micro-buckling (4-14 deg max, random tilt direction biased slightly away from trench spine)
                float tiltDeg = Mathf.Lerp(4.0f, maxMicroTiltDegrees, rD);
                Vector3 outwardAxis = Vector3.Cross(plateNorm, (xOff >= 0f ? right : -right) + projFwd * ((rA - 0.5f) * 0.8f));
                if (outwardAxis.sqrMagnitude < 1e-4f) outwardAxis = projFwd;
                outwardAxis.Normalize();
                Quaternion tiltRot = Quaternion.AngleAxis(tiltDeg, outwardAxis) * baseRot;

                float xzScale = Mathf.Lerp(0.64f, 1.32f, rB);
                float yScale = Mathf.Lerp(0.88f, 1.08f, rC);
                anim.Valid = true;
                anim.GroundWorldPos = plateGround;
                anim.GroundNormal = plateNorm;
                anim.BaseWorldRot = baseRot;
                anim.TiltedWorldRot = tiltRot;
                anim.Scale = new Vector3(xzScale, yScale, xzScale) * s;
                // Strictly tiny vertical lift (0.03-0.085m) so plates read as fractured floor tiles, never tall blocks!
                anim.LiftMeters = Mathf.Lerp(0.030f, maxVerticalLiftMeters, rD) * s;
                anim.HoldDuration = plateHoldSec + Mathf.Lerp(-0.14f, 0.22f, rA);
                // Synchronize plate pop-up with the 0.16s EaseOutExpo wavefront passing its Z distance!
                float zNorm = Mathf.Clamp01(zDist / Mathf.Max(0.5f, corridorLen));
                anim.DelaySec = 0.16f * (zNorm * zNorm * 0.72f);

                // Harmonize Gym_Floor grid texture alignment on top face via MaterialPropertyBlock
                if (anim.Renderer != null && mpb != null)
                {
                    anim.Renderer.GetPropertyBlock(mpb);
                    mpb.SetVector(BaseMapStId, new Vector4(1f, 1f, plateGround.x * 0.10f, plateGround.z * 0.10f));
                    anim.Renderer.SetPropertyBlock(mpb);
                }

                ActivePlateCount++;
                UpdatePlate(in anim, 0f);
            }

            // 2B. Build 2 restrained, narrow, ground-conforming abrasion skid tracks flanking the fracture spine
            BuildSubtleSkidTracks(feetOrigin, fwd, right, corridorLen, s, groundLayers, ignoreRoot, castSeed);

            // 3. Play continuous shear dust, flying ground chunks, gravel chips, and Beat 4 lingering mist & 34 floating motes
            if (particleSystems != null)
            {
                for (int i = 0; i < particleSystems.Length; i++)
                {
                    ParticleSystem ps = particleSystems[i];
                    if (ps == null) continue;
                    ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                    ps.Clear(false);
                    ps.Play(false);
                }
            }

            elapsed = 0f;
            earlyRetracting = false;
            earlyRetractElapsed = 0f;
            active = true;
        }

        /// <summary>Smoothly retracts plates and cross-fades the Voronoi decal on rapid multi-cast.</summary>
        public void BeginEarlyRetract(float durationSec = 0.22f)
        {
            if (!active || earlyRetracting) return;
            earlyRetracting = true;
            earlyRetractElapsed = 0f;
            earlyRetractDuration = Mathf.Max(0.08f, durationSec);
            corridorDecal?.BeginEarlyFadeOut(earlyRetractDuration);
        }

        public void StopAndReset()
        {
            EnsureInitialized();
            active = false;
            earlyRetracting = false;
            elapsed = 0f;
            ActivePlateCount = 0;
            ActiveSkidTrackCount = 0;
            corridorDecal?.StopAndReset();
            for (int i = 0; i < plateAnims.Length; i++)
            {
                plateAnims[i].Valid = false;
                SetPlateVisible(in plateAnims[i], false);
            }
            if (skidTracks != null)
            {
                for (int i = 0; i < skidTracks.Length; i++)
                {
                    if (skidTracks[i] == null) continue;
                    skidTracks[i].Valid = false;
                    if (skidTracks[i].Renderer != null) skidTracks[i].Renderer.enabled = false;
                }
            }
            if (particleSystems != null)
            {
                for (int i = 0; i < particleSystems.Length; i++)
                {
                    ParticleSystem ps = particleSystems[i];
                    if (ps == null) continue;
                    ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                    ps.Clear(false);
                }
            }
        }

        public void Tick(float deltaTime)
        {
            if (!active || deltaTime < 0f) return;

            elapsed += deltaTime;
            if (earlyRetracting) earlyRetractElapsed += deltaTime;

            bool anyPlateAlive = false;
            for (int i = 0; i < plateAnims.Length; i++)
            {
                if (plateAnims[i].Valid && UpdatePlate(in plateAnims[i], elapsed))
                {
                    anyPlateAlive = true;
                }
            }

            corridorDecal?.Tick(deltaTime);
            bool decalAlive = corridorDecal != null && corridorDecal.IsActive;

            bool anySkidAlive = UpdateSkidTracks(elapsed);

            bool psAlive = false;
            if (particleSystems != null)
            {
                for (int i = 0; i < particleSystems.Length; i++)
                {
                    ParticleSystem ps = particleSystems[i];
                    if (ps != null && ps.IsAlive(false))
                    {
                        psAlive = true;
                        break;
                    }
                }
            }

            if (!anyPlateAlive && !decalAlive && !anySkidAlive && !psAlive)
            {
                active = false;
            }
        }

        private void BuildSubtleSkidTracks(
            Vector3 feetOrigin,
            Vector3 fwd,
            Vector3 right,
            float corridorLen,
            float scale,
            LayerMask groundLayers,
            Transform ignoreRoot,
            int castSeed)
        {
            ActiveSkidTrackCount = 0;
            if (skidTracks == null || skidTracks.Length == 0) return;

            if (!enableSubtleSkidMarks || skidMarkOpacity <= 0.005f)
            {
                for (int i = 0; i < skidTracks.Length; i++)
                {
                    if (skidTracks[i] == null) continue;
                    skidTracks[i].Valid = false;
                    if (skidTracks[i].Renderer != null) skidTracks[i].Renderer.enabled = false;
                }
                return;
            }

            for (int t = 0; t < skidTracks.Length; t++)
            {
                SkidTrackRuntime track = skidTracks[t];
                if (track == null || track.Mesh == null || track.Renderer == null) continue;

                float sideSign = (t == 0) ? -1f : 1f;
                float r0 = Hash01(castSeed * 67 + t * 29 + 13);
                float r1 = Hash01(castSeed * 109 + t * 47 + 31);
                float r2 = Hash01(castSeed * 149 + t * 73 + 59);

                // Asymmetric staggered start/end & lateral spacing so the two scuff tracks feel hand-drawn & organic
                float zStart = Mathf.Lerp(0.05f, 0.55f, r0) * scale;
                float zEnd = Mathf.Max(zStart + 1.8f * scale, corridorLen - Mathf.Lerp(0.25f, 1.10f, r1) * scale);
                float baseLateral = Mathf.Lerp(0.26f, 0.42f, r2) * scale * sideSign;
                float halfWidthBase = Mathf.Clamp(skidMarkWidth * 0.5f, 0.04f, 0.24f) * scale;

                track.Seed = 1.0f + r0 * 47.0f + t * 19.3f;
                track.ColorSeed01 = r1;
                track.HoldDuration = skidMarkHoldSec + Mathf.Lerp(-0.10f, 0.14f, r2);
                track.FullyRevealed = false;

                float accumDist = 0f;
                Vector3 prevCenter = Vector3.zero;
                bool anyValidSample = false;

                for (int s = 0; s < SkidStationsPerTrack; s++)
                {
                    float u = s / (float)(SkidStationsPerTrack - 1);
                    float zDist = Mathf.Lerp(zStart, zEnd, u);
                    float waveLat = Mathf.Sin(u * Mathf.PI * 2.15f + r0 * 6.28f) * (0.075f * scale);
                    float flareOut = Mathf.Pow(u, 1.4f) * (0.14f * scale) * sideSign;
                    float xOff = baseLateral + waveLat + flareOut;

                    Vector3 probe = feetOrigin + fwd * zDist + right * xOff;
                    if (!TrySampleFloor(probe, groundLayers, ignoreRoot, out Vector3 floorPos, out Vector3 floorNorm))
                    {
                        floorPos = new Vector3(probe.x, feetOrigin.y, probe.z);
                        floorNorm = Vector3.up;
                    }
                    else
                    {
                        anyValidSample = true;
                    }

                    Vector3 centerWS = floorPos + floorNorm * skidSurfaceOffset;
                    if (s > 0) accumDist += Vector3.Distance(prevCenter, centerWS);
                    prevCenter = centerWS;

                    Vector3 trackFwd = Vector3.ProjectOnPlane(fwd, floorNorm);
                    if (trackFwd.sqrMagnitude < 1e-5f) trackFwd = fwd;
                    trackFwd.Normalize();
                    Vector3 trackRight = Vector3.Cross(floorNorm, trackFwd).normalized;

                    // Slightly firmer scuff at takeoff push-off (u ~ 0.08..0.28) and landing dig-in (u ~ 0.78..0.94),
                    // deliberately lighter across the mid-corridor so the Voronoi cracks stay the hero read!
                    float entryFade = Mathf.Clamp01(u / 0.09f);
                    float exitFade = Mathf.Clamp01((1f - u) / 0.11f);
                    float kickoffBoost = Mathf.Exp(-Mathf.Pow((u - 0.14f) / 0.14f, 2f)) * 0.34f;
                    float brakeBoost = Mathf.Exp(-Mathf.Pow((u - 0.86f) / 0.12f, 2f)) * 0.30f;
                    float basePressure = Mathf.Clamp01((0.46f + kickoffBoost + brakeBoost) * entryFade * exitFade);

                    float hw = halfWidthBase * Mathf.Lerp(0.76f, 1.18f, basePressure);
                    Vector3 leftLS = transform.InverseTransformPoint(centerWS - trackRight * hw);
                    Vector3 rightLS = transform.InverseTransformPoint(centerWS + trackRight * hw);

                    int vi = s * 2;
                    track.Verts[vi] = leftLS;
                    track.Verts[vi + 1] = rightLS;
                    track.Uvs[vi] = new Vector2(accumDist, 0f);
                    track.Uvs[vi + 1] = new Vector2(accumDist, 1f);
                    track.StationNormZ[s] = Mathf.Clamp01(zDist / Mathf.Max(0.5f, corridorLen));
                    track.BasePressures[s] = basePressure;

                    // Start unrevealed (pressure = 0) so the skid unzips dynamically with the wavefront
                    Color c0 = new Color(0f, 0f, track.ColorSeed01, 1f);
                    track.Colors[vi] = c0;
                    track.Colors[vi + 1] = c0;
                }

                track.Valid = anyValidSample;
                if (!track.Valid)
                {
                    track.Renderer.enabled = false;
                    continue;
                }

                track.Mesh.vertices = track.Verts;
                track.Mesh.uv = track.Uvs;
                track.Mesh.colors = track.Colors;
                track.Mesh.RecalculateBounds();

                track.Renderer.enabled = true;
                track.Renderer.GetPropertyBlock(track.Mpb);
                track.Mpb.SetFloat(SkidOpacityId, skidMarkOpacity);
                track.Mpb.SetFloat(SkidFadeId, 1f);
                track.Mpb.SetFloat(SkidSeedId, track.Seed);
                track.Renderer.SetPropertyBlock(track.Mpb);
                ActiveSkidTrackCount++;
            }
        }

        private bool UpdateSkidTracks(float tGlobal)
        {
            ActiveSkidTrackCount = 0;
            if (skidTracks == null || skidTracks.Length == 0) return false;

            float revealT = Mathf.Clamp01(tGlobal / Mathf.Max(0.02f, skidMarkRevealSec));
            float revealHead = revealT >= 1f ? 1.15f : (1f - Mathf.Pow(2f, -7.8f * revealT)) * 1.12f;

            bool anyAlive = false;
            for (int t = 0; t < skidTracks.Length; t++)
            {
                SkidTrackRuntime track = skidTracks[t];
                if (track == null || !track.Valid || track.Renderer == null || track.Mesh == null) continue;

                float fade;
                if (earlyRetracting)
                {
                    float ru = Mathf.Clamp01(earlyRetractElapsed / earlyRetractDuration);
                    fade = 1f - ru * ru;
                }
                else
                {
                    float fadeStart = skidMarkRevealSec + track.HoldDuration;
                    if (tGlobal < fadeStart)
                    {
                        fade = 1f;
                    }
                    else
                    {
                        float ft = Mathf.Clamp01((tGlobal - fadeStart) / Mathf.Max(0.05f, skidMarkFadeSec));
                        fade = 1f - ft * ft;
                    }
                }

                if (fade <= 0.004f)
                {
                    track.Valid = false;
                    track.Renderer.enabled = false;
                    continue;
                }

                if (!track.FullyRevealed)
                {
                    bool allDone = true;
                    for (int s = 0; s < SkidStationsPerTrack; s++)
                    {
                        float stationRev = Mathf.Clamp01((revealHead - track.StationNormZ[s]) / 0.14f);
                        if (stationRev < 0.999f) allDone = false;
                        float p = track.BasePressures[s] * stationRev;
                        Color c = new Color(p, 0f, track.ColorSeed01, 1f);
                        int vi = s * 2;
                        track.Colors[vi] = c;
                        track.Colors[vi + 1] = c;
                    }
                    track.Mesh.colors = track.Colors;
                    if (allDone && revealT >= 1f) track.FullyRevealed = true;
                }

                track.Renderer.enabled = true;
                track.Renderer.GetPropertyBlock(track.Mpb);
                track.Mpb.SetFloat(SkidOpacityId, skidMarkOpacity);
                track.Mpb.SetFloat(SkidFadeId, fade);
                track.Mpb.SetFloat(SkidSeedId, track.Seed);
                track.Renderer.SetPropertyBlock(track.Mpb);

                anyAlive = true;
                ActiveSkidTrackCount++;
            }

            return anyAlive;
        }

        private bool UpdatePlate(in PlateAnim anim, float tGlobal)
        {
            if (anim.Root == null || !anim.Valid) return false;

            float t = tGlobal - anim.DelaySec;
            if (t < 0f)
            {
                SetPlateVisible(in anim, false);
                return !earlyRetracting;
            }

            float pop = Mathf.Max(0.02f, platePopUpSec);
            float holdEnd = pop + Mathf.Max(0.1f, anim.HoldDuration);
            float sinkEnd = holdEnd + Mathf.Max(0.05f, plateSinkSec);

            float liftFrac;
            if (earlyRetracting)
            {
                float ru = Mathf.Clamp01(earlyRetractElapsed / earlyRetractDuration);
                liftFrac = 1f - ru * ru;
                if (ru >= 1f)
                {
                    SetPlateVisible(in anim, false);
                    return false;
                }
            }
            else if (t >= sinkEnd)
            {
                SetPlateVisible(in anim, false);
                return false;
            }
            else if (t < pop)
            {
                float u = Mathf.Clamp01(t / pop);
                float c1 = 1.45f;
                float c3 = c1 + 1f;
                liftFrac = 1f + c3 * Mathf.Pow(u - 1f, 3f) + c1 * Mathf.Pow(u - 1f, 2f);
            }
            else if (t < holdEnd)
            {
                liftFrac = 1f;
            }
            else
            {
                float u = Mathf.Clamp01((t - holdEnd) / Mathf.Max(0.05f, plateSinkSec));
                liftFrac = 1f - u * u;
            }

            SetPlateVisible(in anim, true);
            // Flush beneath y=0 when buried (-0.018m) -> subtle micro-lift (0.03-0.085m) when buckled
            float yOffset = Mathf.LerpUnclamped(-0.018f, anim.LiftMeters, liftFrac);
            anim.Root.SetPositionAndRotation(
                anim.GroundWorldPos + anim.GroundNormal * yOffset,
                Quaternion.SlerpUnclamped(anim.BaseWorldRot, anim.TiltedWorldRot, Mathf.Clamp01(liftFrac)));
            anim.Root.localScale = anim.Scale;
            return true;
        }

        private bool TrySampleFloor(Vector3 probe, LayerMask layers, Transform ignoreRoot, out Vector3 hitPos, out Vector3 hitNormal)
        {
            int count = Physics.RaycastNonAlloc(probe + Vector3.up * 1.6f, Vector3.down, rayHits, 5.5f, layers, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            int bestIdx = -1;
            for (int i = 0; i < count; i++)
            {
                Collider col = rayHits[i].collider;
                if (col == null) continue;
                if (ignoreRoot != null && col.transform.IsChildOf(ignoreRoot)) continue;
                if (col is CharacterController ||
                    col.GetComponentInParent<ICombatTarget>() != null ||
                    col.GetComponentInParent<ICombatImpactReceiver>() != null)
                {
                    continue;
                }
                if (rayHits[i].normal.y < 0.45f) continue;
                if (rayHits[i].distance < bestDist)
                {
                    bestDist = rayHits[i].distance;
                    bestIdx = i;
                }
            }

            if (bestIdx >= 0)
            {
                hitPos = rayHits[bestIdx].point;
                hitNormal = rayHits[bestIdx].normal.sqrMagnitude > 1e-5f ? rayHits[bestIdx].normal.normalized : Vector3.up;
                return true;
            }

            hitPos = probe;
            hitNormal = Vector3.up;
            return false;
        }

        private static void SetPlateVisible(in PlateAnim anim, bool visible)
        {
            if (anim.Renderer != null && anim.Renderer.enabled != visible)
            {
                anim.Renderer.enabled = visible;
            }
        }

        private static float Hash01(int seed)
        {
            uint x = (uint)(seed * 747796405 + 2891336453);
            x = ((x >> ((int)((x >> 28) + 4))) ^ x) * 277803737u;
            x = (x >> 22) ^ x;
            return (x & 0x00FFFFFFu) / 16777215f;
        }
    }
}
