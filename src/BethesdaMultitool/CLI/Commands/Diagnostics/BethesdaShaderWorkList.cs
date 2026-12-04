// SPDX-License-Identifier: 0BSD

using System.Text.Json;
using System.Text.RegularExpressions;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Utils;
using Slfx77.Multitool.WinUI.Direct3D12.Shaders;

namespace BethesdaMultitool.CLI.Commands.Diagnostics;

/// <summary>Exports the running renderer's embedded sources and inventory for the standalone Shared pack compiler.</summary>
internal static class BethesdaShaderWorkList
{
    private static readonly Regex Include = new(
        """^[ \t]*\#[ \t]*include[ \t]*["<]([^">\r\n]+)[">]""", RegexOptions.Multiline | RegexOptions.CultureInvariant);

    /// <summary>Writes only after every entry and header resolves against the current application's embedded resources.</summary>
    internal static Task WriteAsync(string path, CancellationToken token)
    {
        if (!string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("A shader work list requires a .json output path.", nameof(path));
        }

        return AtomicFileWriter.WriteAsync(path, async (temporary, cancellationToken) =>
        {
            var roots = ReadRoots();
            var permutations = ShaderPermutations.All.Select(p => new
            {
                key = new object[] { "bethesda", p.File, p.File, p.EntryPoint, p.Profile,
                    p.Macros.OrderBy(m => m.Name, StringComparer.Ordinal).Select(m => new { name = m.Name, value = m.Definition }) },
                diagnosticSourceName = p.File, purpose = p.Purpose
            });
            var work = new
            {
                compiler = new { family = "FXC", flags1 = (int)ShaderCompiler.AllowUnboundedDescriptorTables,
                    flags2 = 0, sourceEncoding = "UTF-8", optimizationLevel = 1, definitions = Array.Empty<object>() },
                inventory = "bethesda", sources = roots, permutations
            };
            await using var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await JsonSerializer.SerializeAsync(output, work, cancellationToken: cancellationToken).ConfigureAwait(false);
        }, cancellationToken: token);
    }

    internal sealed record Source(string name, string text, Dictionary<string, string> includes);

    internal static Dictionary<string, Source> ReadRoots()
    {
        var sources = GpuShaderCompiler12.ResourceIndex.Keys.ToDictionary(
            name => name, GpuShaderCompiler12.ReadSource, StringComparer.OrdinalIgnoreCase);
        var files = ShaderPermutations.All.Select(p => p.File).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        return files.ToDictionary(file => file, file => new Source(file, sources[file], ResolveIncludes(file, sources)));
    }

    /// <summary>Preserves each original include spelling and Bethesda's flat, case-insensitive resource lookup.</summary>
    private static Dictionary<string, string> ResolveIncludes(string root, Dictionary<string, string> sources)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.TryPop(out var file))
        {
            if (!visited.Add(file)) continue;
            foreach (Match directive in Include.Matches(sources[file]))
            {
                var requested = directive.Groups[1].Value;
                var header = Path.GetFileName(requested);
                result[requested] = sources[header];
                pending.Push(header);
            }
        }
        return result;
    }
}
