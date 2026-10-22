using System.Numerics;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     A synthetic extracted Oblivion PSP UMD tree for the world adapter: <c>PSP_GAME\USRDIR\GR.ARC</c> written by
///     <c>OblivionPspFixtures</c> from the census layouts, no production writer involved.
/// </summary>
/// <remarks>
///     <para>
///         Pack entries, in order: 0 <c>BootSequence</c> (a registry without a <c>CZone</c>: not a zone), 1 <c>Alpha</c>,
///         2 <c>Beta</c>, 3 <c>Gamma</c>, 4 <c>Delta</c>, 5 <c>Delta.txd</c> (the June 2006 style loose dictionary).
///     </para>
///     <para>
///         <c>Alpha</c> (area <c>TestArea</c>): the textured, prelit world (<c>OblivionPspFixtures.TexturedWorld</c>: rock on the ground
///         x 0 to 4, moss at height 2 x 4 to 8), its own dictionary holding <c>rock</c> only, so <c>moss</c> is unresolved
///         (Beta and Delta hold it); <c>CZoneCollision</c> attaches the render world. Entities in order: 0 <c>CZone</c>
///         (command 1 the name, command 6 the clear color bytes 165, 138, 0, 77), 1 <c>CZoneCollision</c>, 2
///         <c>CPlayerSpawner</c> "2" at (6, 2, 2), 3 <c>CPlayerSpawner</c> "1" at (2, 0, 2) facing +X, 4 <c>ZoneTrigger</c>
///         to "beta" entrance "1" at (7, 2, 3), 5 <c>CFirstPersonCamera</c> with 1.75, 6 <c>CPatrolPoint</c> "p0" at
///         (1, 0, 1), 7 <c>CColorLight</c> at (3, 10, 3), every one placed.
///     </para>
///     <para>
///         <c>Beta</c> (area <c>TestArea</c>): the greybox world, a separate collision world (another greybox copy), its own
///         dictionary holding <c>moss</c>; entities 0 <c>CZone</c> (no <c>CZone</c> section, so no clear color command), 1
///         <c>CZoneCollision</c>, 2 <c>CPlayerSpawner</c> "1" at (3, 0, 1.5) facing -Z, 3 <c>ZoneTrigger</c> to "Alpha"
///         entrance "2".
///     </para>
///     <para>
///         <c>Gamma</c>: a <c>CZone</c> that attaches nothing (no view). <c>Delta</c> (area <c>Prison</c>): the textured
///         world and no dictionary resource; its <c>CZone</c>'s command 6 holds eight bytes, not the four of a clear color;
///         <c>Delta.txd</c> holds <c>rock</c> and <c>moss</c>; one <c>CPlayerSpawner</c> named "initial" at (5, 2, 1); no
///         camera.
///     </para>
/// </remarks>
internal static class OblivionPspWorldTestData
{
    /// <summary>The CLUT base of every synthetic raster: G 0xA0, B 0x20, A 0xFF (red is the index times 16).</summary>
    public const uint Clut = 0xFF20A000;

    private const string AreaPath = @"oblivion\design\work\studioprojects\zones\";

    /// <summary>Alpha's <c>CZone</c> command 6: R 165, G 138, B 0 (retail Anticlere's) and an alpha byte of 77.</summary>
    private static readonly byte[] AlphaClearColor = [165, 138, 0, 77];

    /// <summary>Delta's <c>CZone</c> command 6: eight bytes, not the four (R, G, B, A) the game reads.</summary>
    private static readonly byte[] DeltaClearColor = [10, 20, 30, 40, 50, 60, 70, 80];

    /// <summary>Writes the install (see the type remarks).</summary>
    /// <returns>The install, which the caller disposes.</returns>
    public static Install CreateInstall()
    {
        var install = new Install();
        install.Write("PSP_GAME/PARAM.SFO", [0x00, 0x50, 0x53, 0x46]);
        install.Write("PSP_GAME/USRDIR/GR.ARC", Pack(
            ("BootSequence", Registry(("CHud", 0))),
            ("Alpha", Alpha()),
            ("Beta", Beta()),
            ("Gamma", Concat(Registry(("CZone", 1)), Entity("CZone", Guid.NewGuid(), 0, Place(Placement(Vector3.Zero))))),
            ("Delta", Delta()),
            ("Delta.txd", Dictionary(Clut, "rock", "moss"))));
        return install;
    }

    private static byte[] Alpha()
    {
        var world = new Guid("10000000-0000-0000-0000-000000000001");
        var dictionary = new Guid("10000000-0000-0000-0000-000000000002");
        return Concat(
            Registry(("CZone", 1), ("CZoneCollision", 1), ("CPlayerSpawner", 2), ("ZoneTrigger", 1),
                ("CFirstPersonCamera", 1), ("CPatrolPoint", 1), ("CColorLight", 1)),
            Resource(string.Empty, dictionary, "rwID_TEXDICTIONARY", AreaPath + @"TestArea\Alpha\x.txd",
                Dictionary(Clut, "rock")),
            Resource(string.Empty, world, "rwID_WORLD", AreaPath + @"TestArea\Alpha\Build Output\PSP\w.bsp",
                TexturedWorld()),
            Entity("CZone", Guid.NewGuid(), 0, Attach(world),
                Section("CZone", (1u, Padded("Alpha")), (6u, AlphaClearColor)), Place(Placement(Vector3.Zero))),
            Entity("CZoneCollision", Guid.NewGuid(), 0, Attach(world), Place(Placement(Vector3.Zero))),
            Entity("CPlayerSpawner", Guid.NewGuid(), 0, Named("2"),
                Place(Matrix(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, new Vector3(6, 2, 2)))),
            Entity("CPlayerSpawner", Guid.NewGuid(), uint.MaxValue, Named("1"),
                Place(Matrix(new Vector3(0, 0, -1), Vector3.UnitY, Vector3.UnitX, new Vector3(2, 0, 2)))),
            Entity("ZoneTrigger", Guid.NewGuid(), 0, Section("ZoneTrigger", (0u, Padded("beta")), (1u, Padded("1"))),
                Place(Matrix(Vector3.UnitX * 2, Vector3.UnitY * 3, Vector3.UnitZ, new Vector3(7, 2, 3)))),
            Entity("CFirstPersonCamera", Guid.NewGuid(), 0, Section("CFirstPersonCamera", (0u, F32(1.75f))),
                Place(Placement(Vector3.Zero))),
            Entity("CPatrolPoint", Guid.NewGuid(), 0, Named("p0"), Place(Placement(new Vector3(1, 0, 1)))),
            Entity("CColorLight", Guid.NewGuid(), 0, Place(Placement(new Vector3(3, 10, 3)))));
    }

    private static byte[] Beta()
    {
        var world = new Guid("20000000-0000-0000-0000-000000000001");
        var collision = new Guid("20000000-0000-0000-0000-000000000002");
        return Concat(
            Registry(("CZone", 1), ("CZoneCollision", 1), ("CPlayerSpawner", 1), ("ZoneTrigger", 1)),
            Resource(string.Empty, Guid.NewGuid(), "rwID_TEXDICTIONARY", AreaPath + @"TestArea\Beta\x.txd",
                Dictionary(Clut, "moss")),
            Resource(string.Empty, world, "rwID_WORLD", AreaPath + @"TestArea\Beta\Build Output\PSP\w.bsp",
                GreyboxWorld()),
            Entity("CZone", Guid.NewGuid(), 0, Attach(world), Place(Placement(Vector3.Zero))),
            Resource(string.Empty, collision, "rwID_WORLD", AreaPath + @"TestArea\Beta\Build Output\PSP\c.bsp",
                GreyboxWorld()),
            Entity("CZoneCollision", Guid.NewGuid(), 0, Attach(collision), Place(Placement(Vector3.Zero))),
            Entity("CPlayerSpawner", Guid.NewGuid(), 0, Named("1"),
                Place(Matrix(Vector3.UnitX, Vector3.UnitY, new Vector3(0, 0, -1), new Vector3(3, 0, 1.5f)))),
            Entity("ZoneTrigger", Guid.NewGuid(), 0, Section("ZoneTrigger", (0u, Padded("Alpha")), (1u, Padded("2"))),
                Place(Placement(new Vector3(5, 0, 2)))));
    }

    private static byte[] Delta()
    {
        var world = new Guid("40000000-0000-0000-0000-000000000001");
        return Concat(
            Registry(("CZone", 1), ("CPlayerSpawner", 1)),
            Resource(string.Empty, world, "rwID_WORLD", AreaPath + @"Prison\Delta\Build Output\PSP\w.bsp",
                TexturedWorld(), pad: 0),
            Entity("CZone", Guid.NewGuid(), 0, Attach(world), Section("CZone", (6u, DeltaClearColor)),
                Place(Placement(Vector3.Zero))),
            Entity("CPlayerSpawner", Guid.NewGuid(), 0, Named("initial"),
                Place(Matrix(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, new Vector3(5, 2, 1)))));
    }

    /// <summary>A temporary directory holding the synthetic tree.</summary>
    internal sealed class Install : IDisposable
    {
        /// <summary>Creates an empty directory under the temporary folder.</summary>
        public Install()
        {
            Root = Path.Combine(Path.GetTempPath(), "bmt-oblivion-psp-world-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
        }

        /// <summary>The tree's root.</summary>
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
                // Temp cleanup only.
            }
        }
    }
}
