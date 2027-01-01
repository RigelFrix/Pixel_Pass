# Pixel_Pass — Repository-Wide Attack Classification & Dodge Readiness Audit

> [!NOTE]
> **Audit Scope & Method:** Read-only code, asset, prefab, and scene inspection across `Assets/Scripts/`, `Assets/Settings/`, `Assets/Characters/`, `Assets/Prefabs/`, and `Assets/Scenes/` (`MovementGym.unity`, `Island.unity`). No project files were modified and no dodge-selection logic was implemented. Every attack entry, geometry value, timing figure, and status label below is traced directly to source code and serialized assets.

---

## 1. Executive Summary & Maturity Inventory

Across the repository, **23 distinct attack definitions / schemas** were identified across **6 actors/systems**, plus **1 defensive counter-reaction** (Sekiro Precision Parry) and **0 environmental/trap hazards**.

| Maturity Status | Count | Systems & Attacks |
|---|---:|---|
| **Fully Implemented (Active Gameplay)** | **12** | Colossus Boss (5), Humanoid NPC (1), Player Sword Combat (4), Player `DekuSmashPunch` (1), Player Aerial Perfect Counterthrow (1) |
| **Partially Implemented / Experimental** | **5** | Player Unarmed Kicks (`LowKick`, `HighKick`, `ComboTornadoKick`, `GroundedTornadoKick/Alt`, `RunningFlipKick/Alt`) — animation, movement, hitstop & VFX work, **zero target hit detection or damage dispatch** |
| **Test-Only / Dev Prototype** | **2** | DevGym `TestMissileDrone` Giant Cube Monolith (`F8`), DevGym `TestGunnerRobot` Rapid Cube Bullet Volley (`F9`) — live in `MovementGym.unity`, zero HP damage |
| **Deprecated / Removed / Schema-Only** | **4** | Removed NPC attacks (`TwoHandedOverheadBreaker`, `Special_WhirlwindCleave`, `DualWieldTwinCrossFlurry`) + uninstantiated enum `NpcAttackArchetype.LungingThrust` |
| **Verified Absent in Codebase** | **0** | Environmental hazards, traps, kill-damage planes (only non-damaging `VoidRescue` teleport), grabs/captures, beams/lasers, persistent AoE/DoT zones, active lobbed/explosive/homing enemy projectiles |

### Quick System Map by Scene

- **`MovementGym.unity`:** Contains `Niko.prefab` (with `CharacterWeaponCombatController`, `CharacterParryController`), `ColossusBoss.prefab`, `CombatDummy_XBot.prefab` (`HumanoidNpcBrain` + `CombatSparringDummyController`), `TestMissileDrone.prefab`, `TestGunnerRobot.prefab`, `Pickup_RunedCleaverSword.prefab`, and static `TrainingDummy_Hub` (`CombatImpactDummyResponder`).
- **`Island.unity`:** Contains `Niko.prefab` and `ColossusBoss.prefab` only (no NPC dummy, no ranged drones, no weapon pickups, and no environmental damage hazards).
- **Important Global Finding:** `CombatTargetEntity` (the project's HP/shield/faction contract) is **not attached to any scene object or prefab** in either scene; it is currently instantiated only in EditMode unit tests.

---

## 2. Multi-Dimensional Attack Classification Taxonomy

Rather than forcing attacks into a single mutually exclusive label, every attack in `Pixel_Pass` is classified across **four orthogonal dimensions** so future contextual dodge selection reads physical threat properties rather than enemy names.

### Dimension A — Attack Delivery & Physical Behavior

| Code | Category | Physical Threat Signature | Present in Repo? |
|---|---|---|---|
| `DEL-MELEE-SWEEP` | **Sweeping Horizontal Melee** | Limb or blade sweeps laterally across a horizontal arc at a roughly constant height band | **Yes** (`HighSweep`, `ReturnSweep`, `AnimeInwardSlash`, `DeflectCounterSlash`) |
| `DEL-MELEE-DIAG` | **Diagonal Sweeping Melee** | Limb or blade cuts obliquely across both horizontal and vertical axes (high-to-low or low-to-high) | **Yes** (`DiagonalRake`, `SlashRightToLeft`, `SlashRisingBackhand`) |
| `DEL-MELEE-SLAM` | **Vertical Overhead Cleave / Slam** | Narrow-width, high-vertical downward strike collapsing onto a grounded impact zone | **Yes** (`OverheadSlam`, `HeavyOverheadFinisher`) |
| `DEL-MELEE-METEOR` | **Leaping / Aerial Meteor Impact** | Attacker launches airborne, closes distance, and drives downward into a single-frame contact burst | **Yes** (`DekuSmashPunch`) |
| `DEL-MELEE-KICK` | **Martial / Acrobatic Kick Strike** | Grounded or spinning/flipping leg strike (low sweep, high snap, or rising tornado/flip) | **Partial** (`LowKick`, `HighKick`, `ComboTornadoKick`, `GroundedTornadoKick`, `RunningFlipKick`) |
| `DEL-PROJ-LINEAR` | **Direct Linear Projectile** | High-speed constant-velocity projectile traveling on a locked straight line | **Yes (Prototype)** (`TestMissileDrone` Monolith, `TestGunnerRobot` Bullets) |
| `DEL-PROJ-RETURN` | **Counter-Returned Projectile** | Caught projectile whipped tangentially back via locked homing or free-cursor linear flight | **Yes** (`PerfectCounterThrow` return flight) |
| `DEL-AOE-ERUPTION` | **Delayed Ground Eruption** | Fixed world-space ground cylinder planted at stomp/cast time, erupting upward after a telegraph delay | **Yes** (`RiftStomp`) |
| `DEL-MELEE-THRUST` | **Piercing / Lunging Thrust** | Narrow forward linear stab with strong depth penetration *(Future)* | Schema enum only (`LungingThrust`) |
| `DEL-MELEE-SPIN` | **360° Whirlwind / Radial Melee** | Full-circle sweeping spin around attacker *(Future)* | Removed legacy (`Special_WhirlwindCleave`) |
| `DEL-PROJ-LOBBED` | **Lobbed / Ballistic / Explosive** | Gravity-arcing projectile with area detonation *(Future)* | Dormant field (`TestCubeMissile.gravity = 0`) |
| `DEL-PROJ-HOMING` | **Active Homing Enemy Projectile** | Steering projectile that continuously curves toward the player *(Future)* | Dormant field (`TestCubeMissile.homingTurnDegPerSec = 0`) |
| `DEL-MELEE-GRAB` | **Grab / Capture** | Unblockable close-range capture requiring displacement *(Future)* | **Absent** |
| `DEL-CHARGE-RUSH` | **Charge / Rush** | Full-body high-speed lunging collision volume *(Future)* | **Absent** |
| `DEL-BEAM-LINEAR` | **Beam / Sustained Ray** | Sweeping or fixed continuous line damage *(Future)* | **Absent** |
| `DEL-AOE-HAZARD` | **Persistent Area Hazard / Trap** | Lingering floor zone or environmental hazard *(Future)* | **Absent** |

### Dimension B — Attack Source

| Code | Source | Active Controllers |
|---|---|---|
| `SRC-BOSS` | **Colossus Boss** | [ColossusBossController.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Boss/ColossusBossController.cs), [RegentStrike.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Boss/RegentStrike.cs) |
| `SRC-NPC` | **Humanoid NPC** | [HumanoidNpcBrain.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/NPC/HumanoidNpcBrain.cs), [HumanoidNpcCombatExecutor.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/NPC/HumanoidNpcCombatExecutor.cs) |
| `SRC-PLAYER-ARMED` | **Player (Armed Weapon)** | [CharacterWeaponCombatController.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Combat/CharacterWeaponCombatController.cs) |
| `SRC-PLAYER-UNARMED` | **Player (Unarmed Martial / Special)** | [CharacterAttackController.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Combat/CharacterAttackController.cs) |
| `SRC-PLAYER-COUNTER` | **Player (Counter-Projectile)** | [ProjectileCounterController.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Combat/ProjectileCounterController.cs), [TestCubeMissile.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/DevGym/TestCubeMissile.cs) |
| `SRC-DEVGYM-PROTO` | **DevGym Ranged Prototype** | [TestMissileDrone.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/DevGym/TestMissileDrone.cs), [TestGunnerRobot.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/DevGym/TestGunnerRobot.cs) |
| `SRC-ENV` | **Environmental / Trap** | *None currently implemented* |

### Dimension C — Damage & Secondary Impact Characteristics

> [!IMPORTANT]
> **Actual Codebase Truth:** There is **no damage-type enum** (no Slash / Blunt / Piercing / Elemental / True / DoT split) anywhere in `Pixel_Pass`. Furthermore, **no player health system exists** — Boss, Drone, and Gunner attacks do not call `CombatHitResolver` or subtract HP at all.

**Actually Implemented Damage / Impact Channels Today:**

| Code | Implemented Channel | Exact Mechanism in Code |
|---|---|---|
| `DMG-RAW-NUMERIC` | **Untyped Numeric HP/Shield Damage** | `float rawDamage`, `bool isCrit`, `shieldDamage` via [CombatHitResolver.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Combat/CombatHitResolver.cs) → [CombatTargetEntity.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Combat/CombatTargetEntity.cs) (Shield absorbs before Health). Used by Player Sword (`25`–`55`) & NPC (`22` / `35`). |
| `DMG-IMPULSE-STAGGER` | **Kinetic Impulse & Stagger Reaction** | `CombatImpactHit` (`ImpulseStrength`, `ForceHeavyStaggerOverride`, `HitstopSec`) via `ICombatImpactReceiver`. Drives Boss `8.2 m` knockback + `1.75 s` heavy skid stagger, NPC recoil, and dummy spring tilt. |
| `DMG-TELEMETRY-ONLY` | **Hit Telemetry / Feedback Only (0 HP)** | Fires `OnHitPlayer`, `cameraImpulse`, HUD flash, and hit counter without numeric HP damage. Used by all 5 Boss attacks, Drone Monolith, and Gunner Bullets. |
| `DMG-COUNTER-STUN` | **Projectile Return Stagger (0 HP)** | `NotifyCounterProjectileHit` triggers brief recoil/stagger on `TestMissileDrone` / `TestGunnerRobot` with no HP deduction. |
| `DMG-POSTURE-PARRY` | **Parry Deflection Posture & Pushback** | `DeflectionReactionPayload` (`PostureDamage = 0.62 / 1.20`, `PushbackSpeed = 4.5 / 7.6 m/s`, `CausesGuardBreak`) via [CharacterParryController.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Combat/CharacterParryController.cs) — defensive counter-reaction, not an attack. |
| `DMG-NONE-UNWIRED` | **No Damage / No Hit Resolution Yet** | Unarmed kicks fire `OnAttackImpact` + hitstop + VFX only; no target query or damage call exists. |

**Proposed Future Damage Extensions *(Not Yet Implemented)*:** Physical subtypes (`Slash`, `Blunt`, `Piercing`), `Explosive` / `Shockwave`, `Elemental`, `GuardBreak` / `Unblockable`, and `DamageOverTime` / `Status`. Keep these decoupled from evasion geometry so a dodge selector never has to inspect elemental types unless a hazard persists.

### Dimension D — Evasion-Relevant Threat Properties (Core Drivers for Contextual Dodging)

These are the exact physical properties that determine *which* dodge animation makes physical and visual sense:

1. **Threat Height Band (`HeightBand`):** `LowGround` (`0–0.8 m`), `MidTorso` (`0.8–1.4 m`), `HighHead` (`1.4–2.1 m`), `FullVerticalColumn` (`0–2.2+ m`), `AirborneDescending`.
2. **Spatial Plane & Sweep Handedness (`ThreatPlane` / `SweepSide`):** `HorizontalR2L`, `HorizontalL2R`, `DiagonalHighToLow`, `DiagonalLowToHigh`, `VerticalDownward`, `GroundUpward`, `LinearIncoming`.
3. **Displacement Requirement (`EvasionConstraint`):**
   - `InPlaceDuckable`: High arc passes over a crouched/limbo silhouette (`RequiresDisplacement = false`).
   - `RequiresLateralDisplacement`: Vertical slam, diagonal rake, or wide forward body mass — ducking in place gets hit.
   - `RequiresZoneExitOrJump`: Ground eruption / shockwave — requires leaving footprint or jumping vertically above rise height.
   - `CounterCatchableAirborne`: Incoming projectile exposing `ICounterableProjectile`.
4. **Tracking & Commitment (`TrackingProfile`):** `LockedBeforeSwing`, `EarlyWindupTrackThenLock`, `FixedWorldGroundZone`, `LiveHoming`.
5. **Hit Cadence & Persistence (`Cadence`):** `SingleInstantFrame`, `SweptActiveWindow`, `DelayedDetonation`, `TwoHitComboChain`, `ContinuousStream`.
6. **Defensive Permissions (`DefenseFlags`):** `EvadableByIFrames`, `Blockable`, `ParryDeflectable`, `HeavyDeflectable`, `PerilousUnblockable`, `AirCounterable`.

---

## 3. Complete Attack Classification Catalog

> **Notation:** All distances/radii are in meters (`m`), times in seconds (`s`), frames at `60 fps` unless noted. `Unknown` / `Not Implemented` marks fields genuinely absent from code. Boss dimensions shown at `bossScale = 1.0` (`DefaultColossusBossConfig.asset`, `ColossusBoss.prefab`).

### 3A. Fully Implemented Active Attacks (12)

| Attack ID | Attack Name | Source | Delivery Category | Damage Category | Attack Geometry | Direction / Trajectory | Behavior | Timing | Existing Evasion Support | Implementation References |
|---|---|---|---|---|---|---|---|---|---|---|
| `BOSS_COLOSSUS_HIGH_SWEEP` | **Ashen Regent — High Sweep** | `SRC-BOSS` (Colossus Boss) | `DEL-MELEE-SWEEP` | `DMG-TELEMETRY-ONLY` (0 HP; camera impulse + hit log) | Swept palm sphere `r = 0.36 m` (up to 14 substeps) at `y = 1.66 m`, reach `2.65 m`; threat cone `±56°` | Right-arm horizontal arc from `+76° → -76°` (R→L across player's head/chest) | Single-hit or Hit 1/2 in `Mixed` 2-hit chains; locks facing during windup, no mid-swing tracking | `windup = 0.44 s` (chain follow-up `0.35 s` floor), `swing = 0.17 s`, `active = [0.454, 0.596 s]`, `impact = 0.525 s`, `recovery = 0.58 s` (chaining `0.20 s`), `dodgeLead = 0.22 s` | `IDodgeableThreat` (`PreferMirrorDodge = false`, `RequiresDisplacement = false` → allows neutral Duck/Limbo); `CenterBlock` blocks; **not parryable** | [RegentStrike.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Boss/RegentStrike.cs#L10-L111), [ColossusBossController.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Boss/ColossusBossController.cs#L730-L875), [DefaultColossusBossConfig.asset](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Characters/Boss/DefaultColossusBossConfig.asset) |
| `BOSS_COLOSSUS_RETURN_SWEEP` | **Ashen Regent — Return Sweep** | `SRC-BOSS` (Colossus Boss) | `DEL-MELEE-SWEEP` | `DMG-TELEMETRY-ONLY` (0 HP; camera impulse + hit log) | Swept palm sphere `r = 0.36 m` (up to 14 substeps) at `y = 1.66 m`, reach `2.65 m`; threat cone `±56°` | Left-arm horizontal arc from `-76° → +76°` (L→R mirrored across player's head/chest) | Single-hit or Hit 1/2 in `Mixed` chains; locks facing before swing | Same as `HighSweep`: `windup = 0.44 s` (chain `0.35 s`), `swing = 0.17 s`, `recovery = 0.58 s` (`0.20 s` chaining), `dodgeLead = 0.22 s` | `IDodgeableThreat` (`PreferMirrorDodge = true`, `RequiresDisplacement = false` → neutral Duck/Limbo or mirrored evade); `CenterBlock` blocks; **not parryable** | [RegentStrike.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Boss/RegentStrike.cs#L10-L111), [ColossusBossController.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Boss/ColossusBossController.cs#L730-L875) |
| `BOSS_COLOSSUS_DIAGONAL_RAKE` | **Ashen Regent — Diagonal Rake** | `SRC-BOSS` (Colossus Boss) | `DEL-MELEE-DIAG` | `DMG-TELEMETRY-ONLY` (0 HP; camera impulse + hit log) | Swept palm sphere `r = 0.36 m` descending across `y = 2.01 m → 0.63 m` (`Height = 1.32 m ± 0.69 m`), reach `2.65 m`, cone `±56°` | Right-arm high-to-low diagonal slash (`+76° → -76°` while plunging vertically) | Single-hit or Hit 1/2 in `Mixed` chains; locks facing before swing | `windup = 0.53 s` (chain `0.35 s`), `swing = 0.20 s`, `active = [0.546, 0.714 s]`, `impact = 0.630 s`, `recovery = 0.58 s` (`0.20 s` chaining), `dodgeLead = 0.22 s` | `IDodgeableThreat` (`PreferMirrorDodge = false`, `RequiresDisplacement = true` → blocks neutral Duck/Limbo, forces directional evade or block); `CenterBlock` blocks; **not parryable** | [RegentStrike.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Boss/RegentStrike.cs#L10-L111), [ColossusBossController.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Boss/ColossusBossController.cs#L730-L875) |
| `BOSS_COLOSSUS_OVERHEAD_SLAM` | **Ashen Regent — Overhead Slam** | `SRC-BOSS` (Colossus Boss) | `DEL-MELEE-SLAM` | `DMG-TELEMETRY-ONLY` (0 HP; heavier camera impulse + hit log) | Two-hand midpoint sphere `r = 0.558 m` (`0.36 × 1.55`) plunging to `y = 0.52 m` at `forward = 2.65 m`; `Threatens` box `\|x\| ≤ 1.238 m`, `\|z - 2.65\| ≤ 1.078 m` | Vertical two-handed overhead smash straight down from `~2.87–3.06 m` to `0.52 m` | Solo heavy strike only (`!heavy` prevents 2nd hit chain); locks facing before swing | `windup = 0.78 s` (follow-up `0.359 s`), `swing = 0.24 s`, `active = [0.953, 1.020 s]` (`0.72..1.0` of swing), `impact = 1.001 s`, `recovery = 0.88 s`, `dodgeLead = 0.22 s` | `IDodgeableThreat` (`PreferMirrorDodge = false`, `RequiresDisplacement = true` → forces directional dodge); `CenterBlock` blocks; **not parryable** | [RegentStrike.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Boss/RegentStrike.cs#L10-L111), [ColossusBossController.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Boss/ColossusBossController.cs#L730-L875) |
| `BOSS_COLOSSUS_RIFT_STOMP` | **Ashen Regent — Rift Stomp** | `SRC-BOSS` (Colossus Boss) | `DEL-AOE-ERUPTION` | `DMG-TELEMETRY-ONLY` (0 HP; camera impulse + hit log) | **Actual hitbox:** Fixed stationary vertical cylinder `r = 1.15 m`, height rising via cubic `SpikeRise(t)` over `0.09 s` up to `2.15 m` (`y ≥ -0.45 m`), clamped within `range + 1.15 m`. *(Visual is widening triangular `SeismicWaveVfx` wedge!)* | Upward ground eruption from fixed world-space `riftCentre` planted at stomp impact (does not follow player after stomp) | Solo heavy delayed AoE; boss stomps left foot, waits `eruptionDelay = 0.40 s`, then spikes erupt | `windup = 0.64 s`, `swing = 0.15 s`, `stomp = 0.79 s`, `eruptionDelay = 0.40 s`, `active = [1.19, 1.31 s]`, `recovery = 0.88 s`, `dodgeLead = 0.22 s` | `IDodgeableThreat` (`PreferMirrorDodge = false`, `RequiresDisplacement = true`, `ThreatWorldPos = riftCentre`); `CenterBlock` blocks; **not parryable**; vertically jumpable if `offset.y > 2.15 * SpikeRise` | [RegentStrike.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Boss/RegentStrike.cs#L10-L111), [ColossusBossController.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Boss/ColossusBossController.cs#L785-L855), [RegentRiftVisual.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Boss/RegentRiftVisual.cs) |
| `NPC_HUMANOID_ANIME_INWARD_SLASH` | **Combat Dummy — Anime Inward Slash** | `SRC-NPC` (`CombatDummy_XBot`) | `DEL-MELEE-SWEEP` | `DMG-RAW-NUMERIC` (`22` raw; `0.90` impulse; `0.036 s` hitstop) + `DMG-IMPULSE-STAGGER` *(0 player HP lost today since Niko lacks `CombatTargetEntity`)* | Subdivided swept blade segment (`BladeBase`→`BladeTip`, `r = 0.105 m`) tested against target 15-OBB `CharacterHitboxes` (fallback: Unity colliders; `allowDevProximityFallback = false`) | Wide right-to-left inward horizontal sword sweep (`Npc_1H_AnimeInwardSlash.fbx`, 78f) with `1.40 m` lunge | Single-hit melee; tracks target at `240°/s` up to `72%` of windup (`0.403 s`), then commits straight; can be staggered/guard-broken on deflection | `anticipation = 0.56 s`, `active = 0.14 s` (`norm [0.43..0.54]`), `recovery = 0.60 s`, `total = 1.30 s`; `dodgeLead = 0.21 norm` (`~0.273 s` before active) | **Full stack:** `IDodgeableThreat` (`PreferMirrorDodge = true`, `RequiresDisplacement = false`!), `ICombatDeflectableAttacker` (`Deflectable` → Sekiro Parry / Imperfect Guard), `CenterBlock`, `IsEvadeInvulnerable` | [HumanoidNpcCombatExecutor.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/NPC/HumanoidNpcCombatExecutor.cs), [HumanoidNpcBrain.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/NPC/HumanoidNpcBrain.cs#L454-L485), [DefaultSparringDummyConfig.asset](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Settings/NPC/DefaultSparringDummyConfig.asset) |
| `PLAYER_SWORD_SLASH_R2L` | **Player Sword — Slash Right-to-Left (Hit 1)** | `SRC-PLAYER-ARMED` (`RunedCleaverSword`) | `DEL-MELEE-DIAG` | `DMG-RAW-NUMERIC` (`25` raw) + `DMG-IMPULSE-STAGGER` (`0.92` impulse, `0.042 s` hitstop) | Subdivided swept blade segment (`BladeBase`→`BladeTip`, `r = 0.095 m`) via `SweptBladeCollisionUtility` + `CombatHitResolver.TryResolveColliderHit` | Mirrored diagonal descending slash (`DiagonalDescending`, right-to-left) | Combo starter (Hit 1 of 3); steps toward lock target; per-swing target deduplication | `dur = 0.56 s`, `active = [0.24..0.52]` (`0.134–0.291 s`), `comboOpen = 0.44` | Enemy-facing (player attack; not registered in `DodgeThreatRegistry`; respects target `IsDodging` / `IsBlocking` / `IsInvulnerable` in `CombatHitResolver`) | [CharacterWeaponCombatController.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Combat/CharacterWeaponCombatController.cs), [WeaponDef_RunedCleaver.asset](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Settings/Combat/WeaponDef_RunedCleaver.asset) |
| `PLAYER_SWORD_SLASH_RISING` | **Player Sword — Rising Backhand (Hit 2)** | `SRC-PLAYER-ARMED` (`RunedCleaverSword`) | `DEL-MELEE-DIAG` | `DMG-RAW-NUMERIC` (`25` raw) + `DMG-IMPULSE-STAGGER` (`0.92` impulse, `0.042 s` hitstop) | Subdivided swept blade segment (`r = 0.095 m`) via `SweptBladeCollisionUtility` + `CombatHitResolver` | Diagonal ascending backhand slash (`DiagonalAscending`, lower-left to upper-right) | Combo link (Hit 2 of 3); per-swing dedup | `dur = 0.54 s`, `active = [0.22..0.52]` (`0.119–0.281 s`), `comboOpen = 0.44` | Enemy-facing (respects `CombatHitResolver` evasion/block flags) | [CharacterWeaponCombatController.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Combat/CharacterWeaponCombatController.cs) |
| `PLAYER_SWORD_OVERHEAD_FINISHER` | **Player Sword — Heavy Overhead Finisher (Hit 3)** | `SRC-PLAYER-ARMED` (`RunedCleaverSword`) | `DEL-MELEE-SLAM` | `DMG-RAW-NUMERIC` (`45` raw) + `DMG-IMPULSE-STAGGER` (`1.40` impulse, `0.064 s` hitstop, `forceHeavyStagger = true`) | Subdivided swept blade segment (`r = 0.095 m`) via `SweptBladeCollisionUtility` + `CombatHitResolver` | Vertical downward overhead cleave (`Vertical`) | Heavy combo finisher (Hit 3 of 3); forces heavy stagger override on hit | `dur = 0.78 s`, `active = [0.34..0.58]` (`0.265–0.452 s`) | Enemy-facing (respects `CombatHitResolver` evasion/block flags) | [CharacterWeaponCombatController.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Combat/CharacterWeaponCombatController.cs) |
| `PLAYER_SWORD_DEFLECT_COUNTER` | **Player Sword — Deflect Counter Slash** | `SRC-PLAYER-ARMED` (`RunedCleaverSword`) | `DEL-MELEE-SWEEP` | `DMG-RAW-NUMERIC` (`55` raw, `isCrit = true`) + `DMG-IMPULSE-STAGGER` (`1.40` impulse, `0.064 s` hitstop, `forceHeavyStagger = true`) | Subdivided swept blade segment (`r = 0.095 m`) via `SweptBladeCollisionUtility` + `CombatHitResolver` | Horizontal riposte slash (`Horizontal`) | Triggered by `LMB` inside Perfect Deflect counter window (`0.65 s` in `DefaultParryConfig.asset`); guaranteed crit + heavy stagger | `dur = 0.52 s`, `active = [0.18..0.48]` (`0.094–0.250 s`) | Enemy-facing (respects `CombatHitResolver` evasion/block flags) | [CharacterWeaponCombatController.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Combat/CharacterWeaponCombatController.cs), [DefaultParryConfig.asset](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Settings/Combat/DefaultParryConfig.asset) |
| `PLAYER_UNARMED_DEKU_SMASH_PUNCH` | **Nuke Punch (`DekuSmashPunch`)** | `SRC-PLAYER-UNARMED` (`J` plain / `LMB` in `testLmbAnimeImpactPunch` mode) | `DEL-MELEE-METEOR` | `DMG-IMPULSE-STAGGER` (**bypasses `CombatHitResolver` & HP**; `ForceHeavyStaggerOverride = true`, `Impulse = 0.65..1.52`, `Hitstop = 0.072 s`, Boss `8.2 m` knockback + Screen Impact) | Single-frame `Physics.OverlapCapsuleNonAlloc` along fist path (`r = 0.60 m`, `forwardReach = 0.50 m`, `downwardSweep = 0.68 m`) at frame 48 via `CombatImpactTargetResolver` | Crouch → ballistic leap (`vy = 8.4`, calibrated to lock target) → downward diagonal right-fist smash | Single confirmed-hit meteor strike; never triggers impact VFX on whiff; Niko drops straight down into `HardLand` after hit | 84f (`1.3833 s`): crouch f11, takeoff f18, apex f40, **contact f48 (`0.80 s`)**, follow-through f56, land f74 | Enemy-facing; not registered in `DodgeThreatRegistry`; does not check target `IsDodging` or `CombatTargetEntity` | [CharacterAttackController.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Combat/CharacterAttackController.cs#L2280-L2380), [CombatImpactTargetResolver.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/VFX/CombatImpactTargetResolver.cs) |
| `PLAYER_AERIAL_PERFECT_COUNTER_THROW` | **Aerial Perfect Counterattack (`PerfectCounterThrow` / `Slip`)** | `SRC-PLAYER-COUNTER` (`WASD + LMB` while airborne near catchable projectile) | `DEL-PROJ-RETURN` | `DMG-COUNTER-STUN` (0 HP; calls `NotifyCounterProjectileHit` → shooter stagger/recoil) | **Locked return:** proximity `max(1.35 m, hitRadius × 2.15)` with `180°/s` homing; **Free-cursor return:** `SphereCast` `r = max(0.18 m, hitRadius × 0.55)` | Stage 0 lateral flank intercept → Stage 1 `540°` `42°→26°` diagonal spin → Stage 2 tangential whip-throw at `≥46–48 m/s` (or uncontrolled `PerfectCounterSlip` on missed timing) | Multi-stage timed counter; requires airborne state + `ICounterableProjectileThreat`; grants full evasion during catch/spin | Stage 0 `[0.06..0.32 s]`, Stage 1 spin `~0.68 s` with timed `LMB` release window, Stage 2 clip 60f (`0.983 s`, catch f8, release f36, cancel f50) | Player offensive counter triggered *from* incoming projectile evasion; grants counter invulnerability during sequence | [ProjectileCounterController.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Combat/ProjectileCounterController.cs), [TestCubeMissile.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/DevGym/TestCubeMissile.cs) |

### 3B. Partially Implemented / Experimental Attacks (5)

| Attack ID | Attack Name | Source | Delivery Category | Damage Category | Attack Geometry | Direction / Trajectory | Behavior | Timing | Existing Evasion Support | Implementation References |
|---|---|---|---|---|---|---|---|---|---|---|
| `PLAYER_UNARMED_LOW_KICK` | **Unarmed Low Kick (Combo 1)** | `SRC-PLAYER-UNARMED` (`LMB` when `testLmbAnimeImpactPunch = false`) | `DEL-MELEE-KICK` | `DMG-NONE-UNWIRED` (fires `OnAttackImpact` + `38 ms` hitstop + VFX only; **no hitbox/damage query**) | Contact point offset `(-0.09, 0.75, 1.10) m` local (visual/event only; no collider query) | Grounded forward right-leg low kick with slight root advance | Combo Hit 1 of 3; aims toward lock target or input | `contactTime = 0.2667 s`, `chainTime = 0.5333 s`, `hitstop = 0.038 s` | N/A (unwired player attack) | [CharacterAttackController.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Combat/CharacterAttackController.cs), [NikoAnimationLibrary.asset](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Characters/Niko/NikoAnimationLibrary.asset) |
| `PLAYER_UNARMED_HIGH_KICK` | **Unarmed High Kick (Combo 2)** | `SRC-PLAYER-UNARMED` (`LMB` chain) | `DEL-MELEE-KICK` | `DMG-NONE-UNWIRED` (`OnAttackImpact` + `48 ms` hitstop + VFX only) | Contact point offset `(-0.16, 1.72, 1.01) m` local (event only) | Grounded forward right-leg high head-height kick | Combo Hit 2 of 3 | `contactTime = 0.2667 s`, `chainTime = 0.6000 s`, `hitstop = 0.048 s` | N/A (unwired player attack) | [CharacterAttackController.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Combat/CharacterAttackController.cs), [NikoAnimationLibrary.asset](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Characters/Niko/NikoAnimationLibrary.asset) |
| `PLAYER_UNARMED_COMBO_TORNADO_KICK` | **Combo Tornado Kick (Combo 3)** | `SRC-PLAYER-UNARMED` (`LMB` finisher) | `DEL-MELEE-KICK` | `DMG-NONE-UNWIRED` (`OnAttackImpact` + `68 ms` hitstop + VFX only) | Contact point offset `(-0.34, 2.14, 0.85) m` local (event only) | Leaping (`vy = 6.8`) spinning mid-air tornado kick into grounded tripod catch | Combo Hit 3 of 3; airborne arc with hang-time near contact | 82f (`1.35 s`): pivot f6, takeoff f18, contact f29, follow-through f37, land f47, `hitstop = 0.068 s` | N/A (unwired player attack) | [CharacterAttackController.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Combat/CharacterAttackController.cs), [NikoAnimationLibrary.asset](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Characters/Niko/NikoAnimationLibrary.asset) |
| `PLAYER_UNARMED_GROUNDED_TORNADO_KICK` | **Grounded Tornado Kick / Alt** | `SRC-PLAYER-UNARMED` (`U` during Evolved Sprint on ground) | `DEL-MELEE-KICK` | `DMG-NONE-UNWIRED` (`OnAttackImpact` + `45 ms` hitstop + VFX only) | Contact offset `(-0.22/-0.29, 2.12/2.05, 0.91/0.85) m` local (event only) | High-launch (`vy = 8.4`) forward spinning tornado kick chaining into `FlipKickRecovery` roll | Sprint-evolved grounded launcher/strike; alternates main & Alt clip | 68f (`1.12 s`): pivot f10, takeoff f28, contact f40, follow-through f48, land f60, `hitstop = 0.045 s` | N/A (unwired player attack) | [CharacterAttackController.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Combat/CharacterAttackController.cs) |
| `PLAYER_UNARMED_RUNNING_FLIP_KICK` | **Running Flip Kick / Alt** | `SRC-PLAYER-UNARMED` (`U` during Evolved Sprint mid-air) | `DEL-MELEE-KICK` | `DMG-NONE-UNWIRED` (`OnAttackImpact` + `45 ms` hitstop + VFX only) | Contact offset `(-0.22/-0.29, 2.12/2.05, 0.91/0.85) m` local (event only) | Forward aerial front-flip kick (max once per airtime, `AttackAirUsed`) | Mid-air sprint strike; hands off to `FallRun` if still airborne | 45f (`0.73 s`): takeoff f4, apex f11, contact f18, follow-through f27, land f39, `hitstop = 0.045 s` | N/A (unwired player attack) | [CharacterAttackController.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Combat/CharacterAttackController.cs) |

### 3C. Test-Only / Dev Prototype Enemy Attacks (2)

| Attack ID | Attack Name | Source | Delivery Category | Damage Category | Attack Geometry | Direction / Trajectory | Behavior | Timing | Existing Evasion Support | Implementation References |
|---|---|---|---|---|---|---|---|---|---|---|
| `DEVGYM_MISSILE_DRONE_MONOLITH` | **Test Missile Drone — Giant Cube Monolith** | `SRC-DEVGYM-PROTO` (`F8` toggle in `MovementGym.unity`) | `DEL-PROJ-LINEAR` *(dormant `gravity` / `homing` fields = `0`)* | `DMG-TELEMETRY-ONLY` (0 HP; camera shake `0.20`, dip `0.08`, telemetry counter) | Massive `2.15 m` cube (`SurfaceRadius = 1.075 m`); swept sphere `hitRadius = 1.05 m` vs player 15-OBB `CharacterHitboxes` (fallback cylinder `r = 0.42, h = 2.05`); `nearMissRadius = 2.65 m` | Straight high-speed linear flight (`38 m/s`) aimed at player torso; tracks up to `80%` of windup then locks final `20%` (`0.124 s`) | Single-shot periodic fire (`burstCount = 1`); **not blockable** (`CanHitPlayerPredicate` ignores `state.Blocking`) | `fireInterval = 1.90 s`, `windup = 0.62 s`, `maxLifetime = 4.5 s`, `dodgeLead = 0.34 s`, `corridor = 2.65 m` | `IDodgeableThreat` (**BUG/GAP:** `RequiresDisplacement = false` by default struct value despite `2.15 m` cube!) + `ICounterableProjectileThreat` (catchable & throwable back); **not parryable**, **not blockable** | [TestMissileDrone.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/DevGym/TestMissileDrone.cs), [TestCubeMissile.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/DevGym/TestCubeMissile.cs), [TestMissileDrone.prefab](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Prefabs/DevGym/TestMissileDrone.prefab) |
| `DEVGYM_GUNNER_ROBOT_BULLET_VOLLEY` | **Test Gunner Robot — Rapid Cube Bullet Stream** | `SRC-DEVGYM-PROTO` (`F9` toggle in `MovementGym.unity`) | `DEL-PROJ-LINEAR` (Continuous Stream) | `DMG-TELEMETRY-ONLY` (0 HP; camera shake/dip + telemetry counter) | `0.65 m` cube (`SurfaceRadius = 0.325 m`); swept sphere `hitRadius = 0.42 m` vs 15-OBB `CharacterHitboxes`; `nearMissRadius = 1.65 m` | Straight linear projectile (`42 m/s`) with `aimLeadFactor = 0.12` target velocity prediction | Continuous rapid-fire cadence (`continuousFire = true`, `burstSpacing = 0.48 s`) after `0.45 s` initial charge | `chargeDuration = 0.45 s`, `burstSpacing = 0.48 s`, `maxLifetime = 3.5 s`, `perfectDodgeLead = 0.26 s` (`corridor = 2.25 m`), `counterLead = 0.34 s` (`corridor = 2.65 m`) | `IDodgeableThreat` (`RequiresDisplacement = false` default) + `ICounterableProjectileThreat` + `CenterBlock` blocks (`0.025` impulse); **not parryable** | [TestGunnerRobot.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/DevGym/TestGunnerRobot.cs), [TestCubeMissile.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/DevGym/TestCubeMissile.cs), [TestGunnerRobot.prefab](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Prefabs/DevGym/TestGunnerRobot.prefab) |

### 3D. Deprecated, Removed, or Schema-Only Attacks (4)

| Attack ID | Attack Name | Source | Delivery Category | Damage Category | Attack Geometry | Direction / Trajectory | Behavior | Timing | Existing Evasion Support | Implementation References |
|---|---|---|---|---|---|---|---|---|---|---|
| `NPC_LEGACY_2H_OVERHEAD_BREAKER` | **Removed: Two-Handed Overhead Breaker** | `SRC-NPC` (Deprecated) | `DEL-MELEE-SLAM` (`OverheadCleave`) | `DMG-RAW-NUMERIC` (HeavyDeflectable `35` schema) | Removed (`Unknown` — clip deleted) | Vertical overhead cleave (historical) | Purged from `DefaultSparringDummyConfig.asset` pending anime re-authoring | `Unknown` (asset removed) | Legacy `CombatDummySetupTool` migration guard only | [CombatDummySetupTool.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Editor/CombatDummySetupTool.cs#L536-L543), [HumanoidNpcCombatConfig.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/NPC/HumanoidNpcCombatConfig.cs) |
| `NPC_LEGACY_WHIRLWIND_CLEAVE` | **Removed: Special Whirlwind Cleave** | `SRC-NPC` (Deprecated) | `DEL-MELEE-SPIN` (`ChargedSpinCleave`) | `DMG-RAW-NUMERIC` (Heavy/Perilous schema) | Removed (`Unknown` — clip deleted) | 360° charged spin cleave (historical) | Purged from `DefaultSparringDummyConfig.asset` | `Unknown` (asset removed) | Legacy migration guard only | [CombatDummySetupTool.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Editor/CombatDummySetupTool.cs#L536-L543), [HumanoidNpcCombatConfig.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/NPC/HumanoidNpcCombatConfig.cs) |
| `NPC_LEGACY_DW_TWIN_CROSS_FLURRY` | **Removed: Dual-Wield Twin Cross Flurry** | `SRC-NPC` (Deprecated) | `DEL-MELEE-SWEEP` (`HorizontalSlash`, `DualWield`) | `DMG-RAW-NUMERIC` (schema) | Removed (`Unknown` — clip deleted) | Dual-blade cross slash (historical) | Purged from `DefaultSparringDummyConfig.asset` | `Unknown` (asset removed) | Legacy migration guard only | [CombatDummySetupTool.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Editor/CombatDummySetupTool.cs#L536-L543) |
| `NPC_SCHEMA_LUNGING_THRUST` | **Uninstantiated: Lunging Thrust** | `SRC-NPC` (Schema-only) | `DEL-MELEE-THRUST` (`LungingThrust`) | `Unknown` (never configured) | `Unknown` (no clip or asset) | Forward piercing thrust (enum intent only) | Enum value declared in `NpcAttackArchetype` with zero active definitions | `Unknown` | None (not instantiated) | [HumanoidNpcCombatConfig.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/NPC/HumanoidNpcCombatConfig.cs) |

---

## 4. Audit of Existing Dodge, Roll & Animation Systems

### 4.1 Complete Inventory of Dodge, Roll, Counter & Defensive Clips in `NikoAnimationLibrary.asset`

All 95 clip slots in [NikoAnimationLibrary.asset](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Characters/Niko/NikoAnimationLibrary.asset) are populated (zero null clips). Of those, **27 clips (17 distinct motion families + mirrors)** relate to dodging, rolling, blocking, countering, or acrobatic stunts:

| Clip Family (`CharacterClipId`) | Mirror? | Frames (60 fps) / Cancel | Active Runtime Role | I-Frame Window | Triggered By Today |
|---|---|---|---|---|---|
| `DodgeDuck` / `DodgeDuckMirror` | Yes | 78f (`1.30 s`) / cancel f10 | **Active — Neutral Perfect Dodge** (lean-front duck) | `norm ≤ min(0.72, 0.50/dur)` (~`0.50 s`) | Neutral `Shift` inside threat window when `!threat.RequiresDisplacement` (random 1/3 pool, alternates on chain) |
| `DodgeDuckAlt` / `DodgeDuckAltMirror` | Yes | 78f (`1.30 s`) / cancel f10 | **Active — Neutral Perfect Dodge** (one-hand-down duck) | `~0.50 s` | Same neutral pool as `DodgeDuck` |
| `DodgeLimbo` / `DodgeLimboMirror` | Yes | 78f (`1.30 s`) / cancel f10 | **Active — Neutral Perfect Dodge** (Matrix lean-back limbo) | `~0.50 s` | Same neutral pool as `DodgeDuck` |
| `DodgeStepFwdDiag` / `Mirror` | Yes | 39f (`0.65 s`) / cancel f20 | **Active — Standing Corkscrew Evade** (`DirectionalStep`) | `~0.50 s` when Perfect (`0` if non-perfect) | First directional Perfect Dodge (activates Dodge Drive), or always on Diagonal-Forward (`W+A` / `W+D`) Perfect Dodge |
| `DodgeSkid` / `DodgeSkidMirror` | Yes | 78f (`1.30 s`) / cancel f10 | **Active — Lean-Forward Low Skid** (`PerfectSkid`) | `~0.50 s` | Backward (`S`/`S+A`/`S+D`) Perfect Dodge, or 50/50 lateral (`A`/`D`) while Dodge Drive active |
| `DodgeSkidAlt` / `DodgeSkidAltMirror` | Yes | 78f (`1.30 s`) / cancel f10 | **Active — Opposite-Facing Skid** (`PerfectSkid` Alt) | `~0.50 s` | 50/50 lateral (`A`/`D`) Perfect Dodge while Dodge Drive active |
| `DodgeSkidFwd` / `DodgeSkidFwdMirror` | Yes | 78f (`1.30 s`) / cancel f10 | **Active — Lean-Back Forward Heel Skid** (`PerfectSkid` Fwd) | `~0.50 s` | Pure Forward (`W`) Perfect Dodge |
| `DodgeMacaco` / `DodgeMacacoMirror` | Yes | 55f (`0.92 s`) / cancel f30 | **Active — Handstand Dive / Spring Vault** (`PerfectMacaco`) | `0` when triggered as regular Dodge Drive mobility; `[0..0.68]` when chained via `MoveRollController` (`FlipToHandstandDive` or follow-up dive) | Directional `Shift` outside threat window while Dodge Drive active (live WASD steer f19–34), OR mid-flip `Shift` branch |
| `Roll` | No | `~1.17 s` (scaled `1.08`–`1.45×`) | **Active — Standard Combat / Free-Roam Roll** (`DodgeRoll` / `MoveRollController`) | Free-roam `0`; Lock-on `[0.08..0.68]`; Perfect-Dodge-to-Roll carries remaining `0.50 s` i-frames | Tap `Shift` outside threat window (replaces Backstep), Lock-on `WASD+Space`, `R` while running, WASD cancel out of neutral Perfect Dodge |
| `LockPerfectJump` | No | 51f (`0.85 s`) / cancel f37 | **Active — Neutral Perfect Jump Dodge** | `norm ≤ 0.68` | Neutral `Space` inside threat window while Dodge Drive unlocked |
| `LockDiveTwistFlip` | No | 53f (`0.88 s`) / cancel f39 | **Active — Front Twist Flip** | `norm ≤ 0.68` | `WASD+Space` inside threat window while Dodge Drive unlocked, or mid-dive branch (`[0.28..0.48]`) |
| `LockAirCorkscrewStart` / `Loop` / `Land` | No | 13f / 12f loop / 34f land (cancel f23) | **Active — High-Launch Aerial Corkscrew Drill** | `norm ≤ 0.74` + full airborne loop | Mid-flip `Space` inside fresh threat window (`CanChainAirCorkscrew`) |
| `LockAirEvade` | No | 46f (`0.77 s`) / cancel f34 | **Active — Mid-Air B-Twist Aerial Evade** | `norm ≤ 0.84` | Mid-corkscrew `Space` or `Shift` inside fresh threat window (`CanChainAirEvade`) |
| `PerfectCounterThrow` / `Mirror` (+ `Slip` / `Mirror`) | Yes | 59f (catch f8, rel f36, cancel f50) / Slip 39f | **Active — Aerial Projectile Catch & Counterthrow** | Counter invulnerable through catch/spin | Airborne `WASD+LMB` near `ICounterableProjectileThreat` |
| `BlockCenter` | No | 35f (`0.58 s`) / cancel f20 | **Active — Neutral Center Block** | `0` (sets `DodgeBlockActive` for `norm ≤ 0.72`) | Neutral `Shift` in Lock-On outside threat window, OR when `threat.RequiresDisplacement == true` and player presses neutral `Shift` |
| `DodgeStep` / `DodgeStepMirror` | Yes | 78f (`1.30 s`) / cancel f10 | **UNUSED / LEGACY** (imported, zero runtime callers) | N/A | Superseded by `DodgeStepFwdDiag` & `DodgeSkid` — **ready to reuse as lateral sidestep** |
| `DodgeStepBack` / `DodgeStepBackMirror` | Yes | 80f (`1.33 s`) / cancel f10 | **UNUSED / LEGACY** (imported, zero runtime callers) | N/A | Superseded by `Roll` — **ready to reuse as quick backstep evade** |
| `DodgeStepFwd` / `DodgeStepFwdMirror` | Yes | 35f (`0.58 s`) / cancel f24 | **UNUSED / LEGACY** (imported, zero runtime callers) | N/A | Superseded by `DodgeStepFwdDiag` — **ready to reuse as forward dash-through** |
| `LockDiveRoll` | No | 63f (`1.05 s`) / cancel f50 | **UNUSED / LEGACY** (imported, zero runtime callers) | N/A | Superseded by `DodgeMacaco` — **ready to reuse as low forward dive roll** |
| `Backflip360` | No | `1.83 s` | **TEST STUNT ONLY** (`Key.B`) | `0` | Standalone stunt preview; not wired to dodge/threat system |

### 4.2 How Current Dodge Selection Actually Works (and Why It Is Attack-Blind)

Today, threat-to-dodge communication passes through a **5-field struct** in [IDodgeableThreat.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Locomotion/IDodgeableThreat.cs):

```csharp
public struct DodgeThreatInfo
{
    public int AttackId;
    public Vector3 ThreatWorldPos;
    public bool PreferMirrorDodge;
    public bool RequiresDisplacement;
    public float WindowProgress01;
}
```

In [MoveDodgeController.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Locomotion/MoveDodgeController.cs#L430-L560) and [CharacterLocomotionController.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Locomotion/CharacterLocomotionController.cs#L1060-L1145), dodge selection is driven almost entirely by **player input vector (`WASD` relative to target) + Dodge Drive meter state**, using only **two booleans** from the attack:

1. **`RequiresDisplacement`:** If `false` and input is neutral → random choice from `{DodgeDuck, DodgeDuckAlt, DodgeLimbo}`. If `true` and input is neutral → falls through to `CenterBlock` (or `DodgeRoll` unlocked) instead of ducking.
2. **`PreferMirrorDodge`:** Picks mirrored variant when lateral input is neutral/weak.

**What `MoveDodgeController` / `MoveRollController` CANNOT see today:**
- Whether the incoming attack is a high sweep, low sweep, diagonal slash, overhead smash, delayed ground eruption, massive cube monolith, or rapid bullet stream.
- The threat's actual elevation (`y` height band) or vertical sweep plane (e.g., cannot distinguish a `0.75 m` low sweep that invites a `LockPerfectJump` from a `1.66 m` high sweep that invites `DodgeDuck` / `DodgeLimbo`).
- The incoming trajectory vector / velocity (e.g., whether a projectile is grazing left vs dead-center, or which way a diagonal slash is cutting).
- Hitbox footprint / radius (e.g., `RiftStomp` `1.15 m` cylinder vs `OverheadSlam` `0.56 m` midpoint vs `Monolith` `2.15 m` cube).
- Whether the attack is part of a 2-hit chain, a rapid stream, or a heavy single-hit finisher.
- Whether the attack is parryable/blockable/unblockable.

---

## 5. Future Attack-to-Dodge Compatibility Matrix

This matrix maps **incoming threat properties** (never enemy names) to **evasion animation families** grounded strictly in Niko's existing clip library (including unused clips that could be reactivated without new animation authoring).

| Incoming Threat Profile (Properties) | Active Project Examples | Neutral-Input Best Fit | Directional-Input Best Fit | Aerial / Jump-Input Best Fit | Incompatible / Avoid |
|---|---|---|---|---|---|
| **High Horizontal Sweep** (`HighHead`, `HorizontalR2L/L2R`, `InPlaceDuckable`) | `HighSweep`, `ReturnSweep`, `AnimeInwardSlash` *(if tuned high)* | **Duck / DuckAlt / Limbo** (mirror matched to sweep handedness) | **Corkscrew Evade** (`DodgeStepFwdDiag`) or **Low Skid** (`DodgeSkid` / `Fwd` / `Alt`) cutting under/against arc | **Twist Flip** (`LockDiveTwistFlip`) *away* from arc, or **Perfect Jump** only if high enough to clear | Unmirrored lean *into* swing origin |
| **Low Ground / Shin Sweep** (`LowGround`, `Horizontal`, `RequiresJumpOrBackstep`) | *(Future low boss/NPC sweeps; mirrors `LowKick` height `0.75 m`)* | **Perfect Jump** (`LockPerfectJump`) or revived **`DodgeStepBack`** | **Front Twist Flip** (`LockDiveTwistFlip`) over blade, or backward **`DodgeSkid`** / **`DodgeStepBack`** | **Perfect Jump** / **Air Corkscrew** | **Duck / Limbo / Low Skid forward** (visually ducks *into* ankle strike) |
| **Diagonal High-to-Low Slash** (`MidTorso`→`LowGround`, `DiagonalHighToLow`, `RequiresLateralDisplacement`) | `DiagonalRake`, *(enemy mirror of `SlashRightToLeft`)* | **Block / Parry** if neutral (never Duck/Limbo); or auto-sidestep via revived **`DodgeStep`** if configured | **Corkscrew Evade** (`DodgeStepFwdDiag`) toward the *open* diagonal flank, or **Skid** away from downward edge | **Twist Flip** diagonally opposite blade vector | **Stationary Duck / Limbo** (head/torso intersected by descending path) |
| **Vertical Overhead Smash / Cleave** (`FullVerticalColumn` narrow width, `VerticalDownward`, `RequiresLateralDisplacement`) | `OverheadSlam`, *(future `2H Overhead Breaker`)* | **No stationary duck** — block/parry or fallback lateral **`DodgeStep`** | **Lateral Skid** (`DodgeSkid` / `Alt`), **Corkscrew Evade**, or **Handstand Dive** (`DodgeMacaco`) perpendicular to smash plane | **Lateral Twist Flip** perpendicular to plane | **Pure backward dodge** (often stays inside reach box), **Stationary Duck / Limbo** |
| **Delayed Ground Eruption / Shockwave** (`GroundUpward`, `FixedWorldGroundZone`, `RequiresZoneExitOrJump`) | `RiftStomp` (`r = 1.15 m`, `h = 2.15 m`) | **Perfect Jump** (`LockPerfectJump`) *only if clearing peak height*, otherwise exit required | **Handstand Dive** (`DodgeMacaco`), **Low Dive Roll** (revived `LockDiveRoll`), **Combat Roll**, or **Skid** radially *out* of `riftCentre` | **Front Twist Flip** / **Air Corkscrew** launching out of footprint | **Stationary Duck / Limbo** (erupts from directly beneath feet!) |
| **Massive Direct Linear Projectile** (`FullVerticalColumn`, `LinearIncoming`, wide radius `≥ 0.8 m`, `CounterCatchableAirborne`) | `TestMissileDrone` Monolith (`2.15 m` cube) | **Must NOT Duck** (fix `RequiresDisplacement = true`); fallback **Lateral Step** (`DodgeStep`) / **Roll** | **Lateral Corkscrew** / **Lateral Skid** perpendicular to velocity vector, or **Handstand Dive** | **Aerial Perfect Counterthrow** (`WASD+LMB`), **Air B-Twist Evade** (`LockAirEvade`), **Lateral Twist Flip** | **Stationary Duck / Limbo** (2.15 m cube swallows crouch!), **Pure Backward Skid** (stays in flight line!) |
| **Compact Rapid Linear Bullet Stream** (`MidTorso`/`HighHead`, `LinearIncoming`, radius `< 0.5 m`, `ContinuousStream`) | `TestGunnerRobot` Bullets (`0.65 m` cube, `0.48 s` spacing) | **Limbo / Duck / DuckAlt** (Matrix-style bullet weave) or **`CenterBlock`** | **Forward Lean-Back Skid** (`DodgeSkidFwd`), **Lateral Corkscrew**, or revived **`DodgeStep`** quick weave | **Aerial Perfect Counterthrow**, **Air Corkscrew** → **Air B-Twist Evade** chain | Slow high-commitment rolls (`Roll` / `Backflip360`) that get clipped by bullet #2 (`0.48 s` cadence) |
| **Sweeping / Chain Combo (Hit 1 → Hit 2)** (`TwoHitComboChain`, short inter-hit gap `0.20–0.35 s`) | Boss `Mixed` patterns (`High → Return`, `Return → Rake`) | Fast-cancel (`cancelFrame = f10`, `0.17 s`) **Duck ↔ Limbo ↔ DuckAlt** alternation | Fast-cancel **Skid** (`f10`) or **Corkscrew** (`f20`) into directional follow-up | **Twist Flip → Handstand Dive / Air Corkscrew → Air Evade** chain | Slow recovery clips (`cancelNorm > 0.65`) on Hit 1 that cannot re-evade Hit 2 |
| **Future: Piercing Thrust / Charge Rush** (`NarrowLinearDepth`, `RequiresLateralDisplacement`) | *(Future `LungingThrust`, future Charge)* | Never pure backstep; lateral **`DodgeStep`** | **Lateral Skid / Corkscrew** perpendicular to thrust axis, or **`DodgeStepFwd`** past shoulder | **Lateral Twist Flip** | **Backward Skid / Backstep** (gets chased down by lunge length) |

---

## 6. Recommended Reusable Data-Driven Architecture (Design Proposal)

To support contextual dodge selection cleanly **without** duplicating `IDodgeableThreat`, `CombatParryContract`, or `CombatImpactContract`, extend the existing threat pipeline in four small, additive layers:

```mermaid
flowchart LR
    A["Attack Definition Assets<br/>(BossConfig / NpcAttackDef / WeaponDef / Projectile)"] --> B["AttackClassificationProfile<br/>(Reusable Value Struct / Optional SO)"]
    B --> C["Active Attacker Controller<br/>(Boss / NPC / Drone / Gunner)"]
    C --> D["DodgeThreatInfo<br/>(+ AttackThreatDescriptor Snapshot)"]
    D --> E["DodgeThreatRegistry<br/>(Existing Zero-GC Query)"]
    E --> F["ContextualDodgeSelector<br/>(Pure Stateless Scoring Policy)"]
    G["Player Input &amp; Locomotion State<br/>(WASD, Airborne, DodgeDrive, LastClip)"] --> F
    H["DodgeClipCatalog<br/>(Clip Capabilities &amp; Cancel Windows)"] --> F
    F --> I["MoveDodgeController / MoveRollController<br/>(Executes Selected Clip &amp; Orientation)"]
```

### 6.1 Core Data Types (Shared Across All Attackers)

1. **`AttackClassification` (Static Authoring Metadata — `[Serializable]` struct, embeddable directly in `ColossusBossConfig`, `NpcAttackDefinition`, `WeaponDefinition`, or an optional `AttackProfileAsset` ScriptableObject):**
   - `AttackDeliveryKind Delivery` (`HorizontalSweep`, `DiagonalSweep`, `OverheadSlam`, `MeteorImpact`, `MartialKick`, `LinearProjectile`, `GroundEruption`, `PiercingThrust`, `RadialSpin`, `LobbedExplosive`, `Beam`, `Grab`, `AreaHazard`)
   - `AttackHeightBand HeightBand` (`LowGround`, `MidTorso`, `HighHead`, `FullVertical`, `AirborneDescending`)
   - `AttackSweepPlane SweepPlane` (`None`, `HorizontalR2L`, `HorizontalL2R`, `DiagonalHighToLow`, `DiagonalLowToHigh`, `VerticalDown`, `GroundUpward`, `LinearForward`)
   - `AttackEvasionRules EvasionRules` (flags: `AllowInPlaceDuck`, `AllowJumpOver`, `RequireLateralExit`, `RequireZoneExit`, `PreferCounterCatch`, `ChainFollowUpExpected`)
   - `AttackCadenceKind Cadence` (`SingleBurst`, `SweptWindow`, `DelayedDetonation`, `MultiHitCombo`, `ContinuousStream`, `PersistentZone`)
   - `AttackDefensePermissions Defense` (flags: `Evadable`, `Blockable`, `ParryDeflectable`, `HeavyDeflectable`, `UnblockablePerilous`, `AirCounterable` — unified with `IncomingAttackDeflectability` so combat never contradicts itself!)
   - `AttackDamageProfile Damage` (optional extensible struct: `RawDamage`, `ImpulseStrength`, `ForcesHeavyStagger`, and future `DamageElement` / `PhysicalSubtype` kept orthogonal to evasion).

2. **Non-Destructive Extension of `DodgeThreatInfo` ([IDodgeableThreat.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Locomotion/IDodgeableThreat.cs)):**
   - Keep all 5 existing fields (`AttackId`, `ThreatWorldPos`, `PreferMirrorDodge`, `RequiresDisplacement`, `WindowProgress01`) intact for 100% backward compatibility with existing tests and controllers.
   - Add one compact value sub-struct `AttackThreatSnapshot Threat` carrying live runtime kinematics alongside static classification:
     - `AttackClassification Classification`
     - `Vector3 IncomingDirectionWorld` (normalized travel or swing tangent at player)
     - `Vector3 ThreatVelocityWorld` (projectile velocity or palm/blade tip velocity)
     - `float ThreatElevationWorldY` (actual contact height relative to player soles)
     - `float ThreatRadius` (cylinder/sphere/cube half-extent for clearance checks)
     - `float TimeToImpactSec` (exact remaining seconds to active contact — enables selecting fast-startup clips on late reactions vs stylish longer clips on early reads!)
     - `bool HasFollowUpChain` (lets selector prioritize fast-cancel clips like `f10` Duck/Skid when Hit 2 is coming in `0.20 s`).

3. **Pure, Deterministic `ContextualDodgeSelector` (Stateless Policy Class — 100% EditMode-Testable):**
   - Inputs: `(in DodgeThreatInfo threat, Vector3 playerPos, Vector3 playerInputWorld, Vector3 dodgeFwd, bool isAirborne, bool hasDodgeDrive, DodgeMode lastMode, CharacterClipId lastClip, CharacterAnimationLibrary library)`.
   - Evaluates a small declarative **eligibility + priority scoring** table over `DodgeClipDescriptor` entries (which tag each clip in `NikoAnimationLibrary` with: `SupportedHeightClearance`, `DisplacementKind`, `MinStartupTime`, `CancelNorm`, `SupportsChainFollowUp`, `RequiresDodgeDrive`).
   - Output: `DodgeSelectionResult { Mode, ClipId, UseMirror, TravelDir, FaceYawRad, ReasonTag }` (logged to `DevLog` for instant debugging).
   - **Zero enemy-type checks:** Adding a future Dragon Breath, Archer Arrow, Spear Thrust, or Floor Lava Ring only requires populating `AttackClassification` on the new attack — the dodge selector handles it automatically.

4. **Contract Consolidation Rule:**
   - Do **not** create a second threat registry or duplicate parry/hit interfaces.
   - `IDodgeableThreat` stays the single evasion query surface; `ICombatDeflectableAttacker` stays the parry resolution surface; `CombatHitResolver` stays the authoritative hit/damage gateway — all three read from the **same** `AttackClassification` metadata on the attack definition.

---

## 7. Missing Information, Limitations & Implementation Gaps

The audit uncovered **11 concrete gaps** that directly impact either attack classification accuracy or future contextual dodge selection:

1. **No Player Health / Damage Receiver (`CombatTargetEntity` Missing Everywhere in Scenes):**
   - Neither `Niko.prefab`, `ColossusBoss.prefab`, `CombatDummy_XBot.prefab`, nor any DevGym actor has a `CombatTargetEntity` attached in `MovementGym.unity` or `Island.unity`.
   - Player damage from Boss, Drone, and Gunner is currently telemetry/shake only; NPC hits only resolve via `CombatHitResolver`'s `allowLegacyTargetWithoutContracts = true` fallback without reducing player HP.
2. **Player Unarmed Kicks Have Zero Hit Detection:**
   - `LowKick`, `HighKick`, `ComboTornadoKick`, `GroundedTornadoKick(Alt)`, and `RunningFlipKick(Alt)` in [CharacterAttackController.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Combat/CharacterAttackController.cs) fire `OnAttackImpact` and VFX/hitstop, but **never query targets, colliders, `CharacterHitboxes`, or `CombatHitResolver`**.
3. **`DekuSmashPunch` Bypasses `CombatHitResolver`:**
   - Uses `CombatImpactTargetResolver.TryResolveStrikeTarget` and calls `ICombatImpactReceiver.ReceiveCombatImpact` directly, skipping `CombatTargetEntity` HP/shield/faction/invulnerability/dodge checks and `CombatHitResult` telemetry.
4. **`RiftStomp` Hitbox vs Visual Mismatch:**
   - [ColossusBossController.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Boss/ColossusBossController.cs#L795) tests a **stationary vertical cylinder** (`r = 1.15 m`, `h = 2.15 m`) centered at `riftCentre`, whereas [RegentRiftVisual.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/Boss/RegentRiftVisual.cs) renders a **forward-traveling widening triangular `SeismicWaveVfx` rubble wedge**. Contextual dodging needs the threat geometry and visual footprint to agree.
5. **`TestMissileDrone` Giant Monolith Defaults `RequiresDisplacement = false`:**
   - In [TestMissileDrone.cs](file:///c:/Users/Rigel/Documents/PersonalGitHub/Pixel_Pass/Assets/Scripts/DevGym/TestMissileDrone.cs), `TryQueryPerfectDodgeWindow` constructs `DodgeThreatInfo` without setting `RequiresDisplacement = true`, allowing a neutral stationary Duck/Limbo directly through a `2.15 m` solid monolith cube.
6. **Inconsistent Block & Parry Coverage Across Enemies:**
   - `ColossusBossController` honors `CenterBlock` and `IsEvadeInvulnerable`, but does **not** implement `ICombatDeflectableAttacker` (cannot be parried).
   - `TestMissileDrone` ignores `state.Blocking` (`CanHitPlayerPredicate` only checks `IsEvadeInvulnerable`), whereas `TestGunnerRobot` honors `state.Blocking`. Neither implements `ICombatDeflectableAttacker`.
   - `HumanoidNpcCombatExecutor` sets `requiresDodgeDisplacement = false` on `AnimeInwardSlash` (`DefaultSparringDummyConfig.asset`), allowing neutral Duck/Limbo under a mid-torso sword slash even though the blade sweeps across torso height — verify whether that slash is intentionally high-duckable or should require displacement/parry.
7. **Zero Damage-Type System:**
   - No `DamageType` / elemental / physical subtype enum exists anywhere; `CombatHitResolver` only carries untyped `rawDamage`, `isCrit`, `impulseStrength`, and `forceHeavyStagger`.
8. **`DodgeThreatInfo` Cannot Express Attack Geometry, Direction, or Cadence:**
   - Only 5 fields exist today; `MoveDodgeController` cannot distinguish a low sweep from an overhead slam, a wide cube from a small bullet, or a solo heavy from a 2-hit chain.
9. **7 Imported Dodge Clips Are Unused Dead Assets:**
   - `DodgeStep` (+Mirror), `DodgeStepBack` (+Mirror), `DodgeStepFwd` (+Mirror), and `LockDiveRoll` are fully imported and hemisphere-matched in `NikoAnimationLibrary.asset` with zero runtime callers (plus `Backflip360` is `Key.B` stunt-only).
10. **Removed NPC Moveset Leaves Single-Attack NPC Coverage:**
    - After purging legacy Mixamo clips (`TwoHandedOverheadBreaker`, `Special_WhirlwindCleave`, `DualWieldTwinCrossFlurry`), the humanoid NPC currently has only **1 active attack** (`AnimeInwardSlash`), and `NpcAttackArchetype.LungingThrust` has no clip or config entry yet.
11. **No Environmental Hazards or Fall Damage:**
    - `Island.unity` river/water, ledges, and void abyss deal zero damage (`CharacterGravityPhysics` teleports back safely via `VoidRescue`). If environmental hazards are planned later, they will need to implement `IDodgeableThreat` (or a shared hazard threat source) to feed the same classification pipeline.
