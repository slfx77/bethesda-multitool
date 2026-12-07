using System.Text;

namespace BethesdaMultitool.Core.Ui;

/// <summary>Indexes the UTF-8 line starts of a cached report without retaining its body.</summary>
internal sealed class ReportPreviewDocument(string path, List<long> lineStarts)
{
    internal int LineCount => lineStarts.Count;

    internal static ReportPreviewDocument Open(string path, CancellationToken token)
    {
        using var stream = OpenRead(path);
        var starts = new List<long>();
        if (stream.Length > 0) starts.Add(0);
        var buffer = new byte[65536];
        long position = 0;
        var afterCr = false;
        int read;
        while ((read = stream.Read(buffer)) != 0)
        {
            token.ThrowIfCancellationRequested();
            for (var i = 0; i < read; i++)
            {
                var current = buffer[i];
                if (current == '\n' && afterCr) starts[^1] = position + i + 1;
                else if (current is (byte)'\r' or (byte)'\n') starts.Add(position + i + 1);
                afterCr = current == '\r';
            }
            position += read;
        }
        return new ReportPreviewDocument(path, starts);
    }

    internal string[] ReadPage(int top, int count)
    {
        if (count <= 0 || top < 0 || top >= LineCount) return [];
        using var stream = OpenRead(path);
        stream.Position = lineStarts[top];
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var lines = new string[Math.Min(count, LineCount - top)];
        for (var i = 0; i < lines.Length; i++) lines[i] = reader.ReadLine() ?? "";
        return lines;
    }

    internal ReportSearchIndex Search(string query, CancellationToken token)
    {
        var matches = new ReportSearchIndex(query);
        if (query.Length == 0) return matches;
        using var stream = OpenRead(path);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        for (var lineNumber = 0; reader.ReadLine() is { } line; lineNumber++)
        {
            token.ThrowIfCancellationRequested();
            var count = 0;
            for (var from = 0; from <= line.Length - query.Length;)
            {
                var column = line.IndexOf(query, from, StringComparison.OrdinalIgnoreCase);
                if (column < 0) break;
                count++;
                if ((count & 4095) == 0) token.ThrowIfCancellationRequested();
                from = column + 1;
            }
            if (count > 0) matches.AddLine(lineNumber, count);
        }
        return matches;
    }

    private static FileStream OpenRead(string file) =>
        new(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
}

/// <summary>Stores the cumulative count at each matching line. The displayed page supplies the text
/// when the viewer needs the column of a particular match.</summary>
internal sealed class ReportSearchIndex(string query)
{
    private readonly List<int> _lines = [];
    private readonly List<long> _totals = [];
    internal string Query { get; } = query;
    internal long Count => _totals.Count == 0 ? 0 : _totals[^1];
    internal int MatchingLines => _lines.Count;

    internal void AddLine(int line, int count)
    {
        _lines.Add(line);
        _totals.Add(Count + count);
    }

    internal (int Line, int Ordinal, int LineMatches) Locate(long index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
        var slot = _totals.BinarySearch(index + 1);
        if (slot < 0) slot = ~slot;
        var previous = slot == 0 ? 0 : _totals[slot - 1];
        return (_lines[slot], (int)(index - previous), (int)(_totals[slot] - previous));
    }

    internal int FindColumn(string line, int ordinal, int lineMatches)
    {
        // Start at the nearer end. Advancing one character past the previous start (or removing one
        // character from its end) preserves overlapping matches in both directions.
        if (ordinal < lineMatches / 2)
        {
            var start = 0;
            for (var step = 0; step <= ordinal; step++)
            {
                var column = line.IndexOf(Query, start, StringComparison.OrdinalIgnoreCase);
                if (column < 0 || step == ordinal) return column;
                start = column + 1;
            }
        }
        else
        {
            var end = line.Length;
            for (var step = lineMatches - 1; step >= ordinal; step--)
            {
                var column = line.AsSpan(0, end).LastIndexOf(Query.AsSpan(), StringComparison.OrdinalIgnoreCase);
                if (column < 0 || step == ordinal) return column;
                end = column + Query.Length - 1;
            }
        }
        return -1;
    }
}
