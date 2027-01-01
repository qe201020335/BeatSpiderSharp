using System.IO.Compression;
using BeatSpiderSharp.Core;
using BeatSpiderSharp.Core.ProgressReport;
using BeatSpiderSharp.Core.Utilities;
using BeatSpiderSharp.Legacy;
using BeatSpiderSharp.Models.Enums;
using BeatSpiderSharp.Models.Exceptions;
using BeatSpiderSharp.Models.Preset;
using BeatSpiderSharp.Shared;
using Serilog;
using Serilog.Events;
using Serilog.Sinks.SystemConsole.Themes;
using Spectre.Console;

namespace BeatSpiderSharp.CLI;

public class BeatSpiderCLI
{
    private static void SetupLogging(bool verbose)
    {
        // The default theme writes an event in pieces, the ANSI ones at once, which the status bar needs
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Is(verbose ? LogEventLevel.Verbose : LogEventLevel.Debug)
            .WriteTo.Console(theme: AnsiConsoleTheme.Literate)
            .CreateLogger();
    }

    /// <summary>
    /// Prepares the console for the status bar if it can be shown.
    /// </summary>
    /// <returns>Whether to show the status bar</returns>
    private static bool SetupConsole(bool verbose)
    {
        var profile = AnsiConsole.Profile;
        // verbose logs are too many to draw and too slow
        var showStatusBar = !verbose && profile.Out.IsTerminal &&
                            profile.Capabilities is { Ansi: true, Interactive: true };
        if (showStatusBar)
        {
            Console.SetOut(new StatusBarConsoleWriter(AnsiConsole.Console));
        }

        return showStatusBar;
    }

    public async Task<int> RunAsync(BeatSpiderOptions options, CancellationToken cToken)
    {
        var showStatusBar = SetupConsole(options.Verbose);
        SetupLogging(options.Verbose);

        Log.Information("BeatSpiderCLI!");
        Log.Information("Version: {Version}", Constants.Version.ToFullString());

#if DEBUG
        Log.Debug("Options: {@Options}", options);
#endif

        try
        {
            return await RunPresetAsync(options, showStatusBar, cToken);
        }
        catch (BeatSpiderException e)
        {
            if (e.InnerException is null)
            {
                Log.Error("{Message}", e.Message);
            }
            else
            {
                Log.Error("{Message}: {Reason}", e.Message, e.InnerException.Message);
            }

            if (e is InvalidOutputException { Path: not null } invalidOutput)
            {
                Log.Error("Path: {Path}", invalidOutput.Path);
            }

            Log.Debug(e, "Exception details");
            return 1;
        }
    }

    private static async Task<int> RunPresetAsync(BeatSpiderOptions options, bool showStatusBar,
        CancellationToken cToken)
    {
        Preset preset;

        if (options.InputIsLegacy)
        {
            // allow empty author
            var author = options.PresetAuthor ?? Environment.UserName;

            preset = LegacyPresetLoader.LoadAndConvertLegacyPreset(options.InputPreset, author);
            cToken.ThrowIfCancellationRequested();

            if (!string.IsNullOrWhiteSpace(options.SaveConvertedPresetPath))
            {
                Log.Information("Saving converted preset");
                PresetLoader.SavePreset(preset, options.SaveConvertedPresetPath);
            }

            cToken.ThrowIfCancellationRequested();

            if (options.ConvertPresetAndExit)
            {
                if (!string.IsNullOrWhiteSpace(options.SaveConvertedPresetPath))
                {
                    Log.Information("[ConvertPresetAndExit] Preset has been converted, exiting");
                }
                else
                {
                    Log.Warning("[ConvertPresetAndExit] No path given for converted preset to save, still exiting");
                }

                return 0;
            }
        }
        else
        {
            preset = PresetLoader.LoadPreset(options.InputPreset);
            cToken.ThrowIfCancellationRequested();

            if (!string.IsNullOrWhiteSpace(options.SaveConvertedPresetPath))
            {
                Log.Warning("Cannot save converted preset when input is not a legacy preset");
            }

            if (options.ConvertPresetAndExit)
            {
                Log.Warning("[ConvertPresetAndExit] No change has been made to the preset, exiting");
                return 1;
            }
        }

        OverwriteOptions(preset, options);

        BeatSpider.ValidateOutput(preset.Output);

        Log.Information("Loading songs from cached data");
        await using var songCache = OpenSongCache(options);

        if (showStatusBar)
        {
            // When sorting, the limit only applies after going through all songs
            var output = preset.Output;
            var songLimit = output is { SortType: SortType.Latest, LimitSongs: true, MaxSongs: > 0 }
                ? output.MaxSongs
                : null;

            // Spectre clears the whole terminal when it gets narrower than the status bar, so keep it short
            await AnsiConsole.Progress()
                .AutoClear(true)
                .HideCompleted(true)
                .Columns(new SpinnerColumn(), new TaskDescriptionColumn(), new ProgressBarColumn { Width = 20 })
                .StartAsync(context =>
                {
                    var progress = new StatusBarProgressReporter(context, songLimit);
                    return FilterAndOutputAsync(preset, songCache, progress, cToken);
                });
        }
        else
        {
            var progress = new ConsoleProgressReporter(preset.Output.SortType);
            await FilterAndOutputAsync(preset, songCache, progress, cToken);
        }

        Log.Information("Done!");
        return 0;
    }

    private static async Task FilterAndOutputAsync(Preset preset, Stream songCache, IProgressReporter progress,
        CancellationToken cToken)
    {
        var beatSpider = new BeatSpider(preset) { Progress = progress };

        var songs = await beatSpider.FilterSongsAsync(songCache, cToken);
        Log.Information("Filtered songs: {Count}", songs.Length);

        var result = await beatSpider.OutputAsync(songs, cToken);
        if (preset.Output.SongDownload.DownloadSongs)
        {
            // Includes the copied and skipped ones
            var readyCount = songs.Length - result.FailedSongs.Count;
            Log.Information("Downloaded {Ready}/{Total} songs", readyCount, songs.Length);
        }

        if (result.FailedSongs.Count > 0)
        {
            Log.Warning("Failed to download {Count} songs: {Failed}", result.FailedSongs.Count, result.FailedSongs);
        }
    }

    private static Stream OpenSongCache(BeatSpiderOptions options)
    {
        try
        {
            var stream = File.OpenRead(options.SongCachePath);
            return options.GZipCacheData ? new GZipStream(stream, CompressionMode.Decompress) : stream;
        }
        catch (Exception e)
        {
            throw new SongCacheException(e);
        }
    }

    private static void OverwriteOptions(Preset preset, BeatSpiderOptions options)
    {
        preset.Author = options.PresetAuthor ?? preset.Author;

        var output = preset.Output;
        if (options.DisablePlaylistOutput)
        {
            output.Playlist.SavePlaylist = false;
        }
        else if (output.Playlist.SavePlaylist)
        {
            if (!string.IsNullOrWhiteSpace(options.PlaylistDirectory))
            {
                output.Playlist.PlaylistDirectory = options.PlaylistDirectory;
            }

            output.Playlist.SavePlaylist = !string.IsNullOrWhiteSpace(output.Playlist.PlaylistDirectory);
        }

        if (options.DisableSongDownload)
        {
            output.SongDownload.DownloadSongs = false;
        }
        else if (output.SongDownload.DownloadSongs)
        {
            if (!string.IsNullOrWhiteSpace(options.OutputSongPath))
            {
                output.SongDownload.DownloadPath = options.OutputSongPath;
            }

            output.SongDownload.DownloadSongs = !string.IsNullOrWhiteSpace(output.SongDownload.DownloadPath);

            if (options.SkipExistingSongs)
            {
                if (!output.SongDownload.SkipExisting)
                {
                    // we don't want leftover paths to be in effect when skipping was not enabled
                    output.SongDownload.ExistingSongPaths.Clear();
                }

                output.SongDownload.SkipExisting = true;
                output.SongDownload.ExistingSongPaths.Add(output.SongDownload.DownloadPath);
            }

            if (!string.IsNullOrEmpty(options.LocalZipsPath))
            {
                output.SongDownload.LocalZipsPath = options.LocalZipsPath;
            }

            if (options.SaveSongZips.HasValue)
            {
                output.SongDownload.SaveZips = options.SaveSongZips.Value;
            }

            if (options.UseLocalZips.HasValue)
            {
                output.SongDownload.UseLocalZips = options.UseLocalZips.Value;
            }
        }
    }
}
