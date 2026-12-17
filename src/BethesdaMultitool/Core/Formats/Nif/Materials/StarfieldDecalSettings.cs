using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Nif.Materials;

/// <summary>
///     The decal settings (<c>BSMaterial::DecalSettingsComponent</c>) of the material database: how strongly a material's
///     decals show, and which of the game's surface buffers they write.
/// </summary>
internal sealed class StarfieldDecalSettings
{
    // The color's three channels. The others are the bumps (bits 4 and 5), occlusion, roughness and metal (8 to 10) and
    // the glow (20 to 23). Inferred from the masks of the 700 materials that Starfield.esm places.
    private const uint ColorChannels = 7;

    private const int ObjectBytes = 13;

    private readonly Dictionary<uint, Fields> _fieldsByOwner = [];

    /// <summary>What one object says; null where it leaves the value to its parent.</summary>
    /// <param name="Opacity">How strongly the decals show, from 0 to 1.</param>
    /// <param name="WriteMask">The channels they write.</param>
    internal readonly record struct Fields(float? Opacity, uint? WriteMask)
    {
        /// <summary>Whether the decals change the color. Without it they only change how the surface shines.</summary>
        internal bool WritesColor => WriteMask is not { } mask || (mask & ColorChannels) != 0;
    }

    /// <summary>Keeps the settings of an object.</summary>
    /// <param name="owner">The object.</param>
    /// <param name="body">The component's bytes.</param>
    /// <param name="isDiff">Whether they hold only the fields that differ from the parent's, each after its number.</param>
    internal void Set(uint owner, ReadOnlySpan<byte> body, bool isDiff)
    {
        _fieldsByOwner[owner] = isDiff ? ReadDifferences(body) : ReadAll(body);
    }

    /// <summary>The settings of a material, with what it leaves open taken from its parents.</summary>
    /// <param name="root">The material's object.</param>
    /// <param name="getBaseObject">Gives the parent of an object, or 0.</param>
    internal Fields Resolve(uint root, Func<uint, uint> getBaseObject)
    {
        var found = new Fields();
        var seen = new HashSet<uint>();
        for (var current = root; current != 0 && seen.Add(current); current = getBaseObject(current))
        {
            if (_fieldsByOwner.TryGetValue(current, out var own))
            {
                found = new Fields(found.Opacity ?? own.Opacity, found.WriteMask ?? own.WriteMask);
            }
        }

        return found;
    }

    // The type, a byte that says whether it is a decal, the opacity and the mask.
    private static Fields ReadAll(ReadOnlySpan<byte> body)
    {
        return body.Length < ObjectBytes
            ? default
            : new Fields(
                Opacity(BinaryPrimitives.ReadSingleLittleEndian(body[5..])),
                BinaryPrimitives.ReadUInt32LittleEndian(body[9..]));
    }

    // The numbers rise in every one of the game's 1,305 components, so what follows the mask is never needed.
    private static Fields ReadDifferences(ReadOnlySpan<byte> body)
    {
        float? opacity = null;
        uint? mask = null;
        var rest = body.Length > 4 ? body[4..] : default;
        while (rest.Length >= 2)
        {
            var field = BinaryPrimitives.ReadUInt16LittleEndian(rest);
            rest = rest[2..];
            var size = field switch { 0 => 1, 1 or 2 => 4, _ => int.MaxValue };
            if (rest.Length < size)
            {
                break;
            }

            if (field == 1)
            {
                opacity = Opacity(BinaryPrimitives.ReadSingleLittleEndian(rest));
            }
            else if (field == 2)
            {
                mask = BinaryPrimitives.ReadUInt32LittleEndian(rest);
            }

            rest = rest[size..];
        }

        return new Fields(opacity, mask);
    }

    private static float? Opacity(float value)
    {
        return float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : null;
    }
}
