# Pixel_Pass Unity Architecture Reference

On-demand technical reference for the `Pixel_Pass` Unity project (`Unity 6000.3.10f1`, URP `17.5.0`). Keeps `.agents/rules/core-memory.md` concise while preserving exact implementation details.

---

## 1. Environment & Packages
- **Unity Editor:** `6000.3.10f1` (`ProjectSettings/ProjectVersion.txt`)
- **Key Packages (`Packages/manifest.json`):**
  - `com.unity.render-pipelines.universal`: `17.5.0` (URP 17 — `_CLUSTER_LIGHT_LOOP`)
  - `com.unity.cinemachine`: `3.1.7`
  - `com.unity.inputsystem`: `1.20.0` (`Assets/InputSystem_Actions.inputactions` + generated `Assets/InputSystem_Actions.cs`)
  - `com.unity.test-framework`: `1.7.0`
  - `com.unity.timeline`: `1.8.12`, `com.unity.ugui`: `2.5.0`, `com.unity.ai.navigation`: `2.0.14`
  - **Note on GLB/glTF:** `com.unity.cloud.gltfast` is **not** currently installed. Importing `.glb` assets from `../RigelFrix.github.io` requires either installing `com.unity.cloud.gltfast` or converting `.glb` → `.fbx` cleanly (preserving 65 Mixamo bones, UVs, multi-object clothing hierarchy, and textures).
- **Offline C# Compile Check:** `powershell -ExecutionPolicy Bypass -File Tools\compile-check.ps1`
  - Compiles all runtime `.cs` files into `Temp/compile-check/Assembly-CSharp-check.dll` and all `Editor/*.cs` files into `Assembly-CSharp-Editor-check.dll` using Unity's bundled Roslyn (`csc.dll`), pulling references and defines from `Assembly-CSharp.csproj` and `Assembly-CSharp-Editor.csproj`.
  - Run after every C# edit before handing back to the user.

---

## 2. Frozen Visual Pipeline & Module Boundaries

| Layer | Directory / Files | Owns | Frozen Rules |
| --- | --- | --- | --- |
| **Pixel Grid & Outlines** | `Assets/PixelPass/Runtime/PixelPerfectGrid.cs`, `OutlinedPixelateRendererFeature.cs`, `OutlinedPixelateVolume.cs`, `Shaders/OutlinedPixelate.shader`, `ShaderLibrary/PixelPassEdge.hlsl` | Integer pixel grid, camera snap + sub-pixel remainder, depth/normal outlines with adaptive sRGB surface+backdrop polarity | Do not touch unless the user asks to change core art direction. Volume pixel chunkiness changes coarseness, never world framing. |
| **Cel / Toon Lit Shaders** | `Assets/PixelPass/Shaders/CelCharacterLit.shader`, `StylizedToonLit.shader`, `*Input.hlsl`, `ShaderLibrary/PixelPassLighting.hlsl`, `PixelPassBanding.hlsl`, `PixelPassCustomLights.hlsl`, `PixelPassForwardInput.hlsl`, `Passes/PixelPass*Pass.hlsl` | 3-cut Dylearn cloud-banded main light (`PixelPassEvaluateMainLightBand`), additional/custom fill lights (`PixelPassEvaluateLightBand`), cel/toon `Frag` | Call `PixelPassInitForwardInputData` at top of every lit `Frag` (URP 17 `_CLUSTER_LIGHT_LOOP`). Never `UsePass` URP Lit for ShadowCaster/DepthOnly/DepthNormals. Cel & Toon `Frag` loops are intentionally separate. |
| **Vertex VFX Hook** | `Assets/PixelPass/ShaderLibrary/PixelPassVertexEffects.hlsl`, `PixelPassVertexEffectProperties.hlsl`, `PixelPassSmear.hlsl`, `Runtime/PixelPassSmearEffect.cs` | Object-space vertex deformation across ForwardLit + ShadowCaster + DepthOnly + DepthNormals | Strength `0` must be a no-op. Keep uniforms in `PIXELPASS_VERTEX_EFFECT_PROPERTIES` inside `UnityPerMaterial` + `[HideInInspector]` Properties on **both** lit shaders. Create `MaterialPropertyBlock` in `Awake`, never field initializers. |
| **World Lighting & Rays** | `Assets/PixelPass/World/` (`PixelPassWorldLighting.cs`, `PixelPassWorldWind.cs`, `PixelPassVolumetricLightRendererFeature.cs`, `ShaderLibrary/PixelPassWorld*.hlsl`) | Dylearn cloudy daylight sun pose, projected cloud shade globals, wind globals, volumetric god rays | Future weather presets belong here. See `Assets/PixelPass/World/WORLD_LIGHTING.md`. |
| **Grass** | `Assets/PixelPass/Grass/` (`PixelPassGrassField.cs`, `PixelPassGrassCharacterDriver.cs`, `PixelPassGrassDisplacement*.cs`, `Shaders/PixelPassGrass*.shader`) | Instanced billboards, wind, patch colours, Holland tuft lighting, character displacement | Uses world cloud globals; never route through `PixelPassApplyVertexEffects` or cel/toon lit shaders. Setup: **Tools → Pixel Pass → Grass → Apply Setup**. |
| **Screen Impact (Sibling)** | `Assets/Scripts/ScreenImpact/` (`ScreenImpactDirector.cs`, `ScreenImpactTintFlash.cs`, `ScreenImpactPreset.cs`, `ScreenImpactRendererFeature.cs`, `ScreenImpactSilhouette.shader`, `ScreenImpactFrame.hlsl`, `ScreenImpactDiagnostics.cs`, `ScreenImpactTestTrigger.cs`) | Post-processing hit impact flash (`AfterRenderingPostProcessing + 1`), polar warp, Boost→Contrast→Desat grade, per-object Silhouette/Tone floor + rim, Vefects Custom Data curves, Polarity Curve, LUT Core | Single flash path only (old Vefects Port G deleted). While active, `OutlinedPixelateRendererFeature` skips enqueue (grid/snap untouched). New impact effects = preset step fields, never a second renderer feature. Never use `AfterRendering`. See `Assets/Scripts/ScreenImpact/SCREEN_IMPACT_HANDOFF.md`. |
| **Camera & Zoom** | `Assets/Scripts/Camera/` (`GameCameraController`, `CameraInputHandler`, `CameraZoomController`, `CameraImpulseFeedback`, `CameraOcclusionBroadcaster`, `CameraTargeting`, `CameraTargetable`, `CameraOrbitMath`, `CameraRigSettings`) + `Assets/Settings/Camera/DefaultCameraSettings.asset` | Pure RigelFrix spherical follow (`45.71°`, `FollowTarget -> PlayerModel`), RMB/gamepad orbit, `keepInFrame`, move-gated meter-capped cursor peek, lock-on + empty-MMB aim, wheel/pinch zoom (no lock-on auto-zoom, no wall pull-in), see-through shader globals, unsnapped hit shake & landing dip | `CameraInputHandler` (`-520`) → `CameraZoomController` (`-510`) → `PixelPerfectGrid` (`-500`) → `GameCameraController` (`100`). Never write `Camera.orthographicSize` while grid drives size. See `Docs/camera-migration-notes.md`. |
| **Dev Log** | `Assets/Scripts/DevLog/DevLog.cs`, `Editor/DevLogMenu.cs` | Zero-cost-when-off session log at `Logs/dev-session.log` | Enable via **Tools → Dev Log → Enabled**. Always inspect `Logs/dev-session.log` when debugging Play Mode. |

---

## 3. Current `SampleScene.unity` Baseline
- **Player (`Player` + `PlayerModel`):** Placeholder `Assets/Characters/Y Bot.fbx` with `Assets/Characters/Player Animation.controller`, `PlayerMotor.cs` (`CharacterController`, walk `4.5`, sprint `7.0`, basic jump `1.2`, gravity `-20`, `GameCameraController` ground-plane basis, `TryAimToward`), `AnimationManager.cs` (`Horizontal`, `Vertical`, `LocomotionSpeed`, `IsLockedOn`, 8-way lock-on snap), and `CameraTargeting.cs` (`MMB` / `T` lock-on + empty-MMB aim).
- **Camera (`Main Camera` + top-level `CameraRig`):** `CameraRig` (`GameCameraController` centered on `PlayerModel` with `Assets/Settings/Camera/DefaultCameraSettings.asset`, `CameraInputHandler`, `CameraZoomController`, `CameraImpulseFeedback`, `CameraOcclusionBroadcaster`) driving `Main Camera` (`PixelPerfectGrid`), plus `Global Volume` (`SampleSceneProfile.asset`).
- **Environment:** `Directional Light` (`PixelPassWorldLighting`), `PixelPass Grass Field` (`Grass Instances`, `Grass Floor`, `Grass Character Driver`), `Warm Spotlight` fills, and test primitives (`Cube`, `Capsule`, `Octahedron`).
- **Input Map (`Assets/InputSystem_Actions.inputactions`):**
  - `Player`: `Move`, `Look`, `Attack`, `Interact`, `Crouch`, `Jump`, `Previous`, `Next`, `Sprint`
  - `UI`: standard UI navigation + pointer actions
- **Materials for Characters/Props:** Use `PixelPass/Cel Character Lit` (characters) or `PixelPass/Stylized Toon Lit` (props/environment) with **Shade Steps = 3** and **Band Softness = 0** to match Dylearn's 3-cut cloud look. If a custom unlit/flat material lacks `_BaseColor`/`_BaseMap`, give it `_ImpactSilhouetteTone` for Screen Impact Tone mode compatibility.
