using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     The rule that finds a Redguard install's 3dfx art (<see cref="RedguardFxArtDirectory" />): <c>fxart</c> beside
///     <c>maps</c> in the data root (Disc 1's tree, the installed demo), else, for the demo cabinet's
///     <c>Common_Files</c> group extracted by file group, the sibling <c>3DFX_Art\fxart</c>; and the level loader's
///     material resolver taking it by default. Synthetic folders in this test's own temporary folder.
/// </summary>
public sealed class RedguardFxArtDirectoryTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-rg-fxart-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temporary folder is harmless; the result stands.
        }
    }

    /// <summary>
    ///     An <c>fxart</c> folder in the data root is the art, whatever the root is named. Near miss: a rule that read
    ///     only the demo's sibling group would find nothing for Disc 1's tree (the root here is named
    ///     <c>extracted</c>).
    /// </summary>
    [Fact]
    public void AnFxartFolderBesideMaps_IsTheArt()
    {
        var data = Folders(@"extracted\maps", @"extracted\fxart");

        Assert.Equal(Path.Combine(data, "fxart"), RedguardFxArtDirectory.Find(data));
    }

    /// <summary>
    ///     The demo's <c>Common_Files</c> group takes its sibling group's art, also when the root is passed with a
    ///     trailing separator and when the folders are spelled in another case. Near miss: the level loader's old
    ///     default (<c>fxart</c> under the data root) finds nothing here, as the last assertion shows.
    /// </summary>
    /// <param name="commonFiles">The data root's folder name.</param>
    /// <param name="artGroup">The art group's folder name.</param>
    /// <param name="art">The art folder's name.</param>
    [Theory]
    [InlineData("Common_Files", "3DFX_Art", "fxart")]
    [InlineData("COMMON_FILES", "3dfx_art", "FXART")]
    public void TheDemosCommonFilesGroup_TakesItsSiblingArtGroup(string commonFiles, string artGroup, string art)
    {
        ArgumentNullException.ThrowIfNull(commonFiles);
        ArgumentNullException.ThrowIfNull(artGroup);
        ArgumentNullException.ThrowIfNull(art);
        var data = Folders(@"Game\" + commonFiles + @"\maps", @"Game\" + artGroup + @"\" + art);
        var expected = Path.Combine(_root, "Game", artGroup, art);

        Assert.Equal(expected, RedguardFxArtDirectory.Find(data), ignoreCase: true);
        Assert.Equal(expected, RedguardFxArtDirectory.Find(data + Path.DirectorySeparatorChar), ignoreCase: true);
        Assert.False(Directory.Exists(Path.Combine(data, RedguardFxArtDirectory.DirectoryName)));
    }

    /// <summary>
    ///     An <c>fxart</c> folder in the root wins over the sibling group's. Near miss: a rule that looked sideways
    ///     first would name the group's.
    /// </summary>
    [Fact]
    public void AnFxartFolderInTheRoot_WinsOverTheSiblingGroup()
    {
        var data = Folders(@"Game\Common_Files\fxart", @"Game\3DFX_Art\fxart");

        Assert.Equal(Path.Combine(data, "fxart"), RedguardFxArtDirectory.Find(data));
    }

    /// <summary>
    ///     No art: a root of another name beside a <c>3DFX_Art\fxart</c> (a Steam install never looks sideways), the
    ///     group without its <c>fxart</c>, another folder in the group, another group name, nothing beside the root,
    ///     and an <c>fxart</c> that is a file, in the group or in the root. Near misses: a rule that looked beside any
    ///     root would claim the first row; one that took the group folder itself the second; one that accepted a file
    ///     the last two.
    /// </summary>
    /// <param name="rootName">The data root's folder name, under <c>Game</c>.</param>
    /// <param name="folder">A folder written under <c>Game</c> beside the root, or empty.</param>
    /// <param name="file">A file written under <c>Game</c>, or empty.</param>
    [Theory]
    [InlineData("Redguard", @"3DFX_Art\fxart", "")]
    [InlineData("Common_Files", "3DFX_Art", "")]
    [InlineData("Common_Files", @"3DFX_Art\art", "")]
    [InlineData("Common_Files", @"Art\fxart", "")]
    [InlineData("Common_Files", "", "")]
    [InlineData("Common_Files", "3DFX_Art", @"3DFX_Art\fxart")]
    [InlineData("Common_Files", "", @"Common_Files\fxart")]
    public void WithoutAnArtFolder_ThereIsNone(string rootName, string folder, string file)
    {
        ArgumentNullException.ThrowIfNull(rootName);
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(file);
        var data = Folders(@"Game\" + rootName + @"\maps");
        if (folder.Length > 0)
        {
            Folders(@"Game\" + folder);
        }

        if (file.Length > 0)
        {
            File.WriteAllBytes(HostPathOf(@"Game\" + file), [0x01]);
        }

        Assert.Null(RedguardFxArtDirectory.Find(data));
    }

    /// <summary>
    ///     The level loader's material resolver takes the art by this rule when none is given: the demo's sibling
    ///     group, and none for a Steam-shaped root (<c>3dart</c>, no <c>fxart</c>); an explicit folder still overrides.
    ///     Near miss: the old default (<c>fxart</c> under the data root) uses no 3dfx art for the demo shape.
    /// </summary>
    [Fact]
    public void TheLevelLoadersResolver_TakesTheRuleByDefault()
    {
        var demo = Folders(@"Demo\Game\Common_Files\maps", @"Demo\Game\3DFX_Art\fxart");
        var steam = Folders(@"Steam\Redguard\maps", @"Steam\Redguard\3dart");
        var other = Folders(@"Other\fxart\maps");
        var palette = HostPathOf("test.COL");
        File.WriteAllBytes(palette, XnGineTestTextureBuilder.ColFile(
            XnGineTestTextureBuilder.Rgb768(static i => ((byte)i, (byte)i, (byte)i))));
        var choice = new RedguardPaletteChoice(palette, "test palette");

        Assert.True(RedguardLevelLoader.OpenTextures(demo, choice).UsesFxArt);
        Assert.False(RedguardLevelLoader.OpenTextures(steam, choice).UsesFxArt);
        Assert.True(RedguardLevelLoader.OpenTextures(steam, choice, other).UsesFxArt);
    }

    /// <summary>Creates folders below this test's root.</summary>
    /// <param name="folders">The folders, <c>\</c>-separated; the first one's parent is returned.</param>
    /// <returns>The first folder's parent: the data root a test passes.</returns>
    private string Folders(params string[] folders)
    {
        foreach (var folder in folders)
        {
            Directory.CreateDirectory(HostPathOf(folder));
        }

        return Path.GetDirectoryName(HostPathOf(folders[0]))!;
    }

    /// <summary>The host path of a <c>\</c>-separated path below this test's root.</summary>
    private string HostPathOf(string relative)
    {
        return Path.Combine(_root, relative.Replace('\\', Path.DirectorySeparatorChar));
    }
}
