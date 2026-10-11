using System.Buffers.Binary;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The picture decoder behind the gallery tile and the preview pane takes pictures only (plan item D2): it gates on
///     <see cref="AssetThumbnailSource.IsPicture" />, because <see cref="AssetThumbnailSource.CanRender" /> also admits
///     movies for their posters. A movie returns null without its bytes being read; a picture beside it still decodes
///     after one read, which shows that the counter sees reads.
/// </summary>
public sealed class AssetImageDecodingPictureGateTests : IDisposable
{
    private const byte Probe = 7;

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-picture-gate-").FullName;

    /// <summary>Deletes only this test's temporary source directory.</summary>
    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void AMovieIsNeitherReadNorDecodedAsAPicture_APictureStillIs()
    {
        File.WriteAllBytes(Path.Combine(_root, "MOVIE.FLC"), VideoPosterFixtures.Flic(4, 10));
        File.WriteAllBytes(Path.Combine(_root, "FLAT.IMG"), ArenaImg(2, 1, [0, Probe]));
        File.WriteAllBytes(Path.Combine(_root, "PAL.COL"), Col(255, 0, 0));
        var reads = new CountingFileSystem(new LooseFileSystem(_root));
        using var session = new AssetBrowseSession(reads, "fixture", _root, AssetTreeBuilder.Build(reads, "fixture"));
        var movie = Node(session, "MOVIE.FLC");
        var picture = Node(session, "FLAT.IMG");
        Assert.True(AssetThumbnailSource.CanRender(movie));
        Assert.False(AssetThumbnailSource.IsPicture(movie));

        Assert.Null(AssetImageDecoding.TryDecodeFrames(session, movie));
        Assert.Equal(0, reads.ReadsOf("MOVIE.FLC"));

        var frames = AssetImageDecoding.TryDecodeFrames(session, picture);
        Assert.NotNull(frames);
        var frame = Assert.Single(frames);
        Assert.Equal((2, 1), (frame.Width, frame.Height));
        Assert.Equal(1, reads.ReadsOf("FLAT.IMG"));
    }

    /// <summary>Returns one exact builder-owned occurrence, not a reconstructed path-only node.</summary>
    private static AssetNode Node(AssetBrowseSession session, string name) =>
        Assert.Single(session.Root.Children, node => node.Name == name);

    /// <summary>A headered, uncompressed Arena .IMG.</summary>
    private static byte[] ArenaImg(int width, int height, byte[] pixels)
    {
        var header = new byte[12];
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(4), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(6), (ushort)height);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(10), (ushort)pixels.Length);
        return [.. header, .. pixels];
    }

    /// <summary>A 776-byte .COL (8-bit components) whose entry <see cref="Probe" /> is the given color.</summary>
    private static byte[] Col(byte r, byte g, byte b)
    {
        var file = new byte[Palette.ColFileLength];
        BinaryPrimitives.WriteUInt32LittleEndian(file, Palette.ColFileLength);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(4), Palette.DaggerfallColMagic);
        file[8 + Probe * 3] = r;
        file[8 + Probe * 3 + 1] = g;
        file[8 + Probe * 3 + 2] = b;
        return file;
    }

    /// <summary>Counts whole-file and bounded payload reads per file name over a real loose source.</summary>
    private sealed class CountingFileSystem(IGameFileSystem inner) : IGameFileSystem
    {
        private readonly Dictionary<string, int> _reads = new(StringComparer.OrdinalIgnoreCase);

        /// <inheritdoc />
        public string Label => inner.Label;

        /// <summary>The number of payload reads of the file with this name.</summary>
        internal int ReadsOf(string name) => _reads.GetValueOrDefault(name);

        /// <inheritdoc />
        public bool Exists(string path) => inner.Exists(path);

        /// <inheritdoc />
        public GameFileEntry? TryStat(string path) => inner.TryStat(path);

        /// <inheritdoc />
        public byte[]? TryReadAllBytes(string path)
        {
            Count(path);
            return inner.TryReadAllBytes(path);
        }

        /// <inheritdoc />
        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes)
        {
            Count(path);
            return inner.TryReadAllBytesBounded(path, maximumBytes);
        }

        /// <inheritdoc />
        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null) => inner.EnumerateFiles(prefix);

        /// <inheritdoc />
        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries) =>
            inner.EnumerateFilesBounded(prefix, maximumEntries);

        /// <inheritdoc />
        public void Dispose() => inner.Dispose();

        /// <summary>Counts one read under the path's file name.</summary>
        private void Count(string path)
        {
            var name = Path.GetFileName(path.Replace('\\', '/'));
            _reads[name] = _reads.GetValueOrDefault(name) + 1;
        }
    }
}
