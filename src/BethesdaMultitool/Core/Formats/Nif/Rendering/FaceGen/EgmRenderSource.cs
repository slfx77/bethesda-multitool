using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.FaceGen.Egm;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;

/// <summary>The outcome of one render-path EGM lookup.</summary>
internal enum EgmRenderSourceStatus
{
    /// <summary>The archive set supplied the path and the strict reader accepted its bytes.</summary>
    Loaded,

    /// <summary>No archive or loose file in the set supplies the path; the part keeps its unmorphed geometry.</summary>
    Missing,

    /// <summary>The path resolved but the strict reader refused its bytes; every use reports the refusal.</summary>
    Rejected
}

/// <summary>
///     One render-path EGM lookup, cached by requested path in <c>NpcCompositionCaches.EgmFiles</c>: the strict
///     <see cref="EgmDocument" /> and the archive entry it came from, or why there is none.
/// </summary>
/// <remarks>
///     <para>
///         The render, export and GUI NPC paths read EGM only through this type: the archive set's ordinary
///         <c>MeshArchiveSet.TryExtractFile</c> (the same resolution order and read receipts as every other head asset)
///         and then <see cref="EgmReader.Read" />. There is no second parser.
///     </para>
///     <para>
///         A missing file keeps the long-standing behavior: the caller logs a warning once and the part renders unmorphed.
///         A file that resolves but fails strict validation is never treated as missing. <see cref="RequireDocument" />
///         throws on every use, naming the path, the archive and the reader's reason, so the actor fails visibly instead of
///         rendering unmorphed. (The retired parser returned null for most malformed files, which rendered the head
///         unmorphed without a word, and accepted others, such as a trailing byte or a NaN scale, that it then evaluated.)
///     </para>
/// </remarks>
internal sealed class EgmRenderSource
{
    /// <summary>Publishes one immutable lookup outcome.</summary>
    /// <param name="requestedPath">The virtual path the caller asked for, which is also its cache key.</param>
    /// <param name="status">Whether a document is available, missing or refused.</param>
    /// <param name="document">The strict document when loaded; otherwise null.</param>
    /// <param name="sourceLocator">The backing archive and resolved path when the path resolved; otherwise null.</param>
    /// <param name="failure">The strict reader's reason when refused; otherwise null.</param>
    private EgmRenderSource(string requestedPath, EgmRenderSourceStatus status, EgmDocument? document,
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
    public EgmRenderSourceStatus Status { get; }

    /// <summary>The strict document when <see cref="Status" /> is <see cref="EgmRenderSourceStatus.Loaded" />.</summary>
    public EgmDocument? Document { get; }

    /// <summary>The backing archive or loose file and the resolved virtual path, as <c>archive::path</c>; null when missing.</summary>
    public string? SourceLocator { get; }

    /// <summary>The strict reader's reason when <see cref="Status" /> is <see cref="EgmRenderSourceStatus.Rejected" />.</summary>
    public string? Failure { get; }

    /// <summary>Resolves one path through the archive set and reads it with the strict reader.</summary>
    /// <param name="requestedPath">The virtual EGM path, as derived from the part's NIF path.</param>
    /// <param name="archives">The actor's mesh archive set, which owns resolution order and read receipts.</param>
    /// <returns>A loaded, missing or refused outcome; a refusal is returned, not thrown, so it can be cached.</returns>
    /// <exception cref="ArgumentException"><paramref name="requestedPath" /> is null or empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="archives" /> is null.</exception>
    internal static EgmRenderSource Read(string requestedPath, MeshArchiveSet archives)
    {
        ArgumentException.ThrowIfNullOrEmpty(requestedPath);
        ArgumentNullException.ThrowIfNull(archives);
        if (!archives.TryExtractFile(requestedPath, out var data, out var archivePath, out var resolvedPath))
        {
            return new EgmRenderSource(requestedPath, EgmRenderSourceStatus.Missing, null, null, null);
        }

        var locator = archivePath + "::" + resolvedPath;
        try
        {
            return new EgmRenderSource(requestedPath, EgmRenderSourceStatus.Loaded, EgmReader.Read(data), locator,
                null);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            return new EgmRenderSource(requestedPath, EgmRenderSourceStatus.Rejected, null, locator,
                exception.Message);
        }
    }

    /// <summary>Returns the document, or null when the path is missing; a refused source throws on every call.</summary>
    /// <returns>The strict document, or null for a missing path.</returns>
    /// <exception cref="InvalidDataException">The source resolved but the strict reader refused it.</exception>
    internal EgmDocument? RequireDocument()
    {
        return Status == EgmRenderSourceStatus.Rejected
            ? throw new InvalidDataException(
                $"EGM '{RequestedPath}' from {SourceLocator} was refused by the strict reader: {Failure}")
            : Document;
    }
}
