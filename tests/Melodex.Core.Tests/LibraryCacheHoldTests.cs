using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Melodex.Core.Data;
using Melodex.Core.Library;
using Melodex.Core.Tests.Support;

namespace Melodex.Core.Tests;

/// <summary>
/// While long work in the background holds the library's views, a write leaves them as they are for a while after
/// they're worked out, rather than having them worked out again at every pause; once released, they catch up.
/// </summary>
public sealed class LibraryCacheHoldTests : IDisposable
{
    private readonly string _dataPath = Path.Combine(Path.GetTempPath(), "melodex-tests", Guid.NewGuid().ToString("N"));
    private readonly WebApplicationFactory<Program> _factory;

    public LibraryCacheHoldTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("Melodex:DataPath", _dataPath).UseSetting("Melodex:ScheduledTasks", "false"));
    }

    public void Dispose()
    {
        _factory.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        TestFolder.Delete(_dataPath);
    }

    [Fact]
    public async Task Held_views_wait_after_being_worked_out_and_catch_up_once_released()
    {
        var cache = _factory.Services.GetRequiredService<LibraryCache>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        await cache.SettleAsync(timeout.Token);
        var first = await cache.GetArtistsAsync(timeout.Token);

        IReadOnlyList<Melodex.Client.LibraryArtist> held;
        using (cache.Hold())
        {
            // Not resting yet, so the first write while held is caught up with as usual.
            await WriteAsync("one");
            await cache.SettleAsync(timeout.Token);
            held = await cache.GetArtistsAsync(timeout.Token);
            Assert.NotSame(first, held);

            // Having been worked out while held, the views rest: the last answer comes back as it is.
            await WriteAsync("two");
            await Task.Delay(LibraryCache.Patience + LibraryCache.Quiet);
            Assert.Same(held, await cache.GetArtistsAsync(timeout.Token));
        }

        // Released, the stale views are worked out again.
        while (ReferenceEquals(held, await cache.GetArtistsAsync(timeout.Token)))
            await Task.Delay(100, timeout.Token);
    }

    [Fact]
    public async Task Long_work_writing_has_the_views_rest_until_it_stops_then_they_catch_up()
    {
        var cache = _factory.Services.GetRequiredService<LibraryCache>();
        cache.BusyGap = TimeSpan.FromSeconds(2);
        cache.BusyAfter = TimeSpan.FromSeconds(3);
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        await cache.SettleAsync(timeout.Token);

        // A write now and then, as an import matching songs makes them (#287): at first, caught up with as usual.
        var n = 0;
        await WriteAsync($"song {n++}");
        await cache.SettleAsync(timeout.Token);
        var early = await cache.GetArtistsAsync(timeout.Token);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(4))
        {
            await WriteAsync($"song {n++}");
            await Task.Delay(400, timeout.Token);
        }
        // Long work now: once worked out, the views rest while the writes go on.
        await cache.SettleAsync(timeout.Token);
        var busy = await cache.GetArtistsAsync(timeout.Token);
        Assert.NotSame(early, busy);
        for (var i = 0; i < 6; i++)
        {
            await WriteAsync($"song {n++}");
            await Task.Delay(400, timeout.Token);
        }
        Assert.Same(busy, await cache.GetArtistsAsync(timeout.Token));

        // Stopped: within the gap and a moment, they catch up, long before the minute's rest is up.
        var stopped = System.Diagnostics.Stopwatch.StartNew();
        while (ReferenceEquals(busy, await cache.GetArtistsAsync(timeout.Token)))
            await Task.Delay(100, timeout.Token);
        Assert.InRange(stopped.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task A_client_with_the_last_list_is_answered_at_once_and_hears_when_a_fresher_one_is_ready()
    {
        var cache = _factory.Services.GetRequiredService<LibraryCache>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        await cache.SettleAsync(timeout.Token);
        var http = _factory.CreateSignedInClient();
        using var first = await http.GetAsync("api/v1/library/artists", timeout.Token);
        var tag = first.Headers.ETag!.Tag;
        var refreshed = new TaskCompletionSource();
        cache.Refreshed += () => refreshed.TrySetResult();

        // A new artist leaves the list stale: a client with the last one isn't kept waiting for it (#375).
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
            db.Artists.Add(new Artist { Name = "Someone new", InLibrary = true });
            await db.SaveChangesAsync(timeout.Token);
        }
        var watch = System.Diagnostics.Stopwatch.StartNew();
        using var known = new HttpRequestMessage(HttpMethod.Get, "api/v1/library/artists");
        known.Headers.TryAddWithoutValidation("If-None-Match", tag);
        using var unchanged = await http.SendAsync(known, timeout.Token);
        Assert.Equal(System.Net.HttpStatusCode.NotModified, unchanged.StatusCode);
        Assert.True(watch.Elapsed < LibraryCache.Patience, $"{watch.Elapsed.TotalMilliseconds} ms");

        // Once the fresher list is ready, it's announced, and asked for again it's sent.
        await refreshed.Task.WaitAsync(timeout.Token);
        using var again = new HttpRequestMessage(HttpMethod.Get, "api/v1/library/artists");
        again.Headers.TryAddWithoutValidation("If-None-Match", tag);
        using var fresh = await http.SendAsync(again, timeout.Token);
        Assert.Equal(System.Net.HttpStatusCode.OK, fresh.StatusCode);
        Assert.Contains("Someone new", await fresh.Content.ReadAsStringAsync(timeout.Token));
    }

    private async Task WriteAsync(string key)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
        db.Settings.Add(new Setting { Key = $"test-hold-{key}", ValueJson = "{}" });
        await db.SaveChangesAsync();
    }
}
