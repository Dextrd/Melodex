using System.Net;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Melodex.Client;
using Melodex.Contracts.Catalogue;
using Melodex.Core.Data;
using Melodex.Core.Library;
using Melodex.Core.Plugins;
using Melodex.Core.Requests;
using Melodex.Core.Tests.Support;

namespace Melodex.Core.Tests;

/// <summary>
/// A song you have that's on no album in the catalogue, such as a compilation track matched by its recording, can't be
/// upgraded or replaced: a better copy has nowhere to go. Upgrades leave it out rather than fail every week (#289). Before
/// a song is called that, the albums it's on are loaded, so one on a compilation nobody's opened can be replaced (#327).
/// </summary>
public sealed class UnplacedUpgradeTests : IDisposable
{
    private readonly string _dataPath = Path.Combine(Path.GetTempPath(), "melodex-tests", Guid.NewGuid().ToString("N"));
    private readonly WebApplicationFactory<Program> _factory;
    private readonly MelodexClient _api;

    private const string FrogSummer = "5a0c2f1e-3b4d-4e5f-8a9b-0c1d2e3f4a01";
    private const string FleetingMoments = "5a0c2f1e-3b4d-4e5f-8a9b-0c1d2e3f4a02";
    private const string VariousArtists = "89ad4ac3-39f7-470e-963a-56509c546377";

    public UnplacedUpgradeTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("Melodex:DataPath", _dataPath).UseSetting("Melodex:ScheduledTasks", "false")
            .ConfigureServices(services => services.Configure<PluginHttpOptions>(http =>
            {
                http.PrimaryHandler = () => new FakeMusicBrainz();
                http.RateLimit = false;
            })));
        _api = new MelodexClient(_factory.CreateSignedInClient());
    }

    public void Dispose()
    {
        _factory.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        TestFolder.Delete(_dataPath);
    }

    [Fact]
    public async Task A_song_on_no_album_is_left_out_of_upgrades_and_replacing_it_says_why()
    {
        var s = await SeedAsync();

        // Both seem lossy, so both are below the cutoff; only the one on an album is looked for.
        Assert.Equal(new UpgradeSearch(1, 0, 1), await _api.SearchUpgradesAsync(new FormatScope(FormatScopeKind.Track, s.Unplaced)));
        Assert.Equal(new UpgradeSearch(1, 1, 0), await _api.SearchUpgradesAsync(new FormatScope(FormatScopeKind.Track, s.Placed)));

        var refused = await Assert.ThrowsAsync<MelodexApiException>(() => _api.ReplaceFileAsync(s.UnplacedFile));
        Assert.Equal(System.Net.HttpStatusCode.Conflict, refused.Status);
        Assert.Contains("nowhere to go", refused.Message);

        // Review → Seems lossy says which can't be replaced.
        var suspects = (await _api.GetSpectrumStatusAsync()).Suspects;
        Assert.True(suspects.Single(f => f.Id == s.UnplacedFile).Unplaced);
        Assert.False(suspects.Single(f => f.Id == s.PlacedFile).Unplaced);
    }

    [Fact]
    public async Task An_upgrade_asked_for_before_fails_saying_why()
    {
        var s = await SeedAsync();
        using var scope = _factory.Services.CreateScope();
        var request = new Request
        {
            TargetKind = EntityKind.Track, TargetId = s.Unplaced, UpgradesFileId = s.UnplacedFile, Title = "frog summer · leon",
            Requester = Upgrades.ScheduledRequester, Mode = RequestMode.Permanent,
        };

        var plan = await scope.ServiceProvider.GetRequiredService<RequestPlanner>().PlanAsync(request, false, default);

        Assert.Equal(Upgrades.NowhereToGo, plan.Failed);
    }

    [Fact]
    public async Task A_song_on_a_compilation_not_loaded_yet_has_it_loaded_and_can_be_replaced()
    {
        var s = await SeedAsync();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
            db.Crosswalk.Add(new ProviderIdMapping { EntityKind = EntityKind.Track, EntityId = s.Unplaced, Provider = Providers.MusicBrainz, Value = FrogSummer });
            await db.SaveChangesAsync();
        }
        Assert.True((await _api.GetSpectrumStatusAsync()).Suspects.Single(f => f.Id == s.UnplacedFile).Unplaced);

        var request = await _api.ReplaceFileAsync(s.UnplacedFile);

        Assert.Equal(s.Unplaced, request.TargetId);
        Assert.False((await _api.GetSpectrumStatusAsync()).Suspects.Single(f => f.Id == s.UnplacedFile).Unplaced);
        using var check = _factory.Services.CreateScope();
        var album = check.ServiceProvider.GetRequiredService<MelodexDbContext>().EditionTracks
            .Where(et => et.TrackId == s.Unplaced).Select(et => et.Edition.Album.Title).Single();
        Assert.Equal("~ fleeting moments ~", album);
    }

    [Fact]
    public async Task Looking_for_an_upgrade_of_a_song_loads_the_compilation_its_on()
    {
        var s = await SeedAsync();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
            db.Crosswalk.Add(new ProviderIdMapping { EntityKind = EntityKind.Track, EntityId = s.Unplaced, Provider = Providers.MusicBrainz, Value = FrogSummer });
            await db.SaveChangesAsync();
        }

        Assert.Equal(new UpgradeSearch(1, 1, 0), await _api.SearchUpgradesAsync(new FormatScope(FormatScopeKind.Track, s.Unplaced)));
    }

    private sealed record Seeded(Guid Unplaced, Guid UnplacedFile, Guid Placed, Guid PlacedFile);

    /// <summary>
    /// Two FLACs that seem lossy: leon's frog summer, from a compilation the catalogue doesn't have, so on no album; and a
    /// song of theirs on an album.
    /// </summary>
    private async Task<Seeded> SeedAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
        var leon = new Artist { Name = "leon" };
        var frog = new Track { Artist = leon, Title = "frog summer", ArtistCredit = "leon" };
        var placed = new Track { Artist = leon, Title = "Placed", ArtistCredit = "leon" };
        var album = new Album { Artist = leon, Title = "An Album", ArtistCredit = "leon", Type = AlbumType.Album };
        var edition = new Edition { Album = album, Title = "An Album", TrackCount = 1 };
        db.AddRange(leon, frog, placed, album, edition);
        db.EditionTracks.Add(new EditionTrack { Edition = edition, Track = placed, Number = "1", Position = 1, Title = "Placed" });
        LibraryFile Seeming(string path, Track track, Edition? on) => new()
        {
            Path = path, TrackId = track.Id, EditionId = on?.Id, Codec = "flac", BitDepth = 16, SampleRate = 44100, BitrateKbps = 900,
            CutoffHz = 16000, SpectrumCheckedAt = DateTime.UtcNow,
        };
        var unplacedFile = Seeming("Various Artists/~ fleeting moments ~/05 frog summer.flac", frog, null);
        var placedFile = Seeming("leon/An Album/01 Placed.flac", placed, edition);
        db.LibraryFiles.AddRange(unplacedFile, placedFile);
        await db.SaveChangesAsync();
        return new Seeded(frog.Id, unplacedFile.Id, placed.Id, placedFile.Id);
    }

    /// <summary>
    /// Stands in for MusicBrainz: frog summer is on ~ fleeting moments ~, a Various Artists compilation, and nothing else.
    /// </summary>
    private sealed class FakeMusicBrainz : HttpMessageHandler
    {
        private const string Various = $$$"""[{"name": "Various Artists", "joinphrase": "", "artist": {"id": "{{{VariousArtists}}}", "name": "Various Artists", "sort-name": "Various Artists"}}]""";
        private const string Leon = """[{"name": "leon", "joinphrase": "", "artist": {"id": "5a0c2f1e-3b4d-4e5f-8a9b-0c1d2e3f4a03", "name": "leon", "sort-name": "leon"}}]""";
        private const string Group = $$$"""{"id": "{{{FleetingMoments}}}", "title": "~ fleeting moments ~", "primary-type": "Album", "secondary-types": ["Compilation"], "first-release-date": "2020-01-01", "artist-credit": {{{Various}}}}""";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!;
            var body = url.AbsolutePath switch
            {
                $"/ws/2/recording/{FrogSummer}" => $$$"""
                    {"id": "{{{FrogSummer}}}", "title": "frog summer", "artist-credit": {{{Leon}}},
                     "releases": [{"id": "5a0c2f1e-3b4d-4e5f-8a9b-0c1d2e3f4a04", "title": "~ fleeting moments ~", "status": "Official", "date": "2020-01-01",
                                   "artist-credit": {{{Various}}}, "release-group": {{{Group}}}}]}
                    """,
                "/ws/2/release/" or "/ws/2/release" when url.Query.Contains($"release-group={FleetingMoments}") => $$$"""
                    {"release-count": 1, "release-offset": 0, "releases": [{
                      "id": "5a0c2f1e-3b4d-4e5f-8a9b-0c1d2e3f4a04", "title": "~ fleeting moments ~", "status": "Official", "date": "2020-01-01",
                      "artist-credit": {{{Various}}}, "release-group": {{{Group}}},
                      "media": [{"position": 1, "format": "Digital Media", "track-count": 1, "track-offset": 0, "tracks": [{
                        "id": "5a0c2f1e-3b4d-4e5f-8a9b-0c1d2e3f4a05", "position": 5, "number": "5", "title": "frog summer", "length": 180000,
                        "artist-credit": {{{Leon}}},
                        "recording": {"id": "{{{FrogSummer}}}", "title": "frog summer", "length": 180000, "isrcs": [], "artist-credit": {{{Leon}}}}}]}]}]}
                    """,
                _ => null,
            };
            return Task.FromResult(body is null
                ? new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"error": "Not Found"}""") }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
