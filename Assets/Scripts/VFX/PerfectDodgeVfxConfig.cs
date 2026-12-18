using System;
using UnityEngine;

namespace Stylized.Vfx
{
    /// <summary>
    /// Inspector-editable configuration asset for Niko's Perfect Dodge VFX suite:
    /// subtle character afterimage ghosting and stylized directional speed lines.
    /// </summary>
    [CreateAssetMenu(fileName = "DefaultPerfectDodgeVfxConfig", menuName = "Niko/Perfect Dodge VFX Config")]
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

            [Tooltip("Optional material override using Stylized/Dodge Character Smear. Auto-created from shader when empty.")]
            public Material materialOverride;
        }

        [Serializable]
        public sealed class SmokeBurstSettings
        {
            [Tooltip("Enables a controlled directional smoke-and-wind shockwave barrier exploding outward in the Perfect Dash direction.")]
            public bool enabled = true;

            [Header("Directional Shockwave Barrier")]
            [Tooltip("Renders a curved 3D smoke-and-wind crescent barrier surging outward along the dash direction.")]
            public bool enableShockwaveBarrier = true;

            [Range(0.16f, 0.65f)]
            [Tooltip("Short, punchy lifetime (seconds) of the directional smoke-and-wind shockwave barrier before breaking apart.")]
            public float barrierLifetime = 0.34f;

            [Range(0.8f, 4.0f)]
            [Tooltip("Forward surge travel distance (meters) of the shockwave barrier along Niko's dash direction.")]
            public float barrierSurgeDistance = 2.15f;

            [Range(0.7f, 2.8f)]
            [Tooltip("Peak crescent span radius (meters) of the shockwave wall across the dash trajectory.")]
            public float barrierWidth = 1.55f;

            [Range(0.45f, 2.0f)]
            [Tooltip("Peak height (meters) of the curved smoke-and-wind barrier wall.")]
            public float barrierHeight = 1.12f;

            [Range(0.20f, 1.0f)]
            [Tooltip("Peak opacity of the directional shockwave barrier.")]
            public float barrierOpacity = 0.86f;

            [Header("Controlled Forward-Arc Billows & Wind Flecks")]
            [Range(0, 10)]
            [Tooltip("Controlled count of sculpted smoke billows riding the forward shockwave arc (kept low to prevent cloud clutter).")]
            public int billowCount = 5;

            [Range(0, 8)]
            [Tooltip("Crisp leading wind-shear flecks snapping ahead of the directional shockwave rim.")]
            public int fleckCount = 4;

            [Range(0.5f, 1.8f)]
            [Tooltip("Global size/radius multiplier for the directional smoke shockwave.")]
            public float globalScale = 1.0f;

            [Range(1.5f, 9.0f)]
            [Tooltip("Minimum initial lateral/outward shockwave spread speed (m/s).")]
            public float minBlastSpeed = 2.6f;

            [Range(2.5f, 12.0f)]
            [Tooltip("Maximum initial lateral/outward shockwave spread speed (m/s).")]
            public float maxBlastSpeed = 4.4f;

            [Range(1.0f, 14.0f)]
            [Tooltip("Primary directional surge speed (m/s) blasting the shockwave smoke forward along Niko's dash direction.")]
            public float directionalPushSpeed = 7.4f;

            [Range(3.0f, 12.0f)]
            [Tooltip("Strong exponential drag rapidly braking the initial rupture so the wave punches sharply then breaks apart.")]
            public float blastDrag = 6.8f;

            [Range(0.0f, 2.0f)]
            [Tooltip("Coupling multiplier applying the live environmental wind field from StylizedWindRibbons during dissipation.")]
            public float windInfluence = 0.72f;

            [Range(0.0f, 2.0f)]
            [Tooltip("Subtle curl turbulence (m/s) tearing apart aging wisps during dissipation.")]
            public float curlStrength = 0.55f;

            [Range(0.0f, 1.0f)]
            [Tooltip("Mild upward lift (m/s) keeping the shockwave tight instead of rising into a thick cloud.")]
            public float buoyancy = 0.16f;

            [Range(0.16f, 0.70f)]
            [Tooltip("Shortest sculpted billow lifetime (seconds).")]
            public float minLifetime = 0.24f;

            [Range(0.22f, 0.85f)]
            [Tooltip("Longest sculpted billow lifetime (seconds).")]
            public float maxLifetime = 0.40f;

            [Range(0.08f, 0.38f)]
            [Tooltip("Initial size (meters) of each directional arc billow at rupture.")]
            public float startSize = 0.16f;

            [Range(0.28f, 1.05f)]
            [Tooltip("Expanded size (meters) of each billow as it stretches and breaks apart.")]
            public float endSize = 0.54f;

            [Range(0.15f, 1.0f)]
            [Tooltip("Peak opacity of the directional arc smoke billows.")]
            public float peakOpacity = 0.70f;

            [Range(0.10f, 0.45f)]
            [Tooltip("Shortest crisp leading fleck lifetime (seconds).")]
            public float fleckMinLifetime = 0.14f;

            [Range(0.16f, 0.55f)]
            [Tooltip("Longest crisp leading fleck lifetime (seconds).")]
            public float fleckMaxLifetime = 0.25f;

            [Range(0.05f, 0.20f)]
            public float fleckMinSize = 0.09f;

            [Range(0.10f, 0.30f)]
            public float fleckMaxSize = 0.18f;

            [Range(0.20f, 1.0f)]
            public float fleckOpacity = 0.88f;

            [Range(0.20f, 1.20f)]
            [Tooltip("Clearance radius (meters) keeping Niko's silhouette legible near the burst origin.")]
            public float silhouetteClearanceRadius = 0.52f;

            [Range(0.05f, 1.0f)]
            [Tooltip("URP soft depth-fade distance (meters) against ground and geometry.")]
            public float depthFade = 0.26f;

            [Range(2, 6)]
            [Tooltip("Maximum simultaneously active pooled shockwave bursts.")]
            public int burstPoolSize = 4;

            [Tooltip("Optional material override using Stylized/Perfect Dodge Smoke. Auto-created from shader when empty.")]
            public Material materialOverride;
        }

        [Header("Character Afterimage")]
        public AfterimageSettings afterimage = new();

        [Header("Character Dodge Smear (Many-Thin Lengthy)")]
        public CharacterSmearSettings characterSmear = new();

        [Header("Directional Speed Lines")]
        public SpeedLineSettings speedLines = new();

        [Header("Directional Smoke Shockwave Barrier")]
        public SmokeBurstSettings smokeBurst = new();

        private void OnValidate()
        {
            afterimage ??= new AfterimageSettings();
            characterSmear ??= new CharacterSmearSettings();
            speedLines ??= new SpeedLineSettings();
            smokeBurst ??= new SmokeBurstSettings();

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

            speedLines.lineCount = Mathf.Clamp(speedLines.lineCount, 3, 18);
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

            smokeBurst.barrierLifetime = Mathf.Clamp(smokeBurst.barrierLifetime, 0.16f, 0.65f);
            smokeBurst.barrierSurgeDistance = Mathf.Clamp(smokeBurst.barrierSurgeDistance, 0.8f, 4.0f);
            smokeBurst.barrierWidth = Mathf.Clamp(smokeBurst.barrierWidth, 0.7f, 2.8f);
            smokeBurst.barrierHeight = Mathf.Clamp(smokeBurst.barrierHeight, 0.45f, 2.0f);
            smokeBurst.barrierOpacity = Mathf.Clamp(smokeBurst.barrierOpacity, 0.20f, 1.0f);
            smokeBurst.billowCount = Mathf.Clamp(smokeBurst.billowCount, 0, 10);
            smokeBurst.fleckCount = Mathf.Clamp(smokeBurst.fleckCount, 0, 8);
            smokeBurst.globalScale = Mathf.Clamp(smokeBurst.globalScale, 0.5f, 1.8f);
            smokeBurst.minBlastSpeed = Mathf.Clamp(smokeBurst.minBlastSpeed, 1.5f, 9.0f);
            smokeBurst.maxBlastSpeed = Mathf.Clamp(Mathf.Max(smokeBurst.minBlastSpeed, smokeBurst.maxBlastSpeed), 2.5f, 12.0f);
            smokeBurst.directionalPushSpeed = Mathf.Clamp(smokeBurst.directionalPushSpeed, 1.0f, 14.0f);
            smokeBurst.minLifetime = Mathf.Clamp(smokeBurst.minLifetime, 0.16f, 0.70f);
            smokeBurst.maxLifetime = Mathf.Clamp(Mathf.Max(smokeBurst.minLifetime, smokeBurst.maxLifetime), 0.22f, 0.85f);
            smokeBurst.startSize = Mathf.Clamp(smokeBurst.startSize, 0.08f, 0.38f);
            smokeBurst.endSize = Mathf.Clamp(Mathf.Max(smokeBurst.startSize + 0.08f, smokeBurst.endSize), 0.28f, 1.05f);
            smokeBurst.fleckMinLifetime = Mathf.Clamp(smokeBurst.fleckMinLifetime, 0.10f, 0.45f);
            smokeBurst.fleckMaxLifetime = Mathf.Clamp(Mathf.Max(smokeBurst.fleckMinLifetime, smokeBurst.fleckMaxLifetime), 0.16f, 0.55f);
            smokeBurst.fleckMinSize = Mathf.Clamp(smokeBurst.fleckMinSize, 0.05f, 0.20f);
            smokeBurst.fleckMaxSize = Mathf.Clamp(Mathf.Max(smokeBurst.fleckMinSize, smokeBurst.fleckMaxSize), 0.10f, 0.30f);
            smokeBurst.burstPoolSize = Mathf.Clamp(smokeBurst.burstPoolSize, 2, 6);
        }
    }
}
