using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Melodex.Client;
using Melodex.Core.Data;
using Melodex.Core.Import;
using Melodex.Core.Plugins;

namespace Melodex.Core.Library;

/// <summary>
/// Editing an excluded file's own tags (#15), which the library shows it by and a format moves it by, as no catalogue has
/// any for it. The beets worker writes them to the file.
/// </summary>
public sealed partial class FileTagEditor(MelodexDbContext db, IImportWorker worker, ConnectorPlugins connectors, IOptions<MelodexOptions> options,
    ILogger<FileTagEditor> logger)
{
    public const int MostGenres = 3;

    public static FileTagsEdit Read(LibraryFile file)
    {
        var tags = FileTags.Parse(file.TagsJson);
        return new FileTagsEdit(tags.Title, tags.Artist, tags.AlbumArtist, tags.Album, tags.Track, tags.Disc, tags.Date, SongGenres.Lines(file.Genres));
    }

    /// <summary>Why these can't be written, by field; empty when they can.</summary>
    public static Dictionary<string, string[]> Validate(FileTagsEdit edit)
    {
        var errors = new Dictionary<string, string[]>();
        if (edit.Track is < 1 or > 999)
            errors["track"] = ["A track number is from 1 to 999."];
        if (edit.Disc is < 1 or > 99)
            errors["disc"] = ["A disc number is from 1 to 99."];
        if (!string.IsNullOrWhiteSpace(edit.Year) && !DatePattern().IsMatch(edit.Year.Trim()))
            errors["year"] = ["Give a year, such as 1994, or a date, such as 1994-08-22."];
        if (Genres(edit).Count > MostGenres)
            errors["genres"] = [$"Up to {MostGenres} genres."];
        return errors;
    }

    /// <summary>Writes them to the file and reads it again. Null when it's done, else why not.</summary>
    public async Task<string?> WriteAsync(LibraryFile file, FileTagsEdit edit, CancellationToken ct)
    {
        static string Text(string? value) => value?.Trim() ?? "";
        var tags = new Dictionary<string, string>
        {
            ["title"] = Text(edit.Title),
            ["artist"] = Text(edit.Artist),
            ["albumartist"] = Text(edit.AlbumArtist),
            ["album"] = Text(edit.Album),
            ["track"] = edit.Track?.ToString() ?? "",
            ["disc"] = edit.Disc?.ToString() ?? "",
            ["date"] = Text(edit.Year),
            ["genres"] = string.Join('\n', Genres(edit)),
        };
        FormatResult result;
        try
        {
            result = await worker.FormatAsync(new FormatRequest([new FormatFile(file.Path, tags, null, false)], new Dictionary<string, FormatArtwork>(), null), ct);
        }
        catch (Exception e) when (e is HttpRequestException or ImportException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return $"the beets worker, which writes the music folder, isn't answering: {e.Message}";
        }
        if (result.Files.FirstOrDefault(f => f.Path == file.Path) is not { NewPath: not null })
        {
            var why = result.Files.FirstOrDefault()?.Error ?? "it couldn't be written";
            logger.LogWarning("Couldn't write the tags of {Path}: {Reason}", file.Path, why);
            return why;
        }
        FormatTask.Reread(file, Path.GetFullPath(options.Value.LibraryPath), logger);
        await db.SaveChangesAsync(CancellationToken.None);
        logger.LogInformation("Wrote the tags of {Path}", file.Path);
        await FormatTask.TellMediaServerAsync(connectors, [file.Path], logger, CancellationToken.None);
        return null;
    }

    private static List<string> Genres(FileTagsEdit edit) =>
        (edit.Genres ?? []).Select(g => g.Trim()).Where(g => g.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    [GeneratedRegex(@"^\d{4}(-\d{2}(-\d{2})?)?$")]
    private static partial Regex DatePattern();
}
