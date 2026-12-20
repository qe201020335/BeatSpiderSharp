using Newtonsoft.Json;

namespace BeatSpiderSharp.Models.Playlist;

/// <summary>
/// A <c>.bplist</c> playlist, the plain JSON format most Beat Saber tools read.
/// </summary>
public record Bplist : IPlaylist
{
    [JsonProperty("playlistTitle")]
    public string? Title { get; init; }

    // BeatSaberPlaylistsLib always wrote this one, even when null
    [JsonProperty("playlistAuthor", NullValueHandling = NullValueHandling.Include)]
    public string? Author { get; init; }

    [JsonProperty("playlistDescription")]
    public string? Description { get; init; }

    [JsonProperty("customData")]
    public Dictionary<string, object>? CustomData { get; init; }

    [JsonProperty("songs")]
    public List<BplistSong> Songs { get; init; } = [];

    /// <summary>
    /// Cover image as <c>base64,</c> followed by the base64 encoded image.
    /// </summary>
    [JsonProperty("image")]
    public string? Image { get; init; }

    IReadOnlyList<IPlaylistSong?> IPlaylist.Songs => Songs;
}

public record BplistSong : IPlaylistSong
{
    [JsonProperty("key")]
    public string? Key { get; init; }

    [JsonProperty("songName")]
    public string? SongName { get; init; }

    [JsonProperty("hash")]
    public string? Hash { get; init; }

    [JsonProperty("levelid")]
    public string? LevelId { get; init; }

    [JsonProperty("difficulties")]
    public List<PlaylistDifficulty>? Difficulties { get; init; }
}
