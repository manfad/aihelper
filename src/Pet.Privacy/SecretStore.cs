using System.Security.Cryptography;
using System.Text;

namespace Pet.Privacy;

/// <summary>Where an API key in use came from.</summary>
public enum KeySource
{
    /// <summary>No key anywhere.</summary>
    None,

    /// <summary>The DPAPI-protected key stored in settings (set in the settings window).</summary>
    Stored,

    /// <summary>The environment variable.</summary>
    Environment,
}

/// <summary>An API key and where it came from. <see cref="ToString"/> never shows the key.</summary>
/// <param name="Value">The key, or null when there is none.</param>
/// <param name="Source">Where it came from.</param>
public sealed record ResolvedKey(string? Value, KeySource Source)
{
    /// <summary>No key.</summary>
    public static ResolvedKey None { get; } = new(null, KeySource.None);

    /// <summary>The key masked for display ("••••abcd"), or empty when there is none.</summary>
    public string Masked => SecretStore.Mask(Value);

    /// <inheritdoc />
    public override string ToString() => $"{Source} {Masked}";
}

/// <summary>
/// The one place that knows DPAPI (plan section 7): API keys are stored as <see cref="ProtectedData"/> blobs for the
/// current Windows user (<see cref="DataProtectionScope.CurrentUser"/>), base64-encoded in settings. Only this user on this
/// machine can read them back. Keys are never logged and never shown unmasked; this class never writes anything itself.
/// </summary>
public static class SecretStore
{
    // Binds the blobs to this app: another app running as the same user cannot unprotect them without knowing it.
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("aihelper.api-key.v1");

    /// <summary>Protects <paramref name="secret"/> for the current user.</summary>
    /// <returns>The base64 blob to store in settings.</returns>
    /// <exception cref="PlatformNotSupportedException">Not on Windows.</exception>
    public static string Protect(string secret)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secret);
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("API keys can only be stored on Windows (DPAPI).");
        }

        var plain = Encoding.UTF8.GetBytes(secret.Trim());
        try
        {
            return Convert.ToBase64String(ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser));
        }
        finally
        {
            Array.Clear(plain);
        }
    }

    /// <summary>Reads a blob written by <see cref="Protect"/>.</summary>
    /// <returns>The secret, or null when there is no blob or it cannot be read (another user, another machine, corrupt).</returns>
    public static string? Unprotect(string? protectedValue)
    {
        if (string.IsNullOrWhiteSpace(protectedValue) || !OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            var plain = ProtectedData.Unprotect(Convert.FromBase64String(protectedValue), Entropy, DataProtectionScope.CurrentUser);
            try
            {
                var secret = Encoding.UTF8.GetString(plain);
                return string.IsNullOrWhiteSpace(secret) ? null : secret;
            }
            finally
            {
                Array.Clear(plain);
            }
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// The key to use (plan section 8): the stored, protected key when there is one that can be read, otherwise the
    /// environment variable, otherwise none.
    /// </summary>
    /// <param name="protectedValue">The stored blob from settings, or null.</param>
    /// <param name="environmentVariable">The environment variable to fall back to.</param>
    public static ResolvedKey Resolve(string? protectedValue, string environmentVariable)
    {
        if (Unprotect(protectedValue) is { } stored)
        {
            return new ResolvedKey(stored.Trim(), KeySource.Stored);
        }

        var fromEnvironment = Environment.GetEnvironmentVariable(environmentVariable);
        return string.IsNullOrWhiteSpace(fromEnvironment)
            ? ResolvedKey.None
            : new ResolvedKey(fromEnvironment.Trim(), KeySource.Environment);
    }

    /// <summary>A secret for display: four dots and its last four characters (all dots when it is short).</summary>
    public static string Mask(string? secret)
    {
        if (string.IsNullOrWhiteSpace(secret))
        {
            return string.Empty;
        }

        var trimmed = secret.Trim();
        return trimmed.Length <= 8 ? "••••" : "••••" + trimmed[^4..];
    }
}
