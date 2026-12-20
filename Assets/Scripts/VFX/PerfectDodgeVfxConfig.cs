using System;
using UnityEngine;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Inspector-editable configuration asset for Niko's Perfect Dodge VFX suite:
    /// subtle character afterimage ghosting and stylized directional speed lines.
    /// </summary>
    [CreateAssetMenu(fileName = "DefaultPerfectDodgeVfxConfig", menuName = "Ethereal Star/VFX/Perfect Dodge VFX Config")]
    public sealed class PerfectDodgeVfxConfig : ScriptableObject
    {
        [Serializable]
        public sealed class AfterimageSettings
        {
            [Tooltip("Enables leaving a subtle ghost afterimage at the Perfect Dodge origin pose.")]
            public bool enabled = true;

            [Range(0.10f, 0.95f)]
            [Tooltip("Total duration (seconds) the afterimage remains visible before fully evaporating.")]
            public float lifetime = 0.48f;

            [Range(0.0f, 0.08f)]
            [Tooltip("Very fast opacity ramp-in (seconds) so the afterimage appears cleanly without popping.")]
            public float fadeInSec = 0.010f;

            [Range(0.05f, 0.95f)]
            [Tooltip("Peak overall opacity of the fainted character afterimage silhouette.")]
            public float peakOpacity = 0.72f;

            [Range(0.0f, 0.95f)]
            [Tooltip("Translucent core fill relative to the Fresnel rim (higher preserves more of Niko's fainted body/outfit colors).")]
            public float coreFillRatio = 0.78f;

            [Range(0.0f, 1.0f)]
            [Tooltip("How much Niko's original textures/colors are faded toward soft monochrome (0 = full character color, 1 = monochrome).")]
            public float desaturate = 0.35f;

            [Range(0.0f, 0.75f)]
            [Tooltip("Subtle lightness lift so dark clothing/shadows read airy and ghost-like instead of heavy.")]
            public float colorLift = 0.22f;

            [Range(0.8f, 5.5f)]
            [Tooltip("Fresnel exponent shaping the luminous outer rim shell.")]
            public float rimPower = 2.0f;

            [Range(0.5f, 6.0f)]
            [Tooltip("HDR emission multiplier on the Fresnel rim so the afterimage softly glows through URP Bloom.")]
            public float glowIntensity = 2.2f;

            [Tooltip("Optional tint multiplier on Niko's fainted character colors (white = pure character colors).")]
            public Color coreColor = new(1.0f, 1.0f, 1.0f, 1.0f);

            [Tooltip("Luminous Fresnel rim glow tint (white = soft neutral glow matching the character).")]
            public Color rimColor = new(1.0f, 1.0f, 1.0f, 1.0f);

            [Range(0.0f, 0.75f)]
            [Tooltip("Normalized age at which directional wind-sliver dissolve begins breaking the afterimage apart.")]
            public float dissolveStartNorm = 0.48f;

            [Range(0.0f, 0.35f)]
            [Tooltip("Optional subtle world-meter drift along the dodge direction (0 keeps afterimage pinned strictly at origin).")]
            public float driftDistance = 0.0f;

            [Range(2, 10)]
            [Tooltip("Maximum simultaneously active pooled afterimages (oldest is recycled cleanly on rapid chains).")]
            public int poolSize = 6;

            [Tooltip("Optional material override using Stylized/Afterimage. Auto-created from shader when empty.")]
            public Material materialOverride;
        }

        [Serializable]
        public sealed class SpeedLineSettings
        {
            [Tooltip("Enables directional anime speed lines connecting the afterimage origin toward Niko's live position.")]
            public bool enabled = true;

            [Range(3, 18)]
            [Tooltip("Number of varied stylized speed needles spawned per directional Perfect Dodge.")]
            public int lineCount = 9;

            [Range(0.15f, 1.25f)]
            [Tooltip("Minimum actual world displacement (meters) required before directional speed lines appear.")]
            public float minDisplacementToShow = 0.35f;

            [Range(0.08f, 0.45f)]
            [Tooltip("Shortest individual speed line lifetime (seconds).")]
            public float minLifetime = 0.20f;

            [Range(0.12f, 0.60f)]
            [Tooltip("Longest individual speed line lifetime (seconds).")]
            public float maxLifetime = 0.30f;

            [Range(0.05f, 0.45f)]
            [Tooltip("Duration (seconds) over which the speed-line burst tracks Niko's real displacement before latching its endpoint.")]
            public float trackDurationSec = 0.22f;

            [Range(0.40f, 0.98f)]
            [Tooltip("Maximum fraction of the origin->Niko span reached by the leading tip (kept < 1 so lines stop cleanly behind Niko).")]
            public float headLeadFraction = 0.88f;

            [Range(0.30f, 0.90f)]
            [Tooltip("Minimum relative length fraction for per-line length variation.")]
            public float minLineLengthFraction = 0.52f;

            [Range(0.50f, 1.00f)]
            [Tooltip("Maximum relative length fraction for per-line length variation.")]
            public float maxLineLengthFraction = 0.92f;

            [Range(0.01f, 0.10f)]
            [Tooltip("Minimum line thickness (world meters).")]
            public float minThickness = 0.024f;

            [Range(0.02f, 0.16f)]
            [Tooltip("Maximum line thickness (world meters).")]
            public float maxThickness = 0.068f;

            [Range(0.10f, 0.95f)]
            [Tooltip("Perpendicular lateral spread (world meters) framing Niko's silhouette without clumping.")]
            public float lateralSpread = 0.48f;

            [Range(0.05f, 0.80f)]
            [Tooltip("Lowest silhouette height (meters above ground) for speed-line placement.")]
            public float minHeight = 0.28f;

            [Range(1.00f, 2.30f)]
            [Tooltip("Highest silhouette height (meters above ground) for speed-line placement.")]
            public float maxHeight = 1.92f;

            [Range(0.10f, 1.00f)]
            [Tooltip("Peak opacity of the speed needles.")]
            public float peakOpacity = 0.82f;

            [Tooltip("Bright inner core color of each anime speed needle.")]
            public Color coreColor = new(0.96f, 0.99f, 1.0f, 1.0f);

            [Tooltip("Cool steel-blue contrast edge color so lines stay readable against bright ground as well as dark scenes.")]
            public Color edgeColor = new(0.22f, 0.40f, 0.68f, 1.0f);

            [Range(2, 8)]
            [Tooltip("Maximum simultaneously active pooled speed-line bursts.")]
            public int burstPoolSize = 4;

            [Range(0f, 1f)]
            [Tooltip("Blends speedlines directly into the character/object's actual surface texture & material color (0 = pure core/edge tint, 0.88 = seamless character-color fusion).")]
            public float characterColorBlend = 0f;

            [Range(0f, 1f)]
            [Tooltip("Converts smooth speed needles into hand-sketched ragged anime brush speedlines with choppy charcoal teeth & dry-brush fibers.")]
            public float raggedSketchStyle = 0f;

            [Tooltip("Optional material override using Stylized/Dodge Speed Line. Auto-created from shader when empty.")]
            public Material materialOverride;
        }

        [Serializable]
        public sealed class CharacterSmearSettings
        {
            [Tooltip("Enables many-thin lengthy character-colored smears streaming off Niko during directional Perfect Dodges.")]
            public bool enabled = true;

            [Range(0.10f, 0.65f)]
            [Tooltip("Total active duration (seconds) of the character smear burst.")]
            public float duration = 0.30f;

            [Range(0.40f, 4.50f)]
            [Tooltip("Maximum world-meter trail length (balanced so smears stay distinct without stretching too far).")]
            public float maxLength = 1.45f;

            [Range(0.10f, 1.00f)]
            [Tooltip("Minimum actual world displacement (meters) required before the character smear renders.")]
            public float minDisplacementToShow = 0.15f;

            [Range(2.0f, 20.0f)]
            [Tooltip("How rapidly the lagging smear tail catches up to Niko's live position.")]
            public float lagFollowRate = 6.5f;

            [Range(4.0f, 24.0f)]
            [Tooltip("Number of world-space smear lanes per meter (lower = slightly thicker, bolder strokes).")]
            public float streakDensity = 8.5f;

            [Range(0.0f, 1.0f)]
            [Tooltip("Controls smear strand thinness (0.30 = medium-thin readable anime strokes).")]
            public float thinness = 0.30f;

            [Range(0.0f, 0.85f)]
            [Tooltip("Per-strand random length variation so streaks end organically at staggered distances.")]
            public float lengthVariation = 0.56f;

            [Range(0.5f, 4.0f)]
            [Tooltip("Opacity falloff exponent toward each smear strand's tapered tail tip.")]
            public float tailFadePower = 0.95f;

            [Range(0.0f, 1.0f)]
            [Tooltip("Subtle softening/desaturation of Niko's real surface colors inside the smear.")]
            public float colorDesaturate = 0.14f;

            [Range(0.0f, 1.0f)]
            [Tooltip("Subtle motion brightening toward the trailing needle tips.")]
            public float tipBrighten = 0.32f;

            [Range(0.10f, 1.00f)]
            [Tooltip("Peak opacity of the character smear strands.")]
            public float peakOpacity = 0.92f;

            [Range(0f, 1f)]
            [Tooltip("Camera-relative silhouette edge smear mode: keeps solid character body un-deformed and draws ragged hand-sketched ink + color-matched speedline-smears strictly off camera-visible edges.")]
            public float cameraEdgeSketchMode = 0f;

            [Range(0.5f, 4.0f)]
            [Tooltip("Tightness of the camera-facing grazing silhouette rim selecting outer edges.")]
            public float edgeRimPower = 1.65f;

            [Range(0f, 1f)]
            [Tooltip("How darkly the ragged charcoal/ink edge sketches deepen the character's pigment.")]
            public float sketchInkMix = 0.72f;

            [Tooltip("Ink tint blended with the character's own pigment on ragged silhouette sketches.")]
            public Color sketchInkColor = new(0.06f, 0.05f, 0.07f, 1f);

            [Tooltip("Subtle warm kinetic accent color along inner speedline-smear spines.")]
            public Color accentRimColor = new(1.0f, 0.56f, 0.22f, 1f);

            [Range(0f, 1f)]
            [Tooltip("Strength of the subtle warm rim accent along inner smear spines (kept low so real character colors dominate).")]
            public float accentRimMix = 0.22f;

            [Tooltip("Optional material override using Stylized/Dodge Character Smear. Auto-created from shader when empty.")]
            public Material materialOverride;
        }

        [Header("Character Afterimage")]
        public AfterimageSettings afterimage = new();

        [Header("Character Dodge Smear (Many-Thin Lengthy)")]
        public CharacterSmearSettings characterSmear = new();

        [Header("Directional Speed Lines")]
        public SpeedLineSettings speedLines = new();

        private void OnValidate()
        {
            afterimage ??= new AfterimageSettings();
            characterSmear ??= new CharacterSmearSettings();
            speedLines ??= new SpeedLineSettings();

            afterimage.lifetime = Mathf.Clamp(afterimage.lifetime, 0.10f, 0.95f);
            afterimage.fadeInSec = Mathf.Clamp(afterimage.fadeInSec, 0.0f, Mathf.Min(0.08f, afterimage.lifetime * 0.4f));
            afterimage.peakOpacity = Mathf.Clamp(afterimage.peakOpacity, 0.05f, 0.95f);
            afterimage.desaturate = Mathf.Clamp01(afterimage.desaturate);
            afterimage.colorLift = Mathf.Clamp(afterimage.colorLift, 0.0f, 0.75f);
            afterimage.glowIntensity = Mathf.Clamp(afterimage.glowIntensity, 0.5f, 6.0f);
            afterimage.poolSize = Mathf.Clamp(afterimage.poolSize, 2, 10);

            characterSmear.duration = Mathf.Clamp(characterSmear.duration, 0.10f, 0.65f);
            characterSmear.maxLength = Mathf.Clamp(characterSmear.maxLength, 0.40f, 4.50f);
            characterSmear.minDisplacementToShow = Mathf.Clamp(characterSmear.minDisplacementToShow, 0.10f, 1.00f);
            characterSmear.lagFollowRate = Mathf.Clamp(characterSmear.lagFollowRate, 2.0f, 20.0f);
            characterSmear.streakDensity = Mathf.Clamp(characterSmear.streakDensity, 4.0f, 24.0f);
            characterSmear.thinness = Mathf.Clamp01(characterSmear.thinness);
            characterSmear.lengthVariation = Mathf.Clamp(characterSmear.lengthVariation, 0.0f, 0.85f);
            characterSmear.tailFadePower = Mathf.Clamp(characterSmear.tailFadePower, 0.5f, 4.0f);
            characterSmear.colorDesaturate = Mathf.Clamp01(characterSmear.colorDesaturate);
            characterSmear.tipBrighten = Mathf.Clamp01(characterSmear.tipBrighten);
            characterSmear.peakOpacity = Mathf.Clamp(characterSmear.peakOpacity, 0.10f, 1.00f);
            characterSmear.cameraEdgeSketchMode = Mathf.Clamp01(characterSmear.cameraEdgeSketchMode);
            characterSmear.edgeRimPower = Mathf.Clamp(characterSmear.edgeRimPower, 0.5f, 4.0f);
            characterSmear.sketchInkMix = Mathf.Clamp01(characterSmear.sketchInkMix);
            characterSmear.accentRimMix = Mathf.Clamp01(characterSmear.accentRimMix);

            speedLines.lineCount = Mathf.Clamp(speedLines.lineCount, 3, 18);
            speedLines.characterColorBlend = Mathf.Clamp01(speedLines.characterColorBlend);
            speedLines.raggedSketchStyle = Mathf.Clamp01(speedLines.raggedSketchStyle);
            speedLines.minDisplacementToShow = Mathf.Clamp(speedLines.minDisplacementToShow, 0.15f, 1.25f);
            speedLines.minLifetime = Mathf.Clamp(speedLines.minLifetime, 0.08f, 0.45f);
            speedLines.maxLifetime = Mathf.Clamp(Mathf.Max(speedLines.minLifetime, speedLines.maxLifetime), 0.12f, 0.60f);
            speedLines.minLineLengthFraction = Mathf.Clamp(speedLines.minLineLengthFraction, 0.30f, 0.90f);
            speedLines.maxLineLengthFraction = Mathf.Clamp(Mathf.Max(speedLines.minLineLengthFraction, speedLines.maxLineLengthFraction), 0.50f, 1.00f);
            speedLines.minThickness = Mathf.Clamp(speedLines.minThickness, 0.01f, 0.10f);
            speedLines.maxThickness = Mathf.Clamp(Mathf.Max(speedLines.minThickness, speedLines.maxThickness), 0.02f, 0.16f);
            speedLines.minHeight = Mathf.Clamp(speedLines.minHeight, 0.05f, 0.80f);
            speedLines.maxHeight = Mathf.Clamp(Mathf.Max(speedLines.minHeight + 0.25f, speedLines.maxHeight), 1.00f, 2.30f);
            speedLines.burstPoolSize = Mathf.Clamp(speedLines.burstPoolSize, 2, 8);
        }
    }
}
