using System.Collections.Frozen;
using System.Text;
using Slfx77.Multitool.WinUI.Direct3D12.Shaders;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>Resolves shader text through Bethesda's flat, case-insensitive embedded-resource index.</summary>
/// <remarks>Directory components and including-source names do not affect resolution because embedded
/// shader file names are globally unique. The provider holds no state and serves any thread.</remarks>
internal sealed class EmbeddedShaderSourceProvider : IShaderSourceProvider
{
    /// <summary>Logical-name prefix stamped onto every shader by the csproj EmbeddedResource item.</summary>
    private const string ResourcePrefix = "BethesdaMultitool.Shaders.";

    // PublicationOnly for the reason stated at BethesdaShaders.Pack, whose opening reads every source.
    private static readonly Lazy<FrozenDictionary<string, string>> Index = new(
        BuildIndex,
        LazyThreadSafetyMode.PublicationOnly);

    /// <summary>Shader file name → manifest resource name. Exact, case-insensitive on the file name.</summary>
    internal static FrozenDictionary<string, string> ResourceIndex => Index.Value;

    /// <summary>Loads a root shader or include using only its file name.</summary>
    /// <param name="name">Requested shader or include path; directory components are ignored.</param>
    /// <param name="includingSource">Parent source identity, unused by the flat embedded-name policy.</param>
    /// <returns>The file-name identity and complete embedded shader text.</returns>
    /// <exception cref="FileNotFoundException">No embedded shader has the requested file name.</exception>
    public ShaderSource Load(string name, string? includingSource)
    {
        var fileName = Path.GetFileName(name);
        return new ShaderSource(fileName, ReadSource(fileName));
    }

    /// <summary>Reads an embedded shader's text by exact file name.</summary>
    /// <param name="fileName">File name resolved case-insensitively against the manifest index.</param>
    /// <returns>The complete embedded UTF-8 shader text.</returns>
    /// <exception cref="FileNotFoundException">No shader has the requested embedded file name.</exception>
    internal static string ReadSource(string fileName)
    {
        if (!Index.Value.TryGetValue(fileName, out var resourceName))
        {
            throw new FileNotFoundException(
                $"Embedded shader '{fileName}' not found. Known: {string.Join(", ", Index.Value.Keys.Order())}");
        }

        using var stream = typeof(EmbeddedShaderSourceProvider).Assembly.GetManifestResourceStream(resourceName)!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>Indexes the assembly's flat shader names and rejects ambiguous manifest entries.</summary>
    /// <returns>An immutable case-insensitive file-name-to-resource-name lookup.</returns>
    /// <exception cref="InvalidOperationException">Two embedded resources have the same shader file name.</exception>
    private static FrozenDictionary<string, string> BuildIndex()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var resource in typeof(EmbeddedShaderSourceProvider).Assembly.GetManifestResourceNames())
        {
            if (!resource.StartsWith(ResourcePrefix, StringComparison.Ordinal))
            {
                continue;
            }

            var fileName = resource[ResourcePrefix.Length..];
            // Reject duplicate logical names rather than silently selecting one resource.
            if (!map.TryAdd(fileName, resource))
            {
                throw new InvalidOperationException(
                    $"Duplicate embedded shader name '{fileName}' ('{map[fileName]}' vs '{resource}').");
            }
        }

        return map.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }
}
