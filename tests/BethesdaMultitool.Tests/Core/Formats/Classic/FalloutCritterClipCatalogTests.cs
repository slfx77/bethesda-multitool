using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Fallout;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     The critter animation list the actor view offers: every animation and weapon code the game names a file for,
///     found by the game's own names in its own order (FalloutArtId), and nothing else.
/// </summary>
public sealed class FalloutCritterClipCatalogTests
{
    /// <summary>Line 1 of the list, "rat"; line 2, "mouse", is the alias line 1 names.</summary>
    private const uint Rat = 0x01000001;

    private static readonly string[] Lines = ["reserv", "rat,2", "mouse"];

    private static readonly string[] Unarmed = ["aa", "ab", "ba", "bh"];

    private static readonly string[] SplitFiles =
        ["ratba.fr0", "ratba.fr0", "ratba.fr2", "ratba.fr0", "ratba.fr0", "ratba.fr0"];

    [Fact]
    public void ListsTheFilesTheGameNamesWeaponFirstThenAnimation()
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ART/CRITTERS/rataa.frm",
            "ART/CRITTERS/ratab.frm",
            "ART/CRITTERS/ratda.frm",
            "ART/CRITTERS/ratba.fr0",
            "ART/CRITTERS/ratba.fr2",
            "ART/CRITTERS/mousebh.frm",
            // A pair the game never names (animation 20 is the b series): it must not be listed.
            "ART/CRITTERS/ratau.frm"
        };

        var clips = FalloutCritterClipCatalog.Build(Rat, Lines, files.Contains, TestContext.Current.CancellationToken);

        var unarmed = clips.Where(static clip => clip.Weapon == 0).Select(static clip => $"{clip.First}{clip.Second}");
        Assert.Equal(Unarmed, unarmed);
        // Weapon code 1 changes the stand's file (da) only; its b series is the unarmed list's file, so it is not
        // listed again under the weapon.
        var armed = Assert.Single(clips, static clip => clip.Weapon != 0);
        Assert.Equal((1, 0, 'd', 'a'), (armed.Weapon, armed.Animation, armed.First, armed.Second));
        Assert.All(armed.Files, static file => Assert.Equal("ratda.frm", file));
    }

    [Fact]
    public void SplitAnimationTakesEachDirectionsFileThenFr0()
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ART/CRITTERS/ratba.fr0",
            "ART/CRITTERS/ratba.fr2"
        };

        var clip = Assert.Single(FalloutCritterClipCatalog.Build(Rat, Lines, files.Contains,
            TestContext.Current.CancellationToken));

        var id = 0x01140001u;
        Assert.Equal(0x14, clip.Animation);
        Assert.Equal(SplitFiles, clip.Files);
        Assert.Equal(FalloutArtId.WithDirection(id, 0), clip.ArtIds[1]);
        Assert.Equal(FalloutArtId.WithDirection(id, 2), clip.ArtIds[2]);
    }

    [Fact]
    public void AnAliasAnimationTakesTheAliasLinesFile()
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ART/CRITTERS/mousebh.frm" };

        var clip = Assert.Single(FalloutCritterClipCatalog.Build(Rat, Lines, files.Contains,
            TestContext.Current.CancellationToken));

        // 0x1B, electrified (bh), is one of the eight codes that take the alias line; split, so the whole .frm is the
        // third name the game tries in every direction.
        Assert.Equal(0x1B, clip.Animation);
        Assert.All(clip.Files, static file => Assert.Equal("mousebh.frm", file));
        Assert.All(clip.ArtIds, static id => Assert.Equal(0x011B0001u, id));
    }

    [Fact]
    public void AsksForEachPathOnce()
    {
        var asked = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        bool Exists(string path)
        {
            asked[path] = asked.GetValueOrDefault(path) + 1;
            return string.Equals(path, "ART/CRITTERS/rataa.frm", StringComparison.OrdinalIgnoreCase);
        }

        var clips = FalloutCritterClipCatalog.Build(Rat, Lines, Exists, TestContext.Current.CancellationToken);

        Assert.Single(clips);
        Assert.All(asked, static entry => Assert.Equal(1, entry.Value));
        Assert.All(asked.Keys, static path => Assert.StartsWith(FalloutCritterClipCatalog.CritterFolder, path));
    }

    [Fact]
    public void RefusesAnotherArtTypeAndHonorsCancellation()
    {
        Assert.Throws<ArgumentException>(() =>
            FalloutCritterClipCatalog.Build(0x02000001, Lines, static _ => true, CancellationToken.None));
        Assert.Throws<OperationCanceledException>(() =>
            FalloutCritterClipCatalog.Build(Rat, Lines, static _ => true, new CancellationToken(true)));
    }
}
