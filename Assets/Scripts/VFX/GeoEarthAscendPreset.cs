using UnityEngine;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Entity-agnostic runtime configuration struct driving <see cref="GeoEarthAscendVfx"/>
    /// (Geo-Petra-inspired beveled Voronoi seismic earth-crack waves, rising ground slabs,
    /// molten ember fissures, crater collar eruption, ascending monolith spires, and dust/pebble bursts).
    /// </summary>
    public readonly struct GeoEarthAscendSettings
    {
        public readonly bool Enabled;
        public readonly Color StoneLitColor;
        public readonly Color StoneShadowTint;
        public readonly Color BevelEdgeColor;
        public readonly float BevelEdgeStrength;
        public readonly Color BaseDustColor;
        public readonly Color EmberGlowColor;
        public readonly Color AscendFlashColor;
        public readonly Color TelegraphRingColor;
        public readonly Color DustHiColor;
        public readonly Color DustLoColor;
        public readonly float DustOpacity;

        public readonly int WaveRowCount;
        public readonly int SlabsPerWaveRow;
        public readonly float WaveWidthStart;
        public readonly float WaveWidthEnd;
        public readonly float WaveAscendHeightMin;
        public readonly float WaveAscendHeightMax;
        public readonly float WaveSlabScale;
        public readonly float WaveOvershoot;
        public readonly float WaveSubsideFloor;

        public readonly int FootRingSlabCount;
        public readonly int CraterCollarSlabCount;
        public readonly int InnerSpireCount;
        public readonly int TelegraphPebbleCount;
        public readonly int EruptionPebbleBurstCount;
        public readonly float EmberFlashDuration;
        public readonly float CrackLingerSec;
        public readonly float CrackFadeSec;

        public GeoEarthAscendSettings(
            bool enabled,
            Color stoneLitColor,
            Color stoneShadowTint,
            Color bevelEdgeColor,
            float bevelEdgeStrength,
            Color baseDustColor,
            Color emberGlowColor,
            Color ascendFlashColor,
            Color telegraphRingColor,
            Color dustHiColor,
            Color dustLoColor,
            float dustOpacity,
            int waveRowCount,
            int slabsPerWaveRow,
            float waveWidthStart,
            float waveWidthEnd,
            float waveAscendHeightMin,
            float waveAscendHeightMax,
            float waveSlabScale,
            float waveOvershoot,
            float waveSubsideFloor,
            int footRingSlabCount,
            int craterCollarSlabCount,
            int innerSpireCount,
            int telegraphPebbleCount,
            int eruptionPebbleBurstCount,
            float emberFlashDuration,
            float crackLingerSec,
            float crackFadeSec)
        {
            Enabled = enabled;
            StoneLitColor = stoneLitColor;
            StoneShadowTint = stoneShadowTint;
            BevelEdgeColor = bevelEdgeColor;
            BevelEdgeStrength = Mathf.Clamp(bevelEdgeStrength, 0f, 1.5f);
            BaseDustColor = baseDustColor;
            EmberGlowColor = emberGlowColor;
            AscendFlashColor = ascendFlashColor;
            TelegraphRingColor = telegraphRingColor;
            DustHiColor = dustHiColor;
            DustLoColor = dustLoColor;
            DustOpacity = Mathf.Clamp01(dustOpacity);

            WaveRowCount = Mathf.Clamp(waveRowCount, 2, 8);
            SlabsPerWaveRow = Mathf.Clamp(slabsPerWaveRow, 3, 8);
            WaveWidthStart = Mathf.Max(0.45f, waveWidthStart);
            WaveWidthEnd = Mathf.Max(WaveWidthStart, waveWidthEnd);
            WaveAscendHeightMin = Mathf.Max(0.18f, waveAscendHeightMin);
            WaveAscendHeightMax = Mathf.Max(WaveAscendHeightMin, waveAscendHeightMax);
            WaveSlabScale = Mathf.Clamp(waveSlabScale, 0.4f, 2.2f);
            WaveOvershoot = Mathf.Clamp(waveOvershoot, 1.0f, 1.45f);
            WaveSubsideFloor = Mathf.Clamp(waveSubsideFloor, 0.10f, 0.90f);

            FootRingSlabCount = Mathf.Clamp(footRingSlabCount, 4, 12);
            CraterCollarSlabCount = Mathf.Clamp(craterCollarSlabCount, 6, 16);
            InnerSpireCount = Mathf.Clamp(innerSpireCount, 5, 11);
            TelegraphPebbleCount = Mathf.Clamp(telegraphPebbleCount, 6, 20);
            EruptionPebbleBurstCount = Mathf.Clamp(eruptionPebbleBurstCount, 8, 36);
            EmberFlashDuration = Mathf.Max(0.06f, emberFlashDuration);
            CrackLingerSec = Mathf.Max(0.25f, crackLingerSec);
            CrackFadeSec = Mathf.Max(0.25f, crackFadeSec);
        }

        public static GeoEarthAscendSettings Default => new(
            enabled: true,
            stoneLitColor: new Color(0.86f, 0.81f, 0.76f, 1f),
            stoneShadowTint: new Color(0.50f, 0.54f, 0.68f, 1f),
            bevelEdgeColor: new Color(1.0f, 0.96f, 0.89f, 1f),
            bevelEdgeStrength: 0.76f,
            baseDustColor: new Color(0.56f, 0.40f, 0.33f, 1f),
            emberGlowColor: new Color(2.85f, 0.90f, 0.20f, 1f),
            ascendFlashColor: new Color(2.15f, 1.68f, 1.02f, 1f),
            telegraphRingColor: new Color(2.80f, 0.56f, 0.14f, 1f),
            dustHiColor: new Color(0.90f, 0.75f, 0.63f, 1f),
            dustLoColor: new Color(0.56f, 0.41f, 0.34f, 1f),
            dustOpacity: 0.42f,
            waveRowCount: 6,
            slabsPerWaveRow: 6,
            waveWidthStart: 1.15f,
            waveWidthEnd: 2.35f,
            waveAscendHeightMin: 0.46f,
            waveAscendHeightMax: 1.02f,
            waveSlabScale: 1.0f,
            waveOvershoot: 1.20f,
            waveSubsideFloor: 0.42f,
            footRingSlabCount: 8,
            craterCollarSlabCount: 14,
            innerSpireCount: 9,
            telegraphPebbleCount: 16,
            eruptionPebbleBurstCount: 28,
            emberFlashDuration: 0.22f,
            crackLingerSec: 0.55f,
            crackFadeSec: 0.52f);
    }

    /// <summary>
    /// Reusable, Inspector-editable preset asset for <see cref="GeoEarthAscendVfx"/>.
    /// Shared across bosses, humanoid NPCs, and player earth/seismic abilities without any entity dependency.
    /// </summary>
    [CreateAssetMenu(
        menuName = "Ethereal Star/VFX/Geo Earth Ascend Preset",
        fileName = "GeoEarthAscend_AshenStomp",
        order = 24)]
    public sealed class GeoEarthAscendPreset : ScriptableObject
    {
        [Header("Geo Petra Faceted Stone & Bevel Palette")]
        public Color stoneLitColor = new(0.86f, 0.81f, 0.76f, 1f);
        public Color stoneShadowTint = new(0.50f, 0.54f, 0.68f, 1f);
        public Color bevelEdgeColor = new(1.0f, 0.96f, 0.89f, 1f);
        [Range(0f, 1.5f)] public float bevelEdgeStrength = 0.76f;
        public Color baseDustColor = new(0.56f, 0.40f, 0.33f, 1f);

        [Header("Ethereal Star Molten Ember Ascend Identity")]
        [ColorUsage(false, true)] public Color emberGlowColor = new(2.85f, 0.90f, 0.20f, 1f);
        [ColorUsage(false, true)] public Color ascendFlashColor = new(2.15f, 1.68f, 1.02f, 1f);
        [ColorUsage(false, true)] public Color telegraphRingColor = new(2.80f, 0.56f, 0.14f, 1f);

        [Header("Restrained Warm Terracotta Dust")]
        public Color dustHiColor = new(0.90f, 0.75f, 0.63f, 1f);
        public Color dustLoColor = new(0.56f, 0.41f, 0.34f, 1f);
        [Range(0.10f, 0.85f)] public float dustOpacity = 0.42f;

        [Header("Seismic Earth-Ascend Traveling Wave")]
        [Range(2, 8)] public int waveRowCount = 6;
        [Range(3, 8)] public int slabsPerWaveRow = 6;
        [Min(0.45f)] public float waveWidthStart = 1.15f;
        [Min(0.65f)] public float waveWidthEnd = 2.35f;
        [Min(0.18f)] public float waveAscendHeightMin = 0.46f;
        [Min(0.30f)] public float waveAscendHeightMax = 1.02f;
        [Range(0.5f, 2.0f)] public float waveSlabScale = 1.0f;
        [Range(1.0f, 1.45f)] public float waveOvershoot = 1.20f;
        [Range(0.10f, 0.90f)] public float waveSubsideFloor = 0.42f;

        [Header("Origin Foot Ring & Target Crater Eruption")]
        [Range(4, 12)] public int footRingSlabCount = 8;
        [Range(6, 16)] public int craterCollarSlabCount = 14;
        [Range(5, 11)] public int innerSpireCount = 9;
        [Range(6, 20)] public int telegraphPebbleCount = 16;
        [Range(8, 36)] public int eruptionPebbleBurstCount = 28;
        [Range(0.08f, 0.50f)] public float emberFlashDuration = 0.22f;
        [Range(0.25f, 2.50f)] public float crackLingerSec = 0.55f;
        [Range(0.25f, 2.00f)] public float crackFadeSec = 0.52f;

        public GeoEarthAscendSettings ToSettings(bool enabled = true)
        {
            return new GeoEarthAscendSettings(
                enabled,
                stoneLitColor,
                stoneShadowTint,
                bevelEdgeColor,
                bevelEdgeStrength,
                baseDustColor,
                emberGlowColor,
                ascendFlashColor,
                telegraphRingColor,
                dustHiColor,
                dustLoColor,
                dustOpacity,
                waveRowCount,
                slabsPerWaveRow,
                waveWidthStart,
                waveWidthEnd,
                waveAscendHeightMin,
                waveAscendHeightMax,
                waveSlabScale,
                waveOvershoot,
                waveSubsideFloor,
                footRingSlabCount,
                craterCollarSlabCount,
                innerSpireCount,
                telegraphPebbleCount,
                eruptionPebbleBurstCount,
                emberFlashDuration,
                crackLingerSec,
                crackFadeSec);
        }

        public static GeoEarthAscendSettings Resolve(GeoEarthAscendPreset preset, bool enabled)
        {
            if (preset != null) return preset.ToSettings(enabled);
            GeoEarthAscendSettings d = GeoEarthAscendSettings.Default;
            return enabled ? d : new GeoEarthAscendSettings(
                false, d.StoneLitColor, d.StoneShadowTint, d.BevelEdgeColor, d.BevelEdgeStrength,
                d.BaseDustColor, d.EmberGlowColor, d.AscendFlashColor, d.TelegraphRingColor,
                d.DustHiColor, d.DustLoColor, d.DustOpacity, d.WaveRowCount, d.SlabsPerWaveRow,
                d.WaveWidthStart, d.WaveWidthEnd, d.WaveAscendHeightMin, d.WaveAscendHeightMax,
                d.WaveSlabScale, d.WaveOvershoot, d.WaveSubsideFloor, d.FootRingSlabCount,
                d.CraterCollarSlabCount, d.InnerSpireCount, d.TelegraphPebbleCount,
                d.EruptionPebbleBurstCount, d.EmberFlashDuration, d.CrackLingerSec, d.CrackFadeSec);
        }
    }
}
