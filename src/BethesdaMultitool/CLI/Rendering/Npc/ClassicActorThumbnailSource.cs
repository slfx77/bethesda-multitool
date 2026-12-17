using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Redguard;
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
    // Redguard: the install's animation group names, which tell a person (framed on the head) from other actors.
    private readonly RedguardAnimationGroupNames? _redguardGroups;
    private volatile bool _disposed;

    private ClassicActorThumbnailSource(string root, ActorThumbnailRecipe recipe, ClassicActorList list,
        CancellationToken cancellationToken, FalloutCritterPictures? falloutPictures = null,
        RedguardAnimationGroupNames? redguardGroups = null)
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
        _redguardGroups = redguardGroups;
    }

    public ActorThumbnailRecipe Recipe { get; }

    internal IReadOnlyList<NpcListItem> Actors { get; }

    internal bool CanContinue { get; private set; } = true;

    /// <summary>Reads the actor catalog for portraits, leaving pixel and mesh decoding to the selected rows.</summary>
    internal static ClassicActorThumbnailSource Open(string root, BethesdaGame game, int size,
        CancellationToken cancellationToken) => Open(root, game, size, wholeBody: false, cancellationToken);

    /// <summary>Reads the actor catalog, leaving pixel and mesh decoding to the selected rows.</summary>
    /// <param name="root">The game installation.</param>
    /// <param name="game">Redguard, Daggerfall, Fallout or Fallout 2.</param>
    /// <param name="size">The square tile extent.</param>
    /// <param name="wholeBody">Whether Redguard people are drawn whole; sprite pictures are always whole.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>The opened catalog.</returns>
    internal static ClassicActorThumbnailSource Open(string root, BethesdaGame game, int size, bool wholeBody,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        cancellationToken.ThrowIfCancellationRequested();
        root = Path.GetFullPath(root);
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException(root);

        if (game == BethesdaGame.Redguard)
        {
            if (WindowsNativeCapture.Backend is null)
                throw new NotSupportedException(CliText.Get("Cli_ActorThumbnails_WindowsRequired"));

            var placedActors = RedguardMapRecordSource.ReadPlacedActors(root, cancellationToken);
            // Without the names no actor is framed as a person: every tile keeps the whole-model frame.
            var groups = RedguardLevelLoader.FindDataRoot(root) is { } dataRoot
                ? RedguardAnimationGroupNames.Load(dataRoot, out _)
                : null;
            var redguardRecipe = wholeBody
                ? ActorThumbnailRecipe.RedguardWholeModel(size)
                : ActorThumbnailRecipe.RedguardRestMesh(size);
            return new ClassicActorThumbnailSource(root, redguardRecipe,
                RedguardActors.Build(placedActors), cancellationToken, redguardGroups: groups);
        }

        if (game == BethesdaGame.Daggerfall)
        {
            var recipe = ActorThumbnailRecipe.DaggerfallCreatureSprite(size);
            var dataRoot = DaggerfallWorldInstall.LocateActorData(root).DataRoot;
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
        if (entry.Model is { } model && !actor.IsCreature && WindowsNativeCapture.Backend is { } native)
            return CaptureRestMesh(model, native, cancellationToken);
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

    /// <summary>
    ///     Prepares the rest mesh here; the native capture and its retirement retry run in the backend. A person
    ///     (<see cref="RedguardActorPortraitPolicy.IsPerson" />) whose portrait region resolves (an upright person:
    ///     head and upper shoulders) is captured as a portrait of that region; every other actor, and every actor of a
    ///     whole-body recipe, keeps the whole-model tile.
    /// </summary>
    private ActorTileResult CaptureRestMesh(RedguardActorModel model, IWindowsNativeCapture native,
        CancellationToken token)
    {
        if (model.UnavailableReason is { } reason) return ActorTileResult.Declined(reason);
        BethesdaViewerScene scene;
        try { scene = RedguardActorPreviewSource.Load(_root, model, token); }
        catch (FileNotFoundException missing) { return ActorTileResult.Declined(missing.Message); }
        if (scene.MeshParts.Count == 0) return ActorTileResult.Declined("The rest mesh has no drawable geometry.");
        if (!Recipe.WholeBody &&
            RedguardActorPortraitPolicy.TryResolveActor(model, _redguardGroups, scene, out var head, out var lyingOnBack))
        {
            scene.ActorPortraitRegion = head;
            scene.SupinePortrait = lyingOnBack;
        }

        return native.CaptureRedguardRestMesh(scene, Recipe.CellPixels, () => CanContinue = false, token);
    }

    public void Dispose()
    {
        _disposed = true;
        _falloutPictures?.Dispose();
    }
}
