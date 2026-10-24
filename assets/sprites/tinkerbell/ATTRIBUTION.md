# Character art: Tinker Bell

- **Art:** original, drawn in code for this project by `Pet.SpriteCli draw tinkerbell`
  (`tools/Pet.SpriteCli/Art/TinkerBell.cs`). No image, model or outside artwork was used.
- **Character:** Tinker Bell is a character from J. M. Barrie's *Peter Pan* (the 1904 play and the 1911 novel *Peter
  and Wendy*), which is in the public domain.
- **Design:** this fairy's design (a chibi figure with golden hair in a high bun, pointed ears, a sleeveless leaf-green
  dress with a petal hem, plain green slippers, two pairs of translucent wings and golden pixie dust) is this project's
  own. It is not based on any film or studio design and is not affiliated with or endorsed by any studio.

## Files

Every image is a 448 x 448 PNG with transparency: the figure drawn with WPF geometry in the app's 128 x 128 design
square, scaled up, bottom-aligned with a small margin (she floats, toes above a little pixie dust).

| File | Pose |
|---|---|
| `idle.png` | resting, gentle smile, hands behind her back |
| `blink.png` | the same with eyes closed, pairs with `idle.png` |
| `happy.png` | happy-arc eyes, big smile, hands clasped at her chest |
| `happy_wink.png` | happy variant: a wink and a little wave (weighted lower than `happy.png`) |
| `worried.png` | brows up, wavy mouth, a hand to her cheek |
| `working.png` | looking down at a small open book held in both hands |
| `drag.png` | being carried: legs dangling, arms up, round surprised mouth |
| `sleep.png` | dozing: curled a little, eyes closed, wings folded |
| `pointing_right.png` | turned slightly right, right arm straight out, index finger extended (the hand is on the image's right) |
| `wave.png` | right hand raised, open palm |
| `cheer.png` | both arms up, eyes shut happily, extra sparkles |
| `pout.png` | arms crossed, brows down, puffed cheeks, mouth to one side |
| `anchors.json` | effect anchors, computed from the drawing's own coordinates; `hand` is the pointing fingertip |
| `weights.json` | variant weights |
| `pack.json` | suggests the pack's own theme, `tinkerbell (pack)`, and the default options |
| `theme.json` | "pixie": leaf green accent, gold ring and arrow, ivory surfaces, dark green ink |

## Regenerating

The images, `anchors.json` and `weights.json` are generated; change the drawing code, not the files, and run

```
dotnet run --project tools/Pet.SpriteCli -- draw tinkerbell --out assets/sprites/tinkerbell
```

(`--size <px>` for another size). `pack.json`, `theme.json` and this file are written by hand and left alone by the
command. Then `check assets/sprites/tinkerbell` and `sheet assets/sprites/tinkerbell --out <png>` to review.
