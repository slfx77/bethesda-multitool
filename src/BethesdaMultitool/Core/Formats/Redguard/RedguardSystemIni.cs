using System.Text;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     Redguard's <c>SYSTEM.INI</c>, read for the one value a reader needs: which text database the engine loads. The
///     engines name it only through the <c>[system]</c> key <c>rtx_filename</c>: <c>RG.EXE</c> holds the key at
///     0x3CE124 and 0x3DC444, and the 1998 demo's <c>Rgfx.exe</c> at 0x192A44, while neither carries the literal
///     <c>ENGLISH.RTX</c> or <c>ENGDEMO.RTX</c> (measured 2026-10-14). Steam and the retail disc set
///     <c>rtx_filename=ENGLISH.RTX</c>; the demo sets <c>ENGDEMO.RTX</c>, and ships no <c>ENGLISH.RTX</c>, so a
///     reader that hard-codes the retail name finds no text there at all.
///     <para>
///         Stated choices, since no engine fallback is known: a missing file, section or key, or an empty value, falls
///         back to <see cref="RedguardRtxFile.FileName" />; the key is matched ignoring case inside the
///         <c>[system]</c> section only; the first occurrence wins, as <see cref="RedguardWorldIni" /> reads its
///         registry top-down; and the value is trimmed. The file is read as Latin-1, like <c>WORLD.INI</c>.
///     </para>
/// </summary>
internal static class RedguardSystemIni
{
    /// <summary>The file name, beside <c>WORLD.INI</c> in the game root.</summary>
    public const string FileName = "SYSTEM.INI";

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
}
