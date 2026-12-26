using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Melodex.Client;
using Melodex.Core.Data;
using Melodex.Core.Import;
using Melodex.Core.Library;
using Melodex.Core.Plugins;
using Melodex.Core.Requests;
using Melodex.Core.Tests.Support;
using Xunit.Abstractions;

namespace Melodex.Core.Tests;

/// <summary>
/// The test library, scanned once with recorded MusicBrainz responses, with fake retrieval plugins and a fake beets.
/// Its music folder is a copy, so imports don't touch the generated library. Each test asks for different music.
/// </summary>
public sealed class RequestFixture : IAsyncLifetime
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "melodex-tests", Guid.NewGuid().ToString("N"));

    public string Music => Path.Combine(_root, "music");
    public string Staging => Path.Combine(_root, "staging");
    public string ListenNow => Path.Combine(_root, "listen-now");
    public WebApplicationFactory<Program> Factory { get; private set; } = null!;
    public MelodexClient Api { get; private set; } = null!;
    public FakeRetrieval Retrieval { get; private set; } = null!;
    public FakeImporter Importer { get; private set; } = null!;

    /// <summary>The songs LRCLIB has lyrics for, by title.</summary>
    public System.Collections.Concurrent.ConcurrentDictionary<string, string> Lyrics { get; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Glory Box"] = "[00:01.00] Glory box",
    };

    public async Task InitializeAsync()
    {
        if (!TestLibrary.Exists)
            return;
        Copy(TestLibrary.Music, Music);
        Directory.CreateDirectory(Staging);
        Retrieval = new FakeRetrieval(Staging);
        Importer = new FakeImporter(Staging, Music);
        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("Melodex:DataPath", Path.Combine(_root, "data")).UseSetting("Melodex:ScheduledTasks", "false")
            .UseSetting("Melodex:LibraryPath", Music)
            .UseSetting("Melodex:StagingPath", Staging)
            .UseSetting("Melodex:ListenNowPath", ListenNow)
            .ConfigureServices(services =>
            {
                services.Configure<PluginHttpOptions>(http =>
                {
                    http.PrimaryHandler = () => new FakeLrclib(new ReplayHandler(TestLibrary.MusicBrainzFixtures), Lyrics);
                    http.RateLimit = false;
                });
                services.Configure<RequestPipelineOptions>(o =>
                {
                    o.PollInterval = TimeSpan.FromMilliseconds(20);
                    // Long enough that a pause on a slow runner isn't taken for a stalled fetch.
                    o.FetchTimeout = TimeSpan.FromSeconds(3);
                });
                services.AddHttpClient(RetrievalPlugins.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Retrieval);
                services.RemoveAll<IImportWorker>();
                services.AddSingleton<IImportWorker>(Importer);
            }));
        Api = new MelodexClient(Factory.CreateSignedInClient());
        // Lyrics are found after a scan only where a test asks, so none are written behind other tests' backs.
        using (var scope = Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<SettingsService>().SaveLibraryAsync(new LibrarySettings { FetchLyrics = false }, default);

        var task = await Api.ScanLibraryAsync();
        while (task.State is TaskState.Queued or TaskState.Running)
        {
            await Task.Delay(200);
            task = (await Api.GetTaskAsync(task.Id))!;
        }
        if (task.State != TaskState.Succeeded)
            throw new InvalidOperationException($"The scan failed: {task.Error}");
        await Api.WaitForCatalogueAsync();

        var albums = new List<AlbumSummary>();
        foreach (var artist in await Api.GetLibraryArtistsAsync())
            albums.AddRange((await Api.GetArtistAsync(artist.Id))!.Albums.Where(a => a.Status == AlbumStatus.Missing && !a.HiddenByDefault && !a.Ignored));
        MissingAlbums = [.. albums.OrderBy(a => a.Title, StringComparer.Ordinal)];
    }

    /// <summary>The albums of library artists that were missing just after the scan, by title.</summary>
    public IReadOnlyList<AlbumSummary> MissingAlbums { get; private set; } = [];

    /// <summary>
    /// The albums tests ask for by name, with <see cref="AlbumAsync"/>. <see cref="TakeMissingAlbumAsync"/> keeps clear
    /// of them, and asking for one not listed here fails, so the list can't fall behind the tests.
    /// </summary>
    public static readonly string[] Named =
        ["Discovery", "Homework", "Human After All", "Random Access Memories", "Dummy", "Portishead", "Roseland NYC Live", "Third", "Magic Doors"];

    private readonly HashSet<Guid> _takenAlbums = [];
    private readonly HashSet<Guid> _takenTracks = [];
    private readonly SemaphoreSlim _taking = new(1, 1);

    /// <summary>
    /// A missing album no other test asks for: not named, with <paramref name="songs"/> or more still missing now,
    /// whatever tests before this one fetched (a single can have an album's song), and none of those in common with an
    /// album taken before. Tests use only its missing songs. <paramref name="fromEnd"/> takes from the other end of the
    /// list, for new tests to leave the albums older tests take, and their recorded answers, as they were.
    /// </summary>
    public async Task<AlbumSummary> TakeMissingAlbumAsync(int songs = 3, bool fromEnd = false)
    {
        await _taking.WaitAsync();
        try
        {
            foreach (var album in (fromEnd ? MissingAlbums.Reverse() : MissingAlbums).Where(a => !Named.Contains(a.Title) && a.TotalTracks >= songs && !_takenAlbums.Contains(a.Id)))
            {
                _takenAlbums.Add(album.Id);
                var missing = (await Api.GetAlbumAsync(album.Id))!.Tracks.Where(t => t.Status == TrackStatus.Missing).Select(t => t.TrackId).ToList();
                if (missing.Count < songs || missing.Any(_takenTracks.Contains))
                    continue;
                _takenTracks.UnionWith(missing);
                return album;
            }
            throw new InvalidOperationException("No missing album is left that no other test asks for.");
        }
        finally
        {
            _taking.Release();
        }
    }

    public async Task DisposeAsync()
    {
        if (Factory is not null)
            await Factory.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        TestFolder.Delete(_root);
    }

    /// <summary>Adds a fake retrieval plugin by URL, the way a user adds a real one.</summary>
    public async Task<PluginInfo> AddSourceAsync(FakeSource source)
    {
        Retrieval.Sources[source.Name] = source;
        return await Api.AddPluginAsync(new AddPlugin(Endpoint: $"http://{source.Name}:8080"));
    }

    /// <summary>
    /// Cancels whatever an earlier test left asking, and waits until nothing is being fetched, so a leftover request
    /// can't use the next test's sources.
    /// </summary>
    public async Task SettleRequestsAsync()
    {
        foreach (var request in await Api.ListRequestsAsync(activeOnly: true, limit: 1000))
            await Api.CancelRequestAsync(request.Id);
        var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(1);
        while (true)
        {
            using (var scope = Factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<Melodex.Core.Data.MelodexDbContext>();
                if (!await db.Jobs.AnyAsync(j => j.Status == Melodex.Core.Data.JobStatus.Queued || j.Status == Melodex.Core.Data.JobStatus.Running)
                    && (await Api.ListRequestsAsync(activeOnly: true)).Count == 0)
                    return;
            }
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("Requests from an earlier test are still running");
            await Task.Delay(50);
        }
    }

    /// <summary>
    /// Waits until no task is queued or running, such as the lyrics, bars and spectrum checks a scan queues after it,
    /// so a test that scans or checks the library starts from a quiet server (#280). Says what was still going if not.
    /// </summary>
    public async Task SettleTasksAsync()
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(3);
        while (true)
        {
            var active = (await Api.ListTasksAsync(active: true)).Where(t => t.Active).ToList();
            if (active.Count == 0)
                return;
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("Tasks from an earlier test are still going: " + string.Join("; ", active.Select(t => $"{t.Kind} {t.Title} {t.State}: {t.Progress}")));
            await Task.Delay(100);
        }
    }

    public async Task RemoveSourcesAsync()
    {
        foreach (var plugin in (await Api.ListPluginsAsync()).Where(p => p.Type == Contracts.Plugins.PluginType.Retrieval))
            await Api.RemovePluginAsync(plugin.Id);
        Retrieval.Sources.Clear();
    }

    /// <summary>Waits until the request and all its parts are finished.</summary>
    public async Task<RequestInfo> WaitAsync(Guid id)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(2);
        while (true)
        {
            var request = (await Api.GetRequestAsync(id))!;
            if (!request.Active)
                return request;
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException($"Still {request.State}: {request.Detail}");
            await Task.Delay(50);
        }
    }

    public async Task<AlbumSummary> AlbumAsync(string artist, string title)
    {
        if (!Named.Contains(title))
            throw new ArgumentException($"Add {title} to {nameof(Named)}, so no test takes it as an album no other test touches.", nameof(title));
        var id = (await Api.GetLibraryArtistsAsync()).Single(a => a.Name == artist).Id;
        return (await Api.GetArtistAsync(id))!.Albums.First(a => a.Title == title);
    }

    private static void Copy(string from, string to)
    {
        foreach (var dir in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, dir)));
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
            File.Copy(file, Path.Combine(to, Path.GetRelativePath(from, file)));
    }
}

[CollectionDefinition(Name)]
public sealed class RequestCollection : ICollectionFixture<RequestFixture>
{
    public const string Name = "requests";
}

[Collection(RequestCollection.Name)]
public sealed class RequestTests(RequestFixture fixture, ITestOutputHelper output) : IAsyncLifetime
{
    private MelodexClient Api => fixture.Api;

    public async Task InitializeAsync()
    {
        if (!TestLibrary.Exists)
            return;
        await fixture.SettleRequestsAsync();
        await fixture.RemoveSourcesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public void A_partial_release_date_sorts_after_full_dates_in_its_period()
    {
        string?[] dates = [null, "2005", "2005-03", "2005-03-14", "2005-03-01", "2004"];
        Assert.Equal(["2004", "2005-03-01", "2005-03-14", "2005-03", "2005", null], dates.OrderBy(RequestPlanner.DateKey, StringComparer.Ordinal));
    }

    [TestLibraryFact]
    public async Task Nothing_can_be_asked_for_while_a_scan_reads_the_library()
    {
        var album = await fixture.AlbumAsync("Daft Punk", "Homework");
        using (fixture.Factory.Services.GetRequiredService<Melodex.Core.Library.LibraryReading>().Begin())
        {
            Assert.True((await Api.GetLibraryStatusAsync())!.Reading);
            var refused = await Assert.ThrowsAsync<MelodexApiException>(() => Api.CreateRequestAsync(new CreateRequest(RequestKind.Album, album.Id)));
            Assert.Equal(System.Net.HttpStatusCode.Conflict, refused.Status);
            Assert.Contains("scan", refused.Message);
        }
        Assert.False((await Api.GetLibraryStatusAsync())!.Reading);
    }

    [TestLibraryFact]
    public async Task A_track_on_no_edition_fails_rather_than_showing_as_in_the_library()
    {
        await fixture.AddSourceAsync(new FakeSource("tracks"));
        Guid trackId;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
            var artist = await db.Artists.FirstAsync();
            var track = new Track { ArtistId = artist.Id, Title = "On No Album", ArtistCredit = artist.Name };
            db.Tracks.Add(track);
            await db.SaveChangesAsync();
            trackId = track.Id;
        }

        var request = await Api.CreateRequestAsync(new CreateRequest(RequestKind.Track, trackId));
        var done = await fixture.WaitAsync(request.Id);

        Assert.Equal(RequestState.Failed, done.State);
        Assert.Contains("isn't on any edition", done.Detail);
    }

    [TestLibraryFact]
    public async Task A_missing_album_is_fetched_track_by_track_and_shows_as_owned()
    {
        await fixture.AddSourceAsync(new FakeSource("tracks"));
        var album = await fixture.AlbumAsync("Daft Punk", "Human After All");
        Assert.Equal(AlbumStatus.Missing, album.Status);

        var request = await Api.CreateRequestAsync(new CreateRequest(RequestKind.Album, album.Id));
        var done = await fixture.WaitAsync(request.Id);
        Dump(done);

        Assert.Equal(RequestState.InLibrary, done.State);
        Assert.Equal(album.TotalTracks, done.Children!.Count);
        Assert.All(done.Children, c => Assert.Equal(RequestState.InLibrary, c.State));
        Assert.Equal(AlbumStatus.Complete, (await fixture.AlbumAsync("Daft Punk", "Human After All")).Status);

        // Every track was filed against one edition, pinned to its MusicBrainz release.
        var releases = fixture.Importer.Requests.Where(r => r.Release.Title.StartsWith("Human After All")).Select(r => r.Release.MusicBrainzId).Distinct().ToList();
        Assert.Single(releases);
        Assert.All(fixture.Importer.Requests.SelectMany(r => r.Files), f => Assert.NotEmpty(f.RecordingId));
    }

    [TestLibraryFact]
    public async Task A_plugin_that_fetches_albums_gets_the_whole_album_in_one_job()
    {
        var source = new FakeSource("albums", albums: true);
        await fixture.AddSourceAsync(source);
        var album = await fixture.AlbumAsync("Portishead", "Third");

        var done = await fixture.WaitAsync((await Api.CreateRequestAsync(new CreateRequest(RequestKind.Album, album.Id))).Id);
        Dump(done);

        Assert.Equal(RequestState.InLibrary, done.State);
        Assert.Empty(done.Children!);
        Assert.Single(done.Jobs!);
        Assert.Equal(1, source.Fetches);
        Assert.Equal(AlbumStatus.Complete, (await fixture.AlbumAsync("Portishead", "Third")).Status);
    }

    [TestLibraryFact]
    public async Task An_edition_MusicBrainz_doesnt_have_is_filed_as_tagged()
    {
        await fixture.AddSourceAsync(new FakeSource("tracks"));
        // The last missing song; another test asks for the first.
        var album = await fixture.AlbumAsync("Portishead", "Roseland NYC Live");
        var track = Guid.Empty;
        foreach (var edition in (await Api.GetAlbumAsync(album.Id))!.Editions)
            if ((await Api.GetAlbumAsync(album.Id, edition.Id))!.Tracks.LastOrDefault(t => t.Status == TrackStatus.Missing) is { } missing)
                track = missing.TrackId;
        var albumId = album.Id;
        // As if only a later catalogue, such as Deezer, listed its editions.
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Melodex.Core.Data.MelodexDbContext>();
            var editions = db.Editions.Where(e => e.AlbumId == albumId).Select(e => e.Id).ToList();
            await db.Crosswalk.Where(m => m.EntityKind == Melodex.Core.Data.EntityKind.Edition && editions.Contains(m.EntityId)
                                          && m.Provider == Contracts.Catalogue.Providers.MusicBrainz).ExecuteDeleteAsync();
        }

        var done = await fixture.WaitAsync((await Api.CreateRequestAsync(new CreateRequest(RequestKind.Track, track))).Id);
        Dump(done);

        Assert.Equal(RequestState.InLibrary, done.State);
        Assert.Contains(done.Jobs!, j => j.Log.Contains("as tagged"));
        var import = fixture.Importer.Requests.Last(r => r.Files.Any(f => done.Title.StartsWith(f.Title)));
        Assert.Null(import.Release.MusicBrainzId);
    }

    [TestLibraryFact]
    public async Task The_reflink_check_answers_for_the_plugin_and_the_import_worker_together()
    {
        var source = new FakeSource("linked");
        var plugin = await fixture.AddSourceAsync(source);
        var form = JsonDocument.Parse("""{"format":"wav"}""").RootElement;

        var both = await Api.RunPluginCheckAsync(plugin.Id, "reflinks", new RunPluginCheck(form));
        Assert.True(both.Passed);
        Assert.Equal("From qBittorrent's downloads to staging, files can share their disk space. From staging to your music library, they can too.", both.Message);
        Assert.Equal("wav", source.CheckedWith!.Value.GetProperty("format").GetString());

        fixture.Importer.Reflinks = new ReflinkCheck(false, "they're on different filesystems");
        try
        {
            var half = await Api.RunPluginCheckAsync(plugin.Id, "reflinks", new RunPluginCheck());
            Assert.False(half.Passed);
            Assert.EndsWith("From staging to your music library, files can't share their disk space: they're on different filesystems.", half.Message);
        }
        finally
        {
            fixture.Importer.Reflinks = new ReflinkCheck(true);
        }
        await Assert.ThrowsAsync<MelodexApiException>(() => Api.RunPluginCheckAsync(plugin.Id, "nothing", new RunPluginCheck()));
    }

    [TestLibraryFact]
    public async Task A_missing_track_of_an_owned_album_joins_the_files_you_have()
    {
        await fixture.AddSourceAsync(new FakeSource("tracks"));
        var album = await fixture.AlbumAsync("Daft Punk", "Random Access Memories");
        Assert.Equal(AlbumStatus.Partial, album.Status);

        var done = await fixture.WaitAsync((await Api.CreateRequestAsync(new CreateRequest(RequestKind.Album, album.Id))).Id);
        Dump(done);

        Assert.Equal(RequestState.InLibrary, done.State);
        var track = Assert.Single(done.Children!);
        var import = fixture.Importer.Requests.Last(r => r.Files.Any(f => track.Title.StartsWith(f.Title)));
        Assert.StartsWith("Daft Punk/Random Access Memories (2013)/Disc 2", import.DestinationDirectory);
        Assert.Equal(AlbumStatus.Complete, (await fixture.AlbumAsync("Daft Punk", "Random Access Memories")).Status);
    }

    [TestLibraryFact]
    public async Task A_file_of_the_wrong_length_is_rejected_and_the_next_candidate_tried()
    {
        var source = new FakeSource("sloppy") { OffBySeconds = i => i == 0 ? 45 : 1 };
        await fixture.AddSourceAsync(source);
        var track = await MissingTrackAsync("Portishead", "Roseland NYC Live");

        var done = await fixture.WaitAsync((await Api.CreateRequestAsync(new CreateRequest(RequestKind.Track, track))).Id);
        Dump(done);

        Assert.Equal(RequestState.InLibrary, done.State);
        Assert.Equal(2, done.Jobs!.Count);
        Assert.Equal(Verification.DurationMismatch, done.Jobs[0].Verification);
        Assert.Equal(Verification.Passed, done.Jobs[1].Verification);
    }

    [TestLibraryFact]
    public async Task Every_plugin_is_searched_and_when_a_candidate_fails_the_next_best_of_any_plugin_is_tried()
    {
        var broken = new FakeSource("broken") { OffBySeconds = _ => 90 };
        var good = new FakeSource("good");
        await fixture.AddSourceAsync(broken);
        await fixture.AddSourceAsync(good);
        var track = await MissingTrackAsync("Portishead", "Dummy");

        var done = await fixture.WaitAsync((await Api.CreateRequestAsync(new CreateRequest(RequestKind.Track, track))).Id);
        Dump(done);

        Assert.Equal(RequestState.InLibrary, done.State);
        // Both are as sure and as good, so their best candidates come before either's second.
        Assert.Equal(["broken", "good"], done.Jobs!.Select(j => j.Plugin));
        Assert.Equal(1, good.Searches);
    }

    [TestLibraryFact]
    public async Task The_best_quality_the_profile_allows_is_fetched_whichever_plugin_has_it()
    {
        var lossy = new FakeSource("lossy") { Format = "mp3", BitrateKbps = 320 };
        var lossless = new FakeSource("lossless") { Format = "flac", BitrateKbps = null };
        await fixture.AddSourceAsync(lossy);
        await fixture.AddSourceAsync(lossless);
        var track = await MissingTrackAsync("Daft Punk", "Random Access Memories");

        var done = await fixture.WaitAsync((await Api.CreateRequestAsync(new CreateRequest(RequestKind.Track, track))).Id);
        Dump(done);

        Assert.Equal(RequestState.InLibrary, done.State);
        Assert.Equal(["lossless"], done.Jobs!.Select(j => j.Plugin));
        // It said FLAC; the file is raw PCM, which is read and noted.
        Assert.Contains("Said to be FLAC, but it's PCM", done.Jobs![0].Log);
    }

    // A missing song of an album no other test takes, from the end of the list, so the tests before these take the
    // albums they always did.
    private async Task<Guid> FreshTrackAsync() =>
        (await Api.GetAlbumAsync((await fixture.TakeMissingAlbumAsync(1, fromEnd: true)).Id))!.Tracks.First(t => t.Status == TrackStatus.Missing).TrackId;

    [TestLibraryFact]
    public async Task Listen_now_asks_the_next_source_only_when_the_ones_before_found_nothing()
    {
        var first = new FakeSource("listen-first") { Candidates = 1 };
        var second = new FakeSource("listen-second") { Candidates = 1 };
        await fixture.AddSourceAsync(first);
        await fixture.AddSourceAsync(second);

        // The first finds it: the second isn't asked (#268).
        var heard = (await Api.StartListeningAsync(new StartListen(RequestKind.Track, await FreshTrackAsync())))[0];
        Assert.Equal(RequestState.Playable, (await fixture.WaitAsync(heard.RequestId)).State);
        Assert.Equal((1, 0), (first.Searches, second.Searches));

        // The first finds nothing: the second is asked.
        first.Finds = false;
        var next = (await Api.StartListeningAsync(new StartListen(RequestKind.Track, await FreshTrackAsync())))[0];
        var done = await fixture.WaitAsync(next.RequestId);
        Dump(done);
        Assert.Equal(RequestState.Playable, done.State);
        Assert.Equal(["listen-second"], done.Jobs!.Select(j => j.Plugin));
    }

    [TestLibraryFact]
    public async Task Each_list_has_its_own_order_and_a_source_turned_off_for_it_is_not_asked()
    {
        var first = new FakeSource("order-first") { Candidates = 1 };
        var second = new FakeSource("order-second") { Candidates = 1 };
        var a = await fixture.AddSourceAsync(first);
        var b = await fixture.AddSourceAsync(second);
        var fetch = await Api.GetFetchSettingsAsync();
        // Library additions: the second first, the first off. Listen now keeps their own order.
        await Api.SaveFetchSettingsAsync(fetch with { LibrarySources = [new SourceTurn(b.Id), new SourceTurn(a.Id, On: false)] });
        try
        {
            var done = await fixture.WaitAsync((await Api.CreateRequestAsync(new CreateRequest(RequestKind.Track, await FreshTrackAsync()))).Id);
            Dump(done);
            Assert.Equal(RequestState.InLibrary, done.State);
            Assert.Equal(["order-second"], done.Jobs!.Select(j => j.Plugin));
            Assert.Equal(0, first.Searches);
        }
        finally
        {
            await Api.SaveFetchSettingsAsync(fetch);
        }
    }

    [TestLibraryFact]
    public async Task A_library_addition_asks_the_next_source_while_what_it_has_is_below_the_cutoff()
    {
        var lossy = new FakeSource("cutoff-lossy") { Format = "mp3", BitrateKbps = 320, Candidates = 1 };
        var lossless = new FakeSource("cutoff-lossless") { Format = "flac", BitrateKbps = null, Candidates = 1 };
        var never = new FakeSource("cutoff-never") { Format = "flac", BitrateKbps = null, Candidates = 1 };
        await fixture.AddSourceAsync(lossy);
        await fixture.AddSourceAsync(lossless);
        await fixture.AddSourceAsync(never);

        var done = await fixture.WaitAsync((await Api.CreateRequestAsync(new CreateRequest(RequestKind.Track, await FreshTrackAsync()))).Id);
        Dump(done);

        // The lossy copy isn't enough, so the next is asked; its copy reaches the cutoff, so the list stops there.
        Assert.Equal(RequestState.InLibrary, done.State);
        Assert.Equal(["cutoff-lossless"], done.Jobs!.Select(j => j.Plugin));
        Assert.Equal((1, 1, 0), (lossy.Searches, lossless.Searches, never.Searches));
    }

    [TestLibraryFact]
    public async Task A_source_slower_than_the_time_limit_counts_as_finding_nothing()
    {
        var stuck = new TaskCompletionSource();
        var slow = new FakeSource("limit-slow") { Candidates = 1, Hold = stuck.Task };
        var quick = new FakeSource("limit-quick") { Candidates = 1 };
        await fixture.AddSourceAsync(slow);
        await fixture.AddSourceAsync(quick);
        var fetch = await Api.GetFetchSettingsAsync();
        await Api.SaveFetchSettingsAsync(fetch with { ListenNowSearchSeconds = 5 });
        try
        {
            var heard = (await Api.StartListeningAsync(new StartListen(RequestKind.Track, await FreshTrackAsync())))[0];
            var done = await fixture.WaitAsync(heard.RequestId);
            Dump(done);
            Assert.Equal(RequestState.Playable, done.State);
            Assert.Equal(["limit-quick"], done.Jobs!.Select(j => j.Plugin));
        }
        finally
        {
            stuck.TrySetResult();
            await Api.SaveFetchSettingsAsync(fetch);
        }
    }

    [TestLibraryFact]
    public async Task A_file_in_a_quality_the_profile_turns_off_is_refused_whatever_it_was_said_to_be()
    {
        var profile = await Api.GetQualityProfileAsync();
        await Api.SaveQualityProfileAsync(profile with
        {
            Steps = profile.Ordered().Select(s => new ProfileStep(s.Step.Key, s.Allowed && s.Step.Codec != CodecFamily.Uncompressed)).ToList(),
        });
        try
        {
            var source = new FakeSource("saysflac") { Format = "flac", BitrateKbps = null, Candidates = 1 };
            await fixture.AddSourceAsync(source);
            var track = await MissingTrackAsync("Daft Punk", "Human After All");

            var done = await fixture.WaitAsync((await Api.CreateRequestAsync(new CreateRequest(RequestKind.Track, track))).Id);
            Dump(done);
            await Api.CancelRequestAsync(done.Id);

            Assert.Equal(RequestState.NeedsReview, done.State);
            Assert.Equal(Verification.QualityRefused, done.Jobs!.Single().Verification);
            Assert.Contains("which the quality profile turns off", done.Jobs![0].VerificationDetail);
        }
        finally
        {
            await Api.SaveQualityProfileAsync(profile);
        }
    }

    [TestLibraryFact]
    public async Task Lossless_whose_highs_stop_as_an_mp3s_do_is_refused_and_the_next_candidate_fetched()
    {
        // Said to be a rip with its log, which puts it first; its spectrum says otherwise.
        var fake = new FakeSource("fakeflac") { Format = "flac", BitrateKbps = null, Candidates = 1, Vouched = true, FileName = "fake.wav" };
        var real = new FakeSource("realflac") { Format = "flac", BitrateKbps = null, Candidates = 1, FileName = "real.wav" };
        fixture.Importer.Cutoffs["fake.wav"] = 16570;
        await fixture.AddSourceAsync(fake);
        await fixture.AddSourceAsync(real);
        var track = await MissingTrackAsync("Daft Punk", "Homework");

        var done = await fixture.WaitAsync((await Api.CreateRequestAsync(new CreateRequest(RequestKind.Track, track))).Id);
        Dump(done);

        Assert.Equal(RequestState.InLibrary, done.State);
        Assert.Equal(["fakeflac", "realflac"], done.Jobs!.Select(j => j.Plugin));
        Assert.Equal(Verification.SuspectLossless, done.Jobs![0].Verification);
        Assert.EndsWith("but its highs stop at 16.6 kHz: it seems to be lossy, low quality", done.Jobs[0].VerificationDetail);
        // Both were checked, in staging.
        Assert.Contains(fixture.Importer.Spectra, r => r.Files.Any(f => f.Root == SpectrumFile.Staging && f.Path.EndsWith("/real.wav")));
        using var scope = fixture.Factory.Services.CreateScope();
        var file = await scope.ServiceProvider.GetRequiredService<Melodex.Core.Data.MelodexDbContext>().LibraryFiles.SingleAsync(f => f.TrackId == track);
        Assert.Null(file.CutoffHz);
        Assert.NotNull(file.SpectrumCheckedAt);
    }

    [TestLibraryFact]
    public async Task A_copy_turned_away_for_seeming_lossy_can_be_kept_anyway()
    {
        await fixture.AddSourceAsync(new FakeSource("onlyfake") { Format = "flac", BitrateKbps = null, Candidates = 1, FileName = "onlyfake.wav" });
        fixture.Importer.Cutoffs["onlyfake.wav"] = 16570;
        try
        {
            var track = await MissingTrackAsync("Daft Punk", "Homework");
            var done = await fixture.WaitAsync((await Api.CreateRequestAsync(new CreateRequest(RequestKind.Track, track))).Id);
            Assert.Equal(RequestState.NeedsReview, done.State);
            var refused = Assert.Single(done.Jobs!);
            Assert.Equal(Verification.SuspectLossless, refused.Verification);

            // Kept as it is, without fetching again, and counted as what it seems.
            await Api.KeepRequestAsync(done.Id, refused.Id);
            var kept = await fixture.WaitAsync(done.Id);
            Dump(kept);
            Assert.Equal(RequestState.InLibrary, kept.State);
            Assert.Single(kept.Jobs!);
            Assert.Contains("Keeping it anyway", kept.Jobs![0].Log);
            using var scope = fixture.Factory.Services.CreateScope();
            var file = await scope.ServiceProvider.GetRequiredService<Melodex.Core.Data.MelodexDbContext>().LibraryFiles.SingleAsync(f => f.TrackId == track);
            Assert.Equal(16570, file.CutoffHz);
            Assert.True(file.Quality.Suspect);

            // Once kept, there's nothing left to keep.
            await Assert.ThrowsAnyAsync<Exception>(() => Api.KeepRequestAsync(done.Id, refused.Id));
        }
        finally
        {
            fixture.Importer.Cutoffs.TryRemove("onlyfake.wav", out _);
        }
    }

    [TestLibraryFact]
    public async Task A_copy_turned_away_for_its_length_can_be_kept_anyway_and_says_so()
    {
        await fixture.AddSourceAsync(new FakeSource("toolong") { OffBySeconds = _ => 40, Candidates = 1 });
        var track = await MissingTrackAsync("Portishead", "Dummy");
        var done = await fixture.WaitAsync((await Api.CreateRequestAsync(new CreateRequest(RequestKind.Track, track))).Id);
        Assert.Equal(RequestState.NeedsReview, done.State);
        var refused = Assert.Single(done.Jobs!);
        Assert.Equal(Verification.DurationMismatch, refused.Verification);
        Assert.True(refused.Keepable);

        // Kept as it is, without fetching again, and the request and the song's file say it was kept by hand.
        await Api.KeepRequestAsync(done.Id, refused.Id);
        var kept = await fixture.WaitAsync(done.Id);
        Dump(kept);
        Assert.Equal(RequestState.InLibrary, kept.State);
        Assert.Single(kept.Jobs!);
        Assert.False(kept.Jobs![0].Keepable);
        Assert.StartsWith("its length: ", kept.KeptAnyway);
        var file = Assert.Single((await Api.GetTrackAsync(track))!.Files);
        Assert.Equal(kept.KeptAnyway, file.KeptAnyway);
        await Assert.ThrowsAnyAsync<Exception>(() => Api.KeepRequestAsync(done.Id, refused.Id));
    }

    [TestLibraryFact]
    public async Task A_candidate_picked_to_keep_is_kept_whatever_its_length()
    {
        var source = new FakeSource("allwrong") { OffBySeconds = _ => 50 };
        await fixture.AddSourceAsync(source);
        var track = await MissingTrackAsync("Portishead", "Dummy");
        var done = await fixture.WaitAsync((await Api.CreateRequestAsync(new CreateRequest(RequestKind.Track, track))).Id);
        Assert.Equal(RequestState.NeedsReview, done.State);
        var job = done.Jobs![0];

        // Fetched without checking it again, it's filed though it's the wrong length.
        var searches = source.Searches;
        await Api.ChooseCandidateAsync(done.Id, new ChooseCandidate(job.Id, job.Candidates[2].CandidateId, Keep: true));
        done = await fixture.WaitAsync(done.Id);
        Dump(done);
        Assert.Equal(RequestState.InLibrary, done.State);
        Assert.Equal(searches, source.Searches);
        Assert.StartsWith("its length: ", done.KeptAnyway);
        Assert.Contains("without checking its length or quality", done.Jobs!.Last().Log);
    }

    [TestLibraryFact]
    public async Task Lossless_that_seems_lossy_can_be_kept_as_what_it_seems()
    {
        var profile = await Api.GetQualityProfileAsync();
        await Api.SaveQualityProfileAsync(profile with { Suspect = SuspectLossless.Keep });
        try
        {
            var source = new FakeSource("seemslossy") { Format = "flac", BitrateKbps = null, Candidates = 1, FileName = "seems.wav" };
            fixture.Importer.Cutoffs["seems.wav"] = 19500;
            await fixture.AddSourceAsync(source);
            var track = await MissingTrackAsync("Daft Punk", "Homework");

            var done = await fixture.WaitAsync((await Api.CreateRequestAsync(new CreateRequest(RequestKind.Track, track))).Id);
            Dump(done);

            Assert.Equal(RequestState.InLibrary, done.State);
            Assert.Contains("seems lossy: its highs stop at 19.5 kHz", done.Jobs!.Single().Log);
            using var scope = fixture.Factory.Services.CreateScope();
            var file = await scope.ServiceProvider.GetRequiredService<Melodex.Core.Data.MelodexDbContext>().LibraryFiles.SingleAsync(f => f.TrackId == track);
            Assert.Equal(19500, file.CutoffHz);
            Assert.Equal(QualityLevel.Good, file.Quality.Level);
        }
        finally
        {
            await Api.SaveQualityProfileAsync(profile);
        }
    }

    [TestLibraryFact]
    public async Task The_librarys_lossless_files_are_checked_and_those_that_seem_lossy_listed()
    {
        fixture.Importer.Cutoffs["04. Da Funk.flac"] = 16000;
        await fixture.SettleTasksAsync();
        try
        {
            var task = await Api.CheckSpectraAsync(again: true);
            for (var deadline = DateTime.UtcNow.AddMinutes(3); task.Active && DateTime.UtcNow < deadline; task = (await Api.GetTaskAsync(task.Id))!)
                await Task.Delay(50);
            output.WriteLine(task.Progress);

            var status = await Api.GetSpectrumStatusAsync();
            output.WriteLine($"{status.Checked} of {status.Lossless}; spectra asked: {string.Join(", ", fixture.Importer.Spectra.SelectMany(r => r.Files).Select(f => f.Path).Take(5))}");
            Assert.Equal(status.Lossless, status.Checked);
            var suspect = Assert.Single(status.Suspects);
            Assert.EndsWith("04. Da Funk.flac", suspect.Path);
            Assert.Equal((QualityLevel.Low, true), (suspect.Quality.Level, suspect.Quality.Suspect));
            Assert.Contains("seems lossy: its highs stop at 16.0 kHz", suspect.Quality.Details);
            // Only the library was read, and only its lossless files.
            Assert.All(fixture.Importer.Spectra.SelectMany(r => r.Files).Where(f => f.Root == SpectrumFile.Library),
                f => Assert.True(f.Path.EndsWith(".flac") || f.Path.EndsWith(".wav"), f.Path));

            // Trusted, it's lossless again, and checking everything again leaves it so.
            await Api.TrustLosslessAsync([suspect.Id]);
            Assert.Empty((await Api.GetSpectrumStatusAsync()).Suspects);
            task = await Api.CheckSpectraAsync(again: true);
            for (var deadline = DateTime.UtcNow.AddMinutes(3); task.Active && DateTime.UtcNow < deadline; task = (await Api.GetTaskAsync(task.Id))!)
                await Task.Delay(50);
            Assert.Empty((await Api.GetSpectrumStatusAsync()).Suspects);
        }
        finally
        {
            fixture.Importer.Cutoffs.TryRemove("04. Da Funk.flac", out _);
            using var scope = fixture.Factory.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<Melodex.Core.Data.MelodexDbContext>().LibraryFiles
                .ExecuteUpdateAsync(u => u.SetProperty(f => f.TrustedAt, (DateTime?)null));
        }
    }

    [TestLibraryFact]
    public async Task A_slow_fetch_runs_past_the_limit_while_it_moves_and_is_cancelled_once_it_stalls()
    {
        // 200 steps of at least 20 ms is longer than the fixture's three-second limit; then it stays at 80 %.
        var stalls = new FakeSource("stalls") { Candidates = 1, ProgressSteps = Enumerable.Range(1, 200).Select(i => i / 250.0).ToList() };
        var good = new FakeSource("good");
        await fixture.AddSourceAsync(stalls);
        await fixture.AddSourceAsync(good);
        var track = await MissingTrackAsync("Portishead", "Magic Doors");

        var done = await fixture.WaitAsync((await Api.CreateRequestAsync(new CreateRequest(RequestKind.Track, track))).Id);
        Dump(done);

        Assert.Equal(RequestState.InLibrary, done.State);
        Assert.Equal(["stalls", "good"], done.Jobs!.Select(j => j.Plugin));
        Assert.Contains("made no progress for 3 seconds at 80", done.Jobs![0].Log);
        Assert.Equal(1, stalls.Cancels);
    }

    [TestLibraryFact]
    public async Task A_request_cancelled_while_its_fetch_reports_progress_stays_cancelled()
    {
        var slow = new FakeSource("slow") { Candidates = 1, ProgressSteps = Enumerable.Range(1, 1000).Select(i => i / 1000.0).ToList() };
        await fixture.AddSourceAsync(slow);
        var track = await MissingTrackAsync("Portishead", "Magic Doors");
        var id = (await Api.CreateRequestAsync(new CreateRequest(RequestKind.Track, track))).Id;
        while ((await Api.GetRequestAsync(id))!.Detail?.Contains('%') != true)
            await Task.Delay(20);

        await Api.CancelRequestAsync(id);
        // Once the plugin is told to stop and the job has finished, nothing is left that could set it going again.
        var done = (await Api.GetRequestAsync(id))!;
        for (var deadline = DateTime.UtcNow.AddSeconds(30);
             (slow.Cancels == 0 || done.Jobs!.Any(j => j.State is JobState.Queued or JobState.Running)) && DateTime.UtcNow < deadline;
             done = (await Api.GetRequestAsync(id))!)
            await Task.Delay(20);
        Dump(done);
        Assert.Equal(RequestState.Cancelled, done.State);
        Assert.Equal(JobState.Cancelled, done.Jobs!.Single().State);
        Assert.Equal(1, slow.Cancels);
    }

    [TestLibraryFact]
    public async Task When_every_plugin_fails_the_request_needs_review_and_can_be_retried()
    {
        var source = new FakeSource("nothing") { Finds = false };
        await fixture.AddSourceAsync(source);
        var track = await MissingTrackAsync("Portishead", "Portishead");

        var done = await fixture.WaitAsync((await Api.CreateRequestAsync(new CreateRequest(RequestKind.Track, track))).Id);
        Dump(done);
        Assert.Equal(RequestState.NeedsReview, done.State);
        Assert.Contains("found nothing", done.Detail);

        source.Finds = true;
        await Api.RetryRequestAsync(done.Id);
        done = await fixture.WaitAsync(done.Id);
        Dump(done);
        Assert.Equal(RequestState.InLibrary, done.State);
    }

    [TestLibraryFact]
    public async Task A_candidate_picked_from_an_earlier_search_is_fetched_without_searching_again()
    {
        // Only the third candidate is the right length, and only two are tried per plugin.
        var source = new FakeSource("picky") { OffBySeconds = i => i == 2 ? 0 : 60 };
        await fixture.AddSourceAsync(source);
        var track = await MissingTrackAsync("Portishead", "Portishead");

        var done = await fixture.WaitAsync((await Api.CreateRequestAsync(new CreateRequest(RequestKind.Track, track))).Id);
        Assert.Equal(RequestState.NeedsReview, done.State);
        var job = done.Jobs![0];
        Assert.Equal(3, job.Candidates.Count);

        var searches = source.Searches;
        await Api.ChooseCandidateAsync(done.Id, new ChooseCandidate(job.Id, job.Candidates[2].CandidateId));
        done = await fixture.WaitAsync(done.Id);
        Dump(done);
        Assert.Equal(RequestState.InLibrary, done.State);
        Assert.Equal(searches, source.Searches);
        Assert.Equal(Verification.Passed, done.Jobs!.Last().Verification);
    }

    [TestLibraryFact]
    public async Task Approving_a_review_suggestion_matches_the_file()
    {
        var item = (await Api.GetReviewAsync()).First(i => i.Suggestion is not null);
        await Api.MatchFileAsync(item.FileId, new MatchFile(item.Suggestion!.TrackId));
        Assert.DoesNotContain(await Api.GetReviewAsync(), i => i.FileId == item.FileId);
        if (item.Suggestion.AlbumId is { } albumId)
            Assert.Contains((await Api.GetAlbumAsync(albumId, item.Suggestion.EditionId))!.Tracks,
                t => t.TrackId == item.Suggestion.TrackId && t.Status == TrackStatus.Owned);
    }

    [TestLibraryFact]
    public async Task Asking_twice_returns_the_same_request()
    {
        // Its searches wait, so the first request is still going when it's asked for again.
        var searching = new TaskCompletionSource();
        await fixture.AddSourceAsync(new FakeSource("slow") { Finds = false, Hold = searching.Task });
        var album = await fixture.AlbumAsync("Portishead", "Dummy");
        try
        {
            var first = await Api.CreateRequestAsync(new CreateRequest(RequestKind.Artist, album.ArtistId));
            var second = await Api.CreateRequestAsync(new CreateRequest(RequestKind.Artist, album.ArtistId));
            Assert.Equal(first.Id, second.Id);
            await Api.CancelRequestAsync(first.Id);
            var cancelled = (await Api.GetRequestAsync(first.Id))!;
            Assert.Equal(RequestState.Cancelled, cancelled.State);
            // It says what it's for, to link to.
            Assert.Equal(album.ArtistId, cancelled.Target?.ArtistId);
            Assert.Equal("Portishead", cancelled.Target?.Name);
        }
        finally
        {
            searching.SetResult();
        }
    }

    [TestLibraryFact]
    public async Task Without_retrieval_plugins_a_request_fails_and_says_to_add_one()
    {
        var track = await MissingTrackAsync("Daft Punk", "Homework");
        var done = await fixture.WaitAsync((await Api.CreateRequestAsync(new CreateRequest(RequestKind.Track, track))).Id);
        Assert.Equal(RequestState.Failed, done.State);
        Assert.Contains("Add one under Settings → Plugins", done.Detail);
        await Api.CancelRequestAsync(done.Id);
    }

    [TestLibraryFact]
    public async Task A_request_that_failed_can_be_dismissed()
    {
        var track = await MissingTrackAsync("Daft Punk", "Homework");
        var done = await fixture.WaitAsync((await Api.CreateRequestAsync(new CreateRequest(RequestKind.Track, track))).Id);
        Assert.Equal(RequestState.Failed, done.State);

        await Api.CancelRequestAsync(done.Id);

        var dismissed = (await Api.GetRequestAsync(done.Id))!;
        Assert.Equal(RequestState.Cancelled, dismissed.State);
        Assert.Equal("Dismissed", dismissed.Detail);
    }

    [TestLibraryFact]
    public async Task A_request_that_stopped_short_is_settled_once_its_song_is_here_or_asked_for_again()
    {
        var (owned, scope) = await OwnedAsync("Discovery (2001)/10 Voyager.mp3");
        var missing = await MissingTrackAsync("Daft Punk", "Homework");
        using (scope)
        {
            var db = scope.ServiceProvider.GetRequiredService<Melodex.Core.Data.MelodexDbContext>();
            Melodex.Core.Data.Request Stuck(Guid track, DateTime at) => new()
            {
                TargetKind = Melodex.Core.Data.EntityKind.Track, TargetId = track, Title = "Song", Requester = "test",
                Mode = Melodex.Core.Data.RequestMode.Permanent, Status = Melodex.Core.Data.RequestStatus.NeedsReview, CreatedAt = at,
            };
            var now = DateTime.UtcNow;
            // In the library by other means; asked for twice and failed both times; and still missing.
            var here = Stuck(owned.TrackId!.Value, now);
            var older = Stuck(missing, now.AddMinutes(-5));
            var newer = Stuck(missing, now);
            db.Requests.AddRange(here, older, newer);
            await db.SaveChangesAsync();

            await scope.ServiceProvider.GetRequiredService<RequestService>().SettleAsync(CancellationToken.None);

            foreach (var request in new[] { here, older, newer })
                await db.Entry(request).ReloadAsync();
            Assert.Equal((Melodex.Core.Data.RequestStatus.InLibrary, "In the library now"), (here.Status, here.Detail));
            Assert.Equal((Melodex.Core.Data.RequestStatus.Cancelled, "Asked for again"), (older.Status, older.Detail));
            Assert.Equal(Melodex.Core.Data.RequestStatus.NeedsReview, newer.Status);
            db.Requests.RemoveRange(here, older, newer);
            await db.SaveChangesAsync();
        }
    }

    /// <summary>An owned file of the test library, by the end of its path, with the database to look at it.</summary>
    private async Task<(Melodex.Core.Data.LibraryFile File, IServiceScope Scope)> OwnedAsync(string pathEnd)
    {
        var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<Melodex.Core.Data.MelodexDbContext>();
        var file = await db.LibraryFiles.SingleAsync(f => f.Path.EndsWith(pathEnd));
        Assert.NotNull(file.TrackId);
        return (file, scope);
    }

    private async Task<RequestInfo> UpgradeAsync(Guid fileId, Guid trackId)
    {
        var found = await Api.SearchUpgradesAsync(new FormatScope(FormatScopeKind.Track, trackId));
        Assert.Equal((1, 1), (found.Upgradable, found.Queued));
        using var scope = fixture.Factory.Services.CreateScope();
        var request = await scope.ServiceProvider.GetRequiredService<Melodex.Core.Data.MelodexDbContext>().Requests
            .Where(r => r.UpgradesFileId == fileId).OrderByDescending(r => r.CreatedAt).FirstAsync();
        var done = await fixture.WaitAsync(request.Id);
        Dump(done);
        Assert.True(done.Upgrade);
        return done;
    }

    [TestLibraryFact]
    public async Task A_look_through_the_library_keeps_a_few_upgrades_going_until_its_stopped()
    {
        var saved = (await Api.GetUpgradesAsync()).Settings;
        var started = DateTime.UtcNow;
        try
        {
            await Api.SaveUpgradeSettingsAsync(saved with { Scheduled = false, AtATime = 2 });
            var found = await Api.SearchUpgradesAsync(new FormatScope(FormatScopeKind.Library));
            Assert.Equal(2, found.Queued);
            Assert.True(found.Upgradable > 3, $"{found.Upgradable} upgradable");
            var run = await Api.GetUpgradeRunAsync();
            Assert.NotNull(run);
            Assert.True(run.ByHand);
            Assert.Null(run.Until);

            // With nothing to fetch from, each fails at once, and the next is asked for in its place: never more than two
            // at a time, and no limit to how many.
            var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(1);
            while (run is { Asked: <= 3 } && DateTime.UtcNow < deadline)
            {
                Assert.True(run.Going <= 2, $"{run.Going} going");
                await Task.Delay(250);
                run = await Api.GetUpgradeRunAsync();
            }
            Assert.True(run?.Asked > 3, $"Asked for {run?.Asked}");

            // Stopped, it asks for no more, and those not started are cancelled.
            Assert.True(await Api.StopUpgradesAsync());
            Assert.Null(await Api.GetUpgradeRunAsync());
            Assert.False(await Api.StopUpgradesAsync());
            using var scope = fixture.Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
            Assert.False(await db.Requests.AnyAsync(r => r.UpgradesFileId != null && r.CreatedAt >= started && r.Status == Melodex.Core.Data.RequestStatus.Queued));
            var asked = await db.Requests.CountAsync(r => r.UpgradesFileId != null && r.CreatedAt >= started);
            await Task.Delay(TimeSpan.FromSeconds(6));
            Assert.Equal(asked, await db.Requests.CountAsync(r => r.UpgradesFileId != null && r.CreatedAt >= started));
        }
        finally
        {
            await Api.StopUpgradesAsync();
            await Api.SaveUpgradeSettingsAsync(saved);
            using var scope = fixture.Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
            await fixture.SettleRequestsAsync();
            db.Requests.RemoveRange(await db.Requests.Where(r => r.UpgradesFileId != null && r.CreatedAt >= started).ToListAsync());
            await db.SaveChangesAsync();
        }
    }

    [TestLibraryFact]
    public async Task An_owned_mp3_is_upgraded_in_its_place_its_old_file_held_and_put_back()
    {
        await fixture.AddSourceAsync(new FakeSource("better") { Candidates = 1, BitrateKbps = null, FileName = "better.wav" });
        var (file, scope) = await OwnedAsync("Discovery (2001)/10 Voyager.mp3");
        using var owned = scope;
        var (fileId, trackId, oldPath) = (file.Id, file.TrackId!.Value, file.Path);
        try
        {
            // The fake source's copies are WAV, which the main profile's FLAC cutoff ranks below: this song's own cutoff takes them.
            await Api.SaveQualityOverrideAsync("tracks", trackId, new QualityOverride(QualityOverrideKind.Cutoff, new QualityStep(CodecFamily.Uncompressed, QualityLevel.Lossless).Key));
            var done = await UpgradeAsync(fileId, trackId);

            Assert.Equal(RequestState.InLibrary, done.State);
            Assert.Matches("^Upgraded from MP3 [0-9]+ to PCM [0-9/.]+\\.$", done.Detail!);
            // The same library file, in the old one's place less its extension; the old one is held in staging.
            var replace = Assert.Single(fixture.Importer.Replaces, r => r.Path == oldPath);
            Assert.EndsWith("/better.wav", replace.Staged);
            Assert.StartsWith("held/", replace.Hold);
            var db = scope.ServiceProvider.GetRequiredService<Melodex.Core.Data.MelodexDbContext>();
            var upgraded = await db.LibraryFiles.AsNoTracking().SingleAsync(f => f.Id == fileId);
            Assert.Equal(Path.ChangeExtension(oldPath, ".wav"), upgraded.Path);
            Assert.Equal((trackId, "pcm"), (upgraded.TrackId!.Value, upgraded.Codec));
            Assert.False(File.Exists(Path.Combine(fixture.Music, oldPath)));
            var held = Assert.Single(await Api.GetHeldFilesAsync(trackId));
            Assert.Equal((oldPath, "mp3", "pcm"), (held.Path, held.Was.Codec, held.Now?.Codec));
            Assert.True(File.Exists(Path.Combine(fixture.Staging, $"{replace.Hold}/10 Voyager.mp3")));
            Assert.Contains(await Api.GetHeldFilesAsync(), h => h.Id == held.Id);
            Assert.Equal(fileId, held.FileId);

            // Both can be played, to compare them: the held one from where it's held (#239).
            var original = (await Api.GetHeldPlayInfoAsync(held.Id))!;
            Assert.Equal((trackId, "audio/mpeg"), (original.TrackId, original.MediaType));
            using (var anyone = fixture.Factory.CreateClient())
            {
                var bytes = await anyone.GetByteArrayAsync(original.StreamUrl);
                Assert.Equal(new FileInfo(Path.Combine(fixture.Staging, $"{replace.Hold}/10 Voyager.mp3")).Length, bytes.Length);
                Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await anyone.GetAsync(original.StreamUrl.Split('?')[0])).StatusCode);
            }

            // Put back, the better copy goes, and the song isn't upgraded again.
            await Api.RestoreHeldFileAsync(held.Id, never: true);
            var restored = await db.LibraryFiles.AsNoTracking().SingleAsync(f => f.Id == fileId);
            Assert.Equal((oldPath, "mp3"), (restored.Path, restored.Codec));
            Assert.True(File.Exists(Path.Combine(fixture.Music, oldPath)));
            Assert.False(File.Exists(Path.Combine(fixture.Music, upgraded.Path)));
            Assert.Empty(await Api.GetHeldFilesAsync(trackId));
            Assert.Null(await Api.GetHeldPlayInfoAsync(held.Id));
            Assert.Equal(QualityOverrideKind.NeverUpgrade, (await Api.GetQualitySettingAsync("tracks", trackId, null))!.Kind);
            Assert.Equal(0, (await Api.SearchUpgradesAsync(new FormatScope(FormatScopeKind.Track, trackId))).Upgradable);
        }
        finally
        {
            await Api.SaveQualityOverrideAsync("tracks", trackId, new QualityOverride(QualityOverrideKind.Inherit));
        }
    }

    [TestLibraryFact]
    public async Task An_upgrade_fetches_only_what_may_be_better_and_keeps_only_what_is()
    {
        var (file, scope) = await OwnedAsync("Discovery (2001)/11 Veridis Quo.mp3");
        using var owned = scope;
        var (fileId, trackId, oldPath) = (file.Id, file.TrackId!.Value, file.Path);

        // Said to be no better: not even fetched.
        var worse = new FakeSource("worse") { Format = "mp3", BitrateKbps = 8, Candidates = 1 };
        await fixture.AddSourceAsync(worse);
        var done = await UpgradeAsync(fileId, trackId);
        Assert.Equal(RequestState.InLibrary, done.State);
        Assert.Matches("^Nothing better found: worse found nothing better than the MP3 [0-9]+ you have", done.Detail!);
        Assert.Equal(0, worse.Fetches);
        await fixture.RemoveSourcesAsync();

        // Said to be better, but short of the cutoff, as all yt-dlp can get is: not fetched either (#146).
        var lossy = new FakeSource("lossy") { Format = "mp3", BitrateKbps = 320, Candidates = 1 };
        await fixture.AddSourceAsync(lossy);
        done = await UpgradeAsync(fileId, trackId);
        Assert.Equal(RequestState.InLibrary, done.State);
        Assert.Matches("^Nothing better found: lossy found nothing that reaches the FLAC [A-Za-z]+ cutoff", done.Detail!);
        Assert.Equal(0, lossy.Fetches);
        await fixture.RemoveSourcesAsync();


        // Said to be lossless, but it seems to be as low as what's there: fetched, checked and not kept.
        var profile = await Api.GetQualityProfileAsync();
        var lowToo = profile.Ordered().Select(s => new ProfileStep(s.Step.Key, s.Allowed || s.Step == new QualityStep(CodecFamily.Mp3, QualityLevel.Low))).ToList();
        await Api.SaveQualityProfileAsync(profile with { Suspect = SuspectLossless.Keep, Steps = lowToo });
        fixture.Importer.Cutoffs["seemslow.wav"] = 15000;
        try
        {
            await fixture.AddSourceAsync(new FakeSource("seemslow") { Format = "flac", BitrateKbps = null, Candidates = 1, FileName = "seemslow.wav" });
            done = await UpgradeAsync(fileId, trackId);
            Assert.Equal(RequestState.InLibrary, done.State);
            Assert.Equal(Verification.NotBetter, done.Jobs!.Single().Verification);
            Assert.Matches("^It's PCM [0-9/.]+, no better than the MP3 [0-9]+ you have$", done.Jobs![0].VerificationDetail!);
            Assert.True(File.Exists(Path.Combine(fixture.Music, oldPath)));
            Assert.Empty(await Api.GetHeldFilesAsync(trackId));
        }
        finally
        {
            fixture.Importer.Cutoffs.TryRemove("seemslow.wav", out _);
            await Api.SaveQualityProfileAsync(profile);
        }
    }

    [TestLibraryFact]
    public async Task An_upgrade_is_as_long_as_the_file_it_replaces_not_just_another_take_of_the_title()
    {
        var (file, scope) = await OwnedAsync("Discovery (2001)/12 Short Circuit.mp3");
        using var owned = scope;
        var (fileId, trackId, oldPath) = (file.Id, file.TrackId!.Value, file.Path);
        var db = scope.ServiceProvider.GetRequiredService<Melodex.Core.Data.MelodexDbContext>();
        // As a live bootleg's songs often are: no length in the catalogue, so only the file you have says how long it is.
        var track = await db.Tracks.AsNoTracking().SingleAsync(t => t.Id == trackId);
        var listed = await db.EditionTracks.AsNoTracking().Where(et => et.TrackId == trackId).Select(et => new { et.EditionId, et.Duration }).ToListAsync();
        await db.Tracks.Where(t => t.Id == trackId).ExecuteUpdateAsync(u => u.SetProperty(t => t.Duration, (TimeSpan?)null));
        await db.EditionTracks.Where(et => et.TrackId == trackId).ExecuteUpdateAsync(u => u.SetProperty(et => et.Duration, (TimeSpan?)null));
        try
        {
            // WAV reaches this song's own cutoff, so only its length can stop it.
            await Api.SaveQualityOverrideAsync("tracks", trackId, new QualityOverride(QualityOverrideKind.Cutoff, new QualityStep(CodecFamily.Uncompressed, QualityLevel.Lossless).Key));
            // Another take of the same title, 25 seconds longer than your file: refused (#177).
            await fixture.AddSourceAsync(new FakeSource("othertake") { Candidates = 1, BitrateKbps = null, OffBySeconds = _ => 25 });
            var done = await UpgradeAsync(fileId, trackId);
            Assert.Equal(RequestState.InLibrary, done.State);
            Assert.Equal(Verification.DurationMismatch, done.Jobs!.Single().Verification);
            Assert.True(File.Exists(Path.Combine(fixture.Music, oldPath)));
            Assert.Empty(await Api.GetHeldFilesAsync(trackId));
        }
        finally
        {
            await fixture.RemoveSourcesAsync();
            await Api.SaveQualityOverrideAsync("tracks", trackId, new QualityOverride(QualityOverrideKind.Inherit));
            await db.Tracks.Where(t => t.Id == trackId).ExecuteUpdateAsync(u => u.SetProperty(t => t.Duration, track.Duration));
            foreach (var et in listed)
                await db.EditionTracks.Where(x => x.TrackId == trackId && x.EditionId == et.EditionId).ExecuteUpdateAsync(u => u.SetProperty(x => x.Duration, et.Duration));
        }
    }

    [TestLibraryFact]
    public async Task A_song_can_be_replaced_keeping_its_place_and_passing_over_the_copy_it_has()
    {
        var (file, scope) = await OwnedAsync("Discovery (2001)/03 Digital Love.mp3");
        using var owned = scope;
        var (fileId, trackId, oldPath) = (file.Id, file.TrackId!.Value, file.Path);
        var db = scope.ServiceProvider.GetRequiredService<Melodex.Core.Data.MelodexDbContext>();
        var source = new FakeSource("another") { Candidates = 1, BitrateKbps = null };
        await fixture.AddSourceAsync(source);
        try
        {
            var asked = await Api.ReplaceFileAsync(fileId);
            Assert.True(asked.Replace);
            Assert.False(asked.Upgrade);
            // Asking again while it's going gives the same request.
            Assert.Equal(asked.Id, (await Api.ReplaceFileAsync(fileId)).Id);
            var done = await fixture.WaitAsync(asked.Id);
            Dump(done);
            Assert.Equal(RequestState.InLibrary, done.State);
            Assert.StartsWith("Replaced the MP3", done.Detail);
            Assert.Equal(1, source.Fetches);
            // The same library file and song, so its place in playlists stays; the old file is held, to put back.
            var replaced = await db.LibraryFiles.AsNoTracking().SingleAsync(f => f.Id == fileId);
            Assert.Equal(trackId, replaced.TrackId);
            Assert.NotEqual(oldPath, replaced.Path);
            var held = Assert.Single(await Api.GetHeldFilesAsync(trackId));
            Assert.Equal(oldPath, held.Path);

            // Asked again, the copy it fetched is passed over, and nothing else is found: the song stays as it is.
            var again = await fixture.WaitAsync((await Api.ReplaceFileAsync(fileId)).Id);
            Assert.Equal(RequestState.Failed, again.State);
            Assert.Contains("found only the copy you have", again.Detail);
            Assert.Equal(1, source.Fetches);

            await Api.RestoreHeldFileAsync(held.Id, never: false);
            Assert.Equal(oldPath, (await db.LibraryFiles.AsNoTracking().SingleAsync(f => f.Id == fileId)).Path);
        }
        finally
        {
            await fixture.RemoveSourcesAsync();
        }
    }

    [TestLibraryFact]
    public async Task Songs_never_to_be_upgraded_and_songs_set_aside_are_not_upgradable()
    {
        var album = await fixture.AlbumAsync("Daft Punk", "Discovery");
        var before = await Api.SearchUpgradesAsync(new FormatScope(FormatScopeKind.Album, album.Id));
        var (file, scope) = await OwnedAsync("Discovery (2001)/06 Nightvision.mp3");
        using var owned = scope;
        var trackId = file.TrackId!.Value;
        await Api.SaveQualityOverrideAsync("tracks", trackId, new QualityOverride(QualityOverrideKind.NeverUpgrade));
        try
        {
            var after = await Api.SearchUpgradesAsync(new FormatScope(FormatScopeKind.Album, album.Id));
            Assert.Equal(before.Upgradable - 1, after.Upgradable);
        }
        finally
        {
            await Api.SaveQualityOverrideAsync("tracks", trackId, new QualityOverride(QualityOverrideKind.Inherit));
            using var cancel = fixture.Factory.Services.CreateScope();
            var db = cancel.ServiceProvider.GetRequiredService<Melodex.Core.Data.MelodexDbContext>();
            foreach (var id in await db.Requests.Where(r => r.UpgradesFileId != null && r.Status != Melodex.Core.Data.RequestStatus.Cancelled).Select(r => r.Id).ToListAsync())
                await fixture.WaitAsync(id);
        }
    }

    [TestLibraryFact]
    public async Task Upgrades_give_no_warning_without_a_media_server()
    {
        // Nothing to lose stars or plays in (#264).
        var status = await Api.GetUpgradesAsync();
        Assert.Null(status.Warning);
        Assert.True(status.Settings.Scheduled);
        Assert.Equal([DayOfWeek.Monday], status.Settings.Days);
        Assert.Equal((5, OldFiles.Hold, 14), (status.Settings.AtATime, status.Settings.OldFiles, status.Settings.HoldDays));
        Assert.Null(status.Settings.PerRun);
        Assert.NotNull(status.NextRun);
    }

    [TestLibraryFact]
    public async Task Scheduled_upgrades_keep_a_few_going_and_stop_when_the_window_closes()
    {
        var before = await Api.GetUpgradesAsync();
        await Api.SaveUpgradeSettingsAsync(before.Settings with { AtATime = 1 });
        var now = DateTime.UtcNow;
        using var scope = fixture.Factory.Services.CreateScope();
        var upgrades = scope.ServiceProvider.GetRequiredService<Upgrades>();
        var db = scope.ServiceProvider.GetRequiredService<Melodex.Core.Data.MelodexDbContext>();
        try
        {
            // A window opens, so a look starts, and keeps one going at most.
            await upgrades.StartScheduledAsync(now.AddHours(-1), now.AddHours(1), now, default);
            await upgrades.RunScheduledAsync(now, default);
            var status = await Api.GetUpgradesAsync();
            Assert.True(status.Running);
            Assert.Equal((false, Upgrades.ScheduledRequester), (status.Run!.ByHand, status.Run.Requester));
            Assert.NotNull(status.Run.Until);
            Assert.True(await db.Requests.CountAsync(r => r.Requester == Upgrades.ScheduledRequester && !RequestService.Finished.Contains(r.Status)) <= 1);

            // Two days on, the window has closed: nothing more is asked for, and any not started never will be.
            Assert.Equal(0, await upgrades.RunScheduledAsync(now.AddDays(2), default));
            Assert.False(await db.Requests.AnyAsync(r => r.Requester == Upgrades.ScheduledRequester && r.Status == Melodex.Core.Data.RequestStatus.Queued));
            Assert.False((await Api.GetUpgradesAsync()).Running);
        }
        finally
        {
            await Api.SaveUpgradeSettingsAsync(before.Settings);
            foreach (var id in await db.Requests.Where(r => r.Requester == Upgrades.ScheduledRequester && r.Status != Melodex.Core.Data.RequestStatus.Cancelled).Select(r => r.Id).ToListAsync())
                await fixture.WaitAsync(id);
        }
    }

    [Theory]
    // Monday 01:00–06:00 in London, which is UTC in winter and an hour ahead in summer.
    [InlineData("2026-11-09T03:00:00Z", true)]
    [InlineData("2026-11-09T06:00:00Z", false)]
    [InlineData("2026-11-10T03:00:00Z", false)]
    [InlineData("2026-07-06T00:30:00Z", true)]
    [InlineData("2026-07-06T05:30:00Z", false)]
    public void A_schedule_window_is_in_its_own_time_zone(string at, bool open)
    {
        var settings = new ScheduleSettings { TimeZone = "Europe/London" };
        Assert.Equal(open, ScheduleWindows.Current(settings, ScheduleRepeat.Weekly, DateTime.Parse(at).ToUniversalTime()) is not null);
    }

    [Fact]
    public void A_schedule_window_can_run_past_midnight_into_the_next_day()
    {
        // Saturdays, 22:00 until 04:00 the next morning; and every day the same.
        var settings = new ScheduleSettings
        {
            Weekly = new() { Day = DayOfWeek.Saturday, From = new(22, 0), Until = new(4, 0) },
            Daily = new() { From = new(22, 0), Until = new(4, 0) },
        };
        var sundayMorning = new DateTime(2026, 11, 15, 3, 0, 0, DateTimeKind.Utc);
        Assert.Equal((new DateTime(2026, 11, 14, 22, 0, 0), new DateTime(2026, 11, 15, 4, 0, 0)), ScheduleWindows.Current(settings, ScheduleRepeat.Weekly, sundayMorning));
        Assert.Null(ScheduleWindows.Current(settings, ScheduleRepeat.Weekly, new DateTime(2026, 11, 14, 3, 0, 0, DateTimeKind.Utc)));
        Assert.Null(ScheduleWindows.Current(settings, ScheduleRepeat.Weekly, new DateTime(2026, 11, 15, 4, 0, 0, DateTimeKind.Utc)));
        Assert.Equal(new DateTime(2026, 11, 21, 22, 0, 0), ScheduleWindows.Next(settings, ScheduleRepeat.Weekly, sundayMorning));
        Assert.NotNull(ScheduleWindows.Current(settings, ScheduleRepeat.Daily, new DateTime(2026, 11, 11, 23, 0, 0, DateTimeKind.Utc)));
        Assert.Equal(new DateTime(2026, 11, 15, 22, 0, 0), ScheduleWindows.Next(settings, ScheduleRepeat.Daily, sundayMorning));
    }

    [Theory]
    [InlineData(31, "2026-01-31", "2026-02-28", "2026-03-31")]
    [InlineData(30, "2026-01-30", "2026-02-28", "2026-03-30")]
    [InlineData(29, "2028-01-29", "2028-02-29", "2028-03-29")]
    [InlineData(1, "2026-01-01", "2026-02-01", "2026-03-01")]
    public void A_monthly_schedule_past_a_months_end_runs_on_its_last_day(int day, string january, string february, string march)
    {
        var settings = new ScheduleSettings { Monthly = new() { Day = day, From = new(1, 0), Until = new(6, 0) } };
        var at = DateTime.Parse(january).AddDays(-1);
        foreach (var expected in new[] { january, february, march })
        {
            var next = ScheduleWindows.Next(settings, ScheduleRepeat.Monthly, DateTime.SpecifyKind(at, DateTimeKind.Utc))!.Value;
            Assert.Equal(DateTime.Parse(expected).AddHours(1), next);
            at = next.AddHours(6);
        }
    }

    [Fact]
    public void Each_task_is_on_one_schedule_at_most()
    {
        var settings = new ScheduleSettings();
        Assert.Equal(ScheduleRepeat.Daily, settings.WhenRuns(ScheduledTask.Scan));
        Assert.Equal(ScheduleRepeat.Weekly, settings.WhenRuns(ScheduledTask.Upgrades));
        Assert.Null((settings with { Weekly = settings.Weekly with { Tasks = [] } }).WhenRuns(ScheduledTask.Upgrades));
        Assert.Equal(new DateTime(2026, 11, 11, 1, 0, 0), ScheduleWindows.For(settings, ScheduledTask.Scan, new DateTime(2026, 11, 11, 3, 0, 0, DateTimeKind.Utc))?.Start);
        Assert.Null(ScheduleWindows.For(settings, ScheduledTask.Upgrades, new DateTime(2026, 11, 11, 3, 0, 0, DateTimeKind.Utc)));
    }

    [Theory]
    // Every day goes on the daily schedule; fewer, on the weekly one on the first; none, or off, on none.
    [InlineData(new[] { 0, 1, 2, 3, 4, 5, 6 }, true, ScheduleRepeat.Daily, DayOfWeek.Monday)]
    [InlineData(new[] { 5, 3 }, true, ScheduleRepeat.Weekly, DayOfWeek.Wednesday)]
    [InlineData(new[] { 6, 0 }, true, ScheduleRepeat.Weekly, DayOfWeek.Saturday)]
    [InlineData(new[] { 1 }, false, null, DayOfWeek.Monday)]
    [InlineData(new int[0], true, null, DayOfWeek.Monday)]
    public void An_upgrade_schedule_from_before_becomes_scheduled_tasks(int[] days, bool scheduled, ScheduleRepeat? repeat, DayOfWeek weekly)
    {
        var upgrades = new UpgradeSettings
        {
            Scheduled = scheduled, Days = days.Select(d => (DayOfWeek)d).ToList(), From = new(22, 0), Until = new(4, 0), TimeZone = "Europe/London",
        };
        var schedule = SettingsService.FromUpgrades(upgrades);
        Assert.Equal(repeat, schedule.WhenRuns(ScheduledTask.Upgrades));
        Assert.Equal(weekly, schedule.Weekly.Day);
        Assert.Equal("Europe/London", schedule.TimeZone);
        Assert.All(Enum.GetValues<ScheduleRepeat>(), r => Assert.Equal((new TimeOnly(22, 0), new TimeOnly(4, 0)), (schedule.Of(r).From, schedule.Of(r).Until)));
        // Nothing else goes on a schedule it wasn't on.
        Assert.Equal(repeat is null ? 0 : 1, Enum.GetValues<ScheduleRepeat>().Sum(r => schedule.Of(r).Tasks.Count));
    }

    [Theory]
    [InlineData("0.64.2 (4d1e8c42)", "0.64.2", false)]
    [InlineData("0.55.0", "0.55.0", false)]
    [InlineData("v0.54.5", "0.54.5", true)]
    [InlineData("0.53", "0.53.0", true)]
    public void Navidrome_older_than_0_55_loses_what_an_upgraded_song_had(string reported, string version, bool loses)
    {
        var parsed = Upgrades.NavidromeVersion(reported);
        Assert.Equal(version, parsed?.ToString(3));
        Assert.Equal(loses, parsed < Upgrades.KeepingNavidrome);
    }

    /// <summary>A track of this album you have no copy of, on any of its editions.</summary>
    private async Task<Guid> MissingTrackAsync(string artist, string title)
    {
        var album = await fixture.AlbumAsync(artist, title);
        foreach (var edition in (await Api.GetAlbumAsync(album.Id))!.Editions)
            if ((await Api.GetAlbumAsync(album.Id, edition.Id))!.Tracks.FirstOrDefault(t => t.Status == TrackStatus.Missing) is { } missing)
                return missing.TrackId;
        throw new InvalidOperationException($"Every track of {title} is owned.");
    }

    private void Dump(RequestInfo request, string indent = "")
    {
        output.WriteLine($"{indent}{request.Title}: {request.State} ({request.Detail})");
        foreach (var job in request.Jobs ?? [])
            output.WriteLine($"{indent}  job {job.Attempt} {job.Plugin}: {job.State} {job.Verification} {job.VerificationDetail}\n{indent}    {job.Log.Replace("\n", $"\n{indent}    ")}");
        foreach (var child in request.Children ?? [])
            output.WriteLine($"{indent}  - {child.Title}: {child.State} ({child.Detail})");
    }
}
