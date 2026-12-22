using System.Buffers.Binary;
using System.Numerics;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     Synthetic Oblivion PSP placed objects, written from the public RenderWare 3.7 layouts and the placed-objects
///     verifier's section 5.1 (<c>TestOutput/oblivion-psp-placed-objects-re-20261016-verify/VERDICT.txt</c>), no production
///     writer involved: clumps (frames, a quad geometry, materials, atomics with their plugins), RWS payloads (group markers,
///     a PI dictionary, a CLUMP), and the zone <c>Props</c> that places them.
/// </summary>
/// <remarks>
///     <para>
///         <c>Props</c> (one pack entry, the fixtures' textured world, a dictionary holding <c>rock</c>, <c>moss</c> and
///         <c>crate</c>). Resources: <see cref="CrateGuid" /> a CLUMP whose ROOT frame 0 carries a translation (0, 5, 0) and
///         whose one atomic sits on frame 1 (translation (1, 0, 0), parent 0), its quad's material naming
///         <c>CRATE</c> (upper case: the raster is <c>crate</c>), 0xA06 (1, 0); <see cref="FxGuid" /> an RWS: a group
///         start, a PI dictionary (0x23) whose only texture is <c>glow</c>, the CLUMP <c>fx</c> (atomic 0: 0xA06 (1, 2),
///         additive, material <c>glow</c>; atomic 1: 0xA07 index 0, an emitter), a group end; <see cref="Fx2Guid" />
///         another RWS whose clump has one in-place atomic.
///     </para>
///     <para>
///         Entities, in order: 0 <c>CZone</c>, 1 <c>CPlayerSpawner</c> "1", 2 <c>CContainerBehaviour</c> "chest"
///         (crate, command 4 = 0, placed by <see cref="ChestPlacement" />), 3 <c>CContainerBehaviour</c> "stash" (crate,
///         command 4 = 0xFFFFFFFF: hidden), 4 <c>CDoor</c> "door" (crate, command 4 = 0xFFFFFFFF: NOT hidden, its reader
///         ignores command 4), 5 <c>CSceneObject</c> "torch" (fx then fx2: fx, the first RWS; command 0 = 0xFFFFFFFF), 6
///         <c>CSceneObject</c> "dark" (fx; command 0 = 0: hidden), 7 <c>CSceneObject</c> "both" (fx then crate: the first
///         CLUMP wins), 8 <c>AreaTriggerBox</c> (crate: data only), 9 <c>CSkyDome</c> (fx: the sky path, not placed).
///     </para>
///     <para>
///         <c>Lamp</c> (the second entry; the same world, a dictionary holding <c>crate</c>): entities 0 <c>CZone</c>, 1
///         <c>CPlayerSpawner</c> "1", 2 an atomics-only ambient light (<see cref="LampAmbient" />), 3 an atomics-only white
///         directional light placed at the identity (its "to light" vector (0, 0, -1)), 4 <c>CStaticObject</c> "lamp" (the
///         <see cref="LampGuid" /> CLUMP: the quad with <see cref="LampFlags" />, lit, modulating, material gray
///         <see cref="LampGray" />, placed by <see cref="LampPlacement" />, which turns its +Y normals to world -Z), 5
///         <c>CStaticObject</c> "plain" (the unlit crate), 6 <c>CStaticObject</c> "ghost" (the
///         <see cref="GhostGuid" /> CLUMP: the crate with its atomic storing <see cref="UnrenderedAtomicFlags" />, no
///         rpATOMICRENDER), 7 <c>CStaticObject</c> "glass" (the <see cref="GlassGuid" /> CLUMP: no 0xA06, material alpha
///         0x80, so drawn in place and lowered to Blend).
///     </para>
/// </remarks>
internal static class OblivionPspPlacedObjectsTestData
{
    /// <summary>The crate CLUMP resource.</summary>
    public static readonly Guid CrateGuid = new("50000000-0000-0000-0000-000000000001");

    /// <summary>The effect RWS resource.</summary>
    public static readonly Guid FxGuid = new("50000000-0000-0000-0000-000000000002");

    /// <summary>The second RWS resource.</summary>
    public static readonly Guid Fx2Guid = new("50000000-0000-0000-0000-000000000003");

    /// <summary>The lit lamp CLUMP resource (zone Lamp).</summary>
    public static readonly Guid LampGuid = new("50000000-0000-0000-0000-000000000004");

    /// <summary>The geometry flags of the quads: strips, positions, textured, normals, one UV set; unlit (no 0x20).</summary>
    public const uint QuadFlags = 0x00010017;

    /// <summary>The lamp geometry's flags: the quad's plus 0x20 (lit) and 0x40 (modulate by the material color).</summary>
    public const uint LampFlags = QuadFlags | 0x20 | 0x40;

    /// <summary>The lamp material's gray (RGB 140, alpha 255).</summary>
    public const byte LampGray = 140;

    /// <summary>The atomics-only ambient light's gray (RGB 20).</summary>
    public const byte LampAmbient = 20;

    /// <summary>The crate clump's root frame translation, which the game DISCARDS.</summary>
    public static readonly Vector3 CrateRootTranslation = new(0, 5, 0);

    /// <summary>The crate atomic's frame translation (frame 1, under the root).</summary>
    public static readonly Vector3 CrateAtomicTranslation = new(1, 0, 0);

    /// <summary>The chest's placement: a quarter turn about +Y (right (0, 0, -1), at (1, 0, 0)) at (3, 0, 1).</summary>
    public static Matrix4x4 ChestPlacement { get; } = new(
        0, 0, -1, 0,
        0, 1, 0, 0,
        1, 0, 0, 0,
        3, 0, 1, 1);

    /// <summary>The quad's corners: (0, 0, 0), (1, 0, 0), (1, 0, 1), (0, 0, 1).</summary>
    public static readonly Vector3[] QuadCorners =
        [Vector3.Zero, Vector3.UnitX, new Vector3(1, 0, 1), Vector3.UnitZ];

    /// <summary>The quad's stored normals: every one +Y.</summary>
    public static readonly Vector3[] UpNormals = [Vector3.UnitY, Vector3.UnitY, Vector3.UnitY, Vector3.UnitY];

    /// <summary>
    ///     The lamp's placement: right (1, 0, 0), up (0, 0, -1), at (0, 1, 0) at (2, 1, 2), a quarter turn about +X that
    ///     turns the model's +Y normals to world -Z.
    /// </summary>
    public static Matrix4x4 LampPlacement { get; } = new(
        1, 0, 0, 0,
        0, 0, -1, 0,
        0, 1, 0, 0,
        2, 1, 2, 1);

    /// <summary>Writes the install of the zone Props (see the type remarks).</summary>
    /// <returns>The install, which the caller disposes.</returns>
    public static OblivionPspWorldTestData.Install CreateInstall(byte[]? effectResource = null)
    {
        var install = new OblivionPspWorldTestData.Install();
        install.Write("PSP_GAME/PARAM.SFO", [0x00, 0x50, 0x53, 0x46]);
        install.Write("PSP_GAME/USRDIR/GR.ARC", Pack(("Props", Props(effectResource)), ("Lamp", Lamp())));
        return install;
    }

    /// <summary>The sky RWS resource (zone Sky).</summary>
    public static readonly Guid SkyGuid = new("50000000-0000-0000-0000-000000000007");

    /// <summary>The sky clump's root frame translation, which the sky path replaces by the camera's.</summary>
    public static readonly Vector3 SkyRootTranslation = new(0, 7, 0);

    /// <summary>The sky clump's frame 1 translation (under the root).</summary>
    public static readonly Vector3 SkyFrame1Translation = new(0, 0, 2);

    /// <summary>The sky clump's frame 2 translation (under frame 1).</summary>
    public static readonly Vector3 SkyFrame2Translation = new(0, 1, 0);

    /// <summary>
    ///     Writes the install of the zone Sky: entities 0 <c>CZone</c>, 1 <c>CPlayerSpawner</c> "1", 2 <c>CSkyDome</c>
    ///     placed by <see cref="ChestPlacement" /> (a quarter turn the sky path discards, command 4 = 0) attaching the
    ///     <see cref="SkyGuid" /> RWS: a group around the CLUMP of <see cref="SkyClump" />. The zone's dictionary holds
    ///     <c>rock</c>, <c>moss</c> and <c>crate</c>.
    /// </summary>
    /// <returns>The install, which the caller disposes.</returns>
    public static OblivionPspWorldTestData.Install CreateSkyInstall()
    {
        var install = new OblivionPspWorldTestData.Install();
        install.Write("PSP_GAME/PARAM.SFO", [0x00, 0x50, 0x53, 0x46]);
        install.Write("PSP_GAME/USRDIR/GR.ARC", Pack(("Sky", Sky())));
        return install;
    }

    /// <summary>
    ///     The sky clump: frame 0 the root (translated by <see cref="SkyRootTranslation" />), frame 1 under it
    ///     (<see cref="SkyFrame1Translation" />), frame 2 under frame 1 (<see cref="SkyFrame2Translation" />). Atomics in
    ///     stream order: 0 on frame 1, deferred alpha (0xA06 (1, 1)), material <c>rock</c>; 1 on frame 2, in place CULLNONE
    ///     (0xA06 (1, 0)), material <c>moss</c>; 2 on frame 1, deferred additive (0xA06 (0, 3)), material <c>crate</c>; 3 on
    ///     frame 1, an emitter (0xA07 index 0).
    /// </summary>
    public static byte[] SkyClump()
    {
        Frame[] frames =
        [
            new(Matrix4x4.CreateTranslation(SkyRootTranslation), -1),
            new(Matrix4x4.CreateTranslation(SkyFrame1Translation), 0),
            new(Matrix4x4.CreateTranslation(SkyFrame2Translation), 1)
        ];
        byte[][] geometries =
        [
            QuadGeometry(ClumpMaterial(0xFFFFFFFF, "rock")),
            QuadGeometry(ClumpMaterial(0xFFFFFFFF, "moss")),
            QuadGeometry(ClumpMaterial(0xFFFFFFFF, "crate")),
            QuadGeometry(ClumpMaterial(0xFFFFFFFF, "crate"))
        ];
        return Clump(frames, geometries,
        [
            new Atom(1, 0, [Plugin(0xA06, 1, 1), Plugin(0xA07, -1)]),
            new Atom(2, 1, [Plugin(0xA06, 1, 0), Plugin(0xA07, -1)]),
            new Atom(1, 2, [Plugin(0xA06, 0, 3), Plugin(0xA07, -1)]),
            new Atom(1, 3, [Plugin(0xA06, 1, 2), Plugin(0xA07, 0)])
        ]);
    }

    /// <summary>The sky RWS payload: group start, the sky CLUMP, group end.</summary>
    public static byte[] SkyRws()
    {
        return Concat(GroupStart("SKY_Test"), SkyClump(), GroupEnd());
    }

    /// <summary>A frame: its matrix (rows right, up, at, position) and its parent (-1 for a root).</summary>
    /// <param name="Matrix">The modeling matrix.</param>
    /// <param name="Parent">The parent frame, or -1.</param>
    internal readonly record struct Frame(Matrix4x4 Matrix, int Parent);

    /// <summary>An atomic: its frame, its geometry and its extension's plugin chunks.</summary>
    /// <param name="FrameIndex">The frame.</param>
    /// <param name="GeometryIndex">The geometry.</param>
    /// <param name="Plugins">The plugin chunks.</param>
    internal readonly record struct Atom(int FrameIndex, int GeometryIndex, byte[][] Plugins);

    /// <summary>The atomic flags every retail atomic stores: rpATOMICCOLLISIONTEST (0x01) | rpATOMICRENDER (0x04).</summary>
    public const uint StoredAtomicFlags = 0x05;

    /// <summary>
    ///     The ghost clump's atomic flags: rpATOMICCOLLISIONTEST alone, the flags a hidden placement's atomics are left with.
    /// </summary>
    public const uint UnrenderedAtomicFlags = 0x01;

    /// <summary>The ghost CLUMP resource (zone Lamp): the crate with its atomic storing no rpATOMICRENDER.</summary>
    public static readonly Guid GhostGuid = new("50000000-0000-0000-0000-000000000005");

    /// <summary>The glass CLUMP resource (zone Lamp): the crate's quad, no 0xA06, a half-transparent material.</summary>
    public static readonly Guid GlassGuid = new("50000000-0000-0000-0000-000000000006");

    /// <summary>The glass material's color: white with alpha 0x80.</summary>
    public const uint GlassRgba = 0x80FFFFFF;

    /// <summary>A CLUMP chunk: STRUCT, FRAMELIST (one EXTENSION a frame), GEOMETRYLIST, the atomics, an EXTENSION.</summary>
    public static byte[] Clump(Frame[] frames, byte[][] geometries, Atom[] atomics)
    {
        return Clump(frames, geometries, atomics, StoredAtomicFlags);
    }

    /// <summary>A CLUMP chunk as the overload above writes it, its atomics all storing the given flags and
    ///     the first frames' extensions holding the given plugin chunks.</summary>
    public static byte[] Clump(Frame[] frames, byte[][] geometries, Atom[] atomics, uint atomicFlags,
        params byte[][] framePlugins)
    {
        var frameBody = new List<byte[]> { U32((uint)frames.Length) };
        foreach (var frame in frames)
        {
            var m = frame.Matrix;
            frameBody.Add(Concat(F32(m.M11), F32(m.M12), F32(m.M13), F32(m.M21), F32(m.M22), F32(m.M23), F32(m.M31),
                F32(m.M32), F32(m.M33), F32(m.M41), F32(m.M42), F32(m.M43), I32(frame.Parent), U32(0)));
        }

        var frameList = Parent(0x0E, new[] { Chunk(0x01, Concat(frameBody.ToArray())) }
            .Concat(frames.Select((_, index) =>
                Chunk(0x03, index < framePlugins.Length ? framePlugins[index] : []))).ToArray());
        var geometryList = Parent(0x1A, new[] { Chunk(0x01, U32((uint)geometries.Length)) }.Concat(geometries)
            .ToArray());
        var atomicChunks = atomics.Select(atom => Parent(0x14,
            Chunk(0x01, Concat(I32(atom.FrameIndex), I32(atom.GeometryIndex), U32(atomicFlags), U32(0))),
            Parent(0x03, atom.Plugins)));
        return Parent(0x10, new[] { Chunk(0x01, Concat(U32((uint)atomics.Length), U32(0), U32(0))), frameList,
            geometryList }.Concat(atomicChunks).Append(Chunk(0x03, [])).ToArray());
    }

    /// <summary>
    ///     A geometry of the quad <see cref="QuadCorners" /> with flags <see cref="QuadFlags" />: triangles (0, 3, 2) and
    ///     (0, 2, 1) of material 0, the strip 3, 2, 0, 1, every normal +Y, the material and the extra geometry plugins.
    /// </summary>
    public static byte[] QuadGeometry(byte[] material, params byte[][] plugins)
    {
        return Geometry(QuadFlags, QuadCorners, UpNormals, material, plugins);
    }

    /// <summary>
    ///     A four-vertex geometry with the quad's triangles, strip and texture coordinates and the given flags, positions and
    ///     normals (the flags must carry 0x10 and no 0x08: no prelit colors are written).
    /// </summary>
    public static byte[] Geometry(uint flags, Vector3[] positions, Vector3[] normals, byte[] material,
        params byte[][] plugins)
    {
        var body = new List<byte[]>
        {
            U32(flags), U32(2), U32(4), U32(1)
        };
        Vector2[] uvs = [new(0, 0), new(1, 0), new(1, 1), new(0, 1)];
        body.AddRange(uvs.Select(static uv => Concat(F32(uv.X), F32(uv.Y))));
        body.Add(Triangle(0, 3, 2, 0));
        body.Add(Triangle(0, 2, 1, 0));
        body.Add(Concat(F32(0.5f), F32(0), F32(0.5f), F32(0.75f), U32(1), U32(1)));
        body.AddRange(positions.Select(V3));
        body.AddRange(normals.Select(V3));
        var materials = Parent(0x08, Chunk(0x01, Concat(I32(1), I32(-1))), material);
        var extension = Parent(0x03, new[] { BinMesh(1, (0, QuadStrip)) }.Concat(plugins).ToArray());
        return Parent(0x0F, Chunk(0x01, Concat(body.ToArray())), materials, extension);
    }

    /// <summary>A clump material: its 28-byte STRUCT, a TEXTURE when named, an EXTENSION holding the plugins.</summary>
    public static byte[] ClumpMaterial(uint rgba, string? texture, params byte[][] plugins)
    {
        var header = Concat(U32(0), U32(rgba), U32(0), U32(texture is null ? 0u : 1u), F32(1), F32(1), F32(1));
        var parts = new List<byte[]> { Chunk(0x01, header) };
        if (texture is not null)
        {
            parts.Add(Texture(texture));
        }

        parts.Add(Parent(0x03, plugins));
        return Parent(0x07, parts.ToArray());
    }

    /// <summary>A TEXTURE chunk: a 4-byte STRUCT (filter word 0x11102), the name, an empty mask, an EXTENSION.</summary>
    public static byte[] Texture(string name)
    {
        return Parent(0x06, Chunk(0x01, U32(0x11102)), Chunk(0x02, Padded(name, 0)),
            Chunk(0x02, Padded(string.Empty, 0)), Chunk(0x03, []));
    }

    /// <summary>A plugin chunk of words.</summary>
    public static byte[] Plugin(uint type, params int[] words)
    {
        return Chunk(type, Concat(words.Select(I32).ToArray()));
    }

    /// <summary>An RWS group start: a u32 and a STRING with the name.</summary>
    public static byte[] GroupStart(string name)
    {
        return Chunk(0x29, Concat(U32(1), Chunk(0x02, Padded(name, 0))));
    }

    /// <summary>An RWS group end.</summary>
    public static byte[] GroupEnd()
    {
        return Chunk(0x2A, []);
    }

    /// <summary>A stand-in PI dictionary chunk (0x23): its leading u16 count and a name the loader must never bind.</summary>
    public static byte[] PiDictionary(string name)
    {
        var head = new byte[4];
        BinaryPrimitives.WriteUInt16LittleEndian(head, 1);
        BinaryPrimitives.WriteUInt16LittleEndian(head.AsSpan(2), 1);
        return Chunk(0x23, Concat(head, Padded(name, 0)));
    }

    /// <summary>The crate clump (see the type remarks).</summary>
    public static byte[] CrateClump()
    {
        Frame[] frames =
        [
            new(Matrix4x4.CreateTranslation(CrateRootTranslation), -1),
            new(Matrix4x4.CreateTranslation(CrateAtomicTranslation), 0)
        ];
        var geometry = QuadGeometry(ClumpMaterial(0xFFFFFFFF, "CRATE"));
        return Clump(frames, [geometry], [new Atom(1, 0, [Plugin(0xA06, 1, 0)])]);
    }

    /// <summary>The effect clump: an additive atomic and an emitter (see the type remarks).</summary>
    public static byte[] FxClump()
    {
        Frame[] frames = [new(Matrix4x4.Identity, -1), new(Matrix4x4.Identity, 0)];
        var additive = QuadGeometry(ClumpMaterial(0xFFFFFFFF, "glow"));
        var emitter = QuadGeometry(ClumpMaterial(0xFFFFFFFF, "glow"));
        return Clump(frames, [additive, emitter],
        [
            new Atom(1, 0, [Plugin(0xA06, 1, 2), Plugin(0xA07, -1)]),
            new Atom(1, 1, [Plugin(0xA06, 1, 2), Plugin(0xA07, 0)])
        ]);
    }

    /// <summary>The effect RWS payload: group start, PI dictionary, CLUMP, group end.</summary>
    public static byte[] FxRws()
    {
        return Concat(GroupStart("FX_Test"), PiDictionary("glow"), FxClump(), GroupEnd());
    }

    /// <summary>The second RWS payload: one in-place atomic (0xA06 (0, 0)).</summary>
    public static byte[] Fx2Rws()
    {
        Frame[] frames = [new(Matrix4x4.Identity, -1), new(Matrix4x4.Identity, 0)];
        var clump = Clump(frames, [QuadGeometry(ClumpMaterial(0xFFFFFFFF, "rock"))],
            [new Atom(1, 0, [Plugin(0xA06, 0, 0)])]);
        return Concat(GroupStart("FX_Other"), clump, GroupEnd());
    }

    /// <summary>A <c>CSystemCommands</c> section placing an entity, with the hide word (command 4).</summary>
    public static byte[] PlaceHidden(Matrix4x4 placement, uint hide)
    {
        return Section("CSystemCommands", (1u, Rows(placement)), (2u, U32(uint.MaxValue)), (3u, U32(uint.MaxValue)),
            (4u, U32(hide)));
    }

    /// <summary>A stored RwMatrix of a placement's rows.</summary>
    public static byte[] Rows(Matrix4x4 m)
    {
        return Matrix(new Vector3(m.M11, m.M12, m.M13), new Vector3(m.M21, m.M22, m.M23),
            new Vector3(m.M31, m.M32, m.M33), new Vector3(m.M41, m.M42, m.M43));
    }

    /// <summary>The lamp clump: one lit, modulating quad on frame 1 under an identity root, 0xA06 (1, 0).</summary>
    public static byte[] LampClump()
    {
        Frame[] frames = [new(Matrix4x4.Identity, -1), new(Matrix4x4.Identity, 0)];
        const uint gray = 0xFF000000u | ((uint)LampGray << 16) | ((uint)LampGray << 8) | LampGray;
        var geometry = Geometry(LampFlags, QuadCorners, UpNormals, ClumpMaterial(gray, "crate"));
        return Clump(frames, [geometry], [new Atom(1, 0, [Plugin(0xA06, 1, 0)])]);
    }

    /// <summary>
    ///     The ghost clump: the crate's frames and quad, its one atomic storing <see cref="UnrenderedAtomicFlags" />.
    /// </summary>
    public static byte[] GhostClump()
    {
        Frame[] frames =
        [
            new(Matrix4x4.CreateTranslation(CrateRootTranslation), -1),
            new(Matrix4x4.CreateTranslation(CrateAtomicTranslation), 0)
        ];
        var geometry = QuadGeometry(ClumpMaterial(0xFFFFFFFF, "crate"));
        return Clump(frames, [geometry], [new Atom(1, 0, [Plugin(0xA06, 1, 0)])], UnrenderedAtomicFlags);
    }

    /// <summary>
    ///     The glass clump: the crate's frames and quad, its material <see cref="GlassRgba" /> (textured <c>crate</c>), its
    ///     one atomic with no plugin, so the default callback draws it in place.
    /// </summary>
    public static byte[] GlassClump()
    {
        Frame[] frames =
        [
            new(Matrix4x4.CreateTranslation(CrateRootTranslation), -1),
            new(Matrix4x4.CreateTranslation(CrateAtomicTranslation), 0)
        ];
        var geometry = QuadGeometry(ClumpMaterial(GlassRgba, "crate"));
        return Clump(frames, [geometry], [new Atom(1, 0, [])]);
    }

    private static byte[] Lamp()
    {
        const string area = @"oblivion\design\work\studioprojects\zones\Test\Lamp\";
        var world = new Guid("50000000-0000-0000-0000-0000000000F1");
        byte[] ambient = [LampAmbient, LampAmbient, LampAmbient, 255];
        byte[] white = [255, 255, 255, 255];
        (string Class, byte[] Entity)[] entities =
        [
            ("CZone", Entity("CZone", Guid.NewGuid(), 0, Attach(world), Place(Placement(Vector3.Zero)))),
            ("CPlayerSpawner", Entity("CPlayerSpawner", Guid.NewGuid(), 0, Named("1"),
                Place(Placement(new Vector3(2, 0, 2))))),
            ("CColorLight", OblivionPspWorldMaterialsTestData.Light(new Vector3(0, 10, 0), ambient, (0u, U32(2)),
                (3u, U32(1)))),
            ("CColorLight", OblivionPspWorldMaterialsTestData.Light(new Vector3(0, 10, 0), white, (0u, U32(1)),
                (3u, U32(1)))),
            ("CStaticObject", Entity("CStaticObject", Guid.NewGuid(), 0, Named("lamp"), Attach(LampGuid),
                PlaceHidden(LampPlacement, 0))),
            ("CStaticObject", Entity("CStaticObject", Guid.NewGuid(), 0, Named("plain"), Attach(CrateGuid),
                PlaceHidden(Matrix4x4.CreateTranslation(5, 0, 5), 0))),
            ("CStaticObject", Entity("CStaticObject", Guid.NewGuid(), 0, Named("ghost"), Attach(GhostGuid),
                PlaceHidden(Matrix4x4.CreateTranslation(8, 0, 5), 0))),
            ("CStaticObject", Entity("CStaticObject", Guid.NewGuid(), 0, Named("glass"), Attach(GlassGuid),
                PlaceHidden(Matrix4x4.CreateTranslation(11, 0, 5), 0)))
        ];
        var registry = entities.GroupBy(static entity => entity.Class)
            .Select(static group => (group.Key, group.Count())).ToArray();
        var parts = new List<byte[]>
        {
            Registry(registry),
            Resource(string.Empty, Guid.NewGuid(), "rwID_TEXDICTIONARY", area + "x.txd",
                Dictionary(OblivionPspWorldTestData.Clut, "crate")),
            Resource(string.Empty, world, "rwID_WORLD", area + @"Build Output\PSP\w.bsp", TexturedWorld()),
            Resource(string.Empty, LampGuid, "rwID_CLUMP", area + "lamp.dff", LampClump()),
            Resource(string.Empty, CrateGuid, "rwID_CLUMP", area + "crate.dff", CrateClump()),
            Resource(string.Empty, GhostGuid, "rwID_CLUMP", area + "ghost.dff", GhostClump()),
            Resource(string.Empty, GlassGuid, "rwID_CLUMP", area + "glass.dff", GlassClump())
        };
        parts.AddRange(entities.Select(static entity => entity.Entity));
        return Concat(parts.ToArray());
    }

    private static byte[] Props(byte[]? effectResource)
    {
        const string area = @"oblivion\design\work\studioprojects\zones\Test\Props\";
        var world = new Guid("50000000-0000-0000-0000-0000000000F0");
        var away = Matrix4x4.CreateTranslation(20, 0, 20);
        (string Class, byte[] Entity)[] entities =
        [
            ("CZone", Entity("CZone", Guid.NewGuid(), 0, Attach(world), Place(Placement(Vector3.Zero)))),
            ("CPlayerSpawner", Entity("CPlayerSpawner", Guid.NewGuid(), 0, Named("1"),
                Place(Placement(new Vector3(2, 0, 2))))),
            ("CContainerBehaviour", Entity("CContainerBehaviour", Guid.NewGuid(), 0, Named("chest"),
                Attach(CrateGuid), PlaceHidden(ChestPlacement, 0))),
            ("CContainerBehaviour", Entity("CContainerBehaviour", Guid.NewGuid(), 0, Named("stash"),
                Attach(CrateGuid), PlaceHidden(away, uint.MaxValue))),
            ("CDoor", Entity("CDoor", Guid.NewGuid(), 0, Named("door"), Attach(CrateGuid),
                PlaceHidden(Matrix4x4.CreateTranslation(6, 0, 1), uint.MaxValue))),
            ("CSceneObject", Entity("CSceneObject", Guid.NewGuid(), 0, Named("torch"), Attach(FxGuid, Fx2Guid),
                PlaceHidden(Matrix4x4.CreateTranslation(1, 2, 1), 0), Section("CSceneObject", (0u, U32(uint.MaxValue))))),
            ("CSceneObject", Entity("CSceneObject", Guid.NewGuid(), 0, Named("dark"), Attach(FxGuid),
                PlaceHidden(Matrix4x4.CreateTranslation(2, 2, 2), 0), Section("CSceneObject", (0u, U32(0))))),
            ("CSceneObject", Entity("CSceneObject", Guid.NewGuid(), 0, Named("both"), Attach(FxGuid, CrateGuid),
                PlaceHidden(Matrix4x4.CreateTranslation(5, 0, 3), 0), Section("CSceneObject", (0u, U32(1))))),
            ("AreaTriggerBox", Entity("AreaTriggerBox", Guid.NewGuid(), 0, Attach(CrateGuid),
                Place(Placement(new Vector3(7, 0, 3))))),
            ("CSkyDome", Entity("CSkyDome", Guid.NewGuid(), 0, Attach(FxGuid), Place(Placement(Vector3.Zero))))
        ];
        var registry = entities.GroupBy(static entity => entity.Class)
            .Select(static group => (group.Key, group.Count())).ToArray();
        var parts = new List<byte[]>
        {
            Registry(registry),
            Resource(string.Empty, Guid.NewGuid(), "rwID_TEXDICTIONARY", area + "x.txd",
                Dictionary(OblivionPspWorldTestData.Clut, "rock", "moss", "crate")),
            Resource(string.Empty, world, "rwID_WORLD", area + @"Build Output\PSP\w.bsp", TexturedWorld()),
            Resource(string.Empty, CrateGuid, "rwID_CLUMP", area + "crate.dff", CrateClump()),
            Resource(string.Empty, FxGuid, "rwID_RWS", area + "fx.rws", effectResource ?? FxRws()),
            Resource(string.Empty, Fx2Guid, "rwID_RWS", area + "fx2.rws", Fx2Rws())
        };
        parts.AddRange(entities.Select(static entity => entity.Entity));
        return Concat(parts.ToArray());
    }

    private static byte[] Sky()
    {
        const string area = @"oblivion\design\work\studioprojects\zones\Test\Sky\";
        var world = new Guid("50000000-0000-0000-0000-0000000000F2");
        (string Class, byte[] Entity)[] entities =
        [
            ("CZone", Entity("CZone", Guid.NewGuid(), 0, Attach(world), Place(Placement(Vector3.Zero)))),
            ("CPlayerSpawner", Entity("CPlayerSpawner", Guid.NewGuid(), 0, Named("1"),
                Place(Placement(new Vector3(2, 0, 2))))),
            ("CSkyDome", Entity("CSkyDome", Guid.NewGuid(), 0, Attach(SkyGuid), PlaceHidden(ChestPlacement, 0)))
        ];
        var registry = entities.GroupBy(static entity => entity.Class)
            .Select(static group => (group.Key, group.Count())).ToArray();
        var parts = new List<byte[]>
        {
            Registry(registry),
            Resource(string.Empty, Guid.NewGuid(), "rwID_TEXDICTIONARY", area + "x.txd",
                Dictionary(OblivionPspWorldTestData.Clut, "rock", "moss", "crate")),
            Resource(string.Empty, world, "rwID_WORLD", area + @"Build Output\PSP\w.bsp", TexturedWorld()),
            Resource(string.Empty, SkyGuid, "rwID_RWS", area + "sky.rws", SkyRws())
        };
        parts.AddRange(entities.Select(static entity => entity.Entity));
        return Concat(parts.ToArray());
    }

    private static byte[] Triangle(ushort v0, ushort v1, ushort v2, ushort material)
    {
        // File order v1, v0, material, v2 (RwGeometry reads the first two swapped).
        var bytes = new byte[8];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, v1);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), v0);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), material);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(6), v2);
        return bytes;
    }
}
