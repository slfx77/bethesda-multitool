using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) pins of GAME.EXE's mesh-texture lookup on the retail install, through
///     <see cref="BattlespireTextureResolver" /> (<see cref="BattlespireBsiLookup" />): the 3D.BSA, 3D.BS6 and loose
///     meshes carry 713 distinct keys, 701 of them names, of which 693 resolve (686 to the stem's own entry, 7 to a
///     longer name) onto 691 entries, and the 8 hand keys match nothing and draw white.
///     <para>
///         The expected figures come from OUTSIDE this code: the independent verifier's emulation of GAME.EXE's own
///         lookup routines over the retail BSI.BSA directory (TestOutput/game-exe-mesh-textures-verify-20261009,
///         receipts lookup.json, mesh_key_census.json and bmt_diff.json, 2026-10-09). The exact <c>STEM.BSI</c> rule BMT
///         used before agrees with the game on only 694 of the 701 keys, finding nothing for four of the seven pinned
///         keys and another image for three, so the pins discriminate it.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class BattlespireTextureLookupRetailTests
{
    /// <summary>The seven stems GAME.EXE resolves to a longer entry name, with the entry it takes.</summary>
    private static readonly Dictionary<string, string> PrefixEntries = new(StringComparer.Ordinal)
    {
        ["strut0"] = "STRUT01.BSI",
        ["presto"] = "PRESTO2.BSI",
        ["keyhol"] = "KEYHOLE3.BSI",
        ["wwheel"] = "WWHEEL2.BSI",
        ["gold"] = "GOLD00.BSI",
        ["kepent"] = "KEPENT2.BSI",
        ["post"] = "POST00.BSI"
    };

    /// <summary>The eight hand keys of EPUNCH.3D, which no entry matches (HAND.BSI is shorter than the stem), in order.</summary>
    private static readonly string[] HandStems =
        ["hand00", "hand01", "hand02", "hand03", "hand05", "hand07", "hand08", "hand09"];

    private static readonly string[] Sources = ["loose", "3D.BSA", "3D.BS6"];

    /// <summary>x555(0xFFFE &gt;&gt; 1) = (31, 31, 31), bit-replicated: the fill GAME.EXE draws for an unresolved stem.</summary>
    private static readonly byte[] White = [255, 255, 255, 255];

    private static string RequireGameData()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Battlespire();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Battlespire (GAMEDATA)"));
        Assert.SkipWhen(!File.Exists(Path.Combine(root, "BSI.BSA")), RealAssetPaths.SkipMessage("BSI.BSA"));
        return root;
    }

    private static IEnumerable<XnGineMesh> Meshes(string root, string source)
    {
        if (source == "loose")
        {
            foreach (var path in Directory.EnumerateFiles(root, "*.3D").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                yield return BattlespireMeshArchive.ParseLoose(File.ReadAllBytes(path), Path.GetFileName(path));
            }

            yield break;
        }

        var archivePath = Path.Combine(root, source);
        Assert.SkipWhen(!File.Exists(archivePath), RealAssetPaths.SkipMessage(source));
        using var archive = BattlespireMeshArchive.Open(archivePath);
        for (var i = 0; i < archive.Count; i++)
        {
            if (archive.TryParse(i, out var mesh, out _))
            {
                yield return mesh;
            }
        }
    }

    private static (int Archive, int Record) Split(uint key)
    {
        return ((int)(key >> 16), (int)(key & 0xFFFF));
    }

    [Fact]
    public void TheGameRule_Resolves693Of701NameKeys_SevenByALongerName_AndDrawsTheEightHandKeysWhite()
    {
        var root = RequireGameData();
        var keys = new HashSet<uint>();
        foreach (var source in Sources)
        {
            foreach (var mesh in Meshes(root, source))
            {
                keys.UnionWith(mesh.Planes.Select(static plane => plane.TextureKey));
            }
        }

        Assert.Equal(713, keys.Count);
        var names = keys.Where(static key => !BattlespireTextureName.IsSolidColor(key)).ToList();
        Assert.Equal(701, names.Count);

        using var textures = BattlespireTextureResolver.Open(ArchiveReader.Opener, root);
        var lookups = new List<BattlespireTextureLookup>();
        foreach (var key in names)
        {
            var (archive, record) = Split(key);
            var lookup = textures.Lookup(archive, record);
            Assert.NotNull(lookup);
            lookups.Add(lookup);
        }

        Assert.Equal(686, lookups.Count(static lookup => lookup.Match == BattlespireBsiMatch.Exact));
        Assert.Equal(7, lookups.Count(static lookup => lookup.Match == BattlespireBsiMatch.Prefix));
        Assert.Equal(8, lookups.Count(static lookup => lookup.Match == BattlespireBsiMatch.Unresolved));
        Assert.Equal(691, lookups.Where(static lookup => lookup.EntryName is not null)
            .Select(static lookup => lookup.EntryName!).Distinct(StringComparer.OrdinalIgnoreCase).Count());

        // The seven prefix keys take the entries GAME.EXE takes, and each decodes to an image.
        Assert.Equal(PrefixEntries.Keys.Order(StringComparer.Ordinal),
            textures.PrefixMatches.Select(static lookup => lookup.Stem).Order(StringComparer.Ordinal));
        foreach (var lookup in textures.PrefixMatches)
        {
            Assert.Equal(PrefixEntries[lookup.Stem], lookup.EntryName, ignoreCase: true);
            var (archive, record) = Split(BattlespireTextureName.Encode(lookup.Stem));
            Assert.NotNull(textures.ResolveDecoded(archive, record));
        }

        // The eight hand keys match nothing and draw GAME.EXE's 0xFFFE fill: white.
        Assert.Equal(HandStems, lookups.Where(static lookup => lookup.Match == BattlespireBsiMatch.Unresolved)
            .Select(static lookup => lookup.Stem).Order(StringComparer.Ordinal));
        foreach (var stem in HandStems)
        {
            var (archive, record) = Split(BattlespireTextureName.Encode(stem));
            var texture = textures.ResolveDecoded(archive, record);
            Assert.NotNull(texture);
            Assert.Equal(
                (BattlespireTextureResolver.SolidColorTextureSize, BattlespireTextureResolver.SolidColorTextureSize),
                (texture.Width, texture.Height));
            Assert.All(Enumerable.Range(0, texture.Pixels.Length / 4),
                i => Assert.Equal(White, texture.Pixels.AsSpan(i * 4, 4).ToArray()));
        }

        Assert.Equal(HandStems, textures.MissingNames.Order(StringComparer.Ordinal));
    }

    /// <summary>
    ///     Source, planes, then the planes whose stem takes its own entry, a longer entry, a color key, or no entry, by
    ///     GAME.EXE's rule. Each source accounts for every plane. The prefix planes are strut0 254, presto 14, keyhol 2,
    ///     wwheel 2, gold 6, kepent 1 and post 17 in each archive, and gold's 6 in the loose GOLD.3D; the unresolved ones
    ///     are EPUNCH.3D's 72 hand planes per archive.
    /// </summary>
    [Theory]
    [InlineData("loose", 7_945, 7_801, 6, 138, 0)]
    [InlineData("3D.BSA", 134_754, 133_453, 296, 933, 72)]
    [InlineData("3D.BS6", 123_235, 122_299, 296, 568, 72)]
    public void EveryPlane_ResolvesByTheGameRule(string source, int expectedPlanes, int expectedExact, int expectedPrefix,
        int expectedColor, int expectedUnresolved)
    {
        var root = RequireGameData();
        using var textures = BattlespireTextureResolver.Open(ArchiveReader.Opener, root);

        var planes = 0;
        var color = 0;
        var byRule = new Dictionary<BattlespireBsiMatch, int>();
        foreach (var mesh in Meshes(root, source))
        {
            foreach (var plane in mesh.Planes)
            {
                planes++;
                if (BattlespireTextureName.IsSolidColor(plane.TextureKey))
                {
                    color++;
                    continue;
                }

                var lookup = textures.Lookup(plane.TextureArchive, plane.TextureRecord);
                Assert.NotNull(lookup);
                byRule[lookup.Match] = byRule.GetValueOrDefault(lookup.Match) + 1;
            }
        }

        Assert.Equal(expectedPlanes, planes);
        Assert.Equal(expectedExact, byRule.GetValueOrDefault(BattlespireBsiMatch.Exact));
        Assert.Equal(expectedPrefix, byRule.GetValueOrDefault(BattlespireBsiMatch.Prefix));
        Assert.Equal(expectedColor, color);
        Assert.Equal(expectedUnresolved, byRule.GetValueOrDefault(BattlespireBsiMatch.Unresolved));
        Assert.Equal(0, byRule.GetValueOrDefault(BattlespireBsiMatch.ExactNameOnly));
    }
}
