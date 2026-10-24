# aihelper

A Windows desktop pet that guides you through tasks on your actual screen. Click the pet, ask for help, and it moves beside the next control with a short instruction. You perform every click; the pet observes, explains, points, and verifies.

- Stack: .NET 8, C#, WPF, Windows UI Automation, vision-capable AI model behind a replaceable interface.
- Plan and architecture: [docs/PLAN.md](docs/PLAN.md).
- Privacy: the screen is captured only during an active guidance session, a visible indicator shows when capture is on, and nothing is stored to disk by default.

## Run it

```
dotnet build DesktopPet.sln
dotnet run --project src/Pet.App
```

Click the pet, type a task such as "change my wallpaper" and press Enter. The pet reads the screen once, asks the
model for one step, glides beside the control, rings it and shows the instruction. Do the step yourself, then press
**Done** for the next one (or Skip, Back, It's not there). The pill at the top of the screen shows when the screen is
being read and where frames go.

- **With Claude (default):** set your Anthropic API key in the environment before starting the pet, for example
  `setx ANTHROPIC_API_KEY "<your key>"` and open a new terminal (or set it for the session with
  `$env:ANTHROPIC_API_KEY = "<your key>"` in PowerShell). The first session asks for consent before any screenshot is
  sent. The model id is `"AnthropicModel"` in `%LOCALAPPDATA%\aihelper\config.json` (default `claude-opus-5-5`).
- **Offline, no key:** set `"Provider": "Replay"` in `%LOCALAPPDATA%\aihelper\config.json`. The pet then replays the
  hand-written `tests/scenarios/wallpaper-replay` steps (Start → Settings → Personalization → Background) against
  your live screen, so you can try the whole loop without a network.

What is sent, when, and what is stored: [docs/PRIVACY.md](docs/PRIVACY.md). Prompts: [docs/PROMPTS.md](docs/PROMPTS.md).
Testing (including the `tools/Pet.PlanCli` artifact): [docs/TESTING.md](docs/TESTING.md).

## One step (M2)

- **Contract** (`src/Pet.Common/Reasoning`): the plan 5.2 step JSON, its schema, and `IVisionModel`.
- **Providers** (`src/Pet.Reasoning`): Anthropic (official .NET SDK, structured output, cached system prompt, one
  repair call) and Replay; `VisionModelRegistry` is the only place that knows the list.
- **Engine** (`src/Pet.Engine`): Planning → Locating → Moving → Waiting, with Clarifying, Confused and Paused; the
  `TargetResolver` never trusts a model's target (ids must exist, rects must be visible and at least 8 × 8 px,
  confidence below 0.6 asks instead of pointing). Capture is allowed only while Planning or Locating.
- **Placement** (`src/Pet.Common/Geometry/PlacementSolver.cs`): beside the target, never on it or the likely next
  controls; mini when nothing fits.
- **Shell** (`src/Pet.App`): animated pet mover, ring + arrow on the overlay, step card with Done / Skip / Back /
  It's not there and answer chips.

## Perception (M1)

The pet can also read the screen once on request, without a model (debug tools).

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
