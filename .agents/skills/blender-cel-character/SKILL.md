---
name: blender-cel-character
description: >-
  Models, retopologizes, edits custom face normals, previews cel-shading, and
  round-trips Niko and customizable Genshin-style characters between Blender 5.2
  (via live BlenderMCP or headless Python) and Unity 6 URP (Pixel_Pass). Use
  whenever inspecting or refining Niko's head/face/eyes/mouth/hair, creating
  character customization presets/blendshapes, or updating Niko_Source.blend and
  Niko_Body.fbx.
---

# Blender 5.2 Cel-Shaded Character Pipeline (Pixel_Pass)

Workflow for refining Niko's face, eyes, mouth, hair, and future customizable character presets in Blender 5.2 while keeping 100% compatibility with Unity's 65-bone Mixamo rig, `Stylized/Character Lit`, `Stylized/Niko Eyes`, and `NikoSmoothOutlineNormals`.

## 1. Source of Truth & File Layout

- **Editable Blender master:** `Art/Niko/Niko_Source.blend` (kept outside `Assets/` so Unity never auto-imports `.blend` files or generates `.meta` spam).
- **Untouched upstream archive:** `../RigelFrix.github.io/assets/niko/niko.glb` — never overwrite.
- **Unity exported models:** `Assets/Characters/Niko/Models/Niko_Body.fbx`, `Niko_Hair.fbx`, and modular clothing FBXs.
- **Blender binary:** `C:\Program Files\Blender Foundation\Blender 5.2\blender.exe`
- **Live MCP bridge:** `mcp-for-blender` (`~/.gemini/config/mcp_config.json` -> `uvx mcp-for-blender`, Blender 5.2 addon `blender_mcp.py` in `View3D > Sidebar (N) > MCP for Blender`).

### Collections inside `Niko_Source.blend`
- `00_Reference_Original` — locked/hidden original `Niko_Body` & `Niko_Hair` for before/after checks.
- `01_Niko_Work` — active `Armature` (65 Mixamo bones), `Niko_Body`, `Niko_Hair`, Eye/Brow/Mouth meshes.
- `02_Helpers_Cameras` — `Niko_FaceNormalProxy` (smooth anime normal transfer proxy), `RigelFrix_Sun`, and turnaround cameras (`Cam_Front`, `Cam_34`, `Cam_Side`, `Cam_GameAngle` at 45.7° pitch).

## 2. Hard Invariants (Never Break These)

1. **65 Mixamo Bone Hierarchy & Skinning:** Preserve exact bone names (`Hips`, `Spine`, `Spine1`, `Spine2`, `Neck`, `Head`, etc.) and clean `Head`/`Neck` vertex weights so all 39 existing `.anim` clips deform without re-rigging.
2. **Coordinate Space & Scale:** Soles planted at `Z=0` in Blender (`Y=0` in Unity), nose facing `-Y` in Blender (`+Z` forward in Unity), total height `~2.17 m` (body+hair), applied transforms (`location=0, rotation=0, scale=1`).
3. **Manifold Welded Topology:** Merge/weld split UV vertices (`remove_doubles` while preserving UV seams as split loops, NOT split geometry) — never ship open/non-manifold seams across the face or neck.
4. **Genshin-Style Cel Face Normals:**
   - Do **not** rely on raw low-poly geometric face normals for cel shading — they fracture the 2-tone shadow terminator across the cheeks and nose.
   - Use a smooth sculpted anime head proxy mesh (`Niko_FaceNormalProxy`) with a **Data Transfer** modifier (`Face Corner Data -> Custom Normals`, `Nearest Corner and Best Matching Face Normal` or `Projected Face Interpolated`, masked to a `Face_Normals` vertex group, mix `~0.75–0.90` so nose/chin keep crisp stylized shape while cheeks stay velvety smooth).
   - Apply/evaluate modifiers on FBX export (`use_mesh_modifiers=True` on a clean export duplicate with Armature modifier disabled so shape keys & custom split normals export cleanly, and Unity `ModelImporterNormals.Import` reads them!).
5. **Outline Compatibility (`Stylized/Character Lit`):**
   - Keep vertex-color `Color` attribute alpha (`0.0` on interior face features, `1.0` on jaw/chin/ears/skull/body) so interior nose/cheek creases never draw black ink blobs while outer jaw & ear contours stay crisp.
   - `NikoSmoothOutlineNormals` writes area-weighted smooth normals into `mesh.tangents` in Unity; clean manifold face topology guarantees unbroken outlines.
6. **Character Customization Readiness:**
   - Separate the **Head/Face material slot** (clean continuous Face UV island) from the **Body** material so skin tone, blush, freckles, and face markings swap cleanly without touching body UVs.
   - Keep **Eyes & Brows** layered (`Sclera`, `Iris`, `Lash`, `Brow`, `Shut`) on dedicated clean eye/brow meshes with clean `[0..1]` UVs so iris color, eye shape/lash style, and brow style customize independently at runtime via `MaterialPropertyBlock`.
   - Drive blinks, smiles, mouth open/visemes, and face-shape presets (jaw/chin/cheek/nose/ear sliders) through named **Shape Keys (BlendShapes)** on the clean quad face topology.

## 3. Visual Verification Loop (Mandatory Before Exporting to Unity)

After every geometry or normal change in Blender, inspect **both**:
1. **Wireframe + Clay** (`Cam_Front`, `Cam_34`, `Cam_Side`) — verify clean quad loops, zero starburst poles (`>=7` edges on face), zero sliver triangles, zero unwelded seam creases, clean 3/4 cheek/jaw silhouette.
2. **EEVEE 2-Tone Cel Preview** under **3 sun angles** (front-left 3/4, side 90°, top-down gameplay angle `Cam_GameAngle`) — verify the shadow terminator wraps cleanly across the cheek/jaw like Genshin Impact with zero polygonal blotches, and verify hair + eye decals + mouth sit cleanly with zero clipping or z-fighting.

## 4. Unity Re-Import Checklist

1. Export `Niko_Body.fbx` with `mesh_smooth_type='FACE'`, custom normals preserved, and `add_leaf_bones=False`.
2. Ensure Unity `NikoAssetPostprocessor` / `Niko_Body.fbx.meta` uses **Normals: Import** (so custom Blender face normals are NOT overwritten by Unity's auto-recalculation!).
3. Run `powershell -ExecutionPolicy Bypass -File Tools\compile-check.ps1` after any C#/Editor script update, and inspect `Island.unity` / `MovementGym.unity` in Unity Play Mode.
