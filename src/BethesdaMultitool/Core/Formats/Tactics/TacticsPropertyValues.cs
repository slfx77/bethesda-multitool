using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Tactics;

/// <summary>What a decoded <see cref="TacticsProperty" /> holds (<see cref="TacticsPropertyValues.Decode" />).</summary>
internal enum TacticsValueKind
{
    /// <summary>A value of a known type: a flag, a number, a text or a compound written as text.</summary>
    Scalar,

    /// <summary>A whole <c>&lt;entity&gt;</c> (or <c>&lt;character&gt;</c>) file stored inside a text property.</summary>
    Entity,

    /// <summary>A type 11 block whose body is a nested <c>&lt;esh&gt;</c>.</summary>
    Block,

    /// <summary>A type 11 block whose body is empty.</summary>
    Empty,

    /// <summary>Bytes of a type, or a shape, no rule here reads.</summary>
    Raw
}

/// <summary>A decoded property payload: one of the shapes of <see cref="TacticsValueKind" />.</summary>
/// <param name="Kind">The shape.</param>
/// <param name="Scalar">A <see cref="TacticsValueKind.Scalar" />'s value: bool, byte, float, int or string.</param>
/// <param name="Entity">An <see cref="TacticsValueKind.Entity" />'s bag.</param>
/// <param name="Children">A <see cref="TacticsValueKind.Block" />'s properties.</param>
/// <param name="Raw">A <see cref="TacticsValueKind.Raw" /> payload (a type 11 block's body without its length).</param>
internal sealed record TacticsPropertyValue(
    TacticsValueKind Kind,
    object? Scalar,
    TacticsPropertyBag? Entity,
    IReadOnlyList<TacticsProperty>? Children,
    ReadOnlyMemory<byte> Raw);

/// <summary>
///     A property that holds a whole entity, as a record field stores it: its class, written as the class
///     (<see cref="ToString" />), so a field list prints <c>Weapon</c>. The entity's own properties are fields of their
///     own under the property's name.
/// </summary>
/// <param name="Class">The embedded entity's type name, e.g. <c>Weapon</c>.</param>
internal sealed record TacticsEntityReference(string Class)
{
    /// <inheritdoc />
    public override string ToString()
    {
        return Class;
    }
}

/// <summary>
///     A payload no rule reads, as a record field stores it: its type code and its bytes, written as the code in
///     brackets and the bytes in hex (<c>[6] 00 00 80 3F ...</c>), the first <see cref="ShownBytes" /> of a longer one
///     followed by its length. Two payloads are equal when their codes and bytes are.
/// </summary>
/// <param name="Type">The property's type code.</param>
/// <param name="Bytes">The payload (a type 11 block's body without its length).</param>
internal sealed record TacticsRawPayload(uint Type, byte[] Bytes)
{
    /// <summary>Bytes a written payload shows before it gives its length instead.</summary>
    public const int ShownBytes = 32;

    /// <summary>The bytes in hex, the first <see cref="ShownBytes" /> of a longer payload.</summary>
    public string Hex
    {
        get
        {
            var shown = Math.Min(Bytes.Length, ShownBytes);
            var builder = new StringBuilder(shown * 3);
            for (var i = 0; i < shown; i++)
            {
                if (i > 0)
                {
                    builder.Append(' ');
                }

                builder.Append(Bytes[i].ToString("X2", CultureInfo.InvariantCulture));
            }

            return builder.ToString();
        }
    }

    /// <inheritdoc />
    public bool Equals(TacticsRawPayload? other)
    {
        return other is not null && Type == other.Type && Bytes.AsSpan().SequenceEqual(other.Bytes);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Type);
        hash.AddBytes(Bytes);
        return hash.ToHashCode();
    }

    /// <inheritdoc />
    public override string ToString()
    {
        var code = "[" + Type.ToString(CultureInfo.InvariantCulture) + "]";
        return Bytes.Length <= ShownBytes
            ? code + " " + Hex
            : code + " " + Hex + " ... (" + Bytes.Length.ToString(CultureInfo.InvariantCulture) + ")";
    }
}

/// <summary>
///     The payload rules of the <c>&lt;esh&gt;</c> property type codes (TAC-RECORDS-2). Original RE 2026-11-30 off
///     BOS.exe's own registration calls and the retail data; every Tactics reference is GPL, so nothing is ported.
///     <para>
///         ⚑ <b>The code is the registration's own argument.</b> Each entity class registers its properties with one
///         helper per C++ type, passing the code: the flag helper <c>FUN_005f4760</c> passes 1 (<c>bound</c>,
///         <c>Broken</c>, <c>On Off switch</c>), the float helper <c>FUN_005f6010</c> 2 (<c>Next Engine Think</c>,
///         <c>Radius (meters)</c>; the test class's <c>rtest</c> defaults to 3.5), the integer helper
///         <c>FUN_005f7890</c> 3 (<c>motileflags</c>, <c>sequenceIndex</c>, <c>Rate of change (ms)</c>) and the string
///         helper <c>FUN_005ed2d0</c> the code it is handed: 4 for <c>Display Name</c>, <c>Item Type</c>,
///         <c>Tag Name</c> and <c>EntPath</c>, 8 for <c>Sprite</c> (<c>FUN_005e3450</c>, the base entity;
///         <c>FUN_0059c1c0</c>, the light). The color helper <c>FUN_0059d6d0</c> (<c>Color1</c>, <c>Color2</c>) copies a
///         three-dword default and the rect helper <c>FUN_005e8a20</c> (<c>ImageRect</c>) a four-dword one.
///     </para>
///     <para>
///         The retail census (1,537 template bags and the 116 mounted missions' 5,164 trigger objects, measured
///         2026-11-30) fits each rule on every payload of its code: 1 is one byte (550 + 1,025), 2 and 3 four bytes, 5
///         twelve (181, three finite floats), 13 forty-eight (the <c>frame</c>,
///         <see cref="TacticsWorldEntity.TryGetFrame" />), 14 sixteen with left &lt;= right and top &lt;= bottom (1,470
///         of 1,470). The text codes 4, 8, 9, 19, 21 and 26 hold a u32 length and that many bytes (the bit-31 rule of
///         <see cref="TacticsCursor" />); 9, 19, 21 and 26 by the data alone (choice lists, a unit's tag name, a zone,
///         a sound file). 18 is the qualified number <c>FUN_005ec730</c> tests: a mode byte (0 less than, 1 more than,
///         2 equal; any other mode fails "invalid qualified number mode") and two shorts the test draws a number
///         between (409 of 409 retail payloads have mode 0 to 2 and two equal shorts). 20 holds two such strings (549 of
///         549: <c>Deaths</c> and <c>smallGuns</c>). 11 is a u32 length and a body: an <c>&lt;esh&gt;</c> block that tiles
///         (41,919 in the templates, embedded entities included), an empty body (34,333), or the binary <c>esbin</c>
///         state, kept as bytes.
///     </para>
///     <para>
///         ⚑ <b>A text payload may be a whole entity file.</b> <c>Inventory</c>, <c>Attached</c>, <c>Hand1</c>,
///         <c>Hand2</c>, <c>Armour</c>, <c>unarmedSlot1</c>/<c>2</c> and an inventory's <c>ILink0</c>...<c>ILinkN</c>
///         are code 4 and hold <c>&lt;entity&gt;</c> + class + <c>&lt;esh&gt;</c>: 3,464 in the templates, every one
///         a bag that tiles, 2,232 of them with their own <c>EntPath</c> (2,226 naming a template of the mount).
///     </para>
///     <para>
///         ⚠ A flag byte is not always 0 or 1: <c>Is RecruitMaster</c> stores 229 and <c>Is QuarterMaster</c> 255 on 17
///         templates each, and 11 other flags hold other bytes. How the game tests such a byte is not read, so it stays
///         the stored number. Code 6 (20 bytes: <c>Hair</c>, <c>Team</c>, <c>Base</c>, <c>Skin</c>; 790 payloads), 17
///         (2 bytes: <c>Player</c>), 22 (5 bytes, an unnamed <c>Set Timer</c> property) and any payload whose size does
///         not fit its code's rule stay raw bytes.
///     </para>
/// </summary>
internal static class TacticsPropertyValues
{
    /// <summary>A flag: one byte (<c>FUN_005f4760</c>).</summary>
    public const uint FlagType = 1;

    /// <summary>A float (<c>FUN_005f6010</c>).</summary>
    public const uint FloatType = 2;

    /// <summary>A 32-bit integer (<c>FUN_005f7890</c>).</summary>
    public const uint IntegerType = 3;

    /// <summary>A text (<c>FUN_005ed2d0</c> with 4).</summary>
    public const uint TextType = 4;

    /// <summary>Three floats (<c>FUN_0059d6d0</c>, the color helper).</summary>
    public const uint ColorType = 5;

    /// <summary>A sprite path (<c>FUN_005ed2d0</c> with 8).</summary>
    public const uint SpriteType = 8;

    /// <summary>A text from a choice list (data only).</summary>
    public const uint ChoiceType = 9;

    /// <summary>A u32 length and a body: a nested block, nothing, or binary state.</summary>
    public const uint BlockType = 11;

    /// <summary>A 3 x 3 rotation and a translation, twelve floats.</summary>
    public const uint FrameType = 13;

    /// <summary>Four 32-bit integers, left, top, right, bottom (<c>FUN_005e8a20</c>).</summary>
    public const uint RectType = 14;

    /// <summary>A mode byte and two shorts (<c>FUN_005ec730</c>).</summary>
    public const uint ComparisonType = 18;

    /// <summary>A unit's tag name (data only).</summary>
    public const uint UnitType = 19;

    /// <summary>Two texts (data only).</summary>
    public const uint TextPairType = 20;

    /// <summary>A zone's name (data only).</summary>
    public const uint ZoneType = 21;

    /// <summary>A sound file (data only).</summary>
    public const uint SoundType = 26;

    /// <summary>Levels of embedded entities and nested blocks decoded before a payload stays raw (retail: 4).</summary>
    public const int MaximumDepth = 16;

    /// <summary>Whether a code holds a length-prefixed text.</summary>
    public static bool IsTextType(uint type)
    {
        return type is TextType or SpriteType or ChoiceType or UnitType or ZoneType or SoundType;
    }

    /// <summary>
    ///     Decodes <paramref name="property" />'s payload by its type code (see the type remarks). A payload whose
    ///     size does not fit its code's rule, and every code not named here, is <see cref="TacticsValueKind.Raw" />.
    /// </summary>
    /// <param name="property">The property.</param>
    /// <param name="depth">
    ///     The level the property sits at (0 for a bag's own); at <see cref="MaximumDepth" /> an embedded entity is
    ///     read as text and a nested block as raw bytes.
    /// </param>
    /// <returns>The decoded value.</returns>
    public static TacticsPropertyValue Decode(in TacticsProperty property, int depth = 0)
    {
        var value = property.Value;
        var span = value.Span;
        switch (property.Type)
        {
            case FlagType when span.Length == 1:
                return Scalar(span[0] switch
                {
                    0 => false,
                    1 => true,
                    _ => (object)span[0]
                });
            case FloatType when span.Length == 4:
                return Scalar(BinaryPrimitives.ReadSingleLittleEndian(span));
            case IntegerType when span.Length == 4:
                return Scalar(BinaryPrimitives.ReadInt32LittleEndian(span));
            case ColorType when span.Length == 12:
                return Scalar(Floats(span, 3, ", "));
            case BlockType:
                return Block(property, depth);
            case FrameType when span.Length == 48:
                return Scalar(Frame(span));
            case RectType when span.Length == 16:
                return Scalar(string.Join(", ",
                    BinaryPrimitives.ReadInt32LittleEndian(span).ToString(CultureInfo.InvariantCulture),
                    BinaryPrimitives.ReadInt32LittleEndian(span[4..]).ToString(CultureInfo.InvariantCulture),
                    BinaryPrimitives.ReadInt32LittleEndian(span[8..]).ToString(CultureInfo.InvariantCulture),
                    BinaryPrimitives.ReadInt32LittleEndian(span[12..]).ToString(CultureInfo.InvariantCulture)));
            case ComparisonType when span.Length == 5 && span[0] <= 2:
                return Scalar(Comparison(span));
            case TextPairType when TryTextPair(value, out var pair):
                return Scalar(pair);
        }

        if (IsTextType(property.Type))
        {
            if (depth < MaximumDepth && TryEntity(property, out var entity))
            {
                return new TacticsPropertyValue(TacticsValueKind.Entity, null, entity, null, default);
            }

            if (TryText(span, out var text))
            {
                return Scalar(text);
            }
        }

        return new TacticsPropertyValue(TacticsValueKind.Raw, null, null, null, value);
    }

    /// <summary>
    ///     A text payload: a u32 length with bit 31 clear and that many ASCII bytes, or with bit 31 set and that many
    ///     UTF-16LE code units, filling the payload exactly.
    /// </summary>
    public static bool TryText(ReadOnlySpan<byte> payload, out string text)
    {
        text = string.Empty;
        if (payload.Length < 4)
        {
            return false;
        }

        var prefix = BinaryPrimitives.ReadUInt32LittleEndian(payload);
        var body = payload[4..];
        if ((prefix & TacticsCursor.WideStringFlag) != 0)
        {
            if ((long)(prefix & ~TacticsCursor.WideStringFlag) * 2 != body.Length)
            {
                return false;
            }

            text = Encoding.Unicode.GetString(body);
            return true;
        }

        if (prefix != (uint)body.Length)
        {
            return false;
        }

        text = Encoding.ASCII.GetString(body);
        return true;
    }

    private static TacticsPropertyValue Scalar(object value)
    {
        return new TacticsPropertyValue(TacticsValueKind.Scalar, value, null, null, default);
    }

    private static TacticsPropertyValue Block(in TacticsProperty property, int depth)
    {
        var value = property.Value;
        if (value.Length < 4 || BinaryPrimitives.ReadUInt32LittleEndian(value.Span) != (uint)(value.Length - 4))
        {
            return new TacticsPropertyValue(TacticsValueKind.Raw, null, null, null, value);
        }

        var body = value[4..];
        if (body.IsEmpty)
        {
            return new TacticsPropertyValue(TacticsValueKind.Empty, null, null, null, default);
        }

        if (depth < MaximumDepth && TacticsPropertyBag.TryParseBlock(body, property.Name, out var children, out _))
        {
            return new TacticsPropertyValue(TacticsValueKind.Block, null, null, children, default);
        }

        return new TacticsPropertyValue(TacticsValueKind.Raw, null, null, null, body);
    }

    private static bool TryEntity(in TacticsProperty property, out TacticsPropertyBag entity)
    {
        entity = null!;
        var value = property.Value;
        if (value.Length < 4 || BinaryPrimitives.ReadUInt32LittleEndian(value.Span) != (uint)(value.Length - 4))
        {
            return false;
        }

        var body = value[4..];
        return (body.Span.StartsWith("<entity>\0"u8) || body.Span.StartsWith("<character>\0"u8))
               && TacticsPropertyBag.TryParse(body, property.Name, out entity, out _);
    }

    private static bool TryTextPair(ReadOnlyMemory<byte> payload, out string pair)
    {
        pair = string.Empty;
        try
        {
            var cursor = new TacticsCursor(payload, "text pair");
            var first = cursor.String();
            var second = cursor.String();
            if (!cursor.AtEnd)
            {
                return false;
            }

            pair = first + "; " + second;
            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    /// <summary>"&lt; 60", "&gt; 0", "= 1"; two different shorts are a range, "&lt; 2..5".</summary>
    private static string Comparison(ReadOnlySpan<byte> payload)
    {
        var first = BinaryPrimitives.ReadInt16LittleEndian(payload[1..]);
        var second = BinaryPrimitives.ReadInt16LittleEndian(payload[3..]);
        var low = Math.Min(first, second).ToString(CultureInfo.InvariantCulture);
        var high = Math.Max(first, second).ToString(CultureInfo.InvariantCulture);
        var symbol = payload[0] switch
        {
            0 => "<",
            1 => ">",
            _ => "="
        };
        return symbol + " " + (first == second ? low : low + ".." + high);
    }

    /// <summary>The rotation's three rows and the translation, each three numbers, rows joined by "; ".</summary>
    private static string Frame(ReadOnlySpan<byte> payload)
    {
        var rows = new string[4];
        for (var row = 0; row < 4; row++)
        {
            rows[row] = Floats(payload[(row * 12)..], 3, " ");
        }

        return string.Join("; ", rows);
    }

    private static string Floats(ReadOnlySpan<byte> payload, int count, string separator)
    {
        var parts = new string[count];
        for (var i = 0; i < count; i++)
        {
            parts[i] = BinaryPrimitives.ReadSingleLittleEndian(payload[(i * 4)..])
                .ToString("0.###", CultureInfo.InvariantCulture);
        }

        return string.Join(separator, parts);
    }
}
