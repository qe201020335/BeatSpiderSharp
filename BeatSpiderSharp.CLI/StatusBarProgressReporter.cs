using BeatSpiderSharp.Core;
using BeatSpiderSharp.Core.ProgressReport;
using BeatSpiderSharp.Models;
using Spectre.Console;

namespace BeatSpiderSharp.CLI;

/// <summary>
/// Shows the current step and its progress in a status bar below the logs.
/// </summary>
/// <param name="context">The live display to show the status bar in</param>
/// <param name="songLimit">Number of included songs the filtering stops at, null if it goes through all songs</param>
public class StatusBarProgressReporter(ProgressContext context, int? songLimit) : IProgressReporter
{
    private readonly Lock _downloadLock = new();

    private ProgressTask? _task;
    private int _matched;
    private int _included;
    private int _finished;
    private int _skipped;
    private int _failed;

    public void StepStarted(ProcessStep step)
    {
        switch (step)
        {
            case ProcessStep.LoadingPlaylists:
                ShowTask("Loading playlists").IsIndeterminate();
                break;
            case ProcessStep.FilteringSongs:
                ShowTask("Filtering songs", songLimit ?? 1).IsIndeterminate(songLimit is null);
                break;
            case ProcessStep.ExportingPlaylist:
                ShowTask("Exporting playlist").IsIndeterminate();
                break;
            case ProcessStep.DownloadingSongs:
                ShowTask("Downloading songs", _included);
                UpdateDownload();
                break;
        }
    }

    public void SongMatched(BeatSpiderSong song)
    {
        _matched++;
        if (songLimit is null)
        {
            _task!.Description = $"Filtering songs, {_matched} matched";
        }
    }

    public void SongIncluded(BeatSpiderSong song)
    {
        _included++;
        if (songLimit.HasValue)
        {
            _task!.Value = _included;
            _task.Description = $"Filtering songs, {_included}/{songLimit} included";
        }
    }

    public void DownloadFinished(BeatSpiderSong song, DownloadOutcome outcome)
    {
        lock (_downloadLock)
        {
            _finished++;
            if (outcome == DownloadOutcome.Skipped) _skipped++;
            if (outcome == DownloadOutcome.Failed) _failed++;
            UpdateDownload();
        }
    }

    private ProgressTask ShowTask(string description, double maxValue = 1)
    {
        // Finished tasks are hidden, so only the current step is visible
        _task?.StopTask();
        _task = context.AddTask(description, maxValue: maxValue);
        return _task;
    }

    private void UpdateDownload()
    {
        var description = $"Downloading songs, {_finished}/{_included}";
        if (_skipped > 0) description += $", {_skipped} skipped";
        if (_failed > 0) description += $", {_failed} failed";

        _task!.Value = _finished;
        _task.Description = description;
    }
}
