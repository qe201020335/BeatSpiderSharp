namespace BeatSpiderSharp.Models.Exceptions;

/// <param name="source">Path or URL of the playlist</param>
/// <param name="innerException">The cause</param>
public class PlaylistLoadException(string source, Exception? innerException = null)
    : BeatSpiderException($"Failed to load playlist {source}", innerException)
{
    public string PlaylistSource { get; } = source;
}
