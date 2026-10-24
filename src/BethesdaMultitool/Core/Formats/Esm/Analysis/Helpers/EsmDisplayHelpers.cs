using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Conversion;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Models;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Processing;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using Spectre.Console;

namespace BethesdaMultitool.Core.Formats.Esm.Analysis.Helpers;

/// <summary>
///     Shared display and formatting helpers for ESM analysis commands.
/// </summary>
public static class EsmDisplayHelpers
{
    private const string UnknownLabel = "Unknown";

    /// <summary>
    ///     Renders a hex dump to AnsiConsole with optional highlighting.
    /// </summary>
    public static void RenderHexDump(byte[] data, long baseOffset, int? highlightStart = null,
        int? highlightLength = null)
    {
        for (var i = 0; i < data.Length; i += 16)
        {
            RenderHexDumpLine(data, baseOffset, i, highlightStart, highlightLength);
        }
    }

    private static void RenderHexDumpLine(byte[] data, long baseOffset, int lineStart, int? highlightStart,
        int? highlightLength)
    {
        var lineOffset = baseOffset + lineStart;
        var hexParts = new List<string>();
        var asciiParts = new List<char>();

        for (var j = 0; j < 16 && lineStart + j < data.Length; j++)
        {
            var b = data[lineStart + j];
            var byteOffset = lineStart + j;
            var isHighlight = IsHighlight(byteOffset, highlightStart, highlightLength);

            hexParts.Add(FormatHexByte(b, isHighlight));
            asciiParts.Add(ToAsciiChar(b));
        }

        var hexStr = string.Join(" ", hexParts);
        if (hexParts.Count < 16)
        {
            // Pad to align ASCII column (need to account for ANSI codes if highlighting)
            var rawLen = hexParts.Count * 3 - 1;
            hexStr += new string(' ', 47 - rawLen);
        }

        var asciiStr = Markup.Escape(new string([.. asciiParts]));
        AnsiConsole.MarkupLine($"  [grey]0x{lineOffset:X8}[/]: {hexStr}  {asciiStr}");
    }

    private static bool IsHighlight(int byteOffset, int? highlightStart, int? highlightLength)
    {
        return highlightStart.HasValue && highlightLength.HasValue &&
               byteOffset >= highlightStart.Value &&
               byteOffset < highlightStart.Value + highlightLength.Value;
    }

    private static string FormatHexByte(byte value, bool highlight)
    {
        return highlight ? $"[green]{value:X2}[/]" : $"{value:X2}";
    }

    private static char ToAsciiChar(byte value)
    {
        return value is >= 32 and < 127 ? (char)value : '.';
    }

    /// <summary>
    ///     Renders a hex dump as a Panel.
    /// </summary>
    public static void RenderHexDumpPanel(byte[] data, int maxBytes = 128, string title = "Hex Dump")
    {
        var displayData = data.Length > maxBytes ? data.Take(maxBytes).ToArray() : data;
        var panel = new Panel(new Text(EsmHelpers.HexDump(displayData, maxBytes)))
            .Border(BoxBorder.Rounded)
            .BorderColor(Color.Grey)
            .Header(title);

        AnsiConsole.Write(panel);
    }

    /// <summary>
    ///     Creates a styled rule/header for a record.
    /// </summary>
    public static void WriteRecordHeader(string signature, uint formId, uint? offset = null,
        string? editorId = null, string? fullName = null)
    {
        var parts = new List<string> { $"[cyan]{signature}[/] FormID: [yellow]0x{formId:X8}[/]" };

        if (editorId != null)
        {
            parts.Add($"[green]{Markup.Escape(editorId)}[/]");
        }

        if (fullName != null)
        {
            parts.Add($"([white]{Markup.Escape(fullName)}[/])");
        }

        if (offset.HasValue)
        {
            parts.Add($"@ [grey]0x{offset.Value:X8}[/]");
        }

        var rule = new Rule(string.Join(" ", parts));
        _ = rule.LeftJustified();
        AnsiConsole.Write(rule);
    }

    /// <summary>
    ///     Creates a basic info table for a record.
    /// </summary>
    public static Table CreateRecordInfoTable(uint offset, uint dataSize, uint flags)
    {
        var table = new Table()
            .Border(TableBorder.None)
            .HideHeaders()
            .AddColumn("Key")
            .AddColumn("Value");

        _ = table.AddRow("Offset", $"0x{offset:X8}");
        _ = table.AddRow("Data Size", $"{dataSize:N0} bytes");
        _ = table.AddRow("Flags", $"0x{flags:X8}");
        _ = table.AddRow("Compressed", (flags & 0x00040000) != 0 ? "[yellow]Yes[/]" : "No");

        return table;
    }

    /// <summary>
    ///     Creates a subrecord listing table.
    /// </summary>
    public static Table CreateSubrecordTable(bool includePreview = false)
    {
        var table = new Table()
            .Border(TableBorder.Simple)
            .AddColumn("[bold]Signature[/]")
            .AddColumn(new TableColumn("[bold]Size[/]").RightAligned())
            .AddColumn(new TableColumn("[bold]Offset[/]").RightAligned());

        if (includePreview)
        {
            _ = table.AddColumn("[bold]Preview[/]");
        }

        return table;
    }

    /// <summary>
    ///     Generates a human-readable preview of subrecord data.
    /// </summary>
    public static string GenerateSubrecordPreview(string signature, byte[] data, bool bigEndian)
    {
        if (data.Length == 0)
        {
            return "(empty)";
        }

        return signature switch
        {
            "EDID" or "FULL" or "NAME" or "ICON" or "MICO" or "TX00" or "TX01" or "TX02" or "TX03" or "TX04"
                or "TX05" =>
                TryGetString(data),
            "NAM1" or "NAM2" or "SCTX" or "RNAM" =>
                TryGetString(data),
            "DATA" when data.Length == 4 =>
                FormatUInt32Preview("uint32", data, bigEndian),
            "QSTI" or "PNAM" or "TCLT" or "SCRO" when data.Length == 4 =>
                FormatFormIdPreview(data, bigEndian),
            "NAM3" when data.Length == 1 =>
                $"byte: {data[0]}",
            "TRDT" when data.Length >= 8 =>
                $"ResponseData ({data.Length} bytes)",
            "CTDA" when data.Length >= 24 =>
                $"Condition ({data.Length} bytes)",
            "SCHR" when data.Length >= 16 =>
                $"ScriptHeader ({data.Length} bytes)",
            "SCDA" when data.Length >= 4 =>
                $"CompiledScript ({data.Length} bytes)",
            _ => FormatBinaryPreview(data)
        };
    }

    private static string FormatUInt32Preview(string label, byte[] data, bool bigEndian)
    {
        var value = bigEndian
            ? BinaryPrimitives.ReadUInt32BigEndian(data)
            : BinaryPrimitives.ReadUInt32LittleEndian(data);
        return $"{label}: {value}";
    }

    private static string FormatFormIdPreview(byte[] data, bool bigEndian)
    {
        var value = bigEndian
            ? BinaryPrimitives.ReadUInt32BigEndian(data)
            : BinaryPrimitives.ReadUInt32LittleEndian(data);
        return $"FormID: 0x{value:X8}";
    }

    /// <summary>
    ///     Formats raw bytes as a preview string.
    /// </summary>
    public static string FormatBinaryPreview(byte[] data, int maxBytes = 12)
    {
        if (data.Length <= 16)
        {
            return BitConverter.ToString(data).Replace("-", " ");
        }

        var preview = BitConverter.ToString(data.Take(maxBytes).ToArray()).Replace("-", " ");
        return $"{preview}... ({data.Length} bytes)";
    }

    /// <summary>
    ///     Formats bytes as hex string.
    /// </summary>
    public static string FormatBytes(byte[] data, int offset, int count)
    {
        return string.Join(" ", data.Skip(offset).Take(count).Select(b => b.ToString("X2")));
    }

    /// <summary>Formats a human-readable detail string for known subrecord signatures; returns false if unrecognized.</summary>
    public static bool TryFormatSubrecordDetails(string signature, byte[] data, bool bigEndian, out string details,
        BethesdaGame game = BethesdaGame.Unknown)
    {
        details = string.Empty;

        switch (signature)
        {
            case "CTDA" when data.Length >= 24:
            {
                var type = data[0];
                var compareValue = ReadSingle(data, 4, bigEndian);
                var compareValueRaw = ReadUInt32(data, 4, bigEndian);
                var function = ReadUInt16(data, 8, bigEndian);
                var param1 = ReadUInt32(data, 12, bigEndian);
                var param2 = ReadUInt32(data, 16, bigEndian);
                var runOn = ReadUInt32(data, 20, bigEndian);
                var reference = data.Length >= 28 ? ReadUInt32(data, 24, bigEndian) : 0u;

                details = string.Join(", ",
                    FormatConditionType(type, game),
                    $"Func=0x{function:X4}",
                    $"Comp={FormatFloat(compareValue)} (0x{compareValueRaw:X8})",
                    $"Param1=0x{param1:X8}",
                    $"Param2=0x{param2:X8}",
                    $"RunOn={FormatRunOn(runOn)} (0x{runOn:X8})",
                    $"Ref=0x{reference:X8}");
                return true;
            }
            case "TRDT" when data.Length >= 24:
            {
                var emotionType = ReadUInt32(data, 0, bigEndian);
                var emotionValue = ReadInt32(data, 4, bigEndian);
                var responseNumber = data[12];
                var sound = ReadUInt32(data, 16, bigEndian);
                var useAnim = data[20] != 0;

                details = string.Join(", ",
                    $"Emotion={FormatEmotionType(emotionType)} (0x{emotionType:X8})",
                    $"Value={emotionValue}",
                    $"Response#={responseNumber}",
                    $"Sound=0x{sound:X8}",
                    $"UseAnim={(useAnim ? "Yes" : "No")}");
                return true;
            }
            case "SCHR" when data.Length >= 16:
            {
                uint refCount;
                uint compiledSize;
                uint variableCount;
                ushort scriptType;
                ushort flags;

                if (data.Length >= 20)
                {
                    refCount = ReadUInt32(data, 4, bigEndian);
                    compiledSize = ReadUInt32(data, 8, bigEndian);
                    variableCount = ReadUInt32(data, 12, bigEndian);
                    scriptType = ReadUInt16(data, 16, bigEndian);
                    flags = ReadUInt16(data, 18, bigEndian);
                }
                else
                {
                    refCount = ReadUInt32(data, 0, bigEndian);
                    compiledSize = ReadUInt32(data, 4, bigEndian);
                    variableCount = ReadUInt32(data, 8, bigEndian);
                    scriptType = ReadUInt16(data, 12, bigEndian);
                    flags = ReadUInt16(data, 14, bigEndian);
                }

                details = string.Join(", ",
                    $"RefCount={refCount}",
                    $"CompiledSize={compiledSize}",
                    $"VarCount={variableCount}",
                    $"Type={FormatScriptType(scriptType)} (0x{scriptType:X4})",
                    $"Flags=0x{flags:X4}");
                return true;
            }
            case "RNAM":
            {
                details = $"Prompt={FormatStringValue(data)}";
                return true;
            }
            case "ANAM" when data.Length == 4:
            {
                var formId = ReadUInt32(data, 0, bigEndian);
                details = $"Speaker=0x{formId:X8}";
                return true;
            }
            case "KNAM" when data.Length == 4:
            {
                var formId = ReadUInt32(data, 0, bigEndian);
                details = $"ActorValue/Perk=0x{formId:X8}";
                return true;
            }
            case "DNAM" when data.Length == 4:
            {
                var value = ReadUInt32(data, 0, bigEndian);
                details = $"SpeechChallenge={FormatSpeechChallenge(value)} (0x{value:X8})";
                return true;
            }
        }

        return false;
    }

    private static string TryGetString(byte[] data)
    {
        var nullIdx = Array.IndexOf(data, (byte)0);
        var len = nullIdx >= 0 ? nullIdx : data.Length;
        len = Math.Min(len, 50);

        var str = Encoding.UTF8.GetString(data, 0, len);

        if (!str.All(c => !char.IsControl(c) || c == '\n' || c == '\r' || c == '\t'))
            return FormatBinaryPreview(data);

        return str.Length < data.Length - 1 ? $"\"{str}\"..." : $"\"{str}\"";
    }

    private static string FormatStringValue(byte[] data)
    {
        var nullIdx = Array.IndexOf(data, (byte)0);
        var len = nullIdx >= 0 ? nullIdx : data.Length;
        len = Math.Min(len, 200);

        var str = Encoding.UTF8.GetString(data, 0, len);
        str = str.Replace("\r", "\\r").Replace("\n", "\\n");
        return str.Length < data.Length - 1 ? $"\"{str}\"..." : $"\"{str}\"";
    }

    private static string FormatConditionType(byte type, BethesdaGame game)
    {
        var opBits = type & 0xE0;
        var compare = opBits switch
        {
            0x00 => "Equal",
            0x20 => "NotEqual",
            0x40 => "Greater",
            0x60 => "GreaterOrEqual",
            0x80 => "Less",
            0xA0 => "LessOrEqual",
            _ => $"Unknown(0x{opBits:X2})"
        };

        var flags = new List<string>();
        if ((type & 0x01) != 0)
        {
            flags.Add("Or");
        }

        if ((type & 0x04) != 0)
        {
            flags.Add("UseGlobal");
        }

        flags.AddRange(ConditionTypeFlags.Describe(type, game));

        var flagText = flags.Count == 0 ? "None" : string.Join("|", flags);
        return $"Type=0x{type:X2} ({compare}; {flagText})";
    }

    private static string FormatRunOn(uint runOn)
    {
        return runOn switch
        {
            0 => "Subject",
            1 => "Target",
            2 => "Reference",
            3 => "CombatTarget",
            4 => "LinkedRef",
            _ => UnknownLabel
        };
    }

    private static string FormatEmotionType(uint emotionType)
    {
        return emotionType switch
        {
            0 => "Neutral",
            1 => "Anger",
            2 => "Disgust",
            3 => "Fear",
            4 => "Sad",
            5 => "Happy",
            6 => "Surprise",
            7 => "Pained",
            _ => UnknownLabel
        };
    }

    private static string FormatScriptType(ushort scriptType)
    {
        return scriptType switch
        {
            0 => "Object",
            1 => "Quest",
            0x100 => "Effect",
            _ => UnknownLabel
        };
    }

    private static string FormatSpeechChallenge(uint value)
    {
        return value switch
        {
            0 => "None",
            1 => "Very Easy",
            2 => "Easy",
            3 => "Average",
            4 => "Hard",
            5 => "Very Hard",
            _ => "Unknown"
        };
    }

    private static string FormatFloat(float value)
    {
        return value.ToString("0.######");
    }

    private static ushort ReadUInt16(byte[] data, int offset, bool bigEndian)
    {
        return BinaryUtils.ReadUInt16(data, offset, bigEndian);
    }

    private static uint ReadUInt32(byte[] data, int offset, bool bigEndian)
    {
        return BinaryUtils.ReadUInt32(data, offset, bigEndian);
    }

    private static int ReadInt32(byte[] data, int offset, bool bigEndian)
    {
        return BinaryUtils.ReadInt32(data, offset, bigEndian);
    }

    private static float ReadSingle(byte[] data, int offset, bool bigEndian)
    {
        return BinaryUtils.ReadFloat(data, offset, bigEndian);
    }

    /// <summary>
    ///     Displays a complete record with info table, subrecords, and optional hex dump.
    /// </summary>
    internal static void DisplayRecord(AnalyzerRecordInfo rec, byte[] fileData, bool bigEndian, bool showHex,
        bool showPreview = false, int hexLimit = 256)
    {
        // Get decompressed data if needed
        byte[] recordData;
        try
        {
            recordData = EsmHelpers.GetRecordData(fileData, rec, bigEndian);
        }
        catch (Exception ex)
        {
            WriteRecordHeader(rec.Signature, rec.FormId, rec.Offset);
            AnsiConsole.MarkupLine($"[red]Failed to decompress:[/] {ex.Message}");
            return;
        }

        // Parse subrecords and extract EDID/FULL for the header
        var subrecords = EsmRecordParser.ParseSubrecords(recordData, bigEndian);
        string? editorId = null;
        string? fullName = null;
        foreach (var sub in subrecords)
        {
            if (sub.Signature == "EDID" && sub.Data.Length > 0)
            {
                var nullIdx = Array.IndexOf(sub.Data, (byte)0);
                var len = nullIdx >= 0 ? nullIdx : sub.Data.Length;
                editorId = Encoding.UTF8.GetString(sub.Data, 0, len);
            }
            else if (sub.Signature == "FULL" && sub.Data.Length > 0)
            {
                var nullIdx = Array.IndexOf(sub.Data, (byte)0);
                var len = nullIdx >= 0 ? nullIdx : sub.Data.Length;
                fullName = Encoding.UTF8.GetString(sub.Data, 0, len);
            }
        }

        WriteRecordHeader(rec.Signature, rec.FormId, rec.Offset, editorId, fullName);
        AnsiConsole.Write(CreateRecordInfoTable(rec.Offset, rec.DataSize, rec.Flags));

        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine($"[bold]Subrecords ({subrecords.Count}):[/]");

        var subTable = CreateSubrecordTable(showPreview);
        foreach (var sub in subrecords)
        {
            if (showPreview)
            {
                var preview = GenerateSubrecordPreview(sub.Signature, sub.Data, bigEndian);
                _ = subTable.AddRow(
                    $"[cyan]{sub.Signature}[/]",
                    sub.Data.Length.ToString("N0"),
                    $"0x{sub.Offset:X4}",
                    Markup.Escape(preview));
            }
            else
            {
                _ = subTable.AddRow(
                    $"[cyan]{sub.Signature}[/]",
                    sub.Data.Length.ToString("N0"),
                    $"0x{sub.Offset:X4}");
            }
        }

        AnsiConsole.Write(subTable);

        if (showHex && recordData.Length > 0)
        {
            AnsiConsole.WriteLine();
            var count = hexLimit == 0 ? recordData.Length : Math.Min(hexLimit, recordData.Length);
            AnsiConsole.MarkupLine($"[bold]Decoded payload ({count} of {recordData.Length} bytes):[/]");
            RenderHexDumpPanel(recordData, count);
        }

        AnsiConsole.WriteLine();
    }
}
