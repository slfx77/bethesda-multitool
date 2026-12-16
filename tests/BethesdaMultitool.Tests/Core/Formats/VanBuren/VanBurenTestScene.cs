using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.VanBuren;

namespace BethesdaMultitool.Tests.Core.Formats.VanBuren;

/// <summary>
///     Writes a synthetic <c>8TRE</c> scene as the build's 39 scenes are laid out (measured December 15, 2026): one
///     octree node whose children are the leaves, a vertex buffer a leaf, and index words that nest material, light map
///     and texture. No game data is copied.
/// </summary>
internal sealed class VanBurenTestScene
{
    private readonly List<Leaf> _leaves = [new Leaf()];
    private readonly List<byte[]> _materials = [];

    /// <summary>The octree's box; the shipped ones equal the level grid's extent.</summary>
    public (Vector3 Minimum, Vector3 Maximum) Box { get; init; } = (Vector3.Zero, new Vector3(4, 4, 4));

    /// <summary>Bytes a triangle takes in <c>FLGS</c>: 1 or 4.</summary>
    public int FlagWidth { get; init; } = 1;

    /// <summary>The texture names.</summary>
    public List<string> Textures { get; } = [];

    /// <summary>The light map pages' names, which the file lists after the textures.</summary>
    public List<string> LightMaps { get; } = [];

    /// <summary>The lights.</summary>
    public List<VanBurenSceneLight> Lights { get; } = [];

    /// <summary>The lights of the half-unit cells that have any, by the cell's number from the high Z edge.</summary>
    public SortedDictionary<int, int[]> LightCells { get; } = [];

    /// <summary>How many bytes of the cells' table the file keeps; null keeps it whole.</summary>
    public int? LightTableLength { get; init; }

    /// <summary>Zero bytes after the octree: the near miss of a scene that reads to its end.</summary>
    public int ExtraBytes { get; init; }

    /// <summary>Adds a material.</summary>
    /// <param name="shader">The shader's name.</param>
    /// <param name="blend"><c>OPAQUE</c> or <c>ALPHABLEND</c>.</param>
    /// <param name="flags">The surface word.</param>
    /// <returns>The material's index.</returns>
    public int AddMaterial(string shader, string blend = "OPAQUE", uint flags = 0)
    {
        var record = new byte[196];
        BitConverter.GetBytes(7).CopyTo(record, 0);
        Encoding.ASCII.GetBytes(shader).CopyTo(record, 4);
        Encoding.ASCII.GetBytes(blend).CopyTo(record, 0x58);
        "CONCRETE"u8.CopyTo(record.AsSpan(0x68));
        BitConverter.GetBytes(flags).CopyTo(record, 0xC0);
        _materials.Add(record);
        return _materials.Count - 1;
    }

    /// <summary>Opens the next leaf; triangles go into the last one.</summary>
    public void NextLeaf()
    {
        _leaves.Add(new Leaf());
    }

    /// <summary>Adds one triangle.</summary>
    /// <param name="material">The material.</param>
    /// <param name="light">The light map's number from 1, or 0.</param>
    /// <param name="texture">The texture's number from 1, or 0.</param>
    /// <param name="flags">The triangle's surface word.</param>
    /// <param name="corners">The three corners.</param>
    public void AddTriangle(int material, int light, int texture, uint flags, params Corner[] corners)
    {
        var leaf = _leaves[^1];
        leaf.Triangles.Add((material, light, texture, flags, leaf.Corners.Count));
        leaf.Corners.AddRange(corners);
    }

    /// <summary>
    ///     Adds a level square that faces up: its picture spans it once, the picture's first row at the high Z edge,
    ///     which is the top of the map; the light map coordinate is the same.
    /// </summary>
    /// <param name="rectangle">The world rectangle: the low X and Z, then the high X and Z.</param>
    /// <param name="height">The height.</param>
    /// <param name="surface">Material, light map number, texture number.</param>
    /// <param name="flags">The triangles' surface word.</param>
    /// <param name="color">Every corner's color, 0xAARRGGBB.</param>
    /// <param name="facingDown">Whether the square faces down instead.</param>
    public void AddFloor((float X0, float Z0, float X1, float Z1) rectangle, float height,
        (int Material, int Light, int Texture) surface, uint flags = 0, uint color = 0xFFFF_FFFF,
        bool facingDown = false)
    {
        var (x0, z0, x1, z1) = rectangle;
        var lowLeft = new Corner(new Vector3(x0, height, z0), color, new Vector2(0, 1));
        var highLeft = new Corner(new Vector3(x0, height, z1), color, new Vector2(0, 0));
        var highRight = new Corner(new Vector3(x1, height, z1), color, new Vector2(1, 0));
        var lowRight = new Corner(new Vector3(x1, height, z0), color, new Vector2(1, 1));
        // Clockwise seen from above is a front in the engine's left-handed frame.
        if (facingDown)
        {
            (highLeft, lowRight) = (lowRight, highLeft);
        }

        AddTriangle(surface.Material, surface.Light, surface.Texture, flags, lowLeft, highLeft, highRight);
        AddTriangle(surface.Material, surface.Light, surface.Texture, flags, lowLeft, highRight, lowRight);
    }

    /// <summary>The scene's bytes.</summary>
    /// <returns>The file.</returns>
    public byte[] Build()
    {
        var triangles = _leaves.Sum(static leaf => leaf.Triangles.Count);
        // The file counts one byte a triangle in every length, whatever it stores.
        var missing = triangles * (FlagWidth - 1);
        var body = Join(Chunk("HEAD", Words(0, 0, 0, _leaves.Count + 1)), LightChunk(),
            LevelChunk(),
            Chunk("MATD", Join(Chunk("INFO", Words(_materials.Count)), [.. _materials.Select(Material)])),
            Chunk("TXTD", Join(Words(Textures.Count + 1, Textures.Count + LightMaps.Count + 1),
                [.. Textures.Concat(LightMaps).Select(Name)])),
            Chunk("VTXD", Join(Words(_leaves.Count), [.. _leaves.Select(Buffer)])),
            Chunk("TREE", Node(), missing));
        return Join("8TRE"u8.ToArray(), Words(body.Length - missing), body, new byte[ExtraBytes]);

        static byte[] Material(byte[] record)
        {
            return Chunk("MATR", record);
        }

        static byte[] Name(string name)
        {
            return Chunk("TXTR", Encoding.ASCII.GetBytes(name + "\0"));
        }
    }

    private byte[] LightChunk()
    {
        return Lights.Count == 0
            ? []
            : Chunk("LGTD", Join(Chunk("INFO", Words(Lights.Count)), [.. Lights.Select(static light => Chunk("LGTR",
                Join(Words(light.Spot ? 1 : 0, (int)light.Falloff), Floats(light.Color.X, light.Color.Y,
                    light.Color.Z, light.Position.X, light.Position.Y, light.Position.Z, light.Direction.X,
                    light.Direction.Y, light.Direction.Z, light.Intensity, light.Range, 1, light.InnerAngle,
                    light.OuterAngle))))]));
    }

    /// <summary>
    ///     The grid's size, then two dwords for every 32 cells (the byte at which their lists start and a mask of the
    ///     cells that have one, the first cell its highest bit) and the lists, whose top bit changes from one to the
    ///     next.
    /// </summary>
    private byte[] LevelChunk()
    {
        var columns = (int)((Box.Maximum.X - Box.Minimum.X) * 2);
        var rows = (int)((Box.Maximum.Z - Box.Minimum.Z) * 2);
        var entries = new uint[(columns * rows + 31) / 32 * 2];
        var lists = new List<ushort>();
        var marker = 0x8000;
        foreach (var (cell, lights) in LightCells)
        {
            if (entries[cell / 32 * 2 + 1] == 0)
            {
                entries[cell / 32 * 2] = (uint)(entries.Length * 4 + lists.Count * 2);
            }

            entries[cell / 32 * 2 + 1] |= 0x8000_0000 >> cell % 32;
            lists.AddRange(lights.Select(light => (ushort)(light | marker)));
            marker ^= 0x8000;
        }

        byte[] body = [.. entries.SelectMany(BitConverter.GetBytes), .. lists.SelectMany(BitConverter.GetBytes)];
        return Chunk("LVLD", Join(Chunk("INFO", Join(Words(columns, rows), Floats(0.5f, 0.5f))),
            Chunk("LVL0", body[..(LightTableLength ?? body.Length)])));
    }

    private byte[] Node()
    {
        var pointers = new int[8];
        for (var child = 0; child < _leaves.Count; child++)
        {
            pointers[child] = 0x1000 + child;
        }

        var leaves = Join([], [.. _leaves.Select(LeafChunk)]);
        return Chunk("NODE", Join(Chunk("INFO", Join(BoxFloats(), Words(0, 0), Words(pointers))), leaves),
            _leaves.Sum(static leaf => leaf.Triangles.Count) * (FlagWidth - 1));
    }

    private byte[] LeafChunk(Leaf leaf, int index)
    {
        var missing = leaf.Triangles.Count * (FlagWidth - 1);
        var flags = leaf.Triangles.SelectMany(triangle => BitConverter.GetBytes(triangle.Flags).Take(FlagWidth))
            .ToArray();
        var indices = leaf.Words().SelectMany(BitConverter.GetBytes).ToArray();
        return Chunk("LEAF", Join(Chunk("INFO", Join(BoxFloats(), Words(index, 0))),
            Chunk("IDXD", Join(Chunk("IDXS", indices), Chunk("FLGS", flags, missing)), missing)), missing);
    }

    private byte[] BoxFloats()
    {
        return Floats(Box.Minimum.X, Box.Minimum.Y, Box.Minimum.Z, Box.Maximum.X, Box.Maximum.Y, Box.Maximum.Z);
    }

    private static byte[] Buffer(Leaf leaf)
    {
        return Chunk("VTXB", Join(Words(leaf.Corners.Count),
            Chunk("XYZ ", Join([], [.. leaf.Corners.Select(static corner => Floats(corner.Position.X, corner.Position.Y,
                corner.Position.Z))])),
            Chunk("NRML", Join([], [.. leaf.Corners.Select(static _ => Floats(0, 1, 0))])),
            Chunk("DIFU", Join([], [.. leaf.Corners.Select(static corner => BitConverter.GetBytes(corner.Color))])),
            Chunk("TXUV", Join([], [.. leaf.Corners.Select(static corner => Floats(corner.Picture.X,
                corner.Picture.Y))])),
            Chunk("LMUV", Join([], [.. leaf.Corners.Select(static corner => Floats(corner.Picture.X,
                corner.Picture.Y))]))));
    }

    /// <summary>A chunk; <paramref name="missing" /> bytes of the body are left out of its stated length.</summary>
    private static byte[] Chunk(string tag, byte[] body, int missing = 0)
    {
        return Join(Encoding.ASCII.GetBytes(tag), Words(body.Length - missing), body);
    }

    private static byte[] Words(params int[] values)
    {
        return [.. values.SelectMany(BitConverter.GetBytes)];
    }

    private static byte[] Floats(params float[] values)
    {
        return [.. values.SelectMany(BitConverter.GetBytes)];
    }

    private static byte[] Join(byte[] first, params byte[][] parts)
    {
        return [.. first, .. parts.SelectMany(static part => part)];
    }

    /// <summary>One corner of a triangle.</summary>
    /// <param name="Position">The position, Y up.</param>
    /// <param name="Color">The color, 0xAARRGGBB.</param>
    /// <param name="Picture">The texture and light map coordinate.</param>
    internal readonly record struct Corner(Vector3 Position, uint Color, Vector2 Picture);

    private sealed class Leaf
    {
        public List<Corner> Corners { get; } = [];

        public List<(int Material, int Light, int Texture, uint Flags, int First)> Triangles { get; } = [];

        /// <summary>The index words: runs of one texture in a light map in a material, in triangle order.</summary>
        public IEnumerable<ushort> Words()
        {
            return Group(Triangles, static triangle => triangle.Material, 0x8000,
                byMaterial => Group(byMaterial, static triangle => triangle.Light, 0x4000, Runs));
        }

        private static IEnumerable<ushort> Group(
            IReadOnlyList<(int Material, int Light, int Texture, uint Flags, int First)> triangles,
            Func<(int Material, int Light, int Texture, uint Flags, int First), int> key, int mark,
            Func<IReadOnlyList<(int Material, int Light, int Texture, uint Flags, int First)>,
                IEnumerable<ushort>> body)
        {
            foreach (var group in Consecutive(triangles, key))
            {
                var words = body(group).ToList();
                yield return (ushort)(mark | key(group[0]));
                yield return (ushort)words.Count;
                foreach (var word in words)
                {
                    yield return word;
                }
            }
        }

        private static IEnumerable<ushort> Runs(
            IReadOnlyList<(int Material, int Light, int Texture, uint Flags, int First)> triangles)
        {
            foreach (var run in Consecutive(triangles, static triangle => triangle.Texture))
            {
                var count = run.Count * 3;
                yield return (ushort)run[0].Texture;
                yield return (ushort)count;
                foreach (var triangle in run)
                {
                    for (var corner = 0; corner < 3; corner++)
                    {
                        yield return (ushort)(triangle.First + corner);
                    }
                }

                if ((count & 1) != 0)
                {
                    yield return 0xABAB;
                }
            }
        }

        private static IEnumerable<List<T>> Consecutive<T>(IEnumerable<T> items, Func<T, int> key)
        {
            var group = new List<T>();
            foreach (var item in items)
            {
                if (group.Count > 0 && key(group[0]) != key(item))
                {
                    yield return group;
                    group = [];
                }

                group.Add(item);
            }

            if (group.Count > 0)
            {
                yield return group;
            }
        }
    }
}
