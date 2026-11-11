using System.Globalization;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Catalog;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>
///     The Arena wilderness chunk scene reader, <c>bmt.arena.rmd</c> (cut-2 SCENE-3D plan, slice S5): one <c>.RMD</c>, a
///     loose file or a GLOBAL.BSA entry, read as one 3D document of its 64 x 64 voxels, registered in the <c>scene</c>
///     registry only (<see cref="BethesdaSceneRegistration" />).
/// </summary>
/// <remarks>
///     <para>
///         Reading: the game option must be absent, <c>auto</c> or Arena; the chunk is read under
///         <see cref="MaximumSourceBytes" />, checked and parsed by <see cref="ArenaRmdSceneSource" /> (BMT's
///         <c>ArenaRmdFile</c>), and built by the shared read (<see cref="ArenaSceneReading" />) as one wilderness level
///         labeled with the chunk's stem, textured through the default wilderness .INF (TWN.INF, temperate and clear, the
///         presentation default the 3D pane and <c>classic level export</c> use: the game picks the .INF from the
///         location's climate and the weather).
///     </para>
///     <para>
///         The document's own rows: the chunk (<see cref="ArenaSceneNativeState.ChunkKind" />, with any bytes after the RLE
///         stream), the level, the .INF and the level's flats (<see cref="ArenaSceneFlats" />: the wilderness in the default
///         day, clear state, every flat unlit, no lamp swap). An RMD carries no start point, lock or trigger, so there is
///         no markers row. The census is the planes and any trailing bytes (<see cref="ArenaSceneCoverage" />).
///     </para>
///     <para>
///         Export light (LIT-EXPORT stage 1): with <c>bmt.light=game</c> (<see cref="ClassicExportLight.AppOption" />) the
///         chunk reads with an export light request (<see cref="ArenaSceneExport" />). A chunk read as a file has no location
///         and so no sky moment: it stays raw with the <c>material.palette-light-not-applied</c> row first, reason
///         <see cref="ClassicExportLight.NoSkyMomentReason" />. <c>bmt.light=none</c> and a read without the option are
///         today's read.
///     </para>
/// </remarks>
public sealed class ArenaRmdSceneModelReader : IModelSourceReader, IModelSourceFormatMetadataProvider
{
    /// <summary>The largest chunk the reader loads (<see cref="ArenaSceneFormat.MaximumSourceBytes" />).</summary>
    public const int MaximumSourceBytes = ArenaSceneFormat.MaximumSourceBytes;

    private readonly IArenaSceneTextureCodec _codec;

    /// <summary>Creates the reader with the production pixel codec.</summary>
    public ArenaRmdSceneModelReader()
        : this(ArenaSceneTextureCodec.Instance)
    {
    }

    /// <summary>Creates the reader with a given pixel codec (a spy in tests).</summary>
    /// <param name="codec">Every pixel operation the texture set performs.</param>
    internal ArenaRmdSceneModelReader(IArenaSceneTextureCodec codec)
    {
        ArgumentNullException.ThrowIfNull(codec);
        _codec = codec;
    }

    /// <inheritdoc />
    public string FormatId => ArenaSceneFormat.RmdFormatId;

    /// <inheritdoc />
    public bool SupportsInspectionWithoutPixelDecoding => true;

    /// <inheritdoc />
    public ModelSourceFormatMetadata FormatMetadata => ArenaSceneFormat.RmdMetadata;

    /// <inheritdoc />
    public ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        return ArenaRmdSceneModelProbe.Probe(candidate);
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
                $"The chunk declares {item.Length} bytes, more than the reader's {MaximumSourceBytes}-byte budget."));
        }

        context = ArenaSceneReading.WithCancellationAwareResolver(context);
        var bytes = Bs6SceneModelReader.ReadBounded(context.Input, MaximumSourceBytes, cancellationToken);
        var fileName = Path.GetFileName(item.Reference.Path);
        var source = ArenaRmdSceneSource.Read(bytes, fileName, cancellationToken);
        var inputs = CreateInputs(source, fileName, item.Reference, context.NativeDetail);
        var export = ArenaSceneExport.For(context.AppOptions);
        var (document, levels) = ArenaSceneReading.Read(item, context, _codec,
            export is null ? inputs : inputs with { Light = export.Request }, cancellationToken);
        if (export is not null)
        {
            document = export.Lower(document, null, levels, cancellationToken);
        }

        return new ModelReadResult(document, ArenaSceneCoverage.BuildRmd(item.Reference, source, cancellationToken));
    }

    /// <summary>
    ///     What a chunk hands the shared read (<see cref="ArenaSceneReading" />): its one wilderness level labeled with the
    ///     chunk's stem, the chunk's own row and its diagnostics. <see cref="Read" /> and the world viewer's read
    ///     (<c>ArenaSceneDocuments</c>) build the same document from it.
    /// </summary>
    /// <param name="source">The prepared chunk.</param>
    /// <param name="fileName">The chunk's file name; its stem names the document and labels the level.</param>
    /// <param name="reference">The chunk occurrence, for the chunk row.</param>
    /// <param name="detail">Whether the chunk row retains raw bytes.</param>
    /// <returns>The inputs.</returns>
    internal static ArenaSceneInputs CreateInputs(ArenaRmdSceneSource source, string fileName,
        AssetReference reference, ModelNativeDetail detail)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(reference);
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var level = new ArenaSceneLevel(0, stem.ToUpperInvariant(), ArenaLevelPlanes.FromRmd(source.Chunk),
            ArenaMapKind.Wilderness, null, null);
        var diagnostics = new List<SceneDiagnostic>();
        if (source.TrailingBytes > 0)
        {
            diagnostics.Add(ArenaSceneDiagnostics.Create(ArenaSceneDiagnostics.TrailingBytes, string.Create(
                CultureInfo.InvariantCulture,
                $"{source.TrailingBytes} byte(s) follow the RLE stream at offset {source.StreamBytes}; the game stops at " +
                $"12,288 words and never reads them (7 of the 70 retail chunks carry 2 to 458); they are kept in " +
                $"{ArenaSceneNativeState.ChunkKind}")));
        }

        return new ArenaSceneInputs(ArenaSceneFormat.RmdFormatId, stem, source.Sha256, ArenaRmdFile.Width, [level], 0,
            null, ArenaSceneNativeState.Chunk(source, reference, detail), diagnostics);
    }
}
