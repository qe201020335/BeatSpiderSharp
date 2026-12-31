using BeatSpiderSharp.Core.Filters;
using BeatSpiderSharp.Core.ProgressReport;
using BeatSpiderSharp.Core.SongSource;
using BeatSpiderSharp.Core.Utilities;
using BeatSpiderSharp.Extensions;
using BeatSpiderSharp.Models;
using BeatSpiderSharp.Models.BeatSaver;
using BeatSpiderSharp.Models.Enums;
using BeatSpiderSharp.Models.Exceptions;
using BeatSpiderSharp.Models.Preset;
using Newtonsoft.Json;
using Serilog;

namespace BeatSpiderSharp.Core;

public class BeatSpider(Preset preset)
{
    /// <summary>
    /// Whether to provide extra, verbose information about the run.
    /// </summary>
    public bool Verbose { get; init; }

    /// <summary>
    /// Receives the progress of the run.
    /// </summary>
    public IProgressReporter? Progress { get; init; }

    /// <summary>
    /// Checks that the enabled outputs can be used. Call it once the preset is final, before filtering.
    /// </summary>
    /// <exception cref="InvalidOutputException">An enabled output is not usable</exception>
    public void ValidateOutput()
    {
        var playlist = preset.Output.Playlist;
        if (playlist.SavePlaylist && !Directory.Exists(playlist.PlaylistDirectory))
        {
            throw new InvalidOutputException("Playlist directory does not exist", playlist.PlaylistDirectory);
        }

        var download = preset.Output.SongDownload;
        if (download.DownloadSongs && !Directory.Exists(download.DownloadPath))
        {
            throw new InvalidOutputException("Song download directory does not exist", download.DownloadPath);
        }

        if (download.DownloadSongs && string.IsNullOrWhiteSpace(download.FolderNameTemplate))
        {
            throw new InvalidOutputException("Song folder name template is empty");
        }
    }

    /// <summary>
    /// Finds the songs in the cache matching the preset, in output order with the sort and count limit applied.
    /// </summary>
    /// <param name="songCache">Song cache JSON, already decompressed. It is left open.</param>
    public async Task<BeatSpiderSong[]> FilterSongsAsync(Stream songCache, CancellationToken cToken)
    {
        using var streamReader = new StreamReader(songCache, leaveOpen: true);
        await using var jsonReader = new JsonTextReader(streamReader);

        try
        {
            Log.Information("Loading song inputs");
            var allSongs = ReadSongs(jsonReader, cToken);
            var inputSongs = await SelectInputAsync(allSongs, cToken);

            Log.Information("Starting filtering for preset: {Preset}", preset.Name);
            Progress?.StepStarted(ProcessStep.FilteringSongs);
            var matchedSongs = ApplyFilters(inputSongs)
                .Tap(song => Progress?.SongMatched(song));
            var result = await SortAndLimitAsync(matchedSongs, cToken);

            if (Verbose)
            {
                LogIncludedSongs(result);
            }

            return result;
        }
        catch (Exception e) when (e is JsonException or IOException or InvalidDataException)
        {
            throw new SongCacheException(e);
        }
    }

    /// <summary>
    /// Saves the playlist and downloads the songs, whichever the preset enables.
    /// </summary>
    public async Task<OutputResult> OutputAsync(BeatSpiderSong[] songs, CancellationToken cToken)
    {
        ValidateOutput();

        var output = preset.Output;
        string? playlistPath = null;
        IReadOnlyCollection<BeatSpiderSong> failedSongs = [];

        if (output.Playlist.SavePlaylist)
        {
            Progress?.StepStarted(ProcessStep.ExportingPlaylist);
            var template = output.Playlist.FileNameTemplate;
            var playlistFileName = string.IsNullOrWhiteSpace(template)
                ? $"{preset.Name} ({DateTime.Today:yyyy-MM-dd}).bplist"
                : template.Replace(Templates.DATE, DateTime.Today.ToString("yyyy-MM-dd")) + ".bplist";
            playlistFileName = FileUtils.SanitizeFileName(playlistFileName, '_');
            playlistPath = Path.Combine(output.Playlist.PlaylistDirectory, playlistFileName);
            var exporter = new PlaylistExporter { PostProcess = output.Playlist.PostProcessPlaylist };
            exporter.Export(songs, preset.Name, preset.Author, preset.Description, playlistPath);
        }

        if (output.SongDownload.DownloadSongs)
        {
            Progress?.StepStarted(ProcessStep.DownloadingSongs);
            using var songDownloader = new SongDownloader(output.SongDownload, Progress);
            failedSongs = await songDownloader.DownloadSongs(songs, cToken);
        }

        return new OutputResult(playlistPath, failedSongs);
    }

    private static IAsyncEnumerable<BeatSpiderSong> ReadSongs(JsonTextReader jsonReader, CancellationToken cToken)
    {
        var serializer = JsonSerializer.Create(new JsonSerializerSettings
        {
#if DEBUG
            MissingMemberHandling = MissingMemberHandling.Error
#endif
        });

        return serializer
            .DeserializeArrayAsync<Song>(jsonReader, ["docs"], cToken)
            .Where(BeatSpiderSong.ValidateBeatSaverSong)
            .Select(song => BeatSpiderSong.FromBeatSaverSong(song!));
    }

    private async Task<IAsyncEnumerable<BeatSpiderSong>> SelectInputAsync(IAsyncEnumerable<BeatSpiderSong> songs,
        CancellationToken cToken)
    {
        var input = preset.Input;
        if (input.Source == SongInputSource.Playlists)
        {
            Progress?.StepStarted(ProcessStep.LoadingPlaylists);
        }

        using var songSourceFactory = new SongSourceFactory();
        return input.Source switch
        {
            SongInputSource.Playlists => await songSourceFactory.CreateFromPlaylists(input.Playlists, songs, cToken),
            SongInputSource.ManualInput => SongSourceFactory.CreateFromManualSongInput(input.ManualInput, songs),
            _ => songs
        };
    }

    private IAsyncEnumerable<BeatSpiderSong> ApplyFilters(IAsyncEnumerable<BeatSpiderSong> songs)
    {
        var detailFilterOptions = preset.FilterOptions;
        if (detailFilterOptions.Count == 0)
        {
            Log.Warning("No filters specified");
            return songs;
        }

        var detailFilters = detailFilterOptions
            .Select(options => new RootFilter(options))
            .ToList();

        return songs.Where(song => detailFilters.Any(filter => filter.FilterSong(song)));
    }

    private async Task<BeatSpiderSong[]> SortAndLimitAsync(IAsyncEnumerable<BeatSpiderSong> songs,
        CancellationToken cToken)
    {
        var output = preset.Output;

        var sortByRating = output.SortType == SortType.Rating;
        var limit = output is { LimitSongs: true, MaxSongs: > 0 } ? output.MaxSongs.Value : (int?)null;

        if (sortByRating && limit.HasValue)
        {
            Log.Information("Selecting top {Count} songs by rating", limit.Value);
            return await songs.TakeTopByAsync(limit.Value, song => song.BeatSaverSong.Stats?.Score, ct: cToken);
        }

        if (sortByRating)
        {
            Log.Information("Sorting songs by rating");
            songs = songs.OrderByDescending(song => song.BeatSaverSong.Stats?.Score);
        }

        if (limit.HasValue)
        {
            Log.Information("Applying count limit: {Count}", limit.Value);
            songs = songs.Take(limit.Value);
        }

        return await songs.ToArrayAsync(cToken);
    }

    private void LogIncludedSongs(BeatSpiderSong[] songs)
    {
        var sortByRating = preset.Output.SortType == SortType.Rating;
        foreach (var song in songs)
        {
            if (sortByRating)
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
    }
}
