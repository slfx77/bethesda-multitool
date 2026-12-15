using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The actors' meshes of a map's 3dfx ROB, with the <c>TEXBSI.nnn</c> sets beside it: all the 1998 demo ships. A
///     segment holds its raw poses; an empty one stands for the compiled <c>.3DC</c> of its name in the same folder, as
///     in the level scene (<c>RedguardSceneMeshes</c>).
/// </summary>
internal sealed class RedguardFxActorMeshes : IRedguardActorMeshes
{
    private const int PointCountOffset = 4;
    private const int FaceCountOffset = 8;
    private const int FrameCountOffset = 16;
    private const int CornerCountOffset = 56;
    private const int HeaderLength = 64;

    private readonly RedguardRobMeshArchive _archive;
    private readonly string _path;
    private readonly Dictionary<string, (byte[] Bytes, string FileName)> _sources =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly CancellationToken _token;

    /// <summary>Opens the ROB.</summary>
    /// <param name="archive">The ROB's path, inside the 3dfx art folder.</param>
    /// <param name="token">Observed while the meshes are read.</param>
    internal RedguardFxActorMeshes(string archive, CancellationToken token)
    {
        _path = archive;
        _token = token;
        _archive = RedguardRobMeshArchive.Open(archive);
    }

    /// <inheritdoc />
    public void Dispose() => _archive.Dispose();

    /// <inheritdoc />
    public XnGineTriangleMesh Resolve(string stem, int frame)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        var (bytes, fileName) = Source(stem, ClassicMeshPreviewSource.AnimatedMeshProbeBudget);
        RequireFrame(bytes, fileName, frame);
        return Redguard3dfxMeshReader.Read(bytes, fileName, frame, _token);
    }

    /// <inheritdoc />
    public (int SourceBytes, long PoseElements) Measure(string stem, int largestFrame, int remainingBytes)
    {
        var (bytes, fileName) = Source(stem, remainingBytes);
        RequireFrame(bytes, fileName, largestFrame);
        return (bytes.Length, (long)Count(bytes, PointCountOffset) + Count(bytes, FaceCountOffset) +
                              Count(bytes, CornerCountOffset));
    }

    /// <inheritdoc />
    public Func<int, int, XnGineViewerTexture?> ResolveTextures(IEnumerable<XnGineTriangleMesh> meshes,
        Dictionary<string, DecodedTexture> generated, List<string> notes, CancellationToken token) =>
        Redguard3dfxPreviewTextures.ResolveArchive(_path, meshes, generated, notes, token);

    private (byte[] Bytes, string FileName) Source(string stem, int maximumBytes)
    {
        ArgumentNullException.ThrowIfNull(stem);
        _token.ThrowIfCancellationRequested();
        if (!_sources.TryGetValue(stem, out var source))
        {
            source = Read(stem, maximumBytes);
            _sources.Add(stem, source);
        }

        RequireSize(source.Bytes.Length, maximumBytes);
        return source;
    }

    private (byte[] Bytes, string FileName) Read(string stem, int maximumBytes)
    {
        var index = _archive.IndexOf(stem);
        if (index < 0)
        {
            throw new FileNotFoundException($"No {stem} segment in {_archive.Name}.");
        }

        var name = _archive.EntryName(index);
        if (!_archive.IsEmpty(index))
        {
            RequireSize(_archive.EntrySize(index), maximumBytes);
            return (_archive.RecordBytes(index), name + ".3D");
        }

        var fileName = name + RedguardMeshLibrary.PlaceholderMeshExtension;
        var path = HostPath.TryResolveExisting(Path.GetDirectoryName(_path)!, fileName) ??
                   throw new FileNotFoundException($"{_archive.Name} names {fileName}, which is not beside it.");
        using var stream = File.OpenRead(path);
        RequireSize(stream.Length, maximumBytes);
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        return (bytes, fileName);
    }

    private static void RequireSize(long length, int maximumBytes)
    {
        if (length > maximumBytes)
        {
            throw new NotSupportedException("The selected Redguard meshes exceed the source budget.");
        }
    }

    private static void RequireFrame(byte[] bytes, string fileName, int frame)
    {
        if (bytes.Length < HeaderLength || !Redguard3dfxMeshReader.HasTag(bytes))
        {
            throw new InvalidDataException($"{fileName} is not a Redguard 3dfx mesh.");
        }

        var frames = Count(bytes, FrameCountOffset);
        if (frame < 0 || frame >= frames)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{fileName} has no frame {frame}: it holds {frames}."));
        }
    }

    private static int Count(byte[] bytes, int offset) => BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset));
}
