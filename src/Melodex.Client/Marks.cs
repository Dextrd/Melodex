namespace Melodex.Client;

/// <summary>What a star or rating is on.</summary>
public enum MarkKind
{
    /// <summary>A song, by its track ID: a file of your own goes by its file's.</summary>
    Song,
    Album,
    Artist,
}

/// <summary>A star or rating you've given a song, album or artist in your library (#7). Each person has their own.</summary>
/// <param name="StarredAt">When it was starred; null if it isn't.</param>
/// <param name="Rating">1 to 5; null if it isn't rated.</param>
public sealed record ItemMark(MarkKind Kind, Guid Id, DateTime? StarredAt, int? Rating);

/// <summary>Body of <c>PUT /marks/{kind}/{id}</c>: what to change, leaving out what stays as it is.</summary>
/// <param name="Starred">Star it, or take its star away.</param>
/// <param name="Rating">1 to 5, or 0 to take its rating away.</param>
public sealed record SetMark(bool? Starred = null, int? Rating = null);

/// <summary>A song in your play queue, with what a player shows of it, so the queue can be shown before anything loads.</summary>
/// <param name="TrackId">The song: its track ID, or a file of your own's file ID.</param>
/// <param name="FileId">A file of your own that no catalogue knows.</param>
/// <param name="EditionId">The edition it was queued from.</param>
/// <param name="Missing">Not in the library: it's fetched to listen to as the queue comes near it. Subsonic players don't see these.</param>
/// <param name="ListenId">Fetched to listen to: its listen-now track. Subsonic players don't see these either.</param>
/// <param name="From">What it was played from, for listening history.</param>
public sealed record PlayQueueItem(
    Guid TrackId,
    string Title,
    string ArtistCredit,
    Guid? FileId = null,
    Guid? EditionId = null,
    Guid? ArtistId = null,
    Guid? AlbumId = null,
    string? AlbumTitle = null,
    string? CoverUrl = null,
    double? DurationSeconds = null,
    bool Missing = false,
    Guid? ListenId = null,
    PlaySource? From = null);

/// <summary>
/// Your play queue, kept on the server (#7): the web player and Subsonic players share it, so one picks up where the
/// other left off.
/// </summary>
/// <param name="Current">The place in <paramref name="Items"/> of the song playing, or -1.</param>
/// <param name="Position">How far into it, in seconds.</param>
/// <param name="Ordered">While shuffled, the order it was given in, as places in <paramref name="Items"/>, so shuffle can be turned off.</param>
/// <param name="ChangedBy">What saved it last: <c>web</c>, or a Subsonic player's name.</param>
/// <param name="Songs">Stands for its songs and their order, as <see cref="PlayQueueState.Songs"/> does.</param>
public sealed record PlayQueue(
    IReadOnlyList<PlayQueueItem> Items,
    int Current,
    double Position,
    IReadOnlyList<int>? Ordered,
    DateTime ChangedAt,
    string ChangedBy,
    string? Songs = null);

/// <summary>
/// Your play queue without its songs (#370), from <c>GET /player/queue?brief=true</c> and in answer to saving or changing
/// it: enough to tell what changed, so the songs are fetched again only when they have.
/// </summary>
/// <param name="Current">The place of the song playing, or -1.</param>
/// <param name="Position">How far into it, in seconds.</param>
/// <param name="Count">How many songs it has.</param>
/// <param name="Songs">
/// Stands for its songs and their shuffled order: the same while they're the same, and different once they change.
/// A change to the queue names the one it was made to.
/// </param>
public sealed record PlayQueueState(int Current, double Position, int Count, string Songs, DateTime ChangedAt, string ChangedBy);

/// <summary>
/// Body of <c>PATCH /player/queue</c> (#370): a change to the queue, made by sending only what changed. Moving to another
/// song or place sends that alone; songs added, taken away or replaced are one <see cref="Splice"/>, and songs dragged
/// elsewhere one <see cref="Move"/>.
/// </summary>
/// <param name="Songs">The <see cref="PlayQueueState.Songs"/> of the queue this changes: if it's changed since, the change is refused (409).</param>
/// <param name="Current">The place of the song playing afterwards, or -1.</param>
/// <param name="Position">How far into it, in seconds.</param>
/// <param name="Ordered">While shuffled, the order it was given in, as places, if that's changed; empty once it isn't shuffled; null if it's as it was.</param>
/// <param name="Client">Who's changing it, shown as <see cref="PlayQueue.ChangedBy"/>; <c>web</c> if left out.</param>
public sealed record ChangePlayQueue(
    string Songs,
    int Current,
    double Position,
    QueueSplice? Splice = null,
    QueueMove? Move = null,
    IReadOnlyList<int>? Ordered = null,
    string? Client = null);

/// <summary>From place <paramref name="At"/>, <paramref name="Remove"/> songs taken away and <paramref name="Insert"/> put in their place.</summary>
public sealed record QueueSplice(int At, int Remove, IReadOnlyList<PlayQueueItem> Insert);

/// <summary><paramref name="Count"/> songs from place <paramref name="From"/> moved so the first is at place <paramref name="To"/> afterwards.</summary>
public sealed record QueueMove(int From, int Count, int To);

/// <summary>Body of <c>PUT /player/queue</c>. An empty queue clears it.</summary>
/// <param name="Client">Who's saving it, shown as <see cref="PlayQueue.ChangedBy"/>; <c>web</c> if left out.</param>
public sealed record SavePlayQueue(
    IReadOnlyList<PlayQueueItem> Items,
    int Current,
    double Position,
    IReadOnlyList<int>? Ordered = null,
    string? Client = null);

/// <summary>What changed between two versions of a play queue, to send as a <see cref="ChangePlayQueue"/> (#370).</summary>
public static class QueueChanges
{
    /// <summary>
    /// The songs that changed, as one splice or one move; null when it's more than half the queue, as the whole of it
    /// is sent then.
    /// </summary>
    public static (QueueSplice? Splice, QueueMove? Move)? Between(IReadOnlyList<PlayQueueItem> before, IReadOnlyList<PlayQueueItem> after)
    {
        var start = 0;
        while (start < before.Count && start < after.Count && before[start] == after[start])
            start++;
        var end = 0;
        while (end < before.Count - start && end < after.Count - start && before[^(end + 1)] == after[^(end + 1)])
            end++;
        var gone = before.Count - start - end;
        var come = after.Count - start - end;
        if (gone == 0 && come == 0)
            return (null, null);
        // Songs dragged elsewhere: what's between is the same songs, its two parts swapped.
        if (gone == come && gone > 1)
        {
            for (var split = 1; split < gone; split++)
            {
                if (before[start + split] != after[start])
                    continue;
                var moved = true;
                for (var i = 0; i < gone && moved; i++)
                    moved = before[start + (split + i) % gone] == after[start + i];
                if (!moved)
                    continue;
                // The smaller part is the one moved.
                return split <= gone - split
                    ? (null, new QueueMove(start, split, start + gone - split))
                    : (null, new QueueMove(start + split, gone - split, start));
            }
        }
        if (come > Math.Max(after.Count / 2, 50))
            return null;
        return (new QueueSplice(start, gone, [.. after.Skip(start).Take(come)]), null);
    }
}
