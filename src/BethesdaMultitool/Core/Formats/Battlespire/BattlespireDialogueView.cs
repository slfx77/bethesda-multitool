using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>What a Battlespire install's Dialogue view holds.</summary>
/// <param name="Conversations">Conversations (quest nodes; a prefix whose sexes open other files has two).</param>
/// <param name="Starts">Start rows over every talker.</param>
/// <param name="Steps">Steps (listed topics after each start list).</param>
/// <param name="Replies">Reply topics: one per reply line a step offers.</param>
/// <param name="Rows">Rows of every topic the view made (steps, starts, ends, random entries).</param>
internal sealed record BattlespireDialogueCounts(int Conversations, int Starts, int Steps, int Replies, int Rows);

/// <summary>
///     The conversations of a Battlespire install as the Dialogue tab shows them (BS-TALK-VIEW-2): a projection of
///     <see cref="BattlespireTalkInstall" />, which reads them as GAME.EXE does, onto the tab's own tree, with no parallel
///     UI and no record made. Each conversation is a quest node named by its table's title and the prefix that opens it
///     ("Scamp Oathkin (SK1)"; "..., male player" and "..., female player" where the player's sex opens another
///     talkcheck file), with one speaker of the same name. Its listed topics: the start list first (every way the
///     conversation starts, in the game's order, each row the line it opens with its condition), then each step in the
///     order a walk from the starts meets it, titled by its NPC line, its one row that line. Outside every list: one
///     REPLY topic per reply line the steps offer, the button of every step offering it, holding what a click leads to:
///     the step its GoTo names (that step's own row list), an end row, or one row per random entry. Every id is a view
///     id (<see cref="ClassicDialogueIds" />), every row and topic answers the Dialogue panes through the classic seam
///     (<see cref="BattlespireLineDetail" />, <see cref="BattlespireTopicDetail" />), and the game's defects are carried
///     as it behaves (docs/formats/battlespire-game-exe-talk-20261201.md). Built on the Dialogue tab's first open.
/// </summary>
internal sealed class BattlespireDialogueView : IClassicDialogueView
{
    private readonly List<TopicDialogueNode> _replies;
    private readonly Dictionary<uint, string> _speakerDetails;

    private BattlespireDialogueView(DialogueTreeResult tree, List<TopicDialogueNode> replies, FormIdResolver names,
        Dictionary<uint, string> speakerDetails, List<BattlespireDialogueTalker> talkers, BattlespireTalkInstall install,
        BattlespireDialogueCounts counts)
    {
        Tree = tree;
        _replies = replies;
        Names = names;
        _speakerDetails = speakerDetails;
        Talkers = talkers;
        Install = install;
        Counts = counts;
    }

    /// <summary>The tree the tab reads: one quest node per conversation, its start list then its steps.</summary>
    public DialogueTreeResult Tree { get; }

    /// <summary>The topics outside every list: the reply topics, in the order the steps first offer them.</summary>
    public IReadOnlyList<TopicDialogueNode> ExtraTopics => _replies;

    /// <summary>The names of the view ids: each node's (display: title and prefix; editor id: its talkcheck file).</summary>
    public FormIdResolver Names { get; }

    /// <summary>The talkers, in the install's conversation order (by prefix, then the male player's first).</summary>
    public IReadOnlyList<BattlespireDialogueTalker> Talkers { get; }

    /// <summary>The install's talk the view projects.</summary>
    public BattlespireTalkInstall Install { get; }

    /// <summary>What the view holds.</summary>
    public BattlespireDialogueCounts Counts { get; }

    /// <summary>A speaker's second text in the picker: its prefix, and the player's sex where it matters.</summary>
    /// <param name="speakerFormId">A speaker's view id.</param>
    /// <returns>The text, or null.</returns>
    public string? SpeakerDetail(uint speakerFormId)
    {
        return _speakerDetails.GetValueOrDefault(speakerFormId);
    }

    /// <summary>
    ///     Adds each reply topic by its own id, and the rows a reply holds of its own (an end, the random entries) by
    ///     theirs, so Back and Forward restore them; an id the index holds is kept.
    /// </summary>
    /// <param name="index">The index of topic and row ids to their topics.</param>
    public void AddTo(Dictionary<uint, TopicDialogueNode> index)
    {
        ArgumentNullException.ThrowIfNull(index);
        foreach (var topic in _replies)
        {
            index.TryAdd(topic.TopicFormId, topic);
            foreach (var row in topic.InfoChain)
            {
                if (row.Info.Classic is BattlespireLineDetail { Kind: var kind }
                    && kind is BattlespireLineKind.End or BattlespireLineKind.RandomEntry)
                {
                    index.TryAdd(row.Info.FormId, topic);
                }
            }
        }
    }

    /// <summary>
    ///     Reads the view of the install <paramref name="path" /> belongs to (its root, its GAMEDATA folder or a file
    ///     inside it; <see cref="DataRootOf" />): TXT.BSA and BS6.BSA, an absent archive read as empty. A path that is no
    ///     Battlespire install is read as a GAMEDATA folder, which gives an empty view when it holds neither archive. The
    ///     Dialogue tab calls it off the UI thread on its first populate.
    /// </summary>
    /// <param name="path">The install, its GAMEDATA folder, or a file inside it.</param>
    /// <param name="strings">The catalog of the words.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The view.</returns>
    public static BattlespireDialogueView Read(string path, IStringCatalog strings,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(strings);
        var dataRoot = DataRootOf(path) ?? path;
        var (texts, levels) = BattlespireTalkInstall.ReadArchives(dataRoot, cancellationToken);
        return Build(texts, levels, strings, cancellationToken);
    }

    /// <summary>The view of TXT.BSA's entries (directory order) and BS6.BSA's levels.</summary>
    /// <param name="texts">TXT.BSA's entries in directory order.</param>
    /// <param name="levels">The levels in BS6.BSA order.</param>
    /// <param name="strings">The catalog of the words.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The view.</returns>
    public static BattlespireDialogueView Build(IReadOnlyList<(string Name, byte[] Bytes)> texts,
        IReadOnlyList<Bs6File> levels, IStringCatalog strings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(texts);
        ArgumentNullException.ThrowIfNull(levels);
        ArgumentNullException.ThrowIfNull(strings);
        var install = BattlespireTalkInstall.Build(texts, levels, cancellationToken);
        var builder = new Builder(install, texts, strings, BattlespireTalkAnimation.Census(install, levels));
        foreach (var conversation in install.Conversations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            builder.Add(conversation);
        }

        return builder.View();
    }

    /// <summary>
    ///     The GAMEDATA folder of the Battlespire install <paramref name="path" /> belongs to: the install root itself
    ///     when its markers match, else the install the classic locator finds walking up from the path (so GAMEDATA and
    ///     a file inside it resolve too); null when the path is in no Battlespire install.
    /// </summary>
    /// <param name="path">A directory or a file.</param>
    /// <returns>The GAMEDATA folder, or null.</returns>
    public static string? DataRootOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        string full;
        try
        {
            full = Path.GetFullPath(path);
        }
        catch (Exception error) when (error is ArgumentException or PathTooLongException or NotSupportedException)
        {
            return null;
        }

        (GameProfile Profile, string Root)? located;
        if (Directory.Exists(full) && ClassicGameLocator.DetectFromDirectory(full) is { } profile)
        {
            located = (profile, full);
        }
        else
        {
            located = ClassicGameLocator.DetectRootForFile(full);
        }

        return located is { } hit && hit.Profile.Game == BethesdaGame.Battlespire
            ? HostPath.ResolveDirectory(hit.Root, hit.Profile.ClassicLooseRoot)
            : null;
    }

    /// <summary>Projects the conversations one by one, taking their ids in order.</summary>
    private sealed class Builder
    {
        private readonly ClassicDialogueIds _ids = new();
        private readonly Dictionary<BattlespireTalkConversation, BattlespireTalkAnimation> _animations;
        private readonly BattlespireTalkInstall _install;
        private readonly IReadOnlyDictionary<uint, bool> _fixedFlags;
        private readonly IReadOnlySet<BattlespireTalkVerb> _runVerbs;
        private readonly IStringCatalog _strings;
        private readonly Dictionary<string, byte[]> _bytes = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _indexes = new(StringComparer.Ordinal);
        private readonly Dictionary<BattlespireTalkConversation, (string Prefix, bool Male, bool Female)> _owners =
            new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<uint, QuestDialogueNode> _quests = [];
        private readonly List<TopicDialogueNode> _replies = [];
        private readonly List<BattlespireDialogueTalker> _talkers = [];
        private readonly Dictionary<uint, string> _editorIds = [];
        private readonly Dictionary<uint, string> _displayNames = [];
        private readonly Dictionary<uint, string> _speakerDetails = [];
        private int _starts;
        private int _steps;
        private int _rows;

        public Builder(BattlespireTalkInstall install, IReadOnlyList<(string Name, byte[] Bytes)> texts,
            IStringCatalog strings, Dictionary<BattlespireTalkConversation, BattlespireTalkAnimation> animations)
        {
            _install = install;
            _animations = animations;
            _strings = strings;
            _fixedFlags = BattlespireDialoguePane.FixedFlagsOf(install);
            _runVerbs = BattlespireDialoguePane.RunVerbsOf(install);
            for (var i = 0; i < texts.Count; i++)
            {
                _bytes.TryAdd(texts[i].Name, texts[i].Bytes);
                _indexes.TryAdd(texts[i].Name, i);
            }

            // Each conversation's owner: the first prefix (ordinal order) that opens it, and for which sexes.
            foreach (var prefix in install.Prefixes)
            {
                var male = install.ConversationOf(prefix, 'M');
                var female = install.ConversationOf(prefix, 'F');
                if (male is not null)
                {
                    _owners.TryAdd(male, (prefix, true, ReferenceEquals(male, female)));
                }

                if (female is not null)
                {
                    _owners.TryAdd(female, (prefix, false, true));
                }
            }
        }

        public void Add(BattlespireTalkConversation conversation)
        {
            var talker = Talker(conversation);
            _talkers.Add(talker);
            var startTopicId = _ids.Next();
            var stepTopicIds = conversation.Steps.Select(_ => _ids.Next()).ToList();

            // The steps, each its NPC line as its one row (no reply attached yet).
            var stepRows = new Dictionary<string, InfoDialogueNode>(StringComparer.Ordinal);
            var stepTopics = new Dictionary<string, TopicDialogueNode>(StringComparer.Ordinal);
            var listed = new List<TopicDialogueNode>(conversation.Steps.Count + 1);
            for (var i = 0; i < conversation.Steps.Count; i++)
            {
                var step = conversation.Steps[i];
                var row = new InfoDialogueNode
                {
                    Info = Record(_ids.Next(), stepTopicIds[i], talker, step.NpcLine, new BattlespireLineDetail
                    {
                        Kind = BattlespireLineKind.Step,
                        Talker = talker,
                        Step = step
                    })
                };
                var title = BattlespireDialoguePane.StepTitle(step, _strings);
                var topic = new TopicDialogueNode
                {
                    Topic = new DialogTopicRecord
                    {
                        FormId = stepTopicIds[i],
                        EditorId = step.Code,
                        FullName = title,
                        QuestFormId = talker.QuestFormId,
                        Classic = new BattlespireTopicDetail
                        {
                            Kind = BattlespireTopicKind.Step,
                            Order = i + 1,
                            Talker = talker,
                            Step = step
                        }
                    },
                    TopicFormId = stepTopicIds[i],
                    TopicName = title,
                    InfoChain = [row]
                };
                stepRows.TryAdd(step.Key, row);
                stepTopics.TryAdd(step.Key, topic);
                listed.Add(topic);
            }

            // The start list: each start's row shows the line it opens, with that step's replies.
            var startRows = new List<InfoDialogueNode>(conversation.Starts.Count);
            for (var i = 0; i < conversation.Starts.Count; i++)
            {
                var start = conversation.Starts[i];
                var step = start.Step is { } key ? conversation.StepOf(key) : null;
                var text = start.Outcome switch
                {
                    BattlespireTalkStartOutcome.Conversation => step?.NpcLine,
                    BattlespireTalkStartOutcome.StatusLine => start.Status,
                    _ => null
                };
                List<TopicDialogueNode> choices = [];
                if (step is not null && stepRows.TryGetValue(step.Key, out var opened))
                {
                    choices = opened.ChoiceTopics;
                }

                startRows.Add(new InfoDialogueNode
                {
                    Info = Record(_ids.Next(), startTopicId, talker, text, new BattlespireLineDetail
                    {
                        Kind = BattlespireLineKind.Start,
                        Talker = talker,
                        Place = i + 1,
                        Start = start,
                        Step = step
                    }),
                    ChoiceTopics = choices
                });
            }

            _starts += startRows.Count;
            var startsTitle = _strings.GetString("Dialogue_Battlespire_Starts");
            listed.Insert(0, new TopicDialogueNode
            {
                Topic = new DialogTopicRecord
                {
                    FormId = startTopicId,
                    EditorId = conversation.CheckName,
                    FullName = startsTitle,
                    QuestFormId = talker.QuestFormId,
                    Classic = new BattlespireTopicDetail
                    {
                        Kind = BattlespireTopicKind.Start,
                        Talker = talker
                    }
                },
                TopicFormId = startTopicId,
                TopicName = startsTitle,
                InfoChain = startRows
            });

            // One reply topic per reply line, in the order the steps first offer it, the button of every step that
            // offers it, each step once.
            var replies = new Dictionary<(int Line, int TextLine, string Code, string Text), TopicDialogueNode>();
            foreach (var step in conversation.Steps)
            {
                var row = stepRows[step.Key];
                foreach (var reply in step.Replies)
                {
                    var key = (reply.Line, reply.TextLine, reply.Replycode, reply.Text);
                    if (!replies.TryGetValue(key, out var topic))
                    {
                        topic = Reply(talker, reply, conversation, stepRows, stepTopics);
                        replies[key] = topic;
                        _replies.Add(topic);
                    }

                    if (!row.ChoiceTopics.Exists(existing => ReferenceEquals(existing, topic)))
                    {
                        row.ChoiceTopics.Add(topic);
                    }
                }
            }

            _steps += conversation.Steps.Count;
            _rows += startRows.Count + stepRows.Count;
            _quests[talker.QuestFormId] = new QuestDialogueNode
            {
                QuestFormId = talker.QuestFormId,
                QuestName = talker.DisplayName,
                Topics = listed
            };
        }

        public BattlespireDialogueView View()
        {
            var tree = new DialogueTreeResult
            {
                QuestTrees = _quests,
                OrphanTopics = []
            };
            var counts = new BattlespireDialogueCounts(_talkers.Count, _starts, _steps, _replies.Count, _rows);
            return new BattlespireDialogueView(tree, _replies, new FormIdResolver(_editorIds, _displayNames),
                _speakerDetails, _talkers, _install, counts);
        }

        /// <summary>The talker of a conversation: its owner prefix, its names, its view ids, its files' records.</summary>
        private BattlespireDialogueTalker Talker(BattlespireTalkConversation conversation)
        {
            var (prefix, male, female) = _owners.TryGetValue(conversation, out var owner)
                ? owner
                : (conversation.CheckName, true, true);
            var label = male == female
                ? prefix
                : _strings.Format(male ? "Dialogue_Battlespire_Talker_Male" : "Dialogue_Battlespire_Talker_Female",
                    prefix);
            var title = conversation.Title;
            var display = title.Length > 0 ? _strings.Format("Dialogue_Battlespire_Talker", title, label) : label;
            var questFormId = _ids.Next();
            var speakerFormId = _ids.Next();
            _editorIds[questFormId] = conversation.CheckName;
            _displayNames[questFormId] = display;
            _editorIds[speakerFormId] = prefix;
            _displayNames[speakerFormId] = title.Length > 0 ? title : prefix;
            _speakerDetails[speakerFormId] = label;
            var tableBytes = _bytes.GetValueOrDefault(conversation.TableName) ?? [];
            return new BattlespireDialogueTalker
            {
                Conversation = conversation,
                Install = _install,
                Table = new BattlespireTalkText(conversation.TableName, tableBytes),
                Rows = BattlespireTalkTable.TryRead(conversation.TableName, tableBytes),
                Prefix = prefix,
                Label = label,
                DisplayName = display,
                QuestFormId = questFormId,
                SpeakerFormId = speakerFormId,
                TableRecordFormId = RecordOf(conversation.TableName),
                CheckRecordFormId = RecordOf(conversation.CheckName),
                Strings = _strings,
                FixedFlags = _fixedFlags,
                RunVerbs = _runVerbs,
                Animation = _animations.GetValueOrDefault(conversation) ?? BattlespireTalkAnimation.None
            };
        }

        /// <summary>
        ///     A reply topic: its text, and what a click leads to: the step a Saycode GoTo names (that step's own row
        ///     list), an end row, or one row per random entry (each the step its code names, with that step's replies).
        /// </summary>
        private TopicDialogueNode Reply(BattlespireDialogueTalker talker, BattlespireTalkReply reply,
            BattlespireTalkConversation conversation, Dictionary<string, InfoDialogueNode> stepRows,
            Dictionary<string, TopicDialogueNode> stepTopics)
        {
            var id = _ids.Next();
            BattlespireTalkStep? target = null;
            List<InfoDialogueNode> chain = [];
            switch (reply.GoTo.Kind)
            {
                case BattlespireTalkGoToKind.Step:
                    if (BattlespireTalkConversation.TargetOf(talker.Table, reply) is { } key)
                    {
                        target = conversation.StepOf(key);
                        if (stepTopics.TryGetValue(key, out var opened))
                        {
                            chain = opened.InfoChain;
                        }
                    }

                    break;
                case BattlespireTalkGoToKind.End:
                    chain.Add(new InfoDialogueNode
                    {
                        Info = Record(_ids.Next(), id, talker, null, new BattlespireLineDetail
                        {
                            Kind = BattlespireLineKind.End,
                            Talker = talker,
                            Reply = reply
                        })
                    });
                    _rows++;
                    break;
                default:
                    for (var i = 0; i < reply.GoTo.Entries.Count; i++)
                    {
                        var entry = reply.GoTo.Entries[i];
                        var step = entry.End
                            ? null
                            : conversation.StepOf(BattlespireTalkConversation.KeyAt(talker.Table, entry.Code));
                        List<TopicDialogueNode> choices = [];
                        if (step is not null && stepRows.TryGetValue(step.Key, out var entryRow))
                        {
                            choices = entryRow.ChoiceTopics;
                        }

                        chain.Add(new InfoDialogueNode
                        {
                            Info = Record(_ids.Next(), id, talker, step?.NpcLine, new BattlespireLineDetail
                            {
                                Kind = BattlespireLineKind.RandomEntry,
                                Talker = talker,
                                Place = i + 1,
                                Reply = reply,
                                Entry = entry,
                                Step = step
                            }),
                            ChoiceTopics = choices
                        });
                        _rows++;
                    }

                    break;
            }

            return new TopicDialogueNode
            {
                Topic = new DialogTopicRecord
                {
                    FormId = id,
                    EditorId = reply.Replycode,
                    FullName = reply.Text,
                    QuestFormId = talker.QuestFormId,
                    Classic = new BattlespireTopicDetail
                    {
                        Kind = BattlespireTopicKind.Reply,
                        Talker = talker,
                        Reply = reply,
                        Step = target
                    }
                },
                TopicFormId = id,
                TopicName = reply.Text,
                InfoChain = chain
            };
        }

        /// <summary>The BTXT record of a TXT.BSA entry (BattlespireRecordSource numbers them by position), or 0.</summary>
        private uint RecordOf(string name)
        {
            return _indexes.TryGetValue(name, out var index)
                ? ClassicFormIdScheme.Compose(BattlespireRecordSource.TextDomain, (uint)index)
                : 0;
        }

        private static DialogueRecord Record(uint formId, uint topicFormId, BattlespireDialogueTalker talker,
            string? text, BattlespireLineDetail line)
        {
            List<DialogueResponse> responses = [];
            if (text is { Length: > 0 })
            {
                responses.Add(new DialogueResponse
                {
                    Text = text,
                    ResponseNumber = 1
                });
            }

            return new DialogueRecord
            {
                FormId = formId,
                TopicFormId = topicFormId,
                QuestFormId = talker.QuestFormId,
                SpeakerFormId = talker.SpeakerFormId,
                Responses = responses,
                Classic = line
            };
        }
    }
}
