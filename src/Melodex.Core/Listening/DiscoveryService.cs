using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Melodex.Client;
using Melodex.Contracts.Catalogue;
using Melodex.Contracts.Plugins;
using Melodex.Contracts.Plugins.Discovery;
using Melodex.Core.Catalogue;
using Melodex.Core.Data;
using Melodex.Core.Library;
using Melodex.Core.Plugins;

namespace Melodex.Core.Listening;

/// <summary>
/// Music related to what someone plays (#3): similar artists and songs, and recommendations, from the discovery plugins
/// in the user's order. Each plugin's scores are scaled to its best, weighted by its place in the order, and added up for
/// what several find, so what they agree on comes first. What they find is matched to the catalogue by its IDs, else by
/// name when that's clear; an artist with a MusicBrainz ID the catalogue hasn't seen yet is added to it, as a search would.
/// </summary>
public sealed class DiscoveryService(MelodexDbContext db, DiscoveryPlugins plugins, CatalogueService catalogue, IServiceScopeFactory scopes,
    DiscoveryStore store, SettingsService settings, ILogger<DiscoveryService> logger)
{
    /// <summary>
    /// How long a plugin's similar artists and songs, and genres, are kept in memory, in front of those kept in the
    /// database (<see cref="DiscoveryStore"/>).
    /// </summary>
    public static readonly TimeSpan SimilarFor = TimeSpan.FromDays(1);

    /// <summary>How long a plugin's recommendations for someone are kept; services remake them about daily.</summary>
    public static readonly TimeSpan RecommendedFor = TimeSpan.FromHours(6);


    /// <summary>The most a list can be.</summary>
    public const int MaxTake = 100;

    /// <summary>How long a plugin is waited for: one that's slow is left out, so the others' answers aren't kept waiting.</summary>
    public static TimeSpan PluginWait { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>
    /// How long work in the background, such as making mixes ahead or the genres task, waits on a plugin: no one is
    /// waiting on it, so a slow one isn't left out (#292).
    /// </summary>
    public static TimeSpan BackgroundWait { get; set; } = DiscoveryStore.RefreshWait;

    /// <summary>
    /// How long, after a plugin runs past someone's wait, the same thing isn't waited on again: its answer is still
    /// coming, and kept when it does, so the next page doesn't wait the whole time again moments later (#292).
    /// </summary>
    public static TimeSpan SlowFor { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Set by work in the background that asks, so it waits <see cref="BackgroundWait"/> rather than <see cref="PluginWait"/>.</summary>
    public static readonly AsyncLocal<bool> InBackground = new();

    // What ran past someone's wait, by what was asked: until when it isn't waited on again, and its answer, still coming.
    private static readonly ConcurrentDictionary<string, (DateTime Until, Task<object> Answer)> Late = new();

    /// <summary>How far back what someone has played counts toward what they're recommended.</summary>
    public static readonly TimeSpan Lately = TimeSpan.FromDays(90);

    /// <summary>How long the same failure from a plugin is logged only once, so one that keeps failing doesn't fill the log.</summary>
    public static readonly TimeSpan SameFailureLoggedOnceFor = TimeSpan.FromHours(1);

    // When each plugin's failure was last logged as a warning, by its instance and message.
    private static readonly ConcurrentDictionary<(Guid Instance, string Message), DateTime> FailuresLogged = new();

    private const int Seeds = 10;

    // How many genres are asked for.
    private const int GenresAsked = 10;

    // How many of an album's songs to look for songs like, and how much an album of an artist like its artist counts
    // against one songs like its songs come from.
    private const int AlbumSeeds = 3;
    private const double ArtistsAlbums = 0.5;
    private const int PerArtist = 2;

    public async Task<DiscoveryStatus> StatusAsync(CancellationToken ct)
    {
        var manifests = (await plugins.GetAsync(ct)).Select(p => p.Manifest).ToList();
        bool Has(string capability) => manifests.Any(m => m.Capabilities.Contains(capability));
        return new DiscoveryStatus(Has(DiscoveryCapabilities.SimilarArtists), Has(DiscoveryCapabilities.SimilarRecordings),
            Has(DiscoveryCapabilities.Recommendations));
    }

    /// <summary>
    /// An artist's genres from the plugins (#5), the most fitting first, scored from 0 to 1 as their answers are combined;
    /// none when no plugin knows any.
    /// </summary>
    public async Task<IReadOnlyList<(string Name, double Score)>> ArtistGenresAsync(Guid artistId, CancellationToken ct)
    {
        var query = await ArtistOfAsync(artistId, ct);
        var answers = await AskAsync(DiscoveryCapabilities.ArtistGenres, $"genres|{artistId}", SimilarFor, GenresAsked,
            (plugin, count, ct2) => plugin.ArtistGenresAsync(query, count, ct2), ct);
        return Combine(answers, g => g.Score, g => [g.Name.ToLowerInvariant()]).Select(g => (g.Best.Name.ToLowerInvariant(), g.Score)).ToList();
    }

    /// <summary>Artists like this one, closest first; null when there's no such artist.</summary>
    public async Task<IReadOnlyList<SimilarArtist>?> SimilarArtistsAsync(Guid artistId, int take, CancellationToken ct)
    {
        if (await db.Artists.AsNoTracking().FirstOrDefaultAsync(a => a.Id == artistId, ct) is not { } artist)
            return null;
        take = Math.Clamp(take, 1, MaxTake);
        var query = new DiscoveryArtist(artist.Name, await catalogue.ProviderIdsAsync(EntityKind.Artist, artistId, ct));
        // A few more than asked for, as the artist themselves, or one they're matched to, is left out.
        var answers = await AskAsync(DiscoveryCapabilities.SimilarArtists, $"artist|{artistId}", SimilarFor, take + 5,
            (plugin, count, ct2) => plugin.SimilarArtistsAsync(query, count, ct2), ct);
        var combined = Combine(answers, a => a.Score, a => Keys(a.Ids, ArtistKey(a.Name)));

        var found = new List<SimilarArtist>();
        foreach (var (best, score, from) in combined)
        {
            if (found.Count == take)
                break;
            var id = await MatchArtistAsync(best.Name, best.Ids, best.Disambiguation, ct);
            if (id == artistId || ArtistKey(best.Name) == ArtistKey(artist.Name) && id is null || id is not null && found.Any(f => f.Id == id))
                continue;
            found.Add(new SimilarArtist(id, best.Name, best.Disambiguation, false, id is { } known ? LibraryView.ArtistImageUrl(known) : null, score, from));
        }
        await db.SaveChangesAsync(ct);
        return await WithLibraryAsync(found, ct);
    }

    /// <summary>Songs like this one, closest first; null when there's no such song.</summary>
    public async Task<IReadOnlyList<DiscoveredSong>?> SimilarSongsAsync(Guid trackId, int take, CancellationToken ct)
    {
        if (await db.Tracks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == trackId, ct) is not { } track)
            return null;
        take = Math.Clamp(take, 1, MaxTake);
        var query = new DiscoveryRecording(track.Title, track.ArtistCredit, await catalogue.ProviderIdsAsync(EntityKind.Track, trackId, ct),
            [await ArtistOfAsync(track.ArtistId, ct)], track.Duration);
        var answers = await AskAsync(DiscoveryCapabilities.SimilarRecordings, $"track|{trackId}", SimilarFor, Ask(take),
            (plugin, count, ct2) => plugin.SimilarRecordingsAsync(query, count, ct2), ct);
        return await SongsAsync(answers, take, [trackId], ct);
    }

    /// <summary>
    /// Albums like this one (#226), closest first, as album IDs with how close and which plugins led to them; null when
    /// there's no such album. No plugin finds albums, so they're found through what they do find: the albums songs like a
    /// few of its songs come from, and albums by artists like its artist, a little less. The album and its artist's
    /// other albums are left out.
    /// </summary>
    public async Task<IReadOnlyList<(Guid AlbumId, double Score, IReadOnlyList<string> From)>?> SimilarAlbumsAsync(Guid albumId, int take, CancellationToken ct)
    {
        if (await db.Albums.AsNoTracking().FirstOrDefaultAsync(a => a.Id == albumId, ct) is not { } album)
            return null;
        take = Math.Clamp(take, 1, MaxTake);
        var seeds = await SeedsAsync(albumId, ct);

        // Each asked in a scope of its own, at once, so the plugins are waited on once rather than for each song in turn.
        async Task<TResult> InScopeAsync<TResult>(Func<DiscoveryService, Task<TResult>> ask)
        {
            await using var scope = scopes.CreateAsyncScope();
            return await ask(scope.ServiceProvider.GetRequiredService<DiscoveryService>());
        }
        var songs = seeds.Select(t => InScopeAsync(s => s.SimilarSongsAsync(t, 30, ct))).ToList();
        var artists = InScopeAsync(s => s.SimilarArtistsAsync(album.ArtistId, 10, ct));
        await Task.WhenAll([.. songs, artists]);

        var found = new Dictionary<Guid, (double Score, HashSet<string> From)>();
        void Add(Guid id, double score, IEnumerable<string> from)
        {
            var (was, by) = found.TryGetValue(id, out var known) ? known : (0, new HashSet<string>());
            by.UnionWith(from);
            found[id] = (was + score, by);
        }
        foreach (var song in songs.SelectMany(s => s.Result ?? []))
            if (song.AlbumId is { } id)
                Add(id, song.Score, song.From);
        // Two albums of each artist like it: those you have first, then their earliest.
        foreach (var artist in (artists.Result ?? []).Where(a => a.Id is not null))
        {
            var theirs = await db.Albums.AsNoTracking().Where(a => a.ArtistId == artist.Id && a.Type == AlbumType.Album && !a.Ignored)
                .Select(a => new { a.Id, a.SecondaryTypes, a.FirstReleaseDate, Owned = a.Editions.Any(e => db.LibraryFiles.Any(f => f.EditionId == e.Id)) })
                .ToListAsync(ct);
            foreach (var their in theirs.Where(a => a.SecondaryTypes.Count == 0).OrderBy(a => a.Owned ? 0 : 1).ThenBy(a => a.FirstReleaseDate ?? "9999").Take(2))
                Add(their.Id, ArtistsAlbums * artist.Score, artist.From);
        }

        // Only albums proper, not live recordings, compilations and the like a song also turns up on; none of its artist's,
        // and no more than two of any one artist, so one artist like it doesn't fill the row.
        var ids = found.Keys.ToList();
        var albums = (await db.Albums.AsNoTracking().Where(a => ids.Contains(a.Id) && a.ArtistId != album.ArtistId && a.Type == AlbumType.Album && !a.Ignored)
            .Select(a => new { a.Id, a.ArtistId, a.SecondaryTypes }).ToListAsync(ct)).Where(a => a.SecondaryTypes.Count == 0).ToDictionary(a => a.Id, a => a.ArtistId);
        var ranked = found.Where(f => albums.ContainsKey(f.Key)).OrderByDescending(f => f.Value.Score)
            .GroupBy(f => albums[f.Key]).SelectMany(g => g.Take(PerArtist)).OrderByDescending(f => f.Value.Score).Take(take).ToList();
        var best = ranked.Count > 0 ? ranked[0].Value.Score : 1;
        return ranked.Select(f => (f.Key, f.Value.Score / best, (IReadOnlyList<string>)f.Value.From.ToList())).ToList();
    }

    // A few of an album's songs to find songs like: those you have first, then in the order they come.
    private async Task<List<Guid>> SeedsAsync(Guid albumId, CancellationToken ct)
    {
        var tracks = await db.EditionTracks.AsNoTracking().Where(et => et.Edition.AlbumId == albumId)
            .OrderBy(et => et.Disc).ThenBy(et => et.Position).Select(et => et.TrackId).Distinct().ToListAsync(ct);
        var owned = (await db.LibraryFiles.Where(f => f.TrackId != null && tracks.Contains(f.TrackId.Value)).Select(f => f.TrackId!.Value).ToListAsync(ct))
            .ToHashSet();
        return tracks.OrderBy(t => owned.Contains(t) ? 0 : 1).Take(AlbumSeeds).ToList();
    }

    // ---- Looking up ahead (#250) ----

    private TimeSpan? _refreshAfter;

    /// <summary>How old an answer is before it's looked up again, as the schedule's settings say.</summary>
    public async Task<TimeSpan> RefreshAfterAsync(CancellationToken ct) =>
        _refreshAfter ??= TimeSpan.FromDays(Math.Clamp((await settings.GetScheduleAsync(ct)).SimilarMusicDays, 1, ScheduleSettings.MostSimilarMusicDays));

    /// <summary>Whether any discovery plugin is on.</summary>
    public async Task<bool> HasPluginsAsync(CancellationToken ct) => (await plugins.GetAsync(ct)).Count > 0;

    /// <summary>An artist or song to look up ahead: what's asked for (one of <see cref="DiscoveryCapabilities"/>), and about which.</summary>
    public sealed record AheadSubject(string Capability, Guid Id);

    /// <summary>
    /// What to look up ahead, so pages needn't wait on the plugins: the library's artists, for artists like them and
    /// their genres, and a few songs of each album you have, for songs like them, as an album's similar albums are found
    /// from. Those whose answers are old come first, the oldest first, then those with none.
    /// </summary>
    public async Task<IReadOnlyList<AheadSubject>> DueAheadAsync(CancellationToken ct)
    {
        var asking = await plugins.GetAsync(ct);
        if (asking.Count == 0)
            return [];
        var refreshAfter = await RefreshAfterAsync(ct);
        var artists = await db.Artists.AsNoTracking().Where(a => a.InLibrary).OrderBy(a => a.Name).Select(a => a.Id).ToListAsync(ct);
        var subjects = artists.SelectMany(a => new[] { new AheadSubject(DiscoveryCapabilities.SimilarArtists, a), new AheadSubject(DiscoveryCapabilities.ArtistGenres, a) })
            .ToList();
        subjects.AddRange((await LibrarySeedsAsync(ct)).Select(t => new AheadSubject(DiscoveryCapabilities.SimilarRecordings, t)));

        var answers = (await db.DiscoveryAnswers.AsNoTracking().Select(a => new { a.PluginInstanceId, a.Capability, a.Subject, a.SettingsHash, a.AnsweredAt })
                .ToListAsync(ct))
            .ToDictionary(a => (a.PluginInstanceId, a.Capability, a.Subject));
        var stale = new List<(AheadSubject Subject, DateTime Oldest)>();
        var missing = new List<AheadSubject>();
        var now = DateTime.UtcNow;
        foreach (var subject in subjects)
        {
            DateTime? oldest = null;
            var none = false;
            foreach (var (instance, _, manifest) in asking.Where(p => p.Manifest.Capabilities.Contains(subject.Capability)))
            {
                if (!answers.TryGetValue((instance.Id, subject.Capability, SubjectOf(subject)), out var answer)
                    || answer.SettingsHash != DiscoveryStore.HashOf(instance.SettingsJson))
                    none = true;
                else if (now - answer.AnsweredAt >= refreshAfter && (oldest is null || answer.AnsweredAt < oldest))
                    oldest = answer.AnsweredAt;
            }
            if (oldest is { } when)
                stale.Add((subject, when));
            else if (none)
                missing.Add(subject);
        }
        return stale.OrderBy(s => s.Oldest).Select(s => s.Subject).Concat(missing).ToList();
    }

    // The seeds of every album you have songs of, as SeedsAsync picks them, read at once rather than album by album.
    private async Task<IReadOnlyCollection<Guid>> LibrarySeedsAsync(CancellationToken ct)
    {
        var owned = (await db.LibraryFiles.Where(f => f.TrackId != null && f.EditionId != null).Select(f => f.TrackId!.Value).Distinct().ToListAsync(ct)).ToHashSet();
        var albums = db.LibraryFiles.Where(f => f.TrackId != null && f.EditionId != null).Select(f => f.Edition!.AlbumId).Distinct();
        var tracks = await db.EditionTracks.AsNoTracking().Where(et => albums.Contains(et.Edition.AlbumId))
            .Select(et => new { et.Edition.AlbumId, et.Disc, et.Position, et.TrackId }).ToListAsync(ct);
        return tracks.GroupBy(t => t.AlbumId)
            .SelectMany(g => g.OrderBy(t => t.Disc).ThenBy(t => t.Position).Select(t => t.TrackId).Distinct()
                .OrderBy(t => owned.Contains(t) ? 0 : 1).Take(AlbumSeeds))
            .ToHashSet();
    }

    /// <summary>
    /// Asks each plugin about it afresh, behind what people are waiting on, and keeps what they say; one that fails keeps
    /// what it said before. False when there's no such artist or song any more.
    /// </summary>
    public async Task<bool> LookUpAheadAsync(AheadSubject subject, CancellationToken ct)
    {
        var asking = (await plugins.GetAsync(ct)).Where(p => p.Manifest.Capabilities.Contains(subject.Capability)).ToList();
        PluginHttp.Interactive.Value = false;
        var key = SubjectOf(subject);
        switch (subject.Capability)
        {
            case DiscoveryCapabilities.SimilarRecordings:
                if (await db.Tracks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == subject.Id, ct) is not { } track)
                    return false;
                var recording = new DiscoveryRecording(track.Title, track.ArtistCredit, await catalogue.ProviderIdsAsync(EntityKind.Track, track.Id, ct),
                    [await ArtistOfAsync(track.ArtistId, ct)], track.Duration);
                await AheadAsync(asking, subject.Capability, key, MaxTake, (p, count, c) => p.SimilarRecordingsAsync(recording, count, c), ct);
                return true;
            default:
                if (!await db.Artists.AnyAsync(a => a.Id == subject.Id, ct))
                    return false;
                var artist = await ArtistOfAsync(subject.Id, ct);
                if (subject.Capability == DiscoveryCapabilities.ArtistGenres)
                    await AheadAsync(asking, subject.Capability, key, GenresAsked, (p, count, c) => p.ArtistGenresAsync(artist, count, c), ct);
                else
                    await AheadAsync(asking, subject.Capability, key, ArtistsAhead, (p, count, c) => p.SimilarArtistsAsync(artist, count, c), ct);
                return true;
        }
    }

    // As many artists as the most any page asks for, and the few more that are asked for with them.
    private const int ArtistsAhead = 35;

    private static string SubjectOf(AheadSubject subject) => subject.Capability switch
    {
        DiscoveryCapabilities.SimilarRecordings => $"track|{subject.Id}",
        DiscoveryCapabilities.ArtistGenres => $"genres|{subject.Id}",
        _ => $"artist|{subject.Id}",
    };

    private async Task AheadAsync<T>(IReadOnlyList<(PluginInstance Instance, IDiscoveryPlugin Plugin, PluginManifest Manifest)> asking, string capability,
        string subject, int count, Func<IDiscoveryPlugin, int, CancellationToken, Task<IReadOnlyList<T>>> ask, CancellationToken ct)
    {
        foreach (var (instance, plugin, _) in asking)
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
            wait.CancelAfter(DiscoveryStore.RefreshWait);
            try
            {
                await store.SaveAsync(instance, capability, subject, count, await ask(plugin, count, wait.Token), ct);
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                LogFailure(instance, subject, e.Message);
            }
        }
    }

    /// <summary>Songs recommended for someone, best first, from what the plugins know of them and what they've played lately.</summary>
    public async Task<IReadOnlyList<DiscoveredSong>> RecommendAsync(Guid userId, int take, CancellationToken ct)
    {
        take = Math.Clamp(take, 1, MaxTake);
        // Linked scrobbling accounts, by service: the last part of the plugin's ID, such as listenbrainz.
        var accounts = (await db.ScrobbleAccounts.AsNoTracking().Where(a => a.UserId == userId)
                .Join(db.PluginInstances, a => a.PluginInstanceId, p => p.Id, (a, p) => new { p.PluginId, a.Username }).ToListAsync(ct))
            .GroupBy(a => a.PluginId[(a.PluginId.LastIndexOf('.') + 1)..])
            .ToDictionary(g => g.Key, g => g.First().Username);
        var since = DateTime.UtcNow - Lately;
        var plays = await db.Plays.AsNoTracking().Where(p => p.UserId == userId && p.PlayedAt >= since).ToListAsync(ct);
        var topArtists = new List<DiscoveryArtist>();
        foreach (var group in plays.GroupBy(p => p.ArtistId is { } id ? id.ToString() : ArtistKey(p.ArtistCredit)).OrderByDescending(g => g.Count()).Take(Seeds))
        {
            var play = group.First();
            topArtists.Add(play.ArtistId is { } id ? await ArtistOfAsync(id, ct) : new DiscoveryArtist(play.ArtistCredit, []));
        }
        var topSongs = new List<DiscoveryRecording>();
        foreach (var group in plays.GroupBy(p => p.TrackId).OrderByDescending(g => g.Count()).Take(Seeds))
        {
            var play = group.First();
            var ids = (await catalogue.ProviderIdsAsync(EntityKind.Track, play.TrackId, ct)).ToList();
            if (play.RecordingMbid is { } mbid && !ids.Any(i => i.Provider == Providers.MusicBrainz))
                ids.Add(new ProviderId(Providers.MusicBrainz, mbid));
            topSongs.Add(new DiscoveryRecording(play.Title, play.ArtistCredit, ids,
                [play.ArtistId is { } artist ? await ArtistOfAsync(artist, ct) : new DiscoveryArtist(play.ArtistCredit, [])],
                play.DurationSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : null));
        }
        var listener = new DiscoveryListener(accounts, topArtists, topSongs);
        var answers = await AskAsync(DiscoveryCapabilities.Recommendations, $"user|{userId}|{string.Join(',', accounts.OrderBy(a => a.Key))}", RecommendedFor,
            Ask(take), (plugin, count, ct2) => plugin.RecommendAsync(listener, count, ct2), ct);
        return await SongsAsync(answers, take, [], ct);
    }

    /// <summary>How many songs to ask each plugin for: more than are listed, as only those the catalogue has are.</summary>
    private static int Ask(int take) => Math.Min(take * 3, MaxTake);

    /// <summary>
    /// Asks every plugin that declares the capability, at once, keeping each one's answer a while: in memory, and those
    /// about artists and songs in the database too. A plugin that fails is left out, and asked again next time.
    /// </summary>
    private async Task<IReadOnlyList<(string Source, IReadOnlyList<T> Items)>> AskAsync<T>(string capability, string subject, TimeSpan keep, int count,
        Func<IDiscoveryPlugin, int, CancellationToken, Task<IReadOnlyList<T>>> ask, CancellationToken ct)
    {
        var asked = (await plugins.GetAsync(ct)).Where(p => p.Manifest.Capabilities.Contains(capability)).ToList();
        // Someone is waiting on this, unless it's work in the background: it goes ahead of that under the plugins' rate limits.
        PluginHttp.Interactive.Value = !InBackground.Value;
        var answers = await Task.WhenAll(asked.Select(async p =>
        {
            // New settings, such as another API key, are asked afresh.
            var key = $"{p.Instance.Id}|{DiscoveryStore.HashOf(p.Instance.SettingsJson)}|{capability}|{subject}";
            var kept = DiscoveryStore.Kept.Contains(capability);
            Func<IReadOnlyList<T>, Task> keepLate = kept
                ? items => store.SaveAsync(p.Instance, capability, subject, count, items, CancellationToken.None)
                : _ => Task.CompletedTask;
            try
            {
                var items = await DiscoveryCache.GetOrAddAsync(key, keep,
                    () => kept
                        ? KeptAsync(p.Instance, capability, subject, count, c => PatientAsync(key, c2 => ask(p.Plugin, count, c2), keepLate, c), ct)
                        : PatientAsync(key, c => ask(p.Plugin, count, c), keepLate, ct));
                return (Source: p.Instance.Name, Items: items);
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                LogFailure(p.Instance, subject, e.Message);
                // The last answer it gave, however old, rather than nothing (#292).
                return (Source: p.Instance.Name, Items: DiscoveryCache.Last<T>(key) ?? []);
            }
        }));
        return answers;
    }

    /// <summary>
    /// Asks a plugin, waiting <see cref="PluginWait"/> for it, or <see cref="BackgroundWait"/> in the background. One that
    /// runs past the wait, or whose asker leaves, isn't stopped: it goes on for up to <see cref="BackgroundWait"/>, and
    /// its answer is kept when it comes. Until <see cref="SlowFor"/> is up, the same thing isn't waited on again: it's
    /// that answer if it's come, else none at once. Work in the background still waits for it (#292).
    /// </summary>
    private static async Task<IReadOnlyList<T>> PatientAsync<T>(string key, Func<CancellationToken, Task<IReadOnlyList<T>>> ask,
        Func<IReadOnlyList<T>, Task> keepLate, CancellationToken ct)
    {
        var background = InBackground.Value;
        Task<IReadOnlyList<T>> answer;
        if (Late.TryGetValue(key, out var late) && DateTime.UtcNow < late.Until)
        {
            if (late.Answer.IsCompletedSuccessfully)
                return (IReadOnlyList<T>)late.Answer.Result;
            if (!background)
                throw new TimeoutException(late.Answer.IsCompleted
                    ? "It didn't answer in time a moment ago"
                    : "It's still answering the last time it was asked");
            answer = late.Answer.IsCompleted ? Start(ask) : Unbox<T>(late.Answer);
        }
        else
            answer = Start(ask);

        var wait = background ? BackgroundWait : PluginWait;
        try
        {
            return await answer.WaitAsync(wait, ct);
        }
        catch (Exception e) when (e is TimeoutException || e is OperationCanceledException && ct.IsCancellationRequested)
        {
            // Kept when it comes, for the next time.
            _ = answer.ContinueWith(async t =>
            {
                if (t.IsCompletedSuccessfully)
                {
                    DiscoveryCache.Remember(key, t.Result);
                    await keepLate(t.Result);
                }
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default).Unwrap();
            if (e is not TimeoutException)
                throw;
            Late[key] = (DateTime.UtcNow + SlowFor, Box(answer));
            if (Late.Count > 200)
                foreach (var old in Late.Where(l => DateTime.UtcNow >= l.Value.Until).Select(l => l.Key).ToList())
                    Late.TryRemove(old, out _);
            throw new TimeoutException($"It didn't answer within {wait.TotalSeconds:0} s");
        }

        static Task<IReadOnlyList<T>> Start(Func<CancellationToken, Task<IReadOnlyList<T>>> ask)
        {
            // Not stopped with whoever asked: only after the longest wait.
            var run = new CancellationTokenSource(BackgroundWait);
            var task = ask(run.Token);
            _ = task.ContinueWith(_ => run.Dispose(), TaskScheduler.Default);
            return task;
        }
    }

    private static async Task<object> Box<T>(Task<IReadOnlyList<T>> task) => await task;

    private static async Task<IReadOnlyList<T>> Unbox<T>(Task<object> task) => (IReadOnlyList<T>)await task;

    /// <summary>Forgets what was late, for tests.</summary>
    public static void ForgetLate() => Late.Clear();

    // The answer kept in the database, at once, refreshed behind when it's old; else asked for now, and kept.
    private async Task<IReadOnlyList<T>> KeptAsync<T>(PluginInstance instance, string capability, string subject, int count,
        Func<CancellationToken, Task<IReadOnlyList<T>>> ask, CancellationToken ct)
    {
        if (await store.GetAsync<T>(instance, capability, subject, count, ct) is { } kept)
        {
            if (DateTime.UtcNow - kept.AnsweredAt >= await RefreshAfterAsync(ct))
                store.RefreshInBackground(instance, capability, subject, count, ask);
            return kept.Items;
        }
        var items = await ask(ct);
        await store.SaveAsync(instance, capability, subject, count, items, ct);
        return items;
    }

    /// <summary>
    /// Logs a plugin's failure as a warning, or only for debugging when it failed the same way not long ago, such as
    /// Last.fm saying again and again that its key's owner needs Pro.
    /// </summary>
    private void LogFailure(PluginInstance instance, string subject, string error)
    {
        var now = DateTime.UtcNow;
        var key = (instance.Id, error);
        if (FailuresLogged.TryGetValue(key, out var logged) && now - logged < SameFailureLoggedOnceFor)
        {
            logger.LogDebug("{Plugin} couldn't find music like {Subject}: {Error}", instance.Name, subject, error);
            return;
        }
        FailuresLogged[key] = now;
        // Messages can name what was asked about: those logged long enough ago are forgotten, so they don't pile up.
        if (FailuresLogged.Count > 100)
            foreach (var old in FailuresLogged.Where(f => now - f.Value >= SameFailureLoggedOnceFor).Select(f => f.Key).ToList())
                FailuresLogged.TryRemove(old, out _);
        logger.LogWarning("{Plugin} couldn't find music like {Subject}: {Error}", instance.Name, subject, error);
    }

    /// <summary>
    /// The plugins' answers as one list, best first. Each one's scores are scaled to its best, and weighed by its place in
    /// the order: the first counts fully, each after it a quarter less, down to a quarter. What several find is the same
    /// when it shares an ID or a name, and its scores are added.
    /// </summary>
    public static IReadOnlyList<(T Best, double Score, IReadOnlyList<string> From)> Combine<T>(IReadOnlyList<(string Source, IReadOnlyList<T> Items)> answers,
        Func<T, double> score, Func<T, IReadOnlyList<string>> keys)
    {
        var entries = new List<(T Best, double Score, double BestScore, List<string> From)>();
        var byKey = new Dictionary<string, int>();
        var place = 0;
        foreach (var (source, items) in answers)
        {
            if (items.Count == 0)
                continue;
            var weight = Math.Max(0.25, 1 - 0.25 * place++);
            var top = items.Max(score);
            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                // Without scores to go by, their order says it.
                var scaled = top > 0 ? Math.Max(0, score(item)) / top : 1 - (double)i / items.Count;
                var itemKeys = keys(item);
                var at = itemKeys.Select(k => byKey.TryGetValue(k, out var found) ? found : -1).FirstOrDefault(f => f >= 0, -1);
                if (at < 0)
                {
                    entries.Add((item, scaled * weight, scaled * weight, [source]));
                    at = entries.Count - 1;
                }
                else
                {
                    var entry = entries[at];
                    var better = scaled * weight > entry.BestScore;
                    entries[at] = (better ? item : entry.Best, entry.Score + scaled * weight, Math.Max(entry.BestScore, scaled * weight),
                        entry.From.Contains(source) ? entry.From : [.. entry.From, source]);
                }
                foreach (var key in itemKeys)
                    byKey.TryAdd(key, at);
            }
        }
        var most = Math.Max(1, answers.Count(a => a.Items.Count > 0));
        // Scaled back to at most 1: what every plugin put first.
        var ceiling = Enumerable.Range(0, most).Sum(p => Math.Max(0.25, 1 - 0.25 * p));
        return entries.OrderByDescending(e => e.Score)
            .Select(e => (e.Best, Math.Round(e.Score / ceiling, 4), (IReadOnlyList<string>)e.From))
            .ToList();
    }

    private async Task<IReadOnlyList<DiscoveredSong>> SongsAsync(IReadOnlyList<(string Source, IReadOnlyList<DiscoveredRecording> Items)> answers, int take,
        IReadOnlyCollection<Guid> leaveOut, CancellationToken ct)
    {
        var combined = Combine(answers, r => r.Score, r => Keys(r.Ids, SongKey(r.Title, r.Artists.FirstOrDefault()?.Name ?? r.Artist)));
        var found = new List<DiscoveredSong>();
        foreach (var (best, score, from) in combined)
        {
            if (found.Count == take)
                break;
            var artist = best.Artists.FirstOrDefault() ?? new DiscoveryArtist(best.Artist, []);
            var artistId = await MatchArtistAsync(artist.Name, artist.Ids, null, ct);
            // Only songs the catalogue has are listed: they're the ones that can be played, fetched or opened.
            if (await MatchTrackAsync(best, artistId, ct) is not { } trackId || leaveOut.Contains(trackId) || found.Any(f => f.TrackId == trackId))
                continue;
            found.Add(new DiscoveredSong(trackId, best.Title, best.Artist, artistId, null, best.Album, null, best.Duration?.TotalSeconds, false, score, from));
        }
        await db.SaveChangesAsync(ct);
        return await WithAlbumsAsync(found, ct);
    }

    /// <summary>
    /// The artist in the catalogue: by an ID it already has; else, for a MusicBrainz ID when a catalogue uses them, added
    /// to it as a search would; else the only artist the catalogue holds with that name. Null when none of those.
    /// </summary>
    private async Task<Guid?> MatchArtistAsync(string name, IReadOnlyList<ProviderId> ids, string? disambiguation, CancellationToken ct)
    {
        foreach (var id in ids)
            if (await catalogue.FindAsync(EntityKind.Artist, id, ct) is { } known)
                return known;
        if (ids.FirstOrDefault(i => i.Provider == Providers.MusicBrainz) is { } mbid && await catalogue.UsesAsync(Providers.MusicBrainz, ct))
            return (await catalogue.ImportArtistAsync(new IndexArtist(mbid, name, Disambiguation: disambiguation), ct)).Id;
        var named = await catalogue.ArtistsNamedAsync(name, ct);
        return named.Count == 1 ? named[0].Id : named.Where(a => a.InLibrary).ToList() is [var only] ? only.Id : null;
    }

    /// <summary>The song in the catalogue: by an ID it already has, else the artist's song with that title, the one you have first.</summary>
    private async Task<Guid?> MatchTrackAsync(DiscoveredRecording recording, Guid? artistId, CancellationToken ct)
    {
        foreach (var id in recording.Ids)
            if (await catalogue.FindAsync(EntityKind.Track, id, ct) is { } known)
                return known;
        if (artistId is not { } artist || TextMatch.NormaliseTitle(recording.Title) is not { Length: > 0 } title)
            return null;
        var tracks = await db.Tracks.AsNoTracking().Where(t => t.ArtistId == artist).Select(t => new { t.Id, t.Title }).ToListAsync(ct);
        var same = tracks.Where(t => TextMatch.NormaliseTitle(t.Title) == title).Select(t => t.Id).ToList();
        if (same.Count <= 1)
            return same.FirstOrDefault() is var one && one != Guid.Empty ? one : null;
        return await db.LibraryFiles.Where(f => f.TrackId != null && same.Contains(f.TrackId.Value)).Select(f => f.TrackId).FirstOrDefaultAsync(ct) ?? same[0];
    }

    private async Task<IReadOnlyList<SimilarArtist>> WithLibraryAsync(List<SimilarArtist> found, CancellationToken ct)
    {
        var ids = found.Select(f => f.Id).OfType<Guid>().ToList();
        var inLibrary = (await db.Artists.Where(a => ids.Contains(a.Id) && a.InLibrary).Select(a => a.Id).ToListAsync(ct)).ToHashSet();
        return found.Select(f => f.Id is { } id && inLibrary.Contains(id) ? f with { InLibrary = true } : f).ToList();
    }

    /// <summary>
    /// Whether each song is in the library, and an album it's on for its cover: one you have; else the one the plugin
    /// named; else a studio album rather than a single, live album or compilation, the earliest first.
    /// </summary>
    /// <summary>These songs, in this order, shaped as similar songs are: whether you have them, and an album with its cover.</summary>
    public async Task<IReadOnlyList<DiscoveredSong>> SongsOfAsync(IReadOnlyList<Guid> trackIds, CancellationToken ct)
    {
        var tracks = await db.Tracks.AsNoTracking().Where(t => trackIds.Contains(t.Id))
            .Select(t => new { t.Id, t.Title, t.ArtistCredit, t.ArtistId, t.Duration }).ToDictionaryAsync(t => t.Id, ct);
        var songs = trackIds.Where(tracks.ContainsKey).Select(id => tracks[id])
            .Select(t => new DiscoveredSong(t.Id, t.Title, t.ArtistCredit, t.ArtistId, null, null, null, t.Duration?.TotalSeconds, false, 0, []))
            .ToList();
        return await WithAlbumsAsync(songs, ct);
    }

    public async Task<IReadOnlyList<DiscoveredSong>> WithAlbumsAsync(IReadOnlyList<DiscoveredSong> found, CancellationToken ct)
    {
        var ids = found.Select(f => f.TrackId).ToList();
        var yours = await SameSong.OwnedAsync(db, ids, ct);
        var owned = (await db.LibraryFiles.Where(f => f.TrackId != null && ids.Contains(f.TrackId.Value))
            .Select(f => new { TrackId = f.TrackId!.Value, f.EditionId }).ToListAsync(ct)).ToLookup(f => f.TrackId, f => f.EditionId);
        var appearances = (await db.EditionTracks.Where(et => ids.Contains(et.TrackId))
                .Select(et => new { et.TrackId, et.EditionId, et.Edition.AlbumId, et.Edition.Album.Title, et.Edition.Album.Type, et.Edition.Album.SecondaryTypes,
                    et.Edition.Album.FirstReleaseDate })
                .ToListAsync(ct))
            .ToLookup(et => et.TrackId);
        return found.Select(f =>
        {
            var id = f.TrackId;
            var mine = owned[id].ToList();
            var named = TextMatch.NormaliseTitle(f.AlbumTitle);
            var on = appearances[id].OrderByDescending(a => mine.Contains(a.EditionId))
                .ThenByDescending(a => named.Length > 0 && TextMatch.NormaliseTitle(a.Title) == named)
                .ThenByDescending(a => a.Type == AlbumType.Album && a.SecondaryTypes.Count == 0)
                .ThenBy(a => a.FirstReleaseDate ?? "9999")
                .FirstOrDefault();
            return f with
            {
                Owned = yours.ContainsKey(id),
                AlbumId = on?.AlbumId,
                AlbumTitle = on?.Title ?? f.AlbumTitle,
                CoverUrl = on is null ? null : LibraryView.CoverUrl(on.AlbumId, mine.Contains(on.EditionId) ? on.EditionId : null),
            };
        }).ToList();
    }

    private async Task<DiscoveryArtist> ArtistOfAsync(Guid artistId, CancellationToken ct)
    {
        var name = await db.Artists.Where(a => a.Id == artistId).Select(a => a.Name).FirstOrDefaultAsync(ct) ?? "";
        return new DiscoveryArtist(name, await catalogue.ProviderIdsAsync(EntityKind.Artist, artistId, ct));
    }

    private static IReadOnlyList<string> Keys(IReadOnlyList<ProviderId> ids, string name) =>
        [.. ids.Where(i => i.Provider is Providers.MusicBrainz or Providers.Isrc).Select(i => $"{i.Provider}:{i.Value.ToLowerInvariant()}"), $"name:{name}"];

    private static string ArtistKey(string name) => TextMatch.NormaliseArtist(name);

    private static string SongKey(string title, string artist) => $"{TextMatch.NormaliseTitle(title)}|{TextMatch.NormaliseArtist(artist)}";
}

/// <summary>Each plugin's answers, kept a while so the same page shows at once next time and the services aren't asked again.</summary>
public static class DiscoveryCache
{
    private const int MaxEntries = 500;

    private static readonly ConcurrentDictionary<string, (DateTime Until, Task<object> Answer)> Entries = new();

    // Each one's last answer, however old, for when it's next asked and doesn't answer (#292).
    private static readonly ConcurrentDictionary<string, (DateTime At, object Items)> Lasts = new();

    /// <summary>The last answer given for this, however old, if there was one.</summary>
    public static IReadOnlyList<T>? Last<T>(string key) => Lasts.TryGetValue(key, out var last) ? last.Items as IReadOnlyList<T> : null;

    /// <summary>Keeps an answer as the last given for this.</summary>
    public static void Remember<T>(string key, IReadOnlyList<T> items)
    {
        Lasts[key] = (DateTime.UtcNow, items);
        if (Lasts.Count > MaxEntries)
            foreach (var old in Lasts.OrderBy(e => e.Value.At).Take(Lasts.Count - MaxEntries).ToList())
                Lasts.TryRemove(old.Key, out _);
    }

    public static async Task<IReadOnlyList<T>> GetOrAddAsync<T>(string key, TimeSpan keep, Func<Task<IReadOnlyList<T>>> ask)
    {
        var now = DateTime.UtcNow;
        if (Entries.TryGetValue(key, out var entry) && now < entry.Until && !entry.Answer.IsFaulted && !entry.Answer.IsCanceled)
            return (IReadOnlyList<T>)await entry.Answer;
        var task = Box(ask());
        Entries[key] = (now + keep, task);
        if (Entries.Count > MaxEntries)
            foreach (var old in Entries.OrderBy(e => e.Value.Until).Take(Entries.Count - MaxEntries).ToList())
                Entries.TryRemove(old.Key, out _);
        try
        {
            var items = (IReadOnlyList<T>)await task;
            Remember(key, items);
            return items;
        }
        catch
        {
            Entries.TryRemove(key, out _);
            throw;
        }
    }

    /// <summary>Forgets every answer, for tests.</summary>
    public static void Clear()
    {
        Entries.Clear();
        Lasts.Clear();
        DiscoveryService.ForgetLate();
    }

    private static async Task<object> Box<T>(Task<IReadOnlyList<T>> task) => await task;
}
