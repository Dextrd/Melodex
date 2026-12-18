using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;
using Melodex.Client;
using Melodex.Core.Artwork;
using Melodex.Core.Data;
using Melodex.Core.Tests.Support;

namespace Melodex.Core.Tests;

/// <summary>Pictures sent at the size asked for (#369): smaller copies, made once and kept.</summary>
public sealed class SmallCoverTests : IDisposable
{
    private readonly string _dataPath = Path.Combine(Path.GetTempPath(), "melodex-tests", Guid.NewGuid().ToString("N"));
    private readonly WebApplicationFactory<Program> _factory;

    public SmallCoverTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("Melodex:DataPath", _dataPath).UseSetting("Melodex:ScheduledTasks", "false"));
    }

    public void Dispose()
    {
        _factory.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        TestFolder.Delete(_dataPath);
    }

    private static byte[] Picture(int width, int height, SKEncodedImageFormat format, bool seeThrough = false)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, seeThrough ? SKAlphaType.Premul : SKAlphaType.Opaque));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(seeThrough ? SKColors.Transparent : SKColors.Teal);
            using var paint = new SKPaint { Color = SKColors.Orange };
            canvas.DrawCircle(width / 2f, height / 2f, Math.Min(width, height) / 3f, paint);
        }
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, 95);
        return data.ToArray();
    }

    private static (int Width, int Height, SKEncodedImageFormat Format) Read(byte[] bytes)
    {
        using var codec = SKCodec.Create(SKData.CreateCopy(bytes));
        return (codec.Info.Width, codec.Info.Height, codec.EncodedFormat);
    }

    [Fact]
    public void A_big_picture_shrinks_to_fit_and_a_small_one_is_left_whole()
    {
        var wide = SmallCovers.Shrink(SKData.CreateCopy(Picture(2000, 1000, SKEncodedImageFormat.Jpeg)), 320);
        Assert.NotNull(wide);
        Assert.False(wide.Value.SeeThrough);
        Assert.Equal((320, 160, SKEncodedImageFormat.Jpeg), Read(wide.Value.Bytes));

        // Tall ones fit the height; see-through ones stay PNG.
        var tall = SmallCovers.Shrink(SKData.CreateCopy(Picture(600, 1200, SKEncodedImageFormat.Png, seeThrough: true)), 160);
        Assert.NotNull(tall);
        Assert.True(tall.Value.SeeThrough);
        Assert.Equal((80, 160, SKEncodedImageFormat.Png), Read(tall.Value.Bytes));

        Assert.Null(SmallCovers.Shrink(SKData.CreateCopy(Picture(300, 300, SKEncodedImageFormat.Jpeg)), 320));
        Assert.Null(SmallCovers.Shrink(SKData.CreateCopy("not a picture"u8.ToArray()), 320));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(0, null)]
    [InlineData(48, 160)]
    [InlineData(160, 160)]
    [InlineData(161, 320)]
    [InlineData(1024, 1024)]
    [InlineData(2000, null)]
    public void Sizes_asked_for_round_up_to_the_kept_ones(int? asked, int? size) => Assert.Equal(size, SmallCovers.SizeFor(asked));

    [Fact]
    public async Task Artwork_comes_at_the_size_asked_for_and_is_checked_without_being_made_again()
    {
        var album = Guid.NewGuid();
        var whole = Picture(1600, 1600, SKEncodedImageFormat.Jpeg);
        var folder = Path.Combine(_dataPath, "artwork", "album");
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Path.Combine(folder, album.ToString("N") + ".jpg"), whole);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
            db.Artwork.Add(new ArtworkRecord
            {
                EntityKind = EntityKind.Album, EntityId = album, File = Path.Combine("album", album.ToString("N") + ".jpg"),
                ContentType = "image/jpeg", CheckedAt = DateTime.UtcNow,
            });
            await db.SaveChangesAsync();
        }
        var http = _factory.CreateClient();

        Assert.Equal(whole, await http.GetByteArrayAsync($"api/v1/artwork/album/{album}"));

        // Rounded up to 320, much smaller, and kept.
        using var small = await http.GetAsync($"api/v1/artwork/album/{album}?size=300");
        small.EnsureSuccessStatusCode();
        var bytes = await small.Content.ReadAsByteArrayAsync();
        Assert.Equal((320, 320, SKEncodedImageFormat.Jpeg), Read(bytes));
        Assert.True(bytes.Length < whole.Length / 4);
        var kept = Directory.GetFiles(Path.Combine(_dataPath, "small-covers"));
        Assert.Single(kept);

        // The browser's copy is still right: answered at once.
        var check = new HttpRequestMessage(HttpMethod.Get, $"api/v1/artwork/album/{album}?size=320");
        check.Headers.IfNoneMatch.Add(small.Headers.ETag!);
        using var unchanged = await http.SendAsync(check);
        Assert.Equal(HttpStatusCode.NotModified, unchanged.StatusCode);

        // Bigger than it is, or bigger than the sizes kept, it comes whole.
        Assert.Equal(whole, await http.GetByteArrayAsync($"api/v1/artwork/album/{album}?size=2000"));
        var smaller = Guid.NewGuid();
        var small600 = Picture(600, 600, SKEncodedImageFormat.Jpeg);
        await File.WriteAllBytesAsync(Path.Combine(folder, smaller.ToString("N") + ".jpg"), small600);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MelodexDbContext>();
            db.Artwork.Add(new ArtworkRecord
            {
                EntityKind = EntityKind.Album, EntityId = smaller, File = Path.Combine("album", smaller.ToString("N") + ".jpg"),
                ContentType = "image/jpeg", CheckedAt = DateTime.UtcNow,
            });
            await db.SaveChangesAsync();
        }
        Assert.Equal(small600, await http.GetByteArrayAsync($"api/v1/artwork/album/{smaller}?size=640"));
        // Known to be small enough now, it comes whole again without being looked at.
        Assert.Equal(small600, await http.GetByteArrayAsync($"api/v1/artwork/album/{smaller}?size=1024"));
        Assert.Equal(small600, await http.GetByteArrayAsync($"api/v1/artwork/album/{smaller}?size=640"));
    }
}
