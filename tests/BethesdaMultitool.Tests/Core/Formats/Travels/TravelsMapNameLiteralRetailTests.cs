using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.JavaClass;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the class-file search on the retail Stormhold and Dawnstar payloads.
///     Every expected value is measured outside the C# code: the names and both digests from the DAWN-NAMES probe
///     (<c>TestOutput/mobile-20261111/DAWN-NAMES/measure/dawn_names_probe-out.txt</c>; see
///     <see cref="DawnstarRetailNames" />), and the class initializers' literals from that file and from the javap listings
///     the design cites (DAWN-NAMES design 7.7). The C# reader had never seen these bytes when the pins were written: a
///     class that does not read here is a reader gap to examine (which rule refused it, at which byte) before any pin moves.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class TravelsMapNameLiteralRetailTests
{
    /// <summary>The SHA-256 of retail <c>i.class</c> (probe output lines 43, 131 and 219).</summary>
    private const string DawnstarNameClassSha256 = "1b12eaaafe1c24b1de328029845e8a9978cfe7222d88387ab00bab90718b1779";

    /// <summary>The Dawnstar classes whose initializers build no string array literal (probe output lines 22-24, 40-42, 49).</summary>
    private static readonly string[] ClassesWithoutLiterals =
    [
        "b.class", "c.class", "d.class", "f.class", "g.class", "h.class", "ngame\\midlet\\RegisteredMIDlet.class"
    ];

    /// <summary>i.class: the 37 names (listing i.txt 2261-2262 and 2411).</summary>
    private static readonly (int Anchor, int Count, string? Field)[] NameClassLiterals = [(2, 37, "n")];

    /// <summary>j.class: <c>bipush 8</c> and eight groups (listing j.txt 10610-10644; the probe's String[5] is its defect).</summary>
    private static readonly (int Anchor, int Count, string? Field)[] JLiterals = [(169, 8, "an")];

    /// <summary>ESGame.class: two literals (listing ESGame.txt 11087-11101 and 11105-11131; the probe says String[3] at 212).</summary>
    private static readonly (int Anchor, int Count, string? Field)[] GameLiterals =
        [(181, 3, "game_datafile_names"), (212, 6, "copyString")];

    /// <summary>k.class: <c>bipush 9</c> (probe output line 48).</summary>
    private static readonly (int Anchor, int Count, string? Field)[] KLiterals = [(2, 9, "r")];

    /// <summary>a.class: 13 entries (probe output line 21).</summary>
    private static readonly (int Anchor, int Count, string? Field)[] ALiterals = [(2, 13, "l")];

    /// <summary>e.class's 14 two-entry literals: anchors in code order (probe output lines 26-39).</summary>
    private static readonly int[] EAnchors =
        [2985, 3004, 3022, 3041, 3060, 3079, 3098, 3117, 3136, 3154, 3173, 3192, 3211, 3230];

    /// <summary>e.class's 14 fields, in the same order (probe output lines 26-39).</summary>
    private static readonly string[] EFields = ["z", "N", "q", "g", "K", "b", "M", "af", "t", "A", "aJ", "I", "ao", "aB"];

    /// <summary>
    ///     The test JAR and the unpacked build each hold the one list: <c>i.class</c>, the 37 names, their digest, and every
    ///     class read. Precondition: <c>i.class</c> is the measured file, so a mismatch there is a different fixture, not a
    ///     reader bug.
    /// </summary>
    [Fact]
    public void Dawnstar_TheJarAndTheUnpackedBuild_HoldTheThirtySevenNames()
    {
        foreach (var root in Roots(dawnstar: true))
        {
            using var files = Mount(root, BethesdaGame.Dawnstar);
            var nameClass = files.TryReadAllBytes("i.class");
            Assert.NotNull(nameClass);
            Assert.Equal(DawnstarNameClassSha256, Convert.ToHexStringLower(SHA256.HashData(nameClass)));

            var result = TravelsMapNameLiteral.Find(files, TravelsGeometryTable.RowCount,
                TestContext.Current.CancellationToken);

            Assert.Null(result.Refusal);
            Assert.Empty(result.UnreadableClasses);
            Assert.Equal("i.class", result.ClassPath);
            Assert.Equal<string>(DawnstarRetailNames.Names, result.Names);
            Assert.Equal(DawnstarRetailNames.Sha256, DawnstarRetailNames.JoinedSha256(result.Names));
        }
    }

    /// <summary>
    ///     Every class initializer of the Dawnstar JAR walks, and its literals are the listed ones: this pins the linear
    ///     decoder on the whole retail payload (a wrong length for any opcode in a class initializer desynchronizes the
    ///     decode and fails a row; j and ESGame are the rows the probe got wrong).
    /// </summary>
    [Fact]
    public void Dawnstar_TheClassInitializers_HoldTheListedLiterals()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = RealAssetPaths.Travels.DawnstarJar();
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage("TES Travels: Dawnstar"));
        using var files = GameFileSystem.OpenArchive(jar);

        Assert.Equal(NameClassLiterals, Literals(files, "i.class"));
        Assert.Equal(JLiterals, Literals(files, "j.class"));
        Assert.Equal(GameLiterals, Literals(files, "ESGame.class"));
        Assert.Equal(KLiterals, Literals(files, "k.class"));
        Assert.Equal(ALiterals, Literals(files, "a.class"));

        var e = Literals(files, "e.class");
        Assert.Equal(EAnchors.Length, e.Length);
        for (var k = 0; k < e.Length; k++)
        {
            (int Anchor, int Count, string? Field) expected = (EAnchors[k], 2, EFields[k]);
            Assert.Equal(expected, e[k]);
        }

        foreach (var name in ClassesWithoutLiterals)
        {
            Assert.Empty(Literals(files, name));
        }
    }

    /// <summary>
    ///     Neither Stormhold JAR nor the unpacked Stormhold build holds a 37-entry list, and every class reads. For the
    ///     JARs the absence is measured (probe output lines 268-327 and 338-397, a lenient probe); for the folder it rests
    ///     on its recorded 76/76 match with the JARs (docs/backlog/game-stormhold.md), so a folder failure is first checked
    ///     against the bytes.
    /// </summary>
    [Fact]
    public void Stormhold_HoldsNoListOfThirtySevenNames()
    {
        foreach (var root in Roots(dawnstar: false))
        {
            using var files = Mount(root, BethesdaGame.Stormhold);

            var result = TravelsMapNameLiteral.Find(files, TravelsGeometryTable.RowCount,
                TestContext.Current.CancellationToken);

            Assert.Equal("no class file of the MIDlet holds a list of 37 names", result.Refusal);
            Assert.Null(result.ClassPath);
            Assert.Empty(result.UnreadableClasses);
        }
    }

    /// <summary>One class's literals as (anchor, count, field); the class must parse and walk.</summary>
    private static (int Anchor, int Count, string? Field)[] Literals(IGameFileSystem files, string name)
    {
        var bytes = files.TryReadAllBytes(name);
        Assert.NotNull(bytes);
        Assert.True(JavaClassFile.TryParse(bytes, out var classFile, out var parseRefusal), name + ": " + parseRefusal);
        Assert.True(JavaStringArrayLiterals.TryFind(classFile, out var literals, out var walkRefusal),
            name + ": " + walkRefusal);
        return [.. literals.Select(static literal => (literal.AnchorOffset, literal.Elements.Length, literal.Store?.Name))];
    }

    /// <summary>The game's staged JARs and its unpacked build, each that is staged; skips when none is.</summary>
    private static List<string> Roots(bool dawnstar)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        List<string?> candidates;
        if (dawnstar)
        {
            candidates =
            [
                RealAssetPaths.Travels.DawnstarJar(),
                RealAssetPaths.SampleDirectory(Path.Combine("Builds", "The Elder Scrolls Travels - Dawnstar (J2ME - Final)"))
            ];
        }
        else
        {
            candidates =
            [
                RealAssetPaths.Travels.StormholdJar(),
                RealAssetPaths.Travels.StormholdAlternateJar(),
                RealAssetPaths.SampleDirectory(Path.Combine("Builds", "The Elder Scrolls Travels - Stormhold (J2ME - Final)"))
            ];
        }

        var roots = candidates.OfType<string>().ToList();
        Assert.SkipWhen(roots.Count == 0,
            RealAssetPaths.SkipMessage(dawnstar ? "TES Travels: Dawnstar" : "TES Travels: Stormhold"));
        return roots;
    }

    /// <summary>Mounts a JAR or a folder as the world adapter does (<c>TravelsWorldInstall</c>'s mount).</summary>
    private static IGameFileSystem Mount(string root, BethesdaGame game)
    {
        if (File.Exists(root))
        {
            return GameFileSystem.OpenArchive(root);
        }

        return GameFileSystem.OpenGameRoot(GameProfiles.For(game), root);
    }
}
