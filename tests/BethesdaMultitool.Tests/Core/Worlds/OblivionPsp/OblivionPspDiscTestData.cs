using System.Globalization;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     Synthetic Oblivion PSP UMD images, and the comparisons that hold what an image yields to what its tree yields.
/// </summary>
/// <remarks>
///     <para>
///         <see cref="CreateInstall" /> is the world adapter's synthetic tree
///         (<see cref="OblivionPspWorldTestData.CreateInstall" />) plus the boot executable the install markers require
///         (<see cref="BootPath" />), so the classic locator names the tree and the disc probe names its image.
///         <see cref="CreateDisc" /> writes every file of a tree, byte for byte, into an ISO 9660 image
///         (<see cref="BosLevelSceneDiscFixture" />) alone in its own temporary directory, so no install surrounds the
///         image.
///     </para>
///     <para>
///         The comparisons hold everything equal but what names the install: the catalog's root group is the install's
///         own name (the tree's directory, the image's file), and a model's source identity names the pack where it is
///         read (the tree's file, or the image's path followed by the pack's path inside it).
///     </para>
/// </remarks>
internal static class OblivionPspDiscTestData
{
    /// <summary>The boot executable the install markers require (either it or <c>BOOT.BIN</c>).</summary>
    public const string BootPath = "PSP_GAME/SYSDIR/EBOOT.BIN";

    /// <summary>The synthetic tree with its boot executable.</summary>
    /// <returns>The tree, which the caller disposes.</returns>
    public static OblivionPspWorldTestData.Install CreateInstall()
    {
        var install = OblivionPspWorldTestData.CreateInstall();
        install.Write(BootPath, [0x7F, (byte)'E', (byte)'L', (byte)'F']);
        return install;
    }

    /// <summary>Writes every file under <paramref name="root" /> into an image (see the type remarks).</summary>
    /// <param name="root">The tree.</param>
    /// <param name="name">The image's file name.</param>
    /// <returns>The image, which the caller disposes.</returns>
    public static Disc CreateDisc(string root, string name = "umd.iso")
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            files[Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/')] = File.ReadAllBytes(path);
        }

        return Disc.Write(name, BosLevelSceneDiscFixture.Build(files));
    }

    /// <summary>
    ///     The pack's path inside an image as the readers name it: the image's full path followed by
    ///     <c>PSP_GAME/USRDIR/GR.ARC</c> in the host's separators.
    /// </summary>
    /// <param name="image">The image.</param>
    /// <returns>The path.</returns>
    public static string PackInImage(string image)
    {
        var separator = Path.DirectorySeparatorChar;
        return Path.GetFullPath(image) + separator + "PSP_GAME" + separator + "USRDIR" + separator + "GR.ARC";
    }

    /// <summary>
    ///     The two catalogs are equal: generation, every group (but the root group's label, the install's name, which is
    ///     <paramref name="imageLabel" /> for the image) and every entry, field by field.
    /// </summary>
    /// <param name="tree">The tree's catalog.</param>
    /// <param name="image">The image's catalog.</param>
    /// <param name="imageLabel">The image's file name.</param>
    public static void AssertSameCatalog(WorldCatalog tree, WorldCatalog image, string imageLabel)
    {
        Assert.Equal(tree.SourceGeneration, image.SourceGeneration);
        Assert.Equal(tree.Groups.Select(static group => (group.Id, group.ParentId)),
            image.Groups.Select(static group => (group.Id, group.ParentId)));
        Assert.Equal(
            tree.Groups.Where(static group => group.Id != OblivionPspWorldIds.BuildGroup)
                .Select(static group => (group.Label, group.LabelResourceKey)),
            image.Groups.Where(static group => group.Id != OblivionPspWorldIds.BuildGroup)
                .Select(static group => (group.Label, group.LabelResourceKey)));
        Assert.True(image.TryGetGroup(OblivionPspWorldIds.BuildGroup, out var root));
        Assert.Equal(imageLabel, root.Label);
        Assert.Equal(tree.Entries.Count, image.Entries.Count);
        for (var index = 0; index < tree.Entries.Count; index++)
        {
            var expected = tree.Entries[index];
            var actual = image.Entries[index];
            Assert.Equal(
                (expected.Id, expected.Label, expected.Kind, expected.GroupId, expected.Capabilities,
                    expected.SourceGeneration, expected.ParentId, expected.Detail, expected.UnavailableReason,
                    expected.ContentCount, expected.GridCell, expected.DefaultFrame),
                (actual.Id, actual.Label, actual.Kind, actual.GroupId, actual.Capabilities, actual.SourceGeneration,
                    actual.ParentId, actual.Detail, actual.UnavailableReason, actual.ContentCount, actual.GridCell,
                    actual.DefaultFrame));
            Assert.Equal(expected.Coordinates is null, actual.Coordinates is null);
            if (expected.Coordinates is { } frame)
            {
                Assert.True(frame.HasSameFrame(actual.Coordinates!), expected.Id);
            }
        }
    }

    /// <summary>
    ///     The two maps are equal: the picture pixel for pixel, its rectangle and scale, the frame, and every layer's
    ///     markers.
    /// </summary>
    /// <param name="tree">The tree's map.</param>
    /// <param name="image">The image's map.</param>
    public static void AssertSameMap(OblivionPspWorldMapResult tree, OblivionPspWorldMapResult image)
    {
        Assert.Equal((tree.Picture.Image.Width, tree.Picture.Image.Height, tree.Picture.Bounds,
                tree.Picture.PixelsPerUnit, tree.Picture.CoveredPixels),
            (image.Picture.Image.Width, image.Picture.Image.Height, image.Picture.Bounds, image.Picture.PixelsPerUnit,
                image.Picture.CoveredPixels));
        Assert.True(tree.Picture.Image.Pixels.Span.SequenceEqual(image.Picture.Image.Pixels.Span));
        Assert.True(tree.Document.Coordinates.HasSameFrame(image.Document.Coordinates));
        Assert.Equal(tree.Document.Layers.Select(static layer => layer.Id),
            image.Document.Layers.Select(static layer => layer.Id));
        for (var index = 0; index < tree.Document.Layers.Count; index++)
        {
            Assert.Equal(
                tree.Document.Layers[index].Markers.Select(static marker =>
                    (marker.Id, marker.Position, marker.Label, marker.CategoryIndex, marker.Heading)),
                image.Document.Layers[index].Markers.Select(static marker =>
                    (marker.Id, marker.Position, marker.Label, marker.CategoryIndex, marker.Heading)));
        }
    }

    /// <summary>
    ///     The two models are equal: format and name, every primitive's vertices, indices and material, every material,
    ///     every image's mip levels byte for byte, and every diagnostic. The source identities differ by design (see the
    ///     type remarks) and are not compared here.
    /// </summary>
    /// <param name="tree">The tree's model.</param>
    /// <param name="image">The image's model.</param>
    public static void AssertSameModel(ModelDocument tree, ModelDocument image)
    {
        Assert.Equal((tree.SourceFormat, tree.Name), (image.SourceFormat, image.Name));
        Assert.Equal(tree.Meshes.Count, image.Meshes.Count);
        for (var mesh = 0; mesh < tree.Meshes.Count; mesh++)
        {
            var expected = tree.Meshes[mesh].Primitives;
            var actual = image.Meshes[mesh].Primitives;
            Assert.Equal(expected.Count, actual.Count);
            for (var index = 0; index < expected.Count; index++)
            {
                Assert.Equal((expected[index].Name, expected[index].MaterialIndex),
                    (actual[index].Name, actual[index].MaterialIndex));
                Assert.Equal(expected[index].Vertices, actual[index].Vertices);
                Assert.Equal(expected[index].Indices, actual[index].Indices);
            }
        }

        Assert.Equal(
            tree.Materials.Select(static material => (material.Name, material.BaseColor, material.Texture,
                material.AlphaMode, material.AlphaCutoff, material.DoubleSided, material.Unlit)),
            image.Materials.Select(static material => (material.Name, material.BaseColor, material.Texture,
                material.AlphaMode, material.AlphaCutoff, material.DoubleSided, material.Unlit)));
        Assert.Equal(tree.Images.Count, image.Images.Count);
        for (var index = 0; index < tree.Images.Count; index++)
        {
            Assert.Equal(tree.Images[index].Name, image.Images[index].Name);
            Assert.Equal(
                tree.Images[index].MipLevels.Select(static level => (level.Width, level.Height, level.CopyContent())),
                image.Images[index].MipLevels.Select(static level => (level.Width, level.Height, level.CopyContent())),
                MipComparer.Instance);
        }

        var strings = SharedStrings.Create(CultureInfo.InvariantCulture);
        Assert.Equal(tree.Diagnostics.Select(diagnostic => (diagnostic.Code, diagnostic.Message.Resolve(strings))),
            image.Diagnostics.Select(diagnostic => (diagnostic.Code, diagnostic.Message.Resolve(strings))));
    }

    /// <summary>A temporary directory holding one image, deleted on disposal.</summary>
    internal sealed class Disc : IDisposable
    {
        private Disc(string directory, string image)
        {
            Directory = directory;
            Image = image;
        }

        /// <summary>The directory holding the image and nothing else.</summary>
        public string Directory { get; }

        /// <summary>The image.</summary>
        public string Image { get; }

        /// <summary>Writes an image into a new temporary directory.</summary>
        /// <param name="name">The image's file name.</param>
        /// <param name="bytes">The image.</param>
        /// <returns>The image, which the caller disposes.</returns>
        public static Disc Write(string name, byte[] bytes)
        {
            var directory = Path.Combine(Path.GetTempPath(), "bmt-oblivion-psp-disc-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(directory);
            var image = Path.Combine(directory, name);
            File.WriteAllBytes(image, bytes);
            return new Disc(directory, image);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            try
            {
                System.IO.Directory.Delete(Directory, recursive: true);
            }
            catch (IOException)
            {
                // Temp cleanup only.
            }
            catch (UnauthorizedAccessException)
            {
                // Temp cleanup only.
            }
        }
    }

    /// <summary>Mip levels compared by size and content.</summary>
    private sealed class MipComparer : IEqualityComparer<(int Width, int Height, byte[] Content)>
    {
        public static readonly MipComparer Instance = new();

        public bool Equals((int Width, int Height, byte[] Content) x, (int Width, int Height, byte[] Content) y)
        {
            return x.Width == y.Width && x.Height == y.Height && x.Content.AsSpan().SequenceEqual(y.Content);
        }

        public int GetHashCode((int Width, int Height, byte[] Content) obj)
        {
            return HashCode.Combine(obj.Width, obj.Height, obj.Content.Length);
        }
    }
}
