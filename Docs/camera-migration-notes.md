# Camera System Migration Notes (`RigelFrix.github.io` -> `Pixel_Pass`)

Records the native Unity camera system ported directly from `../RigelFrix.github.io` (`world-camera.js`, `world-input.js`, `world.js`, `world-loco.js`, `loco/lock-on.js`) after removing all legacy `Pixel_Pass` camera overrides (`CinemachineThirdPersonTarget`, wall SphereCast/ground-clearance lift, automatic lock-on zoom-out, and tilt offset hacks).

---

## 1. Scene Hierarchy & Native Assets

```
SampleScene.unity
├── Main Camera          (Camera, URP AdditionalCameraData, AudioListener, PixelPerfectGrid)
├── CameraRig            (GameCameraController, CameraInputHandler, CameraZoomController,
│                         CameraImpulseFeedback, CameraOcclusionBroadcaster)
├── Player               (PlayerMotor, AnimationManager, CameraTargeting, CharacterController)
│   └── PlayerModel      (Y Bot — Follow Target for GameCameraController, PixelPassGrassDisplacement, Smear, ScreenImpact)
└── Cube                 (CameraTargetable)

Assets/
├── Settings/Camera/
│   └── DefaultCameraSettings.asset     # Native ScriptableObject preset (Create -> Camera -> Camera Rig Settings)
└── Scripts/Camera/
    ├── CameraRigSettings.cs            # Inspector-editable framing, follow, orbit, cursor peek, and lock-on settings
    ├── GameCameraController.cs         # Spherical orbit (viewAnchor + offset), follow, keepInFrame, peek, lock-on, directionAt, grid snap
    ├── CameraOrbitMath.cs              # Stateless math utilities covered by EditMode tests
    ├── CameraInputHandler.cs           # RMB/gamepad orbit, wheel/pinch zoom, move-gated & UI/orbit-gated cursor peek, MMB & T
    ├── CameraZoomController.cs         # Wheel/pinch/debug zoom routed through PixelPerfectGrid.SetRuntimeZoomMultiplier
    ├── CameraTargeting.cs              # Raycast lock-on (MMB / T) & empty-MMB aim event
    ├── CameraTargetable.cs             # Lockable target focus marker
    ├── CameraImpulseFeedback.cs        # Damped vertical landing dip & unsnapped combat hit shake
    ├── CameraOcclusionBroadcaster.cs   # Publishes _PixelPassPlayerViewPos & _PixelPassSeeThroughRadius shader globals
    └── Editor/CameraSystemTests.cs     # NUnit EditMode tests for core camera invariants
```

---

## 2. How to Edit & Test in Unity (No AI Tools Required)

- **Tune framing, follow, peek, or lock-on:** Select `Assets/Settings/Camera/DefaultCameraSettings.asset` in the Project window (or click it on `CameraRig -> GameCameraController -> Settings`) and edit fields directly in the Inspector.
- **Create another preset (e.g. Movement Gym):** Duplicate `DefaultCameraSettings.asset` (or **Right-Click -> Create -> Camera -> Camera Rig Settings**), enable `Use World Bounds` if needed, and assign it on `GameCameraController.Settings` or call `ApplySettings(preset)`.
- **Adjust zoom limits:** Select `CameraRig -> CameraZoomController` (user wheel/pinch min/max multipliers `0.588..1.429` = RigelFrix `1.7..0.7`, wheel sensitivity `0.0015`, ease `14/s`). Pixel scale stays owned by `Main Camera -> PixelPerfectGrid`.
- **Change Follow Target:** On `CameraRig -> GameCameraController`, `Follow Target` points to `PlayerModel` in `SampleScene` (because `Player` sits `2.90 m` above `PlayerModel`). When Niko replaces `Y Bot`, point `Follow Target` at Niko's root transform.
- **Test landing dip & hit shake:** In Play Mode, right-click the `CameraImpulseFeedback` component header and run **Test Vertical Landing Dip** or **Test Combat Hit Shake**.
- **Run EditMode tests:** Open **Window -> General -> Test Runner -> EditMode** and run `CameraSystemTests`.

---

## 3. Feature Parity & Documented Differences vs `RigelFrix.github.io`

| Capability | `RigelFrix.github.io` | `Pixel_Pass` (Migrated) | Notes / Intentional Adaptations |
| --- | --- | --- | --- |
| **Spherical Pose** | Ortho `(40, 58, 40)` (`45.71°` pitch, `45°` azimuth looking `(-1,0,-1)`, `81 m` reach), optional Persp (`fov 16–55°`) | `pitchDegrees = 45.71°`, `initialYawDegrees = 225°` (same diagonal view in Unity LH), `followDistance = 16 m`, pure `viewAnchor + offset` looking straight at `viewAnchor` | Orthographic framing is independent of ray distance; `16 m` preserves `SampleScene`'s `near = 0.001, far = 44.52` so `OutlinedPixelate` depth-edge threshold (`0.01`) stays exact. No wall pull-in or ground-clearance lift. |
| **Follow Target & Damping** | Tracks `robot.position` at `6..18/s` (`0..8 m/s`), instant when reduced motion | Tracks `FollowTarget` (`PlayerModel` in `SampleScene`) at `6..18/s`, instant when `reducedMotion` | Unquantized damping fed into `PixelPerfectGrid.Snap` so motion stays smooth and pixel-stable. |
| **World Bounds & `keepInFrame`** | Optional `±camLimit` (`38 m` / `85 m`) + `keepInFrame` (`0.35` half-extents) | Identical (`useWorldBounds`, `keepPlayerInFrame`, `frameSafeExtentFraction = 0.35`) | `useWorldBounds` defaults `false` in open `SampleScene`; enable per map preset. |
| **Cursor Peek** | Starts `cursor.on = false` until `pointermove` over canvas; `min(halfW * 0.10, 0.80 m)` & `min(halfH * 0.07, 0.45 m) / sin(pitch)`, `6/s` damp, `0.35` lock-on + 6-step viewport clamp; recenters over UI/orbit/blur/touch/reduced-motion | Identical math & gating via `CameraInputHandler` (`hasMouseMovedInGameView` starts `false`, clears on RMB press/leave/blur/touch) | Prevents Play-button mouse position from offsetting frame 0. |
| **Yaw Orbit** | RMB drag `0.12°/px`, `14/s` free / `10/s` lock-on | Identical RMB drag `0.12°/px` + gamepad stick (`120°/s`), `14/s` free / `10/s` lock-on | Drag direction matches RigelFrix in Unity left-handed coordinates. |
| **Zoom** | Wheel `exp(-clamp(dy, -240, 240) * 0.0015)`, `14/s` ease, `0.7..1.7` play (`0.25..8` debug), immediate two-finger pinch, no auto-zoom on lock-on | Routed strictly through `CameraZoomController` -> `PixelPerfectGrid.SetRuntimeZoomMultiplier` (`0.588..1.429` coverage = `1/1.7 .. 1/0.7`, `14/s` ease, immediate pinch, `SetDebugZoom`, no auto-zoom on lock-on) | Never writes `Camera.orthographicSize` directly. `SampleScene`'s `PixelPerfectGrid` range is `0.25..3` (`zoomMultiplier = 3`) so wheel zoom in/out works while preserving PixelPass's starting framing. |
| **Middle-Click & Lock-On (`T`)** | `MMB` locks hit enemy; empty `MMB` calls `directionAt` and rotates character + camera behind heading without walking (rejected when busy, never queued). `T` locks at cursor or screen center. Idle retains facing. | Identical via `CameraTargeting` (`Key.T`), `GameCameraController.TryGetGroundDirectionAtScreenPoint`, and `PlayerMotor.TryAimToward` | Casts ground aim plane at `FollowTarget.position.y`. |
| **Lock-On Tracking & Break** | `18 m` reach, `18°` yaw skip, `0.08` viewport pad, `0.2 s` delay, `0.5` midpoint | Identical Inspector-exposed fields in `CameraRigSettings` | Matches `loco/lock-on.js` 1:1. |
| **See-Through Obstruction** | View-space see-through dither (`0.95 m` chest, `1.35 m` radius); no wall pull-in | `CameraOcclusionBroadcaster` publishes `_PixelPassPlayerViewPos` & `_PixelPassSeeThroughRadius`; legacy `CameraCollisionResolver` removed | Preserves PixelPass cel/toon Frag visual lock; future scenery materials can opt into the shader globals. |
| **Landing Dip & Hit Shake** | `cameraImpact` (`-0.45 * imp`, `exp(-9.5 * dt)`) + `addShake` (camera XY, `1.8/s` linear decay) | `CameraImpulseFeedback` (`AddVerticalImpact`, `AddShake`) with unsnapped shake channel & reduced-motion suppression | Ready for Niko landing and boss combat migrations. |
| **Web / Portfolio Specifics** | DOM `ResizeObserver`, HUD top offset, URL flags (`?angle=`, `?proj=`), `faceView` review hack | Omitted by design | Superseded by `PixelPerfectGrid`, native Inspector/ScriptableObject presets, and Unity Scene View. |
