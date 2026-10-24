using Pet.Common.Geometry;
using Pet.Engine;

namespace Pet.App.Guidance;

/// <summary>Interim <see cref="IPetMover"/> that leaves the pet where it is; replaced by the animated mover.</summary>
internal sealed class StayPutMover : IPetMover
{
    /// <inheritdoc />
    public Task MoveBesideAsync(PixelRect target, IReadOnlyList<PixelRect> avoid, CancellationToken cancellationToken) =>
        Task.CompletedTask;
}
