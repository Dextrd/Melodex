using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Melodex.Client;
using Melodex.Core.Access;
using Melodex.Core.Data;
using Melodex.Core.Tests.Support;
using Melodex.Core.Tools;

namespace Melodex.Core.Tests;

/// <summary>Exporting music as files (#428): which songs are converted, and exports as they download.</summary>
public sealed class MusicExportTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "melodex-tests", Guid.NewGuid().ToString("N"));
    private string Music => Path.Combine(_root, "music");
    private WebApplicationFactory<Program>? _factory;

    public void Dispose()
    {
        _factory?.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        TestFolder.Delete(_root);
    }

    // ---- Which songs are converted ----

    [Theory]
    // As they are: nothing is.
    [InlineData("flac", null, MusicExportFormat.Original, 0, false, false, false)]
    // Lossless always is, whatever's asked.
    [InlineData("flac", 900, MusicExportFormat.Mp3, 320, false, true, false)]
    [InlineData("alac", 900, MusicExportFormat.Opus, 160, true, true, false)]
    // The same format, at or below what's asked: never up.
    [InlineData("mp3", 192, MusicExportFormat.Mp3, 320, false, false, false)]
    [InlineData("mp3", 325, MusicExportFormat.Mp3, 320, false, false, false)]
    [InlineData("opus", 128, MusicExportFormat.Opus, 160, false, false, false)]
    [InlineData("mp3", null, MusicExportFormat.Mp3, 128, false, false, false)]
    // The same format, above what's asked: brought down.
    [InlineData("mp3", 320, MusicExportFormat.Mp3, 192, false, true, true)]
    // Another format: as asked, Opus at 124 as MP3 320, not MP3 124.
    [InlineData("opus", 124, MusicExportFormat.Mp3, 320, false, true, true)]
    [InlineData("vorbis", 160, MusicExportFormat.Opus, 160, false, true, true)]
    // Unless lossy files are left as they are.
    [InlineData("opus", 124, MusicExportFormat.Mp3, 320, true, false, false)]
    public void Songs_are_converted_only_where_it_does_them_good(string codec, int? kbps, MusicExportFormat format, int asked, bool leaveLossy,
        bool convert, bool lossyToLossy)
    {
        var step = MusicExports.Decide(codec, kbps, new MusicExportQuality(format, asked, LeaveLossy: leaveLossy));

        Assert.Equal(convert, step.Convert);
        Assert.Equal(lossyToLossy, step.LossyToLossy);
    }

    [Fact]
    public void A_variable_mp3_counts_as_about_its_bitrate()
    {
        var v0 = new MusicExportQuality(MusicExportFormat.Mp3, Mp3Mode: Mp3Mode.Variable, Vbr: 0);

        Assert.Equal(245, v0.TargetKbps);
        Assert.Equal("MP3 V0", v0.Describe());
        Assert.False(MusicExports.Decide("mp3", 240, v0).Convert);
        Assert.True(MusicExports.Decide("mp3", 320, v0).Convert);
    }

    [Fact]
    public void Qualities_are_kept_in_range()
    {
        Assert.Equal(new MusicExportQuality(MusicExportFormat.Opus, 256), new MusicExportQuality(MusicExportFormat.Opus, 900).Normalised());
        Assert.Equal(new MusicExportQuality(MusicExportFormat.Mp3, 128), new MusicExportQuality(MusicExportFormat.Mp3, 8).Normalised());
        Assert.Equal(new MusicExportQuality(MusicExportFormat.Aac, 256), new MusicExportQuality(MusicExportFormat.Aac).Normalised());
        Assert.Equal(new MusicExportQuality(), new MusicExportQuality(MusicExportFormat.Original, 320, LeaveLossy: true).Normalised());
        Assert.Equal("Opus 160 kbps", new MusicExportQuality(MusicExportFormat.Opus).Describe());
    }

    // ---- Exports ----

    [FfmpegFact]
    public async Task Songs_export_as_they_are_or_converted_in_the_librarys_layout()
    {
        var (flac, mp3) = await MakeAlbumAsync();
        var admin = await StartAsync();
        var both = new StartMusicExport([new(MusicExportKind.File, flac), new(MusicExportKind.File, mp3)]);

        // Without the permission, there's no exporting.
        var api = new MelodexClient(admin);
        await api.CreateUserAsync(new CreateUser("listener", "listening password", [Scopes.Read, Scopes.Listen]));
        var listener = _factory!.CreateClient();
        (await listener.PostAsJsonAsync("api/v1/auth/login", new SignIn("listener", "listening password"))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await listener.PostAsJsonAsync("api/v1/exports/music/plan", both, MelodexJson.Options)).StatusCode);

        // As they are: a zip, made as it downloads, with each song's lyrics and its folder's cover.
        var plan = await api.PlanMusicExportAsync(both);
        Assert.Equal(2, plan.Songs);
        Assert.False(plan.Task);
        Assert.True(plan.Zip);
        Assert.Equal(new FileInfo(Path.Combine(Music, "Artist/Album/01 One.flac")).Length + new FileInfo(Path.Combine(Music, "Artist/Album/02 Two.mp3")).Length, plan.Bytes);
        var started = await api.StartMusicExportAsync(both);
        Assert.Equal(MusicExportState.Ready, started.State);
        using (var zip = await ZipAsync(_factory!.CreateClient(), started.DownloadUrl!))
            Assert.Equal(["Artist/Album/01 One.flac", "Artist/Album/01 One.lrc", "Artist/Album/02 Two.mp3", "Artist/Album/cover.jpg"],
                zip.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal));

        // A download link needs its signature.
        Assert.Equal(HttpStatusCode.Forbidden, (await _factory!.CreateClient().GetAsync($"api/v1/exports/music/{started.Id}/file")).StatusCode);

        // One song: its file, named for it.
        var one = await api.StartMusicExportAsync(new([new(MusicExportKind.File, flac)]));
        using (var response = await _factory!.CreateClient().GetAsync(one.DownloadUrl))
        {
            response.EnsureSuccessStatusCode();
            Assert.Equal("Artist - One.flac", response.Content.Headers.ContentDisposition?.FileNameStar ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
            Assert.Equal(await File.ReadAllBytesAsync(Path.Combine(Music, "Artist/Album/01 One.flac")), await response.Content.ReadAsByteArrayAsync());
        }

        // As MP3 320: the FLAC is converted, keeping its tags; the MP3 at 128 comes as it is, not made bigger.
        var mp3Plan = await api.PlanMusicExportAsync(both with { Quality = new MusicExportQuality(MusicExportFormat.Mp3, 320) });
        Assert.Equal(1, mp3Plan.Converted);
        Assert.Equal(0, mp3Plan.LossyToLossy);
        Assert.True(mp3Plan.Task);
        Assert.True(mp3Plan.Estimated);
        // Into Opus, the MP3 goes from one lossy format to another, which the plan says.
        Assert.Equal(1, (await api.PlanMusicExportAsync(both with { Quality = new MusicExportQuality(MusicExportFormat.Opus, 160) })).LossyToLossy);

        var converting = await api.StartMusicExportAsync(both with { Quality = new MusicExportQuality(MusicExportFormat.Mp3, 320) });
        Assert.NotNull(converting.TaskId);
        var ready = await ReadyAsync(api, converting.Id);
        Assert.Equal(2, ready.Songs);
        Assert.Equal(2, ready.Done);

        // Made by a task, it resumes where a download left off.
        var download = _factory!.CreateClient();
        using (var request = new HttpRequestMessage(HttpMethod.Get, ready.DownloadUrl) { Headers = { Range = new RangeHeaderValue(10, 19) } })
        using (var part = await download.SendAsync(request))
        {
            Assert.Equal(HttpStatusCode.PartialContent, part.StatusCode);
            Assert.Equal(10, (await part.Content.ReadAsByteArrayAsync()).Length);
        }
        var folder = Path.Combine(_root, "unzipped");
        using (var zip = await ZipAsync(download, ready.DownloadUrl!))
        {
            Assert.Equal(["Artist/Album/01 One.lrc", "Artist/Album/01 One.mp3", "Artist/Album/02 Two.mp3", "Artist/Album/cover.jpg"],
                zip.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal));
            zip.ExtractToDirectory(folder);
        }
        Assert.Equal(await File.ReadAllBytesAsync(Path.Combine(Music, "Artist/Album/02 Two.mp3")), await File.ReadAllBytesAsync(Path.Combine(folder, "Artist/Album/02 Two.mp3")));
        using (var converted = TagLib.File.Create(Path.Combine(folder, "Artist/Album/01 One.mp3")))
        {
            Assert.Equal("One", converted.Tag.Title);
            Assert.Equal("Artist", converted.Tag.FirstPerformer);
            Assert.InRange(converted.Properties.AudioBitrate, 300, 330);
            // The cover beside it, as the FLAC had none of its own.
            Assert.Single(converted.Tag.Pictures);
        }

        // Listed until it's removed, file and all.
        Assert.Contains(await api.ListMusicExportsAsync(), x => x.Id == converting.Id);
        await api.RemoveMusicExportAsync(converting.Id);
        Assert.Null(await api.GetMusicExportAsync(converting.Id));
        Assert.Equal(HttpStatusCode.NotFound, (await download.GetAsync(ready.DownloadUrl)).StatusCode);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_root, "data", "exports"), $"{converting.Id}*"));
    }

    [FfmpegFact]
    public async Task A_song_that_wont_convert_goes_in_as_it_is()
    {
        var (flac, _) = await MakeAlbumAsync();
        await File.WriteAllTextAsync(Path.Combine(Music, "Artist/Album/03 Broken.flac"), "not a song");
        var broken = Guid.NewGuid();
        _files.Add((broken, "Artist/Album/03 Broken.flac", "flac", 700));
        var api = new MelodexClient(await StartAsync());

        var export = await api.StartMusicExportAsync(new([new(MusicExportKind.File, flac), new(MusicExportKind.File, broken)],
            new MusicExportQuality(MusicExportFormat.Opus, 128)));
        var ready = await ReadyAsync(api, export.Id);

        using var zip = await ZipAsync(_factory!.CreateClient(), ready.DownloadUrl!);
        Assert.Contains(zip.Entries, e => e.FullName == "Artist/Album/01 One.opus");
        Assert.Contains(zip.Entries, e => e.FullName == "Artist/Album/03 Broken.flac");
    }

    [Fact]
    public async Task There_has_to_be_something_to_export()
    {
        var api = new MelodexClient(await StartAsync());

        var nothing = await Assert.ThrowsAsync<MelodexApiException>(() => api.StartMusicExportAsync(new([])));
        Assert.Equal(HttpStatusCode.BadRequest, nothing.Status);
        var gone = await Assert.ThrowsAsync<MelodexApiException>(() => api.StartMusicExportAsync(new([new(MusicExportKind.File, Guid.NewGuid())])));
        Assert.Equal(HttpStatusCode.BadRequest, gone.Status);
    }

    private async Task<HttpClient> StartAsync()
    {
        Directory.CreateDirectory(Music);
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("Melodex:DataPath", Path.Combine(_root, "data")).UseSetting("Melodex:LibraryPath", Music)
            .UseSetting("Melodex:ScheduledTasks", "false"));
        var admin = _factory.CreateSignedInClient();
        // The files, as a scan would have read them.
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
        foreach (var (id, path, codec, kbps) in _files)
            db.LibraryFiles.Add(new LibraryFile
            {
                Id = id, Path = path, Codec = codec, BitrateKbps = kbps, Size = new FileInfo(Path.Combine(Music, path)).Length,
                Duration = TimeSpan.FromSeconds(3), ModifiedAt = DateTime.UtcNow,
                TagsJson = new Library.FileTags { Title = Path.GetFileNameWithoutExtension(path)[3..], Artist = "Artist", Album = "Album" }.ToJson(),
            });
        await db.SaveChangesAsync();
        return admin;
    }

    private readonly List<(Guid Id, string Path, string Codec, int? Kbps)> _files = [];

    // An album of two songs: a FLAC with lyrics beside it, and an MP3 at 128 kbps; a cover in their folder.
    private async Task<(Guid Flac, Guid Mp3)> MakeAlbumAsync()
    {
        var album = Path.Combine(Music, "Artist", "Album");
        Directory.CreateDirectory(album);
        await FfmpegAsync("-f", "lavfi", "-i", "sine=frequency=440:duration=3", "-metadata", "title=One", "-metadata", "artist=Artist", Path.Combine(album, "01 One.flac"));
        await FfmpegAsync("-f", "lavfi", "-i", "sine=frequency=550:duration=3", "-c:a", "libmp3lame", "-b:a", "128k", "-metadata", "title=Two", Path.Combine(album, "02 Two.mp3"));
        await FfmpegAsync("-f", "lavfi", "-i", "color=c=red:s=16x16", "-frames:v", "1", Path.Combine(album, "cover.jpg"));
        await File.WriteAllTextAsync(Path.Combine(album, "01 One.lrc"), "[00:01.00]One\n");
        (Guid, Guid) ids = (Guid.NewGuid(), Guid.NewGuid());
        _files.Add((ids.Item1, "Artist/Album/01 One.flac", "flac", 700));
        _files.Add((ids.Item2, "Artist/Album/02 Two.mp3", "mp3", 128));
        return ids;
    }

    private static async Task FfmpegAsync(params string[] args)
    {
        using var ffmpeg = Process.Start(new ProcessStartInfo("ffmpeg", ["-v", "error", "-y", .. args]) { RedirectStandardError = true })!;
        await ffmpeg.WaitForExitAsync();
        Assert.Equal(0, ffmpeg.ExitCode);
    }

    private static async Task<ZipArchive> ZipAsync(HttpClient http, string url)
    {
        using var response = await http.GetAsync(url);
        response.EnsureSuccessStatusCode();
        return new ZipArchive(new MemoryStream(await response.Content.ReadAsByteArrayAsync()), ZipArchiveMode.Read);
    }

    private static async Task<MusicExportInfo> ReadyAsync(MelodexClient api, Guid id)
    {
        var until = DateTime.UtcNow.AddSeconds(60);
        while (true)
        {
            var export = await api.GetMusicExportAsync(id);
            Assert.NotNull(export);
            Assert.NotEqual(MusicExportState.Failed, export.State);
            if (export.State == MusicExportState.Ready)
                return export;
            Assert.True(DateTime.UtcNow < until, $"The export didn't finish: {export.State}, {export.Done} done");
            await Task.Delay(200);
        }
    }
}
