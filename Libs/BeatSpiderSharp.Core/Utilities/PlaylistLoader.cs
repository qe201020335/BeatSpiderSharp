using System.IO.Compression;
using BeatSpiderSharp.Extensions;
using BeatSpiderSharp.Models.Playlist;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Serilog;

namespace BeatSpiderSharp.Core.Utilities;

public static class PlaylistLoader
{
    private static readonly JsonSerializer PlaylistSerializer = JsonSerializer.Create(new JsonSerializerSettings
    {
        NullValueHandling = NullValueHandling.Ignore,
        Formatting = Formatting.Indented
    });

    private static readonly JsonSerializer PostProcessSerializer = JsonSerializer.Create(new JsonSerializerSettings
    {
        NullValueHandling = NullValueHandling.Ignore,
        Formatting = Formatting.None,
        StringEscapeHandling = StringEscapeHandling.EscapeNonAscii
    });

    /// <summary>
    /// Loads a playlist file, the format is picked by its extension.
    /// </summary>
    public static IPlaylist LoadPlaylist(string path)
    {
        using var stream = File.OpenRead(path);
        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".json" or ".bplist" => LoadBplist(stream),
            ".blist" => LoadBlist(stream),
            _ => throw new NotSupportedException($"Unknown playlist format: {path}")
        };
    }

    public static Bplist LoadBplist(Stream stream) => Deserialize<Bplist>(stream);

    public static Blist LoadBlist(Stream stream)
    {
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var entry = archive.GetEntry("playlist.json") ?? throw new InvalidDataException("Blist has no playlist.json");
        using var entryStream = entry.Open();
        return Deserialize<Blist>(entryStream);
    }

    public static void SavePlaylist(Bplist playlist, string path, bool postProcess)
    {
        Log.Debug("Saving playlist {Name} to {Target}", playlist.Title, path);

        if (!postProcess)
        {
            PlaylistSerializer.Serialize(playlist, path);
            return;
        }

        var jobj = JObject.FromObject(playlist, PostProcessSerializer);
        var titleProp = jobj.Property("playlistTitle");
        var songsProp = jobj.Property("songs");
        if (titleProp != null && songsProp != null)
        {
            songsProp.Remove();
            titleProp.AddBeforeSelf(songsProp);
        }

        PostProcessSerializer.Serialize(jobj, path);
    }

    private static T Deserialize<T>(Stream stream) where T : class =>
        PlaylistSerializer.DeserializeObject<T>(stream) ??
        throw new InvalidDataException("Playlist deserialized to null");
}
