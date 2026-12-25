using UnityEngine;
using EtherealStar.Vfx;

namespace EtherealStar.Boss
{
    public enum ColossusBossMode
    {
        Auto,
        Idle,
        Run,
        Punch,
    }

    public enum RegentAttack { HighSweep, RiftStomp, OverheadSlam, ReturnSweep, DiagonalRake }
    public enum RegentDrill { Mixed, HighOnly, StompOnly, SlamOnly, DoubleSweep, ReturnOnly, RakeOnly }

    public enum ColossusBossState
    {
        Idle,
        Run,
        Punch,
        Stagger,
    }

    /// <summary>
    /// Developer-editable ScriptableObject tuning for the Colossus Boss
    /// and the Ashen Regent dodge drills.
    /// </summary>
    [CreateAssetMenu(menuName = "Ethereal Star/Boss/Colossus Boss Config", fileName = "DefaultColossusBossConfig")]
    public sealed class ColossusBossConfig : ScriptableObject
    {
        [Header("Locomotion & Arena Engagement (world-boss.js)")]
        [Tooltip("Lumbering stone-golem pursuit speed (m/s).")]
        public float runSpeed = 3.1f;
        [Tooltip("Melee strike trigger range at 1.0x scale (scales automatically with transform scale).")]
        public float attackRange = 1.89f;
        [Tooltip("Where pursuit stops to strike at 1.0x scale (scales automatically with transform scale).")]
        public float pursuitStopDist = 1.6f;
        [Tooltip("Active combat engagement range around player/spawn at 1.0x scale (scales automatically).")]
        public float engageMaxRange = 14.0f;
        [Tooltip("Arrival tolerance when returning to home spawn (m).")]
        public float homeReturnDist = 0.40f;
        [Tooltip("If false (Elden Ring giant default), the boss plants its feet solidly and does NOT slide forward while attacking.")]
        public bool allowAttackLungeMovement = false;
        [Tooltip("Optional pre-swing forward lunge speed when allowAttackLungeMovement is enabled (m/s).")]
        public float preSwingPushSpeed = 2.6f;
        [Tooltip("Minimum gap maintained during optional pre-swing forward push (m).")]
        public float preSwingStopDist = 1.45f;

        [Header("Giant Rotation & Heavy Weight Feel (Elden Ring Style)")]
        [Tooltip("Max heavy turn-in-place speed during Idle/Alert at 1.0x scale (deg/s; scales heavier as boss scale increases).")]
        [Range(20f, 180f)] public float idleTurnSpeedDeg = 72f;
        [Tooltip("Max turning speed while lumbering in Run pursuit at 1.0x scale (deg/s; scales heavier with boss scale).")]
        [Range(20f, 180f)] public float pursuitTurnSpeedDeg = 82f;
        [Tooltip("Max slow telegraph tracking speed during Hit 1 / Hit 2 wind-up at 1.0x scale (deg/s; active swings lock to 0).")]
        [Range(10f, 120f)] public float windupTurnSpeedDeg = 38f;
        [Tooltip("Max slow drag turn speed during post-combo recovery at 1.0x scale (deg/s).")]
        [Range(5f, 90f)] public float recoveryTurnSpeedDeg = 22f;
        [Tooltip("Rotational inertia acceleration (deg/s^2) so giant turns build weight and decelerate smoothly instead of snapping.")]
        [Range(60f, 600f)] public float yawAccelDegPerSec2 = 220f;
        [Tooltip("Maximum angle off forward (degrees) within which the giant will initiate a new attack combo; beyond this it pivots in place first.")]
        [Range(15f, 90f)] public float attackStartMaxAngleDeg = 42f;
        [Tooltip("Attack animation time scale when scaled to giant size (>= 1.8x) for snappy yet weighty Soulsborne telegraphs.")]
        [Range(0.55f, 1.60f)] public float giantAttackSpeedScale = 1f;
        [Tooltip("Additional speed multiplier applied specifically during active claw swing arcs (Hit 1 & Hit 2) so swings snap through faster while telegraphs stay readable.")]
        [Range(0.80f, 2.00f)] public float swingSpeedMultiplier = 1f;

        [Header("Ashen Regent | Dodge training")]
        [Tooltip("Mixed cycles through five strings. Single drills repeat one attack.")]
        public RegentDrill drill;
        [Min(0.35f)] public float highWindup = 0.44f;
        [Min(0.35f)] public float stompWindup = 0.64f;
        [Min(0.55f)] public float slamWindup = 0.78f;
        [Range(0.3f, 1f)] public float followUpWindupScale = 0.46f;
        [Range(0.08f, 0.35f)] public float dodgeLead = 0.22f;
        [Min(0f)] public float comboCooldown = 0.35f;
        public bool enableSecondHit = true;

        [Header("Contact heights in player world metres")]
        [Range(1.2f, 2f)] public float highHeight = 1.66f;
        [Range(0.18f, 0.55f)] public float clawRadius = 0.36f;

        [Header("Rift Stomp | world metres and seconds")]
        [Range(0.28f, 0.75f)] public float eruptionDelay = 0.40f;
        [Range(0.7f, 1.8f)] public float eruptionRadius = 1.15f;
        [Range(1f, 3f)] public float spikeHeight = 2.15f;
        public Material spikeStone;
        public Material fissureGlow;

        [Header("Seismic Wave Ground Attack VFX")]
        [Tooltip("Dedicated Seismic Wave preset (SeismicWave_BossStomp.asset): widening triangular wedge of matte broken stone chunks, warm tan ground dust, and popping pebbles (zero glow or tall spikes).")]
        public SeismicWavePreset seismicWavePreset;
        [Tooltip("Enables the low ground-hugging Seismic Wave broken-stone wedge VFX for Rift Stomp.")]
        public bool enableSeismicWaveVfx = true;

        [Header("Legacy Geo Earth Ascend Stomp VFX (Fallback)")]
        [Tooltip("Legacy Geo-Petra Earth-Crack & Earth-Ascend preset (GeoEarthAscend_AshenStomp.asset), used only if enableSeismicWaveVfx is disabled.")]
        public GeoEarthAscendPreset earthAscendPreset;
        [Tooltip("Enables legacy molten earth-crack & spire ascend VFX when Seismic Wave is disabled.")]
        public bool enableGeoEarthAscendVfx = false;

        [Header("Hitbox, Lock-On & Impact")]
        public float colliderRadius = 0.85f;
        public float colliderHeight = 2.45f;
        public float lockOnFocusHeight = 1.65f;
        public float hit1CameraShake = 0.25f;
        public float hit2CameraShake = 0.28f;

        [Header("Combat Hit Recoil, Knockback & Stagger")]
        [Tooltip("Maximum grounded knockback distance (meters) on an overwhelming Nuke Punch before armor resistance scales it.")]
        [Min(0f)] public float impactPushbackDistance = 8.2f;
        [Tooltip("Exponential ground-friction damping rate for boss knockback skid (lower = longer, heavier foot-scraping slide).")]
        [Min(1.5f)] public float impactPushbackDecay = 2.65f;
        [Tooltip("Knockback resistance while idle, pursuing, or early windup (0 = full knockback, 1 = immovable).")]
        [Range(0f, 0.95f)] public float idleArmorResistance = 0.12f;
        [Tooltip("Hyper-armor knockback resistance during committed active swings (preserves swing AI while still delivering strong recoil & shove).")]
        [Range(0f, 0.95f)] public float activeSwingArmorResistance = 0.50f;
        [Tooltip("Peak additive torso pitch/twist recoil amplitude (radians).")]
        [Range(0f, 0.85f)] public float recoilTorsoRadians = 0.58f;
        [Tooltip("Peak additive neck/head whip recoil amplitude (radians).")]
        [Range(0f, 1.10f)] public float recoilHeadRadians = 0.80f;
        [Tooltip("Peak additive asymmetric shoulder flare recoil amplitude (radians).")]
        [Range(0f, 0.85f)] public float recoilShoulderRadians = 0.56f;
        [Tooltip("Brief local hit-freeze pause on boss motion when struck solidly (seconds).")]
        [Range(0f, 0.12f)] public float impactHitFreezeSec = 0.055f;
        [Tooltip("Enables the weighty foot-scraping titan stagger animation sample when struck by heavy impacts.")]
        public bool enableHeavyStagger = true;
        [Tooltip("Allows overwhelming confirmed heavy attacks (such as Niko's Nuke Punch) to interrupt and override the boss's active swing pose into heavy stagger.")]
        public bool allowHeavyStaggerInterruptDuringSwing = true;
        [Tooltip("Total duration of the heavy titan skid stagger & balance-recovery animation sample (seconds).")]
        [Range(0.75f, 2.80f)] public float staggerDuration = 1.75f;
        [Tooltip("Minimum combat impact impulse required to overpower the boss's stability into a full heavy stagger.")]
        [Range(0.40f, 1.50f)] public float staggerImpulseThreshold = 0.72f;
        [Tooltip("Overall pose amplitude multiplier for the titan stagger animation sample.")]
        [Range(0.60f, 1.40f)] public float staggerPoseIntensity = 1.08f;
        [Tooltip("Brief combat grace cooldown after recovering from a full stagger before initiating the next combo (seconds).")]
        [Min(0f)] public float staggerRecoveryCooldown = 0.40f;

        [Header("Ground Furrow Trail, Lifted Ground Cubes & Lifting Rocks")]
        [Tooltip("Carves a single continuous excavated ground crater/furrow lined with lifted 3D ground cube slabs along both sides and kicks up rocks during knockback skids.")]
        public bool enableGroundSkidVfx = true;
        [Tooltip("Minimum horizontal knockback slide speed (m/s) required to carve the ground furrow and erupt lifted ground cubes.")]
        [Range(0.5f, 6.0f)] public float skidMinSpeed = 1.8f;
        [Tooltip("Unified continuous ground furrow total width at 1.0x scale (meters; scales automatically with boss scale).")]
        [Range(0.65f, 3.20f)] public float skidMarkWidth = 1.55f;
        [Tooltip("Target lifted ground cube height/thickness along both crater sides at 1.0x scale (meters; scales automatically with boss scale).")]
        [Range(0.10f, 0.70f)] public float skidBermHeight = 0.34f;
        [Tooltip("Seconds the carved ground crater and lifted ground cubes remain crisp before sinking back into the terrain.")]
        [Range(0.5f, 8.0f)] public float skidMarkHoldSec = 3.4f;
        [Tooltip("Seconds over which the ground crater fades and lifted ground cubes sink back into the floor.")]
        [Range(0.5f, 6.0f)] public float skidMarkFadeSec = 2.0f;
        [Tooltip("Peak ballistic rocks/shards kicked up per second along both furrow sides at high knockback speed.")]
        [Range(4f, 60f)] public float skidRockSpawnRate = 26f;
        [Tooltip("Scale multiplier for lifted ground cubes and kicked-up rock shards.")]
        [Range(0.5f, 2.0f)] public float skidRockSizeScale = 1.0f;
        [Tooltip("Upward and forward launch speed scale for kicked-up rocks (m/s).")]
        [Range(2.0f, 12.0f)] public float skidRockLaunchSpeed = 6.2f;

        [Header("Knockback Spiky Streak Character Smear")]
        [Tooltip("Dedicated saved spiky smear preset asset (KnockbackSmear_SpikyStreak.asset). When assigned, overrides the inline fallback parameters below.")]
        public KnockbackSmearPreset knockbackSmearPreset;
        [Tooltip("Renders a single anchored GPU-skinned character smear behind the opaque Boss (zero detached afterimages) using ridged 3D FBM spikes, sharp streak carving, and stepped anime jitter.")]
        public bool enableKnockbackSmearAndStreaks = true;
        [Tooltip("Minimum knockback push speed (m/s) required to drive the spiky knockback smear.")]
        [Range(0.5f, 12.0f)] public float knockbackMotionMinSpeed = 2.0f;
        [Tooltip("Knockback speed (m/s) at which the spiky smear reaches full elongation and intensity.")]
        [Range(6.0f, 32.0f)] public float knockbackSmearPeakSpeed = 16.5f;
        [Tooltip("Base maximum spiky smear trail reach at 1.0x boss scale (meters; scales automatically with giant scale).")]
        [Range(0.8f, 6.5f)] public float knockbackSmearMaxLength = 3.25f;
        [Tooltip("Exponential catch-up rate of trailing bone lag (lower = longer elongated spikes; accelerates as the boss slows down).")]
        [Range(1.5f, 16.0f)] public float knockbackSmearLagRate = 4.2f;
        [Tooltip("Quadratic-Bezier stretch multiplier on the Boss's spiky GPU-skinned smear.")]
        [Range(0.2f, 2.2f)] public float knockbackSmearStretch = 1.48f;
        [Tooltip("Bind-pose ridged 3D FBM frequency controlling how many sharp spikes erupt off the Boss silhouette.")]
        [Range(1.5f, 20.0f)] public float knockbackSmearNoiseScale = 9.2f;
        [Tooltip("Ridged 3D FBM spike exponent (higher = narrower, sharper, more aggressive needle spikes).")]
        [Range(0.6f, 4.5f)] public float knockbackSmearNoisePower = 2.85f;
        [Tooltip("Strength of jagged spike-length variation and uneven streak spacing.")]
        [Range(0f, 1f)] public float knockbackSmearIrregularity = 0.90f;
        [Tooltip("Inward taper pinch tightening elongated spikes into taut directional spears.")]
        [Range(0f, 0.85f)] public float knockbackSmearTaperPinch = 0.24f;
        [Tooltip("Tip chop breakup snapping needle tips into jagged shards as the boss decelerates.")]
        [Range(0f, 1f)] public float knockbackBreakupStrength = 0.78f;
        [Tooltip("Charcoal ink edge weight wrapping every jagged spike blade.")]
        [Range(0f, 1f)] public float knockbackSketchInkMix = 0.82f;
        [Tooltip("Velocity-scaled kinetic ridge sheen slicing down razor spike centerlines.")]
        [Range(0f, 1f)] public float knockbackSheenStrength = 0.58f;
        [Tooltip("Peak graphic opacity inside the crisp cut-out spiky streaks.")]
        [Range(0.15f, 1.0f)] public float knockbackSmearOpacity = 0.96f;
        [Tooltip("Warm kinetic ridge sheen highlight color along fast-launch spike spines.")]
        public Color knockbackStreakCoreColor = new(1.0f, 0.72f, 0.36f, 1f);
        [Tooltip("Dark charcoal ink tint blended with the boss's own pigment along spike edges and root teeth.")]
        public Color knockbackStreakEdgeColor = new(0.05f, 0.04f, 0.07f, 1f);
        [Tooltip("Enables one-sided directional motion blur on the Boss streaking back toward where the knockback came from (overridden by knockbackSmearPreset when assigned).")]
        public bool enableKnockbackMotionBlur = true;
        [Tooltip("World-space directional motion blur span at 1.0x boss scale at peak knockback speed (meters).")]
        [Range(0.15f, 3.2f)] public float knockbackMotionBlurSpan = 1.35f;
        [Tooltip("Peak master intensity of the Boss's directional knockback motion blur.")]
        [Range(0f, 1f)] public float knockbackMotionBlurIntensity = 0.90f;
        [Tooltip("How strongly the directional motion blur smears across the Boss's body while keeping its leading silhouette sharp.")]
        [Range(0f, 1f)] public float knockbackMotionBlurBodyMix = 0.78f;
        [Tooltip("Trailing blur wake skirt reach behind the Boss toward the knockback origin (fraction of span).")]
        [Range(0f, 1.35f)] public float knockbackMotionBlurWakeTail = 0.90f;
        [Tooltip("Opacity of the directional motion-blur wake fading off the Boss's trailing edge.")]
        [Range(0f, 1f)] public float knockbackMotionBlurTailOpacity = 0.85f;

        public SeismicWaveSettings ResolveSeismicWaveSettings()
        {
            return SeismicWavePreset.Resolve(seismicWavePreset, enableSeismicWaveVfx);
        }

        public GeoEarthAscendSettings ResolveEarthAscendSettings()
        {
            return GeoEarthAscendPreset.Resolve(earthAscendPreset, enableGeoEarthAscendVfx);
        }

        public HeavyGroundSkidSettings ResolveGroundSkidSettings()
        {
            return new HeavyGroundSkidSettings(
                enableGroundSkidVfx,
                skidMinSpeed,
                skidMarkWidth,
                skidMarkHoldSec,
                skidMarkFadeSec,
                skidRockSpawnRate,
                skidRockSizeScale,
                skidRockLaunchSpeed,
                skidBermHeight);
        }

        public KnockbackSmearSettings ResolveKnockbackSmearSettings()
        {
            KnockbackSmearSettings fallback = new(
                enableKnockbackSmearAndStreaks,
                knockbackMotionMinSpeed,
                knockbackSmearPeakSpeed,
                knockbackSmearMaxLength,
                knockbackSmearLagRate,
                knockbackSmearStretch,
                knockbackSmearNoiseScale,
                knockbackSmearNoisePower,
                knockbackSmearIrregularity,
                knockbackSmearTaperPinch,
                knockbackBreakupStrength,
                knockbackSketchInkMix,
                knockbackSheenStrength,
                knockbackSmearOpacity,
                22f,
                knockbackStreakCoreColor,
                knockbackStreakEdgeColor,
                enableKnockbackSmearAndStreaks && enableKnockbackMotionBlur,
                knockbackMotionBlurSpan,
                knockbackMotionBlurIntensity,
                knockbackMotionBlurBodyMix,
                knockbackMotionBlurWakeTail,
                knockbackMotionBlurTailOpacity);
            return KnockbackSmearPreset.Resolve(knockbackSmearPreset, in fallback, enableKnockbackSmearAndStreaks);
        }

        [Header("RigelFrix Per-Bone Claw Smear (world-smear.js)")]
        public float smearLagWeight = 6.8f;
        public float smearStretch = 1.48f;
        [Tooltip("Spatial 3D noise scale (RigelFrix 34.0 / 2.65 baked boss scale = 12.8).")]
        public float smearNoiseScale = 12.8f;
        public float smearNoisePower = 2.35f;
        public Color smearSheenColor = new(0.28f, 0.09f, 0.02f, 1f);
    }
}
