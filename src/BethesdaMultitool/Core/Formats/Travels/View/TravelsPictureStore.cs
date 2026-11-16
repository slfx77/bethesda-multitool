using System.Globalization;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Formats.Travels.Dawnstar;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using ImageMagick;

namespace BethesdaMultitool.Core.Formats.Travels.View;

/// <summary>
///     Reads the view pictures of a Stormhold or Dawnstar install: the MIDlet JAR itself or the directory it was
///     unpacked into.
/// </summary>
/// <remarks>
///     <para>
///         <b>Where.</b> Stormhold's two pictures lie loose in the JAR (or folder). Dawnstar's five are members of
///         <c>imgfiles.lmp</c>, and only the lump's members are read, never a loose file of the same name: the measured
///         pictures are the lump's, and a loose copy of a lump name can be another file. A JAR mounts the lump as one
///         file and a folder serves the loose <c>imgfiles.lmp</c>, so both forms read the same bytes (Inferred from the
///         mounts). Member names match exactly (ordinal), as the game's own lookup.
///     </para>
///     <para>
///         <b>Checks.</b> A missing picture, a file that is no PNG and a picture of another size are refused
///         (<see cref="InvalidDataException" />), the size from the PNG header before any decode; the decoded pictures
///         then pass the checks of <see cref="TravelsViewPictures" />. Every picture is copied, so the mount is released
///         when <see cref="Read(TravelsViewGame, string)" /> returns.
///     </para>
///     <para>
///         <b>Bytes.</b> Every multi-byte field of these games is BIG-endian (Java <c>DataInputStream</c>), but no field
///         is read here: the PNG decoder and the lump reader read their own.
///     </para>
/// </remarks>
internal static class TravelsPictureStore
{
    /// <summary>The lump that holds Dawnstar's pictures.</summary>
    public const string DawnstarPictureLump = "imgfiles.lmp";

    /// <summary>Mounts an install as Explore does and reads its view pictures.</summary>
    /// <param name="game">The game.</param>
    /// <param name="root">The JAR's path, or the path of the directory it was unpacked into.</param>
    /// <returns>The pictures.</returns>
    /// <exception cref="FileNotFoundException">Neither a file nor a directory exists at the path.</exception>
    /// <exception cref="InvalidDataException">A picture is missing, no PNG, or not the game's.</exception>
    public static TravelsViewPictures Read(TravelsViewGame game, string root)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        using var files = Mount(game, root);
        return Read(game, files);
    }

    /// <summary>Reads the view pictures from a mounted install (see the type remarks).</summary>
    /// <param name="game">The game.</param>
    /// <param name="files">The mounted install.</param>
    /// <returns>The pictures.</returns>
    /// <exception cref="InvalidDataException">A picture is missing, no PNG, or not the game's.</exception>
    public static TravelsViewPictures Read(TravelsViewGame game, IGameFileSystem files)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(files);
        DawnstarLumpArchive? lump = null;
        if (game.Game == BethesdaGame.Dawnstar)
        {
            var lumpBytes = files.TryReadAllBytes(DawnstarPictureLump)
                            ?? throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                                $"{game.Title} draws its view from {game.Pictures[0].Name}, which the install does " +
                                $"not hold (it has no {DawnstarPictureLump})."));
            lump = DawnstarLumpArchive.Parse(lumpBytes, DawnstarPictureLump);
        }

        var pictures = new List<TravelsPicture>(game.Pictures.Length);
        foreach (var spec in game.Pictures)
        {
            var bytes = ReadBytes(game, files, lump, spec.Name);
            if (PngImageDecoder.ReadInfo(bytes.Span) is not { } info)
            {
                throw NotAPng(spec.Name, "its signature or header is missing.");
            }

            if (info.Width != spec.Width || info.Height != spec.Height)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"{spec.Name} is {info.Width} x {info.Height} pixels; {game.Title} draws its view from a " +
                    $"{spec.Width} x {spec.Height} picture."));
            }

            try
            {
                var texture = PngImageDecoder.Decode(bytes.Span);
                pictures.Add(new TravelsPicture(spec.Name, texture.Width, texture.Height, texture.Pixels));
            }
            catch (InvalidDataException error)
            {
                throw NotAPng(spec.Name, error.Message);
            }
            catch (MagickException error)
            {
                throw NotAPng(spec.Name, error.Message);
            }
        }

        return new TravelsViewPictures(game, pictures);
    }

    /// <summary>Mounts a JAR or a directory as Explore does (the rule of the world adapter's install reader).</summary>
    /// <param name="game">The game.</param>
    /// <param name="root">The JAR's path, or the path of the directory it was unpacked into.</param>
    /// <returns>The mount, which the caller disposes.</returns>
    /// <exception cref="FileNotFoundException">Neither a file nor a directory exists at the path.</exception>
    internal static IGameFileSystem Mount(TravelsViewGame game, string root)
    {
        if (File.Exists(root))
        {
            return GameFileSystem.OpenArchive(root);
        }

        if (Directory.Exists(root))
        {
            return GameFileSystem.OpenGameRoot(GameProfiles.For(game.Game), root);
        }

        throw new FileNotFoundException("The " + game.Title + " install (a JAR or the directory it was unpacked " +
                                        "into) does not exist: " + root, root);
    }

    /// <summary>One picture's file bytes: Dawnstar's lump member, or Stormhold's loose file.</summary>
    /// <param name="game">The game.</param>
    /// <param name="files">The mounted install.</param>
    /// <param name="lump">Dawnstar's picture lump, or null for Stormhold.</param>
    /// <param name="name">The picture's name.</param>
    /// <returns>The bytes.</returns>
    /// <exception cref="InvalidDataException">The install does not hold the picture.</exception>
    private static ReadOnlyMemory<byte> ReadBytes(TravelsViewGame game, IGameFileSystem files,
        DawnstarLumpArchive? lump, string name)
    {
        if (lump is not null)
        {
            if (!lump.TryGetEntry(name, out var entry))
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"{game.Title} draws its view from {name}, which the install does not hold " +
                    $"({DawnstarPictureLump} has no member of that name)."));
            }

            return lump.Read(entry);
        }

        return files.TryReadAllBytes(name)
               ?? throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                   $"{game.Title} draws its view from {name}, which the install does not hold."));
    }

    /// <summary>The refusal of a file that does not read as a PNG.</summary>
    /// <param name="name">The picture's name.</param>
    /// <param name="detail">Why, a sentence.</param>
    /// <returns>The exception.</returns>
    private static InvalidDataException NotAPng(string name, string detail)
    {
        return new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
            $"{name} does not read as a PNG: {detail}"));
    }
}
