namespace BeatSpiderSharp.Models.Exceptions;

/// <summary>
/// A failure that the user can act on, with a message meant for them.
/// </summary>
public abstract class BeatSpiderException(string message, Exception? innerException = null)
    : Exception(message, innerException);
