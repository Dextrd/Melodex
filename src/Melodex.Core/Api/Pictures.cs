using Microsoft.Net.Http.Headers;
using Melodex.Core.Artwork;

namespace Melodex.Core.Api;

/// <summary>Pictures sent at a size asked for, with <c>size</c> (#369), or whole.</summary>
public static class Pictures
{
    /// <summary>
    /// The picture at the size asked for, or whole when none is asked for or it's no bigger. Its tag is the picture's
    /// version and the size, so a browser checking its copy is answered at once, before the picture is even read.
    /// Null when there's no picture after all.
    /// </summary>
    /// <param name="key">Names the picture and its version, for the kept copy.</param>
    /// <param name="version">The picture's version, for its tag.</param>
    /// <param name="open">The picture, or null when there's none.</param>
    /// <param name="whole">The picture sent whole, for when no size is asked or it's no bigger.</param>
    public static async Task<IResult?> SizedAsync(HttpContext http, SmallCovers small, int? size, string key, string version,
        DateTimeOffset? modified, Func<CancellationToken, ValueTask<Stream?>> open, Func<IResult?> whole, CancellationToken ct)
    {
        if (SmallCovers.SizeFor(size) is not { } chosen)
            return whole();
        var tag = new EntityTagHeaderValue($"\"{version}-{chosen}\"");
        if (http.Request.GetTypedHeaders().IfNoneMatch is { Count: > 0 } asked && asked.Any(t => t.Compare(tag, false)))
            return Results.StatusCode(StatusCodes.Status304NotModified);
        var (copy, found) = await small.GetAsync(key, chosen, open, ct);
        if (!found)
            return null;
        if (copy is null)
            return whole();
        return Results.File(copy.Path, copy.ContentType, lastModified: modified, entityTag: tag);
    }

    /// <summary>A file's contents to read, or null when it isn't there.</summary>
    public static Func<CancellationToken, ValueTask<Stream?>> FileAt(string path) =>
        _ => ValueTask.FromResult<Stream?>(File.Exists(path) ? File.OpenRead(path) : null);
}
