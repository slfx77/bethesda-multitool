using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.EsmTestRecordBuilder;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Exercises preview preparation through real semantic loading of tiny synthetic TES4 plugins.</summary>
public sealed class NpcPreviewInventorySourceTests
{
    private const uint ActorId = 0x800;
    private const uint OriginalWeaponId = 0xA00;

    [Fact]
    public void StandalonePreviewRetainsConcreteInventoryAndUsableAppearanceAfterSourceDisposal()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var path = Path.Combine(directory.Path, "Oblivion.esm");
        var header = Header();
        File.WriteAllBytes(path, [.. header,
            .. Group(20, "NPC_", Actor("StandaloneActor", 0x900)),
            .. Group(20, "LVLI", List(0x900, OriginalWeaponId, 0xA01)),
            .. Group(20, "WEAP", Weapon(OriginalWeaponId, "original"), Weapon(0xA01, "selected"))]);

        var prepared = NpcPreviewInventory.Load(Settings(path), TestContext.Current.CancellationToken);

        Assert.Null(prepared.Order);
        Assert.Equal(BethesdaGame.Oblivion, prepared.Resolver.Game);
        Assert.True(prepared.Generation.Complete);
        Assert.Empty(prepared.Generation.Notices);
        Assert.Equal(7u, prepared.Generation.Seed);
        Assert.Equal((ushort)5, prepared.Generation.Level);
        var item = Assert.Single(prepared.Generation.Items);
        Assert.Equal(0xA01u, item.ItemFormId);
        Assert.Equal(6, item.Count); // CNTO count 2 times the sole level-5 LVLO count 3.

        // Load has already disposed its semantic source; the returned resolver must own its parsed data.
        var appearance = Assert.IsType<NpcAppearance>(prepared.Resolver.ResolveHeadOnly(
            ActorId, "Oblivion.esm", 5, prepared.Generation));
        Assert.Equal("StandaloneActor", appearance.EditorId);
        Assert.Equal(0xA01u, appearance.WeaponVisual?.WeaponFormId);
        Assert.Equal(WeaponVisualSourceKind.GeneratedPreviewInventory, appearance.WeaponVisual?.SourceKind);
        Assert.Null(appearance.WeaponVisual?.LeveledListTrace);
        var owner = Assert.IsType<AssetRecordOwner>(Assert.Single(
            appearance.AssetUses.Nodes, node => node.Component == "actor").Owner);
        Assert.Equal(Path.GetFullPath(path), owner.FilePath);
        Assert.Equal("Oblivion.esm", owner.Plugin);
        Assert.Equal(ActorId, owner.FileLocalFormId);
        Assert.Equal((long)header.Length + 20, owner.RecordOffset);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SelectedNpcOverrideReplacesOrClearsInventoryWithoutEarlierSourceFallback(bool clearInventory)
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        // Explicit selected-source loading currently supports FO3/FNV, not schema-primary Oblivion.
        var master = Path.Combine(directory.Path, "Fallout3.esm");
        var unrelated = Path.Combine(directory.Path, "Unrelated.esm");
        var patch = Path.Combine(directory.Path, "Actors.esp");
        File.WriteAllBytes(master, [.. Header(fallout3: true),
            .. Group(24, "NPC_", Actor("OriginalActor", OriginalWeaponId, fallout3: true)),
            .. Group(24, "WEAP", Weapon(OriginalWeaponId, "original", fallout3: true))]);
        File.WriteAllBytes(unrelated, Header(fallout3: true));
        var patchHeader = Header("Fallout3.esm", fallout3: true);
        File.WriteAllBytes(patch, [.. patchHeader,
            .. Group(24, "NPC_", Actor("SelectedActor", clearInventory ? null : 0x01000900u, fallout3: true)),
            .. Group(24, "LVLI", List(0x01000900, OriginalWeaponId, 0x01000A01, fallout3: true)),
            .. Group(24, "WEAP", Weapon(0x01000A01, "selected", fallout3: true))]);

        var prepared = NpcPreviewInventory.Load(Settings(patch, [master, unrelated]),
            TestContext.Current.CancellationToken);

        Assert.NotNull(prepared.Order);
        Assert.Equal(BethesdaGame.Fallout3, prepared.Resolver.Game);
        Assert.True(prepared.Generation.Complete);
        Assert.Empty(prepared.Generation.Notices);
        var source = Assert.Contains(ActorId, prepared.Resolver.Sources);
        Assert.Equal("Actors.esp", source.Plugin);
        Assert.Equal(Path.GetFullPath(patch), source.FilePath);
        Assert.Equal(ActorId, source.FileLocalFormId);
        Assert.Equal((long)patchHeader.Length + 24, source.Offset);
        var appearance = Assert.IsType<NpcAppearance>(prepared.Resolver.ResolveHeadOnly(
            ActorId, "Fallout3.esm", 5, prepared.Generation));
        Assert.Equal("SelectedActor", appearance.EditorId);
        Assert.Equal(ActorId, appearance.NpcFormId);

        if (clearInventory)
        {
            Assert.Empty(prepared.Generation.Items);
            Assert.False(appearance.WeaponVisual?.IsVisible);
            Assert.Null(appearance.EquippedItems);
        }
        else
        {
            var item = Assert.Single(prepared.Generation.Items);
            // Actors.esp's own file-local slot 1 becomes slot 2 after the unrelated loaded master.
            Assert.Equal(0x02000A01u, item.ItemFormId);
            Assert.Equal(6, item.Count);
            Assert.Equal(0x02000A01u, appearance.WeaponVisual?.WeaponFormId);
            Assert.Equal(WeaponVisualSourceKind.GeneratedPreviewInventory, appearance.WeaponVisual?.SourceKind);
            Assert.Null(appearance.WeaponVisual?.LeveledListTrace);
            Assert.Equal("Actors.esp", prepared.Resolver.Sources[0x02000A01].Plugin);
        }
    }

    private static NpcRenderSettings Settings(string path, string[]? loadOrder = null) => new()
    {
        EsmPath = path, LoadOrder = loadOrder, MeshesBsaPath = "unused-meshes.bsa", OutputDir = "unused-output",
        NpcFilters = ["0x00000800"], PreviewPlayerLevel = 5, InventorySeed = 7
    };

    private static byte[] Header(string? master = null, bool fallout3 = false)
    {
        var hedr = new byte[12];
        BinaryPrimitives.WriteSingleLittleEndian(hedr, fallout3 ? 0.94f : 1.0f);
        BinaryPrimitives.WriteUInt32LittleEndian(hedr.AsSpan(8), 0xB00);
        return master is null ? Record(fallout3, "TES4", 0, ("HEDR", hedr))
            : Record(fallout3, "TES4", 0, ("HEDR", hedr), ("MAST", NullTermString(master)), ("DATA", new byte[8]));
    }

    private static byte[] Actor(string editorId, uint? item, bool fallout3 = false)
    {
        var fields = new List<(string, byte[])>
        {
            ("EDID", NullTermString(editorId)), ("FULL", NullTermString(editorId)),
            ("ACBS", new byte[fallout3 ? 24 : 16])
        };
        if (item is { } id)
        {
            var inventory = new byte[8];
            BinaryPrimitives.WriteUInt32LittleEndian(inventory, id);
            BinaryPrimitives.WriteInt32LittleEndian(inventory.AsSpan(4), 2);
            fields.Add(("CNTO", inventory));
        }
        return Record(fallout3, "NPC_", ActorId, fields.ToArray());
    }

    private static byte[] List(uint id, uint earlierWeapon, uint selectedWeapon, bool fallout3 = false)
    {
        var earlier = new byte[12];
        BinaryPrimitives.WriteUInt16LittleEndian(earlier, 1);
        BinaryPrimitives.WriteUInt32LittleEndian(earlier.AsSpan(4), earlierWeapon);
        BinaryPrimitives.WriteUInt16LittleEndian(earlier.AsSpan(8), 1);
        var selected = new byte[12];
        BinaryPrimitives.WriteUInt16LittleEndian(selected, 5);
        BinaryPrimitives.WriteUInt32LittleEndian(selected.AsSpan(4), selectedWeapon);
        BinaryPrimitives.WriteUInt16LittleEndian(selected.AsSpan(8), 3);
        return Record(fallout3, "LVLI", id, ("LVLD", [0]), ("LVLF", [0]), ("LVLO", earlier), ("LVLO", selected));
    }

    private static byte[] Weapon(uint id, string name, bool fallout3 = false)
    {
        var data = new byte[fallout3 ? 15 : 30];
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(fallout3 ? 8 : 4), 1f);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(fallout3 ? 0 : 20), 100);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(fallout3 ? 12 : 28), 17);
        return Record(fallout3, "WEAP", id, ("EDID", NullTermString(name)),
            ("MODL", NullTermString($@"weapons\{name}.nif")), ("DATA", data));
    }

    /// <summary>Reuses the shared subrecord builder with each game's original record header size.</summary>
    private static byte[] Record(bool fallout3, string signature, uint id, params (string sig, byte[] data)[] fields)
    {
        var record = BuildRecordWithSubrecordsLE(signature, id, fields);
        return fallout3 ? record : [.. record[..20], .. record[24..]];
    }

    private static byte[] Group(int headerSize, string signature, params byte[][] records)
    {
        var header = new byte[headerSize];
        Encoding.ASCII.GetBytes("GRUP", header);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), (uint)(headerSize + records.Sum(record => record.Length)));
        Encoding.ASCII.GetBytes(signature, header.AsSpan(8));
        return [.. header, .. records.SelectMany(record => record)];
    }
}
