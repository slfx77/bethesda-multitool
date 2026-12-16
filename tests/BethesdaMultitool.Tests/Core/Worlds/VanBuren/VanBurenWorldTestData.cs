using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Worlds.VanBuren;
using BethesdaMultitool.Tests.Core.Formats.VanBuren;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.VanBuren;

/// <summary>
///     A synthetic Van Buren install on disk with levels in its <c>Maps.grp</c>: map files, scenes, walk grids and
///     pictures named by <c>resource.rht</c> as the build names its own (a map's index name differs from the stem its
///     header states). No game data is copied.
/// </summary>
internal sealed class VanBurenWorldTestData : IDisposable
{
    private readonly List<(string Group, uint Index, uint Type, string Name)> _index = [];
    private readonly List<byte[]> _maps = [];

    private readonly List<(string Group, string? Name, byte[] Payload)> _templates = [];
    private bool _written;

    /// <summary>The install folder; nothing is written before <see cref="Open" />.</summary>
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "bmt-van-buren-" + Guid.NewGuid().ToString("N"));

    /// <summary>The string table, id 1 first.</summary>
    public List<string> Strings { get; } = [];

    /// <inheritdoc />
    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, true);
        }
    }

    /// <summary>Adds a member of <c>Maps.grp</c>.</summary>
    /// <param name="type">Its type in the index.</param>
    /// <param name="name">Its name in the index.</param>
    /// <param name="bytes">Its bytes.</param>
    /// <returns>This install.</returns>
    public VanBurenWorldTestData Add(uint type, string name, byte[] bytes)
    {
        _index.Add(("Maps", (uint)_maps.Count, type, name));
        _maps.Add(bytes);
        return this;
    }

    /// <summary>Adds a placed object's template whose English name is the string of an id.</summary>
    /// <param name="group">Its group, for example <c>_CRT</c>.</param>
    /// <param name="name">Its name.</param>
    /// <param name="nameId">The string id, or 0 for none.</param>
    /// <param name="model">The model it names; no install holds the one it names by default.</param>
    public void AddTemplate(string group, string name, uint nameId, string model = "model.b3d")
    {
        AddTemplate(group, name, VanBurenSyntheticInstall.Template(model, "", "", [nameId, 0, 0, 0, 0, 0]));
    }

    /// <summary>Adds a placed object's template.</summary>
    /// <param name="group">Its group.</param>
    /// <param name="name">Its name.</param>
    /// <param name="bytes">Its bytes.</param>
    public void AddTemplate(string group, string name, byte[] bytes)
    {
        _templates.Add((group, name, bytes));
    }

    /// <summary>Writes the install and opens its levels.</summary>
    /// <param name="generation">The source generation.</param>
    /// <returns>The source; the caller disposes it.</returns>
    public VanBurenWorldSource Open(long generation = 0)
    {
        Write();
        return VanBurenWorldSource.Open(Root, generation);
    }

    /// <summary>Writes the install once.</summary>
    public void Write()
    {
        if (_written)
        {
            return;
        }

        _written = true;
        VanBurenSyntheticInstall.Write(Root, Strings, _templates);
        File.WriteAllBytes(Path.Combine(Root, "data", "Maps.grp"), VanBurenSyntheticInstall.Archive(_maps));
        var positions = new Dictionary<string, uint>(StringComparer.Ordinal);
        foreach (var (group, name, _) in _templates)
        {
            var at = positions.GetValueOrDefault(group);
            positions[group] = at + 1;
            _index.Add((group, at, VanBurenSyntheticInstall.Groups.Single(known => known.Stem == group).TypeId, name!));
        }

        File.WriteAllBytes(Path.Combine(Root, "resource.rht"), VanBurenSyntheticInstall.ResourceIndex(_index));
    }

    /// <summary>Reads one level of the install.</summary>
    /// <param name="source">The source.</param>
    /// <param name="stem">The level's stem.</param>
    /// <returns>The level.</returns>
    public static async Task<VanBurenWorldLevel> LevelAsync(VanBurenWorldSource source, string stem)
    {
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);
        Assert.True(source.TryGetLevel(VanBurenWorldIds.Level(stem), out var file), stem + " is not listed");
        return await source.LoadLevelAsync(file, token);
    }

    /// <summary>A map file.</summary>
    /// <param name="stem">The stem its header states.</param>
    /// <param name="ambient">The header's first color, the ambient light.</param>
    /// <param name="chunks">The chunks after the header.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Map(string stem, (byte Red, byte Green, byte Blue) ambient, params byte[][] chunks)
    {
        return Join(Chunk("EMAP", 5, Join(new byte[4], Text(stem + ".8"), Text(stem + ".rle"), Text(stem + "_AM.tga"),
            Text(string.Empty), [ambient.Red, ambient.Green, ambient.Blue], [0], [0, 0, 0, 0x80], [0], [0], [0, 0, 0],
            Floats(250, 500, 1))), chunks);
    }

    /// <summary>A placed object.</summary>
    /// <param name="template">Its template, for example <c>CrittersCow.CRT</c>.</param>
    /// <param name="position">Its position.</param>
    /// <param name="yaw">Its first rotation angle, in radians.</param>
    /// <returns>The chunk.</returns>
    public static byte[] Entity(string template, Vector3 position, float yaw = 0)
    {
        return Chunk("EME2", 0, Join(Text(template), Point(position), Floats(yaw, 0, 0), [1],
            Chunk("EEOV", 2, Join(Text("Instance_000"), new byte[11]))));
    }

    /// <summary>A trigger area that leads to another map.</summary>
    /// <param name="destination">The map it leads to.</param>
    /// <param name="corners">Its corners.</param>
    /// <returns>The two chunks.</returns>
    public static byte[] Exit(string destination, params Vector3[] corners)
    {
        return Join(Chunk("EMTR", 0, Join(Dwords(0, (uint)corners.Length), [.. corners.Select(Point)])),
            Chunk("ETTR", 1, Join(Text(destination), [0, 0])));
    }

    /// <summary>The six entry point slots, the unused ones at zero.</summary>
    /// <param name="points">The used ones.</param>
    /// <returns>The chunk.</returns>
    public static byte[] EntryPoints(params Vector3[] points)
    {
        return Chunk("EMEP", 0, Join([1, .. points.Concat(new Vector3[6 - points.Length]).SelectMany(Point)],
            new byte[24]));
    }

    /// <summary>The rectangle that the camera's target stays in.</summary>
    /// <param name="left">The low X.</param>
    /// <param name="top">The high Z.</param>
    /// <param name="right">The high X.</param>
    /// <param name="bottom">The low Z.</param>
    /// <returns>The chunk.</returns>
    public static byte[] Camera(float left, float top, float right, float bottom)
    {
        return Chunk("ECAM", 0, Floats(left, top, right, bottom));
    }

    /// <summary>A path of way points.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="points">Its points.</param>
    /// <returns>The chunk.</returns>
    public static byte[] PathOf(string name, params Vector3[] points)
    {
        return Chunk("EPTH", 0, Join(Join(Text(name), Dwords((uint)points.Length)),
            [.. points.Select(static point => Join(Point(point), new byte[12]))]));
    }

    /// <summary>The navigation points.</summary>
    /// <param name="points">Each point's position and its links, at most five.</param>
    /// <returns>The chunk.</returns>
    public static byte[] NavPoints(params (Vector3 Position, byte[] Links)[] points)
    {
        return Chunk("EMNP", 0, Join(Dwords((uint)points.Length), [.. points.Select(static point => Join([1],
            Point(point.Position), new byte[12], point.Links,
            Enumerable.Repeat((byte)0xFF, 5 - point.Links.Length).ToArray()))]));
    }

    /// <summary>A walk grid, one run a cell.</summary>
    /// <param name="width">The columns.</param>
    /// <param name="height">The rows.</param>
    /// <param name="value">The value of column x, stored row y.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Grid(int width, int height, Func<int, int, byte> value)
    {
        var bytes = new List<byte>(Dwords((uint)width, (uint)height));
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                bytes.AddRange(Dwords(1));
                bytes.Add(value(x, y));
            }
        }

        return [.. bytes];
    }

    /// <summary>A 32-bit TGA whose first row is the picture's top one.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="texel">The color of column x, row y, 0xAARRGGBB.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Picture(int width, int height, Func<int, int, uint> texel)
    {
        var bytes = new byte[18 + width * height * 4];
        bytes[2] = 2;
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(12), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(14), (ushort)height);
        bytes[16] = 32;
        bytes[17] = 0x28;
        for (var index = 0; index < width * height; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(18 + index * 4), texel(index % width, index / width));
        }

        return bytes;
    }

    /// <summary>A picture of one color.</summary>
    /// <param name="color">The color, 0xAARRGGBB.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Picture(uint color)
    {
        return Picture(2, 2, (_, _) => color);
    }

    /// <summary>The type ids the fixture uses, by their names in the index reader.</summary>
    internal static class Types
    {
        /// <summary>A model.</summary>
        public const uint Mesh = VanBurenResourceIndex.MeshType;

        /// <summary>A picture.</summary>
        public const uint Texture = VanBurenResourceIndex.TextureType;

        /// <summary>A scene.</summary>
        public const uint Scene = VanBurenResourceIndex.SceneType;

        /// <summary>A map file.</summary>
        public const uint Map = VanBurenResourceIndex.MapType;

        /// <summary>A walk grid.</summary>
        public const uint Grid = VanBurenResourceIndex.WalkGridType;
    }

    private static byte[] Chunk(string tag, uint version, byte[] body)
    {
        return Join(Encoding.ASCII.GetBytes(tag), Dwords(version, (uint)body.Length + 12), body);
    }

    private static byte[] Text(string text)
    {
        return Join(BitConverter.GetBytes((ushort)text.Length), Encoding.ASCII.GetBytes(text));
    }

    private static byte[] Point(Vector3 point)
    {
        return Floats(point.X, point.Y, point.Z);
    }

    private static byte[] Floats(params float[] values)
    {
        return [.. values.SelectMany(BitConverter.GetBytes)];
    }

    private static byte[] Dwords(params uint[] values)
    {
        return [.. values.SelectMany(BitConverter.GetBytes)];
    }

    private static byte[] Join(byte[] first, params byte[][] parts)
    {
        return [.. first, .. parts.SelectMany(static part => part)];
    }
}
