using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Melodex.Client;

namespace Melodex.Core.Tests;

/// <summary>The API's JSON, read and written the same whether by the readers made at build time or by reflection.</summary>
public sealed class JsonTests
{
    private static readonly JsonSerializerOptions Reflection =
        new(MelodexJson.Options) { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };

    [Fact]
    public void A_playlist_reads_and_writes_as_it_does_by_reflection()
    {
        var playlist = new PlaylistDetail(
            new PlaylistSummary(Guid.NewGuid(), "Moods/Calm", null, 2, 400.5, ["api/v1/albums/x/cover"], new DateTime(2026, 12, 8), PlaylistSyncState.Waiting, Pinned: true),
            [
                new PlaylistSong(Guid.NewGuid(), Guid.NewGuid(), null, "Song", "Artist", Guid.NewGuid(), Guid.NewGuid(), "Album", "cover", 200.25, PlaylistSongState.Library),
                new PlaylistSong(Guid.NewGuid(), null, null, "Other", "Someone", null, null, null, null, null, PlaylistSongState.ServerOnly, "Music/a.flac"),
            ]);

        var json = JsonSerializer.Serialize(playlist, MelodexJson.Options);
        Assert.Equal(JsonSerializer.Serialize(playlist, Reflection), json);
        Assert.Contains("\"state\":\"serverOnly\"", json);
        Assert.Contains("\"entryId\"", json);
        Assert.DoesNotContain("\"fileId\"", json);

        var read = JsonSerializer.Deserialize<PlaylistDetail>(json, MelodexJson.Options)!;
        Assert.Equal(playlist.Playlist with { Covers = read.Playlist.Covers }, read.Playlist);
        Assert.Equal(playlist.Playlist.Covers, read.Playlist.Covers);
        Assert.Equal(playlist.Songs, read.Songs);
    }
}
