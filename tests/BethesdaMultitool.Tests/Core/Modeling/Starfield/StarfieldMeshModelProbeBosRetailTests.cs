using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.Starfield;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Starfield.StarfieldMeshModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Starfield;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Starfield probe against the Fallout: Brotherhood of Steel Xbox
///     <c>sfx.clp</c>, whose two audio sections it used to claim on their version and index-count dwords alone (found by
///     the BoS S8 probe census, <c>TestOutput/bos-s8-20261012</c>). Over every section of every clump on both consoles
///     (21,092 PS2 and 21,905 Xbox, measured 2026-10-12 with the Python mirror) the index-prefix rule refuses exactly
///     those two and nothing else claims a section. Each candidate is built as Shared's helper builds one: the first
///     64 KiB, complete when the section is shorter, the section's length declared.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class StarfieldMeshModelProbeBosRetailTests
{
    /// <summary>The two former claims: tag, section length and the first whole triangle that repeats a vertex.</summary>
    private static readonly (uint Tag, int Size, int FirstDegenerateTriangle)[] FormerClaims =
        [(0xA5AE7AD7, 5_273_600, 0), (0x28E5F537, 10_287_104, 143)];

    [Fact]
    public void NoSectionOfTheXboxSfxClumpIsClaimed()
    {
        var path = RequireSfxClump();
        using var stream = File.OpenRead(path);
        Assert.True(BosClumpFile.TryOpen(stream, Path.GetFileName(path), out var clump, out var error), error);

        var claimed = new List<string>();
        foreach (var section in clump.Sections)
        {
            var result = ProbeSection(stream, section);
            if (result.Kind != ModelProbeKind.NotAModel)
            {
                claimed.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{section.Tag:X8} ({section.Size} bytes): {result.Kind} {result.Confidence}"));
            }
        }

        Assert.Empty(claimed);
    }

    /// <summary>
    ///     The control: each former claim passes every gate the walk applies before the index rule (version at most 2, an
    ///     index count that is a multiple of 3 and fits the declared length, an index list that runs past the prefix), so
    ///     without the rule it is the Tentative claim it was; its prefix repeats a vertex at the measured triangle.
    /// </summary>
    [Fact]
    public void TheTwoFormerClaims_ReachTheIndexRule_AndAreRefusedThere()
    {
        var path = RequireSfxClump();
        using var stream = File.OpenRead(path);
        Assert.True(BosClumpFile.TryOpen(stream, Path.GetFileName(path), out var clump, out var error), error);

        foreach (var (tag, size, firstDegenerate) in FormerClaims)
        {
            Assert.True(clump.TryFind(tag, out var section), tag.ToString("X8", CultureInfo.InvariantCulture));
            Assert.Equal(size, section.Size);
            var prefix = ReadPrefix(stream, section);
            Assert.Equal(ModelSourceCandidate.MaximumProbeBytes, prefix.Length);

            var version = BinaryPrimitives.ReadUInt32LittleEndian(prefix);
            var count = BinaryPrimitives.ReadUInt32LittleEndian(prefix.AsSpan(4));
            Assert.True(version <= StarfieldMeshModelProbe.MaximumVersion);
            Assert.Equal(0u, count % 3);
            var after = version == 0
                ? StarfieldMeshModelProbe.MinimumBytesAfterIndicesVersion0
                : StarfieldMeshModelProbe.MinimumBytesAfterIndices;
            Assert.True(8 + 2L * count + after <= size);
            Assert.True((prefix.Length - 8) / 2 < count);
            Assert.Equal(firstDegenerate, FirstDegenerateTriangle(prefix, (prefix.Length - 8) / 2));

            Assert.Equal(ModelProbeKind.NotAModel, ProbeSection(stream, section).Kind);
        }
    }

    private static string RequireSfxClump()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var extracted = RealAssetPaths.Consoles.BrotherhoodOfSteelXboxExtracted();
        Assert.SkipWhen(extracted is null,
            RealAssetPaths.SkipMessage("the extracted Fallout: Brotherhood of Steel Xbox disc"));
        var path = Path.Combine(extracted, "resx", "sfx.clp");
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage("the Xbox disc's resx\\sfx.clp"));
        return path;
    }

    private static ModelProbeResult ProbeSection(FileStream stream, BosClumpSection section)
    {
        var prefix = ReadPrefix(stream, section);
        return Probe(prefix, isComplete: section.Size < ModelSourceCandidate.MaximumProbeBytes,
            declaredLength: section.Size);
    }

    private static byte[] ReadPrefix(FileStream stream, BosClumpSection section)
    {
        var prefix = new byte[Math.Min(section.Size, ModelSourceCandidate.MaximumProbeBytes)];
        stream.Seek(section.Offset, SeekOrigin.Begin);
        stream.ReadExactly(prefix);
        return prefix;
    }

    /// <summary>The first whole triangle among the first <paramref name="indices" /> u16 values after the header, or -1.</summary>
    private static int FirstDegenerateTriangle(byte[] prefix, int indices)
    {
        for (var t = 0; 3 * t + 3 <= indices; t++)
        {
            var at = 8 + 6 * t;
            var a = BinaryPrimitives.ReadUInt16LittleEndian(prefix.AsSpan(at));
            var b = BinaryPrimitives.ReadUInt16LittleEndian(prefix.AsSpan(at + 2));
            var c = BinaryPrimitives.ReadUInt16LittleEndian(prefix.AsSpan(at + 4));
            if (a == b || b == c || a == c)
            {
                return t;
            }
        }

        return -1;
    }
}
