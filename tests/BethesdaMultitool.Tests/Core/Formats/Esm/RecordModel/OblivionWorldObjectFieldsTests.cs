using System.Buffers.Binary;
using System.Reflection;
using System.Text;
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.CLI.Show;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     Default-suite cases for the Oblivion view of the six placeable object types (OB-WORLDOBJ-SHOW, 2026-11-18;
///     <see cref="OblivionWorldObjectFields" />). Every case builds the view from synthetic subrecords, most of them
///     the stored bytes of a record of the Steam master (TestOutput/matrix-plan-20261116/OB-WORLDOBJ-SHOW/measure/
///     picks-steam.txt), and writes every expected row out literally. Where the record stores the same value in two
///     neighboring fields (a torch's Value and Weight are both 0, a tree's billboard Width and Height both 1500), the
///     fixture changes one of them and says so, so that a swapped pair of offsets fails. The near miss of each case is
///     the reading the typed route gave the same record before (New Vegas's door flag names, the "Duration" row),
///     asserted only as "not that", never by its exact wording; the routing cases show that every other game, type
///     and an unreadable record keep the typed route.
/// </summary>
public sealed class OblivionWorldObjectFieldsTests
{
    private const uint Gate = 0x0005A01A;
    private const uint GateScript = 0x0005A016;
    private const uint GateOpen = 0x00014EB5;
    private const uint GateClose = 0x00014EB6;
    private const uint GateLoop = 0x000912BB;
    private const uint CaveEntrance = 0x000519F1;
    private const uint Torch = 0x0002CF9F;
    private const uint TorchSound = 0x00097FC9;
    private const uint FireLight = 0x000C5562;
    private const uint Deodar = 0x00022C53;
    private const uint Bush = 0x0001F392;
    private const uint SigilStone = 0x000C89BA;
    private const uint SigilScript = 0x000BF02E;
    private const uint SigilSound = 0x0018D89B;
    private const uint Throne = 0x000C5535;
    private const uint ThroneScript = 0x000C5534;
    private const uint GreyClaw = 0x000C0840;

    private static readonly string[] GateDestinations =
    [
        "0x0003F551|0x0003F551|0003F551", "0x0004A99F|0x0004A99F|0004A99F", "0x0002C5E4|0x0002C5E4|0002C5E4",
        "0x00099C15|0x00099C15|00099C15"
    ];

    private static readonly uint[] CaveDestinations =
    [
        0x0005203C, 0x00051892, 0x000A36E1, 0x000A3C5C, 0x000A4C5E, 0x000A5792, 0x000A5791, 0x00051893, 0x0005203E,
        0x0009A99C, 0x0009A99B, 0x00099D8E, 0x00099D8D, 0x00099D8C
    ];

    private static readonly string[] DeodarSeeds =
    [
        "[0]|293247|", "[1]|387418|", "[2]|552389|", "[3]|588007|", "[4]|713028|", "[5]|723835|", "[6]|773253|"
    ];

    private static readonly string[] BushSeeds = ["[0]|985926|"];

    private static readonly Dictionary<string, RecordDef> NoDefinitions = new(StringComparer.Ordinal);

    private static readonly uint[] RebasedDestination = [0x02000900u];

    // Rows of the typed (New Vegas) records and renderers that no field of these six Oblivion layouts backs.
    private static readonly string[] TypedOnlyRows =
        ["Duration", "Markers", "Activ Sound", "Radio", "Water Type", "Falloff", "Bounds", "Model Filename"];

    private static readonly string[] GateIdentity = ["Form ID", "Editor ID", "Name"];

    private static readonly string[] StaticIdentity = ["Form ID", "Editor ID"];

    private static readonly Type[] TypedWorldObjectRenderers =
    [
        typeof(DoorShowRenderer), typeof(LightShowRenderer), typeof(FurnitureShowRenderer),
        typeof(ActivatorShowRenderer), typeof(StaticShowRenderer)
    ];

    [Fact]
    public void Door_OblivionGate_NamesItsFlags_AndListsItsDestinations()
    {
        var model = Build("DOOR", Gate, "MS94OblivionGate", "Oblivion Gate", GateSubrecords());

        Assert.Equal(GateIdentity, Labels(model, "Identity"));
        Assert.Equal("0x0005A01A", Row(model, "Identity", "Form ID"));
        Assert.Equal("Oblivion Gate", Row(model, "Identity", "Name"));
        Assert.Equal("0x01 (Oblivion Gate)", Row(model, "Door", "Flags"));
        Assert.Equal("Oblivion Gate", Entry(model, "Door", "Flags")?.CodeMeaning);
        Assert.Equal("0x01", Entry(model, "Door", "Flags")?.CodeText);
        Assert.Equal(GateDestinations, Items(model, "Random Teleport Destinations"));
        // Four different sounds and a script: a swapped pair of signatures fails.
        Assert.Equal(GateScript, Entry(model, "References", "Script")?.LinkedFormId);
        Assert.Equal(GateOpen, Entry(model, "References", "Open Sound")?.LinkedFormId);
        Assert.Equal(GateClose, Entry(model, "References", "Close Sound")?.LinkedFormId);
        Assert.Equal(GateLoop, Entry(model, "References", "Loop Sound")?.LinkedFormId);
        Assert.Equal(@"Oblivion\Gate\OblivionArchGate01.NIF", Row(model, "Presentation", "Model"));
        Assert.Equal("4918.8677", Row(model, "Presentation", "Bound Radius"));
        Assert.Equal("12", Row(model, "Presentation", "Textures"));
        Assert.All(TypedOnlyRows, label => Assert.Null(AnyEntry(model, label)));

        // The Records panel: the flag's name up front, the stored byte under Advanced.
        var panel = RecordDetailPropertyAdapter.Convert(model);
        Assert.Equal("Oblivion Gate", PanelValue(panel, "Door", "Flags", advanced: false));
        Assert.Equal("0x01", PanelValue(panel, "Door", "Flags", advanced: true));

        // Near miss: the panel's typed route read bit 0 by New Vegas's door flags, which do not say Oblivion Gate.
        Assert.NotEqual(FlagRegistry.DecodeFlagNamesWithHex(1, FlagRegistry.DoorFlags),
            PanelValue(panel, "Door", "Flags", advanced: false));
    }

    [Theory]
    [InlineData(0x00, "0x00", null)]
    [InlineData(0x02, "0x02 (Automatic Door)", "Automatic Door")]
    [InlineData(0x04, "0x04 (Hidden)", "Hidden")]
    [InlineData(0x0C, "0x0C (Hidden, Minimal Use)", "Hidden, Minimal Use")]
    [InlineData(0x11, "0x11 (Oblivion Gate, 0x10)", "Oblivion Gate, 0x10")]
    public void Door_Flags_ByXEditsOblivionNames(int flags, string expected, string? meaning)
    {
        var model = Build("DOOR", Gate, "Door", null,
            [Sub("EDID", Text("Door")), Sub("FNAM", U8((byte)flags))]);

        Assert.Equal(expected, Row(model, "Door", "Flags"));
        Assert.Equal(meaning, Entry(model, "Door", "Flags")?.CodeMeaning);
        Assert.Equal("(none)", Row(model, "Identity", "Name"));
        // A door with no TNAM has no destinations section.
        Assert.DoesNotContain(model.Sections, section => section.Title == "Random Teleport Destinations");
    }

    [Fact]
    public void Door_CaveEntrance_ListsItsFourteenCellsInStoredOrder()
    {
        var subrecords = new List<RawSubrecord>
        {
            Sub("EDID", Text("OblivionRDCaveEndEntrance")), Sub("FULL", Text("Oblivion Cave")),
            Sub("MODL", Text(@"Oblivion\Caves\OBCavedoorway.NIF")), Sub("MODB", Hex("86 B2 31 43")),
            Sub("MODT", new byte[96]), Sub("SNAM", Hex("2C 2C 09 00")), Sub("ANAM", Hex("2D 2C 09 00")),
            Sub("FNAM", U8(0))
        };
        subrecords.AddRange(CaveDestinations.Select(cell => Sub("TNAM", U32(cell))));

        var model = Build("DOOR", CaveEntrance, "OblivionRDCaveEndEntrance", "Oblivion Cave", subrecords);

        Assert.Equal(CaveDestinations, LinkedItems(model, "Random Teleport Destinations"));
        Assert.Equal("0x00", Row(model, "Door", "Flags"));
        Assert.Null(Entry(model, "Door", "Flags")?.CodeMeaning);
        Assert.Equal(0x00092C2Cu, Entry(model, "References", "Open Sound")?.LinkedFormId);
        Assert.Equal(0x00092C2Du, Entry(model, "References", "Close Sound")?.LinkedFormId);
        Assert.Null(Entry(model, "References", "Script"));
        Assert.Null(Entry(model, "References", "Loop Sound"));
        Assert.Equal("177.69736", Row(model, "Presentation", "Bound Radius"));
        Assert.Equal("4", Row(model, "Presentation", "Textures"));
    }

    [Fact]
    public void Light_CarriedTorch_ReadsEveryDataField()
    {
        // Torch02's stored subrecords, except Value 25, Weight 1.5 and Fade 0.75 (it stores 0, 0 and 1.0): neighbors
        // with one value each would hide a swapped pair.
        var model = Build("LIGH", Torch, "Torch02", "Torch",
        [
            Sub("EDID", Text("Torch02")), Sub("MODL", Text(@"Lights\Torch02.NIF")), Sub("MODB", Hex("85 EC 48 42")),
            Sub("MODT", new byte[72]), Sub("FULL", Text("Torch")), Sub("ICON", Text(@"Lights\IconTorch02.dds")),
            Sub("DATA", Hex("E8 03 00 00 00 03 00 00 B8 7B 45 00 3B 00 00 00 01 00 00 00 00 00 80 3F 19 00 00 00 " +
                            "00 00 C0 3F")),
            Sub("FNAM", Hex("00 00 40 3F")), Sub("SNAM", Hex("C9 7F 09 00"))
        ]);

        Assert.Equal("Torch", Row(model, "Identity", "Name"));
        Assert.Equal("1000", Row(model, "Light", "Time"));
        Assert.Equal("768", Row(model, "Light", "Radius"));
        Assert.Equal("#B87B45 (184, 123, 69)", Row(model, "Light", "Color"));
        Assert.Null(Entry(model, "Light", "Unused"));
        Assert.Equal("0x0000003B (Dynamic, Can be Carried, Flicker, Unused, Off By Default)",
            Row(model, "Light", "Flags"));
        Assert.Equal("Dynamic, Can be Carried, Flicker, Unused, Off By Default",
            Entry(model, "Light", "Flags")?.CodeMeaning);
        Assert.Equal("0x0000003B", Entry(model, "Light", "Flags")?.CodeText);
        // The stored bits 0x00000001 of a float: the smallest float, as stored, not a rounded "0.00".
        Assert.Equal("1E-45", Row(model, "Light", "Falloff Exponent"));
        Assert.Equal("1.0", Row(model, "Light", "FOV"));
        Assert.Equal("25", Row(model, "Light", "Value"));
        Assert.Equal("1.5", Row(model, "Light", "Weight"));
        Assert.Equal("0.75", Row(model, "Light", "Fade Value"));
        Assert.Equal(TorchSound, Entry(model, "References", "Sound")?.LinkedFormId);
        Assert.Null(Entry(model, "References", "Script"));
        Assert.Equal(@"Lights\Torch02.NIF", Row(model, "Presentation", "Model"));
        Assert.Equal("50.230976", Row(model, "Presentation", "Bound Radius"));
        Assert.Equal("3", Row(model, "Presentation", "Textures"));
        Assert.Equal(@"Lights\IconTorch02.dds", Row(model, "Presentation", "Icon Filename"));
        // Near miss: `show` printed the Time as a "Duration" in seconds; no such row is built.
        Assert.All(TypedOnlyRows, label => Assert.Null(AnyEntry(model, label)));
    }

    [Fact]
    public void Light_TwentyFourByteData_HasNoValueOrWeight()
    {
        var model = Build("LIGH", FireLight, "FireLight02", null,
        [
            Sub("EDID", Text("FireLight02")),
            Sub("DATA", Hex("FF FF FF FF 90 01 00 00 FF 80 00 00 18 00 00 00 00 00 00 00 00 00 00 00")),
            Sub("FNAM", Hex("00 00 80 3F"))
        ]);

        Assert.Equal("-1", Row(model, "Light", "Time"));
        Assert.Equal("400", Row(model, "Light", "Radius"));
        Assert.Equal("#FF8000 (255, 128, 0)", Row(model, "Light", "Color"));
        Assert.Equal("0x00000018 (Flicker, Unused)", Row(model, "Light", "Flags"));
        Assert.Equal("0.0", Row(model, "Light", "Falloff Exponent"));
        Assert.Equal("0.0", Row(model, "Light", "FOV"));
        Assert.Null(Entry(model, "Light", "Value"));
        Assert.Null(Entry(model, "Light", "Weight"));
        Assert.Equal("1.0", Row(model, "Light", "Fade Value"));
        Assert.Equal("(none)", Row(model, "Identity", "Name"));
        Assert.DoesNotContain(model.Sections, section => section.Title is "References" or "Presentation");
    }

    [Theory]
    [InlineData(0x00000600u, "0x00000600 (Spot Light, Spot Shadow)")]
    [InlineData(0x000001C0u, "0x000001C0 (Flicker Slow, Pulse, Pulse Slow)")]
    [InlineData(0x00000824u, "0x00000824 (Negative, Off By Default, 0x00000800)")]
    [InlineData(0x00000000u, "0x00000000")]
    public void Light_Flags_ByXEditsOblivionNames(uint flags, string expected)
    {
        var data = new byte[24];
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(12), flags);
        var model = Build("LIGH", FireLight, "Light", null, [Sub("DATA", data)]);

        Assert.Equal(expected, Row(model, "Light", "Flags"));
    }

    [Fact]
    public void Light_ColorUnusedByte_IsShownOnlyWhenNotZero()
    {
        var data = Hex("FF FF FF FF 90 01 00 00 FF 80 00 07 18 00 00 00 00 00 00 00 00 00 00 00");
        var model = Build("LIGH", FireLight, "Light", null, [Sub("DATA", data)]);

        Assert.Equal("#FF8000 (255, 128, 0)", Row(model, "Light", "Color"));
        Assert.Equal("7", Row(model, "Light", "Unused"));
    }

    [Fact]
    public void Tree_Deodar_ListsEverySeed_AndItsTreeData()
    {
        // TreeDeodar's stored subrecords, except Height 1200 (it stores Width and Height 1500).
        var model = Build("TREE", Deodar, "TreeDeodar", null,
        [
            Sub("EDID", Text("TreeDeodar")), Sub("MODL", Text(@"\TreeDeodar.spt")), Sub("MODB", Hex("20 55 E2 44")),
            Sub("MODT", new byte[48]), Sub("ICON", Text("TreeDeodarLeaves.dds")),
            Sub("SNAM", Hex("7F 79 04 00 5A E9 05 00 C5 6D 08 00 E7 F8 08 00 44 E1 0A 00 7B 0B 0B 00 85 CC 0B 00")),
            Sub("CNAM", Hex("00 00 20 40 00 00 A0 40 00 00 AA 42 00 00 00 3F 33 33 33 3F 7C 01 00 00 00 00 80 3F " +
                            "9A 99 99 3F")),
            Sub("BNAM", Hex("00 80 BB 44 00 00 96 44"))
        ]);

        Assert.Equal(StaticIdentity, Labels(model, "Identity"));
        Assert.Equal(@"\TreeDeodar.spt", Row(model, "Presentation", "Model"));
        Assert.Equal("1810.6602", Row(model, "Presentation", "Bound Radius"));
        Assert.Equal("2", Row(model, "Presentation", "Textures"));
        Assert.Equal("TreeDeodarLeaves.dds", Row(model, "Presentation", "Leaf Texture"));
        // All seven seeds of the one SNAM subrecord (the schema decoder reads its first u32 only).
        Assert.Equal(DeodarSeeds, Items(model, "SpeedTree Seeds"));
        Assert.Equal("2.5", Row(model, "Tree Data", "Leaf Curvature"));
        Assert.Equal("5.0", Row(model, "Tree Data", "Minimum Leaf Angle"));
        Assert.Equal("85.0", Row(model, "Tree Data", "Maximum Leaf Angle"));
        Assert.Equal("0.5", Row(model, "Tree Data", "Branch Dimming Value"));
        Assert.Equal("0.7", Row(model, "Tree Data", "Leaf Dimming Value"));
        Assert.Equal("380", Row(model, "Tree Data", "Shadow Radius"));
        Assert.Equal("1.0", Row(model, "Tree Data", "Rock Speed"));
        Assert.Equal("1.2", Row(model, "Tree Data", "Rustle Speed"));
        Assert.Equal("1500.0", Row(model, "Billboard Dimensions", "Width"));
        Assert.Equal("1200.0", Row(model, "Billboard Dimensions", "Height"));
    }

    [Fact]
    public void Tree_ShadowRadius_PrintsTheStoredInteger()
    {
        // Mbush16 (Steam only) stores 0xCDCDCDC0, xEdit's default, as its Shadow Radius, and one seed.
        var model = Build("TREE", Bush, "Mbush16", null,
        [
            Sub("EDID", Text("Mbush16")), Sub("MODL", Text(@"\Dbush16.spt")), Sub("MODB", Hex("9C F5 A2 43")),
            Sub("ICON", Text("MShrubLeaves02.dds")), Sub("SNAM", Hex("46 0B 0F 00")),
            Sub("CNAM", Hex("00 00 20 40 00 00 A0 40 00 00 AA 42 00 00 00 3F 33 33 33 3F C0 CD CD CD 00 00 80 3F " +
                            "00 00 80 3F")),
            Sub("BNAM", Hex("00 00 87 43 00 00 87 43"))
        ]);

        Assert.Equal("-842150464", Row(model, "Tree Data", "Shadow Radius"));
        Assert.Equal(BushSeeds, Items(model, "SpeedTree Seeds"));
        Assert.Null(Entry(model, "Presentation", "Textures"));
        Assert.Equal("270.0", Row(model, "Billboard Dimensions", "Width"));
    }

    [Theory]
    [InlineData("02 00 00 80", "0x80000002", "Marker 1, Sleeping")]
    [InlineData("A0 00 00 40", "0x400000A0", "Marker 5, Marker 7, Sitting")]
    [InlineData("00 00 00 61", "0x61000000", "bit 24, bit 29, Sitting")]
    [InlineData("01 00 00 40", "0x40000001", "Marker 0, Sitting")]
    [InlineData("00 00 00 00", "0x00000000", "None")]
    public void Furniture_MarkerFlags_AreTheSetMarkersAndBits(string stored, string hex, string meaning)
    {
        ArgumentNullException.ThrowIfNull(stored);
        var model = Build("FURN", Throne, "MankarCamoransThrone", "Mankar Camoran's Throne",
        [
            Sub("EDID", Text("MankarCamoransThrone")), Sub("FULL", Text("Mankar Camoran's Throne")),
            Sub("MODL", Text(@"Dungeons\AyleidRuins\Interior\CameronsParadise\CPThrone01.NIF")),
            Sub("MODB", Hex("16 03 D5 42")), Sub("MODT", new byte[72]), Sub("SCRI", Hex("34 55 0C 00")),
            Sub("MNAM", Hex(stored))
        ]);

        // xEdit names no bit of the four bytes (RECORDS-POLISH-1): a little-endian u32 whose bits 0 to 23 are read as
        // the markers they select (xEdit's Skyrim layout of the field) and higher bits by number; zero reads "None"
        // beside its hex. Near miss: the stored bytes with no meaning ("02 00 00 80", before), the bytes read
        // big-endian, or a zero value as the hex alone.
        Assert.Equal($"{hex} ({meaning})", Row(model, "Furniture", "Marker Flags"));
        Assert.Equal(meaning, Entry(model, "Furniture", "Marker Flags")?.CodeMeaning);
        Assert.Equal(hex, Entry(model, "Furniture", "Marker Flags")?.CodeText);
        Assert.Equal(ThroneScript, Entry(model, "References", "Script")?.LinkedFormId);
        Assert.Equal("Mankar Camoran's Throne", Row(model, "Identity", "Name"));
        Assert.Equal("106.50603", Row(model, "Presentation", "Bound Radius"));
        Assert.Equal("3", Row(model, "Presentation", "Textures"));
    }

    [Fact]
    public void Activator_SigilStone_ReadsItsScriptAndSound()
    {
        var model = Build("ACTI", SigilStone, "SigilSigilStoneRDCitadel01", "Sigil Stone",
        [
            Sub("EDID", Text("SigilSigilStoneRDCitadel01")), Sub("FULL", Text("Sigil Stone")),
            Sub("MODL", Text(@"Oblivion\Sigil\SigilStone01.NIF")), Sub("MODB", Hex("8B 8C AC 42")),
            Sub("MODT", new byte[192]), Sub("SCRI", Hex("2E F0 0B 00")), Sub("SNAM", Hex("9B D8 18 00"))
        ]);

        Assert.Equal("Sigil Stone", Row(model, "Identity", "Name"));
        Assert.Equal(SigilScript, Entry(model, "References", "Script")?.LinkedFormId);
        Assert.Equal(SigilSound, Entry(model, "References", "Sound")?.LinkedFormId);
        Assert.Equal("86.2745", Row(model, "Presentation", "Bound Radius"));
        Assert.Equal("8", Row(model, "Presentation", "Textures"));
        Assert.All(TypedOnlyRows, label => Assert.Null(AnyEntry(model, label)));
    }

    [Fact]
    public void Static_ShowsItsModelOnly_AndAStoredZeroReference()
    {
        var model = Build("STAT", GreyClaw, "GreyClawSingleDUPLICATE000", null,
        [
            Sub("EDID", Text("GreyClawSingleDUPLICATE000")),
            Sub("MODL", Text(@"Oblivion\Clutter\Blades\GreyClawSingle.NIF")), Sub("MODB", Hex("47 E6 5B 43")),
            Sub("MODT", new byte[72])
        ]);

        Assert.Equal(StaticIdentity, Labels(model, "Identity"));
        Assert.Equal("219.89952", Row(model, "Presentation", "Bound Radius"));
        Assert.Equal("3", Row(model, "Presentation", "Textures"));
        Assert.Equal(2, model.Sections.Count);

        // An Editor ID alone (ARVinehangUbig) leaves the identity; a MODT of no whole entry says its size; a stored
        // FormID of 0 reads "(none)" (no record of either master stores one: measure/steam-census.txt).
        var bare = Build("STAT", 0x0002E8F8, "ARVinehangUbig", null, [Sub("EDID", Text("ARVinehangUbig"))]);
        Assert.Single(bare.Sections);
        var odd = Build("STAT", GreyClaw, "S", null, [Sub("MODT", new byte[25])]);
        Assert.Equal("25 bytes", Row(odd, "Presentation", "Textures"));
        var zero = Build("ACTI", SigilStone, "A", null, [Sub("SCRI", U32(0))]);
        Assert.Equal("(none)", Row(zero, "References", "Script"));
        Assert.Null(Entry(zero, "References", "Script")?.LinkedFormId);
    }

    [Fact]
    public void Lookup_TakesOblivionsSixTypesOnly_AndFallsBackWithoutStoredBytes()
    {
        var records = OblivionDoorRecords(BethesdaGame.Oblivion);

        Assert.True(OblivionWorldObjectFields.TryBuildForLookup(records, FormIdResolver.Empty, Gate, null,
            out var byFormId, ReadGate));
        Assert.Equal("0x01 (Oblivion Gate)", Row(byFormId!, "Door", "Flags"));
        Assert.True(OblivionWorldObjectFields.TryBuildForLookup(records, FormIdResolver.Empty, null,
            "ms94oblivionGATE", out var byEditorId, ReadGate));
        Assert.Equal("DOOR", byEditorId!.RecordSignature);

        // The panel lists the typed record: it reaches the same view through the schema record of its FormID.
        Assert.True(OblivionWorldObjectFields.TryBuildForRecord(records.Doors[0], records, FormIdResolver.Empty,
            out var byTypedRow, ReadGate));
        Assert.Equal(GateDestinations, Items(byTypedRow!, "Random Teleport Destinations"));

        // Near misses: another game, another type, a record without stored bytes and a big-endian record keep the
        // typed route.
        var newVegas = OblivionDoorRecords(BethesdaGame.FalloutNewVegas);
        Assert.False(OblivionWorldObjectFields.TryBuildForLookup(newVegas, FormIdResolver.Empty, Gate, null, out _,
            ReadGate));
        Assert.False(OblivionWorldObjectFields.TryBuildForRecord(newVegas.Doors[0], newVegas, FormIdResolver.Empty,
            out _, ReadGate));
        var npc = records with { GenericRecords = [new GenericEsmRecord { FormId = Gate, RecordType = "NPC_" }] };
        Assert.False(OblivionWorldObjectFields.TryBuildForLookup(npc, FormIdResolver.Empty, Gate, null, out _,
            ReadGate));
        Assert.False(OblivionWorldObjectFields.TryBuildForLookup(records, FormIdResolver.Empty, Gate, null, out _,
            _ => null));
        Assert.False(OblivionWorldObjectFields.TryBuildForLookup(records, FormIdResolver.Empty, Gate, null, out _));
        var bigEndian = records with
        {
            GenericRecords = [records.GenericRecords[0] with { IsBigEndian = true }]
        };
        Assert.False(OblivionWorldObjectFields.TryBuildForLookup(bigEndian, FormIdResolver.Empty, Gate, null, out _,
            ReadGate));
        Assert.False(OblivionWorldObjectFields.TryBuildForRecord(new WeaponLikeRow(), records, FormIdResolver.Empty,
            out _, ReadGate));
    }

    [Fact]
    public void Show_PrintsTheOblivionView_BeforeTheTypedDoorRenderer()
    {
        var records = OblivionDoorRecords(BethesdaGame.Oblivion);
        var renderer = new OblivionWorldObjectShowRenderer(ReadGate);
        var shown = false;

        var output = CliHelpers.CaptureSpectreOutput(console =>
        {
            console.Profile.Width = 200;
            shown = renderer.TryShow(records, FormIdResolver.Empty, Gate, null, new ShowRenderContext(console));
        });

        Assert.True(shown);
        Assert.Contains("Flags: 0x01 (Oblivion Gate)", output, StringComparison.Ordinal);
        Assert.Contains("Random Teleport Destinations:", output, StringComparison.Ordinal);
        Assert.Contains("0x00099C15", output, StringComparison.Ordinal);

        // The chain runs this renderer before the typed door, light, furniture, activator and static renderers.
        var chain = (IRecordDisplayRenderer[])typeof(ShowCommand)
            .GetField("Renderers", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        var oblivion = Array.FindIndex(chain, r => r is OblivionWorldObjectShowRenderer);
        Assert.True(oblivion >= 0);
        Assert.All(TypedWorldObjectRenderers,
            type => Assert.True(oblivion < Array.FindIndex(chain, r => r.GetType() == type), type.Name));
    }

    [Fact]
    public void Show_OtherGames_AndUnreadableRecords_KeepTheTypedDoorRenderer()
    {
        // New Vegas: the typed renderer's own rows, as before (this pins them for the game).
        var newVegas = Render(OblivionDoorRecords(BethesdaGame.FalloutNewVegas));
        Assert.Contains("Flags:       0x01", newVegas, StringComparison.Ordinal);
        Assert.DoesNotContain("(Oblivion Gate)", newVegas, StringComparison.Ordinal);

        // Oblivion, but a record with no file behind it at all (no source and no rebased origin): a renderer still
        // prints it (Render asserts that one claimed it), and it is not the Oblivion view. A rebased clone is not such
        // a record: it reads through its origin (A_rebased_clone_takes_the_view_with_load_order_ids).
        var oblivion = Render(OblivionDoorRecords(BethesdaGame.Oblivion));
        Assert.DoesNotContain("(Oblivion Gate)", oblivion, StringComparison.Ordinal);
    }


    [Fact]
    public void A_rebased_clone_takes_the_view_with_load_order_ids()
    {
        // A plugin's door and light (its own records, file-local index 01) with a destination cell and a sound of its
        // own and a sound of its master (index 00), loaded at load-order slot 02: the rebase maps 01 to 02 and keeps
        // 00. Every record of a load order, and every plugin the GUI merges, is such a clone.
        var (door, _) = VmadTestBytes.Record("DOOR", 0x01000801, false, NoDefinitions, "PluginGate",
            ("EDID", Text("PluginGate")), ("FULL", Text("Gate")), ("SNAM", U32(GateOpen)), ("FNAM", U8(0x01)),
            ("TNAM", U32(0x01000900)));
        var (light, _) = VmadTestBytes.Record("LIGH", 0x01000802, false, NoDefinitions, "PluginTorch",
            ("EDID", Text("PluginTorch")),
            ("DATA", Hex("E8 03 00 00 00 03 00 00 B8 7B 45 00 3B 00 00 00 01 00 00 00 00 00 80 3F")),
            ("SNAM", U32(0x01000950)));
        var plugin = new RecordCollection
        {
            Game = BethesdaGame.Oblivion,
            GenericRecords = [door, light],
            Doors = [new DoorRecord { FormId = 0x01000801, EditorId = "PluginGate", Flags = 0x01 }],
            Lights = [new LightRecord { FormId = 0x01000802, EditorId = "PluginTorch", Duration = 1000 }]
        };

        var rebased = RecordCollectionFormIdRebaser.Rebase(plugin, ToSlotTwo);
        var clone = rebased.GenericRecords.Single(record => record.RecordType == "DOOR");

        // The clone has no source of its own: before this pass the view fell back to the typed renderers here.
        Assert.Null(clone.ReadSubrecords());
        Assert.NotNull(clone.RebasedOrigin);
        Assert.True(OblivionWorldObjectFields.TryBuildForLookup(rebased, FormIdResolver.Empty, 0x02000801, null,
            out var model));
        Assert.Equal("0x01 (Oblivion Gate)", Row(model!, "Door", "Flags"));
        // The destination links the REBASED cell; near miss: the stored, file-local id, which names another record
        // of the load order.
        Assert.Equal(RebasedDestination, LinkedItems(model!, "Random Teleport Destinations"));
        Assert.DoesNotContain(0x01000900u, LinkedItems(model!, "Random Teleport Destinations"));
        // A master's sound keeps its id.
        Assert.Equal(GateOpen, Entry(model!, "References", "Open Sound")?.LinkedFormId);

        // The panel's typed row reaches the same view.
        Assert.True(OblivionWorldObjectFields.TryBuildForRecord(rebased.Lights.Single(), rebased,
            FormIdResolver.Empty, out var lightModel));
        Assert.Equal("1000", Row(lightModel!, "Light", "Time"));
        Assert.Equal(0x02000950u, Entry(lightModel!, "References", "Sound")?.LinkedFormId);
        Assert.NotEqual(0x01000950u, Entry(lightModel!, "References", "Sound")?.LinkedFormId);

        // And `show`, through ShowCommand's chain: the Oblivion view, not the typed door's bare flags.
        var rendered = false;
        var output = CliHelpers.CaptureSpectreOutput(console =>
        {
            console.Profile.Width = 200;
            rendered = ShowCommand.TryRender(rebased, FormIdResolver.Empty, 0x02000801, null,
                new ShowRenderContext(console));
        });
        Assert.True(rendered);
        Assert.Contains("Flags: 0x01 (Oblivion Gate)", output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout3, false)]
    [InlineData(BethesdaGame.Skyrim, false)]
    [InlineData(BethesdaGame.Fallout4, false)]
    [InlineData(BethesdaGame.Unknown, false)]
    [InlineData(BethesdaGame.Oblivion, true)]
    internal void Gate_OtherGames_NeverTakeTheView(BethesdaGame game, bool expected)
    {
        // A door and a light, each as the typed row and as the schema record, with stored bytes to read; Oblivion is
        // the control that the same records do take the view.
        var records = OblivionDoorRecords(game) with
        {
            Lights = [new LightRecord { FormId = Torch, EditorId = "Torch02" }],
            GenericRecords =
            [
                new GenericEsmRecord { FormId = Gate, RecordType = "DOOR", EditorId = "MS94OblivionGate" },
                new GenericEsmRecord { FormId = Torch, RecordType = "LIGH", EditorId = "Torch02" }
            ]
        };

        Assert.Equal(expected, OblivionWorldObjectFields.TryBuildForLookup(records, FormIdResolver.Empty, Gate, null,
            out _, ReadGate));
        Assert.Equal(expected, OblivionWorldObjectFields.TryBuildForLookup(records, FormIdResolver.Empty, Torch, null,
            out _, ReadGate));
        Assert.Equal(expected, OblivionWorldObjectFields.TryBuildForRecord(records.Doors[0], records,
            FormIdResolver.Empty, out _, ReadGate));
        Assert.Equal(expected, OblivionWorldObjectFields.TryBuildForRecord(records.Lights[0], records,
            FormIdResolver.Empty, out _, ReadGate));
        Assert.Equal(expected, OblivionWorldObjectFields.TryBuildForRecord(records.GenericRecords[0], records,
            FormIdResolver.Empty, out _, ReadGate));
        Assert.Equal(expected, OblivionWorldObjectFields.TryBuildForRecord(records.GenericRecords[1], records,
            FormIdResolver.Empty, out _, ReadGate));
    }

    // A load-order mapping of a plugin's own records (index 01) into slot 02; a master's records (index 00) stay.
    private static uint ToSlotTwo(uint formId) =>
        formId >> 24 == 0x01 ? (formId & 0x00FFFFFF) | 0x02000000 : formId;

    private static string Render(RecordCollection records)
    {
        var rendered = false;
        var output = CliHelpers.CaptureSpectreOutput(console =>
        {
            console.Profile.Width = 200;
            rendered = ShowCommand.TryRender(records, FormIdResolver.Empty, Gate, null,
                new ShowRenderContext(console));
        });
        Assert.True(rendered, "No show renderer claimed the record.");
        return output;
    }

    // A load of one door, as an Oblivion load holds it: the typed record and the schema record of one FormID.
    private static RecordCollection OblivionDoorRecords(BethesdaGame game)
    {
        return new RecordCollection
        {
            Game = game,
            Doors =
            [
                new DoorRecord
                {
                    FormId = Gate, EditorId = "MS94OblivionGate", FullName = "Oblivion Gate", Flags = 0x01,
                    OpenSoundFormId = GateOpen, CloseSoundFormId = GateClose, LoopSoundFormId = GateLoop,
                    Script = GateScript
                }
            ],
            GenericRecords =
            [
                new GenericEsmRecord
                {
                    FormId = Gate, RecordType = "DOOR", EditorId = "MS94OblivionGate", FullName = "Oblivion Gate"
                }
            ]
        };
    }

    private static List<RawSubrecord> ReadGate(GenericEsmRecord record)
    {
        return record.FormId == Gate ? GateSubrecords() : [];
    }

    // MS94OblivionGate's stored subrecords (picks-steam.txt), with its 288-byte MODT as zeros (12 entries).
    private static List<RawSubrecord> GateSubrecords()
    {
        return
        [
            Sub("EDID", Text("MS94OblivionGate")), Sub("FULL", Text("Oblivion Gate")),
            Sub("MODL", Text(@"Oblivion\Gate\OblivionArchGate01.NIF")), Sub("MODB", Hex("F1 B6 99 45")),
            Sub("MODT", new byte[288]), Sub("SCRI", Hex("16 A0 05 00")), Sub("SNAM", Hex("B5 4E 01 00")),
            Sub("ANAM", Hex("B6 4E 01 00")), Sub("BNAM", Hex("BB 12 09 00")), Sub("FNAM", U8(0x01)),
            Sub("TNAM", Hex("51 F5 03 00")), Sub("TNAM", Hex("9F A9 04 00")), Sub("TNAM", Hex("E4 C5 02 00")),
            Sub("TNAM", Hex("15 9C 09 00"))
        ];
    }

    private static RecordDetailModel Build(
        string type, uint formId, string editorId, string? name, List<RawSubrecord> subrecords)
    {
        var model = OblivionWorldObjectFields.Build(type, formId, editorId, name, subrecords, FormIdResolver.Empty);
        Assert.NotNull(model);
        return model;
    }

    private static RawSubrecord Sub(string signature, byte[] data)
    {
        return new RawSubrecord(signature, data);
    }

    private static byte[] Hex(string spaced)
    {
        return Convert.FromHexString(spaced.Replace(" ", "", StringComparison.Ordinal));
    }

    private static byte[] U8(byte value)
    {
        return [value];
    }

    private static byte[] U32(uint value)
    {
        var data = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(data, value);
        return data;
    }

    private static byte[] Text(string value)
    {
        return Encoding.ASCII.GetBytes(value + "\0");
    }

    private static string? PanelValue(List<EsmPropertyEntry> rows, string category, string name, bool advanced)
    {
        return rows.SingleOrDefault(row =>
            row.Category == category && row.Name == name && row.IsAdvanced == advanced)?.Value;
    }

    private static string[] Items(RecordDetailModel model, string section)
    {
        return model.Sections.Single(candidate => candidate.Title == section).Entries
            .SelectMany(entry => entry.Items ?? [])
            .Select(item => $"{item.Label}|{item.Value}|{item.LinkedFormId:X8}")
            .ToArray();
    }

    private static uint[] LinkedItems(RecordDetailModel model, string section)
    {
        return model.Sections.Single(candidate => candidate.Title == section).Entries
            .SelectMany(entry => entry.Items ?? [])
            .Select(item => item.LinkedFormId ?? 0u)
            .ToArray();
    }

    private static string[] Labels(RecordDetailModel model, string section)
    {
        return model.Sections.Single(candidate => candidate.Title == section).Entries
            .Select(entry => entry.Label)
            .ToArray();
    }

    private static RecordDetailEntry? AnyEntry(RecordDetailModel model, string label)
    {
        return model.Sections.SelectMany(section => section.Entries).FirstOrDefault(entry => entry.Label == label);
    }

    private static RecordDetailEntry? Entry(RecordDetailModel model, string section, string label)
    {
        return model.Sections.Where(candidate => candidate.Title == section)
            .SelectMany(candidate => candidate.Entries)
            .SingleOrDefault(entry => entry.Label == label);
    }

    private static string? Row(RecordDetailModel model, string section, string label)
    {
        return Entry(model, section, label)?.Value;
    }

    // A row object of none of the six typed record types.
    private sealed record WeaponLikeRow(uint FormId = Gate);
}
