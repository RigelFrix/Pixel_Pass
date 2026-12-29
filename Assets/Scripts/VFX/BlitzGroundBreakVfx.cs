using EtherealStar.CameraRig;
using UnityEngine;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Reusable, entity-agnostic ground-breaking VFX driver for high-speed blitz dashes and heavy
    /// lunging thrusts (e.g. ChargedPierce speed blitz). Wraps Pixel_Pass's zero-GC
    /// <see cref="HeavyGroundSkidVfx"/> to rip open a continuous excavated ground furrow, erupt paired
    /// opaque 3D lifted floor slabs along both sides of the blitz corridor, launch chiseled 3D rocks
    /// + low ground dust at launch kickoff, and erupt a front braking rim when the blitz slams to a stop.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(174)]
    [AddComponentMenu("Ethereal Star/VFX/Blitz Ground Break VFX")]
    public sealed class BlitzGroundBreakVfx : MonoBehaviour
    {
        [Header("Ground Detection & Scale")]
        [SerializeField] private LayerMask groundLayers = ~0;
        [Range(0.5f, 3.0f)] [SerializeField] private float bodyScale = 1.08f;

        [Header("Default Blitz Fracture Tuning")]
        [SerializeField] private bool enableGroundBreak = true;
        [Range(0.5f, 3.5f)] [SerializeField] private float defaultMarkWidth = 1.42f;
        [Range(0.10f, 0.65f)] [SerializeField] private float defaultSlabHeight = 0.26f;
        [Range(0.6f, 6.0f)] [SerializeField] private float holdDurationSec = 2.60f;
        [Range(0.4f, 4.0f)] [SerializeField] private float fadeDurationSec = 1.40f;
        [Range(0f, 80f)] [SerializeField] private float rockSpawnRate = 48f;
        [Range(0.35f, 1.5f)] [SerializeField] private float rockSizeScale = 0.72f;
        [Range(2f, 14f)] [SerializeField] private float rockLaunchSpeed = 7.6f;
        [Range(0f, 0.45f)] [SerializeField] private float launchCameraShake = 0.16f;
        [Range(0f, 0.45f)] [SerializeField] private float brakeCameraShake = 0.14f;

        private readonly RaycastHit[] floorHits = new RaycastHit[12];
        private HeavyGroundSkidVfx groundSkidVfx;
        private Transform leftFootBone;
        private Transform rightFootBone;
        private bool bonesResolved;

        private bool blitzActive;
        private bool hasPrevPos;
        private Vector3 prevRootPos;
        private Vector3 lastRushDir = Vector3.forward;
        private HeavyGroundSkidSettings activeSettings;

        public HeavyGroundSkidVfx UnderlyingSkidVfx => groundSkidVfx;
        public bool IsBlitzBreaking => blitzActive;
        public bool HasActiveEffects => groundSkidVfx != null && groundSkidVfx.HasActiveEffects;
        public int ActiveGougeStripCount => groundSkidVfx != null ? groundSkidVfx.ActiveGougeStripCount : 0;
        public int ActiveLiftedCubeCount => groundSkidVfx != null ? groundSkidVfx.ActiveLiftedCubeCount : 0;
        public int ActiveRockCount => groundSkidVfx != null ? groundSkidVfx.ActiveRockCount : 0;
        public int TotalGougeStripsCreated => groundSkidVfx != null ? groundSkidVfx.TotalGougeStripsCreated : 0;
        public int TotalLiftedCubesSpawned => groundSkidVfx != null ? groundSkidVfx.TotalLiftedCubesSpawned : 0;
        public int TotalRocksSpawned => groundSkidVfx != null ? groundSkidVfx.TotalRocksSpawned : 0;

        public void Configure(LayerMask layers, float actorBodyScale = 1.08f)
        {
            groundLayers = layers;
            bodyScale = Mathf.Clamp(actorBodyScale, 0.5f, 3.0f);
            ResolveFootBones();
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnDisable()
        {
            blitzActive = false;
            hasPrevPos = false;
            groundSkidVfx?.ClearAll();
        }

        private void OnDestroy()
        {
            groundSkidVfx?.Dispose();
            groundSkidVfx = null;
        }

        public void EnsureInitialized()
        {
            groundSkidVfx ??= new HeavyGroundSkidVfx();
            if (!bonesResolved)
            {
                ResolveFootBones();
            }
        }

        /// <summary>
        /// Steps active blitz ground fracture plowing or smoothly fades existing broken floor slabs.
        /// Call from LateUpdate right after Animator &amp; movement evaluation.
        /// </summary>
        public void StepAndRender(
            float dt,
            bool activeBlitzNow,
            Vector3 rushForward,
            float overrideWidth = -1f,
            float overrideSlabHeight = -1f,
            Camera activeCamera = null)
        {
            if (dt < 0f) return;
            EnsureInitialized();

            if (!enableGroundBreak)
            {
                activeBlitzNow = false;
            }

            Vector3 flatFwd = rushForward.sqrMagnitude > 1e-4f
                ? new Vector3(rushForward.x, 0f, rushForward.z).normalized
                : (transform.forward.sqrMagnitude > 1e-4f ? new Vector3(transform.forward.x, 0f, transform.forward.z).normalized : Vector3.forward);

            float width = overrideWidth > 0.25f ? overrideWidth : defaultMarkWidth;
            float slabH = overrideSlabHeight > 0.05f ? overrideSlabHeight : defaultSlabHeight;

            HeavyGroundSkidSettings settings = new HeavyGroundSkidSettings(
                enabled: enableGroundBreak,
                minSpeed: 1.5f,
                markWidth: width,
                markHoldSec: holdDurationSec,
                markFadeSec: fadeDurationSec,
                rockSpawnRate: rockSpawnRate,
                rockSizeScale: rockSizeScale,
                rockLaunchSpeed: rockLaunchSpeed,
                liftedCubeHeight: slabH);

            Vector3 currPos = transform.position;
            Vector3 driveVel = Vector3.zero;

            if (activeBlitzNow)
            {
                bool startingNewBlitz = !blitzActive;
                Vector3 rawVel = (!startingNewBlitz && hasPrevPos && dt > 1e-5f) ? (currPos - prevRootPos) / dt : Vector3.zero;
                rawVel.y = 0f;
                float rawSpd = rawVel.magnitude;
                Vector3 dir = (!startingNewBlitz && rawSpd > 0.8f) ? (rawVel / rawSpd) : flatFwd;
                lastRushDir = dir;

                // Floor speed during the active blitz window so launch/brake transition frames never seal prematurely
                float effectiveSpeed = Mathf.Max(rawSpd, 11.5f);
                driveVel = dir * effectiveSpeed;

                if (startingNewBlitz)
                {
                    // Explosive takeoff kickoff crater burst right under launch boots!
                    groundSkidVfx.TriggerStompBurst(
                        currPos,
                        leftFootBone,
                        rightFootBone,
                        dir,
                        bodyScale,
                        in settings,
                        SampleGround);

                    CameraImpulseFeedback camImpulse = CameraImpulseFeedback.Active;
                    if (camImpulse != null && launchCameraShake > 0.001f)
                    {
                        camImpulse.AddShake(launchCameraShake);
                        camImpulse.AddVerticalImpact(launchCameraShake * 0.30f);
                    }
                }

                activeSettings = settings;
                blitzActive = true;
                hasPrevPos = true;
                prevRootPos = currPos;
            }
            else if (blitzActive)
            {
                // Braking slam burst as the lead boot stomps down to halt the blitz!
                groundSkidVfx.TriggerStompBurst(
                    currPos,
                    leftFootBone,
                    rightFootBone,
                    lastRushDir,
                    bodyScale,
                    in activeSettings,
                    SampleGround);

                CameraImpulseFeedback camImpulse = CameraImpulseFeedback.Active;
                if (camImpulse != null && brakeCameraShake > 0.001f)
                {
                    camImpulse.AddShake(brakeCameraShake);
                    camImpulse.AddVerticalImpact(brakeCameraShake * 0.34f);
                }

                blitzActive = false;
                hasPrevPos = false;
            }
            else
            {
                hasPrevPos = false;
            }

            // Only invoke HeavyGroundSkidVfx.StepAndRender when actively breaking OR when existing craters/slabs/rocks are fading
            if (blitzActive || groundSkidVfx.HasActiveEffects)
            {
                Camera cam = activeCamera != null ? activeCamera : ResolveActiveCamera();
                groundSkidVfx.StepAndRender(
                    dt,
                    transform,
                    leftFootBone,
                    rightFootBone,
                    driveVel,
                    bodyScale,
                    blitzActive ? settings : activeSettings,
                    SampleGround,
                    cam,
                    gameObject.layer);
            }
        }

        /// <summary>Seals any active blitz furrow cleanly (e.g. if deflected/staggered mid-blitz) without popping existing debris.</summary>
        public void EndActiveBlitz()
        {
            hasPrevPos = false;
            if (!blitzActive) return;
            blitzActive = false;
            if (groundSkidVfx != null)
            {
                Camera cam = ResolveActiveCamera();
                groundSkidVfx.StepAndRender(
                    0.001f,
                    transform,
                    leftFootBone,
                    rightFootBone,
                    Vector3.zero,
                    bodyScale,
                    activeSettings,
                    SampleGround,
                    cam,
                    gameObject.layer);
            }
        }

        public void ClearAll()
        {
            blitzActive = false;
            hasPrevPos = false;
            groundSkidVfx?.ClearAll();
        }

        private void ResolveFootBones()
        {
            bonesResolved = true;
            Animator anim = GetComponentInChildren<Animator>(true);
            if (anim != null && anim.isHuman)
            {
                leftFootBone = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
                rightFootBone = anim.GetBoneTransform(HumanBodyBones.RightFoot);
            }
        }

        private bool SampleGround(Vector3 worldPos, float scale, out Vector3 groundPoint, out Vector3 groundNormal)
        {
            Vector3 origin = new Vector3(worldPos.x, worldPos.y + 1.15f, worldPos.z);
            int hits = Physics.RaycastNonAlloc(origin, Vector3.down, floorHits, 4.5f, groundLayers, QueryTriggerInteraction.Ignore);
            float bestDist = float.PositiveInfinity;
            bool found = false;
            groundPoint = new Vector3(worldPos.x, transform.position.y, worldPos.z);
            groundNormal = Vector3.up;

            for (int i = 0; i < hits; i++)
            {
                RaycastHit h = floorHits[i];
                if (h.collider == null) continue;
                if (h.collider.transform == transform || h.collider.transform.IsChildOf(transform)) continue;
                if (h.normal.y < 0.45f) continue;
                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    groundPoint = h.point;
                    groundNormal = h.normal;
                    found = true;
                }
            }

            return found;
        }

        private static Camera ResolveActiveCamera()
        {
            if (GameCameraController.Active != null && GameCameraController.Active.DrivenCamera != null)
                return GameCameraController.Active.DrivenCamera;
            if (Camera.main != null)
                return Camera.main;
            return Camera.allCamerasCount > 0 ? Camera.allCameras[0] : null;
        }
    }
}
