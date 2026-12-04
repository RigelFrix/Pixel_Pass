# PixelPass Visual Style Archive

This folder preserves the original PixelPass 3D pixel-art URP pipeline configuration safely without deleting any shaders, materials, or scripts.

- All original PixelPass shaders, scripts, and materials remain untouched under `Assets/PixelPass/`.
- Active rendering now uses the migrated normal (non-pixelated) stylized shaders under `Assets/Shaders/Stylized/` and materials under `Assets/Materials/Stylized/`.

## How to Re-Enable PixelPass in the Unity Editor

You can switch back to the archived PixelPass look at any time without scripts or custom tools:

1. **URP Renderer**: Select `Assets/Settings/PC_Renderer.asset` (and `Mobile_Renderer.asset`) and check **Outlined Pixelate** active.
2. **Anti-Aliasing**: Select `Assets/Settings/PC_RPAsset.asset` and set **Anti Aliasing (MSAA)** to **Disabled** (or assign `PC_RPAsset_PixelPass.asset` in Project Settings -> Graphics / Quality).
3. **Post-Processing Volume**: Select `Assets/Settings/SampleSceneProfile.asset` and enable **Outlined Pixelate Volume** (or swap in `SampleSceneProfile_PixelPass.asset`).
4. **Camera Pixel Grid**: Select `Main Camera` in the scene and enable the attached **Pixel Perfect Grid** component.
5. **Materials**: Assign materials from `Assets/PixelPass/Materials/` (`PixelPass_Character`, `PixelPass_Box`, etc.).
