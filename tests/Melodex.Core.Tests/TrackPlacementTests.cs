using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using System.Web;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Melodex.Client;
using Melodex.Contracts.Catalogue;
using Melodex.Core.Data;
using Melodex.Core.Listening;
using Melodex.Core.Plugins;
using Melodex.Core.Requests;
using Melodex.Core.Tests.Support;
using Melodex.Core.Wishlists;

namespace Melodex.Core.Tests;

/// <summary>
/// A song found by searching is saved with its album but not the album's editions (#301): fetching or listening to it
/// loads the albums it's on first, the artist's own before a compilation, rather than failing at once. A song known only
/// on a compilation has the artist's own albums looked for first, too (#345). Saved for anything, such as a wishlist,
/// it's placed on the album search found it on, even where the catalogue can't say which albums the recording is on (#436).
/// A compilation you own other songs of doesn't win over the artist's own album (#449).
/// </summary>
public sealed class TrackPlacementTests : IDisposable
{
    private const string Wannadies = "6f7a1d4e-1b1a-4c55-9a6e-0a0a0a0a0a01";
    private const string VariousArtists = "89ad4ac3-39f7-470e-963a-56509c546377";
    private const string YouAndMeSong = "6f7a1d4e-1b1a-4c55-9a6e-0a0a0a0a0b01";
    private const string Lonely = "6f7a1d4e-1b1a-4c55-9a6e-0a0a0a0a0b02";
    private const string BeAGirl = "6f7a1d4e-1b1a-4c55-9a6e-0a0a0a0a0c01";
    private const string NinetiesHits = "6f7a1d4e-1b1a-4c55-9a6e-0a0a0a0a0c02";
    // A song the catalogue can't say the albums of, on an album whose releases list it.
    private const string Unlisted = "6f7a1d4e-1b1a-4c55-9a6e-0a0a0a0a0b03";
    private const string Bagsy = "6f7a1d4e-1b1a-4c55-9a6e-0a0a0a0a0c03";

    private readonly string _dataPath = Path.Combine(Path.GetTempPath(), "melodex-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeMusicBrainz _musicBrainz = new();
    private readonly WebApplicationFactory<Program> _factory;

    public TrackPlacementTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("Melodex:DataPath", _dataPath).UseSetting("Melodex:ScheduledTasks", "false")
            .ConfigureServices(services => services.Configure<PluginHttpOptions>(http =>
            {
                http.PrimaryHandler = () => _musicBrainz;
                http.RateLimit = false;
            })));
        _factory.CreateSignedInClient();
    }

    public void Dispose()
    {
        _factory.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        TestFolder.Delete(_dataPath);
    }

    [Fact]
    public async Task A_search_results_song_is_placed_on_the_artists_own_album_once_its_editions_are_loaded()
    {
        var (song, album) = await SeedAsync(YouAndMeSong);

        using var scope = _factory.Services.CreateScope();
        var planner = scope.ServiceProvider.GetRequiredService<RequestPlanner>();
        Assert.Null(await planner.ChooseEditionForTrackAsync(song, default));

        var edition = await planner.PlaceTrackAsync(song, default);

        var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
        Assert.Equal(album, (await db.Editions.FindAsync(edition))!.AlbumId);
        Assert.NotNull((await db.Albums.FindAsync(album))!.EditionsRefreshedAt);
        // The band's own album was enough: the compilation it's also on was never loaded.
        Assert.DoesNotContain(_musicBrainz.Asked, r => r.Contains(NinetiesHits));
    }

    [Fact]
    public async Task Listen_now_loads_the_songs_albums_before_choosing_what_to_fetch_it_as()
    {
        var (song, album) = await SeedAsync(YouAndMeSong);

        using var scope = _factory.Services.CreateScope();
        var items = await scope.ServiceProvider.GetRequiredService<ListenNowService>().StartAsync(new StartListen(RequestKind.Track, song), "admin", default);

        var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
        var item = Assert.Single(items!);
        Assert.Equal(album, (await db.Editions.FindAsync(item.EditionId))!.AlbumId);
    }

    [Fact]
    public async Task A_song_on_no_album_still_fails_after_asking_the_catalogue_once()
    {
        var (song, _) = await SeedAsync(Lonely);

        using var scope = _factory.Services.CreateScope();
        Assert.Null(await scope.ServiceProvider.GetRequiredService<RequestPlanner>().PlaceTrackAsync(song, default));
        var refused = await Assert.ThrowsAsync<ListenNowException>(() =>
            scope.ServiceProvider.GetRequiredService<ListenNowService>().StartAsync(new StartListen(RequestKind.Track, song), "admin", default));
        Assert.Contains("isn't on any edition", refused.Message);
        Assert.Equal(2, _musicBrainz.Asked.Count(r => r.Contains($"/recording/{Lonely}")));
        Assert.DoesNotContain(_musicBrainz.Asked, r => r.Contains("release-group="));
    }

    [Fact]
    public async Task A_song_known_only_on_a_compilation_is_placed_on_the_artists_own_album()
    {
        var (song, album) = await SeedAsync(YouAndMeSong);
        var soundtrack = await SeedSoundtrackAsync(song);

        using var scope = _factory.Services.CreateScope();
        var planner = scope.ServiceProvider.GetRequiredService<RequestPlanner>();
        Assert.Equal(soundtrack, await planner.ChooseEditionForTrackAsync(song, default));

        var edition = await planner.PlaceTrackAsync(song, default);

        var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
        Assert.Equal(album, (await db.Editions.FindAsync(edition))!.AlbumId);
        // Once both are known, the band's own album wins over the earlier soundtrack without asking again.
        Assert.Equal(edition, await planner.ChooseEditionForTrackAsync(song, default));
        Assert.DoesNotContain(_musicBrainz.Asked, r => r.Contains(NinetiesHits));
    }

    [Fact]
    public async Task A_compilation_you_own_part_of_doesnt_keep_a_song_from_the_artists_own_album()
    {
        var (song, album) = await SeedAsync(YouAndMeSong);
        var soundtrack = await SeedSoundtrackAsync(song);
        using (var seed = _factory.Services.CreateScope())
        {
            // Another of the soundtrack's songs is in the library.
            var db = seed.ServiceProvider.GetRequiredService<MelodexDbContext>();
            var other = new Track { ArtistId = (await db.Tracks.FindAsync(song))!.ArtistId, Title = "Theme", ArtistCredit = "Someone" };
            db.Tracks.Add(other);
            db.LibraryFiles.Add(new LibraryFile { Path = "Various Artists/Film Songs/02 Theme.flac", TrackId = other.Id, EditionId = soundtrack });
            await db.SaveChangesAsync();
        }

        using var scope = _factory.Services.CreateScope();
        var planner = scope.ServiceProvider.GetRequiredService<RequestPlanner>();
        var edition = await planner.PlaceTrackAsync(song, default);

        // The band's own albums were looked for, though the soundtrack is partly yours, and the song goes on theirs.
        var db2 = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
        Assert.Equal(album, (await db2.Editions.FindAsync(edition))!.AlbumId);
        Assert.Equal(edition, await planner.ChooseEditionForTrackAsync(song, default));
    }

    [Fact]
    public async Task A_saved_song_moves_to_another_release_it_is_on_and_stays_the_same_song()
    {
        var (song, album) = await SeedAsync(YouAndMeSong);
        var soundtrack = await SeedSoundtrackAsync(song);
        Guid fileId, own;
        using (var seed = _factory.Services.CreateScope())
        {
            var db = seed.ServiceProvider.GetRequiredService<MelodexDbContext>();
            own = (await seed.ServiceProvider.GetRequiredService<RequestPlanner>().PlaceTrackAsync(song, default))!.Value;
            var file = new LibraryFile { Path = "Various Artists/Film Songs/01 You and Me Song.flac", TrackId = song, EditionId = soundtrack };
            db.LibraryFiles.Add(file);
            await db.SaveChangesAsync();
            fileId = file.Id;
        }

        var client = _factory.CreateSignedInClient();
        var before = (await new MelodexClient(client).GetTrackAsync(song))!;
        Assert.Contains(before.Appearances, a => a.AlbumId == album && a.Own && a.AlbumArtist == "The Wannadies");
        Assert.Contains(before.Appearances, a => a.EditionId == soundtrack && !a.Own);

        await new MelodexClient(client).MatchFileAsync(fileId, new MatchFile(song, own));

        using var scope = _factory.Services.CreateScope();
        var moved = await scope.ServiceProvider.GetRequiredService<MelodexDbContext>().LibraryFiles.FindAsync(fileId);
        Assert.Equal((song, own), (moved!.TrackId!.Value, moved.EditionId!.Value));
    }

    [Fact]
    public async Task A_song_only_on_a_compilation_stays_on_it()
    {
        var (song, _) = await SeedAsync(Lonely);
        var soundtrack = await SeedSoundtrackAsync(song);

        using var scope = _factory.Services.CreateScope();
        Assert.Equal(soundtrack, await scope.ServiceProvider.GetRequiredService<RequestPlanner>().PlaceTrackAsync(song, default));
    }

    [Fact]
    public async Task Cancelling_stops_loading_the_songs_albums()
    {
        var (song, _) = await SeedAsync(YouAndMeSong);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        using var scope = _factory.Services.CreateScope();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            scope.ServiceProvider.GetRequiredService<RequestPlanner>().PlaceTrackAsync(song, cancelled.Token));
    }

    [Fact]
    public async Task A_song_put_on_a_wishlist_is_placed_on_the_album_search_found_it_on()
    {
        var (song, album) = await SeedFoundAsync();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
        var user = await db.Users.Select(u => u.Id).FirstAsync();
        var wishlists = scope.ServiceProvider.GetRequiredService<WishlistService>();
        Assert.Null(await wishlists.AddAsync(user, new AddToWishlist(RequestKind.Track, song), default));

        var item = Assert.Single((await wishlists.GetAsync(user, default)).Items);
        Assert.Equal(album, item.AlbumId);
        Assert.Equal("Bagsy Me", item.AlbumTitle);
        Assert.NotNull(item.CoverUrl);
        // Its album's releases did it, though the catalogue knew no albums for the recording itself.
        Assert.Contains(_musicBrainz.Asked, r => r.Contains($"release-group={Bagsy}"));
    }

    [Fact]
    public async Task A_song_on_a_wishlist_before_it_was_placed_is_placed_once_when_the_wishlist_is_shown()
    {
        var (song, album) = await SeedFoundAsync();
        using (var seed = _factory.Services.CreateScope())
        {
            var db = seed.ServiceProvider.GetRequiredService<MelodexDbContext>();
            var user = await db.Users.Select(u => u.Id).FirstAsync();
            db.WishlistEntries.Add(new WishlistEntry { UserId = user, Kind = RequestKind.Track, TargetId = song });
            await db.SaveChangesAsync();
        }

        using var scope = _factory.Services.CreateScope();
        var userId = await scope.ServiceProvider.GetRequiredService<MelodexDbContext>().Users.Select(u => u.Id).FirstAsync();
        var wishlists = scope.ServiceProvider.GetRequiredService<WishlistService>();
        Assert.Equal(album, Assert.Single((await wishlists.GetAsync(userId, default)).Items).AlbumId);
        var asked = _musicBrainz.Asked.Count;
        Assert.Equal(album, Assert.Single((await wishlists.GetAsync(userId, default)).Items).AlbumId);
        Assert.Equal(asked, _musicBrainz.Asked.Count);
    }

    [Fact]
    public async Task A_song_on_no_album_is_looked_for_once_a_day_when_shown()
    {
        var (song, _) = await SeedAsync(Lonely);

        using var scope = _factory.Services.CreateScope();
        var catalogue = scope.ServiceProvider.GetRequiredService<Melodex.Core.Catalogue.CatalogueService>();
        Assert.False(await catalogue.PlaceOnAlbumAsync(song, default));
        Assert.False(await catalogue.PlaceOnAlbumAsync(song, default));
        Assert.Equal(1, _musicBrainz.Asked.Count(r => r.Contains($"/recording/{Lonely}")));
        // Fetching or listening asks again.
        Assert.False(await catalogue.PlaceOnAlbumAsync(song, default, again: true));
        Assert.Equal(2, _musicBrainz.Asked.Count(r => r.Contains($"/recording/{Lonely}")));
    }

    /// <summary>
    /// A song as a search saves it from a catalogue that can't say which albums the recording is on: with the album the
    /// search found it on, whose editions aren't loaded.
    /// </summary>
    private async Task<(Guid Song, Guid Album)> SeedFoundAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
        var artist = new Artist { Name = "The Wannadies" };
        var album = new Album { Artist = artist, Title = "Bagsy Me", ArtistCredit = "The Wannadies", Type = AlbumType.Album };
        var song = new Track { Artist = artist, Title = "Hit", ArtistCredit = "The Wannadies", FoundOnAlbumId = album.Id };
        db.AddRange(artist, song, album);
        db.Crosswalk.AddRange(
            new ProviderIdMapping { EntityKind = EntityKind.Artist, EntityId = artist.Id, Provider = Providers.MusicBrainz, Value = Wannadies },
            new ProviderIdMapping { EntityKind = EntityKind.Track, EntityId = song.Id, Provider = Providers.MusicBrainz, Value = Unlisted },
            new ProviderIdMapping { EntityKind = EntityKind.Album, EntityId = album.Id, Provider = Providers.MusicBrainz, Value = Bagsy });
        await db.SaveChangesAsync();
        return (song.Id, album.Id);
    }

    /// <summary>
    /// The Wannadies, with a song and its album as a search saves them: the album without its editions, so the song is on
    /// none.
    /// </summary>
    private async Task<(Guid Song, Guid Album)> SeedAsync(string recording)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
        var artist = new Artist { Name = "The Wannadies" };
        var song = new Track { Artist = artist, Title = recording == Lonely ? "Lonely" : "You & Me Song", ArtistCredit = "The Wannadies" };
        var album = new Album { Artist = artist, Title = "Be a Girl", ArtistCredit = "The Wannadies", Type = AlbumType.Album };
        db.AddRange(artist, song, album);
        db.Crosswalk.AddRange(
            new ProviderIdMapping { EntityKind = EntityKind.Artist, EntityId = artist.Id, Provider = Providers.MusicBrainz, Value = Wannadies },
            new ProviderIdMapping { EntityKind = EntityKind.Track, EntityId = song.Id, Provider = Providers.MusicBrainz, Value = recording },
            new ProviderIdMapping { EntityKind = EntityKind.Album, EntityId = album.Id, Provider = Providers.MusicBrainz, Value = BeAGirl });
        await db.SaveChangesAsync();
        return (song.Id, album.Id);
    }

    /// <summary>
    /// A Various Artists soundtrack with the song on it, already in the catalogue, as a search or another song brings it
    /// in: released before the band's own album, and with no "Compilation" type to give it away.
    /// </summary>
    private async Task<Guid> SeedSoundtrackAsync(Guid song)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
        var various = new Artist { Name = "Various Artists" };
        var album = new Album { Artist = various, Title = "Film Songs", ArtistCredit = "Various Artists", Type = AlbumType.Album };
        var edition = new Edition { Album = album, Title = "Film Songs", Status = "Official", ReleaseDate = "1990-01-01", TrackCount = 1 };
        edition.Tracks.Add(new EditionTrack { TrackId = song, Disc = 1, Position = 1, Number = "1", Title = "You & Me Song" });
        db.AddRange(various, album, edition);
        await db.SaveChangesAsync();
        return edition.Id;
    }

    /// <summary>
    /// Stands in for MusicBrainz: You &amp; Me Song is on a 90s compilation and on Be a Girl, listed in that order, and
    /// Lonely is on nothing.
    /// </summary>
    private sealed class FakeMusicBrainz : HttpMessageHandler
    {
        public ConcurrentQueue<string> Asked { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var url = request.RequestUri!;
            Asked.Enqueue(url.PathAndQuery);
            var query = HttpUtility.ParseQueryString(url.Query);
            object? answer = url.AbsolutePath switch
            {
                $"/ws/2/recording/{YouAndMeSong}" => new
                {
                    id = YouAndMeSong, title = "You & Me Song", artist_credit = Credit(Wannadies, "The Wannadies"),
                    releases = new[] { Release(NinetiesHits, "90s Hits", VariousArtists, "Various Artists", true, null), Release(BeAGirl, "Be a Girl", Wannadies, "The Wannadies", false, null) },
                },
                $"/ws/2/recording/{Lonely}" => new { id = Lonely, title = "Lonely", artist_credit = Credit(Wannadies, "The Wannadies"), releases = Array.Empty<object>() },
                "/ws/2/release/" when query["release-group"] == BeAGirl => Browse(Release(BeAGirl, "Be a Girl", Wannadies, "The Wannadies", false, YouAndMeSong)),
                "/ws/2/release/" when query["release-group"] == Bagsy => Browse(Release(Bagsy, "Bagsy Me", Wannadies, "The Wannadies", false, Unlisted)),
                "/ws/2/release/" when query["release-group"] == NinetiesHits => Browse(Release(NinetiesHits, "90s Hits", VariousArtists, "Various Artists", true, YouAndMeSong)),
                _ => null,
            };
            return Task.FromResult(answer is null
                ? new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"error": "Not Found"}""") }
                : new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(JsonSerializer.Serialize(answer, Json).Replace("artist_credit", "artist-credit"), System.Text.Encoding.UTF8, "application/json"),
                });
        }

        private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.KebabCaseLower };

        private static object Browse(object release) => new Dictionary<string, object> { ["release-count"] = 1, ["release-offset"] = 0, ["releases"] = new[] { release } };

        private static object[] Credit(string id, string name) => [new { name, joinphrase = "", artist = new { id, name, sort_name = name } }];

        private static Dictionary<string, object?> Release(string group, string title, string artistId, string artist, bool compilation, string? track) => new()
        {
            ["id"] = Guid.NewGuid().ToString(),
            ["title"] = title,
            ["status"] = "Official",
            ["date"] = "1996-01-01",
            ["artist-credit"] = Credit(artistId, artist),
            ["release-group"] = new Dictionary<string, object?>
            {
                ["id"] = group, ["title"] = title, ["primary-type"] = "Album", ["first-release-date"] = "1996-01-01",
                ["secondary-types"] = compilation ? new[] { "Compilation" } : Array.Empty<string>(),
                ["artist-credit"] = Credit(artistId, artist),
            },
            ["media"] = track is null
                ? Array.Empty<object>()
                : new object[]
                {
                    new Dictionary<string, object?>
                    {
                        ["position"] = 1, ["format"] = "CD", ["track-count"] = 1, ["track-offset"] = 0,
                        ["tracks"] = new object[]
                        {
                            new Dictionary<string, object?>
                            {
                                ["id"] = Guid.NewGuid().ToString(), ["position"] = 1, ["number"] = "1", ["title"] = "You & Me Song", ["length"] = 200000,
                                ["recording"] = new Dictionary<string, object?> { ["id"] = track, ["title"] = "You & Me Song", ["length"] = 200000, ["isrcs"] = Array.Empty<string>(), ["artist-credit"] = Credit(Wannadies, "The Wannadies") },
                                ["artist-credit"] = Credit(Wannadies, "The Wannadies"),
                            },
                        },
                    },
                },
        };
    }
}

/// <summary>A song found by searching MusicBrainz shows the album it's best known from (#345).</summary>
public sealed class BestKnownAlbumTests
{
    private const string AmericanAuthors = "1f6b5c0a-6a35-4e0b-9a63-6a1d0a0a0a01";
    private const string VariousArtists = "89ad4ac3-39f7-470e-963a-56509c546377";
    private const string OwnSingle = "1f6b5c0a-6a35-4e0b-9a63-6a1d0a0a0b01";

    [Fact]
    public async Task The_artists_own_single_beats_a_various_artists_album()
    {
        using var http = new HttpClient(new SearchStandIn());
        http.DefaultRequestHeaders.UserAgent.ParseAdd("MelodexTests/1.0");
        var index = new Melodex.Plugins.MusicBrainz.MusicBrainzIndex(new Melodex.Contracts.Plugins.PluginContext
        {
            Settings = JsonDocument.Parse("{}").RootElement,
            HttpClient = http,
            LoggerFactory = Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance,
            DataDirectory = Path.GetTempPath(),
        });

        var found = await index.SearchAsync(new Melodex.Contracts.Plugins.Index.IndexSearchQuery("Best Day of My Life", new HashSet<Melodex.Contracts.Plugins.Index.SearchKind> { Melodex.Contracts.Plugins.Index.SearchKind.Track }), default);

        var album = Assert.Single(found.Tracks).Album;
        Assert.Equal(OwnSingle, album?.Id.Value);
        Assert.Equal("American Authors", album?.ArtistCredit);
    }

    /// <summary>
    /// MusicBrainz's search, finding the song on an earlier Various Artists album with no "Compilation" type, and on the
    /// band's own single. Search leaves out a release's artist when it's the recording's.
    /// </summary>
    private sealed class SearchStandIn : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            const string band = $$$"""[{"name": "American Authors", "joinphrase": "", "artist": {"id": "{{{AmericanAuthors}}}", "name": "American Authors", "sort-name": "American Authors"}}]""";
            const string various = $$$"""[{"name": "Various Artists", "joinphrase": "", "artist": {"id": "{{{VariousArtists}}}", "name": "Various Artists", "sort-name": "Various Artists"}}]""";
            var body = request.RequestUri!.AbsolutePath == "/ws/2/recording/" || request.RequestUri.AbsolutePath == "/ws/2/recording"
                ? $$$"""
                    {"created": "2026-12-16T00:00:00.000Z", "count": 1, "offset": 0, "recordings": [{
                      "id": "1f6b5c0a-6a35-4e0b-9a63-6a1d0a0a0c01", "score": 100, "title": "Best Day of My Life", "length": 194000,
                      "artist-credit": {{{band}}},
                      "releases": [
                        {"id": "1f6b5c0a-6a35-4e0b-9a63-6a1d0a0a0d01", "title": "Summer Hits", "status": "Official", "date": "2013-01-01",
                         "artist-credit": {{{various}}},
                         "release-group": {"id": "1f6b5c0a-6a35-4e0b-9a63-6a1d0a0a0b02", "title": "Summer Hits", "primary-type": "Album", "secondary-types": []}},
                        {"id": "1f6b5c0a-6a35-4e0b-9a63-6a1d0a0a0d02", "title": "Best Day of My Life", "status": "Official", "date": "2013-03-19",
                         "release-group": {"id": "{{{OwnSingle}}}", "title": "Best Day of My Life", "primary-type": "Single"}}
                      ]}]}
                    """
                : null;
            return Task.FromResult(body is null
                ? new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"error": "Not Found"}""") }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") });
        }
    }
}
