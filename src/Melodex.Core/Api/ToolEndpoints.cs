using Melodex.Client;
using Microsoft.EntityFrameworkCore;
using Melodex.Core.Access;
using Melodex.Core.Data;
using Melodex.Core.Listening;
using Melodex.Core.Library;
using Melodex.Core.Playlists;
using Melodex.Core.Tools;

namespace Melodex.Core.Api;

public static class ToolEndpoints
{
    public static RouteGroupBuilder MapToolEndpoints(this RouteGroupBuilder api)
    {
        var imports = api.MapGroup("/imports").WithTags("Imports").RequireScope(Scopes.Request);

        imports.MapPost("/peek", (PeekImport body) => Refusable(() => Task.FromResult(Results.Ok(ImportService.Peek(body)))))
            .WithName("PeekImport")
            .WithSummary("Read a list without importing it: what kind it is, how many songs it has, and for a CSV, what each column looks to hold.")
            .Produces<ImportPeek>().ProducesValidationProblem();

        imports.MapGet("", async (HttpContext http, ImportService service, CancellationToken ct) =>
                Owner(http) is { } user ? Results.Ok(await service.ListAsync(user, ct)) : NoOwner())
            .WithName("ListImports")
            .WithSummary("Your imports, newest first.")
            .Produces<IReadOnlyList<ImportSummary>>();

        imports.MapPost("", async (CreateImport body, HttpContext http, ImportService service, CancellationToken ct) =>
                Owner(http) is { } user
                    ? await Refusable(async () => { var made = await service.CreateAsync(user, body, ct); return Results.Created($"/api/v1/imports/{made.Id}", made); })
                    : NoOwner())
            .WithName("CreateImport")
            .WithSummary("Import a list: an M3U or M3U8 playlist, a CSV, or lines of \"Artist – Title\". Its songs are matched in the background, as a task in Activity.")
            .Produces<ImportSummary>(StatusCodes.Status201Created).ProducesValidationProblem();

        imports.MapGet("/unmatched", async (HttpContext http, ImportService service, CancellationToken ct) =>
                Owner(http) is { } user ? Results.Ok(await service.UnmatchedAsync(user, ct)) : NoOwner())
            .WithName("ListUnmatchedImportSongs")
            .WithSummary("Imported songs nothing was found for, waiting in Review to be matched or dismissed.")
            .Produces<IReadOnlyList<UnmatchedImportSong>>();

        imports.MapPost("/unmatched/{lineId:guid}/match", async (Guid lineId, MatchImportSong body, HttpContext http, ImportService service, CancellationToken ct) =>
                Owner(http) is { } user
                    ? await Refusable(async () => await service.MatchUnmatchedAsync(user, Caller.Of(http).Requester, lineId, body.TrackId, ct) ? Results.NoContent() : Results.NotFound())
                    : NoOwner())
            .WithName("MatchUnmatchedImportSong")
            .WithSummary("Say which song an unmatched one is: it goes into its import's playlist in its place, and is requested if the import asked for that.")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound).ProducesValidationProblem();

        imports.MapDelete("/unmatched/{lineId:guid}", async (Guid lineId, HttpContext http, ImportService service, CancellationToken ct) =>
                Owner(http) is { } user ? await service.DismissUnmatchedAsync(user, lineId, ct) ? Results.NoContent() : Results.NotFound() : NoOwner())
            .WithName("DismissUnmatchedImportSong")
            .WithSummary("Take an unmatched song out of Review without matching it.")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound);

        imports.MapPost("/services/peek", async (HttpRequest request, HttpContext http, ImportService service, CancellationToken ct) =>
                Owner(http) is { } user
                    ? await Refusable(async () => Results.Ok(await service.PeekServiceAsync(user, await FilesAsync(request, ct), ct)))
                    : NoOwner())
            .WithName("PeekServiceImport")
            .WithSummary("Read a music service's export of your data, sent as multipart form files (the zip, or the files from it): its playlists, liked songs and saved albums, and what's new since an earlier import of each.")
            .Accepts<IFormFileCollection>("multipart/form-data")
            .Produces<ServicePeek>().ProducesValidationProblem();

        imports.MapPost("/services", async (HttpRequest request, HttpContext http, ImportService service, CancellationToken ct) =>
                Owner(http) is { } user
                    ? await Refusable(async () =>
                    {
                        var files = await FilesAsync(request, ct);
                        var choice = request.Form["choice"].FirstOrDefault() is { Length: > 0 } json
                            ? System.Text.Json.JsonSerializer.Deserialize<CreateServiceImport>(json, MelodexJson.Options)
                            : null;
                        if (choice is null)
                            throw new ImportRefusedException("choice", "Say which lists to import.");
                        return Results.Ok(await service.CreateServiceAsync(user, files, choice, ct));
                    })
                    : NoOwner())
            .WithName("CreateServiceImport")
            .WithSummary("Import lists from a music service's export: the export's files as multipart form files, and a \"choice\" field holding a CreateServiceImport as JSON. Each list becomes an import, matched in the background; a list imported before brings only what's new.")
            .Accepts<IFormFileCollection>("multipart/form-data")
            .Produces<ImportBatch>().ProducesValidationProblem();

        imports.MapGet("/batches/{id:guid}", async (Guid id, HttpContext http, ImportService service, CancellationToken ct) =>
                Owner(http) is { } user ? await service.BatchAsync(user, id, ct) is { } batch ? Results.Ok(batch) : Results.NotFound() : NoOwner())
            .WithName("GetImportBatch")
            .WithSummary("The imports made together from one service's export.")
            .Produces<ImportBatch>().Produces(StatusCodes.Status404NotFound);

        imports.MapPost("/batches/{id:guid}/apply", async (Guid id, ApplyImportBatch body, HttpContext http, ImportService service, CancellationToken ct) =>
                Owner(http) is { } user
                    ? await Refusable(async () =>
                        await service.ApplyBatchAsync(user, Caller.Of(http).Requester, Caller.Of(http).May(Scopes.Listen), id, body, ct) is { } applied ? Results.Ok(applied) : Results.NotFound())
                    : NoOwner())
            .WithName("ApplyImportBatch")
            .WithSummary("Apply every import of a batch that's ready: each list makes its playlist, or adds what's new to the one an earlier import made, and albums are requested.")
            .Produces<ImportBatchApplied>().Produces(StatusCodes.Status404NotFound).ProducesValidationProblem().ProducesProblem(StatusCodes.Status409Conflict);

        imports.MapGet("/{id:guid}", async (Guid id, HttpContext http, ImportService service, CancellationToken ct) =>
                Owner(http) is { } user ? await service.GetAsync(user, id, ct) is { } import ? Results.Ok(import) : Results.NotFound() : NoOwner())
            .WithName("GetImport")
            .WithSummary("An import and its songs, each with what it was matched to.")
            .Produces<ImportDetail>().Produces(StatusCodes.Status404NotFound);

        imports.MapPut("/{id:guid}/lines/{lineId:guid}", async (Guid id, Guid lineId, ChangeImportLine body, HttpContext http, ImportService service, CancellationToken ct) =>
                Owner(http) is { } user
                    ? await Refusable(async () => await service.ChangeLineAsync(user, id, lineId, body, ct) is { } line ? Results.Ok(line) : Results.NotFound())
                    : NoOwner())
            .WithName("ChangeImportLine")
            .WithSummary("Choose which song one of an import's is, or leave it out, or put it back, before the import is applied.")
            .Produces<ImportLineInfo>().Produces(StatusCodes.Status404NotFound).ProducesValidationProblem();

        imports.MapPost("/{id:guid}/apply", async (Guid id, ApplyImport body, HttpContext http, ImportService service, CancellationToken ct) =>
                Owner(http) is { } user
                    ? await Refusable(async () =>
                        await service.ApplyAsync(user, Caller.Of(http).Requester, Caller.Of(http).May(Scopes.Listen), id, body, ct) is { } applied ? Results.Ok(applied) : Results.NotFound())
                    : NoOwner())
            .WithName("ApplyImport")
            .WithSummary("Apply an import: make a playlist of its songs or add them to one, request what you don't own, and send what wasn't found to Review. sameName says what a new playlist does when you have one with its name: by default the import is left unapplied (skipped).")
            .Produces<ImportApplied>().Produces(StatusCodes.Status404NotFound).ProducesValidationProblem().ProducesProblem(StatusCodes.Status409Conflict);

        imports.MapDelete("/{id:guid}", async (Guid id, HttpContext http, ImportService service, CancellationToken ct) =>
                Owner(http) is { } user ? await service.DeleteAsync(user, id, ct) ? Results.NoContent() : Results.NotFound() : NoOwner())
            .WithName("DeleteImport")
            .WithSummary("Delete an import, stopping its matching. A playlist it made stays, as do its requests.")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound);

        var exports = api.MapGroup("/exports").WithTags("Exports");

        exports.MapGet("/playlists", async (Guid[] id, PlaylistExportFormat? format, bool? keepMissing, string? prefix, HttpContext http, ExportService service, CancellationToken ct) =>
                Owner(http) is { } user
                    ? await Refusable(async () => await service.PlaylistsAsync(user, id, format ?? PlaylistExportFormat.M3u8, keepMissing ?? false, prefix, ct) is { } file
                        ? Results.File(file.Bytes, file.ContentType, file.Name)
                        : Results.NotFound())
                    : NoOwner())
            .RequireScope(Scopes.Listen)
            .WithName("ExportPlaylists")
            .WithSummary("Export your playlists: one as an M3U8 or CSV file, several as a zip of them. Songs you don't have are left out unless keepMissing; an M3U8's paths are relative to the music folder, or under prefix.")
            .Produces<byte[]>(contentType: "application/octet-stream").Produces(StatusCodes.Status404NotFound).ProducesValidationProblem();

        exports.MapGet("/library", async (LibraryExportRows? rows, LibraryExportColumn[] column, ExportService service, CancellationToken ct) =>
                await Refusable(async () =>
                {
                    var file = await service.LibraryAsync(rows ?? LibraryExportRows.Songs, column, ct);
                    return Results.File(file.Bytes, file.ContentType, file.Name);
                }))
            .RequireScope(Scopes.Read)
            .WithName("ExportLibrary")
            .WithSummary("Export the library as a CSV: a row for each song you have, or each album you have some of, with the columns asked for (all of them if none are).")
            .Produces<byte[]>(contentType: "text/csv").ProducesValidationProblem();

        MapMusicExports(api);
        return api;
    }

    // Exporting music as files (#428): plan, start, follow, download, remove.
    private static void MapMusicExports(RouteGroupBuilder api)
    {
        var music = api.MapGroup("/exports/music").WithTags("Exports");

        music.MapPost("/plan", async (StartMusicExport body, HttpContext http, MusicExports service, CancellationToken ct) =>
                Owner(http) is { } user ? await Refusable(async () => Results.Ok(await service.PlanAsync(user, body, ct))) : NoExportOwner())
            .RequireScope(Scopes.Export)
            .WithName("PlanMusicExport")
            .WithSummary("What an export would be, without starting it: how many songs, how big (estimated when converting), how many are converted and "
                + "how many of those are lossy already, about how long converting takes, and whether it comes as a zip and is made by a task.")
            .Produces<MusicExportPlan>().ProducesValidationProblem();

        music.MapPost("", async (StartMusicExport body, HttpContext http, MusicExports service, CancellationToken ct) =>
                Owner(http) is { } user
                    ? await Refusable(async () => { var made = await service.StartAsync(user, body, ct); return Results.Created($"/api/v1/exports/music/{made.Id}", made); })
                    : NoExportOwner())
            .RequireScope(Scopes.Export)
            .WithName("StartMusicExport")
            .WithSummary("Export music: songs, albums, artists, playlists, listen-now songs or the whole library (items), as they are or converted (quality). "
                + "One song comes as its file, more as a zip. One only copied is ready at once: download it from downloadUrl, made as it downloads. "
                + "One that converts, or the library, is made by a task in Activity: follow it with GET /exports/music/{id} until it's ready, then download it.")
            .Produces<MusicExportInfo>(StatusCodes.Status201Created).ProducesValidationProblem();

        music.MapGet("", async (HttpContext http, MusicExports service, CancellationToken ct) =>
                Owner(http) is { } user ? Results.Ok(await service.ListAsync(user, ct)) : NoExportOwner())
            .RequireScope(Scopes.Export)
            .WithName("ListMusicExports")
            .WithSummary("Your exports that haven't expired, newest first.")
            .Produces<IReadOnlyList<MusicExportInfo>>();

        music.MapGet("/{id:guid}", async (Guid id, HttpContext http, MusicExports service, CancellationToken ct) =>
                Owner(http) is { } user ? await service.GetAsync(user, id, ct) is { } found ? Results.Ok(found) : Results.NotFound() : NoExportOwner())
            .RequireScope(Scopes.Export)
            .WithName("GetMusicExport")
            .WithSummary("An export of yours: whether it's ready, how far it's got, and once it's ready, a signed URL to download it from.")
            .Produces<MusicExportInfo>().Produces(StatusCodes.Status404NotFound);

        music.MapDelete("/{id:guid}", async (Guid id, HttpContext http, MusicExports service, CancellationToken ct) =>
                Owner(http) is { } user ? await service.RemoveAsync(user, id, ct) ? Results.NoContent() : Results.NotFound() : NoExportOwner())
            .RequireScope(Scopes.Export)
            .WithName("RemoveMusicExport")
            .WithSummary("Stop an export being made, if it is, and remove it and its file.")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound);

        music.MapGet("/{id:guid}/file", async (Guid id, long? exp, string? sig, HttpContext http, MelodexDbContext db, MusicExports service, StreamSigner signer,
                Microsoft.Extensions.Options.IOptions<MelodexOptions> options, CancellationToken ct) =>
            {
                if (!signer.Verify(MusicExports.FilePath(id.ToString()), exp ?? 0, sig))
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
                if (await db.MusicExports.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.ExpiresAt > DateTime.UtcNow, ct) is not { } export
                    || export.State != MusicExportState.Ready)
                    return Results.NotFound();
                if (export.Stored)
                {
                    var stored = service.StoredPath(export);
                    return File.Exists(stored)
                        ? Results.File(stored, ContentType(export.FileName), export.FileName, enableRangeProcessing: true)
                        : Results.NotFound();
                }
                var (songs, quality) = await service.ContentAsync(export, ct);
                if (songs.Count == 0)
                    return Results.NotFound();
                if (songs.Count == 1)
                    return Results.File(songs[0].Source, ContentType(songs[0].Source), export.FileName, enableRangeProcessing: true);
                // Made as it downloads: nothing written on the server, so no ranges.
                return Results.Stream(async body => await MusicExports.WriteZipAsync(body, songs, quality, null, null, http.RequestAborted),
                    "application/zip", export.FileName);
            })
            .AllowAnyone()
            .WithName("DownloadMusicExport")
            .WithSummary("Download an export, once it's ready. Needs the signature from its downloadUrl. One made by a task honours range requests, so a "
                + "dropped download can carry on; one made as it downloads can't.")
            .Produces<byte[]>(contentType: "application/zip").Produces(StatusCodes.Status403Forbidden).Produces(StatusCodes.Status404NotFound);
    }

    private static string ContentType(string name) => Path.GetExtension(name).ToLowerInvariant() is ".zip" ? "application/zip" : MediaTypes.For(name);

    private static IResult NoExportOwner() =>
        Results.Problem("Exports belong to a user, and this key doesn't: make a new one.", statusCode: StatusCodes.Status403Forbidden, title: "No user");

    // The files of a multipart form, each read whole, up to the most an export may be.
    private static async Task<IReadOnlyList<(string Name, byte[] Bytes)>> FilesAsync(HttpRequest request, CancellationToken ct)
    {
        if (!request.HasFormContentType)
            throw new ImportRefusedException("files", "Send the export's files as a multipart form.");
        var form = await request.ReadFormAsync(ct);
        if (form.Files.Sum(f => f.Length) > ImportService.MaxExport)
            throw new ImportRefusedException("files", "Keep it to 30 MB. If it's bigger, choose only the files with your library and playlists in.");
        var files = new List<(string, byte[])>();
        foreach (var file in form.Files)
        {
            using var copy = new MemoryStream();
            await file.CopyToAsync(copy, ct);
            files.Add((file.FileName, copy.ToArray()));
        }
        return files;
    }

    private static Guid? Owner(HttpContext http) => Caller.Of(http).UserId;

    private static IResult NoOwner() =>
        Results.Problem("Imports belong to a user, and this key doesn't: make a new one.", statusCode: StatusCodes.Status403Forbidden, title: "No user");

    private static async Task<IResult> Refusable(Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (ImportRefusedException e)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { [e.Field] = [e.Message] });
        }
        catch (PlaylistRefusedException e)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { [e.Field] = [e.Message] });
        }
        catch (ExportRefusedException e)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { [e.Field] = [e.Message] });
        }
        catch (LibraryBusyException e)
        {
            return Results.Problem(e.Message, statusCode: StatusCodes.Status409Conflict, title: "The library is being scanned");
        }
    }
}
