using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Shadowkey;

/// <summary>Which Shared palette light program a lit zone terrain draws (owner call O6).</summary>
internal enum ShadowkeyZoneLightProgram
{
    /// <summary>6r51.app's vertex light: the stored cell light, the depth falloff, the player light, one clamp, the fog.</summary>
    VertexLight,

    /// <summary>The October 26 stand-in (F1): one row per triangle, its centroid light at zero view distance, no fog.</summary>
    TriangleRow
}

/// <summary>A request to build a zone terrain with a palette light program (the world view's attached sources only).</summary>
/// <param name="Program">The program the terrain draws.</param>
internal sealed record ShadowkeyZoneLightRequest(ShadowkeyZoneLightProgram Program);

/// <summary>What a lit terrain carries: its environment, the program it draws and its programmed materials.</summary>
/// <param name="Environment">The environment every terrain program names.</param>
/// <param name="Program">The program drawn.</param>
/// <param name="ProgrammedMaterials">The programmed materials: one per drawn texture.</param>
internal sealed record ShadowkeyZonePaletteLightResult(
    ScenePaletteLightEnvironment Environment,
    ShadowkeyZoneLightProgram Program,
    int ProgrammedMaterials)
{
    /// <summary>The <c>paletteLight</c> object of the terrain's native row.</summary>
    /// <returns>The facts, as JSON members.</returns>
    public JsonObject Row()
    {
        var notDrawn = new JsonArray();
        foreach (var item in ShadowkeyZonePaletteLight.NotDrawn(Program))
        {
            notDrawn.Add((JsonNode)item);
        }

        return new JsonObject
        {
            ["drawn"] = true,
            ["rule"] = ShadowkeyZonePaletteLight.RuleId,
            ["programRevision"] = ScenePaletteLightProgram.Revision,
            ["program"] = ShadowkeyZonePaletteLight.ProgramName(Program),
            ["environment"] = Environment.Id,
            ["environmentDigest"] = Environment.Digest,
            ["programmedMaterials"] = ProgrammedMaterials,
            ["light"] = Program == ShadowkeyZoneLightProgram.VertexLight
                ? ShadowkeyZonePaletteLight.VertexLightRule
                : ShadowkeyZoneShading.LightRule,
            ["streams"] = Program == ShadowkeyZoneLightProgram.VertexLight
                ? new JsonArray(ShadowkeyZonePaletteLight.LightStream, ShadowkeyZonePaletteLight.CellStream,
                    ShadowkeyZonePaletteLight.OffsetStream)
                : new JsonArray(ShadowkeyZonePaletteLight.TriangleRowStream),
            ["faceList"] = "each programmed primitive states its triangle list as its face list (one face per triangle)",
            ["fog"] = Program == ShadowkeyZoneLightProgram.VertexLight
                ? string.Create(CultureInfo.InvariantCulture,
                    $"per pixel: level min({ShadowkeyZonePaletteLight.FogLevelMaximum}, (floor(z) x {ShadowkeyZonePaletteLight.FogScale}) >> {ShadowkeyZonePaletteLight.FogLevelShift}) through the .zfg; W+0x5C8 = 0x10000 / 12 as an integer (Inferred)")
                : "not drawn (the stand-in is drawn at zero view distance)",
            ["output"] = "each 4-bit channel times 17 (Assumed)",
            ["notDrawn"] = notDrawn
        };
    }
}

/// <summary>
///     The Shared palette light programs a Shadowkey zone's terrain draws in the world view (palette light Stage A,
///     adoption 7.3; <c>docs/formats/shadowkey-6r51-zone-textures-20261026.md</c> sections 5 and 6): 6r51.app's vertex light
///     through the zone's <c>.zlu</c> and its <c>.zfg</c> fog, decoded RGB444 times 17.
/// </summary>
/// <remarks>
///     <para>
///         <b>Vertex light</b> (<see cref="VertexProgram" />, the default, <see cref="ShadowkeyZoneLightProgram.VertexLight" />):
///         Vertex evaluation, screen-linear; base = W+0x484 (<see cref="AmbientScalar" />, 0: one access 0x1005DAF8 and no
///         writer, Inferred) plus the cell light of the vertex's UN-nudged grid corner as the game stores it
///         (<see cref="LightStream" />: the <c>.zmp</c> u16 calc_lights 0x1000F130 writes, clamped to [0, 0x3F00] at load;
///         NOT <see cref="ShadowkeyZoneShading.CornerLight" />, which already clamps to [0x400, 0x3F00]); terms
///         <c>ViewDepthLinear</c> (minus floor(z) / 2: one row per two tiles) and <c>ChebyshevGridBonus</c> (the camera
///         +0x228 player light, +12, +8, +4 levels at Chebyshev cell distance 0, 1, 2 between the camera's cell and the cell
///         passed to the drawer, <see cref="CellStream" />, in its default state: Assumed, Open); ONE clamp [0x400, 0x3F00]
///         after every term (0x1005DC84..0x1005DCA0); row (L &gt;&gt; 8) + k, k the passed cell's light-row offset
///         (<see cref="OffsetStream" />, a Face input); the <c>.zlu</c> as a ColorCodes table (256 rows of 256 RGB444
///         codes); the <c>.zfg</c> post per pixel at level min(15, (floor(z) W+0x5C8) &gt;&gt; 20), W+0x5C8 = 0x10000 / 12
///         at zoom 0x100 (the integer 5,461: Inferred); output RGB444 times 17 (Assumed).
///     </para>
///     <para>
///         <b>Inputs.</b> Stage A admits only Vertex inputs before the clamp, so the passed cell rides an Int32 x 2 Vertex
///         stream. The terrain shares no vertex (three a kept triangle), so per-face values cost no added vertex: every
///         vertex of a face carries the face's passed cell. The light stream is Int32 x 1, the offset an Int32 Face stream
///         over the primitive's face list (its triangle list).
///     </para>
///     <para>
///         <b>Exactness.</b> Exact at the vertices with W+0x484 = 0 (Inferred) and the +0x228 bonus in its default state
///         (Assumed). Inside a triangle the light is interpolated screen-linearly and floored per pixel; 6r51.app draws a
///         scanline span at ONE row, ((L_left + L_right) &gt;&gt; 9) + k, when its left minus right end light lies in
///         -0x800..+0x800 inclusive, else a per-pixel ramp from the left end light (Emulated: investigator and
///         verifier, 2026-11-11; docs/formats section 5), so rows inside a triangle are approximate. Where a
///         triangle's three vertex lights lie within 0x800 of each other its spans mostly draw at one row (Inferred:
///         the edge walk's fixed-point drift can still make a span of a triangle whose light range is near 0x800
///         ramp). There the tested samples differed from BMT by as many as 4 rows; no bound is established. Not
///         drawn: the texel mask from a weighted depth of 4 tiles (C7), the far rasterizers' affine spans from 5
///         tiles (C6), entity flicker, the full-bright and quarter-light states and the <c>.sur</c> scroll.
///     </para>
///     <para>
///         <b>The stand-in</b> (<see cref="TriangleRowProgram" />, <see cref="ShadowkeyZoneLightProgram.TriangleRow" />):
///         the October 26 rule as a Constant program, the row <see cref="ShadowkeyZoneShading.TriangleRow" /> per triangle
///         as a Face input (<see cref="TriangleRowStream" />), the <c>.zlu</c>, no fog. One switch in code
///         (<c>ShadowkeyPaletteLightEnvironment.Program</c>) chooses it; no setting does.
///     </para>
///     <para>
///         <b>Frame.</b> The engine frame is the zone document's own (x, row, height) in mesh units, 256 a tile, so
///         <see cref="EngineFromDocument" /> is the identity: the grid bonus reads x and row (axes X and Y), the depth terms
///         the drawn view depth in mesh units, as the game's 8.8 tile coordinates measure it.
///     </para>
///     <para>
///         <b>Base images.</b> Each programmed material binds a copy of its texture's indexed PNG (PLTE the zone
///         <c>.pal</c>, which the game never draws: the stock fallback and every writer show those colors), because Shared
///         hashes and decodes a legacy PNG; the environment holds its decoded indices.
///     </para>
/// </remarks>
internal static class ShadowkeyZonePaletteLight
{
    /// <summary>The mapping's rule id (the programs' provenance) and the environment's revision.</summary>
    public const string RuleId = "bmt.shadowkey.palette-light/1";

    /// <summary>The per-vertex stored cell light stream (Int32 x 1).</summary>
    public const string LightStream = "bmt.shadowkey.zone.cell-light";

    /// <summary>The per-vertex passed cell stream (Int32 x 2: column, row).</summary>
    public const string CellStream = "bmt.shadowkey.zone.passed-cell";

    /// <summary>The per-triangle light-row offset stream k (Int32 x 1, Face).</summary>
    public const string OffsetStream = "bmt.shadowkey.zone.light-row-offset";

    /// <summary>The per-triangle stand-in row stream (Int32 x 1, Face).</summary>
    public const string TriangleRowStream = "bmt.shadowkey.zone.triangle-row";

    /// <summary>
    ///     The diagnostic a terrain drawn by the vertex light raises, stating what it draws (Information); what it does not
    ///     draw stays under <c>bmt.shadowkey.zone.view-terms-not-drawn</c>.
    /// </summary>
    public const string DrawnDiagnostic = "bmt.shadowkey.zone.palette-light";

    /// <summary>The semantic every Shadowkey palette light stream carries.</summary>
    public const string Semantic = "bmt.shadowkey.zone.light";

    /// <summary>The environment's <c>.zlu</c> table id.</summary>
    public const string LightTableId = "zlu";

    /// <summary>The environment's <c>.zfg</c> table id.</summary>
    public const string FogTableId = "zfg";

    /// <summary>The environment's one state.</summary>
    public const string StateId = "default";

    /// <summary>The scalar W+0x484.</summary>
    public const string AmbientScalar = "w484";

    /// <summary>The scalar W+0x5C8 (the fog scale at the default zoom).</summary>
    public const string FogScaleScalar = "w5c8";

    /// <summary>W+0x484 in a static view: 0 (Inferred).</summary>
    public const long Ambient = 0;

    /// <summary>W+0x5C8 at zoom 0x100: 0x10000 / 12 as an integer (Inferred).</summary>
    public const long FogScale = 0x10000 / 12;

    /// <summary>The fog level's right shift: <c>&gt;&gt; 8 &gt;&gt; 12</c>.</summary>
    public const int FogLevelShift = 20;

    /// <summary>The highest fog level.</summary>
    public const int FogLevelMaximum = ShadowkeyFogTable.Levels - 1;

    /// <summary>The highest stored cell light: calc_lights clamps to [0, 0x3F00].</summary>
    public const int StoredLightMaximum = 0x3F00;

    /// <summary>The light's right shift to a row.</summary>
    public const int LightShift = 8;

    /// <summary>The grid cell size in mesh units.</summary>
    public const int CellSize = ShadowkeyZoneShading.UnitsPerTile;

    /// <summary>What the vertex light draws, as the native row states it.</summary>
    public const string VertexLightRule =
        "per vertex L = W+0x484 (0, Inferred) + the stored cell light of the UN-nudged grid corner (clamped [0, 0x3F00] " +
        "at load) - floor(view depth) / 2 + the player light (+12, +8, +4 levels at Chebyshev cell distance 0, 1, 2 " +
        "from the camera's cell to the passed cell; camera +0x228 in its default state, Assumed), clamped once to " +
        "[0x400, 0x3F00] after every term (0x1005DAA8..0x1005DCA0); row (L >> 8) + k through the .zlu; interpolated " +
        "screen-linearly and floored per pixel (6r51.app draws a span at one row, ((La + Lb) >> 9) + k, when its " +
        "left minus right end light lies in -0x800..+0x800 inclusive, else a per-pixel ramp: Emulated, investigator " +
        "and verifier 2026-11-11; where a triangle's three lights lie within 0x800, the tested samples differed from " +
        "BMT by as many as 4 rows, and the edge walk's fixed-point drift can still make such a span ramp near 0x800; " +
        "no bound is established)";

    /// <summary>The player light bonus per Chebyshev cell distance, in light units (a level is 256).</summary>
    public static IReadOnlyList<long> PlayerLightBonuses { get; } = [12 * 256, 8 * 256, 4 * 256];

    /// <summary>The engine frame: the zone document's own (see the type remarks).</summary>
    public static Matrix4x4 EngineFromDocument => Matrix4x4.Identity;

    /// <summary>The rule every program carries.</summary>
    public static SceneMaterialRule Rule { get; } = new(RuleId, SceneValueProvenance.ReverseEngineered,
        "6R51.APP zone drawer 0x1005D784 (docs/formats/shadowkey-6r51-zone-textures-20261026.md sections 5 and 6): " +
        "the vertex light, one clamp [0x400, 0x3F00], row (L >> 8) + k through the .zlu, the .zfg fog by view depth");

    /// <summary>The program's name in the native row.</summary>
    public static string ProgramName(ShadowkeyZoneLightProgram program)
    {
        return program == ShadowkeyZoneLightProgram.VertexLight ? "vertex-light" : "triangle-row";
    }

    /// <summary>What the program does not draw, as the native row states it.</summary>
    public static IReadOnlyList<string> NotDrawn(ShadowkeyZoneLightProgram program)
    {
        List<string> items =
        [
            "the texel mask from a weighted depth of 4 tiles (C7)",
            "the far rasterizers' affine spans from 5 tiles (C6)",
            "entity flicker, the full-bright and quarter-light states",
            "the .sur scroll (drawn at frame 0)"
        ];
        if (program == ShadowkeyZoneLightProgram.TriangleRow)
        {
            items.Insert(0, "the depth falloff, the player light and the .zfg fog (zero view distance)");
        }
        else
        {
            items.Insert(0, "one row per shallow span (Emulated; rows inside a triangle are interpolated per pixel)");
        }

        return items;
    }

    /// <summary>
    ///     The cell light the game stores for grid corner (i, j): the <c>.zmp</c> cell u16, clamped to [0, 0x3F00] as
    ///     calc_lights leaves it (every retail cell already lies there).
    /// </summary>
    public static int StoredLight(ShadowkeyZoneMap map, int i, int j)
    {
        ArgumentNullException.ThrowIfNull(map);
        return Math.Clamp((int)map.Cell(i, j).Light, 0, StoredLightMaximum);
    }

    /// <summary>A programmed material's name: <c>&lt;stem&gt;.ztxNN light</c>.</summary>
    public static string MaterialName(string stem, int texture)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{stem}.ztx{texture:00} light");
    }

    /// <summary>A programmed primitive's name: <c>lit/ztxNN</c>.</summary>
    public static string PrimitiveName(int texture)
    {
        return string.Create(CultureInfo.InvariantCulture, $"lit/ztx{texture:00}");
    }

    /// <summary>The stored light input.</summary>
    public static ScenePaletteLightInput LightInput()
    {
        return new ScenePaletteLightInput(LightStream, ScenePaletteLightInputDomain.Vertex,
            SceneAttributeComponentType.Int32);
    }

    /// <summary>The passed cell input (column, row).</summary>
    public static ScenePaletteLightInput CellInput()
    {
        return new ScenePaletteLightInput(CellStream, ScenePaletteLightInputDomain.Vertex,
            SceneAttributeComponentType.Int32, 0, 2);
    }

    /// <summary>The light-row offset input k.</summary>
    public static ScenePaletteLightInput OffsetInput()
    {
        return new ScenePaletteLightInput(OffsetStream, ScenePaletteLightInputDomain.Face,
            SceneAttributeComponentType.Int32);
    }

    /// <summary>The stand-in row input.</summary>
    public static ScenePaletteLightInput TriangleRowInput()
    {
        return new ScenePaletteLightInput(TriangleRowStream, ScenePaletteLightInputDomain.Face,
            SceneAttributeComponentType.Int32);
    }

    /// <summary>The program of a request (see the type remarks).</summary>
    public static ScenePaletteLightProgram Program(ShadowkeyZoneLightProgram program, string environmentId,
        string baseImageDigest)
    {
        return program == ShadowkeyZoneLightProgram.VertexLight
            ? VertexProgram(environmentId, baseImageDigest)
            : TriangleRowProgram(environmentId, baseImageDigest);
    }

    /// <summary>The vertex light program (see the type remarks).</summary>
    public static ScenePaletteLightProgram VertexProgram(string environmentId, string baseImageDigest)
    {
        var row = new ScenePaletteLightRow(ScenePaletteLightEvaluation.Vertex,
            [
                new ScenePaletteLightBaseTerm(ScenePaletteLightValue.FromScalar(AmbientScalar)),
                new ScenePaletteLightBaseTerm(ScenePaletteLightValue.FromInput(LightInput()))
            ],
            [
                ScenePaletteLightTerm.ViewDepthLinear(ScenePaletteLightValue.FromLiteral(1),
                    ScenePaletteLightValue.FromLiteral(2), Rule),
                ScenePaletteLightTerm.ChebyshevGridBonus(ScenePaletteLightValue.FromLiteral(CellSize),
                    PlayerLightBonuses, CellInput(), ScenePaletteLightAxis.X, ScenePaletteLightAxis.Y, Rule)
            ],
            LightShift, ScenePaletteLightValue.FromInput(OffsetInput()), ScenePaletteLightInterpolation.ScreenLinear,
            minimum: ShadowkeyZoneShading.MinimumLight, maximum: ShadowkeyZoneShading.MaximumLight);
        var fog = new ScenePaletteLightPost(FogTableId, ScenePaletteLightLevel.Packed(
            ScenePaletteLightValue.FromLiteral(FogLevelMaximum), ScenePaletteLightValue.FromScalar(FogScaleScalar),
            ScenePaletteLightValue.FromLiteral(FogLevelShift)));
        return new ScenePaletteLightProgram(Rule, environmentId, baseImageDigest, row,
            new ScenePaletteLightOutput(ScenePaletteLightOutputKind.Rgb444Times17, rule: Rule), LightTableId, fog);
    }

    /// <summary>The stand-in's Constant program (see the type remarks).</summary>
    public static ScenePaletteLightProgram TriangleRowProgram(string environmentId, string baseImageDigest)
    {
        var row = new ScenePaletteLightRow(ScenePaletteLightEvaluation.Constant,
            [new ScenePaletteLightBaseTerm(ScenePaletteLightValue.FromInput(TriangleRowInput()))]);
        return new ScenePaletteLightProgram(Rule, environmentId, baseImageDigest, row,
            new ScenePaletteLightOutput(ScenePaletteLightOutputKind.Rgb444Times17, rule: Rule), LightTableId);
    }

    /// <summary>A raw Int32 stream: <paramref name="values" /> holds count x components values in order.</summary>
    public static SceneAttributeStream Stream(string name, SceneAttributeDomain domain, int components,
        IReadOnlyList<int> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var bytes = new byte[values.Count * sizeof(int)];
        for (var n = 0; n < values.Count; n++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(n * sizeof(int)), values[n]);
        }

        return new SceneAttributeStream(name, Semantic, domain, SceneAttributeComponentType.Int32, components,
            values.Count / components, bytes);
    }

    /// <summary>
    ///     The environment id: the SHA-256 of the program, the <c>.zlu</c> and <c>.zfg</c> bytes and every base image, so one
    ///     id names one content (<c>ClassicPaletteLightRegistry</c> refuses an id with other content).
    /// </summary>
    public static string EnvironmentId(ShadowkeyZoneLightProgram program, ReadOnlySpan<byte> zlu,
        ReadOnlySpan<byte> zfg, IEnumerable<string> images)
    {
        ArgumentNullException.ThrowIfNull(images);
        var text = new StringBuilder(RuleId).Append('\n').Append(ProgramName(program)).Append('\n')
            .Append(Convert.ToHexStringLower(SHA256.HashData(zlu))).Append('\n')
            .Append(Convert.ToHexStringLower(SHA256.HashData(zfg)));
        foreach (var image in images.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            text.Append('\n').Append(image);
        }

        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
        return "bmt.shadowkey.zone-light/" + digest[..16];
    }

    /// <summary>The environment of one zone terrain (see the type remarks).</summary>
    /// <param name="id">Its id (<see cref="EnvironmentId" />).</param>
    /// <param name="stem">The zone stem, for the tables' names.</param>
    /// <param name="zlu">The inflated <c>.zlu</c> (131,072 bytes).</param>
    /// <param name="zfg">The inflated <c>.zfg</c> (131,072 bytes).</param>
    /// <param name="images">The decoded base images.</param>
    /// <param name="zluLocation">The <c>.zlu</c>'s location, or null.</param>
    /// <param name="zfgLocation">The <c>.zfg</c>'s location, or null.</param>
    /// <returns>The environment.</returns>
    /// <exception cref="InvalidDataException">A table is not 131,072 bytes.</exception>
    public static ScenePaletteLightEnvironment Environment(string id, string stem, ReadOnlySpan<byte> zlu,
        ReadOnlySpan<byte> zfg, IEnumerable<ScenePaletteIndexImage> images, SceneSourceLocation? zluLocation = null,
        SceneSourceLocation? zfgLocation = null)
    {
        ArgumentNullException.ThrowIfNull(stem);
        if (zlu.Length != ShadowkeyLightTable.PayloadLength || zfg.Length != ShadowkeyFogTable.PayloadLength)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{stem}': a light table and a fog table are {ShadowkeyLightTable.PayloadLength} bytes each, got {zlu.Length} and {zfg.Length}."));
        }

        var light = new ScenePaletteLightTable(LightTableId, ScenePaletteLightTableLayout.ColorCodes,
            new ScenePaletteTable(stem + ".zlu", "u16le[256][256] 0x0RGB", stem + ".zlu", zlu, zluLocation),
            ShadowkeyLightTable.PaletteEntries, 0, ScenePaletteLightCodeFormat.Rgb444);
        var fog = new ScenePaletteLightTable(FogTableId, ScenePaletteLightTableLayout.PackedCodes,
            new ScenePaletteTable(stem + ".zfg", "u16le[16][4096] 0x0RGB", stem + ".zfg", zfg, zfgLocation));
        var scalars = new Dictionary<string, long>(StringComparer.Ordinal)
        {
            [AmbientScalar] = Ambient,
            [FogScaleScalar] = FogScale
        };
        return new ScenePaletteLightEnvironment(id, EngineFromDocument, [new ScenePaletteLightState(StateId)],
            [light, fog], scalars: scalars, images: images, revision: RuleId);
    }
}
