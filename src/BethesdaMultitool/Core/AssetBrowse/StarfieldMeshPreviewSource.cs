using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Starfield;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Caching;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Opens a Starfield external geometry file independently of the NIF that places and materials it.</summary>
internal static class StarfieldMeshPreviewSource
{
    internal const string MaterialNoteKey = "AssetPreview_StarfieldMeshGeometryOnly";

    /// <summary>Qualifies a directly opened source once, before the tree enumerates entries.</summary>
    internal static bool RecognizesSource(string sourcePath)
    {
        var archive = Path.GetExtension(sourcePath).Equals(".ba2", StringComparison.OrdinalIgnoreCase);
        var directory = archive ? Path.GetDirectoryName(sourcePath) : sourcePath;
        if (directory is not null)
        {
            var master = Path.Combine(directory, "Starfield.esm");
            if (File.Exists(master) && GameDetector.DetectFromFile(master).Game == BethesdaGame.Starfield)
                return true;
        }

        // Detached retail geometry archives can be browsed without the install's master.
        if (!archive) return false;
        var name = Path.GetFileNameWithoutExtension(sourcePath);
        return name.StartsWith("Starfield - ", StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith("ShatteredSpace - ", StringComparison.OrdinalIgnoreCase) ||
               (name.StartsWith("SFBGS", StringComparison.OrdinalIgnoreCase) && name.Length >= 15 &&
                name.AsSpan(5, 3).IndexOfAnyExcept("0123456789ABCDEFabcdef") < 0 &&
                name.AsSpan(8).StartsWith(" - Main", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The normalized virtual path inside the game's geometry directory.</summary>
    internal static bool IsGeometryPath(string path) =>
        path.StartsWith(@"geometries\", StringComparison.OrdinalIgnoreCase) &&
        path.EndsWith(".mesh", StringComparison.OrdinalIgnoreCase);

    internal static bool IsCandidate(AssetNode node) => node.Kind == AssetNodeKind.Model && IsGeometryPath(node.VirtualPath);

    internal static BethesdaViewerScene Load(AssetBrowseSession session, AssetNode node, CancellationToken token) =>
        CreateScene(node.Name, Read(session, node, token), token);

    internal static GameFileReadResult Read(AssetBrowseSession session, AssetNode node, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var root = node;
        while (root.Parent is not null) root = root.Parent;
        if (!IsCandidate(node) || !ReferenceEquals(root, session.Root))
            throw new ArgumentException("The selected file is not Starfield geometry in this source.", nameof(node));
        var read = session.FileSystem.TryReadAllBytesBounded(node.VirtualPath, StarfieldMeshModelReader.MaximumSourceBytes);
        token.ThrowIfCancellationRequested();
        return read ?? throw new InvalidDataException("The geometry is unavailable or exceeds the 16 MiB read budget.");
    }

    internal static BethesdaViewerScene CreateScene(string name, GameFileReadResult read, CancellationToken token)
    {
        var mesh = StarfieldMeshModelReader.DecodeGeometry(read.Data, token, out _);
        var positions = mesh.Positions;
        var minimum = new Vector3(float.PositiveInfinity);
        var maximum = new Vector3(float.NegativeInfinity);
        for (var i = 0; i < positions.Length; i += 3)
        {
            var point = new Vector3(positions[i], positions[i + 1], positions[i + 2]);
            minimum = Vector3.Min(minimum, point);
            maximum = Vector3.Max(maximum, point);
        }
        var bounds = new BethesdaViewerBounds(minimum, maximum);
        if (!bounds.IsFinite) throw new InvalidDataException("The mesh has non-finite geometry bounds.");
        var scene = new BethesdaViewerScene(name, BethesdaViewerScenePurpose.StandaloneGeometry, bounds, BethesdaGame.Starfield);
        scene.MeshParts.Add(new BethesdaViewerMeshPart
        {
            Name = name,
            NodeIndex = 0,
            Submesh = new RenderableSubmesh
            {
                ShapeName = name,
                Positions = positions,
                Triangles = mesh.Triangles,
                Normals = mesh.Normals ?? NifGeometryTransformUtils.RecomputeSmoothNormals(positions, mesh.Triangles),
                MaterialDiffuse = (1f, 1f, 1f)
            }
        });
        token.ThrowIfCancellationRequested();
        return scene;
    }

    /// <summary>Only the selected geometry can affect these pixels. No NIF, skeleton or textures are resolved.</summary>
    internal static ThumbnailCacheKey? TileKey(AssetBrowseSession session, AssetNode node, GameFileReadResult read,
        int pixels, double scale, Guid code) =>
        PersistentThumbnailKey.TryCreate("bmt-starfield-geometry/v1;primary-lod;neutral-white;" +
            $"{BethesdaViewerPreviewLightPolicy.ModelRigToken};code={code:N}",
            session.SourcePath, node.VirtualPath, read, pixels, scale, StarfieldMeshModelReader.MaximumSourceBytes);
}
