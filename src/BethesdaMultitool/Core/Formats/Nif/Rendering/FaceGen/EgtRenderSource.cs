using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.FaceGen.Egt;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;

/// <summary>The outcome of one render-path EGT lookup.</summary>
internal enum EgtRenderSourceStatus
{
    /// <summary>The archive set supplied the path and the strict reader accepted its bytes.</summary>
    Loaded,

    /// <summary>No archive or loose file in the set supplies the path; the slot keeps its unmorphed texture.</summary>
    Missing,

    /// <summary>The path resolved but the strict reader refused its bytes; every use reports the refusal.</summary>
    Rejected
}

/// <summary>
///     One render-path EGT lookup, cached by requested path in <c>NpcCompositionCaches.EgtFiles</c>: the strict
///     <see cref="EgtDocument" /> and the archive entry it came from, or why there is none. The EGT twin of
///     <see cref="EgmRenderSource" />.
/// </summary>
/// <remarks>
///     <para>
///         The render, export and Actors-tab NPC paths read EGT only through this type: the archive set's ordinary
///         <c>MeshArchiveSet.TryExtractFile</c> (the same resolution order and read receipts as every other head asset)
///         and then <see cref="EgtReader.Read" />. There is no second parser.
///     </para>
///     <para>
///         A missing file keeps the long-standing behavior: the caller logs a warning once and the slot keeps its base
///         texture. A file that resolves but fails strict validation is never treated as missing.
///         <see cref="RequireDocument" /> throws on every use, naming the path, the archive and the reader's reason, so the
///         actor fails visibly instead of rendering an untinted face, ear or body. (The retired parser returned null for
///         most malformed files, which drew the slot untinted without a word, and accepted others, such as trailing bytes
///         or a NaN scale, that it then evaluated.)
///     </para>
/// </remarks>
internal sealed class EgtRenderSource
{
    /// <summary>Publishes one immutable lookup outcome.</summary>
    /// <param name="requestedPath">The virtual path the caller asked for, which is also its cache key.</param>
    /// <param name="status">Whether a document is available, missing or refused.</param>
    /// <param name="document">The strict document when loaded; otherwise null.</param>
    /// <param name="sourceLocator">The backing archive and resolved path when the path resolved; otherwise null.</param>
    /// <param name="failure">The strict reader's reason when refused; otherwise null.</param>
    private EgtRenderSource(string requestedPath, EgtRenderSourceStatus status, EgtDocument? document,
        string? sourceLocator, string? failure)
    {
        RequestedPath = requestedPath;
        Status = status;
        Document = document;
        SourceLocator = sourceLocator;
        Failure = failure;
    }

    /// <summary>The virtual path the caller asked for.</summary>
    public string RequestedPath { get; }

    /// <summary>Whether a document is available, missing or refused.</summary>
    public EgtRenderSourceStatus Status { get; }

    /// <summary>The strict document when <see cref="Status" /> is <see cref="EgtRenderSourceStatus.Loaded" />.</summary>
    public EgtDocument? Document { get; }

    /// <summary>The backing archive or loose file and the resolved virtual path, as <c>archive::path</c>; null when missing.</summary>
    public string? SourceLocator { get; }

    /// <summary>The strict reader's reason when <see cref="Status" /> is <see cref="EgtRenderSourceStatus.Rejected" />.</summary>
    public string? Failure { get; }

    /// <summary>Resolves one path through the archive set and reads it with the strict reader.</summary>
    /// <param name="requestedPath">The virtual EGT path, as derived from the part's NIF path or the body rules.</param>
    /// <param name="archives">The actor's mesh archive set, which owns resolution order and read receipts.</param>
    /// <returns>A loaded, missing or refused outcome; a refusal is returned, not thrown, so it can be cached.</returns>
    /// <exception cref="ArgumentException"><paramref name="requestedPath" /> is null or empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="archives" /> is null.</exception>
    internal static EgtRenderSource Read(string requestedPath, MeshArchiveSet archives)
    {
        ArgumentException.ThrowIfNullOrEmpty(requestedPath);
        ArgumentNullException.ThrowIfNull(archives);
        if (!archives.TryExtractFile(requestedPath, out var data, out var archivePath, out var resolvedPath))
        {
            return new EgtRenderSource(requestedPath, EgtRenderSourceStatus.Missing, null, null, null);
        }

        var locator = archivePath + "::" + resolvedPath;
        try
        {
            return new EgtRenderSource(requestedPath, EgtRenderSourceStatus.Loaded, EgtReader.Read(data), locator,
                null);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            return new EgtRenderSource(requestedPath, EgtRenderSourceStatus.Rejected, null, locator,
                exception.Message);
        }
    }

    /// <summary>Returns the document, or null when the path is missing; a refused source throws on every call.</summary>
    /// <returns>The strict document, or null for a missing path.</returns>
    /// <exception cref="InvalidDataException">The source resolved but the strict reader refused it.</exception>
    internal EgtDocument? RequireDocument()
    {
        return Status == EgtRenderSourceStatus.Rejected
            ? throw new InvalidDataException(
                $"EGT '{RequestedPath}' from {SourceLocator} was refused by the strict reader: {Failure}")
            : Document;
    }
}
