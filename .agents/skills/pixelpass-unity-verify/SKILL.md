---
name: pixelpass-unity-verify
description: >-
  Verifies C# compilation, DevLog Play Mode telemetry, Unity Test Framework
  checks, and core-memory updates in Pixel_Pass. Use after any C# script edit,
  before declaring a feature or bugfix complete, or whenever debugging Play Mode
  issues reported by the user.
---

# PixelPass Unity Verification & Debugging Runbook

Structured verification loop for `Pixel_Pass` (Unity 6000.3.10f1). Replaces guesswork and Console pastebacks with deterministic compile checks, `DevLog` telemetry, and numeric invariants.

## 1. Mandatory Offline C# Compile Check

Run after **every** C# edit (runtime or editor) from the repo root in PowerShell (`;` not `&&`):

```powershell
powershell -ExecutionPolicy Bypass -File Tools\compile-check.ps1
```

- Compiles `Assembly-CSharp` and `Assembly-CSharp-Editor` with Unity's bundled Roslyn (`csc.dll`), reading references and `#define`s from the generated `.csproj` files and globbing live `.cs` sources under `Assets/`.
- Exit code `0` with both `Assembly-CSharp-check OK` and `Assembly-CSharp-Editor-check OK` is required before concluding a code edit.
- If a new Unity package or `.asmdef` was added and Roslyn cannot find a type, tell the user to focus Unity once so `.csproj` regenerates, then re-run `compile-check.ps1`.

## 2. Play Mode Debugging via `DevLog` (Never Ask for Console Pastes First)

Read `.cursor/rules/dev-log.mdc`:

1. Read `Logs/dev-session.log` directly when investigating Play Mode bugs, unexpected animation transitions, Screen Impact issues, or input timing problems.
2. Enable in Unity via **Tools → Dev Log → Enabled** (plus optional **Mirror Unity Console**).
3. For Screen Impact issues, have the user press **H** (`ScreenImpactDiagnostics.LogReport`), which dumps full state, active curves, scene bindings, and renderer feature status into `Logs/dev-session.log`.
4. Instrument tricky state machines (gait transitions, 180° W↔S key-release gaps, ledge probe decisions, climb exits, wardrobe cape swaps) with structured `DevLog` calls:
   ```csharp
   DevLog.Action("Climb", "StartClimbUp", $"wallH={wallHeight:F2} entryNorm={entryNorm:F2}");
   DevLog.Event("Wardrobe", "StripCape", $"remainingBones={boneCount}");
   ```
   `DevLog` is a zero-I/O no-op when disabled; do not call it inside per-pixel or tight inner bone loops unless gated behind a debug toggle.

## 3. Numeric & Automated Verification Discipline

Mirror `RigelFrix.github.io`'s verifier rigor inside Unity (`com.unity.test-framework` `1.7.0` is installed):

- **EditMode tests (`Assets/Tests/EditMode/`):** Pure math & invariant checks — coordinate conversions (`RigelFrix` JSON -> Unity `.anim`), `yawCurve` monotonicity & leftover hip twist range, direction classifier (`direct-180` vs `arc`), ballistic apex clearance math, short-wall threshold (`topY - baseY < lipOffsetY + 0.02`), and wardrobe bone-identity checks.
- **PlayMode / Movement Gym telemetry probes:** Measure and assert concrete numbers instead of eyeballing screenshots:
  - **Locomotion & 180° turn:** Clip wall duration matches authored duration; end root yaw error `< 0.5°`; per-frame hip heading step across handoff `<= 4°`; planted-foot drift matches source; both `W↔S` (with `0–140 ms` release gaps) and `A↔D` (overlapped) trigger cleanly.
  - **Jump & landings:** Real root Y arc (no double-lift); `120 ms` coyote time; `jump` and `jump-big` share identical height & distance; `medium-land` / `hard-land` thresholds match config; zero delayed jump firing after landing/stagger.
  - **Ledge hanging, vaulting & gated wall climbing:** Default `enableClimbing = false`: `1.90–2.60 m` ledges grab, settle into stable `ClimbHang`, shimmy left/right, pull up onto the deck on `Space` or toward-ledge input (exiting at slower Jog for gradual Jog→Run→Evolved acceleration), jump off on `pull-away + Space`, and drop safely on `R`/`X` (never entering 4-way wall climbing); `0.42–1.05 m` blocks vault via `LedgeVaultController`; short walls (`< lipOffsetY + 0.02`) never force floating overhead hang. When `enableClimbing = true` (`ClimbTraversalController`), tall cliffs enable 4-way wall climbing and short walls route to height/toe-matched `climb-up`.
  - **Wardrobe mid-climb:** Strip to Base Body, re-equip, and replace cape mid-climb -> drop -> land with 0 NullReferenceExceptions.
  - **Camera & facing:** Idle keeps last heading; empty MMB rotates Niko + camera behind clicked ray with `0` translation; mouse peek recenters on UI hover/orbit/focus loss; `PixelPerfectGrid` stays sole owner of `orthographicSize`.

## 4. Honesty & Reporting Rules

- Never claim a Play Mode / visual behavior is "verified" if only `Tools\compile-check.ps1` ran — explicitly distinguish **compile-verified** vs **EditMode/PlayMode-verified** vs **needs user eye-check in Unity**.
- Numeric telemetry does not replace watching animation weight and silhouettes in Unity Play Mode.

## 5. Memory Maintenance

When a milestone, architecture change, or newly verified subsystem lands:
1. Patch only the affected bullet/row in `.agents/rules/core-memory.md` (single canonical core memory, under ~85 lines) when a lasting architectural change lands.
2. Move verbose specs/tables into `Docs/migration-reference.md` or `Docs/pixelpass-architecture.md`.
3. Never leave stale "not implemented" notes after shipping a feature, and never append chronological changelog bloat to core memory.
