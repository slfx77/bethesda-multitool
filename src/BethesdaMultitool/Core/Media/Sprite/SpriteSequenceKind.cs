namespace BethesdaMultitool.Core.Media.Sprite;

/// <summary>How a sprite sequence is grouped.</summary>
internal enum SpriteSequenceKind
{
    /// <summary>Every frame of the file as one run (Arena CFA, DFA and the chasm RCIs; Daggerfall's CFAs).</summary>
    Whole,

    /// <summary>One distinct direction run of a Fallout FRM.</summary>
    Direction,

    /// <summary>One record of a Daggerfall TEXTURE.nnn, CIF or RCI.</summary>
    Record,

    /// <summary>One image of a Battlespire BSI or a Redguard TEXBSI.</summary>
    Image,

    /// <summary>One (animation, direction) of a Fallout Tactics .spr, in stored frame order.</summary>
    Animation
}
