using System.Text.RegularExpressions;

namespace BethesdaMultitool.Core.Vfs;

/// <summary>
///     The order a Data folder's archives are searched in, first match first: by file name, with two changes among
///     the archives of one plugin (<c>Starfield - MeshesPatch.ba2</c>: the plugin's name, <c> - </c>, the contents).
///     <list type="bullet">
///         <item>
///             An archive whose contents end in <c>Patch</c>, with or without a number, comes before the plugin's
///             other archives. The games load it last, so its files replace theirs: <c>Skyrim - Patch.bsa</c> ends
///             Skyrim Special Edition's sResourceArchiveList2, and in <c>Starfield.ini</c> each patch archive follows
///             the archives it patches. By name alone <c>Meshes01</c> comes before <c>MeshesPatch</c>, and the file
///             the patch replaced would be read.
///         </item>
///         <item>
///             Of archives that differ only in their language (<c>SFBGS003 - Voices_de.ba2</c>, <c>_en</c>,
///             <c>_es</c>), the English one comes first. They hold the same paths, and the game loads its own
///             language's.
///         </item>
///     </list>
/// </summary>
internal sealed partial class ArchiveNameOrder : IComparer<string>
{
    private const string Separator = " - ";

    private ArchiveNameOrder()
    {
    }

    /// <summary>The one order.</summary>
    public static ArchiveNameOrder Instance { get; } = new();

    /// <summary>Compares two archive file names.</summary>
    /// <param name="x">One file name with its extension.</param>
    /// <param name="y">The other.</param>
    /// <returns>Below zero when <paramref name="x" /> is searched first.</returns>
    public int Compare(string? x, string? y)
    {
        var (first, second) = (Key(x ?? string.Empty), Key(y ?? string.Empty));
        if (first.Plugin is { } plugin && plugin.Equals(second.Plugin, StringComparison.OrdinalIgnoreCase) &&
            first.IsPatch != second.IsPatch)
        {
            return first.IsPatch ? -1 : 1;
        }

        return StringComparer.OrdinalIgnoreCase.Compare(first.Name, second.Name);
    }

    /// <summary>
    ///     Splits a file name: the plugin's name when the archive names its contents after it, whether the contents
    ///     are a patch, and the name to compare, which leaves an English archive's language out so that it sorts first.
    /// </summary>
    /// <remarks>
    ///     The first separator ends the plugin's name, so one plugin's archives are one run of the name order, and
    ///     putting its patches first inside that run keeps the whole order consistent.
    /// </remarks>
    private static (string? Plugin, bool IsPatch, string Name) Key(string fileName)
    {
        var split = fileName.IndexOf(Separator, StringComparison.Ordinal);
        if (split < 0)
        {
            return (null, false, fileName);
        }

        return (fileName[..split], PatchContents().IsMatch(fileName), EnglishSuffix().Replace(fileName, "_"));
    }

    /// <summary>The contents' name ends in Patch, with or without a number, before the extension.</summary>
    [GeneratedRegex(@"Patch\d*\.[^.]+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PatchContents();

    /// <summary>The English language's mark before the extension.</summary>
    [GeneratedRegex(@"_en(?=\.[^.]+$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EnglishSuffix();
}
