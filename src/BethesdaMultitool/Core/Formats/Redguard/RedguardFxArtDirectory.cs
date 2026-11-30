using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     Where a Redguard install keeps its 3dfx art, the <c>fxart</c> folder (the TEXBSI texture sets, the 3dfx ROB
///     archives and meshes, their palettes): one rule for every layout that holds one, found from the data root (the
///     folder holding <c>WORLD.INI</c>).
///     <list type="bullet">
///         <item>
///             <c>fxart</c> beside <c>maps</c>, in the data root: Disc 1's install tree (its <c>DATA1.CAB</c>
///             extracted, <c>3dart</c> and <c>fxart</c> side by side) and the 1998 demo as its installer lays it out
///             (the cabinet's <c>3DFX_Art</c> file group stores its files under <c>fxart\</c>, which lands beside the
///             <c>Common_Files</c> group's files; inferred from the cabinet's group listing, no installer was run).
///         </item>
///         <item>
///             Else, when the data root is the demo cabinet's <c>Common_Files</c> file group as an extraction by group
///             writes it (the staged build's <c>Game\Common_Files</c>), the sibling group's <c>3DFX_Art\fxart</c>.
///             Both group names are the cabinet's own; a data root of any other name never looks beside itself, so a
///             stray <c>3DFX_Art</c> folder next to a Steam install is not taken for its art.
///         </item>
///     </list>
///     Folder names match without regard to case, as the DOS game reads them (<see cref="HostPath" />). The Steam
///     release has no 3dfx art. Measured 2026-11-30 on the staged demo
///     (TestOutput/matrix-plan-20261116/RG-DEMO-DETECT/tools/measure_demo.py): <c>Game\Common_Files</c> holds
///     WORLD.INI, SYSTEM.INI, ENGDEMO.RTX and <c>maps</c> but no <c>3dart</c> and no <c>fxart</c>;
///     <c>Game\3DFX_Art\fxart</c> holds 259 files (192 TEXBSI sets, ISLAND.ROB, ISLAND.COL), no TEXTURE, SHADE or
///     HAZE file.
/// </summary>
internal static class RedguardFxArtDirectory
{
    /// <summary>The 3dfx art folder's name.</summary>
    public const string DirectoryName = "fxart";

    /// <summary>The demo cabinet's file group holding the game folder (WORLD.INI, ENGDEMO.RTX, <c>maps</c>).</summary>
    public const string DataGroupName = "Common_Files";

    /// <summary>The demo cabinet's file group holding the 3dfx art, under its own <c>fxart</c> folder.</summary>
    public const string ArtGroupName = "3DFX_Art";

    /// <summary>The art folder below the art group, as an engine-relative path from the groups' folder.</summary>
    private const string ArtGroupFolder = ArtGroupName + @"\" + DirectoryName;

    /// <summary>The install's 3dfx art folder (see the type remarks), or null when it has none.</summary>
    /// <param name="dataRoot">The data root: the folder holding <c>WORLD.INI</c>.</param>
    /// <returns>The folder's path, or null.</returns>
    /// <exception cref="ArgumentException">
    ///     The data root is empty or white space: it names no install (the level loader's old default looked for
    ///     <c>fxart</c> in the process's current directory then).
    /// </exception>
    public static string? Find(string dataRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataRoot);
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataRoot));
        if (ExistingDirectory(root, DirectoryName) is { } beside)
        {
            return beside;
        }

        return Path.GetFileName(root).Equals(DataGroupName, StringComparison.OrdinalIgnoreCase) &&
               Path.GetDirectoryName(root) is { } groups
            ? ExistingDirectory(groups, ArtGroupFolder)
            : null;
    }

    /// <summary>The existing directory an engine-relative path names under a folder, or null.</summary>
    private static string? ExistingDirectory(string parent, string engineRelativePath)
    {
        return HostPath.TryResolveExisting(parent, engineRelativePath) is { } path && Directory.Exists(path)
            ? path
            : null;
    }
}
