namespace Pet.Reasoning;

/// <summary>
/// A provider that can check its settings with one tiny text-only request (no screenshot, no screen model): the settings
/// window's "Test connection" button, pressed by the user. Providers without a network destination do not implement it.
/// </summary>
public interface IConnectionTest
{
    /// <summary>Sends one short text request.</summary>
    /// <returns>A one-line result for the user ("Connected: claude-sonnet-5-5 answered").</returns>
    /// <exception cref="Pet.Common.Reasoning.VisionModelException">The request failed; the message says why.</exception>
    Task<string> TestConnectionAsync(CancellationToken cancellationToken);
}
