using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Weir.Abstractions;
using Weir.Contracts;
using Weir.ControlPlane.Sqlite;
using Weir.Core;
using Weir.Host;
using Weir.Host.Options;
using Xunit;

namespace Weir.Tests;

// Editing an endpoint evicts the cached responses of the instance that served the edit, and only that
// one. Every other instance reloaded the new definition on its next poll but went on serving bodies
// rendered from the old one until the TTL expired, so "a change never serves stale data" held on one
// node out of N. The reload is where the news arrives, so the eviction belongs there too.
public class CatalogRefreshEvictionTests : IDisposable
{
    /// <summary>How long a test waits for a background tick before giving up.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    /// <summary>Throwaway databases this test opened; each is removed when the test ends.</summary>
    private readonly List<TempSqliteDatabase> _databases = [];

    /// <summary>Removes the databases this test created.</summary>
    public void Dispose()
    {
        foreach (var database in _databases)
        {
            database.Dispose();
        }

        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task A_Definition_Edited_On_Another_Instance_Evicts_This_Instance_Cache()
    {
        // The catalog answers with a newer revision from the second load on, which is what this instance
        // sees when someone edits the endpoint through a different one.
        var catalog = new FakeCatalog(Endpoint(new DateTimeOffset(2026, 7, 17, 12, 0, 0, TimeSpan.Zero)));
        catalog.ChangeOnLoad(2, Endpoint(new DateTimeOffset(2026, 7, 17, 12, 5, 0, TimeSpan.Zero)));
        var cache = new RecordingCache();

        using var service = Service(catalog, cache);
        await service.StartAsync(CancellationToken.None);
        var evicted = await cache.FirstEviction.WaitAsync(Timeout);
        await service.StopAsync(CancellationToken.None);

        Assert.Equal(CacheKey.RoutePrefix("orders/get"), evicted);
    }

    [Fact]
    public async Task A_Reload_That_Finds_Nothing_Changed_Keeps_The_Cache()
    {
        // The guard on the fix above: a reload happens every ReloadSeconds forever, so evicting on one
        // that found no change would empty the cache on a timer and quietly turn caching off.
        var catalog = new FakeCatalog(Endpoint(new DateTimeOffset(2026, 7, 17, 12, 0, 0, TimeSpan.Zero)));
        var cache = new RecordingCache();

        using var service = Service(catalog, cache);
        await service.StartAsync(CancellationToken.None);
        await catalog.Reached(3).WaitAsync(Timeout);
        await service.StopAsync(CancellationToken.None);

        Assert.Empty(cache.Evictions);
    }

    [Fact]
    public async Task An_Endpoint_That_Leaves_The_Catalog_Evicts_Too()
    {
        // Deleted or disabled, the route stops resolving, so the entries are unreachable rather than
        // wrong - until it is re-created or re-enabled inside the TTL. The cache is keyed by route, not
        // by endpoint id, so the returning endpoint would be handed the old one's bodies.
        var catalog = new FakeCatalog(Endpoint(new DateTimeOffset(2026, 7, 17, 12, 0, 0, TimeSpan.Zero)));
        catalog.ChangeOnLoad(2, null);
        var cache = new RecordingCache();

        using var service = Service(catalog, cache);
        await service.StartAsync(CancellationToken.None);
        var evicted = await cache.FirstEviction.WaitAsync(Timeout);
        await service.StopAsync(CancellationToken.None);

        Assert.Equal(CacheKey.RoutePrefix("orders/get"), evicted);
    }

    [Fact]
    public async Task A_Purge_On_Another_Instance_Empties_This_Instance_Cache()
    {
        // A purge changes no definition, so nothing about it moves UpdatedAt and the reload above has
        // nothing to notice: before the stamp, pressing "Purge cache" emptied exactly one cache out of N
        // and the rest served what they had until the TTL ran out.
        var store = NewStore();
        var catalog = new FakeCatalog(Endpoint(new DateTimeOffset(2026, 7, 17, 12, 0, 0, TimeSpan.Zero)));
        catalog.RunOnLoad(2, () => store.RecordCachePurgeAsync(["orders/get"], DateTimeOffset.UtcNow));
        var cache = new RecordingCache();

        using var service = Service(catalog, cache, store);
        await service.StartAsync(CancellationToken.None);
        var evicted = await cache.FirstEviction.WaitAsync(Timeout);
        await service.StopAsync(CancellationToken.None);

        Assert.Equal(CacheKey.RoutePrefix("orders/get"), evicted);
    }

    [Fact]
    public async Task An_Already_Seen_Purge_Does_Not_Evict_Again()
    {
        // The stamp is a timestamp that stays put, not an event that fires once. Read naively it would
        // re-evict on every reload from then on, which is the cache switching itself off with extra
        // steps - the same trap as evicting on an unchanged definition, one table further along.
        var store = NewStore();
        await store.RecordCachePurgeAsync(["orders/get"], DateTimeOffset.UtcNow);
        var catalog = new FakeCatalog(Endpoint(new DateTimeOffset(2026, 7, 17, 12, 0, 0, TimeSpan.Zero)));
        var cache = new RecordingCache();

        using var service = Service(catalog, cache, store);
        await service.StartAsync(CancellationToken.None);
        await catalog.Reached(3).WaitAsync(Timeout);
        await service.StopAsync(CancellationToken.None);

        Assert.Empty(cache.Evictions);
    }

    /// <summary>
    /// Runtime settings written through one instance reach another on its next reload tick: the same
    /// timer that carries endpoint edits carries the settings document, so an operator's change in the
    /// admin panel is not stranded on the pod that received the PUT.
    /// </summary>
    /// <returns>The completed check.</returns>
    [Fact]
    public async Task A_Settings_Change_Made_On_Another_Instance_Reaches_This_Instance()
    {
        var store = NewStore();
        var settings = new RuntimeSettings(store, Options.Create(new WeirDataPlaneOptions { MaxRows = 5 }));
        await settings.InitializeAsync();
        var catalog = new FakeCatalog(Endpoint(new DateTimeOffset(2026, 7, 17, 12, 0, 0, TimeSpan.Zero)));
        catalog.RunOnLoad(2, () => store.SaveSettingsJsonAsync("{\"maxRows\":42}"));
        var cache = new RecordingCache();

        using var service = Service(catalog, cache, store, settings);
        await service.StartAsync(CancellationToken.None);
        var deadline = DateTime.UtcNow + Timeout;
        while (settings.Current.MaxRows != 42 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
        }

        await service.StopAsync(CancellationToken.None);
        Assert.Equal(42, settings.Current.MaxRows);
    }

    /// <summary>Builds the service under test with the shortest interval its options allow.</summary>
    /// <param name="catalog">The catalog to reload.</param>
    /// <param name="cache">The cache to evict from.</param>
    /// <param name="store">The store to read purge stamps from; a throwaway one when not supplied.</param>
    /// <param name="settings">Runtime settings to reload; real settings over the same store when not supplied.</param>
    /// <returns>The service, not yet started.</returns>
    private CatalogRefreshService Service(FakeCatalog catalog, RecordingCache cache, IControlPlaneStore? store = null, IRuntimeSettings? settings = null)
    {
        var actualStore = store ?? NewStore();
        return new(
            catalog,
            actualStore,
            cache,
            settings ?? new RuntimeSettings(actualStore, Options.Create(new WeirDataPlaneOptions())),
            Options.Create(new CatalogRefreshOptions { ReloadSeconds = 1 }),
            NullLogger<CatalogRefreshService>.Instance);
    }

    /// <summary>
    /// Opens a real control-plane store on a throwaway database rather than faking one. The purge stamp
    /// has to survive a round trip through an actual table to be worth anything - that is the whole
    /// point of it - so the store is the part least worth stubbing out here.
    /// </summary>
    /// <returns>The initialized store.</returns>
    private SqliteControlPlaneStore NewStore()
    {
        var database = new TempSqliteDatabase("weir-purge");
        _databases.Add(database);
        var store = new SqliteControlPlaneStore(Options.Create(database.Options), TimeProvider.System);
        store.InitializeAsync().GetAwaiter().GetResult();
        return store;
    }

    /// <summary>Builds the one endpoint these tests use, at a given revision.</summary>
    /// <param name="updatedAt">The revision stamp the store would have written on save.</param>
    /// <returns>The definition.</returns>
    private static EndpointDefinition Endpoint(DateTimeOffset updatedAt) => new()
    {
        Id = Guid.Parse("11111111-1111-1111-1111-111111111111"),
        Route = "orders/get",
        ConnectionName = "main",
        ObjectName = "usp_GetOrder",
        UpdatedAt = updatedAt,
    };

    /// <summary>
    /// An <see cref="IEndpointCatalog"/> whose contents change on a chosen load, standing in for an edit
    /// made through another instance and picked up by this one's next poll.
    /// </summary>
    private sealed class FakeCatalog : IEndpointCatalog
    {
        /// <summary>Completes when the load count reaches the awaited figure.</summary>
        private readonly TaskCompletionSource<int> _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>The load count that completes <see cref="_reached"/>; zero when nobody is waiting.</summary>
        private int _target;

        /// <summary>The load from which <see cref="_next"/> replaces the current contents; zero for never.</summary>
        private int _changeAt;

        /// <summary>The load on which <see cref="_action"/> runs; zero for never.</summary>
        private int _runAt;

        /// <summary>Work to run mid-reload, standing in for something another instance did just then.</summary>
        private Func<Task>? _action;

        /// <summary>What the catalog holds from <see cref="_changeAt"/> on; null means the endpoint is gone.</summary>
        private EndpointDefinition? _next;

        /// <summary>How many times <see cref="LoadAsync"/> has been called.</summary>
        private int _loads;

        /// <summary>Creates the catalog holding one endpoint.</summary>
        /// <param name="endpoint">The endpoint the catalog starts with.</param>
        internal FakeCatalog(EndpointDefinition endpoint) => All = [endpoint];

        /// <inheritdoc />
        public IReadOnlyList<EndpointDefinition> All { get; private set; }

        /// <summary>Replaces the contents from a given load onwards.</summary>
        /// <param name="load">The 1-based load on which the change becomes visible.</param>
        /// <param name="endpoint">The new definition, or null to drop the endpoint entirely.</param>
        internal void ChangeOnLoad(int load, EndpointDefinition? endpoint)
        {
            _changeAt = load;
            _next = endpoint;
        }

        /// <summary>Returns a task that completes once <see cref="LoadAsync"/> has run this many times.</summary>
        /// <param name="loads">The load count to wait for.</param>
        /// <returns>The task.</returns>
        internal Task<int> Reached(int loads)
        {
            _target = loads;
            return _reached.Task;
        }

        /// <summary>
        /// Runs <paramref name="action"/> during a given load, before the caller goes on to look at the
        /// purge stamps. That ordering is the point: it lands the change strictly between one reload and
        /// the next, so the test never races the timer.
        /// </summary>
        /// <param name="load">The 1-based load to run it on.</param>
        /// <param name="action">The work to run.</param>
        internal void RunOnLoad(int load, Func<Task> action)
        {
            _runAt = load;
            _action = action;
        }

        /// <inheritdoc />
        public async Task LoadAsync(CancellationToken cancellationToken = default)
        {
            var loads = ++_loads;
            if (_changeAt > 0 && loads >= _changeAt)
            {
                All = _next is null ? [] : [_next];
            }

            if (_runAt > 0 && loads == _runAt && _action is not null)
            {
                await _action();
            }

            if (_target > 0 && loads >= _target)
            {
                _reached.TrySetResult(loads);
            }
        }

        /// <inheritdoc />
        public bool TryResolve(string method, string route, out EndpointMatch match)
        {
            match = default;
            return false;
        }
    }

    /// <summary>An <see cref="IResponseCache"/> that records the prefixes it was asked to evict.</summary>
    private sealed class RecordingCache : IResponseCache
    {
        /// <summary>Completes with the first prefix evicted.</summary>
        private readonly TaskCompletionSource<string> _first = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Every prefix evicted, in order.</summary>
        internal List<string> Evictions { get; } = [];

        /// <summary>The first prefix evicted; never completes if nothing is.</summary>
        internal Task<string> FirstEviction => _first.Task;

        /// <inheritdoc />
        public ValueTask<CachedResponse?> GetAsync(string key, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<CachedResponse?>(null);

        /// <inheritdoc />
        public ValueTask SetAsync(string key, CachedResponse entry, TimeSpan ttl, CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;

        /// <inheritdoc />
        public ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        /// <inheritdoc />
        public ValueTask RemoveByPrefixAsync(string keyPrefix, CancellationToken cancellationToken = default)
        {
            Evictions.Add(keyPrefix);
            _first.TrySetResult(keyPrefix);
            return ValueTask.CompletedTask;
        }
    }
}
