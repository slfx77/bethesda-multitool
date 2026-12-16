using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Vortice.Direct3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>The effect shader record of a ghost, and what the shader gets from it.</summary>
public sealed class SkyrimBodyGlowTests
{
    [Fact]
    public void A_lasting_glow_has_the_last_color_and_the_persistent_opacities()
    {
        var data = Data();
        Number(data, 340, 2f);
        Color(data, 16, 1, 2, 3);
        Color(data, 316, 51, 102, 255);
        Number(data, 328, 1.5f);
        Number(data, 32, 0.5f);
        Number(data, 52, 2f);
        Color(data, 56, 255, 0, 0);
        Number(data, 72, 0.25f);
        Number(data, 76, 0.5f);
        Number(data, 80, 0.1f);
        Whole(data, 384, 0x86);

        var glow = Read(data, ("ICON", @"Effects\Vapor.dds"), ("NAM8", @"textures\Effects\Strip.dds"))!;

        Assert.Equal(@"textures\Effects\Vapor.dds", glow.TexturePath);
        Assert.Equal(@"textures\Effects\Strip.dds", glow.StripPath);
        Assert.True(glow is { ColorFromStrip: true, OpacityFromStrip: true, WrapsAroundBody: true, IgnoresTextureOpacity: false });
        Assert.Equal(new Vector3(0.2f, 0.4f, 1f), glow.FillColor);
        Assert.Equal(1.5f, glow.FillStrength);
        Assert.Equal(new BethesdaGlowOpacity(0.5f, 0f, 0f), glow.FillOpacity);
        Assert.Equal(Vector3.UnitX, glow.EdgeColor);
        Assert.Equal(new BethesdaGlowOpacity(0.25f, 0.5f, 0.1f), glow.EdgeOpacity);
        Assert.Equal(2f, glow.EdgePower);
        Assert.Equal((6, 0), (glow.SourceBlend, glow.DestinationBlend));
        Assert.True(glow.Moves);
    }

    [Fact]
    public void Without_times_the_first_color_stays()
    {
        var data = Data();
        Color(data, 16, 255, 0, 0);
        Color(data, 316, 0, 255, 0);
        Number(data, 320, 2f);

        var glow = Read(data)!;

        Assert.Equal(Vector3.UnitX, glow.FillColor);
        Assert.Equal(2f, glow.FillStrength);
        Assert.Null(glow.TexturePath);
        Assert.False(glow.Moves);
    }

    [Fact]
    public void A_record_with_only_particles_or_the_old_layout_has_no_glow()
    {
        var particles = Data();
        Whole(particles, 384, 1);

        Assert.Null(Read(particles));
        Assert.Null(Read(Data()[..344]));
        Assert.Equal(1f, Read(Data()[..392])!.TextureScale.Y);
    }

    [Fact]
    public void An_opacity_swells_and_fades_but_stays_between_zero_and_one()
    {
        var opacity = new BethesdaGlowOpacity(0.8f, 0.5f, 0.25f);

        Assert.Equal(0.8f, opacity.At(0f), 5);
        Assert.Equal(1f, opacity.At(1f), 5);
        Assert.Equal(0.4f, opacity.At(3f), 5);
    }

    [Fact]
    public void The_constants_fill_the_layout_of_the_shader()
    {
        Assert.Equal(256, Unsafe.SizeOf<BodyGlowConstants12>());
        Assert.Equal(128, Marshal.OffsetOf<BodyGlowConstants12>(nameof(BodyGlowConstants12.FillTexture)).ToInt32());
        Assert.Equal(160, Marshal.OffsetOf<BodyGlowConstants12>(nameof(BodyGlowConstants12.Flags)).ToInt32());
    }

    [Fact]
    public void The_texture_moves_and_a_strip_keeps_the_color_unscaled()
    {
        var glow = new BethesdaBodyGlow
        {
            TexturePath = "vapor",
            StripPath = "strip",
            FillColor = new Vector3(0.5f),
            FillStrength = 3f,
            TextureSpeed = new Vector2(0.25f, -0.25f),
            TextureScale = new Vector2(2f, 3f),
            WrapsAroundBody = true
        };

        var plain = BodyGlowConstants12.At(glow, 1f, 10f, 50f);
        var strip = BodyGlowConstants12.At(glow with { ColorFromStrip = true }, 1f, 10f, 50f);

        Assert.Equal(new Vector4(0.25f, 0.75f, 2f, 3f), plain.Uv);
        Assert.Equal(1.5f, plain.Fill.X);
        Assert.Equal(0.5f, strip.Fill.X);
        Assert.Equal(3f, strip.Shape.W);
        Assert.Equal(10f, plain.Shape.X);
        Assert.Equal(0.02f, plain.Shape.Y, 5);
        Assert.Equal(BodyGlowFlags.HasTexture | BodyGlowFlags.AroundBody | BodyGlowFlags.ColorFromStrip, strip.Flags);
    }

    [Fact]
    public void The_depth_of_a_see_through_body_changes_neither_color_nor_opacity_of_a_picture()
    {
        var blend = ReferencePipelineRecipe12.CreateCaptureBlendAttachment(1, 0);

        Assert.Equal((Blend.Zero, Blend.One), (blend.SourceBlend, blend.DestinationBlend));
        Assert.Equal((Blend.Zero, Blend.One), (blend.SourceBlendAlpha, blend.DestinationBlendAlpha));
    }

    private static BethesdaBodyGlow? Read(byte[] data, params (string Signature, string Path)[] textures)
    {
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(1, "EFSH", false,
            [.. textures.Select(static texture => (texture.Signature, EsmTestRecordBuilder.NullTermString(texture.Path))), ("DATA", data)]);
        return SkyrimBodyGlowScanner.Read(bytes, false, record);
    }

    /// <summary>A record that adds its light: source alpha (5) over one (2).</summary>
    private static byte[] Data()
    {
        var data = new byte[400];
        Whole(data, 4, 5);
        Whole(data, 92, 2);
        return data;
    }

    private static void Whole(byte[] data, int offset, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), value);

    private static void Number(byte[] data, int offset, float value) =>
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(offset), value);

    private static void Color(byte[] data, int offset, byte red, byte green, byte blue) =>
        (data[offset], data[offset + 1], data[offset + 2]) = (red, green, blue);
}
