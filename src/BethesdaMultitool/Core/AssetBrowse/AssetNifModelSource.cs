// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>The kind of layer that served a NIF's bytes, which decides where its companions are found.</summary>
internal enum AssetNifModelSourceKind
{
    /// <summary>A loose root (a directory): the directory route, with the archives and textures around it.</summary>
    LooseRoot,

    /// <summary>An archive file (a BSA or BA2): the archive route, with its content-classified siblings.</summary>
    Archive,

    /// <summary>
    ///     A member read in place inside a container file (<see cref="NestedArchiveLabel" />: an installer set's
    ///     Morrowind.bsa). No file of its own exists, so its companions are read through the container's own mount.
    /// </summary>
    MountedContainer,

    /// <summary>The layer names nothing that exists any more.</summary>
    Unavailable
}

/// <summary>
///     Opens the companion reader for a NIF's winning layer, the one rule the Assets preview, its gallery tile, the
///     <c>render model</c> capture and an explicitly loaded family animation share (NESTED-ARCHIVE-PREVIEW). Before it,
///     every layer that was not a directory was opened as an archive file, so a model read in place from an installer
///     set's Morrowind.bsa failed with "Could not find file '...data1.hdr!Data Files\Morrowind.bsa'" (look 111,
///     build 69).
/// </summary>
internal static class AssetNifModelSource
{
    /// <summary>The kind of <paramref name="winningSource" />, by what exists on disk now.</summary>
    /// <param name="winningSource">The winning layer's label, as a bounded VFS read returned it.</param>
    /// <param name="container">For a member read in place, the container file to mount; otherwise null.</param>
    /// <returns>The route.</returns>
    internal static AssetNifModelSourceKind Classify(string winningSource, out string? container)
    {
        ArgumentNullException.ThrowIfNull(winningSource);
        container = null;
        if (!Path.IsPathFullyQualified(winningSource))
        {
            return AssetNifModelSourceKind.Unavailable;
        }

        if (Directory.Exists(winningSource))
        {
            return AssetNifModelSourceKind.LooseRoot;
        }

        if (File.Exists(winningSource))
        {
            return AssetNifModelSourceKind.Archive;
        }

        if (NestedArchiveLabel.TryGetContainer(winningSource, out var file))
        {
            container = file;
            return AssetNifModelSourceKind.MountedContainer;
        }

        return AssetNifModelSourceKind.Unavailable;
    }

    /// <summary>
    ///     Whether the route of <paramref name="winningSource" /> takes texture sources of the person's choosing: every
    ///     route but a member read in place inside a container, whose reader resolves textures through the container's
    ///     own mount and has no texture path to put them before.
    /// </summary>
    /// <param name="winningSource">The winning layer's label.</param>
    /// <returns>False only for <see cref="AssetNifModelSourceKind.MountedContainer" />.</returns>
    internal static bool TakesTextureOverride(string winningSource) =>
        Classify(winningSource, out _) != AssetNifModelSourceKind.MountedContainer;

    /// <summary>Opens the reader the route names; the caller owns and disposes it.</summary>
    /// <param name="winningSource">The winning layer's label.</param>
    /// <param name="texturePaths">
    ///     Texture sources of the person's choosing, looked in before the automatic ones
    ///     (<see cref="NifBrowserService.CreateFromDirectory" />, <see cref="NifBrowserService.CreateFromBsa" />); null or
    ///     empty for the automatic sources alone.
    /// </param>
    /// <returns>The companion reader.</returns>
    /// <exception cref="InvalidDataException">The layer names nothing that exists any more.</exception>
    /// <exception cref="NotSupportedException">
    ///     Texture sources were given for a member read in place inside a container (<see cref="TakesTextureOverride" />).
    /// </exception>
    internal static NifBrowserService Open(string winningSource, IReadOnlyList<string>? texturePaths = null)
    {
        string[]? chosen = texturePaths is { Count: > 0 } ? [.. texturePaths] : null;
        return Classify(winningSource, out var container) switch
        {
            AssetNifModelSourceKind.LooseRoot => NifBrowserService.CreateFromDirectory(winningSource, chosen),
            AssetNifModelSourceKind.Archive => NifBrowserService.CreateFromBsa(winningSource, chosen),
            AssetNifModelSourceKind.MountedContainer when chosen is not null => throw new NotSupportedException(
                "A model read inside a container takes its textures from that container only."),
            AssetNifModelSourceKind.MountedContainer => NifBrowserService.CreateFromMountedContainer(container!),
            _ => throw new InvalidDataException("The NIF's winning physical source is unavailable.")
        };
    }
}
