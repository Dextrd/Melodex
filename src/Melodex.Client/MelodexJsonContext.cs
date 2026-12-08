using System.Text.Json.Serialization;

namespace Melodex.Client;

/// <summary>
/// Readers and writers made at build time for the biggest answers, which the web app, running .NET interpreted, reads
/// a third quicker than by reflection. <see cref="MelodexJson.Options"/>'s own settings (names, enums) still apply;
/// every other type is read by reflection as before.
/// </summary>
[JsonSerializable(typeof(PlaylistDetail))]
internal sealed partial class MelodexJsonContext : JsonSerializerContext;
