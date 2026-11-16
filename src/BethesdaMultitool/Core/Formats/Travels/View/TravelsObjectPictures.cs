using System.Globalization;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Formats.Travels.Dawnstar;
using BethesdaMultitool.Core.Formats.Travels.Stormhold;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using ImageMagick;

namespace BethesdaMultitool.Core.Formats.Travels.View;

/// <summary>
///     The object pictures of a Stormhold or Dawnstar install that one view draws: chests, monsters and people, decoded
///     to RGBA by name.
/// </summary>
/// <remarks>
///     <para>
///         <b>Where.</b> Dawnstar's pictures are members of <c>imgfiles.lmp</c> (the game's image loader reads the
///         lump), and only the lump's members are read, never a loose file of the same name, as the view pictures
///         (<see cref="TravelsPictureStore" />); a PNG is decoded by <see cref="PngImageDecoder" />. Stormhold's are loose
///         <c>.cus</c> files, parsed by <see cref="StormholdCusImage" /> and widened by <see cref="FromCus" />. Names
///         match exactly (ordinal). Only the pictures named are read, so a view that draws nothing needs none.
///     </para>
///     <para>
///         <b>Colors.</b> A <c>.cus</c> pixel is transparent when its index is the parser's transparent slot (the FIRST
///         palette slot equal to the key color, not always slot 0) or past the palette; every other pixel is opaque with
///         its 4-bit channels widened by 17 (TRAVELS-3D S6-slots-stormhold, "The .cus picture"; how the phone widens
///         them is not written, so the widening is this port's choice). Read from the games' classes with
///         <c>javap</c> as a behavior oracle; clean room: nothing is transliterated.
///     </para>
///     <para>
///         <b>Checks.</b> A missing picture and a file that does not read are refused (<see cref="InvalidDataException" />);
///         sizes are the files' own (the frame cuts divide them). Every picture is copied, so the mount is released when
///         <see cref="Read(TravelsViewGame, string, IEnumerable{string})" /> returns.
///     </para>
/// </remarks>
internal sealed class TravelsObjectPictures
{
    private readonly Dictionary<string, TravelsPicture> _pictures;

    /// <summary>Holds decoded pictures by name.</summary>
    /// <param name="pictures">The pictures, each name once.</param>
    /// <exception cref="ArgumentNullException">The list or a picture is null.</exception>
    /// <exception cref="ArgumentException">Two pictures share a name.</exception>
    public TravelsObjectPictures(IReadOnlyList<TravelsPicture> pictures)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        _pictures = new Dictionary<string, TravelsPicture>(pictures.Count, StringComparer.Ordinal);
        foreach (var picture in pictures)
        {
            ArgumentNullException.ThrowIfNull(picture);
            if (!_pictures.TryAdd(picture.Name, picture))
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                    $"Two object pictures are named {picture.Name}."), nameof(pictures));
            }
        }
    }

    /// <summary>A picture by name.</summary>
    /// <param name="name">The picture's file name.</param>
    /// <returns>The picture.</returns>
    /// <exception cref="KeyNotFoundException">No picture of that name was read.</exception>
    public TravelsPicture this[string name]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(name);
            if (_pictures.TryGetValue(name, out var picture))
            {
                return picture;
            }

            throw new KeyNotFoundException(string.Create(CultureInfo.InvariantCulture,
                $"No object picture named {name} was read."));
        }
    }

    /// <summary>The names of the pictures held.</summary>
    public IReadOnlyCollection<string> Names => _pictures.Keys;

    /// <summary>Mounts an install as Explore does and reads the named object pictures.</summary>
    /// <param name="game">The game.</param>
    /// <param name="root">The JAR's path, or the path of the directory it was unpacked into.</param>
    /// <param name="names">The pictures to read; a name given twice is read once.</param>
    /// <returns>The pictures.</returns>
    /// <exception cref="FileNotFoundException">Neither a file nor a directory exists at the path.</exception>
    /// <exception cref="InvalidDataException">A picture is missing or does not read.</exception>
    public static TravelsObjectPictures Read(TravelsViewGame game, string root, IEnumerable<string> names)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentNullException.ThrowIfNull(names);
        using var files = TravelsPictureStore.Mount(game, root);
        return Read(game, files, names);
    }

    /// <summary>Reads the named object pictures from a mounted install (see the type remarks).</summary>
    /// <param name="game">The game.</param>
    /// <param name="files">The mounted install.</param>
    /// <param name="names">The pictures to read; a name given twice is read once.</param>
    /// <returns>The pictures.</returns>
    /// <exception cref="InvalidDataException">A picture is missing or does not read.</exception>
    public static TravelsObjectPictures Read(TravelsViewGame game, IGameFileSystem files, IEnumerable<string> names)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(names);
        var wanted = names.Distinct(StringComparer.Ordinal).ToList();
        var pictures = new List<TravelsPicture>(wanted.Count);
        if (wanted.Count == 0)
        {
            return new TravelsObjectPictures(pictures);
        }

        DawnstarLumpArchive? lump = null;
        if (game.Game == BethesdaGame.Dawnstar)
        {
            var lumpBytes = files.TryReadAllBytes(TravelsPictureStore.DawnstarPictureLump)
                            ?? throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                                $"{game.Title} draws its objects from {wanted[0]}, which the install does not hold " +
                                $"(it has no {TravelsPictureStore.DawnstarPictureLump})."));
            lump = DawnstarLumpArchive.Parse(lumpBytes, TravelsPictureStore.DawnstarPictureLump);
        }

        foreach (var name in wanted)
        {
            if (lump is not null)
            {
                pictures.Add(DecodePng(name, Member(game, lump, name)));
                continue;
            }

            var bytes = files.TryReadAllBytes(name)
                        ?? throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                            $"{game.Title} draws its objects from {name}, which the install does not hold."));
            StormholdCusImage image;
            try
            {
                image = StormholdCusImage.Parse(bytes, name);
            }
            catch (InvalidDataException error)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"{name} does not read as a .cus picture: {error.Message}"));
            }

            pictures.Add(FromCus(image));
        }

        return new TravelsObjectPictures(pictures);
    }

    /// <summary>A <c>.cus</c> picture as RGBA (see the type remarks).</summary>
    /// <param name="image">The parsed picture.</param>
    /// <returns>The picture, named as the image.</returns>
    /// <exception cref="ArgumentNullException">The image is null.</exception>
    public static TravelsPicture FromCus(StormholdCusImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var indices = image.Bitmap.Indices;
        var rgba = new byte[image.Width * image.Height * 4];
        for (var pixel = 0; pixel < indices.Length; pixel++)
        {
            var index = indices[pixel];
            if ((image.TransparentIndex >= 0 && index == image.TransparentIndex) || index >= image.Palette444.Length)
            {
                continue;
            }

            var color = image.Palette444[index];
            var at = 4 * pixel;
            rgba[at] = (byte)(((color >> 8) & 0xF) * 17);
            rgba[at + 1] = (byte)(((color >> 4) & 0xF) * 17);
            rgba[at + 2] = (byte)((color & 0xF) * 17);
            rgba[at + 3] = 255;
        }

        return new TravelsPicture(image.Name, image.Width, image.Height, rgba);
    }

    /// <summary>One member of Dawnstar's picture lump.</summary>
    /// <exception cref="InvalidDataException">The lump has no member of that name.</exception>
    private static ReadOnlyMemory<byte> Member(TravelsViewGame game, DawnstarLumpArchive lump, string name)
    {
        if (!lump.TryGetEntry(name, out var entry))
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{game.Title} draws its objects from {name}, which the install does not hold " +
                $"({TravelsPictureStore.DawnstarPictureLump} has no member of that name)."));
        }

        return lump.Read(entry);
    }

    /// <summary>Decodes one PNG member.</summary>
    /// <exception cref="InvalidDataException">The bytes do not read as a PNG.</exception>
    private static TravelsPicture DecodePng(string name, ReadOnlyMemory<byte> bytes)
    {
        if (PngImageDecoder.ReadInfo(bytes.Span) is null)
        {
            throw NotAPng(name, "its signature or header is missing.");
        }

        try
        {
            var texture = PngImageDecoder.Decode(bytes.Span);
            return new TravelsPicture(name, texture.Width, texture.Height, texture.Pixels);
        }
        catch (InvalidDataException error)
        {
            throw NotAPng(name, error.Message);
        }
        catch (MagickException error)
        {
            throw NotAPng(name, error.Message);
        }
    }

    /// <summary>The refusal of a file that does not read as a PNG.</summary>
    private static InvalidDataException NotAPng(string name, string detail)
    {
        return new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
            $"{name} does not read as a PNG: {detail}"));
    }
}
