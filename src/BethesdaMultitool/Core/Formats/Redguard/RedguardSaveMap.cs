using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>One list head of the save's <c>SMGR</c> section: a map system grid and its first saved object.</summary>
/// <param name="Grid">The grid's number, as the cell map stores it.</param>
/// <param name="FirstObject">The id of the grid's first saved object, an <c>SMOB</c> id.</param>
internal readonly record struct RedguardSaveGridHead(int Grid, int FirstObject);

/// <summary>
///     One shell of the save's <c>SMSH</c> section: the shell script's name and the values its record holds.
/// </summary>
/// <param name="Name">
///     The shell script's name: the file name without its extension, which OpenShell (0xA1C09) splits from the path
///     into the first 14 bytes of the record.
/// </param>
/// <param name="Values">The u32 values written after the record, as many as its word at +0x28 says.</param>
internal sealed record RedguardSaveShell(string Name, IReadOnlyList<int> Values);

/// <summary>
///     The map state of a Redguard save: the sections PutSaveMap (0x9C566 in the 2026-8-31 Steam RG.EXE) writes beside
///     the objects (<c>SMOB</c>, <see cref="RedguardSaveObject" />), each read as its writer stores it, values
///     little-endian. A section the save does not hold reads as null; one whose length does not fit its layout is
///     refused. Ids follow 0x9E285: -1 none, -2 the player, -3 the second player object, otherwise the object's own id.
///     <list type="bullet">
///         <item>
///             <c>SMGR</c> (0x9E961, read back by 0x9EB9E): a u32 count n, n pairs of a grid's number and the id of its
///             first saved object, then the map system's cell map, 128 x 128 u16 grid numbers row by row. RemapObject
///             (0x6C2A4) files an object by its position in world units, each kept to 16 bits: the column is
///             x / 512 and the row z / 512 (<see cref="CellOf" />). A grid that holds nothing is left out of the copy
///             (0 in the cell map, 0x9EB01).
///         </item>
///         <item>
///             <c>SMRP</c> (0x9E7A1): the rope chain, no count; a u32 and the 0x8A-byte rope, 142 bytes a rope.
///         </item>
///         <item><c>SMCO</c> (0x9E534): the code objects, no count; a u32 id and the 0xCC-byte code object.</item>
///         <item>
///             <c>SMSH</c> (0x9C95D, 0x9EC74): the shell heap: a u32 count, then each shell's 0xBA-byte record (the
///             shell script's name first, the number of its values at +0x28) followed by those u32 values.
///         </item>
///         <item>
///             <c>SVCM</c> (0x9A464): the camera data: a u32 count (9), the 0x70-byte cameras from the table at
///             0x3B62D4, each with its target object's id at +0x50, then the index of the current camera view. The
///             cameras are the views SYSTEM.INI's <c>[camera]</c> section sets up (0x1DD92,
///             <see cref="CameraViews" />); their other fields are those settings (<c>offset_pos</c> at +0,
///             <c>offset_angle</c> at +0xC, <c>camera_distance</c> at +0x60) and two pointers into the target that
///             the loader (0x9A598) rebuilds.
///         </item>
///         <item>
///             <c>SMFM</c> (0x9EED9): the family data: 256 families of 28 bytes, each the id of its object (-1 none),
///             then two 12-byte entries.
///         </item>
///     </list>
///     RG.EXE names none of the other bytes of a rope, code object or family, so they are not read.
/// </summary>
/// <param name="GridHeads">The <c>SMGR</c> list heads.</param>
/// <param name="GridCells">
///     The <c>SMGR</c> cell map, <see cref="GridSide" /> x <see cref="GridSide" />, row by row.
/// </param>
/// <param name="Ropes">How many ropes <c>SMRP</c> holds.</param>
/// <param name="CodeObjects">The <c>SMCO</c> code objects' ids.</param>
/// <param name="Shells">The <c>SMSH</c> shells.</param>
/// <param name="CameraTargets">Each <c>SVCM</c> camera's target object id.</param>
/// <param name="CurrentCamera">The index of the current camera view.</param>
/// <param name="FamilyObjects">Each <c>SMFM</c> family's object id, -1 for none.</param>
internal sealed record RedguardSaveMap(
    IReadOnlyList<RedguardSaveGridHead>? GridHeads,
    IReadOnlyList<ushort>? GridCells,
    int? Ropes,
    IReadOnlyList<int>? CodeObjects,
    IReadOnlyList<RedguardSaveShell>? Shells,
    IReadOnlyList<int>? CameraTargets,
    int? CurrentCamera,
    IReadOnlyList<int>? FamilyObjects)
{
    /// <summary>Cells a side of the map system's cell map.</summary>
    public const int GridSide = 128;

    /// <summary>World units a cell spans in x and in z.</summary>
    public const int GridCellUnits = 512;

    /// <summary>Bytes an <c>SMRP</c> rope takes: a u32 and the 0x8A-byte rope.</summary>
    public const int RopeLength = 4 + 0x8A;

    /// <summary>Bytes an <c>SMCO</c> code object takes: its u32 id and the 0xCC-byte code object.</summary>
    public const int CodeObjectLength = 4 + 0xCC;

    /// <summary>Bytes of an <c>SMSH</c> shell record before its values.</summary>
    public const int ShellLength = 0xBA;

    /// <summary>Bytes of an <c>SVCM</c> camera.</summary>
    public const int CameraLength = 0x70;

    /// <summary>The families <c>SMFM</c> holds.</summary>
    public const int FamilyCount = 256;

    /// <summary>Bytes of an <c>SMFM</c> family.</summary>
    public const int FamilyLength = 28;

    /// <summary>The id 0x9E285 writes for no object.</summary>
    public const int NoObject = -1;

    /// <summary>
    ///     Each camera's view, by index, as RG.EXE sets them up from SYSTEM.INI's <c>[camera]</c> section (0x1DD92):
    ///     0 from the unprefixed keys (<c>camera_distance</c>, <c>offset_pos_x</c>), the default (0x20027 starts
    ///     there); 1 the copy of the current view the player turns while looking around (0x1F68A, by
    ///     <c>player_control_x_inc</c> and <c>_y_inc</c>); 3 to 8 from the <c>camera_combat_</c>, <c>camera_hang_</c>,
    ///     <c>camera_rope_</c>, <c>camera_rope_above_</c>, <c>camera_rope_below_</c> and <c>camera_debug_</c> keys.
    ///     Camera 2, the one the script function cameraEndscript selects, has no setting of its own: null.
    /// </summary>
    public static readonly IReadOnlyList<string?> CameraViews =
        ["Default", "Look around", null, "Combat", "Hang", "Rope", "Rope above", "Rope below", "Debug"];

    private const int ShellNameLength = 0xE;
    private const int ShellValueCountOffset = 0x28;
    private const int CameraTargetOffset = 0x50;

    /// <summary>How many grids the cell map holds, its non-zero cells.</summary>
    public int? GridsInUse => GridCells?.Count(static cell => cell != 0);

    /// <summary>The current camera view's target object id, when the index names one of the stored cameras.</summary>
    public int? CurrentCameraTarget =>
        CameraTargets is { } targets && CurrentCamera is { } current && current >= 0 && current < targets.Count
            ? targets[current]
            : null;

    /// <summary>
    ///     The cell of the cell map an object at <paramref name="position" /> (world units x 256) is filed in, as
    ///     RemapObject (0x6C2A4) computes it: each coordinate shifted to world units and kept to 16 bits, then divided
    ///     by <see cref="GridCellUnits" />.
    /// </summary>
    /// <param name="position">The object's position.</param>
    /// <returns>The cell's column (from x) and row (from z).</returns>
    public static (int Column, int Row) CellOf(RedguardRgmVector position) =>
        (((position.X >> 8) & 0xFFFF) / GridCellUnits, ((position.Z >> 8) & 0xFFFF) / GridCellUnits);

    /// <summary>Reads the map state from a save's sections.</summary>
    /// <param name="data">The whole file.</param>
    /// <param name="sections">Its sections.</param>
    /// <param name="name">The file's name, for messages.</param>
    /// <returns>The map state; a part whose section is missing is null.</returns>
    /// <exception cref="InvalidDataException">A map section's length does not fit its layout.</exception>
    internal static RedguardSaveMap Read(ReadOnlySpan<byte> data, IReadOnlyList<RedguardSaveSection> sections,
        string name)
    {
        IReadOnlyList<RedguardSaveGridHead>? heads = null;
        IReadOnlyList<ushort>? cells = null;
        if (TryPayload(data, sections, "SMGR", out var grids))
        {
            (heads, cells) = ReadGrids(grids, name);
        }

        int? ropes = null;
        if (TryPayload(data, sections, "SMRP", out var ropeChain))
        {
            ropes = Whole(ropeChain, RopeLength, "SMRP", name);
        }

        int[]? codes = null;
        if (TryPayload(data, sections, "SMCO", out var codeObjects))
        {
            codes = new int[Whole(codeObjects, CodeObjectLength, "SMCO", name)];
            for (var i = 0; i < codes.Length; i++)
            {
                codes[i] = BinaryPrimitives.ReadInt32LittleEndian(codeObjects[(i * CodeObjectLength)..]);
            }
        }

        var shells = TryPayload(data, sections, "SMSH", out var shellHeap) ? ReadShells(shellHeap, name) : null;
        int[]? targets = null;
        int? current = null;
        if (TryPayload(data, sections, "SVCM", out var cameras))
        {
            (targets, current) = ReadCameras(cameras, name);
        }

        int[]? families = null;
        if (TryPayload(data, sections, "SMFM", out var familyData))
        {
            if (familyData.Length != FamilyCount * FamilyLength)
            {
                throw Refused(name, "SMFM", familyData.Length, "256 families of 28 bytes");
            }

            families = new int[FamilyCount];
            for (var i = 0; i < families.Length; i++)
            {
                families[i] = BinaryPrimitives.ReadInt32LittleEndian(familyData[(i * FamilyLength)..]);
            }
        }

        return new RedguardSaveMap(heads, cells, ropes, codes, shells, targets, current, families);
    }

    private static (RedguardSaveGridHead[] Heads, ushort[] Cells) ReadGrids(ReadOnlySpan<byte> payload, string name)
    {
        const int cellCount = GridSide * GridSide;
        var count = payload.Length >= 4 ? BinaryPrimitives.ReadUInt32LittleEndian(payload) : uint.MaxValue;
        if (count > int.MaxValue / 8 || payload.Length != 4 + (8 * (long)count) + (2 * cellCount))
        {
            throw Refused(name, "SMGR", payload.Length, "4 + 8 x its count + the 32,768-byte cell map");
        }

        var heads = new RedguardSaveGridHead[count];
        for (var i = 0; i < heads.Length; i++)
        {
            heads[i] = new RedguardSaveGridHead(BinaryPrimitives.ReadInt32LittleEndian(payload[(4 + (8 * i))..]),
                BinaryPrimitives.ReadInt32LittleEndian(payload[(8 + (8 * i))..]));
        }

        var map = payload[(4 + (8 * heads.Length))..];
        var cells = new ushort[cellCount];
        for (var i = 0; i < cells.Length; i++)
        {
            cells[i] = BinaryPrimitives.ReadUInt16LittleEndian(map[(2 * i)..]);
        }

        return (heads, cells);
    }

    private static List<RedguardSaveShell> ReadShells(ReadOnlySpan<byte> payload, string name)
    {
        var count = payload.Length >= 4 ? BinaryPrimitives.ReadUInt32LittleEndian(payload) : uint.MaxValue;
        var shells = new List<RedguardSaveShell>();
        var offset = 4;
        for (var k = 0u; k < count; k++)
        {
            if (payload.Length - offset < ShellLength)
            {
                throw Refused(name, "SMSH", payload.Length, "its count of shells");
            }

            var record = payload.Slice(offset, ShellLength);
            var valueCount = BinaryPrimitives.ReadUInt32LittleEndian(record[ShellValueCountOffset..]);
            if (valueCount > (uint)(payload.Length - offset - ShellLength) / 4)
            {
                throw Refused(name, "SMSH", payload.Length, "its shells and their values");
            }

            var values = new int[valueCount];
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = BinaryPrimitives.ReadInt32LittleEndian(payload[(offset + ShellLength + (4 * i))..]);
            }

            var text = record[..ShellNameLength];
            var end = text.IndexOf((byte)0);
            shells.Add(new RedguardSaveShell(Encoding.Latin1.GetString(end < 0 ? text : text[..end]), values));
            offset += ShellLength + (4 * values.Length);
        }

        if (offset != payload.Length)
        {
            throw Refused(name, "SMSH", payload.Length, "4 + its shells and their values");
        }

        return shells;
    }

    private static (int[] Targets, int Current) ReadCameras(ReadOnlySpan<byte> payload, string name)
    {
        var count = payload.Length >= 4 ? BinaryPrimitives.ReadUInt32LittleEndian(payload) : uint.MaxValue;
        if (count > int.MaxValue / CameraLength || payload.Length != 8 + (CameraLength * (long)count))
        {
            throw Refused(name, "SVCM", payload.Length, "8 + 112 x its count of cameras");
        }

        var targets = new int[count];
        for (var i = 0; i < targets.Length; i++)
        {
            targets[i] = BinaryPrimitives.ReadInt32LittleEndian(
                payload[(4 + (i * CameraLength) + CameraTargetOffset)..]);
        }

        return (targets, BinaryPrimitives.ReadInt32LittleEndian(payload[(4 + (targets.Length * CameraLength))..]));
    }

    /// <summary>
    ///     How many records of <paramref name="length" /> bytes the payload holds, refused unless it tiles.
    /// </summary>
    private static int Whole(ReadOnlySpan<byte> payload, int length, string tag, string name) =>
        payload.Length % length == 0
            ? payload.Length / length
            : throw Refused(name, tag, payload.Length, FormattableString.Invariant($"a whole number of {length}"));

    private static bool TryPayload(ReadOnlySpan<byte> data, IReadOnlyList<RedguardSaveSection> sections, string tag,
        out ReadOnlySpan<byte> payload)
    {
        foreach (var section in sections)
        {
            if (section.Tag == tag)
            {
                payload = data.Slice(section.Offset, section.Length);
                return true;
            }
        }

        payload = default;
        return false;
    }

    private static InvalidDataException Refused(string name, string tag, int length, string shape) =>
        new($"Redguard save '{name}': {tag} holds {length} bytes, not {shape}.");
}
