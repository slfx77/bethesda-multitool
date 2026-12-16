using System.Globalization;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>One picture a model names, decoded.</summary>
/// <param name="Name">Its name in <c>resource.rht</c>.</param>
/// <param name="Texture">Its pixels, the top row first.</param>
internal sealed record VanBurenModelPicture(string Name, DecodedTexture Texture);

/// <summary>The pictures of one model: each name is read once, and each variant a group needs is made once.</summary>
/// <param name="index">What finds the pictures, or null where no <c>resource.rht</c> was found.</param>
internal sealed class VanBurenModelPictures(VanBurenModelTextures? index)
{
    /// <summary>The virtual path prefix of a variant.</summary>
    public const string PathPrefix = "vanburen/";

    /// <summary>The note of a model whose archive has no <c>resource.rht</c>, or that lies outside one.</summary>
    public const string NoIndexNote =
        "untextured: resource.rht, which says where a model's textures are, was not found for this file";

    private readonly Dictionary<string, VanBurenModelPicture?> _byName = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _notes = [];

    /// <summary>The variants made, by virtual path.</summary>
    public Dictionary<string, DecodedTexture> Used { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Which picture was used and where it lies, or why there is none; each said once.</summary>
    public IReadOnlyList<string> Notes => _notes;

    /// <summary>The picture a group names, or null with a note that says why there is none.</summary>
    /// <param name="group">The group.</param>
    /// <param name="shader">Its shader's rule; one that samples no texture asks for none.</param>
    public VanBurenModelPicture? Find(VanBurenB3DGroup group, in VanBurenShader shader)
    {
        ArgumentNullException.ThrowIfNull(group);
        if (!shader.Textured || group.Textures.Count == 0)
        {
            return null;
        }

        var reference = group.Textures[0];
        if (!_byName.TryGetValue(reference, out var picture))
        {
            picture = Read(reference);
            _byName[reference] = picture;
        }

        return picture;
    }

    /// <summary>
    ///     The virtual path of a picture as a surface binds it: its colors multiplied by the surface's gain, its alpha
    ///     kept only where the surface reads it.
    /// </summary>
    /// <param name="picture">The picture.</param>
    /// <param name="surface">The surface.</param>
    public string Use(VanBurenModelPicture picture, in VanBurenModelSurface surface)
    {
        ArgumentNullException.ThrowIfNull(picture);
        var kept = surface.ReadsTextureAlpha ? "a" : string.Empty;
        var path = string.Create(CultureInfo.InvariantCulture,
            $"{PathPrefix}{picture.Name}@{surface.TextureGain:0.####}{kept}");
        if (!Used.ContainsKey(path))
        {
            Used[path] = Variant(picture.Texture, surface.TextureGain, surface.ReadsTextureAlpha);
        }

        return path;
    }

    /// <summary>Adds a note once.</summary>
    /// <param name="note">The note.</param>
    public void Note(string note)
    {
        if (!_notes.Contains(note))
        {
            _notes.Add(note);
        }
    }

    private VanBurenModelPicture? Read(string reference)
    {
        if (index is null)
        {
            Note(NoIndexNote);
            return null;
        }

        var name = Path.ChangeExtension(reference, null);
        if (index.Find(reference) is not { } entry)
        {
            Note($"untextured: the model names texture {name}, which this build does not hold");
            return null;
        }

        try
        {
            var bytes = index.Read(entry);
            var extension = VanBurenPicture.ExtensionOf(bytes, bytes.Length)
                            ?? throw new InvalidDataException("it is no TGA or BMP");
            var texture = StandardImageDecoder.Decode(bytes, entry.Name + extension);
            Note($"texture {entry.Name}{extension} of {entry.Group}.grp");
            return new VanBurenModelPicture(entry.Name, texture);
        }
        catch (Exception failure) when (failure is IOException or InvalidDataException
                                            or UnauthorizedAccessException)
        {
            Note($"untextured: texture {name} of {entry.Group}.grp cannot be read: {failure.Message}");
            return null;
        }
    }

    private static DecodedTexture Variant(DecodedTexture texture, float gain, bool alpha)
    {
        var pixels = (byte[])texture.Pixels.Clone();
        for (var at = 0; at < pixels.Length; at += 4)
        {
            for (var channel = 0; channel < 3; channel++)
            {
                pixels[at + channel] = VanBurenModelSurface.ToByte(pixels[at + channel] / 255f * gain);
            }

            if (!alpha)
            {
                pixels[at + 3] = byte.MaxValue;
            }
        }

        return DecodedTexture.FromBaseLevel(pixels, texture.Width, texture.Height);
    }
}
