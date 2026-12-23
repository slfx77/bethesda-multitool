using System.Text.RegularExpressions;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.WinUI.Direct3D12.Shaders;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Shaders;

/// <summary>
///     Structural guards over the shader list and its embedded sources. All read text only, in milliseconds. They turn
///     what would otherwise appear at run time, as a missing 3D view, into test failures.
/// </summary>
public sealed class ShaderInventoryTests
{
    private const string ResourcePrefix = "BethesdaMultitool.Shaders.";

    private static readonly string ShaderDirectory = Path.Combine(
        SourceContract.RepoRoot, "src", "BethesdaMultitool",
        "Core", "Formats", "Nif", "Rendering", "Gpu", "Shaders");

    private static readonly Regex IncludeDirective = new(
        @"#include\s+""([^""]+)""", RegexOptions.Compiled);

    private static readonly Regex EntryPointName = new(
        "^main[A-Za-z0-9_]*$", RegexOptions.Compiled);

    private static string[] EmbeddedShaderNames()
    {
        return
        [
            .. typeof(ShaderPermutations).Assembly
                .GetManifestResourceNames()
                .Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal))
                .Select(n => n[ResourcePrefix.Length..])
        ];
    }

    [Fact]
    public void EveryShaderOnDiskIsEmbedded()
    {
        // The csproj glob is the single point of failure between "I added a shader" and "the shader
        // exists at runtime". It was previously `Shaders\*.hlsl` — single star, .hlsl only — so a
        // shader in a subdirectory, or any .hlsli header, was silently NOT embedded and surfaced only
        // as a FileNotFoundException the first time that code path ran. There is no build error for
        // this, which is exactly why it needs a test.
        var onDisk = Directory
            .EnumerateFiles(ShaderDirectory, "*.hlsl*", SearchOption.AllDirectories)
            .Select(Path.GetFileName)
            .OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var embedded = EmbeddedShaderNames().ToHashSet(StringComparer.OrdinalIgnoreCase);

        var missing = onDisk.Except(embedded, StringComparer.OrdinalIgnoreCase).Order().ToArray();
        Assert.True(
            missing.Length == 0,
            $"On disk but NOT embedded (widen the csproj glob): {string.Join(", ", missing)}");

        var orphaned = embedded.Except(onDisk, StringComparer.OrdinalIgnoreCase).Order().ToArray();
        Assert.True(
            orphaned.Length == 0,
            $"Embedded but no longer on disk (stale obj/ artifacts?): {string.Join(", ", orphaned)}");
    }

    [Fact]
    public void ShaderFilenamesAreGloballyUnique()
    {
        // Runtime lookup is an exact dictionary hit keyed on the flat file name, and the csproj's
        // explicit LogicalName makes a collision a build error. This asserts the invariant directly
        // so the failure names the offender instead of surfacing as a duplicate-resource build error.
        var duplicates = EmbeddedShaderNames()
            .GroupBy(n => n, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .Order()
            .ToArray();

        Assert.True(duplicates.Length == 0, $"Duplicate shader file names: {string.Join(", ", duplicates)}");
    }

    /// <summary>
    ///     Every embedded program and every entry point it declares is listed, every listed one exists, and every
    ///     include resolves. A new shader or entry point without a list entry fails here instead of being missing
    ///     from the shader pack.
    /// </summary>
    [Fact]
    public void TheListReachesEveryEmbeddedProgramAndEntryPoint()
    {
        var problems = ShaderInventoryValidation.Validate(
            BethesdaShaders.Inventory,
            EmbeddedShaderNames().Where(name => name.EndsWith(".hlsl", StringComparison.OrdinalIgnoreCase)),
            EntryPointName);

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    /// <summary>The build is the only place that compiles BMT's shaders; the application reads the pack.</summary>
    [Fact]
    public void TheApplicationNeverCompilesAShader()
    {
        foreach (var file in SourceContract.ProductionSourcePaths.Where(
                     path => Path.GetExtension(path).Equals(".cs", StringComparison.OrdinalIgnoreCase)))
        {
            var text = SourceContract.ReadSourceFile(file);
            Assert.DoesNotContain("Compiler.Compile(", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Compiler.CompileSource(", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void EveryIncludeDirectiveResolvesToAnEmbeddedHeader()
    {
        // #include is resolved by EmbeddedShaderSourceProvider against the same flat embedded index as
        // top-level shaders, ignoring directory components. Without this guard a typo'd or
        // un-embedded header that no listed program reaches would go unnoticed.
        foreach (var name in EmbeddedShaderNames())
        {
            var source = EmbeddedShaderSourceProvider.ReadSource(name);
            foreach (Match match in IncludeDirective.Matches(source))
            {
                var header = Path.GetFileName(match.Groups[1].Value);
                Assert.True(
                    header.EndsWith(".hlsli", StringComparison.OrdinalIgnoreCase),
                    $"{name}: #include \"{match.Groups[1].Value}\" must reference a .hlsli header.");
                Assert.True(
                    EmbeddedShaderSourceProvider.ResourceIndex.ContainsKey(header),
                    $"{name}: included header '{header}' is not an embedded shader resource.");
            }
        }
    }
}
