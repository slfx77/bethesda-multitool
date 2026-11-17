using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     Bucket-B pins for the Oblivion branch of the WEAP and ARMO profiles (OB-WEAP-SHOW, 2026-11-17). Every expected
///     value was read from the masters outside BMT, by the lane's bounded reader
///     (TestOutput/matrix-plan-20261116/OB-WEAP-SHOW/measure/tools/read_records.py) and its digest helper
///     (item_digest.py, which predicts the integer rows from the bytes): the profile has to reproduce them through
///     the real loader, decoder and resolver. A digest is SHA-256 over one line per record, FormID ascending, joined
///     by "\n": WEAP "{FormID:X8}|{Type}|{Damage}|{Value}|{Health}|{Enchantment:X8 or empty}|{Points or empty}",
///     ARMO "{FormID:X8}|{Armor Rating}|{Value}|{Health}|{General Flags}|{Enchantment:X8 or empty}".
///     <para>
///         The Steam master (SHA-256 a26e21ea...) holds 1,319 WEAP and 996 ARMO; the Xbox 360 master of the
///         2006-2-13 build (SHA-256 ecaa3ad3...) holds 917 and 681. The Xbox 360 file is little-endian (it starts
///         "TES4") and stores both weapons with the same DATA bytes as the Steam file. Each fact runs only on the file
///         whose SHA-256 the lane measured: another file (a patched or modded master) is skipped, not failed.
///     </para>
///     <para>
///         The digests are not an independent reading of the engine: item_digest.py writes each line with the
///         package's own formatting rules (the type names of OblivionItemProfileFields, the armor rating as the stored
///         number divided by 100 with two decimals, the general flags as "0x{hex} ({names})"). What they pin
///         independently is the bytes: every type, damage, value, health, rating, flag and enchantment read at its
///         offset in every record.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionItemProfileRetailTests
{
    private const uint Katana = 0x0006B843;
    private const uint ElvenLongSword = 0x000229B3;
    private const uint LesserMadnessBow = 0x00092763;
    private const uint CirionsHelmet = 0x000972BB;
    private const uint DarkSeducerArmor = 0x0007EB0A;

    private const string SteamMasterSha256 = "a26e21ea8c3041f8737ffb3a266129dedb7f8a88590625ecfecd5eb7f66b4a70";
    private const string Xbox360MasterSha256 = "ecaa3ad3dce778936a4d1ecfd21c5707c9ad189d1dce4e5eca6ab65ff8d46221";

    [Fact]
    public async Task OblivionEsm_WeaponsAndArmorReadOblivionsFields()
    {
        var esm = RealAssetPaths.Masters.Oblivion();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("Oblivion.esm"));
        Assert.SkipUnless(Sha256Of(esm) == SteamMasterSha256,
            $"{esm} is not the measured Steam master (SHA-256 {SteamMasterSha256}).");

        // Never disposed: RealAssetEsmCache owns the result.
        var result = await RealAssetEsmCache.LoadAsync(esm, TestContext.Current.CancellationToken);
        var records = result.Records;
        Assert.Equal(BethesdaGame.Oblivion, records.Game);
        var resolver = new FormIdResolver(records.FormIdToEditorId, records.FormIdToDisplayName);

        var weapons = Build(records, resolver, new WeaponProfile());
        Assert.Equal(1319, weapons.Count);
        AssertDigest("a8b439ff281b69a92ee7d20623f3ceae89cf4223a01fee83b7033be11a8696fb",
            weapons.Select(WeaponLine).ToList(), "WEAP");
        // 1,156 weapons store a nonzero damage, 942 an enchantment, 948 its points, 130 a script; none is
        // hand-to-hand and none has a clip (HEAD printed "Hand-to-Hand", damage 0 and a clip size for all 1,319).
        Assert.Equal(1156, weapons.Count(w => Row(w.Model, "Damage") is { } damage && damage != "0"));
        Assert.Equal(942, weapons.Count(w => Entry(w.Model, "Enchantment") is not null));
        Assert.Equal(948, weapons.Count(w => Entry(w.Model, "Enchantment Points") is not null));
        Assert.Equal(130, weapons.Count(w => Entry(w.Model, "Script") is not null));
        Assert.DoesNotContain(weapons, w => Entry(w.Model, "Clip Size") is not null);
        Assert.DoesNotContain(weapons, w => Row(w.Model, "Type") == "Hand-to-Hand");

        AssertKatanaAndElvenLongSword(weapons);
        AssertModel(weapons, LesserMadnessBow, model =>
        {
            Assert.Equal("Bow", Row(model, "Type"));
            Assert.Equal("11", Row(model, "Damage"));
            Assert.Equal("0.00", Row(model, "Reach"));
            Assert.Equal("13.0", Row(model, "Weight"));
            Assert.Equal("105", Row(model, "Value"));
            Assert.Equal("200", Row(model, "Health"));
            Assert.Equal(0x00092768u, Entry(model, "Enchantment")?.LinkedFormId);
            Assert.Equal("1050", Row(model, "Enchantment Points"));
        });

        var armor = Build(records, resolver, new ArmorProfile());
        Assert.Equal(996, armor.Count);
        AssertDigest("c36eba63e74675367bd1748be7fe82284eb61b0e129ce23698affacd772c0105",
            armor.Select(ArmorLine).ToList(), "ARMO");
        Assert.DoesNotContain(armor, a => Entry(a.Model, "Damage Threshold") is not null);
        AssertModel(armor, CirionsHelmet, model =>
        {
            Assert.Equal("5.75", Row(model, "Armor Rating"));
            Assert.Equal("9.8", Row(model, "Weight"));
            Assert.Equal("400", Row(model, "Value"));
            Assert.Equal("775", Row(model, "Health"));
            Assert.Equal("0x0003 (Head, Hair)", Row(model, "Biped Flags"));
            Assert.Equal("0x80 (Heavy armor)", Row(model, "General Flags"));
            Assert.Equal(0x00097258u, Entry(model, "Enchantment")?.LinkedFormId);
            Assert.Equal(@"Armor\Madness\HelmetCirion.NIF", Row(model, "Male Biped Model"));
            Assert.Equal(@"Armor\Madness\HelmetCirion_gnd.NIF", Row(model, "Male World Model"));
        });
        // One of the 19 armors that store a weight with two decimals (DATA 1500, 0, 340, 15.75; BMDT 3C 00 01).
        AssertModel(armor, DarkSeducerArmor, model =>
        {
            Assert.Equal("15.75", Row(model, "Weight"));
            Assert.Equal("15.00", Row(model, "Armor Rating"));
            Assert.Equal("0x003C (Upper Body, Lower Body, Hand, Foot)", Row(model, "Biped Flags"));
            Assert.Equal("0x01 (Hide Rings)", Row(model, "General Flags"));
        });
    }

    [Fact]
    public async Task OblivionXbox360Esm_TheSameWeaponsReadTheSameFields()
    {
        var esm = RealAssetPaths.Consoles.OblivionX360Master();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("Oblivion.esm (Xbox 360)"));
        Assert.SkipUnless(Sha256Of(esm) == Xbox360MasterSha256,
            $"{esm} is not the measured Xbox 360 master (SHA-256 {Xbox360MasterSha256}).");

        // Never disposed: RealAssetEsmCache owns the result. Loaded alone: the Steam master may be resident.
        var result = await RealAssetEsmCache.LoadAloneAsync(esm, TestContext.Current.CancellationToken);
        var records = result.Records;
        Assert.Equal(BethesdaGame.Oblivion, records.Game);
        var resolver = new FormIdResolver(records.FormIdToEditorId, records.FormIdToDisplayName);

        var weapons = Build(records, resolver, new WeaponProfile());
        Assert.Equal(917, weapons.Count);
        AssertDigest("b63786f1a3a2776dbf9f29b503fd6dd26c60bd81aa023bed364cf2effd57446e",
            weapons.Select(WeaponLine).ToList(), "Xbox 360 WEAP");
        AssertKatanaAndElvenLongSword(weapons);

        var armor = Build(records, resolver, new ArmorProfile());
        Assert.Equal(681, armor.Count);
        AssertDigest("f1f45dbfbdc986a2ae9b09378cc97182314eb1d608bf30b86766f5e784f6233b",
            armor.Select(ArmorLine).ToList(), "Xbox 360 ARMO");
    }

    // The two weapons of the finding, as their DATA stores them (identical bytes in both masters).
    private static void AssertKatanaAndElvenLongSword(List<(uint FormId, RecordDetailModel Model)> weapons)
    {
        AssertModel(weapons, Katana, model =>
        {
            Assert.Equal("Baurus's Akaviri Katana", Row(model, "Name"));
            Assert.Equal("Blade One Hand", Row(model, "Type"));
            Assert.Equal("15", Row(model, "Damage"));
            Assert.Equal("1.00", Row(model, "Speed"));
            Assert.Equal("1.00", Row(model, "Reach"));
            Assert.Equal("No", Row(model, "Ignores Normal Weapon Resistance"));
            Assert.Equal("18.0", Row(model, "Weight"));
            Assert.Equal("0", Row(model, "Value"));
            Assert.Equal("240", Row(model, "Health"));
            Assert.Null(Entry(model, "Enchantment"));
            Assert.Equal(@"Weapons\Akaviri weapon\LongSword.NIF", Row(model, "Model"));
            Assert.Equal(@"Weapons\AkaviriLongsword.dds", Row(model, "Inventory Icon"));
        });
        AssertModel(weapons, ElvenLongSword, model =>
        {
            Assert.Equal("Elven Long Sword", Row(model, "Name"));
            Assert.Equal("Blade One Hand", Row(model, "Type"));
            Assert.Equal("18", Row(model, "Damage"));
            Assert.Equal("1.00", Row(model, "Speed"));
            Assert.Equal("1.00", Row(model, "Reach"));
            Assert.Equal("36.0", Row(model, "Weight"));
            Assert.Equal("420", Row(model, "Value"));
            Assert.Equal("396", Row(model, "Health"));
            Assert.Equal(@"Weapons\Elven\LongSword.NIF", Row(model, "Model"));
            Assert.Equal(@"Weapons\ElvenLongsword.dds", Row(model, "Inventory Icon"));
        });
    }

    private static string WeaponLine((uint FormId, RecordDetailModel Model) weapon)
    {
        var model = weapon.Model;
        return $"{weapon.FormId:X8}|{Row(model, "Type")}|{Row(model, "Damage")}|{Row(model, "Value")}|"
               + $"{Row(model, "Health")}|{LinkHex(model, "Enchantment")}|{Row(model, "Enchantment Points")}";
    }

    private static string ArmorLine((uint FormId, RecordDetailModel Model) armor)
    {
        var model = armor.Model;
        return $"{armor.FormId:X8}|{Row(model, "Armor Rating")}|{Row(model, "Value")}|{Row(model, "Health")}|"
               + $"{Row(model, "General Flags")}|{LinkHex(model, "Enchantment")}";
    }

    private static string LinkHex(RecordDetailModel model, string label)
    {
        return Entry(model, label)?.LinkedFormId is { } formId ? $"{formId:X8}" : string.Empty;
    }

    private static List<(uint FormId, RecordDetailModel Model)> Build(
        RecordCollection records, FormIdResolver resolver, IRecordProfile profile)
    {
        var built = new List<(uint, RecordDetailModel)>();
        foreach (var record in records.GenericRecords.Where(r => r.RecordType == profile.RecordType)
                     .OrderBy(r => r.FormId))
        {
            // DecodedTree decodes on each read when a tree source is attached: read it once.
            if (record.DecodedTree is not { Count: > 0 } tree)
            {
                continue;
            }

            built.Add((record.FormId, profile.Build(record.FormId, record.EditorId, record.FullName, tree,
                records.Game, resolver, records)));
        }

        return built;
    }

    private static void AssertModel(
        List<(uint FormId, RecordDetailModel Model)> built, uint formId, Action<RecordDetailModel> check)
    {
        var match = built.Where(b => b.FormId == formId).ToList();
        Assert.True(match.Count == 1, $"Expected one record 0x{formId:X8}; found {match.Count}.");
        check(match[0].Model);
    }

    private static string Sha256Of(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    private static void AssertDigest(string expected, List<string> lines, string what)
    {
        var actual = Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(string.Join("\n", lines))));
        Assert.True(expected == actual,
            $"{what} digest {actual} is not {expected}; first lines:\n{string.Join("\n", lines.Take(5))}");
    }

    private static RecordDetailEntry? Entry(RecordDetailModel model, string label)
    {
        return model.Sections.SelectMany(section => section.Entries).SingleOrDefault(entry => entry.Label == label);
    }

    private static string? Row(RecordDetailModel model, string label)
    {
        return Entry(model, label)?.Value;
    }
}
