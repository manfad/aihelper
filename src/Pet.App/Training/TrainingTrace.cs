using Pet.Engine;

namespace Pet.App.Training;

/// <summary>Passes every transcript entry on, and lets the training shots read each step's outcome from it.</summary>
/// <param name="inner">The session transcript.</param>
/// <param name="shots">The training shots.</param>
internal sealed class TrainingTrace(ISessionTrace inner, TrainingShots shots) : ISessionTrace
{
    /// <inheritdoc />
    public void Begin(string task)
    {
        inner.Begin(task);
        shots.Begin(task);
    }

    /// <inheritdoc />
    public void Record(string kind, object? data)
    {
        inner.Record(kind, data);
        shots.Observe(kind, data);
    }
}
