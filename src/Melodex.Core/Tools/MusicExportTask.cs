using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Melodex.Client;
using Melodex.Core.Data;
using Melodex.Core.Library;
using Melodex.Core.Tasks;

namespace Melodex.Core.Tools;

/// <summary>
/// Makes an export that converts songs, or holds the whole library (#428): writes it to the exports folder, a song at a
/// time into the zip, converting a few ahead at once. Each song shows in Activity as it goes. Paused or stopped by a
/// restart, it starts again; once made, it's kept to download until it expires.
/// </summary>
public sealed class MusicExportTask(MusicExports exports, MelodexDbContext db, TaskFeed feed, SettingsService settings, ILogger<MusicExportTask> logger) : ITaskHandler
{
    public string Kind => MusicExports.TaskKind;

    public async Task RunAsync(BackgroundTask task, IProgress<string> progress, CancellationToken ct)
    {
        var id = JsonSerializer.Deserialize<Guid>(task.PayloadJson!);
        if (await db.MusicExports.FirstOrDefaultAsync(x => x.Id == id, ct) is not { } export)
        {
            progress.Report("The export was removed");
            return;
        }
        exports.DeleteFiles(id);
        export.State = MusicExportState.Running;
        export.Done = 0;
        export.Error = null;
        await db.SaveChangesAsync(ct);

        var rows = feed.Start(task);
        var (songs, quality) = await exports.ContentAsync(export, ct);
        Directory.CreateDirectory(exports.Folder);
        var parts = Path.Combine(exports.Folder, $"{id}.parts");
        Directory.CreateDirectory(parts);
        var target = exports.StoredPath(export);
        var part = target + ".part";
        var watch = Stopwatch.StartNew();
        double converted = 0;
        var lastSave = DateTime.MinValue;
        var unconverted = new System.Collections.Concurrent.ConcurrentDictionary<string, string>();
        try
        {
            using var workers = new SemaphoreSlim(MusicExports.Workers);

            // A song that can't be converted goes in as it is, rather than the whole export failing; with no ffmpeg at all, it does.
            async Task<string?> ConvertAsync(ExportSong song, CancellationToken token)
            {
                await workers.WaitAsync(token);
                try
                {
                    rows.Put(song.Source, TaskRowState.Working, song.Title, song.Artist, $"Converting to {quality.Describe()}");
                    var file = Path.Combine(parts, $"{Guid.NewGuid()}{MusicExports.ExtensionOf(quality.Format)}");
                    await exports.ConvertAsync(song.Source, file, quality, token);
                    return file;
                }
                catch (InvalidOperationException e)
                {
                    logger.LogWarning("Exporting {Name}: {Reason}", export.Name, e.Message);
                    unconverted.TryAdd(song.Source, e.Message);
                    return null;
                }
                finally
                {
                    workers.Release();
                }
            }

            void Done(ExportSong song, int done, ExportStep step)
            {
                if (step.Convert)
                    converted += song.Seconds;
                if (unconverted.ContainsKey(song.Source))
                    rows.Put(song.Source, TaskRowState.Failed, song.Title, song.Artist, "Couldn't convert it, so it's in as it is");
                else
                    rows.Put(song.Source, TaskRowState.Done, song.Title, song.Artist, step.Convert ? $"Converted to {quality.Describe()}" : "As it is");
                progress.Report($"Exporting {export.Name}: {done} of {Songs(songs.Count)}");
                export.Done = done;
                if (DateTime.UtcNow - lastSave > TimeSpan.FromSeconds(2))
                {
                    lastSave = DateTime.UtcNow;
                    db.SaveChanges();
                }
            }

            progress.Report($"Exporting {export.Name}: 0 of {Songs(songs.Count)}");
            if (songs.Count == 1 && !export.FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                // One song: the file itself.
                var step = MusicExports.Decide(songs[0].Codec, songs[0].Kbps, quality);
                if (step.Convert && await ConvertAsync(songs[0], ct) is { } file)
                    File.Move(file, part, true);
                else if (step.Convert)
                    throw new InvalidOperationException(unconverted.Values.FirstOrDefault() ?? "Couldn't convert it.");
                else
                    File.Copy(songs[0].Source, part, true);
                Done(songs[0], 1, step);
            }
            else
            {
                await using var output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
                await MusicExports.WriteZipAsync(output, songs, quality, ConvertAsync, Done, ct);
            }
            File.Move(part, target, true);
        }
        catch (OperationCanceledException)
        {
            MusicExports.TryDelete(part);
            db.ChangeTracker.Clear();
            // Stopped for good, or paused (or the server stopping), to start again.
            var stopped = await db.BackgroundTasks.AsNoTracking().Where(t => t.Id == task.Id).Select(t => t.Status).FirstOrDefaultAsync(CancellationToken.None)
                == BackgroundTaskStatus.Cancelled;
            await db.MusicExports.Where(x => x.Id == id).ExecuteUpdateAsync(s => s
                .SetProperty(x => x.State, stopped ? MusicExportState.Cancelled : MusicExportState.Queued)
                .SetProperty(x => x.Done, 0), CancellationToken.None);
            throw;
        }
        catch (Exception e)
        {
            MusicExports.TryDelete(part);
            db.ChangeTracker.Clear();
            await db.MusicExports.Where(x => x.Id == id).ExecuteUpdateAsync(s => s
                .SetProperty(x => x.State, MusicExportState.Failed)
                .SetProperty(x => x.Error, e.Message), CancellationToken.None);
            throw;
        }
        finally
        {
            try
            {
                Directory.Delete(parts, true);
            }
            catch (IOException)
            {
            }
        }

        MusicExports.Measured(converted, watch.Elapsed, MusicExports.Workers);
        var keep = TimeSpan.FromHours(Math.Clamp((await settings.GetLibraryAsync(ct)).ExportKeepHours, 1, 168));
        export.State = MusicExportState.Ready;
        export.Songs = songs.Count;
        export.Done = songs.Count;
        export.Bytes = new FileInfo(target).Length;
        export.FinishedAt = DateTime.UtcNow;
        export.ExpiresAt = DateTime.UtcNow + keep;
        await db.SaveChangesAsync(CancellationToken.None);
        logger.LogInformation("Export {Name} made: {Songs} songs, {Bytes} bytes", export.Name, songs.Count, export.Bytes);
        var notConverted = unconverted.IsEmpty ? "" : $" {Songs(unconverted.Count)} couldn't be converted, so {(unconverted.Count == 1 ? "it's" : "they're")} in as {(unconverted.Count == 1 ? "it is" : "they are")}.";
        progress.Report($"Exported {export.Name}: {Songs(songs.Count)}, {Size(export.Bytes.Value)}.{notConverted} Download it from Tools → Export music within {Hours(keep)}.");
    }

    private static string Songs(int count) => count == 1 ? "1 song" : $"{count:N0} songs";

    private static string Hours(TimeSpan keep) => keep.TotalHours == 1 ? "an hour" : keep.TotalHours % 24 == 0 && keep.TotalHours > 24
        ? $"{keep.TotalHours / 24:0} days" : $"{keep.TotalHours:0} hours";

    internal static string Size(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.0} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0} MB",
        _ => $"{Math.Max(1, bytes / 1024):0} KB",
    };
}

/// <summary>Removes exports once they expire, and anything left in the exports folder that nothing refers to, every quarter of an hour.</summary>
public sealed class MusicExportSweeper(IServiceScopeFactory scopes, ILogger<MusicExportSweeper> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(15));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var removed = await scope.ServiceProvider.GetRequiredService<MusicExports>().SweepAsync(stoppingToken);
                if (removed > 0)
                    logger.LogInformation("Removed {Count} expired exports", removed);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.LogWarning(e, "Couldn't remove expired exports: {Reason}", e.Message);
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
