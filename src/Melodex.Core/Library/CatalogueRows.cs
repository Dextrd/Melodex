using System.Data.Common;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Melodex.Contracts.Catalogue;
using Melodex.Core.Data;

namespace Melodex.Core.Library;

/// <summary>
/// Albums and editions read straight from the database, for the library's views, which read thousands of each: through
/// the model each costs several times as much, most of it in reading an album's secondary types back (#332). They're read
/// only, as the model's own would be with <c>AsNoTracking</c>, and are the same in every property.
/// </summary>
/// <remarks>
/// Every column the model maps is read, as the columns below list them; a test checks they're all there, so a column added
/// to the model must be added here too.
/// </remarks>
public static class CatalogueRows
{
    public static readonly IReadOnlyList<string> AlbumColumns =
    [
        nameof(Album.Id), nameof(Album.ArtistId), nameof(Album.Title), nameof(Album.ArtistCredit), nameof(Album.Type), nameof(Album.SecondaryTypes),
        nameof(Album.FirstReleaseDate), nameof(Album.HasOfficialRelease), nameof(Album.Ignored), nameof(Album.QualityOverride), nameof(Album.RefreshedAt),
        nameof(Album.EditionsRefreshedAt), nameof(Album.Genres), nameof(Album.GenresCheckedAt),
    ];

    public static readonly IReadOnlyList<string> EditionColumns =
    [
        nameof(Edition.Id), nameof(Edition.AlbumId), nameof(Edition.Title), nameof(Edition.ReleaseDate), nameof(Edition.Country), nameof(Edition.Status),
        nameof(Edition.Disambiguation), nameof(Edition.Formats), nameof(Edition.TrackCount),
    ];

    /// <summary>The albums whose <paramref name="column"/> (an ID) is one of these.</summary>
    public static Task<List<Album>> AlbumsAsync(MelodexDbContext db, string column, IEnumerable<Guid> ids, CancellationToken ct) =>
        ReadAsync(db, "Albums", AlbumColumns, column, ids, r => new Album
        {
            Id = r.GetGuid(0),
            ArtistId = r.GetGuid(1),
            Title = r.GetString(2),
            ArtistCredit = r.GetString(3),
            Type = Enum.Parse<AlbumType>(r.GetString(4)),
            SecondaryTypes = SecondaryTypes(r.GetString(5)),
            FirstReleaseDate = r.IsDBNull(6) ? null : r.GetString(6),
            HasOfficialRelease = r.IsDBNull(7) ? null : r.GetBoolean(7),
            Ignored = r.GetBoolean(8),
            QualityOverride = r.IsDBNull(9) ? null : r.GetString(9),
            RefreshedAt = r.GetDateTime(10),
            EditionsRefreshedAt = r.IsDBNull(11) ? null : r.GetDateTime(11),
            Genres = r.IsDBNull(12) ? null : r.GetString(12),
            GenresCheckedAt = r.IsDBNull(13) ? null : r.GetDateTime(13),
        }, ct);

    /// <summary>The editions whose <paramref name="column"/> (an ID) is one of these.</summary>
    public static Task<List<Edition>> EditionsAsync(MelodexDbContext db, string column, IEnumerable<Guid> ids, CancellationToken ct) =>
        ReadAsync(db, "Editions", EditionColumns, column, ids, r => new Edition
        {
            Id = r.GetGuid(0),
            AlbumId = r.GetGuid(1),
            Title = r.GetString(2),
            ReleaseDate = r.IsDBNull(3) ? null : r.GetString(3),
            Country = r.IsDBNull(4) ? null : r.GetString(4),
            Status = r.IsDBNull(5) ? null : r.GetString(5),
            Disambiguation = r.IsDBNull(6) ? null : r.GetString(6),
            Formats = r.IsDBNull(7) ? null : r.GetString(7),
            TrackCount = r.GetInt32(8),
        }, ct);

    // Stored as a JSON array of their numbers, such as [6] or [0,7].
    private static List<AlbumSecondaryType> SecondaryTypes(string json)
    {
        var types = new List<AlbumSecondaryType>();
        foreach (var part in json.AsSpan().Trim("[] ").ToString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            types.Add((AlbumSecondaryType)int.Parse(part));
        return types;
    }

    private static async Task<List<T>> ReadAsync<T>(MelodexDbContext db, string table, IReadOnlyList<string> columns, string column, IEnumerable<Guid> ids,
        Func<DbDataReader, T> read, CancellationToken ct)
    {
        var rows = new List<T>();
        // IDs are stored as upper-case text; given as a JSON array, any number of them fits in one variable.
        var json = JsonSerializer.Serialize(ids.Select(id => id.ToString().ToUpperInvariant()));
        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $"SELECT {string.Join(", ", columns.Select(c => $"\"{c}\""))} FROM \"{table}\" "
                                  + $"WHERE \"{column}\" IN (SELECT \"value\" FROM json_each(@ids))";
            var parameter = command.CreateParameter();
            parameter.ParameterName = "@ids";
            parameter.Value = json;
            command.Parameters.Add(parameter);
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                rows.Add(read(reader));
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
        return rows;
    }
}
