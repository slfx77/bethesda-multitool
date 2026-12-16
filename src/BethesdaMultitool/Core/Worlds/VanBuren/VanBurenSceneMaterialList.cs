using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.VanBuren;

/// <summary>
///     The materials and images of one scene document, each made once. A light map is the material's occlusion texture
///     on the second texture coordinate: no role of a scene material is a light map, and the draw route reads the
///     stored bytes of this one.
/// </summary>
/// <param name="pictures">The pictures by number; null for one that does not read.</param>
/// <param name="names">Their names.</param>
internal sealed class VanBurenSceneMaterialList(IReadOnlyList<TopDownImage?> pictures, IReadOnlyList<string> names)
{
    private const int TextureSampler = 0;
    private const int LightMapSampler = 1;

    private readonly Dictionary<Key, int> _keys = [];
    private readonly List<int> _images = [];
    private readonly Dictionary<int, int> _imageOf = [];
    private readonly List<SceneMaterial> _materials = [];
    private readonly HashSet<int> _withAlpha = [];

    /// <summary>The materials so far.</summary>
    public IReadOnlyList<SceneMaterial> Materials => _materials;

    /// <summary>Every document's samplers: textures with mip maps, light maps without; both repeat.</summary>
    public static IReadOnlyList<SceneSampler> Samplers { get; } =
    [
        new(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat, SceneTextureFilter.LinearMipmapLinear,
            SceneTextureFilter.Linear),
        new(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat, SceneTextureFilter.Linear,
            SceneTextureFilter.Linear)
    ];

    /// <summary>The material of a surface.</summary>
    /// <param name="shader">Its shader's rule.</param>
    /// <param name="blended">Whether it is drawn in the blended pass.</param>
    /// <param name="twoSided">Whether both faces are drawn.</param>
    /// <param name="picture">Its texture's number, or -1 for none.</param>
    /// <param name="page">Its light map's number, or -1 for none.</param>
    /// <returns>The material's index.</returns>
    public int Add(in VanBurenShader shader, bool blended, bool twoSided, int picture, int page)
    {
        var mode = SceneAlphaMode.Opaque;
        if (blended) mode = SceneAlphaMode.Blend;
        else if (shader.AlphaTested) mode = SceneAlphaMode.Mask;

        var shading = new VanBurenLevelShading(shader.Scale,
            mode != SceneAlphaMode.Opaque && picture >= 0 && shader.Alpha != VanBurenAlphaSource.Vertex);
        var key = new Key(shading, mode, twoSided, picture, page);
        if (_keys.TryGetValue(key, out var index))
        {
            return index;
        }

        if (shading.TextureAlpha)
        {
            _withAlpha.Add(picture);
        }

        index = _materials.Count;
        _keys.Add(key, index);
        var name = (picture >= 0 ? names[picture] : "untextured") + (page >= 0 ? " + " + names[page] : string.Empty);
        _materials.Add(new SceneMaterial(name, Vector4.One,
            picture >= 0 ? new SceneTextureBinding(Image(picture), TextureSampler) : null, mode,
            VanBurenWorldTopView.AlphaCutoff, twoSided, unlit: false, shading.ToExtras())
        {
            LightingModel = SceneLightingModel.Lambert,
            MetallicFactor = 0f,
            RoughnessFactor = 1f,
            MaskEdge = mode == SceneAlphaMode.Mask ? SceneMaskEdge.Exact : SceneMaskEdge.Smoothed,
            OcclusionTexture = page >= 0
                ? new SceneTextureBinding(Image(page), LightMapSampler) { TextureCoordinateSet = 1 }
                : null
        });
        return index;
    }

    /// <summary>The images the materials use, as PNG; an alpha channel no material reads is left out.</summary>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>The images.</returns>
    public IReadOnlyList<SceneImage> Images(CancellationToken cancellationToken)
    {
        return [.. _images.AsParallel().AsOrdered().WithCancellation(cancellationToken).Select(Encode)];
    }

    private SceneImage Encode(int number)
    {
        var picture = pictures[number]!;
        if (_withAlpha.Contains(number))
        {
            return new SceneImage(names[number],
                TruecolorPngEncoder.Encode(picture.Width, picture.Height, picture.Rgba, true));
        }

        var rgba = picture.Rgba;
        var rgb = new byte[rgba.Length / 4 * 3];
        for (int from = 0, to = 0; from < rgba.Length; from += 4, to += 3)
        {
            rgba.Slice(from, 3).CopyTo(rgb.AsSpan(to));
        }

        return new SceneImage(names[number], TruecolorPngEncoder.Encode(picture.Width, picture.Height, rgb, false));
    }

    private int Image(int number)
    {
        if (!_imageOf.TryGetValue(number, out var index))
        {
            if (pictures[number] is null)
            {
                throw new ArgumentOutOfRangeException(nameof(number), number, string.Create(
                    CultureInfo.InvariantCulture, $"Picture {number} ({names[number]}) did not read."));
            }

            index = _images.Count;
            _images.Add(number);
            _imageOf.Add(number, index);
        }

        return index;
    }

    /// <summary>What sets one material apart from another.</summary>
    private readonly record struct Key(
        VanBurenLevelShading Shading,
        SceneAlphaMode Mode,
        bool TwoSided,
        int Picture,
        int Page);
}
