namespace BethesdaMultitool.Core.Ui;

/// <summary>Whether a shown value is code, and how it is drawn (design R2 section 1).</summary>
internal enum CodeRole
{
    /// <summary>Not code: the type ramp's face.</summary>
    None,

    /// <summary>A one-line phrase in script terms ("GetIsID(Horowitz) == 1"): the code face only, no surface.</summary>
    Phrase,

    /// <summary>A script's text: a code block on its own surface under its label (CodeBlockPlan).</summary>
    Block
}
