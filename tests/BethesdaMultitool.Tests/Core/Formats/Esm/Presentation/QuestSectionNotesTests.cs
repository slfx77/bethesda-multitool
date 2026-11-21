using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Presentation;

/// <summary>
///     The Quest view's one Info button per section (QuestSectionNotes, R2-4): the notes of our sentences said once on
///     the section's header, where an Info icon followed every "What it does" (nine on one stage list of the owner's
///     pictures). Strings are the embedded English catalog.
/// </summary>
public sealed class QuestSectionNotesTests
{
    private static readonly IStringCatalog English = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    /// <summary>
    ///     Hard Luck Blues-shaped rows: the Stages header carries the script note once (three stages say what they do,
    ///     one stage a flag in xEdit's words, so its note follows); the Objectives header carries none; no other row
    ///     carries one. Near misses: a note on each stage row (the old icon per row), the Objectives header given the
    ///     Stages note, the xEdit note dropped with its icon.
    /// </summary>
    [Fact]
    public void The_stages_header_says_the_notes_once()
    {
        QuestViewRow[] rows =
        [
            new(QuestViewRowKind.SectionHeader, "Stages"),
            Stage("Stage 10", "What it does: shows objective 10"),
            Stage("Stage 20", "What it does: shows objective 20"),
            Stage("Stage 25", null) with { Flags = [new QuestFlagWord("Fail stage", true)] },
            Stage("Stage 30", "What it does: completes the quest"),
            new(QuestViewRowKind.SectionHeader, "Objectives"),
            new(QuestViewRowKind.Objective, "Objective 10"),
            new(QuestViewRowKind.Speakers, "Speakers")
        ];

        var notes = QuestSectionNotes.For(rows, English);

        Assert.Equal(rows.Length, notes.Length);
        var stages = Assert.IsType<string>(notes[0]);
        Assert.StartsWith("Read from the stage's script source text", stages, StringComparison.Ordinal);
        Assert.EndsWith("xEdit's label for the stored flag; the game's program was not read for it.", stages,
            StringComparison.Ordinal);
        Assert.Equal(English.GetString("Quest_ScriptNote") + " " + English.GetString("Quest_XEditLabelNote"),
            stages);
        Assert.All(notes.Skip(1), note => Assert.Null(note));
    }

    /// <summary>
    ///     A section whose rows hold no sentence of ours has no Info button: plain stages (log entries only), and a
    ///     list without a header. Near miss: an Info button on every header whatever its rows hold.
    /// </summary>
    [Fact]
    public void A_section_without_our_sentences_has_no_info()
    {
        QuestViewRow[] plain =
        [
            new(QuestViewRowKind.SectionHeader, "Stages"),
            Stage("Stage 10", null),
            Stage("Stage 20", null)
        ];

        Assert.All(QuestSectionNotes.For(plain, English), note => Assert.Null(note));
        Assert.Empty(QuestSectionNotes.For([], English));
    }

    private static QuestViewRow Stage(string name, string? whatItDoes) =>
        new(QuestViewRowKind.StageEntry, name) { WhatItDoesText = whatItDoes };
}
