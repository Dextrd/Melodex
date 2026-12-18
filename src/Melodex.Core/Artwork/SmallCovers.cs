using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using SkiaSharp;

namespace Melodex.Core.Artwork;

/// <summary>A small copy of a picture, kept in Melodex's data folder.</summary>
public sealed record SmallCover(string Path, string ContentType);

/// <summary>
/// Pictures at the size they're shown (#369): covers are often 2000 pixels across and over a megabyte, shown 40 or 150
/// pixels wide, which away from home takes seconds each and holds up everything else. A copy at one of a few sizes is
/// made the first time it's asked for and kept, the least lately used forgotten first; a picture no bigger than the
/// size asked for is sent as it is.
/// </summary>
public sealed class SmallCovers(IOptions<MelodexOptions> options, ILogger<SmallCovers> logger)
{
    /// <summary>The sizes copies are made at, in pixels across (and at most down); one asked for in between is rounded up.</summary>
    public static readonly int[] Sizes = [160, 320, 640, 1024];

    /// <summary>The most room the copies take.</summary>
    public const long CacheLimit = 1024L * 1024 * 1024;

    /// <summary>JPEG quality: a 320-pixel cover comes to 20–40 KB, and looks the same as the whole one at that size.</summary>
    private const int Quality = 82;

    // Once a day at most, a copy in use is marked so, for which are forgotten first.
    private static readonly TimeSpan MarkUsedEvery = TimeSpan.FromDays(1);
    private static readonly TimeSpan TrimEvery = TimeSpan.FromMinutes(10);

    // Pictures are decoded and shrunk a couple at a time.
    private readonly SemaphoreSlim _running = new(2);
    private readonly ConcurrentDictionary<string, Lazy<Task<SmallCover?>>> _making = new();
    private readonly SemaphoreSlim _trimming = new(1);
    private long _trimmedAt;

    private string Folder => Path.Combine(options.Value.DataPath, "small-covers");

    /// <summary>The size a copy is made at for one asked for: the next one up, or none for the whole picture.</summary>
    public static int? SizeFor(int? asked) =>
        asked is > 0 and var wanted && Sizes.FirstOrDefault(s => s >= wanted) is > 0 and var size ? size : null;

    /// <summary>
    /// The copy of a picture at a size, made now if there isn't one. The key names the picture and its version, so a
    /// changed picture gets a new copy. Null when the picture is no bigger than the size (or can't be read): then the
    /// picture itself is right. <paramref name="open"/> gives the picture, or null when there's none, which
    /// <paramref name="found"/> then says.
    /// </summary>
    public async Task<(SmallCover? Copy, bool Found)> GetAsync(string key, int size, Func<CancellationToken, ValueTask<Stream?>> open, CancellationToken ct)
    {
        var name = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..32] + "-" + size;
        if (Existing(name) is { } existing)
            return (existing.Copy, true);
        var making = _making.GetOrAdd(name, n => new Lazy<Task<SmallCover?>>(() => MakeAsync(n, size, open)));
        try
        {
            var made = await making.Value.WaitAsync(ct);
            return ReferenceEquals(made, NotFound) ? (null, false) : (ReferenceEquals(made, Whole) ? null : made, true);
        }
        finally
        {
            if (making.IsValueCreated && making.Value.IsCompleted)
                _making.TryRemove(new KeyValuePair<string, Lazy<Task<SmallCover?>>>(name, making));
        }
    }

    // What's made stands for itself; these two stand for "send it whole" and "there's no picture", told apart by
    // reference, as records with the same values are equal.
    private static readonly SmallCover Whole = new("", "whole");
    private static readonly SmallCover NotFound = new("", "none");

    private (SmallCover? Copy, bool Seen)? Existing(string name)
    {
        foreach (var (extension, type) in Kinds)
        {
            var path = Path.Combine(Folder, name + extension);
            var file = new FileInfo(path);
            if (!file.Exists)
                continue;
            if (DateTime.UtcNow - file.LastWriteTimeUtc > MarkUsedEvery)
            {
                try
                {
                    file.LastWriteTimeUtc = DateTime.UtcNow;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                }
            }
            return (type is null ? null : new SmallCover(path, type), true);
        }
        return null;
    }

    // A copy is JPEG, or PNG for a picture that's see-through; a marker says the picture is small enough as it is.
    private static readonly (string Extension, string? Type)[] Kinds = [(".jpg", "image/jpeg"), (".png", "image/png"), (".whole", null)];

    // Not cancelled by whoever asked first: another may be waiting for it too, and it's kept for next time.
    private async Task<SmallCover?> MakeAsync(string name, int size, Func<CancellationToken, ValueTask<Stream?>> open)
    {
        await _running.WaitAsync();
        try
        {
            await using var opened = await open(CancellationToken.None);
            if (opened is null)
                return NotFound;
            Directory.CreateDirectory(Folder);
            using var data = SKData.Create(opened);
            var made = await Task.Run(() => Shrink(data, size));
            if (made is null)
            {
                await File.WriteAllBytesAsync(Path.Combine(Folder, name + ".whole"), []);
                return Whole;
            }
            var (bytes, seeThrough) = made.Value;
            var path = Path.Combine(Folder, name + (seeThrough ? ".png" : ".jpg"));
            var writing = path + ".part";
            await File.WriteAllBytesAsync(writing, bytes);
            File.Move(writing, path, true);
            Trim();
            return new SmallCover(path, seeThrough ? "image/png" : "image/jpeg");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            // Sent whole instead, as before: this is only a way of sending less.
            logger.LogDebug("Couldn't make a small copy of a picture: {Reason}", e.Message);
            return Whole;
        }
        finally
        {
            _running.Release();
        }
    }

    /// <summary>
    /// The picture shrunk to fit the size, as JPEG, or PNG if it's see-through; null when it's no bigger, or isn't a
    /// picture Melodex can read, so it's sent as it is.
    /// </summary>
    public static (byte[] Bytes, bool SeeThrough)? Shrink(SKData data, int size)
    {
        if (data is null || data.IsEmpty)
            return null;
        using var codec = SKCodec.Create(data);
        if (codec is null)
            return null;
        var (width, height) = (codec.Info.Width, codec.Info.Height);
        // Turned on its side, as its camera says, it's the other way round.
        var sideways = codec.EncodedOrigin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        if (width <= size && height <= size || (long)width * height > MostPixels)
            return null;
        var scale = (float)size / Math.Max(width, height);
        var (toWidth, toHeight) = (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
        var seeThrough = codec.Info.AlphaType != SKAlphaType.Opaque && codec.EncodedFormat != SKEncodedImageFormat.Jpeg;
        var alpha = seeThrough ? SKAlphaType.Premul : SKAlphaType.Opaque;

        // A JPEG decodes straight to an eighth, quarter or half of its size where that's still no smaller than needed.
        var decoded = codec.GetScaledDimensions(scale);
        if (decoded.Width < toWidth || decoded.Height < toHeight)
            decoded = new SKSizeI(width, height);
        using var bitmap = new SKBitmap(new SKImageInfo(decoded.Width, decoded.Height, SKColorType.Rgba8888, alpha));
        var result = codec.GetPixels(bitmap.Info, bitmap.GetPixels());
        if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
            return null;
        using var resized = bitmap.Resize(new SKImageInfo(toWidth, toHeight, SKColorType.Rgba8888, alpha), new SKSamplingOptions(SKCubicResampler.Mitchell));
        if (resized is null)
            return null;
        using var upright = Upright(resized, codec.EncodedOrigin, sideways);
        using var image = SKImage.FromBitmap(upright);
        using var encoded = image.Encode(seeThrough ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg, Quality);
        return encoded is null ? null : (encoded.ToArray(), seeThrough);
    }

    // Bigger than this, a picture is sent whole rather than decoded: 50 megapixels take 200 MB of memory.
    private const long MostPixels = 50_000_000;

    // Turned the way its camera says to show it; mirrored ones are left as they are, as covers never are.
    private static SKBitmap Upright(SKBitmap bitmap, SKEncodedOrigin origin, bool sideways)
    {
        var degrees = origin switch
        {
            SKEncodedOrigin.BottomRight => 180,
            SKEncodedOrigin.RightTop => 90,
            SKEncodedOrigin.LeftBottom => 270,
            _ => 0,
        };
        if (degrees == 0)
            return bitmap.Copy();
        var turned = new SKBitmap(new SKImageInfo(sideways ? bitmap.Height : bitmap.Width, sideways ? bitmap.Width : bitmap.Height,
            bitmap.ColorType, bitmap.AlphaType));
        using var canvas = new SKCanvas(turned);
        canvas.Translate(turned.Width / 2f, turned.Height / 2f);
        canvas.RotateDegrees(degrees);
        canvas.Translate(-bitmap.Width / 2f, -bitmap.Height / 2f);
        using var image = SKImage.FromBitmap(bitmap);
        canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest));
        return turned;
    }

    /// <summary>Forgets the least lately used copies once they take more than the limit, every ten minutes at most.</summary>
    private void Trim()
    {
        var now = Environment.TickCount64;
        var last = Interlocked.Read(ref _trimmedAt);
        if (last != 0 && now - last < TrimEvery.TotalMilliseconds || Interlocked.CompareExchange(ref _trimmedAt, now, last) != last)
            return;
        if (!_trimming.Wait(0))
            return;
        _ = Task.Run(() =>
        {
            try
            {
                var files = new DirectoryInfo(Folder).GetFiles().OrderByDescending(f => f.LastWriteTimeUtc).ToList();
                long total = 0;
                foreach (var file in files)
                {
                    total += file.Length;
                    if (total > CacheLimit)
                        file.Delete();
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning("Couldn't tidy the small copies of covers: {Reason}", e.Message);
            }
            finally
            {
                _trimming.Release();
            }
        });
    }
}
