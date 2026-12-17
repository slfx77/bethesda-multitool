using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Games.Sources;

namespace BethesdaMultitool;

/// <summary>Retains one CLI source until the GUI's fixed-thread native producer has retired successfully.</summary>
internal static class ActorThumbnailNativeBatch
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static Owner? _retained;

    /// <summary>Reuses the exact Actors tab producer and full equipped initial-pose recipe, without a desktop window.</summary>
    internal static async Task<ActorThumbnailBatchResult> RunAsync(ActorThumbnailBatchOptions options,
        GameSourceResolution install, CancellationToken cancellationToken)
    {
        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await RetireAsync().ConfigureAwait(false);
            var source = await ActorThumbnailInstall.OpenAsync(options, cancellationToken, install).ConfigureAwait(false);
            var recipe = options.FullBody
                ? ActorThumbnailRecipe.ActorsTabWholeBodyNative(options.Size)
                : ActorThumbnailRecipe.ActorsTabFullNative(options.Size, 1);
            var owner = new Owner(source.Service, recipe, source.Records);
            _retained = owner;
            try
            {
                return await ActorThumbnailBatch.RunAsync(options, source.Service.Game, source.Primary, source.Sources,
                    source.Service.GetNpcList(), owner, cancellationToken, () => owner.CanContinue).ConfigureAwait(false);
            }
            finally
            {
                // If native cleanup fails, retain producer, persistence and source for the next invocation's exact retry.
                await RetireAsync().ConfigureAwait(false);
            }
        }
        finally { Gate.Release(); }
    }

    private static async Task RetireAsync()
    {
        if (_retained is not { } owner) return;
        if (owner.Producer is { } producer)
        {
            await producer.DisposeAsync().ConfigureAwait(false);
            owner.Producer = null;
        }
        owner.Persistence?.Dispose();
        owner.Persistence = null;
        owner.Service.Dispose();
        _retained = null;
    }

    private sealed class Owner(NpcBrowserService service, ActorThumbnailRecipe recipe, ActorRecordSources records) : IActorTileProducer
    {
        internal NpcBrowserService Service { get; } = service;
        internal NativeActorTileProducer? Producer { get; set; }
        internal ActorTilePersistence? Persistence { get; set; }
        internal bool CanContinue { get; private set; } = true;
        public ActorThumbnailRecipe Recipe { get; } = recipe;

        public ActorTileResult Render(NpcListItem actor, CancellationToken cancellationToken)
        {
            if (!CanContinue) throw new InvalidOperationException("The native actor producer still has pending retirement.");
            cancellationToken.ThrowIfCancellationRequested();
            // The source owner is already retained before optional storage or the native worker can be created.
            // Whole-body tiles are never stored: they always draw.
            ActorTilePersistence? persistence = null;
            if (!Recipe.WholeBody)
            {
                persistence = Persistence ??= ActorTilePersistence.Begin(records, Service.TileDependencyRefusal, Recipe,
                    ApplicationThumbnailStorage.Thumbnails, ApplicationThumbnailStorage.ActorTileManifests);
            }
            var producer = Producer ??= new NativeActorTileProducer(Service, Recipe, persistence);
            try { return producer.Render(actor, cancellationToken); }
            catch (Exception captureFailure)
            {
                try
                {
                    // This runs on the batch caller, never the native worker. Retirement retries on that exact worker.
                    producer.DisposeAsync().AsTask().GetAwaiter().GetResult();
                    Producer = null;
                }
                catch (Exception retirementFailure)
                {
                    CanContinue = false;
                    throw new AggregateException("Actor capture failed and native retirement remains pending; the batch was stopped.",
                        captureFailure, retirementFailure);
                }
                throw;
            }
        }
    }
}
