using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Unicode;
using Serilog;
using SkiaSharp;
using Topten.RichTextKit;

namespace BeatSpiderSharp.Core;

/// <summary>
/// Renders a playlist cover: the title centered on a background image, on as few lines as stay readable.
/// </summary>
public static class CoverRenderer
{
    private const string BackgroundResource = "BeatSpiderSharp.Core.Assets.cover.png";
    private const string FontResource = "BeatSpiderSharp.Core.Assets.font.ttf";

    // Fractions of the cover the text may cover, the max width is only for staying on one line or readable
    private const float WidthRatio = 0.8f;
    private const float MaxWidthRatio = 0.95f;
    private const float MaxHeightRatio = 0.9f;

    // Font sizes relative to sqrt(width * height)
    private const float MaxFontRatio = 0.25f;
    private const float MinReadableFontRatio = 0.1f;

    // Scripts where a line may break between any two characters
    private static readonly UnicodeRange[] BreakAnywhereRanges =
    [
        UnicodeRanges.CjkUnifiedIdeographs, UnicodeRanges.CjkUnifiedIdeographsExtensionA,
        UnicodeRanges.CjkCompatibilityIdeographs, UnicodeRanges.Hiragana, UnicodeRanges.Katakana,
        UnicodeRanges.KatakanaPhoneticExtensions, UnicodeRanges.HangulSyllables, UnicodeRanges.Bopomofo,
        UnicodeRanges.HalfwidthandFullwidthForms
    ];

    private static readonly Lazy<SKTypeface> EmbeddedTypeface = new(() =>
    {
        using var stream = OpenResource(FontResource);
        return LoadTypeface(stream);
    });

    static CoverRenderer()
    {
        // Characters missing from the chosen font fall back to the embedded CJK font first. Only the ones it lacks too
        // (emoji, Thai...) depend on the system fonts, which a browser does not have at all.
        FontFallback.CharacterMatcher = new EmbeddedFirstCharacterMatcher(FontFallback.CharacterMatcher);
    }

    /// <summary>
    /// Renders <paramref name="title"/> onto <paramref name="background"/> and returns the cover as a JPEG.
    /// </summary>
    /// <param name="title">Text to draw, a blank title draws nothing.</param>
    /// <param name="background">Image to draw on, the built-in cover when null.</param>
    /// <param name="font">Font file to draw with, the built-in font when null.</param>
    public static byte[] Render(string title, Stream? background = null, Stream? font = null)
    {
        using var bitmap = background is null ? DecodeEmbeddedBackground() : Decode(background);
        var typeface = font is null ? EmbeddedTypeface.Value : LoadTypeface(font);
        try
        {
            if (!string.IsNullOrWhiteSpace(title))
            {
                DrawTitle(bitmap, title, typeface);
            }

            using var data = bitmap.Encode(SKEncodedImageFormat.Jpeg, 100);
            return data.ToArray();
        }
        finally
        {
            if (font is not null) typeface.Dispose();
        }
    }

    private static void DrawTitle(SKBitmap bitmap, string title, SKTypeface typeface)
    {
        var maxHeight = bitmap.Height * MaxHeightRatio;
        var scale = MathF.Sqrt(bitmap.Width * bitmap.Height);
        var maxSize = scale * MaxFontRatio;
        var minSize = scale * MinReadableFontRatio;
        // RichTextKit counts \r\n as one character, normalize it so that line positions match our code points.
        // Fonts have no glyph for a tab, and spaces around the title would push it off center.
        title = title.ReplaceLineEndings("\n").Replace('\t', ' ').Trim();
        var codePoints = title.EnumerateRunes().ToArray();

        // Fewer lines read better than bigger text, so use as few lines as the smallest readable size allows
        float size;
        var width = bitmap.Width * WidthRatio;
        var lines = Layout(title, typeface, minSize, width).Lines.Count;
        if (lines > 1 && Fits(minSize, 1, bitmap.Width * MaxWidthRatio))
        {
            width = bitmap.Width * MaxWidthRatio;
            size = minSize;
        }
        else if (Fits(minSize, lines, width))
        {
            size = FindFontSize(minSize, maxSize, s => Fits(s, lines, width));
        }
        else
        {
            // Too long or has a very long word, just make it fit
            width = bitmap.Width * MaxWidthRatio;
            size = FindFontSize(1, minSize, s => Fits(s, int.MaxValue, width));
        }

        if (size < minSize)
        {
            Log.Warning("Playlist title is too long for the cover, font size {Size:F0} might be too small to read",
                size);
        }

        Log.Debug("Cover font size: {Size:F1}", size);
        var block = Layout(title, typeface, size, width);
        using var canvas = new SKCanvas(bitmap);
        block.Paint(canvas, new SKPoint((bitmap.Width - width) / 2, (bitmap.Height - block.MeasuredHeight) / 2));
        return;

        bool Fits(float fontSize, int maxLines, float maxWidth)
        {
            var b = Layout(title, typeface, fontSize, maxWidth);
            return b.Lines.Count <= maxLines && b.MeasuredHeight <= maxHeight && !BreaksInsideWord(b, codePoints);
        }
    }

    // Binary search the largest size that still fits
    private static float FindFontSize(float low, float high, Func<float, bool> fits)
    {
        if (fits(high)) return high;

        while (high - low > 0.5f)
        {
            var mid = (low + high) / 2;
            if (fits(mid)) low = mid;
            else high = mid;
        }

        return low;
    }

    private static TextBlock Layout(string title, SKTypeface typeface, float size, float maxWidth)
    {
        var block = new TextBlock
        {
            MaxWidth = maxWidth,
            Alignment = TextAlignment.Center,
            FontMapper = new SingleFontMapper(typeface)
        };
        block.AddText(title, new Style { FontFamily = typeface.FamilyName, FontSize = size, TextColor = SKColors.White });
        return block;
    }

    // RichTextKit splits a word that is wider than the line instead of overflowing, count that as not fitting.
    private static bool BreaksInsideWord(TextBlock block, Rune[] codePoints)
    {
        // Line positions are code point indices, the last line has no break after it
        for (var i = 0; i < block.Lines.Count - 1; i++)
        {
            var line = block.Lines[i];
            var end = line.Start + line.Length;
            // Combining marks belong to the letter before them
            var last = end - 1;
            while (last > line.Start && IsCombiningMark(codePoints[last])) last--;
            if (IsWordCharacter(codePoints[last]) && IsWordCharacter(codePoints[end])) return true;
        }

        return false;
    }

    private static bool IsCombiningMark(Rune rune) => Rune.GetUnicodeCategory(rune)
        is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;

    private static bool IsWordCharacter(Rune rune) =>
        Rune.IsLetterOrDigit(rune) && !BreakAnywhereRanges.Any(range =>
            rune.Value >= range.FirstCodePoint && rune.Value < range.FirstCodePoint + range.Length);

    private static SKBitmap DecodeEmbeddedBackground()
    {
        using var stream = OpenResource(BackgroundResource);
        return Decode(stream);
    }

    private static SKBitmap Decode(Stream stream)
    {
        using var data = SKData.Create(stream);
        using var codec = SKCodec.Create(data) ?? throw new ArgumentException("Unsupported background image format");
        // Decode to a drawable pixel format, a grayscale or palette image would otherwise reject the canvas
        var info = codec.Info.WithColorType(SKImageInfo.PlatformColorType).WithAlphaType(SKAlphaType.Premul);
        return SKBitmap.Decode(codec, info) ?? throw new ArgumentException("Could not decode background image");
    }

    private static SKTypeface LoadTypeface(Stream stream)
    {
        using var data = SKData.Create(stream);
        return SKTypeface.FromData(data) ?? throw new ArgumentException("Unsupported font file");
    }

    private static Stream OpenResource(string name) =>
        Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
        ?? throw new InvalidOperationException($"Missing embedded resource {name}");

    private sealed class SingleFontMapper(SKTypeface typeface) : FontMapper
    {
        public override SKTypeface TypefaceFromStyle(IStyle style, bool ignoreFontVariants) => typeface;
    }

    private sealed class EmbeddedFirstCharacterMatcher(ICharacterMatcher systemMatcher) : ICharacterMatcher
    {
        public SKTypeface MatchCharacter(string familyName, int weight, int width, SKFontStyleSlant slant,
            string[] bcp47, int character)
        {
            using var embedded = new SKFont(EmbeddedTypeface.Value);
            return embedded.ContainsGlyph(character)
                ? EmbeddedTypeface.Value
                : systemMatcher.MatchCharacter(familyName, weight, width, slant, bcp47, character);
        }
    }
}
