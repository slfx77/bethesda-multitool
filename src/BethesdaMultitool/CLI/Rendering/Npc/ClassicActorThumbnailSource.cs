#if WINDOWS_GUI
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
#else
using BethesdaMultitool.CLI.Shared;
#endif
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Media.Images;

namespace BethesdaMultitool.CLI.Rendering.Npc;

/// <summary>Produces classic actor tiles from source sprites or the selected Redguard rest mesh.</summary>
internal sealed class ClassicActorThumbnailSource : IActorTileProducer, IDisposable
{
    private readonly string _root;
    private readonly Dictionary<uint, (ClassicActorPicture? Picture, RedguardActorModel? Model)> _art;
    private readonly FalloutCritterPictures? _falloutPictures;
    private volatile bool _disposed;

    private ClassicActorThumbnailSource(string root, ActorThumbnailRecipe recipe, ClassicActorList list,
        CancellationToken cancellationToken, FalloutCritterPictures? falloutPictures = null)
    {
        _root = root;
        Recipe = recipe;
        var actors = new NpcListItem[list.Actors.Count];
        _art = new(actors.Length);
        for (var i = 0; i < actors.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var actor = list.Actors[i];
            actors[i] = actor.RedguardModel is null
                ? new NpcListItem(actor.FormId, actor.EditorId, actor.Name, null, actor.Kind)
                : new NpcListItem(actor.FormId, actor.EditorId, actor.Name);
            _art.Add(actor.FormId, (actor.Picture, actor.RedguardModel));
        }
        cancellationToken.ThrowIfCancellationRequested();
        Actors = Array.AsReadOnly(actors);
        _falloutPictures = falloutPictures;
    }

    public ActorThumbnailRecipe Recipe { get; }

    internal IReadOnlyList<NpcListItem> Actors { get; }

    internal bool CanContinue { get; private set; } = true;

    /// <summary>Reads the actor catalog, leaving pixel and mesh decoding to the selected rows.</summary>
    internal static ClassicActorThumbnailSource Open(string root, BethesdaGame game, int size,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        cancellationToken.ThrowIfCancellationRequested();
        root = Path.GetFullPath(root);
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException(root);

        if (game == BethesdaGame.Redguard)
        {
#if WINDOWS_GUI
            var placedActors = RedguardMapRecordSource.ReadPlacedActors(root, cancellationToken);
            return new ClassicActorThumbnailSource(root, ActorThumbnailRecipe.RedguardRestMesh(size),
                RedguardActors.Build(placedActors), cancellationToken);
#else
            throw new NotSupportedException(CliText.Get("Cli_ActorThumbnails_WindowsRequired"));
#endif
        }

        if (game == BethesdaGame.Daggerfall)
        {
            var recipe = ActorThumbnailRecipe.DaggerfallCreatureSprite(size);
            var dataRoot = DaggerfallWorldInstall.Locate(root).DataRoot;
            var creatures = DaggerfallCreatureActors.ReadRecords(dataRoot, cancellationToken);
            return new ClassicActorThumbnailSource(root, recipe, DaggerfallCreatureActors.Build(creatures), cancellationToken);
        }
        if (game is not (BethesdaGame.Fallout1 or BethesdaGame.Fallout2))
            throw new ArgumentOutOfRangeException(nameof(game), game, "Expected a Redguard, Daggerfall, Fallout or Fallout 2 installation.");

        var falloutRecipe = ActorThumbnailRecipe.FalloutCritterSprite(size);
        var records = new RecordCollection { Game = game };
        var files = GameFileSystem.OpenGameRoot(GameProfiles.For(game), root);
        try
        {
            FalloutRecordSource.Populate(files, FalloutProType.Critter, records, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var critters = FalloutCritterActors.Build(records.GenericRecords, game);
            var pictures = new FalloutCritterPictures(game, root, files);
            return new ClassicActorThumbnailSource(root, falloutRecipe, critters, cancellationToken, pictures);
        }
        catch
        {
            files.Dispose();
            throw;
        }
    }

    /// <summary>Draws the selected mesh or fits the complete authored sprite into the requested square.</summary>
    public ActorTileResult Render(NpcListItem actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        cancellationToken.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_art.TryGetValue(actor.FormId, out var entry))
            return ActorTileResult.Declined("This actor is absent from the selected installation.");
#if WINDOWS_GUI
        if (entry.Model is { } model && !actor.IsCreature)
            return CaptureRestMesh(model, cancellationToken);
#endif
        if (!actor.IsCreature) return ActorTileResult.Declined("This creature is absent from the selected installation.");
        if (entry.Picture is not { } picture) return ActorTileResult.Declined("No picture is linked to this actor.");

        var set = ClassicActorPictureSource.Draw(_root, picture, cancellationToken, _falloutPictures);
        cancellationToken.ThrowIfCancellationRequested();
        if (set.Frames.Count == 0 || set.Frames[0].Rgba is not { } rgba) return ActorTileResult.Declined(set.Status);
        var frame = set.Frames[0];
        var size = Recipe.CellPixels;
        var fitted = ImageThumbnailFitter.Fit(new DecodedImage(frame.Width, frame.Height, rgba), size, cancellationToken);
        if (fitted.Width == size && fitted.Height == size) return ActorTileResult.Drawn(fitted);

        var square = new byte[checked(size * size * 4)];
        var left = (size - fitted.Width) / 2;
        var top = (size - fitted.Height) / 2;
        var rowBytes = fitted.Width * 4;
        for (var y = 0; y < fitted.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            fitted.Pixels.Span.Slice(y * rowBytes, rowBytes).CopyTo(square.AsSpan(((y + top) * size + left) * 4));
        }
        cancellationToken.ThrowIfCancellationRequested();
        return ActorTileResult.Drawn(new DecodedImage(size, size, square));
    }

#if WINDOWS_GUI
    private ActorTileResult CaptureRestMesh(RedguardActorModel model, CancellationToken token)
    {
        if (model.UnavailableReason is { } reason) return ActorTileResult.Declined(reason);
        BethesdaViewerScene scene;
        try { scene = RedguardActorPreviewSource.Load(_root, model, token); }
        catch (FileNotFoundException missing) { return ActorTileResult.Declined(missing.Message); }
        if (scene.MeshParts.Count == 0) return ActorTileResult.Declined("The rest mesh has no drawable geometry.");

        try
        {
            var sprite = NpcNativeCapture12.CapturePreparedModel(scene, Recipe.CellPixels, token).Sprite;
            return ActorTileResult.Drawn(new DecodedImage(sprite.Width, sprite.Height, sprite.Pixels));
        }
        catch (Exception captureFailure)
        {
            // A retry must occur here, on the same thread as the native capture.
            try { NpcNativeCapture12.RetryRetirementOnCurrentThread(); }
            catch (Exception retirementFailure)
            {
                CanContinue = false;
                throw new AggregateException("Redguard actor capture could not retire its native resources.",
                    captureFailure, retirementFailure);
            }

            throw;
        }
    }
#endif

    public void Dispose()
    {
        _disposed = true;
        _falloutPictures?.Dispose();
    }
}
