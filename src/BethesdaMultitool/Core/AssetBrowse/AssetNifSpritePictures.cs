
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Saves sprite pictures of a previewed NIF, as Model Tools' Render PNG saved them: the CLI's software sprite renderer
///     (<see cref="Formats.Nif.Rendering.NifBrowserService.RenderPng" />) once per view of the chosen camera
///     (<see cref="AssetSpriteViews" />), each picture written as a PNG.
///     <para>
///         The model is read and its reader opened as the Assets preview reads and opens them
///         (<see cref="AssetNifPreviewSource.ReadModel" />, <see cref="AssetNifPreviewSource.OpenReader" />), so the
///         pictures use the companions and the texture sources of the person's choosing the preview used. A mesh
///         recovered from a memory dump has no NIF to draw (<see cref="IsCandidate" />).
///     </para>
///     <para>
///         One view is written under the chosen name; four views are written beside it as the chosen stem with the view's
///         suffix (<c>_front</c>, <c>_back</c>, <c>_left</c>, <c>_right</c>; <c>_ne</c>, <c>_nw</c>, <c>_sw</c>,
///         <c>_se</c>; <c>_tri_ne</c>...), and the chosen file, which the save picker created, is then deleted
///         (<see cref="DeleteMultiViewPlaceholder" />, which the NPC tab's own sprite pictures share).
///     </para>
/// </summary>
internal static class AssetNifSpritePictures
{
    /// <summary>The camera's default azimuth, as Model Tools and the NPC tab resolve their views.</summary>
    private const float DefaultAzimuth = 90f;

    /// <summary>Whether a node is a NIF the sprite renderer can draw: a NIF, never a mesh recovered from a memory dump.</summary>
    /// <param name="node">The previewed node.</param>
    /// <returns>True for a NIF occurrence that is not a recovered runtime mesh.</returns>
    internal static bool IsCandidate(AssetNode node) =>
        AssetNifPreviewSource.IsCandidate(node) && !node.IsRecoveredRuntimeMesh;

    /// <summary>The files the views of a camera are written to, in view order.</summary>
    /// <param name="outputPath">The chosen file.</param>
    /// <param name="camera">The camera.</param>
    /// <returns>One path per view.</returns>
    internal static IReadOnlyList<string> PathsFor(string outputPath, CameraConfig camera)
    {
        ArgumentException.ThrowIfNullOrEmpty(outputPath);
        ArgumentNullException.ThrowIfNull(camera);
        var views = camera.ResolveViews(defaultAzimuth: DefaultAzimuth);
        return views.Select(view => ViewPath(outputPath, view.Suffix, views.Length)).ToArray();
    }

    /// <summary>The file one view is written to, as Model Tools named it.</summary>
    /// <param name="outputPath">The chosen file.</param>
    /// <param name="suffix">The view's suffix.</param>
    /// <param name="viewCount">How many views the camera draws.</param>
    /// <returns>The chosen file for one view; for several, the chosen stem with the suffix, beside it.</returns>
    internal static string ViewPath(string outputPath, string suffix, int viewCount) =>
        viewCount > 1
            ? Path.Combine(Path.GetDirectoryName(outputPath) ?? ".",
                Path.GetFileNameWithoutExtension(outputPath) + suffix + ".png")
            : outputPath;

    /// <summary>Draws and writes every view of the camera.</summary>
    /// <param name="session">The exact source held by the caller's lease.</param>
    /// <param name="node">A NIF occurrence of that session (<see cref="IsCandidate" />).</param>
    /// <param name="outputPath">The chosen file.</param>
    /// <param name="size">The picture edge in pixels (<see cref="AssetSpriteViews.ClampSize" />).</param>
    /// <param name="camera">The views (<see cref="AssetSpriteViews.ToCamera" />).</param>
    /// <param name="texturePaths">Texture sources of the person's choosing, or null or empty for the automatic ones.</param>
    /// <param name="cancellationToken">Cancel export and source retirement.</param>
    /// <returns>The files written, in view order.</returns>
    /// <exception cref="ArgumentException">The node is not a NIF from this session, or is a recovered runtime mesh.</exception>
    /// <exception cref="InvalidDataException">The model is unavailable, not a NIF, or has nothing the renderer draws.</exception>
    internal static Task<IReadOnlyList<string>> RenderAsync(AssetBrowseSession session, AssetNode node,
        string outputPath, int size, CameraConfig camera, IReadOnlyList<string>? texturePaths,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentException.ThrowIfNullOrEmpty(outputPath);
        ArgumentNullException.ThrowIfNull(camera);
        if (node.IsRecoveredRuntimeMesh)
            throw new ArgumentException("A mesh recovered from a memory dump has no NIF to draw.", nameof(node));

        var views = camera.ResolveViews(defaultAzimuth: DefaultAzimuth);
        return Task.Run(() => Render(session, node, outputPath, size, views, texturePaths, cancellationToken),
            cancellationToken);
    }

    /// <summary>The read, the reader and the views, off the window's thread.</summary>
    private static IReadOnlyList<string> Render(AssetBrowseSession session, AssetNode node, string outputPath,
        int size, (string Suffix, float Azimuth, float Elevation)[] views, IReadOnlyList<string>? texturePaths,
        CancellationToken cancellationToken)
    {
        var read = AssetNifPreviewSource.ReadModel(session, node, cancellationToken);
        AssetNifPreviewSource.RequireNifHeader(read.Data);
        using var browser = AssetNifPreviewSource.OpenReader(session, read, texturePaths, out _);
        var modelPath = AssetNifPreviewSource.ModelPath(session, read);
        var written = new List<string>(views.Length);
        foreach (var (suffix, azimuth, elevation) in views)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // A view with nothing to draw writes no file, as Model Tools skipped it.
            if (browser.RenderPng(read.Data, modelPath, size, azimuth, elevation) is not { } png)
                continue;
            var path = ViewPath(outputPath, suffix, views.Length);
            File.WriteAllBytes(path, png);
            written.Add(path);
        }

        if (written.Count == 0)
            throw new InvalidDataException("The model has nothing the sprite renderer draws.");
        DeleteMultiViewPlaceholder(outputPath, views.Length);
        return written;
    }

    /// <summary>
    ///     Deletes the chosen file once several views were written beside it under their own names; the save picker
    ///     created it, and none of the views is written to it.
    /// </summary>
    /// <param name="outputPath">The chosen file.</param>
    /// <param name="viewCount">How many views were drawn; one keeps the file, which holds that view.</param>
    internal static void DeleteMultiViewPlaceholder(string outputPath, int viewCount)
    {
        if (viewCount <= 1)
        {
            return;
        }

        try
        {
            if (new FileInfo(outputPath) is { Exists: true, Length: 0 })
            {
                File.Delete(outputPath);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup only; export already wrote the suffixed views.
        }
        catch (UnauthorizedAccessException)
        {
            // Best-effort cleanup only; export already wrote the suffixed views.
        }
    }
}
