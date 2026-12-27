using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Melodex.Client;
using Melodex.Core.Data;
using Melodex.Core.Library;
using Melodex.Core.Listening;
using Melodex.Core.Playlists;
using Melodex.Core.Tasks;

namespace Melodex.Core.Tools;

/// <summary>A song going into an export: its file, and where it goes in the zip.</summary>
/// <param name="Source">The file's full path.</param>
/// <param name="Entry">Where it goes in a zip, without its extension: the library's layout, or a playlist's numbered order.</param>
/// <param name="Folder">Its folder in the library, for a cover image beside it; none for a playlist's.</param>
public sealed record ExportSong(string Source, string Entry, string Title, string Artist, string? Codec, int? Kbps, long Size, double Seconds,
    DateTime Modified, string? Folder);

/// <summary>What's done with a song: copied as it is, or converted, and if so whether it's lossy already.</summary>
public readonly record struct ExportStep(bool Convert, bool LossyToLossy);

/// <summary>An export couldn't start: nothing in it, or something asked for that isn't there.</summary>
public sealed class ExportRefusedException(string field, string message) : Exception(message)
{
    public string Field { get; } = field;
}

/// <summary>There's no ffmpeg to convert with, so nothing can be.</summary>
public sealed class NoFfmpegException(string message, Exception inner) : Exception(message, inner);

/// <summary>
/// Exports music as files (#428): a song as its file, more than one as a zip, as they are or converted with ffmpeg.
/// Those that are only copied download as they're made, with nothing written on the server; converting, or the whole
/// library, runs as a task that writes the export to the exports folder, kept to download for a while.
/// </summary>
public sealed class MusicExports(MelodexDbContext db, ExportService lists, PlaylistService playlists, SettingsService settings, TaskQueue queue,
    StreamSigner signer, IOptions<MelodexOptions> options, ILogger<MusicExports> logger)
{
    public const string TaskKind = "tools-export";

    private static readonly HashSet<string> LosslessCodecs = ["flac", "alac", "wav", "aiff", "ape", "wavpack", "dsd", "pcm"];

    /// <summary>Converting runs this many ffmpegs at once: half the cores, up to four, so the server still has room.</summary>
    public static int Workers => Math.Clamp(Environment.ProcessorCount / 2, 1, 4);

    // About how many seconds of music one ffmpeg converts a second; measured by each export that converts.
    private static double _speed = 40;

    /// <summary>Where an export downloads from, signed, relative to the app like other API links.</summary>
    public static string FilePath(string id) => $"api/v1/exports/music/{id}/file";

    /// <summary>The folder exports are written to.</summary>
    public string Folder => Path.GetFullPath(options.Value.ExportsPath is { Length: > 0 } path ? path : Path.Combine(options.Value.DataPath, "exports"));

    public static string Title(string? name) => name is null ? "Export" : $"Export · {name}";

    // ---- What's done with each song ----

    /// <summary>
    /// Whether a song is converted for the quality asked for. Lossless ones always are. A lossy one in the same format is
    /// only if it's above what's asked, never up; in another format, it is, unless lossy files are left as they are.
    /// </summary>
    public static ExportStep Decide(string? codec, int? fileKbps, MusicExportQuality quality)
    {
        if (quality.Format == MusicExportFormat.Original)
            return new(false, false);
        if (codec is not null && LosslessCodecs.Contains(codec))
            return new(true, false);
        if (quality.LeaveLossy)
            return new(false, false);
        var same = (codec, quality.Format) is ("mp3", MusicExportFormat.Mp3) or ("opus", MusicExportFormat.Opus) or ("aac", MusicExportFormat.Aac);
        if (same)
            // A little over is the same bitrate, as files' own vary; not knowing it, it's left alone rather than risk going up.
            return fileKbps is not { } kbps || kbps <= quality.TargetKbps * 1.05 ? new(false, false) : new(true, true);
        return new(true, true);
    }

    /// <summary>The extension a converted song has.</summary>
    public static string ExtensionOf(MusicExportFormat format) => format switch
    {
        MusicExportFormat.Mp3 => ".mp3",
        MusicExportFormat.Opus => ".opus",
        _ => ".m4a",
    };

    // ---- Planning ----

    /// <summary>What an export would be, without starting it.</summary>
    public async Task<MusicExportPlan> PlanAsync(Guid userId, StartMusicExport body, CancellationToken ct)
    {
        var (songs, missing, name, library) = await SongsAsync(userId, body, ct);
        return Plan(songs, missing, name, library, (body.Quality ?? new()).Normalised());
    }

    private static MusicExportPlan Plan(IReadOnlyList<ExportSong> songs, int missing, string name, bool library, MusicExportQuality quality)
    {
        long bytes = 0;
        int converted = 0, lossy = 0;
        double seconds = 0;
        foreach (var song in songs)
        {
            var step = Decide(song.Codec, song.Kbps, quality);
            if (!step.Convert)
            {
                bytes += song.Size;
                continue;
            }
            converted++;
            if (step.LossyToLossy)
                lossy++;
            seconds += song.Seconds;
            // Its sound at the bitrate asked for, and its tags and cover as they were, about.
            bytes += (long)(song.Seconds * quality.TargetKbps * 125) + Math.Min(song.Size / 50, 2_000_000);
        }
        return new MusicExportPlan(name, songs.Count, missing, bytes, converted > 0, converted, lossy, seconds / (_speed * Workers),
            songs.Count > 1, library || converted > 0);
    }

    // ---- Starting, listing and removing ----

    public async Task<MusicExportInfo> StartAsync(Guid userId, StartMusicExport body, CancellationToken ct)
    {
        var quality = (body.Quality ?? new()).Normalised();
        var (songs, missing, name, library) = await SongsAsync(userId, body, ct);
        if (songs.Count == 0)
            throw new ExportRefusedException("items", missing > 0 ? "You don't have any of these songs, so there's nothing to export." : "Choose something to export.");
        var plan = Plan(songs, missing, name, library, quality);
        var single = songs.Count == 1;
        var extension = !single ? ".zip" : Decide(songs[0].Codec, songs[0].Kbps, quality).Convert ? ExtensionOf(quality.Format) : Path.GetExtension(songs[0].Source);
        var keep = TimeSpan.FromHours(Math.Clamp((await settings.GetLibraryAsync(ct)).ExportKeepHours, 1, 168));
        var export = new MusicExport
        {
            UserId = userId,
            Name = name,
            RequestJson = JsonSerializer.Serialize(body with { Quality = quality, Name = name }, MelodexJson.Options),
            Stored = plan.Task,
            State = plan.Task ? MusicExportState.Queued : MusicExportState.Ready,
            FileName = ExportService.FileName(name) + extension.ToLowerInvariant(),
            Songs = songs.Count,
            Bytes = plan.Bytes,
            ExpiresAt = DateTime.UtcNow + keep,
        };
        db.MusicExports.Add(export);
        await db.SaveChangesAsync(ct);
        if (plan.Task)
        {
            export.TaskId = (await queue.EnqueueAsync(TaskKind, JsonSerializer.Serialize(export.Id), ct)).Id;
            await db.SaveChangesAsync(ct);
        }
        logger.LogInformation("Export {Name} started: {Songs} songs, {Quality}", name, songs.Count, quality.Describe());
        return Info(export);
    }

    public async Task<IReadOnlyList<MusicExportInfo>> ListAsync(Guid userId, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var rows = await db.MusicExports.AsNoTracking().Where(x => x.UserId == userId && x.ExpiresAt > now).OrderByDescending(x => x.CreatedAt).ToListAsync(ct);
        return rows.Select(Info).ToList();
    }

    public async Task<MusicExportInfo?> GetAsync(Guid userId, Guid id, CancellationToken ct) =>
        await db.MusicExports.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId && x.ExpiresAt > DateTime.UtcNow, ct) is { } row ? Info(row) : null;

    /// <summary>Stops an export being made, if it is, and removes it and its file. False if there's no such export of theirs.</summary>
    public async Task<bool> RemoveAsync(Guid userId, Guid id, CancellationToken ct)
    {
        if (await db.MusicExports.FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId, ct) is not { } row)
            return false;
        if (row.TaskId is { } taskId && await db.BackgroundTasks.FindAsync([taskId], ct) is { } task)
            await queue.CancelAsync(task, ct);
        db.MusicExports.Remove(row);
        await db.SaveChangesAsync(ct);
        DeleteFiles(row.Id);
        return true;
    }

    /// <summary>Removes exports that have expired, and files in the exports folder nothing refers to.</summary>
    public async Task<int> SweepAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var expired = await db.MusicExports.Where(x => x.ExpiresAt <= now).ToListAsync(ct);
        db.MusicExports.RemoveRange(expired);
        await db.SaveChangesAsync(ct);
        foreach (var row in expired)
            DeleteFiles(row.Id);
        if (Directory.Exists(Folder))
        {
            var known = (await db.MusicExports.Select(x => x.Id).ToListAsync(ct)).Select(id => id.ToString()).ToHashSet();
            foreach (var file in Directory.EnumerateFiles(Folder))
                if (!known.Contains(Path.GetFileName(file).Split('.')[0]))
                    TryDelete(file);
            foreach (var folder in Directory.EnumerateDirectories(Folder, "*.parts"))
                if (!known.Contains(Path.GetFileName(folder).Split('.')[0]))
                    try
                    {
                        Directory.Delete(folder, true);
                    }
                    catch (IOException)
                    {
                    }
        }
        return expired.Count;
    }

    private MusicExportInfo Info(MusicExport x)
    {
        var quality = JsonSerializer.Deserialize<StartMusicExport>(x.RequestJson, MelodexJson.Options)?.Quality ?? new();
        return new MusicExportInfo(x.Id, x.Name, x.State, quality, x.Songs, x.Bytes, x.Done, x.CreatedAt, x.ExpiresAt, x.TaskId,
            x.State == MusicExportState.Ready ? signer.Sign(FilePath(x.Id.ToString())) : null, x.Error);
    }

    // ---- Downloading ----

    /// <summary>The export's file on disk, once a task has made it.</summary>
    public string StoredPath(MusicExport x) => Path.Combine(Folder, x.Id + Path.GetExtension(x.FileName));

    /// <summary>An export that downloads as it's made: its songs, and how they're made, from what was asked for, as it is now.</summary>
    public async Task<(IReadOnlyList<ExportSong> Songs, MusicExportQuality Quality)> ContentAsync(MusicExport x, CancellationToken ct)
    {
        var body = JsonSerializer.Deserialize<StartMusicExport>(x.RequestJson, MelodexJson.Options) ?? new StartMusicExport([]);
        var (songs, _, _, _) = await SongsAsync(x.UserId, body, ct);
        return (songs, (body.Quality ?? new()).Normalised());
    }

    /// <summary>
    /// Writes a zip of the songs to <paramref name="output"/>: stored rather than compressed, as music hardly compresses,
    /// and ZIP64 where it needs to be, past 4 GB. Each song's <c>.lrc</c> goes with it, and the cover image beside it in
    /// its folder, once a folder. Songs to convert are converted by <paramref name="convert"/> before they go in.
    /// </summary>
    public static async Task WriteZipAsync(Stream output, IReadOnlyList<ExportSong> songs, MusicExportQuality quality,
        Func<ExportSong, CancellationToken, Task<string?>>? convert, Action<ExportSong, int, ExportStep>? done, CancellationToken ct)
    {
        // The zip writes a few bytes synchronously, even writing asynchronously, which a response won't take: they wait for the next write.
        var buffered = new HeldWrites(output);
        await WriteEntriesAsync(buffered, songs, quality, convert, done, ct);
        await buffered.FlushHeldAsync(ct);
    }

    private static async Task WriteEntriesAsync(Stream output, IReadOnlyList<ExportSong> songs, MusicExportQuality quality,
        Func<ExportSong, CancellationToken, Task<string?>>? convert, Action<ExportSong, int, ExportStep>? done, CancellationToken ct)
    {
        await using var zip = await ZipArchive.CreateAsync(output, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding: null, ct);
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var folders = new HashSet<string>(StringComparer.Ordinal);
        var converting = new Queue<(ExportSong Song, ExportStep Step, Task<string?>? File)>();
        var index = 0;
        // A few converted ahead of the one going in, as many at once as there are workers.
        var next = 0;
        while (index < songs.Count)
        {
            while (next < songs.Count && converting.Count < Workers * 2)
            {
                var song = songs[next++];
                var step = Decide(song.Codec, song.Kbps, quality);
                converting.Enqueue((song, step, step.Convert && convert is not null ? convert(song, ct) : null));
            }
            var (current, currentStep, converted) = converting.Dequeue();
            // One that couldn't be converted goes in as it is.
            var file = converted is null ? null : await converted;
            var source = file ?? current.Source;
            if (converted is not null && file is null)
                currentStep = new ExportStep(false, false);
            try
            {
                var extension = file is null ? Path.GetExtension(current.Source).ToLowerInvariant() : ExtensionOf(quality.Format);
                var entry = Unique(taken, current.Entry, extension);
                await AddAsync(zip, entry + extension, source, current.Modified, ct);
                if (LyricsFiles.SidecarOf(current.Source) is var lrc && File.Exists(lrc))
                    await AddAsync(zip, entry + ".lrc", lrc, File.GetLastWriteTimeUtc(lrc), ct);
                if (current.Folder is { } folder && folders.Add(folder) && FileArt.Beside(current.Source) is { } cover)
                {
                    var zipFolder = Path.GetDirectoryName(entry)?.Replace('\\', '/');
                    var coverEntry = string.IsNullOrEmpty(zipFolder) ? Path.GetFileName(cover) : $"{zipFolder}/{Path.GetFileName(cover)}";
                    if (taken.Add(coverEntry))
                        await AddAsync(zip, coverEntry, cover, File.GetLastWriteTimeUtc(cover), ct);
                }
            }
            finally
            {
                if (file is not null)
                    TryDelete(source);
            }
            index++;
            done?.Invoke(current, index, currentStep);
        }
    }

    /// <summary>Holds what's written synchronously until the next asynchronous write, or until it's flushed, and sends it then.</summary>
    private sealed class HeldWrites(Stream inner) : Stream
    {
        private readonly MemoryStream _held = new();

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Write(byte[] buffer, int offset, int count) => _held.Write(buffer, offset, count);

        public override void Write(ReadOnlySpan<byte> buffer) => _held.Write(buffer);

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct) => WriteAsync(buffer.AsMemory(offset, count), ct).AsTask();

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
        {
            await FlushHeldAsync(ct);
            await inner.WriteAsync(buffer, ct);
        }

        public async Task FlushHeldAsync(CancellationToken ct)
        {
            if (_held.Length == 0)
                return;
            await inner.WriteAsync(_held.GetBuffer().AsMemory(0, (int)_held.Length), ct);
            _held.SetLength(0);
        }

        public override void Flush()
        {
        }

        public override async Task FlushAsync(CancellationToken ct)
        {
            await FlushHeldAsync(ct);
            await inner.FlushAsync(ct);
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    private static string Unique(HashSet<string> taken, string entry, string extension)
    {
        var name = entry;
        for (var n = 2; !taken.Add(name + extension); n++)
            name = $"{entry} ({n})";
        return name;
    }

    private static async Task AddAsync(ZipArchive zip, string name, string path, DateTime modified, CancellationToken ct)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.NoCompression);
        // Zips can't hold times before 1980.
        entry.LastWriteTime = modified.Year < 1980 ? new DateTime(1980, 1, 1) : modified;
        await using var target = await entry.OpenAsync(ct);
        await using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
        await source.CopyToAsync(target, 1 << 16, ct);
    }

    // ---- Converting ----

    /// <summary>
    /// Converts a song to <paramref name="destination"/> with ffmpeg, then gives it the tags and cover the song had (or
    /// the cover beside it, if it had none). Killed if cancelled.
    /// </summary>
    public async Task ConvertAsync(string source, string destination, MusicExportQuality quality, CancellationToken ct)
    {
        var start = new ProcessStartInfo(options.Value.FfmpegPath) { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false };
        string[] args =
        [
            "-nostdin", "-v", "error", "-y", "-i", source, "-map", "0:a:0", "-vn", "-sn", "-dn", "-map_metadata", "-1",
            .. quality.Format switch
            {
                MusicExportFormat.Mp3 when quality.Mp3Mode == Mp3Mode.Variable => ["-c:a", "libmp3lame", "-q:a", $"{quality.Vbr ?? 0}"],
                MusicExportFormat.Mp3 => ["-c:a", "libmp3lame", "-b:a", $"{quality.TargetKbps}k"],
                MusicExportFormat.Opus => ["-c:a", "libopus", "-b:a", $"{quality.TargetKbps}k"],
                _ => (string[])["-c:a", "aac", "-b:a", $"{quality.TargetKbps}k"],
            },
            // Opus is made at 48 kHz; MP3 and AAC at CD's 44.1, as players expect.
            "-ar", quality.Format == MusicExportFormat.Opus ? "48000" : "44100",
            .. quality.Format switch
            {
                MusicExportFormat.Mp3 => ["-f", "mp3"],
                MusicExportFormat.Opus => ["-f", "ogg"],
                _ => (string[])["-f", "mp4", "-movflags", "+faststart"],
            },
            destination,
        ];
        foreach (var arg in args)
            start.ArgumentList.Add(arg);
        Process process;
        try
        {
            process = Process.Start(start) ?? throw new InvalidOperationException("ffmpeg didn't start.");
        }
        catch (Win32Exception e)
        {
            throw new NoFfmpegException($"There's no ffmpeg at {options.Value.FfmpegPath} to convert with.", e);
        }
        using (process)
        {
            var errors = process.StandardError.ReadToEndAsync(CancellationToken.None);
            try
            {
                await process.WaitForExitAsync(ct);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    process.Kill();
                }
                catch (InvalidOperationException)
                {
                    // Finished already.
                }
                TryDelete(destination);
                throw;
            }
            if (process.ExitCode != 0)
            {
                TryDelete(destination);
                throw new InvalidOperationException($"Couldn't convert {Path.GetFileName(source)}: {(await errors).Trim()}");
            }
        }
        CopyTags(source, destination);
    }

    /// <summary>Gives the converted file the song's tags and cover.</summary>
    public static void CopyTags(string from, string to)
    {
        try
        {
            using var source = TagLib.File.Create(from);
            using var target = TagLib.File.Create(to);
            source.Tag.CopyTo(target.Tag, true);
            var pictures = source.Tag.Pictures;
            if (pictures.Length == 0 && FileArt.Beside(from) is { } cover)
                pictures = [new TagLib.Picture(cover) { Type = TagLib.PictureType.FrontCover }];
            target.Tag.Pictures = pictures;
            target.Save();
        }
        catch (Exception e) when (e is TagLib.CorruptFileException or TagLib.UnsupportedFormatException or IOException or NotImplementedException)
        {
            // It's still the song, without its tags.
        }
    }

    /// <summary>Notes how fast converting went, for the next plan's estimate.</summary>
    public static void Measured(double musicSeconds, TimeSpan took, int workers)
    {
        if (musicSeconds > 60 && took > TimeSpan.FromSeconds(2))
            _speed = Math.Clamp(musicSeconds / took.TotalSeconds / Math.Max(1, workers), 2, 500);
    }

    internal void DeleteFiles(Guid id)
    {
        if (!Directory.Exists(Folder))
            return;
        foreach (var file in Directory.EnumerateFiles(Folder, $"{id}*"))
            TryDelete(file);
        if (Directory.Exists(Path.Combine(Folder, $"{id}.parts")))
            try
            {
                Directory.Delete(Path.Combine(Folder, $"{id}.parts"), true);
            }
            catch (IOException)
            {
            }
    }

    internal static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Gone already, or it goes with the next sweep.
        }
    }

    // ---- Which songs ----

    /// <summary>The songs asked for that you have, each once, in order; how many asked for aren't there; and a name for the lot.</summary>
    public async Task<(List<ExportSong> Songs, int Missing, string Name, bool Library)> SongsAsync(Guid userId, StartMusicExport body, CancellationToken ct)
    {
        if (body.Items is not { Count: > 0 })
            throw new ExportRefusedException("items", "Choose something to export.");
        var songs = new List<ExportSong>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var missing = 0;
        var names = new List<string>();
        var library = body.Items.Any(i => i.Kind == MusicExportKind.Library);
        var several = body.Items.Count(i => i.Kind is MusicExportKind.Playlist) > 1;
        var root = Path.GetFullPath(options.Value.LibraryPath);

        void Add(ExportSong song)
        {
            if (seen.Add(song.Source))
                songs.Add(song);
        }

        if (library)
        {
            foreach (var file in await FilesAsync(Visible(db.LibraryFiles), ct))
                if (Song(root, file) is { } song)
                    Add(song);
                else
                    missing++;
            return (songs, missing, body.Name ?? $"Melodex library {DateTime.Now:yyyy-MM-dd}", true);
        }

        foreach (var item in body.Items)
        {
            if (item.Id is not { } id)
                throw new ExportRefusedException("items", $"Say which {item.Kind.ToString().ToLowerInvariant()} to export.");
            switch (item.Kind)
            {
                case MusicExportKind.Track:
                {
                    var same = (await SameSong.RecordingsAsync(db, [id], ct))[id];
                    var file = (await FilesAsync(Visible(db.LibraryFiles).Where(f => f.TrackId != null && same.Contains(f.TrackId.Value)), ct))
                        .OrderByDescending(f => f.TrackId == id).ThenBy(f => f.Path, StringComparer.Ordinal).FirstOrDefault();
                    if (file is not null && Song(root, file) is { } song)
                    {
                        Add(song);
                        names.Add($"{song.Artist} - {song.Title}");
                    }
                    else
                        missing++;
                    break;
                }
                case MusicExportKind.File:
                {
                    if ((await FilesAsync(db.LibraryFiles.Where(f => f.Id == id), ct)).FirstOrDefault() is { } file && Song(root, file) is { } song)
                    {
                        Add(song);
                        names.Add($"{song.Artist} - {song.Title}");
                    }
                    else
                        missing++;
                    break;
                }
                case MusicExportKind.Album:
                {
                    var album = await db.Albums.AsNoTracking().Where(a => a.Id == id).Select(a => new { a.Title, a.ArtistCredit }).FirstOrDefaultAsync(ct)
                        ?? throw new ExportRefusedException("items", "There's no such album.");
                    var files = await FilesAsync(Visible(db.LibraryFiles).Where(f => f.Edition != null && f.Edition.AlbumId == id), ct);
                    foreach (var file in files)
                        if (Song(root, file) is { } song) Add(song); else missing++;
                    names.Add($"{album.ArtistCredit} - {album.Title}");
                    break;
                }
                case MusicExportKind.Artist:
                {
                    var artist = await db.Artists.AsNoTracking().Where(a => a.Id == id).Select(a => a.Name).FirstOrDefaultAsync(ct)
                        ?? throw new ExportRefusedException("items", "There's no such artist.");
                    var files = await FilesAsync(Visible(db.LibraryFiles)
                        .Where(f => f.Track != null && f.Track.ArtistId == id || f.Edition != null && f.Edition.Album.ArtistId == id || f.ArtistId == id), ct);
                    foreach (var file in files)
                        if (Song(root, file) is { } song) Add(song); else missing++;
                    names.Add(artist);
                    break;
                }
                case MusicExportKind.Playlist:
                {
                    var detail = await playlists.GetAsync(userId, id, ct) ?? throw new ExportRefusedException("items", "There's no such playlist of yours.");
                    var had = detail.Songs.Where(ExportService.Had).ToList();
                    missing += detail.Songs.Count - had.Count;
                    var paths = await lists.PathsAsync(had, ct);
                    var byPath = (await FilesAsync(db.LibraryFiles.Where(f => paths.Values.Contains(f.Path)), ct)).GroupBy(f => f.Path).ToDictionary(g => g.Key, g => g.First());
                    var folder = several ? ExportService.FileName(detail.Playlist.Name) + "/" : "";
                    var width = Math.Max(2, had.Count.ToString().Length);
                    var number = 0;
                    foreach (var entry in had)
                    {
                        if (!paths.TryGetValue(entry.EntryId, out var path) || !byPath.TryGetValue(path, out var file) || Song(root, file) is not { } song)
                        {
                            missing++;
                            continue;
                        }
                        number++;
                        // In the playlist's order, numbered: the same song twice is there twice.
                        songs.Add(song with
                        {
                            Entry = $"{folder}{number.ToString().PadLeft(width, '0')} - {ExportService.FileName($"{entry.Artist} - {entry.Title}")}",
                            Folder = null,
                        });
                    }
                    names.Add(detail.Playlist.Name.Split('/').Last());
                    break;
                }
                case MusicExportKind.ListenNow:
                {
                    var listen = await db.ListenNowItems.AsNoTracking().Where(l => l.Id == id)
                        .Select(l => new { l.FilePath, l.TrackId, l.Codec, l.BitrateKbps, l.Duration, l.Track.Title, l.Track.ArtistCredit }).FirstOrDefaultAsync(ct);
                    var path = listen?.FilePath is { } relative ? Path.GetFullPath(Path.Combine(options.Value.ListenNowPath, relative)) : null;
                    if (listen is not null && path is not null && File.Exists(path))
                    {
                        var info = new FileInfo(path);
                        var name = ExportService.FileName($"{listen.ArtistCredit} - {listen.Title}");
                        Add(new ExportSong(path, name, listen.Title, listen.ArtistCredit, listen.Codec ?? MediaTypes.CodecFor(path), listen.BitrateKbps,
                            info.Length, listen.Duration?.TotalSeconds ?? 0, info.LastWriteTimeUtc, null));
                        names.Add($"{listen.ArtistCredit} - {listen.Title}");
                    }
                    else if (listen is not null)
                    {
                        // Added to the library since: its file there.
                        var owned = await SameSong.OwnedAsync(db, [listen.TrackId], ct);
                        var file = owned.TryGetValue(listen.TrackId, out var trackId)
                            ? (await FilesAsync(Visible(db.LibraryFiles).Where(f => f.TrackId == trackId), ct)).FirstOrDefault()
                            : null;
                        if (file is not null && Song(root, file) is { } song)
                        {
                            Add(song);
                            names.Add($"{song.Artist} - {song.Title}");
                        }
                        else
                            missing++;
                    }
                    else
                        missing++;
                    break;
                }
                default:
                    throw new ExportRefusedException("items", $"{item.Kind} can't be exported.");
            }
        }
        var named = body.Name is { Length: > 0 } given ? given
            : songs.Count == 1 ? $"{songs[0].Artist} - {songs[0].Title}"
            : names.Count == 1 ? names[0]
            : $"Melodex export {DateTime.Now:yyyy-MM-dd}";
        return (songs, missing, named, false);
    }

    // What the library shows: not hidden, excluded or set aside to deal with later.
    private static IQueryable<LibraryFile> Visible(IQueryable<LibraryFile> files) =>
        files.Where(f => f.HiddenAt == null && f.ExcludedAt == null && f.DeferredAt == null);

    private sealed record FileRow(Guid Id, string Path, long Size, DateTime ModifiedAt, string? Codec, int? BitrateKbps, TimeSpan? Duration,
        Guid? TrackId, string? Title, string? ArtistCredit, string TagsJson);

    private static async Task<List<FileRow>> FilesAsync(IQueryable<LibraryFile> files, CancellationToken ct) =>
        await files.AsNoTracking().OrderBy(f => f.Path)
            .Select(f => new FileRow(f.Id, f.Path, f.Size, f.ModifiedAt, f.Codec, f.BitrateKbps, f.Duration ?? (f.Track == null ? null : f.Track.Duration),
                f.TrackId, f.Track == null ? null : f.Track.Title, f.Track == null ? null : f.Track.ArtistCredit, f.TagsJson))
            .ToListAsync(ct);

    // A file of the library as a song to export, in the library's layout; null if it isn't there.
    private static ExportSong? Song(string root, FileRow file)
    {
        var full = Path.GetFullPath(Path.Combine(root, file.Path));
        if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(full))
            return null;
        var relative = file.Path.Replace('\\', '/');
        var entry = relative[..^Path.GetExtension(relative).Length];
        // A file no catalogue knows goes by its own tags, else its name and folder.
        var tags = file.Title is null ? FileTags.Parse(file.TagsJson) : null;
        var title = file.Title ?? tags?.Title ?? Path.GetFileNameWithoutExtension(file.Path);
        var artist = file.ArtistCredit ?? tags?.Artist ?? tags?.AlbumArtist ?? Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(full))) ?? "";
        return new ExportSong(full, entry, title, artist, file.Codec ?? MediaTypes.CodecFor(full), file.BitrateKbps, file.Size,
            file.Duration?.TotalSeconds ?? 0, file.ModifiedAt, Path.GetDirectoryName(full));
    }
}
