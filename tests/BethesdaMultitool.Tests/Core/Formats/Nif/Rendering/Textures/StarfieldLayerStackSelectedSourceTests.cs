using System.Security.Cryptography;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Tests.Core.Formats.Nif.Materials;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Textures;

/// <summary>
///     SF-LAYERS Part B, test 47: <see cref="NifTextureResolver.ResolveStarfieldLayerStack" /> over a selected
///     source plan reads <c>materials\materialsbeta.cdb</c> only through the per-source-list database cache, so the
///     integrator's condition holds for the stack draw: receipt replay, source revalidation and retryable failure are
///     the cache's, never bypassed. The database is a synthetic one written by <see cref="StarfieldCdbFixture" />.
/// </summary>
public sealed class StarfieldLayerStackSelectedSourceTests
{
    private const string CdbPath = @"materials\materialsbeta.cdb";
    private const string MaterialPath = @"materials\test\stack.mat";

    /// <summary>
    ///     Two calls for the same root, each in its own read scope: equivalent stacks, one receipt in each scope, the
    ///     second the very receipt of the first (replayed, not read again), and one read in all. Near miss (asserted):
    ///     after the database file is replaced, the third call's scope holds a NEW receipt with the new bytes' hash
    ///     and the stack of the new database (a cache that served the old parse would return two layers).
    /// </summary>
    [Fact]
    public void StarfieldLayerStack_ReplaysTheDatabaseReceipt()
    {
        using var files = new Files();
        var bytes = Database(2);
        files.Write(CdbPath, bytes);
        using var resolver = files.Resolver();
        var selection = resolver.AssetSelection!;

        StarfieldLayerStack first;
        AssetSelectionReceipt original;
        using (var reads = selection.CaptureReads())
        {
            first = Assert.IsType<StarfieldLayerStack>(resolver.ResolveStarfieldLayerStack(MaterialPath));
            original = Assert.Single(reads.Receipts);
        }

        StarfieldLayerStack second;
        using (var reads = selection.CaptureReads())
        {
            second = Assert.IsType<StarfieldLayerStack>(resolver.ResolveStarfieldLayerStack(MaterialPath));
            Assert.Same(original, Assert.Single(reads.Receipts));
        }

        Assert.Equivalent(first, second, strict: true);
        Assert.Equal(1, selection.Sequence);
        Assert.Equal(selection.LastReceipt(CdbPath), original);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)), original.PayloadSha256);
        Assert.True(first.IsResolved);
        Assert.Equal(2, first.Layers.Count);
        Assert.Equal(@"textures\test\l1_color.dds", first.Layers[1].Color.TexturePath);

        var replacement = Database(3);
        files.Write(CdbPath, replacement);
        using (var reads = selection.CaptureReads())
        {
            var third = Assert.IsType<StarfieldLayerStack>(resolver.ResolveStarfieldLayerStack(MaterialPath));
            var receipt = Assert.Single(reads.Receipts);
            Assert.NotSame(original, receipt);
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(replacement)), receipt.PayloadSha256);
            Assert.NotEqual(original.PayloadSha256, receipt.PayloadSha256);
            Assert.Equal(3, third.Layers.Count);
        }

        Assert.True(selection.Sequence > 1);
    }

    /// <summary>
    ///     Near miss of test 47 (retryable failure): a database whose first read fails gives no stack, and the next
    ///     call reads it again (a new receipt whose one attempt is a read) instead of serving the failure, with no
    ///     change to the file's metadata in between.
    /// </summary>
    [Fact]
    public void StarfieldLayerStack_RereadsADatabaseWhoseFirstReadFailed()
    {
        using var files = new Files();
        var cdb = files.Write(CdbPath, Database(2));
        var stamp = File.GetLastWriteTimeUtc(cdb);
        using var resolver = files.Resolver();
        var selection = resolver.AssetSelection!;

        AssetSelectionReceipt failed;
        using (new FileStream(cdb, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Null(resolver.ResolveStarfieldLayerStack(MaterialPath));
            failed = selection.LastReceipt(CdbPath)!;
            Assert.Contains(failed.Attempts,
                attempt => attempt.Status.StartsWith("read-failed:", StringComparison.Ordinal));
        }

        Assert.Equal(stamp, File.GetLastWriteTimeUtc(cdb));
        var sequence = selection.Sequence;
        using (var reads = selection.CaptureReads())
        {
            var stack = Assert.IsType<StarfieldLayerStack>(resolver.ResolveStarfieldLayerStack(MaterialPath));
            Assert.True(stack.IsResolved);
            Assert.Equal(2, stack.Layers.Count);
            var receipt = Assert.Single(reads.Receipts);
            Assert.NotSame(failed, receipt);
            Assert.Equal("read", Assert.Single(receipt.Attempts).Status);
        }

        Assert.True(selection.Sequence > sequence);
    }

    /// <summary>
    ///     A pinned operation works from one database: the file replaced during the pin is not seen until the pin
    ///     ends (two layers, the scope holding the first receipt again, one read in all), and the first call after
    ///     the pin reads the new database (three layers), as a call outside a pin always does.
    /// </summary>
    [Fact]
    public void StarfieldLayerStack_APinnedOperationKeepsItsDatabase()
    {
        using var files = new Files();
        files.Write(CdbPath, Database(2));
        using var resolver = files.Resolver();
        var selection = resolver.AssetSelection!;

        using (resolver.PinStarfieldMaterialDatabase())
        {
            AssetSelectionReceipt original;
            using (var reads = selection.CaptureReads())
            {
                var first = Assert.IsType<StarfieldLayerStack>(resolver.ResolveStarfieldLayerStack(MaterialPath));
                Assert.Equal(2, first.Layers.Count);
                original = Assert.Single(reads.Receipts);
            }

            files.Write(CdbPath, Database(3));
            using (var reads = selection.CaptureReads())
            {
                var second = Assert.IsType<StarfieldLayerStack>(resolver.ResolveStarfieldLayerStack(MaterialPath));
                Assert.Equal(2, second.Layers.Count);
                Assert.Same(original, Assert.Single(reads.Receipts));
            }

            Assert.Equal(1, selection.Sequence);
            Assert.Null(resolver.PinStarfieldMaterialDatabase());
        }

        var third = Assert.IsType<StarfieldLayerStack>(resolver.ResolveStarfieldLayerStack(MaterialPath));
        Assert.Equal(3, third.Layers.Count);
        Assert.True(selection.Sequence > 1);
    }

    /// <summary>
    ///     Near miss of the pin: a database whose read failed is not held. The next lookup in the same pinned
    ///     operation reads it again, as a lookup outside a pin does.
    /// </summary>
    [Fact]
    public void StarfieldLayerStack_APinnedOperationRereadsADatabaseWhoseReadFailed()
    {
        using var files = new Files();
        var cdb = files.Write(CdbPath, Database(2));
        using var resolver = files.Resolver();

        using (resolver.PinStarfieldMaterialDatabase())
        {
            using (new FileStream(cdb, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Assert.Null(resolver.ResolveStarfieldLayerStack(MaterialPath));
            }

            var stack = Assert.IsType<StarfieldLayerStack>(resolver.ResolveStarfieldLayerStack(MaterialPath));
            Assert.Equal(2, stack.Layers.Count);
        }
    }

    /// <summary>A root with <paramref name="layerCount" /> layers and a blender for each upper layer.</summary>
    private static byte[] Database(int layerCount)
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, layerCount);
        for (var slot = 0; slot < layerCount - 1; slot++)
        {
            fixture.AddBlender(root, slot);
        }

        return fixture.Build(false);
    }

    private sealed class Files : IDisposable
    {
        private readonly string _root = Path.Combine(
            Path.GetTempPath(),
            $"BmtStarfieldLayerStackSelected-{Guid.NewGuid():N}");

        private int _writes;

        internal Files()
        {
            Directory.CreateDirectory(_root);
        }

        /// <summary>Writes a file and gives it a distinct, later modification time, so every write changes its stat.</summary>
        internal string Write(string path, byte[] bytes)
        {
            var full = Path.Combine(_root, path.Replace('\\', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, bytes);
            File.SetLastWriteTimeUtc(full, new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(++_writes));
            return full;
        }

        internal NifTextureResolver Resolver()
        {
            return new NifTextureResolver(AssetSourcePlan.FromPaths([_root]));
        }

        public void Dispose()
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
