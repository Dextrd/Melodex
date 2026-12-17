using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Melodex.Core.Data;

namespace Melodex.Core.Diagnostics;

/// <summary>
/// Notes in the log how the server is doing, so a stall leaves its cause behind: its memory, threads, time paused for
/// garbage collection and the database's size. Every ten minutes, and at once, at most once a minute, when the server
/// falls behind: a check due every ten seconds runs late, or a small read from the database is slow.
/// </summary>
public sealed class ServerHealth(IServiceScopeFactory scopes, ILogger<ServerHealth> logger) : BackgroundService
{
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ReportEvery = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan Behind = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan WarnAtMostEvery = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var database = DatabaseFile();
        long reported = Stopwatch.GetTimestamp(), warned = 0, since = Stopwatch.GetTimestamp();
        var pausedBefore = GC.GetTotalPauseDuration();
        while (!stoppingToken.IsCancellationRequested)
        {
            var started = Stopwatch.GetTimestamp();
            TimeSpan late, read;
            try
            {
                await Task.Delay(Every, stoppingToken);
                late = Stopwatch.GetElapsedTime(started) - Every;
                read = await TimeReadAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception e)
            {
                logger.LogWarning(e, "Couldn't read from the database to see how the server is doing: {Message}", e.Message);
                continue;
            }

            var behind = (late > Behind || read > Behind) && (warned == 0 || Stopwatch.GetElapsedTime(warned) >= WarnAtMostEvery);
            if (!behind && Stopwatch.GetElapsedTime(reported) < ReportEvery)
                continue;

            var paused = GC.GetTotalPauseDuration();
            var state = Describe(paused - pausedBefore, Stopwatch.GetElapsedTime(since), database);
            pausedBefore = paused;
            since = Stopwatch.GetTimestamp();
            if (behind)
            {
                warned = since;
                logger.LogWarning("The server fell behind: a check due every 10 s ran {Late:0.0} s late, and a small read from the database took {Read:0.0} s. {State}",
                    Math.Max(0, late.TotalSeconds), read.TotalSeconds, state);
            }
            else
            {
                reported = since;
                logger.LogInformation("How the server is doing: {State}", state);
            }
        }
    }

    private string? DatabaseFile()
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
            var source = db.Database.GetDbConnection().DataSource;
            return string.IsNullOrEmpty(source) || !File.Exists(source) ? null : source;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private async Task<TimeSpan> TimeReadAsync(CancellationToken ct)
    {
        var watch = Stopwatch.StartNew();
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
        await db.Settings.AsNoTracking().AnyAsync(ct);
        return watch.Elapsed;
    }

    private static string Describe(TimeSpan paused, TimeSpan over, string? database)
    {
        ThreadPool.GetAvailableThreads(out var available, out _);
        ThreadPool.GetMaxThreads(out var most, out _);
        var text = $"it uses {Megabytes(Environment.WorkingSet)} of memory, {Megabytes(GC.GetTotalMemory(false))} of it for its own data; "
                   + $"{Count(most - available, "thread is", "threads are")} busy and {Count(ThreadPool.PendingWorkItemCount, "job waits", "jobs wait")} for one; "
                   + $"it paused for garbage collection for {paused.TotalSeconds:0.0} s of the last {Minutes(over)}";
        if (database is not null)
        {
            var wal = new FileInfo(database + "-wal");
            text += $"; the database is {Megabytes(new FileInfo(database).Length)}, with {Megabytes(wal.Exists ? wal.Length : 0)} in its write-ahead log";
        }
        return text + ".";
    }

    private static string Count(long n, string one, string many) => $"{n} {(n == 1 ? one : many)}";

    private static string Megabytes(long bytes) => $"{bytes / (1024.0 * 1024):0} MB";

    private static string Minutes(TimeSpan span) =>
        span.TotalMinutes >= 1.5 ? $"{span.TotalMinutes:0} minutes" : $"{span.TotalSeconds:0} seconds";
}
