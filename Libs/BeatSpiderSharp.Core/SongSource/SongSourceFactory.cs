using BeatSpiderSharp.Core.Utilities;
using BeatSpiderSharp.Extensions;
using BeatSpiderSharp.Models;
using BeatSpiderSharp.Models.Exceptions;
using BeatSpiderSharp.Models.Playlist;
using BeatSpiderSharp.Shared;
using Serilog;

namespace BeatSpiderSharp.Core.SongSource;

public class SongSourceFactory : IDisposable
{
    private HttpClient? _httpClient;

    private HttpClient HttpClient => _httpClient ??= HttpClientCreator.Create(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    });

    public void Dispose()
    {
        _httpClient?.Dispose();
        GC.SuppressFinalize(this);
    }

    public static IAsyncEnumerable<BeatSpiderSong> CreateFromManualSongInput(IList<string> input,
        IAsyncEnumerable<BeatSpiderSong> allSongs)
    {
        var bsrSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in input)
        {
            if (!entry.IsHex())
            {
                Log.Warning("Invalid entry: {Entry}", entry);
            }
            else if (entry.Length == 40)
            {
                hashSet.Add(entry);
            }
            else
            {
                bsrSet.Add(entry);
            }
        }

        return allSongs.Where(song => bsrSet.Contains(song.Bsr) || hashSet.Contains(song.Hash));
    }

    public async Task<IAsyncEnumerable<BeatSpiderSong>> CreateFromPlaylists(IList<string> playlistPaths,
        IAsyncEnumerable<BeatSpiderSong> allSongs, CancellationToken cToken)
    {
        if (playlistPaths.Count == 0)
        {
            Log.Warning("No playlist paths given");
            return AsyncEnumerable.Empty<BeatSpiderSong>();
        }

        var bsrSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var songCount = 0;
        foreach (var path in playlistPaths)
        {
            Log.Debug("Loading playlist: {PlaylistPath}", path);

            IPlaylist playlist;
            try
            {
                if (Uri.TryCreate(path, UriKind.Absolute, out var uri) &&
                    (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                {
                    Log.Debug("Downloading playlist: {Uri}", uri);
                    var data = await HttpClient.GetByteArrayAsync(uri, cToken);
                    await using var stream = new MemoryStream(data);
                    playlist = PlaylistLoader.LoadBplist(stream);
                }
                else
                {
                    playlist = PlaylistLoader.LoadPlaylist(path);
                }
            }
            catch (OperationCanceledException) when (cToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception e)
            {
                throw new PlaylistLoadException(path, e);
            }

            foreach (var song in playlist.Songs)
            {
                if (song == null)
                {
                    Log.Warning("Skipping null song in playlist: {Name}", path);
                    continue;
                }

                var hash = song.Hash;
                const string prefix = IPlaylistSong.CUSTOM_LEVEL_PREFIX;
                if (string.IsNullOrWhiteSpace(hash) &&
                    song.LevelId?.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) == true)
                {
                    hash = song.LevelId[prefix.Length..];
                }

                var hasKey = !string.IsNullOrWhiteSpace(song.Key);
                var hasHash = !string.IsNullOrWhiteSpace(hash);
                if (hasKey)
                {
                    bsrSet.Add(song.Key!);
                }

                if (hasHash)
                {
                    hashSet.Add(hash!);
                }

                if (hasKey || hasHash)
                {
                    songCount++;
                }
                else
                {
                    Log.Warning("Playlist song with neither key nor hash encountered");
                }
            }
        }

        Log.Information("Loaded {SongCount} songs from {PlaylistCount} playlists", songCount, playlistPaths.Count);
        return allSongs.Where(song => bsrSet.Contains(song.Bsr) || hashSet.Contains(song.Hash));
    }
}
