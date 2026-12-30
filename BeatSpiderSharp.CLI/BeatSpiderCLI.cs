using System.IO.Compression;
using BeatSpiderSharp.Core;
using BeatSpiderSharp.Core.Utilities;
using BeatSpiderSharp.Legacy;
using BeatSpiderSharp.Models.Exceptions;
using BeatSpiderSharp.Models.Preset;
using BeatSpiderSharp.Shared;
using Serilog;

namespace BeatSpiderSharp.CLI;

public class BeatSpiderCLI
{
    private static void SetupLogging(bool verbose)
    {
        var configuration = new LoggerConfiguration();
        if (verbose)
        {
            configuration.MinimumLevel.Verbose();
        }
#if DEBUG
        else
        {
            configuration.MinimumLevel.Debug();
        }
#endif
        Log.Logger = configuration.WriteTo.Console().CreateLogger();
    }

    public async Task<int> RunAsync(BeatSpiderOptions options, CancellationToken cToken)
    {
        SetupLogging(options.Verbose);

        Log.Information("BeatSpiderCLI!");
        Log.Information("Version: {Version}", Constants.Version.ToFullString());

#if DEBUG
        Log.Debug("Options: {@Options}", options);
#endif

        try
        {
            return await RunPresetAsync(options, cToken);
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

            Log.Debug(e, "Exception details");
            return 1;
        }
    }

    private static async Task<int> RunPresetAsync(BeatSpiderOptions options, CancellationToken cToken)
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
        if (!VerifyOutput(preset.Output))
        {
            Log.Error("Output configuration is invalid");
            return 1;
        }

        Log.Information("Loading songs from cached data");
        await using var songCache = OpenSongCache(options);

        var beatSpider = new BeatSpider(preset) { Verbose = options.Verbose };
        var songs = await beatSpider.FilterSongsAsync(songCache, cToken);
        Log.Information("Filtered songs: {Count}", songs.Length);

        await beatSpider.OutputAsync(songs, cToken);
        return 0;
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

    private static bool VerifyOutput(OutputConfig output)
    {
        if (output.Playlist.SavePlaylist)
        {
            if (string.IsNullOrWhiteSpace(output.Playlist.PlaylistDirectory))
            {
                Log.Warning("Playlist output is enabled but no path is specified");
            }
            else if (!Directory.Exists(output.Playlist.PlaylistDirectory))
            {
                Log.Error("Playlist output path doesn't exist or is not a directory: {Path}",
                    output.Playlist.PlaylistDirectory);
                return false;
            }
        }

        if (output.SongDownload.DownloadSongs)
        {
            if (string.IsNullOrWhiteSpace(output.SongDownload.DownloadPath))
            {
                Log.Warning("Song download is enabled but no path is specified");
            }
            else if (!Directory.Exists(output.SongDownload.DownloadPath))
            {
                Log.Error("Song download path doesn't exist or is not a directory: {Path}",
                    output.SongDownload.DownloadPath);
                return false;
            }
        }

        return true;
    }
}
