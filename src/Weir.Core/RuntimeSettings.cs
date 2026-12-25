using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Weir.Abstractions;
using Weir.Contracts;

namespace Weir.Core;

/// <summary>
/// Holds the current runtime-tunable system settings. Seeded from <c>appsettings.json</c> (via
/// <see cref="WeirDataPlaneOptions"/>) and overlaid with the persisted control-plane document on
/// <see cref="InitializeAsync"/>; components read <see cref="Current"/> on each use so an update from
/// the admin panel takes effect without a restart.
/// </summary>
public interface IRuntimeSettings : IResponseCacheSettings
{
    /// <summary>The current settings snapshot. Reads are lock-free; each update swaps a new immutable value.</summary>
    new WeirSystemSettings Current { get; }

    /// <summary>Adapts the existing runtime contract for provider-independent cache settings.</summary>
    WeirSystemSettings IResponseCacheSettings.Current => Current;

    /// <summary>Loads the persisted settings document, overlaying it on the seeded defaults.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task InitializeAsync(CancellationToken cancellationToken = default);

    /// <summary>Persists and applies a new settings snapshot.</summary>
    /// <param name="settings">The new settings.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task UpdateAsync(WeirSystemSettings settings, CancellationToken cancellationToken = default);

    /// <summary>
    /// Re-reads the persisted settings document and applies it when it differs from the document
    /// already in force. Called by the periodic control-plane refresh so a change saved through
    /// another instance reaches this one; the hot path only ever reads <see cref="Current"/>.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when the snapshot was replaced; false when nothing changed or the document was unreadable.</returns>
    /// <remarks>
    /// The default implementation is a no-op for custom implementations and test doubles that hold a
    /// fixed snapshot; <see cref="RuntimeSettings"/> overrides it to re-read the stored document.
    /// </remarks>
    Task<bool> ReloadAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);
}

/// <summary>Default <see cref="IRuntimeSettings"/> backed by the control-plane store.</summary>
public sealed partial class RuntimeSettings : IRuntimeSettings
{
    /// <summary>JSON options for the persisted settings document.</summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The control-plane store the settings document is persisted in.</summary>
    private readonly IControlPlaneStore _store;

    /// <summary>The current snapshot; published atomically by reference on each update.</summary>
    private volatile WeirSystemSettings _current;

    /// <summary>Logger for a stored document that cannot be parsed; defaults to a no-op logger.</summary>
    private readonly ILogger<RuntimeSettings> _logger;

    /// <summary>
    /// Serializes local updates and background reload application. Never taken on the hot path:
    /// <see cref="Current"/> stays a plain volatile read.
    /// </summary>
    private readonly object _sync = new();

    /// <summary>
    /// Bumped under <see cref="_sync"/> every time a local write publishes a snapshot. A reload that
    /// read the store while a local write was in flight sees the change and discards its older reading
    /// instead of swapping it in over the newer snapshot.
    /// </summary>
    private int _writeGeneration;

    /// <summary>
    /// The raw persisted document this instance last read or wrote, compared by ordinal equality so an
    /// unchanged document costs one string compare and never a deserialization or a snapshot swap.
    /// </summary>
    private string? _appliedJson;

    /// <summary>Creates the service, seeding the snapshot from the bound data-plane options.</summary>
    /// <param name="store">The control-plane store.</param>
    /// <param name="options">The bound data-plane options used as the seed / default values.</param>
    /// <param name="logger">Logger that reports a stored document that cannot be parsed; defaults to a no-op logger.</param>
    public RuntimeSettings(
        IControlPlaneStore store, IOptions<WeirDataPlaneOptions> options, ILogger<RuntimeSettings>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        _store = store;
        _logger = logger ?? NullLogger<RuntimeSettings>.Instance;
        var seed = options.Value;
        _current = new WeirSystemSettings
        {
            MaxRows = seed.MaxRows,
            RequestTimeoutSeconds = seed.RequestTimeoutSeconds,
            MaxTvpRows = seed.MaxTvpRows,
            MaxImportRows = seed.MaxImportRows,
            DefaultApiKeyRateLimitPerMinute = seed.DefaultApiKeyRateLimitPerMinute,
            MaxConcurrentRequestsPerConnection = seed.MaxConcurrentRequestsPerConnection,
            CircuitBreakerFailureThreshold = seed.CircuitBreakerFailureThreshold,
            CircuitBreakerResetSeconds = seed.CircuitBreakerResetSeconds,
            ApiKeyFailureThreshold = seed.ApiKeyFailureThreshold,
            ResponseCacheMaxBytes = seed.ResponseCacheMaxBytes,
            ResponseCacheMaxEntryBytes = seed.ResponseCacheMaxEntryBytes,
            ResponseCacheMaxEntries = seed.ResponseCacheMaxEntries,
            ActiveResponseBufferMaxBytes = seed.ActiveResponseBufferMaxBytes,
            BufferedResponseMaxBytes = seed.BufferedResponseMaxBytes,
            ResponseCacheWriteMaxPendingCount = seed.ResponseCacheWriteMaxPendingCount,
            ResponseCacheWriteMaxPendingBytes = seed.ResponseCacheWriteMaxPendingBytes,
            ResponseCacheWriteTimeoutMilliseconds = seed.ResponseCacheWriteTimeoutMilliseconds,
            MaxBinaryBytes = seed.MaxBinaryBytes,
        };
    }

    /// <inheritdoc />
    public WeirSystemSettings Current => _current;

    /// <inheritdoc />
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var json = await _store.GetSettingsJsonAsync(cancellationToken);
        lock (_sync)
        {
            _appliedJson = null;
            ApplyStoredDocument(json, reloaded: false);
        }
    }

    /// <inheritdoc />
    public async Task UpdateAsync(WeirSystemSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var json = JsonSerializer.Serialize(settings, Json);
        await _store.SaveSettingsJsonAsync(json, cancellationToken);
        lock (_sync)
        {
            _current = settings;
            _appliedJson = json;
            _writeGeneration++;
        }
    }

    /// <inheritdoc />
    public async Task<bool> ReloadAsync(CancellationToken cancellationToken = default)
    {
        var generation = Volatile.Read(ref _writeGeneration);
        var json = await _store.GetSettingsJsonAsync(cancellationToken);
        lock (_sync)
        {
            // A local write published while this read was in flight; its document is newer than the
            // one just read, so drop the reading and let the next tick see the written document.
            if (generation != _writeGeneration)
            {
                return false;
            }

            return ApplyStoredDocument(json, reloaded: true);
        }
    }

    /// <summary>
    /// Applies a stored settings document when it differs from the one already in force. Must be
    /// called under <see cref="_sync"/>.
    /// </summary>
    /// <param name="json">The raw stored document, or null/whitespace when none is stored.</param>
    /// <param name="reloaded">Whether this is a periodic reload (logs an Information entry on swap).</param>
    /// <returns>True when the snapshot was replaced.</returns>
    private bool ApplyStoredDocument(string? json, bool reloaded)
    {
        if (string.IsNullOrWhiteSpace(json) || string.Equals(_appliedJson, json, StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            var stored = JsonSerializer.Deserialize<WeirSystemSettings>(json, Json);
            if (stored is null)
            {
                _appliedJson = json;
                return false;
            }

            _current = stored;
            _appliedJson = json;
            if (reloaded)
            {
                LogSettingsReloaded();
            }

            return true;
        }
        catch (JsonException exception)
        {
            // A malformed document must not prevent startup or reload; keep the settings already in
            // force. Remember the text so the same broken document is reported once, not on every tick.
            _appliedJson = json;
            LogSettingsParseFailed(exception);
            return false;
        }
    }

    /// <summary>Logs that a stored settings document could not be parsed and the previous settings remain in force.</summary>
    /// <param name="exception">The parse failure.</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "Stored runtime settings could not be parsed; the previous settings remain in use until the document is fixed.")]
    private partial void LogSettingsParseFailed(Exception exception);

    /// <summary>Logs that a periodic reload applied a changed settings document from the control plane.</summary>
    [LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "Runtime settings reloaded from the control plane.")]
    private partial void LogSettingsReloaded();
}
