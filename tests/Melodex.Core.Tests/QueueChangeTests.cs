using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Melodex.Client;
using Melodex.Core.Tests.Support;

namespace Melodex.Core.Tests;

/// <summary>The play queue changed by sending only what changed (#370).</summary>
public sealed class QueueChangeTests : IDisposable
{
    private readonly string _dataPath = Path.Combine(Path.GetTempPath(), "melodex-tests", Guid.NewGuid().ToString("N"));
    private readonly WebApplicationFactory<Program> _factory;
    private readonly MelodexClient _api;

    public QueueChangeTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("Melodex:DataPath", _dataPath).UseSetting("Melodex:ScheduledTasks", "false"));
        _api = new MelodexClient(_factory.CreateSignedInClient());
    }

    public void Dispose()
    {
        _factory.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        TestFolder.Delete(_dataPath);
    }

    private static List<PlayQueueItem> Songs(int count, string name = "Song") =>
        [.. Enumerable.Range(0, count).Select(i => new PlayQueueItem(Guid.NewGuid(), $"{name} {i}", "Someone", DurationSeconds: 180))];

    [Fact]
    public async Task Moving_on_sends_only_where_it_is_and_the_songs_stay_the_same()
    {
        var songs = Songs(3000);
        var saved = await _api.SavePlayQueueBrieflyAsync(new SavePlayQueue(songs, 0, 0));
        Assert.Equal((3000, 0), (saved!.Count, saved.Current));
        Assert.Equal(saved.Songs, (await _api.GetPlayQueueAsync())!.Songs);

        // A skip: no songs sent, and none answered.
        var http = _factory.CreateSignedInClient();
        var response = await http.PatchAsJsonAsync("api/v1/player/queue", new ChangePlayQueue(saved.Songs, 1, 12.5), MelodexJson.Options);
        response.EnsureSuccessStatusCode();
        Assert.True(response.Content.Headers.ContentLength is null or < 400);
        var state = await _api.GetPlayQueueStateAsync();
        Assert.Equal((1, 12.5, 3000, saved.Songs), (state!.Current, state.Position, state.Count, state.Songs));
        Assert.Equal(songs, (await _api.GetPlayQueueAsync())!.Items);
    }

    [Fact]
    public async Task Songs_added_removed_and_moved_end_as_the_queue_the_player_has()
    {
        var before = Songs(40);
        var songs = (await _api.SavePlayQueueBrieflyAsync(new SavePlayQueue(before, 5, 0)))!.Songs;

        // Played next, two taken away, and a block dragged down: each sent as what changed.
        List<List<PlayQueueItem>> steps = [];
        var next = before.ToList();
        next.InsertRange(6, Songs(3, "Next"));
        steps.Add(next);
        next = next.ToList();
        next.RemoveRange(20, 2);
        steps.Add(next);
        next = next.ToList();
        var block = next.GetRange(10, 4);
        next.RemoveRange(10, 4);
        next.InsertRange(30, block);
        steps.Add(next);

        var last = before;
        foreach (var step in steps)
        {
            var change = QueueChanges.Between(last, step);
            Assert.NotNull(change);
            var state = await _api.ChangePlayQueueAsync(new ChangePlayQueue(songs, 5, 30, change.Value.Splice, change.Value.Move));
            Assert.NotNull(state);
            Assert.NotEqual(songs, state.Songs);
            songs = state.Songs;
            last = step;
        }
        Assert.Null(QueueChanges.Between(last, last)!.Value.Splice);
        Assert.NotNull(QueueChanges.Between(steps[1], steps[2])!.Value.Move);
        var kept = await _api.GetPlayQueueAsync();
        Assert.Equal(last, kept!.Items);
        Assert.Equal(songs, kept.Songs);
    }

    [Fact]
    public async Task A_change_to_a_queue_changed_since_is_refused_and_the_whole_is_saved()
    {
        var first = (await _api.SavePlayQueueBrieflyAsync(new SavePlayQueue(Songs(5), 0, 0)))!.Songs;
        // Another device puts in its own queue.
        await _api.SavePlayQueueAsync(new SavePlayQueue(Songs(7), 2, 0, Client: "phone"));
        Assert.Null(await _api.ChangePlayQueueAsync(new ChangePlayQueue(first, 1, 0)));
        Assert.Equal((7, "phone"), ((await _api.GetPlayQueueStateAsync())!.Count, (await _api.GetPlayQueueStateAsync())!.ChangedBy));

        var songs = (await _api.GetPlayQueueStateAsync())!.Songs;
        Assert.Equal(HttpStatusCode.BadRequest, (await Assert.ThrowsAsync<MelodexApiException>(() =>
            _api.ChangePlayQueueAsync(new ChangePlayQueue(songs, 0, 0, new QueueSplice(6, 3, []))))).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Assert.ThrowsAsync<MelodexApiException>(() =>
            _api.ChangePlayQueueAsync(new ChangePlayQueue(songs, 9, 0)))).Status);

        // Taking every song away clears it.
        var cleared = await _api.ChangePlayQueueAsync(new ChangePlayQueue(songs, -1, 0, new QueueSplice(0, 7, [])));
        Assert.Equal(0, cleared!.Count);
        Assert.Null(await _api.GetPlayQueueStateAsync());
    }

    [Fact]
    public async Task The_shuffled_order_goes_with_the_songs()
    {
        var songs = Songs(4);
        var saved = (await _api.SavePlayQueueBrieflyAsync(new SavePlayQueue(songs, 0, 0, [3, 1, 0, 2])))!.Songs;
        // Moving on keeps it.
        saved = (await _api.ChangePlayQueueAsync(new ChangePlayQueue(saved, 1, 0)))!.Songs;
        Assert.Equal([3, 1, 0, 2], (await _api.GetPlayQueueAsync())!.Ordered!);
        // A song added without saying how it's ordered now: forgotten, as it no longer fits.
        await _api.ChangePlayQueueAsync(new ChangePlayQueue(saved, 1, 0, new QueueSplice(4, 0, Songs(1))));
        Assert.Null((await _api.GetPlayQueueAsync())!.Ordered);
    }

    [Fact]
    public void Big_changes_are_sent_whole()
    {
        var before = Songs(200);
        Assert.Null(QueueChanges.Between(before, Songs(200)));
        var splice = QueueChanges.Between(before, [.. before, .. Songs(30)])!.Value.Splice!;
        Assert.Equal((200, 0, 30), (splice.At, splice.Remove, splice.Insert.Count));
    }
}
