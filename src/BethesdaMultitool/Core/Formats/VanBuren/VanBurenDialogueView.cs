using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>What a Van Buren install's Dialogue view holds.</summary>
/// <param name="Conversations">Quest nodes: the type-300 scripts that hold a conversation.</param>
/// <param name="Nodes">Listed node topics (the start topics aside).</param>
/// <param name="Lines">Rows that are a node's line.</param>
/// <param name="Replies">Reply topics.</param>
/// <param name="Rows">Rows of every topic the view made.</param>
internal sealed record VanBurenDialogueCounts(int Conversations, int Nodes, int Lines, int Replies, int Rows);

/// <summary>A type-300 script to show: its resource.rht name and the parsed script.</summary>
/// <param name="Name">The name (<c>04 Marie</c>); the game loads it as <c>NAME.dlg</c>.</param>
/// <param name="Script">The script.</param>
internal sealed record VanBurenDialogueSource(string Name, VanBurenSmallScript Script);

/// <summary>An entity template whose EEOV names a conversation (its DialogueScript field).</summary>
/// <param name="FormId">The template record's FormID.</param>
/// <param name="EditorId">Its EditorID (the resource.rht name).</param>
/// <param name="Name">Its name (GENT's first string), else its EditorID.</param>
internal sealed record VanBurenDialogueTemplate(uint FormId, string EditorId, string Name);

/// <summary>
///     One conversation as the Dialogue view shows it: the script read as a dialogue, its names and view ids, the
///     records it links to, and the catalog its words were built in. Every row and topic of the conversation refers to
///     this one object.
/// </summary>
internal sealed class VanBurenDialogueConversation
{
    /// <summary>The resource.rht name (the quest node's name).</summary>
    public required string Name { get; init; }

    /// <summary>The name the game loads, <c>NAME.dlg</c> (the quest node's editor id, the VSCR key).</summary>
    public required string Key { get; init; }

    /// <summary>The script read as a dialogue.</summary>
    public required VanBurenDialogueScript Dialogue { get; init; }

    /// <summary>The view id of the quest node.</summary>
    public required uint QuestFormId { get; init; }

    /// <summary>The view id of the conversation's speaker.</summary>
    public required uint SpeakerFormId { get; init; }

    /// <summary>The VSCR record in the Records tab, or null when the records hold none.</summary>
    public uint? RecordFormId { get; init; }

    /// <summary>The templates whose EEOV names this conversation, in record order (none for 32 of the 36).</summary>
    public IReadOnlyList<VanBurenDialogueTemplate> Templates { get; init; } = [];

    /// <summary>English.stf, or null when the install has none that tiles.</summary>
    public VanBurenStringTable? Table { get; init; }

    /// <summary>The catalog the conversation's words were built in.</summary>
    public required IStringCatalog Strings { get; init; }

    /// <summary>The stored text of a one-based id, or null for none (0, past the table, or no table).</summary>
    /// <param name="id">The id.</param>
    /// <returns>The text, or null.</returns>
    public string? Text(int id)
    {
        return id > 0 ? VanBurenRecordSource.Resolve(Table, (uint)id) : null;
    }

    /// <summary>The VSTF record of a one-based id, when the table holds it non-empty (only those are kept).</summary>
    /// <param name="id">The id.</param>
    /// <returns>The FormID, or null.</returns>
    public uint? StringFormId(int id)
    {
        return Text(id) is { Length: > 0 }
            ? ClassicFormIdScheme.Compose(VanBurenRecordSource.StringDomain, (uint)id)
            : null;
    }

    /// <summary>
    ///     A node's title: its first line as shown, else its name (SetCurrentNodeName), else its function.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The title.</returns>
    public string NodeTitle(VanBurenDialogueNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        foreach (var line in node.Lines)
        {
            if (line.StringId is { } id && VanBurenDialogueWords.Shown(Text(id)) is { Length: > 0 } text)
            {
                return text;
            }
        }

        return node.Label is { Length: > 0 } label ? label : node.Function;
    }
}

/// <summary>
///     The conversations of a Van Buren install as the Dialogue tab shows them (VB-SCRIPTS): a projection of the
///     type-300 scripts of <c>data\Scripts.grp</c> (<see cref="VanBurenDialogueScript" />, read from the code as
///     F3.exe runs it) onto the tab's own tree, with no parallel UI and no record made. Each conversation is a quest
///     node named by its resource.rht name, its editor id the <c>NAME.dlg</c> the game loads. Its speaker is the
///     templates whose EEOV names it (two templates name <c>00_Testocles</c>, one each <c>00 Corporal Armstrong</c>
///     and <c>00 Frank</c>), else the conversation's own name, which its picker row draws alone. Its listed topics:
///     the Start first (one row per way OnStartDialogue's link goes on, in code order, each a node to open or the
///     end), then each node function in number order but an <c>N1</c> no code calls (the editor's start node; the game
///     enters through its link). A node's rows are its lines, each behind its conditions, each offering every reply the
///     node registers. Outside every list: one REPLY topic per registered reply, the player's line; a click steps
///     straight into the node its link always opens, else its rows are the link's ways on. Conditions and actions
///     are the script's own functions, named (VanBurenDialogueWords), never evaluated. Every id is a view id
///     (<see cref="ClassicDialogueIds" />); every row and topic answers the panes through the classic seam
///     (<see cref="VanBurenDialogueLine" />, <see cref="VanBurenDialogueTopic" />). Built on the Dialogue tab's first
///     open. Van Buren has no voice for these lines: there is no speaker box.
/// </summary>
internal sealed class VanBurenDialogueView : IClassicDialogueView
{
    private readonly List<TopicDialogueNode> _replies;

    private VanBurenDialogueView(DialogueTreeResult tree, List<TopicDialogueNode> replies, FormIdResolver names,
        List<VanBurenDialogueConversation> conversations, VanBurenDialogueCounts counts)
    {
        Tree = tree;
        _replies = replies;
        Names = names;
        Conversations = conversations;
        Counts = counts;
    }

    /// <summary>The tree the tab reads: one quest node per conversation.</summary>
    public DialogueTreeResult Tree { get; }

    /// <summary>The topics outside every list: the reply topics, in build order.</summary>
    public IReadOnlyList<TopicDialogueNode> ExtraTopics => _replies;

    /// <summary>The names of the view ids: conversations (editor id <c>NAME.dlg</c>) and speakers.</summary>
    public FormIdResolver Names { get; }

    /// <summary>The conversations, in Scripts.grp order.</summary>
    public IReadOnlyList<VanBurenDialogueConversation> Conversations { get; }

    /// <summary>What the view holds.</summary>
    public VanBurenDialogueCounts Counts { get; }

    /// <summary>
    ///     None: a speaker's picker row draws its name alone, the templates' name or the conversation's own. Build 87's
    ///     second text only said where the name came from ("Named by template ...", "No template names this
    ///     conversation": 35 to 60 characters), wider than the row's 120 px detail, and it left the name no room (look
    ///     147's A1). The templates stay in a step's Details and in the speaker's editor id.
    /// </summary>
    /// <param name="speakerFormId">A speaker's view id.</param>
    /// <returns>Null.</returns>
    public string? SpeakerDetail(uint speakerFormId) => null;

    /// <summary>
    ///     Adds each reply topic by its own id, and the rows a reply holds of its own (its ways on) by theirs, so Back
    ///     and Forward restore them; an id the index holds is kept.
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
                if (row.Info.Classic is VanBurenDialogueLine line &&
                    line.Kind is not (VanBurenLineKind.Line or VanBurenLineKind.Empty))
                {
                    index.TryAdd(row.Info.FormId, topic);
                }
            }
        }
    }

    /// <summary>
    ///     Reads the view of the install <paramref name="path" /> belongs to (its root, F3.exe, English.stf or
    ///     resource.rht): every type-300 entry of <c>data\Scripts.grp</c> that resource.rht names and that parses, in
    ///     archive order; the speakers from the templates <paramref name="records" /> hold. A path in no Van Buren
    ///     install, or an install with no index or archive, gives an empty view. The Dialogue tab calls it off the UI
    ///     thread on its first populate.
    /// </summary>
    /// <param name="path">The install, or a file at its root.</param>
    /// <param name="records">The install's records (the templates' DialogueScript fields, the VSCR records).</param>
    /// <param name="strings">The catalog of the words.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The view.</returns>
    public static VanBurenDialogueView Read(string path, RecordCollection records, IStringCatalog strings,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(strings);
        var root = InstallRootOf(path);
        var sources = new List<VanBurenDialogueSource>();
        VanBurenStringTable? table = null;
        if (root is not null)
        {
            table = VanBurenRecordSource.ReadStringTable(root);
            var index = VanBurenRecordSource.ReadResourceIndex(root);
            var bytes = VanBurenRecordSource.ReadInstallFile(root, VanBurenRecordSource.ScriptArchivePath);
            if (index is not null && bytes is not null &&
                VanBurenGrpArchive.TryParse(bytes, VanBurenRecordSource.ScriptGroup + ".grp", out var archive, out _))
            {
                foreach (var entry in archive.Entries)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (index.Lookup(VanBurenRecordSource.ScriptGroup, entry.Index) is not
                        { TypeId: VanBurenRecordSource.DialogueScriptType, Name.Length: > 0 } named)
                    {
                        continue;
                    }

                    var payload = bytes.AsSpan((int)entry.Offset, entry.Size);
                    if (VanBurenSmallScript.TryParse(payload, named.Name, out var script, out _))
                    {
                        sources.Add(new VanBurenDialogueSource(named.Name, script));
                    }
                }
            }
        }

        return Build(sources, table, records, strings, cancellationToken);
    }

    /// <summary>The view of parsed type-300 scripts.</summary>
    /// <param name="sources">The scripts, in archive order.</param>
    /// <param name="table">English.stf, or null.</param>
    /// <param name="records">The install's records.</param>
    /// <param name="strings">The catalog of the words.</param>
    /// <param name="cancellationToken">Cancels the building.</param>
    /// <returns>The view.</returns>
    public static VanBurenDialogueView Build(IReadOnlyList<VanBurenDialogueSource> sources,
        VanBurenStringTable? table, RecordCollection records, IStringCatalog strings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(strings);
        var builder = new Builder(table, records, strings);
        foreach (var source in sources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            builder.Add(source);
        }

        return builder.View();
    }

    /// <summary>
    ///     The root of the Van Buren install <paramref name="path" /> belongs to: the folder itself when its markers
    ///     match, else the install the classic locator finds for a file in it; null in no Van Buren install.
    /// </summary>
    /// <param name="path">A directory or a file.</param>
    /// <returns>The root, or null.</returns>
    public static string? InstallRootOf(string path)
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

        return located is { } hit && hit.Profile.Game == BethesdaGame.VanBuren ? hit.Root : null;
    }

    /// <summary>Projects the conversations one by one, taking their ids in order.</summary>
    private sealed class Builder
    {
        private readonly ClassicDialogueIds _ids = new();
        private readonly VanBurenStringTable? _table;
        private readonly IStringCatalog _strings;
        private readonly Dictionary<string, List<VanBurenDialogueTemplate>> _templates =
            new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<uint> _scriptRecords = [];
        private readonly Dictionary<uint, QuestDialogueNode> _quests = [];
        private readonly List<TopicDialogueNode> _replies = [];
        private readonly List<VanBurenDialogueConversation> _conversations = [];
        private readonly Dictionary<uint, string> _editorIds = [];
        private readonly Dictionary<uint, string> _displayNames = [];
        private int _nodes;
        private int _lines;
        private int _rows;

        public Builder(VanBurenStringTable? table, RecordCollection records, IStringCatalog strings)
        {
            _table = table;
            _strings = strings;
            foreach (var record in records.GenericRecords)
            {
                if (string.Equals(record.RecordType, VanBurenRecordSource.ScriptRecordType, StringComparison.Ordinal))
                {
                    _scriptRecords.Add(record.FormId);
                    continue;
                }

                if (!record.Fields.TryGetValue(VanBurenRecordSource.DialogueScriptField, out var value) ||
                    value is not string { Length: > 0 } dialogue)
                {
                    continue;
                }

                if (!_templates.TryGetValue(dialogue, out var list))
                {
                    list = [];
                    _templates[dialogue] = list;
                }

                var editorId = record.EditorId ?? string.Empty;
                list.Add(new VanBurenDialogueTemplate(record.FormId, editorId,
                    record.FullName is { Length: > 0 } fullName ? fullName : editorId));
            }
        }

        public void Add(VanBurenDialogueSource source)
        {
            var dialogue = VanBurenDialogueScript.Read(source.Script);
            if (dialogue.Nodes.Count == 0 && dialogue.Start.Count == 0)
            {
                return;
            }

            var key = VanBurenRecordSource.ScriptKey(source.Name, VanBurenRecordSource.DialogueScriptType);
            var recordFormId = VanBurenRecordSource.ScriptFormId(key);
            var templates = _templates.TryGetValue(source.Name, out var found) ? found : [];
            var conversation = new VanBurenDialogueConversation
            {
                Name = source.Name,
                Key = key,
                Dialogue = dialogue,
                QuestFormId = _ids.Next(),
                SpeakerFormId = _ids.Next(),
                RecordFormId = _scriptRecords.Contains(recordFormId) ? recordFormId : null,
                Templates = templates,
                Table = _table,
                Strings = _strings
            };
            _conversations.Add(conversation);
            Name(conversation);

            var startTopicId = _ids.Next();
            var nodes = new List<(VanBurenDialogueNode Node, TopicDialogueNode Topic)>();
            var nodeTopics = new Dictionary<int, TopicDialogueNode>();
            foreach (var node in dialogue.Nodes)
            {
                // N1 is the editor's start node: no code calls it (36 of 36), the game enters through its link.
                if (node.Number == 1 && !dialogue.IsCalled(1))
                {
                    continue;
                }

                var title = conversation.NodeTitle(node);
                var topicFormId = _ids.Next();
                var topic = new TopicDialogueNode
                {
                    Topic = new DialogTopicRecord
                    {
                        FormId = topicFormId,
                        EditorId = node.Function,
                        FullName = title,
                        QuestFormId = conversation.QuestFormId,
                        Classic = new VanBurenDialogueTopic
                        {
                            Kind = VanBurenTopicKind.Node,
                            Order = nodes.Count + 2,
                            Conversation = conversation,
                            Node = node
                        }
                    },
                    TopicFormId = topicFormId,
                    TopicName = title,
                    InfoChain = []
                };
                nodeTopics.TryAdd(node.Number, topic);
                nodes.Add((node, topic));
            }

            // Each node's rows: its lines (or one row saying it has none), the speaker the conversation's.
            foreach (var (node, topic) in nodes)
            {
                for (var i = 0; i < node.Lines.Count; i++)
                {
                    var line = node.Lines[i];
                    var text = line.StringId is { } id ? VanBurenDialogueWords.Shown(conversation.Text(id)) : null;
                    topic.InfoChain.Add(Row(topic.TopicFormId, conversation, conversation.SpeakerFormId, text,
                        new VanBurenDialogueLine
                        {
                            Kind = VanBurenLineKind.Line,
                            Conversation = conversation,
                            Node = node,
                            Event = line,
                            Place = i + 1
                        }));
                    _lines++;
                }

                if (node.Lines.Count == 0)
                {
                    topic.InfoChain.Add(Row(topic.TopicFormId, conversation, conversation.SpeakerFormId, null,
                        new VanBurenDialogueLine
                        {
                            Kind = VanBurenLineKind.Empty,
                            Conversation = conversation,
                            Node = node
                        }));
                }
            }

            // One reply topic per registered reply, the button of every row of its node.
            foreach (var (node, topic) in nodes)
            {
                foreach (var reply in node.Replies)
                {
                    var replyTopic = Reply(conversation, node, reply, nodeTopics);
                    _replies.Add(replyTopic);
                    foreach (var row in topic.InfoChain)
                    {
                        row.ChoiceTopics.Add(replyTopic);
                    }
                }
            }

            var startTitle = _strings.GetString("Dialogue_VanBuren_Topic_Start");
            var start = new TopicDialogueNode
            {
                Topic = new DialogTopicRecord
                {
                    FormId = startTopicId,
                    EditorId = dialogue.StartCalls.Count > 0
                        ? dialogue.StartCalls[0]
                        : VanBurenDialogueScript.StartFunction,
                    FullName = startTitle,
                    QuestFormId = conversation.QuestFormId,
                    Classic = new VanBurenDialogueTopic
                    {
                        Kind = VanBurenTopicKind.Start,
                        Order = 1,
                        Conversation = conversation
                    }
                },
                TopicFormId = startTopicId,
                TopicName = startTitle,
                InfoChain = Ways(conversation, startTopicId, dialogue.Start, nodeTopics)
            };

            _nodes += nodes.Count;
            _quests[conversation.QuestFormId] = new QuestDialogueNode
            {
                QuestFormId = conversation.QuestFormId,
                QuestName = conversation.Name,
                Topics = [start, .. nodes.Select(static pair => pair.Topic)]
            };
        }

        public VanBurenDialogueView View()
        {
            var tree = new DialogueTreeResult
            {
                QuestTrees = _quests,
                OrphanTopics = []
            };
            var counts = new VanBurenDialogueCounts(_conversations.Count, _nodes, _lines, _replies.Count, _rows);
            VanBurenSpeakerNames.DropStoredNumbers(
                _conversations.Select(static conversation => conversation.SpeakerFormId), _displayNames);
            return new VanBurenDialogueView(tree, _replies, new FormIdResolver(_editorIds, _displayNames),
                _conversations, counts);
        }

        /// <summary>
        ///     The names of a conversation's quest node and speaker: the speaker's are its templates' names and editor
        ///     ids, else the conversation's own name.
        /// </summary>
        private void Name(VanBurenDialogueConversation conversation)
        {
            _editorIds[conversation.QuestFormId] = conversation.Key;
            _displayNames[conversation.QuestFormId] = conversation.Name;
            var speaker = conversation.SpeakerFormId;
            var templates = conversation.Templates;
            if (templates.Count == 0)
            {
                _editorIds[speaker] = conversation.Name;
                _displayNames[speaker] = conversation.Name;
                return;
            }

            _editorIds[speaker] = string.Join(", ", templates.Select(static template => template.EditorId));
            _displayNames[speaker] = string.Join(", ",
                templates.Select(static template => template.Name).Distinct(StringComparer.Ordinal));
        }

        /// <summary>
        ///     A reply topic: its text the player's line; its rows the node its link always opens (that node's own
        ///     rows), else the link's ways on.
        /// </summary>
        private TopicDialogueNode Reply(VanBurenDialogueConversation conversation, VanBurenDialogueNode node,
            VanBurenDialogueReply reply, Dictionary<int, TopicDialogueNode> nodeTopics)
        {
            var id = _ids.Next();
            var registration = reply.Registration;
            var text = registration.StringId is { } stringId
                ? VanBurenDialogueWords.Shown(conversation.Text(stringId))
                : null;
            var title = text is { Length: > 0 }
                ? text
                : _strings.Format("Dialogue_VanBuren_Reply_NoText",
                    (registration.ReplyNumber ?? 0).ToString(_strings.Culture));
            var chain = reply.Link.DirectNode is { } target && nodeTopics.TryGetValue(target, out var opened)
                ? opened.InfoChain
                : Ways(conversation, id, [reply.Link], nodeTopics);
            return new TopicDialogueNode
            {
                Topic = new DialogTopicRecord
                {
                    FormId = id,
                    EditorId = reply.Link.Function.Length > 0 ? reply.Link.Function : node.ReplyFunction,
                    FullName = title,
                    QuestFormId = conversation.QuestFormId,
                    Classic = new VanBurenDialogueTopic
                    {
                        Kind = VanBurenTopicKind.Reply,
                        Conversation = conversation,
                        Node = node,
                        Reply = reply
                    }
                },
                TopicFormId = id,
                TopicName = title,
                InfoChain = chain
            };
        }

        /// <summary>
        ///     The rows of a start or a reply's link: one per way on, in code order, a node's row offering that node;
        ///     one row saying it leads nowhere when there is no way on.
        /// </summary>
        private List<InfoDialogueNode> Ways(VanBurenDialogueConversation conversation, uint topicFormId,
            IReadOnlyList<VanBurenDialogueLink> links, Dictionary<int, TopicDialogueNode> nodeTopics)
        {
            var rows = new List<InfoDialogueNode>();
            foreach (var link in links)
            {
                foreach (var way in link.Alternatives)
                {
                    var target = way.Node is { } number ? conversation.Dialogue.NodeNumbered(number) : null;
                    var kind = way.Kind == VanBurenDialogueEventKind.End ? VanBurenLineKind.End : VanBurenLineKind.Link;
                    var row = Row(topicFormId, conversation, null, null, new VanBurenDialogueLine
                    {
                        Kind = kind,
                        Conversation = conversation,
                        Node = target,
                        Event = way,
                        Link = link,
                        Place = rows.Count + 1
                    });
                    if (way.Node is { } opened && nodeTopics.TryGetValue(opened, out var topic))
                    {
                        row.ChoiceTopics.Add(topic);
                    }

                    rows.Add(row);
                }

                if (link.Alternatives.Count == 0)
                {
                    rows.Add(Row(topicFormId, conversation, null, null, new VanBurenDialogueLine
                    {
                        Kind = VanBurenLineKind.Missing,
                        Conversation = conversation,
                        Link = link,
                        Place = rows.Count + 1
                    }));
                }
            }

            if (links.Count == 0)
            {
                rows.Add(Row(topicFormId, conversation, null, null, new VanBurenDialogueLine
                {
                    Kind = VanBurenLineKind.Missing,
                    Conversation = conversation
                }));
            }

            return rows;
        }

        private InfoDialogueNode Row(uint topicFormId, VanBurenDialogueConversation conversation, uint? speaker,
            string? text, VanBurenDialogueLine line)
        {
            _rows++;
            List<DialogueResponse> responses = [];
            if (text is { Length: > 0 })
            {
                responses.Add(new DialogueResponse
                {
                    Text = text,
                    ResponseNumber = 1
                });
            }

            return new InfoDialogueNode
            {
                Info = new DialogueRecord
                {
                    FormId = _ids.Next(),
                    TopicFormId = topicFormId,
                    QuestFormId = conversation.QuestFormId,
                    SpeakerFormId = speaker,
                    Responses = responses,
                    Classic = line
                }
            };
        }
    }
}
