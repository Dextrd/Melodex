using System.Text.Json.Serialization;

namespace Melodex.Client;

/// <summary>What happens to a file once a better copy has replaced it.</summary>
public enum OldFiles
{
    /// <summary>Held outside the music folder for <see cref="UpgradeSettings.HoldDays"/>, so it can be put back, then deleted.</summary>
    Hold,

    /// <summary>Deleted straight away.</summary>
    Delete,
}

/// <summary>
/// How owned music below its cutoff is upgraded: replaced by a better copy of the same song, tagged as the old file was,
/// at its path with the new file's extension.
/// </summary>
public sealed record UpgradeSettings
{
    // When upgrades run is set with the other scheduled tasks now, under /schedules. These say where they are, and are
    // still read from an older install's settings to move them across; saving them here changes nothing.

    /// <summary>Upgrades are on a schedule. Read only: set with <c>PUT /schedules</c>.</summary>
    public bool Scheduled { get; init; } = true;

    /// <summary>The days their schedule's window opens on: all seven when it's the daily one. Read only.</summary>
    public IReadOnlyList<DayOfWeek> Days { get; init; } = [DayOfWeek.Monday];

    /// <summary>When their schedule's window opens. Read only.</summary>
    public TimeOnly From { get; init; } = new(1, 0);

    /// <summary>When it closes: the next day when it's earlier than <see cref="From"/>, as 22:00 to 04:00 is. Read only.</summary>
    public TimeOnly Until { get; init; } = new(6, 0);

    /// <summary>The schedules' time zone, as a browser names it (IANA). Read only.</summary>
    public string TimeZone { get; init; } = "UTC";

    /// <summary>The most <see cref="AtATime"/> may be.</summary>
    public const int MostAtATime = 20;

    /// <summary>
    /// How many upgrades a look through the whole library keeps going, from 1 to 20: as each finishes, the next is asked
    /// for in its place, until every song below its cutoff has been tried or the window closes.
    /// </summary>
    public int AtATime { get; init; } = 5;

    /// <summary>No longer used: a look carries on until everything's been tried. Kept so older settings still read.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? PerRun { get; init; }

    public OldFiles OldFiles { get; init; } = OldFiles.Hold;

    /// <summary>How long a replaced file is held, from 1 to 365 days.</summary>
    public int HoldDays { get; init; } = 14;
}

/// <summary>Upgrades' settings and where they stand.</summary>
/// <param name="Warning">Why an upgrade may lose stars, plays and playlists in the connected media server; null when it keeps them.</param>
/// <param name="NextRun">When the window upgrades are scheduled in next opens, while they're on a schedule.</param>
/// <param name="Running">Whether a look through the library is going now.</param>
/// <param name="Run">The look that's going, if one is.</param>
/// <param name="Upgradable">Matched files below their cutoff.</param>
/// <param name="Held">Files replaced by better copies that can still be put back, newest first.</param>
public sealed record UpgradeStatus(UpgradeSettings Settings, string? Warning, DateTime? NextRun, int Upgradable, IReadOnlyList<HeldFileInfo> Held,
    bool Running = false, UpgradeRunInfo? Run = null);

/// <summary>A look through the whole library for upgrades that's going.</summary>
/// <param name="ByHand">Started with Upgrade now, rather than by the schedule.</param>
/// <param name="Requester">Who its upgrades are asked for by, as Activity shows them.</param>
/// <param name="Asked">How many upgrades it's asked for so far.</param>
/// <param name="Going">How many upgrades are going now, of any look.</param>
/// <param name="Until">When the window it's in closes and it stops, if it's in one.</param>
public sealed record UpgradeRunInfo(bool ByHand, string Requester, DateTime StartedAt, int Asked, int Going, DateTime? Until);

/// <summary>A file an upgrade replaced, held outside the music folder until it's deleted.</summary>
/// <param name="Path">Where it was, relative to the music folder.</param>
/// <param name="ReplacedBy">The better copy's path.</param>
/// <param name="Was">Its quality.</param>
/// <param name="Now">The better copy's quality.</param>
/// <param name="FileId">The better copy's library file, to play it.</param>
public sealed record HeldFileInfo(Guid Id, Guid? TrackId, string Title, string Path, string ReplacedBy, FileQuality Was, FileQuality? Now, DateTime HeldAt,
    DateTime DeleteAt, string? CoverUrl = null, double? DurationSeconds = null, Guid? FileId = null);

/// <summary>What a look for upgrades found.</summary>
/// <param name="Upgradable">Files below their cutoff in what was looked through.</param>
/// <param name="Queued">Upgrades asked for: fewer when some are already being looked for, or there are more than one look asks for.</param>
/// <param name="Unplaced">
/// Files left out because their song is on no album in the catalogue, so a better copy would have nowhere to go.
/// </param>
public sealed record UpgradeSearch(int Upgradable, int Queued, int Unplaced = 0);
