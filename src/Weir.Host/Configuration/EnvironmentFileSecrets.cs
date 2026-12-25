using System.Collections;
using System.Text;

namespace Weir.Host.Configuration;

/// <summary>
/// Resolves environment variables ending in <c>_FILE</c> into configuration values read from the file
/// they name. Docker Swarm secrets and mounted Kubernetes Secret volumes are files rather than
/// environment variables; this lets the host consume them directly instead of through a wrapper
/// entrypoint that would copy secrets back into its own environment.
/// </summary>
internal static class EnvironmentFileSecrets
{
    /// <summary>The suffix that marks an environment variable as a path to a secret file.</summary>
    internal const string Suffix = "_FILE";

    /// <summary>
    /// The largest secret file accepted, guarding against a misconfigured path pointing at a huge
    /// unrelated file. Configuration secrets are small; a megabyte is far beyond any real one.
    /// </summary>
    internal const int MaxFileBytes = 1024 * 1024;

    /// <summary>
    /// Reads every <c>*_FILE</c> environment variable and returns the configuration pairs it
    /// represents. The configuration key is the variable name without <see cref="Suffix"/> and with
    /// <c>__</c> replaced by <c>:</c> (<c>Weir__Jwt__SigningKey_FILE</c> becomes
    /// <c>Weir:Jwt:SigningKey</c>). File contents are trimmed of trailing line breaks only.
    /// </summary>
    /// <param name="environment">The process environment as an <see cref="IDictionary"/>.</param>
    /// <returns>The configuration values read from files, keyed by configuration key.</returns>
    internal static IReadOnlyDictionary<string, string?> Read(IDictionary environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (DictionaryEntry entry in environment)
        {
            if (entry.Key is not string name || !name.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var prefix = name[..^Suffix.Length];
            if (prefix.Length == 0 || entry.Value is not string path || string.IsNullOrWhiteSpace(path))
            {
                throw new InvalidOperationException(
                    $"Environment variable '{name}' must hold the path of the secret file whose contents become its configuration value.");
            }

            values[prefix.Replace("__", ":", StringComparison.Ordinal)] = ReadFile(name, path);
        }

        return values;
    }

    /// <summary>Reads one secret file, trimming trailing line breaks and nothing else.</summary>
    /// <param name="variable">The environment variable that named the file, for error messages.</param>
    /// <param name="path">The file path.</param>
    /// <returns>The secret value.</returns>
    private static string ReadFile(string variable, string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.Length > MaxFileBytes)
            {
                throw new InvalidOperationException(
                    $"Secret file for environment variable '{variable}' ('{path}') exceeds {MaxFileBytes} bytes.");
            }

            return File.ReadAllText(path, Encoding.UTF8).TrimEnd('\r', '\n');
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            // Name the variable and the path so a typo is fixable; the file was not readable, so no
            // secret content can leak into the message or the log.
            throw new InvalidOperationException(
                $"Environment variable '{variable}' points at secret file '{path}', which could not be read: {ex.Message}",
                ex);
        }
    }
}
