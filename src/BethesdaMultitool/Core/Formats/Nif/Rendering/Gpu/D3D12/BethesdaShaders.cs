// SPDX-License-Identifier: 0BSD

using System.Collections.Frozen;
using Slfx77.Multitool.WinUI.Direct3D12.Shaders;
using Vortice.Direct3D;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>Serves the shader programs the renderers draw with, from the pack that BMT's build writes.</summary>
/// <remarks>
///     <see cref="ShaderPermutations" /> lists every program with its shader model. Shared's pack tool compiles that
///     list when BMT is built, and <see cref="ShaderPackCache" /> reads the result beside the executable. Nothing is
///     compiled here. A pack that is missing, damaged or out of date, and a program that it lacks, each give a
///     <see cref="ShaderPackException" /> that names the file, the program and the reason.
/// </remarks>
internal static class BethesdaShaders
{
    private static readonly FrozenDictionary<string, ShaderPermutation> ByRequest = ShaderPermutations.All
        .ToFrozenDictionary(
            static program => Describe(program.SourceName, program.EntryPoint, program.Definitions),
            StringComparer.Ordinal);

    // PublicationOnly: the viewer warm-up opens the pack on a worker thread at app start. A UI thread that asks for a
    // program meanwhile reads its own copy instead of entering the Lazy's monitor wait, which pumps on the STA thread
    // (the 0xc000027b reentrancy fail-fast). The first copy published wins, and every caller gets that one.
    private static readonly Lazy<ShaderPackCache> Pack = new(OpenPack, LazyThreadSafetyMode.PublicationOnly);

    /// <summary>Gets BMT's shader list as Shared reads it; its pack is <c>bethesda.shaderpack</c>.</summary>
    internal static ShaderInventory Inventory { get; } =
        new("bethesda", new EmbeddedShaderSourceProvider(), ShaderPermutations.All);

    /// <summary>Gets what the pack has served so far, or zeros while it is not open.</summary>
    internal static ShaderPackCacheStatistics Statistics => Pack.IsValueCreated ? Pack.Value.Statistics : default;

    /// <summary>Opens and checks the pack now, on the calling thread, unless it is open already.</summary>
    /// <exception cref="ShaderPackException">The pack is missing, damaged or out of date.</exception>
    internal static void Load()
    {
        _ = Pack.Value;
    }

    /// <summary>Gets one program's bytecode; the list decides its shader model, so callers do not state it.</summary>
    /// <param name="file">The shader file, such as <c>reference.frag.hlsl</c>.</param>
    /// <param name="entryPoint">The entry point.</param>
    /// <param name="definitions">The definitions that select the variant, in any order.</param>
    /// <returns>The pack's own read-only bytes; every request for a program returns the same memory.</returns>
    /// <exception cref="ShaderPackException">The list or pack has no such program, or the pack is unusable.</exception>
    internal static ReadOnlyMemory<byte> Get(string file, string entryPoint, params ShaderMacro[] definitions)
    {
        var request = Describe(file, entryPoint, definitions);
        if (!ByRequest.TryGetValue(request, out var program))
        {
            throw new ShaderPackException(Inventory.Identifier, ShaderInventoryPack.GetFileName(Inventory.Identifier),
                request, "ShaderPermutations does not list this program");
        }

        return Pack.Value.GetBytecode(Inventory, program);
    }

    /// <summary>Lists the programs served so far, so a profiler run can name the shaders its pictures used.</summary>
    /// <returns>A snapshot, ordered ordinally.</returns>
    internal static string[] KeysInUse()
    {
        return Pack.IsValueCreated ? Pack.Value.KeysInUse() : [];
    }

    /// <summary>Opens and checks the pack beside the executable.</summary>
    /// <returns>The open pack.</returns>
    private static ShaderPackCache OpenPack()
    {
        return ShaderPackCache.Open(AppContext.BaseDirectory, [Inventory]);
    }

    /// <summary>Names a program without its shader model.</summary>
    /// <param name="file">The shader file.</param>
    /// <param name="entryPoint">The entry point.</param>
    /// <param name="definitions">The definitions, in any order.</param>
    /// <returns>The same text for every order of the same definitions.</returns>
    private static string Describe(string file, string entryPoint, IEnumerable<ShaderMacro> definitions)
    {
        var sorted = definitions.Select(static definition => $"{definition.Name}={definition.Definition}")
            .Order(StringComparer.Ordinal);
        return $"{file}|{entryPoint}|{string.Join(',', sorted)}";
    }
}
