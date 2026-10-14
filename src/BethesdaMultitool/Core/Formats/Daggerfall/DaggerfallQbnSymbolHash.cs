using System.Text;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     The name hash FALL.EXE keys quest symbols by: <c>h = (h &lt;&lt; 1) + byte</c> over the unsigned bytes of the name, up
///     to its NUL, in 32 bits (<c>sub_998C8</c>, 1.07 0x998C8; read and independently verified 2026-10-13). Every QBN record
///     a macro or the symbol table can name carries this hash (<see cref="DaggerfallQbnSections.HashOffset" />).
///     <para>
///         Measured: the 142 retail symbol-table names hash to their own record 142/142; <c>h * 31 + c</c>, a byte sum,
///         <c>(h &lt;&lt; 1) ^ c</c> and the reversed string each score 0. Worked values: "ab" = 292, "zap" = 0x31A.
///     </para>
/// </summary>
internal static class DaggerfallQbnSymbolHash
{
    /// <summary>Hashes a name's bytes, stopping at the first NUL as the game's routine does.</summary>
    public static uint Compute(ReadOnlySpan<byte> name)
    {
        var hash = 0u;
        foreach (var value in name)
        {
            if (value == 0)
            {
                break;
            }

            hash = unchecked((hash << 1) + value);
        }

        return hash;
    }

    /// <summary>Hashes a name written as Latin-1 text (one byte per character, as the QRC and QBN store it).</summary>
    public static uint Compute(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Compute(Encoding.Latin1.GetBytes(name));
    }
}
