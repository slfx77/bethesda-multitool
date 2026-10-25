using System.Buffers.Binary;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>The portable command reports the native platform requirement before opening GPU or archive resources.</summary>
[Collection(SequentialIntegrationGroup.Name)]
public sealed class NpcNativeCapturePortableTests
{
    /// <summary>A source-identified original Skyrim request cannot silently enter the legacy sprite renderer.</summary>
    [Fact]
    public void SkyrimGpuRequestReportsWindowsRequirementBeforeOpeningArchives()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var plugin = Path.Combine(directory.Path, "Skyrim.esm");
        var meshes = Path.Combine(directory.Path, "meshes.bsa");
        var textures = Path.Combine(directory.Path, "textures.bsa");
        var output = Path.Combine(directory.Path, "output");
        var header = new byte[12];
        BinaryPrimitives.WriteSingleLittleEndian(header, 1.7f);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(8), 0x800);
        File.WriteAllBytes(plugin, EsmTestRecordBuilder.BuildRecordWithSubrecordsLE("TES4", 0, ("HEDR", header)));
        // Existing files pass path admission; invalid archive bytes prove this refusal precedes archive opening.
        File.WriteAllBytes(meshes, [0x01, 0x02]);
        File.WriteAllBytes(textures, [0x03, 0x04]);
        var settings = new NpcRenderSettings
        {
            EsmPath = plugin, MeshesBsaPath = meshes, ExplicitTexturesBsaPaths = [textures],
            OutputDir = output, ForceGpu = true, BindPose = true
        };

        var exception = Assert.Throws<PlatformNotSupportedException>(() => NpcRenderPipeline.Run(settings));

        Assert.Contains("Windows", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Direct3D 12", exception.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFiles(output));
    }
}
