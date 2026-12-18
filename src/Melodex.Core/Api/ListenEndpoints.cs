using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Melodex.Client;
using Melodex.Core.Access;
using Melodex.Core.Data;
using Melodex.Core.Events;
using Melodex.Core.Library;
using Melodex.Core.Listening;

namespace Melodex.Core.Api;

public static class ListenEndpoints
{
    public static RouteGroupBuilder MapListenEndpoints(this RouteGroupBuilder api)
    {
        var listen = api.MapGroup("/listen").WithTags("Listen now");

        listen.MapPost("", async (StartListen body, HttpContext http, ListenNowService service, CancellationToken ct) =>
            {
                try
                {
                    var items = await service.StartAsync(body, Caller.Of(http).Requester, ct);
                    return items is null ? Results.NotFound() : Results.Accepted(null, await service.ToInfoAsync(items, ct));
                }
                catch (ListenNowException e)
                {
                    // Code "owned": you have it, so play it from the library instead.
                    return Results.Problem(e.Message, statusCode: StatusCodes.Status409Conflict, title: "Nothing to listen to",
                        extensions: e.Code is { } code ? new Dictionary<string, object?> { ["code"] = code } : null);
                }
            })
            .RequireScope(Scopes.Listen)
            .WithName("StartListening")
            .WithSummary("Fetch a track to listen to without adding it to the library, or an album's missing tracks in order. "
                         + "A track already on its way or playable is returned as it is. Refused (409, with code \"owned\") for tracks you have.")
            .Produces<IReadOnlyList<ListenNowInfo>>(StatusCodes.Status202Accepted).Produces(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

        listen.MapGet("", (ListenNowService service, bool? all, CancellationToken ct) => service.ListAsync(all == true, ct))
            .WithName("ListListening")
            .WithSummary("Listen-now tracks still to play, fetch or add, newest first. With all=true, the latest 200 of every kind, "
                         + "including those discarded, expired or added to the library.");

        listen.MapGet("/{id:guid}", async (Guid id, MelodexDbContext db, ListenNowService service, CancellationToken ct) =>
                await db.ListenNowItems.FindAsync([id], ct) is { } item ? Results.Ok((await service.ToInfoAsync([item], ct))[0]) : Results.NotFound())
            .WithName("GetListening").WithSummary("One listen-now track, with a fresh stream URL while it's playable.")
            .Produces<ListenNowInfo>().Produces(StatusCodes.Status404NotFound);

        listen.MapGet("/{id:guid}/stream", async (Guid id, long? exp, string? sig, [FromQuery(Name = "as")] string? asked, string? keep, string? q, string? network, bool? whole, HttpContext http,
                MelodexDbContext db, ListenNowService service, StreamSigner signer, StreamCopies copies, SettingsService settings, CancellationToken ct) =>
            {
                if (!signer.Verify(ListenNowService.StreamPath(id), exp ?? 0, sig))
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
                if (await db.ListenNowItems.FindAsync([id], ct) is not { } item || service.FullPath(item) is not { } file || !File.Exists(file))
                    return Results.NotFound();
                await service.TouchAsync(item, ct);
                var kbps = HomeNetworks.KbpsFor(http, await settings.GetPlaybackAsync(ct), q, network);
                return await copies.ServeAsync(file, item.Codec, asked, keep, kbps, whole == true, ct);
            })
            .AllowAnyone()
            .WithName("StreamListening")
            .WithSummary("The file, with range requests for seeking. Needs the signature from its stream URL. Each play keeps it for the expiry setting from then. "
                + "With as=webm, Opus in an Ogg file comes in WebM instead, for Safari, which gets its time wrong. "
                + "With as=mp4, the song comes in fragmented MP4, for Media Source Extensions: its own sound if it's AAC or named in keep (such as keep=flac,opus), otherwise AAC. "
                + "Song quality (Settings → Playback): the server chooses the quality from where the request comes from, home or away, and network=cellular "
                + "if the app knows it's on mobile data. q overrides it: q=original for the file as it is, or q=opus256, 192, 160, 128 or 96. "
                + "Made smaller, a song in lossless, or lossy at a good deal more, comes as Opus at that bitrate: in Ogg, in WebM with as=webm, or in the MP4 "
                + "with as=mp4 (AAC there unless keep names opus). It's sent as it's made the first time, without ranges; with whole=true, once it's made, "
                + "with ranges for seeking.")
            .Produces(StatusCodes.Status200OK).Produces(StatusCodes.Status206PartialContent).Produces(StatusCodes.Status403Forbidden).Produces(StatusCodes.Status404NotFound);

        foreach (var version in new[] { 2, 1 })
            listen.MapGet(version == 2 ? "/{id:guid}/spectrum" : "/{id:guid}/bars", async (Guid id, long? exp, string? sig, bool? warm, int? bands,
                    HttpContext http, MelodexDbContext db, ListenNowService service, StreamSigner signer, SpectrumMaker maker, SettingsService settings,
                    CancellationToken ct) =>
                {
                    if (!signer.Verify(ListenNowService.StreamPath(id), exp ?? 0, sig))
                        return Results.StatusCode(StatusCodes.Status403Forbidden);
                    if (await db.ListenNowItems.FindAsync([id], ct) is not { } item || service.FullPath(item) is not { } file || !File.Exists(file))
                        return Results.NotFound();
                    return await SpectrumAsync(file, null, version, bands, warm == true, http, maker, settings, ct);
                })
                .AllowAnyone()
                .WithName(version == 2 ? "GetListeningSpectrum" : "GetListeningBars")
                .WithSummary((version == 2 ? SpectrumSummary : BarsSummary) + " Needs the signature from its stream URL.")
                .Produces(StatusCodes.Status200OK, contentType: "application/octet-stream").Produces(StatusCodes.Status202Accepted)
                .Produces(StatusCodes.Status403Forbidden).Produces(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status503ServiceUnavailable)
                .ProducesProblem(StatusCodes.Status400BadRequest);

        listen.MapGet("/{id:guid}/lyrics", async (Guid id, MelodexDbContext db, ListenNowService service, ListenNowLyrics lyrics, CancellationToken ct) =>
            {
                if (await db.ListenNowItems.FindAsync([id], ct) is not { } item)
                    return Results.NotFound();
                if (lyrics.IsLooking(id))
                    return Results.Accepted();
                // Found beside it, or in its own tags.
                return Results.Ok(service.FullPath(item) is { } file && File.Exists(file)
                    ? LyricsFiles.Lyrics(file)
                    : new TrackLyrics(LyricsKind.None, [], null));
            })
            .WithName("GetListeningLyrics")
            .WithSummary("A song's lyrics while it's fetched to listen to: 202 while they're still being looked for, after it's ready to play.")
            .Produces<TrackLyrics>().Produces(StatusCodes.Status202Accepted).Produces(StatusCodes.Status404NotFound);

        listen.MapPost("/{id:guid}/add", async (Guid id, MelodexDbContext db, ListenNowService service, CancellationToken ct) =>
            {
                if (await db.ListenNowItems.FindAsync([id], ct) is not { } item)
                    return Results.NotFound();
                try
                {
                    await service.AddAsync(item, ct);
                    return Results.Accepted(null, (await service.ToInfoAsync([item], ct))[0]);
                }
                catch (LibraryBusyException e)
                {
                    return Results.Problem(e.Message, statusCode: StatusCodes.Status409Conflict, title: "The library is being scanned");
                }
                catch (ListenNowException e)
                {
                    return Results.Problem(e.Message, statusCode: StatusCodes.Status409Conflict, title: "Can't add it");
                }
            })
            .RequireScope(Scopes.Listen).WithName("AddListening")
            .WithSummary("Add a playable track to the library: it's filed by beets and announced to the media server, without fetching it again. "
                         + "Follow it until it's in the library, then use its media server track ID.")
            .Produces<ListenNowInfo>(StatusCodes.Status202Accepted).Produces(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

        listen.MapDelete("/{id:guid}", async (Guid id, MelodexDbContext db, ListenNowService service, CancellationToken ct) =>
            {
                if (await db.ListenNowItems.FindAsync([id], ct) is not { } item)
                    return Results.NotFound();
                try
                {
                    await service.DiscardAsync(item, ct);
                    return Results.NoContent();
                }
                catch (ListenNowException e)
                {
                    return Results.Problem(e.Message, statusCode: StatusCodes.Status409Conflict, title: "Can't discard it");
                }
            })
            .RequireScope(Scopes.Listen).WithName("DiscardListening").WithSummary("Stop fetching a track, or delete its file now instead of when it expires.");

        // ---- Tracks you have ----

        api.MapGet("/tracks/{id:guid}/play", async (Guid id, Guid? edition, MelodexDbContext db, StreamSigner signer, CancellationToken ct) =>
            {
                // Its own file first, else one of a recording sharing an ISRC with it (#261).
                var same = (await SameSong.RecordingsAsync(db, [id], ct))[id];
                var file = await db.LibraryFiles.Where(f => f.TrackId != null && same.Contains(f.TrackId.Value))
                    .OrderByDescending(f => f.TrackId == id).ThenByDescending(f => edition != null && f.EditionId == edition).ThenBy(f => f.Path)
                    .Select(f => new
                    {
                        f.Id, f.Path, f.Duration, f.EditionId, f.Track!.Title, f.Track.ArtistCredit, f.Track.ArtistId,
                        AlbumId = (Guid?)f.Edition!.AlbumId, AlbumTitle = f.Edition.Album.Title, f.TrackGain, f.TrackPeak, f.AlbumGain, f.AlbumPeak,
                    })
                    .FirstOrDefaultAsync(ct);
                if (file is null)
                    return Results.NotFound();
                var codec = MediaTypes.CodecFor(file.Path);
                return Results.Ok(new PlayInfo(id, file.Id, file.Title, file.ArtistCredit, file.ArtistId, file.AlbumId, file.AlbumTitle,
                    file.AlbumId is { } album ? LibraryView.CoverUrl(album, file.EditionId) : null, file.Duration?.TotalSeconds,
                    codec, MediaTypes.For(file.Path, codec), signer.Sign(LibraryStreamPath(file.Id)))
                {
                    Gain = new SongGain(file.TrackGain, file.TrackPeak, file.AlbumGain, file.AlbumPeak),
                });
            })
            .WithTags("Library")
            .RequireScope(Scopes.Listen).WithName("PlayTrack").WithSummary("How to play a track you have: a signed stream URL for its file in your music folder. 404 if you don't have it.")
            .Produces<PlayInfo>().Produces(StatusCodes.Status404NotFound);

        api.MapGet("/library/files/{id:guid}/play", async (Guid id, MelodexDbContext db, StreamSigner signer, CancellationToken ct) =>
            {
                var file = await db.LibraryFiles.Include(f => f.Track).Include(f => f.Edition).ThenInclude(e => e!.Album)
                    .FirstOrDefaultAsync(f => f.Id == id && f.HiddenAt == null, ct);
                if (file is null)
                    return Results.NotFound();
                var tags = FileTags.Parse(file.TagsJson);
                var codec = MediaTypes.CodecFor(file.Path);
                var album = file.Edition?.Album;
                return Results.Ok(new PlayInfo(file.TrackId ?? file.Id, file.Id, file.Track?.Title ?? tags.Title ?? Path.GetFileNameWithoutExtension(file.Path),
                    file.Track?.ArtistCredit ?? tags.Artist ?? tags.AlbumArtist ?? "", file.Track?.ArtistId, album?.Id, album?.Title ?? tags.Album,
                    album is not null ? LibraryView.CoverUrl(album.Id, file.EditionId) : LocalMusic.CoverUrl(file.Id),
                    (file.Duration ?? file.Track?.Duration)?.TotalSeconds, codec, MediaTypes.For(file.Path, codec), signer.Sign(LibraryStreamPath(file.Id)))
                {
                    Gain = new SongGain(file.TrackGain, file.TrackPeak, file.AlbumGain, file.AlbumPeak),
                });
            })
            .WithTags("Library")
            .RequireScope(Scopes.Listen).WithName("PlayFile")
            .WithSummary("How to play one file from your music folder, matched or not, such as your own music: a signed stream URL. "
                         + "Its track ID is the file's own when it isn't matched.")
            .Produces<PlayInfo>().Produces(StatusCodes.Status404NotFound);

        foreach (var version in new[] { 2, 1 })
            api.MapGet(version == 2 ? "/library/files/{id:guid}/spectrum" : "/library/files/{id:guid}/bars", async (Guid id, long? exp, string? sig,
                    bool? warm, int? bands, HttpContext http, MelodexDbContext db, StreamSigner signer, SpectrumMaker maker, SettingsService settings,
                    Microsoft.Extensions.Options.IOptions<MelodexOptions> options, CancellationToken ct) =>
                {
                    if (!signer.Verify(LibraryStreamPath(id), exp ?? 0, sig))
                        return Results.StatusCode(StatusCodes.Status403Forbidden);
                    if (await db.LibraryFiles.FindAsync([id], ct) is not { } row)
                        return Results.NotFound();
                    var root = Path.GetFullPath(options.Value.LibraryPath);
                    var file = Path.GetFullPath(Path.Combine(root, row.Path));
                    if (!file.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(file))
                        return Results.NotFound();
                    return await SpectrumAsync(file, SpectrumFormat.SidecarOf(file), version, bands, warm == true, http, maker, settings, ct);
                })
                .WithTags("Library")
                .AllowAnyone()
                .WithName(version == 2 ? "GetLibraryFileSpectrum" : "GetLibraryFileBars")
                .WithSummary((version == 2 ? SpectrumSummary : BarsSummary) + " A .bars file beside it is used when there is one. Needs the signature from its stream URL.")
                .Produces(StatusCodes.Status200OK, contentType: "application/octet-stream").Produces(StatusCodes.Status202Accepted)
                .Produces(StatusCodes.Status403Forbidden).Produces(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status503ServiceUnavailable)
                .ProducesProblem(StatusCodes.Status400BadRequest);

        api.MapGet("/playback/connection", async (HttpContext http, SettingsService s, CancellationToken ct) =>
                new HomeConnection(HomeNetworks.IsHome(http, (await s.GetPlaybackAsync(ct)).HomeNetworks), HomeNetworks.ClientOf(http)?.ToString()))
            .WithTags("Listen now").RequireScope(Scopes.Listen).WithName("GetConnection")
            .WithSummary("Whether the server sees this device at home, which decides the quality songs are sent in away from home, and the address it sees.");

        api.MapGet("/playback", (SettingsService s, CancellationToken ct) => s.GetPlaybackAsync(ct))
            .WithTags("Listen now").RequireScope(Scopes.Listen).WithName("GetPlayback")
            .WithSummary("How music is played: which songs run into each other without a gap, whether there's a visualiser, and when its bars are made.");

        api.MapGet("/library/files/{id:guid}/stream", async (Guid id, long? exp, string? sig, [FromQuery(Name = "as")] string? asked, string? keep, string? q, string? network, bool? whole, HttpContext http, SettingsService settings, MelodexDbContext db,
                StreamSigner signer, StreamCopies copies, Microsoft.Extensions.Options.IOptions<MelodexOptions> options, CancellationToken ct) =>
            {
                if (!signer.Verify(LibraryStreamPath(id), exp ?? 0, sig))
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
                if (await db.LibraryFiles.FindAsync([id], ct) is not { } row)
                    return Results.NotFound();
                var root = Path.GetFullPath(options.Value.LibraryPath);
                var file = Path.GetFullPath(Path.Combine(root, row.Path));
                if (!file.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(file))
                    return Results.NotFound();
                var kbps = HomeNetworks.KbpsFor(http, await settings.GetPlaybackAsync(ct), q, network);
                return await copies.ServeAsync(file, null, asked, keep, kbps, whole == true, ct);
            })
            .WithTags("Library")
            .AllowAnyone()
            .WithName("StreamLibraryFile").WithSummary("A file from your music folder, with range requests for seeking. Needs the signature from its stream URL. "
                + "With as=webm, Opus in an Ogg file comes in WebM instead, for Safari, which gets its time wrong. "
                + "With as=mp4, the song comes in fragmented MP4, for Media Source Extensions: its own sound if it's AAC or named in keep (such as keep=flac,opus), otherwise AAC. "
                + "Song quality (Settings → Playback): the server chooses the quality from where the request comes from, home or away, and network=cellular "
                + "if the app knows it's on mobile data. q overrides it: q=original for the file as it is, or q=opus256, 192, 160, 128 or 96. "
                + "Made smaller, a song in lossless, or lossy at a good deal more, comes as Opus at that bitrate: in Ogg, in WebM with as=webm, or in the MP4 "
                + "with as=mp4 (AAC there unless keep names opus). It's sent as it's made the first time, without ranges; with whole=true, once it's made, "
                + "with ranges for seeking.")
            .Produces(StatusCodes.Status200OK).Produces(StatusCodes.Status206PartialContent).Produces(StatusCodes.Status403Forbidden).Produces(StatusCodes.Status404NotFound);

        // ---- Events ----

        api.MapGet("/events", async (HttpContext http, EventFeed feed, CancellationToken ct) =>
            {
                http.Response.Headers.ContentType = "text/event-stream";
                http.Response.Headers.CacheControl = "no-cache";
                // Tells nginx and similar proxies not to hold events back.
                http.Response.Headers["X-Accel-Buffering"] = "no";
                using var subscription = feed.Subscribe();
                try
                {
                    await http.Response.WriteAsync(": connected\n\n", ct);
                    await http.Response.Body.FlushAsync(ct);
                    while (!ct.IsCancellationRequested)
                    {
                        using var beat = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        beat.CancelAfter(KeepAlive);
                        try
                        {
                            await subscription.Reader.WaitToReadAsync(beat.Token);
                            while (subscription.Reader.TryRead(out var message))
                                await http.Response.WriteAsync(
                                    (message.Id is null ? "" : $"id: {message.Id}\n") + $"event: {message.Type}\ndata: {message.Data}\n\n", ct);
                        }
                        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                        {
                            // Nothing for a while: a comment keeps proxies from closing the connection.
                            await http.Response.WriteAsync(": keep-alive\n\n", ct);
                        }
                        await http.Response.Body.FlushAsync(ct);
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    // The client went away.
                }
            })
            .WithTags("System")
            .WithName("Events")
            .WithSummary("Server-sent events. Unnamed kinds say what changed (requests, listen, library, tasks), so you reload what you show; "
                         + "named events such as request.completed and listen.ready carry what happened, as webhooks do.")
            .Produces(StatusCodes.Status200OK, contentType: "text/event-stream");

        return api;
    }

    private const string SpectrumSummary = "The song's spectrum, made now if it needs to be: how loud each band of pitch is, 30 times a second, with "
                                           + "the loudness, peak, waveform and beats, in a gzipped file whose format the client guide describes. bands=8, 16 or 32 "
                                           + "gives fewer bands than 64. With warm=true it's made without being sent, ahead of being played (202). 404 while the "
                                           + "visualiser is off; 503 if it can't be made.";

    private const string BarsSummary = "The song's spectrum as version 1 of its format had it, for apps written for it: 64 smoothed levels a frame "
                                       + "and nothing else. New apps use the spectrum. With warm=true it's made without being sent (202). 404 while the "
                                       + "visualiser is off; 503 if it can't be made.";

    /// <summary>The song's spectrum, in the version and with the bands asked for, or with <paramref name="warm"/>, its making started for later.</summary>
    private static async Task<IResult> SpectrumAsync(string file, string? sidecar, int version, int? bands, bool warm, HttpContext http,
        SpectrumMaker maker, SettingsService settings, CancellationToken ct)
    {
        if (bands is { } asked && (version == 1 || !SpectrumFormat.BandChoices.Contains(asked)))
            return Results.Problem($"bands can be {string.Join(", ", SpectrumFormat.BandChoices)}.", statusCode: StatusCodes.Status400BadRequest,
                title: "There's no spectrum with that many bands");
        if ((await settings.GetPlaybackAsync(ct)).Visualiser == VisualiserBars.Off)
            return Results.NotFound();
        if (warm)
        {
            _ = maker.GetAsync(file, sidecar, CancellationToken.None).ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            return Results.Accepted();
        }
        byte[] spectrum;
        try
        {
            spectrum = await maker.GetAsync(file, sidecar, ct);
        }
        catch (SpectrumException e)
        {
            return Results.Problem(e.Message, statusCode: StatusCodes.Status503ServiceUnavailable, title: "The spectrum couldn't be made");
        }
        spectrum = version == 1 ? SpectrumFormat.AsVersion1(spectrum) : SpectrumFormat.WithBands(spectrum, bands ?? SpectrumFormat.Bands);
        http.Response.Headers.ContentEncoding = "gzip";
        http.Response.Headers.CacheControl = "private, max-age=43200";
        return Results.Bytes(spectrum, "application/octet-stream");
    }

    /// <summary>How often an idle event stream sends a comment, so proxies keep it open.</summary>
    public static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(15);

    public static string LibraryStreamPath(Guid fileId) => $"api/v1/library/files/{fileId}/stream";
}
