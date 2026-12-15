using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>The actors' meshes of a map's software ROB, with the <c>TEXTURE.nnn</c> files beside it.</summary>
internal sealed class RedguardSoftwareActorMeshes : IRedguardActorMeshes
{
    private const long MaximumTextureBytes = 64L * 1024 * 1024;

    private readonly string _archive;
    private readonly RedguardMeshLibrary _library;
    private readonly string _root;

    /// <summary>Opens the ROB.</summary>
    /// <param name="root">The data root.</param>
    /// <param name="archive">The ROB's path.</param>
    /// <param name="token">Observed while the loose meshes are read.</param>
    internal RedguardSoftwareActorMeshes(string root, string archive, CancellationToken token)
    {
        _root = root;
        _archive = archive;
        _library = RedguardMeshLibrary.Open(archive, root, token);
    }

    /// <inheritdoc />
    public void Dispose() => _library.Dispose();

    /// <inheritdoc />
    public XnGineTriangleMesh Resolve(string stem, int frame)
    {
        if (_library.ResolveFrame(stem, frame) is { } mesh)
        {
            return mesh;
        }

        if (_library.Failures.TryGetValue($"{stem}@{frame}", out var failure) ||
            _library.Failures.TryGetValue(stem, out failure))
        {
            throw new InvalidDataException(failure);
        }

        throw new FileNotFoundException($"Mesh {stem}, frame {frame} is unavailable.");
    }

    /// <inheritdoc />
    public (int SourceBytes, long PoseElements) Measure(string stem, int largestFrame, int remainingBytes) =>
        _library.MeasureFrameSource(stem, largestFrame, remainingBytes);

    /// <inheritdoc />
    public Func<int, int, XnGineViewerTexture?>? ResolveTextures(IEnumerable<XnGineTriangleMesh> meshes,
        Dictionary<string, DecodedTexture> generated, List<string> notes, CancellationToken token)
    {
        var palette = ClassicMeshPreviewSource.TryChoosePalette(
            () => RedguardLevelLoader.ResolveArchivePalette(_root, _archive), notes);
        if (palette is null)
        {
            return null;
        }

        var textureFor = ClassicLevelPreviewSource.ResolveRedguardTextures(meshes,
            RedguardLevelLoader.OpenTextures(_root, palette), generated, token, MaximumTextureBytes);
        notes.Add(ClassicMeshPreviewSource.PaletteNote(palette));
        return textureFor;
    }
}
