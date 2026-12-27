using Microsoft.Extensions.DependencyInjection;
using System.Runtime.CompilerServices;
using Microsoft.JSInterop;
using Melodex.Client;

namespace Melodex.Web;

/// <summary>A track in the player's queue: one you have, or one fetched to listen to.</summary>
public sealed class PlayerEntry
{
    public required Guid TrackId { get; init; }
    public Guid? EditionId { get; init; }
    public required string Title { get; init; }
    public required string ArtistCredit { get; init; }
    public Guid? ArtistId { get; init; }
    public Guid? AlbumId { get; init; }
    public string? AlbumTitle { get; init; }
    public string? CoverUrl { get; init; }
    public double? DurationSeconds { get; set; }

    /// <summary>A file of your own that no catalogue knows: it's played as the file, and its album is a local one.</summary>
    public Guid? FileId { get; init; }

    /// <summary>A file an upgrade replaced, played from where it's held to compare it with the better copy (#239). Not kept in listening history.</summary>
    public Guid? HeldId { get; init; }

    /// <summary>The listen-now track, for a track you don't have.</summary>
    public Guid? ListenId { get; set; }

    /// <summary>Asked to be kept while it was still being fetched: added to the library once it's ready (#348).</summary>
    public bool KeepWhenReady { get; set; }

    /// <summary>The ReplayGain of the file it plays, once it's been asked for (#23).</summary>
    public SongGain? Gain { get; set; }

    /// <summary>
    /// A track you don't have, put in the queue with its album: it's only fetched to listen to once it's near the song
    /// playing, so playing one song of a long album doesn't fetch all of it (#174). Cleared if it turns out you have it.
    /// </summary>
    public bool Missing { get; set; }

    /// <summary>Being asked for now, so it isn't asked for twice.</summary>
    internal bool Asking { get; set; }

    public ListenNowState? ListenState { get; set; }

    /// <summary>What it was played from, for listening history.</summary>
    public PlaySource? From { get; set; }

    /// <summary>Why it can't be played, or what's happening to it.</summary>
    public string? Detail { get; set; }

    /// <summary>It failed, expired or the browser can't play it, so the queue skips it.</summary>
    public bool Unplayable { get; set; }

    public bool Waiting => ListenState is ListenNowState.Requested or ListenNowState.Fetching || Missing && ListenId is null && !Unplayable;

    /// <summary>A track you don't have, not asked for yet.</summary>
    public bool Unfetched => Missing && ListenId is null && !Unplayable;

    public static PlayerEntry Owned(TrackRow track, AlbumSummary album, Guid? editionId) => new()
    {
        TrackId = track.TrackId, EditionId = editionId, Title = track.Title, ArtistCredit = track.ArtistCredit, ArtistId = album.ArtistId,
        AlbumId = album.Id, AlbumTitle = album.Title, CoverUrl = album.CoverUrl, DurationSeconds = track.DurationSeconds,
    };

    public static PlayerEntry ToFetch(TrackRow track, AlbumSummary album, Guid? editionId) => new()
    {
        TrackId = track.TrackId, EditionId = editionId, Title = track.Title, ArtistCredit = track.ArtistCredit, ArtistId = album.ArtistId,
        AlbumId = album.Id, AlbumTitle = album.Title, CoverUrl = album.CoverUrl, DurationSeconds = track.DurationSeconds, Missing = true,
    };

    public static PlayerEntry Owned(SearchTrack track) => new()
    {
        TrackId = track.Id, Title = track.Title, ArtistCredit = track.ArtistCredit, ArtistId = track.ArtistId,
        AlbumId = track.AlbumId, AlbumTitle = track.AlbumTitle, CoverUrl = track.CoverUrl, DurationSeconds = track.DurationSeconds,
    };

    public static PlayerEntry Owned(LibraryTrack track) => new()
    {
        TrackId = track.TrackId, Title = track.Title, ArtistCredit = track.ArtistCredit, ArtistId = track.ArtistId,
        AlbumId = track.AlbumId, AlbumTitle = track.AlbumTitle, CoverUrl = track.CoverUrl, DurationSeconds = track.DurationSeconds,
        FileId = track.Local ? track.FileId : null,
    };

    public static PlayerEntry Owned(LocalTrack track, LocalAlbumDetail album) => new()
    {
        TrackId = track.FileId, FileId = track.FileId, Title = track.Title, ArtistCredit = track.Artist, ArtistId = album.ArtistLocal ? null : album.ArtistId,
        AlbumId = album.Id, AlbumTitle = album.Title, CoverUrl = album.CoverUrl, DurationSeconds = track.DurationSeconds,
    };

    /// <summary>One file as it is, matched or not, such as a file in Review.</summary>
    public static PlayerEntry File(Guid fileId, string title, string? artist, string? coverUrl, double? durationSeconds) => new()
    {
        TrackId = fileId, FileId = fileId, Title = title, ArtistCredit = artist ?? "", CoverUrl = coverUrl, DurationSeconds = durationSeconds,
    };

    /// <summary>Where its album's page is.</summary>
    /// <summary>What a playlist keeps of it: the song, or a file of your own; nothing for one only listened to.</summary>
    public IReadOnlyList<PlaylistItem>? Keep => ListenId is not null || Missing ? null : FileId is { } file ? [new PlaylistItem(FileId: file)] : [new PlaylistItem(TrackId)];

    public string? ArtistHref => ArtistId is { } artist ? $"artists/{artist}" : null;

    /// <summary>
    /// Where the song's page is (#267): only for a song in the catalogue, as a file of your own or one an upgrade replaced
    /// has the file's ID for its track.
    /// </summary>
    public string? TrackHref => FileId is null && HeldId is null ? $"tracks/{TrackId}" : null;

    public string? AlbumHref => AlbumId is { } album ? $"{(FileId is null ? "albums" : "local/albums")}/{album}" : null;

    /// <summary>A song a radio or the discovery plugins found: played from the library if you have it, else fetched when it's near.</summary>
    public static PlayerEntry Discovered(DiscoveredSong song) => new()
    {
        TrackId = song.TrackId, Title = song.Title, ArtistCredit = song.ArtistCredit, ArtistId = song.ArtistId, AlbumId = song.AlbumId,
        AlbumTitle = song.AlbumTitle, CoverUrl = song.CoverUrl, DurationSeconds = song.DurationSeconds, Missing = !song.Owned,
    };

    /// <summary>The radio it was queued by: what that was started from.</summary>
    public Guid? RadioSeed => From is { Kind: PlaySourceKind.Radio, Id: { } seed } ? seed : null;

    public static PlayerEntry Listening(ListenNowInfo item) => new()
    {
        TrackId = item.TrackId, EditionId = item.EditionId, Title = item.Title, ArtistCredit = item.ArtistCredit, ArtistId = item.ArtistId,
        AlbumId = item.AlbumId, AlbumTitle = item.AlbumTitle, CoverUrl = item.CoverUrl, DurationSeconds = item.DurationSeconds,
        ListenId = item.Id, ListenState = item.State, Detail = item.Detail,
    };

    internal void Update(ListenNowInfo item)
    {
        ListenState = item.State;
        Detail = item.Detail;
        DurationSeconds ??= item.DurationSeconds;
        if (item.State is ListenNowState.Failed or ListenNowState.Expired)
            Unplayable = true;
    }
}

/// <summary>What the full-screen player shows beside the cover.</summary>
public enum PlayerPanel
{
    None,
    Lyrics,
    Queue,
}

/// <summary>
/// The queue and the audio element behind the player bar. Tracks you have stream from the music folder; tracks you
/// don't are fetched to listen to, and the queue waits at one until it's ready.
/// </summary>
/// <summary>What happens at the end: stop, go round the queue again, or play the same song again.</summary>
public enum RepeatMode { Off, All, One }

public sealed class Player : IAsyncDisposable
{
    private readonly MelodexClient _api;
    private readonly IJSRuntime _js;
    private readonly ServerEvents _events;
    private readonly Preferences _prefs;
    private readonly Notices _notices;
    private readonly List<PlayerEntry> _queue = [];

    // The queue in the order it was given, while it's shuffled, so turning shuffle off puts it back.
    private List<PlayerEntry>? _ordered;
    private bool _modesLoaded;

    // Whose queue it is, so it's kept for them in this browser; and where to pick up a song from after a reload.
    private Guid? _owner;
    private double? _resumeAt;
    // How long the song playing is, as the server measured its file: kept over the browser's own idea, which Safari gets
    // wrong for files that don't say up front (#93).
    private double? _length;
    private int _savedSecond = -1;
    private IJSObjectReference? _audio;
    private DotNetObjectReference<Player>? _self;
    private Timer? _poll;
    private int _starting;
    // The start still finding where its song is, if one is: until it's loaded, what the song before does (ending, or
    // running on into the one it had next) is no longer news, or the queue would move on past the chosen song.
    private int _choosing;

    public Player([FromKeyedServices(PageScope.LastingKey)] MelodexClient api, IJSRuntime js, ServerEvents events, Preferences prefs, Notices notices)
    {
        _api = api;
        _js = js;
        _events = events;
        _prefs = prefs;
        _notices = notices;
        events.Received += OnEvent;
        events.EnsureStarted();
        Changed += () => _ = SaveAsync();
        Changed += () => _ = PrepareNextAsync();
        Changed += () => _ = WarmAroundAsync();
        Changed += () => _ = FetchAroundAsync();
        Changed += () => _ = TopUpAsync();
    }

    /// <summary>The queue changed, or what's playing did.</summary>
    public event Action? Changed;

    /// <summary>The position moved; separate from <see cref="Changed"/> so only the seek bar redraws every second.</summary>
    public event Action? TimeChanged;

    public IReadOnlyList<PlayerEntry> Queue => _queue;
    public int Current { get; private set; } = -1;

    /// <summary>The songs before the one playing, kept so they can be gone back to.</summary>
    public int Played => Math.Max(Current, 0);

    /// <summary>The songs still to play: the one playing and those after it.</summary>
    public int Left => _queue.Count - Played;
    public PlayerEntry? Now => Current >= 0 && Current < _queue.Count ? _queue[Current] : null;

    /// <summary>What's to come is in a random order. Remembered in this browser.</summary>
    public bool Shuffle { get; private set; }

    /// <summary>Remembered in this browser.</summary>
    public RepeatMode Repeat { get; private set; }

    /// <summary>There's a song to go on to: a later one, or the first again when repeating.</summary>
    public bool HasNext => Current + 1 < _queue.Count || Repeat != RepeatMode.Off && _queue.Count > 0;

    /// <summary>There's a song to go back to: the one playing, from its start, or the last one once the queue has run out (#241).</summary>
    public bool HasPrevious => _queue.Count > 0;
    public bool Playing { get; private set; }

    /// <summary>
    /// The song playing can't be heard yet (#309): it's still being fetched to listen to, being found, or its audio is
    /// loading or has stopped to buffer. The players show it loading rather than paused.
    /// </summary>
    public bool Loading => Now is { Unplayable: false } now && (now.Waiting || _finding || _buffering);

    // Its stream being asked for, before it's loaded; and its audio loading or buffering, as the script says.
    private bool _finding;
    private bool _buffering;

    public double Position { get; private set; }
    public double Duration { get; private set; }

    /// <summary>Something went wrong starting playback, such as nothing to fetch the tracks from.</summary>
    public string? Error { get; private set; }

    /// <summary>The full-screen player is open.</summary>
    public bool Expanded { get; private set; }

    /// <summary>What the full-screen player shows beside the cover.</summary>
    public PlayerPanel Panel { get; private set; } = PlayerPanel.None;

    /// <summary>Opens the full-screen player, showing a panel beside the cover if asked.</summary>
    public void Expand(PlayerPanel? panel = null)
    {
        Expanded = true;
        if (panel is { } p)
            Panel = p;
        Changed?.Invoke();
    }

    public void Collapse()
    {
        Expanded = false;
        Changed?.Invoke();
    }

    /// <summary>Shows the panel, or hides it if it's showing.</summary>
    public void TogglePanel(PlayerPanel panel)
    {
        Panel = Panel == panel ? PlayerPanel.None : panel;
        Changed?.Invoke();
    }

    /// <summary>The audio element's script, for the full-screen player's visualiser and lyrics.</summary>
    public Task<IJSObjectReference> ScriptAsync() => AudioAsync();

    /// <summary>The volume, from 0 to 1, kept per browser.</summary>
    public async Task<double> GetVolumeAsync() => await (await AudioAsync()).InvokeAsync<double>("getVolume");

    public async Task SetVolumeAsync(double volume) => await (await AudioAsync()).InvokeVoidAsync("setVolume", volume);

    // Each song's lyrics, once asked for.
    private readonly Dictionary<(Guid TrackId, Guid? FileId), TrackLyrics> _lyrics = new();

    /// <summary>
    /// The lyrics of what's playing, as its file in the library has them; none for a song only fetched to listen to.
    /// </summary>
    /// <returns>Null while a song fetched to listen to is still having its lyrics looked for, or isn't ready yet.</returns>
    public async Task<TrackLyrics?> LyricsAsync(PlayerEntry entry, bool fresh = false)
    {
        var key = (entry.TrackId, entry.FileId);
        if (!fresh && _lyrics.TryGetValue(key, out var known))
            return known;
        var none = new TrackLyrics(LyricsKind.None, [], null);
        TrackLyrics lyrics;
        try
        {
            if (entry.FileId is { } file)
                lyrics = await _api.GetFileLyricsAsync(file);
            else if (entry.ListenState is null or ListenNowState.InLibrary)
                lyrics = await _api.GetTrackLyricsAsync(entry.TrackId);
            // Looked for once it's ready to play: until then, and while they're looked for, they're on their way.
            else if (entry.ListenId is not { } listen || entry.ListenState is not (ListenNowState.Playable or ListenNowState.Importing))
                return entry.ListenState is ListenNowState.Failed or ListenNowState.Expired ? none : null;
            else if (await _api.GetListeningLyricsAsync(listen) is { } found)
                lyrics = found;
            else
                return null;
        }
        catch (HttpRequestException e) when (e.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            lyrics = none;
        }
        // A song fetched to listen to may still get its own, as it's added to the library or once they're found:
        // what it has so far isn't kept, so it's asked again.
        if (entry.ListenId is null || entry.ListenState == ListenNowState.InLibrary || lyrics.Kind != LyricsKind.None)
            _lyrics[key] = lyrics;
        return lyrics;
    }

    /// <summary>Remembers lyrics just found, so the player shows them.</summary>
    public void SetLyrics(PlayerEntry entry, TrackLyrics lyrics) => _lyrics[(entry.TrackId, entry.FileId)] = lyrics;

    /// <summary>Whether this track is the one playing, or waiting to.</summary>
    public bool IsNow(Guid trackId) => Now?.TrackId == trackId;

    // ---- Starting things ----

    /// <summary>
    /// Plays an album in order from a track: tracks you have from the library, missing ones fetched to listen to.
    /// Playback starts as soon as the first is ready.
    /// </summary>
    public async Task PlayAlbumAsync(AlbumDetail album, Guid? fromTrack = null)
    {
        var (entries, start) = await AlbumEntriesAsync(album, fromTrack);
        await PlayAsync(entries, start);
    }

    /// <summary>
    /// Plays them all in a random order, a page's Shuffle (#335): shuffle is turned on, so the queue can be put back in
    /// their order from the player.
    /// </summary>
    public async Task PlayShuffledAsync(IReadOnlyList<PlayerEntry> entries, PlaySource? from = null)
    {
        await LoadModesAsync();
        if (!Shuffle)
        {
            Shuffle = true;
            await _prefs.SetAsync("player.shuffle", true);
        }
        await PlayAsync(entries, null, from);
    }

    /// <summary>Plays an album in a random order, fetching tracks you don't have to listen to.</summary>
    public async Task ShuffleAlbumAsync(AlbumDetail album) => await PlayShuffledAsync((await AlbumEntriesAsync(album, null)).Entries);

    /// <summary>Adds an album to the end of the queue, or next, fetching tracks you don't have to listen to.</summary>
    public async Task QueueAlbumAsync(AlbumDetail album, bool next = false) => await AddAsync((await AlbumEntriesAsync(album, null)).Entries, next);

    /// <summary>Adds an album from a list to the end of the queue, or next, loading its tracks first.</summary>
    public async Task QueueAlbumAsync(Guid albumId, bool next = false)
    {
        if (await _api.GetAlbumAsync(albumId) is { } album)
            await QueueAlbumAsync(album, next);
        else if (await _api.GetLocalAlbumAsync(albumId) is { } own)
            await AddAsync(own.Tracks.Select(t => PlayerEntry.Owned(t, own)).ToList(), next, new PlaySource(PlaySourceKind.Album, own.Id, own.Title));
    }

    /// <summary>
    /// Plays albums one after another, in the order given, as each would play on its own: an artist's, from their page
    /// (#251). With <paramref name="ownedOnly"/>, only the songs you have.
    /// </summary>
    public async Task PlayAlbumsAsync(IReadOnlyList<Guid> albumIds, bool ownedOnly = false) => await PlayAsync(await AlbumsEntriesAsync(albumIds, ownedOnly));

    /// <summary>Plays albums' songs all together in a random order: an artist's, from their page (#335).</summary>
    public async Task ShuffleAlbumsAsync(IReadOnlyList<Guid> albumIds, bool ownedOnly = false) => await PlayShuffledAsync(await AlbumsEntriesAsync(albumIds, ownedOnly));

    /// <summary>Adds albums to the queue, next or at the end, in the order given.</summary>
    public async Task QueueAlbumsAsync(IReadOnlyList<Guid> albumIds, bool next, bool ownedOnly = false) => await AddAsync(await AlbumsEntriesAsync(albumIds, ownedOnly), next);

    private async Task<List<PlayerEntry>> AlbumsEntriesAsync(IReadOnlyList<Guid> albumIds, bool ownedOnly)
    {
        var albums = await Task.WhenAll(albumIds.Select(id => _api.GetAlbumAsync(id)));
        var entries = new List<PlayerEntry>();
        foreach (var album in albums.OfType<AlbumDetail>())
            entries.AddRange((await AlbumEntriesAsync(album, null)).Entries.Where(e => !ownedOnly || !e.Missing));
        return entries;
    }

    /// <summary>
    /// The album's tracks in order: tracks you have, and the missing ones, fetched to listen to as they come near the
    /// song playing.
    /// </summary>
    private Task<(List<PlayerEntry> Entries, int? Start)> AlbumEntriesAsync(AlbumDetail album, Guid? fromTrack)
    {
        Error = null;
        var tracks = album.Tracks.Where(t => t.Status is TrackStatus.Owned or TrackStatus.OwnedElsewhere or TrackStatus.Missing).ToList();
        var entries = new List<PlayerEntry>();
        int? start = null;
        foreach (var track in tracks)
        {
            if (track.TrackId == fromTrack)
                start = entries.Count;
            entries.Add(track.Status == TrackStatus.Missing
                ? PlayerEntry.ToFetch(track, album.Album, album.ShownEditionId)
                : PlayerEntry.Owned(track, album.Album, album.ShownEditionId));
        }
        Tag(entries, new PlaySource(PlaySourceKind.Album, album.Album.Id, album.Album.Title));
        return Task.FromResult((entries, start));
    }

    // How far either side of the song playing missing songs are fetched to listen to, from the fetch settings.
    private (int Ahead, int Behind)? _window;
    private DateTime _windowAt;

    /// <summary>
    /// Asks for the missing songs near the one playing to be fetched to listen to: the one playing first, then the few
    /// after and before it, as the fetch settings say. Others wait until the queue comes near them.
    /// </summary>
    private async Task FetchAroundAsync()
    {
        if (Current < 0 || !_queue.Any(e => e.Unfetched))
            return;
        if (_window is null || DateTime.UtcNow - _windowAt > TimeSpan.FromMinutes(10))
        {
            _windowAt = DateTime.UtcNow;
            try
            {
                var fetch = await _api.GetFetchSettingsAsync();
                _window = (fetch.ListenNowAhead, fetch.ListenNowBehind);
            }
            catch (Exception e) when (e is HttpRequestException or MelodexApiException)
            {
                _window ??= (3, 2);
            }
        }
        var (ahead, behind) = _window.Value;
        var near = Enumerable.Range(0, ahead + 1).Select(i => Current + i)
            .Concat(Enumerable.Range(1, behind).Select(i => Current - i))
            .Where(i => i >= 0 && i < _queue.Count)
            .Select(i => _queue[i])
            .Where(e => e.Unfetched && !e.Asking)
            .ToList();
        if (near.Count == 0)
            return;
        foreach (var entry in near)
            entry.Asking = true;
        foreach (var entry in near)
            await AskAsync(entry);
        Changed?.Invoke();
        // The song playing may have been waiting on this.
        if (Now is { } now && near.Contains(now))
            await StartAsync();
    }

    private async Task AskAsync(PlayerEntry entry)
    {
        try
        {
            var items = await _api.StartListeningAsync(new StartListen(RequestKind.Track, entry.TrackId, entry.EditionId));
            if (items.FirstOrDefault(i => i.TrackId == entry.TrackId) is { } item)
            {
                entry.ListenId = item.Id;
                Update(entry, item);
                // The song you're waiting on, picked from an album or a list, says it's being fetched as Listen now's do;
                // the ones fetched ahead of it quietly (#309).
                if (ReferenceEquals(entry, Now))
                    Announce([item]);
            }
            else
            {
                entry.Unplayable = true;
                entry.Detail = "It couldn't be fetched.";
                Failed(entry);
            }
        }
        catch (MelodexApiException e) when (e.Code == MelodexApiException.Owned)
        {
            // In the library since it was queued: played from there (#346).
            entry.Missing = false;
            Components.ScanStatus.RaiseLibraryChanged();
        }
        catch (Exception e) when (e is HttpRequestException or MelodexApiException)
        {
            entry.Unplayable = true;
            entry.Detail = e.Message;
            Failed(entry);
        }
        finally
        {
            entry.Asking = false;
        }
    }

    /// <summary>Plays an album from a list, loading its tracks first. Albums of your own files are found too.</summary>
    public async Task PlayAlbumAsync(Guid albumId)
    {
        if (await _api.GetAlbumAsync(albumId) is { } album)
            await PlayAlbumAsync(album);
        else if (await _api.GetLocalAlbumAsync(albumId) is { } own)
            await PlayAsync(own.Tracks.Select(t => PlayerEntry.Owned(t, own)).ToList(), from: new PlaySource(PlaySourceKind.Album, own.Id, own.Title));
    }

    /// <summary>
    /// Fetches a track you don't have to listen to, and plays it now or after the queue. One you turn out to have, such
    /// as one that reached the library while its page was open, plays from the library instead.
    /// </summary>
    public async Task ListenAsync(Guid trackId, Guid? editionId = null, bool next = false)
    {
        Error = null;
        try
        {
            var entries = await ListenEntriesAsync(trackId, editionId);
            await (next ? AddAsync(entries) : PlayAsync(entries));
        }
        catch (Exception e) when (e is HttpRequestException or MelodexApiException)
        {
            Error = e.Message;
            Changed?.Invoke();
        }
    }

    /// <summary>Fetches a track you don't have to listen to, and puts it next in the queue or last; one you have goes in as it is.</summary>
    public async Task QueueListenAsync(Guid trackId, bool next, Guid? editionId = null)
    {
        Error = null;
        try
        {
            await AddAsync(await ListenEntriesAsync(trackId, editionId), next);
        }
        catch (Exception e) when (e is HttpRequestException or MelodexApiException)
        {
            Error = e.Message;
            Changed?.Invoke();
        }
    }

    private async Task<List<PlayerEntry>> ListenEntriesAsync(Guid trackId, Guid? editionId)
    {
        try
        {
            var items = await _api.StartListeningAsync(new StartListen(RequestKind.Track, trackId, editionId));
            Announce(items);
            return items.Select(PlayerEntry.Listening).ToList();
        }
        catch (MelodexApiException e) when (e.Code == MelodexApiException.Owned)
        {
            // It reached the library since the page was loaded: the page catches up, and your file plays (#346).
            Components.ScanStatus.RaiseLibraryChanged();
            if (await _api.GetPlayInfoAsync(trackId, editionId) is not { } play)
                throw;
            return
            [
                new PlayerEntry
                {
                    TrackId = trackId, EditionId = editionId, Title = play.Title, ArtistCredit = play.ArtistCredit, ArtistId = play.ArtistId,
                    AlbumId = play.AlbumId, AlbumTitle = play.AlbumTitle, CoverUrl = play.CoverUrl, DurationSeconds = play.DurationSeconds,
                },
            ];
        }
    }

    // ---- Radio (#4) ----

    /// <summary>How many songs a radio keeps queued after the one playing, and how many it asks for at a time.</summary>
    private const int RadioAhead = 3, RadioTake = 5;

    /// <summary>A radio's song skipped this soon counts against it and songs like it.</summary>
    private const double QuickSkip = 30;

    private bool _toppingUp;
    private RadioSettings? _radioSettings;
    private DateTime _radioSettingsAt;
    // Songs a radio couldn't be started from (a file of your own no catalogue knows, say), so autoplay doesn't keep asking.
    private readonly HashSet<Guid> _noRadio = [];

    /// <summary>Plays a mix made for you (#5) from the song at this place; those you don't have are fetched to listen to.</summary>
    public Task PlayMixAsync(MixDetail mix, int? start = null) =>
        PlayAsync(mix.Songs.Select(PlayerEntry.Discovered).ToList(), start, new PlaySource(PlaySourceKind.Mix, mix.Mix.Id, mix.Mix.Name));

    /// <summary>Plays a mix's songs in a random order (#335).</summary>
    public Task ShuffleMixAsync(MixDetail mix) =>
        PlayShuffledAsync(mix.Songs.Select(PlayerEntry.Discovered).ToList(), new PlaySource(PlaySourceKind.Mix, mix.Mix.Id, mix.Mix.Name));

    /// <summary>Adds a mix's songs to the queue, next or at the end (#335).</summary>
    public Task QueueMixAsync(MixDetail mix, bool next) =>
        AddAsync(mix.Songs.Select(PlayerEntry.Discovered).ToList(), next, new PlaySource(PlaySourceKind.Mix, mix.Mix.Id, mix.Mix.Name));

    /// <summary>
    /// Replaces the queue with a radio started from a song, album, artist or playlist, and plays it. It keeps itself
    /// topped up as it plays, and never runs out.
    /// </summary>
    public async Task StartRadioAsync(Guid seedId)
    {
        Error = null;
        try
        {
            if (await _api.NextRadioAsync(new RadioNext(seedId, [], RadioTake)) is not { Songs.Count: > 0 } batch)
            {
                Error = "There's nothing to make a radio from yet.";
                Changed?.Invoke();
                return;
            }
            await PlayAsync(batch.Songs.Select(PlayerEntry.Discovered).ToList(), from: RadioSource(seedId, batch));
        }
        catch (Exception e) when (e is HttpRequestException or MelodexApiException)
        {
            Error = e.Message;
            Changed?.Invoke();
        }
    }

    private static PlaySource RadioSource(Guid seedId, RadioBatch batch) => new(PlaySourceKind.Radio, seedId, $"{batch.Name} radio");

    /// <summary>
    /// Keeps a radio a few songs ahead of the one playing. A queue that isn't a radio, on its last song with nothing
    /// repeating, carries on as one from that song when autoplay is on.
    /// </summary>
    private async Task TopUpAsync()
    {
        if (_toppingUp || _owner is null || Now is null || _queue.Count - Current - 1 >= RadioAhead)
            return;
        var last = _queue[^1];
        Guid seed;
        if (last.RadioSeed is { } radio)
            seed = radio;
        else if (Current == _queue.Count - 1 && Repeat == RepeatMode.Off && !_noRadio.Contains(last.TrackId) && last.FileId is null
                 && (await RadioSettingsAsync()).Autoplay)
            seed = last.TrackId;
        else
            return;
        _toppingUp = true;
        try
        {
            // What this radio has queued, so none comes again; the latest steer what's next.
            var recent = _queue.Where(e => e.RadioSeed == seed).Select(e => e.TrackId).TakeLast(100).ToList();
            if (last.RadioSeed is null)
                recent.Add(last.TrackId);
            var batch = await _api.NextRadioAsync(new RadioNext(seed, recent, RadioTake));
            if (batch is not { Songs.Count: > 0 })
            {
                _noRadio.Add(seed);
                return;
            }
            if (_queue.Count == 0 || !ReferenceEquals(_queue[^1], last))
                return;
            await AddAsync(batch.Songs.Select(PlayerEntry.Discovered).ToList(), from: RadioSource(seed, batch));
        }
        catch (Exception e) when (e is HttpRequestException or MelodexApiException)
        {
            // Tried again with the next change.
        }
        finally
        {
            _toppingUp = false;
        }
    }

    /// <summary>This person's radio settings, asked for again every so often.</summary>
    public async Task<RadioSettings> RadioSettingsAsync()
    {
        if (_radioSettings is null || DateTime.UtcNow - _radioSettingsAt > TimeSpan.FromMinutes(10))
        {
            _radioSettingsAt = DateTime.UtcNow;
            try
            {
                _radioSettings = await _api.GetRadioSettingsAsync();
            }
            catch (Exception e) when (e is HttpRequestException or MelodexApiException)
            {
                _radioSettings ??= new RadioSettings(Autoplay: false);
            }
        }
        return _radioSettings;
    }

    /// <summary>The radio settings were changed here: they count at once.</summary>
    public void RadioSettingsChanged(RadioSettings settings) => (_radioSettings, _radioSettingsAt) = (settings, DateTime.UtcNow);

    /// <summary>A radio's song skipped in its first half minute: radios steer away from it and songs like it.</summary>
    private void NoteSkip()
    {
        if (_owner is not null && Now is { RadioSeed: not null, Waiting: false, Unplayable: false } now && Playing && Position < QuickSkip
            && Duration - Position > 5)
            _ = TellAsync(() => _api.SkipRadioSongAsync(now.TrackId));
    }

    /// <summary>
    /// Replaces the queue and starts playing it, from the song picked, or from the top. When shuffling, the song
    /// picked comes first and the rest follow in a random order, whichever it is, the first included (#399); played from
    /// the top, all of it is in a random order.
    /// </summary>
    public async Task PlayAsync(IReadOnlyList<PlayerEntry> entries, int? start = null, PlaySource? from = null)
    {
        var at = start ?? 0;
        Trace($"play {entries.Count} songs from {at}: {(at >= 0 && at < entries.Count ? entries[at].Title : "")}");
        await LoadModesAsync();
        Tag(entries, from);
        _queue.Clear();
        _queue.AddRange(entries);
        Current = entries.Count == 0 ? -1 : Math.Clamp(at, 0, entries.Count - 1);
        _ordered = null;
        _resumeAt = null;
        // A radio comes in its own order: what it was started from first.
        if (Shuffle && Current >= 0 && from?.Kind != PlaySourceKind.Radio)
        {
            _ordered = [.. _queue];
            var first = start is not null ? _queue[Current] : null;
            var rest = _queue.Where(e => e != first).OrderBy(_ => Random.Shared.Next()).ToList();
            _queue.Clear();
            if (first is not null)
                _queue.Add(first);
            _queue.AddRange(rest);
            Current = 0;
        }
        // Shown at once, loading if it's still to be fetched, rather than once the server's answered (#309).
        TimeChanged?.Invoke();
        await StartAsync();
    }

    /// <summary>Adds to the end of the queue, or after what's playing, starting it if nothing's playing.</summary>
    public async Task AddAsync(IReadOnlyList<PlayerEntry> entries, bool next = false, PlaySource? from = null)
    {
        await LoadModesAsync();
        Tag(entries, from);
        if (next && Now is { } now)
        {
            _queue.InsertRange(Current + 1, entries);
            _ordered?.InsertRange(_ordered.IndexOf(now) + 1, entries);
            Changed?.Invoke();
            return;
        }
        _queue.AddRange(entries);
        _ordered?.AddRange(entries);
        if (Now is null && entries.Count > 0)
        {
            Current = _queue.Count - entries.Count;
            await StartAsync();
            return;
        }
        Changed?.Invoke();
    }

    // Where the songs were played from, for those that don't already say.
    private static void Tag(IReadOnlyList<PlayerEntry> entries, PlaySource? from)
    {
        if (from is null)
            return;
        foreach (var entry in entries)
            entry.From ??= from;
    }

    /// <summary>
    /// Shuffles what's to come, or puts the queue back in the order it was given, carrying on from the same song.
    /// </summary>
    public async Task SetShuffleAsync(bool on)
    {
        Shuffle = on;
        await _prefs.SetAsync("player.shuffle", on);
        if (on && _queue.Count > 0)
        {
            _ordered = [.. _queue];
            var upcoming = _queue.Skip(Current + 1).OrderBy(_ => Random.Shared.Next()).ToList();
            _queue.RemoveRange(Current + 1, _queue.Count - Current - 1);
            _queue.AddRange(upcoming);
        }
        else if (!on && _ordered is { } ordered)
        {
            var now = Now;
            var kept = ordered.Where(_queue.Contains).ToList();
            _queue.Clear();
            _queue.AddRange(kept);
            Current = now is null ? -1 : _queue.IndexOf(now);
            _ordered = null;
        }
        Changed?.Invoke();
    }

    /// <summary>Off, then the whole queue, then the one song, then off again.</summary>
    public async Task CycleRepeatAsync()
    {
        Repeat = Repeat switch { RepeatMode.Off => RepeatMode.All, RepeatMode.All => RepeatMode.One, _ => RepeatMode.Off };
        await _prefs.SetAsync("player.repeat", Repeat);
        Changed?.Invoke();
    }

    private async Task LoadModesAsync()
    {
        if (_modesLoaded)
            return;
        _modesLoaded = true;
        Shuffle = await _prefs.GetAsync("player.shuffle", false);
        Repeat = await _prefs.GetAsync("player.repeat", RepeatMode.Off);
    }

    // ---- Controls ----

    public async Task ToggleAsync()
    {
        if (Now is null)
            return;
        // A queue picked up after a reload hasn't loaded its song yet.
        if (_audio is null || _resumeAt is not null)
        {
            await StartAsync();
            return;
        }
        if (Playing)
            await _audio.InvokeVoidAsync("pause");
        else if (Now.Waiting || Now.Unplayable)
            await StartAsync();
        else
            await _audio.InvokeVoidAsync("play");
    }

    /// <summary>On to the next song, or round to the first when repeating the queue.</summary>
    public Task NextAsync()
    {
        Trace("next");
        NoteSkip();
        return JumpAsync(Current + 1 >= _queue.Count && Repeat != RepeatMode.Off ? 0 : Current + 1);
    }

    /// <summary>Back to the start of this track, or to the one before if it's only just started.</summary>
    public async Task PreviousAsync()
    {
        Trace("previous");
        if (Now is null)
        {
            // The queue ran out: back to its last song.
            if (_queue.Count > 0)
                await JumpAsync(_queue.Count - 1);
        }
        else if (Position > 3 && _audio is not null)
            await SeekAsync(0);
        else
            await JumpAsync(Current == 0 && Repeat != RepeatMode.Off ? _queue.Count - 1 : Math.Max(Current - 1, 0));
    }

    public async Task JumpAsync(int index)
    {
        if (index >= _queue.Count)
        {
            await StopAsync();
            return;
        }
        // Where a queue picked up after a reload was left is for its song alone: another starts from its beginning (#105).
        if (index != Current)
            _resumeAt = null;
        Current = index;
        Trace($"jump to {index}: {Now?.Title}");
        // Shown chosen at once, while it's found: quick skips each show, rather than all at once when they're done.
        Changed?.Invoke();
        await StartAsync();
    }

    public async Task SeekAsync(double seconds)
    {
        Position = seconds;
        // Not loaded yet, after a reload: it starts from there when played.
        if (_resumeAt is not null)
            _resumeAt = seconds;
        else if (_audio is not null)
            await _audio.InvokeVoidAsync("seek", seconds);
        TimeChanged?.Invoke();
    }

    public async Task RemoveAsync(int index)
    {
        if (index < 0 || index >= _queue.Count)
            return;
        _ordered?.Remove(_queue[index]);
        _queue.RemoveAt(index);
        if (index < Current)
            Current--;
        else if (index == Current)
        {
            await JumpAsync(Current);
            return;
        }
        Changed?.Invoke();
    }

    /// <summary>
    /// Moves a song a step up or down the queue (-1 or 1), or to the top or bottom (<see cref="int.MinValue"/> or
    /// <see cref="int.MaxValue"/>), as a song's menu asks.
    /// </summary>
    public void MoveBy(int index, int by) =>
        Move(index, Math.Clamp(by is int.MinValue or int.MaxValue ? by : index + by, 0, _queue.Count - 1));

    /// <summary>Moves a song in the queue to play after the one playing (#336).</summary>
    public void MoveNext(int index)
    {
        if (index != Current)
            Move(index, index < Current ? Current : Math.Min(Current + 1, _queue.Count - 1));
    }

    /// <summary>Moves a song in the queue, carrying on with the same one.</summary>
    public void Move(int from, int to)
    {
        if (from < 0 || from >= _queue.Count || to < 0 || to >= _queue.Count || from == to)
            return;
        var now = Now;
        var entry = _queue[from];
        _queue.RemoveAt(from);
        _queue.Insert(to, entry);
        Current = now is null ? -1 : _queue.IndexOf(now);
        Changed?.Invoke();
    }

    /// <summary>Stops and empties the queue, which hides the player bar.</summary>
    public async Task ClearAsync()
    {
        _queue.Clear();
        _ordered = null;
        _resumeAt = null;
        // With nothing left to play, there's no player to show.
        Expanded = false;
        await StopAsync();
    }

    /// <summary>Adds a listen-now track to the library, from the file it already has.</summary>
    /// <summary>A listen-now song that can still be kept: ready to play, or on its way.</summary>
    public static bool Keepable(PlayerEntry entry) => entry.ListenId is not null
        && entry.ListenState is ListenNowState.Playable or ListenNowState.Requested or ListenNowState.Fetching;

    /// <summary>
    /// Keeps a listen-now song: added to the library now if it's ready to play, else as soon as it is, while this
    /// browser has it in the queue (#348).
    /// </summary>
    public Task KeepAsync(PlayerEntry entry)
    {
        if (entry.ListenState == ListenNowState.Playable)
            return AddToLibraryAsync(entry);
        if (Keepable(entry))
        {
            entry.KeepWhenReady = true;
            Changed?.Invoke();
        }
        return Task.CompletedTask;
    }

    public async Task AddToLibraryAsync(PlayerEntry entry)
    {
        entry.KeepWhenReady = false;
        if (entry.ListenId is not { } id)
            return;
        try
        {
            var item = await _api.AddListeningAsync(id);
            entry.Update(item);
            Announced(item);
        }
        catch (MelodexApiException e)
        {
            entry.Detail = e.Message;
        }
        Changed?.Invoke();
    }

    // ---- Playing ----

    // ---- Gapless: the next song loaded ahead, to start as this one ends ----

    private PlayerEntry? _prepared;
    private int _preparedToken;
    private double? _preparedLength;
    private PlaybackSettings? _playback;
    private DateTime _playbackAt;

    // Playback's settings, asked for again every so often, or once they're saved here.
    private async Task<PlaybackSettings> PlaybackAsync()
    {
        if (_playback is null || DateTime.UtcNow - _playbackAt > TimeSpan.FromMinutes(10))
        {
            _playbackAt = DateTime.UtcNow;
            try
            {
                _playback = (await _api.GetPlaybackAsync());
            }
            catch (Exception e) when (e is HttpRequestException or MelodexApiException)
            {
                _playback ??= new PlaybackSettings { Gapless = GaplessPlayback.Off };
            }
        }
        return _playback;
    }

    /// <summary>Playback's settings were saved: they count from the next song.</summary>
    public void PlaybackChanged(PlaybackSettings settings) => (_playback, _playbackAt, _connection) = (settings, DateTime.UtcNow, null);

    // ---- The quality songs are sent in, by connection (#376) ----

    /// <summary>What the song playing is sent as, when it's made smaller for the connection, such as "Opus 160 kbps, from FLAC".</summary>
    public string? Sending { get; private set; }

    private HomeConnection? _connection;
    private DateTime _connectionAt;

    // Home or away, as the server sees it: asked again every couple of minutes, as a phone moves between networks.
    private async Task<bool> HomeAsync()
    {
        if (_connection is null || DateTime.UtcNow - _connectionAt > TimeSpan.FromMinutes(2))
        {
            try
            {
                _connection = await _api.GetConnectionAsync();
                _connectionAt = DateTime.UtcNow;
            }
            catch (Exception e) when (e is HttpRequestException or MelodexApiException or TaskCanceledException)
            {
                // Taken as home, where songs come as they are, until it can be asked.
                return _connection?.Home ?? true;
            }
        }
        return _connection.Home;
    }

    /// <summary>
    /// The song's stream, saying the network where the browser does: the server chooses the quality for it, by Playback's
    /// settings. What it'll choose is worked out here the same way, for what the player says it's sent as. An upgrade's held
    /// original is heard as it is, to compare.
    /// </summary>
    private async Task<(string? Url, string? MediaType, StreamQuality Quality)> ForConnectionAsync(PlayerEntry entry, string? url, string? mediaType)
    {
        if (url is null || entry.HeldId is not null || !url.Contains("/stream?", StringComparison.Ordinal))
            return (url, mediaType, StreamQuality.Original);
        var network = await NetworkAsync();
        if (network is not null)
            url += $"&network={Uri.EscapeDataString(network)}";
        var settings = await PlaybackAsync();
        if (settings is { OnWifi: StreamQuality.Original, OnMobileData: StreamQuality.Original } && (!settings.LowerAway || settings.Away == StreamQuality.Original))
            return (url, mediaType, StreamQuality.Original);
        var quality = StreamQualities.For(settings, await HomeAsync(), network);
        return quality == StreamQuality.Original ? (url, mediaType, quality) : (url, "audio/ogg; codecs=opus", quality);
    }

    /// <summary>What the browser says it's connected by, where it says: wifi, cellular and the like.</summary>
    public async Task<string?> NetworkAsync()
    {
        try
        {
            return await (await AudioAsync()).InvokeAsync<string?>("network");
        }
        catch (JSException)
        {
            return null;
        }
    }

    // What a song made smaller is said to be sent as: only for lossless, which always is.
    private static string? SendingName(StreamQuality quality, string? mediaType)
    {
        if (quality == StreamQuality.Original)
            return null;
        var from = mediaType switch
        {
            { } t when t.Contains("flac", StringComparison.OrdinalIgnoreCase) => "FLAC",
            { } t when t.Contains("alac", StringComparison.OrdinalIgnoreCase) => "ALAC",
            { } t when t.Contains("wav", StringComparison.OrdinalIgnoreCase) => "WAV",
            _ => null,
        };
        return from is null ? null : $"{quality.Name()}, from {from}";
    }

    /// <summary>How much the song's volume is turned down, or up, to even it out, as the settings say: 1 to leave it.</summary>
    private double Level(PlayerEntry entry)
    {
        var levelling = _playback?.Levelling ?? VolumeLevelling.Track;
        if (levelling == VolumeLevelling.Off || entry.Gain is not { } gain)
            return 1;
        var (db, peak) = levelling == VolumeLevelling.Album && gain.AlbumGain is not null || gain.TrackGain is null
            ? (gain.AlbumGain, gain.AlbumPeak)
            : (gain.TrackGain, gain.TrackPeak);
        if (db is null)
            return 1;
        // Never so far up that its loudest moment is past full scale.
        var factor = Math.Pow(10, db.Value / 20);
        return peak is > 0 ? Math.Min(factor, 1 / peak.Value) : factor;
    }

    /// <summary>The song to load ahead, if the settings say this one and the next run into each other.</summary>
    private PlayerEntry? GaplessNext(GaplessPlayback gapless)
    {
        if (gapless == GaplessPlayback.Off || Repeat == RepeatMode.One || _resumeAt is not null || Now is not { Waiting: false, Unplayable: false } now)
            return null;
        var index = Current + 1 < _queue.Count ? Current + 1 : Repeat == RepeatMode.All ? 0 : -1;
        if (index < 0 || index == Current || _queue[index] is not { Waiting: false, Unplayable: false } next)
            return null;
        return gapless == GaplessPlayback.Always || next.AlbumId is { } album && album == now.AlbumId ? next : null;
    }

    /// <summary>Has the script load the song after this one ahead, or forget one that's no longer next.</summary>
    private async Task PrepareNextAsync()
    {
        if (_audio is null)
            return;
        var next = GaplessNext((await PlaybackAsync()).Gapless);
        if (ReferenceEquals(next, _prepared))
            return;
        _prepared = next;
        var token = ++_preparedToken;
        try
        {
            if (next is null)
            {
                await _audio.InvokeVoidAsync("unprepare");
                return;
            }
            var (url, mediaType, length) = await SourceAsync(next);
            (url, mediaType, _) = await ForConnectionAsync(next, url, mediaType);
            if (token != _preparedToken)
                return;
            if (url is null || !await _audio.InvokeAsync<bool>("canPlay", mediaType))
            {
                await _audio.InvokeVoidAsync("unprepare");
                return;
            }
            _preparedLength = length;
            await _audio.InvokeVoidAsync("prepare", url, Meta(next), token, length, Level(next));
        }
        catch (JSException)
        {
            // Played the usual way when it comes.
        }
    }

    /// <summary>Whether the full-screen player's visualiser is showing, so the next song's bars are made ahead of it.</summary>
    public bool Visualising
    {
        get => _visualising;
        set
        {
            if (value && !_visualising)
                _ = WarmNextAsync();
            _visualising = value;
        }
    }

    private bool _visualising;

    /// <summary>Has the server make the visualiser's bars for the song after this one, so they're there when it plays.</summary>
    private async Task WarmNextAsync()
    {
        var next = Repeat == RepeatMode.One ? -1 : Current + 1 < _queue.Count ? Current + 1 : Repeat == RepeatMode.All ? 0 : -1;
        // A held original has no bars of its own to make.
        if (next < 0 || next == Current || _queue[next] is not { Unplayable: false, HeldId: null } entry)
            return;
        try
        {
            // The same answer the next song is loaded ahead with, not another ask for it at the same moment (#374).
            var (url, _, _) = await SourceAsync(entry);
            if (url is not null)
                await _api.WarmSpectrumAsync(url);
        }
        catch (Exception e) when (e is HttpRequestException or MelodexApiException or TaskCanceledException)
        {
            // Made when it plays instead.
        }
    }

    /// <summary>Plays <see cref="Current"/>, skipping tracks that can't be played, or waits if it's still being fetched.</summary>
    private async Task StartAsync()
    {
        // A newer start (a click, or the next track) wins over one still waiting on the API.
        var attempt = ++_starting;
        _choosing = attempt;
        try
        {
            while (Now is { } entry)
            {
                var sourcing = SourceAsync(entry);
                // Shown at its start while it's found, the song before stopped: left playing, quick skips each played a
                // moment of a song passed by, whose own was found first. It's shown loading meanwhile, not paused (#309).
                if (!sourcing.IsCompleted)
                {
                    _finding = true;
                    TimeChanged?.Invoke();
                    if (_audio is not null)
                        await _audio.InvokeVoidAsync("hold", Meta(entry), entry.DurationSeconds);
                }
                var (url, mediaType, length) = await sourcing;
                var original = mediaType;
                (url, mediaType, var quality) = await ForConnectionAsync(entry, url, mediaType);
                if (attempt != _starting)
                    return;
                Sending = SendingName(quality, original);
                _finding = false;
                Trace($"{entry.Title}: {(url is null ? "no stream" : "a stream")}{(entry.Waiting ? ", waiting" : "")}{(entry.Unplayable ? $", unplayable: {entry.Detail}" : "")}");
                if (url is not null)
                {
                    var audio = await AudioAsync();
                    if (await audio.InvokeAsync<bool>("canPlay", mediaType))
                    {
                        Position = 0;
                        _length = length;
                        Duration = length ?? entry.DurationSeconds ?? 0;
                        // Loaded ahead again as it plays: a start of the next song that this overtook took the spare with it.
                        _prepared = null;
                        Begin(entry, _resumeAt ?? 0);
                        var playback = await PlaybackAsync();
                        // Loading until the script hears it can play, or that it's playing; it says at once if it's there already.
                        _buffering = true;
                        // Its bars fetched with it where the server keeps them already, so the full-screen player has them at once (#430).
                        await audio.InvokeVoidAsync("load", url, Meta(entry), length, Level(entry), playback.Visualiser == VisualiserBars.WhenMatching);
                        if (_visualising)
                            _ = WarmNextAsync();
                        if (_resumeAt is { } at)
                        {
                            Position = at;
                            await audio.InvokeVoidAsync("seek", at);
                        }
                        _resumeAt = null;
                        break;
                    }
                    entry.Unplayable = true;
                    entry.Detail = $"Your browser can't play this file ({mediaType}).";
                }
                if (entry.Waiting)
                {
                    // Paused here until the server says it's ready; polling too, in case events are down. It's shown as what's
                    // playing meanwhile, the phone's controls too.
                    if (_audio is not null)
                        await _audio.InvokeVoidAsync("hold", Meta(entry), entry.DurationSeconds);
                    Playing = false;
                    _buffering = false;
                    Poll();
                    break;
                }
                if (Current + 1 >= _queue.Count)
                {
                    await StopAsync();
                    return;
                }
                Current++;
            }
        }
        finally
        {
            if (_choosing == attempt)
                _choosing = 0;
            if (_starting == attempt)
                _finding = false;
        }
        Changed?.Invoke();
    }

    /// <summary>A fresh stream URL for the entry, or null if it can't be played (yet), and how long its file plays if known.</summary>
    private async Task<(string? Url, string? MediaType, double? Length)> SourceAsync(PlayerEntry entry)
    {
        if (entry.Unplayable)
            return (null, null, null);
        if (_sources.TryGetValue(entry, out var known) && DateTime.UtcNow - known.At < SourceKept)
            return (known.Url, known.MediaType, known.Length);
        // Asked for once at a time: warming ahead and a skip to it share the one answer.
        if (!_fetching.TryGetValue(entry, out var fetching))
        {
            fetching = FetchAndKeepAsync(entry);
            // One that's answered already (a song not yet asked for has nothing to fetch) has forgotten itself: kept, its
            // answer would be given for ever, and the song passed over once it could play.
            if (!fetching.IsCompleted)
                _fetching.AddOrUpdate(entry, fetching);
        }
        return await fetching;
    }

    private async Task<(string? Url, string? MediaType, double? Length)> FetchAndKeepAsync(PlayerEntry entry)
    {
        try
        {
            var source = await FetchSourceAsync(entry);
            if (source.Url is not null)
                _sources.AddOrUpdate(entry, new Source(source.Url, source.MediaType, source.Length, DateTime.UtcNow));
            return source;
        }
        finally
        {
            _fetching.Remove(entry);
        }
    }

    private readonly ConditionalWeakTable<PlayerEntry, Task<(string? Url, string? MediaType, double? Length)>> _fetching = new();
    private PlayerEntry? _warmedAround;

    /// <summary>
    /// Asks ahead for the stream URLs of the songs either side of this one, as it starts: a skip soon after, on a locked
    /// phone where the page runs slowly, took seconds asking for its song first (#107).
    /// </summary>
    private async Task WarmAroundAsync()
    {
        if (Now is not { } now || ReferenceEquals(now, _warmedAround))
            return;
        _warmedAround = now;
        foreach (var index in new[] { Current + 1, Current - 1, Current + 2, Current + 3 })
        {
            if (index < 0 || index >= _queue.Count || !ReferenceEquals(Now, now))
                continue;
            if (_queue[index] is { Unplayable: false, Waiting: false } entry)
                await SourceAsync(entry);
        }
    }

    // Each song's stream URL, kept a while: a skip on a locked phone, where the page runs slowly, needn't ask for it
    // first (#103). The URLs last 12 hours, and a listen-now song stays at least an hour after it's played.
    private static readonly TimeSpan SourceKept = TimeSpan.FromMinutes(10);
    private readonly ConditionalWeakTable<PlayerEntry, Source> _sources = new();

    private sealed record Source(string Url, string? MediaType, double? Length, DateTime At);

    private async Task<(string? Url, string? MediaType, double? Length)> FetchSourceAsync(PlayerEntry entry)
    {
        // Asked for when it's near the song playing, and played once it's fetched.
        if (entry.Unfetched)
            return (null, null, null);
        try
        {
            if (entry.ListenId is { } id)
            {
                if (await _api.GetListeningAsync(id) is not { } item)
                {
                    entry.Unplayable = true;
                    return (null, null, null);
                }
                Update(entry, item);
                Announced(item);
                if (item.StreamUrl is not null)
                    return (item.StreamUrl, item.MediaType, entry.DurationSeconds = item.DurationSeconds ?? entry.DurationSeconds);
                if (item.State != ListenNowState.InLibrary)
                    return (null, null, null);
                // Added since: play it from the library.
            }
            var info = entry.HeldId is { } held ? _api.GetHeldPlayInfoAsync(held)
                : entry.FileId is { } file ? _api.GetFilePlayInfoAsync(file)
                : _api.GetPlayInfoAsync(entry.TrackId, entry.EditionId);
            if (await info is { } play)
            {
                entry.DurationSeconds = play.DurationSeconds ?? entry.DurationSeconds;
                entry.Gain = play.Gain;
                return (play.StreamUrl, play.MediaType, play.DurationSeconds);
            }
            entry.Unplayable = true;
            entry.Detail = entry.HeldId is null ? "It's no longer in your library." : "It's been deleted or put back.";
        }
        catch (HttpRequestException e)
        {
            entry.Unplayable = true;
            entry.Detail = e.Message;
        }
        return (null, null, null);
    }

    private async Task StopAsync()
    {
        Trace("stop");
        _starting++;
        Current = -1;
        Playing = false;
        _finding = _buffering = false;
        Position = Duration = 0;
        _length = null;
        StopPolling();
        if (_audio is not null)
            await _audio.InvokeVoidAsync("stop");
        Changed?.Invoke();
    }

    /// <summary>Whether songs can run into each other in this browser: not on iPhones and iPads before iOS 17.1 (#107, #109).</summary>
    public async Task<bool> GaplessWorksAsync() => await (await AudioAsync()).InvokeAsync<bool>("gaplessWorks");

    /// <summary>Whether songs' volume can be evened out in this browser: not on iPhones and iPads, whose volume is the phone's own (#23).</summary>
    public async Task<bool> VolumeWorksAsync() => await (await AudioAsync()).InvokeAsync<bool>("volumeWorks");

    // What the phone's controls and the script are told of a song.
    private static object Meta(PlayerEntry entry) => new { title = entry.Title, artist = entry.ArtistCredit, album = entry.AlbumTitle, cover = CoverSizes.Sized(entry.CoverUrl, 512) };

    // The player's steps, in the trail the script keeps of a phone's stream, put in the server's log if the stream goes
    // wrong there (#109).
    private void Trace(string step)
    {
        if (_audio is { } audio)
            _ = CallQuietlyAsync(audio, "trace", step);
    }

    private static async Task CallQuietlyAsync(IJSObjectReference audio, string name, string text)
    {
        try
        {
            await audio.InvokeVoidAsync(name, text);
        }
        catch (Exception e) when (e is JSException or JSDisconnectedException or ObjectDisposedException or TaskCanceledException)
        {
        }
    }

    private async Task<IJSObjectReference> AudioAsync()
    {
        if (_audio is null)
        {
            _audio = await _js.InvokeAsync<IJSObjectReference>("import", "./js/player.js");
            _self = DotNetObjectReference.Create(this);
            await _audio.InvokeVoidAsync("init", _self);
        }
        return _audio;
    }

    // ---- Keeping listen-now tracks current ----

    private void OnEvent(string type)
    {
        if (type is "listen" or "connected")
            _ = RefreshListeningAsync();
        if (type is "queue" or "connected")
            _ = PickUpAsync();
    }

    private async Task RefreshListeningAsync()
    {
        if (_announcing.Count == 0 && !_queue.Any(e => e.ListenId is not null && e.ListenState is not (ListenNowState.InLibrary or ListenNowState.Expired)))
        {
            StopPolling();
            return;
        }
        IReadOnlyList<ListenNowInfo> items;
        // Events come close together as a song is filed: an answer overtaken by a later one is dropped, so an older
        // "being added" can't land after "in the library" and stay.
        var asked = ++_listenAsked;
        try
        {
            _listeningAt = DateTime.UtcNow;
            items = await _api.ListListeningAsync(all: true);
        }
        catch (HttpRequestException)
        {
            return;
        }
        if (asked != _listenAsked)
            return;
        var byId = items.ToDictionary(i => i.Id);
        var wasWaiting = Now?.Waiting == true;
        foreach (var entry in _queue)
            if (entry.ListenId is { } id && byId.TryGetValue(id, out var item))
            {
                Update(entry, item);
                if (entry.KeepWhenReady && entry.ListenState == ListenNowState.Playable)
                    _ = AddToLibraryAsync(entry);
                else if (entry.KeepWhenReady && !Keepable(entry))
                    entry.KeepWhenReady = false;
            }
        // One no longer listed can't be told of.
        foreach (var id in _announcing.Keys.Where(id => !byId.ContainsKey(id)).ToList())
            _announcing.Remove(id);
        foreach (var item in items.Where(i => _announcing.ContainsKey(i.Id)))
            Announced(item);
        // Kept polling while anything's still on its way, in case events are down: a queue picked up here, whose song
        // is still being fetched, wasn't polled for at all, and showed what it knew when it was picked up (#309).
        if (_announcing.Count == 0 && !_queue.Any(e => e.ListenId is not null && (e.Waiting || e.ListenState == ListenNowState.Importing)))
            StopPolling();
        else
            Poll();
        if (wasWaiting && Now is { Waiting: false })
            await StartAsync();
        else
            Changed?.Invoke();
    }

    // Listen-now tracks are followed by the event feed's "listen" events (#373); asked for every few seconds only
    // without it, and otherwise once a minute in case one was missed.
    private void Poll() => _poll ??= new Timer(_ =>
    {
        if (!_events.Connected || DateTime.UtcNow - _listeningAt >= TimeSpan.FromMinutes(1))
            _ = RefreshListeningAsync();
    }, null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));

    // When listen-now tracks were last asked for, and how many times.
    private DateTime _listeningAt;
    private int _listenAsked;

    private void StopPolling()
    {
        _poll?.Dispose();
        _poll = null;
    }

    // ---- Listen now's notifications (#309) ----

    // Songs asked for here to listen to and still being fetched, by their listen-now ID: each has a notification, which
    // says so when it's ready or has failed.
    private readonly Dictionary<Guid, ListenNowInfo> _announcing = [];

    private static string NoticeKey(ListenNowInfo item) => $"listen:{item.Id}";

    // To the request in Activity, flashed, as the other fetches' notifications are.
    private static string NoticeHref(ListenNowInfo item) => $"activity/fetches?open={item.RequestId}";

    /// <summary>Listen now asked for these: those that need fetching get a notification that says so.</summary>
    private void Announce(IEnumerable<ListenNowInfo> items)
    {
        foreach (var item in items.Where(i => i.State is ListenNowState.Requested or ListenNowState.Fetching))
        {
            _announcing[item.Id] = item;
            _notices.Show(new Notice(NoticeKey(item), NoticeKind.Download, item.Title, "Fetching to listen…", NoticeHref(item), "listen", item.CoverUrl, Blank: true));
        }
        if (_announcing.Count > 0)
            Poll();
    }

    /// <summary>Its notification says it's ready, or that it failed, once it is; one still on its way is left as it is.</summary>
    private void Announced(ListenNowInfo item)
    {
        if (!_announcing.ContainsKey(item.Id) || item.State is ListenNowState.Requested or ListenNowState.Fetching)
            return;
        _announcing.Remove(item.Id);
        _notices.Show(item.State is ListenNowState.Failed or ListenNowState.Expired
            ? FailedNotice(NoticeKey(item), item.Title, item.Detail, NoticeHref(item), item.CoverUrl)
            : new Notice(NoticeKey(item), NoticeKind.Download, item.Title, "Ready to listen", NoticeHref(item), "listen", item.CoverUrl, Blank: true));
    }

    private static Notice FailedNotice(string key, string title, string? why, string? href, string? cover) =>
        new(key, NoticeKind.Download, title, "Couldn't be fetched to listen to" + (why is { Length: > 0 } ? $": {why.TrimEnd('.')}" : ""),
            href, "attention", cover, Failed: true);

    /// <summary>
    /// What the server says of a song in the queue fetched to listen to. The others fetched along with the one you're
    /// waiting on come quietly, but one that fails says so, rather than being skipped without a word when it's reached.
    /// </summary>
    private void Update(PlayerEntry entry, ListenNowInfo item)
    {
        var was = entry.ListenState;
        entry.Update(item);
        if (item.State == ListenNowState.Failed && was != ListenNowState.Failed && !_announcing.ContainsKey(item.Id))
            _notices.Show(FailedNotice(NoticeKey(item), item.Title, item.Detail, NoticeHref(item), item.CoverUrl));
    }

    /// <summary>A song in the queue that couldn't even be asked for: it says so.</summary>
    private void Failed(PlayerEntry entry) =>
        _notices.Show(FailedNotice($"listen:track:{entry.TrackId}", entry.Title, entry.Detail, null, entry.CoverUrl));

    // ---- From the audio element ----

    [JSInvokable]
    public void OnTime(double position, double duration)
    {
        Position = position;
        if (_length is > 0 and var length)
            Duration = length;
        else if (duration > 0)
            Duration = duration;
        TimeChanged?.Invoke();
        Hear(position);
        // Where it's got to is kept every so often, to pick up from after a reload or on a phone.
        if ((int)position / 15 != _savedSecond)
        {
            _savedSecond = (int)position / 15;
            _ = SaveAsync();
        }
    }

    /// <summary>A key pressed anywhere in the app, outside a text box: see the guide's list of shortcuts.</summary>
    [JSInvokable]
    public Task OnKey(string action) => action switch
    {
        "toggle" => ToggleAsync(),
        "next" => HasNext ? NextAsync() : Task.CompletedTask,
        "previous" => PreviousAsync(),
        // Not while it's loading, when the seek bar can't be used either (#309).
        "forward" when Now is not null && _resumeAt is null && !Loading => SeekAsync(Math.Min(Position + 10, Math.Max(Duration - 1, 0))),
        "back" when Now is not null && _resumeAt is null && !Loading => SeekAsync(Math.Max(Position - 10, 0)),
        "shuffle" => SetShuffleAsync(!Shuffle),
        "repeat" => CycleRepeatAsync(),
        _ => Task.CompletedTask,
    };

    // ---- Listening history (#2) ----

    // The song being listened to, how much of it has been heard, and where it had got to; and whether it's been recorded.
    private PlayerEntry? _hearing;
    private double _heard;
    private double _heardTo;
    private bool _recorded;

    /// <summary>A song started, from the start or picked up part way: it's playing now, and counts once enough is heard.</summary>
    private void Begin(PlayerEntry entry, double at)
    {
        (_hearing, _heard, _heardTo, _recorded) = (entry, 0, at, false);
        if (_owner is not null)
            _ = TellAsync(() => _api.SetNowPlayingAsync(PlayOf(entry, DateTime.UtcNow)));
    }

    /// <summary>
    /// Counts what's been heard, not where it's got to, so a seek doesn't make a play; once it's half the song or four
    /// minutes, it's a play.
    /// </summary>
    private void Hear(double position)
    {
        if (_hearing is not { } entry || !ReferenceEquals(entry, Now))
            return;
        var step = position - _heardTo;
        _heardTo = position;
        // A jump either way is a seek; the time comes about four times a second as it plays.
        if (step is > 0 and < 2 && Playing)
            _heard += step;
        if (_recorded || _owner is null || entry.HeldId is not null || Duration <= 0 || _heard < Math.Min(Duration / 2, 240))
            return;
        _recorded = true;
        var started = DateTime.UtcNow.AddSeconds(-position);
        _ = TellAsync(() => _api.RecordPlayAsync(PlayOf(entry, started)));
    }

    private RecordPlay PlayOf(PlayerEntry e, DateTime at) => new(
        e.TrackId, e.FileId, e.Title, e.ArtistCredit, e.ArtistId, e.AlbumId, e.AlbumTitle, e.CoverUrl, e.DurationSeconds ?? (Duration > 0 ? Duration : null),
        at, e.From);

    private static async Task TellAsync(Func<Task> call)
    {
        try
        {
            await call();
        }
        catch (Exception e) when (e is HttpRequestException or MelodexApiException)
        {
            // Someone who may not listen keeps no history; and one lost play isn't worth bothering anyone with.
        }
    }

    // ---- Kept per person, on the server ----

    // Where the queue was kept before it moved to the server (#7): read once, to move it there.
    private sealed record Saved(List<PlayerEntry> Queue, int Current, double Position, List<int>? Ordered);

    private string SavedKey => $"player.queue.{_owner:N}";

    // The queue as it was saved or picked up last (#370): what changes from it is all that's sent, the same isn't saved
    // again, and a queue isn't sent back where it came from. Songs is the server's name for its songs, null till it's
    // known; and when this browser saved it, so its own save isn't taken for another's.
    private sealed record KeptQueue(IReadOnlyList<PlayQueueItem> Items, int Current, double Position, IReadOnlyList<int>? Ordered, string? Songs)
    {
        public static readonly KeptQueue None = new([], -1, 0, null, null);
    }
    private KeptQueue? _kept;
    private DateTime? _savedAt;
    // Pick-ups started, so only the latest is taken up (#232).
    private int _pickUps;
    private Task? _saving;
    private bool _saveAgain;

    /// <summary>
    /// Picks up the queue this person left, here, in another browser or in a Subsonic player, paused where they were,
    /// and starts the keyboard shortcuts.
    /// </summary>
    public async Task AttachAsync(Guid? userId)
    {
        // Claimed before anything's awaited: the layout attaches once it's drawn and again as the sign-in is known, at
        // the same time, and both went on to load the queue (#374).
        if (userId is null || userId == _owner)
        {
            await AudioAsync();
            return;
        }
        _owner = userId;
        await AudioAsync();
        await LoadModesAsync();
        if (_queue.Count > 0)
            return;
        if (await LoadQueueAsync() is { } queue)
        {
            Adopt(queue);
            return;
        }
        // Kept in this browser before: moved to the server now.
        var saved = await _prefs.GetAsync<Saved?>(SavedKey, null);
        await _prefs.SetAsync<Saved?>(SavedKey, null);
        if (saved is not { Queue.Count: > 0 } || saved.Current < 0 || saved.Current >= saved.Queue.Count)
            return;
        Adopt(saved.Queue, saved.Current, saved.Position, saved.Ordered);
        await SaveAsync();
    }

    private async Task<PlayQueue?> LoadQueueAsync()
    {
        try
        {
            return await _api.GetPlayQueueAsync();
        }
        catch (Exception e) when (e is HttpRequestException or MelodexApiException)
        {
            // Someone who may not listen has none.
            return null;
        }
    }

    private void Adopt(PlayQueue queue)
    {
        _kept = new KeptQueue(queue.Items, queue.Current, queue.Position, queue.Ordered, queue.Songs);
        Adopt(queue.Items.Select(Entry).ToList(), queue.Current, queue.Position, queue.Ordered);
    }

    private void Adopt(List<PlayerEntry> entries, int current, double position, IReadOnlyList<int>? ordered)
    {
        _queue.Clear();
        _queue.AddRange(entries);
        // The order it was given in, while shuffled, as places in the queue.
        _ordered = ordered?.Where(i => i >= 0 && i < _queue.Count).Select(i => _queue[i]).ToList();
        Current = current >= 0 && current < _queue.Count ? current : _queue.Count > 0 ? 0 : -1;
        Position = position;
        Duration = Now?.DurationSeconds ?? 0;
        _resumeAt = Now is null ? null : position;
        _length = null;
        Changed?.Invoke();
        _ = RefreshListeningAsync();
    }

    /// <summary>
    /// The queue was saved somewhere: picked up here unless something's playing, so a phone can carry on from where the
    /// browser left off and the browser from the phone, without either interrupting the other.
    /// </summary>
    private async Task PickUpAsync()
    {
        if (_owner is null || Playing || _starting > 0)
            return;
        // A tab in the background can be held back from taking up the answers till it's shown again, then take them up
        // one after another: each but the latest is out of date, and would replay another device's playback (#232).
        var pickUp = ++_pickUps;
        // Only what stands for the songs comes first: they're fetched only if they've changed (#370).
        var state = await LoadStateAsync();
        if (pickUp != _pickUps || Playing || state is not null && state.ChangedAt == _savedAt)
            return;
        if (state is null)
        {
            if (_queue.Count == 0)
                return;
            _kept = KeptQueue.None;
            await StopForPickUpAsync();
            Adopt([], -1, 0, null);
            return;
        }
        if (_kept is { Songs: { } songs } kept && songs == state.Songs && kept.Items.Count == _queue.Count)
        {
            // The same songs: only where it's got to has moved.
            if (kept.Current == state.Current && Math.Floor(kept.Position) == Math.Floor(state.Position))
                return;
            await StopForPickUpAsync();
            if (pickUp != _pickUps)
                return;
            _kept = kept with { Current = state.Current, Position = state.Position };
            Adopt([.. _queue], state.Current, state.Position, kept.Ordered);
            return;
        }
        var queue = await LoadQueueAsync();
        if (pickUp != _pickUps || Playing || queue is null || queue.ChangedAt == _savedAt)
            return;
        await StopForPickUpAsync();
        if (pickUp == _pickUps)
            Adopt(queue);
    }

    private async Task<PlayQueueState?> LoadStateAsync()
    {
        try
        {
            return await _api.GetPlayQueueStateAsync();
        }
        catch (Exception e) when (e is HttpRequestException or MelodexApiException)
        {
            return null;
        }
    }

    // What's loaded in the audio element belongs to the queue being replaced.
    private async Task StopForPickUpAsync()
    {
        if (_audio is not null)
            await _audio.InvokeVoidAsync("stop");
    }

    private static PlayQueueItem Item(PlayerEntry e) => new(
        e.TrackId, e.Title, e.ArtistCredit, e.FileId, e.EditionId, e.ArtistId, e.AlbumId, e.AlbumTitle, e.CoverUrl, e.DurationSeconds, e.Missing, e.ListenId,
        e.From);

    private static PlayerEntry Entry(PlayQueueItem i) => new()
    {
        TrackId = i.TrackId, Title = i.Title, ArtistCredit = i.ArtistCredit, FileId = i.FileId, EditionId = i.EditionId, ArtistId = i.ArtistId,
        AlbumId = i.AlbumId, AlbumTitle = i.AlbumTitle, CoverUrl = i.CoverUrl, DurationSeconds = i.DurationSeconds, Missing = i.Missing, ListenId = i.ListenId,
        From = i.From,
    };

    /// <summary>Keeps the queue on the server, once whatever's being saved now has been.</summary>
    private Task SaveAsync()
    {
        if (_owner is null)
            return Task.CompletedTask;
        if (_saving is { IsCompleted: false })
        {
            _saveAgain = true;
            return _saving;
        }
        return _saving = SaveWhileChangedAsync();
    }

    private async Task SaveWhileChangedAsync()
    {
        do
        {
            _saveAgain = false;
            // Changes come in bursts: one save for each.
            await Task.Delay(300);
            var items = _queue.Select(Item).ToList();
            var current = _queue.Count == 0 ? -1 : Current;
            var position = _resumeAt ?? Position;
            var ordered = _ordered?.Select(e => _queue.IndexOf(e)).ToList();
            var now = new KeptQueue(items, current, position, ordered, null);
            if (_kept is { } before && Same(before, now))
                continue;
            try
            {
                var state = await SendAsync(_kept, now);
                _kept = now with { Songs = state?.Songs };
                _savedAt = state?.ChangedAt;
            }
            catch (Exception e) when (e is HttpRequestException or MelodexApiException)
            {
                // Tried again with the next change.
            }
        } while (_saveAgain);
    }

    // Where in a song is kept to the second.
    private static bool Same(KeptQueue a, KeptQueue b) =>
        a.Current == b.Current && Math.Floor(a.Position) == Math.Floor(b.Position) && SameOrder(a.Ordered, b.Ordered) && a.Items.SequenceEqual(b.Items);

    private static bool SameOrder(IReadOnlyList<int>? a, IReadOnlyList<int>? b) =>
        a is null || a.Count == 0 ? b is null || b.Count == 0 : b is not null && a.SequenceEqual(b);

    /// <summary>
    /// Sends what's changed since the queue was kept (#370): where it's playing, and the songs that changed as one
    /// splice or move. The whole queue goes only when there's nothing to change from, the server's has changed since,
    /// or most of it changed anyway.
    /// </summary>
    private async Task<PlayQueueState?> SendAsync(KeptQueue? before, KeptQueue now)
    {
        if (now.Items.Count == 0)
            return await _api.SavePlayQueueBrieflyAsync(new SavePlayQueue([], -1, 0));
        if (before is { Songs: { } songs } && QueueChanges.Between(before.Items, now.Items) is { } change)
        {
            var ordered = SameOrder(before.Ordered, now.Ordered) && change.Splice is null ? null : now.Ordered ?? [];
            var changed = await _api.ChangePlayQueueAsync(
                new ChangePlayQueue(songs, now.Current, now.Position, change.Splice, change.Move, ordered));
            if (changed is not null)
                return changed;
        }
        return await _api.SavePlayQueueBrieflyAsync(new SavePlayQueue([.. now.Items], now.Current, now.Position, now.Ordered));
    }

    [JSInvokable]
    public void OnPlaying(bool playing)
    {
        Playing = playing;
        Changed?.Invoke();
    }

    /// <summary>The song's audio is loading or has stopped to buffer, or it's got enough to play (#309).</summary>
    [JSInvokable]
    public void OnLoading(bool loading)
    {
        if (_buffering == loading)
            return;
        _buffering = loading;
        TimeChanged?.Invoke();
    }

    /// <summary>
    /// The script started the song it had loaded ahead, as the one before ended, with no gap: it's what's playing now.
    /// One loaded for a queue that's changed since is out of date, and the script is told so before it ends; if it
    /// went on anyway, the song after this one is played as usual.
    /// </summary>
    [JSInvokable]
    public Task OnAdvanced(int token)
    {
        Trace($"advanced to {token} (prepared {_preparedToken}){(_choosing != 0 ? ", ignored while choosing" : "")}");
        if (_choosing != 0)
            return Task.CompletedTask;
        if (token != _preparedToken || _prepared is not { } entry || _queue.IndexOf(entry) is var index && index < 0)
            return NextAsync();
        _starting++;
        _prepared = null;
        Current = index;
        Position = 0;
        _length = _preparedLength;
        Duration = _preparedLength ?? entry.DurationSeconds ?? 0;
        Begin(entry, 0);
        Changed?.Invoke();
        return Task.CompletedTask;
    }

    /// <summary>A song finished: the same again when repeating one, otherwise the next.</summary>
    [JSInvokable]
    public Task OnEnded()
    {
        Trace($"ended {Now?.Title}{(_choosing != 0 ? ", ignored while choosing" : "")}");
        return _choosing != 0 ? Task.CompletedTask : Repeat == RepeatMode.One && Now is not null ? StartAsync() : NextAsync();
    }

    [JSInvokable]
    public Task OnError(string message)
    {
        Trace($"error {message}{(_choosing != 0 ? ", ignored while choosing" : "")}");
        if (_choosing != 0)
            return Task.CompletedTask;
        if (Now is { } entry)
        {
            entry.Unplayable = true;
            entry.Detail = message;
        }
        // Not round again when repeating, or a queue that can't be played would go round for ever.
        return JumpAsync(Current + 1);
    }

    [JSInvokable]
    public Task OnRemote(string action)
    {
        Trace($"remote {action}");
        return action == "next" ? NextAsync() : PreviousAsync();
    }

    public async ValueTask DisposeAsync()
    {
        _events.Received -= OnEvent;
        StopPolling();
        if (_audio is not null)
            await _audio.DisposeAsync();
        _self?.Dispose();
    }
}
