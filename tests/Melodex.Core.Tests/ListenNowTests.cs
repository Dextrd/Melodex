using System.Net;
using System.Net.Http.Headers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Melodex.Client;
using Melodex.Core.Data;
using Melodex.Core.Listening;
using Melodex.Core.Tests.Support;
using Xunit.Abstractions;
using ListenNowState = Melodex.Client.ListenNowState;

namespace Melodex.Core.Tests;

/// <summary>Listen now, end to end through the client contract: request, follow, play, add or discard, and expiry.</summary>
[Collection(RequestCollection.Name)]
public sealed class ListenNowTests(RequestFixture fixture, ITestOutputHelper output) : IAsyncLifetime
{
    // Albums the request tests fetch, so these tests stay out of their way.

    private MelodexClient Api => fixture.Api;

    public async Task InitializeAsync()
    {
        if (!TestLibrary.Exists)
            return;
        await fixture.SettleTasksAsync();
        await fixture.SettleRequestsAsync();
        await fixture.RemoveSourcesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [TestLibraryFact]
    public async Task An_album_is_fetched_to_play_in_order_and_one_track_added_without_fetching_again()
    {
        var source = new FakeSource("listen");
        await fixture.AddSourceAsync(source);
        var album = await fixture.TakeMissingAlbumAsync();

        // The album's editions are refreshed when it's asked for, so compare with the edition it chose.
        var started = await Api.StartListeningAsync(new StartListen(RequestKind.Album, album.Id));
        var tracks = (await Api.GetAlbumAsync(album.Id, started[0].EditionId))!.Tracks;
        Assert.Equal(tracks.Where(t => t.Status == TrackStatus.Missing).Select(t => t.TrackId), started.Select(i => i.TrackId));
        Assert.All(started, i => Assert.Equal(album.Id, i.AlbumId));
        var playable = await WaitAsync(started, ListenNowState.Playable);
        var fetches = source.Fetches;
        Assert.Equal(started.Count, fetches);

        // Asking again gives the same tracks, without fetching them again.
        var again = await Api.StartListeningAsync(new StartListen(RequestKind.Album, album.Id));
        Assert.Equal(started.Select(i => i.Id), again.Select(i => i.Id));
        Assert.Equal(fetches, source.Fetches);

        // Nothing reached the library, and a Get button wouldn't think it's on its way.
        Assert.Equal(AlbumStatus.Missing, await StatusAsync(album));
        Assert.DoesNotContain(await Api.ListRequestsAsync(activeOnly: true), r => r.TargetId == album.Id);

        // Play: the stream needs its signature, and seeks.
        var first = playable[0];
        Assert.Equal("audio/wav", first.MediaType);
        Assert.NotNull(first.ExpiresAt);
        var http = fixture.Factory.CreateSignedInClient();
        using (var response = await http.GetAsync(first.StreamUrl))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("audio/wav", response.Content.Headers.ContentType?.MediaType);
            Assert.True((await response.Content.ReadAsByteArrayAsync()).Length > 1000);
        }
        using (var ranged = new HttpRequestMessage(HttpMethod.Get, first.StreamUrl) { Headers = { Range = new RangeHeaderValue(0, 99) } })
        using (var response = await http.SendAsync(ranged))
        {
            Assert.Equal(HttpStatusCode.PartialContent, response.StatusCode);
            Assert.Equal(100, (await response.Content.ReadAsByteArrayAsync()).Length);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync(first.StreamUrl!.Split('?')[0])).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync(first.StreamUrl.Replace("sig=", "sig=x"))).StatusCode);

        // Add one: it's filed from the file it has, and the listen-now copy goes.
        var adding = await Api.AddListeningAsync(first.Id);
        Assert.Equal(ListenNowState.Importing, adding.State);
        var added = (await WaitAsync([adding], ListenNowState.InLibrary))[0];
        Assert.Null(added.StreamUrl);
        Assert.Equal(fetches, source.Fetches);
        Assert.False(File.Exists(Path.Combine(fixture.ListenNow, first.Id.ToString("N") + ".wav")));
        Assert.Equal(AlbumStatus.Partial, await StatusAsync(album));
        Assert.NotNull(await Api.GetPlayInfoAsync(first.TrackId));

        // Discard another: its file goes at once.
        var second = playable[1];
        await Api.DiscardListeningAsync(second.Id);
        Assert.Equal(ListenNowState.Expired, (await Api.GetListeningAsync(second.Id))!.State);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync(second.StreamUrl)).StatusCode);
        Assert.DoesNotContain(await Api.ListListeningAsync(), i => i.Id == second.Id);
        // It's still in the list of every download.
        Assert.Contains(await Api.ListListeningAsync(all: true), i => i.Id == second.Id && i.State == ListenNowState.Expired);
        // Its download says it was deleted, not that it's ready to play.
        Assert.Equal(ListenNowEnd.Deleted, (await Api.GetRequestAsync(second.RequestId))!.Ended);
    }

    [TestLibraryFact]
    public async Task Tracks_you_have_play_from_the_library_and_listening_says_you_have_them()
    {
        var owned = (await Api.GetLibraryTracksAsync()).First();
        var refused = await Assert.ThrowsAsync<MelodexApiException>(() => Api.StartListeningAsync(new StartListen(RequestKind.Track, owned.TrackId)));
        Assert.Equal(HttpStatusCode.Conflict, refused.Status);
        // Said so a player can play the file instead, without reading the message (#346).
        Assert.Equal(MelodexApiException.Owned, refused.Code);

        var play = (await Api.GetPlayInfoAsync(owned.TrackId))!;
        Assert.Equal(owned.FileId, play.FileId);
        using var response = await fixture.Factory.CreateSignedInClient().GetAsync(play.StreamUrl);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new FileInfo(Path.Combine(fixture.Music, owned.Path)).Length, (await response.Content.ReadAsByteArrayAsync()).Length);
    }

    [TestLibraryFact]
    public async Task Unplayed_tracks_expire_and_their_files_are_deleted()
    {
        await fixture.AddSourceAsync(new FakeSource("expiry"));
        var album = await fixture.TakeMissingAlbumAsync();
        var track = (await Api.GetAlbumAsync(album.Id))!.Tracks.First(t => t.Status == TrackStatus.Missing);
        var item = (await WaitAsync(await Api.StartListeningAsync(new StartListen(RequestKind.Track, track.TrackId)), ListenNowState.Playable))[0];
        var file = Directory.GetFiles(fixture.ListenNow, item.Id.ToString("N") + ".*").Single();

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
            await db.ListenNowItems.Where(i => i.Id == item.Id).ExecuteUpdateAsync(s => s.SetProperty(i => i.ExpiresAt, DateTime.UtcNow.AddMinutes(-1)));
            await scope.ServiceProvider.GetRequiredService<ListenNowService>().SweepAsync(default);
        }
        Assert.False(File.Exists(file));
        Assert.Equal(ListenNowState.Expired, (await Api.GetListeningAsync(item.Id))!.State);
        Assert.Equal(ListenNowEnd.Expired, (await Api.GetRequestAsync(item.RequestId))!.Ended);
    }

    [TestLibraryFact]
    public async Task Events_say_when_listen_now_tracks_change()
    {
        await fixture.AddSourceAsync(new FakeSource("events"));
        var album = await fixture.TakeMissingAlbumAsync();
        var track = (await Api.GetAlbumAsync(album.Id))!.Tracks.First(t => t.Status == TrackStatus.Missing);

        using var events = await fixture.Factory.CreateSignedInClient().GetAsync("api/v1/events", HttpCompletionOption.ResponseHeadersRead);
        Assert.Equal("text/event-stream", events.Content.Headers.ContentType?.MediaType);
        using var reader = new StreamReader(await events.Content.ReadAsStreamAsync());
        Assert.Equal(": connected", await reader.ReadLineAsync());

        var started = await Api.StartListeningAsync(new StartListen(RequestKind.Track, track.TrackId));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        string? line;
        do
            line = await reader.ReadLineAsync(timeout.Token);
        while (line is not null && line != "event: listen");
        Assert.Equal("event: listen", line);
        Assert.StartsWith("data: {", await reader.ReadLineAsync(timeout.Token));

        // Let it finish, so the next test can remove its source.
        await WaitAsync(started, ListenNowState.Playable);
    }

    [TestLibraryFact]
    public async Task An_album_played_from_a_track_fetches_from_that_track_on_first()
    {
        await fixture.AddSourceAsync(new FakeSource("from"));
        var album = await fixture.TakeMissingAlbumAsync();
        var edition = (await Api.GetAlbumAsync(album.Id))!.ShownEditionId;
        var tracks = (await Api.GetAlbumAsync(album.Id, edition))!.Tracks.Where(t => t.Status == TrackStatus.Missing).Select(t => t.TrackId).ToList();
        Assert.True(tracks.Count >= 3);

        var started = await Api.StartListeningAsync(new StartListen(RequestKind.Album, album.Id, edition, tracks[2]));

        Assert.Equal([.. tracks.Skip(2), .. tracks.Take(2)], started.Select(i => i.TrackId));
        // Let them finish, so the next test can remove its source.
        await WaitAsync(started, ListenNowState.Playable);
    }

    [TestLibraryFact]
    public async Task Lyrics_are_found_once_a_song_plays_and_go_with_it_to_the_library_or_away()
    {
        await fixture.AddSourceAsync(new FakeSource("lyrics"));
        var tracks = (await Api.GetAlbumAsync((await fixture.TakeMissingAlbumAsync(2)).Id))!.Tracks.Where(t => t.Status == TrackStatus.Missing).Take(2).ToList();
        // Looked for by the recording's own title, which an album can call otherwise.
        List<string> titles;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var ids = tracks.Select(t => t.TrackId).ToList();
            titles = await scope.ServiceProvider.GetRequiredService<MelodexDbContext>().Tracks.Where(t => ids.Contains(t.Id)).Select(t => t.Title).ToListAsync();
        }
        foreach (var title in titles)
            fixture.Lyrics[title] = $"[00:01.00] {title} sung";
        await SaveLyricsSettingAsync(true);
        try
        {
            var items = new List<ListenNowInfo>();
            foreach (var track in tracks)
                items.AddRange(await Api.StartListeningAsync(new StartListen(RequestKind.Track, track.TrackId)));
            var (kept, left) = ((await WaitAsync(items, ListenNowState.Playable))[0], items[1]);

            // Looked for once it's ready: the player waits on them, then has them.
            foreach (var item in items)
            {
                var lyrics = await LyricsOfAsync(item.Id);
                Assert.Equal(LyricsKind.Synced, lyrics.Kind);
                Assert.EndsWith(" sung", Assert.Single(lyrics.Lines).Text);
                Assert.True(File.Exists(Path.Combine(fixture.ListenNow, item.Id.ToString("N") + ".lrc")));
            }

            // Added, the song brings its lyrics into the library, without looking for them again.
            foreach (var title in titles)
                fixture.Lyrics.TryRemove(title, out _);
            await WaitAsync([await Api.AddListeningAsync(kept.Id)], ListenNowState.InLibrary);
            Assert.Equal(LyricsKind.Synced, (await Api.GetTrackLyricsAsync(kept.TrackId)).Kind);
            Assert.False(File.Exists(Path.Combine(fixture.ListenNow, kept.Id.ToString("N") + ".lrc")));

            // Discarded, they go with it.
            await Api.DiscardListeningAsync(left.Id);
            Assert.Empty(Directory.GetFiles(fixture.ListenNow, left.Id.ToString("N") + ".*"));
        }
        finally
        {
            foreach (var title in titles)
                fixture.Lyrics.TryRemove(title, out _);
            await SaveLyricsSettingAsync(false);
        }
    }

    [TestLibraryFact]
    public async Task Getting_a_song_already_fetched_to_listen_to_files_that_copy_without_fetching_again()
    {
        var source = new FakeSource("get-listened");
        await fixture.AddSourceAsync(source);
        var track = (await Api.GetAlbumAsync((await fixture.TakeMissingAlbumAsync(1)).Id))!.Tracks.First(t => t.Status == TrackStatus.Missing);
        var item = (await WaitAsync(await Api.StartListeningAsync(new StartListen(RequestKind.Track, track.TrackId)), ListenNowState.Playable))[0];
        var fetches = source.Fetches;

        // Get it, as a Get button does: its listen-now request becomes the request, and files the file it has (#325).
        var request = await Api.CreateRequestAsync(new CreateRequest(RequestKind.Track, track.TrackId));
        Assert.Equal(item.RequestId, request.Id);
        Assert.Equal(RequestState.InLibrary, (await fixture.WaitAsync(request.Id)).State);
        Assert.Equal(fetches, source.Fetches);
        Assert.Equal(ListenNowState.InLibrary, (await Api.GetListeningAsync(item.Id))!.State);
        Assert.NotNull(await Api.GetPlayInfoAsync(track.TrackId));
    }

    [TestLibraryFact]
    public async Task A_song_fetched_into_the_library_comes_with_its_lyrics()
    {
        await fixture.AddSourceAsync(new FakeSource("fetched-lyrics"));
        var track = (await Api.GetAlbumAsync((await fixture.TakeMissingAlbumAsync(1)).Id))!.Tracks.First(t => t.Status == TrackStatus.Missing);
        string title;
        using (var scope = fixture.Factory.Services.CreateScope())
            title = await scope.ServiceProvider.GetRequiredService<MelodexDbContext>().Tracks.Where(t => t.Id == track.TrackId).Select(t => t.Title).SingleAsync();
        fixture.Lyrics[title] = $"[00:01.00] {title} sung";
        await SaveLyricsSettingAsync(true);
        try
        {
            // Fetched, not played first: its lyrics are looked for as it's filed, not at the next scan (#391).
            var request = await Api.CreateRequestAsync(new CreateRequest(RequestKind.Track, track.TrackId));
            Assert.Equal(RequestState.InLibrary, (await fixture.WaitAsync(request.Id)).State);
            var lyrics = await Api.GetTrackLyricsAsync(track.TrackId);
            Assert.Equal(LyricsKind.Synced, lyrics.Kind);
            Assert.EndsWith(" sung", Assert.Single(lyrics.Lines).Text);
        }
        finally
        {
            fixture.Lyrics.TryRemove(title, out _);
            await SaveLyricsSettingAsync(false);
        }
    }

    [TestLibraryFact]
    public async Task An_added_copy_below_its_cutoff_is_kept_only_if_nothing_better_is_found()
    {
        var source = new FakeSource("addbetter") { Candidates = 1, BitrateKbps = null, FileName = "better.wav" };
        await fixture.AddSourceAsync(source);
        var album = await fixture.TakeMissingAlbumAsync();
        var edition = (await Api.GetAlbumAsync(album.Id))!.ShownEditionId;
        var tracks = (await Api.GetAlbumAsync(album.Id, edition))!.Tracks.Where(t => t.Status == TrackStatus.Missing).Take(3).Select(t => t.TrackId).ToList();
        var items = new List<ListenNowInfo>();
        foreach (var track in tracks)
            items.AddRange(await Api.StartListeningAsync(new StartListen(RequestKind.Track, track, edition)));
        var (reaching, low, unbeaten) = ((await WaitAsync(items, ListenNowState.Playable))[0], items[1], items[2]);
        // The fake source's copies are WAV, which the main profile's FLAC cutoff ranks below: these songs' own cutoff takes them.
        var pcm = new QualityOverride(QualityOverrideKind.Cutoff, new QualityStep(CodecFamily.Uncompressed, QualityLevel.Lossless).Key);
        await Api.SaveQualityOverrideAsync("tracks", reaching.TrackId, pcm);
        await Api.SaveQualityOverrideAsync("tracks", low.TrackId, pcm);
        try
        {
            // At its cutoff: kept as it is, without searching again.
            var searches = source.Searches;
            await WaitAsync([await Api.AddListeningAsync(reaching.Id)], ListenNowState.InLibrary);
            Assert.Equal(searches, source.Searches);
            Assert.Null(Assert.Single(await JobsAsync(reaching)).Plugin);

            // Below it, as an MP3 is: a better copy is fetched and filed instead, and the listen-now copy goes (#270).
            var mp3 = Directory.EnumerateFiles(fixture.Music, "*.mp3", SearchOption.AllDirectories).First();
            using (var scope = fixture.Factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
                var item = await db.ListenNowItems.SingleAsync(i => i.Id == low.Id);
                File.Delete(Path.Combine(fixture.ListenNow, item.FilePath!));
                item.FilePath = low.Id.ToString("N") + ".mp3";
                (item.Codec, item.Container) = ("mp3", "mp3");
                File.Copy(mp3, Path.Combine(fixture.ListenNow, item.FilePath));
                await db.SaveChangesAsync();
            }
            var fetches = source.Fetches;
            await WaitAsync([await Api.AddListeningAsync(low.Id)], ListenNowState.InLibrary);
            Assert.Equal(fetches + 1, source.Fetches);
            Assert.Equal("addbetter", (await JobsAsync(low)).Single(j => j.State == JobState.Succeeded).Plugin);
            Assert.Equal("pcm", (await Api.GetPlayInfoAsync(low.TrackId))!.Codec);
            Assert.Empty(Directory.GetFiles(fixture.ListenNow, low.Id.ToString("N") + ".*"));

            // Below the main profile's FLAC cutoff, with nothing better to be found: the sources are searched, and the
            // listen-now copy is filed after all.
            searches = source.Searches;
            fetches = source.Fetches;
            await WaitAsync([await Api.AddListeningAsync(unbeaten.Id)], ListenNowState.InLibrary);
            Assert.Equal(searches + 1, source.Searches);
            Assert.Equal(fetches, source.Fetches);
            Assert.Null(Assert.Single(await JobsAsync(unbeaten), j => j.State == JobState.Succeeded).Plugin);
        }
        finally
        {
            await Api.SaveQualityOverrideAsync("tracks", reaching.TrackId, new QualityOverride(QualityOverrideKind.Inherit));
            await Api.SaveQualityOverrideAsync("tracks", low.TrackId, new QualityOverride(QualityOverrideKind.Inherit));
        }
    }

    // The attempts since it was added: fetching it to listen to was one before them.
    private async Task<IReadOnlyList<JobInfo>> JobsAsync(ListenNowInfo item) =>
        (await Api.GetRequestAsync(item.RequestId))!.Jobs!.Skip(1).ToList();

    private async Task<TrackLyrics> LyricsOfAsync(Guid item)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            if (await Api.GetListeningLyricsAsync(item) is { } lyrics)
                return lyrics;
            await Task.Delay(50);
        }
        throw new TimeoutException();
    }

    private async Task SaveLyricsSettingAsync(bool fetch)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<Melodex.Core.Library.SettingsService>().SaveLibraryAsync(new LibrarySettings { FetchLyrics = fetch }, default);
    }

    /// <summary>The album's status now. Looked up by its ID, as an artist can have several albums of one title.</summary>
    private async Task<AlbumStatus> StatusAsync(AlbumSummary album) =>
        (await Api.GetArtistAsync(album.ArtistId))!.Albums.Single(a => a.Id == album.Id).Status;

    /// <summary>Follows tracks, as an app would, until each reaches the state.</summary>
    private async Task<IReadOnlyList<ListenNowInfo>> WaitAsync(IReadOnlyList<ListenNowInfo> items, ListenNowState state)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(2);
        while (true)
        {
            var latest = new List<ListenNowInfo>();
            foreach (var item in items)
                latest.Add((await Api.GetListeningAsync(item.Id))!);
            if (latest.All(i => i.State == state))
                return latest;
            if (latest.FirstOrDefault(i => i.State is ListenNowState.Failed or ListenNowState.Expired) is { } stuck || DateTime.UtcNow > deadline)
            {
                foreach (var i in latest)
                    output.WriteLine($"{i.Title}: {i.State} ({i.Detail})");
                throw new InvalidOperationException($"Waiting for {state}, but {latest.First(i => i.State != state).State}");
            }
            await Task.Delay(50);
        }
    }
}
