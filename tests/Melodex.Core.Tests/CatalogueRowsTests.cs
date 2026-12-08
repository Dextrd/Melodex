using System.Collections;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Melodex.Contracts.Catalogue;
using Melodex.Core.Data;
using Melodex.Core.Library;

namespace Melodex.Core.Tests;

/// <summary>Albums and editions read straight from the database are the same as the model reads them.</summary>
public sealed class CatalogueRowsTests : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly MelodexDbContext _db;

    public CatalogueRowsTests()
    {
        _connection.Open();
        _db = new MelodexDbContext(new DbContextOptionsBuilder<MelodexDbContext>().UseSqlite(_connection, MelodexDbContext.Sqlite).Options);
        _db.Database.Migrate();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public void Every_column_the_model_maps_is_read()
    {
        Assert.Equal(Mapped<Album>(), CatalogueRows.AlbumColumns.Order());
        Assert.Equal(Mapped<Edition>(), CatalogueRows.EditionColumns.Order());
    }

    [Fact]
    public async Task Albums_and_editions_read_as_the_model_reads_them()
    {
        var artist = new Artist { Name = "Someone", InLibrary = true };
        var bare = new Album { Artist = artist, Title = "Bare", ArtistCredit = "Someone" };
        var full = new Album
        {
            Artist = artist, Title = "Full", ArtistCredit = "Someone & Other", Type = AlbumType.Ep,
            SecondaryTypes = [AlbumSecondaryType.Compilation, AlbumSecondaryType.Live], FirstReleaseDate = "2001-02-03", HasOfficialRelease = false,
            Ignored = true, QualityOverride = "flac", RefreshedAt = new DateTime(2026, 12, 1, 10, 11, 12, 345), EditionsRefreshedAt = new DateTime(2026, 12, 2, 1, 2, 3),
            Genres = "rock\nindie", GenresCheckedAt = new DateTime(2026, 11, 30),
        };
        var elsewhere = new Album { Artist = new Artist { Name = "Other" }, Title = "Not asked for", ArtistCredit = "Other" };
        _db.AddRange(bare, full, elsewhere);
        _db.AddRange(
            new Edition { Album = bare, Title = "Bare" },
            new Edition { Album = full, Title = "Full", ReleaseDate = "2001", Country = "GB", Status = "Official", Disambiguation = "deluxe", Formats = "CD", TrackCount = 12 },
            new Edition { Album = elsewhere, Title = "Not asked for" });
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        var albums = await CatalogueRows.AlbumsAsync(_db, nameof(Album.ArtistId), [artist.Id], CancellationToken.None);
        Same(await _db.Albums.AsNoTracking().Where(a => a.ArtistId == artist.Id).ToListAsync(), albums);
        Same(await _db.Albums.AsNoTracking().Where(a => a.Id == full.Id).ToListAsync(),
            await CatalogueRows.AlbumsAsync(_db, nameof(Album.Id), [full.Id], CancellationToken.None));

        var editions = await CatalogueRows.EditionsAsync(_db, nameof(Edition.AlbumId), [bare.Id, full.Id], CancellationToken.None);
        Same(await _db.Editions.AsNoTracking().Where(e => e.AlbumId == bare.Id || e.AlbumId == full.Id).ToListAsync(), editions);
        Assert.Empty(await CatalogueRows.EditionsAsync(_db, nameof(Edition.AlbumId), [], CancellationToken.None));
    }

    private List<string> Mapped<T>() => _db.Model.FindEntityType(typeof(T))!.GetProperties().Select(p => p.Name).Order().ToList();

    // Each mapped property the same, row for row.
    private void Same<T>(List<T> expected, List<T> actual)
    {
        var properties = Mapped<T>().Select(name => typeof(T).GetProperty(name)!).ToList();
        Assert.Equal(expected.Count, actual.Count);
        var id = typeof(T).GetProperty("Id")!;
        foreach (var row in expected)
        {
            var read = Assert.Single(actual, a => Equals(id.GetValue(a), id.GetValue(row)));
            foreach (var property in properties)
            {
                var (want, got) = (property.GetValue(row), property.GetValue(read));
                if (want is IEnumerable list and not string)
                    Assert.Equal(list.Cast<object>(), ((IEnumerable)got!).Cast<object>());
                else
                    Assert.True(Equals(want, got), $"{typeof(T).Name}.{property.Name}: {want} != {got}");
            }
        }
    }
}
