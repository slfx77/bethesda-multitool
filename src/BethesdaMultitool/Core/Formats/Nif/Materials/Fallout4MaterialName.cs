namespace BethesdaMultitool.Core.Formats.Nif.Materials;

/// <summary>
///     Turns a Fallout 4 BSLightingShaderProperty Name into the material path Fallout4.exe loads (FO4-MATERIALS rule R1;
///     docs/formats/fallout4-bslighting-materials-20261029.md).
/// </summary>
/// <remarks>
///     <para>
///         Read in Fallout4.exe 1.10.155 (the PDB build; the material path is confirmed in the 1.11.240 Steam exe by
///         RTTI slot and call graph). LoadAndApplyMaterialData 0x1427c4480 applies a material only for a non-empty Name
///         (C1: an empty Name binds nothing; BSMaterialDB::Demand 0x141c9cfc0 returns 7 for one), and the Name becomes a
///         path through BSResource::PrepareName 0x141b7cd30 with the prefix <c>materials\</c> (C2): when the Name's first
///         character equals the prefix's ignoring ASCII case, a Name that starts with the whole prefix (ignoring case)
///         is kept and any other gets the prefix prepended; otherwise the first segment that follows a '/' or '\',
///         equals <c>materials</c> ignoring case and is itself followed by '/' or '\' starts the path; otherwise the
///         prefix is prepended. There is no extension test (C1 has none).
///     </para>
///     <para>
///         Measured (design D1): BMT's NifTexturePathUtility.Normalize already agrees with this rule on 77,766 of 77,766
///         named retail lighting shapes, and none of those Names lacks a .bgsm or .bgem extension. The rule is still
///         implemented here so the pins can fail. The near miss "prefix only" (keep a Name that starts with the
///         prefix, else prepend) resolves 40,148 of the 77,097 shapes the read rule resolves.
///     </para>
/// </remarks>
internal static class Fallout4MaterialName
{
    /// <summary>The prefix PrepareName is called with (Fallout4.exe .rdata 0x142c4c350).</summary>
    public const string Prefix = "materials\\";

    /// <summary>Returns the material path for <paramref name="name" />, or null when the Name is empty.</summary>
    /// <param name="name">The shader's NiObjectNET Name exactly as stored.</param>
    /// <returns>The prepared path, before BMT's archive-path normalization.</returns>
    public static string? Prepare(string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        if (FoldAscii(name[0]) == FoldAscii(Prefix[0]))
        {
            return StartsWithIgnoringAsciiCase(name, 0, Prefix, Prefix.Length) ? name : Prefix + name;
        }

        var segmentLength = Prefix.Length - 1;
        for (var i = 0; i < name.Length; i++)
        {
            if (!IsSeparator(name[i]))
            {
                continue;
            }

            var start = i + 1;
            if (start + segmentLength < name.Length &&
                StartsWithIgnoringAsciiCase(name, start, Prefix, segmentLength) &&
                IsSeparator(name[start + segmentLength]))
            {
                return name[start..];
            }
        }

        return Prefix + name;
    }

    private static bool IsSeparator(char value) => value is '/' or '\\';

    private static bool StartsWithIgnoringAsciiCase(string text, int start, string prefix, int length)
    {
        if (start + length > text.Length)
        {
            return false;
        }

        for (var k = 0; k < length; k++)
        {
            if (FoldAscii(text[start + k]) != FoldAscii(prefix[k]))
            {
                return false;
            }
        }

        return true;
    }

    private static char FoldAscii(char value) => value is >= 'A' and <= 'Z' ? (char)(value + 32) : value;
}
