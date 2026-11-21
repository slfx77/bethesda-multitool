using System.Text;
using System.Text.RegularExpressions;

namespace BethesdaMultitool.Tests.App.Accessibility;

/// <summary>
///     The source scan of AppColorContrastTests (GUI-CONTRAST package 1, design section C) over App.xaml and the
///     XAML and C# under src/BethesdaMultitool/App: text or link colors that bypass the app's own roles. Comments are
///     stripped OUTSIDE string literals only (C# line and block comments after skipping regular, verbatim,
///     interpolated and raw strings and char literals; XAML comments), so a string such as "ms-appx:///App/..." stays
///     whole and a string naming an accent key is still seen. The rules:
///     <list type="bullet">
///         <item>R1, an accent text key anywhere.</item>
///         <item>
///             R2, an accent fill as a foreground on one line (a two-line <c>var accent = ...AccentFill...;</c> then
///             <c>x.Foreground = accent;</c> is not seen: the regex's limit, checked by reading in each review).
///         </item>
///         <item>R3, a literal color in a file that builds a link (App.xaml, the color dictionary, exempt).</item>
///         <item>R4, a link's underline removed.</item>
///         <item>R5, a tapped text with an underline (a link that takes no focus).</item>
///         <item>
///             R6, a theme text key (TextFillColor...Brush) named in C# (LIGHT-THEME-FIX): code resolves it against
///             Application.Current.Resources, the system's theme, not the element's (the app's theme setting sets
///             RequestedTheme on the content root only), so a Dark system set to Light drew the Dark #C5FFFFFF on the
///             light pane. Text in a text color takes App.xaml's AppSecondary* and AppPrimaryCaptionTextStyle instead.
///         </item>
///     </list>
/// </summary>
internal static class ContrastSourceScanner
{
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(2);

    private static readonly Regex AccentTextKey = Pattern(@"\b(AccentTextFillColor\w*|SystemAccentColor\w*|"
        + @"SystemControl\w*Accent\w*Brush|SystemControlHyperlinkTextBrush)\b");

    private static readonly Regex CSharpAccentFillForeground = Pattern(@"Foreground\s*=\s*[^;\r\n]*\b(AccentFill\w*)");

    private static readonly Regex XamlAccentFillForeground =
        Pattern(@"Foreground=""\{(?:Theme|Static)Resource (AccentFill\w*)\}""");

    private static readonly Regex XamlAccentFillSetter =
        Pattern(@"<Setter\s+Property=""Foreground""\s+Value=""\{(?:Theme|Static)Resource (AccentFill\w*)\}""");

    private static readonly Regex FromArgbCall = Pattern(@"FromArgb\(");

    private static readonly Regex NamedColor = Pattern(@"\bColors\.(?!Transparent\b)\w+");

    private static readonly Regex XamlLiteralColor = Pattern(@"(?:Foreground|Color)=""#");

    private static readonly Regex UnderlineNone = Pattern(@"UnderlineStyle\.None|UnderlineStyle=""None""");

    private static readonly Regex TappedHandler = Pattern(@"\b(\w+)\.Tapped\s*\+=");

    private static readonly Regex XamlComment = new("<!--.*?-->", RegexOptions.Singleline, MatchTimeout);

    private static readonly Regex CodeThemeTextKey = Pattern(@"""(TextFillColor\w*Brush)""");

    /// <summary>One finding: the file (relative to src/BethesdaMultitool, with '/'), rule, token and line.</summary>
    internal sealed record Hit(string File, string Rule, string Token, int Line)
    {
        public override string ToString() => $"{File}:{Line} {Rule} {Token}";
    }

    /// <summary>The files scanned: App.xaml and every .xaml and .cs under App/, obj and bin excluded.</summary>
    internal static List<string> ScannedFiles(string projectRoot)
    {
        var files = new List<string> { Path.Combine(projectRoot, "App.xaml") };
        files.AddRange(Directory.EnumerateFiles(Path.Combine(projectRoot, "App"), "*.*", SearchOption.AllDirectories)
            .Where(path => path.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            .Where(path => !IsBuildOutput(Path.GetRelativePath(projectRoot, path)))
            .Order(StringComparer.Ordinal));
        return files;
    }

    /// <summary>Scans one file: <paramref name="relativePath" /> decides C# or XAML and App.xaml's exemption.</summary>
    internal static List<Hit> Scan(string relativePath, string text)
    {
        var path = relativePath.Replace('\\', '/');
        var isXaml = path.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase);
        var code = isXaml ? StripXamlComments(text) : StripCSharpComments(text);
        var hits = new List<Hit>();
        AddMatches(hits, path, "R1", code, AccentTextKey);
        if (isXaml)
        {
            AddMatches(hits, path, "R2", code, XamlAccentFillForeground);
            AddMatches(hits, path, "R2", code, XamlAccentFillSetter);
        }
        else
        {
            AddMatches(hits, path, "R2", code, CSharpAccentFillForeground);
        }

        if (code.Contains("Hyperlink", StringComparison.Ordinal) && !path.Equals("App.xaml", StringComparison.Ordinal))
        {
            if (isXaml)
            {
                AddMatches(hits, path, "R3", code, XamlLiteralColor);
            }
            else
            {
                AddMatches(hits, path, "R3", code, FromArgbCall);
                AddMatches(hits, path, "R3", code, NamedColor);
            }
        }

        AddMatches(hits, path, "R4", code, UnderlineNone);
        if (!isXaml)
        {
            AddTappedUnderlines(hits, path, code);
            AddMatches(hits, path, "R6", code, CodeThemeTextKey);
        }

        return hits;
    }

    /// <summary>C# text with its comments blanked (newlines kept) and every literal kept as written.</summary>
    internal static string StripCSharpComments(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var output = new StringBuilder(text.Length);
        var i = 0;
        while (i < text.Length)
        {
            var next = i + 1 < text.Length ? text[i + 1] : '\0';
            if (text[i] == '/' && next == '/')
            {
                var end = text.IndexOf('\n', i);
                end = end < 0 ? text.Length : end;
                output.Append(' ', end - i);
                i = end;
            }
            else if (text[i] == '/' && next == '*')
            {
                var close = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                var end = close < 0 ? text.Length : close + 2;
                Blank(output, text, i, end);
                i = end;
            }
            else if (LiteralStarts(text, i))
            {
                var end = SkipLiteral(text, i);
                output.Append(text, i, end - i);
                i = end;
            }
            else
            {
                output.Append(text[i]);
                i++;
            }
        }

        return output.ToString();
    }

    /// <summary>XAML text with its comments blanked (newlines kept).</summary>
    internal static string StripXamlComments(string text) =>
        XamlComment.Replace(text, match => Regex.Replace(match.Value, "[^\n]", " "));

    private static bool IsBuildOutput(string relativePath)
    {
        var parts = relativePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return parts.Any(part => part.Equals("obj", StringComparison.OrdinalIgnoreCase)
            || part.Equals("bin", StringComparison.OrdinalIgnoreCase));
    }

    private static void AddMatches(List<Hit> hits, string path, string rule, string code, Regex regex)
    {
        foreach (Match match in regex.Matches(code))
        {
            hits.Add(new Hit(path, rule, Token(match), LineOf(code, match.Index)));
        }
    }

    /// <summary>The token a hit is listed by: the first group when the rule has one, else the match.</summary>
    private static string Token(Match match) => match.Groups.Count > 1 && match.Groups[1].Success
        ? match.Groups[1].Value
        : match.Value;

    /// <summary>
    ///     R5: <c>x.Tapped +=</c> where the same object x is underlined within five lines (an assignment
    ///     <c>x.TextDecorations = TextDecorations.Underline</c>, or x's own initializer that sets it).
    /// </summary>
    private static void AddTappedUnderlines(List<Hit> hits, string path, string code)
    {
        var lines = code.Split('\n');
        for (var index = 0; index < lines.Length; index++)
        {
            var tapped = TappedHandler.Match(lines[index]);
            if (!tapped.Success)
            {
                continue;
            }

            var name = Regex.Escape(tapped.Groups[1].Value);
            var first = Math.Max(0, index - 5);
            var last = Math.Min(lines.Length - 1, index + 5);
            var window = string.Join('\n', lines[first..(last + 1)]);
            var assigned = Regex.IsMatch(window,
                $@"\b{name}\.TextDecorations\s*=\s*(Windows\.UI\.Text\.)?TextDecorations\.Underline\b");
            var declared = Regex.Match(window, $@"\b{name}\s*=\s*new\b");
            var initialized = declared.Success && Regex.IsMatch(window[declared.Index..],
                @"\bTextDecorations\s*=\s*(Windows\.UI\.Text\.)?TextDecorations\.Underline\b");
            if (assigned || initialized)
            {
                hits.Add(new Hit(path, "R5", tapped.Groups[1].Value + ".Tapped", index + 1));
            }
        }
    }

    private static int LineOf(string code, int index)
    {
        var line = 1;
        for (var i = 0; i < index; i++)
        {
            if (code[i] == '\n')
            {
                line++;
            }
        }

        return line;
    }

    private static void Blank(StringBuilder output, string text, int start, int end)
    {
        for (var i = start; i < end; i++)
        {
            output.Append(text[i] == '\n' ? '\n' : ' ');
        }
    }

    /// <summary>Whether a string or char literal starts here: ', ", @", $", $@", @$", $$"...</summary>
    private static bool LiteralStarts(string text, int i)
    {
        if (text[i] is '"' or '\'')
        {
            return true;
        }

        var j = i;
        while (j < text.Length && text[j] is '$' or '@')
        {
            j++;
        }

        return j > i && j < text.Length && text[j] == '"';
    }

    /// <summary>The index after the literal that starts at <paramref name="start" />.</summary>
    private static int SkipLiteral(string text, int start)
    {
        if (text[start] == '\'')
        {
            return SkipChar(text, start);
        }

        var i = start;
        var interpolated = false;
        var verbatim = false;
        while (text[i] is '$' or '@')
        {
            interpolated |= text[i] == '$';
            verbatim |= text[i] == '@';
            i++;
        }

        var quotes = 0;
        while (i + quotes < text.Length && text[i + quotes] == '"')
        {
            quotes++;
        }

        if (quotes >= 3)
        {
            var close = text.IndexOf(new string('"', quotes), i + quotes, StringComparison.Ordinal);
            return close < 0 ? text.Length : close + quotes;
        }

        return SkipQuoted(text, i + 1, interpolated, verbatim);
    }

    private static int SkipChar(string text, int start)
    {
        var i = start + 1;
        while (i < text.Length && text[i] != '\'' && text[i] != '\n')
        {
            i += text[i] == '\\' ? 2 : 1;
        }

        return Math.Min(text.Length, i + 1);
    }

    /// <summary>From after the opening quote to after the closing one; a hole is skipped as code.</summary>
    private static int SkipQuoted(string text, int i, bool interpolated, bool verbatim)
    {
        while (i < text.Length)
        {
            var c = text[i];
            var next = i + 1 < text.Length ? text[i + 1] : '\0';
            if (!verbatim && c == '\\')
            {
                i += 2;
            }
            else if (c == '"' && verbatim && next == '"')
            {
                i += 2;
            }
            else if (c == '"' || (!verbatim && c == '\n'))
            {
                return i + 1;
            }
            else if (interpolated && c == '{' && next == '{')
            {
                i += 2;
            }
            else if (interpolated && c == '{')
            {
                i = SkipHole(text, i + 1);
            }
            else
            {
                i++;
            }
        }

        return text.Length;
    }

    private static int SkipHole(string text, int i)
    {
        var depth = 1;
        while (i < text.Length)
        {
            if (LiteralStarts(text, i))
            {
                i = SkipLiteral(text, i);
                continue;
            }

            if (text[i] == '{')
            {
                depth++;
            }
            else if (text[i] == '}' && --depth == 0)
            {
                return i + 1;
            }

            i++;
        }

        return text.Length;
    }

    private static Regex Pattern(string pattern) => new(pattern, RegexOptions.CultureInvariant, MatchTimeout);
}
