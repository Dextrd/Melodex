using Microsoft.Extensions.DependencyInjection;
using System.Text.RegularExpressions;
using Melodex.Client;

namespace Melodex.Web;

/// <summary>
/// Shows a notification when a long task ends, saying how: scans, catalogue updates, imports, exports and formatting. A scan that
/// leaves files to review says so, and goes to Review. What's queued after them on its own, such as finding lyrics,
/// doesn't pop up. Reads the running tasks when the server says tasks changed, and every few seconds while one runs.
/// </summary>
public sealed partial class TaskNotices : IDisposable
{
    private static readonly TimeSpan Busy = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan Idle = TimeSpan.FromSeconds(30);

    // The kinds that get one.
    private static readonly HashSet<string> Shown = ["library-scan", "catalogue-update", "library-format", "tools-import", "tools-export"];

    private readonly MelodexClient _api;
    private readonly Notices _notices;
    private readonly ServerEvents _events;
    private readonly Dictionary<Guid, TaskInfo> _running = [];
    private Timer? _timer;
    private bool _started, _reading;

    public TaskNotices([FromKeyedServices(PageScope.LastingKey)] MelodexClient api, Notices notices, ServerEvents events)
    {
        _api = api;
        _notices = notices;
        _events = events;
    }

    public static string KeyOf(Guid taskId) => $"task:{taskId}";

    public void EnsureStarted()
    {
        if (_started)
            return;
        _started = true;
        _events.Received += OnEvent;
        _events.EnsureStarted();
        _ = RefreshAsync();
    }

    /// <summary>A task just started here, watched at once so even a quick one gets its say.</summary>
    public void Started(TaskInfo task)
    {
        EnsureStarted();
        _running[task.Id] = task;
        Schedule(Busy);
    }

    // A running task's progress comes as "tasks" events up to four times a second: they're looked at once a second.
    private DateTime _readAt;
    private static readonly TimeSpan EventGap = TimeSpan.FromSeconds(1);

    private void OnEvent(string type)
    {
        if (type is "tasks" or "connected")
        {
            var wait = _readAt + EventGap - DateTime.UtcNow;
            if (wait <= TimeSpan.Zero)
                _ = RefreshAsync();
            else
                Schedule(wait);
        }
    }

    private async Task RefreshAsync()
    {
        if (_reading)
            return;
        _reading = true;
        _readAt = DateTime.UtcNow;
        try
        {
            var active = (await _api.ListTasksAsync(active: true)).Where(t => Shown.Contains(t.Kind)).ToList();
            foreach (var task in active.Where(t => t.State == TaskState.Running))
                _running[task.Id] = task;
            foreach (var id in _running.Keys.Except(active.Select(t => t.Id)).ToList())
            {
                _running.Remove(id);
                if (await _api.GetTaskAsync(id) is { } done)
                    Finished(done);
            }
            Schedule(_running.Count > 0 ? Busy : Idle);
        }
        catch (Exception e) when (e is HttpRequestException or MelodexApiException)
        {
            Schedule(Idle);
        }
        finally
        {
            _reading = false;
        }
    }

    private void Finished(TaskInfo task)
    {
        if (task.State == TaskState.Cancelled)
            return;
        var key = KeyOf(task.Id);
        var title = task.Title ?? task.Kind;
        var href = $"activity?open={task.Id}";
        if (task.State == TaskState.Failed)
        {
            _notices.Show(new Notice(key, NoticeKind.Task, title + " failed", task.Error, href, "attention", Failed: true));
            return;
        }
        // A scan that left files to review goes there.
        if (task.Kind == "library-scan" && ToReview().Match(task.Progress ?? "") is { Success: true } m && int.Parse(m.Groups[1].Value) > 0)
        {
            title += $": {Format.Count(int.Parse(m.Groups[1].Value), "file", "files")} to review";
            href = "review";
        }
        // An export that's made goes to where it downloads.
        else if (task.Kind == "tools-export")
        {
            title += ": ready to download";
            href = "tools/export/music";
        }
        else
            title += " done";
        _notices.Show(new Notice(key, NoticeKind.Task, title, task.Progress, href, IconOf(task.Kind)));
    }

    private static string IconOf(string kind) => kind switch
    {
        "library-scan" => "search",
        "catalogue-update" => "album",
        "library-format" => "format",
        "tools-import" => "import",
        "tools-export" => "export",
        _ => "done",
    };

    [GeneratedRegex(@"(\d+) to review")]
    private static partial Regex ToReview();

    private void Schedule(TimeSpan after)
    {
        // With events arriving, they say when to look (#373): while something runs, a look now and then in case one
        // was missed, and none otherwise.
        if (after == Busy && _events.Connected && _running.Count > 0)
            after = TimeSpan.FromMinutes(1);
        if (after == Idle && _events.Connected)
        {
            _timer?.Dispose();
            _timer = null;
            return;
        }
        _timer?.Dispose();
        _timer = new Timer(_ => _ = RefreshAsync(), null, after, Timeout.InfiniteTimeSpan);
    }

    public void Dispose()
    {
        _events.Received -= OnEvent;
        _timer?.Dispose();
    }
}
