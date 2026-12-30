namespace BeatSpiderSharp.Models.Exceptions;

public class InvalidFilterException(string filterName, string message, Exception? innerException = null)
    : BeatSpiderException(message, innerException)
{
    public string FilterName { get; } = filterName;
}
