using Melodex.Core.Data;
using Melodex.Core.Library;
using Melodex.Core.Tasks;

namespace Melodex.Core.Listening;

/// <summary>
/// Looks up similar music ahead of time (#250), so album, artist and song pages needn't wait on the discovery plugins:
/// artists like each library artist and their genres, and songs like a few of each album's songs. Old answers go first,
/// then those never looked up, up to <see cref="DiscoveryService.AheadPerRun"/> a run, so a big library is worked
/// through over several. The plugins are asked behind what people are waiting on, within their rate limits.
/// </summary>
public sealed class SimilarMusicTask(DiscoveryService discovery, MelodexDbContext db) : ITaskHandler
{
    public const string TaskKind = "similar-music";
    public const string Title = "Looking up similar music";

    public string Kind => TaskKind;

    public async Task RunAsync(BackgroundTask task, IProgress<string> progress, CancellationToken ct)
    {
        var (due, wanting) = await discovery.DueAheadAsync(DiscoveryService.AheadPerRun, ct);
        if (due.Count == 0)
        {
            progress.Report(wanting == 0 && !await discovery.HasPluginsAsync(ct) ? "No discovery plugins are on" : "Everything's been looked up lately");
            return;
        }
        progress.Report($"Looking up similar music: 0 of {due.Count}");
        var done = 0;
        foreach (var subject in due)
        {
            ct.ThrowIfCancellationRequested();
            db.ChangeTracker.Clear();
            await discovery.LookUpAheadAsync(subject, ct);
            done++;
            if (done % 5 == 0 || done == due.Count)
                progress.Report($"Looking up similar music: {done} of {due.Count}");
        }
        var left = wanting - done;
        progress.Report($"Looked up similar music for {LibraryMatcher.Plural(done, "artist or song", "artists and songs")}"
                        + (left > 0 ? $"; {left} more next time" : ""));
    }
}
