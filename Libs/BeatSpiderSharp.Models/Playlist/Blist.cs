using Newtonsoft.Json;

namespace BeatSpiderSharp.Models.Playlist;

/// <summary>
/// The <c>playlist.json</c> inside a <c>.blist</c> zip, next to the cover image file named by <see cref="Cover"/>.
/// </summary>
/// <remarks>Schema: https://github.com/raftario/blist/blob/master/playlist.schema.json</remarks>
public record Blist : IPlaylist
{
    [JsonProperty("title")]
    public string? Title { get; init; }

    [JsonProperty("author")]
    public string? Author { get; init; }

    [JsonProperty("description")]
    public string? Description { get; init; }

    [JsonProperty("cover")]
    public string? Cover { get; init; }

    [JsonProperty("maps")]
    public List<BlistMap> Maps { get; init; } = [];

    [JsonProperty("customData")]
    public Dictionary<string, object>? CustomData { get; init; }

    IReadOnlyList<IPlaylistSong?> IPlaylist.Songs => Maps;
}

public record BlistMap : IPlaylistSong
{
    [JsonProperty("key")]
    public string? Key { get; init; }

    [JsonProperty("hash")]
    public string? Hash { get; init; }

    [JsonProperty("levelID")]
    public string? LevelId { get; init; }
}
