---
name: unity-character-asset
description: >-
  Imports, converts, cleans, and wires 3D character models, modular Blender-editable
  clothing, cape spring bones, hair, painted eye decals, weapons, and boss meshes
  from RigelFrix.github.io or Tripo/Blender into Pixel_Pass (Unity 6 URP) using
  PixelPass shaders. Use whenever importing Niko, clothes, hair, eyes, swords,
  boss models, or any new 3D character/prop asset into Unity.
---

# Unity Character, Wardrobe & Prop Asset Pipeline

How to bring Niko's GLB assets (`../RigelFrix.github.io/assets/niko/` and `assets/models/`) or new Tripo/Blender models into `Pixel_Pass` cleanly, shaded with `PixelPass` materials and safe for runtime wardrobe swaps.

## 1. GLB -> Unity Import Route

`Packages/manifest.json` currently does **not** include `com.unity.cloud.gltfast`. Pick one clean route and keep it consistent across the project:

- **Route A (Recommended for Animator/Humanoid + Blender editing):** Convert `.glb` → `.fbx` via Blender (`blender --background --python ...`) preserving:
  - Exact 65 Mixamo bone hierarchy (`Hips` root, single Armature — **strip any duplicate unused armature** or skin binding breaks).
  - Smooth normals across UV seams, repaired hand/knuckle UVs, and embedded/extracted textures.
  - Forward axis aligned cleanly to Unity `+Z` (note: raw `niko.glb` faces `+X`, left `-Z`, up `+Y` in glTF space; verify transform root has clean `0,0,0` rotation and unit scale after import).
  - Separate named sub-meshes for modular clothing so artists can keep editing them in Blender.
- **Route B (Direct `.glb` via `com.unity.cloud.gltfast`):** Add `com.unity.cloud.gltfast` in Package Manager if direct runtime/editor `.glb` loading is preferred. Still verify rig orientation (`+X` nose vs Unity `+Z`), material remapping to `PixelPass/Cel Character Lit`, and `SkinnedMeshRenderer` bone binding.

Archive original source files untouched; never overwrite user-authored meshes.

## 2. Niko Asset Specs (`../RigelFrix.github.io/assets/niko/`)

| Asset | Details | Unity Wiring Notes |
| --- | --- | --- |
| `niko.glb` | 65 Mixamo deform bones, 5,893 verts / 5,396 tris, Tripo v6 cleaned (hand UVs repaired), height `0..0.982` (scaled to `~2.17–2.20` world units in RigelFrix) | Base prefab under `Assets/Characters/Niko/`. Match character controller height (`~2.15 m`) and camera `centerOffset`. |
| `hair.glb` | Standalone skull-fitted mesh | Parent to `Head` bone with verified fit offset (`scale: 1.1`, RigelFrix local `{ x: 0.005, y: -0.02, z: 0.01 }` — verify axis sign after Unity import). |
| `niko-eyes.png` | Layered Genshin-style painted eye sheet | Render as face-masked overlay/decal layer (not baked into skin texture) so blinks/expressions stay independent. |
| `clothes/top-adventurer.glb`, `bottom-shorts.glb`, `shoes-boots.glb` | Welded, named, multi-object clothing weighted to Niko's 65 bones | Bind each `SkinnedMeshRenderer.bones` dynamically to Niko's live skeleton transforms by bone name (never instantiate a duplicate Animator per clothing piece). |
| `clothes/cape-wanderer.glb` | Adds `CapeAnchor` (canceling `Spine2` bind rotation) + 5×4 `Cape{c}_{k}` spring bones | Parent `CapeAnchor` under `Spine2`; drive `Cape{c}_{k}` via dedicated `NikoCloakPhysics` with body segment colliders. |
| `models/xiphos-sword.glb`, `longsword.glb` | Low-poly faceted blades (556 tris Xiphos) | Parent Xiphos to `RightHand`, Longsword to `LeftHand`; build grip orientation from knuckle bones (`*HandIndex1/Pinky1/Middle1/Thumb1`) so grip holds across every clip. |
| `models/boss.glb` | Northern Cove volcanic boss (~1 MB) | Separate prefab under `Assets/Characters/Boss/`; apply `PixelPass/Cel Character Lit` or `Stylized Toon Lit`. |

## 3. PixelPass Shader & Material Setup (Mandatory)

Never leave imported URP Lit materials on characters or props in `Pixel_Pass`:

- **Characters, hair & clothes:** Assign `PixelPass/Cel Character Lit` with **Shade Steps = 3** and **Band Softness = 0** (matches Dylearn 3-cut cloud shade).
- **Props, weapons & environment:** Assign `PixelPass/Stylized Toon Lit` with **Shade Steps = 3** and **Band Softness = 0**.
- **Outlines:** Handled automatically by `OutlinedPixelateRendererFeature` depth/normal pass — do **not** add inverted-hull duplicate ink meshes (those were Three.js-only and would double-outline in PixelPass).
- **Screen Impact compatibility:** Every material with `_BaseColor` / `_BaseMap` works automatically in `ScreenImpactSilhouette.shader`. If a custom unlit/eye/flat material lacks them, add `_ImpactSilhouetteTone` (float) so Tone mode does not read it as a black blob.
- **Vertex smear support:** Because `CelCharacterLit` and `StylizedToonLit` both run `PixelPassApplyVertexEffects` across ForwardLit, ShadowCaster, DepthOnly, and DepthNormals, `PixelPassSmearEffect` works on skinned characters and weapons automatically when driven via `MaterialPropertyBlock` created in `Awake`.

## 4. Mutable Bone & Wardrobe Lifecycle Safety (Critical Invariant)

In `RigelFrix.github.io`, removing clothes mid-climb crashed because a cached bone dictionary referenced destroyed cape bones (`CapeAnchor`, `Cape{c}_{k}`), and replacing a cape crashed while the old cloak simulation ticked on destroyed bones.

Enforce both rules in Unity:
1. **Never cache auxiliary clothing bones as permanent:** Any system iterating character bones (pose capture/restore, cloak solver, hitboxes) must check `bone != null` and compare bone `Transform` identity before writing.
2. **Synchronous cloak teardown on cape removal/swap:** When unequipping or replacing the cape, immediately clear/disable `NikoCloakPhysics` **before** destroying old cape bones or loading the replacement, then rebuild the spring chains after the new cape attaches.

## 5. New Tripo / External Models Checklist

- Check license before downloading external references; recreate procedurally/originally if downloads are disabled or unlicensed.
- Run UV island texture padding (`tex-pad.py`), mesh cleanup (`mesh-clean.mjs`: remove degenerate tris & duplicate unused armatures), and `mesh-audit.py` (aim for 0 open/non-manifold edges and 0 seam normal breaks) before importing into Unity.
- Keep textures 1024–2048 px (64–256 px for small low-poly props).

## 6. Verification

1. Confirm `SkinnedMeshRenderer.bones` bind to Niko's live rig (verify numerically in Play Mode that bone rotations change during animation and mesh deforms without T-pose freeze).
2. Test equipping, stripping to Base Body, and replacing the cape **during locomotion and climbing** with zero NullReferenceExceptions in `Logs/dev-session.log`.
3. Verify visual readability under `PixelPassWorldLighting` clouds, `OutlinedPixelate` adaptive outlines, and `ScreenImpact` (key `F`) Silhouette mode.
4. Run `powershell -ExecutionPolicy Bypass -File Tools\compile-check.ps1` and patch `.agents/rules/core-memory.md` + `.cursor/rules/core-memory.mdc`.
