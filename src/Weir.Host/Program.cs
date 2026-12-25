// Weir host composition root: wires the control plane, engine, connector and telemetry, configures
// admin JWT authentication, rate limiting, CORS and OpenTelemetry export, runs startup
// initialization, and maps the data plane, admin API and health.
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Context;
using StackExchange.Redis;
using Weir.Abstractions;
using Weir.Caching.Redis;
using Weir.Connectors.PostgreSql;
using Weir.Connectors.SqlServer;
using Weir.Contracts;
using Weir.ControlPlane.PostgreSql;
using Weir.ControlPlane.SqlServer;
using Weir.ControlPlane.Sqlite;
using Weir.Core;
using Weir.Diagnostics;
using Weir.Host;
using Weir.Host.Grpc;
using Weir.Host.Health;
using Weir.Host.Http;
using Weir.Host.Audit;
using Weir.Host.Configuration;
using Weir.Host.Options;
using Weir.Host.Plugins;
using Weir.Host.Realtime;
using Weir.Host.RequestLogging;
using Weir.Host.Security;
// Microsoft.AspNetCore.HttpOverrides has its own IPNetwork, deprecated in favour of the BCL one that
// KnownIPNetworks takes. Both namespaces are in scope here, so name the one we mean.
using IPNetwork = System.Net.IPNetwork;

var builder = WebApplication.CreateBuilder(args);

// Docker Swarm secrets and mounted Kubernetes Secret volumes are files. A *_FILE environment
// variable names the file whose contents become the value of the same configuration key without the
// suffix (Weir__Jwt__SigningKey_FILE=/run/secrets/weir-jwt -> Weir:Jwt:SigningKey). The source is
// added after the default providers, so it overrides a plain environment variable of the same key.
// Files are read once here at startup; values are never logged.
builder.Configuration.AddInMemoryCollection(EnvironmentFileSecrets.Read(Environment.GetEnvironmentVariables()));

// Graceful drain on SIGTERM: a streaming call may run up to RequestTimeoutSeconds, far past the 30 s
// host default, so a container deployment sets the drain window to cover it. Zero or absent keeps
// the host default.
var shutdownTimeoutSeconds = builder.Configuration.GetValue<int?>("Weir:ShutdownTimeoutSeconds");
if (shutdownTimeoutSeconds is > 0)
{
    builder.Services.Configure<Microsoft.Extensions.Hosting.HostOptions>(options =>
        options.ShutdownTimeout = TimeSpan.FromSeconds(shutdownTimeoutSeconds.Value));
}

// Structured logging via Serilog: a rolling file sink (directory, interval, size, retention and format
// from Weir:Logging) plus an optional console sink. Configured before the container is built so every
// component logs through it.
var loggingOptions = builder.Configuration.GetSection("Weir:Logging").Get<WeirLoggingOptions>() ?? new WeirLoggingOptions();
builder.Services.Configure<WeirLoggingOptions>(builder.Configuration.GetSection("Weir:Logging"));
builder.Host.UseSerilog((context, _, config) =>
    Weir.Host.Logging.SerilogSetup.Apply(config, loggingOptions, context.HostingEnvironment.ContentRootPath));

// Cap the data-plane request body so a large (or chunked, length-less) body cannot exhaust memory.
// Zero or less leaves Kestrel's own default in place.
var dataPlaneLimits = builder.Configuration.GetSection("Weir:DataPlane").Get<WeirDataPlaneOptions>() ?? new WeirDataPlaneOptions();
if (dataPlaneLimits.MaxRequestBodyBytes > 0)
{
    builder.WebHost.ConfigureKestrel(kestrel => kestrel.Limits.MaxRequestBodySize = dataPlaneLimits.MaxRequestBodyBytes);
}

// Optional split of the two surfaces onto listeners of their own (Weir:Ports): the endpoint API on
// one port, the admin surface (admin API, dashboard hub and admin PWA) on another, so an edge proxy
// can publish one and not the other. With neither port set nothing here changes: the host listens
// wherever ASPNETCORE_URLS says and serves every surface from that one port.
var portRouting = builder.Configuration.GetSection(PortRoutingOptions.SectionName).Get<PortRoutingOptions>()
    ?? new PortRoutingOptions();
builder.Services.AddOptions<PortRoutingOptions>()
    .Bind(builder.Configuration.GetSection(PortRoutingOptions.SectionName))
    .Validate(
        o => PortRouting.IsValidPort(o.AdminPort) && PortRouting.IsValidPort(o.DataPlanePort) && PortRouting.IsValidPort(o.MainPort),
        "Weir:Ports entries must each be a port between 1 and 65535.")
    .ValidateOnStart();

var portSplit = default(PortSplit);
if (portRouting.Enabled)
{
    // Both listeners are bound here deliberately. As soon as a listener is configured in code,
    // Kestrel stops using the addresses from ASPNETCORE_URLS, so the surface that was not split off
    // would silently lose its listener too. The port it keeps is read from those URLs.
    var mainPort = portRouting.MainPort
        ?? PortRoutingOptions.ResolveMainPort(builder.Configuration[WebHostDefaults.ServerUrlsKey]);
    portSplit = PortRouting.Resolve(portRouting, mainPort);

    builder.WebHost.ConfigureKestrel(kestrel =>
    {
        kestrel.ListenAnyIP(portSplit.DataPlanePort);
        if (portSplit.AdminPort != portSplit.DataPlanePort)
        {
            kestrel.ListenAnyIP(portSplit.AdminPort);
        }
    });
}

// The control-plane store is selectable: SQLite (default, single-node), or a shared server database
// (PostgreSQL or SQL Server) for high-availability deployments where several instances run against one
// control database.
var controlPlaneSection = builder.Configuration.GetSection("Weir:ControlPlane");
var controlPlaneProvider = controlPlaneSection.GetValue<string>("Provider") ?? "Sqlite";
var highAvailability = builder.Configuration.GetValue<bool>("Weir:HighAvailability");
if (string.Equals(controlPlaneProvider, "Postgres", StringComparison.OrdinalIgnoreCase) ||
    string.Equals(controlPlaneProvider, "PostgreSql", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddWeirControlPlanePostgres(options => controlPlaneSection.Bind(options));
}
else if (string.Equals(controlPlaneProvider, "SqlServer", StringComparison.OrdinalIgnoreCase) ||
         string.Equals(controlPlaneProvider, "MsSql", StringComparison.OrdinalIgnoreCase))
{
    // SQL Server is a shared server database, so - like PostgreSQL - it is valid for HA (several
    // instances against one control database); no single-node guard needed.
    builder.Services.AddWeirControlPlaneSqlServer(options => controlPlaneSection.Bind(options));
}
else
{
    // The SQLite control plane is single-node. An HA deployment (several instances behind a load
    // balancer) must share one control database, so enforce the PostgreSQL control plane when HA is
    // declared rather than silently running instances with divergent, per-node SQLite files.
    if (highAvailability)
    {
        throw new InvalidOperationException(
            "Weir:HighAvailability is enabled but the control plane is SQLite, which is single-node. " +
            "Set Weir:ControlPlane:Provider = Postgres or SqlServer (and a shared connection string) so every instance " +
            "shares one control database, or clear Weir:HighAvailability for a single-node deployment.");
    }

    builder.Services.AddWeirControlPlaneSqlite(options => controlPlaneSection.Bind(options));
}

builder.Services.AddWeirCore(options =>
    builder.Configuration.GetSection("Weir:DataConnections").Bind(options.Connections));

// Response caching has independent connection settings from the distributed rate limiter.
var responseCacheProvider = builder.Configuration["Weir:ResponseCache:Provider"] ?? "Memory";
if (string.Equals(responseCacheProvider, "Redis", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddOptions<RedisResponseCacheOptions>()
        .Bind(builder.Configuration.GetSection(RedisResponseCacheOptions.SectionName));
    builder.Services.AddWeirRedisResponseCache();
    builder.Services.AddHostedService<RedisResponseCacheHealthService>();
}
else if (!string.Equals(responseCacheProvider, "Memory", StringComparison.OrdinalIgnoreCase))
{
    throw new InvalidOperationException("Weir:ResponseCache:Provider must be Memory or Redis.");
}

builder.Services.AddWeirSqlServer();
builder.Services.AddWeirPostgreSql();
builder.Services.AddWeirDiagnostics();

// Load any configured plugins (e.g. third-party connectors) so they can register services before
// the container is built. A bootstrap logger is used because the app is not built yet.
using (var pluginBootstrapLoggerFactory = LoggerFactory.Create(logging =>
    logging.AddConfiguration(builder.Configuration.GetSection("Logging")).AddConsole()))
{
    PluginLoader.LoadConfiguredPlugins(
        builder.Services, builder.Configuration, pluginBootstrapLoggerFactory.CreateLogger("Weir.Plugins"));
}

builder.Services.AddMemoryCache();
builder.Services.Configure<AdminBootstrapOptions>(builder.Configuration.GetSection("Weir:Admin"));
builder.Services.AddSingleton<IApiKeyFloodGuard, ApiKeyFloodGuard>();
// Registered whatever Weir:Mtls says, because the authenticator depends on it unconditionally. With
// mTLS off the gate still answers correctly: no certificate ever arrives, so a key whose policy asks
// for one cannot be satisfied and is refused - a refusal in the closing direction, which is the right
// way for that mistake to land.
builder.Services.AddSingleton<ClientCertificateGate>();
builder.Services.AddSingleton<IApiKeyAuthenticator, ApiKeyAuthenticator>();

// Per-API-key rate limiter: in-memory (per instance) by default, or a distributed Redis-backed limiter
// (shared across instances for HA) when Weir:RateLimit:RedisConnectionString is set.
builder.Services.Configure<RateLimitOptions>(builder.Configuration.GetSection("Weir:RateLimit"));
var redisConnectionString = builder.Configuration["Weir:RateLimit:RedisConnectionString"];
if (!string.IsNullOrWhiteSpace(redisConnectionString))
{
    builder.Services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisConnectionString));
    builder.Services.AddSingleton<IApiKeyRateLimiter, RedisApiKeyRateLimiter>();
}
else
{
    builder.Services.AddSingleton<IApiKeyRateLimiter, ApiKeyRateLimiter>();
}

// Opt-in data-plane auditing: one background writer drains a non-blocking queue to the store.
builder.Services.AddOptions<AuditOptions>()
    .Bind(builder.Configuration.GetSection("Weir:Audit"))
    .Validate(o => o.QueueCapacity > 0, "Weir:Audit:QueueCapacity must be greater than zero.")
    .ValidateOnStart();
builder.Services.AddSingleton<DataPlaneAuditor>();
builder.Services.AddSingleton<IDataPlaneAuditor>(sp => sp.GetRequiredService<DataPlaneAuditor>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<DataPlaneAuditor>());

// Background pruning of old audit entries, per the runtime AuditRetentionDays setting.
builder.Services.AddHostedService<AuditRetentionService>();

// Data-plane request log: a background writer drains a non-blocking queue to the store, and a call
// observer records every call (with the slow flag) when logging is enabled. Registered as an
// IWeirCallObserver so the engine notifies it around each call, on both the /api path and admin "try it".
builder.Services.AddSingleton<RequestLogSink>();
builder.Services.AddSingleton<IRequestLogSink>(sp => sp.GetRequiredService<RequestLogSink>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<RequestLogSink>());
builder.Services.AddSingleton<IWeirCallObserver, RequestLogObserver>();

// The call path shared by every transport that is not HTTP (WebSocket, gRPC): route resolution,
// transport check, scopes and grants, rate limit, engine, error mapping.
builder.Services.AddSingleton<DataPlaneDispatcher>();

// The gRPC door. Kestrel already speaks HTTP/1.1 and HTTP/2 on the same port (over TLS by ALPN, and on
// cleartext by the connection preface), so this adds a service rather than a listener.
builder.Services.AddGrpc();

// Data-plane limits, HTTP security, admin sign-in lockout, and (for HA) periodic catalog reload.
builder.Services.AddOptions<WeirDataPlaneOptions>()
    .Bind(builder.Configuration.GetSection("Weir:DataPlane"))
    .Validate(
        o => o.MaxRows >= 0 && o.RequestTimeoutSeconds >= 0 && o.MaxTvpRows >= 0 && o.MaxImportRows >= 0 && o.MaxRequestBodyBytes >= 0 &&
            o.ResponseCacheMaxBytes >= 0 && o.ResponseCacheMaxBytes <= SettingsBounds.ResponseCacheMaxBytes.Max &&
            o.ResponseCacheMaxEntryBytes >= 0 && o.ResponseCacheMaxEntryBytes <= SettingsBounds.ResponseCacheMaxEntryBytes.Max &&
            o.ResponseCacheMaxEntries >= 0 && o.ResponseCacheMaxEntries <= SettingsBounds.ResponseCacheMaxEntries.Max &&
            o.ActiveResponseBufferMaxBytes >= 0 && o.ActiveResponseBufferMaxBytes <= SettingsBounds.ActiveResponseBufferMaxBytes.Max &&
            o.BufferedResponseMaxBytes >= 0 && o.BufferedResponseMaxBytes <= SettingsBounds.BufferedResponseMaxBytes.Max &&
            o.ResponseCacheWriteMaxPendingCount >= SettingsBounds.ResponseCacheWriteMaxPendingCount.Min && o.ResponseCacheWriteMaxPendingCount <= SettingsBounds.ResponseCacheWriteMaxPendingCount.Max &&
            o.ResponseCacheWriteMaxPendingBytes >= SettingsBounds.ResponseCacheWriteMaxPendingBytes.Min && o.ResponseCacheWriteMaxPendingBytes <= SettingsBounds.ResponseCacheWriteMaxPendingBytes.Max &&
            o.ResponseCacheWriteTimeoutMilliseconds >= SettingsBounds.ResponseCacheWriteTimeoutMilliseconds.Min && o.ResponseCacheWriteTimeoutMilliseconds <= SettingsBounds.ResponseCacheWriteTimeoutMilliseconds.Max,
        "Weir:DataPlane limits must be non-negative and cache/buffer bounds must be within their supported ranges.")
    .ValidateOnStart();
builder.Services.Configure<SecurityOptions>(builder.Configuration.GetSection("Weir:Security"));
builder.Services.AddOptions<AdminSecurityOptions>()
    .Bind(builder.Configuration.GetSection("Weir:Admin"))
    .Validate(o => o.MaxFailedLogins >= 0 && o.LockoutMinutes >= 0, "Weir:Admin lockout settings must not be negative.")
    .Validate(
        o => o.PasswordIterations >= PasswordHasher.MinimumIterations,
        $"Weir:Admin:PasswordIterations must be at least {PasswordHasher.MinimumIterations}.")
    .ValidateOnStart();
// Reverse-proxy trust. Weir keeps the raw socket address unless proxies are named explicitly, because
// X-Forwarded-For is caller-supplied: trusting it from anywhere would let an attacker forge a fresh
// address per request and slip the sign-in throttle entirely.
var networkOptions = builder.Configuration.GetSection("Weir:Network").Get<NetworkOptions>() ?? new NetworkOptions();
builder.Services.AddOptions<NetworkOptions>()
    .Bind(builder.Configuration.GetSection("Weir:Network"))
    .Validate(
        o =>
        {
            o.ParseTrustedProxies(out _, out _, out var invalid);
            return invalid.Count == 0;
        },
        "Weir:Network:TrustedProxies entries must each be an IP address or a CIDR network, e.g. '10.0.0.7' or '10.0.0.0/8'.")
    .Validate(o => o.ForwardLimit >= 1, "Weir:Network:ForwardLimit must be at least 1.")
    .ValidateOnStart();

// Client certificates (mTLS), off unless Weir:Mtls:Mode says otherwise. Two deployments are served:
// TLS terminated here, where the certificate is on the connection, and TLS terminated by a reverse
// proxy, where it can only arrive in a header the proxy sets - and that header is believed only from
// a proxy named in Weir:Network:TrustedProxies, which is why this section leans on that one.
var mtlsOptions = builder.Configuration.GetSection(MtlsOptions.SectionName).Get<MtlsOptions>() ?? new MtlsOptions();
builder.Services.AddSingleton<IValidateOptions<MtlsOptions>, MtlsOptionsValidator>();
builder.Services.AddOptions<MtlsOptions>()
    .Bind(builder.Configuration.GetSection(MtlsOptions.SectionName))
    .Validate(
        o => !o.ReadsForwardedHeader || networkOptions.Enabled,
        "Weir:Mtls:ForwardedCertificateHeader is set but Weir:Network:TrustedProxies is empty, so no "
        + "forwarded certificate could ever be believed. Name the proxies, or drop the header.")
    .ValidateOnStart();

if (mtlsOptions.Enabled)
{
    builder.Services.AddSingleton<ClientCertificateReader>();

    // AllowCertificate, never RequireCertificate, even at Mode=Require: the same listener serves the
    // admin PWA, and a TLS-level requirement would make an operator's browser produce a client
    // certificate just to open the dashboard. The requirement is applied per request instead, which
    // is also the only form of it that works behind a proxy, where Weir terminates no TLS at all.
    // On a plain-HTTP endpoint this configures nothing, so the proxy deployment is unaffected.
    builder.WebHost.ConfigureKestrel(kestrel => kestrel.ConfigureHttpsDefaults(https =>
    {
        https.ClientCertificateMode = Microsoft.AspNetCore.Server.Kestrel.Https.ClientCertificateMode.AllowCertificate;

        // Chain verification is Weir's own (ClientCertificateReader), against the authorities named in
        // Weir:Mtls rather than the machine trust store. Accepting here and deciding there keeps one
        // copy of the rule, and it is the copy that also runs for a forwarded certificate.
        https.ClientCertificateValidation = static (_, _, _) => true;
        https.CheckCertificateRevocation = mtlsOptions.RevocationMode != X509RevocationMode.NoCheck;
    }));
}

if (networkOptions.Enabled)
{
    networkOptions.ParseTrustedProxies(out var trustedProxies, out var trustedNetworks, out _);
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        // Proto as well as For: without it a TLS-terminating proxy leaves Request.Scheme as http, which
        // sends RequireHttps into a redirect loop and puts http:// in the generated OpenAPI server URL.
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = networkOptions.ForwardLimit;

        // The defaults trust loopback; replace them wholesale so only the configured proxies are trusted.
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        foreach (var proxy in trustedProxies)
        {
            options.KnownProxies.Add(proxy);
        }

        foreach (var (prefix, length) in trustedNetworks)
        {
            options.KnownIPNetworks.Add(new IPNetwork(prefix, length));
        }
    });
}

builder.Services.Configure<CatalogRefreshOptions>(builder.Configuration.GetSection("Weir:ControlPlane"));
builder.Services.AddSingleton<ILoginThrottle, PersistedLoginThrottle>();
builder.Services.AddHostedService<CatalogRefreshService>();

// Admin JWT authentication. A configured signing key is hashed to 32 bytes; if none is set an
// ephemeral key is generated (admin sessions then reset on restart).
var jwtOptions = builder.Configuration.GetSection("Weir:Jwt").Get<JwtOptions>() ?? new JwtOptions();

// Fail fast in Production without a stable signing key: an ephemeral key resets admin sessions on
// every restart and, in a multi-instance deployment, tokens issued by one instance are rejected by
// the others.
// In Production the signing key must be present and high-entropy: it is hashed to the HMAC key, so a
// short/guessable value weakens token signing regardless of the hash. In Development a short key (or
// none, which yields an ephemeral key) is acceptable.
if (builder.Environment.IsProduction())
{
    if (string.IsNullOrEmpty(jwtOptions.SigningKey))
    {
        throw new InvalidOperationException(
            "Weir:Jwt:SigningKey must be set in Production. Configure a stable secret (environment or a secret store).");
    }

    if (jwtOptions.SigningKey.Length < 32)
    {
        throw new InvalidOperationException(
            "Weir:Jwt:SigningKey must be at least 32 characters in Production. Configure a high-entropy secret.");
    }
}

var keyBytes = string.IsNullOrEmpty(jwtOptions.SigningKey)
    ? RandomNumberGenerator.GetBytes(32)
    : SHA256.HashData(Encoding.UTF8.GetBytes(jwtOptions.SigningKey));
var signingKey = new SymmetricSecurityKey(keyBytes);

builder.Services.AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection("Weir:Jwt"))
    .Validate(o => o.AccessTokenMinutes > 0, "Weir:Jwt:AccessTokenMinutes must be greater than zero.")
    .ValidateOnStart();
builder.Services.AddSingleton(signingKey);
builder.Services.AddSingleton<JwtTokenService>();

// Admin requests authenticate with either a login JWT or a personal access token. A policy scheme
// inspects the bearer value and forwards a "weadm_"-prefixed token to the access-token handler; every
// other bearer goes to the JWT handler. Both produce the same claim shape (unique_name / role).
const string adminAuthScheme = "AdminAuth";
builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = adminAuthScheme;
        options.DefaultChallengeScheme = adminAuthScheme;
    })
    .AddPolicyScheme(adminAuthScheme, "Admin JWT or personal access token", options =>
    {
        options.ForwardDefaultSelector = context =>
            context.Request.Headers.Authorization.ToString()
                .StartsWith("Bearer " + AdminTokenGenerator.Prefix, StringComparison.OrdinalIgnoreCase)
                ? AdminTokenAuthenticationHandler.SchemeName
                : JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        // Do not remap inbound claim types. The default map renames the short "role" claim to the
        // long ClaimTypes.Role URI, which would no longer match RoleClaimType below and break
        // RequireRole. Keeping claims as-issued makes RoleClaimType / NameClaimType line up.
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKey,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            // The token carries short "role" and "unique_name" claims (see JwtTokenService).
            RoleClaimType = "role",
            NameClaimType = "unique_name",
        };
        options.Events = new JwtBearerEvents
        {
            // WebSockets cannot send an Authorization header, so the SignalR client passes the token as
            // an access_token query parameter on the hub handshake; read it there for hub connections only.
            // The token therefore travels in the URL, which a reverse proxy logs by default: it must be
            // configured not to log the query string for /hubs nor pass it on in Referer (see
            // docs/en/admin-ui.md, "Dashboard").
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(accessToken) &&
                    context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                {
                    context.Token = accessToken;
                }

                return Task.CompletedTask;
            },
            // Re-check the token against the account on every request: a disabled admin, or one whose
            // TokenVersion was bumped (password / role change), has its outstanding JWTs rejected at once.
            OnTokenValidated = async context =>
            {
                var principal = context.Principal;
                var sub = principal?.FindFirst("sub")?.Value;
                var ver = principal?.FindFirst("ver")?.Value;
                if (sub is null || ver is null || !Guid.TryParse(sub, out var adminId))
                {
                    context.Fail("The token is missing required claims.");
                    return;
                }

                var store = context.HttpContext.RequestServices.GetRequiredService<Weir.Abstractions.IControlPlaneStore>();
                var admin = await store.FindAdminByIdAsync(adminId, context.HttpContext.RequestAborted);
                if (admin is null || !admin.Enabled ||
                    !string.Equals(ver, admin.TokenVersion.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal))
                {
                    context.Fail("The token has been revoked.");
                }
            },
        };
    })
    .AddScheme<AuthenticationSchemeOptions, AdminTokenAuthenticationHandler>(
        AdminTokenAuthenticationHandler.SchemeName, null);

// Role-based access: "AdminOnly" gates every change. Read-only endpoints use the default policy,
// so Viewer accounts can see the dashboard, endpoints, keys and audit but cannot modify anything.
builder.Services.AddAuthorizationBuilder()
    .AddPolicy("AdminOnly", policy => policy.RequireRole(AdminRoles.Admin));

// CORS. Two mechanisms, never on the same path.
//
// The data plane (/api, /ws) gets Weir's own middleware, because there a policy can belong to the
// calling key rather than to the server, and a CORS preflight carries no key - so the two halves of
// the exchange have to be answered from different places. Weir:Cors stays the server-wide default
// that a key stating no policy of its own falls back to.
//
// Everything else - the admin API, the served PWA - keeps the framework's CORS middleware with the
// same default policy it had before. The admin surface shares the host origin and so has no CORS
// surface to speak of, but a deployment that was relying on Weir:Cors reaching it would otherwise
// lose that silently, and "find out in production" is not an acceptable way to learn it.
var corsOrigins = builder.Configuration.GetSection("Weir:Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddOptions<WeirCorsOptions>()
    .Bind(builder.Configuration.GetSection(WeirCorsOptions.SectionName))
    .Validate(
        o =>
        {
            o.Validate(out var error);
            return error is null;
        },
        "Weir:Cors sets AllowCredentials together with the wildcard origin '*'. The CORS specification "
        + "forbids that pair and browsers refuse it, so name the origins explicitly or turn "
        + "AllowCredentials off.")
    .ValidateOnStart();
builder.Services.AddSingleton<CorsPolicyIndex>();

if (corsOrigins.Length > 0)
{
    builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
        policy.WithOrigins(corsOrigins).AllowAnyHeader().WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")));
}

// OpenTelemetry: emit the Weir meter and activity source plus ASP.NET Core instrumentation. Export
// over OTLP only when an endpoint is configured (OTEL_EXPORTER_OTLP_ENDPOINT).
var openTelemetry = builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("Weir"))
    .WithMetrics(metrics => metrics
        .AddMeter(WeirInstruments.Name)
        // Npgsql publishes connection-pool metrics (idle/busy connections, pool saturation) on its own
        // meter; subscribing here surfaces PostgreSQL connection-pool telemetry alongside Weir's metrics.
        .AddMeter("Npgsql")
        .AddAspNetCoreInstrumentation())
    .WithTracing(tracing => tracing
        .AddSource(WeirInstruments.Name)
        .AddAspNetCoreInstrumentation());

if (!string.IsNullOrEmpty(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
{
    openTelemetry.UseOtlpExporter();
}

builder.Services.AddHealthChecks()
    .AddCheck<ControlPlaneHealthCheck>("control-plane", tags: ["ready"])
    .AddCheck<DataConnectionsHealthCheck>("data-connections", tags: ["ready"]);

// Response compression for the (often large) JSON result sets and problem+json errors. zstd, Brotli
// and gzip are negotiated from the client's Accept-Encoding; zstd comes first because at the same
// Fastest level it is both smaller and faster than Brotli on a row envelope. Static Blazor assets are
// already precompressed.
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<ZstandardCompressionProvider>();
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
    options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(
        ["application/json", "application/problem+json"]);
});

// Real-time dashboard: a SignalR hub the admin PWA subscribes to, plus a background broadcaster that
// pushes metric and health snapshots so the dashboard no longer polls. The same hub carries the live
// audit feed, which the audit writer publishes to as entries are stored.
builder.Services.AddSignalR();
builder.Services.AddSingleton<DashboardClientTracker>();
builder.Services.AddSingleton<IAuditPublisher, AuditPublisher>();
builder.Services.AddHostedService<MemorySamplingService>();
builder.Services.AddHostedService<DashboardBroadcaster>();

var app = builder.Build();

if (portSplit.Filters)
{
    Weir.Host.Log.PortSplitActive(app.Logger, portSplit.DataPlanePort, portSplit.AdminPort);
}

await WeirStartup.InitializeAsync(app);

if (mtlsOptions.Enabled)
{
    var mtlsMode = mtlsOptions.Mode.ToString();
    var mtlsHeader = string.IsNullOrWhiteSpace(mtlsOptions.ForwardedCertificateHeader)
        ? "none"
        : mtlsOptions.ForwardedCertificateHeader;
    Weir.Host.Log.MtlsEnabled(app.Logger, mtlsMode, mtlsOptions.TrustedCaFiles.Count, mtlsHeader);

    if (mtlsOptions.AllowUnverifiedChain)
    {
        Weir.Host.Log.MtlsChainVerificationDisabled(app.Logger);
    }
}

// Read the client certificate before UseForwardedHeaders, not after. A certificate forwarded by a
// proxy may only be believed when the request really came from a trusted proxy, and once the
// forwarded-headers middleware has replaced RemoteIpAddress with the caller's address that question
// can no longer be answered. A no-op when Weir:Mtls is off.
app.UseWeirClientCertificate();

// Rewrite RemoteIpAddress / Scheme from the proxy's forwarded headers before anything reads them: the
// sign-in throttle keys on the caller's address and the request log records it, so this has to be the
// first middleware or both see the proxy instead. Off unless Weir:Network:TrustedProxies is set.
if (networkOptions.Enabled)
{
    app.UseForwardedHeaders();
}

// Assign or propagate a correlation id, echo it back, and attach it to every log event for the request
// so a single call can be traced across the file logs. Runs first so all downstream logs carry it.
app.Use(async (context, next) =>
{
    // The header is caller input, so it is normalized before it reaches the logs or the response: a line
    // break would forge a second line in a text log, and an unbounded value would ride along in every log
    // event for the request. An unusable value falls back to the request's own trace identifier.
    var correlationId = CorrelationId.Normalize(context.Request.Headers["X-Correlation-ID"].FirstOrDefault())
        ?? context.TraceIdentifier;

    context.Response.Headers["X-Correlation-ID"] = correlationId;
    using (LogContext.PushProperty("CorrelationId", correlationId))
    {
        await next();
    }
});

// One structured summary line per request (method, path, status, elapsed) at Information level.
app.UseSerilogRequestLogging();

// Refuse a surface on a port it does not belong to (Weir:Ports), before anything serves it: before
// the admin PWA's static files and fallback, so the data-plane port answers no admin page, and
// before authentication, so a refusal does not say whether the route behind it exists.
app.UseWeirPortRouting(portSplit);

// Everything but the data plane compresses through the generic middleware (the admin API, the served
// PWA, health). The data plane (/api) is excluded and compresses itself, per endpoint, in
// DataPlaneEndpoints - the generic middleware is all-or-nothing by MIME type and cannot make that
// call per endpoint, and the data plane's routes are dynamic, so there is no route metadata for it to
// read either. StartsWithSegments("/api") does not match the admin API at /admin/api.
app.UseWhen(
    static context => !context.Request.Path.StartsWithSegments("/api"),
    static branch => branch.UseResponseCompression());

// Security: optional HTTPS redirect (off by default; usually TLS is terminated at the proxy), HSTS
// outside Development, and hardening response headers on every response.
var securityOptions = app.Services.GetRequiredService<IOptions<SecurityOptions>>().Value;
if (securityOptions.RequireHttps)
{
    app.UseHttpsRedirection();
}

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers["X-Content-Type-Options"] = "nosniff";
    headers["X-Frame-Options"] = "DENY";
    headers["Referrer-Policy"] = "no-referrer";
    if (!string.IsNullOrEmpty(securityOptions.ContentSecurityPolicy))
    {
        headers["Content-Security-Policy"] = securityOptions.ContentSecurityPolicy;
    }

    await next();
});

app.UseBlazorFrameworkFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = static context =>
    {
        // PWA control files must never be cached by the browser (or a proxy): otherwise it keeps
        // serving a stale service worker / asset manifest and never detects a new deployment, so the
        // "new version available" update notice never fires. Everything else keeps default caching.
        var name = context.File.Name;
        if (name.Equals("service-worker.js", StringComparison.OrdinalIgnoreCase)
            || name.Equals("service-worker-assets.js", StringComparison.OrdinalIgnoreCase)
            || name.Equals("register-sw.js", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".webmanifest", StringComparison.OrdinalIgnoreCase))
        {
            context.Context.Response.Headers.CacheControl = "no-cache, no-store, must-revalidate";
        }
    },
});

// Weir's own CORS on the data plane, the framework's everywhere else - see the note where the
// services were registered for why both exist. UseWhen keeps them off each other's paths.
app.UseWhen(DataPlaneCors.IsDataPlanePath, branch => branch.UseWeirDataPlaneCors());

if (corsOrigins.Length > 0)
{
    app.UseWhen(static context => !DataPlaneCors.IsDataPlanePath(context), branch => branch.UseCors());
}

// The data-plane WebSocket door at /ws. SignalR brings its own for the dashboard hub; a raw socket
// endpoint needs this one, and it does nothing to a request that is not a handshake.
app.UseWebSockets();

app.UseAuthentication();
app.UseAuthorization();

app.MapWeirDataPlane();
app.MapWeirWebSocket();
app.MapGrpcService<WeirGatewayService>();
app.MapWeirAdminApi();
// Real-time dashboard hub; the [Authorize] on the hub gates it to authenticated admins.
app.MapHub<DashboardHub>("/hubs/dashboard");
// Aggregate health, plus Kubernetes-style split: liveness has no checks (process up), readiness runs
// the checks tagged "ready" (control plane and data connections).
app.MapHealthChecks("/health");
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });

// Serve the Blazor WASM admin PWA for any non-API route.
app.MapFallbackToFile("index.html");

app.Run();

/// <summary>Exposed so the integration tests can boot the host with <c>WebApplicationFactory</c>.</summary>
public partial class Program;
