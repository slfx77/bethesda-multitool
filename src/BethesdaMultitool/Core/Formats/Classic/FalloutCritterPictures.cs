using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     Reads the first frame of each selected critter's prototype art through one install mount, in the view in
///     which the critter faces the viewer; and, for the actor view, the critter's animations
///     (<see cref="ReadClips" />) and their sprites (<see cref="ReadSprites" />) through the same mount.
/// </summary>
internal sealed class FalloutCritterPictures(BethesdaGame game, string root) : IDisposable
{
    private readonly object _drawGate = new();
    private LayeredGameFileSystem? _files;
    private FalloutMapArt? _art;
    private int _users = 1;
    private int _retired;

    /// <summary>Takes ownership of the mount that supplied this batch's prototype list.</summary>
    internal FalloutCritterPictures(BethesdaGame game, string root, LayeredGameFileSystem ownedFiles)
        : this(game, root)
    {
        _files = ownedFiles ?? throw new ArgumentNullException(nameof(ownedFiles));
    }

    internal ClassicActorPictureSet Draw(string key, CancellationToken token)
    {
        Interlocked.Increment(ref _users);
        try
        {
            token.ThrowIfCancellationRequested();
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _retired) != 0, this);
            if (!FalloutCritterActors.TryReadArtId(key, out var fid) || FalloutArtId.Type(fid) != FalloutArtId.CritterType)
                throw new ArgumentException("Expected a critter art ID.", nameof(key));

            lock (_drawGate)
            {
                token.ThrowIfCancellationRequested();
                var files = _files ??= GameFileSystem.OpenGameRoot(GameProfiles.For(game), root);
                _art ??= new FalloutMapArt(path => files.TryReadAllBytesBounded(path, 64L * 1024 * 1024)?.Data,
                    retainSprites: false);
                token.ThrowIfCancellationRequested();
                // A prototype's art id carries no rotation field, and direction 0 is the north-east view: the critter's
                // back. The portrait shows the south-east view, in which it faces the viewer, from the ids the game
                // composes for that direction (FalloutArtId.ArtIdsFacing): a standing critter's whole .frm, of which that
                // direction is drawn; only the b series, which CRITTER.DAT splits, asks for a .fr2 first.
                var direction = FalloutArtId.Direction(fid) ?? FalloutArtId.SouthEast;
                uint[] views = FalloutArtId.Rotation(fid) == 0 ? FalloutArtId.ArtIdsFacing(fid, direction) : [fid];
                FalloutFrmFile? sprite = null;
                foreach (var view in views)
                {
                    sprite = _art.Sprite(view);
                    if (sprite is not null) break;
                }

                if (sprite is null) return Missing($"No readable sprite for {key}.");

                token.ThrowIfCancellationRequested();
                if (direction >= sprite.Directions.Count) return Missing($"Invalid sprite direction {direction}.");
                var bitmap = sprite.Directions[direction].Frames[0].Bitmap;
                if (bitmap.Width == 0 || bitmap.Height == 0) return Missing($"{sprite.Name} has an empty first frame.");
                if ((long)bitmap.Width * bitmap.Height > AssetImagePreviewSource.MaximumFramePixels)
                    return Missing($"{sprite.Name} exceeds the picture preview limit.");
                var image = bitmap.ToDecodedTexture(_art.Palette);
                token.ThrowIfCancellationRequested();
                var member = Path.GetFileName(sprite.Name);
                var frame = new ClassicActorFrame("portrait", member, image.Pixels, image.Width, image.Height, 0, null);
                return new ClassicActorPictureSet([frame], member, "drawn");
            }
        }
        catch (Exception failure) when (failure is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return Missing(failure.Message);
        }
        finally
        {
            Release();
        }
    }

    /// <summary>
    ///     Every animation of a critter that this install holds art for (<see cref="FalloutCritterClipCatalog" />), read
    ///     through this mount; empty when the install has no critter list.
    /// </summary>
    /// <param name="key">The critter's art id as its actor's picture key (<c>0x01000002</c>).</param>
    /// <param name="token">Checked before the mount is opened and once per animation code.</param>
    /// <returns>The clips.</returns>
    /// <exception cref="ArgumentException">The key is not a critter art id.</exception>
    /// <exception cref="ObjectDisposedException">The reader was disposed.</exception>
    /// <exception cref="InvalidDataException">The install's COLOR.PAL does not read.</exception>
    internal IReadOnlyList<FalloutCritterClip> ReadClips(string key, CancellationToken token)
    {
        var fid = CritterArtId(key);
        return WithArt<IReadOnlyList<FalloutCritterClip>>((files, art) =>
            art.List(FalloutArtId.CritterType) is { } list
                ? FalloutCritterClipCatalog.Build(fid, list.Names, files.Exists, token)
                : [], token);
    }

    /// <summary>The game palette and the sprite each art id names (null when absent or unparsable).</summary>
    /// <param name="artIds">The art ids, rotation fields included; repeats are read once.</param>
    /// <param name="token">Checked before each read.</param>
    /// <returns>The palette and the sprites by art id.</returns>
    /// <exception cref="ObjectDisposedException">The reader was disposed.</exception>
    /// <exception cref="InvalidDataException">The install's COLOR.PAL does not read.</exception>
    internal (Palette Palette, IReadOnlyDictionary<uint, FalloutFrmFile?> Sprites) ReadSprites(IEnumerable<uint> artIds,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(artIds);
        return WithArt<(Palette, IReadOnlyDictionary<uint, FalloutFrmFile?>)>((_, art) =>
        {
            var sprites = new Dictionary<uint, FalloutFrmFile?>();
            foreach (var id in artIds.Distinct())
            {
                token.ThrowIfCancellationRequested();
                sprites[id] = art.Sprite(id);
            }

            return (art.Palette, sprites);
        }, token);
    }

    private static uint CritterArtId(string key) =>
        FalloutCritterActors.TryReadArtId(key, out var fid) && FalloutArtId.Type(fid) == FalloutArtId.CritterType
            ? fid
            : throw new ArgumentException("Expected a critter art ID.", nameof(key));

    /// <summary>Runs a read under the draw gate with the mount and art cache, holding a user reference.</summary>
    private T WithArt<T>(Func<LayeredGameFileSystem, FalloutMapArt, T> read, CancellationToken token)
    {
        Interlocked.Increment(ref _users);
        try
        {
            token.ThrowIfCancellationRequested();
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _retired) != 0, this);
            lock (_drawGate)
            {
                token.ThrowIfCancellationRequested();
                var files = _files ??= GameFileSystem.OpenGameRoot(GameProfiles.For(game), root);
                var art = _art ??= new FalloutMapArt(path => files.TryReadAllBytesBounded(path, 64L * 1024 * 1024)?.Data,
                    retainSprites: false);
                return read(files, art);
            }
        }
        finally
        {
            Release();
        }
    }

    private static ClassicActorPictureSet Missing(string reason) => new([], reason, "not drawn: " + reason);

    // A source switch releases the owner's reference immediately. A worker already reading the old install
    // keeps its mount until its final read completes, so closing a tab never waits for archive I/O.
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _retired, 1) == 0) Release();
        else if (Volatile.Read(ref _users) == 0) CloseMount();
    }

    private void Release()
    {
        if (Interlocked.Decrement(ref _users) == 0) CloseMount();
    }

    private void CloseMount()
    {
        lock (_drawGate)
        {
            _files?.Dispose();
            _files = null;
            _art = null;
        }
    }
}
