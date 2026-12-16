// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Particles;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Particles;

/// <summary>The streamers of Skyrim: what the files store, how a ribbon grows behind its particle, and the bands it is drawn as.</summary>
public sealed class ParticleRibbonTests
{
    private const float Step = 1f / 30f;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_number_of_points_is_read_from_the_end_of_the_data(bool bigEndian)
    {
        var bytes = new byte[40];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(29), 17);
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(29), 17);
        }

        var nif = Blocks(bigEndian, "BSStripPSysData", bytes.Length);

        var ribbon = Assert.IsType<ParticleRibbonDefinition>(ParticleRibbonDefinition.Read(bytes, nif, 0, [Updating()]));

        Assert.Equal(17, ribbon.MaxPoints);
        Assert.Equal(Step, ribbon.UpdateInterval);
        Assert.Equal(17f / 60f, ribbon.Duration, 5);
    }

    [Fact]
    public void Ordinary_particles_have_no_ribbon_and_one_that_nothing_updates_stays_empty()
    {
        var bytes = new byte[40];

        Assert.Null(ParticleRibbonDefinition.Read(bytes, Blocks(false, "NiPSysData", bytes.Length), 0, [Updating()]));
        Assert.Null(ParticleRibbonDefinition.Read(bytes, Blocks(false, "BSStripPSysData", 10), 0, [Updating()]));
        Assert.Null(ParticleRibbonDefinition.Read(bytes, Blocks(false, "BSStripPSysData", bytes.Length), -1, []));

        var still = ParticleRibbonDefinition.Read(bytes, Blocks(false, "BSStripPSysData", bytes.Length), 0, []);
        var trail = new ParticleRibbonTrail(Assert.IsType<ParticleRibbonDefinition>(still));
        trail.Advance(0f, Vector3.Zero, 1f, Vector4.One, true);
        trail.Advance(1f, Vector3.UnitX, 1f, Vector4.One, true);

        Assert.True(trail.IsSpent || trail.Shape() is null);
    }

    [Fact]
    public void A_ribbon_reaches_back_for_its_time_and_no_further()
    {
        // 12 sixtieths of a second at 30 units a second are 6 units.
        var trail = Straight(new ParticleRibbonDefinition(12, Step), 20);

        var ribbon = Assert.IsType<ParticleRibbon>(trail.Shape());

        Assert.Equal(20f, ribbon.Points[^1].Place.X, 3);
        Assert.Equal(14f, ribbon.Points[0].Place.X, 2);
        Assert.All(ribbon.Points, point =>
        {
            Assert.Equal(2f, point.First.Length(), 3);
            Assert.Equal(2f, point.Second.Length(), 3);
            Assert.Equal(0f, Vector3.Dot(point.First, point.Second), 3);
            Assert.Equal(0f, point.First.X, 3);
            Assert.Equal(0f, point.Second.X, 3);
        });
    }

    [Fact]
    public void A_dead_particle_keeps_its_ribbon_until_that_has_shrunk()
    {
        var trail = Straight(new ParticleRibbonDefinition(12, Step), 20);
        var before = Assert.IsType<ParticleRibbon>(trail.Shape());

        trail.Advance(21 * Step, new Vector3(21f, 0f, 0f), 4f, Vector4.One, false);

        var after = Assert.IsType<ParticleRibbon>(trail.Shape());
        Assert.Equal(before.Points[^1].Place, after.Points[^1].Place);
        Assert.Equal(15f, after.Points[0].Place.X, 2);
        Assert.False(trail.IsSpent);

        for (var step = 22; step < 30; step++)
        {
            trail.Advance(step * Step, new Vector3(step, 0f, 0f), 4f, Vector4.One, false);
        }

        Assert.True(trail.IsSpent);
        Assert.Null(trail.Shape());
    }

    [Fact]
    public void The_sides_turn_with_the_path()
    {
        var straight = Assert.IsType<ParticleRibbonFrame>(ParticleRibbonFrame.At(null, Vector3.Zero, Vector3.UnitX));
        var turned = Assert.IsType<ParticleRibbonFrame>(ParticleRibbonFrame.At(straight, Vector3.UnitX, new Vector3(1f, 1f, 0f)));

        Assert.Equal(Vector3.UnitX, straight.Direction);
        Assert.Equal(MathF.Sqrt(0.5f), turned.Direction.X, 4);
        Assert.Equal(MathF.Sqrt(0.5f), turned.Direction.Y, 4);
        Assert.Equal(1f, turned.First.Length(), 4);
        Assert.Equal(0f, Vector3.Dot(turned.First, turned.Direction), 4);
        Assert.Equal(0f, Vector3.Dot(turned.Second, turned.Direction), 4);
        Assert.Equal(turned, ParticleRibbonFrame.At(turned, Vector3.UnitY, null));
        Assert.Null(ParticleRibbonFrame.At(null, Vector3.Zero, null));
    }

    [Fact]
    public void Each_piece_is_drawn_as_two_bands_across_each_other()
    {
        var points = new[]
        {
            new ParticleRibbonPoint(Vector3.Zero, Vector3.UnitY, Vector3.UnitZ, Vector4.One),
            new ParticleRibbonPoint(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, new Vector4(1f, 0f, 0f, 0.5f))
        };
        var particle = new BakedParticle(Vector3.Zero, 1f, Vector4.One, Ribbon: new ParticleRibbon(points, 0.25f));

        var geometry = Assert.IsType<ParticleGeometry>(ParticleRibbonMesh.Build([particle], Matrix4x4.CreateScale(2f)));

        Assert.Equal(2 * 4 * 3, geometry.Positions.Length);
        Assert.Equal([0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7], geometry.Triangles.Select(static index => (int)index));
        Assert.Equal([0f, 0f, 2f], geometry.Positions[..3]);
        Assert.Equal([0f, 0f, -2f], geometry.Positions[3..6]);
        Assert.Equal([2f, 0f, -2f], geometry.Positions[6..9]);
        Assert.Equal([0f, 1f, 0f], geometry.Normals[..3]);
        Assert.Equal([0f, 0f, 1f], geometry.Normals[12..15]);
        Assert.Equal([0f, 0f, 0f, 1f, 0.25f, 1f, 0.25f, 0f], geometry.TextureCoordinates[..8]);
        Assert.Equal([255, 0, 0, 127], geometry.Colors[8..12].Select(static channel => (int)channel));
        Assert.Null(ParticleRibbonMesh.Build([particle with { Ribbon = null }], Matrix4x4.Identity));
    }

    [Fact]
    public void A_system_of_ribbons_draws_no_cards()
    {
        var definition = new ParticleSystemDefinition
        {
            Capacity = 4,
            Ribbon = new ParticleRibbonDefinition(12, Step),
            Emitter = new ParticleEmitterDefinition
            {
                Kind = ParticleModifierKind.Emitter,
                Shape = ParticleEmitterShape.Point,
                Speed = 30f,
                LifeSpan = 1f,
                InitialRadius = 4f,
                InitialColor = Vector4.One,
                BirthRate = 4f
            }
        };
        definition.Modifiers.Add(new ParticleModifierDefinition { Kind = ParticleModifierKind.AgeDeath });
        definition.Modifiers.Add(new ParticleModifierDefinition { Kind = ParticleModifierKind.Position });

        var baked = NifParticleBaker.Bake(definition);
        var part = NifParticleSystemExtractor.BuildSubmesh(baked, Matrix4x4.Identity, definition);

        Assert.NotEmpty(baked);
        Assert.All(baked, static particle => Assert.NotNull(particle.Ribbon));
        Assert.NotNull(part);
        Assert.False(part.IsLeafBillboard);
        Assert.True(part.IsParticleCloud);
        Assert.Equal(baked.Sum(static particle => 2 * (particle.Ribbon!.Points.Count - 1)) * 6, part.Triangles.Length);
    }

    private static ParticleRibbonTrail Straight(ParticleRibbonDefinition definition, int steps)
    {
        var trail = new ParticleRibbonTrail(definition);
        for (var step = 0; step <= steps; step++)
        {
            trail.Advance(step * Step, new Vector3(step, 0f, 0f), 4f, Vector4.One, true);
        }

        return trail;
    }

    private static RibbonModifierDefinition Updating() => new() { Kind = ParticleModifierKind.Ribbon, UpdateInterval = Step };

    private static NifInfo Blocks(bool bigEndian, string type, int size)
    {
        var nif = new NifInfo { BinaryVersion = 0x14020007, UserVersion = 12, BsVersion = 100, IsBigEndian = bigEndian, BlockCount = 1 };
        nif.Blocks.Add(new BlockInfo { Index = 0, TypeName = type, DataOffset = 0, Size = size });
        return nif;
    }
}
