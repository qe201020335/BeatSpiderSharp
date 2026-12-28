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

    /// <param name="playlist">The playlist to save.</param>
    /// <param name="path">The target file, overwritten if it exists.</param>
    /// <param name="postProcess">Make the playlist info hard to find and strip with a text editor.</param>
    public static void SavePlaylist(Bplist playlist, string path, bool postProcess)
    {
        Log.Debug("Saving playlist {Name} to {Target}", playlist.Title, path);

        if (!postProcess)
        {
            PlaylistSerializer.Serialize(playlist, path);
            return;
        }

        var jobj = JObject.FromObject(playlist, PostProcessSerializer);
        // Put songs before title, author and description, with image at the end,
        // so the info sits between the two long values
        var songsProp = jobj.Property("songs");
        if (songsProp != null)
        {
            songsProp.Remove();
            jobj.AddFirst(songsProp);
        }

        EscapeAllChars(jobj.Property("playlistAuthor"));
        EscapeAllChars(jobj.Property("playlistDescription"));
        EscapeAllChars((jobj["customData"] as JObject)?.Property("GeneratedBy"));

        PostProcessSerializer.Serialize(jobj, path);
    }

    private static void EscapeAllChars(JProperty? property)
    {
        if (property?.Value.Type != JTokenType.String) return;

        var escaped = string.Concat(property.Value.Value<string>()!.Select(c => $"\\u{(int) c:x4}"));
        property.Value = new JRaw($"\"{escaped}\"");
    }

    private static T Deserialize<T>(Stream stream) where T : class =>
        PlaylistSerializer.DeserializeObject<T>(stream) ??
        throw new InvalidDataException("Playlist deserialized to null");
}
