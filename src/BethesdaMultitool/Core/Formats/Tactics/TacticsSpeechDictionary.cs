using System.Text;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Tactics;

/// <summary>
///     A mission's speech dictionary as BOS.exe reads it (<c>C:\dev\phoenix\string\dictionary.cpp</c>; TAC-SPEECH read
///     section 3, verified): <c>locale/game/generic_mission.txt</c> first, then the mission's speech file
///     (<c>FUN_004fbcf0</c>), each parsed by <c>FUN_007029d0</c>, keys compared case-sensitively (ordinal), and the
///     FIRST definition of a key kept: a later one is refused silently (<c>FUN_00703260</c> leaves the entry and
///     returns 1, so the "duplicate key" log never fires). Shipped: 57 mission speech files, 4,803 keys, 34 refused
///     duplicates.
///     <para>
///         The grammar: separators space <c>;</c> <c>,</c> tab CR LF; <c>//</c> to the line's end is a comment, inside
///         a value too; a <c>/*</c> is handled as the game handles it (the scan stops on the <c>*</c>, which a value
///         keeps); an entry is <c>KEY [=] VALUE</c>, VALUE a <c>{...}</c> (nested braces kept, the outer pair dropped,
///         an unclosed brace taking the rest), a <c>"..."</c> or a bare word; <c>\n</c> <c>\r</c> <c>\t</c> escapes,
///         any other <c>\x</c> giving <c>x</c>; a RAW CR or LF inside a value is DROPPED, not turned into a space (two
///         shipped values join two words so). A lone <c>}</c> is an empty token, skipped one character; a key that is
///         <c>=</c> or opens a brace stops the parse; <c>#include</c> is not followed (no shipped speech file has one)
///         and stops the parse here. A file opening with FF FE is UTF-16LE; any other is narrow text the game
///         converts (<c>0x702eb6</c>..<c>0x702f19</c>), its code page not read: this reader decodes it as Windows-1252,
///         BMT's choice for game text (EsmStringUtils.DecodeGameText), not a reading of BOS.exe.
///     </para>
/// </summary>
internal sealed class TacticsSpeechDictionary
{
    /// <summary>The generic file the game loads before every mission's own.</summary>
    public const string GenericFile = "locale/game/generic_mission.txt";

    private readonly Dictionary<string, (string Line, string Source)> _entries;

    /// <summary>An empty dictionary.</summary>
    public TacticsSpeechDictionary()
    {
        _entries = new Dictionary<string, (string Line, string Source)>(StringComparer.Ordinal);
    }

    /// <summary>A dictionary holding <paramref name="first" />'s entries (loaded before this one's own).</summary>
    /// <param name="first">The dictionary loaded first (generic_mission.txt's).</param>
    public TacticsSpeechDictionary(TacticsSpeechDictionary first)
    {
        ArgumentNullException.ThrowIfNull(first);
        _entries = new Dictionary<string, (string Line, string Source)>(first._entries, StringComparer.Ordinal);
    }

    /// <summary>How many keys it holds.</summary>
    public int Count => _entries.Count;

    /// <summary>How many definitions were refused because their key was already defined.</summary>
    public int Refused { get; private set; }

    /// <summary>
    ///     The keys in the game's map order: ordinal (std::map over the ordinal compare <c>FUN_006c9360</c>).
    /// </summary>
    public IEnumerable<string> KeysInMapOrder => _entries.Keys.Order(StringComparer.Ordinal);

    /// <summary>The line of <paramref name="key" /> (possibly empty), or null when no file defines it.</summary>
    /// <param name="key">The key, compared case-sensitively.</param>
    /// <returns>The line, or null.</returns>
    public string? LineOf(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _entries.TryGetValue(key, out var entry) ? entry.Line : null;
    }

    /// <summary>The file that defined <paramref name="key" />, or null.</summary>
    /// <param name="key">The key, compared case-sensitively.</param>
    /// <returns>The file's mounted path as given to <see cref="Load" />, or null.</returns>
    public string? SourceOf(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _entries.TryGetValue(key, out var entry) ? entry.Source : null;
    }

    /// <summary>Reads a speech file's bytes into the dictionary, a key already held keeping its line.</summary>
    /// <param name="bytes">The file's bytes.</param>
    /// <param name="source">The file's mounted path, which <see cref="SourceOf" /> returns.</param>
    public void Load(ReadOnlySpan<byte> bytes, string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var parser = new Parser(Decode(bytes));
        while (!parser.AtEnd)
        {
            parser.SkipSpace();
            if (parser.Current == '{')
            {
                // A key that opens a brace stops the parse.
                break;
            }

            var key = parser.Token();
            if (key is null || key == "=" || key == "#")
            {
                // The end, a key that is '=', or an #include, which is not followed here.
                break;
            }

            if (key.Length == 0)
            {
                // "encountered empty token": one character is skipped.
                parser.Skip();
                continue;
            }

            var value = parser.Token();
            if (value is null)
            {
                break;
            }

            if (value == "=")
            {
                value = parser.Token() ?? string.Empty;
            }

            if (!_entries.TryAdd(key, (value, source)))
            {
                Refused++;
            }

            parser.SkipSpace();
        }
    }

    /// <summary>
    ///     A speech file's text: UTF-16LE after an FF FE mark (<c>FUN_00702e20</c>), else narrow text, which BMT
    ///     decodes as Windows-1252 (the game's code page for it is not read).
    /// </summary>
    /// <param name="bytes">The file's bytes.</param>
    /// <returns>The text.</returns>
    public static string Decode(ReadOnlySpan<byte> bytes)
    {
        return bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE
            ? Encoding.Unicode.GetString(bytes[2..])
            : EsmStringUtils.DecodeGameText(bytes);
    }

    /// <summary>
    ///     The tokenizer: <c>FUN_00702720</c> (separators and comments), <c>FUN_00702520</c> (a token),
    ///     <c>FUN_007024b0</c> (a character, comments inside a value) and <c>FUN_007023f0</c> (escapes, raw line breaks
    ///     dropped). A NUL ends the text, as in the game's wide C string.
    /// </summary>
    private sealed class Parser(string text)
    {
        private int _at;

        public bool AtEnd => Current == '\0';

        public char Current => At(_at);

        public void Skip()
        {
            _at++;
        }

        public void SkipSpace()
        {
            while (true)
            {
                var c = Current;
                if (c is ' ' or ';' or ',' or '\t' or '\r' or '\n')
                {
                    _at++;
                    continue;
                }

                if (c == '/' && At(_at + 1) == '/')
                {
                    SkipComment();
                    continue;
                }

                if (c == '/' && At(_at + 1) == '*')
                {
                    // The game's scan steps past the '/' and stops on the '*'.
                    _at++;
                }

                return;
            }
        }

        /// <summary>The next token; null at the end, or for a quoted value the end cuts.</summary>
        public string? Token()
        {
            SkipSpace();
            var c = Current;
            if (c == '\0')
            {
                return null;
            }

            var token = new StringBuilder();
            switch (c)
            {
                case '"':
                    _at++;
                    while (Current is not ('\0' or '"'))
                    {
                        Escape(token);
                    }

                    if (AtEnd)
                    {
                        return null;
                    }

                    _at++;
                    return token.ToString();
                case '=' or '#':
                    _at++;
                    return c == '=' ? "=" : "#";
                case '{':
                    _at++;
                    var depth = 0;
                    while (!AtEnd)
                    {
                        var inner = Current;
                        if (inner == '{')
                        {
                            depth++;
                        }
                        else if (inner == '}')
                        {
                            if (depth == 0)
                            {
                                _at++;
                                return token.ToString();
                            }

                            depth--;
                        }

                        Character(token);
                    }

                    // An unclosed brace takes the rest of the file.
                    return token.ToString();
                default:
                    while (Current is not (' ' or ';' or ',' or '\n' or '\t' or '\r' or '=' or '}' or '{' or '\0'))
                    {
                        Character(token);
                    }

                    return token.ToString();
            }
        }

        private char At(int index) => index < text.Length ? text[index] : '\0';

        private void SkipComment()
        {
            while (Current is not ('\0' or '\n' or '\r'))
            {
                _at++;
            }
        }

        /// <summary>
        ///     A character of a brace or bare value: a comment there is skipped, a '/' before '*' dropped.
        /// </summary>
        private void Character(StringBuilder token)
        {
            if (Current == '/')
            {
                if (At(_at + 1) == '/')
                {
                    SkipComment();
                }
                else if (At(_at + 1) == '*')
                {
                    _at++;
                }
            }

            Escape(token);
        }

        /// <summary>One character: an escape, a raw line break dropped, or the character itself.</summary>
        private void Escape(StringBuilder token)
        {
            var c = Current;
            switch (c)
            {
                case '\0':
                    return;
                case '\\':
                    _at++;
                    var escaped = Current;
                    if (escaped == '\0')
                    {
                        return;
                    }

                    token.Append(escaped switch
                    {
                        'n' => '\n',
                        'r' => '\r',
                        't' => '\t',
                        _ => escaped
                    });
                    _at++;
                    return;
                case '\n' or '\r':
                    _at++;
                    return;
                default:
                    token.Append(c);
                    _at++;
                    return;
            }
        }
    }
}
