using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     One companion clump a level read resolved (a <c>.CLP</c>), able to hand out a fresh SEEKABLE stream for every
///     read: <see cref="BosClumpFile" /> opens a clump from its header and table and then reads one section by offset, so a
///     37 MB <c>_T</c> clump never needs to be read whole when its source serves a file stream.
/// </summary>
/// <remarks>
///     The occurrence is opened once when it is resolved. A seekable <see cref="FileStream" /> (a loose build directory)
///     is closed again and the occurrence reopened for every later read; any other stream (an archive or disc entry, a
///     test's in-memory source) is read whole once, within <see cref="BosLevelSceneFormat.MaximumClumpBytes" />, and later
///     reads get a read-only view of those bytes.
/// </remarks>
internal sealed class BosLevelSceneCompanionFile
{
    private readonly byte[]? _bytes;
    private readonly CancellationToken _cancellationToken;

    private BosLevelSceneCompanionFile(string name, ModelSourceItem item, long length, byte[]? bytes,
        CancellationToken cancellationToken)
    {
        Name = name;
        Item = item;
        Length = length;
        _bytes = bytes;
        _cancellationToken = cancellationToken;
    }

    /// <summary>The name the reader asked the resolver for (<c>BAR.CLP</c>, <c>GLOBAL.CLP</c>).</summary>
    public string Name { get; }

    /// <summary>The resolved occurrence.</summary>
    public ModelSourceItem Item { get; }

    /// <summary>The companion's length in bytes.</summary>
    public long Length { get; }

    /// <summary>The occurrence's identity, for source locations and native rows.</summary>
    public string Identity => Item.Reference.ToString();

    /// <summary>True when the companion is read through a file stream reopened per read rather than held in memory.</summary>
    public bool IsStreamed => _bytes is null;

    /// <summary>
    ///     Opens the resolved occurrence once and keeps what later reads need (see the type remarks).
    /// </summary>
    /// <param name="name">The requested name.</param>
    /// <param name="item">The resolved occurrence.</param>
    /// <param name="cancellationToken">Cancels the open and the reads.</param>
    /// <returns>The companion.</returns>
    /// <exception cref="NotSupportedException">A stream that is read whole holds more than the bound.</exception>
    public static BosLevelSceneCompanionFile Open(string name, ModelSourceItem item, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(item);
        var stream = item.OpenReadAsync(cancellationToken).AsTask().GetAwaiter().GetResult();
        try
        {
            if (stream is FileStream { CanSeek: true } file)
            {
                return new BosLevelSceneCompanionFile(name, item, file.Length, null, cancellationToken);
            }

            var bytes = Bs6SceneModelReader.ReadBounded(stream, BosLevelSceneFormat.MaximumClumpBytes,
                cancellationToken);
            return new BosLevelSceneCompanionFile(name, item, bytes.LongLength, bytes, cancellationToken);
        }
        finally
        {
            stream.Dispose();
        }
    }

    /// <summary>A fresh, seekable, read-only stream over the companion, owned by the caller.</summary>
    /// <returns>The stream.</returns>
    public Stream OpenRead()
    {
        _cancellationToken.ThrowIfCancellationRequested();
        if (_bytes is not null)
        {
            return new MemoryStream(_bytes, false);
        }

        var stream = Item.OpenReadAsync(_cancellationToken).AsTask().GetAwaiter().GetResult();
        if (stream.CanSeek)
        {
            return stream;
        }

        stream.Dispose();
        throw new IOException("The companion " + Name + " no longer opens as a seekable stream.");
    }
}
