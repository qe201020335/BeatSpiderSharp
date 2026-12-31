using BeatSpiderSharp.Models;

namespace BeatSpiderSharp.Core.ProgressReport;

/// <summary>
/// Tells a front end what <see cref="BeatSpider"/> is doing, so it can show the progress.
/// </summary>
/// <remarks>
/// Methods are called synchronously in the hot path, so they must return quickly. The download ones are called from
/// multiple threads at once.
/// </remarks>
public interface IProgressReporter
{
    void StepStarted(ProcessStep step)
    {
    }

    /// <summary>
    /// A song passed the filters. It can still be dropped by the count limit when sorting.
    /// </summary>
    void SongMatched(BeatSpiderSong song)
    {
    }

    /// <summary>
    /// A song is in the result. Called in output order, when sorting only once all songs are scanned.
    /// </summary>
    void SongIncluded(BeatSpiderSong song)
    {
    }

    void DownloadStarted(BeatSpiderSong song)
    {
    }

    /// <summary>
    /// A song is done, successfully or not. Not called for songs interrupted by a cancellation.
    /// </summary>
    void DownloadFinished(BeatSpiderSong song, DownloadOutcome outcome)
    {
    }
}
