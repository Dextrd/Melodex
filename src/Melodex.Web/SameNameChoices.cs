using Melodex.Client;

namespace Melodex.Web;

/// <summary>What an import can do with a playlist that has the name it would make, as the import pages offer it.</summary>
public static class SameNameChoices
{
    public static readonly IReadOnlyList<ImportNameClash> All =
        [ImportNameClash.Ignore, ImportNameClash.Overwrite, ImportNameClash.AppendNew, ImportNameClash.KeepBoth];

    public static string Of(ImportNameClash choice) => choice switch
    {
        ImportNameClash.Overwrite => "Replace its songs with these",
        ImportNameClash.AppendNew => "Add the songs it doesn't have to its end",
        ImportNameClash.KeepBoth => "Make another with the same name",
        _ => "Leave it, and don't apply",
    };

    /// <summary>The playlist of these with this name, folders and all, case aside.</summary>
    public static PlaylistSummary? Taken(IEnumerable<PlaylistSummary>? playlists, string name) =>
        name.Trim() is { Length: > 0 } wanted
            ? playlists?.Where(p => string.Equals(p.Name.Trim(), wanted, StringComparison.CurrentCultureIgnoreCase)).MaxBy(p => p.UpdatedAt)
            : null;
}
