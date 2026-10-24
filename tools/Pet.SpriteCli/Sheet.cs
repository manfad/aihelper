using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Pet.App.Animation;
using Pet.Common.Settings;
using Path = System.Windows.Shapes.Path;

namespace Pet.SpriteCli;

/// <summary>
/// Renders a contact sheet of a pack as the app draws it: the app's own <see cref="SpriteStage"/> (pack + effects +
/// mirroring + reactions) at the M size, frozen at a telling moment of each state, rendered off-screen with
/// <see cref="RenderTargetBitmap"/> (no window is opened) at 200 % so details are visible. Pointing cells mark the hand
/// anchor and draw the arrow towards a target on the side the pet faces; a last row shows the S / M / L sizes.
/// </summary>
internal static class Sheet
{
    private const double Scale = 2.0;
    private const double CellWidth = 200;
    private const double CellHeight = 184;
    private const double Label = 34;
    private static readonly Brush Ink = Brushes.Black;
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x55, 0x5B, 0x66));
    private static readonly Brush Back = new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xF5));
    private static readonly Brush CellBack = new SolidColorBrush(Color.FromRgb(0xDD, 0xE3, 0xEA));

    /// <summary>One cell: a caption, and how to set up and pose a fresh stage.</summary>
    private sealed record Cell(string Caption, string Note, Func<SpriteStage, double> Pose, double Edge = 128, Side? Target = null);

    private enum Side
    {
        Left,
        Right,
    }

    public static int Run(string title, Func<ISpriteSource> create, string output)
    {
        var rows = new List<(string Title, IReadOnlyList<Cell> Cells)>
        {
            ("States, facing right (as drawn when the pet faces right)", States(create)),
            ("Facing left (mirrored pose, effects at mirrored anchors, text not mirrored)", FacingLeft()),
            ("Reactions", Reactions()),
            ("Sizes (Settings → Pet → Size)", Sizes()),
        };

        var columns = rows.Max(r => r.Cells.Count);
        var width = (columns * CellWidth) + 24;
        var root = new Canvas { Background = Back, Width = width };
        var header = new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Ink };
        Place(root, header, 12, 8);
        Place(root, new TextBlock { Text = "Rendered by Pet.SpriteCli sheet with the app's SpriteStage at 200 %; each cell is a fresh stage frozen at the time shown.", FontSize = 11, Foreground = Muted }, 12, 30);
        var y = 54.0;
        foreach (var (rowTitle, cells) in rows)
        {
            Place(root, new TextBlock { Text = rowTitle, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Ink }, 12, y);
            y += 20;
            for (var i = 0; i < cells.Count; i++)
            {
                DrawCell(root, cells[i], create, 12 + (i * CellWidth), y);
            }

            y += CellHeight + Label + 10;
        }

        root.Height = y;
        root.Measure(new Size(width, y));
        root.Arrange(new Rect(0, 0, width, y));
        root.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(width * Scale), (int)Math.Ceiling(y * Scale), 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(output))!);
        using (var stream = File.Create(output))
        {
            encoder.Save(stream);
        }

        Console.WriteLine($"Wrote {System.IO.Path.GetFullPath(output)} ({bitmap.PixelWidth}x{bitmap.PixelHeight}).");
        return 0;
    }

    private static List<Cell> States(Func<ISpriteSource> create)
    {
        var cells = new List<Cell>
        {
            new("Idle", "t = 0.5 s", s => Frame(s, AnimationState.Idle, 0.5)),
        };

        // A pack with a blink image shows when the next blink falls; the frame is taken in the middle of it.
        if (create() is PngSpritePack)
        {
            cells.Add(new("Idle · blink", "mid-blink", s =>
            {
                s.Render(AnimationState.Idle, TimeSpan.Zero);
                var at = ((PngSpritePack)s.Source).NextBlinkAt + TimeSpan.FromMilliseconds(60);
                s.Render(AnimationState.Idle, at);
                return at.TotalSeconds;
            }));
        }

        cells.AddRange(
        [
            new("Listening", "t = 0.5 s", s => Frame(s, AnimationState.Listening, 0.5)),
            new("Thinking", "t = 2 s (label after 1.5 s)", s => Frame(s, AnimationState.Thinking, 2.0)),
            new("Moving", "t = 0.17 s (bob)", s => Frame(s, AnimationState.Moving, 0.17)),
            new("Pointing", "target right", s => Frame(s, AnimationState.Pointing, 1.2), Target: Side.Right),
            new("Celebrate", "t = 0.17 s (top of hop 1)", s => Frame(s, AnimationState.Celebrate, 0.175)),
            new("Confused", "t = 0.4 s", s => Frame(s, AnimationState.Confused, 0.4)),
            new("Paused", "t = 1 s", s => Frame(s, AnimationState.Paused, 1.0)),
            new("Annoyed", "t = 0.6 s", s => Frame(s, AnimationState.Annoyed, 0.6)),
        ]);
        return cells;
    }

    private static List<Cell> FacingLeft() =>
    [
        new("Moving ←", "travelling left", s => Facing(s, AnimationState.Moving, 0.17)),
        new("Pointing ←", "target left", s => Facing(s, AnimationState.Pointing, 1.2), Target: Side.Left),
        new("Thinking ←", "t = 2 s", s => Facing(s, AnimationState.Thinking, 2.0)),
        new("Confused ←", "t = 0.4 s", s => Facing(s, AnimationState.Confused, 0.4)),
        new("Paused ←", "t = 1 s", s => Facing(s, AnimationState.Paused, 1.0)),
    ];

    private static List<Cell> Reactions() =>
    [
        new("Hover", "happy look (Listening)", s => Frame(s, AnimationState.Listening, 0.3)),
        new("Click", "squash + heart, at the press", s =>
        {
            s.Squash();
            s.Effects.Heart();
            return Frame(s, AnimationState.Idle, 0.5);
        }),
        new("5 clicks in 3 s", "pout (Annoyed) for 2 s", s => Frame(s, AnimationState.Annoyed, 0.2)),
        new("Drag →", "drag pose, leaning (600 px/s)", s =>
        {
            s.DragVelocity = 600;
            return Frame(s, AnimationState.Moving, 0.3);
        }),
        new("Drag ←", "leaning the other way", s =>
        {
            s.DragVelocity = -600;
            return Frame(s, AnimationState.Moving, 0.3);
        }),
        new("Drop", "settle bounce, at the drop", s =>
        {
            s.Settle();
            return Frame(s, AnimationState.Idle, 0.5);
        }),
    ];

    private static List<Cell> Sizes() =>
    [
        new("Small", $"{PetMetrics.EdgeDips(PetSize.Small)} DIP", s => Frame(s, AnimationState.Idle, 0.5), PetMetrics.EdgeDips(PetSize.Small)),
        new("Medium", $"{PetMetrics.EdgeDips(PetSize.Medium)} DIP", s => Frame(s, AnimationState.Idle, 0.5), PetMetrics.EdgeDips(PetSize.Medium)),
        new("Large", $"{PetMetrics.EdgeDips(PetSize.Large)} DIP", s => Frame(s, AnimationState.Idle, 0.5), PetMetrics.EdgeDips(PetSize.Large)),
    ];

    private static double Frame(SpriteStage stage, AnimationState state, double seconds)
    {
        stage.Render(state, TimeSpan.Zero);
        stage.Render(state, TimeSpan.FromSeconds(seconds));
        return seconds;
    }

    private static double Facing(SpriteStage stage, AnimationState state, double seconds)
    {
        stage.FacingLeft = true;
        return Frame(stage, state, seconds);
    }

    private static void DrawCell(Canvas root, Cell cell, Func<ISpriteSource> create, double x, double y)
    {
        var box = new Border { Width = CellWidth - 8, Height = CellHeight, Background = CellBack, CornerRadius = new CornerRadius(6) };
        Place(root, box, x, y);

        var stage = new SpriteStage(create());
        var time = cell.Pose(stage);

        // Like the pet window: the design square scaled to the size's edge.
        var edge = Math.Min(cell.Edge, CellHeight - 4);
        var host = new ContentPresenter
        {
            Content = stage.View,
            Width = SpriteStage.DesignSize,
            Height = SpriteStage.DesignSize,
            LayoutTransform = new ScaleTransform(edge / SpriteStage.DesignSize, edge / SpriteStage.DesignSize),
        };
        var left = cell.Target switch
        {
            Side.Right => x + 6,
            Side.Left => x + CellWidth - 8 - edge - 6,
            _ => x + ((CellWidth - 8 - edge) / 2),
        };
        var top = y + CellHeight - edge - 2;
        Place(root, new Rectangle { Width = edge, Height = edge, Stroke = new SolidColorBrush(Color.FromArgb(0x50, 0x55, 0x5B, 0x66)), StrokeDashArray = [2, 3], StrokeThickness = 0.5 }, left, top);
        // The pet window is exactly this square: whatever leaves it is cut off in the app, so it is here too.
        Place(root, new Border { Width = edge, Height = edge, ClipToBounds = true, Child = host }, left, top);

        if (cell.Target is { } side)
        {
            // The overlay arrow starts at the hand anchor (as PetMover.HandAnchor computes it) and runs to the ring.
            var hand = stage.AnchorsFor(AnimationState.Pointing).Hand;
            var start = new Point(left + (edge * hand.X / 100), top + (edge * hand.Y / 100));
            var ring = side == Side.Right
                ? new Rect(x + CellWidth - 8 - 40, start.Y - 14, 34, 28)
                : new Rect(x + 6, start.Y - 14, 34, 28);
            Place(root, new Rectangle { Width = ring.Width, Height = ring.Height, RadiusX = 5, RadiusY = 5, Stroke = Brushes.OrangeRed, StrokeThickness = 2 }, ring.X, ring.Y);
            var end = new Point(side == Side.Right ? ring.Left - 2 : ring.Right + 2, start.Y);
            root.Children.Add(Arrow(start, end));
            Place(root, new Ellipse { Width = 6, Height = 6, Fill = Brushes.Red, Stroke = Brushes.White, StrokeThickness = 1 }, start.X - 3, start.Y - 3);
        }

        Place(root, new TextBlock { Text = cell.Caption, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Ink }, x + 2, y + CellHeight + 2);
        var note = cell.Note.Length > 0 ? cell.Note : string.Create(CultureInfo.InvariantCulture, $"t = {time:0.##} s");
        Place(root, new TextBlock { Text = note, FontSize = 10, Foreground = Muted }, x + 2, y + CellHeight + 17);
    }

    private static Path Arrow(Point from, Point to)
    {
        var direction = to - from;
        var length = direction.Length;
        if (length > 0.1)
        {
            direction /= length;
        }

        var normal = new Vector(-direction.Y, direction.X);
        var head = to - (direction * 7);
        var geometry = new PathGeometry();
        var line = new PathFigure { StartPoint = from, IsClosed = false };
        line.Segments.Add(new LineSegment(head, true));
        geometry.Figures.Add(line);
        var tip = new PathFigure { StartPoint = to, IsClosed = true, IsFilled = true };
        tip.Segments.Add(new LineSegment(head + (normal * 4), true));
        tip.Segments.Add(new LineSegment(head - (normal * 4), true));
        geometry.Figures.Add(tip);
        return new Path { Data = geometry, Stroke = Brushes.OrangeRed, Fill = Brushes.OrangeRed, StrokeThickness = 2 };
    }

    private static void Place(Canvas canvas, UIElement element, double left, double top)
    {
        Canvas.SetLeft(element, left);
        Canvas.SetTop(element, top);
        canvas.Children.Add(element);
    }
}
