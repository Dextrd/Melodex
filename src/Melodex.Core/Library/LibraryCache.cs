using System.Data.Common;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;
using Melodex.Client;

namespace Melodex.Core.Library;

/// <summary>
/// The library-wide views (every artist, album or track you have) compare the whole catalogue with every file, which
/// takes a while on a big library. They're kept in memory, ready to send, and marked stale by any write to library
/// data, which this watches for as a database interceptor so no write path can forget to say so.
/// </summary>
/// <remarks>
/// A stale view is recomputed when next asked for, one computation at a time, and in the background once writes pause
/// for a moment, so it's usually fresh by the time a page asks. The caller waits a moment for a computation and
/// otherwise gets the last answer, so pages load at once even during a scan and catch up on their next refresh.
/// After a view that was slow to work out, they all rest for twice as long before they're worked out again, so while an
/// import, a scan or a run of fetches keeps writing, working them out takes at most about a third of the time, rather than
/// starting again at every pause (#287). Meanwhile the last answer is sent at once. Long work in the background that
/// writes a little at a time, such as the catalogue update, holds the views while it runs, so they're worked out again at
/// most once a minute however quick they are, and once more when it's done.
/// Each answer is saved under <c>data/cache</c> too, so after a restart the last one is served at once while it's
/// worked out again, and carries an ETag, so a client that has it already isn't sent it again. When the app stops, the
/// work in the background stops too, and a save under way is finished first.
/// </remarks>
public sealed class LibraryCache(IServiceScopeFactory scopes, IOptions<MelodexOptions> options, ILogger<LibraryCache> logger)
    : DbCommandInterceptor, IAsyncDisposable, IDisposable
{
    private static readonly string[] LibraryTables =
        ["\"Artists\"", "\"Albums\"", "\"Editions\"", "\"Tracks\"", "\"EditionTracks\"", "\"Crosswalk\"", "\"LibraryFiles\"", "\"Settings\"",
         // Turning the last catalogue off or on changes whether unmatched files are listed as their tags say.
         "\"PluginInstances\""];

    /// <summary>How long a caller waits for a fresher answer before taking the last one.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(500);

    /// <summary>How long writes must pause before stale views are recomputed without being asked for.</summary>
    public static readonly TimeSpan Quiet = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan SlowView = TimeSpan.FromSeconds(1);

    /// <summary>The longest the views rest after slow ones, however slow.</summary>
    public static readonly TimeSpan LongestRest = TimeSpan.FromMinutes(2);

    /// <summary>How long the views rest after being worked out while they're held.</summary>
    public static readonly TimeSpan HeldRest = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Writes less than this apart are one stretch of work (#287): an import matching songs, fetched music being filed, a
    /// scan. Once they're this far apart, the stretch is over.
    /// </summary>
    public TimeSpan BusyGap { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// A stretch of writes longer than this is long work: the views are worked out again at most once every
    /// <see cref="HeldRest"/> while it goes on, as if it held them, and caught up with as soon as it stops.
    /// </summary>
    public TimeSpan BusyAfter { get; set; } = TimeSpan.FromSeconds(30);

    // How long the views must be left alone before their memory is handed back: longer than a held rest, so a long
    // update doesn't stop everything for a collection once a minute.
    private static readonly TimeSpan CollectAfter = TimeSpan.FromSeconds(90);

    public const string Artists = "artists";
    public const string Albums = "albums";
    public const string Tracks = "tracks";

    // Each view: what it holds, as saved, and how it's worked out.
    private static readonly Dictionary<string, (Type Type, Func<LibraryView, CancellationToken, Task<object>> Compute)> Views = new()
    {
        [Artists] = (typeof(List<LibraryArtist>), async (view, ct) => await view.GetLibraryArtistsAsync(ct)),
        [Albums] = (typeof(List<LibraryAlbum>), async (view, ct) => await view.GetLibraryAlbumsAsync(ct)),
        [Tracks] = (typeof(List<LibraryTrack>), async (view, ct) => await view.GetLibraryTracksAsync(ct)),
    };

    private long _generation;
    private long _lastWrite;

    // Until when stale views wait to be worked out again, as the last ones were slow: Environment.TickCount64.
    private long _restUntil;
    // When the stretch of writes going on began, and how long the views rest for it (#287).
    private long _streakStart;
    private long _busyUntil;
    private int _warming;
    private int _refreshing;
    private int _holds;
    private long _collections;
    private Task _warmingStale = Task.CompletedTask;
    private readonly CancellationTokenSource _stopping = new();

    // Working out a view reads much of the catalogue into memory for a moment: one at a time, so they don't all hold
    // theirs at once.
    private readonly SemaphoreSlim _computing = new(1, 1);
    private readonly Dictionary<string, Entry> _entries = Views.Keys.ToDictionary(k => k, k => new Entry(k));

    private sealed class Entry(string name)
    {
        public readonly string Name = name;
        public readonly Lock Gate = new();
        public object? Value;
        public byte[]? Json;
        public string? ETag;
        public long Generation = -1;
        public Task? Refresh;
        // Worked out since starting: the first time takes longer, as the code is new to the runtime, so it isn't rested after.
        public bool WorkedOut;
    }

    /// <summary>A view as the API sends it.</summary>
    /// <param name="ETag">Quoted, from the content, so it's the same for the same answer even after a restart.</param>
    public sealed record Answer(object Value, byte[] Json, string ETag);

    private string Folder => Path.Combine(options.Value.DataPath, "cache");

    /// <summary>Whether a view has yet to be worked out since starting, with none saved from before to show meanwhile.</summary>
    public bool Preparing => _entries.Values.Any(e => Volatile.Read(ref e.Value) is null);

    public async Task<IReadOnlyList<LibraryArtist>> GetArtistsAsync(CancellationToken ct) => (List<LibraryArtist>)(await GetAsync(Artists, ct)).Value;

    public async Task<IReadOnlyList<LibraryAlbum>> GetAlbumsAsync(CancellationToken ct) => (List<LibraryAlbum>)(await GetAsync(Albums, ct)).Value;

    public async Task<IReadOnlyList<LibraryTrack>> GetTracksAsync(CancellationToken ct) => (List<LibraryTrack>)(await GetAsync(Tracks, ct)).Value;

    /// <summary>
    /// Sends a view, or 304 Not Modified when the client's copy (by If-None-Match) is current. A client that already
    /// has the last answer is told so at once, even while a fresher one is being worked out (#375): it hears when that's
    /// ready from <see cref="Refreshed"/>, so it needn't wait for it.
    /// </summary>
    public async Task<IResult> SendAsync(string view, HttpContext http, CancellationToken ct)
    {
        var known = http.Request.GetTypedHeaders().IfNoneMatch.Select(tag => tag.Tag.ToString()).ToHashSet();
        var answer = await GetAsync(view, ct, known);
        http.Response.Headers.ETag = answer.ETag;
        http.Response.Headers.CacheControl = "no-cache";
        return http.Request.GetTypedHeaders().IfNoneMatch.Any(tag => tag.Tag == answer.ETag)
            ? Results.StatusCode(StatusCodes.Status304NotModified)
            : Results.Bytes(answer.Json, "application/json; charset=utf-8");
    }

    /// <summary>
    /// Takes up the views saved before the last stop, then works out every view in the background, all at once, so the
    /// Library page has them from the start. The saved ones are read before this returns.
    /// </summary>
    public Task WarmAsync(CancellationToken ct)
    {
        foreach (var entry in _entries.Values)
            LoadSaved(entry);
        return Task.WhenAll(_entries.Keys.Select(async view =>
        {
            try
            {
                await GetAsync(view, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // Logged by the refresh; the first page to ask tries again.
            }
        }));
    }

    private void LoadSaved(Entry entry)
    {
        var path = Path.Combine(Folder, entry.Name + ".json");
        try
        {
            if (!File.Exists(path))
                return;
            var json = File.ReadAllBytes(path);
            var value = JsonSerializer.Deserialize(json, Views[entry.Name].Type, MelodexJson.Options);
            if (value is null)
                return;
            lock (entry.Gate)
            {
                // Stale, so it's worked out again, but there to show meanwhile.
                entry.Value ??= value;
                entry.Json ??= json;
                entry.ETag ??= TagOf(json);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            logger.LogWarning("Couldn't read the library's saved {View}, so it's worked out afresh: {Message}", entry.Name, e.Message);
        }
    }

    private async Task SaveAsync(Entry entry, byte[] json)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var path = Path.Combine(Folder, entry.Name + ".json");
            var temporary = path + ".new";
            await File.WriteAllBytesAsync(temporary, json);
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("Couldn't save the library's {View}, so it's worked out afresh after a restart: {Message}", entry.Name, e.Message);
        }
    }

    private static string TagOf(byte[] json) => $"\"{Convert.ToHexStringLower(SHA256.HashData(json).AsSpan(0, 12))}\"";

    /// <summary>Raised after library data is written, as views are marked stale. Handlers must return quickly.</summary>
    public event Action? Changed;

    /// <summary>
    /// Raised once a view has been worked out again and differs from the last answer, so a client that was sent the
    /// last one can ask again (#375). Handlers must return quickly.
    /// </summary>
    public event Action? Refreshed;

    /// <summary>Marks every view stale.</summary>
    public void Invalidate()
    {
        Interlocked.Increment(ref _generation);
        var now = Environment.TickCount64;
        if (now - Interlocked.Exchange(ref _lastWrite, now) > (long)BusyGap.TotalMilliseconds)
            Interlocked.Exchange(ref _streakStart, now);
        Changed?.Invoke();
        if (Interlocked.Exchange(ref _warming, 1) == 0)
            _warmingStale = WarmStaleAsync();
    }

    private bool Resting => Environment.TickCount64 < Interlocked.Read(ref _restUntil) || BusyRest(Environment.TickCount64) > 0;

    // Whether long work is writing: writes have kept coming, none far apart, for longer than BusyAfter.
    private bool Busy(long now)
    {
        var last = Interlocked.Read(ref _lastWrite);
        return now - last < (long)BusyGap.TotalMilliseconds && last - Interlocked.Read(ref _streakStart) >= (long)BusyAfter.TotalMilliseconds;
    }

    // How much longer the views rest for long work writing: none once it's stopped, so they catch up then.
    private long BusyRest(long now)
    {
        if (!Busy(now))
            return 0;
        var stops = Interlocked.Read(ref _lastWrite) + (long)BusyGap.TotalMilliseconds;
        return Math.Max(0, Math.Min(Interlocked.Read(ref _busyUntil), stops) - now);
    }

    /// <summary>
    /// Holds the views while long work in the background writes a little at a time: until it's released, they're worked
    /// out again at most once a minute, rather than at every pause in its writes. Once the last hold is released, stale
    /// views are worked out straight away.
    /// </summary>
    public IDisposable Hold()
    {
        Interlocked.Increment(ref _holds);
        return new Holding(this);
    }

    private sealed class Holding(LibraryCache cache) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
                cache.Release();
        }
    }

    private void Release()
    {
        if (Interlocked.Decrement(ref _holds) > 0 || _stopping.IsCancellationRequested)
            return;
        Interlocked.Exchange(ref _restUntil, Environment.TickCount64);
        var generation = Interlocked.Read(ref _generation);
        var stale = _entries.Values.Any(e =>
        {
            lock (e.Gate)
                return e.Value is not null && e.Generation != generation;
        });
        if (stale && Interlocked.Exchange(ref _warming, 1) == 0)
            _warmingStale = WarmStaleAsync();
    }

    // Rests the views for at least this long from now.
    private void RestAtLeast(TimeSpan rest)
    {
        while (true)
        {
            var current = Interlocked.Read(ref _restUntil);
            var until = Math.Max(current, Environment.TickCount64 + (long)rest.TotalMilliseconds);
            if (until == current || Interlocked.CompareExchange(ref _restUntil, until, current) == current)
                return;
        }
    }

    // Once writes pause, and the views have rested after slow ones, recomputes the stale views.
    private async Task WarmStaleAsync()
    {
        try
        {
            long wait;
            while ((wait = Math.Max(Math.Max((long)Quiet.TotalMilliseconds - (Environment.TickCount64 - Interlocked.Read(ref _lastWrite)),
                       Interlocked.Read(ref _restUntil) - Environment.TickCount64), BusyRest(Environment.TickCount64))) > 0)
                await Task.Delay(TimeSpan.FromMilliseconds(wait), _stopping.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        finally
        {
            Interlocked.Exchange(ref _warming, 0);
        }
        foreach (var entry in _entries.Values)
        {
            Task? refresh;
            lock (entry.Gate)
            {
                if (entry.Generation == Interlocked.Read(ref _generation))
                    continue;
                refresh = entry.Refresh ??= RefreshAsync(entry);
            }
            try
            {
                await refresh;
            }
            catch (Exception)
            {
                // Logged by the refresh; the next caller tries again.
            }
        }
    }

    /// <summary>Waits until every view has been worked out from the library as it now is.</summary>
    public async Task SettleAsync(CancellationToken ct)
    {
        while (true)
        {
            var stale = false;
            foreach (var entry in _entries.Values)
            {
                Task refresh;
                lock (entry.Gate)
                {
                    if (entry.Value is not null && entry.Generation == Interlocked.Read(ref _generation))
                        continue;
                    refresh = entry.Refresh ??= RefreshAsync(entry);
                }
                stale = true;
                await refresh.WaitAsync(ct);
            }
            if (!stale)
                return;
        }
    }

    private async Task<Answer> GetAsync(string view, CancellationToken ct, IReadOnlySet<string>? known = null)
    {
        var entry = _entries[view];
        Task refresh;
        lock (entry.Gate)
        {
            // Resting, the last answer is sent as it is: it's worked out again once the rest is over. Nor does a client
            // that has the last answer wait: it's told when a fresher one is ready.
            if (entry.Value is not null && (entry.Generation == Interlocked.Read(ref _generation) || Resting && entry.Refresh is null))
                return new Answer(entry.Value, entry.Json!, entry.ETag!);
            if (entry.Value is not null && known is not null && known.Contains(entry.ETag!))
            {
                if (!Resting)
                    entry.Refresh ??= RefreshAsync(entry);
                return new Answer(entry.Value, entry.Json!, entry.ETag!);
            }
            refresh = entry.Refresh ??= RefreshAsync(entry);
        }

        if (Volatile.Read(ref entry.Value) is null)
            await refresh.WaitAsync(ct);
        else
            await Task.WhenAny(refresh, Task.Delay(Patience, ct));
        ct.ThrowIfCancellationRequested();
        lock (entry.Gate)
            return new Answer(entry.Value!, entry.Json!, entry.ETag!);
    }

    private async Task RefreshAsync(Entry entry)
    {
        await Task.Yield();
        Interlocked.Increment(ref _refreshing);
        try
        {
            await _computing.WaitAsync(_stopping.Token);
            long generation;
            object value;
            byte[] json;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                // Read before computing, so a write while it runs leaves the answer stale.
                generation = Interlocked.Read(ref _generation);
                using var scope = scopes.CreateScope();
                value = await Views[entry.Name].Compute(scope.ServiceProvider.GetRequiredService<LibraryView>(), _stopping.Token);
                json = JsonSerializer.SerializeToUtf8Bytes(value, Views[entry.Name].Type, MelodexJson.Options);
            }
            finally
            {
                _computing.Release();
            }
            var tag = TagOf(json);
            var took = watch.Elapsed;
            if (took > SlowView)
            {
                bool first;
                lock (entry.Gate)
                    first = !entry.WorkedOut;
                var rest = first ? TimeSpan.Zero : Rest(took);
                if (rest > TimeSpan.Zero)
                    logger.LogInformation("Working out the library's {View} took {Seconds:0.0} s, so it waits at least {Rest:0} s before the next time",
                        entry.Name, took.TotalSeconds, rest.TotalSeconds);
                else
                    logger.LogInformation("Working out the library's {View} took {Seconds:0.0} s", entry.Name, took.TotalSeconds);
            }
            if (Volatile.Read(ref _holds) > 0)
                RestAtLeast(HeldRest);
            // Long work writing, and nothing holding: as if it held them, until it stops (#287).
            else if (Busy(Environment.TickCount64))
            {
                var before = Interlocked.Exchange(ref _busyUntil, Environment.TickCount64 + (long)HeldRest.TotalMilliseconds);
                if (before < Interlocked.Read(ref _streakStart))
                    logger.LogInformation("The library keeps changing, so its lists are worked out again at most once a minute until it stops");
            }
            bool changed;
            lock (entry.Gate)
            {
                changed = entry.ETag != tag;
                entry.Value = value;
                entry.Json = json;
                entry.ETag = tag;
                entry.Generation = generation;
                entry.WorkedOut = true;
            }
            if (changed && !_stopping.IsCancellationRequested)
            {
                Refreshed?.Invoke();
                await SaveAsync(entry, json);
            }
        }
        catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Couldn't work out the library view: {Message}", e.Message);
            throw;
        }
        finally
        {
            lock (entry.Gate)
                entry.Refresh = null;
            // What was read to work the views out is let go, and its memory handed back rather than kept for the next time,
            // once they've been left alone for a while: handing it back stops everything for a moment, so not after each
            // one while writes keep coming.
            if (Interlocked.Decrement(ref _refreshing) == 0)
                _ = CollectWhenLeftAloneAsync(Interlocked.Increment(ref _collections));
        }
    }

    // After a slow view, the views rest twice as long as it took, on top of any rest still to come from the others worked
    // out with it, up to the longest rest from now. Returns how long they now rest for.
    private TimeSpan Rest(TimeSpan took)
    {
        while (true)
        {
            var now = Environment.TickCount64;
            var current = Interlocked.Read(ref _restUntil);
            var until = Math.Min(Math.Max(current, now) + 2 * (long)took.TotalMilliseconds, now + (long)LongestRest.TotalMilliseconds);
            if (Interlocked.CompareExchange(ref _restUntil, until, current) == current)
                return TimeSpan.FromMilliseconds(until - now);
        }
    }

    private async Task CollectWhenLeftAloneAsync(long collection)
    {
        try
        {
            await Task.Delay(CollectAfter, _stopping.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        if (Interlocked.Read(ref _collections) == collection && Volatile.Read(ref _refreshing) == 0)
            GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
    }

    /// <summary>Stops working views out in the background, once a save under way is finished.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_stopping.IsCancellationRequested)
            return;
        await _stopping.CancelAsync();
        Task?[] running = [_warmingStale, .. _entries.Values.Select(e => { lock (e.Gate) return e.Refresh; })];
        try
        {
            await Task.WhenAll(running.OfType<Task>());
        }
        catch (Exception)
        {
            // Stopped, or failed and logged; either way nothing is left writing.
        }
    }

    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();

    // ---- Watching for writes ----

    private void Saw(DbCommand command)
    {
        // A command can hold several statements, so look for a write anywhere in it.
        var sql = command.CommandText;
        if (!(sql.Contains("INSERT INTO", StringComparison.Ordinal) || sql.Contains("UPDATE ", StringComparison.Ordinal)
              || sql.Contains("DELETE FROM", StringComparison.Ordinal)))
            return;
        foreach (var table in LibraryTables)
        {
            if (sql.Contains(table, StringComparison.Ordinal))
            {
                Invalidate();
                return;
            }
        }
    }

    public override int NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result)
    {
        Saw(command);
        return result;
    }

    public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken ct = default)
    {
        Saw(command);
        return ValueTask.FromResult(result);
    }

    // SaveChanges sends inserts and updates as readers, to read generated values back.
    public override DbDataReader ReaderExecuted(DbCommand command, CommandExecutedEventData eventData, DbDataReader result)
    {
        Saw(command);
        return result;
    }

    public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData, DbDataReader result,
        CancellationToken ct = default)
    {
        Saw(command);
        return ValueTask.FromResult(result);
    }
}
