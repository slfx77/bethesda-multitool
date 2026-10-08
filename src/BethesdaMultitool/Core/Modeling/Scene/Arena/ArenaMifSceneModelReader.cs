using System.Globalization;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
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
///         detail), one per level, one per .INF, the MAP1 flats and the markers
///         (<see cref="ArenaSceneNativeState.MarkersKind" />). The census is every chunk (<see cref="ArenaSceneCoverage" />).
///     </para>
///     <para>
///         Inspection (<see cref="ModelReadPurpose.Inspection" />) decodes no pixel, so
///         <see cref="SupportsInspectionWithoutPixelDecoding" /> holds.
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
        var map = source.Map;
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var label = stem.ToUpperInvariant();
        var levels = new List<ArenaSceneLevel>(map.Levels.Count);
        for (var index = 0; index < map.Levels.Count; index++)
        {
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

        var inputs = new ArenaSceneInputs(FormatId, stem, source.Sha256, map.Width, levels,
            ArenaLevelPreview.PreviewLevelIndex(map), map,
            ArenaSceneNativeState.Map(source, item.Reference, context.NativeDetail), diagnostics);
        var (document, _) = ArenaSceneReading.Read(item, context, _codec, inputs, cancellationToken);
        return new ModelReadResult(document, ArenaSceneCoverage.BuildMif(item.Reference, source, cancellationToken));
    }
}
