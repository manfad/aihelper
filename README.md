# aihelper

A Windows desktop pet that guides you through tasks on your actual screen. Click the pet, ask for help, and it moves beside the next control with a short instruction. You perform every click; the pet observes, explains, points, and verifies.

- Stack: .NET 8, C#, WPF, Windows UI Automation, vision-capable AI model behind a replaceable interface.
- Plan and architecture: [docs/PLAN.md](docs/PLAN.md).
- Privacy: the screen is captured only during an active guidance session, a visible indicator shows when capture is on, and nothing is stored to disk by default.

## Perception (M1)

The pet can read the screen once on request; there is no AI yet.

- **Scope:** the whole primary monitor, one picked window, or a drawn region, chosen from "Watching [Screen ▾]"
  in the chat bubble (session-only).
- **Pipeline** (`src/Pet.Perception`): EnumWindows in z-order → tiered UI Automation scan on a dedicated MTA
  thread (deep for the foreground and newly opened windows, shallow for the rest) → `ScreenModel`
  (`src/Pet.Common/Perception`, compact JSON per plan section 4.2) → scope and exclusion filtering → GDI capture of
  the scope area → excluded windows blacked out (`src/Pet.Privacy`).
- **Gate:** every capture and scan needs a permit from `CaptureGate`, which is open only during an active session or
  a user-triggered one-shot scan; Pause / Stop / Hide revoke it at once. See [docs/PRIVACY.md](docs/PRIVACY.md).
- **Try it:** type `/scan` (or `/scan 5` to open a menu first) in the bubble, or use "Scan now (debug)" in the pet's
  menu. The debug overlay draws every detected element; the step card shows counts and timings.
- **Artifact:** `tools/Pet.ScanCli` runs the same pipeline once and writes `model.json`, `frame.png` and a timing
  line. It captures your screen; see [docs/TESTING.md](docs/TESTING.md) before running it.

## Build

```
dotnet build
dotnet run --project src/Pet.App
```
