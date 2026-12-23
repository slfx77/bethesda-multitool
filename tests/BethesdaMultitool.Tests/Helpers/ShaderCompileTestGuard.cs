using Xunit;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Gate for tests that compile HLSL of their own with the real D3D shader compiler (Vortice D3DCompile),
///     which needs no GPU device but costs seconds of CPU time. BMT's programs need no such test: the build
///     compiles every one for the shader pack, and tests read them from it. Opt in with
///     <c>RUN_SHADER_COMPILE_TESTS=1</c> when touching HLSL. Source-text contract assertions stay ungated.
/// </summary>
internal static class ShaderCompileTestGuard
{
    public const string Category = "ShaderCompile";
    private const string EnabledValue = "1";

    public static void SkipUnlessEnabled()
    {
        TestCategories.RequireCurrent(Category);
        var value = Environment.GetEnvironmentVariable("RUN_SHADER_COMPILE_TESTS");
        Assert.SkipWhen(
            !string.Equals(value, EnabledValue, StringComparison.Ordinal),
            "Shader-compile tests are disabled by default — they invoke the real D3D compiler. "
            + "Set RUN_SHADER_COMPILE_TESTS=1 to run them.");
    }
}
