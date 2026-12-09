using Melodex.Client;

namespace Melodex.Core.Data;

/// <summary>A song someone played (#2), as it was then, so history keeps it after the file or album goes.</summary>
public class Play
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid UserId { get; set; }

    /// <summary>The song's track ID, or a file of your own's file ID.</summary>
    public Guid TrackId { get; set; }

    public Guid? FileId { get; set; }
    public required string Title { get; set; }
    public required string ArtistCredit { get; set; }
    public Guid? ArtistId { get; set; }
    public Guid? AlbumId { get; set; }
    public string? AlbumTitle { get; set; }
    public string? CoverUrl { get; set; }
    public double? DurationSeconds { get; set; }

    /// <summary>MusicBrainz IDs where the file has them, which ListenBrainz matches plays by.</summary>
    public string? RecordingMbid { get; set; }

    public string? ReleaseMbid { get; set; }
    public DateTime PlayedAt { get; set; } = DateTime.UtcNow;
    public PlaySourceKind? SourceKind { get; set; }
    public Guid? SourceId { get; set; }
    public string? SourceName { get; set; }

    /// <summary><c>web</c>, or a Subsonic player's name.</summary>
    public string Client { get; set; } = "web";

    /// <summary>Announced to webhooks and the event stream.</summary>
    public bool Announced { get; set; }
}

/// <summary>
/// A song someone skipped within its first half minute, as a radio played it (#4): no radio plays it them again, and
/// songs by the same artist come up less, for <see cref="Listening.RadioService.SkipsKept"/>.
/// </summary>
public class RadioSkip
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid UserId { get; set; }
    public Guid TrackId { get; set; }
    public Guid? ArtistId { get; set; }
    public DateTime SkippedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// A mix made for someone (#5), on the For you tab: a daily one around a group of artists they play, or the weekly one of
/// songs they don't have. Remade each day or week, replacing the last; kept only as a copy, in a playlist.
/// </summary>
public class Mix
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid UserId { get; set; }
    public Melodex.Client.MixKind Kind { get; set; }

    /// <summary>Its place among that kind: daily mix 1 to 4.</summary>
    public int Number { get; set; }

    public required string Name { get; set; }

    /// <summary>Who's in it, to say so under its name: the artists it was made around, or most heard in it.</summary>
    public List<string> Artists { get; set; } = [];

    /// <summary>Its songs, in order, by track ID.</summary>
    public List<Guid> Tracks { get; set; } = [];

    public DateTime MadeAt { get; set; } = DateTime.UtcNow;

    /// <summary>The playlist it was kept as, while the mix lasts: Keep again offers to delete it.</summary>
    public Guid? KeptAs { get; set; }

    /// <summary>When it was kept: the playlist's been changed since if it was updated later.</summary>
    public DateTime? KeptAt { get; set; }
}

/// <summary>Someone's account on a scrobbling service, such as ListenBrainz or Last.fm, which their plays are sent to.</summary>
public class ScrobbleAccount
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid UserId { get; set; }

    /// <summary>The scrobbling plugin it's linked with (#236).</summary>
    public Guid PluginInstanceId { get; set; }

    public required string Username { get; set; }

    /// <summary>What the plugin sends plays with, such as a user token or session key, encrypted.</summary>
    public required string Secret { get; set; }

    public DateTime LinkedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastSentAt { get; set; }
    public string? Error { get; set; }

    /// <summary>The service turned the link down: nothing's sent until it's linked again.</summary>
    public bool Refused { get; set; }
}

/// <summary>A play still to send to one linked account; gone once it's sent.</summary>
public class ScrobbleSend
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid PlayId { get; set; }
    public Play Play { get; set; } = null!;
    public Guid AccountId { get; set; }
    public ScrobbleAccount Account { get; set; } = null!;
    public int Attempts { get; set; }
    public DateTime NextAttemptAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// A discovery plugin's answer about an artist or a song (#250): artists or songs like it, or its genres. Kept so pages
/// show at once, after a restart too, and refreshed in the background once it's old.
/// </summary>
public class DiscoveryAnswer
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid PluginInstanceId { get; set; }

    /// <summary>A hash of the plugin's settings when it answered: with other settings, such as another API key, it's asked afresh.</summary>
    public required string SettingsHash { get; set; }

    /// <summary>What it was asked for, one of <c>DiscoveryCapabilities</c>.</summary>
    public required string Capability { get; set; }

    /// <summary>What about, such as <c>artist|{id}</c> or <c>track|{id}</c>.</summary>
    public required string Subject { get; set; }

    /// <summary>How many it was asked for: an answer of fewer is all it has.</summary>
    public int AskedFor { get; set; }

    /// <summary>The answer, as JSON.</summary>
    public required string Json { get; set; }

    public DateTime AnsweredAt { get; set; } = DateTime.UtcNow;
}
