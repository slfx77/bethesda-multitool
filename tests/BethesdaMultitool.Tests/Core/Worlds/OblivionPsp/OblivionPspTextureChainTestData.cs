using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     A synthetic extracted Oblivion PSP UMD tree for the texture chain, written by <c>OblivionPspFixtures</c> from the
///     census layouts (no production writer), and the persistent stream table that recognizes its pack.
/// </summary>
/// <remarks>
///     <para>
///         Pack entries, in order: 0 <c>BootSequence</c> (a registry without a <c>CZone</c>: not a zone); 1 <c>Heads</c>, a
///         stream of one texture dictionary holding <c>warrior01</c> (CLUT <see cref="HeadsClut" />); 2 <c>Body</c>, one
///         dictionary holding <c>warrior01</c>, <c>rock</c> and <c>ROCK</c> (CLUT <see cref="BodyClut" />); 3 <c>Anti</c>,
///         a zone whose greybox world draws no texture and whose own dictionary holds <c>an_wall01</c>; 4 <c>Glen</c>, a
///         zone with an EMPTY own dictionary (as the 2006-11-21 Glenpoint entries ship) and a textured world of three
///         quads (x 10q to 10q + 4) whose materials name <c>warrior01</c>, <c>an_wall01</c> and <c>Rock</c>.
///     </para>
///     <para>
///         <see cref="Table" /> recognizes the pack by its own directory SHA-256, with the load order Heads then Body, so
///         Body is the newer persistent stream; <see cref="Table" /> with a third stream names one the pack lacks.
///     </para>
/// </remarks>
internal static class OblivionPspTextureChainTestData
{
    /// <summary>Heads' CLUT: green 0xC0, blue 0x40.</summary>
    public const uint HeadsClut = 0xFF40C000;

    /// <summary>Body's CLUT: green 0xB0, blue 0x30.</summary>
    public const uint BodyClut = 0xFF30B000;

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
            ("Heads", Stream("Heads", Dictionary(HeadsClut, "warrior01"))),
            ("Body", Stream("Body", Dictionary(BodyClut, "warrior01", "rock", "ROCK"))),
            ("Anti", Anti()),
            ("Glen", Glen())));
        return install;
    }

    /// <summary>
    ///     A table with one row keyed by the install's own pack directory: the persistent streams Heads, then Body, then
    ///     <paramref name="extra" /> streams (which the pack may lack).
    /// </summary>
    /// <param name="root">The install's root.</param>
    /// <param name="extra">Further streams, loaded after Body.</param>
    /// <returns>The table.</returns>
    public static OblivionPspPersistentStreamTable Table(string root, params string[] extra)
    {
        var archive = OblivionPspArchive.Parse(Path.Combine(root, "PSP_GAME", "USRDIR", "GR.ARC"));
        string[] streams = ["Heads", "Body", .. extra];
        return new OblivionPspPersistentStreamTable(
        [
            new OblivionPspPersistentStreamList("synthetic", archive.DirectorySha256, streams,
                "PSP_GAME/SYSDIR/EBOOT.BIN", string.Empty, "synthetic: the streams a boot list would load, in order")
        ]);
    }

    /// <summary>A persistent stream's entry: one texture dictionary resource and nothing else.</summary>
    private static byte[] Stream(string name, byte[] dictionary)
    {
        return Resource(string.Empty, Guid.NewGuid(), "rwID_TEXDICTIONARY", @"oblivion\streams\" + name + ".txd",
            dictionary);
    }

    private static byte[] Anti()
    {
        var world = new Guid("A0000000-0000-0000-0000-000000000001");
        return Concat(
            Registry(("CZone", 1)),
            Resource(string.Empty, Guid.NewGuid(), "rwID_TEXDICTIONARY", AreaPath + @"Anticlere\Anti\x.txd",
                Dictionary(OblivionPspWorldTestData.Clut, "an_wall01")),
            Resource(string.Empty, world, "rwID_WORLD", AreaPath + @"Anticlere\Anti\Build Output\PSP\w.bsp",
                GreyboxWorld()),
            Entity("CZone", Guid.NewGuid(), 0, Attach(world), Place(Placement(Vector3.Zero))));
    }

    private static byte[] Glen()
    {
        var world = new Guid("B0000000-0000-0000-0000-000000000001");
        return Concat(
            Registry(("CZone", 1)),
            Resource(string.Empty, Guid.NewGuid(), "rwID_TEXDICTIONARY", AreaPath + @"Glenpoint\Glen\x.txd",
                Dictionary(OblivionPspWorldTestData.Clut)),
            Resource(string.Empty, world, "rwID_WORLD", AreaPath + @"Glenpoint\Glen\Build Output\PSP\w.bsp",
                GlenWorld()),
            Entity("CZone", Guid.NewGuid(), 0, Attach(world), Place(Placement(Vector3.Zero))));
    }

    /// <summary>One atomic sector of three quads, quad q at x 10q to 10q + 4 with material q (see the type remarks).</summary>
    private static byte[] GlenWorld()
    {
        var vertices = new List<Vertex>();
        var triangles = new List<(ushort, ushort, ushort, ushort)>();
        var splits = new List<(uint Material, uint[] Indices)>();
        for (var quad = 0; quad < 3; quad++)
        {
            var first = (ushort)vertices.Count;
            vertices.AddRange(Quad(10 * quad, 10 * quad + 4, 0, 4));
            var material = (ushort)quad;
            triangles.Add((first, (ushort)(first + 3), (ushort)(first + 2), material));
            triangles.Add((first, (ushort)(first + 2), (ushort)(first + 1), material));
            splits.Add((material, QuadStrip.Select(index => index + first).ToArray()));
        }

        var root = Atomic(TexturedFlags, vertices.ToArray(), triangles.ToArray(), BinMesh(1, splits.ToArray()));
        var materials = MaterialList(Material(0xFFFFFFFF, "warrior01"), Material(0xFFFFFFFF, "an_wall01"),
            Material(0xFFFFFFFF, "Rock"));
        return World(TexturedFlags, true, 6, 12, 0, 1, Vector3.Zero, new Vector3(24, 0, 4), materials, root);
    }
}
