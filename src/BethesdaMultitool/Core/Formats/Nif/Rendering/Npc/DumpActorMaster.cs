namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;

/// <summary>Finds the appearance master for a New Vegas capture in the selected build.</summary>
internal static class DumpActorMaster
{
    internal static string? Find(string? configuredDirectory, IReadOnlyList<string> selectedPlugins)
    {
        const string masterName = "FalloutNV.esm";
        if (configuredDirectory is not null)
        {
            var master = Path.Combine(configuredDirectory, masterName);
            if (File.Exists(master)) return master;
        }

        // Prefer an explicitly selected master over any copy beside a supplementary plugin.
        var explicitMaster = selectedPlugins.LastOrDefault(path =>
            Path.GetFileName(path).Equals(masterName, StringComparison.OrdinalIgnoreCase) && File.Exists(path));
        if (explicitMaster is not null) return explicitMaster;
        foreach (var plugin in selectedPlugins.Reverse())
        {
            if (!File.Exists(plugin) || Path.GetDirectoryName(plugin) is not { } directory) continue;
            var master = Path.Combine(directory, masterName);
            if (File.Exists(master)) return master;
        }
        // Some pre-release builds use another filename. Prefer a known New Vegas master
        // in the load order over guessing from an unrelated ESM in the configured folder.
        return Directory.Exists(configuredDirectory)
            ? Directory.EnumerateFiles(configuredDirectory!, "*.esm").FirstOrDefault() : null;
    }
}
