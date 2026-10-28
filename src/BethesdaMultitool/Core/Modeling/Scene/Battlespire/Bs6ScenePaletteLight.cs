using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Battlespire;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     The Shared palette light programs a Battlespire world view's level draws (palette light Stage A, adoption 7.4;
///     docs/formats/battlespire-bsi-lighting-20261008.md sections 3 to 10, docs/formats/battlespire-game-exe-sky-water-20261027.md
///     sections 2 and 5): GAME.EXE's face and flat light per pixel through each texture's HTBL, then the line's haze by view
///     depth, decoded x555.
/// </summary>
/// <remarks>
///     <para>
///         <b>Faces</b> (<see cref="FaceProgram" />, one material per textured primitive of a mesh, one document per mesh):
///         Pixel evaluation; base min((b &lt;&lt; 8) + A, 0x3F00), b the plane header byte as an Int32 Face stream
///         (<see cref="LightByteStream" />, one per triangle, the plane's own) and A the state's scalar
///         <see cref="AmbientScalar" />; one <c>QuadraticFalloff</c> term in the Placement frame: the lights the placement
///         lists, R^T (P - O) in BS6 units (<see cref="BattlespirePointLighting.TryList" />), against the mesh-frame position
///         (<see cref="PositionStream" />, a Float32 x3 Vertex stream, each corner / 256 in GAME.EXE's own frame, y down),
///         the registered lights a PlacementFace input (<see cref="RegisteredStream" />, up to five ordinals per triangle in
///         registration order, -1 after the last), d^2 &lt;= r^2, the float32 sum truncated once, the second and third d^2
///         exchanged when five register (<see cref="FiveLightPermutation" />) and nothing added once B reaches 0x3F00;
///         clamp [0, 0x3F00], shift 9; row table the texture's HTBL (<see cref="RampTable" />: 32 rows of 128 x555 codes,
///         column t &gt;&gt; 1); post <see cref="Haze" />; output x555 widened by bit replication. Texel 0 is transparent
///         when the texture's BHDR +8 bit 0 (the color key) is set (owner call O4); the bit is read from the entry's image
///         0, the image the mesh path draws (Assumed: which BHDR the span routines' key bit comes from on an entry of
///         several images is not traced; <c>BattlespirePaletteLightRetailTests</c> counts the entries whose images
///         disagree on it).
///     </para>
///     <para>
///         <b>Flats</b> (<see cref="FlatProgram" />): Instance evaluation at the sprite's position; base A (the FLAT submit's
///         byte is 0); <c>QuadraticFalloff</c> over every LITD light in the World frame, d^2 &lt; r^2, each term truncated
///         and saturating at 0x3F00; the haze at the sprite's view depth (an Instance post); texel 0 always transparent.
///     </para>
///     <para>
///         <b>States</b> (<see cref="Environment" />): the default (the line's A, its HAZE.nnn, far and start) and, when
///         HAZE.666 reads, <see cref="UnderWaterState" /> (A 6,144, HAZE.666, far 1,024, start 8), chosen per frame when the
///         uncorrected eye's engine y (down) is strictly greater than the line's water level (10,000 on a line without
///         water). The player light is off in both (owner call O3), so no player light set exists to disable.
///     </para>
///     <para>
///         <b>Placements</b>: one record per OBJD, keyed by <see cref="PlacementInstance" /> (the OBJD's element identity in
///         the world legend: top byte 11, the OBJD ordinal below) and ordinal 0, and the lit read names the OBJD's placement
///         node <see cref="PlacementName" /> (<see cref="WorldScenePlacementName" />), so the route maps each drawn node to
///         its record through its nearest named ancestor inside the level's one world instance.
///     </para>
///     <para>
///         <b>Exactness</b> (<see cref="DrawnNote" />): faces that register no light, and every face at 0x3F00, draw GAME.EXE's
///         row exactly, relative to the stated light list; faces that register one to five lights are evaluated per pixel
///         where GAME.EXE samples every 8 pixels, and their rows are approximate until the Bucket-B rounding measurement
///         (float32 round to nearest against GAME.EXE's 24-bit round toward zero); flats likewise, and they are exact only if
///         the FLAT submit's zero reaches +0x48; the haze is exact at constant depth up to the rounding measurement (Shared
///         computes trunc(k (start - z)) in float32 rounded to nearest where GAME.EXE computes trunc(-(k / w - c0)), c0 =
///         k start, at 24-bit precision toward zero; the Bucket-B measurement prints the level differences) and
///         approximate on sloped mesh spans (GAME.EXE advances it per pixel pair). Solid color planes and stems no entry
///         matches are not programmed: they keep their read color, unhazed, in both states.
///     </para>
/// </remarks>
internal static class Bs6ScenePaletteLight
{
    /// <summary>The mapping's rule id (the programs' provenance) and the environment's revision.</summary>
    public const string RuleId = "bmt.battlespire.palette-light/1";

    /// <summary>The per-triangle plane header byte stream's name.</summary>
    public const string LightByteStream = "bmt.battlespire.plane-light-byte";

    /// <summary>The per-triangle plane header byte stream's semantic.</summary>
    public const string LightByteSemantic = "bmt.battlespire.plane-header-byte-1";

    /// <summary>The per-vertex mesh-frame position stream's name.</summary>
    public const string PositionStream = "bmt.battlespire.mesh-frame-position";

    /// <summary>The per-vertex mesh-frame position stream's semantic.</summary>
    public const string PositionSemantic = "bmt.battlespire.mesh-frame-bs6-units";

    /// <summary>The per-triangle registered light stream's name (a placement record's stream).</summary>
    public const string RegisteredStream = "bmt.battlespire.registered-lights";

    /// <summary>The environment's ambient scalar, A.</summary>
    public const string AmbientScalar = "a";

    /// <summary>The environment's haze far scalar.</summary>
    public const string HazeFarScalar = "haze.far";

    /// <summary>The environment's haze start scalar.</summary>
    public const string HazeStartScalar = "haze.start";

    /// <summary>The environment's line haze table id (the default state draws it; under water draws HAZE.666 for it).</summary>
    public const string LineHazeTable = "haze";

    /// <summary>The environment's HAZE.666 table id.</summary>
    public const string UnderWaterHazeTable = "haze.666";

    /// <summary>The environment's LITD light set.</summary>
    public const string LightSet = "litd";

    /// <summary>The environment's default state.</summary>
    public const string DefaultState = "default";

    /// <summary>The environment's under-water state.</summary>
    public const string UnderWaterState = "under-water";

    /// <summary>The prefix of a ramp table's id: <c>htbl/</c> and the ramp's texture identity.</summary>
    public const string RampTablePrefix = "htbl/";

    /// <summary>The shift from L to the HTBL row: L &gt;&gt; 9.</summary>
    public const int RowShift = 9;

    /// <summary>The words of one HTBL row (column = texel &gt;&gt; 1).</summary>
    public const int RampColumns = BsiLightRamp.RowWords;

    /// <summary>The registered lights a triangle carries in <see cref="RegisteredStream" />.</summary>
    public const int RegisteredComponents = BattlespirePointLighting.MaximumRegistered;

    /// <summary>The world legend's category byte of an OBJD placement (its ordinal plus one).</summary>
    public const ulong PlacementCategory = 11;

    /// <summary>A under water (0x11135), the value <c>BattlespireEnvironmentSettings.UnderWaterAmbient</c> also states.</summary>
    public const int UnderWaterAmbient = 6144;

    /// <summary>The suffix a programmed material and image carry.</summary>
    public const string Suffix = " palette light";

    /// <summary>What the programs draw and what is approximate, as the scene note, the native row and the Inspection say.</summary>
    public const string DrawnNote =
        "drawn per pixel by Shared palette light programs: each face from min((b << 8) + A, 0x3F00) plus the LITD lights " +
        "it registers (d^2 <= r^2, float32, the second and third d^2 exchanged when five register, none added at " +
        "0x3F00), each flat at its position from A plus every LITD light with d^2 < r^2, through the texture's own HTBL " +
        "(row L >> 9, word t / 2), then the line's HAZE.nnn by view depth, x555 widened by bit replication; texel 0 " +
        "transparent on color-keyed textures (BHDR +8 bit 0 of the entry's image 0, Assumed) and on every flat; under " +
        "water (the eye below the line's water level) A " +
        "6,144, HAZE.666, far 1,024, start 8. Exact relative to the stated light list: faces that register no light and " +
        "faces at 0x3F00. Approximate: faces that register lights are evaluated per pixel where GAME.EXE samples L every " +
        "8 pixels, and their rows (and the flats') use float32 rounded to nearest where GAME.EXE runs 24-bit arithmetic " +
        "toward zero (a Bucket-B measurement states the difference); flats are exact only if the FLAT submit's zero " +
        "reaches +0x48 (not traced); the haze is per pixel at the true depth, exact at constant depth up to the rounding " +
        "measurement (float32 trunc(k (start - z)) rounded to nearest where GAME.EXE computes trunc(-(k / w - c0)) at " +
        "24-bit precision toward zero; the Bucket-B measurement prints the level differences), where GAME.EXE advances a " +
        "sloped span's fog once per pixel pair; a flat is hazed once at its view depth, exact while the camera does not " +
        "pitch (BMT's flats turn about +Y only). Solid color planes and stems no BSI.BSA entry matches keep their read " +
        "color, unhazed, in both states (GAME.EXE's fill writer looks them up in the haze tables). Not drawn: the player " +
        "light (owner call O3), object-carried lights, the LITD flicker, the door zones' states, the tint path and the " +
        "water's tint of what lies behind it";

    /// <summary>The five-light distance exchange: d^2 of the second and third registered lights swapped.</summary>
    public static IReadOnlyList<int> FiveLightPermutation { get; } = [0, 2, 1, 3, 4];

    /// <summary>The map from the level document's coordinates to GAME.EXE's BS6 units: Q = diag(1, -1, -1) over 256.</summary>
    public static Matrix4x4 EngineFromDocument { get; } = Matrix4x4.CreateScale(1 / 256f, -1 / 256f, -1 / 256f);

    /// <summary>The rule every program carries.</summary>
    public static SceneMaterialRule Rule { get; } = new(RuleId, SceneValueProvenance.ReverseEngineered,
        "GAME.EXE light rows and haze (docs/formats/battlespire-bsi-lighting-20261008.md sections 3 to 10): " +
        "L = clamp(min((b << 8) + A, 0x3F00) + point lights, 0, 0x3F00), the HTBL u16 at row L >> 9, word t / 2, then " +
        "HAZE.nnn by view depth");

    /// <summary>The face light term's rule.</summary>
    public static SceneMaterialRule FaceRule { get; } = new(BattlespirePointLighting.RuleId,
        SceneValueProvenance.ReverseEngineered,
        "sub_afa80 (verifier v06 2,000 of 2,000): the float32 sum of I' - slope d^2 over the registered lights with " +
        "d^2 <= r^2, truncated once; sub_afe67 exchanges the second and third d^2 when five register");

    /// <summary>The flat light term's rule.</summary>
    public static SceneMaterialRule FlatRule { get; } = new(BattlespirePointLighting.RuleId,
        SceneValueProvenance.ReverseEngineered,
        "sub_8bc56 (v06 1,500 of 1,500): trunc(I' - slope d^2) for every light with d^2 < r^2 at the flat's position, " +
        "saturating at 0x3F00");

    /// <summary>The output's rule.</summary>
    public static SceneMaterialRule OutputRule { get; } = new(BsiDisplayPalette.LightRampRowRuleId,
        SceneValueProvenance.Assumed, BsiDisplayPalette.LightRampRowEvidence);

    /// <summary>The placement identity of an OBJD: its world legend element (top byte 11, the ordinal below).</summary>
    /// <param name="ordinal">The OBJD ordinal in OBJS.</param>
    /// <returns>The identity.</returns>
    public static ulong PlacementInstance(int ordinal)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ordinal);
        return (PlacementCategory << 56) | (ulong)ordinal;
    }

    /// <summary>The name a lit read gives an OBJD's placement node (<see cref="WorldScenePlacementName" />, ordinal 0).</summary>
    /// <param name="ordinal">The OBJD ordinal in OBJS.</param>
    /// <returns>For example <c>0B00000000000003#0</c>.</returns>
    public static string PlacementName(int ordinal)
    {
        return WorldScenePlacementName.Format(PlacementInstance(ordinal), 0);
    }

    /// <summary>The table id of a ramp.</summary>
    /// <param name="rampIdentity">The ramp's texture identity (<see cref="Bs6SceneRampBinding.RampIdentity" />).</param>
    /// <returns>The id.</returns>
    public static string RampTableId(string rampIdentity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rampIdentity);
        return RampTablePrefix + rampIdentity;
    }

    /// <summary>
    ///     The environment id of one lit read: the SHA-256 of the rule, the level, the line's light and haze, the tables and
    ///     every input image the read resolved, so one id names one content (<c>ClassicPaletteLightRegistry</c> refuses an id
    ///     with other content).
    /// </summary>
    /// <param name="levelSha256">The level's SHA-256.</param>
    /// <param name="request">The line's inputs.</param>
    /// <param name="ambient">The line's A.</param>
    /// <param name="inputs">Every resolved mesh's and sprite's identity and image identities, in resolution order.</param>
    /// <returns>For example <c>bmt.battlespire.level-light/0123456789abcdef</c>.</returns>
    public static string EnvironmentId(string levelSha256, Bs6ScenePaletteLightRequest request, int ambient,
        IEnumerable<string> inputs)
    {
        ArgumentNullException.ThrowIfNull(levelSha256);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(inputs);
        var culture = CultureInfo.InvariantCulture;
        var text = new StringBuilder(RuleId).Append('\n').Append(levelSha256).Append('\n')
            .Append(string.Create(culture, $"{request.Line}|{ambient}|{request.Haze.Describe()}|{request.WaterLevel}"))
            .Append('\n').Append(request.LineHaze?.Sha256).Append('\n').Append(request.UnderWaterHaze?.Sha256);
        foreach (var input in inputs)
        {
            text.Append('\n').Append(input);
        }

        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
        return "bmt.battlespire.level-light/" + digest[..16];
    }

    /// <summary>The program of one textured face primitive (see the type remarks).</summary>
    /// <param name="environmentId">The read's environment id.</param>
    /// <param name="baseImageDigest">The lowercase SHA-256 of the primitive's base PNG.</param>
    /// <param name="rampTable">The texture's ramp table id.</param>
    /// <param name="keyed">Whether texel 0 is transparent (the texture's color key).</param>
    /// <returns>The program.</returns>
    public static ScenePaletteLightProgram FaceProgram(string environmentId, string baseImageDigest, string rampTable,
        bool keyed)
    {
        var falloff = ScenePaletteLightTerm.QuadraticFalloff(LightSet, ScenePaletteLightFrame.Placement,
            SceneCompareFunction.LessEqual, ScenePaletteLightAccumulation.SumThenTruncate, RegisteredInput(),
            PositionInput(), FiveLightPermutation, ScenePaletteLightValue.FromLiteral(BsiLightRamp.MaximumLight),
            FaceRule);
        var row = new ScenePaletteLightRow(ScenePaletteLightEvaluation.Pixel,
            [
                new ScenePaletteLightBaseTerm(ScenePaletteLightValue.FromInput(LightByteInput()),
                    BattlespireLevelLight.PlaneByteShift),
                new ScenePaletteLightBaseTerm(ScenePaletteLightValue.FromScalar(AmbientScalar))
            ], [falloff], RowShift, baseMaximum: BsiLightRamp.MaximumLight, minimum: 0,
            maximum: BsiLightRamp.MaximumLight);
        return new ScenePaletteLightProgram(Rule, environmentId, baseImageDigest, row, Output(), rampTable,
            Haze(ScenePaletteLightEvaluation.Pixel), keyed ? 0 : null);
    }

    /// <summary>The program of one drawn flat's sprite (see the type remarks).</summary>
    /// <param name="environmentId">The read's environment id.</param>
    /// <param name="baseImageDigest">The lowercase SHA-256 of the sprite's base PNG.</param>
    /// <param name="rampTable">The sprite's ramp table id.</param>
    /// <returns>The program.</returns>
    public static ScenePaletteLightProgram FlatProgram(string environmentId, string baseImageDigest, string rampTable)
    {
        var falloff = ScenePaletteLightTerm.QuadraticFalloff(LightSet, ScenePaletteLightFrame.World,
            SceneCompareFunction.Less, ScenePaletteLightAccumulation.TruncateEach, rule: FlatRule);
        var row = new ScenePaletteLightRow(ScenePaletteLightEvaluation.Instance,
            [new ScenePaletteLightBaseTerm(ScenePaletteLightValue.FromScalar(AmbientScalar))], [falloff], RowShift,
            minimum: 0, maximum: BsiLightRamp.MaximumLight);
        return new ScenePaletteLightProgram(Rule, environmentId, baseImageDigest, row, Output(), rampTable,
            Haze(ScenePaletteLightEvaluation.Instance), 0);
    }

    /// <summary>The plane header byte input: one Int32 per triangle.</summary>
    /// <returns>The input.</returns>
    public static ScenePaletteLightInput LightByteInput()
    {
        return new ScenePaletteLightInput(LightByteStream, ScenePaletteLightInputDomain.Face,
            SceneAttributeComponentType.Int32);
    }

    /// <summary>The mesh-frame position input: three Float32 per vertex.</summary>
    /// <returns>The input.</returns>
    public static ScenePaletteLightInput PositionInput()
    {
        return new ScenePaletteLightInput(PositionStream, ScenePaletteLightInputDomain.Vertex,
            SceneAttributeComponentType.Float32, 0, 3);
    }

    /// <summary>The registered lights input: five Int32 per triangle from the placement's record.</summary>
    /// <returns>The input.</returns>
    public static ScenePaletteLightInput RegisteredInput()
    {
        return new ScenePaletteLightInput(RegisteredStream, ScenePaletteLightInputDomain.PlacementFace,
            SceneAttributeComponentType.Int32, 0, RegisteredComponents);
    }

    /// <summary>A per-triangle Int32 Face stream.</summary>
    /// <param name="name">The stream's name.</param>
    /// <param name="semantic">Its semantic.</param>
    /// <param name="values">One value per triangle, in triangle order.</param>
    /// <returns>The stream.</returns>
    public static SceneAttributeStream FaceStream(string name, string semantic, IReadOnlyList<int> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var bytes = new byte[values.Count * sizeof(int)];
        for (var k = 0; k < values.Count; k++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(k * sizeof(int)), values[k]);
        }

        return new SceneAttributeStream(name, semantic, SceneAttributeDomain.Face, SceneAttributeComponentType.Int32, 1,
            values.Count, bytes);
    }

    /// <summary>
    ///     The mesh-frame position stream of a primitive: each vertex's corner in GAME.EXE's frame (y and z back to down
    ///     and forward) times 1/256, the operand <see cref="BattlespireFaceSphere" /> builds a face's sphere from, so a
    ///     corner's value equals the sphere's corner exactly.
    /// </summary>
    /// <param name="vertices">The primitive's vertices (native mesh units under Q).</param>
    /// <returns>The Vertex stream.</returns>
    public static SceneAttributeStream PositionStreamOf(IReadOnlyList<SceneVertex> vertices)
    {
        ArgumentNullException.ThrowIfNull(vertices);
        var bytes = new byte[vertices.Count * 3 * sizeof(float)];
        for (var k = 0; k < vertices.Count; k++)
        {
            var position = MeshFramePosition(vertices[k].Position);
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(k * 12), position.X);
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(k * 12 + 4), position.Y);
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(k * 12 + 8), position.Z);
        }

        return new SceneAttributeStream(PositionStream, PositionSemantic, SceneAttributeDomain.Vertex,
            SceneAttributeComponentType.Float32, 3, vertices.Count, bytes);
    }

    /// <summary>A document vertex position (native units under Q) in GAME.EXE's mesh frame, BS6 units.</summary>
    /// <param name="document">The document position.</param>
    /// <returns>The mesh-frame position.</returns>
    public static Vector3 MeshFramePosition(Vector3 document)
    {
        return new Vector3(document.X * BattlespireFaceSphere.PointScale, -document.Y * BattlespireFaceSphere.PointScale,
            -document.Z * BattlespireFaceSphere.PointScale);
    }

    /// <summary>A light at a position, its radius, r^2, I' and slope as GAME.EXE's float32 values.</summary>
    /// <param name="light">The LITD light.</param>
    /// <param name="position">Its position: BS6 world units, or the placement's mesh frame.</param>
    /// <returns>The Shared light.</returns>
    public static ScenePaletteLight ToLight(BattlespirePointLight light, Vector3 position)
    {
        ArgumentNullException.ThrowIfNull(light);
        return new ScenePaletteLight(position, light.Radius, light.RadiusSquared, light.Intensity, light.Slope);
    }

    /// <summary>A texture's HTBL as a ColorCodes table: 32 rows of 128 x555 words, column texel &gt;&gt; 1, as stored.</summary>
    /// <param name="id">The table id (<see cref="RampTableId" />).</param>
    /// <param name="htbl">The image palette's retained HTBL table.</param>
    /// <returns>The table.</returns>
    public static ScenePaletteLightTable RampTable(string id, ScenePaletteTable htbl)
    {
        return new ScenePaletteLightTable(id, ScenePaletteLightTableLayout.ColorCodes, htbl, RampColumns, 1,
            ScenePaletteLightCodeFormat.X555);
    }

    /// <summary>A HAZE.nnn as a ChannelTables table, its 12,288 bytes as stored.</summary>
    /// <param name="id">The table id.</param>
    /// <param name="table">The parsed table.</param>
    /// <param name="fileName">Its file name.</param>
    /// <returns>The table.</returns>
    public static ScenePaletteLightTable HazeTable(string id, BattlespireColorTables table, string fileName)
    {
        ArgumentNullException.ThrowIfNull(table);
        var content = new ScenePaletteTable(fileName, "bmt.battlespire.haze-channel-tables/3x32x32", "GAMEDATA",
            table.Bytes);
        return new ScenePaletteLightTable(id, ScenePaletteLightTableLayout.ChannelTables, content);
    }

    /// <summary>The environment of one lit read (see the type remarks).</summary>
    /// <param name="id">Its id (<see cref="EnvironmentId" />).</param>
    /// <param name="request">The line's inputs; its line haze table must be present.</param>
    /// <param name="ambient">The line's A.</param>
    /// <param name="lights">The level's LITD lights, in record order.</param>
    /// <param name="ramps">Every ramp table the programs name.</param>
    /// <param name="placements">One record per programmed OBJD.</param>
    /// <param name="images">The decoded base images.</param>
    /// <returns>The environment.</returns>
    public static ScenePaletteLightEnvironment Environment(string id, Bs6ScenePaletteLightRequest request, int ambient,
        IReadOnlyList<BattlespirePointLight> lights, IEnumerable<ScenePaletteLightTable> ramps,
        IEnumerable<ScenePaletteLightPlacement> placements, IEnumerable<ScenePaletteIndexImage> images)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(lights);
        var lineHaze = request.LineHaze ??
                       throw new InvalidOperationException("A palette light environment needs the line's haze table.");
        var tables = new List<ScenePaletteLightTable>(ramps)
        {
            HazeTable(LineHazeTable, lineHaze, request.Haze.FileName)
        };
        var states = new List<ScenePaletteLightState> { new(DefaultState) };
        ScenePaletteLightStateSelector? selector = null;
        if (request.UnderWaterHaze is { } under)
        {
            tables.Add(HazeTable(UnderWaterHazeTable, under, BattlespireHaze.UnderWater.FileName));
            states.Add(new ScenePaletteLightState(UnderWaterState,
                new Dictionary<string, long>
                {
                    [AmbientScalar] = UnderWaterAmbient,
                    [HazeFarScalar] = BattlespireHaze.UnderWater.Far,
                    [HazeStartScalar] = BattlespireHaze.UnderWater.Start
                },
                new Dictionary<string, string> { [LineHazeTable] = UnderWaterHazeTable }));
            selector = new ScenePaletteLightStateSelector(ScenePaletteLightAxis.Y, request.WaterLevel, UnderWaterState);
        }

        var scalars = new Dictionary<string, long>
        {
            [AmbientScalar] = ambient,
            [HazeFarScalar] = request.Haze.Far,
            [HazeStartScalar] = request.Haze.Start
        };
        var set = new ScenePaletteLightSet(LightSet, lights.Select(light => ToLight(light, light.Position)));
        return new ScenePaletteLightEnvironment(id, EngineFromDocument, states, tables, lightSets: [set],
            scalars: scalars, stateSelector: selector, placements: placements, images: images, revision: RuleId);
    }

    /// <summary>The <c>paletteLight</c> object of the read's lighting row.</summary>
    /// <param name="environment">The read's environment.</param>
    /// <param name="request">The line's inputs.</param>
    /// <param name="checkedPlanes">The programmed plane placements checked through the drawn document.</param>
    /// <param name="differing">How many of those have a triangle whose program light is not the baked rule's.</param>
    /// <param name="triangles">The triangles checked.</param>
    /// <param name="withoutTriangles">The checked plane placements that draw no triangle.</param>
    /// <param name="fallbacks">The meshes and sprites drawn by the baked variants instead, with the reason.</param>
    /// <returns>The facts.</returns>
    public static JsonObject Row(ScenePaletteLightEnvironment environment, Bs6ScenePaletteLightRequest request,
        int checkedPlanes, int differing, int triangles, int withoutTriangles, IReadOnlyList<string> fallbacks)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(fallbacks);
        return new JsonObject
        {
            ["rule"] = RuleId,
            ["programRevision"] = ScenePaletteLightProgram.Revision,
            ["environment"] = environment.Id,
            ["environmentDigest"] = environment.Digest,
            ["states"] = new JsonArray(environment.States.Select(static state => (JsonNode?)state.Id).ToArray()),
            ["underWater"] = request.UnderWaterHaze is null
                ? request.UnderWaterReason ?? "HAZE.666 does not read"
                : string.Create(CultureInfo.InvariantCulture,
                    $"the eye's engine y greater than {request.WaterLevel} (y down: below the water): A 6144, " +
                    $"HAZE.666, far 1024, start 8"),
            ["haze"] = request.Haze.Describe(),
            ["placements"] = environment.Placements.Count,
            ["rampTables"] = environment.Tables.Count(static table =>
                table.Id.StartsWith(RampTablePrefix, StringComparison.Ordinal)),
            ["images"] = environment.Images.Count,
            ["centroidCheck"] = new JsonObject
            {
                ["planes"] = checkedPlanes,
                ["differ"] = differing,
                ["triangles"] = triangles,
                ["planesWithoutTriangles"] = withoutTriangles,
                ["reads"] = "each triangle's Face stream, its record ordinals and its Vertex stream positions"
            },
            ["colorKey"] = "BHDR +8 bit 0 of the entry's image 0 (Assumed: the span routines' BHDR on an entry of " +
                           "several images is not traced)",
            ["fallbacks"] = new JsonArray(fallbacks.Select(static entry => (JsonNode?)entry).ToArray()),
            ["note"] = DrawnNote
        };
    }

    /// <summary>The x555 decode every program ends with.</summary>
    private static ScenePaletteLightOutput Output()
    {
        return new ScenePaletteLightOutput(ScenePaletteLightOutputKind.X555Replicated, rule: OutputRule);
    }

    /// <summary>The haze post: GAME.EXE's slope-0 fog level over the state's table, far and start.</summary>
    private static ScenePaletteLightPost Haze(ScenePaletteLightEvaluation evaluation)
    {
        return new ScenePaletteLightPost(LineHazeTable, ScenePaletteLightLevel.Fog(
                ScenePaletteLightValue.FromScalar(HazeStartScalar), ScenePaletteLightValue.FromScalar(HazeFarScalar),
                ScenePaletteLightValue.FromLiteral(BattlespireHaze.FogBias),
                ScenePaletteLightValue.FromLiteral(BattlespireHaze.LevelMask),
                ScenePaletteLightValue.FromLiteral(BattlespireHaze.LevelShift)),
            evaluation);
    }
}
