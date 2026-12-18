using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Melodex.Client;
using Melodex.Core.Data;

namespace Melodex.Core.Listening;

/// <summary>
/// Each person's stars and ratings (#7), as the web app and Subsonic players set them, and the play queue they share.
/// </summary>
public sealed class MarkService(MelodexDbContext db)
{
    public async Task<IReadOnlyList<ItemMark>> ListAsync(Guid user, CancellationToken ct) =>
        (await db.Marks.AsNoTracking().Where(m => m.UserId == user).ToListAsync(ct))
        .OrderByDescending(m => m.StarredAt ?? m.ChangedAt).Select(Info).ToList();

    /// <summary>Stars, unstars or rates something; what's left of its mark, or null once it has neither.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A rating that isn't 0 to 5.</exception>
    public async Task<ItemMark?> SetAsync(Guid user, MarkKind kind, Guid id, SetMark change, CancellationToken ct)
    {
        if (change.Rating is < 0 or > 5)
            throw new ArgumentOutOfRangeException(nameof(change), "A rating is 1 to 5, or 0 to take it away.");
        var mark = await db.Marks.FirstOrDefaultAsync(m => m.UserId == user && m.Kind == kind && m.ItemId == id, ct);
        if (mark is null)
        {
            mark = new Mark { UserId = user, Kind = kind, ItemId = id };
            db.Marks.Add(mark);
        }
        if (change.Starred is { } starred)
            mark.StarredAt = starred ? mark.StarredAt ?? DateTime.UtcNow : null;
        if (change.Rating is { } rating)
            mark.Rating = rating == 0 ? null : rating;
        mark.ChangedAt = DateTime.UtcNow;
        var gone = mark.StarredAt is null && mark.Rating is null;
        if (gone)
        {
            if (db.Entry(mark).State == EntityState.Added)
                db.Entry(mark).State = EntityState.Detached;
            else
                db.Marks.Remove(mark);
        }
        await db.SaveChangesAsync(ct);
        return gone ? null : Info(mark);
    }

    private static ItemMark Info(Mark mark) => new(mark.Kind, mark.ItemId, mark.StarredAt, mark.Rating);

    // ---- The play queue ----

    /// <summary>The queue this person left, or null if they have none.</summary>
    public async Task<PlayQueue?> GetQueueAsync(Guid user, CancellationToken ct)
    {
        var saved = await db.PlayQueues.AsNoTracking().FirstOrDefaultAsync(q => q.UserId == user, ct);
        if (saved is null)
            return null;
        return new PlayQueue(Items(saved), saved.Current, saved.Position, Ordered(saved), saved.ChangedAt, saved.ChangedBy, Songs(saved));
    }

    /// <summary>The queue this person left without its songs (#370), or null if they have none.</summary>
    public async Task<PlayQueueState?> GetQueueStateAsync(Guid user, CancellationToken ct) =>
        await db.PlayQueues.AsNoTracking().FirstOrDefaultAsync(q => q.UserId == user, ct) is { } saved ? State(saved) : null;

    /// <summary>Keeps this person's queue in place of the one before; an empty one clears it.</summary>
    /// <exception cref="ArgumentException">More than <see cref="MaxQueue"/> songs, or a current place outside the queue.</exception>
    public async Task<PlayQueue?> SaveQueueAsync(Guid user, SavePlayQueue queue, CancellationToken ct) =>
        await KeepQueueAsync(user, queue, ct) is null ? null : await GetQueueAsync(user, ct);

    /// <summary>As <see cref="SaveQueueAsync"/>, answered without the songs (#370).</summary>
    public async Task<PlayQueueState?> SaveQueueStateAsync(Guid user, SavePlayQueue queue, CancellationToken ct) =>
        await KeepQueueAsync(user, queue, ct) is { } saved ? State(saved) : null;

    private async Task<SavedPlayQueue?> KeepQueueAsync(Guid user, SavePlayQueue queue, CancellationToken ct)
    {
        if (queue.Items.Count > MaxQueue)
            throw new ArgumentException($"A queue holds at most {MaxQueue} songs.", nameof(queue));
        if (queue.Items.Count > 0 && (queue.Current < -1 || queue.Current >= queue.Items.Count))
            throw new ArgumentException("The current song has to be one in the queue, or -1 for none.", nameof(queue));
        var saved = await db.PlayQueues.FirstOrDefaultAsync(q => q.UserId == user, ct);
        if (queue.Items.Count == 0)
        {
            if (saved is not null)
            {
                db.PlayQueues.Remove(saved);
                await db.SaveChangesAsync(ct);
            }
            return null;
        }
        if (saved is null)
        {
            saved = new SavedPlayQueue { UserId = user };
            db.PlayQueues.Add(saved);
        }
        saved.ItemsJson = JsonSerializer.Serialize(queue.Items, MelodexJson.Options);
        saved.OrderedJson = queue.Ordered is { Count: > 0 } ordered && ordered.All(i => i >= 0 && i < queue.Items.Count)
            ? JsonSerializer.Serialize(ordered, MelodexJson.Options) : null;
        Place(saved, queue.Current, queue.Position, queue.Client);
        await db.SaveChangesAsync(ct);
        return saved;
    }

    /// <summary>
    /// Changes this person's queue by what's changed alone (#370): where it's playing, and songs spliced in or out or
    /// moved. Null when the change refers to a queue that's changed since, or that they no longer have: the whole of it
    /// is saved instead.
    /// </summary>
    /// <exception cref="ArgumentException">A place outside the queue, or more than <see cref="MaxQueue"/> songs.</exception>
    public async Task<PlayQueueState?> ChangeQueueAsync(Guid user, ChangePlayQueue change, CancellationToken ct)
    {
        var saved = await db.PlayQueues.FirstOrDefaultAsync(q => q.UserId == user, ct);
        if (saved is null || Songs(saved) != change.Songs)
            return null;
        if (change.Splice is not null || change.Move is not null)
        {
            var items = Items(saved);
            if (change.Splice is { } splice)
            {
                if (splice.At < 0 || splice.Remove < 0 || splice.At + splice.Remove > items.Count)
                    throw new ArgumentException("The songs to take away have to be in the queue.", nameof(change));
                items.RemoveRange(splice.At, splice.Remove);
                items.InsertRange(splice.At, splice.Insert);
            }
            if (change.Move is { } move)
            {
                if (move.From < 0 || move.Count < 0 || move.From + move.Count > items.Count || move.To < 0 || move.To + move.Count > items.Count)
                    throw new ArgumentException("The songs to move, and where to, have to be in the queue.", nameof(change));
                var moving = items.GetRange(move.From, move.Count);
                items.RemoveRange(move.From, move.Count);
                items.InsertRange(move.To, moving);
            }
            if (items.Count > MaxQueue)
                throw new ArgumentException($"A queue holds at most {MaxQueue} songs.", nameof(change));
            saved.ItemsJson = JsonSerializer.Serialize(items, MelodexJson.Options);
            // The shuffled order, unless it's given again, still fits only if no song came or went.
            if (change.Ordered is null && Ordered(saved) is { } before && (before.Count != items.Count || before.Any(i => i >= items.Count)))
                saved.OrderedJson = null;
        }
        var count = Count(saved);
        if (count == 0)
        {
            db.PlayQueues.Remove(saved);
            await db.SaveChangesAsync(ct);
            return new PlayQueueState(-1, 0, 0, "", DateTime.UtcNow, ChangedBy(change.Client));
        }
        if (change.Current < -1 || change.Current >= count)
            throw new ArgumentException("The current song has to be one in the queue, or -1 for none.", nameof(change));
        if (change.Ordered is { } ordered)
            saved.OrderedJson = ordered.Count > 0 && ordered.All(i => i >= 0 && i < count) ? JsonSerializer.Serialize(ordered, MelodexJson.Options) : null;
        Place(saved, change.Current, change.Position, change.Client);
        await db.SaveChangesAsync(ct);
        return State(saved);
    }

    private static void Place(SavedPlayQueue saved, int current, double position, string? client)
    {
        saved.Current = current;
        saved.Position = Math.Max(position, 0);
        saved.ChangedAt = DateTime.UtcNow;
        saved.ChangedBy = ChangedBy(client);
    }

    private static string ChangedBy(string? client) =>
        string.IsNullOrWhiteSpace(client) ? "web" : client.Trim()[..Math.Min(client.Trim().Length, 100)];

    private static List<PlayQueueItem> Items(SavedPlayQueue saved) =>
        JsonSerializer.Deserialize<List<PlayQueueItem>>(saved.ItemsJson, MelodexJson.Options) ?? [];

    private static List<int>? Ordered(SavedPlayQueue saved) =>
        saved.OrderedJson is null ? null : JsonSerializer.Deserialize<List<int>>(saved.OrderedJson, MelodexJson.Options);

    // How many songs, without reading what each is.
    private static int Count(SavedPlayQueue saved)
    {
        using var document = JsonDocument.Parse(saved.ItemsJson);
        return document.RootElement.GetArrayLength();
    }

    private static PlayQueueState State(SavedPlayQueue saved) =>
        new(saved.Current, saved.Position, Count(saved), Songs(saved), saved.ChangedAt, saved.ChangedBy);

    // Stands for the songs and their shuffled order: a hash of them as kept.
    private static string Songs(SavedPlayQueue saved) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(saved.ItemsJson + "|" + saved.OrderedJson)))[..16];

    /// <summary>The most songs a queue keeps.</summary>
    public const int MaxQueue = 5000;
}
