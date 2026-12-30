namespace BeatSpiderSharp.Models.Exceptions;

public class PresetLoadException(string path, Exception? innerException = null)
    : BeatSpiderException($"Failed to load preset {path}", innerException)
{
    public string Path { get; } = path;
}
