using BethesdaMultitool.Core.WorldData.ObjectLod;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.ObjectLod;

/// <summary>
///     The block index over hand-built GNRL archives (rules R1 and R2): the first archive's <c>.lod</c> wins, every
///     aligned block is indexed once (a repeat in a later archive is shadowed), a malformed or misaligned name is refused
///     with its reason, another world's block is ignored and an absent parent makes an orphan; and the decoded-block LRU.
/// </summary>
public sealed class ObjectLodArchiveIndexTests
{
    internal const string TreePath = @"meshes\lod\test\tree_lod_1.nif";

    /// <summary>Indexes, refuses, shadows and finds the orphans; reads one block through the archive.</summary>
    [Fact]
    public void ArchiveIndex_IndexesRefusesAndFindsOrphans()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-objlod-");
        try
        {
            var (first, second) = WriteArchives(directory.FullName);
            using var index = ObjectLodArchiveIndex.Open([first, second], "TestWorld", out var absence,
                TestContext.Current.CancellationToken);
            Assert.NotNull(index);
            Assert.Null(absence);
            Assert.Equal(new ObjectLodSettings(0, 0, 64, 4, 32), index.Settings);
            Assert.Equal(first, index.SettingsArchivePath);

            // Near miss: the last archive's .lod would be (-5, -5, 32, 4, 32).
            Assert.NotEqual(new ObjectLodSettings(-5, -5, 32, 4, 32), index.Settings);
            Assert.Equal(
                new HashSet<ObjectLodBlockKey> { new(8, 0, 0), new(4, 8, 0), new(16, 0, 0) },
                index.PresentKeys.ToHashSet());
            Assert.Equal(first, index.Blocks[new ObjectLodBlockKey(8, 0, 0)].ArchivePath);
            Assert.Equal(1, index.ShadowedNames);
            Assert.Equal(2, index.Refused.Count);
            Assert.Contains(index.Refused, name => name.Reason.Contains("not aligned", StringComparison.Ordinal));
            Assert.Contains(index.Refused, name => name.Reason.Contains("not <world>", StringComparison.Ordinal));
            ObjectLodBlockKey[] orphans = [new(4, 8, 0), new(16, 0, 0)];
            Assert.Equal(orphans, index.Orphans);

            Assert.True(index.TryReadBlock(new ObjectLodBlockKey(8, 0, 0), 4096f, out var block, out var refusal), refusal);
            Assert.Equal(2, block.TransformCount);
            Assert.Empty(block.Warnings);
            Assert.True(index.TryReadBlock(new ObjectLodBlockKey(4, 8, 0), 4096f, out var merged, out refusal), refusal);
            Assert.True(merged.IsMergedOnly);
            Assert.False(index.TryReadEntry(new ObjectLodBlockKey(8, 8, 0), out _, out var missing));
            Assert.Contains("no block", missing, StringComparison.Ordinal);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>A world no archive holds a <c>.lod</c> for has no index, and the reason names the entry.</summary>
    [Fact]
    public void ArchiveIndex_AbsentLodIsReported()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-objlod-");
        try
        {
            var (first, _) = WriteArchives(directory.FullName);
            Assert.Null(ObjectLodArchiveIndex.Open([first], "NukaWorld", out var absence,
                TestContext.Current.CancellationToken));
            Assert.Contains(@"no mesh archive holds lodsettings\NukaWorld.lod", absence, StringComparison.Ordinal);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>The decoded-block cache evicts the least recently used block past its byte cap; near miss: no cap keeps both.</summary>
    [Fact]
    public void BlockCache_EvictsTheLeastRecentlyUsed()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-objlod-");
        try
        {
            var (first, second) = WriteArchives(directory.FullName);
            using var index = ObjectLodArchiveIndex.Open([first, second], "TestWorld", out _,
                TestContext.Current.CancellationToken);
            Assert.NotNull(index);
            var eight = new ObjectLodBlockKey(8, 0, 0);
            var sixteen = new ObjectLodBlockKey(16, 0, 0);
            Assert.True(index.TryReadBlock(eight, 4096f, out var a, out _));
            Assert.True(index.TryReadBlock(sixteen, 4096f, out var b, out _));
            var cap = Math.Max(a.EstimatedBytes, b.EstimatedBytes) + Math.Min(a.EstimatedBytes, b.EstimatedBytes) / 2;

            var cache = new ObjectLodBlockCache(cap);
            Assert.True(cache.GetOrRead(index, eight, 4096f, out _, out _));
            Assert.True(cache.GetOrRead(index, sixteen, 4096f, out _, out _));
            Assert.False(cache.TryGet(eight, out _));
            Assert.True(cache.TryGet(sixteen, out _));
            var stats = cache.GetStats();
            Assert.Equal(1, stats.Evictions);
            Assert.Equal(1, stats.EntryCount);
            Assert.Equal(b.EstimatedBytes, stats.EstimatedBytes);

            var unbounded = new ObjectLodBlockCache();
            Assert.True(unbounded.GetOrRead(index, eight, 4096f, out _, out _));
            Assert.True(unbounded.GetOrRead(index, sixteen, 4096f, out _, out _));
            Assert.True(unbounded.TryGet(eight, out _));
            Assert.Equal(0, unbounded.GetStats().Evictions);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>
    ///     Two archives. The first: the .lod (0, 0, 64, 4, 32), the instanced L8 (0, 0) (one instance of
    ///     <see cref="TreePath" />, two transforms), the merged L4 (8, 0) (an orphan: L8 (8, 0) is absent), a misaligned L4
    ///     (2, 0), a malformed name, another world's block and the LOD NIF. The second: another .lod, a repeat of L8 (0, 0)
    ///     and the instanced L16 (0, 0) (an orphan at the root level's child).
    /// </summary>
    internal static (string First, string Second) WriteArchives(string directory)
    {
        var (fileHash, _, directoryHash) = ObjectLodTestFixtures.Triple(TreePath);
        var eight = ObjectLodTestFixtures.InstancedBto(8, 0, 0, (16384f, 16384f, 0f),
        [
            new FixtureInstance(fileHash, ObjectLodTestFixtures.NifExtension, directoryHash, [(0UL, 0x00010001u)],
            [
                [0f, -1f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 0f, 1f, 0f, 100f, 200f, 300f, 1f],
                [1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f, 0f, -100f, -200f, 50f, 2f]
            ])
        ], [[1], [], []]);
        var sixteen = ObjectLodTestFixtures.InstancedBto(16, 0, 0, (32768f, 32768f, 0f),
        [
            new FixtureInstance(fileHash, ObjectLodTestFixtures.NifExtension, directoryHash, [],
                [[1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f]])
        ], [[], [], []]);
        var first = Path.Combine(directory, "SeventySix - First.ba2");
        ObjectLodTestFixtures.WriteGeneralArchive(first,
        [
            (@"lodsettings\testworld.lod", ObjectLodTestFixtures.Lod(0, 0, 64, 4, 32)),
            (@"meshes\terrain\testworld\objects\testworld.8.0.0.bto", eight),
            (@"meshes\terrain\testworld\objects\testworld.4.8.0.bto", ObjectLodTestFixtures.MergedBto()),
            (@"meshes\terrain\testworld\objects\testworld.4.2.0.bto", ObjectLodTestFixtures.MergedBto()),
            (@"meshes\terrain\testworld\objects\testworld.8.0.bto", eight),
            (@"meshes\terrain\otherworld\objects\otherworld.8.0.0.bto", eight),
            (TreePath, [1, 2, 3, 4])
        ]);
        var second = Path.Combine(directory, "SeventySix - Second.ba2");
        ObjectLodTestFixtures.WriteGeneralArchive(second,
        [
            (@"lodsettings\TestWorld.lod", ObjectLodTestFixtures.Lod(-5, -5, 32, 4, 32)),
            (@"meshes\terrain\testworld\objects\testworld.8.0.0.bto", eight),
            (@"meshes\terrain\testworld\objects\testworld.16.0.0.bto", sixteen)
        ]);
        return (first, second);
    }
}
