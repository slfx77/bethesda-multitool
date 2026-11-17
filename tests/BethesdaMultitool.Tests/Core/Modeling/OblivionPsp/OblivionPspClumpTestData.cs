using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;
using static BethesdaMultitool.Tests.Core.Worlds.OblivionPsp.OblivionPspPlacedObjectsTestData;

namespace BethesdaMultitool.Tests.Core.Modeling.OblivionPsp;

/// <summary>
///     The synthetic pack of the member model tests, written by <c>OblivionPspFixtures</c> and
///     <c>OblivionPspPlacedObjectsTestData</c> from the census layouts, no production writer involved: <c>Box</c>, then
///     <c>Global</c>, then <c>LegalScreen.jpg</c>, in <c>PSP_GAME\USRDIR\GR.ARC</c> of a temporary tree.
/// </summary>
/// <remarks>
///     <para>
///         <c>Box</c>: a registry declaring one <c>CStaticObject</c>; resources 0 a dictionary holding <c>crate</c>, 1 the
///         CLUMP "Crate" (<see cref="OblivionPspPlacedObjectsTestData.CrateClump" />), 2 the RWS <c>fx.rws</c>
///         (<see cref="OblivionPspPlacedObjectsTestData.FxRws" />: a group, a PI dictionary, the CLUMP of
///         <see cref="OblivionPspPlacedObjectsTestData.FxClump" />, a group end), 3 an <c>rwID_HANIMANIMATION</c> of four
///         bytes, 4 the RWS <c>empty.rws</c> holding no CLUMP; one <c>CStaticObject</c> "chest" attaching resource 2. Its
///         models are ordinals 1 and 2: <c>Box/0001.clump</c> and <c>Box/0002.rws</c>.
///     </para>
///     <para>
///         <c>Global</c>: one dictionary holding <c>glow</c> and no registry (no model). <c>LegalScreen.jpg</c>: four bytes
///         that are no RenderWare stream (a member the source never reads).
///     </para>
/// </remarks>
internal static class OblivionPspClumpTestData
{
    /// <summary>The CLUT of every synthetic raster.</summary>
    public const uint Clut = OblivionPspWorldTestData.Clut;

    /// <summary>The dictionary resource of Box.</summary>
    public static readonly Guid DictionaryGuid = new("60000000-0000-0000-0000-000000000001");

    /// <summary>The CLUMP resource of Box.</summary>
    public static readonly Guid ClumpGuid = new("60000000-0000-0000-0000-000000000002");

    /// <summary>The RWS resource of Box that holds a CLUMP.</summary>
    public static readonly Guid RwsGuid = new("60000000-0000-0000-0000-000000000003");

    /// <summary>The HAnim resource of Box.</summary>
    public static readonly Guid HanimGuid = new("60000000-0000-0000-0000-000000000004");

    /// <summary>The RWS resource of Box that holds no CLUMP.</summary>
    public static readonly Guid EmptyRwsGuid = new("60000000-0000-0000-0000-000000000005");

    /// <summary>The entity of Box.</summary>
    public static readonly Guid ChestGuid = new("60000000-0000-0000-0000-000000000006");

    /// <summary>The dictionary resource of Global.</summary>
    public static readonly Guid GlobalDictionaryGuid = new("60000000-0000-0000-0000-000000000007");

    /// <summary>The HAnim resource's payload.</summary>
    private static readonly byte[] HanimPayload = [1, 2, 3, 4];

    /// <summary>The bytes of the member that is no RenderWare stream.</summary>
    private static readonly byte[] JpegBytes = [0xFF, 0xD8, 0xFF, 0xE0];

    /// <summary>The bytes of the tree's <c>PARAM.SFO</c> (its magic only).</summary>
    private static readonly byte[] ParamSfo = [0x00, 0x50, 0x53, 0x46];

    /// <summary>The test table's persistent streams.</summary>
    private static readonly string[] GlobalLoadOrder = ["Global"];

    /// <summary>The member <c>Box</c> (see the type remarks).</summary>
    public static byte[] Box()
    {
        return Concat(
            Registry(("CStaticObject", 1)),
            Resource(string.Empty, DictionaryGuid, "rwID_TEXDICTIONARY", @"z:\box\box.txd", Dictionary(Clut, "crate")),
            Resource("Crate", ClumpGuid, "rwID_CLUMP", @"z:\box\crate.dff", CrateClump()),
            Resource(string.Empty, RwsGuid, "rwID_RWS", @"z:\box\fx.rws", FxRws()),
            Resource(string.Empty, HanimGuid, "rwID_HANIMANIMATION", string.Empty, HanimPayload),
            Resource(string.Empty, EmptyRwsGuid, "rwID_RWS", @"z:\box\empty.rws", Concat(GroupStart("E"), GroupEnd())),
            Entity("CStaticObject", ChestGuid, 0, Named("chest"), Attach(RwsGuid)));
    }

    /// <summary>The member <c>Global</c> (see the type remarks).</summary>
    public static byte[] Global()
    {
        return Resource(string.Empty, GlobalDictionaryGuid, "rwID_TEXDICTIONARY", @"z:\g\g.txd",
            Dictionary(Clut, "glow"));
    }

    /// <summary>Writes the tree (see the type summary).</summary>
    /// <returns>The tree, which the caller disposes.</returns>
    public static OblivionPspWorldTestData.Install CreateInstall()
    {
        var install = new OblivionPspWorldTestData.Install();
        install.Write("PSP_GAME/PARAM.SFO", ParamSfo);
        install.Write("PSP_GAME/USRDIR/GR.ARC",
            Pack(("Box", Box()), ("Global", Global()), ("LegalScreen.jpg", JpegBytes)));
        return install;
    }

    /// <summary>The CLUMP resource of Sparks.</summary>
    public static readonly Guid SparksGuid = new("60000000-0000-0000-0000-000000000008");

    /// <summary>Writes a tree whose pack holds one member, <c>Sparks</c>: a CLUMP whose only atomic is an emitter.</summary>
    /// <returns>The tree, which the caller disposes.</returns>
    public static OblivionPspWorldTestData.Install CreateSparksInstall()
    {
        Frame[] frames = [new(Matrix4x4.Identity, -1), new(Matrix4x4.Identity, 0)];
        var clump = Clump(frames, [QuadGeometry(ClumpMaterial(0xFFFFFFFF, null))],
            [new Atom(1, 0, [Plugin(0xA06, 1, 2), Plugin(0xA07, 0)])]);
        var install = new OblivionPspWorldTestData.Install();
        install.Write("PSP_GAME/PARAM.SFO", ParamSfo);
        install.Write("PSP_GAME/USRDIR/GR.ARC",
            Pack(("Sparks", Resource("Sparks", SparksGuid, "rwID_CLUMP", @"z:\fx\sparks.dff", clump))));
        return install;
    }

    /// <summary>The pack file of a tree <see cref="CreateInstall" /> wrote.</summary>
    /// <param name="install">The tree.</param>
    /// <returns>The pack's full path.</returns>
    public static string PackPath(OblivionPspWorldTestData.Install install)
    {
        return Path.Combine(install.Root, "PSP_GAME", "USRDIR", "GR.ARC");
    }

    /// <summary>
    ///     A table of one row that recognizes the tree's pack by its directory (build "test"), whose persistent streams are
    ///     <c>Global</c> alone.
    /// </summary>
    /// <param name="install">The tree.</param>
    /// <returns>The table.</returns>
    public static OblivionPspPersistentStreamTable Table(OblivionPspWorldTestData.Install install)
    {
        var archive = OblivionPspArchive.Parse(PackPath(install));
        return new OblivionPspPersistentStreamTable(
        [
            new OblivionPspPersistentStreamList("test", archive.DirectorySha256, GlobalLoadOrder,
                "PSP_GAME/SYSDIR/EBOOT.BIN", "test", "the member model tests")
        ]);
    }
}
