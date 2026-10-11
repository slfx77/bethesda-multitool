using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Pins the CPU tile producer's routing without a disk cache: an NPC composes once through the NPC sprite and a
///     creature once through the creature sprite (plan slice A7), each at the recipe; one that composes to nothing is
///     declined with its own reason; and only CPU sprite recipes are accepted. A recording stand-in replaces the actor
///     service.
/// </summary>
public sealed class NpcSpriteActorTileProducerTests
{
    private static readonly ActorThumbnailRecipe Recipe = ActorThumbnailRecipe.ActorsTabHead(96, 1.0);

    /// <summary>An NPC is drawn by one NPC composition at the recipe, with the sprite's own pixels.</summary>
    [Fact]
    public void AnNpcComposesOnceThroughTheNpcSprite()
    {
        var composer = new RecordingComposer();
        var producer = new NpcSpriteActorTileProducer(composer, Recipe, null);

        var result = producer.Render(Npc(0x10), TestContext.Current.CancellationToken);

        Assert.NotNull(result.Image);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, result.Image.Pixels.ToArray());
        Assert.Equal(new[] { ("npc", 0x10u, Recipe) }, composer.Calls);
    }

    /// <summary>A creature is drawn by one creature composition at the same recipe, never by the NPC sprite.</summary>
    [Fact]
    public void ACreatureComposesOnceThroughTheCreatureSprite()
    {
        var composer = new RecordingComposer();
        var producer = new NpcSpriteActorTileProducer(composer, Recipe, null);

        var result = producer.Render(Creature(0x20), TestContext.Current.CancellationToken);

        Assert.NotNull(result.Image);
        Assert.Null(result.ReasonKey);
        Assert.Equal(new[] { ("creature", 0x20u, Recipe) }, composer.Calls);
    }

    /// <summary>Composing to nothing is declined with the reason for its kind of record.</summary>
    [Fact]
    public void NothingComposedIsDeclinedWithTheReasonForItsKind()
    {
        var composer = new RecordingComposer { Draws = false };
        var producer = new NpcSpriteActorTileProducer(composer, Recipe, null);

        var npc = producer.Render(Npc(0x11), TestContext.Current.CancellationToken);
        var creature = producer.Render(Creature(0x21), TestContext.Current.CancellationToken);

        Assert.Null(npc.Image);
        Assert.Equal(NpcSpriteActorTileProducer.NoGeometryReason, npc.ReasonKey);
        Assert.Null(creature.Image);
        Assert.Equal(NpcSpriteActorTileProducer.NoCreatureGeometryReason, creature.ReasonKey);
    }

    /// <summary>A cancellation from the composition leaves the producer untouched, for the scheduler to classify.</summary>
    [Fact]
    public void ACancellationLeavesTheProducer()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var producer = new NpcSpriteActorTileProducer(new RecordingComposer(), Recipe, null);

        var npc = Assert.Throws<OperationCanceledException>(() => producer.Render(Npc(0x12), cancelled.Token));
        var creature = Assert.Throws<OperationCanceledException>(() =>
            producer.Render(Creature(0x22), cancelled.Token));

        Assert.Equal(cancelled.Token, npc.CancellationToken);
        Assert.Equal(cancelled.Token, creature.CancellationToken);
    }

    /// <summary>The CPU producer refuses a recipe of another renderer, so its tiles never carry a foreign identity.</summary>
    [Fact]
    public void OnlyCpuSpriteRecipesAreAccepted()
    {
        var gpu = new ActorThumbnailRecipe("viewer-parity-gpu", 1, true, false, false, 90f, 0f, 96, 1.0, null);

        Assert.Throws<ArgumentException>(() => new NpcSpriteActorTileProducer(new RecordingComposer(), gpu, null));
    }

    private static NpcListItem Npc(uint formId)
    {
        return new NpcListItem(formId, "Editor" + formId, "Name", false, 0x19);
    }

    private static NpcListItem Creature(uint formId)
    {
        return new NpcListItem(formId, "CrDeathClaw", "Deathclaw", @"creatures\deathclaw\deathclaw.nif", "Monster");
    }

    /// <summary>Records every composition it is asked for, observes its token, and draws a 1 x 1 sprite unless told not to.</summary>
    private sealed class RecordingComposer : IActorSpriteComposer
    {
        internal bool Draws { get; init; } = true;

        internal List<(string Kind, uint FormId, ActorThumbnailRecipe Recipe)> Calls { get; } = [];

        public IActorTileDependencyReader? DependencyReader => null;

        public SpriteResult? RenderNpc(uint formId, ActorThumbnailRecipe recipe, CancellationToken cancellationToken)
        {
            return Compose("npc", formId, recipe, cancellationToken);
        }

        public ActorSpriteComposition RenderNpcWithDependencies(uint formId, ActorThumbnailRecipe recipe,
            CancellationToken cancellationToken)
        {
            return Unstated(Compose("npc-stated", formId, recipe, cancellationToken));
        }

        public SpriteResult? RenderCreature(uint formId, ActorThumbnailRecipe recipe,
            CancellationToken cancellationToken)
        {
            return Compose("creature", formId, recipe, cancellationToken);
        }

        public ActorSpriteComposition RenderCreatureWithDependencies(uint formId, ActorThumbnailRecipe recipe,
            CancellationToken cancellationToken)
        {
            return Unstated(Compose("creature-stated", formId, recipe, cancellationToken));
        }

        private static ActorSpriteComposition Unstated(SpriteResult? sprite)
        {
            return ActorSpriteComposition.FromUnstated(sprite, ActorTileRefusal.NoDependencyReceipts);
        }

        private SpriteResult? Compose(string kind, uint formId, ActorThumbnailRecipe recipe,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Calls.Add((kind, formId, recipe));
            return Draws
                ? new SpriteResult
                {
                    Pixels = [1, 2, 3, 4],
                    Width = 1,
                    Height = 1,
                    BoundsWidth = 1,
                    BoundsHeight = 1
                }
                : null;
        }
    }
}
