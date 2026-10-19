using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     The top level of an <c>rwID_RWS</c> payload as the game's RWS loader walks it (placed-objects verifier VERDICT.txt
///     claim 14 and section 5.1): chunks tiling the payload, the group markers 0x29 and 0x2A skipped, the PI dictionary 0x23
///     counted and never bound, and the model the FIRST 0x10 CLUMP.
/// </summary>
public sealed class OblivionPspRwsStreamTests
{
    private static readonly uint[] FxTypes = [0x29, 0x23, 0x10, 0x2A];

    private static readonly string[] FxGroup = ["FX_Test"];

    private static readonly string[] TwoGroups = ["first", "second"];

    /// <summary>The effect stream: four chunks in order, its group's name, one PI dictionary, the clump third.</summary>
    [Fact]
    public void FxStream_ReadsTheTopLevel()
    {
        var payload = OblivionPspPlacedObjectsTestData.FxRws();

        var stream = OblivionPspRwsStream.TryRead(payload, out var error);

        Assert.Null(error);
        Assert.NotNull(stream);
        Assert.Equal(FxTypes, stream.Chunks.Select(static chunk => chunk.Type));
        Assert.Equal(payload.Length, stream.Chunks[^1].HeaderOffset + stream.Chunks[^1].Length);
        Assert.Equal(FxGroup, stream.Groups);
        Assert.Equal((1, 1), (stream.PiTextureDictionaries, stream.PiTextures));
        var clump = Assert.NotNull(stream.FirstClump);
        Assert.Equal(stream.Chunks[2], clump);
        var read = RwClumpReader.TryRead(OblivionPspRwsStream.Bytes(payload, clump), out var clumpError);
        Assert.Null(clumpError);
        Assert.NotNull(read);
        Assert.Equal(2, read.Atomics.Count);
    }

    /// <summary>The FIRST CLUMP is the model: a later one (the rival "last") is ignored.</summary>
    [Fact]
    public void TwoClumps_TheFirstIsTheModel()
    {
        var first = OblivionPspPlacedObjectsTestData.CrateClump();
        var payload = Concat(OblivionPspPlacedObjectsTestData.GroupStart("first"), first,
            OblivionPspPlacedObjectsTestData.GroupEnd(), OblivionPspPlacedObjectsTestData.GroupStart("second"),
            OblivionPspPlacedObjectsTestData.FxClump(), OblivionPspPlacedObjectsTestData.GroupEnd());

        var stream = OblivionPspRwsStream.TryRead(payload, out _);

        Assert.NotNull(stream);
        var clump = Assert.NotNull(stream.FirstClump);
        Assert.Equal(first.Length, clump.Length);
        Assert.Equal(first, OblivionPspRwsStream.Bytes(payload, clump).ToArray());
        Assert.Equal(TwoGroups, stream.Groups);
        Assert.Equal(0, stream.PiTextureDictionaries);
    }

    /// <summary>A stream without a CLUMP has no model; a group start whose name does not read keeps an empty name.</summary>
    [Fact]
    public void NoClump_HasNoModel()
    {
        var payload = Concat(Chunk(0x29, U32(1)), OblivionPspPlacedObjectsTestData.PiDictionary("glow"),
            OblivionPspPlacedObjectsTestData.GroupEnd());

        var stream = OblivionPspRwsStream.TryRead(payload, out var error);

        Assert.Null(error);
        Assert.NotNull(stream);
        Assert.Null(stream.FirstClump);
        Assert.Equal(string.Empty, Assert.Single(stream.Groups));
    }

    /// <summary>A top level that does not tile the payload (a truncated last chunk) is refused, with the offset.</summary>
    [Fact]
    public void TruncatedPayload_IsRefused()
    {
        var payload = OblivionPspPlacedObjectsTestData.FxRws();

        var stream = OblivionPspRwsStream.TryRead(payload.AsSpan(0, payload.Length - 1), out var error);

        Assert.Null(stream);
        Assert.NotNull(error);
        Assert.Contains("does not fit", error, StringComparison.Ordinal);
    }

    /// <summary>An empty payload holds no chunk and no model.</summary>
    [Fact]
    public void EmptyPayload_HoldsNothing()
    {
        var stream = OblivionPspRwsStream.TryRead([], out var error);

        Assert.Null(error);
        Assert.NotNull(stream);
        Assert.Empty(stream.Chunks);
        Assert.Null(stream.FirstClump);
    }
}
