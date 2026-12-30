namespace BeatSpiderSharp.Models.Exceptions;

public class SongCacheException(Exception? innerException = null)
    : BeatSpiderException("Failed to read the song cache", innerException);
