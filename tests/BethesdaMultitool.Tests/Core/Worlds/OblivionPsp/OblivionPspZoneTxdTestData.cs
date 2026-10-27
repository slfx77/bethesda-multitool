using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     A synthetic extracted Oblivion PSP UMD tree in the June 2006 style, for G, the game's ZoneTXD dictionary: zones that
///     hold no dictionary of their own, the loose ZoneTXD files beside them and the transition files ZoneTXD would load on
///     a zone-to-zone change, written by <c>OblivionPspFixtures</c> from the census layouts (no production writer), and the
///     persistent stream table that recognizes its pack.
/// </summary>
/// <remarks>
///     <para>
///         Pack entries, in order: 0 <c>BootSequence</c> (a registry without a <c>CZone</c>: not a zone); 1
///         <c>GlobalStream</c>, a stream of one dictionary holding <c>shared</c> (<see cref="GlobalClut" />); 2 <c>Prison</c>,
///         a zone with NO dictionary of its own and a textured world of three quads (x 10q to 10q + 4) whose materials name
///         <c>wall</c>, <c>shared</c> and <c>Rock</c>; 3 <c>Prison.txd</c>, holding <c>wall</c>, <c>rock</c>, <c>ROCK</c>
///         and <c>shared</c> in that stored order, each with its own CLUT (<see cref="WallClut" />,
///         <see cref="FirstRockClut" />, <see cref="SecondRockClut" />, <see cref="LooseSharedClut" />); 4 <c>Crypt</c>, a
///         zone with no dictionary and two quads naming <c>moss</c> and <c>wall</c>; 5 <c>Crypt.txd</c> (<c>moss</c>); 6
///         <c>Prison-Crypt.txd</c>, 7 <c>-Crypt.txd</c> and 8 <c>XPrison-Crypt.txd</c> (<c>moss</c> each).
///     </para>
///     <para>
///         Entries 6 and 7 have the shapes of 2006-6-9's <c>1_1_Prison-1_2_Crypt.txd</c> and <c>-1_2_Crypt.txd</c>: the
///         transitions into Crypt. Entry 8 is the near miss, a name that merely ends with <c>-Crypt.txd</c>. Crypt's
///         <c>wall</c> is held only by Prison's ZoneTXD file, so it is unbound on a fresh entry.
///     </para>
///     <para>
///         <see cref="Table" /> recognizes the pack by its own directory SHA-256 with the load order GlobalStream, as the
///         2006-6-9 row does.
///     </para>
/// </remarks>
internal static class OblivionPspZoneTxdTestData
{
    /// <summary>GlobalStream's <c>shared</c>: green 0xD0.</summary>
    public const uint GlobalClut = 0xFF10D000;

    /// <summary>Prison.txd's <c>wall</c> (raster 0): green 0x40.</summary>
    public const uint WallClut = 0xFF104000;

    /// <summary>Prison.txd's <c>rock</c> (raster 1, the first stored of the two): green 0x60.</summary>
    public const uint FirstRockClut = 0xFF106000;

    /// <summary>Prison.txd's <c>ROCK</c> (raster 2, the last stored of the two): green 0x70.</summary>
    public const uint SecondRockClut = 0xFF107000;

    /// <summary>Prison.txd's <c>shared</c> (raster 3): green 0x50.</summary>
    public const uint LooseSharedClut = 0xFF105000;

    /// <summary>Every <c>moss</c>: green 0x80.</summary>
    public const uint MossClut = 0xFF108000;

    private const string AreaPath = @"oblivion\design\work\studioprojects\zones\";

    private static readonly byte[] ParamSfo = [0x00, 0x50, 0x53, 0x46];

    /// <summary>Writes the install (see the type remarks).</summary>
    /// <returns>The install, which the caller disposes.</returns>
    public static OblivionPspWorldTestData.Install CreateInstall()
    {
        var install = new OblivionPspWorldTestData.Install();
        install.Write("PSP_GAME/PARAM.SFO", ParamSfo);
        install.Write("PSP_GAME/USRDIR/GR.ARC", Pack(
            ("BootSequence", Registry(("CHud", 0))),
            ("GlobalStream", Stream("GlobalStream", ClutDictionary(("shared", GlobalClut)))),
            ("Prison", Zone("Prison", new Guid("C0000000-0000-0000-0000-000000000001"), "wall", "shared", "Rock")),
            ("Prison.txd", ClutDictionary(("wall", WallClut), ("rock", FirstRockClut), ("ROCK", SecondRockClut),
                ("shared", LooseSharedClut))),
            ("Crypt", Zone("Crypt", new Guid("D0000000-0000-0000-0000-000000000001"), "moss", "wall")),
            ("Crypt.txd", ClutDictionary(("moss", MossClut))),
            ("Prison-Crypt.txd", ClutDictionary(("moss", MossClut))),
            ("-Crypt.txd", ClutDictionary(("moss", MossClut))),
            ("XPrison-Crypt.txd", ClutDictionary(("moss", MossClut)))));
        return install;
    }

    /// <summary>A table with one row keyed by the install's own pack directory: the persistent stream GlobalStream.</summary>
    /// <param name="root">The install's root.</param>
    /// <returns>The table.</returns>
    public static OblivionPspPersistentStreamTable Table(string root)
    {
        var archive = OblivionPspArchive.Parse(Path.Combine(root, "PSP_GAME", "USRDIR", "GR.ARC"));
        return new OblivionPspPersistentStreamTable(
        [
            new OblivionPspPersistentStreamList("synthetic June", archive.DirectorySha256, ["GlobalStream"],
                "PSP_GAME/SYSDIR/EBOOT.BIN", string.Empty, "synthetic: the one stream the 2006-6-9 boot loads")
        ]);
    }

    /// <summary>A persistent stream's entry: one texture dictionary resource and nothing else.</summary>
    private static byte[] Stream(string name, byte[] dictionary)
    {
        return Resource(string.Empty, Guid.NewGuid(), "rwID_TEXDICTIONARY", @"oblivion\streams\" + name + ".txd",
            dictionary);
    }

    /// <summary>A zone entry with no dictionary: its registry, its world and the CZone entity attaching it.</summary>
    private static byte[] Zone(string name, Guid world, params string[] textures)
    {
        return Concat(
            Registry(("CZone", 1)),
            Resource(string.Empty, world, "rwID_WORLD", AreaPath + @"Prison\" + name + @"\Build Output\PSP\w.bsp",
                QuadWorld(textures)),
            Entity("CZone", Guid.NewGuid(), 0, Attach(world), Place(Placement(Vector3.Zero))));
    }

    /// <summary>One atomic sector of a quad per texture name, quad q at x 10q to 10q + 4 with material q.</summary>
    private static byte[] QuadWorld(params string[] textures)
    {
        var vertices = new List<Vertex>();
        var triangles = new List<(ushort, ushort, ushort, ushort)>();
        var splits = new List<(uint Material, uint[] Indices)>();
        for (var quad = 0; quad < textures.Length; quad++)
        {
            var first = (ushort)vertices.Count;
            vertices.AddRange(Quad(10 * quad, 10 * quad + 4, 0, 4));
            var material = (ushort)quad;
            triangles.Add((first, (ushort)(first + 3), (ushort)(first + 2), material));
            triangles.Add((first, (ushort)(first + 2), (ushort)(first + 1), material));
            splits.Add((material, QuadStrip.Select(index => index + first).ToArray()));
        }

        var root = Atomic(TexturedFlags, vertices.ToArray(), triangles.ToArray(), BinMesh(1, splits.ToArray()));
        var materials = MaterialList(textures.Select(static texture => Material(0xFFFFFFFF, texture)).ToArray());
        return World(TexturedFlags, true, 2 * textures.Length, 4 * textures.Length, 0, 1, Vector3.Zero,
            new Vector3(10 * textures.Length - 6, 0, 4), materials, root);
    }
}
