using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>One object asset found among the resident clumps: the tree path of its clump and its section.</summary>
/// <param name="ClumpPath">The clump's path in <see cref="BosLevelSceneFileTree" />.</param>
/// <param name="Section">The section.</param>
/// <param name="Homes">How many searched clumps hold the tag (the first in load order wins).</param>
internal sealed record BosLevelSceneObjectHome(string ClumpPath, BosClumpSection Section, int Homes);

/// <summary>Where an object asset's section lies, for the source locations of what is built from it.</summary>
/// <param name="Identity">The clump companion's identity (its occurrence), or its tree path.</param>
/// <param name="Element">The section's element identity in the clump (<c>#XXXXXXXX</c>).</param>
/// <param name="Offset">The section's offset in the clump.</param>
/// <param name="Reference">The clump companion's asset reference, or null.</param>
internal sealed record BosLevelSceneObjectSource(string Identity, string Element, long Offset, AssetReference? Reference)
{
    /// <summary>A location inside the section.</summary>
    /// <param name="length">The located bytes.</param>
    /// <param name="suffix">Appended to the element identity (<c>/clut</c>).</param>
    /// <param name="within">The located bytes' offset in the section.</param>
    /// <returns>The location.</returns>
    public SceneSourceLocation Location(long length, string suffix = "", long within = 0)
    {
        return new SceneSourceLocation(Identity, Element + suffix, Offset + within, length, Reference);
    }
}

/// <summary>
///     The resident clumps an object's mesh and texture tags are searched in (BoS level plan, slice S9), in the console's
///     load order (spec 1.4), opened from the level read's tree by header and table only, as
///     <see cref="BosLevelLocator" /> opens them for the level record's slots.
/// </summary>
/// <remarks>
///     <para>
///         Order: PS2 <c>GLOBAL.CLP</c>, <c>INVENTRY.CLP</c>, <c>&lt;code&gt;.CLP</c>, <c>&lt;code&gt;_S.CLP</c>,
///         <c>GLOBAL_S.CLP</c>; Xbox the same then <c>GLOBAL_X.CLP</c> and <c>INV_SWAP.CLP</c>. The player clumps (loaded
///         between the level clump and <c>_S</c> on the PS2) depend on the character and are not searched; the first clump
///         in the order that holds a tag answers, as the engine's lookup across its loaded clumps does. A clump the read did
///         not resolve, or that does not open, is skipped.
///     </para>
///     <para>
///         ⚑ Measured (scripts/census_objects.py, 2026-10-12): every mesh and texture tag of the 7,799 PS2 and 7,701 Xbox
///         placed objects resolves; 861 placements on each disc take their mesh from GLOBAL.CLP, the rest from their level
///         clump; textures come from GLOBAL.CLP (PS2, 861) or the level clump, and on the Xbox 51 placements' textures from
///         GLOBAL_X.CLP alone, the clump the Xbox order adds (so the load's second Xbox pass matters to the objects).
///     </para>
/// </remarks>
internal sealed class BosLevelSceneObjectResidents
{
    private static readonly string[] Ps2Globals = ["GLOBAL.CLP", "INVENTRY.CLP"];
    private static readonly string[] Ps2LateGlobals = ["GLOBAL_S.CLP"];
    private static readonly string[] XboxLateGlobals = ["GLOBAL_S.CLP", "GLOBAL_X.CLP", "INV_SWAP.CLP"];

    private readonly List<(string Path, BosClumpFile Clump)> _clumps = [];
    private readonly BosLevelSceneFileTree _tree;

    /// <summary>Opens the resident clumps of one level read (see the type remarks).</summary>
    /// <param name="inputs">The loaded level.</param>
    public BosLevelSceneObjectResidents(BosLevelSceneInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        _tree = inputs.Tree;
        var directory = inputs.Level.Directory;
        var order = new List<string>(Ps2Globals)
        {
            directory.DirectoryPath + "/" + directory.Code + ".CLP",
            directory.DirectoryPath + "/" + directory.Code + "_S.CLP"
        };
        order.AddRange(inputs.Level.Platform == BosPlatform.Ps2 ? Ps2LateGlobals : XboxLateGlobals);
        foreach (var path in order)
        {
            using var stream = _tree.OpenRead(path);
            if (stream is not null && BosClumpFile.TryOpen(stream, path, out var clump, out _))
            {
                _clumps.Add((path, clump));
            }
        }
    }

    /// <summary>The clumps searched, in load order (their tree paths).</summary>
    public IEnumerable<string> Paths => _clumps.Select(static clump => clump.Path);

    /// <summary>The first clump in load order holding <paramref name="tag" />, or null.</summary>
    /// <param name="tag">The asset hash.</param>
    /// <returns>Where it is, or null when no searched clump holds it.</returns>
    public BosLevelSceneObjectHome? Find(uint tag)
    {
        BosLevelSceneObjectHome? first = null;
        var homes = 0;
        foreach (var (path, clump) in _clumps)
        {
            if (!clump.TryFind(tag, out var section))
            {
                continue;
            }

            homes++;
            first ??= new BosLevelSceneObjectHome(path, section, 0);
        }

        return first is null ? null : first with { Homes = homes };
    }

    /// <summary>Reads one found section within a bound, or says why not.</summary>
    /// <param name="home">Where the section is.</param>
    /// <param name="bound">The most bytes read.</param>
    /// <param name="bytes">The section's bytes.</param>
    /// <param name="error">Why it does not read.</param>
    /// <returns>True when the section was read.</returns>
    public bool TryRead(BosLevelSceneObjectHome home, int bound, out byte[] bytes, out string error)
    {
        ArgumentNullException.ThrowIfNull(home);
        bytes = [];
        var culture = CultureInfo.InvariantCulture;
        if (home.Section.Size > bound)
        {
            error = string.Create(culture,
                $"the {home.Section.Size}-byte section in {home.ClumpPath} is larger than the {bound}-byte bound");
            return false;
        }

        try
        {
            using var stream = _tree.OpenRead(home.ClumpPath);
            if (stream is null)
            {
                error = home.ClumpPath + " could not be opened";
                return false;
            }

            bytes = BosClumpFile.ReadSection(stream, home.Section);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException)
        {
            error = home.ClumpPath + ": " + exception.Message;
            return false;
        }

        error = string.Empty;
        return true;
    }

    /// <summary>Where a found section lies, for source locations.</summary>
    /// <param name="home">Where the section is.</param>
    /// <returns>Its clump companion's identity and reference, its element identity and its offset.</returns>
    public BosLevelSceneObjectSource Source(BosLevelSceneObjectHome home)
    {
        ArgumentNullException.ThrowIfNull(home);
        var companion = _tree.Companion(home.ClumpPath);
        return new BosLevelSceneObjectSource(companion?.Identity ?? home.ClumpPath,
            string.Create(CultureInfo.InvariantCulture, $"#{home.Section.Tag:X8}"), home.Section.Offset,
            companion?.Item.Reference);
    }
}
