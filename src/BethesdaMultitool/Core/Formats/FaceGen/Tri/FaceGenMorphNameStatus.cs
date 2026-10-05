namespace BethesdaMultitool.Core.Formats.FaceGen.Tri;

/// <summary>How one engine facial channel name resolved against one TRI document's morph labels.</summary>
public enum FaceGenMorphNameStatus
{
    /// <summary>Exactly one source morph was selected; its family and index are unchanged.</summary>
    Mapped,

    /// <summary>No source morph carries the channel name, nor (under the repair policy) a raw Ee spelling for Eee.</summary>
    Missing,

    /// <summary>More than one source morph qualifies, so none is selected and every candidate is reported.</summary>
    Ambiguous
}
