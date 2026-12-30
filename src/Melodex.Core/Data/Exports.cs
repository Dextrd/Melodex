using Melodex.Client;

namespace Melodex.Core.Data;

/// <summary>
/// An export of music someone asked for (#428). One downloaded as it's made has no file of its own; one made by a task
/// is written under the exports folder, and removed with this when it expires.
/// </summary>
public class MusicExport
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid UserId { get; set; }

    /// <summary>What it's called, and its download's name without the extension.</summary>
    public string Name { get; set; } = "";

    /// <summary>What was asked for, as <see cref="StartMusicExport"/>, with its quality brought into range.</summary>
    public string RequestJson { get; set; } = "{}";

    public MusicExportState State { get; set; }

    /// <summary>Made by a task and written to a file, rather than downloaded as it's made.</summary>
    public bool Stored { get; set; }

    /// <summary>The name it downloads as, with its extension: a song's file name, or a zip's.</summary>
    public string FileName { get; set; } = "";

    public int Songs { get; set; }

    /// <summary>Done so far, while a task makes it.</summary>
    public int Done { get; set; }

    /// <summary>Its size: the file's once it's made, or about what it'll be.</summary>
    public long? Bytes { get; set; }

    public Guid? TaskId { get; set; }

    public string? Error { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? FinishedAt { get; set; }

    /// <summary>When it's removed, file and all.</summary>
    public DateTime ExpiresAt { get; set; }
}
