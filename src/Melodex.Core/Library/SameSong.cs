using Microsoft.EntityFrameworkCore;
using Melodex.Contracts.Catalogue;
using Melodex.Core.Data;

namespace Melodex.Core.Library;

/// <summary>
/// Different recordings sharing an ISRC are the same song as far as owning it goes (#261): the same song on a compilation
/// is usually a recording of its own with the original's ISRC. The album page, the song's page, mixes, radio and
/// playlists all count a song as yours when you have a file for it or for a recording it shares an ISRC with, and play
/// that file.
/// </summary>
public static class SameSong
{
    /// <summary>For each of these recordings, it and those sharing an ISRC with it: it first.</summary>
    public static async Task<Dictionary<Guid, List<Guid>>> RecordingsAsync(MelodexDbContext db, IReadOnlyCollection<Guid> trackIds, CancellationToken ct)
    {
        var isrcs = db.Crosswalk.Where(m => m.EntityKind == EntityKind.Track && m.Provider == Providers.Isrc);
        var theirs = await isrcs.Where(m => trackIds.Contains(m.EntityId)).Select(m => new { m.EntityId, m.Value }).ToListAsync(ct);
        var values = theirs.Select(m => m.Value).Distinct().ToList();
        var sharing = (values.Count == 0 ? [] : await isrcs.Where(m => values.Contains(m.Value)).Select(m => new { m.EntityId, m.Value }).ToListAsync(ct))
            .ToLookup(m => m.Value, m => m.EntityId);
        var byTrack = theirs.ToLookup(m => m.EntityId, m => m.Value);
        return trackIds.Distinct().ToDictionary(id => id, id => byTrack[id].SelectMany(v => sharing[v]).Prepend(id).Distinct().ToList());
    }

    /// <summary>
    /// For each of these recordings that shares an ISRC with others, those others, to play a file of when it has none of
    /// its own (#295). Recordings sharing none are left out, so a caller with none to look for needn't look.
    /// </summary>
    public static async Task<Dictionary<Guid, List<Guid>>> OthersAsync(MelodexDbContext db, IReadOnlyCollection<Guid> trackIds, CancellationToken ct) =>
        trackIds.Count == 0 ? []
        : (await RecordingsAsync(db, trackIds, ct)).Where(s => s.Value.Count > 1).ToDictionary(s => s.Key, s => s.Value.Skip(1).ToList());

    /// <summary>
    /// The first of these recordings that <paramref name="has"/> says has what's wanted, or null when none does. Not
    /// FirstOrDefault, whose default is an empty ID that passes for a recording and was then looked up (#321).
    /// </summary>
    public static Guid? FirstWith(this IEnumerable<Guid> recordings, Func<Guid, bool> has)
    {
        foreach (var recording in recordings)
            if (has(recording))
                return recording;
        return null;
    }

    /// <summary>
    /// Those of these recordings you have, each with the one whose file plays it: itself when you have a file for it,
    /// else one sharing an ISRC with it that you have.
    /// </summary>
    public static async Task<Dictionary<Guid, Guid>> OwnedAsync(MelodexDbContext db, IReadOnlyCollection<Guid> trackIds, CancellationToken ct)
    {
        var same = await RecordingsAsync(db, trackIds, ct);
        var all = same.Values.SelectMany(r => r).Distinct().ToList();
        var filed = await db.LibraryFiles.Where(f => f.TrackId != null && all.Contains(f.TrackId.Value)).Select(f => f.TrackId!.Value).Distinct().ToHashSetAsync(ct);
        return same.Where(s => s.Value.Any(filed.Contains)).ToDictionary(s => s.Key, s => s.Value.First(filed.Contains));
    }
}
