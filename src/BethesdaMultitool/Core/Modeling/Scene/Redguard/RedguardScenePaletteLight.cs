using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     The Shared palette light program a Redguard world view's terrain draws (palette light Stage A, adoption 7.1;
///     docs/formats/redguard-rg-exe-scape-shading-20261010.md sections 1, 2 and 8): RG.EXE's scape row per polygon through
///     the world's SHADE table, then the world's HAZE table by view depth, over the world palette.
/// </summary>
/// <remarks>
///     <para>
///         <b>Program</b> (one per TEXTURE record; <see cref="Program" />): Constant evaluation; the base is the triangle's
///         row, an Int32 Face stream (<see cref="RowStream" />) holding <see cref="RedguardScapeShade.VariantRow" />, the
///         closed form of <see cref="RedguardScapeShading.Shade" /> (rows 63 and more, the wrapped polygons included, as
///         63); <c>RawFrom</c> 63, so such a triangle draws its raw texels, as RG.EXE's unshaded rasterizer 0x36C060 does;
///         row table <see cref="ShadeTableId" /> (SHADE.nnn, IndexRemap, 64 rows); post <see cref="HazeTableId" />
///         (HAZE.nnn, IndexRemapByPointer per pixel: the pointer starts at <see cref="HazeBaseOffset" />, row 63, and moves
///         <see cref="HazeBytesPerUnit" /> bytes per world unit of view depth beyond <see cref="HazeStart" />, so row 0 at
///         3,800; read 0xAD753, 0xAF840, 0x35A13C, verified [V:R2]); output the world palette's entries
///         (<see cref="PaletteId" />, the COL bytes as stored, BMT's convention for every Redguard texture).
///     </para>
///     <para>
///         <b>Exactness.</b> The rows are the closed form, which RG.EXE matches on 27,778 of 29,058 emulated polygons and
///         within one row on 28,926 (its view-space fixed point moves sloped polygons by one row); the pointer is exact
///         (flats 600 of 600 emulated). Stated approximations: the depth is each pixel's perspective-correct view depth,
///         where RG.EXE interpolates z linearly in screen space within a span from a first hazed pixel forced to 3,032 (the
///         doc measures the per-pixel reading at 1,205 of 1,425 realistic spans exact and 1,415 within one row); the HAZE
///         table is read row-aligned (<see cref="HazeAlignment" />, [Assumed]: which address the post-pass 0x35CF40 loads
///         is open, O-R1, RE task RG-H1); an address past the table is clamped (the doc does not state z beyond 3,800).
///         Not hazed, a deviation from read behavior: RG.EXE's post-pass hazes every span of process_scene (Read), but BMT
///         hazes only the terrain yet. Flats (RG.EXE hazes each once at its center depth) need the uncorrected camera of a
///         billboard (slice 2); statics and objects are not hazed yet (approximation; their light, a separate question,
///         is untraced, owner call O8).
///     </para>
///     <para>
///         <b>Frame.</b> The terrain's document positions are RG.EXE's world units times 256 under Q = diag(1, -1, -1), so
///         <see cref="EngineFromDocument" /> is Q / 256 (a similarity, scale 1/256): the post's view depth is the drawn
///         depth in world units, as RG.EXE measures it.
///     </para>
/// </remarks>
internal static class RedguardScenePaletteLight
{
    /// <summary>The per-triangle row stream's name.</summary>
    public const string RowStream = "bmt.redguard.scape-row";

    /// <summary>The per-triangle row stream's semantic.</summary>
    public const string RowSemantic = "bmt.redguard.scape-shade-row";

    /// <summary>The mapping's rule id (the program's provenance) and the environment's revision.</summary>
    public const string RuleId = "bmt.redguard.palette-light/1";

    /// <summary>The environment's SHADE table id.</summary>
    public const string ShadeTableId = "shade";

    /// <summary>The environment's HAZE table id.</summary>
    public const string HazeTableId = "haze";

    /// <summary>The environment's palette id.</summary>
    public const string PaletteId = "palette";

    /// <summary>The environment's one state.</summary>
    public const string StateId = "default";

    /// <summary>The first row RG.EXE draws raw (<see cref="RedguardScapeShading.UnshadedRow" />).</summary>
    public const int RawFromRow = RedguardScapeShading.UnshadedRow;

    /// <summary>The HAZE pointer at the start depth: row 63 of the table (0x3F00).</summary>
    public const int HazeBaseOffset = 0x3F00;

    /// <summary>The bytes the HAZE pointer moves per world unit of view depth (0x35A13C).</summary>
    public const int HazeBytesPerUnit = 21;

    /// <summary>The view depth the haze starts beyond: back_plane - haze_depth (0xAD753, 0xAF840).</summary>
    public const int HazeStart = 3_032;

    /// <summary>The view depth the pointer reaches row 0 at: <see cref="HazeStart" /> + 0x3F00 / 21.</summary>
    public const int HazeEnd = HazeStart + HazeBaseOffset / HazeBytesPerUnit;

    /// <summary>How the HAZE table is read at the pointer: row-aligned [Assumed] until RE task RG-H1 (see the remarks).</summary>
    public const ScenePaletteLightPointerAlignment HazeAlignment = ScenePaletteLightPointerAlignment.RowAligned;

    /// <summary>What the drawn terrain approximates, as the scene note and the Inspection state it.</summary>
    public const string HazeDrawnNote =
        "the haze is drawn: each pixel remapped through the world's HAZE.nnn by its view depth beyond 3,032 world units, " +
        "the row pointer starting at row 63 and moving 21 bytes per world unit (row 0 at 3,800; 0xAD753, 0xAF840, " +
        "0x35A13C); approximate: the depth is the pixel's own, where RG.EXE interpolates it linearly along each span " +
        "from a first hazed pixel forced to 3,032 (0x35CF40), and the table is read row-aligned (Assumed, RE task RG-H1); " +
        "RG.EXE hazes every span (Read), but BMT does not haze flats, statics and objects yet (approximation)";

    /// <summary>The map from the terrain document's coordinates to RG.EXE's world units: Q = diag(1, -1, -1) over 256.</summary>
    public static Matrix4x4 EngineFromDocument { get; } = Matrix4x4.CreateScale(1 / 256f, -1 / 256f, -1 / 256f);

    /// <summary>The rule every program carries.</summary>
    public static SceneMaterialRule Rule { get; } = new(RuleId, SceneValueProvenance.ReverseEngineered,
        "RG.EXE scape shading (B6) and haze (docs/formats/redguard-rg-exe-scape-shading-20261010.md sections 1 and 2): " +
        "one SHADE row per polygon, raw texels from row 63, then HAZE by view depth from 3,032 world units");

    /// <summary>
    ///     The environment id of one terrain's inputs: the SHA-256 of its SHADE, HAZE and palette files and of every base
    ///     image, so one id names one content (<c>ClassicPaletteLightRegistry</c> refuses an id with other content).
    /// </summary>
    /// <param name="shade">The SHADE file's SHA-256.</param>
    /// <param name="haze">The HAZE file's SHA-256.</param>
    /// <param name="palette">The palette file's SHA-256.</param>
    /// <param name="images">Every base image's PNG SHA-256.</param>
    /// <returns>For example <c>bmt.redguard.scape/0123456789abcdef</c>.</returns>
    public static string EnvironmentId(string shade, string haze, string palette, IEnumerable<string> images)
    {
        ArgumentNullException.ThrowIfNull(shade);
        ArgumentNullException.ThrowIfNull(haze);
        ArgumentNullException.ThrowIfNull(palette);
        ArgumentNullException.ThrowIfNull(images);
        var text = new StringBuilder(RuleId).Append('\n').Append(shade).Append('\n').Append(haze).Append('\n')
            .Append(palette);
        foreach (var image in images.Order(StringComparer.Ordinal))
        {
            text.Append('\n').Append(image);
        }

        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
        return "bmt.redguard.scape/" + digest[..16];
    }

    /// <summary>The program of one TEXTURE record's material (see the type remarks).</summary>
    /// <param name="environmentId">The terrain's environment id.</param>
    /// <param name="baseImageDigest">The lowercase SHA-256 of the record's base PNG.</param>
    /// <returns>The program.</returns>
    public static ScenePaletteLightProgram Program(string environmentId, string baseImageDigest)
    {
        var row = new ScenePaletteLightRow(ScenePaletteLightEvaluation.Constant,
            [new ScenePaletteLightBaseTerm(ScenePaletteLightValue.FromInput(RowInput()))], rawFrom: RawFromRow);
        var haze = new ScenePaletteLightPost(HazeTableId, ScenePaletteLightLevel.DepthPointer(
            ScenePaletteLightValue.FromLiteral(HazeBaseOffset), ScenePaletteLightValue.FromLiteral(HazeBytesPerUnit),
            ScenePaletteLightValue.FromLiteral(HazeStart), HazeAlignment));
        return new ScenePaletteLightProgram(Rule, environmentId, baseImageDigest, row,
            new ScenePaletteLightOutput(ScenePaletteLightOutputKind.PaletteEntries, PaletteId, Rule), ShadeTableId,
            haze);
    }

    /// <summary>The program's one input: the triangle's row.</summary>
    /// <returns>The input.</returns>
    public static ScenePaletteLightInput RowInput()
    {
        return new ScenePaletteLightInput(RowStream, ScenePaletteLightInputDomain.Face,
            SceneAttributeComponentType.Int32);
    }

    /// <summary>A primitive's row stream: one Int32 per triangle, in triangle order.</summary>
    /// <param name="rows">Each triangle's row, 0 to 63.</param>
    /// <returns>The Face stream.</returns>
    public static SceneAttributeStream RowStreamOf(IReadOnlyList<int> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var bytes = new byte[rows.Count * sizeof(int)];
        for (var k = 0; k < rows.Count; k++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(k * sizeof(int)), rows[k]);
        }

        return new SceneAttributeStream(RowStream, RowSemantic, SceneAttributeDomain.Face,
            SceneAttributeComponentType.Int32, 1, rows.Count, bytes);
    }

    /// <summary>The environment of one terrain (see the type remarks).</summary>
    /// <param name="id">Its id (<see cref="EnvironmentId" />).</param>
    /// <param name="shade">The world's SHADE table.</param>
    /// <param name="shadeFile">Its companion.</param>
    /// <param name="haze">The world's HAZE table.</param>
    /// <param name="hazeFile">Its companion.</param>
    /// <param name="paletteFile">The world palette's COL companion.</param>
    /// <param name="images">The decoded base images.</param>
    /// <returns>The environment.</returns>
    /// <exception cref="InvalidDataException">The palette is not a COL palette.</exception>
    public static ScenePaletteLightEnvironment Environment(string id, RedguardShadeTable shade,
        XnGineCompanionFile shadeFile, RedguardShadeTable haze, XnGineCompanionFile hazeFile,
        XnGineCompanionFile paletteFile, IEnumerable<ScenePaletteIndexImage> images)
    {
        ArgumentNullException.ThrowIfNull(shade);
        ArgumentNullException.ThrowIfNull(haze);
        ArgumentNullException.ThrowIfNull(paletteFile);
        var palettes = new XnGineModelPalettes();
        if (palettes.AddCol(paletteFile, out var reason) is not { } ordinal)
        {
            throw new InvalidDataException(reason ?? paletteFile.FileName + " is not a COL palette");
        }

        return new ScenePaletteLightEnvironment(id, EngineFromDocument, [new ScenePaletteLightState(StateId)],
            [Table(ShadeTableId, shade, shadeFile), Table(HazeTableId, haze, hazeFile)],
            [new ScenePaletteLightPalette(PaletteId, palettes.Palettes[ordinal])], images: images, revision: RuleId);
    }

    /// <summary>The <c>paletteLight</c> object of the terrain's native row.</summary>
    /// <param name="environment">The terrain's environment.</param>
    /// <param name="hazeFile">The HAZE companion.</param>
    /// <returns>The facts, as JSON members.</returns>
    public static JsonObject Row(ScenePaletteLightEnvironment environment,
        XnGineCompanionFile hazeFile)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(hazeFile);
        return new JsonObject
        {
            ["rule"] = RuleId,
            ["programRevision"] = ScenePaletteLightProgram.Revision,
            ["environment"] = environment.Id,
            ["environmentDigest"] = environment.Digest,
            ["rowStream"] = RowStream,
            ["rawFrom"] = RawFromRow,
            ["haze"] = new JsonObject
            {
                ["name"] = hazeFile.FileName,
                ["sha256"] = hazeFile.Sha256,
                ["start"] = HazeStart,
                ["end"] = HazeEnd,
                ["baseOffset"] = HazeBaseOffset,
                ["bytesPerUnit"] = HazeBytesPerUnit,
                ["alignment"] = HazeAlignment.ToString(),
                ["alignmentProvenance"] = "Assumed (open O-R1, RE task RG-H1)",
                ["depth"] = "per pixel, perspective-correct (RG.EXE: screen-linear within a span)"
            }
        };
    }

    /// <summary>A 64 x 256 SHADE or HAZE table as an IndexRemap table, its bytes exactly as stored.</summary>
    /// <param name="id">The table id, which also names the table's kind (shade or haze).</param>
    /// <param name="table">The parsed table.</param>
    /// <param name="file">Its companion.</param>
    /// <returns>The table.</returns>
    private static ScenePaletteLightTable Table(string id, RedguardShadeTable table, XnGineCompanionFile file)
    {
        var content = new ScenePaletteTable(file.FileName, string.Create(CultureInfo.InvariantCulture,
                $"bmt.redguard.{id}-table/{RedguardShadeTable.RowCount}x{RedguardShadeTable.RowLength}"),
            "3dart", table.Bytes, new SceneSourceLocation(file.Identity, id, 0, file.Bytes.Length, file.Item.Reference));
        return new ScenePaletteLightTable(id, ScenePaletteLightTableLayout.IndexRemap, content);
    }
}
