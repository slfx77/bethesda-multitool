using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     Fallout 76's master as the app reads it, against a reader of its own (Python over SeventySix.esm and the English
///     tables of SeventySix - Localization.ba2, 2026-12-15): every record but the placed ones with its type, EditorID
///     and name, every topic, and every INFO with its topic, speaker, shared INFO, prompt and lines. The numbers are
///     those of one version of the master, so another version skips the test.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Fallout76MasterRetailTests
{
    private const long MeasuredLength = 944_844_151;

    /// <summary>
    ///     The records: 500,132 of 172 types, 92,753 with a name. The object templates of actors, weapons and armor
    ///     have names of their own (3,709, 3,742 and 2,004), which are not the record's. One more record, the image
    ///     space modifier 003B73F2, stores its name as text ("Sepia") and not as a string id; it reads as unnamed.
    /// </summary>
    [Fact]
    public async Task Records_AreTheMasters()
    {
        var records = (await LoadAsync()).GenericRecords;

        Assert.Equal(500_132, records.Count);
        Assert.Equal(92_753, records.Count(record => !string.IsNullOrEmpty(record.FullName)));
        Assert.Equal("81af58acebeca663", Digest(records.GroupBy(record => record.RecordType)
            .OrderBy(type => type.Key, StringComparer.Ordinal).Select(type => $"{type.Key} {type.Count()}")));
        Assert.Equal("4c8943c30ad65d97", Digest(records.OrderBy(record => record.FormId).Select(record =>
            $"{record.FormId:X8} {record.RecordType} {record.EditorId} {record.FullName}")));
    }

    /// <summary>
    ///     The topics with their flags, category, subtype and quest. 36,895 of the 40,860 are a scene's.
    /// </summary>
    [Fact]
    public async Task Topics_AreTheMasters()
    {
        var topics = (await LoadAsync()).DialogTopics;

        Assert.Equal(40_860, topics.Count);
        Assert.Equal(
            [
                ("Player", 819), ("Command", 11), ("Scene", 36_895), ("Combat", 878), ("Detection", 439),
                ("Miscellaneous", 1_737), ("Unknown 7", 81)
            ],
            topics.GroupBy(topic => topic.TopicType).OrderBy(type => type.Key)
                .Select(type => (type.First().TopicTypeName, type.Count())));
        Assert.Equal("01dd39d042ac29aa", Digest(topics.OrderBy(topic => topic.FormId).Select(topic =>
            $"{topic.FormId:X8} {topic.TopicFlags} {topic.TopicType} {topic.Subtype4CC} {topic.QuestFormId ?? 0:X8}")));
    }

    /// <summary>
    ///     The INFOs and their lines: 11,226 prompts of the player, 5,335 that store a shared INFO, and 20,409 that
    ///     name a speaker, in a condition on the subject or in ANAM, 11,275 of them by voice type alone.
    /// </summary>
    [Fact]
    public async Task Infos_AreTheMasters()
    {
        var infos = (await LoadAsync()).Dialogues;

        Assert.Equal(66_386, infos.Count);
        Assert.Equal(11_226, infos.Count(info => !string.IsNullOrEmpty(info.PromptText)));
        Assert.Equal(5_335, infos.Count(info => info.SharedInfoFormId is > 0));
        Assert.Equal(20_409, infos.Count(info => info.SpeakerFormId is > 0));
        Assert.Equal(11_275, infos.Count(info => info.SpeakerIsVoiceType));
        Assert.Equal("211789522291d7ed", Digest(infos.OrderBy(info => info.FormId).Select(info =>
            $"{info.FormId:X8} {info.TopicFormId ?? 0:X8} {info.SpeakerFormId ?? 0:X8} " +
            $"{info.SpeakerFactionFormId ?? 0:X8} {info.SpeakerRaceFormId ?? 0:X8} " +
            $"{info.SpeakerVoiceTypeFormId ?? 0:X8} {info.SharedInfoFormId ?? 0:X8} {info.PromptText}")));
        Assert.Equal("2cfe0386c2e5b6c3", Digest(infos.OrderBy(info => info.FormId).SelectMany(info =>
            info.Responses.Select(line => $"{info.FormId:X8} {line.ResponseNumber} {line.Text}"))));
    }

    private static async Task<RecordCollection> LoadAsync()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.SeventySix();
        Assert.SkipWhen(master is null, "SeventySix.esm not found (set BETHESDA_TEST_DATA_ROOT or install the game).");
        Assert.SkipUnless(new FileInfo(master).Length == MeasuredLength,
            "SeventySix.esm is another version than the one measured.");
        return (await RealAssetEsmCache.LoadAsync(master, TestContext.Current.CancellationToken)).Records;
    }

    private static string Digest(IEnumerable<string> lines)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var line in lines)
        {
            hash.AppendData(Encoding.UTF8.GetBytes(line + "\n"));
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset())[..16];
    }
}
