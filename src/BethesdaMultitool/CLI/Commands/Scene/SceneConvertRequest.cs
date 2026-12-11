namespace BethesdaMultitool.CLI.Commands.Scene;

/// <summary>
///     The parsed <c>scene convert</c> command line (<see cref="SceneCommand.ExecuteConvertAsync" />): what to read, where to
///     write, and the options the shell maps onto Shared's conversion options.
/// </summary>
/// <param name="Input">A scene file, a directory of scenes, or a container.</param>
/// <param name="Output">An output directory, or an exact file name for a standalone scene file.</param>
/// <param name="Format">The writer: <c>glb</c> or <c>blend</c>.</param>
internal sealed record SceneConvertRequest(string Input, string Output, string Format)
{
    /// <summary>For a container input, the one entry to convert, or null.</summary>
    public string? Entry { get; init; }

    /// <summary>For a container input, whether to convert every scene it holds.</summary>
    public bool All { get; init; }

    /// <summary>The game whose units apply, or null.</summary>
    public string? Game { get; init; }

    /// <summary>Data folders companions resolve from, earlier first, or null to infer them.</summary>
    public IReadOnlyList<string>? DataRoots { get; init; }

    /// <summary>The finite positive multiplier applied after conversion to meters.</summary>
    public double Scale { get; init; } = 1;

    /// <summary>Whether existing scene outputs may be replaced.</summary>
    public bool Overwrite { get; init; }

    /// <summary>The <c>--layers</c> value, or null for the default.</summary>
    public string? Layers { get; init; }

    /// <summary>The <c>--include</c> values as typed, or null.</summary>
    public IReadOnlyList<string>? Include { get; init; }

    /// <summary>The <c>--blender</c> path, or null for the saved setting and discovery.</summary>
    public string? Blender { get; init; }

    /// <summary>The <c>--blender-memory</c> text, or null for Shared's default.</summary>
    public string? BlenderMemory { get; init; }

    /// <summary>The <c>--blender-timeout</c> text, or null for Shared's default.</summary>
    public string? BlenderTimeout { get; init; }
}
