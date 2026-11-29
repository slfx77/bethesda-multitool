using System.Globalization;
using System.Text;
using System.Xml;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     Reads the Oblivion PSP member <c>journaldata.xml</c> whole, in exactly its measured shape
///     (<see cref="OblivionPspJournalLayout" />), or refuses it with one sentence; never partially
///     (docs/formats/reference/oblivion-psp.md, "Oblivion PSP: items, rules and icons", the journal bullet). A plain-text
///     ASCII member: it holds no binary number, so the PSP's little-endian order (unlike the big-endian J2ME titles) does
///     not apply to it.
/// </summary>
/// <remarks>
///     <para>
///         First a size check and one pass over the bytes: a byte of 0x80 or more, a control byte other than a tab or a
///         line break, and any '&amp;' are refused, so no value the reader returns can differ from the stored bytes by an
///         entity, a character reference or an encoding. Then one forward pass of <see cref="XmlReader" /> over the ASCII
///         text, with document type definitions prohibited, no resolver and the size bound plus one as its character bound.
///     </para>
///     <para>
///         Bounds: the member at most <see cref="OblivionPspJournalLayout.MaximumMemberBytes" /> bytes (the record source
///         checks the archive record's size before reading), at most <see cref="OblivionPspJournalLayout.MaximumEntries" />
///         entries, a value at most <see cref="OblivionPspJournalLayout.MaximumValueLength" /> characters of letters,
///         digits and '_'. Every read consumes input, so the walk ends within the text's length.
///     </para>
/// </remarks>
internal static class OblivionPspJournalReader
{
    private const string MeasuredOrder = "ITEMNAME, ITEMDESC, ICONTEX, TYPE, STYLE";

    /// <summary>Reads the member's bytes whole, or refuses them with one sentence.</summary>
    /// <param name="bytes">The member's bytes, the archive record's own size.</param>
    /// <param name="error">The refusal sentence, or null when read.</param>
    /// <returns>The journal, or null when refused.</returns>
    public static OblivionPspJournal? TryRead(ReadOnlySpan<byte> bytes, out string? error)
    {
        return TryRead(bytes, OblivionPspJournalLayout.MaximumMemberBytes, OblivionPspJournalLayout.MaximumEntries,
            out error);
    }

    /// <summary>
    ///     <see cref="TryRead(ReadOnlySpan{byte}, out string)" /> with the bounds given (tests).
    /// </summary>
    /// <param name="bytes">The member's bytes.</param>
    /// <param name="maximumBytes">The most bytes taken.</param>
    /// <param name="maximumEntries">The most entries taken.</param>
    /// <param name="error">The refusal sentence, or null when read.</param>
    /// <returns>The journal, or null when refused.</returns>
    internal static OblivionPspJournal? TryRead(ReadOnlySpan<byte> bytes, int maximumBytes, int maximumEntries,
        out string? error)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumBytes, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumEntries, 1);
        error = CheckBytes(bytes, maximumBytes);
        if (error is not null)
        {
            return null;
        }

        var text = Encoding.ASCII.GetString(bytes);
        try
        {
            return Walk(text, maximumBytes, maximumEntries, out error);
        }
        catch (XmlException exception)
        {
            // The message is localized; only its position is kept.
            error = string.Create(CultureInfo.InvariantCulture,
                $"The member is not well-formed XML (line {exception.LineNumber}, position {exception.LinePosition}).");
            return null;
        }
    }

    /// <summary>The sentence of a member over the size bound.</summary>
    /// <param name="size">The member's size in bytes.</param>
    /// <param name="maximumBytes">The bound.</param>
    /// <returns>The sentence.</returns>
    internal static string SizeRefusal(long size, long maximumBytes)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"The member is {size:N0} bytes; the journal reader reads at most {maximumBytes:N0}.");
    }

    /// <summary>The size and byte checks, in one pass over the bytes; null when every byte passes.</summary>
    private static string? CheckBytes(ReadOnlySpan<byte> bytes, int maximumBytes)
    {
        if (bytes.Length > maximumBytes)
        {
            return SizeRefusal(bytes.Length, maximumBytes);
        }

        if (bytes.Length == 0)
        {
            return "The member is empty.";
        }

        // Bound: the member's length.
        for (var offset = 0; offset < bytes.Length; offset++)
        {
            var b = bytes[offset];
            if (b >= 0x80)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"The byte 0x{b:X2} at offset {offset:N0} is not ASCII; every measured journal member is ASCII, and how the game hashes other bytes is not read.");
            }

            if ((b < 0x20 && b is not (0x09 or 0x0A or 0x0D)) || b == 0x7F)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"The byte 0x{b:X2} at offset {offset:N0} is a control byte; a journal member holds printable ASCII, tabs and line breaks only.");
            }

            if (b == (byte)'&')
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"The member holds '&' at offset {offset:N0}; no measured journal member holds an entity or character reference, and what the game's parser does with one is not read.");
            }
        }

        return null;
    }

    private static OblivionPspJournal? Walk(string text, int maximumBytes, int maximumEntries, out string? error)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            // One more than the byte bound, which the byte check already enforces: a member exactly at the bound is
            // never refused by this second guard.
            MaxCharactersInDocument = maximumBytes + 1L,
            IgnoreComments = false,
            IgnoreProcessingInstructions = false,
            IgnoreWhitespace = false,
            CheckCharacters = true,
            ConformanceLevel = ConformanceLevel.Document
        };
        using var source = new StringReader(text);
        using var reader = XmlReader.Create(source, settings);
        var walker = new Walker(maximumEntries);
        // Bound: every Read consumes input, so at most one node per character of the text.
        while (reader.Read())
        {
            error = walker.Visit(reader);
            if (error is not null)
            {
                return null;
            }
        }

        error = null;
        return new OblivionPspJournal(text.Length, walker.Entries.AsReadOnly());
    }

    /// <summary>The line of the reader's node, from 1; 0 when the reader keeps no line information.</summary>
    private static int Line(XmlReader reader)
    {
        return reader is IXmlLineInfo info ? info.LineNumber : 0;
    }

    /// <summary>A count and its noun, singular for 1.</summary>
    private static string Count(long count, string one, string many)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{count:N0} {(count == 1 ? one : many)}");
    }

    /// <summary>A node other than an element or white space, with its article.</summary>
    private static string KindOf(XmlNodeType nodeType)
    {
        return nodeType switch
        {
            XmlNodeType.Comment => "a comment",
            XmlNodeType.ProcessingInstruction => "a processing instruction",
            XmlNodeType.XmlDeclaration => "an XML declaration",
            XmlNodeType.CDATA => "a CDATA section",
            XmlNodeType.Text => "a text",
            _ => "an unexpected"
        };
    }

    private static bool IsValueCharacter(char c)
    {
        return c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_';
    }

    /// <summary>The place of a field element in the measured order, or -1 for any other name.</summary>
    private static int FieldPlace(string name)
    {
        var fields = OblivionPspJournalLayout.FieldElements;
        for (var place = 0; place < fields.Count; place++)
        {
            if (string.Equals(fields[place], name, StringComparison.Ordinal))
            {
                return place;
            }
        }

        return -1;
    }

    private static uint Fold(string value)
    {
        return OblivionPspKeyHash.AddFold31(Encoding.ASCII.GetBytes(value));
    }

    /// <summary>The walk's state: the entries read and the one being read.</summary>
    private sealed class Walker(int maximumEntries)
    {
        private const string NoEntry =
            "<JOURNALDATA> holds no <JOURNALITEM>; the measured member holds 95.";

        private string?[]? _values;
        private int _lastPlace = -1;
        private int _entryLine;

        public List<OblivionPspJournalEntry> Entries { get; } = [];

        /// <summary>Takes one node; returns the refusal sentence, or null.</summary>
        public string? Visit(XmlReader reader)
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    return null;
                case XmlNodeType.Element:
                    return reader.Depth switch
                    {
                        0 => Root(reader),
                        1 => StartEntry(reader),
                        _ => Field(reader)
                    };
                case XmlNodeType.EndElement:
                    return reader.Depth == 1 ? EndEntry() : EndRoot();
                default:
                    return string.Create(CultureInfo.InvariantCulture,
                        $"Line {Line(reader)}: {KindOf(reader.NodeType)} node; a measured journal member holds elements and white space only.");
            }
        }

        private static string? Root(XmlReader reader)
        {
            if (!string.Equals(reader.Name, OblivionPspJournalLayout.RootElement, StringComparison.Ordinal))
            {
                return "The root element is <" + reader.Name + ">; a journal member's root is <JOURNALDATA>.";
            }

            if (reader.AttributeCount != 0)
            {
                return "<JOURNALDATA> holds " + Count(reader.AttributeCount, "attribute", "attributes") +
                       "; the measured one holds none.";
            }

            return reader.IsEmptyElement ? NoEntry : null;
        }

        private string? StartEntry(XmlReader reader)
        {
            var line = Line(reader);
            var index = Entries.Count;
            if (!string.Equals(reader.Name, OblivionPspJournalLayout.EntryElement, StringComparison.Ordinal))
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"Line {line}: <{reader.Name}> inside <JOURNALDATA>, which holds only <JOURNALITEM> elements.");
            }

            if (reader.AttributeCount != 0)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"Line {line}: <JOURNALITEM> holds {Count(reader.AttributeCount, "attribute", "attributes")}; every measured entry holds none.");
            }

            if (reader.IsEmptyElement)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"Line {line}: entry {index} is an empty <JOURNALITEM/>; every measured entry holds its five fields.");
            }

            if (index >= maximumEntries)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"The member holds more than {Count(maximumEntries, "entry", "entries")}; the journal reader reads at most {maximumEntries:N0}.");
            }

            _values = new string?[OblivionPspJournalLayout.FieldElements.Count];
            _lastPlace = -1;
            _entryLine = line;
            return null;
        }

        private string? Field(XmlReader reader)
        {
            var values = _values ?? throw new InvalidOperationException("A field element outside an entry.");
            var name = reader.Name;
            var line = Line(reader);
            var index = Entries.Count;
            var place = FieldPlace(name);
            if (place < 0)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"Line {line}: entry {index} holds <{name}>; an entry holds ITEMNAME, ITEMDESC, ICONTEX, TYPE and STYLE only.");
            }

            if (values[place] is not null)
            {
                return string.Create(CultureInfo.InvariantCulture, $"Line {line}: entry {index} holds <{name}> twice.");
            }

            if (place < _lastPlace)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"{OblivionPspJournalLayout.MemberName}: entry {index} (line {_entryLine}) holds its fields in another order than {MeasuredOrder}; the member is not read.");
            }

            _lastPlace = place;
            var attribute = OblivionPspJournalLayout.ValueAttributes[place];
            if (!reader.IsEmptyElement)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"Line {line}: <{name}> of entry {index} is not an empty element; every measured field is an empty element whose value is its {attribute} attribute.");
            }

            if (reader.AttributeCount != 1)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"Line {line}: <{name}> of entry {index} holds {Count(reader.AttributeCount, "attribute", "attributes")}; every measured field holds exactly one, {attribute}.");
            }

            reader.MoveToAttribute(0);
            var found = reader.Name;
            var value = reader.Value;
            reader.MoveToElement();
            if (!string.Equals(found, attribute, StringComparison.Ordinal))
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"{OblivionPspJournalLayout.MemberName}: {name} of entry {index} (line {line}) holds the attribute {found}, not {attribute}; the member is not read.");
            }

            if (value.Length > OblivionPspJournalLayout.MaximumValueLength)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"Line {line}: the {name} of entry {index} has {value.Length} characters; the reader takes at most {OblivionPspJournalLayout.MaximumValueLength}.");
            }

            foreach (var c in value)
            {
                if (!IsValueCharacter(c))
                {
                    return string.Create(CultureInfo.InvariantCulture,
                        $"Line {line}: the {name} of entry {index} holds '{c}'; a measured value holds letters, digits and '_' only.");
                }
            }

            values[place] = value;
            return null;
        }

        private string? EndEntry()
        {
            var values = _values ?? throw new InvalidOperationException("An entry end outside an entry.");
            var index = Entries.Count;
            for (var place = 0; place < values.Length; place++)
            {
                if (values[place] is null)
                {
                    return string.Create(CultureInfo.InvariantCulture,
                        $"Entry {index} (line {_entryLine}) has no <{OblivionPspJournalLayout.FieldElements[place]}>.");
                }
            }

            var itemName = values[0]!;
            if (itemName.Length == 0)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"Entry {index} (line {_entryLine}) has an empty ITEMNAME; every measured entry names one.");
            }

            var description = values[1]!;
            Entries.Add(new OblivionPspJournalEntry(index, _entryLine, itemName, description, values[2]!, values[4]!,
                values[3]!, Fold(itemName), Fold(description)));
            _values = null;
            return null;
        }

        private string? EndRoot()
        {
            return Entries.Count == 0 ? NoEntry : null;
        }
    }
}
