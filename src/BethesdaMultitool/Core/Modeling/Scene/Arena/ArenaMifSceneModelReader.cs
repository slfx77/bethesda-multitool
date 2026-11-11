using System.Globalization;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Catalog;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>
///     The Arena map scene reader, <c>bmt.arena.mif</c> (cut-2 SCENE-3D plan, slice S5; owner ruling D2 of 2026-10-07): one
///     <c>.MIF</c>, a loose file or a GLOBAL.BSA entry, read as one 3D document with a scene per level, registered in the
///     <c>scene</c> registry only (<see cref="BethesdaSceneRegistration" />).
/// </summary>
/// <remarks>
///     <para>
///         Reading: the game option must be absent, <c>auto</c> or Arena; the map is read under
///         <see cref="MaximumSourceBytes" />, walked and parsed by <see cref="ArenaMifSceneSource" /> (BMT's
///         <c>ArenaMifFile</c>, one decode path for the planes), and every level is handed to the shared read
///         (<see cref="ArenaSceneReading" />): its .INF (the INFO chunk's, else the city default TCN.INF) through the
///         context's companion resolver, its faces from <c>ArenaSceneAssembler</c>, its slots textured through PAL.COL. A
///         level is labeled as the 3D pane and <c>classic level export</c> label it (the stem, or <c>STEM_Lnn</c> when the
///         map has several levels), and the default scene is the level the 3D and 2D panes open
///         (<c>ArenaLevelPreview.PreviewLevelIndex</c>: the starting level, clamped).
///     </para>
///     <para>
///         The document's own rows: the map (<see cref="ArenaSceneNativeState.MapKind" />, raw bytes with full native
///         detail), one per level, one per .INF, the flats of each level (<see cref="ArenaSceneFlats" />) and the markers
///         (<see cref="ArenaSceneNativeState.MarkersKind" />). The census is every chunk (<see cref="ArenaSceneCoverage" />).
///     </para>
///     <para>
///         Inspection (<see cref="ModelReadPurpose.Inspection" />) decodes no pixel, so
///         <see cref="SupportsInspectionWithoutPixelDecoding" /> holds.
///     </para>
///     <para>
///         Export light (LIT-EXPORT stage 1): a read whose app options carry <c>bmt.light=game</c>
///         (<see cref="ClassicExportLight.AppOption" />, the workflows' default for a conversion) reads with an export light
///         request (<see cref="ArenaSceneExport" />) and returns the document lowered by <see cref="ClassicExportLight" />:
///         a one-level interior in <see cref="ArenaScenePaletteLight.ExportDungeonLook" /> (D1), its light row first. An
///         exterior read as a file has no location and so no sky moment, and a map of several levels is refused by the
///         shared read; both stay raw with the <c>material.palette-light-not-applied</c> row first. <c>bmt.light=none</c>
///         and a read without the option are today's read.
///     </para>
/// </remarks>
public sealed class ArenaMifSceneModelReader : IModelSourceReader, IModelSourceFormatMetadataProvider
{
    /// <summary>The largest map the reader loads (<see cref="ArenaSceneFormat.MaximumSourceBytes" />).</summary>
    public const int MaximumSourceBytes = ArenaSceneFormat.MaximumSourceBytes;

    private readonly IArenaSceneTextureCodec _codec;

    /// <summary>Creates the reader with the production pixel codec.</summary>
    public ArenaMifSceneModelReader()
        : this(ArenaSceneTextureCodec.Instance)
    {
    }

    /// <summary>Creates the reader with a given pixel codec (a spy in tests).</summary>
    /// <param name="codec">Every pixel operation the texture set performs.</param>
    internal ArenaMifSceneModelReader(IArenaSceneTextureCodec codec)
    {
        ArgumentNullException.ThrowIfNull(codec);
        _codec = codec;
    }

    /// <inheritdoc />
    public string FormatId => ArenaSceneFormat.MifFormatId;

    /// <inheritdoc />
    public bool SupportsInspectionWithoutPixelDecoding => true;

    /// <inheritdoc />
    public ModelSourceFormatMetadata FormatMetadata => ArenaSceneFormat.MifMetadata;

    /// <inheritdoc />
    public ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        return ArenaMifSceneModelProbe.Probe(candidate);
    }

    /// <inheritdoc />
    public ModelReadResult Read(ModelSourceItem item, ModelReadContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);
        if (item.Reference != context.Item.Reference || !ReferenceEquals(item.Source, context.Item.Source))
        {
            throw new ArgumentException("The reader and context must borrow the same source occurrence.", nameof(item));
        }

        cancellationToken.ThrowIfCancellationRequested();
        ArenaSceneReading.RequireArena(context.AppOptions);
        if (item.Length > MaximumSourceBytes)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The map declares {item.Length} bytes, more than the reader's {MaximumSourceBytes}-byte budget."));
        }

        context = ArenaSceneReading.WithCancellationAwareResolver(context);
        var bytes = Bs6SceneModelReader.ReadBounded(context.Input, MaximumSourceBytes, cancellationToken);
        var fileName = Path.GetFileName(item.Reference.Path);
        var source = ArenaMifSceneSource.Read(bytes, fileName, cancellationToken);
        var inputs = CreateInputs(source, fileName, item.Reference, context.NativeDetail);
        var export = ArenaSceneExport.For(context.AppOptions);
        var (document, levels) = ArenaSceneReading.Read(item, context, _codec,
            export is null ? inputs : inputs with { Light = export.Request }, cancellationToken);
        if (export is not null)
        {
            document = export.Lower(document, source.Map, levels, cancellationToken);
        }

        return new ModelReadResult(document, ArenaSceneCoverage.BuildMif(item.Reference, source, cancellationToken));
    }

    /// <summary>
    ///     What a map hands the shared read (<see cref="ArenaSceneReading" />): every level, or one, each labeled as the 3D
    ///     pane and <c>classic level export</c> label it (the stem, or <c>STEM_Lnn</c> when the map has several levels), the
    ///     map's own row and its diagnostics. <see cref="Read" /> builds every level; the world viewer builds one level per
    ///     scene document (<c>ArenaWorldSource</c>), with the same labels, rows, assembly and textures.
    /// </summary>
    /// <param name="source">The prepared map.</param>
    /// <param name="fileName">The map's file name; its stem names the document and labels the levels.</param>
    /// <param name="reference">The map occurrence, for the map row.</param>
    /// <param name="detail">Whether the map row retains raw bytes.</param>
    /// <param name="levelIndex">The one level to build, or null for every level.</param>
    /// <returns>The inputs; with one level, its scene is the document's default.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level index is outside the map's levels.</exception>
    internal static ArenaSceneInputs CreateInputs(ArenaMifSceneSource source, string fileName, AssetReference reference,
        ModelNativeDetail detail, int? levelIndex = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(reference);
        var map = source.Map;
        if (levelIndex is { } only && (only < 0 || only >= map.Levels.Count))
        {
            throw new ArgumentOutOfRangeException(nameof(levelIndex), only, "The level index is outside the map.");
        }

        var stem = Path.GetFileNameWithoutExtension(fileName);
        var label = stem.ToUpperInvariant();
        var levels = new List<ArenaSceneLevel>(map.Levels.Count);
        for (var index = 0; index < map.Levels.Count; index++)
        {
            if (levelIndex is { } wanted && index != wanted)
            {
                continue;
            }

            var level = map.Levels[index];
            levels.Add(new ArenaSceneLevel(index,
                map.Levels.Count == 1 ? label : string.Create(CultureInfo.InvariantCulture, $"{label}_L{index:D2}"),
                ArenaLevelPlanes.FromMifLevel(level), ArenaLevelLibrary.KindOf(level), level.InfoFile, level));
        }

        var diagnostics = new List<SceneDiagnostic>();
        if (map.DeclaredLevelCount != map.Levels.Count)
        {
            diagnostics.Add(ArenaSceneDiagnostics.Create(ArenaSceneDiagnostics.DeclaredLevels, string.Create(
                CultureInfo.InvariantCulture,
                $"the MHDR header declares {map.DeclaredLevelCount} level(s) and the file carries {map.Levels.Count} " +
                $"LEVL block(s); the scene builds the blocks, as the parser reads them")));
        }

        return new ArenaSceneInputs(ArenaSceneFormat.MifFormatId, stem, source.Sha256, map.Width, levels,
            levelIndex is null ? ArenaLevelPreview.PreviewLevelIndex(map) : 0, map,
            ArenaSceneNativeState.Map(source, reference, detail), diagnostics);
    }
}
