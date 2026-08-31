# PixelPass World lighting

Dedicated lighting module for the Dylearn cloudy-daylight look. Weather systems should
extend this later — do not fold cloud shade into `OutlinedPixelate`, the pixel grid, or
Screen Impact.

## Module boundaries

| Layer | Location | Owns |
|---|---|---|
| **Display** | `Assets/PixelPass/` (grid, `OutlinedPixelate*`, `PixelPassEdge`) | Integer pixel grid, snap/zoom, depth/normal outlines |
| **World lighting** | `Assets/PixelPass/World/` | Daylight sun pose + projected cloud shade globals |
| **Grass** | `Assets/PixelPass/Grass/` | Instanced blades, floor shader, wind, character push |
| **Surface** | Cel / Toon lit Frag | Consumes cloud shade on the **main light band only** |
| **Effects** | `Assets/Scripts/ScreenImpact/` | Hit flash after post-processing |

## What Dylearn actually does

From `Dylearn-3D-Pixel-Art-Grass-Demo-main`:

1. **Sun** — white `DirectionalLight3D`, energy 1, shadows on, pose from `Demo.tscn`.
2. **`LightDirection.gd`** — publishes `light_direction = basis.z` every frame (Unity equivalent: `-transform.forward`).
3. **`ShaderGlobals.gd` / Demo.tscn** — cloud params: scale 40, speed -0.01, contrast 3.845, threshold 0.27, shadow_min 0.2, world_y 50, diverge 20°, direction (0, -1).
4. **`clouds.gdshaderinc` `get_cloud_noise`** — project the surface along light direction onto the plane `y = cloud_world_y`, sample two scrolled noise layers, multiply, contrast, clamp to `[shadow_min, 1]`.
5. **Toon `light()`** — on directional lights only: `diffuse_amount = min(diffuse_amount, get_cloud_noise(world))`, **then** quantize with `ceil(diffuse * cuts) / cuts` (3 cuts → **0, ⅓, ⅔, 1**).

The cloud texture stays **grayscale and continuous**. The 3-step (really 3-cut) look is banding on the **combined** NdotL + cloud signal, not 3 colors baked into `CloudNoise.asset`.

Grass lives in `Assets/PixelPass/Grass/` — see **Tools → Pixel Pass → Grass → Apply Setup**.

## PixelPass mapping

| Dylearn | PixelPass |
|---|---|
| `ShaderGlobals` + `LightDirection` | `PixelPassWorldLighting` |
| `clouds.gdshaderinc` | `PixelPassWorldClouds.hlsl` → `PixelPassSampleCloudShade` |
| `min` before cuts | `PixelPassEvaluateMainLightBand` in `PixelPassLighting.hlsl` |
| Additional / omni lights | Unchanged — still `PixelPassEvaluateLightBand` |
| `Cloud_Noise.tres` | Any repeating grayscale noise. **Recommended:** `Assets/Vefects/.../T_VFX_Perlin_2_Octaves_Equalized.tga`. Fallback: `World/Textures/CloudNoise.asset` (procedural). |

## Cloud controls (Pixel Pass World Lighting)

The noise texture only supplies grayscale variation. **Density** and **formation** are shader sliders — you do not need a different texture for each look.

| Control | What it does |
|---|---|
| **Cloud Noise** | Grayscale repeating texture. Vefects equalized Perlin is the recommended default. |
| **Cloud Scale** | World patch size. Higher = larger cloud shapes. |
| **Cloud Density** | Power on merged layers. `1` = Dylearn. `>1` = more shadow coverage. `<1` = brighter/sparser. |
| **Cloud Threshold** | Overall brightness bias — more negative = less shadow, more positive = more shadow. |
| **Cloud Contrast** | Hardness of shadow islands before toon cuts. |
| **Cloud Diverge Angle** | Angle between the two scrolling layers — breaks tiling, changes patch shape. |
| **Secondary Layer Scale** | Finer/coarser secondary layer (Dylearn `0.8`). |
| **Secondary Scroll Speed** | Drift mismatch between layers (Dylearn `0.928`). |
| **Layer Multiply Blend** | `0` = soft average (puffy clouds), `1` = multiply (Dylearn sharp islands). |

Inspector shortcuts: **Use Vefects Perlin Noise**, **Dylearn Cloud Defaults**.

Menu: **Tools → Pixel Pass → World → Use Vefects Perlin For Clouds**.

## Authoring

- `Tools/Pixel Pass/World/Apply Setup` — rebuild cloud noise, wire SampleScene, apply daylight sun
- `Tools/Pixel Pass/World/Rebuild Cloud Noise`
- `Tools/Pixel Pass/Grass/Apply Setup` — grass materials, patch/wind noise, blade mesh
- `Tools/Pixel Pass/Grass/Create Grass Field In Scene` — Dylearn-parity 25×25 field
- Inspector button **Apply Dylearn Daylight Sun** on `PixelPass World Lighting`

SampleScene's Directional Light carries the component, is active, white, intensity 1, Dylearn pose.

## Unified scene lighting (SampleScene)

All outdoor look flows through **Pixel Pass World Lighting** on the scene **Directional Light**:

| Channel | Owner | Consumed by |
|---|---|---|
| Main sun pose + colour | `PixelPassWorldLighting.ApplyDaylightSun()` | URP main light → all lit shaders |
| Projected cloud shade | `PixelPassWorldClouds.hlsl` globals | Main light band on characters, props, grass, floor |
| Fill-light cloud occlusion | `_PPFillLightsCloudOcclusion` | `PixelPassCustomLight` loop (warm spots dim under clouds) |
| God rays | `PixelPassVolumetricLightRendererFeature` | Fullscreen march along sun before post |

**Grass** uses Holland tuft lighting: one sun+cloud band per blade at its ground anchor (`PixelPassGrassStylize.hlsl`).

**Characters** use `PixelPassEvaluateMainLightBand` with **Band Softness = 0** for hard Dylearn cloud cuts. Ambient and rim are multiplied by cloud shade so fill does not bleed into shadow islands.

**Custom PixelPass lights** are fill only — not a second sun. Keep intensity low; they respect cloud occlusion when enabled on World Lighting.

Menu: **Tools → Pixel Pass → World → Apply Setup** (Dylearn cloud defaults, god-ray renderer feature, scene wiring).

## Matching the 3-cut cloudy look

On each **PixelPass/Cel Character Lit** or **PixelPass/Stylized Toon Lit** material:

| Property | Dylearn value | Why |
|---|---|---|
| **Shade Steps** | **3** | `cuts = 3` in Grass / Floor / ToonShader |
| **Band Softness** | **0** | Hard steps; softness blurs the cloud bands |
| Cloud noise | `World/Textures/CloudNoise.asset` | Same procedural role as Godot `Cloud_Noise.tres` |

Main-light bands now use Dylearn's `ceil` quantizer when Band Softness is 0. Additional lights keep the old floor-based bands.

If cloud shadows still look smooth, raise **Cloud Contrast** (default 3.845) on **Pixel Pass World Lighting** — that pushes the grayscale noise into fewer regions before the 3 cuts land.
