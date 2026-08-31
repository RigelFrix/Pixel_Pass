# Dev Log

Lightweight project-wide session log for humans + Cursor agents.

## Enable

**Tools → Dev Log → Enabled**

Optional: **Mirror Unity Console** (errors/warnings/logs also land in the file).

## Where it writes

`Logs/dev-session.log` (project root; already gitignored).

Agents should **read that file** when you say the effect broke — no Console paste required.

## Line format

```
2026-08-26 16:15:01.234 | F3799 | T43.043 | EVENT | ScreenImpact | Play | gen=6
```

Kinds: `EVENT` `ACTION` `INFO` `WARN` `UNITY` `BLOCK` + `===== SECTION =====`

## Code

```csharp
DevLog.Action("MySystem", "Jump", "height=2");
DevLog.Event("MySystem", "Landed");
DevLog.Section("BOSS PHASE 2");
```

When disabled, calls return immediately (no file I/O). Do not call from hot per-pixel/render loops every frame.
