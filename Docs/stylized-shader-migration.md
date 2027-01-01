# Stylized Shader Migration & PixelPass Archive Notes

This document summarizes the migration of `RigelFrix.github.io`'s normal (non-pixelated) stylized shaders into Unity 6 URP 17 (`Pixel_Pass`), along with how the previous PixelPass pixel-art setup is archived safely without deleting any files.

## 1. Active Stylized Shaders (`Assets/Shaders/Stylized/`)

| Unity Shader | Source in `RigelFrix.github.io` | Key Features |
| --- | --- | --- |
| `Stylized/Character Lit` ([StylizedCharacterLit.shader](../Assets/Shaders/Stylized/StylizedCharacterLit.shader)) | `world.js` (`withCharLight`) + `world-niko.js` (`inkMaterial`) | Genshin-style 2-tone cel lighting (`0.32..0.48`), warm subsurface terminator band (`0.40 / 0.13`, Face mode lift), stepped rim highlight (`0.58..0.78`), Hair angel-ring sheen toggle, cloud shade integration, and a built-in clip-space albedo-tinted inverted-hull `Outline` pass (`SRPDefaultUnlit`, constant screen-pixel width at any zoom). |
| `Stylized/World Toon Lit` ([StylizedWorldLit.shader](../Assets/Shaders/Stylized/StylizedWorldLit.shader)) | `world-island.js` (`makeRamp`, `withRim`, `atmos`, `occlude`) | Crisp 3-band toon ramp (`[0.298, 0.620, 0.988]` at `0.46 / 0.64`, softness `0.04`), cool shadow tint, warm sunlit fresnel rim (`#ffe6c4`), optional vertex colors, cloud shade, optional low-elevation cool tint & distance aerial haze, and camera see-through Bayer dither reading `_PixelPassPlayerViewPos` / `_PixelPassSeeThroughRadius`. |
| Shared Library ([StylizedCommon.hlsl](../Assets/Shaders/Stylized/ShaderLibrary/StylizedCommon.hlsl)) | Shared URP 17 helpers | `_CLUSTER_LIGHT_LOOP` `InputData` initializer, safe `pow`, cloud shade wrapper (`PixelPassWorldClouds.hlsl`), 3-band ramp evaluator, and 4×4 Bayer see-through cutout. |

### Compatibility Preserved
- **SRP Batcher & URP 17:** Every pass (`ForwardLit`, `Outline`, `ShadowCaster`, `DepthOnly`, `DepthNormals`) shares an identical `UnityPerMaterial` CBUFFER via `*Input.hlsl` and initializes `InputData` for `_CLUSTER_LIGHT_LOOP`.
- **Vertex Smear VFX:** Both shaders run `PixelPassApplyVertexEffects` across every pass (including `Outline`, `ShadowCaster`, `DepthOnly`, `DepthNormals`), so `PixelPassSmearEffect` continues working identically.
- **Screen Impact Flashes:** Both shaders expose `[MainTexture] _BaseMap` and `[MainColor] _BaseColor`, so `ScreenImpactRendererFeature` and `ScreenImpactSilhouette.shader` work without changes.
- **World Clouds & Grass:** `PixelPassWorldLighting` continues driving directional sun + projected cloud shadows for both the new stylized shaders and `Assets/PixelPass/Grass/`.

## 2. Native Stylized Materials (`Assets/Materials/Stylized/`)

| Material | Shader | Used In `SampleScene.unity` |
| --- | --- | --- |
| `Stylized_Character.mat` | `Stylized/Character Lit` | `Y Bot` (`PlayerModel`) |
| `Stylized_Weapon.mat` | `Stylized/Character Lit` | `sword` |
| `Stylized_Prop.mat` | `Stylized/World Toon Lit` | `Cube`, `Capsule`, `Octahedron`, `Player` (uses `Checker` texture + see-through dither) |
| `Stylized_BlockDark.mat` | `Stylized/World Toon Lit` | `Cube (1)` |
| `Stylized_BlockAccent.mat` | `Stylized/World Toon Lit` | `Cube (2)` |

All material parameters are organized into Inspector `[Header]` groups so any developer can tune cel thresholds, SSS colors, face/hair modes, outline pixel thickness, rim warmth, atmosphere, or see-through dither directly in the Material Inspector.

## 3. Active URP & Camera Changes (Normal Stylized Look)
- `Assets/Settings/PC_Renderer.asset` & `Mobile_Renderer.asset`: `Outlined Pixelate` renderer feature set to **inactive** (`m_Active: 0`); `Screen Impact Filter` and `ScreenSpaceAmbientOcclusion` stay **active**.
- `Assets/Settings/PC_RPAsset.asset`: `m_MSAA` changed from `1` (off) to `4` (4× MSAA) for crisp anti-aliased outlines and edges.
- `Assets/Settings/SampleSceneProfile.asset`: `OutlinedPixelateVolume` disabled (`active: 0`); Bloom (`threshold 1.24`, `intensity 0.26`) and Vignette (`intensity 0.11`) aligned to `RigelFrix.github.io`'s `world-post.js`.
- `SampleScene.unity` → `Main Camera`: `PixelPerfectGrid` disabled (`m_Enabled: 0`, still attached) and `orthographic size` set to `7.75`.
- `CameraZoomController` & `GameCameraController`: automatically scale `Camera.orthographicSize` around `fallbackOrthographicSize` (`7.75`) when `PixelPerfectGrid` is disabled, while still delegating strictly to `PixelPerfectGrid.SetRuntimeZoomMultiplier` whenever `PixelPerfectGrid` is re-enabled.

## 4. Safely Archived PixelPass Style (Nothing Deleted)
- Every PixelPass shader, HLSL library, material, grass module, world-lighting script, and runtime component remains untouched under `Assets/PixelPass/`.
- Snapshot copies of the original PixelPass URP pipeline assets are stored in `Assets/Settings/PixelPass_Archive/` (`PC_Renderer_PixelPass.asset`, `Mobile_Renderer_PixelPass.asset`, `PC_RPAsset_PixelPass.asset`, `SampleSceneProfile_PixelPass.asset`, and `README.md`).
- To switch back to PixelPass at any time in Unity Editor: re-enable `Outlined Pixelate` on `PC_Renderer.asset`, set MSAA to Disabled on `PC_RPAsset.asset`, enable `OutlinedPixelateVolume` on `SampleSceneProfile.asset`, enable `PixelPerfectGrid` on `Main Camera`, and assign materials from `Assets/PixelPass/Materials/`.
