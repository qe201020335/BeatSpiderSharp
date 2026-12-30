namespace BeatSpiderSharp.Models.Exceptions;

public class InvalidOutputException(string message, string? path = null) : BeatSpiderException(message)
{
    public string? Path { get; } = path;
}
