using System.Globalization;
using System.IO.Compression;
using System.Text;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Tests.Core.Formats.Travels.JavaClass;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     Synthetic Stormhold and Dawnstar installs for the world adapter, written from the readers' documented BIG-endian
///     layouts (no production writer produces a byte of them), as a JAR or as the directory it was unpacked into.
/// </summary>
/// <remarks>
///     <para>
///         <b>The two-arm graph</b> (<see cref="TwoArmRows" />), not retail's: the hub (map 1) links north to map 2 and
///         east to map 20. Arm A runs north from the hub, maps 2 to 19, each linked south to the one before and north
///         to the one after, exit code 1 (N) and return code 3 (S), map 19 with no exit. Arm B starts east of the hub
///         at map 20 (return code 4, W; exit 1) and runs north, maps 21 to 37 like arm A, map 37 with no exit. Maps 2
///         and 21 are linked across their shared edge (2's E, 21's W) with no doorway on either side. Placed: arm A in
///         slot column 0 (map k at row 1 - k), arm B in column 1 (map 20 at row 0, map k at row 20 - k); 37 links, 36
///         of them passages; 74 doorways (4 hub openings, 34 onward, 36 return); bounds (0, -630) to (70, 35).
///     </para>
///     <para>
///         <b>Names</b> (<see cref="DungeonNames" />): the hub "Base" / "Camp", map k "Hall" / k, but map 36 two empty
///         lines and map 37 "Last" / "" (so the labels fall back and join as the records do).
///     </para>
///     <para>
///         <b>Files.</b> Stormhold: the install markers <c>ESGame.class</c>, <c>charin.dat</c> and
///         <c>monsterfilenamesin.dat</c> (placeholder bytes: the adapter never reads them), <c>geomin.dat</c> and
///         <c>dungnamesin.dat</c>, all loose. Dawnstar: <c>ESGame.class</c>, <c>datfiles.lmp</c> holding
///         <c>geomin.dat</c> and a placeholder <c>charin.dat</c>, and <c>imgfiles.lmp</c> holding one placeholder
///         member (both real lumps, so an unpacked install mounts them).
///     </para>
///     <para>
///         <b>Class files.</b> Dawnstar's <c>ESGame.class</c> is the 2-byte placeholder, which the search for the map
///         names lists as not read, so a Dawnstar install keeps numbered maps; a named install adds <c>zz.class</c>
///         (<see cref="NameClass" />: class <c>zz</c>, field <c>q</c>, the names of <see cref="LiteralName" />).
///     </para>
/// </remarks>
internal static class TravelsWorldTestData
{
    /// <summary>Maps in the graph, as the engine hard-codes it.</summary>
    public const int MapCount = TravelsGeometryTable.RowCount;

    /// <summary>The 37 rows of the two-arm graph: N, E, S, W, exit code, return code.</summary>
    /// <returns>A new array the caller may change.</returns>
    public static sbyte[][] TwoArmRows()
    {
        var rows = new sbyte[MapCount][];
        rows[0] = [2, 20, -1, -1, -1, -1];
        for (var id = 2; id <= 19; id++)
        {
            rows[id - 1] = [(sbyte)(id < 19 ? id + 1 : -1), (sbyte)(id == 2 ? 21 : -1), (sbyte)(id - 1), -1,
                (sbyte)(id < 19 ? 1 : -1), 3];
        }

        rows[19] = [21, -1, -1, 1, 1, 4];
        for (var id = 21; id <= 37; id++)
        {
            rows[id - 1] = [(sbyte)(id < 37 ? id + 1 : -1), -1, (sbyte)(id - 1), (sbyte)(id == 21 ? 2 : -1),
                (sbyte)(id < 37 ? 1 : -1), 3];
        }

        return rows;
    }

    /// <summary>Writes rows as <c>geomin.dat</c>: 37 x 6 signed bytes, row-major.</summary>
    /// <param name="rows">The rows.</param>
    /// <returns>The 222 bytes.</returns>
    public static byte[] Geomin(sbyte[][] rows)
    {
        return rows.SelectMany(static row => row.Select(static value => unchecked((byte)value))).ToArray();
    }

    /// <summary>The two-arm graph parsed by the production reader.</summary>
    /// <param name="rows">The rows, or null for <see cref="TwoArmRows" />.</param>
    /// <returns>The table.</returns>
    public static TravelsGeometryTable Graph(sbyte[][]? rows = null)
    {
        return TravelsGeometryTable.Parse(Geomin(rows ?? TwoArmRows()), "geomin.dat");
    }

    /// <summary>The name pair of a map (see the type remarks).</summary>
    /// <param name="id">The map id.</param>
    /// <returns>The two lines.</returns>
    public static (string First, string Second) NameLines(int id)
    {
        return id switch
        {
            1 => ("Base", "Camp"),
            36 => (string.Empty, string.Empty),
            37 => ("Last", string.Empty),
            _ => ("Hall", id.ToString(CultureInfo.InvariantCulture))
        };
    }

    /// <summary>Writes <c>dungnamesin.dat</c>: 37 pairs of Java <c>writeUTF</c> strings.</summary>
    /// <returns>The bytes.</returns>
    public static byte[] DungeonNames()
    {
        var bytes = new List<byte>();
        for (var id = 1; id <= MapCount; id++)
        {
            var (first, second) = NameLines(id);
            WriteUtf(bytes, first);
            WriteUtf(bytes, second);
        }

        return [.. bytes];
    }

    /// <summary>
    ///     Dawnstar-shaped names for a class literal: the hub "Frost Town", map k "Ice Cave k", but map 36 empty (its
    ///     label falls back to its number) and map 37 "Last Hall" (two words).
    /// </summary>
    /// <param name="id">The map id.</param>
    /// <returns>The name.</returns>
    public static string LiteralName(int id)
    {
        return id switch
        {
            1 => "Frost Town",
            36 => string.Empty,
            37 => "Last Hall",
            _ => "Ice Cave " + id.ToString(CultureInfo.InvariantCulture)
        };
    }

    /// <summary>
    ///     A class file whose class initializer stores the 37 <see cref="LiteralName" /> names in a static String[] field
    ///     of its own class, the shape of Dawnstar's <c>i.class</c>; its names default to <c>zz</c> and <c>q</c>, not the
    ///     retail <c>i</c> and <c>n</c>, so a search keyed on names would find nothing.
    /// </summary>
    /// <param name="className">The class's name.</param>
    /// <param name="fieldName">The field's name.</param>
    /// <returns>The class file.</returns>
    public static byte[] NameClass(string className = "zz", string fieldName = "q")
    {
        return JavaClassBytes.StringArrayClass(className, fieldName,
            Enumerable.Range(1, MapCount).Select(LiteralName).ToList());
    }

    /// <summary>A class file of the shape of <see cref="NameClass" /> (class <c>zz</c>, field <c>q</c>) storing the given names.</summary>
    /// <param name="names">The names in map order.</param>
    /// <returns>The class file.</returns>
    public static byte[] NameClassOf(List<string> names)
    {
        return JavaClassBytes.StringArrayClass("zz", "q", names);
    }

    /// <summary>Every file of a Stormhold install by relative path.</summary>
    /// <param name="geomin">The graph, or null to leave <c>geomin.dat</c> out.</param>
    /// <param name="names">Whether to ship <c>dungnamesin.dat</c>.</param>
    /// <returns>The files.</returns>
    public static Dictionary<string, byte[]> StormholdFiles(byte[]? geomin, bool names = true)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["ESGame.class"] = Placeholder,
            ["charin.dat"] = Placeholder,
            ["monsterfilenamesin.dat"] = Placeholder
        };
        if (geomin is not null)
        {
            files["geomin.dat"] = geomin;
        }

        if (names)
        {
            files["dungnamesin.dat"] = DungeonNames();
        }

        return files;
    }

    /// <summary>Every file of a Dawnstar install by relative path.</summary>
    /// <param name="geomin">The graph to put in <c>datfiles.lmp</c>.</param>
    /// <param name="extra">More files by relative path (a class file that names the maps), or null.</param>
    /// <returns>The files.</returns>
    public static Dictionary<string, byte[]> DawnstarFiles(byte[] geomin,
        IReadOnlyDictionary<string, byte[]>? extra = null)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["ESGame.class"] = Placeholder,
            ["datfiles.lmp"] = Lump([("charin.dat", Placeholder), ("geomin.dat", geomin)]),
            ["imgfiles.lmp"] = Lump([("icon.png", Placeholder)])
        };
        if (extra is not null)
        {
            foreach (var (path, bytes) in extra)
            {
                files[path] = bytes;
            }
        }

        return files;
    }

    /// <summary>Writes a Stormhold install as a JAR.</summary>
    /// <param name="geomin">The graph, or null for the two-arm graph.</param>
    /// <param name="names">Whether to ship <c>dungnamesin.dat</c>.</param>
    /// <returns>The install, which the caller disposes.</returns>
    public static Install StormholdJar(byte[]? geomin = null, bool names = true)
    {
        return WriteJar(StormholdFiles(geomin ?? Geomin(TwoArmRows()), names));
    }

    /// <summary>Writes a Stormhold install as the directory the JAR was unpacked into.</summary>
    /// <param name="geomin">The graph, or null for the two-arm graph.</param>
    /// <returns>The install, which the caller disposes.</returns>
    public static Install StormholdDirectory(byte[]? geomin = null)
    {
        return WriteDirectory(StormholdFiles(geomin ?? Geomin(TwoArmRows())));
    }

    /// <summary>Writes a Dawnstar install as a JAR.</summary>
    /// <param name="extra">More files by relative path (a class file that names the maps), or null.</param>
    /// <returns>The install, which the caller disposes.</returns>
    public static Install DawnstarJar(IReadOnlyDictionary<string, byte[]>? extra = null)
    {
        return WriteJar(DawnstarFiles(Geomin(TwoArmRows()), extra));
    }

    /// <summary>Writes a Dawnstar install as the directory the JAR was unpacked into.</summary>
    /// <param name="extra">More files by relative path (a class file that names the maps), or null.</param>
    /// <returns>The install, which the caller disposes.</returns>
    public static Install DawnstarDirectory(IReadOnlyDictionary<string, byte[]>? extra = null)
    {
        return WriteDirectory(DawnstarFiles(Geomin(TwoArmRows()), extra));
    }

    /// <summary>Writes files as a directory.</summary>
    /// <param name="files">The files by relative path.</param>
    /// <returns>The install, which the caller disposes.</returns>
    public static Install WriteDirectory(Dictionary<string, byte[]> files)
    {
        var root = Path.Combine(Path.GetTempPath(), "bmt-travels-world-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        foreach (var (relative, bytes) in files)
        {
            File.WriteAllBytes(Path.Combine(root, relative), bytes);
        }

        return new Install(root, true);
    }

    /// <summary>Writes files as a JAR (a plain PKZIP, each entry deflated).</summary>
    /// <param name="files">The files by relative path.</param>
    /// <returns>The install, which the caller disposes.</returns>
    public static Install WriteJar(Dictionary<string, byte[]> files)
    {
        var path = Path.Combine(Path.GetTempPath(), "bmt-travels-world-" + Guid.NewGuid().ToString("N") + ".jar");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach (var (relative, bytes) in files)
            {
                using var stream = zip.CreateEntry(relative, CompressionLevel.Optimal).Open();
                stream.Write(bytes);
            }
        }

        return new Install(path, false);
    }

    /// <summary>
    ///     Packs members into a Dawnstar lump: a directory of <c>-name-</c> + BE u32 offset + BE u16 length ending
    ///     where the first payload begins, then the payloads tiling to EOF.
    /// </summary>
    /// <param name="members">The members in order.</param>
    /// <returns>The lump.</returns>
    public static byte[] Lump(IReadOnlyList<(string Name, byte[] Bytes)> members)
    {
        var directoryLength = members.Sum(static member => member.Name.Length + 8);
        var directory = new List<byte>(directoryLength);
        var offset = directoryLength;
        foreach (var (name, bytes) in members)
        {
            directory.Add(0x2D);
            directory.AddRange(Encoding.ASCII.GetBytes(name));
            directory.Add(0x2D);
            directory.Add((byte)(offset >> 24));
            directory.Add((byte)(offset >> 16));
            directory.Add((byte)(offset >> 8));
            directory.Add((byte)offset);
            directory.Add((byte)(bytes.Length >> 8));
            directory.Add((byte)bytes.Length);
            offset += bytes.Length;
        }

        return [.. directory, .. members.SelectMany(static member => member.Bytes)];
    }

    /// <summary>Bytes no reader of the adapter parses.</summary>
    private static byte[] Placeholder => [0x50, 0x48];

    private static void WriteUtf(List<byte> bytes, string value)
    {
        var payload = Encoding.UTF8.GetBytes(value);
        bytes.Add((byte)(payload.Length >> 8));
        bytes.Add((byte)payload.Length);
        bytes.AddRange(payload);
    }

    /// <summary>A written install: a temporary directory or JAR, deleted on disposal.</summary>
    /// <param name="Root">The directory or the JAR.</param>
    /// <param name="IsDirectory">Whether it is the directory form.</param>
    internal sealed record Install(string Root, bool IsDirectory) : IDisposable
    {
        /// <inheritdoc />
        public void Dispose()
        {
            try
            {
                if (IsDirectory)
                {
                    Directory.Delete(Root, recursive: true);
                }
                else
                {
                    File.Delete(Root);
                }
            }
            catch (IOException)
            {
                // A file still open on a slow machine; the path is in the temporary directory.
            }
            catch (UnauthorizedAccessException)
            {
                // As above.
            }
        }
    }
}
