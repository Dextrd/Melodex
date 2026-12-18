using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Melodex.Core.Listening;
using Melodex.Core.Tests.Support;

namespace Melodex.Core.Tests;

/// <summary>FLAC songs sent without the pictures ahead of their sound, so they start sooner (#377).</summary>
public sealed class FlacWithoutPicturesTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "melodex-tests", Guid.NewGuid().ToString("N"));

    public FlacWithoutPicturesTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => TestFolder.Delete(_folder);

    private static byte[] Block(int type, int size, bool last, byte fill)
    {
        var block = new byte[4 + size];
        block[0] = (byte)(type | (last ? 0x80 : 0));
        block[1] = (byte)(size >> 16);
        block[2] = (byte)(size >> 8);
        block[3] = (byte)size;
        block.AsSpan(4).Fill(fill);
        return block;
    }

    private string Write(string name, params byte[][] parts)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, [.. parts.SelectMany(p => p)]);
        return path;
    }

    [Fact]
    public void Pictures_and_padding_are_left_out_and_the_sound_follows_the_rest()
    {
        var sound = new byte[50_000];
        Random.Shared.NextBytes(sound);
        var path = Write("song.flac", "fLaC"u8.ToArray(), Block(0, 34, false, 1), Block(6, 300_000, false, 2), Block(4, 40, false, 3),
            Block(1, 8_000, true, 0), sound);

        using var lighter = FlacWithoutPictures.Open(path);
        Assert.NotNull(lighter);
        byte[] expected = [.. "fLaC"u8.ToArray(), .. Block(0, 34, false, 1), .. Block(4, 40, true, 3), .. sound];
        Assert.Equal(expected.Length, lighter.Length);
        var all = new MemoryStream();
        lighter.CopyTo(all);
        Assert.Equal(expected, all.ToArray());

        // Any range, as a browser asks: across the blocks into the sound, and within the sound.
        foreach (var (from, count) in new[] { (0, 10), (70, 200), (90, 5000), (expected.Length - 100, 100) })
        {
            lighter.Position = from;
            var part = new byte[count];
            lighter.ReadExactly(part);
            Assert.Equal(expected.AsSpan(from, count).ToArray(), part);
        }
    }

    [Fact]
    public void Files_with_nothing_to_leave_out_or_that_are_not_FLAC_come_as_they_are()
    {
        Assert.Null(FlacWithoutPictures.Open(Write("plain.flac", "fLaC"u8.ToArray(), Block(0, 34, false, 1), Block(4, 10, true, 2), new byte[100])));
        Assert.Null(FlacWithoutPictures.Open(Write("song.mp3", "ID3"u8.ToArray(), new byte[500])));
        // A block that runs past the end: not FLAC as it should be, so it's left alone.
        Assert.Null(FlacWithoutPictures.Open(Write("cut.flac", "fLaC"u8.ToArray(), Block(0, 34, false, 1), Block(6, 10, true, 2)[..8])));
    }

    [Fact]
    public async Task A_real_song_with_its_cover_plays_the_same_without_it_and_is_sent_in_ranges()
    {
        var picture = Path.Combine(_folder, "cover.png");
        var song = Path.Combine(_folder, "song.flac");
        Run("-f", "lavfi", "-i", "testsrc=size=800x800", "-frames:v", "1", picture);
        Run("-f", "lavfi", "-i", "sine=frequency=440:duration=3", "-i", picture, "-map", "0", "-map", "1", "-c:a", "flac",
            "-c:v", "png", "-disposition:v", "attached_pic", song);

        using var lighter = FlacWithoutPictures.Open(song);
        Assert.NotNull(lighter);
        var sent = Path.Combine(_folder, "sent.flac");
        await using (var copy = File.Create(sent))
            await lighter.CopyToAsync(copy);
        Assert.True(new FileInfo(sent).Length < new FileInfo(song).Length - new FileInfo(picture).Length / 2);
        // The same song: no picture, all three seconds, and it decodes cleanly.
        Assert.Equal("", Run("-v", "error", "-i", sent, "-f", "null", "-").Trim());
        var probe = Probe(sent);
        Assert.DoesNotContain("codec_type=video", probe);
        Assert.Contains("codec_type=audio", probe);
        Assert.InRange(double.Parse(probe.Split('\n').First(l => l.StartsWith("duration=", StringComparison.Ordinal))["duration=".Length..],
            System.Globalization.CultureInfo.InvariantCulture), 2.9, 3.1);

        // As the API sends it: a range of it, with its own tag.
        var copies = new StreamCopies(Options.Create(new MelodexOptions { DataPath = _folder }), NullLogger<StreamCopies>.Instance);
        var http = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider() };
        http.Request.Method = "GET";
        http.Request.Headers.Range = "bytes=0-99";
        http.Response.Body = new MemoryStream();
        await (await copies.ServeAsync(song, null, null, null, CancellationToken.None)).ExecuteAsync(http);
        Assert.Equal(StatusCodes.Status206PartialContent, http.Response.StatusCode);
        Assert.EndsWith($"/{new FileInfo(sent).Length}", http.Response.Headers.ContentRange.ToString());
        Assert.EndsWith("-np\"", http.Response.Headers.ETag.ToString());
        Assert.Equal(File.ReadAllBytes(sent)[..100], ((MemoryStream)http.Response.Body).ToArray());
    }

    private static string Run(params string[] arguments)
    {
        var start = new ProcessStartInfo("ffmpeg") { RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var argument in new[] { "-y", "-nostdin" }.Concat(arguments))
            start.ArgumentList.Add(argument);
        using var ffmpeg = Process.Start(start)!;
        var errors = ffmpeg.StandardError.ReadToEnd();
        ffmpeg.WaitForExit();
        Assert.True(ffmpeg.ExitCode == 0, errors);
        return errors;
    }

    private static string Probe(string path)
    {
        var start = new ProcessStartInfo("ffprobe") { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in new[] { "-v", "error", "-show_entries", "stream=codec_type:format=duration", "-of", "default=noprint_wrappers=1", path })
            start.ArgumentList.Add(argument);
        using var ffprobe = Process.Start(start)!;
        var output = ffprobe.StandardOutput.ReadToEnd();
        ffprobe.WaitForExit();
        return output;
    }
}
