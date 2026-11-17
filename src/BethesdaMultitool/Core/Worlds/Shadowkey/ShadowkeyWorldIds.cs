using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;

namespace BethesdaMultitool.Core.Worlds.Shadowkey;

/// <summary>
///     The stable identities of the Shadowkey world catalog, each derived from the zone's file stem, never from enumeration
///     order: <c>shadowkey/zone/azra</c> is the zone's entry, its document, its frame and its model key.
/// </summary>
/// <remarks>
///     <para>
///         A placement's model key is a pack slot at a skin and frame (<see cref="Slot" />,
///         <c>shadowkey/slot/&lt;slot&gt;/skin/&lt;skin&gt;[/frame/&lt;f&gt;]</c>), the Placement-shape document the world
///         source builds from the install's pack; one spelling per variant (no leading zeros, no frame-0 suffix).
///     </para>
///     <para>
///         An effect's model key is its billboard (<see cref="Billboard" />,
///         <c>shadowkey/billboard/&lt;slot&gt;/hw/&lt;hw&gt;/hh/&lt;hh&gt;/blend/&lt;t&gt;</c>): the creation slot of
///         <c>global.spr</c>, the size rule's two half extents and the blend's number 1 to 4; one spelling (no sign, no
///         leading zero), so one key per distinct picture, size and blend.
///     </para>
///     The stem is lower-cased, as <c>ShadowkeyRecordSource</c>'s name hash normalizes it: the zone files of one zone share
///     one stem whatever case the install spells it in (retail ships every file name in lower case, while the <c>.zmp</c>
///     headers spell four zones in mixed case, <c>Crypt3</c>, <c>GhstPass</c>, <c>GlacierCrawl</c> and <c>LothCav</c>).
/// </remarks>
internal static class ShadowkeyWorldIds
{
    /// <summary>The prefix of zone entries, documents, frames and model keys.</summary>
    public const string ZonePrefix = "shadowkey/zone/";

    /// <summary>The prefix of a placement's model key.</summary>
    public const string SlotPrefix = "shadowkey/slot/";

    /// <summary>The prefix of an effect's model key.</summary>
    public const string BillboardPrefix = "shadowkey/billboard/";

    /// <summary>The one root group: every zone.</summary>
    public const string ZonesGroup = "shadowkey.zones";

    /// <summary>The identity of a zone.</summary>
    /// <param name="stem">The zone's file stem (any case).</param>
    /// <returns>The identity.</returns>
    public static string Zone(string stem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stem);
        return ZonePrefix + Key(stem);
    }

    /// <summary>The lower-case key of a stem, the part of the identity after the prefix.</summary>
    /// <param name="stem">The stem.</param>
    /// <returns>The key.</returns>
    public static string Key(string stem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stem);
        return stem.ToLowerInvariant();
    }

    /// <summary>The model key of a pack slot at a skin and frame (see the type remarks).</summary>
    /// <param name="slot">The pack slot.</param>
    /// <param name="skin">The 0-based skin.</param>
    /// <param name="frame">The frame; 0 adds no suffix.</param>
    /// <returns>The key.</returns>
    public static string Slot(int slot, int skin, int frame = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(slot);
        ArgumentOutOfRangeException.ThrowIfNegative(skin);
        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        return frame == 0
            ? string.Create(CultureInfo.InvariantCulture, $"{SlotPrefix}{slot}/skin/{skin}")
            : string.Create(CultureInfo.InvariantCulture, $"{SlotPrefix}{slot}/skin/{skin}/frame/{frame}");
    }

    /// <summary>
    ///     The slot, skin and frame a model key names, or false for a key that is not in <see cref="Slot" />'s one
    ///     spelling (a leading zero, a sign, a frame-0 suffix and any other text are refused).
    /// </summary>
    /// <param name="modelKey">A model key.</param>
    /// <param name="slot">The slot on success.</param>
    /// <param name="skin">The skin on success.</param>
    /// <param name="frame">The frame on success.</param>
    /// <returns>True for a canonical slot key.</returns>
    public static bool TryParseSlot(string modelKey, out int slot, out int skin, out int frame)
    {
        ArgumentNullException.ThrowIfNull(modelKey);
        slot = 0;
        skin = 0;
        frame = 0;
        if (!modelKey.StartsWith(SlotPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var parts = modelKey[SlotPrefix.Length..].Split('/');
        if ((parts.Length != 3 && parts.Length != 5) || parts[1] != "skin" ||
            (parts.Length == 5 && parts[3] != "frame") ||
            !TryNumber(parts[0], out var s) || !TryNumber(parts[2], out var k))
        {
            return false;
        }

        var f = 0;
        if (parts.Length == 5 && (!TryNumber(parts[4], out f) || f == 0))
        {
            return false;
        }

        if (!string.Equals(Slot(s, k, f), modelKey, StringComparison.Ordinal))
        {
            return false;
        }

        (slot, skin, frame) = (s, k, f);
        return true;
    }

    /// <summary>The model key of an effect's billboard (see the type remarks).</summary>
    /// <param name="slot">The creation slot of <c>global.spr</c>.</param>
    /// <param name="halfWidth">The size rule's half width, 1 or more.</param>
    /// <param name="halfHeight">The size rule's half height, 1 or more.</param>
    /// <param name="blend">The blend, one that draws (1 to 4).</param>
    /// <returns>The key.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The slot is negative, a half extent is 0 or less, or the blend draws nothing.</exception>
    public static string Billboard(int slot, int halfWidth, int halfHeight, ShadowkeyBillboardBlend blend)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(slot);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(halfWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(halfHeight);
        var number = (int)blend;
        if (number < (int)ShadowkeyBillboardBlend.Quarter || number > (int)ShadowkeyBillboardBlend.Opaque)
        {
            throw new ArgumentOutOfRangeException(nameof(blend), blend, "A billboard key needs a blend that draws.");
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"{BillboardPrefix}{slot}/hw/{halfWidth}/hh/{halfHeight}/blend/{number}");
    }

    /// <summary>
    ///     The slot, half extents and blend a model key names, or false for a key that is not in <see cref="Billboard" />'s
    ///     one spelling (a leading zero, a sign, a half extent of 0, a blend outside 1 to 4 and any other text are refused).
    /// </summary>
    /// <param name="modelKey">A model key.</param>
    /// <param name="slot">The slot on success.</param>
    /// <param name="halfWidth">The half width on success.</param>
    /// <param name="halfHeight">The half height on success.</param>
    /// <param name="blend">The blend on success.</param>
    /// <returns>True for a canonical billboard key.</returns>
    public static bool TryParseBillboard(string modelKey, out int slot, out int halfWidth, out int halfHeight,
        out ShadowkeyBillboardBlend blend)
    {
        ArgumentNullException.ThrowIfNull(modelKey);
        slot = 0;
        halfWidth = 0;
        halfHeight = 0;
        blend = ShadowkeyBillboardBlend.NotDrawn;
        if (!modelKey.StartsWith(BillboardPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var parts = modelKey[BillboardPrefix.Length..].Split('/');
        if (parts.Length != 7 || parts[1] != "hw" || parts[3] != "hh" || parts[5] != "blend" ||
            !TryNumber(parts[0], out var s) || !TryNumber(parts[2], out var w) || !TryNumber(parts[4], out var h) ||
            !TryNumber(parts[6], out var t) || w == 0 || h == 0 || t < (int)ShadowkeyBillboardBlend.Quarter ||
            t > (int)ShadowkeyBillboardBlend.Opaque)
        {
            return false;
        }

        var parsed = (ShadowkeyBillboardBlend)t;
        if (!string.Equals(Billboard(s, w, h, parsed), modelKey, StringComparison.Ordinal))
        {
            return false;
        }

        (slot, halfWidth, halfHeight, blend) = (s, w, h, parsed);
        return true;
    }

    /// <summary>The key a model key names, or false for a key that is not a zone's identity.</summary>
    /// <param name="modelKey">A model key.</param>
    /// <param name="key">The lower-case stem on success.</param>
    /// <returns>True for <c>shadowkey/zone/STEM</c>.</returns>
    public static bool TryParseZone(string modelKey, [NotNullWhen(true)] out string? key)
    {
        ArgumentNullException.ThrowIfNull(modelKey);
        key = null;
        if (!modelKey.StartsWith(ZonePrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var rest = modelKey[ZonePrefix.Length..];
        if (rest.Length == 0 || rest.Contains('/', StringComparison.Ordinal))
        {
            return false;
        }

        key = rest;
        return true;
    }

    /// <summary>A nonnegative decimal number with no sign and no leading zero.</summary>
    private static bool TryNumber(string text, out int value)
    {
        value = 0;
        return text.Length > 0 && text.All(char.IsAsciiDigit) && (text.Length == 1 || text[0] != '0') &&
               int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }
}
