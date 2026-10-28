using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Tests.Helpers;

namespace BethesdaMultitool.Tests.Core.Worlds.Shadowkey;

/// <summary>
///     A synthetic Shadowkey application directory on disk for the world adapter, written from literal little-endian
///     layouts: the zone sets come from the independent zone writer of the cut-2 reader tests
///     (<see cref="ShadowkeyTestBuilder.Zone" />), the <c>.ent</c>, <c>.zon</c>, <c>.pth</c>, <c>.stn</c> and
///     <c>entities.txt</c> from the writers here; no production writer produces any byte of it.
/// </summary>
/// <remarks>
///     <para>
///         Zones, in natural stem order: <c>alpha</c> (both views; its <c>.zmp</c> header names it <c>Alpha</c>),
///         <c>beta</c> (a 2 x 2 map with no <c>.zsk</c>, so no 3D), <c>delta</c> (a <c>.zon</c> only, no view) and
///         <c>gamma</c> (a <c>.zmp</c> that is no zone grid, no view). Also present: <c>6R51.APP</c>, <c>StringTable.eng</c>
///         and <c>monsters\Goblin.s</c> in a subdirectory, which the adapter must not list as a zone.
///     </para>
///     <para>
///         alpha's grid is 4 x 3 with prototypes 0 Flat (floor 0, ceiling 0x400), 1 Raised (floor 0x100, ceiling 0x500), 2
///         Low (floor 0, ceiling 0x200, which does not clear a 1.6 m eye of about 819 mesh units) and 3 Solid. Cells by row:
///         row 0 Flat, Raised, Flat, Solid (blocked); row 1 Flat, Low, Flat, Flat; row 2 Flat x 4.
///     </para>
///     <para>
///         alpha's placements (raw 24.8 x, y, z; Angle2; scale; entity id; instance name; script): 0 (384, 640, 0), 0, 256,
///         100 (a kind-2 monster), <c>goblin1</c>, <c>monsters\Goblin.s</c>; 1 (640, 128, 64), 16384, 256, 200 (a kind-11
///         door, model slot 1), <c>door12</c>, <c>door.s</c>, locked by <c>resistDisarm[15]</c>; 2 (128, 128, 0), 0, 512, 300
///         (a kind-1 prop <c>!rock</c>), <c>noname</c>, no script; 3 (900, 700, 0), 0, 256, 999 (an id <c>entities.txt</c>
///         does not hold), <c>ghost</c>; 4 (-512, 2000, 32), 0, 256, 400 (a kind-7 merchant, outside the grid, Angle0 5),
///         <c>trader</c>, <c>merchant.s</c>; 5 (832, 192, 0), 0, 256, 500 (a kind-3 item <c>!coin</c> on the solid cell
///         (3, 0)), no name, no script; 6 and 7 the player start, both entity id 1 at raw (640, 384, 0) on the open cell
///         (2, 1), row 6 Angle2 0 and Angle1 -50 (a camera pitch, as retail ffarena row 1) and row 7 (the one InitLevel
///         uses, the last) Angle2 25600.
///     </para>
///     <para>
///         alpha's scripts (2026-10-28): <c>monsters\Goblin.s</c> (row 0) Init <c>// SetSkin(1);</c> (a comment),
///         <c>SetName(15)</c>, <c>SetScale(512)</c>; <c>door.s</c> (row 1) Init <c>SetName(16)</c>, <c>SetSkin(1)</c>,
///         <c>PlayAnimation(1)</c> (the golden animated record's sequence 1 starts at frame 1), <c>SetIdleAnimation(0)</c>;
///         <c>merchant.s</c> (row 4) is absent. The level script <c>alpha.s</c>: EnterZone tests "gate" (loads beta with an
///         arrival at (300, 200, 0) yaw 16384) and "Start" (loads beta, no arrival; trigger 1 is "start", so it matches
///         only without case); <c>beta.s</c>'s EnterZone tests "trigger" and loads Alpha with an arrival at (896, 640, 0),
///         yaw 25600, alpha's one arrival. <c>StringTable.eng</c>: 20 entries, entry n "Name n" but 14 "Unnamed", 15
///         "Goblin Chief" and 16 "Cell Door".
///     </para>
///     <para>
///         alpha's triggers, stored as the game stores them, (x0, H - y0, x1, H - y1) with H = 3 (2026-10-28): 0 (0, 2, 2, 3)
///         <c>gate</c>, the cells (0, 0) and (1, 0); 1 (2, 0, 4, 2) <c>start</c>, columns 2 and 3 of rows 1 and 2; 2 the
///         degenerate (3, 0, 2, 0), unlabeled. Paths: <c>Patrol</c> through raw (256, 256), (512, 256), (512, 512), and an empty
///         <c>New Path</c>. Sprites: slots 3, 7 and 11. Pack: slot 0 the golden static record, slot 1 the golden animated one,
///         both loaded by alpha's model list.
///     </para>
/// </remarks>
internal static class ShadowkeyWorldTestData
{
    /// <summary>alpha's grid width.</summary>
    public const int AlphaWidth = 4;

    /// <summary>alpha's grid height.</summary>
    public const int AlphaHeight = 3;

    /// <summary>A raised room: floor 1 tile, ceiling 5 tiles.</summary>
    public static readonly ShadowkeyTestBuilder.Prototype Raised = new([0x100, 0x100, 0x100, 0x100],
        [0x500, 0x500, 0x500, 0x500]);

    /// <summary>A low room: floor 0, ceiling 2 tiles (512 mesh units).</summary>
    public static readonly ShadowkeyTestBuilder.Prototype Low = new([0, 0, 0, 0], [0x200, 0x200, 0x200, 0x200]);

    /// <summary>A solid cell: ceiling meets floor.</summary>
    public static readonly ShadowkeyTestBuilder.Prototype Solid = new([0, 0, 0, 0], [0, 0, 0, 0]);

    /// <summary>alpha's placements (see the type remarks).</summary>
    public static readonly PlacementRow[] AlphaPlacements =
    [
        new(384, 640, 0, 0, 256, 100, "goblin1", @"monsters\Goblin.s"),
        new(640, 128, 64, 16384, 256, 200, "door12", "door.s"),
        new(128, 128, 0, 0, 512, 300, "noname", ""),
        new(900, 700, 0, 0, 256, 999, "ghost", ""),
        new(-512, 2000, 32, 0, 256, 400, "trader", "merchant.s", 5),
        new(832, 192, 0, 0, 256, 500, "", ""),
        new(640, 384, 0, 0, 256, 1, "noname", "", Angle1: -50),
        new(640, 384, 0, 25600, 256, 1, "noname", "")
    ];

    /// <summary>The yaw of the player start InitLevel uses (row 7).</summary>
    public const int StartYaw = 25600;

    /// <summary>monsters\Goblin.s: a commented SetSkin, SetName(15), SetScale(512).</summary>
    public const string GoblinScript =
        "{\r\n\tInit[ (s)\r\n\t{\r\n\t\t// SetSkin(1);\r\n\t\tSetName(15);\r\n\t\tSetScale(512);\r\n\t} ]\r\n}\r\n";

    /// <summary>door.s: SetName(16), SetSkin(1), PlayAnimation(1), SetIdleAnimation(0).</summary>
    public const string DoorScript =
        "{\r\n\tInit[ (s)\r\n\t{\r\n\t\tSetName(16);\r\n\t\tSetSkin(1);\r\n\t\tPlayAnimation(1);\r\n" +
        "\t\tSetIdleAnimation(0);\r\n\t} ]\r\n}\r\n";

    /// <summary>alpha.s, the level script.</summary>
    public const string AlphaLevelScript =
        "{\r\n\tEnterZone[ (s)\r\n\t{\r\n\t\tif( s = \"gate\" )\r\n\t\t{\r\n\t\t\tLevel.LoadLevel(\"beta\");\r\n" +
        "\t\t\tGetPlayer().SetCameraStart( 300, 200, 0, 0, 16384, 0 );\r\n\t\t}\r\n" +
        "\t\tif( s = \"Start\" )\r\n\t\t{\r\n\t\t\tLoadLevel(\"beta\");\r\n\t\t}\r\n\t} ]\r\n}\r\n";

    /// <summary>beta.s: EnterZone "trigger" loads Alpha with an arrival.</summary>
    public const string BetaLevelScript =
        "{\r\n\tEnterZone[ (s)\r\n\t{\r\n\t\tif( s = \"trigger\" )\r\n\t\t{\r\n\t\t\tLevel.LoadLevel(\"Alpha\");\r\n" +
        "\t\t\tGetPlayer().SetCameraStart( 896, 640, 0, 0, 25600, 0 );\r\n\t\t}\r\n\t} ]\r\n}\r\n";

    /// <summary>The install-wide <c>entities.txt</c> (id, model slot, kind, name).</summary>
    public const string Entities =
        "100\t0\t2\tmonsters\\Goblin.s\r\n200\t1\t11\tdoor.s\r\n300\t0\t1\t!rock\r\n400\t0\t7\tmerchant.s\r\n" +
        "500\t1\t3\t!coin\r\n";

    /// <summary>Writes the install (see the type remarks).</summary>
    /// <returns>The install, which the caller disposes.</returns>
    public static Install CreateInstall()
    {
        var install = new Install();
        var alpha = AlphaZone().Build();
        foreach (var (name, bytes) in alpha)
        {
            install.Write(name, bytes);
        }

        install.Write("alpha.ent", Placements(AlphaPlacements));
        install.Write("alpha.zon", Triggers([(0, 2, 2, 3, "gate"), (2, 0, 4, 2, "start"), (3, 0, 2, 0, "")]));
        install.Write("alpha.pth", Paths([("Patrol", [(256u, 256u), (512u, 256u), (512u, 512u)]), ("New Path", [])]));
        install.Write("alpha.stn", Locks([("resistDisarm[15]", "door12")]));
        install.Write("alpha_sprites.txt", Encoding.ASCII.GetBytes("3\r\n7\r\n11\r\n"));
        install.Write("entities.txt", Encoding.ASCII.GetBytes(Entities));

        foreach (var (name, bytes) in new ShadowkeyTestBuilder.Zone { Stem = "beta", Width = 2, Height = 2, Omit = [".zsk"] }
                     .Build())
        {
            if (name.StartsWith("beta", StringComparison.Ordinal))
            {
                install.Write(name, bytes);
            }
        }

        install.Write("delta.zon", Triggers([(0, 0, 0, 0, "only")]));
        install.Write("gamma.zmp", Encoding.ASCII.GetBytes("not a zone grid"));
        install.Write("gamma.zon", Triggers([]));
        install.Write("6R51.APP", []);
        install.Write("StringTable.eng", StringTable(20, (14, "Unnamed"), (15, "Goblin Chief"), (16, "Cell Door")));
        install.Write("monsters/Goblin.s", Encoding.ASCII.GetBytes(GoblinScript));
        install.Write("door.s", Encoding.ASCII.GetBytes(DoorScript));
        install.Write("alpha.s", Encoding.ASCII.GetBytes(AlphaLevelScript));
        install.Write("beta.s", Encoding.ASCII.GetBytes(BetaLevelScript));
        return install;
    }

    /// <summary>
    ///     A <c>StringTable.&lt;lang&gt;</c>: u32 count, then per entry a u32 UTF-16 code-unit count (the terminator
    ///     included) and the little-endian text; entry n is "Name n" unless <paramref name="named" /> names it.
    /// </summary>
    public static byte[] StringTable(int count, params (int Index, string Text)[] named)
    {
        using var output = new MemoryStream();
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(word, (uint)count);
        output.Write(word);
        for (var i = 0; i < count; i++)
        {
            var text = "Name " + i.ToString(CultureInfo.InvariantCulture);
            foreach (var (index, value) in named)
            {
                if (index == i)
                {
                    text = value;
                }
            }

            var units = Encoding.Unicode.GetBytes(text + "\0");
            BinaryPrimitives.WriteUInt32LittleEndian(word, (uint)(units.Length / 2));
            output.Write(word);
            output.Write(units);
        }

        return output.ToArray();
    }

    /// <summary>alpha's zone set (see the type remarks); its small files are replaced by <see cref="CreateInstall" />.</summary>
    public static ShadowkeyTestBuilder.Zone AlphaZone()
    {
        const byte blocked = 0x02;
        return new ShadowkeyTestBuilder.Zone
        {
            Stem = "alpha",
            ZoneName = "Alpha",
            Width = AlphaWidth,
            Height = AlphaHeight,
            Prototypes = [ShadowkeyTestBuilder.Prototype.Flat, Raised, Low, Solid],
            Cells =
            [
                (0, 0), (0, 1), (0, 0), (blocked, 3),
                (0, 0), (0, 2), (0, 0), (0, 0),
                (0, 0), (0, 0), (0, 0), (0, 0)
            ],
            Records = [ShadowkeyTestBuilder.GoldenStatic(), ShadowkeyTestBuilder.GoldenAnimated()],
            Entities = [(100, 0), (200, 1)]
        };
    }

    /// <summary>An <c>.ent</c>: u32 count, then 72-byte records (position, angles, scale, 0xCCCC, id, name, script).</summary>
    public static byte[] Placements(IReadOnlyList<PlacementRow> rows)
    {
        var bytes = new byte[4 + 72 * rows.Count];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, (uint)rows.Count);
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var record = bytes.AsSpan(4 + 72 * i, 72);
            BinaryPrimitives.WriteInt32LittleEndian(record, row.X);
            BinaryPrimitives.WriteInt32LittleEndian(record[4..], row.Y);
            BinaryPrimitives.WriteInt32LittleEndian(record[8..], row.Z);
            BinaryPrimitives.WriteInt32LittleEndian(record[12..], row.Angle0);
            BinaryPrimitives.WriteInt32LittleEndian(record[16..], row.Angle1);
            BinaryPrimitives.WriteInt32LittleEndian(record[20..], row.Angle2);
            BinaryPrimitives.WriteUInt16LittleEndian(record[24..], row.Scale);
            BinaryPrimitives.WriteUInt16LittleEndian(record[26..], 0xCCCC);
            BinaryPrimitives.WriteUInt32LittleEndian(record[28..], row.EntityId);
            ShadowkeyTestBuilder.Field(row.Name, 8, 0xCC).CopyTo(record[32..]);
            ShadowkeyTestBuilder.Field(row.Script, 32, 0xCC).CopyTo(record[40..]);
        }

        return bytes;
    }

    /// <summary>A <c>.zon</c>: u16 count, then 72-byte rows (four u16 tile bounds, a 64-byte label).</summary>
    public static byte[] Triggers(IReadOnlyList<(int X0, int Y0, int X1, int Y1, string Name)> rows)
    {
        var bytes = new byte[2 + 72 * rows.Count];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)rows.Count);
        for (var i = 0; i < rows.Count; i++)
        {
            var (x0, y0, x1, y1, name) = rows[i];
            var record = bytes.AsSpan(2 + 72 * i, 72);
            BinaryPrimitives.WriteUInt16LittleEndian(record, (ushort)x0);
            BinaryPrimitives.WriteUInt16LittleEndian(record[2..], (ushort)y0);
            BinaryPrimitives.WriteUInt16LittleEndian(record[4..], (ushort)x1);
            BinaryPrimitives.WriteUInt16LittleEndian(record[6..], (ushort)y1);
            ShadowkeyTestBuilder.Field(name, 64, 0xCC).CopyTo(record[8..]);
        }

        return bytes;
    }

    /// <summary>A <c>.pth</c>: u16 count, then per path a 64-byte name, a u16 point count, 0xCCCC and 8-byte points.</summary>
    public static byte[] Paths(IReadOnlyList<(string Name, (uint X, uint Y)[] Points)> paths)
    {
        using var output = new MemoryStream();
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteUInt16LittleEndian(word, (ushort)paths.Count);
        output.Write(word[..2]);
        foreach (var (name, points) in paths)
        {
            output.Write(ShadowkeyTestBuilder.Field(name, 64, 0xCC));
            BinaryPrimitives.WriteUInt16LittleEndian(word, (ushort)points.Length);
            output.Write(word[..2]);
            BinaryPrimitives.WriteUInt16LittleEndian(word, 0xCCCC);
            output.Write(word[..2]);
            foreach (var (x, y) in points)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(word, x);
                output.Write(word);
                BinaryPrimitives.WriteUInt32LittleEndian(word, y);
                output.Write(word);
            }
        }

        return output.ToArray();
    }

    /// <summary>A <c>.stn</c>: u16 count, then pairs of u16-length-prefixed strings (condition, instance name).</summary>
    public static byte[] Locks(IReadOnlyList<(string Condition, string Name)> rows)
    {
        using var output = new MemoryStream();
        Span<byte> word = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(word, (ushort)rows.Count);
        output.Write(word);
        foreach (var (condition, name) in rows)
        {
            foreach (var text in new[] { condition, name })
            {
                var bytes = Encoding.Latin1.GetBytes(text);
                BinaryPrimitives.WriteUInt16LittleEndian(word, (ushort)bytes.Length);
                output.Write(word);
                output.Write(bytes);
            }
        }

        return output.ToArray();
    }

    /// <summary>One <c>.ent</c> row of the fixture.</summary>
    /// <param name="X">Raw 24.8 x.</param>
    /// <param name="Y">Raw 24.8 y.</param>
    /// <param name="Z">Raw 24.8 height.</param>
    /// <param name="Angle2">The yaw slot.</param>
    /// <param name="Scale">The raw 8.8 scale.</param>
    /// <param name="EntityId">The <c>entities.txt</c> id.</param>
    /// <param name="Name">The instance name.</param>
    /// <param name="Script">The script field.</param>
    /// <param name="Angle0">Angle slot 0 (the pitch).</param>
    /// <param name="Angle1">Angle slot 1 (the roll).</param>
    internal sealed record PlacementRow(int X, int Y, int Z, int Angle2, ushort Scale, uint EntityId, string Name,
        string Script, int Angle0 = 0, int Angle1 = 0);

    /// <summary>A temporary application directory.</summary>
    internal sealed class Install : IDisposable
    {
        /// <summary>Creates an empty directory under the temporary folder.</summary>
        public Install()
        {
            Root = Path.Combine(Path.GetTempPath(), "bmt-shadowkey-world-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
        }

        /// <summary>The application directory.</summary>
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
