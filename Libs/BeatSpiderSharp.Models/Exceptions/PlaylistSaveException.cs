namespace BeatSpiderSharp.Models.Exceptions;

public class PlaylistSaveException(string path, Exception? innerException = null)
    : BeatSpiderException($"Failed to save playlist {path}", innerException)
{
    public string Path { get; } = path;
}
