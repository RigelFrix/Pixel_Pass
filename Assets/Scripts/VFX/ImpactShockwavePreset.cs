using EtherealStar.ScreenImpact;
using UnityEngine;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Controls how the 3D Impact Shockwave ring plane aligns in world space.
    /// </summary>
    public enum ImpactShockwaveOrientationMode
    {
        /// <summary>Aligns to the struck surface / impact normal with a subtle camera-angle bias so the ring never collapses edge-on.</summary>
        ContactPlane = 0,
        /// <summary>Lies parallel to the ground / hit surface normal (ideal for stomps and floor slams).</summary>
        GroundAligned = 1,
        /// <summary>Faces the active gameplay camera directly at the world hit point (1:1 anime hit-confirm read).</summary>
        CameraBillboard = 2
    }

    /// <summary>
    /// Reusable, artist-editable ScriptableObject preset for the 9-layer Anime Impact Shockwave VFX
    /// (modeled after ParticleFX Studio's Impact Shockwave: Flash + Hit Core + Ink Edge + White Ring +
    /// Leading Edge + Impact Lines + Ink Lines + White Chips + Twinkles + optional Chromatic / 2-frame B&amp;W snap).
    /// </summary>
    [CreateAssetMenu(fileName = "ImpactShockwavePreset", menuName = "Ethereal Star/VFX/Impact Shockwave Preset", order = 20)]
    public sealed class ImpactShockwavePreset : ScriptableObject
    {
        [Header("Spatial Scale and Orientation")]
        [Range(0.35f, 3.0f)]
        [Tooltip("Overall world-space scale multiplier for the shockwave ring and radial burst.")]
        [SerializeField] private float worldScale = 0.84f;

        [SerializeField] private ImpactShockwaveOrientationMode orientationMode = ImpactShockwaveOrientationMode.CameraBillboard;

        [Tooltip("Draws the hit-contact shockwave cleanly on screen over the struck target area (ZTest Always, zero mesh/floor clipping).")]
        [SerializeField] private bool renderOnTopOfTarget = true;

        [Tooltip("Pins the shockwave center to the exact struck area on the target (tracking recoil/tilt, freezing gracefully on death/disable).")]
        [SerializeField] private bool anchorToTargetHitArea = true;

        [Range(0f, 1f)]
        [Tooltip("In ContactPlane mode, slerps the ring normal toward the camera so angled orthographic views always read the full ring clearly.")]
        [SerializeField] private float cameraAngleBias = 0.48f;

        [Range(0f, 0.5f)]
        [Tooltip("Small offset along the resolved normal away from the struck surface when using world depth testing.")]
        [SerializeField] private float contactSurfaceOffset = 0.02f;

        [Header("Anime Contrast Palette")]
        [SerializeField] private Color coreColor = Color.white;
        [SerializeField] private Color ringBodyColor = new Color(0.90f, 0.93f, 0.98f, 1f);
        [SerializeField] private Color inkColor = new Color(0.043f, 0.043f, 0.063f, 1f);
        [SerializeField] private Color outerSpectralTint = new Color(0.56f, 0.80f, 1.00f, 1f);
        [SerializeField] private Color innerSpectralTint = new Color(1.00f, 0.80f, 0.56f, 1f);

        [Range(0f, 0.04f)]
        [Tooltip("Built-in radial RGB spectral split along the Leading Edge SDF ring (gives chromatic halo even without fullscreen CA).")]
        [SerializeField] private float chromaticRimStrength = 0.015f;

        [Header("Post Process and Camera Punch")]
        [Range(0f, 1f)]
        [Tooltip("Transient URP Chromatic Aberration peak intensity (0 = disabled).")]
        [SerializeField] private float chromaticPulseIntensity = 0.34f;

        [Range(0.01f, 0.12f)]
        [Tooltip("Elapsed seconds after contact when Chromatic Aberration hits peak (reference: 0.05s).")]
        [SerializeField] private float chromaticPulsePeakTimeSec = 0.05f;

        [Range(0.10f, 0.60f)]
        [Tooltip("Elapsed seconds after contact when Chromatic Aberration returns to 0 (reference: 0.33s).")]
        [SerializeField] private float chromaticPulseEndTimeSec = 0.33f;

        [Tooltip("When true, triggers a brief 1-2 frame B&W inverted snap through Pixel_Pass's existing ScreenImpactDirector.")]
        [SerializeField] private bool useScreenImpactFrame = false;

        [Range(0f, 0.08f)]
        [Tooltip("Micro-delay before the B&W snap fires so the initial white flash reads first (reference: 0.025s).")]
        [SerializeField] private float screenImpactDelaySec = 0.025f;

        [SerializeField] private ScreenImpactPreset screenImpactPreset;

        [Range(0f, 0.65f)]
        [SerializeField] private float cameraShakeStrength = 0.14f;

        [Range(0f, 0.25f)]
        [SerializeField] private float cameraVerticalImpulse = 0.035f;

        public float WorldScale => worldScale;
        public ImpactShockwaveOrientationMode OrientationMode => orientationMode;
        public bool RenderOnTopOfTarget => renderOnTopOfTarget;
        public bool AnchorToTargetHitArea => anchorToTargetHitArea;
        public float CameraAngleBias => cameraAngleBias;
        public float ContactSurfaceOffset => contactSurfaceOffset;
        public Color CoreColor => coreColor;
        public Color RingBodyColor => ringBodyColor;
        public Color InkColor => inkColor;
        public Color OuterSpectralTint => outerSpectralTint;
        public Color InnerSpectralTint => innerSpectralTint;
        public float ChromaticRimStrength => chromaticRimStrength;
        public float ChromaticPulseIntensity => chromaticPulseIntensity;
        public float ChromaticPulsePeakTimeSec => chromaticPulsePeakTimeSec;
        public float ChromaticPulseEndTimeSec => chromaticPulseEndTimeSec;
        public bool UseScreenImpactFrame => useScreenImpactFrame;
        public float ScreenImpactDelaySec => screenImpactDelaySec;
        public ScreenImpactPreset ScreenImpactPreset => screenImpactPreset;
        public float CameraShakeStrength => cameraShakeStrength;
        public float CameraVerticalImpulse => cameraVerticalImpulse;

        public void Configure(
            float scale,
            ImpactShockwaveOrientationMode mode,
            float camBias,
            float surfaceOffset,
            float chromRim,
            float caPeak,
            bool useImpactFrame,
            ScreenImpactPreset impactPreset,
            float shake,
            float vertImpulse,
            bool onTopOfTarget = true,
            bool anchorToTarget = true)
        {
            worldScale = Mathf.Clamp(scale, 0.35f, 3.0f);
            orientationMode = mode;
            renderOnTopOfTarget = onTopOfTarget;
            anchorToTargetHitArea = anchorToTarget;
            cameraAngleBias = Mathf.Clamp01(camBias);
            contactSurfaceOffset = Mathf.Clamp(surfaceOffset, 0f, 0.5f);
            chromaticRimStrength = Mathf.Clamp(chromRim, 0f, 0.04f);
            chromaticPulseIntensity = Mathf.Clamp01(caPeak);
            chromaticPulsePeakTimeSec = 0.05f;
            chromaticPulseEndTimeSec = 0.33f;
            useScreenImpactFrame = useImpactFrame;
            screenImpactDelaySec = 0.025f;
            screenImpactPreset = impactPreset;
            cameraShakeStrength = Mathf.Clamp(shake, 0f, 0.65f);
            cameraVerticalImpulse = Mathf.Clamp(vertImpulse, 0f, 0.25f);
        }

        public static ImpactShockwavePreset CreateRuntimeLightHit()
        {
            ImpactShockwavePreset p = CreateInstance<ImpactShockwavePreset>();
            p.name = "Runtime_ImpactShockwave_LightHit";
            p.Configure(
                scale: 0.66f,
                mode: ImpactShockwaveOrientationMode.CameraBillboard,
                camBias: 1.0f,
                surfaceOffset: 0.0f,
                chromRim: 0.014f,
                caPeak: 0.22f,
                useImpactFrame: false,
                impactPreset: null,
                shake: 0.12f,
                vertImpulse: 0.028f,
                onTopOfTarget: true,
                anchorToTarget: true);
            return p;
        }

        public static ImpactShockwavePreset CreateRuntimeMediumHit()
        {
            ImpactShockwavePreset p = CreateInstance<ImpactShockwavePreset>();
            p.name = "Runtime_ImpactShockwave_MediumHit";
            p.Configure(
                scale: 0.84f,
                mode: ImpactShockwaveOrientationMode.CameraBillboard,
                camBias: 1.0f,
                surfaceOffset: 0.0f,
                chromRim: 0.017f,
                caPeak: 0.34f,
                useImpactFrame: false,
                impactPreset: null,
                shake: 0.19f,
                vertImpulse: 0.045f,
                onTopOfTarget: true,
                anchorToTarget: true);
            return p;
        }

        public static ImpactShockwavePreset CreateRuntimeHeavyFinisher(ScreenImpactPreset snapPreset = null)
        {
            ImpactShockwavePreset p = CreateInstance<ImpactShockwavePreset>();
            p.name = "Runtime_ImpactShockwave_HeavyFinisher";
            p.Configure(
                scale: 1.15f,
                mode: ImpactShockwaveOrientationMode.CameraBillboard,
                camBias: 1.0f,
                surfaceOffset: 0.0f,
                chromRim: 0.022f,
                caPeak: 0.50f,
                useImpactFrame: snapPreset != null,
                impactPreset: snapPreset,
                shake: 0.30f,
                vertImpulse: 0.085f,
                onTopOfTarget: true,
                anchorToTarget: true);
            return p;
        }
    }
}
