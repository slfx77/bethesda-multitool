using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Bsa.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Tests.Core.Formats.Bsa;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Plugin.AssetPacking;

/// <summary>
///     A Morrowind model that is stored as its X files alone, as the Xbox discs store their animated models: the set
///     answers a request for the plain file with X<c>stem</c>.nif when X<c>stem</c>.kf is there too, which is
///     Morrowind.exe's own test. The fixture is a nameless archive, as on the discs, so every path is found by hash.
/// </summary>
public sealed class MeshArchiveSetXFileTests : IDisposable
{
    private const string Sign = @"meshes\f\sign.nif";
    private const string XSign = @"meshes\f\xsign.nif";
    private const string XSignKeyframes = @"meshes\f\xsign.kf";
    private static readonly byte[] Plain = MorrowindBsaParserTests.NetImmerse("NiNode", [1]);
    private static readonly byte[] X = MorrowindBsaParserTests.NetImmerse("NiNode", [2, 2]);
    private static readonly byte[] Keyframes = MorrowindBsaParserTests.NetImmerse("NiSequenceStreamHelper", [3, 3, 3]);

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-mesh-x-file-").FullName;

    public void Dispose() => Directory.Delete(_root, true);

    /// <summary>The bytes, the path the set says they came from, and the mesh cache's key are all the X file's.</summary>
    [Fact]
    public void AModelStoredAsItsXFilesAloneIsFoundByItsOwnName()
    {
        var archive = WriteMorrowind((XSign, X), (XSignKeyframes, Keyframes));
        using var set = Open(archive);

        Assert.True(set.TryExtractFile("Meshes/F/Sign.NIF", out var data, out var source, out var resolved));
        Assert.Equal(X, data);
        Assert.Equal(archive, source);
        Assert.Equal(XSign, resolved);
        Assert.True(set.TryResolvePath(Sign, out _, out var probed));
        Assert.Equal(XSign, probed);
        Assert.True(set.ContainsRecent(Sign));
        Assert.Equal(AssetCacheIdentity.Qualify(set.Selection, Sign, XSign), set.GetCacheIdentity(Sign));
    }

    /// <summary>Where the plain file is stored it is read, though both X files are there too: the PC archives.</summary>
    [Fact]
    public void TheModelsOwnFileIsReadWhenItIsStored()
    {
        using var set = Open(WriteMorrowind((Sign, Plain), (XSign, X), (XSignKeyframes, Keyframes)));

        Assert.True(set.TryExtractFile(Sign, out var data, out _, out var resolved));
        Assert.Equal(Plain, data);
        Assert.Equal(Sign, resolved);
    }

    /// <summary>Near miss: X<c>stem</c>.nif with no X<c>stem</c>.kf is not the program's X file.</summary>
    [Fact]
    public void AnXModelWithNoKeyframesIsNotUsed()
    {
        using var set = Open(WriteMorrowind((XSign, X), (@"meshes\f\sign.kf", Keyframes)));

        Assert.False(set.TryExtractFile(Sign, out _, out _));
        Assert.False(set.ContainsRecent(Sign));
    }

    /// <summary>Near miss: only a model has X files; a keyframe file or a texture of that name has none.</summary>
    [Fact]
    public void OnlyAModelHasXFiles()
    {
        using var set = Open(WriteMorrowind((XSign, X), (XSignKeyframes, Keyframes), (@"icons\xsign.nif", X),
            (@"icons\xsign.kf", Keyframes)));

        Assert.False(set.TryExtractFile(@"meshes\f\sign.kf", out _, out _));
        Assert.False(set.TryExtractFile(@"icons\sign.nif", out _, out _));
    }

    /// <summary>Near miss: another game's archive with the same three names follows no such rule.</summary>
    [Fact]
    public void AnotherGamesArchiveHasNoXFiles()
    {
        var path = Path.Combine(_root, "later.bsa");
        using (var writer = BsaWriter.CreateWithAutoFlags([XSign, XSignKeyframes], compressFiles: false))
        {
            writer.AddFile(XSign, X);
            writer.AddFile(XSignKeyframes, Keyframes);
            writer.Write(path, TestContext.Current.CancellationToken);
        }

        using var set = Open(path);

        Assert.True(set.TryExtractFile(XSign, out _, out _));
        Assert.False(set.TryExtractFile(Sign, out _, out _));
    }

    private static MeshArchiveSet Open(string archive) =>
        MeshArchiveSet.Open(new AssetSourcePlan([new AssetMount(archive, AssetMountKind.Archive, "explicit")]));

    /// <summary>A nameless archive of these entries, in the order of their path hashes.</summary>
    private string WriteMorrowind(params (string Path, byte[] Payload)[] entries)
    {
        var sorted = entries.OrderBy(static entry => Tes3BsaHash.Compute(entry.Path)).ToArray();
        var records = new (uint Size, uint Offset)[sorted.Length];
        var hashes = new (uint High, uint Low)[sorted.Length];
        var data = new List<byte>();
        for (var i = 0; i < sorted.Length; i++)
        {
            var hash = Tes3BsaHash.Compute(sorted[i].Path);
            records[i] = ((uint)sorted[i].Payload.Length, (uint)data.Count);
            hashes[i] = ((uint)(hash >> 32), (uint)hash);
            data.AddRange(sorted[i].Payload);
        }

        var path = Path.Combine(_root, "Morrowind.bsa");
        File.WriteAllBytes(path, MorrowindBsaParserTests.Nameless(records, hashes, data.ToArray()));
        return path;
    }
}
