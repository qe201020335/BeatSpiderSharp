using BeatSpiderSharp.Core.Utilities;
using BeatSpiderSharp.Models;
using BeatSpiderSharp.Models.Exceptions;
using BeatSpiderSharp.Models.Playlist;
using BeatSpiderSharp.Shared;
using Serilog;

namespace BeatSpiderSharp.Core;

public class PlaylistExporter
{
    public bool PostProcess { get; init; }

    public void Export(IEnumerable<BeatSpiderSong> songs, string title, string author, string? description,
        string targetPath)
    {
        try
        {
            Log.Information("Exporting playlist {Name}", title);

            var cover = CoverRenderer.Render(title);
#if DEBUG
            File.WriteAllBytes("cover-generated.jpg", cover);
#endif

            // TODO add preset to playlist customData
            var playlist = new Bplist
            {
                Title = title,
                Author = string.IsNullOrWhiteSpace(author) ? null : author,
                Description = description,
                CustomData = new Dictionary<string, object>
                {
                    ["ReadOnly"] = true,
                    ["GeneratedBy"] = $"BeatSpiderSharp {Constants.PROJECT_URL}"
                },
                // Uppercase key and hash plus the derived level id, as BeatSaberPlaylistsLib wrote them
                Songs = songs.Select(song => new BplistSong
                {
                    Key = song.Bsr.ToUpperInvariant(),
                    SongName = song.BeatSaverSong.Metadata?.SongName,
                    Hash = song.Hash.ToUpperInvariant(),
                    LevelId = IPlaylistSong.CUSTOM_LEVEL_PREFIX + song.Hash.ToUpperInvariant()
                }).ToList(),
                Image = "base64," + Convert.ToBase64String(cover)
            };

            PlaylistLoader.SavePlaylist(playlist, targetPath, PostProcess);
        }
        catch (Exception e)
        {
            throw new PlaylistSaveException(targetPath, e);
        }
    }
}
