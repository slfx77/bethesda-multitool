// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Authored equipment-slot chains through scanning, selection, source retirement and composed hand inputs.</summary>
public sealed class OriginalSkyrimEquipmentSlotTests
{
    [Theory]
    [InlineData(false, 0u)]
    [InlineData(false, 1u)]
    [InlineData(true, 0u)]
    [InlineData(true, 1u)]
    public void SelectedShieldInheritsLeftSlotAndRetainsEveryAddon(bool bigEndian, uint flags)
    {
        var index = Scan(bigEndian, Records(bigEndian, flags));
        var issues = new List<string>();
        var gear = SkyrimNpcSourceResolver.ResolveOutfit(index,
            new NpcScanEntry { RaceFormId = 3, DefaultOutfitFormId = 4 }, issues)!;
        Assert.Empty(issues);
        Assert.Equal(2, gear.Count);
        var proof = Assert.IsType<OriginalSkyrimEquipmentSlotResolution>(gear[0].SkyrimArmature!.EquipmentSlot);
        Assert.Same(proof, gear[1].SkyrimArmature!.EquipmentSlot);
        Assert.True(proof.IncludesLeftHand);
        Assert.Equal(8u, proof.EquipSlotFormId);
        Assert.Equal(9u, proof.LeftHandSlotFormId);
        Assert.Equal(new[] { "ARMO", "DOBJ", "EQUP", "EQUP" }, proof.Sources.Select(source => source.Signature));
        Assert.All(proof.Sources, source => Assert.Equal("MappedRecord", source.Status));
        var context = Assert.IsType<OriginalSkyrimPreviewContext>(Prepare(gear).Context);
        Assert.Equal(10, context.LeftHandType);
        Assert.Equal(1u, context.LeftHandArmorFormId);
        Assert.Equal(0, context.RightHandType);
        Assert.Equal(.25f, context.WeaponAdjustment);
        Assert.Equal(2, gear.Count); // Pose context must not remove any selected mesh.
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CompleteAbsentOrZeroEquipmentTypeHasNoAuthoredHand(bool explicitZero)
    {
        var records = Records(false).ToList();
        records[0] = Armor(false, explicitZero ? [("ETYP", U32(0))] : []);
        var proof = OriginalSkyrimEquipmentSlotResolver.Resolve(Scan(false, records.ToArray()), 1);
        Assert.False(proof.IncludesLeftHand);
        Assert.Null(proof.LeftHandSlotFormId);
        Assert.Equal(explicitZero ? 0u : (uint?)null, proof.EquipSlotFormId);
        Assert.Single(proof.Sources);
    }

    [Theory]
    [InlineData("duplicate-etyp")]
    [InlineData("short-etyp")]
    [InlineData("truncated-etyp")]
    [InlineData("duplicate-pnam")]
    [InlineData("short-pnam")]
    [InlineData("duplicate-lheq")]
    [InlineData("short-dnam")]
    [InlineData("default-tail")]
    public void MalformedOrDuplicateFieldCannotAcquireAHandAssignment(string defect)
    {
        var records = Records(false).ToList();
        switch (defect)
        {
            case "duplicate-etyp": records[0] = Armor(false, [("ETYP", U32(8)), ("ETYP", U32(8))]); break;
            case "short-etyp": records[0] = Armor(false, [("ETYP", new byte[3])]); break;
            case "truncated-etyp":
                records[0] = Armor(false, [("ETYP", U32(8)), ("ETYP", new byte[3])]);
                BinaryPrimitives.WriteUInt16LittleEndian(records[0].AsSpan(records[0].Length - 5), 4);
                break;
            case "duplicate-pnam": records[4] = Record(false, "EQUP", 8, ("PNAM", U32(9)), ("PNAM", U32(9)), ("DATA", U32(1))); break;
            case "short-pnam": records[4] = Record(false, "EQUP", 8, ("PNAM", new byte[3]), ("DATA", U32(1))); break;
            case "duplicate-lheq": records[3] = Record(false, "DOBJ", 7, ("DNAM", [.. U32(0x5145484C), .. U32(9), .. U32(0x5145484C), .. U32(9)])); break;
            case "short-dnam": records[3] = Record(false, "DOBJ", 7, ("DNAM", new byte[7])); break;
            case "default-tail":
                records[3] = [.. records[3], 0x44, 0x4e, 0x41];
                BinaryPrimitives.WriteUInt32LittleEndian(records[3].AsSpan(4), (uint)(records[3].Length - 24));
                break;
        }
        var index = Scan(false, records.ToArray());
        var proof = OriginalSkyrimEquipmentSlotResolver.Resolve(index, 1);
        Assert.Null(proof.IncludesLeftHand);
        Assert.NotNull(proof.Reason);
        Assert.Equal(0x200u, index.Armors[1].BipedFlags); // Geometry evidence is retained unchanged.
    }

    [Theory]
    [InlineData("missing-parent")]
    [InlineData("cycle")]
    [InlineData("duplicate-record")]
    [InlineData("missing-dobj")]
    [InlineData("multiple-dobj")]
    [InlineData("deleted-dobj")]
    public void UnavailableSourceChainsNeverFallBackToBipedShieldFlag(string defect)
    {
        var records = Records(false).ToList();
        switch (defect)
        {
            case "missing-parent": records.RemoveAt(5); break;
            case "cycle": records[5] = Record(false, "EQUP", 9, ("PNAM", U32(8)), ("DATA", U32(0))); break;
            case "duplicate-record": records.Add(records[4]); break;
            case "missing-dobj": records.RemoveAt(3); break;
            case "multiple-dobj": records.Add(Record(false, "DOBJ", 17, ("DNAM", [.. U32(0x5145484C), .. U32(9)]))); break;
            case "deleted-dobj": BinaryPrimitives.WriteUInt32LittleEndian(records[3].AsSpan(8), 0x20); break;
        }
        Assert.Null(OriginalSkyrimEquipmentSlotResolver.Resolve(Scan(false, records.ToArray()), 1).IncludesLeftHand);
    }

    [Fact]
    public void RebaseCarriesEverySlotReferenceAndMultipleSelectedArmorsRemainUnavailable()
    {
        var source = Scan(false, Records(false));
        var rebased = new NpcAppearanceIndex { Game = BethesdaGame.Skyrim };
        uint Map(uint id) => id + 0x01000000;
        NpcAppearanceSelection.Append(rebased, source, Map);
        foreach (var (id, owner) in source.StoredOwners)
            rebased.StoredOwners[Map(id)] = owner with { LoadOrderFormId = Map(id) };
        var proof = OriginalSkyrimEquipmentSlotResolver.Resolve(rebased, Map(1));
        Assert.True(proof.IncludesLeftHand);
        Assert.Equal(Map(8), proof.EquipSlotFormId);
        Assert.Equal(Map(9), proof.LeftHandSlotFormId);
        var issues = new List<string>();
        var gear = SkyrimNpcSourceResolver.ResolveOutfit(rebased,
            new NpcScanEntry { RaceFormId = Map(3), DefaultOutfitFormId = Map(4) }, issues)!;
        Assert.Empty(issues);
        var second = new EquippedItem { MeshPath = "meshes/other.nif", BipedFlags = 4,
            SkyrimArmature = gear[0].SkyrimArmature! with { ArmorFormId = Map(20), OwningArmorFlags = 4, Slots = 4 } };
        Assert.Contains("multiple left-hand", Prepare([.. gear, second]).UnavailableReason);
    }

    [Theory]
    [InlineData("valid")]
    [InlineData("malformed")]
    [InlineData("ambiguous")]
    [InlineData("deleted")]
    [InlineData("clamped-reference")]
    public void SelectedDefaultObjectOverrideWinsAndInvalidWinnerCannotUsePriorValue(string scenario)
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var master = Path.Combine(directory.Path, "Skyrim.esm");
        var patch = Path.Combine(directory.Path, "ShieldPatch.esp");
        File.WriteAllBytes(master, Plugin(Records(false), null));
        var payload = scenario == "malformed" ? new byte[7]
            : new byte[] { 0x4c, 0x48, 0x45, 0x51, 0x19, 0, 0, 0 };
        if (scenario == "clamped-reference") U32(0x02000800).CopyTo(payload, 4);
        var manager = Record(false, "DOBJ", 7, ("DNAM", payload));
        if (scenario == "deleted") BinaryPrimitives.WriteUInt32LittleEndian(manager.AsSpan(8), 0x20);
        var patchRecords = new List<byte[]> { manager,
            Record(false, "EQUP", scenario == "clamped-reference" ? 0x01000800u : 0x19u,
                ("PNAM", U32(9)), ("DATA", U32(0))) };
        if (scenario == "ambiguous") patchRecords.Add(manager);
        File.WriteAllBytes(patch, Plugin(patchRecords.ToArray(), "Skyrim.esm"));
        var order = PluginLoadOrder.Create([master, patch], false,
            path => path == master ? [] : ["Skyrim.esm"]);
        var selection = LoadOrderRecordIndex.Build(order, TestContext.Current.CancellationToken);
        var index = NpcAppearanceSelection.Build(order, selection, TestContext.Current.CancellationToken);
        File.Delete(master);
        File.Delete(patch); // Resolution uses detached values and provenance after the sources retire.
        var proof = OriginalSkyrimEquipmentSlotResolver.Resolve(index, 1);
        Assert.Equal(scenario == "valid" ? true : (bool?)null, proof.IncludesLeftHand);
        if (scenario is "ambiguous" or "deleted") Assert.True(index.HasUnresolvedDefaultObjects);
        else Assert.Equal(patch, Assert.Single(proof.Sources, owner => owner.Signature == "DOBJ").FilePath);
        if (scenario == "valid") Assert.Equal(0x19u, proof.LeftHandSlotFormId);
    }

    private static OriginalSkyrimPreviewContextResult Prepare(IReadOnlyList<EquippedItem> gear)
    {
        var plan = new NpcCompositionPlan { Appearance = new NpcAppearance { Game = BethesdaGame.Skyrim, Weight = 50 },
            Options = new NpcCompositionOptions(), Head = new NpcHeadCompositionPlan(), BodyEquipment = gear };
        return OriginalSkyrimPreviewContextPreparation.Prepare(plan, plan.OriginalSkyrimBiped!,
            new(.5f, false, null, [], [], "synthetic qualified setting"), TestContext.Current.CancellationToken);
    }

    private static byte[][] Records(bool be, uint flags = 1) =>
    [
        Armor(be, [("ETYP", U32(8, be))]),
        Record(be, "ARMA", 2, ("BOD2", U32(0x200, be)), ("RNAM", U32(3, be)),
            ("MOD2", EsmTestRecordBuilder.NullTermString("shield.nif")), ("DNAM", new byte[12])),
        Record(be, "OTFT", 4, ("INAM", U32(1, be))),
        Record(be, "DOBJ", 7, ("DNAM", [.. U32(0x5145484C, be), .. U32(9, be)])),
        Record(be, "EQUP", 8, ("PNAM", U32(9, be)), ("DATA", U32(flags, be))),
        Record(be, "EQUP", 9, ("DATA", U32(0, be))),
        Record(be, "ARMA", 12, ("BOD2", U32(0x200, be)), ("RNAM", U32(3, be)),
            ("MOD2", EsmTestRecordBuilder.NullTermString("shield-trim.nif")), ("DNAM", new byte[12]))
    ];

    private static byte[] Armor(bool be, (string, byte[])[] etyp) => Record(be, "ARMO", 1,
        [("BOD2", U32(0x200, be)), ("MODL", U32(2, be)), ("MODL", U32(12, be)), .. etyp]);

    private static NpcAppearanceIndex Scan(bool be, params byte[][] records)
    {
        var descriptors = new List<DetectedMainRecord>();
        var offset = 0;
        foreach (var record in records)
        {
            var signature = Encoding.ASCII.GetString(be ? record[..4].Reverse().ToArray() : record[..4]);
            uint Read(int at) => be ? BinaryPrimitives.ReadUInt32BigEndian(record.AsSpan(at)) : BinaryPrimitives.ReadUInt32LittleEndian(record.AsSpan(at));
            descriptors.Add(new(signature, Read(4), Read(8), Read(12), offset, be) { HeaderSize = 24 });
            offset += record.Length;
        }
        var bytes = records.SelectMany(record => record).ToArray();
        return NpcAppearanceIndexBuilder.Build(new ByteArrayMemoryAccessor(bytes), bytes.Length, descriptors, be,
            BethesdaGame.Skyrim, cancellationToken: TestContext.Current.CancellationToken, isLocalized: false);
    }

    private static byte[] Plugin(byte[][] records, string? master)
    {
        var hedr = new byte[12];
        BinaryPrimitives.WriteSingleLittleEndian(hedr, 1.7f);
        var header = master is null ? Record(false, "TES4", 0, ("HEDR", hedr))
            : Record(false, "TES4", 0, ("HEDR", hedr), ("MAST", EsmTestRecordBuilder.NullTermString(master)), ("DATA", new byte[8]));
        var result = new List<byte>(header);
        foreach (var recordsByType in records.GroupBy(record => Encoding.ASCII.GetString(record, 0, 4)))
        {
            var data = recordsByType.SelectMany(record => record).ToArray();
            var group = new byte[24];
            Encoding.ASCII.GetBytes("GRUP", group);
            BinaryPrimitives.WriteUInt32LittleEndian(group.AsSpan(4), (uint)(24 + data.Length));
            Encoding.ASCII.GetBytes(recordsByType.Key, group.AsSpan(8));
            result.AddRange(group); result.AddRange(data);
        }
        return result.ToArray();
    }

    private static byte[] Record(bool be, string type, uint id, params (string, byte[])[] fields) =>
        EsmTestRecordBuilder.BuildRecordBytes(id, type, be, fields);
    private static byte[] U32(uint value, bool be = false)
    {
        var bytes = new byte[4];
        if (be) BinaryPrimitives.WriteUInt32BigEndian(bytes, value); else BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }
}
