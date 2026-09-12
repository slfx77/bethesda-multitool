using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Assets;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Adapts the Bethesda virtual filesystem to a leased shared browser source.</summary>
internal sealed class BethesdaBrowseSource : IAssetSource
{
    /// <summary>Takes ownership of an already opened asset session.</summary>
    internal BethesdaBrowseSource(AssetBrowseSession session)
    {
        Session = session;
        Id = Guid.NewGuid().ToString("N");
    }

    /// <summary>Gets the native asset session whose lifetime is owned by this shared source.</summary>
    internal AssetBrowseSession Session { get; }
    /// <summary>Gets the unique identity for this opening, preventing paths from a retired opening being reused.</summary>
    public string Id { get; }
    /// <summary>Returns the native asset session's user-facing source label.</summary>
    public string DisplayName => Session.SourceLabel;
    /// <summary>Compares Bethesda virtual paths ordinally without case, matching the native filesystem resolver.</summary>
    public StringComparer PathComparer => StringComparer.OrdinalIgnoreCase;

    /// <summary>Opens the asset side of a previously resolved source selection.</summary>
    internal static BethesdaBrowseSource Open(ExploreSourcePlan plan)
    {
        var session = plan.AssetKind switch
        {
            ExploreAssetSourceKind.Archive => AssetBrowseSession.TryOpenGameArchive(plan.AssetPath)
                ?? AssetBrowseSession.OpenArchive(plan.AssetPath),
            ExploreAssetSourceKind.DataDirectory => OpenDataDirectory(plan.AssetPath),
            _ => AssetBrowseSession.TryOpenGameRoot(plan.AssetPath) ?? AssetBrowseSession.OpenFolder(plan.AssetPath)
        };
        return new BethesdaBrowseSource(session);
    }

    /// <summary>Builds the asset tree over the existing loose/archive precedence policy.</summary>
    private static AssetBrowseSession OpenDataDirectory(string directory)
    {
        var filesystem = GameFileSystem.OpenDataFolder(directory);
        try
        {
            var label = Path.GetFileName(Path.TrimEndingDirectorySeparator(directory));
            return new AssetBrowseSession(filesystem, label, directory, AssetTreeBuilder.Build(filesystem, label));
        }
        catch
        {
            filesystem.Dispose();
            throw;
        }
    }

    /// <summary>Enumerates virtual entries without decoding their payloads.</summary>
    public async IAsyncEnumerable<AssetEntry> EnumerateAsync(string? prefix = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (var entry in Session.FileSystem.EnumerateFiles(prefix))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return new AssetEntry(new AssetReference(Id, entry.Path), entry.Size, Provenance: entry.Source);
        }
        await Task.CompletedTask;
    }

    /// <summary>Returns detached entry bytes; a reference from another source is rejected.</summary>
    public ValueTask<Stream> OpenReadAsync(AssetReference reference, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!string.Equals(reference.SourceId, Id, StringComparison.Ordinal))
            throw new ArgumentException("The asset belongs to a different source.", nameof(reference));
        var bytes = Session.FileSystem.TryReadAllBytes(reference.Path)
            ?? throw new FileNotFoundException("The asset could not be read.", reference.Path);
        return ValueTask.FromResult<Stream>(new MemoryStream(bytes, writable: false));
    }

    /// <summary>Releases the owned filesystem after all shared browser leases have ended.</summary>
    public ValueTask DisposeAsync()
    {
        Session.Dispose();
        return ValueTask.CompletedTask;
    }
}
