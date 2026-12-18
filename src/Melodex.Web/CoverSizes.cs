namespace Melodex.Web;

/// <summary>
/// Pictures asked for at the size they're shown (#369), rather than whole: covers are often 2000 pixels across and over
/// a megabyte, shown 40 or 150 pixels wide. The server keeps copies at these sizes. Covers on pages pick theirs as
/// they load (cover.js, which keeps to the same sizes); this is for pictures shown elsewhere, such as the player's.
/// </summary>
public static class CoverSizes
{
    /// <summary>The sizes the server keeps copies at, in pixels across.</summary>
    public static readonly int[] Sizes = [160, 320, 640, 1024];

    /// <summary>The picture at a size: the next one up the server keeps, or whole above them all.</summary>
    public static string? Sized(string? url, int pixels)
    {
        var size = Sizes.FirstOrDefault(s => s >= pixels);
        return CanSize(url) && size > 0 ? url + (url!.Contains('?') ? '&' : '?') + "size=" + size : url;
    }

    // Melodex's own pictures take a size; others (an upload being previewed, say) come as they are.
    private static bool CanSize(string? url) =>
        url is not null && url.StartsWith("api/v1/", StringComparison.Ordinal) && !url.Contains("size=", StringComparison.Ordinal)
        && (url.Contains("/artwork/", StringComparison.Ordinal) || url.Split('?')[0].EndsWith("/cover", StringComparison.Ordinal));
}
