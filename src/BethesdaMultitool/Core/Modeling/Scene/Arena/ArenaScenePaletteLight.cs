using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Core.Worlds;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>
///     Which palette light program a programmed Arena material carries (<see cref="ArenaScenePaletteLight.Program" />): the
///     light function of the faces it draws, or the flat it draws.
/// </summary>
internal enum ArenaSceneLightGroup
{
    /// <summary>Walls, doors, transparent walls, platform sides, MAP2 storeys, edge plates and diagonals: the wall function.</summary>
    Wall,

    /// <summary>A chasm's walls: the wall function over the floor pass's lights.</summary>
    PitWall,

    /// <summary>Floors, the interior ceiling and platform undersides: the floor function per pixel.</summary>
    Floor,

    /// <summary>Platform tops and authored caps: never shaded.</summary>
    Cap,

    /// <summary>BMT's chasm water and lava surfaces: one row for the whole surface.</summary>
    Surface,

    /// <summary>A shaded flat: the wall function at its anchor.</summary>
    Flat,

    /// <summary>A flat with F bit 3: never shaded.</summary>
    UnshadedFlat
}

/// <summary>
///     The light state ACD.EXE draws an Arena level in (docs/formats/arena-light-and-walk-20261010.md section 1.7): the
///     thresholds C8E7 and C8E9, the inner-side penalty BB02, the player's light radius per pass, which level lights are
///     listed, the water row 3C87 &gt;&gt; 8 and the palette entries the schedule writes.
/// </summary>
/// <param name="StateId">The environment's one state id (for example <c>interior</c> or <c>dawn-3</c>).</param>
/// <param name="Shaded">False where the game draws every texel raw (an exterior by clear day: C398 bit 0x8000).</param>
/// <param name="Fog">FOG.LGT and the fog color 0x64 in place of NORMAL.LGT and 0x70.</param>
/// <param name="Threshold">C8E7: a light at or past this row contributes nothing; the floor function's cap.</param>
/// <param name="Unlit">C8E9: the wall function's row when no light reaches the face.</param>
/// <param name="InnerPenalty">BB02: 8 indoors, 2 outdoors (0000:AC13).</param>
/// <param name="WallPlayerRadius">The player's light radius in the wall pass (solid walls and platforms).</param>
/// <param name="FloorPlayerRadius">The player's light radius in the floor pass (floors, ceilings, pit walls; flats).</param>
/// <param name="LevelLights">Whether the level's lights are listed (S: flats, and lamps when lit).</param>
/// <param name="LampsLit">Whether a city's lamps carry their 0x380 light (night, dawn and dusk).</param>
/// <param name="WaterRow">The row the water and lava take (3C87 &gt;&gt; 8 outdoors at night, dawn and dusk), or null for raw.</param>
/// <param name="FlatTableRebuilt">Whether the flats' table rows 13 and 14 are all C3C6 (a rebuild) or 16 zeros first.</param>
/// <param name="PaletteOverrides">The palette entries the moment writes over PAL.COL (0x71 and 1 to 8 outdoors), display RGBA8.</param>
/// <param name="Description">What the state is and where each value comes from, for the Inspection and the native row.</param>
internal sealed record ArenaSceneLightMoment(
    string StateId,
    bool Shaded,
    bool Fog,
    int Threshold,
    int Unlit,
    int InnerPenalty,
    int WallPlayerRadius,
    int FloorPlayerRadius,
    bool LevelLights,
    bool LampsLit,
    int? WaterRow,
    bool FlatTableRebuilt,
    IReadOnlyDictionary<int, ScenePaletteEntry> PaletteOverrides,
    string Description)
{
    /// <summary>
    ///     An interior's state (section 1.7): NORMAL.LGT with C8E7 14, C8E9 13, BB02 8, the player's light 320 and the S:
    ///     flats; a fog interior (the *CEILING third number) FOG.LGT, the player's light 640 in the wall pass and 320 in the
    ///     floor pass, no other light (C3DC = 1), and the flats' table rebuilt by the FOG.LGT load (2294:0C56).
    /// </summary>
    /// <param name="fogInterior">The level's .INF sets the fog-interior flag (DGROUP:CB5C).</param>
    /// <returns>The state.</returns>
    public static ArenaSceneLightMoment Interior(bool fogInterior)
    {
        var none = new Dictionary<int, ScenePaletteEntry>();
        if (fogInterior)
        {
            return new ArenaSceneLightMoment("fog-interior", true, true, ArenaScenePaletteLight.ShadedThreshold,
                ArenaScenePaletteLight.ShadedUnlit, ArenaScenePaletteLight.InteriorPenalty,
                ArenaScenePaletteLight.FogPlayerRadius, ArenaScenePaletteLight.PlayerRadius, false, false, null, true,
                none,
                "a fog interior (the *CEILING third number): FOG.LGT, fog color 0x64, C8E7 14, C8E9 13, BB02 8, the " +
                "player's light 640 for walls and platforms and 320 for floors, ceilings, pit walls and flats (the " +
                "floor pass runs before the fog hook sets 640, verifier correction 1), no other light (C3DC = 1); " +
                "palette entries 1 to 8 and 0x71 as PAL.COL stores them (the interior DAC is not traced)");
        }

        return new ArenaSceneLightMoment("interior", true, false, ArenaScenePaletteLight.ShadedThreshold,
            ArenaScenePaletteLight.ShadedUnlit, ArenaScenePaletteLight.InteriorPenalty,
            ArenaScenePaletteLight.PlayerRadius, ArenaScenePaletteLight.PlayerRadius, true, false, null, false, none,
            "an interior: NORMAL.LGT, fog color 0x70, C8E7 14, C8E9 13, BB02 8, the player's light 320 (no Light " +
            "effect), the level's S: flats at five eighths of 256 S; the flats' table as the level load builds it, " +
            "rows 13 and 14 16 zeros then C3C6 (Assumed: the level entered fresh, in clear weather by day; a rebuild " +
            "the player's history made, 2294:0B8A or 2294:0B78..0B85, would make them all C3C6); palette entries 1 to 8 " +
            "and 0x71 as PAL.COL stores them (the interior DAC is not traced)");
    }
}

/// <summary>
///     What the world view asks an Arena scene read for: the publisher of its palette light environment and, for an
///     exterior, the moment its sky shows (an interior's state needs no clock).
/// </summary>
/// <param name="Publish">Registers the document's environment; called once, after the document validates.</param>
/// <param name="Exterior">The exterior's state, or null when the document has no moment.</param>
/// <param name="ExteriorReason">Why an exterior has no moment, or null.</param>
internal sealed record ArenaSceneLightRequest(
    Action<ScenePaletteLightEnvironment> Publish,
    ArenaSceneLightMoment? Exterior,
    string? ExteriorReason);

/// <summary>
///     How an exported Arena interior shows the player's light (LIT-EXPORT design 2026-11-11, owner decision D1, not yet
///     answered): the game always lights the area around the player, and without that light every face no level light
///     reaches is ONE flat color (0x70, the gray 0x64 in a fog interior). The choice is made in one place,
///     <see cref="ArenaScenePaletteLight.ExportDungeonLook" />.
/// </summary>
internal enum ArenaSceneDungeonLook
{
    /// <summary>
    ///     D1 (a), the recommended look: every face as the player's light draws it when the player stands at it, with the
    ///     level's lights (no frame of the game shows the whole level so; every face looks as it does when reached). Not
    ///     drawn: ACD.EXE's near walk draws a wall within 500 of the eye as a checkerboard of rows acc &gt;&gt; 8 and
    ///     (acc + 0x140) &gt;&gt; 8, rows 0 and 1 at distance 0; this look bakes row 0 alone, so its Exact is exact to the
    ///     program, not to the game.
    /// </summary>
    NearPlayer,

    /// <summary>D1 (b): the level's own lights only; every face they do not reach is the one fog color.</summary>
    LevelLightsOnly,

    /// <summary>D1 (c): the player's light frozen at the map's start point, with the level's lights; the rest as (b).</summary>
    LanternAtStart
}

/// <summary>
///     One Arena export read (LIT-EXPORT stage 1): the light request the shared read takes (its publisher is this
///     export's own, so nothing reaches a world view's registry) and the lowering of the document it returns, through the
///     world view's own program builder (<see cref="ArenaScenePaletteLight.Program" />) with the export's choices, then
///     <see cref="ClassicExportLight.Lower(ModelDocument, ClassicPaletteLightRegistry, string, string, CancellationToken)" />
///     over a private registry.
/// </summary>
/// <remarks>
///     <para>
///         <b>The export's choices.</b> Wall rows (walls, doors, platform sides, storeys, plates, diagonals and pit walls)
///         are Perspective instead of ScreenLinear, so the static bake splits them exactly along integer-row iso-lines
///         (stated approximation A4: the game interpolates them in screen space); floors stay Pixel rows (the bake's
///         centroid row with observed differences, A3). An interior takes the look
///         <see cref="ArenaScenePaletteLight.ExportDungeonLook" /> (D1); an exterior takes its moment with the player's
///         light dropped, as every look but (a) drops it (D1 is about dungeons; an exterior's night is O5).
///     </para>
///     <para>
///         <b>(a)</b> rebuilds every shaded program (walls, pit walls, floors and ceilings, shaded flats) with the row the
///         player's light gives at distance 0 (<see cref="ArenaScenePaletteLight.LanternRow" />, row 0 for the 320 and 640
///         radii): both octagonal terms are a minimum over lights and never below 0, so the row is that one value
///         everywhere, a Constant row, exact by proof; the level's lights cannot draw below it. With NORMAL.LGT, whose row 0
///         is the identity, the faces show their raw texels. Exact to the program, not to the game: ACD.EXE's near walk
///         draws a wall within 500 of the eye as a checkerboard of rows 0 and 1 at distance 0, not drawn here (the world
///         view's <see cref="ArenaScenePaletteLight.Approximations" /> name it too). <b>(b)</b> keeps the world view's programs (Perspective walls)
///         and lets the static bake drop the eye-attached light. <b>(c)</b> moves the player's light of both passes from
///         the eye to MHDR start point 0, which ACD.EXE copies untested (0000:E90B, docs/formats/reference/arena.md), as a
///         fixed light of the same radius; a read of another level than the map's starting level falls back to (b) and
///         says so (a parsed MIF always holds four start points, unused ones (0, 0), so slot 0 is used as ACD.EXE uses it).
///         The static bake also drops the 2,048 eye range (A2).
///     </para>
///     <para>
///         <b>Without light.</b> A read the shared read lit nothing for (an exterior read as a file, which has no location
///         and so no sky moment; a map of several levels; a failed lit pass) is returned with the
///         <see cref="ClassicExportLight.NotAppliedCode" /> row FIRST, its reason the read's own (for an exterior file
///         <see cref="ClassicExportLight.NoSkyMomentReason" />).
///     </para>
///     <para>
///         <b>The read's notes.</b> A lowered document drops the world view's drawn note
///         (<see cref="ArenaScenePaletteLight.DiagnosticCode" />, which describes programs the written file does not hold)
///         and marks the <see cref="ArenaScenePaletteLight.RowKind" /> native row as the read's (an <c>export</c> field);
///         the light row states what the file shows, its dropped stages only those a program's terms read.
///     </para>
/// </remarks>
internal sealed class ArenaSceneExport
{
    private ScenePaletteLightEnvironment? _environment;

    /// <summary>Creates one export read.</summary>
    /// <param name="look">The look of an interior (D1).</param>
    /// <param name="exterior">The moment of an exterior that carries its location (a Maps entry), or null for a file.</param>
    /// <exception cref="ArgumentOutOfRangeException">The look is not defined.</exception>
    public ArenaSceneExport(ArenaSceneDungeonLook look, ArenaSceneLightMoment? exterior = null)
    {
        if (!Enum.IsDefined(look))
        {
            throw new ArgumentOutOfRangeException(nameof(look));
        }

        Look = look;
        Exterior = exterior;
        Request = new ArenaSceneLightRequest(Publish, exterior,
            exterior is null ? ClassicExportLight.NoSkyMomentReason : null);
    }

    /// <summary>The look of an interior.</summary>
    public ArenaSceneDungeonLook Look { get; }

    /// <summary>The exterior's moment, or null.</summary>
    public ArenaSceneLightMoment? Exterior { get; }

    /// <summary>The request the shared read takes (<see cref="ArenaSceneInputs.Light" />).</summary>
    public ArenaSceneLightRequest Request { get; }

    /// <summary>
    ///     The export read a reader's app options ask for: one in <see cref="ArenaScenePaletteLight.ExportDungeonLook" />
    ///     for <c>bmt.light=game</c>; null for <c>none</c> (the plain read; the workflow adds the unlit row) and for a read
    ///     that is not an export (no option: today's read).
    /// </summary>
    /// <param name="appOptions">The read's app options.</param>
    /// <returns>The export, or null.</returns>
    /// <exception cref="ArgumentException">The option holds another value than <c>game</c> or <c>none</c>.</exception>
    public static ArenaSceneExport? For(IReadOnlyDictionary<string, string> appOptions)
    {
        return ClassicExportLight.ModeOf(appOptions) == ClassicExportLightMode.Game
            ? new ArenaSceneExport(ArenaScenePaletteLight.ExportDungeonLook)
            : null;
    }

    /// <summary>A look's name in the light row, for example <c>D1 look (a)</c>.</summary>
    /// <param name="look">The look.</param>
    /// <returns>The name.</returns>
    public static string LookLabel(ArenaSceneDungeonLook look)
    {
        return look switch
        {
            ArenaSceneDungeonLook.NearPlayer => "D1 look (a)",
            ArenaSceneDungeonLook.LevelLightsOnly => "D1 look (b)",
            ArenaSceneDungeonLook.LanternAtStart => "D1 look (c)",
            _ => throw new ArgumentOutOfRangeException(nameof(look))
        };
    }

    /// <summary>Lowers the document the shared read returned for <see cref="Request" /> (see the type remarks).</summary>
    /// <param name="document">The document.</param>
    /// <param name="map">The parsed map, for the start point of look (c), or null for a wilderness chunk.</param>
    /// <param name="levels">What each level built.</param>
    /// <param name="cancellationToken">Cancels the bake.</param>
    /// <returns>The lit document with its light row first, or the read document with the not-applied row first.</returns>
    /// <exception cref="InvalidOperationException">A program is not one the world view's builder makes for its state.</exception>
    public ModelDocument Lower(ModelDocument document, ArenaMifFile? map, IReadOnlyList<ArenaSceneLevelResult> levels,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(levels);
        if (_environment is not { } environment)
        {
            return ClassicExportLight.WithRow(document, ClassicExportLight.NotAppliedRow(NotDrawnReason(document)));
        }

        var (moment, interior) = MomentOf(environment);
        var look = interior ? Look : ArenaSceneDungeonLook.LevelLightsOnly;
        string? startNote = null;
        var lit = environment;
        if (look == ArenaSceneDungeonLook.LanternAtStart)
        {
            var (start, note) = StartOf(map, levels);
            startNote = note;
            if (start is { } at)
            {
                lit = WithLanternAt(environment, at);
            }
            else
            {
                look = ArenaSceneDungeonLook.LevelLightsOnly;
            }
        }

        var materials = document.Materials.ToArray();
        for (var index = 0; index < materials.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var material = materials[index];
            if (material.Source is not { PaletteLight: { } program } source ||
                !string.Equals(program.Rule.Id, ArenaScenePaletteLight.RuleId, StringComparison.Ordinal) ||
                !string.Equals(program.Environment, environment.Id, StringComparison.Ordinal))
            {
                continue;
            }

            var group = ArenaScenePaletteLight.GroupOfProgram(program);
            var worldView = ArenaScenePaletteLight.Program(group, moment, program.Environment,
                program.BaseImageDigest, program.TransparentIndex);
            if (!string.Equals(worldView.Digest, program.Digest, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("The material " + material.Name + " carries a program the Arena " +
                                                    "builder does not make in the state " + moment.StateId + ".");
            }

            var export = ArenaScenePaletteLight.Program(group, moment, lit.Id, program.BaseImageDigest,
                program.TransparentIndex, ScenePaletteLightInterpolation.Perspective,
                look == ArenaSceneDungeonLook.NearPlayer);
            materials[index] = ScenePaletteLightMaterials.Create(material.Name, source.Layers[0].Binding,
                export, material.DoubleSided);
        }

        var registry = new ClassicPaletteLightRegistry();
        registry.Register(0, lit);
        return ClassicExportLight.Lower(AsExportRead(document, materials), registry, moment.StateId,
            Describe(moment, interior, look, startNote), cancellationToken);
    }

    /// <summary>Keeps the environment the shared read publishes (once, after the document validates).</summary>
    private void Publish(ScenePaletteLightEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        if (_environment is not null)
        {
            throw new InvalidOperationException("An Arena export reads one document; its environment is published once.");
        }

        _environment = environment;
    }

    /// <summary>The moment the shared read lit the document in: the exterior's, or an interior's by its state id.</summary>
    private (ArenaSceneLightMoment Moment, bool Interior) MomentOf(ScenePaletteLightEnvironment environment)
    {
        var state = environment.States[0].Id;
        if (Exterior is { } exterior && string.Equals(state, exterior.StateId, StringComparison.Ordinal))
        {
            return (exterior, false);
        }

        ArenaSceneLightMoment[] interiors = [ArenaSceneLightMoment.Interior(false), ArenaSceneLightMoment.Interior(true)];
        foreach (var interior in interiors)
        {
            if (string.Equals(state, interior.StateId, StringComparison.Ordinal))
            {
                return (interior, true);
            }
        }

        throw new InvalidOperationException("The palette light environment " + environment.Id + " is in the state " +
                                            state + ", which no Arena export moment names.");
    }

    /// <summary>
    ///     The engine position of MHDR start point 0 (ACD.EXE copies it untested, 0000:E90B; native x west and z south, the
    ///     engine frame's own), when the read holds exactly the map's starting level; else null, with what was used or why
    ///     not.
    /// </summary>
    private static (Vector3? Start, string Note) StartOf(ArenaMifFile? map, IReadOnlyList<ArenaSceneLevelResult> levels)
    {
        if (map is null || levels.Count != 1)
        {
            return (null, "no map start point applies to this read, so " +
                          LookLabel(ArenaSceneDungeonLook.LevelLightsOnly));
        }

        var level = levels[0].Level.Index;
        if (level != map.StartingLevelIndex)
        {
            return (null, string.Create(CultureInfo.InvariantCulture,
                $"level {level} is not the map's starting level {map.StartingLevelIndex}, so " +
                $"{LookLabel(ArenaSceneDungeonLook.LevelLightsOnly)}"));
        }

        if (map.StartPoints.Count == 0)
        {
            return (null, "the map holds no start point, so " + LookLabel(ArenaSceneDungeonLook.LevelLightsOnly));
        }

        var start = map.StartPoints[0];
        return (new Vector3(start.X, 0f, start.Y), string.Create(CultureInfo.InvariantCulture,
            $"MHDR start point 0 (x {start.X}, z {start.Y})"));
    }

    /// <summary>The environment with every eye-attached light fixed at a position (its offset kept), under its own id.</summary>
    private static ScenePaletteLightEnvironment WithLanternAt(ScenePaletteLightEnvironment environment, Vector3 start)
    {
        var sets = environment.LightSets.Select(set => new ScenePaletteLightSet(set.Id, set.Lights.Select(light =>
            light.Attachment == ScenePaletteLightAttachment.Eye
                ? new ScenePaletteLight(start + light.Position, light.Radius, light.RadiusSquared, light.Intensity,
                    light.Slope)
                : light), set.EyeRange)).ToArray();
        return new ScenePaletteLightEnvironment(environment.Id + "/lantern-at-start", environment.EngineFromWorld,
            environment.States, environment.Tables, environment.Palettes, sets, environment.Scalars,
            environment.StateSelector, environment.Placements, environment.Images.Values, environment.Revision);
    }

    /// <summary>The state in words for the light row.</summary>
    private static string Describe(ArenaSceneLightMoment moment, bool interior, ArenaSceneDungeonLook look,
        string? startNote)
    {
        var culture = CultureInfo.InvariantCulture;
        var table = moment.Fog ? ArenaScenePaletteLight.FogLightFileName : ArenaSkyRules.NormalLightFileName;
        if (!interior)
        {
            return string.Create(culture,
                $"Arena exterior at the moment {moment.StateId} of its location's sky, {table}, the player's light dropped");
        }

        var fog = moment.Fog ? ArenaScenePaletteLight.FogFogColor : ArenaScenePaletteLight.NormalFogColor;
        return look switch
        {
            ArenaSceneDungeonLook.NearPlayer => string.Create(culture,
                $"Arena {moment.StateId}, {table}, {LookLabel(look)}: every face as the player's light draws it when the " +
                $"player stands at it (row {ArenaScenePaletteLight.LanternRow(ArenaSceneLightGroup.Wall, moment)} for " +
                $"walls, {ArenaScenePaletteLight.LanternRow(ArenaSceneLightGroup.Floor, moment)} for floors, ceilings " +
                $"and flats); no frame of the game shows the whole level so; not drawn: ACD.EXE's checkerboard of rows " +
                $"0 and 1 on walls within 500 of the eye, so Exact means exact to this program, not to the game"),
            ArenaSceneDungeonLook.LanternAtStart => string.Create(culture,
                $"Arena {moment.StateId}, {table}, {LookLabel(look)}: the level's lights and the player's light frozen at " +
                $"{startNote}; every face neither reaches is the fog color 0x{fog:X2}"),
            _ => string.Create(culture,
                $"Arena {moment.StateId}, {table}, {LookLabel(look)}: the level's lights only; every face they do not " +
                $"reach is the fog color 0x{fog:X2}{(startNote is null ? string.Empty : " (" + startNote + ")")}")
        };
    }

    /// <summary>Why the shared read lit nothing: its <see cref="ArenaScenePaletteLight.RowKind" /> row's reason.</summary>
    private static string NotDrawnReason(ModelDocument document)
    {
        foreach (var row in document.NativeStates)
        {
            if (!string.Equals(row.Kind, ArenaScenePaletteLight.RowKind, StringComparison.Ordinal) ||
                JsonNode.Parse(row.PayloadJson) is not JsonObject payload ||
                payload["drawn"]?.GetValue<bool>() != false ||
                payload["reason"]?.GetValue<string>() is not { Length: > 0 } reason)
            {
                continue;
            }

            return reason;
        }

        return "the read drew no palette light program";
    }

    /// <summary>
    ///     A copy of the read document with the export's materials, without the world view's drawn note
    ///     (<see cref="ArenaScenePaletteLight.DiagnosticCode" />: it describes programs the written file does not hold; the
    ///     export's light row says what the file shows) and with each <see cref="ArenaScenePaletteLight.RowKind" /> native
    ///     row marked as the read's; every other member kept.
    /// </summary>
    private static ModelDocument AsExportRead(ModelDocument source, IEnumerable<SceneMaterial> materials)
    {
        var diagnostics = source.Diagnostics.Where(static diagnostic =>
            !string.Equals(diagnostic.Code, ArenaScenePaletteLight.DiagnosticCode, StringComparison.Ordinal));
        var native = source.NativeStates.Select(static state =>
        {
            if (!string.Equals(state.Kind, ArenaScenePaletteLight.RowKind, StringComparison.Ordinal) ||
                JsonNode.Parse(state.PayloadJson) is not JsonObject payload)
            {
                return state;
            }

            payload["export"] = "this row describes the read's palette light programs; the export baked them into " +
                                "variant images (its light row, the first diagnostic) and the written file holds no program";
            return new SceneNativeState(state.Target, state.Kind, state.Version, payload.ToJsonString(),
                state.SourceLocation,
                state.HasRawContent ? new ReadOnlyMemory<byte>(state.CopyRawContent()) : (ReadOnlyMemory<byte>?)null);
        });
        return new ModelDocument(source.SourceFormat, source.Name, source.Scenes, source.Nodes, source.Meshes,
                materials, source.Images, source.Samplers, source.Animations, source.DefaultSceneIndex,
                source.SourceIdentity, source.ExtrasJson, source.Skins, diagnostics, source.Units,
                source.SourceBasis, native, source.LayerSets, source.Palettes, source.Cameras)
            { SourceProvenance = source.SourceProvenance, ReflectedFaces = source.ReflectedFaces };
    }
}

/// <summary>One light the level lists (0000:081A and the night lamps, section 1.2), before the five-eighths shrink.</summary>
/// <param name="Column">The voxel column (0 is the east edge).</param>
/// <param name="Row">The voxel row (0 is the north edge).</param>
/// <param name="Radius">The stored radius: S &lt;&lt; 8 for an S: flat, 0x380 for a lamp.</param>
/// <param name="Lamp">
///     A city lamp (MAP1 0x801D or 0x801E in a city exterior: 2294:02B4 swaps every 0x801E back to 0x801D at night), lit
///     only at night, dawn and dusk.
/// </param>
internal readonly record struct ArenaSceneLightSource(int Column, int Row, int Radius, bool Lamp);

/// <summary>
///     What a lit pass adds to an unlit read of the same level (review A2-B5), stated in the native row: the legacy-PNG
///     copies and their decoded index images, charged to the texture and flat pixel budgets
///     (<see cref="ArenaSceneMemory.TextureWorkingAllowance" />, <see cref="ArenaSceneMemory.FlatWorkingAllowance" />), the
///     inner-side stream, carried by the face bound's Assumed <see cref="ArenaSceneMemory.BytesPerQuad" /> (32 bytes a wall
///     quad), and the primitives the light groups split the sub-meshes into.
/// </summary>
/// <param name="LegacyImages">The legacy-PNG copies the programmed materials bind.</param>
/// <param name="LegacyBytes">The bytes charged for them: each copy's PNG, its index image and 4,096.</param>
/// <param name="InnerSideStreamBytes">The bytes of every inner-side stream (8 a wall or pit-wall vertex).</param>
/// <param name="Primitives">The lit level's face and ceiling primitives.</param>
/// <param name="UnsplitPrimitives">The primitives the same sub-meshes make unlit (one per sub-mesh, faces and ceiling).</param>
internal readonly record struct ArenaSceneLightCost(
    int LegacyImages,
    long LegacyBytes,
    long InnerSideStreamBytes,
    int Primitives,
    int UnsplitPrimitives);

/// <summary>
///     The Shared palette light programs an Arena world view draws (palette light Stage A, adoption 7.2;
///     docs/formats/arena-light-and-walk-20261010.md section 1): ACD.EXE's two light functions, its 16-row light table and
///     PAL.COL with the moment's palette entries, so the scene and the sky the Arena sky lane draws share one clock.
/// </summary>
/// <remarks>
///     <para>
///         <b>Programs</b> (<see cref="Program" />). Walls, doors, transparent walls, raised platforms' sides, MAP2 storeys,
///         edge plates and diagonals: Vertex evaluation, screen-linear, an <c>OctagonalStepRow</c> over the wall pass's
///         lights (T = C8E7, U = C8E9, B = BB02) with the face's inner side from the Int32 Vertex stream
///         <see cref="InnerSideStream" /> (side code 0 to 3, or -1 for edge plates and diagonals, and the plane in native
///         units). Pit walls: the same over the floor pass's lights. Floors, the interior ceiling and platform undersides:
///         Pixel evaluation, an <c>OctagonalRampRow</c> (I0 13, S 13, T = C8E7). Flats: Instance evaluation at the node's
///         origin (the voxel center in x and z; height is never read), an <c>OctagonalStepRow</c> with no inner side through
///         the flats' table; F bit 3 raw. Caps raw. BMT's water and lava surfaces: one Constant row, 3C87 &gt;&gt; 8
///         (<see cref="ArenaSceneLightMoment.WaterRow" />), else raw. By clear day every program is raw.
///     </para>
///     <para>
///         <b>Inner side per vertex</b> (review SA-8, recorded decision): Stage A admits only Vertex inputs before the clamp,
///         so the face's side code and plane ride a Vertex stream. The voxel assembly emits every quad with four vertices of
///         its own, never shared, so the stream adds no vertex (the vertex cost is zero; the stream is 8 bytes a vertex).
///     </para>
///     <para>
///         <b>Environment</b> (<see cref="Environment" />): the engine frame is the document's mapped back to A.EXE's own,
///         native (x, y, z) = (128 W - X, -Y, Z), a rotation with scale 1; the tables <see cref="LightTableId" /> (rows 0 to
///         12 the LGT, rows 13 to 15 C3C6, as 0000:B174 writes them) and <see cref="FlatTableId" /> (rows 0 to 12 the LGT,
///         rows 13 and 14 the silhouette as 0000:AAA2 builds it or as a rebuild fills it, row 15 C3C6: the flats' row never
///         reaches 15); PAL.COL with the moment's entries; two light sets, <see cref="WallSetId" /> and
///         <see cref="FloorSetId" />, each the player's light at the eye then the level's lights, every light whose
///         octagonal distance from the eye is not below 2,048 skipped (0000:E12E, strict); the scalars C8E7, C8E9 and BB02;
///         one state; the decoded index images.
///     </para>
///     <para>
///         <b>Exactness</b> relative to the listed lights; stated approximations (<see cref="Approximations" />).
///     </para>
///     <para>
///         <b>Exports</b> (LIT-EXPORT stage 1, <see cref="ArenaSceneExport" />): the same builder with the export's choices,
///         Perspective wall rows and, in D1 look (a), the player's light at distance 0 (<see cref="ExportDungeonLook" />,
///         <see cref="LanternRow" />); the world view's programs are unchanged (the defaults).
///     </para>
/// </remarks>
internal static class ArenaScenePaletteLight
{
    /// <summary>The mapping's rule id (the programs' provenance) and the environment's revision.</summary>
    public const string RuleId = "bmt.arena.palette-light/1";

    /// <summary>The document's native row kind stating what the programs draw.</summary>
    public const string RowKind = "bmt.arena.palette-light";

    /// <summary>The payload version of <see cref="RowKind" />.</summary>
    public const int PayloadVersion = 1;

    /// <summary>The diagnostic stating whether the lighting is drawn, and why not.</summary>
    public const string DiagnosticCode = "bmt.arena.palette-light";

    /// <summary>The Int32 x 2 Vertex stream of a wall's side code and plane.</summary>
    public const string InnerSideStream = "bmt.arena.inner-side";

    /// <summary>The semantic of <see cref="InnerSideStream" />.</summary>
    public const string InnerSideSemantic = "bmt.arena.wall-inner-side";

    /// <summary>The 16-row light table of walls, floors, ceilings and the water.</summary>
    public const string LightTableId = "lgt";

    /// <summary>The flats' 16-row table (DGROUP:CCC2).</summary>
    public const string FlatTableId = "flats";

    /// <summary>The palette id (PAL.COL with the moment's entries).</summary>
    public const string PaletteId = "palette";

    /// <summary>The wall pass's light set.</summary>
    public const string WallSetId = "walls";

    /// <summary>The floor pass's light set.</summary>
    public const string FloorSetId = "floors";

    /// <summary>The scalar C8E7.</summary>
    public const string ThresholdScalar = "c8e7";

    /// <summary>The scalar C8E9.</summary>
    public const string UnlitScalar = "c8e9";

    /// <summary>The scalar BB02.</summary>
    public const string PenaltyScalar = "bb02";

    /// <summary>The fog-weather light file (FOG.LGT).</summary>
    public const string FogLightFileName = "FOG.LGT";

    /// <summary>The level lights' range from the eye, octagonal and strict (0000:E12E).</summary>
    public const int EyeRange = 0x800;

    /// <summary>The player's light radius C3E2 (0000:48E1).</summary>
    public const int PlayerRadius = 0x140;

    /// <summary>The player's light radius in fog mode (2294:0B52).</summary>
    public const int FogPlayerRadius = 0x280;

    /// <summary>BB02 indoors.</summary>
    public const int InteriorPenalty = 8;

    /// <summary>BB02 outdoors.</summary>
    public const int ExteriorPenalty = 2;

    /// <summary>C8E7 in interiors, at night and in fog.</summary>
    public const int ShadedThreshold = 14;

    /// <summary>C8E9 in interiors, at night and in fog.</summary>
    public const int ShadedUnlit = 13;

    /// <summary>The floor function's initial row (CCEC) and its ramp scale.</summary>
    public const int FloorRamp = 13;

    /// <summary>The fog color C3C6 with NORMAL.LGT.</summary>
    public const byte NormalFogColor = 0x70;

    /// <summary>The fog color C3C6 with FOG.LGT.</summary>
    public const byte FogFogColor = 0x64;

    /// <summary>The rows of both tables.</summary>
    public const int TableRows = 16;

    /// <summary>
    ///     How an exported interior shows the player's light: owner decision D1 of the LIT-EXPORT design, unanswered; the
    ///     recommended look (a) until the owner answers. This member is the ONE place the choice is made
    ///     (<see cref="ArenaSceneDungeonLook" />).
    /// </summary>
    public const ArenaSceneDungeonLook ExportDungeonLook = ArenaSceneDungeonLook.NearPlayer;

    /// <summary>What the programs do not reproduce, each where the exact behavior is unknown or not drawn.</summary>
    public static IReadOnlyList<string> Approximations { get; } =
    [
        "walls are lit at their vertices and the row interpolated linearly in screen space; ACD.EXE walks a 16-bit " +
        "accumulator per screen column from the two end points (29,081 of 29,081 columns emulated) and dithers faces " +
        "within 500 of the eye in a 1.25-row checkerboard, neither drawn",
        "floors and ceilings are lit per pixel; ACD.EXE evaluates nine knots per screen row (exact on 92.4% of floor " +
        "pairs, within one row on 99.8%)",
        "the level lights are those within 2,048 of the current eye; the game rebuilds its list only when " +
        "(x >> 9) + (z >> 9) changes (the light-cache key is open)",
        "the player's light is 320 (640 in fog), never the Light effect's 512 + 256 m; projectiles carry no light",
        "only MAP1 0x80xx flats register their S: light (Inferred from 0000:081A, which takes no other MAP1 word); a " +
        "city lamp (a stored 0x801D or 0x801E, which 2294:02B4 swaps back to 0x801D at night) registers only its " +
        "0x380 light at night, dawn and dusk, its flat 29's own S: not traced",
        "pit walls take the wall function with their inner side over the floor pass's lights (which function the game " +
        "uses there is open); platform undersides take the floor function (Inferred); flats take the floor pass's " +
        "player light (320 in a fog interior, Inferred)",
        "an interior keeps PAL.COL's entries 1 to 8 and 0x71 (the interior DAC is not traced)",
        "an interior's flats' table is the level-load silhouette (rows 13 and 14: 16 zeros, then C3C6; 0000:AAA2), " +
        "Assumed: the level entered fresh, in clear weather by day; ACD.EXE rebuilds those rows to all C3C6 outdoors " +
        "once the clock leaves full day (2294:0B8A) and when the fog flag is set where fog does not apply " +
        "(2294:0B78..0B85), so an interior holds whichever table the player's history left (a fog interior's is the " +
        "FOG.LGT load's rebuild, 2294:0C56)",
        "the flats' table row 15 is C3C6 (the game leaves the fresh allocation there; no flat reaches row 15)",
        "the water and lava are BMT's world-space quads (the game copies its RCI frames as a screen-space " +
        "background), drawn at the game's row; a dry pit's fill keeps its flat 0x70",
        "not drawn: the interior horizon fog band, the thick-fog FOG.TXT screen pass, ghosts' destination blend; " +
        "the lamps' sprites keep the default day state"
    ];

    /// <summary>The rule every program carries.</summary>
    public static SceneMaterialRule Rule { get; } = new(RuleId, SceneValueProvenance.ReverseEngineered,
        "ACD.EXE light (docs/formats/arena-light-and-walk-20261010.md section 1, read and emulated): the wall function " +
        "at end points with the inner-side penalty, the floor function per point, one row per flat, caps raw, the " +
        "16-row LGT (rows 13 to 15 C3C6) and PAL.COL with the schedule's entries");

    /// <summary>The program group of a quad's light kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The group.</returns>
    public static ArenaSceneLightGroup GroupOf(ArenaQuadLightKind kind)
    {
        return kind switch
        {
            ArenaQuadLightKind.Wall or ArenaQuadLightKind.Plate => ArenaSceneLightGroup.Wall,
            ArenaQuadLightKind.PitWall => ArenaSceneLightGroup.PitWall,
            ArenaQuadLightKind.Floor => ArenaSceneLightGroup.Floor,
            ArenaQuadLightKind.Cap => ArenaSceneLightGroup.Cap,
            _ => ArenaSceneLightGroup.Surface
        };
    }

    /// <summary>A group's name in material, primitive and row names.</summary>
    /// <param name="group">The group.</param>
    /// <returns>For example <c>wall</c> or <c>pit-wall</c>.</returns>
    public static string GroupName(ArenaSceneLightGroup group)
    {
        return group switch
        {
            ArenaSceneLightGroup.Wall => "wall",
            ArenaSceneLightGroup.PitWall => "pit-wall",
            ArenaSceneLightGroup.Floor => "floor",
            ArenaSceneLightGroup.Cap => "cap",
            ArenaSceneLightGroup.Surface => "surface",
            ArenaSceneLightGroup.Flat => "flat",
            _ => "unshaded-flat"
        };
    }

    /// <summary>A stored light radius as the level list holds it: r - (r &gt;&gt; 2) - (r &gt;&gt; 3), five eighths (0000:E12E).</summary>
    /// <param name="radius">The radius before the shrink.</param>
    /// <returns>The listed radius.</returns>
    public static int Shrink(int radius)
    {
        return radius - (radius >> 2) - (radius >> 3);
    }

    /// <summary>The map from a level document's coordinates to A.EXE's own: (128 W - X, -Y, Z), a rotation, scale 1.</summary>
    /// <param name="width">The map's width in voxels.</param>
    /// <returns>The matrix (row vectors, System.Numerics).</returns>
    public static Matrix4x4 EngineFromDocument(int width)
    {
        return new Matrix4x4(-1f, 0f, 0f, 0f, 0f, -1f, 0f, 0f, 0f, 0f, 1f, 0f,
            ArenaSceneAssembler.ArenaUnitsPerVoxel * width, 0f, 0f, 1f);
    }

    /// <summary>The inner-side input of the wall programs: two Int32 components of <see cref="InnerSideStream" />.</summary>
    /// <returns>The input.</returns>
    public static ScenePaletteLightInput InnerSideInput()
    {
        return new ScenePaletteLightInput(InnerSideStream, ScenePaletteLightInputDomain.Vertex,
            SceneAttributeComponentType.Int32, 0, 2);
    }

    /// <summary>A primitive's inner-side stream: per vertex its quad's side code and plane.</summary>
    /// <param name="pairs">Side code and plane per vertex, in vertex order (two values a vertex).</param>
    /// <returns>The Vertex stream.</returns>
    /// <exception cref="ArgumentException">The values are not whole pairs.</exception>
    public static SceneAttributeStream InnerSideStreamOf(IReadOnlyList<int> pairs)
    {
        ArgumentNullException.ThrowIfNull(pairs);
        if (pairs.Count % 2 != 0)
        {
            throw new ArgumentException("The inner-side stream holds two values a vertex.", nameof(pairs));
        }

        var bytes = new byte[pairs.Count * sizeof(int)];
        for (var k = 0; k < pairs.Count; k++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(k * sizeof(int)), pairs[k]);
        }

        return new SceneAttributeStream(InnerSideStream, InnerSideSemantic, SceneAttributeDomain.Vertex,
            SceneAttributeComponentType.Int32, 2, pairs.Count / 2, bytes);
    }

    /// <summary>The program of one programmed material (see the type remarks).</summary>
    /// <param name="group">What the material draws.</param>
    /// <param name="moment">The level's light state.</param>
    /// <param name="environmentId">The document's environment id.</param>
    /// <param name="baseImageDigest">The lowercase SHA-256 of the material's base PNG.</param>
    /// <param name="transparentIndex">0 for a keyed face or a flat, else null.</param>
    /// <param name="wallInterpolation">
    ///     How the wall function's Vertex row reaches the pixel: ScreenLinear as ACD.EXE's span walker (the world view), or
    ///     Perspective for an export, which the static bake splits exactly along its integer-row iso-lines (LIT-EXPORT A4).
    /// </param>
    /// <param name="nearPlayer">
    ///     An export in D1 look (a) (<see cref="ArenaSceneDungeonLook.NearPlayer" />): a shaded group (walls, pit walls,
    ///     floors, shaded flats) takes no row beyond the one the player's light gives at distance 0
    ///     (<see cref="LanternRow" />). Both octagonal terms are a minimum over lights and never below 0, so at row 0 that
    ///     is one Constant row 0, exact by proof; any other row would be the clamp's maximum. Raw groups and the water are
    ///     unchanged.
    /// </param>
    /// <returns>The program.</returns>
    public static ScenePaletteLightProgram Program(ArenaSceneLightGroup group, ArenaSceneLightMoment moment,
        string environmentId, string baseImageDigest, int? transparentIndex,
        ScenePaletteLightInterpolation wallInterpolation = ScenePaletteLightInterpolation.ScreenLinear,
        bool nearPlayer = false)
    {
        ArgumentNullException.ThrowIfNull(moment);
        var output = new ScenePaletteLightOutput(ScenePaletteLightOutputKind.PaletteEntries, PaletteId, Rule);
        var raw = !moment.Shaded || group is ArenaSceneLightGroup.Cap or ArenaSceneLightGroup.UnshadedFlat ||
                  (group == ArenaSceneLightGroup.Surface && moment.WaterRow is null);
        if (raw)
        {
            return new ScenePaletteLightProgram(Rule, environmentId, baseImageDigest, RawRow(), output,
                transparentIndex: transparentIndex);
        }

        long? ceiling = null;
        if (nearPlayer && group is ArenaSceneLightGroup.Wall or ArenaSceneLightGroup.PitWall or
                ArenaSceneLightGroup.Floor or ArenaSceneLightGroup.Flat)
        {
            ceiling = LanternRow(group, moment);
            if (ceiling == 0)
            {
                return new ScenePaletteLightProgram(Rule, environmentId, baseImageDigest,
                    new ScenePaletteLightRow(ScenePaletteLightEvaluation.Constant,
                        [new ScenePaletteLightBaseTerm(ScenePaletteLightValue.Zero)]), output,
                    group == ArenaSceneLightGroup.Flat ? FlatTableId : LightTableId,
                    transparentIndex: transparentIndex);
            }
        }

        ScenePaletteLightBaseTerm[] zero = [new(ScenePaletteLightValue.Zero)];
        var threshold = ScenePaletteLightValue.FromScalar(ThresholdScalar);
        var unlit = ScenePaletteLightValue.FromScalar(UnlitScalar);
        var penalty = ScenePaletteLightValue.FromScalar(PenaltyScalar);
        ScenePaletteLightRow row;
        var table = LightTableId;
        switch (group)
        {
            case ArenaSceneLightGroup.Surface:
                row = new ScenePaletteLightRow(ScenePaletteLightEvaluation.Constant,
                    [new ScenePaletteLightBaseTerm(ScenePaletteLightValue.FromLiteral(moment.WaterRow!.Value))]);
                break;
            case ArenaSceneLightGroup.Floor:
                row = new ScenePaletteLightRow(ScenePaletteLightEvaluation.Pixel, zero,
                [
                    ScenePaletteLightTerm.OctagonalRampRow(FloorSetId, ScenePaletteLightValue.FromLiteral(FloorRamp),
                        threshold, ScenePaletteLightValue.FromLiteral(FloorRamp), rule: Rule)
                ], maximum: ceiling);
                break;
            case ArenaSceneLightGroup.Flat:
                table = FlatTableId;
                row = new ScenePaletteLightRow(ScenePaletteLightEvaluation.Instance, zero,
                [
                    ScenePaletteLightTerm.OctagonalStepRow(FloorSetId, threshold, unlit, penalty, rule: Rule)
                ], maximum: ceiling);
                break;
            default:
                row = new ScenePaletteLightRow(ScenePaletteLightEvaluation.Vertex, zero,
                [
                    ScenePaletteLightTerm.OctagonalStepRow(group == ArenaSceneLightGroup.PitWall ? FloorSetId : WallSetId,
                        threshold, unlit, penalty, InnerSideInput(), rule: Rule)
                ], interpolation: wallInterpolation, maximum: ceiling);
                break;
        }

        return new ScenePaletteLightProgram(Rule, environmentId, baseImageDigest, row, output, table,
            transparentIndex: transparentIndex);
    }

    /// <summary>
    ///     The row the player's light gives a shaded group at octagonal distance 0 (D1 look (a), LIT-EXPORT O6), by the two
    ///     functions' own arithmetic (docs/formats/arena-light-and-walk-20261010.md section 1): the wall function over the
    ///     wall pass's radius for walls, over the floor pass's for pit walls and flats, v = 0 while d &lt; h = r / 2, else
    ///     1 + (d - h) / max(1, h / 13), U once v reaches T; the floor function 0 while d &lt; h, a light with h = 0 skipped
    ///     (the initial 13, capped at T). The light on the face's own side adds no penalty: a player standing at a face
    ///     stands on its visible side. Row 0 for the 320 and 640 radii. This is the accumulator's row only: ACD.EXE's near
    ///     walk draws a wall within 500 of the eye as a checkerboard of acc &gt;&gt; 8 and (acc + 0x140) &gt;&gt; 8, rows 0
    ///     and 1 at distance 0, which look (a) does not draw.
    /// </summary>
    /// <param name="group">A shaded group (Wall, PitWall, Floor or Flat).</param>
    /// <param name="moment">The light state.</param>
    /// <returns>The row.</returns>
    public static long LanternRow(ArenaSceneLightGroup group, ArenaSceneLightMoment moment)
    {
        ArgumentNullException.ThrowIfNull(moment);
        var radius = group == ArenaSceneLightGroup.Wall ? moment.WallPlayerRadius : moment.FloorPlayerRadius;
        var half = radius / 2;
        if (group == ArenaSceneLightGroup.Floor)
        {
            return half > 0 ? 0 : Math.Min(FloorRamp, moment.Threshold);
        }

        var step = half > 0 ? 0 : 1;
        return step < moment.Threshold ? step : moment.Unlit;
    }

    /// <summary>
    ///     The group a program of this builder was made for, read back from its row (<see cref="Program" /> is the only
    ///     producer): a raw row stands for every raw group (Cap; the raw program does not depend on the group), a Constant
    ///     row is the water's (Surface), Pixel the floor function's (Floor), Instance a flat's (Flat), and a Vertex row the
    ///     wall function over the floor pass's set (PitWall) or the wall pass's (Wall).
    /// </summary>
    /// <param name="program">A program <see cref="Program" /> built.</param>
    /// <returns>The group.</returns>
    public static ArenaSceneLightGroup GroupOfProgram(ScenePaletteLightProgram program)
    {
        ArgumentNullException.ThrowIfNull(program);
        var row = program.Row;
        if (row.RawFrom is not null)
        {
            return ArenaSceneLightGroup.Cap;
        }

        return row.Evaluation switch
        {
            ScenePaletteLightEvaluation.Constant => ArenaSceneLightGroup.Surface,
            ScenePaletteLightEvaluation.Pixel => ArenaSceneLightGroup.Floor,
            ScenePaletteLightEvaluation.Instance => ArenaSceneLightGroup.Flat,
            _ => row.Terms.Count > 0 && string.Equals(row.Terms[0].LightSet, FloorSetId, StringComparison.Ordinal)
                ? ArenaSceneLightGroup.PitWall
                : ArenaSceneLightGroup.Wall
        };
    }

    /// <summary>
    ///     The 16-row light table (0000:B174): rows 0 to 12 the loaded LGT as stored, rows 13 to 15 all
    ///     <paramref name="fogColor" />.
    /// </summary>
    /// <param name="table">NORMAL.LGT, or FOG.LGT in fog.</param>
    /// <param name="fogColor">C3C6.</param>
    /// <returns>4,096 bytes.</returns>
    public static byte[] LightTable(ArenaLightTable table, byte fogColor)
    {
        ArgumentNullException.ThrowIfNull(table);
        const int row = ArenaLightTable.EntriesPerLevel;
        var bytes = new byte[TableRows * row];
        for (var level = 0; level < ArenaLightTable.LevelCount; level++)
        {
            table.Level(level).CopyTo(bytes.AsSpan(level * row, row));
        }

        bytes.AsSpan(ArenaLightTable.LevelCount * row).Fill(fogColor);
        return bytes;
    }

    /// <summary>
    ///     The flats' table DGROUP:CCC2: rows 0 to 12 the LGT; rows 13 and 14 the silhouette, 16 zeros and 240 x
    ///     <paramref name="fogColor" /> as 0000:AAA2 builds it at level load, or all <paramref name="fogColor" /> after a
    ///     rebuild (2294:0BCB, 0C8D); row 15 <paramref name="fogColor" /> (stated: no flat's row reaches it).
    /// </summary>
    /// <param name="table">The loaded LGT.</param>
    /// <param name="fogColor">C3C6.</param>
    /// <param name="rebuilt">The table was rebuilt (fog, or outdoors once the clock leaves full day).</param>
    /// <returns>4,096 bytes.</returns>
    public static byte[] FlatTable(ArenaLightTable table, byte fogColor, bool rebuilt)
    {
        var bytes = LightTable(table, fogColor);
        if (!rebuilt)
        {
            const int row = ArenaLightTable.EntriesPerLevel;
            for (var level = ArenaLightTable.LevelCount; level < ArenaLightTable.LevelCount + 2; level++)
            {
                bytes.AsSpan(level * row, ArenaLightTable.ReservedIndexCount).Clear();
            }
        }

        return bytes;
    }

    /// <summary>The two light sets of a moment over the level's lights (see the type remarks).</summary>
    /// <param name="moment">The light state.</param>
    /// <param name="sources">The level's lights.</param>
    /// <returns>The wall and floor sets.</returns>
    /// <exception cref="ArgumentException">More lights than a set holds.</exception>
    public static (ScenePaletteLightSet Walls, ScenePaletteLightSet Floors) LightSets(ArenaSceneLightMoment moment,
        IReadOnlyList<ArenaSceneLightSource> sources)
    {
        ArgumentNullException.ThrowIfNull(moment);
        ArgumentNullException.ThrowIfNull(sources);
        var level = LevelLights(moment, sources);
        var walls = new List<ScenePaletteLight>(level.Count + 1)
        {
            new(Vector3.Zero, moment.WallPlayerRadius, attachment: ScenePaletteLightAttachment.Eye)
        };
        walls.AddRange(level);
        var floors = new List<ScenePaletteLight>(level.Count + 1)
        {
            new(Vector3.Zero, moment.FloorPlayerRadius, attachment: ScenePaletteLightAttachment.Eye)
        };
        floors.AddRange(level);
        return (new ScenePaletteLightSet(WallSetId, walls, EyeRange), new ScenePaletteLightSet(FloorSetId, floors,
            EyeRange));
    }

    /// <summary>
    ///     The environment id of one document's inputs: a SHA-256 over the moment, the map width, the light table's file,
    ///     PAL.COL's entries, the lights and every base image, so one id names one content.
    /// </summary>
    /// <param name="moment">The light state.</param>
    /// <param name="width">The map's width in voxels.</param>
    /// <param name="lightFileSha256">The LGT file's SHA-256.</param>
    /// <param name="palette">PAL.COL.</param>
    /// <param name="sources">The level's lights.</param>
    /// <param name="images">Every base image's PNG SHA-256.</param>
    /// <returns>For example <c>bmt.arena.light/0123456789abcdef</c>.</returns>
    public static string EnvironmentId(ArenaSceneLightMoment moment, int width, string lightFileSha256,
        ScenePalette palette, IReadOnlyList<ArenaSceneLightSource> sources, IEnumerable<string> images)
    {
        ArgumentNullException.ThrowIfNull(moment);
        ArgumentNullException.ThrowIfNull(lightFileSha256);
        ArgumentNullException.ThrowIfNull(palette);
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(images);
        var culture = CultureInfo.InvariantCulture;
        var text = new StringBuilder(RuleId).Append('\n')
            .Append(culture, $"{moment.StateId} {moment.Shaded} {moment.Fog} {moment.Threshold} {moment.Unlit} ")
            .Append(culture, $"{moment.InnerPenalty} {moment.WallPlayerRadius} {moment.FloorPlayerRadius} ")
            .Append(culture, $"{moment.LevelLights} {moment.LampsLit} {moment.WaterRow} {moment.FlatTableRebuilt}\n")
            .Append(culture, $"{width}\n{lightFileSha256}\n");
        foreach (var (index, entry) in moment.PaletteOverrides.OrderBy(static pair => pair.Key))
        {
            text.Append(culture, $"override {index} {entry.R} {entry.G} {entry.B}\n");
        }

        foreach (var entry in palette.Entries)
        {
            text.Append(culture, $"{entry.R},{entry.G},{entry.B};");
        }

        text.Append('\n');
        foreach (var source in sources)
        {
            text.Append(culture, $"light {source.Column} {source.Row} {source.Radius} {source.Lamp}\n");
        }

        foreach (var image in images.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            text.Append(image).Append('\n');
        }

        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
        return "bmt.arena.light/" + digest[..16];
    }

    /// <summary>The environment of one level document (see the type remarks).</summary>
    /// <param name="id">Its id (<see cref="EnvironmentId" />).</param>
    /// <param name="width">The map's width in voxels.</param>
    /// <param name="moment">The light state.</param>
    /// <param name="table">The loaded LGT (FOG.LGT in fog).</param>
    /// <param name="tableFile">Its companion.</param>
    /// <param name="palette">PAL.COL as the scene's textures expand it.</param>
    /// <param name="sources">The level's lights.</param>
    /// <param name="images">The decoded base images.</param>
    /// <returns>The environment.</returns>
    /// <exception cref="ArgumentException">A Shared bound is exceeded.</exception>
    public static ScenePaletteLightEnvironment Environment(string id, int width, ArenaSceneLightMoment moment,
        ArenaLightTable table, XnGineCompanionFile tableFile, ScenePalette palette,
        IReadOnlyList<ArenaSceneLightSource> sources, IEnumerable<ScenePaletteIndexImage> images)
    {
        ArgumentNullException.ThrowIfNull(moment);
        ArgumentNullException.ThrowIfNull(tableFile);
        var fogColor = moment.Fog ? FogFogColor : NormalFogColor;
        var (walls, floors) = LightSets(moment, sources);
        var scalars = new Dictionary<string, long>(StringComparer.Ordinal)
        {
            [ThresholdScalar] = moment.Threshold,
            [UnlitScalar] = moment.Unlit,
            [PenaltyScalar] = moment.InnerPenalty
        };
        return new ScenePaletteLightEnvironment(id, EngineFromDocument(width),
            [new ScenePaletteLightState(moment.StateId)],
            [
                Table(LightTableId, LightTable(table, fogColor), tableFile),
                Table(FlatTableId, FlatTable(table, fogColor, moment.FlatTableRebuilt), tableFile)
            ],
            [new ScenePaletteLightPalette(PaletteId, palette, moment.PaletteOverrides)], [walls, floors], scalars,
            images: images, revision: RuleId);
    }

    /// <summary>The document's <see cref="RowKind" /> payload.</summary>
    /// <param name="environment">The environment.</param>
    /// <param name="moment">The light state.</param>
    /// <param name="tableFile">The LGT companion.</param>
    /// <param name="sources">The level's lights.</param>
    /// <param name="materials">The programmed materials per group.</param>
    /// <param name="cost">What the lit pass adds (<see cref="ArenaSceneLightCost" />).</param>
    /// <returns>The payload.</returns>
    public static JsonObject Row(ScenePaletteLightEnvironment environment, ArenaSceneLightMoment moment,
        XnGineCompanionFile tableFile, IReadOnlyList<ArenaSceneLightSource> sources,
        IReadOnlyDictionary<ArenaSceneLightGroup, int> materials, ArenaSceneLightCost cost)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(moment);
        ArgumentNullException.ThrowIfNull(tableFile);
        ArgumentNullException.ThrowIfNull(materials);
        var level = LevelLights(moment, sources);
        var counts = new JsonObject();
        foreach (var group in Enum.GetValues<ArenaSceneLightGroup>())
        {
            counts[GroupName(group)] = materials.GetValueOrDefault(group);
        }

        var declared = new JsonArray();
        foreach (var source in sources)
        {
            declared.Add((JsonNode)new JsonObject
            {
                ["column"] = source.Column,
                ["row"] = source.Row,
                ["radius"] = source.Radius,
                ["listedRadius"] = Shrink(source.Radius),
                ["lamp"] = source.Lamp
            });
        }

        return new JsonObject
        {
            ["rule"] = RuleId,
            ["drawn"] = true,
            ["programRevision"] = ScenePaletteLightProgram.Revision,
            ["environment"] = environment.Id,
            ["environmentDigest"] = environment.Digest,
            ["state"] = moment.StateId,
            ["moment"] = moment.Description,
            ["shaded"] = moment.Shaded,
            ["lightTable"] = new JsonObject { ["name"] = tableFile.FileName, ["sha256"] = tableFile.Sha256 },
            ["fogColor"] = moment.Fog ? FogFogColor : NormalFogColor,
            ["c8e7"] = moment.Threshold,
            ["c8e9"] = moment.Unlit,
            ["bb02"] = moment.InnerPenalty,
            ["wallPlayerRadius"] = moment.WallPlayerRadius,
            ["floorPlayerRadius"] = moment.FloorPlayerRadius,
            ["levelLights"] = level.Count,
            ["declaredLights"] = sources.Count,
            ["lights"] = declared,
            ["eyeRange"] = EyeRange,
            ["waterRow"] = moment.WaterRow,
            ["flatTableRebuilt"] = moment.FlatTableRebuilt,
            ["innerSideStream"] = InnerSideStream,
            ["addedVertices"] = 0,
            ["cost"] = new JsonObject
            {
                ["legacyImages"] = cost.LegacyImages,
                ["legacyImageBytes"] = cost.LegacyBytes,
                ["innerSideStreamBytes"] = cost.InnerSideStreamBytes,
                ["primitives"] = cost.Primitives,
                ["unsplitPrimitives"] = cost.UnsplitPrimitives,
                ["charged"] = "the legacy copies and index images to the texture and flat pixel budgets; the stream " +
                              "within the face bound's Assumed 1,024 bytes a quad"
            },
            ["materials"] = counts,
            ["approximations"] = new JsonArray(Approximations.Select(static note => (JsonNode?)note).ToArray())
        };
    }

    /// <summary>
    ///     The <see cref="RowKind" /> payload of a read that carried a request and draws no program: why (the Inspection's
    ///     lighting line reads it from the document returned, review A2-B2).
    /// </summary>
    /// <param name="reason">Why the lighting is not drawn.</param>
    /// <returns>The payload.</returns>
    public static JsonObject NotDrawnRow(string reason)
    {
        ArgumentNullException.ThrowIfNull(reason);
        return new JsonObject
        {
            ["rule"] = RuleId,
            ["drawn"] = false,
            ["reason"] = reason
        };
    }

    /// <summary>
    ///     The bytes a legacy-PNG copy is charged (review A2-B5): its PNG, the index image its environment decodes from it
    ///     (one byte a texel) and 4,096 for the containers.
    /// </summary>
    /// <param name="payload">The source image's standard payload, which the copy duplicates.</param>
    /// <returns>The charge.</returns>
    public static long LegacyCharge(SceneStandardImagePayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        return payload.Payload.ByteLength + (long)(payload.Descriptor.Width ?? 0) * (payload.Descriptor.Height ?? 0) +
               4096;
    }

    /// <summary>The diagnostic of a drawn document.</summary>
    /// <param name="moment">The light state.</param>
    /// <param name="environment">The environment.</param>
    /// <param name="materials">The programmed materials.</param>
    /// <returns>The message.</returns>
    public static string DrawnNote(ArenaSceneLightMoment moment, ScenePaletteLightEnvironment environment, int materials)
    {
        ArgumentNullException.ThrowIfNull(moment);
        ArgumentNullException.ThrowIfNull(environment);
        return string.Create(CultureInfo.InvariantCulture,
            $"the lighting is drawn by {materials} Shared palette light program(s) (environment {environment.Id}, " +
            $"ACD.EXE's rules, docs/formats/arena-light-and-walk-20261010.md section 1) in {moment.Description}; walls, " +
            $"doors, platform sides, MAP2 storeys, edge plates and diagonals by the wall function at their vertices (an " +
            $"inner side from the face's code; edges and diagonals never), floors, ceilings and platform undersides by " +
            $"the floor function per pixel, flats by the wall function at their anchor through DGROUP:CCC2, caps raw, " +
            $"the water and lava at the moment's row; approximations: {string.Join("; ", Approximations)}");
    }

    /// <summary>The diagnostic of a document whose lighting is not drawn.</summary>
    /// <param name="reason">Why.</param>
    /// <returns>The message.</returns>
    public static string NotDrawnNote(string reason)
    {
        ArgumentNullException.ThrowIfNull(reason);
        return "the lighting is not drawn, the faces keep the viewer's light: " + reason;
    }

    /// <summary>Why a read cannot carry programs before any level is built, or null.</summary>
    /// <param name="inputs">The read's inputs.</param>
    /// <param name="purpose">The read's purpose.</param>
    /// <returns>The reason, or null.</returns>
    public static string? Refusal(ArenaSceneInputs inputs, ModelReadPurpose purpose)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (purpose == ModelReadPurpose.Inspection)
        {
            return "an inspection read decodes no pixel, so no texture has an index image";
        }

        return inputs.Levels.Count == 1
            ? null
            : string.Create(CultureInfo.InvariantCulture,
                $"a palette light document lights one level (the world view reads one), and this read holds {inputs.Levels.Count}");
    }

    /// <summary>The level's listed lights in a moment: S: flats, and lit lamps, each shrunk to five eighths.</summary>
    private static List<ScenePaletteLight> LevelLights(ArenaSceneLightMoment moment,
        IReadOnlyList<ArenaSceneLightSource> sources)
    {
        var lights = new List<ScenePaletteLight>();
        if (!moment.LevelLights)
        {
            return lights;
        }

        const int units = (int)ArenaSceneAssembler.ArenaUnitsPerVoxel;
        foreach (var source in sources)
        {
            if (source.Lamp && !moment.LampsLit)
            {
                continue;
            }

            lights.Add(new ScenePaletteLight(
                new Vector3(source.Column * units + units / 2, 0f, source.Row * units + units / 2),
                Shrink(source.Radius)));
        }

        return lights;
    }

    /// <summary>The raw row: every texel as stored.</summary>
    private static ScenePaletteLightRow RawRow()
    {
        return new ScenePaletteLightRow(ScenePaletteLightEvaluation.Constant,
            [new ScenePaletteLightBaseTerm(ScenePaletteLightValue.Zero)], rawFrom: 0);
    }

    /// <summary>A 16 x 256 table as an IndexRemap table, its bytes as built from the LGT.</summary>
    private static ScenePaletteLightTable Table(string id, byte[] bytes, XnGineCompanionFile file)
    {
        var content = new ScenePaletteTable(file.FileName + " " + id, string.Create(CultureInfo.InvariantCulture,
            $"bmt.arena.{id}-table/{TableRows}x{ArenaLightTable.EntriesPerLevel}"), "LGT", bytes);
        return new ScenePaletteLightTable(id, ScenePaletteLightTableLayout.IndexRemap, content);
    }
}
