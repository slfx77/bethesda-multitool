using System.Collections.Concurrent;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Conversion;

/// <summary>
///     Skyrim's Xbox 360 disc against its PC disc: every collision block, furniture marker and particle system of the
///     models that both hold, converted from the one and stored in the other. The bytes nif.xml calls unused are the
///     builder's memory and differ between the discs, so they are left out. So are the welding values of a chunk, which
///     the discs computed apart for 51,617 of 3,397,964 edges. Two models left over from Fallout 3 (stream 34) are not
///     Skyrim's layout and are passed over.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class NifSkyrimXboxCollisionTwinRetailTests
{
    private const string Archive = "Skyrim - Meshes.bsa";
    private const string Xbox = @"Builds\The Elder Scrolls V - Skyrim (2011-9-27, X360 - Final)\extracted\Data\";
    private const string Pc = @"Builds\The Elder Scrolls V - Skyrim (2011-10-6, Steam Disc - Final)\Game\Data\";

    /// <summary>The unused bytes of each block, as first byte and length.</summary>
    private static readonly Dictionary<string, (int Start, int Length)[]> Unused = new(StringComparer.Ordinal)
    {
        ["bhkRigidBody"] = [(8, 4), (13, 3), (29, 1), (32, 4), (40, 4), (49, 1), (232, 12)],
        ["bhkRigidBodyT"] = [(8, 4), (13, 3), (29, 1), (32, 4), (40, 4), (49, 1), (232, 12)],
        ["bhkSimpleShapePhantom"] = [(8, 4), (13, 3), (28, 8)],
        ["bhkCompressedMeshShape"] = [(4, 4), (12, 4)],
        ["bhkCompressedMeshShapeData"] = [],
        ["bhkMoppBvTreeShape"] = [(4, 12)],
        ["bhkNiTriStripsShape"] = [(8, 20)],
        ["bhkConvexTransformShape"] = [(12, 8)],
        ["bhkTransformShape"] = [(12, 8)],
        ["bhkBoxShape"] = [(8, 8)],
        ["bhkCapsuleShape"] = [(8, 8)],
        ["bhkSphereShape"] = [],
        ["bhkListShape"] = [],
        ["bhkConvexVerticesShape"] = [],
        ["bhkCollisionObject"] = [],
        ["bhkSPCollisionObject"] = [],
        ["bhkBlendCollisionObject"] = [],
        ["bhkRagdollConstraint"] = [],
        ["bhkLimitedHingeConstraint"] = [],
        ["BSFurnitureMarkerNode"] = [],
        ["NiPSysData"] = []
    };

    [Fact]
    public void EveryBlock_IsThePcDiscs()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        using var xbox = Open(Xbox);
        using var pc = Open(Pc);
        var twins = pc.Archive.AllFiles.ToDictionary(file => file.FullPath, StringComparer.OrdinalIgnoreCase);
        var equal = new ConcurrentDictionary<string, int>();
        var different = new ConcurrentQueue<string>();
        var refused = new ConcurrentQueue<string>();
        var models = xbox.Archive.AllFiles.Where(file => twins.ContainsKey(file.FullPath) &&
                                                         file.FullPath.EndsWith(".nif", StringComparison.Ordinal));
        foreach (var batch in models.Chunk(256))
        {
            var pairs = batch.Select(file => (file.FullPath, Xbox: xbox.ExtractFile(file),
                Pc: pc.ExtractFile(twins[file.FullPath]))).ToArray();
            Parallel.ForEach(pairs, new ParallelOptions { CancellationToken = token },
                pair => Compare(pair.FullPath, pair.Xbox, pair.Pc, equal, different, refused));
        }

        Assert.True(different.IsEmpty, $"{different.Count} differ: " + string.Join('\n', different.Order().Take(40)));
        // The converter refuses a model whose partition maps leave vertices out (86 on the disc, 80 of
        // them first-person armor); these two of them hold collision.
        Assert.Equal(["deadsalmon02.nif", "deadsalmon02nonail.nif"], refused.Order(StringComparer.Ordinal));
        Assert.Equal(
            "BSFurnitureMarkerNode 109, NiPSysData 870, bhkBlendCollisionObject 723, bhkBoxShape 1247, " +
            "bhkCapsuleShape 1225, bhkCollisionObject 9633, bhkCompressedMeshShape 6516, " +
            "bhkCompressedMeshShapeData 6516, bhkConvexTransformShape 514, bhkConvexVerticesShape 2246, " +
            "bhkLimitedHingeConstraint 552, bhkListShape 281, bhkMoppBvTreeShape 6607, " +
            "bhkNiTriStripsShape 25, bhkRagdollConstraint 387, bhkRigidBody 7695, bhkRigidBodyT 2661, " +
            "bhkSPCollisionObject 88, bhkSimpleShapePhantom 88, bhkSphereShape 90, bhkTransformShape 51",
            string.Join(", ", equal.OrderBy(static item => item.Key, StringComparer.Ordinal)
                .Select(static item => $"{item.Key} {item.Value}")));
    }

    private static void Compare(string path, byte[] xbox, byte[] pc, ConcurrentDictionary<string, int> equal,
        ConcurrentQueue<string> different, ConcurrentQueue<string> refused)
    {
        if (NifParser.Parse(pc) is not { BsVersion: 83 } second)
        {
            return;
        }

        if (NifConverter.Convert(xbox).OutputData is not { } converted)
        {
            if (second.Blocks.Any(static block => Unused.ContainsKey(block.TypeName)))
            {
                refused.Enqueue(path[(path.LastIndexOf('\\') + 1)..]);
            }

            return;
        }

        if (NifParser.Parse(converted) is not { } first ||
            !first.Blocks.Select(static block => block.TypeName).SequenceEqual(
                second.Blocks.Select(static block => block.TypeName)))
        {
            return;
        }

        for (var index = 0; index < first.Blocks.Count; index++)
        {
            var type = first.Blocks[index].TypeName;
            if (!Unused.TryGetValue(type, out var unused))
            {
                continue;
            }

            var left = Stored(converted, first.Blocks[index], unused);
            var right = Stored(pc, second.Blocks[index], unused);
            if (left.AsSpan().SequenceEqual(right))
            {
                equal.AddOrUpdate(type, 1, static (_, count) => count + 1);
            }
            else
            {
                var at = left.AsSpan().CommonPrefixLength(right);
                different.Enqueue($"{type} {path} block {index} at {at} of {left.Length} and {right.Length}");
            }
        }
    }

    private static byte[] Stored(byte[] model, BlockInfo block, (int Start, int Length)[] unused)
    {
        var bytes = model.AsSpan(block.DataOffset, block.Size).ToArray();
        foreach (var (start, length) in unused)
        {
            bytes.AsSpan(start, length).Clear();
        }

        if (block.TypeName == "bhkCompressedMeshShapeData")
        {
            ClearWelding(bytes);
        }

        return bytes;
    }

    /// <summary>Walks a compressed mesh to its chunks, whose last array is the welding.</summary>
    private static void ClearWelding(byte[] bytes)
    {
        var at = 66;
        Skip(8);
        Skip(0);
        Skip(32);
        Skip(16);
        Skip(12);
        for (var chunks = Count(); chunks > 0; chunks--)
        {
            at += 24;
            Skip(2);
            Skip(2);
            Skip(2);
            var welding = Count();
            bytes.AsSpan(at, welding * 2).Clear();
            at += welding * 2;
        }

        Assert.Equal(bytes.Length - 4, at);

        int Count()
        {
            at += 4;
            return BitConverter.ToInt32(bytes, at - 4);
        }

        void Skip(int size)
        {
            var count = Count();
            at += count * size;
        }
    }

    private static BsaExtractor Open(string data)
    {
        var path = RealAssetPaths.SampleFile(data + Archive);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(data + Archive));
        return new BsaExtractor(path!);
    }
}
