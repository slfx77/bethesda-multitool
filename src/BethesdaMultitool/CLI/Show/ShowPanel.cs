using Spectre.Console;
using Spectre.Console.Rendering;

namespace BethesdaMultitool.CLI.Show;

/// <summary>
///     Writes a record's panel: its lines in Spectre's rounded border under the record's header. A long panel is
///     wrapped once and framed here, because Spectre's panel measures a line again, character by character, for every
///     piece it adds to that line: a panel of 131,072 lines (a Starfield surface tree) took three times the processor
///     time. The output is byte for byte the panel's, borders and colors included.
/// </summary>
internal static class ShowPanel
{
    /// <summary>A panel of fewer lines is drawn by Spectre itself.</summary>
    private const int FramedHereFrom = 256;

    /// <summary>Writes <paramref name="lines" /> (markup, one per item) in a panel headed <paramref name="header" />.</summary>
    /// <param name="console">The console to write to.</param>
    /// <param name="lines">The panel's lines, each balanced markup; an item may hold line breaks of its own.</param>
    /// <param name="header">The header's markup.</param>
    internal static void Write(IAnsiConsole console, IReadOnlyList<string> lines, string header)
    {
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(lines);
        var text = new Markup(string.Join("\n", lines));
        console.Write(lines.Count < FramedHereFrom ? Framed(text, header) : new FramedText(text, header));
    }

    private static Panel Framed(IRenderable content, string header)
    {
        return new Panel(content) { Header = new PanelHeader(header) };
    }

    /// <summary>
    ///     The text wrapped at the panel's inner width, each line between the border the panel draws at that width,
    ///     with one space of padding on either side, between the panel's own top and bottom lines.
    /// </summary>
    private sealed class FramedText(Markup text, string header) : IRenderable
    {
        public Measurement Measure(RenderOptions options, int maxWidth)
        {
            return ((IRenderable)Framed(text, header)).Measure(options, maxWidth);
        }

        public IEnumerable<Segment> Render(RenderOptions options, int maxWidth)
        {
            var width = Math.Min(Measure(options, maxWidth).Max, maxWidth);
            var sample = Framed(new Text("x"), header);
            sample.Width = width;
            var frame = Segment.SplitLines(((IRenderable)sample).Render(options, maxWidth));
            var left = frame[1][0];
            var right = frame[1][frame[1].Count - 1]; // SegmentLine.Length is its width, which ^1 would take
            var inner = width - 4;

            foreach (var segment in frame[0])
            {
                yield return segment;
            }

            yield return Segment.LineBreak;
            var open = false;
            var cells = 0;
            foreach (var segment in ((IRenderable)text).Render(options, inner))
            {
                if (!open)
                {
                    yield return left;
                    yield return Segment.Padding(1);
                    open = true;
                    cells = 0;
                }

                if (!segment.IsLineBreak)
                {
                    yield return segment;
                    cells += segment.CellCount();
                    continue;
                }

                foreach (var end in EndLine(inner - cells, right))
                {
                    yield return end;
                }

                open = false;
            }

            if (open)
            {
                foreach (var end in EndLine(inner - cells, right))
                {
                    yield return end;
                }
            }

            foreach (var segment in frame[^1])
            {
                yield return segment;
            }

            yield return Segment.LineBreak;
        }

        private static IEnumerable<Segment> EndLine(int padding, Segment right)
        {
            if (padding > 0)
            {
                yield return Segment.Padding(padding);
            }

            yield return Segment.Padding(1);
            yield return right;
            yield return Segment.LineBreak;
        }
    }
}
