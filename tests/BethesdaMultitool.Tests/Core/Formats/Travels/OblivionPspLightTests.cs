using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     The light entity reader (<see cref="OblivionPspLight" />) over synthetic entities written from the layouts the
///     materials investigator read from the EBOOT and its verifier confirmed (<c>CBaseLight::HandleAttributes</c> 0x00048BFC,
///     defaults 0x00048E2C, <c>CColorLight</c> 0x00049194; the 2007-4-27 handler 0x00062DF8). Each rule has a near miss
///     that must fail.
/// </summary>
public sealed class OblivionPspLightTests
{
    private const OblivionPspLightLayout Original = OblivionPspLightLayout.Original;

    private static readonly byte[] Teal = [10, 20, 30, 40];

    private static readonly byte[] White = [255, 255, 255, 255];

    private static readonly uint[] OriginalCommands = [0, 1, 2, 3];

    private static readonly uint[] AprilCommands = [0, 1, 2, 3, 4, 5];

    /// <summary>
    ///     The 2006-6-9 to 2007-2-1 layout: command 0 type (3 is a point light, RenderWare 0x80), 1 the cone in degrees, 2
    ///     the radius, 3 the flags enum (2: world only); the color is <c>CColorLight</c> command 0 as RGBA bytes; the frame
    ///     is the entity's placement.
    /// </summary>
    [Fact]
    public void OriginalLayout_ReadsTypeConeRadiusFlagsColorAndFrame()
    {
        var entity = Parse(Entity("CColorLight", Guid.NewGuid(), 0, Section("CColorLight", (0u, Teal)),
            Section("CBaseLight", (0u, U32(3)), (1u, F32(30)), (2u, F32(12.5f)), (3u, U32(2))),
            Place(Matrix(Vector3.UnitX, Vector3.UnitY, -Vector3.UnitZ, new Vector3(1, 2, 3)))));

        var light = OblivionPspLight.TryRead(entity, Original, out var problem);

        Assert.Null(problem);
        Assert.NotNull(light);
        Assert.Equal(OblivionPspLightLayout.Original, light.Layout);
        Assert.Equal(3u, light.TypeCommand);
        Assert.Equal(OblivionPspLight.Point, light.RenderWareType);
        Assert.True(light.IsCreated);
        Assert.False(light.IsGlobal);
        Assert.Equal(30f, light.ConeDegrees);
        Assert.Equal(12.5f, light.Radius);
        Assert.Equal(OblivionPspLight.LightsWorld, light.Flags);
        Assert.True(light.IsWorldLight);
        Assert.Equal(Teal, new[] { light.Red, light.Green, light.Blue, light.Alpha });
        Assert.Equal(new Vector3(1, 2, 3), light.Position);
        Assert.Equal(-Vector3.UnitZ, light.At);
        Assert.Equal(7, light.EntityOrdinal);
    }

    /// <summary>
    ///     The flags enum goes through the table {3, 1, 2}: 0 lights atomics and the world, 1 atomics only, 2 the world only;
    ///     the table has no bounds check, so 3 has no established value and lights nothing here. Near miss: the enum read as
    ///     the flags themselves makes 0 light nothing and 1 the world.
    /// </summary>
    /// <param name="command">The flags command.</param>
    /// <param name="flags">The flags it makes.</param>
    /// <param name="world">Whether the light then lights world sectors.</param>
    [Theory]
    [InlineData(0u, 3, true)]
    [InlineData(1u, 1, false)]
    [InlineData(2u, 2, true)]
    [InlineData(3u, null, false)]
    public void FlagsEnum_GoesThroughTheThreeOneTwoTable(uint command, int? flags, bool world)
    {
        var entity = Parse(Entity("CColorLight", Guid.NewGuid(), 0,
            Section("CBaseLight", (0u, U32(2)), (3u, U32(command)))));

        var light = OblivionPspLight.TryRead(entity, Original, out _);

        Assert.NotNull(light);
        Assert.Equal(flags, light.Flags);
        Assert.Equal(world, light.IsWorldLight);
    }

    /// <summary>
    ///     The type enum: 1 directional, 2 ambient, 3 point, 4 spot, 5 soft spot, 0 nothing; up to 2007-2-1 a value of 6 or
    ///     more is passed raw as the RenderWare type byte and creates a light, in 2007-4-27 it becomes 0.
    /// </summary>
    /// <param name="command">The type command.</param>
    /// <param name="april">Whether the 2007-4-27 layout reads it.</param>
    /// <param name="type">The RenderWare type.</param>
    /// <param name="created">Whether a light is created.</param>
    [Theory]
    [InlineData(0u, false, 0, false)]
    [InlineData(1u, false, OblivionPspLight.Directional, true)]
    [InlineData(2u, false, OblivionPspLight.Ambient, true)]
    [InlineData(3u, false, OblivionPspLight.Point, true)]
    [InlineData(4u, false, OblivionPspLight.Spot, true)]
    [InlineData(5u, false, OblivionPspLight.SoftSpot, true)]
    [InlineData(6u, false, 6, true)]
    [InlineData(0x183u, false, 0x83, true)]
    [InlineData(6u, true, 0, false)]
    [InlineData(3u, true, OblivionPspLight.Point, true)]
    public void TypeEnum_MakesTheRenderWareType(uint command, bool april, int type, bool created)
    {
        var layout = april ? OblivionPspLightLayout.April2007 : OblivionPspLightLayout.Original;

        Assert.Equal(type, OblivionPspLight.TypeOf(command, layout));
        Assert.Equal(created, OblivionPspLight.Creates(command, layout));
    }

    /// <summary>
    ///     2007-4-27 moves every command up by one behind a name (a padded string at command 0) and adds a boolean at
    ///     command 5. Near miss: read with the earlier layout, the name's bytes 00 BF BF BF become the type and the radius's
    ///     float bits the flags enum, so the light would not light the world.
    /// </summary>
    [Fact]
    public void April2007Layout_ShiftsEveryCommandBehindAName()
    {
        var entity = Parse(Entity("CColorLight", Guid.NewGuid(), 0, Section("CColorLight", (0u, Teal)),
            Section("CBaseLight", (0u, Padded(string.Empty)), (1u, U32(2)), (2u, F32(45)), (3u, F32(200)),
                (4u, U32(0)), (5u, U32(uint.MaxValue)))));

        var light = OblivionPspLight.TryRead(entity, OblivionPspLightLayout.April2007, out var problem);
        var misread = OblivionPspLight.TryRead(entity, Original, out _);

        Assert.Null(problem);
        Assert.NotNull(light);
        Assert.Equal(OblivionPspLightLayout.April2007, light.Layout);
        Assert.Equal(OblivionPspLight.Ambient, light.RenderWareType);
        Assert.Equal(200f, light.Radius);
        Assert.Equal(3, light.Flags);
        Assert.True(light.IsWorldLight);
        Assert.Equal(string.Empty, light.Name);
        Assert.Equal(uint.MaxValue, light.Switch);
        Assert.Equal(OblivionPspLightLayout.Original, OblivionPspLight.LayoutOf(OriginalCommands));
        Assert.Equal(OblivionPspLightLayout.April2007, OblivionPspLight.LayoutOf(AprilCommands));

        // The near miss: the earlier layout's reading of the same commands.
        Assert.Null(OblivionPspLight.FlagsOf(BitConverter.SingleToUInt32Bits(200f)));
        Assert.Equal(0, OblivionPspLight.TypeOf(0xBFBFBF00, OblivionPspLightLayout.Original));
        Assert.NotNull(misread);
        Assert.Equal(0xBFBFBF00u, misread.TypeCommand);
        Assert.False(misread.IsWorldLight);
    }

    /// <summary>
    ///     The layout is decided once per pack (Assumed): one 2007-4-27 command set among the pack's zone entries makes every
    ///     light of the pack read with that layout, a pack whose sections carry commands 0 to 3 only reads with the original
    ///     one, and a pack without a <c>CBaseLight</c> section has none. Near miss: deciding per entity reads the
    ///     four-command light with the original layout, where it would light the world as an ambient light; with its pack's
    ///     layout its command 1 (absent) is the type, so it creates nothing.
    /// </summary>
    [Fact]
    public void PackLayout_IsDecidedOncePerPack()
    {
        var april = Parse(Entity("CColorLight", Guid.NewGuid(), 0,
            Section("CBaseLight", (0u, Padded(string.Empty)), (1u, U32(2)), (4u, U32(0)), (5u, U32(1)))));
        var plain = Parse(Entity("CColorLight", Guid.NewGuid(), 0, Section("CBaseLight", (0u, U32(2)), (3u, U32(2)))));
        var placed = Parse(Entity("CColorLight", Guid.NewGuid(), 0, Section("CColorLight", (0u, Teal))));

        var pack = OblivionPspLight.PackLayout([plain, april]);
        var inPack = OblivionPspLight.TryRead(plain, OblivionPspLightLayout.April2007, out var problem);
        var perEntity = OblivionPspLight.TryRead(plain,
            OblivionPspLight.LayoutOf(plain.Sections[0].Commands.Select(static command => command.Index)), out _);

        Assert.Equal(OblivionPspLightLayout.April2007, pack);
        Assert.Equal(OblivionPspLightLayout.Original, OblivionPspLight.PackLayout([placed, plain]));
        Assert.Null(OblivionPspLight.PackLayout([placed]));
        Assert.Null(problem);
        Assert.NotNull(inPack);
        Assert.Null(inPack.TypeCommand);
        Assert.False(inPack.IsWorldLight);
        Assert.NotNull(perEntity);
        Assert.Equal(OblivionPspLightLayout.Original, perEntity.Layout);
        Assert.True(perEntity.IsWorldLight);
    }

    /// <summary>
    ///     The defaults: flags 3, radius 1000, cone 45 degrees, color white; the constructor leaves the type 0, so a section
    ///     without a type command creates no light. An entity without a <c>CBaseLight</c> section is no light at all.
    /// </summary>
    [Fact]
    public void Defaults_AndEntitiesWithoutALight()
    {
        var typed = OblivionPspLight.TryRead(Parse(Entity("CColorLight", Guid.NewGuid(), 0,
            Section("CBaseLight", (0u, U32(1))))), Original, out _);
        var untyped = OblivionPspLight.TryRead(Parse(Entity("CColorLight", Guid.NewGuid(), 0,
            Section("CBaseLight"))), Original, out _);
        var none = OblivionPspLight.TryRead(Parse(Entity("CColorLight", Guid.NewGuid(), 0,
            Section("CColorLight", (0u, Teal)))), Original, out var problem);

        Assert.NotNull(typed);
        Assert.Equal(1000f, typed.Radius);
        Assert.Equal(45f, typed.ConeDegrees);
        Assert.Equal(3, typed.Flags);
        Assert.Equal(White, new[] { typed.Red, typed.Green, typed.Blue, typed.Alpha });
        Assert.True(typed.IsWorldLight);
        Assert.Equal(Vector3.UnitZ, typed.At);
        Assert.NotNull(untyped);
        Assert.Null(untyped.TypeCommand);
        Assert.False(untyped.IsCreated);
        Assert.False(untyped.IsWorldLight);
        Assert.Null(none);
        Assert.Null(problem);
    }

    /// <summary>
    ///     An Assumed rule, consistent with the read handler loop (0x00048C9C..0x00048DF0 applies each command as it reads
    ///     it) but not stated by the verifier, and exercised by no retail light: a repeated command takes its last value.
    ///     Near miss: the first value would make a point light.
    /// </summary>
    [Fact]
    public void ARepeatedCommand_TakesItsLastValue()
    {
        var entity = Parse(Entity("CColorLight", Guid.NewGuid(), 0,
            Section("CBaseLight", (0u, U32(3)), (0u, U32(1)))));

        var light = OblivionPspLight.TryRead(entity, Original, out _);

        Assert.NotNull(light);
        Assert.Equal(OblivionPspLight.Directional, light.RenderWareType);
    }

    /// <summary>
    ///     A command of known meaning with the wrong length refuses the light and says why (8 bytes: entity packets are
    ///     whole words).
    /// </summary>
    [Fact]
    public void AShortCommand_RefusesTheLight()
    {
        var entity = Parse(Entity("CColorLight", Guid.NewGuid(), 0,
            Section("CBaseLight", (0u, U32(2)), (2u, new byte[8]))));

        var light = OblivionPspLight.TryRead(entity, Original, out var problem);

        Assert.Null(light);
        Assert.NotNull(problem);
        Assert.Contains("CBaseLight command 2 is 8 bytes", problem, StringComparison.Ordinal);
    }

    private static OblivionPspEntity Parse(byte[] chunk)
    {
        var entity = OblivionPspEntity.TryParse(chunk.AsSpan(12), 7, out var error);
        Assert.Null(error);
        Assert.NotNull(entity);
        return entity;
    }
}
