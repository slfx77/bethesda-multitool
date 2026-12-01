using System.Text;

namespace BethesdaMultitool.Core.Formats.Tactics;

/// <summary>One property of a <see cref="TacticsPropertyBag" />: a name, a type code and its bytes.</summary>
/// <param name="Name">The authored property name, e.g. <c>Display Name</c>.</param>
/// <param name="Type">The type code; <see cref="TacticsPropertyValues" /> decodes the codes that are known.</param>
/// <param name="Value">The payload exactly as stored.</param>
internal readonly record struct TacticsProperty(string Name, uint Type, ReadOnlyMemory<byte> Value)
{
    /// <summary>The payload read as ASCII, for the many properties that hold text.</summary>
    public string AsText => Encoding.ASCII.GetString(Value.Span).TrimEnd('\0');
}

/// <summary>
///     A Fallout Tactics <c>.ent</c> / <c>.chr</c> property bag — the entity and character
///     definitions the game is built from. Original RE 2026-09-06; every Tactics reference is GPL,
///     so nothing is ported.
///     <para>
///         The container follows the family's <c>'&lt;tag&gt;' + NUL + ASCII version</c> framing:
///         <c>&lt;entity&gt;</c> version <c>'2'</c>, then a u32-length-prefixed type name (the
///         entity's class, e.g. <c>Actor</c>), then a <c>&lt;esh&gt;</c> block of version
///         <c>'1'</c> holding a u32 property count. A <c>&lt;character&gt;</c> file (version
///         <c>'1'</c>) is one flag byte and then a whole <c>&lt;entity&gt;</c>: <c>FUN_005e92a0</c>
///         reads the byte and takes the entity branch when it is 0, as it is on 39 of 39 retail
///         <c>.chr</c> files; any other flag is refused here.
///     </para>
///     <para>
///         ⚑ <b>Every property is SELF-DESCRIBING</b>:
///         <c>name + u32 type + u32 size + size bytes</c>. That is the whole format
///         — walking it consumes <b>1,498/1,498</b> <c>.ent</c> and <b>39/39</b> <c>.chr</c> files
///         of <c>entities_0.bos</c> exactly, 23,740 and 886 top-level properties respectively.
///     </para>
///     <para>
///         ⚑ <b>The type name and every property name follow the family's two string encodings</b>
///         (<see cref="TacticsCursor.String" />: bit 31 of the u32 length set is UTF-16LE). The 1.27
///         patch's loose <c>entities\items\Enhancers\*.ent</c> (doctorsBag, fieldMedicKit,
///         firstAidKit, paramedicsBag) write their type name and one property name WIDE; a reader
///         that takes every name as ASCII refuses those four, and they are the copies the game
///         loads (TAC-RECORDS-2, measured 2026-11-30: 1,537 of 1,537 winning copies walk).
///     </para>
///     <para>
///         ⛔ <b>No type-size table is needed, and building one is wasted work.</b> The backlog
///         called for one; it is unnecessary because <c>size</c> covers every payload including the
///         nested case. Type 11 was believed to be a special "recursive nested ESH" needing its own
///         walk — it does contain a nested block much of the time, but its <c>size</c> already spans
///         it, and special-casing it FAILS: treating type 11 as a literal nested <c>&lt;esh&gt;</c>
///         parses only 107 of the 1,498 files, while the flat reading parses all of them. The nested
///         block sits after the payload's own u32 length (<see cref="TacticsPropertyValues" />).
///     </para>
///     <para>
///         Names read as authored prose ("XP Reward", "Race Type", "Display Name", "Sprite"), which
///         is the oracle that the walk is aligned.
///     </para>
/// </summary>
internal sealed class TacticsPropertyBag
{
    /// <summary>The nested block tag that holds the properties.</summary>
    public const string BlockTag = "<esh>";

    /// <summary>The most properties one block may declare (as <see cref="TacticsCursor.Properties" />).</summary>
    public const int MaximumProperties = 4096;

    private TacticsPropertyBag(string name, string kind, byte? characterFlag, IReadOnlyList<TacticsProperty> properties)
    {
        Name = name;
        Kind = kind;
        CharacterFlag = characterFlag;
        Properties = properties;
    }

    /// <summary>Source file name, for messages.</summary>
    public string Name { get; }

    /// <summary>The bag's declared type name, e.g. <c>Actor</c>.</summary>
    public string Kind { get; }

    /// <summary>The flag byte a <c>&lt;character&gt;</c> file carries before its entity; null for an <c>&lt;entity&gt;</c> file.</summary>
    public byte? CharacterFlag { get; }

    /// <summary>Whether the bag came from a <c>&lt;character&gt;</c> file.</summary>
    public bool IsCharacter => CharacterFlag is not null;

    /// <summary>The properties, in file order.</summary>
    public IReadOnlyList<TacticsProperty> Properties { get; }

    /// <summary>Content probe: the family's tag framing.</summary>
    public static bool IsPropertyBag(ReadOnlySpan<byte> bytes)
    {
        return bytes.StartsWith("<entity>"u8) || bytes.StartsWith("<character>"u8);
    }

    /// <summary>Parses a bag, throwing <see cref="InvalidDataException" /> when it does not tile.</summary>
    public static TacticsPropertyBag Parse(ReadOnlyMemory<byte> bytes, string name)
    {
        if (!TryParse(bytes, name, out var bag, out var error))
        {
            throw new InvalidDataException(error);
        }

        return bag;
    }

    /// <summary>Parses a bag, reporting why rather than throwing.</summary>
    public static bool TryParse(
        ReadOnlyMemory<byte> bytes,
        string name,
        out TacticsPropertyBag bag,
        out string error)
    {
        ArgumentNullException.ThrowIfNull(name);
        bag = null!;
        if (!IsPropertyBag(bytes.Span))
        {
            error = $"{name}: does not open with an <entity> or <character> tag.";
            return false;
        }

        try
        {
            var cursor = new TacticsCursor(bytes, name);
            byte? characterFlag = null;
            if (bytes.Span.StartsWith("<character>"u8))
            {
                cursor.Tag("character");
                characterFlag = cursor.U8();
                if (characterFlag != 0)
                {
                    error = $"{name}: the <character> flag byte is {characterFlag}; only 0, an <entity> following, is read.";
                    return false;
                }
            }

            cursor.Tag("entity");
            var kind = cursor.String();
            var properties = ReadBlock(cursor);
            if (!cursor.AtEnd)
            {
                error = $"{name}: {properties.Count} properties end at {cursor.Position} of {cursor.Length} bytes.";
                return false;
            }

            bag = new TacticsPropertyBag(name, kind, characterFlag, properties);
            error = string.Empty;
            return true;
        }
        catch (InvalidDataException exception)
        {
            error = exception.Message;
            return false;
        }
    }

    /// <summary>
    ///     Parses a bare <c>&lt;esh&gt;</c> block (a type 11 payload's body), which must consume
    ///     <paramref name="bytes" /> exactly; names follow the bit-31 rule as in a whole bag.
    /// </summary>
    public static bool TryParseBlock(
        ReadOnlyMemory<byte> bytes,
        string name,
        out IReadOnlyList<TacticsProperty> properties,
        out string error)
    {
        ArgumentNullException.ThrowIfNull(name);
        properties = [];
        if (!bytes.Span.StartsWith("<esh>"u8))
        {
            error = $"{name}: does not open with an {BlockTag} tag.";
            return false;
        }

        try
        {
            var cursor = new TacticsCursor(bytes, name);
            var read = ReadBlock(cursor);
            if (!cursor.AtEnd)
            {
                error = $"{name}: {read.Count} properties end at {cursor.Position} of {cursor.Length} bytes.";
                return false;
            }

            properties = read;
            error = string.Empty;
            return true;
        }
        catch (InvalidDataException exception)
        {
            error = exception.Message;
            return false;
        }
    }

    /// <summary>The first property with this name, or null.</summary>
    public TacticsProperty? Find(string propertyName)
    {
        foreach (var property in Properties)
        {
            if (string.Equals(property.Name, propertyName, StringComparison.Ordinal))
            {
                return property;
            }
        }

        return null;
    }

    /// <summary>An <c>&lt;esh&gt;</c> block at the cursor: the tag, a u32 count, then each property.</summary>
    private static List<TacticsProperty> ReadBlock(TacticsCursor cursor)
    {
        cursor.Tag("esh");
        var count = cursor.Count(MaximumProperties, "property");
        var properties = new List<TacticsProperty>(count);
        for (var i = 0; i < count; i++)
        {
            var propertyName = cursor.String();
            var type = cursor.U32();
            var size = cursor.Count(int.MaxValue, $"property '{propertyName}' payload");
            properties.Add(new TacticsProperty(propertyName, type, cursor.Bytes(size, $"property '{propertyName}' payload")));
        }

        return properties;
    }
}
