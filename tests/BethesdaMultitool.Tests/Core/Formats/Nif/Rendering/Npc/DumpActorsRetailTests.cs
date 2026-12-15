using System.Buffers.Binary;
using System.Globalization;
using System.IO.MemoryMappedFiles;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;
using BethesdaMultitool.Core.Minidump;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): the people and creatures of the New Vegas memory dumps under Sample/MemoryDumps,
///     as the records of a dump are read (<c>RecordParserContext</c>; the Actors tab takes the same records), against a
///     reader outside the app (people.py and creatures.py in TestOutput/matrix-plan-20261116/DUMP-ACTORS/oracle,
///     December 15, 2026).
/// </summary>
/// <remarks>
///     That reader uses no symbol file and no offset of ours. It finds the classes TESNPC and TESCreature by the type
///     names the game keeps in memory, takes every object that carries the class's table, and places the base classes
///     where the class hierarchy in the dump says. A member's position is the one whose pointers lead to objects of the
///     member's class (TESHair, TESEyes, TESClass, BGSHeadPart) in most people, which gives two layouts: hair at 440 in
///     the Debug dumps and at 456 in the others. An editor id is the key under which the game's own map holds the
///     object. People and creatures the game made while it ran (from leveled lists) have none and are not in the app's
///     lists.
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class DumpActorsRetailTests
{
    /// <summary>
    ///     Every person the map names is read with the name, sex, race, class, hair, eyes, attributes, head parts,
    ///     inventory, three face vectors, death item, voice, template, script, combat style, factions, packages and
    ///     spells the game holds. The digest is over one line a person, by form id.
    /// </summary>
    /// <param name="dump">The dump's file name under Sample/MemoryDumps.</param>
    /// <param name="people">The people the game's editor id map names.</param>
    /// <param name="women">Those whose base data has the female flag.</param>
    /// <param name="hair">Those with a hair form.</param>
    /// <param name="items">The entries of their inventories.</param>
    /// <param name="digest">The start of the SHA-256 over the lines.</param>
    [Theory]
    [InlineData("Fallout_Debug.xex.dmp", 2752, 824, 2249, 7603, "ed0d7cc8bc2d5a2d")]
    [InlineData("Fallout_Debug.xex1.dmp", 2752, 824, 2249, 7603, "ed0d7cc8bc2d5a2d")]
    [InlineData("Fallout_Debug.xex2.dmp", 2665, 786, 2156, 7338, "4038164ffb4581fe")]
    [InlineData("Fallout_Release_Beta.xex.dmp", 2839, 814, 2173, 7475, "cc5e933c4fa865f0")]
    [InlineData("Fallout_Release_Beta.xex1.dmp", 2839, 813, 2173, 7475, "dcfa866b08a852a4")]
    [InlineData("Fallout_Release_Beta.xex18.dmp", 2995, 863, 2354, 7707, "eea6069fbb4093a1")]
    [InlineData("Fallout_Release_Beta.xex19.dmp", 3030, 874, 2370, 7760, "a25f7b15279d6b09")]
    [InlineData("Fallout_Release_Beta.xex2.dmp", 2839, 813, 2173, 7475, "47f9499575976112")]
    [InlineData("Fallout_Release_Beta.xex20.dmp", 2189, 629, 1725, 6335, "10008120ef71cdf3")]
    [InlineData("Fallout_Release_Beta.xex21.dmp", 2382, 644, 1890, 7190, "ca974ba193733010")]
    [InlineData("Fallout_Release_Beta.xex22.dmp", 2634, 674, 2006, 8031, "66d026ade1be9e41")]
    [InlineData("Fallout_Release_Beta.xex23.dmp", 2821, 711, 2127, 8673, "8c21886b4e8c4b4d")]
    [InlineData("Fallout_Release_Beta.xex24.dmp", 2830, 712, 2127, 8693, "733fbd4c55f550d5")]
    [InlineData("Fallout_Release_Beta.xex25.dmp", 2892, 715, 2136, 8893, "244a4f271a9cdcb9")]
    [InlineData("Fallout_Release_Beta.xex26.dmp", 2892, 715, 2136, 8893, "85369b2bf2214541")]
    [InlineData("Fallout_Release_Beta.xex27.dmp", 2911, 715, 2143, 8960, "45524dfb784f5c6f")]
    [InlineData("Fallout_Release_Beta.xex28.dmp", 2913, 715, 2145, 8972, "e0478b1ee1d7e9d1")]
    [InlineData("Fallout_Release_Beta.xex29.dmp", 2917, 715, 2141, 8975, "e3d05656c1516192")]
    [InlineData("Fallout_Release_Beta.xex3.dmp", 2900, 831, 2251, 7766, "0adfcf6aee88d80b")]
    [InlineData("Fallout_Release_Beta.xex30.dmp", 2917, 714, 2141, 8975, "85d96a4c91246d05")]
    [InlineData("Fallout_Release_Beta.xex31.dmp", 2917, 714, 2141, 8975, "85d96a4c91246d05")]
    [InlineData("Fallout_Release_Beta.xex32.dmp", 2940, 717, 2150, 9073, "6feca3c8dc66a3c9")]
    [InlineData("Fallout_Release_Beta.xex39.dmp", 2940, 716, 2150, 9073, "e46afe9db507788f")]
    [InlineData("Fallout_Release_Beta.xex4.dmp", 2916, 834, 2263, 7825, "4318b1b3b4149d67")]
    [InlineData("Fallout_Release_Beta.xex42.dmp", 2981, 731, 2173, 9304, "a850dd70a977833f")]
    [InlineData("Fallout_Release_Beta.xex43.dmp", 2981, 731, 2173, 9304, "a850dd70a977833f")]
    [InlineData("Fallout_Release_Beta.xex44.dmp", 2979, 731, 2171, 9296, "ff91bd1dc1870c06")]
    [InlineData("Fallout_Release_Beta.xex5.dmp", 2990, 862, 2352, 7699, "4b94b34386c07750")]
    [InlineData("Fallout_Release_Beta.xex6.dmp", 2994, 863, 2354, 7712, "f765288b6b08ce56")]
    [InlineData("Fallout_Release_Beta.xex7.dmp", 2994, 863, 2354, 7712, "1f38306b1fc9fcc6")]
    [InlineData("Fallout_Release_MemDebug.xex.dmp", 2911, 715, 2143, 8960, "966dd4e77f755a3f")]
    [InlineData("Jacobstown.dmp", 2917, 714, 2141, 8975, "ee47edea4f784e31")]
    public void EveryPersonOfADump_IsReadAsTheGameHoldsThem(string dump, int people, int women, int hair, int items,
        string digest)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.SampleFile(Path.Combine("MemoryDumps", dump));
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(dump));

        var read = Read(path!, 0x2A, static (reader, entry) => reader.ReadRuntimeNpc(entry));

        Assert.Equal((people, women, hair, items), (read.Count, read.Count(static person => IsFemale(person)),
            read.Count(static person => person.HairFormId > 0), read.Sum(static person => person.Inventory.Count)));
        Assert.Equal(digest, Digest(read.OrderBy(static person => person.FormId).Select(Line)));
    }

    /// <summary>
    ///     Every creature the map names is read with the name, model, base data, death item, voice, template, script,
    ///     combat style, body part data, impact data, factions, packages, inventory and spells the game holds.
    /// </summary>
    /// <param name="dump">The dump's file name under Sample/MemoryDumps.</param>
    /// <param name="creatures">The creatures the game's editor id map names.</param>
    /// <param name="models">Those with a model of their own.</param>
    /// <param name="digest">The start of the SHA-256 over the lines.</param>
    [Theory]
    [InlineData("Fallout_Debug.xex.dmp", 826, 600, "3389d4f27d9f0981")]
    [InlineData("Fallout_Debug.xex1.dmp", 826, 600, "3389d4f27d9f0981")]
    [InlineData("Fallout_Debug.xex2.dmp", 829, 603, "79811f9e9375587e")]
    [InlineData("Fallout_Release_Beta.xex.dmp", 791, 569, "20779ce6911812e1")]
    [InlineData("Fallout_Release_Beta.xex1.dmp", 791, 569, "20779ce6911812e1")]
    [InlineData("Fallout_Release_Beta.xex18.dmp", 811, 586, "e113770d76225f81")]
    [InlineData("Fallout_Release_Beta.xex19.dmp", 811, 586, "847c0b2ea4d92c0e")]
    [InlineData("Fallout_Release_Beta.xex2.dmp", 791, 569, "04062f1ddad54cec")]
    [InlineData("Fallout_Release_Beta.xex20.dmp", 830, 604, "300e3afd611eadca")]
    [InlineData("Fallout_Release_Beta.xex21.dmp", 928, 677, "234b7bdbe968307a")]
    [InlineData("Fallout_Release_Beta.xex22.dmp", 959, 701, "c7e5684cbb232922")]
    [InlineData("Fallout_Release_Beta.xex23.dmp", 988, 726, "a9f845b39ce2da82")]
    [InlineData("Fallout_Release_Beta.xex24.dmp", 988, 726, "6d11c9d8375566bd")]
    [InlineData("Fallout_Release_Beta.xex25.dmp", 994, 730, "91c5e32270a2181e")]
    [InlineData("Fallout_Release_Beta.xex26.dmp", 994, 730, "e7dffce49e41a601")]
    [InlineData("Fallout_Release_Beta.xex27.dmp", 1003, 736, "5795a6f4181563b4")]
    [InlineData("Fallout_Release_Beta.xex28.dmp", 1005, 738, "90a5d98219e8ceb7")]
    [InlineData("Fallout_Release_Beta.xex29.dmp", 1004, 736, "eed3005fc49a23eb")]
    [InlineData("Fallout_Release_Beta.xex3.dmp", 810, 582, "a2d0b15292f1747e")]
    [InlineData("Fallout_Release_Beta.xex30.dmp", 1004, 736, "eed3005fc49a23eb")]
    [InlineData("Fallout_Release_Beta.xex31.dmp", 1004, 736, "eed3005fc49a23eb")]
    [InlineData("Fallout_Release_Beta.xex32.dmp", 901, 686, "3d47f7c0bcc0dba6")]
    [InlineData("Fallout_Release_Beta.xex39.dmp", 901, 686, "3d47f7c0bcc0dba6")]
    [InlineData("Fallout_Release_Beta.xex4.dmp", 811, 583, "dd37c7ff27bb2e4b")]
    [InlineData("Fallout_Release_Beta.xex42.dmp", 945, 730, "4e2f230642056b59")]
    [InlineData("Fallout_Release_Beta.xex43.dmp", 945, 730, "4e2f230642056b59")]
    [InlineData("Fallout_Release_Beta.xex44.dmp", 945, 730, "79318deee59b7aa5")]
    [InlineData("Fallout_Release_Beta.xex5.dmp", 811, 586, "d82b2e7c6f973efb")]
    [InlineData("Fallout_Release_Beta.xex6.dmp", 811, 586, "215d54e6d9973a7a")]
    [InlineData("Fallout_Release_Beta.xex7.dmp", 811, 586, "09365df59f5cc0dd")]
    [InlineData("Fallout_Release_MemDebug.xex.dmp", 1003, 736, "5795a6f4181563b4")]
    [InlineData("Jacobstown.dmp", 1004, 736, "eed3005fc49a23eb")]
    public void EveryCreatureOfADump_IsReadAsTheGameHoldsIt(string dump, int creatures, int models, string digest)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.SampleFile(Path.Combine("MemoryDumps", dump));
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(dump));

        var read = Read(path!, 0x2B, static (reader, entry) => reader.ReadRuntimeCreature(entry));

        Assert.Equal((creatures, models),
            (read.Count, read.Count(static creature => !string.IsNullOrEmpty(creature.ModelPath))));
        Assert.Equal(digest, Digest(read.OrderBy(static creature => creature.FormId).Select(Line)));
    }

    private static List<T> Read<T>(string path, byte formType,
        Func<RuntimeStructReader, RuntimeEditorIdEntry, T?> readActor) where T : class
    {
        var length = new FileInfo(path).Length;
        using var mapping = MemoryMappedFile.CreateFromFile(path, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);
        using var accessor = mapping.CreateViewAccessor(0, length, MemoryMappedFileAccess.Read);
        var info = MinidumpParser.Parse(path);
        Assert.True(info.IsValid);
        var scan = EsmRecordScanner.ScanForRecordsMemoryMapped(accessor, length);
        EsmEditorIdExtractor.ExtractRuntimeEditorIds(accessor, length, info, scan);
        RuntimeBuildOffsets.ApplyDriftCorrection(scan);
        var people = scan.RuntimeEditorIds.Where(static entry => entry.FormType == 0x2A).ToList();
        var reader = RuntimeStructReader.CreateWithAutoDetect(accessor, length, info, scan.RuntimeRefrFormEntries,
            people, allEntries: scan.RuntimeEditorIds);
        return
        [
            .. scan.RuntimeEditorIds.Where(entry => entry.FormType == formType)
                .Select(entry => Assert.IsType<T>(readActor(reader, entry)))
        ];
    }

    private static bool IsFemale(NpcRecord person)
    {
        return ((person.Stats?.Flags ?? 0) & 1) != 0;
    }

    /// <summary>One person, as the outside reader writes the line; an unset form is 0.</summary>
    private static string Line(NpcRecord person)
    {
        return string.Join('|', person.FormId.ToString("X8", CultureInfo.InvariantCulture), person.EditorId,
            person.FullName, IsFemale(person) ? 1 : 0, person.Race ?? 0, person.Class ?? 0,
            person.HairFormId ?? 0, person.EyesFormId ?? 0, string.Join(',', person.SpecialStats ?? []),
            string.Join(',', person.HeadPartFormIds ?? []),
            Items(person.Inventory), Vector(person.FaceGenGeometrySymmetric), Vector(person.FaceGenGeometryAsymmetric),
            Vector(person.FaceGenTextureSymmetric), person.DeathItem ?? 0, person.VoiceType ?? 0, person.Template ?? 0,
            person.Script ?? 0, person.CombatStyleFormId ?? 0, Factions(person.Factions),
            string.Join(',', person.Packages), string.Join(',', person.Spells));
    }

    /// <summary>One creature, as the outside reader writes the line; its karma is cut to a whole number.</summary>
    private static string Line(CreatureRecord creature)
    {
        var stats = Assert.IsType<ActorBaseSubrecord>(creature.Stats);
        return string.Join('|', creature.FormId.ToString("X8", CultureInfo.InvariantCulture), creature.EditorId,
            creature.FullName, creature.ModelPath,
            string.Join(',', stats.Flags, stats.FatigueBase, stats.BarterGold, stats.Level, stats.CalcMin,
                stats.CalcMax, stats.SpeedMultiplier, (int)stats.KarmaAlignment, stats.DispositionBase,
                stats.TemplateFlags),
            creature.DeathItem ?? 0, creature.VoiceType ?? 0, creature.Template ?? 0, creature.Script ?? 0,
            creature.CombatStyleFormId ?? 0, creature.BodyData ?? 0, creature.ImpactDataSet ?? 0,
            Factions(creature.Factions), string.Join(',', creature.Packages), Items(creature.Inventory),
            string.Join(',', creature.Spells));
    }

    private static string Items(IEnumerable<InventoryItem> items)
    {
        return string.Join(',', items.Select(static item => item.ItemFormId + "*" + item.Count));
    }

    private static string Factions(IEnumerable<FactionMembership> factions)
    {
        return string.Join(',', factions.Select(static faction => faction.FactionFormId + "*" + faction.Rank));
    }

    private static string Vector(float[]? values)
    {
        if (values is null)
        {
            return "";
        }

        var bytes = new byte[values.Length * sizeof(float)];
        for (var i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteSingleBigEndian(bytes.AsSpan(i * sizeof(float)), values[i]);
        }

        return Convert.ToHexStringLower(SHA256.HashData(bytes))[..16];
    }

    private static string Digest(IEnumerable<string> lines)
    {
        var text = string.Concat(lines.Select(static line => line + "\n"));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
    }
}
