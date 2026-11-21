using System.Globalization;
using BethesdaMultitool.Core.Ui;

namespace BethesdaMultitool.Core.EsmView;

/// <summary>
///     The one sub-item of a script record's text rows in the record panel (EsmItemPropertyBuilder's AddScriptText
///     and AddCompiledData): the source or decompiled text, or the compiled bytes as hex, marked as code at its source
///     (QUEST-DIALOGUE-UI R2-1), so a one-line script is drawn as code too, not only one with a line break.
/// </summary>
internal static class ScriptTextEntries
{
    /// <summary>The hex view's bytes per line.</summary>
    internal const int HexBytesPerLine = 16;

    /// <summary>
    ///     A script's text as a code item: the record's own text (a SCPT's source, or its decompiled text where no
    ///     source is stored) is shown whole (<see cref="CodeBlockKind.RecordSource" />); a script read from another
    ///     record keeps the inline cap.
    /// </summary>
    internal static EsmPropertyEntry TextItem(string text, bool isRecordSource)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new EsmPropertyEntry
        {
            Name = "",
            Value = text,
            IsCode = true,
            CodeKind = isRecordSource ? CodeBlockKind.RecordSource : CodeBlockKind.Inline
        };
    }

    /// <summary>
    ///     The compiled bytes as a code item: hex, <see cref="HexBytesPerLine" /> a line, capped as an inline block (20
    ///     lines, then it scrolls): the bytes are not the script a person reads.
    /// </summary>
    internal static EsmPropertyEntry CompiledItem(byte[] compiledBytes)
    {
        ArgumentNullException.ThrowIfNull(compiledBytes);
        return new EsmPropertyEntry
        {
            Name = "",
            Value = HexBlock(compiledBytes),
            IsCode = true,
            CodeKind = CodeBlockKind.Inline
        };
    }

    /// <summary>The bytes as two-digit upper-case hex, separated by a space, a line break after every 16.</summary>
    internal static string HexBlock(byte[] compiledBytes)
    {
        ArgumentNullException.ThrowIfNull(compiledBytes);
        var lines = new List<string>();
        for (var i = 0; i < compiledBytes.Length; i += HexBytesPerLine)
        {
            lines.Add(string.Join(" ", compiledBytes.Skip(i).Take(HexBytesPerLine)
                .Select(value => value.ToString("X2", CultureInfo.InvariantCulture))));
        }

        return string.Join("\n", lines);
    }
}
