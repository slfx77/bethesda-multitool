using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     QUEST-DIALOGUE-UI P3-0 (DESIGN-P3.md 2.8): a Dialogue tab step carries the player's line, where it came from and
///     the selected response, so Back and Forward restore them. The walks run the real history type
///     (<see cref="RecordNavigationHistory{TLocation}" />) the tab uses, over dialogue built by the real builders (the
///     Morrowind fixture through <see cref="Tes3DialogueTreeBuilder" />, the index through
///     <see cref="DialogueMetadataBuilder.BuildDialogueFormIdIndex" />, as the tab builds it).
/// </summary>
public sealed class DialogueStepRulesTests
{
    private const string Processus = "murder of Processus Vitellius";
    private const string FoundSeptims = "Yes, I found 200 septims on his body.";
    private const string KeptMoney = "I kept the money.";
    private const string PayGold = "Pay Gold.";
    private const uint ChoiceOneStep = Tes3DialogueTreeBuilder.FirstChoiceStepFormId;
    private const uint ChoiceThreeStep = Tes3DialogueTreeBuilder.FirstChoiceStepFormId + 2;

    // The four entry points

    /// <summary>
    ///     E1: the picker's prompt is the topic's display text and its source the first INFO, with the filters given.
    ///     Near miss: the source left null (Back would lose the line's record details) or the prompt taken from the
    ///     first response's text.
    /// </summary>
    [Fact]
    public void Picker_takes_the_display_text_and_the_first_info()
    {
        var (topic, _) = Heirloom();

        var step = DialogueStepRules.Picker(topic, 0x0001_0000, 0x0002_0000);

        Assert.Equal("Heirloom", step.Prompt);
        Assert.Equal(0x2E56u, step.PromptSourceInfoFormId);
        Assert.Null(step.SelectedResponseFormId);
        Assert.Equal(0x0001_0000u, step.QuestFilter);
        Assert.Equal(0x0002_0000u, step.SpeakerFilter);
        Assert.Equal(DialogueStepEntry.Picker, step.Entry);
    }

    /// <summary>
    ///     E1, the speaker node's GREETING path: the first FILTERED INFO's prompt and that INFO as the source, the
    ///     speaker filter set and no quest filter; without a prompt, the topic's display text ("GREETING"). Near miss:
    ///     the unfiltered chain's first INFO (another speaker's line).
    /// </summary>
    [Fact]
    public void Speaker_greeting_takes_the_first_filtered_info()
    {
        var other = Info(0x1000, "Get lost.", speaker: 0x6000, prompt: "Hey you");
        var mine = Info(0x1001, "Well, look who's up!", speaker: 0x5000, prompt: "Got a minute?");
        var greeting = Topic(0xC8, "GREETING", null, 0, other, mine);

        var step = DialogueStepRules.SpeakerGreeting(greeting, 0x5000,
            DialogueViewerHelper.FilterInfoChain(greeting, null, 0x5000, BethesdaGame.FalloutNewVegas));
        var bare = DialogueStepRules.SpeakerGreeting(Topic(0xC9, "GREETING", null, 0,
            Info(0x1002, "Hello.", speaker: 0x5000)), 0x5000, []);

        Assert.Equal("Got a minute?", step.Prompt);
        Assert.Equal(0x1001u, step.PromptSourceInfoFormId);
        Assert.Null(step.QuestFilter);
        Assert.Equal(0x5000u, step.SpeakerFilter);
        Assert.Equal(DialogueStepEntry.Picker, step.Entry);
        Assert.Equal("GREETING", bare.Prompt);
        Assert.Null(bare.PromptSourceInfoFormId);
    }

    /// <summary>
    ///     E2: a link to one of the topic's INFOs selects it; a link to the topic, or to an id the index files under
    ///     the topic that is not one of its INFOs (a Morrowind alias DIAL), selects nothing. The filters are cleared.
    ///     Near miss: every linked id taken as the selection, or the filters kept.
    /// </summary>
    [Fact]
    public void Record_link_selects_a_linked_info_only()
    {
        var (topic, _) = Heirloom();

        var toInfo = DialogueStepRules.RecordLink(topic, 0x2E57);
        var toTopic = DialogueStepRules.RecordLink(topic, topic.TopicFormId);
        var toAlias = DialogueStepRules.RecordLink(topic, 0x7777);

        Assert.Equal(0x2E57u, toInfo.SelectedResponseFormId);
        Assert.Equal("Heirloom", toInfo.Prompt);
        Assert.Equal(0x2E56u, toInfo.PromptSourceInfoFormId);
        Assert.Null(toInfo.QuestFilter);
        Assert.Null(toInfo.SpeakerFilter);
        Assert.Equal(DialogueStepEntry.RecordLink, toInfo.Entry);
        Assert.Null(toTopic.SelectedResponseFormId);
        Assert.Null(toAlias.SelectedResponseFormId);
    }

    /// <summary>
    ///     E3 and E4: the button's text is the prompt and the given INFO the source, with the filters in force. Near
    ///     miss: the reply's source replaced by the target topic's first INFO (the line would lose its Choice INFO).
    /// </summary>
    [Fact]
    public void Reply_and_topic_button_keep_the_button_text_and_source()
    {
        var target = Topic(0x2001, "VMS01DocTopic", "What happened to me?", 0, Info(0x2101, "You were shot."));
        var source = Info(0x1001, "Well, look who's up!").Info;

        var reply = DialogueStepRules.Reply(target, "What happened to me?", source, 0x10, 0x5000);
        var button = DialogueStepRules.TopicButton(target, "VMS01DocTopic (0x00002001)", null, null, null);

        Assert.Equal("What happened to me?", reply.Prompt);
        Assert.Equal(0x1001u, reply.PromptSourceInfoFormId);
        Assert.Equal(0x10u, reply.QuestFilter);
        Assert.Equal(0x5000u, reply.SpeakerFilter);
        Assert.Equal(DialogueStepEntry.Reply, reply.Entry);
        Assert.Equal("VMS01DocTopic (0x00002001)", button.Prompt);
        Assert.Null(button.PromptSourceInfoFormId);
        Assert.Equal(DialogueStepEntry.TopicButton, button.Entry);
    }

    // PlayerSpeaks, one row per kind of each game's table

    /// <summary>
    ///     Morrowind reads the DIAL type, not TopicType (the reader folds Greeting, Voice and Journal onto 0). Near
    ///     miss: TopicType read for Morrowind, which makes "Greeting 5" a topic the player picks.
    /// </summary>
    [Theory]
    [InlineData(Tes3DialogType.RegularTopic, true)]
    [InlineData(Tes3DialogType.Voice, false)]
    [InlineData(Tes3DialogType.Greeting, false)]
    [InlineData(Tes3DialogType.Persuasion, false)]
    [InlineData(Tes3DialogType.Journal, false)]
    public void Morrowind_player_speaks_only_a_regular_topic(Tes3DialogType type, bool? expected)
    {
        var topic = new TopicDialogueNode
        {
            Topic = new DialogTopicRecord { FormId = 1, EditorId = "x", TopicType = 0, Tes3DialogType = type },
            TopicFormId = 1
        };

        Assert.Equal(expected, DialogueStepRules.PlayerSpeaks(topic, BethesdaGame.Morrowind));
    }

    /// <summary>
    ///     Oblivion, Fallout 3, New Vegas: DATA byte 0, as measured from the masters' topic names and reply links (the
    ///     review's census; no program was read). Kind 1 holds INFOGENERAL and GOODBYE, which the player picks, so it
    ///     is not read (null). Near miss: kind 1, Persuasion (3) or an unnamed value taken as known.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Oblivion, 0, true)]
    [InlineData(BethesdaGame.Oblivion, 1, null)]
    [InlineData(BethesdaGame.Oblivion, 2, false)]
    [InlineData(BethesdaGame.Oblivion, 3, null)]
    [InlineData(BethesdaGame.Fallout3, 0, true)]
    [InlineData(BethesdaGame.Fallout3, 4, false)]
    [InlineData(BethesdaGame.Fallout3, 5, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, 6, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, 7, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, 8, null)]
    public void Tes4_family_player_speaks_by_topic_type(BethesdaGame game, int type, bool? expected)
    {
        var topic = Topic(1, "SomeTopic", "Some topic", (byte)type, Info(2, "Line."));

        Assert.Equal(expected, DialogueStepRules.PlayerSpeaks(topic, game));
    }

    /// <summary>
    ///     A GREETING topic is never the player's, whatever its byte; a topic without its DIAL is not read; the games
    ///     whose kind is not read answer null. Near miss: GREETING (kind 0) drawn as the player's words.
    /// </summary>
    [Fact]
    public void Greeting_missing_record_and_unread_games()
    {
        var greeting = Topic(0xC8, "GREETING", null, 0, Info(1, "Hello."));
        var plain = Topic(2, "SomeTopic", "Some topic", 0, Info(3, "Line."));
        var runtimeOnly = new TopicDialogueNode { TopicFormId = 4, TopicName = "x" };
        var unknownTes3 = new TopicDialogueNode
        {
            Topic = new DialogTopicRecord { FormId = 5, EditorId = "y" },
            TopicFormId = 5
        };

        Assert.False(DialogueStepRules.PlayerSpeaks(greeting, BethesdaGame.Oblivion));
        Assert.False(DialogueStepRules.PlayerSpeaks(greeting, BethesdaGame.Fallout3));
        Assert.False(DialogueStepRules.PlayerSpeaks(greeting, BethesdaGame.FalloutNewVegas));
        Assert.Null(DialogueStepRules.PlayerSpeaks(runtimeOnly, BethesdaGame.FalloutNewVegas));
        Assert.Null(DialogueStepRules.PlayerSpeaks(unknownTes3, BethesdaGame.Morrowind));
        Assert.Null(DialogueStepRules.PlayerSpeaks(plain, BethesdaGame.Fallout4));
        Assert.Null(DialogueStepRules.PlayerSpeaks(plain, BethesdaGame.Fallout76));
        Assert.Null(DialogueStepRules.PlayerSpeaks(plain, BethesdaGame.Starfield));
        Assert.Null(DialogueStepRules.PlayerSpeaks(plain, BethesdaGame.Skyrim));
    }

    // Draw

    /// <summary>
    ///     Morrowind: no player line in a Greeting or a journal topic (today's "Player: Greeting 5" is untrue); a
    ///     regular topic keeps today's line. Near miss: the line drawn for every Morrowind topic.
    /// </summary>
    [Fact]
    public void Morrowind_greeting_and_journal_draw_no_line()
    {
        var (view, index) = Morrowind();
        var greeting = view.Topics.Single(topic => topic.TopicName == "Greeting 5");
        var journal = view.Topics.Single(topic => topic.TopicName == "MV_DeadTaxman");
        var regular = view.Topics.Single(topic => topic.TopicName == Processus);

        Assert.Null(Drawn(DialogueStepRules.Picker(greeting, null, null), index, BethesdaGame.Morrowind));
        Assert.Null(Drawn(DialogueStepRules.Picker(journal, null, null), index, BethesdaGame.Morrowind));
        Assert.Null(Drawn(DialogueStepRules.RecordLink(greeting, 0x210), index, BethesdaGame.Morrowind));
        Assert.Equal(new PlayerLine(Processus, true, true),
            Drawn(DialogueStepRules.Picker(regular, null, null), index, BethesdaGame.Morrowind));
    }

    /// <summary>
    ///     Oblivion "Heirloom": an authored prompt of a kind-0 topic is the player's words. A Persuasion topic (kind 3,
    ///     not read) keeps its line as a label. Near miss: the Persuasion line dropped, or drawn as "You:".
    /// </summary>
    [Fact]
    public void Oblivion_authored_topic_and_unread_persuasion()
    {
        var (topic, index) = Heirloom();
        var persuasion = Topic(0x3000, "Admire", "Admire", 3, Info(0x3001, "Thank you."));

        var line = Drawn(DialogueStepRules.Picker(topic, null, null), index, BethesdaGame.Oblivion);
        var label = Drawn(DialogueStepRules.Picker(persuasion, null, null), IndexOf(persuasion),
            BethesdaGame.Oblivion);

        Assert.Equal(new PlayerLine("Heirloom", true, true), line);
        Assert.True(line!.SaidByPlayer);
        Assert.Equal(new PlayerLine("Admire", true, null), label);
        Assert.False(label!.SaidByPlayer);
    }

    /// <summary>
    ///     A fallback prompt (a response text from ResolvePromptText) is kept as today's line but is not authored, so
    ///     it is never the player's words; a step without a prompt draws nothing. Near miss: the fallback marked
    ///     authored, or an empty prompt drawn.
    /// </summary>
    [Fact]
    public void Fallback_prompt_is_a_label_and_an_empty_prompt_draws_nothing()
    {
        var (greeting, bye, index) = NewVegas();
        var source = greeting.InfoChain[0];
        var prompt = DialogueViewerHelper.ResolvePromptText(source, bye);

        var line = Drawn(DialogueStepRules.Reply(bye, prompt, source.Info, null, 0x5000), index,
            BethesdaGame.FalloutNewVegas);
        var empty = Drawn(DialogueStepRules.Reply(bye, "", source.Info, null, null), index,
            BethesdaGame.FalloutNewVegas);

        Assert.Equal("Take care of yourself.", prompt);
        Assert.Equal(new PlayerLine("Take care of yourself.", false, true), line);
        Assert.False(line!.SaidByPlayer);
        Assert.Null(empty);
    }

    /// <summary>
    ///     Fallout 4 (kind not read): today's line kept, here the topic's display text, which falls back to the first
    ///     response's text, so it is not authored and never "You:". Near miss: Fallout 4 run through Skyrim's rule (the
    ///     unauthored line dropped) or the Fallout 3 table (kind 1 drops it).
    /// </summary>
    [Fact]
    public void Fallout4_keeps_todays_line_as_a_label()
    {
        var topic = Topic(0x4000, "COMTopic", null, 1, Info(0x4001, "Sure thing."));
        var line = Drawn(DialogueStepRules.Picker(topic, null, null), IndexOf(topic), BethesdaGame.Fallout4);

        Assert.Equal(new PlayerLine("Sure thing.", false, null), line);
    }

    /// <summary>
    ///     Skyrim, every entry: only authored wording (ResolvePlayerPromptText), whatever prompt the step holds. Near
    ///     miss: the step's fallback prompt (a response text) drawn as the player's line.
    /// </summary>
    [Fact]
    public void Skyrim_draws_authored_wording_only()
    {
        var (ghost, plain, index) = Skyrim();
        var source = ghost.InfoChain[0];
        var fallback = DialogueViewerHelper.ResolvePromptText(source, plain);

        Assert.Equal("I'll be on my way.", fallback);
        Assert.Null(Drawn(DialogueStepRules.Reply(plain, fallback, source.Info, null, null), index,
            BethesdaGame.Skyrim));
        Assert.Equal(new PlayerLine("There's a ghost haunting you.", true, true),
            Drawn(DialogueStepRules.Picker(ghost, null, null), index, BethesdaGame.Skyrim));
    }

    // WithSelection and Resolve

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Back_and_forward_keep_the_exact_part_voice_and_actor(bool openRecord)
    {
        var (topic, _) = Heirloom();
        var step = DialogueStepRules.WithSelection(DialogueStepRules.Picker(topic, null, null), 0x2E57);
        var chosen = new DialogueVoiceChoice("Oblivion.esm", "Imperial/F", "voice/line.mp3", "Voices2.bsa");
        step = DialogueStepRules.WithSpeaker(DialogueStepRules.WithVoice(DialogueStepRules.WithPart(step, 1), chosen), 0x35740);
        var history = new RecordNavigationHistory<object>();
        object destination = openRecord ? (object)0x35740u
            : DialogueStepRules.Reply(topic, "What happened?", topic.InfoChain[0].Info, null, null);
        history.Push(step, 7);
        Assert.True(history.TryBack(destination, 7, out var restored));
        var shown = DialogueStepRules.WithSelection(Assert.IsType<DialogueStep>(restored), 0x2E57);
        Assert.Same(step, shown);
        Assert.Equal(1, shown.SelectedPartOrdinal);
        Assert.Equal(chosen, shown.ChosenVoice);
        Assert.Equal(0x35740u, shown.ChosenSpeakerFormId);
        Assert.True(history.TryForward(shown, 7, out var forward));
        Assert.Same(destination, forward);
        Assert.False(history.TryBack(destination, 8, out _));
    }

    [Fact]
    public void Changing_the_part_or_response_retires_the_dependent_choices()
    {
        var (topic, _) = Heirloom();
        var voice = new DialogueVoiceChoice("Oblivion.esm", "Imperial/F", "voice/line.mp3", "Voices2.bsa");
        var step = DialogueStepRules.WithSelection(DialogueStepRules.Picker(topic, null, null), 0x2E57);
        step = DialogueStepRules.WithSpeaker(DialogueStepRules.WithVoice(DialogueStepRules.WithPart(step, 1), voice), 0x35740);
        Assert.Same(step, DialogueStepRules.WithPart(step, 1));
        Assert.Same(step, DialogueStepRules.WithVoice(step, voice));
        Assert.Null(DialogueStepRules.WithVoice(step, voice with { Source = "other.bsa" }).ChosenSpeakerFormId);
        foreach (var changed in new[] { DialogueStepRules.WithPart(step, 0), DialogueStepRules.WithSelection(step, 0x2E56),
                     DialogueStepRules.WithSelection(step, null) })
        {
            Assert.Equal(0, changed.SelectedPartOrdinal);
            Assert.Null(changed.ChosenVoice);
            Assert.Null(changed.ChosenSpeakerFormId);
        }
    }

    [Fact]
    public void Repeated_Starfield_stored_numbers_and_merged_audio_numbers_keep_distinct_ordinals()
    {
        var (topic, _) = Heirloom();
        var info = new DialogueRecord { Responses = [new() { ResponseNumber = 0 }, new() { ResponseNumber = 0 }] };
        var step = DialogueStepRules.WithSelection(DialogueStepRules.Picker(topic, null, null), 0x2E57);
        var second = DialogueStepRules.WithPart(step, 1);
        Assert.Equal((byte)0, DialogueParts.StoredNumber(info, step.SelectedPartOrdinal));
        Assert.Equal((byte)0, DialogueParts.StoredNumber(info, second.SelectedPartOrdinal));
        Assert.Equal((byte)9, DialogueParts.StoredNumber(info with { AudioSourceResponseNumbers = [5, 9] }, second.SelectedPartOrdinal));
        Assert.NotEqual(step, second);
    }

    [Fact]
    public void Restoring_a_voice_requires_a_unique_path_in_its_original_source()
    {
        var first = new DialogueAudioCandidate("Game.esm", "Actor", 27, 1, new GameFileEntry("voice/line.wav", 42, "A.bsa"), []);
        var second = first with { Audio = first.Audio with { Source = "B.bsa" } };
        var chosen = DialogueVoiceChoice.From(second);
        Assert.Equal(1, chosen.Find([first, second]));
        Assert.Equal(0, chosen.Find([second, first]));
        Assert.Null(chosen.Find([first]));
        Assert.Null(chosen.Find([second, second]));
    }

    /// <summary>
    ///     A selection is not a step: the prompt, its source, the filters and the entry stay. Near miss: today's
    ///     selection, which replaced the prompt's source by the selected INFO and dropped the prompt.
    /// </summary>
    [Fact]
    public void With_selection_keeps_the_prompt_and_its_source()
    {
        var step = new DialogueStep(0x100, FoundSeptims, 0x200, null, 0x10, 0x20, DialogueStepEntry.Reply);

        var selected = DialogueStepRules.WithSelection(step, 0x201);
        var cleared = DialogueStepRules.WithSelection(selected, null);

        Assert.Equal(0x201u, selected.SelectedResponseFormId);
        Assert.Equal(FoundSeptims, selected.Prompt);
        Assert.Equal(0x200u, selected.PromptSourceInfoFormId);
        Assert.Equal(0x100u, selected.TopicFormId);
        Assert.Equal(0x10u, selected.QuestFilter);
        Assert.Equal(0x20u, selected.SpeakerFilter);
        Assert.Equal(DialogueStepEntry.Reply, selected.Entry);
        Assert.Null(cleared.SelectedResponseFormId);
        Assert.Equal(FoundSeptims, cleared.Prompt);
    }

    /// <summary>
    ///     A step whose topic id no longer resolves, or resolves to another topic (an id reused by a replaced source),
    ///     is stale (S12); with no index yet (a repopulate is running) it is not ready, which is not stale. Near
    ///     miss: the old topic drawn from whatever the id now names, or a fresh click shown as stale during a merge.
    /// </summary>
    [Fact]
    public void Resolve_is_stale_when_the_topic_is_gone()
    {
        var (topic, index) = Heirloom();
        var step = DialogueStepRules.Picker(topic, null, null);
        var reused = new Dictionary<uint, TopicDialogueNode>
        {
            [topic.TopicFormId] = Topic(0x9999, "Other", "Other", 0, Info(0x9998, "Other line."))
        };

        Assert.True(DialogueStepRules.Resolve(step, new Dictionary<uint, TopicDialogueNode>()).IsStale);
        Assert.True(DialogueStepRules.Resolve(step, reused).IsStale);
        Assert.False(DialogueStepRules.Resolve(step, null).IsStale);
        Assert.False(DialogueStepRules.Resolve(step, null).Ready);
        Assert.True(DialogueStepRules.Resolve(step, index).Ready);
        Assert.Null(DialogueStepRules.Resolve(step, reused).Topic);
        Assert.False(DialogueStepRules.Resolve(step, index).IsStale);
    }

    /// <summary>
    ///     A missing selected or source id only drops that part; a reply's source is found in its own topic through the
    ///     index (the same instance, which ResolvePlayerPromptText compares by reference). Near miss: the step made
    ///     stale by a missing selection, or the source searched only in the step's own topic.
    /// </summary>
    [Fact]
    public void Resolve_drops_only_a_missing_part_and_finds_a_reply_source()
    {
        var (topic, index) = Heirloom();
        var gone = new DialogueStep(topic.TopicFormId, "Heirloom", 0x1234, 0x5678, null, null,
            DialogueStepEntry.Picker);
        var (view, morrowind) = Morrowind();
        var parent = view.Topics.Single(node => node.TopicName == Processus);
        var reply = new DialogueStep(ChoiceOneStep, FoundSeptims, 0x200, null, null, null, DialogueStepEntry.Reply);

        var dropped = DialogueStepRules.Resolve(gone, index);
        var found = DialogueStepRules.Resolve(reply, morrowind);

        Assert.Same(topic, dropped.Topic);
        Assert.Null(dropped.Source);
        Assert.Null(dropped.Selected);
        Assert.Equal(ChoiceOneStep, found.Topic!.TopicFormId);
        Assert.Same(parent.InfoChain[0].Info, found.Source);
    }

    /// <summary>
    ///     A Morrowind Choice step of a Greeting is the player's chosen line ("Greeting 0": "Pay Gold." in
    ///     Morrowind.esm): the builder copies the Greeting type onto the step. Near miss: the step read by its copied
    ///     DIAL type, which drops the line.
    /// </summary>
    [Fact]
    public void Morrowind_greeting_choice_step_keeps_the_players_line()
    {
        var (view, index) = Morrowind();
        var greeting = view.Topics.Single(topic => topic.TopicName == "Greeting 5");
        var offer = greeting.InfoChain[0];
        var step = offer.ChoiceTopics.Single();

        var line = Drawn(DialogueStepRules.Reply(step, DialogueViewerHelper.ResolvePromptText(offer, step),
            offer.Info, null, null), index, BethesdaGame.Morrowind);

        Assert.Equal(Tes3DialogType.Greeting, step.Topic?.Tes3DialogType);
        Assert.True(DialogueStepRules.PlayerSpeaks(step, BethesdaGame.Morrowind));
        Assert.Equal(new PlayerLine(PayGold, true, true), line);
    }

    /// <summary>
    ///     New Vegas GOODBYE is kind 1 (measured: its FULL is "Goodbye."; 50 reply links from kind-0 topics lead into
    ///     it). Reached by a reply it is the player's words, whatever its kind (a choice link is what the game offers
    ///     the player to say); opened from the picker, the kind table decides: kind 1 is not read, so today's line
    ///     stays as the topic's label. Near miss: the kind table applied to a reply (the label case), or kind 1 read as
    ///     a kind the player never picks (no line at all, as the package first had it).
    /// </summary>
    [Fact]
    public void New_vegas_goodbye_by_reply_and_by_picker()
    {
        var (greeting, _, index) = NewVegas();
        var source = greeting.InfoChain[0];
        var goodbye = source.ChoiceTopics.Single(topic => topic.TopicFormId == 0x2003);

        var reply = Drawn(DialogueStepRules.Reply(goodbye, DialogueViewerHelper.ResolvePromptText(source, goodbye),
            source.Info, null, 0x5000), index, BethesdaGame.FalloutNewVegas);
        var picker = Drawn(DialogueStepRules.Picker(goodbye, null, null), index, BethesdaGame.FalloutNewVegas);

        Assert.Equal(new PlayerLine("Goodbye.", true, true), reply);
        Assert.True(reply!.SaidByPlayer);
        Assert.Equal(new PlayerLine("Goodbye.", true, null), picker);
        Assert.False(picker!.SaidByPlayer);
    }

    /// <summary>
    ///     The reply rule by the SOURCE topic (the review's amendment, measured from the masters' reply links:
    ///     FalloutNV.esm GREETING to 0: 4,715, GREETING to 1: 10, 0 to 0: 16,047, 0 to 1: 50, 1 to 1: 187, 2 to 2: 30,
    ///     4 to 4: 35, 7 to 7: 683; Fallout3.esm adds 7 to 1: 5). A reply from a kind-0 topic or a GREETING is the
    ///     player's line whatever the target's kind (0 to 1, GREETING to 1: true); any other source follows the
    ///     target's kind (1 to 1: null; 7 to 7: no line; Fallout 3's 7 to 1: null). Near miss: every reply the player's
    ///     (the 06:15 rule), which drew a radio segment's next segment as "You:".
    /// </summary>
    [Fact]
    public void Reply_rule_follows_the_source_topics_kind()
    {
        var goodbye = Topic(0x7001, "GOODBYE", "Goodbye.", 1, Info(0x7101, "Bye."));
        var rumorsNext = Topic(0x7002, "INFOGENERALNext", "Anything else?", 1, Info(0x7102, "Nope."));
        var radioNext = Topic(0x7003, "RadioNext", "Part two", 7, Info(0x7103, "Part two."));
        var player = Topic(0x7010, "SomeTopic", "Some topic", 0, Info(0x7201, "Line."));
        var general = Topic(0x7011, "INFOGENERAL", "What's the word?", 1, Info(0x7202, "Heard nothing."));
        var radio = Topic(0x7012, "RadioStart", "Radio", 7, Info(0x7203, "Part one."));
        var greeting = Topic(0x7013, "GREETING", null, 0, Info(0x7204, "Hello."));
        var index = IndexOf(goodbye, rumorsNext, radioNext, player, general, radio, greeting);

        PlayerLine? Reply(TopicDialogueNode target, TopicDialogueNode from, BethesdaGame game) =>
            Drawn(DialogueStepRules.Reply(target, target.Topic!.FullName, from.InfoChain[0].Info, null, null), index,
                game);

        Assert.True(Reply(goodbye, player, BethesdaGame.FalloutNewVegas)!.PlayerSpeaks);
        Assert.True(Reply(goodbye, greeting, BethesdaGame.FalloutNewVegas)!.PlayerSpeaks);
        Assert.True(Reply(goodbye, player, BethesdaGame.FalloutNewVegas)!.SaidByPlayer);
        Assert.Null(Reply(rumorsNext, general, BethesdaGame.FalloutNewVegas)!.PlayerSpeaks);
        Assert.Null(Reply(radioNext, radio, BethesdaGame.FalloutNewVegas));
        Assert.Null(Reply(goodbye, radio, BethesdaGame.Fallout3)!.PlayerSpeaks);
    }

    /// <summary>
    ///     A memory dump's synthetic "(Unlinked Responses)" topics all have id 0 and the index keeps only the first:
    ///     the entry passes its node and the history carries it, so Back and Forward return to quest B's node. Near
    ///     miss: resolving by id, which shows quest A's node (asserted here as the trap).
    /// </summary>
    [Fact]
    public void Id_zero_topics_are_restored_by_their_carried_node()
    {
        var unlinkedA = Topic(0, "(Unlinked Responses)", null, 0, Info(0x5101, "A line.", prompt: null));
        var unlinkedB = Topic(0, "(Unlinked Responses)", null, 0, Info(0x5201, "B line."));
        var (heirloom, _) = Heirloom();
        var index = IndexOf(unlinkedA, unlinkedB, heirloom);
        var walk = new Walk(index, BethesdaGame.FalloutNewVegas, DialogueStepRules.Picker(heirloom, null, null));

        walk.Enter(DialogueStepRules.Picker(unlinkedB, 0x20, null), unlinkedB);
        walk.Back();
        walk.Forward();

        Assert.Same(unlinkedA, DialogueStepRules.Resolve(walk.Step, index).Topic);
        Assert.Same(unlinkedB, walk.Resolved().Topic);
        Assert.Equal(0x20u, walk.Step.QuestFilter);
    }

    // The walks of DESIGN-P3.md 2.8 over the history list

    /// <summary>
    ///     Morrowind: topic, select row 1, reply "Yes, I found 200 septims on his body." (a synthetic Choice step),
    ///     Back (the topic and its selected row), Forward (the step and its line); then reply, reply, Back, Back,
    ///     Forward, Forward, each step's line restored. Near miss: today's history entry, which held no prompt, so
    ///     the restored step drew no player line.
    /// </summary>
    [Fact]
    public void Morrowind_walk_restores_each_steps_line_and_selection()
    {
        var (view, index) = Morrowind();
        var topic = view.Topics.Single(node => node.TopicName == Processus);
        var walk = new Walk(index, BethesdaGame.Morrowind, DialogueStepRules.Picker(topic, null, null));
        Assert.Equal(new PlayerLine(Processus, true, true), walk.Drawn());

        walk.Select(0x200);
        var first = topic.InfoChain[0];
        var stepOne = first.ChoiceTopics.Single(step => step.TopicFormId == ChoiceOneStep);
        walk.Enter(DialogueStepRules.Reply(stepOne, DialogueViewerHelper.ResolvePromptText(first, stepOne),
            first.Info, null, null));
        Assert.Equal(new PlayerLine(FoundSeptims, true, true), walk.Drawn());

        walk.Back();
        Assert.Equal(new PlayerLine(Processus, true, true), walk.Drawn());
        Assert.Same(first, walk.Resolved().Selected);
        walk.Forward();
        Assert.Equal(new PlayerLine(FoundSeptims, true, true), walk.Drawn());

        var second = stepOne.InfoChain.Single();
        var stepThree = second.ChoiceTopics.Single(step => step.TopicFormId == ChoiceThreeStep);
        walk.Enter(DialogueStepRules.Reply(stepThree, DialogueViewerHelper.ResolvePromptText(second, stepThree),
            second.Info, null, null));
        Assert.Equal(KeptMoney, walk.Drawn()?.Text);

        walk.Back();
        Assert.Equal(FoundSeptims, walk.Drawn()?.Text);
        walk.Back();
        Assert.Equal(Processus, walk.Drawn()?.Text);
        Assert.Equal(0x200u, walk.Step.SelectedResponseFormId);
        walk.Forward();
        Assert.Equal(FoundSeptims, walk.Drawn()?.Text);
        walk.Forward();
        Assert.Equal(new PlayerLine(KeptMoney, true, true), walk.Drawn());
        Assert.Equal(DialogueStepEntry.Reply, walk.Step.Entry);
    }

    /// <summary>
    ///     Oblivion: a record link from the Records tab to INFO 0x00002E56 opens Heirloom with that row selected; Back
    ///     returns to the Records record (the one entry the link pushed), Forward restores the step and its selection.
    /// </summary>
    [Fact]
    public void Oblivion_record_link_walk_returns_to_records()
    {
        var (topic, index) = Heirloom();
        const string recordsRecord = "Records: INFO 0x00002E56";
        var walk = new Walk(index, BethesdaGame.Oblivion, recordsRecord);

        walk.Enter(DialogueStepRules.RecordLink(topic, 0x2E56));
        Assert.Same(topic.InfoChain[0], walk.Resolved().Selected);
        Assert.Equal(new PlayerLine("Heirloom", true, true), walk.Drawn());

        walk.Back();
        Assert.Same(recordsRecord, walk.Current);
        walk.Forward();
        Assert.Equal(0x2E56u, walk.Step.SelectedResponseFormId);
        Assert.Same(topic.InfoChain[0], walk.Resolved().Selected);
        Assert.Equal("Heirloom", walk.Drawn()?.Text);
    }

    /// <summary>
    ///     New Vegas: GREETING from the speaker node (no line), a reply to a kind-0 topic with an authored prompt (the
    ///     player's words), Back (no line again), Forward (the reply's line). Near miss: GREETING drawn as the
    ///     player's.
    /// </summary>
    [Fact]
    public void New_vegas_greeting_then_reply_walk()
    {
        var (greeting, _, index) = NewVegas();
        var walk = new Walk(index, BethesdaGame.FalloutNewVegas, DialogueStepRules.SpeakerGreeting(greeting, 0x5000,
            DialogueViewerHelper.FilterInfoChain(greeting, null, 0x5000, BethesdaGame.FalloutNewVegas)));
        Assert.Null(walk.Drawn());

        var source = greeting.InfoChain[0];
        var doc = source.ChoiceTopics.Single(topic => topic.TopicFormId == 0x2001);
        walk.Enter(DialogueStepRules.Reply(doc, DialogueViewerHelper.ResolvePromptText(source, doc), source.Info,
            null, 0x5000));
        Assert.Equal(new PlayerLine("What happened to me?", true, true), walk.Drawn());

        walk.Back();
        Assert.Null(walk.Drawn());
        Assert.Equal(0x5000u, walk.Step.SpeakerFilter);
        walk.Forward();
        Assert.True(walk.Drawn()!.SaidByPlayer);
    }

    /// <summary>
    ///     Skyrim: the picker's authored FullName, then a reply whose prompt fell back to a response text (no line),
    ///     Back (the authored line), Forward (still no line). Near miss: the restored reply drawing its fallback.
    /// </summary>
    [Fact]
    public void Skyrim_walk_recomputes_the_authored_prompt()
    {
        var (ghost, plain, index) = Skyrim();
        var walk = new Walk(index, BethesdaGame.Skyrim, DialogueStepRules.Picker(ghost, null, null));
        Assert.Equal("There's a ghost haunting you.", walk.Drawn()?.Text);

        var source = ghost.InfoChain[0];
        walk.Enter(DialogueStepRules.Reply(plain, DialogueViewerHelper.ResolvePromptText(source, plain), source.Info,
            null, null));
        Assert.Null(walk.Drawn());

        walk.Back();
        Assert.Equal("There's a ghost haunting you.", walk.Drawn()?.Text);
        walk.Forward();
        Assert.Null(walk.Drawn());
        Assert.Equal("I'll be on my way.", walk.Step.Prompt);
    }

    /// <summary>
    ///     STORY-OB: Heirloom in story order shows 0x2E91 first, but the player's line reads the STORED chain (the
    ///     header's DialogueHeaderFacts.Visible): the step's prompt is the first stored response's, so it is the
    ///     authored wording and drawn as the player's ("You:"). Near miss: Draw given the shown rows, whose first
    ///     prompt is another text, so the line is drawn as the topic's label.
    /// </summary>
    [Fact]
    public void The_players_line_reads_the_stored_first_prompt()
    {
        var nodes = StoryOrderFixtures.Heirloom();
        nodes[0] = nodes[0] with { Info = nodes[0].Info with { PromptText = "Stored prompt" } };
        nodes[2] = nodes[2] with { Info = nodes[2].Info with { PromptText = "Story prompt" } };
        var topic = StoryOrderFixtures.Topic(nodes);
        var stored = new DialogueStoredChain(topic.InfoChain);
        var story = DialogueStoryChain.Arrange(stored, StoryOrderFixtures.FlagonScales(), BethesdaGame.Oblivion);
        var facts = DialogueHeaderFacts.For(stored, topic, new DialogueTreeResult(), true, BethesdaGame.Oblivion);
        var step = DialogueStepRules.TopicButton(topic, "Stored prompt", null, StoryOrderFixtures.Flagon, null);

        var drawn = DialogueStepRules.Draw(step, topic, null, facts.Visible, BethesdaGame.Oblivion);
        var fromRows = DialogueStepRules.Draw(step, topic, null, story.Nodes, BethesdaGame.Oblivion);

        Assert.Equal(0x2E91u, story.Nodes[0].Info.FormId);
        Assert.NotNull(drawn);
        Assert.True(drawn.SaidByPlayer);
        Assert.NotNull(fromRows);
        Assert.False(fromRows.SaidByPlayer);
    }

    // Fixtures

    private static PlayerLine? Drawn(DialogueStep step, IReadOnlyDictionary<uint, TopicDialogueNode> index,
        BethesdaGame game, TopicDialogueNode? known = null)
    {
        var resolved = DialogueStepRules.Resolve(step, index, known);
        Assert.False(resolved.IsStale);
        var visible = DialogueViewerHelper.FilterInfoChain(resolved.Topic!, step.QuestFilter, step.SpeakerFilter,
            game, step.QuestFilter != null);
        return DialogueStepRules.Draw(step, resolved.Topic!, resolved.Source, visible, game, resolved.SourceTopic);
    }

    private static InfoDialogueNode Info(uint formId, string text, uint? speaker = null, string? prompt = null) =>
        new()
        {
            Info = new DialogueRecord
            {
                FormId = formId,
                SpeakerFormId = speaker,
                PromptText = prompt,
                Responses = [new DialogueResponse { Text = text }]
            }
        };

    private static TopicDialogueNode Topic(uint formId, string editorId, string? fullName, byte type,
        params InfoDialogueNode[] infos) =>
        new()
        {
            Topic = new DialogTopicRecord
            {
                FormId = formId,
                EditorId = editorId,
                FullName = fullName,
                TopicType = type
            },
            TopicFormId = formId,
            TopicName = fullName ?? editorId,
            InfoChain = [.. infos]
        };

    private static Dictionary<uint, TopicDialogueNode> IndexOf(params TopicDialogueNode[] topics) =>
        DialogueMetadataBuilder.BuildDialogueFormIdIndex(new DialogueTreeResult { OrphanTopics = [.. topics] });

    /// <summary>Oblivion "Heirloom" (kind 0) with three INFOs; 0x00002E56 is row 1.</summary>
    private static (TopicDialogueNode Topic, Dictionary<uint, TopicDialogueNode> Index) Heirloom()
    {
        var topic = Topic(0x2E50, "MS37Heirloom", "Heirloom", 0,
            Info(0x2E56, "I can't thank you enough for returning it, friend."),
            Info(0x2E57, "Ah, you've got it! Thank the gods!"),
            Info(0x2E58, "Took my flagon, they did!"));
        return (topic, IndexOf(topic));
    }

    /// <summary>
    ///     New Vegas: GREETING with Doc Mitchell's line (speaker 0x5000) linking a kind-0 topic with a FULL name and a
    ///     kind-0 topic with no wording of its own; another speaker's line.
    /// </summary>
    private static (TopicDialogueNode Greeting, TopicDialogueNode Bye, Dictionary<uint, TopicDialogueNode> Index)
        NewVegas()
    {
        var doc = Topic(0x2001, "VMS01DocTopic", "What happened to me?", 0, Info(0x2101, "You were shot."));
        var bye = Topic(0x2002, "VMS01DocBye", null, 0, Info(0x2102, "Take care of yourself."));
        var mitchell = Info(0x1001, "Well, look who's up!", speaker: 0x5000);
        mitchell.ChoiceTopics.Add(doc);
        mitchell.ChoiceTopics.Add(bye);
        var goodbye = Topic(0x2003, "GOODBYE", "Goodbye.", 1, Info(0x2103, "See you around."));
        mitchell.ChoiceTopics.Add(goodbye);
        var greeting = Topic(0xC8, "GREETING", null, 0, mitchell, Info(0x1002, "What?", speaker: 0x6000));
        return (greeting, bye, IndexOf(greeting, doc, bye, goodbye));
    }

    /// <summary>Skyrim: a topic with an authored FULL name, and a topic with no wording of its own.</summary>
    private static (TopicDialogueNode Ghost, TopicDialogueNode Plain, Dictionary<uint, TopicDialogueNode> Index)
        Skyrim()
    {
        var plain = Topic(0x3002, "DialogueGhostBye", null, 0, Info(0x3102, "I'll be on my way."));
        var line = Info(0x3101, "A ghost? Here?");
        line.ChoiceTopics.Add(plain);
        var ghost = Topic(0x3001, "DialogueGhost", "There's a ghost haunting you.", 0, line);
        return (ghost, plain, IndexOf(ghost, plain));
    }

    /// <summary>
    ///     Morrowind through the merged tree builder: "murder of Processus Vitellius" (Regular Topic) whose first INFO
    ///     offers Choice 1 and 2 and whose Choice 1 INFO offers Choice 3; "Greeting 5" (Greeting) and "MV_DeadTaxman"
    ///     (Journal), both with TopicType 0 as the reader folds them. The index is the tab's: the tree's ids plus the
    ///     Choice steps.
    /// </summary>
    private static (Tes3DialogueView View, Dictionary<uint, TopicDialogueNode> Index) Morrowind()
    {
        List<DialogTopicRecord> topics =
        [
            Dial(0x100, Processus, Tes3DialogType.RegularTopic),
            Dial(0x110, "Greeting 5", Tes3DialogType.Greeting),
            Dial(0x120, "MV_DeadTaxman", Tes3DialogType.Journal)
        ];
        List<DialogueRecord> infos =
        [
            Tes3Info(0x200, 0x100, "m1", "", "Did you find anything on his body?", null,
                (1, FoundSeptims), (2, "No, nothing.")),
            Tes3Info(0x201, 0x100, "m2", "m1", "You did? How odd that he was murdered but not robbed.", 1,
                (3, KeptMoney)),
            Tes3Info(0x202, 0x100, "m3", "m2", "Let me know if you find out more.", 2),
            Tes3Info(0x203, 0x100, "m4", "m3", "Then keep it, and keep quiet.", 3),
            Tes3Info(0x210, 0x110, "g1", "", "Yes? What can I do for you?", null, (1, PayGold)),
            Tes3Info(0x211, 0x110, "g2", "g1", "Good. Off you go.", 1),
            Tes3Info(0x220, 0x120, "j1", "", "Processus Vitellius was murdered.", null)
        ];
        var view = Tes3DialogueTreeBuilder.Build(topics, infos);
        var index = DialogueMetadataBuilder.BuildDialogueFormIdIndex(view.Tree);
        foreach (var step in view.ChoiceSteps)
        {
            index.TryAdd(step.TopicFormId, step);
        }

        return (view, index);
    }

    private static DialogTopicRecord Dial(uint formId, string name, Tes3DialogType type) =>
        new()
        {
            FormId = formId,
            EditorId = name,
            FullName = name,
            TopicType = 0,
            Tes3DialogType = type
        };

    private static DialogueRecord Tes3Info(uint formId, uint topicFormId, string id, string previousId, string text,
        int? choiceCondition, params (int Number, string Text)[] choices) =>
        new()
        {
            FormId = formId,
            TopicFormId = topicFormId,
            Responses = [new DialogueResponse { Text = text }],
            Tes3 = new Tes3InfoDetail
            {
                Id = id,
                PreviousId = previousId,
                Response = text,
                Conditions = Conditions(choiceCondition),
                Choices =
                [
                    .. choices.Select(choice => new Tes3InfoChoice { Number = choice.Number, Text = choice.Text })
                ]
            }
        };

    /// <summary>The INFO's conditions: Choice = n when given, else none.</summary>
    private static Tes3InfoCondition[] Conditions(int? choiceCondition)
    {
        if (choiceCondition is not { } number)
        {
            return [];
        }

        return [ChoiceCondition(number)];
    }

    /// <summary>The SCVR condition Choice = n (function type '1', code "50", operator '0').</summary>
    private static Tes3InfoCondition ChoiceCondition(int number) =>
        new()
        {
            TypeCode = "1",
            FunctionCode = "50",
            OperatorCode = "0",
            IntValue = number
        };

    /// <summary>
    ///     The tab's history as the App drives it: entering a step pushes the location left, Back and Forward move
    ///     through <see cref="RecordNavigationHistory{TLocation}" /> under one source generation, a selection updates
    ///     the shown step. A location is a <see cref="DialogueStep" /> or, for the Records tab, any other object.
    /// </summary>
    private sealed class Walk(
        IReadOnlyDictionary<uint, TopicDialogueNode> index,
        BethesdaGame game,
        object first)
    {
        private const long Generation = 1;
        private readonly RecordNavigationHistory<object> _history = new();

        internal object Current { get; private set; } = first is DialogueStep step ? new Shown(step, null) : first;

        internal DialogueStep Step => Assert.IsType<Shown>(Current).Step;

        /// <summary>Enters a step, pushing the location left; the node is carried as the tab's entry does.</summary>
        internal void Enter(DialogueStep step, TopicDialogueNode? node = null)
        {
            _history.Push(Current, Generation);
            Current = new Shown(step, node);
        }

        internal void Select(uint? response) =>
            Current = Assert.IsType<Shown>(Current) with { Step = DialogueStepRules.WithSelection(Step, response) };

        internal void Back()
        {
            Assert.True(_history.TryBack(Current, Generation, out var target));
            Current = target!;
        }

        internal void Forward()
        {
            Assert.True(_history.TryForward(Current, Generation, out var target));
            Current = target!;
        }

        internal DialogueStepResolution Resolved() =>
            DialogueStepRules.Resolve(Step, index, Assert.IsType<Shown>(Current).Node);

        internal PlayerLine? Drawn() =>
            DialogueStepRulesTests.Drawn(Step, index, game, Assert.IsType<Shown>(Current).Node);
    }

    /// <summary>A shown step and the node its entry carries (DialogueNavLocation's Step and Node).</summary>
    private sealed record Shown(DialogueStep Step, TopicDialogueNode? Node);
}
