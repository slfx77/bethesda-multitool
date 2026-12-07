using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     The Dialogue audio box shows only the fields a line's voice source has (owner, 2026-12-07: Fallout Tactics
///     showed an empty Original plugin and Voice type under its speaker). The table is Core's; the control applies it.
/// </summary>
public sealed class DialogueAudioFieldsTests
{
    /// <summary>
    ///     Oblivion, Fallout 3, New Vegas and Skyrim find a voice file by plugin and voice type: every field shows and
    ///     the box fills its pane. Near miss: the lookup fields hidden for every source.
    /// </summary>
    [Fact]
    public void A_plugin_voice_file_shows_every_field()
    {
        var fields = DialogueAudioFields.For(DialogueVoiceSource.PluginVoiceFile);

        Assert.Equal(new DialogueAudioFields(PluginLookup: true, SpeakerChoice: true, SpeechStatus: true,
            Identity: true, AnchoredTop: false), fields);
    }

    /// <summary>
    ///     A classic line (Battlespire, Fallout Tactics, Redguard) has no plugin, no voice type and no speaker to
    ///     choose, and its box keeps to the top. Near miss: the fields left visible and only emptied.
    /// </summary>
    [Fact]
    public void A_classic_line_shows_no_plugin_voice_type_or_speaker_choice()
    {
        var fields = DialogueAudioFields.For(DialogueVoiceSource.ClassicLine);

        Assert.False(fields.PluginLookup);
        Assert.False(fields.SpeakerChoice);
        Assert.False(fields.SpeechStatus);
        Assert.False(fields.Identity);
        Assert.True(fields.AnchoredTop);
    }

    /// <summary>
    ///     Morrowind stores the sound path in the record: the path and the status show, and nothing asks for a plugin,
    ///     a voice type or a speaker. Near miss: Morrowind treated as a plugin voice file because it has plugins.
    /// </summary>
    [Fact]
    public void A_stored_path_shows_its_path_and_status_only()
    {
        var fields = DialogueAudioFields.For(DialogueVoiceSource.StoredPath);

        Assert.False(fields.PluginLookup);
        Assert.False(fields.SpeakerChoice);
        Assert.True(fields.SpeechStatus);
        Assert.True(fields.Identity);
        Assert.False(fields.AnchoredTop);
    }

    /// <summary>Only a plugin voice file has the lookup fields, over every source there is.</summary>
    [Fact]
    public void Only_a_plugin_voice_file_has_the_lookup_fields()
    {
        var withLookup = Enum.GetValues<DialogueVoiceSource>()
            .Where(static source => DialogueAudioFields.For(source).PluginLookup)
            .ToArray();

        Assert.Equal(new[] { DialogueVoiceSource.PluginVoiceFile }, withLookup);
    }

    /// <summary>A value outside the enum is refused, not shown as some other source.</summary>
    [Fact]
    public void An_unknown_source_is_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(static () => DialogueAudioFields.For((DialogueVoiceSource)99));
    }
}
