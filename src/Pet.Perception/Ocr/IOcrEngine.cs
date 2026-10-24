using Pet.Common.Perception;
using Pet.Perception.Capture;
using Pet.Privacy;

namespace Pet.Perception.Ocr;

/// <summary>
/// Local text recognition over a captured frame (plan section 4.4). Implementations run off the UI thread, read only
/// frames that came through the <see cref="CaptureGate"/> (and were already redacted), and keep everything on the device.
/// </summary>
public interface IOcrEngine
{
    /// <summary>True when recognition can run (for example an OCR language is installed).</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Reads the text of <paramref name="frame"/>: lines of words with physical screen-pixel rectangles, or null when
    /// recognition was skipped (not available). Failing to read is not an error: the caller carries on without text.
    /// </summary>
    /// <param name="frame">The redacted frame.</param>
    /// <param name="permit">The permit the frame was captured under; revoking it cancels the read.</param>
    /// <exception cref="OperationCanceledException">The permit was revoked.</exception>
    Task<IReadOnlyList<TextLine>?> ReadAsync(Frame frame, CapturePermit permit);
}

/// <summary>No OCR: text-based fallbacks stay off (tools and hosts without Windows OCR).</summary>
public sealed class NoOcrEngine : IOcrEngine
{
    /// <summary>The shared instance.</summary>
    public static NoOcrEngine Instance { get; } = new();

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<IReadOnlyList<TextLine>?> ReadAsync(Frame frame, CapturePermit permit) => Task.FromResult<IReadOnlyList<TextLine>?>(null);
}
