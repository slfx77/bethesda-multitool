// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Literal plugin names, independent string tables and declaring-winner localization.</summary>
public sealed class NpcAppearanceLocalizedNameTests
{
    private const uint StringId = 0x01020304;
    private const uint ActorId = 0x800;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LocalizedNamesUsePluginByteOrderAndOnlyBoundedMappedReads(bool bigEndian)
    {
        using var files = new PluginFiles();
        byte[] full = bigEndian ? [1, 2, 3, 4] : [4, 3, 2, 1];
        var plugin = files.WritePlugin("Skyrim.esm", true, bigEndian, (ActorId, full));
        files.WriteStrings("Skyrim", "Lydia");
        var tables = Assert.IsType<LocalizedStringTables>(LocalizedStringTables.TryLoad(plugin.Path));
        var scan = EsmDescriptorScanner.Scan(plugin.Bytes).ScanResult;
        var descriptor = Assert.Single(scan.MainRecords);
        var accessor = new TrackingAccessor(plugin.Bytes);

        var mapped = NpcAppearanceIndexBuilder.Build(accessor, plugin.Bytes.Length, scan.MainRecords,
            bigEndian, BethesdaGame.Skyrim, cancellationToken: TestContext.Current.CancellationToken,
            localizedStrings: tables);
        var whole = NpcAppearanceIndexBuilder.Build(plugin.Bytes, bigEndian,
            cancellationToken: TestContext.Current.CancellationToken, localizedStrings: tables);

        Assert.Equal("Lydia", mapped.Npcs[ActorId].FullName);
        Assert.Equal("Lydia", whole.Npcs[ActorId].FullName);
        Assert.Equal("ActorEditor", mapped.Npcs[ActorId].EditorId);
        Assert.Equal([(0L, 12), (descriptor.Offset + 24, checked((int)descriptor.DataSize))], accessor.Reads);
        Assert.Equal("MappedRecord", mapped.StoredOwners[ActorId].Status);
        Assert.Equal(descriptor.Offset, mapped.StoredOwners[ActorId].RecordOffset);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NonlocalizedFourByteInlineNameDoesNotBecomeAStringId(bool bigEndian)
    {
        using var files = new PluginFiles();
        // The same four bytes would be a valid ID if the plugin's header admitted localization.
        var bank = files.WritePlugin("Bank.esm", true, false, (ActorId, new byte[] { 4, 3, 2, 1 }));
        files.WriteStrings("Bank", "Must not replace Zed");
        var tables = Assert.IsType<LocalizedStringTables>(LocalizedStringTables.TryLoad(bank.Path));
        var plugin = files.WritePlugin("Inline.esm", false, bigEndian, (ActorId, "Zed\0"u8.ToArray()));
        var scan = EsmDescriptorScanner.Scan(plugin.Bytes).ScanResult;

        var index = NpcAppearanceIndexBuilder.Build(new ByteArrayMemoryAccessor(plugin.Bytes), plugin.Bytes.Length,
            scan.MainRecords, bigEndian, BethesdaGame.FalloutNewVegas,
            cancellationToken: TestContext.Current.CancellationToken, localizedStrings: tables);

        Assert.Equal("Zed", index.Npcs[ActorId].FullName);
        Assert.Null(LocalizedStringTables.TryLoad(plugin.Path));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BrowserFactoriesLoadTheDeclaringPluginsNameTables(bool useAnalyzedIndex)
    {
        using var files = new PluginFiles();
        var plugin = files.WritePlugin("Skyrim.esm", true, false, (ActorId, new byte[] { 4, 3, 2, 1 }));
        files.WriteStrings("Skyrim", "Lydia");
        var archives = new BsaDiscoveryResult([], [], false)
        {
            MeshPlan = AssetSourcePlan.FromPaths([Path.GetDirectoryName(plugin.Path)!])
        };
        using var service = useAnalyzedIndex
            ? NpcBrowserService.TryCreateFromAnalyzedEsm(new ByteArrayMemoryAccessor(plugin.Bytes), plugin.Bytes.Length,
                EsmDescriptorScanner.Scan(plugin.Bytes).ScanResult, false, plugin.Path, archives,
                cancellationToken: TestContext.Current.CancellationToken)
            : NpcBrowserService.TryCreate(plugin.Bytes, false, plugin.Path, archives);

        Assert.NotNull(service);
        var actor = Assert.Single(service.GetNpcList(namedOnly: true));
        Assert.Equal(ActorId, actor.FormId);
        Assert.Equal("Lydia", actor.FullName);
        Assert.Equal("ActorEditor", actor.EditorId);
    }

    [Theory]
    [InlineData("missing-table")]
    [InlineData("unknown-id")]
    [InlineData("zero-id")]
    [InlineData("short-id")]
    [InlineData("trailing-id")]
    public void UnresolvedLocalizedNameIsAbsentInsteadOfRenderingIdBytes(string scenario)
    {
        using var files = new PluginFiles();
        byte[] full = scenario switch
        {
            "zero-id" => [0, 0, 0, 0],
            "short-id" => [4, 3, 2],
            "trailing-id" => [4, 3, 2, 1, 65],
            "unknown-id" => [5, 3, 2, 1],
            _ => [4, 3, 2, 1]
        };
        var plugin = files.WritePlugin("Skyrim.esm", true, false, (ActorId, full));
        if (scenario != "missing-table") files.WriteStrings("Skyrim", "Lydia");
        var scan = EsmDescriptorScanner.Scan(plugin.Bytes).ScanResult;
        var tables = LocalizedStringTables.TryLoad(plugin.Path);

        var index = NpcAppearanceIndexBuilder.Build(new ByteArrayMemoryAccessor(plugin.Bytes), plugin.Bytes.Length,
            scan.MainRecords, false, BethesdaGame.Skyrim,
            cancellationToken: TestContext.Current.CancellationToken, localizedStrings: tables);

        Assert.Null(index.Npcs[ActorId].FullName);
        Assert.Equal("ActorEditor", index.Npcs[ActorId].EditorId);
        var whole = NpcAppearanceIndexBuilder.Build(plugin.Bytes, false,
            cancellationToken: TestContext.Current.CancellationToken, localizedStrings: tables);
        Assert.Null(whole.Npcs[ActorId].FullName);
    }

    [Fact]
    public void SelectedOverrideResolvesTheSameStringIdInItsDeclaringPlugin()
    {
        using var files = new PluginFiles();
        byte[] full = [4, 3, 2, 1];
        var original = files.WritePlugin("Skyrim.esm", true, false, (ActorId, full), (0x801, full));
        var replacement = files.WritePlugin("Override.esp", true, false, (ActorId, full));
        files.WriteStrings("Skyrim", "Original name");
        files.WriteStrings("Override", "Replacement name");
        var (order, selected) = Select(original, replacement);

        var index = NpcAppearanceSelection.Build(order, selected, TestContext.Current.CancellationToken);

        Assert.Equal("Replacement name", index.Npcs[ActorId].FullName);
        Assert.Equal("Original name", index.Npcs[0x801].FullName);
        Assert.Equal(replacement.Path, index.Sources[ActorId].FilePath);
        Assert.Equal(original.Path, index.Sources[0x801].FilePath);
    }

    [Fact]
    public void WinningPluginWithoutTablesDoesNotBorrowTheMastersName()
    {
        using var files = new PluginFiles();
        byte[] full = [4, 3, 2, 1];
        var original = files.WritePlugin("Skyrim.esm", true, false, (ActorId, full));
        var replacement = files.WritePlugin("Override.esp", true, false, (ActorId, full));
        files.WriteStrings("Skyrim", "Must not leak from the losing record");
        var (order, selected) = Select(original, replacement);

        var index = NpcAppearanceSelection.Build(order, selected, TestContext.Current.CancellationToken);

        Assert.Null(index.Npcs[ActorId].FullName);
        Assert.Equal("ActorEditor", index.Npcs[ActorId].EditorId);
        Assert.Equal(replacement.Path, index.Sources[ActorId].FilePath);
    }

    [Fact]
    public void CanceledMappedIndexDoesNotReadHeaderOrPayload()
    {
        using var files = new PluginFiles();
        var plugin = files.WritePlugin("Skyrim.esm", true, false, (ActorId, new byte[] { 4, 3, 2, 1 }));
        var scan = EsmDescriptorScanner.Scan(plugin.Bytes).ScanResult;
        var accessor = new TrackingAccessor(plugin.Bytes);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() => NpcAppearanceIndexBuilder.Build(accessor,
            plugin.Bytes.Length, scan.MainRecords, false, BethesdaGame.Skyrim,
            cancellationToken: cancellation.Token));

        Assert.Empty(accessor.Reads);
    }

    [Fact]
    public void ShortHeaderReadDoesNotGuessThatLocalizedNamesAreInline()
    {
        using var files = new PluginFiles();
        var plugin = files.WritePlugin("Skyrim.esm", true, false, (ActorId, new byte[] { 4, 3, 2, 1 }));
        var scan = EsmDescriptorScanner.Scan(plugin.Bytes).ScanResult;
        var accessor = new TrackingAccessor(plugin.Bytes, shortHeader: true);

        Assert.Throws<InvalidDataException>(() => NpcAppearanceIndexBuilder.Build(accessor,
            plugin.Bytes.Length, scan.MainRecords, false, BethesdaGame.Skyrim,
            cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal((0L, 12), Assert.Single(accessor.Reads));
    }

    private static (PluginLoadOrder Order, LoadOrderRecordIndex Selected) Select(Plugin original, Plugin replacement)
    {
        var order = PluginLoadOrder.Create([original.Path, replacement.Path], false,
            path => path == replacement.Path ? ["Skyrim.esm"] : []);
        var versions = new List<LoadOrderRecordVersion>();
        foreach (var plugin in new[] { original, replacement })
        {
            var scan = EsmDescriptorScanner.Scan(plugin.Bytes).ScanResult;
            versions.AddRange(scan.MainRecords.Select(record => new LoadOrderRecordVersion(
                Path.GetFileName(plugin.Path), plugin.Path, record.FormId,
                order.Map(plugin.Path, record.FormId).LoadOrderFormId, "NPC_", "ActorEditor", 0, record.Offset)));
        }
        return (order, LoadOrderRecordIndex.Create(order, versions));
    }

    private sealed record Plugin(string Path, byte[] Bytes);

    private sealed class PluginFiles : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "bmt-actor-names-" + Guid.NewGuid().ToString("N"));

        internal PluginFiles() => Directory.CreateDirectory(_directory);

        internal Plugin WritePlugin(string name, bool localized, bool bigEndian, params (uint Id, byte[] Full)[] actors)
        {
            var hedr = new byte[12];
            if (bigEndian) BinaryPrimitives.WriteSingleBigEndian(hedr, 1.7f);
            else BinaryPrimitives.WriteSingleLittleEndian(hedr, 1.7f);
            var header = EsmTestRecordBuilder.BuildRecordBytes(0, "TES4", bigEndian, ("HEDR", hedr));
            if (bigEndian) BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(8), localized ? 0x81u : 1u);
            else BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(8), localized ? 0x81u : 1u);
            var bytes = header.Concat(actors.SelectMany(actor => EsmTestRecordBuilder.BuildRecordBytes(
                actor.Id, "NPC_", bigEndian, ("EDID", "ActorEditor\0"u8.ToArray()), ("FULL", actor.Full)))).ToArray();
            var path = Path.Combine(_directory, name);
            File.WriteAllBytes(path, bytes);
            return new Plugin(path, bytes);
        }

        internal void WriteStrings(string pluginBaseName, string value)
        {
            var text = Encoding.UTF8.GetBytes(value + '\0');
            var bytes = new byte[16 + text.Length];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, 1);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)text.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), StringId);
            // The single entry's data-section offset at byte 12 is the literal zero.
            text.CopyTo(bytes, 16);
            var directory = Path.Combine(_directory, "Strings");
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(Path.Combine(directory, pluginBaseName + "_English.STRINGS"), bytes);
        }

        public void Dispose() => Directory.Delete(_directory, recursive: true);
    }

    private sealed class TrackingAccessor(byte[] bytes, bool shortHeader = false) : IMemoryAccessor
    {
        private readonly ByteArrayMemoryAccessor _inner = new(bytes);
        internal List<(long Position, int Count)> Reads { get; } = [];

        public int ReadArray(long position, byte[] array, int offset, int count)
        {
            Reads.Add((position, count));
            if (shortHeader && position == 0 && count == 12) return 11;
            return _inner.ReadArray(position, array, offset, count);
        }
    }
}
