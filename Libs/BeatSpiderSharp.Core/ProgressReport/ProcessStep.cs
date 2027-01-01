namespace BeatSpiderSharp.Core.ProgressReport;

/// <summary>
/// The long-running steps of <see cref="BeatSpider"/>, in the order they run. Steps the preset doesn't need are skipped.
/// </summary>
public enum ProcessStep
{
    LoadingPlaylists,
    FilteringSongs,
    ExportingPlaylist,
    DownloadingSongs
}
