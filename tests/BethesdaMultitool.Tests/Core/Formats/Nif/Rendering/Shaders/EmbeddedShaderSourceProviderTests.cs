using System.Text;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Shaders;

/// <summary>Checks how BMT's embedded shader sources resolve, alone and inside Shared's compiler.</summary>
public sealed class EmbeddedShaderSourceProviderTests
{
    /// <summary>Root and nested requests use the flat, case-insensitive index whatever their parent.</summary>
    /// <param name="requestedName">A bare or directory-qualified spelling of the same embedded header.</param>
    [Theory]
    [InlineData("fog.hlsli")]
    [InlineData("FOG.HLSLI")]
    [InlineData("unrelated/nested/FOG.HLSLI")]
    public void ProviderResolvesFlatNamesWithoutParentDirectoryCoupling(string requestedName)
    {
        var provider = new EmbeddedShaderSourceProvider();
        var expected = EmbeddedShaderSourceProvider.ReadSource("fog.hlsli");
        var root = provider.Load(requestedName, null);
        var nested = provider.Load(requestedName, "another/tree/root.hlsl");
        Assert.Equal(expected, root.Text);
        Assert.Equal(expected, nested.Text);
        Assert.Equal("fog.hlsli", root.Name, ignoreCase: true);
        Assert.Equal(root.Name, nested.Name);
        var atmosphere = provider.Load("ATMOSPHERE.HLSLI", nested.Name);
        Assert.Equal(EmbeddedShaderSourceProvider.ReadSource("atmosphere.hlsli"), atmosphere.Text);
    }

    /// <summary>A missing include is an error that names it, never another resource.</summary>
    [Fact]
    public void ProviderReportsMissingEmbeddedHeader()
    {
        var provider = new EmbeddedShaderSourceProvider();
        var failure = Assert.Throws<FileNotFoundException>(() =>
            provider.Load("unrelated/__adapter_missing_header__.hlsli", "reference.frag.hlsl"));
        Assert.Contains("__adapter_missing_header__.hlsli", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>The compiler gets a directory-qualified header and its real nested atmosphere include.</summary>
    [Fact]
    [Trait("Category", TestCategories.ShaderCompile)]
    public void CompilerResolvesNestedEmbeddedIncludes()
    {
        RequireNativeCompiler();
        const string source = """
            #include "unrelated/nested/FOG.HLSLI"
            float4 main(float4 position : SV_Position) : SV_Target
            {
                return float4(ApplyFogAtDistance(float3(0.2, 0.4, 0.6), position.x), 1);
            }
            """;
        var bytecode = ShaderProbeCompiler.Compile(source, "adapter-nested-include.hlsl", "main", "ps_5_1");
        TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
        Assert.True(bytecode.Length > 4);
        Assert.Equal("DXBC", Encoding.ASCII.GetString(bytecode, 0, 4));
    }

    /// <summary>Honors the existing opt-in compiler gate and cancellation before any synchronous native work.</summary>
    private static void RequireNativeCompiler()
    {
        ShaderCompileTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(!OperatingSystem.IsWindows(), "The shared shader compiler requires Windows D3DCompiler.");
        TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
    }
}
