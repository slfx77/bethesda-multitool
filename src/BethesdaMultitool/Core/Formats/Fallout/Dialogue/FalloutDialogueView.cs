using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     The conversations of a Fallout (1997) or Fallout 2 (1998) install as the Dialogue tab shows them
///     (F12-DIALOGUE-GUI sections 3 and 4): a projection of <see cref="FalloutConversationReader" />'s model onto the
///     tab's own tree, with no parallel UI. Each script with a reached conversation is a quest node, named by its
///     SCRIPTS.LST comment (its stem as the editor ID; "(not in SCRIPTS.LST)" for an unlisted one). Its picker topics
///     are its STEPS, each Start then the nodes in procedure order, each titled by its first row. A step's rows are the
///     topic's responses, numbered by moment ("1b"); a row of a listed script carries the script's speaker, every row,
///     so the speaker filter keeps the floats over the player and the "No reply follows." rows. Outside every list: the
///     Choice steps, one OPTION topic per option call (procedure, offset), shared by every row it is offered under and
///     holding its target step's own row list, never keyed by its target (two options of one row with one target stay
///     two buttons), and one CANDIDATE topic per run-time call row and candidate. Every id is a view id
///     (<see cref="FalloutDialogueIds" />); no record is made, and no record id is taken. Built on the Dialogue tab's
///     first open, never when the install loads (the carrier index is not on the load path).
///     <para>
///         Two cost rules, neither of which changes the view: each script is read without the stack walk, whose
///         conditions and leaked results nothing here reads; and a script holding no reply, message or option
///         instruction is not given to the conversation reader (<see cref="Skipped" />), since no step can come of it.
///         The CLI's <c>dialogue tree</c> and <c>dialogue stats</c> keep their own loop and take neither.
///     </para>
/// </summary>
internal sealed class FalloutDialogueView
{
    private readonly IReadOnlyList<TopicDialogueNode> _choiceSteps;
    private readonly Dictionary<uint, string> _speakerDetails;

    private FalloutDialogueView(
        DialogueTreeResult tree, IReadOnlyList<TopicDialogueNode> choiceSteps,
        IReadOnlyList<TopicDialogueNode> choices, FormIdResolver names, Dictionary<uint, string> speakerDetails,
        IReadOnlyList<FalloutDialogueScript> scripts, FalloutDialogueCounts counts, int skipped)
    {
        Tree = tree;
        _choiceSteps = choiceSteps;
        ExtraTopics = [.. choiceSteps, .. choices];
        Names = names;
        _speakerDetails = speakerDetails;
        Scripts = scripts;
        Counts = counts;
        Skipped = skipped;
    }

    /// <summary>The tree the tab reads: one quest node per script, its picker steps in their order.</summary>
    public DialogueTreeResult Tree { get; }

    /// <summary>The topics outside every list: the Choice steps, then the option and the candidate topics.</summary>
    public IReadOnlyList<TopicDialogueNode> ExtraTopics { get; }

    /// <summary>The names of the view ids: each script's (its comment; its stem as editor ID) and speaker's.</summary>
    public FormIdResolver Names { get; }

    /// <summary>The scripts with a reached conversation, in the install's script order.</summary>
    public IReadOnlyList<FalloutDialogueScript> Scripts { get; }

    /// <summary>What the view holds.</summary>
    public FalloutDialogueCounts Counts { get; }

    /// <summary>
    ///     How many scripts were read but never given to the conversation reader: they hold no gsay_reply,
    ///     gsay_message, gsay_option or giq_option instruction, so none can have a step. A cost figure, outside
    ///     <see cref="Counts" />: the view is the same as if each had been read.
    /// </summary>
    public int Skipped { get; }

    /// <summary>
    ///     The second text of a speaker's picker row: its script's SCRIPTS.LST comment, which tells apart the scripts
    ///     whose speakers share a label (126 of 273 and 218 of 381 listed scripts on the CDs); null for none.
    /// </summary>
    /// <param name="speakerFormId">A speaker's view id.</param>
    /// <returns>The comment, or null.</returns>
    public string? SpeakerDetail(uint speakerFormId)
    {
        return _speakerDetails.GetValueOrDefault(speakerFormId);
    }

    /// <summary>
    ///     Adds the topics outside every list to the tab's dialogue index, as Morrowind's Choice steps are: each Choice
    ///     step and its rows, then each option and candidate topic by its own id. An id the index holds is kept.
    /// </summary>
    /// <param name="index">The index of topic and row ids to their topics.</param>
    public void AddTo(Dictionary<uint, TopicDialogueNode> index)
    {
        ArgumentNullException.ThrowIfNull(index);
        foreach (var step in _choiceSteps)
        {
            index.TryAdd(step.TopicFormId, step);
            foreach (var row in step.InfoChain)
            {
                index.TryAdd(row.Info.FormId, step);
            }
        }

        foreach (var topic in ExtraTopics)
        {
            index.TryAdd(topic.TopicFormId, topic);
        }
    }

    /// <summary>
    ///     Reads an install's view: its carrier index (every prototype and map), then every script. The Dialogue tab
    ///     calls it off the UI thread on its first populate.
    /// </summary>
    /// <param name="game">Fallout1 or Fallout2.</param>
    /// <param name="root">The install root.</param>
    /// <param name="strings">The catalog of the words.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The view.</returns>
    public static FalloutDialogueView Read(
        BethesdaGame game, string root, IStringCatalog strings, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentNullException.ThrowIfNull(strings);
        var carriers = FalloutCarrierIndex.Build(game, root, cancellationToken);
        using var install = FalloutScriptInstall.Open(game, root);
        return Build(install, carriers, strings, cancellationToken);
    }

    /// <summary>The view of an install, with its carrier index or without one (no carriers, labels by name).</summary>
    /// <param name="install">The install.</param>
    /// <param name="carriers">The carrier index, or null.</param>
    /// <param name="strings">The catalog of the words.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The view.</returns>
    public static FalloutDialogueView Build(
        FalloutScriptInstall install, FalloutCarrierIndex? carriers, IStringCatalog strings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(strings);
        Func<IReadOnlyList<int>, IReadOnlyList<FalloutCarrier>>? carriersOf = null;
        if (carriers is not null)
        {
            carriersOf = carriers.CarriersOf;
        }

        return Build(install, FalloutConversationContext.Of(install, carriers, strings), carriersOf,
            cancellationToken);
    }

    /// <summary>
    ///     The view of an install's scripts in a given context, the carriers of a script given by
    ///     <paramref name="carriersOf" /> (its 0-based SCRIPTS.LST lines; prototypes first), or none.
    /// </summary>
    /// <param name="install">The install.</param>
    /// <param name="context">What the reader knows of the install, the words' catalog included.</param>
    /// <param name="carriersOf">The carriers of a script's lines, or null.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The view.</returns>
    public static FalloutDialogueView Build(
        FalloutScriptInstall install, FalloutConversationContext context,
        Func<IReadOnlyList<int>, IReadOnlyList<FalloutCarrier>>? carriersOf, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(context);
        var builder = new Builder(context.Strings, install.List, carriersOf);
        foreach (var source in install.ListScripts(cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!install.TryReadScript(source, out var file, out _, walkStacks: false))
            {
                builder.Unread++;
                continue;
            }

            if (!MayConverse(file))
            {
                builder.Skipped++;
                continue;
            }

            var conversation = FalloutConversationReader.Read(file, source.Stem, context);
            if (conversation.HasConversation)
            {
                builder.Add(conversation);
            }
        }

        return builder.View();
    }

    /// <summary>
    ///     Whether a script holds a gsay_reply (0x811E), gsay_message (0x8120), gsay_option (0x811F) or giq_option
    ///     (0x8121) instruction: the same four functions in both games' tables. A conversation needs a Line or an
    ///     Option event (<see cref="FalloutConversation.HasConversation" />); only an opcode statement of one of these
    ///     values makes one (<see cref="FalloutScriptEvents" />), and a statement's value is the value of the
    ///     instruction that completes it, one of <see cref="FalloutScriptFile.Instructions" />. Without one, the
    ///     reader's conversation has no step and the view drops it. The init code is scanned too: a false positive
    ///     only means the script is read as before.
    /// </summary>
    /// <param name="file">The script.</param>
    /// <returns>True when the conversation reader may find a step in it; false when it cannot.</returns>
    private static bool MayConverse(FalloutScriptFile file)
    {
        var instructions = file.Instructions;
        for (var i = 0; i < instructions.Count; i++)
        {
            if (instructions[i].Value is FalloutScriptEvents.ReplyValue or FalloutScriptEvents.MessageValue
                or FalloutScriptEvents.OptionValue or FalloutScriptEvents.IntelligenceOptionValue)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Projects the scripts one by one, taking their ids in order.</summary>
    private sealed class Builder(
        IStringCatalog strings, FalloutScriptList? list,
        Func<IReadOnlyList<int>, IReadOnlyList<FalloutCarrier>>? carriersOf)
    {
        private readonly FalloutDialogueIds _ids = new();
        private readonly Dictionary<uint, QuestDialogueNode> _quests = [];
        private readonly List<TopicDialogueNode> _choiceSteps = [];
        private readonly List<TopicDialogueNode> _choices = [];
        private readonly Dictionary<uint, string> _editorIds = [];
        private readonly Dictionary<uint, string> _displayNames = [];
        private readonly Dictionary<uint, string> _speakerDetails = [];
        private readonly List<FalloutDialogueScript> _scripts = [];
        private int _listed;
        private int _steps;
        private int _options;
        private int _candidates;
        private int _rows;

        public int Unread { get; set; }

        public int Skipped { get; set; }

        public void Add(FalloutConversation conversation)
        {
            var script = Script(conversation);
            _scripts.Add(script);
            var all = conversation.Steps.Concat(conversation.ChoiceSteps).ToList();
            var stepIds = all.Select(_ => _ids.Next()).ToList();
            var topics = new List<TopicDialogueNode>(all.Count);
            var byProcedure = new Dictionary<int, TopicDialogueNode>();
            for (var i = 0; i < all.Count; i++)
            {
                var step = all[i];
                var chain = new List<InfoDialogueNode>(step.Rows.Count);
                foreach (var row in step.Rows)
                {
                    chain.Add(new InfoDialogueNode
                    {
                        Info = Record(_ids.Next(), stepIds[i], script, new FalloutLineDetail
                        {
                            Script = script,
                            Step = step,
                            Row = row
                        })
                    });
                }

                var title = FalloutDialoguePane.StepTitle(step, strings);
                var topic = new TopicDialogueNode
                {
                    Topic = new DialogTopicRecord
                    {
                        FormId = stepIds[i],
                        EditorId = step.Name,
                        FullName = title,
                        QuestFormId = script.QuestFormId,
                        Fallout = new FalloutTopicDetail
                        {
                            Kind = KindOf(step.Kind),
                            Order = i,
                            Script = script,
                            Step = step
                        }
                    },
                    TopicFormId = stepIds[i],
                    TopicName = title,
                    InfoChain = chain
                };
                topics.Add(topic);
                byProcedure.TryAdd(step.Procedure, topic);
                _rows += chain.Count;
            }

            AddOptions(script, topics, byProcedure);
            AddCandidates(script, topics, byProcedure);
            var picker = topics.Take(conversation.Steps.Count).ToList();
            _choiceSteps.AddRange(topics.Skip(conversation.Steps.Count));
            _steps += picker.Count;
            _quests[script.QuestFormId] = new QuestDialogueNode
            {
                QuestFormId = script.QuestFormId,
                QuestName = script.DisplayName,
                Topics = picker
            };
        }

        public FalloutDialogueView View()
        {
            var tree = new DialogueTreeResult
            {
                QuestTrees = _quests,
                OrphanTopics = []
            };
            var counts = new FalloutDialogueCounts(_scripts.Count, _listed, _scripts.Count - _listed, Unread, _steps,
                _choiceSteps.Count, _options, _candidates, _rows);
            return new FalloutDialogueView(tree, _choiceSteps, _choices, new FormIdResolver(_editorIds, _displayNames),
                _speakerDetails, _scripts, counts, Skipped);
        }

        private FalloutDialogueScript Script(FalloutConversation conversation)
        {
            var questFormId = _ids.Next();
            uint? speakerFormId = conversation.Listed ? _ids.Next() : null;
            var lines = conversation.ListNumbers.Select(number => number - 1).ToList();
            IReadOnlyList<FalloutCarrier> carriers = conversation.Listed && carriersOf is not null
                ? carriersOf(lines)
                : [];
            var label = carriers.FirstOrDefault(carrier => carrier.Name is not null)?.Name ?? conversation.Name;
            var name = conversation.Comment.Length > 0 ? conversation.Comment : conversation.Name;
            if (!conversation.Listed)
            {
                name = FalloutDialoguePane.UnlistedName(conversation.Stem, strings);
            }

            _editorIds[questFormId] = conversation.Listed ? conversation.Name : conversation.Stem;
            _displayNames[questFormId] = name;
            if (speakerFormId is { } speaker)
            {
                _listed++;
                _editorIds[speaker] = conversation.Name;
                _displayNames[speaker] = label;
                if (conversation.Comment.Length > 0)
                {
                    _speakerDetails[speaker] = conversation.Comment;
                }
            }

            Func<int, string?> files = static _ => null;
            if (conversation.Listed && list is not null)
            {
                files = list.MessageFileFor;
            }

            return new FalloutDialogueScript
            {
                Conversation = conversation,
                QuestFormId = questFormId,
                SpeakerFormId = speakerFormId,
                Label = label,
                DisplayName = name,
                Carriers = carriers,
                MessageFileOf = files,
                Strings = strings
            };
        }

        /// <summary>
        ///     One option topic per option call (procedure, offset), in that order, attached to every row that offers
        ///     it, each row once; its rows are its target step's own list (the same object).
        /// </summary>
        private void AddOptions(
            FalloutDialogueScript script, List<TopicDialogueNode> steps,
            Dictionary<int, TopicDialogueNode> byProcedure)
        {
            var first = new Dictionary<(int Procedure, int Offset), FalloutStepOption>();
            foreach (var row in steps.SelectMany(step => step.InfoChain))
            {
                foreach (var option in row.Info.Fallout!.Row.Options)
                {
                    first.TryAdd((option.Procedure, option.Offset), option);
                }
            }

            var topics = new Dictionary<(int Procedure, int Offset), TopicDialogueNode>();
            foreach (var (key, option) in first.OrderBy(pair => pair.Key.Procedure).ThenBy(pair => pair.Key.Offset))
            {
                var id = _ids.Next();
                var target = option.Target is { } procedure ? byProcedure.GetValueOrDefault(procedure) : null;
                var text = FalloutDialoguePane.Text(option.Message) ?? option.Message.Words;
                var topic = new TopicDialogueNode
                {
                    Topic = new DialogTopicRecord
                    {
                        FormId = id,
                        EditorId = option.TargetName,
                        FullName = text,
                        QuestFormId = script.QuestFormId,
                        Fallout = new FalloutTopicDetail
                        {
                            Kind = FalloutTopicKind.Option,
                            Script = script,
                            Step = target?.Topic?.Fallout?.Step,
                            Option = option
                        }
                    },
                    TopicFormId = id,
                    TopicName = text,
                    InfoChain = target?.InfoChain ?? []
                };
                topics[key] = topic;
                _choices.Add(topic);
            }

            foreach (var row in steps.SelectMany(step => step.InfoChain))
            {
                foreach (var option in row.Info.Fallout!.Row.Options)
                {
                    AddChoice(row, topics[(option.Procedure, option.Offset)]);
                }
            }

            _options += topics.Count;
        }

        /// <summary>
        ///     One candidate topic per run-time call row and candidate, in row and candidate order, attached to its
        ///     row; its rows are the candidate's step's own list.
        /// </summary>
        private void AddCandidates(
            FalloutDialogueScript script, List<TopicDialogueNode> steps,
            Dictionary<int, TopicDialogueNode> byProcedure)
        {
            foreach (var row in steps.SelectMany(step => step.InfoChain))
            {
                var detail = row.Info.Fallout!.Row;
                if (detail.Kind != FalloutStepRowKind.RunTimeCall)
                {
                    continue;
                }

                for (var i = 0; i < detail.Candidates.Count; i++)
                {
                    var id = _ids.Next();
                    var name = i < detail.CandidateNames.Count ? detail.CandidateNames[i] : "?";
                    var target = byProcedure.GetValueOrDefault(detail.Candidates[i]);
                    var topic = new TopicDialogueNode
                    {
                        Topic = new DialogTopicRecord
                        {
                            FormId = id,
                            EditorId = name,
                            FullName = name,
                            QuestFormId = script.QuestFormId,
                            Fallout = new FalloutTopicDetail
                            {
                                Kind = FalloutTopicKind.Candidate,
                                Script = script,
                                Step = target?.Topic?.Fallout?.Step,
                                RunTimeCall = detail,
                                CandidateName = name
                            }
                        },
                        TopicFormId = id,
                        TopicName = target?.TopicName ?? name,
                        InfoChain = target?.InfoChain ?? []
                    };
                    _choices.Add(topic);
                    AddChoice(row, topic);
                    _candidates++;
                }
            }
        }

        private static void AddChoice(InfoDialogueNode row, TopicDialogueNode topic)
        {
            if (!row.ChoiceTopics.Exists(existing => ReferenceEquals(existing, topic)))
            {
                row.ChoiceTopics.Add(topic);
            }
        }

        private static DialogueRecord Record(uint formId, uint stepFormId, FalloutDialogueScript script,
            FalloutLineDetail line)
        {
            List<DialogueResponse> responses = [];
            if (FalloutDialoguePane.RowText(line.Row) is { } text)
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
                TopicFormId = stepFormId,
                QuestFormId = script.QuestFormId,
                SpeakerFormId = script.SpeakerFormId,
                Responses = responses,
                Fallout = line
            };
        }

        private static FalloutTopicKind KindOf(FalloutStepKind kind)
        {
            return kind switch
            {
                FalloutStepKind.Start => FalloutTopicKind.Start,
                FalloutStepKind.Node => FalloutTopicKind.Node,
                _ => FalloutTopicKind.Choice
            };
        }
    }
}
