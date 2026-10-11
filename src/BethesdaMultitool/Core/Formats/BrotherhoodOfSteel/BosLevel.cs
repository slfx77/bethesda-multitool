namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     One level directory a <see cref="BosLevelLocator" /> found: <c>&lt;root&gt;/&lt;chapter&gt;/&lt;code&gt;/</c>
///     holding <c>&lt;code&gt;.DDF</c>, every part spelled as the tree spells it.
/// </summary>
/// <param name="DataRoot">The data root (<c>DATA</c> on the PS2 tree, <c>resx</c> on the Xbox tree; empty when the tree IS the root).</param>
/// <param name="Chapter">The chapter directory (<c>C1</c>, <c>c3</c>, <c>T</c>).</param>
/// <param name="Code">The level directory, the level's directory code (<c>BAR</c>, <c>CRB_1a</c>).</param>
/// <param name="DirectoryPath">The level directory's tree path.</param>
/// <param name="DataFilePath">The level <c>.DDF</c>'s tree path.</param>
internal sealed record BosLevelDirectory(
    string DataRoot,
    string Chapter,
    string Code,
    string DirectoryPath,
    string DataFilePath);

/// <summary>How a level's texture pack was found.</summary>
internal enum BosLevelPackSource
{
    /// <summary>Not found: no <c>_T</c> clump, or neither rule names one section.</summary>
    None,

    /// <summary>The <c>_T</c> section tagged with the asset hash of the lower-cased long name plus <c>.tex</c> (spec 9.1).</summary>
    LongName,

    /// <summary>
    ///     The plan's fallback when no long name verifies: the one <c>_T</c> section whose length equals the furthest
    ///     chunk end of the world's own texture cell table (2,048-aligned chunks ending exactly at a section's end).
    /// </summary>
    CellTable
}

/// <summary>A level <see cref="BosLevelLocator.TryLoad" /> accepted: its record, its world and where its files are.</summary>
internal sealed class BosLevel
{
    /// <summary>Where the level lives.</summary>
    public required BosLevelDirectory Directory { get; init; }

    /// <summary>The console, chosen from content (the world's elements, else the slot-7 water texture).</summary>
    public required BosPlatform Platform { get; init; }

    /// <summary>The level record (the <c>.DDF</c>'s one class-8 record).</summary>
    public required BosLevelRecord Record { get; init; }

    /// <summary>Each slot's home among the resident clumps, searched in the platform's load order.</summary>
    public required IReadOnlyList<BosLevelSlotResolution> Slots { get; init; }

    /// <summary>The clump the world section came from (<c>&lt;code&gt;.CLP</c> on every retail level).</summary>
    public required string WorldClumpPath { get; init; }

    /// <summary>The world section inside <see cref="WorldClumpPath" />.</summary>
    public required BosClumpSection WorldSection { get; init; }

    /// <summary>The parsed world.</summary>
    public required BosWorldFile World { get; init; }

    /// <summary>
    ///     The long name, verified by both hashes (spec 1.6): its name hash is the record's key and the asset hash of
    ///     its lower-cased form plus <c>.tex</c> is a section of the <c>_T</c> clump. Null when no candidate verifies.
    /// </summary>
    public string? LongName { get; init; }

    /// <summary>The <c>_T</c> clump's tree path, or null when the level has none.</summary>
    public string? TextureClumpPath { get; init; }

    /// <summary>The texture pack's section in the <c>_T</c> clump, or null.</summary>
    public BosClumpSection? TexturePack { get; init; }

    /// <summary>How <see cref="TexturePack" /> was found.</summary>
    public required BosLevelPackSource PackSource { get; init; }

    /// <summary>Everything the load approximated, fell back on or found inconsistent, one sentence each.</summary>
    public required IReadOnlyList<string> Diagnostics { get; init; }
}
