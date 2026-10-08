using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Tests.Helpers;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     A synthetic Battlespire install on disk for the world adapter, written from literal layouts: the levels by the scene
///     reader's independent BS6 writer (<see cref="Bs6TestLevelBuilder" />), the archives by the classic container fixture's
///     named-BSA writer (<see cref="ClassicContainerFixture.WriteNamedBsa" />), the mesh by the XnGine record writer
///     (<see cref="XnGineTestMeshBuilder" />) and the sprites by the scene tests' BSI fixture; no production writer produces
///     any byte of it.
/// </summary>
/// <remarks>
///     <para>
///         <c>GAMEDATA\BS6.BSA</c>, in directory order: 0 ONE.BS6, 1 NOTE.TXT (text, not a level), 2 TWO.BS6, 3 BAD.BS6
///         (opens with GNRL, whose declared 100 bytes run past the 18-byte entry), 4 TAIL.BS6 (a level followed by four
///         stray bytes, so its GNRL chunk does not span it), 5 EMPTY.BS6 (one user marker, nothing placed), 6 OTHER.BS6
///         (stored LZSS-compressed). Loose: <c>GAMEDATA\DMXX.BS6</c> (a level) and <c>GAMEDATA\3D.BS6</c> (a BSA holding
///         SPARE.3D, the mesh archive's name, no level). <c>3D.BSA</c> holds BLOCK.3D; <c>BSI.BSA</c> holds WALL.BSI and
///         TORCH.BSI.
///     </para>
///     <para>
///         BLOCK.3D: one up-facing triangle (the Battlespire 10-byte plane header), native points (0, 0, 0), (25,600, 0, 0)
///         and (0, 0, 25,600), the corners counter-clockwise about the authored normal (0, -256, 0), native -y, which is up:
///         100 world units along native +x and +z.
///     </para>
///     <para>
///         ONE.BS6: LFIL block, missing; OBJD 0 IDNB 10 block at (100, -20, 300), OBJD 1 IDNB 11 missing at (500, 0, 500),
///         OBJD 2 IDNB 12 IDFI 7 (outside the list) at (600, 0, 600); LITD 0 IDNB 20 at (200, -50, 250), BRIT 49, RADI 256;
///         FLAD 0 monster1 (150, -10, 320), FLAD 1 start (120, -40, 310), FLAD 2 torch (130, -30, 330), FLAD 3 START
///         (900, -40, 900), FLAD 4 restart (50, -40, 50). TWO.BS6: block at (0, 0, 0) turned 512; FLAD 0 rstart
///         (10, -5, 20), FLAD 1 restart (30, -6, 40), FLAD 2 bstart (50, -7, 60). OTHER.BS6: block at (0, 0, 0); FLAD 0
///         bstart (5, -6, 7). DMXX.BS6: block at (1000, 0, 1000); FLAD 0 user (1010, -5, 1020). TAIL.BS6: block at
///         (0, 0, 0). EMPTY.BS6: FLAD 0 user (1, -2, 3).
///     </para>
///     <para>
///         LEVELS.TXT (<see cref="LevelTable" />): line 1 one.bs6 Lv1 The First Hall; lines 2 and 3 two.bs6 Cf1 Two halls
///         (foggy) and (night); line 4 dmxx.bs6 Dm9 Loose arena; line 5 gone.bs6 Lv9 Missing level, which the install lacks.
///     </para>
/// </remarks>
internal static class BattlespireWorldTestData
{
    /// <summary>The LEVELS.TXT the install holds (see the type remarks), tab-separated as the retail file is.</summary>
    public const string LevelTable =
        "one.bs6\t\tLv1\t\t1336\tNNF\txxxx\t\t555\t1024\tnodes.l1\t1500\t4096\t80\tThe First Hall\r\n" +
        "two.bs6\t\tCf1\t\t2000\tCNC\txxxx\t\t444\t31000\tnodes.m1\t2000\t3072\t100\tTwo halls (foggy)\r\n" +
        "two.bs6\t\tCf1\t\t2000\tCNF\txxxx\t\t555\t2048\tnodes.m1\t2000\t3072\t100\tTwo halls (night)\r\n" +
        "dmxx.bs6\tDm9\t\t1500\tDNF\txxxx\t\t555\t3072\tnodes.m4\t1500\t2048\t100\tLoose arena\r\n" +
        "gone.bs6\tLv9\t\t1336\tNNF\txxxx\t\t555\t1024\tnodes.l9\t1500\t4096\t80\tMissing level\r\n";

    /// <summary>Writes the install (see the type remarks).</summary>
    /// <returns>The install, which the caller disposes.</returns>
    public static Install CreateInstall()
    {
        var install = new Install();
        using var containers = new ClassicContainerFixture();
        install.Copy(containers.WriteNamedBsa(
            ("ONE.BS6", One(), false),
            ("NOTE.TXT", Encoding.ASCII.GetBytes("not a level\r\n"), false),
            ("TWO.BS6", Two(), false),
            ("BAD.BS6", Bad(), false),
            ("TAIL.BS6", Tail(), false),
            ("EMPTY.BS6", Empty(), false),
            ("OTHER.BS6", Other(), true)), "GAMEDATA/BS6.BSA");
        install.Copy(containers.WriteNamedBsa(("BLOCK.3D", Block(), false)), "GAMEDATA/3D.BSA");
        install.Copy(containers.WriteNamedBsa(("SPARE.3D", Block(), false)), "GAMEDATA/3D.BS6");
        install.Copy(containers.WriteNamedBsa(("WALL.BSI", Bs6SceneTestSupport.Sprite(), false),
            ("TORCH.BSI", Bs6SceneTestSupport.Sprite(), false)), "GAMEDATA/BSI.BSA");
        install.Write("GAMEDATA/LEVELS.TXT", Encoding.ASCII.GetBytes(LevelTable));
        install.Write("GAMEDATA/DMXX.BS6", Loose());
        return install;
    }

    /// <summary>BLOCK.3D (see the type remarks).</summary>
    public static byte[] Block()
    {
        var mesh = new XnGineTestMeshBuilder("v2.7", 10);
        mesh.AddPoint(0, 0, 0);
        mesh.AddPoint(25_600, 0, 0);
        mesh.AddPoint(0, 0, 25_600);
        mesh.AddPlane(XnGineTestTextureBuilder.BattlespireKey("wall"), [(0, 0, 0), (1, 1024, 0), (2, 0, 1024)],
            (0, -256, 0));
        return mesh.Build();
    }

    /// <summary>ONE.BS6 (see the type remarks).</summary>
    public static byte[] One()
    {
        var builder = new Bs6TestLevelBuilder();
        builder.AddMesh("block");
        builder.AddMesh("missing");
        builder.AddObject(10, 0, (100, -20, 300), (0, 0, 0))
            .AddObject(11, 1, (500, 0, 500), (0, 0, 0))
            .AddObject(12, 7, (600, 0, 600), (0, 0, 0))
            .AddLight(20, (200, -50, 250), 49, 256)
            .AddFlat(30, "monster1", (150, -10, 320))
            .AddFlat(31, "start", (120, -40, 310))
            .AddFlat(32, "torch", (130, -30, 330))
            .AddFlat(33, "START", (900, -40, 900))
            .AddFlat(34, "restart", (50, -40, 50));
        return builder.Build();
    }

    /// <summary>TWO.BS6 (see the type remarks).</summary>
    public static byte[] Two()
    {
        var builder = new Bs6TestLevelBuilder();
        builder.AddMesh("block");
        builder.AddObject(1, 0, (0, 0, 0), (0, 512, 0))
            .AddFlat(2, "rstart", (10, -5, 20))
            .AddFlat(3, "restart", (30, -6, 40))
            .AddFlat(4, "bstart", (50, -7, 60));
        return builder.Build();
    }

    /// <summary>OTHER.BS6 (see the type remarks).</summary>
    public static byte[] Other()
    {
        var builder = new Bs6TestLevelBuilder();
        builder.AddMesh("block");
        builder.AddObject(1, 0, (0, 0, 0), (0, 0, 0)).AddFlat(2, "bstart", (5, -6, 7));
        return builder.Build();
    }

    /// <summary>DMXX.BS6, the loose level (see the type remarks).</summary>
    public static byte[] Loose()
    {
        var builder = new Bs6TestLevelBuilder();
        builder.AddMesh("block");
        builder.AddObject(1, 0, (1000, 0, 1000), (0, 0, 0)).AddFlat(2, "user", (1010, -5, 1020));
        return builder.Build();
    }

    /// <summary>EMPTY.BS6: one user marker and nothing placed.</summary>
    public static byte[] Empty()
    {
        return new Bs6TestLevelBuilder().AddFlat(1, "user", (1, -2, 3)).Build();
    }

    /// <summary>TAIL.BS6: a level of one block followed by four stray zero bytes.</summary>
    public static byte[] Tail()
    {
        var builder = new Bs6TestLevelBuilder();
        builder.AddMesh("block");
        builder.AddObject(1, 0, (0, 0, 0), (0, 0, 0));
        return [.. builder.Build(), 0, 0, 0, 0];
    }

    /// <summary>BAD.BS6: a GNRL header declaring 100 bytes, then ten zero bytes (18 in all).</summary>
    public static byte[] Bad()
    {
        var bytes = new byte[18];
        "GNRL"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 100);
        return bytes;
    }

    /// <summary>A temporary Battlespire install root (holding GAMEDATA), deleted on disposal.</summary>
    internal sealed class Install : IDisposable
    {
        /// <summary>Creates an empty directory under the temporary folder.</summary>
        public Install()
        {
            Root = Path.Combine(Path.GetTempPath(), "bmt-battlespire-world-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(Root, "GAMEDATA"));
        }

        /// <summary>The install root.</summary>
        public string Root { get; }

        /// <summary>The GAMEDATA directory.</summary>
        public string GameData => Path.Combine(Root, "GAMEDATA");

        /// <summary>Writes one file under the root, creating its directory.</summary>
        /// <param name="relative">The path, with slashes.</param>
        /// <param name="bytes">The content.</param>
        public void Write(string relative, byte[] bytes)
        {
            var path = Resolve(relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
        }

        /// <summary>Copies a file written elsewhere under the root.</summary>
        /// <param name="source">The file to copy.</param>
        /// <param name="relative">The destination, with slashes.</param>
        public void Copy(string source, string relative)
        {
            var path = Resolve(relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Copy(source, path);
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

        private string Resolve(string relative)
        {
            return Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));
        }
    }
}
