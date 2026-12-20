using System.Reflection;
using BeatSpiderSharp.Extensions;
using BeatSpiderSharp.Models;
using BeatSpiderSharp.Models.Playlist;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Serilog;
using SixLabors.Fonts;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Drawing.Processing;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Processing;

namespace BeatSpiderSharp.Core;

public class PlaylistExporter
{
    public bool PostProcess { get; init; }

    public async Task ExportAsync(IEnumerable<BeatSpiderSong> songs, string title, string author, string? description,
        string targetPath, CancellationToken cToken)
    {
        Log.Information("Exporting playlist {Name}", title);

        await using var coverStream = await GetCoverAsync(title, cToken);
        using var cover = new MemoryStream();
        await coverStream.CopyToAsync(cover, cToken);

        // TODO add preset to playlist customData
        var playlist = new Bplist
        {
            Title = title,
            Author = string.IsNullOrWhiteSpace(author) ? null : author,
            Description = description,
            CustomData = new Dictionary<string, object> { ["ReadOnly"] = true },
            // Uppercase key and hash plus the derived level id, as BeatSaberPlaylistsLib wrote them
            Songs = songs.Select(song => new BplistSong
            {
                Key = song.Bsr.ToUpperInvariant(),
                SongName = song.BeatSaverSong.Metadata?.SongName,
                Hash = song.Hash.ToUpperInvariant(),
                LevelId = IPlaylistSong.CUSTOM_LEVEL_PREFIX + song.Hash.ToUpperInvariant()
            }).ToList(),
            Image = "base64," + Convert.ToBase64String(cover.ToArray())
        };

        Log.Debug("Saving playlist {Name} to {Target}", title, targetPath);

        var serializer = JsonSerializer.Create(new JsonSerializerSettings
        {
            NullValueHandling = NullValueHandling.Ignore,
            Formatting = PostProcess ? Formatting.None : Formatting.Indented,
            StringEscapeHandling = PostProcess ? StringEscapeHandling.EscapeNonAscii : StringEscapeHandling.Default
        });

        object obj = playlist;
        if (PostProcess)
        {
            var jobj = JObject.FromObject(playlist, serializer);
            var descProp = jobj.Property("playlistTitle");
            if (descProp != null)
            {
                var jsongs = jobj.Property("songs");
                if (jsongs != null)
                {
                    jsongs.Remove();
                    descProp.AddBeforeSelf(jsongs);
                }
            }
            obj = jobj;
        }

        serializer.Serialize(obj, targetPath);
    }

    private static async Task<Stream> GetCoverAsync(string name, CancellationToken cToken)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var coverStream = assembly.GetManifestResourceStream("BeatSpiderSharp.Core.Assets.cover.png");
        await using var fontStream = assembly.GetManifestResourceStream("BeatSpiderSharp.Core.Assets.font.ttf");
        if (coverStream == null || fontStream == null)
        {
            if (coverStream != null) await coverStream.DisposeAsync();
            throw new InvalidOperationException("Could not find cover.png or font.ttf in resources");
        }

        // Unlikely to happen, but just in case
        if (string.IsNullOrWhiteSpace(name)) return coverStream;

        // Load image
        using var image = await Image.LoadAsync(coverStream, cToken);
        await coverStream.DisposeAsync();
        
        // Load font
        FontCollection collection = new();
        var family = collection.Add(fontStream);
        Log.Debug("Using font {Name} ", family.Name);
        var font = family.CreateFont(72, FontStyle.Regular);
        
        RichTextOptions options = new(font)
        {
            Origin = new PointF(image.Width / 2f, image.Height / 2f),
            WordBreaking = WordBreaking.Standard,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        // Scale font to fit image
        Log.Debug("Scaling font to fit image");
        ScaleFont(name, image, options);
        cToken.ThrowIfCancellationRequested();
        Log.Debug("Scaled font size: {Size}", options.Font.Size);

        // Draw text
        image.Mutate(ctx =>
        {
            ctx.DrawText(options, name, Color.White);
        });
        
        // Save image
        var encoder = new JpegEncoder { Quality = 100 };
#if DEBUG
        await image.SaveAsJpegAsync("cover-generated.jpg", encoder, cToken);
#endif
        var buffer = new MemoryStream();
        await image.SaveAsJpegAsync(buffer, encoder, cToken);
        buffer.Position = 0;
        return buffer;
    }

    // might be a bit overkill to find multiple sizes, but it works great
    private static void ScaleFont(string text, Image image, RichTextOptions options)
    {
        var minSize = (float) Math.Sqrt(image.Width * image.Height) * 0.1f; // smallest font size before it is too small to read
        var maxSize = (float) Math.Sqrt(image.Width * image.Height) * 0.25f; // too large it looks bad
        Log.Debug("Min size: {Min}, Max size: {Max}", minSize, maxSize);
        float newSize;
        
        // find the smallest relative size that fits the text in one line without word wrapping
        for (var rel = 0.8f; rel <= 0.95; rel += 0.01f)
        {
            newSize = GetFontSize(rel, image, text, options, false);
            if (newSize >= minSize)
            {
                // text size is ok for one line
                Log.Debug("rel: {Size}", rel);
                newSize = Math.Min(newSize, maxSize);
                options.Font = new Font(options.Font, newSize);
                return;
            }
        }
        
        // one line doesn't fit, find a relative size that fits with word wrapping
        for (var rel = 0.85f; rel <= 0.97; rel += 0.01f)
        {
            newSize = GetFontSize(rel, image, text, options, true);
            if (newSize >= minSize)
            {
                // text size is ok with word wrapping
                Log.Debug("rel: {Size}", rel);
                newSize = Math.Min(newSize, maxSize);
                options.Font = new Font(options.Font, newSize);
                return;
            }
        }
        
        // text is still too large
        // nothing more to do, just need to make it fit
        newSize = GetFontSize(0.98f, image, text, options, true);
        options.Font = new Font(options.Font, newSize);
        Log.Warning("Text is too long, might be too small to read");
    }

    private static float GetFontSize(float relativeSize, Image image, string text, RichTextOptions options, bool wrap)
    {
        options.WrappingLength = wrap ? image.Width * relativeSize : -1;
        var rect = TextMeasurer.MeasureSize(text, options);
        var scalingFactor = Math.Min(image.Width * relativeSize / rect.Width, image.Height * relativeSize / rect.Height);
        return scalingFactor * options.Font.Size;
    }
}
