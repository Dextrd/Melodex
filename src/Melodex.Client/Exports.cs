namespace Melodex.Client;

/// <summary>What playlists are exported as.</summary>
public enum PlaylistExportFormat
{
    /// <summary>An M3U8 playlist, with each song's length, artist and title, and its file's path.</summary>
    M3u8,

    /// <summary>A CSV of each song's artist, title, album, length, ISRC and MusicBrainz ID, as other services' importers take.</summary>
    Csv,
}

/// <summary>What the library is exported as: a row for each song you have, or for each album.</summary>
public enum LibraryExportRows
{
    Songs,
    Albums,
}

/// <summary>A column of the library's CSV. Some are only for songs, some only for albums.</summary>
public enum LibraryExportColumn
{
    Artist,
    Album,
    Title,
    Year,
    Disc,
    Track,
    Length,
    Owned,
    Path,
    Format,
    Quality,
    Isrc,
    MusicBrainzId,
}

public static class LibraryExportColumns
{
    /// <summary>The columns each kind of row has, in order.</summary>
    public static IReadOnlyList<LibraryExportColumn> For(LibraryExportRows rows) => rows == LibraryExportRows.Songs
        ?
        [
            LibraryExportColumn.Artist, LibraryExportColumn.Album, LibraryExportColumn.Title, LibraryExportColumn.Year, LibraryExportColumn.Disc,
            LibraryExportColumn.Track, LibraryExportColumn.Length, LibraryExportColumn.Path, LibraryExportColumn.Format, LibraryExportColumn.Quality,
            LibraryExportColumn.Isrc, LibraryExportColumn.MusicBrainzId,
        ]
        :
        [
            LibraryExportColumn.Artist, LibraryExportColumn.Album, LibraryExportColumn.Year, LibraryExportColumn.Owned, LibraryExportColumn.Format,
            LibraryExportColumn.Quality, LibraryExportColumn.MusicBrainzId,
        ];

    /// <summary>Each column's name, as its header says it.</summary>
    public static string Name(LibraryExportColumn column) => column switch
    {
        LibraryExportColumn.Track => "Track number",
        LibraryExportColumn.Isrc => "ISRC",
        LibraryExportColumn.MusicBrainzId => "MusicBrainz ID",
        _ => column.ToString(),
    };
}

/// <summary>What a music export takes in (#428): a song, an album, an artist, a playlist, a listen-now song, or everything.</summary>
public enum MusicExportKind
{
    /// <summary>A song you have, by its track: its own file, as it plays.</summary>
    Track,

    /// <summary>A file in your music folder, by its ID, such as one no catalogue knows.</summary>
    File,

    /// <summary>A song fetched to listen to, by its listen-now ID, as its copy is.</summary>
    ListenNow,

    /// <summary>The songs you have of an album.</summary>
    Album,

    /// <summary>The songs you have by an artist.</summary>
    Artist,

    /// <summary>One of your playlists: the songs in it you have, in its order.</summary>
    Playlist,

    /// <summary>The whole library. It takes no ID.</summary>
    Library,
}

/// <summary>Something to export, and its ID (none for the library).</summary>
public sealed record MusicExportItem(MusicExportKind Kind, Guid? Id = null);

/// <summary>What songs are exported as: as they are, or converted to one of these.</summary>
public enum MusicExportFormat
{
    /// <summary>Each file as it is, untouched.</summary>
    Original,
    Mp3,
    Opus,

    /// <summary>AAC, in an .m4a file.</summary>
    Aac,
}

/// <summary>How an MP3 is made: at a constant bitrate, or at a variable quality (LAME's V0 to V9).</summary>
public enum Mp3Mode
{
    Constant,
    Variable,
}

/// <summary>
/// What quality songs are exported in. A lossless file is converted to what's asked. A lossy one in the same format
/// is converted only if it's above what's asked, never up: an MP3 at 192 kbps asked for as MP3 320 comes as it is. A
/// lossy one in another format comes as asked (Opus at 128 asked for as MP3 320 is an MP3 at 320), unless
/// <see cref="LeaveLossy"/>.
/// </summary>
/// <param name="Kbps">The bitrate, for a constant-bitrate MP3 (128 to 320), Opus (64 to 256) or AAC (96 to 320). The format's usual one when left out.</param>
/// <param name="Vbr">A variable MP3's quality, from 0 (best, about 245 kbps) to 9 (about 65 kbps). 0 when left out.</param>
/// <param name="LeaveLossy">Lossy files come as they are, whatever their format: only lossless ones are converted.</param>
public sealed record MusicExportQuality(MusicExportFormat Format = MusicExportFormat.Original, int? Kbps = null, Mp3Mode Mp3Mode = Mp3Mode.Constant,
    int? Vbr = null, bool LeaveLossy = false)
{
    /// <summary>Starting points to choose from.</summary>
    public static readonly IReadOnlyList<(string Name, MusicExportQuality Quality)> Presets =
    [
        ("MP3 320", new(MusicExportFormat.Mp3, 320)),
        ("MP3 V0", new(MusicExportFormat.Mp3, Mp3Mode: Mp3Mode.Variable, Vbr: 0)),
        ("AAC 256", new(MusicExportFormat.Aac, 256)),
        ("Opus 160", new(MusicExportFormat.Opus, 160)),
    ];

    /// <summary>The lowest and highest bitrate each format can be asked for, and what it is when none is.</summary>
    public static (int Min, int Max, int Usual) Range(MusicExportFormat format) => format switch
    {
        MusicExportFormat.Mp3 => (128, 320, 320),
        MusicExportFormat.Opus => (64, 256, 160),
        MusicExportFormat.Aac => (96, 320, 256),
        _ => (0, 0, 0),
    };

    /// <summary>About how many kbps LAME's variable qualities come to, from V0 to V9.</summary>
    public static readonly IReadOnlyList<int> VbrKbps = [245, 225, 190, 175, 165, 130, 115, 100, 85, 65];

    /// <summary>The bitrate asked for, or about what it comes to for a variable MP3; 0 for files as they are.</summary>
    public int TargetKbps => Format switch
    {
        MusicExportFormat.Original => 0,
        MusicExportFormat.Mp3 when Mp3Mode == Mp3Mode.Variable => VbrKbps[Math.Clamp(Vbr ?? 0, 0, 9)],
        _ => Math.Clamp(Kbps ?? Range(Format).Usual, Range(Format).Min, Range(Format).Max),
    };

    /// <summary>Within what may be asked for: bitrates and qualities brought into range.</summary>
    public MusicExportQuality Normalised() => Format switch
    {
        MusicExportFormat.Original => new(),
        MusicExportFormat.Mp3 when Mp3Mode == Mp3Mode.Variable => this with { Kbps = null, Vbr = Math.Clamp(Vbr ?? 0, 0, 9) },
        _ => this with { Kbps = TargetKbps, Mp3Mode = Mp3Mode.Constant, Vbr = null },
    };

    /// <summary>In a few words, such as "MP3 320 kbps", "MP3 V0" or "as they are".</summary>
    public string Describe() => Format switch
    {
        MusicExportFormat.Original => "as they are",
        MusicExportFormat.Mp3 when Mp3Mode == Mp3Mode.Variable => $"MP3 V{Math.Clamp(Vbr ?? 0, 0, 9)}",
        MusicExportFormat.Aac => $"AAC {TargetKbps} kbps",
        MusicExportFormat.Opus => $"Opus {TargetKbps} kbps",
        _ => $"MP3 {TargetKbps} kbps",
    };
}

/// <summary>Body of <c>POST /exports/music</c> and <c>POST /exports/music/plan</c>.</summary>
/// <param name="Name">What to call it, for the zip's name. Made up from what's in it when left out.</param>
public sealed record StartMusicExport(IReadOnlyList<MusicExportItem> Items, MusicExportQuality? Quality = null, string? Name = null);

/// <summary>What an export would be, before it starts.</summary>
/// <param name="Songs">How many songs it has.</param>
/// <param name="Missing">Songs asked for that you don't have, or whose file isn't there: left out.</param>
/// <param name="Bytes">How big it comes to: exact as they are, estimated when converting.</param>
/// <param name="Estimated">The size is an estimate, as songs are converted.</param>
/// <param name="Converted">How many songs are converted.</param>
/// <param name="LossyToLossy">Of those, how many are lossy already: converting them loses a little more.</param>
/// <param name="ConvertSeconds">About how long converting takes, in seconds.</param>
/// <param name="Zip">It comes as a zip, rather than one file.</param>
/// <param name="Task">It's made by a task in Activity, then downloaded, rather than downloaded as it's made.</param>
public sealed record MusicExportPlan(string Name, int Songs, int Missing, long Bytes, bool Estimated, int Converted, int LossyToLossy,
    double ConvertSeconds, bool Zip, bool Task);

/// <summary>Where an export is.</summary>
public enum MusicExportState
{
    /// <summary>Waiting for its task to start.</summary>
    Queued,

    /// <summary>Being made.</summary>
    Running,

    /// <summary>Ready to download.</summary>
    Ready,
    Failed,
    Cancelled,
}

/// <summary>An export of yours, as listed.</summary>
/// <param name="Songs">How many songs are in it.</param>
/// <param name="Bytes">Its size, once it's made; for one downloaded as it's made, about what it'll be.</param>
/// <param name="Done">Songs done so far, while it's being made.</param>
/// <param name="ExpiresAt">When it's removed: its file, and this.</param>
/// <param name="TaskId">The task making it, in Activity.</param>
/// <param name="DownloadUrl">A signed URL for it, once it's ready: no credentials needed, and it works for 12 hours. Ranges are honoured for those made by a task, so a dropped download resumes.</param>
public sealed record MusicExportInfo(Guid Id, string Name, MusicExportState State, MusicExportQuality Quality, int Songs, long? Bytes, int Done,
    DateTime CreatedAt, DateTime? ExpiresAt, Guid? TaskId, string? DownloadUrl, string? Error);
