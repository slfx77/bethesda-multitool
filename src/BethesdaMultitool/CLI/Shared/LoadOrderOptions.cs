using System.CommandLine;

namespace BethesdaMultitool.CLI.Shared;

internal static class LoadOrderOptions
{
    internal static Option<string[]> CreateOption() => new("--load-order")
    {
        Description = CliText.Get("Cli_LoadOrderOptions_CreateOption_Description_Help"),
        AllowMultipleArgumentsPerToken = true,
        Arity = ArgumentArity.OneOrMore
    };

    internal static Option<bool> CreateAllowMissingMastersOption() => new("--allow-missing-masters")
    {
        Description = CliText.Get("Cli_LoadOrderOptions_CreateAllowMissingMastersOption_Description_Help")
    };

    internal static IReadOnlyList<string> ResolvePaths(string focusPath, string[] specs)
    {
        var focus = Path.GetFullPath(focusPath);
        var directory = Path.GetDirectoryName(focus)!;
        var paths = specs.SelectMany(s => s.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .Select(s => Path.GetFullPath(Path.IsPathRooted(s) ? s : Path.Combine(directory, s))).ToList();
        if (!paths.Contains(focus, StringComparer.OrdinalIgnoreCase)) { paths.Add(focus); }
        return paths;
    }
}
