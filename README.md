# aihelper

A Windows desktop pet that guides you through tasks on your actual screen. Click the pet, ask for help, and it moves beside the next control with a short instruction. You perform every click; the pet observes, explains, points, and verifies.

- Stack: .NET 8, C#, WPF, Windows UI Automation, vision-capable AI model behind a replaceable interface.
- Plan and architecture: [docs/PLAN.md](docs/PLAN.md).
- Privacy: the screen is captured only during an active guidance session and only after you consent (cloud providers), a visible indicator shows when capture is on, every upload is recorded in a local audit log, and nothing captured is stored to disk by default.

## Run it

```
dotnet build DesktopPet.sln
dotnet run --project src/Pet.App
```

Click the pet, type a task such as "change my wallpaper" and press Enter. The pet reads the screen once, asks the
model for one step, glides beside the control, rings it and shows the instruction. Do the step yourself: the pet
notices, checks it and moves on to the next one (Done still works as a manual override, as do Skip, Back and It's not
there). The pill at the top of the screen shows when the screen is being read, when the pet is only watching locally,
and where frames go.

On first start a consent window explains what would be sent to the provider, when and where; nothing is captured
until you agree (or pick a provider that keeps everything on your computer).

### Choose a provider

Open **Settings** (right-click the pet, the tray menu, or type `/settings` in the bubble) → **Provider**, pick one,
fill in its fields and press **Apply**. Provider changes apply to the next session. **Test connection** sends one
tiny text-only request (no screenshot) so you can check the setup.

- **Claude (default):** paste your Anthropic API key and press **Save key**. It is stored encrypted (Windows DPAPI)
  for your Windows user only and never shown again: the box stays empty by design, and the line under it says
  "Saved key ends in ••••abcd", "Using ANTHROPIC_API_KEY from the environment" or "No key". **Clear saved key**
  removes it. Alternatively set the environment variable before starting the pet, for example
  `setx ANTHROPIC_API_KEY "<your key>"` and open a new terminal; a saved key takes precedence.
  - **Model:** a picker with a rough cost per guided step (about 5,000 input and 300 output tokens per plan call).
    The default is **Sonnet 5.5** (`claude-sonnet-5-5`, about $0.013 per step); **Opus 5.5** (`claude-opus-5-5`) is
    about twice that, **Haiku 5.5** (`claude-haiku-5-5`) about a twentieth but may point less precisely. **Other…**
    takes any model id. A config still on the old default (Opus) is switched to Sonnet once, and Settings says so.
    Calls use server-side refusal fallback on the models that support it (Opus 5.x, Sonnet 5.5, Fable); Haiku and other
    ids are sent without it. The pill shows the model: "Cloud (Anthropic · Sonnet 5.5)".
- **A local model (OpenAI-compatible):** run a vision model in a local server and point the pet at it; frames then
  never leave your computer and no consent is needed (the pill reads "Local (<model>)").
  - LM Studio: load a vision model, start the server (Developer tab), then endpoint `http://localhost:1234` and the
    model id LM Studio shows (for example `qwen2.5-vl-7b-instruct`).
  - Ollama: `ollama pull qwen2.5vl` (or another vision model), then endpoint `http://localhost:11434` and model id
    `qwen2.5vl`.
  - If the server rejects structured output, untick "Server supports JSON-schema output"; the schema is then
    described in the prompt instead. A key is optional (Save key, or `OPENAI_API_KEY`).
  - Any other OpenAI-compatible endpoint works too; it counts as a cloud destination and asks for consent first.
- **Offline demo, no key:** pick **Replay**. The pet replays the hand-written `tests/scenarios/wallpaper-replay` steps
  (Start → Settings → Personalization → Background → pick a picture) against your live screen.

The same settings live in `%LOCALAPPDATA%\aihelper\config.json` (keys only as encrypted blobs), so
`"Provider": "Replay"` there still works. `/privacy` in the bubble prints what is sent, where, and what is kept.

### Trust and settings (M5)

- **Privacy controls** (Settings → Privacy): consent review, the exclusion list, opt-in redaction (blur edit boxes and
  e-mail / phone / card numbers before upload), debug-frame storage and the **audit log**
  (`%LOCALAPPDATA%\aihelper\audit.jsonl`, one line per upload with sizes, never content). Password fields and
  excluded apps pause the pet by themselves.
- **Training screenshots** (Settings → Privacy, off by default): each step the pet points at is saved with her, the
  ring and the arrow in the picture to `%LOCALAPPDATA%\aihelper\training\<session>\step-NN.png`, beside
  `step-NN.json` (task, step, target and pet rectangles, and whether it was verified, skipped, "not there" or
  replaced). Excluded apps stay blacked out; nothing is uploaded.
- **Hotkeys** (Settings → Hotkeys): `Ctrl+Alt+P` show/hide and focus the input, `Ctrl+Alt+Space` pause/resume,
  `Ctrl+Alt+Esc` stop; all re-assignable, conflicts reported.
- **Pet** (Settings → Pet): character, size S / M / L (96 / 128 / 176 DIP), movement speed, preferred side,
  always-on-top, click-through, and per-character options (see "Customization" below).
- **Appearance** (Settings → Appearance): the colour theme, live, and the theme editor (see "Themes" below).

## Character (M6)

The pet is **Claude-chan**, fan art by **Ancean** from [claude-musume](https://github.com/Ancean/claude-musume)
(MIT, see `assets/sprites/musume/LICENSE` and [`ATTRIBUTION.md`](assets/sprites/musume/ATTRIBUTION.md)). It is
unofficial fan art: neither the art nor this app is affiliated with or endorsed by Anthropic, and "Claude" is a
trademark of Anthropic. The original vector figure stays selectable as **Placeholder** (Settings → Pet → Character).

**Tinker Bell** is the second built-in character: the fairy from J. M. Barrie's *Peter Pan* (public domain) in this
project's own design, original art generated by `Pet.SpriteCli draw tinkerbell` (the drawing is code in
`tools/Pet.SpriteCli/Art/`; see [`ATTRIBUTION.md`](assets/sprites/tinkerbell/ATTRIBUTION.md)). Select her in Settings →
Pet → Character; she brings her own theme, **tinkerbell (pack)** (leaf green and gold on ivory), offered by Use its
theme. She has a real pointing pose, so the arrow starts at her fingertip.

- Every animation state has a pose: idle (blinking), listening (happy), thinking (reading, with a think bubble),
  moving (being carried), pointing (waving, mirrored so the raised hand faces the target; the set has no pointing pose
  yet), celebrate (cheer with two hops), confused (worried, sweat drop and "?"), paused (dozing, floating Z) and a pout
  when clicked five times in three seconds. Hover gives a happy look, a click a squash and a heart, a drag leans with
  the speed, a drop settles.
- The pet's own lines are short and only answer something that happened (a step verified, the route changed, a
  pause); the model's words follow the pet's preface and are never replaced. Idle chatter is off by default.
- **Add a character:** put a folder under `assets/sprites/<name>/` with at least `idle.png` (square PNGs with
  transparency; poses `idle blink happy worried working drag sleep wave cheer pout pointing`, variants as
  `pose_description.png`, optional `weights.json` and `anchors.json` with `cheekL cheekR sweat mark think heart hand`
  in percent). Run `dotnet run --project tools/Pet.SpriteCli -- prepare assets/sprites/<name> --max 448` once if the
  images are large, have a white background or differ in size, then `check` and `sheet` (below). It appears in
  Settings → Pet → Character; missing poses fall back (drag → idle tilted, sleep → blink, wave / cheer → happy, pout →
  worried, pointing → wave).
- **Artifact:** `dotnet run --project tools/Pet.SpriteCli -- check assets/sprites/musume` validates a pack and prints
  how each state is drawn; `… sheet assets/sprites/musume --out <png>` renders every state as the app draws it (no
  window). Both accept `Placeholder`. `… draw tinkerbell --out assets/sprites/tinkerbell [--size <px>]` regenerates a
  character whose art is code (its images, `anchors.json` and `weights.json`). See [docs/TESTING.md](docs/TESTING.md).

## Chat

The pet is a companion first. With no task running, what you type in the bubble is a chat: ask anything (a fact, a
poem, a recipe, some maths, a bit of code) and the answer appears in the chat card, with Copy beside each reply. No
screenshot is taken for a chat; only the conversation goes to the provider. When you ask for help doing something on
this computer ("help me uninstall Warp", "how do I change my wallpaper"), the pet says so and starts screen guidance by
itself, and only then does it look at the screen. "Play some lofi" starts the music (below). `/task <text>` still
starts guidance directly.

The conversation is kept until you press New chat (or type `/new`): its last 60 lines are saved locally in
`%LOCALAPPDATA%\aihelper\chat.json`, and the last 20 go with each message so a long chat stays cheap. Chat works with
the Anthropic and OpenAI-compatible providers; with Replay, typing starts guidance as before.

## Music

Type `/play <song, artist or link>` in the bubble: the pet finds it on YouTube and plays the audio, with a now-playing
card beside the step card (Pause, Next, Open on YouTube, Stop) and a little bob while it plays. A search queues its ten
results, so Next plays another; a playlist link queues up to 50 tracks; live streams are skipped. `/play` or `/pause`
alone pauses and carries on, `/next` skips, `/quiet` stops; the pet and tray menus offer Pause and Stop while music is
on. Music runs beside a guidance session and never touches it.

It uses [yt-dlp](https://github.com/yt-dlp/yt-dlp). The first `/play` asks once, then downloads `yt-dlp.exe` from
its official GitHub release, checks it against the release's SHA2-256SUMS and keeps it in
`%LOCALAPPDATA%\aihelper\tools`; it updates itself (`yt-dlp -U`) at most once a week, and once more whenever a lookup
fails. The audio streams through Windows' own media player (AAC, so no ffmpeg); a track that will not stream is saved
to `%TEMP%\aihelper-music` and played from there, and that folder is emptied on Stop and on exit. Using yt-dlp with
YouTube is against YouTube's terms of service: it is meant for personal use.

## Themes

Every colour, corner radius, font and shadow in the app comes from a **theme**, switched live in Settings →
**Appearance**. The default is **musume**: warm orange from Claude-chan's hair, cream surfaces from her dress, near-black
ink from her bows. Built in: `musume`, `musume-dark`, `purple` (the colours before themes), `ocean`, `graphite` and
`high-contrast` (black / white / yellow). "Follow Windows light / dark mode" picks `musume` or `musume-dark` from the
Windows app mode and switches when you change it.

- **File format:** one flat JSON object of tokens. Colours are `"#RRGGBB"` or `"#AARRGGBB"` strings: `accent` (filled
  buttons, badge, tray icon, capture dot), `accentStrong` (accent text and focus outlines), `accentSoft` (hover and
  selection), `onAccent` (text on the accent), `canvas` (settings and consent windows), `surface` (the bubble), `panel`
  (plain buttons), `field` (text boxes, drop-downs), `ink`, `muted`, `faint`, `border`, `danger`, `warning`, `success`
  (errors and step risk), `ring`, `arrow` and `highlightFill` (the on-screen ring, the arrow from the pet's hand, the
  fill inside the ring). Then `radius` (0–24 DIP), `fontFamily`, `fontSize` (10–18 DIP), `shadowOpacity` (0–0.6) and
  `scheme` (`light` or `dark`). Optional `name` and `description`; keys starting with `_` are notes.
  ```json
  { "scheme": "light", "accent": "#F08C4E", "onAccent": "#2A170C", "ink": "#231A16", "radius": 12 }
  ```
  A missing token takes the value of `musume` (or `musume-dark` for a dark scheme), so a theme can be just the
  colours you change. A bad hex value, an out-of-range number or an unknown key is repaired and reported; a file that
  cannot be used at all (unreadable, over 64 KB, not a JSON object) falls back to `musume` with a notice in the bubble.
- **Folders:** built-in themes ship in `<app>\assets\themes\` (from `assets/themes/`, read-only); yours live in
  `%LOCALAPPDATA%\aihelper\themes\` (Appearance → Open themes folder). A theme's name is its file name; a theme of yours
  with a built-in's name replaces it (listed as "(edited)") until **Reset to built-in**. A sprite pack folder may
  carry a `theme.json`, listed as "<pack> (pack)".
- **Make one:** pick the closest theme, edit it in Appearance (one row per token: swatch, hex box and colour picker;
  sliders for radius, font size and shadow; font and scheme drop-downs), press **Apply** to see it in the app and
  **Save** (built-in themes **Save as…** a new name). **Duplicate**, **Import…** (checked, then copied into your
  folder), **Export…** and **Delete** do what they say. Ink on surface below WCAG 4.5:1 shows a readability warning; the
  theme still applies.
- **Artifact:** `dotnet run --project tools/Pet.SpriteCli -- theme-sheet assets/themes/musume.json --out <png>`
  renders the Appearance preview of a theme (bubble, step card, buttons, field, risk colours, ring and arrow) with its
  readability checks and every token, without a window.

## Customization

- **Characters:** Settings → Pet → **Import pack…** checks a folder (`idle.png` required, every image decodes, at most
  64 MB / 400 files, `pack.json` and `theme.json` read) and copies its images, JSON and licence files into
  `%LOCALAPPDATA%\aihelper\sprites\<name>\`; **Open packs folder** shows that folder (a folder dropped there by hand
  works too) and **Remove** deletes an imported pack. Built-in packs stay in `<app>\assets\sprites\`.
- **Per-character options** (Settings → Pet → This character), kept for each pack separately: blinking (slow /
  normal / fast), how often a pose variant changes (5–300 s), a heart on click, the pout after five quick clicks, the
  happy look on hover, idle chatter and how often (5–240 min), and which side the hand is on in the pointing art
  (when the pet points the wrong way). **Use the pack's defaults** forgets your choices for that pack.
- **`pack.json`** (optional, in the pack folder) gives a pack's defaults and the theme it suggests (Settings → Pet
  then offers **Use its theme**):
  ```json
  { "theme": "musume", "defaults": { "blinkRate": "Slow", "variantSeconds": 45, "heartsOnClick": true,
    "poutOnClicks": true, "hoverReaction": true, "idleChatter": false, "chatterMinutes": 20, "pointingHand": "Auto" } }
  ```
  Your choices in Settings win over the pack's, the pack's over the app's. `Pet.SpriteCli check <pack>` validates
  `pack.json` and `theme.json` too.

What is sent, when, and what is stored: [docs/PRIVACY.md](docs/PRIVACY.md). Prompts: [docs/PROMPTS.md](docs/PROMPTS.md).
Testing (including the M5 checklist and the `tools/Pet.PlanCli` artifact): [docs/TESTING.md](docs/TESTING.md).

## Resilience (M4)

- **Perception fallbacks** (`src/Pet.Perception`): local OCR (`Ocr/`) names unlabelled controls, finds text targets UI
  Automation misses and decides `text_present`; elevated windows and the secure desktop are detected and explained;
  capture is DXGI desktop duplication with a GDI fallback (`Capture/ScreenCaptures.cs`), and change detection prefers
  DXGI's dirty rectangles.
- **Engine** (`src/Pet.Engine`): one model call with a close-up before asking you to choose between candidates, dialog
  close-ups for verification, placement that avoids dense text, the real scroll bar for scrolled targets, and a
  question before widening a window or region scope. Type `/task <text>` in the bubble to start a new task mid-session.
- **Artifact:** `dotnet run --project tools/Pet.EvalCli -- --out <folder>` scores the loop offline over
  `tests/scenarios` (target accuracy, clarify rate, placement validity); `Pet.EvalCli record --name <scenario>` turns a
  recorded run into a scenario. See [docs/TESTING.md](docs/TESTING.md).

## The loop (M3)

- **Sensors** (`src/Pet.Engine/IScreenEvents.cs`, adapted in `src/Pet.App/Guidance/ScreenEvents.cs`): WinEvent hooks
  and a local change detector (`src/Pet.Perception/Change`: a 64 × 36 grey sample every 300 ms, hashed, never sent or
  stored), running only while the pet waits for you; Pause stops both at once.
- **Verification** (`src/Pet.Engine/GuidanceEngine.Verify.cs`): a window, menu or screen change starts a short burst of
  observations; the step's expected checks are evaluated on the device first (`src/Pet.Engine/Verification`), and
  only if they cannot decide and the screen changed is the model asked (`IVisionModel.VerifyAsync`: verified, not yet,
  off route with a new step, or a dialog to handle).
- **Resilience without a model call** (`src/Pet.Engine/GuidanceEngine.Watch.cs`): the pet and ring follow a moved
  window, "Scroll until you see …" for a scrolled-away target, "Restore it and I'll continue" for a minimized one, and
  a gentle nudge after 20 quiet seconds.
- **Artifact:** with "Save debug frames" on, each session writes a JSON-lines transcript to
  `%LOCALAPPDATA%\aihelper\sessions`; `tools/Pet.PlanCli --verify <step.json>` checks one step against the screen. See
  [docs/TESTING.md](docs/TESTING.md).

## One step (M2)

- **Contract** (`src/Pet.Common/Reasoning`): the plan 5.2 step JSON, its schema, and `IVisionModel`.
- **Providers** (`src/Pet.Reasoning`): Anthropic (official .NET SDK, structured output, cached system prompt, one
  repair call) and Replay; `VisionModelRegistry` is the only place that knows the list.
- **Engine** (`src/Pet.Engine`): Planning → Locating → Moving → Waiting, with Clarifying, Confused and Paused; the
  `TargetResolver` never trusts a model's target (ids must exist, rects must be visible and at least 8 × 8 px,
  confidence below 0.6 asks instead of pointing). Capture is allowed only while Planning or Locating (M3 adds
  Verifying, and local-only sampling while Waiting).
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
