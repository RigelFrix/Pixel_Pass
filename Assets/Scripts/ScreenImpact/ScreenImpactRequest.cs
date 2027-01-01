using System;
using UnityEngine;

namespace EtherealStar.ScreenImpact
{
    /// <summary>
    /// Gameplay collision payload for target-coupled procedural impact frames.
    /// Reusable by any combat attack (Smash Punch, Tornado Finisher, Counter Slam, Boss Strike)
    /// without duplicating rendering pipelines.
    /// </summary>
    [Serializable]
    public struct ScreenImpactCollisionContext
    {
        public Vector3 ContactWorldPos;
        public Vector3 ImpactDirection;
        public Vector3 AttackerWorldPos;
        public Vector3 TargetWorldPos;
        public Vector3 TargetForward;
        public float TargetWorldRadius;
        public float Intensity;
        public float ProceduralSeed;
        public int StyleOverride;
        public Renderer[] AttackerRenderers;
        public Renderer[] TargetRenderers;
    }

    /// <summary>
    /// Runtime impact request built from a <see cref="ScreenImpactPreset"/>.
    /// </summary>
    [Serializable]
    public struct ScreenImpactRequest
    {
        [Min(0)]
        public int Priority;

        public ScreenImpactTintFlash[] Flashes;

        [Tooltip("World point used for distort epicenter.")]
        public Transform ImpactCenter;

        [Tooltip("Local-space offset from ImpactCenter (e.g. raise Y from feet to chest).")]
        public Vector3 ImpactCenterLocalOffset;

        [Tooltip("When true, uses WorldImpactPoint directly instead of ImpactCenter transform.")]
        public bool UseWorldImpactPoint;

        [Tooltip("Exact world-space impact contact position (e.g. fist contact point on target surface).")]
        public Vector3 WorldImpactPoint;

        [Tooltip("World-space strike direction projected into screen space for directional impact composition.")]
        public Vector3 WorldImpactDirection;

        [Tooltip("Attacker renderers (e.g. Niko's body/hair/clothes) drawn into the attacker silhouette channel.")]
        public Renderer[] SubjectRenderers;

        [Tooltip("When true, carries full target-coupled collision metadata for ProceduralCollision rendering.")]
        public bool HasCollisionContext;

        public Vector3 AttackerWorldPos;
        public Vector3 TargetWorldPos;
        public Vector3 TargetForward;
        public float TargetWorldRadius;
        public float ImpactIntensity;
        public float ProceduralSeed;
        public int ProceduralStyleOverride;
        public Renderer[] TargetRenderers;

        public float TotalDuration
        {
            get
            {
                if (Flashes == null || Flashes.Length == 0)
                    return 0.01f;

                float sum = 0f;
                for (int i = 0; i < Flashes.Length; i++)
                    sum += Mathf.Max(0.01f, Flashes[i].duration);

                return Mathf.Max(0.01f, sum);
            }
        }

        public static ScreenImpactRequest Default => new ScreenImpactRequest
        {
            Priority = 0,
            Flashes = new[]
            {
                ScreenImpactTintFlash.DefaultBlack,
                ScreenImpactTintFlash.DefaultVefectsPeak,
                ScreenImpactTintFlash.DefaultBlack
            },
            ImpactCenter = null,
            ImpactCenterLocalOffset = Vector3.zero
        };
    }
}
