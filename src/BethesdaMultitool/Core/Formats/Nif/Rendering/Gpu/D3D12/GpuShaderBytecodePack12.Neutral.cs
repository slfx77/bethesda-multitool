// SPDX-License-Identifier: 0BSD

#if BMT_SHADER_PACK_V2
using System.Reflection;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands.Diagnostics;
using Slfx77.Multitool.WinUI.Direct3D12.Shaders;
using NeutralPermutation = Slfx77.Multitool.WinUI.Direct3D12.Shaders.ShaderPermutation;
#endif

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

internal sealed partial class GpuShaderBytecodePack12
{
    /// <summary>Recognizes an optional v2 sidecar while retaining the original v1 reader and its inventory checks.</summary>
    internal static GpuShaderBytecodePack12 ReadCurrent(Stream input)
    {
#if BMT_SHADER_PACK_V2
        var offset = input.Position;
        Span<byte> magic = stackalloc byte[8];
        input.ReadExactly(magic);
        input.Position = offset;
        if (magic.SequenceEqual("MTSHPACK"u8)) return ReadNeutral(input);
#endif
        return Read(input, ComputeCurrentFingerprint(), CurrentPermutationKeys());
    }

#if BMT_SHADER_PACK_V2
    private GpuShaderBytecodePack12(IReadOnlyDictionary<string, ReadOnlyMemory<byte>> neutral)
    {
        _lookup = neutral.TryGetValue;
        Count = neutral.Count;
    }

    /// <summary>Checks the complete six-field inventory and the producing compiler without loading a compiler on the rendering machine.</summary>
    internal static GpuShaderBytecodePack12 ReadNeutral(Stream input)
    {
        var identity = typeof(GpuShaderBytecodePack12).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .SingleOrDefault(a => a.Key == "BethesdaShaderFxcIdentity")?.Value;
        if (string.IsNullOrWhiteSpace(identity))
            throw new InvalidDataException("This build has no recorded FXC compiler identity for the Bethesda shader inventory.");

        var formats = ShaderPermutations.All.Select(p => new
        {
            Runtime = GpuShaderCompiler12.BuildCacheKey(p.File, p.EntryPoint, p.Profile, p.Macros),
            Neutral = new ShaderPermutationKey("bethesda", p.File, p.File, p.EntryPoint, p.Profile,
                p.Macros.Select(m => KeyValuePair.Create(m.Name, m.Definition)))
        }).ToArray();
        string[] args = ["flags1", ((int)ShaderCompiler.AllowUnboundedDescriptorTables).ToString(System.Globalization.CultureInfo.InvariantCulture),
            "flags2", "0", "encoding", "UTF-8"];
        var inventory = new ShaderInventory("bethesda", FingerprintSources(),
            formats.Select(f => new NeutralPermutation(f.Neutral, f.Neutral.File, identity, args)));
        var decoded = ShaderInventoryPack.Read(input, inventory);
        var entries = new Dictionary<string, ReadOnlyMemory<byte>>(decoded.Count, StringComparer.Ordinal);
        foreach (var entry in formats)
        {
            if (!decoded.TryGetBytecode(entry.Neutral, out var bytes) || !entries.TryAdd(entry.Runtime, bytes))
                throw new InvalidDataException($"The Bethesda shader inventory cannot uniquely resolve '{entry.Runtime}'.");
        }
        return new GpuShaderBytecodePack12(entries);
    }

    private static IEnumerable<KeyValuePair<string, string>> FingerprintSources()
    {
        foreach (var (id, source) in BethesdaShaderWorkList.ReadRoots())
        {
            yield return KeyValuePair.Create(JsonSerializer.Serialize(new[] {id, "root", id}), source.text);
            foreach (var (name, text) in source.includes)
                yield return KeyValuePair.Create(JsonSerializer.Serialize(new[] {id, "include", name}), text);
        }
    }
#endif
}
