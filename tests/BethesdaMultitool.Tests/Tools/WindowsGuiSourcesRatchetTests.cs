using System.Xml.Linq;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Tools;

/// <summary>
///     Holds src/BethesdaMultitool/WindowsGuiSources.props and the tree in step. BethesdaMultitool.Core compiles
///     Core/** and CLI/** for every platform, without WINDOWS_GUI, and leaves the listed files to the executable's
///     Windows target. A WINDOWS_GUI directive in an unlisted file therefore compiles to nothing in the library and is
///     absent from the executable: the application silently loses that code, with no build error. A listed file that
///     is not gated whole would lose its portable part the same way, and a type compiled into both assemblies would
///     bind silently to the local copy (CS0436 is suppressed repository-wide), so the two project files must take the
///     one list in opposite directions.
/// </summary>
public sealed class WindowsGuiSourcesRatchetTests
{
    private const string Gated = "// SPDX-License-Identifier: 0BSD\n#if WINDOWS_GUI\nnamespace A;\n#endif\n";
    private const string Partial = "namespace A;\n#if WINDOWS_GUI\ninternal static class B;\n#endif\n";
    private const string Nested = "#if WINDOWS_GUI\n#if DEBUG\nusing System;\n#endif\nnamespace A;\n#endif\n\n";
    private const string Closed = "#if WINDOWS_GUI\n#endif\nnamespace A;\n";
    private const string Branch = "#if WINDOWS_GUI\nnamespace A;\n#else\nnamespace B;\n#endif\n";

    /// <summary>Every Core/ or CLI/ file with a WINDOWS_GUI directive is listed and gated whole, and back.</summary>
    [Fact]
    public void EveryGatedFileUnderCoreAndCliIsListedAndGatedWhole()
    {
        var root = Path.Combine(SourceContract.RepoRoot, "src", "BethesdaMultitool");
        var sources = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var folder in new[] { "Core", "CLI" })
        {
            foreach (var path in Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs",
                         SearchOption.AllDirectories))
            {
                sources[Path.GetRelativePath(root, path).Replace('\\', '/')] = SourceContract.ReadSourceFile(path);
            }
        }

        var listed = ListedSources(SourceContract.ReadSource("src", "BethesdaMultitool", "WindowsGuiSources.props"));

        Assert.NotEmpty(listed);
        Assert.Empty(Failures(sources, listed));
    }

    /// <summary>
    ///     The library removes the list from its compile and the executable adds it on Windows only, after removing
    ///     Core/** and CLI/** on both targets. Near misses: the Include without the Windows condition (the files
    ///     compile into the portable executable, which has no WinUI) and the library without the Remove (each type in
    ///     both assemblies).
    /// </summary>
    [Fact]
    public void TheLibraryLeavesOutExactlyWhatTheWindowsTargetCompiles()
    {
        var library = XDocument.Parse(SourceContract.ReadSource("src", "BethesdaMultitool.Core",
            "BethesdaMultitool.Core.csproj"));
        var executable = XDocument.Parse(SourceContract.ReadSource("src", "BethesdaMultitool",
            "BethesdaMultitool.csproj"));

        Assert.Single(library.Descendants("Import"), static element =>
            (string?)element.Attribute("Project") == @"..\BethesdaMultitool\WindowsGuiSources.props");
        var libraryRemove = Assert.Single(library.Descendants("Compile"), static element =>
            (string?)element.Attribute("Remove") == "@(BmtWindowsGuiSource)");
        // MSBuild evaluates items in document order. Near miss: the Remove above the two Includes removes nothing,
        // so every listed file would compile into the library as well (each type in both assemblies).
        var libraryIncludes = library.Descendants("Compile").Where(static element =>
            element.Attribute("Include") is not null).ToList();
        Assert.Equal(2, libraryIncludes.Count);
        Assert.All(libraryIncludes, element => Assert.True(element.IsBefore(libraryRemove)));
        Assert.Single(executable.Descendants("Import"), static element =>
            (string?)element.Attribute("Project") == "WindowsGuiSources.props");
        var include = Assert.Single(executable.Descendants("Compile"), static element =>
            (string?)element.Attribute("Include") == "@(BmtWindowsGuiSource)");
        Assert.Equal("$(TargetFramework.Contains('windows'))", (string?)include.Parent?.Attribute("Condition"));
        var removed = Assert.Single(executable.Descendants("Compile"), static element =>
            (string?)element.Attribute("Remove") == @"Core\**;CLI\**");
        Assert.Null(removed.Parent?.Attribute("Condition"));
        // Near miss: the Windows Include above the Remove of Core\** and CLI\**, which would then drop every listed
        // file again (each lies under Core/ or CLI/), so the Windows executable would silently lose them.
        Assert.True(removed.IsBefore(include));
    }

    /// <summary>The check itself fails on each near miss and passes the shapes the tree uses.</summary>
    [Fact]
    public void TheCheckFailsOnEachNearMiss()
    {
        Assert.Empty(Failures(Sources(("Core/A.cs", Gated), ("CLI/N.cs", Nested), ("CLI/P.cs", "namespace P;\n")),
            Listed("Core/A.cs", "CLI/N.cs")));
        Assert.Single(Failures(Sources(("Core/A.cs", Gated)), Listed()));
        Assert.Single(Failures(Sources(("CLI/B.cs", Partial)), Listed()));
        Assert.Single(Failures(Sources(("CLI/B.cs", Partial)), Listed("CLI/B.cs")));
        Assert.Single(Failures(Sources(("CLI/C.cs", Closed)), Listed("CLI/C.cs")));
        Assert.Single(Failures(Sources(("CLI/E.cs", Branch)), Listed("CLI/E.cs")));
        Assert.Single(Failures(Sources(("CLI/P.cs", "namespace P;\n")), Listed("CLI/P.cs")));
        Assert.Single(Failures(Sources(), Listed("Core/Gone.cs")));
        Assert.Single(Failures(Sources(), Listed("App/X.cs")));
        Assert.Single(Failures(Sources(("Core/A.cs", Gated)), Listed("Core/A.cs", "Core/A.cs")));
        // Near misses of the directive count: a #define or #undef of WINDOWS_GUI in an unlisted library file changes
        // what the file compiles to as surely as an #if does, so each counts as a WINDOWS_GUI directive.
        Assert.Single(Failures(Sources(("CLI/D.cs", "#define WINDOWS_GUI\nnamespace D;\n")), Listed()));
        Assert.Single(Failures(Sources(("CLI/U.cs", "#undef WINDOWS_GUI\nnamespace U;\n")), Listed()));
    }

    /// <summary>The listed files, relative to src/BethesdaMultitool with '/' separators.</summary>
    private static List<string> ListedSources(string props)
    {
        var document = XDocument.Parse(props);
        var properties = document.Descendants("PropertyGroup").Elements()
            .ToDictionary(static element => element.Name.LocalName, static element => element.Value,
                StringComparer.Ordinal);
        properties["MSBuildThisFileDirectory"] = string.Empty;
        var listed = new List<string>();
        foreach (var item in document.Descendants("BmtWindowsGuiSource"))
        {
            var path = (string?)item.Attribute("Include") ?? string.Empty;
            for (var pass = 0; pass < 4 && path.Contains("$(", StringComparison.Ordinal); pass++)
            {
                foreach (var (name, value) in properties)
                {
                    path = path.Replace("$(" + name + ")", value, StringComparison.Ordinal);
                }
            }

            listed.Add(path.Replace('\\', '/'));
        }

        return listed;
    }

    /// <summary>One line per file that breaks the rule, empty when the list and the sources agree.</summary>
    private static List<string> Failures(Dictionary<string, string> sources, List<string> listed)
    {
        var failures = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in listed)
        {
            if (!seen.Add(path))
            {
                failures.Add(path + " is listed twice in WindowsGuiSources.props");
            }
            else if (!sources.TryGetValue(path, out var text))
            {
                failures.Add(path + " is listed in WindowsGuiSources.props but is no .cs file under Core/ or CLI/");
            }
            else if (!IsGatedWhole(text))
            {
                failures.Add(path + " is listed in WindowsGuiSources.props but is not gated whole by #if WINDOWS_GUI");
            }
        }

        foreach (var (path, text) in sources.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            if (!seen.Contains(path) && MentionsWindowsGui(text))
            {
                failures.Add(path + " has a WINDOWS_GUI directive: gate it whole and list it in " +
                             "WindowsGuiSources.props, or move its Windows part behind IWindowsNativeCapture");
            }
        }

        return failures;
    }

    /// <summary>Whether any preprocessor directive of the file names WINDOWS_GUI.</summary>
    private static bool MentionsWindowsGui(string text)
    {
        return text.Split('\n').Any(static line => DirectiveKind(line) is not null &&
                                                   line.Contains("WINDOWS_GUI", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Whether the file is one <c>#if WINDOWS_GUI</c> ... <c>#endif</c> after nothing but blank and comment lines,
    ///     with no <c>#else</c> or <c>#elif</c> of its own and nothing after its <c>#endif</c>.
    /// </summary>
    private static bool IsGatedWhole(string text)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var first = Array.FindIndex(lines, static line =>
            line.Trim().Length > 0 && !line.TrimStart().StartsWith("//", StringComparison.Ordinal));
        var last = Array.FindLastIndex(lines, static line => line.Trim().Length > 0);
        if (first < 0 || lines[first].Trim() != "#if WINDOWS_GUI" || lines[last].Trim() != "#endif")
        {
            return false;
        }

        var depth = 0;
        for (var index = first; index <= last; index++)
        {
            switch (DirectiveKind(lines[index]))
            {
                case "if":
                    depth++;
                    break;
                case "else" or "elif" when depth == 1:
                    return false;
                case "endif":
                    depth--;
                    if (depth == 0 && index != last)
                    {
                        return false;
                    }

                    break;
            }
        }

        return depth == 0;
    }

    /// <summary>The directive's keyword (if, elif, else, endif, define, undef), or null for any other line.</summary>
    private static string? DirectiveKind(string line)
    {
        var trimmed = line.TrimStart();
        if (!trimmed.StartsWith('#'))
        {
            return null;
        }

        var keyword = new string(trimmed[1..].TrimStart().TakeWhile(char.IsLetter).ToArray());
        return keyword is "if" or "elif" or "else" or "endif" or "define" or "undef" ? keyword : null;
    }

    private static Dictionary<string, string> Sources(params (string Path, string Text)[] files)
    {
        return files.ToDictionary(static file => file.Path, static file => file.Text, StringComparer.Ordinal);
    }

    private static List<string> Listed(params string[] paths)
    {
        return [.. paths];
    }
}
