using System.Diagnostics;
using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Melodex.Client;
using Melodex.Core.Listening;
using Melodex.Core.Tests.Support;

namespace Melodex.Core.Tests;

/// <summary>Songs sent smaller away from home and on mobile data (#376).</summary>
public sealed class QualityByConnectionTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "melodex-tests", Guid.NewGuid().ToString("N"));

    public QualityByConnectionTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => TestFolder.Delete(_folder);

    private static HttpContext From(string peer, string? forwarded = null)
    {
        var http = new DefaultHttpContext();
        http.Connection.RemoteIpAddress = IPAddress.Parse(peer);
        if (forwarded is not null)
            http.Request.Headers["X-Forwarded-For"] = forwarded;
        return http;
    }

    [Theory]
    [InlineData("192.168.0.20", null, true)]
    [InlineData("::ffff:192.168.0.20", null, true)]
    [InlineData("10.1.2.3", null, true)]
    [InlineData("127.0.0.1", null, true)]
    [InlineData("82.1.37.1", null, false)]
    // Through a proxy on the same server: the address it passes on counts.
    [InlineData("172.18.0.5", "203.0.113.9", false)]
    [InlineData("172.18.0.5", "192.168.0.20", true)]
    [InlineData("172.18.0.5", "203.0.113.9, 10.0.0.2", false)]
    // Straight from the internet, a claim to be from home isn't believed.
    [InlineData("203.0.113.9", "192.168.0.20", false)]
    public void Home_is_a_private_address_past_private_proxies(string peer, string? forwarded, bool home) =>
        Assert.Equal(home, HomeNetworks.IsHome(From(peer, forwarded), null));

    [Fact]
    public void A_request_with_no_address_comes_from_within_the_server() =>
        Assert.True(HomeNetworks.IsHome(new DefaultHttpContext(), null));

    [Fact]
    public void Networks_added_count_as_home()
    {
        Assert.False(HomeNetworks.IsHome(From("100.101.1.2"), null));
        Assert.True(HomeNetworks.IsHome(From("100.101.1.2"), "100.64.0.0/10"));
        Assert.True(HomeNetworks.IsHome(From("172.18.0.5", "82.1.37.197"), "100.64.0.0/10, 82.1.37.197"));
        Assert.Null(HomeNetworks.Invalid("100.64.0.0/10, 82.1.37.197\n2001:db8::/32"));
        Assert.Equal("my house", HomeNetworks.Invalid("100.64.0.0/10, my house"));
    }

    [Fact]
    public void Each_connection_gets_its_quality()
    {
        var settings = new PlaybackSettings { OnWifi = StreamQuality.Original, OnMobileData = StreamQuality.Opus96, Away = StreamQuality.Opus160 };
        Assert.Equal(StreamQuality.Original, StreamQualities.For(settings, true, null));
        Assert.Equal(StreamQuality.Original, StreamQualities.For(settings, true, "wifi"));
        Assert.Equal(StreamQuality.Opus96, StreamQualities.For(settings, true, "cellular"));
        Assert.Equal(StreamQuality.Opus96, StreamQualities.For(settings, false, "cellular"));
        Assert.Equal(StreamQuality.Opus160, StreamQualities.For(settings, false, "wifi"));
        // Off, Wi-Fi is Wi-Fi wherever it is; mobile data keeps its own.
        var off = settings with { LowerAway = false };
        Assert.Equal(StreamQuality.Original, StreamQualities.For(off, false, "wifi"));
        Assert.Equal(StreamQuality.Original, StreamQualities.For(off, false, null));
        Assert.Equal(StreamQuality.Opus96, StreamQualities.For(off, false, "cellular"));
        Assert.Equal(160, StreamQualities.Parse(StreamQuality.Opus160.Asked()));
        Assert.Null(StreamQualities.Parse("opus999"));
        Assert.Null(StreamQualities.Parse("mp3"));
        Assert.Null(StreamQuality.Original.Asked());
    }

    [Fact]
    public void The_server_chooses_unless_the_app_asks()
    {
        var settings = new PlaybackSettings { OnWifi = StreamQuality.Original, OnMobileData = StreamQuality.Opus96, Away = StreamQuality.Opus160 };
        Assert.Null(HomeNetworks.KbpsFor(From("192.168.0.20"), settings, null, null));
        Assert.Equal(160, HomeNetworks.KbpsFor(From("203.0.113.9"), settings, null, null));
        Assert.Equal(96, HomeNetworks.KbpsFor(From("192.168.0.20"), settings, null, "cellular"));
        Assert.Null(HomeNetworks.KbpsFor(From("203.0.113.9"), settings with { LowerAway = false }, null, "wifi"));
        // Asked for outright: that, wherever it comes from.
        Assert.Null(HomeNetworks.KbpsFor(From("203.0.113.9"), settings, "original", "cellular"));
        Assert.Equal(128, HomeNetworks.KbpsFor(From("192.168.0.20"), settings, "opus128", null));
        // Something it doesn't know: chosen as if nothing were asked.
        Assert.Equal(160, HomeNetworks.KbpsFor(From("203.0.113.9"), settings, "flac", null));
    }

    [Fact]
    public async Task A_lossless_song_comes_as_Opus_then_whole_with_ranges_and_a_small_lossy_one_as_it_is()
    {
        var song = Path.Combine(_folder, "song.flac");
        Run("-f", "lavfi", "-i", "anoisesrc=d=20:c=pink:a=0.3", "-ac", "2", "-ar", "44100", "-c:a", "flac", song);
        var small = Path.Combine(_folder, "small.mp3");
        Run("-f", "lavfi", "-i", "sine=frequency=440:duration=5", "-c:a", "libmp3lame", "-b:a", "128k", small);
        var copies = new StreamCopies(Options.Create(new MelodexOptions { DataPath = _folder }), NullLogger<StreamCopies>.Instance);

        Assert.True(StreamCopies.Smaller(song, null, 160));
        Assert.False(StreamCopies.Smaller(small, null, 160));

        // The first time, sent as it's made; asked for whole, sent once made, with ranges.
        var first = await SendAsync(copies, song, 160, false, null);
        Assert.Equal("audio/ogg", first.ContentType);
        Assert.StartsWith("OggS", System.Text.Encoding.ASCII.GetString(first.Body[..4]));
        var whole = await SendAsync(copies, song, 160, true, "bytes=100-199");
        Assert.Equal(StatusCodes.Status206PartialContent, whole.Status);
        Assert.Equal(100, whole.Body.Length);
        var all = await SendAsync(copies, song, 160, false, null);
        Assert.True(all.Body.Length < new FileInfo(song).Length / 2);
        var probe = Path.Combine(_folder, "sent.opus");
        await File.WriteAllBytesAsync(probe, all.Body);
        Assert.Equal("", Run("-v", "error", "-i", probe, "-f", "null", "-").Trim());

        // An MP3 at 128 kbps is no bigger than Opus 160 would be worth: as it is.
        var mp3 = await SendAsync(copies, small, 160, false, null);
        Assert.Equal(await File.ReadAllBytesAsync(small), mp3.Body);
    }

    private static async Task<(int Status, string? ContentType, byte[] Body)> SendAsync(StreamCopies copies, string path, int kbps, bool whole, string? range)
    {
        var http = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider() };
        http.Request.Method = "GET";
        if (range is not null)
            http.Request.Headers.Range = range;
        var body = new MemoryStream();
        http.Response.Body = body;
        await (await copies.ServeAsync(path, null, null, null, kbps, whole, CancellationToken.None)).ExecuteAsync(http);
        return (http.Response.StatusCode, http.Response.ContentType, body.ToArray());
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
}
