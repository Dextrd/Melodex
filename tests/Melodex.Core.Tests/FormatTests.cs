using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Melodex.Client;
using Melodex.Core.Data;
using Melodex.Core.Library;
using Melodex.Core.Tests.Support;

namespace Melodex.Core.Tests;

/// <summary>Formatting files from the catalogue, with the fake beets standing in for the writing.</summary>
[Collection(RequestCollection.Name)]
public sealed class FormatTests(RequestFixture fixture)
{
    private MelodexClient Api => fixture.Api;

    private async Task<AlbumDetail> OwnedAlbumAsync(string title)
    {
        var album = (await Api.GetLibraryAlbumsAsync()).First(a => a.Album.Title == title).Album;
        return (await Api.GetAlbumAsync(album.Id))!;
    }

    private async Task<TaskInfo> WaitAsync(TaskInfo task)
    {
        var deadline = DateTime.UtcNow.AddMinutes(1);
        while (task.Active && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
            task = (await Api.GetTaskAsync(task.Id))!;
        }
        return task;
    }

    [TestLibraryFact]
    public async Task The_plan_counts_the_files_and_lists_the_sources()
    {
        var album = await OwnedAlbumAsync("Discovery");
        var plan = await Api.GetFormatPlanAsync(new FormatScope(FormatScopeKind.Album, album.Album.Id));

        Assert.Equal("Discovery", plan.Title);
        Assert.True(plan.Files > 0);
        Assert.Equal(plan.Files, plan.Formattable);
        Assert.Equal([FormatSources.Catalogue, FormatSources.Keep], plan.Tags.Select(s => s.Id));
        Assert.Equal(FormatSources.Keep, plan.Artwork[0].Id);
        Assert.Contains(plan.Artwork, s => s.Id == FormatSources.Remove);
        Assert.True(plan.WorkerReady);

        var library = await Api.GetFormatPlanAsync(new FormatScope(FormatScopeKind.Library));
        Assert.Equal("the whole library", library.Title);
        Assert.True(library.Files > plan.Files);
        Assert.True(library.Formattable < library.Files, "Unmatched files aren't formatted");
    }

    [TestLibraryFact]
    public async Task The_whole_librarys_plan_lists_the_folders_with_no_music_in_them()
    {
        var empty = Path.Combine(fixture.Music, "Old Rips", "Nothing Here");
        Directory.CreateDirectory(empty);
        try
        {
            var library = await Api.GetFormatPlanAsync(new FormatScope(FormatScopeKind.Library));
            Assert.Equal(["Old Rips"], library.MusiclessFolders);
            Assert.False(fixture.Importer.Sweeps.Last().Remove, "It's only looked at until the format runs");

            var album = await OwnedAlbumAsync("Discovery");
            Assert.Null((await Api.GetFormatPlanAsync(new FormatScope(FormatScopeKind.Album, album.Album.Id))).MusiclessFolders);
        }
        finally
        {
            Directory.Delete(Path.Combine(fixture.Music, "Old Rips"), recursive: true);
        }
    }

    [TestLibraryFact]
    public async Task An_album_is_tagged_from_the_catalogue_and_moved_without_being_matched_again()
    {
        var album = await OwnedAlbumAsync("Random Access Memories");
        var options = new FormatOptions { Numbers = FormatSources.Keep, Move = true };
        var task = await WaitAsync(await Api.StartFormatAsync(new StartFormat(new FormatScope(FormatScopeKind.Album, album.Album.Id), options)));
        Assert.Equal(TaskState.Succeeded, task.State);
        Assert.StartsWith("Formatted", task.Progress);

        // Activity can show each file it wrote, and where it went.
        var rows = (await Api.GetTaskRowsAsync(task.Id))!.Rows.Where(r => !r.Key.StartsWith("folder:")).ToList();
        Assert.NotEmpty(rows);
        Assert.All(rows, r => Assert.Equal(TaskRowState.Done, r.State));
        Assert.All(rows, r => Assert.Equal("Tags written", r.Detail));
        Assert.Empty((await Api.GetTaskRowsAsync(task.Id, (await Api.GetTaskRowsAsync(task.Id))!.Latest))!.Rows);
        Assert.Null(await Api.GetTaskRowsAsync(Guid.NewGuid()));

        var sent = fixture.Importer.Formats.Last();
        Assert.Equal("$albumartist/$album%aunique{}/$track $title", sent.PathTemplate);
        var first = sent.Files[0];
        Assert.Equal("Random Access Memories", first.Tags["album"]);
        Assert.Equal("Daft Punk", first.Tags["albumartist"]);
        Assert.True(first.Tags.ContainsKey("mb_trackid"));
        Assert.True(first.Tags.ContainsKey("mb_albumid"));
        Assert.False(first.Tags.ContainsKey("track"), "Numbers were kept as the files have them");
        Assert.Null(first.Artwork);

        // The files are where beets put them, and a scan finds them unchanged rather than new.
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
            var files = await db.LibraryFiles.Where(f => f.Edition!.AlbumId == album.Album.Id).ToListAsync();
            Assert.All(files, f => Assert.StartsWith("Daft Punk/Random Access Memories/", f.Path));
            Assert.All(files, f => Assert.NotNull(f.FormattedAt));
        }
        var scan = await WaitAsync(await Api.ScanLibraryAsync());
        Assert.Contains("0 newly matched", scan.Progress);
        Assert.Equal(album.Album.Status, (await OwnedAlbumAsync("Random Access Memories")).Album.Status);
        Assert.Equal(album.Album.OwnedTracks, (await OwnedAlbumAsync("Random Access Memories")).Album.OwnedTracks);
    }

    [TestLibraryFact]
    public async Task Catalogue_genres_are_written_to_files_without_their_own_or_over_them()
    {
        var album = await OwnedAlbumAsync("Discovery");
        // Kept as they would be from MusicBrainz, after any lookup the scan queued.
        var deadline = DateTime.UtcNow.AddMinutes(1);
        while (DateTime.UtcNow < deadline && (await Api.ListTasksAsync(active: true)).Any(t => t.Kind == GenresTask.TaskKind))
            await Task.Delay(50);
        using (var scope = fixture.Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<MelodexDbContext>().Albums.Where(a => a.Id == album.Album.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(a => a.Genres, "french house\ndisco").SetProperty(a => a.GenresCheckedAt, DateTime.UtcNow));
        var scope2 = new FormatScope(FormatScopeKind.Album, album.Album.Id);
        var options = new FormatOptions { Titles = FormatSources.Keep, Numbers = FormatSources.Keep, Release = FormatSources.Keep, Identifiers = FormatSources.Keep };
        // The files have none of their own, so they're given the album's.
        Assert.Equal(TaskState.Succeeded, (await WaitAsync(await Api.StartFormatAsync(new StartFormat(scope2, options)))).State);
        Assert.All(fixture.Importer.Formats.Last().Files, f => Assert.Equal("French House\nDisco", f.Tags["genres"]));

        // Over a file's own, when asked to; not when they're kept as they are.
        var file = fixture.Importer.Formats.Last().Files[0].Path;
        using (var scope = fixture.Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<MelodexDbContext>().LibraryFiles.Where(f => f.Path == file)
                .ExecuteUpdateAsync(u => u.SetProperty(f => f.Genres, "House"));
        Assert.Equal(TaskState.Succeeded, (await WaitAsync(await Api.StartFormatAsync(new StartFormat(scope2, options)))).State);
        Assert.False(fixture.Importer.Formats.Last().Files.Single(f => f.Path == file).Tags.ContainsKey("genres"));
        Assert.Equal(TaskState.Succeeded, (await WaitAsync(await Api.StartFormatAsync(new StartFormat(scope2, options with { Genres = FormatSources.Replace })))).State);
        Assert.Equal("French House\nDisco", fixture.Importer.Formats.Last().Files.Single(f => f.Path == file).Tags["genres"]);
        Assert.Equal(TaskState.Succeeded, (await WaitAsync(await Api.StartFormatAsync(new StartFormat(scope2, options with { Genres = FormatSources.Keep })))).State);
        Assert.All(fixture.Importer.Formats.Last().Files, f => Assert.False(f.Tags.ContainsKey("genres")));
    }

    [TestLibraryFact]
    public async Task Even_volume_works_out_an_albums_loudness_and_writes_it_into_its_files()
    {
        var album = await OwnedAlbumAsync("Portishead");
        List<LibraryFile> files;
        using (var scope = fixture.Factory.Services.CreateScope())
            files = await scope.ServiceProvider.GetRequiredService<MelodexDbContext>().LibraryFiles
                .Where(f => f.Edition!.AlbumId == album.Album.Id).OrderBy(f => f.Path).ToListAsync();
        // The test library's songs are silent; two are given a tone, the second twice as loud, keeping their tags.
        var (quiet, loud) = (files[0], files[1]);
        await ToneAsync(quiet.Path, 0.1);
        await ToneAsync(loud.Path, 0.2);

        await Assert.ThrowsAsync<MelodexApiException>(() => Api.SavePlaybackSettingsAsync(new SavePlayback(VisualiserBars.OnDemand, LoudnessTarget: -40)));
        var task = await WaitAsync(await Api.StartReplayGainAsync(new StartReplayGain(new FormatScope(FormatScopeKind.Album, album.Album.Id))));
        Assert.Equal(TaskState.Succeeded, task.State);
        Assert.StartsWith("Wrote ReplayGain to 2 files", task.Progress);
        var rows = (await Api.GetTaskRowsAsync(task.Id))!.Rows;
        Assert.Equal(files.Count, rows.Count);
        Assert.Equal(files.Count - 2, rows.Count(r => r.State == TaskRowState.Failed && r.Detail == "It's silent"));

        // To -18 LUFS: the -20 LUFS song up 2 dB, the -14 one down 4, and the album, about -16 together, down 2.
        var sent = fixture.Importer.Formats.Last().Files;
        Assert.Equal([quiet.Path, loud.Path], sent.Select(f => f.Path));
        double Tag(int i, string field) => double.Parse(sent[i].Tags[field], System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(2, Tag(0, "replaygain_track_gain"), 0.5);
        Assert.Equal(-4, Tag(1, "replaygain_track_gain"), 0.5);
        Assert.Equal(-2, Tag(0, "replaygain_album_gain"), 0.5);
        Assert.Equal(Tag(0, "replaygain_album_gain"), Tag(1, "replaygain_album_gain"));
        Assert.Equal(0.2, Tag(0, "replaygain_album_peak"), 0.03);
        Assert.Equal(0.1, Tag(0, "replaygain_track_peak"), 0.02);

        // Read back from the files, and given to the player with each song.
        var play = (await Api.GetPlayInfoAsync(quiet.TrackId!.Value))!;
        Assert.Equal(Tag(0, "replaygain_track_gain"), play.Gain!.TrackGain!.Value, 0.01);
        Assert.Equal(Tag(0, "replaygain_album_gain"), play.Gain.AlbumGain!.Value, 0.01);

        // A song alone, without a gain, gets its own, and leaves its album's as it was. (Its audio isn't changed for this:
        // ffmpeg drops ReplayGain tags as it copies the rest, which would take the album's with it.)
        using (var scope = fixture.Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<MelodexDbContext>().LibraryFiles.Where(f => f.Id == quiet.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(f => f.TrackGain, (double?)null));
        task = await WaitAsync(await Api.StartReplayGainAsync(new StartReplayGain(new FormatScope(FormatScopeKind.Track, quiet.TrackId!.Value))));
        Assert.True(task.State == TaskState.Succeeded, task.Error ?? task.Progress);
        var alone = fixture.Importer.Formats.Last().Files.Single();
        Assert.Equal(quiet.Path, alone.Path);
        Assert.Equal(2, double.Parse(alone.Tags["replaygain_track_gain"], System.Globalization.CultureInfo.InvariantCulture), 0.5);
        Assert.False(alone.Tags.ContainsKey("replaygain_album_gain"));
        Assert.False(alone.Tags.ContainsKey("replaygain_album_peak"));
        var after = (await Api.GetPlayInfoAsync(quiet.TrackId!.Value))!;
        Assert.Equal(2, after.Gain!.TrackGain!.Value, 0.5);
        Assert.Equal(play.Gain.AlbumGain!.Value, after.Gain.AlbumGain!.Value, 0.01);
    }

    // Replaces a file's audio with a few seconds of a 997 Hz tone at the given peak, in both channels.
    private async Task ToneAsync(string path, double peak)
    {
        var full = Path.Combine(fixture.Music, path);
        var temp = Path.ChangeExtension(full, ".tone" + Path.GetExtension(full));
        var tone = $"{peak.ToString(System.Globalization.CultureInfo.InvariantCulture)}*sin(2*PI*997*t)";
        using (var ffmpeg = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ffmpeg",
                   ["-nostdin", "-v", "error", "-i", full, "-f", "lavfi", "-i", $"aevalsrc={tone}|{tone}:s=48000:d=4", "-map", "1:a", "-map_metadata", "0", "-y", temp])
               { RedirectStandardError = true })!)
            await ffmpeg.WaitForExitAsync();
        File.Move(temp, full, overwrite: true);
    }

    [TestLibraryFact]
    public async Task A_resumed_format_skips_the_files_it_already_did()
    {
        var album = await OwnedAlbumAsync("Homework");
        var scope = new FormatScope(FormatScopeKind.Album, album.Album.Id);
        var options = new FormatOptions { Release = FormatSources.Keep };
        List<string> done;
        using (var services = fixture.Factory.Services.CreateScope())
        {
            // Queued paused, so it waits while half the album is marked as done, as a pause part-way through leaves it.
            var db = services.ServiceProvider.GetRequiredService<MelodexDbContext>();
            var task = new BackgroundTask
            {
                Kind = FormatTask.TaskKind, Paused = true,
                PayloadJson = System.Text.Json.JsonSerializer.Serialize(new FormatTask.Job(scope, options, "Homework"), MelodexJson.Options),
            };
            db.BackgroundTasks.Add(task);
            var files = await db.LibraryFiles.Where(f => f.Edition!.AlbumId == album.Album.Id).OrderBy(f => f.Path).ToListAsync();
            done = files.Take(files.Count / 2).Select(f => f.Path).ToList();
            foreach (var file in files.Take(files.Count / 2))
                file.FormattedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            var sentBefore = fixture.Importer.Formats.Count;

            await Api.ResumeTaskAsync(task.Id);
            var finished = await WaitAsync((await Api.GetTaskAsync(task.Id))!);
            Assert.Equal(TaskState.Succeeded, finished.State);
            var sent = fixture.Importer.Formats.Skip(sentBefore).SelectMany(r => r.Files).Select(f => f.Path).ToList();
            Assert.Equal(files.Count - done.Count, sent.Count);
            Assert.Empty(sent.Intersect(done));
        }
    }

    // Excluded files of one's own under Daft Punk: one whose tags name an album, and one whose don't.
    private async Task<(LibraryFile Placed, LibraryFile Loose)> ExcludedFilesAsync(MelodexDbContext db)
    {
        var source = Directory.EnumerateFiles(fixture.Music, "*", SearchOption.AllDirectories)
            .First(f => LibraryScanner.AudioExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()) && !f.Contains("Own Rips"));
        Directory.CreateDirectory(Path.Combine(fixture.Music, "Own Rips"));
        LibraryFile Add(string name, FileTags tags)
        {
            name += Path.GetExtension(source);
            File.Copy(source, Path.Combine(fixture.Music, "Own Rips", name), overwrite: true);
            var file = new LibraryFile { Path = $"Own Rips/{name}", Size = 1, ModifiedAt = DateTime.UtcNow, TagsJson = tags.ToJson(), ExcludedAt = DateTime.UtcNow };
            db.LibraryFiles.Add(file);
            return file;
        }
        var placed = Add("placed", new FileTags { Title = "Live Jam", Artist = "Daft Punk", Album = "Basement Tapes", Track = 1 });
        var loose = Add("loose", new FileTags { Title = "Untitled Jam", Artist = "Daft Punk" });
        await db.SaveChangesAsync();
        return (placed, loose);
    }

    private async Task ForgetAsync(MelodexDbContext db, params Guid[] ids)
    {
        await db.LibraryFiles.Where(f => ids.Contains(f.Id)).ExecuteDeleteAsync();
        Directory.Delete(Path.Combine(fixture.Music, "Own Rips"), recursive: true);
    }

    [TestLibraryFact]
    public async Task Moving_moves_excluded_files_by_their_own_tags_and_leaves_those_without_enough()
    {
        using var services = fixture.Factory.Services.CreateScope();
        var db = services.ServiceProvider.GetRequiredService<MelodexDbContext>();
        var (placed, loose) = await ExcludedFilesAsync(db);
        try
        {
            var artist = await db.Artists.FirstAsync(a => a.Name == "Daft Punk");
            var scope = new FormatScope(FormatScopeKind.Artist, artist.Id);
            var plan = await Api.GetFormatPlanAsync(scope);
            Assert.Equal((1, 1), (plan.ExcludedMoving, plan.ExcludedStaying));
            var library = await Api.GetFormatPlanAsync(new FormatScope(FormatScopeKind.Library));
            Assert.True(library.ExcludedMoving >= 1 && library.ExcludedStaying >= 1);

            // Without moving, they're left alone.
            var keep = new FormatOptions { Titles = FormatSources.Keep, Numbers = FormatSources.Keep, Release = FormatSources.Keep, Identifiers = FormatSources.Keep,
                Genres = FormatSources.Keep, Artwork = FormatSources.Keep };
            var before = fixture.Importer.Formats.Count;
            Assert.Equal(TaskState.Succeeded, (await WaitAsync(await Api.StartFormatAsync(new StartFormat(scope, keep with { Titles = FormatSources.Catalogue })))).State);
            Assert.DoesNotContain(fixture.Importer.Formats.Skip(before).SelectMany(r => r.Files), f => f.Path.StartsWith("Own Rips/"));

            // Moving, the one with an album goes by its own tags, which aren't rewritten, nor its cover.
            before = fixture.Importer.Formats.Count;
            var task = await WaitAsync(await Api.StartFormatAsync(new StartFormat(scope, keep with { Move = true })));
            Assert.Equal(TaskState.Succeeded, task.State);
            var sent = fixture.Importer.Formats.Skip(before).Where(r => r.Files.Any(f => f.Path.StartsWith("Own Rips/"))).ToList();
            var own = Assert.Single(Assert.Single(sent).Files);
            Assert.Equal(placed.Path, own.Path);
            Assert.Empty(own.Tags);
            Assert.Null(own.Artwork);
            Assert.False(own.RemoveArtwork);
            Assert.NotNull(sent[0].PathTemplate);
            var row = Assert.Single((await Api.GetTaskRowsAsync(task.Id))!.Rows, r => r.Key == placed.Path);
            Assert.StartsWith("local/albums/", row.Href);
        }
        finally
        {
            await ForgetAsync(db, placed.Id, loose.Id);
        }
    }

    [TestLibraryFact]
    public async Task An_excluded_files_own_tags_can_be_edited_and_are_written_to_it()
    {
        using var services = fixture.Factory.Services.CreateScope();
        var db = services.ServiceProvider.GetRequiredService<MelodexDbContext>();
        var (placed, loose) = await ExcludedFilesAsync(db);
        try
        {
            var read = (await Api.GetFileTagsAsync(loose.Id))!;
            Assert.Equal(("Untitled Jam", "Daft Punk", null), (read.Title, read.Artist, read.Album));

            var before = fixture.Importer.Formats.Count;
            await Api.SetFileTagsAsync(loose.Id, read with { Album = " Basement Tapes ", Track = 2, Year = "1996", Genres = ["House", "house", "Electronic"] });
            var sent = Assert.Single(fixture.Importer.Formats.Skip(before));
            Assert.Null(sent.PathTemplate);
            var tags = Assert.Single(sent.Files).Tags;
            Assert.Equal("Basement Tapes", tags["album"]);
            Assert.Equal("2", tags["track"]);
            Assert.Equal("1996", tags["date"]);
            Assert.Equal("House\nElectronic", tags["genres"]);
            Assert.Equal("", tags["disc"]);
            Assert.Equal("", tags["albumartist"]);

            var wrong = await Assert.ThrowsAsync<MelodexApiException>(() => Api.SetFileTagsAsync(loose.Id, read with { Year = "the nineties" }));
            Assert.Equal(HttpStatusCode.BadRequest, wrong.Status);
            var matched = await db.LibraryFiles.FirstAsync(f => f.TrackId != null);
            var refused = await Assert.ThrowsAsync<MelodexApiException>(() => Api.SetFileTagsAsync(matched.Id, read));
            Assert.Equal(HttpStatusCode.Conflict, refused.Status);
            Assert.Null(await Api.GetFileTagsAsync(Guid.NewGuid()));
        }
        finally
        {
            await ForgetAsync(db, placed.Id, loose.Id);
        }
    }

    [TestLibraryFact]
    public async Task Unknown_sources_are_refused()
    {
        var album = await OwnedAlbumAsync("Discovery");
        var scope = new FormatScope(FormatScopeKind.Album, album.Album.Id);
        var refused = await Assert.ThrowsAsync<MelodexApiException>(() =>
            Api.StartFormatAsync(new StartFormat(scope, new FormatOptions { Artwork = Guid.NewGuid().ToString(), Titles = "deezer" })));
        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);

        var missing = await Assert.ThrowsAsync<MelodexApiException>(() =>
            Api.StartFormatAsync(new StartFormat(new FormatScope(FormatScopeKind.Album, Guid.NewGuid()), new FormatOptions())));
        Assert.Equal(HttpStatusCode.NotFound, missing.Status);
    }
}
