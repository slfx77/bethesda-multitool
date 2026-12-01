// SPDX-License-Identifier: 0BSD
using System.Text;

namespace BethesdaMultitool.Core.Vfs;

/// <summary>
///     The text a person is shown in place of a reader's message, or a layer's label, that names files on this computer:
///     every local path in it is named inside the source the person opened, never by its drive path (look 111's D6: a
///     model read that failed showed "Could not find file 'C:\...\data1.hdr!Data Files\Morrowind.bsa'" in the Assets
///     preview and on the tile). The diagnostic log keeps the message whole; only what the window shows comes here.
///     <list type="bullet">
///         <item>
///             The opened source's own path, where it begins a path in the text (after a <c>\\?\</c> or <c>\\.\</c>
///             prefix too), becomes the source's last name, the name its tree's root shows: a file inside an opened
///             folder reads <c>Data Files\meshes\r\guar.nif</c>, a member read in place inside an opened container
///             <c>data1.hdr!Data Files\Morrowind.bsa</c>, the source alone its name. This is the rule the Daggerfall
///             quest pages follow (DaggerfallQuestGamePath: <c>ARENA2\COUNT.DAT</c>).
///         </item>
///         <item>
///             Any other absolute path (a drive path, a UNC path, a <c>\\?\</c> path) becomes its last name, and a nested
///             label (<see cref="NestedArchiveLabel" />: a container file's name, <c>!</c>, the member) the container's
///             last name with its member: <c>Tribunal.bsa</c>, <c>data1.hdr!Data Files\Tribunal.bsa</c>.
///         </item>
///     </list>
///     Pure: nothing is read from disk, and a text gives the same result on every host for the same comparison.
/// </summary>
/// <remarks>
///     A path in quotes ends at its closing quote. A path without quotes ends at a line break, at a character no Windows
///     name holds (<c>&lt; &gt; : " | ? *</c>) or a quote, or at a space after which it cannot go on: the name before the
///     space ends in a period or in an extension (<c>Morrowind.bsa does not ...</c>), or no separator follows before the
///     end of the line, the end of a sentence or such a character. An apostrophe (<c>'</c>, or the typographic
///     U+2019) followed by a letter, a digit or a separator is part of a name (<c>O'Brien</c>, <c>Baldur's Gate</c>),
///     never a closing quote. The source's path matches only as a whole name: a sibling whose name goes on past it
///     (<c>Data Files2</c>, <c>Data Files (copy)</c>, <c>Data Files.old</c>) is another path, named by its last name;
///     a <c>!</c> after the source is a nested label only when the source is a container file (its name has an
///     extension) and a member follows, and a folder whose name holds a <c>!</c> (<c>C:\Games!\Data</c>) is no
///     container. Only the folders before a path's last name are left out; the text after a path is kept. Limits, by
///     design: a path without quotes whose last folder has no extension and whose sentence goes on to a relative path
///     (<c>C:\x\Data has no textures\y.dds</c>) is cut at that later separator, so the words between are lost from the
///     shown text (never a folder above them); an apostrophe that ends a word inside a quoted name and is followed by a
///     space (<c>'C:\Games\Hitchhikers' Guide\x.nif'</c>) closes the quote there, so the folders after it stay (never
///     one before it); a <c>\\?\UNC\</c> path inside a UNC source is named by its last name only.
/// </remarks>
internal static class SourcePathDisplay
{
    /// <summary>The characters trimmed from a name before its extension is read.</summary>
    private const string ClosingPunctuation = ",;)]}";

    /// <summary>Both separators, so a path written either way reads the same on every host.</summary>
    private const string Separators = "\\/";

    /// <summary>The length of a device path's prefix, <c>\\?\</c> or <c>\\.\</c>.</summary>
    private const int DevicePrefixLength = 4;

    /// <summary>
    ///     The text as the window shows it, comparing paths as the host's file system does: without case on Windows,
    ///     ordinally elsewhere.
    /// </summary>
    /// <param name="text">A reader's message or a layer's label.</param>
    /// <param name="sourceRoot">
    ///     The opened source's full path (a folder or a container file), or null when none is open.
    /// </param>
    /// <returns>The text with every local path named inside the source; the same instance when it names none.</returns>
    /// <exception cref="ArgumentNullException">The text is null.</exception>
    internal static string Shorten(string text, string? sourceRoot)
    {
        return Shorten(text, sourceRoot,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    /// <summary>The text as the window shows it, comparing the source's path with the stated comparison.</summary>
    /// <param name="text">A reader's message or a layer's label.</param>
    /// <param name="sourceRoot">
    ///     The opened source's full path (a folder or a container file), or null when none is open.
    /// </param>
    /// <param name="comparison">
    ///     <see cref="StringComparison.Ordinal" /> or <see cref="StringComparison.OrdinalIgnoreCase" />.
    /// </param>
    /// <returns>The text with every local path named inside the source; the same instance when it names none.</returns>
    /// <exception cref="ArgumentNullException">The text is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The comparison is not an ordinal one.</exception>
    internal static string Shorten(string text, string? sourceRoot, StringComparison comparison)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (comparison is not (StringComparison.Ordinal or StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentOutOfRangeException(nameof(comparison), comparison,
                "Paths are compared ordinally, with or without case.");
        }

        var root = RootOf(sourceRoot);
        var ignoreCase = comparison == StringComparison.OrdinalIgnoreCase;
        StringBuilder? shown = null;
        var copied = 0;
        var index = 0;
        while (index < text.Length)
        {
            if (!StartsPath(text, index))
            {
                index++;
                continue;
            }

            int end;
            string name;
            if (root is { } source && (MatchesRoot(text, index, source, ignoreCase, out end) ||
                                       (IsDevicePrefix(text, index) &&
                                        MatchesRoot(text, index + DevicePrefixLength, source, ignoreCase, out end))))
            {
                name = source.Name;
            }
            else if (TryFindAbsolutePath(text, index, out end))
            {
                name = LastName(text.AsSpan(index, end - index));
            }
            else
            {
                index++;
                continue;
            }

            shown ??= new StringBuilder(text.Length);
            shown.Append(text, copied, index - copied).Append(name);
            copied = end;
            index = end;
        }

        return shown is null ? text : shown.Append(text, copied, text.Length - copied).ToString();
    }

    /// <summary>
    ///     The opened source as it is matched: its path without a trailing separator (a drive's root keeps its own), and
    ///     its last name, the name its tree's root shows; null for no source or one that is not an absolute path.
    /// </summary>
    private static (string Location, string Name)? RootOf(string? sourceRoot)
    {
        if (string.IsNullOrEmpty(sourceRoot) || !IsAbsolute(sourceRoot))
        {
            return null;
        }

        var trimmed = sourceRoot.AsSpan().TrimEnd(Separators.AsSpan());
        if (trimmed.Length == 2 && IsDriveAt(sourceRoot, 0))
        {
            // A whole drive: "C:\" names itself.
            return (sourceRoot[..3], sourceRoot[..3]);
        }

        var name = trimmed[(trimmed.LastIndexOfAny('\\', '/') + 1)..];
        return name.Length == 0 ? null : (trimmed.ToString(), name.ToString());
    }

    /// <summary>A drive path (<c>C:\</c>), a UNC path (<c>\\server</c>) or a rooted Unix path (<c>/home</c>).</summary>
    private static bool IsAbsolute(string path)
    {
        return IsDriveAt(path, 0) ||
               (path.Length > 2 && path[0] == '\\' && path[1] == '\\' && !IsSeparator(path[2]) &&
                !char.IsWhiteSpace(path[2])) ||
               (path.Length > 1 && path[0] == '/' && !IsSeparator(path[1]));
    }

    /// <summary>
    ///     Whether <paramref name="text" /> holds the source's path at <paramref name="index" />, as a whole name.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="index">A position where a path may start.</param>
    /// <param name="source">The source's path and its last name (<see cref="RootOf" />).</param>
    /// <param name="ignoreCase">Whether letters compare without case.</param>
    /// <param name="end">The position just after the source's path.</param>
    /// <returns>
    ///     True when every character matches (either separator matching either) and the source's name ends there: at the
    ///     text's end, a separator or a character that ends a path; at the nested label's <c>!</c> when the source is a
    ///     container file (its name has an extension) and a member follows; or at a space, a period or closing
    ///     punctuation where the path in the text ends too. A sibling whose name goes on past the source's
    ///     (<c>Data Files2</c>, <c>Data Files (copy)</c>, <c>Data Files.old</c>, <c>Games!</c>) does not match.
    /// </returns>
    private static bool MatchesRoot(string text, int index, (string Location, string Name) source, bool ignoreCase,
        out int end)
    {
        var location = source.Location;
        end = index + location.Length;
        if (end > text.Length)
        {
            return false;
        }

        for (var offset = 0; offset < location.Length; offset++)
        {
            if (!SameCharacter(text[index + offset], location[offset], ignoreCase))
            {
                return false;
            }
        }

        if (IsSeparator(location[^1]) || end == text.Length)
        {
            return true;
        }

        var next = text[end];
        if (IsSeparator(next) || (EndsPath(next) && !IsApostropheInName(text, end)))
        {
            return true;
        }

        if (next == NestedArchiveLabel.Separator)
        {
            return HasExtension(source.Name) && end + 1 < text.Length && !IsSeparator(text[end + 1]) &&
                   !char.IsWhiteSpace(text[end + 1]);
        }

        // A space, a period or closing punctuation ends the source's name only where the path in the text ends with
        // it: a sibling whose name goes on ("Data Files (copy)\x.nif", "Data Files.old\x.nif") is another folder. A
        // path the search does not find (a Unix path) is taken as the source, as written.
        return (char.IsWhiteSpace(next) || next is '.' or ',' or ';' or ')' or ']' or '}') &&
               (!TryFindAbsolutePath(text, index, out var pathEnd) || pathEnd <= end);
    }

    /// <summary>Two path characters are the same: equal, both separators, or equal without case when asked.</summary>
    private static bool SameCharacter(char left, char right, bool ignoreCase)
    {
        return left == right || (IsSeparator(left) && IsSeparator(right)) ||
               (ignoreCase && char.ToUpperInvariant(left) == char.ToUpperInvariant(right));
    }

    /// <summary>
    ///     Finds an absolute path that starts at <paramref name="index" />: <c>C:\</c>, <c>\\server</c>, or a device path
    ///     <c>\\?\</c> or <c>\\.\</c> followed by either.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="index">A position where a path may start.</param>
    /// <param name="end">The position just after the path (its closing quote's position for a quoted path).</param>
    /// <returns>Whether a path starts there.</returns>
    private static bool TryFindAbsolutePath(string text, int index, out int end)
    {
        end = index;
        int from;
        if (IsDevicePrefix(text, index))
        {
            var after = index + DevicePrefixLength;
            if (IsDriveAt(text, after))
            {
                from = after + 3;
            }
            else if (after < text.Length && !IsSeparator(text[after]) && !EndsPath(text[after]) &&
                     !char.IsWhiteSpace(text[after]))
            {
                from = after + 1;
            }
            else
            {
                return false;
            }
        }
        else if (IsDriveAt(text, index))
        {
            from = index + 3;
        }
        else if (index + 2 < text.Length && text[index] == '\\' && text[index + 1] == '\\' &&
                 !IsSeparator(text[index + 2]) && !EndsPath(text[index + 2]) && !char.IsWhiteSpace(text[index + 2]))
        {
            from = index + 3;
        }
        else
        {
            return false;
        }

        end = index > 0 && IsQuote(text[index - 1]) && ClosingQuote(text, from, text[index - 1]) is { } closing
            ? closing
            : UnquotedEnd(text, from);
        return true;
    }

    /// <summary>
    ///     The position of the quote that closes a quoted path on its own line, or null when none does. An apostrophe
    ///     inside a name (<see cref="IsApostropheInName" />) does not close it.
    /// </summary>
    private static int? ClosingQuote(string text, int from, char opening)
    {
        var closing = opening switch
        {
            '\u2018' => '\u2019',
            '\u201C' => '\u201D',
            _ => opening
        };
        for (var position = from; position < text.Length; position++)
        {
            if (text[position] == closing && !IsApostropheInName(text, position))
            {
                return position;
            }

            if (text[position] is '\r' or '\n')
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>The end of a path written without quotes (the class remarks state the rule).</summary>
    private static int UnquotedEnd(string text, int from)
    {
        var nameStart = from;
        for (var position = from; position < text.Length; position++)
        {
            var character = text[position];
            if (IsSeparator(character))
            {
                nameStart = position + 1;
            }
            else if ((EndsPath(character) && !IsApostropheInName(text, position)) ||
                     (char.IsWhiteSpace(character) && !GoesOnAfterSpace(text, nameStart, position)))
            {
                return position;
            }
        }

        return text.Length;
    }

    /// <summary>
    ///     Whether a path without quotes goes on past the space at <paramref name="space" />: the name before it does not
    ///     end in a space, a period or an extension, and a separator follows, not after a space, before the end of the
    ///     line, the end of a sentence or a character no name holds.
    /// </summary>
    private static bool GoesOnAfterSpace(string text, int nameStart, int space)
    {
        var name = text.AsSpan(nameStart, space - nameStart);
        if (name.Length == 0 || name[^1] == '.' || char.IsWhiteSpace(name[^1]) || HasExtension(name))
        {
            return false;
        }

        for (var position = space + 1; position < text.Length; position++)
        {
            var character = text[position];
            if (IsSeparator(character))
            {
                return !char.IsWhiteSpace(text[position - 1]);
            }

            if ((EndsPath(character) && !IsApostropheInName(text, position)) ||
                (character == '.' && (position + 1 == text.Length || char.IsWhiteSpace(text[position + 1]))))
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>
    ///     Whether a name ends in an extension: a period, then one to five ASCII letters or digits, a letter among them.
    /// </summary>
    private static bool HasExtension(ReadOnlySpan<char> name)
    {
        var trimmed = name.TrimEnd(ClosingPunctuation.AsSpan());
        var dot = trimmed.LastIndexOf('.');
        if (dot <= 0 || trimmed.Length - dot - 1 is < 1 or > 5)
        {
            return false;
        }

        var letter = false;
        foreach (var character in trimmed[(dot + 1)..])
        {
            if (!char.IsAsciiLetterOrDigit(character))
            {
                return false;
            }

            letter |= char.IsAsciiLetter(character);
        }

        return letter;
    }

    /// <summary>
    ///     A path's last name; for a nested label (<see cref="NestedCut" />) the container's last name with its member. A
    ///     path with no name below its root (<c>C:\</c>) is kept as written.
    /// </summary>
    private static string LastName(ReadOnlySpan<char> path)
    {
        var trimmed = path.TrimEnd(Separators.AsSpan());
        var nested = NestedCut(trimmed);
        var head = nested > 0 ? trimmed[..nested] : trimmed;
        var separator = head.LastIndexOfAny('\\', '/');
        var name = separator < 0 ? ReadOnlySpan<char>.Empty : trimmed[(separator + 1)..];
        return name.Length == 0 ? path.ToString() : name.ToString();
    }

    /// <summary>
    ///     Where a nested label (<see cref="NestedArchiveLabel" />) is cut: the last <c>!</c> that follows a container
    ///     file's name (a name with an extension, after a separator) and precedes a member's name; -1 for none, so a
    ///     folder whose name holds a <c>!</c> (<c>C:\Games!\Data</c>, <c>C:\Wow!Folder</c>) is no container.
    /// </summary>
    private static int NestedCut(ReadOnlySpan<char> path)
    {
        for (var cut = path.LastIndexOf(NestedArchiveLabel.Separator); cut > 0;
             cut = path[..cut].LastIndexOf(NestedArchiveLabel.Separator))
        {
            var separator = path[..cut].LastIndexOfAny('\\', '/');
            if (separator >= 0 && cut + 1 < path.Length && !IsSeparator(path[cut + 1]) &&
                HasExtension(path[(separator + 1)..cut]))
            {
                return cut;
            }
        }

        return -1;
    }

    /// <summary>
    ///     Whether a path may start at <paramref name="index" />: not inside a word, a number or another path.
    /// </summary>
    private static bool StartsPath(string text, int index)
    {
        if (index == 0)
        {
            return true;
        }

        var previous = text[index - 1];
        return !char.IsLetterOrDigit(previous) && previous is not '_' and not '\\';
    }

    /// <summary>A drive's root at <paramref name="index" />: an ASCII letter, a colon and a separator.</summary>
    private static bool IsDriveAt(string text, int index)
    {
        return index + 2 < text.Length && char.IsAsciiLetter(text[index]) && text[index + 1] == ':' &&
               IsSeparator(text[index + 2]);
    }

    /// <summary>A device path's prefix at <paramref name="index" />: <c>\\?\</c> or <c>\\.\</c>.</summary>
    private static bool IsDevicePrefix(string text, int index)
    {
        return index + DevicePrefixLength - 1 < text.Length && text[index] == '\\' && text[index + 1] == '\\' &&
               text[index + 2] is '?' or '.' && text[index + 3] == '\\';
    }

    private static bool IsSeparator(char character)
    {
        return character is '\\' or '/';
    }

    /// <summary>A quote that may open a quoted path: straight, back or typographic.</summary>
    private static bool IsQuote(char character)
    {
        return character is '\'' or '"' or '`' or '\u2018' or '\u2019' or '\u201C' or '\u201D';
    }

    /// <summary>
    ///     Whether the character at <paramref name="position" /> is an apostrophe inside a name (<c>O'Brien</c>,
    ///     <c>Baldur's Gate</c>): <c>'</c> or U+2019 followed by a letter, a digit or a separator, never a quote that
    ///     closes or ends a path.
    /// </summary>
    private static bool IsApostropheInName(string text, int position)
    {
        return text[position] is '\'' or '\u2019' && position + 1 < text.Length &&
               (char.IsLetterOrDigit(text[position + 1]) || IsSeparator(text[position + 1]));
    }

    /// <summary>
    ///     A character that ends a path written without quotes: a control character, one no Windows name holds, or a
    ///     quote.
    /// </summary>
    private static bool EndsPath(char character)
    {
        return char.IsControl(character) || character is '<' or '>' or ':' or '"' or '|' or '?' or '*' ||
               IsQuote(character);
    }
}
