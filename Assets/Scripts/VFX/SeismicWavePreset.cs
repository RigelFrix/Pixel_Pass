using UnityEngine;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Immutable runtime snapshot resolved from <see cref="SeismicWavePreset"/> for zero-GC evaluation
    /// inside <see cref="SeismicWaveVfx"/>. Enforces an earthy, desaturated, matte broken-stone palette
    /// with zero emissive glow, sparks, lava, or tall spires.
    /// </summary>
    public readonly struct SeismicWaveSettings
    {
        public readonly bool Enabled;

        // Footprint & Wedge Geometry
        public readonly float MinLength;
        public readonly float MaxLength;
        public readonly float LengthToWidthRatio;
        public readonly float OriginWidthFraction;
        public readonly float PeakCrestHeight;
        public readonly float ChunkSizeScale;
        public readonly int MainChunkCount;

        // Relative Timeline (0%..100%)
        public readonly float TotalDuration;
        public readonly float CrestGapStrength;
        public readonly float SettleSpreadFraction;

        // Debris & Dust
        public readonly int MaxPopPebbles;
        public readonly float PebbleHopSpeed;
        public readonly float DustOpacity;
        public readonly float DustScale;
        public readonly float MoteOpacity;

        // Matte Desaturated Earthy Palette (ZERO emissive)
        public readonly Color StoneLitColor;
        public readonly Color StoneShadowTint;
        public readonly Color BevelEdgeColor;
        public readonly float BevelEdgeStrength;
        public readonly Color BaseDustColor;
        public readonly float BaseAoStrength;
        public readonly Color DustHiColor;
        public readonly Color DustLoColor;
        public readonly Color MoteColor;

        public SeismicWaveSettings(
            bool enabled,
            float minLength,
            float maxLength,
            float lengthToWidthRatio,
            float originWidthFraction,
            float peakCrestHeight,
            float chunkSizeScale,
            int mainChunkCount,
            float totalDuration,
            float crestGapStrength,
            float settleSpreadFraction,
            int maxPopPebbles,
            float pebbleHopSpeed,
            float dustOpacity,
            float dustScale,
            float moteOpacity,
            Color stoneLitColor,
            Color stoneShadowTint,
            Color bevelEdgeColor,
            float bevelEdgeStrength,
            Color baseDustColor,
            float baseAoStrength,
            Color dustHiColor,
            Color dustLoColor,
            Color moteColor)
        {
            Enabled = enabled;
            MinLength = Mathf.Clamp(minLength, 3.5f, 10.0f);
            MaxLength = Mathf.Clamp(Mathf.Max(maxLength, MinLength), MinLength, 12.0f);
            LengthToWidthRatio = Mathf.Clamp(lengthToWidthRatio, 1.50f, 2.00f);
            OriginWidthFraction = Mathf.Clamp(originWidthFraction, 0.15f, 0.36f);
            PeakCrestHeight = Mathf.Clamp(peakCrestHeight, 0.35f, 1.05f);
            ChunkSizeScale = Mathf.Clamp(chunkSizeScale, 0.65f, 1.55f);
            MainChunkCount = Mathf.Clamp(mainChunkCount, 40, 104);

            TotalDuration = Mathf.Clamp(totalDuration, 0.75f, 2.60f);
            CrestGapStrength = Mathf.Clamp01(crestGapStrength);
            SettleSpreadFraction = Mathf.Clamp(settleSpreadFraction, 0.04f, 0.24f);

            MaxPopPebbles = Mathf.Clamp(maxPopPebbles, 16, 72);
            PebbleHopSpeed = Mathf.Clamp(pebbleHopSpeed, 1.2f, 3.8f);
            DustOpacity = Mathf.Clamp(dustOpacity, 0.10f, 0.55f);
            DustScale = Mathf.Clamp(dustScale, 0.50f, 1.65f);
            MoteOpacity = Mathf.Clamp(moteOpacity, 0.08f, 0.42f);

            StoneLitColor = stoneLitColor;
            StoneShadowTint = stoneShadowTint;
            BevelEdgeColor = bevelEdgeColor;
            BevelEdgeStrength = Mathf.Clamp(bevelEdgeStrength, 0.05f, 0.55f);
            BaseDustColor = baseDustColor;
            BaseAoStrength = Mathf.Clamp(baseAoStrength, 0.20f, 0.72f);
            DustHiColor = dustHiColor;
            DustLoColor = dustLoColor;
            MoteColor = moteColor;
        }

        public static SeismicWaveSettings Default => new(
            enabled: true,
            minLength: 5.6f,
            maxLength: 7.0f,
            lengthToWidthRatio: 1.72f,
            originWidthFraction: 0.23f,
            peakCrestHeight: 0.74f,
            chunkSizeScale: 1.0f,
            mainChunkCount: 86,
            totalDuration: 1.25f,
            crestGapStrength: 0.84f,
            settleSpreadFraction: 0.14f,
            maxPopPebbles: 54,
            pebbleHopSpeed: 2.35f,
            dustOpacity: 0.32f,
            dustScale: 1.0f,
            moteOpacity: 0.24f,
            stoneLitColor: new Color(0.85f, 0.82f, 0.77f, 1f),
            stoneShadowTint: new Color(0.51f, 0.49f, 0.48f, 1f),
            bevelEdgeColor: new Color(0.94f, 0.91f, 0.86f, 1f),
            bevelEdgeStrength: 0.24f,
            baseDustColor: new Color(0.59f, 0.52f, 0.44f, 1f),
            baseAoStrength: 0.52f,
            dustHiColor: new Color(0.87f, 0.80f, 0.69f, 1f),
            dustLoColor: new Color(0.64f, 0.56f, 0.46f, 1f),
            moteColor: new Color(0.91f, 0.87f, 0.80f, 1f));
    }

    /// <summary>
    /// Reusable ScriptableObject tuning asset for <see cref="SeismicWaveVfx"/>:
    /// a low, ground-hugging triangular wedge of buckling, faceted pale stone chunks,
    /// warm tan ground dust, and popping pebbles with zero emissive glow or tall spikes.
    /// </summary>
    [CreateAssetMenu(menuName = "Ethereal Star/VFX/Seismic Wave Preset", fileName = "SeismicWave_BossStomp")]
    public sealed class SeismicWavePreset : ScriptableObject
    {
        [Header("Wedge Footprint & Low Ground-Hugging Profile")]
        [Tooltip("Minimum forward wedge travel length in meters.")]
        [Range(3.5f, 9.0f)] public float minLength = 5.6f;
        [Tooltip("Maximum forward wedge travel length in meters.")]
        [Range(4.5f, 11.0f)] public float maxLength = 7.0f;
        [Tooltip("Wedge length divided by peak front width (1.5x to 2.0x per Seismic Wave silhouette spec).")]
        [Range(1.50f, 2.00f)] public float lengthToWidthRatio = 1.72f;
        [Tooltip("Origin cluster width as a fraction of peak front width (narrow origin widening toward the front).")]
        [Range(0.15f, 0.36f)] public float originWidthFraction = 0.23f;
        [Tooltip("Peak low buckling height of the largest crest chunks (meters; stays low like broken pavement, never a wall).")]
        [Range(0.35f, 1.05f)] public float peakCrestHeight = 0.74f;
        [Tooltip("Global chunk size multiplier for slabs and angular rubble pieces.")]
        [Range(0.65f, 1.55f)] public float chunkSizeScale = 1.0f;
        [Tooltip("Total main broken rock chunks packed across the widening wedge.")]
        [Range(40, 104)] public int mainChunkCount = 86;

        [Header("Relative Motion Timeline (0% to 100%)")]
        [Tooltip("Total autonomous world-space duration (seconds) spanning Origin Burst (0-10%), Wedge Propagation (10-35%), Crest & Trailing Mass (35-60%), Spread & Settle (60-80%), and Dissipate (80-100%).")]
        [Range(0.75f, 2.60f)] public float totalDuration = 1.25f;
        [Tooltip("Strength of the brief dark trough/gap between the leading crest and trailing rubble mass during 35%-60%.")]
        [Range(0.25f, 1.0f)] public float crestGapStrength = 0.84f;
        [Tooltip("Outward lateral/forward rubble spread fraction during the 60%-80% flatten and settle phase.")]
        [Range(0.04f, 0.24f)] public float settleSpreadFraction = 0.14f;

        [Header("Debris & Soft Tan Ground Dust")]
        [Tooltip("Budget of tiny popping pebbles scattered around origin and wedge perimeter.")]
        [Range(16, 72)] public int maxPopPebbles = 54;
        [Tooltip("Low vertical pop velocity for tiny jumping pebbles (m/s; stays low, never launches high).")]
        [Range(1.2f, 3.8f)] public float pebbleHopSpeed = 2.35f;
        [Tooltip("Peak translucency of low warm-tan dust puffs (kept translucent so rocks stay dominant).")]
        [Range(0.10f, 0.55f)] public float dustOpacity = 0.32f;
        [Tooltip("Scale multiplier for low ground dust puffs.")]
        [Range(0.50f, 1.65f)] public float dustScale = 1.0f;
        [Tooltip("Opacity of faint pale dust motes lingering briefly during 80%-100% dissipation.")]
        [Range(0.08f, 0.42f)] public float moteOpacity = 0.24f;

        [Header("Earthy Desaturated Matte Stone Palette (Zero Emissive)")]
        [Tooltip("Pale warm gray / off-white matte stone albedo.")]
        public Color stoneLitColor = new(0.85f, 0.82f, 0.77f, 1f);
        [Tooltip("Desaturated neutral taupe shadow tint so faceted faces read cleanly against dark ground.")]
        public Color stoneShadowTint = new(0.51f, 0.49f, 0.48f, 1f);
        [Tooltip("Subtle warm matte edge catch along broken rock bevels.")]
        public Color bevelEdgeColor = new(0.94f, 0.91f, 0.86f, 1f);
        [Range(0.05f, 0.55f)] public float bevelEdgeStrength = 0.24f;
        [Tooltip("Earthy warm tan ground-contact dust bounce on lower stone faces.")]
        public Color baseDustColor = new(0.59f, 0.52f, 0.44f, 1f);
        [Tooltip("Basal ambient occlusion darkening crevices and gaps between chunks.")]
        [Range(0.20f, 0.72f)] public float baseAoStrength = 0.52f;
        [Tooltip("Warm beige dust highlight color.")]
        public Color dustHiColor = new(0.87f, 0.80f, 0.69f, 1f);
        [Tooltip("Muted tan dust underside shadow color.")]
        public Color dustLoColor = new(0.64f, 0.56f, 0.46f, 1f);
        [Tooltip("Pale warm off-white tint for lingering dust motes.")]
        public Color moteColor = new(0.91f, 0.87f, 0.80f, 1f);

        public SeismicWaveSettings ToSettings(bool enabled = true)
        {
            return new SeismicWaveSettings(
                enabled,
                minLength,
                maxLength,
                lengthToWidthRatio,
                originWidthFraction,
                peakCrestHeight,
                chunkSizeScale,
                mainChunkCount,
                totalDuration,
                crestGapStrength,
                settleSpreadFraction,
                maxPopPebbles,
                pebbleHopSpeed,
                dustOpacity,
                dustScale,
                moteOpacity,
                stoneLitColor,
                stoneShadowTint,
                bevelEdgeColor,
                bevelEdgeStrength,
                baseDustColor,
                baseAoStrength,
                dustHiColor,
                dustLoColor,
                moteColor);
        }

        public static SeismicWaveSettings Resolve(SeismicWavePreset preset, bool enabled)
        {
            if (!enabled)
            {
                SeismicWaveSettings def = SeismicWaveSettings.Default;
                return new SeismicWaveSettings(
                    false,
                    def.MinLength,
                    def.MaxLength,
                    def.LengthToWidthRatio,
                    def.OriginWidthFraction,
                    def.PeakCrestHeight,
                    def.ChunkSizeScale,
                    def.MainChunkCount,
                    def.TotalDuration,
                    def.CrestGapStrength,
                    def.SettleSpreadFraction,
                    def.MaxPopPebbles,
                    def.PebbleHopSpeed,
                    def.DustOpacity,
                    def.DustScale,
                    def.MoteOpacity,
                    def.StoneLitColor,
                    def.StoneShadowTint,
                    def.BevelEdgeColor,
                    def.BevelEdgeStrength,
                    def.BaseDustColor,
                    def.BaseAoStrength,
                    def.DustHiColor,
                    def.DustLoColor,
                    def.MoteColor);
            }

            return preset != null ? preset.ToSettings(true) : SeismicWaveSettings.Default;
        }
    }
}
