namespace BeatSpiderSharp.Models.Playlist;

public interface IPlaylist
{
    string? Title { get; }

    string? Author { get; }

    string? Description { get; }

    IReadOnlyList<IPlaylistSong?> Songs { get; }
}
