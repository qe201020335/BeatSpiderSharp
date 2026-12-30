namespace BeatSpiderSharp.Models.Exceptions;

public class PresetSaveException(string path, Exception? innerException = null)
    : BeatSpiderException($"Failed to save preset {path}", innerException)
{
    public string Path { get; } = path;
}
