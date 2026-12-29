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

        [Header("Child References")]
        [SerializeField] private WindMove1DecalDriver corridorDecal;
        [SerializeField] private Transform[] voronoiPlates;
        [SerializeField] private ParticleSystem[] particleSystems;

        [Header("Flush Voronoi Micro-Relief Bounds")]
        [SerializeField, Min(0.02f)] private float platePopUpSec = 0.08f;
        [SerializeField, Min(0.2f)] private float plateHoldSec = 1.65f;
        [SerializeField, Min(0.08f)] private float plateSinkSec = 0.45f;
        [SerializeField, Range(0.02f, 0.10f)] private float maxVerticalLiftMeters = 0.085f;
        [SerializeField, Range(4f, 14f)] private float maxMicroTiltDegrees = 13.5f;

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

        private PlateAnim[] plateAnims;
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
        public float MaxConfiguredLift => maxVerticalLiftMeters;
        public float MaxConfiguredTiltDeg => maxMicroTiltDegrees;

        public void ConfigureReferences(
            WindMove1DecalDriver decal,
            Transform[] plates,
            ParticleSystem[] systems)
        {
            corridorDecal = decal;
            voronoiPlates = plates;
            particleSystems = systems;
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
            mpb = new MaterialPropertyBlock();
            initialized = true;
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

            // 3. Play continuous shear dust, gravel chips, and Beat 4 lingering mist & 34 floating motes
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
            corridorDecal?.StopAndReset();
            for (int i = 0; i < plateAnims.Length; i++)
            {
                plateAnims[i].Valid = false;
                SetPlateVisible(in plateAnims[i], false);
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

            if (!anyPlateAlive && !decalAlive && !psAlive)
            {
                active = false;
            }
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
