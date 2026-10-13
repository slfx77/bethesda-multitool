using System.Buffers.Binary;
using BethesdaMultitool.Core.Modeling.Starfield;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Starfield.StarfieldMeshModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Starfield;

/// <summary>
///     The probe's rule for an index list that runs past the 64 KiB prefix (2026-10-12): nothing after it can be checked,
///     so every whole triangle inside the prefix must name three distinct vertices. Without it the version and index-count
///     dwords alone claimed two Fallout: Brotherhood of Steel Xbox <c>sfx.clp</c> audio sections, whose read then failed
///     (<see cref="StarfieldMeshModelProbeBosRetailTests" /> runs the real ones). No retail <c>.mesh</c> repeats a vertex
///     inside its prefix (0 of 720,957), so the rule changes no retail verdict.
/// </summary>
public sealed class StarfieldMeshModelProbeIndexPrefixTests
{
    /// <summary>Indices inside a full prefix: the two header dwords take 8 bytes.</summary>
    private const int IndicesInPrefix = (ModelSourceCandidate.MaximumProbeBytes - 8) / 2;

    /// <summary>A Brotherhood of Steel <c>sfx.clp</c> section's length (tag A5AE7AD7).</summary>
    private const long SfxSectionLength = 5_273_600;

    [Fact]
    public void AnIndexListPastThePrefix_IsRefusedByOneDegenerateTriangle()
    {
        var builder = StarfieldMeshTestBuilder.Quad();
        var indices = CycleOfFour(33000);
        builder.Indices = indices;

        // The control: no whole triangle repeats a vertex, so this is the Tentative claim it always was.
        var clean = Probe(builder.Build(), isComplete: false);
        Assert.Equal(ModelProbeKind.Supported, clean.Kind);
        Assert.Equal(ModelProbeConfidence.Tentative, clean.Confidence);

        // Triangle 10,000 (indices 30,000 to 30,002, all inside the prefix) names vertex 0 twice.
        indices[30_001] = indices[30_000];
        builder.Indices = indices;

        Assert.Equal(ModelProbeKind.NotAModel, Probe(builder.Build(), isComplete: false).Kind);
    }

    [Fact]
    public void ARepeatOutsideTheWholeTrianglesOfThePrefix_DoesNotDecide()
    {
        // The prefix holds 32,764 indices: 10,921 whole triangles and the first index of triangle 10,921, whose other two
        // lie past the prefix. A repeat there, or in any later triangle, is the read's to find.
        Assert.NotEqual(0, IndicesInPrefix % 3);
        var straddling = IndicesInPrefix / 3 * 3;
        var builder = StarfieldMeshTestBuilder.Quad();
        var indices = CycleOfFour(33000);
        indices[straddling + 1] = indices[straddling];
        indices[32_851] = indices[32_850];
        builder.Indices = indices;

        var result = Probe(builder.Build(), isComplete: false);

        Assert.Equal(ModelProbeKind.Supported, result.Kind);
        Assert.Equal(ModelProbeConfidence.Tentative, result.Confidence);
    }

    [Fact]
    public void AnIndexListInsideThePrefix_KeepsItsDegenerateTriangles()
    {
        // The rule is scoped to the list that runs past the prefix: a smaller stream is checked by the rest of the walk,
        // complete (Confirmed) or cut by the prefix inside its positions (Tentative).
        var quad = StarfieldMeshTestBuilder.Quad();
        quad.Indices = [0, 0, 1, 0, 2, 3];
        var complete = Probe(quad.Build());
        Assert.Equal(ModelProbeKind.Supported, complete.Kind);
        Assert.Equal(ModelProbeConfidence.Confirmed, complete.Confidence);

        var large = new StarfieldMeshTestBuilder
        {
            Indices = [0, 0, 1],
            Positions = [.. Enumerable.Range(0, 12000).Select(static i => ((short)(i % 30000), (short)0, (short)0))],
            Meshlets = [(3, 0, 1, 0)],
            Cull = [[0f, 0f, 0f, 1f, 1f, 1f]]
        }.Build();
        var cut = Probe(large, isComplete: false);
        Assert.Equal(ModelProbeKind.Supported, cut.Kind);
        Assert.Equal(ModelProbeConfidence.Tentative, cut.Confidence);
        Assert.Contains("12000 vertices", cut.Evidence!.Description, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The shape of the Brotherhood of Steel sections the probe used to claim: version 0, 65,535 indices (so the list
    ///     runs past the prefix), a first "triangle" (0, 9, 0), in a 5,273,600-byte entry. The rest of the prefix is a
    ///     clean cycle, so the first triangle alone decides, and the control with it made distinct is the old claim.
    /// </summary>
    [Fact]
    public void TheBrotherhoodOfSteelSfxShape_IsNotAModel_AndItsDistinctTwinIsTheOldClaim()
    {
        var refused = SfxShapedPrefix(0, 9, 0);
        var claimed = SfxShapedPrefix(0, 9, 1);

        Assert.Equal(ModelProbeKind.NotAModel,
            Probe(refused, isComplete: false, declaredLength: SfxSectionLength).Kind);
        var control = Probe(claimed, isComplete: false, declaredLength: SfxSectionLength);
        Assert.Equal(ModelProbeKind.Supported, control.Kind);
        Assert.Equal(ModelProbeConfidence.Tentative, control.Confidence);
        Assert.Equal("Starfield .mesh v0, 65535 indices, " + StarfieldMeshModelProbe.IncompleteNote,
            control.Evidence!.Description);
    }

    /// <summary><paramref name="count" /> indices cycling 0, 1, 2, 3: no whole triangle repeats a vertex.</summary>
    private static ushort[] CycleOfFour(int count)
    {
        return [.. Enumerable.Range(0, count).Select(static i => (ushort)(i % 4))];
    }

    /// <summary>A full 64 KiB prefix: version 0, 65,535 indices, the first triangle given, then a cycle of four.</summary>
    private static byte[] SfxShapedPrefix(ushort a, ushort b, ushort c)
    {
        var prefix = new byte[ModelSourceCandidate.MaximumProbeBytes];
        BinaryPrimitives.WriteUInt32LittleEndian(prefix, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(prefix.AsSpan(4), 65535);
        for (var i = 0; i < IndicesInPrefix; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(prefix.AsSpan(8 + 2 * i), (ushort)(i % 4));
        }

        BinaryPrimitives.WriteUInt16LittleEndian(prefix.AsSpan(8), a);
        BinaryPrimitives.WriteUInt16LittleEndian(prefix.AsSpan(10), b);
        BinaryPrimitives.WriteUInt16LittleEndian(prefix.AsSpan(12), c);
        return prefix;
    }
}
