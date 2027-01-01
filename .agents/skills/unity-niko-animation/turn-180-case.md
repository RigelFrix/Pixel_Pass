# Worked Example: Sprint 180° Turn (Root-Motion Reference)

Canonical record of one root-motion move from `RigelFrix.github.io` (`assets/niko/sprinting-stop-v3.fbx` -> `turn-180.json`). Use this as the blueprint when porting `turn-180` or building any new planted-foot root-motion move in Unity (`Pixel_Pass`).

## 1. Source Measurements (`anim-probe.mjs`)

- **Keys:** 41 frames (0–40). First export was 60 fps (`0.6667 s`); re-bake was 30 fps (`1.333 s`) with identical poses.
- **Entry/exit speed:** At 60 fps, enters at `8.14` and exits at `4.15` world units/s (matches `10.5` sprint entry). At 30 fps, enters at `4.07` (slower than `4.6` jog). **Proof: authored timing is 60 fps (`0.6667 s`).**
- **Root travel:** Slows to `0` at **frame 25** (`apexFrame`, `2.18` world units forward), holds frames 25–30 on planted feet, then pushes backward frames 31–40 (ends at `1.67` world units).
- **True hip heading (from `LeftUpLeg -> RightUpLeg` flattened to XZ, never Euler):** Turns `-54.3°` into the plant, holds `-45.9°` at frame 30, then rotates through frames 31–40 to **`-151.4°` at frame 40** (~29° short of 180°).
- **Planted feet:** Right foot planted frames 16–38 (source drift `0.31` world units); left foot planted frames 23–31 (source drift `0.06` world units).
- **Target sprint clip:** Hip heading oscillates `-16°..+18°` around forward.

## 2. Why Earlier Attempts Failed

1. **Wrong FPS (30 fps / 1.33 s):** Played twice as slow as authored.
2. **Guessed braking curve under planted feet:** Feet visibly slid and faced the wrong way.
3. **Euler yaw pin on ~54° pitched hips:** `YXZ` yaw is not ground heading; body twisted during exit.
4. **Snapping root 180° at plant + `1.45×` speed hack + early exit blend at 94%:** Cropped the push-off and unwound visibly into sprint.

## 3. Correct Extraction Math

- Compute unwrapped true hip heading per frame from the flattened hip-across vector.
- Extract monotonic root yaw progress: `progress[i] = max(progress[i-1], sign * (heading[i] - heading[0]))`, normalized to `yawCurve[0..1]` (`last = 1.0`).
- Multiply `yawCurve` by full `±180°` for root rotation, and strip `Ry(-yawSpan * yawCurve[i])` from the Hips track (re-checking quaternion hemisphere).
- Verify leftover hip twist stays within `[-16°, +13°]` — strictly inside sprint's `±17°` range so the exit blend has zero yaw to unwind.
- Store `[forward, left]` hip travel per frame (`root`) + `apexFrame = 25`.

## 4. Unity Runtime Playback Blueprint (`MoveTurn180Controller`)

1. **One clock:** `norm = timer / duration` (`duration = clipDuration / animScale`, default `animScale = 1.0`) drives pose time, `sampleRoot(norm)` delta movement, and `startYaw + yawDelta * sampleYaw(norm)`.
2. **Entry speed carry:** Clamp `(currentSpeed - authoredEntrySpeed)` to `[-4, 4]` and ease its extra forward displacement to zero by `carryUntil = 0.30` (frame 12, before right-foot plant at frame 13).
3. **Direction flip at apex:** Switch `moveDir` from `startDir` to `targetDir` at `norm >= apexNorm` (frame 25).
4. **Lock out procedural steering/IK** for the move and exit bridge.
5. **Exact handoff at `norm = 1.0`:** Set root yaw to `startYaw ± 180°`, set speed to clip exit speed (`~4.1`), snapshot clip end pose, phase-match `sprint` loop, start `0.14 s` pose-inertia exit bridge, and keep `sprintHold` active while Shift is held so jog never flashes in.

## 5. W↔S Release-Gap Rule (Do Not Forget)

Players overlap `A↔D` (two fingers) but **release before pressing** `W↔S` (one finger, `40–158 ms` gap). During that gap, Niko enters the stop skid and speed drops below the turn gate within ~45 ms.

- Allow `releasedFromSprint()`: if the reverse-commit window is live, player is in stop-skid, and the skid started at `>= 7 m/s`, bypass the speed gate so the opposite key starts the 180° turn on the exact frame pressed.
- Join the clip partway in proportionally to the key-up gap (capped at frame 12, before body turn starts at frame 14) because the skid already performed the initial braking, easing carry to zero by frame 15.
- Clear the commit window as soon as normal movement starts in a new direction so a turn never fires late.

## 6. Verified Pass Criteria (Port These to Unity Telemetry)

- Clip duration equals authored `0.667 s`; root yaw at clip end = `±180.0°`.
- Largest per-frame hip heading step at/after handoff `<= 4.0°`.
- Planted foot drift matches source (`RF ~0.29–0.34`, `LF ~0.04–0.06` world units).
- Gait two frames after clip end = `sprint 1.0`, `jog 0.0`.
- All four direction pairs (`W↔S`, `A↔D`) with `0–140 ms` release gaps start turn within `<= 1` frame, `0.00` distance run the wrong way, and `<= 0.5°` facing snap; `200 ms` gap cleanly stops instead.
