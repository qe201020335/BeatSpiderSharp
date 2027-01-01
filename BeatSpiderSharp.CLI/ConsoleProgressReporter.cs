using BeatSpiderSharp.Core.ProgressReport;
using BeatSpiderSharp.Models;
using BeatSpiderSharp.Models.Enums;
using Serilog;

namespace BeatSpiderSharp.CLI;

/// <summary>
/// Shows the detailed progress of a run in the console as logs.
/// </summary>
public class ConsoleProgressReporter(SortType sortType) : IProgressReporter
{
    public void SongIncluded(BeatSpiderSong song)
    {
        if (sortType == SortType.Rating)
        {
            Log.Verbose("Song {Bsr} ({Title} - {Mapper}) included at {Rating:P} rating",
                song.Bsr,
                song.BeatSaverSong.Metadata?.SongName,
                song.BeatSaverSong.Uploader?.Name, song.BeatSaverSong.Stats?.Score);
        }
        else
        {
            Log.Verbose("Song {Bsr} ({Title} - {Mapper}) included", song.Bsr,
                song.BeatSaverSong.Metadata?.SongName,
                song.BeatSaverSong.Uploader?.Name);
        }
    }

    public void DownloadStarted(BeatSpiderSong song)
    {
        Log.Verbose("Downloading song {Song} ({Hash})", song, song.Hash);
    }

    public void DownloadFinished(BeatSpiderSong song, DownloadOutcome outcome)
    {
        switch (outcome)
        {
            case DownloadOutcome.Downloaded:
                Log.Verbose("Downloaded song: {Song} ({Hash})", song, song.Hash);
                break;
            case DownloadOutcome.Copied:
                Log.Verbose("Copied local song: {Song} ({Hash})", song, song.Hash);
                break;
            case DownloadOutcome.Skipped:
                Log.Verbose("Skipped existing song: {Song} ({Hash})", song, song.Hash);
                break;
            case DownloadOutcome.Failed:
                // Already logged with the reason
                break;
        }
    }
}
