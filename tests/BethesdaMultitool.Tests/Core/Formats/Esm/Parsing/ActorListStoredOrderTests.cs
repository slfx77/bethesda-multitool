using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Games;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.EsmTestRecordBuilder;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     Every list on a Fallout 3 / New Vegas actor is read, shown and inspected in the order its master stores it,
///     on big-endian (Xbox 360, PS3) and little-endian masters alike. Measured 2026-11-16: the console masters store
///     most inventories, faction lists, spell lists and head parts in the reverse of the PC masters' order (not all:
///     423 of 2,830 New Vegas NPC inventories are identical), the two PC releases of New Vegas differ the same way on
///     81, and packages are never reversed. So there is no "PC order" to restore and no layer reorders a list.
/// </summary>
public sealed class ActorListStoredOrderTests
{
    private const uint Npc = 0x00012345;
    private static readonly uint[] ItemIds = [0x00000A01, 0x00000A02, 0x00000A03];
    private static readonly int[] ItemCounts = [1, 2, 3];
    private static readonly uint[] FactionIds = [0x00000F01, 0x00000F02];
    private static readonly uint[] PackageIds = [0x00000B01, 0x00000B02];
    private static readonly uint[] SpellIds = [0x00000C01, 0x00000C02];

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Parse_KeepsEveryListInStoredOrder(bool bigEndian)
    {
        var npc = Assert.Single(ParseNpc(bigEndian));

        Assert.Equal(ItemIds, npc.Inventory.Select(item => item.ItemFormId));
        Assert.Equal(ItemCounts, npc.Inventory.Select(item => item.Count));
        Assert.Equal(FactionIds, npc.Factions.Select(faction => faction.FactionFormId));
        Assert.Equal(PackageIds, npc.Packages);
        Assert.Equal(SpellIds, npc.Spells);
    }

    [Fact]
    public void RecordsView_ShowsTheParsedOrder()
    {
        var npc = new NpcRecord
        {
            FormId = Npc,
            Inventory = ItemIds.Select((id, i) => new InventoryItem(id, i + 1)).ToList(),
            Factions = FactionIds.Select(id => new FactionMembership(id, 0)).ToList(),
            Packages = PackageIds.ToList()
        };
        var resolver = new FormIdResolver(new Dictionary<uint, string>(), new Dictionary<uint, string>());

        var model = RecordDetailBuilders.BuildNpc(npc, resolver, BethesdaGame.FalloutNewVegas);

        Assert.Equal(ItemIds.Select(id => (uint?)id), LinkedIds(model, "Inventory"));
        Assert.Equal(FactionIds.Select(id => (uint?)id), LinkedIds(model, "Factions"));
        Assert.Equal(PackageIds.Select(id => (uint?)id), LinkedIds(model, "AI Packages"));
    }

    [Fact]
    public void ActorDetails_ListTheInventoryInStoredOrder()
    {
        var inspector = new ActorInspector(new RecordCollection
        {
            Game = BethesdaGame.FalloutNewVegas,
            Npcs =
            [
                new NpcRecord
                {
                    FormId = Npc,
                    Inventory = ItemIds.Select(id => new InventoryItem(id, 1)).ToList()
                }
            ]
        });

        var detail = inspector.Inspect(Npc, false, cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(detail);
        Assert.Equal(ItemIds, detail.Inventory.Where(row => row.Depth == 0).Select(row => row.ItemFormId));
    }

    private static List<NpcRecord> ParseNpc(bool bigEndian)
    {
        var subrecords = new List<(string sig, byte[] data)> { ("EDID", NullTermString("OrderTest")) };
        for (var i = 0; i < ItemIds.Length; i++)
        {
            subrecords.Add(("CNTO", Pair(ItemIds[i], i + 1, bigEndian)));
        }

        foreach (var faction in FactionIds)
        {
            var snam = new byte[8];
            Write(snam, 0, faction, bigEndian);
            subrecords.Add(("SNAM", snam));
        }

        foreach (var spell in SpellIds)
        {
            subrecords.Add(("SPLO", Word(spell, bigEndian)));
        }

        foreach (var package in PackageIds)
        {
            subrecords.Add(("PKID", Word(package, bigEndian)));
        }

        var bytes = BuildRecordBytes(Npc, "NPC_", bigEndian, subrecords.ToArray());
        var scan = MakeScanResult([new DetectedMainRecord("NPC_", (uint)(bytes.Length - 24), 0, Npc, 0, bigEndian)]);
        using var file = MemoryMappedFile.CreateNew(null, bytes.Length);
        using var accessor = file.CreateViewAccessor(0, bytes.Length);
        accessor.WriteArray(0, bytes, 0, bytes.Length);
        return new RecordParser(scan, accessor: accessor, fileSize: bytes.Length).ParseNpcs();
    }

    private static List<uint?> LinkedIds(RecordDetailModel model, string title)
    {
        var section = Assert.Single(model.Sections, s => s.Title == title);
        var entry = Assert.Single(section.Entries);
        Assert.NotNull(entry.Items);
        return entry.Items.Select(item => item.LinkedFormId).ToList();
    }

    private static byte[] Pair(uint formId, int count, bool bigEndian)
    {
        var data = new byte[8];
        Write(data, 0, formId, bigEndian);
        Write(data, 4, (uint)count, bigEndian);
        return data;
    }

    private static byte[] Word(uint value, bool bigEndian)
    {
        var data = new byte[4];
        Write(data, 0, value, bigEndian);
        return data;
    }

    private static void Write(byte[] data, int offset, uint value, bool bigEndian)
    {
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(offset), value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), value);
        }
    }
}
