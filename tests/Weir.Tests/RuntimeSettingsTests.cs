using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Weir.Contracts;
using Weir.ControlPlane.Sqlite;
using Weir.Core;
using Xunit;

namespace Weir.Tests;

public class RuntimeSettingsTests : IDisposable
{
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

    /// <summary>Opens a store on a fresh throwaway database.</summary>
    /// <returns>The store, not yet initialized.</returns>
    private SqliteControlPlaneStore NewStore()
    {
        var database = new TempSqliteDatabase("weir-settings");
        _databases.Add(database);
        return new SqliteControlPlaneStore(Options.Create(database.Options), TimeProvider.System);
    }

    [Fact]
    public async Task Seeds_From_Options_When_Nothing_Stored()
    {
        var store = NewStore();
        await store.InitializeAsync();

        var settings = new RuntimeSettings(store, Options.Create(new WeirDataPlaneOptions
        {
            MaxRows = 5, MaxTvpRows = 7, ResponseCacheMaxEntryBytes = 4096, ResponseCacheMaxEntries = 123,
            ActiveResponseBufferMaxBytes = 1048576, BufferedResponseMaxBytes = 524288,
            ResponseCacheWriteMaxPendingCount = 11, ResponseCacheWriteMaxPendingBytes = 1024, ResponseCacheWriteTimeoutMilliseconds = 333
        }));
        await settings.InitializeAsync();

        Assert.Equal(5, settings.Current.MaxRows);
        Assert.Equal(7, settings.Current.MaxTvpRows);
        Assert.Equal(4096, settings.Current.ResponseCacheMaxEntryBytes);
        Assert.Equal(123, settings.Current.ResponseCacheMaxEntries);
        Assert.Equal(1048576, settings.Current.ActiveResponseBufferMaxBytes);
        Assert.Equal(524288, settings.Current.BufferedResponseMaxBytes);
        Assert.Equal(11, settings.Current.ResponseCacheWriteMaxPendingCount);
        Assert.Equal(1024, settings.Current.ResponseCacheWriteMaxPendingBytes);
        Assert.Equal(333, settings.Current.ResponseCacheWriteTimeoutMilliseconds);
    }

    [Fact]
    public async Task Update_Persists_And_Reloads_Across_Instances()
    {
        var store = NewStore();
        await store.InitializeAsync();

        var first = new RuntimeSettings(store, Options.Create(new WeirDataPlaneOptions { MaxRows = 5 }));
        await first.InitializeAsync();
        await first.UpdateAsync(new WeirSystemSettings
        {
            MaxRows = 9, RequestTimeoutSeconds = 12, ResponseCacheMaxEntryBytes = 8192, ResponseCacheMaxEntries = 456,
            ActiveResponseBufferMaxBytes = 2097152, BufferedResponseMaxBytes = 1048576,
            ResponseCacheWriteMaxPendingCount = 22, ResponseCacheWriteMaxPendingBytes = 2048, ResponseCacheWriteTimeoutMilliseconds = 444
        });
        Assert.Equal(9, first.Current.MaxRows);

        // A fresh instance over the same store loads the persisted values, overriding its seed.
        var second = new RuntimeSettings(store, Options.Create(new WeirDataPlaneOptions { MaxRows = 5 }));
        await second.InitializeAsync();
        Assert.Equal(9, second.Current.MaxRows);
        Assert.Equal(12, second.Current.RequestTimeoutSeconds);
        Assert.Equal(8192, second.Current.ResponseCacheMaxEntryBytes);
        Assert.Equal(456, second.Current.ResponseCacheMaxEntries);
        Assert.Equal(2097152, second.Current.ActiveResponseBufferMaxBytes);
        Assert.Equal(1048576, second.Current.BufferedResponseMaxBytes);
        Assert.Equal(22, second.Current.ResponseCacheWriteMaxPendingCount);
        Assert.Equal(2048, second.Current.ResponseCacheWriteMaxPendingBytes);
        Assert.Equal(444, second.Current.ResponseCacheWriteTimeoutMilliseconds);
    }

    /// <summary>Old persisted settings gain safe cache bounds without a database migration.</summary>
    /// <returns>The completed persistence check.</returns>
    [Fact]
    public async Task Old_Document_Gains_Default_Cache_Bounds()
    {
        var store = NewStore();
        await store.InitializeAsync();
        await store.SaveSettingsJsonAsync("{\"MaxRows\":42}");
        var settings = new RuntimeSettings(store, Options.Create(new WeirDataPlaneOptions()));
        await settings.InitializeAsync();
        Assert.Equal(16_777_216, settings.Current.ResponseCacheMaxEntryBytes);
        Assert.Equal(10_000, settings.Current.ResponseCacheMaxEntries);
        Assert.Equal(268_435_456, settings.Current.ActiveResponseBufferMaxBytes);
        Assert.Equal(134_217_728, settings.Current.BufferedResponseMaxBytes);
        Assert.Equal(64, settings.Current.ResponseCacheWriteMaxPendingCount);
        Assert.Equal(33_554_432, settings.Current.ResponseCacheWriteMaxPendingBytes);
        Assert.Equal(1000, settings.Current.ResponseCacheWriteTimeoutMilliseconds);
    }

    [Fact]
    public async Task Reload_Picks_Up_A_Change_Saved_By_Another_Instance()
    {
        var store = NewStore();
        await store.InitializeAsync();
        var first = new RuntimeSettings(store, Options.Create(new WeirDataPlaneOptions { MaxRows = 5 }));
        await first.InitializeAsync();
        var second = new RuntimeSettings(store, Options.Create(new WeirDataPlaneOptions { MaxRows = 5 }));
        await second.InitializeAsync();
        Assert.Equal(5, second.Current.MaxRows);

        // One instance saves a new document; the other learns it only on its next periodic reload.
        await first.UpdateAsync(new WeirSystemSettings { MaxRows = 9, RequestTimeoutSeconds = 12 });
        Assert.Equal(5, second.Current.MaxRows);
        Assert.True(await second.ReloadAsync());
        Assert.Equal(9, second.Current.MaxRows);
        Assert.Equal(12, second.Current.RequestTimeoutSeconds);
    }

    [Fact]
    public async Task Reload_Without_Changes_Keeps_The_Same_Snapshot()
    {
        var store = NewStore();
        await store.InitializeAsync();
        var settings = new RuntimeSettings(store, Options.Create(new WeirDataPlaneOptions { MaxRows = 5 }));
        await settings.InitializeAsync();
        await settings.UpdateAsync(new WeirSystemSettings { MaxRows = 9 });
        var snapshot = settings.Current;

        // The document in the store is byte-for-byte the one this instance wrote and applied, so no
        // swap, no deserialization and the hot-path reference stays put.
        Assert.False(await settings.ReloadAsync());
        Assert.Same(snapshot, settings.Current);
    }

    [Fact]
    public async Task Reload_Keeps_The_Current_Snapshot_For_A_Broken_Document_And_Reports_It_Once()
    {
        var store = NewStore();
        await store.InitializeAsync();
        var logger = new CapturingLogger();
        var settings = new RuntimeSettings(store, Options.Create(new WeirDataPlaneOptions { MaxRows = 5 }), logger);
        await settings.InitializeAsync();
        await settings.UpdateAsync(new WeirSystemSettings { MaxRows = 9 });

        await store.SaveSettingsJsonAsync("{ broken");
        Assert.False(await settings.ReloadAsync());
        Assert.Equal(9, settings.Current.MaxRows);
        Assert.Single(logger.Entries, entry => entry.Level == LogLevel.Warning);

        // The same broken text is not reported again on every tick; a fixed document is applied.
        Assert.False(await settings.ReloadAsync());
        Assert.Single(logger.Entries, entry => entry.Level == LogLevel.Warning);
        await store.SaveSettingsJsonAsync("{\"maxRows\":77}");
        Assert.True(await settings.ReloadAsync());
        Assert.Equal(77, settings.Current.MaxRows);
    }

    [Fact]
    public async Task A_Corrupt_Stored_Document_Is_Reported_And_Leaves_The_Seed()
    {
        var store = NewStore();
        await store.InitializeAsync();
        await store.SaveSettingsJsonAsync("{ not valid json");

        var logger = new CapturingLogger();
        var settings = new RuntimeSettings(store, Options.Create(new WeirDataPlaneOptions { MaxRows = 5 }), logger);
        await settings.InitializeAsync();

        // The broken document must not stop startup, but it must not pass silently either: the operator
        // has to be able to tell the seeded values from the stored ones.
        Assert.Equal(5, settings.Current.MaxRows);
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Warning);
    }

    /// <summary>An <see cref="ILogger{TCategoryName}"/> that records every message it is handed, for asserting on the log.</summary>
    private sealed class CapturingLogger : ILogger<RuntimeSettings>
    {
        /// <summary>The captured entries, in the order they were written.</summary>
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }
}
