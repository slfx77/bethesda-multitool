using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Skinning;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Conversion;

/// <summary>
///     The models of Skyrim's Xbox 360 disc with vertices that no skin partition maps, against the PC disc's files of
///     the same names: both leave out the same vertices, and the mapped ones stand where the PC's stand.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class NifSkyrimXboxOpenMapRetailTests
{
    private const string Archive = "Skyrim - Meshes.bsa";
    private const string Xbox = @"Builds\The Elder Scrolls V - Skyrim (2011-9-27, X360 - Final)\extracted\Data\";
    private const string Pc = @"Builds\The Elder Scrolls V - Skyrim (2011-10-6, Steam Disc - Final)\Game\Data\";

    [Fact]
    public void UnusedVertices_AreThePcFilesOwn()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        using var xbox = Open(Xbox);
        using var pc = Open(Pc);
        var twins = pc.Archive.AllFiles.ToDictionary(file => file.FullPath, StringComparer.OrdinalIgnoreCase);
        var models = new HashSet<string>(StringComparer.Ordinal);
        int shapes = 0, unused = 0;
        var farthest = 0f;
        foreach (var file in xbox.Archive.AllFiles.Where(file => twins.ContainsKey(file.FullPath) &&
                                                                 MayHoldUnusedVertices(file.FullPath)))
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            var result = NifConverter.Convert(xbox.ExtractFile(file));
            Assert.True(result.OutputData is not null, $"{file.FullPath}: {result.ErrorMessage}");
            foreach (var (mine, theirs) in Shapes(result.OutputData!).Zip(Shapes(pc.ExtractFile(twins[file.FullPath]))))
            {
                if (mine.Mapped.Count == mine.Positions.Length)
                {
                    continue;
                }

                models.Add(file.FullPath);
                shapes++;
                unused += mine.Positions.Length - mine.Mapped.Count;
                Assert.Equal(theirs.Positions.Length, mine.Positions.Length);
                Assert.True(theirs.Mapped.SetEquals(mine.Mapped), file.FullPath);
                Assert.All(Enumerable.Range(0, mine.Positions.Length).Where(at => !mine.Mapped.Contains((ushort)at)),
                    at => Assert.Equal(Vector3.Zero, mine.Positions[at]));
                farthest = Math.Max(farthest, mine.Mapped.Max(at =>
                    Vector3.Distance(mine.Positions[at], theirs.Positions[at])));
            }
        }

        Assert.Equal((86, 102, 1_756), (models.Count, shapes, unused));
        // The Xbox stores half floats: a step of 1/32 from 32 units on.
        Assert.InRange(farthest, 0.001f, 0.035f);
    }

    private static bool MayHoldUnusedVertices(string path)
    {
        return path.EndsWith(".nif", StringComparison.Ordinal) &&
               (path.Contains("1stperson", StringComparison.Ordinal) ||
                path.Contains("journal", StringComparison.Ordinal) ||
                path.Contains("deadsalmon", StringComparison.Ordinal));
    }

    /// <summary>Each skinned shape of a little-endian model: its vertices, and those that a partition maps.</summary>
    private static IEnumerable<(Vector3[] Positions, HashSet<ushort> Mapped)> Shapes(byte[] model)
    {
        var blocks = NifParser.Parse(model)!.Blocks;
        foreach (var shape in blocks.Where(static block => block.TypeName is "NiTriShape" or "BSLODTriShape"))
        {
            // The name, the extra data and the controller; then flags, place, turn, size and collision (60 bytes).
            var at = shape.DataOffset + 4;
            at += 4 + 4 * Int(at) + 4 + 60;
            if (Int(at + 4) < 0)
            {
                continue;
            }

            var data = blocks[Int(at)].DataOffset;
            var positions = new Vector3[BinaryPrimitives.ReadUInt16LittleEndian(model.AsSpan(data + 4))];
            for (var i = 0; i < positions.Length; i++)
            {
                positions[i] = new Vector3(Single(data + 9 + i * 12), Single(data + 13 + i * 12),
                    Single(data + 17 + i * 12));
            }

            var partition = blocks[Int(blocks[Int(at + 4)].DataOffset + 4)];
            var skin = NifSkinPartitionExpander.Parse(model, partition.DataOffset, partition.Size, false, 83)!;
            yield return (positions, skin.Partitions.SelectMany(static part => part.VertexMap).ToHashSet());
        }

        int Int(int offset)
        {
            return BinaryPrimitives.ReadInt32LittleEndian(model.AsSpan(offset));
        }

        float Single(int offset)
        {
            return BinaryPrimitives.ReadSingleLittleEndian(model.AsSpan(offset));
        }
    }

    private static BsaExtractor Open(string folder)
    {
        var path = RealAssetPaths.SampleFile(folder + Archive);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(folder + Archive));
        return new BsaExtractor(path!);
    }
}
