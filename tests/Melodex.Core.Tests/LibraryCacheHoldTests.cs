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

    private async Task WriteAsync(string key)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
        db.Settings.Add(new Setting { Key = $"test-hold-{key}", ValueJson = "{}" });
        await db.SaveChangesAsync();
    }
}
