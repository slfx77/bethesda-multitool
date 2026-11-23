using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     Reads the first frame of each selected critter's prototype art through one install mount, in the view in
///     which the critter faces the viewer.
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
                // A prototype's art id carries no rotation, and rotation 0 is the north-east view: the critter's back.
                // The portrait asks for the south-east view, in which it faces the viewer: the split .fr2 file when
                // CRITTER.DAT stores one, else that direction of the whole .frm.
                var view = FalloutArtId.Rotation(fid) == 0 ? FalloutArtId.WithRotation(fid, FalloutArtId.SouthEast) : fid;
                var sprite = _art.Sprite(view);
                if (sprite is null) return Missing($"No readable sprite for {key}.");

                token.ThrowIfCancellationRequested();
                var direction = FalloutArtId.Rotation(view);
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
