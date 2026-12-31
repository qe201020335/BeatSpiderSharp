namespace BeatSpiderSharp.Core.ProgressReport;

/// <summary>
/// How a song got into the download folder, or why it didn't.
/// </summary>
public enum DownloadOutcome
{
    /// <summary>Extracted from its zip, just downloaded or from the local zip directory</summary>
    Downloaded,

    /// <summary>Copied from a local song folder</summary>
    Copied,

    /// <summary>Not needed, the song already exists</summary>
    Skipped,

    Failed
}
