using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     The lists of one zone's <c>ModelDocument</c> while it is built: nodes, meshes, materials, and the images and samplers
///     the render world and the placed objects share (an image per raster name, a sampler per distinct value).
/// </summary>
internal sealed class OblivionPspModelContent
{
    private readonly Dictionary<string, int> _images = new(StringComparer.Ordinal);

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

        var levels = texture.SampledLevels.Skip(1)
            .Select(static level => new SceneImageMipLevel(level.Width, level.Height,
                PngWriter.EncodeRgba(level.Pixels, level.Width, level.Height)))
            .ToArray();
        index = Images.Count;
        Images.Add(new SceneImage(texture.Name, PngWriter.EncodeRgba(texture.Rgba, texture.Width, texture.Height),
            mipLevels: levels));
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
