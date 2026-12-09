using Melodex.Core.Data;
using Melodex.Core.Library;
using Melodex.Core.Tasks;

namespace Melodex.Core.Listening;

/// <summary>
/// Looks up similar music ahead of time (#250), so album, artist and song pages needn't wait on the discovery plugins:
/// artists like each library artist and their genres, and songs like a few of each album's songs. Those whose answers
/// are oldest go first, then those never looked up, one after another until all have been or its schedule's window
/// closes; the rest wait for the next window. The plugins are asked behind what people are waiting on, within their
/// rate limits.
/// </summary>
public sealed class SimilarMusicTask(DiscoveryService discovery, SettingsService settings, MelodexDbContext db) : ITaskHandler
{
    public const string TaskKind = "similar-music";
    public const string Title = "Looking up similar music";

    // How often, in artists and songs, it checks whether its window has closed.
    private const int CheckEvery = 10;

    public string Kind => TaskKind;

    public async Task RunAsync(BackgroundTask task, IProgress<string> progress, CancellationToken ct)
    {
        var due = await discovery.DueAheadAsync(ct);
        if (due.Count == 0)
        {
            progress.Report(await discovery.HasPluginsAsync(ct) ? "Everything's been looked up lately" : "No discovery plugins are on");
            return;
        }
        progress.Report($"Looking up similar music: 0 of {due.Count}");
        var done = 0;
        DateTime? closes = null;
        foreach (var subject in due)
        {
            ct.ThrowIfCancellationRequested();
            if (done % CheckEvery == 0)
            {
                closes ??= await ClosesAsync(task.Id, ct);
                if (DateTime.UtcNow >= closes)
                    break;
            }
            db.ChangeTracker.Clear();
            await discovery.LookUpAheadAsync(subject, ct);
            done++;
            if (done % 5 == 0)
                progress.Report($"Looking up similar music: {done} of {due.Count}");
        }
        var left = due.Count - done;
        progress.Report($"Looked up similar music for {LibraryMatcher.Plural(done, "artist or song", "artists and songs")}"
                        + (left > 0 ? $"; {left} more when the window next opens" : ""));
    }

    // When the window of the scheduled run that started it closes; none when it wasn't started by one.
    private async Task<DateTime?> ClosesAsync(Guid taskId, CancellationToken ct) =>
        (await settings.GetScheduleRunsAsync(ct)).Current is { } run && run.Steps.Any(s => s.TaskId == taskId) ? run.Closes : null;
}
