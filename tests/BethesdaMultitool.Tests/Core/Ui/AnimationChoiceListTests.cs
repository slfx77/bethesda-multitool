using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     The rows of the scene viewer's Animation box (AnimationChoiceList): every animation once, and picking one
///     changes no row. Seen in the Actors preview on a New Vegas actor: after "Aim (1gtaim.kf)" was picked the box
///     read "Aim" and listed both "Aim" and "Aim (1gtaim.kf)", the bound clip in front and its catalog choice.
///     Every expected label and index here is written out by hand.
/// </summary>
public sealed class AnimationChoiceListTests
{
    private static readonly string[] Catalog =
    [
        "Aim (1gtaim.kf)",
        "AttackThrow (1gtattackthrow.kf)",
        "Aim (2haaim.kf)"
    ];

    /// <summary>
    ///     The rows over <see cref="Catalog" /> with the authored "Idle" clip in front: the same four before and
    ///     after a catalog choice is bound.
    /// </summary>
    private static readonly string[] IdleThenCatalog =
    [
        "Idle",
        "Aim (1gtaim.kf)",
        "AttackThrow (1gtattackthrow.kf)",
        "Aim (2haaim.kf)"
    ];

    private static readonly string[] UnlistedClipRows =
    [
        "Idle",
        "Wave",
        "Aim (1gtaim.kf)",
        "AttackThrow (1gtattackthrow.kf)",
        "Aim (2haaim.kf)"
    ];

    private static readonly string[] TwoAimFilesRows = ["Idle", "Aim (1gtaim.kf)", "Aim (2haaim.kf)"];
    private static readonly string[] SharedClipRows = ["Idle", "Aim (1gtaim.kf)", "Aim (copy.kf)"];

    private static readonly string[] AllPartsRows =
    [
        "Idle",
        "Wave",
        "Aim (1gtaim.kf)",
        "AttackThrow (1gtattackthrow.kf)",
        "Aim (2haaim.kf)",
        "mt_idle",
        "mt_runforward"
    ];

    private static readonly string[] ProjectOnlyRows = ["mt_idle", "mt_runforward"];
    private static readonly string[] LoadedProjectRows = ["Loaded clip", "mt_idle", "mt_runforward"];
    private static readonly string[] CopiedRows = ["Idle", "Aim (1gtaim.kf)", "mt_idle"];

    private static readonly AnimationChoiceTarget Nothing = new(AnimationChoiceKind.None, -1);

    /// <summary>With nothing bound the session's clips come first, then the catalog choices in catalog order.</summary>
    [Fact]
    public void Nothing_bound_lists_the_session_clips_then_the_catalog()
    {
        var list = new AnimationChoiceList(["Idle"], Catalog, [null, null, null], []);

        Assert.Equal(IdleThenCatalog, list.Labels);
        Assert.Equal(0, list.IndexOfSessionClip(0));
        Assert.Equal(Session(0), list.TargetAt(0));
        Assert.Equal(Choice(0), list.TargetAt(1));
        Assert.Equal(Choice(1), list.TargetAt(2));
        Assert.Equal(Choice(2), list.TargetAt(3));
    }

    /// <summary>
    ///     The case seen: "Aim (1gtaim.kf)" is picked and becomes session clip 1, named "Aim". The rows are the four
    ///     they were, and the selected clip's row is the catalog row that was picked, which stays a catalog choice.
    ///     Near miss: the bound clip listed in front as well, five rows ("Idle", "Aim", "Aim (1gtaim.kf)", ...) with
    ///     row 1 being session clip 1.
    /// </summary>
    [Fact]
    public void Binding_a_catalog_choice_changes_no_row()
    {
        var list = new AnimationChoiceList(["Idle", "Aim"], Catalog, [1, null, null], []);

        Assert.Equal(IdleThenCatalog, list.Labels);
        Assert.Equal(0, list.IndexOfSessionClip(0));
        Assert.Equal(1, list.IndexOfSessionClip(1));
        Assert.Equal(Session(0), list.TargetAt(0));
        Assert.Equal(Choice(0), list.TargetAt(1));
    }

    /// <summary>
    ///     The last catalog choice is picked instead: the same four rows, and session clip 1 is shown by row 3.
    ///     Near miss: the session's clip index used as the row, which selects "Aim (1gtaim.kf)" for the clip of
    ///     "Aim (2haaim.kf)".
    /// </summary>
    [Fact]
    public void A_bound_clip_is_shown_by_the_row_of_its_own_choice()
    {
        var list = new AnimationChoiceList(["Idle", "Aim"], Catalog, [null, null, 1], []);

        Assert.Equal(IdleThenCatalog, list.Labels);
        Assert.Equal(3, list.IndexOfSessionClip(1));
        Assert.Equal(Choice(0), list.TargetAt(1));
        Assert.Equal(Choice(2), list.TargetAt(3));
    }

    /// <summary>
    ///     A clip no catalog choice was bound to ("Wave", session clip 2: an external file, or a clip of a bound
    ///     file whose name the catalog did not list) stays in front under its own name, after "Idle". The clips in
    ///     front are then not numbered like their rows: row 1 is session clip 2. Near miss: the row used as the
    ///     clip index, which plays "Aim" for "Wave".
    /// </summary>
    [Fact]
    public void A_session_clip_no_catalog_choice_shows_stays_in_front()
    {
        var list = new AnimationChoiceList(["Idle", "Aim", "Wave"], Catalog, [1, null, null], []);

        Assert.Equal(UnlistedClipRows, list.Labels);
        Assert.Equal(0, list.IndexOfSessionClip(0));
        Assert.Equal(2, list.IndexOfSessionClip(1));
        Assert.Equal(1, list.IndexOfSessionClip(2));
        Assert.Equal(Session(0), list.TargetAt(0));
        Assert.Equal(Session(2), list.TargetAt(1));
        Assert.Equal(Choice(0), list.TargetAt(2));
        Assert.Equal(Choice(1), list.TargetAt(3));
        Assert.Equal(Choice(2), list.TargetAt(4));
    }

    /// <summary>
    ///     Two files hold a sequence named "Aim" and both are bound: "Aim (2haaim.kf)" first (session clip 1, "Aim"),
    ///     then "Aim (1gtaim.kf)" (session clip 2, which the viewer names "Aim (2)"). Each clip is shown by its own
    ///     file's row. Near miss: clips matched to rows by name, which gives both to the first "Aim".
    /// </summary>
    [Fact]
    public void Two_files_with_one_sequence_name_each_show_their_own_clip()
    {
        var list = new AnimationChoiceList(["Idle", "Aim", "Aim (2)"], ["Aim (1gtaim.kf)", "Aim (2haaim.kf)"],
            [2, 1], []);

        Assert.Equal(TwoAimFilesRows, list.Labels);
        Assert.Equal(0, list.IndexOfSessionClip(0));
        Assert.Equal(2, list.IndexOfSessionClip(1));
        Assert.Equal(1, list.IndexOfSessionClip(2));
        Assert.Equal(Choice(0), list.TargetAt(1));
        Assert.Equal(Choice(1), list.TargetAt(2));
    }

    /// <summary>
    ///     All three parts: two clips in front ("Idle" and the unlisted "Wave", session clips 0 and 2), the three
    ///     catalog choices (the first two bound to session clips 1 and 3), then the two project clips.
    /// </summary>
    [Fact]
    public void Project_clips_follow_the_catalog()
    {
        var list = new AnimationChoiceList(["Idle", "Aim", "Wave", "AttackThrow"], Catalog, [1, 3, null],
            ["mt_idle", "mt_runforward"]);

        Assert.Equal(AllPartsRows, list.Labels);
        Assert.Equal(0, list.IndexOfSessionClip(0));
        Assert.Equal(2, list.IndexOfSessionClip(1));
        Assert.Equal(1, list.IndexOfSessionClip(2));
        Assert.Equal(3, list.IndexOfSessionClip(3));
        Assert.Equal(Session(0), list.TargetAt(0));
        Assert.Equal(Session(2), list.TargetAt(1));
        Assert.Equal(Choice(0), list.TargetAt(2));
        Assert.Equal(Choice(1), list.TargetAt(3));
        Assert.Equal(Choice(2), list.TargetAt(4));
        Assert.Equal(Project(0), list.TargetAt(5));
        Assert.Equal(Project(1), list.TargetAt(6));
        Assert.Equal(Nothing, list.TargetAt(7));
    }

    /// <summary>
    ///     An actor with project clips and no catalog (Skyrim) keeps the rows it had: the session's clips, then the
    ///     project clips, with and without a loaded clip.
    /// </summary>
    [Fact]
    public void Without_a_catalog_the_project_clips_follow_the_session_clips()
    {
        var before = new AnimationChoiceList([], [], [], ["mt_idle", "mt_runforward"]);

        Assert.Equal(ProjectOnlyRows, before.Labels);
        Assert.Equal(-1, before.IndexOfSessionClip(0));
        Assert.Equal(Project(0), before.TargetAt(0));
        Assert.Equal(Project(1), before.TargetAt(1));

        var loaded = new AnimationChoiceList(["Loaded clip"], [], [], ["mt_idle", "mt_runforward"]);

        Assert.Equal(LoadedProjectRows, loaded.Labels);
        Assert.Equal(0, loaded.IndexOfSessionClip(0));
        Assert.Equal(Session(0), loaded.TargetAt(0));
        Assert.Equal(Project(0), loaded.TargetAt(1));
        Assert.Equal(Project(1), loaded.TargetAt(2));
    }

    /// <summary>
    ///     An index outside the rows names nothing, and a clip index the session does not hold has no row; -1 is
    ///     the session's "no clip selected". The last row and the last clip are the controls: five rows, three clips.
    /// </summary>
    [Fact]
    public void Indices_outside_the_list_name_nothing()
    {
        var list = new AnimationChoiceList(["Idle", "Aim", "Wave"], Catalog, [1, null, null], []);

        Assert.Equal(Choice(2), list.TargetAt(4));
        Assert.Equal(Nothing, list.TargetAt(5));
        Assert.Equal(Nothing, list.TargetAt(-1));
        Assert.Equal(Nothing, list.TargetAt(int.MaxValue));
        Assert.Equal(Nothing, list.TargetAt(int.MinValue));

        Assert.Equal(1, list.IndexOfSessionClip(2));
        Assert.Equal(-1, list.IndexOfSessionClip(3));
        Assert.Equal(-1, list.IndexOfSessionClip(-1));
        Assert.Equal(-1, list.IndexOfSessionClip(int.MaxValue));
        Assert.Equal(-1, list.IndexOfSessionClip(int.MinValue));
    }

    /// <summary>
    ///     A binding to a clip the session does not hold (5 and -1, with one clip) counts as not bound: the rows are
    ///     those of nothing bound, and the session's clip keeps its row in front.
    /// </summary>
    [Fact]
    public void A_binding_to_a_clip_the_session_does_not_hold_is_ignored()
    {
        var list = new AnimationChoiceList(["Idle"], Catalog, [5, -1, null], []);

        Assert.Equal(IdleThenCatalog, list.Labels);
        Assert.Equal(0, list.IndexOfSessionClip(0));
        Assert.Equal(-1, list.IndexOfSessionClip(5));
        Assert.Equal(Session(0), list.TargetAt(0));
        Assert.Equal(Choice(0), list.TargetAt(1));
        Assert.Equal(Choice(1), list.TargetAt(2));
    }

    /// <summary>
    ///     Two choices bound to one clip both keep their rows, and the first shows the clip. Near miss: the last
    ///     one written wins, which moves the selection to "Aim (copy.kf)".
    /// </summary>
    [Fact]
    public void The_first_of_two_choices_bound_to_one_clip_shows_it()
    {
        var list = new AnimationChoiceList(["Idle", "Aim"], ["Aim (1gtaim.kf)", "Aim (copy.kf)"], [1, 1], []);

        Assert.Equal(SharedClipRows, list.Labels);
        Assert.Equal(1, list.IndexOfSessionClip(1));
        Assert.Equal(Choice(0), list.TargetAt(1));
        Assert.Equal(Choice(1), list.TargetAt(2));
    }

    /// <summary>The empty list has no rows, names nothing and shows no clip.</summary>
    [Fact]
    public void The_empty_list_has_no_rows()
    {
        var list = AnimationChoiceList.Empty;

        Assert.Empty(list.Labels);
        Assert.Equal(Nothing, list.TargetAt(0));
        Assert.Equal(-1, list.IndexOfSessionClip(0));
    }

    /// <summary>Every catalog choice needs its bound-clip entry: three labels with one entry is refused.</summary>
    [Fact]
    public void Catalog_lists_of_different_lengths_are_refused()
    {
        var error = Assert.Throws<ArgumentException>(() => new AnimationChoiceList(["Idle"], Catalog, [null], []));

        Assert.Equal("catalogBoundClips", error.ParamName);
    }

    /// <summary>
    ///     The list is laid out once: writing to the arrays it was built from afterwards changes neither its rows
    ///     nor the row of the bound clip.
    /// </summary>
    [Fact]
    public void Later_changes_to_the_inputs_do_not_change_the_list()
    {
        string[] clips = ["Idle", "Aim"];
        string[] catalog = ["Aim (1gtaim.kf)"];
        int?[] bound = [1];
        string[] project = ["mt_idle"];
        var list = new AnimationChoiceList(clips, catalog, bound, project);

        clips[0] = "Changed";
        catalog[0] = "Changed";
        bound[0] = null;
        project[0] = "Changed";

        Assert.Equal(CopiedRows, list.Labels);
        Assert.Equal(1, list.IndexOfSessionClip(1));
        Assert.Equal(Choice(0), list.TargetAt(1));
        Assert.Equal(Project(0), list.TargetAt(2));
    }

    private static AnimationChoiceTarget Session(int clip) => new(AnimationChoiceKind.SessionClip, clip);

    private static AnimationChoiceTarget Choice(int choice) => new(AnimationChoiceKind.CatalogChoice, choice);

    private static AnimationChoiceTarget Project(int clip) => new(AnimationChoiceKind.ProjectClip, clip);
}
