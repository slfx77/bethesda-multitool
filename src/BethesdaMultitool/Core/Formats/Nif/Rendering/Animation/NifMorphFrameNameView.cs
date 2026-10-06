namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;

/// <summary>An original frame name: either a stored header index or borrowed inline bytes, never a synthesized index.</summary>
internal sealed class NifMorphFrameNameView
{
    private NifMorphFrameNameView(int? headerIndex, ReadOnlyMemory<byte>? inlineBytes)
    {
        HeaderIndex = headerIndex;
        InlineBytes = inlineBytes;
    }

    /// <summary>The modern index as stored, including -1; absent for inline storage.</summary>
    public int? HeaderIndex { get; }

    /// <summary>Exact legacy bytes, including an authored empty string; absent for indexed storage.</summary>
    public ReadOnlyMemory<byte>? InlineBytes { get; }

    /// <summary>Retains one modern index without interpreting its validity.</summary>
    public static NifMorphFrameNameView FromHeaderIndex(int index) => new(index, null);

    /// <summary>Borrows one legacy name from stable file memory without decoding or copying it.</summary>
    public static NifMorphFrameNameView FromInlineBytes(ReadOnlyMemory<byte> bytes) => new(null, bytes);
}
