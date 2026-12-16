using System.Buffers.Binary;
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>How a placed light weakens with distance: the second number of its record.</summary>
internal enum VanBurenLightFalloff
{
    /// <summary>It does not, up to 5,000 units.</summary>
    None = 0,

    /// <summary>To a twentieth at its range, where it ends.</summary>
    WithinRange = 1,

    /// <summary>Its range over the distance, ending at 20 times the range.</summary>
    Inverse = 2,

    /// <summary>The same squared; the game takes any other number for this one.</summary>
    InverseSquare = 3
}

/// <summary>
///     A light that a scene places (<c>LGTR</c>, 64 bytes) and what it adds to a vertex. <c>F3.exe</c> hands it to
///     Direct3D 9 as a light without ambient or specular color (<c>0x4BE880</c>), so this is Direct3D's own formula.
/// </summary>
/// <param name="Spot">Whether it is a spot light rather than a point light.</param>
/// <param name="Falloff">How it weakens with distance.</param>
/// <param name="Color">Its color.</param>
/// <param name="Position">Its position in world units.</param>
/// <param name="Direction">Where a spot light looks; a point light stores no number here.</param>
/// <param name="Intensity">What its color is multiplied by.</param>
/// <param name="Range">Its stored range, which every falloff reads in its own way.</param>
/// <param name="InnerAngle">Half the angle of a spot light's full cone, in radians.</param>
/// <param name="OuterAngle">Half the angle at which a spot light ends, in radians.</param>
internal sealed record VanBurenSceneLight(
    bool Spot,
    VanBurenLightFalloff Falloff,
    Vector3 Color,
    Vector3 Position,
    Vector3 Direction,
    float Intensity,
    float Range,
    float InnerAngle,
    float OuterAngle)
{
    /// <summary>The distance at which the light ends.</summary>
    public float Reach => Falloff switch
    {
        VanBurenLightFalloff.None => 5000,
        VanBurenLightFalloff.WithinRange => Range,
        VanBurenLightFalloff.Inverse => 20 * Range,
        _ => MathF.Sqrt(20) * Range
    };

    /// <summary>The light that a white vertex takes from it.</summary>
    /// <param name="point">The vertex, in world units.</param>
    /// <param name="normal">Its normal, turned but not made a unit long: the game does not ask for that.</param>
    /// <returns>Red, green and blue; nothing beyond the light's reach or on a side that looks away.</returns>
    public Vector3 At(Vector3 point, Vector3 normal)
    {
        var toLight = Position - point;
        var distance = toLight.Length();
        if (!(distance > 0) || distance > Reach)
        {
            return Vector3.Zero;
        }

        toLight /= distance;
        var facing = Vector3.Dot(normal, toLight);
        return facing > 0 ? Color * (Intensity * facing * Weakened(distance) * (Spot ? Cone(toLight) : 1)) : default;
    }

    private float Weakened(float distance)
    {
        return Falloff switch
        {
            VanBurenLightFalloff.None => 1,
            VanBurenLightFalloff.WithinRange => 1 / (1 + 19 * distance / Range),
            VanBurenLightFalloff.Inverse => Range / distance,
            _ => Range * Range / (distance * distance)
        };
    }

    private float Cone(Vector3 toLight)
    {
        var along = -Vector3.Dot(toLight, Vector3.Normalize(Direction));
        var outer = MathF.Cos(OuterAngle);
        return along <= outer ? 0 : Math.Min(1, (along - outer) / (MathF.Cos(InnerAngle) - outer));
    }
}

/// <summary>
///     Which of a scene's lights reach each half-unit cell of its floor (<c>LVLD</c>: <c>INFO</c>, then <c>LVL0</c>).
///     The game asks it every frame for the cell that a placed object stands in and lights the whole object with the
///     answer (<c>F3.exe</c>, <c>0x545AA0</c> and <c>0x5AFCE0</c>).
/// </summary>
/// <remarks>
///     <para>
///         <c>LVL0</c> opens with two dwords for every 32 cells: where their lists start, in bytes from the start of
///         the body, and a mask, its highest bit the first cell, of the cells that have a list. The lists follow, u16
///         light numbers; the top bit is the same within a list and changes from one to the next.
///     </para>
///     <para>
///         ⚠ The first row of cells lies on the scene's HIGH Z edge, unlike the walk grid's. Read from the other edge,
///         632,000 of the 797,000 cells that name a light of limited range lie beyond it; read this way, none.
///     </para>
/// </remarks>
internal sealed class VanBurenSceneLightGrid
{
    private const ushort Marker = 0x8000;
    private readonly byte[] _body;
    private readonly Vector2 _cell;
    private readonly int _columns;
    private readonly Vector3 _maximum;
    private readonly Vector3 _minimum;
    private readonly int _rows;

    private VanBurenSceneLightGrid((int Columns, int Rows) size, Vector2 cell, (Vector3 Low, Vector3 High) box,
        byte[] body)
    {
        (_columns, _rows) = size;
        _cell = cell;
        (_minimum, _maximum) = box;
        _body = body;
    }

    /// <summary>Reads the grid of a scene.</summary>
    /// <param name="bytes">The whole member.</param>
    /// <param name="scene">Its chunks.</param>
    /// <param name="minimum">The lower corner of the octree's box.</param>
    /// <param name="maximum">The upper corner of the octree's box.</param>
    /// <returns>The grid, or null for a scene without one, whose objects take no placed light.</returns>
    /// <exception cref="InvalidDataException">The chunk is too short for the cells that it declares.</exception>
    public static VanBurenSceneLightGrid? Read(ReadOnlySpan<byte> bytes, VanBurenSceneFile scene, Vector3 minimum,
        Vector3 maximum)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (!VanBurenSceneFile.TryReadLevelGrid(bytes, scene, out var columns, out var rows, out var cellX,
                out var cellZ) || scene.Find("LVLD") is not { } chunk)
        {
            return null;
        }

        var body = VanBurenSceneFile.Read(bytes, chunk);
        var at = VanBurenSceneFile.ChunkHeaderLength + BinaryPrimitives.ReadUInt32LittleEndian(body[4..]);
        if (at + VanBurenSceneFile.ChunkHeaderLength > body.Length ||
            !body.Slice((int)at, 4).SequenceEqual("LVL0"u8))
        {
            throw new InvalidDataException(scene.Name + ": the LVLD chunk holds no LVL0.");
        }

        var length = BinaryPrimitives.ReadUInt32LittleEndian(body[((int)at + 4)..]);
        var lists = body[((int)at + VanBurenSceneFile.ChunkHeaderLength)..];
        if (length > lists.Length || ((long)columns * rows + 31) / 32 * 8 > length)
        {
            throw new InvalidDataException(
                $"{scene.Name}: LVL0 states {length} bytes for {columns} by {rows} cells in {lists.Length}.");
        }

        return new VanBurenSceneLightGrid((columns, rows), new Vector2(cellX, cellZ), (minimum, maximum),
            lists[..(int)length].ToArray());
    }

    /// <summary>The lights of the cell that a point stands in, as places in the scene's list.</summary>
    /// <param name="position">The point, in world units; its height does not count.</param>
    /// <returns>The lights, none outside the scene's box.</returns>
    /// <exception cref="InvalidDataException">The cell's list runs past the chunk.</exception>
    public IReadOnlyList<int> At(Vector3 position)
    {
        if (!(position.X >= _minimum.X && position.X < _maximum.X && position.Z >= _minimum.Z &&
              position.Z < _maximum.Z))
        {
            return [];
        }

        // As the game: to the nearest line of cells, so that the last half cell of a row reads the next row's first.
        var index = (int)((_maximum.Z - position.Z) / _cell.Y + 0.5f) * (long)_columns +
                    (int)((position.X - _minimum.X) / _cell.X + 0.5f);
        return index < (long)_columns * _rows ? Lists((int)index) : [];
    }

    private List<int> Lists(int index)
    {
        var entry = index / 32 * 8;
        var mask = BinaryPrimitives.ReadUInt32LittleEndian(_body.AsSpan(entry + 4));
        var bit = index % 32;
        if ((mask & (0x8000_0000 >> bit)) == 0)
        {
            return [];
        }

        var at = (long)BinaryPrimitives.ReadUInt32LittleEndian(_body.AsSpan(entry));
        var marker = Word(at) & Marker;
        // One list for every cell before this one that has any.
        for (var skip = BitOperations.PopCount(mask >> (31 - bit)) - 1; skip > 0; skip--)
        {
            while ((Word(at) & Marker) == marker)
            {
                at += 2;
            }

            marker ^= Marker;
        }

        var lights = new List<int>();
        do
        {
            lights.Add(Word(at) & ~Marker);
            at += 2;
        } while (at + 2 <= _body.Length && (Word(at) & Marker) == marker);

        return lights;
    }

    private int Word(long at)
    {
        return at + 2 <= _body.Length
            ? BinaryPrimitives.ReadUInt16LittleEndian(_body.AsSpan((int)at))
            : throw new InvalidDataException("A cell's list of lights runs past the LVL0 chunk.");
    }
}
