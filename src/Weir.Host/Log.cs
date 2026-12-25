using Microsoft.Extensions.Logging;

namespace Weir.Host;

/// <summary>Source-generated, allocation-free log messages for the host.</summary>
internal static partial class Log
{
    /// <summary>Logs that startup initialization completed.</summary>
    /// <param name="logger">The logger.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Weir control plane initialized and endpoint catalog loaded.")]
    public static partial void Initialized(ILogger logger);

    /// <summary>Logs that the bootstrap admin account was created.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="username">The created admin username.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Bootstrapped initial admin account '{username}'.")]
    public static partial void BootstrappedAdmin(ILogger logger, string username);

    /// <summary>Logs that another instance won the bootstrap race and created the initial admin.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="username">The bootstrap admin username that already exists.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Bootstrap admin '{username}' was created by another instance; continuing startup.")]
    public static partial void BootstrapCreatedByAnotherInstance(ILogger logger, string username);

    /// <summary>Logs an unhandled data-plane error.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The unhandled exception.</param>
    /// <param name="route">The route being served.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled error executing endpoint {route}.")]
    public static partial void DataPlaneError(ILogger logger, Exception exception, string route);

    /// <summary>Logs that a queued data-plane audit entry failed to persist.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to write a data-plane audit entry.")]
    public static partial void AuditWriteFailed(ILogger logger, Exception exception);

    /// <summary>Logs that a stored audit entry could not be pushed to connected dashboards.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Debug, Message = "Failed to push an audit entry to the dashboard hub.")]
    public static partial void AuditPublishFailed(ILogger logger, Exception exception);

    /// <summary>Logs that data-plane audit entries were dropped because the queue was full.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="totalDropped">The cumulative number of dropped entries since start.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Data-plane audit queue is full; {totalDropped} entries dropped so far. Raise Weir:Audit:QueueCapacity or reduce audit volume.")]
    public static partial void AuditEntriesDropped(ILogger logger, long totalDropped);

    /// <summary>Logs that a background prune removed old audit entries.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="deleted">Number of entries deleted.</param>
    /// <param name="retentionDays">The configured retention window in days.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Pruned {deleted} audit entries older than {retentionDays} days.")]
    public static partial void AuditPruned(ILogger logger, int deleted, int retentionDays);

    /// <summary>Logs that a background audit prune failed.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Audit retention prune failed; will retry on the next cycle.")]
    public static partial void AuditPruneFailed(ILogger logger, Exception exception);

    /// <summary>Logs that a queued request-log entry failed to persist.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to write a request-log entry.")]
    public static partial void RequestLogWriteFailed(ILogger logger, Exception exception);

    /// <summary>Logs that request-log entries were dropped because the queue was full.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="totalDropped">The cumulative number of dropped entries since start.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Request-log queue is full; {totalDropped} entries dropped so far.")]
    public static partial void RequestLogEntriesDropped(ILogger logger, long totalDropped);

    /// <summary>Logs that a background prune removed old request-log entries.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="deleted">Number of entries deleted.</param>
    /// <param name="retentionDays">The configured retention window in days.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Pruned {deleted} request-log entries older than {retentionDays} days.")]
    public static partial void RequestLogPruned(ILogger logger, int deleted, int retentionDays);

    /// <summary>Logs a failed admin sign-in (security event).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="username">The username that was attempted.</param>
    /// <param name="client">The client identifier (source IP).</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Admin sign-in failed for '{username}' from {client}.")]
    public static partial void LoginFailed(ILogger logger, string username, string client);

    /// <summary>Logs that a client was locked out after too many failed sign-ins (security event).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="client">The client identifier (source IP).</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Admin sign-in locked out for {client} after repeated failures.")]
    public static partial void LoginLockedOut(ILogger logger, string client);

    /// <summary>Logs that an API key was denied a scope required by an endpoint (security event).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="keyPrefix">The calling key's identifying prefix.</param>
    /// <param name="route">The route that was denied.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "API key {keyPrefix} denied by scope/grant on {route}.")]
    public static partial void DataPlaneForbidden(ILogger logger, string keyPrefix, string route);

    /// <summary>Logs that an API key exceeded its rate limit (security event).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="keyPrefix">The calling key's identifying prefix.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "API key {keyPrefix} exceeded its rate limit.")]
    public static partial void RateLimited(ILogger logger, string keyPrefix);

    /// <summary>Logs that a caller presented too many unresolved keys and was refused pre-lookup (security event).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="caller">The caller's address.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Caller {caller} refused: too many unresolved API keys.")]
    public static partial void ApiKeyFlood(ILogger logger, string caller);
    /// <summary>Logs that a caller presented too many unresolved admin access tokens and was refused pre-lookup (security event).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="caller">The caller's address.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Caller {caller} refused: too many unresolved admin access tokens.")]
    public static partial void AdminTokenFlood(ILogger logger, string caller);



    /// <summary>Logs that the distributed (Redis) rate limiter backend was unavailable; requests fail open.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The Redis failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Distributed rate-limiter backend unavailable; allowing the request (fail-open).")]
    public static partial void RateLimiterBackendUnavailable(ILogger logger, Exception exception);

    /// <summary>Logs that an admin changed the runtime system settings (security-relevant config change).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="actor">The admin that made the change.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Runtime settings updated by {actor}.")]
    public static partial void SettingsChanged(ILogger logger, string? actor);

    /// <summary>Logs that a periodic endpoint-catalog reload failed.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Periodic endpoint-catalog reload failed; keeping the previous snapshot.")]
    public static partial void CatalogReloadFailed(ILogger logger, Exception exception);

    /// <summary>Logs that a periodic runtime-settings reload failed.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Periodic runtime-settings reload failed; keeping the previous settings.")]
    public static partial void SettingsReloadFailed(ILogger logger, Exception exception);

    /// <summary>Logs that no bootstrap admin credentials were configured, so no admin is created at start.</summary>
    /// <param name="logger">The logger.</param>
    [LoggerMessage(Level = LogLevel.Debug, Message = "No bootstrap admin credentials configured; no admin account is created at start.")]
    public static partial void BootstrapNotConfigured(ILogger logger);

    /// <summary>Logs that bootstrap was skipped because the control plane already holds admin accounts.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="admins">How many admin accounts already exist.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Bootstrap admin skipped: the control plane already has {admins} admin account(s).")]
    public static partial void BootstrapSkipped(ILogger logger, int admins);

    /// <summary>
    /// Logs that the configured bootstrap admin password was rejected while the control plane holds no
    /// admin at all, so nobody can sign in until it is fixed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="reason">Why the password was rejected.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Bootstrap admin not created: {reason} No admin account exists, so nobody can sign in. Set a stronger Weir:Admin:Password or create an admin another way.")]
    public static partial void BootstrapPasswordRejectedNoAdmins(ILogger logger, string reason);

    /// <summary>Logs that a plugin was loaded and registered.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">The plugin name.</param>
    /// <param name="path">The plugin assembly path.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Loaded plugin '{name}' from {path}.")]
    public static partial void PluginLoaded(ILogger logger, string name, string path);

    /// <summary>Logs that a configured plugin assembly could not be found.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="path">The configured plugin path.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Plugin assembly not found at {path}; skipping.")]
    public static partial void PluginNotFound(ILogger logger, string path);

    /// <summary>Logs that a plugin assembly contained no plugin entry point.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="path">The plugin assembly path.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Assembly {path} contains no IWeirPlugin implementation; skipping.")]
    public static partial void PluginNoEntryPoint(ILogger logger, string path);

    /// <summary>Logs that a plugin failed to load.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    /// <param name="path">The plugin assembly path.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to load plugin from {path}.")]
    public static partial void PluginLoadFailed(ILogger logger, Exception exception, string path);

    /// <summary>Logs that schema introspection for objects failed on a connection.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    /// <param name="connection">The connection name.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Introspection of objects failed for connection {connection}.")]
    public static partial void IntrospectObjectsFailed(ILogger logger, Exception exception, string connection);

    /// <summary>Logs that schema introspection for parameters failed.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    /// <param name="schema">The schema name.</param>
    /// <param name="objectName">The object name.</param>
    /// <param name="connection">The connection name.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Introspection of parameters failed for {schema}.{objectName} on {connection}.")]
    public static partial void IntrospectParametersFailed(ILogger logger, Exception exception, string schema, string objectName, string connection);

    /// <summary>Logs that a single-endpoint sync failed.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    /// <param name="endpointId">The endpoint id.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Sync failed for endpoint {endpointId}.")]
    public static partial void SyncEndpointFailed(ILogger logger, Exception exception, Guid endpointId);

    /// <summary>Logs that a bulk object-set load failed during sync.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    /// <param name="connection">The connection name.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to load objects for connection {connection} during sync.")]
    public static partial void SyncObjectLoadFailed(ILogger logger, Exception exception, string connection);

    /// <summary>Logs that a per-endpoint sync failed during bulk sync.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    /// <param name="endpointId">The endpoint id.</param>
    /// <param name="route">The endpoint route.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Sync failed for endpoint {endpointId} ({route}) during bulk sync.")]
    public static partial void BulkSyncEndpointFailed(ILogger logger, Exception exception, Guid endpointId, string route);

    /// <summary>Logs that the two Weir surfaces were bound to separate listeners.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataPlanePort">The port the data plane answers on.</param>
    /// <param name="adminPort">The port the admin surface answers on.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Weir:Ports splits the surfaces onto separate listeners: the data plane answers on {dataPlanePort} and the admin surface on {adminPort}. Weir binds both listeners itself, so ASPNETCORE_URLS is ignored.")]
    public static partial void PortSplitActive(ILogger logger, int dataPlanePort, int adminPort);

    /// <summary>Logs that a request was refused because its surface does not belong on the port it arrived on.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="path">The requested path.</param>
    /// <param name="localPort">The local port the request arrived on.</param>
    [LoggerMessage(Level = LogLevel.Debug, Message = "Refused a request to {path} on port {localPort}: that surface is bound to another listener.")]
    public static partial void PortRequestRefused(ILogger logger, string path, int localPort);

    /// <summary>Logs that client-certificate authentication is switched on, and in which mode.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="mode">The configured mode.</param>
    /// <param name="authorities">How many certificate authorities were loaded.</param>
    /// <param name="forwardedHeader">The header a trusted proxy may forward a certificate in, or "none".</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Client certificates (mTLS) are enabled in {mode} mode with {authorities} configured authorities; forwarded certificate header: {forwardedHeader}.")]
    public static partial void MtlsEnabled(ILogger logger, string mode, int authorities, string forwardedHeader);

    /// <summary>
    /// Logs that chain verification is switched off. A warning rather than information: it removes
    /// the server's half of the mTLS check, and it must not reach production unnoticed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Weir:Mtls:AllowUnverifiedChain is set, so a client certificate is accepted even when its chain does not verify. Only a key's own policy then limits which certificate is accepted.")]
    public static partial void MtlsChainVerificationDisabled(ILogger logger);

    /// <summary>Logs that a presented client certificate was refused before any key was considered.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="thumbprint">The refused certificate's thumbprint.</param>
    /// <param name="reason">Why the chain was not acceptable.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Refused client certificate {thumbprint}: {reason}.")]
    public static partial void MtlsChainRejected(ILogger logger, string thumbprint, string reason);

    /// <summary>Logs that a forwarded certificate header could not be parsed.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="reason">Why the value was unusable.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Ignored a forwarded client certificate header: {reason}.")]
    public static partial void MtlsForwardedCertificateUnusable(ILogger logger, string reason);

    /// <summary>
    /// Logs that a certificate header arrived from an address that is not a configured proxy, and was
    /// therefore ignored. A security event: this is an attempt at the one control mTLS provides.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="header">The header that was present.</param>
    /// <param name="remoteAddress">The peer that sent it.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Ignored header {header} from {remoteAddress}: a forwarded client certificate is only believed from a proxy listed in Weir:Network:TrustedProxies.")]
    public static partial void MtlsForwardedCertificateFromUntrustedPeer(ILogger logger, string header, string remoteAddress);

    /// <summary>
    /// Logs that a valid key was refused over its client-certificate policy. A security event, like a
    /// scope or grant refusal, and recorded at the same level.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="keyPrefix">The refused key's identifying prefix.</param>
    /// <param name="reason">Why the policy refused.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Refused API key {keyPrefix}: {reason}.")]
    public static partial void MtlsCallRefused(ILogger logger, string keyPrefix, string reason);

    /// <summary>
    /// Logs that the per-key CORS index could not be rebuilt from the control plane. The index then
    /// answers "no CORS headers", so an operator whose cross-origin calls just stopped working needs
    /// to be able to find this line.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to rebuild the per-key CORS index; preflight requests will be answered with no CORS headers until it succeeds.")]
    public static partial void CorsIndexRebuildFailed(ILogger logger, Exception exception);
}
