using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     The lists of one zone's <c>ModelDocument</c> while it is built: nodes, meshes, materials, and the images and samplers
///     the render world and the placed objects share (an image per raster name, a sampler per distinct value).
/// </summary>
/// <remarks>
///     A document built for one zone part (<see cref="OblivionPspZoneModelParts" />) takes its images from the zone's table
///     (<see cref="OblivionPspZoneImages" />), so a raster is encoded once for all the zone's parts and every part that binds
///     it holds the same <see cref="SceneImage" /> object; each document still indexes its own images (one index per name).
/// </remarks>
/// <param name="images">The zone's image table, or null to encode this document's images itself.</param>
/// <param name="playMatFx">Whether the native Maps scene can draw independently animated MatFX passes.</param>
internal sealed class OblivionPspModelContent(OblivionPspZoneImages? images = null, bool playMatFx = false)
{
    private readonly Dictionary<string, int> _images = new(StringComparer.Ordinal);
    private readonly OblivionPspZoneImages _table = images ?? new OblivionPspZoneImages();

    /// <summary>Maps plays the live passes. Whole-zone and archive-member exports retain the baked first primary sample.</summary>
    public bool PlayMatFx { get; } = playMatFx;

    /// <summary>The nodes, in index order.</summary>
    public List<SceneNode> Nodes { get; } = [];

    /// <summary>The meshes, in index order.</summary>
    public List<SceneMesh> Meshes { get; } = [];

    /// <summary>The materials, in index order.</summary>
    public List<SceneMaterial> Materials { get; } = [];

    /// <summary>The images, in index order.</summary>
    public List<SceneImage> Images { get; } = [];

    /// <summary>The samplers, in index order.</summary>
    public List<SceneSampler> Samplers { get; } = [];

    /// <summary>The skins, in index order.</summary>
    public List<SceneSkin> Skins { get; } = [];

    /// <summary>Material animations with indices into this document's material list.</summary>
    public List<SceneAnimation> Animations { get; } = [];

    /// <summary>A texture's image index, added on first use: the base level, the lower sampled levels as mips.</summary>
    /// <param name="texture">The texture.</param>
    /// <returns>The image index.</returns>
    public int Image(OblivionPspDecodedTexture texture)
    {
        ArgumentNullException.ThrowIfNull(texture);
        if (_images.TryGetValue(texture.Name, out var index))
        {
            return index;
        }

        index = Images.Count;
        Images.Add(_table.Get(texture));
        _images.Add(texture.Name, index);
        return index;
    }

    /// <summary>The index of a sampler, added on first use.</summary>
    /// <param name="sampler">The sampler.</param>
    /// <returns>The sampler index.</returns>
    public int Sampler(SceneSampler sampler)
    {
        var index = Samplers.IndexOf(sampler);
        if (index >= 0)
        {
            return index;
        }

        Samplers.Add(sampler);
        return Samplers.Count - 1;
    }
}

/// <summary>
///     One zone's encoded images by raster name: the PNG encoding of a decoded texture (its base level and its lower sampled
///     levels as mips) done once, shared by every document of the zone that binds the raster.
/// </summary>
internal sealed class OblivionPspZoneImages
{
    private readonly Dictionary<string, SceneImage> _images = new(StringComparer.Ordinal);

    /// <summary>The image of a texture, encoded on first use.</summary>
    /// <param name="texture">The texture.</param>
    /// <returns>The image.</returns>
    public SceneImage Get(OblivionPspDecodedTexture texture)
    {
        ArgumentNullException.ThrowIfNull(texture);
        if (_images.TryGetValue(texture.Name, out var image))
        {
            return image;
        }

        var levels = texture.SampledLevels.Skip(1)
            .Select(static level => new SceneImageMipLevel(level.Width, level.Height,
                PngWriter.EncodeRgba(level.Pixels, level.Width, level.Height)))
            .ToArray();
        image = new SceneImage(texture.Name, PngWriter.EncodeRgba(texture.Rgba, texture.Width, texture.Height),
            mipLevels: levels);
        _images.Add(texture.Name, image);
        return image;
    }
}
