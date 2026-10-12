using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     Loads one level for the scene reader (BoS level plan, slice S4): refuses a <c>.DDF</c> that is not one level's,
///     resolves the companion clumps through the read context (<see cref="BosLevelSceneCompanions" />), runs the S1 loader
///     (<see cref="BosLevelLocator.TryLoad" />) over them (<see cref="BosLevelSceneFileTree" />), refuses an Xbox world, and
///     reads the placement list (slot 1), the slot-7 water texture and the texture pack.
/// </summary>
/// <remarks>
///     <para>
///         Companions asked for, by name: <c>&lt;stem&gt;.CLP</c>, <c>&lt;stem&gt;_T.CLP</c> and <c>&lt;stem&gt;_S.CLP</c>
///         beside the level file (the stem as the file spells it), and the PS2 global clumps <c>GLOBAL.CLP</c>,
///         <c>INVENTRY.CLP</c> and <c>GLOBAL_S.CLP</c>, which join the slot search in the PS2 load order (spec 1.4). Only
///         the level clump is required: on every retail PS2 level the world, the placement list, the script, the voice
///         directory and the water texture are its sections (S1 census), so a missing global clump is noted, not refused.
///         The Xbox's <c>global_x</c> and <c>inv_swap</c> are slice S5's.
///     </para>
///     <para>
///         Refusals (<see cref="NotSupportedException" />, which the Shared operations report as Unsupported): a master
///         table (<c>ALL.DDF</c>: "master table, not a level (85 level records: open a level's own .DDF)"), a file with no
///         level record, any reason the S1 loader gives (no readable level clump; the Xbox disc's LAB_2b, "the Xbox disc
///         ships no world for LAB_2b"), and an Xbox world (the Xbox branch is slice S5). A placement list, water texture or
///         pack that does not read is noted and left out; the level still loads.
///     </para>
/// </remarks>
internal static class BosLevelSceneLoad
{
    /// <summary>The sibling clumps asked for, as suffixes of the level file's stem.</summary>
    private static readonly string[] SiblingSuffixes = [".CLP", "_T.CLP", "_S.CLP"];

    /// <summary>The PS2 global clumps asked for (spec 1.4), in no particular order: the locator orders the search.</summary>
    private static readonly string[] GlobalClumps = ["GLOBAL.CLP", "INVENTRY.CLP", "GLOBAL_S.CLP"];

    /// <summary>Loads the level (see the type remarks).</summary>
    /// <param name="item">The level <c>.DDF</c> occurrence.</param>
    /// <param name="context">The read context (its resolver).</param>
    /// <param name="dataFileBytes">The <c>.DDF</c>'s bytes, already read within the source bound.</param>
    /// <param name="cancellationToken">Cancels resolution and reads.</param>
    /// <returns>The loaded inputs.</returns>
    /// <exception cref="NotSupportedException">The file is not a PS2 level this reader reads (see the type remarks).</exception>
    public static BosLevelSceneInputs Load(ModelSourceItem item, ModelReadContext context, byte[] dataFileBytes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(dataFileBytes);
        var culture = CultureInfo.InvariantCulture;
        var fileName = Path.GetFileName(item.Reference.Path);
        if (!BosLevelLocator.TryReadLevelRecord(dataFileBytes, fileName, out _, out var refusal))
        {
            throw new NotSupportedException(refusal);
        }

        var dataFile = BosDataFile.Parse(dataFileBytes, fileName);
        var stem = BosLevelLongName.Stem(fileName);
        var chapter = Chapter(item.Reference.Path);
        var directory = string.Join('/', chapter, stem);
        var dataPath = string.Join('/', directory, fileName);
        var tree = new BosLevelSceneFileTree(item.Reference.ToString());
        tree.AddBytes(dataPath, dataFileBytes);
        var companions = new BosLevelSceneCompanions(item, context, cancellationToken);
        foreach (var suffix in SiblingSuffixes)
        {
            if (companions.TryOpen(stem + suffix) is { } sibling)
            {
                tree.AddCompanion(string.Join('/', directory, stem + suffix), sibling);
            }
        }

        foreach (var name in GlobalClumps)
        {
            if (companions.TryOpen(name) is { } global)
            {
                tree.AddCompanion(name, global);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var locator = new BosLevelLocator(tree);
        if (!locator.TryLoad(new BosLevelDirectory(string.Empty, chapter, stem, directory, dataPath), out var level,
                out var reason))
        {
            throw new NotSupportedException(reason);
        }

        if (level.Platform != BosPlatform.Ps2)
        {
            throw new NotSupportedException(string.Create(culture,
                $"{fileName}: an Xbox world (its drawable elements' +0x08 words are 1); the Xbox branch of this reader " +
                $"is slice S5 of the BoS level plan, so only PS2 worlds are read."));
        }

        var notes = new List<string>(level.Diagnostics);
        notes.AddRange(companions.Notes);
        var placements = ReadPlacements(tree, level, dataFile, fileName);
        var water = ReadSlot(tree, level.Slots[BosLevelRecord.WaterTextureSlot],
            BosLevelSceneFormat.MaximumWaterTextureBytes);
        var pack = ReadPack(tree, level, fileName);
        return new BosLevelSceneInputs
        {
            FileName = fileName,
            Name = level.LongName ?? stem,
            DataFileBytes = dataFileBytes,
            Sha256 = Convert.ToHexStringLower(SHA256.HashData(dataFileBytes)),
            DataFile = dataFile,
            Level = level,
            Tree = tree,
            Placements = placements.List,
            PlacementProblem = placements.Problem,
            Pack = pack.Pack,
            PackProblem = pack.Problem,
            PackCompanion = pack.Companion,
            WaterTexture = water.Bytes,
            WaterTextureProblem = water.Problem,
            WaterCompanion = water.Companion,
            Reference = item.Reference,
            Notes = notes,
            Companions = companions.Opened
        };
    }

    /// <summary>
    ///     The chapter directory of a level file's path: the segment above the level directory
    ///     (<c>DATA/C1/BAR/BAR.DDF</c> gives <c>C1</c>), or <see cref="BosLevelSceneFileTree.FallbackChapter" /> for a path
    ///     too short to name one.
    /// </summary>
    /// <param name="path">The occurrence's source-relative path.</param>
    /// <returns>The chapter.</returns>
    internal static string Chapter(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var segments = path.Split('/');
        return segments.Length >= 3 ? segments[^3] : BosLevelSceneFileTree.FallbackChapter;
    }

    /// <summary>Reads and resolves the placement list (slot 1), or says why not.</summary>
    private static (BosPlacementList? List, string? Problem) ReadPlacements(BosLevelSceneFileTree tree, BosLevel level,
        BosDataFile dataFile, string fileName)
    {
        var section = ReadSlot(tree, level.Slots[BosLevelRecord.PlacementSlot], BosLevelSceneFormat.MaximumPlacementBytes);
        if (section.Bytes is not { } bytes)
        {
            return (null, section.Problem);
        }

        return BosPlacementList.TryParse(bytes, dataFile, fileName + " placement list", out var list, out var error)
            ? (list, null)
            : (null, error);
    }

    /// <summary>Reads the texture pack the S1 loader located, or says why not.</summary>
    private static (BosWorldTexturePack? Pack, string? Problem, BosLevelSceneCompanionFile? Companion) ReadPack(
        BosLevelSceneFileTree tree, BosLevel level, string fileName)
    {
        var culture = CultureInfo.InvariantCulture;
        if (level.TexturePack is not { } section || level.TextureClumpPath is not { } path)
        {
            return (null, "the level's texture pack is not located (see the load notes)", null);
        }

        if (section.Size > BosLevelSceneFormat.MaximumPackBytes)
        {
            return (null, string.Create(culture,
                $"the {section.Size}-byte texture pack is larger than the {BosLevelSceneFormat.MaximumPackBytes}-byte bound"),
                null);
        }

        byte[] bytes;
        try
        {
            using var stream = tree.OpenRead(path);
            if (stream is null)
            {
                return (null, path + " could not be opened", null);
            }

            bytes = BosClumpFile.ReadSection(stream, section);
        }
        catch (Exception error) when (error is IOException or InvalidDataException)
        {
            return (null, path + ": " + error.Message, null);
        }

        return BosWorldTexturePack.TryRead(bytes, level.World, fileName + " texture pack", out var pack, out var problem)
            ? (pack, null, tree.Companion(path))
            : (null, problem, null);
    }

    /// <summary>Reads one resolved slot's section within a bound, or says why not.</summary>
    private static (byte[]? Bytes, string? Problem, BosLevelSceneCompanionFile? Companion) ReadSlot(
        BosLevelSceneFileTree tree, BosLevelSlotResolution slot, int bound)
    {
        var culture = CultureInfo.InvariantCulture;
        if (slot.Slot.IsEmpty)
        {
            return (null, string.Create(culture, $"slot {slot.Slot.Index} is empty"), null);
        }

        if (!slot.IsResolved || slot.ClumpPath is not { } path)
        {
            return (null, string.Create(culture,
                $"slot {slot.Slot.Index} tag 0x{slot.Slot.Tag:X8} is in no resident clump"), null);
        }

        if (slot.Section.Size > bound)
        {
            return (null, string.Create(culture,
                $"slot {slot.Slot.Index}'s {slot.Section.Size}-byte section is larger than the {bound}-byte bound"), null);
        }

        try
        {
            using var stream = tree.OpenRead(path);
            if (stream is null)
            {
                return (null, path + " could not be opened", null);
            }

            return (BosClumpFile.ReadSection(stream, slot.Section), null, tree.Companion(path));
        }
        catch (Exception error) when (error is IOException or InvalidDataException)
        {
            return (null, path + ": " + error.Message, null);
        }
    }
}
