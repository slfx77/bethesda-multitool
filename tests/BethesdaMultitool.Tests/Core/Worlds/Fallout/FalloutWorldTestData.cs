using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Worlds.Fallout;

/// <summary>
///     Synthetic Fallout 1 and Fallout 2 installs on disk for the world adapter, written from literal big-endian layouts
///     (the map, prototype and sprite layouts the readers' own remarks state: a 236-byte map header, 100 x 100 grids of
///     (roof, floor) words, five script lists, the object section; 0x3E-byte sprite headers); no production writer
///     produces any byte of them. Every file is loose under the profile's loose root (<c>DATA</c> or <c>data</c>), which the
///     layered mount reads like any archive layer.
/// </summary>
/// <remarks>
///     <para>
///         <b>Fallout 1</b> (<see cref="CreateFallout1Install" />). <c>MAP.MSG</c> names ALPHA.MAP map 0 and GAMMA.MAP map 1,
///         both in the automap area <c>Testville</c>; elevation names ALPHA 0 <c>Ground</c>, 1 <c>Cellar</c>; GAMMA 0
///         <c>Unused</c>, 1 <c>Upper</c>, 2 none.
///         ALPHA (version 19, flags 0x8: elevations 0 and 1; the player on hex 8025, elevation 0, rotation 3): elevation 0
///         floor tile (10, 20) art index 2, floor (11, 20) art index 2 with the hidden bit 0x1000, roof (12, 20) art index 3;
///         elevation 1 floor (50, 50). Elevation 0's objects, in file order: 0 the scenery rock (PID 0x02000001, art
///         0x02000000) on hex 8021 (column 21, row 40); 1 the critter rat (0x01000001) on 8023, rotation 2, carrying 3 ammo
///         boxes; 2 the item ammo box (0x00000001, subtype 4) on 8027; 3 a wall (0x03000001) on 8029; 4 an exit grid
///         (0x05000010) on 8031 to map 1, hex 12345, elevation 2, rotation 0; 5 an exit grid on 8033 to map -2; 6 a hidden
///         rock (flags 0x1) on 8035; 7 a misc object (0x0500000C) on 8037. GAMMA (flags 0x2: elevations 1 and 2 only, the
///         player on elevation 0): floor (5, 5) on elevation 1 and (6, 6) on elevation 2, no sections after the grids. BETA
///         (flags 0xC, not in MAP.MSG): floor (0, 0). BROKEN: version 21. EPSILON (flags 0xC, not in MAP.MSG): floor (1, 1)
///         and one item whose PID (0x00000099) no prototype resolves. Also <c>MAPS\README.TXT</c> and a save's
///         <c>SAVEGAME\SLOT01\ALPHA.SAV</c>, which are not maps.
///     </para>
///     <para>
///         Art: <c>COLOR.PAL</c> index 10 is (63, 0, 0), 20 (0, 63, 0), 30 (0, 0, 63), every other entry 0 (index 0 is the
///         transparent one); <c>TILES.LST</c> lines reserved, grid000, floor02 (an 80 x 36 frame of index 10), roof03 (of
///         index 20); <c>SCENERY.LST</c> rock (a 4 x 4 frame of index 30). No other art file exists. Prototypes: the
///         scenery, item, critter, wall and misc lists and files above, named "Rock", "Ammo box", "Rat", "Wall" and
///         "Exit Grid" by their <c>PRO_*.MSG</c>; <c>MISC.LST</c> has 16 lines and only line 16 has a file.
///     </para>
///     <para>
///         <b>Fallout 2</b> (<see cref="CreateFallout2Install" />). <c>DATA\MAPS.TXT</c> maps 0 desert1 ("Desert Encounter
///         1"), 1 desert2 ("Desert Encounter 2"), 2 arcaves ("Arroyo Caves"); <c>DATA\CITY.TXT</c> areas Arroyo (one
///         entrance: Arroyo Caves), abbey (one: Desert Encounter 2) and Random (two: Desert Encounter 1 and 2);
///         <c>MAP.MSG</c> 206 <c>Temple: Foyer</c> and 207 <c>Temple: Hallway</c>. Maps (version 20): desert1, desert2
///         (flags 0xC), arcaves (flags 0x8), NewR1a (flags 0x2, not in MAPS.TXT). No <c>COLOR.PAL</c>, so no map draws.
///     </para>
/// </remarks>
internal static class FalloutWorldTestData
{
    /// <summary>ALPHA's start hex.</summary>
    public const int AlphaStartHex = 40 * 200 + 25;

    /// <summary>The rock's hex: column 21, row 40.</summary>
    public const int RockHex = 40 * 200 + 21;

    /// <summary>The palette index the floor tile is drawn in.</summary>
    public const byte FloorIndex = 10;

    /// <summary>The palette index the roof tile is drawn in.</summary>
    public const byte RoofIndex = 20;

    /// <summary>The palette index the rock is drawn in.</summary>
    public const byte RockIndex = 30;

    /// <summary>Writes the Fallout 1 install (see the type remarks).</summary>
    /// <returns>The install, which the caller disposes.</returns>
    public static Install CreateFallout1Install()
    {
        var install = new Install("fallout1");
        const string data = "DATA/";
        WriteArtAndPrototypes(install, data);
        install.WriteText(data + "TEXT/ENGLISH/GAME/MAP.MSG",
            "# test\r\n{0}{}{ALPHA.MAP}\r\n{1}{}{GAMMA.MAP}\r\n{100}{}{Testville}\r\n{101}{}{Testville}\r\n" +
            "{200}{}{Ground}\r\n{201}{}{Cellar}\r\n{202}{}{}\r\n{203}{}{Unused}\r\n{204}{}{Upper}\r\n{205}{}{}\r\n");

        var alpha = new MapBuilder(19, "ALPHA.MAP", 0x8, AlphaStartHex, 0, 3);
        alpha.Tile(0, 10, 20, 1, 2).Tile(0, 11, 20, 1, 0x1002).Tile(0, 12, 20, 3, 1).Tile(1, 50, 50, 1, 2);
        alpha.Objects(0,
            Placed(RockHex, 0x02000000, 0x02000001, 0, extra: new byte[4]),
            Placed(40 * 200 + 23, 0x01000000, 0x01000001, 0, rotation: 2, extra: new byte[44],
                inventory: [(3, Placed(-1, 0x00000000, 0x00000001, 0, extra: new byte[8]))]),
            Placed(40 * 200 + 27, 0x00000000, 0x00000001, 0, extra: new byte[8]),
            Placed(40 * 200 + 29, 0x03000000, 0x03000001, 0, extra: new byte[4]),
            Placed(40 * 200 + 31, 0x05000000, 0x05000010, 0, extra: ExitExtra(1, 12345, 2, 0)),
            Placed(40 * 200 + 33, 0x05000000, 0x05000010, 0, extra: ExitExtra(-2, -1, 0, 0)),
            Placed(40 * 200 + 35, 0x02000000, 0x02000001, 0, flags: 0x1, extra: new byte[4]),
            Placed(40 * 200 + 37, 0x05000001, 0x0500000C, 0, extra: new byte[4]));
        install.Write(data + "MAPS/ALPHA.MAP", alpha.Build(true));

        var gamma = new MapBuilder(19, "GAMMA.MAP", 0x2, 20000, 0, 0);
        gamma.Tile(1, 5, 5, 1, 2).Tile(2, 6, 6, 1, 2);
        install.Write(data + "MAPS/GAMMA.MAP", gamma.Build(false));

        var beta = new MapBuilder(19, "BETA.MAP", 0xC, 0, 0, 0);
        beta.Tile(0, 0, 0, 1, 2);
        var betaBytes = beta.Build(false);
        install.Write(data + "MAPS/BETA.MAP", betaBytes);

        var broken = new MapBuilder(21, "BROKEN.MAP", 0xC, 0, 0, 0);
        install.Write(data + "MAPS/BROKEN.MAP", broken.Build(false));

        var epsilon = new MapBuilder(19, "EPSILON.MAP", 0xC, 0, 0, 0);
        epsilon.Tile(0, 1, 1, 1, 2);
        epsilon.Objects(0, Placed(100, 0x00000000, 0x00000099, 0, extra: new byte[4]));
        install.Write(data + "MAPS/EPSILON.MAP", epsilon.Build(true));

        install.WriteText(data + "MAPS/README.TXT", "not a map");
        install.Write(data + "SAVEGAME/SLOT01/ALPHA.SAV", betaBytes);
        return install;
    }

    /// <summary>Writes the Fallout 2 install (see the type remarks).</summary>
    /// <returns>The install, which the caller disposes.</returns>
    public static Install CreateFallout2Install()
    {
        var install = new Install("fallout2");
        const string data = "data/";
        install.WriteText(data + "DATA/MAPS.TXT",
            "; Map datafile\r\n\r\n[Map 000]\r\nlookup_name=Desert Encounter 1\r\nmap_name=desert1\r\n\r\n" +
            "[Map 001]\r\nlookup_name=Desert Encounter 2\r\nmap_name=desert2  ; a comment\r\n\r\n" +
            "[Map 002]\r\nlookup_name=Arroyo Caves\r\nmap_name=arcaves\r\n");
        install.WriteText(data + "DATA/CITY.TXT",
            "; City datafile\r\n[Area 00]   ; Arroyo\r\narea_name=Arroyo\r\nentrance_0=On,350,275,Arroyo Caves,-1,-1,3\r\n" +
            "[Area 01]\r\narea_name=abbey\r\nentrance_0=On,1,1,Desert Encounter 2,-1,-1,0\r\n" +
            "[Area 02]\r\narea_name=Random\r\nentrance_0=On,1,1,Desert Encounter 1,-1,-1,0\r\n" +
            "entrance_1=On,1,1,Desert Encounter 2,-1,-1,0\r\n");
        install.WriteText(data + "TEXT/ENGLISH/GAME/MAP.MSG",
            "{100}{}{error:Map Name}\r\n{206}{}{Temple: Foyer}\r\n{207}{}{Temple: Hallway}\r\n{208}{}{}\r\n");
        var desert1 = new MapBuilder(20, "DESERT1.MAP", 0xC, 0, 0, 0);
        desert1.Tile(0, 0, 0, 1, 2);
        install.Write(data + "MAPS/desert1.map", desert1.Build(false));
        var desert2 = new MapBuilder(20, "DESERT2.MAP", 0xC, 0, 0, 0);
        desert2.Tile(0, 0, 0, 1, 2);
        install.Write(data + "MAPS/desert2.map", desert2.Build(false));
        var arcaves = new MapBuilder(20, "ARCAVES.MAP", 0x8, 0, 0, 0);
        arcaves.Tile(0, 2, 2, 1, 2).Tile(1, 3, 3, 1, 2);
        install.Write(data + "MAPS/arcaves.map", arcaves.Build(false));
        var newR1A = new MapBuilder(20, "NEWR1A.MAP", 0x2, 0, 0, 0);
        newR1A.Tile(1, 4, 4, 1, 2).Tile(2, 5, 5, 1, 2);
        install.Write(data + "MAPS/NewR1a.map", newR1A.Build(false));
        return install;
    }

    /// <summary>An exit grid's extra: the updated-flags dword (0) and the destination map, hex, elevation and rotation.</summary>
    /// <param name="map">The destination map index.</param>
    /// <param name="hex">The destination hex.</param>
    /// <param name="elevation">The destination elevation.</param>
    /// <param name="rotation">The destination facing.</param>
    /// <returns>The 20 bytes.</returns>
    public static byte[] ExitExtra(int map, int hex, int elevation, int rotation)
    {
        var bytes = new byte[20];
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(4), map);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8), hex);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(12), elevation);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), rotation);
        return bytes;
    }

    /// <summary>Big-endian int32 words.</summary>
    /// <param name="values">The words.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Words(params int[] values)
    {
        var bytes = new byte[values.Length * 4];
        for (var i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(i * 4), values[i]);
        }

        return bytes;
    }

    /// <summary>
    ///     One object record: 18 big-endian dwords (id, hex, offset x, offset y, screen x, screen y, frame, rotation, art
    ///     id, flags, elevation, prototype id, combat id, light distance, light intensity, outline, script id, script
    ///     index), the inventory header (length, capacity, a discarded pointer), the extra, then each stack's quantity and
    ///     record.
    /// </summary>
    /// <param name="hex">The hex, -1 for a carried object.</param>
    /// <param name="frameId">The art id.</param>
    /// <param name="protoId">The prototype id.</param>
    /// <param name="elevation">The elevation.</param>
    /// <param name="flags">The flag word.</param>
    /// <param name="rotation">The rotation.</param>
    /// <param name="extra">The extra the reader expects for the prototype.</param>
    /// <param name="inventory">The carried stacks.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Placed(int hex, uint frameId, uint protoId, int elevation, uint flags = 0, int rotation = 0,
        byte[]? extra = null, IReadOnlyList<(int Quantity, byte[] Item)>? inventory = null)
    {
        var stacks = inventory ?? [];
        var head = Words(0, hex, 0, 0, 0, 0, 0, rotation, (int)frameId, (int)flags, elevation, (int)protoId, -1, 0, 0, 0,
            -1, -1, stacks.Count, stacks.Count, 0);
        var bytes = new List<byte>(head);
        bytes.AddRange(extra ?? []);
        foreach (var (quantity, item) in stacks)
        {
            bytes.AddRange(Words(quantity));
            bytes.AddRange(item);
        }

        return [.. bytes];
    }

    /// <summary>A one-frame sprite of a single palette index: the 0x3E-byte header (every direction at offset 0), one frame.</summary>
    /// <param name="width">The frame width.</param>
    /// <param name="height">The frame height.</param>
    /// <param name="index">The palette index every pixel carries.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Sprite(int width, int height, byte index)
    {
        var frame = new byte[12 + width * height];
        BinaryPrimitives.WriteUInt16BigEndian(frame, (ushort)width);
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(2), (ushort)height);
        BinaryPrimitives.WriteUInt32BigEndian(frame.AsSpan(4), (uint)(width * height));
        frame.AsSpan(12).Fill(index);
        var header = new byte[0x3E];
        BinaryPrimitives.WriteUInt32BigEndian(header, 4);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(4), 10);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(8), 1);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x3A), (uint)frame.Length);
        return [.. header, .. frame];
    }

    /// <summary>A prototype of an exact length: PID, text id, art id, then zeros, a script of -1 and a subtype where given.</summary>
    /// <param name="protoId">The prototype id.</param>
    /// <param name="textId">The name's message id.</param>
    /// <param name="frameId">The art id.</param>
    /// <param name="length">The record length the family demands.</param>
    /// <param name="subtype">The subtype at +32 (items and scenery), or null.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Prototype(uint protoId, uint textId, uint frameId, int length, int? subtype = null)
    {
        var bytes = new byte[length];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, protoId);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(4), textId);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(8), frameId);
        if (length >= 32)
        {
            BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(28), -1);
        }

        if (subtype is { } value)
        {
            BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(32), value);
        }

        return bytes;
    }

    /// <summary>The art, palette, prototypes and names both Fallout 1 maps draw and name objects with.</summary>
    private static void WriteArtAndPrototypes(Install install, string data)
    {
        var palette = new byte[768];
        palette[FloorIndex * 3] = 63;
        palette[RoofIndex * 3 + 1] = 63;
        palette[RockIndex * 3 + 2] = 63;
        install.Write(data + "COLOR.PAL", palette);
        install.WriteText(data + "ART/TILES/TILES.LST", "reserved.frm\r\ngrid000.frm\r\nfloor02.frm\r\nroof03.frm\r\n");
        install.Write(data + "ART/TILES/floor02.frm", Sprite(80, 36, FloorIndex));
        install.Write(data + "ART/TILES/roof03.frm", Sprite(80, 36, RoofIndex));
        install.WriteText(data + "ART/SCENERY/SCENERY.LST", "rock.frm\r\n");
        install.Write(data + "ART/SCENERY/rock.frm", Sprite(4, 4, RockIndex));

        install.WriteText(data + "PROTO/SCENERY/SCENERY.LST", "00000001.pro\r\n");
        install.Write(data + "PROTO/SCENERY/00000001.pro", Prototype(0x02000001, 100, 0x02000000, 45, 5));
        install.WriteText(data + "PROTO/ITEMS/ITEMS.LST", "00000001.pro\r\n");
        install.Write(data + "PROTO/ITEMS/00000001.pro", Prototype(0x00000001, 200, 0x00000000, 81, 4));
        install.WriteText(data + "PROTO/CRITTERS/CRITTERS.LST", "00000001.pro\r\n");
        install.Write(data + "PROTO/CRITTERS/00000001.pro", Prototype(0x01000001, 300, 0x01000000, 412));
        install.WriteText(data + "PROTO/WALLS/WALLS.LST", "00000001.pro\r\n");
        install.Write(data + "PROTO/WALLS/00000001.pro", Prototype(0x03000001, 400, 0x03000000, 36));
        var misc = new StringBuilder();
        for (var line = 1; line <= 16; line++)
        {
            misc.Append(line.ToString("D8", System.Globalization.CultureInfo.InvariantCulture)).Append(".pro\r\n");
        }

        install.WriteText(data + "PROTO/MISC/MISC.LST", misc.ToString());
        install.Write(data + "PROTO/MISC/00000016.pro", Prototype(0x05000010, 500, 0x05000000, 28));
        install.WriteText(data + "TEXT/ENGLISH/GAME/PRO_SCEN.MSG", "{100}{}{Rock}\r\n{101}{}{A rock.}\r\n");
        install.WriteText(data + "TEXT/ENGLISH/GAME/PRO_ITEM.MSG", "{200}{}{Ammo box}\r\n");
        install.WriteText(data + "TEXT/ENGLISH/GAME/PRO_CRIT.MSG", "{300}{}{Rat}\r\n");
        install.WriteText(data + "TEXT/ENGLISH/GAME/PRO_WALL.MSG", "{400}{}{Wall}\r\n");
        install.WriteText(data + "TEXT/ENGLISH/GAME/PRO_MISC.MSG", "{500}{}{Exit Grid}\r\n");
    }

    /// <summary>
    ///     A map: the 236-byte header (version, NUL-terminated name, player hex, elevation and rotation, no variables, no
    ///     script, the elevation flags, the constant 1), one grid per present elevation with every word 1 (empty) but the
    ///     tiles set, then optionally five empty script lists and the object section (total, three counts, records).
    /// </summary>
    internal sealed class MapBuilder
    {
        private readonly uint _flags;
        private readonly ushort[][] _floors = new ushort[3][];
        private readonly byte[] _header = new byte[236];
        private readonly List<byte[]>[] _objects = [[], [], []];
        private readonly ushort[][] _roofs = new ushort[3][];

        /// <summary>Starts a map.</summary>
        /// <param name="version">The version word.</param>
        /// <param name="name">The header name.</param>
        /// <param name="flags">The elevation flags (a set bit = absent).</param>
        /// <param name="playerHex">The player's hex.</param>
        /// <param name="playerElevation">The player's elevation.</param>
        /// <param name="playerRotation">The player's rotation.</param>
        public MapBuilder(uint version, string name, uint flags, int playerHex, int playerElevation, int playerRotation)
        {
            _flags = flags;
            BinaryPrimitives.WriteUInt32BigEndian(_header, version);
            Encoding.ASCII.GetBytes(name).CopyTo(_header, 4);
            BinaryPrimitives.WriteInt32BigEndian(_header.AsSpan(20), playerHex);
            BinaryPrimitives.WriteInt32BigEndian(_header.AsSpan(24), playerElevation);
            BinaryPrimitives.WriteInt32BigEndian(_header.AsSpan(28), playerRotation);
            BinaryPrimitives.WriteInt32BigEndian(_header.AsSpan(36), -1);
            BinaryPrimitives.WriteUInt32BigEndian(_header.AsSpan(40), flags);
            BinaryPrimitives.WriteUInt32BigEndian(_header.AsSpan(44), 1);
            for (var level = 0; level < 3; level++)
            {
                _roofs[level] = Enumerable.Repeat((ushort)1, 10_000).ToArray();
                _floors[level] = Enumerable.Repeat((ushort)1, 10_000).ToArray();
            }
        }

        /// <summary>Sets one cell's words.</summary>
        /// <param name="elevation">The elevation.</param>
        /// <param name="x">The column.</param>
        /// <param name="y">The row.</param>
        /// <param name="roof">The roof word.</param>
        /// <param name="floor">The floor word.</param>
        /// <returns>This builder.</returns>
        public MapBuilder Tile(int elevation, int x, int y, ushort roof, ushort floor)
        {
            _roofs[elevation][y * 100 + x] = roof;
            _floors[elevation][y * 100 + x] = floor;
            return this;
        }

        /// <summary>Adds an elevation's object records.</summary>
        /// <param name="elevation">The elevation.</param>
        /// <param name="records">The records.</param>
        /// <returns>This builder.</returns>
        public MapBuilder Objects(int elevation, params byte[][] records)
        {
            _objects[elevation].AddRange(records);
            return this;
        }

        /// <summary>The file.</summary>
        /// <param name="sections">Whether the script lists and the object section follow the grids.</param>
        /// <returns>The bytes.</returns>
        public byte[] Build(bool sections)
        {
            var bytes = new List<byte>(_header);
            for (var level = 0; level < 3; level++)
            {
                if ((_flags & (2u << level)) != 0)
                {
                    continue;
                }

                var grid = new byte[40_000];
                for (var i = 0; i < 10_000; i++)
                {
                    BinaryPrimitives.WriteUInt16BigEndian(grid.AsSpan(i * 4), _roofs[level][i]);
                    BinaryPrimitives.WriteUInt16BigEndian(grid.AsSpan(i * 4 + 2), _floors[level][i]);
                }

                bytes.AddRange(grid);
            }

            if (!sections)
            {
                return [.. bytes];
            }

            bytes.AddRange(new byte[20]);
            bytes.AddRange(Words(_objects.Sum(static list => list.Count)));
            foreach (var list in _objects)
            {
                bytes.AddRange(Words(list.Count));
                bytes.AddRange(list.SelectMany(static record => record));
            }

            return [.. bytes];
        }
    }

    /// <summary>A temporary install root.</summary>
    internal sealed class Install : IDisposable
    {
        /// <summary>Creates an empty directory under the temporary folder.</summary>
        /// <param name="name">A name for the folder.</param>
        public Install(string name)
        {
            Root = Path.Combine(Path.GetTempPath(), "bmt-" + name + "-world-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
        }

        /// <summary>The install root.</summary>
        public string Root { get; }

        /// <summary>Writes one file under the root, creating its directory.</summary>
        /// <param name="relative">The path, with slashes.</param>
        /// <param name="bytes">The content.</param>
        public void Write(string relative, byte[] bytes)
        {
            var path = Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
        }

        /// <summary>Writes one Latin-1 text file under the root.</summary>
        /// <param name="relative">The path, with slashes.</param>
        /// <param name="text">The content.</param>
        public void WriteText(string relative, string text)
        {
            Write(relative, Encoding.Latin1.GetBytes(text));
        }

        /// <inheritdoc />
        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (IOException)
            {
                // A file still open on a slow machine; the folder is in the temporary directory.
            }
            catch (UnauthorizedAccessException)
            {
                // As above.
            }
        }
    }
}
