using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Melodex.Client;
using Melodex.Contracts.Catalogue;
using Melodex.Core.Data;
using Melodex.Core.Library;
using Melodex.Core.Requests;
using Melodex.Core.Tests.Support;

namespace Melodex.Core.Tests;

/// <summary>
/// A song you have that's on no album in the catalogue, such as a compilation track matched by its recording, can't be
/// upgraded or replaced: a better copy has nowhere to go. Upgrades leave it out rather than fail every week (#289).
/// </summary>
public sealed class UnplacedUpgradeTests : IDisposable
{
    private readonly string _dataPath = Path.Combine(Path.GetTempPath(), "melodex-tests", Guid.NewGuid().ToString("N"));
    private readonly WebApplicationFactory<Program> _factory;
    private readonly MelodexClient _api;

    public UnplacedUpgradeTests()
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
}
