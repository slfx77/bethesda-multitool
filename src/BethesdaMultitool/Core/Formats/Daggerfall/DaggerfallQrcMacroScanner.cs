using System.Text;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     One symbol macro in quest text (<see cref="DaggerfallQrcMacroScanner" />).
/// </summary>
/// <param name="Offset">Where the opening character sits in the scanned text.</param>
/// <param name="Opener">The opening character, '_' or '='.</param>
/// <param name="RunLength">How many opening characters the run holds (1..4 in retail).</param>
/// <param name="Mode">
///     The mode byte the game passes to its lookup: '_' runs start at 0 and add 0x10 per extra '_', '=' runs start at 1
///     and add 1 per extra '='.
/// </param>
/// <param name="Name">The first name, exactly as written (the retail "_ _" yields a single space).</param>
/// <param name="SecondName">The name after a backtick, or null (no retail QRC holds a backtick).</param>
/// <param name="IsTerminated">False when the text ends before the closing '_' (the game would read on past it).</param>
internal readonly record struct DaggerfallQrcMacro(int Offset, byte Opener, int RunLength, int Mode, string Name,
    string? SecondName, bool IsTerminated)
{
    /// <summary>The first name's symbol hash.</summary>
    public uint Hash => DaggerfallQbnSymbolHash.Compute(Name);

    /// <summary>The second name's symbol hash, or null.</summary>
    public uint? SecondHash => SecondName is null ? null : DaggerfallQbnSymbolHash.Compute(SecondName);

    /// <summary>The written form with the name abstracted, e.g. <c>__x_</c>, <c>==x_</c> or <c>_x`y_</c>.</summary>
    public string Form => new string((char)Opener, RunLength) + (SecondName is null ? "x_" : "x`y_");
}

/// <summary>
///     The symbol-macro scanner of FALL.EXE's text parser (<c>parse.c</c>, <c>sub_4633F</c> at 1.07 0x4633F; read and
///     independently verified 2026-10-13). A '_' or '=' opens a macro; extra '_' add 0x10 to the mode, extra '=' add 1;
///     the name runs to the next '_' or '`'; a '`' starts a second name that runs to '_'; the closing '_' is consumed. The
///     game then looks the name hash up among the quest's items, places, NPCs, foes and clocks
///     (<see cref="DaggerfallQbnFile.FindByHash" />).
/// </summary>
/// <remarks>
///     <para>
///         Retail forms (Steam, every QRC table entry read to its 0xFE): <c>_x_</c> 3,533, <c>___x_</c> 962, <c>=x_</c>
///         899, <c>__x_</c> 602, <c>==x_</c> 116, <c>____x_</c> 7; no backtick occurs. Paired with each QBN by the quest's
///         own name, 6,118 of the 6,119 resolve; the miss is a literal <c>_ _</c> in A0C00Y06 message 1011, which this
///         scanner reads as the one-space name " ", exactly as the game's byte loop does.
///     </para>
///     <para>
///         NOT emulated: the same loop hands a '%' to its text-code branch (0x4651E), which consumes the code's letters
///         before scanning resumes. This scanner treats '%' as plain text, so a macro character inside a % code would be
///         read as a macro here and not by the game. Its counts are pinned as measured with that simplification.
///     </para>
/// </remarks>
internal static class DaggerfallQrcMacroScanner
{
    private const byte Underscore = (byte)'_';
    private const byte EqualsSign = (byte)'=';
    private const byte Backtick = (byte)'`';

    /// <summary>Every macro in <paramref name="text" />, in order.</summary>
    public static IReadOnlyList<DaggerfallQrcMacro> Scan(ReadOnlySpan<byte> text)
    {
        var macros = new List<DaggerfallQrcMacro>();
        var i = 0;
        while (i < text.Length)
        {
            var opener = text[i];
            var start = i;
            i++;
            if (opener is not (Underscore or EqualsSign))
            {
                continue;
            }

            var mode = opener == EqualsSign ? 1 : 0;
            var run = 1;
            while (i < text.Length && text[i] == opener)
            {
                mode = (mode + (opener == EqualsSign ? 1 : 0x10)) & 0xFF;
                run++;
                i++;
            }

            var nameEnd = i;
            while (nameEnd < text.Length && text[nameEnd] != Underscore && text[nameEnd] != Backtick)
            {
                nameEnd++;
            }

            var name = Encoding.Latin1.GetString(text[i..nameEnd]);
            if (nameEnd >= text.Length)
            {
                macros.Add(new DaggerfallQrcMacro(start, opener, run, mode, name, null, false));
                break;
            }

            if (text[nameEnd] == Underscore)
            {
                macros.Add(new DaggerfallQrcMacro(start, opener, run, mode, name, null, true));
                i = nameEnd + 1;
                continue;
            }

            var secondEnd = nameEnd + 1;
            while (secondEnd < text.Length && text[secondEnd] != Underscore)
            {
                secondEnd++;
            }

            var second = Encoding.Latin1.GetString(text[(nameEnd + 1)..secondEnd]);
            var terminated = secondEnd < text.Length;
            macros.Add(new DaggerfallQrcMacro(start, opener, run, mode, name, second, terminated));
            if (!terminated)
            {
                break;
            }

            i = secondEnd + 1;
        }

        return macros;
    }
}
