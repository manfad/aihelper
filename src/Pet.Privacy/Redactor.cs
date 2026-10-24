using Pet.Common.Geometry;
using Pet.Common.Perception;
using Pet.Common.Settings;

namespace Pet.Privacy;

/// <summary>What the opt-in redaction blurs (plan section 7).</summary>
/// <param name="EditControls">Blur the contents of edit boxes (and password fields).</param>
/// <param name="PiiText">Blur text OCR reads as an e-mail address, phone number or card number.</param>
/// <param name="Keep">
/// The target of the current "type" step: the edit box the user is asked to type into stays readable (and keeps its value
/// for the local check), so the step can be verified. Null when the step is not a typing step.
/// </param>
public sealed record RedactionOptions(bool EditControls, bool PiiText, PixelRect? Keep = null)
{
    /// <summary>Nothing is blurred.</summary>
    public static RedactionOptions None { get; } = new(false, false);

    /// <summary>True when any redaction is on.</summary>
    public bool Any => EditControls || PiiText;

    /// <summary>The options the user chose in settings, keeping <paramref name="keep"/> readable.</summary>
    public static RedactionOptions From(PetSettings settings, PixelRect? keep = null) =>
        new(settings.RedactEditControls, settings.RedactPiiText, keep);
}

/// <summary>A frame after <see cref="Redactor.Redact"/>.</summary>
/// <param name="Model">The screen model with redacted parts removed: edit values dropped, blurred OCR words replaced.</param>
/// <param name="Blurred">The screen rectangles that were blurred.</param>
/// <param name="Ran">True when any redaction was on (even if nothing matched).</param>
public sealed record RedactionResult(ScreenModel Model, IReadOnlyList<PixelRect> Blurred, bool Ran);

/// <summary>
/// Removes what must not be seen from a frame before anything downstream (model, debug storage) sees it (plan sections 4.1
/// and 7): <see cref="BlackOut"/> paints excluded windows black (always), and <see cref="Redact"/> blurs edit boxes and
/// personal data found by OCR (opt-in), after the blackout.
/// </summary>
public static class Redactor
{
    /// <summary>Replaces an OCR word that was blurred, so the text cannot survive in a saved screen model either.</summary>
    public const string RedactedWord = "[redacted]";

    /// <summary>Blacks out every rectangle in <paramref name="rects"/>, clipped to the frame.</summary>
    /// <returns>The number of rectangles that touched the frame and were painted.</returns>
    public static int BlackOut(IRedactableFrame frame, IEnumerable<PixelRect> rects)
    {
        var painted = 0;
        foreach (var rect in rects)
        {
            var clipped = rect.Intersect(frame.Bounds);
            if (clipped.IsEmpty)
            {
                continue;
            }

            frame.FillBlack(clipped);
            painted++;
        }

        return painted;
    }

    /// <summary>
    /// The opt-in redaction: blurs edit boxes (except <see cref="RedactionOptions.Keep"/>) and OCR'd e-mail, phone and card
    /// numbers in <paramref name="frame"/>, and returns <paramref name="model"/> without what was blurred (edit values
    /// dropped, blurred OCR words replaced by <see cref="RedactedWord"/>). With no redaction on, nothing changes.
    /// </summary>
    public static RedactionResult Redact(IRedactableFrame frame, ScreenModel model, RedactionOptions options)
    {
        if (!options.Any)
        {
            return new RedactionResult(model, [], Ran: false);
        }

        var edits = options.EditControls
            ? model.Windows.SelectMany(w => w.Elements).Where(e => IsEditable(e) && !IsKept(e.Rect, options.Keep)).Select(e => e.Rect).ToList()
            : [];
        var pii = options.PiiText && model.Text is { } lines ? lines.SelectMany(PiiPatterns.Find).ToList() : [];
        var blurred = edits.Concat(pii).Select(r => r.Intersect(frame.Bounds)).Where(r => !r.IsEmpty).Distinct().ToList();
        foreach (var rect in blurred)
        {
            frame.Blur(rect);
        }

        return new RedactionResult(Strip(model, options, blurred), blurred, Ran: true);
    }

    private static bool IsEditable(UiElementInfo element) => element.IsPassword || element.Type == "Edit";

    /// <summary>The kept target matches an element when either one's centre lies inside the other.</summary>
    private static bool IsKept(PixelRect rect, PixelRect? keep) =>
        keep is { } k && (k.Contains(ScreenGeometry.Centre(rect)) || rect.Contains(ScreenGeometry.Centre(k)));

    private static ScreenModel Strip(ScreenModel model, RedactionOptions options, IReadOnlyList<PixelRect> blurred)
    {
        var windows = options.EditControls
            ? model.Windows.Select(w => w with
            {
                Elements = [.. w.Elements.Select(e => IsEditable(e) && e.Value is not null && !IsKept(e.Rect, options.Keep) ? e with { Value = null } : e)],
            }).ToList()
            : model.Windows;
        var text = model.Text?.Select(line =>
        {
            if (!line.Words.Any(w => blurred.Any(b => b.Intersects(w.Rect))))
            {
                return line;
            }

            return TextLine.Of([.. line.Words.Select(w => blurred.Any(b => b.Intersects(w.Rect)) ? w with { Text = RedactedWord } : w)]);
        }).ToList();
        return model with { Windows = windows, Text = text };
    }
}
