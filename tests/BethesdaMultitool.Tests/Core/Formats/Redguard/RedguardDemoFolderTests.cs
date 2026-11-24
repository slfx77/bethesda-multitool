using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     The 1998 Redguard demo's game folder is recognized by WORLD.INI beside a SYSTEM.INI whose <c>[debug]
///     demo_version</c> is set, so Explore's Actors tab can say why it lists nothing (look 88 of November 24 showed
///     "Run analysis on an ESM to browse NPCs" there). Near misses: the Steam release's SYSTEM.INI (no such key), the
///     key set to 0, the key in another section, no WORLD.INI, a file instead of a folder, and an oversized
///     SYSTEM.INI.
/// </summary>
public sealed class RedguardDemoFolderTests : IDisposable
{
    /// <summary>The demo's lines around the mark, as the file spells them (CRLF, other sections first).</summary>
    private const string DemoSystemIni =
        "[system]\r\nrtx_filename=ENGDEMO.RTX\r\nworld_ini=WORLD.INI\r\n\r\n[debug]\r\ndemo_version=1\r\n" +
        "final_version=1\r\ntask_debug=no\r\n";

    /// <summary>The Steam release's lines at the same place: the same [debug] section without the mark.</summary>
    private const string SteamSystemIni =
        "[system]\r\nrtx_filename=ENGLISH.RTX\r\nworld_ini=WORLD.INI\r\n\r\n[debug]\r\nfinal_version=1\r\n" +
        "task_debug=no\r\n";

    private readonly List<string> _directories = [];

    public void Dispose()
    {
        foreach (var directory in _directories)
        {
            try
            {
                Directory.Delete(directory, true);
            }
            catch (IOException)
            {
                // Temp cleanup only.
            }
        }
    }

    private string NewFolder(string? systemIni, bool worldIni = true)
    {
        var directory = Path.Combine(Path.GetTempPath(), "bmt-rgdemo-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _directories.Add(directory);
        if (worldIni)
        {
            File.WriteAllText(Path.Combine(directory, RedguardWorldIni.FileName), "[world]\r\nstart_world=1\r\n");
        }

        if (systemIni is not null)
        {
            File.WriteAllText(Path.Combine(directory, RedguardSystemIni.FileName), systemIni);
        }

        return directory;
    }

    [Fact]
    public void TheDemosFolderIsRecognized()
    {
        Assert.True(RedguardDemoFolder.Matches(NewFolder(DemoSystemIni)));
    }

    [Fact]
    public void TheSteamReleasesFolderIsNotTheDemo()
    {
        Assert.False(RedguardDemoFolder.Matches(NewFolder(SteamSystemIni)));
    }

    /// <summary>The mark reads as the game's reader reads it: 0, or the key outside [debug], is no mark.</summary>
    [Fact]
    public void AMarkOfZeroOrInAnotherSectionIsNotTheDemo()
    {
        Assert.False(RedguardDemoFolder.Matches(NewFolder("[debug]\r\ndemo_version=0\r\n")));
        Assert.False(RedguardDemoFolder.Matches(NewFolder("[system]\r\ndemo_version=1\r\n")));
        Assert.True(RedguardDemoFolder.Matches(NewFolder("[DEBUG]\r\nDemo_Version = yes\r\n")));
    }

    [Fact]
    public void AFolderWithoutWorldIniOrSystemIniIsNotTheDemo()
    {
        Assert.False(RedguardDemoFolder.Matches(NewFolder(DemoSystemIni, worldIni: false)));
        Assert.False(RedguardDemoFolder.Matches(NewFolder(null)));
    }

    [Fact]
    public void AFileOrAMissingPathIsNotTheDemosFolder()
    {
        var folder = NewFolder(DemoSystemIni);
        Assert.False(RedguardDemoFolder.Matches(Path.Combine(folder, RedguardSystemIni.FileName)));
        Assert.False(RedguardDemoFolder.Matches(Path.Combine(folder, "missing")));
    }

    /// <summary>A SYSTEM.INI one byte over the bound is not read; one at the bound is.</summary>
    [Fact]
    public void AnOversizedSystemIniIsNotRead()
    {
        var padding = (int)RedguardDemoFolder.MaximumSystemIniBytes - DemoSystemIni.Length;
        var atBound = DemoSystemIni + new string(';', padding);
        Assert.True(RedguardDemoFolder.Matches(NewFolder(atBound)));
        Assert.False(RedguardDemoFolder.Matches(NewFolder(atBound + ";")));
    }

    /// <summary>The staged demo's Common_Files folder is recognized; the Steam release's game folder is not.</summary>
    [Fact]
    [Trait("Category", BucketBTestGuard.Category)]
    public void TheRealDemoIsRecognizedAndTheSteamReleaseIsNot()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var demo = RealAssetPaths.SampleDirectory(
            @"Builds\The Elder Scrolls Adventures - Redguard (1998-11-25, PC - Demo)\Game\Common_Files");
        Assert.SkipWhen(demo is null, RealAssetPaths.SkipMessage("Redguard demo"));
        Assert.True(RedguardDemoFolder.Matches(demo));

        var steam = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(steam is null, RealAssetPaths.SkipMessage("Redguard (Steam)"));
        Assert.False(RedguardDemoFolder.Matches(steam));
    }
}
