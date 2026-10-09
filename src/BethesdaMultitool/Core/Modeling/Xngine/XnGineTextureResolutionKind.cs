namespace BethesdaMultitool.Core.Modeling.Xngine;

/// <summary>How a primitive's texture key resolved (cut-1c plan section 5).</summary>
internal enum XnGineTextureResolutionKind
{
    /// <summary>A texture record or BSI image, carried as a document image bound by the material.</summary>
    Image,

    /// <summary>
    ///     A solid color (Daggerfall and Redguard sets 000 and 001, Battlespire keys at or above 0xFFF00000, and a
    ///     Battlespire stem no BSI.BSA entry matches, which GAME.EXE fills with 0xFFFE, white), carried as the base color
    ///     factor.
    /// </summary>
    Solid,

    /// <summary>Nothing resolved (no companion, no palette, an undecodable key or record); a placeholder material, with the reason.</summary>
    Missing,

    /// <summary>A texture that is deliberately not bound: a Redguard <c>.3DC</c>, whose UV encoding is undecoded (plan decision D3).</summary>
    Untextured
}
