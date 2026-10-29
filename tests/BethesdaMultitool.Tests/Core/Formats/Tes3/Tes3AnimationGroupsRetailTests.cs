using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     MW-K8 rule R6 over retail data: every NiTextKeyExtraData in the .nif entries of the three Morrowind archives (the
///     staged Steam 2026-6-15 build, else the Steam install) parses through <see cref="Tes3AnimationGroups" />. The pins
///     are the stager's Python mirror of the staged C# rule over the same archives
///     (TestOutput/re-wave-20261028/MW-K8/stage/s_textkeys.py and .out): a check that the C# and the mirror agree, not
///     an independent count. The .kf streams are left out: the model reader declines them at this key, so the actors'
///     animation keys are not read here.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Tes3AnimationGroupsRetailTests
{
    private const string GameFolder = "Morrowind";

    private const string StagedDataFiles =
        @"Sample\Builds\The Elder Scrolls III - Morrowind (2026-6-15, Steam - Final)\Data Files\";

    private static readonly string[] Archives = ["Morrowind.bsa", "Tribunal.bsa", "Bloodmoon.bsa"];

    /// <summary>
    ///     343 files hold 351 text-key blocks (Morrowind 271, Tribunal 35, Bloodmoon 45) with 10,667 keys and 12,807
    ///     notes: 8,246 group keys, 3,645 SoundGen and 246 Sound notes, 2 sound notes before any group key, and 668 bad
    ///     notes, every one a head model's Talk or Blink note (no group of the 150); 2,413 groups touched, no order
    ///     warning. Control: every bad note's text starts with "Talk: " or "Blink: ", so a parser that lost the group
    ///     prefixes would fail here.
    /// </summary>
    [Fact]
    public void EveryRetailTextKeyBlockParses()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var files = 0;
        var keys = 0;
        var groups = 0;
        var warnings = 0;
        var blocksByArchive = new Dictionary<string, int>(StringComparer.Ordinal);
        var notes = new Dictionary<Tes3TextNoteKind, int>();
        var badTexts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var archive in Archives)
        {
            var path = RealAssetPaths.SteamGameFile(GameFolder, @"Data Files\" + archive, StagedDataFiles + archive);
            Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(archive));
            using var reader = ArchiveReader.Open(path);
            blocksByArchive[archive] = 0;
            foreach (var entry in reader.EnumerateFilePaths().ToList())
            {
                TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
                if (!entry.EndsWith(".nif", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var bytes = Assert.IsType<byte[]>(reader.ReadFile(entry));
                if (NifParser.Parse(bytes) is not { } nif)
                {
                    continue;
                }

                var found = false;
                foreach (var block in nif.Blocks.Where(static block => block.TypeName == "NiTextKeyExtraData"))
                {
                    Assert.True(NifTextKeyReader.TryReadView(bytes, nif, block, out var view), entry);
                    var parse = Tes3AnimationGroups.Parse(view.Keys
                        .Select(key => new Tes3TextKeyInput(BitConverter.UInt32BitsToSingle(key.TimeBits),
                            key.InlineLabel))
                        .ToArray());
                    found = true;
                    blocksByArchive[archive]++;
                    keys += view.Keys.Length;
                    groups += parse.Groups.Count;
                    warnings += parse.Warnings.Count;
                    foreach (var note in parse.Notes)
                    {
                        notes[note.Kind] = notes.GetValueOrDefault(note.Kind) + 1;
                        if (note.Kind == Tes3TextNoteKind.BadNote)
                        {
                            badTexts.Add(note.Text);
                        }
                    }
                }

                files += found ? 1 : 0;
            }
        }

        Assert.Equal(343, files);
        Assert.Equal(271, blocksByArchive["Morrowind.bsa"]);
        Assert.Equal(35, blocksByArchive["Tribunal.bsa"]);
        Assert.Equal(45, blocksByArchive["Bloodmoon.bsa"]);
        Assert.Equal(10_667, keys);
        Assert.Equal(8_246, notes.GetValueOrDefault(Tes3TextNoteKind.GroupKey));
        Assert.Equal(3_645, notes.GetValueOrDefault(Tes3TextNoteKind.SoundGen));
        Assert.Equal(246, notes.GetValueOrDefault(Tes3TextNoteKind.Sound));
        Assert.Equal(2, notes.GetValueOrDefault(Tes3TextNoteKind.IgnoredSound));
        Assert.Equal(668, notes.GetValueOrDefault(Tes3TextNoteKind.BadNote));
        Assert.Equal(12_807, notes.Values.Sum());
        Assert.Equal(2_413, groups);
        Assert.Equal(0, warnings);
        Assert.Equal(["Blink: Start", "Blink: Stop", "Talk: Start", "Talk: Stop"],
            badTexts.Order(StringComparer.Ordinal).ToArray());
    }
}
