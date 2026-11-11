using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;

namespace BethesdaMultitool.Core.WorldData.ObjectLod;

/// <summary>
///     One object LOD block, <c>meshes\terrain\&lt;world&gt;\objects\&lt;world&gt;.&lt;L&gt;.&lt;x&gt;.&lt;y&gt;.bto</c>:
///     its level in cells and its south-west cell (FO76-OBJLOD claim A2, Measured: 3,056 of 3,056 Appalachia blocks,
///     every one aligned to the <c>.lod</c> origin and inside its grid; a 0-aligned reading matches 0).
/// </summary>
/// <param name="Level">The block's side in cells (4, 8, 16 or 32 in retail).</param>
/// <param name="X">The south-west cell X.</param>
/// <param name="Y">The south-west cell Y.</param>
internal readonly record struct ObjectLodBlockKey(int Level, int X, int Y)
{
    private const string BlockExtension = "bto";

    /// <summary>
    ///     Parses an archive entry name. Accepts exactly
    ///     <c>meshes\terrain\&lt;world&gt;\objects\&lt;world&gt;.&lt;L&gt;.&lt;x&gt;.&lt;y&gt;.bto</c> with either separator,
    ///     ASCII case folded, and L, x and y written as canonical invariant-culture integers (no plus sign, no leading
    ///     zero, no "-0").
    /// </summary>
    /// <param name="worldEditorId">The world's EditorID.</param>
    /// <param name="path">The entry name.</param>
    /// <param name="key">The parsed key.</param>
    /// <returns>True when the name is a block of this world.</returns>
    public static bool TryParseEntryName(string worldEditorId, string path, out ObjectLodBlockKey key)
    {
        key = default;
        if (string.IsNullOrEmpty(worldEditorId) || string.IsNullOrEmpty(path) ||
            !IsInWorldObjectsFolder(worldEditorId, path))
        {
            return false;
        }

        var file = path.AsSpan(FolderPrefixLength(worldEditorId));
        if (file.Length <= worldEditorId.Length + 1 || !AsciiEqualsIgnoreCase(file[..worldEditorId.Length], worldEditorId) ||
            file[worldEditorId.Length] != '.')
        {
            return false;
        }

        var rest = file[(worldEditorId.Length + 1)..];
        Span<Range> parts = stackalloc Range[5];
        if (rest.Split(parts, '.') != 4 ||
            !rest[parts[3]].Equals(BlockExtension, StringComparison.OrdinalIgnoreCase) ||
            !TryParseCanonical(rest[parts[0]], out var level) || level <= 0 ||
            !TryParseCanonical(rest[parts[1]], out var x) || !TryParseCanonical(rest[parts[2]], out var y))
        {
            return false;
        }

        key = new ObjectLodBlockKey(level, x, y);
        return true;
    }

    /// <summary>
    ///     True when <paramref name="path" /> lies directly in <c>meshes\terrain\&lt;world&gt;\objects\</c> and ends in
    ///     <c>.bto</c> (either separator, ASCII case folded), whether or not the file name parses: an archive index
    ///     refuses such a name with its reason instead of dropping it.
    /// </summary>
    /// <param name="worldEditorId">The world's EditorID.</param>
    /// <param name="path">The entry name.</param>
    /// <returns>True for a <c>.bto</c> in the world's objects folder.</returns>
    public static bool IsInWorldObjectsFolder(string worldEditorId, string path)
    {
        if (string.IsNullOrEmpty(worldEditorId) || string.IsNullOrEmpty(path))
        {
            return false;
        }

        var prefix = FolderPrefix(worldEditorId);
        if (path.Length <= prefix.Length || !path.EndsWith("." + BlockExtension, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!AsciiEqualsIgnoreCase(path.AsSpan(0, prefix.Length), prefix))
        {
            return false;
        }

        var file = path.AsSpan(prefix.Length);
        return file.IndexOfAny('\\', '/') < 0;
    }

    /// <summary>
    ///     True when the key is a block of <paramref name="settings" />' grid: its level is a node level
    ///     (<see cref="ObjectLodSettings.IsNodeLevel" />) from the minimum to the maximum level, its SW cell is a multiple
    ///     of the level away from the grid origin on both axes (the remainder test is exact for negative offsets too), and
    ///     the block lies inside the grid.
    /// </summary>
    /// <param name="settings">The world's grid.</param>
    /// <param name="reason">Why the key is not a block of the grid.</param>
    /// <returns>True when aligned and inside.</returns>
    public bool IsAligned(ObjectLodSettings settings, [NotNullWhen(false)] out string? reason)
    {
        if (!ObjectLodSettings.IsNodeLevel(Level) || Level < settings.MinLevel || Level > settings.MaxLevel)
        {
            reason = string.Create(CultureInfo.InvariantCulture,
                $"level {Level} is not a node level from {settings.MinLevel} to {settings.MaxLevel}");
            return false;
        }

        if (((long)X - settings.SwX) % Level != 0 || ((long)Y - settings.SwY) % Level != 0)
        {
            reason = string.Create(CultureInfo.InvariantCulture,
                $"cell ({X}, {Y}) is not aligned to level {Level} from the origin ({settings.SwX}, {settings.SwY})");
            return false;
        }

        if (!settings.Contains(this))
        {
            reason = string.Create(CultureInfo.InvariantCulture,
                $"the level {Level} block at ({X}, {Y}) lies outside the {settings.GridCells}-cell grid");
            return false;
        }

        reason = null;
        return true;
    }

    /// <summary>
    ///     The block one level up that holds this one: level 2L, its SW cell floor-aligned to the grid origin, or null
    ///     at the maximum level.
    /// </summary>
    /// <param name="settings">The world's grid.</param>
    /// <returns>The parent key, or null at the root level.</returns>
    public ObjectLodBlockKey? ParentKey(ObjectLodSettings settings)
    {
        var level = (long)Level * 2;
        if (level > settings.MaxLevel)
        {
            return null;
        }

        var x = settings.SwX + FloorDivide((long)X - settings.SwX, level) * level;
        var y = settings.SwY + FloorDivide((long)Y - settings.SwY, level) * level;
        return new ObjectLodBlockKey((int)level, (int)x, (int)y);
    }

    /// <summary>
    ///     The four blocks one level down, in the selection's visit order: south-west, south-east, north-west, north-east
    ///     (+Y is north). Empty when the level cannot be halved.
    /// </summary>
    /// <returns>The children.</returns>
    public ObjectLodBlockKey[] ChildKeys()
    {
        if (Level < 2 || (Level & 1) != 0)
        {
            return [];
        }

        var half = Level / 2;
        return
        [
            new ObjectLodBlockKey(half, X, Y),
            new ObjectLodBlockKey(half, X + half, Y),
            new ObjectLodBlockKey(half, X, Y + half),
            new ObjectLodBlockKey(half, X + half, Y + half)
        ];
    }

    /// <summary>The block's square in world units, [X cs, (X + L) cs] by [Y cs, (Y + L) cs], in float32.</summary>
    /// <param name="cellSize">The world's cell size (4096 in Fallout 76).</param>
    /// <returns>The square's south-west and north-east corners.</returns>
    public (Vector2 Min, Vector2 Max) Square(float cellSize)
    {
        var min = new Vector2(X * cellSize, Y * cellSize);
        var side = Level * cellSize;
        return (min, new Vector2(min.X + side, min.Y + side));
    }

    /// <summary>The block's center in world units (claim B2: the InstancedShapes node's translation).</summary>
    /// <param name="cellSize">The world's cell size.</param>
    /// <returns>((X + L / 2) cs, (Y + L / 2) cs).</returns>
    public Vector2 Center(float cellSize)
    {
        var half = Level * cellSize * 0.5f;
        return new Vector2(X * cellSize + half, Y * cellSize + half);
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Level}.{X}.{Y}");
    }

    private static string FolderPrefix(string worldEditorId)
    {
        return "meshes\\terrain\\" + worldEditorId + "\\objects\\";
    }

    private static int FolderPrefixLength(string worldEditorId)
    {
        return FolderPrefix(worldEditorId).Length;
    }

    /// <summary>
    ///     Compares two names with <c>/</c> read as <c>\</c> and only the ASCII letters case folded, as the block index
    ///     matches entry names.
    /// </summary>
    private static bool AsciiEqualsIgnoreCase(ReadOnlySpan<char> left, ReadOnlySpan<char> right)
    {
        if (left.Length != right.Length)
        {
            return false;
        }

        for (var i = 0; i < left.Length; i++)
        {
            if (Fold(left[i]) != Fold(right[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static char Fold(char value)
    {
        return value switch
        {
            '/' => '\\',
            >= 'A' and <= 'Z' => (char)(value + ('a' - 'A')),
            _ => value
        };
    }

    private static bool TryParseCanonical(ReadOnlySpan<char> text, out int value)
    {
        if (!int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value))
        {
            return false;
        }

        Span<char> canonical = stackalloc char[16];
        return value.TryFormat(canonical, out var written, default, CultureInfo.InvariantCulture) &&
               text.SequenceEqual(canonical[..written]);
    }

    private static long FloorDivide(long value, long divisor)
    {
        var quotient = value / divisor;
        return value % divisor != 0 && (value < 0) != (divisor < 0) ? quotient - 1 : quotient;
    }
}
