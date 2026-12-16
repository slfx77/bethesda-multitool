using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Particles;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Particles;

/// <summary>Attractors, gravity and drag pull where their object stands in the model, however the system itself is placed.</summary>
public sealed class ParticleForceFrameTests
{
    private const int SystemBlock = 4;
    private const int ObjectBlock = 7;
    private static readonly Vector3 Place = new(-0.2f, 7.2f, -3.1f);

    private static readonly Matrix4x4 SystemWorld =
        Matrix4x4.CreateRotationX(MathF.PI / 2f) * Matrix4x4.CreateTranslation(62.9f, 40.5f, 22.4f);

    [Fact]
    public void An_attractor_stays_where_its_object_is()
    {
        var bomb = new BombModifierDefinition { ForceObjectIndex = ObjectBlock, HasBombObject = true };

        Resolve(bomb);

        Near(Place, Vector3.Transform(Vector3.Transform(Vector3.Zero, bomb.BombObjectTransform), SystemWorld));
    }

    [Fact]
    public void Gravity_and_drag_keep_the_direction_of_their_object()
    {
        var gravity = new GravityModifierDefinition { ForceObjectIndex = ObjectBlock, HasGravityObject = true };
        var drag = new DragModifierDefinition { ForceObjectIndex = ObjectBlock, HasDragObject = true };

        Resolve(gravity, drag);

        Near(Vector3.UnitZ, InTheModel(gravity.GravityObjectTransform));
        Near(Vector3.UnitZ, InTheModel(drag.DragObjectTransform));
        static Vector3 InTheModel(Matrix4x4 frame) =>
            Vector3.TransformNormal(Vector3.TransformNormal(Vector3.UnitZ, frame), SystemWorld);
    }

    [Fact]
    public void A_system_that_attracts_its_own_particles_does_so_at_its_origin()
    {
        var bomb = new BombModifierDefinition
        {
            ForceObjectIndex = SystemBlock,
            HasBombObject = true,
            BombObjectTransform = SystemWorld
        };

        Resolve(bomb);

        Assert.Equal(Matrix4x4.Identity, bomb.BombObjectTransform);
    }

    /// <summary>The spriggan's leaves: fast, but pulled back before they get ten units away.</summary>
    [Fact]
    public void Leaves_swarm_around_the_body_and_do_not_fly_off()
    {
        var emitter = new ParticleEmitterDefinition
        {
            Kind = ParticleModifierKind.Emitter,
            Shape = ParticleEmitterShape.Sphere,
            Radius = 3f,
            Speed = 67f,
            SpeedVariation = 107f,
            LifeSpan = 2f,
            InitialRadius = 1f,
            BirthRate = 30f,
            DeclinationVariation = 3f,
            EmitterObjectIndex = ObjectBlock,
            EmitterObjectTransform = Relative
        };
        var definition = new ParticleSystemDefinition { BlockIndex = SystemBlock, Capacity = 202, Emitter = emitter };
        definition.Modifiers.Add(new ParticleModifierDefinition { Kind = ParticleModifierKind.AgeDeath });
        definition.Modifiers.Add(emitter);
        definition.Modifiers.Add(new BombModifierDefinition
        {
            Kind = ParticleModifierKind.Bomb,
            ForceObjectIndex = ObjectBlock,
            HasBombObject = true,
            DeltaV = -765f
        });
        definition.Modifiers.Add(new ParticleModifierDefinition { Kind = ParticleModifierKind.Position });
        NifParticleSystemExtractor.ResolveForceFrames(definition, SystemWorld, Worlds, SystemBlock);

        var leaves = NifParticleBaker.Bake(definition);

        Assert.True(leaves.Count > 20);
        Assert.All(leaves, leaf =>
            Assert.True(Vector3.Distance(Place, Vector3.Transform(leaf.Position, SystemWorld)) < 25f));
    }

    private static Dictionary<int, Matrix4x4> Worlds => new() { [ObjectBlock] = Matrix4x4.CreateTranslation(Place) };

    private static Matrix4x4 Relative =>
        Matrix4x4.Invert(SystemWorld, out var inverse) ? Matrix4x4.CreateTranslation(Place) * inverse : default;

    private static void Resolve(params ParticleModifierDefinition[] forces)
    {
        var definition = new ParticleSystemDefinition { BlockIndex = SystemBlock };
        foreach (var force in forces)
        {
            definition.Modifiers.Add(force);
        }

        NifParticleSystemExtractor.ResolveForceFrames(definition, SystemWorld, Worlds, SystemBlock);
    }

    private static void Near(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < 1e-3f, $"{expected} and {actual}");
}
