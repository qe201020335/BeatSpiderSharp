using Newtonsoft.Json;

namespace BeatSpiderSharp.Models.Playlist;

/// <summary>
/// A recommended difficulty of a playlist song, same shape in <c>.bplist</c> and <c>.blist</c>.
/// </summary>
public record PlaylistDifficulty
{
    [JsonProperty("characteristic")]
    public string? Characteristic { get; init; }

    [JsonProperty("name")]
    public string? Name { get; init; }
}
