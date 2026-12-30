using BeatSpiderSharp.Models.Exceptions;

namespace BeatSpiderSharp.Legacy;

public class LegacyConversionException(string message, string? targetName = null, Exception? innerException = null)
    : BeatSpiderException(message, innerException)
{
    public string? TargetName { get; } = targetName;

    public string BaseMessage => base.Message;

    public override string Message =>
        string.IsNullOrWhiteSpace(TargetName) ? base.Message : $"{base.Message} (Target: {TargetName})";
}
