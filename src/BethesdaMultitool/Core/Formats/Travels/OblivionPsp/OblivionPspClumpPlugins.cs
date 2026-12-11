using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.RenderWare;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The two words of Bethesda's atomic plugin 0xA06, as its stream read 0x158438 stores them (a at +0x20, b at +0x24).
/// </summary>
/// <param name="A">The cull word: in place, a &gt; 0 draws two-sided; deferred, a != 0 does.</param>
/// <param name="B">The class word: 0 in place unless deferred, 1 to 0xFFFF deferred through table b, more in place.</param>
internal readonly record struct OblivionPspAtomicDrawWords(int A, int B);

/// <summary>What an atomic's extension carries for the Oblivion PSP draw.</summary>
/// <param name="Draw">The 0xA06 words, or null without the plugin.</param>
/// <param name="EmitterIndex">The 0xA07 word (0 or more makes a particle emitter), or null without the plugin.</param>
/// <param name="MatFx">The MatFX atomic word (0x120; 1 selects the MatFX pipeline), or null.</param>
internal sealed record OblivionPspAtomicPlugins(OblivionPspAtomicDrawWords? Draw, int? EmitterIndex, uint? MatFx);

/// <summary>What a geometry's extension carries for the Oblivion PSP draw.</summary>
/// <param name="Defer">The 0xA03 word (non-zero defers the atomic), or null without the plugin.</param>
/// <param name="Skin">Whether the geometry carries a skin (0x116): it draws through the skin pipeline.</param>
internal sealed record OblivionPspGeometryPlugins(uint? Defer, bool Skin);

/// <summary>A MatFX dual pass: the second slot of a DUALUVTRANSFORM material (effect type 4).</summary>
/// <param name="SourceBlend">The RenderWare source blend (5 = SRCALPHA in retail).</param>
/// <param name="DestinationBlend">The RenderWare destination blend (2 = ONE in retail).</param>
/// <param name="TextureName">The dual texture's name, or null when the pass names none.</param>
internal sealed record OblivionPspMatFxDualPass(uint SourceBlend, uint DestinationBlend, string? TextureName);

/// <summary>A material's MatFX plugin (0x120): its effect, its two slots' types and a dual pass.</summary>
/// <param name="Effect">The material's effect: 5 UVTRANSFORM, 6 DUALUVTRANSFORM in retail.</param>
/// <param name="SlotTypes">The slot types read (at most two; a slot whose data is not walked ends the list).</param>
/// <param name="Dual">The dual pass, or null.</param>
internal sealed record OblivionPspMatFx(uint Effect, IReadOnlyList<uint> SlotTypes, OblivionPspMatFxDualPass? Dual);

/// <summary>What a material's extension carries for the Oblivion PSP draw.</summary>
/// <param name="MatFx">The MatFX plugin, or null.</param>
/// <param name="Words">The words of Bethesda's material plugin 0xA01, or null without it.</param>
/// <param name="UvAnimations">The UV animations the RenderWare UV-animation plugin (0x135) names, by slot order.</param>
internal sealed record OblivionPspMaterialPlugins(OblivionPspMatFx? MatFx, IReadOnlyList<uint>? Words,
    IReadOnlyList<string> UvAnimations)
{
    /// <summary>The original slot mask of the named UV-animation bindings.</summary>
    public uint UvAnimationMask { get; init; }

    /// <summary>The 0xA01 third word, a UV-animation index (-1 none; 0x1599B8 binds it), or null without one.</summary>
    public int? UvAnimationIndex => Words is { Count: >= 3 } words ? unchecked((int)words[2]) : null;

    /// <summary>Whether a UV animation is bound to the material (an 0xA01 index of 0 or more, or a 0x135 name).</summary>
    public bool HasUvAnimation => UvAnimationIndex is >= 0 || UvAnimations.Count > 0;
}

/// <summary>
///     Decodes the plugin chunks of an Oblivion PSP clump that the placed-object draw reads, from the extension chunks
///     <see cref="RwClumpReader" /> keeps opaque. Little-endian.
/// </summary>
/// <remarks>
///     <para>
///         Layouts (placed-objects verifier VERDICT.txt section 5.1, claims 5, 12, 16 and 17; registrations read in all six
///         EBOOTs): atomic <c>0xA06</c> <c>{i32 a, i32 b}</c> (read 0x158438), atomic <c>0xA07</c> <c>{i32 index}</c> (read
///         0x16668C), atomic <c>0x120</c> MatFX <c>{u32 enabled}</c>, geometry <c>0xA03</c> <c>{u32 defer}</c> (register
///         0x15C534), material <c>0x120</c> MatFX <c>{u32 effect, then two slots: u32 type and its data}</c>, material
///         <c>0xA01</c> <c>{w0, w1, i32 UV-animation index}</c> (read 0x15CEA4), material <c>0x135</c> a STRUCT
///         <c>{u32 slot mask, a 32-byte name per set bit}</c>. Geometry <c>0x116</c> marks a skinned geometry.
///     </para>
///     <para>
///         A plugin whose payload is shorter than its fields is read as absent (no retail payload is). MatFX slot data is
///         walked for the types retail uses: 0 (none), 5 (UV transform, no data) and 4 (dual: source and destination
///         blend, a texture flag, then a TEXTURE chunk); any other type ends the walk.
///     </para>
/// </remarks>
internal static class OblivionPspClumpPlugins
{
    /// <summary>Bethesda's atomic draw plugin.</summary>
    public const uint AtomicDrawPlugin = 0xA06;

    /// <summary>Bethesda's atomic particle-emitter plugin.</summary>
    public const uint AtomicEmitterPlugin = 0xA07;

    /// <summary>Bethesda's geometry deferral plugin.</summary>
    public const uint GeometryDeferPlugin = 0xA03;

    /// <summary>Bethesda's material plugin.</summary>
    public const uint MaterialPlugin = 0xA01;

    /// <summary>RenderWare's MatFX plugin (atomic and material).</summary>
    public const uint MatFxPlugin = 0x120;

    /// <summary>RenderWare's UV-animation material plugin.</summary>
    public const uint UvAnimationPlugin = 0x135;

    /// <summary>The MatFX slot type with no data.</summary>
    public const uint MatFxNone = 0;

    /// <summary>The MatFX dual-pass slot type.</summary>
    public const uint MatFxDual = 4;

    /// <summary>The MatFX UV-transform effect and slot type.</summary>
    public const uint MatFxUvTransform = 5;

    /// <summary>The MatFX dual UV-transform effect (a UV transform slot and a dual slot).</summary>
    public const uint MatFxDualUvTransform = 6;

    /// <summary>The bytes of a UV-animation name in the 0x135 plugin.</summary>
    public const int UvAnimationNameLength = 32;

    /// <summary>The plugins of an atomic.</summary>
    /// <param name="atomic">The atomic.</param>
    /// <returns>Its plugins.</returns>
    public static OblivionPspAtomicPlugins Atomic(RwClumpAtomic atomic)
    {
        ArgumentNullException.ThrowIfNull(atomic);
        OblivionPspAtomicDrawWords? draw = null;
        int? emitter = null;
        uint? matFx = null;
        foreach (var plugin in atomic.Extensions)
        {
            var body = plugin.Payload.Span;
            if (plugin.Type == AtomicDrawPlugin && body.Length >= 2 * sizeof(int))
            {
                draw = new OblivionPspAtomicDrawWords(BinaryPrimitives.ReadInt32LittleEndian(body),
                    BinaryPrimitives.ReadInt32LittleEndian(body[sizeof(int)..]));
            }
            else if (plugin.Type == AtomicEmitterPlugin && body.Length >= sizeof(int))
            {
                emitter = BinaryPrimitives.ReadInt32LittleEndian(body);
            }
            else if (plugin.Type == MatFxPlugin && body.Length >= sizeof(uint))
            {
                matFx = BinaryPrimitives.ReadUInt32LittleEndian(body);
            }
        }

        return new OblivionPspAtomicPlugins(draw, emitter, matFx);
    }

    /// <summary>The plugins of a geometry.</summary>
    /// <param name="geometry">The geometry.</param>
    /// <returns>Its plugins.</returns>
    public static OblivionPspGeometryPlugins Geometry(RwClumpGeometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        uint? defer = null;
        var skin = false;
        foreach (var plugin in geometry.Extensions)
        {
            if (plugin.Type == GeometryDeferPlugin && plugin.Payload.Length >= sizeof(uint))
            {
                defer = BinaryPrimitives.ReadUInt32LittleEndian(plugin.Payload.Span);
            }
            else if (plugin.Type == RwChunk.SkinPlugin)
            {
                skin = true;
            }
        }

        return new OblivionPspGeometryPlugins(defer, skin);
    }

    /// <summary>The plugins of a material.</summary>
    /// <param name="material">The material.</param>
    /// <returns>Its plugins.</returns>
    public static OblivionPspMaterialPlugins Material(RwClumpMaterial material)
    {
        ArgumentNullException.ThrowIfNull(material);
        OblivionPspMatFx? matFx = null;
        uint[]? words = null;
        string[] animations = [];
        uint animationMask = 0;
        foreach (var plugin in material.Extensions)
        {
            var body = plugin.Payload.Span;
            if (plugin.Type == MatFxPlugin)
            {
                matFx = MatFx(body);
            }
            else if (plugin.Type == MaterialPlugin)
            {
                words = Words(body);
            }
            else if (plugin.Type == UvAnimationPlugin)
            {
                animations = UvAnimations(body, out animationMask);
            }
        }

        return new OblivionPspMaterialPlugins(matFx, words, animations) { UvAnimationMask = animationMask };
    }

    private static OblivionPspMatFx? MatFx(ReadOnlySpan<byte> body)
    {
        if (body.Length < sizeof(uint))
        {
            return null;
        }

        var effect = BinaryPrimitives.ReadUInt32LittleEndian(body);
        var slots = new List<uint>(2);
        OblivionPspMatFxDualPass? dual = null;
        var position = sizeof(uint);
        for (var slot = 0; slot < 2 && position <= body.Length - sizeof(uint); slot++)
        {
            var type = BinaryPrimitives.ReadUInt32LittleEndian(body[position..]);
            position += sizeof(uint);
            slots.Add(type);
            if (type == MatFxDual)
            {
                dual = DualPass(body, ref position);
                if (dual is null)
                {
                    break;
                }
            }
            else if (type is not (MatFxNone or MatFxUvTransform))
            {
                break;
            }
        }

        return new OblivionPspMatFx(effect, slots.AsReadOnly(), dual);
    }

    private static OblivionPspMatFxDualPass? DualPass(ReadOnlySpan<byte> body, ref int position)
    {
        if (position > body.Length - 3 * sizeof(uint))
        {
            return null;
        }

        var source = BinaryPrimitives.ReadUInt32LittleEndian(body[position..]);
        var destination = BinaryPrimitives.ReadUInt32LittleEndian(body[(position + sizeof(uint))..]);
        var textured = BinaryPrimitives.ReadUInt32LittleEndian(body[(position + 2 * sizeof(uint))..]);
        position += 3 * sizeof(uint);
        string? name = null;
        if (textured != 0 && RwChunk.TryRead(body, position, body.Length, out var texture) &&
            texture.Type == RwChunk.Texture)
        {
            name = TextureName(body, texture);
            position = texture.End;
        }

        return new OblivionPspMatFxDualPass(source, destination, name);
    }

    /// <summary>The first STRING child of a TEXTURE chunk, up to its NUL, or null.</summary>
    private static string? TextureName(ReadOnlySpan<byte> body, RwChunkHeader texture)
    {
        var position = texture.PayloadOffset;
        while (position < texture.End && RwChunk.TryRead(body, position, texture.End, out var child))
        {
            if (child.Type == RwChunk.String)
            {
                return Text(body.Slice(child.PayloadOffset, child.Size));
            }

            position = child.End;
        }

        return null;
    }

    private static uint[] Words(ReadOnlySpan<byte> body)
    {
        var words = new uint[body.Length / sizeof(uint)];
        for (var index = 0; index < words.Length; index++)
        {
            words[index] = BinaryPrimitives.ReadUInt32LittleEndian(body[(index * sizeof(uint))..]);
        }

        return words;
    }

    private static string[] UvAnimations(ReadOnlySpan<byte> body, out uint mask)
    {
        mask = 0;
        if (!RwChunk.TryRead(body, 0, body.Length, out var header) || header.Type != RwChunk.Struct ||
            header.Size < sizeof(uint))
        {
            return [];
        }

        var content = body.Slice(header.PayloadOffset, header.Size);
        mask = BinaryPrimitives.ReadUInt32LittleEndian(content);
        var names = new List<string>();
        var position = sizeof(uint);
        for (var bit = 0; bit < 32 && position <= content.Length - UvAnimationNameLength; bit++)
        {
            if ((mask & (1u << bit)) == 0)
            {
                continue;
            }

            names.Add(Text(content.Slice(position, UvAnimationNameLength)));
            position += UvAnimationNameLength;
        }

        return names.ToArray();
    }

    private static string Text(ReadOnlySpan<byte> field)
    {
        var nul = field.IndexOf((byte)0);
        return Encoding.Latin1.GetString(nul < 0 ? field : field[..nul]);
    }
}
