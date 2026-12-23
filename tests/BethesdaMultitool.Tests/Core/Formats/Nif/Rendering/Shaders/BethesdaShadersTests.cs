// SPDX-License-Identifier: 0BSD

using System.Runtime.InteropServices;
using BethesdaMultitool.CLI.Commands.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Abstractions;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Vegetation;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.WinUI.Direct3D12.Shaders;
using Vortice.Direct3D;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Shaders;

/// <summary>
///     BMT's shader programs as the renderers get them: from the pack that this build wrote beside the tests. A program
///     that does not compile fails the build, so these tests hold the list, the pack and the requests together.
/// </summary>
public sealed class BethesdaShadersTests
{
    /// <summary>The pack holds every listed program, compiled; a repeated request copies nothing.</summary>
    [Fact]
    public void ThePackServesEveryListedProgramWithoutCopies()
    {
        foreach (var program in ShaderPermutations.All)
        {
            ShaderMacro[] definitions = [.. program.Definitions];
            var first = BethesdaShaders.Get(program.SourceName, program.EntryPoint, definitions);
            Array.Reverse(definitions);
            var again = BethesdaShaders.Get(program.SourceName, program.EntryPoint, definitions);

            Assert.True(first.Span.StartsWith("DXBC"u8), program.ToString());
            Assert.True(MemoryMarshal.TryGetArray(first, out var kept), program.ToString());
            Assert.True(MemoryMarshal.TryGetArray(again, out var other), program.ToString());
            Assert.Same(kept.Array, other.Array);
        }

        Assert.Equal(ShaderPermutations.All.Count, BethesdaShaders.Inventory.Permutations.Count);
        Assert.Contains("bethesda: " + BethesdaShaders.Inventory.Permutations[0].Key, BethesdaShaders.KeysInUse());
    }

    /// <summary>A request that the list lacks says which program was asked for; nothing compiles it instead.</summary>
    [Fact]
    public void AnUnlistedProgramIsAnErrorThatNamesIt()
    {
        var failure = Assert.Throws<ShaderPackException>(static () =>
            BethesdaShaders.Get("reference.frag.hlsl", "main", new ShaderMacro("NO_SUCH_VARIANT", "1")));

        Assert.Contains("reference.frag.hlsl", failure.Message, StringComparison.Ordinal);
        Assert.Contains("NO_SUCH_VARIANT=1", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>Every game's grass pairs resolve with the definitions that the pipeline factory gives them.</summary>
    [Fact]
    public void EveryGamesGrassPairIsListed()
    {
        ShaderMacro[] instanced = [new("GRASS_INSTANCED", "1")];
        ShaderMacro[] coverage = [new("ALPHA_TO_COVERAGE", "1")];
        var served = 0;
        foreach (var game in Enum.GetValues<BethesdaGame>())
        {
            Check(GrassShaderProfile.ForGame(game), null, null);
            Check(GrassShaderProfile.InstancedBlendForGame(game), instanced, null);
            Check(GrassShaderProfile.InstancedForGame(game), null, null);
            Check(GrassShaderProfile.InstancedForGame(game), null, coverage);
        }

        Assert.True(served > 0);

        void Check(GameShaderPair pair, ShaderMacro[]? vertexMacros, ShaderMacro[]? pixelMacros)
        {
            var programs = pair.GetPrograms(vertexMacros, pixelMacros);
            Assert.Equal(pair.Enabled, programs is not null);
            served += programs is null ? 0 : 1;
        }
    }

    /// <summary>The build step writes exactly the list, and leaves an unchanged file alone.</summary>
    /// <returns>Completion.</returns>
    [Fact]
    public async Task TheListIsWrittenOnceAndHoldsEveryProgram()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var folder = Directory.CreateTempSubdirectory("bmt-shader-list-");
        try
        {
            var path = Path.Combine(folder.FullName, "obj", "bethesda.shaderwork");
            Assert.Equal(0, await WriteShaderListCommand.WriteAsync(path, cancellationToken));
            var written = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(path, written);
            Assert.Equal(0, await WriteShaderListCommand.WriteAsync(path, cancellationToken));
            Assert.Equal(written, File.GetLastWriteTimeUtc(path));

            await using (var stream = File.OpenRead(path))
            {
                var list = ShaderInventoryWorkList.Read(stream);
                Assert.Equal("bethesda", list.Identifier);
                Assert.Equal(BethesdaShaders.Inventory.Permutations.Select(static program => program.Key),
                    list.Permutations.Select(static program => program.Key));
            }

            await File.AppendAllTextAsync(path, " ", cancellationToken);
            Assert.Equal(0, await WriteShaderListCommand.WriteAsync(path, cancellationToken));
            Assert.NotEqual(' ', (await File.ReadAllTextAsync(path, cancellationToken))[^1]);
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
