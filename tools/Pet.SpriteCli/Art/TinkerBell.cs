using System.Windows;
using System.Windows.Media;

namespace Pet.SpriteCli.Art;

/// <summary>
/// Tinker Bell, the fairy of J. M. Barrie's <i>Peter Pan</i> (public domain), in this project's own design: a chibi fairy
/// about two heads tall, flat vector with two-tone shading and a thin dark outline. Golden hair in a high bun with a
/// fringe, pointed ears, a sleeveless leaf-green dress with a petal hem, plain green slippers, two pairs of translucent
/// wings, golden pixie dust. She floats: pointed toes above a little dust, the figure bottom-aligned in the square.
/// <para>
/// Every pose is a <see cref="Look"/> over one shared body (the landmarks below): only the eyes, brows, mouth, arms,
/// legs, wings, sparkles and a few offsets change, so the character stays the same. The anchors come from the same
/// landmarks. Drawn in the 128 x 128 design square; outlines lie outside each shape (outline first, fill over it), so
/// parts of one colour merge without seams.
/// </para>
/// </summary>
internal static class TinkerBell
{
    private const double Line = 1.1;
    private const double ArmWidth = 5.0;
    private const double LegWidth = 4.8;

    private static readonly Color Ink = Rgb(0x3B, 0x2A, 0x22);
    private static readonly Color Skin = Rgb(0xFF, 0xE6, 0xD3);
    private static readonly Color SkinShade = Rgb(0xF4, 0xC4, 0xA8);
    private static readonly Color Nose = Rgb(0xE0, 0x9C, 0x7C);
    private static readonly Color BlushColour = Rgb(0xFF, 0x80, 0x92);
    private static readonly Color Hair = Rgb(0xF6, 0xC8, 0x4C);
    private static readonly Color HairShade = Rgb(0xD9, 0x96, 0x2A);
    private static readonly Color HairLight = Rgb(0xFF, 0xEC, 0xA6);
    private static readonly Color BrowColour = Rgb(0x9E, 0x5E, 0x1A);
    private static readonly Color Dress = Rgb(0x5B, 0xB8, 0x4A);
    private static readonly Color DressShade = Rgb(0x3E, 0x8E, 0x35);
    private static readonly Color DressDark = Rgb(0x2C, 0x6B, 0x28);
    private static readonly Color Slipper = Rgb(0x4A, 0xA0, 0x3C);
    private static readonly Color SlipperShade = Rgb(0x33, 0x78, 0x2C);
    private static readonly Color WingFill = Color.FromArgb(140, 0xE6, 0xF4, 0xFF);
    private static readonly Color WingEdge = Color.FromArgb(235, 0x76, 0x9A, 0xC2);
    private static readonly Color WingVein = Color.FromArgb(210, 0x98, 0xBF, 0xE4);
    private static readonly Color WingShine = Color.FromArgb(230, 0xFF, 0xFF, 0xFF);
    private static readonly Color Sclera = Rgb(0xFF, 0xFF, 0xFF);
    private static readonly Color Iris = Rgb(0x3A, 0x8E, 0xD8);
    private static readonly Color IrisDark = Rgb(0x1F, 0x55, 0x96);
    private static readonly Color Pupil = Rgb(0x16, 0x22, 0x3E);
    private static readonly Color Lash = Rgb(0x2A, 0x1C, 0x16);
    private static readonly Color MouthInk = Rgb(0x7A, 0x2C, 0x2C);
    private static readonly Color MouthInside = Rgb(0xB0, 0x3A, 0x48);
    private static readonly Color Tongue = Rgb(0xF2, 0x86, 0x90);
    private static readonly Color Gold = Rgb(0xFF, 0xD2, 0x3F);
    private static readonly Color GoldEdge = Rgb(0xB8, 0x84, 0x14);
    private static readonly Color GoldLight = Rgb(0xFF, 0xE6, 0x7A);
    private static readonly Color Cover = Rgb(0x9A, 0x5B, 0x3A);
    private static readonly Color Page = Rgb(0xFF, 0xF7, 0xE4);
    private static readonly Color PageLine = Rgb(0xC9, 0xB8, 0x98);

    // The shared body: landmarks in the design square.
    private static readonly Point EyeL = new(54, 48);
    private static readonly Point EyeR = new(74, 48);
    private static readonly Point MouthAt = new(64, 58.5);
    private static readonly Point CheekL = new(47.5, 55);
    private static readonly Point CheekR = new(80.5, 55);
    private static readonly Point Bun = new(64, 12.5);
    private static readonly Point ShoulderL = new(56.5, 67.5);
    private static readonly Point ShoulderR = new(71.5, 67.5);
    private static readonly Point HipL = new(60.5, 92);
    private static readonly Point HipR = new(67.5, 92);
    private static readonly Point WingRoot = new(63, 73);
    private static readonly Point Neck = new(64, 64);
    private static readonly Point Waist = new(64, 100);

    private static readonly Geometry Face = G($"M 40,43 C 40,27 51,22 64,22 C 77,22 88,27 88,43 C 88,55 78,65.5 64,65.5 C 50,65.5 40,55 40,43 Z");
    private static readonly Geometry BackHair = new EllipseGeometry(new Point(64, 38), 26.5, 23.5);
    private static readonly Geometry Fringe = BuildFringe();
    private static readonly Geometry EarL = G($"M 42,41 L 28.5,34.5 Q 32,46 42.5,51.5 Z");
    private static readonly Geometry EarLInner = G($"M 40.5,43 L 32,37.5 Q 34.5,45 40.5,48.5 Z");
    private static readonly Geometry Shoulders = G($"M 60.5,58 L 67.5,58 L 68,63.5 Q 72.5,64.8 74,67.5 L 72,71 L 56,71 L 54,67.5 Q 55.5,64.8 60,63.5 Z");
    private static readonly Geometry DressShape = BuildDress();
    private static readonly Geometry WingUpper = G($"M 63,72 C 50,60 26,33 14.5,40.5 C 6,46 10,61 24,66.5 C 38,72 54,74.5 63,73.5 Z");
    private static readonly Geometry WingLower = G($"M 63,76 C 52,79 34,83 26.5,91 C 19,99 24,107.5 32.5,104 C 45,98.5 56,87 63,78.5 Z");
    private static readonly Geometry WingVeins = G($"M 60,72.5 Q 40,58 19,45 M 58,73.5 Q 40,69 21,61.5 M 60,78 Q 45,88 29,100");
    private static readonly Geometry WingShineLine = G($"M 17.5,44 Q 14.5,49.5 18,55.5 M 28.5,95 Q 25.5,99 27.5,102.5");

    private enum Eyes
    {
        Open,
        Closed,
        Happy,
        WinkRight,
        Down,
        Wide,
    }

    private enum Brows
    {
        Soft,
        Up,
        Down,
    }

    private enum Mouth
    {
        Smile,
        Grin,
        O,
        Wavy,
        Calm,
        Cheer,
        Pout,
    }

    private enum Hand
    {
        Fist,
        Open,
        Point,
        Hidden,
    }

    /// <summary>Where a forearm and hand are drawn: behind the dress (and head), over the dress, or over the head.</summary>
    private enum Layer
    {
        Back,
        Front,
        Over,
    }

    private enum Wings
    {
        Open,
        Up,
        Folded,
    }

    /// <summary>
    /// The anchors, from the body landmarks (the pointing fingertip from the pointing pose). Effects: blush at the
    /// cheeks, the sweat drop by the left temple, "?" up left, the think bubble and Z up right, the heart beside the bun.
    /// </summary>
    private static Dictionary<string, Point> Anchors(Arm pointing) => new()
    {
        ["cheekL"] = CheekL,
        ["cheekR"] = CheekR,
        ["sweat"] = new(EyeL.X - 18, EyeL.Y - 20),
        ["mark"] = new(26, 14),
        ["think"] = new(104, 10),
        ["heart"] = new(Bun.X + 16, Bun.Y - 4),
        ["hand"] = pointing.Tip ?? pointing.Hand,
    };

    public static CharacterArt Create()
    {
        Arm behindL = new(new(53.5, 76.5), new(57.5, 81.5), Hand.Fist);
        Arm behindR = new(new(74.5, 76.5), new(70.5, 81.5), Hand.Fist);
        Point[] straightL = [new(59.5, 112)];
        Point[] bentR = [new(70, 102), new(69, 111)];
        Sparkle[] dust = [new(61, 124.2, 0.85, Star: false), new(67.5, 123, 0.7, Star: false)];

        var idle = new Look
        {
            Left = behindL,
            Right = behindR,
            LegL = straightL,
            LegR = bentR,
            Sparkles = [new(20, 22, 4.2), new(108, 30, 3.2), new(104, 90, 1.3, Star: false), new(22, 86, 1.1, Star: false), .. dust],
        };

        var pointing = new Arm(new(83.5, 66), new(94.5, 65), Hand.Point, Tip: new(102.5, 64.3));
        var looks = new (string Name, Look Look)[]
        {
            ("idle", idle),
            ("blink", idle with { Eyes = Eyes.Closed }),
            ("happy", idle with
            {
                Eyes = Eyes.Happy,
                Mouth = Mouth.Grin,
                Blush = 0.75,
                HeadTilt = 4,
                Left = new(new(52.5, 77), new(61.3, 73.8), Hand.Fist, Layer.Front),
                Right = new(new(75.5, 77), new(66.7, 73.8), Hand.Fist, Layer.Front),
                LegL = [new(58, 102), new(59, 111)],
                LegR = [new(68.5, 112)],
                Sparkles = [new(18, 24, 4.4), new(108, 22, 4), new(14, 70, 2.6), new(112, 72, 1.4, Star: false), new(28, 100, 1.2, Star: false), new(100, 98, 2.2), .. dust],
            }),
            ("happy_wink", idle with
            {
                Eyes = Eyes.WinkRight,
                Mouth = Mouth.Grin,
                Blush = 0.65,
                HeadTilt = -4,
                Right = new(new(82.5, 68.5), new(89, 58.5), Hand.Open, Layer.Over),
                Sparkles = [new(18, 26, 3.8), new(110, 38, 2.6), new(102, 96, 1.3, Star: false), new(24, 88, 1.1, Star: false), .. dust],
            }),
            ("worried", idle with
            {
                Brows = Brows.Up,
                Mouth = Mouth.Wavy,
                Gaze = new(-0.8, 0.3),
                HeadTilt = 3,
                Blush = 0.3,
                Left = new(new(49.5, 75.5), new(46.5, 58.5), Hand.Open, Layer.Over),
                Right = new(new(75.5, 76.5), new(77, 84.5), Hand.Fist),
                Sparkles = [new(108, 30, 2.6), .. dust],
            }),
            ("working", idle with
            {
                Eyes = Eyes.Down,
                Mouth = Mouth.Calm,
                Gaze = new(0, 1.5),
                Left = new(new(52, 77), new(54, 84.5), Hand.Fist, Layer.Front),
                Right = new(new(76, 77), new(74, 84.5), Hand.Fist, Layer.Front),
                Book = true,
                Sparkles = [new(20, 24, 3.4), new(106, 30, 2.4), .. dust],
            }),
            ("drag", idle with
            {
                Eyes = Eyes.Wide,
                Brows = Brows.Up,
                Mouth = Mouth.O,
                Blush = 0.4,
                Wings = Wings.Up,
                Left = new(new(44.5, 63), new(34, 54.5), Hand.Open, Layer.Over),
                Right = new(new(83.5, 63), new(94, 54.5), Hand.Open, Layer.Over),
                LegL = [new(57.5, 112.5)],
                LegR = [new(70.5, 112.5)],
                Sparkles = [new(16, 80, 2.4), new(112, 84, 1.3, Star: false), .. dust],
            }),
            ("sleep", idle with
            {
                Eyes = Eyes.Closed,
                Mouth = Mouth.Calm,
                Blush = 0.35,
                Wings = Wings.Folded,
                Offset = new(0, 3.5),
                Tilt = -6,
                HeadTilt = -5,
                Left = new(new(53, 77), new(61, 74), Hand.Fist, Layer.Front),
                Right = new(new(75, 77), new(66, 73.5), Hand.Fist, Layer.Front),
                LegL = [new(54, 100), new(58, 108)],
                LegR = [new(61.5, 101.5), new(65.5, 108.5)],
                Sparkles = [],
            }),
            ("pointing_right", idle with
            {
                Turn = 2.5,
                Gaze = new(1.4, 0),
                Right = pointing,
                Sparkles = [new(20, 22, 3.8), new(26, 92, 1.2, Star: false), .. dust],
            }),
            ("wave", idle with
            {
                Mouth = Mouth.Grin,
                Blush = 0.55,
                HeadTilt = -3,
                Right = new(new(84, 63.5), new(93.5, 52.5), Hand.Open, Layer.Over),
                Sparkles = [new(18, 24, 3.8), new(112, 32, 2.4), new(22, 88, 1.1, Star: false), .. dust],
            }),
            ("cheer", idle with
            {
                Eyes = Eyes.Happy,
                Mouth = Mouth.Cheer,
                Blush = 0.75,
                Wings = Wings.Up,
                Left = new(new(44, 61.5), new(33, 51), Hand.Open, Layer.Over),
                Right = new(new(84, 61.5), new(95, 51), Hand.Open, Layer.Over),
                LegL = straightL,
                LegR = [new(71, 100.5), new(74.5, 108)],
                Sparkles =
                [
                    new(16, 20, 4.6), new(110, 18, 4.2), new(12, 70, 3), new(115, 68, 3.2), new(30, 104, 1.3, Star: false),
                    new(98, 104, 2.4), new(40, 8, 1.2, Star: false), new(90, 6, 1.3, Star: false), new(24, 40, 1.1, Star: false), .. dust,
                ],
            }),
            ("pout", idle with
            {
                Brows = Brows.Down,
                Mouth = Mouth.Pout,
                Puff = true,
                Blush = 0.8,
                Gaze = new(-1.2, 0),
                HeadTilt = -4,
                Left = new(new(52.5, 77.5), new(70.5, 79), Hand.Hidden, Layer.Front),
                Right = new(new(75.5, 77), new(57.5, 75), Hand.Hidden, Layer.Front),
                Sparkles = [new(108, 30, 2.4), .. dust],
            }),
        };

        return new CharacterArt(
            looks.Select(l => new ArtPose(l.Name, dc => Draw(dc, l.Look))).ToList(),
            Anchors(pointing),
            new Dictionary<string, double> { ["happy"] = 3, ["happy_wink"] = 1 });
    }

    private static void Draw(DrawingContext dc, Look k)
    {
        dc.PushTransform(new TranslateTransform(k.Offset.X, k.Offset.Y));
        dc.PushTransform(new RotateTransform(k.Tilt, Waist.X, Waist.Y));

        DrawWings(dc, k.Wings);
        DrawLeg(dc, HipL, k.LegL);
        DrawLeg(dc, HipR, k.LegR);

        // Shoulders, upper arms and anything behind: one skin shape with one outline.
        var back = new Blob();
        back.Add(Shoulders);
        foreach (var (arm, shoulder) in new[] { (k.Left, ShoulderL), (k.Right, ShoulderR) })
        {
            back.Add([shoulder, arm.Elbow], ArmWidth);
            if (arm.Fore == Layer.Back)
            {
                back.Add([arm.Elbow, arm.Hand], ArmWidth);
                AddHand(back, arm);
            }
        }

        back.Draw(dc, Skin);
        Shade(dc, Shoulders, new EllipseGeometry(new Point(64, 64), 7.5, 3.4), SkinShade);

        DrawDress(dc);
        DrawForearms(dc, k, Layer.Front);
        if (k.Book)
        {
            DrawBook(dc);
            foreach (var arm in new[] { k.Left, k.Right })
            {
                var hand = new Blob();
                AddHand(hand, arm);
                hand.Draw(dc, Skin);
            }
        }

        dc.PushTransform(new RotateTransform(k.HeadTilt, Neck.X, Neck.Y));
        DrawHead(dc, k);
        dc.Pop();

        DrawForearms(dc, k, Layer.Over);
        dc.Pop();
        dc.Pop();

        foreach (var sparkle in k.Sparkles)
        {
            DrawSparkle(dc, sparkle);
        }
    }

    private static void DrawForearms(DrawingContext dc, Look k, Layer layer)
    {
        foreach (var arm in new[] { k.Left, k.Right })
        {
            if (arm.Fore != layer)
            {
                continue;
            }

            var blob = new Blob();
            blob.Add([arm.Elbow, arm.Hand], ArmWidth);
            if (!k.Book)
            {
                AddHand(blob, arm);
            }

            blob.Draw(dc, Skin);
        }
    }

    /// <summary>The hand at the end of <paramref name="arm"/>: a round fist, an open palm (fingers along the forearm, or up), or a fist with the index finger out.</summary>
    private static void AddHand(Blob blob, Arm arm)
    {
        var h = arm.Hand;
        var d = arm.Hand - arm.Elbow;
        d.Normalize();
        var n = new Vector(-d.Y, d.X);
        switch (arm.Kind)
        {
            case Hand.Fist:
                blob.Add(new EllipseGeometry(h, 3.1, 3.1));
                break;
            case Hand.Open:
                blob.Add(new EllipseGeometry(h, 3.3, 3.3));
                for (var i = -1.5; i <= 1.5; i += 1)
                {
                    blob.Add([h + (d * 2.0) + (n * i * 1.25), h + (d * 4.6) + (n * i * 1.35)], 1.5);
                }

                blob.Add([h - (n * 2.6), h - (n * 4.4) + (d * 1.6)], 1.7);
                break;
            case Hand.Point:
                blob.Add(new EllipseGeometry(h, 3.1, 3.1));
                var tip = arm.Tip ?? h + (d * 7);
                var f = tip - h;
                f.Normalize();
                blob.Add([h + (f * 1.5), tip - (f * 0.6)], 1.9);
                break;
            case Hand.Hidden:
                break;
        }
    }

    private static void DrawLeg(DrawingContext dc, Point hip, Point[] joints)
    {
        var leg = new Blob();
        leg.Add([hip, .. joints], LegWidth);
        leg.Draw(dc, Skin);

        var ankle = joints[^1];
        var d = ankle - (joints.Length > 1 ? joints[^2] : hip);
        d.Normalize();
        var n = new Vector(-d.Y, d.X);
        var tip = ankle + (d * 8.5);
        var s1 = ankle - (d * 1.2) + (n * 2.6);
        var s2 = ankle - (d * 1.2) - (n * 2.6);
        var slipper = G($"M {s1} Q {ankle + (d * 5) + (n * 2.9)} {tip} Q {ankle + (d * 5) - (n * 2.9)} {s2} Q {ankle - (d * 4)} {s1} Z");
        var shade = G($"M {s2} Q {ankle + (d * 5) - (n * 2.9)} {tip} L {ankle + (d * 3.5) - (n * 0.6)} Z");
        var blob = new Blob();
        blob.Add(slipper);
        blob.Draw(dc, Slipper);
        Shade(dc, slipper, shade, SlipperShade);
    }

    private static void DrawDress(DrawingContext dc)
    {
        var blob = new Blob();
        blob.Add(DressShape);
        blob.Draw(dc, Dress);
        dc.PushClip(DressShape);
        Fill(dc, G($"M 69,64 L 92,64 L 94,112 L 66,112 Q 71.5,94 70.2,80 Z"), DressShade);
        var veins = G($"M 64,81 L 64,97 M 61.5,81 L 55,96 M 66.5,81 L 73,96 M 59,81 L 47,94 M 69,81 L 81,94");
        dc.DrawGeometry(null, Stroke(Color.FromArgb(150, DressDark.R, DressDark.G, DressDark.B), 0.7), veins);
        dc.DrawGeometry(null, Stroke(DressDark, 2.4), G($"M 55,79 L 73,79"));
        dc.Pop();
    }

    private static void DrawBook(DrawingContext dc)
    {
        var cover = G($"M 50.5,75.2 L 64,77.8 L 77.5,75.2 L 78,85.8 L 64,88.2 L 50,85.8 Z");
        var blob = new Blob();
        blob.Add(cover);
        blob.Draw(dc, Cover);
        foreach (var mirror in new[] { false, true })
        {
            if (mirror)
            {
                dc.PushTransform(new ScaleTransform(-1, 1, 64, 0));
            }

            Fill(dc, G($"M 52,75.5 L 64,77.8 L 64,86.6 L 52,84.4 Z"), Page);
            dc.DrawGeometry(null, Stroke(Ink, 0.6), G($"M 52,75.5 L 64,77.8 L 64,86.6 L 52,84.4 Z"));
            dc.DrawGeometry(null, Stroke(PageLine, 0.55), G($"M 54,78.4 L 62,79.9 M 54,80.6 L 62,82.1 M 54,82.8 L 60,83.9"));
            if (mirror)
            {
                dc.Pop();
            }
        }
    }

    private static void DrawWings(DrawingContext dc, Wings wings)
    {
        foreach (var mirror in new[] { false, true })
        {
            dc.PushTransform(mirror ? new ScaleTransform(-1, 1, 64, 0) : Transform.Identity);
            var pose = wings switch
            {
                Wings.Up => new TransformGroup { Children = { new RotateTransform(12, WingRoot.X, WingRoot.Y) } },
                Wings.Folded => new TransformGroup { Children = { new ScaleTransform(0.55, 0.8, WingRoot.X, WingRoot.Y), new RotateTransform(18, WingRoot.X, WingRoot.Y) } },
                _ => new TransformGroup(),
            };
            dc.PushTransform(pose);
            foreach (var wing in new[] { WingLower, WingUpper })
            {
                dc.DrawGeometry(new SolidColorBrush(WingFill), Stroke(WingEdge, 0.85), wing);
            }

            dc.DrawGeometry(null, Stroke(WingVein, 0.6), WingVeins);
            dc.DrawGeometry(null, Stroke(WingShine, 1.1), WingShineLine);
            dc.Pop();
            dc.Pop();
        }
    }

    private static void DrawHead(DrawingContext dc, Look k)
    {
        // The hair and ears turn a little with the face.
        dc.PushTransform(new TranslateTransform(k.Turn * 0.4, 0));

        var bun = new Blob();
        bun.Add(new EllipseGeometry(Bun, 8.4, 8.2));
        bun.Draw(dc, Hair);
        Shade(dc, new EllipseGeometry(Bun, 8.4, 8.2), G($"M 66,4 Q 75,8 72,16 Q 68,21 60,20.5 Q 69,15 66,4 Z"), HairShade);
        dc.DrawGeometry(null, Stroke(HairShade, 0.8), G($"M 58.5,10 Q 62,6.2 67,8"));

        var back = new Blob();
        back.Add(BackHair);
        back.Draw(dc, Hair);
        Shade(dc, BackHair, G($"M 80,12 L 96,12 L 96,64 L 84,64 Q 92,40 80,12 Z"), HairShade);

        var tie = new Blob();
        tie.Add(new EllipseGeometry(new Point(Bun.X, 16), 5.2, 1.9));
        tie.Draw(dc, Dress);

        foreach (var mirror in new[] { false, true })
        {
            dc.PushTransform(mirror ? new ScaleTransform(-1, 1, 64, 0) : Transform.Identity);
            var ear = new Blob();
            ear.Add(EarL);
            ear.Draw(dc, Skin);
            Fill(dc, EarLInner, SkinShade);
            dc.Pop();
        }

        var face = new Blob();
        face.Add(Face);
        if (k.Puff)
        {
            face.Add(new EllipseGeometry(new Point(45, 54.6), 4, 3.8));
            face.Add(new EllipseGeometry(new Point(83, 54.6), 4, 3.8));
        }

        face.Draw(dc, Skin);

        // The fringe's shadow on the forehead.
        dc.PushClip(Face);
        dc.PushTransform(new TranslateTransform(0.6, 2.4));
        Fill(dc, Fringe, SkinShade);
        dc.Pop();
        dc.Pop();

        var fringe = new Blob();
        fringe.Add(Fringe);
        fringe.Draw(dc, Hair);
        dc.PushClip(Fringe);
        Fill(dc, G($"M 76,14 L 96,14 L 96,60 L 86,60 L 82,40 Q 82,26 76,14 Z"), HairShade);
        dc.DrawGeometry(null, Stroke(HairShade, 0.7), G($"M 60,19.5 L 57,30 M 68,19.5 L 70.5,29 M 52,23.5 L 48.5,32 M 76.5,23.5 L 79.5,32 M 44,30 L 43.5,40"));
        dc.DrawGeometry(null, Stroke(HairLight, 1.7), G($"M 47,24 Q 56,18.8 62,18.8 M 66.5,18.8 Q 74,19 79.5,22.5"));
        dc.Pop();
        dc.Pop();

        // The face, turned by Turn.
        dc.PushTransform(new TranslateTransform(k.Turn, 0));
        DrawEyes(dc, k);
        DrawBrows(dc, k.Brows);
        dc.DrawGeometry(null, Stroke(Nose, 0.9), G($"M 63.8,53 L 64.5,53.9"));
        DrawCheeks(dc, k.Blush);
        DrawMouth(dc, k.Mouth);
        dc.Pop();
    }

    private static void DrawEyes(DrawingContext dc, Look k)
    {
        foreach (var (c, outer) in new[] { (EyeL, -1.0), (EyeR, 1.0) })
        {
            var style = k.Eyes == Eyes.WinkRight ? (outer > 0 ? Eyes.Happy : Eyes.Open) : k.Eyes;
            switch (style)
            {
                case Eyes.Open:
                case Eyes.Wide:
                case Eyes.Down:
                    OpenEye(dc, c, outer, k.Gaze, style);
                    break;
                case Eyes.Closed:
                    dc.DrawGeometry(null, Stroke(Lash, 1.7), G($"M {c + new Vector(-4.6, 0.8)} Q {c + new Vector(0, 4.2)} {c + new Vector(4.6, 0.8)}"));
                    dc.DrawGeometry(null, Stroke(Lash, 1.1), G($"M {c + new Vector(4.6 * outer, 0.8)} L {c + new Vector(6.0 * outer, -0.2)}"));
                    break;
                case Eyes.Happy:
                    dc.DrawGeometry(null, Stroke(Lash, 1.9), G($"M {c + new Vector(-4.6, 2)} Q {c + new Vector(0, -4.4)} {c + new Vector(4.6, 2)}"));
                    break;
            }
        }
    }

    private static void OpenEye(DrawingContext dc, Point c, double outer, Vector gaze, Eyes style)
    {
        // The upper lid: the lash curve; lowered (looking down) it sits lower and flatter, and the eye shows only under it.
        var (lidEnd, lidTop) = style switch
        {
            Eyes.Down => (-1.4, -5.4),
            Eyes.Wide => (-3.6, -8.6),
            _ => (-2.8, -7.8),
        };
        Point L(double x, double y) => c + new Vector(x, y);
        var white = new EllipseGeometry(c, 4.5, 5.4);
        var irisAt = c + new Vector(gaze.X * 0.6, 0.4 + (gaze.Y * 0.6));
        var (rx, ry, pupil) = style == Eyes.Wide ? (3.0, 3.8, 1.3) : (3.9, 5.0, 1.9);
        dc.PushClip(G($"M {L(-7, lidEnd)} Q {L(0, lidTop)} {L(7, lidEnd)} L {L(7, 9)} L {L(-7, 9)} Z"));
        Fill(dc, white, Sclera);
        dc.PushClip(white);
        var iris = new EllipseGeometry(irisAt, rx, ry);
        Fill(dc, iris, Iris);
        dc.PushClip(iris);
        Fill(dc, new RectangleGeometry(new Rect(irisAt.X - 5, irisAt.Y - 6, 10, 5.6)), IrisDark);
        dc.Pop();
        Fill(dc, new EllipseGeometry(irisAt + new Vector(0, 0.5), pupil, pupil * 1.3), Pupil);
        Fill(dc, new EllipseGeometry(irisAt + new Vector(-1.4, -1.9), 1.5, 1.5), Sclera);
        Fill(dc, new EllipseGeometry(irisAt + new Vector(1.5, 2.3), 0.75, 0.75), Sclera);
        dc.Pop();
        dc.Pop();
        dc.DrawGeometry(null, Stroke(Lash, 1.8), G($"M {L(-5.2, lidEnd)} Q {L(0, lidTop)} {L(5.2, lidEnd)}"));
        dc.DrawGeometry(null, Stroke(Lash, 1.2), G($"M {L(5.2 * outer, lidEnd)} L {L(6.6 * outer, lidEnd - 1.6)}"));
        dc.DrawGeometry(null, Stroke(Color.FromArgb(120, Lash.R, Lash.G, Lash.B), 0.6), G($"M {L(-2.2, 5.6)} L {L(2.2, 5.6)}"));
    }

    private static void DrawBrows(DrawingContext dc, Brows brows)
    {
        foreach (var (c, inner) in new[] { (EyeL, 1.0), (EyeR, -1.0) })
        {
            var (outerY, midY, innerY) = brows switch
            {
                Brows.Up => (-9.2, -10.4, -12.4),
                Brows.Down => (-11.8, -10.6, -8.6),
                _ => (-9.6, -11.0, -10.0),
            };
            dc.DrawGeometry(null, Stroke(BrowColour, 1.3), G($"M {c + new Vector(-4.3 * inner, outerY)} Q {c + new Vector(0, midY)} {c + new Vector(4.0 * inner, innerY)}"));
        }
    }

    private static void DrawCheeks(DrawingContext dc, double blush)
    {
        var brush = Color.FromArgb((byte)(blush * 255), BlushColour.R, BlushColour.G, BlushColour.B);
        foreach (var c in new[] { CheekL, CheekR })
        {
            Fill(dc, new EllipseGeometry(c, 4.2, 2.3), brush);
            if (blush > 0.6)
            {
                dc.DrawGeometry(null, Stroke(Rgb(0xE0, 0x5A, 0x70), 0.55), G($"M {c + new Vector(-2.6, 1)} L {c + new Vector(-1.6, -1)} M {c + new Vector(-0.5, 1)} L {c + new Vector(0.5, -1)} M {c + new Vector(1.6, 1)} L {c + new Vector(2.6, -1)}"));
            }
        }
    }

    private static void DrawMouth(DrawingContext dc, Mouth mouth)
    {
        var m = MouthAt;
        Point At(double x, double y) => m + new Vector(x, y);
        switch (mouth)
        {
            case Mouth.Smile:
                dc.DrawGeometry(null, Stroke(MouthInk, 1.25), G($"M {At(-3.4, -0.6)} Q {At(0, 2.6)} {At(3.4, -0.6)}"));
                break;
            case Mouth.Calm:
                dc.DrawGeometry(null, Stroke(MouthInk, 1.15), G($"M {At(-2, 0.4)} Q {At(0, 1.3)} {At(2, 0.4)}"));
                break;
            case Mouth.Wavy:
                dc.DrawGeometry(null, Stroke(MouthInk, 1.2), G($"M {At(-4, 0.6)} Q {At(-2, -1.4)} {At(0, 0.6)} Q {At(2, 2.6)} {At(4, 0.6)}"));
                break;
            case Mouth.Pout:
                dc.DrawGeometry(null, Stroke(MouthInk, 1.25), G($"M {At(2.2, 1.2)} Q {At(4.6, -0.8)} {At(7, 1)}"));
                break;
            case Mouth.O:
                OpenMouth(dc, new EllipseGeometry(At(0, 0.8), 1.9, 2.4), null);
                break;
            case Mouth.Grin:
                OpenMouth(dc, G($"M {At(-4, -1.2)} Q {At(0, -0.4)} {At(4, -1.2)} Q {At(3.6, 4.6)} {At(0, 4.6)} Q {At(-3.6, 4.6)} {At(-4, -1.2)} Z"), new EllipseGeometry(At(0, 3.4), 2.3, 1.3));
                break;
            case Mouth.Cheer:
                OpenMouth(dc, G($"M {At(-4.8, -1.6)} Q {At(0, -0.6)} {At(4.8, -1.6)} Q {At(4.4, 6)} {At(0, 6)} Q {At(-4.4, 6)} {At(-4.8, -1.6)} Z"), new EllipseGeometry(At(0, 4.6), 2.8, 1.6));
                break;
        }
    }

    private static void OpenMouth(DrawingContext dc, Geometry shape, Geometry? tongue)
    {
        Fill(dc, shape, MouthInside);
        if (tongue is not null)
        {
            Shade(dc, shape, tongue, Tongue);
        }

        dc.DrawGeometry(null, Stroke(MouthInk, 0.9), shape);
    }

    private static void DrawSparkle(DrawingContext dc, Sparkle s)
    {
        var c = new Point(s.X, s.Y);
        if (!s.Star)
        {
            dc.DrawGeometry(new SolidColorBrush(GoldLight), Stroke(GoldEdge, 0.45), new EllipseGeometry(c, s.R, s.R));
            return;
        }

        var r = s.R;
        var k = r * 0.2;
        Point At(double x, double y) => c + new Vector(x, y);
        var star = G($"M {At(0, -r)} Q {At(k, -k)} {At(r, 0)} Q {At(k, k)} {At(0, r)} Q {At(-k, k)} {At(-r, 0)} Q {At(-k, -k)} {At(0, -r)} Z");
        dc.DrawGeometry(new SolidColorBrush(Gold), Stroke(GoldEdge, 0.5), star);
    }

    /// <summary>The fringe: a rounded cap with side locks, its lower edge six pointed strands.</summary>
    private static Geometry BuildFringe()
    {
        // Along the lower edge from right to left: notch, tip, notch, …, notch.
        Point[] edge =
        [
            new(85.5, 39), new(82, 41.5), new(79, 31), new(74.5, 37.5), new(70.5, 29.5), new(66.5, 35.5), new(63.5, 27.5),
            new(60, 35.5), new(55.5, 29.5), new(51, 37.5), new(48, 31), new(45.5, 41.5), new(42.5, 39),
        ];
        var path = FormattableString.Invariant($"M 38.5,53 C 35,30 47,16.5 64,16.5 C 81,16.5 93,30 89.5,53 L {edge[0]} ")
            + Points(edge, 0.25) + "Z";
        return Freeze(Geometry.Parse(path));
    }

    /// <summary>The dress: a sleeveless bodice with a dipped neckline, a belt, and a skirt ending in six pointed petals.</summary>
    private static Geometry BuildDress()
    {
        // Along the hem from right to left: notch, tip, notch, tip, …, notch.
        Point[] hem =
        [
            new(83, 91.5), new(86, 98), new(81.5, 94.5), new(77.5, 101), new(73, 96.5), new(68.5, 102.5), new(64, 97.5),
            new(59.5, 102.5), new(55, 96.5), new(50.5, 101), new(46.5, 94.5), new(42, 98), new(45, 91.5),
        ];
        var path = FormattableString.Invariant($"M 56.2,66 Q 64,71.5 71.8,66 L 71.4,78.5 Q 77,83 {hem[0]} ")
            + Points(hem, 0.35) + "Q 51,83 56.6,78.5 Z";
        return Freeze(Geometry.Parse(path));
    }

    /// <summary>
    /// Path segments from <c>zigzag[0]</c> (the current point) through notch, tip, notch, …: each point between two
    /// notches becomes a tip whose sides bulge outwards by <paramref name="bulge"/>, like a petal or a strand of hair.
    /// </summary>
    private static string Points(Point[] zigzag, double bulge)
    {
        var path = new System.Text.StringBuilder();
        for (var i = 0; i + 2 < zigzag.Length; i += 2)
        {
            Point a = zigzag[i], tip = zigzag[i + 1], b = zigzag[i + 2];
            var middle = a + ((b - a) / 2);
            var centre = middle + ((tip - middle) * 0.3);
            path.Append(FormattableString.Invariant($"Q {Bulge(a, tip)} {tip} Q {Bulge(tip, b)} {b} "));

            Point Bulge(Point from, Point to)
            {
                var mid = from + ((to - from) / 2);
                return mid + ((mid - centre) * bulge);
            }
        }

        return path.ToString();
    }

    private static void Fill(DrawingContext dc, Geometry g, Color c) => dc.DrawGeometry(new SolidColorBrush(c), null, g);

    /// <summary>Two-tone shading: <paramref name="shade"/> drawn inside <paramref name="part"/> only.</summary>
    private static void Shade(DrawingContext dc, Geometry part, Geometry shade, Color c)
    {
        dc.PushClip(part);
        Fill(dc, shade, c);
        dc.Pop();
    }

    private static Pen Stroke(Color c, double width)
    {
        var pen = new Pen(new SolidColorBrush(c), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return pen;
    }

    private static Geometry G(FormattableString path) => Freeze(Geometry.Parse(FormattableString.Invariant(path)));

    private static Geometry Freeze(Geometry g)
    {
        g.Freeze();
        return g;
    }

    private static Color Rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);

    /// <summary>A forearm and hand; the upper arm runs from the shoulder to <paramref name="Elbow"/>.</summary>
    /// <param name="Elbow">The elbow.</param>
    /// <param name="Hand">The centre of the hand.</param>
    /// <param name="Kind">The hand's shape.</param>
    /// <param name="Fore">Where the forearm and hand are drawn.</param>
    /// <param name="Tip">The fingertip of a pointing hand.</param>
    private sealed record Arm(Point Elbow, Point Hand, Hand Kind, Layer Fore = Layer.Back, Point? Tip = null);

    /// <summary>A golden four-point star, or a round dot of dust.</summary>
    private sealed record Sparkle(double X, double Y, double R, bool Star = true);

    /// <summary>What changes from pose to pose; everything else is the shared body.</summary>
    private sealed record Look
    {
        public Eyes Eyes { get; init; }

        public Vector Gaze { get; init; }

        public Brows Brows { get; init; }

        public Mouth Mouth { get; init; }

        public double Blush { get; init; } = 0.45;

        public bool Puff { get; init; }

        /// <summary>Face features moved right (the body turned a little to the right), hair and ears by less.</summary>
        public double Turn { get; init; }

        /// <summary>Degrees the head leans about the neck.</summary>
        public double HeadTilt { get; init; }

        /// <summary>Degrees the whole figure leans about the waist.</summary>
        public double Tilt { get; init; }

        public Vector Offset { get; init; }

        public required Arm Left { get; init; }

        public required Arm Right { get; init; }

        public required Point[] LegL { get; init; }

        public required Point[] LegR { get; init; }

        public Wings Wings { get; init; }

        public required Sparkle[] Sparkles { get; init; }

        public bool Book { get; init; }
    }

    /// <summary>
    /// Shapes of one colour drawn as one: every outline first (twice the line width, so the line shows outside the
    /// shape), then every fill over them, so joins between the parts have no seams.
    /// </summary>
    private sealed class Blob
    {
        private readonly List<Geometry> _shapes = [];
        private readonly List<(Geometry Path, double Width)> _strokes = [];

        public void Add(Geometry shape) => _shapes.Add(shape);

        /// <summary>A limb: a round-ended stroke through <paramref name="points"/>.</summary>
        public void Add(Point[] points, double width)
        {
            var figure = new PathFigure { StartPoint = points[0], IsClosed = false };
            foreach (var p in points.Skip(1))
            {
                figure.Segments.Add(new LineSegment(p, true));
            }

            _strokes.Add((new PathGeometry([figure]), width));
        }

        public void Draw(DrawingContext dc, Color fill)
        {
            var outline = Stroke(Ink, Line * 2);
            foreach (var shape in _shapes)
            {
                dc.DrawGeometry(null, outline, shape);
            }

            foreach (var (path, width) in _strokes)
            {
                dc.DrawGeometry(null, Stroke(Ink, width + (Line * 2)), path);
            }

            var brush = new SolidColorBrush(fill);
            foreach (var shape in _shapes)
            {
                dc.DrawGeometry(brush, null, shape);
            }

            foreach (var (path, width) in _strokes)
            {
                dc.DrawGeometry(null, Stroke(fill, width), path);
            }
        }
    }
}
