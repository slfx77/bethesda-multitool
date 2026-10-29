namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Effects;

/// <summary>
///     The node names Oblivion.exe 1.2.0416's flame walkers test (design OB-FIRE2, docs/formats/
///     oblivion-flame-attachment-20261028.md). Read: the attach walker 0x004E26F0 compares
///     <c>_strnicmp(name, "FlameNode", 9)</c> (0x004E2712..0x004E271A) and reads only character 9: <c>isdigit</c>
///     gives FormID <c>c - 0x12</c> (0x004E2741), else <c>isalpha</c> gives <c>tolower(c) - 0x39</c> (0x004E276A); a
///     node failing the prefix and named <c>FlameCap</c> (<c>_stricmp</c>, 0x004E2875) is the cap; a FlameNode's
///     children whose names pass <c>strncmp(name, "BASE", 4)</c> (0x004E27AB..0x004E27BD) are detached first. The
///     detach walker 0x004DE1C0 and the preload walker 0x0043A100 use the same compare.
///     <para>
///         Stated approximation A-1 (verifier F1 PARTIAL: the agreed prefix compare and character 9, with the
///         verifier's single-read corrections): letters map 'a'..'z' to 0x28..0x41 (not only 'a'..'k'), so 'l' gives
///         0x33, 'm' 0x34 (XMarkerHeading) and 't' 0x3B (XMarker). No retail name has a letter at character 9.
///         The C runtime folds ASCII only; so do these helpers (no culture, no Unicode case mapping).
///     </para>
///     <para>
///         Near misses the tests score: an exact <c>FlameNode&lt;d&gt;</c> compare rejects 72 of the 202 retail
///         FlameNodes (67 <c>FlameNode0@#k</c>, 3 <c>FlameNode0&lt;tab&gt;</c>, <c>FlameNode01</c>,
///         <c>FlameNode07</c>); parsing the whole number turns forgeopen01's <c>FlameNode07</c> (0x1E,
///         FireCandleFlame) into 0x25 (FireOpenMediumSmoke).
///     </para>
/// </summary>
internal static class OblivionFlameNodeName
{
    /// <summary>The nine-character prefix the walkers compare without case.</summary>
    public const string Prefix = "FlameNode";

    /// <summary>The cap node shown on attach and hidden on detach.</summary>
    public const string FlameCapName = "FlameCap";

    /// <summary>The case-sensitive prefix of the authored children an attach detaches first.</summary>
    public const string BasePrefix = "BASE";

    /// <summary>True when <paramref name="name" /> passes <c>_strnicmp(name, "FlameNode", 9)</c>.</summary>
    /// <param name="name">A node name, or null.</param>
    /// <returns>True for a name of at least nine characters whose first nine fold to <see cref="Prefix" />.</returns>
    public static bool IsFlameNode(string? name)
    {
        if (name is null || name.Length < Prefix.Length)
        {
            return false;
        }

        for (var i = 0; i < Prefix.Length; i++)
        {
            if (FoldAscii(name[i]) != FoldAscii(Prefix[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The flame STAT FormID character 9 of a FlameNode name selects, or null when it selects none.</summary>
    /// <param name="name">A name that passed <see cref="IsFlameNode" />.</param>
    /// <returns>
    ///     <c>c - 0x12</c> for an ASCII digit (0x1E..0x27), <c>tolower(c) - 0x39</c> for an ASCII letter
    ///     (0x28..0x41), null for anything else, the end of the string included (a bare <c>FlameNode</c>).
    /// </returns>
    public static uint? FormIdOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.Length <= Prefix.Length)
        {
            return null;
        }

        var c = name[Prefix.Length];
        if (c is >= '0' and <= '9')
        {
            return (uint)(c - 0x12);
        }

        if (c is >= 'a' and <= 'z' or >= 'A' and <= 'Z')
        {
            return (uint)(FoldAscii(c) - 0x39);
        }

        return null;
    }

    /// <summary>True when <paramref name="name" /> equals <c>FlameCap</c> under ASCII case folding.</summary>
    /// <param name="name">A node name, or null.</param>
    /// <returns>True for the cap name in any ASCII case.</returns>
    public static bool IsFlameCap(string? name)
    {
        if (name is null || name.Length != FlameCapName.Length)
        {
            return false;
        }

        for (var i = 0; i < FlameCapName.Length; i++)
        {
            if (FoldAscii(name[i]) != FoldAscii(FlameCapName[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>True when <paramref name="name" /> starts with <c>BASE</c>, case-sensitively.</summary>
    /// <param name="name">A child name, or null.</param>
    /// <returns>True for a name whose first four characters are exactly <c>BASE</c>.</returns>
    public static bool IsBaseChild(string? name)
    {
        return name is not null && name.StartsWith(BasePrefix, StringComparison.Ordinal);
    }

    /// <summary>Lowercases ASCII capital letters for the game's case-insensitive name comparisons.</summary>
    /// <param name="c">One character from a node name.</param>
    /// <returns>The lowercase ASCII letter, or the original character outside A through Z.</returns>
    private static char FoldAscii(char c)
    {
        return c is >= 'A' and <= 'Z' ? (char)(c + 0x20) : c;
    }
}
