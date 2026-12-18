namespace Melodex.Client;

/// <summary>When the full-screen player's visualiser has its bars made: they're worked out from each song by the server.</summary>
public enum VisualiserBars
{
    /// <summary>For the song playing when the visualiser shows, and the next in the queue ahead of it; kept for a while, then forgotten.</summary>
    OnDemand,

    /// <summary>For every song in the library after each scan, kept in a .bars file beside it, and on demand for any without one yet.</summary>
    WhenMatching,

    /// <summary>Never: there's no visualiser.</summary>
    Off,
}

/// <summary>Which songs run into each other with no gap between them.</summary>
public enum GaplessPlayback
{
    /// <summary>None: each song starts once the one before has ended and the next has loaded.</summary>
    Off,

    /// <summary>One song after another from the same album, as the record plays them.</summary>
    SameAlbum,

    /// <summary>Every song after another in the queue.</summary>
    Always,
}

/// <summary>How Melodex's own player evens out songs' volume, by the ReplayGain in their files (#23).</summary>
public enum VolumeLevelling
{
    /// <summary>Each song as loud as it is.</summary>
    Off,

    /// <summary>Every song brought to the same loudness.</summary>
    Track,

    /// <summary>Every album brought to the same loudness, its songs as loud as each other as on the record.</summary>
    Album,
}

/// <summary>The quality songs are sent to the web player in (#376): the file as it is, or Opus at a bitrate.</summary>
public enum StreamQuality
{
    Original,
    Opus256,
    Opus192,
    Opus160,
    Opus128,
    Opus96,
}

/// <summary>What a <see cref="StreamQuality"/> is.</summary>
public static class StreamQualities
{
    /// <summary>Opus's bitrate in kbps; null for the file as it is.</summary>
    public static int? Kbps(this StreamQuality quality) => quality switch
    {
        StreamQuality.Opus256 => 256,
        StreamQuality.Opus192 => 192,
        StreamQuality.Opus160 => 160,
        StreamQuality.Opus128 => 128,
        StreamQuality.Opus96 => 96,
        _ => null,
    };

    /// <summary>As a stream URL asks for it, <c>q=opus160</c>; null for the file as it is.</summary>
    public static string? Asked(this StreamQuality quality) => quality.Kbps() is { } kbps ? $"opus{kbps}" : null;

    /// <summary>The bitrate asked for with <c>q</c>, such as <c>opus160</c>; null for anything else.</summary>
    public static int? Parse(string? asked) =>
        asked is { Length: > 4 } && asked.StartsWith("opus", StringComparison.OrdinalIgnoreCase) && int.TryParse(asked.AsSpan(4), out var kbps)
        && Enum.GetValues<StreamQuality>().Any(q => q.Kbps() == kbps) ? kbps : null;

    /// <summary>
    /// The quality for a connection: mobile data's where the browser says it's on mobile data, away's where the server
    /// sees it isn't at home (if that's on), otherwise Wi-Fi's.
    /// </summary>
    public static StreamQuality For(PlaybackSettings settings, bool home, string? network) =>
        string.Equals(network, "cellular", StringComparison.OrdinalIgnoreCase) ? settings.OnMobileData
        : !home && settings.LowerAway ? settings.Away
        : settings.OnWifi;

    public static string Name(this StreamQuality quality) => quality.Kbps() is { } kbps ? $"Opus {kbps} kbps" : "Original";
}

/// <summary>Whether the server sees this device at home (#376), and the address it sees.</summary>
public sealed record HomeConnection(bool Home, string? Address);

/// <summary>How music is played.</summary>
public sealed record PlaybackSettings
{
    public VisualiserBars Visualiser { get; init; } = VisualiserBars.OnDemand;

    public GaplessPlayback Gapless { get; init; } = GaplessPlayback.SameAlbum;

    /// <summary>How the web player evens out songs' volume.</summary>
    public VolumeLevelling Levelling { get; init; } = VolumeLevelling.Track;

    /// <summary>The loudness, in LUFS, ReplayGain brings songs to: ReplayGain 2's -18 to start with.</summary>
    public double LoudnessTarget { get; init; } = DefaultLoudnessTarget;

    /// <summary>Work out ReplayGain again for files that have it already, rather than leaving them.</summary>
    public bool RedoGains { get; init; }

    /// <summary>The quality songs are sent in over Wi-Fi or a cable, and wherever the browser doesn't say.</summary>
    public StreamQuality OnWifi { get; init; } = StreamQuality.Original;

    /// <summary>The quality songs are sent in on mobile data, where the browser says so (Chrome on Android).</summary>
    public StreamQuality OnMobileData { get; init; } = StreamQuality.Opus160;

    /// <summary>
    /// Whether songs come at <see cref="Away"/> when the server sees a device isn't at home, even over Wi-Fi, so they
    /// don't wait on the home connection's upload. Off, Wi-Fi is Wi-Fi wherever it is.
    /// </summary>
    public bool LowerAway { get; init; } = true;

    /// <summary>The quality songs are sent in away from home, with <see cref="LowerAway"/> on.</summary>
    public StreamQuality Away { get; init; } = StreamQuality.Opus160;

    /// <summary>
    /// Addresses or networks counted as home besides the private ones (192.168.x.x and the like), one per line or comma,
    /// such as 100.64.0.0/10 for Tailscale, or the home's own public address if it comes back through the router.
    /// </summary>
    public string? HomeNetworks { get; init; }

    public const double DefaultLoudnessTarget = -18;
}

/// <summary>Playback's settings, with what bars beside every song would take.</summary>
/// <param name="Songs">Files in the library.</param>
/// <param name="EstimatedBytes">About how much room .bars files beside all of them would take.</param>
/// <param name="BarsFiles">The .bars files beside them now.</param>
/// <param name="BarsBytes">How much room those take.</param>
public sealed record PlaybackStatus(PlaybackSettings Settings, int Songs, long EstimatedBytes, int BarsFiles, long BarsBytes);

/// <summary>Playback's settings to save.</summary>
/// <param name="DeleteBarsFiles">Delete the .bars files beside the library's songs too.</param>
public sealed record SavePlayback(VisualiserBars Visualiser, bool DeleteBarsFiles = false, GaplessPlayback Gapless = GaplessPlayback.SameAlbum,
    VolumeLevelling Levelling = VolumeLevelling.Track, double LoudnessTarget = PlaybackSettings.DefaultLoudnessTarget, bool RedoGains = false,
    StreamQuality OnWifi = StreamQuality.Original, StreamQuality OnMobileData = StreamQuality.Opus160, StreamQuality Away = StreamQuality.Opus160,
    string? HomeNetworks = null, bool LowerAway = true);
