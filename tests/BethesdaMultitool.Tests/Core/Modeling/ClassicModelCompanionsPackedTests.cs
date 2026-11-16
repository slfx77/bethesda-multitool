using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling;

/// <summary>
///     The scene companions (<see cref="ClassicModelCompanions" />) on a data root shaped like the Daggerfall 1.0 CD's
///     ARENA2, whose ARCH3D.BSA exists only inside PACKED.DAT: an object id resolves in the packed archive, opened in
///     memory, with the container facts the XnGine reader takes the object id from; a loose ARCH3D.BSA still wins.
/// </summary>
public sealed class ClassicModelCompanionsPackedTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-classic-companions-packed-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>
    ///     Object id 451 resolves at the ARCH3D.BSA location to the packed record's two bytes, and its facts are the
    ///     numbered archive's: id 451, entry 0 of 1, in a container named ARCH3D.BSA. Near miss: facts opened from the
    ///     companion's container label as a file path, which holds no archive and answers null (the packed-UV gate
    ///     would then read the mesh without its object id).
    /// </summary>
    [Fact]
    public async Task ObjectIdResolvesInThePackedArch3D_WithItsContainerFacts()
    {
        var arena2 = Arena2();
        var token = TestContext.Current.CancellationToken;
        await using var companions = ClassicModelCompanions.OpenDataRoots([arena2]);
        await using var source = new InMemoryAssetSource();
        var owner = new ModelSourceItem(source, source.Add("N0000002.RDB", [0]));

        var item = Assert.Single(await companions.ResolveAsync(owner, "451", token));

        Assert.Equal("0/arch3d-bsa/451", item.Reference.Path);
        Assert.Equal(2L, item.Length);
        Assert.Equal("1112", await Hex(item, token));
        var facts = ClassicContainerFacts.TryQuery(companions, item.Reference);
        Assert.NotNull(facts);
        Assert.Equal(ClassicContainerKind.NumberedXnGineBsa, facts.Kind);
        Assert.Equal(451u, facts.EntryId);
        Assert.Equal("ARCH3D.BSA", facts.ContainerName);
        Assert.Equal(0, facts.EntryIndex);
        Assert.Equal(1, facts.EntryCount);
    }

    /// <summary>A loose ARCH3D.BSA beside the PACKED.DAT wins: the same path, the loose record's byte.</summary>
    [Fact]
    public async Task LooseArch3DWins()
    {
        var arena2 = Arena2();
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllBytesAsync(Path.Combine(arena2, "ARCH3D.BSA"),
            DaggerfallSoundFileTests.Archive((451, [0x99])), token);
        await using var companions = ClassicModelCompanions.OpenDataRoots([arena2]);
        await using var source = new InMemoryAssetSource();
        var owner = new ModelSourceItem(source, source.Add("N0000002.RDB", [0]));

        var item = Assert.Single(await companions.ResolveAsync(owner, "451", token));

        Assert.Equal("0/arch3d-bsa/451", item.Reference.Path);
        Assert.Equal("99", await Hex(item, token));
    }

    private static async Task<string> Hex(ModelSourceItem item, CancellationToken token)
    {
        await using var stream = await item.OpenReadAsync(token);
        using var output = new MemoryStream();
        await stream.CopyToAsync(output, token);
        return Convert.ToHexString(output.ToArray());
    }

    private string Arena2()
    {
        var arena2 = Path.Combine(_folder, "ARENA2");
        Directory.CreateDirectory(arena2);
        File.WriteAllBytes(Path.Combine(arena2, "PACKED.DAT"), DaggerfallPackedArchiveTests.BuildContainer("ARENA2",
            [("ARCH3D.BSA", DaggerfallSoundFileTests.Archive((451, [0x11, 0x12])))]));
        return arena2;
    }
}
