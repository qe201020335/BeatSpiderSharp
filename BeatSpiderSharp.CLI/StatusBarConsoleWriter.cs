using System.Text;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace BeatSpiderSharp.CLI;

/// <summary>
/// Lets everything written to <see cref="Console"/> appear above the status bar. Spectre only moves the bar out of the
/// way, the text is passed on as is, so the terminal does the line wrapping.
/// </summary>
/// <remarks>
/// <para>
/// Spectre only keeps the bar below text that is written through it. The Serilog console sink writes to
/// <see cref="Console"/> directly, so without this the logs and the bar would overwrite each other.
/// </para>
/// <para>
/// The existing Serilog sinks for Spectre (Serilog.Sinks.Spectre, Serilog.Sinks.SpectreConsole) are not an option. They
/// wrap every value of a log line on its own, as if it started at the left edge, and the terminal then wraps the whole
/// line again. Long lines end up broken in random places.
/// </para>
/// <para>
/// Only write whole lines, the bar is drawn right after the text.
/// </para>
/// </remarks>
public class StatusBarConsoleWriter(IAnsiConsole console) : TextWriter
{
    public override Encoding Encoding => console.Profile.Encoding;

    public override void Write(char value)
    {
        Write(value.ToString());
    }

    public override void Write(char[] buffer, int index, int count)
    {
        Write(new string(buffer, index, count));
    }

    public override void Write(string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            console.Write(new RawText(value));
        }
    }

    public override void WriteLine(string? value)
    {
        Write(value + NewLine);
    }

    // Don't replace with ControlCode, Spectre does not erase the bar before writing one and parts of it would stay
    private class RawText(string text) : IRenderable
    {
        public Measurement Measure(RenderOptions options, int maxWidth) => new(0, maxWidth);

        public IEnumerable<Segment> Render(RenderOptions options, int maxWidth) => [Segment.Control(text)];
    }
}
