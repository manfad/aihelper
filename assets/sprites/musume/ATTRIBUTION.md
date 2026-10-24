# Character art: "Claude-chan" (claude-musume)

- **Source:** https://github.com/Ancean/claude-musume, folder `buddy-art/`
- **Commit:** `18e6ef2b1bbfd64a5116385358948a3f5d166d73` (2026-10-23)
- **Author:** Ancean
- **Licence:** MIT, see [`LICENSE`](LICENSE) in this folder (copied unchanged from the source repository).

**Unofficial fan art.** This character is fan art of "Claude-chan" made by Ancean. It is not an official Anthropic
character, and neither the art nor this app is affiliated with or endorsed by Anthropic. "Claude" is a trademark of
Anthropic.

## Files taken

From `buddy-art/`:

| Here | In the source | Pose |
|---|---|---|
| `idle.png` | `idle.png` | resting |
| `blink.png` | `blink.png` | eyes closed, pairs with `idle.png` |
| `happy.png` | `happy.png` | happy |
| `happy_smile.png` | `happy_浅笑.png` (slight smile) | happy variant |
| `happy_wink.png` | `happy_眨眼.png` (wink) | happy variant |
| `happy_wink_book.png` | `happy_眨眼抱书.png` (wink, hugging the book) | happy variant |
| `worried.png` | `worried.png` | worried |
| `worried_sheepish.png` | `worried_赔笑.png` (apologetic smile) | worried variant |
| `working.png` | `working.png` | reading / working |
| `working_notes.png` | `working_写笔记.png` (writing notes) | working variant |
| `working_chin.png` | `working_托腮.png` (chin in hand) | working variant |
| `drag.png` | `drag.png` | being carried |
| `sleep.png` | `sleep.png` | dozing |
| `wave.png` | `wave.png` | waving (the raised hand is on the image's left) |
| `cheer.png` | `cheer.png` | cheering |
| `pout.png` | `pout.png` | pouting |
| `edge_left.png`, `edge_right.png`, `edge_top.png`, `edge_bottom.png` | same names | docking at a screen edge (not used by this app yet) |
| `anchors.json` | `anchors.json` | effect anchor points, percent of the sprite square |
| `weights.json` | `weights.json` | variant weights |
| `LICENSE` | `LICENSE` (repository root) | |

Not taken: the Python app (`buddy-pet/`), and `buddy-art/生图提示词.md`, the image-generation prompts. That file
documents how each pose was generated (character description, per-pose prompts, file naming), which is how a dedicated
pointing pose could be made later; see "Missing pose" below.

## Changes made here

- **File names:** variant names were translated to ASCII (table above) so the pack works on every file system and in
  every tool; the pose prefix and `name_description.png` convention are unchanged. `weights.json` uses the new keys and
  its note was translated.
- **Image processing** (once, with `tools/Pet.SpriteCli prepare assets/sprites/musume --max 448`, so the app does no
  image processing at runtime): the source images already have transparency, so no background was removed. The pose
  images were cropped to their common opaque box, squared with a 2 % margin, centred and bottom-aligned (the same
  framing as the source app's `art.py`, so `anchors.json` stays valid), and scaled from 1254 px to 448 px squares. 448
  px covers the large pet (176 DIP) up to 250 % display scaling and keeps the folder under 6 MB (the 1254 px originals
  total about 45 MB). The edge images were cropped to their own box at 224 px on the long side.
- **`anchors.json`:** added `"hand": [29, 63]`, the palm of the raised hand in `wave.png`, estimated by eye on the
  prepared 448 px image over a 5 % grid. The app uses `wave.png` for pointing, mirrored so the raised hand faces the
  target, and starts the overlay arrow at this anchor (mirrored with the pose). The other anchors are the source's values.

## Missing pose

There is no pointing pose in the set, so pointing uses `wave.png`. If a `pointing.png` (or `pointing_right.png` /
`pointing_left.png`, named for the side the hand is on) is added to this folder, the app uses it instead with no code
change; set `hand` in `anchors.json` to its hand.
