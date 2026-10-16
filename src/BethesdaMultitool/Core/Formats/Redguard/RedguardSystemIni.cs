using System.Text;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     Redguard's <c>SYSTEM.INI</c>, read for the two values a reader needs: which text database the engine loads, and
///     how RG.EXE shows its Smacker movies.
///     <para>
///         The text database: the engines name it only through the <c>[system]</c> key <c>rtx_filename</c>: <c>RG.EXE</c>
///         holds the key at 0x3CE124 and 0x3DC444, and the 1998 demo's <c>Rgfx.exe</c> at 0x192A44, while neither carries
///         the literal <c>ENGLISH.RTX</c> or <c>ENGDEMO.RTX</c> (measured 2026-10-14). Steam and the retail disc set
///         <c>rtx_filename=ENGLISH.RTX</c>; the demo sets <c>ENGDEMO.RTX</c>, and ships no <c>ENGLISH.RTX</c>, so a
///         reader that hard-codes the retail name finds no text there at all. Stated choices, since no engine fallback is
///         known: a missing file, section or key, or an empty value, falls back to <see cref="RedguardRtxFile.FileName" />;
///         the key is matched ignoring case inside the <c>[system]</c> section only; the first occurrence wins, as
///         <see cref="RedguardWorldIni" /> reads its registry top-down; and the value is trimmed. The file is read as
///         Latin-1, like <c>WORLD.INI</c>.
///     </para>
///     <para>
///         The movie setting, <c>[screen] SMK_interlace</c>, is read EXACTLY as RG.EXE's integer reader 0x5D9FB reads it
///         (<see cref="ReadInteger" />, read from the executable and checked against RG.EXE's own code under emulation on
///         50 files, 50 of 50 equal; the package's scratch/ini_model.py): the file is first rewritten into the reader's
///         image by 0x853EB (lines trimmed, <c>;</c> comments and blank lines dropped, letters lowered, tabs made spaces,
///         space runs folded, <c>=</c> spaced), the section is found at ANY <c>[</c> whose name matches ignoring case
///         (0x85722; later sections of the same name are searched too, 0x8583C), the FIRST line of the section whose first
///         token is the key decides, an empty value reads 0, <c>true</c>/<c>yes</c>/<c>on</c> read 1 and
///         <c>false</c>/<c>no</c>/<c>off</c> 0 ignoring case (0x5DC70), anything else is C <c>atoi</c> (0xB7F1E, 32-bit
///         wrap), and a missing section or key reads 0. RG.EXE keeps the low 16 bits (0xA29C4), so 65536 plays as 0.
///         Shipped: the retail install and the 1998 demo <c>smk_interlace=1</c>, the Steam depot 0.
///     </para>
/// </summary>
internal static class RedguardSystemIni
{
    /// <summary>The file name, beside <c>WORLD.INI</c> in the game root.</summary>
    public const string FileName = "SYSTEM.INI";

    /// <summary>The section RG.EXE's Smacker init reads the movie setting from (0xA29B0..0xA29C4).</summary>
    public const string SmkInterlaceSection = "screen";

    /// <summary>The key RG.EXE's Smacker init reads, as the executable spells it (the compare ignores case).</summary>
    public const string SmkInterlaceKey = "SMK_interlace";

    /// <summary>
    ///     The setting BMT uses when no <c>SYSTEM.INI</c> is found: RG.EXE's own value for a key or section it does not
    ///     find (0x5D9FB returns 0 at 0x5DA32, 0x5DAF1 and 0x5DAA4), which shows every movie line-doubled. RG.EXE itself
    ///     has no path for a missing file (0x853EB returns no image and the section search reports an error: the
    ///     verifier's emulation faults there), so this stands in for it, and every place that shows the decision says
    ///     so. ⚠ An owner call that may change: the retail installer and the launcher's own default are 1.
    /// </summary>
    public const int SmkInterlaceWithoutSystemIni = 0;

    /// <summary>The text database's file name for the install at <paramref name="dataRoot" />.</summary>
    public static string TextDatabaseName(string dataRoot)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);

        var path = Path.Combine(dataRoot, FileName);
        return File.Exists(path)
            ? TextDatabaseNameOf(File.ReadAllText(path, Encoding.Latin1)) ?? RedguardRtxFile.FileName
            : RedguardRtxFile.FileName;
    }

    /// <summary>
    ///     The trimmed <c>rtx_filename</c> value of the <c>[system]</c> section of <paramref name="text" />, or null when
    ///     the section or key is absent or the value is empty.
    /// </summary>
    public static string? TextDatabaseNameOf(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var inSystem = false;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == ';')
            {
                continue;
            }

            if (line[0] == '[')
            {
                inSystem = line.Equals("[system]", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            var equals = line.IndexOf('=', StringComparison.Ordinal);
            if (!inSystem || equals <= 0 ||
                !line[..equals].Trim().Equals("rtx_filename", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var value = line[(equals + 1)..].Trim();
            return value.Length == 0 ? null : value;
        }

        return null;
    }

    /// <summary>
    ///     The install's <c>[screen] SMK_interlace</c>: read from its <c>SYSTEM.INI</c> as RG.EXE reads it, or
    ///     <see cref="SmkInterlaceWithoutSystemIni" /> when the install has none (or one that cannot be read, whose reason
    ///     is kept).
    /// </summary>
    /// <param name="installRoot">The Redguard install root (the folder holding <c>WORLD.INI</c>), or null for none.</param>
    /// <returns>The setting and the file it came from.</returns>
    public static RedguardSmkInterlace ReadSmkInterlace(string? installRoot)
    {
        if (installRoot is null || HostPath.TryResolveExisting(installRoot, FileName) is not { } path ||
            !File.Exists(path))
        {
            return new RedguardSmkInterlace(null, SmkInterlaceWithoutSystemIni, null);
        }

        try
        {
            return new RedguardSmkInterlace(path, SmkInterlaceOf(File.ReadAllBytes(path)), null);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return new RedguardSmkInterlace(path, SmkInterlaceWithoutSystemIni, failure.Message);
        }
    }

    /// <summary><c>[screen] SMK_interlace</c> of a <c>SYSTEM.INI</c>, as RG.EXE's Smacker init reads it.</summary>
    /// <param name="systemIni">The file's bytes.</param>
    /// <returns>The reader's 32-bit result; RG.EXE keeps its low 16 bits.</returns>
    public static int SmkInterlaceOf(ReadOnlySpan<byte> systemIni) =>
        ReadInteger(systemIni, SmkInterlaceSection, SmkInterlaceKey);

    /// <summary>
    ///     RG.EXE's INI integer reader 0x5D9FB over a file's bytes: the value of <paramref name="key" /> in the first
    ///     section named <paramref name="section" /> that holds it, or 0 when no such section, key or value exists. Bytes
    ///     after a NUL are never read, as the game's NUL-terminated image ends there.
    /// </summary>
    /// <param name="file">The INI file's bytes.</param>
    /// <param name="section">The section name, compared ignoring ASCII case.</param>
    /// <param name="key">The key, compared ignoring ASCII case against each line's first token.</param>
    /// <returns>The value, as the game's reader returns it.</returns>
    public static int ReadInteger(ReadOnlySpan<byte> file, string section, string key)
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(key);
        var image = Normalize(file);
        var sectionName = Encoding.Latin1.GetBytes(section);
        var keyName = Encoding.Latin1.GetBytes(key);
        var position = FindSection(image, 0, sectionName);
        while (position >= 0)
        {
            if (IsSectionEnd(image, position))
            {
                // 0x8583C: a later section of the same name continues the search.
                position = FindSection(image, position, sectionName);
                continue;
            }

            if (!EqualsIgnoringAsciiCase(Token(image, position), keyName))
            {
                position = NextLine(image, position);
                continue;
            }

            position = NextToken(image, position);
            var value = Token(image, position);
            if (value.Length > 0 && value[0] == (byte)'=')
            {
                position = NextToken(image, position);
                value = Token(image, position);
            }

            return Value(value);
        }

        return 0;
    }

    /// <summary>
    ///     0x853EB: the image the lookups walk, NUL-terminated. Each line loses its leading bytes below 0x21, a line whose
    ///     first byte is then <c>;</c> is dropped, and the rest of a line (up to a newline or a <c>;</c>) is lowered
    ///     (A to Z only), tabs become spaces, the first space of a run is kept and the others dropped, every byte up to
    ///     0x21 other than that space is dropped, <c>=</c> gains a space before it (unless one was just written) and the
    ///     next byte above 0x21 a space after it, a space before <c>)</c>, <c>(</c> or <c>,</c> is removed and a space after
    ///     <c>,</c> or <c>(</c> dropped, a trailing space is removed and the line ends in one newline. Trailing newlines are
    ///     folded into one. The global the game tests after <c>,</c> and <c>(</c> (0x3A9E68) is taken as 0, its value in
    ///     the image: the four sites that set it (0x773E2, 0x7768A, 0x788C7, 0x78B61) read MENU.INI and KEYS.INI and clear
    ///     it again, so SYSTEM.INI is rewritten with 0. Set, it would keep that space, and a value opening with <c>(</c> or
    ///     <c>,</c> then reads the number after it (RG.EXE's own code under emulation: <c>( 1</c> reads 0 with the global
    ///     clear and 1 with it set).
    /// </summary>
    private static byte[] Normalize(ReadOnlySpan<byte> file)
    {
        var end = file.IndexOf((byte)0);
        var source = end < 0 ? file : file[..end];
        var image = new byte[source.Length * 2 + 3];
        var length = 0;
        var index = 0;
        while (index < source.Length)
        {
            while (index < source.Length && source[index] < 0x21)
            {
                index++;
            }

            if (index < source.Length && source[index] == (byte)';')
            {
                index = SkipLine(source, index);
                continue;
            }

            (index, length) = NormalizeLine(source, index, image, length);
        }

        while (length > 0 && image[length - 1] == (byte)'\n')
        {
            length--;
        }

        image[length] = (byte)'\n';
        image[length + 1] = 0;
        return image;
    }

    /// <summary>The index after the newline that ends the line at <paramref name="index" />, or the end of the file.</summary>
    private static int SkipLine(ReadOnlySpan<byte> source, int index)
    {
        while (index < source.Length)
        {
            if (source[index++] == (byte)'\n')
            {
                break;
            }
        }

        return index;
    }

    /// <summary>
    ///     One line of 0x853EB's rewrite (its inner loop and line end), appended at <paramref name="length" />; returns
    ///     where the source and the image continue.
    /// </summary>
    private static (int Index, int Length) NormalizeLine(ReadOnlySpan<byte> source, int index, byte[] image, int length)
    {
        var spaced = false;
        while (index < source.Length && source[index] != (byte)'\n' && source[index] != (byte)';')
        {
            var c = LowerAscii(source[index++]);
            if (c == (byte)'\t')
            {
                c = (byte)' ';
            }

            if (c == (byte)' ' && !spaced)
            {
                spaced = true;
                image[length++] = (byte)' ';
                continue;
            }

            if (c == (byte)'=' && !spaced)
            {
                image[length++] = (byte)' ';
                image[length++] = (byte)'=';
                continue;
            }

            if (c <= 0x21)
            {
                continue;
            }

            if (length > 0 && image[length - 1] == (byte)'=' && !spaced)
            {
                image[length++] = (byte)' ';
            }

            if (c is (byte)')' or (byte)'(' or (byte)',' && length > 0 && image[length - 1] == (byte)' ')
            {
                length--;
            }

            image[length++] = c;
            spaced = c is (byte)',' or (byte)'(';
        }

        if (length > 0 && image[length - 1] == (byte)' ')
        {
            length--;
        }

        image[length++] = (byte)'\n';
        return (index, length);
    }

    /// <summary>
    ///     0x85722 and 0x8583C: from <paramref name="position" />, every <c>[</c> in the image, not only at a line start,
    ///     whose name (up to <c>]</c> or a byte up to 0x20) matches ignoring ASCII case; the position after that line, or
    ///     -1.
    /// </summary>
    private static int FindSection(byte[] image, int position, byte[] name)
    {
        while (image[position] != 0)
        {
            if (image[position] == (byte)'[')
            {
                var start = ++position;
                while (image[position] != (byte)']' && image[position] > 0x20)
                {
                    position++;
                }

                if (EqualsIgnoringAsciiCase(image.AsSpan(start, position - start), name))
                {
                    return NextLine(image, position);
                }
            }

            position++;
        }

        return -1;
    }

    /// <summary>
    ///     0x8614B: the image's end, or a line whose first byte after newlines and spaces is <c>[</c> followed by anything
    ///     but a digit.
    /// </summary>
    private static bool IsSectionEnd(byte[] image, int position)
    {
        if (image[position] == 0)
        {
            return true;
        }

        while (image[position] is (byte)'\n' or (byte)' ')
        {
            position++;
        }

        return image[position] == (byte)'[' && image[position + 1] is not (>= (byte)'0' and <= (byte)'9');
    }

    /// <summary>
    ///     0x85945: the bytes above 0x20 from <paramref name="position" /> up to a <c>++</c> or <c>--</c> pair; a token
    ///     that starts with such a pair is the pair. The image is lowered already, as the reader lowers each byte it copies.
    /// </summary>
    private static ReadOnlySpan<byte> Token(byte[] image, int position)
    {
        if (IsPair(image, position))
        {
            return image.AsSpan(position, 2);
        }

        var start = position;
        while (image[position] > 0x20 && !IsPair(image, position))
        {
            position++;
        }

        return image.AsSpan(start, position - start);
    }

    /// <summary>0x85ABD: past a leading pair, then up to a newline, the end or a pair, or just past a space.</summary>
    private static int NextToken(byte[] image, int position)
    {
        if (IsPair(image, position))
        {
            position += 2;
        }

        while (image[position] != 0 && image[position] != (byte)'\n' && !IsPair(image, position))
        {
            if (image[position++] == (byte)' ')
            {
                break;
            }
        }

        return position;
    }

    /// <summary>0x85D1F: just past the next newline, or the image's end.</summary>
    private static int NextLine(byte[] image, int position)
    {
        while (image[position] != 0)
        {
            if (image[position++] == (byte)'\n')
            {
                break;
            }
        }

        return position;
    }

    /// <summary>Whether a <c>++</c> or <c>--</c> pair starts at <paramref name="position" /> (the token reader's operators).</summary>
    private static bool IsPair(byte[] image, int position) =>
        image[position] is (byte)'+' or (byte)'-' && image[position + 1] == image[position];

    /// <summary>0x5DC70: empty 0; true, yes, on 1; false, no, off 0 (ignoring ASCII case); otherwise atoi.</summary>
    private static int Value(ReadOnlySpan<byte> token)
    {
        if (token.IsEmpty)
        {
            return 0;
        }

        if (EqualsIgnoringAsciiCase(token, "true"u8) || EqualsIgnoringAsciiCase(token, "yes"u8) ||
            EqualsIgnoringAsciiCase(token, "on"u8))
        {
            return 1;
        }

        if (EqualsIgnoringAsciiCase(token, "false"u8) || EqualsIgnoringAsciiCase(token, "no"u8) ||
            EqualsIgnoringAsciiCase(token, "off"u8))
        {
            return 0;
        }

        return Atoi(token);
    }

    /// <summary>0xB7F1E: C whitespace, one sign, decimal digits, wrapping at 32 bits.</summary>
    private static int Atoi(ReadOnlySpan<byte> text)
    {
        var index = 0;
        while (index < text.Length && text[index] is (byte)' ' or (>= 0x09 and <= 0x0D))
        {
            index++;
        }

        var negative = index < text.Length && text[index] == (byte)'-';
        if (index < text.Length && text[index] is (byte)'+' or (byte)'-')
        {
            index++;
        }

        var value = 0;
        while (index < text.Length && text[index] is >= (byte)'0' and <= (byte)'9')
        {
            value = unchecked(value * 10 + (text[index++] - '0'));
        }

        return negative ? unchecked(-value) : value;
    }

    /// <summary>0xB5179's equality: byte for byte with A to Z folded on both sides.</summary>
    private static bool EqualsIgnoringAsciiCase(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right)
    {
        if (left.Length != right.Length)
        {
            return false;
        }

        for (var index = 0; index < left.Length; index++)
        {
            if (LowerAscii(left[index]) != LowerAscii(right[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>0xB6205: A to Z lowered, every other byte unchanged.</summary>
    private static byte LowerAscii(byte value) => value is >= (byte)'A' and <= (byte)'Z' ? (byte)(value + 0x20) : value;
}

/// <summary>An install's <c>[screen] SMK_interlace</c> as RG.EXE reads it, and the file it came from.</summary>
/// <param name="SystemIniPath">The <c>SYSTEM.INI</c> read, or null when the install has none.</param>
/// <param name="Value">The reader's 32-bit result, or <see cref="RedguardSystemIni.SmkInterlaceWithoutSystemIni" />.</param>
/// <param name="ReadFailure">Why an existing <c>SYSTEM.INI</c> could not be read, or null.</param>
internal readonly record struct RedguardSmkInterlace(string? SystemIniPath, int Value, string? ReadFailure)
{
    /// <summary>The word RG.EXE stores at [0x3AADCE] and tests before every movie (0xA29C4, 0xA2EDB).</summary>
    internal ushort Word => unchecked((ushort)Value);
}
