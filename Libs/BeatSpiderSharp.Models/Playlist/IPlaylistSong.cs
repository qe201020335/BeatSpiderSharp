namespace BeatSpiderSharp.Models.Playlist;

public interface IPlaylistSong
{
    /// <summary>
    /// Prefix of <see cref="LevelId"/> for a custom map, followed by its hash.
    /// </summary>
    const string CUSTOM_LEVEL_PREFIX = "custom_level_";

    string? Key { get; }

    string? Hash { get; }

    string? LevelId { get; }
}
