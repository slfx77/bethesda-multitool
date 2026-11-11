using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace BethesdaMultitool.Core.WorldData.ObjectLod;

/// <summary>
///     A world's object LOD grid, <c>lodsettings\&lt;world&gt;.lod</c>: 16 little-endian bytes read as int16 SW cell X,
///     int16 SW cell Y, int32 grid size in cells, int32 minimum level and int32 maximum level (FO76-OBJLOD claim A1,
///     Read: Appalachia's <c>42ff23ff 00020000 04000000 20000000</c> is (-190, -221, 512, 4, 32); Fallout 4's
///     Commonwealth.LOD and DiamondCity.LOD share the layout). Blocks are named by their SW cell and aligned to this
///     origin (claim A2, 3,056 of 3,056 Fallout 76 blocks; a 0-aligned rule matches 0).
/// </summary>
/// <param name="SwX">The grid's south-west cell X, as stored (int16).</param>
/// <param name="SwY">The grid's south-west cell Y, as stored (int16).</param>
/// <param name="GridCells">The grid's side in cells.</param>
/// <param name="MinLevel">The finest block level in cells (4 in every retail file).</param>
/// <param name="MaxLevel">The coarsest block level in cells, the quadtree's root level (32 in every retail file).</param>
internal readonly record struct ObjectLodSettings(short SwX, short SwY, int GridCells, int MinLevel, int MaxLevel)
{
    /// <summary>The exact size of a <c>.lod</c> file.</summary>
    public const int FileLength = 16;

    /// <summary>
    ///     The smallest level a terrain node can hold. Fallout 4 1.10.155's <c>BGSTerrainNode::SetLevel</c>
    ///     (0x1407C8400, Read) sets one bit for 4, 8, 16, 32, 64, 128, 256 or 512 cells and none for any other value,
    ///     and <c>GetLevel</c> (0x1403AA7D0) reads the same bits back, so a level outside that set is no level.
    /// </summary>
    public const int SmallestLevel = 4;

    /// <summary>The largest level <c>BGSTerrainNode::SetLevel</c> encodes (512 cells; see <see cref="SmallestLevel" />).</summary>
    public const int LargestLevel = 512;

    /// <summary>The quadtree's root level, the maximum level.</summary>
    public int RootLevel => MaxLevel;

    /// <summary>The number of root nodes along each axis (the grid side over the root level).</summary>
    public int RootsPerSide => GridCells / MaxLevel;

    /// <summary>The archive entry path of a world's settings file (backslash, as BMT's BA2 reader stores names).</summary>
    /// <param name="worldEditorId">The world's EditorID, matched ignoring ASCII case.</param>
    /// <returns><c>lodsettings\&lt;world&gt;.lod</c>.</returns>
    public static string EntryPath(string worldEditorId)
    {
        ArgumentException.ThrowIfNullOrEmpty(worldEditorId);
        return "lodsettings\\" + worldEditorId + ".lod";
    }

    /// <summary>
    ///     Reads a <c>.lod</c> file. Refuses, naming the reason: a length other than 16; a minimum or maximum level that
    ///     is not a power of two from 4 to 512 (the levels a terrain node can hold, <see cref="SmallestLevel" />); a
    ///     minimum level above the maximum; a grid size that is not positive or not a multiple of the maximum level; and a
    ///     grid whose last cell does not fit the int16 node coordinates Fallout 4 1.10.155 reads at node +0x48 and +0x4A
    ///     (<c>GetRangeSq</c> 0x1407C8080, movsx word).
    /// </summary>
    /// <param name="bytes">The whole file.</param>
    /// <param name="settings">The settings when the file reads.</param>
    /// <param name="refusal">The reason when it does not.</param>
    /// <returns>True when the file reads.</returns>
    public static bool TryParse(ReadOnlySpan<byte> bytes, out ObjectLodSettings settings,
        [NotNullWhen(false)] out string? refusal)
    {
        settings = default;
        if (bytes.Length != FileLength)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"a .lod file holds exactly {FileLength} bytes; this one holds {bytes.Length}");
            return false;
        }

        var swX = BinaryPrimitives.ReadInt16LittleEndian(bytes);
        var swY = BinaryPrimitives.ReadInt16LittleEndian(bytes[2..]);
        var gridCells = BinaryPrimitives.ReadInt32LittleEndian(bytes[4..]);
        var minLevel = BinaryPrimitives.ReadInt32LittleEndian(bytes[8..]);
        var maxLevel = BinaryPrimitives.ReadInt32LittleEndian(bytes[12..]);
        if (!IsNodeLevel(minLevel) || !IsNodeLevel(maxLevel))
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"the levels {minLevel} and {maxLevel} must each be a power of two from {SmallestLevel} to {LargestLevel}");
            return false;
        }

        if (minLevel > maxLevel)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"the minimum level {minLevel} is above the maximum level {maxLevel}");
            return false;
        }

        if (gridCells <= 0 || gridCells % maxLevel != 0)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"the grid size {gridCells} must be positive and a multiple of the maximum level {maxLevel}");
            return false;
        }

        if ((long)swX + gridCells - 1 > short.MaxValue || (long)swY + gridCells - 1 > short.MaxValue)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"the grid from ({swX}, {swY}) over {gridCells} cells passes the int16 node coordinates");
            return false;
        }

        settings = new ObjectLodSettings(swX, swY, gridCells, minLevel, maxLevel);
        refusal = null;
        return true;
    }

    /// <summary>True when <paramref name="level" /> is a level a terrain node can hold (a power of two from 4 to 512).</summary>
    /// <param name="level">A block level in cells.</param>
    /// <returns>True for 4, 8, 16, 32, 64, 128, 256 and 512.</returns>
    public static bool IsNodeLevel(int level)
    {
        return level is >= SmallestLevel and <= LargestLevel && (level & (level - 1)) == 0;
    }

    /// <summary>True when the block lies wholly inside the grid (alignment is <see cref="ObjectLodBlockKey.IsAligned" />'s).</summary>
    /// <param name="key">A block key.</param>
    /// <returns>True when the block's cells are all inside the grid.</returns>
    public bool Contains(ObjectLodBlockKey key)
    {
        return key.Level > 0 && key.X >= SwX && key.Y >= SwY && (long)key.X + key.Level <= (long)SwX + GridCells &&
               (long)key.Y + key.Level <= (long)SwY + GridCells;
    }
}
