using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     The Oblivion PSP clump plugins the placed-object draw reads (placed-objects verifier VERDICT.txt section 5.1, claims
///     5, 12, 16 and 17), little-endian: atomic 0xA06 {a, b}, 0xA07 {index}, 0x120 {enabled}; geometry 0xA03 {defer} and
///     the skin 0x116; material 0x120 MatFX {effect, two slots}, 0xA01 {w0, w1, UV-animation index}, 0x135 {mask, names}.
/// </summary>
public sealed class OblivionPspClumpPluginsTests
{
    private static readonly uint[] UvTransformSlots = [5, 0];

    private static readonly uint[] DualSlots = [5, 4];

    private static readonly uint[] UnknownSlot = [2];

    private static readonly string[] TwoAnimations = ["uvA", "uvB"];

    /// <summary>The atomic's words as stored; a plugin shorter than its fields reads as absent.</summary>
    [Fact]
    public void Atomic_ReadsTheDrawEmitterAndMatFxWords()
    {
        var atomic = new RwClumpAtomic(0, 0, 5, 0,
            [Opaque(0xA06, Concat(I32(1), I32(-2))), Opaque(0xA07, I32(3)), Opaque(0x120, U32(1))]);
        var short06 = new RwClumpAtomic(0, 0, 5, 0, [Opaque(0xA06, I32(1))]);

        var plugins = OblivionPspClumpPlugins.Atomic(atomic);
        var none = OblivionPspClumpPlugins.Atomic(short06);

        Assert.Equal(new OblivionPspAtomicDrawWords(1, -2), plugins.Draw);
        Assert.Equal(3, plugins.EmitterIndex);
        Assert.Equal(1u, plugins.MatFx);
        Assert.Null(none.Draw);
        Assert.Null(none.EmitterIndex);
        Assert.Null(none.MatFx);
    }

    /// <summary>The geometry's 0xA03 word and its skin, read through the strict clump reader.</summary>
    [Fact]
    public void Geometry_ReadsTheDeferWordAndTheSkin()
    {
        OblivionPspPlacedObjectsTestData.Frame[] frames = [new(Matrix4x4.Identity, -1)];
        var geometry = OblivionPspPlacedObjectsTestData.QuadGeometry(
            OblivionPspPlacedObjectsTestData.ClumpMaterial(0xFFFFFFFF, null),
            OblivionPspPlacedObjectsTestData.Plugin(0xA03, 1), Chunk(0x116, U32(0x06070809)));
        var bytes = OblivionPspPlacedObjectsTestData.Clump(frames, [geometry],
            [new OblivionPspPlacedObjectsTestData.Atom(0, 0, [])]);

        var clump = RwClumpReader.TryRead(bytes, out var error);

        Assert.Null(error);
        Assert.NotNull(clump);
        var plugins = OblivionPspClumpPlugins.Geometry(clump.Geometries[0]);
        Assert.Equal(1u, plugins.Defer);
        Assert.True(plugins.Skin);
        Assert.Equal(new OblivionPspGeometryPlugins(null, false), OblivionPspClumpPlugins.Geometry(
            RwClumpReader.TryRead(OblivionPspPlacedObjectsTestData.CrateClump(), out _)!.Geometries[0]));
    }

    /// <summary>MatFX effect 5: its two slots' types; no dual pass.</summary>
    [Fact]
    public void Material_ReadsAUvTransformEffect()
    {
        var plugins = OblivionPspClumpPlugins.Material(Material(Opaque(0x120, Concat(U32(5), U32(5), U32(0)))));

        var matFx = Assert.IsType<OblivionPspMatFx>(plugins.MatFx);
        Assert.Equal(5u, matFx.Effect);
        Assert.Equal(UvTransformSlots, matFx.SlotTypes);
        Assert.Null(matFx.Dual);
        Assert.False(plugins.HasUvAnimation);
    }

    /// <summary>MatFX effect 6: a UV-transform slot, then the dual slot's blends and its texture's name.</summary>
    [Fact]
    public void Material_ReadsADualPass()
    {
        var payload = Concat(U32(6), U32(5), U32(4), U32(5), U32(2), U32(1),
            OblivionPspPlacedObjectsTestData.Texture("dual"));

        var plugins = OblivionPspClumpPlugins.Material(Material(Opaque(0x120, payload)));

        var matFx = Assert.IsType<OblivionPspMatFx>(plugins.MatFx);
        Assert.Equal(DualSlots, matFx.SlotTypes);
        Assert.Equal(new OblivionPspMatFxDualPass(5, 2, "dual"), matFx.Dual);
    }

    /// <summary>A slot type the walk does not know ends it (its data is not guessed).</summary>
    [Fact]
    public void Material_StopsAtAnUnknownSlot()
    {
        var plugins = OblivionPspClumpPlugins.Material(
            Material(Opaque(0x120, Concat(U32(2), U32(2), U32(0xDEAD), U32(5)))));

        Assert.Equal(UnknownSlot, Assert.IsType<OblivionPspMatFx>(plugins.MatFx).SlotTypes);
    }

    /// <summary>
    ///     A UV animation is bound by an 0xA01 index of 0 or more or by a 0x135 name (one per set mask bit, 32 bytes each);
    ///     an index of -1 with no name binds none.
    /// </summary>
    [Fact]
    public void Material_ReadsTheUvAnimationBindings()
    {
        var unbound = OblivionPspClumpPlugins.Material(Material(Opaque(0xA01, Concat(I32(0), I32(0), I32(-1)))));
        var indexed = OblivionPspClumpPlugins.Material(Material(Opaque(0xA01, Concat(I32(0), I32(0), I32(3)))));
        var named = OblivionPspClumpPlugins.Material(Material(Opaque(0xA01, Concat(I32(0), I32(0), I32(-1))),
            Opaque(0x135, Chunk(0x01, Concat(U32(0b101), Name("uvA"), Name("uvB"))))));

        Assert.Equal(-1, unbound.UvAnimationIndex);
        Assert.False(unbound.HasUvAnimation);
        Assert.Equal(3, indexed.UvAnimationIndex);
        Assert.True(indexed.HasUvAnimation);
        Assert.Equal(TwoAnimations, named.UvAnimations);
        Assert.True(named.HasUvAnimation);
        Assert.Null(OblivionPspClumpPlugins.Material(Material()).Words);
    }

    private static RwClumpChunk Opaque(uint type, byte[] payload)
    {
        return new RwClumpChunk(type, RenderWareLibrary, 0, payload);
    }

    private static RwClumpMaterial Material(params RwClumpChunk[] plugins)
    {
        return new RwClumpMaterial(0, 0xFFFFFFFF, 0, 0, 1, 1, 1, null, plugins);
    }

    private static byte[] Name(string name)
    {
        var bytes = new byte[OblivionPspClumpPlugins.UvAnimationNameLength];
        Encoding.Latin1.GetBytes(name).CopyTo(bytes, 0);
        return bytes;
    }
}
