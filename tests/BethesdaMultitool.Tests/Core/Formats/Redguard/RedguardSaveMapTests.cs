using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Localization;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Redguard.RedguardSaveGameTests;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     Synthetic map state laid out as RG.EXE's PutSaveMap (0x9C566) writes it: <c>SMGR</c>, <c>SMRP</c>,
///     <c>SMCO</c>, <c>SMSH</c>, <c>SVCM</c> and <c>SMFM</c>, values little-endian. The real saves are
///     <see cref="RedguardSaveMapRetailTests" />.
/// </summary>
public sealed class RedguardSaveMapTests
{
    private static readonly string[] ExpectedLabels =
    [
        "Map state", "Camera view", "Camera target", "Shell scripts", "Map grids", "Code objects", "Ropes",
        "Families"
    ];

    [Fact]
    public void Read_ReadsEverySectionAsPutSaveMapWritesIt()
    {
        var cells = new ushort[RedguardSaveMap.GridSide * RedguardSaveMap.GridSide];
        cells[(2 * RedguardSaveMap.GridSide) + 1] = 4;
        cells[1000] = 5;
        var families = Enumerable.Repeat(RedguardSaveMap.NoObject, RedguardSaveMap.FamilyCount).ToArray();
        families[5] = 40;

        var map = RedguardSaveGame.Parse(Save(("SVGM", Header("Map", 0)),
            ("SMGR", Grids([(4, 41), (5, 40)], cells)), ("SMRP", new byte[2 * RedguardSaveMap.RopeLength]),
            ("SMCO", CodeObjects(0, 3)), ("SMSH", Shells(("COMMON", [2, 0]), ("FOURTEENCHARSX", [-7]))),
            ("SVCM", Cameras(1, RedguardSaveMap.NoObject, 41, RedguardSaveObject.PlayerId)),
            ("SMFM", Families(families))), "map.sav").Map;

        Assert.Equal([new RedguardSaveGridHead(4, 41), new RedguardSaveGridHead(5, 40)], map.GridHeads);
        Assert.Equal(cells, map.GridCells);
        Assert.Equal(2, map.GridsInUse);
        Assert.Equal(2, map.Ropes);
        Assert.Equal([0, 3], map.CodeObjects);
        Assert.NotNull(map.Shells);
        Assert.Equal(["COMMON", "FOURTEENCHARSX"], map.Shells.Select(static shell => shell.Name));
        Assert.Equal([2, 0], map.Shells[0].Values);
        Assert.Equal([-7], map.Shells[1].Values);
        Assert.Equal([RedguardSaveMap.NoObject, 41, RedguardSaveObject.PlayerId], map.CameraTargets);
        Assert.Equal(1, map.CurrentCamera);
        Assert.Equal(41, map.CurrentCameraTarget);
        Assert.Equal(families, map.FamilyObjects);
    }

    [Fact]
    public void Read_LeavesEveryPartTheSaveDoesNotHoldNull()
    {
        var map = RedguardSaveGame.Parse(Save(("SVGM", Header("Bare", 0))), "bare.sav").Map;

        Assert.Equal(new RedguardSaveMap(null, null, null, null, null, null, null, null), map);
        Assert.Null(map.GridsInUse);
        Assert.Null(map.CurrentCameraTarget);
        Assert.Empty(ClassicRedguardSaveFields.MapFields(map, null, null));
    }

    [Fact]
    public void Read_ACurrentCameraOutsideTheListNamesNoTarget()
    {
        var map = RedguardSaveGame.Parse(Save(("SVGM", Header("Far", 0)),
            ("SVCM", Cameras(3, RedguardSaveObject.PlayerId))), "far.sav").Map;

        Assert.Equal(3, map.CurrentCamera);
        Assert.Null(map.CurrentCameraTarget);
    }

    public static TheoryData<string, byte[]> BrokenSections => new()
    {
        { "SMGR", Grids([(4, 41)], new ushort[100]) },
        { "SMGR", [1, 0] },
        { "SMRP", new byte[RedguardSaveMap.RopeLength - 1] },
        { "SMCO", new byte[RedguardSaveMap.CodeObjectLength + 1] },
        { "SMSH", [1, 0, 0, 0, 0x41] },
        { "SMSH", Shells(("COMMON", [2, 0]))[..^1] },
        { "SMSH", [.. Shells(("COMMON", [2, 0])), 0] },
        { "SMSH", WithValueCount(Shells(("COMMON", [2, 0])), 3) },
        { "SVCM", Cameras(0, RedguardSaveObject.PlayerId)[..^4] },
        { "SVCM", [9, 0, 0, 0] },
        { "SMFM", new byte[(RedguardSaveMap.FamilyCount * RedguardSaveMap.FamilyLength) - 1] }
    };

    [Theory]
    [MemberData(nameof(BrokenSections))]
    public void Read_RefusesAMapSectionThatBreaksItsShape(string tag, byte[] payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var error = Assert.Throws<InvalidDataException>(() =>
            RedguardSaveGame.Parse(Save(("SVGM", Header("Broken", 0)), (tag, payload)), "broken.sav"));

        Assert.Contains($"'broken.sav': {tag} holds {payload.Length} bytes", error.Message, StringComparison.Ordinal);
    }

    public static TheoryData<int, int, int, int> Cells => new()
    {
        // World units x 256: a cell spans 512 world units in x (the column) and in z (the row).
        { 512 * 256, 1024 * 256, 1, 2 },
        { (511 * 256) + 255, (1023 * 256) + 255, 0, 1 },
        // A negative coordinate kept to 16 bits lands in the last column, as RemapObject's shift and mask leave it.
        { -256, 0, 127, 0 },
        { 32706 * 256, 33646 * 256, 63, 65 }
    };

    [Theory]
    [MemberData(nameof(Cells))]
    public void CellOf_FilesAPositionAsRemapObjectDoes(int x, int z, int column, int row) =>
        Assert.Equal((column, row), RedguardSaveMap.CellOf(new RedguardRgmVector(x, -1280, z)));

    [Fact]
    public void MapFields_NameTheCameraTargetAsTheSavedObjectsAreNamed()
    {
        var objects = RedguardSaveGame.Parse(Save(("SVGM", Header("Named", 0)),
            ("SMOB", Objects(new SavedObject(40, (2560, 0, 5184), (512, -256, 768), 1664)))), "named.sav").Objects;
        var placements = RedguardRgmFile.Parse(Rgm(Placements(((512, -256, 768), "DOORLOCK"))), "m.rgm").Placements;
        var cells = new ushort[RedguardSaveMap.GridSide * RedguardSaveMap.GridSide];
        cells[7] = 1;
        cells[9] = 2;
        var families = Enumerable.Repeat(RedguardSaveMap.NoObject, RedguardSaveMap.FamilyCount).ToArray();
        families[0] = 40;
        var map = new RedguardSaveMap([], cells, 3, [0, 1, 2], [new("COMMON", [2, 0]), new("TOWN", [])], [40], 0,
            families);

        Assert.Equal(
        [
            "Map state|Camera view|Default (camera 0)", "Map state|Camera target|DOORLOCK (MPOB row 0)",
            "Map state|Shell scripts|COMMON, TOWN",
            "Map state|Map grids|2", "Map state|Code objects|3", "Map state|Ropes|3", "Map state|Families|1"
        ], Rows(ClassicRedguardSaveFields.MapFields(map, objects, placements)));
        Assert.Equal("Map state|Camera target|Object 40",
            Rows(ClassicRedguardSaveFields.MapFields(map, objects, null))[1]);
    }

    public static TheoryData<int, string?> Targets => new()
    {
        { RedguardSaveObject.PlayerId, "CYRUS" },
        { RedguardSaveObject.SecondPlayerId, "GREMLIN" },
        { 77, "Object 77" },
        { RedguardSaveMap.NoObject, null }
    };

    [Theory]
    [MemberData(nameof(Targets))]
    public void MapFields_NameThePlayersAndLeaveNoTargetOut(int target, string? expected)
    {
        var objects = RedguardSaveGame.Parse(Save(("SVGM", Header("Players", 0)),
            ("SMOB", Objects(new SavedObject(-3, (0, 0, 0), (0, 0, 0), 0)))), "players.sav").Objects;
        var map = new RedguardSaveMap(null, null, 0, [], [], [target], 0,
            Enumerable.Repeat(RedguardSaveMap.NoObject, RedguardSaveMap.FamilyCount).ToArray());

        // No ropes, code objects, shells or families: only the camera view and its target can have a row.
        string[] rows = expected is null
            ? ["Map state|Camera view|Default (camera 0)"]
            : ["Map state|Camera view|Default (camera 0)", "Map state|Camera target|" + expected];
        Assert.Equal(rows, Rows(ClassicRedguardSaveFields.MapFields(map, objects, null)));
    }

    public static TheoryData<int, string> Views => new()
    {
        { 1, "Look around (camera 1)" },
        { 2, "Camera 2" },
        { 3, "Combat (camera 3)" },
        { 8, "Debug (camera 8)" },
        { 9, "Camera 9" },
        { -1, "Camera -1" }
    };

    [Theory]
    [MemberData(nameof(Views))]
    public void MapFields_NameTheCameraViewAsSystemIniSetsItUp(int current, string expected)
    {
        var map = new RedguardSaveMap(null, null, null, null, null,
            Enumerable.Repeat(RedguardSaveObject.PlayerId, 9).ToArray(), current, null);
        var rows = Rows(ClassicRedguardSaveFields.MapFields(map, null, null));

        Assert.Equal("Map state|Camera view|" + expected, rows[0]);
        // Only a view that names one of the nine cameras has a target.
        Assert.Equal(current is >= 0 and < 9 ? 2 : 1, rows.Length);
    }

    [Fact]
    public void EveryMapLabel_HasItsEnglishResource()
    {
        var cells = new ushort[RedguardSaveMap.GridSide * RedguardSaveMap.GridSide];
        cells[0] = 1;
        var map = new RedguardSaveMap([], cells, 1, [0], [new("COMMON", [])], [RedguardSaveObject.PlayerId], 0,
            [40]);
        var fields = ClassicRedguardSaveFields.MapFields(map, null, null).ToList();
        var labels = fields.Select(static field => field.Section)
            .Concat(fields.Where(static field => !field.IsSourceName).Select(static field => field.Name))
            .Distinct(StringComparer.Ordinal).ToArray();

        Assert.Equal(ExpectedLabels.Order(StringComparer.Ordinal), labels.Order(StringComparer.Ordinal));
        var catalog = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
        Assert.All(labels, label =>
            Assert.Equal(label,
                catalog.GetString("ClassicSave_Field_" + string.Concat(label.Where(char.IsAsciiLetterOrDigit)))));
    }

    private static string[] Rows(IEnumerable<ClassicSaveField> fields) =>
        [.. fields.Select(static field => $"{field.Section}|{field.Name}|{field.Value}")];

    /// <summary>The SMGR payload: a count, the (grid, first object) pairs, then the 128 x 128 cell map.</summary>
    private static byte[] Grids((int Grid, int FirstObject)[] heads, ushort[] cells)
    {
        var payload = new byte[4 + (8 * heads.Length) + (2 * cells.Length)];
        BinaryPrimitives.WriteInt32LittleEndian(payload, heads.Length);
        for (var i = 0; i < heads.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(4 + (8 * i)), heads[i].Grid);
            BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(8 + (8 * i)), heads[i].FirstObject);
        }

        for (var i = 0; i < cells.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(4 + (8 * heads.Length) + (2 * i)), cells[i]);
        }

        return payload;
    }

    /// <summary>The SMCO payload: per code object its id and 0xCC bytes that are not read.</summary>
    private static byte[] CodeObjects(params int[] ids)
    {
        var payload = new byte[ids.Length * RedguardSaveMap.CodeObjectLength];
        payload.AsSpan().Fill(0x5A);
        for (var i = 0; i < ids.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(i * RedguardSaveMap.CodeObjectLength), ids[i]);
        }

        return payload;
    }

    /// <summary>
    ///     The SMSH payload: a count, then per shell its 0xBA-byte record (the name in the first 14 bytes, the field
    ///     after it filled, the value count at +0x28) and its values.
    /// </summary>
    private static byte[] Shells(params (string Name, int[] Values)[] shells)
    {
        var payload = new List<byte>();
        payload.AddRange(BitConverter.GetBytes(shells.Length));
        foreach (var (name, values) in shells)
        {
            var record = new byte[RedguardSaveMap.ShellLength];
            record.AsSpan(0xE).Fill(0x41);
            Encoding.Latin1.GetBytes(name).CopyTo(record, 0);
            BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(0x28), values.Length);
            payload.AddRange(record);
            foreach (var value in values)
            {
                payload.AddRange(BitConverter.GetBytes(value));
            }
        }

        return [.. payload];
    }

    private static byte[] WithValueCount(byte[] shells, int count)
    {
        BinaryPrimitives.WriteInt32LittleEndian(shells.AsSpan(4 + 0x28), count);
        return shells;
    }

    /// <summary>The SVCM payload: a count, the 0x70-byte cameras (the target at +0x50), the current camera.</summary>
    private static byte[] Cameras(int current, params int[] targets)
    {
        var payload = new byte[8 + (targets.Length * RedguardSaveMap.CameraLength)];
        payload.AsSpan().Fill(0x33);
        BinaryPrimitives.WriteInt32LittleEndian(payload, targets.Length);
        for (var i = 0; i < targets.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(4 + (i * RedguardSaveMap.CameraLength) + 0x50),
                targets[i]);
        }

        BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(4 + (targets.Length * RedguardSaveMap.CameraLength)),
            current);
        return payload;
    }

    /// <summary>The SMFM payload: 256 families, each its object's id and two 12-byte entries.</summary>
    private static byte[] Families(int[] objects)
    {
        var payload = new byte[RedguardSaveMap.FamilyCount * RedguardSaveMap.FamilyLength];
        payload.AsSpan().Fill(0x11);
        for (var i = 0; i < objects.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(i * RedguardSaveMap.FamilyLength), objects[i]);
        }

        return payload;
    }
}
