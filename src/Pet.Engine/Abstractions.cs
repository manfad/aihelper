using Pet.Common.Geometry;
using Pet.Common.Perception;
using Pet.Common.Reasoning;
using Pet.Privacy;

namespace Pet.Engine;

/// <summary>One look at the screen as the engine needs it: the filtered model and the encoded screenshot.</summary>
/// <param name="Screen">The screen model after scope and exclusion filtering.</param>
/// <param name="Image">The redacted scope area, encoded for the model.</param>
public sealed record ScreenObservation(ScreenModel Screen, ModelImage Image);

/// <summary>Reads the screen under a capture permit. Implemented by the shell over the perception pipeline.</summary>
public interface IScreenObserver
{
    /// <summary>Observes the current scope.</summary>
    /// <param name="permit">Capture permission; revoking it cancels the read.</param>
    /// <param name="cancellationToken">Cancelled when a newer command supersedes this one.</param>
    /// <exception cref="ScreenObservationException">The screen could not be read (scope gone, scan timed out).</exception>
    Task<ScreenObservation> ObserveAsync(CapturePermit permit, CancellationToken cancellationToken);
}

/// <summary>The screen could not be read; the message is phrased for the user.</summary>
public sealed class ScreenObservationException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Moves the pet beside a target. Implemented by the shell (it owns the pet window).</summary>
public interface IPetMover
{
    /// <summary>Travels beside <paramref name="target"/> without covering it or <paramref name="avoid"/>; completes on arrival.</summary>
    /// <param name="target">The target rectangle in physical pixels.</param>
    /// <param name="avoid">"Likely next" controls not to cover.</param>
    /// <param name="cancellationToken">Stops the movement where it is.</param>
    Task MoveBesideAsync(PixelRect target, IReadOnlyList<PixelRect> avoid, CancellationToken cancellationToken);
}

/// <summary>Everything the engine talks to, as abstractions.</summary>
/// <param name="Model">The vision model provider.</param>
/// <param name="Observer">Reads the screen.</param>
/// <param name="Resolver">Resolves targets against a screen model.</param>
/// <param name="Mover">Moves the pet.</param>
/// <param name="Gate">The capture gate the engine opens while it may capture.</param>
public sealed record GuidanceServices(
    IVisionModel Model,
    IScreenObserver Observer,
    Targeting.ITargetResolver Resolver,
    IPetMover Mover,
    CaptureGate Gate);
