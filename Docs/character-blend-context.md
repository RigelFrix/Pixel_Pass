# Character & Blender Pipeline Context (Niko, BaseFemale & Miorine)

- **Updated:** 2026-12-07
- **Blender Version:** Blender `5.2.3 LTS` (`C:\Program Files\Blender Foundation\Blender 5.2\blender.exe`)
- **Unity Version:** Unity `6000.3.10f1` (URP `17.5.0`, `Stylized/Character Lit` shader)
- **Companion Skill:** `.agents/skills/blender-cel-character/SKILL.md`

This document preserves the full `.blend` file inventory, design history, topology/shader specs, export workflows, and hard-won pitfalls accumulated across all character-modeling conversations so the next AI agent can resume cleanly without rediscovering or breaking prior work.

---

## 1. Blender File Inventory & Ownership Rules

### Committed Master Source `.blend` Files (Tracked in `main`)
| File | Size | Purpose & Contents | Unity Export Target |
| --- | --- | --- | --- |
| `Art/Niko/Niko_Source.blend` | ~2.6 MB | **Authoritative editable master for Niko.** Contains 168-bone Mixamo Control Rig (`Armature`), `Niko_Body` (`2,311v`), `Niko_Head` (`814v / 754f`, `15` Shape Keys, continuous zero-split cel normals), `Niko_Hair_Ref` (visual reference only, excluded from body FBX export), packed harmonized textures (`Body_low-poly-humanoid-v5-clean-texture.jpg`, `Niko_Face_Albedo.png`), and `Niko_Head_PreMasculine_Backup` in `00_Reference_Original`. | `Assets/Characters/Niko/Models/Niko_Body.fbx` via `Tools/export-niko-from-blend.py` |
| `Art/Characters/BaseFemale_Source.blend` | ~5.5 MB | **Authoritative editable master for BaseFemale.** Contains 170-bone Niko-parity Mixamo Control Rig (`68 CTRL + 65 DEF + 35 MCH + 2 FACE`), `BaseFemale_Body` (`2,360v / 3,174f`), `BaseFemale_Head` (`955v / 868f`, `14` Shape Keys), and recoverable original backup in `00_Reference_Original`. | `Assets/Characters/BaseFemale/Models/BaseFemale.fbx` via `Tools/export-basefemale-to-unity.py` |

### Read-Only Reference `.blend` Files (External / Local — NEVER Overwrite)
- `Downloads/niko-anim.blend` — Original Niko Mixamo Control Rig, authoritative outer skull/jawline silhouette hull, and source of the low-poly 5-toe foot geometry adapted onto BaseFemale.
- `mio mio booth.blend` — Miorine anime character reference (facial construction, eye containment, slender neck proportion). Imported as a read-only visual benchmark in `Assets/Characters/Miorine/` (`Miorine.fbx`, `Miorine_Sample.prefab`, `MiorineSampleSetupTool.cs`, placed in `MovementGym.unity`).
- `Downloads/Anime+Girl+Kawaii.blend` — Torso/limb proportion reference used while sculpting `BaseFemale_Body`.
- `Downloads/Niko_Source suggestion.blend` — User's lower-face proportion reference (`207` lower-face/jaw/chin/mouth-cavity verts lifted `+0.00..+6.51 mm` in `+Z`, reducing head height `0.2051 m → 0.1992 m`). Integrated into `Art/Niko/Niko_Source.blend` (Stage S); keep original suggestion file untouched.

> **Preservation Rule:** Always work on a copy or back up `Art/Niko/Niko_Source.blend` and `Art/Characters/BaseFemale_Source.blend` before destructive topology edits. Never overwrite external reference `.blend` files. Blender autosave `*.blend1` files are gitignored.

---

## 2. Niko Character Architecture (`Art/Niko/Niko_Source.blend`)

### Final Verified Specifications (Through Stage S)
- **Head Silhouette & Proportions (`Niko_Head`: `814v / 754f`):**
  - Outer skull, forehead, side profile, cheeks, chin, and jawline conform to `niko-anim.blend`'s symmetrized silhouette hull (`skull W=0.179 m, ear-to-ear W=0.210 m, D=0.194 m`) combined with the user's `-5.9 mm` lower-face height refinement (`Z=[0.7814..0.9806], H=0.1992 m`), fitting `Niko_Hair_Ref` cleanly with zero clipping.
  - Jawline and nose-side quads planarized (`f78` warp `76.2°→19.3°`, nose-side warp `51.0°→19.6°`).
  - **Custom Cel Normals:** Continuous per-vertex blended spherical/geometric normals across `COMP_MAIN` (`0.0000°` max split normal in exported FBX — eliminates Unity sawtooth cel shadow breaks along the jawline).
- **Masculine Anime Eyes, Eyelashes & Zero-Bleed Sclera (Updated Stage U):**
  - Enlarged, sleek shounen almond eye aperture (`W = 33.60 mm, H = 24.13 mm`, aspect ratio `1.39` vs old baby-round `1.24`), larger rounded-oval sapphire-blue 3D iris/pupil/highlight layers (`1.12×` W / `1.09×` H, top ~14% tucked cleanly beneath the upper lid for a confident, less kid-like anime gaze), sleeker lowered brow framing (`-1.3 mm` Z, `1.07×` W), and pure white sclera (`Col 3` of `Niko_Face_Albedo.png`).
  - Understated masculine crescent upper eyelashes (`C3/C4`, `42v` each, refined sleek upper arch + subtle horizontal outer taper) + single subtle warm peach-brown double-eyelid fold (`C6/C7`, `UV = (0.062, 0.435)`). Jagged crossing crease spikes (`C23/24`) and floating eyelid skin patches (`C26/27`) deleted.
  - **Zero-Intersection Sclera Containment (verified via BVH & live Blender MCP):** Outer eye rim, mid sclera ring, back sclera cap, and iris layers recessed cleanly inside the enlarged eye aperture; upper rim verts constrained `+0.35 mm` above paired lower rim verts during blinks/smiles (and left specular highlight `C16` synced). Verified **`0` sclera-vs-skin BVH hits** across all 7 eye states (`REST`, `blink_L`, `blink_R`, `eye_close`, `eye_smile_L`, `eye_smile_R`, `eye_wide`) and **`0` iris-vs-skin hits** across `±12°` H / `±8°` V simulated gaze rotation.
- **Nose & Mouth (Updated Stage T):**
  - Balanced male anime nose profile: tip shortened `6.8 mm` (`Y = -0.1036 → -0.0968`), bridge smoothed, old floating degenerate artifacts removed and replaced with clean, flush anime nose artwork modeled after `BaseFemale_Head`: a 9-vertex edge-faded rosy-peach nose-bridge blush cap (`4` quads, smoothly fading into nose skin with zero hard diamond edge) and a 5-vertex flush warm-umber anime nose-tip shadow wedge (`4` clean tris, `0` protrusion in side profile, `Color.alpha = 0.0`).
  - **Facial Texture Gradients (`Niko_Face_Albedo.png`):** Col 0 (`U = 0.000..0.125`, `V = 0.000..0.495`) hosts a 2D smooth skin/warm-blush/shade gradient (`U ≤ 0.045, V ≤ 0.175` stays exact neutral `RGB 252, 200, 175` for seamless jaw/neck/body continuity; `U → 0.120` adds subtle warm peach blush across nose bridge and mid-cheeks). Unused Col 1 bottom (`U = 0.135..0.240`, `V = 0.030..0.260`) stores the warm dark-umber nose-tip gradient (`RGB 92, 54, 48 → 153, 99, 85`).
  - Flush male anime upper lip profile revealing `4/4` continuous front-facing warm dark-sienna smile-line faces (`ny = [-0.951, -0.841]`), backed by 3D mouth interior/teeth/tongue.
  - **`15` Working Shape Keys:** `Basis`, `blink_L`, `blink_R`, `eye_smile_L`, `eye_smile_R`, `lip_a`, `jaw_open_wide`, `mouth_smile`, `mouth_narrow`, `eye_size`, `eye_wide`, `brow_down`, `brow_sad`, `brow_up`, `eye_close` (`Niko_Head`: `828v / 762f`).
- **Neck Geometry & Skinning (`Niko_Body`: `2,311v`):**
  - `77` neck vertices reshaped (removed front throat shelf and boxy back nape), `73` vertices reweighted monotonically `Spine2 → Neck → Head`, smooth cylindrical custom normals baked, seating seamlessly inside `Niko_Head`.
- **Unified Skin Tone & Unity Shader Parity:**
  - `Assets/Characters/Niko/Textures/Body_low-poly-humanoid-v5-clean-texture.jpg`: `89.1%` skin pixels harmonized to luminous anime peach **`RGB(252, 200, 175)`** retaining ~28% warm anatomical shading; dark charcoal shorts untouched.
  - `Assets/Characters/Niko/Textures/Niko_Face_Albedo.png`: Col-0 skin matched 1:1 to **`RGB(252, 200, 175)`**.
  - **Unity Material Parity:** Both `Assets/Characters/Niko/Materials/Niko_Body.mat` and `Assets/Characters/Niko/Materials/Niko_Face.mat` set `_IsFace: 1` (enforced by `RigelFrixSetupTool.cs`, `isFace: true`) so `Stylized/Character Lit` applies identical shadow-floor lift (`+faceLift`) and peach SSS (`_FaceSssColor`) across head, neck, collarbone, and body under every weather preset.
  - **Outline Mask:** `Niko_Head`'s `'Color'.alpha = 0.0` masks out outlines on eyes, eye sockets, mouth, and inner front face (`0` leaks verified in exported FBX).

### `Niko_Face_Albedo.png` UV Atlas Warning
- **Col 0 (`U = 0.000..0.125`, `V = 0.000..0.495`):** Base anime skin + soft shadow gradient (`V = 0.435` used for delicate eyelid crease).
- **Col 3 (`U = 0.375..0.500`, `V = 0.500..0.768`):** **EYE SCLERA (PURE WHITE)** — **NEVER overwrite Col 3 with skin or blush!**
- **Mouth Smile Line:** `UV ≈ (0.490, 0.875)` warm dark sienna.

---

## 3. BaseFemale & Miorine Architecture (`Art/Characters/BaseFemale_Source.blend`)

- **BaseFemale (`1.5212 m`, identity `(1,1,1)` transforms):**
  - `BaseFemale_Head` (`955v / 868f`, `14` working Shape Keys): Preserves Miorine's untouched anime face (`779` locked facial/detail/Shape-Key vertices at `0.000 m` drift, custom face normals, cheek blush, mouth interior) fused with a Niko-matched rounded all-quad cranium dome and unified luminous Col-0 skin UV (`V = 0.152..0.190`).
  - `BaseFemale_Body` (`2,360v / 3,174f`, `0` holes/non-manifold/ngons, `0.000000 m` X-symmetry): 24-column Kawaii-inspired torso, slender Miorine-proportioned 16-vert neck (`W = 0.052 m`, anchored into skull at `Z = 1.338 m`), 12-sided arms, 14-sided legs with extra upper-thigh bend loop, and **Niko's adapted low-poly 5-toe feet** (`W = 0.0768 m, L = 0.1914 m`, welded via 14-quad ankle bridges).
  - **Rig Parity:** Exact `niko-anim.blend` 170-bone Mixamo Control Rig (`68 CTRL + 65 DEF mixamorig:* + 35 MCH + 2 FACE eye.L/R`, `100` IK/FK drivers, `0.0°` leg IK error, smoothed diagonal hip-crease weights).
  - **Unity Export:** `Tools/export-basefemale-to-unity.py` → `Assets/Characters/BaseFemale/Models/BaseFemale.fbx` (`67` deform bones, soles at `Z = 0`, Unity Humanoid `Avatar.isValid && isHuman == true`, `54/54` bones + `13` BlendShapes), auto-wired into `Assets/Scenes/MovementGym.unity` via `BaseFemaleSampleSetupTool.cs`.
- **Miorine Sample (`Assets/Characters/Miorine/`):** Read-only reference actor (`Miorine.fbx`, `Miorine_Sample.prefab`, `MiorineSampleSetupTool.cs`) placed in `MovementGym.unity` alongside BaseFemale and Niko for side-by-side in-game visual parity checks.

---

## 4. Export & Verification Commands

```powershell
# Re-export Niko_Body.fbx from Art/Niko/Niko_Source.blend (65 deform bones, 2.114 m, soles Z=0)
& "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --python "Tools\export-niko-from-blend.py"

# Re-export BaseFemale.fbx from Art/Characters/BaseFemale_Source.blend (67 deform bones, soles Z=0)
& "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --python "Tools\export-basefemale-to-unity.py"

# Mandatory C# compile verification after any script edit
powershell -ExecutionPolicy Bypass -File Tools\compile-check.ps1
```

---

## 5. Critical Pitfalls Learned (Do Not Repeat)
1. **Shape Key Editing Order in Blender:** Calling `bm.to_mesh()` before `shape_key_clear()` corrupts `Basis`. Always snapshot `Basis` + per-key deltas (and use a BMesh `int` `old_idx` layer if deleting vertices), call `shape_key_clear()`, write clean `Basis` via `bm.to_mesh()`, then rebuild all Shape Keys.
2. **Non-Manifold Smile Faces:** Never run blind `bmesh.ops.recalc_face_normals()` on `Niko_Head` — it flips the front-facing smile-line quads inward. Use `bm.normal_update()` and verify `ny < -0.80` on the 4 front smile faces.
3. **Custom Split Normals on Jawline:** Binary per-polygon flags (e.g. `is_underjaw`) create `36°+` split-normal seams that render as harsh sawtooth cel shadows in Unity. Always compute a single continuous per-vertex normal across `COMP_MAIN` (`0.000°` split).
4. **Packed Image Reloading in Blender:** Calling `im.reload()` on a packed image reloads from the internal packed buffer, not disk. Always `im.unpack(method='REMOVE')` or load fresh with `bpy.data.images.load(path, check_existing=False)` before re-packing.
5. **Blender 5.2 API:** `bmesh.ops.symmetrize` requires `direction='X'` (not `'POSITIVE_X'`).
6. **Head/Body Shading Parity in Unity:** Keep `_IsFace: 1` on `Niko_Body.mat` (and `isFace: true` in `RigelFrixSetupTool.cs`); setting `_IsFace: 0` drops the body's shadow floor by `~0.077` relative to `Niko_Head`, causing a visible neck seam under Unity lighting.
