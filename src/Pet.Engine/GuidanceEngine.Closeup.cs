using Pet.Common.Geometry;
using Pet.Common.Perception;
using Pet.Common.Reasoning;
using Pet.Engine.Targeting;

namespace Pet.Engine;

/// <summary>
/// Close-ups for the model (plan sections 6.2 and 5.4), taken through the observer, never by the engine itself:
/// <list type="bullet">
/// <item>The two-image trick: when the resolver is not sure (several equal candidates, or a confidence below 0.6), the
/// model is asked once per step with the full frame plus a close-up of the candidates at up to twice the full frame's
/// scale. A pick with a confidence of at least 0.6 is pointed at; otherwise (or when the call fails) the person gets the
/// candidate chips as before.</item>
/// <item>Dialog crops: a verification triggered by a dialog that is on screen sends a close-up of the dialog window instead
/// of the full frame; a <c>point</c> target in the reply is mapped from the dialog back to the scope area.</item>
/// </list>
/// </summary>
public sealed partial class GuidanceEngine
{
    /// <summary>Close-ups are at most this many times the scale of the full frame (and never above screen resolution).</summary>
    public const double CloseupZoom = 2.0;

    private const double CloseupMarginDips = 48;

    private bool _clarifyAsked;
    private nint _dialog;

    /// <summary>The resolver is unsure: ask the model once with a close-up, then point at its pick or ask the person.</summary>
    private async Task ClarifyAsync(StepResponse step, TargetResolution.Ambiguous ambiguous, ScreenObservation observation, CancellationToken work)
    {
        var candidates = ambiguous.Candidates;
        var keys = candidates.Select((c, i) => c.ElementId is { Length: > 0 } id ? id : $"c{i + 1}").ToList();
        if (_clarifyAsked)
        {
            EnterClarifying(ambiguous.Question, [.. candidates.Select(c => c.Label)], candidates);
            return;
        }

        _clarifyAsked = true;
        var started = _clock.GetTimestamp();
        ClarifyResponse? reply = null;
        PixelRect? area = null;
        ModelImage? crop = null;
        try
        {
            area = Around(candidates.Select(c => c.Rect), observation.Screen);
            crop = await CloseupAsync(area.Value, observation, work);
            reply = await _services.Model.ResolveAmbiguityAsync(
                new ClarifyRequest
                {
                    Task = _task,
                    Instruction = step.Instruction,
                    Candidates = [.. candidates.Select((c, i) => new ClarifyCandidate(keys[i], c.Label, c.Rect))],
                    Screen = observation.Screen,
                    Image = observation.Image,
                    Crop = crop,
                    CropArea = crop is null ? null : area,
                },
                work);
            work.ThrowIfCancellationRequested();
        }
        catch (Exception ex) when (ex is VisionModelException or ScreenObservationException && !work.IsCancellationRequested)
        {
            // The person can still choose; nothing is lost.
            _trace.Record("clarify-model-error", new { message = ex.Message });
        }

        var index = reply?.ChosenId is { } chosenId ? keys.IndexOf(chosenId) : -1;
        _trace.Record("clarify-model", new
        {
            candidates = candidates.Count,
            crop = crop is null ? null : area,
            chosen = index >= 0 ? candidates[index].Label : null,
            confidence = reply?.Confidence,
            modelMs = Ms(_clock.GetElapsedTime(started)),
        });

        if (index >= 0 && reply!.Confidence >= TargetResolver.MinConfidence)
        {
            var chosen = candidates[index];
            await ArriveAsync(step, chosen, chosen.Rect, [], observation, work);
            return;
        }

        EnterClarifying(reply?.Question is { Length: > 0 } question ? question : ambiguous.Question, [.. candidates.Select(c => c.Label)], candidates);
    }

    /// <summary>
    /// The image and area a verification sends: a close-up of <paramref name="dialog"/> when it is on screen in this
    /// observation, otherwise the full frame (area null).
    /// </summary>
    private async Task<(ModelImage Image, PixelRect? Area)> VerifyImageAsync(ScreenObservation observation, nint dialog, CancellationToken work)
    {
        if (dialog == 0 || observation.Screen.Windows.FirstOrDefault(w => w.Hwnd == dialog) is not { } window)
        {
            return (observation.Image, null);
        }

        var area = window.Rect.Intersect(observation.Screen.Area);
        if (area.IsEmpty || area == observation.Screen.Area)
        {
            return (observation.Image, null);
        }

        try
        {
            if (await CloseupAsync(area, observation, work) is { } crop)
            {
                _trace.Record("dialog-closeup", new { window = window.Id, area });
                return (crop, area);
            }
        }
        catch (ScreenObservationException ex) when (ex is not ScreenUnavailableException)
        {
            _trace.Record("dialog-closeup-error", new { message = ex.Message });
        }

        return (observation.Image, null);
    }

    /// <summary>A close-up of <paramref name="area"/> at up to twice the scale of the observation's full frame.</summary>
    private async Task<ModelImage?> CloseupAsync(PixelRect area, ScreenObservation observation, CancellationToken work)
    {
        var full = observation.Screen.Area;
        var fullScale = full.Width > 0 ? observation.Image.Size.Width / (double)full.Width : 1.0;
        using var permit = _services.Gate.TryAcquire();
        if (permit is null)
        {
            return null;
        }

        var image = await _services.Observer.CaptureAreaAsync(area, Math.Min(1.0, fullScale * CloseupZoom), permit, work);
        work.ThrowIfCancellationRequested();
        return image;
    }

    /// <summary>The candidates' rectangles with a margin, inside the scope area.</summary>
    private static PixelRect Around(IEnumerable<PixelRect> rects, ScreenModel screen)
    {
        var list = rects.Where(r => !r.IsEmpty).ToList();
        var area = screen.Area.IsEmpty ? new PixelRect(0, 0, screen.Monitor.W, screen.Monitor.H) : screen.Area;
        if (list.Count == 0)
        {
            return area;
        }

        var union = PixelRect.FromEdges(list.Min(r => r.Left), list.Min(r => r.Top), list.Max(r => r.Right), list.Max(r => r.Bottom));
        var margin = Math.Max(ScreenGeometry.ToPixels(CloseupMarginDips, screen.Monitor.Dpi), Math.Max(union.Width, union.Height) / 4);
        var inflated = ScreenGeometry.Inflate(union, margin).Intersect(area);
        return inflated.IsEmpty ? area : inflated;
    }

    /// <summary>A step planned on a close-up of <paramref name="closeup"/>: its point target re-expressed as fractions of <paramref name="area"/>.</summary>
    private static StepResponse FromCloseup(StepResponse step, PixelRect closeup, PixelRect area)
    {
        if (step.Target is not { Kind: TargetKind.Point, Point: { } point } target || area.Width <= 0 || area.Height <= 0)
        {
            return step;
        }

        var x = (closeup.Left + (point.X * closeup.Width) - area.Left) / area.Width;
        var y = (closeup.Top + (point.Y * closeup.Height) - area.Top) / area.Height;
        return step with { Target = target with { Point = new NormalizedPoint(Math.Clamp(x, 0, 1), Math.Clamp(y, 0, 1)) } };
    }
}
